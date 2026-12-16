using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform;

namespace PigPigMe.Desktop;

// A native child must stay inside the viewport. WebKit handles scrolling, text
// selection and reflow when the translation pane changes size.
internal sealed class MacMathView(string html) : NativeControlHost
{
    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent) =>
        new PlatformHandle(MacWindow.CreateMathView(html), "NSView");

    protected override void DestroyNativeControlCore(IPlatformHandle control) =>
        MacWindow.ReleaseMathView(control.Handle);
}

internal static partial class MacWindow
{
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativeRect(double X, double Y, double Width, double Height);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void SetObject(nint receiver, nint selector, nint value);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint MakeString(nint receiver, nint selector, string value);

    private static readonly Lazy<nint> WebKit = new(() =>
        NativeLibrary.Load("/System/Library/Frameworks/WebKit.framework/WebKit"));

    internal static nint CreateMathView(string html)
    {
        _ = WebKit.Value;
        var configuration = ReadObject(Class("WKWebViewConfiguration"), Selector("new"));
        var store = ReadObject(Class("WKWebsiteDataStore"), Selector("nonPersistentDataStore"));
        SetObject(configuration, Selector("setWebsiteDataStore:"), store);
        var view = InitWebView(ReadObject(Class("WKWebView"), Selector("alloc")),
            Selector("initWithFrame:configuration:"), default, configuration);
        SendVoid(configuration, Selector("release"));
        var content = MakeString(Class("NSString"), Selector("stringWithUTF8String:"), html);
        LoadHtml(view, Selector("loadHTMLString:baseURL:"), content, 0);
        return view;
    }

    internal static void ReleaseMathView(nint view)
    {
        SendVoid(view, Selector("stopLoading"));
        SendVoid(view, Selector("release"));
    }

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint InitWebView(nint receiver, nint selector, NativeRect frame, nint configuration);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint LoadHtml(nint receiver, nint selector, nint content, nint baseUrl);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void SendVoid(nint receiver, nint selector);
}
