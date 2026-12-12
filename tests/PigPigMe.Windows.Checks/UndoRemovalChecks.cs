using PigPigMe.Core;
using PigPigMe.Windows.Training;
using PigPigMe.Windows.UI;

internal static partial class Program
{
    private static void UndoRemovalChecks(string folder)
    {
        const string account = "fixture";
        const JudgePlatform platform = JudgePlatform.Codeforces;
        var now = DateTimeOffset.UtcNow;
        var official = new TrainingContest
        {
            Id = "cf/1000", Title = "Round (Div. 2)", Platform = platform, WantVp = true, VpDone = true,
            VpAt = now.AddDays(-2), AutomaticVpFor = account, PinOrder = 5, Notes = "official notes",
            Teammates = "partner", Start = now.AddDays(-4), End = now.AddDays(-4).AddHours(2),
            Problems = [new("1000/A", "Official A", "")]
        };
        var custom = new TrainingContest
        {
            Id = "custom", Title = "Custom VP", Custom = true, WantVp = true, VpDone = true, VpAt = official.VpAt,
            PinOrder = 3, Notes = "custom notes", Start = now.AddDays(1), Problems = [new("custom/A", "Custom A", "")]
        };
        var source = new TrainingContest
        {
            Id = "cf/1001", Title = "Round (Div. 3)", Platform = platform, Start = official.Start, End = official.End,
            Problems = [new("1001/A", "Source A", ""), new("1001/B", "Source B", "")]
        };
        var problem = new UpsolveItem
        {
            Id = "problem", Title = "Source B", Platform = platform, ProblemKey = "1001/B", AutomaticFor = account,
            SourceContestId = source.Id, PinOrder = 4, Notes = "problem notes", Contest = source.Title,
            State = PracticeState.Done, AcceptedBy = account, AcceptedAt = now.AddDays(-1)
        };
        var fixture = new TrainingData
        {
            Accounts = new() { [platform] = account }, Coverage = new() { [platform] = new(account, now.AddDays(-5), now) },
            Contests = [source, custom, official], Upsolves = [new() { Id = "before", ProblemKey = "99/A" }, problem, new() { Id = "after", ProblemKey = "99/B" }],
            Submissions = [new(platform, "first", account, "1001/A", "Source A", "", "AC", now.AddDays(-3))]
        };
        var officialKey = fixture.AutomaticKey(platform, "contest", official.Id);
        var problemKey = fixture.AutomaticKey(platform, "problem", problem.ProblemKey);
        fixture.IgnoredAutomatic.Add(officialKey);
        var store = new TrainingStore(folder);
        store.Save(fixture);

        using (var form = new TrainingForm(store, Point.Empty, preview: true))
        {
            var tabs = Field<TrainingTabs>(form, "tabs");
            var grid = Field<TrainingGrid>(form, "upsolves");
            var undo = Field<AppButton>(form, "undoRemoval");
            form.Size = form.MinimumSize;
            form.Show();
            tabs.SelectedIndex = 1;
            Field<CheckBox>(form, "showDone").Checked = true;
            var initialOrder = Rows();
            Require(!undo.Enabled && undo.Parent!.DisplayRectangle.Contains(undo.Bounds), "Undo fits the minimum practice toolbar and starts disabled");

            Remove("official notes");
            var saved = store.Load();
            Require(!saved.Contests.Single(c => c.Id == official.Id).WantVp && saved.IgnoredAutomatic.Contains(officialKey), "Removing an official VP keeps the contest and its prior exclusion");
            // Contest metadata can be refreshed independently during synchronization.
            Field<TrainingData>(form, "data").MergeContests([new() { Id = official.Id, Title = "Updated round", Start = official.Start, End = official.End }]);
            Call(form, "Busy", true);
            Require(!undo.Enabled, "Undo is disabled while synchronization holds the training data");
            Call(form, "Busy", false);
            undo.PerformClick();
            saved = store.Load();
            var vp = saved.Contests.Single(c => c.Id == official.Id);
            Require(vp.WantVp && vp.VpDone && vp.VpAt == official.VpAt && vp.PinOrder == official.PinOrder &&
                vp.Notes == official.Notes && vp.Teammates == official.Teammates && vp.AutomaticVpFor == account &&
                vp.Title == "Updated round" && saved.IgnoredAutomatic.Contains(officialKey), "Undo restores the official plan and keeps refreshed contest metadata and prior exclusions");

            Remove("custom notes");
            Require(store.Load().Contests.All(c => c.Id != custom.Id), "Removing a custom VP removes its schedule entry");
            undo.PerformClick();
            saved = store.Load();
            var restoredCustom = saved.Contests[1];
            Require(restoredCustom.Id == custom.Id && restoredCustom.WantVp && restoredCustom.VpDone &&
                restoredCustom.VpAt == custom.VpAt && restoredCustom.PinOrder == custom.PinOrder &&
                restoredCustom.Notes == custom.Notes && restoredCustom.Problems.SequenceEqual(custom.Problems), "Undo restores the custom contest, VP fields and its underlying position");

            Remove("problem notes");
            saved = store.Load();
            Require(saved.IgnoredAutomatic.Contains(problemKey) && TrainingAutomation.Update(saved, platform, now).Problems == 0,
                "Automatic practice skips a removed problem before undo");
            undo.PerformClick();
            saved = store.Load();
            var restoredProblem = saved.Upsolves[1];
            Require(restoredProblem.Id == problem.Id && restoredProblem.State == problem.State && restoredProblem.AcceptedAt == problem.AcceptedAt &&
                restoredProblem.AcceptedBy == account && restoredProblem.SourceContestId == source.Id && restoredProblem.AutomaticFor == account &&
                restoredProblem.PinOrder == problem.PinOrder && restoredProblem.Notes == problem.Notes && !saved.IgnoredAutomatic.Contains(problemKey),
                "Undo restores the problem at its original position and removes only the exclusion set by removal");
            Require(Rows().SequenceEqual(initialOrder) && !undo.Enabled, "Undo recovers the visible practice order and is consumed after one use");

            Call(form, "RemovePracticeEntry", grid.Rows.Cast<DataGridViewRow>().Single(r => r.Tag is UpsolveItem { Id: "before" }).Tag!);
            Call(form, "RemovePracticeEntry", grid.Rows.Cast<DataGridViewRow>().Single(r => r.Tag is UpsolveItem { Id: "after" }).Tag!);
            undo.PerformClick();
            saved = store.Load();
            Require(saved.Upsolves.Select(p => p.Id).SequenceEqual(new[] { "problem", "after" }), "Only the most recent removal is restored");

            string[] Rows() => grid.Rows.Cast<DataGridViewRow>().Select(r => r.Tag is TrainingContest c ? c.Id : ((UpsolveItem)r.Tag!).Id).ToArray();
            void Remove(string notes) => Call(form, "RemovePracticeEntry", grid.Rows.Cast<DataGridViewRow>().Single(r => r.Cells[1].ToolTipText.EndsWith(notes)).Tag!);
        }

        using var restarted = new TrainingForm(store, Point.Empty, preview: true);
        var reloaded = Field<TrainingData>(restarted, "data");
        Require(reloaded.Contests.Count == 3 && reloaded.Upsolves.Any(p => p.Id == problem.Id) &&
            TrainingAutomation.Update(reloaded, platform, now) == new PracticeUpdate(0, 0),
            "Restored entries survive reopening and the next automatic organization does not duplicate them");

        void FailSave() => throw new IOException("test save failure");
        try { PracticeRemoval.Remove(fixture, problem, FailSave); }
        catch (IOException) { }
        Require(fixture.Upsolves[1] == problem && !fixture.IgnoredAutomatic.Contains(problemKey) && fixture.PinSequence == 0,
            "A failed removal save rolls back the list, automatic exclusion and pin sequence");
        var failing = false;
        var pendingUndo = PracticeRemoval.Remove(fixture, problem, () => { if (failing) FailSave(); })!;
        failing = true;
        try { pendingUndo.Restore(); }
        catch (IOException) { }
        Require(!fixture.Upsolves.Contains(problem) && fixture.IgnoredAutomatic.Contains(problemKey), "A failed undo save preserves the removal and can be retried");
        failing = false;
        var duplicate = new UpsolveItem { Platform = platform, ProblemKey = problem.ProblemKey.ToLowerInvariant() };
        fixture.Upsolves.Add(duplicate);
        Require(!pendingUndo.Restore() && fixture.Upsolves.Contains(duplicate), "Undo preserves a manually re-added copy and does not create a duplicate");
        fixture.Upsolves.Remove(duplicate);
        Require(pendingUndo.Restore() && fixture.Upsolves[1] == problem, "Retry recovers the original item");

        fixture.IgnoredAutomatic.Remove(officialKey);
        var restoreVp = PracticeRemoval.Remove(fixture, official, () => { })!;
        Require(fixture.IgnoredAutomatic.Contains(officialKey), "Removing an official plan records a new account-specific exclusion");
        fixture.TogglePin(fixture.Upsolves[0]);
        fixture.Accounts[platform] = "other";
        var otherAccountKey = fixture.AutomaticKey(platform, "contest", official.Id);
        fixture.IgnoredAutomatic.Add(otherAccountKey);
        Require(restoreVp.Restore() && !fixture.IsCurrent(official) && !fixture.IgnoredAutomatic.Contains(officialKey) &&
            fixture.IgnoredAutomatic.Contains(otherAccountKey) && fixture.Upsolves[0].PinOrder > official.PinOrder,
            "Undo preserves account isolation and reserves the original pin order for older saved data");
    }
}
