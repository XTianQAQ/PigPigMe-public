using System.IO.Compression;
using System.Text.Json;
using PigPigMe.Core;
using PigPigMe.Portable;
var root = Path.Combine(Path.GetTempPath(), "PigPigMe-portable-checks-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
int checks = 0;
void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; Console.WriteLine("PASS " + name); }
void Reject(Action action, string name)
{
    bool rejected = false;
    try { action(); } catch (Exception e) when(e is IOException or InvalidDataException or JsonException or ArgumentException) { rejected = true; }
    Check(rejected, name);
}
string Archive(string name, params (string Path, string Content)[] files)
{
    var file = Path.Combine(root, name + ".zip");
    using var archive = ZipFile.Open(file, ZipArchiveMode.Create);
    foreach (var (path, content) in files) { var entry = archive.CreateEntry(path); using var writer = new StreamWriter(entry.Open()); writer.Write(content); }
    return file;
}
try
{
    var data = Path.Combine(root, "source"); var todo = Path.Combine(root, "todo"); var images = Path.Combine(root, "images");
    Directory.CreateDirectory(data); Directory.CreateDirectory(todo); Directory.CreateDirectory(Path.Combine(images, "待机状态"));
    var training = new TrainingData();
    training.Accounts[JudgePlatform.Codeforces] = "sample_user";
    training.Upsolves.Add(new UpsolveItem { Title = "Test problem", ProblemKey = "1/A", Url = "https://codeforces.com/problemset/problem/1/A", Notes = "保留备注" });
    new TrainingStore(data).Save(training);
    new TodoStore(todo).Save([new TodoItem { Title = "周期任务", Date = new DateOnly(2027, 1, 31), Time = new TimeOnly(23, 59), Priority = 1, Recurrence = "monthly", RecurrenceDay = "31", Progress = "进行中" }]);
    File.WriteAllText(Path.Combine(data, "translation.json"), """{"options":{"baseUrl":"https://api.deepseek.com","model":"sample-model","targetLanguage":"英语"},"protectedKey":"DO-NOT-EXPORT","keyOrigin":"https://api.deepseek.com"}""");
    File.WriteAllText(Path.Combine(data, "deepseek-key.bin"), "DO-NOT-EXPORT");
    Directory.CreateDirectory(Path.Combine(data, "qoj-browser")); File.WriteAllText(Path.Combine(data, "qoj-browser", "Cookies"), "DO-NOT-EXPORT");
    File.WriteAllText(Path.Combine(images, "待机状态", "主要待机.png"), "synthetic image bytes");
    File.WriteAllText(Path.Combine(images, "do-not-export.txt"), "private text");
    var zip = Path.Combine(root, "export.zip"); UserData.Export(data, todo, images, zip);
    using (var archive = ZipFile.OpenRead(zip))
    {
        Check(archive.Entries.Count == 4, "Export contains only portable records and image assets");
        var entry = archive.GetEntry("translation.json")!;
        using var reader = new StreamReader(entry.Open());
        Check(!reader.ReadToEnd().Contains("DO-NOT-EXPORT"), "Windows encrypted key and browser credentials are excluded");
    }
    var target = Path.Combine(root, "target"); UserData.Import(zip, target);
    Check(new TrainingStore(target).Load().Upsolves.Single().Notes == "保留备注", "Training records and notes survive cross-platform import");
    var task = new TodoStore(target).Load().Single();
    Check(task.Time == new TimeOnly(23,59) && task.RecurrenceDay == "31" && task.Priority == 1, "Deadline, priority and recurrence retain original schema");
    Check(File.ReadAllText(Path.Combine(target,"互动素材","待机状态","主要待机.png")) == "synthetic image bytes", "Custom assets retain paths and bytes");
    Check(TranslationSettings.Load(target).Model == "sample-model", "Translation options import without machine-bound secrets");
    var fresh = Path.Combine(root, "fresh-app");
    Directory.CreateDirectory(Path.Combine(fresh, "互动素材", "待机状态"));
    UserData.Import(zip, fresh);
    Check(new TodoStore(fresh).Load().Single().Title == "周期任务", "First-launch empty asset folders do not block migration");
    var before = File.ReadAllText(Path.Combine(target, "training.json"));
    Reject(() => UserData.Import(zip, target), "Import refuses to overwrite existing user data");
    Check(before == File.ReadAllText(Path.Combine(target, "training.json")), "Refused import leaves original records untouched");
    Reject(() => UserData.Export(data, todo, images, zip), "Export refuses to overwrite an existing backup");
    foreach (var path in new[] {"../escape.json", "/escape.json", "互动素材/../../escape.png", "C:/escape.png", "deepseek-key.bin", "qoj-browser/Cookies"})
        Reject(() => UserData.Import(Archive("bad-" + checks, (path, "bad")), Path.Combine(root, "bad-target-" + checks)), "Reject unsafe or disallowed archive entry: " + path);
    var duplicate = Archive("duplicate", ("todo.json", "[]"), ("TODO.JSON", "[]"));
    Reject(() => UserData.Import(duplicate, Path.Combine(root,"duplicate-target")), "Reject duplicate paths on case-insensitive Mac volumes");
    var invalid = Archive("invalid", ("todo.json", "{invalid"));
    var invalidTarget = Path.Combine(root, "invalid-target");
    Reject(() => UserData.Import(invalid, invalidTarget), "Malformed data aborts before installation");
    Check(!Directory.Exists(invalidTarget), "Failed import never installs partial data");
    Check(!Directory.EnumerateDirectories(root).Any(p => Path.GetFileName(p).StartsWith(".PigPigMe-import-")), "Failed import cleans its own staging directory");
    var empty = Archive("empty");
    Reject(() => UserData.Import(empty, Path.Combine(root,"empty-target")), "Reject empty migration package");
    var settings = new TranslationOptions { BaseUrl = "https://example.org/v1", Model = "custom", TargetLanguage = "日语" };
    TranslationSettings.Save(Path.Combine(root,"settings"), settings);
    Check(TranslationSettings.Origin(settings) == "https://example.org" && TranslationSettings.Load(Path.Combine(root,"settings")).Model == "custom", "Service key namespace uses HTTPS origin while preserving custom API path and model");
    var encrypted = Path.Combine(root, "backup.ppmb"); var keyFile = Path.Combine(root, "recovery-key.txt");
    UserData.EncryptArchive(zip, encrypted, keyFile);
    var recovery = File.ReadAllText(keyFile);
    UserData.ImportEncrypted(encrypted, Path.Combine(root, "encrypted-target"), recovery);
    Check(new TodoStore(Path.Combine(root, "encrypted-target")).Load().Single().Title == "周期任务", "Authenticated encrypted backup restores original records");
    bool wrongKey = false;
    try { UserData.ImportEncrypted(encrypted, Path.Combine(root, "wrong-key"), Convert.ToBase64String(new byte[32])); }
    catch (System.Security.Cryptography.CryptographicException) { wrongKey = true; }
    Check(wrongKey && !Directory.Exists(Path.Combine(root, "wrong-key")), "Wrong recovery key cannot install data");
    var damaged = File.ReadAllBytes(encrypted); damaged[^1] ^= 1; File.WriteAllBytes(encrypted, damaged);
    bool tampered = false;
    try { UserData.ImportEncrypted(encrypted, Path.Combine(root, "tampered"), recovery); }
    catch (System.Security.Cryptography.CryptographicException) { tampered = true; }
    Check(tampered && !Directory.Exists(Path.Combine(root, "tampered")), "Modified encrypted archive fails authentication before import");
    Console.WriteLine($"{checks} portable checks passed.");
}
finally { Directory.Delete(root, true); }
