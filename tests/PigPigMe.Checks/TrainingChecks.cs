using System.Net;
using System.Text;
using System.Text.Json;
using PigPigMe.Core;

internal static class TrainingChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        check(TrainingIdentity.Account(JudgePlatform.Nowcoder, "https://ac.nowcoder.com/acm/contest/profile/123456789") == "123456789", "Nowcoder profile URLs normalize to numeric UIDs");
        check(TrainingIdentity.Account(JudgePlatform.Luogu, "https://www.luogu.com.cn/user/123456") == "123456" &&
            TrainingIdentity.Problem("https://www.luogu.com.cn/problem/P1000").Platform == JudgePlatform.Luogu &&
            (int)JudgePlatform.Qoj == 3, "Luogu supports numeric profile UIDs and problem links without changing stored platform IDs");
        check(TrainingIdentity.Problem("https://codeforces.com/problemset/problem/2000/a").Key == "2000/A" &&
            TrainingIdentity.Problem("https://codeforces.com/contest/2000/problem/A?locale=en").Key == "2000/A", "CF problem URLs share one canonical key");
        check(TrainingIdentity.Problem("https://qoj.ac/contest/123/problem/456").Key == "456", "QOJ contest problems match global problem IDs");
        foreach (var link in new[] { "file:///C:/Windows", "javascript:alert(1)", "https://codeforces.com.evil.test/contest/1/problem/A" })
        {
            try { TrainingIdentity.Problem(link); throw new Exception("Unsafe problem URL accepted"); }
            catch (ArgumentException) { check(true, "Reject unsafe or unrelated problem URL"); }
        }
        var d = new TrainingData { Accounts = new() { [JudgePlatform.Codeforces] = "fixture-cf" } };
        var start = DateTimeOffset.Parse("2026-10-25T12:00:00Z");
        var contest = new TrainingContest { Id = "cf/2000", Title = "old", WantVp = true, VpAt = start, Teammates = "队友", Notes = "保留" };
        d.Contests.Add(contest); d.MergeContests([new() { Id = "cf/2000", Title = "new", Start = start.AddDays(1) }]);
        check(d.Contests.Count == 1 && contest.Title == "new" && contest.WantVp && contest.VpAt == start && contest.Teammates == "队友" && contest.Notes == "保留", "Schedule refresh preserves VP plans, teammates, and notes");
        d.Upsolves.Add(new UpsolveItem { Platform = JudgePlatform.Codeforces, ProblemKey = "2000/A" });
        var ac = new JudgeSubmission(JudgePlatform.Codeforces, "123", "someone_else", "2000/A", "A", "https://codeforces.com/contest/2000/problem/A", "OK", start);
        d.MergeSubmissions([ac]); check(d.Upsolves[0].State == PracticeState.Pending, "Another account's AC cannot complete the current account's task");
        d.MergeSubmissions([ac with { Account = "fixture-cf", Verdict = "WRONG_ANSWER" }]);
        check(d.Upsolves[0].State == PracticeState.Pending, "Wrong answers do not complete upsolve tasks");
        d.MergeSubmissions([ac with { Account = "fixture-cf", Id = "124" }, ac with { Account = "fixture-cf", Id = "124" }]);
        check(d.Upsolves[0].State == PracticeState.Done && d.Submissions.Count == 3 && d.Upsolves[0].AcceptedBy == "fixture-cf", "AC updates completion once and duplicate submissions are removed");
        d.MergeSubmissions([ac with { Account = "fixture-cf", Id = "125", Verdict = "TESTING" }]);
        d.MergeSubmissions([ac with { Account = "fixture-cf", Id = "125", Verdict = "OK" }]);
        check(d.Submissions.Single(s => s.Id == "125").Accepted, "A rejudged or formerly pending submission updates its cached verdict");
        check(new TrainingContest { Start = start, End = null }.Status(start.AddHours(1)) == "已开赛", "Unknown contest end times are never assumed to be live indefinitely");
        var html = "<table><tbody><tr><td>123</td><td><a href='/problem/456'>Problem</a></td><td>fixture-user</td><td>100</td><td>1</td><td>1</td><td>C++</td><td>1 KB</td><td>2026-10-25 20:00:00</td></tr></tbody></table>";
        var score = TrainingParsers.HtmlSubmissions(html, JudgePlatform.Qoj, "fixture-user").Single();
        check(!score.Accepted && score.Time == start, "QOJ raw numeric scores are not mistaken for AC and times use UTC+8");
        check(TrainingParsers.HtmlSubmissions(html.Replace("<td>100</td>", "<td>100*</td>"), JudgePlatform.Qoj, "fixture-user").Single().Accepted, "QOJ full-score marker is recognized as acceptance");
        check(TrainingParsers.HtmlSubmissions(html.Replace("<td>100</td>", "<td>AC ✓</td>"), JudgePlatform.Qoj, "target-user").Single() is { Accepted: true, Account: "target-user" } &&
            !TrainingParsers.HtmlSubmissions(html.Replace("<td>100</td>", "<td>AC , TL</td>"), JudgePlatform.Qoj, "target-user").Single().Accepted &&
            (score with { Verdict = "AC ✓" }).Accepted,
            "QOJ recognizes AC checkmarks for the bound target while mixed AC and failure results stay non-AC");
        try { TrainingParsers.HtmlSubmissions("<html>Please sign in</html>", JudgePlatform.Qoj, "fixture-user"); throw new Exception("Login accepted"); }
        catch (InvalidDataException) { check(true, "Login/challenge pages fail explicitly instead of returning empty history"); }
        var at = "<table><tr><td><time>2026-10-31 21:00:00+0900</time></td><td><a href='/contests/abc482'>ABC 482</a></td><td>01:40</td></tr></table>";
        var abc = TrainingParsers.AtCoderContests(at).Single();
        check(abc.Start == DateTimeOffset.Parse("2026-10-31T20:00:00+08:00") && abc.End - abc.Start == TimeSpan.FromMinutes(100), "AtCoder Japanese start time converts to Beijing with actual duration");
        var nc = "<div data-json='{&amp;quot;contestId&amp;quot;:123,&amp;quot;contestName&amp;quot;:&amp;quot;牛客周赛&amp;quot;,&amp;quot;contestStartTime&amp;quot;:1793358000000,&amp;quot;contestEndTime&amp;quot;:1793365200000}'></div>";
        check(TrainingParsers.NowcoderContests(nc).Single().End - TrainingParsers.NowcoderContests(nc).Single().Start == TimeSpan.FromHours(2), "Nowcoder double-escaped contest attributes preserve official duration");
        var folder = Path.Combine(Path.GetTempPath(), "pig-training-" + Guid.NewGuid().ToString("N"));
        d.LuoguPassedProblems = new("123", [new("P1000", "Fixture", "https://www.luogu.com.cn/problem/P1000")]);
        try
        {
            var store = new TrainingStore(folder); store.Save(d);
            check(store.Load().Upsolves[0].AcceptedBy == "fixture-cf", "Training plans, accounts and AC provenance round-trip through local storage");
            check(store.Load().LuoguPassedProblems?.Problems.Single().Key == "P1000", "Luogu's public solved snapshot survives restarting");
            File.WriteAllText(store.Pathname, "{broken");
            try { store.Load(); throw new Exception("Corrupt data replaced"); }
            catch (JsonException) { check(File.ReadAllText(store.Pathname) == "{broken", "Corrupt training data is preserved for recovery"); }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        using var client = new TrainingClient(new FixtureHandler());
        try { await client.Submissions(JudgePlatform.Qoj, "fixture-user", null, CancellationToken.None); throw new Exception("403 hidden"); }
        catch (HttpRequestException e) { check(e.StatusCode == HttpStatusCode.Forbidden, "Source HTTP 403 stays distinguishable from an empty account"); }
        await TrackerChecks(check, start);
        using var luoguClient = new TrainingClient(new LuoguFixtureHandler());
        var solved = await luoguClient.LuoguPassedProblems("123", default);
        check(solved.Account == "123" && solved.Problems.Count == 2 && solved.Problems[0].Key == "P1000", "Luogu sync reads and deduplicates the public solved list without fabricating submission times");
        var luoguData = new TrainingData { Accounts = new() { [JudgePlatform.Luogu] = "123" }, LuoguPassedProblems = solved,
            Upsolves = [new() { Platform = JudgePlatform.Luogu, ProblemKey = "P1000" }] };
        luoguData.ApplyAccepted();
        check(luoguData.Upsolves[0].State == PracticeState.Done && luoguData.Upsolves[0].AcceptedAt == null,
            "A known Luogu solved problem completes practice without inventing an acceptance date");
        try { await luoguClient.LuoguPassedProblems("456", default); throw new Exception("Account mismatch hidden"); }
        catch (InvalidDataException) { check(true, "Luogu rejects a public profile belonging to another account"); }
        using var practiceClient = new TrainingClient(new PracticeFixtureHandler());
        var history = await practiceClient.Submissions(JudgePlatform.Nowcoder, "123456789", null, default);
        check(history.Items.Count == 6 && history.CoveredFrom == DateTimeOffset.MinValue,
            "Nowcoder follows pagination metadata past five pages even without next-page links");
        var recent = await practiceClient.Submissions(JudgePlatform.Nowcoder, "123456789", start.AddDays(1), default);
        check(recent.Items.Count == 1 && recent.CoveredFrom != DateTimeOffset.MinValue,
            "Nowcoder incremental reads retain the timestamp boundary without claiming full history");
    }

    private static async Task TrackerChecks(Action<bool, string> check, DateTimeOffset start)
    {
        const string account = "123456789";
        var handler = new TrackerFixtureHandler(start);
        using var client = new TrainingClient(handler);
        var batch = await client.NowcoderTrackerSubmissions(account, null, default);
        check(handler.Pages.SequenceEqual([1, 2]) && batch.Items.Count == 101 && batch.CoveredThrough == start,
            "Tracker reads full pages and stops on the short page regardless of the reported page count");
        check(batch.Items[0].Accepted && batch.Items[0].ProblemKey == "309177" && batch.Items[0].Time == start &&
            batch.Items[^1].Accepted && TrainingIdentity.Problem(batch.Items[^1].Url).Key == batch.Items[^1].ProblemKey,
            "Tracker parses verdicts and milliseconds, prefers the shared contest problem ID and supports UUID links");
        var data = new TrainingData();
        var practice = batch.Items[0] with { Verdict = "通过" };
        data.MergeSubmissions([practice]);
        data.MergeSubmissions(batch.Items);
        data.MergeSubmissions(batch.Items);
        check(data.Submissions.Count == 101 && data.Submissions.Count(s => s.Accepted) == 100,
            "Tracker merges overlapping submission IDs while counting separate AC submissions of the same problem");
        handler.Pages.Clear();
        await client.NowcoderTrackerSubmissions(account, batch.CoveredThrough, default);
        check(handler.Pages.SequenceEqual([1]), "Tracker incremental sync stops after the previous timestamp boundary");
        try { TrainingParsers.NowcoderTrackerSubmissions("{\"success\":false}", account); throw new Exception("Tracker error hidden"); }
        catch (InvalidDataException) { check(true, "Tracker reports a rejected response instead of treating it as empty history"); }
    }

    public static async Task Live(string root)
    {
        var data = new TrainingData { Accounts = new() { [JudgePlatform.Codeforces] = "fixture-cf", [JudgePlatform.AtCoder] = "fixture-user", [JudgePlatform.Nowcoder] = "123456789", [JudgePlatform.Qoj] = "fixture-user" } };
        using var client = new TrainingClient();
        foreach (var p in Enum.GetValues<JudgePlatform>())
        {
            var messages = new List<string>();
            if (p != JudgePlatform.Qoj)
            {
                try { var cs = await client.Contests(p, default); data.MergeContests(cs.Where(c => c.Start >= DateTimeOffset.UtcNow.AddDays(-120))); messages.Add($"赛程 {cs.Count} 场"); }
                catch (Exception e) { messages.Add("赛程失败：" + e.Message); }
            }
            if (p == JudgePlatform.Codeforces) await Task.Delay(2100);
            try
            {
                var batch = await client.Submissions(p, data.Accounts[p], null, default);
                data.MergeSubmissions(batch.Items); if (batch.Items.Count > 0) data.SubmissionSyncAt[p] = batch.Items.Max(s => s.Time);
                messages.Add($"提交 {batch.Items.Count} 条，{batch.Description}");
            }
            catch (Exception e) { messages.Add("提交失败：" + e.Message); }
            data.SyncMessages[p] = string.Join("；", messages); Console.WriteLine(TrainingIdentity.Name(p) + ": " + data.SyncMessages[p]);
        }
        new TrainingStore(Path.Combine(root, ".work", "oj")).Save(data);
        Console.WriteLine($"Live data: {data.Contests.Count} contests, {data.Submissions.Count} submissions");
    }

    public static async Task LiveImports(string root)
    {
        var data = new TrainingStore(Path.Combine(root, ".work", "oj")).Load();
        using var client = new TrainingClient();
        var report = new List<string>();
        foreach (var p in new[] { JudgePlatform.Codeforces, JudgePlatform.AtCoder, JudgePlatform.Nowcoder })
        {
            var contest = data.Contests.Where(c => c.Platform == p && c.End < DateTimeOffset.UtcNow).MaxBy(c => c.Start)!;
            var problems = await client.ContestProblems(contest, default);
            report.Add($"{TrainingIdentity.Name(p)}: {contest.Title}: {problems.Count} problems");
            if (p == JudgePlatform.Nowcoder)
            {
                var item = new UpsolveItem { Platform = p, ProblemKey = "contest/" + new Uri(contest.Url).Segments.Last() + "/A", Title = "contest/A" };
                await client.NormalizeProblem(item, default);
                if (item.ProblemKey.StartsWith("contest/")) throw new Exception("Nowcoder canonicalization failed");
                report.Add("Nowcoder contest A canonicalized to " + item.ProblemKey);
            }
            Console.WriteLine(report.Last());
        }
        File.WriteAllLines(Path.Combine(root, ".work", "oj", "import-report.txt"), report);
    }

    private sealed class FixtureHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("Forbidden", Encoding.UTF8) });
    }

    private sealed class PracticeFixtureHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var page = int.Parse(request.RequestUri!.Query.Split("page=")[^1]);
            var html = $"<ul data-total='6'></ul><table><tbody><tr><td>{page}</td><td><a href='/acm/problem/{page}'>Problem</a></td>" +
                "<td>通过</td><td>100</td><td>1</td><td>1</td><td>C++</td><td>1 KB</td><td>2026-10-25 20:00:00</td></tr></tbody></table>";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(html, Encoding.UTF8) });
        }
    }

    private sealed class LuoguFixtureHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var json = "{\"data\":{\"user\":{\"uid\":123},\"passed\":[{\"pid\":\"P1000\",\"name\":\"Fixture\"},{\"pid\":\"P1000\",\"name\":\"Fixture\"},{\"pid\":\"P1001\",\"name\":\"Other\"}]}}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent("<script id=\"lentille-context\" type=\"application/json\">" + json + "</script>", Encoding.UTF8) });
        }
    }

    private sealed class TrackerFixtureHandler(DateTimeOffset start) : HttpMessageHandler
    {
        public List<int> Pages { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method != HttpMethod.Post || request.RequestUri?.Host != "gw-c.nowcoder.com" || request.Content == null)
                throw new InvalidOperationException("Unexpected Tracker request");
            using var payload = JsonDocument.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
            var page = payload.RootElement.GetProperty("pageNo").GetInt32();
            if (payload.RootElement.GetProperty("userId").GetInt64() != 123456789 || payload.RootElement.GetProperty("pageSize").GetInt32() != 100)
                throw new InvalidOperationException("Unexpected Tracker request parameters");
            Pages.Add(page);
            var records = Enumerable.Range(page == 1 ? 0 : 100, page == 1 ? 100 : 1).Select(i => new
            {
                problem = new { id = i < 100 ? 309177 : 0, questionUuid = "0123456789abcdef0123456789abcdef", title = "Fixture problem" },
                submission = new { id = 1000 + i, createdDate = start.AddSeconds(-i).ToUnixTimeMilliseconds() },
                status = new { desc = i == 1 ? "答案错误" : i == 100 ? "正确" : "答案正确" }
            });
            var json = JsonSerializer.Serialize(new { success = true, data = new { totalPage = 1, records } });
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
}
