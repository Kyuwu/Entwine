using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A hand round a plug's shaft (PartTemplates.Shaft): the place along the chain. </summary>
internal static class StrokeTests
{
    private static int serial = 70000;

    /// <summary> How long into a stroke the fingers have closed round the shaft, in seconds: from then on they stay round it. </summary>
    private const float Settled = 0.15f;

    public static void Run(T t)
    {
        PlaceFollowsTheChain(t);
        AStroke(t);
        TwoHands(t);
        AHold(t);
        ToTheEnd(t);
        NotForEveryone(t);
        InASocket(t);
        WhatTravels(t);
        TheBalls(t);
    }

    /// <summary> The body the plug is on: a six-bone chain pointing forward from the hips (as FakeCharacter.WithPlug), arms, and legs down to the toes. </summary>
    internal static FakeCharacter Owner(Vector3 position, float yaw, float girth = 1f, bool balls = false)
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.90f, 0)
            .Add("j_kosi", 1, 0, 0.90f, 0)
            .Add("j_sebo_a", 1, 0, 1.00f, 0)
            .Add("j_kubi", 3, 0, 1.30f, 0)
            .Add("j_kao", 4, 0, 1.40f, 0);
        main.Add("iv_ochinko_a", main.IndexOf("j_kosi"), 0, 0.85f, 0.050f);
        for (var i = 1; i < 6; i++)
            main.Add($"iv_ochinko_{(char)('a' + i)}", main.Bones.Count - 1, 0, 0.85f, 0.050f + 0.025f * i);
        foreach (var bone in main.Bones.Where(b => b.Name.StartsWith("iv_ochinko_", StringComparison.Ordinal)))
            bone.Scale = new Vector3(girth, girth, 1f);
        if (balls)
        {
            main.Add("iv_kougan_l", main.IndexOf("iv_ochinko_a"), 0.015f, 0.82f, 0.055f);
            main.Add("iv_kougan_r", main.IndexOf("iv_ochinko_a"), -0.015f, 0.82f, 0.055f);
        }

        FakeCharacter.AddArms(main);
        FeetTests.Legs(main, seated: false);
        return new FakeCharacter(position, yaw, 1f, main, FakeCharacter.Face(main), FakeCharacter.Hair(main));
    }

    /// <summary> A body whose hands do it; <paramref name="drop"/> lowers everything above the feet, as sitting on the ground or kneeling does. </summary>
    internal static FakeCharacter Actor(Vector3 position, float yaw, float drop = 0f)
    {
        var body = FakeCharacter.WithSockets(position, yaw);
        if (drop > 0f)
        {
            foreach (var partial in body.Partials)
            {
                foreach (var bone in partial.Bones)
                {
                    if (bone.Name != "n_root")
                        bone.Pos.Y -= drop;
                }
            }

            body.ResetPose();
        }

        return body;
    }

    internal static (World World, Member Actor, Member Owner) Scene(FakeCharacter actor, FakeCharacter owner, bool allow = true)
    {
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        var a = world.Add(actor, "Actor");
        var b = world.Add(owner, "Owner");
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        a.Setup.Sockets = [];
        a.Setup.Plugs = [];
        b.Setup.Sockets = [];
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        if (allow)
        {
            PartTemplates.SetAllow(b.Setup, PartTemplates.Shaft, Allow.Pet, true);
            PartTemplates.SetAllow(b.Setup, PartTemplates.Shaft, Allow.Grab, true);
        }

        world.Run(2);
        return (world, a, b);
    }

    internal static ActAsk Ask(Member target, string place, ActKind kind, Vector2 on = default, int strokes = 0)
        => new() { Serial = ++serial, Kind = kind, Target = target, Spot = target.Spots.First(s => s.Setup.Name == place), Strength = 0.25f, On = on, Strokes = strokes };

    internal static SpotState Shaft(Member owner) => owner.Spots.First(s => s.IsShaft);

    internal static string Side(HandState hand) => hand.IsRight ? "r" : "l";

    internal static HandState HandOf(Member member, bool right) => member.Hands.First(h => h.Standard && h.IsRight == right);

    /// <summary> How deep any part of a hand (palm and fingers) is inside the shaft, in metres; below zero, how far off it the nearest part stays. </summary>
    internal static string Deepest = string.Empty;

    internal static float Inside(HandBody hand, SpotState spot)
    {
        var deepest = float.MinValue;
        var name = string.Empty;
        void Try(Vector3 p, float radius, string what = "palm")
        {
            var s = LinkEngine.ShaftNearest(spot, p);
            var here = LinkEngine.ShaftAt(spot, s);
            var off = Geo.PointSegment(p, here.At - here.Way * 0.0005f, here.At + here.Way * 0.0005f);

            var beyond = s <= 1e-4f || s >= spot.ShaftLength - 1e-4f;
            if (!beyond && here.Radius + radius - off > deepest)
                (deepest, name) = (here.Radius + radius - off, what);
        }

        for (var u = 0; u <= 6; u++)
        {
            for (var v = 0; v <= 6; v++)
            {
                var a = Vector3.Lerp(hand.Palm[0], hand.Palm[3], u / 6f);
                var b = Vector3.Lerp(hand.Palm[1], hand.Palm[2], u / 6f);
                Try(Vector3.Lerp(a, b, v / 6f), hand.PalmRadius);
            }
        }

        foreach (var finger in hand.Fingers)
        {
            for (var k = 0; k <= 4; k++)
                Try(Vector3.Lerp(finger.From, finger.To, k / 4f), finger.Radius, finger.Name);
        }

        Deepest = name;
        return deepest;
    }

    /// <summary> How many of the four fingers have gone round the shaft: their tips at least 70 degrees round from the palm's side, and close to it; or past its base, on the body there. </summary>
    internal static int FingersRound(HandBody hand, SpotState spot)
    {
        var middle = (hand.Palm[0] + hand.Palm[1] + hand.Palm[2] + hand.Palm[3]) * 0.25f;
        var at = LinkEngine.ShaftAt(spot, LinkEngine.ShaftNearest(spot, middle));
        var palmSide = Flat(middle - at.At, at.Way);
        var round = 0;
        foreach (var stem in new[] { "hito", "naka", "kusu", "ko" })
        {
            var tips = hand.Fingers.Where(f => f.Name.StartsWith(stem, StringComparison.Ordinal)).ToList();
            if (tips.Count == 0)
                continue;

            var tip = tips[^1].To;
            var along = LinkEngine.ShaftNearest(spot, tip);
            if (along <= 1e-4f)
            {
                round++;
                continue;
            }

            var here = LinkEngine.ShaftAt(spot, along);
            var tipSide = Flat(tip - here.At, here.Way);
            var angle = DeformMath.AngleDegrees(palmSide, tipSide);
            var gap = (tip - here.At).Length() - here.Radius - tips[^1].Radius;
            if (angle >= 70f && gap < 0.015f)
                round++;
        }

        return round;
    }

    private static Vector3 Flat(Vector3 v, Vector3 axis)
    {
        var f = v - axis * Vector3.Dot(v, axis);
        return f.LengthSquared() > 1e-10f ? Vector3.Normalize(f) : Vector3.UnitY;
    }

    /// <summary> Where along the shaft the middle of a palm is, in metres from the base. </summary>
    internal static float PalmAlong(HandBody hand, SpotState spot)
        => LinkEngine.ShaftNearest(spot, (hand.Palm[0] + hand.Palm[1] + hand.Palm[2] + hand.Palm[3]) * 0.25f);

    /// <summary> The shaft as round pieces, for pictures. </summary>
    internal static List<HandPicture.Solid> Solids(SpotState spot)
    {
        var list = new List<HandPicture.Solid>();
        for (var i = 0; i + 1 < spot.ShaftCount; i++)
            list.Add(new HandPicture.Solid(spot.ShaftWorld[i], spot.ShaftWorld[i + 1], spot.ShaftRadius[i], spot.ShaftRadius[i + 1]));
        return list;
    }

    private static void PlaceFollowsTheChain(T t)
    {
        using var owner = Owner(new Vector3(0f, 0f, 0.40f), 180f);
        using var actor = Actor(Vector3.Zero, 0f);
        var (world, _, b) = Scene(actor, owner);
        var spot = Shaft(b);
        var baseBone = owner.WorldNow("iv_ochinko_a");
        var last = owner.WorldNow("iv_ochinko_f");
        var tip = last + (last - owner.WorldNow("iv_ochinko_e"));
        t.Check($"shaft: the place lies along the chain, base to tip ({spot.ShaftLength * 100f:F1} cm, {spot.ShaftCount} points), outside everything, with the hand allowed nowhere to rest",
            spot.Found && spot.ShaftCount == 7 && Vector3.Distance(spot.ShaftWorld[0], baseBone) < 1e-4f && Vector3.Distance(spot.ShaftWorld[6], tip) < 1e-4f
            && MathF.Abs(spot.ShaftLength - 0.15f) < 0.002f && MathF.Abs(spot.ShaftOutside - spot.ShaftLength) < 1e-4f && !spot.Setup.Enabled && spot.Setup.Pet && spot.Setup.Grab);
        t.Check($"shaft: as thick as a usual one is ({spot.ShaftRadius[2] * 1000f:F1} mm), on its upper side, along its line",
            MathF.Abs(spot.ShaftRadius[2] - 0.018f) < 0.002f && Vector3.Dot(spot.WorldOut, Vector3.UnitY) > 0.95f && Vector3.Dot(spot.LineWorld, -Vector3.UnitZ) > 0.95f);

        var chain = new[] { "iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f" };
        var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(-1f, 0.4f, 0f)), 0.5f);
        var pivot = owner.Rest("iv_ochinko_a").Pos;
        var kept = chain.Select(n => (Bone: owner.Rest(n), Pos: owner.Rest(n).Pos)).ToList();
        foreach (var (bone, pos) in kept)
            bone.Pos = pivot + Vector3.Transform(pos - pivot, turn);
        world.Run(2);
        var follows = true;
        for (var i = 0; i < 6; i++)
            follows &= Vector3.Distance(spot.ShaftWorld[i], owner.WorldNow($"iv_ochinko_{(char)('a' + i)}")) < 1e-4f;
        var middle = LinkEngine.ShaftAt(spot, spot.ShaftLength * 0.5f);
        t.Check("shaft: bent by the animation, the place follows the chain point by point, and lies on it at its radius",
            follows && MathF.Abs(Vector3.Distance(spot.WorldPos, middle.At) - middle.Radius) < 1e-4f && Vector3.Dot(spot.LineWorld, middle.Way) > 0.999f);
        foreach (var (bone, pos) in kept)
            bone.Pos = pos;

        using var thick = Owner(new Vector3(0f, 0f, 0.40f), 180f, girth: 1.5f);
        var (world2, _, b2) = Scene(Actor(Vector3.Zero, 0f), thick);
        var fat = Shaft(b2);
        t.Check($"shaft: scaled up across the chain, it is that much thicker ({fat.ShaftRadius[2] * 1000f:F1} mm)", MathF.Abs(fat.ShaftRadius[2] - 0.027f) < 0.003f);

        using var socketBody = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.17f), 180f);
        var w3 = new World();
        var p = w3.Add(Owner(new Vector3(0f, 0f, 0.0f), 0f), "Plug");
        var s = w3.Add(socketBody, "Socket");
        PartTemplates.SetAllow(p.Setup, PartTemplates.Shaft, Allow.Pet, true);
        w3.Run(240);
        var inSpot = Shaft(p);
        var plug = p.Plugs[0];
        var onChain = true;
        for (var i = 0; i < plug.Count; i++)
            onChain &= Vector3.Distance(inSpot.ShaftWorld[i], w3.Characters[0].WorldNow(plug.Names[i])) < 1e-4f;
        t.Check($"shaft: in a socket the place goes by the chain as it was bent into it ({plug.Depth * 100f:F1} cm in), and only {inSpot.ShaftOutside * 100f:F1} of {inSpot.ShaftLength * 100f:F1} cm are outside",
            plug.Target != null && plug.Depth > 0.02f && onChain && inSpot.ShaftOutside < inSpot.ShaftLength - 0.015f && inSpot.ShaftOutside > 0f);
        w3.Characters[0].Dispose();
    }

    private static void AStroke(T t)
    {
        using var owner = Owner(new Vector3(0f, 0f, 0.40f), 180f);
        using var actor = Actor(Vector3.Zero, 0f);
        var (world, a, b) = Scene(actor, owner);
        var spot = Shaft(b);
        var hand = HandOf(a, right: true);
        hand.Asked = Ask(b, spot.Setup.Name, ActKind.Tap);
        var (low, high, deepest, worstRound, strokeFrames, landed) = (float.MaxValue, float.MinValue, float.MinValue, 4, 0, false);
        var (turnedWrong, leastFelt, mostBent) = (0f, float.MaxValue, 0f);
        var restTip = owner.WorldNow("iv_ochinko_f") - owner.WorldNow("iv_ochinko_a");
        for (var frame = 0; frame < 300 && (frame == 0 || hand.Act != null); frame++)
        {
            world.Frame();
            landed |= world.Engine.Landed.Count > 0;
            if (hand.Act is not { Phase: ActPhase.Stroke })
                continue;

            strokeFrames++;
            var body = new HandBody(actor, "r");
            var along = PalmAlong(body, spot);
            if (hand.Act.Time < Settled)
            {
                (low, high) = (MathF.Min(low, along), MathF.Max(high, along));
                continue;
            }

            (low, high) = (MathF.Min(low, along), MathF.Max(high, along));
            deepest = MathF.Max(deepest, Inside(body, spot));
            worstRound = Math.Min(worstRound, FingersRound(body, spot));
            var axis = LinkEngine.ShaftAt(spot, along).Way;
            turnedWrong = MathF.Max(turnedWrong, MathF.Abs(Vector3.Dot(body.PalmNormal, axis)));
            leastFelt = MathF.Min(leastFelt, Math.Clamp(MathF.Max(b.PetPulse, b.PetPeak) / LinkEngine.PetMost, 0f, 1f));
            b.PetPeak = 0f;
            mostBent = MathF.Max(mostBent, DeformMath.AngleDegrees(owner.WorldNow("iv_ochinko_f") - owner.WorldNow("iv_ochinko_a"), restTip));
        }

        var length = spot.ShaftLength;
        t.Check($"stroke: a click on it is a pet that lands and strokes ({strokeFrames} frames)", landed && strokeFrames > 30);
        t.Check($"stroke: along the shaft, from near the base ({low * 100f:F1} cm) to near the tip ({high * 100f:F1} of {length * 100f:F1} cm) and back",
            low < length * 0.45f && high > length * 0.75f && high - low > 0.04f && high < length);
        t.Check($"stroke: the hand is closed round it all the while, once it has closed ({worstRound} of 4 fingers round at the least), and never inside it ({deepest * 1000f:F1} mm at the deepest)",
            worstRound >= 3 && deepest < 0.0015f);
        t.Check($"stroke: the palm faces the shaft across it, never along it ({turnedWrong:F2})", turnedWrong < 0.4f);
        t.Check($"stroke: for a toy, being stroked is being petted, all the while it is stroked, not only as the hand lands ({leastFelt * 100f:F0} % at the least)", landed && leastFelt > 0.9f);
        t.Check($"stroke: the shaft gives a little toward the hand, bending along the chain ({mostBent:F1} degrees at the most)", mostBent is > 0.5f and < LinkEngine.ShaftBend * 1.5f);
        world.Run(240);
        t.Check("stroke: afterwards the hand is back and nothing of it stays", hand.Act == null && !world.Engine.HasWeight);
        world.Frame();
        t.Check("stroke: no bone holds anything of it", actor.PoseIsUntouched(out _) && owner.PoseIsUntouched(out _));

        var chain = new[] { "iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f" };
        var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(-1f, 1f, 0f)), 0.45f);
        var pivot = owner.Rest("iv_ochinko_a").Pos;
        foreach (var name in chain)
            owner.Rest(name).Pos = pivot + Vector3.Transform(owner.Rest(name).Pos - pivot, turn);
        world.Run(2);
        hand.Asked = Ask(b, spot.Setup.Name, ActKind.Tap);
        (deepest, turnedWrong, worstRound, strokeFrames) = (float.MinValue, 0f, 4, 0);
        var roundFrames = 0;
        for (var frame = 0; frame < 300 && (frame == 0 || hand.Act != null); frame++)
        {
            world.Frame();
            if (hand.Act is not { Phase: ActPhase.Stroke })
                continue;

            strokeFrames++;
            if (hand.Act.Time < Settled)
                continue;

            var body = new HandBody(actor, "r");
            deepest = MathF.Max(deepest, Inside(body, spot));
            var round = FingersRound(body, spot);
            worstRound = Math.Min(worstRound, round);
            roundFrames += round >= 3 ? 1 : 0;
            turnedWrong = MathF.Max(turnedWrong, MathF.Abs(Vector3.Dot(body.PalmNormal, LinkEngine.ShaftAt(spot, PalmAlong(body, spot)).Way)));
        }

        var settled = MathF.Max(1, strokeFrames - 6);
        t.Check($"stroke: on a shaft bent up and aside the hand turns with it ({turnedWrong:F2}), closed round it ({roundFrames * 100f / settled:F0} % of the time with three fingers or more round it, {worstRound} at the least) and never inside ({deepest * 1000f:F1} mm)",
            strokeFrames > 30 && turnedWrong < 0.4f && roundFrames >= settled * 0.8f && worstRound >= 1 && deepest < 0.0015f);
    }

    private static void TwoHands(T t)
    {
        using var owner = Owner(new Vector3(0f, 0f, 0.40f), 180f, girth: 1f);
        LongerChain(owner, 1.4f);
        using var actor = Actor(Vector3.Zero, 0f);
        var (world, a, b) = Scene(actor, owner);
        var spot = Shaft(b);
        var (right, left) = (HandOf(a, true), HandOf(a, false));

        right.Asked = Ask(b, spot.Setup.Name, ActKind.Tap);
        left.Asked = Ask(b, spot.Setup.Name, ActKind.Tap);
        var (worstApart, worstStep, deepest, strokes, together) = (0f, 0f, float.MinValue, 0, true);
        var spacing = 0f;
        float? lastR = null, lastL = null;
        var overlap = float.MinValue;
        for (var frame = 0; frame < 400 && (frame == 0 || right.Act != null || left.Act != null); frame++)
        {
            world.Frame();
            if (right.Act is not { } ra || left.Act is not { } la)
                continue;

            together &= ra.Phase == la.Phase || ra.Phase == ActPhase.Return || la.Phase == ActPhase.Return;
            if (ra.Phase != ActPhase.Stroke || la.Phase != ActPhase.Stroke)
                continue;

            strokes++;
            spacing = ra.ShaftSpacing;
            var (rb, lb) = (new HandBody(actor, "r"), new HandBody(actor, "l"));
            var (sr, sl) = (PalmAlong(rb, spot), PalmAlong(lb, spot));
            if (ra.ShaftLaneNow * la.ShaftLaneNow < -0.98f)
                worstApart = MathF.Max(worstApart, MathF.Abs(MathF.Abs(sr - sl) - spacing));
            if (lastR is { } r0 && lastL is { } l0)
                worstStep = MathF.Max(worstStep, MathF.Abs((sr - r0) - (sl - l0)));
            (lastR, lastL) = (sr, sl);
            deepest = MathF.Max(deepest, MathF.Max(Inside(rb, spot), Inside(lb, spot)));
            overlap = MathF.Max(overlap, ClaspMeter.Overlap(rb, lb).Depth);
        }

        t.Check($"two hands: both take the shaft and come down together ({strokes} frames stroking together)", strokes > 30 && together);
        t.Check($"two hands: one behind the other, a hand's width apart ({spacing * 100f:F1} cm, off by {worstApart * 1000f:F1} mm at the most)",
            spacing > 0.04f && worstApart < 0.006f);
        t.Check($"two hands: in step, as one long stroke (they move apart by {worstStep * 1000f:F2} mm in a frame at the most)", worstStep < 0.002f);
        t.Check($"two hands: neither inside the shaft ({deepest * 1000f:F1} mm) nor in the other hand ({overlap * 1000f:F1} mm)", deepest < 0.0015f && overlap < 0.002f);
        world.Run(240);

        PartTemplates.SetAllow(b.Setup, PartTemplates.Shaft, Allow.Pet, true);
        var busy = Ask(b, spot.Setup.Name, ActKind.Hold, new Vector2(0f, -0.02f));
        left.Asked = busy;
        world.Run(30);
        right.Asked = Ask(b, spot.Setup.Name, ActKind.Tap);
        world.Run(3);
        t.Check("two hands: while one hand holds it, the other does not pet it as well, and the log says why",
            right.Act == null && left.Act is { Kind: ActKind.Hold } && world.Notes.Any(n => n.Contains("the other hand does something else there")));
        left.Asked = null;
        world.Run(120);

        using var shortOwner = Owner(new Vector3(0f, 0f, 0.40f), 180f);
        LongerChain(shortOwner, 0.8f);
        using var actor2 = Actor(Vector3.Zero, 0f);
        var (w2, a2, b2) = Scene(actor2, shortOwner);
        var shortSpot = Shaft(b2);
        HandOf(a2, true).Asked = Ask(b2, shortSpot.Setup.Name, ActKind.Tap);
        HandOf(a2, false).Asked = Ask(b2, shortSpot.Setup.Name, ActKind.Tap);
        w2.Run(20);
        t.Check($"two hands: on a short one ({shortSpot.ShaftLength * 100f:F0} cm) only one hand goes, and the log says why",
            (HandOf(a2, true).Act != null) != (HandOf(a2, false).Act != null) && w2.Notes.Any(n => n.Contains("no room for two hands")));
    }

    /// <summary> Makes a body's chain longer or shorter by this much, as a bigger or smaller one is. </summary>

    private static void LongerChain(FakeCharacter owner, float factor)
    {
        var start = owner.Rest("iv_ochinko_a").Pos;
        for (var i = 1; i < 6; i++)
        {
            var bone = owner.Rest($"iv_ochinko_{(char)('a' + i)}");
            bone.Pos = start + new Vector3(0f, 0f, 0.025f * i * factor);
        }

        owner.ResetPose();
    }

    private static void AHold(T t)
    {
        using var owner = Owner(new Vector3(0f, 0f, 0.40f), 180f);
        LongerChain(owner, 1.4f);
        using var actor = Actor(Vector3.Zero, 0f);
        var (world, a, b) = Scene(actor, owner);
        var spot = Shaft(b);
        var hand = HandOf(a, true);
        var ask = Ask(b, spot.Setup.Name, ActKind.Hold, new Vector2(0f, -0.04f));
        hand.Asked = ask;
        for (var frame = 0; frame < 60; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        var first = new HandBody(actor, "r");
        var at = PalmAlong(first, spot);
        var wanted = spot.ShaftLength * 0.5f - 0.04f;
        t.Check($"hold: the hand takes hold where it was put ({at * 100f:F1} cm from the base for {wanted * 100f:F1}), closed round it ({FingersRound(first, spot)} of 4), not inside ({Inside(first, spot) * 1000f:F1} mm, {Deepest})",
            hand.Act is { Phase: ActPhase.Held } && MathF.Abs(at - wanted) < 0.012f && FingersRound(first, spot) >= 3 && Inside(first, spot) < 0.0015f);
        t.Check("hold: the body feels it for as long as it lasts", b.GrabbedLevel > 0.3f);

        var (deepest, worstRound) = (float.MinValue, 4);
        for (var frame = 0; frame < 90; frame++)
        {
            ask.On = new Vector2(0f, -0.04f + 0.07f * frame / 89f);
            ask.Quiet = 0f;
            world.Frame();
            var body = new HandBody(actor, "r");
            deepest = MathF.Max(deepest, Inside(body, spot));
            worstRound = Math.Min(worstRound, FingersRound(body, spot));
        }

        world.Run(20);
        var then = PalmAlong(new HandBody(actor, "r"), spot);
        var (_, high) = LinkEngine.ShaftRange(spot, LinkEngine.HandWidth(hand));
        var expected = MathF.Min(spot.ShaftLength * 0.5f + 0.03f, high);
        t.Check($"hold: moved along it, the hand follows ({then * 100f:F1} cm for {expected * 100f:F1}), closed round it all the way ({worstRound} of 4) and never inside ({deepest * 1000f:F1} mm)",
            MathF.Abs(then - expected) < 0.012f && worstRound >= 3 && deepest < 0.0015f);

        ask.On = new Vector2(0f, 0.3f);
        for (var frame = 0; frame < 40; frame++)
        {
            ask.Quiet = 0f;
            world.Frame();
        }

        var past = PalmAlong(new HandBody(actor, "r"), spot);
        t.Check($"hold: asked past the tip, it stays on, near the tip ({past * 100f:F1} cm along, {high * 100f:F1} the most, the tip at {spot.ShaftLength * 100f:F1})",
            hand.Act is { Phase: ActPhase.Held } && past <= high + 0.008f && past < spot.ShaftLength - 0.01f);
        hand.Asked = null;
        world.Run(200);
        t.Check("hold: let go, the hand comes back and the shaft is as it was", hand.Act == null && b.Give.Count == 0 && owner.PoseIsUntouched(out _));

        var (right, left) = (HandOf(a, true), HandOf(a, false));
        var (one, two) = (Ask(b, spot.Setup.Name, ActKind.Hold), Ask(b, spot.Setup.Name, ActKind.Hold));
        (right.Asked, left.Asked) = (one, two);
        for (var frame = 0; frame < 90; frame++)
        {
            (one.Quiet, two.Quiet) = (0f, 0f);
            world.Frame();
        }

        var (rb, lb) = (new HandBody(actor, "r"), new HandBody(actor, "l"));
        var apart = MathF.Abs(PalmAlong(rb, spot) - PalmAlong(lb, spot));
        t.Check($"hold: with both hands, both hold it, {apart * 100f:F1} cm apart along it ({right.Act?.ShaftSpacing * 100f:F1} wanted), closed round it ({FingersRound(rb, spot)} and {FingersRound(lb, spot)} of 4)",
            right.Act is { Phase: ActPhase.Held } && left.Act is { Phase: ActPhase.Held } && MathF.Abs(apart - right.Act.ShaftSpacing) < 0.006f
            && FingersRound(rb, spot) >= 3 && FingersRound(lb, spot) >= 3 && Inside(rb, spot) < 0.0015f && Inside(lb, spot) < 0.0015f);
        (right.Asked, left.Asked) = (null, null);
        world.Run(200);
    }

    /// <summary> A long, thick shaft whose skin was measured: as the game's own measure gave it, round each bone and past the last. </summary>
    private static BodySurface MeasuredShaft()
    {
        var surface = new BodySurface();
        float[] round = [0.025f, 0.025f, 0.023f, 0.025f, 0.026f, 0.024f];
        for (var i = 0; i < 6; i++)
            surface.SetShaft(SurfaceRules.ShaftChain[i], round[i]);
        (surface.ShaftTip, surface.ShaftTipRound) = (0.046f, 0.019f);
        return surface;
    }

    /// <summary> Where a shaft's skin was measured, a hand goes to where the skin ends, and lies on it there. </summary>
    private static void ToTheEnd(T t)
    {
        const float girth = 1.3f, longer = 1.7f, lastBone = 0.025f * 5f * longer;
        using var owner = Owner(new Vector3(0f, 0f, 0.55f), 180f, girth);
        LongerChain(owner, longer);
        using var actor = Actor(Vector3.Zero, 0f);
        var (world, a, b) = Scene(actor, owner);
        var spot = Shaft(b);
        var guessed = spot.ShaftLength;
        b.Surface = MeasuredShaft();
        world.Run(2);
        var end = spot.ShaftLength;
        var thickest = 0f;
        for (var i = 0; i < spot.ShaftCount; i++)
            thickest = MathF.Max(thickest, spot.ShaftRadius[i]);
        t.Check($"end: the place ends where the skin does, {(end - lastBone) * 100f:F1} cm past the last bone for 4.6 measured (a guess gave {(guessed - lastBone) * 100f:F1}), and is narrower there ({spot.ShaftRadius[spot.ShaftCount - 1] * 1000f:F0} mm) than at its thickest ({thickest * 1000f:F0} mm)",
            MathF.Abs(end - lastBone - 0.046f) < 0.002f && spot.ShaftRadius[spot.ShaftCount - 1] < thickest - 0.004f && thickest < 0.026f * girth + 0.002f);

        var (right, left) = (HandOf(a, true), HandOf(a, false));
        var width = LinkEngine.HandWidth(right);
        var one = Ask(b, spot.Setup.Name, ActKind.Hold, new Vector2(0f, 0.5f));
        right.Asked = one;
        for (var frame = 0; frame < 120; frame++)
        {
            one.Quiet = 0f;
            world.Frame();
        }

        var body = new HandBody(actor, "r");
        var at = PalmAlong(body, spot);
        var middle = (body.Palm[0] + body.Palm[1] + body.Palm[2] + body.Palm[3]) * 0.25f;
        var here = LinkEngine.ShaftAt(spot, at);
        var off = Vector3.Distance(middle, here.At) - body.PalmRadius - here.Radius;
        t.Check($"end: held and asked past it, the hand goes to the end: its palm {(end - at) * 100f:F1} cm short of it, so the hand ({width * 100f:F1} cm wide) covers it, {off * 100f:F1} cm off the skin at its middle, closed round it ({FingersRound(body, spot)} of 4), not inside ({Inside(body, spot) * 1000f:F1} mm)",
            right.Act is { Phase: ActPhase.Held } && end - at < width * 0.5f - 0.005f && off < 0.022f && FingersRound(body, spot) >= 3 && Inside(body, spot) < 0.0015f);

        var two = Ask(b, spot.Setup.Name, ActKind.Hold, new Vector2(0f, 0.5f));
        left.Asked = two;
        for (var frame = 0; frame < 120; frame++)
        {
            (one.Quiet, two.Quiet) = (0f, 0f);
            world.Frame();
        }

        var (rb, lb) = (new HandBody(actor, "r"), new HandBody(actor, "l"));
        var (front, back) = (MathF.Max(PalmAlong(rb, spot), PalmAlong(lb, spot)), MathF.Min(PalmAlong(rb, spot), PalmAlong(lb, spot)));
        t.Check($"end: with both hands the one in front is as near the end ({(end - front) * 100f:F1} cm short), the other a hand behind it ({(front - back) * 100f:F1} cm), both closed round it ({FingersRound(rb, spot)} and {FingersRound(lb, spot)} of 4)",
            end - front < width * 0.5f - 0.005f && MathF.Abs(front - back - (right.Act?.ShaftSpacing ?? 0f)) < 0.006f && FingersRound(rb, spot) >= 3 && FingersRound(lb, spot) >= 3);
        (right.Asked, left.Asked) = (null, null);
        world.Run(200);

        foreach (var bone in owner.Partials.SelectMany(p => p.Bones).Where(x => x.Name.StartsWith("iv_ochinko_", StringComparison.Ordinal)))
            bone.Scale = new Vector3(girth, girth, 1.5f);
        owner.ResetPose();
        world.Run(2);
        t.Check($"end: on bones made half as long again, the skin past the last one is too ({(spot.ShaftLength - lastBone) * 100f:F1} cm for {0.046f * 1.5f * 100f:F1})", MathF.Abs(spot.ShaftLength - lastBone - 0.046f * 1.5f) < 0.003f);
    }

    /// <summary> The balls: a place of their own below a penis that is on, to pet and to hold. </summary>
    private static void TheBalls(T t)
    {
        (World World, Member A, Member B, SpotState? Place) Begin(FakeCharacter actor, FakeCharacter owner)
        {
            var (world, a, b) = Scene(actor, owner);
            PartTemplates.SetAllow(b.Setup, PartTemplates.Balls, Allow.Pet, true);
            PartTemplates.SetAllow(b.Setup, PartTemplates.Balls, Allow.Grab, true);
            world.Run(2);
            return (world, a, b, b.Spots.FirstOrDefault(s => s.Facts.Balls));
        }

        static float Moved(FakeCharacter body)
            => MathF.Max(Vector3.Distance(body.Now("iv_kougan_l").Pos, body.Rest("iv_kougan_l").Pos), Vector3.Distance(body.Now("iv_kougan_r").Pos, body.Rest("iv_kougan_r").Pos));

        {
            using var owner = Owner(new Vector3(0f, 0f, 0.40f), 180f, balls: true);
            using var actor = Actor(Vector3.Zero, 0f);
            var (world, a, b, place) = Begin(actor, owner);
            var between = (owner.WorldNow("iv_kougan_l") + owner.WorldNow("iv_kougan_r")) * 0.5f;
            var facesActor = place != null ? Vector3.Dot(place.WorldOut, Vector3.Normalize(new Vector3(0f, 0f, -1f))) : 0f;
            t.Check($"balls: the place lies between the two bones that carry them, {(place != null ? Vector3.Distance(place.WorldPos, between) * 100f : -1f):F1} cm out on the skin below and in front, in the middle of the body",
                place is { Found: true } && MathF.Abs(Vector3.Distance(place.WorldPos, between) - 0.04f) < 0.002f && place.WorldPos.Y < between.Y - 0.015f && facesActor > 0.6f
                && MathF.Abs(place.WorldPos.X) < 0.002f && SoftParts.SideOf(place.Setup).Length == 0);
            if (place == null)
                return;

            var hand = HandOf(a, true);
            hand.Asked = Ask(b, place.Setup.Name, ActKind.Tap);
            var (landed, gave, felt, leaned) = (false, 0f, 0f, 0f);
            for (var frame = 0; frame < 150; frame++)
            {
                world.Frame();
                landed |= world.Engine.Landed.Count > 0;
                leaned = MathF.Max(leaned, a.Lean.Length() * 180f / MathF.PI);
                gave = MathF.Max(gave, Moved(owner));
                felt = MathF.Max(felt, b.Sensitive);
            }

            t.Check($"balls: standing in front, a pet lands on them, leaning over a little for it ({leaned:F0} degrees); they give under the hand ({gave * 1000f:F1} mm) and the body feels it ({felt:F2})",
                landed && leaned is > 3f and < 45f && gave is > 0.001f and < 0.03f && felt > 0.2f);
            world.Run(240);
            t.Check($"balls: afterwards they hang as before ({Moved(owner) * 1000f:F2} mm off)", hand.Act == null && Moved(owner) < 0.0005f && actor.PoseIsUntouched(out _));

            var ask = Ask(b, place.Setup.Name, ActKind.Hold);
            hand.Asked = ask;
            for (var frame = 0; frame < 120; frame++)
            {
                ask.Quiet = 0f;
                world.Frame();
            }

            var gap = Vector3.Distance(hand.ShownGripWorld, place.WorldPos);
            t.Check($"balls: a hand takes hold of them and stays on them ({gap * 100f:F1} cm from the place), and the body feels it for as long as it lasts ({b.GrabbedLevel:F2})",
                hand.Act is { Phase: ActPhase.Held } && ReferenceEquals(hand.Act.Spot, place) && gap < 0.06f && b.GrabbedLevel > 0.3f);

            hand.Asked = null;
            world.Run(240);
            b.Setup.Plugs![0].Enabled = false;
            world.Run(2);
            hand.Asked = Ask(b, place.Setup.Name, ActKind.Tap);
            world.Run(30);
            t.Check($"balls: with the penis part off they are no place (\"{place.Problem}\"), and nothing begins", !place.Found && place.Problem == "the penis is off" && hand.Act == null && actor.PoseIsUntouched(out _));
        }

        {
            using var owner = Owner(new Vector3(0f, 0f, 0.40f), 180f);
            using var actor = Actor(Vector3.Zero, 0f);
            var (_, _, _, place) = Begin(actor, owner);
            t.Check("balls: a body without their bones has no such place", place is { Found: false, NotOnBody: true });
        }

        t.Check("balls: on the skin's map they lie next to the crotch and the inner thighs, so a hold slides on from them",
            SkinMap.NextTo(PartTemplates.Balls, PartTemplates.Crotch, true) && SkinMap.NextTo(PartTemplates.InnerThighs, PartTemplates.Balls, false) && !SkinMap.NextTo(PartTemplates.Balls, PartTemplates.Belly, true));
    }

    private static void NotForEveryone(T t)
    {
        foreach (var (why, set) in new (string, Action<World, Member, Member>)[]
                 {
                     ("adult content off here", (w, _, _) => w.Engine.AllowAdult = false),
                     ("adult content off for the one who does it", (_, a, _) => a.Setup.Adult = false),
                     ("the one who does it a body without adult content (a Lalafell)", (_, a, _) => a.NoAdult = true),
                     ("the one it is done to a body without adult content", (_, _, b) => b.NoAdult = true),
                     ("not allowed for pets there", (_, _, b) => PartTemplates.SetAllow(b.Setup, PartTemplates.Shaft, Allow.Pet, false)),
                     ("the penis part off", (_, _, b) => b.Setup.Plugs![0].Enabled = false),
                 })
        {
            using var owner = Owner(new Vector3(0f, 0f, 0.40f), 180f);
            using var actor = Actor(Vector3.Zero, 0f);
            var (world, a, b) = Scene(actor, owner);
            var spot = Shaft(b);
            set(world, a, b);
            world.Run(2);
            var hand = HandOf(a, true);
            hand.Asked = Ask(b, spot.Setup.Name, ActKind.Tap);
            world.Run(40);
            t.Check($"adults: with {why}, nothing begins and nothing moves", hand.Act == null && world.Engine.Landed.Count == 0 && actor.PoseIsUntouched(out _) && owner.PoseIsUntouched(out _));
        }

        var setup = CharacterSetup.CreateOpen("Someone");
        var place = setup.Spots!.First(s => s.Template == PartTemplates.Shaft);
        place.Enabled = true;
        place.Bone = "j_kosi";
        setup.Sanitize();
        t.Check("adults: a hand never rests on it, and it has no bones of its own, whatever a setup says", !place.Enabled && place.Bone.Length == 0 && place.Pet && place.Grab);
        PartTemplates.SetAllow(setup, PartTemplates.Shaft, Allow.Rest, true);
        t.Check("adults: switching resting on for it does nothing", !PartTemplates.IsOn(setup, PartTemplates.Shaft));
    }

    private static void InASocket(T t)
    {
        using var owner = Owner(new Vector3(0f, 0f, 0.40f), 180f);
        LongerChain(owner, 1.6f);
        using var actor = Actor(new Vector3(-0.30f, 0f, 0.10f), 50f);
        using var socketBody = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.14f), 0f);
        var (world, a, b) = Scene(actor, owner);
        var s = world.Add(socketBody, "Socket");
        foreach (var hand in s.Setup.Hands!)
            hand.Enabled = false;
        b.Setup.Plugs![0].Reach = 2.5f;
        world.Run(240);
        var spot = Shaft(b);
        var plug = b.Plugs[0];
        var right = HandOf(a, true);
        right.Asked = Ask(b, spot.Setup.Name, ActKind.Tap);
        var (furthest, strokes, deepest, where) = (0f, 0, float.MinValue, string.Empty);
        for (var frame = 0; frame < 300 && (frame == 0 || right.Act != null); frame++)
        {
            world.Frame();
            if (right.Act is not { Phase: ActPhase.Stroke })
                continue;

            strokes++;
            var body = new HandBody(actor, "r");
            var along = LinkEngine.ShaftNearest(spot, body.Palm[3]);
            furthest = MathF.Max(furthest, MathF.Max(along, LinkEngine.ShaftNearest(spot, body.Palm[2])));
            var inside = Inside(body, spot);
            if (inside > deepest)
                (deepest, where) = (inside, FormattableString.Invariant($"{Deepest} at {right.Act.Time:F2} s"));
        }

        t.Check($"socket: with {plug.Depth * 100f:F1} cm in, a stroke stays on the part outside: the hand's edge {furthest * 100f:F1} cm along at the most, the entrance at {spot.ShaftOutside * 100f:F1} cm ({strokes} frames), never inside it ({deepest * 1000f:F1} mm, {where})",
            plug.Target != null && plug.Depth > 0.02f && strokes > 20 && furthest <= spot.ShaftOutside + 0.002f && deepest < 0.006f);

        b.Setup.Plugs[0].Reach = 2.5f;
        socketBody.Place(new Vector3(0f, 0f, 0.25f), 0f, 1f);
        world.Run(240);
        right.Asked = Ask(b, spot.Setup.Name, ActKind.Tap);
        world.Run(20);
        var (low, high) = LinkEngine.ShaftRange(spot, LinkEngine.HandWidth(right));
        t.Check($"socket: with only {spot.ShaftOutside * 100f:F1} cm outside, no hand goes on it, and the log says why",
            high < low && right.Act == null && world.Notes.Any(n => n.Contains("(in use)")));
    }

    private static void WhatTravels(T t)
    {
        var setup = CharacterSetup.CreateOpen("Someone");
        setup.Sanitize();
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var sent, out _);
        var place = (sent.Spots ?? []).FirstOrDefault(s => s.Template == PartTemplates.Shaft);
        t.Check("travels: the place goes to pairs with the setup, for pets and holds, never to rest on", ok && place is { Enabled: false, Pet: true, Grab: true, Bone.Length: 0 });
        ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup, adult: false), out sent, out _);
        t.Check("travels: with adult content off it does not go out", ok && (sent.Spots ?? []).All(s => s.Template != PartTemplates.Shaft));

        ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var older, out _);
        foreach (var spot in older.Spots ?? [])
        {
            if (spot.Template == PartTemplates.Shaft)
                spot.Template = string.Empty;
        }

        using var owner = Owner(new Vector3(0f, 0f, 0.40f), 180f);
        using var actor = Actor(Vector3.Zero, 0f);
        var (world, a, b) = Scene(actor, owner, allow: false);
        b.Setup = older;
        world.Run(2);
        var unknown = b.Spots.First(s => s.Setup.Name == place?.Name && s.Setup.Template.Length == 0);
        var hand = HandOf(a, true);
        hand.Asked = Ask(b, unknown.Setup.Name, ActKind.Tap);
        world.Run(30);
        t.Check("travels: to a plugin that does not know the place it is no place at all: never found, never petted",
            ok && !unknown.Found && unknown.NotOnBody && hand.Act == null && actor.PoseIsUntouched(out _));
    }

    /// <summary> "hands FOLDER WORD": draws a hand stroking, two hands, a hold and a bent shaft into FOLDER as hands-stroke-NAME-WORD.png. </summary>
    public static void Draw(string folder, string word)
    {
        void Save(string name, FakeCharacter actor, SpotState spot, IEnumerable<string> sides, string caption)
        {
            var hands = sides.Select(side => new HandBody(actor, side)).ToList();
            var axis = LinkEngine.ShaftAt(spot, spot.ShaftLength * 0.5f).Way;
            var up = Vector3.UnitY - axis * Vector3.Dot(Vector3.UnitY, axis);
            up = up.LengthSquared() > 1e-4f ? Vector3.Normalize(up) : Vector3.UnitZ;
            var across = Vector3.Normalize(Vector3.Cross(axis, up));
            var eye = Vector3.Normalize(hands[0].Elbow - hands[0].Wrist);
            HandPicture.View[] views =
            [
                new(across, Vector3.UnitY, "SIDE"),
                new(-up, -axis, "FROM ABOVE"),
                new(-axis, Vector3.UnitY, "ALONG IT FROM THE TIP"),
                new(-eye, Vector3.UnitY, "FROM THE ARM"),
            ];
            var path = Path.Combine(folder, $"hands-stroke-{name}-{word}.png");
            var inside = hands.Max(h => Inside(h, spot));
            var round = string.Join("/", hands.Select(h => FingersRound(h, spot)));
            HandPicture.Save(path, hands, FormattableString.Invariant($"{caption}: inside {inside * 1000f:F1} mm, fingers round {round}"), 320, views, Solids(spot));
            Console.WriteLine(FormattableString.Invariant($"{path}: inside {inside * 1000f:F1} mm, fingers round {round}"));
        }

        Directory.CreateDirectory(folder);

        {
            using var owner = Owner(new Vector3(0f, 0f, 0.40f), 180f);
            using var actor = Actor(Vector3.Zero, 0f);
            var (world, a, b) = Scene(actor, owner);
            var spot = Shaft(b);
            var hand = HandOf(a, true);
            hand.Asked = Ask(b, spot.Setup.Name, ActKind.Tap);
            var shots = new[] { (0.05f, "base"), (0.5f, "middle"), (1f, "tip") };
            var taken = new HashSet<string>();
            for (var frame = 0; frame < 300 && (frame == 0 || hand.Act != null); frame++)
            {
                world.Frame();
                if (hand.Act is not { Phase: ActPhase.Stroke } act)
                    continue;

                var phase = act.Time / act.StrokeFor;
                var share = 0.5f - 0.5f * MathF.Cos(MathF.PI * MathF.Min(phase, 1f));
                foreach (var (at, name) in shots)
                {
                    if (!taken.Contains(name) && phase <= 1f && share >= at - 0.04f)
                    {
                        taken.Add(name);
                        Save($"one-{name}", actor, spot, ["r"], $"one hand, stroke {name}");
                    }
                }
            }
        }

        {
            using var owner = Owner(new Vector3(0f, 0f, 0.40f), 180f);
            LongerChain(owner, 1.4f);
            using var actor = Actor(Vector3.Zero, 0f);
            var (world, a, b) = Scene(actor, owner);
            var spot = Shaft(b);
            HandOf(a, true).Asked = Ask(b, spot.Setup.Name, ActKind.Tap);
            HandOf(a, false).Asked = Ask(b, spot.Setup.Name, ActKind.Tap);
            var done = false;
            for (var frame = 0; frame < 300 && !done; frame++)
            {
                world.Frame();
                if (HandOf(a, true).Act is { Phase: ActPhase.Stroke } act && act.Time > act.StrokeFor * 1.5f)
                {
                    Save("two", actor, spot, ["r", "l"], "two hands, mid-stroke");
                    done = true;
                }
            }
        }

        {
            using var owner = Owner(new Vector3(0f, 0f, 0.40f), 180f);
            var pivot = owner.Rest("iv_ochinko_a").Pos;
            var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(-1f, 1f, 0f)), 0.45f);
            for (var i = 1; i < 6; i++)
            {
                var bone = owner.Rest($"iv_ochinko_{(char)('a' + i)}");
                bone.Pos = pivot + Vector3.Transform(bone.Pos - pivot, turn);
            }

            owner.ResetPose();
            using var actor = Actor(Vector3.Zero, 0f);
            var (world, a, b) = Scene(actor, owner);
            var spot = Shaft(b);
            var hand = HandOf(a, true);
            hand.Asked = Ask(b, spot.Setup.Name, ActKind.Tap);
            var worst = (Inside: float.MinValue, Frame: 0);
            for (var frame = 0; frame < 200 && (frame == 0 || hand.Act != null); frame++)
            {
                world.Frame();
                if (hand.Act is { Phase: ActPhase.Stroke } act && act.Time > Settled)
                {
                    var inside = Inside(new HandBody(actor, "r"), spot);
                    if (inside > worst.Inside)
                        worst = (inside, frame);
                }
            }

            hand.Asked = null;
            world.Run(200);
            hand.Asked = Ask(b, spot.Setup.Name, ActKind.Tap);
            for (var frame = 0; frame < 200 && (frame == 0 || hand.Act != null); frame++)
            {
                world.Frame();
                if (frame == worst.Frame)
                    Save("bent", actor, spot, ["r"], $"stroke on a bent one, worst frame {frame}");
            }
        }

        {
            using var owner = Owner(new Vector3(0f, 0f, 0.40f), 180f);
            LongerChain(owner, 1.6f);
            using var actor = Actor(new Vector3(-0.30f, 0f, 0.10f), 50f);
            using var socketBody = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.14f), 0f);
            var (world, a, b) = Scene(actor, owner);
            var s3 = world.Add(socketBody, "Socket");
            foreach (var h in s3.Setup.Hands!)
                h.Enabled = false;
            b.Setup.Plugs![0].Reach = 2.5f;
            world.Run(240);
            var spot = Shaft(b);
            var hand = HandOf(a, true);
            hand.Asked = Ask(b, spot.Setup.Name, ActKind.Tap);
            var shot = false;
            for (var frame = 0; frame < 300 && (frame == 0 || hand.Act != null); frame++)
            {
                world.Frame();
                if (!shot && hand.Act is { Phase: ActPhase.Stroke } act && act.Time > 0.45f)
                {
                    Save("socket", actor, spot, ["r"], FormattableString.Invariant($"beside, plug in a socket, outside {spot.ShaftOutside * 100f:F1} cm"));
                    shot = true;
                }
            }
        }

        {
            using var owner = Owner(new Vector3(0f, 0f, 0.40f), 180f);
            var pivot = owner.Rest("iv_ochinko_a").Pos;
            var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(-1f, 1f, 0f)), 0.45f);
            for (var i = 1; i < 6; i++)
            {
                var bone = owner.Rest($"iv_ochinko_{(char)('a' + i)}");
                bone.Pos = pivot + Vector3.Transform(bone.Pos - pivot, turn);
            }

            owner.ResetPose();
            using var actor = Actor(Vector3.Zero, 0f);
            var (world, a, b) = Scene(actor, owner);
            var spot = Shaft(b);
            var ask = Ask(b, spot.Setup.Name, ActKind.Hold);
            HandOf(a, true).Asked = ask;
            for (var frame = 0; frame < 60; frame++)
            {
                ask.Quiet = 0f;
                world.Frame();
            }

            Save("hold-bent", actor, spot, ["r"], "hold on a bent one");
        }
    }
}
