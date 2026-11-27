using System.Text.RegularExpressions;

namespace PigPigMe.Core;

public sealed record PracticeUpdate(int Contests, int Problems);

public static class TrainingAutomation
{
    public static bool SupportedSeries(TrainingContest contest) => !contest.Custom && contest.Platform switch
    {
        JudgePlatform.Codeforces => Regex.IsMatch(contest.Title, @"Div\.?\s*\(?[23]\)?", RegexOptions.IgnoreCase),
        JudgePlatform.AtCoder => Regex.IsMatch(contest.Url, @"/contests/abc\d+/?$", RegexOptions.IgnoreCase),
        JudgePlatform.Nowcoder => Regex.IsMatch(contest.Title, "周赛|月赛|练习赛"),
        _ => false
    };

    public static IEnumerable<TrainingContest> Eligible(TrainingData data, JudgePlatform platform, DateTimeOffset now) =>
        data.Contests.Where(c => c.Platform == platform && SupportedSeries(c) && c.Start >= now.AddDays(-120) &&
            c.End != null && c.End <= now.AddMinutes(-15));

    public static void RecordCoverage(TrainingData data, JudgePlatform platform, string account, SubmissionBatch batch)
    {
        if (batch.CoveredFrom == null || batch.CoveredThrough == null) return;
        var from = batch.CoveredFrom.Value; var through = batch.CoveredThrough.Value;
        if (through < from) return;
        if (data.Coverage.TryGetValue(platform, out var old) && old.Account.Equals(account, StringComparison.OrdinalIgnoreCase) &&
            from <= old.Through && through >= old.From)
        { from = from < old.From ? from : old.From; through = through > old.Through ? through : old.Through; }
        data.Coverage[platform] = new(account, from, through);
    }

    public static PracticeUpdate Update(TrainingData data, JudgePlatform platform, DateTimeOffset now)
    {
        var account = data.Accounts.GetValueOrDefault(platform, "");
        if (account.Length == 0 || !data.Coverage.TryGetValue(platform, out var coverage) ||
            !coverage.Account.Equals(account, StringComparison.OrdinalIgnoreCase) || coverage.Through < now.AddMinutes(-20)) return new(0, 0);
        var submissions = data.Submissions.Where(s => s.Platform == platform && s.Account.Equals(account, StringComparison.OrdinalIgnoreCase)).ToList();
        var addedContests = 0; var addedProblems = 0;
        foreach (var contest in Eligible(data, platform, now))
        {
            // Absence is evidence only when the successful sync covers the whole period
            // since the problems became available. A truncated/failed history is unknown.
            if (contest.Problems.Count == 0 || coverage.From > contest.Start || coverage.Through < contest.End) continue;
            if (contest.AutomaticVpFor.Length > 0 && !data.IsCurrent(contest))
            { contest.WantVp = contest.VpDone = false; contest.AutomaticVpFor = ""; }
            var keys = contest.Problems.Select(p => p.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var attempted = submissions.Any(s => keys.Contains(s.ProblemKey) || platform == JudgePlatform.Codeforces &&
                contest.Id.StartsWith("cf/") && s.ProblemKey.StartsWith(contest.Id[3..] + "/", StringComparison.OrdinalIgnoreCase) ||
                platform == JudgePlatform.AtCoder && s.Url.StartsWith(contest.Url.TrimEnd('/') + "/tasks/", StringComparison.OrdinalIgnoreCase));
            if (!attempted)
            {
                // Older desktop builds stored removed VP entries under "vp".
                if (!contest.WantVp && !contest.VpDone &&
                    !data.IgnoredAutomatic.Contains(data.AutomaticKey(platform, "contest", contest.Id)) &&
                    !data.IgnoredAutomatic.Contains(data.AutomaticKey(platform, "vp", contest.Id)))
                { contest.WantVp = true; contest.AutomaticVpFor = account; addedContests++; }
                continue;
            }
            if (contest.AutomaticVpFor.Length > 0 && !contest.VpDone)
            { contest.WantVp = false; contest.AutomaticVpFor = ""; }
            foreach (var problem in contest.Problems)
            {
                if (submissions.Any(s => s.Accepted && s.ProblemKey.Equals(problem.Key, StringComparison.OrdinalIgnoreCase)) ||
                    data.Upsolves.Any(p => p.Platform == platform && p.ProblemKey.Equals(problem.Key, StringComparison.OrdinalIgnoreCase) && data.IsCurrent(p)) ||
                    data.IgnoredAutomatic.Contains(data.AutomaticKey(platform, "problem", problem.Key))) continue;
                data.Upsolves.Add(new UpsolveItem { Platform = platform, ProblemKey = problem.Key, Title = problem.Title, Url = problem.Url,
                    Contest = contest.Title, SourceContestId = contest.Id, AutomaticFor = account }); addedProblems++;
            }
        }
        data.ApplyAccepted();
        return new(addedContests, addedProblems);
    }
}
