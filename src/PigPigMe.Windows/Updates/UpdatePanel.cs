using System.Diagnostics;
using PigPigMe.Windows.Translation;
using PigPigMe.Windows.UI;

namespace PigPigMe.Windows.Updates;

internal sealed class UpdatePanel : UserControl
{
    private readonly string root;
    private readonly WindowsUpdateClient client;
    private readonly Action restart;
    private readonly Label summary = new() { Dock = DockStyle.Fill, Font = AppTheme.Section, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label status = new() { Dock = DockStyle.Fill, Tag = "muted", AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ReadingTextBox notes = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, DetectUrls = false,
        AccessibleName = "更新公告", Font = AppTheme.Body
    };
    private readonly ProgressBar progress = new() { Dock = DockStyle.Fill, AccessibleName = "更新下载进度", Visible = false };
    private readonly AppButton action = new() { Text = "检查更新", Primary = true, AutoSize = true, MinimumSize = new Size(120, 38) };
    private readonly AppButton close = new() { Text = "关闭", AutoSize = true, MinimumSize = new Size(72, 38) };
    private readonly AppButton github = new() { Text = "GitHub 公告", AutoSize = true, Visible = false, MinimumSize = new Size(100, 38) };
    private WindowsRelease? release;
    private CancellationTokenSource? operation;
    private string? readyStage;
    internal string? AvailableTag => release?.Tag;
    internal bool IsBusy => operation != null;
    internal event Action<string>? Dismissed;

    internal UpdatePanel(string root, WindowsUpdateClient client, WindowsRelease? found, Action restart)
    {
        this.root = root;
        this.client = client;
        this.restart = restart;
        Dock = DockStyle.Fill;
        Font = AppTheme.Body;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(20, 6, 20, 12) };
        layout.RowStyles.Add(new(SizeType.Absolute, 46));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Absolute, 22));
        layout.RowStyles.Add(new(SizeType.Absolute, 35));
        layout.RowStyles.Add(new(SizeType.Absolute, 50));
        layout.Controls.Add(summary, 0, 0);
        var body = new AppSurface { Dock = DockStyle.Fill, Padding = new Padding(14) };
        var scroll = new ReadingScrollBar
        {
            TrackColor = AppTheme.Surface, ThumbColor = AppTheme.Dim, ActiveColor = AppTheme.Accent, AccessibleName = "更新公告滚动条"
        };
        notes.Bind(scroll);
        body.Controls.Add(notes);
        body.Controls.Add(scroll);
        layout.Controls.Add(body, 0, 1);
        layout.Controls.Add(progress, 0, 2);
        layout.Controls.Add(status, 0, 3);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        buttons.Controls.Add(action);
        buttons.Controls.Add(close);
        buttons.Controls.Add(github);
        layout.Controls.Add(buttons, 0, 4);
        Controls.Add(layout);
        layout.BringToFront();
        AppTheme.Apply(this);
        summary.Text = $"当前版本  v{WindowsUpdateClient.CurrentVersion}";
        close.Click += (_, _) =>
        {
            if (operation != null) operation.Cancel();
            else if (release is { } available) { Dismissed?.Invoke(available.Tag); close.Visible = false; }
        };
        action.Click += async (_, _) =>
        {
            if (readyStage != null) Install();
            else if (release != null) await Download();
            else await Check();
        };
        github.Click += (_, _) =>
        {
            if (release == null) return;
            try { Process.Start(new ProcessStartInfo(release.Page.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
            catch (System.ComponentModel.Win32Exception) { status.Text = "无法打开浏览器，请稍后再试。"; }
        };
        Offer(found);
    }

    internal void Offer(WindowsRelease? found)
    {
        if (operation != null || readyStage != null) return;
        if (found != null) Display(found);
        else
        {
            release = null;
            summary.Text = $"当前版本  v{WindowsUpdateClient.CurrentVersion}";
            notes.Text = "检查更新后可查看新版本和更新公告。";
            status.Text = "";
            github.Visible = false;
            close.Visible = false;
            action.Text = "检查更新";
        }
    }

    private async Task Check()
    {
        if (!WindowsUpdateClient.Supported)
        {
            notes.Text = "应用内更新目前支持 Windows x64 版。";
            action.Enabled = false;
            return;
        }
        SetBusy("正在查询 GitHub 发布…");
        try
        {
            release = await client.FindAsync(WindowsUpdateClient.CurrentVersion, operation!.Token);
            if (IsDisposed) return;
            if (release != null) Display(release);
            else
            {
                notes.Text = "暂无更新的 Windows x64 正式版。";
                status.Text = "";
            }
        }
        catch (OperationCanceledException) { if (!IsDisposed) status.Text = operation!.IsCancellationRequested ? "已取消检查。" : "检查超时，请重试。"; }
        catch (Exception error) when (error is IOException or InvalidDataException or HttpRequestException or System.Text.Json.JsonException)
        { if (!IsDisposed) status.Text = error.Message; }
        finally { SetIdle(); }
    }

    private void Display(WindowsRelease found)
    {
        release = found;
        summary.Text = $"发现新版  {found.Tag}    ·    当前  v{WindowsUpdateClient.CurrentVersion}";
        notes.Text = found.Notes;
        status.Text = $"Windows x64 · {found.Size / (1024d * 1024):0.#} MB";
        github.Visible = true;
        action.Text = "下载更新";
        close.Text = "稍后";
        close.Visible = true;
    }

    private async Task Download()
    {
        var selected = release!;
        SetBusy("正在下载更新…");
        string? stage = null;
        try
        {
            var token = operation!.Token;
            stage = WindowsUpdateInstaller.CreateStage(root);
            progress.Value = 0;
            progress.Visible = true;
            var reporter = new Progress<int>(value =>
            {
                if (!IsDisposed && operation != null) progress.Value = value;
            });
            await client.DownloadAsync(selected, Path.Combine(stage, WindowsUpdateClient.PackageName), reporter, token);
            status.Text = "校验通过，正在准备安装…";
            await Task.Run(() => WindowsUpdateInstaller.Prepare(stage, selected, token), token);
            token.ThrowIfCancellationRequested();
            readyStage = stage;
            stage = null;
            action.Text = "安装并重启";
            status.Text = "下载及校验完成，可以安装并重启。";
        }
        catch (OperationCanceledException) { if (!IsDisposed) status.Text = operation!.IsCancellationRequested ? "已取消下载。" : "下载超时，请重试。"; }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or HttpRequestException)
        { if (!IsDisposed) status.Text = error.Message; }
        finally
        {
            if (stage != null) await Task.Run(() => WindowsUpdateInstaller.Discard(stage));
            if (!IsDisposed) progress.Visible = readyStage != null;
            SetIdle();
        }
    }

    private void Install()
    {
        try { WindowsUpdateInstaller.StartWorker(readyStage!); }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            status.Text = "无法启动安装，请重试。" + error.Message;
            return;
        }
        readyStage = null;
        restart();
    }

    private void SetBusy(string message)
    {
        operation = new CancellationTokenSource();
        status.Text = message;
        action.Enabled = false;
        close.Text = "取消";
        close.Visible = true;
    }

    private void SetIdle()
    {
        operation?.Dispose();
        operation = null;
        if (IsDisposed) return;
        action.Enabled = true;
        close.Text = "稍后";
        close.Visible = release != null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            operation?.Cancel();
            if (readyStage is { } stage)
            {
                readyStage = null;
                _ = Task.Run(() => WindowsUpdateInstaller.Discard(stage));
            }
        }
        base.Dispose(disposing);
    }
}
