using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;

namespace Entwine.Preview;

/// <summary> What the user picks for single pairs, with whole plugins put together: a pause, how close each may come, and what goes out and comes in because of it. </summary>
internal static partial class PairingChecks
{
    private static void RulesScenario()
    {
        RulesEndAdjust();
        var aria = new FakeGame();
        aria.LogIn("Aria Vale");
        var box = aria.Mailbox;
        box.Live = true;
        var mira = new FakeGame { Mailbox = box };
        mira.LogIn("Mira Sol");
        var nym = new FakeGame { Mailbox = box };
        nym.LogIn("Nym Tavi");
        var all = new[] { aria, mira, nym };
        aria.Player("Mira Sol", MiraAt);
        aria.Player("Nym Tavi", NymAt);
        mira.Player("Aria Vale", AriaAt);
        nym.Player("Aria Vale", AriaAtNym);
        foreach (var game in all)
        {
            game.Config.AdultContent = true;
            var setup = game.Config.SetupFor(game.LocalName);
            ClosenessRules.Set(setup, Closeness.Intimate);
            setup.Kiss = true;
            game.Pairing.SetStage(PairStage.ByHand);
        }

        void Links(FakeGame a, FakeGame b)
        {
            var secret = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            a.Config.Links = [.. a.Config.Links ?? [], new PairLink { Identity = b.Identity, Name = b.LocalName, World = FakeGame.HomeWorldName, Mine = a.Identity, Secret = secret }];
            b.Config.Links = [.. b.Config.Links ?? [], new PairLink { Identity = a.Identity, Name = a.LocalName, World = FakeGame.HomeWorldName, Mine = b.Identity, Secret = secret }];
        }

        Links(aria, mira);
        Links(aria, nym);
        PairLink ToMira() => aria.Config.Links!.First(link => link.Identity == mira.Identity);

        // As the game ties a setup to its character in its own time, here for the asking.
        ReceivedSetup? Of(FakeGame here, int at)
        {
            here.Deformer.Links.Settle(index => here.Players.Exists(player => player.ObjectIndex == index) ? (here.Players.Find(player => player.ObjectIndex == index).GameObjectId, here.Players.Find(player => player.ObjectIndex == index).Name) : null, Environment.TickCount64);
            return here.Deformer.Links.Find(at, here.Players.Find(player => player.ObjectIndex == at).GameObjectId, string.Empty);
        }

        CharacterSetup? Got(FakeGame here, int at) => Of(here, at)?.Setup;
        bool Whole(CharacterSetup? setup) => setup is { Adult: true, Kiss: true, Hugs: true, CumUpTo: CharacterSetup.CumAnywhere } && (setup.Sockets ?? []).Count > 0 && (setup.Spots ?? []).Exists(spot => PartTemplates.IsAdult(spot.Template));
        bool Everyday(CharacterSetup? setup) => setup is { Adult: false, Kiss: true, Hugs: true } && (setup.Sockets ?? []).Count == 0 && (setup.Plugs ?? []).Count == 0
            && (setup.Spots ?? []).Exists(spot => spot.Template == PartTemplates.Belly) && !(setup.Spots ?? []).Exists(spot => PartTemplates.IsAdult(spot.Template));
        bool Friend(CharacterSetup? setup) => setup is { Adult: false, Kiss: false, Hugs: true, HugBehind: false, FeetToo: false } && (setup.Spots ?? []) is { Count: > 0 } spots && spots.All(spot => ClosenessRules.ForStrangers(spot.Template));
        bool Nothing(CharacterSetup? setup) => setup is { Adult: false, Kiss: false, Hugs: false, HugSide: false, Holding: false } && (setup.Spots ?? []).Count == 0 && (setup.Hands ?? []).Count == 0;

        Check("rules: as it comes a pair gets all of it, both ways, and nothing is saved for it", UntilAll(all, () => Whole(Got(mira, AriaAt)) && Whole(Got(nym, AriaAtNym)) && Whole(Got(aria, MiraAt)) && Whole(Got(aria, NymAt)), 8000)
            && aria.Config.PairRules!.Count == 0 && aria.Pairing.CloseOf(mira.Identity) == PairClose.All && PairRules.Plays(aria.Config, ToMira()) == PairPlays.Ask);

        foreach (var (close, looks, name) in new (PairClose, Func<CharacterSetup?, bool>, string)[] { (PairClose.Everyday, Everyday, "nothing 18+"), (PairClose.Friends, Friend, "as friends"), (PairClose.HandsOff, Nothing, "hands off") })
        {
            aria.Pairing.Pick(aria.Identity, mira.Identity, rule => rule.Close = close);
            aria.PairingTick();
            // On the user's screen theirs is cut at once, whatever their Entwine sends; hands off is kept by the engine too.
            var here = Of(aria, MiraAt);
            Check($"rules, {name}: here theirs is cut with the next look, though they send all of it", here is { Trust: Trust.Pair } && here.Close == close && (close == PairClose.HandsOff ? Friendly(here.Setup) : looks(here.Setup)));
            Check($"rules, {name}: they get no more than that, and the other pair still all of it", UntilAll(all, () => looks(Got(mira, AriaAt)), 3000) && Whole(Got(nym, AriaAtNym)) && Whole(Got(aria, NymAt)));
            LiveAll(all, 300, () => { });
            Check($"rules, {name}: and nothing waits to be sent for ever", aria.Pairing.StatusOf(ToMira()) is { Published: true, Problem.Length: 0 } && !aria.Pairing.StillSending);
        }

        bool Friendly(CharacterSetup? setup) => setup is { Adult: false, Kiss: false } && (setup.Spots ?? []).Count == 0;

        aria.Pairing.PickLikeRest(ToMira());
        Check("rules: like everyone else again, all of it is back on both sides", UntilAll(all, () => Whole(Got(mira, AriaAt)) && Whole(Got(aria, MiraAt)), 3000) && aria.Config.PairRules!.Count == 0);

        // Everyone else counts for whoever has no choices of their own, and only for them.
        aria.Pairing.Pick(aria.Identity, nym.Identity, rule => rule.Close = PairClose.All);
        aria.Pairing.Pick(string.Empty, string.Empty, rule => rule.Close = PairClose.Friends);
        Check("rules, everyone else: it counts for a pair without choices of their own, and not for one who has them",
            UntilAll(all, () => Friend(Got(mira, AriaAt)) && Friend(Got(aria, MiraAt)), 3000) && Whole(Got(nym, AriaAtNym)) && Whole(Got(aria, NymAt)));
        aria.Pairing.Pick(string.Empty, string.Empty, rule => rule.Close = PairClose.All);
        aria.Pairing.PickLikeRest(aria.Config.Links!.First(link => link.Identity == nym.Identity));
        Check("rules, everyone else: back as it comes", UntilAll(all, () => Whole(Got(mira, AriaAt)) && Whole(Got(aria, MiraAt)), 3000) && aria.Config.PairRules!.Count == 0);

        // How far their cum may go is said to that pair alone.
        aria.Pairing.Pick(aria.Identity, mira.Identity, rule => rule.Cum = PairCum.Body);
        Check("rules, cum: that pair hears how far theirs may go, and nobody else", UntilAll(all, () => Got(mira, AriaAt) is { CumUpTo: (int)PairCum.Body, Adult: true }, 3000) && Whole(Got(nym, AriaAtNym)) && aria.Pairing.CumOf(mira.Identity) == PairCum.Body);
        Check("rules, cum: their Entwine says that it keeps to it", aria.Pairing.KeepsCum(mira.Identity) == true);
        aria.Pairing.Pick(aria.Identity, mira.Identity, rule => rule.Close = PairClose.Everyday);
        Check("rules, cum: with nothing 18+ it goes nowhere", aria.Pairing.CumOf(mira.Identity) == PairCum.Nowhere);
        aria.Pairing.PickLikeRest(ToMira());

        // A yes stands on the pair and is capped by how close they may come.
        aria.Pairing.PickPlays(ToMira(), PairPlays.Always);
        var yes = PairRules.Plays(aria.Config, ToMira());
        aria.Pairing.Pick(aria.Identity, mira.Identity, rule => rule.Close = PairClose.Friends);
        var capped = PairRules.Plays(aria.Config, ToMira());
        aria.Pairing.Pick(aria.Identity, mira.Identity, rule => rule.Close = PairClose.HandsOff);
        var off = PairRules.Plays(aria.Config, ToMira());
        aria.Pairing.PickPlays(ToMira(), PairPlays.Never);
        var never = PairRules.Plays(aria.Config, ToMira());
        aria.Pairing.PickPlays(ToMira(), PairPlays.Ask);
        Check($"rules, animations: always, only everyday ones as a friend, a question with hands off, and never ({yes}, {capped}, {off}, {never})",
            (yes, capped, off, never) == (PairPlays.Always, PairPlays.Everyday, PairPlays.Ask, PairPlays.Never) && ToMira().Yes == PairPlays.Ask);
        aria.Pairing.PickLikeRest(ToMira());
        LiveAll(all, 400, () => { });

        // A pause.
        aria.Pairing.PickPlays(ToMira(), PairPlays.Always);
        aria.Pairing.Pause(aria.Identity, mira.Identity, null);
        aria.PairingTick();
        Check("rules, pause: here they are no pair from that moment on, and the other one still is", Of(aria, MiraAt) == null && !aria.Pairing.IsPaired(mira.Identity) && aria.Pairing.IsPaused(mira.Identity) && Of(aria, NymAt) != null);
        Check("rules, pause: on their screen the user is out as well", UntilAll(all, () => Of(mira, AriaAt) == null, 3000) && Of(nym, AriaAtNym) != null);
        var address = PairCrypto.BoxAddress(ToMira().SecretBytes()!, aria.Identity);
        var last = box.Peek(MailKind.Box, address)!;
        LiveAll(all, 700, () => { });
        Check("rules, pause: their box holds an empty last word and is left alone", PairCrypto.TryOpen(ToMira().SecretBytes()!, aria.Identity, address, last, out var said) && said.Setup.Length == 0 && box.Peek(MailKind.Box, address)!.SequenceEqual(last));
        aria.Target = aria.Players.First(player => player.Name == "Mira Sol");
        Check("rules, pause: they can't be asked to pair while it lasts, and it says why", aria.Pairing.Candidate(out var why) == null && why.Contains("Resume", StringComparison.Ordinal) && !aria.Pairing.CanAsk(aria.Target.Value, out _));

        // Their Entwine takes the pair for broken and may ask anew. Nothing of it shows here.
        mira.Target = mira.Players.First(player => player.Name == "Aria Vale");
        mira.Pairing.StartPairing();
        var asked = false;
        LiveAll(all, 1200, () => asked |= aria.Pairing.Requests.Count > 0);
        mira.Pairing.CancelPairing();
        Check("rules, pause: a request of theirs does not show", !asked);

        aria.Pairing.Resume(aria.Identity, mira.Identity);
        Check("rules, pause: resumed, all is as it was, with what was picked", UntilAll(all, () => Whole(Got(mira, AriaAt)) && Whole(Got(aria, MiraAt)), 5000) && PairRules.Plays(aria.Config, ToMira()) == PairPlays.Always && aria.Config.PairRules!.Count == 0);

        // One with an end.
        var clock = PairRules.Now;
        var over = string.Empty;
        try
        {
            var now = clock();
            PairRules.Now = () => now;
            aria.Pairing.PauseOver = name => over = name;
            aria.Pairing.Pause(aria.Identity, mira.Identity, TimeSpan.FromHours(1));
            now += 59 * 60_000;
            LiveAll(all, 400, () => { });
            var still = aria.Pairing.IsPaused(mira.Identity) && over.Length == 0;
            now += 2 * 60_000;
            Check("rules, pause for an hour: it lasts the hour, is over by itself, and that is said", still && UntilAll(all, () => Whole(Got(aria, MiraAt)) && Whole(Got(mira, AriaAt)), 5000) && over == "Mira Sol" && aria.Config.PairRules!.Count == 0);
        }
        finally
        {
            PairRules.Now = clock;
        }

        // Removed and paired anew: a no and a pause stay with the name, the yes went with the pair.
        aria.Pairing.Pick(aria.Identity, mira.Identity, rule => rule.Cum = PairCum.Nowhere);
        aria.Pairing.Remove(ToMira());
        mira.Pairing.Remove(mira.Config.Links!.First(link => link.Identity == aria.Identity));
        LiveAll(all, 500, () => { });
        Check("rules: paired anew, what was not allowed still is not, and the yes for animations is gone", Pair(aria, mira) && aria.Pairing.CumOf(mira.Identity) == PairCum.Nowhere && PairRules.Plays(aria.Config, ToMira()) == PairPlays.Ask
            && UntilAll(all, () => Got(mira, AriaAt) is { CumUpTo: 0 }, 5000));

        // Saved and read again.
        aria.Pairing.PickPlays(ToMira(), PairPlays.Everyday);
        aria.Pairing.Pause(aria.Identity, mira.Identity, null);
        var read = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(Newtonsoft.Json.JsonConvert.SerializeObject(aria.Config))!;
        read.Prepare();
        Check("rules: they outlive a restart", PairRules.For(read, aria.Identity, mira.Identity) is { Own: true, Cum: PairCum.Nowhere, Close: PairClose.All } && PairRules.Paused(read, aria.Identity, mira.Identity)
            && read.Links!.First(link => link.Identity == mira.Identity).Yes == PairPlays.Everyday);
        read.PairRules = [new PairRule { Identity = mira.Identity, Own = true, Close = (PairClose)77, Cum = (PairCum)(-3) }, null!, new PairRule { Identity = null!, Close = PairClose.All }];
        read.Prepare();
        Check("rules: what a file says that can't be read is taken for the least, never for more", read.PairRules.Count == 1 && read.PairRules[0] is { Close: PairClose.HandsOff, Cum: PairCum.Nowhere });
        Check("rules: a setup another plugin hands over does not go round it", PairRules.Bars(aria.Config, "Mira Sol") && !PairRules.Bars(aria.Config, "Nym Tavi") && !PairRules.Bars(aria.Config, "Mira"));

        RulesReach(aria, mira, nym, all, Of, Whole);
        foreach (var game in all)
            game.Pairing.SetStage(PairStage.Off);
    }

    /// <summary> What the review of 2026-12-30 found: ways round a pause or a pick that lead over another session, another plugin, a setup made by hand, or old choices. </summary>
    private static void RulesReach(FakeGame aria, FakeGame mira, FakeGame nym, FakeGame[] all, Func<FakeGame, int, ReceivedSetup?> of, Func<CharacterSetup?, bool> whole)
    {
        PairLink ToMira() => aria.Config.Links!.First(link => link.Identity == mira.Identity);
        aria.Pairing.Resume(aria.Identity, mira.Identity);
        aria.Pairing.PickLikeRest(ToMira());
        var ready = UntilAll(all, () => whole(of(mira, AriaAt)?.Setup), 5000);

        // The plugin stops without a last word and starts anew, as after the game was closed. Paused before anything is written to anybody.
        aria.Config.MailboxUrl = "https://another.example/";
        aria.Pairing.Pause(aria.Identity, mira.Identity, null);
        var gone = UntilAll(all, () => of(mira, AriaAt) == null, 4000);
        Check("rules, pause in a new session, before anything was written: it reaches them all the same", ready && gone && of(nym, AriaAtNym) != null);
        aria.Pairing.Resume(aria.Identity, mira.Identity);
        Check("rules, pause in a new session: resumed, all is back", UntilAll(all, () => whole(of(mira, AriaAt)?.Setup), 5000));

        // A sync plugin's road can't tell people apart.
        CharacterSetup Handed() => ShareCode.TryDecode(aria.Deformer.LocalCodeForPairs(), out var setup, out _) ? setup : new CharacterSetup();
        var usual = whole(Handed());
        aria.Pairing.Pick(aria.Identity, mira.Identity, rule => rule.Close = PairClose.Everyday);
        var everyday = Handed();
        aria.Pairing.PickLikeRest(ToMira());
        aria.Pairing.Pause(aria.Identity, mira.Identity, null);
        var nothing = Handed();
        Check("rules, a sync plugin: it hands on all of the setup as it comes, the least of what was picked for anybody, and nothing to touch while somebody is paused",
            usual && everyday is { Adult: false, Hugs: true } && nothing is { Hugs: false, Holding: false } && (nothing.Spots ?? []).Count == 0);

        // Somebody set up by hand here, as after Add someone: that is no way round a pause.
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var scene = (List<SceneMember>)typeof(Deformer).GetField("scene", hidden)!.GetValue(aria.Deformer)!;
        var (member, other) = (new SceneMember("Mira Sol"), new SceneMember("Nym Tavi"));
        scene.AddRange([member, other]);
        aria.Config.DebugSetups = true;
        typeof(Deformer).GetMethod("AssignSetups", hidden)!.Invoke(aria.Deformer, null);
        Check($"rules, by hand: somebody paused has no setup at all, somebody else the one made by hand ({member.Source}, {other.Source})", member.Source == SetupSource.None && other.Source != SetupSource.None);
        aria.Config.DebugSetups = false;
        scene.Remove(member);
        scene.Remove(other);
        aria.Pairing.Resume(aria.Identity, mira.Identity);

        // Old choices of somebody who is no pair any more open nothing that is closed for everyone else, and neither does pairing with them anew.
        aria.Pairing.Pick(aria.Identity, mira.Identity, rule => rule.Cum = PairCum.Inside);
        aria.Pairing.Remove(ToMira());
        mira.Pairing.Remove(mira.Config.Links!.First(link => link.Identity == aria.Identity));
        aria.Pairing.Pick(string.Empty, string.Empty, rule => rule.Close = PairClose.Friends);
        var removed = (aria.Pairing.CloseOf(mira.Identity), PairRules.For(aria.Config, aria.Identity, mira.Identity).Cum);
        LiveAll(all, 500, () => { });
        aria.Target = aria.Players.First(player => player.Name == "Mira Sol");
        mira.Target = mira.Players.First(player => player.Name == "Aria Vale");
        var paired = Pair(aria, mira);
        Check($"rules, removed: old choices count only as far as everyone's allow now, {removed}, and paired anew as well, {aria.Pairing.CloseOf(mira.Identity)}",
            removed == (PairClose.Friends, PairCum.Inside) && paired && aria.Pairing.CloseOf(mira.Identity) == PairClose.Friends);
        aria.Pairing.Pick(string.Empty, string.Empty, rule => rule.Close = PairClose.All);
        Check("rules, removed: and what they were allowed less of stays", PairRules.For(aria.Config, aria.Identity, mira.Identity) is { Close: PairClose.Friends, Cum: PairCum.Inside });
    }

    /// <summary> Hands off picked while Adjust is on with them: over on both screens, and their box no longer says that it is on. </summary>
    private static void RulesEndAdjust()
    {
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        foreach (var game in new[] { aria, mira })
            (game.Config.AdultContent, game.Config.IntimateMode) = (false, false);
        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing() && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000);
        two.Live(1200);
        aria.Plugin.Tools.ViewOf(aria.Plugin.Tools.Who()).LineUp.Toggle?.Invoke();
        var on = two.Until(() => mira.Plugin.Tools.LineUpWith("Aria Vale") is { On: true } && aria.Plugin.Tools.LineUpWith("Mira Sol") is { On: true }, 6000);
        aria.Pairing.Pick(string.Empty, string.Empty, rule => rule.Close = PairClose.HandsOff);
        var here = aria.Plugin.Tools.LineUpWith("Mira Sol") is not { On: true };
        var there = two.Until(() => mira.Plugin.Tools.LineUpWith("Aria Vale") is not { On: true }, 6000);
        Check($"rules, hands off with Adjust on: over here at once ({here}), and there soon after ({there})", paired && on && here && there);
    }
}
