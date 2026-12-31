using System;
using System.Linq;
using System.Threading;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;

namespace Entwine.Tests;

/// <summary> What the user lets a pair do, underneath: how a setup is cut for each step, what goes into which box, and what an older or a changed Entwine makes of it. </summary>
internal static class PairChoiceTests
{
    private const string Aria = "Aria Vale@73", Mira = "Mira Sol@42", Nym = "Nym Tavi@73";

    public static void Run(T t)
    {
        Cuts(t);
        Boxes(t);
        Engine(t);
    }

    private static CharacterSetup Everything()
    {
        var setup = CharacterSetup.CreateDefault("Aria Vale");
        PartTemplates.AllowEverywhere(setup);
        (setup.Kiss, setup.Hugs, setup.HugBehind, setup.HugSide, setup.Adult, setup.Role) = (true, true, true, true, true, PlayRole.Both);
        setup.Sanitize();
        return setup;
    }

    private static CharacterSetup Read(string code) => ShareCode.TryDecode(code, out var setup, out var problem) ? setup : throw new InvalidOperationException(problem);

    private static int Places(CharacterSetup setup) => (setup.Spots ?? []).Count;

    private static void Cuts(T t)
    {
        var mine = Everything();
        var usual = ShareCode.EncodeForPairs(mine);
        t.Check("rules: everything and anywhere is the very code every pair got before", ShareCode.EncodeFor(mine, PairClose.All, PairCum.Anywhere) == usual && !Json(usual).Contains(nameof(CharacterSetup.CumUpTo), StringComparison.Ordinal));

        var steps = Enum.GetValues<PairClose>().Select(close => Read(ShareCode.EncodeFor(mine, close, PairCum.Anywhere))).ToArray();
        t.Check($"rules: each step has more places than the one before ({string.Join(", ", steps.Select(Places))})", Places(steps[0]) == 0 && Places(steps[1]) > 0 && Places(steps[2]) > Places(steps[1]) && Places(steps[3]) > Places(steps[2]));
        t.Check("rules: nothing for adults below everything", steps.Take(3).All(setup => setup is { Adult: false, Cum: null, Role: PlayRole.Unset } && setup.Plugs!.Count == 0 && setup.Sockets!.Count == 0 && !setup.Spots!.Exists(spot => PartTemplates.IsAdult(spot.Template))));
        t.Check("rules: hugs from friends on, kisses and holding from behind only above", steps.Select(setup => (setup.Hugs, setup.Kiss, setup.HugBehind)).SequenceEqual([(false, false, false), (true, false, false), (true, true, true), (true, true, true)]));
        t.Check("rules: hands off holds no hand either", !steps[0].Holding && steps[0].Hands!.Count == 0 && steps[1].Holding);

        // It only ever takes away: what is off in the user's own setup stays off on every step.
        mine.Hugs = mine.Kiss = false;
        PartTemplates.SetOffered(mine, PartTemplates.Back, false);
        t.Check("rules: a step gives nothing that is off on Touch", Enum.GetValues<PairClose>().Select(close => Read(ShareCode.EncodeFor(mine, close, PairCum.Anywhere)))
            .All(setup => !setup.Hugs && !setup.Kiss && !setup.Spots!.Exists(spot => spot.Template == PartTemplates.Back && spot.IsOffered())));

        mine = Everything();
        var cum = Read(ShareCode.EncodeFor(mine, PairClose.All, PairCum.Body));
        t.Check("rules, cum: how far it may go stands in the code, and nothing else is changed by it", cum is { CumUpTo: 1, Adult: true } && Places(cum) == Places(steps[3]) && Json(ShareCode.EncodeFor(mine, PairClose.All, PairCum.Body)).Replace(",\"CumUpTo\":1", string.Empty, StringComparison.Ordinal) == Json(usual));
        t.Check("rules, cum: with adult content off nothing is said of it", !Json(ShareCode.EncodeFor(mine, PairClose.All, PairCum.Nowhere, adult: false)).Contains(nameof(CharacterSetup.CumUpTo), StringComparison.Ordinal));

        // What a changed Entwine sends is cut as it comes in.
        var setups = new PairSetups();
        foreach (var close in Enum.GetValues<PairClose>())
        {
            var ok = setups.Set(5, usual, 1000, out _, Trust.Pair, close) && setups.All.Single() is { } got && got.Close == close && Places(got.Setup) == Places(steps[(int)close]) && got.Setup.Adult == (close == PairClose.All);
            t.Check($"rules: all of theirs, sent to somebody who lets them do {close}, is cut to that on arrival", ok);
        }

        var packed = ShareCode.Packed;
        for (var round = 0; round < 50; round++)
        {
            foreach (var close in Enum.GetValues<PairClose>())
                ShareCode.EncodeFor(mine, close, PairCum.Anywhere);
            foreach (var far in Enum.GetValues<PairCum>())
                ShareCode.EncodeFor(mine, PairClose.All, far);
        }

        t.Check($"rules: pairs with all kinds of choices beside each other do not pack the code anew at every look ({ShareCode.Packed - packed} times)", ShareCode.Packed - packed <= 8);

        static string Json(string code)
        {
            using var zipped = new System.IO.Compression.DeflateStream(new System.IO.MemoryStream(Convert.FromBase64String(code[(code.IndexOf(':') + 1)..])), System.IO.Compression.CompressionMode.Decompress);
            using var text = new System.IO.StreamReader(zipped);
            return text.ReadToEnd();
        }
    }

    /// <summary> Which code lies in whose box, and how fast a no gets there. </summary>
    private static void Boxes(T t)
    {
        var now = 1_000_000L;
        var box = new MemoryMailbox();
        var device = new byte[32];
        var (toMira, toNym) = (Link(Mira, 1), Link(Nym, 2));
        var work = new PairSync(box, () => now, () => now);
        string? own = null;
        void Step(string code = "ENT1:all")
        {
            work.Update(Aria, code, [toMira, toNym], device, [Mira, Nym], toPair: who => who == Mira ? own : null);
            work.PublishAsync(CancellationToken.None).Wait();
        }

        string Lies(PairLink link)
        {
            var address = PairCrypto.BoxAddress(link.SecretBytes()!, Aria);
            return box.Peek(MailKind.Box, address) is { } data && PairCrypto.TryOpen(link.SecretBytes()!, Aria, address, data, out var said) ? said.Setup : "nothing";
        }

        now += 5000;
        Step();
        now += 5000;
        Step();
        t.Check("rules, boxes: without choices both get the same", Lies(toMira) == "ENT1:all" && Lies(toNym) == "ENT1:all" && work.Activity.Sending == 0);
        own = "ENT1:less";
        now += 40;
        Step();
        t.Check($"rules, boxes: less for one of them lies there with the very next look, not after a wait (\"{Lies(toMira)}\")", Lies(toMira) == "ENT1:less" && Lies(toNym) == "ENT1:all");
        t.Check("rules, boxes: and nothing seems to be on its way for ever", work.Activity.Sending == 0 && work.StandingOf(Mira) is { Went: true } && work.StandingOf(Nym) is { Went: true });
        own = null;
        now += 40;
        Step();
        t.Check("rules, boxes: taken back it is the usual one again", Lies(toMira) == "ENT1:all");

        static PairLink Link(string who, byte seed) => new() { Identity = who, Name = who.Split('@')[0], Mine = Aria, Secret = Convert.ToBase64String(Enumerable.Repeat(seed, PairCrypto.SecretLength).ToArray()) };
    }

    /// <summary> Hands off is kept by the engine as well: nothing links the two, while each may link with everybody else. </summary>
    private static void Engine(T t)
    {
        var engine = new LinkEngine();
        Member Body(bool local, bool apart = false) => new(Everything(), local ? "Aria Vale" : apart ? "Mira Sol" : "Nym Tavi") { IsLocal = local, Apart = apart, Kin = Kin.Pair };
        var (me, them, other) = (Body(true), Body(false, true), Body(false));
        t.Check("rules, hands off: nothing links the user with them, either way", !engine.MayLink(me, them) && !engine.MayLink(them, me));
        t.Check("rules, hands off: both link with others as ever", engine.MayLink(me, other) && engine.MayLink(them, other));
    }
}
