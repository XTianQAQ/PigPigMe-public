using PigPigMe.Core;

namespace PigPigMe.Windows.Translation;

internal static class TranslationLanguages
{
    public const string AutoDetect = "自动识别";
    public static IReadOnlyList<string> Common => TranslationOptions.CommonTargetLanguages;

    public static void SelectTarget(AppSelect selector, string? language)
    {
        if (string.IsNullOrWhiteSpace(language) || language.Length > 100)
            language = TranslationOptions.DefaultTargetLanguage;
        var index = selector.Items.IndexOf(language);
        if (index < 0)
        {
            index = selector.Items.Count;
            selector.Items.Add(language);
        }
        selector.SelectedIndex = index;
    }
}
