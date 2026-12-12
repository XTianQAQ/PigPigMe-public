using System.Diagnostics;
using System.Reflection;
using PigPigMe.Core;
using PigPigMe.Windows.Training;
using PigPigMe.Windows.Translation;
using PigPigMe.Windows.UI;

internal static partial class Program
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int checks;

    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        var scratch = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "PigPigMe.Windows.Checks"));
        var folder = Path.Combine(scratch, Guid.NewGuid().ToString("N"));
        try
        {
            if (args.Contains("--removal-only"))
            {
                RemovalChecks(Path.Combine(folder, "removal"));
                UndoRemovalChecks(Path.Combine(folder, "undo-removal"));
                Console.WriteLine($"{checks} practice removal Windows checks passed.");
                return 0;
            }
            TodoUiChecks(Path.Combine(folder, "todo"));
            if (args.Contains("--todo-only")) { Console.WriteLine($"{checks} todo Windows checks passed."); return 0; }
            SearchChecks(folder);
            SubmissionWallChecks(Path.Combine(folder, "submission-wall"));
            RemovalChecks(Path.Combine(folder, "removal"));
            UndoRemovalChecks(Path.Combine(folder, "undo-removal"));
            TranslationLanguageChecks();
            ScreenshotHotkeyChecks(Path.Combine(folder, "screenshot-hotkey"), args.FirstOrDefault());
            SettingsToolsChecks(Path.Combine(folder, "settings-tools"), args.FirstOrDefault());
            ApiSettingsChecks(Path.Combine(folder, "translation-settings"));
            TranslationKeyChecks(Path.Combine(folder, "translation-keys"));
            UpdateChecks(Path.Combine(folder, "updates"));
            RenderChecks(args.FirstOrDefault());
            HeatmapRenderChecks(args.FirstOrDefault());
            AcceptedPlatformsRenderChecks(args.FirstOrDefault());
            Console.WriteLine($"{checks} Windows checks passed (offline, no desktop interaction).");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally
        {
            var target = Path.GetFullPath(folder);
            if (target.StartsWith(scratch + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && Directory.Exists(target))
                Directory.Delete(target, true);
        }
    }

    private static void SearchChecks(string folder)
    {
        var store = new TrainingStore(folder);
        var fixture = new TrainingData { Accounts = new() { [JudgePlatform.Codeforces] = "fixture" } };
        fixture.Contests.Add(new TrainingContest { Id = "plan", Title = "Needle VP", WantVp = true, Start = DateTimeOffset.UtcNow.AddDays(1) });
        fixture.Contests.Add(new TrainingContest { Id = "other", Title = "Other contest", Start = DateTimeOffset.UtcNow.AddDays(2) });
        fixture.Upsolves.Add(new UpsolveItem { Id = "needle", Title = "Needle problem", ProblemKey = "1/A" });
        fixture.Upsolves.Add(new UpsolveItem { Id = "other", Title = "Other problem", ProblemKey = "1/B" });
        fixture.Upsolves.Add(new UpsolveItem { Id = "done", Title = "Finished problem", ProblemKey = "1/C", State = PracticeState.Done });
        for (var i = 0; i < 1000; i++)
            fixture.Submissions.Add(new JudgeSubmission(JudgePlatform.Codeforces, i.ToString(), "fixture", $"1/{i}",
                i == 0 ? "Needle submission" : "Other submission", "https://codeforces.com/problemset/problem/1/A", "OK", DateTimeOffset.UtcNow));
        store.Save(fixture);
        var before = File.ReadAllBytes(store.Pathname);
        using var form = new TrainingForm(store, Point.Empty, preview: true);
        _ = form.Handle;
        var tabs = Field<TrainingTabs>(form, "tabs");
        var practice = Field<TrainingGrid>(form, "upsolves");
        var contests = Field<TrainingGrid>(form, "contests");
        var submissions = Field<TrainingGrid>(form, "submissions");
        var search = Field<TextBox>(form, "search");
        var timer = Field<System.Windows.Forms.Timer>(form, "searchTimer");
        var summary = Field<Label>(form, "summary").Text;
        Require(practice.Rows.Count == 3 && submissions.Rows.Count == 100 && Field<Label>(form, "submissionSummary").Text.Contains("1000 条"),
            "The full submission count is displayed with at most one page of native rows");
        SubmissionScrollChecks(form, tabs, submissions);
        var submissionRow = submissions.Rows[0]; var contestRow = contests.Rows[0]; var practiceRow = practice.Rows[0];
        FooterChecks(form, tabs, contests, practice);
        tabs.SelectedIndex = 1;
        search.Text = "n"; search.Text = "ne"; search.Text = "  NEEDLE  ";
        Require(timer.Enabled && ReferenceEquals(practiceRow, practice.Rows[0]), "Rapid typing defers native row creation until the debounce finishes");
        Pump(TimeSpan.FromMilliseconds(280));
        Require(!timer.Enabled && practice.Rows.Count == 2, "Search coalesces input and matches trimmed text without case sensitivity");
        Require(ReferenceEquals(submissionRow, submissions.Rows[0]) && ReferenceEquals(contestRow, contests.Rows[0]), "Searching practice retains every hidden history/calendar row");
        Require(Field<Label>(form, "summary").Text == summary, "Filtering does not change global pending counters");
        var submissionMenuItem = Field<List<ContextMenuStrip>>(form, "menus")
            .SelectMany(menu => menu.Items.Cast<ToolStripItem>()).Single(item => item.Text == "提交记录");
        submissionMenuItem.PerformClick();
        Require(tabs.SelectedIndex == 1, "The submission menu defers page navigation until the dropdown can close");
        Pump(TimeSpan.FromMilliseconds(50));
        Require(tabs.SelectedIndex == 2, "The submission menu opens the wall on the UI message loop");
        Require(submissions.Rows.Count == 1 && ((JudgeSubmission)submissions.Rows[0].Tag!).Title == "Needle submission", "A hidden page applies the latest query on entry");
        search.Text = "missing"; Call(form, "RefreshSearchResults");
        Require(submissions.Rows.Count == 0 && submissions.EmptyTitle == "没有匹配的内容" && submissions.EmptyHint.Contains("Esc"), "No-match feedback distinguishes a filter from missing account data");
        tabs.SelectedIndex = 0;
        Require(contests.Rows.Count == 0 && contests.EmptyTitle == "没有匹配的内容", "Calendar uses the same no-match feedback");
        search.Clear(); Call(form, "RefreshSearchResults"); tabs.SelectedIndex = 1;
        Require(contests.Rows.Count == 2 && practice.Rows.Count == 3, "Clearing search restores results on each page");
        Field<CheckBox>(form, "showDone").Checked = true;
        Require(practice.Rows.Count == 4, "Show completed refreshes the mixed practice list");
        search.Text = "Needle";
        Call(form, "RenderLists", true);
        Require(!timer.Enabled && practice.Rows.Count == 2 && submissions.Rows.Count == 1, "A data refresh consumes pending filters and cancels duplicate timer work");
        Require(before.SequenceEqual(File.ReadAllBytes(store.Pathname)), "Search and preview never persist fixture changes");
        form.Dispose();
        Require(!timer.Enabled, "Disposing the window stops pending search work");
    }

    private static void SubmissionScrollChecks(TrainingForm form, TrainingTabs tabs, TrainingGrid submissions)
    {
        tabs.SelectedIndex = 2;
        _ = submissions.Handle;
        Call(submissions, "ApplyOffset");
        var motion = Field<ScrollMotion>(submissions, "motion");
        var animation = Field<System.Windows.Forms.Timer>(submissions, "animation");
        var selected = submissions.CurrentCell;
        var header = submissions.View.Controls.OfType<Panel>().Single(panel => panel.Dock == DockStyle.Top);
        var headerBounds = header.Bounds;
        var lines = SystemInformation.MouseWheelScrollLines;
        var notch = SystemInformation.MouseWheelScrollDelta;
        if (lines != 0)
        {
            var settings = new object[] { 0x1042u, 0u, false, 0u };
            var readSetting = typeof(TrainingGrid).GetMethod("SystemParametersInfo", BindingFlags.Static | BindingFlags.NonPublic)!;
            var animate = !(bool)readSetting.Invoke(null, settings)! || (bool)settings[2];
            var expected = lines < 0 ? ((TrainingGridView)submissions.View).PageHeight : lines * submissions.ItemHeight;
            Call(submissions, "OnMouseWheel", new MouseEventArgs(MouseButtons.None, 0, 0, 0, -notch / 4));
            Require(motion.Target == Math.Min(motion.Maximum, expected / 4.0) && animation.Enabled == animate && motion.IsAnimating == animate,
                "Submission wheel scrolling preserves the system scroll distance and animation preference");
            if (animate)
            {
                motion.Advance(TimeSpan.FromMilliseconds(20));
                Call(submissions, "ApplyOffset");
                Require(motion.Position > 0 && motion.Position < motion.Target &&
                    submissions.Top == -submissions.ColumnHeadersHeight - (int)Math.Round(motion.Position) % submissions.ItemHeight &&
                    header.Bounds == headerBounds && submissions.CurrentCell == selected,
                    "Submission animation draws a partial row while preserving the fixed header and selection");
            }
        }

        var dragTarget = submissions.ItemHeight * 2 + 5;
        Call(submissions.ScrollBar, "Request", dragTarget);
        Require(!animation.Enabled && motion.Position == dragTarget && submissions.FirstDisplayedScrollingRowIndex == 2 &&
            submissions.Top == -submissions.ColumnHeadersHeight - 5 && submissions.CurrentCell == selected,
            "The scrollbar moves the submission list directly to the requested pixel");
        Call(submissions, "OnMouseWheel", new MouseEventArgs(MouseButtons.None, 0, 0, 0, -notch));
        Call(Field<AppButton>(form, "nextSubmissions"), "OnClick", EventArgs.Empty);
        Require(!animation.Enabled && motion.Position == 0 && Field<int>(form, "submissionPage") == 1,
            "Turning the page cancels the submission scroll and starts at the first row");
        Call(Field<AppButton>(form, "previousSubmissions"), "OnClick", EventArgs.Empty);
        tabs.SelectedIndex = 0;
    }

    private static void SubmissionWallChecks(string folder)
    {
        var store = new TrainingStore(folder);
        var beijing = TimeSpan.FromHours(8);
        var newer = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(beijing).DateTime).AddDays(-1);
        var older = newer.AddDays(-1);
        var boundary = new DateTimeOffset(newer.ToDateTime(TimeOnly.MinValue), beijing).ToUniversalTime();
        var attempt = new JudgeSubmission(JudgePlatform.Codeforces, "1", "Fixture", "1/A", "Shared problem key",
            "https://codeforces.com/contest/1/problem/A", "OK", boundary);
        store.Save(new TrainingData
        {
            Accounts = new() { [JudgePlatform.Codeforces] = "fixture", [JudgePlatform.AtCoder] = "fixture" },
            Submissions =
            [
                attempt with { Id = "2", Time = boundary.AddSeconds(-1) },
                attempt with { Id = "3", ProblemKey = "1/B", Verdict = "WRONG_ANSWER", Time = boundary.AddMinutes(1) },
                attempt,
                attempt with { Id = "4", ProblemKey = "1/a", Verdict = "ACCEPTED", Time = boundary.AddMinutes(2) },
                attempt with { Id = "5", Platform = JudgePlatform.AtCoder, Verdict = "AC", Time = boundary.AddMinutes(3) },
                attempt with { Id = "6", Account = "old account", ProblemKey = "1/C" },
                attempt with { Id = "11", ProblemKey = "1/D", Time = boundary.AddDays(-366) }
            ]
        });
        using var form = new TrainingForm(store, Point.Empty, preview: true);
        _ = form.Handle;
        var tabs = Field<TrainingTabs>(form, "tabs");
        tabs.SelectedIndex = 2;
        var todayAccepted = Field<Label>(tabs, "todayAccepted");
        var totalAccepted = Field<AppButton>(tabs, "totalAccepted");
        var navigation = Field<FlowLayoutPanel>(tabs, "navigation");
        var wall = navigation.Controls.OfType<NavigationButton>().Single(button => button.Text == "提交墙");
        var heatmap = Field<SubmissionHeatmap>(form, "submissionHeatmap");
        var details = Field<TrainingGrid>(form, "submissions");
        CheckSubmissionWallLayout(form, details, 4);
        form.Size = form.MinimumSize;
        CheckSubmissionWallLayout(form, details, 1);
        navigation.PerformLayout();
        var todayBadge = todayAccepted.Parent!.Parent!;
        Require(wall.Right <= totalAccepted.Left && totalAccepted.Right <= todayBadge.Left && totalAccepted.TabIndex > wall.TabIndex &&
            navigation.ClientRectangle.Contains(todayBadge.Bounds),
            $"Total AC is reachable after the wall tab and fits before today's badge at minimum width ({wall.Bounds}/{wall.TabIndex}, {totalAccepted.Bounds}/{totalAccepted.TabIndex}, {todayBadge.Bounds} in {navigation.ClientRectangle})");
        Require(heatmap.DescribeDay(older).Contains("AC 1 题  ·  1 次提交"), "A submission before Beijing midnight counts on the previous day");
        Require(heatmap.DescribeDay(newer).Contains("AC 2 题  ·  4 次提交"), "Daily AC counts deduplicate same-platform problems and isolate accounts");
        Require(heatmap.DescribeDay(older.AddDays(-1)).Contains("AC 0 题  ·  0 次提交") &&
            new[] { 0, 1, 2, 4, 7 }.Select(SubmissionHeatmap.Level).SequenceEqual(Enumerable.Range(0, 5)),
            "Zero-activity dates have a tooltip and AC counts increase across all heatmap levels");
        Require(details.Rows.Count == 6, "All dates show submissions from current accounts");
        Require(totalAccepted.Text == "总 AC：3 题  ›",
            "Total AC deduplicates accepted problems across all dates for current accounts");
        heatmap.SelectDate(newer);
        Require(details.Rows.Count == 4 && ((JudgeSubmission)details.Rows[0].Tag!).Id == "5", "Selecting a date shows its submissions newest first");
        var retained = details.Rows[0];
        heatmap.SelectDate(newer);
        Require(ReferenceEquals(retained, details.Rows[0]), "Selecting the same date does not recreate submission rows");
        var search = Field<TextBox>(form, "search");
        search.Text = "WA"; Call(form, "RefreshSearchResults");
        Require(details.Rows.Count == 1 && Equals(details.Rows[0].Cells[2].Value, "WA") && heatmap.DescribeDay(newer).Contains("4 次提交") &&
            totalAccepted.Text == "总 AC：3 题  ›", "Date and search filters narrow details while preserving AC totals");
        var countsMethod = typeof(TrainingForm).GetMethod("AcceptedPlatformCounts", Private)!;
        var counts = (Dictionary<JudgePlatform, int>)countsMethod.Invoke(form, null)!;
        Require(counts.Count == 2 && counts[JudgePlatform.Codeforces] == 2 && counts[JudgePlatform.AtCoder] == 1,
            "Platform counts include all synced dates, deduplicate problem keys, and exclude other accounts and failed submissions");
        Require(totalAccepted.Text == $"总 AC：{counts.Values.Sum()} 题  ›", "The total AC badge matches the sum of all platform problem counts");
        search.Clear(); Call(form, "RenderLists", true);
        Require(heatmap.SelectedDate == newer && details.Rows.Count == 4, "Refreshing keeps the selected date");
        heatmap.SelectDate(null);
        Require(details.Rows.Count == 6, "Selecting all dates clears the date filter");
        Require(todayAccepted.Text == "今日 AC：0 题", "Older accepted submissions do not count toward today's badge");
        heatmap.SelectDate(newer);
        var today = boundary.AddDays(1);
        Field<TrainingData>(form, "data").MergeSubmissions(
        [
            attempt with { Id = "7", Time = today },
            attempt with { Id = "8", Time = today, ProblemKey = "1/a" },
            attempt with { Id = "9", Time = today, ProblemKey = "1/B", Verdict = "WRONG_ANSWER" },
            attempt with { Id = "10", Time = today, ProblemKey = "1/C", Account = "old account" },
            attempt with { Id = "12", Time = today, ProblemKey = "1/E" }
        ]);
        Call(form, "RenderLists", true);
        Require(todayAccepted.Text == "今日 AC：2 题" && totalAccepted.Text == "总 AC：4 题  ›" &&
            heatmap.SelectedDate == newer && details.Rows.Count == 4, "Sync refreshes today's and total distinct problems independently of the selected date");
        counts = (Dictionary<JudgePlatform, int>)countsMethod.Invoke(form, null)!;
        Require(counts[JudgePlatform.Codeforces] == 3 && counts[JudgePlatform.AtCoder] == 1, "Platform counts pick up new AC problems after sync");
        var data = Field<TrainingData>(form, "data");
        data.Accounts[JudgePlatform.Luogu] = "123";
        data.LuoguPassedProblems = new("123", [new("P1000", "Fixture", "https://www.luogu.com.cn/problem/P1000")]);
        Call(form, "RenderLists", true);
        counts = (Dictionary<JudgePlatform, int>)countsMethod.Invoke(form, null)!;
        Require(counts[JudgePlatform.Luogu] == 1 && totalAccepted.Text == "总 AC：5 题  ›" && todayAccepted.Text == "今日 AC：2 题",
            "Luogu public solved problems affect lifetime totals while daily AC uses dated submissions");
        data.Accounts[JudgePlatform.Luogu] = "456";
        Call(form, "RenderLists", true);
        Require(totalAccepted.Text == "总 AC：4 题  ›", "Changing the Luogu account excludes the previous account's solved snapshot");
        Require(Field<Dictionary<JudgePlatform, TextBox>>(form, "accountBoxes").ContainsKey(JudgePlatform.Luogu), "The account settings include Luogu binding");
    }

    private static void FooterChecks(TrainingForm form, TrainingTabs tabs, TrainingGrid contests, TrainingGrid practice)
    {
        var originalSize = form.Size;
        form.Size = form.MinimumSize;
        using var largeFont = new Font(form.Font.FontFamily, form.Font.Size * 1.5f);
        var plan = practice.Rows.Cast<DataGridViewRow>().Single(row => row.Tag is TrainingContest);
        tabs.SelectedIndex = 1;
        practice.CurrentCell = plan.Cells[0];
        Call(form, "UpdateActionLabels");
        var complete = Field<AppButton>(form, "completeAction");
        Require(complete.Text == "完成 VP", "Selecting a pending contest shows the Complete VP action");
        CheckButton(complete);
        tabs.SelectedIndex = 0;
        contests.CurrentCell = contests.Rows[0].Cells[0];
        Call(form, "UpdateActionLabels");
        CheckButton(Field<AppButton>(form, "vpAction"));
        form.Size = originalSize;

        void CheckButton(AppButton button)
        {
            button.Font = largeFont;
            var footer = button.Parent!;
            footer.PerformLayout();
            Require(footer.DisplayRectangle.Contains(button.Bounds), $"The footer leaves room for the full {button.Text} button with larger text ({button.Bounds} in {footer.DisplayRectangle})");
            button.ResetFont();
        }
    }

    private static void RemovalChecks(string folder)
    {
        var store = new TrainingStore(folder);
        store.Save(new TrainingData { Upsolves = Enumerable.Range(0, 30).Select(i => new UpsolveItem { Id = i.ToString(), Title = "Problem " + i, ProblemKey = "1/" + i }).ToList() });
        using var form = new TrainingForm(store, Point.Empty, preview: true);
        var grid = Field<TrainingGrid>(form, "upsolves");
        var survivor = grid.Rows[15]; var removed = grid.Rows[0].Tag!;
        Call(form, "RemovePracticeEntry", removed);
        Require(grid.Rows.Count == 29 && grid.Rows.Contains(survivor), "Incremental removal retains unaffected native row objects");
        var saved = store.Load();
        Require(saved.Upsolves.Count == 29 && saved.IgnoredAutomatic.Count == 1, "Removal persists immediately and suppresses automatic re-addition");
        while (grid.Rows.Count > 0) Call(form, "RemovePracticeEntry", grid.Rows[0].Tag!);
        Require(grid.Rows.Count == 0 && grid.CurrentCell == null, "Repeated deletion leaves a valid empty list and selection");
    }

    private static void TranslationLanguageChecks()
    {
        using var form = new TranslationForm(Point.Empty, pinned: false, defaultTargetLanguage: "日本語");
        var source = Field<AppSelect>(form, "sourceLanguage");
        var target = Field<AppSelect>(form, "targetLanguage");
        form.Size = form.MinimumSize;
        form.PerformLayout();
        Require(source.Top == target.Top && source.Right < target.Left && target.Right <= target.Parent!.ClientSize.Width &&
            source.Height >= source.MinimumSize.Height && target.Height >= target.MinimumSize.Height,
            "Both language selectors fit on one row at the minimum window size");
        Require(form.Input.SourceLanguage == "英语" && form.TargetLanguage == "简体中文", "An unsupported saved target falls back to Simplified Chinese");
        Require(source.Items.SequenceEqual(new[] { "简体中文", "英语", "俄语", "法语" }) && source.Items.SequenceEqual(target.Items),
            "Both selectors offer exactly Simplified Chinese, English, Russian and French");
        using var savedEnglish = new TranslationForm(Point.Empty, pinned: false, defaultTargetLanguage: "English");
        Require(savedEnglish.TargetLanguage == "英语", "An existing English target is kept");
        source.SelectedIndex = source.Items.IndexOf("俄语");
        target.SelectedIndex = target.Items.IndexOf("法语");
        form.SetText("Где вокзал?");
        Require(form.Input.SourceLanguage == "俄语" && form.TargetLanguage == "法语", "Text translation uses the window's selected language pair");
        form.StartTranslation();
        Require(!source.Enabled && !target.Enabled, "Language choices are locked while translation is running");
        form.Finish("完成", "Où est la gare ?");
        Require(source.Enabled && target.Enabled && form.TargetLanguage == "法语", "Finishing keeps the selected pair available for the next translation");
    }

    private static void TranslationKeyChecks(string folder)
    {
        Directory.CreateDirectory(folder);
        var settingsPath = Path.Combine(folder, "translation.json");
        var legacy = new TranslationOptions { BaseUrl = "https://legacy.example.test/v1" };
        var sameService = new TranslationOptions { BaseUrl = "https://LEGACY.EXAMPLE.TEST:443/v2" };
        var otherService = new TranslationOptions { BaseUrl = "https://other.example.test" };
        var otherPort = new TranslationOptions { BaseUrl = "https://legacy.example.test:8443/v1" };
        const string oldKey = "fixture-old-key";
        const string newKey = "fixture-new-key";
        File.WriteAllText(settingsPath, System.Text.Json.JsonSerializer.Serialize(legacy, PetPack.JsonOptions));
        File.WriteAllBytes(Path.Combine(folder, "deepseek-key.bin"), WindowsSecret.Protect(System.Text.Encoding.UTF8.GetBytes(oldKey)));

        var store = new TranslationStore(folder);
        Require(store.HasKey && store.ReadKey(sameService) == oldKey,
            "Legacy keys work for the saved HTTPS origin, including a different path or explicit default port");
        Require(RejectsServiceChange(() => store.ReadKey(otherService)) && RejectsServiceChange(() => store.ReadKey(otherPort)),
            "Connection checks cannot reuse a saved key on a different host or port");
        Require(RejectsServiceChange(() => store.Save(otherService, null)) &&
            store.LoadOptions().BaseUrl == legacy.BaseUrl && store.ReadKey(legacy) == oldKey,
            "Saving a different service without a key preserves the previous profile");

        store.Save(sameService, null);
        Require(store.LoadOptions().BaseUrl == sameService.BaseUrl && store.ReadKey(sameService) == oldKey,
            "Saving the same service migrates the legacy encrypted key with its origin");
        store.Save(otherService, newKey);
        Require(store.LoadOptions().BaseUrl == otherService.BaseUrl && store.ReadKey(otherService) == newKey &&
            RejectsServiceChange(() => store.ReadKey(sameService)),
            "A replacement key is saved atomically with the new service and restricted to its origin");

        File.WriteAllText(settingsPath, "{}");
        Require(!store.HasKey, "An unbound legacy key is unavailable when its original service cannot be determined");
    }

    private static bool RejectsServiceChange(Action attempt)
    {
        try { attempt(); return false; }
        catch (TranslationException error) { return error.Message.Contains("服务来源已更改"); }
    }

    private static void ApiSettingsChecks(string folder)
    {
        var store = new TranslationStore(folder);
        using var form = new ApiSettingsForm(store);
        form.Size = form.MinimumSize;
        form.PerformLayout();

        var panel = form.Controls.OfType<ApiSettingsPanel>().Single();
        var layout = panel.Controls.OfType<TableLayoutPanel>().Single();
        var viewport = layout.Controls.OfType<AppScrollPanel>().Single();
        var fields = viewport.Content.Controls.OfType<TableLayoutPanel>().Single();
        var labels = fields.Controls.OfType<Label>().OrderBy(fields.GetRow).Select(label => label.Text);
        var rowHeights = fields.GetRowHeights();
        Require(labels.SequenceEqual(new[] { "API Key", "默认译为", "服务地址", "模型" }) &&
            rowHeights.Length == 4 && rowHeights.All(height => height > 0) &&
            rowHeights.Sum() <= viewport.ClientSize.Height,
            $"All four settings fields are shown at the minimum window size ({rowHeights.Sum()} in {viewport.ClientSize.Height})");

        var language = Field<AppSelect>(panel, "language");
        Require(language.Items.SequenceEqual(new[] { "简体中文", "英语", "俄语", "法语" }) && language.Text == "简体中文",
            "API settings offer the same four target languages and default to Simplified Chinese");
        language.SelectedIndex = language.Items.IndexOf("俄语");

        var model = Field<DeepSeekModelField>(panel, "model");
        var modelInput = Field<TextBox>(model, "input");
        var menu = Field<ContextMenuStrip>(model, "options");
        var modelItems = menu.Items.OfType<ToolStripMenuItem>().ToArray();
        Require(modelInput.BorderStyle == BorderStyle.None && !modelInput.ReadOnly && model.DrawBorder &&
            menu.BackColor == AppTheme.Surface && model.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<AppButton>().Any() &&
            modelItems.Select(item => item.Tag).SequenceEqual(new[] { "deepseek-flash", "deepseek-v4-pro" }),
            "The editable model list offers the two current official IDs without aliases");
        Require(model.Model == "deepseek-flash", "First-time configuration starts with Flash");
        modelItems[1].PerformClick();
        Require(model.Model == "deepseek-v4-pro", "Selecting an official model uses the API ID");
        modelInput.Text = "custom-model-id";
        Require(model.Model == "custom-model-id", "A custom model ID can still be entered");

        var address = Field<TextBox>(panel, "address");
        address.Text = "HTTPS://API.DEEPSEEK.COM:443/";
        Require(model.Model == "custom-model-id", "An equivalent address keeps the custom model");
        address.Text = "https://api.deepseek.com/v1";
        Require(model.Model == "deepseek-flash", "Changing the API path resets the model to Flash");
        modelItems[1].PerformClick();
        address.Text = "https://other.example.test/v1";
        Require(model.Model == "deepseek-flash", "Changing the API host resets the model to Flash");

        var footer = layout.Controls.OfType<FlowLayoutPanel>().Single();
        var buttons = footer.Controls.OfType<AppButton>().OrderBy(button => button.Left).ToArray();
        Require(buttons.Select(button => button.Text).SequenceEqual(new[] { "创建 API", "检测连接", "取消", "保存" }),
            "The API key page action appears just left of the connection test");
        Require(buttons.All(button => footer.ClientRectangle.Contains(button.Bounds)) &&
            buttons.Select(button => button.TabIndex).SequenceEqual(Enumerable.Range(0, buttons.Length)),
            $"All settings actions fit at the minimum window size and tab from left to right ({string.Join(", ", buttons.Select(button => $"{button.TabIndex}:{button.Bounds}"))} in {footer.ClientRectangle})");

        modelInput.Text = "new-service-model";
        Field<TextBox>(panel, "key").Text = "fixture-new-service-key";
        Call(panel, "Save");
        using var reopened = new ApiSettingsForm(store);
        var reopenedPanel = reopened.Controls.OfType<ApiSettingsPanel>().Single();
        Require(store.LoadOptions().Model == "new-service-model" &&
            Field<DeepSeekModelField>(reopenedPanel, "model").Model == "new-service-model",
            "An explicitly saved model survives reopening settings for the same address");
        Require(store.LoadOptions().TargetLanguage == "俄语" && Field<AppSelect>(reopenedPanel, "language").Text == "俄语",
            "A selected target language survives reopening settings");
    }

    private static void RenderChecks(string? artifacts)
    {
        using var button = new AppButton { Text = "添加", Primary = true, AutoSize = false, Size = new Size(140, 48) };
        using var surface = new Bitmap(button.Width, button.Height);
        button.DrawToBitmap(surface, new Rectangle(Point.Empty, surface.Size));
        Require(surface.GetPixel(20, 24).ToArgb() == AppTheme.Accent.ToArgb(), "Primary button retains the shared accent fill");
        using var focused = new FocusedButton { Text = "添加", Primary = true, AutoSize = false, Size = new Size(140, 48) };
        focused.DrawToBitmap(surface, new Rectangle(Point.Empty, surface.Size));
        var focusY = (int)Math.Round(4 * focused.DeviceDpi / 96f);
        Require(surface.GetPixel(20, focusY).ToArgb() == AppTheme.OnAccent.ToArgb(), "Keyboard focus has a contrasting inset ring on the primary fill");
        if (artifacts != null)
        {
            Directory.CreateDirectory(artifacts);
            surface.Save(Path.Combine(artifacts, "primary-focus.png"));
        }
    }

    private static void CheckSubmissionWallLayout(TrainingForm form, TrainingGrid details, int expectedRows)
    {
        var summary = Field<Label>(form, "summary");
        var heading = summary.Parent!;
        var rowsHeight = details.View.ClientSize.Height - details.ColumnHeadersHeight;
        Require(rowsHeight >= expectedRows * details.RowTemplate.Height &&
            summary.Height >= summary.PreferredHeight &&
            heading.ClientRectangle.Contains(summary.Bounds) && heading.Parent!.ClientRectangle.Contains(heading.Bounds),
            $"The compact wall fits the training summary and at least {expectedRows} full rows at {form.Size}");
    }

    private static void HeatmapRenderChecks(string? artifacts)
    {
        using var heatmap = new SubmissionHeatmap { Width = 872, BackColor = SubmissionHeatmap.PanelColor };
        heatmap.Height = heatmap.PreferredHeight(heatmap.Width);
        var today = new DateOnly(2026, 11, 10);
        (int DaysAgo, int Accepted, int Rgb)[] sample = { (310, 0, 0x151B23), (263, 1, 0x033A16), (151, 2, 0x196C2E), (79, 4, 0x2EA043), (0, 7, 0x56D364) };
        heatmap.SetDays(today, sample.ToDictionary(entry => today.AddDays(-entry.DaysAgo), entry => new SubmissionDay(entry.Accepted, entry.Accepted)));
        using var bitmap = new Bitmap(heatmap.Width, heatmap.Height);
        heatmap.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));

        var layout = typeof(SubmissionHeatmap).GetMethod("LayoutGrid", Private)!.Invoke(heatmap, null)!;
        var dayCell = typeof(SubmissionHeatmap).GetMethod("DayCell", Private)!;
        Require((bitmap.GetPixel(0, 0).ToArgb() & 0xFFFFFF) == 0x0D1117 && sample.All(entry =>
        {
            var cell = (Rectangle)dayCell.Invoke(heatmap, [today.AddDays(-entry.DaysAgo), layout])!;
            var center = bitmap.GetPixel(cell.Left + cell.Width / 2, cell.Top + cell.Height / 2).ToArgb() & 0xFFFFFF;
            var corner = bitmap.GetPixel(cell.Left, cell.Top).ToArgb() & 0xFFFFFF;
            return center == entry.Rgb && corner != center;
        }), "The heatmap renders rounded cells in the five reference colors on the dark panel");

        if (artifacts != null) bitmap.Save(Path.Combine(artifacts, "submission-heatmap.png"));

        heatmap.Width = 12 * heatmap.DeviceDpi;
        heatmap.Height = heatmap.PreferredHeight(heatmap.Width);
        Require(heatmap.Height == heatmap.PreferredHeight(heatmap.Width * 2), "A wide window does not make the heatmap taller");
        layout = typeof(SubmissionHeatmap).GetMethod("LayoutGrid", Private)!.Invoke(heatmap, null)!;
        var lastCell = (Rectangle)dayCell.Invoke(heatmap, [today, layout])!;
        Call(heatmap, "OnMouseClick", new MouseEventArgs(MouseButtons.Left, 1, lastCell.Left + lastCell.Width / 2, lastCell.Top + lastCell.Height / 2, 0));
        Require(heatmap.SelectedDate == today, "Clicking a compact calendar cell still selects its date after resizing");
    }

    private static void AcceptedPlatformsRenderChecks(string? artifacts)
    {
        using var tabs = new TrainingTabs();
        var requested = false;
        tabs.AcceptedPlatformsRequested += () => requested = true;
        Field<AppButton>(tabs, "totalAccepted").PerformClick();
        Require(requested, "The total AC button requests the platform distribution");

        using var dialog = new AcceptedPlatformsDialog(new Dictionary<JudgePlatform, int>
        {
            [JudgePlatform.Nowcoder] = 684, [JudgePlatform.Codeforces] = 277, [JudgePlatform.Luogu] = 67, [JudgePlatform.AtCoder] = 31, [JudgePlatform.Qoj] = 16
        });
        var controls = Descendants(dialog).ToArray();
        var texts = controls.OfType<Label>().Select(label => label.Text).ToArray();
        Require(new[] { $"共 {1075:N0} 题", "牛客", "684", "Codeforces", "277", "洛谷", "67", "AtCoder", "31", "QOJ", "16" }.All(texts.Contains) &&
            dialog.CancelButton is AppButton { Text: "关闭" }, "The distribution has a readable total, platform legend and Escape action");
        dialog.Size = dialog.MinimumSize;
        var legend = controls.Single(control => control.AccessibleName == "各平台过题数");
        Require(legend.Parent!.ClientRectangle.Contains(legend.Bounds) &&
            legend.Controls.Cast<Control>().All(control => legend.ClientRectangle.Contains(control.Bounds)),
            $"Every legend row fits the distribution window at its minimum size ({legend.Bounds} in {legend.Parent!.ClientRectangle}; {string.Join(", ", legend.Controls.Cast<Control>().Select(control => control.Bounds))})");

        var donut = controls.Single(control => control.AccessibleRole == AccessibleRole.Graphic);
        using var chart = new Bitmap(donut.Width, donut.Height);
        donut.DrawToBitmap(chart, new Rectangle(Point.Empty, chart.Size));
        var colors = new HashSet<int>();
        for (var y = 0; y < chart.Height; y++)
            for (var x = 0; x < chart.Width; x++) colors.Add(chart.GetPixel(x, y).ToArgb() & 0xFFFFFF);
        Require(new[] { 0x6563EF, 0x22C55E, 0xF59E0B, 0xEC4899, 0x06B6D4 }.All(colors.Contains) &&
            chart.GetPixel(chart.Width / 2, chart.Height / 2).ToArgb() == AppTheme.Surface.ToArgb(), "The donut renders all five platform colors and an open center");
        using var empty = new AcceptedPlatformsDialog(new Dictionary<JudgePlatform, int>());
        Require(Descendants(empty).OfType<Label>().Any(label => label.Text == "暂无已同步的 AC 题目"), "An empty distribution explains the absence of synced AC problems");

        if (artifacts != null)
        {
            dialog.ClientSize = new Size(568, 340);
            dialog.Opacity = 0;
            dialog.Show();
            using var bitmap = new Bitmap(dialog.Width, dialog.Height);
            dialog.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            bitmap.Save(Path.Combine(artifacts, "accepted-platforms.png"));
        }

        static IEnumerable<Control> Descendants(Control root) => root.Controls.Cast<Control>()
            .SelectMany(child => Descendants(child).Prepend(child));
    }

    private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Private)!.GetValue(owner)!;
    private static void Call(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, Private)!.Invoke(owner, args);
    private static void Pump(TimeSpan duration)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < duration) { Application.DoEvents(); Thread.Sleep(5); }
    }
    private static void Require(bool pass, string message)
    { if (!pass) throw new InvalidOperationException(message); checks++; Console.WriteLine("PASS " + message); }

    private sealed class FocusedButton : AppButton
    {
        public override bool Focused => true;
        protected override bool ShowFocusCues => true;
    }
}
