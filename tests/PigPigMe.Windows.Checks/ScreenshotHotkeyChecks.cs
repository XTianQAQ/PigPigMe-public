using PigPigMe.Core;
using PigPigMe.Windows;
using PigPigMe.Windows.Translation;
using PigPigMe.Windows.UI;
using NativeWindow = PigPigMe.Windows.NativeWindow;

internal static partial class Program
{
    private static void ScreenshotHotkeyChecks(string folder, string? artifacts)
    {
        Directory.CreateDirectory(folder);
        var settingsPath = Path.Combine(folder, "settings.json");
        File.WriteAllText(settingsPath, """{"size":180,"hideInFullscreen":false}""");
        Require(PetSettings.Load(settingsPath).ScreenshotHotkey == TranslationHotkeys.DefaultScreenshot,
            "Existing Windows settings retain the default screenshot shortcut");

        const Keys custom = Keys.Control | Keys.Shift | Keys.F9;
        const Keys occupied = Keys.Control | Keys.Shift | Keys.F10;
        const Keys unwritable = Keys.Control | Keys.Shift | Keys.F11;
        var packFolder = Path.Combine(AppContext.BaseDirectory, "assets", "pig");
        var pack = PetPack.Load(Path.Combine(packFolder, "pet.json"), requireJudgeActions: false);
        using var probe = new Form();
        const int probeId = 1;
        try
        {
            Require(NativeWindow.RegisterTranslationHotkey(probe.Handle, probeId, occupied),
                "The conflict fixture occupies a real Windows hotkey");
            using var pet = new PetWindow(pack, packFolder, folder, false, true);
            _ = pet.Handle;
            var setter = typeof(PetWindow).GetMethod("TrySetScreenshotHotkey", Private)!;
            string? Change(Keys key) => (string?)setter.Invoke(pet, [key]);
            var menu = Field<ContextMenuStrip>(pet, "menu");
            var screenshot = menu.Items.OfType<ToolStripMenuItem>().Single(item => item.Text == "截图翻译…");
            Require(screenshot.ShortcutKeyDisplayString == "Ctrl+Shift+Alt+A", "The screenshot menu displays the existing default shortcut");
            Require(Change(custom) == null && screenshot.ShortcutKeyDisplayString == "Ctrl+Shift+F9",
                "Saving a custom shortcut immediately updates the screenshot menu");
            var saved = File.ReadAllText(settingsPath);
            Require(Change(occupied)?.Contains("被占用") == true && Change(TranslationHotkeys.Text)?.Contains("划词翻译") == true &&
                File.ReadAllText(settingsPath) == saved && screenshot.ShortcutKeyDisplayString == "Ctrl+Shift+F9",
                "System and text-translation conflicts preserve the working shortcut and saved settings");

            var tempPath = settingsPath + ".tmp";
            Directory.CreateDirectory(tempPath);
            try
            {
                Require(Change(unwritable)?.Contains("无法保存") == true && File.ReadAllText(settingsPath) == saved,
                    "A failed settings write leaves the old shortcut in place");
            }
            finally { Directory.Delete(tempPath); }
            Require(!NativeWindow.RegisterTranslationHotkey(probe.Handle, 2, custom) &&
                NativeWindow.RegisterTranslationHotkey(probe.Handle, 3, unwritable),
                "A failed change retains the old native registration and releases the rejected shortcut");
            NativeWindow.UnregisterTranslationHotkey(probe.Handle, 3);
        }
        finally { NativeWindow.UnregisterTranslationHotkey(probe.Handle, probeId); }

        var savedSettings = PetSettings.Load(settingsPath);
        Require(savedSettings.ScreenshotHotkey == custom && savedSettings.Size == 180 && !savedSettings.HideInFullscreen,
            "The new shortcut round-trips without discarding existing preferences");
        using (var reopened = new PetWindow(pack, packFolder, folder, false, true))
        {
            _ = reopened.Handle;
            Require(Field<bool>(reopened, "screenshotHotkeyReady") &&
                Field<ToolStripMenuItem>(reopened, "screenshotMenuItem").ShortcutKeyDisplayString == "Ctrl+Shift+F9",
                "A fresh pet window registers and displays the saved shortcut");
        }

        Keys storedShortcut = custom;
        using var editor = new ScreenshotHotkeyPanel(custom, true, shortcut =>
        {
            if (shortcut == (Keys.Alt | Keys.D3)) return "此组合键被占用。";
            storedShortcut = shortcut;
            return null;
        }) { Size = new Size(460, 212) };
        _ = editor.Handle;
        editor.PerformLayout();
        var input = Field<TextBox>(editor, "field");
        var capture = input.GetType().GetMethod("ProcessCmdKey", Private)!;
        capture.Invoke(input, [new Message(), Keys.Alt | Keys.D3]);
        Require(input.Text == "Alt+3", "The keyboard field records and displays a new combination");
        capture.Invoke(input, [new Message(), Keys.Control | Keys.F12]);
        var status = Field<Label>(editor, "status");
        Require(input.Text == "Alt+3" && status.Text.Contains("不受支持"),
            "An unsupported key leaves the previously recorded combination visible");
        capture.Invoke(input, [new Message(), Keys.Enter]);
        Require(status.Text.Contains("被占用") && storedShortcut == custom && input.Text == "Alt+3",
            "A shortcut conflict is shown inline and preserves the saved key");
        var buttons = editor.Controls.OfType<AppSurface>().Single().Controls.OfType<TableLayoutPanel>().Single()
            .Controls.OfType<FlowLayoutPanel>().Single().Controls.OfType<Button>().ToArray();
        var cancel = buttons.Single(button => button.Text == "取消");
        Call(cancel, "OnClick", EventArgs.Empty);
        Require(input.Text == "Ctrl+Shift+F9" && storedShortcut == custom,
            "Cancel resets the inline draft without changing the saved shortcut");
        var restore = buttons.Single(button => button.Text == "恢复默认");
        Call(restore, "OnClick", EventArgs.Empty);
        Require(input.Text == "Ctrl+Shift+Alt+A", "Restore default puts the original shortcut back in the field");
        capture.Invoke(input, [new Message(), Keys.Enter]);
        Require(!editor.IsDisposed && storedShortcut == TranslationHotkeys.DefaultScreenshot && status.Text.Contains("已保存"),
            "Saving from the shortcut field keeps the editor open and confirms success inline");
        capture.Invoke(input, [new Message(), Keys.Alt | Keys.D3]);
        capture.Invoke(input, [new Message(), Keys.Escape]);
        Require(input.Text == "Ctrl+Shift+Alt+A" && storedShortcut == TranslationHotkeys.DefaultScreenshot,
            "Escape restores the latest saved key without closing the editor");
        Require(status.Height >= status.PreferredHeight && restore.Parent!.ClientRectangle.Contains(restore.Bounds),
            "The shortcut hint and actions fit the inline editor");
        if (artifacts != null)
        {
            Directory.CreateDirectory(artifacts);
            using var bitmap = new Bitmap(editor.Width, editor.Height);
            editor.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            bitmap.Save(Path.Combine(artifacts, "screenshot-hotkey.png"));
        }
    }
}
