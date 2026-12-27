using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;

namespace Entwine.Tests;

/// <summary> Pairing with everyone near underneath: the marks with a key in them, the secret two of them come to, who is a light pair and for how long, and what of a setup is for somebody one does not know. </summary>
internal static class StrangerTests
{
    private const string Aria = "Aria Vale@73";
    private const string Mira = "Mira Sol@42";
    private const string Nym = "Nym Tavi@73";

    public static void Run(T t)
    {
        Finding(t);
        Crowds(t);
        Marks(t);
        Setups(t);
        Boxes(t);
    }

    /// <summary> One plugin's end of it, on a clock of the test's. </summary>
    private sealed class Side(MemoryMailbox box, string identity, Func<long> clock)
    {
        public readonly byte[] Device = RandomNumberGenerator.GetBytes(32);
        public Strangers Work = new(box, clock);

        public void Look(params string[] near) => Look(true, near);

        public void Look(bool on, params string[] near)
        {
            Work.Update(identity, Device, [.. near.Select(Near)], on);
            Work.StepAsync(CancellationToken.None).Wait();
            Work.Update(identity, Device, [.. near.Select(Near)], on);
        }

        public PairLink? With(string who) => Work.Links.Find(link => link.Identity == who);
    }

    private static NearbyPlayer Near(string who) => new(who, who.Split('@')[0], "Phoenix");

    private static void Finding(T t)
    {
        var now = 1_000_000L;
        var box = new MemoryMailbox();
        var (aria, mira, nym) = (new Side(box, Aria, () => now), new Side(box, Mira, () => now), new Side(box, Nym, () => now));
        void Pass(double seconds) => now += (long)(seconds * 1000);

        aria.Look(Mira, Nym);
        t.Check("everyone: alone with it nobody is a light pair", aria.Work.Links.Count == 0);
        mira.Look(Aria);
        Pass(4);
        aria.Look(Mira, Nym);
        var (there, here) = (aria.With(Mira), mira.With(Aria));
        t.Check("everyone: two who both want it are light pairs, without a word more than their two marks, with the same secret",
            there is { Light: true, Mine: Aria, Name: "Mira Sol", World: "Phoenix" } && here is { Light: true, Mine: Mira } && there.Secret == here.Secret && there.SecretBytes() != null && box.Puts == 2);
        t.Check("everyone: and Nym, who left no mark, is none", aria.With(Nym) == null);

        Pass(4);
        aria.Look(Mira, Nym);
        t.Check("everyone: the secret stays while the keys do", aria.With(Mira)?.Secret == there!.Secret);

        // Out of sight, and back.
        Pass(60);
        mira.Look(Aria);
        aria.Look();
        t.Check("everyone: out of sight for a minute it is kept", aria.With(Mira) != null);
        for (var i = 0; i < 5; i++)
        {
            Pass(30);
            mira.Look(Aria);
            aria.Look();
        }

        t.Check("everyone: out of sight for longer it is over", aria.With(Mira) == null);
        Pass(4);
        aria.Look(Mira);
        t.Check("everyone: near again it is there again, with the same secret", aria.With(Mira)?.Secret == there!.Secret);

        // Entwine began anew: another key, another secret, on both sides.
        mira.Work = new Strangers(box, () => now);
        mira.Look(Aria);
        Pass(4);
        aria.Look(Mira);
        t.Check("everyone: with Entwine begun anew there is a new secret, the same on both sides",
            mira.With(Aria) is { } anew && anew.Secret != there!.Secret && aria.With(Mira)?.Secret == anew.Secret);

        mira.Look(false, Aria);
        t.Check("everyone: switched off, the light pairs are gone at once", mira.Work.Links.Count == 0);
        mira.Work.StepAsync(CancellationToken.None).Wait();
        Pass(4);
        aria.Look(Mira);
        t.Check("everyone: and the other side hears of it with its next look", aria.With(Mira) == null);

        var third = new Side(box, Aria, () => now);
        third.Look(Mira);
        t.Check("everyone: somebody else's plugin cannot take the place of a mark that is there, and is told", third.Work.Taken);
        t.Check("everyone: somebody on Entwine's own keys, as under Wine, and one on the system's come to the same secret", Mixed());
    }

    private static bool Mixed()
    {
        var now = 1_000_000L;
        var box = new MemoryMailbox();
        var (aria, mira) = (new Side(box, Aria, () => now) { Work = new Strangers(box, () => now) { OwnKeys = true } }, new Side(box, Mira, () => now));
        aria.Look(Mira);
        mira.Look(Aria);
        now += 4000;
        aria.Look(Mira);
        return aria.With(Mira) is { } one && one.Secret == mira.With(Aria)?.Secret;
    }

    private static void Crowds(T t)
    {
        var now = 1_000_000L;
        var box = new MemoryMailbox();
        var names = Enumerable.Range(0, 40).Select(i => $"Guest Nr{i:00}@73").ToArray();
        foreach (var name in names)
            new Side(box, name, () => now).Look(Aria);
        var most = 0;
        box.OnRead = (_, _, data) => data;
        var aria = new Side(box, Aria, () => now);
        var before = box.Asked;
        aria.Look(names);
        most = box.Asked - before;
        t.Check($"everyone: in a crowd of forty the nearest {Strangers.Most} are light pairs, after one read ({aria.Work.Links.Count} pairs, {most} read)",
            most == 1 && aria.Work.Links.Count == Strangers.Most && aria.Work.Links.Select(link => link.Identity).SequenceEqual(names.Take(Strangers.Most)));
        t.Check("everyone: with as many real pairs as fit that is one read of the mailbox", Strangers.Most + 48 <= 64);
        t.Check("everyone: nobody has the same secret with two people", aria.Work.Links.Select(link => link.Secret).Distinct().Count() == Strangers.Most);

        // Somebody nearer comes: the furthest makes room.
        now += 4000;
        aria.Look([names[30], .. names]);
        now += 4000;
        aria.Look([names[30], .. names]);
        t.Check("everyone: somebody who comes nearer takes the place of the furthest", aria.With(names[30]) != null && aria.Work.Links.Count == Strangers.Most && aria.With(names[Strangers.Most - 1]) == null);
    }

    private static void Marks(T t)
    {
        var now = 1_000_000L;
        var box = new MemoryMailbox();
        var aria = new Side(box, Aria, () => now);
        var place = PairCrypto.Open(Mira);
        byte[][] rubbish = [[1], [], [0, 1, 2], [1, .. new byte[PairCrypto.PublicKeyLength]], [1, .. RandomNumberGenerator.GetBytes(PairCrypto.PublicKeyLength)], [2, .. PairKey.MakeOwn().PublicKey], [1, .. PairKey.MakeOwn().PublicKey, 7]];
        var fell = 0;
        foreach (var data in rubbish)
        {
            box.Plant(MailKind.Meet, place, data);
            now += 4000;
            try
            {
                aria.Look(Mira);
                fell += aria.With(Mira) != null ? 1 : 0;
            }
            catch (Exception)
            {
                fell++;
            }
        }

        t.Check($"everyone: {rubbish.Length} sorts of rubbish in a mark make no pair and no fault", fell == 0);
        box.Plant(MailKind.Meet, place, box.Peek(MailKind.Meet, PairCrypto.Open(Aria))!);
        now += 4000;
        aria.Look(Mira);
        t.Check("everyone: nor does one's own key under another name", aria.With(Mira) == null);
        t.Check("everyone: a mark says a version and a key, and nothing else", box.Peek(MailKind.Meet, PairCrypto.Open(Aria)) is { Length: 1 + PairCrypto.PublicKeyLength } said && said[0] == 1);
        t.Check("everyone: its place is none of those there were before", PairCrypto.Open(Aria) != PairCrypto.Here(Aria));

        // The mailbox does not answer for a while: what there is stays, and it is not asked all the time.
        var mira = new Side(box, Nym, () => now);
        mira.Look(Aria);
        now += 4000;
        aria.Look(Nym);
        var had = aria.With(Nym) != null;
        box.Reachable = false;
        for (var i = 0; i < 10; i++)
        {
            now += 4000;
            aria.Look(Nym);
        }

        t.Check("everyone: without an answer from the mailbox the pairs there are stay", had && aria.With(Nym) != null);
        box.Reachable = true;
        aria.Work.FinishAsync(CancellationToken.None).Wait();
        t.Check("everyone: at the end the mark is taken back", box.Peek(MailKind.Meet, PairCrypto.Open(Aria)) is [0]);
    }

    /// <summary> A setup with everything on. </summary>
    private static CharacterSetup Everything()
    {
        var setup = CharacterSetup.CreateDefault("Aria Vale");
        PartTemplates.AllowEverywhere(setup);
        ClosenessRules.Set(setup, Closeness.Intimate);
        (setup.Kiss, setup.Hugs, setup.HugBehind, setup.HugSide, setup.Adult, setup.Role, setup.Excited) = (true, true, true, true, true, PlayRole.Both, true);
        setup.Sanitize();
        return setup;
    }

    private static bool ForEveryone(CharacterSetup setup)
        => (setup.Plugs ?? []).Count == 0 && (setup.Sockets ?? []).Count == 0 && setup is { Adult: false, Kiss: false, HugBehind: false, Role: PlayRole.Unset, Excited: false, Cum: null }
           && (setup.Spots ?? []).All(spot => ClosenessRules.ForStrangers(spot.Template));

    private static void Setups(T t)
    {
        var all = Everything();
        t.Check("everyone, setup: the one with everything has something to cut", !ForEveryone(all) && all.Spots!.Count > 8 && all.Sockets!.Count > 0);
        var read = ShareCode.TryDecode(ShareCode.EncodeForStrangers(all), out var sent, out _);
        t.Check($"everyone, setup: what goes to a light pair has nothing for adults, no kiss, and only head, shoulders, arms and back ({string.Join(", ", (sent.Spots ?? []).Select(spot => spot.Template).Distinct())})",
            read && ForEveryone(sent) && sent.Spots!.Count > 0 && sent is { Hugs: true, HugSide: true });
        t.Check("everyone, setup: the user's own is left as it was", !ForEveryone(all) && all.Kiss);

        var full = ShareCode.EncodeForPairs(all);
        var kept = new PairSetups();
        kept.Set(3, full, 0, out _, Trust.Stranger);
        kept.Settle(_ => (77, "Mira Sol"), 0);
        t.Check("everyone, setup: a changed Entwine that sends all of it has it cut here", kept.Find(3, 77, "") is { Trust: Trust.Stranger } cut && ForEveryone(cut.Setup) && kept.Holds(3, full));
        kept.Set(3, full, 0, out _, Trust.Light);
        kept.Settle(_ => (77, "Mira Sol"), 0);
        t.Check("everyone, setup: with both agreed the same code counts in full", kept.Find(3, 77, "") is { Trust: Trust.Light } whole && !ForEveryone(whole.Setup));
        kept.Set(3, full, 0, out _, Trust.Stranger);
        kept.Settle(_ => (77, "Mira Sol"), 0);
        t.Check("everyone, setup: and is cut again when that is over", kept.Find(3, 77, "") is { } again && ForEveryone(again.Setup));
    }

    /// <summary> What light pairs get goes into brief boxes, what real ones get does not; each light pair is told by what they agreed on. </summary>
    private static void Boxes(T t)
    {
        var real = (PairSync.SettleFor, PairSync.AwaySettleFor, PairSync.HoldFor, PairSync.FetchEvery, PairSync.AwayGap);
        PairSync.SettleFor = PairSync.AwaySettleFor = PairSync.HoldFor = PairSync.FetchEvery = PairSync.AwayGap = TimeSpan.Zero;
        try
        {
            var now = 1_000_000L;
            var box = new MemoryMailbox();
            var device = RandomNumberGenerator.GetBytes(32);
            PairLink Link(string who, bool light) => new() { Identity = who, Mine = Aria, Secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), Light = light };
            var (friend, stranger) = (Link(Mira, false), Link(Nym, true));
            var aria = new PairSync(box, () => now, () => now);
            var (mine, grown) = ("full", false);
            var small = "small";
            void Look(params PairLink[] links)
            {
                aria.Update(Aria, mine, links, device, [Mira, Nym], null, _ => (grown ? mine : small, grown));
                aria.StepAsync(CancellationToken.None).Wait();
            }

            BoxContent? Said(PairLink link) => box.Peek(MailKind.Box, PairCrypto.BoxAddress(link.SecretBytes()!, Aria)) is { } data
                && PairCrypto.TryOpen(link.SecretBytes()!, Aria, PairCrypto.BoxAddress(link.SecretBytes()!, Aria), data, out var content) ? content : null;

            Look(friend, stranger);
            t.Check("everyone, boxes: a friend gets the whole setup in a box that stays, a light pair the small one in a brief one, each at once",
                Said(friend) is { Setup: "full", Grown: false } && Said(stranger) is { Setup: "small", Grown: false } && box.BriefSeen.SetEquals([PairCrypto.BoxAddress(stranger.SecretBytes()!, Aria)]));
            small = "small 2";
            mine = "full 2";
            now += 1000;
            Look(friend, stranger);
            now += 1000;
            Look(friend, stranger);
            var soon = Said(friend)?.Setup == "full 2" && Said(stranger)?.Setup == "small";
            now += 9000;
            Look(friend, stranger);
            t.Check("everyone, boxes: a change goes to friends right away and to light pairs once it has settled", soon && Said(stranger)?.Setup == "small 2");
            grown = true;
            for (var i = 0; i < 3; i++)
            {
                now += 5000;
                Look(friend, stranger);
            }

            t.Check("everyone, boxes: agreed on both sides, they get all of it and are told so", Said(stranger) is { Setup: "full 2", Grown: true });
            grown = false;
            now += 100;
            Look(friend, stranger);
            t.Check("everyone, boxes: taken back, that does not wait", Said(stranger) is { Setup: "small 2", Grown: false });
            var puts = box.BriefPuts;
            now += 5 * 60_000;
            Look(friend, stranger);
            t.Check("everyone, boxes: a brief box is written again well within its ten minutes", box.BriefPuts == puts + 1 && PairSync.LightEvery < TimeSpan.FromMinutes(8));
            Look(friend);
            t.Check("everyone, boxes: somebody who is no light pair any more finds theirs empty, still in a brief one", Said(stranger)?.Setup == "" && box.BriefPuts == puts + 2 && box.BriefSeen.Count == 1);
        }
        finally
        {
            (PairSync.SettleFor, PairSync.AwaySettleFor, PairSync.HoldFor, PairSync.FetchEvery, PairSync.AwayGap) = real;
        }
    }
}
