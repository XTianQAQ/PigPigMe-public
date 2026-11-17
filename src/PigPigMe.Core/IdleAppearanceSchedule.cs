namespace PigPigMe.Core;

public sealed record IdleImageSet(string? Primary, IReadOnlyList<string> Variations);

// Uses the host's monotonic clock. Files are only decoded when actually selected.
public sealed class IdleAppearanceSchedule(Random? random = null)
{
    private readonly Random random = random ?? new Random();
    private IdleImageSet images = new(null, Array.Empty<string>());
    private TimeSpan expires = TimeSpan.MaxValue;
    public static readonly TimeSpan StaticDuration = TimeSpan.FromMinutes(10);
    public string? File { get; private set; }
    public bool IsVariation { get; private set; }
    public bool IsAnimation { get; private set; }
    public TimeSpan NextOccasion { get; private set; } = TimeSpan.MaxValue;
    public TimeSpan Expires => expires;

    public void Configure(IdleImageSet images, TimeSpan now)
    {
        this.images = images;
        ReturnToPrimary(now);
    }

    public bool Update(TimeSpan now, bool canStart)
    {
        if (IsVariation)
        {
            if (!IsAnimation && now >= expires) { ReturnToPrimary(now); return true; }
            return false;
        }
        if (now < NextOccasion) return false;
        if (!canStart) { Schedule(now); return false; }
        if (images.Variations.Count == 0) return false;
        return StartVariation(images.Variations[random.Next(images.Variations.Count)], now);
    }

    public bool StartVariation(string file, TimeSpan now)
    {
        if (!images.Variations.Contains(file, StringComparer.OrdinalIgnoreCase)) return false;
        File = file; IsVariation = true; IsAnimation = false;
        expires = now + StaticDuration;
        return true;
    }

    public void Decoded(bool animated)
    {
        if (!IsVariation) return;
        IsAnimation = animated;
        if (animated) expires = TimeSpan.MaxValue;
    }

    public bool CompleteAnimation(TimeSpan now)
    {
        if (!IsVariation || !IsAnimation) return false;
        ReturnToPrimary(now);
        return true;
    }

    // An interrupted GIF does not restart. Static variations retain their deadline.
    public void Interrupt(TimeSpan now)
    {
        if (IsVariation && IsAnimation) ReturnToPrimary(now);
    }

    private void ReturnToPrimary(TimeSpan now)
    {
        File = images.Primary; IsVariation = false; IsAnimation = false; expires = TimeSpan.MaxValue;
        Schedule(now);
    }

    private void Schedule(TimeSpan now) => NextOccasion = images.Variations.Count == 0
        ? TimeSpan.MaxValue : now + TimeSpan.FromSeconds(random.Next(20 * 60, 40 * 60 + 1));
}
