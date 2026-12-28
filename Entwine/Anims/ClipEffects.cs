using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary> An effect an animation asks for: when, in its own seconds; the game path of the file; for how long (0: as long as it lasts by itself); on which of the body's attach points where the
/// file does not say (-1: its feet); and how far off, turned and how large. </summary>
internal sealed record EffectCue(float At, string Path, float Seconds, int Point, Vector3 Off, Quaternion Turn, Vector3 Size)
{
    /// <summary> The effect itself, being read aside or there; null while nobody asked for it, and a result of null for one that is nowhere or cannot be shown. </summary>
    public Task<ModEffect?>? Effect { get; set; }

    /// <summary> Finds a sound that the effect itself makes. </summary>
    public Func<string, Task<Sound.ModSound?>>? Voice { get; set; }

    /// <summary> Where the attach points are on whoever is in the animation. </summary>
    public AttachPoints Places { get; set; } = AttachPoints.None;

    /// <summary> How long it is from there to the end of the animation's round, in seconds. </summary>
    public float Rest { get; set; }

    /// <summary> The animation is an everyday one, and nobody looked at what a mod's effect in it shows: only with adult content on. </summary>
    public bool Unseen { get; set; }

    /// <summary> As <see cref="SoundCue.Exactly"/>. </summary>
    public string? Exactly { get; set; }
}

/// <summary> The effects an animation file asks for, out of the timeline behind its movement (see <see cref="ClipFaces"/>). </summary>
internal static class ClipEffects
{
    private const float PerSecond = 30f;
    private const int MostCues = 64, Size = 72;

    public static IReadOnlyList<EffectCue> Read(ReadOnlySpan<byte> file, Range timelines, int entry)
    {
        List<EffectCue>? cues = null;
        var timeline = ClipFaces.Timeline(file, timelines, entry);
        for (var at = ClipFaces.First; ClipFaces.Part(timeline, ref at, out var part);)
        {
            if (part.Length < Size || !part[..4].SequenceEqual("C012"u8) || (cues ??= []).Count >= MostCues)
                continue;

            var here = at - part.Length + 8L;
            var from = BinaryPrimitives.ReadInt16LittleEndian(part[10..]) / PerSecond;
            var begins = here + BinaryPrimitives.ReadInt32LittleEndian(part[20..]);
            if (from < 0f || begins < ClipFaces.First || begins >= timeline.Length)
                continue;

            var text = timeline[(int)begins..];
            var end = text[..Math.Min(text.Length, 200)].IndexOf((byte)0);
            if (end < 6 || Clean(Encoding.ASCII.GetString(text[..end])) is not { } path)
                continue;

            var frames = BinaryPrimitives.ReadInt32LittleEndian(part[12..]);
            var point = BinaryPrimitives.ReadInt16LittleEndian(part[26..]);
            var size = Three(timeline, here, part, 32, 1f);
            var turn = Three(timeline, here, part, 40, 0f);
            cues.Add(new EffectCue(from, path, frames > 0 ? frames / PerSecond : 0f, point is <= 0 or 255 ? -1 : point, Vector3.Clamp(Three(timeline, here, part, 48, 0f), new Vector3(-5f), new Vector3(5f)),
                AttachPoints.Turned(turn), Vector3.Clamp(size, new Vector3(0.01f), new Vector3(10f))));
        }

        cues?.Sort(static (a, b) => a.At.CompareTo(b.At));
        return cues ?? (IReadOnlyList<EffectCue>)[];
    }

    /// <summary> A game path as the game wants it (lower case, forward slashes), or null for anything that is no plain .avfx path. </summary>
    internal static string? Clean(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        var clean = path.Trim().Replace('\\', '/').ToLowerInvariant();
        if (clean.Length > 200 || clean[0] == '/' || !clean.EndsWith(".avfx", StringComparison.Ordinal) || clean.Contains("..", StringComparison.Ordinal) || clean.Contains("//", StringComparison.Ordinal))
            return null;

        foreach (var c in clean)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '-' or '.' or '/'))
                return null;
        }

        return clean;
    }

    /// <summary> Three numbers that lie somewhere behind: how far, and how many there are. </summary>
    private static Vector3 Three(ReadOnlySpan<byte> timeline, long here, ReadOnlySpan<byte> part, int at, float otherwise)
    {
        var begins = here + BinaryPrimitives.ReadInt32LittleEndian(part[at..]);
        if (BinaryPrimitives.ReadInt32LittleEndian(part[(at + 4)..]) < 3 || begins < ClipFaces.First || begins + 12 > timeline.Length)
            return new Vector3(otherwise);

        var of = timeline[(int)begins..];
        var three = new Vector3(BinaryPrimitives.ReadSingleLittleEndian(of), BinaryPrimitives.ReadSingleLittleEndian(of[4..]), BinaryPrimitives.ReadSingleLittleEndian(of[8..]));
        return float.IsFinite(three.X + three.Y + three.Z) ? three : new Vector3(otherwise);
    }
}

/// <summary> One attach point: on which bone, and how far off it and turned. <see cref="Moves"/>: for a bone the animation moves and nobody lays, as the one for what is held in a hand: where it
/// is against <see cref="Bone"/> all along, so many times a second. </summary>
internal sealed record AttachPoint(string Bone, Vector3 At, Quaternion Turn)
{
    public const float PerSecond = 30f;
    public (Vector3 At, Quaternion Turn)[] Moves { get; init; } = [];

    /// <summary> Where it is against its bone at a moment of the animation. </summary>
    public (Vector3 At, Quaternion Turn) Of(float time)
    {
        if (Moves.Length == 0)
            return (At, Turn);

        var frame = Math.Clamp(float.IsFinite(time) ? time * PerSecond : 0f, 0f, Moves.Length - 1);
        var (a, b) = (Moves[(int)frame], Moves[Math.Min((int)frame + 1, Moves.Length - 1)]);
        var (at, turn) = (Vector3.Lerp(a.At, b.At, frame % 1f), Quaternion.Slerp(a.Turn, b.Turn, frame % 1f));
        return (at + Vector3.Transform(At, turn), Quaternion.Normalize(turn * Turn));
    }
}

/// <summary> Where on a body the game puts effects: its own list for each body, by number (the file eid_c0801b0001.eid). </summary>
internal sealed class AttachPoints
{
    public static readonly AttachPoints None = new();

    /// <summary> The feet, where nothing else is said. </summary>
    public static readonly AttachPoint Feet = new("n_root", Vector3.Zero, Quaternion.Identity);

    private const int First = 16, Size = 64, Most = 512;
    private readonly Dictionary<int, AttachPoint> points = new();

    public int Count => points.Count;

    public static string FileOf(int model) => $"chara/human/c{model:D4}/skeleton/base/b0001/eid_c{model:D4}b0001.eid";

    public AttachPoint Of(int point) => points.GetValueOrDefault(point) ?? Feet;

    /// <summary> The same with what the hands hold where a pair said it is. </summary>
    public AttachPoints With((Vector3 At, Quaternion Turn)?[] held)
    {
        var made = new AttachPoints();
        foreach (var (number, point) in points)
            made.points[number] = point;
        for (var i = 0; i < held.Length && i < HeldBy.Length; i++)
        {
            if (held[i] is { } there)
                made.points[HeldBy[i].Point] = new AttachPoint(HeldBy[i].Hand, there.At, there.Turn);
        }

        return made;
    }

    /// <summary> The attach points of what the right and the left hand hold, and those hands. </summary>
    public static readonly (int Point, string Hand)[] HeldBy = [(77, "j_te_r"), (78, "j_te_l")];

    public static AttachPoints Read(ReadOnlySpan<byte> file)
    {
        var made = new AttachPoints();
        if (file.Length < First || BinaryPrimitives.ReadInt32LittleEndian(file[8..]) is not (> 0 and <= Most and var count))
            return made;

        Span<float> n = stackalloc float[6];
        for (var i = 0; i < count && First + (i + 1) * Size <= file.Length; i++)
        {
            var one = file.Slice(First + i * Size, Size);
            var end = one[..32].IndexOf((byte)0);
            if (end <= 0)
                continue;
            var sum = 0f;
            for (var k = 0; k < 6; k++)
                sum += n[k] = BinaryPrimitives.ReadSingleLittleEndian(one[(36 + 4 * k)..]);
            if (float.IsFinite(sum))
                made.points.TryAdd(BinaryPrimitives.ReadInt32LittleEndian(one[32..]), new AttachPoint(Bone(Encoding.ASCII.GetString(one[..end])), new Vector3(n[0], n[1], n[2]), Turned(new Vector3(n[3], n[4], n[5]))));
        }

        return made;

        // The hips once more, as a bone that no animation moves by itself.
        static string Bone(string name) => name == "n_hara_noanim_trans" ? "n_hara" : name;
    }

    /// <summary> Three angles as the game has them: about X, then Y, then Z. </summary>
    public static Quaternion Turned(Vector3 angles)
        => angles == Vector3.Zero ? Quaternion.Identity : Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angles.Z) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, angles.Y) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, angles.X));

    /// <summary> The same for one movement: a point on a bone that is not laid goes by the movement, on the next bone up that is. </summary>
    public AttachPoints For(Clip clip, IClipTracks tracks, ClipBody body)
    {
        var made = new AttachPoints();
        var carried = new Dictionary<string, (string On, (Vector3, Quaternion)[] Moves)>(StringComparer.Ordinal);
        foreach (var (number, point) in points)
        {
            if (point.Bone == Feet.Bone || Array.IndexOf(BoneMotion.Known, point.Bone) >= 0 || body.IndexOf(point.Bone) < 0)
            {
                made.points[number] = point;
                continue;
            }

            if (!carried.TryGetValue(point.Bone, out var moves))
                carried[point.Bone] = moves = Follow(clip, tracks, body, body.IndexOf(point.Bone));
            made.points[number] = point with { Bone = moves.On, Moves = moves.Moves };
        }

        return made;
    }

    private static (string On, (Vector3, Quaternion)[] Moves) Follow(Clip clip, IClipTracks tracks, ClipBody body, int bone)
    {
        var chain = new List<int>();
        var up = bone;
        for (; up >= 0 && body.Names[up] != Feet.Bone && Array.IndexOf(BoneMotion.Known, body.Names[up]) < 0; up = body.Parents[up])
            chain.Add(up);

        var track = new int[chain.Count];
        var wanted = new bool[tracks.Tracks];
        for (var i = 0; i < track.Length; i++)
        {
            track[i] = Array.IndexOf(clip.Bones, chain[i]);
            if (track[i] >= 0 && track[i] < wanted.Length)
                wanted[track[i]] = true;
            else
                track[i] = -1;
        }

        var into = new QsTransform[tracks.Tracks];
        var frames = Math.Clamp((int)(clip.Duration * AttachPoint.PerSecond) + 1, 1, 4096);
        var moves = new (Vector3, Quaternion)[Array.TrueForAll(track, static t => t < 0) ? 1 : frames];
        for (var f = 0; f < moves.Length; f++)
        {
            tracks.Sample(MathF.Min(f / AttachPoint.PerSecond, clip.Duration), wanted, into);
            var (at, turn) = (Vector3.Zero, Quaternion.Identity);
            for (var i = 0; i < chain.Count; i++)
            {
                var one = track[i] >= 0 ? into[track[i]] : body.Rest[chain[i]];
                var by = Quaternion.Normalize(one.Rotation);
                (at, turn) = (new Vector3(one.Translation.X, one.Translation.Y, one.Translation.Z) + Vector3.Transform(at, by), by * turn);
            }

            moves[f] = (at, Quaternion.Normalize(turn));
        }

        return (up >= 0 ? body.Names[up] : Feet.Bone, moves);
    }
}
