using PigPigMe.Core;

internal static class IdleAppearanceChecks
{
    public static void Run(Action<bool, string> check)
    {
        var schedule = new IdleAppearanceSchedule(new Random(23));
        schedule.Configure(new IdleImageSet("main.png", new[] { "mirror.png" }), TimeSpan.Zero);
        var due = schedule.NextOccasion;
        check(schedule.File == "main.png" && !schedule.IsVariation,
            "Startup consistently selects the primary idle image");
        check(due >= TimeSpan.FromMinutes(20) && due <= TimeSpan.FromMinutes(40),
            "Occasional idle changes are scheduled twenty to forty minutes apart");
        check(!schedule.Update(due - TimeSpan.FromSeconds(1), true) && schedule.File == "main.png",
            "The primary image stays selected before the next idle change");
        check(schedule.Update(due, true) && schedule.File == "mirror.png" && schedule.IsVariation,
            "A due idle change selects an occasional image");
        schedule.Decoded(false);
        var deadline = schedule.Expires;
        schedule.Interrupt(due + TimeSpan.FromMinutes(3));
        check(schedule.File == "mirror.png" && schedule.Expires == deadline,
            "Clicking or dragging does not reset a static variation's deadline");
        check(!schedule.Update(due + TimeSpan.FromMinutes(10) - TimeSpan.FromMilliseconds(1), true),
            "A static idle image lasts the full ten minutes");
        check(schedule.Update(due + TimeSpan.FromMinutes(10), true) && schedule.File == "main.png",
            "A static idle image returns to the primary image at ten minutes");
        check(schedule.NextOccasion >= due + TimeSpan.FromMinutes(30),
            "The primary image gets another full interval after a variation");

        schedule.Configure(new IdleImageSet("main.png", new[] { "spin.gif" }), TimeSpan.Zero);
        due = schedule.NextOccasion; schedule.Update(due, true); schedule.Decoded(true);
        check(!schedule.Update(due + TimeSpan.FromMinutes(10), true) && schedule.IsAnimation,
            "GIF completion follows actual playback rather than a ten-minute timeout");
        check(schedule.CompleteAnimation(due + TimeSpan.FromSeconds(9)) && schedule.File == "main.png" &&
            !schedule.CompleteAnimation(due + TimeSpan.FromSeconds(10)),
            "One completed GIF cycle returns to the primary image exactly once");
        schedule.StartVariation("spin.gif", due); schedule.Decoded(true);
        schedule.Interrupt(due + TimeSpan.FromSeconds(1));
        check(schedule.File == "main.png" && !schedule.IsVariation,
            "An interrupted idle GIF does not restart after the interaction");
        check(!schedule.StartVariation("unknown.png", due), "An idle variation must belong to the configured folder");

        schedule.Configure(new IdleImageSet("main.png", new[] { "mirror.png" }), TimeSpan.Zero);
        due = schedule.NextOccasion;
        check(!schedule.Update(due, false) && schedule.File == "main.png" && schedule.NextOccasion > due,
            "Busy or hidden pets postpone idle changes instead of replaying overdue changes");
        schedule.StartVariation("mirror.png", due); schedule.Decoded(false);
        check(schedule.Update(due + TimeSpan.FromMinutes(10), false) && schedule.File == "main.png",
            "An occasional image can expire quietly during a different activity");
        schedule.Configure(new IdleImageSet(null, Array.Empty<string>()), TimeSpan.Zero);
        check(schedule.File == null && !schedule.Update(TimeSpan.FromDays(1), true),
            "Empty idle folders keep the built-in primary image without scheduling empty changes");

        var folder = Path.Combine(Path.GetTempPath(), "pig-idle-images-" + Guid.NewGuid().ToString("N"));
        try
        {
            var library = new InteractionImages(folder);
            library.Reload();
            var idle = Path.Combine(folder, "待机状态");
            var primary = Path.Combine(idle, "主要待机.png");
            var other = Path.Combine(idle, "aaa.png");
            var gif = Path.Combine(idle, "spin.gif");
            foreach (var path in new[] { primary, other, gif }) File.WriteAllText(path, "metadata fixture");
            library.Reload(); var images = library.IdleImages();
            check(images.Primary == primary && images.Variations.ToHashSet().SetEquals(new[] { other, gif }),
                "The named primary image is excluded from occasional static and GIF variations");
            library.Reject(primary); images = library.IdleImages();
            check(images.Primary == other && !images.Variations.Contains(primary),
                "A broken primary image falls back to another still image");
            library.Reject(other); images = library.IdleImages();
            check(images.Primary == null && images.Variations.SequenceEqual(new[] { gif }),
                "GIF-only idle folders keep the built-in primary image and reserve GIFs for occasional playback");
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
