using PigPigMe.Core;

namespace PigPigMe.Windows.Training;

internal sealed record PracticeRemoval(object Entry, Func<bool> Restore)
{
    public static PracticeRemoval? Remove(TrainingData data, object entry, Action save)
    {
        switch (entry)
        {
            case TrainingContest contest when contest.Custom:
                return RemoveItem(data, data.Contests, contest, c => c.Id == contest.Id, contest.PinOrder, null, save);
            case TrainingContest contest:
                return RemoveVp(data, contest, save);
            case UpsolveItem problem:
                return RemoveItem(data, data.Upsolves, problem, p => p.Id == problem.Id ||
                    (p.Platform == problem.Platform && p.ProblemKey.Equals(problem.ProblemKey, StringComparison.OrdinalIgnoreCase) &&
                    (p.AutomaticFor.Length == 0 || problem.AutomaticFor.Length == 0 ||
                    p.AutomaticFor.Equals(problem.AutomaticFor, StringComparison.OrdinalIgnoreCase))),
                    problem.PinOrder, data.AutomaticKey(problem.Platform, "problem", problem.ProblemKey), save);
            default:
                return null;
        }
    }

    private static PracticeRemoval? RemoveItem<T>(TrainingData data, List<T> items, T item,
        Predicate<T> matches, long pinOrder, string? key, Action save) where T : class
    {
        var index = items.IndexOf(item);
        if (index < 0) return null;

        var ignored = data.IgnoredAutomatic;
        var addedKey = key != null && ignored.Add(key) ? key : null;
        items.RemoveAt(index);
        SaveRemoval(data, pinOrder, save, () =>
        {
            items.Insert(index, item);
            if (addedKey != null) ignored.Remove(addedKey);
        });

        return new PracticeRemoval(item, () =>
        {
            if (items.Exists(matches)) return false;
            var position = Math.Min(index, items.Count);
            items.Insert(position, item);
            var removedKey = addedKey != null && ignored.Remove(addedKey);
            SaveOrRevert(save, () =>
            {
                items.RemoveAt(position);
                if (removedKey) ignored.Add(addedKey!);
            });
            return true;
        });
    }

    public static PracticeRemoval? RemoveVp(TrainingData data, TrainingContest contest, Action save, TrainingContest? edited = null)
    {
        var index = data.Contests.IndexOf(contest);
        if (index < 0 || !contest.WantVp) return null;

        var original = new VpPlan(contest);
        var key = data.AutomaticKey(contest.Platform, "contest", contest.Id);
        var addedKey = data.IgnoredAutomatic.Add(key);
        if (edited != null) data.Contests[index] = edited;
        else (original with { Wanted = false, Done = false, Time = null, Account = "", Pin = 0 }).Apply(contest);
        SaveRemoval(data, original.Pin, save, () =>
        {
            data.Contests[index] = contest;
            original.Apply(contest);
            if (addedKey) data.IgnoredAutomatic.Remove(key);
        });

        return new PracticeRemoval(contest, () =>
        {
            var current = data.Contests.Find(c => c.Id == contest.Id);
            if (current == null || current.WantVp) return false;

            var beforeUndo = new VpPlan(current);
            original.Apply(current);
            var removedKey = addedKey && data.IgnoredAutomatic.Remove(key);
            SaveOrRevert(save, () =>
            {
                beforeUndo.Apply(current);
                if (removedKey) data.IgnoredAutomatic.Add(key);
            });
            return true;
        });
    }

    private static void SaveRemoval(TrainingData data, long pinOrder, Action save, Action revert)
    {
        // Older files may only record the highest pin on the entry being removed.
        var previousSequence = data.PinSequence;
        data.PinSequence = Math.Max(previousSequence, pinOrder);
        SaveOrRevert(save, () =>
        {
            data.PinSequence = previousSequence;
            revert();
        });
    }

    private static void SaveOrRevert(Action save, Action revert)
    {
        try { save(); }
        catch { revert(); throw; }
    }

    private sealed record VpPlan(bool Wanted, bool Done, DateTimeOffset? Time, string Account, long Pin)
    {
        public VpPlan(TrainingContest contest) : this(contest.WantVp, contest.VpDone, contest.VpAt, contest.AutomaticVpFor, contest.PinOrder) { }

        public void Apply(TrainingContest contest)
        {
            contest.WantVp = Wanted;
            contest.VpDone = Done;
            contest.VpAt = Time;
            contest.AutomaticVpFor = Account;
            contest.PinOrder = Pin;
        }
    }
}
