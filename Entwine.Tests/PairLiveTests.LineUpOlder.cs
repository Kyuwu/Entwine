using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> The line-up with a pair who still has 1.8, which shows it up to 1.5 m off and 0.5 m up or down and leaves a record with more in it unread. </summary>
internal static partial class PairLiveTests
{
    /// <summary> The line-up as 1.8 has it: how it reads the records of a box, what it takes over of them, and its button. Copied from there, not from here. </summary>
    private sealed class Line18
    {
        public bool On, Touched, Dirty;
        private bool mine = true, moveSelf;
        private ushort rev;
        private uint heard;
        public LineUpOffset Offset;

        /// <summary> The line-up in a box of a pair's, as 1.8 finds it: the first record of that kind it can read. </summary>
        public static LineUpShared? In(ReadOnlySpan<byte> box)
        {
            for (var i = 0; i < box[16]; i++)
            {
                var record = box.Slice(17 + i * 30, 30);
                if (record[4] == 17 && TryRead(record, out var said))
                    return said;
            }

            return null;
        }

        private static bool TryRead(ReadOnlySpan<byte> record, out LineUpShared shared)
        {
            shared = default;
            if (BinaryPrimitives.ReadUInt32LittleEndian(record) != 0)
                return false;

            int forward = BinaryPrimitives.ReadInt16LittleEndian(record[8..]);
            int right = BinaryPrimitives.ReadInt16LittleEndian(record[10..]);
            int up = BinaryPrimitives.ReadInt16LittleEndian(record[12..]);
            int turn = BinaryPrimitives.ReadInt16LittleEndian(record[14..]);
            if (Math.Abs(forward) > 1500 || Math.Abs(right) > 1500 || Math.Abs(up) > 500 || turn <= -18000 || turn > 18000)
                return false;

            var flags = record[5];
            shared = new LineUpShared(BinaryPrimitives.ReadUInt16LittleEndian(record[6..]), (flags & 1) != 0, new LineUpOffset(forward / 1000f, right / 1000f, up / 1000f, turn / 100f), (flags & 2) != 0,
                BinaryPrimitives.ReadUInt32LittleEndian(record[16..]), SenderMoves: (flags & 4) != 0);
            return true;
        }

        public LineUpShared Share() => new(rev, On, Offset, mine, heard, SenderMoves: moveSelf);

        public void Press()
        {
            On = !On;
            rev++;
            Dirty = Touched = true;
        }

        /// <summary> Its "/entwine lineup reset", which it takes while it is off as well. </summary>
        public void Reset()
        {
            (Offset, mine) = (LineUpOffset.Zero, true);
            rev++;
            Dirty = Touched = true;
        }

        public void Hear(in LineUpShared theirs, bool theirsWinsTies)
        {
            var apart = theirs.From != 0 && theirs.From != heard && !theirs.HeardYou;
            var heardBefore = heard;
            if (theirs.From != 0)
                heard = theirs.From;

            var same = theirs.On == On && theirs.Offset == Offset && !theirs.InSenderFrame == mine && !theirs.SenderMoves == moveSelf;
            var next = theirs.Rev;
            if (apart && Touched)
            {
                next = LineUpState.Later(rev, theirs.Rev);
                if (!same)
                {
                    next++;
                    Dirty = true;
                }

                if (same || heardBefore == 0)
                {
                    rev = next;
                    return;
                }
            }
            else if (!apart && !(theirs.Rev != rev ? LineUpState.Newer(theirs.Rev, rev) : theirsWinsTies && !same))
            {
                return;
            }

            (rev, On, Offset, mine, moveSelf, Touched) = (next, theirs.On, theirs.Offset, !theirs.InSenderFrame, !theirs.SenderMoves, true);
        }
    }

    /// <summary> This Entwine's screen and one of 1.8, through the real live work and a mailbox in memory; either may be the one who wins when both change it at once. </summary>
    private sealed class WithOlder
    {
        private readonly Clock clock = new();
        private readonly FarBox box;
        private readonly byte[] secret = new byte[32], device = new byte[32], olderDevice = new byte[32];
        private readonly string me, them;
        private readonly PairLive older;
        private PairLive live;
        public LineUpState Here = new();
        public readonly Line18 There = new();

        /// <summary> The two stand 2 m apart, face to face. </summary>
        public static readonly LineUpOffset Real = new(2f, 0f, 0f, 180f);

        public WithOlder(bool meFirst)
        {
            box = new FarBox(clock);
            (me, them) = meFirst ? (Aria, Mira) : (Mira, Aria);
            olderDevice[0] = 1;
            (live, older) = (Make(me, them, device), Make(them, me, olderDevice));
        }

        private PairLive Make(string own, string other, byte[] from)
        {
            var made = new PairLive(box, clock.Read, clock.Read);
            made.Update(own, from, [Link(other, secret)], [Link(other, secret)], Everyone, tellActs: false, hearActs: false);
            return made;
        }

        /// <summary> This plugin starts anew; the other's goes on. </summary>
        public void Restart() => (live, Here) = (Make(me, them, device), new LineUpState());

        public WithOlder Rounds(int count = 12)
        {
            var heard = new List<LineUpIn>();
            for (var k = 0; k < count; k++)
            {
                if (live.SayLineUp(them, Here.Touched ? Here.Share() : null, Here.Dirty))
                    Here.Dirty = false;
                if (older.SayLineUp(me, There.Touched ? There.Share() : null, There.Dirty))
                    There.Dirty = false;
                live.WriteAsync(default).Wait();
                older.WriteAsync(default).Wait();
                clock.Pass(150);
                live.ReadAsync(default).Wait();
                older.ReadAsync(default).Wait();
                heard.Clear();
                live.TakeLineUps(heard);
                foreach (var one in heard)
                    Here.Hear(one.Shared, one.TheirsWinsTies);
                heard.Clear();
                older.TakeLineUps(heard);

                // The live work of 1.8 is this one's; what it finds in the box is its own.
                var address = PairCrypto.LiveAddress(secret, me);
                foreach (var one in heard)
                {
                    if (PairCrypto.TryOpenLive(secret, me, address, box.Written[box.Latest(address, long.MaxValue)].Data, out var plain) && Line18.In(plain) is { } said)
                        There.Hear(said with { From = one.Shared.From, HeardYou = one.Shared.HeardYou }, one.TheirsWinsTies);
                }

                clock.Pass(150);
            }

            return this;
        }

        public string Says() => $"{(Here.On ? "on" : "off")} here, {(There.On ? $"on there {There.Offset.Forward:0.##} m, {There.Offset.Up:0.##} up" : "off there")}";
    }

    private static void LineUpOlder(T t)
    {
        foreach (var first in new[] { true, false })
        {
            // Two stand 2 m apart: Adjust, Line up, Reset, Line up again and let go; then once more from Reset.
            var two = new WithOlder(first);
            var said = new List<string>();
            var right = true;
            void Now(string what, bool here, bool there, float ahead = 0f)
            {
                two.Rounds();
                said.Add($"{what}: {two.Says()}");
                right &= two.Here.On == here && two.There.On == there && (!there || MathF.Abs(two.There.Offset.Forward - ahead) < 1e-4f);
            }

            two.Here.Begin(WithOlder.Real);
            Now("Adjust", true, false);
            two.Here.LineUp();
            Now("Line up", true, true);
            two.Here.Back(WithOlder.Real);
            Now("Reset", true, false);
            two.Here.LineUp();
            Now("Line up", true, true);
            two.Here.Toggle();
            Now("let go", false, false);
            two.Here.Begin(LineUpOffset.Zero);
            Now("Line up", true, true);
            two.Here.Back(WithOlder.Real);
            two.Here.Toggle();
            Now("Reset and let go", false, false);
            t.Check($"line-up with a pair on 1.8, 2 m apart{(first ? string.Empty : ", theirs winning ties")}: their screen shows what it can, is off where it cannot, and always hears that it is over; saying that back changes nothing here ({string.Join("; ", said)})", right);

            // From 1.2 m by steps past what theirs shows and back; up likewise; and let go while past it.
            (two, right) = (new WithOlder(first), true);
            said.Clear();
            two.Here.Begin(WithOlder.Real with { Forward = 1.2f });
            Now("1.2 m", true, true, 1.2f);
            for (var k = 0; k < 4; k++)
                two.Here.Nudge(LineUpAxis.Forward, 1, LineUpStep.Big);
            Now("1.6 m", true, false);
            two.Here.Nudge(LineUpAxis.Forward, -1, LineUpStep.Big);
            Now("1.5 m", true, true, 1.5f);
            for (var k = 0; k < 11; k++)
                two.Here.Nudge(LineUpAxis.Up, 1, LineUpStep.Big);
            Now("55 cm up", true, false);
            two.Here.Toggle();
            Now("let go", false, false);
            t.Check($"line-up with a pair on 1.8, nudged{(first ? string.Empty : ", theirs winning ties")}: on theirs up to 1.5 m and 0.5 m up, off past it, back on when back ({string.Join("; ", said)})", right);

            // Theirs may press while this one is past what it shows; and this plugin may start anew while they go on.
            (two, right) = (new WithOlder(first), true);
            said.Clear();
            two.Here.Begin(WithOlder.Real);
            Now("Adjust", true, false);
            two.There.Press();
            Now("pressed there", true, true, 1.5f);
            var follows = MathF.Abs(two.Here.Rows.Forward - 1.5f) < 1e-4f;
            two.There.Press();
            Now("pressed there again", false, false);
            two.Restart();
            two.Here.Begin(WithOlder.Real);
            Now("started anew, Adjust", true, false);
            two.There.Reset();
            Now("reset there", true, false);
            follows &= two.Here.Rows == WithOlder.Real;
            two.Here.LineUp();
            Now("Line up", true, true);
            t.Check($"line-up with a pair on 1.8, pressed there{(first ? string.Empty : ", theirs winning ties")}: their press counts here too, and so does this one's after its plugin started anew; their reset while it is off there takes nothing from here ({string.Join("; ", said)})", right && follows);
        }

        // Two of this Entwine, 2 m apart, as before: all of it on both, each from the first record; the second is for an older one.
        var both = new LineUpTwo();
        both.LineA.Begin(WithOlder.Real);
        var took = both.Settle();
        both.Rounds(10);
        var far = both.Agree() && both.LineM.On && both.LineM.View == WithOlder.Real.Inverse() && both.Kinds().SequenceEqual(new[] { LineUpWire.Kind, LineUpWire.Kind });
        both.LineA.Nudge(LineUpAxis.Up, 1, LineUpStep.Big);
        both.LineA.Toggle();
        both.Rounds(10);
        t.Check($"line-up through pairing: two on this Entwine keep all of it 2 m apart (after {took:F1} s {both.Says()}, Mira's view {both.LineM.View})", far && took <= 2.4f && both.Agree() && !both.LineM.On && both.LineM.Offset.Up == 0.05f);

        // A box full of pets: the word for an older one takes a pet's place, never a hold's.
        var (clock, secret) = (new Clock(), new byte[32]);
        var box = new FarBox(clock);
        var aria = new PairLive(box, clock.Read, clock.Read);
        aria.Update(Aria, new byte[32], [Link(Mira, secret)], [Link(Mira, secret)], Everyone);
        aria.Did(Hold(1, Mira));
        for (var k = 2; k <= 14; k++)
            aria.Did(Pet(k, Mira));
        aria.SayIntimate(Mira, SaysOn, new IntimateShared(3, 4, false, 0), true);
        aria.SayLineUp(Mira, new LineUpShared(4, true, WithOlder.Real, true, Still: LineUpOffset.Zero), true);
        aria.WriteAsync(default).Wait();
        var kinds = Kinds(box, PairCrypto.LiveAddress(secret, Aria), secret);
        t.Check($"line-up through pairing: a full box with the line-up 2 m apart holds both words for it and keeps the hold ([{string.Join(",", kinds)}])",
            kinds.Count == 10 && kinds.Count(k => k == (byte)ActKind.Hold) == 1 && kinds[^1] == LineUpWire.Kind && kinds[^2] == LineUpWire.Kind && kinds[^3] == IntimateWire.Kind);

        // At the edge of what 1.8 reads there is one record, a millimetre past it two; none of it asks for what 1.8 does not say.
        LineUpShared At(float forward, float up) => new(3, true, new LineUpOffset(forward, -0.4f, up, -90f), true, 5, SenderMoves: true, Still: LineUpOffset.Zero);
        var past = LineUpWire.ForOlder(At(1.501f, -0.501f));
        t.Check($"line-up record for 1.8: none up to 1.5 m and 0.5 m up or down; past either it says off, as near as it can ({past?.Offset})",
            LineUpWire.ForOlder(At(1.5f, 0.5f)) == null && LineUpWire.ForOlder(At(-1.5f, -0.5f)) == null && LineUpWire.ForOlder(At(-1.501f, 0f)) != null && LineUpWire.ForOlder(At(0f, 0.501f)) != null
            && past == At(1.5f, -0.5f) with { On = false, Still = null });
    }
}
