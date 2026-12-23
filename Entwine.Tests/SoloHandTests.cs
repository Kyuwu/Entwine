using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The user's own hand in a round alone: it goes on by itself, as fast as the pace, at private places that are there for that hand only. </summary>
internal static class SoloHandTests
{
    private static int serial = 881000;

    public static void Run(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            TheRhythm(t, fps);
            OnAShaft(t, fps);
        }

        Fingers(t);
        ClosedPlaces(t);
        ComesBackSoftly(t);
        RestsAgain(t);
        NobodyKeptOut(t);
        NoneShown(t);
        SomebodyElse(t);
        NoOther(t);
    }

    /// <summary> How long a stroke takes at a tempo, and the most the hand's way jumps in a frame as the tempo changes in the middle of one. </summary>
    private static void TheRhythm(T t, float fps)
    {
        var dt = 1f / fps;
        float Period(float tempo)
        {
            var hold = new HoldRhythm();
            var (ups, first, last, was) = (0, 0f, 0f, 0f);
            for (var k = 0; k < (int)(60f * fps); k++)
            {
                hold.Show(0.08f, dt, on: true, usual: true);
                hold.Step(dt, tempo);
                if (k > 3f * fps && was < 0f && hold.Offset >= 0f)
                    (ups, first, last) = (ups + 1, ups == 0 ? k * dt : first, k * dt);
                was = hold.Offset;
            }

            return ups > 1 ? (last - first) / (ups - 1) : 0f;
        }

        var (one, two, half, still) = (Period(1f), Period(2f), Period(0.5f), Period(0.25f));
        t.Check($"solo hand at {fps:F0} fps: a hold never shown a rhythm goes at {one:F2} s a stroke, at twice the pace {two:F2}, at half {half:F2}, in the pulses {still:F2}",
            MathF.Abs(one - HoldRhythm.UsualPeriod) < 0.06f && MathF.Abs(two - one / 2f) < 0.06f && MathF.Abs(half - one * 2f) < 0.12f && MathF.Abs(still - one * 4f) < 0.35f);
        t.Check($"solo hand at {fps:F0} fps: however fast the pace, never quicker than a hand goes ({Period(3f):F2} s)", Period(3f) >= HoldRhythm.PeriodLeast * 0.9f);

        var changes = new HoldRhythm();
        var (jump, before, steady) = (0f, 0f, 0f);
        for (var k = 0; k < (int)(40f * fps); k++)
        {
            changes.Show(0.08f, dt, on: true, usual: true);
            changes.Step(dt, (k / (int)(1.7f * fps)) % 2 == 0 ? 2f : 0.25f);
            jump = MathF.Max(jump, MathF.Abs(changes.Offset - before) / dt);
            before = changes.Offset;
            steady = MathF.Max(steady, MathF.PI * 1.1f * HoldRhythm.UsualLength / (HoldRhythm.UsualPeriod / 2f) * 1.1f);
        }

        t.Check($"solo hand at {fps:F0} fps: the pace changed in the middle of a stroke, the hand never goes faster than its strokes do ({jump:F2} m/s, {steady:F2} at the most)", jump <= steady);

        var plain = new HoldRhythm();
        for (var k = 0; k < (int)(5f * fps); k++)
        {
            plain.Show(0.08f, dt, on: true);
            plain.Step(dt);
        }

        t.Check($"solo hand at {fps:F0} fps: outside a round alone a hold never shown a rhythm stays still, as ever", !plain.Going && plain.Offset == 0f);
    }

    private static (World World, Member Me, HandState Hand) Scene(FakeCharacter body, bool every = true)
    {
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = world.Engine.AllowSelfActs = world.Engine.AllowAdult = true;
        var me = world.Add(body, "One");
        me.IsLocal = true;
        foreach (var template in PartTemplates.Spots)
            PartTemplates.Set(me.Setup, template.Id, every);
        world.Run(3);
        return (world, me, StrokeTests.HandOf(me, right: true));
    }

    private static ActAsk Hold(Member target, SpotState spot) => new() { Serial = ++serial, Kind = ActKind.Hold, Target = target, Spot = spot, Strength = 1f };

    private static void Keep(World world, ActAsk ask, float seconds, float fps, Action? each = null)
    {
        for (var k = 0; k < (int)(seconds * fps); k++)
        {
            ask.Quiet = 0f;
            world.Frame(1f / fps);
            each?.Invoke();
        }
    }

    private static void OnAShaft(T t, float fps)
    {
        using var body = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        var (world, me, hand) = Scene(body);
        var shaft = me.Spots.First(s => s.IsShaft);
        var ask = hand.Asked = Hold(me, shaft);
        Keep(world, ask, 2f, fps);
        var rests = LinkEngine.SoloBy(me, me);
        world.Engine.SelfPaced = true;
        Keep(world, ask, 2f, fps);
        var strokes = LinkEngine.SoloBy(me, me);

        (float Speed, float Low, float High, float Jerk) Watch(float tempo, float seconds)
        {
            // The first moment is still on its way there.
            me.Tempo = tempo;
            Keep(world, ask, 0.7f, fps);
            var (speed, low, high, jerk, last, was) = (0f, float.MaxValue, float.MinValue, 0f, hand.ShownGripWorld, 0f);
            Keep(world, ask, seconds, fps, () =>
            {
                var now = Vector3.Distance(hand.ShownGripWorld, last) * fps;
                (speed, last) = (MathF.Max(speed, now), hand.ShownGripWorld);
                jerk = MathF.Max(jerk, MathF.Abs(now - was) * fps);
                was = now;
                if (hand.Act is { } act)
                    (low, high) = (MathF.Min(low, act.ShaftS), MathF.Max(high, act.ShaftS));
            });
            return (speed, low, high, jerk);
        }

        var usual = Watch(1f, 4f);
        var fast = Watch(2f, 4f);
        var slow = Watch(0.25f, 5f);
        t.Check($"solo hand at {fps:F0} fps, on one's own shaft: it rests until the round, then strokes by itself ({rests.Does}, {strokes.Does}); {(usual.High - usual.Low) * 100f:F1} cm at up to {usual.Speed * 100f:F0} cm/s, "
                + $"{fast.Speed * 100f:F0} at twice the pace, {slow.Speed * 100f:F0} in the pulses",
            rests is { Does: SoloHand.Rests, Penis: true, Own: true, Right: true } && strokes is { Does: SoloHand.Strokes, Penis: true, Own: true } && usual.High - usual.Low > 0.02f
            && fast.Speed > 1.4f * usual.Speed && slow.Speed < 0.45f * usual.Speed && hand.Act is { Phase: ActPhase.Held });

        world.Engine.SelfPaced = false;
        me.Tempo = 1f;
        hand.Asked = null;
        world.Run(120);
        t.Check($"solo hand at {fps:F0} fps: let go, nothing is at it any more", LinkEngine.SoloBy(me, me).Does == SoloHand.None);
    }

    private static void Fingers(T t)
    {
        using var body = StrokeTests.Actor(Vector3.Zero, 0f);
        var (world, me, hand) = Scene(body);
        me.Surface = new BodySurface { ShaftHidden = true };
        world.Run(2);
        var crotch = me.Spots.First(spot => spot.Setup.Template == PartTemplates.Crotch);
        var ask = hand.Asked = Hold(me, crotch);
        ask.On = new Vector2(0f, 0.07f);
        Keep(world, ask, 2f, 60f);

        // Held high the fingers rub in front, none of them in: that is the hand at it as much as two fingers in are.
        var rubs = LinkEngine.SoloBy(me, me);
        var (rubIn, rubLocked, rubDeep, rubHeld) = (hand.Act?.FingerIn ?? -1f, hand.Act?.FingerLocked ?? true, hand.Act?.FingerDepth ?? -1f, (hand.Act?.FingerHeld ?? 0f) * 100f);
        t.Check($"solo hand: fingers that rub in front, held {rubHeld:F1} cm above the clitoris with none in ({rubIn:F2}, locked {rubLocked}, {rubDeep * 100f:F1} cm deep), count as playing ({rubs.Does}): the user's own held hand is at it ({rubs.Holds})",
            rubs is { Does: SoloHand.Fingers, Penis: false, Own: true, Holds: true } && rubIn == 0f && !rubLocked && rubDeep == 0f && rubHeld > 0.5f);

        // Fingertips that have not got there for a while are not felt: such a hand only rests.
        if (hand.Act is { } falls)
        {
            falls.FingerShortSaid = true;
            var rests = LinkEngine.SoloBy(me, me);
            falls.FingerShortSaid = false;
            t.Check($"solo hand: a hand whose fingertips have not got there only rests ({rests.Does}), and that is not the hand at it ({rests.Holds})", rests is { Does: SoloHand.Rests, Holds: false });
        }

        ask.On = new Vector2(0f, -0.02f);
        Keep(world, ask, 2f, 60f);
        var plays = LinkEngine.SoloBy(me, me);
        float Clock(float tempo)
        {
            me.Tempo = tempo;
            var from = hand.Act?.FingerClock ?? 0f;
            Keep(world, ask, 2f, 60f);
            return (hand.Act?.FingerClock ?? 0f) - from;
        }

        var (usual, fast, slow) = (Clock(1f), Clock(2f), Clock(0.25f));
        t.Check($"solo hand: fingers between one's own legs count as playing ({plays.Does}) and go by the pace: in two seconds {usual:F2} s of their moves, {fast:F2} at twice the pace, {slow:F2} in the pulses",
            plays is { Does: SoloHand.Fingers, Penis: false, Own: true } && MathF.Abs(usual - 2f) < 0.05f && MathF.Abs(fast - 4f) < 0.1f && MathF.Abs(slow - 0.5f) < 0.05f);

        // A hand on the belly is none of it.
        hand.Asked = null;
        world.Run(200);
        var belly = me.Spots.First(s => s.Setup.Template == PartTemplates.Belly);
        ask = hand.Asked = Hold(me, belly);
        Keep(world, ask, 2f, 60f);
        t.Check($"solo hand: a hand on one's own belly ({hand.Act?.Phase}) is none of it", hand.Act is { Phase: ActPhase.Held } && LinkEngine.SoloBy(me, me).Does == SoloHand.None);
    }

    /// <summary> A body with its private places closed to others: in a round alone they are there for its own hands, for nobody else's, and gone again after. </summary>
    private static void ClosedPlaces(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.5f), 180f);
        var (world, me, hand) = Scene(one, every: false);
        var pair = world.Add(two, "Two");
        pair.Kin = Kin.Pair;
        world.Run(3);
        var none = me.Spots.Count(s => s.Setup.Template is PartTemplates.Shaft or PartTemplates.Crotch);
        me.OwnPlaces = world.Engine.SelfPaced = true;
        world.Run(3);
        var there = me.Spots.Count(s => s.Setup.Template is PartTemplates.Shaft or PartTemplates.Crotch);
        var shaft = me.Spots.FirstOrDefault(s => s.IsShaft);
        var saved = (me.Setup.Spots ?? []).Count(s => s.Template is PartTemplates.Shaft or PartTemplates.Crotch);
        ActAsk? ask = null;
        if (shaft != null)
        {
            ask = hand.Asked = Hold(me, shaft);
            Keep(world, ask, 2f, 60f);
        }

        var holds = hand.Act is { Phase: ActPhase.Held };
        var theirs = StrokeTests.HandOf(pair, right: true);
        if (shaft != null)
            theirs.Asked = Hold(me, shaft);
        for (var k = 0; k < 30 && ask != null; k++)
        {
            ask.Quiet = 0f;
            if (theirs.Asked != null)
                theirs.Asked.Quiet = 0f;
            world.Frame();
        }

        var kept = theirs.Act == null && theirs.Refused == "not allowed there";
        theirs.Asked = null;
        me.OwnPlaces = world.Engine.SelfPaced = false;
        if (ask != null)
            Keep(world, ask, 2f, 60f);
        t.Check($"solo hand: private places closed to others ({none} there) are there in a round alone ({there}) for the own hand ({holds}), for no other (\"{theirs.Refused}\"), not in the setup ({saved}), and gone after it ({me.Spots.Count(s => s.IsShaft)})",
            none == 0 && there >= 1 && saved == 0 && holds && kept && !me.Spots.Exists(s => s.IsShaft) && hand.Act is null or { Phase: ActPhase.Return });
    }

    /// <summary> Somebody else's hand at the user's own place counts, as theirs, and never goes by the user's pace. </summary>
    private static void SomebodyElse(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.42f), 180f);
        var (world, me, _) = Scene(one);
        var pair = world.Add(two, "Two");
        pair.Kin = Kin.Pair;
        world.Run(3);
        PartTemplates.SetOffered(me.Setup, PartTemplates.Shaft, true);
        world.Run(2);
        var shaft = me.Spots.First(s => s.IsShaft);
        var theirs = StrokeTests.HandOf(pair, right: true);
        var ask = theirs.Asked = Hold(me, shaft);
        world.Engine.SelfPaced = true;
        me.Tempo = 2f;
        Keep(world, ask, 3f, 60f);
        var does = LinkEngine.SoloBy(pair, me);
        t.Check($"solo hand: somebody else's hand on it is theirs ({does.Does}, own {does.Own}), and goes on as they have it ({theirs.Act?.Keeps.Going})",
            does is { Does: SoloHand.Rests, Own: false, Penis: true } && theirs.Act is { Phase: ActPhase.Held, Keeps.Going: false } && LinkEngine.SoloBy(me, me).Does == SoloHand.None);
    }

    /// <summary> Who is together with whom, either way round, and which side a climax alone takes. </summary>
    private static void NoOther(T t)
    {
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.36f), 180f);
        var (world, a, b) = SceneKit.FieldScene(one, two);
        (a.Setup.Hugs, b.Setup.Hugs, a.Setup.Holding, b.Setup.Holding) = (false, false, false, false);
        foreach (var limb in a.Setup.Hands!.Concat(b.Setup.Hands!))
            limb.Touch = false;
        world.Run(60);
        var apart = LinkEngine.AreTogether(a, b);
        (a.Setup.Hugs, b.Setup.Hugs) = (true, true);
        world.Run(120);
        var (hug, back) = (LinkEngine.AreTogether(a, b), LinkEngine.AreTogether(b, a));
        t.Check($"solo hand: two who stand close are not together yet ({!apart}); in a hug they are, seen from either ({hug}, {back})", !apart && hug && back);

        using var with = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var without = FakeCharacter.WithSockets(new Vector3(0f, 0f, 3f), 180f);
        var own = new World();
        var (penis, pussy) = (own.Add(with, "Aria"), own.Add(without, "Brio"));
        pussy.Setup.Plugs = [];
        own.Run(3);
        t.Check("solo hand: alone the climax is the penis's for who has one and no more, the other side's for who has that, whatever is picked",
            LinkEngine.GivesAlone(penis, false) && LinkEngine.GivesAlone(penis, true) && !LinkEngine.GivesAlone(pussy, false) && !LinkEngine.GivesAlone(pussy, true));
    }

    /// <summary> The round is over with the hand at a place that was there for it only: the arm goes back as from any other, in no single jump, and the place goes after it. </summary>
    private static void ComesBackSoftly(T t)
    {
        foreach (var open in new[] { true, false })
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            var (world, me, hand) = Scene(one, every: open);
            me.OwnPlaces = world.Engine.SelfPaced = true;
            world.Run(3);
            var ask = hand.Asked = Hold(me, me.Spots.First(s => s.IsShaft));
            Keep(world, ask, 2f, 60f);
            var held = hand.Act is { Phase: ActPhase.Held };
            me.OwnPlaces = world.Engine.SelfPaced = world.Engine.AllowSelfActs = false;
            var (was, most, frames) = (one.Now("j_te_r").Pos, 0f, 0);
            for (var k = 0; k < 120; k++)
            {
                world.Frame();
                var now = one.Now("j_te_r").Pos;
                most = MathF.Max(most, Vector3.Distance(now, was));
                was = now;
                if (hand.Act != null)
                    frames++;
            }

            t.Check($"solo hand: the round ends with the hand ({held}) at a place {(open ? "of its setup" : "closed to others")}: it goes back in {frames} frames, {most * 100f:F1} cm in one at the most, and {(open ? "nothing is left" : "the place is gone")} ({me.Spots.Count(s => s.IsShaft)})",
                held && frames > 5 && most < 0.05f && hand.Act == null && me.Spots.Exists(s => s.IsShaft) == open);
        }
    }

    /// <summary> A hand that only rested somewhere goes on by itself in a round alone, and rests again after it; one that was shown a rhythm keeps that. </summary>
    private static void RestsAgain(T t)
    {
        var rests = new HoldRhythm();
        void Hold(ref HoldRhythm rhythm, float seconds, bool usual)
        {
            for (var k = 0; k < (int)(seconds * 60f); k++)
            {
                rhythm.Show(0.05f, 1f / 60f, on: true, usual);
                rhythm.Step(1f / 60f);
            }
        }

        Hold(ref rests, 1f, usual: false);
        var before = rests.Going;
        Hold(ref rests, 2f, usual: true);
        var during = rests.Going;

        // Let go of at the far end of a stroke, where the way back is longest.
        while (MathF.Abs(rests.Offset) < 0.03f)
            Hold(ref rests, 1f / 60f, usual: true);
        var (most, at) = (0f, rests.Offset);
        for (var k = 0; k < 120; k++)
        {
            Hold(ref rests, 1f / 60f, usual: false);
            (most, at) = (MathF.Max(most, MathF.Abs(rests.Offset - at)), rests.Offset);
        }

        t.Check($"solo hand: one that rested ({!before}) goes on by itself in a round alone ({during}) and rests again after it ({!rests.Going}, {MathF.Abs(rests.Offset) * 1000f:F1} mm off), at most {most * 1000f:F1} mm a frame on the way", !before && during && !rests.Going && rests.Weight == 0f && rests.Offset == 0f && most < 0.012f);

        var shown = new HoldRhythm();
        for (var k = 0; k < 180; k++)
        {
            shown.Show(0.05f + 0.02f * MathF.Sin(k / 60f * MathF.Tau), 1f / 60f, on: true);
            shown.Step(1f / 60f);
        }

        Hold(ref shown, 1f, usual: true);
        var period = shown.Period;
        Hold(ref shown, 1f, usual: false);
        t.Check($"solo hand: one that was shown a rhythm ({period:F2} s) keeps it through the round and after ({shown.Period:F2} s, goes on {shown.Going})", period > 0.5f && shown.Period == period && shown.Going);
    }

    /// <summary> A body with the bones for a penis and none shown comes from the other side alone, where it has that; with one shown, or with no other side, from it. </summary>
    private static void NoneShown(T t)
    {
        using var both = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        var world = new World();
        var (a, b) = (world.Add(both, "Both"), world.Add(one, "One"));
        world.Run(3);
        var bones = b.Plugs.Find(p => p.Found)!;
        a.Plugs.Add(bones);
        var shown = LinkEngine.GivesAlone(a, false);
        b.Surface = new BodySurface { ShaftHidden = true };
        var hidden = LinkEngine.GivesAlone(a, false);
        var alone = LinkEngine.GivesAlone(b, false);
        a.Plugs.Remove(bones);
        t.Check($"solo hand: a penis that is shown gives ({shown}); one that is not leaves it to the other side ({!hidden}), and stays with a body that has no other ({alone})", shown && !hidden && alone);
    }

    /// <summary> With one that takes no part in its arms a body is out of it too: its own hand comes off, and does not go there again. </summary>
    private static void NobodyKeptOut(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        var (world, me, hand) = Scene(one);
        me.OwnPlaces = world.Engine.SelfPaced = true;
        world.Run(3);
        var ask = hand.Asked = Hold(me, me.Spots.First(s => s.IsShaft));
        Keep(world, ask, 2f, 60f);
        var held = hand.Act is { Phase: ActPhase.Held };
        me.KeptOut = KeptOut.With;
        Keep(world, ask, 2f, 60f);
        var off = hand.Act == null;
        Keep(world, hand.Asked = Hold(me, me.Spots.First(s => s.IsShaft)), 0.2f, 60f);
        var edge = new Member(CharacterSetup.CreateDefault("Edge"), "Edge");
        var (flips, wasThen) = (0, KeptOut.No);
        for (var k = 0; k < 180; k++)
        {
            // Now in reach, now not, ten times a second; and gone for good after two seconds.
            edge.SeeKeptOut(k < 120 && k / 6 % 2 == 0 ? KeptOut.With : KeptOut.No, 1f / 60f);
            flips += edge.KeptOut != wasThen ? 1 : 0;
            wasThen = edge.KeptOut;
        }

        t.Check($"solo hand: one that comes and goes at the edge of a reach counts all the while, and is gone a second after ({flips} changes, {edge.KeptOut})", flips == 2 && edge.KeptOut == KeptOut.No);
        t.Check($"solo hand: with one that takes no part in the user's arms their hand ({held}) comes off ({off}) and does not go there again (\"{hand.Refused}\")", held && off && hand.Act == null && hand.Refused == "adults only");
    }
}
