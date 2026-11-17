using PigPigMe.Core;

internal static class ScrollChecks
{
    public static void Run(Action<bool, string> check)
    {
        var motion = new ScrollMotion(); motion.SetRange(720);
        motion.ScrollBy(36, true); motion.Advance(TimeSpan.FromMilliseconds(35));
        check(motion.Position > 0 && motion.Position < 36 && motion.IsAnimating,
            "Wheel movement passes through intermediate pixel positions instead of jumping a row");
        motion.ScrollBy(36, true); motion.Advance(TimeSpan.FromSeconds(1));
        check(motion.Position == 72 && !motion.IsAnimating,
            "Repeated wheel input accumulates distance and stops exactly without an idle animation");
        motion.ScrollBy(.25, false); motion.ScrollBy(.25, false);
        check(motion.Position == 72.5, "High-resolution wheel deltas retain fractional movement");
        motion.ScrollBy(180, true); motion.Advance(TimeSpan.FromMilliseconds(20)); var beforeReverse = motion.Position;
        motion.ScrollBy(-36, true); motion.Advance(TimeSpan.FromMilliseconds(20));
        check(motion.Position < beforeReverse, "Reversing the wheel immediately reverses the visible movement");
        motion.MoveTo(900, false); check(motion.Position == 720 && !motion.IsAnimating,
            "Scrollbar dragging bypasses easing and clamps exactly to the bottom");
        motion.MoveTo(0, false); motion.ScrollBy(500, true); motion.Advance(TimeSpan.FromMilliseconds(60));
        motion.SetRange(40); motion.Advance(TimeSpan.FromSeconds(1));
        check(motion.Position == 40 && motion.Target == 40, "Resizing or filtering clamps an in-flight scroll to the new range");
        motion.SetRange(0); motion.ScrollBy(36, true); motion.Advance(TimeSpan.FromMilliseconds(16));
        check(motion.Position == 0 && !motion.IsAnimating, "An empty or fully visible list never animates or overscrolls");
        var a = new ScrollMotion(); var b = new ScrollMotion(); a.SetRange(1000); b.SetRange(1000);
        a.MoveTo(200, true); b.MoveTo(200, true); a.Advance(TimeSpan.FromMilliseconds(80));
        for(var i = 0; i < 5; i++) b.Advance(TimeSpan.FromMilliseconds(16));
        check(Math.Abs(a.Position - b.Position) < .0001,
            "Animation position depends on elapsed time rather than the number of frames");
    }
}
