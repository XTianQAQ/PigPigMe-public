using System.Text.Json;
using Avalonia.Input;

namespace PigPigMe.Desktop;

internal sealed record ScreenshotShortcut(PhysicalKey Key, KeyModifiers Modifiers)
{
    public static ScreenshotShortcut Default { get; } = new(PhysicalKey.Z, KeyModifiers.Meta);

    // Carbon's ANSI virtual key codes, in alphabetic and numeric order.
    private static readonly uint[] Letters = [0, 11, 8, 2, 14, 3, 5, 4, 34, 38, 40, 37, 46, 45, 31, 35, 12, 15, 1, 17, 32, 9, 13, 7, 16, 6];
    private static readonly uint[] Digits = [29, 18, 19, 20, 21, 23, 22, 26, 28, 25];
    private static readonly uint[] FunctionKeys = [122, 120, 99, 118, 96, 97, 98, 100, 101, 109, 103, 111];
    private const KeyModifiers Required = KeyModifiers.Meta | KeyModifiers.Control | KeyModifiers.Alt;
    private const KeyModifiers Allowed = Required | KeyModifiers.Shift;

    public uint? NativeKey => Key switch
    {
        >= PhysicalKey.A and <= PhysicalKey.Z => Letters[Key - PhysicalKey.A],
        >= PhysicalKey.Digit0 and <= PhysicalKey.Digit9 => Digits[Key - PhysicalKey.Digit0],
        >= PhysicalKey.F1 and <= PhysicalKey.F12 => FunctionKeys[Key - PhysicalKey.F1],
        _ => null
    };

    public uint NativeModifiers => Flag(KeyModifiers.Meta, 8) | Flag(KeyModifiers.Shift, 9) |
        Flag(KeyModifiers.Alt, 11) | Flag(KeyModifiers.Control, 12);

    private uint Flag(KeyModifiers modifier, int bit) => Modifiers.HasFlag(modifier) ? 1u << bit : 0;

    public bool IsValid => NativeKey.HasValue && (Modifiers & Required) != 0 && (Modifiers & ~Allowed) == 0;

    public string Label => (Modifiers.HasFlag(KeyModifiers.Control) ? "⌃" : "") +
        (Modifiers.HasFlag(KeyModifiers.Alt) ? "⌥" : "") +
        (Modifiers.HasFlag(KeyModifiers.Shift) ? "⇧" : "") +
        (Modifiers.HasFlag(KeyModifiers.Meta) ? "⌘" : "") +
        (Key is >= PhysicalKey.Digit0 and <= PhysicalKey.Digit9 ? (Key - PhysicalKey.Digit0).ToString() : Key.ToString());

    public static ScreenshotShortcut Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<ScreenshotShortcut>(File.ReadAllText(path)) is { IsValid: true } saved)
                return saved;
        }
        catch (JsonException) { }
        catch (IOException) { }
        return Default;
    }

    public void Save(string path)
    {
        var temp = path + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(new { Key, Modifiers }));
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }
}
