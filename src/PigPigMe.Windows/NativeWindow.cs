using System.ComponentModel;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace PigPigMe.Windows;

internal static class NativeWindow
{
    [StructLayout(LayoutKind.Sequential)] internal struct Point { public int X, Y; public Point(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)] internal struct Size { public int Width, Height; public Size(int w, int h) { Width = w; Height = h; } }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] internal struct Blend { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref Point pos, ref Size size, IntPtr src, ref Point zero, int key, ref Blend blend, int flags);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int count);
    [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr handle);
    [DllImport("user32.dll")] internal static extern int GetGuiResources(IntPtr process, int flag);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    public const int TranslateTextHotkey = 0x5051;
    public const int TranslateScreenshotHotkey = 0x5052;
    public const int AlternateScreenshotHotkey = 0x5053;

    public static bool RegisterTranslationHotkey(IntPtr hwnd, int id, Keys shortcut)
    {
        const uint noRepeat = 0x4000;
        var modifiers = noRepeat;
        if ((shortcut & Keys.Alt) != 0) modifiers |= 0x0001;
        if ((shortcut & Keys.Control) != 0) modifiers |= 0x0002;
        if ((shortcut & Keys.Shift) != 0) modifiers |= 0x0004;
        return RegisterHotKey(hwnd, id, modifiers, (uint)(shortcut & Keys.KeyCode));
    }

    public static void UnregisterTranslationHotkey(IntPtr hwnd, int id) => UnregisterHotKey(hwnd, id);

    public static void ShowWithoutFocus(Form form) => ShowWindow(form.Handle, 4);

    // A non-activating pet must own the foreground before showing a popup;
    // otherwise clicks in another process cannot dismiss that popup normally.
    public static void PrepareContextMenu(Form form) => SetForegroundWindow(form.Handle);
    public static void CompleteContextMenu(Form form)
    {
        if (!form.IsDisposed && form.IsHandleCreated) PostMessage(form.Handle, 0, IntPtr.Zero, IntPtr.Zero);
    }

    public static void Present(Form form, Bitmap bitmap)
    {
        var screen = GetDC(IntPtr.Zero);
        var dc = CreateCompatibleDC(screen);
        var hbitmap = IntPtr.Zero;
        var previous = IntPtr.Zero;
        try
        {
            hbitmap = bitmap.GetHbitmap(Color.FromArgb(0));
            previous = SelectObject(dc, hbitmap);
            var pos = new Point(form.Left, form.Top);
            var size = new Size(bitmap.Width, bitmap.Height);
            var zero = new Point(0, 0);
            var blend = new Blend { Op = 0, Alpha = 255, Format = 1 };
            if (!UpdateLayeredWindow(form.Handle, screen, ref pos, ref size, dc, ref zero, 0, ref blend, 2))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            if (previous != IntPtr.Zero) SelectObject(dc, previous);
            if (hbitmap != IntPtr.Zero) DeleteObject(hbitmap);
            if (dc != IntPtr.Zero) DeleteDC(dc);
            if (screen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screen);
        }
    }

    public static bool IsFullscreen(Form pet)
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero || hwnd == pet.Handle || !GetWindowRect(hwnd, out var r)) return false;
        var cls = new StringBuilder(128);
        GetClassName(hwnd, cls, cls.Capacity);
        if (cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd") return false;
        var bounds = Screen.FromHandle(hwnd).Bounds;
        return Screen.FromHandle(hwnd).DeviceName == Screen.FromControl(pet).DeviceName &&
            r.Left <= bounds.Left && r.Top <= bounds.Top && r.Right >= bounds.Right && r.Bottom >= bounds.Bottom;
    }
}
