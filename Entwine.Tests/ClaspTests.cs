using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Every hold of the twist scan is watched for wrists bent past what a wrist does, and for hands that pass into each
/// other; and a few typical holds are drawn, so the clasp can be judged by eye.
/// </summary>
internal static class ClaspTests
{
    /// <summary> What one scene's held hands did, at their worst. Degrees and metres. </summary>
    internal sealed class Worst
    {
        public float Flex, Extend, Radial, Ulnar;

        /// <summary> The furthest a held wrist goes past <see cref="Limits"/>, beyond what the animation itself bends it, any way. </summary>
        public float Past;

        public float Overlap;
        public string OverlapWhere = string.Empty, PastWhere = string.Empty;
        public int Frames;

        /// <summary> The deepest overlap while both hands hold fully and their palms face each other (within <see cref="Settled"/>): the hold as it rests. </summary>
        public float Resting;
        public string RestingWhere = string.Empty;

        /// <summary> Of the frames measured for overlap, how many, and how many had the hands more than <see cref="Deep"/> into each other. </summary>
        public int Measured, DeepFrames, RestFrames, RestDeep;

        /// <summary> For each pair, by its first hand's Id: since which frame its hold has rested without a break. </summary>
        public readonly Dictionary<int, int> RestingSince = new();

        public void Add(Worst o)
        {
            (Flex, Extend, Radial, Ulnar) = (MathF.Max(Flex, o.Flex), MathF.Max(Extend, o.Extend), MathF.Max(Radial, o.Radial), MathF.Max(Ulnar, o.Ulnar));
            if (o.Past > Past)
                (Past, PastWhere) = (o.Past, o.PastWhere);
            if (o.Overlap > Overlap)
                (Overlap, OverlapWhere) = (o.Overlap, o.OverlapWhere);
            if (o.Resting > Resting)
                (Resting, RestingWhere) = (o.Resting, o.RestingWhere);
            Frames += o.Frames;
            Measured += o.Measured;
            DeepFrames += o.DeepFrames;
            RestFrames += o.RestFrames;
            RestDeep += o.RestDeep;
        }
    }

    /// <summary> Palms this far off facing each other, in degrees, or nearer, with both hands holding fully: the hold rests. </summary>
    internal const float Settled = 15f;

    /// <summary> How long a hold has to have rested (see <see cref="Rests"/>) before its overlap counts as the hold's at rest, in seconds. </summary>
    internal const float RestFor = 0.5f;

    /// <summary> Hands further into each other than this, in metres, count as deep. </summary>
    internal const float Deep = 0.005f;

    /// <summary> What a wrist does, in degrees, for the checks: flexion, extension, toward the thumb, toward the little finger. </summary>
    internal static readonly (float Flex, float Extend, float Radial, float Ulnar) Limits = (55f, 50f, 20f, 30f);

    /// <summary> How far past <see cref="Limits"/> a wrist is, beyond the animation's own bend that way. </summary>
    internal static float PastLimits((float Flex, float Side) shown, (float Flex, float Side) animated)
    {
        static float Over(float v, float animatedV, float limit) => v > 0f ? MathF.Max(0f, v - MathF.Max(limit, animatedV)) : 0f;
        return MathF.Max(
            MathF.Max(Over(shown.Flex, animated.Flex, Limits.Flex), Over(-shown.Flex, -animated.Flex, Limits.Extend)),
            MathF.Max(Over(shown.Side, animated.Side, Limits.Radial), Over(-shown.Side, -animated.Side, Limits.Ulnar)));
    }

    /// <summary> The held pairs of a twist-scan stage this frame: each of the first body's holding hands with its partner, the body and side of each. </summary>
    internal static IEnumerable<(FakeCharacter BodyA, string SideA, FakeCharacter BodyB, string SideB, HandState A, HandState B)> Pairs(TwistTests.Stage stage, float least = 0.5f)
    {
        foreach (var hand in stage.A.Hands)
        {
            if (hand.Partner is not { } partner || !hand.Holding || hand.Weight < least)
                continue;

            var bodyB = ReferenceEquals(partner.Owner, stage.B) ? stage.Two : stage.One;
            yield return (stage.One, hand.Setup.End[^1..], bodyB, partner.Setup.End[^1..], hand, partner);
        }
    }

    /// <summary>
    /// Whether a hold rests this frame: both hands hold fully, and each palm faces the way the hold has it (the
    /// arrangement, HandState.Contact) to within <see cref="Settled"/>, not still turning over to another or trailing an
    /// arm that swings faster than a wrist turns.
    /// </summary>
    internal static bool Rests(HandState a, HandState b, HandBody ha, HandBody hb)
    {
        if (a.Weight < 0.99f || b.Weight < 0.99f)
            return false;

        var lead = a.Id < b.Id ? a : b;
        var contact = ReferenceEquals(lead, a) ? lead.Contact : -lead.Contact;
        return contact != Vector3.Zero && DeformMath.AngleDegrees(ha.PalmNormal, contact) <= Settled && DeformMath.AngleDegrees(hb.PalmNormal, -contact) <= Settled;
    }

    /// <summary> <see cref="Rests"/> without building the hands' shapes. </summary>
    private static bool RestsByBones(HandState a, HandState b, FakeCharacter bodyA, string sideA, FakeCharacter bodyB, string sideB)
    {
        if (a.Weight < 0.99f || b.Weight < 0.99f)
            return false;

        var lead = a.Id < b.Id ? a : b;
        var contact = ReferenceEquals(lead, a) ? lead.Contact : -lead.Contact;
        return contact != Vector3.Zero && DeformMath.AngleDegrees(HandLookTests.Palm(bodyA, sideA), contact) <= Settled && DeformMath.AngleDegrees(HandLookTests.Palm(bodyB, sideB), -contact) <= Settled;
    }

    /// <summary> Measures one frame of a stage into a scene's worst. Overlap only every <paramref name="overlapEvery"/> frames: it costs. </summary>
    /// <param name="restOnly"> Measure the overlap only where the hold rests, as the scan's checks need, not at every <paramref name="overlapEvery"/>-th frame. </param>
    internal static void Measure(TwistTests.Stage stage, int frame, Worst into, int overlapEvery = 1, float least = 0.9f, float fps = 60f, bool restOnly = false)
    {
        var pairs = Pairs(stage, least).ToList();
        foreach (var id in into.RestingSince.Keys.ToList())
        {
            if (!pairs.Any(p => p.A.Id == id))
                into.RestingSince.Remove(id);
        }

        foreach (var (bodyA, sideA, bodyB, sideB, a, b) in pairs)
        {
            into.Frames++;
            foreach (var (body, side, label) in new[] { (bodyA, sideA, "first"), (bodyB, sideB, "second") })
            {
                var shown = ClaspMeter.Wrist(body, side);
                var animated = ClaspMeter.Wrist(body, side, animated: true);
                into.Flex = MathF.Max(into.Flex, shown.Flex);
                into.Extend = MathF.Max(into.Extend, -shown.Flex);
                into.Radial = MathF.Max(into.Radial, shown.Side);
                into.Ulnar = MathF.Max(into.Ulnar, -shown.Side);
                var past = PastLimits(shown, animated);
                if (past > into.Past)
                    (into.Past, into.PastWhere) = (past, string.Create(CultureInfo.InvariantCulture, $"{label} body's {side} wrist at frame {frame}: flex {shown.Flex:F0} side {shown.Side:F0} (animation {animated.Flex:F0}/{animated.Side:F0})"));
            }

            if (restOnly && frame % overlapEvery == 0 && !RestsByBones(a, b, bodyA, sideA, bodyB, sideB))
                into.RestingSince.Remove(a.Id);
            else if (frame % overlapEvery == 0)
            {
                var (ha, hb) = (new HandBody(bodyA, sideA), new HandBody(bodyB, sideB));
                var (depth, where) = ClaspMeter.Overlap(ha, hb);
                into.Measured++;
                into.DeepFrames += depth > Deep ? 1 : 0;
                if (depth > into.Overlap)
                    (into.Overlap, into.OverlapWhere) = (depth, string.Create(CultureInfo.InvariantCulture, $"{where} at frame {frame}"));
                var rests = Rests(a, b, ha, hb);
                if (!rests)
                    into.RestingSince.Remove(a.Id);
                else if (!into.RestingSince.ContainsKey(a.Id))
                    into.RestingSince[a.Id] = frame;
                var resting = rests && frame - into.RestingSince[a.Id] >= RestFor * fps;
                into.RestFrames += resting ? 1 : 0;
                into.RestDeep += resting && depth > Deep ? 1 : 0;
                if (resting && depth > into.Resting)
                    (into.Resting, into.RestingWhere) = (depth, string.Create(CultureInfo.InvariantCulture, $"{where} at frame {frame}"));
            }
        }
    }

    /// <summary> Plays one scene of the twist scan and measures every frame the hands hold firmly. </summary>
    internal static Worst Play(TwistTests.Scene scene, float fps = 60f, int overlapEvery = 1)
    {
        var worst = new Worst();
        TwistTests.Play(scene, fps, (stage, k, _) => Measure(stage, k, worst, overlapEvery, fps: fps));
        return worst;
    }

    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    public static bool Debug;

    /// <summary> In the twist scan, how far the hands pass into each other is measured every this many frames: it costs. </summary>
    internal const int ScanOverlapEvery = 6;

    /// <summary>
    /// How often hands that rest together (see <see cref="Rests"/>) still pass more than <see cref="Deep"/> into each
    /// other in each kind of scene of the scan, at the most, as a share of the resting frames measured: open. Where the
    /// arms keep moving, a finger of one hand can close across the other's that is closing too; two left hands' thumbs
    /// start where they cross. Fingers that have closed also stay put for small moves of the other hand, a little
    /// inside it if so: steady fingers come before never touching. Since the fingers take one grip, each settled per
    /// hold, a finger the other hand sways into opens only after a moment: about a centimetre in at the deepest while
    /// the arms move, in return for fingers that never tangle. Not to get worse.
    /// </summary>
    internal static readonly (string Kind, float Share)[] DeepOpen =
    [
        ("hold", 0.05f),
        ("idle", 0.12f),
        ("emotes of", 0.02f),
        ("walking round", 0.30f),
        ("walking side by side", 0.23f),
        ("eating", 0.30f),
        ("waving", 0.10f),
        ("dancing", 0.30f),
        ("stretching", 0.32f),
        ("the animation rolls the hand", 0.32f),
        ("arms sweeping", 0.56f),
        ("stepping across in front", 0.30f),
        // A held elbow now bends the way an elbow bends, so the forearm comes in at another angle: 5 of 148 frames,
        // one more than with the steady fingers alone (10 mm at the deepest).
        ("half a hold", 0.04f),
    ];

    /// <summary> The scan's checks for one kind of scene: no held wrist bent past what a wrist does, beyond the animation's own bend; and the overlap at rest no more often deep than <see cref="DeepOpen"/> allows. </summary>
    internal static void ScanChecks(T t, string kind, Worst w)
    {
        t.Check(N($"clasp scan, \"{kind}\": no held wrist bends past {Limits.Flex:F0} degrees toward the palm, {Limits.Extend:F0} back, {Limits.Radial:F0} toward the thumb or {Limits.Ulnar:F0} toward the little finger, beyond the animation's own (worst {w.Flex:F0}, {w.Extend:F0}, {w.Radial:F0}, {w.Ulnar:F0}; {w.Past:F1} past{(w.Past > 0f ? ": " + w.PastWhere : string.Empty)})"),
            w.Past < 0.5f);
        var share = w.RestDeep / (float)Math.Max(w.RestFrames, 1);
        var open = DeepOpen.FirstOrDefault(o => o.Kind == kind);
        var allowed = open.Kind != null ? open.Share : 0.01f;
        t.Check(N($"clasp scan, \"{kind}\": hands at rest pass more than {Deep * 1000f:F0} mm into each other in {share:P1} of {w.RestFrames} frames (at most {allowed:P1}{(open.Kind != null ? ", still open" : string.Empty)}; {w.Resting * 1000f:F1} mm at the deepest, {w.RestingWhere})"),
            share <= allowed);
    }

    /// <summary> With "trace": every few frames of the scenes picked, how the held pairs sit. </summary>
    public static bool Trace;

    private static void TraceScene(TwistTests.Scene scene)
    {
        Console.WriteLine($"== {scene.Name}");
        TwistTests.Play(scene, 60f, (stage, k, _) =>
        {
            if (k % 6 != 0)
                return;
            foreach (var (bodyA, sideA, bodyB, sideB, a, b) in Pairs(stage, 0.05f))
            {
                var ha = new HandBody(bodyA, sideA);
                var hb = new HandBody(bodyB, sideB);
                var (depth, where) = ClaspMeter.Overlap(ha, hb);
                var wa = ClaspMeter.Wrist(bodyA, sideA);
                var wb = ClaspMeter.Wrist(bodyB, sideB);
                var facing = DeformMath.AngleDegrees(ha.PalmNormal, -hb.PalmNormal);
                var lead = a.Id < b.Id ? a : b;
                var contact = a.Id < b.Id ? lead.Contact : -lead.Contact;
                Console.WriteLine(N($"   {k,5} {sideA}{sideB} w {a.Weight:F2}/{b.Weight:F2} palms {facing,5:F0} off facing, A palm off contact {DeformMath.AngleDegrees(ha.PalmNormal, contact),4:F0}; overlap {depth * 1000f,5:F1} {where,-14} wrists {wa.Flex,4:F0}/{wa.Side,4:F0} {wb.Flex,4:F0}/{wb.Side,4:F0}; roll {a.WristRoll * 57.3f,5:F0}/{b.WristRoll * 57.3f,5:F0} forearm {a.ForearmRoll * 57.3f,5:F0}/{b.ForearmRoll * 57.3f,5:F0} short {a.Shortfall * 1000f:F0}/{b.Shortfall * 1000f:F0}"));
            }
        });
    }

    /// <summary> "clasp" on the command line: every hold of the twist scan, the worst wrists and overlap by kind of scene, and the worst scenes. </summary>
    public static void Probe(string? only)
    {
        if (Trace)
        {
            foreach (var scene in TwistTests.Scenes().Where(s => s.Kind == TwistTests.Kind.Hold && only != null && s.Name.Contains(only, StringComparison.OrdinalIgnoreCase)))
                TraceScene(scene);
            return;
        }

        var scenes = TwistTests.Scenes().Where(s => s.Kind == TwistTests.Kind.Hold && (only == null || s.Name.Contains(only, StringComparison.OrdinalIgnoreCase))).ToList();
        var all = new List<(string Name, Worst W)>();
        Console.WriteLine($"{"kind",-28} {"scenes",6} {"flex",6} {"ext",6} {"rad",6} {"uln",6} {"past",6} {"resting mm",10} {"rest deep %",11} {"any mm",7} {"deep %",7}");
        foreach (var kind in TwistTests.Kinds)
        {
            var total = new Worst();
            var count = 0;
            foreach (var scene in scenes.Where(s => s.Name.StartsWith(kind, StringComparison.Ordinal)))
            {
                var w = Play(scene, 60f, 2);
                all.Add((scene.Name, w));
                total.Add(w);
                count++;
            }

            if (count > 0)
                Console.WriteLine(N($"{kind.TrimEnd(',', ' '),-28} {count,6} {total.Flex,6:F0} {total.Extend,6:F0} {total.Radial,6:F0} {total.Ulnar,6:F0} {total.Past,6:F0} {total.Resting * 1000f,10:F1} {100f * total.RestDeep / Math.Max(total.RestFrames, 1),11:F2} {total.Overlap * 1000f,7:F1} {100f * total.DeepFrames / Math.Max(total.Measured, 1),7:F1}"));
        }

        Console.WriteLine();
        Console.WriteLine("worst wrists:");
        foreach (var (name, w) in all.OrderByDescending(x => x.W.Past).Take(12))
            Console.WriteLine(N($"  {w.Past,5:F0} past  {name}: {w.PastWhere}"));
        Console.WriteLine("worst overlap at rest:");
        foreach (var (name, w) in all.OrderByDescending(x => x.W.Resting).Take(only != null ? 1000 : 12))
            Console.WriteLine(N($"  {w.Resting * 1000f,5:F1} mm, {100f * w.RestDeep / Math.Max(w.RestFrames, 1),5:F1} % of {w.RestFrames} resting frames deep  {name}: {w.RestingWhere}"));
    }

    // ---- pictures ----

    /// <summary> The holds drawn: a scene of the twist scan, the moment, and a file name. </summary>
    /// <remarks> Two idle scenes share each name: side by side first, face to face second (<c>Nth</c> 1). </remarks>
    internal static readonly (string Scene, int Nth, float At, string File)[] Pictures =
    [
        ("idle, both in both, heights 1.00 and 1.00", 0, 4f, "face-to-face-both"),
        ("idle, r in l, heights 1.00 and 1.00", 1, 4f, "face-to-face-one"),
        ("idle, r in l, heights 1.10 and 0.85", 1, 4f, "face-to-face-heights"),
        ("idle, r in l, heights 1.00 and 1.00", 0, 4f, "side-by-side"),
        ("hold, standing side by side, the wanted look; steps away and back", 0, 2.9f, "side-by-side-still"),
        ("walking side by side, r in l, 1.5 out of step", 0, 5.3f, "walking-side-by-side"),
        ("hold, seated, the standing one in front of her; steps away and back", 0, 2.9f, "seated-in-front"),
        ("hold, seated beside her, arm hanging; steps away and back", 0, 2.9f, "seated-beside"),
        ("eating, both, r in l at -17, 47", 0, 7.12f, "moving-eating"),
        ("arms sweeping, r in l at -17, 47", 0, 16.07f, "moving-arms-sweeping"),
    ];

    /// <summary> "hands [folder] [word]" on the command line: draws <see cref="Pictures"/> into the folder, each file named hands-NAME-WORD.png. </summary>
    public static void Draw(string folder, string word)
    {
        var scenes = TwistTests.Scenes();
        foreach (var (name, nth, at, file) in Pictures)
        {
            var scene = scenes.Where(s => s.Name == name).Skip(nth).FirstOrDefault();
            if (scene == null)
            {
                Console.WriteLine($"no scene \"{name}\"");
                continue;
            }

            using var stage = TwistTests.Build(scene, 60f);
            var frames = (int)(at * 60f);
            for (var k = 0; k < frames; k++)
            {
                scene.Move(stage, k / 60f);
                stage.World.Frame(1f / 60f);
            }

            var pair = 0;
            foreach (var (bodyA, sideA, bodyB, sideB, a, b) in Pairs(stage, 0.1f).ToList())
            {
                var hands = new List<HandBody> { new(bodyA, sideA), new(bodyB, sideB) };
                var wa = ClaspMeter.Wrist(bodyA, sideA);
                var wb = ClaspMeter.Wrist(bodyB, sideB);
                var list = new List<string>();
                var (depth, where) = ClaspMeter.Overlap(hands[0], hands[1], list);
                var caption = N($"{file} {word}: overlap {depth * 1000f:F1} mm, wrists {wa.Flex:F0}/{wa.Side:F0} and {wb.Flex:F0}/{wb.Side:F0} deg");
                var path = Path.Combine(folder, $"hands-{file}{(pair > 0 ? "-" + (pair + 1) : string.Empty)}-{word}.png");
                HandPicture.Save(path, hands, caption);
                Console.WriteLine(N($"{path}: held {a.Weight:F2}, overlap {depth * 1000f:F1} mm ({where}), wrists flex/side {wa.Flex:F0}/{wa.Side:F0} and {wb.Flex:F0}/{wb.Side:F0}"));
                if (list.Count > 0)
                    Console.WriteLine("      " + string.Join(", ", list));
                if (Debug)
                {
                    foreach (var (h, o, hs, os) in new[] { (hands[0], hands[1], a, b), (hands[1], hands[0], b, a) })
                    {
                        var t0 = h.Fingers.First(f => f.Name == "oya0");
                        var t1 = h.Fingers.First(f => f.Name == "oya1");
                        Console.WriteLine(N($"      thumb a {o.HandDistance(t0.From) * 1000f:F1} b {o.HandDistance(t0.To) * 1000f:F1} tip {o.HandDistance(t1.To) * 1000f:F1} mm from the other (centres); palms apart {Vector3.Dot(o.Wrist - h.Wrist, h.PalmNormal) * 1000f:F1}; thenar {hs.Thenar * 1000f:F1}; wrap {string.Join(" ", hs.ClaspWrap.Select(x => (x * 57.3f).ToString("F0")))} found {string.Join(" ", hs.ClaspFound.Select(x => (x * 57.3f).ToString("F0")))} clasp {hs.Clasp:F2}"));
                    }
                }
                pair++;
            }

            if (pair == 0)
                Console.WriteLine($"{file}: nothing held at {at:F1} s");
        }
    }
}

/// <summary>
/// The checks that stay: held wrists within what a wrist does all through the twist scan, hands that rest together
/// not passing into each other, fingers on the other hand, and fingers that do not flicker while a hold sways.
/// </summary>
internal static class ClaspChecks
{
    private const float Degrees = 180f / MathF.PI;

    /// <summary> How far two hands that hold still may pass into each other, in metres: the skins of made-up bones are rounded guesses. </summary>
    public const float Still = 0.002f;

    /// <summary> How far settled held hands may pass into each other, at the most, in metres: a finger of the grip resting a little in the other hand. </summary>
    public const float RestsIn = 0.005f;

    /// <summary>
    /// Holds that still pass into each other further than <see cref="Still"/> as they rest, open, and the most they may:
    /// two left hands, whose thumbs' bases sit on the same side and cross where they start, which no turn of a thumb
    /// gets out of.
    /// </summary>
    public static readonly (string Scene, float Depth)[] StillOpen =
    [
        ("seated, left hand in left hand", 0.0105f),
    ];

    /// <summary> How close to the other hand's skin a finger's pad has to come to count as resting on it, in metres. </summary>
    private const float On = 0.002f;

    /// <summary> How many of a hand's four fingers rest on the other hand: some piece of it within <see cref="On"/> of the other's skin. </summary>
    public static int FingersOn(FakeCharacter body, string side, FakeCharacter other, string otherSide)
    {
        var hand = new HandBody(body, side);
        var them = new HandBody(other, otherSide);
        var count = 0;
        foreach (var stem in new[] { "hito", "naka", "kusu", "ko" })
        {
            var gap = float.MaxValue;
            foreach (var f in hand.Fingers)
            {
                if (!f.Name.StartsWith(stem, StringComparison.Ordinal))
                    continue;
                gap = MathF.Min(gap, Geo.SegmentQuad(f.From, f.To, them.Palm) - f.Radius - them.PalmRadius);
                foreach (var g in them.Fingers)
                    gap = MathF.Min(gap, Geo.SegmentSegment(f.From, f.To, g.From, g.To) - f.Radius - g.Radius);
            }

            count += gap < On ? 1 : 0;
        }

        return count;
    }

    public static void Run(T t)
    {
        WristMaths(t);
        StillHolds(t);
        NoFlicker(t);
    }

    /// <summary> <see cref="HandShape.KeepWrist"/> on its own: any turn ends up within the limits, one within them stays, and nearby turns stay nearby. </summary>
    private static void WristMaths(T t)
    {
        var rng = new Random(41);
        Vector3 Any() => Vector3.Normalize(new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f));
        var along = -Vector3.UnitY;
        var (fingers, palm) = (-Vector3.UnitY, Vector3.UnitX);
        var radial = Vector3.Cross(fingers, palm);
        var limits = HandShape.WristLimits.Held;
        float worstPast = 0f, worstMoved = 0f, worstRoll = 0f, worstJump = 0f;
        for (var k = 0; k < 2000; k++)
        {
            // A hold never asks for a hand folded right back along its forearm, nor bent far over sideways, where which
            // way it bends stops meaning anything: only as far as the animation itself bends it.
            var turn = Quaternion.CreateFromAxisAngle(Any(), (float)rng.NextDouble() * 2.2f);
            var (askFlex, askSide) = HandShape.WristAngles(turn, along, fingers, palm, radial);
            if (MathF.Abs(askFlex) > 120f || MathF.Abs(askSide) > 60f)
                continue;
            var kept = HandShape.KeepWrist(turn, along, fingers, palm, radial, limits);
            var (flex, side) = HandShape.WristAngles(kept, along, fingers, palm, radial);
            worstPast = MathF.Max(worstPast, MathF.Max(MathF.Max(flex - limits.Flex, -flex - limits.Extend), MathF.Max(side - limits.Radial, -side - limits.Ulnar)));
            var (f0, s0) = HandShape.WristAngles(turn, along, fingers, palm, radial);
            if (f0 <= limits.Flex && -f0 <= limits.Extend && s0 <= limits.Radial && -s0 <= limits.Ulnar)
                worstMoved = MathF.Max(worstMoved, Apart(turn, kept));

            // The palm keeps its way round the forearm: the turn added is at a right angle to it.
            var added = Quaternion.Normalize(kept * Quaternion.Conjugate(turn));
            worstRoll = MathF.Max(worstRoll, MathF.Abs(TwistMeter.About(added, along)));

            // A turn a little different is kept a little different.
            var near = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Any(), 0.5f / Degrees) * turn);
            var keptNear = HandShape.KeepWrist(near, along, fingers, palm, radial, limits);
            worstJump = MathF.Max(worstJump, Apart(kept, keptNear));
        }

        t.Check(N($"wrist: kept within what a wrist bends, whatever the hold asks ({worstPast:F3} degrees past at the most)"), worstPast < 0.1f);
        t.Check(N($"wrist: a bend within that is left as it is ({worstMoved:F4} degrees moved)"), worstMoved < 0.01f);
        t.Check(N($"wrist: keeping it does not turn the hand round the forearm ({worstRoll:F2} degrees)"), worstRoll < 0.5f);
        t.Check(N($"wrist: half a degree more asked is at most about that much more shown ({worstJump:F2} degrees)"), worstJump < 1.5f);

        // Sideways, toward the thumb not as far as toward the little finger, for either hand.
        var down = -Vector3.UnitY;
        foreach (var (sign, hand) in new[] { (1f, "a left hand"), (-1f, "a right hand") })
        {
            float Bent(float wanted) => HandShape.Signed(down, Vector3.Transform(down, HandShape.HeldTurn(Vector3.UnitZ, down, Vector3.UnitZ, Vector3.Transform(down, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, wanted / Degrees)), Vector3.Zero, sign)), Vector3.UnitZ) * Degrees;
            t.Check(N($"wrist: {hand} bends {HandShape.RadialMost:F0} degrees toward the thumb and {HandShape.UlnarMost:F0} toward the little finger at the most ({Bent(60f * sign):F1} and {Bent(-60f * sign):F1})"),
                MathF.Abs(Bent(60f * sign) - sign * HandShape.RadialMost) < 0.05f && MathF.Abs(Bent(-60f * sign) + sign * HandShape.UlnarMost) < 0.05f);
        }
    }

    /// <summary> How far apart two turns are, in degrees, without the loss of precision of an arc cosine near nothing. </summary>
    private static float Apart(Quaternion a, Quaternion b)
    {
        var d = Quaternion.Normalize(a * Quaternion.Conjugate(b));
        return 2f * MathF.Asin(MathF.Min(1f, new Vector3(d.X, d.Y, d.Z).Length())) * Degrees;
    }

    /// <summary> Each picture's hold and the face-to-face ones, settled: the hands do not pass into each other and fingers rest on the other hand. </summary>
    private static void StillHolds(T t)
    {
        var scenes = TwistTests.Scenes();
        foreach (var (name, nth, at, file) in ClaspTests.Pictures)
        {
            if (!file.StartsWith("face", StringComparison.Ordinal) && !file.StartsWith("side", StringComparison.Ordinal) && !file.StartsWith("seated", StringComparison.Ordinal))
                continue;

            var scene = scenes.Where(s => s.Name == name).Skip(nth).First();
            using var stage = TwistTests.Build(scene, 60f);
            for (var k = 0; k < (int)(at * 60f); k++)
            {
                scene.Move(stage, k / 60f);
                stage.World.Frame(1f / 60f);
            }

            foreach (var (bodyA, sideA, bodyB, sideB, a, b) in ClaspTests.Pairs(stage, 0.5f).ToList())
            {
                var (depth, where) = ClaspMeter.Overlap(new HandBody(bodyA, sideA), new HandBody(bodyB, sideB));
                var on = (FingersOn(bodyA, sideA, bodyB, sideB), FingersOn(bodyB, sideB, bodyA, sideA));
                // A much bigger hand's fingers may close round past a small one without touching it; between them the two
                // still hold with two fingers or more. (Three before held fingers kept to where they closed: one that
                // opened as the other hand swayed into it stays that far open, a little off the skin, instead of
                // closing and opening with every sway.)
                // Each finger closes in the one grip as far as it goes before it comes onto the other hand: a finger of
                // one of the two rests on the other.
                t.Check(N($"clasp, {file} ({sideA} in {sideB}): the hands do not pass into each other ({depth * 1000f:F1} mm at the deepest, {where}), and a finger rests on the other hand ({on.Item1} and {on.Item2} of four)"),
                    a.Weight == 1f && depth < RestsIn && on.Item1 + on.Item2 >= 1);
            }
        }
    }

    /// <summary> A hold swaying with an idle: no finger joint of either hand goes one way and straight back, frame by frame. </summary>
    private static void NoFlicker(T t)
    {
        using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true };
        world.Add(one, "One");
        world.Add(two, "Two");
        world.Run(120);
        var bones = new List<(FakeCharacter Body, string Name, string Hand)>();
        foreach (var (body, side) in new[] { (one, "r"), (two, "l") })
        {
            foreach (var stem in HandBody.Stems)
            {
                foreach (var joint in new[] { $"j_{stem}_a_{side}", $"j_{stem}_b_{side}" })
                    bones.Add((body, joint, $"j_te_{side}"));
            }
        }

        var arm = new ArmMover(one, "r");
        var last = new Quaternion[bones.Count];
        var lastStep = new float[bones.Count];
        var lastAxis = new Vector3[bones.Count];
        var (flickers, steady, worst) = (0, 0, 0f);
        for (var k = 0; k < 600; k++)
        {
            two.Place(new Vector3(-0.60f + 0.015f * MathF.Sin(k * 0.13f), 0.004f * MathF.Sin(k * 0.09f), 0.012f * MathF.Sin(k * 0.07f)), 4f * MathF.Sin(k * 0.05f), 1f);
            arm.Pose(3f * MathF.Sin(k * 0.021f), 2f, 6f + 4f * MathF.Sin(k * 0.018f), 5f * MathF.Sin(k * 0.012f), 3f * MathF.Sin(k * 0.03f));
            world.Frame();
            for (var i = 0; i < bones.Count; i++)
            {
                // The finger joint against its hand, so the arm's own swaying does not count.
                var (body, name, hand) = bones[i];
                var now = Quaternion.Normalize(Quaternion.Conjugate(body.Now(hand).Rot) * body.Now(name).Rot);
                if (k > 0)
                {
                    var turn = Quaternion.Normalize(now * Quaternion.Conjugate(last[i]));
                    var step = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(turn.W))) * Degrees;
                    var axis = new Vector3(turn.X, turn.Y, turn.Z) * MathF.Sign(turn.W);
                    worst = MathF.Max(worst, step);
                    if (step > 1f && lastStep[i] > 1f && Vector3.Dot(axis, lastAxis[i]) < 0f)
                        flickers++;
                    steady += step < 1f ? 1 : 0;
                    (lastStep[i], lastAxis[i]) = (step, axis);
                }

                last[i] = now;
            }
        }

        t.Check(N($"clasp: a hold swaying with an idle, no finger joint turns one way and straight back ({flickers} times; {worst:F2} degrees a frame at most against its hand)"), flickers == 0 && worst < 6f);
    }

    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}
