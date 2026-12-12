using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace PigPigMe.Desktop;

internal static class MacWindow
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    internal static void SetDockIconVisible(bool visible)
    {
        if (!OperatingSystem.IsMacOS()) return;

        const nint regular = 0;
        const nint accessory = 1;
        var application = ReadObject(Class("NSApplication"), Selector("sharedApplication"));
        SetActivationPolicy(application, Selector("setActivationPolicy:"), visible ? regular : accessory);
    }

    internal static void ConfigureSpaces(TopLevel window, bool allSpaces)
    {
        if (GetHandle(window) is not { } handle) return;

        const nuint canJoinAllSpaces = 1 << 0;
        const nuint moveToActiveSpace = 1 << 1;
        const nuint fullScreenPrimary = 1 << 7;
        const nuint fullScreenAuxiliary = 1 << 8;
        const nuint fullScreenNone = 1 << 9;
        const nuint primary = 1 << 16;
        const nuint auxiliary = 1 << 17;
        const nuint canJoinAllApplications = 1 << 18;

        var behavior = ReadUnsigned(handle, Selector("collectionBehavior"));
        behavior &= ~(canJoinAllSpaces | moveToActiveSpace | fullScreenPrimary | fullScreenNone);
        behavior |= (allSpaces ? canJoinAllSpaces : moveToActiveSpace) | fullScreenAuxiliary;
        if (OperatingSystem.IsMacOSVersionAtLeast(13))
            behavior = (behavior & ~(primary | auxiliary)) | canJoinAllApplications;

        WriteCollectionBehavior(handle, Selector("setCollectionBehavior:"), behavior);
    }

    internal static void AttachPopup(Window owner, PopupRoot popup)
    {
        if (GetHandle(owner) is not { } parent || GetHandle(popup) is not { } child) return;
        // A separately ordered popup may land outside another app's full-screen Space.
        const nint above = 1; // NSWindowAbove
        AddChildWindow(parent, Selector("addChildWindow:ordered:"), child, above);
    }

    internal static void DetachPopup(Window owner, PopupRoot popup)
    {
        if (GetHandle(owner) is not { } parent || GetHandle(popup) is not { } child) return;
        if (ReadObject(child, Selector("parentWindow")) == parent)
            SetObject(parent, Selector("removeChildWindow:"), child);
    }

    internal static void ClearPopupBackground(PopupRoot popup)
    {
        if (GetHandle(popup) is not { } window) return;
        // The native popup can report no transparency support and retain its system background.
        var clear = ReadObject(Class("NSColor"), Selector("clearColor"));
        SetBool(window, Selector("setOpaque:"), false);
        SetObject(window, Selector("setBackgroundColor:"), clear);
    }

    // AppKit keeps these coordinates in desktop points across displays with different scales.
    internal static Point PointerPosition => ReadPoint(Class("NSEvent"), Selector("mouseLocation")).ToPoint();

    internal static Point FrameOrigin(IntPtr window) =>
        ConvertPoint(window, Selector("convertPointToScreen:"), default).ToPoint();

    internal static void SetFrameOrigin(IntPtr window, Point origin) =>
        WritePoint(window, Selector("setFrameOrigin:"), new NativePoint(origin.X, origin.Y));

    internal static bool IsOnActiveSpace(Window window) =>
        GetHandle(window) is not { } handle || ReadBool(handle, Selector("isOnActiveSpace"));

    private static bool HasFullScreenWindow(PixelRect screen, PixelRect workArea)
    {
        const uint onScreenOnly = 1;
        const uint excludeDesktop = 1 << 4;
        var windows = CGWindowListCopyWindowInfo(onScreenOnly | excludeDesktop, 0);
        if (windows == IntPtr.Zero) return false;
        try
        {
            var boundsKey = MakeString(Class("NSString"), Selector("stringWithUTF8String:"), "kCGWindowBounds");
            var layerKey = MakeString(Class("NSString"), Selector("stringWithUTF8String:"), "kCGWindowLayer");
            var count = ReadUnsigned(windows, Selector("count"));
            for (nuint i = 0; i < count; i++)
            {
                var info = Lookup(windows, Selector("objectAtIndex:"), (nint)i);
                var layer = Lookup(info, Selector("objectForKey:"), layerKey);
                if (ReadUnsigned(layer, Selector("unsignedIntegerValue")) != 0) continue;
                var bounds = Lookup(info, Selector("objectForKey:"), boundsKey);
                if (bounds == IntPtr.Zero || !CGRectMakeWithDictionaryRepresentation(bounds, out var frame)) continue;
                // A full-screen app may start below the camera housing on a MacBook.
                if (frame.X == screen.X && frame.Width == screen.Width &&
                    frame.Y >= screen.Y && frame.Y <= workArea.Y && frame.Y + frame.Height == screen.Bottom)
                    return true;
            }
            return false;
        }
        finally { CFRelease(windows); }
    }

    internal static void ShowOnCurrentSpace(Window window)
    {
        if (GetHandle(window) is not { } handle)
        {
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Show();
            window.Activate();
            return;
        }

        var pointer = PointerPosition;
        var screen = window.Screens.ScreenFromPoint(new PixelPoint((int)pointer.X,
            (window.Screens.Primary?.Bounds.Height ?? 0) - (int)pointer.Y));
        var fullScreen = screen != null && HasFullScreenWindow(screen.Bounds, screen.WorkingArea);
        ConfigureSpaces(window, allSpaces: false);
        window.Topmost = fullScreen;
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        // Move the existing window before activation can switch to its former Space.
        ShowWithoutActivation(window);
        SetObject(handle, Selector("orderFront:"), IntPtr.Zero);
        window.Activate();
        // Promoting an accessory app to a Dock app takes macOS out of the full-screen Space.
        if (!fullScreen) SetDockIconVisible(true);
    }

    internal static void ShowWithoutActivation(Window window)
    {
        var previous = window.ShowActivated;
        window.ShowActivated = false;
        try { window.Show(); }
        finally { window.ShowActivated = previous; }
    }

    internal static IntPtr? GetHandle(TopLevel window) =>
        OperatingSystem.IsMacOS() &&
        window.TryGetPlatformHandle() is { HandleDescriptor: "NSWindow", Handle: var handle } &&
        handle != IntPtr.Zero ? handle : null;

    [DllImport(ObjC, EntryPoint = "sel_registerName")]
    private static extern IntPtr Selector(string name);

    [DllImport(ObjC, EntryPoint = "objc_getClass")]
    private static extern IntPtr Class(string name);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr ReadObject(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr MakeString(IntPtr receiver, IntPtr selector, string value);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Lookup(IntPtr receiver, IntPtr selector, nint key);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativeRect(double X, double Y, double Width, double Height);

    [DllImport(CoreGraphics)]
    private static extern IntPtr CGWindowListCopyWindowInfo(uint options, uint relativeToWindow);

    [DllImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGRectMakeWithDictionaryRepresentation(IntPtr bounds, out NativeRect rect);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(IntPtr value);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SetActivationPolicy(IntPtr application, IntPtr selector, nint policy);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void SetObject(IntPtr receiver, IntPtr selector, IntPtr value);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void SetBool(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool value);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void AddChildWindow(IntPtr parent, IntPtr selector, IntPtr child, nint order);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NativePoint(double x, double y)
    {
        private readonly double X = x;
        private readonly double Y = y;

        internal Point ToPoint() => new(X, Y);
    }

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern NativePoint ReadPoint(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern NativePoint ConvertPoint(IntPtr window, IntPtr selector, NativePoint point);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void WritePoint(IntPtr window, IntPtr selector, NativePoint point);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nuint ReadUnsigned(IntPtr receiver, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void WriteCollectionBehavior(IntPtr window, IntPtr selector, nuint behavior);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool ReadBool(IntPtr window, IntPtr selector);
}
