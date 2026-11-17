using System.Text.Json;
using System.Text.RegularExpressions;

namespace PigPigMe.Core;

public enum JudgePlatform { Codeforces, AtCoder, Nowcoder, Qoj, Luogu }
public enum PracticeState { Pending, Done }

public sealed class TrainingContest
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public JudgePlatform Platform { get; set; }
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTimeOffset? Start { get; set; }
    public DateTimeOffset? End { get; set; }
    public bool Custom { get; set; }
    public bool WantVp { get; set; }
    public bool VpDone { get; set; }
    public DateTimeOffset? VpAt { get; set; }
    public string Teammates { get; set; } = "";
    public string Notes { get; set; } = "";
    public string AutomaticVpFor { get; set; } = "";
    public long PinOrder { get; set; }
    public List<ContestProblem> Problems { get; set; } = [];
    public string Status(DateTimeOffset now) => WantVp ? VpDone ? "VP 已完成" : "待 VP" : ScheduleStatus(now);
    public string ScheduleStatus(DateTimeOffset now) =>
        Start == null ? "时间待定" : Start > now ? "即将开始" : End == null ? "已开赛" : End > now ? "进行中" : "已结束";
}

public sealed record ContestProblem(string Key, string Title, string Url);
public sealed record PassedProblemSnapshot(string Account, List<ContestProblem> Problems);
public sealed record SubmissionCoverage(string Account, DateTimeOffset From, DateTimeOffset Through);

public sealed class UpsolveItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public JudgePlatform Platform { get; set; }
    public string ProblemKey { get; set; } = "";
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public string Contest { get; set; } = "";
    public string Notes { get; set; } = "";
    public PracticeState State { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public string AcceptedBy { get; set; } = "";
    public string SourceContestId { get; set; } = "";
    public string AutomaticFor { get; set; } = "";
    public long PinOrder { get; set; }
}

public sealed record JudgeSubmission(JudgePlatform Platform, string Id, string Account, string ProblemKey,
    string Title, string Url, string Verdict, DateTimeOffset Time)
{
    public bool Accepted
    {
        get
        {
            var verdict = Verdict.Trim();
            if (Platform == JudgePlatform.Qoj) verdict = verdict.TrimEnd('✓', '✔', '√').TrimEnd();
            return verdict.ToUpperInvariant() is "AC" or "OK" or "ACCEPTED" or "正确" or "答案正确" or "通过" or "ACCEPTED!";
        }
    }
}

public sealed class TrainingData
{
    public int Version { get; set; } = 1;
    public Dictionary<JudgePlatform, string> Accounts { get; set; } = [];
    public List<TrainingContest> Contests { get; set; } = [];
    public List<UpsolveItem> Upsolves { get; set; } = [];
    public List<JudgeSubmission> Submissions { get; set; } = [];
    public Dictionary<JudgePlatform, DateTimeOffset> SubmissionSyncAt { get; set; } = [];
    public DateTimeOffset? NowcoderTrackerSyncAt { get; set; }
    public PassedProblemSnapshot? LuoguPassedProblems { get; set; }
    public Dictionary<JudgePlatform, string> SyncMessages { get; set; } = [];
    public Dictionary<JudgePlatform, SubmissionCoverage> Coverage { get; set; } = [];
    public HashSet<string> IgnoredAutomatic { get; set; } = [];
    public bool Pinned { get; set; }
    public long PinSequence { get; set; }
    private long NextPinOrder() => PinSequence = Math.Max(PinSequence,
        Math.Max(Contests.Select(c => c.PinOrder).DefaultIfEmpty().Max(), Upsolves.Select(p => p.PinOrder).DefaultIfEmpty().Max())) + 1;
    public void TogglePin(TrainingContest contest) => contest.PinOrder = contest.PinOrder > 0 ? 0 : NextPinOrder();
    public void TogglePin(UpsolveItem problem) => problem.PinOrder = problem.PinOrder > 0 ? 0 : NextPinOrder();
    public bool IsCurrent(TrainingContest contest) => contest.AutomaticVpFor.Length == 0 ||
        contest.AutomaticVpFor.Equals(Accounts.GetValueOrDefault(contest.Platform, ""), StringComparison.OrdinalIgnoreCase);
    public bool IsCurrent(UpsolveItem item) => item.AutomaticFor.Length == 0 ||
        item.AutomaticFor.Equals(Accounts.GetValueOrDefault(item.Platform, ""), StringComparison.OrdinalIgnoreCase);
    public string AutomaticKey(JudgePlatform platform, string kind, string id) => $"{platform}/{Accounts.GetValueOrDefault(platform, "").ToLowerInvariant()}/{kind}/{id.ToLowerInvariant()}";

    public void MergeContests(IEnumerable<TrainingContest> incoming)
    {
        foreach (var item in incoming)
        {
            var old = Contests.Find(c => c.Id == item.Id);
            if (old == null) Contests.Add(item);
            else if (!old.Custom) { old.Title = item.Title; old.Url = item.Url; old.Start = item.Start; old.End = item.End; }
        }
    }

    public void MergeSubmissions(IEnumerable<JudgeSubmission> incoming)
    {
        Submissions = incoming.Concat(Submissions).DistinctBy(s => (s.Platform, s.Account.ToLowerInvariant(), s.Id))
            .OrderByDescending(s => s.Time).ToList();
        ApplyAccepted();
    }

    public void ApplyAccepted()
    {
        foreach (var item in Upsolves.Where(u => u.State == PracticeState.Pending && IsCurrent(u)))
        {
            if (!Accounts.TryGetValue(item.Platform, out var account)) continue;
            var ac = Submissions.Where(s => s.Platform == item.Platform && s.Accepted &&
                s.Account.Equals(account, StringComparison.OrdinalIgnoreCase) &&
                s.ProblemKey.Equals(item.ProblemKey, StringComparison.OrdinalIgnoreCase)).MinBy(s => s.Time);
            if (ac != null) { item.State = PracticeState.Done; item.AcceptedAt = ac.Time; item.AcceptedBy = account; }
            else if (item.Platform == JudgePlatform.Luogu && LuoguPassedProblems is { } snapshot &&
                snapshot.Account.Equals(account, StringComparison.OrdinalIgnoreCase) &&
                snapshot.Problems.Any(problem => problem.Key.Equals(item.ProblemKey, StringComparison.OrdinalIgnoreCase)))
            { item.State = PracticeState.Done; item.AcceptedAt = null; item.AcceptedBy = account; }
        }
    }
}

public static class TrainingIdentity
{
    public static JudgePlatform ContestPlatform(string url, JudgePlatform fallback = JudgePlatform.Qoj)
    {
        var host = new Uri(SafeUrl(url)).Host;
        if (host is "codeforces.com" or "www.codeforces.com") return JudgePlatform.Codeforces;
        if (host == "atcoder.jp") return JudgePlatform.AtCoder;
        if (host == "nowcoder.com" || host.EndsWith(".nowcoder.com", StringComparison.OrdinalIgnoreCase)) return JudgePlatform.Nowcoder;
        if (host is "qoj.ac" or "www.qoj.ac") return JudgePlatform.Qoj;
        if (host is "luogu.com.cn" or "www.luogu.com.cn") return JudgePlatform.Luogu;
        return fallback;
    }
    public static string Name(JudgePlatform platform) => platform switch
    { JudgePlatform.Codeforces => "Codeforces", JudgePlatform.AtCoder => "AtCoder", JudgePlatform.Nowcoder => "牛客", JudgePlatform.Luogu => "洛谷", _ => "QOJ" };

    public static string Account(JudgePlatform platform, string raw)
    {
        raw = raw.Trim();
        if (raw.Length == 0) return "";
        if (Uri.TryCreate(raw, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            var expected = platform switch { JudgePlatform.Codeforces => "codeforces.com", JudgePlatform.AtCoder => "atcoder.jp", JudgePlatform.Nowcoder => "nowcoder.com", JudgePlatform.Luogu => "luogu.com.cn", _ => "qoj.ac" };
            if (uri.Host != expected && !uri.Host.EndsWith("." + expected, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("账号主页的平台不匹配。");
            raw = Uri.UnescapeDataString(uri.AbsolutePath.TrimEnd('/').Split('/').Last());
        }
        var pattern = platform switch
        {
            JudgePlatform.Nowcoder => @"^\d{1,20}$", JudgePlatform.Luogu => @"^[1-9]\d{0,19}$",
            _ => @"^[A-Za-z0-9_.-]{1,64}$"
        };
        if (!Regex.IsMatch(raw, pattern)) throw new ArgumentException(Name(platform) + " 账号格式不正确。牛客和洛谷请填写数字 UID 或个人主页。");
        return raw;
    }

    public static string SafeUrl(string raw)
    {
        if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.UserInfo.Length > 0)
            throw new ArgumentException("请填写完整的 http/https 链接。");
        return uri.AbsoluteUri;
    }

    public static (JudgePlatform Platform, string Key) Problem(string raw)
    {
        var uri = new Uri(SafeUrl(raw)); var path = uri.AbsolutePath.TrimEnd('/');
        Match m;
        if (uri.Host is "codeforces.com" or "www.codeforces.com")
        {
            m = Regex.Match(path, @"^/(?:contest|gym)/(\d+)/problem/([A-Za-z0-9]+)$|^/problemset/problem/(\d+)/([A-Za-z0-9]+)$");
            if (m.Success) return (JudgePlatform.Codeforces, m.Groups[1].Success ? m.Groups[1].Value + "/" + m.Groups[2].Value.ToUpperInvariant() : m.Groups[3].Value + "/" + m.Groups[4].Value.ToUpperInvariant());
        }
        if (uri.Host == "atcoder.jp" && (m = Regex.Match(path, @"^/contests/[\w-]+/tasks/([\w-]+)$")).Success) return (JudgePlatform.AtCoder, m.Groups[1].Value);
        if (uri.Host.EndsWith("nowcoder.com", StringComparison.OrdinalIgnoreCase) &&
            (uri.Host == "nowcoder.com" || uri.Host.EndsWith(".nowcoder.com", StringComparison.OrdinalIgnoreCase)))
        {
            if ((m = Regex.Match(path, @"^/acm/problem/(\d+)$")).Success) return (JudgePlatform.Nowcoder, m.Groups[1].Value);
            if ((m = Regex.Match(path, @"^/questionTerminal/([0-9a-fA-F]{32})$")).Success) return (JudgePlatform.Nowcoder, m.Groups[1].Value.ToLowerInvariant());
            if ((m = Regex.Match(path, @"^/acm/contest/(\d+)/([A-Za-z]+)$")).Success) return (JudgePlatform.Nowcoder, "contest/" + m.Groups[1].Value + "/" + m.Groups[2].Value.ToUpperInvariant());
        }
        if (uri.Host is "qoj.ac" or "www.qoj.ac" && (m = Regex.Match(path, @"^/(?:contest/\d+/)?problem/(\d+)$")).Success) return (JudgePlatform.Qoj, m.Groups[1].Value);
        if (uri.Host is "luogu.com.cn" or "www.luogu.com.cn" && (m = Regex.Match(path, @"^/problem/([A-Za-z][A-Za-z0-9_-]*)$")).Success) return (JudgePlatform.Luogu, m.Groups[1].Value);
        throw new ArgumentException("请填写 CF、AtCoder、牛客、QOJ 或洛谷的题目链接。");
    }
}

public sealed class TrainingStore(string folder)
{
    public string Pathname => Path.Combine(folder, "training.json");
    public TrainingData Load()
    {
        if (!File.Exists(Pathname)) return new();
        var data = JsonSerializer.Deserialize<TrainingData>(File.ReadAllText(Pathname), PetPack.JsonOptions)
            ?? throw new InvalidDataException("训练清单文件为空。");
        if (data.Version != 1 || data.Accounts == null || data.Contests == null || data.Upsolves == null || data.Submissions == null || data.SubmissionSyncAt == null || data.SyncMessages == null || data.Coverage == null || data.IgnoredAutomatic == null || data.Contests.Any(c => c.Problems == null))
            throw new InvalidDataException("训练清单文件格式不支持；原文件已保留。");
        if (data.LuoguPassedProblems is { } snapshot && (snapshot.Account == null || snapshot.Problems == null))
            throw new InvalidDataException("洛谷过题缓存格式不支持；原文件已保留。");
        return data;
    }
    public void Save(TrainingData data)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Pathname + ".tmp", JsonSerializer.Serialize(data, PetPack.JsonOptions));
        if (File.Exists(Pathname)) File.Copy(Pathname, Pathname + ".bak", true);
        File.Move(Pathname + ".tmp", Pathname, true);
    }
}
