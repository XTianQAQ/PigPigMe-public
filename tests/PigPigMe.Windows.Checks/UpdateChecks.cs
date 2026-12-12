using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using PigPigMe.Windows.Updates;

internal static partial class Program
{
    private static void UpdateChecks(string folder)
    {
        Directory.CreateDirectory(folder);
        var bytes = new byte[] { 1, 3, 5, 7 };
        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        var expectedHash = digest;
        var api = """
            [
              {"tag_name":"v90.0.0","assets":[{"name":"PigPigMe-osx-x64.zip","size":4},{"name":"SHA256SUMS.txt"}]},
              {"tag_name":"v99.0.0","draft":true,"assets":[{"name":"PigPigMe-win-x64.zip","size":4},{"name":"SHA256SUMS.txt"}]},
              {"tag_name":"v4.0.0","prerelease":true,"assets":[{"name":"PigPigMe-win-x64.zip","size":4},{"name":"SHA256SUMS.txt"}]},
              {"tag_name":"v4.0.0-preview.1","assets":[{"name":"PigPigMe-win-x64.zip","size":4},{"name":"SHA256SUMS.txt"}]},
              {"tag_name":"v3.0.0","assets":[{"name":"PigPigMe-win-x64.zip","size":4}]},
              {"tag_name":"v2.9.0","assets":[{"name":"PigPigMe-win-x64.zip","size":4},{"name":"SHA256SUMS.txt"}]},
              {"tag_name":"windows-v2.10.0","body":"## 更新内容\n\n- 支持更新","assets":[{"name":"PigPigMe-win-x64.zip","size":4},{"name":"SHA256SUMS.txt"}]}
            ]
            """;
        using var http = new HttpClient(new UpdateFixture(uri =>
            uri.Host == "api.github.com" ? new StringContent(api) :
            uri.AbsolutePath.EndsWith(WindowsUpdateClient.ChecksumName, StringComparison.Ordinal)
                ? new StringContent($"{expectedHash}  {WindowsUpdateClient.PackageName}\n")
                : new ByteArrayContent(bytes)));
        var client = new WindowsUpdateClient(http);
        var found = client.FindAsync("1.0.0", default).GetAwaiter().GetResult();
        Require(found?.Tag == "windows-v2.10.0" && found.Notes.StartsWith("更新内容"),
            "Windows selects the newest numeric stable tag with both assets and shows its GitHub notes");
        Require(client.FindAsync("2.10.0", default).GetAwaiter().GetResult() == null &&
                client.FindAsync("2.10.0-rc.1", default).GetAwaiter().GetResult()?.Tag == found!.Tag,
            "A matching stable build is current, while a local preview can upgrade to that stable release");

        Require(found!.Asset(WindowsUpdateClient.PackageName).AbsolutePath.EndsWith(
                "/windows-v2.10.0/PigPigMe-win-x64.zip", StringComparison.Ordinal) &&
                WindowsUpdateClient.MatchesVersion("windows-v1.0.0", "1.0.0") &&
                WindowsUpdateClient.MatchesVersion("v1.0.0", "1.0.0") &&
                !WindowsUpdateClient.MatchesVersion(null, "1.0.0") &&
                !WindowsUpdateClient.MatchesVersion("windows-v1.0.1", "1.0.0"),
            "Windows preserves the release URL and verifies exact versions for Windows and legacy tags");
        Require(new[] { "macos-v3.0.0", "windows-v3.0.0-beta", "windows-v3.0", "windows-v03.0.0", "windows-windows-v3.0.0" }
                .All(tag => !WindowsUpdateClient.TryStableVersion(tag, out _)),
            "Incomplete, non-Windows, preview and malformed Windows tags are rejected");

        var download = Path.Combine(folder, WindowsUpdateClient.PackageName);
        var progress = 0;
        client.DownloadAsync(found!, download, new UpdateProgress(value => progress = value), default).GetAwaiter().GetResult();
        Require(File.ReadAllBytes(download).SequenceEqual(bytes) && progress == 100,
            "A verified download retains its bytes and reports completion");
        File.Delete(download);
        expectedHash = new string('0', 64);
        try { client.DownloadAsync(found!, download, new UpdateProgress(_ => { }), default).GetAwaiter().GetResult(); }
        catch (InvalidDataException) { Require(!File.Exists(download), "A SHA-256 mismatch deletes the rejected download"); }
        Require(!File.Exists(download), "A rejected download cannot be passed to the installer");
        expectedHash = digest;
        using var cancellation = new CancellationTokenSource();
        try { client.DownloadAsync(found!, download, new UpdateProgress(_ => cancellation.Cancel()), cancellation.Token).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { Require(!File.Exists(download), "Cancelling a download deletes the partial file"); }
        Require(!File.Exists(download), "A cancelled update cannot be passed to the installer");

        var stage = WindowsUpdateInstaller.CreateStage(folder);
        var payload = Path.Combine(stage, "PigPigMe");
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, "PigPigMe/PigPigMe.exe", "new version");
            WriteEntry(archive, "PigPigMe/PigPigMe.Core.dll", "new library");
            WriteEntry(archive, "PigPigMe/互动素材/说明.txt", "shipped guide");
            WriteEntry(archive, "PigPigMe/互动素材/待机状态/主要待机.png", "default");
            WriteEntry(archive, "PigPigMe/互动素材/点击/default.gif", "default");
        }
        memory.Position = 0;
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Read, leaveOpen: true))
            WindowsUpdateInstaller.Extract(archive, payload, default);
        Require(!Directory.Exists(Path.Combine(payload, "互动素材")), "Extraction leaves the local interaction folder alone");
        File.WriteAllText(Path.Combine(folder, "PigPigMe.exe"), "old version");
        var data = Path.Combine(folder, "user-data", "settings.json");
        File.WriteAllText(data, "user settings");
        var receipt = Path.Combine(folder, "user-data", "update-cache", "installed.json");
        var notice = new InstalledUpdate(found!.Tag, found.Notes, Path.GetFileName(stage));
        try { WindowsUpdateInstaller.ApplyFiles(folder, stage, () => throw new IOException("simulated installation failure")); }
        catch (IOException)
        {
            Require(File.ReadAllText(Path.Combine(folder, "PigPigMe.exe")) == "old version" &&
                !File.Exists(Path.Combine(folder, "PigPigMe.Core.dll")) && File.ReadAllText(data) == "user settings",
                "Installation failure restores previous files, removes new program files, and keeps user settings");
        }
        WindowsUpdateInstaller.ApplyFiles(folder, stage, () => File.WriteAllText(receipt, JsonSerializer.Serialize(notice)));
        Require(File.ReadAllText(Path.Combine(folder, "PigPigMe.exe")) == "new version" && File.ReadAllText(data) == "user settings",
            "Installation updates in place without moving user settings");
        Require(WindowsUpdateInstaller.TakeNotice(folder, "1.0.0") == null &&
                WindowsUpdateInstaller.TakeNotice(folder, "2.10.0") == notice &&
                WindowsUpdateInstaller.TakeNotice(folder, "2.10.0") == null,
            "The matching version consumes the post-install announcement exactly once");
        var inProgress = WindowsUpdateInstaller.CreateStage(folder);
        WindowsUpdateInstaller.CleanInstalledStages(folder);
        Require(!Directory.Exists(stage) && Directory.Exists(inProgress),
            "A later startup cleans completed update files and preserves unfinished stages");

        using var panel = new UpdatePanel(folder, client, found, () => { });
        _ = panel.Handle;
        var notes = Field<RichTextBox>(panel, "notes");
        _ = notes.Handle;
        Require(Field<Label>(panel, "summary").Text.Contains(found.Tag) &&
            Field<Button>(panel, "action").Text == "下载更新" && Field<Button>(panel, "close").Text == "稍后" &&
            notes.Text.Contains("支持更新"),
            "The update dialog shows both versions, GitHub notes, and a download action");
        Require(notes.BorderStyle == BorderStyle.None && notes.ClientSize == notes.Size,
            "The update notes have no native border inside the themed panel");
    }

    private static void WriteEntry(ZipArchive archive, string name, string content)
    {
        using var stream = archive.CreateEntry(name).Open();
        using var writer = new StreamWriter(stream);
        writer.Write(content);
    }

    private sealed class UpdateFixture(Func<Uri, HttpContent> content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content(request.RequestUri!) });
    }

    private sealed class UpdateProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
