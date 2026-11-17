namespace PigPigMe.Windows.Todo;

internal sealed class TodoDateField : TableLayoutPanel
{
    private readonly CheckBox enabled = new() { AccessibleName = "设置截止日期", Dock = DockStyle.Fill, CheckAlign = ContentAlignment.MiddleCenter };
    private readonly AppSelect year = Choice("截止年份"), month = Choice("截止月份"), day = Choice("截止日");
    private bool fillingDays;
    public event EventHandler? ValueChanged;
    public DateOnly? Value => enabled.Checked ? new DateOnly((int)year.Items[year.SelectedIndex], month.SelectedIndex + 1, day.SelectedIndex + 1) : null;

    public TodoDateField(DateOnly? value)
    {
        var selected = value ?? DateOnly.FromDateTime(DateTime.Now);
        Configure(this, enabled, year, month, day);
        year.Items.AddRange(Enumerable.Range(1900, 201).Append(selected.Year).Distinct().Order().Cast<object>());
        month.Items.AddRange(Enumerable.Range(1, 12).Select(n => (object)$"{n}月"));
        year.SelectedIndex = year.Items.IndexOf(selected.Year); month.SelectedIndex = selected.Month - 1;
        FillDays(selected.Day);
        void Changed(object? sender, EventArgs e) { FillDays(day.SelectedIndex + 1); ValueChanged?.Invoke(this, EventArgs.Empty); }
        year.SelectedIndexChanged += Changed; month.SelectedIndexChanged += Changed;
        day.SelectedIndexChanged += (_, _) => { if (!fillingDays) ValueChanged?.Invoke(this, EventArgs.Empty); };
        enabled.Checked = value.HasValue;
        void Availability() => year.Enabled = month.Enabled = day.Enabled = enabled.Checked;
        enabled.CheckedChanged += (_, _) => { Availability(); ValueChanged?.Invoke(this, EventArgs.Empty); };
        Availability();
    }
    private void FillDays(int requested)
    {
        var count = DateTime.DaysInMonth((int)year.Items[year.SelectedIndex], month.SelectedIndex + 1);
        fillingDays = true;
        try
        {
            day.SelectedIndex = -1; day.Items.Clear();
            day.Items.AddRange(Enumerable.Range(1, count).Select(n => (object)$"{n}日"));
            day.SelectedIndex = Math.Clamp(requested, 1, count) - 1;
        }
        finally { fillingDays = false; }
    }
    internal static AppSelect Choice(string name) => new() { MaxVisibleItems = 5, AccessibleName = name, Dock = DockStyle.Fill, Margin = new Padding(2, 0, 2, 0) };
    internal static void Configure(TableLayoutPanel panel, CheckBox enabled, params AppSelect[] choices)
    {
        panel.ColumnCount = choices.Length + 1; panel.RowCount = 1;
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
        panel.Controls.Add(enabled, 0, 0);
        for (var i = 0; i < choices.Length; i++)
        {
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / choices.Length));
            panel.Controls.Add(choices[i], i + 1, 0);
        }
    }
}

internal sealed class TodoTimeField : TableLayoutPanel
{
    private readonly CheckBox enabled = new() { AccessibleName = "设置截止时间", Dock = DockStyle.Fill, CheckAlign = ContentAlignment.MiddleCenter };
    private readonly AppSelect hour = TodoDateField.Choice("截止小时"), minute = TodoDateField.Choice("截止分钟");
    private readonly TimeOnly initial;
    public TimeOnly? Value => !enabled.Checked ? null : hour.SelectedIndex == initial.Hour && minute.SelectedIndex == initial.Minute
        ? initial : new TimeOnly(hour.SelectedIndex, minute.SelectedIndex);

    public TodoTimeField(TimeOnly? value)
    {
        var now = DateTime.Now;
        initial = value ?? new TimeOnly(now.Hour, now.Minute);
        TodoDateField.Configure(this, enabled, hour, minute);
        hour.Items.AddRange(Enumerable.Range(0, 24).Select(n => (object)$"{n:00}时"));
        minute.Items.AddRange(Enumerable.Range(0, 60).Select(n => (object)$"{n:00}分"));
        hour.SelectedIndex = initial.Hour; minute.SelectedIndex = initial.Minute; enabled.Checked = value.HasValue;
        void Availability() => hour.Enabled = minute.Enabled = enabled.Checked;
        enabled.CheckedChanged += (_, _) => Availability(); Availability();
    }
}
