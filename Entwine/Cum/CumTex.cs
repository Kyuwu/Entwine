using System;
using System.Buffers.Binary;
using System.Numerics;

namespace Entwine.Cum;

/// <summary> Makes the cum textures in code: a nearly flat normal map, a plain mask,
/// and an id map that mixes the glossy colour with the milky one. </summary>
internal static class CumTex
{
    public const uint FormatBgra = 0x1450;
    public const uint Texture2D = 0x00800000;
    public const int HeaderSize = 80;
    public const int Size = 128, MaskSize = 4;

    /// <summary> How much the clouds' height tilts the normal map's normals: a faint wobble of a few degrees. </summary>
    public const float Wobble = 0.48f;

    /// <summary> The seed of the milky clouds: the id map and the normal map's opacity share them. </summary>
    private const int MilkSeed = 23;

    /// <summary> The normal map: red and green the normal's x and y, blue how solid it is at a see-through step (see <see cref="CumLook.Solid"/>). </summary>
    public static byte[] Normal(int step, int seed = 11)
    {
        var (clear, milk) = CumLook.Solid(step);
        var height = new float[Size * Size];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
                height[y * Size + x] = Clouds(x, y, Size, 8, 3, seed);
        }

        var pixels = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var dx = height[y * Size + (x + 1) % Size] - height[y * Size + (x + Size - 1) % Size];
                var dy = height[(y + 1) % Size * Size + x] - height[(y + Size - 1) % Size * Size + x];
                var n = Vector3.Normalize(new Vector3(-dx * Wobble, -dy * Wobble, 1f));
                var solid = Lerp(milk, clear, Clear(x, y, MilkSeed));
                Put(pixels, y * Size + x, Unit(n.X), Unit(n.Y), (byte)MathF.Round(solid * 255f), 255);
            }
        }

        return Write(Size, Size, pixels);
    }

    /// <summary> The mask: full specular, the colour table's roughness as it is, no occlusion. </summary>
    public static byte[] Mask()
    {
        var pixels = new byte[MaskSize * MaskSize * 4];
        for (var i = 0; i < MaskSize * MaskSize; i++)
            Put(pixels, i, 255, 255, 255, 255);
        return Write(MaskSize, MaskSize, pixels);
    }

    /// <summary> The id map: row pair 0 everywhere (red 0); green picks inside it, 255 the glossy row 0, 0 the milky row 1. </summary>
    public static byte[] Id(int seed = MilkSeed)
    {
        var pixels = new byte[Size * Size * 4];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                Put(pixels, y * Size + x, 0, (byte)MathF.Round(Clear(x, y, seed) * 255f), 0, 255);
            }
        }

        return Write(Size, Size, pixels);
    }

    /// <summary> How clear and glossy a spot is, 0 to 1: mostly clear, with soft milky clouds over about a third of it. </summary>
    private static float Clear(int x, int y, int seed)
        => Smooth(Math.Clamp((Clouds(x, y, Size, 4, 4, seed) - 0.32f) / 0.24f, 0f, 1f));

    private static byte Unit(float v) => (byte)MathF.Round(Math.Clamp(v * 0.5f + 0.5f, 0f, 1f) * 255f);

    internal static void Put(byte[] pixels, int at, byte r, byte g, byte b, byte a)
    {
        pixels[at * 4] = b;
        pixels[at * 4 + 1] = g;
        pixels[at * 4 + 2] = r;
        pixels[at * 4 + 3] = a;
    }

    /// <summary> Seeded value noise that tiles over <paramref name="size"/> pixels: <paramref name="octaves"/> layers from <paramref name="cells"/> cells across, from 0 to 1. </summary>
    internal static float Clouds(int x, int y, int size, int cells, int octaves, int seed)
    {
        float sum = 0f, weight = 0f, amount = 1f;
        for (var o = 0; o < octaves; o++, cells *= 2, amount *= 0.5f)
        {
            var fx = (float)x * cells / size;
            var fy = (float)y * cells / size;
            int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
            float tx = Smooth(fx - x0), ty = Smooth(fy - y0);
            float Corner(int cx, int cy) => CumModelWriter.Hash(((cy % cells + cells) % cells) * 4096 + (cx % cells + cells) % cells, seed * 31 + o);
            var top = Lerp(Corner(x0, y0), Corner(x0 + 1, y0), tx);
            var bottom = Lerp(Corner(x0, y0 + 1), Corner(x0 + 1, y0 + 1), tx);
            sum += Lerp(top, bottom, ty) * amount;
            weight += amount;
        }

        return sum / weight;
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    /// <summary> A .tex file: the 80-byte header, then every mip from the full size down to 1x1, each a box average of the one before (on the normal map that flattens the wobble with distance, which is wanted). </summary>
    internal static byte[] Write(int width, int height, byte[] pixels)
    {
        var mips = 1;
        for (int w = width, h = height; w > 1 || h > 1; w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
            mips++;
        mips = Math.Min(mips, 13);

        var total = HeaderSize;
        for (int m = 0, w = width, h = height; m < mips; m++, w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
            total += w * h * 4;

        var file = new byte[total];
        var s = file.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(s, Texture2D);
        BinaryPrimitives.WriteUInt32LittleEndian(s[4..], FormatBgra);
        BinaryPrimitives.WriteUInt16LittleEndian(s[8..], (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(s[10..], (ushort)height);
        BinaryPrimitives.WriteUInt16LittleEndian(s[12..], 1); // depth
        s[14] = (byte)mips;
        s[15] = 1; // array size
        BinaryPrimitives.WriteUInt32LittleEndian(s[16..], 0); // the mips the three detail levels start at
        BinaryPrimitives.WriteUInt32LittleEndian(s[20..], (uint)Math.Min(1, mips - 1));
        BinaryPrimitives.WriteUInt32LittleEndian(s[24..], (uint)Math.Min(2, mips - 1));

        var at = HeaderSize;
        var level = pixels;
        for (int m = 0, w = width, h = height; m < mips; m++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(s[(28 + 4 * m)..], (uint)at);
            level.CopyTo(file, at);
            at += level.Length;
            if (m + 1 < mips)
                (level, w, h) = Half(level, w, h);
        }

        return file;
    }

    private static (byte[] Pixels, int Width, int Height) Half(byte[] pixels, int width, int height)
    {
        int w = Math.Max(1, width / 2), h = Math.Max(1, height / 2);
        var smaller = new byte[w * h * 4];
        Span<float> sum = stackalloc float[4];
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                sum.Clear();
                for (var k = 0; k < 4; k++)
                {
                    var sx = Math.Min(width - 1, x * 2 + (k & 1));
                    var sy = Math.Min(height - 1, y * 2 + (k >> 1));
                    for (var c = 0; c < 4; c++)
                        sum[c] += pixels[(sy * width + sx) * 4 + c];
                }

                for (var c = 0; c < 4; c++)
                    sum[c] *= 0.25f;

                for (var c = 0; c < 4; c++)
                    smaller[(y * w + x) * 4 + c] = (byte)MathF.Round(Math.Clamp(sum[c], 0f, 255f));
            }
        }

        return (smaller, w, h);
    }
}
