using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using static Entwine.Tests.SceneKit;

namespace Entwine.Tests;

/// <summary>
/// Hugs that start, turn away, lose sight of the other for a moment, or are walked into, without anything jumping:
/// the checks for what two reviewers of the one-owner-per-hand build found. Run with "steady" for the story of each.
/// </summary>
internal static class HugSteadyTests
{
    public static bool Verbose;

    public static void Run(T t)
    {
        OneSideForTwo(t);
        foreach (var (yaw, x) in new[] { (210f, -0.02f), (186f, 0f), (195f, 0f), (174f, 0f) })
            ArmsInLater(t, yaw, x);
        FacesApart(t);

        // The field's heights first, then the same height and five to ten per cent apart either way: a turn away at
        // nearby heights took an arm out of reach and back, which bent it all at once.
        foreach (var (sa, sb) in new[] { (1f, 0.94f), (1f, 1f), (0.95f, 1.05f), (1.05f, 0.95f), (0.9f, 1.1f), (1.1f, 0.9f) })
        {
            foreach (var (degrees, seconds) in new[] { (180f, 0.25f), (-180f, 0.25f), (120f, 0.3f), (90f, 0.2f), (180f, 0.5f), (100f, 1.5f), (120f, 1.0f), (-110f, 1.2f), (95f, 0.8f) })
                TurnsAway(t, degrees, seconds, sa, sb);
        }

        Redrawn(t);
        GoneForGood(t);

        foreach (var yaw in new[] { 180f, 186f, 195f, 174f, 165f })
            WalkUpNoHold(t, yaw);
        HoldsStillForm(t);
    }

    /// <summary>
    /// Two who stand turned to each other or a little off to one side settle on one head side for the two of them,
    /// whichever comes first in the scene: worked out from each one's own view it gives the same.
    /// </summary>
    private static void OneSideForTwo(T t)
    {
        var differ = new List<string>();
        var runs = 0;
        foreach (var yaw in new[] { 150f, 160f, 170f, 175f, 180f, 185f, 190f, 200f, 210f })
        foreach (var x in new[] { -0.12f, -0.05f, -0.02f, 0f, 0.02f, 0.05f, 0.12f })
        foreach (var emiFirst in new[] { false, true })
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var two = FakeCharacter.WithSockets(new Vector3(x, 0f, 0.40f), yaw, 0.94f);
            var (world, a, b) = FieldScene(one, two, emiFirst);
            world.Run(120);
            if (a.HugPartner != b || b.HugPartner != a)
                continue;

            runs++;
            if (a.HugLeft != b.HugLeft)
                differ.Add($"turned {yaw - 180f:F0}, {x * 100f:F0} cm aside, {(emiFirst ? "Emi" : "Chocola")} first: {a.HugLeft}/{b.HugLeft}");
        }

        t.Check($"hug steady: the two settle on one head side together, also standing turned or off to one side ({runs} hugs, {differ.Count} with two sides{(differ.Count > 0 ? ": " + string.Join("; ", differ.Take(3)) : string.Empty)})",
            runs > 50 && differ.Count == 0);
    }

    /// <summary>
    /// She stands turned (and a little aside), and his arms come in 20 frames after hers because his right hand still
    /// holds a third character's hand when the hug begins. While only she leans, and once he leans too, her head goes
    /// to the same side: her face does not swing across.
    /// </summary>
    private static void ArmsInLater(T t, float yaw, float x)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(x, 0f, 3.0f), yaw, 1f);
        using var three = FakeCharacter.WithSockets(new Vector3(-0.50f, 0f, 0.0f), 0f, 1f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        var c = world.Add(three, "Three");
        a.Setup.Hugs = b.Setup.Hugs = true;
        c.Setup.Hugs = false;
        a.Setup.Hands![Right].GrabDistance = 0.6f;
        world.Run(90);
        var held = a.Hands[Right].Partner?.Owner == c;

        // She steps in front of him.
        two.Place(new Vector3(x, 0f, 0.40f), yaw, 1f);
        var hers = new Jumps(two, UpperBody);
        var his = new Jumps(one, UpperBody);
        hers.Sample();
        his.Sample();
        var firstA = -1;
        var firstB = -1;
        for (var k = 0; k < 240; k++)
        {
            world.Frame();
            hers.Sample();
            his.Sample();
            if (firstB < 0 && b.HugWeight > 0f)
                firstB = k;
            if (firstA < 0 && a.HugWeight > 0f)
                firstA = k;
        }

        var face = hers.Worst["j_f_face"];
        var head = MathF.Max(hers.Of("j_kao"), hers.Of("j_kubi"));
        var (name, most, at) = his.Max();
        if (Verbose)
        {
            Console.WriteLine($"-- arms in later, she is turned {yaw - 180f:F0} degrees, {x * 100f:F0} cm aside: held {held}; hers from frame {firstB}, his from {firstA}; sides {a.HugLeft}/{b.HugLeft}");
            Console.WriteLine($"   her worst: {hers}");
            Console.WriteLine($"   his worst: {his}");
        }

        t.Check($"hug steady: she turned {yaw - 180f:F0} degrees ({x * 100f:F0} cm aside), his arms in {firstA - firstB} frames after hers: one head side ({a.HugLeft}/{b.HugLeft}), her face moves {face.Most * 100f:F1} cm a frame at most (at {face.Frame}), head and neck {head * 100f:F1}, his worst {name} {most * 100f:F1}",
            held && firstA - firstB >= 20 && a.HugLeft == b.HugLeft && face.Most < 0.012f && head < 0.01f && most < 0.04f && a.HugWeight > 0.9f && b.HugWeight > 0.9f);
    }

    private static readonly string[] FaceNames = ["j_f_face", "j_f_hoho_l", "j_f_hoho_r", "j_f_hana"];

    private static List<Vector3> FacePoints(FakeCharacter body)
    {
        var points = new List<Vector3>();
        foreach (var name in FaceNames)
        {
            if (body.Partials[1].IndexOf(name) >= 0)
                points.Add(body.WorldNow(name, 1));
        }

        return points;
    }

    private static float ToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var s = Math.Clamp(Vector3.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-8f), 0f, 1f);
        return Vector3.Distance(p, a + ab * s);
    }

    /// <summary>
    /// The faces in a hug for heights, distances and stances the face checks do not try: short and tall bodies,
    /// standing very close or far apart, turned to each other, a little to one side. Before the two settled on one
    /// head side together, a turned stance put the faces into each other.
    /// </summary>
    private static void FacesApart(T t)
    {
        var bodies = new (string Name, Func<Vector3, float, float, FakeCharacter> A, Func<Vector3, float, float, FakeCharacter> B)[]
        {
            ("game-like", HugFaceTests.GameBody(bigChest: true), HugFaceTests.GameBody(bigChest: false)),
            ("plain", static (at, yaw, scale) => FakeCharacter.WithPlug(at, yaw, scale), static (at, yaw, scale) => FakeCharacter.WithSockets(at, yaw, scale)),
        };
        var heights = new (float A, float B)[] { (1f, 1f), (1f, 0.8f), (0.8f, 1f), (1.15f, 0.85f), (1.1f, 1.1f) };
        var distances = new[] { 0.18f, 0.22f, 0.30f, 0.40f, 0.48f };
        var stances = new (float Yaw, float Aside)[] { (0f, 0f), (25f, 0f), (-25f, 0f), (45f, 0f), (0f, 0.15f), (0f, -0.15f), (30f, 0.12f), (-30f, -0.12f), (30f, -0.12f) };
        var bad = new List<string>();
        var hugs = 0;
        foreach (var (name, makeA, makeB) in bodies)
        foreach (var (sa, sb) in heights)
        foreach (var d in distances)
        foreach (var (yaw, aside) in stances)
        {
            using var one = makeA(Vector3.Zero, 0f, sa);
            using var probe = makeB(Vector3.Zero, 180f + yaw, sb);
            var chestB = probe.WorldNow("j_sebo_b");
            var want = one.WorldNow("j_sebo_b") + new Vector3(aside, 0f, d);
            using var two = makeB(new Vector3(want.X - chestB.X, 0f, want.Z - chestB.Z), 180f + yaw, sb);
            var world = new World { HandsEnabled = true, PlainHands = true };
            var a = world.Add(one, "One");
            var b = world.Add(two, "Two");
            a.Setup.Hugs = b.Setup.Hugs = true;
            world.Run(200);
            if (a.HugPartner == null || a.HugWeight < 0.95f)
                continue;

            hugs++;
            var fa = FacePoints(one);
            var fb = FacePoints(two);
            var points = fa.SelectMany(p => fb.Select(q => Vector3.Distance(p, q))).Min();
            var faces = Vector3.Distance(one.WorldNow("j_f_face", 1), two.WorldNow("j_f_face", 1));
            var neck = MathF.Min(fb.Min(p => ToSegment(p, one.WorldNow("j_kubi"), one.WorldNow("j_kao"))), fa.Min(p => ToSegment(p, two.WorldNow("j_kubi"), two.WorldNow("j_kao"))));
            var scale = MathF.Min(sa, sb);
            if (points < 0.07f * scale || faces < 0.15f * scale || neck < 0.10f * scale)
                bad.Add($"{name} {sa:F2}/{sb:F2} at {d * 100f:F0} cm, turned {yaw:F0}, aside {aside * 100f:F0}: face points {points * 100f:F1} cm, faces {faces * 100f:F1}, face to neck {neck * 100f:F1}");
        }

        if (Verbose)
        {
            foreach (var line in bad)
                Console.WriteLine($"   face scan: {line}");
        }

        t.Check($"hug steady: the faces stay apart for short and tall bodies, close or far, standing turned or to one side ({bad.Count} of {hugs} hugs too close{(bad.Count > 0 ? ": " + bad[0] : string.Empty)})",
            hugs > 300 && bad.Count == 0);
    }

    /// <summary>
    /// Hugging; she turns away on the spot, as a player does who is about to walk off, and stays turned. The arms come
    /// away as she turns instead of staying round in full until the hug ends, and neither one's elbows or wrists ever
    /// move further in a frame than her turning body takes them (the build before swapped every hand to the other
    /// side of her back the moment she passed 90 degrees: 20 cm in one frame).
    /// </summary>
    private static void TurnsAway(T t, float degrees, float seconds, float sa, float sb)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f, sa);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, sb);
        var (world, a, b) = FieldScene(one, two);
        world.Run(240);
        var hugged = a.HugWeight > 0.99f && b.HugWeight > 0.99f;
        var his = new Jumps(one, Arms);
        var hers = new Jumps(two, Arms);
        his.Sample();
        hers.Sample();
        var from = world.Notes.Count;
        var weightAtEnd = -1f;
        var straightest = 0f;
        for (var k = 0; k < 150; k++)
        {
            var share = MathF.Min(1f, k / (seconds * 60f));
            two.Place(new Vector3(0f, 0f, 0.40f), 180f + degrees * share, sb);
            var weight = a.HugWeight;
            world.Frame();
            his.Sample();
            hers.Sample();
            straightest = MathF.Max(straightest, MathF.Max(Straight(one, "r"), Straight(one, "l")));

            // The first frame the hug is no longer wanted: how strong it still was.
            if (weightAtEnd < 0f && a.HugWanted == null)
                weightAtEnd = weight;
        }

        var (nameA, mostA, atA) = his.MaxBeyond();
        var (nameB, mostB, atB) = hers.MaxBeyond();
        var (kickName, kick, kickAt) = his.MaxKick();
        if (Verbose)
        {
            Console.WriteLine($"-- turn away {degrees:F0} degrees in {seconds:F2} s, sizes {sa:F2}/{sb:F2}: his worst {his}, kick {kickName} {kick * 100f:F2} at {kickAt}");
            Console.WriteLine($"   her worst {hers}");
            foreach (var note in world.Notes.Skip(from).Where(n => !n.Contains(" found")))
                Console.WriteLine($"   {note}");
        }

        // A turn of a full circle a second or faster moves her own hands up to 5 cm a frame; slower ones far less.
        var limit = MathF.Abs(degrees) / seconds >= 300f ? 0.065f : 0.055f;
        var hugTurnedAway = MathF.Abs(degrees) >= 95f;
        var sizes = $"sizes {sa:F2}/{sb:F2}";
        t.Check($"hug steady: hugging, she turns away {degrees:F0} degrees in {seconds:F2} s ({sizes}): no elbow or wrist moves more than {limit * 100f:F1} cm a frame beyond her turning (his {nameA} {mostA * 100f:F1} cm at {atA}, hers {nameB} {mostB * 100f:F1} cm at {atB})",
            hugged && mostA < limit && mostB < limit);

        // His body does not turn, so a kick in his arms is the arm itself snapping: an arm that went straight and
        // then bent all at once as her back came within reach again (5 cm and more). A turn that starts at full speed
        // kicks a little by itself, a slow one hardly.
        var kickLimit = MathF.Abs(degrees) / seconds >= 300f ? 0.04f : 0.025f;
        var straightLimit = MathF.Max(0.98f, Straight(one, "r", animated: true)) + 0.001f;
        t.Check($"hug steady: and his arms never lock straight or kick ({degrees:F0} degrees in {seconds:F2} s, {sizes}: at most {straightest * 100f:F1} % of the straight arm, limit {straightLimit * 100f:F1}; kick {kickName} {kick * 100f:F2} cm at {kickAt}, limit {kickLimit * 100f:F1})",
            straightest <= straightLimit && kick < kickLimit);
        if (hugTurnedAway)
        {
            t.Check($"hug steady: and the arms are already coming away when the hug ends, not round in full until then ({degrees:F0} degrees in {seconds:F2} s, {sizes}: strength {weightAtEnd:F2} as it ends)",
                weightAtEnd >= 0f && weightAtEnd < 0.75f && a.HugPartner == null && b.HugPartner == null);
        }
    }

    /// <summary> How straight an arm is: shoulder to wrist as a share of the upper arm and forearm together; as the animation has it, or as it is now. </summary>
    private static float Straight(FakeCharacter body, string side, bool animated = false)
    {
        Vector3 At(string name) => animated ? body.Rest(name).Pos : body.Now(name).Pos;
        var shoulder = At($"j_ude_a_{side}");
        var elbow = At($"j_ude_b_{side}");
        var wrist = At($"j_te_{side}");
        return Vector3.Distance(shoulder, wrist) / (Vector3.Distance(shoulder, elbow) + Vector3.Distance(elbow, wrist));
    }

    /// <summary>
    /// A hug in full; she is not drawn for a fifth of a second, as while the game redraws her. The hug waits for her,
    /// and his arms and body stay as they were: they do not drop to the animation and ease in again.
    /// </summary>
    private static void Redrawn(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
        var (world, a, b) = FieldScene(one, two);
        world.Run(240);
        var hugged = a.HugWeight > 0.99f && b.HugWeight > 0.99f;
        var his = new Jumps(one, UpperBody);
        his.Sample();
        var from = world.Notes.Count;
        var lowest = 1f;
        for (var k = 0; k < 180; k++)
        {
            if (k == 10)
                world.Away.Add(two);
            if (k == 22)
                world.Away.Remove(two);
            world.Frame();
            his.Sample();
            lowest = MathF.Min(lowest, a.HugWeight);
        }

        var (name, most, at) = his.Max();
        if (Verbose)
        {
            Console.WriteLine($"-- redrawn mid-hug: his worst {his}, his hug at least {lowest:F2}");
            foreach (var note in world.Notes.Skip(from))
                Console.WriteLine($"   {note}");
        }

        t.Check($"hug steady: she is not drawn for a fifth of a second mid-hug: his arms and body stay put ({name} {most * 100f:F1} cm a frame at most, at {at}; his hug at least {lowest:F2})",
            hugged && most < 0.03f && lowest > 0.95f);
        t.Check($"hug steady: and the hug goes on, not ending and beginning again ({Count(world, "Chocola lets go of the hug", from)} ends, {Count(world, "Chocola hugs", from)} starts)",
            Count(world, "Chocola lets go of the hug", from) == 0 && Count(world, "Chocola hugs", from) == 0 && a.HugWeight > 0.95f && b.HugWeight > 0.9f);
    }

    /// <summary> A hug in full; she goes and is not drawn again. His arms stay a moment, then come away at the hug's pace. </summary>
    private static void GoneForGood(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
        var (world, a, _) = FieldScene(one, two);
        world.Run(240);
        var his = new Jumps(one, UpperBody);
        his.Sample();
        var from = world.Notes.Count;
        world.Away.Add(two);
        for (var k = 0; k < 240; k++)
        {
            world.Frame();
            his.Sample();
        }

        var (name, most, at) = his.Max();
        var ended = world.Notes.Skip(from).FirstOrDefault(n => n.StartsWith("Chocola lets go of the hug", StringComparison.Ordinal)) ?? "no end";
        t.Check($"hug steady: she goes for good mid-hug: the hug ends ({ended}), his arms come away without a jump ({name} {most * 100f:F1} cm a frame at most, at {at}), and his body is left as the animation has it",
            ended.Contains("gone", StringComparison.Ordinal) && most < 0.04f && a.HugPartner == null && one.PoseIsUntouched(out _));
    }

    /// <summary>
    /// As in the field: she walks up to him and they hug; his right hand takes hold from 60 cm. Before, it held her
    /// hand for half a second on the way and let go again as the arms went round. Now no hold forms at all: the hug
    /// comes first.
    /// </summary>
    private static void WalkUpNoHold(T t, float yaw)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 1.2f), yaw, 0.94f);
        var (world, a, b) = FieldScene(one, two);
        var hugAt = -1;
        var holds = new List<string>();
        var most = 0f;
        var jumps = new Jumps(one, UpperBody);
        jumps.Sample();
        for (var k = 0; k < 300; k++)
        {
            var z = MathF.Max(0.40f, 1.2f - 0.45f * k / 60f);
            two.Place(new Vector3(0f, 0f, z), yaw, 0.94f);
            var before = world.Notes.Count;
            world.Frame();
            jumps.Sample();
            foreach (var note in world.Notes.Skip(before))
            {
                if (note.Contains(" takes ", StringComparison.Ordinal))
                    holds.Add($"{k}: {note}");
                if (note == "Chocola hugs Emi" && hugAt < 0)
                    hugAt = k;
            }

            most = MathF.Max(most, a.Hands.Concat(b.Hands).Max(h => h.Partner != null ? h.Weight : 0f));
        }

        if (Verbose)
        {
            Console.WriteLine($"-- walk up turned {yaw - 180f:F0}: hug at {hugAt}; {string.Join(" | ", holds)}");
        }

        t.Check($"hug steady: walking up to a hug, turned {yaw - 180f:F0} degrees (right hand takes hold from 60 cm): no hold forms on the way ({holds.Count} holds{(holds.Count > 0 ? ": " + holds[0] : string.Empty)}), the hug comes (at frame {hugAt})",
            hugAt > 0 && holds.Count == 0 && most == 0f && a.HugWeight > 0.95f && b.HugWeight > 0.95f && jumps.Max().Most < 0.04f);
    }

    /// <summary> Holding hands goes on as before between two who stand side by side, or where either has hugs off. </summary>
    private static void HoldsStillForm(T t)
    {
        // Side by side, facing the same way, both with hugs on: his left hand and her right hand.
        using (var one = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        using (var two = FakeCharacter.WithSockets(new Vector3(0.45f, 0f, 0f), 0f, 0.94f))
        {
            var (world, a, _) = FieldScene(one, two);
            foreach (var hand in a.Setup.Hands!)
                hand.Touch = false;
            a.Setup.Hands[Left].GrabDistance = 0.4f;
            world.Run(120);
            t.Check($"hug steady: side by side with hugs on for both, hands still take hold ({(a.Hands[Left].Partner != null ? "holding" : "not holding")})",
                a.Hands[Left].Partner != null && a.Hands[Left].Weight > 0.5f);
        }

        // Face to face 60 cm apart, as before a hug, but she has hugs off: the right hand takes hold.
        using (var one = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        using (var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.62f), 180f, 0.94f))
        {
            var (world, a, b) = FieldScene(one, two);
            b.Setup.Hugs = false;
            foreach (var hand in a.Setup.Hands!)
                hand.Touch = false;
            world.Run(120);
            t.Check($"hug steady: face to face close with hugs off on her side, his right hand still takes hold ({(a.Hands[Right].Partner != null ? "holding" : "not holding")})",
                a.Hands[Right].Partner != null && a.Hands[Right].Weight > 0.5f);

            // And with hugs on for both, standing so, no hold forms: a hug is about to happen.
            using var three = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var four = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.62f), 180f, 0.94f);
            var (world2, c, _) = FieldScene(three, four);
            foreach (var hand in c.Setup.Hands!)
                hand.Touch = false;
            world2.Run(120);
            t.Check($"hug steady: and with hugs on for both, standing so, it does not ({(c.Hands[Right].Partner != null ? "holding" : "not holding")})",
                c.Hands[Right].Partner == null && c.Hands.All(h => h.Weight == 0f));
        }
    }
}
