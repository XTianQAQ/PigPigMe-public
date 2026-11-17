using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using PigPigMe.Core;
using System.Globalization;
namespace PigPigMe.Desktop;
internal sealed partial class WorkspaceWindow
{
    private readonly StackPanel todoRows = new() { Spacing = 8 };
    private readonly ComboBox todoSort = new() { ItemsSource = new[] { "按优先级", "按截止时间" }, SelectedIndex = 0, MinWidth = 150 };
    private List<TodoItem>? undoTasks;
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
        todoSort.SelectionChanged += (_, _) => RefreshTodos();
        RefreshTodos();
        return Page(Column(Row(ActionButton("添加待办", () => _ = GuardAsync(() => EditTodo(null)), true),
            ActionButton("撤销删除", () => { Writable(); if (undoTasks == null) return; todoStore.Save(undoTasks); tasks = undoTasks; undoTasks = null; RefreshTodos(); }), todoSort),
            Text("P0–P4 优先级 · 截止时间按本机时区计算 · 周期规则随数据保留", true), todoRows));
    }
    private void RefreshTodos()
    {
        todoRows.Children.Clear(); deadlineLabels.Clear();
        foreach (var item in TodoItem.Sort(tasks, todoSort.SelectedIndex == 1))
        {
            var urgency = item.DeadlineUrgency(DateTime.Now);
            var date = Text(item.ScheduleLabel); deadlineLabels[item] = date;
            date.Foreground = new SolidColorBrush(Color.Parse(urgency switch {
                TodoDeadlineUrgency.WithinTwoDays => "#F0ACAC", TodoDeadlineUrgency.WithinFiveDays => "#F1C985",
                TodoDeadlineUrgency.Later => "#A6E3C6", _ => "#ADBAC8" }));
            var body = Column(Text($"P{item.Priority} · {item.Title}"), date, Text(item.Progress, true));
            var actions = Row(ActionButton("编辑", () => _ = GuardAsync(() => EditTodo(item))),
                AsyncButton("删除", async () => {
                    Writable(); if (!await Confirm("删除这条待办？删除后可以撤销。")) return;
                    var next = tasks.Where(t => t.Id != item.Id).ToList(); todoStore.Save(next); undoTasks = tasks; tasks = next; RefreshTodos();
                }));
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            grid.Children.Add(body); Grid.SetColumn(actions, 1); grid.Children.Add(actions);
            todoRows.Children.Add(new Border { Padding = new Thickness(16), CornerRadius = new CornerRadius(8), Background = Brush.Parse("#1D242D"), Child = grid });
        }
        if (tasks.Count == 0) todoRows.Children.Add(Text("还没有待办。添加第一条任务，猪猪陪你记住它。", true));
    }
    private async Task EditTodo(TodoItem? old)
    {
        Writable();
        var title = Input("任务标题", old?.Title);
        var progress = Input("当前进度", old?.Progress); progress.AcceptsReturn = true; progress.MinHeight = 70;
        var priority = new ComboBox { ItemsSource = new[] { "P0", "P1", "P2", "P3", "P4" }, SelectedIndex = old?.Priority ?? 2 };
        var date = Input("yyyy-MM-dd，留空无截止日期", old?.Date?.ToString("yyyy-MM-dd"));
        var time = Input("HH:mm，留空取当天结束", old?.Time?.ToString("HH:mm"));
        var longTerm = new CheckBox { Content = "长期任务（无截止日期）", IsChecked = old?.IsLongTerm ?? false };
        var rules = new[] { "none", "daily", "weekly", "monthly" };
        var recurrence = new ComboBox { ItemsSource = new[] { "普通", "每日", "每周", "每月" }, SelectedIndex = Math.Max(0, Array.IndexOf(rules, old?.Recurrence ?? "none")) };
        var day = Input("每周：0=周日…6=周六；每月：1–31", old?.RecurrenceDay);
        var error = Text("");
        var dialog = new Window { Title = old == null ? "添加待办" : "编辑待办", Width = 540, Height = 690, MinWidth = 450, MinHeight = 540, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var save = ActionButton("保存", () => {
            try
            {
                var item = old is null ? new TodoItem() : old with { };
                item.Title = title.Text?.Trim() ?? ""; item.Priority = priority.SelectedIndex; item.Progress = progress.Text ?? "";
                item.IsLongTerm = longTerm.IsChecked == true;
                item.Date = item.IsLongTerm || string.IsNullOrWhiteSpace(date.Text) ? null : DateOnly.ParseExact(date.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                item.Time = item.IsLongTerm || string.IsNullOrWhiteSpace(time.Text) ? null : TimeOnly.ParseExact(time.Text.Trim(), "HH:mm", CultureInfo.InvariantCulture);
                item.Recurrence = item.IsLongTerm ? "none" : rules[recurrence.SelectedIndex];
                item.RecurrenceDay = item.Recurrence is "weekly" or "monthly" ? day.Text?.Trim() : null;
                item.Validate();
                var next = tasks.Where(t => t.Id != item.Id).Append(item).ToList();
                todoStore.Save(next); tasks = next; RefreshTodos(); dialog.Close();
            }
            catch (Exception e) { error.Text = e.Message; }
        }, true);
        dialog.Content = Page(Column(Field("标题", title), Field("优先级", priority), Field("截止日期", date),
            Field("截止时间", time), longTerm, Field("周期", recurrence), Field("周期日期", day), Field("进度备注", progress), error, Row(ActionButton("取消", () => dialog.Close()), save)));
        await dialog.ShowDialog(this);
    }
}
