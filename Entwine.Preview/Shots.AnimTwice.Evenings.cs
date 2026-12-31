using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Every line of what two are promised who play an animation together, between two whole plugins (see Shots.AnimTwice.cs): what is asked, what comes of it, that both screens show the same, and
/// every way it is over. </summary>
internal static partial class Shots
{
    /// <summary> Two who hold hands and rock to and fro together, for six seconds, with tails that wag and skirts that swing. </summary>
    private const string AnimHands = "Holding Hands";

    /// <summary> So near the two screens are to be in time, in seconds; and the hips and hands of the two, in metres, once both have come there. </summary>
    private const double SameMoment = 0.05;
    private const float SamePlace = 0.01f;

    /// <summary> Part of "animtwice": returns how many checks failed. </summary>
    public static int RunAnimTwice(string fontFolder)
    {
        (fonts, animPassed, animFailed) = (fontFolder, 0, 0);
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        var root = Path.Combine(Path.GetTempPath(), $"entwine-animtwice-{Environment.ProcessId}");
        try
        {
            MadeUpMods(Path.Combine(root, "mods"));
            MadeUpMod(Path.Combine(root, "mods"), AnimHands, "Gsit 1 2", ("j_pose01", HandsPap(-0.46f, 0f)), ("j_pose02", HandsPap(0.46f, 180f)));
            MadeUpMod(Path.Combine(root, "mods"), AnimStep, "Gsit 1 2", ("j_pose01", AnimPap(new Vector3(0f, 0f, -0.55f), 0f, 1.5f, 0.03f)), ("j_pose02", AnimPap(new Vector3(0f, 0f, 0.55f), 180f, 1.5f, 0f)));
            var (taller, alike) = (new AsWithACompanion(root, AnimHands, 1.08f), new AsWithACompanion(root, AnimHands, 1f));
            var evenings = new List<Evening>
            {
                new("an evening, 30 and 400 ms away", root, [30, 400], [60, 30], e => AllEvening(e, taller), 1.08f),
                new("400 and 30 ms, 25 frames a second there", root, [400, 30], [25, 60], e => OneShows(e, alike)),
                new("both 400 ms away", root, [400, 400], [60, 60], NoAndLater),
                new("both at once", root, [120, 250], [60, 45], AtOnce),
                new("the game hangs", root, [80, 80], [60, 60], Hangs),
                new("for adults", root, [60, 200], [60, 30], ForAdults),
                new("adult content off", root, [60, 90], [60, 45], EachIsAsked),
                new("another one, and taken back", root, [60, 90], [60, 45], NextTakenBack),
                new("no word", root, [30, 30], [30, 30], NoWord),
                new("no answer", root, [150, 30], [30, 30], NoAnswer),
                new("a third one", root, [50, 150, 100], [60, 30, 30], AThird),
                new("the line is cut", root, [40, 90], [30, 30], Cut),
                new("she still walks", root, [60, 60], [60, 60], e => StillWalks(e, 1)),
                new("he still walks", root, [60, 60], [60, 60], e => StillWalks(e, 0)),
                new("a hop", root, [60, 60], [60, 60], Hops),
                new("two seconds there and back", root, [2000, 2000], [60, 30], SlowLine),
                new("the line is away while she is asked", root, [60, 60], [60, 60], AwayWhileAsked),
                new("the mailbox is away", root, [60, 60], [30, 30], NoMailbox),
                new("on two chairs", root, [60, 90], [60, 45], OnChairs),
                new("one for the user alone", AloneMods(root, "alone"), [40, 60], [60, 45], ForOneAlone),
                new("they see each other dance", AloneMods(root, "seen"), [60, 120], [60, 45], TheySeeIt),
                new("Entwine's own", AloneMods(root, "own"), [60, 90], [60, 45], EntwinesOwn),
                new("a third one watches the two", root, [60, 90, 120], [60, 45, 60], TheThirdSees),
                new("a third one, for adults", root, [60, 90, 60], [60, 45, 60], TheThirdAdult),
                new("a third one, pulled out", root, [60, 90, 60], [60, 45, 60], TheThirdPulledOut),
                new("a third one, and both shoot", root, [60, 90, 60], [60, 45, 60], e => BothShoot(e, false), 1f, (AnimBones(101, true), AnimBones(801, true, both: true))),
                new("a third one, and both shoot, her penis off", root, [60, 90, 60], [60, 45, 60], e => BothShoot(e, true), 1f, (AnimBones(101, true), AnimBones(801, true, both: true))),
                new("a third one, and Adjust", root, [60, 90, 60], [60, 45, 60], TheThirdAdjust),
                new("a third one, on emotes", root, [60, 90, 60], [60, 45, 60], TheThirdEmotes),
                new("what is never seen of a dance", AloneMods(root, "never"), [60, 90], [60, 45], NeverSeen),
                new("all of it", AloneMods(root, "mixed"), [60, 90], [60, 45], AllOfIt),
                new("his companion, and then her", AloneMods(root, "with"), [60, 90], [60, 45], WithTheCompanion),
                new("the colours", root, [60, 90], [60, 45], SameColours),
                new("set apart by hand", root, [60, 140], [60, 40], SetApart, 1.1f),
                new("set apart while his game hangs", root, [60, 60], [60, 60], SetApartEarly),
                new("set closer, adult content off", root, [60, 90], [60, 45], SetCloser),
            };
            evenings.AddRange(Endings(root));

            // "animtwice" with ENTWINE_EVENING set to a word: only those that have it in their name.
            if (Environment.GetEnvironmentVariable("ENTWINE_EVENING") is { Length: > 0 } only)
                evenings.RemoveAll(e => !e.Called.Contains(only, StringComparison.OrdinalIgnoreCase));
            GoOn(evenings);

            // After the others and not among them: they all go on at once and by the clock on the wall, and three more plugins at the same time are what "the game hangs" then sees as a hitch.
            const string Outside = "it stands still outside";
            if (Environment.GetEnvironmentVariable("ENTWINE_EVENING") is not { Length: > 0 } those || Outside.Contains(those, StringComparison.OrdinalIgnoreCase))
                GoOn([new(Outside, root, [60, 90, 60], [60, 45, 60], StandsOutside)]);

            // The same goes for those that begin without a question.
            var wanted = Environment.GetEnvironmentVariable("ENTWINE_EVENING") ?? string.Empty;
            GoOn([.. Starting(root).Where(e => e.Called.Contains(wanted, StringComparison.OrdinalIgnoreCase))]);
            if (Environment.GetEnvironmentVariable("ENTWINE_MODS") is "1" or "2")
                RealOnTwo(root, Environment.GetEnvironmentVariable("ENTWINE_MODS") == "2");
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }

        Console.WriteLine($"animations with a pair, two whole plugins with bodies: {animPassed} passed, {animFailed} failed");
        return animFailed;
    }

    /// <summary> Somebody who stands this far from the middle, turned so, with both arms straight ahead: the hands of two opposite each other lie in one another there. </summary>
    private static byte[] HandsPap(float at, float turn)
    {
        const float seconds = 6f;
        var body = AnimsClipFiles.Person(0, 101);
        var (hips, left, right, tail, skirt) = (body.IndexOf("n_hara"), body.IndexOf("j_ude_a_l"), body.IndexOf("j_ude_a_r"), body.IndexOf("n_sippo_a"), body.IndexOf("j_sk_f_a_l"));
        var recipe = AnimsClipFiles.Interleaved(Enumerable.Range(0, body.Names.Length).ToArray(), seconds, (bone, time) =>
        {
            var rest = body.Rest[bone];
            var place = new Vector3(rest.Translation.X, rest.Translation.Y, rest.Translation.Z);
            if (bone == tail || bone == skirt)
                return AnimsClipFiles.At(place, Quaternion.CreateFromAxisAngle(bone == tail ? Vector3.UnitY : Vector3.UnitX, (bone == tail ? 0.7f : 0.3f) * MathF.Sin(MathF.Tau * time / seconds) - 0.4f));
            return bone == hips ? AnimsClipFiles.At(new Vector3(0f, 1f, at + 0.1f * MathF.Sin(MathF.Tau * time / seconds)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn * MathF.PI / 180f))
                : bone == left || bone == right ? AnimsClipFiles.At(place, Quaternion.CreateFromAxisAngle(Vector3.UnitY, bone == left ? -MathF.PI / 2f : MathF.PI / 2f)) : rest;
        });
        return AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, recipe).Write(), 101, 0, ("cbem_x_2lp", 0, 0));
    }

    /// <summary> How far this screen has the two from how a companion and the user would have it, the worst while it is looked at: hips, hands, heads and feet, at the moment its own clock says. </summary>
    private static Func<float> Compared(Evening e, Computer on, AsWithACompanion with, Computer host)
    {
        var worst = 0f;
        on.Seen = () =>
        {
            if (on.Playing)
                worst = MathF.Max(worst, with.Off(AsWithACompanion.Of(on.Of(e.Aria), on.Of(e.Mira), host.At, host.Yaw), on.Layer.Clock));
        };
        return () =>
        {
            on.Seen = null;
            return worst;
        };
    }

    // ---- from the click to the end ----

    private static IEnumerable<Wait> AllEvening(Evening e, AsWithACompanion companion)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        e.Check($"each sees the other as one who can (\"{a.WhyNot(m)}\", \"{m.WhyNot(a)}\")", e.Came);
        var puts = e.Box.Puts;
        yield return Evening.For(1.0);
        e.Check($"nothing is written for that ({e.Box.Puts - puts} boxes)", e.Box.Puts == puts && e.Box.LivePuts == 0);

        a.Click(AnimHands, m);
        yield return e.Asked(m);
        e.Check($"one click, and she is asked: \"{m.Toast?.Message}\"; he sees \"{a.Words}\"", e.Came && m.Toast is { Title: "Play together", Message: $"Aria Vale wants to play {AnimHands} with you." } && a.Words == "Waiting for Mira");
        yield return Evening.For(0.6);
        e.Check($"before her yes nothing is on anybody, and what lies in the boxes is locked ({a.Lies(m, e.Box)} bytes)", !a.EverLaid && !m.EverLaid && a.Lies(m, e.Box) > 60 && a.Home && m.Home);

        m.Press("Accept");
        yield return e.BothPlay();
        e.Check($"both play it (\"{a.Words}\", \"{m.Words}\")", e.Came && a.Words == $"{AnimHands} with Mira Sol" && m.Words == $"{AnimHands} with Aria Vale");
        e.Watches = true;
        yield return Evening.For(1.0);
        var (here, there) = (Compared(e, a, companion, a), Compared(e, m, companion, a));
        yield return Evening.For(3.0);
        var (hers, his) = (there(), here());
        e.Check(FormattableString.Invariant($"from the first moment on both are at the same one ({e.Worst * 1000.0:F0} ms apart at the most, {e.Apart * 1000.0:F0} after four seconds)"), e.Worst < SameMoment);
        e.Check(FormattableString.Invariant($"both screens have the two as with a companion: hips, hands, heads and feet {his * 1000f:F1} and {hers * 1000f:F1} mm from there at the most, and where the hands meet {companion.Gap * 100f:F1} cm between them there"), his < SamePlace && hers < SamePlace);
        e.Check($"where he stands, and she is only drawn there: on both screens nobody's place is written ({m.Layer.Guest.Away:F2} m)", !a.PlaceWritten && !m.PlaceWritten && a.Own.Editor.DrawnAtCount == 0 && a.Partner.Editor.DrawnAtCount > 0 && m.Own.Editor.DrawnAtCount > 0 && m.Partner.Editor.DrawnAtCount == 0 && m.Layer.Guest.Away > 1.5f);

        // The parts, the pace by either, and the next one by the other.
        a.With(a.Service.Swap);
        yield return new Wait(() => Vector3.Distance(m.Own.Character.WorldNow("j_kosi"), a.At + Vector3.UnitY) < 1.2f && m.Game.Pairing.Anims.Duet is { Mine: 0 } && a.Game.Pairing.Anims.Duet is { Mine: 1 }, 3.0);
        var swapped = e.Came;
        yield return Evening.For(1.5);
        e.Check(FormattableString.Invariant($"swapped on the one screen is swapped on both ({e.Differ() * 1000f:F1} mm)"), swapped && e.Differ() < 0.02f && a.Playing && m.Playing);

        m.Game.Config.SetupFor("Mira Sol").AnimSpeed = 0.6f;
        yield return new Wait(() => Math.Abs(a.Layer.Speed - 0.6f) < 0.03f, 4.0);
        e.Check(FormattableString.Invariant($"she slows it down: x{a.Layer.Speed:F2} on his screen too"), e.Came);
        a.Game.Config.SetupFor("Aria Vale").AnimSpeed = 1.3f;
        yield return new Wait(() => m.Layer.Speed > 1.25f && a.Layer.Speed > 1.25f, 4.0);
        e.Check(FormattableString.Invariant($"then he makes it faster: it is on hers too (x{m.Layer.Speed:F2})"), e.Came);
        yield return new Wait(() => Math.Abs(e.Apart) < 0.03, 15.0);
        e.Check(FormattableString.Invariant($"what the two were apart until each had heard of it ({e.Worst * 1000.0:F0} ms) is taken up softly, and no clock ever jumped ({Math.Max(a.Leaps, m.Leaps) * 1000.0:F0} ms in a frame)"), e.Came && Math.Max(a.Leaps, m.Leaps) < 0.02);
        e.Watches = false;

        m.Open = true;
        yield return new Wait(() => m.Service.Ready, 5.0);
        m.Click(AnimBench, a);
        yield return new Wait(() => a.Words.StartsWith(AnimBench, StringComparison.Ordinal) && m.Words.StartsWith(AnimBench, StringComparison.Ordinal) && a.Service.State == AnimState.Playing && m.Service.State == AnimState.Playing, 6.0);
        var next = e.Came;
        yield return Evening.For(1.5);
        e.Check(FormattableString.Invariant($"the next one may be hers, and nobody is asked: it plays where he stands ({e.Differ() * 1000f:F1} mm, {e.Apart * 1000.0:F0} ms apart)"), next && a.Questions == 0 && m.Questions == 1 && e.Differ() < 0.02f && Math.Abs(e.Apart) < SameMoment && a.Own.Editor.DrawnAtCount == 0);

        m.Click(AnimJoined, a);
        yield return e.Asked(a);
        e.Check($"the first one for adults asks him anew (\"{a.Toast?.Title}\"), and what plays goes on", e.Came && a.Toast is { Title: "Play together (18+)" } && a.Playing && m.Playing);
        a.Press("Decline");
        yield return new Wait(() => m.Words == "Aria said no.", 4.0);
        e.Check($"his no leaves what plays (\"{m.Words}\")", e.Came && a.Playing && m.Playing);

        // Everything has a step's end.
        m.Walks(0.6f);
        yield return e.AllHome();
        e.Check($"she takes a step: over for both, and both are where they really are (\"{a.Words}\")", e.Came && a.Words is "Mira stopped." or "Mira moved." && m.Service.State == AnimState.Nothing);
        yield return new Wait(() => a.Lies(m, e.Box) == 0 && m.Lies(a, e.Box) == 0, 8.0);
        e.Check($"and what was sent is taken away again ({a.Lies(m, e.Box)} and {m.Lies(a, e.Box)} bytes)", e.Came);
        e.Check($"she may not ask at once what he said no to (\"{m.WhyNot(a)}\")", m.WhyNot(a).StartsWith("They said no. You can ask again in ", StringComparison.Ordinal));
        a.Click(AnimBench, m);
        yield return e.Asked(m);
        e.Check("and with the end the yes is over: she is asked anew", e.Came && !a.Playing && !m.Playing);
        a.Stop();
        yield return new Wait(() => m.Toast == null, 4.0);
        e.Check("he takes it back: the question is gone on her screen", e.Came && a.Service.State == AnimState.Nothing);
    }

    /// <summary> Two of one size: hands lie in hands on both screens. And it is the one with the slow line and few frames who asks. </summary>
    private static IEnumerable<Wait> OneShows(Evening e, AsWithACompanion companion)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        m.Open = true;
        foreach (var wait in e.Begin(m, a, AnimHands))
            yield return wait;
        e.Watches = true;
        yield return Evening.For(1.0);
        var (gap, spots) = (0f, 0f);
        foreach (var one in new[] { a, m })
        {
            one.Seen = () =>
            {
                // She asked, so it is hers: the two parts are the other way round, and so are their hands.
                var (her, him) = (one.Of(m).Character, one.Of(a).Character);
                gap = MathF.Max(gap, MathF.Max(Vector3.Distance(her.WorldNow("j_te_l"), him.WorldNow("j_te_r")), Vector3.Distance(her.WorldNow("j_te_r"), him.WorldNow("j_te_l"))));
                var middle = (her.WorldNow("j_te_l") + her.WorldNow("j_te_r")) / 2f;
                spots = MathF.Max(spots, Vector3.Distance(middle with { Y = 0f }, m.At with { Y = 0f }));
            };
        }

        yield return Evening.For(3.0);
        (a.Seen, m.Seen) = (null, null);
        e.Check(FormattableString.Invariant($"hands lie in hands on both screens ({gap * 1000f:F1} mm; {companion.Gap * 1000f:F1} with a companion), with each at the same side ({e.Differ() * 1000f:F1} mm), at the spot of whoever asked ({spots:F2} m from it), {e.Worst * 1000.0:F0} ms apart at the most"),
            a.Playing && m.Playing && e.Differ() < 0.02f && gap < 0.004f && spots < 0.12f && e.Worst < SameMoment && m.Own.Editor.DrawnAtCount == 0 && a.Partner.Editor.DrawnAtCount == 0 && !a.PlaceWritten && !m.PlaceWritten);
        a.Stop();
        yield return e.AllHome();
        e.Check($"Stop on the one screen ends it on both (\"{a.Words}\", \"{m.Words}\")", e.Came && a.Words.Length == 0 && m.Words == "Aria stopped.");
    }

    // ---- no, and what comes of it ----

    private static IEnumerable<Wait> NoAndLater(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        a.Click(AnimHug, m);
        yield return e.Asked(m);
        m.Press("Decline");
        yield return new Wait(() => a.Words == "Mira said no.", 4.0);
        var said = e.Came;
        yield return new Wait(() => a.Lies(m, e.Box) == 0, 8.0);
        e.Check("a no is said, and the boxes are emptied", said && e.Came);
        a.Click(AnimHug, m);
        yield return Evening.For(1.5);
        e.Check($"she is not asked again at once (\"{a.WhyNot(m)}\")", m.Questions == 1 && a.WhyNot(m).StartsWith("They said no. You can ask again in ", StringComparison.Ordinal) && a.Service.State == AnimState.Nothing);

        // She may still ask him; and takes it back in the moment he says yes.
        m.Open = true;
        yield return new Wait(() => m.Service.Ready && m.WhyNot(a).Length == 0, 5.0);
        m.Click(AnimHug, a);
        yield return e.Asked(a);
        var up = e.Came;
        a.Press("Accept");
        m.Stop();
        yield return Evening.For(2.5);
        e.Check("a yes and a taken back question at the same moment: it is over before it began, on both", up && !a.EverLaid && !m.EverLaid && a.Service.State == AnimState.Nothing && m.Service.State == AnimState.Nothing && a.Toast == null);

        // Asked again right after: the toast waits a while between two, and then it plays.
        m.Click(AnimHug, a);
        yield return new Wait(() => a.Toast != null, 9.0);
        up = e.Came;
        a.Press("Accept");
        yield return e.BothPlay();
        e.Check("asked once more it plays", up && e.Came);

        // The next click and a stop in the same moment.
        var questions = a.Questions;
        m.Click(AnimBench, a);
        a.Stop();
        yield return e.AllHome(5.0);
        var over = e.Came;
        yield return Evening.For(1.5);
        e.Check($"a click and a stop at the same moment: the stop counts, and nobody is asked for it ({a.Questions - questions})", over && a.Questions == questions && a.Home && m.Home);
    }

    // ---- both at once ----

    private static IEnumerable<Wait> AtOnce(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        m.Open = true;
        yield return new Wait(() => m.Service.Ready && m.WhyNot(a).Length == 0, 5.0);
        a.Click(AnimHug, m);
        m.Click(AnimHands, a);
        yield return new Wait(() => a.Toast != null || m.Toast != null, 6.0);
        yield return Evening.For(1.0);
        e.Check($"both ask each other: only one of them is asked ({(a.Toast != null ? "Aria" : "")}{(m.Toast != null ? "Mira" : "")})", a.Toast != null != (m.Toast != null));
        var (asked, asks) = a.Toast != null ? (a, m) : (m, a);
        asked.Press("Accept");
        yield return e.BothPlay();
        e.Check($"and both play that one (\"{a.Words}\", \"{m.Words}\")", e.Came && a.Words.Split(" with ")[0] == m.Words.Split(" with ")[0] && asked.Questions == 1 && asks.Questions == 0);
        yield return Evening.For(1.0);

        // Both click the next in the same moment, both make it faster or slower, and both swap.
        a.Click(AnimBench, m);
        m.Click(AnimApart, a);
        yield return Evening.For(4.0);
        e.Check($"both click the next: both screens end up with the same one (\"{a.Words}\", \"{m.Words}\")", a.Playing && m.Playing && a.Words.Split(" with ")[0] == m.Words.Split(" with ")[0] && a.Words.StartsWith(AnimApart, StringComparison.Ordinal) | a.Words.StartsWith(AnimBench, StringComparison.Ordinal)
            && a.Questions + m.Questions == 1);
        (a.Game.Config.SetupFor("Aria Vale").AnimSpeed, m.Game.Config.SetupFor("Mira Sol").AnimSpeed) = (0.5f, 1.4f);
        yield return Evening.For(5.0);
        e.Check(FormattableString.Invariant($"both change the pace: it is one for both (x{a.Layer.Speed:F2} and x{m.Layer.Speed:F2}), {e.Apart * 1000.0:F0} ms apart"),
            Math.Abs(a.Game.Pairing.Anims.Beat.Speed - m.Game.Pairing.Anims.Beat.Speed) < 0.011f && a.Game.Pairing.Anims.Beat.Speed is 0.5f or 1.4f && Math.Abs(e.Apart) < SameMoment);
        a.With(a.Service.Swap);
        m.With(m.Game.Pairing.Anims.Swap);
        yield return Evening.For(2.0);
        e.Check(FormattableString.Invariant($"both swap: each still has a part of their own, the same way on both ({e.Differ() * 1000f:F1} mm)"), a.Game.Pairing.Anims.Duet is { } mine && m.Game.Pairing.Anims.Duet is { } theirs && mine.Mine == 1 - theirs.Mine && e.Differ() < 0.02f);
        a.Stop();
        m.Stop();
        yield return e.AllHome();
        e.Check($"both press Stop: over, and nobody is blamed (\"{a.Words}{m.Words}\")", e.Came && a.Words.Length + m.Words.Length == 0);
    }

    // ---- a hitch ----

    private static IEnumerable<Wait> Hangs(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        foreach (var wait in e.Begin(a, m, AnimHands))
            yield return wait;
        yield return Evening.For(1.0);
        m.Hangs = true;
        yield return Evening.For(1.2);
        m.Hangs = false;
        yield return Evening.For(0.2);
        var behind = e.Apart;
        (a.Leaps, m.Leaps, a.Fastest, m.Fastest) = (0.0, 0.0, 0.0, 0.0);
        yield return new Wait(() => Math.Abs(e.Apart) < 0.03, 12.0);
        e.Check(FormattableString.Invariant($"her game hangs for more than a second: she is {behind * 1000.0:F0} ms behind, that is taken up softly (x{m.Fastest:F2} at the most, {m.Leaps * 1000.0:F0} ms in a frame), and he sees none of it (x{a.Fastest:F2})"),
            e.Came && behind > 0.5 && m.Fastest is > 1.1 and < 1.0 + AnimBeat.CatchUp + 0.02 && m.Leaps < 0.02 && a.Fastest < 1.02);
        var worst = 0.0;
        for (var i = 0; i < 20; i++)
        {
            yield return Evening.For(0.1);
            worst = Math.Max(worst, Math.Abs(e.Apart));
        }

        e.Check(FormattableString.Invariant($"and then they stay together ({worst * 1000.0:F0} ms)"), worst < SameMoment);

        // For longer than anybody waits for a word: her Entwine still says it is on, so it goes on for him, and for her once her game does.
        m.Hangs = true;
        yield return Evening.For(4.0);
        m.Hangs = false;
        yield return Evening.For(1.0);
        e.Check("it hangs for longer: her Entwine is still heard, so it goes on for both", a.Playing && m.Playing);
        a.Stop();
        yield return e.AllHome();
        e.Check("until one of them stops", e.Came);
    }

    // ---- one for adults ----

    private static IEnumerable<Wait> ForAdults(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        m.Game.Config.AdultContent = false;
        yield return e.Meet();
        a.Click(AnimJoined, m);
        yield return new Wait(() => a.Words == "Mira cannot play that right now.", 6.0);
        e.Check($"with adult content off she is never asked, and he is not told why (\"{a.Words}\")", e.Came && m.Questions == 0);
        a.Click(AnimHug, m);
        yield return e.Asked(m);
        e.Check("an everyday one she is asked for all the same", e.Came);
        m.Game.Config.AdultContent = true;
        m.Press("Accept");
        yield return e.BothPlay();
        a.Click(AnimJoined, m);
        yield return e.Asked(m);
        e.Check("going on to the first one for adults asks her again", e.Came && m.Toast is { Title: "Play together (18+)" } && a.Playing && m.Playing);
        m.Press("Accept");
        yield return new Wait(() => a.Words.StartsWith(AnimJoined, StringComparison.Ordinal) && m.Words.StartsWith(AnimJoined, StringComparison.Ordinal) && a.Service.State == AnimState.Playing, 6.0);
        var plays = e.Came;
        yield return new Wait(() => a.Game.Plugin.Intimate.State.Active && m.Game.Plugin.Intimate.State.Active, 8.0);
        e.Check("and with it intimate mode begins on both screens", plays && e.Came);
        yield return Evening.For(1.5);
        e.Watches = true;
        a.With(() => a.Game.Plugin.Intimate.View.Slower?.Invoke());
        a.With(() => a.Game.Plugin.Intimate.View.Slower?.Invoke());
        yield return Evening.For(4.0);
        e.Check(FormattableString.Invariant($"its pace is the pace of both: Slower twice is x{a.Layer.Speed:F2} and x{m.Layer.Speed:F2}, {e.Worst * 1000.0:F0} ms apart at the most, {e.Apart * 1000.0:F0} now"),
            a.Layer.Speed < 0.95f && Math.Abs(a.Layer.Speed - m.Layer.Speed) < 0.03f && Math.Abs(e.Apart) < SameMoment);
        e.Worst = 0.0;
        m.With(() => m.Game.Plugin.Intimate.View.Faster?.Invoke());
        yield return Evening.For(3.0);
        // A computer with too much else to do is behind for a moment, and catches up.
        yield return new Wait(() => Math.Abs(a.Layer.Speed - m.Layer.Speed) < 0.03f && Math.Abs(e.Apart) < SameMoment, 6.0);
        e.Check(FormattableString.Invariant($"Faster on hers too (x{a.Layer.Speed:F2} and x{m.Layer.Speed:F2}, {e.Worst * 1000.0:F0} ms apart at the most)"), e.Came);
        m.Game.Config.AdultContent = false;
        yield return e.AllHome();
        e.Check($"adult content off ends it for both (\"{a.Words}\")", e.Came);
        e.Check("and what it was called is in nobody's log", a.Log.Count > 5 && m.Log.Count > 5 && !a.Log.Concat(m.Log).Any(line => line.Contains(AnimJoined, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary> With adult content off on her side her yes is for the one animation alone; his, with it on, for the next ones too. </summary>
    private static IEnumerable<Wait> EachIsAsked(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        m.Game.Config.AdultContent = false;
        yield return e.Meet();
        foreach (var wait in e.Begin(a, m, AnimHug))
            yield return wait;
        var plays = e.Came;
        yield return Evening.For(5.5);
        a.Click(AnimBench, m);
        yield return e.Asked(m);
        var asked = e.Came && m.Questions == 2;
        yield return Evening.For(1.5);
        e.Check($"she is asked for the next one too, and the first goes on until she says something (\"{m.Words}\")", plays && asked && a.Playing && m.Playing && m.Words.StartsWith(AnimHug, StringComparison.Ordinal));
        m.Press("Accept");
        yield return new Wait(() => a.Playing && m.Playing && a.Words.StartsWith(AnimBench, StringComparison.Ordinal) && m.Words.StartsWith(AnimBench, StringComparison.Ordinal), 5.0);
        e.Check("then both go on to that one", e.Came);
        m.Open = true;
        yield return new Wait(() => m.Service.Ready && m.WhyNot(a).Length == 0, 5.0);
        m.Click(AnimHug, a);
        yield return new Wait(() => a.Playing && m.Playing && a.Words.StartsWith(AnimHug, StringComparison.Ordinal) && m.Words.StartsWith(AnimHug, StringComparison.Ordinal), 6.0);
        e.Check($"what she clicks herself plays, and he is not asked for it ({a.Questions})", e.Came && a.Questions == 0 && m.Questions == 2);
        yield return Evening.For(5.5);
        a.Click(AnimBench, m);
        yield return e.Asked(m);
        asked = e.Came;
        m.Press("Decline");
        yield return new Wait(() => a.Words == "Mira said no.", 4.0);
        yield return Evening.For(1.0);
        e.Check("a no to the next one leaves what plays", asked && a.Playing && m.Playing && m.Words.StartsWith(AnimHug, StringComparison.Ordinal));
        m.Stop();
        yield return e.AllHome();
        e.Check("and Stop ends it for both", e.Came);
    }

    /// <summary> She has a question when he clicks another one and thinks better of it at once: then neither is asked any more, and nothing begins by itself later. </summary>
    private static IEnumerable<Wait> NextTakenBack(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        a.Click(AnimHug, m);
        yield return e.Asked(m);
        var asked = e.Came;
        a.Click(AnimBench, m);
        a.Stop();
        yield return new Wait(() => m.Toast == null, 4.0);
        var gone = e.Came;
        if (!gone)
            m.Press("Accept");
        yield return Evening.For(3.0);
        e.Check($"her question goes with it, and nothing plays ({m.Questions})", asked && gone && m.Questions == 1 && !a.EverLaid && !m.EverLaid && a.Service.State == AnimState.Nothing && a.Home && m.Home);
    }

    // ---- no word at all ----

    private static IEnumerable<Wait> NoWord(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        m.Hangs = true;
        a.Click(AnimHug, m);
        var from = Environment.TickCount64;
        yield return new Wait(() => a.Service.State == AnimState.Nothing, 14.0);
        var took = (Environment.TickCount64 - from) / 1000.0;
        e.Check(FormattableString.Invariant($"nothing is heard of her Entwine: he is told after {took:F0} s (\"{a.Words}\")"), e.Came && a.Words is "No answer from Mira." && took is > 8.0 and < 13.0);
        m.Hangs = false;
        yield return new Wait(() => a.Lies(m, e.Box) == 0 && a.WhyNot(m).Length == 0, 8.0);
        a.Click(AnimHug, m);
        yield return e.Asked(m);
        e.Check("with her game going again she can be asked", e.Came);
    }

    private static IEnumerable<Wait> NoAnswer(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        a.Click(AnimHug, m);
        yield return e.Asked(m);
        var up = Environment.TickCount64;
        yield return new Wait(() => m.Toast == null, 33.0);
        var took = (Environment.TickCount64 - up) / 1000.0;
        yield return new Wait(() => a.Words == "Mira did not answer.", 3.0);
        e.Check(FormattableString.Invariant($"she does not answer: after {took:F0} s the question is gone by itself, and he is told (\"{a.Words}\")"), e.Came && took is > 28.0 and < 32.0 && !a.EverLaid && !m.EverLaid);
        e.Check($"and never that she said no (\"{a.WhyNot(m)}\")", a.WhyNot(m) == "They did not answer. Try again in a moment.");
    }

    // ---- three of them ----

    private static IEnumerable<Wait> AThird(Evening e)
    {
        var (a, m, j) = (e.Aria, e.Mira, e.Computers[2]);
        yield return e.Meet();
        foreach (var wait in e.Begin(a, m, AnimHands))
            yield return wait;
        yield return Evening.For(1.0);
        e.Check("a pair of both who stands by sees them both where they really are", e.Came | (a.Playing && m.Playing) && !j.EverLaid && j.Home && !j.PlaceWritten);
        j.Open = true;
        yield return new Wait(() => j.Service.Ready && j.WhyNot(a).Length == 0, 5.0);
        j.Click(AnimHug, a);
        yield return new Wait(() => j.Words == "Aria cannot play that right now.", 6.0);
        e.Check($"who asks one of two that play is told so at once (\"{j.Words}\"), and the two go on", e.Came && a.Questions == 0 && a.Playing && m.Playing && a.Words.StartsWith(AnimHands, StringComparison.Ordinal));
        yield return new Wait(() => j.Lies(a, e.Box) == 0, 8.0);
        a.Stop();
        yield return e.AllHome();
        j.Click(AnimHug, a);
        yield return e.Asked(a);
        e.Check($"once it is over there he can be asked (\"{a.Toast?.Message}\"), and the third only ever watched", e.Came && !j.EverIn);
    }

    // ---- the line ----

    private static IEnumerable<Wait> Cut(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        foreach (var wait in e.Begin(a, m, AnimHug))
            yield return wait;
        yield return Evening.For(1.0);
        var plays = a.Playing && m.Playing;
        m.Way.Cut = true;
        yield return Evening.For(1.0);
        m.Way.Cut = false;
        yield return Evening.For(2.0);
        e.Check("a second without a line and it goes on", plays && a.Playing && m.Playing);
        m.Way.Cut = true;
        var from = Environment.TickCount64;
        yield return new Wait(() => a.Service.State == AnimState.Nothing && m.Service.State == AnimState.Nothing, 8.0);
        var took = (Environment.TickCount64 - from) / 1000.0;
        e.Check(FormattableString.Invariant($"no line any more: after {took:F1} s it is over on both (\"{a.Words}\", \"{m.Words}\")"), e.Came && took < 5.5 && a.Words == "Mira is gone." && m.Words == "Aria is gone.");
        yield return e.AllHome();
        m.Way.Cut = false;
        m.Open = true;
        yield return new Wait(() => a.Lies(m, e.Box) == 0 && m.Service.Ready, 8.0);
        var quiet = e.Came && a.Home && m.Home;
        m.Click(AnimHug, a);
        yield return e.Asked(a);
        var asked = e.Came;
        a.Press("Accept");
        yield return e.BothPlay();
        e.Check("with the line back nothing begins by itself; she asks him, and hears his yes at once though her line was down a moment ago", quiet && asked && e.Came);

        // Pairing goes off in the middle of it: over there too, and nothing stays in the boxes.
        m.Game.Config.PairingEnabled = false;
        yield return new Wait(() => m.Lies(a, e.Box) == 0 && m.Home && a.Home && a.Service.State == AnimState.Nothing, 8.0);
        e.Check($"pairing off: over for both (\"{a.Words}\"), and the boxes are empty", e.Came && a.Words == "Mira is gone.");
    }

    // ---- people who do not stand still, and lines that are slow ----

    /// <summary> Somebody still walks up as she says yes: it begins once they stand, and nobody is said to have stopped. </summary>
    private static IEnumerable<Wait> StillWalks(Evening e, int who)
    {
        var (a, m, c) = (e.Aria, e.Mira, e.Computers[who]);
        var read = new HashSet<string>();
        foreach (var one in e.Computers)
            one.Seen += () => read.Add(one.Words);
        yield return e.Meet();
        a.Click(AnimHands, m);
        yield return e.Asked(m);
        c.Walks(1.6f, who == 0 ? 2.4f : -2.4f);
        yield return Evening.For(0.2);
        m.Press("Accept");
        yield return Evening.For(1.4);
        var laid = a.EverLaid || m.EverLaid;
        yield return e.BothPlay();
        yield return Evening.For(1.5);
        e.Check(FormattableString.Invariant($"it waits until both stand (\"{string.Join("\", \"", read.Where(w => w.Length > 0))}\"), and then both play it, {e.Apart * 1000.0:F0} ms and {e.Differ() * 1000f:F1} mm apart"),
            !laid && a.Playing && m.Playing && Math.Abs(e.Apart) < SameMoment && e.Differ() < 0.02f && read.Contains("Stand still") && !read.Any(w => w.EndsWith("stopped.", StringComparison.Ordinal)));
        a.Stop();
        yield return e.AllHome();
    }

    private static IEnumerable<Wait> Hops(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        a.Click(AnimHands, m);
        yield return e.Asked(m);
        a.Game.Conditions.Add(ConditionFlag.Jumping);
        yield return Evening.For(0.6);
        a.Game.Conditions.Clear();
        yield return Evening.For(0.6);
        e.Check($"he hops while she thinks about it: the question stays (\"{a.Words}\")", a.Words == "Waiting for Mira" && m.Toast != null);
        m.Game.Conditions.Add(ConditionFlag.Jumping);
        yield return Evening.For(0.2);
        m.Press("Accept");
        yield return Evening.For(0.4);
        var (said, words) = (m.Toast?.Message, a.Words);
        m.Game.Conditions.Clear();
        yield return Evening.For(0.2);
        if (m.Toast != null)
            m.Press("Accept");
        yield return e.BothPlay();
        e.Check($"she accepts in the air: the question says so and stays (\"{said}\"), and her next press plays it", said == $"Not while you jump. Aria Vale wants to play {AnimHands} with you." && words == "Waiting for Mira" && e.Came && m.Questions == 1);
    }

    /// <summary> Every word takes two seconds there and back. </summary>
    private static IEnumerable<Wait> SlowLine(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        var read = new HashSet<string>();
        foreach (var one in e.Computers)
            one.Seen += () => read.Add(one.Words);
        yield return new Wait(() => a.Service.Ready && a.WhyNot(m).Length == 0 && m.WhyNot(a).Length == 0, 25.0);
        a.Click(AnimHands, m);
        yield return new Wait(() => m.Toast != null, 14.0);
        yield return new Wait(() => m.Toast == null, 6.0);
        e.Check($"the question stays up while she reads it ({m.Questions})", m.Toast != null && m.Questions == 1);
        if (m.Toast == null)
            yield break;
        m.Press("Accept");
        yield return new Wait(() => a.Playing && m.Playing, 9.0);
        var plays = e.Came;
        yield return Evening.For(2.0);
        e.Check($"her yes begins it on both, and nobody is said to have stopped (\"{string.Join("\", \"", read.Where(w => w.Length > 0))}\")", plays && !read.Any(w => w.EndsWith("stopped.", StringComparison.Ordinal)));
    }

    private static IEnumerable<Wait> AwayWhileAsked(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        a.Click(AnimHands, m);
        yield return e.Asked(m);
        yield return Evening.For(1.0);
        a.Way.Cut = true;
        yield return new Wait(() => m.Toast == null, 4.0);
        a.Way.Cut = false;
        var stood = !e.Came;
        yield return Evening.For(1.0);
        if (m.Toast != null)
            m.Press("Accept");
        yield return e.BothPlay();
        e.Check($"his line is away for 4 s: the question stays, once ({m.Questions}), and her yes begins it", stood && e.Came && m.Questions == 1);
    }

    private static IEnumerable<Wait> NoMailbox(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        (a.Way.Cut, m.Way.Cut) = (true, true);
        a.Click(AnimHands, m);
        yield return new Wait(() => a.Service.State == AnimState.Nothing, 14.0);
        e.Check($"it is not her who did not answer (\"{a.Words}\")", e.Came && a.Words == "No answer from the Entwine server. Try again soon." && m.Questions == 0);
        (a.Way.Cut, m.Way.Cut) = (false, false);
        yield return new Wait(() => a.WhyNot(m).Length == 0, 25.0);
        a.Click(AnimHands, m);
        yield return new Wait(() => m.Toast != null, 24.0);
        e.Check("and once it is back she is asked", e.Came);
    }

    /// <summary> Both sit back to back, where the game has them near enough and draws them further apart than anybody can be drawn from their place. </summary>
    private static IEnumerable<Wait> OnChairs(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        m.At = a.At + new Vector3(0f, 0f, 5.4f);
        yield return Evening.For(0.6);
        var stands = a.WhyNot(m);
        (a.Seat, m.Seat) = (new Vector3(0f, -0.48f, -0.42f), new Vector3(0f, -0.48f, 0.42f));
        yield return Evening.For(0.6);
        e.Check($"standing 5.4 m apart she can be asked (\"{stands}\"), and sitting back to back there she cannot (\"{a.WhyNot(m)}\")", stands.Length == 0 && a.WhyNot(m) == "Too far away. Stand closer.");

        // They sat down after the yes: her body does not go half the way and leap back.
        (a.Seat, m.Seat) = (default, default);
        yield return new Wait(() => a.WhyNot(m).Length == 0, 3.0);
        a.Click(AnimHands, m);
        yield return e.Asked(m);
        m.Press("Accept");
        yield return e.BothPlay();
        var plays = e.Came;
        yield return Evening.For(0.6);
        (a.Seat, m.Seat) = (new Vector3(0f, -0.48f, -0.42f), new Vector3(0f, -0.48f, 0.42f));
        yield return e.AllHome();
        e.Check($"too far to be drawn there while it plays: it is over for both, in words (\"{a.Words}\", \"{m.Words}\")", plays && e.Came && (a.Words == "Too far away. Stand closer." || m.Words == "Too far away. Stand closer."));
    }

    // ---- every way it is over ----

    private static IEnumerable<Evening> Endings(string root)
    {
        var ways = new (string What, Action<Computer> Does, Action<Computer>? Undoes, string There)[]
        {
            ("takes a step", c => c.Walks(0.6f), null, "stopped."),
            ("presses Stop", c => c.Stop(), null, "stopped."),
            ("begins an emote", c => c.Own.Member.LoopName = "Dance", c => c.Own.Member.LoopName = string.Empty, "stopped."),
            ("gets into a fight", c => c.Game.Conditions.Add(ConditionFlag.InCombat), c => c.Game.Conditions.Clear(), "stopped."),
            ("mounts", c => c.Game.Conditions.Add(ConditionFlag.Mounted), c => c.Game.Conditions.Clear(), "stopped."),
            ("is drawn as another body", c => PairScene.Wears(c.Own, AnimBones(1401, false), 1401, c.At, c.Yaw, 1.1f), c => PairScene.Wears(c.Own, c.Bones, c.Bones.Model, c.At, c.Yaw, c.Size), "stopped."),
            ("takes no part by now", c => c.Own.Member.Runtime.NoAdult = true, c => c.Own.Member.Runtime.NoAdult = false, "stopped."),
            ("changes zone", c => c.Tell("OnZone", 5u), null, "stopped."),
            ("logs out", c => { c.Tell("OnLogout", 0, 0); c.Game.LogIn(string.Empty); }, c => c.Game.LogIn(c.Name), "stopped."),
            ("switches Entwine off", c => c.Game.Config.Enabled = false, c => c.Game.Config.Enabled = true, "stopped."),
        };

        // Each way once by whoever asked and once by whoever said yes; five to an evening, in turns.
        for (var part = 0; part < 4; part++)
        {
            var (mine, first) = (ways.Skip(part % 2 * 5).Take(5).ToArray(), part < 2);
            yield return new Evening($"the {(first ? "one who asked" : "one who said yes")}", root, part % 2 == 0 ? [30, 200] : [200, 60], [60, 30], e => Over(e, first ? 0 : 1, mine));
        }
    }

    private static IEnumerable<Wait> Over(Evening e, int who, (string What, Action<Computer> Does, Action<Computer>? Undoes, string There)[] ways)
    {
        var (c, other) = (e.Computers[who], e.Computers[1 - who]);
        yield return e.Meet();
        foreach (var (what, does, undoes, there) in ways)
        {
            foreach (var wait in e.Begin(e.Aria, e.Mira, AnimHug))
                yield return wait;
            var plays = e.Came;
            yield return Evening.For(0.6);
            c.With(() => does(c));
            var from = Environment.TickCount64;
            var over = 0L;
            yield return new Wait(() =>
            {
                if (over == 0 && c.Service.State == AnimState.Nothing && other.Service.State == AnimState.Nothing)
                    over = Environment.TickCount64;
                return over > 0 && other.Home && !c.Layer.Shows;
            }, 7.0);
            var words = other.Words;
            c.With(() => undoes?.Invoke(c));
            yield return new Wait(() => c.Home && other.Home, 3.0);
            // Two that need not come as word from there: a step can be seen first, and who logs out may be gone before their last box is.
            var ends = what switch { "takes a step" => new[] { there, "moved." }, "logs out" => [there, "is gone."], _ => [there] };
            e.Check(FormattableString.Invariant($"{what}: over on both after {(over - from) / 1000.0:F1} s, and both as the game has them (\"{words}\")"), plays && over > 0 && over - from < 3500 && e.Came && Array.Exists(ends, end => words.EndsWith(end, StringComparison.Ordinal)));
        }
    }

    // ---- the mods on this computer ----

    /// <summary> With ENTWINE_MODS=1: everyday animations of the mods here (2: those for adults), on the skeletons in them, between two whole plugins: both screens against each other and against the same with a companion. No names. </summary>
    private static void RealOnTwo(string root, bool adult)
    {
        const string mods = "E:/DAWNTRAILMODS";
        const int played = 8;
        if (!Directory.Exists(mods) || AnimsBodies.Dressed(1401) is not { } mine || AnimsBodies.Dressed(801) is not { } hers)
            return;

        var kept = Path.Combine(AppContext.BaseDirectory, "anims-cache");
        var with = new List<(string Id, AsWithACompanion As)>();
        using (var scene = new AnimScene(root, kept: kept))
        {
            (scene.Service.ModsFolder, scene.Service.PretendBody) = (() => mods, AnimsBodies.Dressed);
            foreach (var (body, bones, race) in new[] { (scene.Aria, mine, 1401), (scene.Lina, hers, 801) })
                PairScene.Wears(body, bones, race, scene.At, scene.Yaw, race == 801 ? 0.94f : 1f);
            scene.Open = false;
            scene.Run(1f);
            scene.Open = true;
            scene.Until(() => scene.Service.Ready && scene.Service.Tiles.Count > 10, 20000);
            var tiles = scene.Service.Tiles.Where(t => t.Adult == adult && scene.Service.WhyNot(t).Length == 0).ToArray();
            for (var i = 0; i < played && tiles.Length > played; i++)
            {
                var tile = tiles[i * tiles.Length / played];
                scene.Service.Play(tile);
                if (scene.Until(() => scene.Service.Now == tile && scene.Playing == tile.Name && scene.Layer.Clock is > 0.0 and < 1.0, 2000) < 0)
                    continue;
                scene.Run(0.6f);
                with.Add((tile.Id, new AsWithACompanion(scene, 5.0) { Hangs = !adult }));
                scene.Service.Stop();
                scene.Run(0.6f);
            }
        }

        var (same, apart, differ, none) = (new List<float>(), new List<double>(), new List<float>(), 0);
        IEnumerable<Wait> Plays(Evening e)
        {
            var (a, m) = (e.Aria, e.Mira);
            (a.Service.ModsFolder, a.Service.PretendBody, m.Service.PretendBody) = (() => mods, AnimsBodies.Dressed, AnimsBodies.Dressed);
            yield return new Wait(() => a.Service.Ready && a.Service.Tiles.Count > 10 && a.WhyNot(m).Length == 0, 60.0);
            foreach (var (id, companion) in with)
            {
                var tile = a.Service.Tiles.First(t => t.Id == id);
                a.Click(tile, m);
                yield return new Wait(() => m.Toast != null || a.Service.State == AnimState.Playing && a.Service.Now == tile && a.Layer.Clock < 3.0 || a.Words == AnimTogether.TooLong, 8.0);
                if (a.Words == AnimTogether.TooLong)
                {
                    none++;
                    continue;
                }

                if (m.Toast != null)
                    m.Press("Accept");
                yield return new Wait(() => a.Playing && m.Playing && a.Service.Now == tile && a.Layer.Clock is > 1.0 and < 3.0 && Math.Abs(e.Apart) < 0.5, 8.0);
                var (here, there) = (Compared(e, a, companion, a), Compared(e, m, companion, a));
                (e.Watches, e.Worst) = (true, 0.0);
                var (most, look) = (0f, Environment.TickCount64);
                yield return new Wait(() =>
                {
                    most = MathF.Max(most, e.Differ());
                    return Environment.TickCount64 - look > 2500;
                }, 4.0);
                apart.Add(e.Worst);
                differ.Add(most);
                same.Add(MathF.Max(here(), there()));
            }

            Console.WriteLine($"  of the mods here {with.Count}: {none} too long; from how a companion has them {string.Join(" ", same.Select(f => $"{f * 1000f:F0}"))} mm; the two screens {string.Join(" ", differ.Select(f => $"{f * 1000f:F0}"))} mm and {string.Join(" ", apart.Select(f => $"{f * 1000.0:F0}"))} ms apart");
            e.Check("the mods here: both screens have the two as with a companion", with.Count >= played - 2 && same.TrueForAll(f => f < 0.03f) && apart.TrueForAll(f => f < SameMoment));
        }

        GoOn([new Evening("real bodies", root, [60, 200], [60, 60], Plays, 0.94f, (mine, hers))]);
    }
}
