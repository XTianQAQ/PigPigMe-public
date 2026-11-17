namespace PigPigMe.Core;

public sealed record InteractionFolder(string Name, string ActionId);

// Only retain file names here. The Windows host decodes the chosen image on demand.
public sealed class InteractionImages(string root, Random? random = null)
{
    public static IReadOnlyList<InteractionFolder> Folders { get; } = Array.AsReadOnly(new[]
    {
        new InteractionFolder("待机状态", "idle"),
        new InteractionFolder("点击", "happy"),
        new InteractionFolder("拖动", "drag"),
        new InteractionFolder("鼠标不动超过20s", "mouse-idle"),
        new InteractionFolder("快速点击10次", "grumpy")
    });
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
        { ".gif", ".png", ".jpg", ".jpeg", ".bmp" };
    private readonly Random random = random ?? new Random();
    private readonly Dictionary<string, string[]> files = new(StringComparer.Ordinal);
    private readonly HashSet<string> rejected = new(StringComparer.OrdinalIgnoreCase);
    public string Root { get; } = Path.GetFullPath(root);
    public int Count => files.Values.Sum(items => items.Length);

    public void Reload()
    {
        var loaded = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var folder in Folders)
        {
            var path = Path.Combine(Root, folder.Name);
            Directory.CreateDirectory(path);
            loaded[folder.ActionId] = Directory.EnumerateFiles(path)
                .Where(file => Extensions.Contains(Path.GetExtension(file)))
                .OrderBy(file => file, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        files.Clear();
        foreach (var pair in loaded) files.Add(pair.Key, pair.Value);
        rejected.Clear();
    }

    public bool HasImages(string actionId) => files.TryGetValue(actionId, out var items) && items.Any(file => !rejected.Contains(file));

    public IdleImageSet IdleImages()
    {
        var available = files.TryGetValue("idle", out var items)
            ? items.Where(file => !rejected.Contains(file)).ToArray() : [];
        var stills = available.Where(file => !Path.GetExtension(file).Equals(".gif", StringComparison.OrdinalIgnoreCase)).ToArray();
        var primary = stills.FirstOrDefault(file => Path.GetFileNameWithoutExtension(file).Equals("主要待机", StringComparison.OrdinalIgnoreCase))
            ?? stills.FirstOrDefault(file => Path.GetFileNameWithoutExtension(file).Equals("download", StringComparison.OrdinalIgnoreCase))
            ?? stills.FirstOrDefault();
        return new IdleImageSet(primary, available.Where(file => file != primary).ToArray());
    }

    public string? Choose(string actionId)
    {
        if (!files.TryGetValue(actionId, out var items)) return null;
        var available = items.Where(file => !rejected.Contains(file)).ToArray();
        return available.Length == 0 ? null : available[random.Next(available.Length)];
    }

    public void Reject(string file) => rejected.Add(file);
}

// Sampled by the host's existing one-second heartbeat; no global mouse hook.
public sealed class PointerIdleTrigger
{
    private int lastX, lastY;
    private TimeSpan lastMoved;
    private bool initialized, triggered;
    public TimeSpan IdleFor { get; private set; }

    public bool Update(int x, int y, TimeSpan elapsed, bool enabled = true)
    {
        if (!initialized || !enabled || x != lastX || y != lastY || elapsed < lastMoved)
        {
            initialized = true; lastX = x; lastY = y; lastMoved = elapsed; triggered = false; IdleFor = TimeSpan.Zero;
            return false;
        }
        IdleFor = elapsed - lastMoved;
        if (triggered || IdleFor < TimeSpan.FromSeconds(20)) return false;
        triggered = true;
        return true;
    }
}
