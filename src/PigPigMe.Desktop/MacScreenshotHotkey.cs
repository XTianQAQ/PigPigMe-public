using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace PigPigMe.Desktop;

internal sealed class MacScreenshotHotkey(Action capture) : IDisposable
{
    private const string Carbon = "/System/Library/Frameworks/Carbon.framework/Carbon";
    private const int EventNotHandled = -9874;
    private static readonly EventHandlerCallback Callback = DispatchHotkey;
    private static uint nextId;
    private HotkeyId id;
    private GCHandle context;
    private IntPtr registration, handler;

    public bool IsRegistered => registration != IntPtr.Zero;

    public bool Register(ScreenshotShortcut shortcut)
    {
        if (IsRegistered) return true;
        if (!shortcut.IsValid || shortcut.NativeKey is not { } key) return false;

        // kEventClassKeyboard, kEventHotKeyReleased. The release event avoids key repeat.
        var eventType = new EventType(0x6B657962, 6);
        var target = GetEventDispatcherTarget();
        id = new HotkeyId(0x5069674D, Interlocked.Increment(ref nextId)); // PigM
        context = GCHandle.Alloc(this);
        if (InstallEventHandler(target, Callback, 1, in eventType, GCHandle.ToIntPtr(context), out handler) != 0)
        {
            Dispose();
            return false;
        }

        const uint exclusive = 1;
        if (RegisterEventHotKey(key, shortcut.NativeModifiers, id, target, exclusive, out registration) == 0)
            return true;

        Dispose();
        return false;
    }

    private static int DispatchHotkey(IntPtr next, IntPtr macEvent, IntPtr context)
        => ((MacScreenshotHotkey)GCHandle.FromIntPtr(context).Target!).OnHotkey(macEvent);

    private int OnHotkey(IntPtr macEvent)
    {
        // kEventParamDirectObject ('----'), typeEventHotKeyID ('hkid').
        if (GetEventParameter(macEvent, 0x2D2D2D2D, 0x686B6964, IntPtr.Zero, 8, IntPtr.Zero, out var received) != 0 || received != id)
            return EventNotHandled;

        Dispatcher.UIThread.Post(() => { if (IsRegistered && id == received) capture(); });
        return 0;
    }

    public void Dispose()
    {
        if (registration != IntPtr.Zero) UnregisterEventHotKey(registration);
        if (handler != IntPtr.Zero) RemoveEventHandler(handler);
        registration = handler = IntPtr.Zero;
        if (context.IsAllocated) context.Free();
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct EventType(uint Class, uint Kind);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct HotkeyId(uint Signature, uint Id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int EventHandlerCallback(IntPtr next, IntPtr macEvent, IntPtr context);

    [DllImport(Carbon)] private static extern IntPtr GetEventDispatcherTarget();
    [DllImport(Carbon)] private static extern int InstallEventHandler(IntPtr target, EventHandlerCallback callback,
        uint count, in EventType eventType, IntPtr context, out IntPtr handler);
    [DllImport(Carbon)] private static extern int RemoveEventHandler(IntPtr handler);
    [DllImport(Carbon)] private static extern int RegisterEventHotKey(uint key, uint modifiers, HotkeyId id,
        IntPtr target, uint options, out IntPtr registration);
    [DllImport(Carbon)] private static extern int UnregisterEventHotKey(IntPtr registration);
    [DllImport(Carbon)] private static extern int GetEventParameter(IntPtr macEvent, uint name, uint type,
        IntPtr actualType, uint size, IntPtr actualSize, out HotkeyId id);
}
