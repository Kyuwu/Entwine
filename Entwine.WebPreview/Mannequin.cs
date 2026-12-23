using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Tests;

namespace Entwine.WebPreview;

/// <summary> The made-up body on the stage: a skeleton with the game's bone names, which is all the page draws, and a skin round it nobody sees:
/// what the engine's hands land on and what a click between the bones hits. No game file is in it. </summary>
internal static class Mannequin
{
    /// <summary> One point of the skin: where at rest, the way it faces, and up to four bones that carry it. </summary>
    public struct Vertex
    {
        public Vector3 At, Out;
        public byte B0, B1, B2, B3;
        public float W0, W1, W2, W3;
    }

    /// <summary> The skeleton as the offline tests have it (<see cref="FakeCharacter.Soft"/>), without its bones for adults, with ears and a longer tail. </summary>
    public static FakeCharacter Skeleton()
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.90f, 0)
            .Add("j_kosi", 1, 0, 0.90f, 0)
            .Add("j_sebo_a", 1, 0, 1.00f, 0)
            .Add("j_sebo_b", 3, 0, 1.12f, 0)
            .Add("j_sebo_c", 4, 0, 1.24f, 0)
            .Add("j_kubi", 5, 0, 1.30f, 0)
            .Add("j_kao", 6, 0, 1.40f, 0);
        FakeCharacter.AddArms(main, "j_sebo_c");
        var hips = main.IndexOf("j_kosi");
        foreach (var (side, sign) in new[] { ("r", -1f), ("l", 1f) })
        {
            main.Add($"j_asi_a_{side}", hips, sign * 0.09f, 0.86f, 0f);
            main.Add($"j_asi_b_{side}", main.Bones.Count - 1, sign * 0.10f, 0.48f, 0.01f);
            main.Add($"j_asi_c_{side}", main.Bones.Count - 1, sign * 0.10f, 0.46f, 0.0f);
            main.Add($"j_asi_d_{side}", main.Bones.Count - 1, sign * 0.10f, 0.08f, -0.01f);
            main.Add($"j_asi_e_{side}", main.Bones.Count - 1, sign * 0.10f, 0.01f, 0.08f);
        }

        main.Add("n_sippo_a", hips, 0, 0.90f, -0.085f);
        for (var k = 1; k < 5; k++)
            main.Add($"n_sippo_{(char)('a' + k)}", main.Bones.Count - 1, 0, 0.90f - 0.045f * k, -0.085f - 0.075f * k);

        var face = FakeCharacter.Face(main);
        var skull = face.IndexOf("j_f_face");
        face.Add("j_mimi_l", skull, 0.055f, 1.565f, 0f).Add("j_mimi_r", skull, -0.055f, 1.565f, 0f);
        return new FakeCharacter(Vector3.Zero, 0f, 1f, main, face, FakeCharacter.Hair(main));
    }

    /// <summary> The names of all its bones, each once. </summary>
    public static string[] Names()
    {
        using var body = Skeleton();
        return [.. body.Partials.SelectMany(p => p.Bones).Select(b => b.Name).Distinct()];
    }

    // ---- the shape ------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> A round piece of the body between two points, thicker at one end than at the other, flattened by <see cref="Flat"/> (how much each axis counts). </summary>
    private readonly record struct Piece(Vector3 A, Vector3 B, float Ra, float Rb, Vector3 Flat, float Blend)
    {
        public float Off(Vector3 p)
        {
            var a = (p - A) * Flat;
            var line = (B - A) * Flat;
            var length = line.LengthSquared();
            var t = length < 1e-10f ? 0f : Math.Clamp(Vector3.Dot(a, line) / length, 0f, 1f);
            return (a - line * t).Length() - (Ra + (Rb - Ra) * t);
        }
    }

    private static Piece Limb(Vector3 a, Vector3 b, float ra, float rb, float blend = 0.02f) => new(a, b, ra, rb, Vector3.One, blend);
    private static Piece Ball(Vector3 at, Vector3 size, float blend = 0.03f)
    {
        var r = MathF.Min(size.X, MathF.Min(size.Y, size.Z));
        return new(at, at, r, r, new Vector3(r / size.X, r / size.Y, r / size.Z), blend);
    }

    private static Piece Trunk(float from, float to, float ra, float rb) => new(new(0f, from, -0.002f), new(0f, to, -0.002f), ra, rb, new(1f, 1f, 1.38f), 0.02f);

    /// <summary> The pieces of the body itself, on its left side and in the middle: the right side is the mirror. </summary>
    private static List<Piece> Body() =>
    [
        // The trunk is one line of round pieces, flatter from front to back.
        Trunk(0.925f, 1.03f, 0.137f, 0.112f),
        Trunk(1.03f, 1.17f, 0.112f, 0.130f),
        Trunk(1.17f, 1.255f, 0.130f, 0.106f),
        Limb(new(0f, 1.275f, -0.008f), new(0.155f, 1.288f, -0.004f), 0.064f, 0.047f, 0.05f),
        Limb(new(0f, 1.28f, -0.008f), new(0f, 1.43f, 0f), 0.05f, 0.043f, 0.03f),
        // The head, its chin and a nose.
        Ball(new(0f, 1.495f, 0.008f), new(0.084f, 0.1f, 0.096f), 0.025f),
        Ball(new(0f, 1.432f, 0.042f), new(0.05f, 0.046f, 0.058f), 0.03f),
        Limb(new(0f, 1.478f, 0.1f), new(0f, 1.462f, 0.107f), 0.004f, 0.008f, 0.014f),

        Limb(new(0.17f, 1.295f, 0f), new(0.22f, 1.05f, -0.02f), 0.047f, 0.036f, 0.035f),
        Limb(new(0.22f, 1.05f, -0.02f), new(0.238f, 0.835f, 0.026f), 0.036f, 0.022f, 0.008f),
        Limb(new(0.078f, 0.86f, 0f), new(0.10f, 0.48f, 0.008f), 0.078f, 0.05f, 0.05f),
        Limb(new(0.10f, 0.47f, 0.004f), new(0.10f, 0.34f, -0.012f), 0.05f, 0.049f, 0.01f),
        Limb(new(0.10f, 0.34f, -0.012f), new(0.10f, 0.09f, -0.01f), 0.049f, 0.031f, 0.01f),
        Limb(new(0.10f, 0.045f, -0.025f), new(0.10f, 0.028f, 0.105f), 0.038f, 0.026f, 0.03f),
    ];

    /// <summary> The left hand, finer than the body: palm, four fingers and a thumb along the bones the skeleton has for them. </summary>
    private static List<Piece> Hand()
    {
        const float x = 0.2425f;
        List<Piece> hand =
        [
            Limb(new(0.236f, 0.86f, 0.021f), new(0.24f, 0.815f, 0.031f), 0.0235f, 0.018f, 0.012f),
            Limb(new(0.24f, 0.812f, 0.026f), new(x, 0.752f, 0.012f), 0.013f, 0.0105f, 0.012f),
            Limb(new(0.24f, 0.812f, 0.031f), new(x, 0.748f, 0.026f), 0.014f, 0.0115f, 0.012f),
            Limb(new(0.24f, 0.812f, 0.036f), new(x, 0.746f, 0.041f), 0.014f, 0.0115f, 0.012f),
            Limb(new(0.24f, 0.812f, 0.040f), new(x, 0.748f, 0.054f), 0.013f, 0.0105f, 0.012f),
        ];
        void Finger(float r, params Vector3[] at)
        {
            for (var k = 0; k + 1 < at.Length; k++)
                hand.Add(Limb(at[k], at[k + 1], r * (1f - 0.08f * k), r * (1f - 0.08f * (k + 1)), 0.0025f));
        }

        Finger(0.0078f, new(0.245f, 0.745f, 0.055f), new(0.246f, 0.705f, 0.058f), new(0.247f, 0.680f, 0.060f), new(0.247f, 0.660f, 0.0612f));
        Finger(0.0080f, new(0.245f, 0.740f, 0.040f), new(0.247f, 0.700f, 0.045f), new(0.248f, 0.672f, 0.047f), new(0.248f, 0.650f, 0.0482f));
        Finger(0.0076f, new(0.245f, 0.745f, 0.025f), new(0.246f, 0.707f, 0.027f), new(0.2465f, 0.662f, 0.029f));
        Finger(0.0068f, new(0.245f, 0.755f, 0.010f), new(0.246f, 0.725f, 0.011f), new(0.2465f, 0.688f, 0.012f));
        hand.Add(Limb(new(0.236f, 0.808f, 0.042f), new(0.22f, 0.79f, 0.06f), 0.0125f, 0.0105f, 0.010f));
        hand.Add(Limb(new(0.22f, 0.79f, 0.06f), new(0.21f, 0.76f, 0.075f), 0.0098f, 0.0088f, 0.004f));
        hand.Add(Limb(new(0.21f, 0.76f, 0.075f), new(0.205f, 0.738f, 0.084f), 0.0088f, 0.0075f, 0.004f));
        return hand;
    }

    private static float Off(List<Piece> pieces, Vector3 p)
    {
        var off = float.MaxValue;
        foreach (var piece in pieces)
        {
            var d = piece.Off(p);
            if (off == float.MaxValue)
            {
                off = d;
                continue;
            }

            // Joined softly: near each other two pieces run over into one.
            var h = MathF.Max(piece.Blend - MathF.Abs(off - d), 0f) / piece.Blend;
            off = MathF.Min(off, d) - h * h * piece.Blend * 0.25f;
        }

        return off;
    }

    // ---- the bones that carry it ---------------------------------------------------------------------------------------------------------------------------

    /// <summary> What a bone carries: the skin round this line. </summary>
    private readonly record struct Carrier(string Bone, Vector3 A, Vector3 B, float Round);

    private static List<Carrier> Carriers()
    {
        List<Carrier> all =
        [
            new("j_kosi", new(-0.05f, 0.88f, 0f), new(0.05f, 0.88f, 0f), 0.085f),
            new("j_sebo_a", new(0f, 1.0f, 0f), new(0f, 1.05f, 0f), 0.095f),
            new("j_sebo_b", new(0f, 1.13f, 0f), new(0f, 1.19f, 0f), 0.105f),
            new("j_sebo_c", new(-0.06f, 1.27f, 0f), new(0.06f, 1.27f, 0f), 0.07f),
            new("j_kubi", new(0f, 1.33f, 0f), new(0f, 1.375f, 0f), 0.045f),
            new("j_kao", new(0f, 1.44f, 0.01f), new(0f, 1.52f, 0.01f), 0.085f),
        ];
        foreach (var (side, sign) in new[] { ("l", 1f), ("r", -1f) })
        {
            Vector3 At(float x, float y, float z) => new(sign * x, y, z);
            void Add(string bone, Vector3 a, Vector3 b, float round) => all.Add(new($"{bone}_{side}", a, b, round));
            Add("j_sako", At(0.07f, 1.30f, 0f), At(0.14f, 1.30f, 0f), 0.05f);
            Add("j_ude_a", At(0.185f, 1.28f, 0f), At(0.218f, 1.07f, -0.018f), 0.042f);
            Add("j_ude_b", At(0.221f, 1.03f, -0.016f), At(0.229f, 0.95f, 0.002f), 0.033f);
            Add("n_hte", At(0.233f, 0.90f, 0.012f), At(0.236f, 0.85f, 0.022f), 0.026f);
            Add("j_te", At(0.24f, 0.81f, 0.03f), At(0.2425f, 0.765f, 0.034f), 0.022f);
            Add("j_hito_a", At(0.245f, 0.742f, 0.055f), At(0.246f, 0.709f, 0.058f), 0.008f);
            Add("j_hito_b", At(0.246f, 0.702f, 0.058f), At(0.247f, 0.683f, 0.060f), 0.0075f);
            Add("iv_hito_c", At(0.247f, 0.677f, 0.060f), At(0.247f, 0.660f, 0.061f), 0.007f);
            Add("j_naka_a", At(0.245f, 0.737f, 0.040f), At(0.247f, 0.704f, 0.045f), 0.008f);
            Add("j_naka_b", At(0.247f, 0.697f, 0.045f), At(0.248f, 0.675f, 0.047f), 0.0075f);
            Add("iv_naka_c", At(0.248f, 0.669f, 0.047f), At(0.248f, 0.650f, 0.048f), 0.007f);
            Add("j_kusu_a", At(0.245f, 0.742f, 0.025f), At(0.246f, 0.711f, 0.027f), 0.0078f);
            Add("j_kusu_b", At(0.246f, 0.703f, 0.027f), At(0.2465f, 0.662f, 0.029f), 0.007f);
            Add("j_ko_a", At(0.245f, 0.752f, 0.010f), At(0.246f, 0.729f, 0.011f), 0.007f);
            Add("j_ko_b", At(0.246f, 0.721f, 0.011f), At(0.2465f, 0.688f, 0.012f), 0.0065f);
            Add("j_oya_a", At(0.225f, 0.796f, 0.054f), At(0.212f, 0.766f, 0.072f), 0.0105f);
            Add("j_oya_b", At(0.209f, 0.757f, 0.076f), At(0.205f, 0.738f, 0.084f), 0.0085f);
            Add("j_asi_a", At(0.09f, 0.80f, 0f), At(0.10f, 0.51f, 0.008f), 0.062f);
            Add("j_asi_c", At(0.10f, 0.44f, 0f), At(0.10f, 0.12f, -0.01f), 0.045f);
            Add("j_asi_d", At(0.10f, 0.055f, -0.025f), At(0.10f, 0.045f, 0.045f), 0.036f);
            Add("j_asi_e", At(0.10f, 0.03f, 0.085f), At(0.10f, 0.028f, 0.105f), 0.027f);
        }

        return all;
    }

    /// <summary> How softly the skin goes over from one bone to the next, in metres: tight on a hand, wide on a body. </summary>
    private static float Soft(Vector3 at) => MathF.Abs(at.X) > 0.19f && at.Y < 0.83f ? 0.003f : 0.014f;

    // ---- the skin -------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> Makes the skin round the skeleton as it rests: <paramref name="names"/> are its bones in the order the page gets them. </summary>
    public static List<Vertex> Make(string[] names)
    {
        var skin = new List<Vertex>();
        var carriers = Carriers();
        var bones = carriers.Select(c => (byte)Array.IndexOf(names, c.Bone)).ToArray();

        // The left half, and its mirror. The body stops inside the wrist, where the finer hand begins.
        var half = new List<Vertex>();
        Wrap(half, Body(), new(-0.0075f, -0.004f, -0.125f), new(0.29f, 1.62f, 0.15f), 0.0145f, seam: true);
        Wrap(half, Hand(), new(0.18f, 0.63f, -0.015f), new(0.28f, 0.90f, 0.105f), 0.0055f, seam: false);
        foreach (var one in half)
        {
            skin.Add(Carried(one, carriers, bones));
            var other = one;
            (other.At.X, other.Out.X) = (-one.At.X, -one.Out.X);
            skin.Add(Carried(other, carriers, bones));
        }

        Tail(skin, names);
        return skin;
    }

    private static Vertex Carried(Vertex vertex, List<Carrier> carriers, byte[] bones)
    {
        Span<int> best = stackalloc int[4];
        Span<float> off = stackalloc float[4];
        best.Fill(-1);
        off.Fill(float.MaxValue);
        for (var c = 0; c < carriers.Count; c++)
        {
            var carrier = carriers[c];
            var line = carrier.B - carrier.A;
            var t = Math.Clamp(Vector3.Dot(vertex.At - carrier.A, line) / MathF.Max(line.LengthSquared(), 1e-10f), 0f, 1f);
            var d = (vertex.At - carrier.A - line * t).Length() - carrier.Round;
            for (var k = 0; k < 4; k++)
            {
                if (d >= off[k])
                    continue;

                for (var j = 3; j > k; j--)
                    (best[j], off[j]) = (best[j - 1], off[j - 1]);
                (best[k], off[k]) = (c, d);
                break;
            }
        }

        var soft = Soft(vertex.At);
        Span<float> weight = stackalloc float[4];
        var total = 0f;
        for (var k = 0; k < 4; k++)
        {
            var w = MathF.Exp((off[0] - off[k]) / soft);
            weight[k] = w < 0.04f ? 0f : w;
            total += weight[k];
        }

        (vertex.B0, vertex.B1, vertex.B2, vertex.B3) = (bones[best[0]], bones[best[1]], bones[best[2]], bones[best[3]]);
        (vertex.W0, vertex.W1, vertex.W2, vertex.W3) = (weight[0] / total, weight[1] / total, weight[2] / total, weight[3] / total);
        return vertex;
    }

    /// <summary> A smooth skin round the pieces: one point in every cell the surface runs through. </summary>
    private static void Wrap(List<Vertex> skin, List<Piece> pieces, Vector3 from, Vector3 to, float step, bool seam)
    {
        var (nx, ny, nz) = ((int)MathF.Ceiling((to.X - from.X) / step) + 1, (int)MathF.Ceiling((to.Y - from.Y) / step) + 1, (int)MathF.Ceiling((to.Z - from.Z) / step) + 1);
        var off = new float[nx * ny * nz];
        int Slot(int x, int y, int z) => (z * ny + y) * nx + x;
        for (var z = 0; z < nz; z++)
        for (var y = 0; y < ny; y++)
        {
            for (var x = 0; x < nx;)
            {
                var d = off[Slot(x, y, z)] = Off(pieces, from + new Vector3(x, y, z) * step);

                // Far from any skin the next points along the row are too: no need to ask at each.
                var skip = Math.Max(1, (int)((MathF.Abs(d) * 0.7f - 0.02f) / step));
                for (var k = 1; k < skip && x + k < nx; k++)
                    off[Slot(x + k, y, z)] = d;
                x += skip;
            }
        }

        Span<float> corner = stackalloc float[8];
        for (var z = 0; z + 1 < nz; z++)
        for (var y = 0; y + 1 < ny; y++)
        for (var x = 0; x + 1 < nx; x++)
        {
            var inside = 0;
            for (var k = 0; k < 8; k++)
            {
                corner[k] = off[Slot(x + (k & 1), y + (k >> 1 & 1), z + (k >> 2))];
                inside += corner[k] < 0f ? 1 : 0;
            }

            if (inside is 0 or 8)
                continue;

            var (sum, count) = (Vector3.Zero, 0);
            for (var a = 0; a < 8; a++)
            for (var axis = 1; axis < 8; axis <<= 1)
            {
                var b = a | axis;
                if (b == a || corner[a] < 0f == corner[b] < 0f)
                    continue;

                var t = corner[a] / (corner[a] - corner[b]);
                var pa = new Vector3(a & 1, a >> 1 & 1, a >> 2);
                sum += pa + (new Vector3(b & 1, b >> 1 & 1, b >> 2) - pa) * t;
                count++;
            }

            var at = from + (new Vector3(x, y, z) + sum / count) * step;
            const float e = 0.002f;
            var way = new Vector3(
                Off(pieces, at + new Vector3(e, 0, 0)) - Off(pieces, at - new Vector3(e, 0, 0)),
                Off(pieces, at + new Vector3(0, e, 0)) - Off(pieces, at - new Vector3(0, e, 0)),
                Off(pieces, at + new Vector3(0, 0, e)) - Off(pieces, at - new Vector3(0, 0, e)));

            // Along the middle the two halves meet exactly, and face straight on.
            if (seam && x == 0)
                (at.X, way.X) = (0f, 0f);
            way = way.LengthSquared() > 1e-12f ? Vector3.Normalize(way) : Vector3.UnitY;
            skin.Add(new Vertex { At = at, Out = way });
        }
    }

    /// <summary> The tail: rings along its five bones, thin at the root and round at the end. </summary>
    private static void Tail(List<Vertex> skin, string[] names)
    {
        const int around = 10, rings = 30;
        var bones = Enumerable.Range(0, 5).Select(k => (byte)Array.IndexOf(names, $"n_sippo_{(char)('a' + k)}")).ToArray();
        Vector3 Along(float t) => new(0f, 0.90f - 0.045f * t, -0.085f - 0.075f * t);
        var dir = Vector3.Normalize(Along(1f) - Along(0f));
        var side = Vector3.UnitX;
        var up = Vector3.Cross(dir, side);
        for (var ring = 0; ring <= rings; ring++)
        {
            var share = ring / (float)rings;
            var t = -0.35f + 5.55f * share;
            var end = Math.Clamp((1f - share) / 0.07f, 0f, 1f);
            var r = (0.0135f + 0.0045f * MathF.Sin(share * MathF.PI)) * MathF.Sqrt(1f - (1f - end) * (1f - end));
            var spot = Math.Clamp(t - 0.5f, 0f, 4f);
            var bone = Math.Min((int)spot, 3);
            for (var k = 0; k < around; k++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * k / around);
                var way = side * cos + up * sin;
                skin.Add(new Vertex
                {
                    At = Along(t) + way * MathF.Max(r, 0.0004f), Out = Vector3.Normalize(way + dir * (1f - end) * 2f), B0 = bones[bone], B1 = bones[bone + 1],
                    W0 = 1f - (spot - bone), W1 = spot - bone,
                });
            }
        }
    }

    /// <summary> The same skin as the engine reads one from a real body: points about 1.5 cm apart, each in the space of the bones that carry it. </summary>
    public static WholeSkin Touchable(List<Vertex> skin, FakeCharacter body, string[] names)
    {
        var taken = new HashSet<(int, int, int)>();
        var kept = new List<int>();
        for (var v = 0; v < skin.Count; v++)
        {
            var at = skin[v].At / WholeSkin.Spacing;
            if (taken.Add(((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y), (int)MathF.Floor(at.Z))))
                kept.Add(v);
        }

        const int each = WholeSkin.Influences;
        var rest = names.Select(n => body.Rest(n).Pos).ToArray();
        var (boneOf, weight, local, facing) = (new ushort[kept.Count * each], new float[kept.Count * each], new Vector3[kept.Count * each], new Vector3[kept.Count * each]);
        var where = new Vector3[kept.Count];
        Span<byte> bone = stackalloc byte[each];
        Span<float> share = stackalloc float[each];
        for (var i = 0; i < kept.Count; i++)
        {
            var vertex = skin[kept[i]];
            where[i] = vertex.At;
            (bone[0], bone[1], bone[2], bone[3]) = (vertex.B0, vertex.B1, vertex.B2, vertex.B3);
            (share[0], share[1], share[2], share[3]) = (vertex.W0, vertex.W1, vertex.W2, vertex.W3);
            for (var k = 0; k < each; k++)
            {
                var slot = i * each + k;
                (boneOf[slot], weight[slot], local[slot], facing[slot]) = (bone[k], share[k], vertex.At - rest[bone[k]], vertex.Out);
            }
        }

        return new WholeSkin { Bones = names, RestAt = where, BoneOf = boneOf, Weight = weight, Local = local, LocalNormal = facing, Around = [] };
    }
}
