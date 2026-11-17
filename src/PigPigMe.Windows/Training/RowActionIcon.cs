using System.Drawing.Drawing2D;

namespace PigPigMe.Windows.Training;

// One outline family, drawn as vectors so the small controls stay sharp at any DPI.
internal static class RowActionIcon
{
    internal static RectangleF ButtonBounds(Rectangle cell, float scale) => new(
        cell.Left + 4 * scale, cell.Top + (cell.Height - 40 * scale) / 2,
        cell.Width - 8 * scale, 40 * scale);

    internal static void Draw(Graphics graphics, string action, RectangleF bounds, Color color, bool pinned)
    {
        var state = graphics.Save();
        try
        {
            var size = Math.Min(bounds.Width, bounds.Height);
            graphics.TranslateTransform(bounds.Left + (bounds.Width - size) / 2, bounds.Top + (bounds.Height - size) / 2);
            graphics.ScaleTransform(size / 24, size / 24);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(color, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            using var path = new GraphicsPath();
            switch (action)
            {
                case "open":
                    path.AddLine(10, 3, 5, 3);
                    path.AddBezier(5, 3, 3.9f, 3, 3, 3.9f, 3, 5);
                    path.AddLine(3, 5, 3, 19);
                    path.AddBezier(3, 19, 3, 20.1f, 3.9f, 21, 5, 21);
                    path.AddLine(5, 21, 19, 21);
                    path.AddBezier(19, 21, 20.1f, 21, 21, 20.1f, 21, 19);
                    path.AddLine(21, 19, 21, 14);
                    graphics.DrawPath(pen, path);
                    graphics.DrawLines(pen, [new(15, 3), new(21, 3), new(21, 9)]);
                    graphics.DrawLine(pen, 21, 3, 10, 14);
                    break;
                case "edit":
                    path.AddPolygon([new(4, 20), new(5, 15), new(17, 3), new(21, 7), new(9, 19)]);
                    graphics.DrawPath(pen, path);
                    graphics.DrawLine(pen, 14, 6, 18, 10);
                    break;
                case "pin":
                    path.AddPolygon([new(8, 3), new(16, 3), new(15, 10), new(19, 14), new(19, 16), new(5, 16), new(5, 14), new(9, 10)]);
                    if (pinned)
                    {
                        using var fill = new SolidBrush(Color.FromArgb(85, color));
                        graphics.FillPath(fill, path);
                    }
                    graphics.DrawPath(pen, path);
                    graphics.DrawLine(pen, 12, 16, 12, 22);
                    break;
                case "remove":
                    graphics.DrawLine(pen, 3, 6, 21, 6);
                    graphics.DrawLines(pen, [new(9, 6), new(9, 3), new(15, 3), new(15, 6)]);
                    path.AddLine(5, 6, 6, 19);
                    path.AddBezier(6, 19, 6.1f, 20.2f, 6.8f, 21, 8, 21);
                    path.AddLine(8, 21, 16, 21);
                    path.AddBezier(16, 21, 17.2f, 21, 17.9f, 20.2f, 18, 19);
                    path.AddLine(18, 19, 19, 6);
                    graphics.DrawPath(pen, path);
                    graphics.DrawLine(pen, 10, 10, 10, 17);
                    graphics.DrawLine(pen, 14, 10, 14, 17);
                    break;
            }
        }
        finally { graphics.Restore(state); }
    }
}
