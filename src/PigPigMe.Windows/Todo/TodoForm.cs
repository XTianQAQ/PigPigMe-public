using PigPigMe.Core;
using PigPigMe.Windows.Translation;

namespace PigPigMe.Windows.Todo;

internal sealed class TodoForm : PinnableForm
{
    private readonly TodoStore store;
    private List<TodoItem> tasks;
    private TodoItem? undo;
    private readonly DataGridView grid = new() { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
        RowHeadersVisible = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BorderStyle = BorderStyle.None, AccessibleName = "待办列表" };
    private readonly Label summary = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, notice = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly AppSelect sort = new() { Width = 200, CenterText = true, AccessibleName = "排序方式" };
    private readonly AppButton undoButton = new() { Text = "撤销删除", Enabled = false };
    private readonly System.Windows.Forms.Timer deadlineTimer = new() { Interval = 30_000 };
    internal TodoForm(TodoStore store, Point anchor)
    {
        this.store = store; tasks = store.Load();
        Text = "待办清单"; AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(1000, 700); MinimumSize = new Size(790, 530);
        StartPosition = FormStartPosition.Manual; Location = anchor; IsPinned = false;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(24, 12, 24, 16) };
        foreach (var height in new[] { 54, 34, 52 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.RowStyles[2].SizeType = SizeType.AutoSize;
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.Controls.Add(new Label { Text = "待办清单", Font = AppTheme.Heading, Dock = DockStyle.Fill }, 0, 0); layout.Controls.Add(summary, 0, 1);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Padding = new Padding(0, 0, 0, 8) };
        void Button(FlowLayoutPanel bar, string text, Action action, bool primary = false)
        { var button = new AppButton { Text = text, Primary = primary }; button.Click += (_, _) => action(); bar.Controls.Add(button); }
        Button(actions, "添加待办", () => Edit(true), true); Button(actions, "编辑", () => Edit(false));
        Button(actions, "删除", Delete); actions.Controls.Add(undoButton);
        undoButton.Click += (_, _) => { if (undo != null && Commit(tasks.Append(undo).ToList(), "已撤销删除。")) { undo = null; undoButton.Enabled = false; } };
        sort.Items.AddRange(new object[] { "按优先级", "按时间" }); sort.SelectedIndex = 0; sort.SelectedIndexChanged += (_, _) => Render(); actions.Controls.Add(sort);
        layout.Controls.Add(actions, 0, 2); layout.Controls.Add(grid, 0, 3); layout.Controls.Add(notice, 0, 4);
        foreach (var column in new[] { ("优先级", 10f), ("标题", 35f), ("截止 / 周期", 35f), ("进度备注", 20f) })
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = column.Item1, FillWeight = column.Item2, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.RowTemplate.Height = 50; grid.ColumnHeadersHeight = 40; grid.EnableHeadersVisualStyles = false;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Edit(false); };
        Controls.Add(layout); layout.BringToFront(); AppTheme.Apply(this);
        grid.BackgroundColor = AppTheme.Surface; grid.GridColor = AppTheme.Border;
        grid.DefaultCellStyle = new DataGridViewCellStyle { BackColor = AppTheme.Surface, ForeColor = AppTheme.Text, SelectionBackColor = AppTheme.Selected, SelectionForeColor = AppTheme.Text, Padding = new Padding(6), Font = AppTheme.Body };
        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = AppTheme.Background, ForeColor = AppTheme.Muted, SelectionBackColor = AppTheme.Background, SelectionForeColor = AppTheme.Muted, Font = AppTheme.Small, Padding = new Padding(6) };
        notice.Font = AppTheme.Small; notice.Text = store.RecoveryNotice ?? "距截止：≤2天红 · ≤5天黄 · >5天绿；逾期红，无截止时间不着色。";
        deadlineTimer.Tick += (_, _) => { if (WindowState != FormWindowState.Minimized) RefreshDeadlineColors(); };
        Activated += (_, _) => RefreshDeadlineColors();
        deadlineTimer.Start();
        Render();
    }
    private TodoItem? Selected => grid.CurrentRow?.Tag as TodoItem;
    private void Render()
    {
        var id = Selected?.Id; grid.Rows.Clear();
        foreach (var task in TodoItem.Sort(tasks, sort.SelectedIndex == 1))
        {
            var row = grid.Rows[grid.Rows.Add("P" + task.Priority, task.Title, task.ScheduleLabel, task.Progress)]; row.Tag = task;
            foreach (DataGridViewCell cell in row.Cells) cell.ToolTipText = cell.Value?.ToString();
            if (task.Id == id) grid.CurrentCell = row.Cells[0];
        }
        if (grid.CurrentCell == null && grid.Rows.Count > 0) grid.CurrentCell = grid.Rows[0].Cells[0];
        RefreshDeadlineColors();
        summary.Text = tasks.Count == 0 ? "暂无待办，点击“添加待办”开始。" : $"共 {tasks.Count} 项待办";
    }
    private void RefreshDeadlineColors()
    {
        var now = DateTime.Now;
        foreach (DataGridViewRow row in grid.Rows)
        {
            var task = (TodoItem)row.Tag!;
            var urgency = task.DeadlineUrgency(now);
            var cell = row.Cells[2];
            cell.Style.ForeColor = urgency switch
            {
                TodoDeadlineUrgency.WithinTwoDays => AppTheme.Error,
                TodoDeadlineUrgency.WithinFiveDays => AppTheme.Warning,
                TodoDeadlineUrgency.Later => AppTheme.Accent,
                _ => AppTheme.Text
            };
            cell.Style.SelectionForeColor = cell.Style.ForeColor;
            var hint = urgency switch
            {
                TodoDeadlineUrgency.WithinTwoDays => task.TimeUntilDeadline(now) < TimeSpan.Zero ? "已逾期" : "2天内截止",
                TodoDeadlineUrgency.WithinFiveDays => "5天内截止",
                TodoDeadlineUrgency.Later => "距截止超过5天",
                _ => ""
            };
            cell.Value = task.ScheduleLabel + (hint.Length > 0 ? " · " + hint : "");
            cell.ToolTipText = cell.Value.ToString();
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { deadlineTimer.Stop(); deadlineTimer.Dispose(); }
        base.Dispose(disposing);
    }
    private bool Commit(List<TodoItem> candidate, string message)
    {
        var saved = false;
        Safe(() => { store.Save(candidate); tasks = candidate; Render(); notice.Text = message; saved = true; }); return saved;
    }
    private void Edit(bool adding)
    {
        var item = adding ? new TodoItem() : Selected; if (item == null) { notice.Text = "请先选择一项待办。"; return; }
        using var editor = new TodoEditor(item, adding);
        if (editor.ShowDialog(this) != DialogResult.OK) return;
        var candidate = tasks.Select(t => t.Id == item.Id ? editor.Result : t).ToList(); if (adding) candidate.Add(editor.Result);
        Commit(candidate, "已保存到本机。");
    }
    private void Delete()
    {
        if (Selected is not { } item) return;
        if (Commit(tasks.Where(t => t.Id != item.Id).ToList(), "已删除；可点击“撤销删除”。")) { undo = item; undoButton.Enabled = true; }
    }
    private void Safe(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or FormatException or ArgumentException or System.ComponentModel.Win32Exception)
        { notice.Text = "操作失败，未保存更改。"; AppDialog.Show(error.Message, "待办清单", this); }
    }
}
