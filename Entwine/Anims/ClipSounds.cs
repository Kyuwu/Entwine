using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Entwine.Sound;

namespace Entwine.Anims;

/// <summary> A sound an animation asks for: when, in its own seconds; the game path of the file, and which of the sounds in it; and whether it goes on until the animation is over. </summary>
internal sealed record SoundCue(float At, string Path, int Index, bool Endless)
{
    /// <summary> The sound itself, being read aside or there; null while nobody asked for it, and a result of null for one that is nowhere. </summary>
    public Task<ModSound?>? Sound { get => sound ?? Later?.Value; set => sound = value; }

    /// <summary> Of one that a pair sent: it is only looked for once somebody is to hear it. </summary>
    public Lazy<Task<ModSound?>>? Later { get; init; }

    private Task<ModSound?>? sound;

    /// <summary> No file is named: it is a foot that comes down, and what that sounds like is a matter of the ground it does so on (<see cref="Footsteps"/>). </summary>
    public bool Foot { get; init; }

    /// <summary> Which file of the mod is meant, where its path alone does not say so (<see cref="TileChoice.Exactly(string)"/>): for a pair, who looks for it in their own mods. </summary>
    public string? Exactly { get; init; }
}

/// <summary> The sounds an animation file asks for, out of the timeline behind its movement (see <see cref="ClipFaces"/>). </summary>
internal static class ClipSounds
{
    private const float PerSecond = 30f;
    private const int MostCues = 128, Size = 32, StepSize = 28;

    public static IReadOnlyList<SoundCue> Read(ReadOnlySpan<byte> file, Range timelines, int entry)
    {
        List<SoundCue>? cues = null;
        var timeline = ClipFaces.Timeline(file, timelines, entry);
        for (var at = ClipFaces.First; ClipFaces.Part(timeline, ref at, out var part);)
        {
            // A foot comes down: which one is said as well, and that sounds alike.
            if (part.Length >= StepSize && part[..4].SequenceEqual("C042"u8))
            {
                var step = BinaryPrimitives.ReadInt16LittleEndian(part[10..]) / PerSecond;
                if (step >= 0f && BinaryPrimitives.ReadInt32LittleEndian(part[12..]) != 0 && (cues ??= []).Count < MostCues)
                    cues.Add(new SoundCue(step, string.Empty, 0, false) { Foot = true });
                continue;
            }

            if (part.Length < Size || !part[..4].SequenceEqual("C063"u8) || (cues ??= []).Count >= MostCues)
                continue;

            var from = BinaryPrimitives.ReadInt16LittleEndian(part[10..]) / PerSecond;
            var begins = at - part.Length + 8L + BinaryPrimitives.ReadInt32LittleEndian(part[20..]);
            if (from < 0f || begins < ClipFaces.First || begins >= timeline.Length)
                continue;

            var text = timeline[(int)begins..];
            var end = text[..Math.Min(text.Length, 260)].IndexOf((byte)0);
            if (end < 5 || !Plain(text[..end]))
                continue;

            var path = Encoding.ASCII.GetString(text[..end]).ToLowerInvariant();
            if (path.EndsWith(".scd", StringComparison.Ordinal))
                cues.Add(new SoundCue(from, path, Math.Clamp(BinaryPrimitives.ReadInt32LittleEndian(part[24..]), 0, 255), BinaryPrimitives.ReadInt32LittleEndian(part[12..]) == -1));
        }

        cues?.Sort(static (a, b) => a.At.CompareTo(b.At));
        return cues ?? (IReadOnlyList<SoundCue>)[];
    }

    private static bool Plain(ReadOnlySpan<byte> text)
    {
        foreach (var letter in text)
        {
            if (letter is < 0x20 or > 0x7E)
                return false;
        }

        return true;
    }

}
