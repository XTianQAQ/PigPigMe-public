using System.Diagnostics;
using PigPigMe.Core;
using PigPigMe.Windows.Translation;

namespace PigPigMe.Windows.Training;

internal sealed class TrainingForm : PinnableForm
{
    private const int AccountsPage = 3;
    private readonly Panel accountHome = new() { Dock = DockStyle.Fill };
    private readonly AppScrollPanel accountEditor = new() { Padding = new Padding(0, 8, 0, 0), AccessibleName = "账号与同步", Dock = DockStyle.Fill };
    internal event Action? AccountsRequested;
    private const int SubmissionPageSize = 100;
    private static readonly TimeSpan BeijingOffset = TimeSpan.FromHours(8);
    private readonly TrainingStore store;
    private readonly TrainingData data;
    private readonly TrainingClient client = new();
    private QojBrowserForm? qojBrowser;
    private readonly Label qojBinding = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = AppTheme.Small, Tag = "muted" };
    private readonly CancellationTokenSource lifetime = new();
    private readonly System.Windows.Forms.Timer refreshTimer = new() { Interval = 15 * 60 * 1000 };
    private readonly System.Windows.Forms.Timer dayTimer = new() { Interval = 30 * 1000 };
    private readonly System.Windows.Forms.Timer searchTimer = new() { Interval = 180 };
    private readonly HashSet<int> pendingFilters = [];
    private string searchQuery = "";
    private readonly TrainingTabs tabs = new() { Dock = DockStyle.Fill };
    private readonly TrainingGrid contests = Grid("比赛列表"), upsolves = Grid("补题清单"), submissions = Grid("提交记录");
    private readonly SubmissionHeatmap submissionHeatmap = new() { Dock = DockStyle.Fill };
    private readonly Label submissionSummary = new() { Size = new Size(370, 40), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private readonly AppButton allSubmissionDates = new() { Text = "全部日期" };
    private readonly AppButton previousSubmissions = new() { Text = "上一页", AccessibleName = "提交明细上一页" };
    private readonly AppButton nextSubmissions = new() { Text = "下一页", AccessibleName = "提交明细下一页" };
    private ILookup<DateOnly, JudgeSubmission> submissionsByDay = Array.Empty<JudgeSubmission>().ToLookup(SubmissionDate);
    private DateOnly submissionDay;
    private JudgeSubmission[] submissionResults = [];
    private DateOnly? displayedSubmissionDate;
    private int submissionPage;
    private readonly TextBox search = new() { Dock = DockStyle.Fill, PlaceholderText = "搜索比赛、题目或队友", AccessibleName = "搜索" };
    private readonly AppSurface searchHost = new() { Size = new Size(268, 40), Padding = new Padding(12, 9, 12, 7), Margin = new Padding(0, 0, 12, 0) };
    private readonly Dictionary<int, FlowLayoutPanel> toolbars = [];
    private readonly CheckBox showDone = new() { Text = "显示已完成", AutoSize = true, Padding = new Padding(0, 7, 0, 0) };
    private readonly Label summary = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label status = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private readonly AppButton sync = new() { Text = "同步", Quiet = true };
    private readonly AppButton more = new() { Text = "更多 ···", Quiet = true };
    private readonly AppButton vpAction = new() { Text = "加入补题清单" };
    private readonly AppButton completeAction = new() { Text = "标为完成" };
    private readonly AppButton undoRemoval = new() { Text = "撤销移除", Enabled = false };
    private PracticeRemoval? lastRemoval;
    private readonly List<ContextMenuStrip> menus = [];
    private readonly Dictionary<JudgePlatform, TextBox> accountBoxes = [];
    private readonly ReadingTextBox syncDetails = new() { ReadOnly = true, ScrollBars = RichTextBoxScrollBars.None, BorderStyle = BorderStyle.None, DetectUrls = false, Dock = DockStyle.Fill, AccessibleName = "各平台同步状态" };
    private readonly List<Control> editControls = [];
    private CancellationTokenSource? request;
    private bool busy, disposed;

    public TrainingForm(TrainingStore store, Point anchor, bool preview = false)
    {
        this.store = store; data = store.Load();
        Text = "猪猪 · 比赛与补题"; AppTheme.Window(this);
        AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(1120, 800); MinimumSize = new Size(940, 660);
        StartPosition = FormStartPosition.Manual; IsPinned = data.Pinned;
        var work = Screen.FromPoint(anchor).WorkingArea;
        Location = new Point(Math.Clamp(anchor.X - Width, work.Left, Math.Max(work.Left, work.Right - Width)),
            Math.Clamp(anchor.Y - Height / 2, work.Top, Math.Max(work.Top, work.Bottom - Height)));
        PinChanged += value => { data.Pinned = value; Save(); };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(24, 12, 24, 8) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var heading = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        heading.RowStyles.Add(new RowStyle(SizeType.Percent, 66)); heading.RowStyles.Add(new RowStyle(SizeType.Percent, 34));
        summary.Tag = "muted"; summary.Font = AppTheme.Small; summary.Margin = Padding.Empty;
        heading.Controls.Add(new Label { Text = "比赛与补题", Font = AppTheme.Heading, Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 0);
        heading.Controls.Add(summary, 0, 1);
        var globalActions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 0), WrapContents = false };
        globalActions.Controls.Add(sync); globalActions.Controls.Add(more);
        header.Controls.Add(heading, 0, 0); header.Controls.Add(globalActions, 1, 0);
        layout.Controls.Add(header, 0, 0); layout.Controls.Add(tabs, 0, 1); layout.Controls.Add(status, 0, 2);
        status.Font = AppTheme.Small; status.Tag = "muted";
        searchHost.Controls.Add(search);
        Controls.Add(layout); layout.BringToFront();
        ContestTab(); UpsolveTab(); SubmissionTab(); AccountTab();
        var extra = new ContextMenuStrip(); menus.Add(extra);
        extra.Items.Add("提交记录", null, (_, _) => OpenPageAfterMenu(2));
        extra.Items.Add("账号与同步", null, (_, _) =>
        {
            if (AccountsRequested is { } open) BeginInvoke(open);
            else OpenPageAfterMenu(AccountsPage);
        });
        AppTheme.Menu(extra);
        more.Click += (_, _) => extra.Show(more, new Point(0, more.Height));
        tabs.SelectionChanged += PlaceFilters; PlaceFilters();
        tabs.AcceptedPlatformsRequested += ShowAcceptedPlatforms;
        AppTheme.Apply(this);
        tabs.RefreshSelection();
        foreach (var grid in new[] { contests, upsolves, submissions }) StyleGrid(grid);
        var submissionScale = submissions.DeviceDpi / 96f;
        submissions.Columns[0].Width = (int)(124 * submissionScale);
        submissions.Columns[2].Width = (int)(92 * submissionScale);
        submissions.ColumnHeadersHeight = (int)(36 * submissionScale);
        submissions.RowTemplate.Height = (int)(48 * submissionScale);
        sync.Click += async (_, _) => { if (busy) request?.Cancel(); else await Synchronize(); };
        search.TextChanged += (_, _) =>
        {
            searchTimer.Stop();
            searchQuery = search.Text.Trim();
            pendingFilters.UnionWith([0, 1, 2]);
            searchTimer.Start();
        };
        searchTimer.Tick += (_, _) => RefreshSearchResults();
        showDone.CheckedChanged += (_, _) => { pendingFilters.Add(1); RefreshSearchResults(); };
        refreshTimer.Tick += async (_, _) => { if (Visible && WindowState != FormWindowState.Minimized) await Synchronize(); };
        dayTimer.Tick += (_, _) => RefreshSubmissionDay();
        Shown += async (_, _) =>
        {
            dayTimer.Start();
            if (preview) return;
            refreshTimer.Start();
            if (Environment.GetCommandLineArgs().Contains("--qoj-login")) await AuthorizeQoj();
            else await Synchronize();
        };
        RenderLists();
    }

    internal void MoveAccountEditor(Panel? host)
    {
        var destination = host ?? accountHome;
        if (accountEditor.Parent == destination) return;
        destination.Controls.Add(accountEditor);
        accountEditor.BringToFront();
    }

    private static TrainingGrid Grid(string name) => new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false, MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BorderStyle = BorderStyle.None,
        AccessibleName = name, ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText
    };

    private void OpenPageAfterMenu(int page)
    {
        // Let WinForms dismiss the dropdown and restore focus before changing pages.
        BeginInvoke(() =>
        {
            if (!disposed && tabs.SelectedIndex != page) tabs.SelectedIndex = page;
        });
    }

    private static void StyleGrid(DataGridView grid)
    {
        var scale = grid.DeviceDpi / 96f;
        grid.EnableHeadersVisualStyles = false; grid.BackgroundColor = AppTheme.Surface;
        grid.GridColor = AppTheme.Border; grid.ColumnHeadersHeight = (int)(44 * scale); grid.RowTemplate.Height = (int)(72 * scale);
        grid.CellBorderStyle = DataGridViewCellBorderStyle.None; grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = AppTheme.Surface, ForeColor = AppTheme.Dim, SelectionBackColor = AppTheme.Surface, Font = AppTheme.Small, Padding = new Padding(16, 0, 0, 0) };
        grid.DefaultCellStyle = new DataGridViewCellStyle { BackColor = AppTheme.Surface, ForeColor = AppTheme.Text,
            SelectionBackColor = AppTheme.Selected, SelectionForeColor = AppTheme.Text, Padding = new Padding(16, 0, 12, 0) };
        foreach (DataGridViewColumn column in grid.Columns)
        {
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
            if (column.HeaderText is "状态" or "结果") { column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; column.Width = (int)(120 * scale); }
            if (column.HeaderText.Contains("时间")) { column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None; column.Width = (int)(174 * scale); }
        }
    }
    private static void Columns(DataGridView grid, params (string Title, int Weight)[] columns)
    { foreach (var (title, weight) in columns) grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = title, FillWeight = weight }); }
    private FlowLayoutPanel Tab(string title, TrainingGrid grid, Control? overview = null, Control? footerActions = null)
    {
        var page = new Panel { Padding = new Padding(0, overview == null ? 8 : 4, 0, 0), AccessibleName = title }; tabs.AddPage(title, page);
        var tools = new TableLayoutPanel { Dock = DockStyle.Top, Height = overview == null ? 60 : 50, ColumnCount = 2 };
        tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); tools.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false }; toolbar.Tag = actions;
        tools.Controls.Add(toolbar, 0, 0); tools.Controls.Add(actions, 1, 0);
        toolbars[toolbars.Count] = toolbar;
        var list = new Panel { Dock = DockStyle.Fill }; list.Controls.Add(GridCard(grid));
        if (overview != null)
        {
            list.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8 });
            list.Controls.Add(overview);
        }
        var footer = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 52), ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 8, 0, 8)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(new Label { Text = title == "补题清单" ? "右侧直接操作 · 后置顶的排在前面" : "双击打开 · 右键查看更多操作", AutoEllipsis = true, Dock = DockStyle.Fill, Tag = "muted", Font = AppTheme.Small, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        var action = footerActions ?? (title == "比赛" ? vpAction : title == "补题清单" ? completeAction : null);
        if (action != null) footer.Controls.Add(action, 1, 0);
        page.Controls.Add(list); page.Controls.Add(footer); page.Controls.Add(tools); return toolbar;
    }
    private static AppSurface GridCard(TrainingGrid grid)
    {
        var card = new AppSurface { Dock = DockStyle.Fill, Padding = new Padding(4) };
        card.Controls.Add(grid.View); card.Controls.Add(grid.ScrollBar);
        return card;
    }
    private void PlaceFilters()
    {
        RefreshSearchResults();
        var show = toolbars.TryGetValue(tabs.SelectedIndex, out var bar);
        searchHost.Visible = show;
        if (!show) return;
        bar!.Controls.Add(searchHost); bar.Controls.SetChildIndex(searchHost, 0);
        search.PlaceholderText = tabs.SelectedIndex == 2 ? "搜索题目、平台或判题结果" : "搜索比赛、题目或队友";
        status.Text = tabs.SelectedIndex switch { 0 => "近期赛程 · 北京时间 UTC+8", 1 => "待 VP 与补题统一收纳 · 本地保存", _ => "北京时间 UTC+8 · 统计基于当前账号已同步的记录 · 同日同平台同题只计一次通过" };
    }
    private Button ActionButton(FlowLayoutPanel toolbar, string text, Action action, bool edits = true)
    {
        var button = new AppButton { Text = "+ " + text, Primary = true }; ((FlowLayoutPanel)toolbar.Tag!).Controls.Add(button);
        button.Click += (_, _) => { try { action(); } catch (Exception e) { ShowError(e); } };
        if (edits) editControls.Add(button); return button;
    }
    private void ContestTab()
    {
        Columns(contests, ("比赛", 360), ("开始时间", 145), ("状态", 100));
        var bar = Tab("比赛", contests);
        ActionButton(bar, "添加比赛", () => EditContest(null));
        editControls.Add(vpAction);
        vpAction.Click += (_, _) => { try { UpdateVp(); } catch (Exception e) { ShowError(e); } };
        var menu = RowMenu(contests);
        MenuAction(menu, "打开比赛", () => Open(Selected<TrainingContest>(contests)?.Url), false);
        MenuAction(menu, "编辑计划", () => { if (Selected<TrainingContest>(contests) is { } c) EditContest(c); });
        var import = MenuAction(menu, "题目加入补题", () => { });
        import.Click += async (_, _) => await ImportProblems();
        var remove = MenuAction(menu, "移除比赛", () => RemoveContest());
        menu.Opening += (_, _) =>
        {
            var c = Selected<TrainingContest>(contests);
            remove.Visible = c?.Custom == true;
            import.Enabled = !busy && c != null && (c.Start == null || c.Start <= DateTimeOffset.UtcNow);
        };
        contests.SelectionChanged += (_, _) => UpdateActionLabels();
        contests.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Open(Selected<TrainingContest>(contests)?.Url); };
    }
    private ContextMenuStrip RowMenu(DataGridView grid)
    {
        var menu = new ContextMenuStrip(); menus.Add(menu); grid.ContextMenuStrip = menu;
        grid.CellMouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            if (e.RowIndex < 0) { grid.ClearSelection(); grid.CurrentCell = null; return; }
            grid.CurrentCell = grid.Rows[e.RowIndex].Cells[Math.Max(0, e.ColumnIndex)];
            grid.Rows[e.RowIndex].Selected = true;
        };
        menu.Opening += (_, e) =>
        {
            e.Cancel = grid.CurrentRow == null;
            foreach (ToolStripItem item in menu.Items)
                if (item.Tag is bool edits) item.Enabled = !edits || !busy;
        };
        AppTheme.Menu(menu);
        return menu;
    }
    private ToolStripItem MenuAction(ContextMenuStrip menu, string text, Action action, bool edits = true)
    {
        var item = menu.Items.Add(text); item.Tag = edits;
        item.Click += (_, _) => { if (edits && busy) return; try { action(); } catch (Exception e) { ShowError(e); } };
        return item;
    }
    private void UpdateVp()
    {
        if (busy || Selected<TrainingContest>(contests) is not { } c) return;
        if (c.WantVp && data.IsCurrent(c)) { if (c.VpDone) showDone.Checked = true; }
        else { c.WantVp = true; c.VpDone = false; c.AutomaticVpFor = ""; Changed(); }
        tabs.SelectedIndex = 1; SelectPractice(c.Id);
    }
    private void ToggleComplete()
    {
        if (busy) return;
        if (Selected<TrainingContest>(upsolves) is { } c) c.VpDone = !c.VpDone;
        else if (Selected<UpsolveItem>(upsolves) is { } p)
        { p.State = p.State == PracticeState.Done ? PracticeState.Pending : PracticeState.Done; p.AcceptedAt = null; p.AcceptedBy = ""; }
        else return;
        Changed();
    }
    private void UpdateActionLabels()
    {
        var c = Selected<TrainingContest>(contests); var p = Selected<UpsolveItem>(upsolves); var planned = Selected<TrainingContest>(upsolves);
        vpAction.Text = c is { WantVp: true } && data.IsCurrent(c) ? "查看补题清单" : "加入补题清单";
        vpAction.Enabled = !busy && c != null;
        vpAction.Visible = c != null;
        completeAction.Text = planned != null ? planned.VpDone ? "撤销完成" : "完成 VP" : p?.State == PracticeState.Done ? "撤销完成" : "标为完成";
        completeAction.Enabled = !busy && (p != null || planned != null);
        completeAction.Visible = p != null || planned != null;
        undoRemoval.Enabled = !busy && lastRemoval != null;
    }
    private void RemoveContest(TrainingContest? contest = null)
    {
        var c = contest ?? Selected<TrainingContest>(contests); if (busy || c == null) return;
        RemovePracticeEntry(c);
    }
    private void RemovePracticeEntry(object entry)
    {
        if (busy) return;
        if (PracticeRemoval.Remove(data, entry, Save) is not { } removal) return;
        lastRemoval = removal;
        // Remove the affected native row, retaining the other cells and leaving
        // the unrelated submission history entirely untouched.
        upsolves.RemoveEntry(entry, EntryId);
        if (entry is TrainingContest contest)
        {
            if (contest.Custom) contests.RemoveEntry(entry, EntryId);
            else contests.Invalidate();
            UpdateListHint(contests);
        }
        UpdateSummary(); UpdateListHint(upsolves); UpdateActionLabels();
        status.Text = "已移除。可在补题清单点击“撤销移除”。";
    }
    private void UndoPracticeRemoval()
    {
        if (busy || lastRemoval is not { } removal) return;
        if (!removal.Restore())
        {
            status.Text = "当前清单已有同一条目，或原比赛已移除，无法撤销。";
            return;
        }

        lastRemoval = null;
        if (removal.Entry is TrainingContest) RenderContests(true);
        RenderPractice(true);
        UpdateSummary();
        UpdateActionLabels();
        status.Text = "已撤销移除。";
    }
    private void SelectPractice(string id)
    { foreach (DataGridViewRow row in upsolves.Rows) if ((row.Tag as TrainingContest)?.Id == id) { upsolves.CurrentCell = row.Cells[0]; break; } }
    private void UpsolveTab()
    {
        Columns(upsolves, ("状态", 90), ("内容", 500));
        upsolves.AddRowAction("open", "操作", 48); upsolves.AddRowAction("edit", "", 48);
        upsolves.AddRowAction("pin", "", 48); upsolves.AddRowAction("remove", "", 48);
        upsolves.RowActionEnabled = (_, action) => !busy || action == "open";
        upsolves.RowActionRequested += (entry, action) =>
        {
            try
            {
                if (action == "open") Open(entry is TrainingContest c ? c.Url : ((UpsolveItem)entry).Url);
                else if (action == "edit") { if (entry is TrainingContest c) EditContest(c); else EditProblem((UpsolveItem)entry); }
                else if (action == "pin")
                {
                    if (entry is TrainingContest c) data.TogglePin(c); else data.TogglePin((UpsolveItem)entry);
                    Changed(EntryPin(entry) == 0);
                }
                else if (action == "remove")
                    RemovePracticeEntry(entry);
            }
            catch (Exception error) { ShowError(error); }
        };
        var bar = Tab("补题清单", upsolves);
        var add = ActionButton(bar, "添加", () => { });
        var addMenu = new ContextMenuStrip(); menus.Add(addMenu);
        addMenu.Items.Add("待 VP 比赛", null, (_, _) => EditContest(null));
        addMenu.Items.Add("补题题目", null, (_, _) => EditProblem(null)); AppTheme.Menu(addMenu);
        add.Click += (_, _) => addMenu.Show(add, new Point(0, add.Height));
        ((FlowLayoutPanel)bar.Tag!).Controls.Add(undoRemoval);
        undoRemoval.Click += (_, _) => { try { UndoPracticeRemoval(); } catch (Exception e) { ShowError(e); } };
        editControls.Add(completeAction);
        completeAction.Click += (_, _) => { try { ToggleComplete(); } catch (Exception e) { ShowError(e); } };
        bar.Controls.Add(showDone);
        upsolves.SelectionChanged += (_, _) => UpdateActionLabels();
        upsolves.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0 && !upsolves.IsActionColumn(e.ColumnIndex)) Open(Selected<UpsolveItem>(upsolves)?.Url ?? Selected<TrainingContest>(upsolves)?.Url); };
    }
    private void SubmissionTab()
    {
        submissions.UseSystemScrollSteps = true;
        var overview = new AppSurface
        {
            Dock = DockStyle.Top, Padding = new Padding(16, 4, 16, 4),
            DrawBorder = false, SurfaceColor = SubmissionHeatmap.PanelColor
        };
        overview.Controls.Add(submissionHeatmap);
        void FitOverview()
        {
            var height = submissionHeatmap.PreferredHeight(overview.DisplayRectangle.Width) + overview.Padding.Vertical;
            if (overview.Height != height) overview.Height = height;
        }
        overview.SizeChanged += (_, _) => FitOverview();
        submissionHeatmap.DpiChangedAfterParent += (_, _) => FitOverview();
        FitOverview();
        submissionHeatmap.DateChanged += () => RenderSubmissions(false);
        Columns(submissions, ("时间", 135), ("题目", 300), ("结果", 100));
        var paging = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        paging.Controls.Add(previousSubmissions); paging.Controls.Add(nextSubmissions);
        previousSubmissions.Click += (_, _) => { submissionPage--; RenderSubmissionPage(false); };
        nextSubmissions.Click += (_, _) => { submissionPage++; RenderSubmissionPage(false); };
        var toolbar = Tab("提交墙", submissions, overview, paging);
        toolbar.Controls.Add(submissionSummary);
        ((FlowLayoutPanel)toolbar.Tag!).Controls.Add(allSubmissionDates);
        allSubmissionDates.Click += (_, _) => submissionHeatmap.SelectDate(null);
        var menu = RowMenu(submissions);
        MenuAction(menu, "加入补题清单", () =>
        {
            if (Selected<JudgeSubmission>(submissions) is not { } s) return;
            if (data.Upsolves.Any(p => p.Platform == s.Platform && p.ProblemKey == s.ProblemKey && data.IsCurrent(p))) { status.Text = "该题已在清单中。"; return; }
            data.Upsolves.Add(new UpsolveItem { Platform = s.Platform, ProblemKey = s.ProblemKey, Title = s.Title, Url = s.Url }); data.ApplyAccepted(); Changed();
        });
        MenuAction(menu, "打开题目", () => Open(Selected<JudgeSubmission>(submissions)?.Url), false);
        submissions.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Open(Selected<JudgeSubmission>(submissions)?.Url); };
    }
    private void AccountTab()
    {
        tabs.AddPage("账号与同步", accountHome, false);
        var openSettings = new AppButton { Text = "打开 OJ 绑定", Dock = DockStyle.Top };
        openSettings.Click += (_, _) => AccountsRequested?.Invoke();
        accountHome.Controls.Add(openSettings);
        MoveAccountEditor(null);
        var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var height in new[] { 42, 34, 70 * Enum.GetValues<JudgePlatform>().Length, 52, 32, 30, 180 }) table.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        table.Controls.Add(new Label { Text = "账号与同步", Font = AppTheme.Section, Dock = DockStyle.Fill }, 0, 0);
        table.Controls.Add(new Label { Text = "绑定后统一整理赛程与补题，无需密码。", Dock = DockStyle.Fill, Tag = "muted", Font = AppTheme.Small }, 0, 1);
        var card = new AppSurface { Dock = DockStyle.Fill, Padding = new Padding(16) };
        var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120)); fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var p in Enum.GetValues<JudgePlatform>())
        {
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / Enum.GetValues<JudgePlatform>().Length));
            fields.Controls.Add(new Label { Text = TrainingIdentity.Name(p) + " 账号", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Tag = "muted" }, 0, (int)p);
            var input = new TextBox { Dock = DockStyle.Fill, Text = data.Accounts.GetValueOrDefault(p, ""), MaxLength = 250,
                PlaceholderText = p is JudgePlatform.Nowcoder or JudgePlatform.Luogu ? "数字 UID 或个人主页链接" : "用户名或个人主页链接", AccessibleName = TrainingIdentity.Name(p) + " 账号" };
            var surface = new AppSurface { Dock = DockStyle.Fill, Padding = new Padding(12, 12, 12, 8), Margin = new Padding(0, 8, 0, 8) };
            surface.Controls.Add(input); fields.Controls.Add(surface, 1, (int)p); accountBoxes[p] = input; editControls.Add(input);
        }
        card.Controls.Add(fields); table.Controls.Add(card, 0, 2);
        var saveBar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        var save = new AppButton { Text = "保存并同步", Primary = true }; saveBar.Controls.Add(save); table.Controls.Add(saveBar, 0, 3); editControls.Add(save);
        var qojLogin = new AppButton { Text = "QOJ 登录授权" };
        saveBar.Controls.Add(qojLogin); editControls.Add(qojLogin);
        qojLogin.Click += async (_, _) => await AuthorizeQoj();
        save.Click += async (_, _) =>
        {
            try
            {
                var accounts = accountBoxes.ToDictionary(k => k.Key, k => TrainingIdentity.Account(k.Key, k.Value.Text));
                foreach (var p in accounts.Keys)
                    if (!accounts[p].Equals(data.Accounts.GetValueOrDefault(p, ""), StringComparison.OrdinalIgnoreCase))
                    {
                        data.SubmissionSyncAt.Remove(p); data.Coverage.Remove(p);
                        if (p == JudgePlatform.Nowcoder) data.NowcoderTrackerSyncAt = null;
                        if (p == JudgePlatform.Luogu) data.LuoguPassedProblems = null;
                    }
                data.Accounts = accounts;
                accountBoxes[JudgePlatform.Qoj].Text = accounts[JudgePlatform.Qoj];
                Changed(); await Synchronize();
            }
            catch (Exception e) { ShowError(e, accountEditor.FindForm()); }
        };
        table.Controls.Add(qojBinding, 0, 4);
        table.Controls.Add(new Label { Text = "同步详情", Dock = DockStyle.Fill, Tag = "muted", Font = AppTheme.Small }, 0, 5);
        var details = new AppSurface { Dock = DockStyle.Fill, Padding = new Padding(16) }; syncDetails.Font = AppTheme.Small;
        syncDetails.ContentsResized += (_, e) =>
        {
            var height = Math.Max(180, e.NewRectangle.Height + 36);
            if ((int)table.RowStyles[6].Height != height) table.RowStyles[6].Height = height;
        };
        details.Controls.Add(syncDetails); table.Controls.Add(details, 0, 6); accountEditor.Content.Controls.Add(table);
    }
    private static T? Selected<T>(DataGridView grid) where T : class => grid.CurrentRow?.Tag as T;
    private QojBrowserForm QojBrowser(string account)
    {
        if (qojBrowser == null || qojBrowser.IsDisposed || qojBrowser.Account != account)
        {
            qojBrowser?.Dispose();
            qojBrowser = new QojBrowserForm(Path.GetDirectoryName(store.Pathname)!, account) { IsPinned = IsPinned };
        }
        return qojBrowser;
    }
    private async Task AuthorizeQoj()
    {
        if (busy || disposed) return;
        var authorized = false;
        Busy(true);
        try
        {
            var account = TrainingIdentity.Account(JudgePlatform.Qoj, accountBoxes[JudgePlatform.Qoj].Text);
            if (account.Length == 0) throw new ArgumentException("请先填写 QOJ 用户名。");
            if (QojBrowser(account).ShowDialog(accountEditor.FindForm() ?? this) == DialogResult.OK)
            {
                if (data.Accounts.GetValueOrDefault(JudgePlatform.Qoj) != account)
                { data.Coverage.Remove(JudgePlatform.Qoj); data.SubmissionSyncAt.Remove(JudgePlatform.Qoj); }
                data.Accounts[JudgePlatform.Qoj] = account;
                accountBoxes[JudgePlatform.Qoj].Text = account;
                if (accountEditor.Parent == accountHome) tabs.SelectedIndex = AccountsPage;
                Changed(); authorized = true;
            }
        }
        catch (Exception error) { if (!disposed) ShowError(error, accountEditor.FindForm()); }
        finally { if (!disposed) Busy(false); }
        if (authorized && !disposed) await Synchronize();
    }
    private bool Filter(params string[] fields) => searchQuery.Length == 0 ||
        fields.Any(t => t.Contains(searchQuery, StringComparison.OrdinalIgnoreCase));
    private static string Time(DateTimeOffset? time)
    {
        if (time == null) return "时间待定";
        var local = time.Value.ToOffset(BeijingOffset);
        var format = local.Year == DateTimeOffset.UtcNow.ToOffset(BeijingOffset).Year ? "MM-dd ddd\nHH:mm" : "yyyy-MM-dd\nHH:mm";
        return local.ToString(format, System.Globalization.CultureInfo.GetCultureInfo("zh-CN"));
    }
    private static string EntryId(object? entry) => entry switch { TrainingContest c => "c/" + c.Id, UpsolveItem p => "p/" + p.Id, JudgeSubmission s => $"s/{s.Platform}/{s.Account}/{s.Id}", _ => "" };
    private static long EntryPin(object entry) => entry switch { TrainingContest c => c.PinOrder, UpsolveItem p => p.PinOrder, _ => 0 };
    private void RenderLists(bool preservePosition = true)
    {
        var preserveSubmissionPage = preservePosition && !pendingFilters.Contains(2);
        searchTimer.Stop(); pendingFilters.Clear(); searchQuery = search.Text.Trim();
        RenderContests(preservePosition); RenderPractice(preservePosition); RenderSubmissionDays(); RenderSubmissions(preserveSubmissionPage);
        UpdateSummary(); UpdateActionLabels();
        var qojAccount = data.Accounts.GetValueOrDefault(JudgePlatform.Qoj, "");
        qojBinding.Text = qojAccount.Length > 0 ? "QOJ 已绑定：" + qojAccount : "QOJ 尚未绑定账号";
        syncDetails.Text = string.Join(Environment.NewLine + Environment.NewLine, Enum.GetValues<JudgePlatform>().Select(p =>
            TrainingIdentity.Name(p) + "：" + data.SyncMessages.GetValueOrDefault(p, "尚未同步")));
    }
    private void RefreshSearchResults()
    {
        searchTimer.Stop();
        if (disposed || !pendingFilters.Remove(tabs.SelectedIndex)) return;
        // Only create native rows for the visible page; other pages catch up on entry.
        if (tabs.SelectedIndex == 0) RenderContests(false);
        else if (tabs.SelectedIndex == 1) RenderPractice(false);
        else if (tabs.SelectedIndex == 2) RenderSubmissions(false);
        UpdateActionLabels();
    }
    private void RenderContests(bool preservePosition)
    {
        using var contestPosition = contests.RebuildRows(EntryId, preservePosition);
        var now = DateTimeOffset.UtcNow;
        contests.Rows.Clear();
        var upcoming = data.Contests.Where(c => c.Start != null && (c.End ?? c.Start.Value.AddDays(1)) > now).OrderBy(c => c.Start);
        foreach (var c in upcoming.Where(c => Filter(c.Title, c.Teammates, c.Notes)))
        {
            var i = contests.Rows.Add(c.Title, Time(c.Start), c.ScheduleStatus(now)); contests.Rows[i].Tag = c;
            contests.Rows[i].Cells[0].ToolTipText = c.Title + "\n" + c.Url + "\n" + c.Notes;
        }
        SetListHint(contests, "暂无近期比赛", "点击同步更新赛程；待 VP 与待补题都在“补题清单”。");
    }
    private void RenderPractice(bool preservePosition)
    {
        using var practicePosition = upsolves.RebuildRows(EntryId, preservePosition);
        upsolves.Rows.Clear();
        var plans = data.Contests.Where(c => c.WantVp && data.IsCurrent(c));
        var problems = data.Upsolves.Where(data.IsCurrent);
        var entries = plans.Where(c => (showDone.Checked || !c.VpDone) && Filter(c.Title, c.Teammates, c.Notes)).Cast<object>()
            .Concat(problems.Where(p => (showDone.Checked || p.State != PracticeState.Done) && Filter(p.Title, p.ProblemKey, p.Contest, p.Notes)))
            .OrderByDescending(EntryPin)
            .ThenBy(e => e is TrainingContest c ? c.VpDone : ((UpsolveItem)e).State == PracticeState.Done)
            .ThenBy(e => e is TrainingContest c ? c.VpAt ?? DateTimeOffset.MaxValue : DateTimeOffset.MaxValue)
            .ThenByDescending(e => e is TrainingContest c ? c.Start ?? DateTimeOffset.MinValue :
                data.Contests.Find(c => c.Id == ((UpsolveItem)e).SourceContestId)?.Start ?? DateTimeOffset.MaxValue);
        foreach (var entry in entries)
        {
            var i = entry is TrainingContest c ? upsolves.Rows.Add(c.VpDone ? "VP 已完成" : "待 VP", c.Title) :
                upsolves.Rows.Add(((UpsolveItem)entry).State == PracticeState.Done ? "已完成" : "待补", ((UpsolveItem)entry).Title);
            var row = upsolves.Rows[i]; row.Tag = entry;
            row.Cells["action/open"].Value = "打开网页"; row.Cells["action/edit"].Value = "编辑";
            row.Cells["action/pin"].Value = EntryPin(entry) > 0 ? "取消置顶" : "置顶"; row.Cells["action/remove"].Value = "移除";
            foreach (DataGridViewCell action in row.Cells)
                if (upsolves.IsActionColumn(action.ColumnIndex)) action.ToolTipText = action.Value?.ToString() ?? "";
            row.Cells[1].ToolTipText = entry is TrainingContest plan ? plan.Title + "\n" + plan.Url + "\n" + plan.Teammates + "\n" + plan.Notes :
                ((UpsolveItem)entry).ProblemKey + "\n" + ((UpsolveItem)entry).Url + "\n" + ((UpsolveItem)entry).Notes;
        }
        SetListHint(upsolves, "补题清单已清空", "同步后自动整理未参加的比赛和未 AC 的题；也可以点击“添加”。");
    }
    private static DateOnly BeijingDate(DateTimeOffset time) => DateOnly.FromDateTime(time.ToOffset(BeijingOffset).DateTime);
    private static DateOnly SubmissionDate(JudgeSubmission submission) => BeijingDate(submission.Time);

    private void RefreshSubmissionDay()
    {
        if (BeijingDate(DateTimeOffset.UtcNow) == submissionDay) return;
        RenderSubmissionDays();
        if (displayedSubmissionDate != submissionHeatmap.SelectedDate) RenderSubmissions(false);
    }

    private void RenderSubmissionDays()
    {
        submissionDay = BeijingDate(DateTimeOffset.UtcNow);
        submissionsByDay = data.Submissions.Where(s => data.Accounts.TryGetValue(s.Platform, out var account) &&
                !string.IsNullOrWhiteSpace(account) && account.Equals(s.Account, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(s => s.Time).ToLookup(SubmissionDate);
        var activity = submissionsByDay.ToDictionary(day => day.Key, day => new SubmissionDay(day.Count(), AcceptedProblems(day).Count()));
        submissionHeatmap.SetDays(submissionDay, activity);
        tabs.SetAcceptedCounts(activity.GetValueOrDefault(submissionDay).AcceptedProblems, AcceptedPlatformCounts().Values.Sum());
    }

    private static IEnumerable<JudgeSubmission> AcceptedProblems(IEnumerable<JudgeSubmission> scope) =>
        scope.Where(s => s.Accepted).DistinctBy(s => (s.Platform, s.ProblemKey.ToUpperInvariant()));

    private Dictionary<JudgePlatform, int> AcceptedPlatformCounts()
    {
        var keys = AcceptedProblems(submissionsByDay.SelectMany(day => day)).Select(s => (s.Platform, Key: s.ProblemKey.ToUpperInvariant()));
        if (data.LuoguPassedProblems is { } snapshot && snapshot.Account.Equals(data.Accounts.GetValueOrDefault(JudgePlatform.Luogu), StringComparison.OrdinalIgnoreCase))
            keys = keys.Concat(snapshot.Problems.Select(problem => (JudgePlatform.Luogu, problem.Key.ToUpperInvariant())));
        return keys.Distinct().GroupBy(key => key.Platform).ToDictionary(group => group.Key, group => group.Count());
    }

    private void ShowAcceptedPlatforms()
    {
        using var dialog = new AcceptedPlatformsDialog(AcceptedPlatformCounts()) { IsPinned = IsPinned };
        dialog.ShowDialog(this);
    }

    private void RenderSubmissions(bool preservePosition)
    {
        pendingFilters.Remove(2);
        var date = submissionHeatmap.SelectedDate;
        allSubmissionDates.Enabled = date.HasValue;
        if (!preservePosition || date != displayedSubmissionDate) submissionPage = 0;
        displayedSubmissionDate = date;
        var scope = date is { } selectedDate ? submissionsByDay[selectedDate] : submissionsByDay.SelectMany(day => day);
        submissionResults = searchQuery.Length == 0 ? scope.ToArray() :
            scope.Where(s => Filter(s.Title, s.ProblemKey, s.Verdict, SubmissionVerdict(s), TrainingIdentity.Name(s.Platform))).ToArray();
        RenderSubmissionPage(preservePosition);
    }

    private void RenderSubmissionPage(bool preservePosition)
    {
        var pageCount = Math.Max(1, (submissionResults.Length + SubmissionPageSize - 1) / SubmissionPageSize);
        submissionPage = Math.Clamp(submissionPage, 0, pageCount - 1);
        using var submissionPosition = submissions.RebuildRows(EntryId, preservePosition);
        submissions.Rows.Clear();
        var offset = submissionPage * SubmissionPageSize;
        foreach (var s in submissionResults.Skip(offset).Take(SubmissionPageSize))
        {
            var i = submissions.Rows.Add(Time(s.Time), s.Title, SubmissionVerdict(s));
            submissions.Rows[i].Tag = s;
            submissions.Rows[i].Cells[1].ToolTipText = $"{s.Title}\n{TrainingIdentity.Name(s.Platform)} · {s.ProblemKey}";
            submissions.Rows[i].Cells[2].ToolTipText = s.Verdict;
        }
        var heading = displayedSubmissionDate is { } day ? $"{day:yyyy-MM-dd} 的提交" : "全部提交";
        submissionSummary.Text = $"{heading}  ·  {submissionResults.Length} 条" + (pageCount > 1 ? $"  ·  第 {submissionPage + 1}/{pageCount} 页" : "");
        previousSubmissions.Parent!.Visible = pageCount > 1;
        previousSubmissions.Enabled = submissionPage > 0;
        nextSubmissions.Enabled = submissionPage + 1 < pageCount;
        var hasDay = displayedSubmissionDate.HasValue;
        SetListHint(submissions, hasDay ? "当天暂无提交" : "还没有提交记录", hasDay ? "在热力图上选择其他日期，或点击“全部日期”。" : "先在“更多 → 账号与同步”绑定账号，再点击同步。");
    }

    private static string SubmissionVerdict(JudgeSubmission submission) => submission.Accepted ? "AC" : submission.Verdict.Trim().ToUpperInvariant() switch
    {
        "WRONG_ANSWER" or "答案错误" => "WA",
        "TIME_LIMIT_EXCEEDED" or "运行超时" or "时间超限" => "TLE",
        "MEMORY_LIMIT_EXCEEDED" or "内存超限" => "MLE",
        "COMPILATION_ERROR" or "编译错误" => "CE",
        "RUNTIME_ERROR" or "运行错误" => "RE",
        "" or "TESTING" or "PENDING" or "JUDGING" => "评测中",
        _ => submission.Verdict
    };
    private void SetListHint(TrainingGrid grid, string emptyTitle, string emptyHint)
    {
        grid.EmptyTitle = searchQuery.Length > 0 ? "没有匹配的内容" : emptyTitle;
        grid.EmptyHint = searchQuery.Length > 0 ? "试试其他关键词，或按 Esc 清空搜索。" : emptyHint;
        UpdateListHint(grid);
    }
    private void UpdateSummary()
    {
        var now = DateTimeOffset.UtcNow;
        var upcoming = data.Contests.Count(c => c.Start != null && (c.End ?? c.Start.Value.AddDays(1)) > now);
        var plans = data.Contests.Count(c => c.WantVp && !c.VpDone && data.IsCurrent(c));
        var problems = data.Upsolves.Count(p => p.State == PracticeState.Pending && data.IsCurrent(p));
        summary.Text = $"{upcoming} 场近期比赛    /    {plans} 场待 VP    /    {problems} 道待补题";
        tabs.SetCounts(upcoming, plans + problems);
    }
    private static void UpdateListHint(TrainingGrid grid)
    {
        grid.AccessibleDescription = grid.Rows.Count == 0 ? grid.EmptyTitle + "。" + grid.EmptyHint : grid.Columns.Contains("action/open") ?
            "右侧按钮可打开、编辑、置顶或移除条目，也可使用键盘操作。" : "双击打开原站，右键查看更多操作。";
        grid.Invalidate();
    }
    private void Save() => store.Save(data);
    private void Changed(bool preservePosition = true) { Save(); RenderLists(preservePosition); }
    private void ShowError(Exception error, Form? owner = null)
    { if (!disposed) { status.Text = error.Message; AppDialog.Show(error.Message, "比赛与补题", owner ?? this); } }
    private void Open(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        try { Process.Start(new ProcessStartInfo(TrainingIdentity.SafeUrl(url)) { UseShellExecute = true }); }
        catch (Exception error) { ShowError(error); }
    }
    private void Busy(bool value)
    {
        busy = value; sync.Text = value ? "停止" : "同步";
        foreach (var control in editControls) control.Enabled = !value;
        upsolves.Invalidate();
        UpdateActionLabels();
    }
    private async Task Synchronize()
    {
        if (busy || disposed) return;
        Busy(true); request?.Dispose(); request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var token = request.Token; var failures = 0;
        try
        {
            foreach (var p in Enum.GetValues<JudgePlatform>())
            {
                token.ThrowIfCancellationRequested(); var messages = new List<string>();
                status.Text = "正在同步 " + TrainingIdentity.Name(p) + "…";
                if (p == JudgePlatform.Luogu)
                {
                    if (data.Accounts.TryGetValue(p, out var uid) && uid.Length > 0)
                    {
                        try
                        {
                            var snapshot = await client.LuoguPassedProblems(uid, token);
                            if (disposed) return;
                            data.LuoguPassedProblems = snapshot;
                            data.ApplyAccepted();
                            messages.Add($"公开通过题目 {snapshot.Problems.Count} 题；提交明细和通过时间需要登录授权");
                        }
                        catch (Exception e) when (e is not OperationCanceledException || !token.IsCancellationRequested)
                        { failures++; messages.Add("过题同步失败：" + e.Message + "（缓存保留）"); }
                    }
                    else messages.Add("尚未绑定账号");
                    if (disposed) return;
                    data.SyncMessages[p] = DateTimeOffset.UtcNow.ToOffset(BeijingOffset).ToString("MM-dd HH:mm") + " · " + string.Join("；", messages);
                    Save(); RenderLists();
                    continue;
                }
                if (p != JudgePlatform.Qoj)
                {
                    try
                    {
                        var list = await client.Contests(p, token);
                        if (disposed) return;
                        data.MergeContests(list.Where(c => c.Start >= DateTimeOffset.UtcNow.AddDays(-120))); messages.Add($"赛程 {list.Count} 场");
                    }
                    catch (Exception e) when (e is not OperationCanceledException || !token.IsCancellationRequested) { failures++; messages.Add("赛程失败：" + e.Message); }
                }
                if (data.Accounts.TryGetValue(p, out var account) && account.Length > 0)
                {
                    if (p == JudgePlatform.Nowcoder)
                    {
                        try
                        {
                            status.Text = "正在同步牛客 Tracker…";
                            var tracker = await client.NowcoderTrackerSubmissions(account, data.NowcoderTrackerSyncAt, token);
                            if (disposed) return;
                            data.MergeSubmissions(tracker.Items);
                            if (tracker.CoveredThrough is { } checkpoint && (data.NowcoderTrackerSyncAt is not { } lastTracker || checkpoint > lastTracker))
                                data.NowcoderTrackerSyncAt = checkpoint;
                            messages.Add($"Tracker {tracker.Items.Count} 条；{tracker.Description}");
                        }
                        catch (Exception e) when (e is not OperationCanceledException || !token.IsCancellationRequested)
                        { failures++; messages.Add("Tracker 同步失败：" + e.Message + "（缓存保留）"); }
                    }
                    try
                    {
                        // Leave space between Codeforces API calls (official limit is one per 2 s).
                        if (p == JudgePlatform.Codeforces) await Task.Delay(2100, token);
                        var covered = data.Coverage.TryGetValue(p, out var coverage) && coverage.Account.Equals(account, StringComparison.OrdinalIgnoreCase);
                        var incremental = covered && (p != JudgePlatform.Nowcoder || coverage!.From == DateTimeOffset.MinValue);
                        var lastSync = incremental && data.SubmissionSyncAt.GetValueOrDefault(p) is var last && last != default ? (DateTimeOffset?)last : null;
                        var batch = p == JudgePlatform.Qoj && QojBrowser(account).HasAuthorization
                            ? await QojBrowser(account).Submissions(lastSync, token)
                            : await client.Submissions(p, account, lastSync, token);
                        if (disposed) return;
                        data.MergeSubmissions(batch.Items);
                        TrainingAutomation.RecordCoverage(data, p, account, batch);
                        if (batch.Items.Count > 0) data.SubmissionSyncAt[p] = batch.Items.Max(s => s.Time);
                        messages.Add($"提交 {batch.Items.Count} 条；{batch.Description}");
                        try { await client.CacheAutomaticProblems(data, p, DateTimeOffset.UtcNow, token, message => { if (!disposed) status.Text = message; }); }
                        catch (Exception e) when (e is not OperationCanceledException || !token.IsCancellationRequested)
                        { failures++; messages.Add("题目整理受限：" + e.Message + "（已读取的缓存保留，下次继续）"); }
                        if (disposed) return;
                        var added = TrainingAutomation.Update(data, p, DateTimeOffset.UtcNow);
                        messages.Add($"自动加入 {added.Contests} 场待 VP、{added.Problems} 道待补题");
                    }
                    catch (Exception e) when (e is not OperationCanceledException || !token.IsCancellationRequested) { failures++; messages.Add("提交失败：" + e.Message + "（缓存保留）"); }
                }
                else messages.Add("尚未绑定账号");
                if (disposed) return;
                data.SyncMessages[p] = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).ToString("MM-dd HH:mm") + " · " + string.Join("；", messages);
                Save(); RenderLists();
            }
            status.Text = failures == 0 ? "同步完成。" : "部分平台未同步，可在“更多 → 账号与同步”查看。";
        }
        catch (OperationCanceledException) { if (!disposed) status.Text = "同步已取消；已读取的数据保留。"; }
        catch (Exception e) { if (!disposed) ShowError(e); }
        finally { if (!disposed) Busy(false); }
    }
    private async Task ImportProblems(TrainingContest? selected = null)
    {
        var contest = selected ?? Selected<TrainingContest>(contests); if (busy || contest == null) return;
        if (contest.Start > DateTimeOffset.UtcNow) { status.Text = "比赛尚未开始，开赛后再导入题目。"; return; }
        Busy(true); request?.Dispose(); request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        try
        {
            status.Text = "正在读取比赛题目…";
            var items = await client.ContestProblems(contest, request.Token);
            if (disposed) return;
            contest.Problems = items.Select(p => new ContestProblem(p.ProblemKey, p.Title, p.Url)).ToList();
            var added = 0;
            foreach (var p in items)
                if (!data.Upsolves.Any(old => old.Platform == p.Platform && old.ProblemKey == p.ProblemKey && data.IsCurrent(old))) { p.SourceContestId = contest.Id; data.Upsolves.Add(p); added++; }
            data.ApplyAccepted(); Changed(); status.Text = $"已添加 {added} 道题；有 AC 记录的题目已标记完成。"; tabs.SelectedIndex = 1;
        }
        catch (OperationCanceledException) { if (!disposed) status.Text = "已取消导入。"; }
        catch (Exception e) { if (!disposed) ShowError(e); }
        finally { if (!disposed) Busy(false); }
    }
    private async void EditContest(TrainingContest? contest)
    {
        using var dialog = new ContestEditor(contest);
        var response = dialog.ShowDialog(this);
        if (response == DialogResult.Retry && dialog.ImportRequested && contest != null) { await ImportProblems(contest); return; }
        if (response != DialogResult.OK) return;
        var result = dialog.Result!;
        if (contest is { WantVp: true } && !result.WantVp)
        {
            try
            {
                var removal = PracticeRemoval.RemoveVp(data, contest, Save, result);
                if (removal == null) return;
                lastRemoval = removal;
                RenderLists();
                status.Text = "已从补题清单移除。可点击“撤销移除”。";
            }
            catch (Exception error) { ShowError(error); }
            return;
        }
        if (contest != null) data.Contests[data.Contests.IndexOf(contest)] = result; else data.Contests.Add(result);
        Changed(); if (result.WantVp) { tabs.SelectedIndex = 1; SelectPractice(result.Id); }
    }
    private async void EditProblem(UpsolveItem? problem)
    {
        using var dialog = new ProblemEditor(problem);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var result = dialog.Result!;
        Busy(true); request?.Dispose(); request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        try
        {
            if (result.Platform == JudgePlatform.Nowcoder && result.ProblemKey.StartsWith("contest/", StringComparison.Ordinal))
            {
                status.Text = "正在匹配牛客比赛题号…";
                try { await client.NormalizeProblem(result, request.Token); }
                catch (Exception e) when (e is not OperationCanceledException) { if (!disposed) status.Text = "题目已保留，但暂时无法匹配自动 AC：" + e.Message; }
            }
            if (disposed) return;
            if (data.Upsolves.Any(p => p.Id != result.Id && p.Platform == result.Platform && p.ProblemKey == result.ProblemKey && data.IsCurrent(p))) { status.Text = "该题已在清单中。"; return; }
            if (problem != null) data.Upsolves[data.Upsolves.IndexOf(problem)] = result; else data.Upsolves.Add(result);
            data.ApplyAccepted(); Changed();
        }
        catch (OperationCanceledException) { if (!disposed) status.Text = "添加已取消。"; }
        catch (Exception e) { if (!disposed) ShowError(e); }
        finally { if (!disposed) Busy(false); }
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.F) && searchHost.Visible)
        { search.Focus(); search.SelectAll(); return true; }
        if (keyData == Keys.Escape && searchHost.Visible && search.TextLength > 0)
        { search.Clear(); RefreshSearchResults(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        { disposed = true; searchTimer.Dispose(); dayTimer.Dispose(); refreshTimer.Stop(); refreshTimer.Dispose(); lifetime.Cancel(); request?.Cancel(); qojBrowser?.Dispose(); client.Dispose(); request?.Dispose(); lifetime.Dispose(); foreach (var menu in menus) menu.Dispose(); }
        base.Dispose(disposing);
    }
}
