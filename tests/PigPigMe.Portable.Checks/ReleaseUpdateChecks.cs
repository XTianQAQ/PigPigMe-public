using PigPigMe.Portable;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

internal static class ReleaseUpdateChecks
{
    public static async Task Run(string folder)
    {
        Check(ReleaseUpdates.CompareTags("v0.2.0-preview.10", "v0.2.0-preview.9") > 0 &&
            ReleaseUpdates.CompareTags("v0.2.0", "v0.2.0-preview.10") > 0 &&
            !ReleaseUpdates.IsReleaseTag("v0.2.0-preview.01"), "Release tags follow semantic version ordering");

        var zip = new byte[] { 15, 23, 45 };
        var digest = "sha256:" + Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant();
        const string arm = "PigPigMe-osx-arm64.zip";
        const string intel = "PigPigMe-osx-x64.zip";
        const string body = "## 更新内容\n- **待办**工具栏\n## 下载与安装\n- Install instructions";
        object Asset(string name, string? hash) => new { name, digest = hash, size = zip.Length, state = "uploaded" };
        object Release(string tag_name, bool draft, bool prerelease, params object[] assets) => new { tag_name, draft, prerelease, body, assets };
        var good = Release("v0.2.0-preview.10", false, true, Asset(arm, digest), Asset(intel, digest));
        using var handler = new FakeHandler(request =>
        {
            var url = request.RequestUri!;
            if (url.Host == "github.com")
            {
                Check(url.AbsolutePath == "/XTianQAQ/PigPigMe-public/releases/download/v0.2.0-preview.10/" + arm,
                    "Downloads use the verified release tag and expected asset name");
                return new(HttpStatusCode.OK) { Content = new ByteArrayContent(zip) };
            }
            if (url.AbsolutePath.EndsWith("/tags/v0.2.0-preview.10"))
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(good) };
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new[]
            {
                Release("v0.2.0-preview.9", false, true, Asset(arm, digest)), good,
                Release("v0.3.0-preview.1", false, true, Asset(intel, digest)),
                Release("v0.4.0", true, false, Asset(arm, digest)),
                Release("v0.2.1", false, false, Asset(arm, null))
            }) };
        });
        using var http = new HttpClient(handler);
        var releases = new ReleaseUpdates(http);
        var target = await releases.FindAsync("v0.2.0-preview.8", Architecture.Arm64, default);
        Check(target?.Notes.Tag == "v0.2.0-preview.10" && target.Package == arm,
            "Finds the highest compatible preview with a verified asset and skips drafts");
        Check(target!.Notes.Summary == "- 待办工具栏" &&
            await releases.FindNotesAsync(target.Notes.Tag, default) == target.Notes,
            "Uses the matching GitHub release notes and their changes section");
        var intelTarget = await releases.FindAsync("v0.2.0-preview.8", Architecture.X64, default);
        Check(intelTarget?.Notes.Tag == "v0.3.0-preview.1" && intelTarget.Package == intel &&
            await releases.FindAsync("v0.2.0", Architecture.Arm64, default) == null,
            "Selects Intel packages and filters prereleases for stable installations");

        var downloaded = await releases.DownloadAsync(target, Path.Combine(folder, "download"), new Progress<double>(), default);
        Check(File.ReadAllBytes(downloaded).SequenceEqual(zip), "Writes the completed download after SHA-256 verification");
        try
        {
            await releases.DownloadAsync(target with { Digest = "sha256:" + new string('0', 64) },
                Path.GetDirectoryName(downloaded)!, new Progress<double>(), default);
            throw new Exception("A bad download checksum was accepted.");
        }
        catch (InvalidDataException)
        {
            Check(File.ReadAllBytes(downloaded).SequenceEqual(zip) && Directory.GetFiles(Path.GetDirectoryName(downloaded)!).Length == 1,
                "A checksum mismatch preserves an earlier verified download and removes the partial file");
        }

        var receipt = Path.Combine(folder, "updates", "history.json");
        new UpdateHistory("v0.2.0-preview.8", target.Notes).Save(receipt);
        var history = UpdateHistory.Load(receipt)!;
        Check(!history.NeedsNotesFor(history.LastSeenTag) && history.NeedsNotesFor(target.Notes.Tag) && history.PendingNotes == target.Notes,
            "Downloaded notes are retained until a newer installed version starts");
        new UpdateHistory(target.Notes.Tag).Save(receipt);
        Check(!UpdateHistory.Load(receipt)!.NeedsNotesFor(target.Notes.Tag), "Acknowledged update notes are not shown again");
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
        Console.WriteLine("PASS " + description);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
