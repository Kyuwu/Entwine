using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Tests;

namespace Entwine.Preview;

/// <summary> The stage Everyone with whole plugins put together: who is paired without a question, what they get, and what they do not. </summary>
internal static partial class PairingChecks
{
    private static void EveryoneScenario()
    {
        var (look, mark, settle, light) = (Entwine.Pairing.Strangers.LookEvery, Entwine.Pairing.Strangers.MarkEvery, PairSync.LightSettleFor, PairSync.LightEvery);
        (Entwine.Pairing.Strangers.LookEvery, Entwine.Pairing.Strangers.MarkEvery, PairSync.LightSettleFor) = (TimeSpan.FromMilliseconds(30), TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(40));
        try
        {
            var aria = new FakeGame();
            aria.LogIn("Aria Vale");
            var box = aria.Mailbox;
            var mira = new FakeGame { Mailbox = box };
            mira.LogIn("Mira Sol");
            var nym = new FakeGame { Mailbox = box };
            nym.LogIn("Nym Tavi");
            var all = new[] { aria, mira, nym };
            // The game's server knows each of them by one number, on every screen.
            ulong Number(string name) => 0x10000000 + (ulong)name.Length * 7 + name[0];
            void Sees(FakeGame game, string name, int at)
            {
                game.Player(name, at);
                game.Players[^1] = game.Players[^1] with { GameObjectId = Number(name) };
            }

            foreach (var game in all)
            {
                var usual = game.Pairing.Me;
                var name = game.LocalName;
                game.Pairing.Me = () => usual() is { } me ? me with { GameObjectId = Number(name) } : null;
            }

            Sees(aria, "Mira Sol", MiraAt);
            Sees(aria, "Nym Tavi", NymAt);
            Sees(mira, "Aria Vale", AriaAt);
            Sees(nym, "Aria Vale", AriaAtNym);
            foreach (var game in all)
            {
                game.Config.AdultContent = true;
                var setup = game.Config.SetupFor(game.LocalName);
                ClosenessRules.Set(setup, Closeness.Intimate);
                setup.Kiss = true;
            }

            aria.Pairing.CompanionsOut = () => Entwine.Companions.CompanionShare.Encode([new Entwine.Companions.SharedCompanion { Name = "Lina Faye", Pins = "R0\tMira Sol\tLeft shoulder\nL1\tMira Sol\tButt" }], DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            string Companions() => aria.Pairing.LightsHere is [var one] && PairCrypto.CompanionAddress(one.Link.SecretBytes()!, aria.Identity) is { } where && box.Peek(MailKind.Box, where) is { } data
                && PairCrypto.TryOpen(one.Link.SecretBytes()!, aria.Identity, where, data, out var said) && Entwine.Companions.CompanionShare.TryDecode(said.Setup, out var them, out _) && them.Companions is [var lina]
                ? lina.Pins.Contains("Butt") ? "with all" : lina.Pins.Contains("Left shoulder") ? "for everybody" : "no hands" : string.Empty;
            var asked = false;
            void Watch() => asked |= all.Any(game => game.Pairing.Requests.Count > 0 || game.Pairing.Session != null || game.Pairing.JustPaired.Length > 0);
            ReceivedSetup? Of(FakeGame here, int at)
            {
                // The game ties a setup to its character in its own time; here it is done for the asking.
                here.Deformer.Links.Settle(index => here.Players.Exists(player => player.ObjectIndex == index) ? (here.Players.Find(player => player.ObjectIndex == index).GameObjectId, here.Players.Find(player => player.ObjectIndex == index).Name) : null, Environment.TickCount64);
                return here.Deformer.Links.Find(at, here.Players.Find(player => player.ObjectIndex == at).GameObjectId, string.Empty);
            }

            CharacterSetup? Got(FakeGame here, int at) => Of(here, at)?.Setup;
            Trust? TrustOf(FakeGame here, int at) => Of(here, at)?.Trust;
            bool Small(CharacterSetup? setup) => setup is { Adult: false, Kiss: false } && (setup.Sockets ?? []).Count == 0 && (setup.Plugs ?? []).Count == 0 && (setup.Spots ?? []).All(spot => ClosenessRules.ForStrangers(spot.Template));

            nym.Pairing.SetStage(PairStage.ByHand);
            aria.Pairing.SetStage(PairStage.Everyone);
            mira.Pairing.SetStage(PairStage.Everyone);
            LiveAll(all, 700, Watch);
            Check("everyone: with a mailbox that has no brief boxes nobody is paired, and it says so",
                aria.Pairing is { EveryoneFits: not true, EveryoneOn: false } && aria.Deformer.Links.Count == 0 && box.Peek(MailKind.Meet, PairCrypto.Open(aria.Identity)) == null);

            box.KeepsBrief = box.Live = true;
            Check("everyone: two on Everyone get each other's setup without a question", UntilAll(all, () => Got(aria, MiraAt) != null && Got(mira, AriaAt) != null, 8000, Watch) && !asked);
            Check("everyone: nothing of it is saved, and it is no pair on any list", aria.Config.Links!.Count == 0 && mira.Config.Links!.Count == 0 && !aria.Pairing.IsPaired(mira.Identity) && aria.Pairing.IsLight(mira.Identity)
                && aria.Pairing.LightsHere is [{ Grown: false } one] && one.Link.Name == "Mira Sol" && aria.Pairing.NameOf(mira.Identity) == "Mira Sol");
            LiveAll(all, 700, Watch);
            Check("everyone: somebody on By hand is left alone", nym.Deformer.Links.Count == 0 && Got(aria, NymAt) == null && !asked);
            Check("everyone: they get only what is for everyone, though adult content, a kiss and every place are on here", Small(Got(mira, AriaAt)) && (Got(mira, AriaAt)!.Spots ?? []).Count > 0 && TrustOf(mira, AriaAt) == Trust.Stranger);
            Check("everyone: and their Entwine takes the user's adult content for off", mira.Deformer.PairShows(AriaAt, Number("Aria Vale")).Adult != true);

            // What lies in Mira's live box from Aria, looked at as a changed Entwine would: how many records there are.
            int Told()
            {
                var link = aria.Pairing.LightsHere[0].Link;
                var address = PairCrypto.LiveAddress(link.SecretBytes()!, aria.Identity);
                return box.Peek(MailKind.Live, address) is { } data && PairCrypto.TryOpenLive(link.SecretBytes()!, aria.Identity, address, data, out var plain)
                    ? Enumerable.Range(0, 10).Count(i => plain.AsSpan(17 + i * 30, 30).ContainsAnyExcept((byte)0)) : 0;
            }

            var events = 0;
            void Comes() => ((PairLive)typeof(PairService).GetField("live", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(aria.Pairing)!)
                .SayCum(new Cum.CumNews((byte)++events, 0, 42, Cum.CumWhat.Shot, 0));

            Check($"everyone: of the user's companions they hear what is for everybody (\"{Companions()}\")", UntilAll(all, () => Companions() == "for everybody", 3000, Watch));

            // What is picked for everyone else counts for them too, on their screen as well.
            aria.Pairing.Pick(string.Empty, string.Empty, rule => rule.Close = PairClose.HandsOff);
            Check("everyone, hands off for everyone else: their Entwine has nothing to touch, hug or hold",
                UntilAll(all, () => Got(mira, AriaAt) is { Hugs: false, HugSide: false, Holding: false } none && (none.Spots ?? []).Count == 0 && (none.Hands ?? []).Count == 0, 4000, Watch));
            aria.Pairing.Pick(string.Empty, string.Empty, rule => rule.Close = PairClose.All);
            Check("everyone, hands off for everyone else: taken back they have what is for everybody", UntilAll(all, () => Small(Got(mira, AriaAt)) && Got(mira, AriaAt) is { Hugs: true, Holding: true }, 9000, Watch));

            // One switch alone changes nothing.
            aria.Config.EveryoneAdult = true;
            LiveAll(all, 700, Watch);
            Comes();
            LiveAll(all, 500, Watch);
            Check($"everyone, for adults: with one of the two on, nothing of a climax is in the stranger's box, not even locked ({Told()} records)", Told() == 0);
            Check("everyone, for adults: one of the two alone changes nothing on either side", Small(Got(mira, AriaAt)) && Small(Got(aria, MiraAt)) && aria.Pairing.LightsHere is [{ Grown: false }]);
            mira.Config.EveryoneAdult = true;
            Check("everyone, for adults: with both on, both get all of it", UntilAll(all, () => Got(mira, AriaAt) is { Adult: true, Kiss: true } && Got(aria, MiraAt) is { Adult: true } && TrustOf(aria, MiraAt) == Trust.Light, 8000, Watch));
            Check("everyone, for adults: their adult content counts then", mira.Deformer.PairShows(AriaAt, Number("Aria Vale")).Adult != false && mira.Pairing.LightsHere is [{ Grown: true }]);
            Check("everyone, for adults: and all there is of the companions", UntilAll(all, () => Companions() == "with all", 3000, Watch));
            Comes();
            Check("everyone, for adults: and a climax is told then", UntilAll(all, () => Told() > 0, 3000, Watch));
            mira.Config.AdultContent = false;
            Check("everyone, for adults: switched off, the companion's hand on such a place is out of their box within a second", UntilAll(all, () => Companions() == "for everybody", 1000, Watch));
            Check("everyone, for adults: adult content off on one side ends it on both", UntilAll(all, () => Small(Got(mira, AriaAt)) && Small(Got(aria, MiraAt)) && TrustOf(aria, MiraAt) == Trust.Stranger, 8000, Watch));
            mira.Config.AdultContent = true;
            var back = UntilAll(all, () => TrustOf(aria, MiraAt) == Trust.Light && TrustOf(mira, AriaAt) == Trust.Light, 8000, Watch);
            aria.Config.EveryoneAdult = false;
            Check("everyone, for adults: switched off here, theirs is cut again here at once, and there with the next look",
                back && UntilAll(all, () => TrustOf(aria, MiraAt) == Trust.Stranger, 500, Watch) && Small(Got(aria, MiraAt)) && UntilAll(all, () => Small(Got(mira, AriaAt)), 8000, Watch));
            mira.Config.EveryoneAdult = false;

            // Every box of it is a brief one.
            var kept = box.BriefSeen.Count;
            Check($"everyone: all that light pairs are given lies in brief boxes ({kept} of them)", kept >= 2 && Got(aria, MiraAt) != null
                && box.BriefSeen.Contains(PairCrypto.BoxAddress(aria.Pairing.LightsHere[0].Link.SecretBytes()!, aria.Identity)));

            // Kept away, and let back.
            aria.Pairing.KeepAway(mira.Identity, KeptWhy.SentAway);
            aria.PairingTick();
            Check("everyone: somebody kept away is gone at once", !aria.Pairing.IsLight(mira.Identity) && aria.Deformer.Links.Count == 0 && aria.Config.EveryoneSkip!.SequenceEqual([mira.Identity]));
            Check("everyone: and is given nothing any more", UntilAll(all, () => mira.Deformer.Links.Count == 0, 8000, Watch));
            LiveAll(all, 600, Watch);
            Check("everyone: and stays away", aria.Deformer.Links.Count == 0 && !asked);
            aria.Pairing.LetBack(mira.Identity);
            Check("everyone: let back, they are there again", UntilAll(all, () => Got(aria, MiraAt) != null && Got(mira, AriaAt) != null, 8000, Watch));

            // Waiting in a duty.
            aria.Config.Paused = "in a duty";
            aria.PairingTick();
            Check("everyone: in a duty there are none, and the mark is taken back", !aria.Pairing.EveryoneOn && aria.Pairing.LightsHere.Count == 0
                && UntilAll(all, () => box.Peek(MailKind.Meet, PairCrypto.Open(aria.Identity)) is [0] && mira.Deformer.Links.Count == 0, 8000, Watch));
            aria.Config.Paused = string.Empty;
            Check("everyone: and after it they are back", UntilAll(all, () => Got(aria, MiraAt) != null && Got(mira, AriaAt) != null, 8000, Watch));

            // A real pair is one, whatever stage both are on.
            aria.Target = aria.Players.First(player => player.Name == "Mira Sol");
            mira.Target = mira.Players.First(player => player.Name == "Aria Vale");
            Check("everyone: a light pair can still be asked to pair for real, and then is one", aria.Pairing.CanAsk(aria.Target.Value, out _) && Pair(aria, mira)
                && UntilAll(all, () => TrustOf(aria, MiraAt) == Trust.Pair && TrustOf(mira, AriaAt) == Trust.Pair && Got(aria, MiraAt) is { Adult: true }, 8000));
            Check("everyone: and no light one beside it", !aria.Pairing.IsLight(mira.Identity) && aria.Pairing.IsPaired(mira.Identity) && aria.Pairing.LightsHere.Count == 0);
            aria.Pairing.Remove(aria.Config.Links!.Single());
            mira.Pairing.Remove(mira.Config.Links!.Single());
            LiveAll(all, 1500);
            Check("everyone: a pair the user removed is kept away: they do not come back by themselves, though both are on Everyone and near",
                aria.Pairing.LightsHere.Count == 0 && mira.Pairing.LightsHere.Count == 0 && aria.Pairing.KeptAway is [{ Why: KeptWhy.Removed } gone] && gone.Identity == mira.Identity && gone.World == FakeGame.HomeWorldName);
            aria.Pairing.LetBack(mira.Identity);
            LiveAll(all, 1200);
            Check("everyone: let back by one of the two only, nothing goes between them, as the other one still keeps them away", aria.Pairing.KeptAway.Count == 0 && mira.Pairing.LightsHere.Count == 0 && aria.Deformer.Links.Count == 0 && mira.Deformer.Links.Count == 0);
            mira.Pairing.LetBack();
            Check("everyone: let back on both sides they are light pairs again", UntilAll(all, () => TrustOf(aria, MiraAt) == Trust.Stranger && TrustOf(mira, AriaAt) == Trust.Stranger, 8000));

            aria.Pairing.SetStage(PairStage.AutoAsk);
            var requested = false;
            void Asks() => requested |= all.Any(game => game.Pairing.Requests.Count > 0 || game.Pairing.Session != null);

            // Two who are a real pair, and one ends it: on the other one's list it stays, and yet Everyone goes on between them, without a request. Off for a moment, as the main switch, is no end.
            foreach (var game in all)
                game.Pairing.SetStage(PairStage.ByHand);
            LiveAll(all, 700, Asks);
            var secret = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            aria.Config.Links = [new PairLink { Identity = mira.Identity, Name = "Mira Sol", World = FakeGame.HomeWorldName, Mine = aria.Identity, Secret = secret }];
            mira.Config.Links = [new PairLink { Identity = aria.Identity, Name = "Aria Vale", World = FakeGame.HomeWorldName, Mine = mira.Identity, Secret = secret }];
            foreach (var game in new[] { aria, mira })
                game.Pairing.SetStage(PairStage.Everyone);
            var paired = UntilAll(all, () => TrustOf(aria, MiraAt) == Trust.Pair && TrustOf(mira, AriaAt) == Trust.Pair, 8000, Asks);
            aria.Config.Enabled = false;
            LiveAll(all, 2500, Asks);
            var stays = mira.Pairing.LightsHere.Count == 0 && aria.Pairing.LightsHere.Count == 0;
            aria.Config.Enabled = true;
            Check($"everyone: a real pair is one on Everyone too, also while one of the two has Entwine off ({paired}, {stays})", paired && stays && UntilAll(all, () => TrustOf(mira, AriaAt) == Trust.Pair && Got(mira, AriaAt) != null, 8000, Asks));

            // Removed by a slip, and taken back: the very same pair goes on, on both screens.
            var slip = aria.Config.Links![0];
            aria.Pairing.Remove(slip);
            LiveAll(all, 600, Asks);
            var again = aria.Pairing.PutBack(slip) && aria.Pairing.KeptAway.Count == 0 && ReferenceEquals(aria.Config.Links!.Single(), slip) && !aria.Pairing.PutBack(slip);
            Check($"everyone: a removed pair put back is the same pair again on both screens, and nobody is asked ({again})", again && !requested
                && UntilAll(all, () => TrustOf(aria, MiraAt) == Trust.Pair && TrustOf(mira, AriaAt) == Trust.Pair && Got(aria, MiraAt) != null && Got(mira, AriaAt) is { Adult: true }, 8000, Asks));

            aria.Pairing.Remove(aria.Config.Links![0]);
            LiveAll(all, 1200, Asks);
            Check("everyone: one ends a real pair, and is not given the other one by Everyone right after", aria.Pairing.LightsHere.Count == 0 && aria.Deformer.Links.Count == 0 && !requested);
            aria.Pairing.LetBack(mira.Identity);
            var goes = UntilAll(all, () => Got(aria, MiraAt) != null && Got(mira, AriaAt) != null && TrustOf(aria, MiraAt) is Trust.Stranger or Trust.Light && TrustOf(mira, AriaAt) is Trust.Stranger or Trust.Light, 8000, Asks);
            LiveAll(all, 1200, Asks);
            var ended = mira.Config.Links is [var left] && mira.Pairing.StatusOf(left).Received is { Length: 0 };
            Check($"everyone: one ends a real pair, the other one still has it on the list: without a request the two go on through Everyone, on both screens ({goes}), and it stays so; on that list it reads as ended ({ended})",
                goes && !requested && ended && mira.Pairing.NamesHere is ["Aria Vale"] && mira.Pairing.LightsHere is [_] && aria.Pairing.LightsHere is [_] && Got(mira, AriaAt) != null && Got(aria, MiraAt) != null);

            // A new real pair between the two takes its place again.
            secret = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            aria.Config.Links = [new PairLink { Identity = mira.Identity, Name = "Mira Sol", World = FakeGame.HomeWorldName, Mine = aria.Identity, Secret = secret }];
            mira.Config.Links = [new PairLink { Identity = aria.Identity, Name = "Aria Vale", World = FakeGame.HomeWorldName, Mine = mira.Identity, Secret = secret }];
            Check("everyone: paired for real again, that is what counts on both screens", UntilAll(all, () => TrustOf(aria, MiraAt) == Trust.Pair && TrustOf(mira, AriaAt) == Trust.Pair && aria.Pairing.LightsHere.Count == 0 && mira.Pairing.LightsHere.Count == 0, 8000, Asks));
            (aria.Config.Links, mira.Config.Links) = ([], []);
            UntilAll(all, () => aria.Pairing.LightsHere is [_] && mira.Pairing.LightsHere is [_] && Got(mira, AriaAt) != null, 8000);

            // The same two through a sync plugin as well: Auto-ask goes on underneath, and asks nobody about whom Everyone has. About somebody who is on Auto-ask only it does.
            requested = false;
            foreach (var (game, at) in new[] { (aria, MiraAt), (mira, AriaAt), (nym, AriaAtNym) })
                game.SyncPlugins[Lightless] = () => game.Players.Where(player => player.ObjectIndex == at || (game == aria && player.ObjectIndex == NymAt)).Select(player => player.Address).ToList();
            foreach (var game in new[] { aria, mira })
                game.Pairing.SetStage(PairStage.ByHand);
            LiveAll(all, 700);
            foreach (var game in new[] { aria, mira })
                game.Pairing.SetStage(PairStage.Everyone);
            var quiet = UntilAll(all, () => aria.Pairing.LightsHere is [_] && mira.Pairing.LightsHere is [_] && Got(mira, AriaAt) != null, 8000, Asks);
            LiveAll(all, 2500, Asks);
            Check($"everyone: nobody is asked about somebody Everyone has, though a sync plugin syncs the two ({quiet}, asked {requested})", quiet && !requested);

            // Sent away from Everyone, nobody asks about them through the sync plugin either: it is one list.
            aria.Pairing.KeepAway(mira.Identity, KeptWhy.SentAway);
            LiveAll(all, 2500, Asks);
            Check($"everyone: somebody sent away is not asked about through a sync plugin instead (asked {requested})", !requested && aria.Pairing.LightsHere.Count == 0 && aria.Config.AutoPairSkip!.Contains(mira.Identity));
            aria.Pairing.LetBack(mira.Identity);
            UntilAll(all, () => aria.Pairing.LightsHere is [_] && mira.Pairing.LightsHere is [_], 8000, Asks);
            nym.Pairing.SetStage(PairStage.AutoAsk);
            Check("everyone: about one who is on Auto-ask only the user is asked as ever", UntilAll(all, () => aria.Pairing.Requests.Exists(request => request.Auto && request.Identity == nym.Identity) || nym.Pairing.Requests.Exists(request => request.Auto && request.Identity == aria.Identity), 8000));
            nym.Pairing.SetStage(PairStage.ByHand);

            aria.Pairing.SetStage(PairStage.AutoAsk);
            aria.PairingTick();
            Check("everyone: a stage lower they are gone at once here, and soon there", aria.Deformer.Links.Count == 0 && aria.Pairing.LightsHere.Count == 0 && UntilAll(all, () => mira.Deformer.Links.Count == 0, 8000));
            Check("everyone: stages and switches agree", aria.Config is { Stage: PairStage.AutoAsk, Everyone: false, AutoPair: true, PairingEnabled: true });
            foreach (var game in all)
                game.Pairing.Dispose();
        }
        finally
        {
            (Entwine.Pairing.Strangers.LookEvery, Entwine.Pairing.Strangers.MarkEvery, PairSync.LightSettleFor, PairSync.LightEvery) = (look, mark, settle, light);
        }
    }
}
