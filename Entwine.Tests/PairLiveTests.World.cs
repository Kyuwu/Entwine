using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> Hands and feet kept on things, as pairs are told of them (kind 20): the record's bytes, plugins from before, room in the box, and a limb
/// that arrives, moves, and comes off however it ends. </summary>
internal static partial class PairLiveTests
{
    public static void RunWorld(T t)
    {
        ThingBytes(t);
        ThingRefused(t);
        ThingOldReaders(t);
        ThingRoom(t);
        ThingArrives(t);
        ThingEnds(t);
        ThingPace(t);
    }

    private static ThingSaid Foot(bool right, Vector3 point) => new(ThingWire.LimbOf(right, foot: true), 0, point, Vector3.UnitY, Vector3.UnitZ);

    /// <summary> The record as its layout has it: the same limb, number and place back, bytes 0 to 3 and 23 to 29 zero. </summary>
    private static void ThingBytes(T t)
    {
        var (worst, turn, zeros) = (0f, 1f, true);
        foreach (var point in new[] { new Vector3(7.99f, 0f, 0f), new Vector3(-7.99f, 0f, 0f), new Vector3(0.3f, -1.2f, 0.8f) })
        {
            var said = new ThingSaid(ThingWire.LimbOf(true, true), 123456, point, Vector3.Normalize(new Vector3(0.2f, 1f, -0.1f)), Vector3.Normalize(new Vector3(1f, -0.2f, 0f)));
            var record = new byte[30];
            ThingWire.Write(record, said);
            zeros &= BinaryPrimitives.ReadUInt32LittleEndian(record) == 0 && record.Skip(23).All(b => b == 0) && record[4] == 20 && record[5] == 1;
            if (!ThingWire.TryRead(record, out var back) || back.Limb != said.Limb || back.Serial != 123456)
            {
                worst = float.MaxValue;
                continue;
            }

            worst = MathF.Max(worst, Vector3.Distance(back.Point, point));
            turn = MathF.Min(turn, MathF.Min(Vector3.Dot(back.Normal, said.Normal), Vector3.Dot(back.Along, Vector3.Normalize(said.Along - said.Normal * Vector3.Dot(said.Along, said.Normal)))));
        }

        t.Check($"thing record: written and read back, the place comes within {worst * 1000f:F2} mm and {MathF.Acos(Math.Clamp(turn, -1f, 1f)) * 180f / MathF.PI:F2} degrees, up to 8 m out; bytes 0 to 3 and 23 to 29 stay 0, kind 20, version 1",
            worst < 0.0006f && turn > MathF.Cos(0.7f * MathF.PI / 180f) && zeros);
    }

    /// <summary> What no limb could have is not read, and a place no limb could have is not written. </summary>
    private static void ThingRefused(T t)
    {
        var good = new byte[30];
        ThingWire.Write(good, new ThingSaid(1, 7, new Vector3(0.2f, 0.5f, 0.3f), Vector3.UnitY, Vector3.UnitZ));
        byte[] With(Action<byte[]> change)
        {
            var copy = (byte[])good.Clone();
            change(copy);
            return copy;
        }

        var refused = new[]
        {
            With(r => r[0] = 1), With(r => r[5] = 2), With(r => BinaryPrimitives.WriteUInt32LittleEndian(r.AsSpan(7), 0)),
            With(r => BinaryPrimitives.WriteInt16LittleEndian(r.AsSpan(11), 8100)), With(r => (r[17], r[18], r[19]) = (0, 0, 0)),
        }.Count(r => !ThingWire.TryRead(r, out _));
        var steep = With(r => (r[20], r[21], r[22]) = (0, 127, 0));
        var odd = With(r => r[6] = 0xF3);
        var alongGone = ThingWire.TryRead(steep, out var steepRead) && steepRead.Along == Vector3.Zero;
        var bitsDropped = ThingWire.TryRead(odd, out var oddRead) && oddRead.Limb == 3;
        var fits = new[] { new Vector3(float.NaN, 0f, 0f), new Vector3(float.PositiveInfinity, 0f, 0f), new Vector3(8.1f, 0f, 0f) }
            .Count(p => !ThingWire.Fits(new ThingSaid(0, 1, p, Vector3.UnitY, Vector3.Zero)));
        t.Check($"thing record: not read with bytes 0 to 3 set, a later version, number 0, a place 8.1 m out or no facing ({refused} of 5 refused); a way along into the surface reads as none ({alongGone}), "
                + $"bits it does not know are dropped ({bitsDropped}); not written for a place that is no number or too far ({fits} of 3)",
            refused == 5 && alongGone && bitsDropped && fits == 3);

        var at = new ThingSaid(2, 1, new Vector3(0.2f, 0f, 0.3f), Vector3.UnitY, Vector3.Zero);
        var moved = (ThingWire.Moved(at, at with { Point = at.Point + new Vector3(0.001f, 0f, 0f) }), ThingWire.Moved(at, at with { Point = at.Point + new Vector3(0.005f, 0f, 0f) }),
            ThingWire.Moved(at, at), ThingWire.Moved(at, at with { Along = Vector3.UnitZ }));
        t.Check($"thing record: a place moved 1 mm is not told again ({moved.Item1}), 5 mm is ({moved.Item2}); no way along on both sides is no move ({moved.Item3}), one that comes is ({moved.Item4})",
            !moved.Item1 && moved.Item2 && !moved.Item3 && moved.Item4);
    }

    /// <summary> Plugins from before: a box with four limbs on things reads to 0.19 just as the same box without them; and this build makes no act of one. </summary>
    private static void ThingOldReaders(T t)
    {
        var clock = new Clock();
        var box = new FarBox(clock);
        var secret = RandomNumberGenerator.GetBytes(32);
        var aria = new PairLive(box, clock.Read, clock.Read);
        aria.Update(Aria, RandomNumberGenerator.GetBytes(32), [Link(Mira, secret)], [Link(Mira, secret)], Everyone);
        var address = PairCrypto.LiveAddress(secret, Aria);
        aria.Did(Pet(1, Mira));
        for (var limb = 0; limb < 4; limb++)
            aria.HoldOnThing(10 + limb, new ThingSaid((byte)limb, 0, new Vector3(0.1f * limb, 0f, 0.3f), Vector3.UnitY, Vector3.UnitZ));
        aria.WriteAsync(default).Wait();
        PairCrypto.TryOpenLive(secret, Aria, address, box.Written[^1].Data, out var plain);

        // The same box without the limbs on things, as one written before them would be.
        var without = (byte[])plain.Clone();
        var kept = 0;
        for (var i = 0; i < plain[16]; i++)
        {
            var record = plain.AsSpan(17 + i * 30, 30);
            if (record[4] == ThingWire.Kind)
                continue;
            record.CopyTo(without.AsSpan(17 + kept * 30, 30));
            kept++;
        }

        without.AsSpan(17 + kept * 30, (plain[16] - kept) * 30).Clear();
        without[16] = (byte)kept;
        var things = plain[16] - kept;
        var (oldWith, oldWithout) = (new Old019(Mira, secret, Everyone, clock.Read), new Old019(Mira, secret, Everyone, clock.Read));
        var (saidWith, saidWithout) = (oldWith.Read(plain, 30, clock.Now), oldWithout.Read(without, 30, clock.Now));
        t.Check($"thing record: 0.19 reads a box with {things} limbs on things as the same box without them (\"{saidWith}\" against \"{saidWithout}\")",
            things == 4 && saidWith == saidWithout && oldWith.State.Highest == oldWithout.State.Highest);

        var scene = new Scene();
        scene.A.HoldOnThing(5, Foot(true, new Vector3(0.2f, 0f, 0.3f)));
        var (mira, _) = scene.Soon();
        var heard = new List<ThingIn>();
        scene.M.TakeThings(heard);
        t.Check($"thing record: this build hears it as a limb on a thing ({heard.Count}) and makes no pet or hold of it ({mira.Count} acts)", heard.Count == 1 && mira.Count == 0);
    }

    /// <summary> Room in the box: limbs on things never give way to pets, holds keep their room, and there are never more than ten records. </summary>
    private static void ThingRoom(T t)
    {
        var scene = new Scene();
        scene.A.Did(Hold(1, Mira));
        scene.A.Did(Hold(2, Mira) with { Right = true });
        for (var i = 0; i < 8; i++)
            scene.A.Did(Pet(10 + i, Mira));
        for (var limb = 0; limb < 4; limb++)
            scene.A.HoldOnThing(20 + limb, new ThingSaid((byte)limb, 0, new Vector3(0.1f * limb, 0f, 0.3f), Vector3.UnitY, Vector3.UnitZ));
        scene.A.WriteAsync(default).Wait();
        var plain = Opened(scene, scene.AriaMira, Aria);
        var kinds = Enumerable.Range(0, plain[16]).Select(i => plain[17 + i * 30 + 4]).ToList();
        t.Check($"thing record: with two holds, eight pets and four limbs on things the box has {plain[16]} records: {kinds.Count(k => k == ThingWire.Kind)} limbs, {kinds.Count(k => k == (byte)ActKind.Hold)} holds, the rest pets",
            plain[16] == 10 && kinds.Count(k => k == ThingWire.Kind) == 4 && kinds.Count(k => k == (byte)ActKind.Hold) == 2);
    }

    private static byte[] Opened(Scene scene, byte[] secret, string from)
    {
        var address = PairCrypto.LiveAddress(secret, from);
        return scene.Box.Peek(MailKind.Live, address) is { } data && PairCrypto.TryOpenLive(secret, from, address, data, out var plain) ? plain : new byte[PairCrypto.LiveBytes];
    }

    private static List<ThingIn> Things(PairLive who)
    {
        var heard = new List<ThingIn>();
        who.TakeThings(heard);
        return heard;
    }

    /// <summary> A foot put down reaches both pairs in sight at once, with its place; a move too small to see writes nothing, a bigger one arrives under the same
    /// number; put down anew it has a new number; let go of, it is gone from both. </summary>
    private static void ThingArrives(T t)
    {
        var scene = new Scene();
        var place = new Vector3(0.25f, 0f, 0.1f);
        void Say() => scene.A.HoldOnThing(5, Foot(true, place));
        Say();
        scene.Run(300, Say);
        var (mira, brio) = (Things(scene.M), Things(scene.B));
        var first = mira.FirstOrDefault().Said;
        t.Check($"thing arrives: a right foot on the floor reaches both pairs in sight within 0.3 s ({mira.Count} and {brio.Count}), {Vector3.Distance(first.Point, place) * 1000f:F2} mm from where it was put",
            mira.Count == 1 && brio.Count == 1 && first.Foot && first.Right && Vector3.Distance(first.Point, place) < 0.001f);

        var puts = scene.Box.LivePuts;
        place += new Vector3(0.001f, 0f, 0f);
        scene.Run(2000, Say);
        var still = scene.Box.LivePuts - puts;
        // Well after the last write and before the next 3 s rewrite: only a write for the move itself brings it.
        place += new Vector3(0.05f, 0f, 0f);
        scene.Run(300, Say);
        var moved = Things(scene.M).FirstOrDefault().Said;
        t.Check($"thing arrives: moved 1 mm nothing is written for 2 s ({still} boxes), moved 5 cm it arrives within 0.3 s under the same number ({Vector3.Distance(moved.Point, place) * 1000f:F1} mm off, number {(moved.Serial == first.Serial ? "kept" : "new")})",
            still == 0 && Vector3.Distance(moved.Point, place) < 0.002f && moved.Serial == first.Serial);

        scene.A.HoldOnThing(6, Foot(true, place));
        scene.Run(300, () => scene.A.HoldOnThing(6, Foot(true, place)));
        var anew = Things(scene.M).FirstOrDefault().Said;
        scene.A.LetGo(6, right: true);
        scene.Soon();
        t.Check($"thing arrives: put down anew it has a new number ({anew.Serial} after {first.Serial}); let go of, it is gone from both within 0.3 s ({Things(scene.M).Count} and {Things(scene.B).Count})",
            anew.Serial != first.Serial && anew.Serial != 0 && Things(scene.M).Count == 0 && Things(scene.B).Count == 0);
    }

    /// <summary> However it ends: the engine stops saying it is there, the sender's plugin goes quiet, a new session, the pair link gone, or acts no longer heard. </summary>
    private static void ThingEnds(T t)
    {
        {
            var scene = new Scene();
            scene.A.HoldOnThing(5, Foot(false, new Vector3(-0.2f, 0f, 0.1f)));
            scene.Soon();
            var had = Things(scene.M).Count;
            scene.Run(2200);
            t.Check($"thing ends: once the engine no longer says the foot is there, it comes off on the pair's screen within 2.2 s ({had} then {Things(scene.M).Count})", had == 1 && Things(scene.M).Count == 0);
        }

        {
            var scene = new Scene();
            void Say() => scene.A.HoldOnThing(5, Foot(false, new Vector3(-0.2f, 0f, 0.1f)));
            Say();
            scene.Run(300, Say);
            // Aria's plugin goes quiet: nothing more is written, and the pair's screen only reads.
            for (var passed = 0; passed < 9000; passed += 50)
            {
                scene.Clock.Pass(50);
                scene.Hear(scene.M);
            }

            var at9 = Things(scene.M).Count;
            for (var passed = 0; passed < 1200; passed += 50)
            {
                scene.Clock.Pass(50);
                scene.Hear(scene.M);
            }

            t.Check($"thing ends: with the sender quiet it still shows at 9 s ({at9}) and not past 10 s ({Things(scene.M).Count})", at9 == 1 && Things(scene.M).Count == 0);
        }

        {
            var scene = new Scene();
            void Say() => scene.A.HoldOnThing(5, Foot(false, new Vector3(-0.2f, 0f, 0.1f)));
            Say();
            scene.Run(300, Say);
            var had = Things(scene.M).Count;
            // The sender's plugin starts anew and its first box says something: what the old session had on things is over.
            scene.A = new PairLive(scene.Box, scene.Clock.Read, scene.Clock.Read);
            scene.Meet();
            scene.A.Did(Pet(1, Mira));
            scene.Run(400);
            var session = Things(scene.M).Count;

            scene.A = new PairLive(scene.Box, scene.Clock.Read, scene.Clock.Read);
            scene.Meet();
            scene.Run(300, () => scene.A.HoldOnThing(7, Foot(false, new Vector3(-0.2f, 0f, 0.1f))));
            var again = Things(scene.M).Count;
            scene.M.Update(Mira, scene.DeviceM, [Link(Brio, scene.MiraBrio)], [Link(Brio, scene.MiraBrio)], Everyone);
            var unlinked = Things(scene.M).Count;
            t.Check($"thing ends: the first box of a new session of the sender's takes it off ({had} then {session}); one put down then is heard ({again}), and gone once the pair link is ({unlinked})",
                had == 1 && session == 0 && again == 1 && unlinked == 0);
        }

        {
            var scene = new Scene();
            void Say() => scene.A.HoldOnThing(5, Foot(false, new Vector3(-0.2f, 0f, 0.1f)));
            Say();
            scene.Run(300, Say);
            var had = Things(scene.M).Count;
            scene.M.Update(Mira, scene.DeviceM, [Link(Aria, scene.AriaMira), Link(Brio, scene.MiraBrio)], [Link(Aria, scene.AriaMira), Link(Brio, scene.MiraBrio)], Everyone, hearActs: false);
            scene.Run(400, Say);
            t.Check($"thing ends: with acts no longer heard it is over and nothing new is taken ({had} then {Things(scene.M).Count})", had == 1 && Things(scene.M).Count == 0);
        }
    }

    /// <summary> A foot kept on the floor for a minute with two pairs in sight: written now and then, never more than once a second to one pair. </summary>
    private static void ThingPace(T t)
    {
        var scene = new Scene();
        void Say() => scene.A.HoldOnThing(5, Foot(true, new Vector3(0.25f, 0f, 0.1f)));
        Say();
        var puts = scene.Box.LivePuts;
        var shown = 0;
        for (var passed = 0; passed < 60_000; passed += 50)
        {
            scene.Clock.Pass(50);
            Say();
            scene.Round();
            shown += Things(scene.M).Count;
        }

        var written = scene.Box.LivePuts - puts;
        var plain = Opened(scene, scene.AriaMira, Aria);
        var place = Enumerable.Range(0, plain[16]).Select(i => plain.AsSpan(17 + i * 30, 30).ToArray()).Where(r => r[4] == ThingWire.Kind)
            .Select(r => ThingWire.TryRead(r, out var said) ? said.Point.Length() : float.NaN).FirstOrDefault(float.NaN);
        t.Check($"thing pace: a foot kept for a minute with two pairs in sight is written {written} times, and shows on the pair's screen all the while ({shown} of 1200 frames); the box says it is {place:F2} m from the body",
            written is >= 30 and <= 60 && shown >= 1195 && place is > 0.2f and < 0.3f);
    }
}
