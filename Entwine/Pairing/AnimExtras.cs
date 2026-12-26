using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Entwine.Anims;

namespace Entwine.Pairing;

/// <summary> Which sound or effect is meant. One of the game's by its path, which everybody has; one out of a mod only by a fingerprint of its path, which says something to who has that file too. </summary>
internal readonly record struct CueName(string Path, ulong Mark)
{
    public bool OfGame => Path is { Length: > 0 };

    public static ulong MarkOf(string path) => BinaryPrimitives.ReadUInt64LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes("entwine cue " + path)));

    /// <summary> The fingerprints of many paths. </summary>
    public static Dictionary<ulong, string> Marks(IEnumerable<string> paths)
    {
        var marks = new Dictionary<ulong, string>();
        foreach (var path in paths)
            marks.TryAdd(MarkOf(path), path);
        return marks;
    }
}

/// <param name="Foot"> A foot that comes down; it has no name. </param>
internal readonly record struct SoundSent(float At, CueName Name, int Index, bool Endless, bool Foot = false);

internal readonly record struct EffectSent(float At, float Seconds, CueName Name, int Point, Vector3 Off, Quaternion Turn, Vector3 Size);

/// <summary> What comes with one movement that is sent: its faces are on the movement itself, and the sounds and effects still have to be found on this computer (<see cref="AnimLibrary.Equip"/>). </summary>
/// <param name="Held"> Where what is held in the right and the left hand is against that hand; null for as the body has it. </param>
internal sealed record SentCues(IReadOnlyList<SoundSent> Sounds, IReadOnlyList<EffectSent> Effects, (Vector3 At, Quaternion Turn)?[] Held)
{
    public static readonly SentCues None = new([], [], [null, null]);
}

/// <summary>
/// Reads and writes what comes with the movements in an <see cref="AnimParcel"/>: faces, sounds and effects by name and moment, never a file. The names come first, each once; then for every movement its
/// faces, its sounds, its effects, and what its hands hold. Moments are in hundredths of a second, places in millimetres. Reading believes nothing: an <see cref="InvalidDataException"/> for whatever
/// nobody writes.
/// </summary>
internal static class AnimExtras
{
    /// <summary> As much of each goes along at the most, for one movement. </summary>
    public const int MostFaces = 40, MostSounds = 60, MostEffects = 24, MostNames = 120;

    /// <summary> How large an effect may be that a pair sends, and how far from its place, in metres. </summary>
    public const float MostSize = 3f, MostOff = 3f;

    private const byte GameName = 0, ModName = 1, FaceName = 2;
    private const int MostText = 120;

    // ---- writing ----

    /// <param name="inGame"> Whether the game itself has a file: then its path says nothing about anybody's mods. </param>
    public static byte[] Write(IReadOnlyList<BoneMotion> motions, Func<string, bool> inGame)
    {
        var names = new List<(byte Kind, string Text)>();
        var body = new MemoryStream();
        foreach (var motion in motions)
        {
            var faces = motion.Faces.Take(MostFaces).ToArray();
            var sounds = motion.Sounds.Take(MostSounds).ToArray();
            var effects = motion.Effects.Take(MostEffects).ToArray();
            One(faces.Select(f => (f, Name: Named(FaceName, f.Name))).Where(f => f.Name >= 0).ToArray(), f =>
            {
                Moment(f.f.At);
                Moment(f.f.Until);
                body.WriteByte((byte)f.Name);
            });
            One(sounds.Select(s => (s, Name: s.Foot ? 0 : File(s.Path))).Where(s => s.Name >= 0).ToArray(), s =>
            {
                Moment(s.s.At);
                body.WriteByte((byte)s.Name);
                body.WriteByte((byte)Math.Clamp(s.s.Index, 0, 255));
                body.WriteByte((byte)(s.s.Foot ? 2 : s.s.Endless ? 1 : 0));
            });
            One(effects.Select(e => (e, Name: File(e.Path))).Where(e => e.Name >= 0).ToArray(), e =>
            {
                Moment(e.e.At);
                Moment(e.e.Seconds);
                body.WriteByte((byte)e.Name);
                body.WriteByte((byte)(e.e.Point is >= 0 and < 255 ? e.e.Point : 255));
                Place(e.e.Off);
                Turn(e.e.Turn);
                Place(e.e.Size);
            });
            foreach (var (point, hand) in AttachPoints.HeldBy)
            {
                var held = effects.Length > 0 && effects[0].Places.Of(point) is { Moves.Length: > 0 } on && on.Bone == hand ? on.Of(effects[0].At) : ((Vector3 At, Quaternion Turn)?)null;
                body.WriteByte((byte)(held != null ? 1 : 0));
                if (held is not { } there)
                    continue;
                Place(there.At);
                Turn(there.Turn);
            }
        }

        var all = new MemoryStream();
        all.WriteByte((byte)names.Count);
        Span<byte> mark = stackalloc byte[8];
        foreach (var (kind, text) in names)
        {
            all.WriteByte(kind);
            if (kind == ModName)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(mark, CueName.MarkOf(text));
                all.Write(mark);
                continue;
            }

            all.WriteByte((byte)text.Length);
            all.Write(Encoding.ASCII.GetBytes(text));
        }

        body.WriteTo(all);
        return all.ToArray();

        void One<T>(T[] cues, Action<T> write)
        {
            body.WriteByte((byte)cues.Length);
            foreach (var cue in cues)
                write(cue);
        }

        int File(string path) => Named(inGame(path) ? GameName : ModName, path);

        // -1 for one that has no room any more, or cannot be written.
        int Named(byte kind, string text)
        {
            var at = names.IndexOf((kind, text));
            if (at >= 0 || names.Count >= MostNames || text.Length is 0 or > MostText || !text.All(Plain))
                return at;
            names.Add((kind, text));
            return names.Count - 1;
        }

        void Moment(float seconds) => Two((int)MathF.Round(Math.Clamp(seconds, 0f, 655f) * 100f));

        void Two(int value)
        {
            body.WriteByte((byte)value);
            body.WriteByte((byte)(value >> 8));
        }

        void Place(Vector3 at)
        {
            foreach (var one in new[] { at.X, at.Y, at.Z })
                Two((short)Math.Clamp(MathF.Round(one * 1000f), short.MinValue, short.MaxValue));
        }

        void Turn(Quaternion turn)
        {
            turn = Quaternion.Normalize(turn.W < 0f ? -turn : turn);
            foreach (var one in new[] { turn.X, turn.Y, turn.Z })
                Two((short)MathF.Round(Math.Clamp(one, -1f, 1f) * 32000f));
        }
    }

    // ---- reading ----

    /// <summary> Gives each of the movements what came with it. </summary>
    public static void Read(ReadOnlySpan<byte> bytes, IReadOnlyList<BoneMotion> motions)
    {
        var from = new Reader(bytes);
        var names = new (byte Kind, string Text, ulong Mark)[Up(from.Byte(), MostNames)];
        for (var i = 0; i < names.Length; i++)
        {
            var kind = (byte)from.Byte();
            if (kind == ModName)
            {
                names[i] = (kind, string.Empty, BinaryPrimitives.ReadUInt64LittleEndian(from.Take(8)));
                continue;
            }

            var text = Encoding.ASCII.GetString(from.Take(Up(from.Byte(), MostText)));
            if (kind is not (GameName or FaceName) || text.Length == 0 || !text.All(Plain) || text.Contains("..", StringComparison.Ordinal))
                throw Odd();
            names[i] = (kind, text, 0);
        }

        foreach (var motion in motions)
        {
            var faces = new FaceCue[Up(from.Byte(), MostFaces)];
            for (var i = 0; i < faces.Length; i++)
            {
                var (at, until, name) = (from.Moment(), from.Moment(), names[Up(from.Byte(), names.Length - 1)]);
                faces[i] = name.Kind == FaceName ? new FaceCue(at, until, name.Text) : throw Odd();
            }

            var sounds = new SoundSent[Up(from.Byte(), MostSounds)];
            for (var i = 0; i < sounds.Length; i++)
            {
                var (at, name, index, kind) = (from.Moment(), from.Byte(), from.Byte(), Up(from.Byte(), 2));
                sounds[i] = kind == 2 ? new SoundSent(at, default, 0, false, true) : new SoundSent(at, File(name, ".scd"), index, kind == 1);
            }

            var effects = new EffectSent[Up(from.Byte(), MostEffects)];
            for (var i = 0; i < effects.Length; i++)
            {
                var (at, seconds, name, point) = (from.Moment(), from.Moment(), File(from.Byte(), ".avfx"), from.Byte());
                effects[i] = new EffectSent(at, seconds, name, point == 255 ? -1 : point, Vector3.Clamp(from.Place(), new Vector3(-MostOff), new Vector3(MostOff)), from.Turn(),
                    Vector3.Clamp(from.Place(), new Vector3(0.01f), new Vector3(MostSize)));
            }

            var held = new (Vector3, Quaternion)?[2];
            for (var i = 0; i < held.Length; i++)
            {
                if (Up(from.Byte(), 1) == 1)
                    held[i] = (Vector3.Clamp(from.Place(), new Vector3(-1f), new Vector3(1f)), from.Turn());
            }

            motion.Comes(faces, new SentCues(sounds, effects, held));
        }

        if (!from.Done)
            throw Odd();

        CueName File(int at, string ending)
        {
            var (kind, text, mark) = names[Up(at, names.Length - 1)];
            if (kind == FaceName || kind == GameName && !text.EndsWith(ending, StringComparison.Ordinal))
                throw Odd();
            return new CueName(text, mark);
        }

        static int Up(int value, int most) => value <= most ? value : throw Odd();
    }

    private static bool Plain(char letter) => letter is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-' or '.' or '/';

    private static InvalidDataException Odd() => new("something with an animation that nobody writes");

    private ref struct Reader(ReadOnlySpan<byte> bytes)
    {
        private ReadOnlySpan<byte> left = bytes;

        public readonly bool Done => left.Length == 0;

        public ReadOnlySpan<byte> Take(int count)
        {
            if (count > left.Length)
                throw Odd();
            var taken = left[..count];
            left = left[count..];
            return taken;
        }

        public int Byte() => Take(1)[0];
        public float Moment() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2)) / 100f;

        private float Small(float parts) => BinaryPrimitives.ReadInt16LittleEndian(Take(2)) / parts;

        public Vector3 Place()
        {
            var x = Small(1000f);
            var y = Small(1000f);
            return new Vector3(x, y, Small(1000f));
        }

        public Quaternion Turn()
        {
            var x = Small(32000f);
            var y = Small(32000f);
            var z = Small(32000f);
            var rest = 1f - x * x - y * y - z * z;
            if (rest < -0.01f)
                throw Odd();
            return Quaternion.Normalize(new Quaternion(x, y, z, MathF.Sqrt(MathF.Max(rest, 0f))));
        }
    }
}
