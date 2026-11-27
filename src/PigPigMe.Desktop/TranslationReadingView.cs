using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using PigPigMe.Core;

namespace PigPigMe.Desktop;

internal sealed class TranslationReadingView : SelectableTextBlock
{
    private static readonly FontFamily MathFont = new("STIX Two Math, Times New Roman, serif");
    private static readonly FontFamily CodeFont = new("Menlo, Consolas, monospace");
    private static readonly IBrush CodeBackground = Brush(ReadingAppearance.Surface);
    private static readonly IBrush QuoteForeground = Brush(ReadingAppearance.MutedText);

    public TranslationReadingView()
    {
        FontSize = Points(ReadingAppearance.BodyHalfPoints);
        TextWrapping = TextWrapping.Wrap;
        LineSpacing = 5;
        Focusable = true;
    }

    public void ShowDocument(ReadableTranslation document)
    {
        ClearSelection();
        var inlines = Inlines!;
        inlines.Clear();

        foreach (var span in document.Spans)
        {
            if (span.Style is ReadingStyle.ParagraphBreak or ReadingStyle.LineBreak)
                inlines.Add(new LineBreak());
            else
                inlines.Add(CreateRun(span));
        }
    }

    private static Run CreateRun(ReadingSpan span)
    {
        var style = span.Style;
        var run = new Run(span.Text);
        if (style.HasFlag(ReadingStyle.Math))
        {
            run.FontFamily = MathFont;
            run.FontSize = Points(ReadingAppearance.MathHalfPoints);
        }
        if (style.HasFlag(ReadingStyle.Code))
        {
            run.FontFamily = CodeFont;
            run.FontSize = Points(ReadingAppearance.CodeHalfPoints);
            run.Background = CodeBackground;
        }
        if (style.HasFlag(ReadingStyle.Quote)) run.Foreground = QuoteForeground;
        if (span.HeadingLevel > 0) run.FontSize = Points(Math.Max(28, 38 - span.HeadingLevel * 2));
        if (span.HeadingLevel > 0 || style.HasFlag(ReadingStyle.Bold)) run.FontWeight = FontWeight.Bold;
        if (style.HasFlag(ReadingStyle.Italic)) run.FontStyle = FontStyle.Italic;
        if ((style & (ReadingStyle.Superscript | ReadingStyle.Subscript)) != 0)
        {
            run.FontSize = Points(ReadingAppearance.ScriptHalfPoints);
            run.BaselineAlignment = style.HasFlag(ReadingStyle.Superscript) ? BaselineAlignment.Superscript : BaselineAlignment.Subscript;
        }
        return run;
    }

    private static double Points(int halfPoints) => halfPoints * 2.0 / 3;
    private static SolidColorBrush Brush(int rgb) => new(Color.FromUInt32(0xFF000000u | (uint)rgb));
}
