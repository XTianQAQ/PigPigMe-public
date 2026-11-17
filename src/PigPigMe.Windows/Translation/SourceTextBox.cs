using System.Runtime.InteropServices;

namespace PigPigMe.Windows.Translation;

// Keep native editing, selection and keyboard navigation, with wheel scrolling even without chrome.
internal sealed class SourceTextBox : TextBox
{
    private int wheelRemainder;
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x020A && Multiline && ScrollBars == ScrollBars.None)
        {
            wheelRemainder += (short)(message.WParam.ToInt64() >> 16);
            var notches = wheelRemainder / SystemInformation.MouseWheelScrollDelta;
            wheelRemainder %= SystemInformation.MouseWheelScrollDelta;
            var lines = SystemInformation.MouseWheelScrollLines;
            if (lines < 0) lines = Math.Max(1, ClientSize.Height / Math.Max(1, Font.Height) - 1);
            if (notches != 0 && lines > 0) SendMessage(Handle, 0x00B6, IntPtr.Zero, new IntPtr(-notches * lines));
            message.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref message);
    }
}
