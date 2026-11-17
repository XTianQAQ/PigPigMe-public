using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using PigPigMe.Core;
using System.Text.Json;
namespace PigPigMe.Desktop;
internal sealed partial class WorkspaceWindow
{
    private readonly StackPanel contests = new() { Spacing = 8 }, practice = new() { Spacing = 8 }, submissions = new() { Spacing = 8 };
    private readonly TextBlock totals = Text("");
    private readonly ComboBox platform = new() { ItemsSource = Enum.GetValues<JudgePlatform>().Select(TrainingIdentity.Name).ToArray(), SelectedIndex = 0, MinWidth = 130 };
    private readonly TextBox account = Input("绑定账号 / 个人主页");
    private bool syncing;
    private void TrainingWritable() { Writable(); if (syncing) throw new InvalidOperationException("正在同步，请稍后再编辑训练记录。"); }
    private Control BuildTraining()
    {
        platform.SelectionChanged += (_, _) => account.Text = data.Accounts.GetValueOrDefault((JudgePlatform)platform.SelectedIndex, "");
        account.Text = data.Accounts.GetValueOrDefault(JudgePlatform.Codeforces, "");
        var bind = ActionButton("保存账号", () => {
            TrainingWritable(); var p = (JudgePlatform)platform.SelectedIndex;
            var normalized = TrainingIdentity.Account(p, account.Text ?? "");
            var previous = data.Accounts.GetValueOrDefault(p, "");
            if (!previous.Equals(normalized, StringComparison.OrdinalIgnoreCase)) {
                data.SubmissionSyncAt.Remove(p); data.Coverage.Remove(p); data.SyncMessages.Remove(p);
                if (p == JudgePlatform.Nowcoder) data.NowcoderTrackerSyncAt = null;
            }
            data.Accounts[p] = normalized; trainingStore.Save(data); RefreshTraining(); status.Text = "账号已保存。";
        });
        var pages = new TabControl();
        pages.Items.Add(new TabItem { Header = "近期比赛", Content = Page(contests) });
        pages.Items.Add(new TabItem { Header = "补题与 VP", Content = Page(practice) });
        pages.Items.Add(new TabItem { Header = "提交记录", Content = Page(submissions) });
        RefreshTraining();
        var heading = Column(totals, Row(platform, account, bind, AsyncButton("同步该平台", SyncPlatform)),
            Row(ActionButton("添加补题", () => _ = GuardAsync(() => EditProblem(null)), true),
                ActionButton("添加 VP", () => _ = GuardAsync(() => EditContest(null))),
                AsyncButton("QOJ 登录与同步", SyncQoj)),
            Text("公开同步：CF / AtCoder / 牛客 / 洛谷。QOJ 使用 Mac 内嵌登录窗口；账号只保存在本机。", true));
        heading.Margin = new Thickness(24, 16, 24, 8);
        var dock = new DockPanel(); DockPanel.SetDock(heading, Dock.Top); dock.Children.Add(heading); dock.Children.Add(pages); return dock;
    }
    private IEnumerable<JudgeSubmission> CurrentSubmissions() => data.Submissions.Where(s => data.Accounts.TryGetValue(s.Platform, out var a) && a.Equals(s.Account, StringComparison.OrdinalIgnoreCase));
    private void RefreshTraining()
    {
        var current = CurrentSubmissions().ToList();
        var passed = current.Where(s => s.Accepted).Select(s => (s.Platform, s.ProblemKey.ToLowerInvariant())).ToHashSet();
        if (data.LuoguPassedProblems is { } snapshot && data.Accounts.GetValueOrDefault(JudgePlatform.Luogu, "") == snapshot.Account)
            foreach (var p in snapshot.Problems) passed.Add((JudgePlatform.Luogu, p.Key.ToLowerInvariant()));
        var today = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).Date;
        var daily = current.Where(s => s.Accepted && s.Time.ToOffset(TimeSpan.FromHours(8)).Date == today).DistinctBy(s => (s.Platform, s.ProblemKey.ToLowerInvariant())).Count();
        totals.Text = $"总 AC：{passed.Count} 题    今日 AC：{daily} 题（北京时间）    " +
            string.Join(" · ", passed.GroupBy(x => x.Platform).Select(g => $"{TrainingIdentity.Name(g.Key)} {g.Count()}"));
        contests.Children.Clear(); practice.Children.Clear(); submissions.Children.Clear();
        foreach (var c in data.Contests.Where(c => c.Start >= DateTimeOffset.Now.AddDays(-7)).OrderBy(c => c.Start))
            contests.Children.Add(Card(c.Title, $"{TrainingIdentity.Name(c.Platform)} · {c.Start?.ToLocalTime():yyyy-MM-dd HH:mm} · {c.ScheduleStatus(DateTimeOffset.Now)}",
                ActionButton("打开网页", () => OpenUrl(c.Url)), ActionButton("安排 VP", () => _ = GuardAsync(() => EditContest(c)))));
        foreach (var c in data.Contests.Where(c => c.WantVp && data.IsCurrent(c)).OrderByDescending(c => c.PinOrder).ThenBy(c => c.VpAt))
            practice.Children.Add(Card(c.Title, $"{c.Status(DateTimeOffset.Now)} · {c.VpAt?.ToLocalTime():yyyy-MM-dd HH:mm} · {c.Teammates}\n{c.Notes}",
                ActionButton("打开网页", () => OpenUrl(c.Url)), ActionButton("编辑", () => _ = GuardAsync(() => EditContest(c))),
                ActionButton("完成 / 重开", () => { TrainingWritable(); c.VpDone = !c.VpDone; trainingStore.Save(data); RefreshTraining(); }),
                AsyncButton("移除", async () => { TrainingWritable(); if (!await Confirm("移除这场 VP 计划？")) return; TrainingWritable();
                    data.IgnoredAutomatic.Add(data.AutomaticKey(c.Platform, "vp", c.Id)); c.WantVp = false; trainingStore.Save(data); RefreshTraining(); })));
        foreach (var p in data.Upsolves.Where(data.IsCurrent).OrderBy(p => p.State).ThenByDescending(p => p.PinOrder))
            practice.Children.Add(Card(p.Title, $"{TrainingIdentity.Name(p.Platform)} · {p.ProblemKey} · {(p.State == PracticeState.Done ? "已完成" : "待补题")}\n{p.Notes}",
                ActionButton("打开网页", () => OpenUrl(p.Url)), ActionButton("编辑", () => _ = GuardAsync(() => EditProblem(p))),
                ActionButton("置顶", () => { TrainingWritable(); data.TogglePin(p); trainingStore.Save(data); RefreshTraining(); }),
                AsyncButton("移除", async () => { TrainingWritable(); if (!await Confirm("移除这道补题？")) return; TrainingWritable();
                    data.IgnoredAutomatic.Add(data.AutomaticKey(p.Platform, "problem", p.ProblemKey)); data.Upsolves.Remove(p); trainingStore.Save(data); RefreshTraining(); })));
        var heatmap = new WrapPanel { ItemWidth = 15, ItemHeight = 19 };
        for (int day = 364; day >= 0; day--)
        {
            var date = today.AddDays(-day);
            int count = current.Where(s => s.Accepted && s.Time.ToOffset(TimeSpan.FromHours(8)).Date == date).DistinctBy(s => (s.Platform, s.ProblemKey.ToLowerInvariant())).Count();
            var dot = new Border { Width = 11, Height = 11, CornerRadius = new CornerRadius(3), Background = Brush.Parse(count switch { 0 => "#27323D", <= 2 => "#22563B", <= 5 => "#368B57", <= 9 => "#67BC76", _ => "#A6E3C6" }) };
            ToolTip.SetTip(dot, $"{date:yyyy-MM-dd} · {count} 题 AC"); heatmap.Children.Add(dot);
        }
        submissions.Children.Add(Text("近 365 天 · 深色为零 AC，绿色越亮题数越多", true)); submissions.Children.Add(heatmap);
        foreach (var s in current.OrderByDescending(s => s.Time).Take(200))
            submissions.Children.Add(Card(s.Title, $"{TrainingIdentity.Name(s.Platform)} · {s.Verdict} · {s.Time.ToLocalTime():yyyy-MM-dd HH:mm}",
                ActionButton("打开题目", () => OpenUrl(s.Url))));
        submissions.Children.Add(Text("此页显示最近 200 条，完整同步记录保留在本机。", true));
        if (contests.Children.Count == 0) contests.Children.Add(Text("还没有近期赛程，选择平台后同步即可。", true));
        if (practice.Children.Count == 0) practice.Children.Add(Text("还没有补题或 VP 计划，可以手动添加或同步自动整理。", true));
    }
    private static Control Card(string title, string detail, params Control[] actions) =>
        new Border { Padding = new Thickness(16), CornerRadius = new CornerRadius(8), Background = Brush.Parse("#1D242D"),
            Child = Column(Text(title), Text(detail, true), new WrapPanel().WithChildren(actions)) };

    private async Task SyncPlatform()
    {
        TrainingWritable(); syncing = true;
        var p = (JudgePlatform)platform.SelectedIndex;
        var working = JsonSerializer.Deserialize<TrainingData>(JsonSerializer.Serialize(data, PetPack.JsonOptions), PetPack.JsonOptions)!;
        try
        {
            status.Text = "正在同步 " + TrainingIdentity.Name(p) + "…";
            using var client = new TrainingClient();
            working.MergeContests(await client.Contests(p, lifetime.Token));
            var name = working.Accounts.GetValueOrDefault(p, "");
            if (name.Length > 0)
            {
                if (p == JudgePlatform.Qoj) throw new InvalidOperationException("QOJ 请选择“QOJ 登录与同步”。");
                if (p == JudgePlatform.Luogu) { working.LuoguPassedProblems = await client.LuoguPassedProblems(name, lifetime.Token); working.ApplyAccepted(); }
                else
                {
                    var batch = await client.Submissions(p, name, working.SubmissionSyncAt.GetValueOrDefault(p) is var last && last != default ? last : null, lifetime.Token);
                    working.MergeSubmissions(batch.Items); TrainingAutomation.RecordCoverage(working, p, name, batch);
                    if (batch.CoveredThrough is { } through) working.SubmissionSyncAt[p] = through;
                    working.SyncMessages[p] = batch.Description;
                    if (p == JudgePlatform.Nowcoder)
                    {
                        try {
                            var tracker = await client.NowcoderTrackerSubmissions(name, working.NowcoderTrackerSyncAt, lifetime.Token);
                            working.MergeSubmissions(tracker.Items);
                            if (tracker.CoveredThrough is { } t) working.NowcoderTrackerSyncAt = t;
                        } catch (Exception e) when (e is not OperationCanceledException) { working.SyncMessages[p] += "；Tracker 未完成，竞赛站记录已保留。"; }
                    }
                    await client.CacheAutomaticProblems(working, p, DateTimeOffset.Now, lifetime.Token);
                    TrainingAutomation.Update(working, p, DateTimeOffset.Now);
                }
            }
            lifetime.Token.ThrowIfCancellationRequested(); trainingStore.Save(working); data = working; RefreshTraining();
            status.Text = "同步完成。" + working.SyncMessages.GetValueOrDefault(p, "");
        }
        finally { syncing = false; }
    }
    private async Task SyncQoj()
    {
        TrainingWritable();
        if (!OperatingSystem.IsMacOS()) throw new InvalidOperationException("QOJ 原生登录窗口需要在 Mac 上验证。");
        var name = data.Accounts.GetValueOrDefault(JudgePlatform.Qoj, "");
        if (name.Length == 0) throw new InvalidOperationException("请先选择 QOJ 并保存绑定账号。");
        syncing = true;
        try
        {
            var items = await MacIntegration.QojSubmissions(name, lifetime.Token);
            lifetime.Token.ThrowIfCancellationRequested();
            data.MergeSubmissions(items); trainingStore.Save(data); RefreshTraining(); status.Text = "QOJ 授权同步完成（最近 5 页）。";
        }
        finally { syncing = false; }
    }
    private async Task EditProblem(UpsolveItem? old)
    {
        TrainingWritable();
        var title = Input("题目标题", old?.Title); var url = Input("完整题目链接", old?.Url);
        var notes = Input("备注", old?.Notes); notes.AcceptsReturn = true;
        var dialog = new Window { Title = "补题", Width = 530, Height = 430, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var error = Text("");
        dialog.Content = Page(Column(Field("标题", title), Field("题目链接", url), Field("备注", notes), error, ActionButton("保存", () => {
            try {
                TrainingWritable(); var (p, key) = TrainingIdentity.Problem(url.Text ?? "");
                if (string.IsNullOrWhiteSpace(title.Text)) throw new ArgumentException("请填写标题。");
                var item = old ?? new UpsolveItem(); item.Title = title.Text.Trim(); item.Url = TrainingIdentity.SafeUrl(url.Text!);
                item.Platform = p; item.ProblemKey = key; item.Notes = notes.Text ?? "";
                if (old == null) data.Upsolves.Add(item); trainingStore.Save(data); RefreshTraining(); dialog.Close();
            } catch (Exception e) { error.Text = e.Message; }
        }, true)));
        await dialog.ShowDialog(this);
    }
    private async Task EditContest(TrainingContest? old)
    {
        TrainingWritable();
        var title = Input("比赛标题", old?.Title); var url = Input("完整比赛链接", old?.Url);
        var planned = Input("yyyy-MM-dd HH:mm，可留空", old?.VpAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
        var teammates = Input("队友", old?.Teammates); var notes = Input("备注", old?.Notes);
        var dialog = new Window { Title = "VP 计划", Width = 530, Height = 530, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var error = Text("");
        dialog.Content = Page(Column(Field("标题", title), Field("比赛链接", url), Field("计划时间（本机时区）", planned), Field("队友", teammates), Field("备注", notes), error, ActionButton("保存", () => {
            try {
                TrainingWritable(); if (string.IsNullOrWhiteSpace(title.Text)) throw new ArgumentException("请填写标题。");
                var safe = TrainingIdentity.SafeUrl(url.Text ?? "");
                DateTimeOffset? at = string.IsNullOrWhiteSpace(planned.Text) ? null : new DateTimeOffset(DateTime.ParseExact(planned.Text, "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture));
                var item = old ?? new TrainingContest { Custom = true }; item.Title = title.Text.Trim(); item.Url = safe;
                item.Platform = TrainingIdentity.ContestPlatform(safe); item.WantVp = true; item.VpAt = at;
                item.Teammates = teammates.Text ?? ""; item.Notes = notes.Text ?? "";
                if (old == null) data.Contests.Add(item); trainingStore.Save(data); RefreshTraining(); dialog.Close();
            } catch (Exception e) { error.Text = e.Message; }
        }, true)));
        await dialog.ShowDialog(this);
    }
}
internal static class WrapExtensions
{
    public static WrapPanel WithChildren(this WrapPanel panel, params Control[] controls) { foreach (var c in controls) { c.Margin = new Thickness(0, 0, 8, 8); panel.Children.Add(c); } return panel; }
}
