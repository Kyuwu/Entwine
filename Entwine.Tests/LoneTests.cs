using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> What somebody plays alone, for the pairs near them: the word in the live box, the parcel, who gets it and when it is over, and what is believed of one that comes from a pair. </summary>
internal static partial class LoneTests
{
    private const string Aria = "Aria Vale@Omega", Mira = "Mira Sol@Omega", Bram = "Bram Oak@Omega";

    /// <summary> Somebody alone whose hips go as said and whose hands go to a place against the hips, if any. </summary>
    private static BoneMotion Moves(Func<float, Vector3> hips, float seconds = 4f, Func<ClipBody, int, float, Vector3?>? puts = null, int model = 801)
    {
        var body = AnimsClipFiles.Person(0, model);
        var root = body.IndexOf("n_hara");
        var file = ClipFile.Read(AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(Enumerable.Range(0, body.Names.Length).ToArray(), seconds,
            (b, time) => b == root ? AnimsClipFiles.At(hips(time) + Vector3.UnitY, Quaternion.Identity) : puts?.Invoke(body, b, time) is { } put ? body.Rest[b] with { Translation = new Vector4(put, 0f) } : body.Rest[b])).Write(), (short)model, 0, ("cbem_x_2lp", 0, 0)));
        var clip = file.Of(file.Pap.Entries[0]);
        return BoneMotion.Make(clip, ClipTracks.Open(clip, body)!, body, longest: LoneParcel.Longest)!;
    }

    private static BoneMotion Sways(float seconds = 4f, int model = 801) => Moves(s => new Vector3(0.1f * MathF.Sin(MathF.Tau * s / 2f), 0f, 0f), seconds, model: model);

    private static LoneParcel Parcel(BoneMotion? of = null, bool adult = false, BoneMotion? into = null) => LoneParcel.Make(adult, of ?? Sways(), into, _ => false, out _)!;

    public static void Run(T t)
    {
        Wire(t);
        Parcels(t);
        Judges(t);
        Shares(t);
        Ends(t);
        WireOfTwo(t);
        SharesOfTwo(t);
        LongOfTwo(t);
    }

    private static void Wire(T t)
    {
        var record = new byte[LoneWire.Bytes];
        var said = new LoneSaid(700, 5, 0xCAFEBABE, new AnimBeat(1000, 12.5, 0.8f));
        LoneWire.Write(record, said, 1500);
        var read = LoneWire.TryRead(record, 9000, out var back);
        t.Check($"alone: the word in the live box comes back, the clock as it is when the mailbox has it ({back.Beat.Clock:F2} s)", read && back.Number == 700 && back.Boxes == 5 && back.Mark == 0xCAFEBABE && Math.Abs(back.Beat.Clock - 12.9) < 0.01 && MathF.Abs(back.Beat.Speed - 0.8f) < 0.01f
            && record[0] == 0 && record[1] == 0 && record[2] == 0 && record[3] == 0);
        bool Bad(int at, byte value)
        {
            var other = (byte[])record.Clone();
            other[at] = value;
            return !LoneWire.TryRead(other, 0, out _);
        }

        t.Check("alone: another kind or version, no boxes or too many, and a pace nobody has are not read", Bad(4, 21) && Bad(5, 2) && Bad(8, 0) && Bad(8, LoneParcel.MostBoxes + 1) && Bad(17, 0) && Bad(17, 255) && Bad(16, 0x7F));
        var (random, odd) = (new Random(3), 0);
        for (var i = 0; i < 20000; i++)
        {
            random.NextBytes(record);
            (record[4], record[5]) = (LoneWire.Kind, LoneWire.Version);
            if (LoneWire.TryRead(record, 0, out var any) && !(any.Boxes is > 0 and <= LoneParcel.MostBoxes && any.Number != 0 && any.Beat.Speed is >= PaceModel.Least and <= PaceModel.Most && Math.Abs(any.Beat.Clock) < 100_000))
                odd++;
        }

        t.Check($"alone: whatever is read has numbers that could be ({odd} without)", odd == 0);
    }

    private static void Parcels(T t)
    {
        var into = Moves(s => new Vector3(-0.3f * (1f - s), 0f, 0f), 1f);
        var parcel = Parcel(adult: true, into: into);
        var read = LoneParcel.Read((byte[])parcel.Bytes.Clone());
        t.Check($"alone, sent: the movement and the way into it come back, that it is for adults, and nothing says what it is called ({parcel.Bytes.Length} bytes)", read is { Adult: true, Into.Duration: 1f, Boxes: 1 } && read.Movement.Write().SequenceEqual(Sways().Write()) && read.Mark == parcel.Mark);
        var (random, others, whole) = (new Random(9), new List<string>(), 0);
        for (var i = 0; i < 3000; i++)
        {
            var bytes = (byte[])parcel.Bytes.Clone();
            for (var k = random.Next(1, 6); k > 0; k--)
                bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
            if (i % 5 == 0)
                bytes = bytes[..random.Next(bytes.Length)];
            if (i % 11 == 0)
                bytes = RandomNumberGenerator.GetBytes(random.Next(1, 9000));
            try
            {
                var made = LoneParcel.Read(bytes);
                LoneJudge.Look(made, model => AnimsClipFiles.Person(0, model));
                whole++;
            }
            catch (InvalidDataException)
            {
            }
            catch (Exception e)
            {
                others.Add(e.GetType().Name);
            }
        }

        t.Check($"alone, sent: 3,000 bent ones do no harm, also where they are looked at ({whole} read; {string.Join(", ", others.Distinct())})", others.Count == 0 && whole > 5);
        bool Refused(Func<LoneParcel?> make)
        {
            try
            {
                return make() == null;
            }
            catch (InvalidDataException)
            {
                return true;
            }
        }

        t.Check("alone, sent: none for a body that takes no part, and no way in of another body", Refused(() => Parcel(Sways(model: 1101))) && Refused(() => Parcel(into: Moves(_ => default, 1f, model: 101))) && !Refused(() => Parcel(Sways(200f))));
    }

    private static void Judges(T t)
    {
        static ClipBody Of(int model) => AnimsClipFiles.Person(0, model);
        var sways = LoneJudge.Look(Parcel(), Of);
        t.Check($"alone, looked at: somebody who sways is an everyday one ({sways})", sways == (false, true));
        t.Check("alone, looked at: the sender's word only makes it stricter", LoneJudge.Look(Parcel(adult: true), Of) == (true, true));
        t.Check("alone, looked at: somebody who goes far from their spot, or under the floor, is laid on nobody", !LoneJudge.Look(Parcel(Moves(s => new Vector3(4f * MathF.Sin(MathF.Tau * s / 4f), 0f, 0f))), Of).Holds && !LoneJudge.Look(Parcel(Moves(_ => new Vector3(0f, -2.5f, 0f))), Of).Holds);

        // Both hands where they are in one for adults for eight seconds, in the middle of half a minute of standing about: called an everyday one, and it is not.
        Vector3? Hands(ClipBody body, int bone, float time)
        {
            if (time is < 12f or > 20f || body.Names[bone] is not ("j_te_l" or "j_te_r"))
                return null;
            Vector3 Place(int of)
            {
                var (place, turn) = (Vector3.Zero, Quaternion.Identity);
                for (var b = of; b >= 0; b = body.Parents[b])
                {
                    turn = Quaternion.Normalize(body.Rest[b].Rotation);
                    place = new Vector3(body.Rest[b].Translation.X, body.Rest[b].Translation.Y, body.Rest[b].Translation.Z) + Vector3.Transform(place, turn);
                }

                return place;
            }

            // Every bone of the made-up body is turned as the world is, so what is between two places is what is between the bones.
            return Place(body.IndexOf("j_kosi")) + new Vector3(0f, -0.08f, 0.08f) - Place(body.Parents[bone]);
        }

        var hidden = LoneJudge.Look(Parcel(Moves(_ => default, 30f, Hands)), Of);
        // The same for a second at the very end, after a long everyday one; and none of it without that second.
        Vector3? Late(ClipBody body, int bone, float time) => time < 7.5f ? null : Hands(body, bone, 15f);
        t.Check("alone, looked at: a second at the very end of it too", LoneJudge.Look(Parcel(Moves(_ => default, 8.5f, Late)), Of) == (true, true) && LoneJudge.Look(Parcel(Moves(_ => default, 8.5f)), Of) == (false, true));
        t.Check($"alone, looked at: from beginning to end, so a piece in the middle that is for adults is found whatever it is called ({hidden})", hidden.Adult);
    }

    private sealed class Side
    {
        public readonly LoneShare Share;
        public readonly string Name;
        public readonly byte[] Device = RandomNumberGenerator.GetBytes(32);
        public Side(string name, Func<long> ticks) => (Name, Share) = (name, new LoneShare(ticks));
    }

    private static void Shares(T t)
    {
        var (box, now) = (new MemoryMailbox(), 1_000_000L);
        byte[] Secret() => RandomNumberGenerator.GetBytes(32);
        var (first, second) = (Secret(), Secret());
        var (a, m, b) = (new Side(Aria, () => now), new Side(Mira, () => now), new Side(Bram, () => now));
        PairLink To(string who, byte[] secret) => new() { Identity = who, Name = who, Secret = Convert.ToBase64String(secret) };
        void Look(bool bramKnows = true)
        {
            a.Share.See(Aria, a.Device, bramKnows ? [(new AnimPal(Mira, "Mira Sol", 5, 55), To(Mira, first)), (new AnimPal(Bram, "Bram Oak", 6, 66), To(Bram, second))] : [(new AnimPal(Mira, "Mira Sol", 5, 55), To(Mira, first))]);
            m.Share.See(Mira, m.Device, [(new AnimPal(Aria, "Aria Vale", 7, 77), To(Aria, first))]);
            b.Share.See(Bram, b.Device, [(new AnimPal(Aria, "Aria Vale", 8, 88), To(Aria, second))]);
        }

        LoneParcel? plays = null;
        var clock = 0.0;
        void Go(int steps, bool hears = true)
        {
            for (var i = 0; i < steps; i++)
            {
                now += 100;
                clock += 0.1;
                a.Share.Plays(plays, clock, 1f);
                foreach (var side in new[] { a, m, b })
                    side.Share.RoundAsync(box, CancellationToken.None).Wait();
                if (hears)
                {
                    m.Share.Hear(Aria, a.Share.Says(Mira, out _));
                    b.Share.Hear(Aria, a.Share.Says(Bram, out _));
                }

                foreach (var side in new[] { a, m, b })
                    side.Share.Step();
            }
        }

        Look();
        Go(5);
        var nothing = box.Puts;
        plays = Parcel();
        clock = 0.0;
        Go(5);
        var early = box.Puts;
        Go(30);
        var (atMira, atBram) = (m.Share.Heard.SingleOrDefault(), b.Share.Heard.SingleOrDefault());
        t.Check($"alone, shared: every pair near who knows of it gets it, once it has been on for a moment, and at the same place in it ({nothing}, {early} and {box.Puts} boxes written)", nothing == 0 && early == 0 && atMira != null && atBram != null
            && atMira.Parcel.Bytes.SequenceEqual(plays.Bytes) && atMira.Pal.ObjectIndex == 7 && Math.Abs(atMira.Beat.Where(now) - clock) < 0.15 && a.Share.Heard.Count == 0);
        t.Check("alone, shared: each pair has boxes of their own, locked for them", box.Puts == 2 && plays.Boxes == 1);

        // Who clicks through a few sends the one they stay with.
        var puts = box.Puts;
        for (var i = 0; i < 5; i++)
        {
            plays = Parcel(Sways(3f + i * 0.5f));
            Go(4);
        }

        Go(30);
        t.Check($"alone, shared: clicked through five, only the last goes out ({box.Puts - puts} boxes)", box.Puts - puts == 2 && m.Share.Heard.Single().Parcel.Mark == plays.Mark);

        // The mailbox is away for ten seconds, just as another one begins: it comes once the mailbox does.
        box.Reachable = false;
        plays = Parcel(Sways(2.5f));
        Go(100);
        var away = m.Share.Heard.Count == 0 || m.Share.Heard.Single().Parcel.Mark != plays.Mark;
        box.Reachable = true;
        Go(80);
        t.Check("alone, shared: with the mailbox away for ten seconds it gets there after all", away && m.Share.Heard.SingleOrDefault()?.Parcel.Mark == plays.Mark && b.Share.Heard.SingleOrDefault()?.Parcel.Mark == plays.Mark);

        // Bram is no longer near: his boxes are emptied, and he sees nothing any more.
        Look(bramKnows: false);
        Go(5);
        t.Check("alone, shared: one who is no longer near has nothing of it any more", b.Share.Heard.Count == 0 && m.Share.Heard.Count == 1);

        plays = null;
        Go(5);
        t.Check("alone, shared: over is over for them too, and it is taken out of the boxes", m.Share.Heard.Count == 0 && Lies(first, Aria) && Lies(second, Aria));

        // Over while the mailbox is away: taken out once it is back. And with the user gone in that moment too.
        foreach (var gone in new[] { false, true })
        {
            Look();
            plays = Parcel(Sways(gone ? 2f : 3.5f));
            Go(40);
            var there = !Lies(first, Aria) && !Lies(second, Aria);
            box.Reachable = false;
            plays = null;
            if (gone)
                a.Share.See(string.Empty, a.Device, []);
            Go(80);
            var still = !Lies(first, Aria);
            box.Reachable = true;
            Go(60);
            t.Check($"alone, shared: over while the mailbox was away{(gone ? " and the user had logged out" : string.Empty)}, it is taken out once that is back", there && still && Lies(first, Aria) && Lies(second, Aria));
        }

        // The same pair is there again before their old boxes were emptied: that never takes the new one away.
        Look();
        plays = Parcel(Sways(3f));
        Go(40);
        box.Reachable = false;
        a.Share.See(string.Empty, a.Device, []);
        Go(20);
        box.Reachable = true;
        Look();
        plays = Parcel(Sways(4.5f));
        Go(120);
        t.Check("alone, shared: back again before that was done, the new one stays", !Lies(first, Aria) && m.Share.Heard.SingleOrDefault()?.Parcel.Mark == plays.Mark);

        // Another mailbox is set: what is left goes with the old one, and the new one gets none of it.
        a.Share.See(string.Empty, a.Device, []);
        var rest = a.Share.HandOver();
        var other = new MemoryMailbox();
        a.Share.RoundAsync(other, CancellationToken.None).Wait();
        a.Share.FinishAsync(rest, box, CancellationToken.None).Wait();
        t.Check($"alone, shared: with another mailbox the old one is emptied and the new one gets nothing ({other.Puts})", other.Puts == 0 && Lies(first, Aria) && Lies(second, Aria));
        Look(bramKnows: false);

        // Held still in group pose nothing new is told, and for them it goes on.
        plays = Parcel();
        Go(40);
        var told = 0;
        for (var i = 0; i < 50; i++)
        {
            now += 100;
            a.Share.Says(Mira, out var news);
            told += news ? 1 : 0;
        }

        t.Check($"alone, shared: held still in group pose it goes on for the pairs, and nothing is said anew ({told})", told == 0);
        clock += 5.0;
        plays = null;
        Go(5);

        // The user's line is gone in the middle of it.
        plays = Parcel();
        Go(40);
        var on = m.Share.Heard.Count == 1;
        Go(100, hears: false);
        t.Check("alone, shared: nothing heard of a pair for a while, and it is over on their screen", on && m.Share.Heard.Count == 0);

        // Another character logs in: what lay there for the last one is taken away.
        a.Share.See(string.Empty, a.Device, []);
        a.Share.FinishAsync(a.Share.HandOver(), box, CancellationToken.None).Wait();
        t.Check("alone, shared: with pairing off nothing stays in a box", Lies(first, Aria) && Lies(second, Aria));

        // True when nothing is in that pair's boxes.
        bool Lies(byte[] secret, string of)
        {
            for (var i = 0; i < LoneParcel.MostBoxes; i++)
            {
                var address = PairCrypto.AnimAddress(secret, of, LoneParcel.Slot(i));
                if (box.Peek(MailKind.Box, address) is { } blob && (!PairCrypto.TryOpenAnim(secret, of, address, blob, out var piece) || piece.Length > 0))
                    return false;
            }

            return true;
        }
    }

    /// <summary> What a pair says is only ever about them, and one that lies about what is in the boxes shows nothing. </summary>
    private static void Ends(T t)
    {
        var (box, now, secret) = (new MemoryMailbox(), 5_000_000L, RandomNumberGenerator.GetBytes(32));
        var me = new LoneShare(() => now);
        me.See(Aria, RandomNumberGenerator.GetBytes(32), [(new AnimPal(Mira, "Mira Sol", 5, 55), new PairLink { Identity = Mira, Name = Mira, Secret = Convert.ToBase64String(secret) })]);
        me.Hear(Bram, new LoneSaid(1, 1, 5, new AnimBeat(now, 0.0, 1f)));
        me.Step();
        var stranger = me.Heard.Count == 0;
        var asks = box.Reads;
        for (var i = 0; i < 60; i++)
        {
            now += 500;
            me.Hear(Mira, new LoneSaid(1, 3, 12345, new AnimBeat(now, 0.0, 1f)));
            me.RoundAsync(box, CancellationToken.None).Wait();
            me.Step();
        }

        t.Check($"alone, shared: nothing is taken from who is no pair, and a pair who says there is something where there is nothing is looked for a few times and no more ({box.Reads - asks})", stranger && me.Heard.Count == 0 && box.Reads - asks is > 0 and <= 5);
    }
}
