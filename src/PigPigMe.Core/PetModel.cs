using System.Text.Json;

namespace PigPigMe.Core;

public sealed class PetAction
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string File { get; set; } = "";
    public string Motion { get; set; } = "none";
    public string? Caption { get; set; }
    public int DurationMs { get; set; } = 4000;
    public int Priority { get; set; } = 30;
    public int Weight { get; set; }
    public bool Animate { get; set; } = true;
    public bool Card { get; set; }
    public bool FaceDirection { get; set; }
}

public sealed class PetPack
{
    public int SchemaVersion { get; set; } = 1;
    public string Name { get; set; } = "猪猪";
    public List<PetAction> Actions { get; set; } = [];

    public static PetPack Load(string path) => Load(path, requireJudgeActions: true);

    public static PetPack Load(string path, bool requireJudgeActions)
    {
        var pack = JsonSerializer.Deserialize<PetPack>(File.ReadAllText(path), JsonOptions)
            ?? throw new InvalidDataException("素材配置为空。");
        if (pack.SchemaVersion != 1) throw new InvalidDataException("不支持的素材配置版本。");
        if (pack.Actions.Any(a => string.IsNullOrWhiteSpace(a.Id)) ||
            pack.Actions.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() != pack.Actions.Count)
            throw new InvalidDataException("动作名称为空或重复。");
        string[] requiredActions = ["idle", "walk", "sleep", "read", "drag", "happy", "grumpy", "spin"];
        if (requireJudgeActions) requiredActions = [.. requiredActions, "ac", "wa", "tle", "re"];
        foreach (var required in requiredActions)
            if (!pack.Actions.Any(a => a.Id == required)) throw new InvalidDataException("缺少动作：" + required);
        foreach (var action in pack.Actions)
        {
            if (action.DurationMs is < 100 or > 300000 || action.Priority is < 0 or > 100 || action.Weight is < 0 or > 1000)
                throw new InvalidDataException("动作参数超出范围：" + action.Id);
            ResolveAsset(Path.GetDirectoryName(Path.GetFullPath(path))!, action.File);
        }
        return pack;
    }

    public static string ResolveAsset(string packFolder, string file)
    {
        var root = Path.GetFullPath(packFolder) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, file));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("素材路径必须位于素材包内。");
        return full;
    }

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };
}

public enum PetMode { Automatic, Stay, Sleep, Read }
public readonly record struct PetEvent(string Name, string? Value = null);

// Events are delivered on the host UI thread. Features never need to know about windows or images.
public sealed class PetEventBus
{
    private readonly Dictionary<string, List<Action<PetEvent>>> listeners = new(StringComparer.Ordinal);

    public IDisposable Subscribe(string name, Action<PetEvent> listener)
    {
        if (!listeners.TryGetValue(name, out var list)) listeners[name] = list = [];
        list.Add(listener);
        return new Subscription(() =>
        {
            list.Remove(listener);
            if (list.Count == 0) listeners.Remove(name);
        });
    }

    public void Publish(PetEvent message)
    {
        if (listeners.TryGetValue(message.Name, out var list))
            foreach (var listener in list.ToArray()) listener(message);
    }

    private sealed class Subscription(Action remove) : IDisposable
    {
        private Action? remove = remove;
        public void Dispose() => Interlocked.Exchange(ref remove, null)?.Invoke();
    }
}
