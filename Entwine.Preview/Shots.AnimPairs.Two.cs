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
        var couples = j.Service.Couples.ToArray();
        e.Check($"and Overview has the two as a couple there, once and by the name of what they play ({string.Join("; ", couples)}), but not on their own screens ({a.Service.Couples.Count}, {m.Service.Couples.Count})",
            couples is [{ Title.Length: > 0 } couple] && new[] { couple.One, couple.Other }.Order().SequenceEqual(["Aria Vale", "Mira Sol"]) && a.Service.Couples.Count == 0 && m.Service.Couples.Count == 0);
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
            return Enumerable.Range(0, CoupleParcel.MostBoxes).Select(LoneParcel.Slot).Sum(i => e.Box.Peek(MailKind.Box, PairCrypto.AnimAddress(secret, of.Game.Identity, i)) is { } lies ? lies.Length - 29 : 0);
        }
    }

    /// <summary> Everybody who shows such things cleans up: until then a belly that was filled stays a little round, and is not as the game has it. </summary>
    private static void CleanUp(Evening e)
    {
        foreach (var one in e.Computers.Where(static one => one.Game.Config.AdultContent))
            one.With(() => one.Game.Command("clean all"));
    }

    /// <summary> He gives, and she has a penis too and is on Both: at the climax he fills her and she shoots and squirts, on all three screens; with her penis off she only squirts. </summary>
    private static IEnumerable<Wait> BothShoot(Evening e, bool off)
    {
        var (a, m, j) = (e.Aria, e.Mira, e.Computers[2]);
        a.With(() => PlayRoles.Choose(a.Game.Config.SetupFor(a.Name), PlayRole.Give));
        m.With(() => PlayRoles.Choose(m.Game.Config.SetupFor(m.Name), PlayRole.Both));
        if (off)
        {
            m.With(() =>
            {
                var setup = m.Game.Config.SetupFor(m.Name);
                PartTemplates.Wish(setup, setup.Plugs!.First(static p => p.Template == PartTemplates.Plug), false);
            });
        }

        yield return e.Meet();
        a.Open = true;
        var grown = a.Service.Tiles.FirstOrDefault(static tile => tile is { Adult: true, Solo: false });
        if (grown == null)
        {
            e.Check("there is one for adults to try it with", false);
            yield break;
        }

        foreach (var one in e.Computers)
            one.With(() => (one.Game.Config.CumEnabled, one.Game.StepsCum) = (true, true));
        a.With(() => a.Game.Config.ClimaxBuildUp = 1f);
        a.Click(grown, m);
        yield return e.Asked(m);
        m.Press("Accept");
        yield return e.BothPlay();
        yield return new Wait(() => a.Game.Plugin.Intimate.State.Active && m.Game.Plugin.Intimate.State.Active && j.Of(a).Editor.Laid && j.Of(m).Editor.Laid && j.Game.Deformer.RoundsWatched == 2, 14.0);
        var round = e.Came && a.Game.Plugin.Intimate.State.Gives && !m.Game.Plugin.Intimate.State.Gives;
        yield return Evening.For(1.0);
        foreach (var one in e.Computers)
            one.Log.Clear();
        a.With(() => a.Game.Plugin.Intimate.View.Climax?.Invoke());
        static int Count(Computer on, string what) => on.Log.Count(line => line.Contains(what, StringComparison.Ordinal));
        bool Hers(string line, string what) => line.Contains(what, StringComparison.Ordinal) && line.Contains("from Mira Sol", StringComparison.Ordinal);
        yield return new Wait(() => e.Computers.TrueForAll(on => on.Log.Count(line => Hers(line, "cum: squirt ")) >= Entwine.Deform.Climax.Pulses), 25.0);
        yield return Evening.For(2.0);
        int[] hers = [.. e.Computers.Select(on => on.Log.Count(line => Hers(line, "cum: shot ")))], wet = [.. e.Computers.Select(on => on.Log.Count(line => Hers(line, "cum: squirt ")))], fills = [.. e.Computers.Select(on => Count(on, "filled to"))];
        e.Check($"he gives and she is on Both with a pussy, her penis {(off ? "off" : "on")}: on all three screens she shoots {(off ? "none" : "each pulse")} ({string.Join(", ", hers)}) and squirts each ({string.Join(", ", wet)}), and he fills her as before ({string.Join(", ", fills)})",
            round && hers.All(n => n == (off ? 0 : Entwine.Deform.Climax.Pulses)) && fills.All(n => n > 0 && n == fills[0])
            && wet.All(static n => n == Entwine.Deform.Climax.Pulses));
        foreach (var one in new[] { a, m })
            one.With(() => one.Game.Command("intimate off"));
        a.Stop();
        CleanUp(e);
        yield return new Wait(() => j.Home && a.Home && m.Home && j.Game.Deformer.RoundsWatched == 0, 12.0);
        e.Check("and over, all three screens are as the game has them", e.Came);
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
        var (thrustA, thrustM, slowA, slowM) = (false, false, 1.0, 1.0);
        a.Seen = () => (thrustA, slowA) = (thrustA | a.Layer.Thrusts, a.Layer.Thrusts ? Math.Min(slowA, a.Layer.Speed) : slowA);
        m.Seen = () => (thrustM, slowM) = (thrustM | m.Layer.Thrusts, m.Layer.Thrusts ? Math.Min(slowM, m.Layer.Speed) : slowM);
        // What the round does to the two is on the third's screen as well: each pulse on both of them, by what each says of their own body, and nothing on the third.
        var (pulsesA, pulsesM, pulsesOwn, onThird, watched, level) = (0, 0, 0, false, 0, 0f);
        var (thrustJ, shareJ) = (false, 0f);
        j.Seen = () =>
        {
            var (his, hers) = (j.Of(a).Member.Runtime.Climax, j.Of(m).Member.Runtime.Climax);
            (pulsesA, pulsesM, level) = (Math.Max(pulsesA, his.PulseNumber), Math.Max(pulsesM, hers.PulseNumber), MathF.Max(level, MathF.Min(his.Level, hers.Level)));
            pulsesOwn = Math.Max(pulsesOwn, a.Own.Member.Runtime.Climax.PulseNumber);
            onThird |= j.Own.Member.Runtime.Climax.Shows;
            watched = Math.Max(watched, j.Game.Deformer.RoundsWatched);
            thrustJ |= j.Game.Deformer.Others.Any(static layer => layer.Thrusts);
            shareJ = MathF.Max(shareJ, MathF.Min(j.Of(a).Member.Runtime.WatchedShare, j.Of(m).Member.Runtime.WatchedShare));
        };
        var (gushes, cumSounds) = (j.Game.Deformer.WatchedPulses, j.Game.Plugin.Cum.PulseSounds);
        a.With(() => a.Game.Plugin.Intimate.View.Climax?.Invoke());
        static int Fills(Computer on) => on.Log.Count(static line => line.Contains("filled to", StringComparison.Ordinal));
        yield return new Wait(() => Fills(j) >= Entwine.Deform.Climax.Pulses, 25.0);
        yield return Evening.For(2.5);
        e.Check($"a climax of the two is seen by the third, pulse for pulse, and nobody sees one twice ({Fills(a)}, {Fills(m)} and {Fills(j)}; heard {j.Log.Count(static line => line.Contains("cum: heard climax", StringComparison.Ordinal))})",
            round && Fills(a) > 0 && Fills(m) == Fills(a) && Fills(j) == Fills(a) && !j.Game.Plugin.Intimate.State.Active);
        e.Check($"and the third hears each pulse of it once, from the round of the one who gives ({j.Game.Deformer.WatchedPulses - gushes} gushes for {Entwine.Deform.Climax.Pulses} pulses, {j.Game.Plugin.Cum.PulseSounds - cumSounds} more from the cum)",
            j.Game.Deformer.WatchedPulses - gushes == Entwine.Deform.Climax.Pulses && j.Game.Plugin.Cum.PulseSounds == cumSounds);
        j.Seen = null;
        e.Check(FormattableString.Invariant($"what the round does to the two shows on the third's screen: {pulsesA} and {pulsesM} pulses of {pulsesOwn}, as high as {level:F2}, {watched} rounds watched, and nothing on the third ({onThird})"),
            pulsesOwn == Entwine.Deform.Climax.Pulses && pulsesA == pulsesOwn && pulsesM == pulsesOwn && level > 0.5f && watched == 2 && !onThird);
        e.Check(FormattableString.Invariant($"the third's screen makes the final thrust of the two as well ({thrustJ}), and has the round's pace for both of them ({shareJ:F2})"), thrustJ && shareJ > 0.9f);
        // Each of the two makes the final thrust on their own screen and rests where it ended, and so it is on the third's: until one of them goes again, and then they begin slowly on all three.
        bool Third(Func<Anims.AnimLayer, bool> has) => j.Game.Deformer.Others.Any(layer => layer.Plays && has(layer));
        yield return new Wait(() => a.Layer.Rests && m.Layer.Rests && Third(static layer => layer.Rests), 14.0);
        var restAll = e.Came;

        // While the two rest, the giver's hips move a little, back and in again: on all three screens, and on nobody else's body.
        // The first one's own screen says who the giver is, and all three are at the same moment of the rest.
        var (backA, backM, backJ, backOther) = (0f, 0f, 0f, 0f);
        var firstGives = a.Own.Member.Runtime.Climax.Gives;
        var beside = System.Diagnostics.Stopwatch.StartNew();
        var (atA, atM, atJ) = (double.NaN, double.NaN, double.NaN);
        (float Gives, float Other, double At) Back(Body first, Body second)
        {
            var (gives, other) = firstGives ? (first, second) : (second, first);
            return (gives.Member.Runtime.React.RestBack, other.Member.Runtime.React.RestBack, gives.Member.Runtime.Climax.RestFor - beside.Elapsed.TotalSeconds);
        }

        var (seenA, seenM, seenJ) = (a.Seen, m.Seen, j.Seen);
        a.Seen = () =>
        {
            seenA?.Invoke();
            var back = Back(a.Own, a.Of(m));
            (backA, backOther, atA) = (MathF.Max(backA, back.Gives), MathF.Max(backOther, back.Other), back.At);
        };
        m.Seen = () =>
        {
            seenM?.Invoke();
            var back = Back(m.Of(a), m.Own);
            (backM, backOther, atM) = (MathF.Max(backM, back.Gives), MathF.Max(backOther, back.Other), back.At);
        };
        j.Seen = () =>
        {
            seenJ?.Invoke();
            var back = Back(j.Of(a), j.Of(m));
            (backJ, backOther, atJ) = (MathF.Max(backJ, back.Gives), MathF.Max(backOther, MathF.Max(back.Other, j.Own.Member.Runtime.React.RestBack)), back.At);
        };
        yield return Evening.For(8.0);
        (a.Seen, m.Seen, j.Seen) = (seenA, seenM, seenJ);
        restAll &= a.Layer.Rests && m.Layer.Rests && Third(static layer => layer.Rests);
        var restsApart = Math.Max(atA, Math.Max(atM, atJ)) - Math.Min(atA, Math.Min(atM, atJ));
        e.Check(FormattableString.Invariant($"resting, the one whose plug is in goes on a little on all three screens: that one's hips draw back by {backA * 1000f:F0}, {backM * 1000f:F0} and {backJ * 1000f:F0} mm at the most, the other one's on none ({backOther * 1000f:F1}), and the three are at the same moment of the rest ({restsApart:F2} s apart)"),
            backA > 0.012f && backM > 0.012f && backJ > 0.012f && MathF.Max(backA, MathF.Max(backM, backJ)) <= LinkEngine.RestThrust + 1e-4f && backOther < 1e-4f && restsApart < 0.3);
        a.With(() => a.Game.Plugin.Intimate.View.Again?.Invoke());
        yield return Evening.For(1.5);
        var restOver = !a.Layer.Rests && !m.Layer.Rests && !Third(static layer => layer.Rests);
        e.Check($"after it the two rest on all three screens for as long as they like ({restAll}), and one press lets them go on, on all three ({restOver})", restAll && restOver);
        yield return new Wait(() => !a.Layer.Thrusts && !m.Layer.Thrusts, 14.0);
        var let = e.Came;
        var (slowest, wished) = (float.PositiveInfinity, 0f);
        a.Seen = () => (slowest, wished) = (a.Layer.Plays && !a.Layer.Thrusts ? MathF.Min(slowest, a.Layer.Speed) : slowest, a.Game.Pairing.Anims.Beat.Speed);
        m.Seen = null;
        yield return Evening.For(4.0);
        a.Seen = null;
        e.Check(FormattableString.Invariant($"after it nobody stands still while the two come together: never under {slowest:F2} at a pace of {wished:F2}"), slowest >= 0.1f && wished > 0f);
        var apart = a.Layer.Round > 0.0 ? Math.IEEERemainder(e.Apart, a.Layer.Round) : e.Apart;
        e.Check(FormattableString.Invariant($"with a pair each screen makes the final thrust ({thrustA}, {thrustM}), lets go of it, and four seconds on the two are together again ({apart * 1000.0:F0} ms apart)"),
            thrustA && thrustM && let && a.Playing && m.Playing && Math.Abs(apart) < 0.12);
        j.With(() => j.Game.Config.AdultContent = false);
        yield return new Wait(() => !j.Of(a).Editor.Laid && !j.Of(m).Editor.Laid, 0.6);
        e.Check("and gone at once when that is switched off", e.Came && a.Playing && m.Playing);
        var still = j.Game.Deformer.WatchedHits;
        yield return Evening.For(2.0);
        e.Check("nor is anything of it heard then", j.Game.Deformer.WatchedHits == still);
        a.With(() => a.Game.Plugin.Intimate.View.Leave?.Invoke());
        var here = !a.Playing && !a.Game.Plugin.Intimate.State.Active;
        yield return new Wait(() => !m.Playing && !m.Game.Plugin.Intimate.State.Active, 6.0);
        e.Check($"the cross on one's menu ends the round and the animation there at once ({here}), and on the other's screen too", here && e.Came);
        yield return new Wait(() => j.Game.Deformer.RoundsWatched == 0, 6.0);
        e.Check($"the round over, nothing of it stays on the third's screen ({j.Game.Deformer.RoundsWatched} rounds, {j.Of(a).Member.Runtime.Climax.Shows})", e.Came && !j.Of(a).Member.Runtime.Climax.Shows && !j.Of(m).Member.Runtime.Climax.Shows);
        a.Stop();
        CleanUp(e);
        yield return new Wait(() => j.Home && a.Home && m.Home, 12.0);
        e.Check("over, all three are as the game has them", e.Came);
    }

    /// <summary> Pull out is picked for the climax of the two: the third sees it stay outside and land there, as the two do. </summary>
    private static IEnumerable<Wait> TheThirdPulledOut(Evening e)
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

        foreach (var one in e.Computers)
            one.With(() => (one.Game.Config.CumEnabled, one.Game.StepsCum) = (true, true));
        a.With(() => a.Game.Config.ClimaxBuildUp = 1f);
        // The third has intimate mode switched off: that switch is for rounds of their own, what pairs near do is seen all the same.
        j.With(() => j.Game.Config.IntimateMode = false);
        a.Click(grown, m);
        yield return e.Asked(m);
        m.Press("Accept");
        yield return e.BothPlay();
        yield return new Wait(() => a.Game.Plugin.Intimate.State.Active && m.Game.Plugin.Intimate.State.Active && j.Of(a).Editor.Laid && j.Of(m).Editor.Laid && j.Game.Deformer.RoundsWatched == 2, 14.0);
        var round = e.Came;
        yield return Evening.For(1.0);
        var inBefore = LinkEngine.IntimateLinkOf(j.Of(a).Member.Runtime) is { In: true, Outside: false };
        a.With(() => a.Game.Plugin.Intimate.View.PickFinish?.Invoke(true));
        yield return Evening.For(0.8);
        foreach (var one in e.Computers)
            one.Log.Clear();
        var (outThere, outHere, onHer) = (false, false, false);
        j.Seen = () =>
        {
            outThere |= ReferenceEquals(j.Of(a).Member.Runtime.KeepOut, j.Of(m).Member.Runtime);
            onHer |= j.Of(m).Member.Runtime.KeepOut != null;
        };
        a.Seen = () => outHere |= ReferenceEquals(a.Own.Member.Runtime.KeepOut, a.Of(m).Member.Runtime);
        var (gushes, cumSounds) = (j.Game.Deformer.WatchedPulses, j.Game.Plugin.Cum.PulseSounds);
        var moaned = j.Game.Deformer.WatchedMoans;
        a.With(() => a.Game.Plugin.Intimate.View.Climax?.Invoke());
        static int Count(Computer on, string what) => on.Log.Count(line => line.Contains(what, StringComparison.Ordinal));
        yield return new Wait(() => Count(j, "cum: shot ") >= Entwine.Deform.Climax.Pulses || Count(j, "filled to") > 0, 25.0);
        yield return Evening.For(2.0);
        (j.Seen, a.Seen) = (null, null);
        e.Check($"pulled out for the climax, he is kept out on his own screen ({outHere}) and on the third's, who has intimate mode off ({outThere}; in before: {inBefore}), by his word alone ({onHer})", round && inBefore && outHere && outThere && !onHer);
        e.Check($"and it lands outside on all three screens: shots {Count(a, "cum: shot ")}, {Count(m, "cum: shot ")} and {Count(j, "cum: shot ")}, nothing filled ({Count(a, "filled to")}, {Count(m, "filled to")}, {Count(j, "filled to")})",
            Count(a, "cum: shot ") > 0 && Count(j, "cum: shot ") == Count(a, "cum: shot ") && Count(m, "cum: shot ") == Count(a, "cum: shot ") && Count(a, "filled to") + Count(m, "filled to") + Count(j, "filled to") == 0);
        e.Check($"and the third, who has intimate mode off, hears each pulse of it once, from the round of the one who gives ({j.Game.Deformer.WatchedPulses - gushes} gushes for {Entwine.Deform.Climax.Pulses} pulses, {j.Game.Plugin.Cum.PulseSounds - cumSounds} more from the cum)",
            j.Game.Deformer.WatchedPulses - gushes == Entwine.Deform.Climax.Pulses && j.Game.Plugin.Cum.PulseSounds == cumSounds);
        e.Check($"and hears the two moan through it, though that switch is off ({j.Game.Deformer.WatchedMoans - moaned} moans)", j.Game.Deformer.WatchedMoans - moaned >= 3);
        foreach (var one in new[] { a, m })
            one.With(() => one.Game.Command("intimate off"));
        a.Stop();
        CleanUp(e);
        yield return new Wait(() => j.Home && a.Home && m.Home && j.Game.Deformer.RoundsWatched == 0, 12.0);
        e.Check("over, all three are as the game has them, and nobody is kept out of anybody", e.Came && j.Of(a).Member.Runtime.KeepOut == null);
    }
}
