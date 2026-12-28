using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> Where somebody is drawn on a screen this very frame, by their root. </summary>
    private static Vector3 DrawnRoot(Body body) => body.Character.WorldNow("n_root");

    /// <summary> Two use Adjust with no animation of the tab: the third sees them where they see each other, all the way through. </summary>
    private static IEnumerable<Wait> TheThirdAdjust(Evening e)
    {
        var (a, m, j) = (e.Aria, e.Mira, e.Computers[2]);
        yield return e.Meet();
        foreach (var one in e.Computers)
            one.With(() => one.Game.Config.IntimateMode = false);
        var (ta, tm, tj) = (a.Game.Plugin.Tools, m.Game.Plugin.Tools, j.Game.Plugin.Tools);
        LineUpState? LineA() => ta.LineUpWith("Mira Sol");
        LineUpState? LineM() => tm.LineUpWith("Aria Vale");

        // How far the third has either of the two from where their own screen draws them.
        (float A, float M) Off() => (Vector3.Distance(DrawnRoot(j.Of(a)), DrawnRoot(a.Own)), Vector3.Distance(DrawnRoot(j.Of(m)), DrawnRoot(m.Own)));
        string Said((float A, float M) off) => FormattableString.Invariant($"{off.A * 1000f:F1} and {off.M * 1000f:F1} mm");
        var (leap, last) = (0f, ((Vector3, Vector3)?)null);
        j.Seen = () =>
        {
            var now = (DrawnRoot(j.Of(a)), DrawnRoot(j.Of(m)));
            if (last is { } was && !j.Stutters)
                leap = MathF.Max(leap, MathF.Max(Vector3.Distance(now.Item1, was.Item1), Vector3.Distance(now.Item2, was.Item2)));
            last = now;
        };

        yield return Evening.For(0.5);
        a.With(() => PairingChecks.AdjustOn(ta.ViewOf(ta.Who("Mira Sol"))));
        yield return new Wait(() => LineA() is { On: true, Weight: 1f } && LineM() is { On: true, Weight: 1f } && tj.SpotsWatched == 1, 8.0);
        var on = e.Came;
        // Not once off again in these first seconds, while everybody's setup settles.
        var lost = false;
        for (var k = 0; k < 25; k++)
        {
            yield return Evening.For(0.1);
            lost |= tj.SpotsWatched != 1;
        }

        var off = Off();
        var gone = MathF.Max(Vector3.Distance(DrawnRoot(a.Own), a.At), Vector3.Distance(DrawnRoot(m.Own), m.At));
        e.Check(FormattableString.Invariant($"Line up puts one of the two {gone:F2} m from where the game has them, and the third sees both where they are drawn on their own screens ({Said(off)}), by one word ({tj.SpotsWatched}, lost in between: {lost})"),
            on && !lost && gone > 0.5f && off is { A: < 0.004f, M: < 0.004f } && tj.SpotsWatched == 1);

        for (var k = 0; k < 3; k++)
        {
            a.With(() => ta.ViewOf(ta.Who("Mira Sol")).LineUp.Nudge!(LineUpAxis.Forward, 1, LineUpStep.Big));
            m.With(() => tm.ViewOf(tm.Who("Aria Vale")).LineUp.Nudge!(LineUpAxis.Turn, 1, LineUpStep.Big));
            yield return Evening.For(0.4);
        }

        yield return Evening.For(3.0);
        off = Off();
        e.Check($"moved by both of them, the third has them there as well ({Said(off)})", off is { A: < 0.004f, M: < 0.004f });

        // Who moves is swapped: nobody leaps on the third's screen, and both are said now.
        leap = 0f;
        var self = LineA()!.MoveSelf;
        a.With(() => ta.LineUpWith("Mira Sol")!.SetMover(self ? LineUpWho.Them : LineUpWho.Me));
        yield return new Wait(() => LineM() is { } line && line.MoveSelf == self, 4.0);
        yield return Evening.For(3.0);
        off = Off();
        e.Check(FormattableString.Invariant($"who moves is swapped: on the third's screen nobody goes further than {leap * 1000f:F0} mm in a frame, and both are where they are drawn ({Said(off)}), each by their own word ({tj.SpotsWatched})"),
            e.Computers.Exists(static one => one.Stutters) || (leap < 0.02f && off is { A: < 0.004f, M: < 0.004f } && tj.SpotsWatched == 2));
        a.With(() => ta.ViewOf(ta.Who("Mira Sol")).LineUp.Nudge!(LineUpAxis.Right, 1, LineUpStep.Big));
        yield return Evening.For(3.5);
        off = Off();
        e.Check($"and moved on from there ({Said(off)})", off is { A: < 0.004f, M: < 0.004f });

        // The third's own say: adult content off shows nothing of it, on again it does.
        j.With(() => j.Game.Config.AdultContent = false);
        yield return new Wait(() => j.Of(a).Character.PoseIsUntouched(out _) && j.Of(m).Character.PoseIsUntouched(out _), 1.5);
        e.Check("with adult content off on the third's screen both are where the game has them", e.Came);
        j.With(() => j.Game.Config.AdultContent = true);
        yield return Evening.For(5.0);
        off = Off();
        e.Check($"switched on again they are back ({Said(off)})", off is { A: < 0.004f, M: < 0.004f });
        e.Check($"the third is never drawn anywhere else themself ({j.Own.Editor.DrawnAtCount})", j.Own.Editor.DrawnAtCount == 0 && !j.PlaceWritten);

        // Over: softly, and all are as the game has them.
        leap = 0f;
        a.With(() => ta.ViewOf(ta.Who("Mira Sol")).LineUp.Toggle!());
        yield return new Wait(() => a.Home && m.Home && j.Home, 6.0);
        e.Check(FormattableString.Invariant($"switched off, all three are as the game has them, and nobody snaps on the third's screen ({leap * 1000f:F0} mm in a frame at the most)"), e.Came && (leap < 0.4f || j.Stutters));
        yield return new Wait(() => tj.SpotsWatched == 0, 9.0);
        e.Check("and nothing of it is kept", e.Came);

        // A step ends it on their screens, and on the third's.
        a.With(() => PairingChecks.AdjustOn(ta.ViewOf(ta.Who("Mira Sol"))));
        yield return new Wait(() => LineA() is { On: true, Weight: 1f } && LineM() is { On: true, Weight: 1f } && tj.SpotsWatched > 0, 8.0);
        yield return Evening.For(2.0);
        a.Walks(0.6f);
        yield return new Wait(() => a.Home && m.Home && j.Home && LineA() is not { On: true }, 6.0);
        var home = e.Came;
        yield return Evening.For(4.0);
        e.Check($"a step ends it on all three ({home}), and nobody is pulled back to the old spot after it ({j.Home})", home && j.Home);
        j.Seen = null;
    }

    /// <summary> Two in a round on looping emotes, drawn together by Adjust: the third sees them so, has their loops in step, and hears them. </summary>
    private static IEnumerable<Wait> TheThirdEmotes(Evening e)
    {
        var (a, m, j) = (e.Aria, e.Mira, e.Computers[2]);
        yield return e.Meet();

        // As it is out of the box: with the new menu Sync is on by itself in a round.
        foreach (var one in e.Computers)
            one.With(() => one.Game.Config.IntimateNewMenu = true);

        // The three games play the two loops at their own moments, as games do.
        var loops = new Dictionary<Computer, SyncChecks.Loops>();
        foreach (var (one, at) in new[] { (a, 0.3f), (m, 1.1f), (j, 2.4f) })
        {
            var game = loops[one] = new SyncChecks.Loops();
            foreach (var other in new[] { a, m })
            {
                one.Of(other).Member.Looping = true;
                game.Add(one.Of(other).Member.Address, LoopMath.Wrap(at + (other == a ? 0f : 1.7f), 4f));
            }

            one.With(() => one.Game.Plugin.Tools.LoopGame = game);
        }

        var (ta, tj) = (a.Game.Plugin.Tools, j.Game.Plugin.Tools);
        foreach (var (one, game) in loops)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var before = 0.0;
            one.Seen = () =>
            {
                var time = clock.Elapsed.TotalSeconds;
                game.Step((float)(time - before));
                before = time;
            };
        }

        float Apart(Computer on) => loops[on].Apart(on.Of(a).Member.Address, on.Of(m).Member.Address);
        yield return Evening.For(1.0);
        a.With(() => PairingChecks.AdjustOn(ta.ViewOf(ta.Who("Mira Sol"))));
        yield return new Wait(() => ta.LineUpWith("Mira Sol") is { On: true, Weight: 1f } && tj.SpotsWatched == 1, 8.0);
        a.With(() =>
        {
            var line = ta.LineUpWith("Mira Sol")!;
            line.Nudge(LineUpAxis.Forward, 1, LineUpStep.Big);
            line.Nudge(LineUpAxis.Forward, 1, LineUpStep.Big);
            for (var k = 0; k < 12 && MathF.Abs(MathF.Abs(line.Rows.Turn) - 180f) > 1f; k++)
                line.Nudge(LineUpAxis.Turn, 1, LineUpStep.Big);
        });
        yield return new Wait(() => a.Game.Plugin.Intimate.State.Active && m.Game.Plugin.Intimate.State.Active, 12.0);
        var round = e.Came;
        yield return new Wait(() => j.Game.Deformer.RoundsWatched == 2, 6.0);
        var link = LinkEngine.IntimateLinkOf(j.Of(a).Member.Runtime);
        e.Check($"with no animation of the tab, drawn together by Adjust, the two are in a round ({round}), and on the third's screen it is in as well ({link.In}, {link.Depth * 100f:F1} cm), with both rounds watched ({j.Game.Deformer.RoundsWatched})",
            round && link.In && j.Game.Deformer.RoundsWatched == 2);
        if (!round)
            yield break;

        yield return new Wait(() => Apart(j) < LoopMath.InStep && Apart(a) < LoopMath.InStep && Apart(m) < LoopMath.InStep, 8.0);
        var (writesA, writesM) = (loops[j].Bodies[j.Of(a).Member.Address].Writes, loops[j].Bodies[j.Of(m).Member.Address].Writes);
        e.Check(FormattableString.Invariant($"their loops are in step on all three screens ({Apart(a) * 1000f:F0}, {Apart(m) * 1000f:F0} and {Apart(j) * 1000f:F0} ms apart), and on the third's only one of them was moved for it ({writesA} and {writesM} times)"),
            e.Came && Math.Min(writesA, writesM) == 0 && writesA + writesM is > 0 and < 6);

        // Faster, and the third's game plays the two as fast as they do.
        for (var k = 0; k < 2; k++)
        {
            a.With(() => a.Game.Plugin.Intimate.View.Faster?.Invoke());
            yield return Evening.For(0.5);
        }

        yield return Evening.For(3.0);
        var pace = a.Game.Plugin.Intimate.State.Speed;
        float Asked(Computer who) => 1f + (j.Of(who).Member.Runtime.WatchedPace - 1f) * j.Of(who).Member.Runtime.WatchedShare;
        e.Check(FormattableString.Invariant($"faster: {pace:F2} on their screen, {Asked(a):F2} and {Asked(m):F2} for the two on the third's"), pace > 1.1f && MathF.Abs(Asked(a) - pace) < 0.05f && MathF.Abs(Asked(m) - pace) < 0.05f);

        foreach (var one in new[] { a, m })
            one.With(() => one.Game.Command("intimate off"));
        a.With(() => ta.ViewOf(ta.Who("Mira Sol")).LineUp.Toggle!());
        yield return new Wait(() => a.Home && m.Home && j.Home && j.Game.Deformer.RoundsWatched == 0 && tj.WatchedKept == 0, 14.0);
        e.Check($"over, all three are as the game has them ({a.Home}, {m.Home}, {j.Home}; {j.Game.Deformer.RoundsWatched} rounds, {tj.WatchedKept} kept in step)", e.Came);
        foreach (var one in loops.Keys)
            one.Seen = null;
    }
}
