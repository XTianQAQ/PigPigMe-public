using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using PigPigMe.Core;
using System.Diagnostics;

namespace PigPigMe.Desktop;
internal sealed partial class WorkspaceWindow : Window
{
    private static readonly Geometry PigIcon = Geometry.Parse(
        "M4,9 L3,4 L8,6 Q12,4.5 16,6 L21,4 L20,9 Q22,11 22,14 Q22,20 12,20 Q2,20 2,14 Q2,11 4,9 Z " +
        "M7.5,10 V10.2 M16.5,10 V10.2 " +
        "M8,14.5 C8,12.8 9.5,12 12,12 C14.5,12 16,12.8 16,14.5 C16,16.2 14.5,17 12,17 C9.5,17 8,16.2 8,14.5 Z " +
        "M10.7,14.5 V14.7 M13.3,14.5 V14.7");
    private readonly (string Title, Control Body)[] pages;
    private readonly Button[] pageLinks;
    private readonly ContentControl pageBody = new();
    private readonly TextBlock status = new() { Classes = { "secondary" }, TextWrapping = TextWrapping.Wrap };
    private int selectedPage = -1;
    private readonly TrainingStore trainingStore = new(Program.DataFolder);
    private readonly TodoStore todoStore = new(Program.DataFolder);
    private TrainingData data = new();
    private List<TodoItem> tasks = [];
    private bool loadFailed;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? translationCancellation;
    private readonly DispatcherTimer deadlineTimer = new() { Interval = TimeSpan.FromSeconds(30) };

    private readonly PetWindow pet;

    public WorkspaceWindow(PetWindow pet)
    {
        this.pet = pet;
        Title = "PigPigMe · 猪猪"; Width = 1080; Height = 760; MinWidth = 860; MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        try { data = trainingStore.Load(); tasks = todoStore.Load(); }
        catch (Exception e) { loadFailed = true; status.Text = "读取数据失败，已禁止写入：" + e.Message; }
        pages =
        [
            ("比赛与补题", BuildTraining()),
            ("待办清单", BuildTodos()),
            ("文字翻译", BuildTranslation()),
            ("设置", BuildSettings())
        ];
        pageLinks = pages.Select((page, index) =>
        {
            var button = ActionButton(page.Title, () => SelectPage(index));
            button.Classes.Add("workspace-link");
            return button;
        }).ToArray();

        var segments = new Border { Classes = { "workspace-segments" }, HorizontalAlignment = HorizontalAlignment.Left,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 }.With(pageLinks) };
        var header = new DockPanel();
        if (OperatingSystem.IsMacOS())
        {
            var restorePet = PracticeIcon(ActionButton("显示猪猪", pet.ShowPet), PigIcon);
            restorePet.Classes.Add("workspace-action");
            restorePet.Bind(IsEnabledProperty, new Binding("!IsVisible") { Source = pet });
            var actions = Row(restorePet, BuildUpdateButton());
            actions.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(actions, Dock.Right);
            header.Children.Add(actions);
        }
        header.Children.Add(segments);
        var navigation = new Border { Classes = { "workspace-navigation" }, Child = header };
        status.Margin = new Thickness(0, 8, 0, 0);
        status.IsVisible = !string.IsNullOrWhiteSpace(status.Text);
        status.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty) status.IsVisible = !string.IsNullOrWhiteSpace(status.Text);
        };

        var layout = new DockPanel { Margin = new Thickness(28, 6, 28, 16) };
        DockPanel.SetDock(navigation, Dock.Top);
        DockPanel.SetDock(status, Dock.Bottom);
        layout.Children.Add(navigation);
        layout.Children.Add(status);
        layout.Children.Add(pageBody);
        Content = layout;
        SelectPage(0);
        deadlineTimer.Tick += (_, _) => UpdateTodoUrgencies(); deadlineTimer.Start();
        trainingRefreshTimer.Tick += async (_, _) => await RefreshTrainingWhenVisible();
        Opened += (_, _) =>
        {
            UpdateTrainingRefresh();
            if (updateButton != null) _ = InitializeUpdates();
        };
        if (OperatingSystem.IsMacOS()) Deactivated += (_, _) => Topmost = false;
        Closed += (_, _) =>
        {
            MacWindow.SetDockIconVisible(false);
            lifetime.Cancel(); translationCancellation?.Cancel(); deadlineTimer.Stop(); trainingRefreshTimer.Stop(); lifetime.Dispose();
        };
        if (Program.PreviewFile is { } path)
            Opened += (_, _) => DispatcherTimer.RunOnce(() =>
            {
                using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
                bitmap.Render(this); bitmap.Save(path);
            }, TimeSpan.FromSeconds(1));
    }

    internal void ShowPage(int page)
    {
        SelectPage(page);
        MacWindow.ShowOnCurrentSpace(this);
    }

    private void SelectPage(int page)
    {
        if ((uint)page >= (uint)pages.Length) page = 0;
        if (selectedPage == page) return;
        if (selectedPage >= 0) SetNavigationSelection(pageLinks[selectedPage], false);
        selectedPage = page;
        SetNavigationSelection(pageLinks[page], true);
        var (title, body) = pages[page];
        pageBody.Content = body;
        Title = $"猪猪 · {title}";
        if (IsVisible) UpdateTrainingRefresh();
    }

    private static void SetNavigationSelection(Button button, bool selected)
    {
        button.Classes.Set("selected", selected);
        AutomationProperties.SetItemStatus(button, selected ? "当前页面" : "");
    }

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
    private static Control WorkspacePage(Control content) => new ScrollViewer { Content = content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    private static Control Page(Control content) => new ScrollViewer { Content = content, Padding = new Thickness(24), HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    private static void OpenUrl(string url) => Process.Start(new ProcessStartInfo(TrainingIdentity.SafeUrl(url)) { UseShellExecute = true });
}
internal static class PanelExtensions
{
    public static StackPanel With(this StackPanel panel, params Control[] controls)
    { foreach (var item in controls) panel.Children.Add(item); return panel; }
}
