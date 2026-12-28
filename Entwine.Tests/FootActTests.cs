using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Feet that pet and hold as hands do: on a place of another body, and on a penis with one foot or both. </summary>
internal static class FootActTests
{
    private static int serial = 90000;

    public static void Run(T t)
    {
        TheLeg(t);
        OnAPlace(t);
        OnAShaft(t);
        BothFeet(t);
        AHold(t);
        WhereNot(t);
        Sweep(t);
        TooFar(t);
        OddTargets(t);
    }

    /// <summary> The one whose feet do it: sitting, the feet on the ground in front. </summary>
    private static FakeCharacter Giver(Vector3 position, float yaw) => FeetTests.Body(position, yaw, seated: true);

    /// <summary> The one it is done to: a body with a penis, sitting low, facing the other way. </summary>
    private static FakeCharacter Taker(float away, float drop = 0.45f)
    {
        var body = StrokeTests.Owner(new Vector3(0f, 0f, away), 180f);
        foreach (var partial in body.Partials)
        {
            foreach (var bone in partial.Bones)
            {
                if (bone.Name != "n_root")
                    bone.Pos.Y -= drop;
            }
        }

        body.ResetPose();
        return body;
    }

    private static (World World, Member Giver, Member Taker) Scene(FakeCharacter giver, FakeCharacter taker, bool open = false)
    {
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        var a = open ? world.Add(giver, "Giver", CharacterSetup.CreateOpen("Giver")) : world.Add(giver, "Giver");
        var b = world.Add(taker, "Taker", CharacterSetup.CreateOpen("Taker"));
        a.IsLocal = true;
        b.Kin = Kin.Pair;
        a.Setup.Sockets = [];
        a.Setup.Plugs = [];
        b.Setup.Sockets = [];
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        PartTemplates.SetAllow(b.Setup, PartTemplates.Shaft, Allow.Pet, true);
        PartTemplates.SetAllow(b.Setup, PartTemplates.Shaft, Allow.Grab, true);
        world.Run(2);
        return (world, a, b);
    }

    private static ActAsk Ask(Member target, SpotState spot, ActKind kind, Vector2 on = default, int strokes = 0)
        => new() { Serial = ++serial, Kind = kind, Target = target, Spot = spot, Strength = 0.25f, On = on, Strokes = strokes };

    internal static HandState FootOf(Member member, bool right) => member.Feet.First(f => f.Foot && f.IsRight == right);

    private static string Side(HandState foot) => foot.IsRight ? "r" : "l";

    /// <summary> Which way a foot's sole faces and its toes point, in the world, from how its bone is turned. </summary>
    internal static (Vector3 Sole, Vector3 Toes) Lies(FakeCharacter body, HandState foot)
    {
        var ankle = body.Now($"j_asi_d_{Side(foot)}");
        var turned = ankle.Rot * Quaternion.Conjugate(body.Rest($"j_asi_d_{Side(foot)}").Rot);
        Vector3 Way(Vector3 model) => Vector3.Normalize(body.World(ankle.Pos + Vector3.Transform(model, turned)) - body.World(ankle.Pos));
        return (Way(-Vector3.UnitY), Way(Vector3.UnitZ));
    }

    /// <summary> How far the leg's pieces are from as long as they were, in metres, at the worst; and how far the knee is bent, in degrees. </summary>
    private static (float Stretched, float Bent) Leg(FakeCharacter body, HandState foot, float[] lengths)
    {
        var s = Side(foot);
        Vector3[] at = [body.Now($"j_asi_a_{s}").Pos, body.Now($"j_asi_b_{s}").Pos, body.Now($"j_asi_c_{s}").Pos, body.Now($"j_asi_d_{s}").Pos, body.Now($"j_asi_e_{s}").Pos];
        var worst = 0f;
        for (var i = 0; i < 4; i++)
            worst = MathF.Max(worst, MathF.Abs(Vector3.Distance(at[i], at[i + 1]) - lengths[i]));
        return (worst, DeformMath.AngleDegrees(at[1] - at[0], at[3] - at[2]));
    }

    /// <summary> How fast the fastest piece of a leg turned since the rotations in <paramref name="was"/>, in degrees a second; keeps the new ones. </summary>
    private static float Spin(FakeCharacter body, HandState foot, Quaternion[] was, float dt = 1f / 60f)
    {
        var s = Side(foot);
        var most = 0f;
        for (var i = 0; i < 4; i++)
        {
            var now = body.Now($"j_asi_{(char)('a' + i)}_{s}").Rot;
            if (was[i] != default)
                most = MathF.Max(most, 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(now, was[i])))) / DeformMath.RadiansPerDegree / dt);
            was[i] = now;
        }

        return most;
    }

    private static float[] Lengths(FakeCharacter body, HandState foot)
    {
        var s = Side(foot);
        Vector3[] at = [body.Now($"j_asi_a_{s}").Pos, body.Now($"j_asi_b_{s}").Pos, body.Now($"j_asi_c_{s}").Pos, body.Now($"j_asi_d_{s}").Pos, body.Now($"j_asi_e_{s}").Pos];
        return [Vector3.Distance(at[0], at[1]), Vector3.Distance(at[1], at[2]), Vector3.Distance(at[2], at[3]), Vector3.Distance(at[3], at[4])];
    }

    private static void TheLeg(T t)
    {
        var (thigh, knee, shin) = (0.36f, 0.06f, 0.39f);
        var falls = true;
        for (var k = 1; k <= 20; k++)
            falls &= LegSolve.Reach(thigh, knee, shin, k * LegSolve.BendMost / 20f) < LegSolve.Reach(thigh, knee, shin, (k - 1) * LegSolve.BendMost / 20f);
        t.Check("leg: the more the knee bends, the nearer the ankle is to the hip", falls);

        var worst = 0f;
        for (var d = 0.35f; d <= 0.80f; d += 0.05f)
            worst = MathF.Max(worst, MathF.Abs(LegSolve.Reach(thigh, knee, shin, LegSolve.For(thigh, knee, shin, d).Bend) - d));
        t.Check($"leg: the bend for a distance puts the ankle that far from the hip ({worst * 1000f:F2} mm off at the most)", worst < 0.0005f);

        var hip = new Vector3(0.1f, 0.9f, 0f);
        var (off, wrongSide, lengthOff, shared) = (0f, false, 0f, 0f);
        foreach (var to in new[] { new Vector3(0.1f, 0.3f, 0.2f), new Vector3(0.3f, 0.7f, 0.5f), new Vector3(-0.1f, 0.5f, 0.4f), new Vector3(0.2f, 1.1f, 0.5f) })
        {
            var side = Vector3.UnitZ;
            var ok = LegSolve.Pose(hip, to, side, thigh, knee, shin, out var thighWay, out var kneeWay, out var shinWay, out var axis);
            var ankle = hip + thighWay * thigh + kneeWay * knee + shinWay * shin;
            off = MathF.Max(off, ok ? Vector3.Distance(ankle, to) : 1f);
            var line = Vector3.Normalize(to - hip);
            var out0 = hip + thighWay * thigh - hip;
            wrongSide |= Vector3.Dot(out0 - line * Vector3.Dot(out0, line), side) < 0f;
            lengthOff = MathF.Max(lengthOff, MathF.Abs(thighWay.Length() - 1f) + MathF.Abs(kneeWay.Length() - 1f) + MathF.Abs(shinWay.Length() - 1f));
            shared = MathF.Max(shared, MathF.Abs(DeformMath.AngleDegrees(thighWay, kneeWay) - DeformMath.AngleDegrees(kneeWay, shinWay)));
            lengthOff = MathF.Max(lengthOff, MathF.Abs(Vector3.Dot(axis, thighWay)) + MathF.Abs(Vector3.Dot(axis, shinWay)));
        }

        t.Check($"leg: posed for a point within reach, the ankle is on it ({off * 1000f:F2} mm off) with the knee out on the side asked for", off < 0.0005f && !wrongSide);
        t.Check($"leg: the knee's bend is shared evenly by its two bones ({shared:F2} degrees apart), all in one plane", shared < 0.05f && lengthOff < 1e-3f);
    }

    private static void OnAPlace(T t)
    {
        using var giver = Giver(Vector3.Zero, 0f);
        using var taker = Taker(0.75f, drop: 0f);
        var (world, a, b) = Scene(giver, taker);
        var foot = FootOf(a, right: true);
        t.Check($"feet as limbs: a body has two, found with their soles (leg {foot.ReachWorld * 100f:F0} cm to the sole)",
            a.Feet.Count == 2 && a.Feet.All(f => f.Found && f.Foot && f.HasPalm) && foot.ReachWorld is > 0.6f and < 1.0f);

        var standing = Lies(giver, foot);
        t.Check($"feet as limbs: standing on the ground the sole faces down and the toes point to the front ({standing.Sole.Y:F2}, {standing.Toes.Z:F2})",
            Vector3.Dot(giver.World(giver.Now("j_asi_d_r").Pos) - foot.ShownGripWorld, Vector3.UnitY) > 0.03f && standing.Sole.Y < -0.95f && standing.Toes.Z > 0.95f);

        SpotState? place = null;
        world.BeforeStep = () =>
        {
            foreach (var spot in b.Spots)
            {
                if (spot.Found && !spot.Adult && !spot.IsShaft && spot.Setup.Pet && world.Engine.WhyNot(foot, b, spot, ActKind.Tap, world.Members, true) == null
                    && (place == null || Vector3.Distance(spot.WorldPos, foot.ShoulderWorld) < Vector3.Distance(place.WorldPos, foot.ShoulderWorld)))
                    place = spot;
            }
        };
        world.Frame();
        world.BeforeStep = null;
        if (place == null)
        {
            t.Check("feet as limbs: a place on the body in front is within a foot's reach", false);
            return;
        }

        var lengths = Lengths(giver, foot);
        foot.Asked = Ask(b, place, ActKind.Tap);
        var (landed, strokes, gap, faces, stretched, most, handsMoved, spin) = (false, 0, 0f, 1f, 0f, 0f, false, 0f);
        var hands = a.Hands.Select(h => giver.Now(h.Setup.End).Pos).ToArray();
        var turns = new Quaternion[4];
        Spin(giver, foot, turns);
        for (var frame = 0; frame < 300 && (frame == 0 || foot.Act != null); frame++)
        {
            world.Frame();
            spin = MathF.Max(spin, Spin(giver, foot, turns));
            landed |= world.Engine.Landed.Count > 0;
            var leg = Leg(giver, foot, lengths);
            (stretched, most) = (MathF.Max(stretched, leg.Stretched), MathF.Max(most, leg.Bent));
            for (var h = 0; h < hands.Length; h++)
                handsMoved |= Vector3.Distance(giver.Now(a.Hands[h].Setup.End).Pos, hands[h]) > 1e-5f;
            if (foot.Act is not { Phase: ActPhase.Stroke } act)
                continue;

            strokes++;
            gap = MathF.Max(gap, Vector3.Distance(foot.ShownGripWorld, act.Point));
            faces = MathF.Min(faces, Vector3.Dot(Lies(giver, foot).Sole, -act.Normal));
        }

        t.Check($"feet as limbs: a pet with a foot on \"{place.Setup.Name}\" lands and strokes ({strokes} frames), the middle of the sole on the skin ({gap * 100f:F1} cm off at the most)",
            landed && strokes > 30 && gap < 0.03f);
        t.Check($"feet as limbs: the sole is turned toward the skin as far as an ankle goes ({MathF.Acos(Math.Clamp(faces, -1f, 1f)) / DeformMath.RadiansPerDegree:F0} degrees off at the most)", faces > 0.5f);
        t.Check($"feet as limbs: the leg keeps its lengths ({stretched * 1000f:F2} mm off at the most), its knee bends as a knee does ({most:F0} degrees at the most), no piece of it turns faster than {LegSolve.TopSpeed / DeformMath.RadiansPerDegree:F0} degrees a second there and back ({spin:F0} at the most); no hand moves",
            stretched < 0.001f && most < LegSolve.BendMost / DeformMath.RadiansPerDegree + 1f && spin < LegSolve.TopSpeed / DeformMath.RadiansPerDegree * 1.01f + 1f && !handsMoved);
        t.Check("feet as limbs: afterwards all is as it was", foot.Act == null && giver.PoseIsUntouched(out _) && taker.PoseIsUntouched(out _));
    }

    private static void OnAShaft(T t)
    {
        using var giver = Giver(Vector3.Zero, 0f);
        using var taker = Taker(0.80f);
        var (world, a, b) = Scene(giver, taker);
        var spot = StrokeTests.Shaft(b);
        var foot = FootOf(a, right: true);
        var lengths = Lengths(giver, foot);
        foot.Asked = Ask(b, spot, ActKind.Tap);
        var (low, high, deepest, furthest, faces, strokeFrames, landed, felt, stretched, jump) = (float.MaxValue, float.MinValue, float.MinValue, 0f, 1f, 0, false, float.MaxValue, 0f, 0f);
        var last = foot.ShownGripWorld;
        for (var frame = 0; frame < 400 && (frame == 0 || foot.Act != null); frame++)
        {
            world.Frame();
            landed |= world.Engine.Landed.Count > 0;
            stretched = MathF.Max(stretched, Leg(giver, foot, lengths).Stretched);
            jump = MathF.Max(jump, Vector3.Distance(foot.ShownGripWorld, last));
            last = foot.ShownGripWorld;
            if (foot.Act is not { Phase: ActPhase.Stroke })
                continue;

            strokeFrames++;
            var s = LinkEngine.ShaftNearest(spot, foot.ShownGripWorld);
            var here = LinkEngine.ShaftAt(spot, s);
            var off = Vector3.Distance(foot.ShownGripWorld, here.At) - here.Radius;
            (low, high) = (MathF.Min(low, s), MathF.Max(high, s));
            (deepest, furthest) = (MathF.Max(deepest, -off), MathF.Max(furthest, off));
            faces = MathF.Min(faces, Vector3.Dot(Lies(giver, foot).Sole, Vector3.Normalize(here.At - foot.ShownGripWorld)));
            felt = MathF.Min(felt, Math.Clamp(MathF.Max(b.PetPulse, b.PetPeak) / LinkEngine.PetMost, 0f, 1f));
            b.PetPeak = 0f;
        }

        var length = spot.ShaftLength;
        t.Check($"footjob: a click on a penis with a foot is a pet that lands and strokes ({strokeFrames} frames)", landed && strokeFrames > 30);
        t.Check($"footjob: the sole goes along it, from {low * 100f:F1} cm to {high * 100f:F1} of {length * 100f:F1} cm and back", high - low > 0.03f && high < length && low > 0f);
        t.Check($"footjob: the sole lies on its skin all the while ({furthest * 1000f:F1} mm off at the most), never in it ({deepest * 1000f:F1} mm at the deepest), and faces it ({MathF.Acos(Math.Clamp(faces, -1f, 1f)) / DeformMath.RadiansPerDegree:F0} degrees off at the most)",
            furthest < 0.012f && deepest < 0.002f && faces > 0.6f);
        t.Check($"footjob: it is felt as being stroked all the while ({felt * 100f:F0} % at the least), and the foot never jumps ({jump * 100f:F1} cm a frame at the most)", felt > 0.9f && jump < 0.05f);
        t.Check($"footjob: the leg keeps its lengths ({stretched * 1000f:F2} mm off at the most); afterwards all is as it was",
            stretched < 0.001f && foot.Act == null && giver.PoseIsUntouched(out _));
    }

    private static void BothFeet(T t)
    {
        using var giver = Giver(Vector3.Zero, 0f);
        using var taker = Taker(0.80f);
        var (world, a, b) = Scene(giver, taker);
        var spot = StrokeTests.Shaft(b);
        var (right, left) = (FootOf(a, true), FootOf(a, false));
        right.Asked = Ask(b, spot, ActKind.Tap);
        left.Asked = Ask(b, spot, ActKind.Tap);
        var (together, opposite, apartAlong, deepest, furthest, crossed, soles) = (0, 1f, 0f, float.MinValue, 0f, false, -1f);
        var (legsApart, kneesCrossed, firstToes, toesTurned) = (float.MaxValue, false, new Vector3[2], 0f);
        for (var frame = 0; frame < 400 && (frame == 0 || right.Act != null || left.Act != null); frame++)
        {
            world.Frame();
            if (right.Act != null || left.Act != null)
            {
                legsApart = MathF.Min(legsApart, LegsApart(giver, "r"));
                kneesCrossed |= giver.Now("j_asi_b_r").Pos.X > giver.Now("j_asi_b_l").Pos.X;
            }

            if (right.Act is not { Phase: ActPhase.Stroke } || left.Act is not { Phase: ActPhase.Stroke })
                continue;

            foreach (var (one, k) in new[] { (right, 0), (left, 1) })
            {
                var toes = Lies(giver, one).Toes;
                firstToes[k] = firstToes[k] == Vector3.Zero ? toes : firstToes[k];
                toesTurned = MathF.Max(toesTurned, DeformMath.AngleDegrees(toes, firstToes[k]));
            }

            together++;
            var (sr, sl) = (LinkEngine.ShaftNearest(spot, right.ShownGripWorld), LinkEngine.ShaftNearest(spot, left.ShownGripWorld));
            var (hr, hl) = (LinkEngine.ShaftAt(spot, sr), LinkEngine.ShaftAt(spot, sl));
            var (wayR, wayL) = (Vector3.Normalize(right.ShownGripWorld - hr.At), Vector3.Normalize(left.ShownGripWorld - hl.At));
            opposite = MathF.Min(opposite, -Vector3.Dot(wayR, wayL));
            apartAlong = MathF.Max(apartAlong, MathF.Abs(sr - sl));
            foreach (var (foot, here) in new[] { (right, hr), (left, hl) })
            {
                var off = Vector3.Distance(foot.ShownGripWorld, here.At) - here.Radius;
                (deepest, furthest) = (MathF.Max(deepest, -off), MathF.Max(furthest, off));
            }

            crossed |= right.ShownGripWorld.X > left.ShownGripWorld.X;
            soles = MathF.Max(soles, Vector3.Dot(Lies(giver, right).Sole, Lies(giver, left).Sole));
        }

        t.Check($"footjob, both feet: they stroke together ({together} frames), one on either side of it ({MathF.Acos(Math.Clamp(opposite, -1f, 1f)) / DeformMath.RadiansPerDegree:F0} degrees short of straight across at the most), level with each other ({apartAlong * 1000f:F1} mm apart along it at the most)",
            together > 30 && opposite > 0.5f && apartAlong < 0.004f);
        t.Check($"footjob, both feet: each sole on its skin ({furthest * 1000f:F1} mm off at the most, {deepest * 1000f:F1} mm in at the deepest), the soles toward each other ({MathF.Acos(Math.Clamp(soles, -1f, 1f)) / DeformMath.RadiansPerDegree:F0} degrees apart at the least), each foot on its own side{(crossed ? " (crossed)" : "")}",
            furthest < 0.012f && deepest < 0.002f && soles < 0.5f && !crossed);
        t.Check($"footjob, both feet: the legs stay {legsApart * 100f:F1} cm apart down to the ankles, bone to bone, the knees do not cross, and the toes keep their way while stroking ({toesTurned:F0} degrees off at the most)",
            legsApart > 0.08f && !kneesCrossed && toesTurned < 45f);
        t.Check("footjob, both feet: afterwards all is as it was", right.Act == null && left.Act == null && giver.PoseIsUntouched(out _));
    }

    private static void AHold(T t)
    {
        using var giver = Giver(Vector3.Zero, 0f);
        using var taker = Taker(0.80f);
        var (world, a, b) = Scene(giver, taker);
        var spot = StrokeTests.Shaft(b);
        var foot = FootOf(a, right: false);
        var ask = Ask(b, spot, ActKind.Hold, new Vector2(0f, -0.03f));
        foot.Asked = ask;
        var (first, then, held, grabbed, spin) = (0f, 0f, 0, 0f, 0f);
        var turns = new Quaternion[4];
        Spin(giver, foot, turns);
        for (var frame = 0; frame < 180; frame++)
        {
            ask.Quiet = 0f;
            if (frame == 90)
                ask.On = new Vector2(0f, 0.03f);
            world.Frame();
            spin = MathF.Max(spin, Spin(giver, foot, turns));
            if (foot.Act is not { Phase: ActPhase.Held })
                continue;

            held++;
            grabbed = MathF.Max(grabbed, b.GrabbedLevel);
            if (frame == 89)
                first = LinkEngine.ShaftNearest(spot, foot.ShownGripWorld);
            if (frame == 179)
                then = LinkEngine.ShaftNearest(spot, foot.ShownGripWorld);
        }

        t.Check($"footjob: held down, the foot stays on it ({held} frames) and goes along it as it is asked to, from {first * 100f:F1} to {then * 100f:F1} cm; the body feels held ({grabbed:F2})",
            held > 150 && then - first > 0.02f && grabbed > 0f);

        foot.Asked = null;
        for (var frame = 0; frame < 120; frame++)
        {
            world.Frame();
            spin = MathF.Max(spin, Spin(giver, foot, turns));
        }

        t.Check($"footjob: let go, the foot goes back and all is as it was; no piece of the leg turned faster than {LegSolve.TopSpeed / DeformMath.RadiansPerDegree:F0} degrees a second all the while ({spin:F0} at the most)",
            foot.Act == null && giver.PoseIsUntouched(out _) && spin < LegSolve.TopSpeed / DeformMath.RadiansPerDegree * 1.01f + 1f);
    }

    private static void WhereNot(T t)
    {
        using var giver = Giver(Vector3.Zero, 0f);
        using var taker = Taker(0.80f);
        var (world, a, b) = Scene(giver, taker, open: true);
        var spot = StrokeTests.Shaft(b);
        var foot = FootOf(a, right: true);

        b.Setup.FeetToo = false;
        foot.Asked = Ask(b, spot, ActKind.Tap);
        world.Run(30);
        t.Check("feet as limbs: where somebody does not want feet, a foot does nothing and the log says why",
            foot.Act == null && giver.PoseIsUntouched(out _) && world.Notes.Any(n => n.Contains("no feet there")));
        foot.Asked = null;
        b.Setup.FeetToo = true;
        world.Run(2);

        var own = a.Spots.FirstOrDefault(s => s.Found && !s.IsShaft);
        if (own != null)
        {
            world.Engine.AllowSelfActs = true;
            foot.Asked = Ask(a, own, ActKind.Tap);
            world.Run(30);
            t.Check("feet as limbs: a foot does not go to its own body", foot.Act == null && giver.PoseIsUntouched(out _));
            foot.Asked = null;
            world.Run(2);
        }
        else
        {
            t.Check("feet as limbs: a foot does not go to its own body (no place of its own to try)", false);
        }

        var footAsk = Ask(b, spot, ActKind.Hold);
        foot.Asked = footAsk;
        for (var frame = 0; frame < 60; frame++)
        {
            footAsk.Quiet = 0f;
            world.Frame();
        }

        var hand = StrokeTests.HandOf(a, right: true);
        hand.Asked = Ask(b, spot, ActKind.Tap);
        world.Notes.Clear();
        for (var frame = 0; frame < 30; frame++)
        {
            footAsk.Quiet = 0f;
            world.Frame();
        }

        t.Check("feet as limbs: with a foot on a penis, a hand of the same body does not go there too",
            foot.Act is { Phase: ActPhase.Held } && hand.Act == null && world.Notes.Any(n => n.Contains("a foot is on it")));

        var code = ShareCode.EncodeForPairs(new CharacterSetup { Name = "x" });
        var off = new CharacterSetup { Name = "x", FeetToo = false };
        var read = ShareCode.TryDecode(ShareCode.EncodeForPairs(off), out var back, out _) && back is { FeetToo: false };
        var plain = ShareCode.TryDecode(code, out var usual, out _) && usual is { FeetToo: true };
        t.Check("feet as limbs: \"no feet\" travels with a setup, and a setup that says nothing lets feet be", read && plain);
    }

    /// <summary> How a leg stands, read from its bones in its pelvis's own directions, in degrees: the hip (forward, out, turned about the thigh), the knee's bend and how far the shin is off the knee's plane, the ankle; and which side of the line from hip to ankle the knee is on (above 0 for the front). </summary>
    private readonly record struct LegNow(float Flex, float Out, float Roll, float Bend, float Sideways, float Pitch, float Turn, float Tilt, float KneeSide);

    private static LegNow ReadLeg(FakeCharacter body, string s)
    {
        Quaternion Turned(string bone) => Quaternion.Normalize(body.Now(bone).Rot * Quaternion.Conjugate(body.Reference(bone).Rot));
        Vector3 OffLine(Vector3 v, Vector3 line) => v - line * Vector3.Dot(v, line);
        const float deg = DeformMath.RadiansPerDegree;
        var pelvis = Turned("j_kosi");
        var (front, up, outward) = (Vector3.Transform(Vector3.UnitZ, pelvis), Vector3.Transform(Vector3.UnitY, pelvis), Vector3.Transform(s == "r" ? -Vector3.UnitX : Vector3.UnitX, pelvis));
        var (hip, knee, mid, ankle) = (body.Now($"j_asi_a_{s}").Pos, body.Now($"j_asi_b_{s}").Pos, body.Now($"j_asi_c_{s}").Pos, body.Now($"j_asi_d_{s}").Pos);
        var thigh = Vector3.Normalize(knee - hip);
        var (piece, shin) = (Vector3.Normalize(mid - knee), Vector3.Normalize(ankle - mid));
        var hinge = Vector3.Normalize(OffLine(Vector3.Transform(Vector3.UnitX, Turned($"j_asi_a_{s}")), thigh));
        var cap = Vector3.Normalize(Vector3.Cross(thigh, hinge));
        var flex = MathF.Atan2(Vector3.Dot(thigh, front), -Vector3.Dot(thigh, up));
        var side = MathF.Asin(Math.Clamp(Vector3.Dot(thigh, outward), -1f, 1f));
        var plain = MathF.Cos(flex) * front + MathF.Sin(flex) * up;
        var across = MathF.Cos(side) * outward - MathF.Sin(side) * (MathF.Sin(flex) * front - MathF.Cos(flex) * up);
        var roll = MathF.Atan2(Vector3.Dot(cap, across), Vector3.Dot(cap, plain));
        var bend = MathF.Atan2(-Vector3.Dot(shin, cap), Vector3.Dot(shin, thigh));
        var sideways = MathF.Asin(MathF.Min(1f, MathF.Max(MathF.Abs(Vector3.Dot(shin, hinge)), MathF.Abs(Vector3.Dot(piece, hinge)))));
        var (pitch, turn, tilt) = LegSolve.AnkleAngles(Quaternion.Normalize(Quaternion.Conjugate(Turned($"j_asi_c_{s}")) * Turned($"j_asi_d_{s}")));
        var offset = OffLine(knee - hip, Vector3.Normalize(ankle - hip));
        var kneeSide = bend > 10f * deg && offset.LengthSquared() > 1e-8f ? Vector3.Dot(Vector3.Normalize(offset), plain) : 1f;
        return new LegNow(flex / deg, side / deg, roll / deg, bend / deg, sideways / deg, pitch / deg, turn / deg, tilt / deg, kneeSide);
    }

    /// <summary> The worst a leg did over a run of frames. </summary>
    private sealed class LegWorst
    {
        public float BendLow = float.MaxValue, BendHigh = float.MinValue, Sideways, FlexLow = float.MaxValue, FlexHigh = float.MinValue, OverFlex = float.MinValue, OutLow = float.MaxValue, OverOut = float.MinValue;
        public float RollOff, RollLow = float.MaxValue, RollHigh = float.MinValue, PitchLow = float.MaxValue, PitchHigh = float.MinValue, Turn, Tilt, Speed, KneeSide = float.MaxValue, Stretched;
        public int Frames, Flips, Near;
        public float Apart = float.MaxValue, ApartSettled = float.MaxValue;
        private int sideWas;

        public void Add(LegNow leg, float rollWas, float speed, float stretched, bool near, float apart = float.MaxValue, bool settled = false)
        {
            Apart = MathF.Min(Apart, apart);
            ApartSettled = settled ? MathF.Min(ApartSettled, apart) : ApartSettled;
            (BendLow, BendHigh, Sideways) = (MathF.Min(BendLow, leg.Bend), MathF.Max(BendHigh, leg.Bend), MathF.Max(Sideways, leg.Sideways));
            (FlexLow, FlexHigh, OutLow) = (MathF.Min(FlexLow, leg.Flex), MathF.Max(FlexHigh, leg.Flex), MathF.Min(OutLow, leg.Out));
            OverFlex = MathF.Max(OverFlex, leg.Flex - LegSolve.FlexLimit(MathF.Max(leg.Bend, 0f) * DeformMath.RadiansPerDegree) / DeformMath.RadiansPerDegree);
            OverOut = MathF.Max(OverOut, leg.Out - LegSolve.OutLimit(leg.Flex * DeformMath.RadiansPerDegree) / DeformMath.RadiansPerDegree);
            (RollOff, RollLow, RollHigh) = (MathF.Max(RollOff, MathF.Abs(leg.Roll - rollWas)), MathF.Min(RollLow, leg.Roll), MathF.Max(RollHigh, leg.Roll));
            (PitchLow, PitchHigh, Turn, Tilt) = (MathF.Min(PitchLow, leg.Pitch), MathF.Max(PitchHigh, leg.Pitch), MathF.Max(Turn, MathF.Abs(leg.Turn)), MathF.Max(Tilt, MathF.Abs(leg.Tilt)));
            (Speed, Stretched, KneeSide) = (MathF.Max(Speed, speed), MathF.Max(Stretched, stretched), MathF.Min(KneeSide, leg.KneeSide));
            var sideNow = leg.Bend > 10f ? MathF.Sign(leg.KneeSide) : 0;
            if (sideNow != 0 && sideWas != 0 && sideNow != sideWas)
                Flips++;
            if (sideNow != 0)
                sideWas = sideNow;
            Frames++;
            Near += near ? 1 : 0;
        }

        private static float D(float radians) => radians / DeformMath.RadiansPerDegree;

        public bool KneeOk => BendLow > -0.5f && BendHigh < D(LegSolve.BendMost) + 0.5f && Sideways < 1f;
        public bool HipOk => FlexLow > -D(LegSolve.BackMost) - 0.5f && OverFlex < 0.5f && OutLow > -D(LegSolve.InMost) - 0.5f && OverOut < 0.5f
                             && RollOff < D(LegSolve.RollFree) + 0.5f && RollLow > -D(LegSolve.RollInMost) - 0.5f && RollHigh < D(LegSolve.RollOutMost) + 0.5f;
        public bool AnkleOk => PitchLow > -D(LegSolve.DorsiMost) - 0.5f && PitchHigh < D(LegSolve.PlantarMost) + 0.5f && Turn < D(LegSolve.TurnMost) + 0.5f && Tilt < D(LegSolve.TiltMost) + 0.5f;
        public bool SmoothOk => Speed < D(LegSolve.TopSpeed) * 1.01f + 1f && KneeSide > 0f && Flips == 0 && Stretched < 0.001f;
        public bool ApartOk => Apart > 0.025f && ApartSettled > 0.06f;
        public string ApartText => FormattableString.Invariant($"from the middle of the thigh down to the ankle the leg stays {ApartSettled * 100f:F1} cm from the other leg once there and {Apart * 100f:F1} cm on the way, bone to bone, at the least");

        public string KneeText => FormattableString.Invariant($"the knee bends {BendLow:F1} to {BendHigh:F1} degrees (0 to {D(LegSolve.BendMost):F0}), {Sideways:F2} degrees off its own plane at the most");
        public string HipText => FormattableString.Invariant($"the thigh goes {FlexLow:F0} to {FlexHigh:F0} degrees forward ({OverFlex:F1} within the limit for its knee's bend at the least: 90 straight, 125 bent), {OutLow:F0} degrees in at the most (-{D(LegSolve.InMost):F0}), {OverOut:F1} within the limit out to the side ({D(LegSolve.OutDown):F0} down, {D(LegSolve.OutMost):F0} forward), turned about itself {RollLow:F0} to {RollHigh:F0} degrees and {RollOff:F0} from the animation's way at the most ({D(LegSolve.RollFree):F0})");
        public string AnkleText => FormattableString.Invariant($"the ankle {-PitchLow:F0} degrees toes up ({D(LegSolve.DorsiMost):F0}), {PitchHigh:F0} toes down ({D(LegSolve.PlantarMost):F0}), {Turn:F0} turned ({D(LegSolve.TurnMost):F0}), {Tilt:F0} tilted ({D(LegSolve.TiltMost):F0}) at the most");
        public string SmoothText => FormattableString.Invariant($"no piece turns faster than {D(LegSolve.TopSpeed):F0} degrees a second ({Speed:F0} at the most), the knee stays to the front of the line from hip to ankle ({KneeSide:F2} at the least, {Flips} flips), the leg keeps its lengths ({Stretched * 1000f:F2} mm off)");
    }

    private static float SegmentDistance(Vector3 point, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var along = ab.LengthSquared() > 1e-10f ? Math.Clamp(Vector3.Dot(point - a, ab) / ab.LengthSquared(), 0f, 1f) : 0f;
        return Vector3.Distance(point, a + ab * along);
    }

    /// <summary> How near a leg comes to the other leg from the middle of its thigh down to its ankle, bone to bone, in model units. </summary>
    private static float LegsApart(FakeCharacter body, string s)
    {
        var o = s == "r" ? "l" : "r";
        Vector3[] mine = [body.Now($"j_asi_a_{s}").Pos, body.Now($"j_asi_b_{s}").Pos, body.Now($"j_asi_c_{s}").Pos, body.Now($"j_asi_d_{s}").Pos];
        Vector3[] other = [body.Now($"j_asi_a_{o}").Pos, body.Now($"j_asi_b_{o}").Pos, body.Now($"j_asi_c_{o}").Pos, body.Now($"j_asi_d_{o}").Pos, body.Now($"j_asi_e_{o}").Pos];
        var nearest = float.MaxValue;
        for (var k = 0; k <= 40; k++)
        {
            var share = 0.5f + k / 40f * 2.5f;
            var i = Math.Min((int)share, 2);
            var point = Vector3.Lerp(mine[i], mine[i + 1], share - i);
            for (var j = 0; j < 4; j++)
                nearest = MathF.Min(nearest, SegmentDistance(point, other[j], other[j + 1]));
        }

        return nearest;
    }

    /// <summary> Runs a foot to a target each frame, keeping the worst the leg does; <paramref name="settled"/> says which frames count as there,
    /// but for those where the leg still waits before the other one. </summary>
    private static LegWorst Follow(World world, FakeCharacter giver, HandState foot, int frames, Func<int, (Vector3 At, Vector3 Sole, Vector3 Toes)> target, LegWorst? worst = null, Func<int, bool>? settled = null)
    {
        worst ??= new LegWorst();
        const float dt = 1f / 60f;
        var s = Side(foot);
        var bones = new[] { $"j_asi_a_{s}", $"j_asi_b_{s}", $"j_asi_c_{s}", $"j_asi_d_{s}" };
        world.Frame(dt);
        var rollWas = ReadLeg(giver, s).Roll;
        var lengths = Lengths(giver, foot);
        var was = bones.Select(b => giver.Now(b).Rot).ToArray();
        var frame = 0;
        var gap = 0f;
        world.AfterStep = () =>
        {
            var (at, sole, toes) = target(frame);
            gap = world.Engine.FootTo(foot, at, sole, toes, dt);
        };
        for (; frame < frames; frame++)
        {
            world.Frame(dt);
            var speed = 0f;
            for (var i = 0; i < bones.Length; i++)
            {
                var now = giver.Now(bones[i]).Rot;
                var sp = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(now, was[i])))) / DeformMath.RadiansPerDegree / dt;
                speed = MathF.Max(speed, sp);
                was[i] = now;
            }

            worst.Add(ReadLeg(giver, s), rollWas, speed, Leg(giver, foot, lengths).Stretched, gap < 0.01f, LegsApart(giver, s), foot.LegHeld <= 0f && (settled?.Invoke(frame) ?? false));
        }

        world.AfterStep = null;
        return worst;
    }

    private static void Sweep(T t)
    {
        foreach (var seated in new[] { false, true })
        {
            var how = seated ? "sitting" : "standing";
            using var giver = FeetTests.Body(Vector3.Zero, 0f, seated);
            var world = new World { HandsEnabled = true };
            world.Engine.AllowActs = true;
            var a = world.Add(giver, "Giver");
            a.IsLocal = true;
            a.Setup.Sockets = [];
            a.Setup.Plugs = [];
            world.Run(2);
            var hip = giver.WorldNow("j_asi_a_r");
            var middle = (hip + giver.WorldNow("j_asi_a_l")) * 0.5f;

            var points = new List<Vector3>();
            foreach (var y in new[] { -0.75f, -0.4f, -0.15f, 0.1f, 0.4f, 0.7f })
                foreach (var z in new[] { -0.3f, 0.05f, 0.3f, 0.55f, 0.8f })
                    foreach (var x in new[] { -0.5f, -0.3f, -0.1f, 0.1f, 0.3f, 0.5f })
                        points.Add(new Vector3(x, y, z));

            // straight up over the hip, between the legs and knees, across to the far side, behind the back, just under the hip
            points.AddRange([new(-0.09f, 0.3f, 0f), new(-0.09f, 0.6f, 0.05f), new(0f, -0.3f, 0f), new(0f, -0.5f, 0.1f), new(0.35f, -0.3f, 0.2f), new(0.35f, 0f, 0.3f), new(0.3f, 0.1f, 0.3f),
                new(-0.09f, -0.1f, -0.35f), new(0f, 0.2f, -0.3f), new(-0.09f, -0.3f, 0.02f)]);
            Vector3[] soles = [Vector3.UnitZ, -Vector3.UnitY, Vector3.UnitX, Vector3.Zero, Vector3.Normalize(new Vector3(0.5f, -0.5f, 1f))];
            foreach (var right in new[] { true, false })
            {
                var mirror = new Vector3(right ? 1f : -1f, 1f, 1f);
                var grid = Follow(world, giver, FootOf(a, right), points.Count * 30, frame =>
                {
                    var at = middle + points[frame / 30] * mirror;
                    var sole = soles[frame / 30 % soles.Length] * mirror;
                    return (at, sole, frame / 30 % 3 == 0 ? Vector3.UnitY : Vector3.Zero);
                }, settled: frame => frame % 30 >= 27);

                var which = right ? "a foot" : "the left foot";
                t.Check($"legs, {how}, {which} sent to {points.Count} points round the body (in front, both sides, across, above, below, behind, close; {grid.Near} of {grid.Frames} frames on the point): {grid.KneeText}", grid.KneeOk);
                t.Check($"legs, {how}, {which} on those points: {grid.HipText}", grid.HipOk);
                t.Check($"legs, {how}, {which} on those points: {grid.AnkleText}", grid.AnkleOk);
                t.Check($"legs, {how}, {which} on those points: {grid.SmoothText}", grid.SmoothOk);
                t.Check($"legs, {how}, {which} on those points: {grid.ApartText}", grid.ApartOk);
                world.Run(30);
            }

            var foot = FootOf(a, right: true);

            world.Run(30);
            var height = seated ? -0.2f : -0.35f;
            var moving = Follow(world, giver, foot, 600, frame =>
            {
                var turn = frame / 600f * 2f * MathF.PI * 2f;
                var at = middle + new Vector3(0.45f * MathF.Sin(turn), height + 0.25f * MathF.Sin(turn * 0.5f), 0.5f);
                return (at, Vector3.UnitZ, Vector3.Zero);
            });
            var rising = Follow(world, giver, foot, 480, frame =>
            {
                var turn = frame / 480f * 2f * MathF.PI;
                var at = hip + new Vector3(0f, -0.2f + 0.45f * MathF.Sin(turn), 0.25f + 0.1f * MathF.Cos(turn));
                return (at, Vector3.Normalize(at - hip), Vector3.Zero);
            }, moving);
            t.Check($"legs, {how}, a foot going smoothly across the front of the body and back, and up past the hip and down ({moving.Near} of {moving.Frames} frames on the point): {moving.KneeText}; {moving.SmoothText}",
                moving.KneeOk && moving.SmoothOk);
            t.Check($"legs, {how}, going so: {moving.HipText}; {moving.AnkleText}; {moving.ApartText}", moving.HipOk && moving.AnkleOk && moving.ApartOk);
        }
    }

    /// <summary> A foot sent onto its own hip, a point that is not a number, one far away and onto the other leg: the leg stays whole. </summary>
    private static void OddTargets(T t)
    {
        using var giver = FeetTests.Body(Vector3.Zero, 0f, seated: true);
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        var a = world.Add(giver, "Giver");
        a.IsLocal = true;
        world.Run(2);
        var foot = FootOf(a, true);
        var hip = giver.WorldNow("j_asi_a_r");
        Vector3[] points = [hip, new Vector3(float.NaN, 0f, 0f), hip + new Vector3(0f, 0f, 1000f), giver.WorldNow("j_asi_a_l"), giver.WorldNow("j_asi_b_l"), giver.WorldNow("j_asi_d_l")];
        var whole = true;
        foreach (var point in points)
        {
            foreach (var sole in new[] { Vector3.Zero, Vector3.UnitY, new Vector3(float.NaN, 0f, 0f), hip - point })
            {
                world.AfterStep = () => world.Engine.FootTo(foot, point, sole, Vector3.Zero, 1f / 60f);
                world.Run(10);
                foreach (var bone in new[] { "j_asi_a_r", "j_asi_b_r", "j_asi_c_r", "j_asi_d_r", "j_asi_e_r" })
                {
                    var x = giver.Now(bone);
                    whole &= float.IsFinite(x.Pos.X + x.Pos.Y + x.Pos.Z + x.Rot.X + x.Rot.Y + x.Rot.Z + x.Rot.W);
                }

                whole &= LinkEngine.FootShort(foot, point) >= 0f;
            }
        }

        world.AfterStep = null;
        t.Check("legs: a foot sent onto its own hip, to a point that is not a number, far away or onto the other leg keeps every bone a number, and its reach is a number", whole);
    }

    private static void TooFar(T t)
    {
        using (var sitting = Giver(Vector3.Zero, 0f))
        using (var behind = StrokeTests.Owner(new Vector3(0f, 0f, -0.45f), 0f))
            TooFar(t, sitting, behind, "sitting, a place on somebody standing behind", (spot, by) => by);
        using (var standing = FeetTests.Body(Vector3.Zero, 0f))
        using (var close = StrokeTests.Owner(new Vector3(0f, 0f, 0.45f), 180f))
            TooFar(t, standing, close, "standing, the highest place within a leg's length on somebody standing close in front", (spot, by) => spot.WorldPos.Y);
    }

    /// <summary> Asks a foot for the place within a leg's length that the hip does not let the sole get to, the one <paramref name="rank"/> puts first. </summary>
    private static void TooFar(T t, FakeCharacter giver, FakeCharacter taker, string what, Func<SpotState, float, float> rank)
    {
        var (world, a, b) = Scene(giver, taker);
        var foot = FootOf(a, right: true);
        var (place, shortBy, best) = ((SpotState?)null, 0f, float.MinValue);
        world.AfterStep = () =>
        {
            foreach (var spot in b.Spots)
            {
                if (!spot.Found || spot.IsShaft || spot.Adult || !spot.Setup.Pet || Vector3.Distance(foot.ShoulderPlain, spot.WorldPos) > foot.ReachWorld * 0.95f)
                    continue;
                var by = LinkEngine.FootShort(foot, spot.WorldPos);
                if (by > 0.06f && rank(spot, by) > best)
                    (place, shortBy, best) = (spot, by, rank(spot, by));
            }
        };
        world.Frame();
        world.AfterStep = null;
        if (place == null)
        {
            t.Check($"legs, {what}: none found to try", false);
            return;
        }

        world.Notes.Clear();
        foot.Asked = Ask(b, place, ActKind.Tap);
        world.Run(30);
        var note = world.Notes.FirstOrDefault(n => n.Contains($"\"{place.Setup.Name}\""));
        t.Check($"legs, {what} (\"{place.Setup.Name}\", {shortBy * 100f:F0} cm short of where the hip lets the sole get): the foot does not go, and the log says: {note}",
            foot.Act == null && giver.PoseIsUntouched(out _) && note != null && note.Contains("too far for your foot"));
        foot.Asked = null;
    }

    /// <summary> "feet FOLDER WORD": one foot and both feet on a penis, as feet-NAME-WORD.png. </summary>
    public static void Draw(string folder, string word)
    {
        foreach (var (name, both, kind) in new[] { ("one", false, ActKind.Hold), ("both", true, ActKind.Hold), ("both-stroke", true, ActKind.Tap) })
        {
            using var giver = Giver(Vector3.Zero, 0f);
            using var taker = Taker(0.80f);
            var (world, a, b) = Scene(giver, taker);
            var spot = StrokeTests.Shaft(b);
            var asks = new List<ActAsk>();
            foreach (var foot in a.Feet)
            {
                if (!both && !foot.IsRight)
                    continue;

                var ask = Ask(b, spot, kind);
                foot.Asked = ask;
                asks.Add(ask);
            }

            for (var frame = 0; frame < 150; frame++)
            {
                foreach (var ask in asks)
                    ask.Quiet = 0f;
                world.Frame();
                if (kind == ActKind.Tap && a.Feet[0].Act is { Phase: ActPhase.Stroke } stroking && stroking.Time > stroking.StrokeFor * 1.5f)
                    break;
            }

            Picture(giver, taker, a, spot, folder, $"feet-{name}", word, $"{name}: feet on a penis");
        }
    }

    /// <summary> Draws the feet of one body on the penis of another, from far and from close. </summary>
    internal static void Picture(FakeCharacter giver, FakeCharacter taker, Member a, SpotState spot, string folder, string name, string word, string caption)
    {
        var front = giver.World(Vector3.UnitZ) - giver.World(Vector3.Zero);
        front = Vector3.Normalize(new Vector3(front.X, 0f, front.Z));
        var left = Vector3.Cross(Vector3.UnitY, front);
        HandPicture.View[] views =
        [
            new(left, Vector3.UnitY, "SIDE"),
            new(-Vector3.UnitY, front, "FROM ABOVE"),
            new(front, Vector3.UnitY, "FROM THE GIVER"),
            new(Vector3.Normalize(-left * 0.6f - Vector3.UnitY * 0.5f + front * 0.6f), Vector3.UnitY, "THREE QUARTERS"),
        ];
        foreach (var close in new[] { false, true })
        {
            var solids = new List<HandPicture.Solid>();
            foreach (var s in new[] { "r", "l" })
            {
                Vector3 At(string bone) => giver.WorldNow($"{bone}_{s}");
                if (!close)
                {
                    solids.Add(new(At("j_asi_a"), At("j_asi_b"), 0.07f, 0.05f));
                    solids.Add(new(At("j_asi_b"), At("j_asi_c"), 0.05f, 0.05f));
                }

                var ankle = At("j_asi_d");
                solids.Add(new(close ? Vector3.Lerp(At("j_asi_c"), ankle, 0.6f) : At("j_asi_c"), ankle, close ? 0.035f : 0.05f, 0.03f));
                var foot = FootOf(a, s == "r");
                var (sole, toes) = Lies(giver, foot);
                var across = Vector3.Cross(sole, toes);
                var heel = ankle + sole * 0.06f - toes * 0.04f;
                var ball = At("j_asi_e") + sole * 0.012f;
                foreach (var lane in new[] { -1f, 0f, 1f })
                    solids.Add(new(heel + across * lane * 0.012f, ball + across * lane * 0.028f, 0.022f, 0.014f));
                solids.Add(new(ankle, heel, 0.03f, 0.024f));
                for (var toe = 0; toe < 5; toe++)
                {
                    var from = ball + across * (toe - 2) * 0.016f;
                    solids.Add(new(from, from + toes * (0.035f - MathF.Abs(toe - 2) * 0.004f), 0.009f, 0.007f));
                }
            }

            for (var i = 0; i + 1 < spot.ShaftCount; i++)
                solids.Add(new(spot.ShaftWorld[i], spot.ShaftWorld[i + 1], spot.ShaftRadius[i], spot.ShaftRadius[i + 1]));
            if (!close)
            {
                solids.Add(new(taker.WorldNow("j_kosi") + new Vector3(0f, 0.25f, 0f), taker.WorldNow("j_kosi"), 0.12f, 0.13f));
                solids.Add(new(giver.WorldNow("j_kosi") + new Vector3(0f, 0.25f, 0f), giver.WorldNow("j_kosi"), 0.12f, 0.13f));
            }

            var path = System.IO.Path.Combine(folder, $"{name}{(close ? "-close" : "")}-{word}.png");
            HandPicture.Save(path, [], caption, 360, views, solids);
            Console.WriteLine(path);
        }
    }
}
