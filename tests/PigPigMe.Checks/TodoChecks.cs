using PigPigMe.Core;

internal static class TodoChecks
{
    public static void Run(Action<bool, string> check)
    {
        var folder = Path.Combine(Path.GetTempPath(), "PigPigMe-Todo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var now = new DateTime(2026, 11, 12, 12, 0, 0);
            var deadline = new TodoItem { Title = "DDL", Date = new DateOnly(2026, 11, 14), Time = new TimeOnly(12, 0) };
            check(deadline.DeadlineUrgency(now) == TodoDeadlineUrgency.WithinTwoDays && deadline.DeadlineUrgency(now.AddTicks(-1)) == TodoDeadlineUrgency.WithinFiveDays,
                "DDL urgency switches from yellow to red at exactly 48 hours");
            deadline.Date = new DateOnly(2026, 11, 17);
            check(deadline.DeadlineUrgency(now) == TodoDeadlineUrgency.WithinFiveDays && deadline.DeadlineUrgency(now.AddTicks(-1)) == TodoDeadlineUrgency.Later,
                "DDL urgency switches from green to yellow at exactly 120 hours");
            check(deadline.DeadlineUrgency(now.AddDays(6)) == TodoDeadlineUrgency.WithinTwoDays, "Overdue deadlines remain red");
            check((deadline with { Date = null, Time = null }).DeadlineUrgency(now) == TodoDeadlineUrgency.None &&
                (deadline with { IsLongTerm = true }).DeadlineUrgency(now) == TodoDeadlineUrgency.None, "Undated and long-term tasks have no deadline color");
            deadline.Date = new DateOnly(2026, 11, 14); deadline.Time = null;
            check(deadline.DeadlineUrgency(now) == TodoDeadlineUrgency.WithinFiveDays && deadline.DeadlineUrgency(now.Date.AddDays(1)) == TodoDeadlineUrgency.WithinTwoDays,
                "Date-only deadlines use the end of the local day and refresh as time passes");
            var store = new TodoStore(folder);
            check(store.Load().Count == 0 && !File.Exists(store.Pathname), "New users start with an empty local todo list");
            var task = new TodoItem { Title = "中文任务", Date = new DateOnly(2026, 11, 12), Time = new TimeOnly(15, 30), Progress = "已写一半" };
            store.Save([task]);
            check(new TodoStore(folder).Load().Single() == task, "All todo fields survive restarting");
            check(new TodoStore(Path.Combine(folder, "another-user")).Load().Count == 0, "Separate user folders never share tasks");
            var changed = task with { Title = "已编辑", Priority = 0 };
            store.Save([changed]);
            check(TodoStore.Read(store.Pathname + ".bak").Single().Title == task.Title, "Atomic saving preserves the previous complete revision");
            File.WriteAllText(store.Pathname, "{interrupted");
            check(store.Load().Single().Title == task.Title && store.RecoveryNotice != null && Directory.GetFiles(folder, "*.damaged-*").Length == 1,
                "Corrupt primary recovers from backup and preserves damaged bytes");
            File.WriteAllText(store.Pathname, "broken"); File.WriteAllText(store.Pathname + ".bak", "broken backup");
            try { store.Load(); throw new Exception("Invalid data accepted"); } catch (System.Text.Json.JsonException) { }
            try { store.Save([]); throw new Exception("Corrupt data overwritten"); } catch (System.Text.Json.JsonException) { }
            check(File.ReadAllText(store.Pathname) == "broken", "Unrecoverable data cannot be silently overwritten");
            var legacy = Path.Combine(folder, "legacy.json");
            File.WriteAllText(legacy, """[{"id":"old","title":"旧任务","priority":2,"date":"2026-11-12","time":"09:30","done":true}]""");
            check(TodoStore.Read(legacy).Single() is { Title: "旧任务", Time.Hour: 9 }, "Legacy done flags do not prevent loading task details");
            var migration = new TodoStore(Path.Combine(folder, "migration")); Directory.CreateDirectory(Path.GetDirectoryName(migration.Pathname)!);
            const string oldJson = """{"version":1,"tasks":[{"id":"old-todo","title":"未开始的旧任务","priority":2,"status":"todo","progress":"保留备注"},{"id":"old-doing","title":"进行中的旧任务","priority":1,"status":"doing"},{"id":"old-done","title":"已完成的旧任务","priority":0,"status":"done","date":"2027-01-01","time":"10:30"}]}""";
            File.WriteAllText(migration.Pathname, oldJson);
            var migrated = migration.Load();
            check(migrated.Count == 3 && migrated[0].Progress == "保留备注" && migrated[2].Date == new DateOnly(2027, 1, 1), "Every legacy status retains its task, deadline and notes");
            check(File.ReadAllText(migration.Pathname) == oldJson, "Reading legacy tasks does not eagerly rewrite user data");
            migration.Save(migrated);
            check(!File.ReadAllText(migration.Pathname).Contains("\"status\"") && File.ReadAllText(migration.Pathname + ".bak") == oldJson && migration.Load().SequenceEqual(migrated),
                "Saving removes obsolete status fields while retaining the previous file and all task details");
            check(TodoItem.Sort(migrated, false).First().Id == "old-done", "A formerly completed task now follows priority instead of being forced to the bottom");
            check(TodoItem.NextDate("monthly", 31, new DateOnly(2027, 2, 1)) == new DateOnly(2027, 2, 28), "Monthly scheduling still clamps the selected date to the final valid day");
            check(TodoItem.NextDate("monthly", 31, new DateOnly(2027, 2, 28)) == new DateOnly(2027, 3, 31), "Monthly scheduling retains its requested day after a short month");
            check(TodoItem.NextDate("weekly", 4, new DateOnly(2026, 11, 12)) == new DateOnly(2026, 11, 19), "Weekly creation on the chosen weekday schedules next week");
            var highest = task with { Id = "highest", Priority = 0 }; var urgent = task with { Id = "urgent", Priority = 1, Date = new DateOnly(2027, 1, 1) };
            check(TodoItem.Sort([highest, task, urgent], false).Select(t => t.Id).SequenceEqual(new[] { highest.Id, urgent.Id, task.Id }), "Priority sorting applies to every task");
            check(TodoItem.Sort([task, urgent], true).First().Id == task.Id, "Time sorting orders deadlines before priority");
            try { (task with { IsLongTerm = true }).Validate(); throw new Exception("Invalid long-term task accepted"); } catch (InvalidDataException) { }
            check(true, "Long-term tasks cannot retain hidden deadlines");
        }
        finally { Directory.Delete(folder, true); }
    }
}
