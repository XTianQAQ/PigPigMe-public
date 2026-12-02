using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using PigPigMe.Core;
using System.Globalization;
namespace PigPigMe.Desktop;
internal sealed partial class WorkspaceWindow
{
    private readonly StackPanel todoRows = new() { Spacing = 8 };
    private bool sortTodosByDeadline;
    private TodoItem? deletedTodo;
    private Button? undoTodoButton;
    private static readonly Geometry AddTodoIcon = Geometry.Parse("M12,4 V20 M4,12 H20");
    private static readonly Geometry UndoTodoIcon = Geometry.Parse("M9,4 L3,10 L9,16 M4,10 H14 Q21,10 21,18");
    private readonly Dictionary<TodoItem, TextBlock> deadlineLabels = [];
    private void UpdateTodoUrgencies()
    {
        foreach (var (item, label) in deadlineLabels)
            label.Foreground = new SolidColorBrush(Color.Parse(item.DeadlineUrgency(DateTime.Now) switch {
                TodoDeadlineUrgency.WithinTwoDays => "#F0ACAC", TodoDeadlineUrgency.WithinFiveDays => "#F1C985",
                TodoDeadlineUrgency.Later => "#A6E3C6", _ => "#ADBAC8" }));
    }
    private Control BuildTodos()
    {
        var addTodo = PracticeIcon(AsyncButton("添加待办", () => EditTodo(null)), AddTodoIcon, active: true);
        undoTodoButton = PracticeIcon(ActionButton("撤销删除", () =>
        {
            Writable();
            if (deletedTodo is not { } item) return;
            SaveTodos(tasks.Append(item).ToList());
            deletedTodo = null;
            undoTodoButton!.IsEnabled = false;
        }), UndoTodoIcon);
        undoTodoButton.IsEnabled = false;

        var sortLabel = Text("按优先级");
        sortLabel.VerticalAlignment = VerticalAlignment.Center;
        sortLabel.TextWrapping = TextWrapping.NoWrap;
        var chevron = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M1,1 L5,5 9,1"), Stroke = Brush.Parse("#ADBAC8"),
            StrokeThickness = 1.5, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
            VerticalAlignment = VerticalAlignment.Center
        };
        var sortContent = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
        sortContent.Children.Add(sortLabel);
        Grid.SetColumn(chevron, 1);
        sortContent.Children.Add(chevron);

        var sortMenu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        var sort = new Button
        {
            Content = sortContent, Flyout = sortMenu, MinWidth = 132,
            FontWeight = FontWeight.Medium, HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(sort, "排序方式：按优先级");
        foreach (var (label, byDeadline) in new[] { ("按优先级", false), ("按截止时间", true) })
        {
            var item = new MenuItem { Header = label, ToggleType = MenuItemToggleType.Radio };
            sortMenu.Opening += (_, _) => item.IsChecked = sortTodosByDeadline == byDeadline;
            item.Click += (_, _) =>
            {
                sortTodosByDeadline = byDeadline;
                sortLabel.Text = label;
                AutomationProperties.SetName(sort, $"排序方式：{label}");
                RefreshTodos();
            };
            sortMenu.Items.Add(item);
        }

        foreach (var button in new[] { addTodo, undoTodoButton, sort })
            button.Classes.Add("todo-toolbar-action");
        RefreshTodos();
        return WorkspacePage(Column(Row(addTodo, undoTodoButton, sort),
            Text("P0–P4 优先级 · 截止时间按本机时区计算 · 周期规则随数据保留", true), todoRows));
    }
    private void SaveTodos(List<TodoItem> next)
    {
        todoStore.Save(next);
        tasks = next;
        RefreshTodos();
    }

    private void UpdateTodo(TodoItem updated)
    {
        Writable();
        SaveTodos(tasks.Select(t => t.Id == updated.Id ? updated : t).ToList());
    }

    private void RefreshTodos()
    {
        todoRows.Children.Clear(); deadlineLabels.Clear();
        foreach (var item in TodoItem.Sort(tasks, sortTodosByDeadline).OrderByDescending(t => t.PinOrder))
        {
            var urgency = item.DeadlineUrgency(DateTime.Now);
            var date = Text(item.ScheduleLabel); deadlineLabels[item] = date;
            date.Foreground = new SolidColorBrush(Color.Parse(urgency switch {
                TodoDeadlineUrgency.WithinTwoDays => "#F0ACAC", TodoDeadlineUrgency.WithinFiveDays => "#F1C985",
                TodoDeadlineUrgency.Later => "#A6E3C6", _ => "#ADBAC8" }));
            var title = Text($"P{item.Priority} · {item.Title}");
            if (item.IsCompleted) title.TextDecorations = TextDecorations.Strikethrough;
            var body = new StackPanel { Spacing = 3, Children = { title, date } };
            if (!string.IsNullOrWhiteSpace(item.Progress)) body.Children.Add(Text(item.Progress, true));
            bool pinned = item.PinOrder > 0;
            var actions = Row(
                PracticeIcon(AsyncButton("编辑", () => EditTodo(item)), EditIcon),
                PracticeIcon(ActionButton(pinned ? "取消置顶" : "置顶", () =>
                    UpdateTodo(item with { PinOrder = pinned ? 0 : checked(tasks.Max(t => t.PinOrder) + 1) })), PinIcon, pinned),
                PracticeIcon(ActionButton(item.IsCompleted ? "撤销完成" : "完成", () =>
                    UpdateTodo(item with { IsCompleted = !item.IsCompleted })), CompleteIcon, item.IsCompleted),
                PracticeIcon(AsyncButton("删除", async () =>
                {
                    Writable();
                    if (!await Confirm("删除这条待办？删除后可以撤销。")) return;
                    SaveTodos(tasks.Where(t => t.Id != item.Id).ToList());
                    deletedTodo = item;
                    undoTodoButton!.IsEnabled = true;
                }), RemoveIcon));
            actions.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            grid.Children.Add(body); Grid.SetColumn(actions, 1); grid.Children.Add(actions);
            todoRows.Children.Add(new Border { Padding = new Thickness(12, 6), CornerRadius = new CornerRadius(8), Background = Brush.Parse("#1D242D"), Child = grid });
        }
        if (tasks.Count == 0) todoRows.Children.Add(Text("还没有待办。添加第一条任务，猪猪陪你记住它。", true));
    }
    private async Task EditTodo(TodoItem? old)
    {
        Writable();
        var title = Input("任务标题", old?.Title);
        var progress = Input("当前进度", old?.Progress); progress.AcceptsReturn = true; progress.MinHeight = 70;
        var priority = new ComboBox { ItemsSource = new[] { "P0", "P1", "P2", "P3", "P4" }, SelectedIndex = old?.Priority ?? 2 };
        var selectedDate = old?.Date;
        var selectedTime = old?.Time;
        var longTerm = new CheckBox { Content = "长期任务（无截止日期）", IsChecked = old?.IsLongTerm ?? false };
        var rules = new[] { "none", "daily", "weekly", "monthly" };
        var recurrence = new ComboBox { ItemsSource = new[] { "普通", "每日", "每周", "每月" }, SelectedIndex = Math.Max(0, Array.IndexOf(rules, old?.Recurrence ?? "none")) };
        bool IsRecurring() => recurrence.SelectedIndex > 0 && longTerm.IsChecked != true;
        var date = DeadlineButton(true);
        var time = DeadlineButton(false);

        Button DeadlineButton(bool isDate)
        {
            string Caption() => isDate
                ? selectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? (IsRecurring() ? "选择下次日期" : "选择日期（可留空）")
                : selectedTime?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? "选择时间（留空取当天结束）";
            var button = new Button { Content = Caption(), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
            var flyout = new Flyout();
            button.Flyout = flyout;
            flyout.Opening += (_, _) =>
            {
                var today = selectedDate ?? DateOnly.FromDateTime(DateTime.Today);
                var clock = selectedTime ?? TimeOnly.FromDateTime(DateTime.Now);
                var first = new DeadlineWheel(isDate ? 1 : 0, isDate ? 9999 : 23, isDate ? today.Year : clock.Hour);
                var second = new DeadlineWheel(isDate ? 1 : 0, isDate ? 12 : 59, isDate ? today.Month : clock.Minute);
                var wheels = Row(Field(isDate ? "年" : "时", first), Field(isDate ? "月" : "分", second));
                DeadlineWheel? dayWheel = null;
                if (isDate)
                {
                    dayWheel = new DeadlineWheel(1, DateTime.DaysInMonth(today.Year, today.Month), today.Day);
                    void UpdateDays() => dayWheel.SetMaximum(DateTime.DaysInMonth(first.Value, second.Value));
                    first.Changed += UpdateDays;
                    second.Changed += UpdateDays;
                    wheels.Children.Add(Field("日", dayWheel));
                }
                void Finish(bool clear)
                {
                    if (isDate) selectedDate = clear ? null : new DateOnly(first.Value, second.Value, dayWheel!.Value);
                    else selectedTime = clear ? null : new TimeOnly(first.Value, second.Value);
                    button.Content = Caption();
                    flyout.Hide();
                }
                flyout.Content = Column(wheels, Row(ActionButton("清空", () => Finish(true)), ActionButton("确定", () => Finish(false), true)));
            };
            return button;
        }
        int? weeklyDay = old?.Recurrence == "weekly" && int.TryParse(old.RecurrenceDay, out var week) ? week : null;
        int? monthlyDay = old?.Recurrence == "monthly" && int.TryParse(old.RecurrenceDay, out var month) ? month : null;
        var day = new Button { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        var dayField = Field("周期日期", day);
        var dateLabel = Text("");
        var dateField = Column(dateLabel, date);
        string DayLabel(bool weekly, int value) => weekly ? "周" + "日一二三四五六"[value] : value + " 日";
        void RefreshRule()
        {
            bool weekly = recurrence.SelectedIndex == 2;
            var value = weekly ? weeklyDay : monthlyDay;
            day.Content = value.HasValue ? DayLabel(weekly, value.Value) : weekly ? "选择星期" : "选择每月几日";
            dayField.IsVisible = IsRecurring() && recurrence.SelectedIndex >= 2;
            dateLabel.Text = IsRecurring() ? "下次日期" : "截止日期";
            Avalonia.Automation.AutomationProperties.SetName(date, dateLabel.Text);
            if (!selectedDate.HasValue) date.Content = IsRecurring() ? "选择下次日期" : "选择日期（可留空）";
        }
        var ruleFlyout = new Flyout();
        day.Flyout = ruleFlyout;
        ruleFlyout.Opening += (_, _) =>
        {
            bool weekly = recurrence.SelectedIndex == 2;
            var seed = selectedDate ?? DateOnly.FromDateTime(DateTime.Today);
            var wheel = new DeadlineWheel(weekly ? 0 : 1, weekly ? 6 : 31,
                weekly ? weeklyDay ?? (int)seed.DayOfWeek : monthlyDay ?? seed.Day, value => DayLabel(weekly, value));
            ruleFlyout.Content = Column(wheel, ActionButton("确定", () =>
            {
                if (weekly) weeklyDay = wheel.Value;
                else monthlyDay = wheel.Value;
                RefreshRule();
                ruleFlyout.Hide();
            }, true));
        };
        recurrence.SelectionChanged += (_, _) => RefreshRule();
        longTerm.IsCheckedChanged += (_, _) => RefreshRule();
        RefreshRule();
        var error = Text("");
        error.IsVisible = false;
        const double preferredHeight = 754;
        var screen = Screens.ScreenFromWindow(this);
        // Leave space for the macOS title bar above the client area.
        double openingHeight = screen is null ? preferredHeight
            : Math.Clamp(screen.WorkingArea.Height / screen.Scaling - 36, 1, preferredHeight);
        var dialog = new Window
        {
            Title = old == null ? "添加待办" : "编辑待办",
            Width = 540, Height = openingHeight, MinWidth = 450, MinHeight = Math.Min(540, openingHeight),
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        var save = ActionButton("保存", () => {
            try
            {
                var item = old is null ? new TodoItem() : old with { };
                item.Title = title.Text?.Trim() ?? ""; item.Priority = priority.SelectedIndex; item.Progress = progress.Text ?? "";
                item.IsLongTerm = longTerm.IsChecked == true;
                item.Date = item.IsLongTerm ? null : selectedDate;
                item.Time = item.IsLongTerm ? null : selectedTime;
                item.Recurrence = item.IsLongTerm ? "none" : rules[recurrence.SelectedIndex];
                item.RecurrenceDay = item.Recurrence switch
                {
                    "weekly" => weeklyDay?.ToString(CultureInfo.InvariantCulture),
                    "monthly" => monthlyDay?.ToString(CultureInfo.InvariantCulture),
                    _ => null
                };
                item.Validate();
                var next = tasks.Where(t => t.Id != item.Id).Append(item).ToList();
                todoStore.Save(next); tasks = next; RefreshTodos(); dialog.Close();
            }
            catch (Exception e) { error.Text = e.Message; error.IsVisible = true; }
        }, true);
        var fields = Column(Field("标题", title), Field("优先级", priority), dateField,
            Field("截止时间", time), longTerm, Field("周期", recurrence), dayField, Field("进度备注", progress));
        if (openingHeight < preferredHeight)
        {
            fields.Spacing = 8;
            foreach (var field in fields.Children.OfType<StackPanel>()) field.Spacing = 6;
        }
        var form = Page(fields);
        var actions = Row(ActionButton("取消", () => dialog.Close()), save);
        actions.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
        var footer = new Border { Padding = new Thickness(24, 8, 24, 16), Child = Column(error, actions) };
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        Grid.SetRow(footer, 1);
        layout.Children.Add(form);
        layout.Children.Add(footer);
        dialog.Content = layout;
        await dialog.ShowDialog(this);
    }
}
