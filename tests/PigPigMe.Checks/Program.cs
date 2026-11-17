using PigPigMe.Core;

var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
if (args.Contains("--training-live")) { await TrainingChecks.Live(root); return; }
if (args.Contains("--training-imports")) { await TrainingChecks.LiveImports(root); return; }
if (args.Contains("--practice-live")) { await PracticeChecks.Live(root); return; }
var pack = PetPack.Load(Path.Combine(root, "assets/pig/pet.json"));
var start = new DateTimeOffset(2026, 10, 15, 0, 0, 0, TimeSpan.Zero);
int checks = 0;
void Check(bool condition, string name) { if (!condition) throw new Exception(name); checks++; Console.WriteLine("PASS " + name); }

var pet = new PetEngine(pack, start, new Random(23));
pet.SetMode(PetMode.Sleep, start);
pet.React("ac", start.AddSeconds(1));
pet.Tick(start.AddSeconds(10));
Check(pet.Current.Id == "sleep", "Temporary reactions return to the user's chosen sleep mode");
pet.BeginDrag(start.AddSeconds(11));
Check(!pet.React("ac", start.AddSeconds(12)) && pet.Current.Id == "drag", "Judge events cannot interrupt dragging");
pet.EndDrag(start.AddSeconds(13));
pet.Tick(start.AddSeconds(20));
Check(!pet.IsDragging && pet.Current.Id == "sleep", "Dropping returns to the selected mode after its reaction");
pet.React("ac", start.AddSeconds(21));
Check(!pet.React("happy", start.AddSeconds(22)) && pet.Current.Id == "ac", "A click cannot overwrite an active judge result");
pet.SetMode(PetMode.Stay, start.AddSeconds(23));
pet.Tick(start.AddDays(1));
Check(pet.Current.Id == "idle" && !pet.CanWalk, "Stay mode never starts autonomous walking");
pet.SetMode(PetMode.Automatic, start);
pet.Tick(start.AddSeconds(40));
Check(pet.Current.Id is "walk" or "read" or "sleep", "Automatic mode schedules an idle activity");
pet.Resume(start.AddHours(2));
Check(pet.Current.Id == "idle", "Resuming does not replay hidden-time activities");

var bus = new PetEventBus();
var now = start;
using (var host = new FeatureHost(new FeatureContext(bus, pet, () => now)))
{
    var created = 0;
    host.Register("judge-reactions", () => { created++; return new JudgeReactionFeature(); });
    Check(created == 0 && host.ActiveCount == 0, "Registering a feature does not instantiate it");
    host.Enable("judge-reactions"); host.Enable("judge-reactions");
    Check(created == 1, "Enabling a feature twice does not duplicate subscriptions");
    bus.Publish(new PetEvent("judge.result", "AC"));
    Check(pet.Current.Id == "ac", "A judge adapter can trigger the pet through an event");
    host.Disable("judge-reactions");
    pet.SetMode(PetMode.Stay, now);
    bus.Publish(new PetEvent("judge.result", "AC"));
    Check(pet.Current.Id == "idle", "Disabled features unsubscribe completely");
}

using (var interaction = new InteractionFeature())
{
    interaction.Activate(new FeatureContext(bus, pet, () => now));
    for (var i = 0; i < 10; i++) { now = start.AddMilliseconds(200 * i); bus.Publish(new PetEvent("interaction.click")); }
    Check(pet.Current.Id == "grumpy", "Repeated clicking produces the annoyed reaction");
}
try { PetPack.ResolveAsset(Path.Combine(root, "assets/pig"), "../outside.gif"); throw new Exception("Path traversal accepted"); }
catch (InvalidDataException) { Check(true, "A pack cannot load media outside its own folder"); }
var bad = Path.Combine(Path.GetTempPath(), "pig-invalid-" + Guid.NewGuid() + ".json");
try
{
    File.WriteAllText(bad, "{\"schemaVersion\":99,\"actions\":[]}");
    try { PetPack.Load(bad); throw new Exception("Unsupported pack accepted"); }
    catch (InvalidDataException) { Check(true, "Unsupported pack versions fail clearly"); }
}
finally { File.Delete(bad); }
Check(pack.Actions.All(a => File.Exists(PetPack.ResolveAsset(Path.Combine(root, "assets/pig"), a.File))), "All configured media files are present");
await TranslationChecks.Run(Check);
await TrainingChecks.Run(Check);
await PracticeChecks.Run(Check);
SelectionChecks.Run(Check);
ScrollChecks.Run(Check);
ListPositionChecks.Run(Check);
ReadabilityChecks.Run(Check);
InteractionChecks.Run(Check, pack);
IdleAppearanceChecks.Run(Check);
TodoChecks.Run(Check);
Console.WriteLine($"{checks} checks passed.");
