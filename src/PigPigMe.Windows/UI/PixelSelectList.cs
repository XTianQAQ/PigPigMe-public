using System.Diagnostics;
using System.Drawing.Drawing2D;
using PigPigMe.Core;
using PigPigMe.Windows.Translation;

namespace PigPigMe.Windows.UI;

// Draw only the visible rows at a pixel offset; scrolling never changes the selected value.
internal sealed class PixelSelectList : Control
{
    private readonly string[] items;
    private readonly Action<int> choose;
    private readonly Action cancel;
    private readonly int selected, rowHeight, inset;
    private readonly float scale;
    private readonly bool centered;
    private readonly ScrollMotion motion = new();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 15 };
    private readonly Stopwatch clock = new();
    private readonly ReadingScrollBar bar = new() { BackColor = AppTheme.Surface, TrackColor = AppTheme.Surface, ThumbColor = AppTheme.Dim, ActiveColor = AppTheme.Accent, AccessibleName = "选项滚动条" };
    private int hot, pressed = -1;
    private Rectangle View => new(inset, inset, Math.Max(1, Width - 2 * inset - (bar.Visible ? bar.Width : 0)), Height - 2 * inset);

    public PixelSelectList(AppSelect owner, int width, int visibleItems, Action<int> choose, Action cancel)
    {
        this.choose = choose; this.cancel = cancel;
        items = owner.Items.Select(item => item.ToString() ?? "").ToArray(); selected = owner.SelectedIndex;
        hot = Math.Max(0, selected); centered = owner.CenterText; scale = owner.DeviceDpi / 96f;
        inset = Math.Max(1, (int)(6 * scale)); rowHeight = (int)(38 * scale);
        Font = owner.Font; AccessibleName = owner.AccessibleName + "选项"; AccessibleRole = AccessibleRole.List;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Size = new Size(width, Math.Min(items.Length, visibleItems) * rowHeight + inset * 2); TabStop = true;
        bar.Dock = DockStyle.None; bar.Width = (int)(18 * scale); bar.SetBounds(Width - inset - bar.Width, inset, bar.Width, Height - 2 * inset);
        Controls.Add(bar);
        motion.SetRange(items.Length * rowHeight - View.Height);
        motion.MoveTo(Math.Max(0, hot - visibleItems / 2) * rowHeight, false);
        bar.ScrollRequested += value => { motion.MoveTo(value, false); StopScrolling(); RefreshPosition(); };
        bar.WheelRequested += ScrollWheel;
        timer.Tick += (_, _) => { var elapsed = clock.Elapsed; clock.Restart(); motion.Advance(elapsed); RefreshPosition(); if (!motion.IsAnimating) StopScrolling(); };
        RefreshPosition();
    }
    public void StopScrolling() { timer.Stop(); clock.Reset(); }
    public void ScrollWheel(int delta)
    {
        motion.ScrollBy(-delta / 120d * 24 * scale, true);
        if (motion.IsAnimating && !timer.Enabled) { clock.Restart(); timer.Start(); }
    }
    private void RefreshPosition()
    {
        bar.UpdateViewport(new ReadingViewport((int)Math.Round(motion.Position), View.Height, items.Length * rowHeight), (int)(24 * scale));
        Invalidate();
    }
    private int Hit(Point point) => View.Contains(point) ? Math.Clamp((int)((point.Y - View.Top + motion.Position) / rowHeight), 0, items.Length - 1) : -1;
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(AppTheme.Surface); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var border = new Pen(AppTheme.Border))
        using (var outline = AppTheme.Rounded(new RectangleF(.5f, .5f, Width - 1, Height - 1), 8 * scale)) e.Graphics.DrawPath(border, outline);
        var state = e.Graphics.Save(); e.Graphics.SetClip(View);
        var first = (int)(motion.Position / rowHeight);
        for (var i = first; i < items.Length; i++)
        {
            var row = new RectangleF(View.Left, View.Top + i * rowHeight - (float)motion.Position, View.Width, rowHeight);
            if (row.Top >= View.Bottom) break;
            if (i == hot || i == selected)
            {
                using var path = AppTheme.Rounded(row, 5 * scale);
                using var fill = new SolidBrush(i == hot ? AppTheme.Hover : AppTheme.Selected); e.Graphics.FillPath(fill, path);
            }
            if (i == selected)
            {
                var x = row.Left + 10 * scale; var y = row.Top + rowHeight / 2f;
                using var pen = new Pen(AppTheme.Accent, 1.7f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                e.Graphics.DrawLines(pen, [new PointF(x - 4 * scale, y), new(x - scale, y + 3 * scale), new(x + 5 * scale, y - 3 * scale)]);
            }
            var text = Rectangle.Round(new RectangleF(row.Left + 24 * scale, row.Top, Math.Max(1, row.Width - (centered ? 48 : 30) * scale), row.Height));
            TextRenderer.DrawText(e.Graphics, items[i], Font, text, i == selected ? AppTheme.Accent : AppTheme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping |
                (centered ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
        }
        e.Graphics.Restore(state);
    }
    protected override void OnMouseWheel(MouseEventArgs e) { ScrollWheel(e.Delta); if (e is HandledMouseEventArgs wheel) wheel.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); var index = Hit(e.Location); if (hot != index) { hot = index; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) pressed = Hit(e.Location); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e); var index = Hit(e.Location);
        if (e.Button == MouseButtons.Left && index >= 0 && pressed == index) choose(index);
        pressed = -1;
    }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown or Keys.Enter or Keys.Escape || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { cancel(); e.Handled = e.SuppressKeyPress = true; return; }
        if (e.KeyCode is Keys.Enter or Keys.Space) { if (hot >= 0) choose(hot); e.Handled = e.SuppressKeyPress = true; return; }
        var next = e.KeyCode switch { Keys.Up => hot - 1, Keys.Down => hot + 1, Keys.Home => 0, Keys.End => items.Length - 1,
            Keys.PageUp => hot - 5, Keys.PageDown => hot + 5, _ => int.MinValue };
        if (next == int.MinValue) { base.OnKeyDown(e); return; }
        hot = Math.Clamp(next, 0, items.Length - 1);
        var top = hot * rowHeight; var bottom = top + rowHeight;
        if (top < motion.Position) motion.MoveTo(top, false);
        else if (bottom > motion.Position + View.Height) motion.MoveTo(bottom - View.Height, false);
        StopScrolling(); RefreshPosition(); e.Handled = e.SuppressKeyPress = true;
    }
    protected override AccessibleObject CreateAccessibilityInstance() => new ListAccessibility(this);
    private sealed class ListAccessibility(PixelSelectList owner) : ControlAccessibleObject(owner)
    {
        public override int GetChildCount() => owner.items.Length;
        public override AccessibleObject? GetChild(int index) => index >= 0 && index < owner.items.Length ? new ItemAccessibility(owner, index) : null;
    }
    private sealed class ItemAccessibility(PixelSelectList owner, int index) : AccessibleObject
    {
        public override string? Name { get => owner.items[index]; set { } }
        public override AccessibleRole Role => AccessibleRole.ListItem;
        public override AccessibleObject? Parent => owner.AccessibilityObject;
        public override Rectangle Bounds => owner.RectangleToScreen(Rectangle.Intersect(owner.View,
            new Rectangle(owner.View.Left, owner.View.Top + index * owner.rowHeight - (int)Math.Round(owner.motion.Position), owner.View.Width, owner.rowHeight)));
        public override AccessibleStates State => AccessibleStates.Selectable | (index == owner.selected ? AccessibleStates.Selected : 0) |
            (index == owner.hot ? AccessibleStates.Focused : 0) | (Bounds.Width == 0 || Bounds.Height == 0 ? AccessibleStates.Offscreen : 0);
        public override string DefaultAction => "选择";
        public override void DoDefaultAction() => owner.choose(index);
    }
    protected override void Dispose(bool disposing) { if (disposing) { StopScrolling(); timer.Dispose(); } base.Dispose(disposing); }
}
