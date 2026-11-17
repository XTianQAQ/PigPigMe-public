using PigPigMe.Windows.Translation;

namespace PigPigMe.Windows.UI;

internal sealed class AppDialog : PinnableForm
{
    private AppDialog(string message, string title)
    {
        Text = title; AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(600, 390); MinimumSize = new Size(500, 320);
        StartPosition = FormStartPosition.CenterParent;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(24, 12, 24, 16), RowCount = 3 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        layout.Controls.Add(new Label { Text = title, Font = AppTheme.Section, Dock = DockStyle.Fill }, 0, 0);
        var body = new ReadingTextBox { Text = message, Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, DetectUrls = false, Font = AppTheme.Body, AccessibleName = "详细信息" };
        var scroll = new ReadingScrollBar { TrackColor = AppTheme.Surface, ThumbColor = AppTheme.Dim, ActiveColor = AppTheme.Accent, AccessibleName = "详细信息滚动条" }; body.Bind(scroll);
        var surface = new AppSurface { Dock = DockStyle.Fill, Padding = new Padding(16) }; surface.Controls.Add(body); surface.Controls.Add(scroll); layout.Controls.Add(surface, 0, 1);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 12, 0, 0) };
        var close = new AppButton { Text = "知道了", Primary = true, DialogResult = DialogResult.OK }; buttons.Controls.Add(close); layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout); layout.BringToFront(); AppTheme.Apply(this); AcceptButton = close; CancelButton = close;
        Shown += (_, _) => BeginInvoke(() => { NativeWindow.ShowWithoutFocus(this); close.Focus(); });
    }
    public static void Show(string message, string title, IWin32Window? owner = null)
    {
        using var dialog = new AppDialog(message, title);
        dialog.IsPinned = owner is Form { TopMost: true };
        if (owner == null) dialog.ShowDialog(); else dialog.ShowDialog(owner);
    }
}

internal sealed class AppFlowSurface : FlowLayoutPanel
{
    public AppFlowSurface() { DoubleBuffered = true; SetStyle(ControlStyles.ResizeRedraw, true); Padding = new Padding(8); BackColor = AppTheme.Surface; }
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width <= 0 || Height <= 0) return;
        using var path = AppTheme.Rounded(new RectangleF(0, 0, Width, Height), 8 * DeviceDpi / 96f);
        var old = Region; Region = new Region(path); old?.Dispose();
    }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(AppTheme.Surface);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var path = AppTheme.Rounded(new RectangleF(.5f, .5f, Width - 1, Height - 1), 8 * DeviceDpi / 96f);
        using var border = new Pen(AppTheme.Border); e.Graphics.DrawPath(border, path);
    }
}
