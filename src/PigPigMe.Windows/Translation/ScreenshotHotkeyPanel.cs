namespace PigPigMe.Windows.Translation;

internal sealed class ScreenshotHotkeyPanel : UserControl
{
    private const string Hint = "按下 Ctrl、Shift 或 Alt，再按一个字母、数字或功能键。";
    private readonly ShortcutField field = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, ShortcutsEnabled = false,
        AccessibleName = "截图翻译快捷键", AccessibleDescription = Hint
    };
    private readonly Label status = new()
    {
        Dock = DockStyle.Fill, Font = AppTheme.Small, TextAlign = ContentAlignment.MiddleLeft
    };
    private Keys candidate;
    private Keys savedShortcut;
    private bool available;

    internal ScreenshotHotkeyPanel(Keys current, bool available, Func<Keys, string?> trySave)
    {
        Font = AppTheme.Body;
        savedShortcut = current;
        this.available = available;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "截图翻译快捷键", Font = AppTheme.Section, Dock = DockStyle.Fill }, 0, 0);
        var surface = new AppSurface { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(10, 8, 10, 6) };
        surface.Controls.Add(field);
        layout.Controls.Add(surface, 0, 1);
        layout.Controls.Add(status, 0, 2);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false
        };
        var restore = new AppButton { Text = "恢复默认", Quiet = true, TabIndex = 0 };
        var cancel = new AppButton { Text = "取消", Quiet = true, TabIndex = 1 };
        var save = new AppButton { Text = "保存", Primary = true, TabIndex = 2 };
        buttons.Controls.AddRange([save, cancel, restore]);
        layout.Controls.Add(buttons, 0, 3);
        var card = new AppSurface { Dock = DockStyle.Fill, Padding = new Padding(14, 12, 14, 12) };
        card.Controls.Add(layout);
        Controls.Add(card);
        AppTheme.Apply(this);

        field.ShortcutPressed += RecordShortcut;
        field.SaveRequested += Save;
        field.CancelRequested += ResetCandidate;
        restore.Click += (_, _) => SetCandidate(TranslationHotkeys.DefaultScreenshot);
        cancel.Click += (_, _) => ResetCandidate();
        save.Click += (_, _) => Save();
        ResetCandidate();

        void Save()
        {
            var error = trySave(candidate);
            if (error != null)
            {
                ShowStatus(error, AppTheme.Error);
                return;
            }
            savedShortcut = candidate;
            this.available = true;
            ShowStatus("快捷键已保存。", AppTheme.Muted);
        }
    }

    private void ResetCandidate()
    {
        SetCandidate(savedShortcut);
        if (!available) ShowStatus("当前快捷键不可用。请按下新的组合键。", AppTheme.Warning);
    }

    internal bool TryRecordRegisteredShortcut(Keys shortcut)
    {
        if (!field.Focused) return false;
        RecordShortcut(shortcut);
        return true;
    }

    private void RecordShortcut(Keys shortcut)
    {
        if (TranslationHotkeys.IsSupported(shortcut)) SetCandidate(shortcut);
        else ShowStatus("这个组合键不受支持，请换一组。", AppTheme.Warning);
    }

    private void SetCandidate(Keys shortcut)
    {
        candidate = shortcut;
        field.Text = TranslationHotkeys.Display(candidate);
        field.SelectionStart = field.TextLength;
        ShowStatus(Hint, AppTheme.Muted);
    }

    private void ShowStatus(string message, Color color)
    {
        status.Text = message;
        status.ForeColor = color;
    }

    private sealed class ShortcutField : TextBox
    {
        public event Action<Keys>? ShortcutPressed;
        public event Action? SaveRequested;
        public event Action? CancelRequested;

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            var key = keyData & Keys.KeyCode;
            var modifiers = keyData & Keys.Modifiers;
            if (keyData == Keys.Enter) { SaveRequested?.Invoke(); return true; }
            if (keyData == Keys.Escape) { CancelRequested?.Invoke(); return true; }
            if (modifiers == Keys.None || key is Keys.Tab or Keys.Escape ||
                keyData == (Keys.Alt | Keys.F4))
                return base.ProcessCmdKey(ref message, keyData);

            if (key is not (Keys.ControlKey or Keys.ShiftKey or Keys.Menu)) ShortcutPressed?.Invoke(keyData);
            return true;
        }
    }
}
