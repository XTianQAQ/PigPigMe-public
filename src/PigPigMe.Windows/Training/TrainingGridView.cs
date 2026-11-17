namespace PigPigMe.Windows.Training;

// Keep DataGridView's native cells, selection and hit testing. The viewport clips
// the fractional first row while a fixed header stays outside the scrolling body.
internal sealed class TrainingGridView : Panel
{
    private readonly Panel body = new() { Dock = DockStyle.Fill };
    private readonly Panel header = new() { Dock = DockStyle.Top };
    private readonly TrainingGrid grid;
    public int PageHeight => body.ClientSize.Height;

    public TrainingGridView(TrainingGrid grid)
    {
        this.grid = grid; Dock = DockStyle.Fill;
        DoubleBuffered = true; grid.Dock = DockStyle.None;
        body.Controls.Add(grid); Controls.Add(body); Controls.Add(header);
        body.SizeChanged += (_, _) => grid.RefreshScroll();
        grid.ColumnAdded += (_, _) => RebuildHeader();
        grid.ColumnWidthChanged += (_, _) => LayoutHeader();
        grid.ColumnDisplayIndexChanged += (_, _) => LayoutHeader();
        grid.ColumnHeadersHeightChanged += (_, _) => LayoutHeader();
        RebuildHeader();
    }

    private void RebuildHeader()
    {
        foreach (var control in header.Controls.Cast<Control>().ToArray()) control.Dispose();
        foreach (DataGridViewColumn column in grid.Columns)
        {
            var label = new HeaderLabel(column) { Text = column.HeaderText, Tag = column, AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft, Font = AppTheme.Small, ForeColor = AppTheme.Dim,
                BackColor = AppTheme.Surface, AccessibleRole = AccessibleRole.ColumnHeader };
            header.Controls.Add(label);
        }
        LayoutHeader();
    }

    private void LayoutHeader()
    {
        if (IsDisposed) return;
        header.Height = grid.ColumnHeadersHeight;
        foreach (Control label in header.Controls)
        {
            var column = (DataGridViewColumn)label.Tag!;
            label.ForeColor = AppTheme.Dim;
            label.Visible = column.Visible;
            if (!column.Visible) continue;
            var rect = grid.GetCellDisplayRectangle(column.Index, -1, false);
            label.SetBounds(rect.Left, 0, rect.Width, header.Height);
            var inset = grid.IsActionColumn(column.Index) ? 6 : grid.CellInsets.Left;
            label.Padding = new Padding((int)(inset * grid.DeviceDpi / 96f), 0, 0, 0);
        }
    }

    public void SetOffset(int pixels)
    {
        var rowHeight = grid.ItemHeight;
        var partial = pixels % rowHeight;
        var bounds = new Rectangle(0, -grid.ColumnHeadersHeight - partial, body.ClientSize.Width,
            grid.ColumnHeadersHeight + body.ClientSize.Height + partial);
        var boundsChanged = grid.Bounds != bounds;
        if (boundsChanged) grid.Bounds = bounds;
        if (grid.Columns.Contains("action/open"))
        {
            // The action rail must stay inside the clipped native data area, including
            // its scrollbar gutter, instead of being pushed out by Fill auto-sizing.
            var content = grid.Columns.Cast<DataGridViewColumn>().First(c => c.HeaderText == "内容");
            content.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
            content.Resizable = DataGridViewTriState.False;
            var fixedWidth = grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible && c != content).Sum(c => c.Width);
            content.Width = Math.Max(content.MinimumWidth, body.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - fixedWidth - 2);
        }
        var overflow = grid.Columns.GetColumnsWidth(DataGridViewElementStates.Visible) - grid.ClientSize.Width;
        if (overflow > 0)
        {
            var flexible = grid.Columns.Cast<DataGridViewColumn>().FirstOrDefault(c => c.InheritedAutoSizeMode == DataGridViewAutoSizeColumnMode.Fill);
            if (flexible != null) flexible.Width = Math.Max(flexible.MinimumWidth, flexible.Width - overflow);
        }
        var index = pixels / rowHeight;
        if (grid.Rows.Count > 0 && grid.FirstDisplayedScrollingRowIndex != index)
            grid.FirstDisplayedScrollingRowIndex = Math.Min(grid.Rows.Count - 1, index);
        if (boundsChanged || grid.PixelScrolling) LayoutHeader();
    }

    private sealed class HeaderLabel(DataGridViewColumn column) : Label
    {
        private bool resizing;
        private int startX, startWidth;
        private bool CanResize(int x) => x >= Width - 6 && column.DataGridView?.AllowUserToResizeColumns == true && column.Resizable != DataGridViewTriState.False;
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !CanResize(e.X)) return;
            startX = System.Windows.Forms.Cursor.Position.X; startWidth = column.Width; resizing = true; Capture = true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (resizing) column.Width = Math.Max(column.MinimumWidth, startWidth + System.Windows.Forms.Cursor.Position.X - startX);
            Cursor = resizing || CanResize(e.X) ? Cursors.VSplit : Cursors.Default;
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) { resizing = false; Capture = false; } }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) resizing = false; }
    }
}
