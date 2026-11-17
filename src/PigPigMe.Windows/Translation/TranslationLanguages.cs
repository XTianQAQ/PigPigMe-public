using PigPigMe.Core;

namespace PigPigMe.Windows.Translation;

internal static class TranslationLanguages
{
    public const string AutoDetect = "自动识别";
    public static IReadOnlyList<string> Common { get; } = Array.AsReadOnly(new[]
    {
        TranslationOptions.DefaultTargetLanguage, "繁體中文", "English", "日本語", "韩语", "法语", "德语", "西班牙语",
        "葡萄牙语", "意大利语", "俄语", "阿拉伯语", "印地语", "越南语", "泰语"
    });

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
