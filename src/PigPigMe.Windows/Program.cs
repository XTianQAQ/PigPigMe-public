using System.Diagnostics;
using System.Text.Json;
using PigPigMe.Core;
using PigPigMe.Windows.Translation;
using PigPigMe.Windows.Updates;

namespace PigPigMe.Windows;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args.Length == 2 && args[0] == WindowsUpdateInstaller.ApplyArgument)
        {
            try
            {
                if (!int.TryParse(args[1], out var parentPid) || parentPid <= 0)
                    throw new ArgumentException("缺少有效的 PigPigMe 进程。");
                WindowsUpdateInstaller.RunWorker(parentPid);
            }
            catch (Exception error)
            { AppDialog.Show(error.Message, "PigPigMe 更新"); }
            return;
        }
        var root = AppContext.BaseDirectory;
        if (args.Contains("--ui-preview"))
        {
            var preview = new Translation.TranslationForm(Cursor.Position, false);
            var sample = "## 题目描述\n\n给定一个长度为 \\(n\\) 的数组，求最大连续子段和。\n\n### 数据范围\n\n\\(1 \\le n \\le 2 \\times 10^5\\)。\n\n```cpp\nlong long answer = 0;\n```\n\n" + string.Join("\n\n", Enumerable.Repeat("公式、代码和文字均可复制。这里是用于检查阅读与滚动的本地样例。", 12));
            preview.SetText("Given an array of n integers, find the maximum sum of a contiguous subarray.");
            preview.Finish("本地界面预览，未请求翻译服务。", sample);
            preview.SettingsRequested += () => { using var settings = new Translation.ApiSettingsForm(new Translation.TranslationStore(Path.Combine(root, "ui-preview-data"))); settings.ShowDialog(preview); };
            preview.TranslateRequested += () => { preview.StartTranslation(); preview.Append("正在预览翻译状态……"); };
            preview.CancelRequested += () => preview.Finish("已停止本地预览。", sample);
            preview.CaptureRequested += () =>
            {
                var screen = Screen.FromPoint(Cursor.Position); using var bitmap = new Bitmap(screen.Bounds.Width, screen.Bounds.Height);
                using (var graphics = Graphics.FromImage(bitmap)) { graphics.Clear(AppTheme.Background); graphics.DrawString("PigPigMe · 截图界面预览", AppTheme.Heading, Brushes.White, 100, 100); }
                using var selector = new Translation.ScreenSelectionForm(screen, bitmap); selector.ShowDialog(preview);
            };
            preview.Shown += (_, _) => preview.BeginInvoke(() => NativeWindow.ShowWithoutFocus(preview)); Application.Run(preview); return;
        }
        if (args.Contains("--training-preview"))
        {
            var preview = new Training.TrainingForm(new TrainingStore(Path.Combine(root, "user-data")), Cursor.Position, preview: true);
            preview.Shown += (_, _) => preview.BeginInvoke(() => NativeWindow.ShowWithoutFocus(preview));
            Application.Run(preview);
            return;
        }
        if (args.Contains("--translation-fixture") || File.Exists(Path.Combine(root, "fixture.flag")))
        {
            Application.Run(CreateTranslationFixture());
            return;
        }
        var data = Path.Combine(root, "user-data");
        Directory.CreateDirectory(data);
        using var mutex = new Mutex(false, WindowsUpdateInstaller.InstanceMutex);
        if (!WindowsUpdateInstaller.Acquire(mutex, 0))
        {
            AppDialog.Show("猪猪已经在桌面或右下角托盘里啦。", "猪猪");
            return;
        }
        try
        {
            var packFolder = Path.Combine(root, "assets", "pig");
            var pack = PetPack.Load(Path.Combine(packFolder, "pet.json"), requireJudgeActions: false);
            foreach (var action in pack.Actions)
                if (!File.Exists(PetPack.ResolveAsset(packFolder, action.File)))
                    throw new FileNotFoundException("缺少小猪素材：" + action.File);
            Application.ThreadException += (_, e) => ReportError(data, e.Exception);
            Application.Run(new PetWindow(pack, packFolder, data, args.Contains("--smoke-test"),
                args.Contains("--inspect") || File.Exists(Path.Combine(root, "inspect.flag")),
                args.Contains("--configure") || File.Exists(Path.Combine(root, "configure.flag")),
                args.Contains("--translate") || File.Exists(Path.Combine(root, "translate.flag")),
                args.Contains("--reading-preview") || File.Exists(Path.Combine(root, "reading-preview.flag"))));
        }
        catch (Exception error)
        {
            ReportError(data, error);
            AppDialog.Show("猪猪暂时没有启动成功。请把 user-data 里的 error.log 发给我。\n\n" + error.Message, "猪猪");
        }
        finally { mutex.ReleaseMutex(); }
    }

    internal static void ReportError(string folder, Exception error)
    {
        try { File.AppendAllText(Path.Combine(folder, "error.log"), DateTimeOffset.Now + "\n" + error + "\n"); }
        catch { /* No recursive exception dialog during shutdown. */ }
    }

    private static Form CreateTranslationFixture()
    {
        var form = new Form { Text = "猪猪 · 翻译测试样例", ClientSize = new Size(700, 260), StartPosition = FormStartPosition.CenterScreen, BackColor = Color.White };
        form.Controls.Add(new TextBox
        {
            Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 15), BackColor = Color.White,
            Text = "Given an array a of n integers.\r\nFind the maximum sum of a contiguous subarray.\r\n1 <= n <= 200000\r\nExample: [1, -2, 3, 5] -> 8"
        });
        return form;
    }
}

internal sealed class PetSettings
{
    public int Size { get; set; } = 168;
    public int? X { get; set; }
    public int? Y { get; set; }
    public bool LowPower { get; set; } = true;
    public bool HideInFullscreen { get; set; } = true;
    public bool TranslationPinned { get; set; } = true;
    public Keys ScreenshotHotkey { get; set; } = TranslationHotkeys.DefaultScreenshot;
    public string? DismissedUpdateTag { get; set; }
    public PetMode Mode { get; set; } = PetMode.Stay;

    public static PetSettings Load(string path)
    {
        try
        {
            var settings = JsonSerializer.Deserialize<PetSettings>(File.ReadAllText(path), PetPack.JsonOptions) ?? new();
            settings.Size = Math.Clamp(settings.Size, 112, 256);
            if (!Enum.IsDefined(settings.Mode)) settings.Mode = PetMode.Stay;
            if (!TranslationHotkeys.IsSupported(settings.ScreenshotHotkey) || settings.ScreenshotHotkey == TranslationHotkeys.Text)
                settings.ScreenshotHotkey = TranslationHotkeys.DefaultScreenshot;
            return settings;
        }
        catch { return new(); }
    }

    public void Save(string path)
    {
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(this, PetPack.JsonOptions));
        File.Move(path + ".tmp", path, true);
    }
}
