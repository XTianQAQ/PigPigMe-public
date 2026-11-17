using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PigPigMe.Core;

namespace PigPigMe.Windows.Translation;

internal sealed class TranslationStore(string folder)
{
    private string LegacyKeyPath => Path.Combine(folder, "deepseek-key.bin");
    private string SettingsPath => Path.Combine(folder, "translation.json");
    public bool HasKey => ReadSettings()?.ProtectedKey is { Length: > 0 };

    public TranslationOptions LoadOptions() => ReadSettings()?.Options ?? new();

    public void Save(TranslationOptions options, string? newKey)
    {
        var origin = Origin(options);
        var protectedKey = newKey == null ? SavedKeyFor(origin) : ProtectKey(newKey);
        Directory.CreateDirectory(folder);
        var temporary = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var settings = new SavedSettings(options, protectedKey, origin);
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, PetPack.JsonOptions));
            File.Move(temporary, SettingsPath, true);
        }
        finally { File.Delete(temporary); }
    }

    public string ReadKey(TranslationOptions options)
    {
        var encrypted = SavedKeyFor(Origin(options));
        byte[]? plain = null;
        try { plain = WindowsSecret.Unprotect(encrypted); return Encoding.UTF8.GetString(plain); }
        catch (CryptographicException) { throw new TranslationException("无法用当前 Windows 账户解密密钥，请在设置中重新填写。"); }
        finally { if (plain != null) CryptographicOperations.ZeroMemory(plain); }
    }

    private byte[] SavedKeyFor(string origin)
    {
        var saved = ReadSettings();
        if (saved?.ProtectedKey is not { Length: > 0 } key)
            throw new TranslationException("请先在 DeepSeek 设置里填写 API Key。");
        if (!string.Equals(saved.KeyOrigin, origin, StringComparison.Ordinal))
            throw new TranslationException("服务来源已更改，请填写该服务的 API Key。");
        return key;
    }

    private SavedSettings? ReadSettings()
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(SettingsPath));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (root.TryGetProperty("options", out _))
                return root.Deserialize<SavedSettings>(PetPack.JsonOptions);

            // A legacy key can only be reused with the service explicitly named in its settings file.
            if (!root.TryGetProperty("baseUrl", out var address) || address.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(address.GetString())) return null;
            var options = root.Deserialize<TranslationOptions>(PetPack.JsonOptions)!;
            var key = File.Exists(LegacyKeyPath) ? File.ReadAllBytes(LegacyKeyPath) : null;
            return new SavedSettings(options, key, Origin(options));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or TranslationException)
        { return null; }
    }

    private static string Origin(TranslationOptions options) =>
        options.Endpoint("models").GetLeftPart(UriPartial.Authority);

    private static byte[] ProtectKey(string key)
    {
        DeepSeekTranslationService.ValidateKey(key);
        var plain = Encoding.UTF8.GetBytes(key);
        try { return WindowsSecret.Protect(plain); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    private sealed record SavedSettings(TranslationOptions Options, byte[]? ProtectedKey, string? KeyOrigin);
}

internal static class WindowsSecret
{
    [StructLayout(LayoutKind.Sequential)] private struct Blob { public int Length; public IntPtr Data; }
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref Blob input, string description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out Blob output);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr pointer);
    public static byte[] Protect(byte[] bytes) => Transform(bytes, true);
    public static byte[] Unprotect(byte[] bytes) => Transform(bytes, false);

    private static byte[] Transform(byte[] bytes, bool protect)
    {
        var input = new Blob { Length = bytes.Length, Data = Marshal.AllocHGlobal(bytes.Length) };
        Blob output = default;
        try
        {
            Marshal.Copy(bytes, 0, input.Data, bytes.Length);
            var ok = protect ? CryptProtectData(ref input, "PigPigMe DeepSeek", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output)
                : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output);
            if (!ok) throw new CryptographicException("Windows credential encryption failed.");
            var result = new byte[output.Length]; Marshal.Copy(output.Data, result, 0, result.Length); return result;
        }
        finally
        {
            for (int i = 0; i < bytes.Length; i++) Marshal.WriteByte(input.Data, i, 0);
            Marshal.FreeHGlobal(input.Data);
            if (output.Data != IntPtr.Zero)
            {
                if (!protect) for (int i = 0; i < output.Length; i++) Marshal.WriteByte(output.Data, i, 0);
                LocalFree(output.Data);
            }
        }
    }
}
