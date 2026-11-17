namespace PigPigMe.Core;

// Time-based scroll interpolation, independent of frame rate and Windows controls.
public sealed class ScrollMotion
{
    private const double Duration = .14;
    private double origin, elapsed;
    public double Position { get; private set; }
    public double Target { get; private set; }
    public double Maximum { get; private set; }
    public bool IsAnimating => Position != Target;

    public void SetRange(double maximum)
    {
        maximum = Math.Max(0, maximum);
        if (Maximum == maximum) return;
        Maximum = maximum;
        Position = Math.Clamp(Position, 0, Maximum);
        Target = Math.Clamp(Target, 0, Maximum);
        origin = Position; elapsed = 0;
    }

    public void MoveTo(double position, bool animate)
    {
        Target = Math.Clamp(position, 0, Maximum);
        origin = Position; elapsed = 0;
        if (!animate) Position = Target;
    }

    public void ScrollBy(double distance, bool animate)
    {
        // Reverse immediately, without first consuming a queue in the old direction.
        var basis = IsAnimating && Math.Sign(distance) != Math.Sign(Target - Position) ? Position : Target;
        MoveTo(basis + distance, animate);
    }

    public void Advance(TimeSpan time)
    {
        if (!IsAnimating || time <= TimeSpan.Zero) return;
        elapsed += time.TotalSeconds;
        var progress = Math.Clamp(elapsed / Duration, 0, 1);
        Position = progress >= 1 ? Target : origin + (Target - origin) * (1 - Math.Pow(1 - progress, 3));
    }
}
