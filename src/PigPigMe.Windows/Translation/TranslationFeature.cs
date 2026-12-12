using System.Drawing.Imaging;
using PigPigMe.Core;

namespace PigPigMe.Windows.Translation;

internal sealed class TranslationFeature(string folder, Func<Point> anchor, Action<bool> captureVisibility,
    Func<bool> readPinned, Action<bool> writePinned) : IPetFeature
{
    private readonly TranslationStore store = new(folder);
    private readonly CancellationTokenSource lifetime = new();
    private FeatureContext? context;
    private TranslationForm? form;
    private ApiSettingsForm? settingsForm;
    private DeepSeekTranslationService? service;
    private CancellationTokenSource? request;
    private bool capturing, readingSelection, disposed;
    public string Id => "translation";
    public bool HasActiveUi => form is { IsDisposed: false, Visible: true } || settingsForm is { IsDisposed: false, Visible: true } || capturing || readingSelection;
    public void Activate(FeatureContext context) => this.context = context;

    public void OpenSettings()
    {
        if (disposed) return;
        if (settingsForm is { IsDisposed: false }) { settingsForm.Activate(); return; }
        var previousTarget = store.LoadOptions().TargetLanguage;
        using var settings = new ApiSettingsForm(store); settingsForm = settings;
        var saved = settings.ShowDialog() == DialogResult.OK;
        settingsForm = null;
        if (saved) ApplyTargetChange(previousTarget);
    }

    internal ApiSettingsPanel CreateSettingsPanel()
    {
        var panel = new ApiSettingsPanel(store, embedded: true);
        panel.Saved += ApplyTargetChange;
        return panel;
    }

    private void ApplyTargetChange(string previousTarget)
    {
        if (form is { IsDisposed: false, IsRunning: false } window)
        {
            var target = store.LoadOptions().TargetLanguage;
            if (target != previousTarget) window.TargetLanguage = target;
        }
    }

    private bool EnsureConfigured()
    {
        if (!store.HasKey) OpenSettings();
        return store.HasKey;
    }

    private TranslationForm Window()
    {
        if (form is { IsDisposed: false }) return form;
        form = new TranslationForm(anchor(), readPinned(), store.LoadOptions().TargetLanguage);
        form.PinChanged += writePinned;
        form.TranslateRequested += async () => await TranslateAsync();
        form.CancelRequested += () => request?.Cancel();
        form.CaptureRequested += async () => await CaptureAsync();
        form.SettingsRequested += OpenSettings;
        form.FormClosed += (_, _) => { request?.Cancel(); form = null; };
        return form;
    }

    public void OpenText()
    {
        var window = Window(); window.Show(); NativeWindow.ShowWithoutFocus(window); window.Activate();
    }

    public void OpenReadingPreview()
    {
        var sample = "## 阅读样式预览\n\n整数 \\(t\\)（\\(1 \\le t \\le 10^4\\)）。\n\n" +
            string.Join("\n\n", Enumerable.Range(1, 30).Select(i =>
                $"### 第 {i} 段\n这是用于检查长文本滚动的本地样例。数组 \\(a_1,a_2,\\ldots,a_n\\) 包含 \\(n\\) 个整数，满足 \\(1 \\le a_i \\le 10^9\\)。\n变量和公式保持数学斜体，代码 `a[i]` 保留原样。"));
        var window = Window(); window.SetText(sample.ReplaceLineEndings(Environment.NewLine));
        window.Finish("本地样式预览，未请求 API。", sample); window.Show(); window.Activate();
    }

    public async Task TranslateSelectionAsync()
    {
        if (readingSelection || capturing || form?.IsRunning == true) return;
        readingSelection = true;
        try
        {
            var selected = await SelectedTextReader.ReadAsync(lifetime.Token);
            if (disposed) return;
            var window = Window();
            if (string.IsNullOrWhiteSpace(selected))
            {
                // Do not read an unrelated clipboard item (it may contain the API key).
                window.SetText("");
                window.SetStatus("未读到选区：请复制文字后在此粘贴，再点翻译。");
                window.Show(); window.Activate(); return;
            }
            window.SetText(selected); window.Show(); window.Activate();
            await TranslateAsync();
        }
        finally { readingSelection = false; }
    }

    public async Task CaptureAsync()
    {
        if (disposed || capturing || form?.IsRunning == true || !EnsureConfigured()) return;
        capturing = true;
        var screen = Screen.FromPoint(Cursor.Position);
        var previous = form;
        previous?.Hide(); captureVisibility(true);
        try
        {
            // Freeze the monitor after our own windows disappear. Only the confirmed crop is sent.
            await Task.Delay(120, lifetime.Token);
            byte[] png;
            using (var backdrop = new Bitmap(screen.Bounds.Width, screen.Bounds.Height, PixelFormat.Format32bppRgb))
            {
                using (var graphics = Graphics.FromImage(backdrop)) graphics.CopyFromScreen(screen.Bounds.Location, Point.Empty, screen.Bounds.Size);
                using (var selector = new ScreenSelectionForm(screen, backdrop))
                {
                    if (selector.ShowDialog() != DialogResult.OK) return;
                    var area = selector.SelectedArea;
                    if ((long)area.Width * area.Height > 16000000) throw new TranslationException("截图范围太大，请只框选需要翻译的文字区域。");
                    var source = new Rectangle(area.Left - screen.Bounds.Left, area.Top - screen.Bounds.Top, area.Width, area.Height);
                    using var bitmap = backdrop.Clone(source, PixelFormat.Format32bppRgb);
                    using var stream = new MemoryStream(); bitmap.Save(stream, ImageFormat.Png);
                    if (stream.Length > 8 * 1024 * 1024) throw new TranslationException("截图超过 8 MB，请缩小框选范围。");
                    png = stream.ToArray();
                }
            }
            var window = Window(); window.SetImage(png); window.Show(); window.Activate();
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (!disposed) { var window = Window(); window.Show(); window.SetStatus(error is TranslationException ? error.Message : "截图没有成功，请重新框选。"); }
            return;
        }
        finally
        {
            capturing = false; captureVisibility(false);
            if (previous is { IsDisposed: false }) previous.Show();
        }
        if (!disposed && form is { IsDisposed: false } && form.Input.Png != null) await TranslateAsync();
    }

    private async Task TranslateAsync()
    {
        var window = form;
        if (disposed || window == null || window.IsDisposed || window.IsRunning) return;
        if (!EnsureConfigured() || disposed || window.IsDisposed || window.IsRunning) return;
        var input = window.Input;
        if (input.Png == null && string.IsNullOrWhiteSpace(input.Text)) { window.SetStatus("请先输入文字或框选截图。"); return; }
        var options = store.LoadOptions();
        options.TargetLanguage = window.TargetLanguage;
        string key;
        try { key = store.ReadKey(options); }
        catch (TranslationException error) { window.SetStatus(error.Message); return; }
        request?.Dispose(); request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var currentRequest = request;
        window.StartTranslation();
        context!.Events.Publish(new PetEvent("translation.started"));
        context.Pet.React("translate-thinking", context.Now());
        try
        {
            service ??= new DeepSeekTranslationService();
            var result = await service.TranslateAsync(input, options, key,
                new Progress<string>(text => { if (!window.IsDisposed) window.Append(text); }), currentRequest.Token);
            if (!window.IsDisposed) window.Finish(result.Truncated ? "译文达到长度限制，可分段继续翻译。" : $"已译为{options.TargetLanguage}。", result.Text);
            context.Pet.React("translate-done", context.Now());
            context.Events.Publish(new PetEvent("translation.completed"));
        }
        catch (OperationCanceledException)
        {
            if (!window.IsDisposed) window.Finish("已停止，已收到的译文保留在窗口中。");
            context.Pet.Resume(context.Now());
        }
        catch (Exception error)
        {
            if (!window.IsDisposed) window.Finish(error is TranslationException ? error.Message : "翻译未完成，请检查设置后重试。");
            context.Pet.React("translate-error", context.Now());
            context.Events.Publish(new PetEvent("translation.failed"));
        }
        finally { key = ""; }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true; lifetime.Cancel(); request?.Cancel();
        form?.Close(); settingsForm?.Close(); service?.Dispose();
        request?.Dispose(); lifetime.Dispose();
    }
}
