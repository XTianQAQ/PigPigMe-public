using Avalonia.Platform.Storage;
using Avalonia.Input.Platform;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using PigPigMe.Core;
using PigPigMe.Portable;
namespace PigPigMe.Desktop;
internal sealed partial class WorkspaceWindow
{
    private readonly TextBox sourceText = new() { AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 150, Watermark = "输入或粘贴待翻译文字" };
    private readonly TextBox resultText = new() { AcceptsReturn = true, IsReadOnly = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MinHeight = 240 };
    private readonly Image screenshot = new() { Height = 130, Stretch = Avalonia.Media.Stretch.Uniform, IsVisible = false };
    private byte[]? png;
    private Bitmap? screenshotBitmap;
    private Button translate = null!;
    private Control BuildTranslation()
    {
        translate = new Button { Content = "翻译", Classes = { "primary" } };
        translate.Click += async (_, _) =>
        {
            if (translationCancellation != null) { translationCancellation.Cancel(); return; }
            await GuardAsync(async () =>
            {
                var options = TranslationSettings.Load(Program.DataFolder);
                var key = MacKeychain.Read(TranslationSettings.Origin(options));
                using var cancel = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                translationCancellation = cancel; translate.Content = "停止"; resultText.Text = ""; status.Text = "正在翻译…";
                try {
                    using var service = new DeepSeekTranslationService();
                    var input = new TranslationInput(sourceText.Text ?? "", png);
                    var result = await service.TranslateAsync(input, options, key,
                        new Progress<string>(part => resultText.Text += part), cancel.Token);
                    resultText.Text = result.Text; status.Text = result.Truncated ? "译文因长度限制截断，可分段重试。" : "翻译完成。";
                } finally { translationCancellation = null; translate.Content = "翻译"; }
            });
        };
        return Page(Column(Text("文字与截图翻译", false),
            Text("文字与截图仅在点击“翻译”后发送到配置的服务。截图不自动保存，支持模型需由服务提供。", true),
            Row(AsyncButton("粘贴剪贴板", async () => { sourceText.Text = await Clipboard!.TryGetTextAsync() ?? ""; }),
                AsyncButton("截图选区", async () => {
                    if (translationCancellation != null) throw new InvalidOperationException("请先停止当前翻译。");
                    if (!OperatingSystem.IsMacOS()) throw new InvalidOperationException("截图使用 macOS 系统框选工具，请在 Mac 验证。");
                    Hide();
                    try { png = await MacIntegration.Capture(lifetime.Token); }
                    finally { if (!lifetime.IsCancellationRequested) Show(); }
                    screenshotBitmap?.Dispose(); screenshotBitmap = png == null ? null : new Bitmap(new MemoryStream(png));
                    screenshot.Source = screenshotBitmap; screenshot.IsVisible = png != null;
                    status.Text = png == null ? "已取消截图。" : "截图已就绪。确认下方预览后点击翻译。";
                }),
                ActionButton("清除截图", () => { if (translationCancellation != null) return; png = null; screenshot.Source = null; screenshot.IsVisible = false; screenshotBitmap?.Dispose(); screenshotBitmap = null; })),
            Field("原文（自动识别语言）", sourceText), screenshot, translate,
            Field("译文（可选择复制，保留 Markdown 源文与公式）", resultText),
            AsyncButton("复制译文", async () => await Clipboard!.SetTextAsync(resultText.Text ?? ""))));
    }
    private Control BuildSettings()
    {
        TranslationOptions options;
        try { options = TranslationSettings.Load(Program.DataFolder); }
        catch (Exception e) { options = new(); status.Text = "翻译配置无法读取：" + e.Message; }
        var endpoint = Input("HTTPS 服务地址", options.BaseUrl); var model = Input("模型名称", options.Model);
        var target = Input("目标语言", options.TargetLanguage); var key = new TextBox { PasswordChar = '●', Watermark = "留空保留此服务已保存密钥" };
        var savedOrigin = TranslationSettings.Origin(options);
        endpoint.LostFocus += (_, _) => Guard(() => {
            var next = new TranslationOptions { BaseUrl = endpoint.Text ?? "" };
            if (TranslationSettings.Origin(next) != savedOrigin) { model.Text = TranslationOptions.DefaultModel; key.Text = ""; }
        });
        TranslationOptions Read() => new() { BaseUrl = endpoint.Text?.Trim() ?? "", Model = model.Text?.Trim() ?? "", TargetLanguage = target.Text?.Trim() ?? "" };
        return Page(Column(Text("DeepSeek 设置"),
            Text(OperatingSystem.IsMacOS() ? "密钥保存在当前用户的 macOS 登录钥匙串中。" : "Windows 开发预览：密钥只保存在内存，不影响原版。", true),
            Field("服务地址", endpoint), Field("模型", model), Field("默认目标语言", target), Field("API 密钥", key),
            Row(ActionButton("保存设置", () => {
                Writable(); var next = Read(); var origin = TranslationSettings.Origin(next);
                if (origin != savedOrigin && string.IsNullOrWhiteSpace(key.Text)) throw new InvalidOperationException("更换服务来源需要重新填写密钥。");
                if (!string.IsNullOrWhiteSpace(key.Text)) MacKeychain.Save(origin, key.Text.Trim());
                TranslationSettings.Save(Program.DataFolder, next); savedOrigin = origin; key.Text = ""; status.Text = "设置已保存。";
            }, true),
            AsyncButton("检测连接", async () => {
                var next = Read(); var origin = TranslationSettings.Origin(next);
                using var service = new DeepSeekTranslationService();
                var secret = string.IsNullOrWhiteSpace(key.Text) ? MacKeychain.Read(origin) : key.Text.Trim();
                var models = await service.CheckConnectionAsync(next, secret, lifetime.Token);
                status.Text = "连接成功，可用模型：" + string.Join("、", models);
            }), ActionButton("创建 API", () => OpenUrl("https://platform.deepseek.com/api_keys"))),
            Text("数据与迁移"), Text(Program.DataFolder, true),
            Text("导出包含账号、训练记录、待办和互动素材，不含 API 密钥与浏览器登录。迁移包含私人记录，请自行妥善保存。导入只接受空的数据目录。", true),
            Row(AsyncButton("导出迁移包", async () => {
                Writable();
                var file = await StorageProvider.SaveFilePickerAsync(new() { Title = "导出迁移包", SuggestedFileName = "PigPigMe-data.zip", ShowOverwritePrompt = true });
                if (file == null) return;
                var path = file.TryGetLocalPath() ?? throw new IOException("请选择本机目录。");
                UserData.Export(Program.DataFolder, Program.DataFolder, Path.Combine(Program.DataFolder, "互动素材"), path);
                status.Text = "已导出。新电脑需重新填写密钥并登录 QOJ。";
            }),
            AsyncButton("导入迁移包", async () => {
                Writable(); TrainingWritable();
                if (translationCancellation != null) throw new InvalidOperationException("请先停止翻译。");
                var files = await StorageProvider.OpenFilePickerAsync(new() { Title = "选择迁移 ZIP 或加密 PPMB", AllowMultiple = false });
                if (files.Count == 0) return;
                var path = files[0].TryGetLocalPath() ?? throw new IOException("请选择本机文件。");
                if (Path.GetExtension(path).Equals(".ppmb", StringComparison.OrdinalIgnoreCase))
                {
                    var secret = new TextBox { PasswordChar = '●', Watermark = "粘贴单独保存的恢复密钥" };
                    var prompt = new Window { Title = "解密迁移包", Width = 520, Height = 230, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                    prompt.Content = Page(Column(Field("恢复密钥（不会保存到配置）", secret), Row(
                        ActionButton("取消", () => prompt.Close(false)), ActionButton("解密导入", () => prompt.Close(true), true))));
                    if (!await prompt.ShowDialog<bool>(this)) return;
                    try { UserData.ImportEncrypted(path, Program.DataFolder, secret.Text ?? ""); }
                    finally { secret.Text = ""; }
                }
                else UserData.Import(path, Program.DataFolder);
                data = trainingStore.Load(); tasks = todoStore.Load(); RefreshTraining(); RefreshTodos();
                status.Text = "导入完成。请关闭并重新打开功能窗口以加载翻译设置，重新填写密钥并登录 QOJ。";
            }),
            ActionButton("打开数据目录", () => ProcessFolder(Program.DataFolder)),
            ActionButton("互动素材目录", () => { var path = Path.Combine(Program.DataFolder, "互动素材"); Directory.CreateDirectory(path); ProcessFolder(path); })),
            Text("Mac 操作说明", false),
            Text("通过右键小猪或菜单栏图标打开功能。拖动小猪可移动位置。截图首次使用需在“系统设置 → 隐私与安全性 → 屏幕录制”授权。QOJ 登录由应用内原生 WebKit 窗口处理。", true)));
    }
    private static void ProcessFolder(string path) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
}
