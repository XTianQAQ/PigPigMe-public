using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PigPigMe.Desktop;

internal static class MacScreenCapture
{
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    internal static void EnsureAccess()
    {
        if (!CGPreflightScreenCaptureAccess() && !CGRequestScreenCaptureAccess())
            throw PermissionError();
    }

    internal static async Task<byte[]?> SelectRegionAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var folder = Directory.CreateTempSubdirectory("PigPigMe-capture-");
        try
        {
            var file = Path.Combine(folder.FullName, "selection.png");
            var start = new ProcessStartInfo("/usr/sbin/screencapture") { UseShellExecute = false };
            foreach (var arg in new[] { "-i", "-s", "-x", "-t", "png", file })
                start.ArgumentList.Add(arg);
            using var process = Process.Start(start) ?? throw new IOException("无法打开系统截图工具。");
            using var cancel = token.Register(() =>
            {
                try { process.Kill(); }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            });
            await process.WaitForExitAsync();
            token.ThrowIfCancellationRequested();

            if (process.ExitCode != 0)
            {
                if (!CGPreflightScreenCaptureAccess()) throw PermissionError();
                throw new IOException("系统截图工具未能完成框选，请重试。");
            }
            if (!File.Exists(file)) return null;
            if (new FileInfo(file).Length > 8 * 1024 * 1024)
                throw new IOException("截图超过 8 MB，请缩小选区。");
            return await File.ReadAllBytesAsync(file, token);
        }
        finally { folder.Delete(recursive: true); }
    }

    private static IOException PermissionError() => new(
        "请在 macOS「系统设置 → 隐私与安全性 → 屏幕与系统音频录制」中允许 PigPigMe，再重新打开应用。");

    [DllImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGPreflightScreenCaptureAccess();

    [DllImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGRequestScreenCaptureAccess();
}
