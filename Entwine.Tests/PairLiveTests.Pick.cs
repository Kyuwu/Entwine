using System;
using System.Buffers.Binary;
using System.Linq;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> The socket picked in intimate mode's menu between two screens through their live boxes, as the flow is. </summary>
internal static partial class PairLiveTests
{
    public static void RunPick(T t)
    {
        foreach (var (up, down, lay) in new[] { (0, 0, 0), (150, 150, 0), (200, 200, 500) })
            APickCrosses(t, up, down, lay);
        TheOtherWayRound(t);
        BothPickAtOnce(t);
        APickAndAPress(t);
        OverOnBoth(t);
        Old0201ReadsThePickAsNothing(t);
    }

    private static readonly PickSockets BothInReach = new("Vagina", "Anus", SocketPick.Vagina, true, true);

    /// <summary> Both screens with the mode on, and each told what its engine says of the sockets. </summary>
    private static Pair Picking(int up = 0, int down = 0, int lay = 0, bool miraGives = false)
    {
        var pair = new Pair(up, down);
        pair.Box.Lies = lay;
        (pair.A.Gives, pair.M.Gives) = (!miraGives, miraGives);
        pair.A.State.Sockets = pair.M.State.Sockets = BothInReach;
        pair.Begin();
        pair.Run(1500);
        return pair;
    }

    private static void APickCrosses(T t, int up, int down, int lay)
    {
        var total = up + down + lay;
        var pair = Picking(up, down, lay);
        var (a, m) = (pair.A, pair.M);
        var rev = a.State.Flow.Rev;
        var took = a.State.Pick(SocketPick.Anus, a.Now(pair));
        var heard = pair.Until(() => m.State.Socket.Pick == SocketPick.Anus, 5000);
        var told = m.State.PartnerPicked == SocketPick.Anus && m.State.PartnerPickFresh(m.Now(pair)) && !a.State.PartnerPickFresh(a.Now(pair));
        pair.Run(1500);
        t.Check($"pick, mailbox {total} ms away: Aria picks the anus; Mira's screen has it {heard:F0} ms later and says so, the pace and its number untouched on both",
            took == PickResult.Taken && heard >= total - 5 && heard < total + PairLive.Gather.TotalMilliseconds + 60 && told
            && pair.Agree && a.State.Flow.Rev == rev && m.State.Socket.Pick == SocketPick.Anus && a.State.Socket.Pick == SocketPick.Anus);

        var theirs = m.State.Pick(SocketPick.Vagina, m.Now(pair));
        var back = pair.Until(() => a.State.Socket.Pick == SocketPick.Vagina, 5000);
        t.Check($"pick, mailbox {total} ms away: Mira, the one entered, picks the vagina after it: on Aria's screen {back:F0} ms later, and both have the same number for it",
            theirs == PickResult.Taken && back >= total - 5 && back < total + PairLive.Gather.TotalMilliseconds + 60 && a.State.Socket.Rev == m.State.Socket.Rev && a.State.Socket.Rev == 2
            && a.State.PartnerPicked == SocketPick.Vagina);
    }

    private static void TheOtherWayRound(T t)
    {
        var pair = Picking(150, 150, miraGives: true);
        var (a, m) = (pair.A, pair.M);
        var took = m.State.Pick(SocketPick.Anus, m.Now(pair));
        var heard = pair.Until(() => a.State.Socket.Pick == SocketPick.Anus, 5000);
        var ariaPicks = a.State.Pick(SocketPick.Vagina, a.Now(pair));
        var ariaHeard = pair.Until(() => m.State.Socket.Pick == SocketPick.Vagina, 5000);
        t.Check($"pick: the other way round, Mira's plug in Aria: Mira picks, Aria's screen has it {heard:F0} ms later; Aria picks back and Mira's has that {ariaHeard:F0} ms later",
            took == PickResult.Taken && heard > 0 && heard < 300 + PairLive.Gather.TotalMilliseconds + 60
            && ariaPicks == PickResult.Taken && ariaHeard > 0 && ariaHeard < 300 + PairLive.Gather.TotalMilliseconds + 60 && a.State.Socket.Rev == m.State.Socket.Rev);
    }

    /// <summary> The two pick different sockets in the same moment: one pick wins, and both screens end with it. </summary>
    private static void BothPickAtOnce(T t)
    {
        var pair = Picking(150, 150);
        var (a, m) = (pair.A, pair.M);
        var mine = a.State.Pick(SocketPick.Anus, a.Now(pair));
        var theirs = m.State.Pick(SocketPick.Vagina, m.Now(pair));
        pair.Run(3000);
        t.Check($"pick: both pick at once, Aria the anus and Mira the vagina: both screens end with the same one ({a.State.Socket.Pick}, {m.State.Socket.Pick}) and the same number",
            mine == PickResult.Taken && theirs == PickResult.Taken && a.State.Socket.Pick == m.State.Socket.Pick && a.State.Socket.Pick != SocketPick.None
            && a.State.Socket.Rev == m.State.Socket.Rev && pair.Agree);
    }

    private static void APickAndAPress(T t)
    {
        var pair = Picking(150, 150);
        var (a, m) = (pair.A, pair.M);
        a.State.Pick(SocketPick.Anus, a.Now(pair));
        a.Press(pair, IntimateButton.Faster);
        m.Press(pair, IntimateButton.Slower);
        pair.Run(3000);
        t.Check($"pick: a pick and a press on one screen while the other presses: both screens end with the same pace ({a.State.Flow.Step}, {m.State.Flow.Step}) and the same pick",
            pair.Agree && a.State.Socket.Pick == SocketPick.Anus && m.State.Socket.Pick == SocketPick.Anus && a.State.Socket.Rev == m.State.Socket.Rev);
    }

    private static void OverOnBoth(T t)
    {
        var pair = Picking(150, 150);
        var (a, m) = (pair.A, pair.M);
        a.State.Pick(SocketPick.Anus, a.Now(pair));
        pair.Run(1500);
        var both = a.State.Socket.Pick == SocketPick.Anus && m.State.Socket.Pick == SocketPick.Anus;

        a.In = m.In = false;
        pair.Until(() => !a.State.Active && !m.State.Active, 12_000);
        a.In = m.In = true;
        pair.Until(() => a.State.Active && m.State.Active, 4000);
        pair.Run(2500);
        t.Check("pick: the mode over on both screens and begun anew: the pick is gone on both, and does not come back from either",
            both && a.State.Active && m.State.Active && a.State.Socket is { Pick: SocketPick.None, Rev: 0 } && m.State.Socket is { Pick: SocketPick.None, Rev: 0 });
    }

    /// <summary> What Entwine 0.20.1.0 reads of the intimate record: its IntimateShared and IntimateWire.TryRead as they stand at commit ad6b214, copied line for line. </summary>
    private static class Old0201
    {
        public readonly record struct Shared(ushort Rev, byte Step, bool HasClimax, int ClimaxIn, bool Mine = false);

        public static bool TryRead(ReadOnlySpan<byte> record, out IntimateWire.Says says, out Shared flow, out IntimateWire.Loop loop)
        {
            says = IntimateWire.Says.None;
            flow = default;
            loop = default;
            if (record.Length < IntimateWire.Bytes || record[4] != IntimateWire.Kind || BinaryPrimitives.ReadUInt32LittleEndian(record) != 0)
                return false;

            var step = record[10];
            var climaxIn = BinaryPrimitives.ReadInt32LittleEndian(record[16..]);
            if (step >= IntimatePace.Speeds.Length || record[11] > 2 || climaxIn > 60_000 || climaxIn < -3_600_000)
                return false;

            says = (IntimateWire.Says)(record[5] & 3);
            flow = new Shared(BinaryPrimitives.ReadUInt16LittleEndian(record[12..]), step, record[11] != 0, record[11] != 0 ? climaxIn : 0, record[11] == 2);
            loop = new IntimateWire.Loop(record[20], BinaryPrimitives.ReadUInt16LittleEndian(record[21..]));
            return true;
        }
    }

    private static void Old0201ReadsThePickAsNothing(T t)
    {
        var same = 0;
        var cases = 0;
        foreach (var flow in new[] { new IntimateShared(0, 3, false, 0), new IntimateShared(17, 0, true, 600, true), new IntimateShared(65535, 4, true, -3_600_000) })
        {
            foreach (var says in new[] { IntimateWire.Says.On, IntimateWire.Says.Left, IntimateWire.Says.None })
            {
                foreach (var pick in new[] { SocketPick.None, SocketPick.Vagina, SocketPick.Anus })
                {
                    foreach (var rev in new ushort[] { 0, 1, 255, 256, 65535 })
                    {
                        var (without, with) = (new byte[IntimateWire.Bytes], new byte[IntimateWire.Bytes]);
                        IntimateWire.Write(without, says, flow, new IntimateWire.Loop(200, 456));
                        IntimateWire.Write(with, says, flow with { Socket = pick, SocketRev = rev }, new IntimateWire.Loop(200, 456));
                        cases++;
                        if (Old0201.TryRead(without, out var saysA, out var flowA, out var loopA) && Old0201.TryRead(with, out var saysB, out var flowB, out var loopB)
                            && saysA == saysB && flowA == flowB && loopA == loopB)
                            same++;
                    }
                }
            }
        }

        t.Check($"0.20.1: a record with a pick in it reads exactly as the same record without, in all {cases} cases ({same} alike)", same == cases && cases == 135);

        var aria = new IntimateFlow();
        aria.Press(IntimateButton.Faster, 1_000_000);
        var old = new IntimateFlow();
        old.Merge(aria.Share(1_000_000), 1_000_000, true);
        var record = new byte[IntimateWire.Bytes];
        IntimateWire.Write(record, IntimateWire.Says.On, aria.Share(2_000_000) with { Socket = SocketPick.Anus, SocketRev = 1 }, default);
        Old0201.TryRead(record, out _, out var heard, out _);
        var changed = old.Merge(new IntimateShared(heard.Rev, heard.Step, heard.HasClimax, heard.ClimaxIn, heard.Mine), 2_000_000, true);
        t.Check("0.20.1: on its screen Aria's pick changes nothing: the pace and its number stay as they were", !changed && old.Rev == aria.Rev && old.Step == aria.Step);
    }
}
