using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Tests;

namespace Entwine.Preview;

/// <summary> Two play together and a third one, a pair of both, watches. </summary>
internal static partial class Shots
{
    private static IEnumerable<Wait> TheThirdSees(Evening e)
    {
        var (a, m, j) = (e.Aria, e.Mira, e.Computers[2]);
        yield return e.Meet();
        foreach (var wait in e.Begin(a, m, AnimHands))
            yield return wait;
        var play = e.Came;
        yield return new Wait(() => Both(j), 12.0);
        e.Check($"both play it, and the third sees both of them in it without being asked ({j.Questions} questions)", play && e.Came && j.Questions == 0 && !j.Own.Editor.Laid && j.Service.State == AnimState.Nothing);
        yield return Evening.For(4.0);
        var off = Off();
        e.Check($"on the third's screen the two are as on theirs: hips, hands, heads and feet {off * 1000f:F0} mm from there at the most", off < 0.04f);
        var (says, back) = (CardOf(a, j)[PairThing.Animation], CardOf(j, a)[PairThing.Animation]);
        e.Check($"What pairs get says so on both sides (\"{says.Name}\": {says.To.Word}, {says.To.Why}; there {back.From.Word})", says is { Name: "With somebody else", To: { State: WayState.Went, Word: "plays" } } && says.To.Why.Contains("Mira", StringComparison.Ordinal)
            && back is { Name: "With somebody else", From.Word: "plays" });
        e.Check("and on the third's screen nobody's place is written, nor is the third on theirs in anything", !j.PlaceWritten && !a.Of(j).Editor.Laid && !m.Of(j).Editor.Laid);

        // The parts changed: so it is there too, without the two standing still for it.
        a.With(a.Service.Swap);
        yield return Evening.For(6.0);
        off = Off();
        e.Check($"the parts changed, the third sees that as well ({off * 1000f:F0} mm)", Both(j) && off < 0.04f);

        j.With(() => j.Game.Config.Enabled = false);
        yield return new Wait(() => j.Home, 5.0);
        e.Check($"with Entwine off the third sees the two as the game has them ({Why(j)})", e.Came);
        j.With(() => j.Game.Config.Enabled = true);
        yield return new Wait(() => Both(j), 12.0);

        // Both let it go on while they walk: he sets off, and it does on all three screens.
        foreach (var one in new[] { a, m })
            one.With(() => one.Game.Config.AnimWalks = true);
        yield return Evening.For(1.0);
        var (from, ended) = (a.At, false);
        a.Walks(1.2f);
        for (var i = 0; i < 12; i++)
        {
            yield return Evening.For(0.25);
            ended |= !a.Playing || !m.Playing || !Both(j);
        }

        e.Check($"to go on while they walk it does, on all three screens ({Vector3.Distance(from, a.At):F1} m)", !ended && Vector3.Distance(from, a.At) > 1.5f);
        yield return Evening.For(1.0);
        e.Check($"and she is with him there too ({Off() * 1000f:F0} mm)", Off() < 0.04f);

        // She no longer wants that: his next step ends it for all.
        m.With(() => m.Game.Config.AnimWalks = false);
        yield return Evening.For(0.5);
        a.Walks(0.5f);
        yield return new Wait(() => !a.Playing && !m.Playing, 6.0);
        e.Check("with one of the two not wanting it a step ends it, for both", e.Came);
        yield return new Wait(() => j.Home && a.Home && m.Home, 12.0);
        e.Check("over, all three screens are as the game has them", e.Came);
        yield return Evening.For(5.0);
        e.Check($"and nothing of it lies in the mailbox ({Lying(a, j)}, {Lying(m, j)}, {Lying(a, m)})", Lying(a, j) == 0 && Lying(m, j) == 0 && Lying(a, m) == 0);

        static string Why(Computer on) => $"others {on.Game.Deformer.Others.Count}, shows {on.Game.Deformer.Others.Exists(static o => o.Shows)}, guest {on.Game.Deformer.Others.Exists(static o => o.Guest.Shows)}, own {on.Layer.Shows}; "
            + string.Join("; ", on.Game.Bodies.Select(b => b.Character.PoseIsUntouched(out var first) ? "as ever" : first));
        bool Both(Computer on) => on.Of(a).Editor.Laid && on.Of(m).Editor.Laid;
        float Off() => new[] { a, m }.Max(one => Watched.Take(FirstToHang).Max(bone => Vector3.Distance(j.Of(one).Character.WorldNow(bone), a.Of(one).Character.WorldNow(bone))));
        int Lying(Computer of, Computer to)
        {
            var secret = of.Game.Config.Links!.First(l => l.Identity == to.Game.Identity).SecretBytes()!;
            return Enumerable.Range(AnimParcel.MostBoxes, LoneParcel.MostBoxes).Sum(i => e.Box.Peek(MailKind.Box, PairCrypto.AnimAddress(secret, of.Game.Identity, i)) is { } lies ? lies.Length - 29 : 0);
        }
    }

    /// <summary> One for adults: only on the screen of a third who has adult content on, and gone at once with it. </summary>
    private static IEnumerable<Wait> TheThirdAdult(Evening e)
    {
        var (a, m, j) = (e.Aria, e.Mira, e.Computers[2]);
        yield return e.Meet();
        a.Open = true;
        var grown = a.Service.Tiles.FirstOrDefault(static tile => tile is { Adult: true, Solo: false });
        if (grown == null)
        {
            e.Check("there is one for adults to try it with", false);
            yield break;
        }

        j.With(() => j.Game.Config.AdultContent = false);
        a.Click(grown, m);
        yield return e.Asked(m);
        m.Press("Accept");
        yield return e.BothPlay();
        var play = e.Came;
        var ever = false;
        j.Seen = () => ever |= j.Of(a).Editor.Laid || j.Of(m).Editor.Laid;
        yield return Evening.For(7.0);
        e.Check("one for adults is never on the screen of a third with adult content off", play && a.Playing && !ever);
        j.Seen = null;
        j.With(() => j.Game.Config.AdultContent = true);
        yield return new Wait(() => j.Of(a).Editor.Laid && j.Of(m).Editor.Laid, 12.0);
        e.Check("with it on it is", e.Came);
        var (off, mine) = (j.Game.Deformer.WatchedHits, j.Game.Deformer.SoundsAsked.Sum());
        yield return new Wait(() => j.Game.Deformer.WatchedHits >= off + 3, 10.0);
        var link = LinkEngine.IntimateLinkOf(j.Of(a).Member.Runtime);
        e.Check($"and their strokes are heard there, and none before ({off}, then {j.Game.Deformer.WatchedHits}; in: {link.In}, {link.Depth * 100f:F1} cm), without the third being in a round", e.Came && off == 0 && j.Game.Deformer.SoundsAsked.Sum() == mine);

        // A round of the two with a climax: the third sees each pulse of it, and whoever the round is with sees none twice.
        foreach (var one in e.Computers)
            one.With(() => (one.Game.Config.CumEnabled, one.Game.StepsCum) = (true, true));
        a.With(() => a.Game.Config.ClimaxBuildUp = 1f);
        yield return new Wait(() => a.Game.Plugin.Intimate.State.Active && m.Game.Plugin.Intimate.State.Active, 8.0);
        var round = e.Came;
        yield return Evening.For(1.0);
        foreach (var one in e.Computers)
            one.Log.Clear();
        a.With(() => a.Game.Plugin.Intimate.View.Climax?.Invoke());
        static int Fills(Computer on) => on.Log.Count(static line => line.Contains("filled to", StringComparison.Ordinal));
        yield return new Wait(() => Fills(j) >= Entwine.Deform.Climax.Pulses, 25.0);
        yield return Evening.For(2.5);
        e.Check($"a climax of the two is seen by the third, pulse for pulse, and nobody sees one twice ({Fills(a)}, {Fills(m)} and {Fills(j)}; heard {j.Log.Count(static line => line.Contains("cum: heard climax", StringComparison.Ordinal))})",
            round && Fills(a) > 0 && Fills(m) == Fills(a) && Fills(j) == Fills(a) && !j.Game.Plugin.Intimate.State.Active);
        j.With(() => j.Game.Config.AdultContent = false);
        yield return new Wait(() => !j.Of(a).Editor.Laid && !j.Of(m).Editor.Laid, 0.6);
        e.Check("and gone at once when that is switched off", e.Came && a.Playing && m.Playing);
        var still = j.Game.Deformer.WatchedHits;
        yield return Evening.For(2.0);
        e.Check("nor is anything of it heard then", j.Game.Deformer.WatchedHits == still);
        foreach (var one in new[] { a, m })
            one.With(() => one.Game.Command("intimate off"));
        a.Stop();
        yield return new Wait(() => j.Home && a.Home && m.Home, 12.0);
        e.Check("over, all three are as the game has them", e.Came);
    }
}
