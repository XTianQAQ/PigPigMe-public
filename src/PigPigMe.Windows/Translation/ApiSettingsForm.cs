using System.ComponentModel;
using System.Diagnostics;
using PigPigMe.Core;
namespace PigPigMe.Windows.Translation;

internal sealed class ApiSettingsForm : PinnableForm
{
    public ApiSettingsForm(TranslationStore store)
    {
        Text = "猪猪 · DeepSeek 设置"; AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(700, 650); MinimumSize = new Size(620, 630);
        StartPosition = FormStartPosition.CenterParent; IsPinned = true;
        var content = new ApiSettingsPanel(store, embedded: false);
        content.Saved += _ => { DialogResult = DialogResult.OK; Close(); };
        Controls.Add(content);
        content.BringToFront();
        AcceptButton = content.SaveButton();
        CancelButton = content.CancelButton();
        Shown += (_, _) => BeginInvoke(() => { NativeWindow.ShowWithoutFocus(this); content.FocusKey(); });
    }
}

internal sealed class ApiSettingsPanel : UserControl
{
    private readonly TextBox key = new() { UseSystemPasswordChar = true, Dock = DockStyle.Fill, MaxLength = 4096, PlaceholderText = "粘贴当前服务的 API Key" };
    private readonly TextBox address = new() { Dock = DockStyle.Fill };
    private readonly DeepSeekModelField model = new() { Dock = DockStyle.Fill };
    private readonly AppSelect language = new() { Dock = DockStyle.Fill };
    private readonly Label status = new() { Dock = DockStyle.Fill, AutoEllipsis = true, Font = AppTheme.Small, Tag = "muted", TextAlign = ContentAlignment.MiddleLeft };
    private readonly AppButton test = new() { Text = "检测连接", Quiet = true, TabIndex = 1 };
    private readonly AppButton save = new() { Text = "保存", Primary = true, TabIndex = 3 };
    private readonly AppButton cancel = new() { Text = "取消", Quiet = true, DialogResult = DialogResult.Cancel, TabIndex = 2 };
    private readonly Label keyHint = new() { Dock = DockStyle.Fill, Font = AppTheme.Small, Tag = "muted" };
    private readonly CancellationTokenSource lifetime = new();
    private readonly TranslationStore store;
    private bool testing;

    internal event Action<string>? Saved;

    internal ApiSettingsPanel(TranslationStore store, bool embedded)
    {
        this.store = store; var options = store.LoadOptions();
        Dock = DockStyle.Fill;
        Font = AppTheme.Body;
        address.Text = options.BaseUrl;
        model.Model = options.Model;
        language.Items.AddRange(TranslationLanguages.Supported);
        language.SelectedIndex = language.Items.IndexOf(TranslationLanguages.NormalizeTarget(options.TargetLanguage));
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(24, 16, 24, 16) };
        foreach (var height in new[] { embedded ? 0 : 80, 40 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        if (!embedded) layout.Controls.Add(new Label { Text = "翻译设置", Font = AppTheme.Heading, Dock = DockStyle.Fill }, 0, 0);
        RefreshKeyHint();
        layout.Controls.Add(keyHint, 0, 1);
        var viewport = new AppScrollPanel { Dock = DockStyle.Fill };
        var fields = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108)); fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AddRow(fields, 0, "API Key", key); AddRow(fields, 1, "默认译为", language);
        AddRow(fields, 2, "服务地址", address); AddRow(fields, 3, "模型", model);
        viewport.Content.Controls.Add(fields); layout.Controls.Add(viewport, 0, 2); layout.Controls.Add(status, 0, 3);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(0, 10, 0, 0) };
        var createApi = new AppButton { Text = "创建 API", Quiet = true, TabIndex = 0, AccessibleDescription = "在默认浏览器中打开 DeepSeek API 密钥页面" };
        createApi.Click += (_, _) => OpenApiKeys();
        buttons.Controls.Add(save);
        if (!embedded) buttons.Controls.Add(cancel);
        else cancel.Dispose();
        buttons.Controls.Add(test); buttons.Controls.Add(createApi);
        layout.Controls.Add(buttons, 0, 4);
        Controls.Add(layout); layout.BringToFront(); AppTheme.Apply(this);
        status.Text = "密钥由当前 Windows 账户加密保存。更换服务来源时需重新填写。";
        var previousAddress = AddressForComparison(address.Text);
        address.TextChanged += (_, _) =>
        {
            var editedAddress = AddressForComparison(address.Text);
            if (editedAddress == previousAddress) return;
            previousAddress = editedAddress;
            model.Model = TranslationOptions.DefaultModel;
            status.Text = "服务地址已更改。模型已填为 deepseek-flash，可继续修改。";
        };
        save.Click += (_, _) => Save(); test.Click += async (_, _) => await TestAsync();
    }

    internal IButtonControl SaveButton() => save;
    internal IButtonControl CancelButton() => cancel;
    internal void FocusKey() => key.Focus();

    private void RefreshKeyHint() => keyHint.Text = store.HasKey
        ? "已保存密钥 · 同一服务来源可留空"
        : "填写 API Key 后即可翻译，截图翻译需选择支持图片的模型。";

    private static string AddressForComparison(string text)
    {
        var trimmed = text.Trim().TrimEnd('/');
        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ? uri.AbsoluteUri : trimmed;
    }

    private void OpenApiKeys()
    {
        const string url = "https://platform.deepseek.com/api_keys";
        try
        {
            using var browser = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            status.Text = $"无法打开浏览器，请手动访问 {url}。";
        }
    }

    private static void AddRow(TableLayoutPanel layout, int row, string label, Control control)
    {
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        layout.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, Tag = "muted", TextAlign = ContentAlignment.MiddleLeft }, 0, row);
        control.AccessibleName = label;
        if(control is TextBox) { var field = new AppSurface { Dock = DockStyle.Fill, Padding = new Padding(12, 12, 12, 8), Margin = new Padding(0, 8, 0, 8) }; field.Controls.Add(control); layout.Controls.Add(field, 1, row); }
        else { control.Margin = new Padding(0, 8, 0, 8); layout.Controls.Add(control, 1, row); }
    }
    private TranslationOptions Options() => new() { BaseUrl = address.Text.Trim(), Model = model.Model.Trim(), TargetLanguage = language.Text };

    private void Save()
    {
        if (testing) return;
        try
        {
            var previousTarget = store.LoadOptions().TargetLanguage;
            store.Save(Options(), string.IsNullOrWhiteSpace(key.Text) ? null : key.Text.Trim());
            key.Clear();
            RefreshKeyHint();
            status.Text = "已保存。";
            Saved?.Invoke(previousTarget);
        }
        catch (Exception error) when (error is TranslationException or IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        { status.Text = error is TranslationException ? error.Message : "保存失败，请检查程序目录是否可写。"; }
    }

    private async Task TestAsync()
    {
        if (testing) return;
        testing = true; test.Enabled = false; save.Enabled = false; status.Text = "正在连接服务……";
        try
        {
            var options = Options();
            var apiKey = string.IsNullOrWhiteSpace(key.Text) ? store.ReadKey(options) : key.Text.Trim();
            using var service = new DeepSeekTranslationService();
            var models = await service.CheckConnectionAsync(options, apiKey, lifetime.Token);
            if (!IsDisposed) status.Text = models.Contains(options.Model) ? "连接成功，已在服务的模型列表中找到所选模型。" : "连接成功，但所选模型未出现在模型列表中，请核对名称。";
        }
        catch (OperationCanceledException) { }
        catch (TranslationException error) { if (!IsDisposed) status.Text = error.Message; }
        catch (Exception) { if (!IsDisposed) status.Text = "检测失败，请检查网络与密钥设置。"; }
        finally { testing = false; if (!IsDisposed) { test.Enabled = true; save.Enabled = true; } }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed) { lifetime.Cancel(); lifetime.Dispose(); key.Clear(); }
        base.Dispose(disposing);
    }
}
