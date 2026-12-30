using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PigPigMe.Desktop;

if (!OperatingSystem.IsMacOS()) return 0;
var temp = Directory.CreateTempSubdirectory("pig-workspace-");
bool passed = false;
_ = Task.Run(() =>
{
    if (SpinWait.SpinUntil(() => Application.Current?.ApplicationLifetime != null, TimeSpan.FromSeconds(5)))
        Dispatcher.UIThread.Post(CheckWorkspace, DispatcherPriority.Background);
});
async void CheckWorkspace()
{
    var desktop = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
    try
    {
        var pet = desktop.MainWindow!;
        var workspace = desktop.Windows.Single(w => w.Title == "猪猪 · 比赛与补题");
        var sync = workspace.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "同步"));
        if (sync.ContextMenu == null || pet.ContextMenu == null) throw new Exception("右键菜单缺失。");
        CheckMenu(sync, sync.ContextMenu, "sync");
        CheckMenu(pet, pet.ContextMenu, "pet");
        var update = workspace.GetVisualDescendants().OfType<Button>()
            .Single(b => AutomationProperties.GetName(b) == "检查更新");
        void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click(update);
        var dialog = desktop.Windows.Single(w => w.Title == "软件更新");
        Console.WriteLine($"update modal={dialog.IsDialog}, repeat enabled={update.IsEnabled}, pet theme={pet.ContextMenu?.Classes.Contains("pet-menu")}");
        if (dialog.IsDialog || !update.IsEnabled) throw new Exception("更新窗口阻塞了主窗口或无法再次唤起。");
        dialog.WindowState = WindowState.Minimized;
        await Task.Delay(250);
        Click(update);
        await Task.Delay(250);
        if (dialog.WindowState == WindowState.Minimized) throw new Exception("无法恢复最小化的更新窗口。");
        if (desktop.Windows.Single(w => w.Title == "软件更新") != dialog) throw new Exception("重复打开了更新窗口。");
        Click(workspace.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "待办清单")));
        if (workspace.Title != "猪猪 · 待办清单") throw new Exception("无法切换页面。");
        dialog.Close();
        Click(update);
        if (desktop.Windows.Count(w => w.Title == "软件更新") != 1) throw new Exception("关闭后无法重新打开更新窗口。");
        workspace.Close();
        if (desktop.Windows.Any(w => w.Title == "软件更新")) throw new Exception("主页关闭后更新窗口仍在。");
        passed = true;
    }
    catch (Exception error) { Console.Error.WriteLine(error); }
}
void CheckMenu(Control target, ContextMenu menu, string name)
{
    menu.Open(target);
    try
    {
        menu.UpdateLayout();
        if (!menu.IsOpen || menu.Background?.ToString() != "#ff1b242c" ||
            menu.Items.OfType<MenuItem>().Any(item => item.Foreground?.ToString() is not ("#ffedf2f7" or "#ffb7f0d7")))
            throw new Exception($"菜单状态错误 {name} open={menu.IsOpen} {menu.Background} {menu.Items.OfType<MenuItem>().First().Foreground}");
        if (args.Length > 0)
        {
            var size = PixelSize.FromSize(menu.Bounds.Size, 1);
            using var image = new RenderTargetBitmap(size, new Vector(96, 96));
            image.Render(menu);
            image.Save(Path.Combine(args[0], name + ".png"));
        }
    }
    finally { menu.Close(); }
}
try
{
    typeof(App).Assembly.EntryPoint!.Invoke(null, [new[] { "--smoke-test", "--data-directory",
        Path.Combine(temp.FullName, "profile"), "--render-preview", Path.Combine(temp.FullName, "preview.png") }]);
    return passed ? 0 : 1;
}
finally { temp.Delete(true); }
