using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> The bytes Sync and Line up add to the live boxes: intimate mode's record with the Sync press and the knows bits (kind 16). </summary>
internal static partial class PairLiveTests
{
    public static void RunWire(T t)
    {
        WireEdges(t);
        WireOldReaders(t);
        WireApart(t);
        WireOldRecord(t);
        WirePress(t);
        WireTail(t);
        WireAnims(t);
        WireThisBuild(t);
    }

    /// <summary> Every field of intimate mode's record at its edge: pace 4, climax mine, the anus picked as pick 65535, Sync 255 pressed 65535 ms ago, both knows bits. </summary>
    private static readonly IntimateShared Edge = new(65535, 4, true, -3_600_000, true, SocketPick.Anus, 65535, 255, 65535, true, true);

    private static readonly IntimateWire.Says OnAndLeft = IntimateWire.Says.On | IntimateWire.Says.Left;

    private static byte[] EdgeRecord(IntimateShared? flow = null, IntimateWire.Says? says = null, IntimateWire.Loop loop = default)
    {
        var record = new byte[IntimateWire.Bytes];
        IntimateWire.Write(record, says ?? OnAndLeft, flow ?? Edge, loop);
        return record;
    }

    /// <summary> The line-up's record as its layout has it (LineUpWire), made by hand at its edges. </summary>
    private static byte[] LineUpRecord()
    {
        var record = new byte[30];
        record[4] = ToolsWire.LineUpKind;
        record[5] = 3;
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(6), 65535);
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(8), 1500);
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(10), -1500);
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(12), 500);
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(14), 18000);
        return record;
    }

    private static byte[] PressRecord(byte number = 255, int msAgo = 65535)
    {
        var record = new byte[30];
        ToolsWire.WritePress(record, number, msAgo, ToolsWire.ThisBuild);
        return record;
    }

    private static void WireEdges(T t)
    {
        var record = EdgeRecord();
        var read = IntimateWire.TryRead(record, out var says, out var flow, out _);
        t.Check($"wire: one record with every field at its edge reads back whole ({flow})", read && says == OnAndLeft && flow == Edge);

        IntimateWire.TryRead(EdgeRecord(Edge with { SyncAgo = 70_000 }), out _, out var capped, out _);
        IntimateWire.TryRead(EdgeRecord(Edge with { SyncAgo = -5 }), out _, out var floored, out _);
        t.Check("wire: a press older than 65535 ms is written as 65535, and a time below 0 as 0", capped.SyncAgo == 65535 && floored.SyncAgo == 0);

        var zeroes = new[] { record, PressRecord(), PressRecord(1, 0) }.All(r => BinaryPrimitives.ReadUInt32LittleEndian(r) == 0 && r[27] == 0 && r[28] == 0);
        t.Check("wire: bytes 0-3 (a pet's number) and 27-28 (a pet's age) are 0 in intimate mode's record and in the press record", zeroes);
    }

    /// <summary> What the socket-choice build reads of intimate mode's record. </summary>
    private static class OldPick
    {
        public readonly record struct Shared(ushort Rev, byte Step, bool HasClimax, int ClimaxIn, bool Mine = false, SocketPick Socket = SocketPick.None, ushort SocketRev = 0);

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

            var socket = (SocketPick)record[23];
            var socketRev = BinaryPrimitives.ReadUInt16LittleEndian(record[24..]);
            if (socket > SocketPick.Anus)
                (socket, socketRev) = (SocketPick.None, (ushort)0);

            says = (IntimateWire.Says)(record[5] & 3);
            flow = new Shared(BinaryPrimitives.ReadUInt16LittleEndian(record[12..]), step, record[11] != 0, record[11] != 0 ? climaxIn : 0, record[11] == 2, socket, socketRev);
            loop = new IntimateWire.Loop(record[20], BinaryPrimitives.ReadUInt16LittleEndian(record[21..]));
            return true;
        }
    }

    /// <summary> What Entwine 0.20.1.0 writes as intimate mode's record: its IntimateWire.Write at commit ad6b214, copied line for line. </summary>
    private static void Old0201Write(Span<byte> record, IntimateWire.Says says, in Old0201.Shared flow, IntimateWire.Loop loop)
    {
        record[..IntimateWire.Bytes].Clear();
        record[4] = IntimateWire.Kind;
        record[5] = (byte)says;
        record[10] = flow.Step;
        record[11] = (byte)(!flow.HasClimax ? 0 : flow.Mine ? 2 : 1);
        BinaryPrimitives.WriteUInt16LittleEndian(record[12..], flow.Rev);
        BinaryPrimitives.WriteInt32LittleEndian(record[16..], flow.ClimaxIn);
        record[20] = loop.Phase;
        BinaryPrimitives.WriteUInt16LittleEndian(record[21..], loop.Hundredths);
    }

    /// <summary> Where the record loop of Entwine 0.20.1.0 and of the socket-choice build sends one record (PairLive.Accept at commit ad6b214, unchanged by socket choice). </summary>
    private static string Old0201Route(ReadOnlySpan<byte> record)
    {
        if (record[4] == IntimateWire.Kind)
            return Old0201.TryRead(record, out _, out _, out _) ? "flow" : "refused";
        if (record[4] > (byte)ActKind.Hold)
            return "skipped";
        return "act";
    }

    private static void WireOldReaders(T t)
    {
        var record = EdgeRecord();
        var old = Old0201.TryRead(record, out var oldSays, out var oldFlow, out _);
        var pick = OldPick.TryRead(record, out var pickSays, out var pickFlow, out _);
        t.Check($"wire: Entwine 0.20.1 reads the same flow from the record with every new field as it was written ({oldFlow})",
            old && oldSays == OnAndLeft && oldFlow == new Old0201.Shared(65535, 4, true, -3_600_000, true));
        t.Check($"wire: the socket-choice build reads the same flow and socket from it ({pickFlow})",
            pick && pickSays == OnAndLeft && pickFlow == new OldPick.Shared(65535, 4, true, -3_600_000, true, SocketPick.Anus, 65535));

        var (cases, same) = (0, 0);
        foreach (var flow in new[] { new IntimateShared(0, 3, false, 0), new IntimateShared(17, 0, true, 600, true, SocketPick.Vagina, 3), Edge with { SyncNumber = 0, SyncAgo = 0, KnowsSync = false, KnowsLineUp = false } })
        {
            foreach (var number in new byte[] { 0, 1, 128, 255 })
            {
                foreach (var ago in new[] { 0, 1, 3000, 65535 })
                {
                    foreach (var knows in new[] { (false, false), (true, false), (false, true), (true, true) })
                    {
                        var without = EdgeRecord(flow, IntimateWire.Says.On);
                        var with = EdgeRecord(flow with { SyncNumber = number, SyncAgo = ago, KnowsSync = knows.Item1, KnowsLineUp = knows.Item2 }, IntimateWire.Says.On);
                        cases++;
                        if (Old0201.TryRead(without, out var s1, out var f1, out _) && Old0201.TryRead(with, out var s2, out var f2, out _) && s1 == s2 && f1 == f2
                            && OldPick.TryRead(without, out var s3, out var f3, out _) && OldPick.TryRead(with, out var s4, out var f4, out _) && s3 == s4 && f3 == f4)
                            same++;
                    }
                }
            }
        }

        t.Check($"wire: 0.20.1 and socket choice read a record with Sync bytes exactly as the same record without, in all {cases} cases ({same} alike)", same == cases && cases == 192);

        long now = 1_800_000_000_000;
        var secret = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var pet = ActRecord(5, ActKind.Tap, 60);
        var hold = ActRecord(6, ActKind.Hold);
        var plain = new Old019(Mira, secret, Everyone, () => now).Read(Content(77, now, 2, pet, hold), 40, now);
        var withEdge = new Old019(Mira, secret, Everyone, () => now).Read(Content(77, now, 3, pet, record, hold), 40, now);
        var withAll = new Old019(Mira, secret, Everyone, () => now).Read(Content(77, now, 5, record, pet, LineUpRecord(), hold, PressRecord()), 40, now);
        t.Check($"wire: 0.19 reads a box with the edge record, and one with kinds 16, 17 and 18, exactly as the box without them ({plain})",
            plain == withEdge && plain == withAll && plain.Contains("Tap #5") && plain.Contains("Hold #6"));

        var routes = $"{Old0201Route(record)} {Old0201Route(LineUpRecord())} {Old0201Route(PressRecord())}";
        t.Check($"wire: 0.20.1 and socket choice take kind 16 as a flow and skip kinds 17 and 18 ({routes}); neither reader takes 17 or 18 as a flow",
            routes == "flow skipped skipped" && !Old0201.TryRead(LineUpRecord(), out _, out _, out _) && !Old0201.TryRead(PressRecord(), out _, out _, out _)
            && !OldPick.TryRead(LineUpRecord(), out _, out _, out _) && !OldPick.TryRead(PressRecord(), out _, out _, out _));
    }

    /// <summary> The bits a group of fields changes in the record, as byte * 8 + bit. </summary>
    private static HashSet<int> BitsOf(byte[] record, byte[] zero)
    {
        var bits = new HashSet<int>();
        for (var i = 0; i < record.Length; i++)
        {
            for (var b = 0; b < 8; b++)
            {
                if (((record[i] ^ zero[i]) & (1 << b)) != 0)
                    bits.Add(i * 8 + b);
            }
        }

        return bits;
    }

    private static void WireApart(T t)
    {
        var zero = EdgeRecord(new IntimateShared(0, 0, false, 0), IntimateWire.Says.None);
        var groups = new (string Name, HashSet<int> Bits)[]
        {
            ("says", BitsOf(EdgeRecord(new IntimateShared(0, 0, false, 0), OnAndLeft), zero)),
            ("flow", BitsOf(EdgeRecord(new IntimateShared(65535, 4, true, -3_600_000, true), IntimateWire.Says.None), zero)),
            ("loop", BitsOf(EdgeRecord(new IntimateShared(0, 0, false, 0), IntimateWire.Says.None, new IntimateWire.Loop(255, 65535)), zero)),
            ("socket", BitsOf(EdgeRecord(new IntimateShared(0, 0, false, 0, Socket: SocketPick.Anus, SocketRev: 65535), IntimateWire.Says.None), zero)),
            ("sync", BitsOf(EdgeRecord(new IntimateShared(0, 0, false, 0, SyncNumber: 255, SyncAgo: 65535, KnowsSync: true, KnowsLineUp: true), IntimateWire.Says.None), zero)),
        };

        var clashes = new List<string>();
        for (var i = 0; i < groups.Length; i++)
        {
            for (var j = i + 1; j < groups.Length; j++)
            {
                if (groups[i].Bits.Overlaps(groups[j].Bits))
                    clashes.Add($"{groups[i].Name}/{groups[j].Name}");
            }
        }

        static string Bytes(HashSet<int> bits) => string.Join(",", bits.Select(b => b / 8).Distinct().OrderBy(b => b));
        var sync = groups[4].Bits;
        t.Check($"wire: the flow, the loop, socket choice and Sync use bits of their own ({string.Join("; ", groups.Select(g => $"{g.Name} {Bytes(g.Bits)}"))}{(clashes.Count > 0 ? "; clash " + string.Join(", ", clashes) : string.Empty)})",
            clashes.Count == 0 && Bytes(sync) == "5,6,7,14" && sync.Count(b => b / 8 == 5) == 2 && sync.Contains(5 * 8 + 2) && sync.Contains(5 * 8 + 3)
            && groups.All(g => g.Bits.All(b => b / 8 is >= 5 and <= 25)));

        var press = BitsOf(PressRecord(), new byte[30]);
        press.ExceptWith(BitsOf(new byte[] { 0, 0, 0, 0, ToolsWire.PressKind }.Concat(new byte[25]).ToArray(), new byte[30]));
        t.Check($"wire: the press record (kind 18) has its press at the same bits as intimate mode's record (bytes {Bytes(press)})", press.SetEquals(sync));
    }

    private static void WireOldRecord(T t)
    {
        var record = new byte[IntimateWire.Bytes];
        Old0201Write(record, IntimateWire.Says.On, new Old0201.Shared(17, 2, true, 600, true), new IntimateWire.Loop(200, 456));
        var read = IntimateWire.TryRead(record, out var says, out var flow, out _);
        var press = ToolsWire.TryReadPress(record, out var number, out var ago, out var knows);
        t.Check($"wire: a record from 0.20.1 reads as knowing neither Sync nor Line up, with no press, its flow as written ({flow})",
            read && says == IntimateWire.Says.On && flow == new IntimateShared(17, 2, true, 600, true) && press && number == 0 && ago == 0 && knows == ToolsWire.Knows.None);
    }

    /// <summary> What a press says of its sender: Sync and Line up, and nothing of animations, which its bits have no room for. </summary>
    private const ToolsWire.Knows Both = ToolsWire.Knows.Sync | ToolsWire.Knows.LineUp;

    private static void WirePress(T t)
    {
        var read = ToolsWire.TryReadPress(PressRecord(), out var number, out var ago, out var knows);
        var fromMode = ToolsWire.TryReadPress(EdgeRecord(), out var modeNumber, out var modeAgo, out var modeKnows);
        ToolsWire.TryReadPress(PressRecord(7, 70_000), out _, out var capped, out _);
        ToolsWire.TryReadPress(PressRecord(7, -1), out _, out var floored, out _);
        t.Check($"wire: the press reads back from the press record ({number}, {ago} ms, {knows}) and from intimate mode's record ({modeNumber}, {modeAgo} ms, {modeKnows}); ages kept within 0 to 65535",
            read && number == 255 && ago == 65535 && knows == Both && fromMode && modeNumber == 255 && modeAgo == 65535 && modeKnows == Both
            && capped == 65535 && floored == 0);

        var pet = ActRecord(5, ActKind.Tap, 60);
        var badMode = EdgeRecord();
        badMode[10] = 9;
        var withNumber = PressRecord();
        BinaryPrimitives.WriteUInt32LittleEndian(withNumber, 3);
        t.Check("wire: no press is read from a pet, the line-up's record, a record no flow can be, or one with a pet's number in it",
            !ToolsWire.TryReadPress(pet, out _, out _, out _) && !ToolsWire.TryReadPress(LineUpRecord(), out _, out _, out _)
            && !ToolsWire.TryReadPress(badMode, out _, out _, out _) && !ToolsWire.TryReadPress(withNumber, out _, out _, out _)
            && !IntimateWire.TryRead(PressRecord(), out _, out _, out _) && !IntimateWire.TryRead(LineUpRecord(), out _, out _, out _));

        t.Check("wire: press numbers go 1 to 255 and round to 1, never 0; a newer one is newer across the turn, and 0 is never newer",
            ToolsWire.Next(0) == 1 && ToolsWire.Next(1) == 2 && ToolsWire.Next(254) == 255 && ToolsWire.Next(255) == 1
            && ToolsWire.Newer(1, 255) && ToolsWire.Newer(2, 1) && ToolsWire.Newer(1, 0) && !ToolsWire.Newer(255, 1) && !ToolsWire.Newer(0, 5) && !ToolsWire.Newer(9, 9));
    }

    private static void WireTail(T t)
    {
        long now = 1_800_000_000_000;
        var secret = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);

        var records = Enumerable.Range(1, 8).Select(k => ActRecord((uint)k, ActKind.Tap, (ushort)(10 * k))).Concat([ActRecord(9, ActKind.Hold), ActRecord(10, ActKind.Hold)]).ToArray();
        var before = Content(77, now, 10, records);
        var after = Content(77, now, 10, records);
        after[ToolsWire.TailAt] = after[ToolsWire.TailAt + 1] = after[ToolsWire.TailAt + 2] = 0xFF;
        var a = new Old019(Mira, secret, Everyone, () => now).Read(before, 40, now);
        var b = new Old019(Mira, secret, Everyone, () => now).Read(after, 40, now);
        t.Check($"wire: the last three bytes sit after the room for ten records ({ToolsWire.TailAt} of {PairCrypto.LiveBytes}), and 0.19 reads a full box the same whatever is in them",
            ToolsWire.TailAt == 17 + 10 * 30 && ToolsWire.TailAt + ToolsWire.TailBytes == PairCrypto.LiveBytes && a == b && a.EndsWith("highest pet 8, holds 9,10"));

        var box = new byte[PairCrypto.LiveBytes];
        ToolsWire.WriteTail(box, ToolsWire.ThisBuild);
        var junk = new byte[PairCrypto.LiveBytes];
        junk[ToolsWire.TailAt] = junk[ToolsWire.TailAt + 1] = 0xFF;
        t.Check("wire: the last three bytes say all things this one knows, an old box (0 there) neither, a short box neither, and bits nobody knows are left unread",
            ToolsWire.ReadTail(box) == ToolsWire.ThisBuild && box[ToolsWire.TailAt] == 255 && box[ToolsWire.TailAt + 1] == 3 && box[ToolsWire.TailAt + 2] == 0
            && ToolsWire.ReadTail(new byte[PairCrypto.LiveBytes]) == ToolsWire.Knows.None && ToolsWire.ReadTail(new byte[100]) == ToolsWire.Knows.None
            && ToolsWire.ReadTail(junk) == ToolsWire.ThisBuild);
    }

    /// <summary> The animation's record (kind 21) with every bit it can have, in a box that an Entwine from before reads. </summary>
    private static void WireAnims(T t)
    {
        long now = 1_800_000_000_000;
        var secret = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var record = new byte[AnimWire.Bytes];
        AnimWire.Write(record, new AnimShared(65535, 65534, 3, uint.MaxValue, 65533, AnimReply.Cannot, 255, true, true, new AnimBeat(0, 80_000.0, PaceModel.Most), true, new LineUpOffset(-0.3f, 0.9f, 0.5f, -0.1f)), 0);
        var (pet, hold) = (ActRecord(5, ActKind.Tap, 60), ActRecord(6, ActKind.Hold));
        var plain = new Old019(Mira, secret, Everyone, () => now).Read(Content(77, now, 2, pet, hold), 40, now);
        var with = new Old019(Mira, secret, Everyone, () => now).Read(Content(77, now, 3, record, pet, hold), 40, now);
        t.Check($"wire: 0.19 reads a box with an animation in it (kind 21) exactly as the box without, 0.20.1 and socket choice skip it ({Old0201Route(record)})", plain == with && Old0201Route(record) == "skipped"
            && !Old0201.TryRead(record, out _, out _, out _) && !OldPick.TryRead(record, out _, out _, out _));

        // The other way round: a box from before says nothing of an animation, and that its Entwine does not know of any.
        var scene = new Scene();
        var address = PairCrypto.LiveAddress(scene.AriaMira, Aria);
        var before = Content(77, scene.Clock.Now, 2, ActRecord(5, ActKind.Tap, 60), ActRecord(6, ActKind.Hold));
        before[ToolsWire.TailAt] = (byte)Both;
        scene.Box.Plant(MailKind.Live, address, PairCrypto.SealLive(scene.AriaMira, Aria, address, before));
        var acts = scene.Hear(scene.M).Count;
        var heard = new List<AnimIn>();
        scene.M.TakeAnims(heard);
        t.Check($"wire: from yesterday's build this one hears the pet and the hold as ever, that nothing is on there, and that it knows Sync and Line up only ({scene.M.KnowsOf(Aria)})",
            acts == 2 && heard is [{ From: Aria, Said: null }] && scene.M.KnowsOf(Aria) == Both);
    }

    private static void WireThisBuild(T t)
    {
        var scene = new Scene();
        scene.A.Did(Pet(1, Mira));
        scene.A.Did(Hold(2, Mira));
        scene.A.SayIntimate(Mira, IntimateWire.Says.On, new IntimateShared(3, 1, false, 0), true);
        scene.A.WriteAsync(default).Wait();
        var address = PairCrypto.LiveAddress(scene.AriaMira, Aria);
        PairCrypto.TryOpenLive(scene.AriaMira, Aria, address, scene.Box.Peek(MailKind.Live, address)!, out var plain);
        var mode = Enumerable.Range(0, plain[16]).Select(i => plain.AsSpan(17 + i * 30, 30).ToArray()).FirstOrDefault(r => r[4] == IntimateWire.Kind);
        var flow = default(IntimateShared);
        var read = mode != null && IntimateWire.TryRead(mode, out _, out flow, out _);
        t.Check($"wire: this build's box ends in all its knows bits, and its intimate record carries them too ({flow})",
            ToolsWire.ReadTail(plain) == ToolsWire.ThisBuild && read && flow is { KnowsSync: true, KnowsLineUp: true, Rev: 3, Step: 1 });

        (string Heard, ToolsWire.Knows Knows) HeardFrom(byte[] content)
        {
            var mira = new Scene();
            mira.Box.Plant(MailKind.Live, PairCrypto.LiveAddress(mira.AriaMira, Aria), PairCrypto.SealLive(mira.AriaMira, Aria, PairCrypto.LiveAddress(mira.AriaMira, Aria), content));
            var heard = mira.Hear(mira.M);
            return (string.Join("; ", heard.Select(h => $"{h.Kind} #{h.Serial} on {h.Target}{(h.Ended ? " over" : string.Empty)}")), mira.M.KnowsOf(Aria) ?? ToolsWire.Knows.None);
        }

        var count = plain[16];
        var more = (byte[])plain.Clone();
        LineUpRecord().CopyTo(more, 17 + count * 30);
        PressRecord().CopyTo(more, 17 + (count + 1) * 30);
        more[16] = (byte)(count + 2);
        var old = (byte[])plain.Clone();
        old[ToolsWire.TailAt] = old[ToolsWire.TailAt + 1] = 0;
        var (asWritten, withMore, asOld) = (HeardFrom(plain), HeardFrom(more), HeardFrom(old));
        t.Check($"wire: Mira's screen hears the same from the box with kinds 17 and 18 added ({asWritten.Heard}); Aria knows both, and a box of before knows neither",
            asWritten.Heard.Length > 0 && asWritten.Heard == withMore.Heard && asWritten.Heard == asOld.Heard
            && asWritten.Knows == ToolsWire.ThisBuild && withMore.Knows == ToolsWire.ThisBuild && asOld.Knows == ToolsWire.Knows.None);
    }
}
