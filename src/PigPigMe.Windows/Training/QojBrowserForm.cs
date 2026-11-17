using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using PigPigMe.Core;
using PigPigMe.Windows.Translation;

namespace PigPigMe.Windows.Training;

internal sealed class QojBrowserForm : PinnableForm
{
    private readonly WebView2 browser = new() { Dock = DockStyle.Fill };
    private readonly Label status = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private readonly AppButton verify = new() { Text = "验证并保存授权", Enabled = false };
    private readonly string profile;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? verification;
    private bool disposed;
    public string Account { get; }
    public bool HasAuthorization => File.Exists(Path.Combine(profile, "authorized.flag"));

    public QojBrowserForm(string userData, string account)
    {
        Account = TrainingIdentity.Account(JudgePlatform.Qoj, account);
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Account.ToLowerInvariant())));
        profile = Path.Combine(userData, "qoj-browser", key);
        Text = "QOJ 登录授权";
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1000, 740); MinimumSize = new Size(720, 520);
        StartPosition = FormStartPosition.CenterParent;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        layout.Controls.Add(new Label { Text = $"统计账号：{Account}。请完成 QOJ 登录和站点验证后，点击下方按钮。", Dock = DockStyle.Fill }, 0, 0);
        layout.Controls.Add(browser, 0, 1);
        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(0, 8, 0, 0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(status, 0, 0); footer.Controls.Add(verify, 1, 0); layout.Controls.Add(footer, 0, 2);
        Controls.Add(layout); layout.BringToFront(); AppTheme.Apply(this);
        FormClosing += (_, _) => verification?.Cancel();
        Shown += async (_, _) =>
        {
            try { await Initialize(); browser.CoreWebView2.Navigate("https://qoj.ac/login"); status.Text = "登录状态保存在本机，供后续同步使用。"; verify.Enabled = true; }
            catch (Exception error) { status.Text = "登录窗口启动失败：" + error.Message; }
        };
        verify.Click += async (_, _) =>
        {
            verify.Enabled = false;
            using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            verification = operation;
            try
            {
                var html = await ReadHtml(SubmissionUrl(1), operation.Token);
                if (!html.Contains("/logout?_token=", StringComparison.Ordinal))
                    throw new InvalidDataException("请先完成 QOJ 登录和站点验证。");
                operation.Token.ThrowIfCancellationRequested();
                TrainingParsers.HtmlSubmissions(html, JudgePlatform.Qoj, Account);
                File.WriteAllText(Path.Combine(profile, "authorized.flag"), "1");
                DialogResult = DialogResult.OK;
                Hide();
            }
            catch (Exception error) { status.Text = "授权尚未完成：" + error.Message; }
            finally { verification = null; if (!IsDisposed) verify.Enabled = true; }
        };
    }

    private async Task Initialize()
    {
        if (browser.CoreWebView2 != null) return;
        Directory.CreateDirectory(profile);
        _ = Handle; _ = browser.Handle;
        var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profile);
        await browser.EnsureCoreWebView2Async(environment);
        var core = browser.CoreWebView2 ?? throw new IOException("浏览器初始化未完成，请重新打开登录窗口。");
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.NavigationStarting += (_, e) =>
        {
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.Host != "qoj.ac") e.Cancel = true;
        };
    }

    private string SubmissionUrl(int page) => $"https://qoj.ac/submissions?submitter={Uri.EscapeDataString(Account)}&page={page}";

    private async Task<string> ReadHtml(string url, CancellationToken token)
    {
        await Initialize();
        var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Finished(object? sender, CoreWebView2NavigationCompletedEventArgs e) => completed.TrySetResult(e.IsSuccess);
        browser.CoreWebView2.NavigationCompleted += Finished;
        try
        {
            browser.CoreWebView2.Navigate(url);
            if (!await completed.Task.WaitAsync(TimeSpan.FromSeconds(45), token)) throw new IOException("QOJ 页面加载失败，请重新打开登录窗口。");
            var json = await browser.CoreWebView2.ExecuteScriptAsync("document.documentElement.outerHTML");
            return JsonSerializer.Deserialize<string>(json) ?? throw new InvalidDataException("QOJ 页面为空。");
        }
        finally
        {
            if (!browser.IsDisposed && browser.CoreWebView2 != null)
            { browser.CoreWebView2.NavigationCompleted -= Finished; if (!completed.Task.IsCompleted) browser.CoreWebView2.Stop(); }
        }
    }

    public async Task<SubmissionBatch> Submissions(DateTimeOffset? lastSync, CancellationToken token)
    {
        if (!HasAuthorization) throw new InvalidOperationException("请在账号设置中点击 QOJ 登录授权。");
        var records = new List<JudgeSubmission>();
        for (var page = 1; page <= 100; page++)
        {
            var html = await ReadHtml(SubmissionUrl(page), token);
            if (!html.Contains("/logout?_token=", StringComparison.Ordinal)) throw new InvalidDataException("QOJ 授权已失效或需要站点验证，请重新打开登录授权。");
            var items = TrainingParsers.HtmlSubmissions(html, JudgePlatform.Qoj, Account);
            records.AddRange(items);
            var more = Regex.IsMatch(WebUtility.HtmlDecode(html), $@"[?&]page={page + 1}(?:[^0-9]|$)");
            if (!more || items.Count == 0 || lastSync != null && items.Min(s => s.Time) <= lastSync)
                return new(records, "已通过本机浏览器会话同步", !more || items.Count == 0 ? DateTimeOffset.MinValue : records.Min(s => s.Time), DateTimeOffset.UtcNow);
            await Task.Delay(500, token);
        }
        return new(records, "已读取最近 100 页；更早历史未覆盖", records.Min(s => s.Time), DateTimeOffset.UtcNow);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed) { disposed = true; lifetime.Cancel(); lifetime.Dispose(); }
        base.Dispose(disposing);
    }
}
