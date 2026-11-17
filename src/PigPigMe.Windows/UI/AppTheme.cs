using System.Drawing.Drawing2D;
using PigPigMe.Core;
using PigPigMe.Windows.Translation;

namespace PigPigMe.Windows.UI;

internal static class AppTheme
{
    public static readonly Color Background = Rgb(ReadingAppearance.Background);
    public static readonly Color Surface = Rgb(ReadingAppearance.Surface);
    public static readonly Color Hover = Color.FromArgb(39, 50, 61);
    public static readonly Color Border = Rgb(ReadingAppearance.Border);
    public static readonly Color Text = Rgb(ReadingAppearance.Text);
    public static readonly Color Muted = Rgb(ReadingAppearance.MutedText);
    public static readonly Color Dim = Color.FromArgb(145, 162, 179);
    public static readonly Color Accent = Rgb(ReadingAppearance.Accent);
    public static readonly Color OnAccent = Color.FromArgb(18, 43, 35);
    public static readonly Color Selected = Color.FromArgb(41, 61, 57);
    public static readonly Color Warning = Color.FromArgb(241, 201, 133);
    public static readonly Color Error = Color.FromArgb(240, 172, 172);
    public static readonly Font Body = new("Microsoft YaHei UI", 10.5f);
    public static readonly Font Small = new("Microsoft YaHei UI", 9f);
    public static readonly Font Heading = new("Microsoft YaHei UI", 22f, FontStyle.Bold);
    public static readonly Font Section = new("Microsoft YaHei UI", 12f, FontStyle.Bold);
    public static Color Rgb(int rgb) => Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);

    public static void Window(PinnableForm form)
    { form.Font = Body; form.BackColor = Background; form.ChromeBackground = Background; form.ChromeText = Text; form.ChromeMuted = Muted; }

    public static void Apply(Control root)
    {
        if (root is WindowCaption or WindowCaptionButton) return;
        root.ForeColor = root.Tag as string == "muted" ? Muted : Text;
        root.BackColor = root is AppFlowSurface ? Surface : root is AppSurface panel ? panel.SurfaceColor : root.Parent is AppSurface parent ? parent.SurfaceColor : root.Parent?.BackColor == Surface ? Surface : Background;
        switch (root)
        {
            case AppButton: break;
            case TextBox text: text.BackColor = Surface; text.BorderStyle = BorderStyle.None; break;
            case RichTextBox text: text.BackColor = Surface; text.ForeColor = Muted; break;
            case AppSelect: break;
        }
        foreach (Control child in root.Controls) Apply(child);
    }

    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath(); var d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (d <= 0) { path.AddRectangle(bounds); return path; }
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90); path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90); path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90); path.CloseFigure();
        return path;
    }

    public static void Menu(ContextMenuStrip menu)
    {
        var renderer = new AppMenuRenderer();
        void Item(ToolStripItem item)
        {
            item.ForeColor = Text; item.Padding = new Padding(8, 6, 8, 6);
            if (item is ToolStripDropDownItem drop && drop.HasDropDownItems) Style(drop.DropDown);
        }
        void Style(ToolStripDropDown strip)
        {
            strip.Renderer = renderer; strip.BackColor = Surface; strip.ForeColor = Text; strip.Font = Body; strip.Padding = new Padding(6); strip.DropShadowEnabled = false;
            if (strip is ToolStripDropDownMenu drop) { drop.ShowImageMargin = false; drop.ShowCheckMargin = true; }
            strip.SizeChanged += (_, _) =>
            {
                using var path = Rounded(new RectangleF(0, 0, strip.Width, strip.Height), 8 * strip.DeviceDpi / 96f);
                var old = strip.Region; strip.Region = new Region(path); old?.Dispose();
            };
            strip.ItemAdded += (_, e) => { if (e.Item != null) Item(e.Item); };
            foreach (ToolStripItem item in strip.Items) Item(item);
        }
        Style(menu);
    }
    private sealed class AppMenuRenderer() : ToolStripProfessionalRenderer(new MenuColors())
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Surface);
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Rounded(new RectangleF(.5f, .5f, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1), 8 * e.ToolStrip.DeviceDpi / 96f);
            using var edge = new Pen(Border); e.Graphics.DrawPath(edge, path);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Rounded(new RectangleF(1, 1, e.Item.Width - 2, e.Item.Height - 2), 5);
            using var fill = new SolidBrush(Hover); e.Graphics.FillPath(fill, path);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.Enabled ? Text : Muted; base.OnRenderItemText(e); }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Muted; base.OnRenderArrow(e); }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle; var x = r.Left + r.Width / 2f; var y = r.Top + r.Height / 2f;
            using var pen = new Pen(Accent, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; e.Graphics.DrawLines(pen, [new PointF(x - 4, y), new(x - 1, y + 3), new(x + 5, y - 3)]);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        { using var pen = new Pen(Border); e.Graphics.DrawLine(pen, 10, e.Item.Height / 2, e.Item.Width - 10, e.Item.Height / 2); }
    }
    private sealed class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Surface;
        public override Color MenuBorder => Border;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemBorder => Hover;
        public override Color ImageMarginGradientBegin => Surface;
        public override Color ImageMarginGradientMiddle => Surface;
        public override Color ImageMarginGradientEnd => Surface;
    }
}

internal class AppSurface : Panel
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool DrawBorder { get; set; } = true;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color SurfaceColor { get; set; } = AppTheme.Surface;
    public AppSurface() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); BackColor = AppTheme.Surface; Padding = new Padding(12); }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? AppTheme.Background); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = AppTheme.Rounded(new RectangleF(.5f, .5f, Width - 1, Height - 1), 8 * DeviceDpi / 96f);
        using var fill = new SolidBrush(SurfaceColor); e.Graphics.FillPath(fill, path);
        if (DrawBorder) { using var pen = new Pen(AppTheme.Border); e.Graphics.DrawPath(pen, path); }
    }
}

internal class AppButton : Button
{
    private bool hovering, pressed;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Primary { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Quiet { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool AccentText { get; set; }
    public AppButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseVisualStyleBackColor = false;
        AutoSize = true; MinimumSize = new Size(88, 38); Padding = new Padding(16, 6, 16, 6); Margin = new Padding(4, 0, 4, 0);
        Cursor = Cursors.Hand;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var background = Parent?.BackColor ?? AppTheme.Background; e.Graphics.Clear(background);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var fill = Primary ? AppTheme.Accent : Quiet && !hovering && !pressed ? background : AppTheme.Surface;
        if (!Enabled) fill = AppTheme.Surface;
        else if (pressed) fill = Primary ? Color.FromArgb(131, 196, 167) : AppTheme.Selected;
        else if (hovering) fill = Primary ? Color.FromArgb(185, 238, 213) : AppTheme.Hover;
        using var path = AppTheme.Rounded(new RectangleF(1, 1, Width - 3, Height - 3), 8 * DeviceDpi / 96f);
        using var brush = new SolidBrush(fill); e.Graphics.FillPath(brush, path);
        if (!Quiet && !Primary) { using var edge = new Pen(AppTheme.Border); e.Graphics.DrawPath(edge, path); }
        var textColor = Primary ? AppTheme.OnAccent : AccentText ? AppTheme.Accent : AppTheme.Text;
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? textColor : AppTheme.Dim,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        if (Focused && ShowFocusCues)
        {
            var scale = DeviceDpi / 96f;
            using var focus = AppTheme.Rounded(new RectangleF(4 * scale, 4 * scale, Width - 8 * scale - 1, Height - 8 * scale - 1), 5 * scale);
            using var pen = new Pen(Primary ? AppTheme.OnAccent : AppTheme.Accent, 2 * scale);
            e.Graphics.DrawPath(pen, focus);
        }
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovering = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovering = pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = e.Button == MouseButtons.Left; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
}

// Native AutoScroll remains responsible for focus, keyboard scrolling and content layout.
// Clip its system scrollbar at the viewport edge and expose the shared accessible scrollbar.
internal sealed class AppScrollPanel : Panel
{
    private readonly Panel viewport = new() { Dock = DockStyle.Fill };
    private readonly ReadingScrollBar bar = new() { TrackColor = AppTheme.Background, ThumbColor = AppTheme.Dim, ActiveColor = AppTheme.Accent, AccessibleName = "内容滚动条" };
    public Panel Content { get; } = new() { AutoScroll = true };
    private bool queued;
    public AppScrollPanel()
    {
        viewport.Controls.Add(Content); Controls.Add(viewport); Controls.Add(bar);
        viewport.SizeChanged += (_, _) => QueueRefresh(); Content.Layout += (_, _) => QueueRefresh(); Content.Scroll += (_, _) => QueueRefresh();
        bar.ScrollRequested += value => { Content.AutoScrollPosition = new Point(0, value); QueueRefresh(); };
        bar.WheelRequested += delta =>
        {
            Content.AutoScrollPosition = new Point(0, Math.Max(0, -Content.AutoScrollPosition.Y - delta / 120 * Font.Height * 3)); QueueRefresh();
        };
    }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); QueueRefresh(); }
    private void QueueRefresh()
    {
        if (queued || !IsHandleCreated || IsDisposed || Disposing) return;
        queued = true;
        BeginInvoke(() =>
        {
            queued = false; if (IsDisposed || Disposing) return;
            var width = viewport.ClientSize.Width + (Content.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0);
            if (Content.Width != width || Content.Height != viewport.ClientSize.Height) Content.SetBounds(0, 0, width, viewport.ClientSize.Height);
            bar.UpdateViewport(new ReadingViewport(-Content.AutoScrollPosition.Y, Content.ClientSize.Height, Content.DisplayRectangle.Height), Font.Height);
        });
    }
}

