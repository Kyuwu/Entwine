using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary> Cum between screens: its record in the live box (kind 19), what a plugin from before makes of it, who cum may land on, and the shared look. </summary>
internal static class CumWireTests
{
    public static void Run(T t)
    {
        Record(t);
        OldReader(t);
        Consent(t);
        Shared(t);
        Seeds(t);
        PairLiveTests.RunCum(t);
    }

    private static void Record(T t)
    {
        Span<byte> record = stackalloc byte[CumWire.Bytes];
        record.Fill(0xAB);
        var sent = new CumNews(7, 1234, 201, CumWhat.PushAnus, 3);
        CumWire.Write(record, sent);
        t.Check("cum record: written and read back, it says the same", CumWire.TryRead(record, out var back) && back == sent);
        t.Check("cum record: bytes 0-3 and 12-29 are zero, byte 4 is kind 19, byte 5 version 1",
            BinaryPrimitives.ReadUInt32LittleEndian(record) == 0 && record[12..].IndexOfAnyExcept((byte)0) < 0 && record[4] == 19 && record[5] == 1);

        CumWire.Write(record, sent with { MsAgo = 999_999 });
        t.Check("cum record: an age past what two bytes hold is kept at the most", CumWire.TryRead(record, out back) && back.MsAgo == ushort.MaxValue);

        CumWire.Write(record, sent);
        record[5] = 2;
        t.Check("cum record: one from a later version is not read", !CumWire.TryRead(record, out _));
        CumWire.Write(record, sent);
        record[10] = 9;
        t.Check("cum record: an event this version does not know is not read", !CumWire.TryRead(record, out _));
        CumWire.Write(record, sent);
        record[4] = ToolsWire.PressKind;
        t.Check("cum record: a record of another kind is not read as one", !CumWire.TryRead(record, out _));
        t.Check("cum record: numbers go 1 to 255 and round to 1, never 0", CumWire.Next(0) == 1 && CumWire.Next(254) == 255 && CumWire.Next(255) == 1);
    }

    // ---- a copy of how Entwine 1.5.0.0 reads the records of a live box (PairLive.Accept), as it was ----

    private const byte OldFootKind = 8;

    private static byte OldWithHand(byte kind) => kind is >= OldFootKind and <= OldFootKind + (byte)ActKind.Hold ? (byte)(kind - OldFootKind) : kind;

    /// <summary> What 1.5.0.0 takes from a box's records: pets and holds, Sync presses, intimate and line-up records; and the longest wait it plays pets with. </summary>
    private static (int Acts, int Presses, int Intimate, int LineUps, int Longest) OldRead(ReadOnlySpan<byte> content, uint highest)
    {
        const int header = 17, bytes = 30;
        int count = content[16];
        var (acts, presses, intimate, lineUps, longest) = (0, 0, 0, 0, 0);
        for (var i = 0; i < count; i++)
        {
            var record = content.Slice(header + i * bytes, bytes);
            var before = BinaryPrimitives.ReadUInt16LittleEndian(record[27..]);
            if (OldWithHand(record[4]) != (byte)ActKind.Hold && BinaryPrimitives.ReadUInt32LittleEndian(record) > highest)
                longest = Math.Max(longest, before);
        }

        for (var i = 0; i < count; i++)
        {
            var record = content.Slice(header + i * bytes, bytes);
            if (record[4] == IntimateWire.Kind || record[4] == ToolsWire.PressKind)
                presses += ToolsWire.TryReadPress(record, out _, out _, out _) ? 1 : 0;
            if (record[4] == IntimateWire.Kind)
            {
                intimate++;
                continue;
            }

            if (record[4] == LineUpWire.Kind)
            {
                lineUps++;
                continue;
            }

            if (OldWithHand(record[4]) > (byte)ActKind.Hold)
                continue;

            acts++;
        }

        return (acts, presses, intimate, lineUps, longest);
    }

    private static void OldReader(T t)
    {
        var content = new byte[17 + 10 * 30];
        content[16] = 3;
        var pet = content.AsSpan(17, 30);
        BinaryPrimitives.WriteUInt32LittleEndian(pet, 5);
        pet[4] = (byte)ActKind.Tap;
        BinaryPrimitives.WriteUInt16LittleEndian(pet[27..], 120);
        ToolsWire.WritePress(content.AsSpan(17 + 30, 30), 4, 200, ToolsWire.ThisBuild);
        CumWire.Write(content.AsSpan(17 + 60, 30), new CumNews(9, 60_000, 77, CumWhat.ClimaxSeed, 200));

        var read = OldRead(content, 0);
        t.Check($"cum record: Entwine 1.5.0.0 skips it and reads the rest of the box as before (pets {read.Acts}, presses {read.Presses}, wait {read.Longest} ms)",
            read is { Acts: 1, Presses: 1, Intimate: 0, LineUps: 0, Longest: 120 });

        content[16] = 1;
        CumWire.Write(content.AsSpan(17, 30), new CumNews(255, 65_535, 255, CumWhat.Shot, 255));
        read = OldRead(content, 0);
        t.Check("cum record: alone in a box, 1.5.0.0 takes nothing from it", read is { Acts: 0, Presses: 0, Intimate: 0, LineUps: 0, Longest: 0 });
    }

    private static void Consent(T t)
    {
        var at = Vector3.Zero;
        CumWho Who(ulong key, Vector3 where, bool local = false, bool companion = false, bool pair = false, bool adult = true, bool small = false, ulong partner = 0)
            => new(key, partner, where, local, companion, pair, adult, small);

        var me = Who(1, at, local: true);
        var shooter = Who(2, at + new Vector3(1f, 0f, 0f), pair: true);
        t.Check("cum lands: on the shooter's own body", CumConsent.Takes(shooter, shooter));
        t.Check("cum lands: on the one the shooter is with, wherever they stand", CumConsent.Takes(Who(3, at + new Vector3(30f, 0f, 0f), partner: 2), shooter)
            && CumConsent.Takes(Who(3, at + new Vector3(30f, 0f, 0f)), shooter with { Partner = 3 }));
        t.Check("cum lands: on the user's own companions", CumConsent.Takes(Who(4, at + new Vector3(10f, 0f, 0f), companion: true), shooter));
        t.Check("cum lands: on the user within 4 m, not further", CumConsent.Takes(me, shooter) && !CumConsent.Takes(me with { At = new Vector3(5f, 0f, 1f) }, shooter));
        t.Check("cum lands: on a pair within 4 m whose setup is adult", CumConsent.Takes(Who(5, at, pair: true), shooter));
        t.Check("cum lands: never on a pair whose setup is not adult, also while they still count as the partner, nor from one",
            !CumConsent.Takes(Who(5, at, pair: true, adult: false), shooter) && !CumConsent.Takes(Who(5, at, pair: true, adult: false, partner: 2), shooter with { Partner = 5 })
            && !CumConsent.Takes(Who(5, at, pair: true, adult: false), Who(5, at, pair: true, adult: false)));
        t.Check("cum lands: never on a stranger, however near", !CumConsent.Takes(Who(6, at), shooter));
        t.Check("cum lands: never on a Lalafell, not even their own or a partner's",
            !CumConsent.Takes(Who(7, at, local: true, small: true), Who(7, at, local: true, small: true)) && !CumConsent.Takes(Who(8, at, small: true, partner: 2), shooter)
            && !CumConsent.Takes(me, Who(9, at, pair: true, small: true)));
        t.Check("cum lands: never from or on a body without a key", !CumConsent.Takes(Who(0, at, local: true), shooter) && !CumConsent.Takes(me, Who(0, at)));
        t.Check("cum lands: real skin is read only for bodies it may ever land on: the user, companions, adult pairs and the partner, never a Lalafell",
            CumConsent.MayEverTake(true, false, false, false, false) && CumConsent.MayEverTake(false, true, false, false, false) && CumConsent.MayEverTake(false, false, true, false, false)
            && CumConsent.MayEverTake(false, false, false, true, false) && !CumConsent.MayEverTake(false, false, false, false, false) && !CumConsent.MayEverTake(true, true, true, true, true));
    }

    private static void Shared(T t)
    {
        var setup = CharacterSetup.CreateOpen("Aria Vale");
        var look = new CumShare { Colour = "#ff8000", Amount = 0.9f, Thickness = 0.2f, Stays = 4 };
        var with = ShareCode.Trimmed(setup, adult: true, intimate: true, look);
        var noAdult = ShareCode.Trimmed(setup, adult: false, intimate: true, look);
        var noIntimate = ShareCode.Trimmed(setup, adult: true, intimate: false, look);
        var off = ShareCode.Trimmed(setup, adult: true, intimate: true);
        t.Check("shared look: it goes with adult content and intimate mode on, and only then",
            with.Cum is { Colour: "#ff8000", Stays: 4 } && noAdult.Cum == null && noIntimate.Cum == null && off.Cum == null);

        var code = ShareCode.EncodeForPairs(setup, adult: true, intimate: true, look);
        t.Check("shared look: it comes through the code as it went", ShareCode.TryDecode(code, out var back, out _)
            && back.Cum is { Colour: "#ff8000" } got && MathF.Abs(got.Amount - 0.9f) < 1e-6f && MathF.Abs(got.Thickness - 0.2f) < 1e-6f && got.Stays == 4);
        t.Check("shared look: with cum off the code is as it was before cum (no field at all)",
            ShareCode.EncodeForPairs(setup, adult: true, intimate: true) == ShareCode.Encode(ShareCode.Trimmed(setup, true)) && !JsonOf(ShareCode.Encode(off)).Contains("\"Cum\"", StringComparison.Ordinal));

        var odd = new CumShare { Colour = "pink", Amount = float.NaN, Thickness = 7f, Stays = 99 };
        odd.Sanitize();
        t.Check("shared look: what does not make sense is put right", odd is { Colour: "#f2f0e6", Amount: 0.6f, Thickness: 1f, Stays: CumShare.StaysMost });
        t.Check("shared look: colours go to #rrggbb and back", CumShare.WriteColour(new Vector3(1f, 0.5f, 0f)) == "#ff8000"
            && CumShare.ReadColour("#ff8000", out var colour) && Vector3.Distance(colour, new Vector3(1f, 128f / 255f, 0f)) < 1e-6f);
        t.Check("shared look: the saved settings leave it out (only the code carries it)",
            !Newtonsoft.Json.JsonConvert.SerializeObject(with).Contains("\"Cum\"", StringComparison.Ordinal));
    }

    private static string JsonOf(string code)
    {
        var packed = Convert.FromBase64String(code["ENT1:".Length..]);
        using var input = new System.IO.Compression.DeflateStream(new System.IO.MemoryStream(packed), System.IO.Compression.CompressionMode.Decompress);
        using var reader = new System.IO.StreamReader(input);
        return reader.ReadToEnd();
    }

    /// <summary> A shot's seed sent through the record gives the same shapes on the screen that hears it as on the one that pressed. </summary>
    private static void Seeds(T t)
    {
        const ulong him = 0x51, her = 0x52;
        CumSim Make(out CumTestWorld world)
        {
            world = new CumTestWorld();
            world.Add(new CumTestBody(her, Vector3.Zero, 0f));
            world.Add(new CumTestBody(him, new Vector3(0f, 0.95f, 0.5f), new Vector3(0f, 0.3f, -1f)));
            return new CumSim(world);
        }

        var pressed = Make(out var here);
        var heard = Make(out var there);
        try
        {
            Span<byte> record = stackalloc byte[CumWire.Bytes];
            CumWire.Write(record, new CumNews(1, 0, 173, CumWhat.Shot, 0));
            CumWire.TryRead(record, out var news);
            for (var pulse = 1; pulse <= Climax.Pulses; pulse++)
            {
                pressed.Shoot(him, new Vector3(0f, 0.95f, 0.45f), new Vector3(0f, 0.3f, -1f), Climax.PulseStrengths[pulse - 1], CumWire.SeedOf(173, pulse));
                heard.Shoot(him, new Vector3(0f, 0.95f, 0.45f), new Vector3(0f, 0.3f, -1f), Climax.PulseStrengths[pulse - 1], CumWire.SeedOf(news.Seed, pulse));
                for (var k = 0; k < 20; k++)
                {
                    pressed.Step(1f / 60f, new Vector3(float.NaN));
                    heard.Step(1f / 60f, new Vector3(float.NaN));
                }
            }

            var a = new CumPieceView[2048];
            var b = new CumPieceView[2048];
            var (na, nb) = (pressed.Pieces(a), heard.Pieces(b));
            var same = na == nb && na > 0;
            for (var i = 0; same && i < na; i++)
                same = a[i].Kind == b[i].Kind && Vector3.Distance(a[i].At, b[i].At) < 1e-5f;
            t.Check($"seeds: the same seed through the wire gives the same {na} pieces in the same places on both screens", same);

            var (one, two, again) = (AfterOnePulse(him, 173), AfterOnePulse(him, 174), AfterOnePulse(him, 173));
            var differs = false;
            for (var i = 0; i < Math.Min(one.Length, two.Length); i++)
                differs |= Vector3.Distance(one[i], two[i]) > 1e-4f;
            t.Check($"seeds: another seed gives other shapes ({one.Length} and {two.Length} pieces), the same seed the same again",
                one.Length > 0 && (differs || one.Length != two.Length) && one.AsSpan().SequenceEqual(again));
        }
        finally
        {
            here.Dispose();
            there.Dispose();
        }
    }

    /// <summary> Where the pieces of one strong pulse with this seed are after a third of a second. </summary>
    private static Vector3[] AfterOnePulse(ulong him, byte seed)
    {
        using var world = new CumTestWorld();
        world.Add(new CumTestBody(0x52, Vector3.Zero, 0f));
        world.Add(new CumTestBody(him, new Vector3(0f, 0.95f, 0.5f), new Vector3(0f, 0.3f, -1f)));
        var sim = new CumSim(world);
        sim.Shoot(him, new Vector3(0f, 0.95f, 0.45f), new Vector3(0f, 0.3f, -1f), 1f, CumWire.SeedOf(seed, 1));
        for (var k = 0; k < 20; k++)
            sim.Step(1f / 60f, new Vector3(float.NaN));
        var views = new CumPieceView[2048];
        var n = sim.Pieces(views);
        var at = new Vector3[Math.Min(n, views.Length)];
        for (var i = 0; i < at.Length; i++)
            at[i] = views[i].At;
        return at;
    }
}
