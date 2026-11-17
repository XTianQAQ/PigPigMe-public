using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Runtime.InteropServices;
using PigPigMe.Core;
using PigPigMe.Windows.Translation;
namespace PigPigMe.Windows.Training;
internal sealed class TrainingGrid : DataGridView
{
    private bool barQueued;
    private bool applyingOffset;
    private bool updatingRows;
    private int wheelRemainder;
    private int hoveredRow = -1, hoveredColumn = -1;
    private TrainingGridView? view;
    private readonly ScrollMotion motion = new();
    private readonly System.Windows.Forms.Timer animation = new() { Interval = 15 };
    private readonly Stopwatch frameClock = new();
    public Control View => view ??= new TrainingGridView(this);
    internal int ItemHeight => Rows.Count > 0 ? Rows[0].Height : RowTemplate.Height;
    public ReadingScrollBar ScrollBar { get; } = new() { TrackColor = AppTheme.Surface, ThumbColor = AppTheme.Dim, ActiveColor = AppTheme.Accent, AccessibleName = "列表滚动条" };
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string EmptyTitle { get; set; } = "暂时没有内容";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string EmptyHint { get; set; } = "";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Padding CellInsets { get; set; } = new(16, 0, 12, 0);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool PixelScrolling { get; set; } = true;
    public event Action<object, string>? RowActionRequested;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<object, string, bool>? RowActionEnabled { get; set; }
    public bool IsActionColumn(int index) => index >= 0 && index < Columns.Count && Columns[index].Name.StartsWith("action/");
    public void AddRowAction(string key, string heading, int width)
    {
        Columns.Add(new DataGridViewButtonColumn { Name = "action/" + key, HeaderText = heading, Width = (int)(width * DeviceDpi / 96f),
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None, SortMode = DataGridViewColumnSortMode.NotSortable,
            CellTemplate = new ActionCell(), FlatStyle = FlatStyle.Flat,
            Resizable = DataGridViewTriState.False });
    }
    private bool ActionEnabled(DataGridViewCell cell) => cell.OwningRow?.Tag is { } entry &&
        !string.IsNullOrEmpty(cell.Value?.ToString()) && (RowActionEnabled?.Invoke(entry, cell.OwningColumn.Name[7..]) ?? true);
    private void InvokeAction(DataGridViewCell cell)
    { if (ActionEnabled(cell)) RowActionRequested?.Invoke(cell.OwningRow.Tag!, cell.OwningColumn.Name[7..]); }
    public void RemoveEntry(object entry, Func<object?, string> key)
    {
        var id = key(entry);
        var row = Rows.Cast<DataGridViewRow>().FirstOrDefault(row => key(row.Tag) == id);
        if (row == null) return;
        using var position = RebuildRows(key, true);
        Rows.RemoveAt(row.Index);
    }
    public IDisposable RebuildRows(Func<object?, string> key, bool preserve)
    {
        animation.Stop(); motion.MoveTo(motion.Position, false);
        var selectedColumn = CurrentCell?.ColumnIndex ?? 0;
        var old = ListPosition.Capture(Rows.Cast<DataGridViewRow>().Select(row => key(row.Tag)).ToArray(), motion.Position, ItemHeight, CurrentRow?.Index ?? -1);
        updatingRows = true;
        return new RowRebuild(() =>
        {
            try
            {
                var keys = Rows.Cast<DataGridViewRow>().Select(row => key(row.Tag)).ToArray();
                var selected = old.RestoreSelection(keys);
                if (selected >= 0) CurrentCell = Rows[selected].Cells[Math.Min(selectedColumn, Columns.Count - 1)];
                else { ClearSelection(); CurrentCell = null; }
                motion.SetRange(Math.Max(0, Rows.Count * ItemHeight - ScrollPageHeight));
                MoveTo(preserve ? old.RestorePixels(keys, ItemHeight, ScrollPageHeight) : 0);
            }
            finally { updatingRows = false; ApplyOffset(); QueueBar(); }
        });
    }
    private sealed class RowRebuild(Action done) : IDisposable { public void Dispose() => done(); }
    public TrainingGrid()
    {
        DoubleBuffered = true; ScrollBars = ScrollBars.None;
        ScrollBar.ScrollRequested += position => { MoveTo(position); animation.Stop(); ApplyOffset(); };
        ScrollBar.WheelRequested += Wheel;
        RowsAdded += (_, _) => QueueBar();
        animation.Tick += (_, _) =>
        {
            motion.Advance(frameClock.Elapsed); frameClock.Restart(); ApplyOffset();
            if (!motion.IsAnimating) animation.Stop();
        };
        VisibleChanged += (_, _) => { if (!Visible) { animation.Stop(); motion.MoveTo(motion.Target, false); } else QueueBar(); };
    }
    internal void RefreshScroll() => QueueBar();
    private int ScrollPageHeight => PixelScrolling ? view?.PageHeight ?? 0 : Math.Max(1, (view?.PageHeight ?? 0) / ItemHeight) * ItemHeight;
    private void MoveTo(double position) => motion.MoveTo(PixelScrolling ? position : Math.Round(position / ItemHeight) * ItemHeight, false);

    private void ApplyOffset()
    {
        if (view == null || !IsHandleCreated || IsDisposed || Disposing) return;
        applyingOffset = true;
        try
        {
            var pageHeight = ScrollPageHeight;
            motion.SetRange(Math.Max(0, Rows.Count * ItemHeight - pageHeight));
            var pixels = (int)Math.Round(motion.Position);
            ScrollBar.UpdateViewport(new ReadingViewport(pixels, pageHeight, Rows.Count * ItemHeight), PixelScrolling ? Math.Max(1, ItemHeight / 2) : ItemHeight);
            view.SetOffset(pixels);
        }
        finally { applyingOffset = false; }
    }
    private void Wheel(int delta)
    {
        var lines = SystemInformation.MouseWheelScrollLines;
        if (lines == 0 || Rows.Count == 0) return;
        if (!PixelScrolling)
        {
            wheelRemainder += delta;
            var notches = wheelRemainder / SystemInformation.MouseWheelScrollDelta;
            wheelRemainder %= SystemInformation.MouseWheelScrollDelta;
            if (notches == 0) return;
            var step = lines < 0 ? ScrollPageHeight : lines * ItemHeight;
            motion.ScrollBy(-notches * (double)step, false);
            ApplyOffset();
            return;
        }
        if (animation.Enabled) motion.Advance(frameClock.Elapsed);
        ApplyOffset();
        var animate = !SystemParametersInfo(0x1042, 0, out var enabled, 0) || enabled;
        motion.ScrollBy(-delta / (double)SystemInformation.MouseWheelScrollDelta * ItemHeight / 2, animate);
        if (motion.IsAnimating) { frameClock.Restart(); animation.Start(); }
        else { animation.Stop(); ApplyOffset(); }
    }
    private void QueueBar()
    {
        if (updatingRows || applyingOffset || barQueued || !IsHandleCreated || IsDisposed || Disposing) return;
        barQueued = true;
        BeginInvoke(() =>
        {
            barQueued = false;
            if (IsDisposed || Disposing || ScrollBar.IsDisposed) return;
            ApplyOffset();
        });
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); QueueBar(); }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); QueueBar(); }
    protected override void OnScroll(ScrollEventArgs e)
    {
        base.OnScroll(e);
        if (!updatingRows && !applyingOffset && e.ScrollOrientation == ScrollOrientation.VerticalScroll && FirstDisplayedScrollingRowIndex >= 0)
        { animation.Stop(); motion.MoveTo(FirstDisplayedScrollingRowIndex * ItemHeight, false); QueueBar(); }
    }
    protected override void OnMouseWheel(MouseEventArgs e) { Wheel(e.Delta); if (e is HandledMouseEventArgs handled) handled.Handled = true; }
    protected override void OnMouseDown(MouseEventArgs e)
    { animation.Stop(); motion.MoveTo(motion.Position, false); base.OnMouseDown(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Rows.Count != 0) return;
        var area = new Rectangle(24, ColumnHeadersHeight + 16, Math.Max(1, Width - 48), Math.Max(1, Height - ColumnHeadersHeight - 32));
        var top = area.Top + Math.Max(12, (area.Height - 90) / 2);
        using var pen = new Pen(AppTheme.Border, 2);
        var cx = area.Left + area.Width / 2;
        e.Graphics.DrawRectangle(pen, cx - 15, top - 24, 30, 28);
        e.Graphics.DrawLine(pen, cx - 8, top - 15, cx + 8, top - 15); e.Graphics.DrawLine(pen, cx - 8, top - 7, cx + 3, top - 7);
        TextRenderer.DrawText(e.Graphics, EmptyTitle, AppTheme.Section, new Rectangle(area.Left, top + 22, area.Width, 30), AppTheme.Text, TextFormatFlags.HorizontalCenter);
        TextRenderer.DrawText(e.Graphics, EmptyHint, AppTheme.Small, new Rectangle(area.Left, top + 60, area.Width, 52), AppTheme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
    }
    protected override void OnRowsRemoved(DataGridViewRowsRemovedEventArgs e)
    { base.OnRowsRemoved(e); if (!updatingRows && Rows.Count == 0) { animation.Stop(); motion.MoveTo(0, false); } Invalidate(); QueueBar(); }
    protected override void OnCellContentClick(DataGridViewCellEventArgs e)
    {
        base.OnCellContentClick(e);
        if (e.RowIndex >= 0 && e.RowIndex < Rows.Count && IsActionColumn(e.ColumnIndex)) InvokeAction(Rows[e.RowIndex].Cells[e.ColumnIndex]);
    }
    protected override void OnCellMouseEnter(DataGridViewCellEventArgs e)
    { base.OnCellMouseEnter(e); hoveredRow = e.RowIndex; hoveredColumn = e.ColumnIndex; if (e.RowIndex >= 0 && e.RowIndex < Rows.Count && IsActionColumn(e.ColumnIndex)) { Cursor = Cursors.Hand; InvalidateCell(e.ColumnIndex, e.RowIndex); } }
    protected override void OnCellMouseLeave(DataGridViewCellEventArgs e)
    { base.OnCellMouseLeave(e); hoveredRow = hoveredColumn = -1; Cursor = Cursors.Default; if (e.RowIndex >= 0 && e.RowIndex < Rows.Count && IsActionColumn(e.ColumnIndex)) InvalidateCell(e.ColumnIndex, e.RowIndex); }
    protected override void Dispose(bool disposing) { if (disposing) animation.Dispose(); base.Dispose(disposing); }
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, [MarshalAs(UnmanagedType.Bool)] out bool value, uint flags);
    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0) { base.OnCellPainting(e); return; }
        var state = e.Graphics!.Save();
        try { PaintCell(e); }
        finally { e.Graphics.Restore(state); }
        e.Handled = true; base.OnCellPainting(e);
    }
    private void PaintCell(DataGridViewCellPaintingEventArgs e)
    {
        // DataGridView shares this Graphics across cells. Antialiasing a rectangular
        // fill leaves a half-covered edge, so backgrounds and rules use whole pixels.
        e.Graphics!.SmoothingMode = SmoothingMode.None;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.None;
        using (var background = new SolidBrush(Rows[e.RowIndex].Selected ? AppTheme.Selected : AppTheme.Surface)) e.Graphics!.FillRectangle(background, e.CellBounds);
        var scale = DeviceDpi / 96f; var cell = e.CellBounds;
        var x = cell.Left + (int)(CellInsets.Left * scale);
        var width = Math.Max(1, cell.Width - (int)(CellInsets.Horizontal * scale));
        var name = Columns[e.ColumnIndex].HeaderText; var value = e.FormattedValue?.ToString() ?? "";
        if (IsActionColumn(e.ColumnIndex))
        {
            var enabled = ActionEnabled(Rows[e.RowIndex].Cells[e.ColumnIndex]);
            var hover = enabled && hoveredRow == e.RowIndex && hoveredColumn == e.ColumnIndex;
            var action = Columns[e.ColumnIndex].Name[7..];
            var pinned = Rows[e.RowIndex].Tag is TrainingContest { PinOrder: > 0 } or UpsolveItem { PinOrder: > 0 };
            var rect = RowActionIcon.ButtonBounds(cell, scale);
            using var shape = AppTheme.Rounded(rect, 8 * scale);
            e.Graphics!.SmoothingMode = SmoothingMode.AntiAlias;
            if (hover) { using var fill = new SolidBrush(AppTheme.Hover); e.Graphics.FillPath(fill, shape); }
            var color = !enabled ? AppTheme.Dim : hover && action == "remove" ? AppTheme.Error :
                hover || action == "pin" && pinned ? AppTheme.Accent : AppTheme.Muted;
            var icon = new RectangleF(rect.Left + (rect.Width - 20 * scale) / 2, rect.Top + (rect.Height - 20 * scale) / 2, 20 * scale, 20 * scale);
            RowActionIcon.Draw(e.Graphics, action, icon, color, pinned);
            if (CurrentCell == Rows[e.RowIndex].Cells[e.ColumnIndex] && Focused && ShowFocusCues)
            { using var edge = new Pen(AppTheme.Accent, 1.5f * scale); e.Graphics!.DrawPath(edge, shape); }
        }
        else if (name == "状态" || name == "结果")
        {
            var tint = value.Contains("完成") || value is "AC" or "OK" || value == "进行中" ? AppTheme.Accent : value.Contains("VP") ? AppTheme.Warning : AppTheme.Muted;
            if (name == "结果") tint = value switch
            {
                "AC" => AppTheme.Accent,
                "评测中" => AppTheme.Warning,
                "WA" or "TLE" or "MLE" or "CE" or "RE" => AppTheme.Error,
                _ => AppTheme.Muted
            };
            var measured = TextRenderer.MeasureText(value, AppTheme.Small).Width + (int)(12 * scale);
            var badge = new Rectangle(x, cell.Top + (cell.Height - (int)(28 * scale)) / 2, Math.Min(width, measured), (int)(28 * scale));
            using var shape = AppTheme.Rounded(badge, 5 * scale); using var fill = new SolidBrush(AppTheme.Hover);
            e.Graphics!.SmoothingMode = SmoothingMode.AntiAlias; e.Graphics.FillPath(fill, shape);
            TextRenderer.DrawText(e.Graphics, value, AppTheme.Small, badge, tint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        else if (name is "比赛" or "题目" or "内容")
        {
            var subtitle = Rows[e.RowIndex].Tag switch
            { TrainingContest c => name == "内容" ? "整场 VP" + (c.VpAt.HasValue ? " · " + c.VpAt.Value.ToOffset(TimeSpan.FromHours(8)).ToString("MM-dd HH:mm") : "") + (c.Teammates.Length > 0 ? " · " + c.Teammates : "") :
                c.WantVp ? "已加入补题清单" : "近期赛程", UpsolveItem p => string.IsNullOrWhiteSpace(p.Contest) ? p.ProblemKey : p.Contest,
                JudgeSubmission s => TrainingIdentity.Name(s.Platform) + " · " + s.ProblemKey, _ => "" };
            if (Rows[e.RowIndex].Tag is UpsolveItem item && !string.IsNullOrWhiteSpace(item.Notes)) subtitle += " · " + item.Notes;
            if (name == "内容" && (Rows[e.RowIndex].Tag is TrainingContest { PinOrder: > 0 } || Rows[e.RowIndex].Tag is UpsolveItem { PinOrder: > 0 })) subtitle = "已置顶 · " + subtitle;
            var compact = name == "题目";
            var top = cell.Top + (compact ? (cell.Height - (int)(44 * scale)) / 2 : (int)(14 * scale));
            TextRenderer.DrawText(e.Graphics!, value, Font, new Rectangle(x, top, width, (int)((compact ? 24 : 26) * scale)), AppTheme.Text, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(e.Graphics!, subtitle, AppTheme.Small, new Rectangle(x, top + (int)((compact ? 24 : 28) * scale), width, (int)((compact ? 20 : 22) * scale)), AppTheme.Muted, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
        else TextRenderer.DrawText(e.Graphics!, value, Font, new Rectangle(x, cell.Top, width, cell.Height), name.Contains("时间") ? AppTheme.Muted : AppTheme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.WordBreak);
        e.Graphics!.SmoothingMode = SmoothingMode.None;
        using var line = new SolidBrush(AppTheme.Border); e.Graphics.FillRectangle(line, cell.Left, cell.Bottom - 1, cell.Width, 1);
        if (!IsActionColumn(e.ColumnIndex) && CurrentCell?.RowIndex == e.RowIndex && CurrentCell.ColumnIndex == e.ColumnIndex && Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(cell, -3, -3), AppTheme.Accent, AppTheme.Surface);
    }
    private sealed class ActionCell : DataGridViewButtonCell
    {
        protected override Rectangle GetContentBounds(Graphics graphics, DataGridViewCellStyle cellStyle, int rowIndex) =>
            Rectangle.Round(RowActionIcon.ButtonBounds(new Rectangle(Point.Empty, GetSize(rowIndex)), (DataGridView?.DeviceDpi ?? 96) / 96f));
        protected override AccessibleObject CreateAccessibilityInstance() => new ActionAccessibility(this);
        private sealed class ActionAccessibility(ActionCell cell) : DataGridViewButtonCellAccessibleObject(cell)
        {
            public override string? Name
            {
                get
                {
                    var title = cell.OwningRow?.Tag switch { TrainingContest c => c.Title, UpsolveItem p => p.Title, _ => "" };
                    return cell.Value?.ToString() + (title.Length > 0 ? " · " + title : "");
                }
                set => base.Name = value;
            }
            public override AccessibleStates State => base.State | (cell.DataGridView is TrainingGrid grid && !grid.ActionEnabled(cell) ? AccessibleStates.Unavailable : AccessibleStates.None);
            public override void DoDefaultAction() { if (cell.DataGridView is TrainingGrid grid) grid.InvokeAction(cell); }
        }
    }
}
