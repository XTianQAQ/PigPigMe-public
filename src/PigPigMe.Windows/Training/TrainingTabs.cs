using System.Drawing.Drawing2D;

namespace PigPigMe.Windows.Training;

// Panels and ordinary accessible buttons avoid the native TabControl's light border/background.
internal sealed class TrainingTabs : Panel
{
    private const double NavigationGapCm = 1.5;
    private readonly FlowLayoutPanel navigation = new()
    {
        Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(0, 50)
    };
    private readonly Panel content = new() { Dock = DockStyle.Fill };
    private readonly List<(Panel Page, NavigationButton Button)> pages = [];
    private readonly AppButton totalAccepted = new()
    {
        AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(88, 44), Padding = new Padding(8, 4, 8, 4),
        Margin = new Padding(0, 0, 8, 0), Font = AppTheme.Small, AccentText = true, AccessibleDescription = "查看各平台的累计过题数"
    };
    private readonly Label todayAccepted = new() { AutoSize = true, Anchor = AnchorStyles.None, Margin = Padding.Empty, Font = AppTheme.Small };
    private int selected;
    public event Action? SelectionChanged;
    public event Action? AcceptedPlatformsRequested;
    public TrainingTabs()
    {
        totalAccepted.Click += (_, _) => AcceptedPlatformsRequested?.Invoke();
        navigation.Controls.Add(totalAccepted);
        var badge = new AppSurface
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(88, 44),
            Padding = new Padding(8, 4, 8, 4), Margin = Padding.Empty
        };
        var badgeContent = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1, RowCount = 1, Margin = Padding.Empty
        };
        badgeContent.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        badgeContent.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        badgeContent.Controls.Add(todayAccepted);
        badge.Controls.Add(badgeContent);
        navigation.Controls.Add(badge);
        Controls.Add(content);
        Controls.Add(navigation);
    }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => selected;
        set { selected = Math.Clamp(value, 0, Math.Max(0, pages.Count - 1)); RefreshSelection(); SelectionChanged?.Invoke(); }
    }
    public void AddPage(string title, Panel page, bool showInNavigation = true)
    {
        var index = pages.Count;
        var button = new NavigationButton { Text = title, Margin = NavigationMargin(), TabIndex = index };
        button.Click += (_, _) => SelectedIndex = index;
        button.Visible = showInNavigation;
        page.Dock = DockStyle.Fill;
        content.Controls.Add(page);
        navigation.Controls.Add(button);
        navigation.Controls.SetChildIndex(button, index);
        pages.Add((page, button));
        totalAccepted.TabIndex = pages.Count;
        RefreshSelection();
    }
    public void RefreshSelection()
    {
        for (var i = 0; i < pages.Count; i++)
        {
            var (page, button) = pages[i]; page.Visible = i == selected;
            button.Selected = i == selected;
            if (i == selected) page.BringToFront();
        }
    }
    public void SetCounts(int contests, int upsolves)
    {
        if (pages.Count < 2) return;
        pages[0].Button.Text = "比赛  " + contests; pages[1].Button.Text = "补题清单  " + upsolves;
    }
    public void SetAcceptedCounts(int todayProblems, int totalProblems)
    {
        totalAccepted.Text = $"总 AC：{totalProblems} 题  ›";
        todayAccepted.Text = $"今日 AC：{todayProblems} 题";
        todayAccepted.ForeColor = AppTheme.Accent;
    }

    private Padding NavigationMargin() => new(0, 2, (int)Math.Round(DeviceDpi * NavigationGapCm / 2.54), 0);

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        foreach (var (_, button) in pages) button.Margin = NavigationMargin();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is (Keys.Control | Keys.Tab) or (Keys.Control | Keys.Shift | Keys.Tab))
        { SelectedIndex = (selected + (keyData.HasFlag(Keys.Shift) ? pages.Count - 1 : 1)) % pages.Count; return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

internal sealed class NavigationButton : Button
{
    private bool selected, hovered;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            selected = value;
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
        }
    }
    public NavigationButton()
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimumSize = new Size(74, 42);
        Padding = new Padding(12, 4, 12, 4);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(AppTheme.Background);
        var scale = DeviceDpi / 96f;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (Selected || hovered)
        {
            using var shape = AppTheme.Rounded(new RectangleF(1, 1, Width - 2, Height - 2), 8 * scale);
            using var fill = new SolidBrush(Selected ? AppTheme.Selected : AppTheme.Hover);
            e.Graphics.FillPath(fill, shape);
        }
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Selected ? AppTheme.Accent : AppTheme.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        if (Focused && ShowFocusCues)
        {
            using var shape = AppTheme.Rounded(Rectangle.Inflate(ClientRectangle, -3, -3), 6 * scale);
            using var edge = new Pen(AppTheme.Accent, scale);
            e.Graphics.DrawPath(edge, shape);
        }
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override AccessibleObject CreateAccessibilityInstance() => new NavigationAccessibility(this);
    private sealed class NavigationAccessibility(NavigationButton owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.PageTab;
        public override AccessibleStates State => base.State | (owner.Selected ? AccessibleStates.Selected : AccessibleStates.None);
        public override string DefaultAction => "切换页面";
        public override void DoDefaultAction() => owner.PerformClick();
    }
}
