using PigPigMe.Core;
namespace PigPigMe.Windows.Translation;

// Reading and screenshot rendering use the same palette as the rest of PigPigMe.
internal static class TranslationTheme
{
    public static Color Background => AppTheme.Background;
    public static Color Surface => AppTheme.Surface;
    public static Color Text => AppTheme.Text;
    public static Color Muted => AppTheme.Muted;
    public static Color Border => AppTheme.Border;
    public static Color Accent => AppTheme.Accent;
    public static Color Rgb(int rgb) => AppTheme.Rgb(rgb);
    public static void Apply(Control root) => AppTheme.Apply(root);
    public static void ApplyMenu(ContextMenuStrip menu) => AppTheme.Menu(menu);
    public static void PrimaryButton(AppButton button) => button.Primary = true;
}