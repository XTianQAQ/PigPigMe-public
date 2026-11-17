using System.IO.Compression;
using System.Text.Json;
using PigPigMe.Core;

namespace PigPigMe.Portable;

public static class UserData
{
    public static string DefaultFolder => OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "PigPigMe")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PigPigMe", "Desktop");

    // Only portable records and image assets are exported, never machine-bound secrets or browser profiles.
    public static void Export(string applicationData, string todoFolder, string images, string destination)
    {
        if (File.Exists(destination)) throw new IOException("目标文件已存在，请选择新文件名。");
        var temp = Path.Combine(Path.GetTempPath(), "PigPigMe-export-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var training = Path.Combine(applicationData, "training.json");
            if (File.Exists(training)) { _ = new TrainingStore(applicationData).Load(); File.Copy(training, Path.Combine(temp, "training.json")); }
            var todo = Path.Combine(todoFolder, "todo.json");
            if (File.Exists(todo)) { _ = TodoStore.Read(todo); File.Copy(todo, Path.Combine(temp, "todo.json")); }
            var translation = Path.Combine(applicationData, "translation.json");
            if (File.Exists(translation))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(translation));
                var options = doc.RootElement.TryGetProperty("options", out var value) ? value : doc.RootElement;
                var clean = options.Deserialize<TranslationOptions>(PetPack.JsonOptions) ?? new();
                _ = clean.Endpoint("models");
                File.WriteAllText(Path.Combine(temp, "translation.json"), JsonSerializer.Serialize(clean, PetPack.JsonOptions));
            }
            if (Directory.Exists(images))
                foreach (var file in Directory.EnumerateFiles(images, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                {
                    if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0 || !AllowedImage(file)) continue;
                    var relative = Path.GetRelativePath(images, file);
                    var target = Path.Combine(temp, "互动素材", relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.Copy(file, target);
                }
            ZipFile.CreateFromDirectory(temp, destination);
        }
        catch { if (File.Exists(destination)) File.Delete(destination); throw; }
        finally { Directory.Delete(temp, true); }
    }

    public static void Import(string archive, string destination)
    {
        if (Directory.Exists(destination) && !EmptyDirectoriesOnly(destination))
            throw new IOException("当前已有数据。请先导出备份，再在空的数据目录导入，避免覆盖。");
        var parent = Path.GetDirectoryName(Path.GetFullPath(destination))!;
        Directory.CreateDirectory(parent);
        var stage = Path.Combine(parent, ".PigPigMe-import-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            using (var zip = ZipFile.OpenRead(archive))
            {
                long total = 0;
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in zip.Entries)
                {
                    var name = entry.FullName.Replace('\\', '/');
                    if (name.EndsWith('/')) continue;
                    if (name.Split('/').Any(s => s is "" or "." or ".." || s.Contains(':')) ||
                        !names.Add(name) || (entry.ExternalAttributes >> 16 & 0xF000) == 0xA000 ||
                        !(name is "training.json" or "todo.json" or "translation.json" ||
                          name.StartsWith("互动素材/", StringComparison.Ordinal) && AllowedImage(name)))
                        throw new InvalidDataException("迁移包包含不支持的文件或路径。");
                    total = checked(total + entry.Length);
                    if (total > 512L * 1024 * 1024 || names.Count > 10000) throw new InvalidDataException("迁移包过大。");
                    var target = Path.GetFullPath(Path.Combine(stage, name));
                    if (!target.StartsWith(stage + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new InvalidDataException("非法路径。");
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    using var input = entry.Open();
                    using var output = File.Create(target);
                    var buffer = new byte[65536]; long written = 0; int read;
                    while ((read = input.Read(buffer)) > 0)
                    {
                        written += read;
                        if (written > entry.Length) throw new InvalidDataException("迁移包长度异常。");
                        output.Write(buffer, 0, read);
                    }
                    if (written != entry.Length) throw new InvalidDataException("迁移包不完整。");
                }
            }
            if (File.Exists(Path.Combine(stage, "training.json"))) _ = new TrainingStore(stage).Load();
            if (File.Exists(Path.Combine(stage, "todo.json"))) _ = TodoStore.Read(Path.Combine(stage, "todo.json"));
            if (File.Exists(Path.Combine(stage, "translation.json")))
            {
                var options = JsonSerializer.Deserialize<TranslationOptions>(File.ReadAllText(Path.Combine(stage, "translation.json")), PetPack.JsonOptions)
                    ?? throw new InvalidDataException("翻译设置为空。");
                _ = options.Endpoint("models");
                // Re-serialize known settings so imported arbitrary fields cannot carry credentials forward.
                File.WriteAllText(Path.Combine(stage, "translation.json"), JsonSerializer.Serialize(options, PetPack.JsonOptions));
            }
            if (!Directory.EnumerateFileSystemEntries(stage).Any()) throw new InvalidDataException("迁移包为空。");
            if (Directory.Exists(destination)) Directory.Delete(destination, true);
            Directory.Move(stage, destination);
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
    }

    public static void EncryptArchive(string archive, string encrypted, string keyFile)
    {
        if (File.Exists(encrypted) || File.Exists(keyFile)) throw new IOException("加密包或恢复密钥文件已存在。");
        var key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var nonce = System.Security.Cryptography.RandomNumberGenerator.GetBytes(12);
        var plain = File.ReadAllBytes(archive);
        var cipher = new byte[plain.Length]; var tag = new byte[16];
        try
        {
            using var aes = new System.Security.Cryptography.AesGcm(key, 16);
            aes.Encrypt(nonce, plain, cipher, tag, System.Text.Encoding.ASCII.GetBytes("PPMB0001"));
            // The key remains local and must be transferred separately from the encrypted backup.
            using (var output = new FileStream(encrypted, FileMode.CreateNew)) {
                output.Write(System.Text.Encoding.ASCII.GetBytes("PPMB0001")); output.Write(nonce); output.Write(tag); output.Write(cipher);
            }
            using var keyOutput = new FileStream(keyFile, FileMode.CreateNew);
            using var writer = new StreamWriter(keyOutput); writer.Write(Convert.ToBase64String(key));
        }
        catch { if (File.Exists(encrypted)) File.Delete(encrypted); throw; }
        finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(key); System.Security.Cryptography.CryptographicOperations.ZeroMemory(plain); }
    }
    public static void ImportEncrypted(string archive, string destination, string recoveryKey)
    {
        if (new FileInfo(archive).Length > 512L * 1024 * 1024) throw new InvalidDataException("迁移包过大。");
        var bytes = File.ReadAllBytes(archive);
        if (bytes.Length < 36 || System.Text.Encoding.ASCII.GetString(bytes, 0, 8) != "PPMB0001") throw new InvalidDataException("不是支持的加密迁移包。");
        var key = Convert.FromBase64String(recoveryKey.Trim());
        var plain = new byte[bytes.Length - 36];
        var temporary = Path.Combine(Path.GetTempPath(), "PigPigMe-decrypt-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            using var aes = new System.Security.Cryptography.AesGcm(key, 16);
            aes.Decrypt(bytes.AsSpan(8,12), bytes.AsSpan(36), bytes.AsSpan(20,16), plain, bytes.AsSpan(0,8));
            File.WriteAllBytes(temporary, plain); Import(temporary, destination);
        }
        finally {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(key); System.Security.Cryptography.CryptographicOperations.ZeroMemory(plain);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
    private static bool EmptyDirectoriesOnly(string folder)
    {
        if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) return false;
        foreach (var entry in Directory.EnumerateFileSystemEntries(folder))
            if (!Directory.Exists(entry) || !EmptyDirectoriesOnly(entry)) return false;
        return true;
    }
    private static bool AllowedImage(string path) => Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".gif" or ".webp" or ".bmp";
}

public static class TranslationSettings
{
    public static TranslationOptions Load(string folder)
    {
        var path = Path.Combine(folder, "translation.json");
        if (!File.Exists(path)) return new();
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var node = json.RootElement.TryGetProperty("options", out var options) ? options : json.RootElement;
        var loaded = node.Deserialize<TranslationOptions>(PetPack.JsonOptions) ?? throw new InvalidDataException("翻译配置无效。");
        _ = loaded.Endpoint("models"); return loaded;
    }
    public static void Save(string folder, TranslationOptions options)
    {
        _ = options.Endpoint("models"); Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "translation.json");
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(options, PetPack.JsonOptions));
        File.Move(path + ".tmp", path, true);
    }
    public static string Origin(TranslationOptions options) => options.Endpoint("models").GetLeftPart(UriPartial.Authority);
}
