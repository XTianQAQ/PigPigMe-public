using PigPigMe.Core;

namespace PigPigMe.Windows.Translation;

internal static class TranslationLanguages
{
    public const string DefaultSource = "英语";

    public static IReadOnlyList<string> Supported { get; } = Array.AsReadOnly(new[]
    {
        TranslationOptions.DefaultTargetLanguage, DefaultSource, "俄语", "法语"
    });

    public static string NormalizeTarget(string? language) => language?.Trim().ToLowerInvariant() switch
    {
        "英语" or "english" => DefaultSource,
        "俄语" or "russian" => "俄语",
        "法语" or "french" => "法语",
        _ => TranslationOptions.DefaultTargetLanguage
    };
}
