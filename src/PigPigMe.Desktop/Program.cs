using Avalonia;
using PigPigMe.Portable;
namespace PigPigMe.Desktop;
internal static class Program
{
    public static string DataFolder { get; private set; } = UserData.DefaultFolder;
    public static bool SmokeTest { get; private set; }
    public static int PreviewPage { get; private set; }
    public static string? PreviewFile { get; private set; }
    [STAThread] public static void Main(string[] args)
    {
        var index = Array.IndexOf(args, "--data-directory");
        if (index >= 0)
        {
            if (index + 1 >= args.Length) throw new ArgumentException("--data-directory needs a path");
            DataFolder = Path.GetFullPath(args[index + 1]);
        }
        SmokeTest = args.Contains("--smoke-test");
        var page = Array.IndexOf(args, "--preview-page");
        if (page >= 0 && page + 1 < args.Length) PreviewPage = int.Parse(args[page + 1]);
        var preview = Array.IndexOf(args, "--render-preview");
        if (preview >= 0 && preview + 1 < args.Length) PreviewFile = Path.GetFullPath(args[preview + 1]);
        Directory.CreateDirectory(DataFolder);
        // File locks work on both operating systems; scoped to the selected user data directory.
        using var instance = new FileStream(Path.Combine(Path.GetDirectoryName(DataFolder)!, ".PigPigMe-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(DataFolder)))[..16] + ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}
