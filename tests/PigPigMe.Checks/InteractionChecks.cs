using PigPigMe.Core;

internal static class InteractionChecks
{
    public static void Run(Action<bool, string> check, PetPack pack)
    {
        var start = new DateTimeOffset(2026, 10, 15, 0, 0, 0, TimeSpan.Zero);
        var now = start;
        var pet = new PetEngine(pack, now);
        pet.SetMode(PetMode.Stay, now);
        var bus = new PetEventBus();
        using var feature = new InteractionFeature();
        feature.Activate(new FeatureContext(bus, pet, () => now));
        for (var i = 1; i <= 10; i++)
        {
            now = start.AddMilliseconds(i * 100);
            bus.Publish(new PetEvent("interaction.click"));
            if (i is 1 or 3 or 5 or 9 or 10)
                check(pet.Current.Id == (i < 10 ? "happy" : "grumpy"), $"Rapid click {i} selects the correct reaction threshold");
        }
        now = start.AddSeconds(6); pet.Tick(now);
        bus.Publish(new PetEvent("interaction.click"));
        check(pet.Current.Id == "happy", "A pause resets rapid clicks to a normal click");
        bus.Publish(new PetEvent("interaction.drag.start"));
        now = now.AddMilliseconds(100);
        bus.Publish(new PetEvent("interaction.mouse.idle"));
        check(pet.Current.Id == "drag", "Mouse idle cannot interrupt dragging");
        bus.Publish(new PetEvent("interaction.drag.end"));
        bus.Publish(new PetEvent("interaction.click"));
        bus.Publish(new PetEvent("interaction.click"));
        check(pet.Current.Id == "happy", "Dragging resets the rapid-click sequence");
        now = start.AddSeconds(12); pet.Tick(now);
        bus.Publish(new PetEvent("interaction.mouse.idle"));
        check(pet.Current.Id == "mouse-idle", "Mouse idle starts its custom reaction while staying still");
        pet.SetMode(PetMode.Read, now);
        bus.Publish(new PetEvent("interaction.mouse.idle"));
        check(pet.Current.Id == "read", "Mouse idle respects the explicitly chosen reading mode");
        pet.React("happy", now);
        pet.ExtendReaction(now, 12000);
        pet.Tick(now.AddSeconds(5));
        check(pet.Current.Id == "happy", "A custom GIF can finish a cycle before the reaction expires");
        pet.Tick(now.AddSeconds(13));
        check(pet.Current.Id == "read", "A completed custom GIF returns to the chosen baseline mode");

        var idle = new PointerIdleTrigger();
        check(!idle.Update(3, 4, TimeSpan.Zero) && !idle.Update(3, 4, TimeSpan.FromSeconds(19)) &&
            idle.Update(3, 4, TimeSpan.FromSeconds(20)), "A stationary mouse triggers after twenty seconds");
        check(!idle.Update(3, 4, TimeSpan.FromSeconds(50)), "Mouse idle triggers once until the mouse moves again");
        check(!idle.Update(4, 4, TimeSpan.FromSeconds(51)) && idle.Update(4, 4, TimeSpan.FromSeconds(71)), "Moving the mouse rearms the idle reaction");
        idle.Update(4, 4, TimeSpan.FromSeconds(100), enabled: false);
        check(!idle.Update(4, 4, TimeSpan.FromSeconds(101)), "Hidden or busy time does not queue an immediate idle reaction");

        var folder = Path.Combine(Path.GetTempPath(), "pig-interactions-" + Guid.NewGuid().ToString("N"));
        try
        {
            var library = new InteractionImages(folder, new Random(23));
            library.Reload();
            check(InteractionImages.Folders.All(item => Directory.Exists(Path.Combine(folder, item.Name))) && library.Count == 0,
                "All configured interaction folders exist and empty folders keep defaults");
            var click = Path.Combine(folder, "点击");
            var png = Path.Combine(click, "one.PNG");
            var gif = Path.Combine(click, "two.gif");
            File.WriteAllText(png, "metadata fixture"); File.WriteAllText(gif, "metadata fixture");
            File.WriteAllText(Path.Combine(click, "ignore.txt"), "ignored");
            Directory.CreateDirectory(Path.Combine(click, "nested"));
            File.WriteAllText(Path.Combine(click, "nested", "ignore.gif"), "ignored");
            var removedFolder = Path.Combine(folder, "快速点击3次");
            Directory.CreateDirectory(removedFolder);
            File.WriteAllText(Path.Combine(removedFolder, "legacy.png"), "metadata fixture");
            library.Reload();
            check(!library.HasImages("spin") && library.Choose("spin") == null, "Legacy triple-click materials are ignored");
            check(library.Count == 2 && library.HasImages("happy") && !library.HasImages("drag"),
                "Only supported images directly inside the matching folder are indexed");
            var chosen = Enumerable.Range(0, 30).Select(_ => library.Choose("happy")).ToHashSet();
            check(chosen.SetEquals(new[] { png, gif }), "Multiple images in an interaction folder can both be selected");
            library.Reject(png); library.Reject(gif);
            check(library.Choose("happy") == null && !library.HasImages("happy"), "Rejected images are skipped instead of retried repeatedly");
            File.Delete(png); library.Reload();
            check(library.Choose("happy") == gif && library.Count == 1, "Reload removes deleted images and retries repaired files");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
