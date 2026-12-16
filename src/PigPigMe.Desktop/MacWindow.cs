using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;

namespace PigPigMe.Desktop;

internal static partial class MacWindow
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    internal static void SetDockIconVisible(bool visible)
    {
        if (!OperatingSystem.IsMacOS()) return;

        const nint regular = 0;
        const nint accessory = 1;
        var application = ReadObject(Class("NSApplication"), Selector("sharedApplication"));
        SetActivationPolicy(application, Selector("setActivationPolicy:"), visible ? regular : accessory);
    }

    internal static void ConfigureSpaces(Window window, bool allSpaces)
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

        var behavior = ReadCollectionBehavior(handle, Selector("collectionBehavior"));
        behavior &= ~(canJoinAllSpaces | moveToActiveSpace | fullScreenPrimary | fullScreenNone);
        behavior |= (allSpaces ? canJoinAllSpaces : moveToActiveSpace) | fullScreenAuxiliary;
        if (OperatingSystem.IsMacOSVersionAtLeast(13))
            behavior = (behavior & ~(primary | auxiliary)) | canJoinAllApplications;

        WriteCollectionBehavior(handle, Selector("setCollectionBehavior:"), behavior);
    }

    // AppKit keeps these coordinates in desktop points across displays with different scales.
    internal static Point PointerPosition => ReadPoint(Class("NSEvent"), Selector("mouseLocation")).ToPoint();

    internal static Point FrameOrigin(IntPtr window) =>
        ConvertPoint(window, Selector("convertPointToScreen:"), default).ToPoint();

    internal static void SetFrameOrigin(IntPtr window, Point origin) =>
        WritePoint(window, Selector("setFrameOrigin:"), new NativePoint(origin.X, origin.Y));

    internal static bool IsOnActiveSpace(Window window) =>
        GetHandle(window) is not { } handle || ReadBool(handle, Selector("isOnActiveSpace"));

    internal static void ShowWithoutActivation(Window window)
    {
        var previous = window.ShowActivated;
        window.ShowActivated = false;
        try { window.Show(); }
        finally { window.ShowActivated = previous; }
    }

    internal static IntPtr? GetHandle(Window window) =>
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
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SetActivationPolicy(IntPtr application, IntPtr selector, nint policy);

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
    private static extern nuint ReadCollectionBehavior(IntPtr window, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void WriteCollectionBehavior(IntPtr window, IntPtr selector, nuint behavior);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool ReadBool(IntPtr window, IntPtr selector);
}
