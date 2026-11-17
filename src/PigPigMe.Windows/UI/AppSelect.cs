using System.Drawing.Drawing2D;

namespace PigPigMe.Windows.UI;

// A select-only field: own the closed field and popup styling together so the
// native ComboBox arrow cannot leave a light rectangle in the dark interface.
internal sealed class AppSelect : Control
{
    private readonly ContextMenuStrip popup = new() { ShowImageMargin = false, ShowCheckMargin = true, DropShadowEnabled = false, Padding = new Padding(6), AutoClose = true };
    private int selectedIndex = -1;
    private bool hovering, expanded;
    private string typed = "";
    private DateTime lastTyped;
    private ToolStripDropDown? pixelPopup;
    private PixelSelectList? pixelList;
    public List<object> Items { get; } = [];
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool CenterText { get; init; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int MaxVisibleItems { get; init; }
    public event EventHandler? SelectedIndexChanged;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => selectedIndex;
        set
        {
            if (value < -1 || value >= Items.Count) throw new ArgumentOutOfRangeException(nameof(value));
            if (value == selectedIndex) return;
            selectedIndex = value; Text = value >= 0 ? Items[value].ToString() ?? "" : ""; Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public AppSelect()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Size = new Size(148, 40); MinimumSize = new Size(88, 36); TabStop = true; Cursor = Cursors.Hand;
        popup.BackColor = AppTheme.Surface; popup.ForeColor = AppTheme.Text;
        popup.Renderer = new SelectRenderer(this);
        popup.SizeChanged += (_, _) =>
        {
            using var outline = AppTheme.Rounded(new RectangleF(0, 0, popup.Width, popup.Height), 8 * DeviceDpi / 96f);
            var previous = popup.Region; popup.Region = new Region(outline); previous?.Dispose();
        };
        popup.Closed += (_, _) => { expanded = false; if (!IsDisposed && !Disposing) { Invalidate(); AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); } };
    }

    private void TogglePopup()
    {
        if (!Enabled || Items.Count == 0) return;
        if (pixelPopup?.Visible == true) { pixelPopup.Close(); return; }
        if (MaxVisibleItems > 0) { OpenPixelPopup(); return; }
        if (popup.Visible) { popup.Close(); return; }
        foreach (var old in popup.Items.Cast<ToolStripItem>().ToArray()) old.Dispose();
        popup.Items.Clear(); popup.Font = Font;
        var scale = DeviceDpi / 96f;
        var width = Math.Max(Width, Items.Max(item => TextRenderer.MeasureText(item.ToString(), Font).Width) + (int)(60 * scale));
        for (var i = 0; i < Items.Count; i++)
        {
            var index = i;
            var item = new ToolStripMenuItem(Items[i].ToString()) { Checked = i == selectedIndex, AutoSize = false,
                Size = new Size(width - popup.Padding.Horizontal, (int)(38 * scale)), ForeColor = AppTheme.Text, Padding = new Padding(4) };
            item.Click += (_, _) => { SelectedIndex = index; if (!IsDisposed) Focus(); };
            popup.Items.Add(item);
        }
        expanded = true; Invalidate(); AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
        popup.Show(this, new Point(0, Height + (int)(4 * scale)));
        if (selectedIndex >= 0) popup.Items[selectedIndex].Select();
    }

    private void OpenPixelPopup()
    {
        pixelPopup?.Dispose();
        var scale = DeviceDpi / 96f;
        var width = Math.Max(Width, Items.Max(item => TextRenderer.MeasureText(item.ToString(), Font).Width) + (int)(70 * scale));
        var dropdown = new ToolStripDropDown { AutoClose = true, AutoSize = false, Padding = Padding.Empty, DropShadowEnabled = false, BackColor = AppTheme.Surface };
        dropdown.SizeChanged += (_, _) =>
        {
            using var outline = AppTheme.Rounded(new RectangleF(0, 0, dropdown.Width, dropdown.Height), 8 * scale);
            var old = dropdown.Region; dropdown.Region = new Region(outline); old?.Dispose();
        };
        pixelPopup = dropdown;
        pixelList = new PixelSelectList(this, width, MaxVisibleItems,
            index => { SelectedIndex = index; dropdown.Close(); if (!IsDisposed) Focus(); }, () => dropdown.Close());
        var host = new ToolStripControlHost(pixelList) { AutoSize = false, Margin = Padding.Empty, Padding = Padding.Empty, Size = pixelList.Size };
        dropdown.Items.Add(host); dropdown.Size = pixelList.Size;
        dropdown.Closed += (_, _) =>
        {
            pixelList?.StopScrolling(); expanded = false;
            if (!IsDisposed && !Disposing) { Invalidate(); AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); }
        };
        expanded = true; Invalidate(); AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
        dropdown.Show(this, new Point(0, Height + (int)(4 * scale)));
        pixelList.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var scale = DeviceDpi / 96f;
        e.Graphics.Clear(Parent?.BackColor ?? AppTheme.Background); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var outline = AppTheme.Rounded(new RectangleF(1, 1, Width - 3, Height - 3), 8 * scale);
        using var fill = new SolidBrush(hovering || expanded ? AppTheme.Hover : AppTheme.Surface);
        using var border = new Pen(Focused || expanded ? AppTheme.Accent : AppTheme.Border, Focused || expanded ? 1.5f : 1);
        e.Graphics.FillPath(fill, outline); e.Graphics.DrawPath(border, outline);
        var textBounds = CenterText
            ? new Rectangle((int)(34 * scale), 0, Math.Max(0, Width - (int)(68 * scale)), Height)
            : new Rectangle((int)(12 * scale), 0, Math.Max(0, Width - (int)(46 * scale)), Height);
        TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, Enabled ? AppTheme.Text : AppTheme.Dim,
            (CenterText ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left) | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        var x = Width - 21 * scale; var y = Height / 2f; var direction = expanded ? -1 : 1;
        using var arrow = new Pen(Enabled ? AppTheme.Muted : AppTheme.Dim, 1.6f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        e.Graphics.DrawLines(arrow, [new PointF(x - 4 * scale, y - 2 * scale * direction), new(x, y + 2 * scale * direction), new(x + 4 * scale, y - 2 * scale * direction)]);
    }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { Focus(); TogglePopup(); } }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovering = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovering = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); if (!Enabled) { popup.Close(); pixelPopup?.Close(); } Invalidate(); }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.F4 or Keys.Space or Keys.Enter || e.Alt && e.KeyCode is Keys.Up or Keys.Down)
        { TogglePopup(); e.Handled = e.SuppressKeyPress = true; return; }
        if (Items.Count > 0)
        {
            var next = e.KeyCode switch { Keys.Down => Math.Min(Items.Count - 1, selectedIndex + 1), Keys.Up => Math.Max(0, selectedIndex - 1), Keys.Home => 0, Keys.End => Items.Count - 1, _ => -1 };
            if (next >= 0) { SelectedIndex = next; e.Handled = e.SuppressKeyPress = true; return; }
        }
        base.OnKeyDown(e);
    }
    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (char.IsControl(e.KeyChar)) { base.OnKeyPress(e); return; }
        typed = DateTime.UtcNow - lastTyped > TimeSpan.FromSeconds(1) ? "" : typed; lastTyped = DateTime.UtcNow; typed += e.KeyChar;
        for (var n = 1; n <= Items.Count; n++)
        {
            var i = (Math.Max(0, selectedIndex) + n) % Items.Count;
            if ((Items[i].ToString() ?? "").StartsWith(typed, StringComparison.CurrentCultureIgnoreCase)) { SelectedIndex = i; break; }
        }
        e.Handled = true;
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (MaxVisibleItems > 0)
        {
            if (pixelPopup?.Visible == true) { pixelList?.ScrollWheel(e.Delta); if (e is HandledMouseEventArgs wheel) wheel.Handled = true; }
            else base.OnMouseWheel(e);
            return;
        }
        if (!Focused || Items.Count == 0) { base.OnMouseWheel(e); return; }
        SelectedIndex = Math.Clamp(selectedIndex - Math.Sign(e.Delta), 0, Items.Count - 1);
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
    }
    protected override AccessibleObject CreateAccessibilityInstance() => new SelectAccessibility(this);
    private sealed class SelectAccessibility(AppSelect owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.ComboBox;
        public override AccessibleStates State => base.State | AccessibleStates.HasPopup | (owner.expanded ? AccessibleStates.Expanded : AccessibleStates.Collapsed);
        public override string? Value
        {
            get => owner.Text;
            set { var index = owner.Items.FindIndex(item => string.Equals(item.ToString(), value, StringComparison.CurrentCultureIgnoreCase)); if (index >= 0) owner.SelectedIndex = index; }
        }
        public override string DefaultAction => owner.expanded ? "收起选项" : "展开选项";
        public override void DoDefaultAction() { owner.Focus(); owner.TogglePopup(); }
    }
    private sealed class SelectRenderer(AppSelect owner) : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(AppTheme.Surface);
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = AppTheme.Rounded(new RectangleF(.5f, .5f, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1), 8 * e.ToolStrip.DeviceDpi / 96f);
            using var pen = new Pen(AppTheme.Border); e.Graphics.DrawPath(pen, path);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected && e.Item is not ToolStripMenuItem { Checked: true }) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = AppTheme.Rounded(new RectangleF(1, 1, e.Item.Width - 2, e.Item.Height - 2), 5 * (e.ToolStrip?.DeviceDpi ?? 96) / 96f);
            using var fill = new SolidBrush(e.Item.Selected ? AppTheme.Hover : AppTheme.Selected); e.Graphics.FillPath(fill, path);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item is ToolStripMenuItem { Checked: true } ? AppTheme.Accent : AppTheme.Text;
            if (!owner.CenterText) { base.OnRenderItemText(e); return; }
            var gutter = (int)(12 * (e.ToolStrip?.DeviceDpi ?? 96) / 96f);
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont,
                new Rectangle(gutter, 0, Math.Max(0, e.Item.Width - 2 * gutter), e.Item.Height), e.TextColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var box = e.ImageRectangle; var x = box.Left + box.Width / 2f; var y = box.Top + box.Height / 2f; var s = (e.ToolStrip?.DeviceDpi ?? 96) / 96f;
            using var pen = new Pen(AppTheme.Accent, 1.7f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; e.Graphics.DrawLines(pen, [new PointF(x - 4 * s, y), new(x - s, y + 3 * s), new(x + 5 * s, y - 3 * s)]);
        }
    }
    protected override void Dispose(bool disposing) { if (disposing) { popup.Dispose(); pixelPopup?.Dispose(); } base.Dispose(disposing); }
}
