namespace PigPigMe.Core;

public sealed class PetEngine
{
    private readonly Dictionary<string, PetAction> actions;
    private readonly Random random;
    private DateTimeOffset expires = DateTimeOffset.MaxValue;
    private DateTimeOffset nextIdle;
    private PetAction current;
    private bool dragging;

    public PetEngine(PetPack pack, DateTimeOffset now, Random? random = null)
    {
        actions = pack.Actions.ToDictionary(a => a.Id, StringComparer.Ordinal);
        this.random = random ?? new Random();
        current = actions["idle"];
        ScheduleIdle(now);
    }

    public PetAction Current => current;
    public PetMode Mode { get; private set; }
    public bool IsDragging => dragging;
    public bool CanWalk => Mode == PetMode.Automatic && !dragging && current.Motion == "walk";
    public event Action<PetAction>? Changed;

    public void SetMode(PetMode mode, DateTimeOffset now)
    {
        Mode = mode;
        if (dragging) return;
        ReturnToBaseline(now);
    }

    public bool React(string actionId, DateTimeOffset now)
    {
        if (!actions.TryGetValue(actionId, out var action)) return false;
        if (dragging || (expires > now && expires != DateTimeOffset.MaxValue && action.Priority < current.Priority))
            return false;
        Change(action, now.AddMilliseconds(action.DurationMs));
        return true;
    }

    public void ExtendReaction(DateTimeOffset now, int durationMs)
    {
        if (dragging || expires == DateTimeOffset.MaxValue) return;
        var until = now.AddMilliseconds(Math.Clamp(durationMs, 0, 300000));
        if (until > expires) expires = until;
    }

    public void BeginDrag(DateTimeOffset now)
    {
        dragging = true;
        Change(actions["drag"], DateTimeOffset.MaxValue);
    }

    public void EndDrag(DateTimeOffset now)
    {
        if (!dragging) return;
        dragging = false;
        ReturnToBaseline(now);
        React("happy", now);
    }

    public void Tick(DateTimeOffset now, bool allowIdleActivities = true)
    {
        if (dragging) return;
        if (now >= expires) ReturnToBaseline(now);
        if (!allowIdleActivities || Mode != PetMode.Automatic || expires != DateTimeOffset.MaxValue || now < nextIdle) return;
        var pool = actions.Values.Where(a => a.Weight > 0).ToArray();
        var total = pool.Sum(a => a.Weight);
        if (total > 0)
        {
            var value = random.Next(total);
            foreach (var action in pool)
            {
                value -= action.Weight;
                if (value < 0) { Change(action, now.AddMilliseconds(action.DurationMs)); break; }
            }
        }
        ScheduleIdle(now);
    }

    // A hidden pet does not wake up and replay overdue events on resume.
    public void Resume(DateTimeOffset now)
    {
        dragging = false;
        ReturnToBaseline(now);
    }

    private void ReturnToBaseline(DateTimeOffset now)
    {
        var id = Mode switch { PetMode.Sleep => "sleep", PetMode.Read => "read", _ => "idle" };
        Change(actions[id], DateTimeOffset.MaxValue);
        ScheduleIdle(now);
    }

    private void ScheduleIdle(DateTimeOffset now) => nextIdle = now.AddSeconds(random.Next(18, 38));

    private void Change(PetAction action, DateTimeOffset until)
    {
        current = action;
        expires = until;
        Changed?.Invoke(action);
    }
}
