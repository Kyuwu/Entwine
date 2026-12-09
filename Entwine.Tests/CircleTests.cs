using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text.RegularExpressions;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Three or four people standing in a ring facing inward, everybody's hands on:
/// which hands pair up, whether the ring closes, how often hands change partners or take and let go, how long two hands
/// that do not hold sit inside each other, and how far held wrists turn. Body k stands at angle 360k/N round the middle,
/// facing it, so body k+1 is on body k's right: the natural ring is k's right hand in k+1's left hand.
/// Run: Entwine.Tests.exe circle [word] [trace] [why]
/// </summary>
internal static class CircleTests
{
    /// <summary> CIRCLE_OVERLAP=N: with trace, every Nth frame on which two hands that do not hold each other are closer than 3 cm is spelled out. </summary>
    private static readonly int OverlapEvery = int.TryParse(Environment.GetEnvironmentVariable("CIRCLE_OVERLAP"), out var every) ? every : 0;

    private static readonly string[] Names = ["Aria", "Brio", "Lina", "Tali", "Fifth"];

    /// <summary> With this set, <see cref="Play"/> draws every body of the ring at that time into that file (see ArmPictures). </summary>
    public static (float At, string File)? Shot;

    internal sealed record Ring(string Name, int Count, float Radius, string Grab, float Seconds)
    {
        /// <summary> Small turns and steps of every body, and an idle sway of the arms. </summary>
        public bool Move { get; init; } = true;

        /// <summary> This body plays a looping emote (hands keep hold) that swings both arms; -1 for none. </summary>
        public int Emoter { get; init; } = 2;

        /// <summary> How big the emote's swing is: 1 a lively dance, 0.4 a sway. </summary>
        public float EmoteSize { get; init; } = 1f;

        /// <summary> This body walks in from outside the ring at <see cref="JoinAt"/> seconds; -1 for none. </summary>
        public int JoinLate { get; init; } = -1;

        public float JoinAt { get; init; } = 4f;

        /// <summary> Hands hold without turning palms (no wrist arrangement): the arm reach on its own. </summary>
        public bool Plain { get; init; }

        public float YawJitter { get; init; } = 8f;
        public float StepJitter { get; init; } = 0.04f;

        /// <summary> The ring is squeezed or stretched along one axis: an uneven ring, as people really stand. </summary>
        public float Squash { get; init; }

        /// <summary> Where each body stands and which way it faces at time s, instead of the ring: (body, s) to (place, yaw in degrees). </summary>
        public Func<int, float, (Vector3 At, float Yaw)>? Placement { get; init; }

        /// <summary> When each hand is switched on, in seconds: [2k] body k's right, [2k + 1] its left. Null: all from the start. </summary>
        public float[]? FreeAt { get; init; }

        /// <summary> The idle has the hands in front of the belly, near the middle, instead of hanging at the sides. </summary>
        public bool Front { get; init; }

        /// <summary> Short emotes that are over by themselves (hands let go and take hold again): (body, from, to) in seconds. </summary>
        public (int Body, float From, float To)[] Emotes { get; init; } = [];

        /// <summary> A body that turns on the spot over the scene: (body, from s, to s, degrees). </summary>
        public (int Body, float From, float To, float Degrees)[] Turns { get; init; } = [];
    }

    internal sealed class Outcome
    {
        public string Name = string.Empty;
        public float Seconds;
        public float PairsHeld; // on average over the last half
        public float PairsHeldEnd; // last frame
        public float RingClosedShare; // share of the last half with every natural neighbour pair held
        public bool RingClosedAtEnd;
        public float UnnaturalPairSeconds; // pair-seconds of holds that are not the natural ring pair
        public float CrossedPairSeconds; // of those, same-side pairs (R-R, L-L)
        public float AcrossPairSeconds; // of those, between two who are not neighbours (four in a ring: straight across)
        public float WrongWayPairSeconds; // of those, a right in a left the wrong way round the ring: each arm across its own body to the far neighbour
        public int Swaps; // a hand starts holding another hand within 3 s of holding a different one
        public int Takes, LetGoes, Wrists; // per pair of hands, from the notes
        public int Changes; // times the log said a group changes hands to a set of pairs chosen together (LinkEngine.Contest)
        public float OverlapSeconds, IntoSeconds; // pair-seconds of hands of two bodies, not holding each other, closer than 3 cm / inside each other
        public float MostTravel, MostFar, MostStep; // wrist roll beyond the animation (TwistTests.Judge)
        public int Winds;
        public readonly Dictionary<string, float> Refusals = new(); // why a natural ring pair was not held, in seconds, over the last half
        public readonly Dictionary<string, float> OverlapBy = new();
        public readonly Dictionary<string, float> HeldBy = new(); // pair-seconds per held pair, over the whole scene
        public readonly Dictionary<string, int> Drops = new(); // why a hold stopped being wanted, by reason
        public float WeakSeconds, ZombieSeconds; // pair-seconds of holds that are on but under half strength / at nothing (the hands reserved, nothing shown)
        public float BlockingSeconds; // of the pair-seconds at nothing, those where one of the two hands has another hand well within reach that it could hold instead (see KeepsOff)
        public readonly Dictionary<string, float> OverlapWhy = new(); // what the two hands were doing while closer than 3 cm
        public readonly Dictionary<string, float> OverlapFreeWhy = new(); // for two free hands closer than 3 cm: why they do not hold
        public readonly List<string> Story = new();

        public float PerMinute(int count) => count * 60f / MathF.Max(Seconds, 1e-3f);

        /// <summary> Which pairs held for how long, and how often hands took, let go and changed. </summary>
        public string Pairs()
            => string.Join(", ", HeldBy.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => string.Create(CultureInfo.InvariantCulture, $"{kv.Key} {kv.Value:F1}s")))
               + $"; {Takes} takes, {LetGoes} lets go, {Swaps} swaps, {Changes} changes";

        /// <summary>
        /// The same pairing as another run of the scene: the same pairs held, each as long to within a few frames (a hand
        /// eases in a frame sooner or later by which of the two is written first), and as many takes, lets go and changes.
        /// </summary>
        public bool SamePairs(Outcome other)
            => Takes == other.Takes && LetGoes == other.LetGoes && Swaps == other.Swaps && Changes == other.Changes && HeldBy.Count == other.HeldBy.Count
               && HeldBy.All(kv => other.HeldBy.TryGetValue(kv.Key, out var seconds) && MathF.Abs(seconds - kv.Value) <= 0.1f);
    }

    // ---- private engine helpers, read by reflection so the same file runs on any version ----

    private static readonly MethodInfo? SitsM = typeof(LinkEngine).GetMethod("Sits", BindingFlags.NonPublic | BindingFlags.Static);
    private static readonly MethodInfo? NaturalSideM = typeof(LinkEngine).GetMethod("NaturalSide", BindingFlags.NonPublic | BindingFlags.Static);
    private static readonly MethodInfo? PairedM = typeof(LinkEngine).GetMethod("Paired", BindingFlags.NonPublic | BindingFlags.Static);
    private static readonly MethodInfo? CrossesM = typeof(LinkEngine).GetMethod("CrossesTheOther", BindingFlags.NonPublic | BindingFlags.Static);
    private static readonly MethodInfo? CrossingM = typeof(LinkEngine).GetMethod("Crossing", BindingFlags.NonPublic | BindingFlags.Static);
    private static readonly FieldInfo? NearF = typeof(LinkEngine).GetField("handsNear", BindingFlags.NonPublic | BindingFlags.Instance);
    private static readonly FieldInfo? StepF = typeof(LinkEngine).GetField("stepCount", BindingFlags.NonPublic | BindingFlags.Instance);

    private static bool Call(MethodInfo? m, params object[] args) => m == null || (bool)m.Invoke(null, args)!;

    private static float CrossingOf(HandState a, HandState b, HandState oa, HandState ob)
        => CrossingM == null ? 0f : (float)CrossingM.Invoke(null, [a, b, oa, ob])!;

    private static HandState? Other(HandState hand) => hand.Owner.Hands.FirstOrDefault(h => !ReferenceEquals(h, hand) && h.Standard && h.Found && h.IsRight != hand.IsRight);

    /// <summary>
    /// Whether a hold is the one people make: each hand holds a hand whose shoulder is over on its own side of its body
    /// (seen along the line of its own shoulders). Face to face that is straight across (my right in your left); side by
    /// side the two near hands; in a ring each right hand in the left hand of the neighbour on its right; one behind the
    /// other each in the one on its own side.
    /// </summary>
    public static bool Natural(HandState h, HandState p)
    {
        static bool OnItsSide(HandState hand, HandState other)
        {
            if (Other(hand) is not { } twin)
                return true;
            var right = hand.IsRight ? hand.ShoulderWorld - twin.ShoulderWorld : twin.ShoulderWorld - hand.ShoulderWorld;
            var middle = (hand.ShoulderWorld + twin.ShoulderWorld) * 0.5f;
            var x = Vector3.Dot(other.ShoulderWorld - middle, right);
            return hand.IsRight ? x > 0f : x < 0f;
        }

        return OnItsSide(h, p) && OnItsSide(p, h);
    }

    // ---- the scenes ----

    public static List<Ring> Scenes()
    {
        var list = new List<Ring>();
        foreach (var r in new[] { 0.28f, 0.32f, 0.36f, 0.40f, 0.50f, 0.60f, 0.70f, 0.90f })
        {
            foreach (var grab in new[] { "default", "field", "wide", "max" })
                list.Add(new Ring(N($"3 in a ring r={r:F2} grab={grab}"), 3, r, grab, 40f));
        }

        foreach (var r in new[] { 0.36f, 0.42f, 0.50f, 0.60f, 0.70f, 0.90f })
        {
            foreach (var grab in new[] { "default", "field", "wide", "max" })
                list.Add(new Ring(N($"4 in a ring r={r:F2} grab={grab}"), 4, r, grab, 40f) { Emoter = 2 });
        }

        // Controls: still, no emote; and the sway alone.
        foreach (var (r, grab) in new[] { (0.30f, "default"), (0.40f, "wide"), (0.50f, "max") })
        {
            list.Add(new Ring($"3 still r={r:F2} grab={grab}", 3, r, grab, 30f) { Move = false, Emoter = -1 });
            list.Add(new Ring($"3 sway-only r={r:F2} grab={grab}", 3, r, grab, 30f) { Emoter = -1 });
        }

        foreach (var (r, grab) in new[] { (0.40f, "default"), (0.55f, "wide") })
        {
            list.Add(new Ring($"4 still r={r:F2} grab={grab}", 4, r, grab, 30f) { Move = false, Emoter = -1 });
            list.Add(new Ring($"4 sway-only r={r:F2} grab={grab}", 4, r, grab, 30f) { Emoter = -1 });
        }

        // An uneven ring, as people stand: one pair of neighbours closer than the others.
        foreach (var (r, grab) in new[] { (0.32f, "default"), (0.42f, "wide"), (0.36f, "field") })
            list.Add(new Ring($"3 uneven r={r:F2} grab={grab}", 3, r, grab, 40f) { Squash = 0.25f });

        // Two hold both hands face to face, a third walks in: does the ring form?
        foreach (var (r, grab) in new[] { (0.30f, "default"), (0.40f, "wide"), (0.36f, "field") })
        {
            list.Add(new Ring($"3 joins two r={r:F2} grab={grab}", 3, r, grab, 40f) { JoinLate = 2, Emoter = -1 });
            list.Add(new Ring($"3 joins two r={r:F2} grab={grab} emote", 3, r, grab, 40f) { JoinLate = 2, Emoter = 2 });
        }

        list.Add(new Ring("4 joins three r=0.45 grab=default", 4, 0.45f, "default", 40f) { JoinLate = 3, Emoter = -1 });
        list.Add(new Ring("4 joins three r=0.55 grab=wide", 4, 0.55f, "wide", 40f) { JoinLate = 3, Emoter = -1 });

        list.AddRange(Triangles());
        return list;
    }

    /// <summary>
    /// Aria and Brio face each other, Lina stands at the side facing the gap between them (on Aria's left, Brio's
    /// right), so the natural ring is Aria R in Brio L (straight across), Brio R in Lina L and Lina R in Aria L. Played
    /// with the hands free all at once, with one hand free late, with a short emote, and with Lina walking in to two
    /// who already hold both hands.
    /// </summary>
    public static List<Ring> Triangles()
    {
        var list = new List<Ring>();
        foreach (var d in new[] { 0.40f, 0.50f })
        {
            foreach (var front in new[] { false, true })
            {
                foreach (var grab in new[] { "field", "wide" })
                {
                    var tag = N($"tri d={d:F2} {(front ? "front" : "hang")} grab={grab}");
                    (Vector3, float) Place(int k, float s) => k switch
                    {
                        0 => (Vector3.Zero, 0f),
                        1 => (new Vector3(0f, 0f, d), 180f),
                        _ => (new Vector3(0.42f, 0f, d * 0.5f), -90f),
                    };

                    (Vector3, float) Walk(int k, float s)
                    {
                        if (k != 2)
                            return Place(k, s);
                        var share = Math.Clamp((s - 6f) / 2f, 0f, 1f);
                        return (new Vector3(0.42f + (1.6f - 0.42f) * (1f - share), 0f, d * 0.5f), -90f);
                    }

                    var free = new float[6];
                    list.Add(new Ring($"{tag} all free", 3, 0f, grab, 40f) { Placement = Place, Front = front, Emoter = -1 });
                    list.Add(new Ring($"{tag} all free, Lina loops", 3, 0f, grab, 40f) { Placement = Place, Front = front, Emoter = 2 });
                    list.Add(new Ring($"{tag} Brio L late", 3, 0f, grab, 40f) { Placement = Place, Front = front, Emoter = 2, FreeAt = [0f, 0f, 0f, 4f, 0f, 0f] });
                    list.Add(new Ring($"{tag} Aria L late", 3, 0f, grab, 40f) { Placement = Place, Front = front, Emoter = 2, FreeAt = [0f, 4f, 0f, 0f, 0f, 0f] });
                    list.Add(new Ring($"{tag} Lina walks in", 3, 0f, grab, 40f) { Placement = Walk, Front = front, Emoter = 2 });
                    list.Add(new Ring($"{tag} Brio short emote", 3, 0f, grab, 40f) { Placement = Place, Front = front, Emoter = 2, Emotes = [(1, 12f, 14.5f)] });
                    list.Add(new Ring($"{tag} Aria turns to the middle", 3, 0f, grab, 40f) { Placement = Place, Front = front, Emoter = 2, Turns = [(0, 10f, 13f, 30f), (1, 10f, 13f, -30f)] });
                }
            }
        }

        return list;
    }

    /// <summary>
    /// Many rings as people stand them: three or four, a little uneven, each facing somewhere near the middle (within
    /// 35 degrees), every hand switched on at its own moment in the first six seconds so holds form in a random order,
    /// half of them with hands in front, half with Lina looping an emote, half with one short emote somewhere.
    /// </summary>
    public static List<Ring> Random(int count, int seed0 = 1)
    {
        var list = new List<Ring>();
        for (var seed = seed0; seed < seed0 + count; seed++)
        {
            var rng = new System.Random(seed);
            var n = rng.Next(2) == 0 ? 3 : 4;
            var r = n == 3 ? 0.28f + 0.14f * rng.NextSingle() : 0.36f + 0.14f * rng.NextSingle();
            var grab = new[] { "default", "field", "wide" }[rng.Next(3)];
            var angles = Enumerable.Range(0, n).Select(k => 360f * k / n + 20f * (rng.NextSingle() - 0.5f)).ToArray();
            var radii = Enumerable.Range(0, n).Select(_ => r + 0.06f * (rng.NextSingle() - 0.5f)).ToArray();
            var yaws = Enumerable.Range(0, n).Select(_ => 70f * (rng.NextSingle() - 0.5f)).ToArray();
            var free = Enumerable.Range(0, 2 * n).Select(_ => 6f * rng.NextSingle()).ToArray();
            var front = rng.Next(2) == 0;
            var emoter = rng.Next(2) == 0 ? 2 : -1;
            var emotes = rng.Next(2) == 0 ? new[] { (rng.Next(n), 12f + 10f * rng.NextSingle(), 0f) } : [];
            for (var e = 0; e < emotes.Length; e++)
                emotes[e].Item3 = emotes[e].Item2 + 2.5f;

            (Vector3, float) Place(int k, float s)
            {
                var rad = angles[k] * MathF.PI / 180f;
                return (new Vector3(MathF.Sin(rad), 0f, MathF.Cos(rad)) * radii[k], angles[k] + 180f + yaws[k]);
            }

            list.Add(new Ring($"random {seed}: {n} r={r:F2} grab={grab}{(front ? " front" : "")}{(emoter >= 0 ? " loop" : "")}{(emotes.Length > 0 ? $" emote{emotes[0].Item1}@{emotes[0].Item2:F0}" : "")} yaw {string.Join("/", yaws.Select(y => y.ToString("F0")))}", n, r, grab, 40f)
            {
                Placement = Place, FreeAt = free, Front = front, Emoter = emoter, Emotes = emotes,
            });
        }

        return list;
    }


    private static float GrabFor(string grab, int body, bool right) => grab switch
    {
        "field" => body == 0 && right ? 0.6f : 0.2f,
        "wide" => 0.4f,
        "max" => 0.6f,
        _ when float.TryParse(grab, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var metres) => metres,
        _ => 0.2f,
    };

    /// <summary> Where body k stands and which way it faces at time s. </summary>
    private static (Vector3 At, float Yaw) Where(Ring ring, int k, float s)
    {
        var (at0, yaw0) = WhereBase(ring, k, s);
        foreach (var (body, from, to, degrees) in ring.Turns)
        {
            if (body == k)
                yaw0 += degrees * Math.Clamp((s - from) / MathF.Max(to - from, 1e-3f), 0f, 1f);
        }

        return (at0, yaw0);
    }

    private static (Vector3 At, float Yaw) WhereBase(Ring ring, int k, float s)
    {
        if (ring.Placement != null)
        {
            var (pat, pyaw) = ring.Placement(k, s);
            if (ring.Move)
            {
                pat += new Vector3(ring.StepJitter * MathF.Sin(s * (0.9f + 0.23f * k) + 2f * k), 0f, ring.StepJitter * 0.7f * MathF.Sin(s * (0.7f + 0.19f * k) + k));
                pyaw += ring.YawJitter * MathF.Sin(s * (1.3f + 0.17f * k) + 0.7f * k);
            }

            return (pat, pyaw);
        }

        var n = ring.Count;
        var angle = 360f * k / n;
        var radius = ring.Radius;
        var yawJitter = 0f;
        if (ring.Move)
        {
            angle += 2f * MathF.Sin(s * (0.37f + 0.11f * k) + k);
            radius += ring.StepJitter * MathF.Sin(s * (0.9f + 0.23f * k) + 2f * k);
            yawJitter = ring.YawJitter * MathF.Sin(s * (1.3f + 0.17f * k) + 0.7f * k);
        }

        if (k == ring.JoinLate)
        {
            // Out of everybody's reach until JoinAt, then two seconds walking in.
            var share = Math.Clamp((s - ring.JoinAt) / 2f, 0f, 1f);
            radius = 1.8f + (radius - 1.8f) * share;
        }

        var rad = angle * MathF.PI / 180f;
        var at = new Vector3(MathF.Sin(rad), 0f, MathF.Cos(rad)) * radius;
        if (ring.Squash != 0f)
            at.X *= 1f - ring.Squash;
        return (at, angle + 180f + yawJitter);
    }

    private static Vector3 RightOf(float yaw)
    {
        var rad = yaw * MathF.PI / 180f;
        return new Vector3(-MathF.Cos(rad), 0f, MathF.Sin(rad));
    }

    private static void Arms(Ring ring, Dictionary<(int, string), ArmMover> arms, int k, float s)
    {
        foreach (var side in new[] { "r", "l" })
        {
            var arm = arms[(k, side)];
            var phase = side == "r" ? 0f : MathF.PI;
            if (k == ring.Emoter)
            {
                // A looping emote that swings both arms, the two out of step: hands keep hold.
                var e = ring.EmoteSize;
                var w = 2f * MathF.PI * 0.7f * s + phase;
                arm.Pose(e * (25f + 25f * MathF.Sin(w)), e * (12f + 10f * MathF.Sin(w + 1f)), e * (35f + 25f * MathF.Sin(2f * w)), e * 30f * MathF.Sin(w), e * 10f * MathF.Sin(w + 2f));
            }
            else
            {
                // Hands in front: the upper arm a little forward and in, the elbow bent, so the hand rests by the belly.
                var (raise, outward, bend) = ring.Front ? (20f, -12f, 55f) : (0f, 0f, 0f);
                var m = ring.Move ? 1f : 0f;
                arm.Pose(raise + m * 3f * MathF.Sin(s * 1.3f + k + phase), outward + m * (2f + 2f * MathF.Sin(s * 0.9f + k)), bend + m * (6f + 4f * MathF.Sin(s * 1.1f + 1f + k)), m * 5f * MathF.Sin(s * 0.7f + k), m * 3f * MathF.Sin(s * 1.9f + k));
            }
        }
    }

    private static readonly Regex TakeNote = new("\"(Right|Left) hand\" takes \\w+ \"(Right|Left) hand\"$", RegexOptions.Compiled);
    private static readonly Regex LetNote = new("\"(Right|Left) hand\" lets go of \\w+ \"(Right|Left) hand\"($|:)", RegexOptions.Compiled);

    /// <param name="order"> The order the members are added in, as another client would have them; null for the scene's own, or CIRCLE_ORDER's. </param>
    public static Outcome Play(Ring ring, bool trace = false, bool why = false, float fps = 60f, int[]? order = null)
    {
        var n = ring.Count;
        var world = new World { HandsEnabled = true, PlainHands = ring.Plain };
        var bodies = new List<FakeCharacter>();
        var members = new List<Member>();
        var arms = new Dictionary<(int, string), ArmMover>();
        try
        {
            // Another client sees the same scene with its own character first (CIRCLE_ORDER=1,0,2 adds Brio first):
            // the engine's list order and the hands' ids differ, the scene does not.
            order ??= Environment.GetEnvironmentVariable("CIRCLE_ORDER") is { } o && o.Split(',').Length == n
                ? o.Split(',').Select(int.Parse).ToArray() : Enumerable.Range(0, n).ToArray();
            var made = new Dictionary<int, (FakeCharacter Body, Member Member)>();
            foreach (var k in order)
            {
                var (at0, yaw0) = Where(ring, k, 0f);
                var body0 = FakeCharacter.WithSockets(at0, yaw0);
                made[k] = (body0, world.Add(body0, Names[k]));
            }

            for (var k = 0; k < n; k++)
            {
                var body = made[k].Body;
                bodies.Add(body);
                var member = made[k].Member;
                member.IsLocal = k == 0;
                member.Kin = k == 0 ? Kin.Other : Kin.Pair;
                member.Setup.Hugs = false;
                member.Setup.Plugs = [];
                member.Setup.Sockets = [];
                foreach (var hand in member.Setup.Hands!)
                {
                    hand.Touch = false;
                    hand.GrabDistance = GrabFor(ring.Grab, k, hand.End == "j_te_r");
                }

                members.Add(member);
                arms[(k, "r")] = new ArmMover(body, "r");
                arms[(k, "l")] = new ArmMover(body, "l");
            }

            // Two face to face holding both hands before the late one walks in: start them face to face.
            var outcome = new Outcome { Name = ring.Name, Seconds = ring.Seconds };
            var meters = new List<TwistMeter>();
            for (var k = 0; k < n; k++)
            {
                meters.Add(new TwistMeter(bodies[k], "r", $"{Names[k]} right"));
                meters.Add(new TwistMeter(bodies[k], "l", $"{Names[k]} left"));
            }

            var frames = (int)(ring.Seconds * fps);
            var dt = 1f / fps;
            var held = new Dictionary<(int, int), bool>(); // by hand ids, smaller first
            var lastHeld = new Dictionary<int, (int Partner, float Until)>(); // per hand: last partner and when that hold ended
            var holding = new Dictionary<int, int>(); // per hand: partner held this frame
            var notesSeen = 0;
            var half = frames / 2;
            var halfFrames = 0;
            var allHands = new List<HandState>();
            string HandName(HandState h) => $"{h.Owner.Label} {(h.IsRight ? "R" : "L")}";

            for (var f = 0; f < frames; f++)
            {
                var s = f / fps;
                for (var k = 0; k < n; k++)
                {
                    var (at, yaw) = Where(ring, k, s);
                    if (ring.JoinLate >= 0 && s < ring.JoinAt + 2f && k != ring.JoinLate && n == 3)
                    {
                        // Before the third is in, the two others stand face to face where they will be, turned to each other.
                        var other = 1 - Math.Min(k, 1);
                        var (oat, _) = Where(ring, other, s);
                        var face = oat - at;
                        var share = Math.Clamp((s - ring.JoinAt) / 2f, 0f, 1f);
                        var faceYaw = MathF.Atan2(face.X, face.Z) * 180f / MathF.PI;
                        yaw = Lerp(faceYaw, yaw, share);
                    }

                    bodies[k].Place(at, yaw, 1f);
                    Arms(ring, arms, k, s);
                    if (ring.FreeAt != null)
                    {
                        foreach (var hand in members[k].Setup.Hands!)
                            hand.Enabled = s >= ring.FreeAt[2 * k + (hand.End == "j_te_r" ? 0 : 1)];
                    }

                    var emoting = ring.Emotes.Any(e => e.Body == k && s >= e.From && s < e.To);
                    members[k].Emoting = emoting;
                    members[k].EmoteName = emoting ? "short emote" : null;
                }

                // Last frame's wish of every hand, to catch a hold the engine no longer wants.
                var wantedBefore = allHands.ToDictionary(h => h.Id, h => (h.Wanted, h.Partner, h.Weight));
                world.Frame(dt);
                allHands = members.SelectMany(m => m.Hands.Where(h => h.Standard && h.Found)).ToList();
                if (Shot is { } shot && f == (int)(shot.At * fps))
                {
                    var heldNow = string.Join(", ", allHands.Where(h => h.Partner != null && h.Weight > 0.02f && h.Id < h.Partner.Id)
                        .Select(h => N($"{HandName(h)}-{HandName(h.Partner!)} {h.Weight:F2}")));
                    ArmPictures.Save(shot.File, bodies, N($"{ring.Name} at {shot.At:F1} s: {(heldNow.Length > 0 ? heldNow : "nothing held")}"));
                    Console.WriteLine($"{shot.File}: {heldNow}");
                }

                foreach (var h in allHands)
                {
                    if (!wantedBefore.TryGetValue(h.Id, out var wb) || wb.Partner is not { } was || !ReferenceEquals(wb.Wanted, was) || ReferenceEquals(h.Wanted, was) || h.Id > was.Id)
                        continue;
                    var reason = KeepWhy(world, h, was);
                    outcome.Drops[reason] = outcome.Drops.GetValueOrDefault(reason) + 1;
                    if (trace)
                        outcome.Story.Add($"{s,6:F2}s DROP {HandName(h)}-{HandName(was)} (weight was {wb.Weight:F2}): {reason}");
                }
                foreach (var m in meters)
                    m.Sample();

                // Notes of this frame, with the time.
                for (; notesSeen < world.Notes.Count; notesSeen++)
                {
                    var note = world.Notes[notesSeen];
                    if (TakeNote.IsMatch(note))
                        outcome.Takes++;
                    else if (LetNote.IsMatch(note))
                        outcome.LetGoes++;
                    if (note.Contains("would have to turn too far", StringComparison.Ordinal))
                        outcome.Wrists++;
                    if (note.Contains(" change hands", StringComparison.Ordinal))
                    {
                        outcome.Changes++;
                        if (trace)
                            outcome.Story.Add($"{s,6:F2}s {note}");
                    }
                    if (trace && (TakeNote.IsMatch(note) || LetNote.IsMatch(note)))
                        outcome.Story.Add($"{s,6:F2}s {note}");
                }

                if (trace && Environment.GetEnvironmentVariable("CIRCLE_FINE") is { } fine && fine.Split('-') is [var lo, var hi]
                    && s >= float.Parse(lo, CultureInfo.InvariantCulture) && s <= float.Parse(hi, CultureInfo.InvariantCulture) && f % 3 == 0)
                    outcome.Story.Add($"{s,6:F2}s fine " + string.Join("; ", allHands.Where(h => h.Partner != null || h.Weight > 0f).Select(h => $"{HandName(h)}: {(h.Partner == null ? "-" : HandName(h.Partner))} wanted {(h.Wanted == null ? "-" : HandName(h.Wanted))} w{h.Weight:F2} roll{h.WristRoll * 180f / MathF.PI:F0} {(h.Partner != null && world.Engine.TooFar(h, h.Partner) ? " wrists rest" : "")}")));
                if (trace && f % (int)fps == 0)
                    outcome.Story.Add($"{s,6:F2}s " + string.Join("; ", allHands.Select(h => $"{HandName(h)}: {(h.Partner == null ? "-" : HandName(h.Partner))} w{h.Weight:F2} gap{(h.Partner == null ? 0f : Vector3.Distance(h.GripWorld, h.Partner.GripWorld)) * 100f:F0} roll{h.WristRoll * 180f / MathF.PI:F0}/{h.ForearmRoll * 180f / MathF.PI:F0}{(h.MeetAsideShown != Vector3.Zero ? $" aside{h.MeetAsideShown.Length() * 100f:F0}" : string.Empty)}")));

                foreach (var h in allHands)
                {
                    if (h.Partner is not { } hp || !ReferenceEquals(hp.Partner, h) || h.Id > hp.Id)
                        continue;
                    var w = MathF.Min(h.Weight, hp.Weight);
                    if (ReferenceEquals(h.Wanted, hp) && w <= 0.02f)
                    {
                        outcome.ZombieSeconds += dt;
                        if (KeepsOff(h, hp, allHands) || KeepsOff(hp, h, allHands))
                            outcome.BlockingSeconds += dt;
                    }
                    else if (ReferenceEquals(h.Wanted, hp) && w < 0.5f)
                        outcome.WeakSeconds += dt;
                }

                // Holds this frame.
                var natural = 0;
                holding.Clear();
                foreach (var h in allHands)
                {
                    var p = h.Partner;
                    if (p == null || !ReferenceEquals(p.Partner, h) || h.Weight <= 0.5f || p.Weight <= 0.5f)
                        continue;
                    holding[h.Id] = p.Id;
                    if (h.Id > p.Id)
                        continue;

                    var i = members.IndexOf(h.Owner);
                    var j = members.IndexOf(p.Owner);

                    // Named by the bodies' places in the scene, not by which hand was made first: the same in any order.
                    var label = i <= j ? $"{HandName(h)}-{HandName(p)}" : $"{HandName(p)}-{HandName(h)}";
                    outcome.HeldBy[label] = outcome.HeldBy.GetValueOrDefault(label) + dt;
                    // The ring's own pairs: body k's right hand in the left hand of body k + 1, the neighbour on its right.
                    var neighbours = (i - j + n) % n is 1 || (j - i + n) % n is 1;
                    var ok = ((j - i + n) % n == 1 && h.IsRight && !p.IsRight) || ((i - j + n) % n == 1 && !h.IsRight && p.IsRight);
                    if (ok)
                    {
                        natural++;
                    }
                    else
                    {
                        outcome.UnnaturalPairSeconds += dt;
                        if (!neighbours)
                            outcome.AcrossPairSeconds += dt;
                        else if (h.IsRight == p.IsRight)
                            outcome.CrossedPairSeconds += dt;
                        else
                            outcome.WrongWayPairSeconds += dt;
                    }
                }

                // Swaps: a hand starts holding another within 3 s of holding a different one.
                foreach (var h in allHands)
                {
                    var now = holding.TryGetValue(h.Id, out var pid) ? pid : -1;
                    (int Partner, float Until) before = lastHeld.TryGetValue(h.Id, out var lh) ? lh : (-1, -100f);
                    if (now >= 0 && (!held.ContainsKey((h.Id, now))))
                    {
                        if (before.Partner >= 0 && before.Partner != now && s - before.Until < 3f)
                        {
                            outcome.Swaps++;
                            if (trace)
                                outcome.Story.Add($"{s,6:F2}s SWAP {HandName(h)} to {HandName(allHands.First(x => x.Id == now))} ({s - before.Until:F1} s after the last)");
                        }
                    }

                    if (now >= 0)
                        lastHeld[h.Id] = (now, s);
                }

                held.Clear();
                foreach (var (a, b) in holding)
                    held[(a, b)] = true;

                // Overlap: hands of two bodies that do not hold each other.
                var shapes = new Dictionary<HandState, HandBody>();
                foreach (var h in allHands)
                    shapes[h] = new HandBody(bodies[members.IndexOf(h.Owner)], h.IsRight ? "r" : "l");
                for (var x = 0; x < allHands.Count; x++)
                {
                    for (var y = x + 1; y < allHands.Count; y++)
                    {
                        var a = allHands[x];
                        var b = allHands[y];
                        if (ReferenceEquals(a.Owner, b.Owner))
                            continue;
                        if (holding.TryGetValue(a.Id, out var pa) && pa == b.Id)
                            continue;
                        var gap = Gap(shapes[a], shapes[b]);
                        if (gap < 0.03f)
                        {
                            var doing = ReferenceEquals(a.Partner, b) && ReferenceEquals(b.Partner, a)
                                ? (ReferenceEquals(a.Wanted, b) ? "a weak hold (under half)" : "letting go of each other")
                                : a.Partner == null && b.Partner == null ? (a.Wanted != null || b.Wanted != null ? "free, one going to another" : "both free")
                                : "one or both hold another";
                            outcome.OverlapWhy[doing] = outcome.OverlapWhy.GetValueOrDefault(doing) + dt;
                            if (doing == "both free")
                            {
                                var why2 = Regex.Replace(Why(world, a, b), @" \(.*\)", "");
                                why2 = Regex.Replace(why2, "^(Aria|Brio|Lina|Tali|Fifth) [RL] ", "a hand ");
                                outcome.OverlapFreeWhy[why2] = outcome.OverlapFreeWhy.GetValueOrDefault(why2) + dt;
                            }
                            outcome.OverlapSeconds += dt;
                            var label = $"{HandName(a)}/{HandName(b)}";
                            outcome.OverlapBy[label] = outcome.OverlapBy.GetValueOrDefault(label) + dt;

                            // CIRCLE_OVERLAP=N: every Nth such frame spelled out (with trace).
                            if (trace && OverlapEvery > 0 && f % OverlapEvery == 0)
                                outcome.Story.Add(N($"{s,6:F2}s NEAR {label} gap {gap * 100f:F1} cm ({doing}); {HandName(a)} w{a.Weight:F2} with {(a.Partner != null ? HandName(a.Partner) : "-")}, {HandName(b)} w{b.Weight:F2} with {(b.Partner != null ? HandName(b.Partner) : "-")}; aside {a.MeetAside.Length() * 100f:F1}/{b.MeetAside.Length() * 100f:F1} cm, shown {a.MeetAsideShown.Length() * 100f:F1}/{b.MeetAsideShown.Length() * 100f:F1}, clear {a.Clear.Length() * 100f:F1}/{b.Clear.Length() * 100f:F1}"));
                        }

                        if (gap < 0f)
                            outcome.IntoSeconds += dt;
                    }
                }

                if (f >= half)
                {
                    halfFrames++;
                    outcome.PairsHeld += holding.Count / 2f;
                    var ringPairs = n;
                    if (natural == ringPairs)
                        outcome.RingClosedShare += 1f;

                    // Why each natural ring pair that is not held is not.
                    for (var k = 0; k < n; k++)
                    {
                        var right = members[k].Hands.First(h => h.IsRight);
                        var left = members[(k + 1) % n].Hands.First(h => !h.IsRight);
                        if (holding.TryGetValue(right.Id, out var rp) && rp == left.Id)
                            continue;
                        var reason = Why(world, right, left);
                        var key = $"{HandName(right)}-{HandName(left)}: {reason}";
                        outcome.Refusals[key] = outcome.Refusals.GetValueOrDefault(key) + dt;
                        if (why && f % 30 == 0)
                            outcome.Story.Add($"{s,6:F2}s why not {HandName(right)}-{HandName(left)}: {reason}; past that: {Why(world, right, left, past: true)}");
                    }
                }

                if (f == frames - 1)
                {
                    outcome.PairsHeldEnd = holding.Count / 2f;
                    outcome.RingClosedAtEnd = natural == n;
                }
            }

            outcome.PairsHeld /= Math.Max(halfFrames, 1);
            outcome.RingClosedShare /= Math.Max(halfFrames, 1);
            outcome.Takes /= 2;
            outcome.LetGoes /= 2;
            var result = new TwistTests.Result { Fps = fps };
            foreach (var m in meters)
                TwistTests.Judge(result, m, fps);
            outcome.MostTravel = result.MostTravel;
            outcome.MostFar = result.MostFar;
            outcome.MostStep = result.MostStep;
            outcome.Winds = result.Winds.Count;
            if (trace)
            {
                outcome.Story.AddRange(result.Winds);
                foreach (var m in meters)
                {
                    var hand = m.Hand.Select((v, i) => (Beyond: MathF.Abs(v - m.HandAnimated[i]), i)).MaxBy(x => x.Beyond);
                    var fore = m.Forearm.Select((v, i) => (Beyond: MathF.Abs(v - m.ForearmAnimated[i]), i)).MaxBy(x => x.Beyond);
                    var handEnd = m.Hand[^1] - m.HandAnimated[^1];
                    var foreEnd = m.Forearm[^1] - m.ForearmAnimated[^1];
                    outcome.Story.Add($"roll beyond the animation, {m.Label}: hand at most {hand.Beyond:F0} (at {hand.i / fps:F1} s), forearm at most {fore.Beyond:F0} (at {fore.i / fps:F1} s); at the end hand {handEnd:F0}, forearm {foreEnd:F0}");
                    if (hand.Beyond > 250f)
                    {
                        var line = new List<string>();
                        for (var i = 0; i < m.Hand.Count; i += (int)(fps / 5f))
                            line.Add($"{i / fps:F1}:{m.Hand[i] - m.HandAnimated[i]:F0}");
                        outcome.Story.Add($"  {m.Label} hand roll beyond the animation, every 0.2 s: {string.Join(" ", line)}");
                    }
                }
            }
            return outcome;
        }
        finally
        {
            foreach (var b in bodies)
                b.Dispose();
        }
    }

    /// <summary>
    /// A hold at nothing keeps this hand from another it could hold instead: a hand of another body that holds nothing
    /// (or is itself in a hold at nothing), within 0.8 of the grab distance, that pairs and sits with it as a new hold has to.
    /// </summary>
    private static bool KeepsOff(HandState hand, HandState partner, List<HandState> all)
    {
        foreach (var other in all)
        {
            if (ReferenceEquals(other.Owner, hand.Owner) || ReferenceEquals(other, partner))
                continue;
            if (other.Partner != null && !(ReferenceEquals(other.Partner.Partner, other) && MathF.Max(other.Weight, other.Partner.Weight) <= 0.02f))
                continue;
            if (!other.Setup.Enabled || !LinkEngine.MayTake(other, HandUse.Holding) && other.Partner == null)
                continue;
            var grab = MathF.Max(hand.Setup.GrabDistance, other.Setup.GrabDistance);
            if (Vector3.Distance(hand.GripWorld, other.GripWorld) >= 0.8f * grab || !Call(PairedM, hand, other, false))
                continue;
            var meet = LinkEngine.MeetingPoint(hand, other, out _);
            if (Call(SitsM, hand, meet, false) && Call(SitsM, other, meet, false))
                return true;
        }

        return false;
    }

    private static float Lerp(float a, float b, float t)
    {
        var d = (b - a) % 360f;
        if (d > 180f) d -= 360f;
        if (d < -180f) d += 360f;
        return a + d * t;
    }

    /// <summary> The least distance between two hands' skins, fingers against fingers too: below zero where they pass into each other. </summary>
    public static float Gap(HandBody a, HandBody b)
    {
        var gap = ClaspMeter.Gap(a, b);
        foreach (var f in a.Fingers)
        {
            foreach (var g in b.Fingers)
                gap = MathF.Min(gap, Geo.SegmentSegment(f.From, f.To, g.From, g.To) - f.Radius - g.Radius);
        }

        return gap;
    }

    /// <summary>
    /// Why two hands do not hold this frame, in the order PairHands asks (as far as can be seen from outside): one holds
    /// another, a rest after wrists that would have turned too far, too far apart, the two bodies do not pair that way
    /// (Paired, natural holds only), a hand would sit across its body or behind its back, still waiting to have stayed
    /// close a moment, or else they lost to another pair or are only taking hold.
    /// </summary>
    public static string Why(World world, HandState a, HandState b, bool past = false)
    {
        string Who(HandState h) => $"{h.Owner.Label} {(h.IsRight ? "R" : "L")}";
        if (!a.Found || !b.Found)
            return "hand not found";
        if (ReferenceEquals(a.Partner, b) && ReferenceEquals(b.Partner, a))
            return "taking hold (or letting go)";
        if (!past && a.Partner != null && !ReferenceEquals(a.Partner, b))
            return $"{Who(a)} holds {Who(a.Partner)}";
        if (!past && b.Partner != null && !ReferenceEquals(b.Partner, a))
            return $"{Who(b)} holds {Who(b.Partner)}";
        if (!past && (a.Wanted != null || b.Wanted != null))
            return "one is going over to another";
        if (!a.Setup.Enabled || !b.Setup.Enabled)
            return "a hand is switched off (scene: not free yet)";
        if (LinkEngine.TakenAway(a) || LinkEngine.TakenAway(b))
            return "under a short emote";
        if (!LinkEngine.MayTake(a, HandUse.Holding) || !LinkEngine.MayTake(b, HandUse.Holding))
            return "a hand belongs to something earlier (hug, placed, act)";
        if (world.Engine.TooFar(a, b))
            return "resting after wrists turned too far";
        var gap = Vector3.Distance(a.GripWorld, b.GripWorld);
        var grab = MathF.Max(a.Setup.GrabDistance, b.Setup.GrabDistance);
        if (gap >= grab)
            return $"out of grab distance ({Bucket(gap)} cm, grab {grab * 100f:F0})";
        if (!Call(PairedM, a, b, false))
            return "bodies do not pair that way (Paired)";
        if (typeof(LinkEngine).GetField("GroupRule")?.GetValue(null) is true && !Call(NaturalSideM, a, b, false))
            return "not on each other's side (experiment)";
        var meet = LinkEngine.MeetingPoint(a, b, out _);
        if (!Call(SitsM, a, meet, false))
            return $"{Who(a)} would sit across its body or behind its back";
        if (!Call(SitsM, b, meet, false))
            return $"{Who(b)} would sit across its body or behind its back";
        if (NearF?.GetValue(world.Engine) is Dictionary<(int, int), (float Seconds, long Step, float Apart)> near && StepF?.GetValue(world.Engine) is long step)
        {
            var key = a.Id < b.Id ? (a.Id, b.Id) : (b.Id, a.Id);
            if (!near.TryGetValue(key, out var seen) || seen.Step != step)
                return "not looked at this frame";
            if (seen.Seconds < LinkEngine.TakeAfter)
                return "waiting to have stayed close 0.3 s";
        }

        if (Other(a) is { } oa && Other(b) is { } ob && CrossingOf(a, b, oa, ob) > 0.03f)
            return "would cross the other pair";
        return "lost to another pair, or waits to switch";
    }

    private static readonly MethodInfo? GrabOfM = typeof(LinkEngine).GetMethod("GrabOf", BindingFlags.NonPublic | BindingFlags.Static);

    /// <summary>
    /// Why a hold stopped being wanted this frame, by the checks PairHands makes of a hold that is on (keep figures):
    /// too far apart as the hold takes them to be, the bodies no longer pair that way (natural holds only), a hand would
    /// sit across its body or behind its back, it would cross a hold the other two arms want, wrists that turned too far.
    /// Or else it lost to another pair (weak hold under 0.3), or a hand was taken by something earlier in the order.
    /// </summary>
    public static string KeepWhy(World world, HandState a, HandState b)
    {
        string Who(HandState h) => $"{h.Owner.Label} {(h.IsRight ? "R" : "L")}";
        if (a.PledgeLeft > 0f || b.PledgeLeft > 0f)
            return "changing over to a set that holds more pairs";
        if (a.Wanted != null)
            return $"{Who(a)} goes over to {Who(a.Wanted)}";
        if (b.Wanted != null && !ReferenceEquals(b.Wanted, a))
            return $"{Who(b)} goes over to {Who(b.Wanted)}";
        if (!LinkEngine.MayTake(a, HandUse.Holding) || !LinkEngine.MayTake(b, HandUse.Holding) || !a.Setup.Enabled || !b.Setup.Enabled)
            return "a hand was taken or switched off";
        if (world.Engine.TooFar(a, b))
            return "wrists would turn too far";
        var grab = GrabOfM != null ? (float)GrabOfM.Invoke(null, [a, b])! : MathF.Max(a.Setup.GrabDistance, b.Setup.GrabDistance);
        var heldGap = a.HeldGap >= 0f && ReferenceEquals(a.Partner, b) ? a.HeldGap : Vector3.Distance(a.GripWorld, b.GripWorld);
        if (heldGap >= grab * 1.25f)
            return "apart past 1.25 grab distances";
        if (!Call(PairedM, a, b, true))
            return "bodies no longer pair that way (Paired)";
        var meet = LinkEngine.MeetingPoint(a, b, out _);
        if (!Call(SitsM, a, meet, true) || !Call(SitsM, b, meet, true))
            return "a hand would sit across its body or behind its back";
        if (CrossesM != null && (bool)CrossesM.Invoke(null, [a, b])!)
            return "crosses the hold of the other two arms";
        if (MathF.Min(a.NothingFor, b.NothingFor) >= LinkEngine.NothingAfter && a.Weight < 0.3f)
            return "showed nothing, and lost to another pair";
        if (a.Weight < 0.3f || !ReferenceEquals(a.Partner, b))
            return "weak hold (under 0.3): not kept, and not taken again (grab distance, 0.3 s wait, or another pair)";
        return "other (walk back, hug ahead)";
    }

    private static string Bucket(float metres) => $"{MathF.Floor(metres * 10f) * 10f:F0}-{MathF.Floor(metres * 10f) * 10f + 10f:F0}";

    private static string N(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary> Plays <paramref name="count"/> random rings (see <see cref="Random"/>) and sums them up, worst first. </summary>
    public static void Many(int count, bool trace)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var all = new List<Outcome>();
        foreach (var ring in Random(count))
        {
            var o = Play(ring, trace);
            all.Add(o);
        }

        float Sum(Func<Outcome, float> f) => all.Sum(f);
        var minutes = Sum(o => o.Seconds) / 60f;
        Console.WriteLine(N($"{all.Count} random rings, {minutes:F0} minutes: pairs held {all.Average(o => o.PairsHeld):F2} on average, ring closed {all.Average(o => o.RingClosedShare) * 100f:F0}% of the second halves, closed at the end in {all.Count(o => o.RingClosedAtEnd)}"));
        Console.WriteLine(N($"  holds that are not the ring's own: {Sum(o => o.UnnaturalPairSeconds):F0} pair-seconds in all ({Sum(o => o.CrossedPairSeconds):F0} same-side, {Sum(o => o.WrongWayPairSeconds):F0} the wrong way round, {Sum(o => o.AcrossPairSeconds):F0} across the ring), in {all.Count(o => o.UnnaturalPairSeconds > 1f)} of {all.Count} rings"));
        Console.WriteLine(N($"  swaps {Sum(o => o.Swaps) / minutes:F1} a minute, takes {Sum(o => o.Takes) / minutes:F1}, lets go {Sum(o => o.LetGoes) / minutes:F1}, wrist notes {Sum(o => o.Wrists)}"));
        Console.WriteLine(N($"  holds that are on but show under half: {Sum(o => o.WeakSeconds) / minutes:F1} pair-seconds a minute; on but show nothing: {Sum(o => o.ZombieSeconds) / minutes:F1}, of which keeping a hand from another well within reach: {Sum(o => o.BlockingSeconds) / minutes:F2}"));
        Console.WriteLine(N($"  hands of two bodies closer than 3 cm without holding {Sum(o => o.OverlapSeconds) / minutes:F1} pair-seconds a minute, inside each other {Sum(o => o.IntoSeconds) / minutes:F1}"));
        Console.WriteLine(N($"  wrist roll beyond the animation: furthest {all.Max(o => o.MostFar):F0}, rings with a hand past 120: {all.Count(o => o.MostFar > 120f)}, winds {Sum(o => o.Winds)}"));
        Console.WriteLine("  holds dropped: " + string.Join(", ", all.SelectMany(o => o.Drops).GroupBy(kv => kv.Key).Select(g => (g.Key, Sum: g.Sum(kv => kv.Value))).OrderByDescending(x => x.Sum).Select(x => $"{x.Key} {x.Sum}")));
        Console.WriteLine("  two free hands closer than 3 cm do not hold because: " + string.Join(", ", all.SelectMany(o => o.OverlapFreeWhy).GroupBy(kv => kv.Key).Select(g => (g.Key, Sum: g.Sum(kv => kv.Value))).OrderByDescending(x => x.Sum).Select(x => N($"{x.Key} {x.Sum / minutes:F2} s/min"))));
        Console.WriteLine("  closer than 3 cm while: " + string.Join(", ", all.SelectMany(o => o.OverlapWhy).GroupBy(kv => kv.Key).Select(g => (g.Key, Sum: g.Sum(kv => kv.Value))).OrderByDescending(x => x.Sum).Select(x => N($"{x.Key} {x.Sum / minutes:F1} s/min"))));
        foreach (var group in all.GroupBy(o => (Three: o.Name.Contains(": 3 ", StringComparison.Ordinal), Front: o.Name.Contains(" front", StringComparison.Ordinal))).OrderBy(g => g.Key.ToString()))
        {
            var m = group.Sum(o => o.Seconds) / 60f;
            Console.WriteLine(N($"  {(group.Key.Three ? "three" : "four")}, hands {(group.Key.Front ? "in front" : "hanging")} ({group.Count()} rings): held {group.Average(o => o.PairsHeld):F2}, closed {group.Average(o => o.RingClosedShare) * 100f:F0}%, not the ring's own {group.Sum(o => o.UnnaturalPairSeconds) / m:F1} pair-s/min ({group.Sum(o => o.CrossedPairSeconds) / m:F1} same-side, {group.Sum(o => o.WrongWayPairSeconds) / m:F1} wrong way, {group.Sum(o => o.AcrossPairSeconds) / m:F1} across) in {group.Count(o => o.UnnaturalPairSeconds > 1f)}, swaps {group.Sum(o => o.Swaps) / m:F1}/min, takes {group.Sum(o => o.Takes) / m:F1}/min, overlap {group.Sum(o => o.OverlapSeconds) / m:F1} pair-s/min (inside {group.Sum(o => o.IntoSeconds) / m:F1}), roll past 120 in {group.Count(o => o.MostFar > 120f)}, winds {group.Sum(o => o.Winds)}"));
        }

        foreach (var o in all.Where(o => o.Winds > 0 || o.MostFar > 300f))
            Console.WriteLine(N($"  wind: {o.Name} | far {o.MostFar:F0} travel {o.MostTravel:F0} | {string.Join(", ", o.HeldBy.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value:F0}s"))}"));

        foreach (var o in all.OrderByDescending(o => o.UnnaturalPairSeconds + o.Swaps * 5f).Take(12))
            Console.WriteLine(N($"  {o.Name} | held {o.PairsHeld:F2} | closed {o.RingClosedShare * 100f:F0}% | unnatural {o.UnnaturalPairSeconds:F1} s ({o.CrossedPairSeconds:F1} same-side) | swaps {o.PerMinute(o.Swaps):F1}/min | takes {o.PerMinute(o.Takes):F1}/min | overlap {o.OverlapSeconds:F1} s | far {o.MostFar:F0} | {string.Join(", ", o.HeldBy.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value:F0}s"))}"));
    }

    public static void Probe(string? only, bool trace, bool why)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.WriteLine("scene | held avg/end | ring closed % (2nd half), at end | not the ring's own pair-s (same-side, wrong way, across) | swaps/min | takes/min, lets go/min | wrist notes | overlap s <3cm, inside s | roll beyond anim: 1 s travel, far, frame step (deg), winds");
        var pool = only != null && only.StartsWith("random", StringComparison.Ordinal) ? Random(200) : Scenes();
        var scenes = pool.Where(r => only == null || r.Name.StartsWith(only + ":", StringComparison.Ordinal) || (!only.StartsWith("random", StringComparison.Ordinal) && r.Name.Contains(only, StringComparison.OrdinalIgnoreCase))).ToList();
        foreach (var ring in scenes)
        {
            var o = Play(ring, trace, why);
            Console.WriteLine(N($"{o.Name} | {o.PairsHeld:F2}/{o.PairsHeldEnd:F0} | {o.RingClosedShare * 100f:F0}%, {(o.RingClosedAtEnd ? "closed" : "open")} | {o.UnnaturalPairSeconds:F1} ({o.CrossedPairSeconds:F1}, {o.WrongWayPairSeconds:F1}, {o.AcrossPairSeconds:F1}) | {o.PerMinute(o.Swaps):F1} | {o.PerMinute(o.Takes):F1}, {o.PerMinute(o.LetGoes):F1} | {o.Wrists} | {o.OverlapSeconds:F1}, {o.IntoSeconds:F1} | {o.MostTravel:F0}, {o.MostFar:F0}, {o.MostStep:F1}, {o.Winds}"));
            if (scenes.Count <= 6 || trace || why)
            {
                foreach (var (k, v) in o.HeldBy.OrderByDescending(kv => kv.Value))
                    Console.WriteLine(N($"    held {k}: {v:F1} s"));
                foreach (var (k, v) in o.Refusals.OrderByDescending(kv => kv.Value).Take(8))
                    Console.WriteLine(N($"    not held, {k}: {v:F1} s"));
                Console.WriteLine(N($"    holds on but under half strength {o.WeakSeconds:F1} pair-s, on but at nothing {o.ZombieSeconds:F1} pair-s (of which {o.BlockingSeconds:F1} keeping a hand from another well within reach)"));
                foreach (var (k, v) in o.Drops.OrderByDescending(kv => kv.Value))
                    Console.WriteLine(N($"    hold dropped: {k}: {v}"));
                foreach (var (k, v) in o.OverlapWhy.OrderByDescending(kv => kv.Value))
                    Console.WriteLine(N($"    closer than 3 cm while {k}: {v:F1} s"));
                foreach (var (k, v) in o.OverlapBy.OrderByDescending(kv => kv.Value).Take(5))
                    Console.WriteLine(N($"    overlap {k}: {v:F1} s"));
                foreach (var line in o.Story.Take(400))
                    Console.WriteLine("    " + line);
            }
        }
    }
}
