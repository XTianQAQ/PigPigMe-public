using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace PigPigMe.Windows.Translation;

// Keep the native resizable/system-menu window styles, and draw the extra caption button in client space.
internal class PinnableForm : Form
{
    private readonly WindowCaption caption;
    private readonly ToolTip tips = new() { InitialDelay = 450, ReshowDelay = 150, AutoPopDelay = 3500, ShowAlways = true };
    private bool maximizingPressed;
    public event Action<bool>? PinChanged;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color ChromeBackground { get; set; } = TranslationTheme.Background;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color ChromeText { get; set; } = TranslationTheme.Text;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color ChromeMuted { get; set; } = TranslationTheme.Muted;

    protected PinnableForm()
    {
        AppTheme.Window(this);
        Padding = new Padding(6);
        caption = new WindowCaption(this) { Dock = DockStyle.Top, Height = 38 };
        Controls.Add(caption);
        tips.OwnerDraw = true;
        tips.BackColor = TranslationTheme.Surface; tips.ForeColor = TranslationTheme.Text;
        tips.Popup += (_, e) => e.ToolTipSize = TextRenderer.MeasureText(tips.GetToolTip(e.AssociatedControl), Font) + new Size(16, 8);
        tips.Draw += (_, e) =>
        {
            using var background = new SolidBrush(TranslationTheme.Surface);
            using var border = new Pen(TranslationTheme.Border);
            e.Graphics.FillRectangle(background, e.Bounds); e.Graphics.DrawRectangle(border, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
            TextRenderer.DrawText(e.Graphics, e.ToolTipText, Font, e.Bounds, TranslationTheme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        };
        tips.SetToolTip(caption.Pin, "取消置顶"); tips.SetToolTip(caption.Minimize, "最小化");
        tips.SetToolTip(caption.Maximize, "最大化 / 还原"); tips.SetToolTip(caption.CloseButton, "关闭");
        caption.Pin.Click += (_, _) => IsPinned = !IsPinned;
        caption.Minimize.Click += (_, _) => WindowState = FormWindowState.Minimized;
        caption.Maximize.Click += (_, _) => ToggleMaximize();
        caption.CloseButton.Click += (_, _) => Close();
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool IsPinned
    {
        get => TopMost;
        set
        {
            var changed = TopMost != value;
            TopMost = value;
            caption.Pin.Pinned = value;
            caption.Pin.AccessibleName = value ? "取消置顶" : "置顶";
            caption.Pin.AccessibleDescription = value ? "已置顶，点击后允许其他窗口覆盖" : "未置顶，点击后保持在其他窗口上方";
            tips.SetToolTip(caption.Pin, value ? "已置顶，点击取消" : "置顶");
            caption.Pin.Invalidate();
            if (changed) PinChanged?.Invoke(value);
        }
    }

    private void ToggleMaximize() => WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        // WinForms applies the monitor's DPI after the constructor positions the window.
        // Fit the scaled bounds so the caption and primary action remain on screen.
        BeginInvoke(() =>
        {
            if (IsDisposed || WindowState != FormWindowState.Normal) return;
            var work = Screen.FromRectangle(Bounds).WorkingArea;
            Size = new Size(Math.Min(Width, work.Width), Math.Min(Height, work.Height));
            Location = new Point(Math.Clamp(Left, work.Left, Math.Max(work.Left, work.Right - Width)),
                Math.Clamp(Top, work.Top, Math.Max(work.Top, work.Bottom - Height)));
        });
    }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); caption?.Invalidate(); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); caption?.InvalidateCaption(); }
    protected override void OnActivated(EventArgs e) { base.OnActivated(e); caption?.InvalidateCaption(); }
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); caption?.InvalidateCaption(); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var margins = new FrameMargins { Left = 1, Right = 1, Top = 1, Bottom = 1 };
        try { DwmExtendFrameIntoClientArea(Handle, ref margins); }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x00A1 && message.WParam.ToInt32() == 9)
        {
            maximizingPressed = true; Capture = true;
            caption.Maximize.CaptionHover = true; caption.Maximize.Invalidate();
            message.Result = IntPtr.Zero; return;
        }
        if (maximizingPressed && message.Msg == 0x0202)
        {
            maximizingPressed = false; Capture = false;
            if (OverMaximize(PointToClient(Cursor.Position))) ToggleMaximize();
            caption.Maximize.CaptionHover = false; caption.Maximize.Invalidate();
            message.Result = IntPtr.Zero; return;
        }
        if (maximizingPressed && message.Msg == 0x0200)
        {
            caption.Maximize.CaptionHover = OverMaximize(PointToClient(Cursor.Position)); caption.Maximize.Invalidate();
            message.Result = IntPtr.Zero; return;
        }
        if (message.Msg == 0x0215) maximizingPressed = false;
        if (message.Msg == 0x0083 && message.WParam != IntPtr.Zero)
        { message.Result = IntPtr.Zero; return; }
        if (message.Msg == 0x0024)
        {
            base.WndProc(ref message);
            var info = Marshal.PtrToStructure<MinMaxInfo>(message.LParam);
            var screen = Screen.FromHandle(Handle); var work = screen.WorkingArea;
            info.MaxPosition = new NativePoint { X = work.Left - screen.Bounds.Left, Y = work.Top - screen.Bounds.Top };
            info.MaxSize = new NativePoint { X = work.Width, Y = work.Height };
            Marshal.StructureToPtr(info, message.LParam, false); return;
        }
        if (message.Msg == 0x0084)
        {
            var point = PointToClient(ScreenPoint(message.LParam));
            var edge = Math.Max(5, (int)Math.Round(6 * DeviceDpi / 96.0));
            if (WindowState == FormWindowState.Normal)
            {
                var left = point.X < edge; var right = point.X >= ClientSize.Width - edge;
                var top = point.Y < edge; var bottom = point.Y >= ClientSize.Height - edge;
                var hit = top && left ? 13 : top && right ? 14 : bottom && left ? 16 : bottom && right ? 17 :
                    left ? 10 : right ? 11 : top ? 12 : bottom ? 15 : 0;
                if (hit != 0) { message.Result = new IntPtr(hit); return; }
            }
            if (caption != null && caption.Bounds.Contains(point))
            {
                var local = new Point(point.X - caption.Left, point.Y - caption.Top);
                var hit = caption.Maximize.Bounds.Contains(local) ? 9 :
                    caption.Pin.Bounds.Contains(local) || caption.Minimize.Bounds.Contains(local) || caption.CloseButton.Bounds.Contains(local) ? 1 : 2;
                message.Result = new IntPtr(hit); return;
            }
        }
        if (message.Msg == 0x00A0 && caption != null)
        {
            caption.Maximize.CaptionHover = message.WParam.ToInt32() == 9;
            caption.Maximize.Invalidate();
            if (caption.Maximize.CaptionHover)
            {
                var tracking = new MouseTracking { Size = Marshal.SizeOf<MouseTracking>(), Flags = 0x12, Window = Handle };
                TrackMouseEvent(ref tracking);
                message.Result = IntPtr.Zero; return;
            }
        }
        if (message.Msg == 0x02A2 && caption != null)
        { caption.Maximize.CaptionHover = false; caption.Maximize.Invalidate(); }
        base.WndProc(ref message);
    }

    protected override void Dispose(bool disposing)
    { if (disposing) tips.Dispose(); base.Dispose(disposing); }

    private static Point ScreenPoint(IntPtr value) => new(unchecked((short)(value.ToInt64() & 65535)), unchecked((short)(value.ToInt64() >> 16)));
    private bool OverMaximize(Point point) => caption != null && caption.Maximize.Bounds.Contains(new Point(point.X - caption.Left, point.Y - caption.Top));
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct MinMaxInfo { public NativePoint Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize; }
    [StructLayout(LayoutKind.Sequential)] private struct FrameMargins { public int Left, Right, Top, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseTracking { public int Size; public uint Flags; public IntPtr Window; public uint HoverTime; }
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref FrameMargins margins);
    [DllImport("user32.dll")] private static extern bool TrackMouseEvent(ref MouseTracking tracking);
}

internal enum CaptionGlyph { Pin, Minimize, Maximize, Close }

internal sealed class WindowCaption : Control
{
    private readonly PinnableForm owner;
    public WindowCaptionButton Pin { get; } = new(CaptionGlyph.Pin) { AccessibleName = "置顶" };
    public WindowCaptionButton Minimize { get; } = new(CaptionGlyph.Minimize) { AccessibleName = "最小化" };
    public WindowCaptionButton Maximize { get; } = new(CaptionGlyph.Maximize) { AccessibleName = "最大化 / 还原" };
    public WindowCaptionButton CloseButton { get; } = new(CaptionGlyph.Close) { AccessibleName = "关闭" };

    public WindowCaption(PinnableForm owner)
    {
        this.owner = owner; DoubleBuffered = true;
        Controls.Add(Pin); Controls.Add(Minimize); Controls.Add(Maximize); Controls.Add(CloseButton);
        AccessibleName = "窗口标题栏";
    }
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var width = (int)Math.Round(46 * DeviceDpi / 96.0);
        var x = Width;
        foreach (var button in new[] { CloseButton, Maximize, Minimize, Pin })
        { x -= width; button.SetBounds(x, 0, width, Height); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(owner.ChromeBackground);
        TextRenderer.DrawText(e.Graphics, owner.Text, Font,
            new Rectangle(12, 0, Math.Max(0, Pin.Left - 24), Height), owner.ContainsFocus ? owner.ChromeText : owner.ChromeMuted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
    }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0084) { message.Result = new IntPtr(-1); return; }
        base.WndProc(ref message);
    }
    public void InvalidateCaption() { Invalidate(); foreach (Control button in Controls) button.Invalidate(); }
}

internal sealed class WindowCaptionButton(CaptionGlyph glyph) : Button
{
    private bool hovering, pressed;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Pinned { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool CaptionHover { get; set; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var owner = FindForm() as PinnableForm;
        e.Graphics.Clear(owner?.ChromeBackground ?? TranslationTheme.Background);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var hover = hovering || CaptionHover;
        if (hover || pressed || glyph == CaptionGlyph.Pin && Pinned)
        {
            var color = glyph == CaptionGlyph.Close && hover ? Color.FromArgb(181, 48, 61) :
                glyph == CaptionGlyph.Pin && Pinned ? AppTheme.Selected : AppTheme.Hover;
            using var brush = new SolidBrush(color);
            using var shape = RoundRect(new RectangleF(2, 3, Math.Max(1, Width - 4), Math.Max(1, Height - 6)), 5);
            e.Graphics.FillPath(brush, shape);
        }
        var scale = DeviceDpi / 96f;
        e.Graphics.TranslateTransform(Width / 2f, Height / 2f);
        e.Graphics.ScaleTransform(scale, scale);
        using var pen = new Pen(glyph == CaptionGlyph.Pin && Pinned ? TranslationTheme.Accent : owner?.ChromeText ?? TranslationTheme.Text, 1.15f);
        switch (glyph)
        {
            case CaptionGlyph.Pin:
                if (!Pinned) e.Graphics.RotateTransform(-35);
                e.Graphics.DrawPolygon(pen, [new PointF(-4, -6), new(4, -6), new(2, -3), new(2, 1), new(4, 3), new(-4, 3), new(-2, 1), new(-2, -3)]);
                e.Graphics.DrawLine(pen, 0, 3, 0, 8); break;
            case CaptionGlyph.Minimize: e.Graphics.DrawLine(pen, -5, 1, 5, 1); break;
            case CaptionGlyph.Maximize:
                if (FindForm()?.WindowState == FormWindowState.Maximized)
                { e.Graphics.DrawLines(pen, [new PointF(-2, -5), new(5, -5), new(5, 2)]); e.Graphics.DrawRectangle(pen, -5, -2, 7, 7); }
                else e.Graphics.DrawRectangle(pen, -5, -5, 10, 10);
                break;
            case CaptionGlyph.Close: e.Graphics.DrawLine(pen, -5, -5, 5, 5); e.Graphics.DrawLine(pen, -5, 5, 5, -5); break;
        }
        e.Graphics.ResetTransform();
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4), TranslationTheme.Accent, TranslationTheme.Background);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovering = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovering = pressed = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = e.Button == MouseButtons.Left; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0084 && glyph == CaptionGlyph.Maximize) { message.Result = new IntPtr(-1); return; }
        base.WndProc(ref message);
    }
    private static GraphicsPath RoundRect(RectangleF rectangle, float radius)
    {
        var path = new GraphicsPath(); var d = radius * 2;
        path.AddArc(rectangle.Left, rectangle.Top, d, d, 180, 90); path.AddArc(rectangle.Right - d, rectangle.Top, d, d, 270, 90);
        path.AddArc(rectangle.Right - d, rectangle.Bottom - d, d, d, 0, 90); path.AddArc(rectangle.Left, rectangle.Bottom - d, d, d, 90, 90);
        path.CloseFigure(); return path;
    }
}
