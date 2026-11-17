using PigPigMe.Core;

internal static class ListPositionChecks
{
    public static void Run(Action<bool, string> check)
    {
        var position = ListPosition.Capture(["a", "b", "c", "d", "e"], 235, 100, 3);
        bool Near(double a, double b) => Math.Abs(a - b) < .001;
        check(Near(position.RestorePixels(["a", "b", "c", "d", "e"], 100, 100), 235),
            "Editing a row preserves the exact partial-row scroll offset");
        check(Near(position.RestorePixels(["b", "c", "d", "e"], 100, 100), 135),
            "Deleting a row above the viewport keeps the same item at the same screen position");
        check(Near(position.RestorePixels(["a", "b", "d", "e"], 100, 100), 235),
            "Deleting the top visible item anchors its surviving successor rather than jumping to the first row");
        check(Near(position.RestorePixels(["x", "a", "b", "c", "d", "e"], 100, 100), 335),
            "New items inserted above a viewport do not displace the item being read");
        check(position.RestorePixels(["x", "y"], 100, 100) == 0 && position.RestorePixels([], 100, 100) == 0,
            "A genuinely replaced or empty result set starts at a valid first position");
        check(position.RestoreSelection(["b", "c", "d", "e"]) == 2 && position.RestoreSelection(["a", "b", "c", "e"]) == 3,
            "Selection follows its stable identity and selects a neighbor after removal");
        check(Near(position.RestorePixels(["a", "b", "c", "d", "e"], 150, 150), 352.5),
            "A DPI or row-height change preserves the fraction of the first visible row");
        var bottom = ListPosition.Capture(["a", "b", "c", "d", "e", "f"], 450, 100, 5);
        check(bottom.RestorePixels(["a", "b", "c", "d", "e"], 100, 100) == 400,
            "Removing the final item clamps to the new bottom without returning to the top");
        var data = new TrainingData { Contests = [new() { Id = "contest" }], Upsolves = [new() { Id = "problem" }] };
        var contest = data.Contests[0]; var problem = data.Upsolves[0];
        data.TogglePin(contest); data.TogglePin(problem);
        check(contest.PinOrder > 0 && problem.PinOrder > contest.PinOrder, "The latest pinned entry sorts first across both VP contests and problems");
        var previous = problem.PinOrder; data.TogglePin(problem);
        check(problem.PinOrder == 0, "Unpinning returns an entry to its normal ordering");
        data.TogglePin(problem);
        check(problem.PinOrder > previous, "Re-pinning assigns a newer order rather than reusing the old pin time");
        var folder = Path.Combine(Path.GetTempPath(), "pig-pins-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new TrainingStore(folder); store.Save(data); var restored = store.Load();
            check(restored.Contests[0].PinOrder == contest.PinOrder && restored.Upsolves[0].PinOrder == problem.PinOrder && restored.PinSequence == data.PinSequence,
                "Pin ordering survives saving and restarting the application");
            restored.PinSequence = 0; restored.TogglePin(restored.Contests[0]); restored.TogglePin(restored.Contests[0]);
            check(restored.Contests[0].PinOrder > restored.Upsolves[0].PinOrder,
                "Pin ordering remains monotonic when loading entries with an older sequence counter");
        }
        finally { Directory.Delete(folder, true); }
    }
}
