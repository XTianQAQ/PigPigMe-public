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
    private Point pressed;
    private bool held, dragging;
    private TrayIcon? tray;
    private readonly string assetRoot = OperatingSystem.IsMacOS()
        ? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources", "assets", "pig"))
        : Path.Combine(AppContext.BaseDirectory, "assets", "pig");
    public PetWindow()
    {
        Title = "猪猪 · PigPigMe";
        Width = 190; Height = 190; SystemDecorations = SystemDecorations.None;
        CanResize = false; Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Topmost = true; ShowInTaskbar = false;
        Content = image;
        pack = PetPack.Load(Path.Combine(assetRoot, "pet.json"));
        engine = new PetEngine(pack, DateTimeOffset.Now);
        engine.SetMode(PetMode.Stay, DateTimeOffset.Now);
        custom.Reload();
        interactions.Activate(new FeatureContext(events, engine, () => DateTimeOffset.Now));
        engine.Changed += Display;
        var menu = new ContextMenu();
        foreach (var (label, page) in new[] { ("比赛与补题", 0), ("待办清单", 1), ("文字翻译", 2), ("设置与迁移", 3) })
        {
            var selected = page; var item = new MenuItem { Header = label };
            item.Click += (_, _) => OpenWorkspace(selected); menu.Items.Add(item);
        }
        var exit = new MenuItem { Header = "退出猪猪" }; exit.Click += (_, _) => Close(); menu.Items.Add(exit);
        ContextMenu = menu;
        PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            held = true; dragging = false; pressed = e.GetPosition(this);
            e.Pointer.Capture(this);
        };
        PointerMoved += (_, e) =>
        {
            if (!held) return;
            var delta = e.GetPosition(this) - pressed;
            if (!dragging && Math.Abs(delta.X) + Math.Abs(delta.Y) > 5)
            { dragging = true; events.Publish(new("interaction.drag.start")); }
            if (dragging) Position = new PixelPoint(Position.X + (int)Math.Round(delta.X * RenderScaling), Position.Y + (int)Math.Round(delta.Y * RenderScaling));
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
        Opened += (_, _) =>
        {
            var screen = Screens.Primary?.WorkingArea;
            if (screen is { } area) Position = new PixelPoint(area.Right - 250, area.Bottom - 250);
            Display(engine.Current); heartbeat.Start(); CreateTray();
            if (Program.SmokeTest) { if (Program.PreviewFile != null) OpenWorkspace(Program.PreviewPage); DispatcherTimer.RunOnce(() => Close(), TimeSpan.FromSeconds(3)); }
            else OpenWorkspace(0);
        };
        Closed += (_, _) => { heartbeat.Stop(); image.Dispose(); interactions.Dispose(); tray?.Dispose(); workspace?.Close(); };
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
    private void OpenWorkspace(int page)
    {
        if (workspace == null)
        {
            workspace = new WorkspaceWindow();
            workspace.Closed += (_, _) => workspace = null;
        }
        workspace.SelectPage(page); workspace.Show(); workspace.Activate();
    }
    private void CreateTray()
    {
        var native = new NativeMenu();
        var open = new NativeMenuItem("打开猪猪"); open.Click += (_, _) => OpenWorkspace(0); native.Add(open);
        var exit = new NativeMenuItem("退出"); exit.Click += (_, _) => Close(); native.Add(exit);
        tray = new TrayIcon { ToolTipText = "PigPigMe", Menu = native, Icon = new WindowIcon(Path.Combine(assetRoot, "idle.png")) };
        tray.Clicked += (_, _) => OpenWorkspace(0);
        TrayIcon.SetIcons(Application.Current!, new TrayIcons { tray });
    }
}
