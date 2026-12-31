using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> What shows of petting and holding with the mouse: a bead on each limb that can go, a pad on the skin where it goes, a stem between the two. </summary>
internal sealed partial class ActInput
{
    private static float S => Theme.Scale;

    /// <summary> How many points the edge of a pad has, and a stem that bows. </summary>
    private const int PadSteps = 20, StemSteps = 16;

    /// <summary> A pad is as wide as the palm that goes there: its size as a share of the palm's length, and the least and most, in metres. </summary>
    private const float PadShare = 0.55f, PadLeast = 0.028f, PadMost = 0.05f;

    /// <summary> How far the edge of a pad is moved to lie on the real skin, at the most, in metres on a body of usual size. </summary>
    private const float PadOnSkin = 0.03f;

    /// <summary> The pad of a limb that stays, and the track of a pet's strokes, as shares of a pad's size. </summary>
    private const float PinShare = 0.67f, StrokeShare = 0.6f;

    /// <summary> How strongly a pad is filled: waiting, pressed, holding at rest and at full pull, and sliding fast. </summary>
    private const float WaitFill = 0.22f, PressedFill = 0.5f, HoldFill = 0.32f, HoldFullFill = 0.55f, SlideFill = 0.18f;

    /// <summary> How long things show, in seconds: a pet's tail, a landing, a pet that fell short, a hold the engine let go, a refusal, and the spring as a hold begins. </summary>
    private const double TrailFor = 0.12, LandFor = 0.35, MissFor = 0.4, BreakFor = 0.25, RefusedFor = 1.2, SpringFor = 0.25;

    private const int TrailMost = 10;

    /// <summary> How fast the dashes of a stem run toward the pad, in metres a second on the skin. </summary>
    private const float StemPace = 0.12f;

    private static readonly FontAwesomeIcon PinIcon = FontAwesomeIcon.Thumbtack, FootIcon = FontAwesomeIcon.ShoePrints, SlapIcon = FontAwesomeIcon.HandPaper;

    /// <summary> What the marks keep of one hand or foot of the user from frame to frame. </summary>
    private sealed class LimbMarks
    {
        public readonly Vector3[] Trail = new Vector3[TrailMost];
        public readonly double[] TrailAt = new double[TrailMost];
        public int TrailNext;

        /// <summary> The press this limb last went by: its number, and where it was for. </summary>
        public int AskedSerial = int.MinValue;
        public Member? AskedOn;
        public SpotState? AskedSpot;
        public Vector3 AskedAt, AskedOut;

        /// <summary> That press was on a thing, or on a limb of the user's own: its pad lies flat, on no body. </summary>
        public bool AskedThing;

        /// <summary> It held last frame, since when, and where its pad was: for what shows as the engine lets go. </summary>
        public bool Holding;
        public double HeldSince;
        public Vector3 PadAt, PadOut;
        public float PadSize;

        public double BrokeAt = -10.0, MissAt = -10.0, RefusedAt = -10.0;
        public bool BrokePinned;
        public Vector3 BrokeWorld, BrokeOut;
        public float BrokeSize;
        public int MissSerial = int.MinValue, RefusedSerial = int.MinValue;
        public Vector3 MissFrom, MissTo, MissOut;
        public string RefusedWord = string.Empty;
    }

    /// <summary> The mark of a limb that stays, as it shows: for a press on it. </summary>
    private readonly record struct PinShown(KeptHold Hold, Vector2 At, float Pixels);

    private readonly LimbMarks[] limbs = [new(), new(), new(), new()];

    /// <summary> The body whose skin the marks asked for last frame, and where the hover stem's dashes have run to. </summary>
    private SceneMember? lastMarkBody;
    private float stemRun;
    private double stemSeen;
    private readonly List<PinShown> pins = new();
    private readonly List<Doing> planned = new(), plannedToo = new();
    private readonly Vector3[] padWorld = new Vector3[PadSteps];
    private readonly Vector2[] padAt = new Vector2[PadSteps];
    private readonly Vector2[] stemAt = new Vector2[StemSteps + 1];
    private readonly float[] stemFar = new float[StemSteps + 1];

    /// <summary> This frame's colours: the user's own, somebody else's, a limb that stays, and what cannot be. </summary>
    private Vector4 mineTone, otherTone, keptTone, cannotTone;

    /// <summary> This frame: the bead of the right or left of the two is dimmed, or shows as one that stays. </summary>
    private bool dimRight, dimLeft, keptRight, keptLeft;

    private static int LimbIndex(bool right, bool foot) => (foot ? 2 : 0) + (right ? 1 : 0);

    private static uint Dark(float alpha) => ImGui.GetColorU32(new Vector4(0f, 0f, 0f, Math.Clamp(0.55f * alpha, 0f, 1f)));

    private static float Mix(float from, float to, float share) => from + (to - from) * Math.Clamp(share, 0f, 1f);

    /// <summary> How large the pad of a hand is, in metres from its middle; for a foot, half as wide as the sole. </summary>
    private static float PadSize(HandState hand)
        => hand.Foot ? MathF.Max(LinkEngine.FootWidth(hand) * 0.5f, 0.02f) : Math.Clamp(hand.PalmLength * PadShare, PadLeast, PadMost);

    /// <summary> Everything that shows of petting and holding this frame, with the scene's gate held. With the marks off, nothing. </summary>
    private void DrawMarks(ImDrawListPtr list, int mode, Vector2 mouse)
    {
        var deformer = plugin.Deformer;
        var config = plugin.Configuration;
        var how = config.ActRings;
        var over = overPat.Found ? overPat : overHold;
        pins.Clear();
        (dimRight, dimLeft, keptRight, keptLeft) = (false, false, false, false);

        // The body under the mouse has its bones taken at the end of the next step, so a pad can lie on its real skin.
        // On the frame it is first named its skin is not there yet: the pad waits that one frame rather than jump onto it.
        var named = how == 0 || mode == 0 ? null : press != null ? (press.Thing ? null : press.Owner) : over.Found ? over.Body.Owner : null;
        deformer.MarkSkinOf(named);
        var fresh = !ReferenceEquals(named, lastMarkBody);
        lastMarkBody = named;
        if (!config.Works || deformer.LastStepAt == 0 || Environment.TickCount64 - deformer.LastStepAt > StaleAfterMs)
            return;

        // Nothing is drawn then, but a limb that stays is still picked up and clicked off where it is.
        if (how == 0)
        {
            if (mode != 0 && mine != null)
                UnseenPins(mine.Runtime);
            return;
        }

        var now = ImGui.GetTime();
        (mineTone, otherTone, keptTone, cannotTone) = (Theme.Pink, Theme.Blue, Theme.Lilac, Theme.Warn);
        Landings(list, deformer);

        // Feet chosen and nothing under the mouse for them: their sign beside it, as the soles are seldom in view.
        if (mode != 0 && withFeet && press == null && !over.Found && !overThing.Found && limbUnder == null)
            Sign(list, FootIcon, mouse + new Vector2(20f, 14f) * S, mineTone, 0.55f, 0.75f);

        var me = Holder(playAs);
        if (me is not { Present: true })
            return;

        var on = mode != 0 && mine != null;
        if (on && how == 2)
            Places(list);
        if (on)
            Others(list, deformer, me);

        var mineLimbs = me.Runtime.Limbs;
        for (var i = 0; i < mineLimbs.Count; i++)
            DrawLimb(list, mineLimbs[i], on, mouse, now);

        if (!on)
            return;

        // Over your own free limb nothing is drawn: a press there picks it up, as on its mark.
        var pinned = PinUnder(mouse) != null;
        if (press == null && over.Found && !fresh && !pinned && !PetsThere(mineLimbs, over.World))
            Hover(list, over, mode, now);
        else if (press == null && overThing.Found && !pinned)
            HoverThing(list, now);

        // Dragged where the limb does not get to: it waits where it last was, and the spot under the mouse says why.
        if (press is { Thing: true, MissWhy: { } missed })
            ThingPad(list, press.Hands[0].Right ? rightHand : leftHand, press.MissSpot, missed, 0f, out _, out _);

        Bead(list, rightHand, dimRight, keptRight, now);
        Bead(list, leftHand, dimLeft, keptLeft, now);
        DrawTug(list);
    }

    /// <summary> True while a pet of the user's own is under way right at a point: its marks are there, so the mouse's own wait. </summary>
    private static bool PetsThere(List<HandState> mineLimbs, Vector3 at)
    {
        foreach (var hand in mineLimbs)
        {
            if (hand.Act is { Kind: not ActKind.Hold, Phase: ActPhase.Out or ActPhase.Down or ActPhase.Stroke } act && Vector3.DistanceSquared(act.Point, at) < 0.08f * 0.08f)
                return true;
        }

        return false;
    }

    /// <summary> An icon with its middle on a point, over a dark copy. </summary>
    private static void Sign(ImDrawListPtr list, FontAwesomeIcon icon, Vector2 at, Vector4 tone, float alpha, float times)
    {
        Ui.IconAt(list, icon, at + Vector2.One, Dark(1.5f * alpha), times);
        Ui.IconAt(list, icon, at, Theme.U32(tone, alpha), times);
    }

    /// <summary> The mark of a limb that stays under the mouse, if any: the nearest. </summary>
    private PinShown? PinUnder(Vector2 mouse)
    {
        PinShown? found = null;
        var best = float.MaxValue;
        foreach (var pin in pins)
        {
            var away = Vector2.Distance(mouse, pin.At);
            if (away <= pin.Pixels && away < best)
                (found, best) = (pin, away);
        }

        return found;
    }

    /// <summary> A press has begun: each of its limbs remembers where it was for, for the pad while the button is down and for what shows if the engine says no. </summary>
    private void Pressed(Press started)
    {
        var over = overPat.Found ? overPat : overHold;
        if (!over.Found)
            return;

        foreach (var doing in started.Hands)
        {
            var limb = limbs[LimbIndex(doing.Right, started.Feet)];
            Goal(over, doing, started.PatTwin ?? started.TwinSpot, out var spot, out var at, out var facing);
            (limb.AskedSerial, limb.AskedOn, limb.AskedSpot, limb.AskedAt, limb.AskedOut, limb.AskedThing) = (doing.Serial, over.Body.Owner.Runtime, spot, at, facing, false);
        }
    }

    /// <summary> Where one hand of a press on the place under the mouse goes: that point, the same on the part's other side, or a little aside for two hands on one place. </summary>
    private static void Goal(in Hit over, in Doing doing, SpotState? twin, out SpotState spot, out Vector3 at, out Vector3 facing)
    {
        (spot, at, facing) = (over.Spot, over.World, over.Out);
        if (doing.Mirrored && twin is { Found: true })
        {
            (spot, at, facing) = (twin, twin.WorldPos, twin.WorldOut);
        }
        else if (doing.Aside != 0f)
        {
            LinkEngine.SkinFrame(over.Spot, out var across, out _);
            at += across * doing.Aside;
        }

        if (facing.LengthSquared() < 1e-6f)
            facing = spot.WorldOut;
    }

    /// <summary> Which hand of a press under way this limb is, or -1. </summary>
    private int DoingOf(HandState hand)
    {
        if (press == null || press.Feet != hand.Foot)
            return -1;

        for (var i = 0; i < press.Hands.Count; i++)
        {
            if (press.Hands[i].Right == hand.IsRight)
                return i;
        }

        return -1;
    }

    /// <summary> With the marks off: where a press picks up each limb that stays, or waits for its place on a thing, without drawing any of it. </summary>
    private void UnseenPins(Member me)
    {
        foreach (var hand in me.Limbs)
        {
            if (!hand.Found || !(hand.Foot ? hand.HasPalm : hand.Standard) || PinOf(hand) is not { } hold)
                continue;

            var act = hand.Act is { Kind: ActKind.Hold, Phase: not ActPhase.Return } held ? held : null;
            var (at, facing) = act != null ? (act.Point, act.Normal) : hold.World is { } waits ? (waits.Point, waits.Normal) : (Vector3.Zero, Vector3.Zero);
            if (facing != Vector3.Zero && Marked(act?.World == null ? act?.Spot : null, hand, null, at, facing, PadSize(hand) * PinShare, out var middle, out var pixels, out _))
                pins.Add(new PinShown(hold, middle, pixels));
        }
    }

    /// <summary> Where a limb that stays is picked up, and how far round it; false where it does not show. </summary>
    private bool Marked(SpotState? spot, HandState hand, Member? target, Vector3 at, Vector3 facing, float size, out Vector2 middle, out float pixels, out bool front)
    {
        (pixels, front) = (9f * S, true);
        if (spot is { IsShaft: true })
            return Plugin.GameGui.WorldToScreen(at, out middle, out _);
        if (!Lay(target, spot, hand, at, size, facing, out middle, out pixels, out front))
            return false;

        pixels = MathF.Max(pixels, 9f * S);
        return true;
    }

    /// <summary> The hold that stays of this limb, if it has one. </summary>
    private KeptHold? PinOf(HandState hand)
    {
        foreach (var hold in Staying)
        {
            if (hold.Right == hand.IsRight && hold.Feet == hand.Foot)
                return hold;
        }

        return null;
    }

    /// <summary> One hand or foot of the user: what it is doing, as a pad, and what has just happened to it. </summary>
    private void DrawLimb(ImDrawListPtr list, HandState hand, bool on, Vector2 mouse, double now)
    {
        if (!hand.Found || !(hand.Foot ? hand.HasPalm : hand.Standard))
            return;

        var limb = limbs[LimbIndex(hand.IsRight, hand.Foot)];
        var act = hand.Act;
        var size = PadSize(hand);
        var doing = DoingOf(hand);
        var pin = PinOf(hand);
        var holds = act is { Kind: ActKind.Hold, Phase: not ActPhase.Return };

        // The engine let go of a hold the user still has: its edge flies apart.
        if (limb.Holding && !holds && ((doing >= 0 && press!.Holding) || pin != null))
            (limb.BrokeAt, limb.BrokePinned, limb.BrokeWorld, limb.BrokeOut, limb.BrokeSize) = (now, pin != null, limb.PadAt, limb.PadOut, limb.PadSize);
        if (holds && !limb.Holding)
            limb.HeldSince = now;
        limb.Holding = holds;
        if (now - limb.BrokeAt < BreakFor)
            Break(list, limb, now);

        if (hand.RefusedSerial == limb.AskedSerial && limb.RefusedSerial != limb.AskedSerial)
            (limb.RefusedSerial, limb.RefusedAt, limb.RefusedWord) = (limb.AskedSerial, now, Short(hand.Refused));
        if (now - limb.RefusedAt < RefusedFor && limb.RefusedSerial == limb.AskedSerial && hand.ActSerial != limb.RefusedSerial)
            Refusal(list, limb, size, now);

        if (act is { Kind: not ActKind.Hold, Missed: true } && limb.MissSerial != act.Serial)
            (limb.MissSerial, limb.MissAt, limb.MissFrom, limb.MissTo, limb.MissOut) = (act.Serial, now, hand.ShownGripWorld, act.Point, act.Normal);
        if (now - limb.MissAt < MissFor)
            Miss(list, limb, size, now);

        var bead = Plugin.GameGui.WorldToScreen(hand.ShownGripWorld, out var beadAt, out _);
        if (doing >= 0 && on && !holds && (!press!.Holding || (hand.Asked is { Kind: ActKind.Hold } asking && asking.Serial != hand.ActSerial)))
        {
            Pressing(list, hand, limb, size, bead, beadAt, now);
            return;
        }

        if (act is { Kind: not ActKind.Hold, Phase: ActPhase.Out or ActPhase.Down or ActPhase.Stroke })
        {
            Pet(list, hand, limb, act, size, bead, beadAt, on, now);
            return;
        }

        if (holds)
        {
            // The hold the mouse has now wins over the pin its limb still has from before: that one goes once the button is let go.
            var live = doing >= 0 && press!.Holding && act!.Serial == press.Hands[doing].Serial;
            (limb.PadAt, limb.PadOut, limb.PadSize) = (act!.Point, act.Normal, live || pin == null ? size : size * PinShare);
            if (!on)
                return;

            // A hold on a thing has no body behind it: its pads lie flat where the limb is.
            var (target, spot) = act.World != null ? (null, null) : ((Member?)act.Target, (SpotState?)act.Spot);
            if (live)
                Held(list, hand, limb, act, size, bead, beadAt, now);
            else if (pin != null)
                Pin(list, hand, pin, target, spot, act.Point, act.Normal, size * PinShare, mouse, waits: false);
            else if (doing >= 0)
                Held(list, hand, limb, act, size, bead, beadAt, now);
            return;
        }

        if (pin != null)
        {
            // It waits to come back, as while its place is out of reach: its mark waits on the place; on a thing with why in a word.
            if (on && pin.World is { } thingAt)
            {
                Pin(list, hand, pin, null, null, thingAt.Point, thingAt.Normal, size * PinShare, mouse, waits: true);
                if (hand.RefusedSerial == pin.Serial && Shows(thingAt.Point, out var waitAt))
                    Say(list, waitAt + new Vector2(0f, 16f * S), Short(hand.Refused), cannotTone, 0.8f);
            }
            else if (on && plugin.Deformer.Find(pin.Owner) is { Present: true } owner && SpotOf(owner.Runtime, pin.Place) is { Found: true } place)
            {
                Pin(list, hand, pin, owner.Runtime, place, place.WorldPos, place.WorldOut, size * PinShare, mouse, waits: true);
            }

            return;
        }

        if (hand.Asked is { Kind: not ActKind.Hold } asked && asked.Serial == limb.AskedSerial && limb.AskedSpot is { IsShaft: false }
            && Lay(limb.AskedOn, limb.AskedSpot, hand, limb.AskedAt, size, limb.AskedOut, out _, out _, out var front))
            Shape(list, mineTone, front ? WaitFill : 0.06f, front ? 0.8f : 0.35f, 1.5f * S, dashed: false, front);
    }

    private static SpotState? SpotOf(Member body, string place)
    {
        foreach (var spot in body.Spots)
        {
            if (string.Equals(spot.Setup.Name, place, StringComparison.Ordinal))
                return spot;
        }

        return null;
    }

    /// <summary> The button is down and it is not a hold yet: the pad fills and tightens, and the stem stays. </summary>
    private void Pressing(ImDrawListPtr list, HandState hand, LimbMarks limb, float size, bool bead, Vector2 beadAt, double now)
    {
        if (limb.AskedThing)
        {
            if (limb.AskedSerial == press!.Hands[DoingOf(hand)].Serial)
                PressingThing(list, hand, limb, size, bead, beadAt, now);
            return;
        }

        if (limb.AskedSpot is not { } spot || limb.AskedOn is not { } target || limb.AskedSerial != press!.Hands[DoingOf(hand)].Serial)
            return;

        var share = press.Holding ? 1f : (float)Math.Clamp((now - press.At) / Gesture.TapWithin, 0.0, 1.0);
        var (at, facing) = (limb.AskedAt, limb.AskedOut);
        if (spot.IsShaft)
        {
            if (!ShaftMark(list, spot, mineTone, Mix(0.7f, 1f, share), dashed: false) || !Plugin.GameGui.WorldToScreen(at, out var point, out _))
                return;

            Dot(list, point, mineTone, 4f * S);
            if (bead)
                Stem(list, beadAt, point, mineTone, 0.35f, 1.2f * S, 0.15f, (float)now * 60f * S);
            return;
        }

        plugin.Deformer.MarkOnSkin(target, spot, hand, at, ref facing, out at);
        if (!Lay(target, spot, hand, at, size * Mix(1f, 0.85f, share), facing, out var middle, out var pixels, out var front))
            return;

        Shape(list, mineTone, Mix(WaitFill, PressedFill, share) * (front ? 1f : 0.3f), front ? 0.85f : 0.4f, 1.5f * S, dashed: false, front);
        if (bead)
            Stem(list, beadAt, Short(beadAt, middle, pixels), mineTone, 0.35f, 1.2f * S, 0.15f, (float)now * 60f * S);
    }

    /// <summary> A pet on its way and on the skin: the pad waits and the palm draws a tail; stroking, the pad is a track with the palm running along it. </summary>
    private void Pet(ImDrawListPtr list, HandState hand, LimbMarks limb, ActRun act, float size, bool bead, Vector2 beadAt, bool on, double now)
    {
        (limb.Trail[limb.TrailNext], limb.TrailAt[limb.TrailNext]) = (hand.ShownGripWorld, now);
        limb.TrailNext = (limb.TrailNext + 1) % TrailMost;
        var shaft = act.Spot.IsShaft;
        if (act.Phase == ActPhase.Stroke)
        {
            var track = size * StrokeShare;
            if (!shaft && Lay(act.Target, act.Spot, hand, act.Nearest, track, act.Furthest, track, act.Point, act.Normal, out _, out _, out var faces))
                Shape(list, mineTone, faces ? 0.15f : 0.05f, faces ? 0.6f : 0.25f, 1.2f * S, dashed: false, faces);
            if (Plugin.GameGui.WorldToScreen(act.Point, out var palm, out _))
                Dot(list, palm, mineTone, 4f * S);
            return;
        }

        if (!shaft && Lay(act.Target, act.Spot, hand, act.Point, size, act.Normal, out _, out _, out var front))
            Shape(list, mineTone, front ? WaitFill : 0.06f, front ? 0.8f : 0.35f, 1.5f * S, dashed: false, front);

        if (!bead)
            return;

        var last = beadAt;
        for (var back = 2; back <= TrailMost; back++)
        {
            var i = (limb.TrailNext - back + 2 * TrailMost) % TrailMost;
            var age = now - limb.TrailAt[i];
            if (age < 0.0 || age > TrailFor || !Plugin.GameGui.WorldToScreen(limb.Trail[i], out var at, out _))
                break;

            var fresh = 1f - (float)(age / TrailFor);
            list.AddLine(last, at, Theme.U32(mineTone, 0.6f * fresh), (1f + 3f * fresh) * S);
            last = at;
        }

        // With the key up, or a limb that is not one of the two: the tail has its head here.
        if (!on || !(ReferenceEquals(hand, rightHand) || ReferenceEquals(hand, leftHand)))
            Dot(list, beadAt, mineTone, 4f * S);
    }

    /// <summary> A hold under the mouse: filled as firmly as it holds, pointed the way it pulls, thinner while it slides fast, with a second edge inside.
    /// On a thing it lies flat where the limb is, and the pin shows unless the stay key takes it back. </summary>
    private void Held(ImDrawListPtr list, HandState hand, LimbMarks limb, ActRun act, float size, bool bead, Vector2 beadAt, double now)
    {
        var (target, spot) = act.World != null ? (null, null) : ((Member?)act.Target, (SpotState?)act.Spot);
        var stays = act.World != null ? !StayKeyHeld() : press is { Picked: true } || Stays();
        var there = 1f - act.FromShare;
        var pull = act.Pull.Length();
        var fill = Mix(HoldFill, HoldFullFill, pull / 0.08f);
        fill = Mix(fill, SlideFill, DeformMath.SmoothStep(0.06f, 0.45f, act.SkinSpeed));
        fill = Mix(PressedFill, fill, there);
        if (spot is { IsShaft: true })
        {
            if (ShaftMark(list, spot, mineTone, 0.5f + fill * 0.7f, dashed: false) && handShown)
                Dot(list, handAt, stays ? keptTone : mineTone, 4f * S);
            return;
        }

        // The spring as it takes hold: a little larger for a moment, then as it is.
        var sprung = (float)Math.Clamp((now - limb.HeldSince) / SpringFor, 0.0, 1.0);
        size *= 1f + 0.1f * MathF.Sin(MathF.PI * sprung) * (1f - sprung);

        var pulled = Math.Clamp(pull / Gesture.PullMost, 0f, 1f);
        var (tipAt, tip) = (act.Point, size);
        if (pulled > 0.02f && spot != null)
        {
            var way = Vector3.Transform(act.Pull, spot.FrameRot);
            way -= act.Normal * Vector3.Dot(way, act.Normal);
            if (way.LengthSquared() > 1e-10f)
            {
                tip = size * 0.15f;
                tipAt = act.Point + Vector3.Normalize(way) * (size * (1f + 2f * pulled) - tip);
            }
        }

        if (!Lay(target, spot, hand, act.Point, size, tipAt, tip, act.Point, act.Normal, out var middle, out var pixels, out var front))
            return;

        Shape(list, mineTone, fill * (front ? 1f : 0.3f), front ? 0.9f : 0.4f, 1.5f * S, dashed: false, front);
        if (front)
            Inner(list, middle, 3f * S, mineTone, 0.55f);

        // Let go now and it stays: the pin is in the pad already.
        if (stays)
            Sign(list, PinIcon, middle, Theme.Text, 0.9f, 0.62f);
        if (bead && Vector3.Distance(hand.ShownGripWorld, act.Point) > 0.06f)
            Stem(list, beadAt, Short(beadAt, middle, pixels), mineTone, 0.35f, 1.2f * S, 0.15f, (float)now * 60f * S);
    }

    /// <summary> The mark of a limb that stays: a still pad with a pin in it; brighter under the mouse, where a press picks the limb up. </summary>
    private void Pin(ImDrawListPtr list, HandState hand, KeptHold hold, Member? target, SpotState? spot, Vector3 at, Vector3 facing, float size, Vector2 mouse, bool waits)
    {
        if (!Marked(spot, hand, target, at, facing, size, out var middle, out var pixels, out var front))
            return;

        var hot = press == null && Vector2.Distance(mouse, middle) <= pixels;
        pins.Add(new PinShown(hold, middle, pixels));
        if (hot)
        {
            if (hand.IsRight)
                keptRight = true;
            else
                keptLeft = true;
        }

        if (spot is { IsShaft: true })
            list.AddCircleFilled(middle, pixels, Theme.U32(keptTone, hot ? 0.6f : 0.35f), 20);
        else
            Shape(list, keptTone, waits ? 0f : (hot ? 0.6f : 0.35f) * (front ? 1f : 0.4f), front ? 0.85f : 0.4f, 1.5f * S, dashed: waits, front);

        Sign(list, PinIcon, middle, Theme.Text, waits ? 0.6f : 0.95f, 0.62f);
    }

    /// <summary> The place under the mouse while no button is down: its pad, and a stem from each limb that would go there. </summary>
    private void Hover(ImDrawListPtr list, in Hit over, int mode, double now)
    {
        var body = over.Body;
        var target = body.Owner.Runtime;
        var hasPat = overPat.Found && overPat.InReach && ReferenceEquals(overPat.Body, body);
        var hasHold = overHold.Found && overHold.InReach && ReferenceEquals(overHold.Body, body);
        var twin = (hasPat ? overPat.Twin : null) ?? (hasHold ? overHold.Twin : null);
        if (!over.InReach)
        {
            TooFar(list, over, target);
            return;
        }

        // The left button's hand and the right button's: one stem where both buttons come to the same hand, two where each has its own.
        Plan(over, hasPat, hasPat ? overPat.Twin : null, hasHold, hasHold ? overHold.Twin : null, rightButton: false, both: mode == 2, planned);
        if (planned.Count == 1 && rightHand != null && leftHand != null)
        {
            Plan(over, hasPat, hasPat ? overPat.Twin : null, hasHold, hasHold ? overHold.Twin : null, rightButton: true, both: false, plannedToo);
            if (plannedToo.Count == 1 && plannedToo[0].Right != planned[0].Right)
                planned.Add(plannedToo[0]);
        }

        var places = planned.Count == 2 && (planned[0].Mirrored || planned[1].Mirrored || planned[0].Aside != 0f);
        var any = false;
        string? why = null;
        for (var i = 0; i < planned.Count; i++)
        {
            if ((planned[i].Right ? rightHand : leftHand) is not { } hand)
                continue;

            Goal(over, planned[i], twin, out var spot, out var goes, out _);
            if (LinkEngine.EmoteHas(hand))
                why ??= "busy";
            else if (FarSide(hand, body, spot, goes))
                why ??= "behind";
            else
                any = true;
        }

        var tone = any ? mineTone : cannotTone;
        var shaft = over.Spot.IsShaft;
        var (first, firstPixels, shown) = (over.At, 6f * S, false);
        // The dashes run on from where they were: a scale that changes each frame must not jump them.
        stemRun = (stemRun + (float)Math.Clamp(now - stemSeen, 0.0, 0.1) * StemPace * MathF.Max(over.Scale, 200f)) % (12f * S);
        stemSeen = now;
        var run = stemRun;
        for (var i = 0; i < planned.Count; i++)
        {
            var doing = planned[i];
            if ((doing.Right ? rightHand : leftHand) is not { } hand)
                continue;

            Goal(over, doing, twin, out var spot, out var at, out var facing);
            var (middle, pixels) = (first, firstPixels);
            if (shaft)
            {
                if (!shown)
                {
                    ShaftMark(list, over.Spot, tone, any ? 0.9f : 0.8f, dashed: !any);
                    Dot(list, over.At, tone, 3.5f * S);
                    shown = true;
                }
            }
            else if (!shown || places)
            {
                plugin.Deformer.MarkOnSkin(target, spot, hand, at, ref facing, out at);
                if (!Lay(target, spot, hand, at, PadSize(hand), facing, out middle, out pixels, out var front))
                    continue;

                Shape(list, tone, any ? WaitFill * (front ? 1f : 0.3f) : 0f, 0.8f, 1.5f * S, dashed: !any, front);
                if (!shown)
                    (first, firstPixels, shown) = (middle, pixels, true);
            }

            if (!any || LinkEngine.EmoteHas(hand) || FarSide(hand, body, spot, at) || !Plugin.GameGui.WorldToScreen(hand.ShownGripWorld, out var beadAt, out _))
                continue;

            // Pulled tight where the body has to lean over for it; else easy, bowed up.
            var leans = !body.Own && !LinkEngine.Reaches(hand, at, 1f, both: places, lean: false);
            Stem(list, beadAt, Short(beadAt, middle, pixels), mineTone, leans ? 0.5f : 0.35f, (leans ? 2f : 1.2f) * S, leans ? 0f : 0.15f, run);
        }

        if (any && planned.Count == 1)
        {
            if (planned[0].Right)
                dimLeft = true;
            else
                dimRight = true;
        }

        if (!shown)
            return;

        if (!any && why != null)
            Say(list, first + new Vector2(0f, firstPixels + 6f * S), why, cannotTone);
        if (any && withFeet)
            Sign(list, FootIcon, first + new Vector2(firstPixels + 12f * S, 0f), mineTone, 0.9f, 0.75f);

        // A click here slaps: the hand beside the pad says so before it does.
        else if (any && hasPat && Slaps(body.Owner, over.Spot, withFeet))
            Sign(list, SlapIcon, first + new Vector2(firstPixels + 12f * S, 0f), mineTone, 0.9f, 0.75f);
    }

    /// <summary> A place under the mouse that no limb gets to: an empty dashed pad, and from the nearer limb a stem as far as it reaches, ending in a bar. What lies between bar and pad is what is missing. </summary>
    private void TooFar(ImDrawListPtr list, in Hit over, Member target)
    {
        var hand = rightHand;
        if (hand == null || (leftHand != null && Vector3.DistanceSquared(leftHand.ShoulderPlain, over.World) < Vector3.DistanceSquared(hand.ShoulderPlain, over.World)))
            hand = leftHand;
        if (hand == null)
            return;

        var (middle, pixels) = (over.At, 6f * S);
        if (over.Spot.IsShaft)
        {
            ShaftMark(list, over.Spot, cannotTone, 0.8f, dashed: true);
        }
        else
        {
            var facing = over.Out.LengthSquared() > 1e-6f ? over.Out : over.Spot.WorldOut;
            plugin.Deformer.MarkOnSkin(target, over.Spot, hand, over.World, ref facing, out var at);
            if (!Lay(target, over.Spot, hand, at, PadSize(hand), facing, out middle, out pixels, out var front))
                return;

            Shape(list, cannotTone, 0f, 0.85f, 1.5f * S, dashed: true, front);
        }

        var from = hand.ShoulderPlain;
        var far = Vector3.Distance(from, over.World);
        if (!(hand.ReachWorld > 0f) || far <= hand.ReachWorld)
        {
            // Near enough, and still not to be had: the arm would have to go where arms do not.
            Say(list, middle + new Vector2(0f, pixels + 6f * S), Short(LinkEngine.ArmWay(hand, over.World, keep: false) ?? "out of reach"), cannotTone);
            return;
        }

        var ends = from + (over.World - from) * (hand.ReachWorld / far);
        if (!Plugin.GameGui.WorldToScreen(hand.ShownGripWorld, out var beadAt, out _) || !Plugin.GameGui.WorldToScreen(ends, out var endsAt, out _))
            return;

        var way = endsAt - beadAt;
        var length = way.Length();
        if (length > 4f * S)
        {
            Stem(list, beadAt, endsAt, mineTone, 0.5f, 2f * S, 0f, 0f);
            var across = new Vector2(-way.Y, way.X) / length * (6f * S);
            list.AddLine(endsAt - across, endsAt + across, Dark(1f), 4f * S);
            list.AddLine(endsAt - across, endsAt + across, Theme.U32(cannotTone), 2f * S);
        }
    }

    /// <summary> The pad of one limb on a spot of a thing, and a stem to it from the limb: empty and dashed with why in a word where it does not get there. False where it does not show. </summary>
    private bool ThingPad(ImDrawListPtr list, HandState? limb, in WorldSpot spot, string? why, float run, out Vector2 middle, out float pixels)
    {
        (middle, pixels) = (default, 0f);
        if (limb == null || !Lay(null, null, limb, spot.Point, PadSize(limb), spot.Normal, out middle, out pixels, out var front))
            return false;

        if (why != null)
        {
            Shape(list, cannotTone, 0f, 0.85f, 1.5f * S, dashed: true, front);
            Say(list, middle + new Vector2(0f, pixels + 6f * S), Short(why), cannotTone);
            return true;
        }

        Shape(list, mineTone, WaitFill * (front ? 1f : 0.3f), 0.8f, 1.5f * S, dashed: false, front);
        if (limb.Foot)
            Sign(list, FootIcon, middle + new Vector2(pixels + 12f * S, 0f), mineTone, 0.9f, 0.75f);
        if (Plugin.GameGui.WorldToScreen(limb.ShownGripWorld, out var beadAt, out _))
            Stem(list, beadAt, Short(beadAt, middle, pixels), mineTone, 0.35f, 1.2f * S, 0.15f, run);
        return true;
    }

    /// <summary> Two limbs' own spots on a thing further apart than this, in metres, get a pad each. </summary>
    private const float PadsApart = 0.03f;

    /// <summary> A thing under the mouse with the touch key held: a pad lying on it where the limb goes, a stem from each limb that gets there; pale with why where none does.
    /// With the key for both, a second pad across the body. </summary>
    private void HoverThing(ImDrawListPtr list, double now)
    {
        var hit = overThing;
        stemRun = (stemRun + (float)Math.Clamp(now - stemSeen, 0.0, 0.1) * StemPace * MathF.Max(Closeness(hit.Spot.Point), 200f)) % (12f * S);
        stemSeen = now;
        var run = stemRun;
        if (hit.Both)
        {
            var (near, far) = hit.PointRight ? (rightHand, leftHand) : (leftHand, rightHand);
            ThingPad(list, near, hit.Spot, hit.PointRight ? hit.RightWhy : hit.LeftWhy, run, out _, out _);
            if (hit.HasTwin)
                ThingPad(list, far, hit.Twin, hit.TwinWhy, run, out _, out _);
            return;
        }

        // The left button's limb and the right button's: a stem from each that gets there, to the one pad, or to its own where the two do not get equally near.
        var (right, left) = (hit.RightWhy == null ? rightHand : null, hit.LeftWhy == null ? leftHand : null);
        if (right != null && left != null && Vector3.Distance(hit.RightSpot.Point, hit.LeftSpot.Point) > PadsApart)
        {
            ThingPad(list, right, hit.RightSpot, null, run, out _, out _);
            ThingPad(list, left, hit.LeftSpot, null, run, out _, out _);
            return;
        }

        var shown = left ?? right ?? leftHand ?? rightHand;
        if (!ThingPad(list, shown, hit.Spot, left == null && right == null ? (ReferenceEquals(shown, leftHand) ? hit.LeftWhy : hit.RightWhy) : null, run, out var middle, out var pixels))
            return;

        var other = ReferenceEquals(shown, left) ? right : null;
        if (other != null && Plugin.GameGui.WorldToScreen(other.ShownGripWorld, out var beadAt, out _))
            Stem(list, beadAt, Short(beadAt, middle, pixels), mineTone, 0.35f, 1.2f * S, 0.15f, run);
    }

    /// <summary> The button is down on a thing, or on a limb of the user's own, and it is not a hold yet: the pad lies flat where it is for, fills and tightens. </summary>
    private void PressingThing(ImDrawListPtr list, HandState hand, LimbMarks limb, float size, bool bead, Vector2 beadAt, double now)
    {
        var share = press!.Holding ? 1f : (float)Math.Clamp((now - press.At) / Gesture.TapWithin, 0.0, 1.0);
        if (!Lay(null, null, hand, limb.AskedAt, size * Mix(1f, 0.85f, share), limb.AskedOut, out var middle, out var pixels, out var front))
            return;

        Shape(list, mineTone, Mix(WaitFill, PressedFill, share) * (front ? 1f : 0.3f), front ? 0.85f : 0.4f, 1.5f * S, dashed: false, front);
        if (bead && Vector2.Distance(beadAt, middle) > pixels + 4f * S)
            Stem(list, beadAt, Short(beadAt, middle, pixels), mineTone, 0.35f, 1.2f * S, 0.15f, (float)now * 60f * S);
    }

    /// <summary> The bead on a limb that can go: a small disc with a soft halo that breathes slowly. </summary>
    private void Bead(ImDrawListPtr list, HandState? hand, bool dim, bool pinned, double now)
    {
        if (hand == null || !Shows(hand.ShownGripWorld, out var at))
            return;

        var tone = pinned ? keptTone : mineTone;
        var alpha = dim ? 0.4f : 1f;
        var breath = 0.25f + 0.05f * MathF.Sin((float)(now * 0.8 * Math.Tau));
        list.AddCircleFilled(at, 10f * S, Theme.U32(tone, breath * alpha), 24);
        Dot(list, at, tone, 5f * S, alpha);
    }

    /// <summary> A disc over a dark one a little larger. </summary>
    private static void Dot(ImDrawListPtr list, Vector2 at, Vector4 tone, float size, float alpha = 1f)
    {
        list.AddCircleFilled(at, size + S, Dark(alpha), 16);
        list.AddCircleFilled(at, size, Theme.U32(tone, alpha), 16);
    }

    /// <summary> With All places: a dot on every place in reach, and a thin line round a shaft. </summary>
    private void Places(ImDrawListPtr list)
    {
        for (var i = 0; i < rings.Count; i++)
        {
            var ring = rings[i];
            if (!ring.InReach)
                continue;

            if (ring.Spot.IsShaft)
                DrawShaftLine(list, ring, mineTone, 0.3f);
            else
                Dot(list, ring.At, mineTone, 2f * S, 0.75f);
        }
    }

    /// <summary> The line round a shaft as a mark; false where the shaft does not show. </summary>
    private bool ShaftMark(ImDrawListPtr list, SpotState spot, Vector4 tone, float alpha, bool dashed)
    {
        for (var i = 0; i < rings.Count; i++)
        {
            if (!ReferenceEquals(rings[i].Spot, spot))
                continue;

            DrawShaftLine(list, rings[i], tone, alpha, dashed);
            return true;
        }

        return false;
    }

    /// <summary> Somebody else's hand that holds the user: a faint pad in their colour. </summary>
    private void Others(ImDrawListPtr list, Deformer deformer, SceneMember me)
    {
        var scene = deformer.Scene;
        for (var i = 0; i < scene.Count; i++)
        {
            var other = scene[i];
            if (ReferenceEquals(other, me) || !other.Present)
                continue;

            var theirs = other.Runtime.Limbs;
            for (var k = 0; k < theirs.Count; k++)
            {
                var hand = theirs[k];
                if (hand.Act is not { Kind: ActKind.Hold, Phase: ActPhase.Held } act || !ReferenceEquals(act.Target, me.Runtime) || act.Spot.IsShaft)
                    continue;

                if (Lay(act.Target, act.Spot, hand, act.Point, PadSize(hand), act.Normal, out _, out _, out var front))
                    Shape(list, otherTone, front ? 0.12f : 0.04f, front ? 0.5f : 0.2f, 1.2f * S, dashed: false, front);
            }
        }
    }

    /// <summary> A pet that has just landed, anybody's: the pad flashes and two rings leave it. </summary>
    private void Landings(ImDrawListPtr list, Deformer deformer)
    {
        var marks = deformer.Marks;
        var ticks = Environment.TickCount64;
        for (var i = 0; i < marks.Count; i++)
        {
            var mark = marks[i];
            var share = (ticks - mark.At) / (1000f * (float)LandFor);
            if (!(share >= 0f) || share >= 1f)
                continue;

            var tone = mark.Mine ? mineTone : otherTone;
            var size = 0.04f * (0.8f + 0.4f * Math.Clamp(mark.Strength, 0f, 1f));
            var facing = mark.Normal.LengthSquared() > 1e-6f ? mark.Normal : Vector3.UnitY;
            var grown = 1f - (1f - share) * (1f - share);
            if (share < 0.45f && Lay(null, null, null, mark.World, size, facing, out _, out _, out var front))
                Shape(list, tone, 0.6f * (1f - share / 0.45f), 0f, 0f, dashed: false, front);
            if (Lay(null, null, null, mark.World, size * (1f + 0.8f * grown), facing, out _, out _, out front))
                Shape(list, tone, 0f, 0.9f * (1f - share), 2f * S, dashed: false, front);
            if (Lay(null, null, null, mark.World, size * (1f + 1.4f * grown), facing, out _, out _, out front))
                Shape(list, tone, 0f, 0.55f * (1f - share), 1.3f * S, dashed: false, front);
        }
    }

    /// <summary> A hold the engine let go of: the edge of its pad as six dots that fly outward and fade. </summary>
    private void Break(ImDrawListPtr list, LimbMarks limb, double now)
    {
        var share = (float)((now - limb.BrokeAt) / BreakFor);
        if (!Lay(null, null, null, limb.BrokeWorld, limb.BrokeSize, limb.BrokeOut, out var middle, out _, out _))
            return;

        var tone = limb.BrokePinned ? keptTone : mineTone;
        for (var k = 0; k < 6; k++)
        {
            var at = padAt[k * PadSteps / 6];
            var way = at - middle;
            var far = way.Length();
            if (far > 1e-3f)
                Dot(list, at + way / far * (8f * S * share), tone, 2f * S, 1f - share);
        }
    }

    /// <summary> A pet that came down short of the skin: no rings; the last of the way there shows dashed, as what was missing. </summary>
    private void Miss(ImDrawListPtr list, LimbMarks limb, float size, double now)
    {
        var fade = 1f - (float)((now - limb.MissAt) / MissFor);
        if (Lay(null, null, null, limb.MissTo, size, limb.MissOut, out _, out _, out var front))
            Shape(list, cannotTone, 0f, 0.85f * fade, 1.5f * S, dashed: true, front);
        if (Plugin.GameGui.WorldToScreen(limb.MissFrom, out var from, out _) && Plugin.GameGui.WorldToScreen(limb.MissTo, out var to, out _))
            Stem(list, Vector2.Lerp(from, to, 2f / 3f), to, cannotTone, 0.9f * fade, 2f * S, 0f, 0f);
    }

    /// <summary> A press the engine turned down: the pad it was for, empty and dashed, with why in a word. </summary>
    private void Refusal(ImDrawListPtr list, LimbMarks limb, float size, double now)
    {
        var fade = MathF.Min(1f, 3f * (1f - (float)((now - limb.RefusedAt) / RefusedFor)));
        if (limb.AskedSpot is { IsShaft: true })
        {
            if (Plugin.GameGui.WorldToScreen(limb.AskedAt, out var at, out _))
                Say(list, at + new Vector2(0f, 10f * S), limb.RefusedWord, cannotTone, fade);
            return;
        }

        if (!Lay(null, null, null, limb.AskedAt, size, limb.AskedOut, out var middle, out var pixels, out var front))
            return;

        Shape(list, cannotTone, 0f, 0.85f * fade, 1.5f * S, dashed: true, front);
        Say(list, middle + new Vector2(0f, pixels + 6f * S), limb.RefusedWord, cannotTone, fade);
    }

    /// <summary> Why the engine said no, in a word or two. </summary>
    private static string Short(string? why) => why switch
    {
        null => string.Empty,
        "out of reach" or "too far for your foot" => "too far",
        "on the far side" or "behind its own back" => "behind",
        "busy with an emote" => "busy",
        "too many at once" => "one at a time",
        "too near its own shoulder" => "too close",
        "across its own body" or "on an arm" => "can't reach",
        ThingPick.InTheWay or LinkEngine.LegInWay => "in the way",
        "under its own body" => "under you",
        WorldPlace.WalkedOff or WorldPlace.TurnedAway or WorldPlace.ZoneChanged => "moved off",
        _ => "no",
    };

    /// <summary> Where a stem ends: at the edge of the pad it goes to, not in its middle. </summary>
    private static Vector2 Short(Vector2 from, Vector2 middle, float pixels)
    {
        var way = middle - from;
        var far = way.Length();
        return far > pixels + 2f ? middle - way / far * pixels : middle;
    }

    /// <summary> A round pad on the skin, as it shows (see the longer one below); a foot's is as long as its sole. </summary>
    private bool Lay(Member? target, SpotState? spot, HandState? hand, Vector3 at, float size, Vector3 facing, out Vector2 middle, out float pixels, out bool front)
    {
        if (hand is { Foot: true } && hand.ShownFingersWorld != Vector3.Zero)
        {
            var toes = hand.ShownFingersWorld * MathF.Max(hand.PalmLength * 0.5f - size, 0f);
            return Lay(target, spot, hand, at - toes, size, at + toes, size, at, facing, out middle, out pixels, out front);
        }

        return Lay(target, spot, hand, at, size, at, size, at, facing, out middle, out pixels, out front);
    }

    /// <summary> Works out the edge of a mark that lies on the skin round two middles, each with its own size, and where it shows; on the real skin where the body's is to be had.
    /// False where it does not show. <paramref name="front"/> is whether it faces the user. </summary>
    private bool Lay(Member? target, SpotState? spot, HandState? hand, Vector3 from, float fromSize, Vector3 to, float toSize, Vector3 centre, Vector3 facing, out Vector2 middle, out float pixels, out bool front)
    {
        (middle, pixels, front) = (default, 0f, true);
        if (!float.IsFinite(from.X + from.Y + from.Z + to.X + to.Y + to.Z + fromSize + toSize + facing.X + facing.Y + facing.Z)
            || !Plugin.GameGui.WorldToScreen(centre, out middle, out _))
            return false;

        Edge(from, fromSize, to, toSize, facing, padWorld);
        if (target != null && hand != null)
            plugin.Deformer.MarkEdge(target, spot, hand, padWorld, PadOnSkin);

        var area = 0f;
        for (var i = 0; i < PadSteps; i++)
        {
            if (!Plugin.GameGui.WorldToScreen(padWorld[i], out padAt[i], out _))
                return false;

            pixels = MathF.Max(pixels, Vector2.Distance(padAt[i], middle));
        }

        for (var i = 0; i < PadSteps; i++)
        {
            var (a, b) = (padAt[i], padAt[(i + 1) % PadSteps]);
            area += a.X * b.Y - b.X * a.Y;
        }

        // Round the way the skin faces, the edge goes one way on screen where it faces the user and the other where it faces away.
        front = area <= 0f;
        return pixels < 4000f;
    }

    /// <summary> The edge of a shape lying flat on the skin: round one middle, or round two as a band drawn tight about both (a drop where the second is small). </summary>
    private static void Edge(Vector3 from, float fromSize, Vector3 to, float toSize, Vector3 facing, Span<Vector3> into)
    {
        var out3 = facing.LengthSquared() > 1e-8f ? Vector3.Normalize(facing) : Vector3.UnitY;
        var way = to - from;
        way -= out3 * Vector3.Dot(way, out3);
        var far = way.Length();
        Vector3 along;
        if (far > 1e-5f)
        {
            along = way / far;
        }
        else
        {
            var up = MathF.Abs(out3.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
            along = Vector3.Normalize(up - out3 * Vector3.Dot(up, out3));
        }

        var aside = Vector3.Cross(out3, along);
        var count = into.Length;
        if (far <= MathF.Abs(fromSize - toSize) + 1e-5f)
        {
            var (middle, size) = fromSize >= toSize ? (from, fromSize) : (from + along * far, toSize);
            for (var i = 0; i < count; i++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * i / count);
                into[i] = middle + (along * cos + aside * sin) * size;
            }

            return;
        }

        // Where the two straight sides touch both rounds, as an angle from the way between them.
        var turn = MathF.Acos(Math.Clamp((fromSize - toSize) / far, -1f, 1f));
        var front = Math.Clamp((int)MathF.Round(count * turn / MathF.PI), 3, count - 3);
        var back = count - front;
        var end = from + along * far;
        for (var i = 0; i < front; i++)
        {
            var (sin, cos) = MathF.SinCos(-turn + 2f * turn * i / (front - 1));
            into[i] = end + (along * cos + aside * sin) * toSize;
        }

        for (var i = 0; i < back; i++)
        {
            var (sin, cos) = MathF.SinCos(turn + (MathF.Tau - 2f * turn) * i / (back - 1));
            into[front + i] = from + (along * cos + aside * sin) * fromSize;
        }
    }

    /// <summary> Draws the shape last laid on the skin: filled, and its edge over a dark line; dashed, every other piece of the edge is left out. </summary>
    private void Shape(ImDrawListPtr list, Vector4 tone, float fill, float rim, float thick, bool dashed, bool front)
    {
        if (fill > 0.004f)
        {
            // Filled smoothly only round the one way: so the points go the other way round where the shape faces the user.
            for (var i = 0; i < PadSteps; i++)
                list.PathLineTo(padAt[front ? PadSteps - 1 - i : i]);
            list.PathFillConvex(Theme.U32(tone, fill));
        }

        if (rim <= 0.004f)
            return;

        var (under, over) = (Dark(rim), Theme.U32(tone, rim));
        if (dashed)
        {
            for (var i = 0; i < PadSteps; i += 2)
                list.AddLine(padAt[i], padAt[i + 1], under, thick + 2f * S);
            for (var i = 0; i < PadSteps; i += 2)
                list.AddLine(padAt[i], padAt[i + 1], over, thick);
            return;
        }

        for (var i = 0; i < PadSteps; i++)
            list.PathLineTo(padAt[i]);
        list.PathStroke(under, ImDrawFlags.Closed, thick + 2f * S);
        for (var i = 0; i < PadSteps; i++)
            list.PathLineTo(padAt[i]);
        list.PathStroke(over, ImDrawFlags.Closed, thick);
    }

    /// <summary> A second edge a little inside the shape last worked out: the sign of a hold. </summary>
    private void Inner(ImDrawListPtr list, Vector2 middle, float inset, Vector4 tone, float alpha)
    {
        for (var i = 0; i < PadSteps; i++)
        {
            var way = middle - padAt[i];
            var far = way.Length();
            if (far < inset * 2f)
            {
                list.PathClear();
                return;
            }

            list.PathLineTo(padAt[i] + way / far * inset);
        }

        list.PathStroke(Theme.U32(tone, alpha), ImDrawFlags.Closed, S);
    }

    /// <summary> A dashed line from a limb to where it goes, over a dark one: bowed up by a share of its length, its dashes moved along by <paramref name="run"/> pixels toward the far end. </summary>
    private void Stem(ImDrawListPtr list, Vector2 from, Vector2 to, Vector4 tone, float alpha, float thick, float bow, float run)
    {
        var length = Vector2.Distance(from, to);
        if (!(length > 4f * S) || !(length < 6000f))
            return;

        var steps = bow > 0f ? StemSteps : 1;
        var bend = (from + to) * 0.5f - new Vector2(0f, 2f * bow * length);
        (stemAt[0], stemFar[0]) = (from, 0f);
        for (var i = 1; i <= steps; i++)
        {
            var t = i / (float)steps;
            stemAt[i] = Vector2.Lerp(Vector2.Lerp(from, bend, t), Vector2.Lerp(bend, to, t), t);
            stemFar[i] = stemFar[i - 1] + Vector2.Distance(stemAt[i - 1], stemAt[i]);
        }

        var total = stemFar[steps];
        var (dash, period) = (7f * S, 12f * S);
        var start = run % period;
        if (start > 0f)
            start -= period;

        var (under, over) = (Dark(alpha), Theme.U32(tone, alpha));
        var piece = 0;
        for (var s = start; s < total; s += period)
        {
            var (a, b) = (MathF.Max(s, 0f), MathF.Min(s + dash, total));
            if (b - a < 1f)
                continue;

            var one = StemPoint(a, steps, ref piece);
            var two = StemPoint(b, steps, ref piece);
            list.AddLine(one, two, under, thick + 2f * S);
            list.AddLine(one, two, over, thick);
        }
    }

    /// <summary> The point this far along the stem last worked out; asked for further and further along. </summary>
    private Vector2 StemPoint(float far, int steps, ref int piece)
    {
        while (piece < steps - 1 && stemFar[piece + 1] < far)
            piece++;

        var span = stemFar[piece + 1] - stemFar[piece];
        return span > 1e-4f ? Vector2.Lerp(stemAt[piece], stemAt[piece + 1], (far - stemFar[piece]) / span) : stemAt[piece];
    }

    /// <summary> A word or two with its middle under a point, over a dark copy, kept on the screen. </summary>
    private static void Say(ImDrawListPtr list, Vector2 under, string words, Vector4 tone, float alpha = 1f)
    {
        if (words.Length == 0 || alpha <= 0.02f)
            return;

        var size = ImGui.CalcTextSize(words);
        var screen = ImGui.GetIO().DisplaySize;
        var at = new Vector2(
            MathF.Round(Math.Clamp(under.X - size.X * 0.5f, 6f, MathF.Max(6f, screen.X - size.X - 6f))),
            MathF.Round(Math.Clamp(under.Y, 6f, MathF.Max(6f, screen.Y - size.Y - 6f))));
        list.AddText(at + Vector2.One, Dark(1.6f * alpha), words);
        list.AddText(at, Theme.U32(tone, alpha), words);
    }

    /// <summary> A line through points that each show more or less (0 to 1), over a dark line; dashed, every other pair of pieces is left out. </summary>
    private static void Faded(ImDrawListPtr list, ReadOnlySpan<Vector2> points, ReadOnlySpan<float> shown, Vector4 tone, float alpha, float thick, bool dashed = false)
    {
        for (var pass = 0; pass < 2; pass++)
        {
            for (var i = 0; i + 1 < points.Length; i++)
            {
                if (dashed && i / 2 % 2 == 1)
                    continue;

                var share = MathF.Min(shown[i], shown[i + 1]) * alpha;
                if (share > 0.02f)
                    list.AddLine(points[i], points[i + 1], pass == 0 ? Dark(share) : Theme.U32(tone, share), pass == 0 ? thick + 2f * S : thick);
            }
        }
    }
}
