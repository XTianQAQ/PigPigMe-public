using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PigPigMe.Windows.Updates;

internal sealed record InstalledUpdate(string Tag, string Notes, string Stage);

internal static class WindowsUpdateInstaller
{
    internal const string ApplyArgument = "--apply-windows-update";
    internal const string InstanceMutex = @"Local\PigPigMe.DesktopPet.v1";
    private const string Cache = "user-data/update-cache";
    private const string Executable = "PigPigMe.exe";
    private const string Receipt = "installed.json";
    private const string Plan = "release.json";
    private const string Payload = "PigPigMe";
    private const string Worker = "selection-worker";
    private static readonly Regex ResourceCulture = new(@"^[a-z]{2,3}(?:-[a-z]{2,8})*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static string CreateStage(string root)
    {
        var stage = SafePath(root, $"{Cache}/{Guid.NewGuid():N}");
        Directory.CreateDirectory(stage);
        return stage;
    }

    internal static void Prepare(string stage, WindowsRelease release, CancellationToken token)
    {
        var payload = Path.Combine(stage, Payload);
        var zip = Path.Combine(stage, WindowsUpdateClient.PackageName);
        using (var archive = ZipFile.OpenRead(zip)) Extract(archive, payload, token);
        File.Delete(zip);
        foreach (var relative in new[] { Executable, "PigPigMe.dll", "PigPigMe.Core.dll", "hostfxr.dll",
            "assets/pig/pet.json", "assets/pig/idle.png", $"{Worker}/PigPigMe.SelectionWorker.exe" })
            if (!File.Exists(SafePath(payload, relative))) throw new InvalidDataException("更新包缺少 " + relative);
        var version = FileVersionInfo.GetVersionInfo(Path.Combine(payload, Executable)).ProductVersion?.Split('+')[0];
        if (!WindowsUpdateClient.MatchesVersion(release.Tag, version)) throw new InvalidDataException("更新包里的程序版本与 GitHub 发布标签不符。");
        token.ThrowIfCancellationRequested();
        File.WriteAllText(Path.Combine(stage, Plan), JsonSerializer.Serialize(
            new InstalledUpdate(release.Tag, release.Notes, Path.GetFileName(stage))));
    }

    internal static void Extract(ZipArchive archive, string payload, CancellationToken token)
    {
        if (archive.Entries.Count > 4000) throw new InvalidDataException("更新包包含过多文件。");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            var path = entry.FullName.Replace('\\', '/');
            if (path == Payload + "/" && entry.Length == 0) continue;
            if (!path.StartsWith(Payload + "/", StringComparison.Ordinal))
                throw new InvalidDataException("更新包的目录结构无效。");
            var relative = path[(Payload.Length + 1)..].TrimEnd('/');
            var destination = SafePath(payload, relative);
            if (path.EndsWith('/') && entry.Length == 0) continue;
            if (!seen.Add(relative)) throw new InvalidDataException("更新包包含重复文件。");
            // The interaction directory belongs to the user after the first extraction.
            if (relative.StartsWith("互动素材/", StringComparison.OrdinalIgnoreCase)) continue;
            if (!IsProgramFile(relative)) throw new InvalidDataException("更新包包含非程序文件：" + relative);
            total = checked(total + entry.Length);
            if (total > 1024L * 1024 * 1024) throw new InvalidDataException("解压后的更新包过大。");
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using var source = entry.Open();
            using var target = new FileStream(destination, FileMode.CreateNew);
            var buffer = new byte[81920];
            long written = 0;
            int count;
            while ((count = source.Read(buffer)) != 0)
            {
                token.ThrowIfCancellationRequested();
                written += count;
                if (written > entry.Length) throw new InvalidDataException("更新包文件大小无效。");
                target.Write(buffer, 0, count);
            }
            if (written != entry.Length) throw new InvalidDataException("更新包文件不完整。");
        }
    }

    private static bool IsProgramFile(string relative)
    {
        var parts = relative.Split('/');
        if (parts[0].Equals("assets", StringComparison.OrdinalIgnoreCase))
            return parts.Length >= 3 && parts[1].Equals("pig", StringComparison.OrdinalIgnoreCase);

        var file = parts[^1].ToLowerInvariant();
        var ext = Path.GetExtension(file);
        if (parts.Length == 1)
            return ext is ".dll" or ".xml" || file is "pigpigme.exe" or "createdump.exe" or
                "pigpigme.deps.json" or "pigpigme.runtimeconfig.json" or "使用说明.txt" or "发布说明.txt" or
                "license" or "third_party_notices.md" or "assets-license.md" or "privacy.md" or "security.md";
        if (parts[0].Equals(Worker, StringComparison.OrdinalIgnoreCase) && parts.Length == 2)
            return ext is ".dll" or ".xml" || file is "pigpigme.selectionworker.exe" or "createdump.exe" or
                "pigpigme.selectionworker.deps.json" or "pigpigme.selectionworker.runtimeconfig.json";
        return ext == ".dll" && (parts[0].Equals("runtimes", StringComparison.OrdinalIgnoreCase) ||
            ((parts.Length == 2 || parts.Length == 3 && parts[0].Equals(Worker, StringComparison.OrdinalIgnoreCase)) &&
                ResourceCulture.IsMatch(parts[^2]) && file.EndsWith(".resources.dll", StringComparison.Ordinal)));
    }

    internal static void StartWorker(string stage)
    {
        var start = new ProcessStartInfo(Path.Combine(stage, Payload, Executable)) { WorkingDirectory = stage };
        start.ArgumentList.Add(ApplyArgument);
        start.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var process = Process.Start(start) ?? throw new IOException("无法启动更新程序。");
    }

    internal static void RunWorker(int parentPid)
    {
        var payload = new DirectoryInfo(AppContext.BaseDirectory);
        var stage = payload.Parent ?? throw new IOException("更新目录不存在。");
        var root = stage.Parent?.Parent?.Parent?.FullName ?? throw new IOException("安装目录不存在。");
        if (!Guid.TryParseExact(stage.Name, "N", out _) ||
            !string.Equals(SafePath(root, $"{Cache}/{stage.Name}/{Payload}"), payload.FullName.TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
            throw new IOException("更新目录不正确。");

        var planPath = SafePath(stage.FullName, Plan);
        var notice = JsonSerializer.Deserialize<InstalledUpdate>(File.ReadAllText(planPath));
        if (notice == null || notice.Stage != stage.Name || !WindowsUpdateClient.MatchesVersion(notice.Tag, WindowsUpdateClient.CurrentVersion))
            throw new InvalidDataException("更新版本信息不正确。");

        using (var parent = FindProcess(parentPid))
        {
            if (parent != null)
            {
                var expected = SafePath(root, Executable);
                try
                {
                    if (!parent.HasExited && !string.Equals(parent.MainModule?.FileName, expected, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("无法确认需要退出的 PigPigMe 进程。");
                    if (!parent.WaitForExit(45_000)) throw new IOException("PigPigMe 仍在运行，请退出后重试。");
                }
                catch (Exception error) when ((error is InvalidOperationException or System.ComponentModel.Win32Exception) && parent.HasExited)
                { /* The old process exited before its executable path could be read. */ }
            }
        }

        var executable = SafePath(root, Executable);
        try
        {
            using var mutex = new Mutex(false, InstanceMutex);
            if (!Acquire(mutex, 8_000)) throw new IOException("PigPigMe 仍在运行，请退出后重试。");
            try
            {
                var receipt = SafePath(root, $"{Cache}/{Receipt}");
                ApplyFiles(root, stage.FullName, () => File.Move(planPath, receipt, true));
            }
            finally { mutex.ReleaseMutex(); }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            UI.AppDialog.Show("更新安装失败，已还原改动。\n" + error.Message, "PigPigMe 更新");
        }
        using var restarted = Process.Start(new ProcessStartInfo(executable) { WorkingDirectory = root })
            ?? throw new IOException("无法重新启动 PigPigMe，请从原快捷方式打开。");
    }

    internal static bool Acquire(Mutex mutex, int milliseconds)
    {
        try { return mutex.WaitOne(milliseconds); }
        catch (AbandonedMutexException) { return true; }
    }

    private static Process? FindProcess(int id)
    {
        try { return Process.GetProcessById(id); }
        catch (ArgumentException) { return null; }
    }

    internal static void ApplyFiles(string root, string stage, Action completed)
    {
        var payload = SafePath(stage, Payload);
        var files = Directory.EnumerateFiles(payload, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Select(file => Path.GetRelativePath(payload, file).Replace('\\', '/'))
            .OrderBy(file => file.Equals(Executable, StringComparison.OrdinalIgnoreCase)).ToArray();
        var changed = new List<(string Target, string? Backup)>();
        try
        {
            foreach (var relative in files)
            {
                if (!IsProgramFile(relative)) throw new InvalidDataException("更新目录包含非程序文件。");
                var source = SafePath(payload, relative);
                var target = SafePath(root, relative);
                var pending = SafePath(stage, $"pending/{relative}");
                Directory.CreateDirectory(Path.GetDirectoryName(pending)!);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(source, pending);
                if (File.Exists(target))
                {
                    var backup = SafePath(stage, $"backup/{relative}");
                    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    File.Replace(pending, target, backup, ignoreMetadataErrors: true);
                    changed.Add((target, backup));
                }
                else
                {
                    File.Move(pending, target);
                    changed.Add((target, null));
                }
            }
            completed();
        }
        catch (Exception error)
        {
            var failures = new List<Exception>();
            foreach (var (target, backup) in Enumerable.Reverse(changed))
            {
                try
                {
                    if (backup == null) File.Delete(target);
                    else File.Move(backup, target, true);
                }
                catch (Exception rollbackError) { failures.Add(rollbackError); }
            }
            if (failures.Count != 0)
                throw new InvalidOperationException("更新无法完整还原，原文件备份保存在更新目录中。", new AggregateException([error, .. failures]));
            throw;
        }
    }

    internal static InstalledUpdate? TakeNotice(string root, string current)
    {
        try
        {
            var receipt = SafePath(root, $"{Cache}/{Receipt}");
            if (!File.Exists(receipt)) return null;
            var update = JsonSerializer.Deserialize<InstalledUpdate>(File.ReadAllText(receipt));
            if (update == null || !WindowsUpdateClient.MatchesVersion(update.Tag, current) || !Guid.TryParseExact(update.Stage, "N", out _)) return null;
            var stage = SafePath(root, $"{Cache}/{update.Stage}");
            File.Move(receipt, SafePath(stage, "shown.json"), true);
            return update;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    internal static void CleanInstalledStages(string root)
    {
        try
        {
            var cache = SafePath(root, Cache);
            if (!Directory.Exists(cache)) return;
            foreach (var stage in Directory.EnumerateDirectories(cache, "*", new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                if (Guid.TryParseExact(Path.GetFileName(stage), "N", out _) && File.Exists(SafePath(stage, "shown.json")))
                    Discard(stage);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { /* Leave a still-locked completed stage for the next launch. */ }
    }

    internal static bool Discard(string stage)
    {
        try
        {
            var folder = new DirectoryInfo(stage);
            if (folder.Parent?.Name != "update-cache" || !Guid.TryParseExact(folder.Name, "N", out _)) return false;
            if (folder.Exists && (folder.Attributes & FileAttributes.ReparsePoint) == 0) folder.Delete(true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    private static string SafePath(string root, string relative)
    {
        var path = Path.GetFullPath(root);
        RejectRedirect(path);
        foreach (var part in relative.Split('/'))
        {
            if (part.Length == 0 || part is "." or ".." || part.EndsWith(' ') || part.EndsWith('.') ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("更新包包含无效路径。");
            path = Path.Combine(path, part);
            RejectRedirect(path);
        }
        return path;
    }

    private static void RejectRedirect(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("更新目录包含文件系统重定向，无法覆盖：" + Path.GetFileName(path));
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }
}
