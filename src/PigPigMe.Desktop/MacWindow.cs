using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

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

        var behavior = ReadCollectionBehavior(handle, Selector("collectionBehavior"));
        behavior &= ~(canJoinAllSpaces | moveToActiveSpace | fullScreenPrimary | fullScreenNone);
        behavior |= (allSpaces ? canJoinAllSpaces : moveToActiveSpace) | fullScreenAuxiliary;
        if (OperatingSystem.IsMacOSVersionAtLeast(13))
            behavior = (behavior & ~(primary | auxiliary)) | canJoinAllApplications;

        WriteCollectionBehavior(handle, Selector("setCollectionBehavior:"), behavior);
    }

    internal static void Restore(Window window)
    {
        ConfigureSpaces(window, allSpaces: false);
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        if (!window.IsVisible) window.Show();
        window.Activate();
    }

    internal static void StyleMenu(Window owner, ContextMenu menu, bool allSpaces)
    {
        if (!OperatingSystem.IsMacOS()) return;
        menu.Classes.Add("pet-menu");
        menu.AttachedToVisualTree += (_, _) =>
        {
            if (TopLevel.GetTopLevel(menu) is not PopupRoot popup) return;

            // Avalonia creates a new native popup on each open. Set its Spaces behavior before it is shown.
            ConfigureSpaces(popup, allSpaces);
            popup.Background = Brushes.Transparent;
            popup.TransparencyBackgroundFallback = Brushes.Transparent;
            popup.TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
            ClearPopupBackground(popup);
            AttachPopup(owner, popup);
        };
        menu.DetachedFromVisualTree += (_, e) =>
        {
            if (e.Root is PopupRoot popup) DetachPopup(owner, popup);
        };
    }

    private static void AttachPopup(Window owner, PopupRoot popup)
    {
        if (GetHandle(owner) is not { } parent || GetHandle(popup) is not { } child) return;
        // A separately ordered popup may land outside another app's full-screen Space.
        const nint above = 1; // NSWindowAbove
        AddChildWindow(parent, Selector("addChildWindow:ordered:"), child, above);
    }

    private static void DetachPopup(Window owner, PopupRoot popup)
    {
        if (GetHandle(owner) is not { } parent || GetHandle(popup) is not { } child) return;
        if (ReadObject(child, Selector("parentWindow")) == parent)
            SetObject(parent, Selector("removeChildWindow:"), child);
    }

    private static void ClearPopupBackground(PopupRoot popup)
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
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SetActivationPolicy(IntPtr application, IntPtr selector, nint policy);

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
    private static extern nuint ReadCollectionBehavior(IntPtr window, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern void WriteCollectionBehavior(IntPtr window, IntPtr selector, nuint behavior);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool ReadBool(IntPtr window, IntPtr selector);
}
