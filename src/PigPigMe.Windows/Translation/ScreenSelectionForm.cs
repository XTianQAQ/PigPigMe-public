namespace PigPigMe.Windows.Translation;

// The caller owns the temporary frozen backdrop. Nothing is written to disk.
internal sealed class ScreenSelectionForm : Form
{
    private readonly Bitmap backdrop;
    private readonly AppFlowSurface toolbar = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Padding = new Padding(8) };
    private readonly Label sizeLabel = new() { AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(6, 9, 8, 0) };
    private readonly Font hintFont = new("Microsoft YaHei UI", 12, FontStyle.Bold);
    private readonly Font controlFont = new("Microsoft YaHei UI", 10);
    private Point dragStart;
    private Rectangle selection, dragSelection;
    private SelectionHandle operation;
    public Rectangle SelectedArea { get; private set; }

    public ScreenSelectionForm(Screen screen, Bitmap backdrop)
    {
        this.backdrop = backdrop;
        Text = "猪猪 · 框选翻译";
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = true; TopMost = true;
        StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
        Bounds = screen.Bounds; BackColor = Color.Black;
        Cursor = Cursors.Cross; DoubleBuffered = true; KeyPreview = true;
        Font = controlFont;
        var confirm = new AppButton { Text = "确认翻译", Primary = true };
        var cancel = new AppButton { Text = "取消", Quiet = true };
        confirm.Click += (_, _) => Confirm();
        cancel.Click += (_, _) => Cancel();
        toolbar.Controls.Add(sizeLabel); toolbar.Controls.Add(cancel); toolbar.Controls.Add(confirm);
        AppTheme.Apply(toolbar);
        Controls.Add(toolbar); toolbar.Visible = false;
    }

    private bool HasSelection => selection.Width >= SelectionGeometry.MinimumSize && selection.Height >= SelectionGeometry.MinimumSize;
    private int HandleRadius => Math.Max(5, (int)Math.Round(6 * DeviceDpi / 96.0));

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.DrawImageUnscaled(backdrop, Point.Empty);
        using (var shade = new SolidBrush(Color.FromArgb(105, Color.Black)))
        using (var outside = new Region(ClientRectangle))
        {
            if (selection.Width > 0 && selection.Height > 0) outside.Exclude(selection);
            e.Graphics.FillRegion(shade, outside);
        }
        var hint = HasSelection ? "框内拖动可移动 · 拖边缘或角可缩放 · 确认后翻译" : "拖动框选翻译范围 · Esc 取消";
        using (var fill = new SolidBrush(Color.FromArgb(246, AppTheme.Surface)))
        {
            var hintSize = TextRenderer.MeasureText(hint, hintFont);
            using var shape = AppTheme.Rounded(new RectangleF(18, 18, hintSize.Width + 24, hintSize.Height + 16), 8);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; e.Graphics.FillPath(fill, shape);
            TextRenderer.DrawText(e.Graphics, hint, hintFont, new Point(30, 26), AppTheme.Text);
        }
        if (selection.Width <= 0 || selection.Height <= 0) return;
        using var pen = new Pen(TranslationTheme.Accent, 2);
        e.Graphics.DrawRectangle(pen, selection);
        if (!HasSelection) return;
        var middleX = selection.Left + selection.Width / 2; var middleY = selection.Top + selection.Height / 2;
        var handles = new[]
        {
            new Point(selection.Left, selection.Top), new Point(middleX, selection.Top), new Point(selection.Right, selection.Top),
            new Point(selection.Left, middleY), new Point(selection.Right, middleY),
            new Point(selection.Left, selection.Bottom), new Point(middleX, selection.Bottom), new Point(selection.Right, selection.Bottom)
        };
        var radius = Math.Max(3, HandleRadius - 2);
        foreach (var point in handles)
        {
            var rect = new Rectangle(point.X - radius, point.Y - radius, radius * 2, radius * 2);
            using var handleFill = new SolidBrush(AppTheme.Accent); e.Graphics.FillEllipse(handleFill, rect); e.Graphics.DrawEllipse(pen, rect);
        }
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right) { Cancel(); return; }
        if (e.Button != MouseButtons.Left) return;
        operation = SelectionGeometry.HitTest(selection, e.Location, HandleRadius);
        dragStart = e.Location; dragSelection = selection;
        if (operation == SelectionHandle.None) { operation = SelectionHandle.Create; selection = Rectangle.Empty; }
        toolbar.Visible = false; Capture = true; Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (operation == SelectionHandle.None)
        {
            Cursor = CursorFor(SelectionGeometry.HitTest(selection, e.Location, HandleRadius));
            return;
        }
        UpdateDrag(e.Location);
    }

    private void UpdateDrag(Point point)
    {
        selection = operation == SelectionHandle.Create
            ? SelectionGeometry.FromPoints(dragStart, point, ClientRectangle)
            : SelectionGeometry.Adjust(dragSelection, operation, new Point(point.X - dragStart.X, point.Y - dragStart.Y), ClientRectangle);
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || operation == SelectionHandle.None) return;
        UpdateDrag(e.Location);
        FinishDrag();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && operation != SelectionHandle.None) FinishDrag();
    }

    private void FinishDrag()
    {
        operation = SelectionHandle.None; Capture = false;
        if (!HasSelection) selection = Rectangle.Empty;
        UpdateToolbar(); Invalidate();
    }

    private void UpdateToolbar()
    {
        if (!HasSelection) { toolbar.Visible = false; return; }
        sizeLabel.Text = $"{selection.Width} × {selection.Height}";
        toolbar.Visible = true; toolbar.PerformLayout();
        var size = toolbar.GetPreferredSize(Size.Empty);
        var x = Math.Clamp(selection.Right - size.Width, 0, Math.Max(0, ClientSize.Width - size.Width));
        var y = selection.Bottom + 14;
        if (y + size.Height > ClientSize.Height) y = selection.Top - size.Height - 14;
        y = Math.Clamp(y, 0, Math.Max(0, ClientSize.Height - size.Height));
        toolbar.Location = new Point(x, y); toolbar.BringToFront();
    }

    private void Confirm()
    {
        if (!HasSelection || operation != SelectionHandle.None) return;
        SelectedArea = RectangleToScreen(selection);
        DialogResult = DialogResult.OK; Close();
    }
    private void Cancel() { DialogResult = DialogResult.Cancel; Close(); }

    private static Cursor CursorFor(SelectionHandle handle) => handle switch
    {
        SelectionHandle.Move => Cursors.SizeAll,
        SelectionHandle.Left or SelectionHandle.Right => Cursors.SizeWE,
        SelectionHandle.Top or SelectionHandle.Bottom => Cursors.SizeNS,
        SelectionHandle.Left | SelectionHandle.Top or SelectionHandle.Right | SelectionHandle.Bottom => Cursors.SizeNWSE,
        SelectionHandle.Right | SelectionHandle.Top or SelectionHandle.Left | SelectionHandle.Bottom => Cursors.SizeNESW,
        _ => Cursors.Cross
    };

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Cancel(); return true; }
        if (keyData == Keys.Enter) { Confirm(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) hintFont.Dispose();
        base.Dispose(disposing);
        if (disposing) controlFont.Dispose();
    }
}
