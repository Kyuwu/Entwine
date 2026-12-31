using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> An animation played with a pair, as it goes over the mailbox: the record in the live box, what lies in the other boxes, and the rules of asking and playing, between two that hear each other
/// through a mailbox in memory. </summary>
internal static partial class AnimsPairTests
{
    public static void Run(T t)
    {
        Record(t);
        Beats(t);
        Parcels(t);
        Extras(t);
        Rules(t);
        Harm(t);
        Rough(t);
        Odd(t);
        Older(t);
        Longs(t);
        Apart(t);
        GoesFrom(t);
        ByItself(t);
        Clocks(t);
    }

    private static readonly AnimShared Full = new(65535, 1, 3, 0xDEADBEEF, 40000, AnimReply.Cannot, 255, true, true, new AnimBeat(5000, 12.345, 1.7f), true);

    private static byte[] Written(in AnimShared said, long arrives)
    {
        var record = new byte[AnimWire.Bytes];
        AnimWire.Write(record, said, arrives);
        return record;
    }

    private static void Record(T t)
    {
        // Said 200 ms before the mailbox gets it, and read by somebody whose clock is quite another.
        var record = Written(Full, 5200);
        var read = AnimWire.TryRead(record, 900_000, out var back);
        t.Check($"animation record: all of it comes back, the clock as it is when the mailbox has it ({back.Beat.Clock:F3} s)",
            read && back with { Beat = default } == Full with { Beat = default } && back.Beat.At == 900_000 && Math.Abs(back.Beat.Clock - 12.685) < 0.0011 && back.Beat.Speed == 1.7f);
        t.Check("animation record: kind 21, version 1, bytes 0 to 3 and 25 to 29 stay 0", record[4] == 21 && record[5] == 1 && record.Take(4).Concat(record.Skip(25)).All(b => b == 0));
        t.Check("animation record: no other reader takes it for its own", !IntimateWire.TryRead(record, out _, out _, out _) && !ToolsWire.TryReadPress(record, out _, out _, out _) && !LineUpWire.TryRead(record, out _)
            && !ThingWire.TryRead(record, out _) && !Cum.CumWire.TryRead(record, out _));

        var ahead = AnimWire.TryRead(Written(new AnimShared(7, Beat: new AnimBeat(1000, -1.0, 1f)), 1100), 50, out var soon);
        t.Check($"animation record: one that begins in 0.9 s says so ({soon.Beat.Clock:F2})", ahead && Math.Abs(soon.Beat.Clock + 0.9) < 0.0011);

        byte[] With(Action<byte[]> change)
        {
            var copy = (byte[])record.Clone();
            change(copy);
            return copy;
        }

        var refused = new[]
        {
            With(r => r[0] = 1), With(r => r[4] = 20), With(r => r[5] = 2), With(r => r[7] = 6), With(r => r[14] = AnimParcel.MostBoxes + 1), With(r => r[14] = 0), With(r => (r[10], r[11]) = (0, 0)), With(r => r[20] = 19), With(r => r[20] = 171),
            With(r => BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(21), -20_001)), With(r => BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(21), int.MaxValue)), record[..29],
        }.Count(r => !AnimWire.TryRead(r, 0, out _));
        t.Check($"animation record: not read with a pet's number, another kind or version, or a number no Entwine writes ({refused} of 12)", refused == 12);
        t.Check("animation record: a pace that is no number, and a clock that is none, are written as ones that are", AnimWire.TryRead(Written(Full with { Beat = new AnimBeat(0, double.NaN, float.NaN) }, 0), 0, out var odd) && odd.Beat is { Clock: 0.0, Speed: 1f });

        var both = true;
        foreach (var (a, b) in new (ushort, ushort)[] { (1, 1), (2, 1), (1, 65535), (0x8001, 1), (0x8000, 1), (300, 40000) })
            both &= AnimShared.Wins(a, b, true) != AnimShared.Wins(b, a, false) && AnimShared.Later((byte)a, (byte)b, true) != AnimShared.Later((byte)b, (byte)a, false);
        t.Check("animation record: of two numbers one counts, and both screens say the same one, round past the end too", both && AnimShared.Wins(1, 65535, false) && !AnimShared.Wins(65535, 1, true) && AnimShared.Later(0, 255, false));
    }

    private static void Beats(T t)
    {
        var beat = new AnimBeat(1000, -1.0, 0.5f);
        t.Check("clock of both: before it begins time goes at its own pace, and from then on at theirs", Math.Abs(beat.Where(1400) + 0.6) < 1e-9 && Math.Abs(beat.Where(2000)) < 1e-9 && Math.Abs(beat.Where(4000) - 1.0) < 1e-9);
        t.Check("clock of both: one that is on goes on", Math.Abs(new AnimBeat(1000, 3.0, 1.5f).Where(3000) - 6.0) < 1e-9);
        var on = new AnimBeat(0, 5.0, 1f);
        t.Check("clock of both: whoever is behind goes a little faster and whoever is ahead a little slower, a quarter at the most, and nobody when they are together",
            on.Catch(4.6, 0) is > 0f and <= AnimBeat.CatchUp && on.Catch(5.4, 0) is < 0f and >= -AnimBeat.CatchUp && on.Catch(-900, 0) == AnimBeat.CatchUp && on.Catch(5.01, 0) == 0f && on.Catch(double.NaN, 0) == 0f);
        t.Check("clock of both: whole rounds apart is together, and nearly a round behind is a little ahead", on.Catch(5.0 - 12.0, 0, 4.0) == 0f && on.Catch(5.0 - 3.8, 0, 4.0) is < 0f and > -0.13f);
    }

    /// <summary> Two movements on the made-up body, to send. </summary>
    internal static (BoneMotion First, BoneMotion Second) Dances(float seconds = 4f)
    {
        var body = AnimsClipFiles.Person();
        BoneMotion Made(float round)
        {
            var (clip, tracks) = AnimsClipTests.Danced(body, seconds, round);
            return BoneMotion.Make(clip, tracks, body, hanging: false)!;
        }

        return (Made(1f), Made(2f));
    }

    private static void Parcels(T t)
    {
        var (one, two) = Dances();
        var made = AnimParcel.Make("Bench\u202E \n Hug\uE000", true, PartTemplates.Anus, false, 0.734f, 1, one, two)!;
        var read = AnimParcel.Read((byte[])made.Bytes.Clone());
        t.Check($"animation sent: title, bits, opening, distance and both movements come back ({made.Bytes.Length} bytes in {made.Boxes}, \"{read.Title}\")",
            read is { Title: "Bench Hug", Adult: true, Opening: PartTemplates.Anus, FirstGives: false, AskerPlays: 1, Boxes: 1 } && read.Opposite is { } apart && MathF.Abs(apart - 0.734f) < 0.0006f
            && read.Mark == made.Mark && read.First.Write().SequenceEqual(one.Write()) && read.Second.Write().SequenceEqual(two.Write()));
        t.Check("animation sent: that no name says who gives comes along, and only then", !read.Unsaid && AnimParcel.Make("Bench Hug", true, PartTemplates.Anus, true, null, 0, one, two, out _, unsaid: true) is { Unsaid: true, FirstGives: true, Adult: true, AskerPlays: 0 });
        t.Check("animation sent: a title is one line of at most 60 letters, and never empty", AnimParcel.Clean(new string('x', 200)).Length == AnimParcel.MostTitle && AnimParcel.Clean("\n\u0007") == "an animation" && AnimParcel.Clean("Zusammen träumen 夢") == "Zusammen träumen 夢");

        var refused = 0;
        void Refuses(Func<byte[], byte[]> change)
        {
            try
            {
                AnimParcel.Read(change((byte[])made.Bytes.Clone()));
            }
            catch (InvalidDataException)
            {
                refused++;
            }
        }

        Refuses(_ => []);
        Refuses(b => { b[0] = 3; return b; });
        Refuses(b => { b[2] = 4; return b; });
        Refuses(b => { b[4] = 0xFF; return b; });
        Refuses(b => { b[5] = 0xFF; return b[..40]; });
        Refuses(b => b[..60]);
        Refuses(b => [.. b, .. new byte[AnimParcel.MostBytes]]);
        t.Check($"animation sent: one of another version, with a number none has, cut off or too long is refused ({refused} of 7)", refused == 7);
    }
}
