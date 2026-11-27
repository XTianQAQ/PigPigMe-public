using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using PigPigMe.Core;

namespace PigPigMe.Desktop;

internal sealed class AcceptedPlatformsWindow : Window
{
    private static readonly (JudgePlatform Platform, string Color)[] Palette =
    [
        (JudgePlatform.Nowcoder, "#6563EF"), (JudgePlatform.Codeforces, "#22C55E"),
        (JudgePlatform.Luogu, "#F59E0B"), (JudgePlatform.AtCoder, "#EC4899"), (JudgePlatform.Qoj, "#06B6D4")
    ];

    public AcceptedPlatformsWindow(IReadOnlyDictionary<JudgePlatform, int> counts)
    {
        Title = "总 AC · 平台分布";
        Width = 520;
        Height = 350;
        MinWidth = 390;
        MinHeight = 230;
        Background = Brush.Parse("#202020");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var total = counts.Values.Sum();
        var layout = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("Auto,*") };
        var title = Label("平台过题", 20, "#FAFAFA");
        title.FontWeight = FontWeight.SemiBold;
        layout.Children.Add(title);
        var summary = Label($"共 {total} 题", 17);
        summary.HorizontalAlignment = HorizontalAlignment.Right;
        layout.Children.Add(summary);
        if (total == 0)
        {
            var empty = Label("暂无过题记录", 16);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetRow(empty, 1);
            layout.Children.Add(empty);
        }
        else
        {
            var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 18 };
            var ring = new Canvas { Width = 180, Height = 180 };
            var legend = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 5 };
            double angle = 0;
            foreach (var (platform, color) in Palette.Where(p => counts.GetValueOrDefault(p.Platform) > 0)
                         .OrderByDescending(p => counts[p.Platform]))
            {
                int count = counts[platform];
                var brush = Brush.Parse(color);
                double sweep = 2 * Math.PI * count / total;
                AddArc(ring, brush, angle, sweep, count == total);
                angle += sweep;

                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
                row.Children.Add(new Ellipse { Width = 12, Height = 12, Fill = brush });
                var name = Label(platform == JudgePlatform.Nowcoder ? "NowCoder" : TrainingIdentity.Name(platform), 16);
                Grid.SetColumn(name, 1);
                row.Children.Add(name);
                var value = Label(count.ToString(), 16, "#D4D4D4");
                Grid.SetColumn(value, 2);
                row.Children.Add(value);
                legend.Children.Add(row);
            }
            body.Children.Add(new Viewbox { Child = ring, MaxWidth = 174, MaxHeight = 174, Margin = new Thickness(8) });
            Grid.SetColumn(legend, 1);
            body.Children.Add(legend);
            Grid.SetRow(body, 1);
            layout.Children.Add(body);
        }
        Content = layout;
    }

    private static TextBlock Label(string text, int size, string color = "#ADADAD") =>
        new() { Text = text, FontSize = size, Foreground = Brush.Parse(color), VerticalAlignment = VerticalAlignment.Center };

    private static void AddArc(Canvas ring, IBrush brush, double start, double sweep, bool fullCircle)
    {
        if (fullCircle)
        {
            ring.Children.Add(new Ellipse { Width = 180, Height = 180, Stroke = brush, StrokeThickness = 38 });
            return;
        }

        // Keep even a one-problem platform visible when the total is large.
        var gap = Math.Min(0.045, sweep * 0.2);
        static Point At(double a) => new(90 + 71 * Math.Cos(a), 90 - 71 * Math.Sin(a));
        var arc = new StreamGeometry();
        using (var path = arc.Open())
        {
            path.BeginFigure(At(start + gap / 2), false);
            path.ArcTo(At(start + sweep - gap / 2), new Size(71, 71), 0,
                sweep - gap > Math.PI, SweepDirection.CounterClockwise);
            path.EndFigure(false);
        }
        ring.Children.Add(new Avalonia.Controls.Shapes.Path { Data = arc, Stroke = brush, StrokeThickness = 38 });
    }
}
