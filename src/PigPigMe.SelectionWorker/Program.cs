using System.Text;
using System.Windows.Automation;

namespace PigPigMe.SelectionWorker;

internal static class Program
{
    [MTAThread]
    private static int Main()
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        try
        {
            var focused = AutomationElement.FocusedElement;
            for (var depth = 0; focused != null && depth < 5; depth++)
            {
                if (focused.Current.IsPassword) return 0;
                if (focused.TryGetCurrentPattern(TextPattern.Pattern, out var pattern))
                {
                    var text = string.Join("\n", ((TextPattern)pattern).GetSelection().Select(r => r.GetText(40000)));
                    if (!string.IsNullOrWhiteSpace(text)) { Console.Write(text[..Math.Min(text.Length, 40000)]); return 0; }
                }
                focused = TreeWalker.ControlViewWalker.GetParent(focused);
            }
        }
        catch { /* Selection availability varies by application; never dump document content or provider errors. */ }
        return 0;
    }
}
