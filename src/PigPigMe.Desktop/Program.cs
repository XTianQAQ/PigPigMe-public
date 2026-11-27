using Avalonia;
namespace PigPigMe.Desktop;
internal static class Program
{
    private static readonly string DefaultDataFolder = OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "PigPigMe")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PigPigMe", "Desktop");

    public static string DataFolder { get; private set; } = DefaultDataFolder;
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
        // All regular macOS launches share the default profile's lock, including app copies.
        var instanceFolder = OperatingSystem.IsMacOS() && !SmokeTest ? DefaultDataFolder : DataFolder;
        using var instance = TryAcquireInstanceLock(instanceFolder);
        if (instance == null) return;
        Directory.CreateDirectory(DataFolder);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static FileStream? TryAcquireInstanceLock(string profile)
    {
        var folder = Path.GetDirectoryName(profile)!;
        Directory.CreateDirectory(folder);
        var profileId = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(profile)))[..16];
        var path = Path.Combine(folder, $".PigPigMe-{profileId}.lock");
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException error) when (OperatingSystem.IsMacOS() && error.HResult == 35) // EWOULDBLOCK
        {
            return null;
        }
    }
    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>().UsePlatformDetect();
        // macOS keeps accessory-app windows eligible for display over another app's full-screen Space.
        if (OperatingSystem.IsMacOS())
            builder.With(new MacOSPlatformOptions { ShowInDock = false });

        return builder;
    }
}
