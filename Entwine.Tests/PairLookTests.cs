using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Entwine.Companions;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary>
/// What the first test of pairs' companions between two players showed, without the game: on the pair's screen the
/// companion stood elsewhere than on its owner's (only its spot travelled, and its own steering chose where it came to
/// rest), it lacked Glamourer's advanced colours (only the plain look by the game's numbers travelled), and when the
/// owner's mods could not be lent nobody could tell why. Here: the resting spot (when it is said, how it reads, old
/// readers, and a pair's companion going exactly there), the look boxes (what goes in them, how big looks are, and
/// two plugins sending them through a mailbox in memory), and the words for every answer Penumbra and Glamourer give.
/// </summary>
internal static class PairLookTests
{
    private const float Frame = 1f / 60f;
    private const string Aria = "Aria Vale@73";
    private const string Mira = "Mira Sol@42";
    private const long Now = 1_800_000_000_000;

    public static void Run(T t)
    {
        RestEncoding(t);
        RestSettles(t);
        RestTraffic(t);
        RestOnTheOtherScreen(t);
        LookText(t);
        LookSizes(t);
        LookBoxes(t);
        Lends(t);
        ExactLook(t);
    }

    private static SharedCompanion Lina(string name = "Lina Faye") => new()
    {
        Name = name,
        CopyOfOwner = true,
        Mode = SharedMode.Following,
        Spot = 1,
        Mirrors = true,
        Emote = 52,
    };

    // ---- the resting spot ----

    private static void RestEncoding(T t)
    {
        var resting = Lina() with { Rest = true, RestAt = new Vector3(10.232f, 5.1f, -643.336f), RestFacing = 0.333f, RestOwnerAt = new Vector3(9.5f, 5.1f, -644.2f) };
        var exact = resting with { LookHash = 0x1234_5678_9ABC_DEF0UL, LookSlot = 2, LookLength = 1530 };
        CompanionShare.TryDecode(CompanionShare.Encode([exact], Now), out var read, out _);
        var back = read.Companions.Single();
        t.Check("resting spot, box: one that came to rest says so", back.Rest && !back.Anchored && back.Mode == SharedMode.Following);
        t.NearV("resting spot, box: where, to the centimetre", back.RestAt, new Vector3(10.23f, 5.1f, -643.34f), 0.006f);
        t.Near("resting spot, box: the way it faces there", back.RestFacing, 0.333f, 0.011f);
        t.NearV("resting spot, box: and where its owner stood then", back.RestOwnerAt, resting.RestOwnerAt, 0.006f);
        t.Check("resting spot, box: its exact look's fingerprint, look box and length come along", back is { LookHash: 0x1234_5678_9ABC_DEF0UL, LookSlot: 2, LookLength: 1530 });
        t.Check("resting spot, box: nothing else changes", back.At == Vector3.Zero && back.Facing == 0f && back with { Rest = false, RestAt = default, RestFacing = 0f, RestOwnerAt = default, LookHash = 0, LookSlot = 0, LookLength = 0 } == Lina());

        // An older Entwine reads the fixed part and the plain look, and stops there. With the anchor not set, it reads
        // the place as no place: exactly what it read before.
        var bytes = Convert.FromBase64String(CompanionShare.Encode([exact], Now)[CompanionShare.Prefix.Length..]);
        var plain = Convert.FromBase64String(CompanionShare.Encode([Lina()], Now)[CompanionShare.Prefix.Length..]);
        var flags = bytes[8 + 1 + "Lina Faye".Length];
        t.Check("resting spot, old readers: the anchor stays unset, so an older Entwine reads its place as none", (flags & 4) == 0 && (flags & ~32) == plain[8 + 1 + "Lina Faye".Length]);
        var record = BitConverter.ToUInt16(bytes, 6);
        var oldRecord = BitConverter.ToUInt16(plain, 6);
        t.Check($"resting spot, old readers: what is new comes after everything an older Entwine reads ({record - oldRecord} bytes more, {record} in all, of the 1024 it allows)",
            record - oldRecord == 1 + 12 + 11 && record <= 1024 && bytes.AsSpan(8 + 1 + "Lina Faye".Length + 1, 2).SequenceEqual(plain.AsSpan(8 + 1 + "Lina Faye".Length + 1, 2)));
        var cut = new List<byte>(bytes[..6]);
        cut.AddRange(BitConverter.GetBytes(oldRecord));
        cut.AddRange(bytes.AsSpan(8, oldRecord).ToArray());
        cut[8 + 1 + "Lina Faye".Length] = (byte)(flags & ~32);
        CompanionShare.TryDecode(CompanionShare.Prefix + Convert.ToBase64String(cut.ToArray()), out var old, out _);
        t.Check("resting spot, old readers: and read up to there, it is the companion as before", old.Companions.Single() is { Rest: false, LookHash: 0 } same && same.SameAs(Lina()));

        // What is not believed.
        CompanionShare.TryDecode(CompanionShare.Encode([resting with { RestOwnerAt = resting.RestAt + new Vector3(9f, 0f, 0f) }], Now), out var far, out _);
        t.Check("resting spot, box: a spot far from where its owner stood is no resting spot", far.Companions.Single() is { Rest: false } nofar && nofar.RestAt == Vector3.Zero);
        CompanionShare.TryDecode(CompanionShare.Encode([resting with { Mode = SharedMode.Staying, Anchored = true, At = new Vector3(1f, 2f, 3f) }], Now), out var staying, out _);
        t.Check("resting spot, box: one that stays says where it stays, and no resting spot", staying.Companions.Single() is { Anchored: true, Rest: false } st && st.At == new Vector3(1f, 2f, 3f));
        t.Check("resting spot, box: a look box that is not there is no exact look",
            CompanionShare.TryDecode(CompanionShare.Encode([exact with { LookSlot = 9 }], Now), out var odd, out _) && odd.Companions.Single().LookHash == 0);
        t.Check("resting spot, box: a centimetre is no news: a resting spot a millimetre off says the same",
            CompanionShare.Encode([resting], Now) == CompanionShare.Encode([resting with { RestAt = resting.RestAt + new Vector3(0.001f, 0f, 0f) }], Now));
    }

    private static void RestSettles(T t)
    {
        var rest = new RestSpot();
        var user = new Vector3(0f, 0f, 0f);
        var at = new Vector3(1f, 0f, 1f);

        // Walking: nothing.
        for (var i = 0; i < 60; i++)
            rest.Step(true, at + new Vector3(0f, 0f, i * 0.05f), 0f, 3f, user, Frame);
        t.Check("resting spot: nothing is said while it walks", !rest.Known && rest.Settled == 0);

        // Standing still: after half a second, once.
        at += new Vector3(0f, 0f, 3f);
        for (var i = 0; i < 20; i++)
            rest.Step(true, at, 0.5f, 0f, user, Frame);
        t.Check("resting spot: standing still for less than half a second is not resting yet", !rest.Known);
        for (var i = 0; i < 60; i++)
            rest.Step(true, at, 0.5f, 0f, user, Frame);
        t.Check("resting spot: after half a second it is, and it is said once", rest.Known && rest.Settled == 1 && rest.At == at && rest.Facing == 0.5f && rest.OwnerAt == user);

        // Shuffling a little, turning a little: nothing new.
        for (var i = 0; i < 60; i++)
            rest.Step(true, at + new Vector3(0.12f, 0f, 0f), 0.5f + 0.17f, 0f, user, Frame);
        t.Check("resting spot: 12 cm further and 10 degrees round is nothing new", rest.Settled == 1);

        // Turning round to the user: something new.
        for (var i = 0; i < 60; i++)
            rest.Step(true, at + new Vector3(0.12f, 0f, 0f), 0.5f + 0.35f, 0f, user, Frame);
        t.Check("resting spot: turned 20 degrees, it is said anew", rest.Settled == 2);

        // Another stop further on.
        for (var i = 0; i < 60; i++)
            rest.Step(true, at + new Vector3(0.6f, 0f, 0f), 0.85f, 0f, user + new Vector3(0.6f, 0f, 0f), Frame);
        t.Check("resting spot: come to rest 50 cm further on, it is said anew, with where its owner stands now", rest.Settled == 3 && rest.OwnerAt == new Vector3(0.6f, 0f, 0f));

        // Staying, sitting, standing in the user: no resting spot at all.
        rest.Step(false, at, 0f, 0f, user, Frame);
        t.Check("resting spot: staying or sitting, there is none", !rest.Known);
    }

    /// <summary> An owner walks about and stops five times; the companion box says something new once for each stop, never while walking. </summary>
    private static void RestTraffic(T t)
    {
        var steer = new Steering();
        var heading = new Heading();
        var rest = new RestSpot();
        var owner = Vector3.Zero;
        var facing = 0f;
        heading.Update(owner, facing, 0f);
        steer.Place(FollowSpots.Spot(owner, heading.Angle, 1), facing);
        var texts = 0;
        var last = string.Empty;
        var stops = 0;
        var moving = false;
        for (var frame = 0; frame < 60 * 30; frame++)
        {
            // Five times: walk for two seconds in some direction, then stand for four.
            var phase = frame % 360;
            var walking = phase < 120;
            if (walking && !moving)
                stops++;
            moving = walking;
            if (walking)
            {
                facing = (frame / 360) * 1.3f;
                owner += new Vector3(MathF.Sin(facing), 0f, MathF.Cos(facing)) * (4.5f * Frame);
            }

            heading.Update(owner, facing, Frame);
            steer.Follow(FollowSpots.Spot(owner, heading.Angle, 1), owner, facing, Frame, heading.Speed);
            rest.Step(true, steer.Position, steer.Facing, steer.Speed, owner, Frame);
            var said = CompanionShare.Encode([Lina() with { Rest = rest.Known, RestAt = rest.At, RestFacing = rest.Facing, RestOwnerAt = rest.OwnerAt }], Now);
            if (said != last)
            {
                last = said;
                texts++;
            }
        }

        t.Check($"resting spot, traffic: five stops in 30 s: {rest.Settled} resting spots, so the companion box says something new {texts - 1} times after the first", stops == 5 && rest.Settled is >= 5 and <= 7 && texts - 1 == rest.Settled);
    }

    private static void RestOnTheOtherScreen(T t)
    {
        // On the owner's screen it came to rest to their right; on this screen its own steering, going by how the owner
        // walked here, would put it on their left. With the resting spot it stands where it stands there.
        var owner = new Vector3(0f, 0f, 0f);
        var restAt = new Vector3(-0.9f, 0f, -1.0f);
        var state = Lina() with { Rest = true, RestAt = restAt, RestFacing = 1.1f, RestOwnerAt = owner };
        var steer = new Steering();
        var heading = new Heading();
        heading.Update(owner, MathF.PI, 0f);
        steer.Place(FollowSpots.Spot(owner, heading.Angle, state.Spot), MathF.PI);
        var startedAt = steer.Position;
        for (var frame = 0; frame < 60 * 4; frame++)
        {
            heading.Update(owner, MathF.PI, Frame);
            MirrorMotion.Step(steer, heading, state, owner, MathF.PI, Frame, held: false);
        }

        t.Check($"resting spot, the other screen: it started {Vector3.Distance(startedAt, restAt):F1} m from where it rests on its owner's screen", Vector3.Distance(startedAt, restAt) > 1f);
        t.Check($"resting spot, the other screen: it walks to exactly that spot ({Vector3.Distance(steer.Position, restAt) * 100f:F0} cm off) and stands",
            Vector3.Distance(steer.Position, restAt) <= MirrorMotion.RestWithin && steer.Gait == Gait.Idle);
        t.Near("resting spot, the other screen: facing the way it faces there", Steering.Wrap(steer.Facing - state.RestFacing), 0f, 0.02f);

        // The owner walks off: it follows by itself, toward its own spot, not back to the old resting spot.
        for (var frame = 0; frame < 60 * 3; frame++)
        {
            owner += new Vector3(0f, 0f, 4.5f * Frame);
            heading.Update(owner, 0f, Frame);
            MirrorMotion.Step(steer, heading, state, owner, 0f, Frame, held: false);
        }

        var spot = FollowSpots.Spot(owner, heading.Angle, state.Spot);
        t.Check($"resting spot, the other screen: its owner walking, it follows by itself ({Vector3.Distance(steer.Position, spot):F1} m from its own spot)",
            Vector3.Distance(steer.Position, spot) < 2.5f && Vector3.Distance(steer.Position, restAt) > 5f);

        // Standing still somewhere else than they stood on their own screen (an old word): its own spot, not that one.
        for (var frame = 0; frame < 60 * 4; frame++)
        {
            heading.Update(owner, 0f, Frame);
            MirrorMotion.Step(steer, heading, state, owner, 0f, Frame, held: false);
        }

        spot = FollowSpots.Spot(owner, heading.Angle, state.Spot);
        t.Check("resting spot, the other screen: an old resting spot, from where its owner no longer stands, does not count", !MirrorMotion.Resting(state, heading, owner) && Vector3.Distance(steer.Position, spot) < 0.8f);

        // The new word comes: there it goes.
        var newer = state with { RestAt = owner + new Vector3(1.2f, 0f, -0.5f), RestFacing = -0.4f, RestOwnerAt = owner + new Vector3(0.3f, 0f, 0.1f) };
        for (var frame = 0; frame < 60 * 4; frame++)
        {
            heading.Update(owner, 0f, Frame);
            MirrorMotion.Step(steer, heading, newer, owner, 0f, Frame, held: false);
        }

        t.Check($"resting spot, the other screen: the new resting spot, with its owner standing within a metre of where they stood: there ({Vector3.Distance(steer.Position, newer.RestAt) * 100f:F0} cm off)",
            Vector3.Distance(steer.Position, newer.RestAt) <= MirrorMotion.RestWithin);
        t.Check("resting spot, the other screen: staying, and sitting, still go by where it stays",
            !MirrorMotion.Resting(newer with { Anchored = true, Mode = SharedMode.Staying }, heading, owner));
    }

    // ---- the look boxes ----

    private static void LookText(T t)
    {
        var state = Glamour(20, 7);
        t.Check("exact look, box text: Glamourer's text comes back exactly as it went in", LookBox.TryFromBox(LookBox.ToBox(state), out var back) && back == state);
        t.Check("exact look, box text: with nothing in it that the box's own lock would spell out long", !LookBox.ToBox(state).Contains('+') && !LookBox.ToBox(state).Contains('/'));
        t.Check("exact look, box text: a fingerprint is never 0, the same for the same look, another for another",
            LookBox.Hash(state) != 0 && LookBox.Hash(state) == LookBox.Hash(string.Concat(state)) && LookBox.Hash(state) != LookBox.Hash(Glamour(20, 8)));
        t.Check("exact look, box text: junk, a setup code, something too long and a newer kind are no look",
            !LookBox.TryFromBox("junk", out _) && !LookBox.TryFromBox("ENT1:abc", out _) && !LookBox.TryFromBox(LookBox.Prefix + "ab<c", out _)
            && !LookBox.TryFromBox(LookBox.Prefix + new string('A', LookBox.MostText + 1), out _) && !LookBox.TryFromBox("ENTL2:AAAA", out _));
        t.Check("exact look, box text: what fits and what does not", LookBox.Fits(state) && !LookBox.Fits(new string('A', LookBox.MostText + 1)) && !LookBox.Fits(string.Empty) && !LookBox.Fits(null));
    }

    /// <summary>
    /// A Glamourer state as GetStateBase64 gives it: a design as JSON (gear with dyes, body, the advanced colours and
    /// any advanced dyes), gzipped behind a version byte, in base64, as Glamourer's DesignConverter makes it. Made up,
    /// in the shape Glamourer writes, with <paramref name="dyes"/> rows of advanced dyes of colours of their own.
    /// </summary>
    internal static string Glamour(int dyes, int seed)
    {
        var random = new Random(seed);
        var json = new StringBuilder("{\"FileVersion\":2,\"Equipment\":{");
        void Add(FormattableString part) => json.Append(FormattableString.Invariant(part));
        string[] slots = ["MainHand", "OffHand", "Head", "Body", "Hands", "Legs", "Feet", "Ears", "Neck", "Wrists", "RFinger", "LFinger"];
        foreach (var slot in slots)
            Add($"\"{slot}\":{{\"ItemId\":{random.Next(1, 50000)},\"Stain\":{random.Next(0, 120)},\"Stain2\":{random.Next(0, 120)},\"Crest\":false,\"Apply\":true,\"ApplyStain\":true,\"ApplyCrest\":true}},");
        json.Append("\"Hat\":{\"Show\":true,\"Apply\":true},\"VFX\":{\"Show\":true,\"Apply\":true},\"Visor\":{\"IsToggled\":false,\"Apply\":true},\"Weapon\":{\"Show\":true,\"Apply\":true}},");
        Add($"\"Bonus\":{{\"Glasses\":{{\"BonusId\":{random.Next(0, 40)},\"Apply\":true}}}},\"Customize\":{{\"ModelId\":0,");
        string[] customize = ["Race", "Gender", "BodyType", "Height", "Clan", "Face", "Hairstyle", "Highlights", "SkinColor", "EyeColorRight", "HairColor", "HighlightsColor",
            "FacialFeature1", "FacialFeature2", "FacialFeature3", "FacialFeature4", "FacialFeature5", "FacialFeature6", "FacialFeature7", "LegacyTattoo", "TattooColor",
            "Eyebrows", "EyeColorLeft", "EyeShape", "SmallIris", "Nose", "Jaw", "Mouth", "Lipstick", "LipColor", "MuscleMass", "TailShape", "BustSize", "FacePaint",
            "FacePaintReversed", "FacePaintColor"];
        foreach (var key in customize)
            Add($"\"{key}\":{{\"Value\":{random.Next(0, 200)},\"Apply\":true}},");
        json.Append("\"Wetness\":{\"Value\":false,\"Apply\":true}},\"Parameters\":{");
        string[] parameters = ["FacePaintUvMultiplier", "FacePaintUvOffset", "DecalColor", "LeftLimbalIntensity", "RightLimbalIntensity", "SkinDiffuse", "SkinSpecular",
            "LipDiffuse", "HairDiffuse", "HairSpecular", "HairHighlight", "LeftEye", "RightEye", "FeatureColor"];
        foreach (var key in parameters)
            Add($"\"{key}\":{{\"Red\":{random.NextDouble():F6},\"Green\":{random.NextDouble():F6},\"Blue\":{random.NextDouble():F6},\"Apply\":true}},");
        json.Length--;
        json.Append("},\"Materials\":{");

        // Advanced dyes: a row per material row dyed, of the few colours an outfit has.
        var palette = Enumerable.Range(0, 12).Select(_ => random.NextDouble()).ToArray();
        for (var row = 0; row < dyes; row++)
        {
            var (a, b, c) = (palette[random.Next(12)], palette[random.Next(12)], palette[random.Next(12)]);
            Add($"\"{row % 10}-{row / 10 % 4}-{row % 32}\":{{\"DiffuseR\":{a:F5},\"DiffuseG\":{b:F5},\"DiffuseB\":{c:F5},\"SpecularR\":{c:F5},\"SpecularG\":{c:F5},\"SpecularB\":{c:F5},");
            Add($"\"SpecularA\":1.0,\"EmissiveR\":0.0,\"EmissiveG\":0.0,\"EmissiveB\":0.0,\"Gloss\":{(random.Next(2) == 0 ? 20.0 : 50.0):F1},\"Enabled\":true,\"Revert\":false}},");
        }

        if (dyes > 0)
            json.Length--;
        json.Append("}}");

        using var output = new MemoryStream();
        output.WriteByte(6);
        using (var zip = new GZipStream(output, CompressionMode.Compress, leaveOpen: true))
            zip.Write(Encoding.UTF8.GetBytes(json.ToString()));
        return Convert.ToBase64String(output.ToArray());
    }

    private static void LookSizes(T t)
    {
        var plain = Glamour(0, 1);
        var some = Glamour(20, 2);
        var many = Glamour(70, 3);
        var most = Glamour(335, 4);
        t.Check($"exact look, sizes: a look without advanced dyes is {plain.Length} characters, with 20 rows of them {some.Length}, with 70 {many.Length}: each fits a box (at most {LookBox.MostText})",
            LookBox.Fits(plain) && LookBox.Fits(some) && LookBox.Fits(many));
        t.Check($"exact look, sizes: one with 335 rows of advanced dyes is {most.Length} characters: too big, so its pairs see the plain look instead", !LookBox.Fits(most));

        // The longest look that is sent, from the longest name there can be, still fits the mailbox's own limit.
        var secret = RandomNumberGenerator.GetBytes(32);
        var longest = "Wilhelmina Feathertonx@1234";
        var biggest = LookBox.ToBox(new string('A', LookBox.MostText - 4) + "+/+/");
        var address = PairCrypto.LookAddress(secret, longest, 3);
        var box = PairCrypto.Seal(secret, longest, address, new BoxContent(Now, longest, biggest));
        t.Check($"exact look, sizes: the longest look sent, from the longest name: {box.Length} bytes in its box, of the {Entwine.Relay.MailboxStore.DefaultBox.MaxBytes} the mailbox allows",
            box.Length <= Entwine.Relay.MailboxStore.DefaultBox.MaxBytes && LookBox.MostBytes == Entwine.Relay.MailboxStore.DefaultBox.MaxBytes);
        var typical = PairCrypto.Seal(secret, Aria, PairCrypto.LookAddress(secret, Aria, 0), new BoxContent(Now, Aria, LookBox.ToBox(some)));
        t.Check($"exact look, sizes: a typical one: {typical.Length} bytes in its box", typical.Length < 2600);

        // Four out, each with an exact look: the companion box only grows by their fingerprints.
        var four = Enumerable.Range(0, 4).Select(i => Lina($"Name Number{(char)('a' + i)}") with { LookHash = LookBox.Hash(some) + (ulong)i, LookSlot = (byte)i, LookLength = (ushort)some.Length, Rest = true, RestAt = new Vector3(1f, 0f, 1f), RestOwnerAt = Vector3.Zero }).ToList();
        var said = PairCrypto.Seal(secret, Aria, PairCrypto.CompanionAddress(secret, Aria), new BoxContent(Now, Aria, CompanionShare.Encode(four, Now)));
        t.Check($"exact look, sizes: the companion box with four out, each resting and with an exact look: {said.Length} bytes", said.Length < 1300);
        t.Check("exact look, sizes: four look boxes, apart from each other and from every other box",
            new[] { PairCrypto.LookAddress(secret, Aria, 0), PairCrypto.LookAddress(secret, Aria, 1), PairCrypto.LookAddress(secret, Aria, 2), PairCrypto.LookAddress(secret, Aria, 3),
                PairCrypto.CompanionAddress(secret, Aria), PairCrypto.BoxAddress(secret, Aria), PairCrypto.LiveAddress(secret, Aria), PairCrypto.LookAddress(secret, Mira, 0) }.Distinct().Count() == 8);
    }

    private static PairLink Link(string identity, byte[] secret) => new() { Identity = identity, Name = identity.Split('@')[0], World = "World", Secret = Convert.ToBase64String(secret) };

    private static void LookBoxes(T t)
    {
        var (retry, giveUp, putRetry) = (LookSync.RetryEvery, LookSync.GiveUpAfter, LookSync.PutRetryAfter);
        try
        {
            var box = new MemoryMailbox();
            var secret = RandomNumberGenerator.GetBytes(32);
            var clock = 1_000_000L;
            long Read() => clock;
            var aria = new LookSync(box, Read, Read);
            var mira = new LookSync(box, Read, Read);
            var toMira = Link(Mira, secret);
            var toAria = Link(Aria, secret);
            var (deviceA, deviceM) = (RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32));
            var looks = new[] { LookBox.ToBox(Glamour(20, 11)), string.Empty, string.Empty, string.Empty };
            var hash = LookBox.Hash(Glamour(20, 11));

            void Round(bool together, IEnumerable<(string, int, ulong)>? wanted = null)
            {
                aria.Update(Aria, looks, [toMira], deviceA, together ? [Mira] : [], []);
                mira.Update(Mira, new string[4], [toAria], deviceM, together ? [Aria] : [], wanted ?? []);
                aria.PublishAsync(CancellationToken.None).Wait();
                mira.FetchAsync(CancellationToken.None).Wait();
                clock += 100;
            }

            Round(together: false);
            t.Check("exact look, boxes: with the pair out of sight, nothing is written", box.Puts == 0);
            Round(together: true);
            t.Check("exact look, boxes: in sight, the look goes into its look box once", box.Puts == 1 && box.Peek(MailKind.Box, PairCrypto.LookAddress(secret, Aria, 0)) != null);
            Round(together: true);
            t.Check("exact look, boxes: nothing asked for, nothing read", box.Reads == 0 && mira.Reads == 0);

            Round(together: true, [(Aria, 0, hash)]);
            t.Check("exact look, boxes: asked for by its fingerprint, it is read once and is here, exactly as it went",
                mira.LookOf(Aria, 0, hash) == Glamour(20, 11) && mira.StateOf(Aria, 0, hash) == LookWait.Here && mira.Reads == 1);
            var (puts, reads) = (box.Puts, mira.Reads);
            for (var i = 0; i < 20; i++)
                Round(together: true, [(Aria, 0, hash)]);
            t.Check("exact look, boxes: nothing changes, nothing more is written or read", box.Puts == puts && mira.Reads == reads);

            // It changes: one more write, and one more read once the companion box names the new one.
            looks[0] = LookBox.ToBox(Glamour(21, 12));
            var newer = LookBox.Hash(Glamour(21, 12));
            Round(together: true, [(Aria, 0, newer)]);
            t.Check("exact look, boxes: changed, it is written once more and read once more", box.Puts == puts + 1 && mira.Reads == reads + 1 && mira.LookOf(Aria, 0, newer) == Glamour(21, 12));
            t.Check("exact look, boxes: the old fingerprint does not give the new look", mira.LookOf(Aria, 0, hash) == null);

            // A look the box does not hold (its owner's Entwine could not write it): asked again now and then, then given up.
            LookSync.RetryEvery = TimeSpan.FromSeconds(1);
            LookSync.GiveUpAfter = TimeSpan.FromSeconds(5);
            reads = mira.Reads;
            for (var i = 0; i < 80; i++)
                Round(together: true, [(Aria, 0, 0xDEAD_BEEFUL)]);
            t.Check($"exact look, boxes: a look the box never holds is asked for again every second ({mira.Reads - reads} reads in 8 s), then given up",
                mira.Reads - reads is >= 4 and <= 6 && mira.StateOf(Aria, 0, 0xDEAD_BEEFUL) == LookWait.GaveUp && mira.LookOf(Aria, 0, 0xDEAD_BEEFUL) == null);

            // Four companions with looks: four boxes.
            for (var i = 1; i < 4; i++)
                looks[i] = LookBox.ToBox(Glamour(5 + i, 20 + i));
            puts = box.Puts;
            Round(together: true);
            t.Check("exact look, boxes: four out with looks: four look boxes, the three new ones written once each", box.Puts == puts + 3);

            // A pair the user shares nothing with gets none.
            looks[0] = LookBox.ToBox(Glamour(22, 13));
            toMira.Share = false;
            puts = box.Puts;
            Round(together: true);
            t.Check("exact look, boxes: a pair the user shares nothing with is sent no look", box.Puts == puts);
            toMira.Share = true;

            // Somebody else's secret cannot open it; an older plugin never looks there.
            var stranger = new LookSync(box, Read, Read);
            stranger.Update(Mira, new string[4], [Link(Aria, RandomNumberGenerator.GetBytes(32))], RandomNumberGenerator.GetBytes(32), [Aria], [(Aria, 1, LookBox.Hash(Glamour(6, 21)))]);
            stranger.FetchAsync(CancellationToken.None).Wait();
            t.Check("exact look, boxes: with another pair's secret, nothing opens", stranger.LookOf(Aria, 1, LookBox.Hash(Glamour(6, 21))) == null);
            var old = new PairSync(box, Read, Read);
            old.Update(Mira, "ENT1:mira", [toAria], RandomNumberGenerator.GetBytes(32), [Aria]);
            old.StepAsync(CancellationToken.None).Wait();
            t.Check("exact look, boxes: an older plugin, which reads setup boxes only, finds none of it", old.ReceivedOf(Aria) == null);

            // A box played back that is older than one already seen is not taken.
            var played = box.Peek(MailKind.Box, PairCrypto.LookAddress(secret, Aria, 0))!;
            clock += 1000;
            Round(together: true);
            var latest = LookBox.Hash(Glamour(22, 13));
            Round(together: true, [(Aria, 0, latest)]);
            box.PutAsync(MailKind.Box, PairCrypto.LookAddress(secret, Aria, 0), played, PairCrypto.WriteToken(deviceA, PairCrypto.LookAddress(secret, Aria, 0)), CancellationToken.None).Wait();
            mira.Update(Mira, new string[4], [toAria], deviceM, [Aria], [(Aria, 0, LookBox.Hash(Glamour(21, 12)))]);
            mira.FetchAsync(CancellationToken.None).Wait();
            t.Check("exact look, boxes: an old box played back is not taken for news", mira.LookOf(Aria, 0, latest) == Glamour(22, 13) && mira.LookOf(Aria, 0, LookBox.Hash(Glamour(21, 12))) == null);
        }
        finally
        {
            (LookSync.RetryEvery, LookSync.GiveUpAfter, LookSync.PutRetryAfter) = (retry, giveUp, putRetry);
        }
    }

    // ---- lending the owner's mods, in plain words ----

    /// <summary> Penumbra as the checks have it answer. </summary>
    private sealed class Penumbra
    {
        public (bool, bool, (Guid, string)) Owner = (true, false, (Sync, "Lightless_ABC123"));
        public (bool, bool, (Guid, string)) Companion = (false, false, (Guid.Empty, "Default"));
        public readonly Queue<int> Answers = new();
        public readonly List<bool> Forced = new();

        public (bool, bool, (Guid, string)) CollectionFor(int index) => index == OwnerIndex ? Owner : Companion;

        public int Assign(Guid collection, int index, bool force)
        {
            Forced.Add(force);
            return Answers.Count > 0 ? Answers.Dequeue() : 0;
        }

        public Lend Lend(bool lentBefore = false) => MirrorLend.Decide("Lina Faye", "Aria Vale", CompanionIndex, OwnerIndex, lentBefore, CollectionFor, Assign);
    }

    private static readonly Guid Sync = new("6d6f6f6e-0000-4000-8000-000000000001");
    private const int OwnerIndex = 12, CompanionIndex = 200;

    private static void Lends(T t)
    {
        var penumbra = new Penumbra();
        var lend = penumbra.Lend();
        t.Check($"lending: taken: lent, and said with the collection's name ({lend.Words})", lend.Done && lend.Collection == Sync && lend.Words.Contains("Lightless_ABC123") && penumbra.Forced.SequenceEqual([false]));

        penumbra = new Penumbra();
        penumbra.Answers.Enqueue(2);
        lend = penumbra.Lend();
        t.Check($"lending: the owner's collection is one of the user's own: not lent, and said why ({lend.Words})", !lend.Done && !lend.Again && lend.Words.Contains("your own collection"));

        penumbra = new Penumbra { Companion = (true, false, (Sync, "Lightless_ABC123")) };
        penumbra.Answers.Enqueue(6);
        lend = penumbra.Lend();
        t.Check($"lending: the name has that very collection already: as good as lent ({lend.Words})", lend.Done && lend.Words.Contains("already") && penumbra.Forced.SequenceEqual([false]));

        penumbra = new Penumbra();
        penumbra.Answers.Enqueue(6);
        penumbra.Answers.Enqueue(0);
        lend = penumbra.Lend(lentBefore: true);
        t.Check($"lending: Entwine's own earlier lend is there, to a collection the owner no longer has: replaced ({lend.Words})", lend.Done && lend.Words.Contains("new mods") && penumbra.Forced.SequenceEqual([false, true]));

        penumbra = new Penumbra();
        penumbra.Answers.Enqueue(6);
        lend = penumbra.Lend();
        t.Check($"lending: one of the user's own set for the name: kept, never forced over, and the name is known as claimed so the companion can get another ({lend.Words})",
            !lend.Done && lend.Claimed && lend.Words.Contains("keeps that one") && penumbra.Forced.SequenceEqual([false]));
        t.Check("lending: only that answer claims a name", !new Penumbra().Lend().Claimed && !new Penumbra { Companion = (true, false, (Sync, "Lightless_ABC123")) }.Lend().Claimed);

        penumbra = new Penumbra();
        penumbra.Answers.Enqueue(11);
        lend = penumbra.Lend();
        t.Check($"lending: Penumbra cannot tell who it is yet: asked again in a moment ({lend.Words})", !lend.Done && lend.Again && lend.Words.Contains("trying again"));

        penumbra = new Penumbra();
        penumbra.Answers.Enqueue(255);
        lend = penumbra.Lend();
        t.Check($"lending: Penumbra would not add it: said why ({lend.Words})", !lend.Done && lend.Words.Contains("lists another"));

        penumbra = new Penumbra();
        penumbra.Answers.Enqueue(18);
        lend = penumbra.Lend();
        t.Check($"lending: Penumbra could not take back an earlier one: said why ({lend.Words})", !lend.Done && lend.Words.Contains("could not replace"));

        penumbra = new Penumbra { Owner = (true, true, (new Guid("6d6f6f6e-0000-4000-8000-000000000009"), "My Friends")) };
        lend = penumbra.Lend();
        t.Check($"lending: the user gives the owner a collection by name: not lent, never asked, and said why ({lend.Words})", !lend.Done && penumbra.Forced.Count == 0 && lend.Words.Contains("by name"));

        penumbra = new Penumbra { Owner = (false, false, (Guid.Empty, string.Empty)) };
        lend = penumbra.Lend();
        t.Check($"lending: Penumbra does not see the owner's character: asked again in a moment ({lend.Words})", !lend.Done && lend.Again && penumbra.Forced.Count == 0);

        penumbra = new Penumbra { Companion = (true, false, (new Guid("6d6f6f6e-0000-4000-8000-000000000005"), "Default")) };
        lend = penumbra.Lend();
        t.Check($"lending: taken, but asked back Penumbra names another: said ({lend.Words})", lend.Done && lend.Words.Contains("still names"));

        t.Check("lending: without Penumbra: said so", MirrorLend.Missing("Lina Faye", "Aria Vale").Contains("not there"));
    }

    private static void ExactLook(T t)
    {
        var done = ExactLookWords.After("Lina Faye", "Aria Vale", 0);
        t.Check($"exact look: Glamourer takes it ({done})", done.Contains("exact Glamourer look") && done.Contains("Aria Vale's screen"));
        var refused = ExactLookWords.After("Lina Faye", "Aria Vale", 7);
        t.Check($"exact look: Glamourer cannot read it: the plain look stays, and said why ({refused})", refused.Contains("answer 7") && refused.Contains("could not read") && refused.Contains("plain look"));
        t.Check("exact look: without Glamourer on the pair's side: the plain look stays", ExactLookWords.Missing("Lina Faye").Contains("not there") && ExactLookWords.Missing("Lina Faye").Contains("plain look"));
        t.Check("exact look: Glamourer gives none on the owner's side: said why", ExactLookWords.NotRead(2).Contains("answer 2") && ExactLookWords.NotRead(2).Contains("does not see"));
    }
}
