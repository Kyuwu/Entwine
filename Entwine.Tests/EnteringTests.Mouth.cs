using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The face round a plug in the mouth (MouthFace.cs): the lips go round the shaft as thick as it is and the jaw opens with them, a little more the deeper. </summary>
internal static partial class EnteringTests
{
    public static void RunMouth(T t)
    {
        MouthByThickness(t);
        MouthHowWide(t);
        MouthThickAndSlanted(t);
        MouthByDepth(t);
        MouthSmooth(t);
        MouthOwnership(t);
        MouthSwitchOff(t);
        MouthNeedsAdult(t);
        MouthFailsSafe(t);
        MouthNames(t);
        MouthTravels(t);
        MouthSizeAtLips(t);

        onGameFace = true;
        try
        {
            MouthByThickness(t);
            MouthHowWide(t);
            MouthThickAndSlanted(t);
            MouthByDepth(t);
            MouthSmooth(t);
            MouthOwnership(t);
            MouthSwitchOff(t);
            MouthNeedsAdult(t);
            MouthSeal(t);
        }
        finally
        {
            onGameFace = false;
        }
    }

    /// <summary> True while the mouth checks play on the game's own face (<see cref="GameFaceBody"/>) instead of the made-up one. </summary>
    private static bool onGameFace;

    /// <summary> Said after "mouth" in a check's name while it plays on the game's own face. </summary>
    private static string FaceWord => onGameFace ? " (the game's face)" : string.Empty;

    /// <summary> Where to put the face (a <see cref="FaceBody"/>, or the game's) so the tip of its tongue, where its mouth takes a plug, is this far in front of the plug's base. </summary>
    private static Vector3 FaceMouthAt(float distance) => onGameFace ? GameMouthAt(distance) : new(0f, 0.85f - 1.42f, 0.05f + distance + 0.088f);

    /// <summary> The lips' own line on the face, in its model space: where the upper and the lower lip meet. </summary>
    private static float MouthLine => onGameFace ? GameMouthLine : 1.421f;

    /// <summary> A body with a whole face laid out as the game's face skeletons have it. </summary>
    private static FakeCharacter FaceBody(Vector3 position, float yaw, bool lips = true, bool jaw = true, bool lowerOnJaw = true)
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.90f, 0)
            .Add("j_kosi", 1, 0, 0.90f, 0)
            .Add("j_sebo_a", 1, 0, 1.00f, 0);
        main.Add("j_sebo_b", main.IndexOf("j_sebo_a"), 0, 1.12f, 0);
        main.Add("j_sebo_c", main.IndexOf("j_sebo_b"), 0, 1.24f, 0);
        main.Add("j_kubi", main.IndexOf("j_sebo_c"), 0, 1.30f, 0);
        main.Add("j_kao", main.IndexOf("j_kubi"), 0, 1.40f, 0);
        main.Add("iv_omanko", main.IndexOf("j_kosi"), 0, 0.80f, 0.03f);
        main.Add("iv_koumon", main.IndexOf("j_kosi"), 0, 0.82f, -0.05f);
        Legs(main, plain: false);

        var face = new FakePartial { ConnectedParent = (short)main.IndexOf("j_kao"), ConnectedBone = 0 }
            .Add("j_kao", -1, 0, 1.40f, 0).Add("j_f_face", 0, 0, 1.45f, 0.0f);
        var lower = 1;
        if (jaw)
        {
            face.Add("j_f_ago", 1, 0, 1.43f, 0.02f);
            lower = face.IndexOf("j_f_ago");
        }

        face.Add("j_f_bero_01", lower, 0, 1.418f, 0.060f);
        face.Add("j_f_bero_02", face.Bones.Count - 1, 0, 1.418f, 0.075f);
        face.Add("j_f_bero_03", face.Bones.Count - 1, 0, 1.420f, 0.088f);
        foreach (var (side, sign) in new[] { ("l", 1f), ("r", -1f) })
        {
            face.Add($"j_f_hoho_{side}", 1, sign * 0.045f, 1.44f, 0.07f);
            face.Add($"j_f_dhoho_{side}", 1, sign * 0.040f, 1.415f, 0.068f);
            face.Add($"j_f_mayu_{side}", 1, sign * 0.035f, 1.52f, 0.085f);
            face.Add($"j_f_mmayu_{side}", 1, sign * 0.012f, 1.515f, 0.09f);
            face.Add($"j_f_eye_{side}", 1, sign * 0.03f, 1.49f, 0.075f);
            face.Add($"j_f_mab_{side}", 1, sign * 0.03f, 1.49f, 0.08f);
            face.Add($"j_f_mabup_01_{side}", face.Bones.Count - 1, sign * 0.03f, 1.497f, 0.085f);
            face.Add($"j_f_mabdn_01_{side}", face.IndexOf($"j_f_mab_{side}"), sign * 0.03f, 1.483f, 0.084f);
            if (!lips)
                continue;

            face.Add($"j_f_ulip_01_{side}", 1, sign * 0.007f, 1.428f, 0.100f);
            face.Add($"j_f_ulip_02_{side}", 1, sign * 0.016f, 1.426f, 0.097f);
            face.Add($"j_f_uslip_{side}", 1, sign * 0.021f, 1.423f, 0.093f);
            var lipsOn = lowerOnJaw ? lower : 1;
            face.Add($"j_f_dlip_01_{side}", lipsOn, sign * 0.007f, 1.414f, 0.098f);
            face.Add($"j_f_dlip_02_{side}", lipsOn, sign * 0.016f, 1.416f, 0.095f);
            face.Add($"j_f_dslip_{side}", lipsOn, sign * 0.021f, 1.419f, 0.092f);
            face.Add($"j_f_lip_{side}", 1, sign * 0.025f, 1.421f, 0.089f);
        }

        return new FakeCharacter(position, yaw, 1f, main, face);
    }

    /// <summary> Aria's plug body before Brio's face, Brio's mouth switched on and his body kept still, so only the face moves. </summary>
    private static (World World, Member A, Member B, FakeCharacter Plug, FakeCharacter Face) MouthScene(float girth = 1f, Action<CharacterSetup>? setUp = null, bool lips = true, bool jaw = true, bool lowerOnJaw = true)
    {
        var plugBody = PlugBody(Vector3.Zero, 0f, girth);
        var face = onGameFace ? GameFaceBody(FaceMouthAt(0.40f), 180f) : FaceBody(FaceMouthAt(0.40f), 180f, lips, jaw, lowerOnJaw);
        var world = new World { Reactions = true };
        var a = world.Add(plugBody, "Aria");
        var b = world.Add(face, "Brio");
        PartTemplates.Set(b.Setup, PartTemplates.Mouth, true);
        b.Setup.Reacts = false;
        setUp?.Invoke(b.Setup);
        return (world, a, b, plugBody, face);
    }

    private static SocketState MouthOf(Member member) => member.Sockets.First(s => s.Setup.Template == PartTemplates.Mouth);

    /// <summary> Moves the face to a distance smoothly over so long, at a frame rate. </summary>
    private static void MouthGlide(World world, FakeCharacter face, float from, float to, float seconds, float fps, Action? each = null)
    {
        var frames = Math.Max(1, (int)MathF.Round(seconds * fps));
        for (var k = 1; k <= frames; k++)
        {
            face.Place(FaceMouthAt(from + (to - from) * DeformMath.SmoothStep(0f, 1f, k / (float)frames)), 180f, 1f);
            world.Frame(1f / fps);
            each?.Invoke();
        }
    }

    /// <summary> A world position in a body's model space. </summary>
    private static Vector3 ModelOf(FakeCharacter body, Vector3 world)
    {
        var o = body.World(Vector3.Zero);
        var (x, y, z) = (body.World(Vector3.UnitX) - o, body.World(Vector3.UnitY) - o, body.World(Vector3.UnitZ) - o);
        var d = world - o;
        return new Vector3(Vector3.Dot(d, x) / x.LengthSquared(), Vector3.Dot(d, y) / y.LengthSquared(), Vector3.Dot(d, z) / z.LengthSquared());
    }

    /// <summary> Where the middle of Aria's plug passes the front of Brio's lips, in Brio's model space, and its radius there in metres. </summary>
    private static (Vector3 Middle, float Radius) ShaftAtLips(Member a, Member b, FakeCharacter face)
    {
        var plug = a.Plugs[0];
        var lips = face.Now("j_f_ulip_01_l", 1).Pos.Z;
        var at = ModelOf(face, plug.ChainWorld[0]);
        for (var i = 0; i < plug.Count; i++)
        {
            var (p, q) = (ModelOf(face, plug.ChainWorld[i]), ModelOf(face, plug.ChainWorld[i + 1]));
            if ((p.Z - lips) * (q.Z - lips) <= 0f && MathF.Abs(q.Z - p.Z) > 1e-6f)
            {
                at = p + (q - p) * ((lips - p.Z) / (q.Z - p.Z));
                break;
            }
        }

        var e = MouthOf(b).Enter;
        return (at, LinkEngine.RadiusAtEntrance(plug, e.Outside, e.Girth));
    }

    /// <summary> How far the jaw is turned against the face, from how the animation has the two, in degrees; exact also for the smallest turns. </summary>
    private static float Jaw(FakeCharacter face)
    {
        var bones = face.Partials[1].Bones;
        var now = Quaternion.Conjugate(face.Now("j_f_face", 1).Rot) * face.Now("j_f_ago", 1).Rot;
        var rest = Quaternion.Conjugate(bones[face.Partials[1].IndexOf("j_f_face")].Rot) * bones[face.Partials[1].IndexOf("j_f_ago")].Rot;
        var d = Quaternion.Conjugate(rest) * now;
        return 2f * MathF.Atan2(new Vector3(d.X, d.Y, d.Z).Length(), MathF.Abs(d.W)) * 180f / MathF.PI;
    }

    private static string Mm(float metres) => (metres * 1000f).ToString("F1", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary> The middle of the upper and of the lower lip where it rests on the shaft, and the bone a corner of the mouth moves with, on the face the checks play on. </summary>
    private static string UpperMiddle => onGameFace ? "j_f_ulip_02_l" : "j_f_ulip_01_l";

    private static string LowerMiddle => onGameFace ? "j_f_dlip_02_l" : "j_f_dlip_01_l";

    private static string CornerBone => onGameFace ? "j_f_uslip_l" : "j_f_lip_l";

    /// <summary> How far the inside of one lip that rests on the shaft goes into the plug's skin, in metres (below 0: clear of it); NaN for a lip not over or under the shaft. </summary>
    private static float LipInto(Member a, FakeCharacter face, string name, float radius)
    {
        var plug = a.Plugs[0];
        var chain = Enumerable.Range(0, plug.Count + 1).Select(i => ModelOf(face, plug.ChainWorld[i])).ToArray();
        var (_, _, upper, inside) = RestingLips(face).First(l => l.Name == name);
        var at = face.Now(name, 1).Pos + Vector3.UnitY * (upper ? -inside : inside);
        var best = float.MaxValue;
        for (var i = 0; i + 1 < chain.Length; i++)
        {
            var ab = chain[i + 1] - chain[i];
            var s = Math.Clamp(Vector3.Dot(at - chain[i], ab) / MathF.Max(ab.LengthSquared(), 1e-12f), 0f, 1f);
            best = MathF.Min(best, Vector3.Distance(at, chain[i] + ab * s));
        }

        return radius - best;
    }

    private static void MouthByThickness(T t)
    {
        var rows = new List<(float Girth, float Radius, float Upper, float Lower, float Gap, float Corner, float Jaw)>();
        foreach (var girth in new[] { 0.8f, 1.0f, 1.4f })
        {
            var (world, a, b, plugBody, face) = MouthScene(girth);
            using var keepPlug = plugBody;
            using var keepFace = face;
            MouthGlide(world, face, 0.40f, 0.09f, 1.5f, 60f);
            world.Run(120);
            var (_, radius) = ShaftAtLips(a, b, face);
            rows.Add((girth, radius, LipInto(a, face, UpperMiddle, radius), LipInto(a, face, LowerMiddle, radius), face.Now(UpperMiddle, 1).Pos.Y - face.Now(LowerMiddle, 1).Pos.Y,
                FaceMoved(face, CornerBone).X, Jaw(face)));
            t.Check($"mouth{FaceWord}, {girth:F1} thick: the mouth face shows ({MouthOf(b).Enter.Mouth:F2}) with the plug {a.Plugs[0].Depth * 100f:F1} cm in, the log says so",
                MouthOf(b).Enter.Mouth > 0.99f && a.Plugs[0].Depth > 0.02f && world.Notes.Any(n => n.Contains("Brio \"Mouth\": the mouth goes round the plug", StringComparison.Ordinal)));
        }

        var text = string.Join("; ", rows.Select(r => $"{r.Girth:F1}: radius {Mm(r.Radius)} mm, the upper lip {Mm(r.Upper)} into its skin, the lower {Mm(r.Lower)}, lips {Mm(r.Gap)} apart, corner {Mm(r.Corner)} out, jaw {r.Jaw:F1} deg"));
        t.Check($"mouth{FaceWord}: the middle of each lip rests on the plug's skin above and below, as thick as it is: from 0.5 mm clear of it to 2 mm into it ({text})",
            rows.All(r => r.Upper is >= -0.0005f and <= 0.002f && r.Lower is >= -0.0005f and <= 0.002f));
        MouthOnTheShaft(t);
        t.Check($"mouth{FaceWord}: the thicker the plug, the further apart the lips, the further out the corners and the wider the jaw",
            rows[0].Gap < rows[1].Gap && rows[1].Gap < rows[2].Gap && rows[0].Corner < rows[1].Corner && rows[1].Corner < rows[2].Corner && rows[0].Jaw <= rows[1].Jaw + 0.01f && rows[1].Jaw < rows[2].Jaw);
        t.Check($"mouth{FaceWord}: the jaw opens at least its least for that thickness and never past its most ({rows.Min(r => r.Jaw):F1} to {rows.Max(r => r.Jaw):F1} deg)",
            rows.All(r => r.Jaw > LinkEngine.JawMost * LinkEngine.MouthJawLeast * Math.Clamp(r.Girth, 0.6f, 1.5f) - 0.05f && r.Jaw < LinkEngine.MouthJawMost + LinkEngine.MouthJawDeep + 0.05f));
    }

    /// <summary> The mouth's "How wide" setting: more opens lips, corners and jaw wider round the same plug, less keeps them tighter. </summary>
    /// <summary> How far clear of the plug a lip may be where the jaw has come down for a thick one, in metres. </summary>
    private const float ThickClear = 0.001f;

    /// <summary> Round a very thick plug the whole jaw comes down; and with "Head leans in" chosen the head turns to a plug that comes in at a slant. Both go back when it is out. </summary>
    private static void MouthThickAndSlanted(T t)
    {
        (float Drop, Vector2 Head, float DropAfter, Vector2 HeadAfter, float Jaw) Run(float girth, float dy, bool lean = false)
        {
            var (world, _, b, plugBody, face) = MouthScene(girth, s => s.MouthLean = lean);
            using var keepPlug = plugBody;
            using var keepFace = face;
            const int frames = 90;
            void Glide(float from, float to)
            {
                for (var k = 1; k <= frames; k++)
                {
                    face.Place(FaceMouthAt(from + (to - from) * DeformMath.SmoothStep(0f, 1f, k / (float)frames)) + new Vector3(0f, dy, 0f), 180f, 1f);
                    world.Frame();
                }
            }

            Glide(0.40f, 0.09f);
            world.Run(120);
            var e = MouthOf(b).Enter;
            var (drop, head, jaw) = (e.JawDropShown, e.HeadMeets, Jaw(face));
            Glide(0.09f, 0.60f);
            world.Run(180);
            return (drop, head, e.JawDropShown, e.HeadMeets, jaw);
        }

        const float deg = 180f / MathF.PI;
        var (usual, thick) = (Run(1f, 0f), Run(1.7f, 0f));
        t.Check($"mouth{FaceWord}, thick: round a usual plug the jaw only turns ({Mm(usual.Drop)} mm down, {usual.Jaw:F1} deg); round one 1.7 thick it turns no further than its most and the whole jaw comes down "
                + $"({Mm(thick.Drop)} mm, {thick.Jaw:F1} deg), no further than it may; out again, it is back up ({Mm(usual.DropAfter)} and {Mm(thick.DropAfter)} mm)",
            usual.Drop < 0.0002f && (!onGameFace || thick.Drop > 0.002f) && thick.Drop <= LinkEngine.JawDrop * 1.001f
            && thick.Jaw <= LinkEngine.MouthJawMost + LinkEngine.MouthJawDeep + 0.5f && usual.DropAfter < 0.0002f && thick.DropAfter < 0.0002f);

        var (higher, lower, straight, unchosen) = (Run(1f, 0.06f, lean: true), Run(1f, -0.06f, lean: true), Run(1f, 0f, lean: true), Run(1f, 0.06f));
        t.Check($"mouth{FaceWord}, slant: with \"Head leans in\" the head leaves a plug that comes straight in alone ({straight.Head.X * deg:F1} deg up, {straight.Head.Y * deg:F1} aside) and turns to one from 6 cm higher or lower, each its own way "
                + $"({higher.Head.X * deg:F1} and {lower.Head.X * deg:F1} deg up), no further than it may; out again, the head is back ({higher.HeadAfter.Length() * deg:F1} and {lower.HeadAfter.Length() * deg:F1} deg); "
                + $"not chosen, the head stays as it is ({unchosen.Head.Length() * deg:F1} deg)",
            straight.Head.Length() * deg < 0.5f && unchosen.Head.Length() == 0f && usual.Head.Length() == 0f && MathF.Abs(higher.Head.X) * deg > 3f && MathF.Abs(lower.Head.X) * deg > 3f && higher.Head.X * lower.Head.X < 0f
            && MathF.Max(MathF.Abs(higher.Head.X), MathF.Abs(lower.Head.X)) * deg <= MathF.Max(LinkEngine.HeadMeetsUp, LinkEngine.HeadMeetsDown) + 0.5f
            && higher.HeadAfter.Length() * deg < 0.5f && lower.HeadAfter.Length() * deg < 0.5f);
    }

    private static void MouthHowWide(T t)
    {
        var rows = new List<(float Set, float Gap, float Corner, float Jaw, bool Said, bool Stands)>();
        foreach (var set in new[] { 0.75f, 1f, 1.5f })
        {
            var (world, _, _, plugBody, face) = MouthScene(1f, setup => setup.Sockets!.First(s => s.Template == PartTemplates.Mouth).FitWidth = set);
            using var keepPlug = plugBody;
            using var keepFace = face;
            MouthGlide(world, face, 0.40f, 0.09f, 1.5f, 60f);
            world.Run(120);
            rows.Add((set, face.Now(UpperMiddle, 1).Pos.Y - face.Now(LowerMiddle, 1).Pos.Y, FaceMoved(face, CornerBone).X, Jaw(face),
                world.Notes.Any(n => n.Contains($"set to open {set * 100f:F0} % as wide as that", StringComparison.Ordinal)),
                world.Notes.Any(n => n.Contains("round the plug the mouth stands like this", StringComparison.Ordinal))));
        }

        var text = string.Join("; ", rows.Select(r => $"{r.Set * 100f:F0} %: lips {Mm(r.Gap)} mm apart, corner {Mm(r.Corner)} out, jaw {r.Jaw:F1} deg"));
        t.Check($"mouth{FaceWord}, how wide: set to 75, 100 and 150 % round the same plug, the lips stand further apart and the corners further out each time, the jaw no less wide ({text})",
            rows[0].Gap < rows[1].Gap && rows[1].Gap < rows[2].Gap && rows[0].Corner < rows[1].Corner && rows[1].Corner < rows[2].Corner
            && rows[0].Jaw <= rows[1].Jaw + 0.01f && rows[1].Jaw <= rows[2].Jaw + 0.01f);
        t.Check($"mouth{FaceWord}, how wide: the log says the setting when it is not 100 %, and how the mouth stands once it is fully round the plug",
            rows[0].Said && !rows[1].Said && rows[2].Said && rows.All(r => r.Stands));
    }

    private static readonly string[] EveryLip =
    [
        "j_f_ulip_01_l", "j_f_ulip_01_r", "j_f_ulip_02_l", "j_f_ulip_02_r", "j_f_uslip_l", "j_f_uslip_r",
        "j_f_dlip_01_l", "j_f_dlip_01_r", "j_f_dlip_02_l", "j_f_dlip_02_r", "j_f_dslip_l", "j_f_dslip_r",
    ];

    /// <summary> The lips of a face that rest on a shaft, as the face has them at rest. </summary>
    private static (string Name, string? Pair, bool Upper, float Inside)[] RestingLips(FakeCharacter face)
    {
        var bones = face.Partials[1];
        if (bones.IndexOf("j_f_ulip_02_l") >= 0 && bones.IndexOf("j_f_umlip_02_l") >= 0)
        {
            return GameEdges.Select(n => (n, (string?)null, n.StartsWith("j_f_u", StringComparison.Ordinal), GameInside(n)))
                .Append(("j_f_uslip_l", "j_f_dslip_l", true, LinkEngine.CornerInside * GameFaceScale)).Append(("j_f_uslip_r", "j_f_dslip_r", true, LinkEngine.CornerInside * GameFaceScale)).ToArray();
        }

        var cheeks = bones.IndexOf("j_f_hoho_l") >= 0 ? Vector3.Distance(face.Rest("j_f_hoho_l").Pos, face.Rest("j_f_hoho_r").Pos) / 0.09f : 1f;
        var scale = Math.Clamp(cheeks, 0.6f, 1.6f);
        var lips = EveryLip.Where(n => bones.IndexOf(n) >= 0).ToArray();
        return lips.Select(n =>
        {
            var upper = n.StartsWith("j_f_u", StringComparison.Ordinal);
            var at = face.Rest(n).Pos;
            var other = lips.Where(m => m.StartsWith("j_f_u", StringComparison.Ordinal) != upper && face.Rest(m).Pos.X * at.X >= 0f)
                .OrderBy(m => MathF.Abs(face.Rest(m).Pos.X - at.X)).FirstOrDefault();
            var inside = other != null && MathF.Abs(face.Rest(other).Pos.X - at.X) <= 0.005f * scale
                ? Math.Clamp(0.5f * MathF.Abs(at.Y - face.Rest(other).Pos.Y), LinkEngine.LipInsideLeast * scale, LinkEngine.LipInsideMost * scale)
                : (upper ? LinkEngine.UpperLipHalf : LinkEngine.LowerLipHalf) * scale;
            return (n, (string?)null, upper, inside);
        }).ToArray();
    }

    /// <summary> How far the lips go into the plug's skin at the worst, in metres, and how far clear of it the clearest is (below 0: clear), and which lips those are. <paramref name="upper"/>: only the upper lip (true), only the lower and the corners (false), or all (null). </summary>
    private static (float Inner, float Clear, string Where, string ClearWhere) LipsInto(Member a, FakeCharacter face, float radius, bool? upper = null)
    {
        var plug = a.Plugs[0];
        var chain = Enumerable.Range(0, plug.Count + 1).Select(i => ModelOf(face, plug.ChainWorld[i])).ToArray();
        float Off(Vector3 p)
        {
            var best = float.MaxValue;
            for (var i = 0; i + 1 < chain.Length; i++)
            {
                var ab = chain[i + 1] - chain[i];
                var s = Math.Clamp(Vector3.Dot(p - chain[i], ab) / MathF.Max(ab.LengthSquared(), 1e-12f), 0f, 1f);
                best = MathF.Min(best, Vector3.Distance(p, chain[i] + ab * s));
            }

            return best;
        }

        Vector3? MiddleAt(float depth)
        {
            for (var i = 0; i + 1 < chain.Length; i++)
            {
                if ((chain[i].Z - depth) * (chain[i + 1].Z - depth) <= 0f && MathF.Abs(chain[i + 1].Z - chain[i].Z) > 1e-7f)
                    return chain[i] + (chain[i + 1] - chain[i]) * ((depth - chain[i].Z) / (chain[i + 1].Z - chain[i].Z));
            }

            return null;
        }

        var (inner, clear, where, clearWhere) = (float.MinValue, float.MaxValue, string.Empty, string.Empty);
        foreach (var (name, pair, isUpper, inside) in RestingLips(face))
        {
            if (upper is { } only && only != (isUpper && pair == null))
                continue;

            var at = pair == null ? face.Now(name, 1).Pos : 0.5f * (face.Now(name, 1).Pos + face.Now(pair, 1).Pos);
            var rest = pair == null ? at : 0.5f * (face.Rest(name).Pos + face.Rest(pair).Pos);
            if (MiddleAt(at.Z) is not { } middle || MathF.Abs((pair == null ? at : rest).X - middle.X) >= (pair == null ? 0.97f * radius : radius - 0.001f))
                continue;

            var into = radius - Off(pair == null ? at + Vector3.UnitY * (isUpper ? -inside : inside) : at - Vector3.UnitX * (MathF.Sign(at.X - middle.X) * inside));
            if (into > inner)
                (inner, where) = (into, pair == null ? name : $"corner {name[^1]}");
            if (into < clear)
                (clear, clearWhere) = (into, pair == null ? name : $"corner {name[^1]}");
        }

        return (inner, clear, where, clearWhere);
    }

    /// <summary> Brio's face round Aria's plug, every lip against the plug as it really is bent. </summary>
    private const float SteepMost = 0.005f;

    private static void MouthOnTheShaft(T t)
    {
        (float Inner, float Clear, string Where, string ClearWhere, float Jaw, float Lift, float Depth) Play(float girth, float distance, bool mouthFace = true, float dy = 0f, float yaw = 180f, float curl = 0f)
        {
            var (world, a, b, plugBody, face) = MouthScene(girth, s => s.MouthFace = mouthFace);
            using var keepPlug = plugBody;
            using var keepFace = face;
            if (curl != 0f)
            {
                var bones = face.Partials[1].Bones;
                var tip = bones[face.Partials[1].IndexOf("j_f_bero_03")];
                var mid = bones[face.Partials[1].IndexOf("j_f_bero_02")];
                tip.Pos = mid.Pos + Vector3.Transform(tip.Pos - mid.Pos, Quaternion.CreateFromAxisAngle(Vector3.UnitX, curl * MathF.PI / 180f));
                face.ResetPose();
            }

            const int frames = 90;
            for (var k = 1; k <= frames; k++)
            {
                face.Place(FaceMouthAt(0.40f + (distance - 0.40f) * DeformMath.SmoothStep(0f, 1f, k / (float)frames)) + new Vector3(0f, dy, 0f), yaw, 1f);
                world.Frame();
            }

            world.Run(120);
            var e = MouthOf(b).Enter;
            var (inner, clear, where, clearWhere) = LipsInto(a, face, LinkEngine.RadiusAtEntrance(a.Plugs[0], e.Outside, e.Girth) * e.MouthSqueeze);
            return (inner, clear, where, clearWhere, Jaw(face), e.MouthLift, a.Plugs[0].Depth);
        }

        string Row(string label, (float Inner, float Clear, string Where, string ClearWhere, float Jaw, float Lift, float Depth) r)
            => $"{label}: {Mm(r.Clear)} ({r.ClearWhere}) to {Mm(r.Inner)} ({r.Where}), {r.Depth * 100f:F1} cm in, jaw {r.Jaw:F1} deg, aim {Mm(r.Lift)} mm up";
        bool OnIt((float Inner, float Clear, string Where, string ClearWhere, float Jaw, float Lift, float Depth) r, float clear = 0.0005f) => r.Inner <= 0.002f && r.Clear >= -clear;

        var usual = new List<string>();
        var usualOk = true;
        foreach (var distance in new[] { 0.09f, 0.05f })
        {
            foreach (var girth in new[] { 0.6f, 0.8f, 1.0f, 1.2f, 1.4f })
            {
                var r = Play(girth, distance);
                usual.Add(Row($"{girth:F1}", r));
                usualOk &= OnIt(r, girth > 1.1f ? ThickClear : 0.0005f);
            }
        }

        t.Check($"mouth{FaceWord}, on the shaft: up to 1.4 thick, the inside of every lip over or under the plug rests on its skin, from 0.5 mm clear of it ({Mm(ThickClear)} mm from 1.2 thick, where the jaw comes down) to 2 mm into it, in mm ({string.Join("; ", usual)})", usualOk);

        var ways = new List<string>();
        var waysOk = true;
        foreach (var (label, dy, yaw, curl) in new[] { ("coming from 3 cm higher", 0.03f, 180f, 0f), ("3 cm lower", -0.03f, 180f, 0f), ("6 cm higher", 0.06f, 180f, 0f), ("6 cm lower", -0.06f, 180f, 0f),
                     ("from 15 deg to the left", 0f, 165f, 0f), ("to the right", 0f, 195f, 0f), ("the tongue curled 25 deg up", 0f, 180f, 25f), ("down", 0f, 180f, -25f) })
        {
            var r = Play(1f, 0.09f, dy: dy, yaw: yaw, curl: curl);
            ways.Add(Row(label, r));
            waysOk &= onGameFace && label is "6 cm lower" or "the tongue curled 25 deg up" ? r.Inner <= SteepMost && r.Clear >= -0.0005f : OnIt(r);
        }

        t.Check($"mouth{FaceWord}, on the shaft: the same for a usual plug coming in at a slant, and with the tongue curled by the animation"
                + (onGameFace ? $" (a plug coming down steeply from 6 cm above or aimed up by the tongue curled up: at most {Mm(SteepMost)} mm in, where the lip goes as far as it goes)" : string.Empty)
                + $", in mm ({string.Join("; ", ways)})", waysOk);

        var thick = new List<string>();
        var thickOk = true;
        foreach (var distance in new[] { 0.09f, 0.05f })
        {
            foreach (var girth in new[] { 1.7f, 2.0f })
            {
                var (on, off) = (Play(girth, distance), Play(girth, distance, mouthFace: false));
                thick.Add($"{girth:F1}, {on.Depth * 100f:F1} cm in: {Mm(on.Inner)} ({on.Where}), {Mm(off.Inner)} with the mouth face off");
                thickOk &= on.Inner < 0.4f * off.Inner;
            }
        }

        t.Check($"mouth{FaceWord}, on the shaft: 1.7 and 2.0 thick are wider than the mouth opens; the lips still go less than 40 % as far into them as with the mouth face off, in mm ({string.Join("; ", thick)})", thickOk);
    }

    private static void MouthByDepth(T t)
    {
        var (world, a, b, plugBody, face) = MouthScene();
        using var keepPlug = plugBody;
        using var keepFace = face;
        MouthGlide(world, face, 0.40f, 0.13f, 1.5f, 60f);
        world.Run(120);
        var (shallowJaw, shallowLid, shallowBrow, shallowDepth) = (Jaw(face), -FaceMoved(face, "j_f_mabup_01_l").Y, FaceMoved(face, "j_f_mmayu_l").Y, a.Plugs[0].Depth);
        MouthGlide(world, face, 0.13f, 0.05f, 1.0f, 60f);
        world.Run(120);
        var (deepJaw, deepLid, deepBrow, deepDepth) = (Jaw(face), -FaceMoved(face, "j_f_mabup_01_l").Y, FaceMoved(face, "j_f_mmayu_l").Y, a.Plugs[0].Depth);
        t.Check($"mouth{FaceWord}, depth: {shallowDepth * 100f:F1} cm in the jaw is {shallowJaw:F1} deg, the lids {Mm(shallowLid)} mm down and the inner brows {Mm(shallowBrow)} mm up; "
                + $"{deepDepth * 100f:F1} cm in {deepJaw:F1} deg ({LinkEngine.MouthJawDeep:F0} deg for the depth, the rest for the plug passing the lips at more of a slant), {Mm(deepLid)} and {Mm(deepBrow)} mm",
            shallowDepth > 0.005f && deepDepth > shallowDepth + 0.04f && deepJaw > shallowJaw + 0.5f && deepJaw < LinkEngine.MouthJawMost + LinkEngine.MouthJawDeep + 0.05f
            && (onGameFace || deepJaw - shallowJaw < LinkEngine.MouthJawDeep + 1.5f)
            && shallowLid > 0.0006f && deepLid > shallowLid && shallowBrow > 0.0006f && deepBrow > shallowBrow && deepLid < 0.00181f && deepBrow < 0.00201f);

        var (world2, a2, b2, plugBody2, face2) = MouthScene();
        using var keepPlug2 = plugBody2;
        using var keepFace2 = face2;
        var (before, beforeGap) = (0f, 0f);
        MouthGlide(world2, face2, 0.40f, 0.155f, 1.5f, 60f, () =>
        {
            var e = MouthOf(b2).Enter;
            if (!e.MouthBetween && a2.Plugs[0].Depth == 0f)
                (before, beforeGap) = (e.Mouth, e.Gap);
        });
        world2.Run(60);
        var (ahead, aheadGap) = (MouthOf(b2).Enter.Mouth, MouthOf(b2).Enter.Gap);
        t.Check($"mouth{FaceWord}, depth: until the tip is between the lips the mouth has no more than begun to open ({before:F2} of it, tip {beforeGap * 1000f:F0} mm off its spot)",
            before <= LinkEngine.MouthAhead + 1e-4f && (onGameFace || before > 0.02f));
        t.Check($"mouth{FaceWord}, depth: with the tip between the lips, {aheadGap * 1000f:F0} mm short of its spot, the mouth is round it ({ahead:F2} of it)",
            a2.Plugs[0].Depth == 0f && MouthOf(b2).Enter.MouthBetween && ahead > 0.9f);

        MouthGlide(world2, face2, 0.155f, 0.09f, 0.5f, 60f);
        world2.Run(60);
        var wasIn = a2.Plugs[0].Depth;
        MouthGlide(world2, face2, 0.09f, 0.155f, 0.5f, 60f);
        world2.Run(60);
        var (between, betweenGap) = (MouthOf(b2).Enter.Mouth, MouthOf(b2).Enter.Gap);
        MouthGlide(world2, face2, 0.155f, 0.30f, 1f, 60f);
        world2.Run(90);
        t.Check($"mouth{FaceWord}, depth: pulled back out from {wasIn * 100f:F1} cm in until the tip is between the lips again, {betweenGap * 1000f:F0} mm short of the spot, the mouth stays round it ({between:F2}); "
                + $"with the plug away it is shut again ({MouthOf(b2).Enter.Mouth:F2})",
            wasIn > 0.02f && a2.Plugs[0].Depth == 0f && between > 0.9f && MouthOf(b2).Enter.Mouth < 0.02f);

        MouthGlide(world2, face2, 0.30f, 0.09f, 1f, 60f);
        world2.Run(60);
        var (left, later, laterGap, clock) = (-1f, -1f, 0f, 0f);
        void Watch()
        {
            clock += 1f / 60f;
            var e = MouthOf(b2).Enter;
            if (left < 0f && a2.Plugs[0].Depth == 0f && !e.MouthBetween)
                left = clock;
            if (left >= 0f && later < 0f && clock >= left + 0.25f)
                (later, laterGap) = (e.Mouth, e.Gap);
        }

        MouthGlide(world2, face2, 0.09f, 0.21f, 0.4f, 60f, Watch);
        for (var k = 0; k < 40; k++)
        {
            world2.Frame(1f / 60f);
            Watch();
        }

        t.Check($"mouth{FaceWord}, depth: pulled out quickly, a quarter of a second after the tip leaves the lips the mouth is mostly shut ({later:F2}, tip {laterGap * 1000f:F0} mm off)",
            left >= 0f && later >= 0f && later < 0.2f);
    }

    private static readonly string[] MadeUpWatched =
        ["j_f_ulip_01_l", "j_f_ulip_02_l", "j_f_uslip_l", "j_f_dlip_01_l", "j_f_dlip_02_l", "j_f_dslip_l", "j_f_lip_l", "j_f_dhoho_l", "j_f_mabup_01_l", "j_f_mmayu_l", "j_f_bero_03"];

    private static readonly string[] GameWatched =
        ["j_f_ulip_01_l", "j_f_ulip_02_l", "j_f_umlip_02_l", "j_f_uslip_l", "j_f_dlip_01_l", "j_f_dlip_02_l", "j_f_dmlip_02_l", "j_f_dslip_l", "j_f_dhoho_l", "j_f_mabup_01_l", "j_f_mmayu_l", "j_f_bero_03"];

    /// <summary> The face bones the smoothness checks watch on the face they play on. </summary>
    private static string[] MouthWatched => onGameFace ? GameWatched : MadeUpWatched;

    private static void MouthSmooth(T t)
    {
        var rows = new List<(float Fps, float Speed, float Kick, string Where, string KickWhere, float JawSpeed, float Hollow, float Cheek, float HollowOut, float HollowIn, int Gone, bool Untouched)>();
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            var dt = 1f / fps;
            var (world, a, b, plugBody, face) = MouthScene(1.2f);
            using var keepPlug = plugBody;
            using var keepFace = face;
            var last = new Dictionary<string, (Vector3 Off, Vector3 Velocity)>();
            float speed = 0f, kick = 0f, jawSpeed = 0f, lastJaw = 0f, hollow = 0f, cheek = 0f, hollowOut = 0f, hollowIn = 0f;
            var (where, kickWhere) = (string.Empty, string.Empty);
            var frames = 0;
            void Sample()
            {
                foreach (var name in MouthWatched)
                {
                    var off = FaceMoved(face, name);
                    if (last.TryGetValue(name, out var was))
                    {
                        var velocity = (off - was.Off) / dt;
                        if (velocity.Length() > speed)
                            (speed, where) = (velocity.Length(), $"{name} at {frames * dt:F2} s");
                        if (frames > 1 && (velocity - was.Velocity).Length() / dt > kick)
                            (kick, kickWhere) = ((velocity - was.Velocity).Length() / dt, $"{name} at {frames * dt:F2} s");
                        last[name] = (off, velocity);
                    }
                    else
                    {
                        last[name] = (off, Vector3.Zero);
                    }
                }

                var jaw = Jaw(face);
                jawSpeed = MathF.Max(jawSpeed, MathF.Abs(jaw - lastJaw) / dt);
                lastJaw = jaw;
                frames++;
            }

            MouthGlide(world, face, 0.40f, 0.09f, 1.5f, fps, Sample);
            for (var k = 0; k < (int)fps; k++)
            {
                world.Frame(dt);
                Sample();
            }

            var strokes = (int)(4f * fps);
            for (var k = 1; k <= strokes; k++)
            {
                var phase = k * dt;
                face.Place(FaceMouthAt(0.09f + 0.04f * 0.5f * (1f - MathF.Cos(2f * MathF.PI * phase))), 180f, 1f);
                world.Frame(dt);
                Sample();
                var e = MouthOf(b).Enter;
                hollow = MathF.Max(hollow, e.Hollow);
                cheek = MathF.Max(cheek, -FaceMoved(face, "j_f_dhoho_l").X);
                if (MathF.Sin(2f * MathF.PI * phase) > 0f)
                    hollowOut += e.Hollow / (0.5f * strokes);
                else
                    hollowIn += e.Hollow / (0.5f * strokes);
            }

            MouthGlide(world, face, 0.09f, 0.40f, 1.0f, fps, Sample);
            var gone = 0;
            while ((MouthOf(b).Enter.Mouth > 0f || MouthOf(b).Enter.Open > 0f || MouthOf(b).Enter.Hollow > 0f) && gone++ < 5 * fps)
            {
                world.Frame(dt);
                Sample();
            }

            world.Run(3, dt);
            rows.Add((fps, speed, kick, where, kickWhere, jawSpeed, hollow, cheek, hollowOut, hollowIn, gone, face.PoseIsUntouched(out _)));
        }

        var text = string.Join("; ", rows.Select(r => $"{r.Fps:F0} fps: fastest {r.Speed * 100f:F1} cm/s ({r.Where}), quickest change {r.Kick:F1} m/s2 ({r.KickWhere}), jaw {r.JawSpeed:F0} deg/s"));
        t.Check($"mouth{FaceWord}, smooth: no face bone jumps, at any frame rate ({text})",
            rows.All(r => r.Speed < 0.3f && r.JawSpeed < 160f && r.Kick < 6f) && rows.Max(r => r.Speed) < 1.35f * rows.Min(r => r.Speed) + 0.01f
                                                                                 && rows.Max(r => r.Kick) < 1.5f * rows.Min(r => r.Kick));
        t.Check($"mouth{FaceWord}, smooth: the cheeks stay drawn in a little while the plug is in and draw in further as it draws back (at most {string.Join(", ", rows.Select(r => $"{r.Hollow:F2}, {Mm(r.Cheek)} mm in"))}; "
                + $"on average {string.Join(", ", rows.Select(r => $"{r.HollowOut:F2} on the way out, {r.HollowIn:F2} on the way in"))})",
            rows.All(r => r.Hollow > 0.5f && r.Cheek > 0.0012f && r.Cheek < LinkEngine.CheekIn * 1.01f && r.HollowOut > 0.4f && r.HollowIn > 0.5f * LinkEngine.SuckRest && r.HollowIn < 0.8f * r.HollowOut));
        t.Check($"mouth{FaceWord}, out: it is all gone again within {string.Join(", ", rows.Select(r => $"{r.Gone / r.Fps:F2} s"))} and nothing is left in the bones",
            rows.All(r => r.Gone < 2.5f * r.Fps && r.Untouched));
    }

    private static readonly string[] MadeUpOwned = ["j_f_ulip_01_l", "j_f_ulip_02_l", "j_f_uslip_l", "j_f_dlip_01_l", "j_f_dlip_02_l", "j_f_dslip_l", "j_f_lip_l", "j_f_hoho_l", "j_f_dhoho_l"];

    /// <summary> The bones that are the mouth face's while the mouth is full: on the game's face every lip bone, bone by bone, and the cheeks. </summary>
    private static string[] MouthOwned => onGameFace ? GameLips.Append("j_f_hoho_l").Append("j_f_dhoho_l").ToArray() : MadeUpOwned;

    private static readonly string[] EyesOwned = ["j_f_mabup_01_l", "j_f_mabdn_01_l", "j_f_mayu_l", "j_f_mmayu_l", "j_f_mabup_01_r", "j_f_mmayu_r"];

    private static readonly string[] Tongue = ["j_f_bero_01", "j_f_bero_02", "j_f_bero_03"];

    /// <summary> What one run left in the face: the jaw's turn, the lips and cheeks and the eyes against the face, and the tongue against the jaw. </summary>
    private sealed record FaceShot(float Jaw, Vector3[] Mouth, Vector3[] Eyes, float EyeTurn, Vector3[] Tongue, float Shows, float Face, float Peak);

    private static FaceShot Shoot(FakeCharacter face, Member b)
    {
        Vector3 AgainstJaw(string bone)
        {
            var jaw = face.Now("j_f_ago", 1);
            var rest = face.Rest("j_f_ago");
            var now = Vector3.Transform(face.Now(bone, 1).Pos - jaw.Pos, Quaternion.Conjugate(jaw.Rot));
            return now - Vector3.Transform(face.Rest(bone).Pos - rest.Pos, Quaternion.Conjugate(rest.Rot));
        }

        return new FaceShot(Jaw(face), MouthOwned.Select(n => FaceMoved(face, n)).ToArray(), EyesOwned.Select(n => FaceMoved(face, n)).ToArray(),
            TurnedAgainst(face, "j_f_eye_l", "j_f_face", 1), Tongue.Select(AgainstJaw).ToArray(), MouthOf(b).Enter.Mouth, b.React.Face, b.React.Peak);
    }

    private static float Apart(Vector3[] x, Vector3[] y) => x.Zip(y).Max(p => Vector3.Distance(p.First, p.Second));

    /// <summary> Brio with a plug in his mouth, set up as asked; <paramref name="peak"/> hands him the face of a climax at full, as intimate mode does. </summary>
    private static FaceShot MouthRun(Action<CharacterSetup> setUp, bool peak = false, bool excited = false)
    {
        var (world, a, b, plugBody, face) = MouthScene(1f, s =>
        {
            setUp(s);
            s.Excited = excited;
        });
        using var keepPlug = plugBody;
        using var keepFace = face;
        void Each()
        {
            if (peak)
                b.Climax = new ClimaxBody { Face = 1f, Level = 0.5f, Shown = 1f };
        }

        MouthGlide(world, face, 0.40f, 0.09f, 1.5f, 60f, Each);
        for (var k = 0; k < 150; k++)
        {
            Each();
            world.Frame();
        }

        return Shoot(face, b);
    }

    private static void MouthOwnership(T t)
    {
        var plain = MouthRun(_ => { });
        var gasp = MouthRun(s => s.Expression = "gasp");
        var peak = MouthRun(s => s.Expression = "gasp", peak: true);
        var dazed = MouthRun(s => s.Expression = "dazed");
        var bite = MouthRun(s => s.Expression = "bite");
        var gaspOff = MouthRun(s => (s.Expression, s.MouthFace) = ("gasp", false));
        var plainOff = MouthRun(s => s.MouthFace = false);
        var peakOff = MouthRun(s => (s.Expression, s.MouthFace) = ("gasp", false), peak: true);
        var dazedOff = MouthRun(s => (s.Expression, s.MouthFace) = ("dazed", false));

        t.Check($"mouth{FaceWord}, whose: the jaw, lips and cheeks are the mouth face's alone, bone by bone ({MouthOwned.Length} bones): the same with no face, gasping, gasping in a climax, dazed and biting the lip "
                + $"(jaw {plain.Jaw:F2}, {gasp.Jaw:F2}, {peak.Jaw:F2}, {dazed.Jaw:F2}, {bite.Jaw:F2} deg; lips at most {Mm(new[] { gasp, peak, dazed, bite }.Max(s => Apart(s.Mouth, plain.Mouth)))} mm apart)",
            new[] { gasp, peak, dazed, bite }.All(s => MathF.Abs(s.Jaw - plain.Jaw) < 0.01f && Apart(s.Mouth, plain.Mouth) < 5e-6f) && plain.Shows > 0.99f && bite.Face > 0.6f);
        t.Check($"mouth{FaceWord}, whose: switched off, the chosen face opens the jaw on top as before ({gaspOff.Jaw:F1} deg against {plainOff.Jaw:F1} with no face chosen)",
            gaspOff.Jaw > plainOff.Jaw + 7f && gaspOff.Shows == 0f && plainOff.Shows == 0f);
        var expected = new[] { 0.0012f, -0.0006f, 0.0025f, 0.0028f, 0.0012f, 0.0028f }.Select(y => new Vector3(0f, y * gasp.Face, 0f)).ToArray();
        t.Check($"mouth{FaceWord}, whose: the eyes and brows are the chosen face's alone ({gasp.Face:F2} of it: lids {Mm(gasp.Eyes[0].Y)} mm up, {Mm(Apart(gasp.Eyes, expected) * 1000f)} um off)",
            Apart(gasp.Eyes, expected) < 1e-6f && gasp.Face > 0.6f);
        t.Check($"mouth{FaceWord}, whose: and in a climax the climax face's over it, as with the mouth face off (eyes {peak.EyeTurn:F1} deg up, {Mm(Apart(peak.Eyes, peakOff.Eyes))} mm apart)",
            Apart(peak.Eyes, peakOff.Eyes) < 1e-6f && MathF.Abs(peak.EyeTurn - peakOff.EyeTurn) < 0.01f && peak.EyeTurn > 9f);
        t.Check($"mouth{FaceWord}, whose: with no face chosen the mouth face softens the eyes ({Mm(-plain.Eyes[0].Y)} mm) and lifts the inner brows ({Mm(plain.Eyes[3].Y)} mm)",
            -plain.Eyes[0].Y > 0.0008f && plain.Eyes[3].Y > 0.0008f && -plain.Eyes[0].Y < 0.0019f);
        t.Check($"mouth{FaceWord}, whose: the tongue is nobody's here: dazed, it stays in the mouth ({Mm(dazed.Tongue.Max(v => v.Length()))} mm against the jaw), where with the mouth face off it comes out ({Mm(dazedOff.Tongue.Max(v => v.Length()))} mm)",
            dazed.Tongue.All(v => v.Length() < 1e-6f) && plain.Tongue.All(v => v.Length() < 1e-6f) && dazedOff.Tongue.Max(v => v.Length()) > 0.003f);

        {
            var (shakeWorld, _, shaker, plugBody, face) = MouthScene(1f, s => (s.Excited, s.ExcitedStrength) = (true, 2f));
            using var keepPlug = plugBody;
            using var keepFace = face;
            var most = 0f;
            for (var k = 0; k < 150; k++)
            {
                shaker.Sensitive = 1f;
                shakeWorld.Frame();
                most = MathF.Max(most, FaceMost(face));
            }

            t.Check($"mouth{FaceWord}, whose: trembling ({shaker.React.Excite:F2}) moves no bone of the face ({most * 1000f:F4} mm at the most)", shaker.React.Excite > 0.5f && most < 1e-6f);
        }

        if (onGameFace)
            return;

        using var tongueBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var body = FaceBody(new Vector3(0, 0, 0.198f), 180f);
        var (world, a, b) = Scene(tongueBody, body, setup =>
        {
            PartTemplates.Set(setup, PartTemplates.Mouth, true);
            setup.Reacts = false;
        });
        PartTemplates.Set(a.Setup, PartTemplates.Plug, false);
        PartTemplates.Set(a.Setup, PartTemplates.Tongue, true);
        world.Run(180);
        var tongue = a.Plugs.FirstOrDefault(p => p.Weight > 0f);
        t.Check($"mouth{FaceWord}, whose: a tongue {(tongue?.Depth ?? 0f) * 1000f:F0} mm in the mouth makes no mouth face, the jaw drops {Jaw(body):F1} deg as before",
            tongue is { Depth: > 0f } && ReferenceEquals(tongue.Target, MouthOf(b)) && MouthOf(b).Enter.Mouth == 0f && FaceMoved(body, "j_f_ulip_01_l").Length() < 1e-7f && Jaw(body) is > 1f and < LinkEngine.JawMost * 0.6f);
    }

    private static SocketSetup MouthSetup(CharacterSetup setup) => setup.Sockets!.First(s => s.Template == PartTemplates.Mouth);

    private static void MouthSwitchOff(T t)
    {
        var (world, a, b, plugBody, face) = MouthScene(1.2f, s => s.MouthFace = false);
        using var keepPlug = plugBody;
        using var keepFace = face;
        world.Frame();
        var socket = MouthOf(b);
        float worstJaw = 0f, mostJaw = 0f, worstLip = 0f, most = 0f;
        void Frame()
        {
            var e = socket.Enter;
            var level = e.Open * e.DriveMix * socket.Weight;
            var want = level > 1e-4f ? LinkEngine.JawMost * level * Math.Clamp(e.Girth, 0.6f, 1.5f) : 0f;
            world.Frame();
            worstJaw = MathF.Max(worstJaw, MathF.Abs(Jaw(face) - want));
            mostJaw = MathF.Max(mostJaw, Jaw(face));
            most = MathF.Max(most, e.Mouth + e.Hollow);
            foreach (var name in new[] { "j_f_ulip_01_l", "j_f_uslip_l", "j_f_lip_l", "j_f_hoho_l", "j_f_dhoho_l", "j_f_mabup_01_l", "j_f_mmayu_l" }.Where(n => face.Partials[1].IndexOf(n) >= 0))
                worstLip = MathF.Max(worstLip, FaceMoved(face, name).Length());
        }

        face.Place(FaceMouthAt(0.40f), 180f, 1f);
        for (var k = 1; k <= 90; k++)
        {
            face.Place(FaceMouthAt(0.40f + (0.09f - 0.40f) * DeformMath.SmoothStep(0f, 1f, k / 90f)), 180f, 1f);
            Frame();
        }

        for (var k = 0; k < 240; k++)
        {
            face.Place(FaceMouthAt(0.09f + 0.015f * (1f - MathF.Cos(2f * MathF.PI * k / 60f))), 180f, 1f);
            Frame();
        }

        face.Place(FaceMouthAt(0.40f), 180f, 1f);
        for (var k = 0; k < 150; k++)
            Frame();

        t.Check($"mouth{FaceWord}, off: switched off, only the jaw moves, exactly as before (at most {worstJaw:F4} deg off what it was, {mostJaw:F1} deg at the most; the rest {worstLip * 1000f:F4} mm; the mouth face {most:F2})",
            worstJaw < 0.001f && mostJaw > 10f && worstLip < 1e-7f && most == 0f && face.PoseIsUntouched(out _));
    }

    private static void MouthNeedsAdult(T t)
    {
        foreach (var why in new[] { "adult content off", "a body that takes no part" })
        {
            var (world, a, b, plugBody, face) = MouthScene(1f, s => s.Expression = "gasp");
            using var keepPlug = plugBody;
            using var keepFace = face;
            world.Engine.AllowAdult = why != "adult content off";
            b.NoAdult = why == "a body that takes no part";
            var still = true;
            MouthGlide(world, face, 0.40f, 0.09f, 1.5f, 60f, () => still &= face.PoseIsUntouched(out _) && MouthOf(b).Enter.Mouth == 0f);
            for (var k = 0; k < 120; k++)
            {
                world.Frame();
                still &= face.PoseIsUntouched(out _) && MouthOf(b).Enter.Mouth == 0f;
            }

            t.Check($"mouth{FaceWord}, adult: with {why}, nothing of the mouth face, nothing in the face at all", still);
        }
    }

    private static void MouthFailsSafe(T t)
    {
        {
            var (world, a, b, plugBody, face) = MouthScene(lips: false);
            using var keepPlug = plugBody;
            using var keepFace = face;
            MouthGlide(world, face, 0.40f, 0.09f, 1.5f, 60f);
            world.Run(90);
            t.Check($"mouth{FaceWord}, missing bones: a face without lip bones opens its jaw ({Jaw(face):F1} deg) and moves nothing else of the mouth, the log says so",
                MouthOf(b).Enter.Mouth > 0.99f && Jaw(face) > LinkEngine.JawMost * LinkEngine.MouthJawLeast * 0.9f && FaceMoved(face, "j_f_hoho_l").Length() < 1e-7f
                && world.Notes.Any(n => n.Contains("no lip bones on this face, only the jaw", StringComparison.Ordinal)));
        }

        {
            var (world, a, b, plugBody, face) = MouthScene(jaw: false);
            using var keepPlug = plugBody;
            using var keepFace = face;
            MouthGlide(world, face, 0.40f, 0.09f, 1.5f, 60f);
            world.Run(90);
            var up = FaceMoved(face, "j_f_ulip_01_l").Y;
            var down = -FaceMoved(face, "j_f_dlip_01_l").Y;
            t.Check($"mouth{FaceWord}, missing bones: a face without a jaw still parts its lips round the plug ({Mm(up)} mm up, {Mm(down)} mm down)",
                a.Plugs[0].Depth > 0.02f && up > 0.002f && down > 0.002f && up <= LinkEngine.UpperLipMost + 1e-5f && down <= LinkEngine.LowerLipMost + 1e-5f);
        }

        {
            var places = new List<Vector3[]>();
            foreach (var onJaw in new[] { true, false })
            {
                var (world, a, b, plugBody, face) = MouthScene(lowerOnJaw: onJaw);
                using var keepPlug = plugBody;
                using var keepFace = face;
                MouthGlide(world, face, 0.40f, 0.09f, 1.5f, 60f);
                world.Run(90);
                places.Add(new[] { "j_f_dlip_01_l", "j_f_dlip_02_r", "j_f_dslip_l" }.Select(n => face.Now(n, 1).Pos).ToArray());
            }

            t.Check($"mouth{FaceWord}, missing bones: lower lips that do not hang on the jaw go where they would if they did ({Apart(places[0], places[1]) * 1e6f:F1} um apart)", Apart(places[0], places[1]) < 2e-6f);
        }

        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = RueBody(MouthAt(0.40f), 180f);
            var world = new World { Reactions = true };
            var a = world.Add(plugBody, "Aria");
            var b = world.Add(body, "Brio");
            PartTemplates.Set(b.Setup, PartTemplates.Mouth, true);
            b.Setup.Reacts = false;
            Glide(world, body, MouthAt, 0.40f, 0.10f, 1.5f);
            world.Run(90);
            var finite = body.Partials[1].Bones.All(bone => float.IsFinite(body.Now(bone.Name, 1).Pos.Length()));
            var wildest = body.Partials[1].Bones.Where(x => x.Name.StartsWith("j_f_", StringComparison.Ordinal)).MaxBy(x => FaceOff(body, x.Name))!.Name;
            t.Check($"mouth{FaceWord}, missing bones: a face with some of the lips moves those ({Mm(FaceMoved(body, "j_f_ulip_01_l").Length())} mm) and nothing goes wild (at most {Mm(FaceMost(body))} mm, {wildest}; mouth face {MouthOf(b).Enter.Mouth:F2})",
                MouthOf(b).Enter.Mouth > 0.99f && finite && FaceMoved(body, "j_f_ulip_01_l").Length() > 0.0005f && FaceMoved(body, "j_f_ulip_01_l").Length() < LinkEngine.UpperLipMost + LinkEngine.LipsForward + 1e-5f && FaceMost(body) < 0.05f);
        }
    }

    /// <summary> The face bones of the game's face skeletons the mouth face may use, as the game names them. </summary>
    private static readonly HashSet<string> RealFaceBones =
    [
        "j_f_ago", "j_f_bero_01", "j_f_bero_02", "j_f_bero_03", "j_f_hoho_l", "j_f_hoho_r", "j_f_dhoho_l", "j_f_dhoho_r", "j_f_shoho_l", "j_f_shoho_r",
        "j_f_ulip_01_l", "j_f_ulip_01_r", "j_f_ulip_02_l", "j_f_ulip_02_r", "j_f_umlip_01_l", "j_f_umlip_01_r", "j_f_umlip_02_l", "j_f_umlip_02_r",
        "j_f_dlip_01_l", "j_f_dlip_01_r", "j_f_dlip_02_l", "j_f_dlip_02_r", "j_f_dmlip_01_l", "j_f_dmlip_01_r", "j_f_dmlip_02_l", "j_f_dmlip_02_r",
        "j_f_uslip_l", "j_f_uslip_r", "j_f_dslip_l", "j_f_dslip_r", "j_f_lip_l", "j_f_lip_r", "j_f_ulip_a", "j_f_ulip_b", "j_f_dlip_a", "j_f_dlip_b",
        "j_f_eye_l", "j_f_eye_r", "j_f_mab_l", "j_f_mab_r", "j_f_mabup_01_l", "j_f_mabup_01_r", "j_f_mabdn_01_l", "j_f_mabdn_01_r",
        "j_f_mayu_l", "j_f_mayu_r", "j_f_mmayu_l", "j_f_mmayu_r",
    ];

    private static void MouthNames(T t)
    {
        static IEnumerable<string> Sides(string bone) => bone.Contains("{s}", StringComparison.Ordinal) ? [bone.Replace("{s}", "l"), bone.Replace("{s}", "r")] : [bone];
        var used = LinkEngine.UpperLips.Concat(LinkEngine.LowerLips).Concat(LinkEngine.Corners).Concat(LinkEngine.LowerCheeks).Concat(LinkEngine.Cheeks)
            .Concat(LinkEngine.MouthEyes.Moves.SelectMany(m => Sides(m.Bone))).ToList();
        var faces = Expressions.All.Append(Expressions.PeakTaking).Append(Expressions.PeakGiving).SelectMany(x => x.Moves).SelectMany(m => Sides(m.Bone)).ToHashSet();
        var unknown = used.Where(n => !RealFaceBones.Contains(n)).ToList();
        t.Check($"mouth{FaceWord}, names: every bone the mouth face uses is named as on the game's faces ({used.Count} names{(unknown.Count > 0 ? ", not: " + string.Join(", ", unknown) : string.Empty)})", unknown.Count == 0);
        t.Check("mouth, names: and the eyes and brows are the very bones the chosen faces use", LinkEngine.MouthEyes.Moves.SelectMany(m => Sides(m.Bone)).All(faces.Contains));
        t.Check("mouth, names: the jaw, lips and tongue are told from the rest by name", used.Where(n => n.Contains("lip", StringComparison.Ordinal)).All(LinkEngine.IsMouthBone)
            && LinkEngine.IsMouthBone("j_f_ago") && LinkEngine.IsMouthBone("j_f_bero_01") && !LinkEngine.IsMouthBone("j_f_mabup_01_l") && !LinkEngine.IsMouthBone("j_f_hoho_l"));
    }

    private static void MouthTravels(T t)
    {
        var mine = CharacterSetup.CreateDefault("Me");
        var plain = Encoding.UTF8.GetString(JsonOf(ShareCode.EncodeForPairs(mine)));
        t.Check("mouth, settings: a new setup has the mouth face on, and its code says nothing of it, as before", mine.MouthFace && !plain.Contains("MouthFace", StringComparison.Ordinal)
            && !Encoding.UTF8.GetString(JsonOf(ShareCode.Encode(mine))).Contains("MouthFace", StringComparison.Ordinal));

        mine.MouthFace = false;
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine), out var sent, out _);
        t.Check("mouth, settings: switched off, a pair gets it off", ok && !sent.MouthFace);
        ok = ShareCode.TryDecode(ShareCode.Encode(mine), out var copied, out _);
        t.Check("mouth, settings: and so does a code copied by hand", ok && !copied.MouthFace);
        ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine, adult: false), out var everyday, out _);
        t.Check("mouth, settings: with adult content off it does not go out: the code is as a new setup's",
            ok && everyday.MouthFace && !Encoding.UTF8.GetString(JsonOf(ShareCode.EncodeForPairs(mine, adult: false))).Contains("MouthFace", StringComparison.Ordinal));

        var leans = CharacterSetup.CreateDefault("Me");
        var quiet = !leans.MouthLean && !Encoding.UTF8.GetString(JsonOf(ShareCode.EncodeForPairs(leans))).Contains("MouthLean", StringComparison.Ordinal)
                    && !Encoding.UTF8.GetString(JsonOf(ShareCode.Encode(leans))).Contains("MouthLean", StringComparison.Ordinal);
        leans.MouthLean = true;
        var toPair = ShareCode.TryDecode(ShareCode.EncodeForPairs(leans), out var leanSent, out _) && leanSent.MouthLean;
        var toCode = ShareCode.TryDecode(ShareCode.Encode(leans), out var leanCopied, out _) && leanCopied.MouthLean;
        var toEveryday = ShareCode.TryDecode(ShareCode.EncodeForPairs(leans, adult: false), out var leanEveryday, out _) && !leanEveryday.MouthLean;
        t.Check("mouth, settings: \"Head leans in\" is off in a new setup and its code says nothing of it; switched on, a pair and a copied code get it on; with adult content off it does not go out",
            quiet && toPair && toCode && toEveryday);

        var old = Strip(ShareCode.EncodeForPairs(mine), "MouthFace");
        ok = ShareCode.TryDecode(old, out var before, out _);
        t.Check("mouth, settings: a setup from before it has the mouth face on", ok && before.MouthFace);

        SetupOf019? read = null;
        string? problem = null;
        try
        {
            read = JsonSerializer.Deserialize<SetupOf019>(JsonOf(ShareCode.EncodeForPairs(mine)), new JsonSerializerOptions { IncludeFields = true });
        }
        catch (JsonException e)
        {
            problem = e.Message;
        }

        t.Check($"mouth{FaceWord}, settings: an older Entwine skips it and reads the rest ({problem ?? "no complaint"})", read is { Reacts: true } && read.Sockets is { Count: 2 });

        var (world, a, b, plugBody, face) = MouthScene(1f);
        using var keepPlug = plugBody;
        using var keepFace = face;
        PartTemplates.Set(sent, PartTemplates.Mouth, true);
        sent.Reacts = false;
        b.Setup = sent;
        b.Kin = Kin.Pair;
        MouthGlide(world, face, 0.40f, 0.09f, 1.5f, 60f);
        world.Run(90);
        t.Check($"mouth{FaceWord}, settings: a pair's body with it off makes no mouth face on this screen, the jaw opens as before ({Jaw(face):F1} deg)",
            MouthOf(b).Enter.Mouth == 0f && FaceMoved(face, "j_f_ulip_01_l").Length() < 1e-7f && Jaw(face) > 8f);
    }

    /// <summary> The face bones of a <see cref="FaceBody"/> with nothing in the mouth, with a thin, a usual and a thick plug in it, and with the usual one drawing back. </summary>
    public static void DrawMouth(string folder, string word)
    {
        Directory.CreateDirectory(folder);
        const int cell = 280, top = 24;
        var states = new (string Label, float Girth, bool In, bool Back)[]
            { ("nothing in", 1f, false, false), ("thin 0.8", 0.8f, true, false), ("usual 1.0", 1f, true, false), ("thick 1.4", 1.4f, true, false), ("usual, drawing back", 1f, true, true) };

        var views = new (string Name, float Scale, Vector3 Middle, bool Side)[]
            { ("mouth, front", 4500f, new Vector3(0f, MouthLine - 0.008f, 0f), false), ("face, front", 1800f, new Vector3(0f, 1.455f, 0f), false), ("face, side", 1800f, new Vector3(0f, 1.455f, 0.06f), true) };
        var width = cell * states.Length;
        var height = top + cell * views.Length;
        var rgb = new byte[width * height * 3];
        Array.Fill(rgb, (byte)24);
        var png = typeof(HandPicture).GetMethod("Png", BindingFlags.NonPublic | BindingFlags.Static)!;
        var text = typeof(HandPicture).GetMethod("Text", BindingFlags.NonPublic | BindingFlags.Static)!;
        void Say(int x, int y, string words, (byte, byte, byte) colour) => text.Invoke(null, [rgb, width, x, y, words.ToUpperInvariant(), colour]);

        var (clipX, clipY) = (0, 0);
        void Dot(int x, int y, int r, (byte R, byte G, byte B) c)
        {
            for (var dy = -r; dy <= r; dy++)
            {
                for (var dx = -r; dx <= r; dx++)
                {
                    var (px, py) = (x + dx, y + dy);
                    if (dx * dx + dy * dy <= r * r && px >= clipX + 1 && px < clipX + cell - 1 && py >= clipY + 1 && py < clipY + cell - 1)
                        (rgb[(py * width + px) * 3], rgb[(py * width + px) * 3 + 1], rgb[(py * width + px) * 3 + 2]) = c;
                }
            }
        }

        void Line(float x0, float y0, float x1, float y1, (byte, byte, byte) c)
        {
            var steps = (int)Math.Min(MathF.Max(MathF.Abs(x1 - x0), MathF.Abs(y1 - y0)) + 1, 4000f);
            for (var k = 0; k <= steps; k++)
                Dot((int)(x0 + (x1 - x0) * k / steps), (int)(y0 + (y1 - y0) * k / steps), 0, c);
        }

        string[] upperLine = ["j_f_lip_r", "j_f_uslip_r", "j_f_ulip_02_r", "j_f_ulip_01_r", "j_f_ulip_01_l", "j_f_ulip_02_l", "j_f_uslip_l", "j_f_lip_l"];
        string[] lowerLine = ["j_f_lip_r", "j_f_dslip_r", "j_f_dlip_02_r", "j_f_dlip_01_r", "j_f_dlip_01_l", "j_f_dlip_02_l", "j_f_dslip_l", "j_f_lip_l"];
        for (var c = 0; c < states.Length; c++)
        {
            var (label, girth, inside, back) = states[c];
            var (world, a, b, plugBody, face) = MouthScene(girth);
            using var keepPlug = plugBody;
            using var keepFace = face;
            if (inside)
                MouthGlide(world, face, 0.40f, 0.09f, 1.5f, 60f);
            world.Run(120);
            if (back)
                MouthGlide(world, face, 0.09f, 0.12f, 0.35f, 60f);
            var (middle, radius) = inside ? ShaftAtLips(a, b, face) : (Vector3.Zero, 0f);
            (clipX, clipY) = (c * cell, 0);
            Say(c * cell + 8, 4, label, (230, 230, 230));
            Say(c * cell + 8, 13, $"jaw {Jaw(face):F1} deg  cheeks {MouthOf(b).Enter.Hollow:F2}", (170, 170, 170));

            for (var v = 0; v < views.Length; v++)
            {
                var (name, scale, centre, side) = views[v];
                (clipX, clipY) = (c * cell, top + v * cell);
                var (ox, oy) = (clipX + cell / 2, clipY + cell / 2);

                (float X, float Y) At(Vector3 p) => (ox + (side ? p.Z - centre.Z : p.X - centre.X) * scale, oy - (p.Y - centre.Y) * scale);
                for (var x = clipX; x < clipX + cell; x++)
                    Dot(x, clipY + 1, 0, (60, 60, 60));
                Say(clipX + 8, clipY + 6, name, (130, 130, 130));
                if (inside)
                {
                    var (sx, sy) = At(middle);
                    if (!side)
                    {
                        for (var k = 0; k < 720; k++)
                            Dot((int)(sx + MathF.Cos(k * MathF.PI / 360f) * radius * scale), (int)(sy + MathF.Sin(k * MathF.PI / 360f) * radius * scale), 0, (240, 150, 60));
                    }
                    else
                    {
                        Line(sx - 0.05f * scale, sy - radius * scale, sx + 0.05f * scale, sy - radius * scale, (240, 150, 60));
                        Line(sx - 0.05f * scale, sy + radius * scale, sx + 0.05f * scale, sy + radius * scale, (240, 150, 60));
                    }
                }

                foreach (var line in new[] { upperLine, lowerLine })
                {
                    for (var k = 0; k + 1 < line.Length; k++)
                    {
                        var (p, q) = (At(face.Now(line[k], 1).Pos), At(face.Now(line[k + 1], 1).Pos));
                        Line(p.X, p.Y, q.X, q.Y, (200, 120, 160));
                    }
                }

                var jawAt = At(face.Now("j_f_ago", 1).Pos);
                foreach (var lip in new[] { "j_f_dlip_01_l", "j_f_bero_03" })
                {
                    var to = At(face.Now(lip, 1).Pos);
                    Line(jawAt.X, jawAt.Y, to.X, to.Y, (120, 110, 60));
                }

                foreach (var bone in face.Partials[1].Bones.Where(x => x.Name.StartsWith("j_f_", StringComparison.Ordinal) && x.Name != "j_f_face"))
                {
                    var rest = At(bone.Pos);
                    var now = At(face.Now(bone.Name, 1).Pos);
                    Dot((int)rest.X, (int)rest.Y, 2, (90, 90, 90));
                    var colour = bone.Name.Contains("lip", StringComparison.Ordinal) ? ((byte)255, (byte)120, (byte)170) : bone.Name.Contains("bero", StringComparison.Ordinal) ? ((byte)255, (byte)80, (byte)80)
                        : bone.Name.Contains("hoho", StringComparison.Ordinal) ? ((byte)120, (byte)200, (byte)255) : bone.Name == "j_f_ago" ? ((byte)255, (byte)230, (byte)90) : ((byte)170, (byte)230, (byte)140);
                    Dot((int)now.X, (int)now.Y, 3, colour);
                }
            }
        }

        var path = Path.Combine(folder, $"mouth-face-{word}.png");
        File.WriteAllBytes(path, (byte[])png.Invoke(null, [width, height, rgb])!);
        Console.WriteLine(path);
    }
}
