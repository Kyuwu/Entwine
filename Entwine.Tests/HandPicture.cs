using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;

namespace Entwine.Tests;

/// <summary>
/// Draws held hands and their forearms as shaded solids, from a few sides, and saves the picture as a PNG: a small
/// ray marcher over the shapes of <see cref="HandBody"/>, nothing outside the solution. Skin of one hand that lies
/// inside the other shows red, skin that touches it yellow, so overlap can be seen at a glance.
/// </summary>
internal static class HandPicture
{
    /// <summary> A way of looking: from where (the direction the camera looks), which way is up, and a word for it. </summary>
    internal readonly record struct View(Vector3 Look, Vector3 Up, string Name);

    private static readonly Vector3[] Colours = [new(0.50f, 0.72f, 1.00f), new(1.00f, 0.66f, 0.52f), new(0.6f, 0.95f, 0.6f), new(0.9f, 0.8f, 0.4f)];

    /// <summary> Something else in the picture, as round pieces: a shaft held, a foot. Hands' skin inside it shows red, as inside another hand. </summary>
    internal readonly record struct Solid(Vector3 From, Vector3 To, float Radius, float RadiusTo);

    private static readonly Vector3 SolidColour = new(0.78f, 0.70f, 0.88f);

    private static float SolidDistance(IReadOnlyList<Solid>? solids, Vector3 p)
    {
        var d = float.MaxValue;
        foreach (var solid in solids ?? [])
            d = MathF.Min(d, Geo.PointCone(p, solid.From, solid.To, solid.Radius, solid.RadiusTo));
        return d;
    }

    /// <summary>
    /// The usual four views of a hold: from the side across the line between the two shoulders, then from behind each
    /// hand (looking through it at the other, along the way its palm faces), and along the palms' edge.
    /// </summary>
    public static View[] Views(IReadOnlyList<HandBody> hands)
    {
        var across = hands.Count >= 2 ? hands[1].Shoulder - hands[0].Shoulder : Vector3.UnitX;
        across.Y = 0f;
        across = across.LengthSquared() > 1e-6f ? Vector3.Normalize(across) : Vector3.UnitX;
        var side = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, across));
        var palm = hands[0].PalmNormal;
        var up = MathF.Abs(palm.Y) < 0.9f ? Vector3.UnitY : across;
        var edge = Vector3.Cross(palm, up);
        edge = edge.LengthSquared() > 1e-6f ? Vector3.Normalize(edge) : side;
        return
        [
            new View(side, Vector3.UnitY, "SIDE"),
            new View(palm, up, "BEHIND BLUE"),
            new View(-palm, up, "BEHIND PEACH"),
            new View(edge, palm, "EDGE (BLUE PALM UP)"),
        ];
    }

    /// <summary> Draws the hands from each view side by side, with a line of words along the top, and saves it. </summary>
    public static void Save(string path, IReadOnlyList<HandBody> hands, string caption, int size = 320, View[]? views = null, IReadOnlyList<Solid>? solids = null)
    {
        views ??= Views(hands);
        const int top = 22;
        var width = size * views.Length;
        var height = size + top;
        var rgb = new byte[width * height * 3];
        for (var i = 0; i < rgb.Length; i += 3)
            (rgb[i], rgb[i + 1], rgb[i + 2]) = (24, 26, 32);

        // Framed on the hands; the arms are drawn as far as they come into it.
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var hand in hands)
        {
            var (c, r) = hand.Bounds(arm: false);
            min = Vector3.Min(min, c - new Vector3(r));
            max = Vector3.Max(max, c + new Vector3(r));
        }

        foreach (var solid in solids ?? [])
        {
            min = Vector3.Min(min, Vector3.Min(solid.From, solid.To) - new Vector3(solid.Radius));
            max = Vector3.Max(max, Vector3.Max(solid.From, solid.To) + new Vector3(solid.Radius));
        }

        var centre = (min + max) * 0.5f;
        var reach = Vector3.Distance(min, max) * 0.5f;

        for (var v = 0; v < views.Length; v++)
        {
            Draw(rgb, width, v * size, top, size, hands, views[v], centre, reach * 0.62f, solids);
            Text(rgb, width, v * size + 6, top + 6, views[v].Name, (200, 200, 210));
            for (var y = top; y < height; y++)
                Put(rgb, width, v * size, y, (60, 62, 70));
        }

        Text(rgb, width, 6, 7, caption.ToUpperInvariant(), (230, 230, 235));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, Png(width, height, rgb));
    }

    private static void Draw(byte[] rgb, int stride, int x0, int y0, int size, IReadOnlyList<HandBody> hands, View view, Vector3 centre, float half, IReadOnlyList<Solid>? solids = null)
    {
        var look = Vector3.Normalize(view.Look);
        var up = Vector3.Normalize(view.Up - look * Vector3.Dot(view.Up, look));
        var right = Vector3.Cross(look, up);
        var light = Vector3.Normalize(-look * 0.8f + up * 0.6f - right * 0.35f);
        var depth = half * 6f;
        var eps = half * 0.0015f;

        for (var py = 0; py < size; py++)
        {
            for (var px = 0; px < size; px++)
            {
                var sx = ((px + 0.5f) / size * 2f - 1f) * half;
                var sy = (1f - (py + 0.5f) / size * 2f) * half;
                var origin = centre + right * sx + up * sy - look * depth;

                // Each hand on its own, the nearest wins: what lies inside the other hand can then be told, even
                // where the other hides it.
                var (best, owner) = (float.MaxValue, -1);
                var hidden = false;
                for (var h = 0; h < hands.Count; h++)
                {
                    var t = March(hands[h], origin, look, depth * 2f, eps);
                    if (t == float.MaxValue)
                        continue;
                    if (t < best)
                        (best, owner) = (t, h);

                    var at = origin + look * t;
                    if (hands[h].HandDistance(at) < eps * 4f)
                    {
                        for (var o = 0; o < hands.Count; o++)
                            hidden |= o != h && hands[o].HandDistance(at) < -0.0015f;
                    }
                }

                // Something else in the picture, nearer than any hand: shaded on its own, red where a hand is inside it.
                var solidAt = solids is { Count: > 0 } ? MarchSolid(solids, origin, look, depth * 2f, eps) : float.MaxValue;
                if (solidAt < best)
                {
                    var q = origin + look * solidAt;
                    var e = eps * 2f;
                    var m = new Vector3(SolidDistance(solids, q + new Vector3(e, 0, 0)) - SolidDistance(solids, q - new Vector3(e, 0, 0)),
                        SolidDistance(solids, q + new Vector3(0, e, 0)) - SolidDistance(solids, q - new Vector3(0, e, 0)),
                        SolidDistance(solids, q + new Vector3(0, 0, e)) - SolidDistance(solids, q - new Vector3(0, 0, e)));
                    m = m.LengthSquared() > 1e-20f ? Vector3.Normalize(m) : Vector3.UnitY;
                    var inHand = float.MaxValue;
                    foreach (var h in hands)
                        inHand = MathF.Min(inHand, h.HandDistance(q));
                    var shade = SolidColour * (0.28f + 0.72f * MathF.Max(0f, Vector3.Dot(m, light)));
                    if (inHand < -0.0015f)
                        shade = new Vector3(1f, 0.12f, 0.1f);
                    Put(rgb, stride, x0 + px, y0 + py, (ToByte(shade.X), ToByte(shade.Y), ToByte(shade.Z)));
                    continue;
                }

                if (owner < 0)
                    continue;

                var p = origin + look * best;
                var hand = hands[owner];
                var n = Normal(hand, p, eps * 2f);
                var lit = 0.28f + 0.72f * MathF.Max(0f, Vector3.Dot(n, light));
                var rim = MathF.Pow(1f - MathF.Abs(Vector3.Dot(n, look)), 3f) * 0.15f;
                var colour = Colours[owner % Colours.Length];
                var onArm = hand.HandDistance(p) > hand.Distance(p) + eps * 4f;
                if (onArm)
                    colour *= 0.62f;

                // Inside another hand: red; on it: yellow.
                if (!onArm)
                {
                    var closest = float.MaxValue;
                    for (var h = 0; h < hands.Count; h++)
                    {
                        if (h != owner)
                            closest = MathF.Min(closest, hands[h].HandDistance(p));
                    }

                    closest = MathF.Min(closest, SolidDistance(solids, p));
                    if (closest < -0.0015f)
                        colour = new Vector3(1f, 0.12f, 0.1f);
                    else if (closest < 0.0015f)
                        colour = Vector3.Lerp(colour, new Vector3(1f, 0.95f, 0.2f), 0.7f);
                }

                var c = colour * lit + new Vector3(rim);
                if (hidden)
                    c = Vector3.Lerp(c, new Vector3(1f, 0.1f, 0.1f), 0.65f);
                Put(rgb, stride, x0 + px, y0 + py, (ToByte(c.X), ToByte(c.Y), ToByte(c.Z)));
            }
        }
    }

    private static float March(HandBody hand, Vector3 origin, Vector3 dir, float far, float eps)
    {
        var t = 0f;
        for (var i = 0; i < 160 && t < far; i++)
        {
            var d = hand.Distance(origin + dir * t);
            if (d < eps)
                return t;
            t += MathF.Max(d * 0.9f, eps * 0.5f);
        }

        return float.MaxValue;
    }

    private static float MarchSolid(IReadOnlyList<Solid> solids, Vector3 origin, Vector3 dir, float far, float eps)
    {
        var t = 0f;
        for (var i = 0; i < 160 && t < far; i++)
        {
            var d = SolidDistance(solids, origin + dir * t);
            if (d < eps)
                return t;
            t += MathF.Max(d * 0.9f, eps * 0.5f);
        }

        return float.MaxValue;
    }

    private static Vector3 Normal(HandBody hand, Vector3 p, float e)
    {
        var n = new Vector3(
            hand.Distance(p + new Vector3(e, 0, 0)) - hand.Distance(p - new Vector3(e, 0, 0)),
            hand.Distance(p + new Vector3(0, e, 0)) - hand.Distance(p - new Vector3(0, e, 0)),
            hand.Distance(p + new Vector3(0, 0, e)) - hand.Distance(p - new Vector3(0, 0, e)));
        return n.LengthSquared() > 1e-20f ? Vector3.Normalize(n) : Vector3.UnitY;
    }

    private static byte ToByte(float v) => (byte)Math.Clamp((int)(v * 255f + 0.5f), 0, 255);

    private static void Put(byte[] rgb, int stride, int x, int y, (byte R, byte G, byte B) c)
    {
        var i = (y * stride + x) * 3;
        if (i < 0 || i + 2 >= rgb.Length || x >= stride)
            return;
        (rgb[i], rgb[i + 1], rgb[i + 2]) = c;
    }

    // ---- a few words in a tiny font ----

    private static readonly Dictionary<char, string> Glyphs = new()
    {
        ['A'] = "01110100011000111111100011000110001", ['B'] = "11110100011000111110100011000111110", ['C'] = "01110100011000010000100001000101110",
        ['D'] = "11110100011000110001100011000111110", ['E'] = "11111100001000011110100001000011111", ['F'] = "11111100001000011110100001000010000",
        ['G'] = "01110100011000010111100011000101111", ['H'] = "10001100011000111111100011000110001", ['I'] = "01110001000010000100001000010001110",
        ['J'] = "00111000100001000010000101001001100", ['K'] = "10001100101010011000101001001010001", ['L'] = "10000100001000010000100001000011111",
        ['M'] = "10001110111010110101100011000110001", ['N'] = "10001110011010110011100011000110001", ['O'] = "01110100011000110001100011000101110",
        ['P'] = "11110100011000111110100001000010000", ['Q'] = "01110100011000110001101011001001101", ['R'] = "11110100011000111110101001001010001",
        ['S'] = "01111100001000001110000010000111110", ['T'] = "11111001000010000100001000010000100", ['U'] = "10001100011000110001100011000101110",
        ['V'] = "10001100011000110001100010101000100", ['W'] = "10001100011000110101101011010101010", ['X'] = "10001100010101000100010101000110001",
        ['Y'] = "10001100011000101010001000010000100", ['Z'] = "11111000010001000100010001000011111",
        ['0'] = "01110100011001110101110011000101110", ['1'] = "00100011000010000100001000010001110", ['2'] = "01110100010000100010001000100011111",
        ['3'] = "11111000100010000010000011000101110", ['4'] = "00010001100101010010111110001000010", ['5'] = "11111100001111000001000011000101110",
        ['6'] = "00110010001000011110100011000101110", ['7'] = "11111000010001000100010000100001000", ['8'] = "01110100011000101110100011000101110",
        ['9'] = "01110100011000101111000010001001100", ['.'] = "00000000000000000000000000110001100", [','] = "00000000000000000000001100010001000",
        ['-'] = "00000000000000011111000000000000000", ['/'] = "00001000010001000100010001000010000", [':'] = "00000011000110000000011000110000000",
        ['('] = "00010001000100001000010000010000010", [')'] = "01000001000001000010000100010001000", ['+'] = "00000001000010011111001000010000000",
        ['='] = "00000000001111100000111110000000000", ['%'] = "11000110010001000100010001001100011",
    };

    private static void Text(byte[] rgb, int stride, int x, int y, string text, (byte, byte, byte) colour)
    {
        foreach (var ch in text)
        {
            if (Glyphs.TryGetValue(ch, out var g))
            {
                for (var k = 0; k < 35; k++)
                {
                    if (g[k] == '1')
                        Put(rgb, stride, x + k % 5, y + k / 5, colour);
                }
            }

            x += 6;
        }
    }

    // ---- PNG ----

    private static byte[] Png(int width, int height, byte[] rgb)
    {
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(raw, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (var y = 0; y < height; y++)
            {
                z.WriteByte(0);
                z.Write(rgb, y * width * 3, width * 3);
            }
        }

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BigEndian(header, 0, width);
        BigEndian(header, 4, height);
        (header[8], header[9], header[10], header[11], header[12]) = (8, 2, 0, 0, 0);
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", raw.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void BigEndian(byte[] b, int at, int v) => (b[at], b[at + 1], b[at + 2], b[at + 3]) = ((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4];
        BigEndian(len, 0, data.Length);
        s.Write(len);
        var body = new byte[4 + data.Length];
        for (var i = 0; i < 4; i++)
            body[i] = (byte)type[i];
        Array.Copy(data, 0, body, 4, data.Length);
        s.Write(body);
        var crc = new byte[4];
        BigEndian(crc, 0, (int)Crc(body));
        s.Write(crc);
    }

    private static readonly uint[] CrcTable = MakeCrcTable();

    private static uint[] MakeCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }

        return table;
    }

    private static uint Crc(byte[] data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data)
            c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }
}
