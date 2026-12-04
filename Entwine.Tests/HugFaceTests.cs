using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Where the two faces go in a hug: beside each other, cheek by cheek or by the ear, never into each other; while
/// the chests still meet. Measured on the plain made-up bodies and on bodies laid out more like the game's own
/// (a spine of three bones with the neck and arms on the top one, a face with a nose, a large or a small chest).
/// </summary>
internal static unsafe class HugFaceTests
{
    /// <summary> One measured hug. Lengths in world metres, angles in degrees. </summary>
    internal readonly record struct Shot(
        bool Hugging, float FaceFace, float FacePoints, float HeadHead, float FaceAside, float FaceNeck, float FaceChest,
        float ChestBones, float ChestSkin, float LeanA, float LeanB, float SideA, float SideB, float TurnA, float TurnB);

    private static readonly string[] FacePointNames = ["j_f_face", "j_f_hoho_l", "j_f_hoho_r", "j_f_hana"];

    public static void Run(T t)
    {
        // Every pair of bodies at every usual hug distance: the faces stay clear of each other and of the other's
        // neck, and bodies that stand apart still lean in.
        foreach (var (name, make) in Bodies())
        {
            foreach (var (scaleA, scaleB) in Heights)
            {
                var shots = Distances.Select(d => (Distance: d, Shot: Measure(make, scaleA, scaleB, d))).Where(x => x.Shot.Hugging).ToList();
                var label = $"hug faces, {name}, heights {scaleA:F2} and {scaleB:F2}";
                var worst = shots.MinBy(x => MathF.Min(x.Shot.FacePoints - 0.07f, MathF.Min(x.Shot.FaceFace - 0.15f, x.Shot.FaceNeck - 0.10f)));
                t.Check($"{label}: the faces stay apart at every distance (closest at {worst.Distance * 100f:F0} cm: face points {worst.Shot.FacePoints * 100f:F1} cm, faces {worst.Shot.FaceFace * 100f:F1} cm, face to neck {worst.Shot.FaceNeck * 100f:F1} cm)",
                    shots.Count == Distances.Length && shots.All(x => x.Shot.FacePoints > 0.07f && x.Shot.FaceFace > 0.15f && x.Shot.FaceNeck > 0.10f));
                var apart = shots.Where(x => x.Distance >= 0.38f).ToList();
                var least = apart.Min(x => MathF.Min(x.Shot.LeanA, x.Shot.LeanB));
                t.Check($"{label}: standing apart, the bodies still lean in (at least {least:F1} degrees)", least > 10f);
            }
        }

        // Standing a little to one side: the heads pass on that side, and as well as in the middle.
        foreach (var aside in new[] { -0.10f, 0.10f })
        {
            var shot = Measure(Bodies().Last().Make, 1f, 1f, 0.38f, aside);
            t.Check($"hug faces: standing {MathF.Abs(aside) * 100f:F0} cm to the {(aside < 0f ? "right" : "left")}, the faces pass on that side (closest face points {shot.FacePoints * 100f:F1} cm, turned {shot.TurnA:F0} degrees)",
                shot.FacePoints > 0.15f && (aside < 0f ? shot.TurnA < -20f : shot.TurnA > 20f));
        }

        // Standing close, as players do: the chests touch, or nearly, and the faces are apart.
        var close = Measure(GameBody(bigChest: true), 1f, 1f, 0.32f, GameBody(bigChest: false));
        t.Check($"hug faces: standing close, the chests meet (skin gap {close.ChestSkin * 100f:F1} cm) and the faces are apart (closest {close.FacePoints * 100f:F1} cm)",
            close.ChestSkin < 0.04f && close.FacePoints > 0.07f);

        // Nothing jumps: the head goes aside as smoothly as the hug comes in, stays still once it is in, and
        // follows smoothly as the two step closer while hugging.
        Smooth(t);
    }

    private static readonly (float A, float B)[] Heights = [(1f, 1f), (1f, 0.92f), (1f, 0.85f), (1.08f, 1f)];
    private static readonly float[] Distances = [0.26f, 0.30f, 0.34f, 0.38f, 0.42f, 0.46f];

    private static IEnumerable<(string Name, BodyPair Make)> Bodies()
    {
        yield return ("plain bodies", new(static (at, yaw, scale) => FakeCharacter.WithPlug(at, yaw, scale), static (at, yaw, scale) => FakeCharacter.WithSockets(at, yaw, scale)));
        yield return ("game-like bodies, large and small chest", new(GameBody(bigChest: true), GameBody(bigChest: false)));
    }

    /// <summary> How to make the first body and the second. </summary>
    internal sealed record BodyPair(Func<Vector3, float, float, FakeCharacter> A, Func<Vector3, float, float, FakeCharacter> B);

    /// <summary> Prints the table: every pair of bodies at every distance. </summary>
    public static void Probe()
    {
        Console.WriteLine("hug faces: A at the origin facing +Z, B in front of it facing back; distances are between the chest bones before the hug");
        Console.WriteLine("  faces = j_f_face to j_f_face; points = closest of face, cheeks and nose; heads = j_kao to j_kao; aside = faces apart sideways; neck = closest face point to the other's neck (j_kubi-j_kao)");
        Console.WriteLine("  bust = face points of one in front of the other's upper chest skin (negative: inside; - : none there)");
        Console.WriteLine("  chest = chest bones apart (j_sebo_b); skin = chest skin gap (skin 18 cm in front of the bone for the large chest, 10 small, 12 plain); lean/side/turn = A,B in degrees");
        foreach (var (name, make) in Bodies())
        {
            Console.WriteLine();
            Console.WriteLine(name);
            Console.WriteLine("  heights    dist | faces  points heads  aside  neck  bust | chest   skin | lean A,B    side A,B    turn A,B");
            foreach (var (scaleA, scaleB) in Heights)
            {
                foreach (var distance in Distances)
                {
                    var s = Measure(make, scaleA, scaleB, distance);
                    if (!s.Hugging)
                    {
                        Console.WriteLine($"  {scaleA:F2}/{scaleB:F2}  {distance * 100f,4:F0} | no hug");
                        continue;
                    }

                    Console.WriteLine($"  {scaleA:F2}/{scaleB:F2}  {distance * 100f,4:F0} | {s.FaceFace * 100f,5:F1} {s.FacePoints * 100f,6:F1} {s.HeadHead * 100f,5:F1} {s.FaceAside * 100f,6:F1} {s.FaceNeck * 100f,5:F1} {Cm(s.FaceChest),5} | {s.ChestBones * 100f,5:F1} {s.ChestSkin * 100f,6:F1} | {s.LeanA,4:F1},{s.LeanB,4:F1}   {s.SideA,4:F1},{s.SideB,4:F1}   {s.TurnA,4:F1},{s.TurnB,4:F1}");
                }
            }

            // Standing a little to one side of each other, and the two turned in the world.
            Console.WriteLine("  aside (cm, + = B to A's left) and turned:");
            foreach (var aside in new[] { -0.10f, -0.05f, 0.05f, 0.10f })
            {
                foreach (var distance in new[] { 0.30f, 0.38f, 0.46f })
                    Row($"aside {aside * 100f,3:F0}  {distance * 100f,4:F0}", Measure(make, 1f, 1f, distance, aside));
            }

            foreach (var distance in new[] { 0.30f, 0.38f, 0.46f })
                Row($"turn 40   {distance * 100f,4:F0}", Measure(make, 1f, 1f, distance, 0f, 40f));
        }
    }

    private static string Cm(float metres) => float.IsFinite(metres) ? (metres * 100f).ToString("F1") : "-";

    private static void Row(string label, Shot s)
    {
        if (!s.Hugging)
        {
            Console.WriteLine($"  {label} | no hug");
            return;
        }

        Console.WriteLine($"  {label} | {s.FaceFace * 100f,5:F1} {s.FacePoints * 100f,6:F1} {s.HeadHead * 100f,5:F1} {s.FaceAside * 100f,6:F1} {s.FaceNeck * 100f,5:F1} {Cm(s.FaceChest),5} | {s.ChestBones * 100f,5:F1} {s.ChestSkin * 100f,6:F1} | {s.LeanA,4:F1},{s.LeanB,4:F1}   {s.SideA,4:F1},{s.SideB,4:F1}   {s.TurnA,4:F1},{s.TurnB,4:F1}");
    }

    private static Shot Measure(BodyPair make, float scaleA, float scaleB, float distance, float aside = 0f, float yaw = 0f)
        => Measure(make.A, scaleA, scaleB, distance, make.B, aside, yaw);

    /// <summary>
    /// A stands at the origin facing <paramref name="yaw"/>; B in front of it facing back, its chest bone
    /// <paramref name="distance"/> in front of A's and <paramref name="aside"/> to A's left (negative: to A's right).
    /// </summary>
    private static Shot Measure(Func<Vector3, float, float, FakeCharacter> makeA, float scaleA, float scaleB, float distance, Func<Vector3, float, float, FakeCharacter> makeB, float aside = 0f, float yaw = 0f)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * MathF.PI / 180f);
        using var one = makeA(Vector3.Zero, yaw, scaleA);
        using var probe = makeB(Vector3.Zero, yaw + 180f, scaleB);
        var chestB = probe.WorldNow("j_sebo_b");
        var want = one.WorldNow("j_sebo_b") + Vector3.Transform(new Vector3(aside, 0f, distance), turn);
        using var two = makeB(new Vector3(want.X - chestB.X, 0f, want.Z - chestB.Z), yaw + 180f, scaleB);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.Setup.Hugs = b.Setup.Hugs = true;

        var before = Frame(one);
        var beforeB = Frame(two);
        world.Run(240);

        if (a.HugPartner == null || a.HugWeight < 0.95f)
            return default;

        var faceA = FacePoints(one);
        var faceB = FacePoints(two);
        var closest = faceA.SelectMany(p => faceB.Select(q => Vector3.Distance(p, q))).Min();
        var fa = one.WorldNow("j_f_face", 1);
        var fb = two.WorldNow("j_f_face", 1);
        var chestA = one.WorldNow("j_sebo_b");
        chestB = two.WorldNow("j_sebo_b");
        var flat = new Vector2(chestB.X - chestA.X, chestB.Z - chestA.Z).Length();

        var afterA = Frame(one);
        var afterB = Frame(two);
        var neck = MathF.Min(faceB.Min(p => ToSegment(p, one.WorldNow("j_kubi"), one.WorldNow("j_kao"))), faceA.Min(p => ToSegment(p, two.WorldNow("j_kubi"), two.WorldNow("j_kao"))));
        var chest = MathF.Min(IntoChest(faceB, one, before), IntoChest(faceA, two, beforeB));
        return new Shot(true, Vector3.Distance(fa, fb), closest, Vector3.Distance(one.WorldNow("j_kao"), two.WorldNow("j_kao")), MathF.Abs(Vector3.Dot(fa - fb, before.Left)), neck, chest,
            flat, flat - SkinDepth(one) - SkinDepth(two),
            Lean(before, afterA, forward: true), Lean(beforeB, afterB, forward: true), Lean(before, afterA, forward: false), Lean(beforeB, afterB, forward: false),
            Turn(before, afterA), Turn(beforeB, afterB));
    }

    /// <summary>
    /// How far the face points in front of the other's upper chest are in front of its skin, in metres; negative
    /// when inside. The skin is taken from the chest (at the chest bones' height) up to the neck.
    /// </summary>
    private static float IntoChest(List<Vector3> face, FakeCharacter body, BodyFrame frame)
    {
        var scale = body.Skel->Transform.Scale.X;
        var low = body.WorldNow("j_sebo_b");
        var high = body.WorldNow("j_kubi");
        var bust = body.WorldNow("j_mune_l").Y;
        var best = float.PositiveInfinity;
        foreach (var p in face)
        {
            if (p.Y < bust - 0.06f * scale || p.Y > high.Y)
                continue;

            var spine = Vector3.Lerp(low, high, Math.Clamp((p.Y - low.Y) / (high.Y - low.Y), 0f, 1f));
            if (MathF.Abs(Vector3.Dot(p - spine, frame.Left)) > 0.15f * scale)
                continue;

            var skin = float.Lerp(SkinDepth(body), 0.06f * scale, Math.Clamp((p.Y - bust) / (high.Y - bust), 0f, 1f));
            best = MathF.Min(best, Vector3.Dot(p - spine, frame.Front) - skin);
        }

        return best;
    }

    private static float ToSegment(Vector3 p, Vector3 a, Vector3 b)
    {
        var ab = b - a;
        var t = Math.Clamp(Vector3.Dot(p - a, ab) / MathF.Max(ab.LengthSquared(), 1e-8f), 0f, 1f);
        return Vector3.Distance(p, a + ab * t);
    }

    /// <summary> How far in front of the chest bone the chest skin is: the plain bodies are taken as flat (12 cm). </summary>
    private static float SkinDepth(FakeCharacter body)
    {
        var scale = body.Skel->Transform.Scale.X;
        return body.Partials[1].IndexOf("j_f_hana") < 0 ? 0.12f * scale : body.Rest("j_mune_l").Pos.Z > 0.08f ? 0.18f * scale : 0.10f * scale;
    }

    private static List<Vector3> FacePoints(FakeCharacter body)
    {
        var points = new List<Vector3>();
        foreach (var name in FacePointNames)
        {
            if (body.Partials[1].IndexOf(name) >= 0)
                points.Add(body.WorldNow(name, 1));
        }

        return points;
    }

    private readonly record struct BodyFrame(Vector3 Spine, Vector3 Neck, Vector3 Head, Vector3 Face, Vector3 Front, Vector3 Left);

    private static BodyFrame Frame(FakeCharacter body)
    {
        var yaw = body.Skel->Transform.Rotation;
        return new BodyFrame(body.WorldNow("j_sebo_a"), body.WorldNow("j_kubi"), body.WorldNow("j_kao", 1), body.WorldNow("j_f_face", 1),
            Vector3.Transform(Vector3.UnitZ, (Quaternion)yaw), Vector3.Transform(Vector3.UnitX, (Quaternion)yaw));
    }

    /// <summary> How far the neck has gone forward, or to the body's own right, about the lower spine. </summary>
    private static float Lean(BodyFrame before, BodyFrame after, bool forward)
    {
        var was = before.Neck - before.Spine;
        var now = after.Neck - before.Spine;
        var axis = forward ? before.Front : -before.Left;
        var wasAngle = MathF.Atan2(Vector3.Dot(was, axis), was.Y);
        var nowAngle = MathF.Atan2(Vector3.Dot(now, axis), now.Y);
        return (nowAngle - wasAngle) * 180f / MathF.PI;
    }

    /// <summary> How far the face has turned to the body's own right, seen from above. </summary>
    private static float Turn(BodyFrame before, BodyFrame after)
    {
        var was = before.Face - before.Head;
        var now = after.Face - after.Head;
        float Angle(Vector3 v) => MathF.Atan2(Vector3.Dot(v, -before.Left), Vector3.Dot(v, before.Front));
        return (Angle(now) - Angle(was)) * 180f / MathF.PI;
    }

    /// <summary> The most a face point moves in a frame, and the most that changes from one frame to the next, in metres. </summary>
    public static (float Step, float Jolt, float Still, float Sweep, float SweepJolt) Steadiness()
    {
        using var one = GameBody(bigChest: true)(Vector3.Zero, 0f, 1f);
        using var two = GameBody(bigChest: false)(new Vector3(0f, 0f, 0.40f), 180f, 1f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.Setup.Hugs = b.Setup.Hugs = true;

        var face = one.WorldNow("j_f_hana", 1);
        var last = Vector3.Zero;
        float step = 0f, jolt = 0f, still = 0f, sweep = 0f, sweepJolt = 0f;
        for (var k = 0; k < 360; k++)
        {
            if (k >= 180)
            {
                // Two steps in, the chests from 44 to 26 cm apart over three seconds, hugging all the while.
                var z = 0.40f - 0.18f * Math.Clamp((k - 180) / 180f, 0f, 1f);
                two.Place(new Vector3(0f, 0f, z), 180f, 1f);
            }

            world.Frame();
            var now = one.WorldNow("j_f_hana", 1);
            var move = now - face;
            if (k < 120)
            {
                step = MathF.Max(step, move.Length());
                jolt = MathF.Max(jolt, (move - last).Length());
            }
            else if (k < 180)
            {
                still = MathF.Max(still, move.Length());
            }
            else
            {
                sweep = MathF.Max(sweep, move.Length());
                sweepJolt = MathF.Max(sweepJolt, (move - last).Length());
            }

            (face, last) = (now, move);
        }

        return a.HugPartner == b ? (step, jolt, still, sweep, sweepJolt) : (float.NaN, float.NaN, float.NaN, float.NaN, float.NaN);
    }

    private static void Smooth(T t)
    {
        var (step, jolt, still, sweep, sweepJolt) = Steadiness();
        t.Check($"hug faces: the face moves smoothly as the hug comes in (at most {step * 1000f:F1} mm a frame, changing by {jolt * 1000f:F2} mm)", step < 0.012f && jolt < 0.0025f);
        t.Check($"hug faces: and keeps still once it is in (at most {still * 1000f:F2} mm a frame)", still < 0.0002f);
        t.Check($"hug faces: stepping closer while hugging, it follows smoothly (at most {sweep * 1000f:F1} mm a frame, changing by {sweepJolt * 1000f:F2} mm)", sweep < 0.004f && sweepJolt < 0.0008f);
    }

    // ---- a body laid out more like the game's ----

    /// <summary>
    /// A body with the game's spine: three spine bones, the neck and the arms on the top one, the chest bones
    /// in front of the middle one; a face with cheeks and a nose. A large chest stands out much further than the
    /// chest bone, a small one less.
    /// </summary>
    public static Func<Vector3, float, float, FakeCharacter> GameBody(bool bigChest) => (at, yaw, scale) =>
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.95f, 0)
            .Add("j_kosi", 1, 0, 0.95f, 0)
            .Add("j_sebo_a", 1, 0, 1.00f, -0.01f)
            .Add("j_sebo_b", 3, 0, 1.11f, -0.02f)
            .Add("j_sebo_c", 4, 0, 1.23f, -0.03f)
            .Add("j_kubi", 5, 0, 1.36f, -0.03f)
            .Add("j_kao", 6, 0, 1.43f, -0.01f);
        var chest = main.IndexOf("j_sebo_b");
        var forward = bigChest ? 0.10f : 0.05f;
        main.Add("j_mune_r", chest, -0.07f, 1.18f, forward);
        main.Add("j_mune_l", chest, 0.07f, 1.18f, forward);
        if (bigChest)
        {
            main.Bones[^1].Scale = main.Bones[^2].Scale = new Vector3(1.4f);
        }

        var top = main.IndexOf("j_sebo_c");
        foreach (var (side, sign) in new[] { ("r", -1f), ("l", 1f) })
        {
            main.Add($"j_sako_{side}", top, sign * 0.04f, 1.32f, -0.01f);
            var collar = main.Bones.Count - 1;
            main.Add($"j_ude_a_{side}", collar, sign * 0.17f, 1.30f, -0.02f);
            var upper = main.Bones.Count - 1;
            main.Add($"n_hkata_{side}", upper, sign * 0.18f, 1.25f, -0.02f);
            main.Add($"j_ude_b_{side}", upper, sign * 0.21f, 1.05f, -0.04f);
            var lower = main.Bones.Count - 1;
            main.Add($"n_hte_{side}", lower, sign * 0.225f, 0.86f, 0.00f);
            main.Add($"j_te_{side}", lower, sign * 0.23f, 0.82f, 0.01f);
            var hand = main.Bones.Count - 1;
            main.Add($"j_naka_a_{side}", hand, sign * 0.235f, 0.74f, 0.02f);
            main.Add($"j_naka_b_{side}", main.Bones.Count - 1, sign * 0.237f, 0.70f, 0.025f);
            main.Add($"iv_naka_c_{side}", main.Bones.Count - 1, sign * 0.238f, 0.672f, 0.027f);
            main.Add($"j_oya_a_{side}", hand, sign * 0.21f, 0.79f, 0.04f);
            main.Add($"j_oya_b_{side}", main.Bones.Count - 1, sign * 0.20f, 0.76f, 0.055f);
            main.Add($"j_hito_a_{side}", hand, sign * 0.235f, 0.745f, 0.035f);
            main.Add($"j_hito_b_{side}", main.Bones.Count - 1, sign * 0.236f, 0.705f, 0.038f);
            main.Add($"iv_hito_c_{side}", main.Bones.Count - 1, sign * 0.237f, 0.680f, 0.040f);
            main.Add($"j_kusu_a_{side}", hand, sign * 0.235f, 0.745f, 0.005f);
            main.Add($"j_kusu_b_{side}", main.Bones.Count - 1, sign * 0.236f, 0.707f, 0.007f);
            main.Add($"j_ko_a_{side}", hand, sign * 0.235f, 0.755f, -0.010f);
            main.Add($"j_ko_b_{side}", main.Bones.Count - 1, sign * 0.236f, 0.725f, -0.009f);
        }

        var hips = main.IndexOf("j_kosi");
        foreach (var (side, sign) in new[] { ("r", -1f), ("l", 1f) })
        {
            main.Add($"j_asi_a_{side}", hips, sign * 0.09f, 0.88f, 0f);
            main.Add($"j_asi_b_{side}", main.Bones.Count - 1, sign * 0.10f, 0.48f, 0.01f);
        }

        var face = new FakePartial { ConnectedParent = (short)main.IndexOf("j_kao"), ConnectedBone = 0 }
            .Add("j_kao", -1, 0, 1.43f, -0.01f)
            .Add("j_f_face", 0, 0, 1.49f, 0.03f)
            .Add("j_f_hoho_l", 1, 0.042f, 1.47f, 0.075f)
            .Add("j_f_hoho_r", 1, -0.042f, 1.47f, 0.075f)
            .Add("j_f_hana", 1, 0, 1.48f, 0.10f)
            .Add("j_f_ago", 1, 0, 1.42f, 0.05f);
        var hair = new FakePartial { ConnectedParent = (short)main.IndexOf("j_kao"), ConnectedBone = 0 }
            .Add("j_kao", -1, 0, 1.43f, -0.01f)
            .Add("j_kami_a", 0, 0, 1.58f, -0.03f);
        return new FakeCharacter(at, yaw, scale, main, face, hair);
    };
}
