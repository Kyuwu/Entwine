using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Moves one arm of a made-up body the way an animation does: the upper arm swings at the shoulder, the forearm
/// bends at the elbow, the hand rolls and bends at the wrist, and everything hanging on them follows.
/// </summary>
internal sealed class ArmMover
{
    private const float Rad = MathF.PI / 180f;

    private readonly List<(FakeBone Bone, Vector3 Pos, Quaternion Rot, int Level)> bones = new();
    private readonly Vector3 shoulder, elbow, wrist;
    private readonly float sign;

    public ArmMover(FakeCharacter body, string side)
    {
        var main = body.Partials[0];
        var upper = main.IndexOf($"j_ude_a_{side}");
        var lower = main.IndexOf($"j_ude_b_{side}");
        var hand = main.IndexOf($"j_te_{side}");
        shoulder = main.Bones[upper].Pos;
        elbow = main.Bones[lower].Pos;
        wrist = main.Bones[hand].Pos;
        sign = side == "r" ? -1f : 1f;

        for (var i = 0; i < main.Bones.Count; i++)
        {
            var level = -1;
            for (var at = i; at >= 0; at = main.Bones[at].Parent)
            {
                if (at == hand) { level = 2; break; }
                if (at == lower) { level = 1; break; }
                if (at == upper) { level = 0; break; }
            }

            if (level >= 0)
                bones.Add((main.Bones[i], main.Bones[i].Pos, main.Bones[i].Rot, level));
        }
    }

    /// <summary> All in degrees, zero being the arm hanging as it was made. </summary>
    /// <param name="raise"> The upper arm swings forward and up. </param>
    /// <param name="outward"> The upper arm swings away from the body. </param>
    /// <param name="bend"> The elbow closes, bringing the hand forward and up. </param>
    /// <param name="roll"> The hand turns about the forearm. </param>
    /// <param name="flex"> The wrist bends. </param>
    public void Pose(float raise, float outward, float bend, float roll, float flex)
    {
        var atShoulder = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, sign * outward * Rad) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -raise * Rad);
        var atElbow = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -bend * Rad);
        var atWrist = Quaternion.CreateFromAxisAngle(Vector3.Normalize(wrist - elbow), roll * Rad) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, flex * Rad);

        var turnUpper = atShoulder;
        var turnLower = Quaternion.Normalize(atShoulder * atElbow);
        var turnHand = Quaternion.Normalize(turnLower * atWrist);

        foreach (var (bone, pos, rot, level) in bones)
        {
            var p = pos;
            if (level >= 2)
                p = Vector3.Transform(p - wrist, atWrist) + wrist;
            if (level >= 1)
                p = Vector3.Transform(p - elbow, atElbow) + elbow;
            p = Vector3.Transform(p - shoulder, atShoulder) + shoulder;

            bone.Pos = p;
            bone.Rot = Quaternion.Normalize((level == 2 ? turnHand : level == 1 ? turnLower : turnUpper) * rot);
        }
    }
}

/// <summary>
/// Hands held while a body plays an emote: the arm under the hold moves fast and far, and the held hands have to
/// follow it without jumping about.
/// </summary>
internal static unsafe class EmoteTests
{
    private const float Degrees = 180f / MathF.PI;

    private static float Turned(Quaternion from, Quaternion to)
        => 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(from, to)))) * Degrees;

    /// <summary> An emote as five angles over time, in seconds. </summary>
    internal delegate (float Raise, float Outward, float Bend, float Roll, float Flex) Emote(float time);

    internal static readonly (string Name, Emote Move)[] Emotes =
    [
        // The hand comes up to the mouth and goes down again, turning as it does.
        ("eating", s =>
        {
            var bite = 0.5f - 0.5f * MathF.Cos(s * 2f * MathF.PI / 1.4f);
            return (15f + 30f * bite, 8f, 35f + 105f * bite, -70f * bite, 15f * MathF.Sin(s * 5f));
        }),

        // The arm goes up beside the head and the hand waves.
        ("waving", s =>
        {
            var up = DeformMath.SmoothStep(0f, 0.6f, s);
            return (20f * up, 95f * up, 95f * up + 12f * MathF.Sin(s * 9f) * up, 40f * MathF.Sin(s * 11f) * up, 20f * MathF.Sin(s * 9f) * up);
        }),

        // Both arms swing like a dance: wide, fast, and all joints at once.
        ("dancing", s => (
            40f + 55f * MathF.Sin(s * 3.1f),
            35f + 30f * MathF.Sin(s * 2.3f + 1f),
            60f + 55f * MathF.Sin(s * 4.3f + 2f),
            60f * MathF.Sin(s * 3.7f + 0.5f),
            25f * MathF.Sin(s * 5.9f))),

        // A slow stretch through everything an arm can do.
        ("stretching", s => (
            70f + 80f * MathF.Sin(s * 0.9f),
            45f + 45f * MathF.Sin(s * 0.7f + 2f),
            45f + 45f * MathF.Sin(s * 1.3f + 1f),
            80f * MathF.Sin(s * 1.1f),
            30f * MathF.Sin(s * 1.7f))),
    ];

    public static void Run(T t)
    {
        foreach (var (name, move) in Emotes)
            Held(t, name, move, both: false);
        Held(t, "both dancing", Emotes[2].Move, both: true);

        // The game does not run at 60 frames a second for everybody.
        Held(t, "both dancing at 30 frames a second", Emotes[2].Move, both: true, fps: 30f);
        Held(t, "both dancing at 144 frames a second", Emotes[2].Move, both: true, fps: 144f);

        SetupArrivesAgain(t);
    }

    /// <summary>
    /// A pair's setup comes in as a fresh copy whenever they change anything in it. Hands that are being held
    /// stay held through that.
    /// </summary>
    private static void SetupArrivesAgain(T t)
    {
        using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true };
        world.Add(one, "One");
        var second = world.Add(two, "Two");
        world.Run(120);

        var before = one.Now("j_te_r");
        var takes = world.Notes.Count(n => n.Contains(" takes "));
        var worst = 0f;
        for (var k = 0; k < 60; k++)
        {
            if (k % 10 == 0)
            {
                // The same setup again, as new objects, with a slider moved.
                var fresh = CharacterSetup.CreateDefault("Two");
                foreach (var hand in fresh.Hands!)
                    hand.FingerCurl = 0.5f + 0.05f * (k / 10);
                second.Setup = fresh;
            }

            world.Frame();
            var now = one.Now("j_te_r");
            worst = MathF.Max(worst, Vector3.Distance(before.Pos, now.Pos));
            before = now;
        }

        t.Check($"a pair's setup arriving again: held hands stay held ({world.Notes.Count(n => n.Contains(" takes ")) - takes} new takes, {world.Notes.Count(n => n.Contains("lets go"))} lets go; the wrist moves {worst * 1000f:F2} mm a frame at most)",
            world.Notes.Count(n => n.Contains(" takes ")) == takes && world.Notes.All(n => !n.Contains("lets go")) && worst < 0.0005f);
        t.Check("a pair's setup arriving again: and the new values are in use", second.Hands.All(h => MathF.Abs(h.Setup.FingerCurl - 0.75f) < 1e-4f));

        // Other bones under the same name is another part: that one does start over.
        var other = CharacterSetup.CreateDefault("Two");
        other.Hands![0].End = other.Hands[1].End;
        var kept = second.Hands[0];
        second.Setup = other;
        world.Frame();
        t.Check("a pair's setup arriving again: a hand moved to other bones starts over", !ReferenceEquals(second.Hands[0], kept));

        // They switch their other hand off. What they send holds the parts that are on, so the list is one hand
        // shorter and the held hand now comes first in it. It stays held all the same.
        var held = second.Hands.First(h => h.Setup.Upper == "j_ude_a_l");
        takes = world.Notes.Count(n => n.Contains(" takes "));
        var letsGo = world.Notes.Count(n => n.Contains("lets go"));
        var leftOnly = CharacterSetup.CreateDefault("Two");
        leftOnly.Hands = leftOnly.Hands!.FindAll(h => h.End == "j_te_l");
        second.Setup = leftOnly;
        before = one.Now("j_te_r");
        worst = 0f;
        for (var k = 0; k < 30; k++)
        {
            world.Frame();
            var now = one.Now("j_te_r");
            worst = MathF.Max(worst, Vector3.Distance(before.Pos, now.Pos));
            before = now;
        }

        t.Check($"a pair's setup arriving again: with one hand fewer the other stays held (the wrist moves {worst * 1000f:F2} mm a frame at most)",
            second.Hands.Count == 1 && ReferenceEquals(second.Hands[0], held) && held.Weight == 1f
            && world.Notes.Count(n => n.Contains(" takes ")) == takes && world.Notes.Count(n => n.Contains("lets go")) == letsGo && worst < 0.0005f);
    }

    /// <summary> For looking into what goes on: every emote, with the worst frames spelled out. </summary>
    public static void Probe()
    {
        foreach (var (name, move) in Emotes)
            Watch(name, move, both: false, verbose: true);
        Watch("both dancing", Emotes[2].Move, both: true, verbose: true);
        Watch("both dancing at 30", Emotes[2].Move, both: true, verbose: true, 30f);
        Watch("both dancing at 144", Emotes[2].Move, both: true, verbose: true, 144f);
    }

    private static void Held(T t, string name, Emote move, bool both, float fps = 60f)
    {
        // What counts is how fast a bone goes, so a frame twice as long may hold twice the turn.
        var per = 60f / fps;
        var seen = Watch(name, move, both, verbose: false, fps);

        // Without a hold nothing is written and every check below passes by itself. The hands hold before the
        // emote starts, and an arm has hardly moved in its first 0.15 seconds, so they must still hold then.
        t.Check($"emote, {name}: the hands are held as it starts (for its first {seen.Lead / fps:F2} s without a break, {seen.Held:P0} of the time in all)",
            seen.Lead >= (int)(0.15f * fps));
        t.Check($"emote, {name}: no bone of a held arm flicks one way and back ({seen.Flicks} times in {seen.Frames} frames)", seen.Flicks == 0);
        t.Check($"emote, {name}: nor leaps (most a bone turns in one frame {seen.WorstTurn:F1} degrees, {seen.WorstExtra:F1} more than the arms under the hold; most a joint moves beyond them {seen.WorstShift * 100f:F1} cm)",
            seen.WorstExtra < 20f * per && seen.WorstShift < 0.04f * per);
        t.Check($"emote, {name}: everything stays a valid number", seen.Finite);
    }

    // Lead: the frames from the start in which the hands held, up to the first in which they did not.
    private readonly record struct Seen(int Frames, int Flicks, float WorstTurn, float WorstExtra, float WorstShift, float Held, int Lead, bool Finite);

    private static readonly string[] Watched = ["j_ude_a", "j_ude_b", "n_hte", "j_te", "j_naka_a", "j_hito_b"];

    private static Seen Watch(string name, Emote move, bool both, bool verbose, float fps = 60f)
    {
        using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true };
        var first = world.Add(one, "One");
        var second = world.Add(two, "Two");

        // As in the game where this was seen: one right hand and one left hand, and a hold that is allowed to
        // stretch a long way before it lets go.
        foreach (var hand in first.Setup.Hands!)
        {
            hand.GrabDistance = 0.6f;
            hand.Enabled = hand.End == "j_te_r";
        }

        foreach (var hand in second.Setup.Hands!)
            hand.Enabled = hand.End == "j_te_l";

        var mine = new ArmMover(one, "r");
        var theirs = new ArmMover(two, "l");
        world.Run((int)(1.5f * fps), 1f / fps);

        (FakeCharacter Body, string Side)[] arms = [(one, "r"), (two, "l")];
        var count = arms.Length * Watched.Length;
        var last = new Xform[count];
        var lastIn = new Xform[count];
        var lastTurn = new Quaternion[count];
        var lastAngle = new float[count];

        void Read(Xform[] shown, Xform[] animated)
        {
            for (var a = 0; a < arms.Length; a++)
            {
                for (var b = 0; b < Watched.Length; b++)
                {
                    var bone = $"{Watched[b]}_{arms[a].Side}";
                    var shownNow = arms[a].Body.Now(bone);
                    var rest = arms[a].Body.Rest(bone);
                    shown[a * Watched.Length + b] = new Xform(arms[a].Body.World(shownNow.Pos), shownNow.Rot, shownNow.Scale);
                    animated[a * Watched.Length + b] = new Xform(arms[a].Body.World(rest.Pos), rest.Rot, rest.Scale);
                }
            }
        }

        Read(last, lastIn);
        Array.Fill(lastTurn, Quaternion.Identity);

        var frames = (int)(25f * fps);
        var per = 60f / fps;
        var flicks = 0;
        var holding = 0;
        var lead = 0;
        var leading = true;
        var finite = true;
        float worstTurn = 0f, worstExtra = 0f, worstShift = 0f;
        var told = 0;
        var now = new Xform[count];
        var nowIn = new Xform[count];

        for (var k = 0; k < frames; k++)
        {
            var s = k / fps;

            // An emote starts from the pose the body was in, as the game blends into it.
            var into = DeformMath.SmoothStep(0f, 0.4f, s);
            var (raise, outward, bend, roll, flex) = move(s);
            mine.Pose(raise * into, outward * into, bend * into, roll * into, flex * into);
            if (both)
            {
                var (r2, o2, b2, l2, f2) = move(s * 0.83f + 1.7f);
                theirs.Pose(r2 * into, o2 * into, b2 * into, l2 * into, f2 * into);
            }

            // The other body idles: it sways and turns a little.
            var sway = k * per;
            two.Place(new Vector3(-0.60f + 0.015f * MathF.Sin(sway * 0.13f), 0.004f * MathF.Sin(sway * 0.09f), 0.012f * MathF.Sin(sway * 0.07f)), 4f * MathF.Sin(sway * 0.05f), 1f);
            world.Frame(1f / fps);
            Read(now, nowIn);


            // How much the animation itself moved the two arms this frame: the hold cannot be calmer than that.
            float movedTurn = 0f, movedShift = 0f;
            for (var i = 0; i < count; i++)
            {
                movedTurn = MathF.Max(movedTurn, Turned(lastIn[i].Rot, nowIn[i].Rot));
                movedShift = MathF.Max(movedShift, Vector3.Distance(lastIn[i].Pos, nowIn[i].Pos));
            }

            var a0 = first.Hands.First(h => h.Setup.End == "j_te_r");
            if (a0.Holding)
                holding++;
            leading &= a0.Holding;
            if (leading)
                lead++;

            for (var i = 0; i < count; i++)
            {
                finite &= now[i].IsFinite;
                var angle = Turned(last[i].Rot, now[i].Rot);
                var turn = Quaternion.Normalize(now[i].Rot * Quaternion.Conjugate(last[i].Rot));
                var shift = Vector3.Distance(last[i].Pos, now[i].Pos);

                // A flick: a real turn one frame, and most of it taken back the next.
                var over = Turned(Quaternion.Identity, Quaternion.Normalize(turn * lastTurn[i]));
                var flick = angle > 6f * per && lastAngle[i] > 6f * per && over < 0.4f * (angle + lastAngle[i]);
                if (flick)
                    flicks++;

                worstTurn = MathF.Max(worstTurn, angle);
                worstExtra = MathF.Max(worstExtra, angle - 2f * movedTurn);
                worstShift = MathF.Max(worstShift, shift - 2f * movedShift);

                if (verbose && told < 14 && (flick || angle - 2f * movedTurn > 20f * per || shift - 2f * movedShift > 0.04f * per))
                {
                    told++;
                    var bone = $"{Watched[i % Watched.Length]}_{arms[i / Watched.Length].Side}";
                    Console.WriteLine($"   {name} frame {k}: {bone} {(flick ? "FLICKS, " : "")}turns {angle:F1} (frame before {lastAngle[i]:F1}), moves {shift * 100f:F1} cm; arms themselves {movedTurn:F1} and {movedShift * 100f:F1} cm; weight {a0.Weight:F2}, gap {a0.Gap * 100f:F0} cm");
                }

                lastTurn[i] = turn;
                lastAngle[i] = angle;
            }

            (last, now) = (now, last);
            (lastIn, nowIn) = (nowIn, lastIn);
        }

        var held = holding / (float)frames;
        if (verbose)
            Console.WriteLine($"{name}: flicks {flicks}, worst turn in a frame {worstTurn:F1}, beyond the arms' own {worstExtra:F1}, worst move beyond the arms' own {worstShift * 100f:F1} cm, held {held * 100f:F0}%, {world.Notes.Count(n => n.Contains(" takes "))} takes, {world.Notes.Count(n => n.Contains("lets go"))} lets go");
        return new Seen(frames, flicks, worstTurn, worstExtra, worstShift, held, lead, finite);
    }
}
