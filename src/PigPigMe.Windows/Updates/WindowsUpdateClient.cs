using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PigPigMe.Windows.Updates;

internal sealed record WindowsRelease(string Tag, string Notes, long Size)
{
    public Uri Page => new($"{WindowsUpdateClient.Repository}/releases/tag/{Tag}");
    public Uri Asset(string name) => new($"{WindowsUpdateClient.Repository}/releases/download/{Tag}/{name}");
}

internal sealed class WindowsUpdateClient
{
    internal const string Repository = "https://github.com/XTianQAQ/PigPigMe-public";
    internal const string PackageName = "PigPigMe-win-x64.zip";
    internal const string ChecksumName = "SHA256SUMS.txt";
    internal const long MaxPackageSize = 512L * 1024 * 1024;
    private const string Api = "https://api.github.com/repos/XTianQAQ/PigPigMe-public/releases";
    private static readonly Regex StableTag = new(@"^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z", RegexOptions.CultureInvariant);
    private static readonly HttpClient SharedHttp = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = Timeout.InfiniteTimeSpan,
        DefaultRequestHeaders = { UserAgent = { new ProductInfoHeaderValue("PigPigMe", "1.0") } }
    };
    private readonly HttpClient http;

    internal WindowsUpdateClient(HttpClient? http = null) => this.http = http ?? SharedHttp;

    internal static string CurrentVersion => Assembly.GetExecutingAssembly()
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
    internal static bool Supported => System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture
        == System.Runtime.InteropServices.Architecture.X64;

    internal async Task<WindowsRelease?> FindAsync(string current, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var currentVersion = Version.Parse(current.Split('-')[0]);
        var preview = current.Contains('-');
        WindowsRelease? best = null;
        var bestVersion = currentVersion;
        for (var page = 1; page <= 10; page++)
        {
            using var response = await GetAsync(new($"{Api}?per_page=100&page={page}"), true, timeout.Token).ConfigureAwait(false);
            using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            var releases = await JsonSerializer.DeserializeAsync<GitHubRelease[]>(stream, cancellationToken: timeout.Token).ConfigureAwait(false)
                ?? throw new InvalidDataException("GitHub 返回了空的发布列表。");
            foreach (var release in releases)
            {
                if (release.Draft || release.Prerelease || release.Tag is not { } tag || !TryStableVersion(tag, out var version)
                    || version < bestVersion || (version == bestVersion && (!preview || best != null)))
                    continue;
                var zip = release.Assets?.FirstOrDefault(asset => asset.Name == PackageName && asset.Size is > 0 and <= MaxPackageSize);
                if (zip == null || release.Assets?.Any(asset => asset.Name == ChecksumName) != true) continue;
                best = new(tag, FormatNotes(release.Body), zip.Size);
                bestVersion = version;
            }
            if (releases.Length < 100) break;
        }
        return best;
    }

    internal async Task DownloadAsync(WindowsRelease release, string path, IProgress<int> progress, CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(20));
        var token = timeout.Token;
        if (!TryStableVersion(release.Tag, out _) || release.Size is <= 0 or > MaxPackageSize)
            throw new InvalidDataException("更新包信息无效。");

        using var sums = await GetAsync(release.Asset(ChecksumName), false, token).ConfigureAwait(false);
        using var checksumStream = await sums.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var checksumBytes = new byte[16 * 1024 + 1];
        var count = await checksumStream.ReadAtLeastAsync(checksumBytes, checksumBytes.Length, false, token).ConfigureAwait(false);
        if (count == checksumBytes.Length) throw new InvalidDataException("SHA-256 校验文件过大。");
        var expected = ReadChecksum(Encoding.UTF8.GetString(checksumBytes, 0, count).TrimStart('\uFEFF'));

        var created = false;
        try
        {
            using var response = await GetAsync(release.Asset(PackageName), false, token).ConfigureAwait(false);
            if (response.Content.Headers.ContentLength is long size && size != release.Size)
                throw new InvalidDataException("更新包大小与 GitHub 公告不符。");
            using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            created = true;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[81920];
            long received = 0;
            var lastProgress = -1;
            int read;
            while ((read = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
            {
                received += read;
                if (received > release.Size) throw new InvalidDataException("更新包超过公告中的大小。");
                hash.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                var percentage = (int)(received * 100 / release.Size);
                if (percentage != lastProgress) progress.Report(lastProgress = percentage);
            }
            if (received != release.Size || !hash.GetHashAndReset().AsSpan().SequenceEqual(expected))
                throw new InvalidDataException("更新包未通过 SHA-256 校验，请重新下载。");
        }
        catch
        {
            if (created) File.Delete(path);
            throw;
        }
    }

    private async Task<HttpResponseMessage> GetAsync(Uri uri, bool api, CancellationToken token)
    {
        for (var redirects = 0; redirects < 6; redirects++)
        {
            var trusted = api ? uri.Host == "api.github.com" :
                uri.Host is "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github-releases.githubusercontent.com";
            if (uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 || !trusted)
                throw new InvalidDataException("GitHub 更新地址无效。");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            if (api) request.Headers.Accept.ParseAdd("application/vnd.github+json");
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.IsSuccessStatusCode) return response;
            using (response)
            {
                if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location && !api)
                    uri = new Uri(uri, location);
                else
                    throw new HttpRequestException(response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests
                        ? "GitHub 暂时限制了请求次数，请稍后再试。" : $"GitHub 请求失败（HTTP {(int)response.StatusCode}）。");
            }
        }
        throw new IOException("GitHub 下载重定向次数过多。");
    }

    internal static bool TryStableVersion(string tag, out Version version)
    {
        const string prefix = "windows-";
        if (tag.StartsWith(prefix, StringComparison.Ordinal)) tag = tag[prefix.Length..];
        if (StableTag.IsMatch(tag) && Version.TryParse(tag[1..], out var parsed))
        {
            version = parsed;
            return true;
        }
        version = new(0, 0, 0);
        return false;
    }

    internal static bool MatchesVersion(string? tag, string? version) =>
        tag != null && TryStableVersion(tag, out var parsed) && parsed.ToString() == version;

    private static byte[] ReadChecksum(string text)
    {
        var lines = text.Split('\n').Select(line => line.Trim().Split([' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length == 2 && parts[1].TrimStart().TrimStart('*') == PackageName).ToArray();
        if (lines.Length != 1 || lines[0][0].Length != 64 ||
            !lines[0][0].All(Uri.IsHexDigit))
            throw new InvalidDataException("GitHub 校验文件缺少唯一有效的 Windows SHA-256。");
        return Convert.FromHexString(lines[0][0]);
    }

    private static string FormatNotes(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes)) return "此版本没有附更新说明。";
        var content = notes.Trim();
        if (content.Length > 24_000) content = content[..24_000] + "\n\n完整公告请在 GitHub 查看。";
        return Regex.Replace(content, @"^ {0,3}#{1,6} +", "", RegexOptions.Multiline)
            .Replace("**", "").Replace("\0", "");
    }

    private sealed record GitHubRelease(
        [property: JsonPropertyName("tag_name")] string? Tag,
        [property: JsonPropertyName("body")] string? Body,
        [property: JsonPropertyName("draft")] bool Draft,
        [property: JsonPropertyName("prerelease")] bool Prerelease,
        [property: JsonPropertyName("assets")] GitHubAsset[]? Assets);

    private sealed record GitHubAsset(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("size")] long Size);
}
