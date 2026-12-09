using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Which hands two bodies face to face hold, measured: face to face two-hand holds should be mirror pairs (my right in
/// your left), arms not crossed, and one hand alone the pair nearest without crossing. "facing [word]" on the command
/// line plays every scene (or those with the word in their name) and prints, per scene: seconds each pair was held,
/// takes and let-gos per minute, swaps, seconds with a same-side pair held (and of those, crossed past a body's middle),
/// "wrists would have to turn too far" notes, the worst wrist roll and the end state. "facing trace WORD" also prints
/// the log of the scenes with that word. "facing checks" runs <see cref="Run"/>: what natural face to face pairing
/// should pass.
/// The first body ("Aria Vale") stands at the origin facing +Z, its right hand at -X; the second ("Brio Two") faces it.
/// Some scenes and what they show: "hip then free ... off=+0.15 grab=long-R/long-L arms=front", a left in left alone,
/// kept after both hands are free; "turns to face", both same-side pairs held, she comes round, one lets go, the other
/// is wrung, mirror pairs at last; "approach ... grab=field" with a turn of +25 to +45, the first body's long right
/// hand taking the other's right. Build: dotnet build
/// Entwine.Tests/Entwine.Tests.csproj -c Release; run: Entwine.Tests.exe facing [word] [trace] | facing checks [all].
/// </summary>
internal static class FacingProbe
{
    private const int R = 0, L = 1;
    private const float Dt = 1f / 60f;
    private const float Rad = MathF.PI / 180f;

    public static bool Trace;

    // ---- the stage ----

    /// <summary> An arm as <see cref="ArmMover.Pose"/> takes it, in degrees. </summary>
    internal readonly record struct Arm(float Raise, float Outward, float Bend, float Roll, float Flex)
    {
        public static readonly Arm Hang = new(0f, 0f, 0f, 0f, 0f);

        /// <summary> Hands a little forward and in, at the hips, as many idles have them. </summary>
        public static readonly Arm Front = new(15f, -12f, 45f, 0f, 0f);

        /// <summary> A hand on the hip, palm in, back of the hand out. </summary>
        public static readonly Arm Hip = new(-5f, 40f, 110f, 80f, 10f);

        /// <summary> Up at the other's face, as a touch on a cheek. </summary>
        public static readonly Arm Cheek = new(75f, -10f, 100f, 0f, 0f);
    }

    /// <summary> How close each hand of the two takes hold from: Aria Vale right and left, then Brio Two right and left. </summary>
    internal readonly record struct Grabs(string Name, float AR, float AL, float BR, float BL)
    {
        /// <summary> A long right hand as players set it: right 60 cm, left 20; the other's hands as made. </summary>
        public static readonly Grabs Field = new("field", 0.6f, 0.2f, 0.2f, 0.2f);
        public static readonly Grabs Even4 = new("even40", 0.4f, 0.4f, 0.4f, 0.4f);
        public static readonly Grabs Even6 = new("even60", 0.6f, 0.6f, 0.6f, 0.6f);

        /// <summary> Both long on the hands straight across from each other (Aria Vale right, Brio Two left), short on the other two. </summary>
        public static readonly Grabs Cross = new("long-R/long-L", 0.6f, 0.2f, 0.2f, 0.6f);
    }

    internal sealed class Stage : IDisposable
    {
        public readonly FakeCharacter One, Two;
        public readonly World World = new() { HandsEnabled = true, PlainHands = false };
        public readonly Member A, B;
        public readonly ArmMover AR, AL, BR, BL;
        public Vector3 BAt;
        public float BYaw, BScale;

        public Stage(Vector3 bAt, float bYaw, float bScale, Grabs grabs, bool plain = false)
        {
            (BAt, BYaw, BScale) = (bAt, bYaw, bScale);
            One = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            Two = FakeCharacter.WithSockets(bAt, bYaw, bScale);
            World.PlainHands = plain;
            A = World.Add(One, "Aria Vale");
            B = World.Add(Two, "Brio Two");
            foreach (var member in new[] { A, B })
            {
                member.Setup.Hugs = false;
                foreach (var hand in member.Setup.Hands!)
                    hand.Touch = false;
            }

            A.Setup.Hands![R].GrabDistance = grabs.AR;
            A.Setup.Hands[L].GrabDistance = grabs.AL;
            B.Setup.Hands![R].GrabDistance = grabs.BR;
            B.Setup.Hands[L].GrabDistance = grabs.BL;
            AR = new ArmMover(One, "r");
            AL = new ArmMover(One, "l");
            BR = new ArmMover(Two, "r");
            BL = new ArmMover(Two, "l");
        }

        public HandState Hand(char body, int side) => (body == 'A' ? A : B).Hands[side];

        public void Pose(ArmMover arm, Arm pose, float wobble = 0f)
            => arm.Pose(pose.Raise + wobble, pose.Outward, pose.Bend + wobble, pose.Roll, pose.Flex);

        public void PlaceB(Vector3 at, float yaw, float scale)
        {
            (BAt, BYaw, BScale) = (at, yaw, scale);
            Two.Place(at, yaw, scale);
        }

        public void Dispose()
        {
            One.Dispose();
            Two.Dispose();
        }
    }

    // ---- measuring ----

    internal static readonly string[] PairNames = ["AR-BL", "AL-BR", "AR-BR", "AL-BL"];

    private static bool IsMirror(string pair) => pair is "AR-BL" or "AL-BR";

    private static readonly Regex TakeNote = new("^(Aria Vale|Brio Two) \"(Right|Left) hand\" takes (Aria Vale|Brio Two) \"(Right|Left) hand\"$");
    private static readonly Regex LetNote = new("^(Aria Vale|Brio Two) \"(Right|Left) hand\" lets go of (Aria Vale|Brio Two) \"(Right|Left) hand\"(: .*)?$");

    private static string Key(string who, string side) => (who == "Aria Vale" ? "A" : "B") + (side == "Right" ? "R" : "L");

    internal sealed class Meter
    {
        public readonly Dictionary<string, float> Held = PairNames.ToDictionary(p => p, _ => 0f);
        public readonly Dictionary<string, int> Taken = PairNames.ToDictionary(p => p, _ => 0);
        public int Takes, LetGos, Swaps, TooFar;
        public float Seconds, SameSide, SameFacing, Crossed, BothSame, BothMirror, MirrorOne, FirstMirrorBoth = -1f, WorstInward, WorstRoll, WorstSpin;
        public readonly List<string> Events = new();

        /// <summary> Each hand's wrist roll from the animation while it holds firmly: the most, and the sum and count for the mean, in degrees. </summary>
        public readonly Dictionary<string, (float Most, float Sum, int Count)> Rolls = new();
        private readonly Dictionary<string, string> lastTaken = new();
        private readonly Dictionary<HandState, float> lastRoll = new();
        private int notesSeen;

        public void Sample(Stage s, float time)
        {
            Seconds += Dt;
            var held = new List<string>();
            foreach (var pair in PairNames)
            {
                var a = s.Hand('A', pair[1] == 'R' ? R : L);
                var b = s.Hand('B', pair[4] == 'R' ? R : L);
                if (!ReferenceEquals(a.Partner, b) || !ReferenceEquals(b.Partner, a) || MathF.Min(a.Weight, b.Weight) < 0.5f)
                    continue;

                held.Add(pair);
                Held[pair] += Dt;
                if (IsMirror(pair))
                    continue;

                SameSide += Dt;
                if (Facing(s) < FacingFrom)
                    SameFacing += Dt;
                var inward = MathF.Max(Inward(s.One, a, s.Two, b), Inward(s.Two, b, s.One, a));
                WorstInward = MathF.Max(WorstInward, inward);
                if (inward >= CrossedFrom)
                    Crossed += Dt;
            }

            if (held.Contains("AR-BR") && held.Contains("AL-BL"))
                BothSame += Dt;
            if (held.Contains("AR-BL") && held.Contains("AL-BR"))
            {
                BothMirror += Dt;
                if (FirstMirrorBoth < 0f)
                    FirstMirrorBoth = time;
            }

            if (held.Count == 1 && IsMirror(held[0]))
                MirrorOne += Dt;

            foreach (var hand in s.A.Hands.Take(2).Concat(s.B.Hands.Take(2)))
            {
                if (hand.Partner == null || hand.Weight < 0.5f || !float.IsFinite(hand.WristRoll))
                {
                    lastRoll.Remove(hand);
                    continue;
                }

                var roll = MathF.Abs(hand.WristRoll) / Rad;
                WorstRoll = MathF.Max(WorstRoll, roll);
                var who = (ReferenceEquals(hand.Owner, s.A) ? "A" : "B") + (hand.IsRight ? "R" : "L");
                var r = Rolls.TryGetValue(who, out var had) ? had : default;
                Rolls[who] = (MathF.Max(r.Most, roll), r.Sum + roll, r.Count + 1);
                if (lastRoll.TryGetValue(hand, out var before))
                    WorstSpin = MathF.Max(WorstSpin, MathF.Abs(hand.WristRoll - before) / Rad);
                lastRoll[hand] = hand.WristRoll;
            }

            var notes = s.World.Notes;
            for (; notesSeen < notes.Count; notesSeen++)
            {
                var note = notes[notesSeen];
                if (TakeNote.Match(note) is { Success: true } take)
                {
                    var me = Key(take.Groups[1].Value, take.Groups[2].Value);
                    var them = Key(take.Groups[3].Value, take.Groups[4].Value);
                    if (lastTaken.TryGetValue(me, out var was) && was != them)
                        Swaps++;
                    lastTaken[me] = them;
                    if (me[0] != 'A')
                        continue;

                    Takes++;
                    var pair = $"{me}-{them}";
                    if (Taken.ContainsKey(pair))
                        Taken[pair]++;
                    Events.Add($"{time,6:F2} s  {pair} takes{(IsMirror(pair) ? string.Empty : " (same side)")}");
                }
                else if (LetNote.Match(note) is { Success: true } let)
                {
                    var me = Key(let.Groups[1].Value, let.Groups[2].Value);
                    var them = Key(let.Groups[3].Value, let.Groups[4].Value);
                    if (let.Groups[5].Success)
                    {
                        TooFar++;
                        Events.Add($"{time,6:F2} s  {(me[0] == 'A' ? $"{me}-{them}" : $"{them}-{me}")} wrists would turn too far");
                        continue;
                    }

                    if (me[0] != 'A')
                        continue;

                    LetGos++;
                    Events.Add($"{time,6:F2} s  {me}-{them} lets go");
                }
            }
        }

        public string Pairs() => string.Join(" ", PairNames.Where(p => Held[p] > 0f).Select(p => $"{p} {Held[p]:F1}s"));

        /// <summary> Takes beyond the first of each pair: a pair let go and taken again, or another pair after it. </summary>
        public int Retakes => Takes - Taken.Count(kv => kv.Value > 0);

        public float PerMinute(int count) => Seconds > 0f ? count * 60f / Seconds : 0f;

        public string Line()
            => $"held [{Pairs()}] take {PerMinute(Takes):F1}/min letgo {PerMinute(LetGos):F1}/min retakes {Retakes} swaps {Swaps} same-side {SameSide:F1}s (facing {SameFacing:F1}s, crossed {Crossed:F1}s, both {BothSame:F1}s, inward<={WorstInward:F2}) mirror-both {BothMirror:F1}s toofar {TooFar} roll<={WorstRoll:F0} spin<={WorstSpin:F0}/fr";
    }

    /// <summary> Two bodies face each other when their fronts are further round than this, as a cosine: 120 degrees, within 60 of straight at each other. </summary>
    public const float FacingFrom = -0.5f;

    /// <summary> The cosine of the angle between the two bodies' fronts, as the animation has the shoulders: -1 straight at each other. </summary>
    private static float Facing(Stage s) => Vector3.Dot(Front(s.One), Front(s.Two));

    private static Vector3 Front(FakeCharacter body)
    {
        var across = SceneKit.Animated(body, "j_ude_a_l") - SceneKit.Animated(body, "j_ude_a_r");
        var front = Vector3.Cross(across, Vector3.UnitY);
        front.Y = 0f;
        return front.LengthSquared() > 1e-8f ? Vector3.Normalize(front) : Vector3.UnitZ;
    }

    /// <summary> Past this many half shoulder widths in from its own shoulder toward its body's middle, a held hand counts as crossed. </summary>
    public const float CrossedFrom = 0.75f;

    /// <summary> How far in from its own shoulder toward its body's middle a hand's hold meets, in half shoulder widths (1: the middle), as the animation has the shoulders. </summary>
    private static float Inward(FakeCharacter body, HandState hand, FakeCharacter otherBody, HandState other)
    {
        var mine = hand.IsRight ? "r" : "l";
        var theirs = hand.IsRight ? "l" : "r";
        var own = SceneKit.Animated(body, $"j_ude_a_{mine}");
        var far = SceneKit.Animated(body, $"j_ude_a_{theirs}");
        var half = Vector3.Distance(own, far) * 0.5f;
        var side = Vector3.Normalize(own - far);
        var meet = (body.WorldNow($"j_te_{mine}") + otherBody.WorldNow($"j_te_{(other.IsRight ? "r" : "l")}")) * 0.5f;
        return -Vector3.Dot(meet - own, side) / MathF.Max(half, 1e-4f);
    }

    /// <summary> The shoulder crossing the engine counts (LinkEngine.Crossing) for the same-side pairs: above zero the arms make an X. </summary>
    private static float SameSideCrossing(Stage s)
    {
        Vector3 Sh(FakeCharacter b, string side) => SceneKit.Animated(b, $"j_ude_a_{side}");
        var (ar, al, br, bl) = (Sh(s.One, "r"), Sh(s.One, "l"), Sh(s.Two, "r"), Sh(s.Two, "l"));
        return Vector3.Distance(ar, br) + Vector3.Distance(al, bl) - Vector3.Distance(ar, bl) - Vector3.Distance(al, br);
    }

    // ---- scenes ----

    /// <summary> One scene: a name, how to set it up, and what to do each frame (time in seconds). </summary>
    internal sealed record Scene(string Name, float Seconds, Func<Stage> Make, Action<Stage, float> Each, Func<Stage, Meter, string?>? Verdict = null);

    /// <summary> A small idle sway of the whole second body and of every arm, so nothing stands perfectly still. </summary>
    private static void Idle(Stage s, float time, Arm a, Arm b, Arm? bRight = null)
    {
        var w1 = 3f * MathF.Sin(time * 2.1f);
        var w2 = 3f * MathF.Sin(time * 1.7f + 1f);
        s.Pose(s.AR, a, w1);
        s.Pose(s.AL, a, w2);
        s.Pose(s.BR, bRight ?? b, w2);
        s.Pose(s.BL, b, w1);
    }

    /// <summary> Where the second body stands: <paramref name="distance"/> in front of the first along +Z (root to root), <paramref name="offset"/> to the first one's left (+X), turned <paramref name="turn"/> degrees away from facing it. </summary>
    private static (Vector3 At, float Yaw) Facing(float distance, float offset, float turn) => (new Vector3(offset, 0f, distance), 180f + turn);

    /// <summary> Walks the second body in from 1.2 m further back along the line between them over 1.5 s, then stands with a small sway. </summary>
    private static Scene Approach(float distance, float offset, float turn, float scale, Grabs grabs, Arm a, Arm b, float seconds = 14f)
    {
        var (at, yaw) = Facing(distance, offset, turn);
        var from = at + Vector3.Normalize(at with { Y = 0f } + new Vector3(0f, 0f, 1e-3f)) * 1.2f;
        return new Scene($"approach d={distance:F2} off={offset:+0.00;-0.00} turn={turn:+0;-0} h={scale:F2} grab={grabs.Name} arms={Name(a)}/{Name(b)}", seconds,
            () => new Stage(from, yaw, scale, grabs),
            (s, time) =>
            {
                var share = DeformMath.SmoothStep(0f, 1.5f, time);
                var sway = new Vector3(0.012f * MathF.Sin(time * 1.3f), 0f, 0.015f * MathF.Sin(time * 0.9f + 0.5f));
                s.PlaceB(Vector3.Lerp(from, at, share) + sway, yaw + 2f * MathF.Sin(time * 0.7f), scale);
                Idle(s, time, a, b);
            });
    }

    private static string Name(Arm arm) => arm == Arm.Hang ? "hang" : arm == Arm.Front ? "front" : arm == Arm.Hip ? "hip" : arm == Arm.Cheek ? "cheek" : "other";

    /// <summary>
    /// Aria Vale's right holds Brio Two's left (the natural pair); Aria Vale's right goes up to Brio Two's cheek (a
    /// touch, here the hand turned off and raised) for 1.2 s; meanwhile Aria Vale's left takes Brio Two's left. Then
    /// Aria Vale's right comes back. At 8 s Brio Two's left hand swings out for half a second (an idle's gesture).
    /// </summary>
    private static Scene BusyRight(float distance, Grabs grabs, Arm arms, float offset = 0f) => new($"busy right then back d={distance:F2} off={offset:+0.00;-0.00} grab={grabs.Name} arms={Name(arms)}", 20f,
        () => new Stage(new Vector3(offset, 0f, distance), 180f, 1f, grabs),
        (s, time) =>
        {
            var busy = time is >= 3f and < 4.2f;
            s.A.Setup.Hands![R].Enabled = !busy;
            Idle(s, time, arms, arms);
            if (busy)
                s.Pose(s.AR, Arm.Cheek);
            if (time is >= 8f and < 8.5f)
                s.Pose(s.BL, new Arm(40f, 50f, 30f, 0f, 0f));
        });

    /// <summary>
    /// Brio Two's right hand is on her hip (a "Change Pose" idle) and Aria Vale's right is busy, so Aria Vale's left
    /// can only take Brio Two's left. At 6 s Aria Vale's right is free again; at 10 s Brio Two's right comes off her
    /// hip to hang. Natural: once both of Brio Two's hands are free, the two mirror pairs; never right in right with
    /// left in left.
    /// </summary>
    private static Scene HipThenFree(float distance, Grabs grabs, Arm? arms = null, float offset = 0f) => new($"hip then free d={distance:F2} off={offset:+0.00;-0.00} grab={grabs.Name} arms={Name(arms ?? Arm.Hang)}", 24f,
        () => new Stage(new Vector3(offset, 0f, distance), 180f, 1f, grabs),
        (s, time) =>
        {
            s.A.Setup.Hands![R].Enabled = time >= 6f;
            Idle(s, time, arms ?? Arm.Hang, arms ?? Arm.Hang, time < 10f ? Arm.Hip : arms ?? Arm.Hang);
        });

    /// <summary>
    /// The second body starts with her back to the first, a step in front (as at the end of TurnedRound: each hand holds
    /// the one on its own side, right in right, left in left, which is right there), then turns round to face him over
    /// <paramref name="turnSeconds"/>. Natural: the same-side holds let go as she comes round, and the two mirror pairs
    /// take hold, arms uncrossed. Not wanted: the arms crossed for a while before a normal two-hand hold.
    /// </summary>
    private static Scene TurnsToFace(float distance, float turnSeconds, Grabs grabs, bool left = true) => new($"turns to face d={distance:F2} over={turnSeconds:F1}s grab={grabs.Name} {(left ? "via left" : "via right")}", 16f,
        () => new Stage(new Vector3(0f, 0f, distance), 0f, 1f, grabs),
        (s, time) =>
        {
            var share = DeformMath.SmoothStep(3f, 3f + turnSeconds, time);
            s.PlaceB(new Vector3(0f, 0f, distance), (left ? 1f : -1f) * 180f * share, 1f);
            Idle(s, time, Arm.Hang, Arm.Hang);
        });

    /// <summary>
    /// Two face to face holding both hands as mirror pairs, then the second turns her upper body (here the whole body)
    /// <paramref name="turn"/> degrees and stays so: how far round the mirror holds stay, and whether same-side pairs
    /// take over.
    /// </summary>
    private static Scene TurnAway(float distance, float turn, Grabs grabs) => new($"mirror then turns {turn:+0;-0} d={distance:F2} grab={grabs.Name}", 14f,
        () => new Stage(new Vector3(0f, 0f, distance), 180f, 1f, grabs),
        (s, time) =>
        {
            var share = DeformMath.SmoothStep(3f, 5f, time);
            s.PlaceB(new Vector3(0f, 0f, distance), 180f + turn * share, 1f);
            Idle(s, time, Arm.Hang, Arm.Hang);
        });

    /// <summary>
    /// Face to face holding both hands as mirror pairs while the second body's hands are turned round their forearms in
    /// the animation by <paramref name="roll"/> degrees (palms back, out, forward): how often "their wrists would have to
    /// turn too far" lets go, and what the hands take after.
    /// </summary>
    private static Scene RolledHands(float distance, float roll, Grabs grabs) => new($"rolled hands {roll:+0;-0} d={distance:F2} grab={grabs.Name}", 16f,
        () => new Stage(new Vector3(0f, 0f, distance), 180f, 1f, grabs),
        (s, time) => Idle(s, time, Arm.Front, Arm.Front with { Roll = roll }));

    /// <summary>
    /// Face to face, one hand of each turned off (Aria Vale's right, Brio Two's right): the only hands left are Aria
    /// Vale's left and Brio Two's left, a same-side pair straight across that crosses to the middle. Natural: none,
    /// unless Brio Two stands well over to Aria Vale's left.
    /// </summary>
    private static Scene OnlySameSide(float distance, float offset, Arm? arms = null) => new($"same side alone d={distance:F2} off={offset:+0.00;-0.00} arms={Name(arms ?? Arm.Hang)}", 8f,
        () =>
        {
            var s = new Stage(new Vector3(offset, 0f, distance), 180f, 1f, Grabs.Even6);
            s.A.Setup.Hands![R].Enabled = false;
            s.B.Setup.Hands![R].Enabled = false;
            return s;
        },
        (s, time) => Idle(s, time, arms ?? Arm.Hang, arms ?? Arm.Hang));

    /// <summary> One hand each: Aria Vale's left with both of Brio Two's on offer, Brio Two standing <paramref name="offset"/> over to Aria Vale's left. Natural: the nearer pair that does not cross. </summary>
    private static Scene OneHand(float distance, float offset) => new($"one hand: Aria Vale left alone d={distance:F2} off={offset:+0.00;-0.00}", 8f,
        () =>
        {
            var s = new Stage(new Vector3(offset, 0f, distance), 180f, 1f, Grabs.Even6);
            s.A.Setup.Hands![R].Enabled = false;
            return s;
        },
        (s, time) => Idle(s, time, Arm.Hang, Arm.Hang));

    internal static IEnumerable<Scene> Scenes()
    {
        foreach (var grabs in new[] { Grabs.Field, Grabs.Even4, Grabs.Even6, Grabs.Cross })
        {
            foreach (var d in new[] { 0.45f, 0.6f, 0.75f, 0.9f })
            {
                foreach (var off in new[] { 0f, 0.15f, -0.15f })
                {
                    foreach (var turn in new[] { 0f, 25f, -25f, 45f, -45f })
                    {
                        foreach (var h in new[] { 1f, 0.85f, 1.15f })
                        {
                            yield return Approach(d, off, turn, h, grabs, Arm.Hang, Arm.Hang);
                            yield return Approach(d, off, turn, h, grabs, Arm.Front, Arm.Front);
                        }
                    }
                }
            }
        }

        foreach (var grabs in new[] { Grabs.Cross, Grabs.Even6, Grabs.Even4 })
        {
            foreach (var d in new[] { 0.42f, 0.5f, 0.6f })
            {
                yield return BusyRight(d, grabs, Arm.Hang);
                yield return BusyRight(d, grabs, Arm.Front);
                yield return BusyRight(d, grabs, Arm.Front, 0.15f);
                yield return HipThenFree(d, grabs);
                yield return HipThenFree(d, grabs, Arm.Front, 0.15f);
            }
        }

        foreach (var grabs in new[] { Grabs.Even4, Grabs.Even6 })
        {
            foreach (var d in new[] { 0.35f, 0.45f, 0.6f })
            {
                foreach (var over in new[] { 1f, 2.5f })
                {
                    yield return TurnsToFace(d, over, grabs);
                    yield return TurnsToFace(d, over, grabs, left: false);
                }
            }

            foreach (var turn in new[] { 30f, 45f, 60f, 75f, 90f, -45f, -90f })
                yield return TurnAway(0.5f, turn, grabs);

            foreach (var roll in new[] { 60f, 90f, 120f, 150f, 170f, -90f, -150f })
                yield return RolledHands(0.6f, roll, grabs);
        }

        foreach (var d in new[] { 0.45f, 0.6f, 0.75f })
        {
            foreach (var off in new[] { 0f, 0.15f, 0.3f, 0.45f })
            {
                yield return OnlySameSide(d, off);
                yield return OnlySameSide(d, off, Arm.Front);
                yield return OneHand(d, off);
            }
        }
    }

    public static Meter Play(Scene scene, out Stage stage)
    {
        stage = scene.Make();
        var meter = new Meter();
        var frames = (int)MathF.Round(scene.Seconds / Dt);
        for (var frame = 0; frame < frames; frame++)
        {
            var time = frame * Dt;
            scene.Each(stage, time);
            stage.World.Frame(Dt);
            meter.Sample(stage, time + Dt);
        }

        return meter;
    }

    // ---- the probe ----

    public static void Probe(string? word)
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        var groups = new Dictionary<string, (int Scenes, int Crossed, float CrossedSeconds, int Churn, int Swapping, int NoMirror)>();
        foreach (var scene in Scenes())
        {
            if (word != null && !scene.Name.Contains(word, StringComparison.OrdinalIgnoreCase))
                continue;

            var meter = Play(scene, out var stage);
            var group = scene.Name.Split(' ')[0] + (scene.Name.StartsWith("approach", StringComparison.Ordinal) ? " " + scene.Name.Split(' ').Last() + " " + scene.Name.Split(' ')[^2] : string.Empty);
            var g = groups.TryGetValue(group, out var was) ? was : default;
            g.Scenes++;
            g.Crossed += meter.Crossed > 0.2f ? 1 : 0;
            g.CrossedSeconds += meter.Crossed;
            g.Churn += meter.Retakes > 0 ? 1 : 0;
            g.Swapping += meter.Swaps > 0 ? 1 : 0;
            groups[group] = g;

            var notable = word != null || meter.SameSide > 0.2f || meter.Retakes > 0 || meter.Swaps > 0 || meter.TooFar > 0 || !scene.Name.StartsWith("approach", StringComparison.Ordinal);
            if (notable)
            {
                Console.WriteLine($"{scene.Name}");
                Console.WriteLine($"    {meter.Line()}  [shoulder X {SameSideCrossing(stage):+0.000;-0.000} m]  end: {End(stage)}");
                if (Trace)
                {
                    Console.WriteLine("      wrist roll from the animation while held (mean/most): " + string.Join(", ", meter.Rolls.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key} {kv.Value.Sum / Math.Max(kv.Value.Count, 1):F0}/{kv.Value.Most:F0}")));
                    foreach (var e in meter.Events)
                        Console.WriteLine($"      {e}");
                }
            }

            stage.Dispose();
        }

        Console.WriteLine();
        Console.WriteLine("by group: scenes, with crossed holds (>0.2 s), crossed seconds, with retakes, with swaps");
        foreach (var (name, g) in groups.OrderBy(kv => kv.Key))
            Console.WriteLine($"  {name,-60} {g.Scenes,4} {g.Crossed,4} {g.CrossedSeconds,8:F1} s {g.Churn,4} {g.Swapping,4}");
    }

    private static string End(Stage s)
    {
        var held = new List<string>();
        foreach (var pair in PairNames)
        {
            var a = s.Hand('A', pair[1] == 'R' ? R : L);
            var b = s.Hand('B', pair[4] == 'R' ? R : L);
            if (ReferenceEquals(a.Partner, b) && ReferenceEquals(b.Partner, a) && MathF.Min(a.Weight, b.Weight) > 0.5f)
                held.Add(pair);
        }

        return held.Count == 0 ? "nothing held" : string.Join(" + ", held);
    }

    /// <summary> How far apart the hands of every pair are where the animation has them, at the end, for reading a scene. </summary>
    public static string Gaps(Stage s)
        => string.Join(", ", PairNames.Select(p => $"{p} {Vector3.Distance(s.Hand('A', p[1] == 'R' ? R : L).GripWorld, s.Hand('B', p[4] == 'R' ? R : L).GripWorld):F2}"));

    // ---- the checks a natural pairing passes ----

    /// <summary>
    /// What natural face to face pairing should pass. Run with the group checks (see GroupHoldChecks).
    /// </summary>
    public static void Run(T t)
    {
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;

        // Face to face, any distance friends stand at, a little off or turned, any height: never crossed.
        var crossedScenes = 0;
        var worst = (Name: string.Empty, Seconds: 0f);
        var count = 0;
        foreach (var grabs in new[] { Grabs.Field, Grabs.Even4, Grabs.Even6, Grabs.Cross })
        {
            foreach (var d in new[] { 0.45f, 0.6f, 0.75f, 0.9f })
            {
                foreach (var (off, turn, h) in new[] { (0f, 0f, 1f), (0.15f, 25f, 0.85f), (-0.15f, -45f, 1.15f), (0f, 45f, 1f) })
                {
                    foreach (var arms in new[] { Arm.Hang, Arm.Front })
                    {
                        var scene = Approach(d, off, turn, h, grabs, arms, arms, 10f);
                        var meter = Play(scene, out var stage);
                        stage.Dispose();
                        count++;
                        if (meter.SameFacing > 0.1f)
                            crossedScenes++;
                        if (meter.SameFacing > worst.Seconds)
                            worst = (scene.Name, meter.SameFacing);
                    }
                }
            }
        }

        t.Check($"facing: walking up face to face, only mirror pairs ({crossedScenes} of {count} scenes held a same-side pair; worst {worst.Seconds:F1} s, {worst.Name})", crossedScenes == 0);

        // The hand that was busy comes back: no same-side hold across the body meanwhile, and the mirror pairs in the end.
        foreach (var grabs in new[] { Grabs.Cross, Grabs.Even6 })
        {
            var meter = Play(BusyRight(0.5f, grabs, Arm.Front, 0.15f), out var stage);
            t.Check($"facing: a busy right hand comes back ({grabs.Name}): no same-side hold ({meter.SameFacing:F1} s), no swaps ({meter.Swaps}); end {End(stage)}",
                meter.SameFacing < 0.1f && meter.Swaps <= 1);
            stage.Dispose();
        }

        // Brio Two's right comes off her hip: in the end the two mirror pairs, never both same-side pairs.
        foreach (var grabs in new[] { Grabs.Cross, Grabs.Even6 })
        {
            var meter = Play(HipThenFree(0.5f, grabs, Arm.Front, 0.15f), out var stage);
            var end = End(stage);
            t.Check($"facing: hand off the hip ({grabs.Name}): no same-side hold ({meter.SameFacing:F1} s); end {end}",
                meter.SameFacing < 0.1f);
            stage.Dispose();
        }

        // She turns round to face him: the same-side holds let go, the mirror pairs take hold within 3 s of her facing him.
        foreach (var d in new[] { 0.35f, 0.45f })
        {
            var meter = Play(TurnsToFace(d, 1f, Grabs.Even6), out var stage);
            t.Check($"facing: she turns round to face him (d {d:F2}): a same-side pair held {meter.SameFacing:F1} s once facing, both mirror pairs from {meter.FirstMirrorBoth:F1} s; end {End(stage)}",
                meter.SameFacing < 0.5f && meter.FirstMirrorBoth is > 0f and < 6.5f && End(stage) == "AR-BL + AL-BR");
            stage.Dispose();
        }

        // NaturalHoldTests.NoSecondHoldAcrossTheFirst with her 25 cm to his right, where right in right does not cross: it
        // holds, and the two left hands still do not take hold across it (what that test means, under the rule as well).
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var two = FakeCharacter.WithSockets(new Vector3(-0.25f, 0f, 0.30f), 180f);
            var world = new World { HandsEnabled = true, PlainHands = true };
            var a = world.Add(one, "One");
            var b = world.Add(two, "Two");
            foreach (var member in new[] { a, b })
            {
                member.Setup.Hugs = false;
                foreach (var hand in member.Setup.Hands!)
                    (hand.Touch, hand.GrabDistance) = (false, 0.6f);
            }

            a.Setup.Hands![L].Enabled = b.Setup.Hands![L].Enabled = false;
            world.Run(180);
            var first = ReferenceEquals(a.Hands[R].Partner, b.Hands[R]) && a.Hands[R].Weight > 0.5f;
            a.Setup.Hands[L].Enabled = b.Setup.Hands[L].Enabled = true;
            var crossed = 0;
            for (var frame = 0; frame < 240; frame++)
            {
                world.Frame();
                if (ReferenceEquals(a.Hands[L].Partner, b.Hands[L]))
                    crossed++;
            }

            t.Check($"facing: right in right with her 25 cm to his right ({(first ? "held" : "not held")}), the left hands do not take hold across it ({crossed} frames)", first && crossed == 0);
        }

        // Only the two left hands free, straight across: no hold (it would cross to the middle). Well over to the left: it holds.
        {
            var meter = Play(OnlySameSide(0.6f, 0f, Arm.Front), out var stage);
            t.Check($"facing: only the two left hands, straight across: not held ({meter.Pairs()})", meter.Held["AL-BL"] < 0.1f);
            stage.Dispose();
            meter = Play(OnlySameSide(0.6f, 0.45f, Arm.Front), out stage);
            t.Check($"facing: only the two left hands, she stands 45 cm over to his left: held ({meter.Pairs()})", meter.Held["AL-BL"] > 3f);
            stage.Dispose();
        }
    }
}
