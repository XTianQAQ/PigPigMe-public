using PigPigMe.Core;
using PigPigMe.Windows;
using PigPigMe.Windows.Training;
using PigPigMe.Windows.Translation;
using PigPigMe.Windows.UI;
using PigPigMe.Windows.Updates;

internal static partial class Program
{
    private static void SettingsToolsChecks(string folder, string? artifacts)
    {
        var store = new TrainingStore(folder);
        store.Save(new TrainingData { Accounts = new() { [JudgePlatform.Qoj] = "fixture-user" } });
        var trainingData = File.ReadAllBytes(store.Pathname);
        var packFolder = Path.Combine(AppContext.BaseDirectory, "assets", "pig");
        var pack = PetPack.Load(Path.Combine(packFolder, "pet.json"), requireJudgeActions: false);
        Require(pack.Actions.All(action => action.Id is not ("ac" or "wa" or "tle" or "re")
                && action.File == "idle.png") && File.Exists(Path.Combine(packFolder, "idle.png")),
            "Windows defaults to a single idle image without judge reactions");
        using var pet = new PetWindow(pack, packFolder, folder, smokeTest: true, inspection: true);
        _ = pet.Handle;
        using (var icon = new MemoryStream())
        {
            Field<NotifyIcon>(pet, "tray").Icon!.Save(icon);
            var ico = icon.ToArray();
            var exe = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "PigPigMe.exe"));
            int frames = BitConverter.ToUInt16(ico, 4);
            Require(frames > 0 && Enumerable.Range(0, frames).All(index =>
            {
                int entry = 6 + 16 * index;
                int size = BitConverter.ToInt32(ico, entry + 8);
                int offset = BitConverter.ToInt32(ico, entry + 12);
                return exe.AsSpan().IndexOf(ico.AsSpan(offset, size)) >= 0;
            }), "The Windows executable embeds every resolution of the tray icon");
        }
        var menu = Field<ContextMenuStrip>(pet, "menu");
        var item = menu.Items.OfType<ToolStripMenuItem>().Single(entry => entry.Text == "设置与工具…");
        Require(!item.HasDropDownItems, "The Windows settings menu opens a window directly");
        item.PerformClick();
        Application.DoEvents();
        var launcher = Field<SettingsToolsForm>(pet, "settingsToolsForm");
        launcher.Opacity = 0;
        item.PerformClick();
        Application.DoEvents();
        Require(ReferenceEquals(launcher, Field<SettingsToolsForm>(pet, "settingsToolsForm")),
            "Repeating the settings command reuses the same window");

        var tabs = Field<NavigationButton[]>(launcher, "tabs");
        var pages = Field<Panel>(launcher, "content");
        launcher.Size = launcher.MinimumSize;
        launcher.PerformLayout();
        Require(tabs.Select(tab => tab.Text).SequenceEqual(["通用", "OJ 绑定", "DeepSeek", "更新", "互动素材"]) &&
            tabs.All(tab => tab.Parent!.ClientRectangle.Contains(tab.Bounds) && TextRenderer.MeasureText(tab.Text, tab.Font).Width < tab.Width),
            $"All settings tabs fit across the top at minimum size ({string.Join(", ", tabs.Select(tab => $"{tab.Text}: {TextRenderer.MeasureText(tab.Text, tab.Font).Width} in {tab.Bounds}"))})");
        var general = pages.Controls.OfType<TableLayoutPanel>().Single();
        var shortcut = general.Controls.OfType<ScreenshotHotkeyPanel>().Single();
        var shortcutInput = Field<TextBox>(shortcut, "field");
        Require(general.Controls.OfType<CheckBox>().Any() &&
            !general.Controls.OfType<AppButton>().Any() &&
            shortcutInput.Visible && ReferenceEquals(shortcutInput.FindForm(), launcher) &&
            shortcutInput.Text == "Ctrl+Shift+Alt+A",
            "The screenshot shortcut is shown directly in General alongside the existing options");
        var shortcutButtons = shortcut.Controls.OfType<AppSurface>().Single().Controls.OfType<TableLayoutPanel>().Single()
            .Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<AppButton>();
        Require(shortcutButtons.All(button => pages.ClientRectangle.Contains(pages.RectangleToClient(button.RectangleToScreen(button.ClientRectangle)))),
            "Restore, cancel and save all fit on the General page at minimum size");
        var runtime = Field<ReadingTextBox>(launcher, "runtimeStatus");
        Require(runtime.Visible && runtime.ReadOnly && runtime.BorderStyle == BorderStyle.None &&
            ReferenceEquals(runtime.FindForm(), launcher) &&
            new[] { "猪猪正在", "当前物理内存：", "图片缓存：", "划词翻译：", "截图翻译：" }.All(runtime.Text.Contains) &&
            runtime.Text.Contains("Ctrl+Shift+Alt+A"),
            "Runtime details appear directly on the General page");
        var runtimeBounds = pages.RectangleToClient(runtime.RectangleToScreen(runtime.ClientRectangle));
        var lastLine = runtime.GetPositionFromCharIndex(runtime.TextLength - 1);
        if (artifacts != null)
        {
            Directory.CreateDirectory(artifacts);
            using var image = new Bitmap(pages.Width, pages.Height);
            pages.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
            image.Save(Path.Combine(artifacts, "windows-settings-general.png"));
        }
        Require(pages.ClientRectangle.Contains(runtimeBounds) && lastLine.Y + runtime.Font.Height <= runtime.ClientSize.Height,
            $"All runtime details fit on the General page at minimum size ({runtimeBounds} in {pages.ClientRectangle}, text bottom {lastLine.Y + runtime.Font.Height})");
        var capture = shortcutInput.GetType().GetMethod("ProcessCmdKey", Private)!;
        capture.Invoke(shortcutInput, [new Message(), Keys.Control | Keys.Shift | Keys.F9]);
        shortcutButtons.Single(button => button.Text == "保存").PerformClick();
        Require(runtime.Text.Contains("截图翻译：Ctrl+Shift+F9（可用）"),
            "Saving a shortcut refreshes runtime status without another window");

        tabs[1].PerformClick();
        var training = Field<TrainingFeature>(pet, "training");
        var trainingWindow = Field<TrainingForm>(training, "form");
        var account = Field<Dictionary<JudgePlatform, TextBox>>(trainingWindow, "accountBoxes")[JudgePlatform.Qoj];
        Require(tabs[1].Selected && ReferenceEquals(account.FindForm(), launcher) && !trainingWindow.Visible &&
            account.Enabled && account.Text == "fixture-user" && File.ReadAllBytes(store.Pathname).SequenceEqual(trainingData),
            "OJ account controls appear inside settings using saved accounts without opening training or syncing");
        account.Text = "unsaved-edit";

        tabs[2].PerformClick();
        var api = pages.Controls.OfType<ApiSettingsPanel>().Single();
        Require(tabs[2].Selected && api.Visible && ReferenceEquals(api.FindForm(), launcher) && !account.Visible &&
            Field<DeepSeekModelField>(api, "model").Model == TranslationOptions.DefaultModel,
            "DeepSeek fields replace the account page inside the same window");
        if (artifacts != null)
        {
            Application.DoEvents();
            using var image = new Bitmap(pages.Width, pages.Height);
            pages.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
            image.Save(Path.Combine(artifacts, "windows-settings-deepseek.png"));
        }
        var language = Field<AppSelect>(api, "language");
        language.SelectedIndex = language.Items.IndexOf("英语");
        Field<TextBox>(api, "key").Text = "fixture-settings-key";
        Call(api, "Save");
        Require(api.Visible && tabs[2].Selected && new TranslationStore(folder).LoadOptions().TargetLanguage == "英语",
            "Saving DeepSeek settings in the tab keeps the window open");

        var release = new WindowsRelease("v2.0.0", "测试公告", 1024);
        typeof(PetWindow).GetField("offeredUpdate", Private)!.SetValue(pet, release);
        launcher.SetAvailableUpdate(true);
        tabs[3].PerformClick();
        var update = launcher.GetUpdatePanel()!;
        Require(tabs[3].Selected && update.AvailableTag == release.Tag &&
            Field<RichTextBox>(update, "notes").Text == release.Notes && !api.Visible,
            "The Updates tab renders the existing GitHub update workflow inline");
        if (artifacts != null)
        {
            Directory.CreateDirectory(artifacts);
            using var image = new Bitmap(launcher.Width, launcher.Height);
            launcher.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
            image.Save(Path.Combine(artifacts, "windows-settings-updates.png"));
        }

        tabs[4].PerformClick();
        var materials = pages.Controls.OfType<FlowLayoutPanel>().Single(page => page.Visible);
        Require(tabs[4].Selected && materials.Controls.OfType<AppButton>().Select(button => button.Text)
            .SequenceEqual(["打开互动素材文件夹", "重新加载互动素材"]),
            "The materials tab contains the folder and reload actions");
        tabs[1].PerformClick();
        Require(account.Visible && account.Text == "unsaved-edit", "Switching settings tabs keeps the account draft");
        launcher.Close();
        Require(ReferenceEquals(account.FindForm(), trainingWindow) && File.ReadAllBytes(store.Pathname).SequenceEqual(trainingData),
            "Closing settings returns the shared editor to training without writing a draft");
    }
}
