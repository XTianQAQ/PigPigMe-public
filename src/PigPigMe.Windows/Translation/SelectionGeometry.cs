using System.Drawing;

namespace PigPigMe.Windows.Translation;

[Flags]
internal enum SelectionHandle { None = 0, Move = 1, Left = 2, Right = 4, Top = 8, Bottom = 16, Create = 32 }

internal static class SelectionGeometry
{
    public const int MinimumSize = 8;

    public static Rectangle FromPoints(Point start, Point end, Rectangle bounds)
    {
        start = Clamp(start, bounds); end = Clamp(end, bounds);
        return Rectangle.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y),
            Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
    }

    public static SelectionHandle HitTest(Rectangle area, Point point, int radius)
    {
        if (area.Width < MinimumSize || area.Height < MinimumSize) return SelectionHandle.None;
        if (point.X < area.Left - radius || point.X > area.Right + radius ||
            point.Y < area.Top - radius || point.Y > area.Bottom + radius) return SelectionHandle.None;
        var result = SelectionHandle.None;
        if (Math.Abs(point.X - area.Left) <= radius) result |= SelectionHandle.Left;
        else if (Math.Abs(point.X - area.Right) <= radius) result |= SelectionHandle.Right;
        if (Math.Abs(point.Y - area.Top) <= radius) result |= SelectionHandle.Top;
        else if (Math.Abs(point.Y - area.Bottom) <= radius) result |= SelectionHandle.Bottom;
        return result != SelectionHandle.None ? result : area.Contains(point) ? SelectionHandle.Move : SelectionHandle.None;
    }

    public static Rectangle Adjust(Rectangle initial, SelectionHandle handle, Point delta, Rectangle bounds)
    {
        if (handle == SelectionHandle.Move)
            return new Rectangle(Math.Clamp(initial.X + delta.X, bounds.Left, bounds.Right - initial.Width),
                Math.Clamp(initial.Y + delta.Y, bounds.Top, bounds.Bottom - initial.Height), initial.Width, initial.Height);
        var left = initial.Left; var right = initial.Right; var top = initial.Top; var bottom = initial.Bottom;
        if (handle.HasFlag(SelectionHandle.Left)) left = Math.Clamp(left + delta.X, bounds.Left, right - MinimumSize);
        if (handle.HasFlag(SelectionHandle.Right)) right = Math.Clamp(right + delta.X, left + MinimumSize, bounds.Right);
        if (handle.HasFlag(SelectionHandle.Top)) top = Math.Clamp(top + delta.Y, bounds.Top, bottom - MinimumSize);
        if (handle.HasFlag(SelectionHandle.Bottom)) bottom = Math.Clamp(bottom + delta.Y, top + MinimumSize, bounds.Bottom);
        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    private static Point Clamp(Point point, Rectangle bounds) => new(
        Math.Clamp(point.X, bounds.Left, bounds.Right), Math.Clamp(point.Y, bounds.Top, bounds.Bottom));
}
