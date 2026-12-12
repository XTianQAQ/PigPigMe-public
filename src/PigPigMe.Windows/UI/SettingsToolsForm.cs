using PigPigMe.Windows.Training;
using PigPigMe.Windows.Translation;
using PigPigMe.Windows.Updates;

namespace PigPigMe.Windows.UI;

internal enum SettingsToolsPage { General, Accounts, DeepSeek, Updates, Materials }

internal sealed class SettingsToolsForm : PinnableForm
{
    private readonly Panel content = new() { Dock = DockStyle.Fill, TabIndex = 1 };
    private readonly NavigationButton[] tabs;
    private readonly Control?[] pages;
    private readonly Func<Control>[] createPage;
    private readonly ScreenshotHotkeyPanel screenshotHotkey;
    private readonly Func<string> describeRuntime;
    private readonly ReadingTextBox runtimeStatus = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, DetectUrls = false,
        Font = AppTheme.Small, Margin = new Padding(3, 0, 3, 0), AccessibleName = "运行状态详情"
    };
    private int selected = -1;

    internal SettingsToolsForm(Func<Control> accounts, Func<Control> deepSeek, Func<UpdatePanel> updates,
        ScreenshotHotkeyPanel screenshotHotkey, Func<string> describeRuntime, bool hideInFullscreen, Action<bool> setHideInFullscreen,
        Action openMaterials, Action reloadMaterials)
    {
        Text = "设置与工具";
        ClientSize = new Size(740, 620);
        MinimumSize = new Size(650, 540);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        this.screenshotHotkey = screenshotHotkey;
        this.describeRuntime = describeRuntime;

        createPage = [
            () => General(screenshotHotkey, hideInFullscreen, setHideInFullscreen),
            accounts, deepSeek, () => updates(),
            () => Materials(openMaterials, reloadMaterials)
        ];
        pages = new Control?[createPage.Length];
        string[] names = ["通用", "OJ 绑定", "DeepSeek", "更新", "互动素材"];
        tabs = new NavigationButton[names.Length];
        var navigation = new TableLayoutPanel
        {
            Dock = DockStyle.Top, Height = 54, Padding = new Padding(12, 3, 12, 5),
            ColumnCount = tabs.Length, RowCount = 1, TabIndex = 0, AccessibleRole = AccessibleRole.PageTabList
        };
        navigation.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (var i = 0; i < tabs.Length; i++)
        {
            var page = (SettingsToolsPage)i;
            var button = new NavigationButton
            {
                Text = names[i], AutoSize = false, Dock = DockStyle.Fill, Margin = new Padding(3, 0, 3, 0),
                MinimumSize = Size.Empty, Font = AppTheme.Body, TabIndex = i
            };
            button.Click += (_, _) => SelectPage(page);
            tabs[i] = button;
            navigation.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / tabs.Length));
            navigation.Controls.Add(button, i, 0);
        }
        var layout = new Panel { Dock = DockStyle.Fill };
        layout.Controls.Add(content);
        layout.Controls.Add(navigation);
        Controls.Add(layout);
        layout.BringToFront();
        AppTheme.Apply(this);
        SelectPage(SettingsToolsPage.General);
        Shown += (_, _) =>
        {
            tabs[selected].Select();
            RefreshRuntimeStatus();
        };
    }

    internal void SelectPage(SettingsToolsPage page)
    {
        var next = (int)page;
        if (selected == next) return;
        if (selected >= 0)
        {
            pages[selected]!.Hide();
            tabs[selected].Selected = false;
        }
        selected = next;
        var control = pages[next];
        if (control == null)
        {
            control = createPage[next]();
            control.Dock = DockStyle.Fill;
            content.Controls.Add(control);
            pages[next] = control;
            AppTheme.Apply(control);
        }
        control.Show();
        control.BringToFront();
        tabs[next].Selected = true;
        RefreshRuntimeStatus();
    }

    internal UpdatePanel? GetUpdatePanel() => pages[(int)SettingsToolsPage.Updates] as UpdatePanel;
    internal bool IsShowingUpdates() => selected == (int)SettingsToolsPage.Updates;
    internal bool TryRecordRegisteredShortcut(Keys shortcut) => screenshotHotkey.TryRecordRegisteredShortcut(shortcut);

    internal void RefreshRuntimeStatus()
    {
        if (selected != (int)SettingsToolsPage.General || !Visible || WindowState == FormWindowState.Minimized ||
            runtimeStatus is { Focused: true, SelectionLength: > 0 }) return;
        runtimeStatus.Text = describeRuntime();
    }

    internal void SetAvailableUpdate(bool available) =>
        tabs[(int)SettingsToolsPage.Updates].Text = available ? "更新 · 有新版" : "更新";

    private Control General(ScreenshotHotkeyPanel shortcut, bool hideInFullscreen, Action<bool> setHideInFullscreen)
    {
        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(18, 16, 18, 12)
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 212));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 152));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var fullscreen = new CheckBox
        {
            Text = "全屏时自动躲起来", Checked = hideInFullscreen, AutoSize = true,
            Margin = new Padding(4, 0, 4, 14), Font = AppTheme.Body
        };
        fullscreen.CheckedChanged += (_, _) => setHideInFullscreen(fullscreen.Checked);
        page.Controls.Add(fullscreen, 0, 0);
        shortcut.Dock = DockStyle.Fill;
        shortcut.Margin = new Padding(4, 0, 4, 12);
        page.Controls.Add(shortcut, 0, 1);
        var card = new AppSurface { Dock = DockStyle.Fill, Margin = new Padding(4, 0, 4, 0), Padding = new Padding(14, 8, 14, 8) };
        var status = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        status.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
        status.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        status.Controls.Add(new Label { Text = "运行状态", Dock = DockStyle.Fill, Font = AppTheme.Section }, 0, 0);
        status.Controls.Add(runtimeStatus, 0, 1);
        card.Controls.Add(status);
        page.Controls.Add(card, 0, 2);
        return page;
    }

    private static Control Materials(Action open, Action reload)
    {
        var page = Body();
        page.Controls.Add(new Label
        {
            Text = "把 GIF、PNG 等图片放进对应的动作文件夹，点击重新加载。\n未设置动作图片时沿用主要待机图。",
            AutoSize = true, Tag = "muted", Font = AppTheme.Body, Margin = new Padding(4, 0, 4, 14)
        });
        page.Controls.Add(Button("打开互动素材文件夹", open));
        page.Controls.Add(Button("重新加载互动素材", reload));
        return page;
    }

    private static FlowLayoutPanel Body() => new()
    {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(18, 20, 18, 16)
    };

    private static AppButton Button(string label, Action click)
    {
        var button = new AppButton { Text = label, Margin = new Padding(4, 0, 4, 10) };
        button.Click += (_, _) => click();
        return button;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        if (keyData is (Keys.Control | Keys.Tab) or (Keys.Control | Keys.Shift | Keys.Tab) ||
            tabs[selected].Focused && keyData is Keys.Left or Keys.Right)
        {
            var backwards = keyData.HasFlag(Keys.Shift) || keyData == Keys.Left;
            SelectPage((SettingsToolsPage)((selected + (backwards ? tabs.Length - 1 : 1)) % tabs.Length));
            tabs[selected].Focus();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
