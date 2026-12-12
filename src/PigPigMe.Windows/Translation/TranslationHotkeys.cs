namespace PigPigMe.Windows.Translation;

internal static class TranslationHotkeys
{
    public const Keys DefaultScreenshot = Keys.Control | Keys.Shift | Keys.Alt | Keys.A;
    public const Keys Text = Keys.Control | Keys.Shift | Keys.Alt | Keys.T;

    public static bool IsSupported(Keys shortcut)
    {
        var modifiers = shortcut & Keys.Modifiers;
        var key = shortcut & Keys.KeyCode;
        return modifiers != Keys.None && (modifiers & ~(Keys.Control | Keys.Shift | Keys.Alt)) == Keys.None &&
            (key is >= Keys.A and <= Keys.Z or (>= Keys.D0 and <= Keys.D9)
                or (>= Keys.NumPad0 and <= Keys.Divide)
                or >= Keys.F1 and <= Keys.F24 or >= Keys.PageUp and <= Keys.Down
                or Keys.Back or Keys.Space or Keys.Insert or Keys.Delete
                or >= Keys.OemSemicolon and <= Keys.Oemtilde or >= Keys.OemOpenBrackets and <= Keys.OemQuotes
                or Keys.OemBackslash) && key != Keys.F12;
    }

    public static string Display(Keys shortcut)
    {
        var key = shortcut & Keys.KeyCode;
        var name = key switch
        {
            >= Keys.D0 and <= Keys.D9 => $"{key - Keys.D0}",
            Keys.OemSemicolon => ";", Keys.Oemplus => "=", Keys.Oemcomma => ",", Keys.OemMinus => "-",
            Keys.OemPeriod => ".", Keys.OemQuestion => "/", Keys.Oemtilde => "`", Keys.OemOpenBrackets => "[",
            Keys.OemCloseBrackets => "]", Keys.OemPipe or Keys.OemBackslash => "\\", Keys.OemQuotes => "'",
            Keys.Back => "Backspace", _ => key.ToString()
        };
        return (shortcut.HasFlag(Keys.Control) ? "Ctrl+" : "") +
            (shortcut.HasFlag(Keys.Shift) ? "Shift+" : "") +
            (shortcut.HasFlag(Keys.Alt) ? "Alt+" : "") + name;
    }
}
