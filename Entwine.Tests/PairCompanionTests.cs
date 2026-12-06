using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Tests;

/// <summary>
/// Companions seen by pairs, as far as that goes without the game: what travels about them and how it is read (old
/// and unknown data included), how big it is with the most companions there can be, which of the pairs' companions
/// show and under which names (the switches, the cap, hiding, an owner out of sight or gone quiet), the setup a pair's
/// companion takes part in the scene with (the owner's Touch card and adult rules), a pair's companion following its
/// owner on the other screen, and the companion boxes going between two plugins through a mailbox in memory.
/// </summary>
internal static class PairCompanionTests
{
    private const float Frame = 1f / 60f;
    private const string Aria = "Aria Vale@73";
    private const string Mira = "Mira Sol@42";
    private const string Emi = "Emi Ouroboros@73";

    // A fixed moment, so stamps are what the checks say they are.
    private const long Now = 1_800_000_000_000;

    public static void Run(T t)
    {
        Encoding(t);
        Sizes(t);
        OldAndUnknown(t);
        Freshness(t);
        Names(t);
        Plan(t);
        Cap(t);
        Scene(t);
        Follows(t);
        Stays(t);
        Boxes(t);
    }

    // ---- what travels ----

    private static GameLook Look(byte race = 4, byte clan = 8)
    {
        var look = new GameLook();
        look.Customize[0] = race;
        look.Customize[1] = 1;
        look.Customize[2] = 1;
        look.Customize[3] = 50;
        look.Customize[4] = clan;
        for (var i = 5; i < GameLook.CustomizeBytes; i++)
            look.Customize[i] = (byte)(i * 7);
        for (var i = 0; i < GameLook.GearSlots; i++)
            look.Gear[i] = (ulong)(uint)(6000 + i) | ((ulong)(uint)(i + 1) << 16) | ((ulong)(uint)(10 + i) << 24) | ((ulong)(uint)(20 + i) << 32);
        look.Weapons[0] = 0x1417_0001_0065_0201UL;
        look.Weapons[1] = 0;
        look.Glasses[0] = 12;
        return look;
    }

    private static SharedCompanion Lina(string name = "Lina Faye") => new()
    {
        Name = name,
        CopyOfOwner = true,
        Look = Look(),
        Mode = SharedMode.Staying,
        Spot = 2,
        Anchored = true,
        At = new Vector3(12.35f, -3.5f, 101.25f),
        Facing = 1.2f,
        Mirrors = true,
        StandsIn = true,
        Emote = 52,
        Loop = 97,
        Once = 16,
        OnceSerial = 7,
    };

    private static void Encoding(T t)
    {
        var lina = Lina();
        var tali = new SharedCompanion { Name = "Tali Moon", Mode = SharedMode.Following, Spot = 1 };
        var text = CompanionShare.Encode([lina, tali], Now);
        var read = CompanionShare.TryDecode(text, out var said, out var problem);
        t.Check("pairs' companions, box: what is said comes back as it was", read && problem.Length == 0 && said.Companions.Count == 2);

        var back = said.Companions[0];
        t.Check("pairs' companions, box: name, copy of its owner, following or staying, its spot, does what its owner does, stands in its owner, its emotes",
            back is { Name: "Lina Faye", CopyOfOwner: true, Mode: SharedMode.Staying, Spot: 2, Anchored: true, Mirrors: true, StandsIn: true, Emote: 52, Loop: 97, Once: 16, OnceSerial: 7 });
        t.NearV("pairs' companions, box: where it stays, to the centimetre", back.At, new Vector3(12.35f, -3.5f, 101.25f), 0.006f);
        var settling = CompanionShare.TryDecode(CompanionShare.Encode([lina with { At = new Vector3(12.3449f, -3.5f, 101.25f) }], Now), out var rounded, out _) ? rounded.Companions[0].At : default;
        t.NearV("pairs' companions, box: a place between two centimetres goes to the nearer", settling, new Vector3(12.34f, -3.5f, 101.25f), 0.0006f);
        t.Near("pairs' companions, box: the way it faces there", back.Facing, 1.2f, 0.011f);
        t.Check("pairs' companions, box: its look, by the game's numbers: body, every piece of gear with its dyes, weapons and glasses",
            back.Look != null && back.Look.Same(lina.Look) && back.Look.Gear[3] == lina.Look!.Gear[3] && back.Look.Weapons[0] == lina.Look.Weapons[0] && back.Look.Glasses[0] == 12);
        t.Check("pairs' companions, box: one following says nothing of where it is, and has no look yet",
            said.Companions[1] is { Name: "Tali Moon", Mode: SharedMode.Following, Spot: 1, Anchored: false, Look: null } other && other.At == Vector3.Zero);
        t.Check("pairs' companions, box: said the same twice it reads the same", back.SameAs(CompanionShare.TryDecode(CompanionShare.Encode([lina], Now), out var again, out _) ? again.Companions[0] : null));
        t.Check("pairs' companions, box: nothing out is no text at all, and reads as nothing out",
            CompanionShare.Encode([], Now) == string.Empty && CompanionShare.TryDecode(string.Empty, out var none, out _) && none.Companions.Count == 0);
        t.Check("pairs' companions, box: a companion still settling says nothing new: a millimetre further is the same text",
            CompanionShare.Encode([lina], Now) == CompanionShare.Encode([lina with { At = lina.At + new Vector3(0.001f, 0f, 0f) }], Now));
        t.Check("pairs' companions, box: a pose picked, a new emote, another place to stay: each is something new",
            CompanionShare.Encode([lina], Now) != CompanionShare.Encode([lina with { Loop = 98 }], Now)
            && CompanionShare.Encode([lina], Now) != CompanionShare.Encode([lina with { OnceSerial = 8 }], Now)
            && CompanionShare.Encode([lina], Now) != CompanionShare.Encode([lina with { At = lina.At + Vector3.UnitX }], Now));
        t.Check("pairs' companions, box: while any is out, it is said anew every two minutes, and not more often",
            CompanionShare.Encode([lina], Now) == CompanionShare.Encode([lina], Now + 1_000) && CompanionShare.Encode([lina], Now) != CompanionShare.Encode([lina], Now + 120_000));
    }

    private static void Sizes(T t)
    {
        // The most there can be: four out, each with the longest name a companion can have and a look.
        var names = new[] { "Wilhelmina Featherton", "Bartholomew Stirlings", "Seraphina Brookfields", "Maximilianna Stoneway" };
        var four = names.Select(name => Lina(name)).ToList();
        t.Check("pairs' companions, sizes: the four longest names are names of twenty letters", names.All(CompanionNames.IsValid) && names.All(name => name.Replace(" ", string.Empty).Length == CompanionNames.MostLetters));
        var text = CompanionShare.Encode(four, Now);
        var secret = RandomNumberGenerator.GetBytes(32);
        var address = PairCrypto.CompanionAddress(secret, Aria);
        var sealedBox = PairCrypto.Seal(secret, Aria, address, new BoxContent(Now, Aria, text));
        t.Check($"pairs' companions, sizes: four out with the longest names: {text.Length} characters of text, {sealedBox.Length} bytes in the box, of the 4096 a box may hold",
            text.Length < 1100 && sealedBox.Length < 1300 && sealedBox.Length <= 4096);
        var one = PairCrypto.Seal(secret, Aria, address, new BoxContent(Now, Aria, CompanionShare.Encode([Lina()], Now)));
        t.Check($"pairs' companions, sizes: one out: {one.Length} bytes in the box", one.Length < 450);

        // Five asked for: four go, as many as can be out at once.
        var five = CompanionShare.Encode([.. four, Lina("Extra Name")], Now);
        t.Check("pairs' companions, sizes: never more than four in a box", CompanionShare.TryDecode(five, out var read, out _) && read.Companions.Count == CompanionConfig.MaxOut && five.Length == text.Length);

        // The box opens with the pair's secret at the companions' address, and at no other.
        t.Check("pairs' companions, sizes: the companion box is apart from the setup box and the live box, and opens only where it was written",
            address != PairCrypto.BoxAddress(secret, Aria) && address != PairCrypto.LiveAddress(secret, Aria) && address != PairCrypto.CompanionAddress(secret, Mira)
            && PairCrypto.TryOpen(secret, Aria, address, sealedBox, out var opened) && opened.Setup == text
            && !PairCrypto.TryOpen(secret, Aria, PairCrypto.BoxAddress(secret, Aria), sealedBox, out _));
    }

    private static void OldAndUnknown(T t)
    {
        var text = CompanionShare.Encode([Lina(), new SharedCompanion { Name = "Tali Moon" }], Now);
        var bytes = Convert.FromBase64String(text[CompanionShare.Prefix.Length..]);

        // A newer plugin adds a field at the end of a companion's part, and more after the last one.
        var first = BitConverter.ToUInt16(bytes, 6);
        var grown = new List<byte>(bytes[..6]);
        grown.AddRange(BitConverter.GetBytes((ushort)(first + 5)));
        grown.AddRange(bytes.AsSpan(8, first).ToArray());
        grown.AddRange(new byte[] { 9, 9, 9, 9, 9 });
        grown.AddRange(bytes.AsSpan(8 + first).ToArray());
        grown.AddRange(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        var newer = CompanionShare.Prefix + Convert.ToBase64String(grown.ToArray());
        t.Check("pairs' companions, old and new: what a newer Entwine adds is skipped, and the rest read as it was",
            CompanionShare.TryDecode(newer, out var read, out _) && read.Companions.Count == 2 && read.Companions[0].SameAs(Lina()) && read.Companions[1].Name == "Tali Moon");

        t.Check("pairs' companions, old and new: a box from an Entwine that changed it in a way this one cannot read is not shown, and says why",
            !CompanionShare.TryDecode("ENTC2:" + text[CompanionShare.Prefix.Length..], out var refused, out var why) && refused.Companions.Count == 0 && why.Contains("newer"));
        t.Check("pairs' companions, old and new: a setup code, junk and something cut short are no companions",
            !CompanionShare.TryDecode("ENT1:abc", out _, out _) && !CompanionShare.TryDecode(CompanionShare.Prefix + "!!!", out _, out _) && !CompanionShare.TryDecode(CompanionShare.Prefix + "AAA=", out _, out _));
        t.Check("pairs' companions, old and new: far too long is refused", !CompanionShare.TryDecode(CompanionShare.Prefix + new string('A', CompanionShare.MaxText), out _, out _));

        // One that says more companions than it holds, or a part longer than what is left: what is there is read.
        var claims = (byte[])bytes.Clone();
        claims[5] = 200;
        t.Check("pairs' companions, old and new: a box that says it holds more than it does gives the ones it holds",
            CompanionShare.TryDecode(CompanionShare.Prefix + Convert.ToBase64String(claims), out var two, out _) && two.Companions.Count == 2);
        var cut = bytes[..(bytes.Length - 10)];
        t.Check("pairs' companions, old and new: one cut short is left out, the one before it is not",
            CompanionShare.TryDecode(CompanionShare.Prefix + Convert.ToBase64String(cut), out var shortened, out _) && shortened.Companions.Count == 1 && shortened.Companions[0].Name == "Lina Faye");

        // What is wrong in one is left out of that one. The place is made no number by hand: the writer never writes one.
        var odd = Convert.FromBase64String(CompanionShare.Encode(
        [
            Lina("Tali Moon") with { Look = null },
            Lina("x") with { Name = "x" },
            Lina() with { Look = Look(race: 9) },
            Lina("lina faye"),
        ], Now)[CompanionShare.Prefix.Length..]);
        BitConverter.GetBytes(float.NaN).CopyTo(odd, 6 + 2 + 1 + "Tali Moon".Length + 3);
        t.Check("pairs' companions, old and new: a name that is no name is left out; a body the game does not have is no look; a place that is no number is no place; a name twice is once",
            CompanionShare.TryDecode(CompanionShare.Prefix + Convert.ToBase64String(odd), out var tidy, out _) && tidy.Companions.Count == 2
            && tidy.Companions[0] is { Name: "Tali Moon", Anchored: false } nan && nan.At == Vector3.Zero && tidy.Companions[1] is { Name: "Lina Faye", Look: null });
        t.Check("pairs' companions, old and new: a clan that is not the race's is no body either", !Look(race: 4, clan: 3).Plausible && Look(race: 4, clan: 7).Plausible && Look(race: 8, clan: 16).Plausible);
    }

    private static void Freshness(T t)
    {
        var stamp = CompanionShare.Stamp(Now);
        t.Check("pairs' companions, freshness: said now, or five minutes ago, it is believed", CompanionShare.Fresh(stamp, Now) && CompanionShare.Fresh(stamp, Now + 5 * 60_000));
        t.Check("pairs' companions, freshness: not said again for eight minutes (the owner's plugin stopped without a word), it is not",
            !CompanionShare.Fresh(stamp, Now + 8 * 60_000));
        t.Check("pairs' companions, freshness: a clock a little ahead is fine; one far ahead is not", CompanionShare.Fresh(stamp, Now - 2 * 60_000) && !CompanionShare.Fresh(stamp, Now - 10 * 60_000));
    }

    // ---- which show, and under which names ----

    private static void Names(T t)
    {
        var none = new Func<string, bool>(_ => false);
        t.Check("pairs' companions, names: its own name when nothing here has it", MirrorNames.Pick("Lina Faye", "Emi Ouroboros", none) == "Lina Faye");
        var own = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Companion One" };
        t.Check("pairs' companions, names: taken here, its first name and its owner's",
            MirrorNames.Pick("Companion One", "Emi Ouroboros", own.Contains) == "Companion Emi");
        own.Add("Companion Emi");
        t.Check("pairs' companions, names: that taken too, another made the same way", MirrorNames.Pick("Companion One", "Emi Ouroboros", own.Contains) is { Length: > 0 } other && other != "Companion Emi" && CompanionNames.IsValid(other));
        t.Check("pairs' companions, names: an owner's long name is cut to fit twenty letters",
            MirrorNames.Pick("Companion One", "Bartholomewxyz Stone", name => name == "Companion One") is { } cut && CompanionNames.IsValid(cut) && cut.StartsWith("Companion Bartho", StringComparison.Ordinal));
        t.Check("pairs' companions, names: with every name taken, none", MirrorNames.Pick("Lina Faye", "Emi Ouroboros", _ => true) == string.Empty);
    }

    private static OwnerInSight Owner(string identity, float distance, string companions, bool synced = false, string? setup = null, int index = 12)
        => new(identity, identity[..identity.IndexOf('@')], index, (ulong)(1000 + index), distance, synced, companions, setup);

    private static MirrorPlan Decide(IReadOnlyList<OwnerInSight> owners, bool show = true, int most = 2, HashSet<string>? hidden = null, HashSet<string>? taken = null,
        IReadOnlyDictionary<string, string>? named = null, long now = Now)
        => MirrorPlan.Decide(owners, show, most, hidden ?? new HashSet<string>(), name => taken?.Contains(name) == true,
            named ?? new Dictionary<string, string>(), now, code => string.IsNullOrEmpty(code) ? string.Empty : "scene:" + code);

    private static void Plan(T t)
    {
        var emi = Owner(Emi, 3f, CompanionShare.Encode([Lina(), new SharedCompanion { Name = "Tali Moon" }], Now), synced: true, setup: "ENT1:emi");
        var plan = Decide([emi]);
        t.Check("pairs' companions, plan: a pair in sight with two out: both show", plan.Wishes.Count == 2 && plan.Rows.All(row => row.Status == MirrorStatus.Shown));
        var lina = plan.Wishes[0];
        t.Check("pairs' companions, plan: each with what it takes: its owner's character, its state, its name",
            lina is { Owner: Emi, OwnerName: "Emi Ouroboros", Original: "Lina Faye", Shown: "Lina Faye", OwnerIndex: 12, OwnerId: 1012 } && lina.State.SameAs(Lina()));
        t.Check("pairs' companions, plan: a copy of its owner, whom a sync plugin syncs the user with, wears what that sync plugin gives its owner; one that is not a copy does not",
            lina.Modded && !plan.Wishes[1].Modded && !Decide([emi with { Synced = false }]).Wishes[0].Modded);
        t.Check("pairs' companions, plan: each takes part with the setup its owner shares", lina.Scene == "scene:ENT1:emi" && Decide([emi with { Setup = null }]).Wishes[0].Scene == string.Empty);

        // The switch.
        var off = Decide([emi], show: false);
        t.Check("pairs' companions, plan: pairs' companions switched off: none shows, and each says why",
            off.Wishes.Count == 0 && off.Rows.Count == 2 && off.Rows.All(row => row.Status == MirrorStatus.NotShown && row.Why.Contains("switched off")));

        // Out of sight: not among those in sight, so nothing at all.
        t.Check("pairs' companions, plan: its owner out of sight: none of theirs is there", Decide([]).Wishes.Count == 0 && Decide([]).Rows.Count == 0);
        t.Check("pairs' companions, plan: its owner dismissed it: gone from the plan",
            Decide([emi with { Companions = CompanionShare.Encode([new SharedCompanion { Name = "Tali Moon" }], Now) }]).Wishes.Select(w => w.Original).SequenceEqual(["Tali Moon"]));
        t.Check("pairs' companions, plan: dismissed the last one: nothing", Decide([emi with { Companions = string.Empty }]).Rows.Count == 0);

        // Hidden.
        var hidden = new HashSet<string> { MirrorPlan.KeyOf(Emi, "Lina Faye") };
        var hid = Decide([emi], hidden: hidden);
        t.Check("pairs' companions, plan: one the user hid stays hidden, the other shows",
            hid.Wishes.Count == 1 && hid.Wishes[0].Original == "Tali Moon" && hid.Rows.Single(row => row.Original == "Lina Faye").Status == MirrorStatus.Hidden);

        // Gone quiet: the owner's plugin stopped without a word.
        var quiet = Decide([emi], now: Now + 9 * 60_000);
        t.Check("pairs' companions, plan: a box not said again for a while shows nothing, and says why",
            quiet.Wishes.Count == 0 && quiet.Rows.All(row => row.Status == MirrorStatus.NotShown && row.Why.Contains("for a while")));

        // Something that cannot be read.
        var odd = Decide([emi with { Companions = "ENTC9:xyz" }]);
        t.Check("pairs' companions, plan: what cannot be read shows nothing, and is noted for the log", odd.Wishes.Count == 0 && odd.Unreadable.Count == 1 && odd.Unreadable[0].Problem.Contains("newer"));
        t.Check("pairs' companions, plan: and what each owner says is there for the log", plan.Heard.Count == 1 && plan.Heard[0].Fresh && plan.Heard[0].Said.Companions.Count == 2);

        // Names: two pairs with a "Companion One" each, and the user with one of their own.
        var one = new SharedCompanion { Name = "Companion One" };
        var two = Decide([Owner(Emi, 2f, CompanionShare.Encode([one], Now)), Owner(Mira, 4f, CompanionShare.Encode([one], Now), index: 14)],
            taken: new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Companion One" });
        t.Check("pairs' companions, plan: the user's own companion has the name: both pairs' go by names of their own, made with their owner's name",
            two.Wishes.Count == 2 && two.Wishes[0].Shown == "Companion Emi" && two.Wishes[1].Shown == "Companion Mira" && two.Wishes.All(w => w.Original == "Companion One"));
        var unclaimed = Decide([Owner(Emi, 2f, CompanionShare.Encode([one], Now)), Owner(Mira, 4f, CompanionShare.Encode([one], Now), index: 14)]);
        t.Check("pairs' companions, plan: nothing here has the name: the nearer owner's keeps it, the other's gets one of its own",
            unclaimed.Wishes[0].Shown == "Companion One" && unclaimed.Wishes[1].Shown == "Companion Mira");

        // The name one got is kept, even when the one who would have it otherwise comes nearer.
        var named = new Dictionary<string, string> { [MirrorPlan.KeyOf(Mira, "Companion One")] = "Companion One", [MirrorPlan.KeyOf(Emi, "Companion One")] = "Companion Emi" };
        var kept = Decide([Owner(Emi, 1f, CompanionShare.Encode([one], Now)), Owner(Mira, 6f, CompanionShare.Encode([one], Now), index: 14)], named: named);
        t.Check("pairs' companions, plan: one shown keeps the name it got",
            kept.Wishes.Single(w => w.Owner == Mira).Shown == "Companion One" && kept.Wishes.Single(w => w.Owner == Emi).Shown == "Companion Emi");

        // A zone change takes it away; once its owner is in sight again and it is still out, the plan has it again, as it was.
        var after = Decide([emi], named: plan.Wishes.ToDictionary(w => w.Key, w => w.Shown));
        t.Check("pairs' companions, plan: after a zone change, with its owner in sight again and it still out, it is wanted again under the same name",
            after.Wishes.Count == 2 && after.Wishes.Select(w => (w.Key, w.Shown)).SequenceEqual(plan.Wishes.Select(w => (w.Key, w.Shown))));
    }

    private static void Cap(T t)
    {
        var near = Owner(Emi, 2f, CompanionShare.Encode([Lina(), new SharedCompanion { Name = "Tali Moon" }], Now));
        var far = Owner(Mira, 9f, CompanionShare.Encode([new SharedCompanion { Name = "Nym Tavi" }], Now), index: 14);
        var plan = Decide([far, near], most: 2);
        t.Check("pairs' companions, cap: at most two at once: the nearest owner's first", plan.Wishes.Select(w => w.Original).SequenceEqual(["Lina Faye", "Tali Moon"]));
        t.Check("pairs' companions, cap: the third says why it does not show",
            plan.Rows.Single(row => row.Original == "Nym Tavi") is { Status: MirrorStatus.NotShown } row && row.Why.Contains("at most 2"));
        t.Check("pairs' companions, cap: three allowed: all three", Decide([far, near], most: 3).Wishes.Count == 3);
        t.Check("pairs' companions, cap: one allowed: one", Decide([far, near], most: 1).Wishes.Count == 1);
        t.Check("pairs' companions, cap: never fewer than one nor more than four, whatever the setting says",
            Decide([far, near], most: 0).Wishes.Count == 1 && MirrorPlan.MostAllowed == 4);

        var hidden = new HashSet<string> { MirrorPlan.KeyOf(Emi, "Lina Faye") };
        t.Check("pairs' companions, cap: a hidden one leaves its room to the next", Decide([far, near], most: 2, hidden: hidden).Wishes.Select(w => w.Original).SequenceEqual(["Tali Moon", "Nym Tavi"]));
    }

    // ---- the scene: the owner's Touch card and adult rules ----

    private static void Scene(T t)
    {
        var owner = CharacterSetup.CreateOpen("Emi Ouroboros");
        owner.Sanitize();
        foreach (var plug in owner.Plugs!)
            plug.Enabled = true;
        owner.Hugs = true;
        owner.Holding = false;
        owner.SlapMost = 0.3f;
        owner.Give = 0.4f;
        owner.Watched = false;
        PartTemplates.Set(owner, PartTemplates.Head, false);
        var shared = ShareCode.EncodeForPairs(owner, adult: true);
        var adultSpots = ShareCode.TryDecode(shared, out var sent, out _) ? sent.Spots!.Count(spot => PartTemplates.IsAdult(spot.Template)) : 0;
        var mirrored = MirrorSetup.From(shared);
        t.Check("pairs' companions, scene: it takes part with a setup made from its owner's", ShareCode.TryDecode(mirrored, out var setup, out _));
        t.Check("pairs' companions, scene: no plug and no socket, so nothing for adults ever links between the owner and their companion on somebody else's screen",
            setup.Plugs!.Count == 0 && setup.Sockets!.Count == 0 && (sent.Plugs!.Count + sent.Sockets!.Count) > 0);
        t.Check("pairs' companions, scene: its owner's hands, so it holds hands as they do", setup.Hands!.Count == sent.Hands!.Count && setup.Hands.Count > 0);
        t.Check("pairs' companions, scene: exactly its owner's places, the head they switched off left off",
            setup.Spots!.Select(spot => spot.Template).SequenceEqual(sent.Spots!.Select(spot => spot.Template)) && !PartTemplates.IsOn(setup, PartTemplates.Head) && PartTemplates.IsOn(setup, PartTemplates.Waist));
        t.Check("pairs' companions, scene: and its owner's Touch card: hugs, holding hands, how hard a slap may be, how soft the body is, who may watch",
            setup is { Hugs: true, Holding: false, Watched: false, Adult: true } && MathF.Abs(setup.SlapMost - 0.3f) < 1e-4f && MathF.Abs(setup.Give - 0.4f) < 1e-4f);
        t.Check($"pairs' companions, scene: an owner who allows adult places keeps them on their companion ({adultSpots})",
            adultSpots > 0 && setup.Spots!.Count(spot => PartTemplates.IsAdult(spot.Template)) == adultSpots);

        // Adult content off on the owner's side: nothing adult comes, so their companion has none either. Off on the
        // user's side, the engine does no adult part anyway, as for the owner themselves.
        var noAdult = MirrorSetup.From(ShareCode.EncodeForPairs(owner, adult: false));
        t.Check("pairs' companions, scene: an owner with adult content off: no adult place on their companion",
            ShareCode.TryDecode(noAdult, out var plain, out _) && plain is { Adult: false } && plain.Spots!.Count > 0 && plain.Spots.All(spot => !PartTemplates.IsAdult(spot.Template)));
        t.Check("pairs' companions, scene: an owner who shares nothing: their companion takes no part", MirrorSetup.From(string.Empty) == string.Empty && MirrorSetup.From(null) == string.Empty && MirrorSetup.From("junk") == string.Empty);
    }

    // ---- moving on the other screen ----

    private static void Follows(T t)
    {
        // The owner walks off, turns, and stops; on the pair's screen their companion follows them by its own spot.
        var steer = new Steering();
        var heading = new Heading();
        var state = new SharedCompanion { Name = "Lina Faye", Mode = SharedMode.Following, Spot = 1 };
        var owner = Vector3.Zero;
        var facing = 0f;
        heading.Update(owner, facing, 0f);
        steer.Place(FollowSpots.Spot(owner, heading.Angle, state.Spot), facing);
        var farthest = 0f;
        for (var frame = 0; frame < 60 * 12; frame++)
        {
            var seconds = frame * Frame;
            if (seconds < 4f)
            {
                owner += new Vector3(0f, 0f, 4.5f * Frame);
            }
            else if (seconds < 8f)
            {
                facing = MathF.PI / 2f;
                owner += new Vector3(4.5f * Frame, 0f, 0f);
            }

            heading.Update(owner, facing, Frame);
            MirrorMotion.Step(steer, heading, state, owner, facing, Frame, held: false);
            var spot = FollowSpots.Spot(owner, heading.Angle, state.Spot);
            var off = spot - steer.Position;
            off.Y = 0f;
            farthest = MathF.Max(farthest, off.Length());
        }

        var last = FollowSpots.Spot(owner, heading.Angle, state.Spot) - steer.Position;
        last.Y = 0f;
        t.Check($"pairs' companions, following: it keeps up with its owner walking and turning (at most {farthest:F2} m from its spot)", farthest < 3.5f && !steer.Teleported);
        t.Check($"pairs' companions, following: once its owner stands, it stands on its spot by them ({last.Length():F2} m off)", last.Length() < 0.2f && steer.Arrived && steer.Gait == Gait.Idle);
        var side = Vector3.Dot(Vector3.Normalize(steer.Position - owner), new Vector3(MathF.Cos(heading.Angle), 0f, -MathF.Sin(heading.Angle)));
        t.Check("pairs' companions, following: on the side its spot is on, as on its owner's screen", side > 0f);

        // Sitting where it is: it stays put, whatever its owner does.
        var sitting = steer.Position;
        for (var frame = 0; frame < 120; frame++)
        {
            owner += new Vector3(0f, 0f, 4.5f * Frame);
            heading.Update(owner, facing, Frame);
            MirrorMotion.Step(steer, heading, state with { Anchored = true, At = sitting }, owner, facing, Frame, held: true);
        }

        t.Check("pairs' companions, following: sitting or lying, it stays put", Vector3.Distance(steer.Position, sitting) < 0.01f);

        // Its owner jumps far away (a teleport here): it is put on its spot.
        owner += new Vector3(80f, 0f, 0f);
        heading.Update(owner, facing, Frame);
        MirrorMotion.Step(steer, heading, state, owner, facing, Frame, held: false);
        t.Check("pairs' companions, following: far behind, it is put on its spot at once", steer.Teleported && Vector3.Distance(steer.Position, FollowSpots.Spot(owner, heading.Angle, state.Spot)) < 0.01f);
    }

    private static void Stays(T t)
    {
        // Told to stay on its owner's screen, a few metres from where it is here: it walks there, stands, faces as there.
        var steer = new Steering();
        var heading = new Heading();
        var owner = new Vector3(0f, 0f, 0f);
        heading.Update(owner, 0f, 0f);
        steer.Place(new Vector3(1f, 0f, -1f), 0f);
        var state = new SharedCompanion { Name = "Lina Faye", Mode = SharedMode.Staying, Anchored = true, At = new Vector3(5f, 0f, 3f), Facing = 2.5f };
        steer.Rouse();
        for (var frame = 0; frame < 60 * 6; frame++)
        {
            heading.Update(owner, 0f, Frame);
            MirrorMotion.Step(steer, heading, state, owner, 0f, Frame, held: false);
        }

        t.Check($"pairs' companions, staying: it goes to where it stays on its owner's screen ({Vector3.Distance(steer.Position, state.At):F2} m off)", Vector3.Distance(steer.Position, state.At) < 0.2f && steer.Gait == Gait.Idle);
        t.Near("pairs' companions, staying: and faces the way it faces there", Steering.Wrap(steer.Facing - state.Facing), 0f, 0.02f);

        // Its owner walks off: it stays.
        var stood = steer.Position;
        for (var frame = 0; frame < 60 * 3; frame++)
        {
            owner += new Vector3(0f, 0f, 4.5f * Frame);
            heading.Update(owner, 0f, Frame);
            MirrorMotion.Step(steer, heading, state, owner, 0f, Frame, held: false);
        }

        t.Check("pairs' companions, staying: its owner walking off, it stays where it is", Vector3.Distance(steer.Position, stood) < 0.05f);

        // Called: it follows again.
        var called = state with { Mode = SharedMode.Coming, Anchored = false, At = Vector3.Zero };
        steer.Rouse();
        for (var frame = 0; frame < 60 * 8; frame++)
        {
            heading.Update(owner, 0f, Frame);
            MirrorMotion.Step(steer, heading, called, owner, 0f, Frame, held: false);
        }

        t.Check("pairs' companions, staying: called, it comes to its owner", Vector3.Distance(steer.Position, FollowSpots.Spot(owner, heading.Angle, called.Spot)) < 0.3f);
    }

    // ---- the boxes between two plugins ----

    private static PairLink Link(string identity, byte[] secret) => new() { Identity = identity, Name = identity.Split('@')[0], World = "World", Secret = Convert.ToBase64String(secret) };

    private static void Boxes(T t)
    {
        var (settle, settleMost, away, gap, hold, retry, every) = (PairSync.SettleFor, PairSync.SettleAtMost, PairSync.AwaySettleFor, PairSync.AwayGap, PairSync.HoldFor, PairSync.FetchRetryAfter, PairSync.FetchEvery);
        PairSync.SettleFor = PairSync.AwaySettleFor = PairSync.AwayGap = PairSync.HoldFor = PairSync.FetchRetryAfter = TimeSpan.Zero;
        PairSync.FetchEvery = TimeSpan.FromSeconds(20);
        try
        {
            var box = new MemoryMailbox();
            var secret = RandomNumberGenerator.GetBytes(32);
            var clock = 1_000_000L;
            long Read() => clock;
            PairSync Make() => new(box, Read, Read, PairCrypto.CompanionAddress) { SightOnly = true, SkipEmpty = true };
            var aria = Make();
            var mira = Make();
            var toMira = Link(Mira, secret);
            var toAria = Link(Aria, secret);
            var (deviceA, deviceM) = (RandomNumberGenerator.GetBytes(32), RandomNumberGenerator.GetBytes(32));

            void Round(string ariaSays, bool together, bool miraShows = true)
            {
                aria.Update(Aria, ariaSays, [toMira], deviceA, together ? [Mira] : [], together ? [Mira] : []);
                mira.Update(Mira, string.Empty, [toAria], deviceM, together && miraShows ? [Aria] : [], together ? [Aria] : []);
                aria.StepAsync(CancellationToken.None).Wait();
                mira.StepAsync(CancellationToken.None).Wait();
            }

            // Nobody has anything out: not a single write, together or apart.
            Round(string.Empty, together: false);
            Round(string.Empty, together: true);
            t.Check("pairs' companions, boxes: with nothing out, nothing is ever written", box.Puts == 0);

            // Out, but apart: still nothing written; whoever comes into sight gets it at once.
            var out1 = CompanionShare.Encode([Lina()], Now);
            Round(out1, together: false);
            t.Check("pairs' companions, boxes: out, with the pair out of sight: nothing is written", box.Puts == 0);
            Round(out1, together: true);
            t.Check("pairs' companions, boxes: in sight: it is written, into the companion box, and the pair reads it",
                box.Puts == 1 && box.Peek(MailKind.Box, PairCrypto.CompanionAddress(secret, Aria)) != null && box.Peek(MailKind.Box, PairCrypto.BoxAddress(secret, Aria)) == null
                && mira.ReceivedOf(Aria) == out1);

            // A setup box reader (any older plugin) sees no companion box: it never looks at that address.
            var old = new PairSync(box, Read, Read);
            old.Update(Mira, "ENT1:mira", [toAria], RandomNumberGenerator.GetBytes(32), [Aria]);
            old.StepAsync(CancellationToken.None).Wait();
            t.Check("pairs' companions, boxes: an older plugin, which reads only setup boxes, finds nothing of it", old.ReceivedOf(Aria) == null);

            // Quiet: nothing more.
            var puts = box.Puts;
            for (var i = 0; i < 10; i++)
                Round(out1, together: true);
            t.Check("pairs' companions, boxes: nothing changes, nothing is written", box.Puts == puts);

            // Dismissed: "none" is written once, and the pair reads it.
            clock += 25_000;
            Round(string.Empty, together: true);
            t.Check("pairs' companions, boxes: dismissed: \"none\" is written once, and the pair has nothing", box.Puts == puts + 1 && mira.ReceivedOf(Aria) == string.Empty);
            Round(string.Empty, together: true);
            t.Check("pairs' companions, boxes: and nothing after", box.Puts == puts + 1);

            // The pair with pairs' companions off does not look: what is written now does not reach them.
            clock += 25_000;
            Round(out1, together: true, miraShows: false);
            t.Check("pairs' companions, boxes: a pair with pairs' companions switched off does not look into the box", mira.ReceivedOf(Aria) == string.Empty);
            clock += 25_000;
            Round(out1, together: true);
            t.Check("pairs' companions, boxes: switched on again, they look, and have it", mira.ReceivedOf(Aria) == out1);

            // Sharing paused for this pair: they are told "none".
            toMira.Share = false;
            clock += 25_000;
            Round(out1, together: true);
            t.Check("pairs' companions, boxes: a pair the user shares nothing with is told none is out", mira.ReceivedOf(Aria) == string.Empty);
            toMira.Share = true;

            // Removing the pair: the box that said something gets "none" as the last word, at the companion address.
            clock += 25_000;
            Round(out1, together: true);
            aria.Update(Aria, out1, [], deviceA, [], []);
            aria.PublishAsync(CancellationToken.None).Wait();
            t.Check("pairs' companions, boxes: a pair removed gets \"none\" as the last word, in the companion box",
                PairCrypto.TryOpen(secret, Aria, PairCrypto.CompanionAddress(secret, Aria), box.Peek(MailKind.Box, PairCrypto.CompanionAddress(secret, Aria))!, out var last) && last.Setup == string.Empty);
        }
        finally
        {
            (PairSync.SettleFor, PairSync.SettleAtMost, PairSync.AwaySettleFor, PairSync.AwayGap, PairSync.HoldFor, PairSync.FetchRetryAfter, PairSync.FetchEvery) = (settle, settleMost, away, gap, hold, retry, every);
        }
    }
}
