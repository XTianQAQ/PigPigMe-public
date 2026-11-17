using System.Diagnostics;
using System.Text;

namespace PigPigMe.Windows.Translation;

internal static class SelectedTextReader
{
    public static async Task<string> ReadAsync(CancellationToken cancellation)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "selection-worker", "PigPigMe.SelectionWorker.exe");
        if (!File.Exists(path)) return "";
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(path)
            {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
            }
        };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(1800);
        try
        {
            process.Start();
            var text = process.StandardOutput.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return await text;
        }
        catch (OperationCanceledException) { return ""; }
        catch (System.ComponentModel.Win32Exception) { return ""; }
        finally
        {
            try { if (!process.HasExited) process.Kill(true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
    }
}
