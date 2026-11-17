using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PigPigMe.Core;

// HTML adapters intentionally require known table/attribute shapes. A login or challenge page
// must never replace a successful cache with an apparently empty history.
public static class TrainingParsers
{
    public static MatchCollection Matches(string text, string pattern) => Regex.Matches(text, pattern, RegexOptions.Singleline | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(3));
    public static string Text(string html) => Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ", RegexOptions.None, TimeSpan.FromSeconds(3))), @"\s+", " ").Trim();
    public static string S(JsonElement e, string key) => e.TryGetProperty(key, out var v) ? v.ToString() : "";
    public static long N(JsonElement e, string key) => long.TryParse(S(e, key), out var n) ? n : 0;
    public static IEnumerable<string[]> Rows(string html) => Matches(html, @"<tr\b[^>]*>(.*?)</tr>").Select(r => Matches(r.Groups[1].Value, @"<td\b[^>]*>(.*?)</td>").Select(c => c.Groups[1].Value).ToArray());
    public static DateTimeOffset ChinaTime(string text) => DateTimeOffset.Parse(Text(text), CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces) is var t && Regex.IsMatch(Text(text), @"(?:Z|[+-]\d{2}:?\d{2})$") ? t : new DateTimeOffset(DateTime.Parse(Text(text), CultureInfo.InvariantCulture), TimeSpan.FromHours(8));

    public static List<TrainingContest> CodeforcesContests(string json)
    {
        using var doc = JsonDocument.Parse(json); var root = doc.RootElement;
        if (S(root, "status") != "OK") throw new InvalidDataException("CF：" + S(root, "comment"));
        return root.GetProperty("result").EnumerateArray().Where(e => Regex.IsMatch(S(e, "name"), @"Div\.?\s*\(?[23]\)?", RegexOptions.IgnoreCase) && N(e, "startTimeSeconds") > 0)
            .Select(e => new TrainingContest { Id = "cf/" + S(e, "id"), Platform = JudgePlatform.Codeforces, Title = S(e, "name"),
                Url = "https://codeforces.com/contest/" + S(e, "id"), Start = DateTimeOffset.FromUnixTimeSeconds(N(e, "startTimeSeconds")),
                End = DateTimeOffset.FromUnixTimeSeconds(N(e, "startTimeSeconds") + N(e, "durationSeconds")) }).ToList();
    }

    public static List<TrainingContest> AtCoderContests(string html)
    {
        var list = new List<TrainingContest>();
        foreach (var row in Rows(html).Where(r => r.Length >= 3))
        {
            var link = Matches(row[1], "href=[\"']/contests/(abc[0-9]+)[\"'][^>]*>(.*?)</a>").FirstOrDefault();
            var time = Matches(row[0], @"<time\b[^>]*>(.*?)</time>").FirstOrDefault();
            if (link == null || time == null || !TimeSpan.TryParse(Text(row[2]), out var duration)) continue;
            var start = ChinaTime(time.Groups[1].Value);
            list.Add(new TrainingContest { Id = "atcoder/" + link.Groups[1].Value, Platform = JudgePlatform.AtCoder,
                Title = Text(link.Groups[2].Value), Url = "https://atcoder.jp/contests/" + link.Groups[1].Value, Start = start, End = start + duration });
        }
        if (list.Count == 0) throw new InvalidDataException("AtCoder 赛程页面格式变化或访问受限。");
        return list.DistinctBy(c => c.Id).ToList();
    }

    public static List<TrainingContest> NowcoderContests(string html)
    {
        var list = new List<TrainingContest>();
        foreach (Match attr in Matches(html, "data-json=[\"'](.*?)[\"']"))
        {
            var json = WebUtility.HtmlDecode(WebUtility.HtmlDecode(attr.Groups[1].Value));
            using var doc = JsonDocument.Parse(json); var e = doc.RootElement; var title = S(e, "contestName");
            if (!Regex.IsMatch(title, "周赛|月赛|练习赛") || N(e, "contestStartTime") <= 0) continue;
            var start = DateTimeOffset.FromUnixTimeMilliseconds(N(e, "contestStartTime"));
            list.Add(new TrainingContest { Id = "nowcoder/" + S(e, "contestId"), Platform = JudgePlatform.Nowcoder, Title = title,
                Url = "https://ac.nowcoder.com/acm/contest/" + S(e, "contestId"), Start = start,
                End = N(e, "contestEndTime") > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(N(e, "contestEndTime")) : null });
        }
        if (list.Count == 0) throw new InvalidDataException("牛客赛程页面格式变化或访问受限。");
        return list.DistinctBy(c => c.Id).ToList();
    }

    public static List<JudgeSubmission> CodeforcesSubmissions(string json, string account)
    {
        using var doc = JsonDocument.Parse(json); var root = doc.RootElement;
        if (S(root, "status") != "OK") throw new InvalidDataException("CF：" + S(root, "comment"));
        return root.GetProperty("result").EnumerateArray().Where(e => e.GetProperty("problem").TryGetProperty("contestId", out _)).Select(e =>
        {
            var p = e.GetProperty("problem"); var cid = S(p, "contestId"); var index = S(p, "index");
            return new JudgeSubmission(JudgePlatform.Codeforces, S(e, "id"), account, cid + "/" + index.ToUpperInvariant(), S(p, "name"),
                "https://codeforces.com/" + (long.Parse(cid) >= 100000 ? "gym/" : "contest/") + cid + "/problem/" + index,
                S(e, "verdict"), DateTimeOffset.FromUnixTimeSeconds(N(e, "creationTimeSeconds")));
        }).ToList();
    }

    public static List<JudgeSubmission> AtCoderSubmissions(string json, string account)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.EnumerateArray().Select(e => new JudgeSubmission(JudgePlatform.AtCoder, S(e, "id"), account,
            S(e, "problem_id"), S(e, "problem_id"), "https://atcoder.jp/contests/" + S(e, "contest_id") + "/tasks/" + S(e, "problem_id"),
            S(e, "result"), DateTimeOffset.FromUnixTimeSeconds(N(e, "epoch_second")))).ToList();
    }

    public static List<JudgeSubmission> NowcoderTrackerSubmissions(string json, string account)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True)
            throw new InvalidDataException("牛客 Tracker 未返回可用的提交历史。");
        var result = new List<JudgeSubmission>();
        foreach (var row in root.GetProperty("data").GetProperty("records").EnumerateArray())
        {
            var problem = row.GetProperty("problem");
            var submission = row.GetProperty("submission");
            var id = N(submission, "id");
            var time = N(submission, "createdDate");
            if (id <= 0 || time <= 0) throw new InvalidDataException("牛客 Tracker 缺少提交编号或时间。");
            var number = N(problem, "id");
            var hasUuid = Guid.TryParseExact(S(problem, "questionUuid"), "N", out var uuid);
            if (number <= 0 && !hasUuid) number = N(problem, "questionNum");
            if (number <= 0 && !hasUuid) throw new InvalidDataException("牛客 Tracker 缺少可识别的题号。");
            var key = number > 0 ? number.ToString(CultureInfo.InvariantCulture) : uuid.ToString("N");
            var url = number > 0 ? $"https://ac.nowcoder.com/acm/problem/{key}" : $"https://www.nowcoder.com/questionTerminal/{key}";
            var verdict = S(row.GetProperty("status"), "desc");
            result.Add(new JudgeSubmission(JudgePlatform.Nowcoder, id.ToString(CultureInfo.InvariantCulture), account,
                key, S(problem, "title"), url, verdict, DateTimeOffset.FromUnixTimeMilliseconds(time)));
        }
        return result;
    }

    public static List<JudgeSubmission> HtmlSubmissions(string html, JudgePlatform platform, string account)
    {
        if (!html.Contains("<tbody", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("提交列表不可读，可能需要登录或页面格式已变化。");
        var body = Matches(html, @"<tbody\b[^>]*>(.*?)</tbody>").First().Groups[1].Value;
        var result = new List<JudgeSubmission>();
        foreach (var row in Rows(body))
        {
            if (row.Length < 9) continue;
            var problem = Matches(row[1], platform == JudgePlatform.Qoj ? "href=[\"'](?:https://qoj.ac)?((?:/contest/[0-9]+)?/problem/([0-9]+))[^\"']*[\"']" : "href=[\"'](?:https://ac.nowcoder.com)?(/acm/problem/([0-9]+))[^\"']*[\"']").FirstOrDefault();
            if (problem == null) continue;
            var verdictCell = platform == JudgePlatform.Qoj ? row[3] : row[2];
            var verdict = Text(verdictCell);
            // QOJ's full-score marker, not a raw score of 100, indicates acceptance.
            if (platform == JudgePlatform.Qoj && Regex.IsMatch(verdict, @"^(?:AC|Accepted)\s*[✓✔√]?$|^\d+(?:\.\d+)?\s*\*$", RegexOptions.IgnoreCase)) verdict = "AC";
            result.Add(new JudgeSubmission(platform, Text(row[0]).TrimStart('#'), account, problem.Groups[2].Value,
                Text(row[1]), (platform == JudgePlatform.Qoj ? "https://qoj.ac" : "https://ac.nowcoder.com") + problem.Groups[1].Value,
                verdict, ChinaTime(row[8])));
        }
        if (result.Count == 0 && !Regex.IsMatch(Text(body), @"^(?:None|无|暂无数据|暂无提交记录|没有提交记录)?$", RegexOptions.IgnoreCase))
            throw new InvalidDataException("未识别到提交记录；请检查账号是否存在、页面是否需要登录。");
        return result;
    }
}

public sealed record SubmissionBatch(List<JudgeSubmission> Items, string Description, DateTimeOffset? CoveredFrom = null, DateTimeOffset? CoveredThrough = null);

public sealed class TrainingClient : IDisposable
{
    private readonly HttpClient http;
    public TrainingClient(HttpMessageHandler? handler = null)
    {
        http = new HttpClient(handler ?? new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(25) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 PigPigMe/1.0");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json,text/html;q=0.9,*/*;q=0.8");
    }
    private async Task<string> Get(string url, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        return await ReadResponse(request, token);
    }

    private async Task<string> ReadResponse(HttpRequestMessage request, CancellationToken token)
    {
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"HTTP {(int)response.StatusCode}，请稍后重试或在浏览器查看。", null, response.StatusCode);
        // Limit a source response without buffering an unbounded body.
        using var stream = await response.Content.ReadAsStreamAsync(token);
        using var buffer = new MemoryStream(); var chunk = new byte[16384]; int count;
        while ((count = await stream.ReadAsync(chunk, token)) > 0)
        { if (buffer.Length + count > 16 * 1024 * 1024) throw new InvalidDataException("远端响应超过大小限制。"); await buffer.WriteAsync(chunk.AsMemory(0, count), token); }
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    public async Task<List<TrainingContest>> Contests(JudgePlatform platform, CancellationToken token) => platform switch
    {
        JudgePlatform.Codeforces => TrainingParsers.CodeforcesContests(await Get("https://codeforces.com/api/contest.list?gym=false", token)),
        JudgePlatform.AtCoder => TrainingParsers.AtCoderContests(await Get("https://atcoder.jp/contests/", token)),
        JudgePlatform.Nowcoder => TrainingParsers.NowcoderContests(await Get("https://ac.nowcoder.com/acm/contest/vip-index", token)),
        _ => []
    };

    public async Task<SubmissionBatch> Submissions(JudgePlatform platform, string account, DateTimeOffset? lastSync, CancellationToken token)
    {
        if (platform == JudgePlatform.Luogu) throw new InvalidOperationException("洛谷提交明细需要登录授权，请使用公开过题同步。");
        account = TrainingIdentity.Account(platform, account); if (account == "") throw new ArgumentException("请先绑定账号。");
        var user = Uri.EscapeDataString(account);
        if (platform == JudgePlatform.Codeforces)
        {
            var json = await Get($"https://codeforces.com/api/user.status?handle={user}&from=1&count=5000", token);
            var items = TrainingParsers.CodeforcesSubmissions(json, account);
            using var document = JsonDocument.Parse(json); var full = document.RootElement.GetProperty("result").GetArrayLength() < 5000;
            return new(items, full ? "已读取公开提交记录" : "最近 5000 条（历史可能不完整）",
                full ? DateTimeOffset.MinValue : items.Count > 0 ? items.Min(s => s.Time) : null, DateTimeOffset.UtcNow);
        }
        if (platform == JudgePlatform.AtCoder)
        {
            // Kenkoooo returns ascending batches of at most 500. Preserve the boundary second;
            // never advance a checkpoint to wall-clock time while history still has more pages.
            var all = new List<JudgeSubmission>(); var from = lastSync?.AddSeconds(-1).ToUnixTimeSeconds() ?? 0;
            var coveredFrom = DateTimeOffset.FromUnixTimeSeconds(Math.Max(0, from));
            for (var page = 0; page < 20; page++)
            {
                var items = TrainingParsers.AtCoderSubmissions(await Get($"https://kenkoooo.com/atcoder/atcoder-api/v3/user/submissions?user={user}&from_second={Math.Max(0, from)}", token), account);
                all.AddRange(items);
                if (items.Count < 500) return new(all, "已同步至最新公开记录（AtCoder Problems，可能有延迟）", coveredFrom, DateTimeOffset.UtcNow.AddMinutes(-15));
                var next = items.Max(s => s.Time.ToUnixTimeSeconds());
                if (next <= from) return new(all, "同秒记录达到分页上限，请在平台核对；下次继续同步", coveredFrom, DateTimeOffset.FromUnixTimeSeconds(from));
                from = next;
                await Task.Delay(1200, token);
            }
            return new(all, "本次读取至多 10000 条；下次同步继续读取历史", coveredFrom, all.Count > 0 ? all.Max(s => s.Time) : null);
        }
        var baseUrl = platform == JudgePlatform.Qoj ? $"https://qoj.ac/submissions?submitter={user}&page=" : $"https://ac.nowcoder.com/acm/contest/profile/{user}/practice-coding?pageSize=100&page=";
        var records = new List<JudgeSubmission>();
        var pageLimit = platform == JudgePlatform.Nowcoder ? 100 : 5;
        var totalPages = 0;
        for (var page = 1; page <= pageLimit; page++)
        {
            var html = await Get(baseUrl + page, token);
            var items = TrainingParsers.HtmlSubmissions(html, platform, account); records.AddRange(items);
            if (platform == JudgePlatform.Nowcoder && page == 1 && items.Count > 0)
            {
                var pagination = TrainingParsers.Matches(html, "<ul\\b[^>]*\\bdata-total=[\"']([0-9]+)[\"']").FirstOrDefault();
                if (pagination == null || !int.TryParse(pagination.Groups[1].Value, out totalPages) || totalPages <= 0)
                    throw new InvalidDataException("未识别牛客提交分页，历史覆盖范围无法确认。");
            }
            var more = platform == JudgePlatform.Nowcoder ? page < totalPages :
                Regex.IsMatch(WebUtility.HtmlDecode(html), $@"[?&]page={page + 1}(?:[^0-9]|$)");
            if (items.Count == 0 || !more || lastSync != null && items.Min(s => s.Time) <= lastSync)
                return new(records, $"已读取公开提交列表（最多最近 {pageLimit} 页）", !more || items.Count == 0 ? DateTimeOffset.MinValue : records.Min(s => s.Time), DateTimeOffset.UtcNow);
            await Task.Delay(1200, token);
        }
        return new(records, $"已读取最近 {pageLimit} 页；更早历史未覆盖", records.Count > 0 ? records.Min(s => s.Time) : null, DateTimeOffset.UtcNow);
    }

    public async Task<SubmissionBatch> NowcoderTrackerSubmissions(string account, DateTimeOffset? lastSync, CancellationToken token)
    {
        account = TrainingIdentity.Account(JudgePlatform.Nowcoder, account);
        if (account.Length == 0) throw new ArgumentException("请先绑定账号。");
        const int pageSize = 100, maxPages = 100;
        var userId = decimal.Parse(account, CultureInfo.InvariantCulture);
        var records = new List<JudgeSubmission>();
        var reachedBoundary = false;
        for (var page = 1; page <= maxPages; page++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://gw-c.nowcoder.com/api/sparta/user/question-training/submission-history")
            { Content = JsonContent.Create(new { pageNo = page, pageSize, userId }) };
            request.Headers.Add("Origin", "https://www.nowcoder.com");
            request.Headers.Referrer = new Uri("https://www.nowcoder.com/");
            var items = TrainingParsers.NowcoderTrackerSubmissions(await ReadResponse(request, token), account);
            records.AddRange(items);
            // The API's totalPage field is unreliable. A short page ends the history.
            if (items.Count < pageSize || lastSync is { } previous && items.Min(s => s.Time) < previous)
            { reachedBoundary = true; break; }
            if (page < maxPages) await Task.Delay(200, token);
        }
        var description = reachedBoundary ? "已读取训练提交" : "已读取最近 10000 条训练提交；更早历史未覆盖";
        var checkpoint = records.Count > 0 && (reachedBoundary || lastSync == null) ? (DateTimeOffset?)records.Max(s => s.Time) : null;
        return new(records, description, CoveredThrough: checkpoint);
    }

    public async Task<PassedProblemSnapshot> LuoguPassedProblems(string account, CancellationToken token)
    {
        account = TrainingIdentity.Account(JudgePlatform.Luogu, account);
        if (account.Length == 0) throw new ArgumentException("请先绑定洛谷账号。");
        var html = await Get($"https://www.luogu.com.cn/user/{account}/practice", token);
        var context = TrainingParsers.Matches(html, "<script\\b[^>]*\\bid=[\"']lentille-context[\"'][^>]*>(.*?)</script>").FirstOrDefault();
        if (context == null) throw new InvalidDataException("洛谷公开练习页不可读，可能需要登录或页面格式已变化。");
        using var doc = JsonDocument.Parse(context.Groups[1].Value);
        var root = doc.RootElement;
        var data = root.GetProperty("data");
        if (TrainingParsers.S(data.GetProperty("user"), "uid") != account || !data.TryGetProperty("passed", out var passed) || passed.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("洛谷账号不匹配或公开过题列表不可用。");
        var problems = passed.EnumerateArray().Select(problem =>
        {
            var pid = TrainingParsers.S(problem, "pid");
            var url = "https://www.luogu.com.cn/problem/" + pid;
            var identity = TrainingIdentity.Problem(url);
            return new ContestProblem(identity.Key, TrainingParsers.S(problem, "name"), url);
        }).DistinctBy(problem => problem.Key.ToUpperInvariant()).ToList();
        return new(account, problems);
    }

    public async Task CacheAutomaticProblems(TrainingData data, JudgePlatform platform, DateTimeOffset now, CancellationToken token, Action<string>? progress = null)
    {
        var missing = TrainingAutomation.Eligible(data, platform, now).Where(c => c.Problems.Count == 0).OrderByDescending(c => c.Start).ToList();
        if (missing.Count == 0) return;
        if (platform == JudgePlatform.Codeforces)
        {
            progress?.Invoke("正在读取比赛题目索引…"); await Task.Delay(2100, token);
            using var doc = JsonDocument.Parse(await Get("https://codeforces.com/api/problemset.problems", token));
            var root = doc.RootElement;
            if (TrainingParsers.S(root, "status") != "OK") throw new InvalidDataException("比赛题目索引暂不可用。");
            var sets = root.GetProperty("result").GetProperty("problems").EnumerateArray().Where(p => p.TryGetProperty("contestId", out _))
                .GroupBy(p => "cf/" + TrainingParsers.S(p, "contestId")).ToDictionary(g => g.Key, g => g.Select(p =>
                    new ContestProblem(TrainingParsers.S(p, "contestId") + "/" + TrainingParsers.S(p, "index").ToUpperInvariant(),
                        TrainingParsers.S(p, "index") + " · " + TrainingParsers.S(p, "name"),
                        "https://codeforces.com/contest/" + TrainingParsers.S(p, "contestId") + "/problem/" + TrainingParsers.S(p, "index"))).ToList());
            foreach (var contest in missing) if (sets.TryGetValue(contest.Id, out var problems)) contest.Problems = problems;
            return;
        }
        for (var i = 0; i < missing.Count; i++)
        {
            progress?.Invoke($"正在整理补题清单 {i + 1}/{missing.Count} · {missing[i].Title}");
            var problems = await ContestProblems(missing[i], token);
            missing[i].Problems = problems.Select(p => new ContestProblem(p.ProblemKey, p.Title, p.Url)).ToList();
            if (i + 1 < missing.Count) await Task.Delay(1200, token);
        }
    }

    public async Task<List<UpsolveItem>> ContestProblems(TrainingContest contest, CancellationToken token)
    {
        var result = new List<UpsolveItem>();
        var contestUri = new Uri(TrainingIdentity.SafeUrl(contest.Url));
        if (contest.Platform == JudgePlatform.Nowcoder && contestUri.Host == "ac.nowcoder.com" &&
            Regex.Match(contestUri.AbsolutePath, @"^/acm/contest/(\d+)/?$") is { Success: true } nc)
        {
            using var doc = JsonDocument.Parse(await Get("https://ac.nowcoder.com/acm/contest/problem-list?token=&id=" + nc.Groups[1].Value, token));
            var root = doc.RootElement;
            if (TrainingParsers.N(root, "code") != 0) throw new InvalidDataException("牛客比赛题目需要权限或尚未公开。");
            foreach (var p in root.GetProperty("data").GetProperty("data").EnumerateArray())
            {
                var id = TrainingParsers.S(p, "problemId"); if (!Regex.IsMatch(id, @"^\d+$")) continue;
                result.Add(new UpsolveItem { Platform = JudgePlatform.Nowcoder, ProblemKey = id,
                    Url = "https://ac.nowcoder.com/acm/problem/" + id, Title = TrainingParsers.S(p, "index") + " · " + TrainingParsers.S(p, "title"), Contest = contest.Title });
            }
            if (result.Count == 0) throw new InvalidDataException("牛客比赛暂无公开题目。");
            return result;
        }
        if (contest.Platform == JudgePlatform.Codeforces)
        {
            var m = Regex.Match(new Uri(TrainingIdentity.SafeUrl(contest.Url)).AbsolutePath, @"^/(?:contest|gym)/(\d+)$");
            if (!m.Success) throw new ArgumentException("请使用 CF 比赛主页链接。");
            var cid = m.Groups[1].Value;
            // Current CF non-gym standings permit only contestId for anonymous requests.
            var suffix = long.Parse(cid) >= 100000 ? "&from=1&count=1" : "";
            using var doc = JsonDocument.Parse(await Get($"https://codeforces.com/api/contest.standings?contestId={cid}{suffix}", token));
            var root = doc.RootElement;
            if (TrainingParsers.S(root, "status") != "OK") throw new InvalidDataException("比赛题目暂不可读。");
            foreach (var p in root.GetProperty("result").GetProperty("problems").EnumerateArray())
                Add(contest.Url.TrimEnd('/') + "/problem/" + TrainingParsers.S(p, "index"), TrainingParsers.S(p, "name"));
        }
        else
        {
            // Fetch only the platform's fixed origin, never arbitrary custom contest URLs.
            var uri = new Uri(TrainingIdentity.SafeUrl(contest.Url)); string url;
            if (contest.Platform == JudgePlatform.AtCoder && uri.Host == "atcoder.jp" && Regex.IsMatch(uri.AbsolutePath, @"^/contests/[\w-]+/?$")) url = "https://atcoder.jp" + uri.AbsolutePath.TrimEnd('/') + "/tasks";
            else if (contest.Platform == JudgePlatform.Qoj && uri.Host == "qoj.ac" && Regex.IsMatch(uri.AbsolutePath, @"^/contest/\d+/?$")) url = "https://qoj.ac" + uri.AbsolutePath;
            else if (contest.Platform == JudgePlatform.Nowcoder && uri.Host == "ac.nowcoder.com" && Regex.IsMatch(uri.AbsolutePath, @"^/acm/contest/\d+/?$")) url = "https://ac.nowcoder.com" + uri.AbsolutePath;
            else throw new ArgumentException("此比赛链接暂不支持批量导入，请手动添加题目。");
            var html = await Get(url, token);
            foreach (Match link in TrainingParsers.Matches(html, "<a[^>]+href=[\"']([^\"']+)[\"'][^>]*>(.*?)</a>"))
            {
                var target = new Uri(new Uri(url), WebUtility.HtmlDecode(link.Groups[1].Value));
                try
                {
                    var identity = TrainingIdentity.Problem(target.AbsoluteUri);
                    if (identity.Platform == contest.Platform) Add(target.AbsoluteUri, TrainingParsers.Text(link.Groups[2].Value));
                }
                catch (ArgumentException) { }
            }
        }
        if (result.Count == 0) throw new InvalidDataException("没有读取到题目，比赛可能尚未开始、需要登录或页面已变化；可手动添加题目。");
        return result.GroupBy(p => p.ProblemKey).Select(g => g.MaxBy(p => p.Title.Length)!).ToList();
        void Add(string url, string title)
        {
            var identity = TrainingIdentity.Problem(url);
            result.Add(new UpsolveItem { Platform = identity.Platform, ProblemKey = identity.Key, Title = title, Url = url, Contest = contest.Title });
        }
    }

    public async Task NormalizeProblem(UpsolveItem item, CancellationToken token)
    {
        if (item.Platform != JudgePlatform.Nowcoder) return;
        var m = Regex.Match(item.ProblemKey, @"^contest/(\d+)/([A-Z]+)$");
        if (!m.Success) return;
        var problems = await ContestProblems(new TrainingContest { Platform = JudgePlatform.Nowcoder, Url = "https://ac.nowcoder.com/acm/contest/" + m.Groups[1].Value }, token);
        var canonical = problems.FirstOrDefault(p => p.Title.StartsWith(m.Groups[2].Value + " · ", StringComparison.Ordinal));
        if (canonical == null) throw new InvalidDataException("没有找到这道牛客比赛题，请核对比赛号和题号。");
        item.ProblemKey = canonical.ProblemKey;
        if (item.Title.StartsWith("contest/", StringComparison.Ordinal)) item.Title = canonical.Title;
    }
    public void Dispose() => http.Dispose();
}
