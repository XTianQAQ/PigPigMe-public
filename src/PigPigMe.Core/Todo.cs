using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PigPigMe.Core;

public enum TodoDeadlineUrgency { None, WithinTwoDays, WithinFiveDays, Later }

public sealed record TodoItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool IsCompleted { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public long PinOrder { get; set; }
    public int Priority { get; set; } = 2;
    public DateOnly? Date { get; set; }
    [JsonConverter(typeof(TodoTimeConverter))] public TimeOnly? Time { get; set; }
    [JsonPropertyName("is_long_term")] public bool IsLongTerm { get; set; }
    public string Recurrence { get; set; } = "none";
    [JsonPropertyName("recurrence_day")] public string? RecurrenceDay { get; set; }
    public string Progress { get; set; } = "";
    [JsonPropertyName("created_at")] public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;

    public TimeSpan? TimeUntilDeadline(DateTime localNow) => IsLongTerm || !Date.HasValue
        ? null : Date.Value.ToDateTime(Time ?? TimeOnly.MaxValue) - localNow;

    public TodoDeadlineUrgency DeadlineUrgency(DateTime localNow)
    {
        var remaining = TimeUntilDeadline(localNow);
        if (!remaining.HasValue) return TodoDeadlineUrgency.None;
        if (remaining.Value <= TimeSpan.FromDays(2)) return TodoDeadlineUrgency.WithinTwoDays;
        return remaining.Value <= TimeSpan.FromDays(5) ? TodoDeadlineUrgency.WithinFiveDays : TodoDeadlineUrgency.Later;
    }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(Title) || Priority is < 0 or > 4 ||
            Recurrence is not ("none" or "daily" or "weekly" or "monthly") ||
            Progress == null || (IsLongTerm && (Date != null || Time != null || Recurrence != "none")) ||
            (Time != null && Date == null)) throw new InvalidDataException("待办数据无效，请检查标题、优先级或日期。");
        if (Recurrence == "none") return;
        if (Date == null) throw new InvalidDataException("周期任务需要下次日期。");
        if (Recurrence == "daily") return;
        if (!int.TryParse(RecurrenceDay, out var day) || (Recurrence == "weekly" ? day is < 0 or > 6 : day is < 1 or > 31))
            throw new InvalidDataException("请选择有效的周期日期。");
    }

    public static DateOnly NextDate(string recurrence, int day, DateOnly today)
    {
        if (recurrence == "daily") return today;
        if (recurrence == "weekly")
        {
            var delta = (day - (int)today.DayOfWeek + 7) % 7;
            return today.AddDays(delta == 0 ? 7 : delta);
        }
        var next = MonthDate(today, day);
        return next > today ? next : MonthDate(today.AddMonths(1), day);
    }
    private static DateOnly MonthDate(DateOnly month, int day) => new(month.Year, month.Month, Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)));

    public string ScheduleLabel => IsLongTerm ? "长期任务" : (Date?.ToString("yyyy-MM-dd") ?? "无截止时间") +
        (Time.HasValue ? " " + Time.Value.ToString("HH:mm") : "") + (Recurrence switch
        {
            "daily" => " · 每天", "weekly" => " · 每周" + "日一二三四五六"[int.Parse(RecurrenceDay!)],
            "monthly" => " · 每月" + RecurrenceDay + "号", _ => ""
        });

    public static IEnumerable<TodoItem> Sort(IEnumerable<TodoItem> items, bool byTime)
    {
        int Group(TodoItem t) => t.Date.HasValue ? 0 : t.IsLongTerm ? 1 : 2;
        return byTime
            ? items.OrderBy(Group).ThenBy(t => t.Date).ThenBy(t => t.Time).ThenBy(t => t.Priority).ThenBy(t => t.CreatedAt)
            : items.OrderBy(t => t.Priority).ThenBy(Group).ThenBy(t => t.Date).ThenBy(t => t.Time).ThenBy(t => t.CreatedAt);
    }
}

public sealed class TodoTimeConverter : JsonConverter<TimeOnly?>
{
    public override TimeOnly? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType == JsonTokenType.String && TimeOnly.TryParseExact(reader.GetString(), ["HH:mm", "HH:mm:ss", "HH:mm:ss.FFFFFFF"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)) return value;
        throw new JsonException("待办时间格式应为 HH:mm。");
    }
    public override void Write(Utf8JsonWriter writer, TimeOnly? value, JsonSerializerOptions options)
    { if (value.HasValue) writer.WriteStringValue(value.Value.ToString("HH:mm:ss.fffffff", CultureInfo.InvariantCulture)); else writer.WriteNullValue(); }
}

public sealed class TodoStore(string folder)
{
    public static string UserFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PigPigMe");
    public string Pathname => Path.Combine(folder, "todo.json");
    public string? RecoveryNotice { get; private set; }
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, WriteIndented = true };
    private sealed record Document(int Version, List<TodoItem> Tasks);

    public List<TodoItem> Load()
    {
        RecoveryNotice = null;
        if (!File.Exists(Pathname) && !File.Exists(Pathname + ".bak")) return [];
        try { return Read(Pathname); }
        catch (Exception error) when (error is IOException or JsonException or InvalidDataException or FormatException)
        {
            if (!File.Exists(Pathname + ".bak")) throw;
            var recovered = Read(Pathname + ".bak");
            if (File.Exists(Pathname)) File.Copy(Pathname, Pathname + ".damaged-" + Guid.NewGuid().ToString("N"));
            WriteAtomic(Pathname, Serialize(recovered), false);
            RecoveryNotice = "主文件无法读取，已从上次备份恢复；原文件已保留。";
            return recovered;
        }
    }

    public static List<TodoItem> Read(string path)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = json.RootElement;
        List<TodoItem> tasks;
        if (root.ValueKind == JsonValueKind.Array)
        {
            tasks = root.Deserialize<List<TodoItem>>(Options) ?? throw new InvalidDataException("待办文件为空。");
        }
        else
        {
            var document = root.Deserialize<Document>(Options) ?? throw new InvalidDataException("待办文件为空。");
            if (document.Version != 1 || document.Tasks == null) throw new InvalidDataException("不支持此待办文件版本。");
            tasks = document.Tasks;
        }
        Validate(tasks); return tasks;
    }
    private static void Validate(List<TodoItem> tasks)
    {
        foreach (var task in tasks) { if (task == null) throw new InvalidDataException("待办条目为空。"); task.Validate(); }
        if (tasks.Select(t => t.Id).Distinct(StringComparer.Ordinal).Count() != tasks.Count) throw new InvalidDataException("待办编号重复。");
    }
    private static string Serialize(List<TodoItem> tasks) { Validate(tasks); return JsonSerializer.Serialize(new Document(1, tasks), Options); }
    public void Save(List<TodoItem> tasks)
    {
        var text = Serialize(tasks);
        Directory.CreateDirectory(folder);
        // Refuse to overwrite an unreadable primary file with an apparently empty list.
        if (File.Exists(Pathname)) _ = Read(Pathname);
        WriteAtomic(Pathname, text, true);
    }
    private static void WriteAtomic(string path, string text, bool backup)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var bytes = System.Text.Encoding.UTF8.GetBytes(text); stream.Write(bytes); stream.Flush(true);
            }
            if (backup && File.Exists(path)) File.Replace(temporary, path, path + ".bak");
            else File.Move(temporary, path, true);
            if (backup && !File.Exists(path + ".bak")) File.Copy(path, path + ".bak");
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
