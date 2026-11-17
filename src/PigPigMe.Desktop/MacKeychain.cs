using System.Runtime.InteropServices;
using System.Text;
namespace PigPigMe.Desktop;

// Use the user's login Keychain; API keys never enter process arguments, JSON, or logs.
internal static class MacKeychain
{
    private const string Framework = "/System/Library/Frameworks/Security.framework/Security";
    private static readonly byte[] Service = Encoding.UTF8.GetBytes("PigPigMe.DeepSeek");
    [DllImport(Framework)] private static extern int SecKeychainFindGenericPassword(IntPtr keychain, uint serviceLength, byte[] service,
        uint accountLength, byte[] account, out uint length, out IntPtr password, out IntPtr item);
    [DllImport(Framework)] private static extern int SecKeychainAddGenericPassword(IntPtr keychain, uint serviceLength, byte[] service,
        uint accountLength, byte[] account, uint length, byte[] password, out IntPtr item);
    [DllImport(Framework)] private static extern int SecKeychainItemModifyAttributesAndData(IntPtr item, IntPtr attributes, uint length, byte[] data);
    [DllImport(Framework)] private static extern int SecKeychainItemFreeContent(IntPtr attributes, IntPtr data);
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")] private static extern void CFRelease(IntPtr value);
    private static readonly Dictionary<string, string> PreviewKeys = [];
    public static string Read(string origin)
    {
        if (!OperatingSystem.IsMacOS()) return PreviewKeys.GetValueOrDefault(origin) ?? throw new InvalidOperationException("请先配置 API 密钥（Windows 预览仅保存在内存）。");
        var account = Encoding.UTF8.GetBytes(origin);
        var status = SecKeychainFindGenericPassword(IntPtr.Zero, (uint)Service.Length, Service, (uint)account.Length, account, out var length, out var data, out var item);
        try
        {
            if (status != 0) throw new InvalidOperationException("请在 DeepSeek 设置重新填写密钥，或允许访问登录钥匙串。");
            var bytes = new byte[checked((int)length)];
            try { Marshal.Copy(data, bytes, 0, bytes.Length); return Encoding.UTF8.GetString(bytes); }
            finally { Array.Clear(bytes); }
        }
        finally { if (data != IntPtr.Zero) SecKeychainItemFreeContent(IntPtr.Zero, data); if (item != IntPtr.Zero) CFRelease(item); }
    }
    public static void Save(string origin, string key)
    {
        PigPigMe.Core.DeepSeekTranslationService.ValidateKey(key);
        if (!OperatingSystem.IsMacOS()) { PreviewKeys[origin] = key; return; }
        var account = Encoding.UTF8.GetBytes(origin); var bytes = Encoding.UTF8.GetBytes(key);
        IntPtr item = IntPtr.Zero, data = IntPtr.Zero;
        try
        {
            var found = SecKeychainFindGenericPassword(IntPtr.Zero, (uint)Service.Length, Service, (uint)account.Length, account, out _, out data, out item);
            var status = found == -25300
                ? SecKeychainAddGenericPassword(IntPtr.Zero, (uint)Service.Length, Service, (uint)account.Length, account, (uint)bytes.Length, bytes, out item)
                : found == 0 ? SecKeychainItemModifyAttributesAndData(item, IntPtr.Zero, (uint)bytes.Length, bytes) : found;
            if (status != 0) throw new InvalidOperationException("无法保存到登录钥匙串，请检查钥匙串访问权限。");
        }
        finally { Array.Clear(bytes); if (data != IntPtr.Zero) SecKeychainItemFreeContent(IntPtr.Zero, data); if (item != IntPtr.Zero) CFRelease(item); }
    }
}
