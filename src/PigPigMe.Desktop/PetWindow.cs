using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using PigPigMe.Core;

namespace PigPigMe.Desktop;
internal sealed class PetWindow : Window
{
    private readonly PetPack pack;
    private readonly PetEngine engine;
    private readonly PetEventBus events = new();
    private readonly InteractionFeature interactions = new();
    private readonly InteractionImages custom = new(Path.Combine(Program.DataFolder, "互动素材"));
    private readonly AnimatedAsset image = new();
    private readonly DispatcherTimer heartbeat = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private WorkspaceWindow? workspace;
    private IntPtr? dragWindow;
    private Point pressedPointer;
    private Vector grabOffset;
    private double dragThreshold;
    private bool held, dragging;
    private MacScreenshotHotkey? screenshotHotkey;
    private bool capturing, restorePetAfterCapture, closing;
    private static string DisabledHotkeyPath => Path.Combine(Program.DataFolder, "disable-screenshot-hotkey");
    private static string ScreenshotShortcutPath => Path.Combine(Program.DataFolder, "screenshot-shortcut.json");
    internal ScreenshotShortcut CaptureShortcut { get; private set; } = ScreenshotShortcut.Load(ScreenshotShortcutPath);
    internal bool ScreenshotHotkeyEnabled => !File.Exists(DisabledHotkeyPath);
    private TrayIcon? tray;
    private readonly string assetRoot = OperatingSystem.IsMacOS()
        ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources", "assets", "pig"))
        : Path.Combine(AppContext.BaseDirectory, "assets", "pig");
    public PetWindow()
    {
        Title = "猪猪 · PigPigMe";
        Width = 142.5; Height = 142.5; SystemDecorations = SystemDecorations.None;
        CanResize = false; Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Topmost = true; ShowInTaskbar = false;
        ShowActivated = !Program.SmokeTest;
        Content = image;
        pack = PetPack.Load(Path.Combine(assetRoot, "pet.json"));
        engine = new PetEngine(pack, DateTimeOffset.Now);
        engine.SetMode(PetMode.Stay, DateTimeOffset.Now);
        custom.Reload();
        interactions.Activate(new FeatureContext(events, engine, () => DateTimeOffset.Now));
        engine.Changed += Display;
        ContextMenu = CreateContextMenu();
        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            held = true;
            dragging = false;
            dragWindow = MacWindow.GetHandle(this);
            pressedPointer = GetDragPointerPosition(e);
            var origin = dragWindow is { } window ? MacWindow.FrameOrigin(window) : new Point(Position.X, Position.Y);
            grabOffset = pressedPointer - origin;
            dragThreshold = dragWindow.HasValue ? 5 : 5 * RenderScaling;
            e.Pointer.Capture(this);
        };
        PointerMoved += (_, e) =>
        {
            if (!held) return;
            var pointer = GetDragPointerPosition(e);
            if (!dragging)
            {
                var delta = pointer - pressedPointer;
                if (Math.Abs(delta.X) + Math.Abs(delta.Y) <= dragThreshold) return;
                dragging = true;
                events.Publish(new("interaction.drag.start"));
            }
            var origin = pointer - grabOffset;
            if (dragWindow is { } window)
                MacWindow.SetFrameOrigin(window, origin);
            else
                Position = new PixelPoint((int)Math.Round(origin.X), (int)Math.Round(origin.Y));
        };
        PointerReleased += (_, e) =>
        {
            if (!held) return;
            held = false; e.Pointer.Capture(null);
            events.Publish(new(dragging ? "interaction.drag.end" : "interaction.click"));
            dragging = false;
        };
        PointerCaptureLost += (_, _) => { if (held) { held = false; dragging = false; events.Publish(new("interaction.drag.end")); } };
        heartbeat.Tick += (_, _) => engine.Tick(DateTimeOffset.Now);
        bool started = false;
        Opened += (_, _) =>
        {
            if (started) return;
            started = true;
            if (Program.SmokeTest)
            {
                Hide();
                if (Program.PreviewFile != null) OpenWorkspace(Program.PreviewPage);
                DispatcherTimer.RunOnce(() => Close(), TimeSpan.FromSeconds(3));
                return;
            }

            var screen = Screens.Primary?.WorkingArea;
            if (screen is { } area) Position = new PixelPoint(area.Right - 250, area.Bottom - 250);
            MacWindow.ConfigureSpaces(this, allSpaces: true);
            Display(engine.Current); heartbeat.Start(); CreateTray();
            if (OperatingSystem.IsMacOS())
            {
                screenshotHotkey = new MacScreenshotHotkey(StartScreenshotTranslation);
                if (ScreenshotHotkeyEnabled) screenshotHotkey.Register(CaptureShortcut);
            }
            OpenWorkspace(0);
        };
        Closed += (_, _) => { closing = true; screenshotHotkey?.Dispose(); heartbeat.Stop(); image.Dispose(); interactions.Dispose(); tray?.Dispose(); workspace?.Close(); };
    }

    private Point GetDragPointerPosition(PointerEventArgs e)
    {
        if (dragWindow.HasValue) return MacWindow.PointerPosition;
        var screen = this.PointToScreen(e.GetPosition(this));
        return new Point(screen.X, screen.Y);
    }

    private void Display(PetAction action)
    {
        try
        {
            custom.Reload();
            var file = action.Id == "idle" ? custom.IdleImages().Primary : custom.Choose(action.Id);
            image.Load(file ?? PetPack.ResolveAsset(assetRoot, action.File));
            ToolTip.SetTip(image, action.Caption ?? "拖动小猪，右键打开菜单");
        }
        catch { image.Load(PetPack.ResolveAsset(assetRoot, "idle.png")); }
    }
    private WorkspaceWindow GetWorkspace()
    {
        if (workspace == null)
        {
            workspace = new WorkspaceWindow(this);
            workspace.Closed += (_, _) => workspace = null;
        }
        return workspace;
    }

    private WorkspaceWindow OpenWorkspace(int page)
    {
        var window = GetWorkspace();
        window.SelectPage(page); window.Show(); window.Activate();
        return window;
    }

    private void StartScreenshotTranslation() => _ = GetWorkspace().StartScreenshotTranslation();

    internal void SetCaptureVisibility(bool capturing)
    {
        this.capturing = capturing;
        if (capturing)
        {
            restorePetAfterCapture = IsVisible;
            if (restorePetAfterCapture) Hide();
        }
        else if (restorePetAfterCapture)
        {
            restorePetAfterCapture = false;
            ShowPet();
        }
    }

    internal string ScreenshotHotkeyStatus => screenshotHotkey?.IsRegistered == true
        ? $"{CaptureShortcut.Label} 已启用，会占用其他应用中的同一组合。"
        : ScreenshotHotkeyEnabled ? $"{CaptureShortcut.Label} 无法注册，可在设置中更换组合。" : "全局快捷键已关闭。";

    internal void SuspendScreenshotHotkey() => screenshotHotkey?.Dispose();

    internal void RestoreScreenshotHotkey()
    {
        if (!closing && ScreenshotHotkeyEnabled) screenshotHotkey?.Register(CaptureShortcut);
    }

    internal void ChangeScreenshotShortcut(ScreenshotShortcut next)
    {
        if (screenshotHotkey == null || closing) return;
        screenshotHotkey.Dispose();
        try
        {
            if (!screenshotHotkey.Register(next))
                throw new InvalidOperationException($"{next.Label} 无法注册，可能已被系统或其他应用占用。");
            next.Save(ScreenshotShortcutPath);
            CaptureShortcut = next;
        }
        catch
        {
            screenshotHotkey.Dispose();
            throw;
        }
        finally
        {
            if (ScreenshotHotkeyEnabled) RestoreScreenshotHotkey();
            else screenshotHotkey.Dispose();
        }
    }

    internal void SetScreenshotHotkey(bool enabled)
    {
        if (enabled)
        {
            File.Delete(DisabledHotkeyPath);
            screenshotHotkey?.Register(CaptureShortcut);
        }
        else
        {
            using (File.Create(DisabledHotkeyPath)) { }
            screenshotHotkey?.Dispose();
        }
    }
    private (string Label, Action Run)[] MainActions() =>
    [
        ("比赛与补题…", () => OpenWorkspace(0)),
        ("待办清单…", () => OpenWorkspace(1)),
        ("文字翻译…", () => OpenWorkspace(2))
    ];

    private void OpenMaterials()
    {
        var path = Path.Combine(Program.DataFolder, "互动素材");
        try
        {
            Directory.CreateDirectory(path);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception e) { ShowPetMessage("互动素材", e.Message); }
    }

    private void ShowPetStatus()
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        ShowPetMessage("运行状态", $"猪猪正在{engine.Current.Name}。\n\n当前物理内存：{process.WorkingSet64 / 1048576.0:F1} MB");
    }

    private void ShowPetMessage(string title, string message)
    {
        var dialog = new Window { Title = title, Width = 350, Height = 180,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new TextBlock { Text = message, Margin = new Thickness(24), TextWrapping = TextWrapping.Wrap } };
        dialog.Show();
    }

    private ContextMenu CreateContextMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = "猪猪 · PigPigMe", IsEnabled = false });
        menu.Items.Add(new Separator());
        foreach (var (label, run) in MainActions()) menu.Items.Add(ContextAction(label, run));
        menu.Items.Add(new Separator());
        menu.Items.Add(ContextAction("打开素材文件夹", OpenMaterials));
        menu.Items.Add(ContextAction("查看运行状态", ShowPetStatus));
        menu.Items.Add(new Separator());
        menu.Items.Add(ContextAction("暂时隐藏", Hide));
        menu.Items.Add(ContextAction("退出猪猪", Close));
        return menu;
    }

    private static MenuItem ContextAction(string label, Action run)
    {
        var item = new MenuItem { Header = label };
        item.Click += (_, _) => run();
        return item;
    }

    private static NativeMenuItem NativeAction(string label, Action run)
    {
        var item = new NativeMenuItem(label);
        item.Click += (_, _) => run();
        return item;
    }

    internal void ShowPet()
    {
        if (!IsVisible && !capturing && !closing) MacWindow.ShowWithoutActivation(this);
    }

    private void RestorePet()
    {
        if (!IsVisible) ShowPet();
        else OpenWorkspace(0);
    }

    private void CreateTray()
    {
        if (tray != null) return;
        var native = new NativeMenu();
        foreach (var (label, run) in MainActions()) native.Add(NativeAction(label, run));
        native.Add(new NativeMenuItemSeparator());
        native.Add(NativeAction("打开素材文件夹", OpenMaterials));
        native.Add(NativeAction("查看运行状态", ShowPetStatus));
        native.Add(new NativeMenuItemSeparator());
        native.Add(NativeAction("显示猪猪", RestorePet));
        native.Add(NativeAction("暂时隐藏", Hide));
        native.Add(NativeAction("退出猪猪", Close));
        tray = new TrayIcon { ToolTipText = "PigPigMe", Menu = native, Icon = new WindowIcon(Path.Combine(assetRoot, "idle.png")) };
        tray.Clicked += (_, _) => RestorePet();
        TrayIcon.SetIcons(Application.Current!, new TrayIcons { tray });
    }
}
