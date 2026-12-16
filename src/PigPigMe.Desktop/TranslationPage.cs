using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PigPigMe.Core;
using PigPigMe.Portable;
namespace PigPigMe.Desktop;
internal sealed partial class WorkspaceWindow
{
    private readonly TextBox sourceText = new() { AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 150, Watermark = "输入或粘贴待翻译文字" };
    private readonly TextBox resultText = new() { AcceptsReturn = true, IsReadOnly = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 240 };
    private readonly TranslationReadingView reading = new();
    private StackPanel resultHeader = null!;
    private Border readingPanel = null!;
    private Button toggleTranslationSource = null!;
    private bool showingTranslationSource;
    private Control inputField = null!;
    private Button toggleInput = null!;
    private static readonly string[] TargetLanguages = [TranslationOptions.DefaultTargetLanguage, "法语", "俄语", "英语"];
    private readonly Button targetLanguage = new();
    private string? selectedTargetLanguage;
    private bool capturingTranslation;
    private Button translate = null!;
    private Control BuildTranslation()
    {
        translate = new Button { Content = "翻译", Classes = { "primary" } };
        translate.Click += async (_, _) =>
        {
            if (translationCancellation != null) { translationCancellation.Cancel(); return; }
            if (capturingTranslation) return;
            await GuardAsync(() => TranslateAsync(new TranslationInput(sourceText.Text ?? "")));
        };
        readingPanel = new Border
        {
            Child = OperatingSystem.IsMacOS() ? null : reading, Padding = new Thickness(18, 14), CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromUInt32(0xFF000000u | ReadingAppearance.Border)),
            IsVisible = false
        };
        toggleTranslationSource = ActionButton("查看原文", () => SetTranslationSourceVisible(!showingTranslationSource));
        toggleTranslationSource.IsVisible = false;
        var label = Text("译文");
        label.VerticalAlignment = VerticalAlignment.Center;
        resultHeader = Row(label, toggleTranslationSource,
            AsyncButton("复制译文", async () => await Clipboard!.SetTextAsync(resultText.Text ?? "")));
        var languages = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        foreach (var language in TargetLanguages)
        {
            var item = new MenuItem { Header = language, ToggleType = MenuItemToggleType.Radio };
            item.Click += (_, _) =>
            {
                selectedTargetLanguage = language;
                UpdateTargetLanguageLabel(language);
            };
            languages.Opening += (_, _) => item.IsChecked = language == CurrentTargetLanguage;
            languages.Items.Add(item);
        }
        targetLanguage.Flyout = languages;
        inputField = Field("原文（自动识别语言）", sourceText);
        if (!OperatingSystem.IsMacOS())
            return WorkspacePage(Column(Row(translate, targetLanguage), inputField, resultHeader, resultText, readingPanel));

        // Keep the native reading pane out of the parent ScrollViewer so it cannot cover the toolbar.
        toggleInput = ActionButton("收起输入", () => ShowInput(!inputField.IsVisible));
        sourceText.MaxHeight = sourceText.MinHeight;
        resultText.MinHeight = 0;
        var controls = Column(Row(translate, targetLanguage, toggleInput), inputField, resultHeader);
        controls.Margin = new Thickness(0, 0, 0, 12);
        DockPanel.SetDock(controls, Dock.Top);
        return new DockPanel { Children = { controls, new Grid { Children = { resultText, readingPanel } } } };
    }

    private void ShowInput(bool visible)
    {
        inputField.IsVisible = visible;
        toggleInput.Content = visible ? "收起输入" : "展开输入";
    }

    private string CurrentTargetLanguage { get; set; } = TranslationOptions.DefaultTargetLanguage;

    private static string SupportedTargetLanguage(string? language)
    {
        var name = language?.Trim();
        if (string.Equals(name, "English", StringComparison.OrdinalIgnoreCase)) return "英语";
        return name != null && TargetLanguages.Contains(name) ? name : TranslationOptions.DefaultTargetLanguage;
    }

    private void UpdateTargetLanguageLabel(string defaultLanguage)
    {
        CurrentTargetLanguage = selectedTargetLanguage ?? SupportedTargetLanguage(defaultLanguage);
        targetLanguage.Content = $"目标语言：{CurrentTargetLanguage}";
    }

    private async Task TranslateAsync(TranslationInput input)
    {
        var options = TranslationSettings.Load(Program.DataFolder);
        UpdateTargetLanguageLabel(options.TargetLanguage);
        options.TargetLanguage = CurrentTargetLanguage;
        var key = MacKeychain.Read(TranslationSettings.Origin(options));
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        translationCancellation = cancel;
        translate.Content = "停止";
        resultText.Text = "";
        reading.Inlines?.Clear();
        if (OperatingSystem.IsMacOS()) readingPanel.Child = null;
        toggleTranslationSource.IsVisible = false;
        SetTranslationSourceVisible(true);
        status.Text = "正在翻译…";
        try
        {
            using var service = new DeepSeekTranslationService();
            var result = await service.TranslateAsync(input, options, key,
                new Progress<string>(part => { if (translationCancellation == cancel) resultText.Text += part; }), cancel.Token);
            resultText.Text = result.Text;
            status.Text = result.Truncated ? "译文因长度限制截断，可分段重试。" : "翻译完成。";
        }
        finally
        {
            translationCancellation = null;
            translate.Content = "翻译";
            if (!lifetime.IsCancellationRequested) ShowReadingTranslation();
        }
    }

    private void ShowReadingTranslation()
    {
        if (string.IsNullOrWhiteSpace(resultText.Text)) return;
        if (OperatingSystem.IsMacOS())
        {
            var spans = ReadableTranslation.ParseForTypesetting(resultText.Text);
            if (spans.Any(span => span.Style.HasFlag(ReadingStyle.Math)))
                readingPanel.Child = new MacMathView(TranslationMathDocument.Build(spans));
            else
            {
                var plain = new TranslationReadingView();
                plain.ShowSpans(spans);
                readingPanel.Child = new ScrollViewer { Content = plain };
            }
            ShowInput(false);
        }
        else reading.ShowSpans(ReadableTranslation.Render(resultText.Text, includeSpans: true).Spans);
        toggleTranslationSource.IsVisible = true;
        SetTranslationSourceVisible(false);
        if (!OperatingSystem.IsMacOS()) Dispatcher.UIThread.Post(ScrollToTranslationResult, DispatcherPriority.Loaded);
    }

    private void ScrollToTranslationResult()
    {
        if (lifetime.IsCancellationRequested || !IsVisible || showingTranslationSource ||
            resultHeader.FindAncestorOfType<ScrollViewer>() is not { Content: Visual content } scroll ||
            resultHeader.TranslatePoint(default, content) is not { } position)
            return;

        scroll.Offset = scroll.Offset.WithY(position.Y);
    }

    private void SetTranslationSourceVisible(bool visible)
    {
        showingTranslationSource = visible;
        resultText.IsVisible = visible;
        readingPanel.IsVisible = !visible;
        toggleTranslationSource.Content = visible ? "阅读排版" : "查看原文";
    }

    internal Task StartScreenshotTranslation() => GuardAsync(CaptureTranslationScreenshot);

    private async Task CaptureTranslationScreenshot()
    {
        if (capturingTranslation || translationCancellation != null) return;
        var token = lifetime.Token;
        bool restoreWorkspace = false;
        bool petHiddenForCapture = false;
        capturingTranslation = true;
        byte[]? captured;
        try
        {
            MacScreenCapture.EnsureAccess();
            restoreWorkspace = IsVisible && WindowState != WindowState.Minimized && MacWindow.IsOnActiveSpace(this);
            if (restoreWorkspace) Hide();
            pet.SetCaptureVisibility(true);
            petHiddenForCapture = true;
            await Task.Delay(120, token);
            captured = await MacScreenCapture.SelectRegionAsync(token);
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            ShowScreenshotTranslationResult();
            throw;
        }
        finally
        {
            capturingTranslation = false;
            if (petHiddenForCapture) pet.SetCaptureVisibility(false);
            if (restoreWorkspace && !token.IsCancellationRequested && !IsVisible)
                MacWindow.ShowWithoutActivation(this);
        }

        token.ThrowIfCancellationRequested();
        if (captured == null) return;

        ShowScreenshotTranslationResult();
        await TranslateAsync(new TranslationInput("", captured));
    }

    private void ShowScreenshotTranslationResult()
    {
        MacWindow.ConfigureSpaces(this, allSpaces: false);
        SelectPage(2);
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
    }

    private Control BuildScreenshotHotkeySettings()
    {
        var toggle = new CheckBox { Content = "启用全局截图翻译快捷键", IsChecked = pet.ScreenshotHotkeyEnabled };
        var description = Text(pet.ScreenshotHotkeyStatus, true);
        var change = new Button { Content = $"更改快捷键（{pet.CaptureShortcut.Label}）" };
        toggle.IsCheckedChanged += (_, _) => Guard(() =>
        {
            pet.SetScreenshotHotkey(toggle.IsChecked == true);
            description.Text = pet.ScreenshotHotkeyStatus;
        });
        change.Click += async (_, _) =>
        {
            pet.SuspendScreenshotHotkey();
            try
            {
                var shortcut = await RecordScreenshotShortcut();
                if (shortcut != null) pet.ChangeScreenshotShortcut(shortcut);
                change.Content = $"更改快捷键（{pet.CaptureShortcut.Label}）";
                pet.RestoreScreenshotHotkey();
                description.Text = pet.ScreenshotHotkeyStatus;
            }
            catch (Exception error)
            {
                pet.RestoreScreenshotHotkey();
                description.Text = $"{error.Message} {pet.ScreenshotHotkeyStatus}";
            }
        };
        Opened += (_, _) => description.Text = pet.ScreenshotHotkeyStatus;
        return Column(Row(toggle, change), description);
    }

    private Task<ScreenshotShortcut?> RecordScreenshotShortcut()
    {
        var dialog = new Window
        {
            Title = "更改截图翻译快捷键", Width = 480, SizeToContent = SizeToContent.Height,
            CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        ScreenshotShortcut? pending = null;
        var preview = Text($"当前快捷键 {pet.CaptureShortcut.Label}", true);
        var save = ActionButton("保存快捷键", () => dialog.Close(pending), true);
        save.IsEnabled = false;
        save.IsDefault = true;
        var cancel = ActionButton("取消", () => dialog.Close());
        cancel.IsCancel = true;
        dialog.Content = Page(Column(Text("按下包含 ⌘、⌃ 或 ⌥ 的组合，可加 ⇧。主键支持字母、数字和 F1–F12。"), preview,
            Row(save, cancel)));
        dialog.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.KeyModifiers == KeyModifiers.None ||
                e.Key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
                return;

            e.Handled = true;
            var shortcut = new ScreenshotShortcut(e.PhysicalKey, e.KeyModifiers);
            pending = shortcut.IsValid ? shortcut : null;
            preview.Text = pending == null ? "此组合不可用，请换一个。" : $"新快捷键 {pending.Label}";
            save.IsEnabled = pending != null;
        }, RoutingStrategies.Tunnel);
        return dialog.ShowDialog<ScreenshotShortcut?>(this);
    }

    private Control BuildSettings()
    {
        TranslationOptions options;
        try { options = TranslationSettings.Load(Program.DataFolder); }
        catch (Exception e) { options = new(); status.Text = "翻译配置无法读取：" + e.Message; }
        UpdateTargetLanguageLabel(options.TargetLanguage);
        var endpoint = Input("HTTPS 服务地址", options.BaseUrl); var model = Input("模型名称", options.Model);
        var target = new ComboBox { ItemsSource = TargetLanguages, SelectedItem = SupportedTargetLanguage(options.TargetLanguage) };
        var key = new TextBox { PasswordChar = '●', Watermark = "留空保留此服务已保存密钥" };
        var savedOrigin = TranslationSettings.Origin(options);
        endpoint.LostFocus += (_, _) => Guard(() => {
            var next = new TranslationOptions { BaseUrl = endpoint.Text ?? "" };
            if (TranslationSettings.Origin(next) != savedOrigin) { model.Text = TranslationOptions.DefaultModel; key.Text = ""; }
        });
        TranslationOptions Read() => new() { BaseUrl = endpoint.Text?.Trim() ?? "", Model = model.Text?.Trim() ?? "", TargetLanguage = target.SelectedItem as string ?? TranslationOptions.DefaultTargetLanguage };
        return WorkspacePage(Column(BuildTrainingAccounts(), Text("DeepSeek 设置"),
            Text(OperatingSystem.IsMacOS() ? "密钥保存在当前用户的 macOS 登录钥匙串中。" : "Windows 开发预览：密钥只保存在内存，不影响原版。", true),
            Field("服务地址", endpoint), Field("模型", model), Field("默认目标语言", target), Field("API 密钥", key),
            Row(ActionButton("保存设置", () => {
                Writable(); var next = Read(); var origin = TranslationSettings.Origin(next);
                if (origin != savedOrigin && string.IsNullOrWhiteSpace(key.Text)) throw new InvalidOperationException("更换服务来源需要重新填写密钥。");
                if (!string.IsNullOrWhiteSpace(key.Text)) MacKeychain.Save(origin, key.Text.Trim());
                TranslationSettings.Save(Program.DataFolder, next); UpdateTargetLanguageLabel(next.TargetLanguage); savedOrigin = origin; key.Text = ""; status.Text = "设置已保存。";
            }, true),
            AsyncButton("检测连接", async () => {
                var next = Read(); var origin = TranslationSettings.Origin(next);
                using var service = new DeepSeekTranslationService();
                var secret = string.IsNullOrWhiteSpace(key.Text) ? MacKeychain.Read(origin) : key.Text.Trim();
                var models = await service.CheckConnectionAsync(next, secret, lifetime.Token);
                status.Text = "连接成功，可用模型：" + string.Join("、", models);
            }), ActionButton("创建 API", () => OpenUrl("https://platform.deepseek.com/api_keys"))),
            OperatingSystem.IsMacOS() ? BuildScreenshotHotkeySettings() : new Panel { IsVisible = false },
            Text("本地数据"), Text(Program.DataFolder, true),
            Row(ActionButton("打开数据目录", () => ProcessFolder(Program.DataFolder)),
                ActionButton("互动素材目录", () => { var path = Path.Combine(Program.DataFolder, "互动素材"); Directory.CreateDirectory(path); ProcessFolder(path); })),
            Text("Mac 操作说明", false),
            Text("通过右键小猪或菜单栏图标打开功能。拖动小猪可移动位置。QOJ 登录由应用内原生 WebKit 窗口处理。", true)));
    }
    private static void ProcessFolder(string path) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
}
