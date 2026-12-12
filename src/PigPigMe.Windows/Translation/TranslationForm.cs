using System.Drawing.Imaging;
using System.Text;
using PigPigMe.Core;
namespace PigPigMe.Windows.Translation;

internal sealed class TranslationForm : PinnableForm
{
    private readonly TextBox input = new SourceTextBox { Multiline = true, ScrollBars = ScrollBars.None, Dock = DockStyle.Fill, MaxLength = 40000, PlaceholderText = "粘贴需要翻译的文字，或点击右上角截图。", AccessibleName = "原文" };
    private readonly ReadingTextBox output = new() { ReadOnly = true, DetectUrls = false, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
        AccessibleName = "译文", Font = new Font("Microsoft YaHei UI", ReadingAppearance.BodyHalfPoints / 2f) };
    private readonly PictureBox preview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Visible = false };
    private readonly Label placeholder = new() { Text = "译文将在这里显示", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = AppTheme.Section, Tag = "muted" };
    private readonly Label status = new() { Text = "输入文字后开始翻译。", AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = AppTheme.Small, Tag = "muted" };
    private readonly AppButton translate = new() { Text = "翻译", Primary = true };
    private readonly AppButton screenshot = new() { Text = "截图", Quiet = true };
    private readonly AppButton settings = new() { Text = "更多 ···", Quiet = true };
    private readonly AppSelect sourceLanguage = new() { Dock = DockStyle.Fill, AccessibleName = "原文语言", Margin = new Padding(0, 4, 0, 4) };
    private readonly AppSelect targetLanguage = new() { Dock = DockStyle.Fill, AccessibleName = "目标语言", Margin = new Padding(0, 4, 0, 4) };
    private readonly ToolStripMenuItem clearImage = new("改用文字") { Visible = false };
    private readonly AppButton sourceView = new() { Text = "查看原文", Quiet = true, Visible = false, Enabled = false };
    private readonly AppButton copy = new() { Text = "复制", Quiet = true, Visible = false };
    private readonly Label readingHint = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = AppTheme.Small, Tag = "muted", AutoEllipsis = true };
    private readonly ContextMenuStrip moreMenu = new();
    private readonly System.Windows.Forms.Timer flushTimer = new() { Interval = 80 };
    private readonly StringBuilder pending = new();
    private readonly Font plainOutputFont;
    private byte[]? png;
    private string rawText = "";
    private bool showingSource;
    public event Action? TranslateRequested;
    public event Action? CaptureRequested;
    public event Action? SettingsRequested;
    public event Action? CancelRequested;
    public bool IsRunning { get; private set; }
    public TranslationInput Input => new(input.Text, png) { SourceLanguage = sourceLanguage.Text };
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string TargetLanguage
    {
        get => targetLanguage.Text;
        set => targetLanguage.SelectedIndex = targetLanguage.Items.IndexOf(TranslationLanguages.NormalizeTarget(value));
    }

    public TranslationForm(Point anchor, bool pinned = true, string? defaultTargetLanguage = null)
    {
        Text = "猪猪 · 翻译"; plainOutputFont = output.Font;
        AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(820, 900); MinimumSize = new Size(660, 680);
        StartPosition = FormStartPosition.Manual; IsPinned = pinned;
        var work = Screen.FromPoint(anchor).WorkingArea;
        Location = new Point(Math.Clamp(anchor.X - Width - 16, work.Left, Math.Max(work.Left, work.Right - Width)),
            Math.Clamp(anchor.Y - Height / 2, work.Top, Math.Max(work.Top, work.Bottom - Height)));
        sourceLanguage.Items.AddRange(TranslationLanguages.Supported);
        sourceLanguage.SelectedIndex = sourceLanguage.Items.IndexOf(TranslationLanguages.DefaultSource);
        targetLanguage.Items.AddRange(TranslationLanguages.Supported);
        TargetLanguage = defaultTargetLanguage ?? TranslationOptions.DefaultTargetLanguage;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(24, 16, 24, 12) };
        foreach (var height in new[] { 72, 52, 28, 140, 60 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var title = new Label { Text = "翻译", Font = AppTheme.Heading, Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopLeft };
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 8, 0, 0) };
        actions.Controls.Add(screenshot); actions.Controls.Add(settings); header.Controls.Add(title, 0, 0); header.Controls.Add(actions, 1, 0); layout.Controls.Add(header, 0, 0);
        var languages = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
        languages.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        languages.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        languages.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
        languages.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        languages.Controls.Add(new Label { Text = "原文语言", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
        languages.Controls.Add(sourceLanguage, 1, 0);
        languages.Controls.Add(new Label { Text = "目标语言", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(16, 0, 0, 0) }, 2, 0);
        languages.Controls.Add(targetLanguage, 3, 0);
        layout.Controls.Add(languages, 0, 1);
        layout.Controls.Add(new Label { Text = "原文 / 截图", Dock = DockStyle.Fill, Font = AppTheme.Small, Tag = "muted", TextAlign = ContentAlignment.BottomLeft }, 0, 2);
        var inputPanel = new AppSurface { Dock = DockStyle.Fill, Padding = new Padding(16) }; inputPanel.Controls.Add(input); inputPanel.Controls.Add(preview); layout.Controls.Add(inputPanel, 0, 3);
        var resultBar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3 };
        resultBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56)); resultBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); resultBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        resultBar.Controls.Add(new Label { Text = "译文", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0); resultBar.Controls.Add(readingHint, 1, 0);
        var resultActions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
        resultActions.Controls.Add(sourceView); resultActions.Controls.Add(copy); resultBar.Controls.Add(resultActions, 2, 0); layout.Controls.Add(resultBar, 0, 4);
        var outputPanel = new AppSurface { Dock = DockStyle.Fill, Padding = new Padding(18), SurfaceColor = AppTheme.Background };
        var scroll = new ReadingScrollBar { TrackColor = AppTheme.Background, ThumbColor = AppTheme.Dim, ActiveColor = AppTheme.Accent };
        outputPanel.Controls.Add(output); outputPanel.Controls.Add(placeholder); outputPanel.Controls.Add(scroll); output.Bind(scroll); layout.Controls.Add(outputPanel, 0, 5);
        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(0, 10, 0, 0) };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(status, 0, 0); bottom.Controls.Add(translate, 1, 0); layout.Controls.Add(bottom, 0, 6);
        layout.Controls.Add(new Label { Text = "Ctrl+Enter 翻译 · Esc 停止或关闭\n仅发送当前文字或确认的截图；内容不自动保存。", Dock = DockStyle.Fill, Font = AppTheme.Small, Tag = "muted" }, 0, 7);
        Controls.Add(layout); layout.BringToFront(); AppTheme.Apply(this);
        output.BackColor = placeholder.BackColor = AppTheme.Background; output.ForeColor = AppTheme.Text; placeholder.BringToFront();
        moreMenu.Items.Add("DeepSeek 设置", null, (_, _) => SettingsRequested?.Invoke()); moreMenu.Items.Add(clearImage);
        moreMenu.Items.Add("清空原文", null, (_, _) => SetText("")); AppTheme.Menu(moreMenu);
        settings.Click += (_, _) => moreMenu.Show(settings, new Point(0, settings.Height));
        translate.Click += (_, _) => { if (IsRunning) CancelRequested?.Invoke(); else TranslateRequested?.Invoke(); };
        screenshot.Click += (_, _) => CaptureRequested?.Invoke(); clearImage.Click += (_, _) => SetText("");
        sourceView.Click += (_, _) => { showingSource = !showingSource; UpdateReadingView(); };
        copy.Click += (_, _) =>
        {
            try { if (IsRunning) Flush(); var text = IsRunning ? output.Text : rawText; if (text.Length > 0) { Clipboard.SetText(text); status.Text = "已复制，公式与代码保持原样。"; } }
            catch (System.Runtime.InteropServices.ExternalException) { status.Text = "剪贴板正忙，请稍后再试。"; }
        };
        output.TextChanged += (_, _) => { placeholder.Visible = output.TextLength == 0; if (placeholder.Visible) placeholder.BringToFront(); copy.Enabled = output.TextLength > 0; };
        flushTimer.Tick += (_, _) => Flush(); FormClosing += (_, _) => CancelRequested?.Invoke(); Shown += (_, _) => input.Focus();
    }
    public void SetText(string text)
    {
        ReleaseImage(); input.Visible = true; preview.Visible = false; clearImage.Visible = false;
        input.Text = text; status.Text = text.Length == 0 ? "可以粘贴文字，或选中文字后按 Ctrl+Alt+Shift+T。" : "已取得文字，可以翻译。";
    }

    public void SetImage(byte[] image)
    {
        ReleaseImage(); png = image; input.Clear(); input.Visible = false; preview.Visible = true; clearImage.Visible = true;
        using var stream = new MemoryStream(image, false);
        using var original = Image.FromStream(stream);
        var ratio = Math.Min(400f / original.Width, 120f / original.Height);
        var thumb = new Bitmap(Math.Max(1, (int)(original.Width * ratio)), Math.Max(1, (int)(original.Height * ratio)), PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(thumb)) g.DrawImage(original, 0, 0, thumb.Width, thumb.Height);
        preview.Image = thumb; status.Text = $"已框选 {original.Width} × {original.Height}。";
    }

    public void StartTranslation()
    {
        pending.Clear(); output.Rtf = ReadableTranslation.Render("").Rtf; IsRunning = true;
        rawText = ""; showingSource = false; sourceView.Visible = sourceView.Enabled = false; sourceView.Text = "查看原文"; readingHint.Text = "翻译完成后自动排版";
        translate.Text = "停止"; screenshot.Enabled = false; settings.Enabled = false; clearImage.Enabled = false; input.ReadOnly = true; copy.Visible = true;
        sourceLanguage.Enabled = targetLanguage.Enabled = false;
        status.Text = "猪猪正在翻译……"; flushTimer.Start();
    }

    public void Append(string text) { if (!IsDisposed && IsRunning) pending.Append(text); }
    private void Flush()
    {
        if (pending.Length == 0) return;
        var text = pending.ToString(); pending.Clear(); output.AppendText(text);
    }

    public void Finish(string message, string? completeText = null)
    {
        if (IsDisposed) return;
        Flush(); flushTimer.Stop(); IsRunning = false;
        if (completeText != null && output.Text != completeText) output.Text = completeText;
        rawText = completeText ?? output.Text;
        sourceView.Enabled = rawText.Length > 0;
        UpdateReadingView();
        translate.Text = "翻译"; translate.Enabled = true; screenshot.Enabled = true; settings.Enabled = true; clearImage.Enabled = true; input.ReadOnly = false; sourceView.Visible = copy.Visible = rawText.Length > 0;
        sourceLanguage.Enabled = targetLanguage.Enabled = true;
        status.Text = message;
    }

    private void UpdateReadingView()
    {
        sourceView.Text = showingSource ? "阅读排版" : "查看原文";
        if (showingSource)
        {
            output.Rtf = ReadableTranslation.Render("").Rtf;
            output.Text = rawText; output.SelectAll(); output.SelectionFont = plainOutputFont; output.SelectionColor = TranslationTheme.Text;
            readingHint.Text = "原始译文，可完整复制";
        }
        else
        {
            try
            {
                var document = ReadableTranslation.Render(rawText);
                output.Rtf = document.Rtf;
                readingHint.Text = document.HasUnrenderedMath ? "部分复杂公式保留原文" : "常用公式已排版";
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException)
            { output.Text = rawText; readingHint.Text = "原始译文"; }
        }
        output.Select(0, 0); output.ScrollToCaret();
    }

    public void SetStatus(string message) { if (!IsDisposed) status.Text = message; }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.Enter)) { if (!IsRunning) TranslateRequested?.Invoke(); return true; }
        if (keyData == Keys.Escape) { if (IsRunning) CancelRequested?.Invoke(); else Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void ReleaseImage()
    {
        if (png != null) { Array.Clear(png); png = null; }
        var old = preview.Image; preview.Image = null; old?.Dispose();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { flushTimer.Dispose(); moreMenu.Dispose(); ReleaseImage(); plainOutputFont.Dispose(); }
        base.Dispose(disposing);
    }
}
