using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> What two pairs play together, for whoever is near and paired with both: the word in the live box, who gets it, that it takes the word of both, and when it is over. </summary>
internal static partial class LoneTests
{
    private const string Juno = "Juno West@Omega", Nils = "Nils Reed@Omega";

    private static AnimParcel ForTwo(float seconds = 4f) => AnimParcel.Make("Sway", false, string.Empty, true, null, 0, Sways(seconds), Sways(seconds, 101))!;

    private static void WireOfTwo(T t)
    {
        var record = new byte[DuoWire.Bytes];
        var apart = new LineUpOffset(0.123f, -0.2f, 0.05f, 33.3f);
        var duo = new DuoSaid(0xFEEDF00D, true, false, apart);
        DuoWire.Write(record, new LoneSaid(9, 3, 0xCAFEBABE, new AnimBeat(1000, -2.5, 0.8f)), duo, 1500);
        var read = DuoWire.TryRead(record, 9000, out var back);
        t.Check($"two, watched: the word in the live box comes back, before it has begun too ({back.Beat.Clock:F2} s, {back.Duo})", read && back is { Boxes: 3, Mark: 0xCAFEBABE, Duo: { Couple: 0xFEEDF00D, Second: true, Here: false } two }
            && two.Apart.Near(apart) && Math.Abs(back.Beat.Clock + 2.0) < 0.002 && MathF.Abs(back.Beat.Speed - 0.8f) < 0.006f && record[..4].All(static b => b == 0));
        t.Check("two, watched: a word for one is not read as one for two, nor the other way round", !LoneWire.TryRead(record, 0, out _) && !Other(4, LoneWire.Kind));
        bool Other(int at, byte value)
        {
            var other = (byte[])record.Clone();
            other[at] = value;
            return DuoWire.TryRead(other, 0, out _);
        }

        t.Check("two, watched: another version, no boxes or too many, and a pace nobody has are not read", !Other(5, 2) && !Other(7, 0) && !Other(7, CoupleParcel.MostBoxes + 1) && !Other(20, 0) && !Other(20, 255) && !Other(0, 1));
        var none = record.AsSpan(21, 4).ToArray().All(static b => b == 0);
        var most = 0f;
        foreach (var put in new LineUpOffset[] { new(0.2f, -0.05f, -0.03f, 12f), new(-1f, 0f, 0.5f, 180f), new(0f, -1f, -0.5f, -179f), new(-0.7f, -0.7f, 0f, 0f), new(0.01f, 0f, 0f, 0f) })
        {
            var of = new byte[DuoWire.Bytes];
            DuoWire.Write(of, new LoneSaid(9, 3, 1, new AnimBeat(0, 1.0, 1f)), duo with { Host = put }, 0);
            most = MathF.Max(most, DuoWire.TryRead(of, 0, out var there) && there.Duo is { } said && said.Apart.Near(apart) && MathF.Abs(LineUpOffset.Wrap(said.Host.Turn - put.Turn)) < 0.6f ? System.Numerics.Vector3.Distance(said.Host.Local, put.Local) : 1f);
        }

        t.Check($"two, watched: where the one whose spot it is was put goes with it, to a centimetre ({most * 1000f:F1} mm), and nothing of it is as an Entwine from before writes it", none && back.Duo is { } plain && plain.Host == default && most < 0.009f);
        var walks = new byte[DuoWire.Bytes];
        DuoWire.Write(walks, new LoneSaid(9, 3, 1, new AnimBeat(0, 1.0, 1f), MayWalk: true), duo, 0);
        var alone = new byte[LoneWire.Bytes];
        LoneWire.Write(alone, new LoneSaid(9, 3, 1, new AnimBeat(0, 1.0, 1f), MayWalk: true), 0);
        t.Check("two, watched, and alone: that it goes on while they walk is said, and is not where nobody said so", !back.MayWalk && DuoWire.TryRead(walks, 0, out var strolls) && strolls is { MayWalk: true, Duo: { Second: true, Here: false } far } && far.Apart.Near(apart)
            && LoneWire.TryRead(alone, 0, out var stroll) && stroll.MayWalk);
        var (random, odd, any) = (new Random(5), 0, 0);
        for (var i = 0; i < 20000; i++)
        {
            random.NextBytes(record);
            record.AsSpan(0, 4).Clear();
            (record[4], record[5], record[7]) = (DuoWire.Kind, DuoWire.Version, (byte)random.Next(1, 4));
            record[20] = (byte)random.Next(20, 200);
            BitConverter.TryWriteBytes(record.AsSpan(16), random.Next(-30000, 90_000_000));
            if (!DuoWire.TryRead(record, 0, out var said))
                continue;
            any++;
            odd += said.Duo is { Couple: not 0 } of && of.Apart.IsFinite && of.Apart.Local.Length() < 1.2f && of.Host.IsFinite && of.Host.Local.Length() < 1.2f && said.Beat.Clock is >= -21.0 and <= 86401.0 ? 0 : 1;
        }

        t.Check($"two, watched: whatever is read has numbers that could be ({odd} of {any} without)", odd == 0 && any > 100);
        var (one, two2) = (RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32));
        t.Check("two, watched: the couple is the same from both of the two, and another for another animation or another two",
            PairCrypto.AnimCouple(one, 7, [1]) == PairCrypto.AnimCouple([.. one], 7, [1]) && PairCrypto.AnimCouple(one, 7, [1]) != PairCrypto.AnimCouple(one, 8, [1]) && PairCrypto.AnimCouple(one, 7, [1]) != PairCrypto.AnimCouple(two2, 7, [1])
            && PairCrypto.AnimCouple(one, 7, [1]) != PairCrypto.AnimCouple(one, 7, [2]));
    }

    /// <summary> Everybody's shares with one mailbox, and who is paired with whom. </summary>
    private sealed class Room
    {
        public readonly MemoryMailbox Box = new();
        public long Now = 1_000_000L;
        public readonly Dictionary<string, Side> Sides = new();
        private readonly Dictionary<(string, string), byte[]> secrets = new();
        public readonly HashSet<string> Older = new();

        /// <summary> 1.10.0: knows of two who play, but not of a long one. </summary>
        public readonly HashSet<string> BeforeLong = new();

        /// <summary> Whose words do not get to anybody. </summary>
        public readonly HashSet<string> Mute = new();
        public Action<Room>? Each;

        public void Pair(string one, string other)
        {
            foreach (var name in new[] { one, other })
                Sides.TryAdd(name, new Side(name, () => Now));
            secrets[(one, other)] = secrets[(other, one)] = RandomNumberGenerator.GetBytes(32);
        }

        public byte[] Secret(string one, string other) => secrets[(one, other)];

        public void Look()
        {
            foreach (var (name, side) in Sides)
            {
                var pals = secrets.Keys.Where(k => k.Item1 == name).Select(k => k.Item2).Order().ToArray();
                side.Share.See(name, side.Device, [.. pals.Select(p => (new AnimPal(p, p.Split('@')[0], 5, (ulong)p.Length), new PairLink { Identity = p, Name = p, Secret = Convert.ToBase64String(secrets[(name, p)]) }))],
                    pals.Where(p => !Older.Contains(p)).ToHashSet(), longs: pals.Where(p => !Older.Contains(p) && !BeforeLong.Contains(p)).ToHashSet());
            }
        }

        public void Go(int steps)
        {
            for (var i = 0; i < steps; i++)
            {
                Now += 100;
                Each?.Invoke(this);
                foreach (var side in Sides.Values)
                    side.Share.RoundAsync(Box, CancellationToken.None).Wait();
                foreach (var (from, to) in secrets.Keys)
                {
                    // A word that does not get there is none, not a word of nothing.
                    if (!Mute.Contains(from))
                        Sides[to].Share.Hear(from, Sides[from].Share.Says(to, out _));
                }

                foreach (var side in Sides.Values)
                    side.Share.Step();
            }
        }

        public DuoHeard[] At(string who) => [.. Sides[who].Share.HeardOfTwo];
        public bool Lies(string from, string to) => Enumerable.Range(0, CoupleParcel.MostBoxes).Any(i =>
        {
            var (secret, address) = (Secret(from, to), PairCrypto.AnimAddress(Secret(from, to), from, LoneParcel.Slot(i)));
            return Box.Peek(MailKind.Box, address) is { } blob && PairCrypto.TryOpenAnim(secret, from, address, blob, out var piece) && piece.Length > 0;
        });
    }

    /// <summary> A mailbox that takes so many boxes and then none, until it is told that it may again. </summary>
    private sealed class Tired(IMailbox box) : IMailbox
    {
        public int Left = int.MaxValue, Asked;

        public Task<PutResult> PutAsync(MailKind kind, string address, byte[] data, string token, CancellationToken cancel)
        {
            Asked++;
            return Left-- > 0 ? box.PutAsync(kind, address, data, token, cancel) : Task.FromResult(PutResult.Unreachable);
        }

        public Task<MailRead?> ReadAsync(MailKind kind, IReadOnlyList<string> addresses, IReadOnlyDictionary<string, string>? have, CancellationToken cancel, TimeSpan hold = default) => box.ReadAsync(kind, addresses, have, cancel, hold);
    }

    /// <summary> A long one of two: who watches with this Entwine sees it, 1.10.0 is given none of it, and a mailbox that is busy halfway gets the rest and not all of it again. </summary>
    private static void LongOfTwo(T t)
    {
        var room = new Room();
        foreach (var (one, other) in new[] { (Aria, Mira), (Aria, Bram), (Mira, Bram), (Aria, Nils), (Mira, Nils) })
            room.Pair(one, other);
        room.BeforeLong.Add(Nils);
        room.Look();
        var (parcel, clock) = (AnimsPairTests.Long(AnimParcel.MostBoxes), 0.0);
        room.Each = r =>
        {
            clock += 0.1;
            r.Sides[Aria].Share.PlaysWith(Mira, 4711, parcel, false, true, default, clock, 1f);
            r.Sides[Mira].Share.PlaysWith(Aria, 4711, parcel, true, false, default, clock, 1f);
        };
        room.Go(40);
        t.Check($"two, watched: a long one ({parcel.Bytes.Length} bytes) is seen whole", room.At(Bram) is [var seen] && seen.Parcel.Bytes.SequenceEqual(parcel.Bytes));
        t.Check("two, watched: 1.10.0 gets nothing of a long one, and it is known why", !room.Lies(Aria, Nils) && !room.Lies(Mira, Nils) && room.At(Nils).Length == 0 && room.Sides[Aria].Share.TooLongFor(Nils) && !room.Sides[Aria].Share.TooLongFor(Bram));
        room.Each = r =>
        {
            foreach (var side in r.Sides.Values)
                side.Share.Plays(null, 0.0, 1f);
        };
        room.Go(20);
        t.Check("two, watched: when a long one is over, all of its boxes are emptied", !room.Lies(Aria, Bram) && !room.Lies(Mira, Bram));

        var (now, box) = (1_000_000L, new Tired(new MemoryMailbox()));
        var share = new Side(Aria, () => now).Share;
        PairLink To(string who) => new() { Identity = who, Name = who, Secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) };
        var pals = new[] { Mira, Bram }.Select(p => (new AnimPal(p, p, 5, (ulong)p.Length), To(p))).ToArray();
        share.See(Aria, RandomNumberGenerator.GetBytes(32), pals, pals.Select(p => p.Item1.Identity).ToHashSet(), longs: pals.Select(p => p.Item1.Identity).ToHashSet());
        void Round(long wait)
        {
            share.PlaysWith(Mira, 7, parcel, false, true, default, now / 1000.0, 1f);
            now += wait;
            share.RoundAsync(box, CancellationToken.None).Wait();
        }

        Round(0);
        (box.Left, box.Asked) = (5, 0);
        Round(2000);
        var (first, there) = (box.Asked, share.Goes(Bram));
        (box.Left, box.Asked) = (int.MaxValue, 0);
        Round(6000);
        var boxes = (parcel.Bytes.Length + PairCrypto.CoupleHalf + PairCrypto.AnimLock + AnimParcel.BoxBytes - 1) / AnimParcel.BoxBytes;
        t.Check($"two, watched: a mailbox that stops after 5 of {boxes} boxes is asked for the other {boxes - 5} only ({first}, then {box.Asked})", first == 6 && !there && box.Asked == boxes - 5 && share.Goes(Bram));
    }

    private static void SharesOfTwo(T t)
    {
        // Aria and Mira play. Bram is paired with both, Juno with Aria alone, and Nils is an Entwine from before with both.
        var room = new Room();
        foreach (var (one, other) in new[] { (Aria, Mira), (Aria, Bram), (Mira, Bram), (Aria, Juno), (Aria, Nils), (Mira, Nils), (Bram, Juno) })
            room.Pair(one, other);
        room.Older.Add(Nils);
        room.Look();

        var (parcel, clock, number, swapped, apart) = (ForTwo(), 0.0, (ushort)4711, false, LineUpOffset.Zero);
        var put = LineUpOffset.Zero;
        var (ariaSays, miraSays) = (true, true);
        AnimParcel? on = parcel;
        room.Each = r =>
        {
            clock += 0.1;
            Plays(r.Sides[Aria].Share, Mira, ariaSays, second: swapped, here: true);
            Plays(r.Sides[Mira].Share, Aria, miraSays, second: !swapped, here: false);
        };
        void Plays(LoneShare share, string with, bool says, bool second, bool here)
        {
            if (on != null && says)
                share.PlaysWith(with, number, on, second, here, apart, clock, 1f, put);
            else
                share.Plays(null, 0.0, 1f);
        }

        t.Check("two, watched: there is somebody to show it to beside the partner, and nobody where there is only the partner",
            room.Sides[Aria].Share.AnySeesWith(Mira) && room.Sides[Mira].Share.AnySeesWith(Aria) && !room.Sides[Juno].Share.AnySeesWith(Nils));
        room.Go(40);
        var seen = room.At(Bram);
        var first2 = seen.Length > 0 ? seen[0] : new DuoHeard(default, default, 0, 0, parcel, default, default);
        t.Check($"two, watched: who is paired with both sees it once, on the right bodies and at the same place in it ({seen.Length})", seen is [{ HostPart: 0 } first] && first.Host.Identity == Aria && first.Guest.Identity == Mira
            && first.Parcel.Bytes.SequenceEqual(parcel.Bytes) && Math.Abs(first.Beat.Where(room.Now) - clock) < 0.15);
        t.Check("two, watched: who is paired with one of them alone sees nothing, nor does an Entwine from before, nor the two themselves", room.At(Juno).Length == 0 && room.At(Nils).Length == 0 && room.At(Aria).Length == 0 && room.At(Mira).Length == 0
            && room.Sides.Values.All(static side => side.Share.Heard.Count == 0));
        t.Check("two, watched: nothing of it lies in the boxes for the partner or for an Entwine from before", !room.Lies(Aria, Mira) && !room.Lies(Mira, Aria) && !room.Lies(Aria, Nils) && !room.Lies(Mira, Nils) && room.Lies(Aria, Bram));

        // Juno has the half of one of them and makes the other up, with an animation of her own under it: nobody is drawn anywhere on her word.
        var (host, guest) = (CoupleParcel.Make(parcel, room.Secret(Aria, Mira), number, true, first2.Couple), CoupleParcel.Make(parcel, room.Secret(Aria, Mira), number, false, first2.Couple));
        var (made, hers) = (RandomNumberGenerator.GetBytes(PairCrypto.CoupleHalf), ForTwo(2.5f));
        var forged = CoupleParcel.Read([.. made, .. PairCrypto.SealCouple(made, guest.Bytes[..PairCrypto.CoupleHalf], first2.Couple, hers.Bytes)]);
        t.Check("two, watched: what the two really say opens, and a made-up half with another animation under it does not", CoupleParcel.Open(host, guest, first2.Couple) != null && CoupleParcel.Open(forged, guest, first2.Couple) == null);

        // What Juno has from Aria is no use without what Mira would give: nothing of it can be read, nor told from any other.
        var secret = room.Secret(Aria, Juno);
        var taken = Enumerable.Range(0, CoupleParcel.MostBoxes).SelectMany(i =>
        {
            var address = PairCrypto.AnimAddress(secret, Aria, LoneParcel.Slot(i));
            return room.Box.Peek(MailKind.Box, address) is { } blob && PairCrypto.TryOpenAnim(secret, Aria, address, blob, out var piece) ? piece : [];
        }).ToArray();
        var halfOnly = CoupleParcel.Read(taken);
        t.Check($"two, watched: who is paired with one of them alone cannot read what lies there for them either ({taken.Length} bytes)", taken.Length > parcel.Bytes.Length && taken.AsSpan().IndexOf("Sway"u8) < 0
            && CoupleParcel.Open(halfOnly, halfOnly, first2.Couple) == null && CoupleParcel.Open(halfOnly, CoupleParcel.Read(RandomNumberGenerator.GetBytes(200)), first2.Couple) == null);

        (swapped, apart) = (true, new LineUpOffset(0.2f, 0f, 0f, 0f));
        room.Go(5);
        t.Check("two, watched: the parts changed and the two set apart, it is so for who watches", room.At(Bram) is [{ HostPart: 1 } changed] && changed.Host.Identity == Aria && changed.Apart.Near(apart));

        put = new LineUpOffset(0f, 0f, -0.1f, 30f);
        room.Go(15);
        t.Check("two, watched: the one whose spot it is moved, and who watches has them there", room.At(Bram) is [{ } moved] && moved.Off.Near(put) && moved.Apart.Near(apart));

        miraSays = false;
        room.Go(5);
        var half = room.At(Bram).Length;
        miraSays = true;
        room.Go(40);
        t.Check($"two, watched: when one of the two does not let it be seen it is not, and with the word of both it is again ({half}, {room.At(Bram).Length})", half == 0 && room.At(Bram).Length == 1);

        var before = room.At(Bram)[0].Couple;
        (number, clock) = (4712, 0.0);
        room.Go(20);
        t.Check("two, watched: the same animation begun anew is another one", room.At(Bram) is [{ } anew] && anew.Couple != before && anew.Beat.Where(room.Now) < 2.5);

        room.Mute.Add(Mira);
        room.Go(100);
        t.Check("two, watched: nothing heard of one of the two for a while, and it is over", room.At(Bram).Length == 0);
        room.Mute.Clear();
        room.Go(5);

        on = null;
        room.Go(5);
        t.Check("two, watched: over is over, and it is taken out of the boxes", room.At(Bram).Length == 0 && !room.Lies(Aria, Bram) && !room.Lies(Mira, Bram) && !room.Lies(Aria, Juno));

        // Juno would like Bram to believe that she and Aria play: she knows neither what the two share nor has Aria's word for it.
        on = parcel;
        room.Go(40);
        var real = room.At(Bram).Single().Couple;
        var bram = room.Sides[Bram].Share;
        bram.Hear(Juno, new LoneSaid(0, 1, parcel.Mark, new AnimBeat(room.Now, clock, 1f), new DuoSaid(real ^ 1, !swapped, false, default)));
        bram.Step();
        var lie = bram.HeardOfTwo.Count == 1 && bram.HeardOfTwo.All(static heard => heard.Host.Identity == Aria && heard.Guest.Identity == Mira);
        bram.Hear(Juno, new LoneSaid(0, 1, parcel.Mark, new AnimBeat(room.Now, clock, 1f), new DuoSaid(real, !swapped, false, default)));
        bram.Step();
        t.Check("two, watched: somebody else's word never puts them, or anybody, into it", lie && bram.HeardOfTwo.All(static heard => heard.Guest.Identity != Juno && heard.Host.Identity != Juno));
    }
}
