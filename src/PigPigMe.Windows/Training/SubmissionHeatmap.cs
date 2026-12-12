using System.Drawing.Drawing2D;
using System.Globalization;

namespace PigPigMe.Windows.Training;

internal readonly record struct SubmissionDay(int Submissions, int AcceptedProblems);

internal sealed class SubmissionHeatmap : Control
{
    private const int Weeks = 53;
    private const int WeekLength = 7;
    internal static readonly Color PanelColor = Color.FromArgb(0x0D, 0x11, 0x17);
    private static readonly Color LabelColor = Color.FromArgb(0xE6, 0xED, 0xF3);
    private static readonly Color[] Levels =
    [
        Color.FromArgb(0x15, 0x1B, 0x23), Color.FromArgb(0x03, 0x3A, 0x16), Color.FromArgb(0x19, 0x6C, 0x2E),
        Color.FromArgb(0x2E, 0xA0, 0x43), Color.FromArgb(0x56, 0xD3, 0x64)
    ];
    private readonly ToolTip tooltip = new();
    private readonly System.Windows.Forms.Timer hoverDelay = new() { Interval = 250 };
    private IReadOnlyDictionary<DateOnly, SubmissionDay> days = new Dictionary<DateOnly, SubmissionDay>();
    private DateOnly firstDay, lastDay, firstWeek, keyboardDay;
    private DateOnly? hoveredDay;

    internal DateOnly? SelectedDate { get; private set; }
    internal event Action? DateChanged;

    public SubmissionHeatmap()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleName = "近一年 AC 热力图";
        AccessibleDescription = "用方向键浏览日期，按 Enter 查看当天提交，按 Esc 返回全部日期。";
        hoverDelay.Tick += (_, _) =>
        {
            hoverDelay.Stop();
            if (hoveredDay is { } day && Visible) ShowDayTooltip(day);
        };
    }

    internal void SetDays(DateOnly today, IReadOnlyDictionary<DateOnly, SubmissionDay> activity)
    {
        lastDay = today;
        firstDay = today.AddDays(-364);
        firstWeek = firstDay.AddDays(-(int)firstDay.DayOfWeek);
        keyboardDay = keyboardDay < firstDay || keyboardDay > lastDay ? lastDay : keyboardDay;
        days = activity;
        if (SelectedDate is { } date && (date < firstDay || date > lastDay)) SelectedDate = null;
        ClearHover();
        Invalidate();
    }

    internal void SelectDate(DateOnly? date)
    {
        if (date == SelectedDate || (date is { } day && (day < firstDay || day > lastDay))) return;
        SelectedDate = date;
        if (date.HasValue) keyboardDay = date.Value;
        Invalidate();
        DateChanged?.Invoke();
    }

    internal string DescribeDay(DateOnly date)
    {
        var activity = days.GetValueOrDefault(date);
        return $"{date:yyyy-MM-dd}  ·  AC {activity.AcceptedProblems} 题  ·  {activity.Submissions} 次提交";
    }

    internal static int Level(int accepted) => accepted switch { <= 0 => 0, 1 => 1, <= 3 => 2, <= 6 => 3, _ => 4 };

    private int WeekdayWidth => (int)(37 * DeviceDpi / 96f);
    private int LabelHeight => (int)(19 * DeviceDpi / 96f);
    private int BottomInset => (int)(4 * DeviceDpi / 96f);
    private int CellGap => (int)Math.Round(2 * DeviceDpi / 96f);
    private float CornerRadius => 2 * DeviceDpi / 96f;
    private int LegendHeight => (int)Math.Round(22 * DeviceDpi / 96f);
    // Keep wider windows from expanding the calendar into the submission list's space.
    private int ColumnPitch(int width) => Math.Min((int)Math.Round(12 * DeviceDpi / 96f), (width - WeekdayWidth) / Weeks);
    internal int PreferredHeight(int width) => Math.Max(1, ColumnPitch(width)) * WeekLength + LabelHeight + LegendHeight + BottomInset;

    private (int Left, int Top, int Step) LayoutGrid()
    {
        var step = Math.Max(1, Math.Min(ColumnPitch(ClientSize.Width), (ClientSize.Height - LabelHeight - LegendHeight - BottomInset) / WeekLength));
        var left = WeekdayWidth + Math.Max(0, ClientSize.Width - WeekdayWidth - Weeks * step) / 2;
        return (left, LabelHeight, step);
    }

    private Rectangle DayCell(DateOnly day, (int Left, int Top, int Step) layout)
    {
        var index = day.DayNumber - firstWeek.DayNumber;
        var size = Math.Max(1, layout.Step - CellGap);
        return new Rectangle(layout.Left + index / 7 * layout.Step, layout.Top + index % 7 * layout.Step, size, size);
    }

    private DateOnly? HitDay(Point point)
    {
        var layout = LayoutGrid();
        var x = point.X - layout.Left;
        var y = point.Y - layout.Top;
        if (x < 0 || y < 0 || y >= 7 * layout.Step) return null;
        var index = x / layout.Step * 7 + y / layout.Step;
        if (index > lastDay.DayNumber - firstWeek.DayNumber) return null;
        var date = firstWeek.AddDays(index);
        return date >= firstDay && DayCell(date, layout).Contains(point) ? date : null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (lastDay == default) return;
        var layout = LayoutGrid();
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var end = lastDay.DayNumber;
        var brushes = Levels.Select(color => new SolidBrush(color)).ToArray();
        try
        {
            for (var i = firstDay.DayNumber; i <= end; i++)
            {
                var date = DateOnly.FromDayNumber(i);
                var cell = DayCell(date, layout);
                var level = Level(days.GetValueOrDefault(date).AcceptedProblems);
                using var shape = AppTheme.Rounded(cell, CornerRadius);
                e.Graphics.FillPath(brushes[level], shape);
                if (date == SelectedDate || date == hoveredDay || (Focused && date == keyboardDay))
                {
                    using var outline = new Pen(LabelColor);
                    using var focus = AppTheme.Rounded(Rectangle.Inflate(cell, 1, 1), CornerRadius + 1);
                    e.Graphics.DrawPath(outline, focus);
                }
                if (date.Day == 1)
                {
                    var label = CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedMonthName(date.Month);
                    var width = TextRenderer.MeasureText(e.Graphics, label, AppTheme.Small, Size.Empty, TextFormatFlags.NoPadding).Width;
                    DrawText(e.Graphics, label, new Rectangle(Math.Min(cell.Left, ClientSize.Width - width), 0, width, layout.Top));
                }
            }
            var weekdayHeight = TextRenderer.MeasureText(e.Graphics, "Wed", AppTheme.Small, Size.Empty, TextFormatFlags.NoPadding).Height;
            var weekdayOffset = (layout.Step - CellGap - weekdayHeight) / 2;
            foreach (var (name, row) in new[] { ("Mon", 1), ("Wed", 3), ("Fri", 5) })
            {
                var top = layout.Top + row * layout.Step + weekdayOffset;
                DrawText(e.Graphics, name, new Rectangle(0, top, Math.Max(1, layout.Left - CellGap * 3), weekdayHeight), TextFormatFlags.Right);
            }
            DrawLegend(e.Graphics, layout, brushes);
        }
        finally { foreach (var brush in brushes) brush.Dispose(); }
    }

    private void DrawLegend(Graphics graphics, (int Left, int Top, int Step) layout, SolidBrush[] brushes)
    {
        var size = (int)Math.Round(12 * DeviceDpi / 96f);
        var gap = (int)Math.Round(5 * DeviceDpi / 96f);
        var gridRight = layout.Left + Weeks * layout.Step - CellGap;
        var top = layout.Top + WeekLength * layout.Step;
        var captionWidth = TextRenderer.MeasureText(graphics, "多", AppTheme.Small, Size.Empty, TextFormatFlags.NoPadding).Width;
        var more = new Rectangle(gridRight - captionWidth, top, captionWidth, LegendHeight);
        var x = more.Left - brushes.Length * (size + gap);
        DrawText(graphics, "少", new Rectangle(x - captionWidth - gap, top, captionWidth, LegendHeight));
        for (var level = 0; level < brushes.Length; level++)
        {
            var swatch = new Rectangle(x + level * (size + gap), top + (LegendHeight - size) / 2, size, size);
            using var shape = AppTheme.Rounded(swatch, CornerRadius);
            graphics.FillPath(brushes[level], shape);
        }
        DrawText(graphics, "多", more);
    }

    private static void DrawText(Graphics graphics, string text, Rectangle bounds, TextFormatFlags alignment = TextFormatFlags.Left) =>
        TextRenderer.DrawText(graphics, text, AppTheme.Small, bounds, LabelColor, alignment | TextFormatFlags.NoPadding |
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

    private void ShowDayTooltip(DateOnly day)
    {
        var cell = DayCell(day, LayoutGrid());
        tooltip.Show(DescribeDay(day), this, cell.Left, cell.Bottom + 4, 4000);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var day = HitDay(e.Location);
        if (day == hoveredDay) return;
        ClearHover();
        hoveredDay = day;
        Cursor = day.HasValue ? Cursors.Hand : Cursors.Default;
        if (day.HasValue) hoverDelay.Start();
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) { ClearHover(); Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left || HitDay(e.Location) is not { } day) return;
        Focus();
        SelectDate(day);
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.Enter or Keys.Escape || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var offset = e.KeyCode switch { Keys.Left => -7, Keys.Right => 7, Keys.Up => -1, Keys.Down => 1,
            Keys.Home => firstDay.DayNumber - keyboardDay.DayNumber, Keys.End => lastDay.DayNumber - keyboardDay.DayNumber, _ => 0 };
        if (e.KeyCode == Keys.Enter) SelectDate(keyboardDay);
        else if (e.KeyCode == Keys.Escape) SelectDate(null);
        else if (offset == 0) return;
        else keyboardDay = DateOnly.FromDayNumber(Math.Clamp(keyboardDay.DayNumber + offset, firstDay.DayNumber, lastDay.DayNumber));
        ClearHover();
        AccessibleDescription = DescribeDay(keyboardDay) + "。按 Enter 查看当天提交，按 Esc 返回全部日期。";
        if (e.KeyCode != Keys.Escape && Visible) ShowDayTooltip(keyboardDay);
        Invalidate();
        e.Handled = e.SuppressKeyPress = true;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { ClearHover(); base.OnLostFocus(e); Invalidate(); }
    protected override void OnVisibleChanged(EventArgs e) { if (!Visible && !Disposing && !IsDisposed) ClearHover(); base.OnVisibleChanged(e); }

    private void ClearHover()
    {
        hoverDelay.Stop();
        if (IsHandleCreated) tooltip.Hide(this);
        hoveredDay = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { ClearHover(); hoverDelay.Dispose(); tooltip.Dispose(); }
        base.Dispose(disposing);
    }
}
