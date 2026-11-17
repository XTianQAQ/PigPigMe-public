using System.Drawing;
using PigPigMe.Windows.Translation;

internal static class SelectionChecks
{
    public static void Run(Action<bool, string> check)
    {
        var bounds = new Rectangle(0, 0, 800, 600);
        var initial = new Rectangle(100, 100, 300, 200);
        check(SelectionGeometry.FromPoints(new(900, 700), new(-20, 50), bounds) == new Rectangle(0, 50, 800, 550),
            "Reverse screenshot drawing stays inside the monitor");
        check(SelectionGeometry.Adjust(initial, SelectionHandle.Move, new(1000, -1000), bounds) == new Rectangle(500, 0, 300, 200),
            "Moving a screenshot selection preserves its size and clamps at screen edges");
        check(SelectionGeometry.HitTest(initial, new(100, 100), 6) == (SelectionHandle.Left | SelectionHandle.Top) &&
            SelectionGeometry.HitTest(initial, new(400, 300), 6) == (SelectionHandle.Right | SelectionHandle.Bottom) &&
            SelectionGeometry.HitTest(initial, new(250, 200), 6) == SelectionHandle.Move &&
            SelectionGeometry.HitTest(initial, new(50, 50), 6) == SelectionHandle.None,
            "Screenshot corners resize, the interior moves, and the exterior starts a new selection");
        var expanded = SelectionGeometry.Adjust(initial, SelectionHandle.Right | SelectionHandle.Bottom, new(1000, 1000), bounds);
        check(expanded == Rectangle.FromLTRB(100, 100, 800, 600), "Corner resizing keeps the opposite corner fixed and stops at the monitor boundary");
        var shrunk = SelectionGeometry.Adjust(initial, SelectionHandle.Left | SelectionHandle.Top, new(1000, 1000), bounds);
        check(shrunk.Width == 8 && shrunk.Height == 8 && shrunk.Right == initial.Right && shrunk.Bottom == initial.Bottom,
            "Resizing across the opposite edge retains a valid minimum crop");
    }
}
