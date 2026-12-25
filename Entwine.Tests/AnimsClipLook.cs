using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;

namespace Entwine.Tests;

/// <summary> "anims-clip look [folder] [files]": draws previews as figures of bones, a few moments side by side, to look at. Only for everyday animations: one picture per pair of files
/// given as FILE+FILE, the first in blue and the second in pink. </summary>
internal static class AnimsClipLook
{
    private const int Size = 300;

    public static int Run(string[] args)
    {
        var folder = args[0];
        Directory.CreateDirectory(folder);
        var nth = 0;
        foreach (var pair in args.Skip(1))
        {
            var people = pair.Split('+').Select(Load).Where(p => p != null).Select(p => p!).ToArray();
            if (people.Length == 0)
                continue;
            var path = Path.Combine(folder, $"preview-{nth++}.png");
            File.WriteAllBytes(path, Draw(people, 5));
            Console.WriteLine($"{path}: {string.Join(" and ", people.Select(p => $"{p.Duration:F1} s, {p.Keys} keys, {p.Write().Length} bytes"))}");
        }

        return 0;
    }

    private static PreviewClip? Load(string path)
    {
        var bytes = path.StartsWith("game:") ? GameInstall.Read(path[5..])! : File.ReadAllBytes(path);
        var file = ClipFile.Read(bytes);
        var clip = file.Of(file.Pap.Entries[0]);
        var body = AnimsClipWord.Dressed(file.Pap.ModelId)!;
        return ClipTracks.Open(clip, body) is { } tracks && PreviewClip.Make(clip, tracks, body) is { } made ? PreviewClip.Read(made.Write()) : null;
    }

    public static byte[] Draw(PreviewClip[] people, int moments)
    {
        var width = Size * moments;
        var height = Size * 2;
        var rgb = new byte[width * height * 3];
        for (var i = 0; i < rgb.Length; i += 3)
            (rgb[i], rgb[i + 1], rgb[i + 2]) = (24, 26, 32);

        var joints = new Vector3[PreviewClip.Joints];
        var (low, high) = (new Vector3(99f), new Vector3(-99f));
        foreach (var person in people)
            for (var k = 0; k < 20; k++)
            {
                person.At(person.Shown * k / 20f, joints);
                foreach (var j in joints)
                    (low, high) = (Vector3.Min(low, j), Vector3.Max(high, j));
            }

        var middle = (low + high) * 0.5f;
        var wide = MathF.Max((high - low).Length(), 0.8f);
        var shown = new Vector3[people.Length][];
        for (var n = 0; n < shown.Length; n++)
            shown[n] = new Vector3[PreviewClip.Joints];
        for (var row = 0; row < 2; row++)
        {
            for (var m = 0; m < moments; m++)
            {
                for (var n = 0; n < people.Length; n++)
                    people[n].At(people[n].Shown * m / moments, shown[n]);
                Panel(rgb, width, m * Size, row * Size, Size, shown, middle, wide, row == 0 ? 0.6f : 0.6f + MathF.PI / 2f);
            }
        }

        return HandPicture.Png(width, height, rgb);
    }

    /// <summary> One square of a picture: people as figures of bones, the first blue and the second pink, and the spot on the floor they stand on. </summary>
    internal static void Panel(byte[] rgb, int width, int left, int top, int size, Vector3[][] people, Vector3 middle, float wide, float around)
    {
        var back = Vector3.Normalize(new Vector3(MathF.Sin(around), 0.2f, MathF.Cos(around)));
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, back));
        var up = Vector3.Cross(back, right);
        var depths = new float[size * size];
        Array.Fill(depths, float.MinValue);
        Vector3 Show(Vector3 p) => new(Vector3.Dot(p - middle, right) / wide * size + size / 2f, size / 2f - Vector3.Dot(p - middle, up) / wide * size, Vector3.Dot(p - middle, back));

        void Line(Vector3 a, Vector3 b, float thick, Vector3 colour)
        {
            var (p, q) = (Show(a), Show(b));
            var steps = (int)(Vector3.Distance(p, q) * 1.5f) + 1;
            var radius = thick / wide * size;
            for (var s = 0; s <= steps; s++)
            {
                var at = Vector3.Lerp(p, q, (float)s / steps);
                for (var y = (int)(at.Y - radius); y <= at.Y + radius; y++)
                    for (var x = (int)(at.X - radius); x <= at.X + radius; x++)
                    {
                        var d = new Vector2(x - at.X, y - at.Y).Length() / MathF.Max(radius, 0.7f);
                        if (d > 1f || x < 0 || y < 0 || x >= size || y >= size)
                            continue;
                        var depth = at.Z + thick * MathF.Sqrt(1f - d * d);
                        if (depth <= depths[y * size + x])
                            continue;
                        depths[y * size + x] = depth;
                        var light = 0.45f + 0.55f * MathF.Sqrt(1f - d * d);
                        var i = ((top + y) * width + left + x) * 3;
                        (rgb[i], rgb[i + 1], rgb[i + 2]) = ((byte)(colour.X * light * 255), (byte)(colour.Y * light * 255), (byte)(colour.Z * light * 255));
                    }
            }
        }

        // The floor, as a cross on the spot both stand on.
        Line(new Vector3(-0.3f, 0f, 0f), new Vector3(0.3f, 0f, 0f), 0.004f, new Vector3(0.4f));
        Line(new Vector3(0f, 0f, -0.3f), new Vector3(0f, 0f, 0.3f), 0.004f, new Vector3(0.4f));
        for (var n = 0; n < people.Length; n++)
            foreach (var (from, to) in PreviewClip.Lines)
                Line(people[n][(int)from], people[n][(int)to], to == FigureJoint.Crown ? 0.07f : 0.025f, n == 0 ? new Vector3(0.45f, 0.65f, 1f) : new Vector3(1f, 0.55f, 0.75f));
    }
}
