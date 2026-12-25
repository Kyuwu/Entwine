using System;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary> The movement of one clip, read at any moment. This is the seam between the formats: each has one class behind it, and nobody else knows them apart. </summary>
internal interface IClipTracks
{
    /// <summary> How many bones it moves. </summary>
    int Tracks { get; }

    /// <summary> How many frames it was made with, from the first moment to the last. </summary>
    int Frames { get; }

    /// <summary> Seconds. </summary>
    float Duration { get; }

    /// <summary> Every track's transform relative to its parent bone at a moment, which is held between the clip's first and last. <paramref name="wanted"/> leaves out
    /// the tracks that are not needed, whose places in <paramref name="into"/> are then not touched; empty for all of them. Turns come out at length 1. </summary>
    void Sample(float time, ReadOnlySpan<bool> wanted, Span<QsTransform> into);

    /// <summary> Looks through all of the movement: everything lies inside the file and every number is one. An <see cref="InvalidDataException"/> when not. </summary>
    void Check();
}

/// <summary> Opens a clip's movement, whatever its format. </summary>
internal static class ClipTracks
{
    /// <summary> Null for a format that cannot be read, and for a clip that names groups of bones. <paramref name="body"/> is whom the clip was made on: some formats leave out what is at rest, and take that
    /// from it (null to only look the movement through). </summary>
    public static IClipTracks? Open(Clip clip, ClipBody? body) => clip.Partitioned ? null : clip.Format switch
    {
        ClipFormat.Interleaved => new InterleavedTracks(clip),
        ClipFormat.Spline => new SplineTracks(clip),
        ClipFormat.Quantized => new QuantizedTracks(clip, body),
        ClipFormat.Predictive => new PredictiveTracks(clip),
        _ => null,
    };
}

/// <summary> hkaInterleavedUncompressedAnimation: the transforms of all tracks of the first frame, then those of the second, and so on. </summary>
internal sealed class InterleavedTracks : IClipTracks
{
    private const int Size = 48;
    private readonly ReadOnlyMemory<byte> transforms;

    public int Tracks { get; }
    public int Frames { get; }
    public float Duration { get; }

    public InterleavedTracks(Clip clip)
    {
        Tracks = clip.Tracks;
        Duration = clip.Duration;
        if (clip.Animation.Get("transforms") is HkArray array)
            transforms = !array.Raw.IsEmpty ? array.Raw : array.Items is float[] floats ? MemoryMarshal.AsBytes(floats.AsSpan()).ToArray() : default;

        var each = Tracks * Size;
        if (each == 0 || transforms.Length == 0 || transforms.Length % each != 0)
            throw new InvalidDataException($"{transforms.Length / Size} transforms for {Tracks} tracks");
        Frames = transforms.Length / each;
    }

    public void Sample(float time, ReadOnlySpan<bool> wanted, Span<QsTransform> into)
    {
        var at = Duration > 0f && Frames > 1 ? Math.Clamp(time / Duration, 0f, 1f) * (Frames - 1) : 0f;
        var first = Math.Min((int)at, Frames - 1);
        var part = at - first;
        var next = Math.Min(first + 1, Frames - 1);
        var a = Frame(first);
        var b = Frame(next);
        for (var i = 0; i < Tracks; i++)
        {
            if (!wanted.IsEmpty && !wanted[i])
                continue;

            var before = a[i];
            var turn = Quaternion.Normalize(before.Rotation);
            if (part <= 0f)
            {
                into[i] = before with { Rotation = turn };
                continue;
            }

            var after = b[i];
            into[i] = new QsTransform(Vector4.Lerp(before.Translation, after.Translation, part), Quaternion.Lerp(turn, Quaternion.Normalize(after.Rotation), part),
                Vector4.Lerp(before.Scale, after.Scale, part));
        }
    }

    private ReadOnlySpan<QsTransform> Frame(int frame) => MemoryMarshal.Cast<byte, QsTransform>(transforms.Span.Slice(frame * Tracks * Size, Tracks * Size));

    public void Check()
    {
        // The fourth number of a place and of a size is only there for its room, and some tools leave rubbish in it.
        foreach (ref readonly var t in MemoryMarshal.Cast<byte, QsTransform>(transforms.Span))
        {
            var turn = t.Rotation.LengthSquared();
            if (!float.IsFinite(t.Translation.X + t.Translation.Y + t.Translation.Z + t.Scale.X + t.Scale.Y + t.Scale.Z) || !(turn is > 0.5f and < 2f))
                throw new InvalidDataException("the movement has numbers that are none");
        }
    }
}
