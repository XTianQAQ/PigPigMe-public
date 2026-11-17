using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using PigPigMe.Core;
using PigPigMe.Portable;
using System.Diagnostics;
using System.Globalization;

namespace PigPigMe.Desktop;
internal sealed partial class WorkspaceWindow : Window
{
    private readonly TabControl tabs = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24, 8, 24, 16) };
    private readonly TrainingStore trainingStore = new(Program.DataFolder);
    private readonly TodoStore todoStore = new(Program.DataFolder);
    private TrainingData data = new();
    private List<TodoItem> tasks = [];
    private bool loadFailed;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? translationCancellation;
    private readonly DispatcherTimer deadlineTimer = new() { Interval = TimeSpan.FromSeconds(30) };

    public WorkspaceWindow()
    {
        Title = "PigPigMe · 猪猪"; Width = 1080; Height = 760; MinWidth = 860; MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        try { data = trainingStore.Load(); tasks = todoStore.Load(); }
        catch (Exception e) { loadFailed = true; status.Text = "读取数据失败，已禁止写入：" + e.Message; }
        var header = new TextBlock { Text = "猪猪陪你一起进步", FontSize = 26, FontWeight = FontWeight.SemiBold, Margin = new Thickness(24, 22, 24, 16) };
        tabs.Items.Add(new TabItem { Header = "比赛与补题", Content = BuildTraining() });
        tabs.Items.Add(new TabItem { Header = "待办清单", Content = BuildTodos() });
        tabs.Items.Add(new TabItem { Header = "文字翻译", Content = BuildTranslation() });
        tabs.Items.Add(new TabItem { Header = "设置与迁移", Content = BuildSettings() });
        var layout = new DockPanel(); DockPanel.SetDock(header, Dock.Top); layout.Children.Add(header);
        DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status); layout.Children.Add(tabs); Content = layout;
        deadlineTimer.Tick += (_, _) => UpdateTodoUrgencies(); deadlineTimer.Start();
        Closed += (_, _) => { lifetime.Cancel(); translationCancellation?.Cancel(); deadlineTimer.Stop(); screenshot.Source = null; screenshotBitmap?.Dispose(); lifetime.Dispose(); };
        if (Program.PreviewFile is { } path)
            Opened += (_, _) => DispatcherTimer.RunOnce(() =>
            {
                using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
                bitmap.Render(this); bitmap.Save(path);
            }, TimeSpan.FromSeconds(1));
    }
    public void SelectPage(int page) => tabs.SelectedIndex = page;
    private void Writable() { if (loadFailed) throw new InvalidOperationException("原数据无法读取，已禁止写入。请保留原文件并检查数据。"); }
    private void Guard(Action action)
    {
        try { action(); } catch (Exception e) { status.Text = e.Message; }
    }
    private async Task GuardAsync(Func<Task> action)
    {
        try { await action(); } catch (OperationCanceledException) { status.Text = "已停止。"; }
        catch (Exception e) { if (!lifetime.IsCancellationRequested) status.Text = e.Message; }
    }
    private Button ActionButton(string label, Action action, bool primary = false)
    {
        var button = new Button { Content = label };
        if (primary) button.Classes.Add("primary");
        button.Click += (_, _) => Guard(action); return button;
    }
    private Button AsyncButton(string label, Func<Task> action)
    {
        var button = new Button { Content = label };
        button.Click += async (_, _) => { button.IsEnabled = false; await GuardAsync(action); button.IsEnabled = true; }; return button;
    }
    private static StackPanel Row(params Control[] items) => new StackPanel() { Orientation = Orientation.Horizontal, Spacing = 8, Children = { } }.With(items);
    private static StackPanel Column(params Control[] items) => new StackPanel() { Spacing = 12 }.With(items);
    private static TextBlock Text(string value, bool secondary = false)
    {
        var text = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap };
        if (secondary) text.Classes.Add("secondary"); return text;
    }
    private static TextBox Input(string watermark = "", string? value = null) => new() { Watermark = watermark, Text = value };
    private static Control Field(string label, Control input)
    {
        Avalonia.Automation.AutomationProperties.SetName(input, label);
        return Column(Text(label), input);
    }
    private static Control Page(Control content) => new ScrollViewer { Content = content, Padding = new Thickness(24), HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    private static void OpenUrl(string url) => Process.Start(new ProcessStartInfo(TrainingIdentity.SafeUrl(url)) { UseShellExecute = true });
    private async Task<bool> Confirm(string message)
    {
        var dialog = new Window { Title = "确认操作", Width = 430, Height = 200, WindowStartupLocation = WindowStartupLocation.CenterOwner, CanResize = false };
        dialog.Content = new Border { Padding = new Thickness(24), Child = Column(Text(message), Row(
            ActionButton("取消", () => dialog.Close(false)), ActionButton("确认", () => dialog.Close(true), true))) };
        return await dialog.ShowDialog<bool>(this);
    }
}
internal static class PanelExtensions
{
    public static StackPanel With(this StackPanel panel, params Control[] controls)
    { foreach (var item in controls) panel.Children.Add(item); return panel; }
}
