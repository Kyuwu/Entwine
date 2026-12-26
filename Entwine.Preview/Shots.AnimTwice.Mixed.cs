using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> One evening with all of it between two whole plugins: a hand on the own body, a dance, Adjust beside it, one for two that is set apart by hand, and a dance again. What the page "What pairs get" says of
/// each on either screen is what the other one has. </summary>
internal static partial class Shots
{
    /// <summary> What the page of one says of the other, freshly made. </summary>
    private static PairCard CardOf(Computer on, Computer of)
    {
        PairCard? card = null;
        on.With(() =>
        {
            typeof(PairService).GetField("reportAt", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(on.Game.Pairing, BoxNotes.Never);
            card = on.Game.Pairing.Report().Pairs.FirstOrDefault(c => c.Name == of.Name);
        });
        return card ?? new PairCard(string.Empty);
    }

    /// <summary> Waits for something the pages say, looked at only now and then: the other evenings go on meanwhile by the same clock. </summary>
    private static Wait Soon(Func<bool> so, double seconds)
    {
        var next = 0L;
        return new Wait(() =>
        {
            if (Environment.TickCount64 < next)
                return false;
            next = Environment.TickCount64 + 80;
            return so();
        }, seconds);
    }

    private static string Says(PairLine line) => $"{line.Name}: {line.To.Word}{(line.To.Why.Length > 0 ? $" ({line.To.Why})" : string.Empty)} / {line.From.Word}{(line.From.Why.Length > 0 ? $" ({line.From.Why})" : string.Empty)}";

    private static LineUpView ArrowsOf(Computer on, Computer other)
    {
        LineUpView? view = null;
        on.With(() => view = on.Game.Plugin.Tools.ViewOf(on.Game.Plugin.Tools.Who(other.Name)).LineUp);
        return view!;
    }

    /// <summary> Where his right hand is against his hips, on a screen; not a number while it holds nothing there. </summary>
    private static Vector3 HandAt(Computer on, Computer of)
    {
        var body = on.Of(of);
        if (body.Member.Runtime.Hands.Find(h => h is { IsRight: true, Weight: > 0.95f, Act: { World: null } }) is not { } hand || !ReferenceEquals(hand.Act!.Target, body.Member.Runtime))
            return new Vector3(float.NaN);
        var (hips, wrist) = (body.Character.Now("j_kosi"), body.Character.Now("j_te_r"));
        return Vector3.Transform(wrist.Pos - hips.Pos, Quaternion.Conjugate(hips.Rot));
    }

    private static IEnumerable<Wait> AllOfIt(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        foreach (var c in e.Computers)
        {
            c.Game.Config.ActsOnSelf = true;
            PartTemplates.Set(c.Game.Config.SetupFor(c.Name), PartTemplates.Waist, true);
        }

        // Nobody else may touch him there: that is no reason for her not to see his own hand.
        PartTemplates.SetOffered(a.Game.Config.SetupFor(a.Name), PartTemplates.Waist, false);
        yield return e.Meet();
        AddAlone(LibraryOf(a.Service), AloneRoot(a));
        yield return Evening.For(0.6);

        PairLine His(PairThing thing) => CardOf(a, m)[thing];
        PairLine Hers(PairThing thing) => CardOf(m, a)[thing];
        bool Both(PairThing thing) => His(thing).To.State == WayState.Went && Hers(thing).From.State == WayState.Went;
        bool Neither(PairThing thing) => !His(thing).On && !Hers(thing).On;
        a.With(() => a.Game.Deformer.AskAct(a.Own.Member, true, a.Own.Member, "Right side of the waist", ActKind.Hold, 700, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero));
        a.Each = _ => a.Game.Deformer.HoldOn(a.Own.Member, true, 700, Vector2.Zero, Vector3.Zero);
        bool HandThere() => Vector3.Distance(HandAt(a, a), HandAt(m, a)) < 0.02f;
        yield return Soon(HandThere, 6.0);
        var first = e.Came && Both(PairThing.HandsOnSelf);

        a.Click(AloneShuffle, m);
        yield return new Wait(() => a.Playing, 6.0);
        yield return Evening.For(1.5);
        e.Check($"his own hand on his waist, where nobody else may touch him, is on both screens, and stays there on both while he dances ({Says(His(PairThing.HandsOnSelf))})", first && a.Playing && HandThere() && Both(PairThing.HandsOnSelf));
        e.Check($"nothing of the dance is on either page, as it is on neither screen of hers ({Says(His(PairThing.Animation))})", Neither(PairThing.Animation) && Neither(PairThing.SyncAdjust) && !m.EverLaid && m.Service.State == AnimState.Nothing);

        ArrowsOf(a, m).Toggle!();
        yield return Soon(() => Both(PairThing.SyncAdjust) && ArrowsOf(m, a).On, 4.0);
        e.Check($"Adjust beside the dance goes on both, and both pages say so ({Says(His(PairThing.SyncAdjust))})", e.Came && a.Playing && ArrowsOf(a, m) is { On: true, InAnimation: false });

        a.Click(AnimHug, m);
        yield return e.Asked(m);
        yield return Soon(() => His(PairThing.Animation).To.Word == "asked" && Hers(PairThing.Animation).From.Word == "asks", 3.0);
        var asked = e.Came;
        m.Press("Accept");
        yield return e.BothPlay();
        yield return Soon(() => Neither(PairThing.SyncAdjust), 4.0);
        var over = e.Came;
        yield return Evening.For(1.0);
        e.Check($"one for two after it: asked, played, and that Adjust is over on both ({Says(His(PairThing.Animation))}; {Says(His(PairThing.SyncAdjust))})",
            asked && over && !ArrowsOf(m, a).On && Both(PairThing.Animation) && His(PairThing.Animation) is { To.Word: "plays", From.Word: "plays" });
        e.Check($"with his hand still where it was, on both screens ({Vector3.Distance(HandAt(a, a), HandAt(m, a)) * 1000f:F0} mm between them)", HandThere() && Both(PairThing.HandsOnSelf));

        // Set apart in it by hand: that goes along with the animation, and the page is not to say that nothing of Adjust goes.
        ArrowsOf(a, m).Toggle!();
        ArrowsOf(a, m).Nudge!(LineUpAxis.Forward, 1, LineUpStep.Big);
        yield return Soon(() => Both(PairThing.SyncAdjust) && m.Layer.Apart.Kept.Near(new LineUpOffset(0.1f, 0f, 0f, 0f)), 4.0);
        e.Check($"set apart by hand in it: her screen has it, and both pages say so ({Says(His(PairThing.SyncAdjust))}; \"{CardOf(a, m).Quiet}\")", e.Came && !CardOf(a, m).Quiet.Contains("Adjust", StringComparison.Ordinal) && ArrowsOf(a, m) is { Both: true, InAnimation: true });
        ArrowsOf(a, m).Reset!();
        yield return Soon(() => Neither(PairThing.SyncAdjust) && m.Layer.Apart.Kept == LineUpOffset.Zero, 4.0);
        e.Check("and with Reset it is on neither", e.Came);
        ArrowsOf(a, m).Nudge!(LineUpAxis.Right, 1, LineUpStep.Big);
        yield return new Wait(() => a.Game.Config.AnimApart is { Count: 1 }, 4.0);

        // Back to a dance: all of what was for two is over, on both.
        a.Click(AloneShuffle, m);
        yield return new Wait(() => a.Playing && a.Words == AloneShuffle && !m.Laid, 6.0);
        yield return Soon(() => Neither(PairThing.Animation) && Neither(PairThing.SyncAdjust) && HandThere(), 6.0);
        e.Check($"a dance again: neither page has an animation or Adjust any more, she is as her game has her, and his hand is still there (\"{CardOf(a, m).Quiet}\")", e.Came && m.Service.State == AnimState.Nothing && a.Layer.Apart.Kept == LineUpOffset.Zero && Both(PairThing.HandsOnSelf));

        // What was kept goes with the next question, before anything plays.
        a.Click(AnimHug, m);
        yield return e.Asked(m);
        yield return Soon(() => Both(PairThing.SyncAdjust), 3.0);
        e.Check($"asked for it once more, how the two were left goes with the question, and both pages say so ({Says(His(PairThing.SyncAdjust))})", e.Came && a.Service.State == AnimState.Waiting);
        a.Stop();
        a.Each = null;
        a.With(() => a.Game.Deformer.LetGo(a.Own.Member, true, 700));
        yield return e.AllHome();
        yield return Soon(() => Enum.GetValues<PairThing>().Skip(1).All(Neither), 6.0);
        e.Check($"and all of it let go neither page has anything (\"{CardOf(a, m).Quiet}\")", e.Came);
    }

    /// <summary> The colours of the two on both screens, in one for adults whose names do not say who gives: the one who chose it has a tile for it, the other one only what came along. </summary>
    private static IEnumerable<Wait> SameColours(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        yield return e.Meet();
        foreach (var wait in e.Begin(a, m, AnimJoined))
            yield return wait;
        var plays = e.Came;
        yield return Evening.For(1.0);
        (bool His, bool Hers) Gives() => (a.Service.Gives(a.Service.Now), m.Service.Gives(m.Service.Now));
        var before = Gives();
        a.With(a.Service.Swap);
        yield return new Wait(() => m.Game.Pairing.Anims.Duet is { Mine: 0 }, 3.0);
        var swapped = e.Came;
        yield return Evening.For(0.5);
        var after = Gives();
        e.Check($"nobody's names say who gives in it, so it is he, by the two bodies, on both screens ({before}), and also with the parts swapped ({after})", plays && swapped && before == (true, false) && after == (true, false));

        // Each picks the other role on Body in the middle of it: his setup says so to her, and both screens follow. The animation goes on as it was.
        PlayRoles.Choose(a.Game.Config.SetupFor(a.Name), PlayRole.Receive);
        PlayRoles.Choose(m.Game.Config.SetupFor(m.Name), PlayRole.Give);
        yield return new Wait(() => Gives() == (false, true), 8.0);
        e.Check($"another role picked on Body in the middle of it: the colours follow on both ({Gives()}), and it goes on with the parts as they were", e.Came && a.Playing && m.Playing && a.Service.Mine(a.Service.Now!) == 1);
        a.Stop();
        yield return e.AllHome();
    }

    /// <summary> He has a companion out and she stands by: with it he plays one for two, sets it apart by hand, and dances with it. She sees none of that, and the page says so. His own hand she sees all along. </summary>
    private static IEnumerable<Wait> WithTheCompanion(Evening e)
    {
        var (a, m) = (e.Aria, e.Mira);
        const string Lina = "Lina Faye";
        a.Game.Config.Companions = [new CompanionConfig { Name = Lina }];
        a.Game.Companions.Pretend = new Dictionary<string, CompanionView> { [Lina] = Following };
        var home = a.At + new Vector3(-1.2f, 0f, 0.5f);
        var lina = a.Game.Add(Lina, AnimFake(AnimBones(801, false), home, 90f), SetupSource.Debug);
        lina.Member.FromCompanion = true;
        a.Game.Seat(lina, 5, 1005);
        (lina.Member.Runtime.Race, lina.Member.Address) = (801, 0x15000);
        a.Game.Config.SetupFor(Lina).Hugs = false;
        a.Game.Config.ActsOnSelf = true;
        PartTemplates.Set(a.Game.Config.SetupFor(a.Name), PartTemplates.Waist, true);
        var (steer, with) = (new Steering(), new WithYou());
        steer.Place(home, MathF.PI / 2f);
        var held = 0;
        a.Each = dt =>
        {
            with.Step(a.Game.Companions.WithYouNow == Lina, steer, a.At, a.Yaw * MathF.PI / 180f, dt);
            lina.Character.Place(steer.Position, steer.Facing * 180f / MathF.PI, 1f);
            lina.Member.Steered(false);
            if (held > 0)
                a.Game.Deformer.HoldOn(a.Own.Member, true, held, Vector2.Zero, Vector3.Zero);
        };
        yield return e.Meet();
        AddAlone(LibraryOf(a.Service), AloneRoot(a));
        yield return Evening.For(0.6);
        a.With(() => a.Game.Deformer.AskAct(a.Own.Member, true, a.Own.Member, "Right side of the waist", ActKind.Hold, held = 800, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero));

        PairCard His() => CardOf(a, m);
        bool OnlyTheHand() => His() is var card && card[PairThing.HandsOnSelf].To.State == WayState.Went && !card[PairThing.Animation].On && !card[PairThing.SyncAdjust].On && Vector3.Distance(HandAt(a, a), HandAt(m, a)) < 0.02f && !m.EverLaid;
        a.With(() =>
        {
            a.Service.Pick(a.Service.People.First(p => p.Name == Lina));
            a.Service.Play(a.Tile(AnimHug));
        });
        yield return new Wait(() => a.Playing && a.Layer.With == Lina && lina.Editor.Laid, 6.0);
        var plays = e.Came;
        a.With(() => a.Game.Plugin.Tools.ViewOf(a.Game.Plugin.Tools.Who(Lina)).LineUp.Nudge!(LineUpAxis.Right, 1, LineUpStep.Big));
        yield return Evening.For(2.0);
        e.Check($"with his companion, set 10 cm apart ({a.Layer.Apart.Kept}): she sees only his own hand, and the page says just that (\"{His().Quiet}\")", plays && a.Playing && a.Layer.Apart.Kept.Near(new LineUpOffset(0f, 0.1f, 0f, 0f)) && OnlyTheHand());

        a.With(() => a.Service.Play(a.Tile(AloneShuffle)));
        yield return new Wait(() => a.Playing && a.Words == AloneShuffle && lina.Editor.Laid && a.Layer.With.Length == 0, 6.0);
        plays = e.Came;
        yield return new Wait(() => m.Partner.Editor.Laid, 12.0);
        e.Check($"then a dance with it, each on their own spot ({Vector3.Distance(lina.Character.WorldNow("n_root"), home) * 1000f:F0} mm off): that she sees, and his own hand (\"{His().Quiet}\")",
            plays && a.Playing && lina.Editor.Laid && Vector3.Distance(lina.Character.WorldNow("n_root"), home) < 1e-3f && a.Layer.Apart.Kept == LineUpOffset.Zero
                && His() is var seen && seen[PairThing.Animation] is { Name: "Solo or dance", To.Word: "plays" } && seen[PairThing.HandsOnSelf].To.State == WayState.Went && m.Partner.Editor.Laid);

        // Now with her: the companion is let go of, and what was set with it is there with her too, as it is kept for the animation and not for whoever it was with.
        a.Click(AnimHug, m);
        yield return e.Asked(m);
        m.Press("Accept");
        yield return e.BothPlay();
        yield return Evening.For(1.0);
        e.Check($"then the same with her: set as it was with the companion on both screens ({m.Layer.Apart.Kept}), both pages say so, and the companion is as the game has it",
            a.Playing && m.Playing && m.Layer.Apart.Kept.Near(new LineUpOffset(0f, 0.1f, 0f, 0f)) && His()[PairThing.SyncAdjust].To.State == WayState.Went && CardOf(m, a)[PairThing.SyncAdjust].From.State == WayState.Went && !lina.Editor.Laid && lina.Character.PoseIsUntouched(out _));
        a.Stop();
        yield return e.AllHome();
        held = 0;
    }
}
