using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Threading;
using PigPigMe.Core;
using System.Text.Json;
using System.Globalization;
namespace PigPigMe.Desktop;
internal sealed partial class WorkspaceWindow
{
    private const int SubmissionsPerPage = 100;
    private static readonly TimeSpan BeijingOffset = TimeSpan.FromHours(8);
    private static readonly CultureInfo Chinese = CultureInfo.GetCultureInfo("zh-CN");
    private readonly StackPanel contests = new(), practice = new(), submissions = new();
    private readonly TextBlock totalAcLabel = new() { Classes = { "training-stat-label" } };
    private readonly TextBlock todayAc = new() { Classes = { "training-stat-label" } };
    private readonly TextBlock submissionSummary = Text("", true);
    private readonly ContentControl trainingBody = new(), trainingFilters = new(), trainingPageAction = new();
    private (Control Body, Control? Filters, Control? Action)[] trainingPages = null!;
    private Button[] trainingLinks = null!;
    private int trainingPage = -1;
    private readonly TextBox contestSearch = Input("搜索比赛、题目或队友");
    private readonly CheckBox showCompleted = new() { Content = "显示已完成" };
    private readonly Dictionary<JudgePlatform, TextBox> accounts = new();
    private ScrollViewer? submissionScroll;
    private readonly Button syncTraining = new(), accountSave = new();
    private readonly MenuItem qojLogin = new() { Header = "QOJ 登录授权" };
    private readonly Button qojPrompt = new() { IsVisible = false, HorizontalAlignment = HorizontalAlignment.Left,
        Margin = new Thickness(0, 8, 0, 0) };
    private string? qojPromptAccount;
    private Button previousPage = null!, nextPage = null!, contestAction = null!;
    private string? selectedContestId;
    private readonly Dictionary<Border, TrainingContest> contestRows = new();
    private CancellationTokenSource? trainingCancellation;
    private readonly DispatcherTimer trainingRefreshTimer = new() { Interval = TimeSpan.FromMinutes(15) };
    private int submissionPage;
    private List<JudgeSubmission> filteredSubmissions = [];
    private DateTime submissionStatsDate;
    private readonly TextBox submissionSearch = Input("搜索题目、平台或判题结果");
    private readonly TextBox practiceSearch = Input("搜索比赛、题目或队友");
    private DateTime? selectedSubmissionDate;
    private readonly ContentControl heatmap = new();
    private bool syncing;
    private Button undoPracticeDelete = null!;
    private Action? restorePracticeItem;

    private void TrainingWritable() { Writable(); if (syncing) throw new InvalidOperationException("正在同步，请稍后再编辑训练记录。"); }

    private void UpdateTrainingRefresh()
    {
        if (selectedPage != 0 || Program.SmokeTest || Program.PreviewFile != null || loadFailed)
        {
            trainingRefreshTimer.Stop();
            return;
        }
        trainingRefreshTimer.Start();
        _ = RefreshTrainingWhenVisible();
    }

    private Task RefreshTrainingWhenVisible() =>
        IsVisible && WindowState != WindowState.Minimized && selectedPage == 0 && !syncing
            ? GuardAsync(SynchronizePlatforms)
            : Task.CompletedTask;

    private Control BuildTraining()
    {
        qojLogin.Click += async (_, _) => await GuardAsync(AuthorizeQoj);
        qojPrompt.Click += async (_, _) => await GuardAsync(AuthorizeQoj);
        syncTraining.ContextMenu = new ContextMenu { Items =
        {
            qojLogin,
            TrainingMenuItem("同步详情", () => _ = GuardAsync(ShowTrainingSyncDetails))
        }};
        MacWindow.StyleMenu(this, syncTraining.ContextMenu, allSpaces: false);
        const string syncHelp = "右键打开 QOJ 登录授权和同步详情";
        ToolTip.SetTip(syncTraining, syncHelp);
        AutomationProperties.SetHelpText(syncTraining, syncHelp);
        syncTraining.Content = "同步";
        syncTraining.Click += async (_, _) =>
        {
            if (trainingCancellation is { } running) { running.Cancel(); return; }
            await GuardAsync(SynchronizePlatforms);
        };

        var totalAc = ActionButton("总 AC", () => _ = GuardAsync(ShowAcceptedPlatforms));
        totalAc.Classes.Add("training-stat");
        totalAc.Content = totalAcLabel;

        var add = new Button { Content = "＋ 添加" };
        add.Flyout = new MenuFlyout { Items =
        {
            TrainingMenuItem("待 VP 比赛", () => _ = GuardAsync(() => EditContest(null))),
            TrainingMenuItem("补题题目", () => _ = GuardAsync(() => EditProblem(null)))
        }};
        previousPage = ActionButton("上一页", () => { submissionPage--; RenderSubmissionPage(); });
        nextPage = ActionButton("下一页", () => { submissionPage++; RenderSubmissionPage(); });
        contestAction = ActionButton("加入补题清单", AddSelectedContestToPractice);
        trainingPages =
        [
            (TrainingLayout(contests, "比赛", "开始时间", "状态", "双击打开 · 右键查看更多操作", contestAction),
                contestSearch, ActionButton("＋ 添加比赛", () => _ = GuardAsync(() => EditContest(null, scheduleOnly: true)))),
            (TrainingLayout(practice, "内容", "状态", "操作", "右侧直接操作 · 后置顶的排在前面"),
                Row(practiceSearch, showCompleted), add),
            (TrainingLayout(submissions, "题目", "时间", "结果", "双击打开 · 右键查看更多操作", Row(previousPage, nextPage), heatmap),
                Row(submissionSearch, submissionSummary), ActionButton("全部日期", () => SelectSubmissionDate(null)))
        ];
        trainingLinks = new[] { "比赛", "补题清单", "提交墙" }.Select((label, index) =>
        {
            var button = ActionButton(label, () => SelectTrainingPage(index));
            button.Classes.Add("training-link");
            return button;
        }).ToArray();

        contestSearch.TextChanged += (_, _) => RefreshContests();
        practiceSearch.TextChanged += (_, _) => RefreshPractice();
        showCompleted.IsCheckedChanged += (_, _) => RefreshPractice();
        submissionSearch.TextChanged += (_, _) => { submissionPage = 0; FilterSubmissions(); };
        contestSearch.Width = practiceSearch.Width = submissionSearch.Width = 230;
        contestSearch.HorizontalAlignment = HorizontalAlignment.Left;
        submissionSummary.VerticalAlignment = showCompleted.VerticalAlignment = VerticalAlignment.Center;

        var stats = Row(totalAc, new Border { Classes = { "training-stat" }, Child = todayAc });
        var sectionBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 }
            .With(Row(trainingLinks), stats);
        undoPracticeDelete = ActionButton("撤销删除", () =>
        {
            if (restorePracticeItem == null) return;
            ChangeTraining(restorePracticeItem);
            restorePracticeItem = null;
            undoPracticeDelete.IsEnabled = false;
        });
        undoPracticeDelete.IsEnabled = false;
        var tools = SplitBar(trainingFilters, Row(undoPracticeDelete, syncTraining, trainingPageAction));
        var toolbar = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 0, 10), Children = { sectionBar, tools } };
        var layout = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        DockPanel.SetDock(qojPrompt, Dock.Bottom);
        layout.Children.Add(toolbar);
        layout.Children.Add(qojPrompt);
        layout.Children.Add(trainingBody);
        SelectTrainingPage(0);
        RefreshTraining();
        return layout;
    }

    private void SelectTrainingPage(int page)
    {
        if (trainingPage == page) return;
        trainingPage = page;
        undoPracticeDelete.IsVisible = page == 1;
        for (int index = 0; index < trainingLinks.Length; index++)
            SetNavigationSelection(trainingLinks[index], index == page);

        var (body, filters, action) = trainingPages[page];
        trainingBody.Content = body;
        trainingFilters.Content = filters;
        trainingPageAction.Content = action;
        trainingPageAction.IsVisible = action != null;
    }

    private static Control SplitBar(Control left, Control right)
    {
        var bar = new DockPanel();
        DockPanel.SetDock(right, Dock.Right);
        bar.Children.Add(right);
        bar.Children.Add(left);
        return bar;
    }

    private Control TrainingLayout(StackPanel rows, string name, string detail, string actions, string hint,
        Control? footerActions = null, Control? overview = null)
    {
        int contentRow = overview == null ? 0 : 1;
        var layout = new Grid { RowDefinitions = new RowDefinitions(overview == null ? "*,Auto" : "Auto,*,Auto"), RowSpacing = 10 };
        var scroll = new ScrollViewer { Content = rows, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        if (rows == submissions) submissionScroll = scroll;
        var table = new DockPanel();
        var header = TrainingColumns(Text(name, true), Text(detail, true), Text(actions, true));
        header.Margin = new Thickness(16, 12);
        DockPanel.SetDock(header, Dock.Top);
        table.Children.Add(header);
        table.Children.Add(scroll);
        var surface = new Border { Classes = { "training-surface" }, ClipToBounds = true, Child = table };
        var footer = SplitBar(Text(hint, true), footerActions ?? new Border());
        Grid.SetRow(surface, contentRow);
        Grid.SetRow(footer, contentRow + 1);
        if (overview != null) layout.Children.Add(overview);
        layout.Children.Add(surface);
        layout.Children.Add(footer);
        return layout;
    }

    private Control BuildTrainingAccounts()
    {
        var fields = new StackPanel { Spacing = 10 };
        foreach (var platform in Enum.GetValues<JudgePlatform>())
        {
            var label = TrainingIdentity.Name(platform) + " 账号";
            var input = Input(platform is JudgePlatform.Nowcoder or JudgePlatform.Luogu ? "数字 UID 或个人主页链接" : "用户名或个人主页链接",
                data.Accounts.GetValueOrDefault(platform, ""));
            Avalonia.Automation.AutomationProperties.SetName(input, label);
            accounts.Add(platform, input);
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("124,*") };
            var title = Text(label, true);
            title.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(input, 1);
            row.Children.Add(title);
            row.Children.Add(input);
            fields.Children.Add(row);
        }
        accountSave.Content = "保存绑定";
        accountSave.Classes.Add("primary");
        accountSave.Click += async (_, _) => await GuardAsync(async () =>
        {
            SaveTrainingAccounts();
            await SynchronizePlatforms();
        });
        return new Expander
        {
            Header = "OJ 账号绑定",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = Column(Text("填写用户名、UID 或个人主页链接。留空可解除绑定。", true), fields, accountSave)
        };
    }

    private async Task ShowTrainingSyncDetails()
    {
        var messages = data.SyncMessages.OrderBy(pair => pair.Key)
            .Select(pair => Text($"{TrainingIdentity.Name(pair.Key)}：{pair.Value}")).ToArray();
        var dialog = new Window
        {
            Title = "同步详情", Width = 600, Height = 340,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = Page(Column(messages.Length > 0 ? messages : [Text("暂无同步详情。", true)]))
        };
        await dialog.ShowDialog(this);
    }

    private void SaveTrainingAccounts()
    {
        TrainingWritable();
        var next = accounts.ToDictionary(pair => pair.Key, pair => TrainingIdentity.Account(pair.Key, pair.Value.Text ?? ""));
        var working = CopyTrainingData();
        foreach (var (platform, name) in next)
        {
            if (working.Accounts.GetValueOrDefault(platform, "").Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            working.SubmissionSyncAt.Remove(platform);
            working.Coverage.Remove(platform);
            working.SyncMessages.Remove(platform);
            if (platform == JudgePlatform.Nowcoder) working.NowcoderTrackerSyncAt = null;
            if (platform == JudgePlatform.Luogu) working.LuoguPassedProblems = null;
        }
        working.Accounts = next;
        trainingStore.Save(working);
        data = working;
        foreach (var (platform, input) in accounts) input.Text = next[platform];
        RefreshTraining();
        status.Text = "账号绑定已保存。";
    }

    private TrainingData CopyTrainingData() =>
        JsonSerializer.Deserialize<TrainingData>(JsonSerializer.Serialize(data, PetPack.JsonOptions), PetPack.JsonOptions)!;

    private MenuItem TrainingMenuItem(string label, Action action)
    {
        var item = new MenuItem { Header = label };
        item.Click += (_, _) => Guard(action);
        return item;
    }

    private IEnumerable<JudgeSubmission> CurrentSubmissions() => data.Submissions.Where(s => data.Accounts.TryGetValue(s.Platform, out var a) && a.Equals(s.Account, StringComparison.OrdinalIgnoreCase));
    private IEnumerable<(JudgePlatform Platform, string Key)> AcceptedProblems(IEnumerable<(JudgePlatform Platform, string Key)> submitted)
    {
        var passed = submitted;
        if (data.LuoguPassedProblems is { } snapshot &&
            data.Accounts.GetValueOrDefault(JudgePlatform.Luogu, "").Equals(snapshot.Account, StringComparison.OrdinalIgnoreCase))
            passed = passed.Concat(snapshot.Problems.Select(p => (JudgePlatform.Luogu, p.Key.ToLowerInvariant())));
        return passed.Distinct();
    }

    private async Task ShowAcceptedPlatforms()
    {
        var submitted = CurrentSubmissions().Where(s => s.Accepted)
            .Select(s => (s.Platform, Key: s.ProblemKey.ToLowerInvariant()));
        var counts = AcceptedProblems(submitted).GroupBy(p => p.Platform).ToDictionary(g => g.Key, g => g.Count());
        var dialog = new AcceptedPlatformsWindow(counts);
        await dialog.ShowDialog(this);
    }

    private static bool Matches(string? query, params string[] fields)
    {
        var term = query?.Trim();
        return string.IsNullOrEmpty(term) || fields.Any(field => field.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    private void RefreshTraining()
    {
        if (!string.Equals(qojPromptAccount, data.Accounts.GetValueOrDefault(JudgePlatform.Qoj), StringComparison.OrdinalIgnoreCase))
            qojPrompt.IsVisible = false;
        RefreshContests();
        RefreshPractice();
        RefreshSubmissionStats();
        FilterSubmissions();
    }

    private void RefreshContests()
    {
        var now = DateTimeOffset.Now;
        var schedule = data.Contests.Where(c => c.Start is { } start ? (c.End ?? start.AddDays(1)) > now : c.Custom && !c.WantVp)
            .OrderBy(c => c.Start).ToList();
        trainingLinks[0].Content = $"比赛  {schedule.Count}";
        contests.Children.Clear();
        contestRows.Clear();
        foreach (var contest in schedule.Where(c => Matches(contestSearch.Text, c.Title, c.Teammates, c.Notes)))
        {
            var row = TrainingRow(contest.Title, contest.Teammates.Length > 0 ? contest.Teammates : "近期赛程",
                contest.Start?.ToLocalTime().ToString("MM-dd ddd HH:mm", Chinese) ?? "时间待定",
                Badge(contest.ScheduleStatus(now)), () => OpenUrl(contest.Url));
            row.Focusable = true;
            row.GotFocus += (_, _) => SelectContest(contest.Id);
            row.PointerPressed += (_, _) => { row.Focus(); SelectContest(contest.Id); };
            row.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                Guard(() => OpenUrl(contest.Url));
            };
            row.ContextMenu = RowMenu(("打开比赛", () => OpenUrl(contest.Url)),
                ("编辑计划", () => _ = GuardAsync(() => EditContest(contest))));
            contestRows.Add(row, contest);
            contests.Children.Add(row);
        }
        SelectContest(contestRows.Values.Any(c => c.Id == selectedContestId)
            ? selectedContestId : contestRows.Values.FirstOrDefault()?.Id);

        if (contests.Children.Count == 0) contests.Children.Add(Text("没有匹配的比赛。", true));
    }

    private void RefreshPractice()
    {
        var now = DateTimeOffset.Now;
        var vp = data.Contests.Where(c => c.WantVp && data.IsCurrent(c)).ToList();
        var problems = data.Upsolves.Where(data.IsCurrent).ToList();
        trainingLinks[1].Content = $"补题清单  {vp.Count + problems.Count}";
        var pending = $"{vp.Count(c => !c.VpDone)} 场待 VP · {problems.Count(p => p.State != PracticeState.Done)} 道待补题";
        ToolTip.SetTip(trainingLinks[1], pending);
        AutomationProperties.SetHelpText(trainingLinks[1], pending);
        practice.Children.Clear();
        var showDone = showCompleted.IsChecked == true;
        var plans = vp.Where(c => (showDone || !c.VpDone) && Matches(practiceSearch.Text, c.Title, c.Teammates, c.Notes))
            .Select(c => (Done: c.VpDone, Pin: c.PinOrder, Planned: c.VpAt ?? DateTimeOffset.MaxValue, View: ContestPracticeRow(c, now)))
            .Concat(problems.Where(p => showDone || p.State != PracticeState.Done)
                .Select(p => (Problem: p, Reference: data.ProblemReference(p.Platform, p.ProblemKey, p.Contest, p.Title)))
                .Where(row => Matches(practiceSearch.Text, row.Problem.Title, row.Problem.ProblemKey, row.Reference, row.Problem.Contest, row.Problem.Notes))
                .Select(row => (Done: row.Problem.State == PracticeState.Done, Pin: row.Problem.PinOrder,
                    Planned: DateTimeOffset.MaxValue, View: ProblemPracticeRow(row.Problem, row.Reference))));
        foreach (var plan in plans.OrderByDescending(p => p.Pin).ThenBy(p => p.Done).ThenBy(p => p.Planned))
            practice.Children.Add(plan.View);

        if (practice.Children.Count == 0) practice.Children.Add(Text("没有匹配的补题或 VP 计划。", true));
    }

    private static DateTime BeijingToday => DateTimeOffset.UtcNow.ToOffset(BeijingOffset).Date;

    private void RefreshSubmissionStats()
    {
        var today = BeijingToday;
        var dailyAccepted = CurrentSubmissions().Where(s => s.Accepted)
            .Select(s => (Date: s.Time.ToOffset(BeijingOffset).Date, s.Platform, Key: s.ProblemKey.ToLowerInvariant()))
            .Distinct().ToList();
        var activity = dailyAccepted.GroupBy(s => s.Date).ToDictionary(g => g.Key, g => g.Count());
        totalAcLabel.Text = $"总 AC：{AcceptedProblems(dailyAccepted.Select(s => (s.Platform, s.Key))).Count()} 题 ›";
        todayAc.Text = $"今日 AC：{activity.GetValueOrDefault(today)} 题";
        heatmap.Content = BuildHeatmap(today, activity);
        submissionStatsDate = today;
    }

    private void FilterSubmissions()
    {
        var filtered = CurrentSubmissions().Where(s => selectedSubmissionDate == null || s.Time.ToOffset(BeijingOffset).Date == selectedSubmissionDate);
        var query = submissionSearch.Text?.Trim();
        if (!string.IsNullOrEmpty(query))
        {
            filtered = filtered.Where(s => Matches(query, s.Title, s.ProblemKey, s.Verdict, s.ShortVerdict(), TrainingIdentity.Name(s.Platform)) ||
                Matches(query, data.ProblemReference(s.Platform, s.ProblemKey)));
        }
        filteredSubmissions = filtered.OrderByDescending(s => s.Time).ToList();
        RenderSubmissionPage();
    }

    private void RenderSubmissionPage()
    {
        if (submissionStatsDate != BeijingToday) RefreshSubmissionStats();
        submissions.Children.Clear();
        var pages = Math.Max(1, (filteredSubmissions.Count + SubmissionsPerPage - 1) / SubmissionsPerPage);
        submissionPage = Math.Clamp(submissionPage, 0, pages - 1);
        previousPage.IsEnabled = submissionPage > 0;
        nextPage.IsEnabled = submissionPage + 1 < pages;
        submissionSummary.Text = $"{selectedSubmissionDate?.ToString("MM-dd") ?? "全部提交"} · {filteredSubmissions.Count} 条 · 第 {submissionPage + 1}/{pages} 页";
        foreach (var submission in filteredSubmissions.Skip(submissionPage * SubmissionsPerPage).Take(SubmissionsPerPage))
        {
            var reference = data.ProblemReference(submission.Platform, submission.ProblemKey);
            var row = TrainingRow(submission.Title, $"{TrainingIdentity.Name(submission.Platform)} · {reference}",
                submission.Time.ToLocalTime().ToString("MM-dd ddd HH:mm", Chinese), VerdictBadge(submission),
                () => OpenUrl(submission.Url), 58);
            row.ContextMenu = RowMenu(("打开题目", () => OpenUrl(submission.Url)),
                ("加入补题清单", () => _ = GuardAsync(() => EditProblem(null, submission))));
            submissions.Children.Add(row);
        }
        if (submissions.Children.Count == 0) submissions.Children.Add(Text("没有匹配的提交。", true));
        if (submissionScroll != null) submissionScroll.Offset = default;
    }

    private void SelectContest(string? id)
    {
        selectedContestId = id;
        TrainingContest? selected = null;
        foreach (var (row, contest) in contestRows)
        {
            bool active = contest.Id == id;
            row.Classes.Set("selected", active);
            if (active) selected = contest;
        }
        contestAction.IsEnabled = selected != null;
        contestAction.Content = selected is { WantVp: true } && data.IsCurrent(selected) ? "查看补题清单" : "加入补题清单";
    }

    private void AddSelectedContestToPractice()
    {
        if (contestRows.Values.FirstOrDefault(c => c.Id == selectedContestId) is not { } contest) return;
        if (!contest.WantVp || !data.IsCurrent(contest))
            ChangeTraining(() => { contest.WantVp = true; contest.VpDone = false; contest.AutomaticVpFor = ""; });
        if (contest.VpDone) showCompleted.IsChecked = true;
        SelectTrainingPage(1);
    }

    private Control ContestPracticeRow(TrainingContest contest, DateTimeOffset now) =>
        TrainingRow(contest.Title, $"{(contest.PinOrder > 0 ? "已置顶 · " : "")}整场 VP  {contest.Teammates}  {contest.Notes}",
            contest.Status(now), PracticeActions(contest.PinOrder > 0, contest.VpDone,
                () => OpenUrl(contest.Url), () => EditContest(contest),
                () => ChangeTraining(() => data.TogglePin(contest)),
                () => ChangeTraining(() => contest.VpDone = !contest.VpDone),
                () => DeletePracticeItem(data.AutomaticKey(contest.Platform, "contest", contest.Id),
                    () => contest.WantVp = false,
                    () => data.Contests.First(c => c.Id == contest.Id).WantVp = true)),
            () => OpenUrl(contest.Url));

    private Control ProblemPracticeRow(UpsolveItem problem, string reference) =>
        TrainingRow(problem.Title, $"{(problem.PinOrder > 0 ? "已置顶 · " : "")}{TrainingIdentity.Name(problem.Platform)} · {reference}  {problem.Notes}",
            problem.State == PracticeState.Done ? "已完成" : "待补题",
            PracticeActions(problem.PinOrder > 0, problem.State == PracticeState.Done,
                () => OpenUrl(problem.Url), () => EditProblem(problem),
                () => ChangeTraining(() => data.TogglePin(problem)),
                () => ChangeTraining(() =>
                {
                    problem.State = problem.State == PracticeState.Done ? PracticeState.Pending : PracticeState.Done;
                    problem.AcceptedAt = null;
                    problem.AcceptedBy = "";
                }),
                () =>
                {
                    int index = data.Upsolves.IndexOf(problem);
                    DeletePracticeItem(data.AutomaticKey(problem.Platform, "problem", problem.ProblemKey),
                        () => data.Upsolves.Remove(problem),
                        () => data.Upsolves.Insert(Math.Min(index, data.Upsolves.Count), problem));
                }),
            () => OpenUrl(problem.Url));

    private void DeletePracticeItem(string automaticKey, Action remove, Action restore)
    {
        bool alreadyIgnored = data.IgnoredAutomatic.Contains(automaticKey);
        ChangeTraining(() =>
        {
            data.IgnoredAutomatic.Add(automaticKey);
            remove();
        });
        restorePracticeItem = () =>
        {
            restore();
            if (!alreadyIgnored) data.IgnoredAutomatic.Remove(automaticKey);
        };
        undoPracticeDelete.IsEnabled = true;
    }

    private static readonly Geometry OpenIcon = Geometry.Parse("M10,3 H5 Q3,3 3,5 V19 Q3,21 5,21 H19 Q21,21 21,19 V14 M15,3 H21 V9 M21,3 L10,14");
    private static readonly Geometry EditIcon = Geometry.Parse("M4,20 L5,15 17,3 21,7 9,19 Z M14,6 L18,10");
    private static readonly Geometry PinIcon = Geometry.Parse("M8,3 H16 L15,10 19,14 V16 H5 V14 L9,10 Z M12,16 V22");
    private static readonly Geometry CompleteIcon = Geometry.Parse("M3,12 L9,18 21,5");
    private static readonly Geometry RemoveIcon = Geometry.Parse("M3,6 H21 M9,6 V3 H15 V6 M5,6 L6,19 Q6,21 8,21 H16 Q18,21 18,19 L19,6 M10,10 V17 M14,10 V17");

    private Control PracticeActions(bool pinned, bool done, Action open, Func<Task> edit,
        Action togglePin, Action toggleDone, Action remove) => Row(
            PracticeIcon(ActionButton("打开", open), OpenIcon),
            PracticeIcon(AsyncButton("编辑", edit), EditIcon),
            PracticeIcon(ActionButton(pinned ? "取消置顶" : "置顶", togglePin), PinIcon, pinned),
            PracticeIcon(ActionButton(done ? "撤销完成" : "完成", toggleDone), CompleteIcon, done),
            PracticeIcon(ActionButton("移除", remove), RemoveIcon));

    private static Button PracticeIcon(Button button, Geometry geometry, bool active = false)
    {
        var label = (string)button.Content!;
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);
        button.Classes.Add("practice-action");
        var glyph = new Avalonia.Controls.Shapes.Path
        {
            Data = geometry, Stroke = Brush.Parse(active ? "#A6E3C6" : "#ADBAC8"),
            Fill = active && geometry == PinIcon ? Brush.Parse("#557BAF98") : null,
            StrokeThickness = 1.8, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round
        };
        button.Content = new Viewbox { Width = 22, Height = 22,
            Child = new Canvas { Width = 24, Height = 24, Children = { glyph } } };
        return button;
    }

    private void ChangeTraining(Action change)
    {
        TrainingWritable();
        var previous = CopyTrainingData();
        try { change(); trainingStore.Save(data); }
        catch { data = previous; RefreshTraining(); throw; }
        RefreshTraining();
    }

    private Border TrainingRow(string title, string subtitle, string detail, Control actions, Action open, double height = 72)
    {
        var name = Text(title);
        name.FontSize = 16;
        name.MaxLines = 2;
        var description = Text(subtitle, true);
        description.MaxLines = 2;
        var cells = TrainingColumns(new StackPanel { Spacing = 4, Children = { name, description } }, Text(detail, true), actions);
        var row = new Border { MinHeight = height, Padding = new Thickness(16, 8), Classes = { "training-row" }, Child = cells };
        row.DoubleTapped += (_, e) =>
        {
            for (var control = e.Source as Control; control != null && control != row; control = control.Parent as Control)
                if (control is Button) return;
            Guard(open);
        };
        return row;
    }

    private static Grid TrainingColumns(Control name, Control detail, Control actions)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,140,146"), ColumnSpacing = 12 };
        if (actions is StackPanel { Children.Count: > 2 } || actions is TextBlock { Text: "操作" })
            grid.ColumnDefinitions = new ColumnDefinitions("*,100,252");
        foreach (var cell in new[] { name, detail, actions })
        {
            cell.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(cell, grid.Children.Count);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private static Border Badge(string value) => new() { Classes = { "training-badge" },
        HorizontalAlignment = HorizontalAlignment.Left, Child = Text(value, true) };

    private static Border VerdictBadge(JudgeSubmission submission)
    {
        var verdict = submission.ShortVerdict();
        var tone = verdict switch
        {
            "AC" => "accepted",
            "WA" or "RE" => "incorrect",
            "TLE" or "ILE" => "timeout",
            "MLE" => "memory",
            _ => "secondary-verdict"
        };
        var label = new TextBlock { Text = verdict, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 126 };
        var badge = new Border { Classes = { "training-badge", tone }, HorizontalAlignment = HorizontalAlignment.Left, Child = label };
        ToolTip.SetTip(badge, submission.Verdict);
        return badge;
    }

    private ContextMenu RowMenu(params (string Label, Action Action)[] actions)
    {
        var menu = new ContextMenu();
        MacWindow.StyleMenu(this, menu, allSpaces: false);
        foreach (var (label, action) in actions)
            menu.Items.Add(TrainingMenuItem(label, action));
        return menu;
    }

    private void SelectSubmissionDate(DateTime? date)
    {
        selectedSubmissionDate = date;
        submissionPage = 0;
        RefreshSubmissionStats();
        FilterSubmissions();
    }

    private Control BuildHeatmap(DateTime today, IReadOnlyDictionary<DateTime, int> counts)
    {
        var start = today.AddDays(-364);
        start = start.AddDays(-((int)start.DayOfWeek + 6) % 7);
        var weeks = (today - start).Days / 7 + 1;
        var days = new UniformGrid { Columns = weeks, Rows = 7 };
        var months = new UniformGrid { Columns = weeks, Rows = 1 };
        for (int week = 0; week < weeks; week++)
        {
            var date = start.AddDays(week * 7);
            var label = Enumerable.Range(0, 7).Select(day => date.AddDays(day)).FirstOrDefault(d => d.Day == 1 && d <= today);
            months.Children.Add(new TextBlock { Text = label == default ? "" : label.ToString("MMM", System.Globalization.CultureInfo.InvariantCulture),
                FontSize = 10, TextWrapping = TextWrapping.NoWrap });
        }
        for (int day = 0; day < 7; day++)
        for (int week = 0; week < weeks; week++)
        {
            var date = start.AddDays(week * 7 + day);
            if (date > today || date < today.AddDays(-364)) { days.Children.Add(new Border()); continue; }
            var count = counts.GetValueOrDefault(date);
            var cell = new Button { Classes = { "heatmap-cell" }, HorizontalAlignment = HorizontalAlignment.Stretch,
                Background = Brush.Parse(HeatmapColor(count)), BorderThickness = new Thickness(selectedSubmissionDate == date ? 1 : 0),
                BorderBrush = Brushes.White, Padding = default, Margin = new Thickness(1), MinHeight = 10, Height = 12 };
            var label = $"{date:yyyy-MM-dd} · {count} 题 AC";
            Avalonia.Automation.AutomationProperties.SetName(cell, label);
            ToolTip.SetTip(cell, label);
            cell.Click += (_, _) => SelectSubmissionDate(date == selectedSubmissionDate ? null : date);
            days.Children.Add(cell);
        }
        var legend = Row(Text("少", true));
        foreach (var count in new[] { 0, 1, 3, 6, 10 })
            legend.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = Brush.Parse(HeatmapColor(count)) });
        legend.Children.Add(Text("多", true));
        legend.HorizontalAlignment = HorizontalAlignment.Right;
        return new Border { Background = Brush.Parse("#0F141A"), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8), Child = Column(months, days, legend) };
    }

    private static string HeatmapColor(int count) => count switch
    {
        0 => "#1A222B", <= 2 => "#104322", <= 5 => "#1B6C32", <= 9 => "#2F9C46", _ => "#54D36A"
    };

    private async Task SynchronizePlatforms()
    {
        TrainingWritable();
        var working = CopyTrainingData();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        trainingCancellation = cancel;
        syncing = true;
        syncTraining.Content = "停止";
        accountSave.IsEnabled = qojLogin.IsEnabled = qojPrompt.IsEnabled = false;
        try
        {
            using var client = new TrainingClient();
            var failed = new List<string>();
            foreach (var platform in Enum.GetValues<JudgePlatform>().Where(p => p != JudgePlatform.Qoj))
            {
                cancel.Token.ThrowIfCancellationRequested();
                var name = working.Accounts.GetValueOrDefault(platform, "");
                if (platform == JudgePlatform.Luogu && name.Length == 0) continue;
                status.Text = $"正在同步 {TrainingIdentity.Name(platform)}…";
                try
                {
                    if (!await SyncPlatform(client, working, platform, name, cancel.Token))
                        failed.Add(TrainingIdentity.Name(platform));
                }
                catch (Exception e) when (e is not OperationCanceledException || !cancel.IsCancellationRequested)
                {
                    failed.Add(TrainingIdentity.Name(platform));
                    working.SyncMessages[platform] = "同步失败：" + e.Message;
                }
            }
            var qojAccount = working.Accounts.GetValueOrDefault(JudgePlatform.Qoj, "");
            var qojFailed = OperatingSystem.IsMacOS() && qojAccount.Length > 0 &&
                !await SyncQojWithPlatforms(working, qojAccount, cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            trainingStore.Save(working);
            data = working;
            RefreshTraining();
            status.Text = failed.Count == 0 ? "其他平台同步完成。" : $"以下平台同步失败：{string.Join("、", failed)}。";
            if (!qojFailed && failed.Count == 0) status.Text = "同步完成。";
            if (qojFailed && !qojPrompt.IsVisible) status.Text += " QOJ 同步暂未完成，可点击「同步」重试。";
        }
        finally
        {
            trainingCancellation = null;
            syncing = false;
            syncTraining.Content = "同步";
            accountSave.IsEnabled = qojLogin.IsEnabled = qojPrompt.IsEnabled = true;
        }
    }

    private async Task<bool> SyncPlatform(TrainingClient client, TrainingData working, JudgePlatform platform, string name, CancellationToken token)
    {
        if (platform == JudgePlatform.Luogu)
        {
            working.LuoguPassedProblems = await client.LuoguPassedProblems(name, token);
            working.ApplyAccepted();
            working.SyncMessages[platform] = $"已同步 {working.LuoguPassedProblems.Problems.Count} 道公开过题。";
            return true;
        }

        var messages = new List<string>();
        bool success = true;
        try
        {
            var contests = await client.Contests(platform, token);
            working.MergeContests(contests.Where(c => c.Start >= DateTimeOffset.UtcNow.AddDays(-120)));
            messages.Add($"赛程 {contests.Count} 场");
        }
        catch (Exception e) when (e is not OperationCanceledException || !token.IsCancellationRequested)
        {
            success = false;
            messages.Add("赛程失败：" + e.Message);
        }

        if (name.Length == 0)
        {
            messages.Add("尚未绑定账号");
            working.SyncMessages[platform] = string.Join("；", messages);
            return success;
        }

        if (platform == JudgePlatform.Nowcoder)
        {
            try
            {
                var tracker = await client.NowcoderTrackerSubmissions(name, working.NowcoderTrackerSyncAt, token);
                working.MergeSubmissions(tracker.Items);
                if (tracker.CoveredThrough is { } date &&
                    (working.NowcoderTrackerSyncAt is not { } previous || date > previous))
                    working.NowcoderTrackerSyncAt = date;
                messages.Add($"Tracker {tracker.Items.Count} 条");
            }
            catch (Exception e) when (e is not OperationCanceledException || !token.IsCancellationRequested)
            {
                success = false;
                messages.Add("Tracker 同步失败：" + e.Message);
            }
        }

        try
        {
            if (platform == JudgePlatform.Codeforces) await Task.Delay(2100, token);
            var covered = working.Coverage.TryGetValue(platform, out var coverage) &&
                coverage.Account.Equals(name, StringComparison.OrdinalIgnoreCase);
            var incremental = covered && (platform != JudgePlatform.Nowcoder || coverage!.From == DateTimeOffset.MinValue);
            var last = incremental && working.SubmissionSyncAt.TryGetValue(platform, out var checkpoint)
                ? (DateTimeOffset?)checkpoint : null;
            var batch = await client.Submissions(platform, name, last, token);
            working.MergeSubmissions(batch.Items);
            TrainingAutomation.RecordCoverage(working, platform, name, batch);
            if (batch.Items.Count > 0) working.SubmissionSyncAt[platform] = batch.Items.Max(s => s.Time);
            messages.Add($"提交 {batch.Items.Count} 条 · {batch.Description}");

            try { await client.CacheAutomaticProblems(working, platform, DateTimeOffset.UtcNow, token, message => status.Text = message); }
            catch (Exception e) when (e is not OperationCanceledException || !token.IsCancellationRequested)
            {
                success = false;
                messages.Add("题目整理受限：" + e.Message + "（已读取的题单保留）");
            }
            token.ThrowIfCancellationRequested();
            var added = TrainingAutomation.Update(working, platform, DateTimeOffset.UtcNow);
            messages.Add($"自动加入 {added.Contests} 场待 VP、{added.Problems} 道待补题");
        }
        catch (Exception e) when (e is not OperationCanceledException || !token.IsCancellationRequested)
        {
            success = false;
            messages.Add("提交同步失败：" + e.Message);
        }

        working.SyncMessages[platform] = string.Join("；", messages);
        return success;
    }
    private async Task<bool> SyncQojWithPlatforms(TrainingData working, string account, CancellationToken token)
    {
        status.Text = "正在同步 QOJ…";
        try
        {
            var last = working.SubmissionSyncAt.TryGetValue(JudgePlatform.Qoj, out var checkpoint) ? (DateTimeOffset?)checkpoint : null;
            var result = await MacIntegration.QojSubmissions(account, false, last, token,
                page => { if (!token.IsCancellationRequested) status.Text = $"正在同步 QOJ · 第 {page} 页…"; });
            token.ThrowIfCancellationRequested();
            ApplyQojResult(working, account, result);
            qojPrompt.IsVisible = false;
            return true;
        }
        catch (QojAccessException access)
        {
            var prompt = access.VerificationRequired ? "QOJ 需要站点验证，点击继续" :
                MacIntegration.HasQojAuthorization(account) ? "QOJ 授权已过期，点击重新授权" : "QOJ 待授权，点击登录";
            qojPromptAccount = account;
            qojPrompt.Content = prompt;
            qojPrompt.IsVisible = true;
            working.SyncMessages[JudgePlatform.Qoj] = prompt + "。历史记录已保留。";
            return false;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            qojPrompt.IsVisible = false;
            working.SyncMessages[JudgePlatform.Qoj] = "同步失败：" + error.Message + " 原记录保留，可再次点击同步。";
            return false;
        }
    }

    private static void ApplyQojResult(TrainingData working, string account, QojSyncResult result)
    {
        MacIntegration.MarkQojAuthorized(account);
        var batch = result.Batch;
        working.MergeSubmissions(batch.Items);
        if (result.AdvanceCheckpoint)
        {
            TrainingAutomation.RecordCoverage(working, JudgePlatform.Qoj, account, batch);
            if (batch.Items.Count > 0)
            {
                var newest = batch.Items.Max(item => item.Time);
                if (!working.SubmissionSyncAt.TryGetValue(JudgePlatform.Qoj, out var old) || newest > old)
                    working.SubmissionSyncAt[JudgePlatform.Qoj] = newest;
            }
        }
        working.SyncMessages[JudgePlatform.Qoj] = $"{batch.Description} · 读取 {batch.Items.Count} 条";
    }

    private async Task AuthorizeQoj()
    {
        TrainingWritable();
        if (!OperatingSystem.IsMacOS()) throw new InvalidOperationException("QOJ 原生登录窗口需要在 Mac 上验证。");
        var name = data.Accounts.GetValueOrDefault(JudgePlatform.Qoj, "");
        if (name.Length == 0) throw new InvalidOperationException("请先到「设置 → OJ 账号绑定」保存 QOJ 账号。");
        syncing = true;
        syncTraining.IsEnabled = accountSave.IsEnabled = qojLogin.IsEnabled = qojPrompt.IsEnabled = false;
        try
        {
            var result = await MacIntegration.QojSubmissions(name, true, null, lifetime.Token);
            lifetime.Token.ThrowIfCancellationRequested();
            var working = CopyTrainingData();
            ApplyQojResult(working, name, result);
            trainingStore.Save(working);
            data = working;
            qojPrompt.IsVisible = false;
            RefreshTraining();
            status.Text = "QOJ 授权已保存。点击「同步」可更新 QOJ 提交。";
        }
        catch (OperationCanceledException) when (!lifetime.IsCancellationRequested)
        {
            status.Text = "QOJ 授权已取消，原记录保留。";
        }
        finally
        {
            syncing = false;
            syncTraining.IsEnabled = accountSave.IsEnabled = qojLogin.IsEnabled = qojPrompt.IsEnabled = true;
        }
    }
    private async Task EditProblem(UpsolveItem? old, JudgeSubmission? submission = null)
    {
        TrainingWritable();
        var title = Input("题目标题", old?.Title ?? submission?.Title); var url = Input("完整题目链接", old?.Url ?? submission?.Url);
        var notes = Input("备注", old?.Notes); notes.AcceptsReturn = true;
        var dialog = new Window { Title = "补题", Width = 530, Height = 430, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var error = Text("");
        dialog.Content = Page(Column(Field("标题", title), Field("题目链接", url), Field("备注", notes), error, ActionButton("保存", () => {
            try {
                TrainingWritable(); var (p, key) = TrainingIdentity.Problem(url.Text ?? "");
                if (string.IsNullOrWhiteSpace(title.Text)) throw new ArgumentException("请填写标题。");
                var safe = TrainingIdentity.SafeUrl(url.Text!);
                ChangeTraining(() =>
                {
                    var item = old == null ? new UpsolveItem() : data.Upsolves.Single(p => p.Id == old.Id);
                    item.Title = title.Text.Trim(); item.Url = safe;
                    item.Platform = p; item.ProblemKey = key; item.Notes = notes.Text ?? "";
                    if (old == null) data.Upsolves.Add(item);
                });
                dialog.Close();
            } catch (Exception e) { error.Text = e.Message; }
        }, true)));
        await dialog.ShowDialog(this);
    }
    private async Task EditContest(TrainingContest? old, bool scheduleOnly = false)
    {
        TrainingWritable();
        var title = Input("比赛标题", old?.Title); var url = Input("完整比赛链接", old?.Url);
        var planned = Input("yyyy-MM-dd HH:mm，可留空", (scheduleOnly ? old?.Start : old?.VpAt)?.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
        var teammates = Input("队友", old?.Teammates); var notes = Input("备注", old?.Notes);
        var dialog = new Window { Title = scheduleOnly ? "比赛" : "VP 计划", Width = 530, Height = 530, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var error = Text("");
        dialog.Content = Page(Column(Field("标题", title), Field("比赛链接", url), Field(scheduleOnly ? "开始时间（本机时区）" : "计划时间（本机时区）", planned), Field("队友", teammates), Field("备注", notes), error, ActionButton("保存", () => {
            try {
                TrainingWritable(); if (string.IsNullOrWhiteSpace(title.Text)) throw new ArgumentException("请填写标题。");
                var safe = TrainingIdentity.SafeUrl(url.Text ?? "");
                DateTimeOffset? at = string.IsNullOrWhiteSpace(planned.Text) ? null : new DateTimeOffset(DateTime.ParseExact(planned.Text, "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture));
                var contestPlatform = TrainingIdentity.ContestPlatform(safe);
                ChangeTraining(() =>
                {
                    var item = old == null ? new TrainingContest { Custom = true } : data.Contests.Single(c => c.Id == old.Id);
                    item.Title = title.Text.Trim(); item.Url = safe; item.Platform = contestPlatform;
                    if (scheduleOnly) item.Start = at;
                    else { item.WantVp = true; item.VpAt = at; item.AutomaticVpFor = ""; }
                    item.Teammates = teammates.Text ?? ""; item.Notes = notes.Text ?? "";
                    if (old == null) data.Contests.Add(item);
                });
                dialog.Close();
            } catch (Exception e) { error.Text = e.Message; }
        }, true)));
        await dialog.ShowDialog(this);
    }
}
