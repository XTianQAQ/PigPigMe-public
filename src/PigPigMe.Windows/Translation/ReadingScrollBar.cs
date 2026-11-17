using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace PigPigMe.Windows.Translation;

internal readonly record struct ReadingViewport(int Position, int Page, int Content)
{
    public int Maximum => Math.Max(0, Content - Page);
}

internal sealed class ReadingTextBox : RichTextBox
{
    private ReadingScrollBar? scrollBar;
    private int contentHeight, wheelRemainder;
    private bool refreshQueued;

    public ReadingTextBox()
    {
        ScrollBars = RichTextBoxScrollBars.None;
        WordWrap = true;
        ContentsResized += (_, e) => { contentHeight = e.NewRectangle.Height; QueueRefresh(); };
        VScroll += (_, _) => QueueRefresh();
        TextChanged += (_, _) => QueueRefresh();
        SizeChanged += (_, _) => QueueRefresh();
    }

    public void Bind(ReadingScrollBar bar)
    {
        scrollBar = bar;
        bar.ScrollRequested += ScrollTo;
        bar.WheelRequested += Wheel;
        QueueRefresh();
    }

    private ReadingViewport Viewport()
    {
        var page = Math.Max(1, ClientSize.Height);
        if (!IsHandleCreated) return new(0, page, page);
        var info = new ScrollInfo { Size = Marshal.SizeOf<ScrollInfo>(), Mask = 7 };
        if (GetScrollInfo(Handle, 1, ref info) && info.Page > 0)
            return new(info.Position, (int)info.Page, Math.Max((int)info.Page, info.Maximum + 1));
        var point = new ScrollPoint(); SendMessage(Handle, 0x04DD, IntPtr.Zero, ref point);
        return new(point.Y, page, Math.Max(page, contentHeight));
    }

    private void ScrollTo(int y)
    {
        if (!IsHandleCreated || IsDisposed) return;
        var view = Viewport();
        var point = new ScrollPoint { Y = Math.Clamp(y, 0, view.Maximum) };
        SendMessage(Handle, 0x04DE, IntPtr.Zero, ref point);
        QueueRefresh();
    }

    private void Wheel(int delta)
    {
        wheelRemainder += delta;
        var notches = wheelRemainder / SystemInformation.MouseWheelScrollDelta;
        wheelRemainder %= SystemInformation.MouseWheelScrollDelta;
        var lines = SystemInformation.MouseWheelScrollLines;
        var view = Viewport();
        var step = lines < 0 ? view.Page : Math.Max(0, lines) * Font.Height;
        if (notches != 0) ScrollTo(view.Position - notches * step);
    }

    private void QueueRefresh()
    {
        if (refreshQueued || !IsHandleCreated || IsDisposed || Disposing) return;
        refreshQueued = true;
        BeginInvoke(() =>
        {
            refreshQueued = false;
            if (IsDisposed || Disposing || scrollBar is not { IsDisposed: false }) return;
            scrollBar.UpdateViewport(Viewport(), Font.Height);
        });
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); QueueRefresh(); }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x020A && (ModifierKeys & Keys.Control) == 0)
        {
            Wheel((short)(message.WParam.ToInt64() >> 16)); message.Result = IntPtr.Zero; return;
        }
        var changed = message.Msg is 0x0115 or 0x0100 or 0x020A or 0x00B7 or 0x04DE;
        base.WndProc(ref message);
        if (changed) QueueRefresh();
    }

    [StructLayout(LayoutKind.Sequential)] private struct ScrollPoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct ScrollInfo
    {
        public int Size; public uint Mask; public int Minimum, Maximum; public uint Page; public int Position, TrackPosition;
    }
    [DllImport("user32.dll")] private static extern bool GetScrollInfo(IntPtr window, int bar, ref ScrollInfo info);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, ref ScrollPoint point);
}

internal sealed class ReadingScrollBar : Control
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color? TrackColor { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color? ThumbColor { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color? ActiveColor { get; set; }
    private ReadingViewport viewport;
    private int lineStep = 20;
    private bool dragging, hovering;
    private float dragOffset;
    public event Action<int>? ScrollRequested;
    public event Action<int>? WheelRequested;

    public ReadingScrollBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Dock = DockStyle.Right; Width = 18; TabStop = true; Visible = false;
        AccessibleName = "译文滚动条"; AccessibleRole = AccessibleRole.ScrollBar;
        BackColor = TranslationTheme.Background;
    }

    public void UpdateViewport(ReadingViewport value, int lineHeight)
    {
        value = value with { Position = Math.Clamp(value.Position, 0, value.Maximum) };
        var changed = value != viewport;
        viewport = value; lineStep = Math.Max(1, lineHeight);
        Visible = value.Maximum > 0;
        if (changed) { Invalidate(); if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1); }
    }

    private float Px(float value) => value * DeviceDpi / 96f;
    private RectangleF Track => new((Width - Px(5)) / 2, Px(4), Px(5), Math.Max(0, Height - Px(8)));
    private RectangleF Thumb
    {
        get
        {
            var track = Track;
            var height = Math.Min(track.Height, Math.Max(Px(28), track.Height * viewport.Page / Math.Max(1f, viewport.Content)));
            var top = track.Top + (track.Height - height) * viewport.Position / Math.Max(1f, viewport.Maximum);
            var width = Px(dragging || hovering ? 10 : 8);
            return new((Width - width) / 2, top, width, height);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var trackBrush = new SolidBrush(TrackColor ?? TranslationTheme.Surface);
        using var thumbBrush = new SolidBrush(dragging ? ActiveColor ?? TranslationTheme.Accent : hovering ? ThumbColor ?? TranslationTheme.Muted : ThumbColor ?? Color.FromArgb(84, 105, 125));
        FillCapsule(e.Graphics, trackBrush, Track); FillCapsule(e.Graphics, thumbBrush, Thumb);
        if (Focused && ShowFocusCues)
        {
            using var focus = new Pen(TranslationTheme.Accent);
            using var path = Capsule(Thumb); e.Graphics.DrawPath(focus, path);
        }
    }

    private static GraphicsPath Capsule(RectangleF bounds)
    {
        var path = new GraphicsPath();
        var diameter = Math.Min(bounds.Width, bounds.Height);
        if (diameter <= 0) return path;
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 180);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 0, 180);
        path.CloseFigure(); return path;
    }
    private static void FillCapsule(Graphics graphics, Brush brush, RectangleF bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        using var path = Capsule(bounds); graphics.FillPath(brush, path);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || viewport.Maximum == 0) return;
        Focus();
        if (Thumb.Contains(e.Location)) { dragging = true; dragOffset = e.Y - Thumb.Top; Capture = true; Invalidate(); }
        else Request(viewport.Position + (e.Y < Thumb.Top ? -viewport.Page : viewport.Page));
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging)
        {
            var travel = Track.Height - Thumb.Height;
            var fraction = travel <= 0 ? 0 : Math.Clamp((e.Y - dragOffset - Track.Top) / travel, 0, 1);
            Request((int)Math.Round(viewport.Maximum * fraction));
        }
        else
        {
            var over = Thumb.Contains(e.Location);
            if (over != hovering) { hovering = over; Cursor = over ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) { dragging = false; Capture = false; Invalidate(); }
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    { base.OnMouseCaptureChanged(e); if (!Capture) { dragging = false; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovering = false; if (!dragging) Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e)
    { WheelRequested?.Invoke(e.Delta); if (e is HandledMouseEventArgs handled) handled.Handled = true; }
    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        var next = e.KeyCode switch
        {
            Keys.Up => viewport.Position - lineStep, Keys.Down => viewport.Position + lineStep,
            Keys.PageUp => viewport.Position - viewport.Page, Keys.PageDown => viewport.Position + viewport.Page,
            Keys.Home => 0, Keys.End => viewport.Maximum, _ => (int?)null
        };
        if (next.HasValue) { Request(next.Value); e.Handled = e.SuppressKeyPress = true; }
        else base.OnKeyDown(e);
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    private void Request(int value) => ScrollRequested?.Invoke(Math.Clamp(value, 0, viewport.Maximum));
}
