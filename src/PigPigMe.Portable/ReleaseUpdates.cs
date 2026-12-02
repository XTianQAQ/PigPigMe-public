using System.Net;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PigPigMe.Portable;

public sealed record UpdateNotes(string Tag, string Summary)
{
    public string ReleaseUrl => $"{ReleaseUpdates.Repository}/releases/tag/{Tag}";
}

public sealed record ReleaseUpdate(UpdateNotes Notes, string Package, long Size, string Digest)
{
    public string DownloadUrl => $"{ReleaseUpdates.Repository}/releases/download/{Notes.Tag}/{Package}";
}

public sealed class ReleaseUpdates(HttpClient http)
{
    internal const string Repository = "https://github.com/XTianQAQ/PigPigMe-public";
    private const string Api = "https://api.github.com/repos/XTianQAQ/PigPigMe-public/releases";
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private static readonly Regex VersionPattern = new(@"^v(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)(?:-[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*)?$", RegexOptions.CultureInvariant);
    private static readonly Regex DigestPattern = new("^sha256:[a-fA-F0-9]{64}$", RegexOptions.CultureInvariant);
    private static readonly Regex MarkdownLink = new(@"\[([^\]]+)\]\([^)]*\)");

    private sealed record Asset(string Name, string State, long Size, string? Digest);
    private sealed record Release(string TagName, bool Draft, bool Prerelease, string? Body, Asset[]? Assets);

    public static bool IsReleaseTag(string? tag) => tag != null && TryParse(tag, out _, out _);

    private static bool TryParse(string tag, out Version version, out string[] prerelease)
    {
        version = new Version();
        prerelease = [];
        if (tag.Length > 100 || !VersionPattern.IsMatch(tag)) return false;
        var parts = tag[1..].Split('-', 2);
        if (!Version.TryParse(parts[0], out var parsed)) return false;
        version = parsed;
        if (parts.Length == 2) prerelease = parts[1].Split('.');
        return prerelease.All(part => part.Length == 1 || part[0] != '0' || !part.All(char.IsAsciiDigit));
    }

    public static int CompareTags(string left, string right)
    {
        if (!TryParse(left, out var leftVersion, out var leftIds) || !TryParse(right, out var rightVersion, out var rightIds))
            throw new FormatException("发布版本号无效。");
        var comparison = leftVersion.CompareTo(rightVersion);
        if (comparison != 0) return comparison;
        if (leftIds.Length == 0 || rightIds.Length == 0) return rightIds.Length.CompareTo(leftIds.Length);
        for (var i = 0; i < Math.Min(leftIds.Length, rightIds.Length); i++)
        {
            var leftIsNumber = leftIds[i].All(char.IsAsciiDigit);
            var rightIsNumber = rightIds[i].All(char.IsAsciiDigit);
            if (leftIsNumber != rightIsNumber) return leftIsNumber ? -1 : 1;
            if (leftIsNumber && leftIds[i].Length != rightIds[i].Length)
                return leftIds[i].Length.CompareTo(rightIds[i].Length);
            comparison = string.CompareOrdinal(leftIds[i], rightIds[i]);
            if (comparison != 0) return comparison;
        }
        return leftIds.Length.CompareTo(rightIds.Length);
    }

    public async Task<ReleaseUpdate?> FindAsync(string currentTag, Architecture architecture, CancellationToken cancellation)
    {
        if (!TryParse(currentTag, out _, out var channel)) throw new FormatException("当前构建缺少有效发布版本号。");
        var package = architecture switch
        {
            Architecture.Arm64 => "PigPigMe-osx-arm64.zip",
            Architecture.X64 => "PigPigMe-osx-x64.zip",
            _ => throw new NotSupportedException("当前 Mac 架构没有对应的更新包。")
        };

        ReleaseUpdate? latest = null;
        for (var page = 1; ; page++)
        {
            var releases = await http.GetFromJsonAsync<Release[]>($"{Api}?per_page=100&page={page}", JsonOptions, cancellation) ?? [];
            foreach (var release in releases)
            {
                if (release.Draft || (release.Prerelease && channel.Length == 0) || !IsReleaseTag(release.TagName) ||
                    CompareTags(release.TagName, currentTag) <= 0 ||
                    (latest != null && CompareTags(release.TagName, latest.Notes.Tag) <= 0)) continue;
                var asset = release.Assets?.FirstOrDefault(a => a.Name == package && a.State == "uploaded" && a.Size > 0 &&
                    a.Digest != null && DigestPattern.IsMatch(a.Digest));
                if (asset != null) latest = new ReleaseUpdate(ToNotes(release), asset.Name, asset.Size, asset.Digest!);
            }
            if (releases.Length < 100) return latest;
        }
    }

    public async Task<UpdateNotes?> FindNotesAsync(string tag, CancellationToken cancellation)
    {
        if (!IsReleaseTag(tag)) return null;
        using var response = await http.GetAsync($"{Api}/tags/{tag}", cancellation);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        var release = await response.Content.ReadFromJsonAsync<Release>(JsonOptions, cancellation);
        return release is { Draft: false } && release.TagName == tag ? ToNotes(release) : null;
    }

    private static UpdateNotes ToNotes(Release release)
    {
        var lines = (release.Body ?? "").Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToArray();
        var heading = Array.FindIndex(lines, line => line.StartsWith('#') && line.TrimStart('#', ' ') == "更新内容");
        var content = heading >= 0 ? lines.Skip(heading + 1).TakeWhile(line => !line.StartsWith('#')) :
            lines.TakeWhile(line => !line.StartsWith('#') || line.TrimStart('#', ' ') != "下载与安装");
        var summary = string.Join("\n", content.Where(line => !line.StartsWith('#'))
            .Select(line => MarkdownLink.Replace(line, "$1").Replace("**", "").Replace("`", ""))
            .Take(4).Select(line => line.Length > 230 ? line[..230] + "…" : line));
        return new(release.TagName, summary.Length > 0 ? summary : "请查看 GitHub 上的完整发布说明。");
    }

    public async Task<string> DownloadAsync(ReleaseUpdate release, string folder, IProgress<double> progress, CancellationToken cancellation)
    {
        if (!IsReleaseTag(release.Notes.Tag) || release.Package is not ("PigPigMe-osx-arm64.zip" or "PigPigMe-osx-x64.zip") ||
            release.Size <= 0 || !DigestPattern.IsMatch(release.Digest)) throw new InvalidDataException("更新包资料无效。");
        Directory.CreateDirectory(folder);
        var destination = Path.Combine(folder, release.Package);
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using var response = await http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellation);
            response.EnsureSuccessStatusCode();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using var input = await response.Content.ReadAsStreamAsync(cancellation);
            long received = 0;
            await using (var output = File.Create(temporary))
            {
                var buffer = new byte[128 * 1024];
                int count;
                while ((count = await input.ReadAsync(buffer, cancellation)) > 0)
                {
                    received += count;
                    if (received > release.Size) throw new InvalidDataException("更新包大小与 GitHub 记录不符。");
                    hash.AppendData(buffer, 0, count);
                    await output.WriteAsync(buffer.AsMemory(0, count), cancellation);
                    progress.Report((double)received / release.Size);
                }
            }
            if (received != release.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Digest[7..], StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("更新包校验失败，请重新下载。");
            cancellation.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: true);
            return destination;
        }
        finally { File.Delete(temporary); }
    }
}
