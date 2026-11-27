using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PigPigMe.Core;
namespace PigPigMe.Desktop;
internal static class MacIntegration
{
    private const int QojPageLimit = 100;

    private static string QojAuthorizationPath(string account)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(account.ToLowerInvariant())));
        return Path.Combine(Program.DataFolder, "qoj-authorization", key);
    }

    public static bool HasQojAuthorization(string account) => File.Exists(QojAuthorizationPath(account));

    public static void MarkQojAuthorized(string account)
    {
        var path = QojAuthorizationPath(account);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var marker = File.Open(path, FileMode.OpenOrCreate, FileAccess.Write);
    }

    public static async Task<QojSyncResult> QojSubmissions(string account, bool interactive, DateTimeOffset? checkpoint,
        CancellationToken token, Action<int>? progress = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        var helper = Path.Combine(AppContext.BaseDirectory, "PigPigMe.Qoj");
        if (!File.Exists(helper)) throw new IOException("缺少 Mac QOJ 授权组件，请使用完整 .app 安装包。");
        var start = new ProcessStartInfo(helper)
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true
        };
        start.ArgumentList.Add(interactive ? "authorize" : "sync");
        start.ArgumentList.Add(TrainingIdentity.Account(JudgePlatform.Qoj, account));
        using var process = Process.Start(start) ?? throw new IOException("无法打开 QOJ 授权组件。");
        try
        {
            return await ReadQojPages(process.StandardOutput, process.StandardInput,
                () => process.WaitForExitAsync(timeout.Token), account, interactive, checkpoint, timeout.Token, progress);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !token.IsCancellationRequested)
        {
            throw new IOException("QOJ 操作超时，请重试。");
        }
        finally
        {
            try { if (!process.HasExited) process.Kill(true); }
            catch (InvalidOperationException) { }
        }
    }

    internal static async Task<QojSyncResult> ReadQojPages(TextReader output, TextWriter input, Func<Task> waitForExit,
        string account, bool interactive, DateTimeOffset? checkpoint, CancellationToken token, Action<int>? progress = null)
    {
        var records = new List<JudgeSubmission>();
        int page = 1;
        while (await output.ReadLineAsync(token) is { } line)
        {
            var reply = JsonSerializer.Deserialize<QojReply>(line, PetPack.JsonOptions);
            switch (reply?.Status)
            {
                case "authorization-required":
                    throw new QojAccessException(false);
                case "verification-required":
                    throw new QojAccessException(true);
                case "retry":
                    throw new IOException("QOJ 页面加载失败，请检查网络后重试。");
                case "page" when reply.Html is { } html:
                    List<JudgeSubmission> items;
                    try { items = TrainingParsers.HtmlSubmissions(html, JudgePlatform.Qoj, account); }
                    catch (InvalidDataException) when (interactive)
                    {
                        await Reply("invalid");
                        continue;
                    }
                    records.AddRange(items);
                    progress?.Invoke(page);
                    var more = items.Count > 0 &&
                        Regex.IsMatch(WebUtility.HtmlDecode(html), $@"[?&]page={page + 1}(?:[^0-9]|$)");
                    // Read through the checkpoint second so submissions with equal timestamps are kept.
                    var reached = checkpoint is { } last && items.Any(s => s.Time < last);
                    if (interactive || !more || reached || page == QojPageLimit)
                    {
                        await Reply("done");
                        await waitForExit();
                        var description = interactive ? "QOJ 授权已验证" :
                            more && !reached ? "已读取最近 100 页；更早记录未覆盖" : "已通过本机会话同步";
                        var from = !more ? DateTimeOffset.MinValue : records.Min(s => s.Time);
                        return new(new(records, description, from, DateTimeOffset.UtcNow),
                            !interactive && (!more || reached || checkpoint == null));
                    }
                    page++;
                    await Reply("next");
                    break;
                default:
                    throw new IOException("无法读取 QOJ 授权组件返回的结果。");
            }
        }
        if (interactive) throw new OperationCanceledException("QOJ 授权已取消。");
        throw new IOException("QOJ 同步未完成，原记录保留。");

        async Task Reply(string value)
        {
            await input.WriteLineAsync(value.AsMemory(), token);
            await input.FlushAsync(token);
        }
    }

    private sealed record QojReply(string Status, string? Html);
}

internal sealed record QojSyncResult(SubmissionBatch Batch, bool AdvanceCheckpoint);

internal sealed class QojAccessException(bool verificationRequired) : IOException(
    verificationRequired ? "QOJ 需要站点验证。" : "QOJ 需要登录授权。")
{
    public bool VerificationRequired { get; } = verificationRequired;
}
