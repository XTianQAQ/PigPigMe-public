namespace PigPigMe.Core;

public interface IPetFeature : IDisposable
{
    string Id { get; }
    void Activate(FeatureContext context);
}

public sealed record FeatureContext(PetEventBus Events, PetEngine Pet, Func<DateTimeOffset> Now);

// Factories are cheap; a module is not constructed until its command is used.
// New OCR/network features can be registered here without loading them at startup.
public sealed class FeatureHost(FeatureContext context) : IDisposable
{
    private readonly Dictionary<string, Func<IPetFeature>> factories = [];
    private readonly Dictionary<string, IPetFeature> active = [];
    public int ActiveCount => active.Count;
    public void Register(string id, Func<IPetFeature> factory) => factories.Add(id, factory);

    public void Enable(string id)
    {
        if (active.ContainsKey(id)) return;
        if (!factories.TryGetValue(id, out var factory)) throw new InvalidOperationException("未知功能：" + id);
        var feature = factory();
        try { feature.Activate(context); active.Add(id, feature); }
        catch { feature.Dispose(); throw; }
    }

    public void Disable(string id)
    {
        if (active.Remove(id, out var feature)) feature.Dispose();
    }

    public void Dispose()
    {
        foreach (var feature in active.Values) feature.Dispose();
        active.Clear();
    }
}

public sealed class InteractionFeature : IPetFeature
{
    private readonly List<IDisposable> subscriptions = [];
    private DateTimeOffset lastClick;
    private int clicks;
    public string Id => "interaction";

    public void Activate(FeatureContext context)
    {
        subscriptions.Add(context.Events.Subscribe("interaction.click", _ =>
        {
            var now = context.Now();
            clicks = now - lastClick < TimeSpan.FromSeconds(1.3) ? Math.Min(clicks + 1, 10) : 1;
            lastClick = now;
            if (clicks < 10) context.Pet.React("happy", now);
            else if (clicks == 10) context.Pet.React("grumpy", now);
        }));
        subscriptions.Add(context.Events.Subscribe("interaction.drag.start", _ => { clicks = 0; lastClick = default; context.Pet.BeginDrag(context.Now()); }));
        subscriptions.Add(context.Events.Subscribe("interaction.drag.end", _ => context.Pet.EndDrag(context.Now())));
        subscriptions.Add(context.Events.Subscribe("interaction.mouse.idle", _ =>
        {
            if (context.Pet.Mode is PetMode.Automatic or PetMode.Stay) context.Pet.React("mouse-idle", context.Now());
        }));
    }

    public void Dispose()
    {
        foreach (var item in subscriptions) item.Dispose();
        subscriptions.Clear();
    }
}

// This is a reaction adapter, not an online-judge monitor. A later browser/local
// adapter can publish the same event without changing rendering or pet behavior.
public sealed class JudgeReactionFeature : IPetFeature
{
    private IDisposable? subscription;
    public string Id => "judge-reactions";
    public void Activate(FeatureContext context) => subscription = context.Events.Subscribe("judge.result", e =>
    {
        var action = e.Value?.ToUpperInvariant() switch { "AC" => "ac", "WA" => "wa", "TLE" => "tle", "RE" => "re", _ => null };
        if (action != null) context.Pet.React(action, context.Now());
    });
    public void Dispose() { subscription?.Dispose(); subscription = null; }
}
