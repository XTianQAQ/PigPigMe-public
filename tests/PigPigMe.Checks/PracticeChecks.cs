using System.Net;
using System.Text;
using System.Text.Json;
using PigPigMe.Core;

internal static class PracticeChecks
{
    public static async Task Run(Action<bool, string> check)
    {
        var now = DateTimeOffset.Parse("2026-10-26T08:00:00Z");
        TrainingData Data() => new()
        {
            Accounts = new() { [JudgePlatform.Codeforces] = "owner" },
            Coverage = new() { [JudgePlatform.Codeforces] = new("owner", now.AddMonths(-2), now) },
            Contests = [new() { Id = "cf/2000", Platform = JudgePlatform.Codeforces, Title = "Round (Div. 2)",
                Url = "https://codeforces.com/contest/2000", Start = now.AddDays(-5), End = now.AddDays(-5).AddHours(2),
                Problems = [new("2000/A", "A", "https://codeforces.com/contest/2000/problem/A"), new("2000/B", "B", "https://codeforces.com/contest/2000/problem/B")] }]
        };
        var data = Data(); var contest = data.Contests[0];
        var added = TrainingAutomation.Update(data, JudgePlatform.Codeforces, now);
        check(added.Contests == 1 && added.Problems == 0 && contest.WantVp && contest.AutomaticVpFor == "owner",
            "An ended supported contest with fully covered empty history becomes one whole-contest VP entry");
        check(TrainingAutomation.Update(data, JudgePlatform.Codeforces, now) == new PracticeUpdate(0, 0), "Repeated automatic updates never duplicate VP entries");
        var attempt = new JudgeSubmission(JudgePlatform.Codeforces, "1", "owner", "2000/A", "A", "https://codeforces.com/contest/2000/problem/A", "WRONG_ANSWER", now.AddDays(-4));
        data.MergeSubmissions([attempt]); added = TrainingAutomation.Update(data, JudgePlatform.Codeforces, now);
        check(!contest.WantVp && added.Problems == 2 && data.Upsolves.Count == 2,
            "A first submission replaces an automatic whole VP with all not-yet-AC problems");
        data.MergeSubmissions([attempt with { Id = "2", Verdict = "OK" }]); TrainingAutomation.Update(data, JudgePlatform.Codeforces, now);
        check(data.Upsolves.Single(p => p.ProblemKey == "2000/A").State == PracticeState.Done && data.Upsolves.Count == 2,
            "Later AC completes an automatic problem without creating duplicates");
        data.Upsolves.RemoveAll(p => p.ProblemKey == "2000/B"); data.IgnoredAutomatic.Add(data.AutomaticKey(JudgePlatform.Codeforces, "problem", "2000/B"));
        check(TrainingAutomation.Update(data, JudgePlatform.Codeforces, now).Problems == 0, "Removing an automatic problem suppresses its reappearance");
        data = Data(); contest = data.Contests[0]; data.Submissions.Add(attempt with { Account = "someone_else" });
        check(TrainingAutomation.Update(data, JudgePlatform.Codeforces, now).Contests == 1, "Another account's submissions cannot count as participation");
        data.Accounts[JudgePlatform.Codeforces] = "new_owner";
        check(!data.IsCurrent(contest) && TrainingAutomation.Update(data, JudgePlatform.Codeforces, now).Contests == 0,
            "Switching accounts hides old automatic plans and requires fresh matching coverage");
        data.Coverage[JudgePlatform.Codeforces] = new("new_owner", now.AddMonths(-2), now); TrainingAutomation.Update(data, JudgePlatform.Codeforces, now);
        check(contest.AutomaticVpFor == "new_owner" && data.IsCurrent(contest), "Fresh coverage creates the new account's own automatic plan");
        data = Data(); data.Coverage.Clear();
        check(TrainingAutomation.Update(data, JudgePlatform.Codeforces, now) == new PracticeUpdate(0, 0), "A failed or never-successful sync cannot infer an empty history");
        data.Coverage[JudgePlatform.Codeforces] = new("owner", now.AddDays(-1), now);
        check(TrainingAutomation.Update(data, JudgePlatform.Codeforces, now).Contests == 0, "Truncated history cannot classify older contests as unplayed");
        data.Coverage[JudgePlatform.Codeforces] = new("owner", now.AddMonths(-2), now.AddHours(-1));
        check(TrainingAutomation.Update(data, JudgePlatform.Codeforces, now).Contests == 0, "A backfill that has not caught up cannot infer missing participation");
        data = Data(); contest = data.Contests[0]; contest.Start = now.AddHours(-2); contest.End = now.AddMinutes(-5);
        check(TrainingAutomation.Update(data, JudgePlatform.Codeforces, now).Contests == 0, "Contests still running or within the publication grace period are excluded");
        data = Data(); contest = data.Contests[0]; contest.Custom = true;
        check(TrainingAutomation.Update(data, JudgePlatform.Codeforces, now).Contests == 0, "Custom regional and invitational VP plans stay under manual control");
        contest.Custom = false; contest.Title = "Round (Div. 4)";
        check(TrainingAutomation.Update(data, JudgePlatform.Codeforces, now).Contests == 0, "Unrequested contest series are excluded from automatic practice");
        check(TrainingAutomation.SupportedSeries(new() { Platform = JudgePlatform.AtCoder, Url = "https://atcoder.jp/contests/abc481" }) &&
            !TrainingAutomation.SupportedSeries(new() { Platform = JudgePlatform.AtCoder, Url = "https://atcoder.jp/contests/arc200" }) &&
            new[] { "牛客周赛", "牛客小白月赛", "牛客练习赛" }.All(t => TrainingAutomation.SupportedSeries(new() { Platform = JudgePlatform.Nowcoder, Title = t })),
            "Automatic scope is exactly ABC, CF Div.2/3, and the three requested Nowcoder series");
        data = Data(); contest = data.Contests[0]; contest.WantVp = true; contest.VpDone = true; contest.Teammates = "teammate"; data.Submissions.Add(attempt);
        TrainingAutomation.Update(data, JudgePlatform.Codeforces, now);
        check(contest.WantVp && contest.VpDone && contest.Teammates == "teammate", "Explicit VP completion and teammate plans survive automatic updates");
        data = Data(); data.IgnoredAutomatic.Add(data.AutomaticKey(JudgePlatform.Codeforces, "contest", "cf/2000"));
        check(TrainingAutomation.Update(data, JudgePlatform.Codeforces, now).Contests == 0, "Removed automatic contests are not immediately re-added");
        data = Data(); data.IgnoredAutomatic.Add(data.AutomaticKey(JudgePlatform.Codeforces, "vp", "cf/2000"));
        check(TrainingAutomation.Update(data, JudgePlatform.Codeforces, now).Contests == 0, "VP entries removed by older desktop builds stay removed");
        data = Data(); data.Submissions.Add(attempt with { ProblemKey = "2000/C" });
        check(TrainingAutomation.Update(data, JudgePlatform.Codeforces, now).Contests == 0 && data.Upsolves.Count == 2,
            "CF contest identity detects participation even when the public problem index omits a submitted problem");
        data = Data(); TrainingAutomation.RecordCoverage(data, JudgePlatform.Codeforces, "owner", new([], "partial", now.AddDays(-3), now.AddDays(1)));
        check(data.Coverage[JudgePlatform.Codeforces].From == now.AddMonths(-2) && data.Coverage[JudgePlatform.Codeforces].Through == now.AddDays(1),
            "Overlapping successful submission batches extend continuous coverage");
        check(TrainingIdentity.ContestPlatform("https://codeforces.com/gym/100000") == JudgePlatform.Codeforces &&
            TrainingIdentity.ContestPlatform("https://atcoder.jp/contests/abc481") == JudgePlatform.AtCoder,
            "Contest editor infers its source from the URL without a platform selector");
        var folder = Path.Combine(Path.GetTempPath(), "pig-practice-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new TrainingStore(folder); store.Save(data); var restored = store.Load();
            check(restored.Contests[0].Problems.Count == 2 && restored.Coverage.Count == 1, "Problem caches and successful sync coverage survive persistence");
            File.WriteAllText(store.Pathname, "{\"version\":1,\"accounts\":{\"Codeforces\":\"owner\"},\"contests\":[],\"upsolves\":[],\"submissions\":[],\"submissionSyncAt\":{},\"syncMessages\":{}}");
            check(store.Load().Coverage.Count == 0 && store.Load().IgnoredAutomatic.Count == 0, "Existing version-one data loads without a destructive migration");
        }
        finally { Directory.Delete(folder, true); }
        using var client = new TrainingClient(new BatchHandler());
        var empty = await client.Submissions(JudgePlatform.Codeforces, "owner", null, default);
        check(empty.CoveredFrom == DateTimeOffset.MinValue && empty.CoveredThrough > DateTimeOffset.UtcNow.AddMinutes(-1),
            "A successful complete empty CF response supplies evidence instead of an unknown result");
        var limited = await client.Submissions(JudgePlatform.Qoj, "owner", null, default);
        check(limited.Items.Count == 5 && limited.CoveredFrom > DateTimeOffset.MinValue && limited.Description.Contains("更早历史未覆盖"),
            "QOJ's five-page cap exposes its oldest covered timestamp rather than claiming all history");
    }

    public static async Task Live(string root)
    {
        var data = new TrainingStore(Path.Combine(root, "dist", "PigPigMe", "user-data")).Load();
        var destination = new TrainingStore(Path.Combine(root, ".work", "practice"));
        using var client = new TrainingClient();
        foreach (var platform in new[] { JudgePlatform.Codeforces, JudgePlatform.AtCoder, JudgePlatform.Nowcoder })
        {
            try
            {
                var account = data.Accounts[platform];
                var batch = await client.Submissions(platform, account, data.Coverage.ContainsKey(platform) && data.SubmissionSyncAt.TryGetValue(platform, out var last) ? last : null, default);
                data.MergeSubmissions(batch.Items); TrainingAutomation.RecordCoverage(data, platform, account, batch);
                if (batch.Items.Count > 0) data.SubmissionSyncAt[platform] = batch.Items.Max(s => s.Time);
                await client.CacheAutomaticProblems(data, platform, DateTimeOffset.UtcNow, default, Console.WriteLine);
                var added = TrainingAutomation.Update(data, platform, DateTimeOffset.UtcNow);
                data.SyncMessages[platform] = $"提交 {batch.Items.Count} 条；自动加入 {added.Contests} 场待 VP、{added.Problems} 道待补题";
                Console.WriteLine(TrainingIdentity.Name(platform) + ": " + data.SyncMessages[platform]);
            }
            catch (Exception error) { Console.WriteLine(TrainingIdentity.Name(platform) + ": " + error.Message); }
            destination.Save(data);
        }
        Console.WriteLine($"Preview saved: {data.Contests.Count(c => c.WantVp && data.IsCurrent(c) && !c.VpDone)} VP, {data.Upsolves.Count(p => data.IsCurrent(p) && p.State == PracticeState.Pending)} problems");
    }

    private sealed class BatchHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var text = request.RequestUri!.Host == "codeforces.com" ? "{\"status\":\"OK\",\"result\":[]}" :
                "<table><tbody><tr><td>1</td><td><a href='/problem/123'>A</a></td><td>owner</td><td>Accepted</td><td>1</td><td>C++</td><td>1KB</td><td>1</td><td>2026-10-25 20:00:00</td></tr></tbody></table>" +
                string.Join("", Enumerable.Range(2, 5).Select(p => $"<a href='?page={p}'>next</a>"));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8) });
        }
    }
}
