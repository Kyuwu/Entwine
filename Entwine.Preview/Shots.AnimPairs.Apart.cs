using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Adjust on top of an animation that is played with a pair: whom the arrows move where one of the two is only drawn, what goes to the pair and what comes from them, and between two whole plugins. </summary>
internal static partial class Shots
{
    /// <summary> Two who stand a good step from each other, and the one sways. </summary>
    private const string AnimStep = "Slow Hug";

    private static LineUpView ApartView(PairScene scene) => scene.On.Game.Plugin.Tools.ViewOf(scene.On.Game.Plugin.Tools.Who(MiraNamed)).LineUp;

    private static void PairSetApart(string root)
    {
        using (var scene = new PairScene(root))
        {
            var pairs = scene.Pairs;
            scene.Plays(AnimHug);
            scene.Run(1f);
            var id = scene.Service.Now!.Id;
            var before = scene.On.OffSpot(scene.Aria);
            var view = ApartView(scene);
            view.Toggle!();
            view.Nudge!(LineUpAxis.Right, 1, LineUpStep.Big);
            var clock = scene.Layer.Clock;
            var most = scene.Snaps(() => scene.Run(2f));
            view = ApartView(scene);
            var (user, hers) = (scene.On.OffSpot(scene.Aria), scene.On.OffSpot(scene.Mira));
            AnimCheck(FormattableString.Invariant($"apart, with a pair: the arrows move her, who is only drawn here ({hers.X * 100f:F1} cm), the user stays ({Vector3.Distance(user, before) * 1000f:F1} mm), it goes on and pairing hears of it (\"{view.Reach()}\")"),
                view is { On: true, May: true, Both: true, MoveMe: false } && MathF.Abs(hers.X + 0.1f) < 0.01f && MathF.Abs(user.X) < 0.01f && scene.Layer.Clock > clock + 1.9 && pairs.Apart.Near(new LineUpOffset(0f, 0.1f, 0f, 0f)) && pairs.Did.Count(d => d == "apart") == 1 && view.Reach() == "Both screens" && most < 0.09f);

            var tools = scene.On.Game.Plugin.Tools;
            AnimCheck($"apart, with a pair: a command without a name is for her, though a companion stands nearer ({tools.Who().Name}, \"{tools.Command("adjust")}\")", tools.Who().Name == MiraNamed && !ApartView(scene).On);

            pairs.Moves(new LineUpOffset(0.2f, 0f, 0f, 0f));
            most = scene.Snaps(() => scene.Run(2f));
            var kept = scene.On.Game.Config.AnimApart;
            AnimCheck(FormattableString.Invariant($"apart, with a pair: set by her it is so here, softly ({most * 1000f:F0} mm in a frame), the arrows say it ({ApartView(scene).Offset}), nothing is sent back, and as the user chose this one it is kept"),
                ApartView(scene).Offset.Near(new LineUpOffset(0.2f, 0f, 0f, 0f)) && MathF.Abs(scene.On.OffSpot(scene.Mira).Z - 0.35f) < 0.04f && pairs.Did.Count(d => d == "apart") == 1 && most < 0.09f && kept is [{ } one] && one.Id == id && one.Offset().Near(new LineUpOffset(0.2f, 0f, 0f, 0f)));

            // Another one, then this one again: asked for with what is kept of it.
            scene.Ask(AnimBench);
            var plain = pairs.AskedApart;
            pairs.SaysYes(where: 0.0);
            scene.Run(1f);
            scene.Ask(AnimHug);
            var with = pairs.AskedApart;
            pairs.SaysYes(where: 0.0);
            scene.On.Until(() => scene.Layer.Apart.Kept != default);
            var first = ApartView(scene).Offset;
            scene.Run(1f);
            AnimCheck($"apart, with a pair: each is asked for as it was left, and begins so ({plain}; {with})", plain == default && with.Near(new LineUpOffset(0.2f, 0f, 0f, 0f)) && first.Near(with) && scene.Service.Now?.Name == AnimHug && MathF.Abs(scene.On.OffSpot(scene.Mira).Z - 0.35f) < 0.04f);

            pairs.ApartShared = false;
            scene.Run(0.1f);
            view = ApartView(scene);
            AnimCheck($"apart, with a pair on an Entwine from before: only on the user's screen, and Adjust says so (\"{view.Reach()}\", \"{view.ButtonTip()}\")", view is { Both: false, Alone: true, May: true } && view.Reach() == "Only your screen" && view.ButtonTip().Contains("only on your screen", StringComparison.Ordinal));
        }

        // Asked by her: the user is drawn at her spot and has the second part. Whoever is picked goes, and only that one.
        using (var scene = new PairScene(root, told: true))
        {
            scene.On.Open = false;
            scene.Asked(PairParcel("Soft Hug"));
            scene.Press("Accept");
            scene.Begins();
            scene.Run(1.5f);
            Vector3 Mine() => scene.Off(scene.Aria, scene.MiraAt, scene.MiraYaw);
            Vector3 Hers() => scene.Off(scene.Mira, scene.MiraAt, scene.MiraYaw);
            var (mine, hers) = (Mine(), Hers());
            var tools = scene.On.Game.Plugin.Tools;
            var said = tools.Command("adjust");
            var view = ApartView(scene);
            for (var k = 0; k < 3; k++)
                view.Nudge!(LineUpAxis.Right, 1, LineUpStep.Small);
            view.Nudge!(LineUpAxis.Up, 1, LineUpStep.Small);
            scene.Run(2f);
            view = ApartView(scene);
            var (stayed, went) = (Mine() - mine, Hers() - hers);
            AnimCheck(FormattableString.Invariant($"apart, at her spot: three clicks to the right and one up (\"{said}\", {view.Offset}): she goes {-went.X * 100f:F1} cm to the right and {went.Y * 100f:F1} up, the user stays ({stayed.Length() * 1000f:F1} mm)"),
                view is { On: true, MoveMe: false } && view.Offset.Near(new LineUpOffset(0f, 0.03f, 0.01f, 0f)) && MathF.Abs(went.X + 0.03f) < 0.02f && MathF.Abs(went.Y - 0.01f) < 0.008f && stayed.Length() < 0.02f
                && scene.Pairs.Apart.Near(new LineUpOffset(0f, -0.03f, -0.01f, 0f)) && scene.Pairs.Host.Near(new LineUpOffset(0f, 0.03f, 0.01f, 0f)));

            (mine, hers) = (Mine(), Hers());
            view.Mover!(LineUpWho.Me);
            view = ApartView(scene);
            for (var k = 0; k < 6; k++)
                view.Nudge!(LineUpAxis.Up, 1, LineUpStep.Small);
            scene.Run(2f);
            view = ApartView(scene);
            (went, stayed) = (Mine() - mine, Hers() - hers);
            AnimCheck(FormattableString.Invariant($"apart, at her spot: Me picked and six clicks up (\"{view.MoverTip(LineUpWho.Me)}\", {view.Offset}): the user goes {went.Y * 100f:F1} cm up, and she stays ({stayed.Length() * 1000f:F1} mm)"),
                view is { On: true, MoveMe: true } && view.Offset.Near(new LineUpOffset(0f, 0f, 0.06f, 0f)) && MathF.Abs(went.Y - 0.06f) < 0.008f && stayed.Length() < 0.02f
                && scene.Pairs.Apart.Near(new LineUpOffset(0f, -0.03f, 0.05f, 0f)) && scene.Pairs.Host.Near(new LineUpOffset(0f, 0.03f, 0.01f, 0f)));
            view.Mover!(LineUpWho.Them);
            tools.Command("adjust");
            var tips = (ApartView(scene).ButtonTip(), string.Empty);
            scene.Pairs.ApartShared = false;
            scene.Run(0.1f);
            tips.Item2 = ApartView(scene).ButtonTip();
            AnimCheck($"apart, at her spot: one that she chose is nothing of the user's, so nothing is kept of it here; her Entwine does that, and one from before does not (\"{tips.Item1}\", \"{tips.Item2}\")", tips.Item1.EndsWith("on both screens. It is kept for this animation.", StringComparison.Ordinal) && tips.Item2.EndsWith("only on your screen.", StringComparison.Ordinal) && scene.On.Game.Config.AnimApart is null or { Count: 0 } && GamePlace(scene.Aria) == scene.On.At && scene.Mira.Editor.DrawnAtCount == 0);
        }
    }

    /// <summary> Part of "animtwice": she has it on already and moves him before his screen begins. As he chose it, it is kept on his all the same. </summary>
    private static IEnumerable<Wait> SetApartEarly(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        a.Click(AnimHands, m);
        yield return e.Asked(m);
        m.Press("Accept");
        a.Hangs = true;
        yield return new Wait(() => m.Playing, 5.0);
        var first = e.Came && !a.EverLaid;
        m.With(() => m.Game.Plugin.Tools.ViewOf(m.Game.Plugin.Tools.Who(a.Name)).LineUp.Nudge!(LineUpAxis.Forward, 1, LineUpStep.Big));
        yield return Evening.For(0.6);
        a.Hangs = false;
        yield return new Wait(() => a.Playing, 5.0);
        yield return new Wait(() => a.Game.Config.AnimApart is { Count: 1 }, 3.0);
        var set = new LineUpOffset(-0.1f, 0f, 0f, 0f);
        e.Check($"moved by her before he has it on: both have it so ({a.Layer.Apart.Kept}), and it is kept on his", first && e.Came && a.Layer.Apart.Kept.Near(set) && m.Layer.Apart.Kept.Near(set) && a.Game.Config.AnimApart![0].Offset().Near(set) && m.Game.Config.AnimApart is null or { Count: 0 });
    }

    /// <summary> Part of "animtwice": with adult content off on her side she said yes to two who move a step apart. A pair does not set them so that it becomes something else; anything else they may. </summary>
    private static IEnumerable<Wait> SetCloser(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        m.Game.Config.AdultContent = false;
        yield return e.Meet();
        foreach (var wait in e.Begin(a, m, AnimStep))
            yield return wait;
        var plays = e.Came;
        void Moves(LineUpOffset to) => a.With(() => a.Game.Plugin.Tools.ViewOf(a.Game.Plugin.Tools.Who(m.Name)).LineUp.Place!(to, true));
        var (fine, close, nearest) = (new LineUpOffset(0f, 0.3f, 0f, 40f), new LineUpOffset(-0.75f, 0f, 0f, 0f), float.MaxValue);
        Moves(fine);
        yield return new Wait(() => m.Layer.Apart.Kept.Near(fine), 3.0);
        e.Check($"what stays what it was she sees as he has it ({m.Layer.Apart.Kept})", plays && e.Came && a.Layer.Apart.Kept.Near(fine));

        m.Seen += () => nearest = m.Playing ? MathF.Min(nearest, Vector3.Distance(m.Own.Character.WorldNow("j_kosi"), m.Partner.Character.WorldNow("j_kosi"))) : nearest;
        Moves(close);
        yield return new Wait(() => a.Layer.Apart.Kept.Near(fine), 4.0);
        var back = e.Came;
        yield return Evening.For(1.5);
        e.Check(FormattableString.Invariant($"set so close that it shows something else it never is so on her screen ({nearest:F2} m between them at the least), and on his it goes back, which is what is kept; it plays on"),
            back && nearest > 0.9f && a.Layer.Apart.Kept.Near(fine) && m.Layer.Apart.Kept.Near(fine) && a.Playing && m.Playing && a.Game.Config.AnimApart is [{ } kept] && kept.Offset().Near(fine));

        // Her own arrows do what she likes with it.
        m.With(() => m.Game.Plugin.Tools.ViewOf(m.Game.Plugin.Tools.Who(a.Name)).LineUp.Mover!(LineUpWho.Me));
        m.With(() => m.Game.Plugin.Tools.ViewOf(m.Game.Plugin.Tools.Who(a.Name)).LineUp.Place!(close, true));
        yield return new Wait(() => a.Layer.Apart.Kept.Near(close) && m.Layer.Apart.Kept.Near(close), 3.0);
        e.Check("and what she sets herself is so on both", e.Came);

        // Kept so on his, it goes with his next question, and it is looked at like that.
        yield return Evening.For(1.3);
        a.Stop();
        yield return e.AllHome();
        a.Click(AnimStep, m);
        yield return new Wait(() => a.Words == "Mira cannot play that right now.", 8.0);
        e.Check($"asked for with the two that close from the first moment it is refused, without a question (\"{a.Words}\")", e.Came && m.Questions == 1);
    }

    /// <summary> Part of "animtwice": he sits on a chair, she is a tenth taller and only drawn there. Whoever uses the arrows, both screens have the two the same way. </summary>
    private static IEnumerable<Wait> SetApart(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        a.Seat = new Vector3(0.1f, -0.4f, 0.25f);
        LineUpView View(Computer on, Computer other)
        {
            LineUpView? view = null;
            on.With(() => view = on.Game.Plugin.Tools.ViewOf(on.Game.Plugin.Tools.Who(other.Name)).LineUp);
            return view!;
        }

        bool Same(LineUpOffset set) => a.Layer.Apart.Kept.Near(set) && m.Layer.Apart.Kept.Near(set);
        foreach (var wait in e.Begin(a, m, AnimHands))
            yield return wait;
        yield return Evening.For(1.0);
        var plain = e.Differ();
        var spot = m.Of(a).Character.WorldNow("n_root");
        View(a, m).Toggle!();
        View(m, a).Toggle!();
        for (var k = 0; k < 8; k++)
        {
            var arrows = View(a, m);
            a.With(() => arrows.Nudge!(LineUpAxis.Forward, 1, LineUpStep.Small));
            yield return Evening.For(0.125);
        }

        var set = new LineUpOffset(0.08f, 0f, 0f, 0f);
        yield return new Wait(() => Same(set), 1.5);
        var quick = e.Came;
        yield return Evening.For(0.6);
        var (reach, off) = (View(a, m).Reach(), e.Differ());
        e.Check(FormattableString.Invariant($"he moves her 8 cm away (\"{reach}\"): so it is on both screens ({off * 1000f:F1} mm between them, {plain * 1000f:F1} before), and it goes on"), quick && off < SamePlace && reach == "Both screens" && a.Playing && m.Playing);

        // Now she, who is drawn there: it is he who goes, on both screens, and she stays.
        Vector3 HerSpot() => m.Layer.Apart.ShownOf(user: true).Local;
        var (hers, herSpot) = (View(m, a), HerSpot());
        m.With(() => hers.Nudge!(LineUpAxis.Turn, 1, LineUpStep.Big));
        yield return new Wait(() => MathF.Abs(a.Layer.Apart.Kept.Turn + 15f) < 0.06f, 1.5);
        quick = e.Came;
        yield return Evening.For(0.8);
        var (his, own) = (View(a, m).Offset, View(m, a).Offset);
        e.Check(FormattableString.Invariant($"she turns him 15 degrees as she sees it ({own}): on both screens he is turned where he sits ({a.Layer.Apart.Host}), she stays, and the two are the same ({e.Differ() * 1000f:F1} mm between them)"),
            quick && MathF.Abs(own.Turn - 15f) < 0.1f && his.Near(set) && MathF.Abs(a.Layer.Apart.Host.Turn - 15f) < 0.1f && a.Layer.Apart.Host.Near(m.Layer.Apart.Host) && Vector3.Distance(HerSpot(), herSpot) < 1e-3f && e.Differ() < SamePlace
            && Vector3.Distance(m.Of(a).Character.WorldNow("n_root"), spot) < 1e-3f && !a.PlaceWritten && !m.PlaceWritten && a.Own.Editor.DrawnAtCount == 0 && m.Partner.Editor.DrawnAtCount == 0);

        // He picks himself, and goes up a bit; then she herself.
        a.With(() => View(a, m).Mover!(LineUpWho.Me));
        a.With(() => View(a, m).Nudge!(LineUpAxis.Up, 1, LineUpStep.Big));
        yield return new Wait(() => MathF.Abs(m.Layer.Apart.Host.Up - 0.05f) < 1e-3f, 1.5);
        quick = e.Came;
        yield return Evening.For(0.8);
        var (up, stays) = (e.Differ(), Vector3.Distance(HerSpot(), herSpot));
        m.With(() => View(m, a).Mover!(LineUpWho.Me));
        m.With(() => View(m, a).Nudge!(LineUpAxis.Up, 1, LineUpStep.Big));
        yield return new Wait(() => a.Layer.Apart.Kept.Near(m.Layer.Apart.Kept) && MathF.Abs(m.Layer.Apart.Kept.Up) < 1e-3f, 1.5);
        quick &= e.Came;
        yield return Evening.For(0.8);
        e.Check(FormattableString.Invariant($"each picks Me and goes 5 cm up: he is up on both screens while she stays ({stays * 1000f:F1} mm; {up * 1000f:F1} mm between them), and then she is ({HerSpot().Y * 100f:F1} cm; {e.Differ() * 1000f:F1} mm)"),
            quick && View(a, m).MoveMe && View(m, a).MoveMe && stays < 2e-3f && up < SamePlace && e.Differ() < SamePlace && MathF.Abs(HerSpot().Y - 0.05f) < 1e-3f);

        // And both as one, by her: on both screens they go up and are to each other as they were.
        var (between, hostUp) = (m.Layer.Apart.Kept, m.Layer.Apart.Host.Up);
        m.With(() => View(m, a).Mover!(LineUpWho.Both));
        m.With(() => View(m, a).Nudge!(LineUpAxis.Up, 1, LineUpStep.Big));
        m.With(() => View(m, a).Nudge!(LineUpAxis.Turn, 1, LineUpStep.Big));
        yield return new Wait(() => MathF.Abs(a.Layer.Apart.Host.Up - hostUp - 0.05f) < 1e-3f, 1.5);
        quick = e.Came;
        yield return Evening.For(0.8);
        e.Check(FormattableString.Invariant($"she moves both 5 cm up and 15 degrees round: so it is on both screens, the two as they were to each other ({e.Differ() * 1000f:F1} mm between them; \"{View(m, a).Story()}\", and on his \"{View(a, m).Story()}\")"),
            quick && e.Differ() < SamePlace && a.Layer.Apart.Kept.Near(between) && m.Layer.Apart.Kept == between && View(m, a).Story().Contains("both 5 cm up", StringComparison.Ordinal) && View(a, m).Story().Contains("both 5 cm up", StringComparison.Ordinal));

        a.With(a.Service.Swap);
        yield return Evening.For(1.5);
        e.Check(FormattableString.Invariant($"with the parts swapped the same on both ({e.Differ() * 1000f:F1} mm)"), e.Differ() < SamePlace && a.Layer.Apart.Kept.Near(m.Layer.Apart.Kept) && a.Playing && m.Playing);
        var left = a.Layer.Apart.Kept;
        a.With(a.Service.Swap);
        yield return Evening.For(0.6);
        m.Stop();
        yield return e.AllHome();
        var over = e.Came;

        // The next time it is so from the first moment, on her screen too.
        foreach (var wait in e.Begin(a, m, AnimHands))
            yield return wait;
        var there = m.Layer.Apart.Kept.Near(left) && a.Layer.Apart.Kept.Near(left) && m.Layer.Apart.Shown.Near(m.Layer.Apart.Moves(true) ? left : left.Inverse());
        yield return Evening.For(1.0);
        e.Check(FormattableString.Invariant($"over, and once more: the two are apart as they were left, from the first moment on both screens ({left}; {e.Differ() * 1000f:F1} mm), and nothing of it is kept on hers"),
            over && there && e.Differ() < SamePlace && a.Game.Config.AnimApart is { Count: 1 } && m.Game.Config.AnimApart is null or { Count: 0 });
    }
}
