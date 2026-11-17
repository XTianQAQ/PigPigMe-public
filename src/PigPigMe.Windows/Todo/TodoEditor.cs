using System.Globalization;
using PigPigMe.Core;
using PigPigMe.Windows.Translation;

namespace PigPigMe.Windows.Todo;

internal sealed class TodoEditor : PinnableForm
{
    private readonly TextBox title = new(), progress = new();
    private readonly TodoDateField date;
    private readonly TodoTimeField time;
    private readonly AppSelect priority = Select("P0", "P1", "P2", "P3", "P4"),
        type = Select("普通任务", "长期任务", "周期任务"), recurrence = Select("每天", "每周", "每月"), day = Select();
    private readonly Label error = new() { Dock = DockStyle.Fill, AutoEllipsis = true };
    public TodoItem Result { get; private set; }

    internal TodoEditor(TodoItem item, bool adding)
    {
        Result = item with { }; Text = adding ? "添加待办" : "编辑待办";
        date = new TodoDateField(item.Date); time = new TodoTimeField(item.Time);
        AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(660, 740); MinimumSize = new Size(620, 520); StartPosition = FormStartPosition.CenterParent;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(24, 12, 24, 16) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = Text, Font = AppTheme.Heading, Dock = DockStyle.Fill });
        var scroll = new AppScrollPanel { Dock = DockStyle.Fill };
        var fields = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120)); fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        void Field(string label, Control input)
        {
            var row = fields.RowCount++; fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
            fields.Controls.Add(new Label { Text = label, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, row);
            input.AccessibleName = label; input.Dock = DockStyle.Fill;
            if (input is TextBox)
            {
                var host = new AppSurface { Dock = DockStyle.Fill, Padding = new Padding(12, 10, 12, 6), Margin = new Padding(0, 5, 0, 5) };
                host.Controls.Add(input); fields.Controls.Add(host, 1, row);
            }
            else { input.Margin = new Padding(0, 5, 0, 5); fields.Controls.Add(input, 1, row); }
        }
        Field("标题 *", title); Field("优先级", priority); Field("进度备注", progress); Field("任务类型", type);
        Field("截止日期", date); Field("截止时间", time); Field("重复周期", recurrence); Field("周期日期", day);
        scroll.Content.Controls.Add(fields); layout.Controls.Add(scroll, 0, 1); layout.Controls.Add(error, 0, 2);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var save = new AppButton { Text = "保存", Primary = true }; var cancel = new AppButton { Text = "取消", DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(save); buttons.Controls.Add(cancel); layout.Controls.Add(buttons, 0, 3); Controls.Add(layout); layout.BringToFront();
        AcceptButton = save; CancelButton = cancel;
        title.Text = item.Title; progress.Text = item.Progress;
        priority.SelectedIndex = item.Priority;
        type.SelectedIndex = item.IsLongTerm ? 1 : item.Recurrence != "none" ? 2 : 0;
        recurrence.SelectedIndex = item.Recurrence switch { "daily" => 0, "monthly" => 2, _ => 1 };
        void FillDays()
        {
            day.SelectedIndex = -1; day.Items.Clear();
            day.Items.AddRange(recurrence.SelectedIndex == 2 ? Enumerable.Range(1, 31).Select(x => (object)$"{x}号") : new object[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" });
            day.SelectedIndex = recurrence.SelectedIndex == 2 ? 0 : 5;
        }
        void Visibility()
        {
            date.Enabled = type.SelectedIndex == 0; time.Enabled = date.Enabled && date.Value.HasValue;
            recurrence.Enabled = type.SelectedIndex == 2; day.Enabled = recurrence.Enabled && recurrence.SelectedIndex != 0;
        }
        FillDays();
        if (int.TryParse(item.RecurrenceDay, out var d)) day.SelectedIndex = Math.Clamp(recurrence.SelectedIndex == 2 ? d - 1 : d, 0, day.Items.Count - 1);
        type.SelectedIndexChanged += (_, _) => Visibility(); recurrence.SelectedIndexChanged += (_, _) => { FillDays(); Visibility(); }; Visibility();
        date.ValueChanged += (_, _) => Visibility();
        save.Click += (_, _) =>
        {
            try
            {
                var candidate = item with { Title = title.Text.Trim(), Priority = priority.SelectedIndex, Progress = progress.Text.Trim(),
                    IsLongTerm = type.SelectedIndex == 1, Date = null, Time = null, Recurrence = "none", RecurrenceDay = null };
                if (type.SelectedIndex == 0)
                {
                    candidate.Date = date.Value;
                    candidate.Time = candidate.Date.HasValue ? time.Value : null;
                }
                if (type.SelectedIndex == 2)
                {
                    candidate.Recurrence = new[] { "daily", "weekly", "monthly" }[recurrence.SelectedIndex];
                    var selectedDay = recurrence.SelectedIndex == 2 ? day.SelectedIndex + 1 : day.SelectedIndex;
                    candidate.RecurrenceDay = recurrence.SelectedIndex == 0 ? null : selectedDay.ToString(CultureInfo.InvariantCulture);
                    // Preserve the current occurrence when editing an unchanged recurrence.
                    candidate.Date = item.Recurrence == candidate.Recurrence && item.RecurrenceDay == candidate.RecurrenceDay ? item.Date :
                        TodoItem.NextDate(candidate.Recurrence, selectedDay, DateOnly.FromDateTime(DateTime.Now));
                }
                candidate.Validate(); Result = candidate; DialogResult = DialogResult.OK;
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentOutOfRangeException)
            { error.Text = e.Message; }
        };
        AppTheme.Apply(this); error.ForeColor = AppTheme.Error;
    }
    private static AppSelect Select(params object[] items) { var select = new AppSelect { MaxVisibleItems = 5 }; select.Items.AddRange(items); return select; }
}
