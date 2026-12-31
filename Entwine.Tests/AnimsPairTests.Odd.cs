using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> What no Entwine sends: records and boxes of made-up bytes, cut off, bent or from somebody who does as they like. Never an exception, and never a number out that could not be. </summary>
internal static partial class AnimsPairTests
{
    private static void Odd(T t)
    {
        OddRecords(t);
        OddParcels(t);
        OddBoxes(t);
        ALiar(t);
    }

    private static void OddRecords(T t)
    {
        var random = new Random(3);
        var (read, bad) = (0, 0);
        var record = new byte[AnimWire.Bytes];
        for (var k = 0; k < 200_000; k++)
        {
            random.NextBytes(record);
            record.AsSpan(0, 4).Clear();
            (record[4], record[5]) = (AnimWire.Kind, AnimWire.Version);

            // Most made-up ones are refused for one number; so half have the numbers with narrow bounds right.
            if (k % 2 == 0)
            {
                (record[7], record[14], record[20]) = ((byte)random.Next(7), (byte)random.Next(5), (byte)random.Next(15, 175));
                BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(21), random.Next(-6000, 90_000_000));
            }

            if (!AnimWire.TryRead(record.AsSpan(0, random.Next(20) == 0 ? random.Next(30) : 30), 1000, out var said))
                continue;

            read++;
            var fine = said.Beat is { Clock: >= -5.0 and <= 86400.0, Speed: >= PaceModel.Least and <= PaceModel.Most } && double.IsFinite(said.Beat.Where(100_000)) && said.Reply <= AnimReply.Later
                && said.Boxes <= AnimParcel.MostBoxes && said.Boxes == 0 == (said.Asks == 0) && (said.Answers != 0 || said.Reply == AnimReply.None)
                && (said.Apart is not { } apart || apart.IsFinite && AnimApart.Within(apart).Near(apart));
            bad += fine ? 0 : 1;
        }

        t.Check($"made-up records: of 200000 {read} read as one, each with numbers that could be ({bad} without)", bad == 0 && read > 10_000);
    }

    /// <summary> Every place a movement puts a bone, and how it turns it, at some moments: numbers, and within what one can be. </summary>
    private static bool Sound(BoneMotion motion)
    {
        var into = new BoneTurn[motion.Count];
        foreach (var time in new[] { 0f, 0.01f, motion.Duration * 0.5f, motion.Duration, motion.Duration * 7.3f, -3f, float.NaN })
        {
            motion.Sample(time, into);
            for (var i = 0; i < into.Length; i++)
            {
                var (move, most) = (into[i].Move, motion.Bone(i) is "n_hara" or "j_kosi" ? AnimParcel.MostHips : AnimParcel.MostOther);
                if (!float.IsFinite(move.X + move.Y + move.Z) || move.Length() > most + 1e-3f || MathF.Abs(into[i].Turn.Length() - 1f) > 0.01f)
                    return false;
            }
        }

        return motion is { Height: >= 0.2f and <= 3f, Duration: >= 0f and <= BoneMotion.LongestSeconds } && !Bodies.TakesNoPart(motion.Model) && Enumerable.Range(0, motion.Count).All(i => BoneMotion.Known.Contains(motion.Bone(i)));
    }

    private static void OddParcels(T t)
    {
        var random = new Random(5);
        var good = Dance("Bench Hug").Bytes;
        var (read, refused, bad, slowest) = (0, 0, 0, 0.0);
        var others = new List<string>();
        for (var k = 0; k < 4000; k++)
        {
            var bytes = (byte[])good.Clone();
            switch (k % 5)
            {
                // A few bits in the wrong place, anywhere; the same in the first bytes of a movement; cut off; something behind it; and all made up but for the beginning.
                case 0:
                    for (var i = random.Next(1, 9); i > 0; i--)
                        bytes[random.Next(bytes.Length)] ^= (byte)(1 << random.Next(8));
                    break;
                case 1:
                    bytes[random.Next(30)] = (byte)random.Next(256);
                    break;
                case 2:
                    bytes = bytes[..random.Next(bytes.Length)];
                    break;
                case 3:
                    bytes = [.. bytes, .. RandomNumberGenerator.GetBytes(random.Next(1, 9000))];
                    break;
                default:
                    bytes = RandomNumberGenerator.GetBytes(random.Next(1, 13_000));
                    good.AsSpan(0, Math.Min(bytes.Length, random.Next(40))).CopyTo(bytes);
                    break;
            }

            var began = Stopwatch.GetTimestamp();
            try
            {
                var parcel = AnimParcel.Read(bytes);
                read++;
                bad += Sound(parcel.First) && Sound(parcel.Second) && parcel.Title.Length is > 0 and <= 2 * AnimParcel.MostTitle && parcel.Opposite is null or > 0f and <= 5f && parcel.AskerPlays is 0 or 1 ? 0 : 1;
            }
            catch (InvalidDataException)
            {
                refused++;
            }
            catch (Exception e)
            {
                others.Add($"{e.GetType().Name} at {k}");
            }

            slowest = Math.Max(slowest, Stopwatch.GetElapsedTime(began).TotalMilliseconds);
        }

        t.Check($"made-up animations: of 4000 bent, cut off and made up {refused} are refused and {read} are movements after all, each with numbers that could be ({bad} without); none ends in anything else ({string.Join(", ", others.Take(3))}), the slowest in {slowest:F0} ms",
            others.Count == 0 && bad == 0 && refused > 1500 && read + refused == 4000);
    }

    private static void OddBoxes(T t)
    {
        var random = new Random(7);
        var secret = RandomNumberGenerator.GetBytes(32);
        var (piece, address) = (RandomNumberGenerator.GetBytes(500), PairCrypto.AnimAddress(secret, Aria, 1));
        var blob = PairCrypto.SealAnim(secret, Aria, address, piece);
        t.Check($"a box: the pair opens it and gets the bytes as they were, {PairCrypto.AnimLock} more in all; an emptied one is {PairCrypto.SealAnim(secret, Aria, address, []).Length}",
            PairCrypto.TryOpenAnim(secret, Aria, address, blob, out var back) && back.SequenceEqual(piece) && blob.Length == piece.Length + PairCrypto.AnimLock && PairCrypto.AnimLock == 29
            && PairCrypto.TryOpenAnim(secret, Aria, address, PairCrypto.SealAnim(secret, Aria, address, []), out var none) && none.Length == 0);
        t.Check("a box: a full one is just what the mailbox takes", PairCrypto.SealAnim(secret, Aria, address, new byte[AnimParcel.BoxBytes]).Length == Relay.MailboxStore.DefaultBox.MaxBytes
            && !PairCrypto.TryOpenAnim(secret, Aria, address, PairCrypto.SealAnim(secret, Aria, address, new byte[AnimParcel.BoxBytes + 1]), out _));
        t.Check("a box: nobody else opens it, not at another address, as from the other one, or as a box of another sort",
            !PairCrypto.TryOpenAnim(RandomNumberGenerator.GetBytes(32), Aria, address, blob, out _) && !PairCrypto.TryOpenAnim(secret, Aria, PairCrypto.AnimAddress(secret, Aria, 0), blob, out _)
            && !PairCrypto.TryOpenAnim(secret, Mira, address, blob, out _) && !PairCrypto.TryOpen(secret, Aria, address, blob, out _) && !PairCrypto.TryOpenLive(secret, Aria, address, blob, out _)
            && !PairCrypto.TryOpenAnim(secret, Aria, address, PairCrypto.Seal(secret, Aria, address, new BoxContent(1, Aria, "x")), out _));
        t.Check("a box: each of the three has a place of its own for each side, apart from every other sort",
            new[] { PairCrypto.AnimAddress(secret, Aria, 0), address, PairCrypto.AnimAddress(secret, Aria, 2), PairCrypto.AnimAddress(secret, Mira, 0), PairCrypto.BoxAddress(secret, Aria), PairCrypto.LiveAddress(secret, Aria),
                PairCrypto.CompanionAddress(secret, Aria), PairCrypto.LookAddress(secret, Aria, 0) }.Distinct().Count() == 8);

        // One of three, and what is wrong with the boxes when somebody goes to fetch it.
        var parcel = Long(3);
        var (box, clock, link) = (new MemoryMailbox(), 0L, Pair(Aria, secret));
        var boxes = new AnimBoxes(box, () => clock);
        void Put(Func<int, byte[], byte[]?> change)
        {
            for (var i = 0; i < parcel.Boxes; i++)
            {
                var from = i * AnimParcel.BoxBytes;
                var at = PairCrypto.AnimAddress(secret, Aria, AnimParcel.Slot(i));
                var part = change(i, parcel.Bytes[from..Math.Min(from + AnimParcel.BoxBytes, parcel.Bytes.Length)]);
                if (part == null)
                    box.Remove(MailKind.Box, at);
                else
                    box.Plant(MailKind.Box, at, PairCrypto.SealAnim(secret, Aria, at, part));
            }
        }

        bool? Fetched(ushort number, uint mark, out AnimParcel? got)
        {
            boxes.Fetch(link, new AnimShared(0, number, (byte)parcel.Boxes, mark));
            clock += 1000;
            boxes.FetchAsync(default).Wait();
            return boxes.TryTake(out got) ? got != null : null;
        }

        Put((_, part) => part);
        var whole = Fetched(1, parcel.Mark, out var all);
        var once = boxes.TryTake(out _);
        t.Check($"a box: one in three boxes ({parcel.Bytes.Length} bytes) comes back whole, once", whole == true && !once && all!.Bytes.SequenceEqual(parcel.Bytes) && parcel.Boxes == 3);
        Put((i, part) => i == 1 ? null : part);
        var missing = Fetched(2, parcel.Mark, out _);
        Put((i, part) => i == 2 ? part[..^1] : part);
        var cut = Fetched(3, parcel.Mark, out _);
        Put((i, part) => i == 0 ? [] : part);
        var emptied = Fetched(4, parcel.Mark, out _);
        Put((_, part) => part);
        var afterAll = Fetched(4, parcel.Mark, out _);
        t.Check("a box: with a piece missing, cut off or emptied it is waited for, and is there once all of it is", missing == null && cut == null && emptied == null && afterAll == true);

        var reads = box.Reads;
        for (var k = 0; k < 60; k++)
        {
            boxes.Fetch(link, new AnimShared(0, (ushort)(5000 + k), 1, 1));
            clock += 50;
            boxes.FetchAsync(default).Wait();
        }

        t.Check($"a box: whoever names another one twenty times a second has the user's Entwine look {(box.Reads - reads) / 3.0:F1} times a second", box.Reads - reads is >= 4 and <= 7);

        // The lock is right and the mark too, and what is in it is none: refused at once, whatever it is.
        var (refusals, tried) = (0, 0);
        for (var k = 0; k < 300; k++)
        {
            var junk = k % 3 == 0 ? RandomNumberGenerator.GetBytes(random.Next(1, AnimParcel.BoxBytes)) : (byte[])parcel.Bytes[..AnimParcel.BoxBytes].Clone();
            if (k % 3 == 1)
                junk[random.Next(junk.Length)] ^= 0x40;
            box.Plant(MailKind.Box, PairCrypto.AnimAddress(secret, Aria, 0), PairCrypto.SealAnim(secret, Aria, PairCrypto.AnimAddress(secret, Aria, 0), junk));
            boxes.Fetch(link, new AnimShared(0, (ushort)(100 + k), 1, AnimParcel.MarkOf(junk)));
            clock += 1000;
            boxes.FetchAsync(default).Wait();
            tried += boxes.TryTake(out var made) ? 1 : 0;
            refusals += made == null ? 1 : Sound(made.First) && Sound(made.Second) ? 1 : 0;
        }

        t.Check($"a box: of 300 with junk behind a good lock each is known at once for what it is ({tried}, {refusals})", tried == 300 && refusals == 300);
    }

    private static readonly Dictionary<int, AnimParcel> LongOnes = [];

    /// <summary> An animation that takes so many boxes. </summary>
    internal static AnimParcel Long(int boxes)
    {
        if (LongOnes.TryGetValue(boxes, out var known))
            return known;

        var body = AnimsClipFiles.Person();
        // The long ones are kept as fine as it goes, or a dance of the longest there may be would not fill them.
        var many = boxes > AnimParcel.UsualBoxes;
        for (var seconds = many ? 5f * boxes : 10f; ; seconds *= many ? 1.07f : 1.35f)
        {
            var made = new BoneMotion[2];
            for (var i = 0; i < 2; i++)
            {
                var (clip, tracks) = AnimsClipTests.Danced(body, seconds, 0.97f + 0.34f * i);
                made[i] = BoneMotion.Make(clip, tracks, body, many ? 0.0002f : 0.001f, hanging: false) ?? throw new InvalidOperationException($"no {boxes} boxes in {seconds:F0} s");
            }

            if (AnimParcel.Make("A Long One", false, string.Empty, true, null, 0, made[0], made[1]) is not { } parcel)
                throw new InvalidOperationException($"nothing between {boxes - 1} boxes and too long, at {seconds:F0} s");
            if (parcel.Boxes == boxes)
                return LongOnes[boxes] = parcel;
        }
    }

    /// <summary> Somebody with the keys of a pair writes records and boxes as they like, while the user does what users do: nothing begins without the user, and nothing breaks. </summary>
    private static void ALiar(T t)
    {
        var asks = PairLive.AskEvery;
        PairLive.AskEvery = TimeSpan.FromMilliseconds(1);
        try
        {
            var (uncalled, began, asked, odd) = (0, 0, 0, 0);
            for (var seed = 0; seed < 40; seed++)
            {
                var random = new Random(seed);
                var stage = new Stage(() => 100);
                var m = stage.M;
                stage.A.Off = true;
                var parcels = new[] { Dance("One"), Dance("Two", adult: true) };
                var address = PairCrypto.LiveAddress(stage.AriaMira, Aria);
                var number = (ushort)0;
                for (var step = 0; step < 600; step++)
                {
                    if (random.Next(3) == 0)
                    {
                        var parcel = parcels[random.Next(2)];
                        var at = PairCrypto.AnimAddress(stage.AriaMira, Aria, 0);
                        if (random.Next(4) == 0)
                            stage.Box.Plant(MailKind.Box, at, PairCrypto.SealAnim(stage.AriaMira, Aria, at, parcel.Bytes), "hers");

                        ushort Some() => (ushort)(random.Next(3) == 0 ? 0 : 98 + random.Next(12));
                        // Mostly what keeps the user's Entwine at it: that the same thing is on there, and the same question for a while.
                        number = random.Next(8) == 0 ? Some() : number;
                        var record = new byte[AnimWire.Bytes];
                        AnimWire.Write(record, new AnimShared(random.Next(40) == 0 ? Some() : m.Anims.Duet?.Number ?? 0, number, (byte)(number == 0 ? 0 : 1 + random.Next(random.Next(5) == 0 ? 3 : 1)), parcel.Mark, Some(), (AnimReply)random.Next(6), (byte)random.Next(256),
                            random.Next(2) == 0, random.Next(2) == 0, new AnimBeat(0, random.NextDouble() * 9000 - 5, random.NextSingle() * 3), random.Next(2) == 0), 0);
                        if (random.Next(60) == 0)
                            random.NextBytes(record.AsSpan(5));

                        var plain = new byte[PairCrypto.LiveBytes];
                        BinaryPrimitives.WriteUInt64LittleEndian(plain, random.Next(40) == 0 ? (ulong)random.Next(5) : 9);
                        BinaryPrimitives.WriteInt64LittleEndian(plain.AsSpan(8), stage.Now);
                        plain[16] = 2;
                        record.CopyTo(plain, 17);
                        record.CopyTo(plain, 47);
                        stage.Box.Plant(MailKind.Live, address, PairCrypto.SealLive(stage.AriaMira, Aria, address, plain));
                    }

                    if (random.Next(25) == 0)
                        m.Ask(Aria, parcels[random.Next(2)]);
                    if (random.Next(60) == 0)
                        m.Anims.Stop();
                    if (random.Next(40) == 0)
                        m.Says = random.Next(3) switch { 0 => null, 1 => true, _ => false };
                    stage.Run(50);
                    began += m.Anims.Duet != null ? 1 : 0;
                    odd += m.Anims.Duet != null && !(m.Anims.Beat is { Speed: >= PaceModel.Least and <= PaceModel.Most } beat && double.IsFinite(beat.Where(m.Now)) && double.IsFinite(m.Clock) && AnimApart.Within(m.Anims.Apart).Near(m.Anims.Apart)) ? 1 : 0;
                }

                asked += m.Toasts;
                uncalled += m.Uncalled.Count;
            }

            t.Check($"a liar: 20 minutes of made-up words with good locks: something was on in {began} of 24000 frames and {asked} questions came, but {uncalled} times without the user's own yes or question, and with {odd} numbers that could not be",
                uncalled == 0 && odd == 0 && began > 1000 && asked > 20);
        }
        finally
        {
            PairLive.AskEvery = asks;
        }
    }
}
