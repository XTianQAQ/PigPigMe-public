using System.Text.Json;
using PigPigMe.Core;

namespace PigPigMe.Portable;

public static class TranslationSettings
{
    public static TranslationOptions Load(string folder)
    {
        var path = Path.Combine(folder, "translation.json");
        if (!File.Exists(path)) return new();
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var node = json.RootElement.TryGetProperty("options", out var options) ? options : json.RootElement;
        var loaded = node.Deserialize<TranslationOptions>(PetPack.JsonOptions) ?? throw new InvalidDataException("翻译配置无效。");
        _ = loaded.Endpoint("models"); return loaded;
    }
    public static void Save(string folder, TranslationOptions options)
    {
        _ = options.Endpoint("models"); Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "translation.json");
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(options, PetPack.JsonOptions));
        File.Move(path + ".tmp", path, true);
    }
    public static string Origin(TranslationOptions options) => options.Endpoint("models").GetLeftPart(UriPartial.Authority);
}
