using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace PigPigMe.Desktop;

internal sealed class DeadlineWheel : Canvas
{
    private const int RowHeight = 36;
    private readonly Func<int, string> format;
    private readonly int minimum;
    private int maximum;
    private double position;
    private readonly TextBlock[] labels = new TextBlock[7];
    private readonly DispatcherTimer settle = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private Point? press;
    private double start;
    private bool dragged;
    public int Value => (int)Math.Round(position);
    public event Action? Changed;

    public DeadlineWheel(int min, int max, int value, Func<int, string>? format = null)
    {
        this.format = format ?? (number => number.ToString("00"));
        minimum = min;
        maximum = max;
        Width = 80;
        Height = RowHeight * 5;
        ClipToBounds = Focusable = true;
        Background = Brushes.Transparent;
        var band = new Border { Width = Width, Height = RowHeight, Background = Brush.Parse("#384651"), CornerRadius = new CornerRadius(4) };
        SetTop(band, 2 * RowHeight);
        Children.Add(band);
        for (int i = 0; i < labels.Length; i++)
        {
            labels[i] = new TextBlock { Width = Width, TextAlignment = TextAlignment.Center, IsHitTestVisible = false };
            Children.Add(labels[i]);
        }
        Move(value);
        settle.Tick += (_, _) => { settle.Stop(); Move(Value); };
        DetachedFromVisualTree += (_, _) => settle.Stop();
    }

    public void SetMaximum(int max)
    {
        maximum = max;
        Move(position);
    }

    private void Move(double next)
    {
        int old = Value;
        position = Math.Clamp(next, minimum, maximum);
        for (int i = 0; i < labels.Length; i++)
        {
            int number = (int)Math.Floor(position) + i - 3;
            labels[i].Text = number >= minimum && number <= maximum ? format(number) : "";
            labels[i].Opacity = number == Value ? 1 : 0.68;
            SetTop(labels[i], (2 + number - position) * RowHeight + 7);
        }
        if (old != Value) Changed?.Invoke();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        Move(position - e.Delta.Y);
        settle.Stop();
        settle.Start();
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        settle.Stop();
        Focus();
        press = e.GetPosition(this);
        start = position;
        dragged = false;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (press is not { } origin) return;
        double distance = origin.Y - e.GetPosition(this).Y;
        dragged |= Math.Abs(distance) > 3;
        Move(start + distance / RowHeight);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (press is null) return;
        Move(dragged ? Value : Math.Round(start + e.GetPosition(this).Y / RowHeight - 2.5, MidpointRounding.AwayFromZero));
        press = null;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        press = null;
        Move(Value);
        base.OnPointerCaptureLost(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Up or Key.Down)
        {
            Move(Value + (e.Key == Key.Up ? -1 : 1));
            e.Handled = true;
        }
        else base.OnKeyDown(e);
    }
}
