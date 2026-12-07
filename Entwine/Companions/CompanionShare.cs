using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using Entwine.Deform;

namespace Entwine.Companions;

/// <summary>
/// A companion's look as the game itself has it: its body, its gear and its weapons, by the game's own numbers. No
/// mods: those are files on the owner's computer, and only a sync plugin carries them. Knows nothing of the game, so
/// the offline checks run it; reading it from a character and putting it on one is the companions' own business.
/// </summary>
internal sealed class GameLook
{
    public const int CustomizeBytes = 26;
    public const int GearSlots = 10;
    public const int WeaponSlots = 2;
    public const int GlassesSlots = 2;

    /// <summary> How many bytes a look takes in a companion box. </summary>
    public const int Bytes = CustomizeBytes + GearSlots * 5 + WeaponSlots * 8 + GlassesSlots * 2;

    /// <summary> The game's 26 bytes of a body: race, sex, build, height, clan, face, hair, colours and the rest. </summary>
    public byte[] Customize { get; } = new byte[CustomizeBytes];

    /// <summary> Head, body, hands, legs, feet, ears, neck, wrists, right and left ring: the model number, its variant and two dyes, as the game packs them (the low five bytes). </summary>
    public ulong[] Gear { get; } = new ulong[GearSlots];

    /// <summary> The main hand and the off hand: model, kind, variant and two dyes, as the game packs them. </summary>
    public ulong[] Weapons { get; } = new ulong[WeaponSlots];

    /// <summary> The two pairs of glasses the game knows, by their number; 0 for none. </summary>
    public ushort[] Glasses { get; } = new ushort[GlassesSlots];

    public byte Race => Customize[0];

    public byte Sex => Customize[1];

    public byte Clan => Customize[4];

    /// <summary> A body the game has: a race, a sex and a clan that go together. Anything else is not put on a companion. </summary>
    public bool Plausible
        => Race is >= 1 and <= 8 && Sex <= 1 && (Clan == Race * 2 - 1 || Clan == Race * 2) && Customize[2] is >= 1 and <= 4 && Customize[3] <= 100;

    public bool Same(GameLook? other)
    {
        if (other == null)
            return false;

        return Customize.AsSpan().SequenceEqual(other.Customize) && Gear.AsSpan().SequenceEqual(other.Gear)
               && Weapons.AsSpan().SequenceEqual(other.Weapons) && Glasses.AsSpan().SequenceEqual(other.Glasses);
    }

    public void Write(Span<byte> into)
    {
        Customize.CopyTo(into);
        var at = CustomizeBytes;
        foreach (var gear in Gear)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(into[at..], (ushort)gear);
            into[at + 2] = (byte)(gear >> 16);
            into[at + 3] = (byte)(gear >> 24);
            into[at + 4] = (byte)(gear >> 32);
            at += 5;
        }

        foreach (var weapon in Weapons)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(into[at..], weapon);
            at += 8;
        }

        foreach (var glasses in Glasses)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(into[at..], glasses);
            at += 2;
        }
    }

    public static GameLook Read(ReadOnlySpan<byte> from)
    {
        var look = new GameLook();
        from[..CustomizeBytes].CopyTo(look.Customize);
        var at = CustomizeBytes;
        for (var i = 0; i < GearSlots; i++)
        {
            look.Gear[i] = BinaryPrimitives.ReadUInt16LittleEndian(from[at..]) | ((ulong)from[at + 2] << 16) | ((ulong)from[at + 3] << 24) | ((ulong)from[at + 4] << 32);
            at += 5;
        }

        for (var i = 0; i < WeaponSlots; i++)
        {
            look.Weapons[i] = BinaryPrimitives.ReadUInt64LittleEndian(from[at..]);
            at += 8;
        }

        for (var i = 0; i < GlassesSlots; i++)
        {
            look.Glasses[i] = BinaryPrimitives.ReadUInt16LittleEndian(from[at..]);
            at += 2;
        }

        return look;
    }
}

/// <summary> What a companion is doing about its owner, as their pairs are told. </summary>
internal enum SharedMode : byte
{
    Following,
    Staying,
    Coming,
}

/// <summary>
/// One companion of the user's as their pairs are told about it: everything a pair's Entwine needs to have the same
/// companion on their screen do the same things, and nothing that changes from moment to moment. Where it walks while
/// it follows is worked out on the pair's screen from where its owner walks there; only where it stays, when it
/// stays, is said.
/// </summary>
internal sealed record SharedCompanion
{
    public string Name { get; init; } = string.Empty;

    /// <summary> Its look is a copy of its owner's own character. </summary>
    public bool CopyOfOwner { get; init; }

    /// <summary> How it looks to the game; null while that is not known yet. </summary>
    public GameLook? Look { get; init; }

    public SharedMode Mode { get; init; }

    /// <summary> Which of the spots around its owner it keeps while it follows. </summary>
    public byte Spot { get; init; }

    /// <summary> It stays at <see cref="At"/>, facing <see cref="Facing"/>: told to stay, or sitting or lying where it is. </summary>
    public bool Anchored { get; init; }

    public Vector3 At { get; init; }

    public float Facing { get; init; }

    /// <summary> It does what its owner does: the emotes its owner starts. </summary>
    public bool Mirrors { get; init; }

    /// <summary> It stands in its owner for their emotes. </summary>
    public bool StandsIn { get; init; }

    /// <summary> The emote or pose picked for it (the one it plays standing in its owner), by its row in the game's Emote sheet; 0 for none. </summary>
    public uint Emote { get; init; }

    /// <summary> The looping emote or pose its owner had it play, which it plays now; 0 for none. </summary>
    public uint Loop { get; init; }

    /// <summary> The emote that is over by itself its owner had it play last, and a number that goes up with each time. </summary>
    public uint Once { get; init; }

    public byte OnceSerial { get; init; }

    /// <summary>
    /// Following, it came to rest at <see cref="RestAt"/>, facing <see cref="RestFacing"/>, while its owner stood at
    /// <see cref="RestOwnerAt"/>: on the pair's screen it goes to exactly that spot while its owner stands there, and
    /// follows by itself while its owner moves. Said only when it settles somewhere new, never while it walks.
    /// </summary>
    public bool Rest { get; init; }

    public Vector3 RestAt { get; init; }

    public float RestFacing { get; init; }

    public Vector3 RestOwnerAt { get; init; }

    /// <summary>
    /// Its exact look as Glamourer has it on its owner's screen, which travels in a look box of its own (slot
    /// <see cref="LookSlot"/>, <see cref="LookLength"/> characters): a short fingerprint of it, so the pair knows when
    /// it changed and that the box holds this one. 0 for none: then the plain look by the game's numbers is all.
    /// </summary>
    public ulong LookHash { get; init; }

    public byte LookSlot { get; init; }

    public ushort LookLength { get; init; }
    /// <summary> What it does when petted, as its owner set it. Older versions say nothing about it, which reads as a lean. </summary>
    public CompanionReaction Reacts { get; init; } = CompanionReaction.Lean;

    /// <summary> True when both say the same, look included. </summary>
    public bool SameAs(SharedCompanion? other)
        => other != null && this with { Look = null } == other with { Look = null } && (Look == null ? other.Look == null : Look.Same(other.Look));
}

/// <summary> What a pair's companion box said: their companions that are out, and when it was last said. </summary>
internal sealed record SharedCompanions(IReadOnlyList<SharedCompanion> Companions, uint Stamp);

/// <summary>
/// The user's companions as a line of text for their pairs' companion boxes, and back. Small and plain: a few bytes
/// of what goes on per companion (its name, its look by the game's own numbers, whether it follows or where it stays,
/// what it plays), packed, with a stamp of the time that is said again every two minutes while any is out, so that a
/// pair whose plugin stopped without a word stops showing them after a few minutes.
///
/// Later versions can add to it without older ones breaking: every companion's part says how long it is, an older
/// reader takes what it knows and skips the rest, and only a change an older reader could not cope with gets a new
/// prefix, which an older reader then simply does not show.
/// </summary>
internal static class CompanionShare
{
    public const string Prefix = "ENTC1:";

    /// <summary> As many companions as one box says: as many as can be out at once. </summary>
    public const int MaxCompanions = CompanionConfig.MaxOut;

    /// <summary> Text longer than this is no companion box. Four companions with the longest names take under 1 KB. </summary>
    public const int MaxText = 4096;

    /// <summary> A stamp further from the time here than this, in minutes, is not believed: the owner's plugin is gone, or the box is an old one. </summary>
    public const uint FreshMinutes = 6;

    private const int HeaderBytes = 6;
    private const int FixedBytes = 1 + 1 + 1 + 16 + 13;
    private const int MostRecordBytes = 1024;

    private const byte CopyFlag = 1, LookFlag = 2, AnchorFlag = 4, MirrorFlag = 8, StandFlag = 16, RestFlag = 32;

    // After the look (or where it would be), since 0.15.3: one byte saying what follows, then where its owner stood
    // when it came to rest (12 bytes), then the fingerprint, slot and length of its exact look (11 bytes). An older
    // reader stops before it; it reads the place it rests as no place, as the anchor flag is not set.
    private const byte RestOwnerPart = 1, ExactLookPart = 2;
    private const int TailMost = 1 + 12 + 11;

    /// <summary> The look boxes there are per pair and side: one for each companion that can be out. </summary>
    public const int LookSlots = MaxCompanions;

    // What it does when petted, in two flags older readers pass over: neither says nothing (a lean, as before they were),
    // the first alone no reaction, both the lean with an emote now and then.
    private const byte NoReactFlag = 64, EmoteReactFlag = 128;

    /// <summary> The stamp for a moment: minutes since 1970, rounded down to an even minute, so it changes every two minutes. </summary>
    public static uint Stamp(long unixMs) => (uint)(Math.Max(unixMs, 0) / 60_000 / 2 * 2);

    /// <summary> True when a stamp is near enough to the time here to be believed. </summary>
    public static bool Fresh(uint stamp, long nowUnixMs)
    {
        var now = (long)(Math.Max(nowUnixMs, 0) / 60_000);
        return stamp <= now + 3 && now - stamp <= FreshMinutes;
    }

    /// <summary> The companions as text; empty for none. At most <see cref="MaxCompanions"/>; the rest are left out. </summary>
    public static string Encode(IReadOnlyList<SharedCompanion> companions, long unixMs)
    {
        if (companions.Count == 0)
            return string.Empty;

        var count = Math.Min(companions.Count, MaxCompanions);
        var buffer = new byte[HeaderBytes + count * (2 + 1 + 64 + FixedBytes + GameLook.Bytes + TailMost)];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(1), Stamp(unixMs));
        buffer[5] = (byte)count;
        var at = HeaderBytes;
        for (var i = 0; i < count; i++)
        {
            var companion = companions[i];
            var name = Encoding.ASCII.GetBytes(CompanionNames.Tidy(companion.Name));
            var nameLength = Math.Min(name.Length, 32);
            var record = buffer.AsSpan(at + 2);
            record[0] = (byte)nameLength;
            name.AsSpan(0, nameLength).CopyTo(record[1..]);
            var r = 1 + nameLength;
            var look = companion.Look;
            var rest = !companion.Anchored && companion.Rest && Finite(companion.RestAt) && Finite(companion.RestOwnerAt) && float.IsFinite(companion.RestFacing);
            record[r++] = (byte)((companion.CopyOfOwner ? CopyFlag : 0) | (look != null ? LookFlag : 0) | (companion.Anchored ? AnchorFlag : 0)
                                 | (companion.Mirrors ? MirrorFlag : 0) | (companion.StandsIn ? StandFlag : 0) | (rest ? RestFlag : 0)
                                 | (companion.Reacts == CompanionReaction.Off ? NoReactFlag : companion.Reacts == CompanionReaction.LeanAndEmote ? NoReactFlag | EmoteReactFlag : 0));
            record[r++] = (byte)companion.Mode;
            record[r++] = companion.Spot;

            // Where it stays, or where it came to rest while following, to the centimetre, so a companion still
            // settling does not say something new every frame.
            var (place, facing) = companion.Anchored ? (companion.At, companion.Facing) : rest ? (companion.RestAt, companion.RestFacing) : (Vector3.Zero, 0f);
            BinaryPrimitives.WriteSingleLittleEndian(record[r..], Round(place.X, 100f));
            BinaryPrimitives.WriteSingleLittleEndian(record[(r + 4)..], Round(place.Y, 100f));
            BinaryPrimitives.WriteSingleLittleEndian(record[(r + 8)..], Round(place.Z, 100f));
            BinaryPrimitives.WriteSingleLittleEndian(record[(r + 12)..], companion.Anchored || rest ? Round(facing, 50f) : 0f);
            r += 16;
            BinaryPrimitives.WriteUInt32LittleEndian(record[r..], companion.Emote);
            BinaryPrimitives.WriteUInt32LittleEndian(record[(r + 4)..], companion.Loop);
            BinaryPrimitives.WriteUInt32LittleEndian(record[(r + 8)..], companion.Once);
            record[r + 12] = companion.OnceSerial;
            r += 13;
            if (look != null)
            {
                look.Write(record[r..]);
                r += GameLook.Bytes;
            }

            // The tail, only when there is something in it, so a box says no more than before when it needs no more.
            var exact = companion.LookHash != 0 && companion.LookSlot < LookSlots;
            if (rest || exact)
            {
                record[r++] = (byte)((rest ? RestOwnerPart : 0) | (exact ? ExactLookPart : 0));
                if (rest)
                {
                    BinaryPrimitives.WriteSingleLittleEndian(record[r..], Round(companion.RestOwnerAt.X, 100f));
                    BinaryPrimitives.WriteSingleLittleEndian(record[(r + 4)..], Round(companion.RestOwnerAt.Y, 100f));
                    BinaryPrimitives.WriteSingleLittleEndian(record[(r + 8)..], Round(companion.RestOwnerAt.Z, 100f));
                    r += 12;
                }

                if (exact)
                {
                    BinaryPrimitives.WriteUInt64LittleEndian(record[r..], companion.LookHash);
                    record[r + 8] = companion.LookSlot;
                    BinaryPrimitives.WriteUInt16LittleEndian(record[(r + 9)..], companion.LookLength);
                    r += 11;
                }
            }

            BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(at), (ushort)r);
            at += 2 + r;
        }

        return Prefix + Convert.ToBase64String(buffer, 0, at);
    }

    private static float Round(float value, float per) => float.IsFinite(value) ? MathF.Round(value * per) / per : 0f;

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z) && v.Length() <= 100_000f;

    /// <summary>
    /// Reads a pair's companion box. Empty text is "none out". Whatever it holds is checked as it is read: a name that
    /// is no name, a second companion of the same name, a place that is no number or a body the game does not have
    /// is left out, the companion or the look, and the rest is read on.
    /// </summary>
    public static bool TryDecode(string? text, out SharedCompanions read, out string problem)
    {
        read = new SharedCompanions([], 0);
        problem = string.Empty;
        text = (text ?? string.Empty).Trim();
        if (text.Length == 0)
            return true;

        if (!text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            problem = text.StartsWith("ENTC", StringComparison.Ordinal) ? "it comes from a newer version of Entwine" : "it is not about companions";
            return false;
        }

        if (text.Length > MaxText)
        {
            problem = "it is too long";
            return false;
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(text[Prefix.Length..]);
        }
        catch (FormatException)
        {
            problem = "it is damaged";
            return false;
        }

        if (bytes.Length < HeaderBytes)
        {
            problem = "it is cut short";
            return false;
        }

        var stamp = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(1));
        int count = bytes[5];
        var list = new List<SharedCompanion>();
        var at = HeaderBytes;
        for (var i = 0; i < count && at + 2 <= bytes.Length; i++)
        {
            var length = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(at));
            at += 2;
            if (length > MostRecordBytes || at + length > bytes.Length)
                break;

            var record = bytes.AsSpan(at, length);
            at += length;
            if (list.Count >= MaxCompanions || ReadOne(record) is not { } companion || list.Exists(other => CompanionNames.Same(other.Name, companion.Name)))
                continue;

            list.Add(companion);
        }

        read = new SharedCompanions(list, stamp);
        return true;
    }

    private static SharedCompanion? ReadOne(ReadOnlySpan<byte> record)
    {
        if (record.Length < 1)
            return null;

        int nameLength = record[0];
        if (nameLength is 0 or > 32 || record.Length < 1 + nameLength + FixedBytes)
            return null;

        var name = Encoding.ASCII.GetString(record.Slice(1, nameLength));
        if (!CompanionNames.IsValid(name))
            return null;

        var r = 1 + nameLength;
        var flags = record[r++];
        var mode = record[r++] is var m && Enum.IsDefined((SharedMode)m) ? (SharedMode)m : SharedMode.Following;
        var spot = (byte)(record[r++] % FollowSpots.Count);
        var at = new Vector3(BinaryPrimitives.ReadSingleLittleEndian(record[r..]), BinaryPrimitives.ReadSingleLittleEndian(record[(r + 4)..]), BinaryPrimitives.ReadSingleLittleEndian(record[(r + 8)..]));
        var facing = BinaryPrimitives.ReadSingleLittleEndian(record[(r + 12)..]);
        r += 16;
        var anchored = (flags & AnchorFlag) != 0;
        var rest = !anchored && (flags & RestFlag) != 0;
        if (!float.IsFinite(at.X) || !float.IsFinite(at.Y) || !float.IsFinite(at.Z) || !float.IsFinite(facing) || at.Length() > 100_000f)
        {
            anchored = rest = false;
            (at, facing) = (Vector3.Zero, 0f);
        }

        var emote = BinaryPrimitives.ReadUInt32LittleEndian(record[r..]);
        var loop = BinaryPrimitives.ReadUInt32LittleEndian(record[(r + 4)..]);
        var once = BinaryPrimitives.ReadUInt32LittleEndian(record[(r + 8)..]);
        var serial = record[r + 12];
        r += 13;

        GameLook? look = null;
        if ((flags & LookFlag) != 0 && record.Length >= r + GameLook.Bytes)
        {
            look = GameLook.Read(record[r..]);
            if (!look.Plausible)
                look = null;
        }

        // The tail, from a newer Entwine: where its owner stood when it came to rest, and its exact look.
        if ((flags & LookFlag) != 0)
            r += GameLook.Bytes;
        var restOwner = Vector3.Zero;
        var (lookHash, lookSlot, lookLength) = (0UL, (byte)0, (ushort)0);
        var tail = record.Length > r ? record[r] : (byte)0;
        r++;
        if ((tail & RestOwnerPart) != 0 && record.Length >= r + 12)
        {
            restOwner = new Vector3(BinaryPrimitives.ReadSingleLittleEndian(record[r..]), BinaryPrimitives.ReadSingleLittleEndian(record[(r + 4)..]), BinaryPrimitives.ReadSingleLittleEndian(record[(r + 8)..]));
            r += 12;
        }
        else
        {
            rest = false;
        }

        // A companion rests near its owner; a spot far from where its owner stood, or no number, is no rest.
        if (rest && (!Finite(restOwner) || Vector2.Distance(new Vector2(at.X, at.Z), new Vector2(restOwner.X, restOwner.Z)) > RestNearOwner))
        {
            rest = false;
            restOwner = Vector3.Zero;
        }

        if ((tail & ExactLookPart) != 0 && record.Length >= r + 11)
        {
            (lookHash, lookSlot, lookLength) = (BinaryPrimitives.ReadUInt64LittleEndian(record[r..]), record[r + 8], BinaryPrimitives.ReadUInt16LittleEndian(record[(r + 9)..]));
            if (lookSlot >= LookSlots)
                (lookHash, lookSlot, lookLength) = (0UL, (byte)0, (ushort)0);
        }

        return new SharedCompanion
        {
            Name = name,
            CopyOfOwner = (flags & CopyFlag) != 0,
            Look = look,
            Mode = mode,
            Spot = spot,
            Anchored = anchored,
            At = anchored ? at : Vector3.Zero,
            Facing = anchored ? Steering.Wrap(facing) : 0f,
            Mirrors = (flags & MirrorFlag) != 0,
            StandsIn = (flags & StandFlag) != 0,
            Emote = emote,
            Loop = loop,
            Once = once,
            OnceSerial = serial,
            Rest = rest,
            RestAt = rest ? at : Vector3.Zero,
            RestFacing = rest ? Steering.Wrap(facing) : 0f,
            RestOwnerAt = rest ? restOwner : Vector3.Zero,
            LookHash = lookHash,
            LookSlot = lookSlot,
            LookLength = lookLength,
            Reacts = (flags & (NoReactFlag | EmoteReactFlag)) switch
            {
                NoReactFlag => CompanionReaction.Off,
                NoReactFlag | EmoteReactFlag => CompanionReaction.LeanAndEmote,
                _ => CompanionReaction.Lean,
            },
        };
    }

    /// <summary> How far from where its owner stood a companion's resting spot may be, in metres, to be believed: its spots are 1.4 m out. </summary>
    public const float RestNearOwner = 6f;
}

/// <summary>
/// How a pair's companion takes part in the scene on the user's screen: with its owner's own places and what may be
/// done there (the Touch card they share with the user, adult places only where they allow those), so the user may
/// touch, hold, pet and hug it exactly as they may its owner. It gets its owner's hands, so it can hold hands as
/// its owner can, but no plug and no socket: nothing for adults ever links between the owner's character and their
/// companion on somebody else's screen.
/// </summary>
internal static class MirrorSetup
{
    /// <summary> The setup for a pair's companion, from the code its owner shares with the user; empty when they share none. </summary>
    public static string From(string? ownerCode)
    {
        if (string.IsNullOrWhiteSpace(ownerCode) || !ShareCode.TryDecode(ownerCode, out var setup, out _))
            return string.Empty;

        setup.Plugs = [];
        setup.Sockets = [];
        return ShareCode.EncodeForPairs(setup, setup.Adult);
    }
}

/// <summary>
/// The name a pair's companion goes by on the user's screen. Its own, when nothing here has that name; otherwise one
/// made of its first name and its owner's, so two pairs' "Companion One" never meet, nor one of them and the user's
/// own. Like any companion's name it is shaped like a player's, which Glamourer and Penumbra need.
/// </summary>
internal static class MirrorNames
{
    /// <summary> The name to show it by, or empty when every name it could have is taken. </summary>
    public static string Pick(string original, string ownerName, Func<string, bool> taken)
    {
        if (CompanionNames.IsValid(original) && !taken(original))
            return original;

        var words = original.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var owner = CompanionNames.Tidy(ownerName).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length != 2 || owner.Length == 0)
            return string.Empty;

        foreach (var (first, second) in (ReadOnlySpan<(string, string)>)[(words[0], owner[0]), (words[1], owner[0]), (owner[0], words[0]), (words[0], owner.Length > 1 ? owner[1] : owner[0])])
        {
            var room = CompanionNames.MostLetters - first.Length;
            var cut = second.Length > room ? second[..Math.Max(room, 0)] : second;
            var name = $"{first} {cut}";
            if (cut.Length >= CompanionNames.WordLeast && CompanionNames.IsValid(name) && !CompanionNames.Same(name, original) && !taken(name))
                return name;
        }

        return string.Empty;
    }
}
