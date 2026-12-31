using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Preview;

/// <summary> One for adults stands still as it begins, with nothing kept out, until one of the two picks a place; and it waits just outside whenever Outside is picked
/// (Anims.OutHold): on both screens and on a third one's, by whole plugins. </summary>
internal static partial class Shots
{
    private static IEnumerable<Wait> StandsOutside(Evening e)
    {
        var (a, m, j) = (e.Aria, e.Mira, e.Computers[2]);

        // The evenings from before are about other things, and have it off (Computer): here it is on, as from the start.
        foreach (var one in e.Computers)
            one.With(() => one.Game.Config.AnimPauses = true);
        yield return e.Meet();
        a.Open = true;
        var grown = a.Service.Tiles.FirstOrDefault(static tile => tile is { Adult: true, Solo: false });
        if (grown == null)
        {
            e.Check("there is one for adults to try it with", false);
            yield break;
        }

        bool Third(Func<AnimLayer, bool> has) => j.Game.Deformer.Others.Any(layer => layer.Plays && has(layer));
        static bool Lit(Computer on) => on.Game.Plugin.Intimate.View is { ShowSockets: true, SocketIn: 2 };
        static bool Unpicked(Computer on) => on.Game.Plugin.Intimate.View is { ShowSockets: true, SocketPicked: -1 } view && view.SocketIn != 2;
        bool KeptOut() => a.Own.Member.Runtime.KeepOut != null && m.Of(a).Member.Runtime.KeepOut != null;
        bool NotKeptOut() => a.Own.Member.Runtime.KeepOut == null && m.Of(a).Member.Runtime.KeepOut == null;
        static bool Round(Computer on) => on.Game.Plugin.Intimate.State.Active;
        static void Picks(Computer who, SocketPick place) => who.With(() => who.Game.Plugin.Intimate.View.PickSocket?.Invoke(Entwine.Intimate.IntimateBridge.IndexOf(place)));
        double Apart() => a.Layer.Round > 0.0 ? Math.IEEERemainder(e.Apart, a.Layer.Round) : e.Apart;
        bool Knows(Computer one, Computer of) => one.Game.Pairing.Pauses(of.Game.Identity);

        // That the other one's screen stands still too is heard with the question and with the yes: by the time it begins both know.
        a.Click(grown, m);
        yield return e.Asked(m);
        m.Press("Accept");
        yield return e.BothPlay();
        var play = e.Came;
        e.Check("by the time it begins each of the two has heard that the other one's screen stands still outside as well", play && Knows(a, m) && Knows(m, a));
        yield return new Wait(() => a.Layer.Paused && m.Layer.Paused && Round(a) && Round(m) && Unpicked(a) && Unpicked(m), 8.0);
        var (clockA, clockM) = (a.Layer.Clock, m.Layer.Clock);
        e.Check(FormattableString.Invariant($"one for adults stands still on both screens as it begins ({clockA:F2} and {clockM:F2} s in), intimate mode is on, and in both menus nothing is picked and Outside is not lit"),
            play && e.Came && Math.Abs(clockA - clockM) < 0.1);
        yield return new Wait(() => Third(static layer => layer.Paused), 12.0);
        e.Check("and so it does on the screen of a third who watches them", e.Came);
        yield return Evening.For(5.0);
        var (thenA, thenM) = (a.Layer.Clock, m.Layer.Clock);
        var (linkA, linkM) = (LinkEngine.IntimateLinkOf(a.Own.Member.Runtime), LinkEngine.IntimateLinkOf(m.Of(a).Member.Runtime));
        var (deepA, deepM) = (linkA is { In: true, Outside: false } ? linkA.Depth : 0f, linkM is { In: true, Outside: false } ? linkM.Depth : 0f);
        e.Check(FormattableString.Invariant($"five seconds on it still does, on all three ({thenA:F2} and {thenM:F2} s in), and he is kept out on neither screen: he is where the animation has him ({deepA * 100f:F1} and {deepM * 100f:F1} cm in; outside: {linkA.Outside}, {linkM.Outside})"),
            a.Layer.Paused && m.Layer.Paused && Third(static layer => layer.Paused) && Math.Abs(thenA - clockA) < 0.1 && Math.Abs(thenM - clockM) < 0.1 && Round(a) && Round(m)
            && NotKeptOut() && Math.Abs(deepA - deepM) < 0.02f);

        // She picks a place: on from there on all three, slowly, and the two are together.
        Picks(m, SocketPick.Vagina);
        yield return new Wait(() => !a.Layer.PausedOrStarts && !m.Layer.PausedOrStarts && !Third(static layer => layer.PausedOrStarts), 10.0);
        var went = e.Came;
        yield return Evening.For(6.0);
        var inNow = LinkEngine.IntimateLinkOf(a.Own.Member.Runtime) is { In: true, Outside: false } inIt ? inIt.Depth : 0f;
        e.Check(FormattableString.Invariant($"she picks a place and it goes on, on all three; six seconds later the two screens are {Apart() * 1000.0:F0} ms apart, {a.Layer.Clock - thenA:F1} s on, and he is in ({inNow * 100f:F1} cm)"),
            went && a.Playing && m.Playing && Math.Abs(Apart()) < 2.0 * SameMoment && a.Layer.Clock > thenA + 2.0 && a.Game.Plugin.Intimate.State.Socket.Pick == SocketPick.Vagina && inNow > 0.01f);

        // He picks Outside: back there, on all three. And a place again.
        Picks(a, SocketPick.Outside);
        yield return new Wait(() => a.Layer.Paused && m.Layer.Paused && Third(static layer => layer.Paused), 10.0);
        var back = e.Came;
        yield return Evening.For(2.0);
        e.Check(FormattableString.Invariant($"he picks Outside and it stands still again where it began, on all three ({a.Layer.Clock:F2} and {m.Layer.Clock:F2} s in); now he is kept out on both screens and Outside is lit in both menus"),
            back && a.Layer.Paused && m.Layer.Paused && Math.Abs(a.Layer.Clock - clockA) < 0.1 && Math.Abs(m.Layer.Clock - clockM) < 0.1 && KeptOut() && Lit(a) && Lit(m));
        Picks(a, SocketPick.Vagina);
        yield return new Wait(() => !a.Layer.PausedOrStarts && !m.Layer.PausedOrStarts && !Third(static layer => layer.PausedOrStarts), 10.0);
        went = e.Came;
        yield return Evening.For(6.0);
        e.Check(FormattableString.Invariant($"a place again and it goes on once more, the two {Apart() * 1000.0:F0} ms apart six seconds later"), went && a.Playing && m.Playing && Math.Abs(Apart()) < 2.0 * SameMoment);

        // A climax, and while they rest from it she picks Outside: he comes out on all three, they go on resting, and with a place picked he is in again.
        static bool Rests(Computer on) => on.Game.Plugin.Intimate.State.Now.Phase == IntimatePhase.After;
        a.With(() => a.Game.Plugin.Intimate.View.Climax?.Invoke());
        yield return new Wait(() => Rests(a) && Rests(m) && a.Layer.Rests && m.Layer.Rests, 40.0);
        var rested = e.Came;
        yield return Evening.For(1.0);
        Picks(m, SocketPick.Outside);
        yield return new Wait(() => a.Layer.Paused && m.Layer.Paused && Third(static layer => layer.Paused), 10.0);
        back = e.Came;
        yield return Evening.For(2.0);
        e.Check($"resting after a climax ({rested}) she picks Outside: he comes out on all three ({back}), kept out on both screens, and both still rest",
            rested && back && a.Layer.Paused && m.Layer.Paused && Rests(a) && Rests(m) && KeptOut() && Lit(a) && Lit(m) && a.Own.Member.Runtime.Spent && m.Own.Member.Runtime.Spent);
        Picks(a, SocketPick.Vagina);
        yield return new Wait(() => a.Layer.Rests && m.Layer.Rests && NotKeptOut(), 30.0);
        e.Check($"and he puts it back in: both screens come to rest there again ({a.Layer.Rests}, {m.Layer.Rests})", e.Came && Rests(a) && Rests(m) && a.Playing && m.Playing);
        a.With(() => a.Game.Plugin.Intimate.View.Again?.Invoke());
        yield return new Wait(() => !Rests(a) && !Rests(m) && !a.Layer.Rests && !m.Layer.Rests && !a.Layer.Thrusts && !m.Layer.Thrusts, 15.0);
        e.Check("Again, and it goes on for both", e.Came && a.Playing && m.Playing);

        // Her switch off in the middle of it: Outside stops it on neither screen any more.
        m.With(() => m.Game.Config.AnimPauses = false);
        yield return new Wait(() => !Knows(a, m), 10.0);
        var heard = e.Came;
        Picks(a, SocketPick.Outside);
        yield return Evening.For(4.0);
        e.Check("with the switch off on her screen he hears of it, and Outside then stops it on neither", heard && !a.Layer.Paused && !m.Layer.Paused && a.Playing && m.Playing);

        // And begun anew like that, nobody is held: it plays as it always did.
        a.With(a.Service.Stop);
        yield return e.AllHome(12.0);
        a.Click(grown, m);
        yield return e.Asked(m);
        m.Press("Accept");
        yield return e.BothPlay();
        play = e.Came;
        var (ever, from) = (false, a.Layer.Clock);
        a.Seen = () => ever |= a.Layer.Paused;
        m.Seen = () => ever |= m.Layer.Paused;
        yield return Evening.For(4.0);
        (a.Seen, m.Seen) = (null, null);
        e.Check(FormattableString.Invariant($"begun anew with her switch off, it stands still on neither screen and plays from its beginning ({a.Layer.Clock - from:F1} s of it in four)"),
            play && !ever && a.Playing && m.Playing && a.Layer.Clock > from + 2.0);
        a.With(a.Service.Stop);
        yield return e.AllHome(12.0);
    }
}
