using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Deform;
using Entwine.Sound;

namespace Entwine.Tests;

/// <summary> A whole round as it is heard: the voice, and how much sounds at once. All through the plugin's own engine (<see cref="SoundStage"/>). </summary>
internal static partial class SoundPackTests
{
    private static List<SoundStage.Heard> Moans(SoundStage of, float from, float to, string who = "") => of.Sounds.Where(sound => sound.Voice && sound.At >= from && sound.At < to && sound.Pool.Contains(who, StringComparison.Ordinal)).ToList();

    private static float Share(SoundStage of, float from, float to) => Moans(of, from, to).Sum(moan => moan.Lasts) / (to - from);

    /// <summary> How far each moan is from a thrust as both reach the ear and the eye, in milliseconds: the middle one and the worst but one in ten. </summary>
    private static (float Middle, float Worst) Off(SoundStage of, float from, float to, string what = "voice.")
    {
        var off = of.Sounds.Where(sound => sound.Pool.StartsWith(what, StringComparison.Ordinal) && sound.At >= from && sound.At < to)
            .Select(sound => 1000f * of.Lands.Select(land => MathF.Abs(sound.At + SoundStage.CardLate - land)).DefaultIfEmpty(9f).Min()).Order().ToList();
        return off.Count == 0 ? (9999f, 9999f) : (off[off.Count / 2], off[off.Count * 9 / 10]);
    }

    /// <summary> By the thrusts: how many of them have a moan that begins as they are heard, how many moans came besides, how far off the first ones are in ms, and how many still sound as the next thrust lands. </summary>
    private static (float With, float More, float Worst, int Into) Each(SoundStage of, float from, float to)
    {
        var (lands, moans) = (of.Lands.Where(land => land >= from && land < to).ToList(), Moans(of, from - 0.3f, to + 1f));
        var (with, more, worst, into) = (0, 0, 0f, 0);
        for (var k = 0; k + 1 < lands.Count; k++)
        {
            var its = moans.Where(moan => moan.At + SoundStage.CardLate >= lands[k] - 0.09f && moan.At + SoundStage.CardLate < lands[k + 1] - 0.09f).ToList();
            if (its.Count == 0)
                continue;
            with++;
            more += its.Count - 1;
            worst = MathF.Max(worst, 1000f * MathF.Abs(its[0].At + SoundStage.CardLate - lands[k]));
            into += its[^1].At + its[^1].Lasts > lands[k + 1] - SoundStage.CardLate + 0.09f ? 1 : 0;
        }

        return (with / (float)Math.Max(lands.Count - 1, 1), more / (float)Math.Max(lands.Count - 1, 1), worst, into);
    }

    private static void TheMix(T t)
    {
        // Each thrust has one moan as it lands, over before the next; a second one now and then, where there is time.
        foreach (var voice in new[] { "warm", "husky", "bright", "gentle" })
        {
            foreach (var hertz in new[] { 0.4f, 0.8f, 1.3f, 2f })
            {
                var (with, more, worst, into) = Each(SoundStage.Play(SoundStage.Strokes(_ => hertz), 60f, voice, "rough", VoiceWays.Usual, late: true), 14f, 60f);
                t.Check(FormattableString.Invariant($"{voice}, {hertz:F1} thrusts a second: {with * 100f:F0} % have their moan, {worst:F0} ms off at the most, {more * 100f:F0} % a second one, {into} go on into the next"),
                    with > 0.97f && worst < 75f && more <= 0.3f && into == 0);
            }
        }

        // The second one is not always one of the same few; and gone over from its vibe to the thrusts it does not rest first.
        foreach (var hertz in new[] { 0.9f, 1.4f, 1.7f })
        {
            var round = SoundStage.Play(SoundStage.Strokes(_ => hertz), 200f, "husky", "rough", new VoiceWays(1f, 0.5f, false));
            var moans = Moans(round, 5f, 200f);
            var seconds = moans.Skip(1).Zip(moans, (next, moan) => (next, Since: next.At - moan.At)).Where(two => two.Since < 0.6f / hertz).Select(two => (two.next.Pool, two.next.Card)).ToList();
            var same = seconds.Count == 0 ? 0 : seconds.GroupBy(card => card).Max(those => those.Count());
            t.Check(FormattableString.Invariant($"{hertz:F1} thrusts a second with How much all the way up: {seconds.Count} second ones of {seconds.Distinct().Count()} recordings, one of them {same} times"), seconds.Count < 12 || seconds.Distinct().Count() >= 7 && same < 0.34f * seconds.Count);
        }

        // From the very first one on: after the gasp at going in it does not rest.
        var early = Each(SoundStage.Play(SoundStage.Strokes(_ => 1.3f), 20f, "husky", "rough", VoiceWays.Usual, late: true), 2.6f, 14f);
        t.Check(FormattableString.Invariant($"also right after it went in: {early.With * 100f:F0} % of the first thrusts have their moan"), early.With > 0.9f);

        // Where it slips out with every stroke there is one gasp, not one every few seconds, and each thrust has its moan all the same.
        foreach (var gap in new[] { 0.9f, 1.4f, 2f })
        {
            var slipping = SoundStage.Play(SoundStage.Pattern([(gap, 0.06f, 1f)], slips: true), 60f, "warm", "rough", VoiceWays.Usual);
            var with = slipping.Lands.Count(land => land is > 3f and < 58f && slipping.Sounds.Exists(sound => sound.Voice && sound.At - land is > -0.25f and < 0.1f));
            var all = slipping.Lands.Count(land => land is > 3f and < 58f);
            t.Check(FormattableString.Invariant($"it slips out with every stroke of {gap:F1} s: {with} of {all} thrusts have their moan"), with >= 0.95f * all);
        }

        // In a mouth it is muffled from the first to the last, each thrust has its moan there too, and it is not always the same few.
        var mouthful = SoundStage.Play(SoundStage.Pattern([(0.8f, 0.08f, 1f)], mouth: true), 60f, "husky", "rough", VoiceWays.Usual);
        var muffled = Moans(mouthful, 0f, 60f);
        t.Check($"in a mouth all {muffled.Count} moans for {mouthful.Lands.Count} thrusts are muffled, of {muffled.Select(moan => (moan.Pool, moan.Card)).Distinct().Count()} recordings",
            muffled.All(moan => moan.Muffled) && muffled.Count >= 0.95f * mouthful.Lands.Count && muffled.Select(moan => (moan.Pool, moan.Card)).Distinct().Count() > 20);

        // In the middle of "How much" each one; less leaves some out evenly, more adds second ones.
        var some = new[] { 0f, 0.25f, 0.5f, 1f }.Select(much => Each(SoundStage.Play(SoundStage.Strokes(_ => 1.1f), 90f, "warm", "rough", new VoiceWays(much, 0.5f, false), late: true), 14f, 90f)).ToList();
        t.Check(FormattableString.Invariant($"How much: {string.Join(", ", some.Select(one => $"{one.With * 100f:F0} % and {one.More * 100f:F0} %"))} of the thrusts have a moan and a second one"),
            some[0].With is > 0.05f and < 0.2f && some[1].With is > 0.45f and < 0.55f && some[2].With > 0.97f && some[3].With > 0.97f && some[3].More > some[2].More + 0.1f && some[1].More < 0.02f);

        // By the thrusts: quicker ones are more, and wilder; and each falls on one, as it is seen.
        var paces = new[] { 0.6f, 1f, 1.5f, 2.2f, 3f }.AsParallel().AsOrdered().Select(hertz => (Hertz: hertz, Of: SoundStage.Play(SoundStage.Strokes(_ => hertz), 64f, "warm", "rough", VoiceWays.Usual, late: true))).ToList();
        string Line(Func<SoundStage, string> tell) => string.Join(", ", paces.Select(pace => tell(pace.Of)));
        var heats = paces.ConvertAll(pace => Moans(pace.Of, 14f, 64f).Average(moan => moan.Heat));
        t.Check(FormattableString.Invariant($"by the thrusts it is wilder the quicker they come ({string.Join(", ", heats.Select(heat => $"{heat:F2}"))} at 0.6 to 3 a second)"), heats.Zip(heats.Skip(1)).All(two => two.Second > two.First));
        foreach (var (hertz, of) in paces)
        {
            var hits = Off(of, 14f, 64f, "thrust.");
            t.Check(FormattableString.Invariant($"{hertz:F1} thrusts a second: each hit is heard as it lands, {hits.Middle:F0} ms off ({hits.Worst:F0} at the worst)"), hits.Worst < 60f);
        }

        t.Check($"calm, full and wild are each one performance, and a pace does not wander between them ({Line(of => string.Join("/", Moans(of, 20f, 64f).GroupBy(moan => moan.Pool.Split('.')[^1]).Select(part => part.Key)))})",
            paces.All(pace => Moans(pace.Of, 20f, 64f).Select(moan => moan.Pool).Distinct().Count() <= 2));

        // What it says follows the order it was performed in, and comes back only after a good deal of the rest.
        foreach (var voice in Voices.All)
        {
            var of = SoundStage.Play(SoundStage.Strokes(_ => 2f), 90f, voice.Id, "gentle", VoiceWays.Usual);
            var moans = Moans(of, 10f, 90f);
            var goes = moans.Skip(1).Zip(moans, (next, moan) => (next, moan)).Where(two => two.next.GoesOn && two.next.Pool == two.moan.Pool).ToList();
            var count = SoundStage.Pack[moans[0].Pool].Length;
            var again = moans.Select((moan, i) => moans.Take(i).Reverse().TakeWhile(before => (before.Pool, before.Card) != (moan.Pool, moan.Card)).Count() is var since && since < i ? since : 99).Min();
            // Left out between two are only those that would not be over by the next thrust.
            bool Follows(SoundStage.Heard moan, SoundStage.Heard next)
            {
                var all = SoundStage.Pack[next.Pool];
                for (var card = (moan.Card + 1) % all.Length; card != next.Card; card = (card + 1) % all.Length)
                {
                    if (MoanPick.Lasts(all[card], next.Rate) < 0.47f)
                        return false;
                }

                return true;
            }

            t.Check($"{voice.Id}: a run goes on as it was performed ({goes.Count(two => Follows(two.moan, two.next))} of {goes.Count}), nothing is heard again within {again} others, and one voice never talks over itself",
                goes.Count > 20 && goes.All(two => Follows(two.moan, two.next)) && again >= 6 && moans.Skip(1).Zip(moans, (next, moan) => next.At - moan.At - moan.Lasts).Min() > -0.06f);
        }

        // The sliders: each does what it says, by the thrusts and by its vibe.
        foreach (var vibe in new[] { false, true })
        {
            var much = new[] { 0f, 0.5f, 1f }.Select(one => Share(SoundStage.Play(SoundStage.Strokes(_ => 1.8f), 94f, "bright", "rough", new VoiceWays(one, 0.5f, vibe)), 14f, 94f)).ToList();
            var intense = new[] { 0f, 0.5f, 1f }.Select(one => Moans(SoundStage.Play(SoundStage.Strokes(_ => 1.8f), 64f, "bright", "rough", new VoiceWays(0.5f, one, vibe)), 14f, 64f)).ToList();
            t.Check(FormattableString.Invariant($"{(vibe ? "by its vibe" : "by the thrusts")}: How much goes from {much[0] * 100f:F0} over {much[1] * 100f:F0} to {much[2] * 100f:F0} % of the time, How intense from {string.Join(" over ", intense.Select(moans => moans.GroupBy(moan => moan.Pool.Split('.')[^1]).MaxBy(part => part.Count())!.Key))}"),
                much[0] < 0.25f && much[1] > 1.5f * much[0] && (vibe ? much[2] > 1.3f * much[1] : much[2] > 0.9f * much[1]) && much[2] > 0.45f && intense[0].Average(moan => moan.Heat) < 0.3f && intense[2].Average(moan => moan.Heat) > 0.75f);
        }

        var (slow, quick) = (SoundStage.Play(SoundStage.Strokes(_ => 0.7f), 64f, "bold", "rough", new VoiceWays(0.5f, 0.4f, true)), SoundStage.Play(SoundStage.Strokes(_ => 2.6f), 64f, "bold", "rough", new VoiceWays(0.5f, 0.4f, true)));
        t.Check(FormattableString.Invariant($"by its vibe the pace changes nothing in its mood ({Moans(slow, 14f, 64f).Average(moan => moan.Heat):F2} and {Moans(quick, 14f, 64f).Average(moan => moan.Heat):F2})"), MathF.Abs(Moans(slow, 14f, 64f).Average(moan => moan.Heat) - Moans(quick, 14f, 64f).Average(moan => moan.Heat)) < 0.02f);

        // It gets faster, and slower again.
        var changes = SoundStage.Play(SoundStage.Strokes(at => at is > 30f and < 60f ? 2.6f : 0.7f), 95f, "husky", "rough", VoiceWays.Usual, late: true);
        float Heat(float from, float to) => Moans(changes, from, to).Select(moan => moan.Heat).DefaultIfEmpty(0f).Average();
        t.Check(FormattableString.Invariant($"it gets faster and slower again: {Heat(12f, 30f):F2}, {Heat(38f, 60f):F2}, {Heat(72f, 95f):F2}"), Heat(38f, 60f) > Heat(12f, 30f) + 0.25f && Heat(72f, 95f) < Heat(38f, 60f) - 0.25f);

        // Skins that do not meet do not slap; and a mood shows in the voice.
        var apart = SoundStage.Play(SoundStage.Strokes(_ => 1.5f, near: 0f), 40f, "warm", "rough", VoiceWays.Usual);
        t.Check($"where the skins do not meet there is no slap ({apart.Sounds.Count(sound => sound.Hit)}), only what slides ({apart.Sounds.Count(sound => sound.Pool.StartsWith("slide", StringComparison.Ordinal))}), and the voice as ever ({Moans(apart, 0f, 40f).Count})",
            !apart.Sounds.Exists(sound => sound.Hit || sound.Pool == SoundRecipes.Low) && apart.Sounds.Exists(sound => sound.Pool.StartsWith("slide", StringComparison.Ordinal)) && Moans(apart, 0f, 40f).Count > 4);
        t.Check("moods: a smile is tender, a clenched face is a lot, and nothing is nothing", FaceMood.Of("hazysmile") < 0f && FaceMood.Of("clench") > 0f && FaceMood.Of("wrysmile_cl") == 0f && FaceMood.Of(string.Empty) == 0f && FaceMood.Of("no such face") == 0f);

        // A climax, and what is left of it; one that lies outside; strokes that slip out each time.
        foreach (var vibe in new[] { false, true })
        {
            var round = SoundStage.Play(SoundStage.Strokes(_ => 1.8f), 70f, "warm", "rough", new VoiceWays(0.5f, 0.5f, vibe), pressed: 30f);
            var (until, over) = (round.ClimaxAt, round.ClimaxAt + Climax.ClimaxFor - 0.03f);
            var (peaks, his, after) = (Moans(round, until, over, "warm"), Moans(round, 0f, 70f, "rough"), Moans(round, over, over + MoanBeat.SighsFor, "warm"));
            t.Check($"{(vibe ? "by its vibe" : "by the thrusts")}: a climax is the one who takes ({peaks.Count} moans), the one who gives once as it begins ({his.Count}), then a few sighs ({after.Count}) and quiet; nothing of the build-up runs into it",
                peaks.Count >= 3 && peaks.All(moan => moan.Pool.EndsWith(".peak", StringComparison.Ordinal)) && his.Count == 1 && after.Count is >= 1 and <= 6 && after.All(moan => moan.Pool.EndsWith(".after", StringComparison.Ordinal))
                && Moans(round, 0f, until).All(moan => moan.At + moan.Lasts < until + PulseCues.IntoClimax[0] + 0.05f));
        }

        var strokes = SoundStage.Strokes(_ => 2.2f);
        var outside = SoundStage.Play(at => at < 30f ? strokes(at) : new SoundStage.Now(null, 0f, KeptOut: true), 60f, "bright", "rough", new VoiceWays(0.9f, 0.5f, true));
        t.Check($"outside there is no reason to moan, whatever its vibe ({Moans(outside, 2f, 30f).Count} while it was in, {Moans(outside, 30.1f, 60f).Count} after)", Moans(outside, 2f, 30f).Count > 10 && Moans(outside, 30.1f, 60f).Count == 0);
        var deep = SoundStage.Strokes(_ => 1.3f, 0.06f);
        var slips = SoundStage.Play(at => deep(at) is { Depth: > 0.03f } inside ? inside : deep(at) with { Depth = null }, 60f, "warm", "rough", VoiceWays.Usual);
        t.Check($"where it slips out with every stroke the sound of going in is not heard each time ({slips.Sounds.Count(sound => sound.Pool == SoundRecipes.Enter)} for {slips.Lands.Count} strokes), and the voice goes on ({Moans(slips, 10f, 60f).Count})",
            slips.Sounds.Count(sound => sound.Pool == SoundRecipes.Enter) < 0.35f * slips.Lands.Count && Moans(slips, 10f, 60f).Count > 8);

        // How much sounds at once, of all there is.
        var busy = paces[3].Of;
        var most = Enumerable.Range(1400, 5000).Max(k => busy.Sounds.Count(sound => (int)MathF.Round((k * 0.01f - sound.At) * 100f) is >= 0 and var i && i < sound.Level.Length && sound.Level[i] > 0.008f));
        t.Check($"at a quick pace never more than {most} sounds are heard at once", most <= 4);

        Uneven(t);
        Foretold(t);
        Reasons(t);
        TheLanes(t);
    }

    /// <summary> Each thrust is heard, and nothing where there is none: also where it slips out, rests in each round of the animation, or goes now deep and now not. </summary>
    private static void Foretold(T t)
    {
        static (float, float, float)[] Same(int count, float gap, float rest = 0f)
            => [.. Enumerable.Repeat((gap, 0.05f, 1f), count), .. rest > 0f ? new[] { (rest, 0.05f, 1f) } : []];
        foreach (var mouth in new[] { false, true })
        {
            foreach (var gap in new[] { 0.5f, 0.7f, 1f, 1.4f })
            {
                var (silent, stray, all) = SoundStage.Play(SoundStage.Pattern(Same(1, gap), slips: true, mouth), 40f, "warm", "rough", VoiceWays.Usual).Missed();
                t.Check($"it slips out with every stroke of {gap:F1} s{(mouth ? " in a mouth" : "")}: {silent} of {all} thrusts are not heard, {stray} hits without one", silent <= 1 && stray == 0);
            }
        }

        foreach (var (count, gap, rest) in new[] { (5, 0.45f, 1.8f), (10, 0.45f, 1.8f), (5, 0.6f, 1.5f), (8, 0.45f, 1.2f), (10, 0.5f, 1f) })
        {
            var (silent, stray, all) = SoundStage.Play(SoundStage.Pattern(Same(count, gap, rest)), 60f, "warm", "rough", VoiceWays.Usual).Missed();
            t.Check($"{count} strokes of {gap:F2} s and a rest of {rest:F1}: {silent} of {all} thrusts are not heard, {stray} hits without one", silent <= 1 && stray <= 1);
        }

        // It stops, as for the last thrust, and begins again.
        var strokes = SoundStage.Pattern(Same(1, 0.5f));
        var stops = SoundStage.Play(at => at is > 12f and < 20f ? new SoundStage.Now(0.12f, 0f) : strokes(at), 30f, "warm", "rough", VoiceWays.Usual);
        t.Check($"held still deep in there is no hit ({stops.Sounds.Count(sound => sound.Hit && sound.At is > 12.1f and < 19.8f)}), and after it each thrust is heard again ({stops.Missed()})",
            !stops.Sounds.Exists(sound => sound.Hit && sound.At is > 12.1f and < 19.8f) && stops.Missed() is { Silent: <= 1, Stray: 0 });

        // Now deep with skins that meet, now shallow: the slap is that of the deep one.
        var turns = SoundStage.Play(SoundStage.Pattern([(0.6f, 0.05f, 1f), (0.6f, 0.05f, 0f)]), 40f, "warm", "rough", VoiceWays.Usual);
        var (deep, shallow) = (turns.Lands.Where((_, k) => k % 2 == 1).ToList(), turns.Lands.Where((_, k) => k % 2 == 0).ToList());
        int At(List<float> lands) => lands.Count(land => land > 8f && turns.Sounds.Exists(sound => sound.Hit && sound.At - land is > -0.2f and < 0.03f));
        var (one, other) = (At(deep), At(shallow));
        t.Check($"now deep, now not: the slaps are with one kind of them ({one} and {other})", Math.Min(one, other) == 0 && Math.Max(one, other) > 20);

        // The pace goes down, or a quick part is followed by a slow one: a thrust on its way in is not heard twice.
        foreach (var (quick, easy, each) in new[] { (0.7f, 1.05f, 20), (0.7f, 1.4f, 20), (0.5f, 1.25f, 20), (0.45f, 0.9f, 8) })
        {
            var (silent, stray, all) = SoundStage.Play(SoundStage.Pattern([.. Same(each, quick), .. Same(each, easy)]), 70f, "warm", "rough", VoiceWays.Usual).Missed();
            t.Check($"{each} strokes of {quick:F2} s, then {each} of {easy:F2}: {silent} of {all} thrusts are not heard, {stray} hits without one", silent <= 1 && stray <= 1);
        }

        // A few with skins that meet and a few without: a slap with each of the first, none with the others.
        foreach (var each in new[] { 4, 8 })
        {
            var parts = SoundStage.Play(SoundStage.Pattern([.. Same(each, 0.5f), .. Enumerable.Repeat((0.5f, 0.05f, 0f), each)]), 60f, "warm", "rough", VoiceWays.Usual);
            bool Slaps(float land) => parts.Sounds.Exists(sound => sound.Hit && sound.At - land is > -0.2f and < 0.03f);
            var (wrong, missing) = (0, 0);
            for (var k = 0; k < parts.Lands.Count; k++)
            {
                var meets = k % (2 * each) < each;
                wrong += !meets && Slaps(parts.Lands[k]) ? 1 : 0;
                missing += meets && !Slaps(parts.Lands[k]) ? 1 : 0;
            }

            t.Check($"{each} with skins that meet and {each} without, in turn: {wrong} wrong slaps and {missing} missing ones in {parts.Lands.Count}", wrong <= 2 && missing <= 2);
        }

        // One long thrust and two short ones: all of them are told ahead.
        var uneven = SoundStage.Play(SoundStage.Pattern([(0.6f, 0.02f, 1f), (0.6f, 0.02f, 1f), (0.6f, 0.10f, 1f)]), 40f, "warm", "rough", VoiceWays.Usual);
        var late = uneven.Lands.Count(land => land > 10f && land < 39f && !uneven.Sounds.Exists(sound => sound.Hit && sound.At - land is > -0.2f and < -0.08f));
        t.Check($"a short thrust after a long one is heard on time as well ({late} late of {uneven.Lands.Count})", late <= 1);

        // Slaps, then a quick one where the skins do not meet: what slides is still heard.
        var same = new SoundDirector();
        SoundStage.Play(SoundStage.Pattern(Same(1, 0.9f)), 8f, "warm", "rough", VoiceWays.Usual, with: same);
        for (var k = 0; k < 600; k++)
            same.Rest(0.01f);
        var apart = SoundStage.Play(SoundStage.Pattern([(0.45f, 0.05f, 0f)]), 30f, "warm", "rough", VoiceWays.Usual, with: same);
        t.Check($"skins that do not meet slide, also after a round of slaps ({apart.Sounds.Count(sound => sound.Pool.StartsWith("slide", StringComparison.Ordinal))}), and the next round has its sound of going in ({apart.Sounds.Count(sound => sound.Pool == SoundRecipes.Enter)})",
            apart.Sounds.Count(sound => sound.Pool.StartsWith("slide", StringComparison.Ordinal)) > 15 && apart.Sounds.Exists(sound => sound.Pool == SoundRecipes.Enter));

        // A mouth: deep is deep also where the stroke is foretold; and it comes out now and then with a pop.
        var full = SoundStage.Play(SoundStage.Pattern([(0.5f, 0.08f, 1f)], mouth: true), 40f, "warm", "rough", VoiceWays.Usual);
        t.Check($"in a mouth a deep stroke sounds deep ({full.Sounds.Count(sound => sound.Pool == SoundRecipes.MouthDeep)} for {full.Lands.Count})", full.Sounds.Count(sound => sound.Pool == SoundRecipes.MouthDeep) > 0.8f * full.Lands.Count);
        var slow = SoundStage.Play(SoundStage.Pattern([(2.2f, 0.09f, 1f)], slips: true, mouth: true), 60f, "warm", "rough", VoiceWays.Usual);
        t.Check($"a slow one that comes out is heard going in and out again and again ({slow.Sounds.Count(sound => sound.Pool is SoundRecipes.MouthIn or SoundRecipes.MouthOut)})", slow.Sounds.Count(sound => sound.Pool is SoundRecipes.MouthIn or SoundRecipes.MouthOut) is >= 10 and <= 20);
    }

    /// <summary> Nobody moans without a reason, by their vibe neither; and with one they do, however slow it is. </summary>
    private static void Reasons(T t)
    {
        var vibe = new VoiceWays(0.9f, 0.5f, true);
        var strokes = SoundStage.Strokes(_ => 1.6f);
        var outside = SoundStage.Play(at => at is > 10f and < 30f ? strokes(at) : new SoundStage.Now(null, 0f, KeptOut: true), 60f, "bright", "rough", VoiceWays.Usual, his: vibe);
        t.Check($"the one who gives does not go on by himself, whatever his vibe ({Moans(outside, 0f, 60f).Count(moan => Voices.IdOf(moan.Pool) == "rough")})", !Moans(outside, 0f, 60f).Exists(moan => Voices.IdOf(moan.Pool) == "rough"));

        foreach (var busy in new[] { false, true })
        {
            var (alone, said) = (new RoundMoans(5), 0);
            (alone.Takes.Own, alone.Takes.Ways) = (true, vibe);
            for (var k = 0; k < 6000; k++)
            {
                var now = new RoundNow(new IntimateTimes(IntimatePhase.Flow, false, k * 0.01f, 0f, 0f, 0f), false, false) { Alone = true, Busy = busy };
                alone.Begin(now, 0.01f);
                if (alone.StepTakes(0f, now, 0.01f) is not > 0f)
                    continue;
                said++;
                alone.Takes.Played(0.6f);
            }

            t.Check($"alone by its vibe{(busy ? " with a hand at it" : ", nothing at it")}: {said} moans a minute", busy ? said > 20 : said == 0);
        }

        // A hand that goes up and down has one moan for each time down, slow or quick.
        foreach (var hertz in new[] { 0.5f, 1.2f, 2.5f })
        {
            var (hand, alone, slides, said) = (new SoundDirector(), new RoundMoans(5), new List<SoundLayer>(), 0);
            alone.Takes.Own = true;
            for (var k = 0; k < 3000; k++)
            {
                slides.Clear();
                var hard = hand.Rub(0.07f + 0.04f * MathF.Sin(2f * MathF.PI * hertz * k * 0.01f), 0.01f, slides, alone: true);
                var now = new RoundNow(new IntimateTimes(IntimatePhase.Flow, false, k * 0.01f, 0f, 0f, 0f), false, false) { Alone = true, Busy = true };
                alone.Begin(now, 0.01f);
                if (alone.StepTakes(hard, now, 0.01f) is not > 0f)
                    continue;
                said++;
                alone.Takes.Played(0.2f);
            }

            t.Check(FormattableString.Invariant($"alone with a hand, {hertz:F1} times a second up and down: {said} moans in half a minute"), said >= 0.9f * 29f * hertz && said <= 1.3f * 30f * hertz);
        }

        // With fingers alone nothing lands, and it speaks all the same, by the thrusts too; not while they rest.
        foreach (var fingers in new[] { true, false })
        {
            var (alone, said) = (new RoundMoans(5), 0);
            alone.Takes.Own = true;
            for (var k = 0; k < 6000; k++)
            {
                var now = new RoundNow(new IntimateTimes(IntimatePhase.Flow, false, k * 0.01f, 0f, 0f, 0f), false, false) { Alone = true, Busy = fingers, Fingers = fingers };
                alone.Begin(now, 0.01f);
                if (alone.StepTakes(0f, now, 0.01f) is not > 0f)
                    continue;
                said++;
                alone.Takes.Played(0.6f);
            }

            t.Check($"alone with fingers{(fingers ? string.Empty : " that rest")}: {said} moans a minute", fingers ? said is > 10 and < 60 : said == 0);
        }

        // Inside one who has no voice, the one who gives sighs after the climax.
        var mute = new RoundMoans(5);
        (mute.Takes.Own, mute.Gives.Own) = (true, true);
        var (round, pulses, sighs, beats) = (new IntimateFlow(), new PulseCues(), 0, new PulseCue[8]);
        round.Press(IntimateButton.Climax, 1_000_000L);
        for (var k = 0; k < 3000; k++)
        {
            var times = round.Times(1_000_000L + k * 10_000L);
            var now = new RoundNow(times, pulses.Step(times, beats) > 0, false) { Filled = true };
            mute.Begin(now, 0.01f);
            if (mute.StepTakes(0f, now, 0.01f) > 0f)
                mute.Takes.Played(0f);
            if (mute.StepGives(0f, now, 0.01f) is not > 0f)
                continue;
            mute.Gives.Played(0.6f);
            sighs += times.Phase == IntimatePhase.After ? 1 : 0;
        }

        t.Check($"after a climax inside one without a voice, the one who gives sighs ({sighs})", sighs >= 1);

        foreach (var gap in new[] { 3.2f, 3.6f, 4.5f })
        {
            var of = SoundStage.Play(SoundStage.Pattern([(gap, 0.05f, 1f)]), 120f, "warm", "rough", VoiceWays.Usual);
            t.Check($"a stroke every {gap:F1} s still has a voice to it ({Moans(of, 30f, 120f).Count} moans in a minute and a half)", Moans(of, 30f, 120f).Count > 5);
        }

        // After a climax somebody always sighs, and soon.
        foreach (var much in new[] { 0f, 0.25f, 0.5f })
        {
            var (none, late) = (0, new List<float>());
            for (var seed = 1u; seed <= 60u; seed++)
            {
                var (beat, flow, cues, stroke, over) = (new MoanBeat(seed * 77) { Own = true, Ways = new VoiceWays(much, 0.5f, false) }, new IntimateFlow(), new PulseCues(), 0f, 0f);
                var (first, ended) = (0f, 0f);
                Span<PulseCue> due = stackalloc PulseCue[8];
                for (var k = 0; k < 6000 && first == 0f; k++)
                {
                    var at = k * 0.01f;
                    if (k == 2000)
                        flow.Press(IntimateButton.Climax, 1_000_000L + (long)(at * 1e6));
                    var times = flow.Times(1_000_000L + (long)(at * 1e6));
                    stroke += 0.01f;
                    var lands = stroke >= 0.55f && times.Phase is IntimatePhase.Flow or IntimatePhase.Build;
                    if (lands)
                        stroke = 0f;
                    if (ended == 0f && times.Phase == IntimatePhase.After)
                        ended = at;
                    if (beat.Step(lands ? 1f : 0f, cues.Step(times, due) > 0, 0.01f, times) is not > 0f)
                        continue;
                    if (times.Phase == IntimatePhase.After)
                        first = at;
                    beat.Played(0.7f);
                    over = at + 0.7f;
                }

                if (first == 0f)
                    none++;
                else
                    late.Add(first - ended);
            }

            t.Check(FormattableString.Invariant($"How much at {much:F2}: {none} of 60 climaxes have no sigh after them, and it comes after {late.DefaultIfEmpty(99f).Average():F1} s"), none == 0 && late.Average() < 2.5f);
        }
    }

    /// <summary> Strokes as they come in the game: held for a while, one missed, a pause, few frames a second. </summary>
    private static void Uneven(T t)
    {
        foreach (var (what, skips) in new (string, Func<int, bool>)[] { ("evenly", _ => false), ("held for two after every four", n => n % 6 > 3), ("one in four missed", n => n % 4 == 3), ("with a pause now and then", n => n % 40 > 28) })
        {
            foreach (var fps in new[] { 20f, 60f, 144f })
            {
                var (beat, strokes, next, lands, told) = (new MoanBeat(5) { Own = true }, 0, 0f, new List<float>(), new List<float>());
                for (var k = 0; k < (int)(90f * fps); k++)
                {
                    var (at, landed) = (k / fps, false);
                    if (at >= next)
                    {
                        next += 0.45f;
                        landed = !skips(strokes++);
                    }

                    if (landed)
                        lands.Add(at);
                    if (beat.Step(landed ? 1f : 0f, false, 1f / fps) is not > 0f)
                        continue;
                    told.Add(at);
                    beat.Played(0.35f);
                }

                var stray = told.Count(at => at > 5f && lands.All(land => at - land is < -MoanBeat.Ahead - 0.06f or > 0.06f));
                t.Check($"strokes that come {what}, {fps:F0} frames a second: {told.Count} moans, {stray} with no thrust to them", told.Count > 20 && stray <= 0.12f * told.Count);
            }
        }

        foreach (var hertz in new[] { 4f, 6f, 7.5f })
        {
            var of = SoundStage.Play(SoundStage.Strokes(_ => hertz, 0.02f), 40f, "warm", "rough", VoiceWays.Usual);
            t.Check($"at {hertz:F1} strokes a second the voice is still there ({Moans(of, 10f, 40f).Count} in half a minute)", Moans(of, 10f, 40f).Count > 12);
        }

        var pace = new StrokePace();
        var early = 0;
        for (var k = 1; k < 1000; k++)
            early += pace.Step(k % 45 == 0, 0.01f, 0.17f) && k % 45 == 28 ? 1 : 0;
        t.Check($"strokes that come evenly are known 0.17 s before they land, once each ({early} of 22, {pace.Usual:F2} s apart)", early is >= 17 and <= 22 && MathF.Abs(pace.Usual - 0.45f) < 0.01f);
        foreach (var stays in new[] { 0f, 0.5f })
        {
            var push = new PushBeat();
            for (var k = 0; k < (int)((1f + 0.12f + stays) * 60f); k++)
                push.Step(k / 60f < 1f ? 0.02f : 0.02f + 0.09f * MathF.Min((k / 60f - 1f) / 0.12f, 1f), 1f / 60f);
            t.Check($"a thrust of 9 cm in 0.12 s that stays in for {stays:F1} s is a hard one", push.Land() > 0.9f);
        }

        var never = new MoanBeat(3) { Own = true };
        t.Check("nobody sighs after a climax they did not moan in", Enumerable.Range(0, 3000).Sum(k => never.Step(0f, false, 0.01f, new IntimateTimes(IntimatePhase.After, false, k * 0.01f, 4f, 0f, 0f))) == 0f);

        // With no voice for the one who takes, the one who gives is the one who was heard, and sighs.
        var mute = new RoundMoans(5);
        (mute.Takes.Own, mute.Gives.Own) = (true, true);
        var (pulses, sighs) = (new PulseCues(), 0);
        Span<PulseCue> beats = stackalloc PulseCue[8];
        for (var k = 0; k < 1400; k++)
        {
            var so = k * 0.01f < Climax.ClimaxFor ? new IntimateTimes(IntimatePhase.Climax, false, k * 0.01f, Climax.ClimaxFor, 0f, 0f) : new IntimateTimes(IntimatePhase.After, false, k * 0.01f - Climax.ClimaxFor, 4f, 0f, 0f);
            var now = new RoundNow(so, pulses.Step(so, beats) > 0, false) { KeptOut = true, Comes = so.Phase == IntimatePhase.Climax };
            mute.Begin(now, 0.01f);
            if (mute.StepTakes(0f, now, 0.01f) > 0f)
                mute.Takes.Played(0f);
            if (mute.StepGives(0f, now, 0.01f) > 0f)
            {
                mute.Gives.Played(0.8f);
                sighs += so.Phase == IntimatePhase.After ? 1 : 0;
            }
        }

        t.Check($"where the one who takes has no voice, the one who gives sighs after a climax out there ({sighs})", sighs >= 1);
        var due = new MoanBeat(9) { Own = true };
        var over = 0;
        for (var k = 0; k < 20_000; k++)
        {
            var loud = due.Step(k % 70 == 0 ? 1f : 0f, false, 0.01f);
            if (k % 210 == 3 && !due.Speaks)
                due.Hold(0.7f);
            else if (loud > 0f && due.Speaks)
                over++;
            else if (loud > 0f)
                due.Played(0.5f);
        }

        t.Check($"nothing is said over a gag ({over})", over == 0);
    }

    private static void TheLanes(T t)
    {
        var (lanes, round, other) = (new SoundLanes(), new object(), new object());
        SoundVoice Long() => new(new float[SoundVoice.MixRate], 1f, 1f, 1f, channels: 1);
        var (hit, low, elsewhere, slap, buffer) = (Long(), Long(), Long(), Long(), new float[9600]);
        lanes.Begin(round, SoundLane.Hit, hit);
        lanes.Begin(round, SoundLane.Weight, low);
        lanes.Begin(other, SoundLane.Hit, elsewhere);
        lanes.Begin(round, SoundLane.None, slap);
        foreach (var sound in new[] { hit, low, elsewhere, slap })
            sound.Read(buffer, 0, 960);
        lanes.Begin(round, SoundLane.Hit, Long());
        foreach (var sound in new[] { hit, low, elsewhere, slap })
            sound.Read(buffer, 0, 9600);
        t.Check("lanes: the next hit takes the last one and its thump away, softly; not that of another round, nor a slap", hit.Done && low.Done && !elsewhere.Done && !slap.Done);
    }
}
