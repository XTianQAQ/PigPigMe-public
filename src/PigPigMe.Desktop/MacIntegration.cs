using System.Diagnostics;
using System.Text.Json;
using PigPigMe.Core;
namespace PigPigMe.Desktop;
internal static class MacIntegration
{
    internal static async Task<(int Code, string Output)> Run(string executable, IEnumerable<string> args, CancellationToken token)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("无法打开系统工具。");
        using var cancel = token.Register(() => { try { process.Kill(true); } catch (InvalidOperationException) { } });
        // Bounded output: browser pages must not flood the desktop process.
        async Task<string> ReadBounded(StreamReader reader)
        {
            var builder = new System.Text.StringBuilder(); var buffer = new char[8192]; int count;
            while ((count = await reader.ReadAsync(buffer.AsMemory(), token)) > 0)
            {
                if (builder.Length + count > 16 * 1024 * 1024) { process.Kill(true); throw new IOException("系统工具输出超过限制。"); }
                builder.Append(buffer, 0, count);
            }
            return builder.ToString();
        }
        var output = ReadBounded(process.StandardOutput); var error = ReadBounded(process.StandardError);
        await Task.WhenAll(output, error, process.WaitForExitAsync(token));
        return (process.ExitCode, await output);
    }
    public static async Task<byte[]?> Capture(CancellationToken token)
    {
        var file = Path.Combine(Path.GetTempPath(), "PigPigMe-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            var result = await Run("/usr/sbin/screencapture", ["-i", "-x", "-t", "png", file], token);
            if (!File.Exists(file)) return null;
            if (result.Code != 0) throw new IOException("截图失败，请检查屏幕录制权限。");
            if (new FileInfo(file).Length > 8 * 1024 * 1024) throw new IOException("截图超过 8 MB，请缩小选区。");
            return await File.ReadAllBytesAsync(file, token);
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }
    public static async Task<List<JudgeSubmission>> QojSubmissions(string account, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromMinutes(10));
        var helper = Path.Combine(AppContext.BaseDirectory, "PigPigMe.Qoj");
        if (!File.Exists(helper)) throw new IOException("缺少 Mac QOJ 授权组件，请使用完整 .app 安装包。");
        var result = await Run(helper, [TrainingIdentity.Account(JudgePlatform.Qoj, account)], timeout.Token);
        if (result.Code != 0 || string.IsNullOrWhiteSpace(result.Output)) throw new IOException("QOJ 授权已取消或同步失败，原记录保留。");
        var pages = JsonSerializer.Deserialize<List<string>>(result.Output) ?? throw new IOException("QOJ 返回为空。");
        return pages.SelectMany(html => TrainingParsers.HtmlSubmissions(html, JudgePlatform.Qoj, account)).ToList();
    }
}
