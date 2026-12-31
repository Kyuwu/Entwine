using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> "What pairs get" with two whole plugins: what the page says on one screen is what the other plugin has, thing by thing, on and off. </summary>
internal static partial class PairingChecks
{
    private const int BesideAt = 14;

    /// <summary> What the page of this plugin says of a pair, freshly made. </summary>
    private static PairCard CardOf(FakeGame game, string pair)
    {
        typeof(PairService).GetField("reportAt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(game.Pairing, BoxNotes.Never);
        return game.Pairing.Report().Pairs.FirstOrDefault(card => card.Name == pair) ?? new PairCard(string.Empty);
    }

    private static string Says(PairLine line) => $"{line.Name}: to {line.To.State} \"{line.To.Word}\"{(line.To.Why.Length > 0 ? $" ({line.To.Why})" : string.Empty)}, from {line.From.State} \"{line.From.Word}\"{(line.From.Why.Length > 0 ? $" ({line.From.Why})" : string.Empty)}";

    /// <summary> Another pair standing beside the two, made up but for their boxes: <paramref name="knows"/> as their Entwine would say it. </summary>
    private static Body Beside(FakeGame game, string name, int at, Vector3 where, List<FakeCharacter> bodies, bool adult = true, ToolsWire.Knows knows = ToolsWire.ThisBuild)
    {
        var link = game.Paired(name, FakeGame.HomeWorld, FakeGame.HomeWorldName);
        var setup = CharacterSetup.CreateOpen(name);
        setup.Sanitize();
        var (secret, identity) = (link.SecretBytes()!, link.Identity);
        var address = PairCrypto.BoxAddress(secret, identity);
        game.Mailbox.Plant(MailKind.Box, address, PairCrypto.Seal(secret, identity, address,
            new BoxContent(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), identity, ShareCode.EncodeForPairs(setup, adult), Knows: knows)));
        game.Player(name, at);
        var character = FakeCharacter.WithSockets(where, 180f);
        bodies.Add(character);
        var body = game.Add(name, character, SetupSource.None);
        game.Seat(body, at, (ulong)(1000 + at));
        return body;
    }

    /// <summary> <paramref name="shoot"/>: takes a picture of the page at a moment worth one; the checks alone do without. <paramref name="two"/>: the long part with two plugins too. </summary>
    public static int RunPairsGet(Action<string, FakeGame>? shoot = null, bool two = true)
    {
        var (passedBefore, failedBefore) = (passed, failed);
        var (pause, round, fetch, settle, away) = (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor);
        PairingSession.Pause = TimeSpan.FromMilliseconds(15);
        PairService.RoundEvery = TimeSpan.FromMilliseconds(20);
        PairSync.FetchEvery = TimeSpan.FromMilliseconds(60);
        PairSync.SettleFor = TimeSpan.FromMilliseconds(20);
        PairSync.AwaySettleFor = TimeSpan.FromMilliseconds(40);
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        try
        {
            if (two)
                PairsGetScenario(shoot);
            PairsGetNear(shoot);
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor) = (pause, round, fetch, settle, away);
            Theme.Snap(Palette.Entwine);
            Theme.Snap(true);
        }

        Console.WriteLine($"what pairs get, whole plugin: {passed - passedBefore} passed, {failed - failedBefore} failed");
        return failed - failedBefore;
    }

    /// <summary> Who is on the page: nobody near, a pair with an older Entwine, and three pairs with two strangers beside them. </summary>
    private static void PairsGetNear(Action<string, FakeGame>? shoot)
    {
        const string Brio = "Brio Two";
        var game = new FakeGame();
        var bodies = new List<FakeCharacter>();
        try
        {
            game.LogIn("Aria Vale");
            (game.Mailbox.Live, game.Mailbox.Clock) = (true, () => Environment.TickCount64);
            (game.Config.Enabled, game.Config.PairingEnabled, game.Config.HandsEnabled, game.Config.DebugSetups, game.Config.AdultContent) = (true, true, true, false, false);
            game.Config.SetupFor("Aria Vale").Hugs = false;
            var mine = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            bodies.Add(mine);
            var aria = game.Add("Aria Vale", mine, SetupSource.Mine);
            game.Seat(aria, 0, 1);

            var hold = 0;
            bool Until(Func<bool> done, int milliseconds)
            {
                var end = Environment.TickCount64 + milliseconds;
                for (var frame = 0; Environment.TickCount64 < end; frame++)
                {
                    if (frame % 12 == 0)
                    {
                        game.PairingTick();
                        game.AssignFromLinks();
                    }

                    if (hold > 0)
                        game.Deformer.HoldOn(aria.Member, true, hold, Vector2.Zero, Vector3.Zero);
                    game.Pairing.Tick();
                    game.Frame();
                    if (done())
                        return true;
                    System.Threading.Thread.Sleep(12);
                }

                return done();
            }

            void Stands(string name, float far)
            {
                var player = game.Player(name, BesideAt + 3 + game.Players.Count);
                game.Players[^1] = player with { Distance = far };
            }

            game.Paired("Kio Aster", 56, "Lich");
            game.Paired("Mira Sol", 42, "Phoenix");
            Until(() => false, 300);
            CardOf(game, Brio);
            var report = game.Pairing.Report();
            Check($"what pairs get: with none of the pairs near nobody is on the page, and it says who is not in sight (\"{report.Away}\")",
                report is { Pairs.Count: 0, Trouble.Length: 0, Strangers.Length: 0, Away: "Not in sight, so they only get your setup: Kio Aster, Mira Sol." });
            shoot?.Invoke("nobody", game);

            // Their setup box says nothing of what their Entwine knows, as one from before 1.9 writes it.
            var brio = Beside(game, Brio, BesideAt, new Vector3(0.05f, 0f, 0.55f), bodies, adult: false, knows: ToolsWire.Knows.None);
            Until(() => brio.Member.Source == SetupSource.Pair, 5000);
            game.Deformer.AskAct(aria.Member, true, brio.Member, "Left shoulder", ActKind.Hold, hold = 900, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
            var tools = game.Plugin.Tools;
            tools.ViewOf(tools.Who(Brio)).LineUp.Toggle!();
            var near = Until(() => CardOf(game, Brio) is var card && card[PairThing.SyncAdjust].To.State == WayState.Went && card[PairThing.HandsOnEachOther].To.State == WayState.Went, 4000);
            var older = CardOf(game, Brio);
            var words = Says(older[PairThing.SyncAdjust]);
            Check($"what pairs get: a pair with an older Entwine is told apart, and what it lacks (\"{older.Entwine}\"); a hand and Adjust near go there all the same ({words})",
                near && older is { Older: true, Connected: true, Entwine: "Older Entwine: no animations together" });
            tools.Place(tools.Who(Brio), new LineUpOffset(2.4f, 0f, 0f, 180f), done: true);
            var maybe = Until(() => CardOf(game, Brio)[PairThing.SyncAdjust].To is { State: WayState.Went, Why: "Their Entwine shows it this far apart from 1.8.1 on." }, 4000);

            // Their first word of it, as 1.8 writes it: nothing of the one who does not move.
            var link = game.Config.Links!.Single(l => l.Name == Brio);
            var (secret, address) = (link.SecretBytes()!, PairCrypto.LiveAddress(link.SecretBytes()!, link.Identity));
            var box = new byte[PairCrypto.LiveBytes];
            BitConverter.TryWriteBytes(box, 4711ul);
            BitConverter.TryWriteBytes(box.AsSpan(8), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            box[16] = 1;
            LineUpWire.Write(box.AsSpan(17, 30), new LineUpShared(1, false, default, true));
            ToolsWire.WriteTail(box, ToolsWire.Knows.Sync | ToolsWire.Knows.LineUp);
            game.Mailbox.Plant(MailKind.Live, address, PairCrypto.SealLive(secret, link.Identity, address, box));
            var far = Until(() => CardOf(game, Brio) is { Entwine: "Older Entwine: no animations, Adjust only near" } card
                                  && card[PairThing.SyncAdjust].To is { State: WayState.Not, Word: "not shown", Why: "Further apart than their Entwine can show." }, 4000);
            Check($"what pairs get: Adjust far off says from which Entwine on it shows, and once theirs said a word of it that theirs cannot ({maybe}, {Says(CardOf(game, Brio)[PairThing.SyncAdjust])})", maybe && far);

            tools.Place(tools.Who(Brio), new LineUpOffset(0.55f, 0f, 0f, 180f), done: true);
            game.Deformer.LetGo(aria.Member, true, hold);
            PartTemplates.Set(game.Config.SetupFor("Aria Vale"), PartTemplates.Waist, true);
            game.Config.ActsOnSelf = true;
            Until(() => false, 600);
            game.Deformer.AskAct(aria.Member, true, aria.Member, "Right side of the waist", ActKind.Hold, hold = 902, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
            var self = Until(() => CardOf(game, Brio)[PairThing.HandsOnSelf].To is { State: WayState.Went, Why: "Their Entwine shows it from 1.8.1 on, where others may touch you." }, 4000);
            Check($"what pairs get: a hand on her own body says from which Entwine on it shows there ({Says(CardOf(game, Brio)[PairThing.HandsOnSelf])})", self);

            // The place closed to others while her hand is there: 1.8.1 has none that did not come with the setup.
            PartTemplates.SetOffered(game.Config.SetupFor("Aria Vale"), PartTemplates.Waist, false);
            var closed = Until(() => CardOf(game, Brio)[PairThing.HandsOnSelf].To is { State: WayState.Not, Word: "not shown", Why: "Their Entwine shows it only where others may touch you." }, 4000);
            Check($"what pairs get: with that place closed to others it does not show there, and the page says so ({Says(CardOf(game, Brio)[PairThing.HandsOnSelf])})", closed);
            tools.Place(tools.Who(Brio), new LineUpOffset(2.4f, 0f, 0f, 180f), done: true);
            Until(() => false, 600);
            shoot?.Invoke("older", game);
            tools.ViewOf(tools.Who(Brio)).LineUp.Toggle!();

            Beside(game, "Nym Tavi", BesideAt + 1, new Vector3(1.3f, 0f, 0.4f), bodies, adult: false);
            Beside(game, "Tali Moon", BesideAt + 2, new Vector3(-1.2f, 0f, 0.9f), bodies, adult: false);
            foreach (var (stranger, distance) in new[] { ("Zoe Far", 30f), ("Juno Westlake", 3f), ("Cleo Marsh", 2f), ("Abel North", 40f), ("Mio Reed", 4f) })
                Stands(stranger, distance);
            game.Deformer.AskAct(aria.Member, true, brio.Member, "Left shoulder", ActKind.Hold, hold = 901, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
            var three = Until(() => game.Pairing.Report() is { Pairs.Count: 3 } now && now.Pairs.All(card => card.Connected) && CardOf(game, "Nym Tavi")[PairThing.HandsOnOthers].To.State == WayState.Went, 6000);
            Until(() => false, 800);
            report = game.Pairing.Report();
            Check($"what pairs get: three pairs by name, each with what goes to them, and the strangers in one line ({string.Join(", ", report.Pairs.Select(card => card.Name))}; \"{report.Strangers}\")",
                three && report.Pairs.Select(card => card.Name).SequenceEqual([Brio, "Nym Tavi", "Tali Moon"]) && report.Strangers == "Not paired, so nothing of Entwine goes to them: Cleo Marsh, Juno Westlake, Mio Reed and 2 more.");
            shoot?.Invoke("many", game);

            // Asked for an animation in which the two are set apart by hand. The first builds that play together say nothing of that in their boxes: there it shows as it was made.
            var nym = game.Pairing.Anims.Pals.First(p => p.Name == "Nym Tavi");
            var asks = game.Pairing.Anims.Ask(nym, Shots.PairParcel("Soft Hug"), new LineUpOffset(0.2f, 0f, 0f, 0f))
                       && Until(() => CardOf(game, "Nym Tavi") is var card && card[PairThing.Animation].To.Word == "asked" && card[PairThing.SyncAdjust] is { Name: "Adjust", To.State: WayState.Went }, 5000);
            link = game.Config.Links!.Single(l => l.Name == "Nym Tavi");
            (secret, address) = (link.SecretBytes()!, PairCrypto.LiveAddress(link.SecretBytes()!, link.Identity));
            void Hears(LineUpOffset? apart)
            {
                box = new byte[PairCrypto.LiveBytes];
                BitConverter.TryWriteBytes(box, 4712ul);
                BitConverter.TryWriteBytes(box.AsSpan(8), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                box[16] = 1;
                AnimWire.Write(box.AsSpan(17, 30), new AnimShared(0, Answers: 1, Reply: AnimReply.Heard, Apart: apart), Environment.TickCount64);
                ToolsWire.WriteTail(box, ToolsWire.ThisBuild);
                game.Mailbox.Plant(MailKind.Live, address, PairCrypto.SealLive(secret, link.Identity, address, box));
            }

            Hears(LineUpOffset.Zero);
            var knows = Until(() => CardOf(game, "Nym Tavi").Heard == "now", 3000) && CardOf(game, "Nym Tavi")[PairThing.SyncAdjust].To.State == WayState.Went;
            Hears(null);
            var plain = Until(() => CardOf(game, "Nym Tavi")[PairThing.SyncAdjust].To is { State: WayState.Not, Word: "not shown", Why: "Their Entwine does not show Adjust in an animation." }, 3000);
            Check($"what pairs get: how the two are set apart goes with an animation that is asked for; an Entwine that says nothing of it does not show it, and the page says so ({asks}, {knows}, {Says(CardOf(game, "Nym Tavi")[PairThing.SyncAdjust])})", asks && knows && plain);
            game.Pairing.Anims.TakeBack();

            // Cum of a moment ago, told to those who were there: somebody who comes after it missed nothing that is stuck.
            game.Config.AdultContent = true;
            var live = (PairLive)typeof(PairService).GetField("live", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(game.Pairing)!;
            live.SayCum(new Cum.CumNews(5, 0, 33, Cum.CumWhat.Shot, 1));
            var told = Until(() => CardOf(game, "Nym Tavi")[PairThing.Cum].To is { State: WayState.Not, Why: "Adult content is off on their side." }, 4000);

            // A body that takes no part in it has nothing of it on its card, not by name either; and with the user's own such a one nobody has.
            bool Named(string name) => CardOf(game, name) is { } card && (card[PairThing.Cum].On || card[PairThing.Intimate].On || card.Quiet.Contains("intimate", StringComparison.Ordinal) || card.Quiet.Contains("cum", StringComparison.Ordinal));
            var tali = game.Bodies.First(body => body.Name == "Tali Moon").Member.Runtime;
            tali.NoAdult = true;
            var (small, big) = (Named("Tali Moon"), Named("Nym Tavi"));
            (tali.NoAdult, aria.Member.Runtime.NoAdult) = (false, true);
            var (none, nobody) = (Named("Tali Moon"), Named("Nym Tavi"));
            aria.Member.Runtime.NoAdult = false;
            Check($"what pairs get: the card of a body that takes no part in it names nothing for adults ({small}, another one's does: {big}), and no card does for a user with such a body ({none}, {nobody})", !small && big && !none && !nobody);

            // An animation with one of the first that play together: their record says nothing of how the two are set apart, so there they are as the animation has them.
            var (first, anims) = (game.Config.Links!.Single(l => l.Name == "Nym Tavi"), game.Pairing.Anims);
            var asked = Until(() => anims.Pals.Any(p => p.Name == first.Name), 3000) && anims.Ask(anims.Pals.First(p => p.Name == first.Name), Shots.PairParcel("Soft Hug"), new LineUpOffset(0.1f, 0f, 0f, 0f));
            var bare = Until(() =>
            {
                live.Look(first.Identity, out var look);
                if (look.AnimTo is { } said)
                {
                    BitConverter.TryWriteBytes(box, 4712ul);
                    BitConverter.TryWriteBytes(box.AsSpan(8), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    AnimWire.Write(box.AsSpan(17, 30), new AnimShared(Math.Max(said.Asks, said.Plays), Turn: 1, Leads: true, Beat: new AnimBeat(0, 0.0, 1f)), 0);
                    ToolsWire.WriteTail(box, ToolsWire.ThisBuild);
                    var (theirs, at) = (first.SecretBytes()!, PairCrypto.LiveAddress(first.SecretBytes()!, first.Identity));
                    game.Mailbox.Plant(MailKind.Live, at, PairCrypto.SealLive(theirs, first.Identity, at, box));
                }

                return CardOf(game, first.Name)[PairThing.SyncAdjust].To is { State: WayState.Not, Word: "not shown", Why: "Their Entwine does not show Adjust in an animation." };
            }, 6000);
            Check($"what pairs get: with a pair whose Entwine plays animations but knows nothing of Adjust in one the page says so ({asked}, {Says(CardOf(game, first.Name)[PairThing.SyncAdjust])}; {Says(CardOf(game, first.Name)[PairThing.Animation])})", asked && bare);
            anims.Stop();
            Until(() => false, 3500);
            var links = new[] { "Ria Snow", "Sol Baker", "Tess Winterbourne", "Una Vale", "Vic Moor", "Wyn Thorne" };
            foreach (var name in links)
            {
                game.Paired(name, FakeGame.HomeWorld, FakeGame.HomeWorldName, CharacterSetup.CreateOpen(name));
                Stands(name, 6f + game.Players.Count);
            }

            var eight = Until(() => game.Pairing.Report() is { Pairs.Count: 8 } now && now.Pairs.All(card => card.Connected), 6000);
            var wrong = 0;
            Until(() =>
            {
                wrong += game.Pairing.Report().Pairs.Count(card => links.Contains(card.Name) && card[PairThing.Cum].To.State != WayState.Quiet) + (game.Pairing.Report().Pairs.Count == 8 ? 0 : 1);
                return false;
            }, 2500);
            report = game.Pairing.Report();
            Check($"what pairs get: of nine close by the eight nearest are listed and the ninth is named ({report.Pairs.Count}; \"{report.More}\"); who came after the cum has nothing of it that did not arrive ({told}, {wrong} times)",
                eight && report.Pairs.All(card => card.Name != "Wyn Thorne") && report.More == "Further off, so not listed: Wyn Thorne." && told && wrong == 0);
            shoot?.Invoke("crowd", game);

            game.Mailbox.Reachable = false;
            var dead = Until(() => game.Pairing.Report().Trouble.StartsWith("The Entwine server does not answer", StringComparison.Ordinal) && CardOf(game, Brio).Standing == "no server", 9000);
            Check("what pairs get: with a mailbox that does not answer the page says that first, and nobody is connected", dead);
        }
        finally
        {
            game.Pairing.Dispose();
            foreach (var body in bodies)
                body.Dispose();
        }
    }

    private static void PairsGetScenario(Action<string, FakeGame>? shoot)
    {
        const string Aria = "Aria Vale", Mira = "Mira Sol", Brio = "Brio Two";
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        var extra = new List<FakeCharacter>();
        var log = new List<string>();
        void Hear(string line)
        {
            lock (log)
                log.Add(line);
        }

        bool Logged(string text, int from)
        {
            lock (log)
                return log.Skip(from).Any(line => line.Contains(text, StringComparison.Ordinal));
        }

        PairLine Hers(PairThing thing) => CardOf(aria, Mira)[thing];
        PairLine There(PairThing thing) => CardOf(mira, Aria)[thing];
        bool Quiet(PairThing thing) => !Hers(thing).On && !There(thing).On;

        // Both pages say it got there, and the other plugin has it; or both say nothing of it, and it has not.
        bool Arrived(PairThing thing, bool truth) => Hers(thing).To.State == WayState.Went && There(thing).From.State == WayState.Went && truth;
        void Say(string what, bool on, bool off, PairThing thing, string onWords)
            => Check($"what pairs get: {what}: on, both pages say so and the other plugin has it ({onWords}); off, neither does ({Says(Hers(thing))}; there {Says(There(thing))})", on && off);

        // Something of Aria's that is kept up every frame until it is let go.
        Action? keeps = null;
        two.BeforeFrame = game =>
        {
            if (ReferenceEquals(game, aria))
                keeps?.Invoke();
        };
        FileLog.Heard += Hear;
        try
        {
            foreach (var game in new[] { aria, mira })
            {
                (game.Config.AdultContent, game.Config.IntimateMode, game.Config.CumEnabled, game.StepsCum, game.Config.ActsOnSelf) = (true, true, true, true, true);
                foreach (var part in new[] { PartTemplates.Waist, PartTemplates.Chest, PartTemplates.Shoulders })
                    PartTemplates.Set(game.Config.SetupFor(game.LocalName), part, true);
                game.Config.SetupFor(game.LocalName).Hugs = game.Config.SetupFor(game.LocalName).Kiss = false;
            }

            aria.Config.PairingEnabled = mira.Config.PairingEnabled = false;
            two.Live(50);
            Check("what pairs get: with pairing off the page says that nothing goes to anybody, and nobody is on it", aria.Pairing.Report() is { Pairs.Count: 0, Trouble: "Pairing is off: nothing goes to anybody." });
            aria.Config.PairingEnabled = mira.Config.PairingEnabled = true;
            two.Live(300);
            Check("what pairs get: with it on and no pairs it says so", CardOf(aria, Mira).Name.Length == 0 && aria.Pairing.Report().Trouble == "You have no pairs: nothing goes to anybody.");

            var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
            var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000);
            two.Live(500);

            var (card, theirs) = (CardOf(aria, Mira), CardOf(mira, Aria));
            Check($"what pairs get: paired, each has the other on it, connected, with an Entwine as new; the setups are in use on both sides and both pages say so ({Says(card[PairThing.Setup])}; {card.Standing}, {card.Entwine})",
                ready && card is { Connected: true, Older: false, Entwine: "Entwine as new as yours" } && theirs.Connected && Arrived(PairThing.Setup, mira.Deformer.HoldsLink(AriaAt, aria.Deformer.LocalCodeForLinks()))
                && There(PairThing.Setup).To.State == WayState.Went && Hers(PairThing.Setup).From.State == WayState.Went);
            Check($"what pairs get: and nothing else is on, which is one line (\"{card.Quiet}\")", card.Lines.Skip(1).All(line => !line.On) && theirs.Lines.Skip(1).All(line => !line.On) && card.Quiet == "Nothing else goes now.");
            shoot?.Invoke("quiet", aria);

            // ---- companions ----
            var lina = new SharedCompanion { Name = "Lina Faye", CopyOfOwner = true };
            aria.Pairing.CompanionsOut = () => CompanionShare.Encode([lina], DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            var on = two.Until(() => Arrived(PairThing.Companions, mira.Pairing.Owners.Any(owner => owner.Name == Aria)), 4000);
            var words = Says(Hers(PairThing.Companions));
            aria.Pairing.LooksOut = () => [Convert.ToHexString(RandomNumberGenerator.GetBytes(6000))];
            var plainLook = two.Until(() => Hers(PairThing.Companions).To is { State: WayState.Not, Word: "in part", Why: "The exact look of one did not get there: they see a plain one." }, 4000);
            aria.Pairing.LooksOut = null;
            Check($"what pairs get: with a companion's exact look too big for its box the page says they see a plain one, and no longer without it ({plainLook})", plainLook && two.Until(() => Hers(PairThing.Companions).To.State == WayState.Went, 3000));
            aria.Pairing.CompanionsOut = () => string.Empty;
            Say("companions", on, two.Until(() => Quiet(PairThing.Companions) && mira.Pairing.Owners.Count == 0, 4000), PairThing.Companions, words);

            // ---- hands ----
            var (hers, seen) = (two.AriaHers.Member, two.MiraAria.Member);
            var serial = 5000;
            HandState Hand(SceneMember of, bool right) => of.Runtime.Hands.First(hand => hand.Standard && hand.IsRight == right);
            void HoldOn(SceneMember target, bool right, string place)
            {
                var id = ++serial;
                aria.Deformer.AskAct(hers, right, target, place, ActKind.Hold, id, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
                keeps = () => aria.Deformer.HoldOn(hers, right, id, Vector2.Zero, Vector3.Zero);
            }

            void LetGo(bool right)
            {
                keeps = null;
                aria.Deformer.LetGo(hers, right, serial);
            }

            bool HoldsThere(Func<ActRun, bool> what) => seen.Runtime.Limbs.Any(hand => hand.Act is { Kind: ActKind.Hold, Phase: not ActPhase.Return } act && what(act));
            void Step(float ahead)
            {
                two.AriaMira.Character.Place(new Vector3(0f, 0f, ahead), 180f, 1f);
                two.MiraHers.Character.Place(new Vector3(0f, 0f, ahead), 180f, 1f);
            }

            Step(0.55f);
            HoldOn(two.AriaMira.Member, true, "Left shoulder");
            on = two.Until(() => Arrived(PairThing.HandsOnEachOther, HoldsThere(act => ReferenceEquals(act.Target, two.MiraHers.Member.Runtime))), 4000);
            words = Says(Hers(PairThing.HandsOnEachOther));

            // On Mira's screen the two stand further apart than on Aria's, as after a step the other one's game has not heard of.
            const string Further = "Out of reach on your screen: they may stand a little differently there.";
            two.MiraHers.Character.Place(new Vector3(0f, 0f, 2.5f), 180f, 1f);
            var slipped = two.Until(() => There(PairThing.HandsOnEachOther).From is { State: WayState.Not, Word: "not shown", Why: Further }, 5000);
            Check($"what pairs get: a hand that comes off there because the two stand further apart is said to be out of reach there ({Says(There(PairThing.HandsOnEachOther))})", slipped && !HoldsThere(_ => true));
            LetGo(true);
            Say("a hand on them", on, two.Until(() => Quiet(PairThing.HandsOnEachOther) && !HoldsThere(_ => true), 6000), PairThing.HandsOnEachOther, words);
            aria.Deformer.AskAct(hers, true, two.AriaMira.Member, "Left shoulder", ActKind.Tap, ++serial, Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero);
            var missed = two.Until(() => There(PairThing.HandsOnEachOther).From is { State: WayState.Not, Why: Further or "It took too long to get here." }, 3000);
            Check($"what pairs get: and a pet that is out of reach there is not called shown ({Says(There(PairThing.HandsOnEachOther))})", missed);
            Step(1.5f);

            HoldOn(hers, true, "Right side of the chest");
            on = two.Until(() => Arrived(PairThing.HandsOnSelf, HoldsThere(act => ReferenceEquals(act.Target, seen.Runtime))), 4000);
            words = Says(Hers(PairThing.HandsOnSelf));

            // One more pair close by, with adult content off: their Entwine does not show that, and their setup says so.
            Beside(aria, Brio, BesideAt, new Vector3(-1.4f, 0f, 0.6f), extra, adult: false);
            var off = two.Until(() => CardOf(aria, Brio)[PairThing.HandsOnSelf].To is { State: WayState.Not, Word: "not shown", Why: "Adult content is off on their side." }, 5000);
            Check($"what pairs get: with a pair whose adult content is off it was sent all the same, and does not show there ({Says(CardOf(aria, Brio)[PairThing.HandsOnSelf])})", off && Hers(PairThing.HandsOnSelf).To.State == WayState.Went);
            two.Live(400);
            shoot?.Invoke("chest", aria);
            var (chest, both) = (keeps!, ++serial);
            aria.Deformer.AskAct(hers, false, hers, "Left side of the waist", ActKind.Hold, both, Vector2.Zero, 0f, Vector2.Zero, Vector3.Zero);
            keeps = () =>
            {
                chest();
                aria.Deformer.HoldOn(hers, false, both, Vector2.Zero, Vector3.Zero);
            };
            var inPart = two.Until(() => CardOf(aria, Brio)[PairThing.HandsOnSelf].To is { State: WayState.Not, Word: "in part", Why: "Adult content is off on their side." }, 4000);
            Check($"what pairs get: with her other hand on her waist one of the two shows there, and the page says in part ({Says(CardOf(aria, Brio)[PairThing.HandsOnSelf])}); with Mira both do", inPart && Hers(PairThing.HandsOnSelf).To.State == WayState.Went);
            aria.Deformer.LetGo(hers, false, both);
            serial--;
            LetGo(true);
            Say("a hand on her own chest", on, two.Until(() => Quiet(PairThing.HandsOnSelf) && !HoldsThere(_ => true), 6000), PairThing.HandsOnSelf, words);

            // The same with Mira's off for real: her plugin does not show it, and both pages say why.
            mira.Config.AdultContent = false;
            two.Live(600);
            HoldOn(hers, true, "Right side of the chest");
            var why = two.Until(() => Hers(PairThing.HandsOnSelf).To is { State: WayState.Not, Why: "Adult content is off on their side." }
                                      && There(PairThing.HandsOnSelf).From is { State: WayState.Not, Why: "Adult content is off on your side." }, 6000);
            Check($"what pairs get: Mira switches adult content off: the hand on Aria's chest shows nowhere there, and both pages say why ({Says(Hers(PairThing.HandsOnSelf))}; there {Says(There(PairThing.HandsOnSelf))})",
                why && !HoldsThere(_ => true));
            LetGo(true);
            HoldOn(hers, false, "Left side of the waist");
            var plain = two.Until(() => Arrived(PairThing.HandsOnSelf, HoldsThere(act => ReferenceEquals(act.Target, seen.Runtime))), 5000);
            Check($"what pairs get: one on her waist does show there all the same ({Says(Hers(PairThing.HandsOnSelf))})", plain);
            Check($"what pairs get: with adult content off a page names nothing that is for adults (\"{CardOf(mira, Aria).Quiet}\")", CardOf(mira, Aria) is { } plainCard && plainCard.Quiet.StartsWith("Nothing goes now: companions", StringComparison.Ordinal)
                && !plainCard.Quiet.Contains(" cum", StringComparison.Ordinal) && !plainCard.Quiet.Contains("intimate", StringComparison.Ordinal) && plainCard.Quiet.Contains("Sync", StringComparison.Ordinal));
            LetGo(false);
            mira.Config.AdultContent = true;
            two.Until(() => Quiet(PairThing.HandsOnSelf), 6000);

            // On somebody else: Brio is Mira's pair too, so she has them, and shows it.
            var ariaBrio = aria.Deformer.Find(Brio)!;
            aria.Bodies.First(body => body.Name == Brio).Character.Place(new Vector3(0.1f, 0f, 0.5f), 180f, 1f);
            two.Until(() => ariaBrio.Source == SetupSource.Pair, 5000);
            mira.Player(Brio, BesideAt);
            two.Live(400);
            HoldOn(ariaBrio, true, "Left shoulder");
            var stranger = two.Until(() => There(PairThing.HandsOnOthers).From is { State: WayState.Not, Why: "It is on somebody who is no pair of yours, or who keeps it to themself." }, 5000);
            Check($"what pairs get: a hand on somebody whom Mira sees and has not paired with does not show there, and her page says so without a name ({Says(There(PairThing.HandsOnOthers))})", stranger && !HoldsThere(_ => true));
            LetGo(true);
            two.Until(() => Quiet(PairThing.HandsOnOthers), 6000);
            mira.Players.RemoveAll(player => player.Name == Brio);
            var miraBrio = Beside(mira, Brio, BesideAt, new Vector3(-1.4f, 0f, 0.6f), extra).Member;
            foreach (var game in new[] { aria, mira })
                game.Bodies.First(body => body.Name == Brio).Character.Place(new Vector3(0.1f, 0f, 0.5f), 180f, 1f);
            two.Until(() => ariaBrio.Source == SetupSource.Pair && miraBrio.Source == SetupSource.Pair, 5000);
            HoldOn(ariaBrio, true, "Left shoulder");
            on = two.Until(() => Arrived(PairThing.HandsOnOthers, HoldsThere(act => ReferenceEquals(act.Target, miraBrio.Runtime))), 5000);
            words = Says(Hers(PairThing.HandsOnOthers));
            var toBrio = CardOf(aria, Brio)[PairThing.HandsOnEachOther].To.State == WayState.Went;
            LetGo(true);
            Say("a hand on another pair, who has it as one on them", on && toBrio, two.Until(() => Quiet(PairThing.HandsOnOthers) && !HoldsThere(_ => true), 6000), PairThing.HandsOnOthers, words);
            foreach (var game in new[] { aria, mira })
                game.Bodies.First(body => body.Name == Brio).Character.Place(new Vector3(-1.4f, 0f, 0.6f), 180f, 1f);

            // On a thing: a low table in front of her.
            var table = new WorldPlace(two.AriaHers.Character.World(new Vector3(-0.18f, 0.8f, 0.42f)), Vector3.UnitY, Vector3.Zero);
            var put = ++serial;
            aria.Deformer.AskThing(hers, true, false, put, table);
            keeps = () => aria.Deformer.HoldOnThing(hers, true, false, put, table);
            on = two.Until(() => Arrived(PairThing.HandsOnThings, HoldsThere(act => act.World != null)), 5000);
            words = Says(Hers(PairThing.HandsOnThings));
            LetGo(true);
            Say("a hand on a thing", on, two.Until(() => Quiet(PairThing.HandsOnThings) && !HoldsThere(_ => true), 8000), PairThing.HandsOnThings, words);

            // A pet is over at once: it stays on the page for a while, with how long ago it was.
            Step(0.55f);
            void Pet() => aria.Deformer.AskAct(hers, true, two.AriaMira.Member, "Left shoulder", ActKind.Tap, ++serial, Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero);

            // It is only played when it gets there within 0.4 s, which a busy computer may not manage: then there is another.
            on = false;
            for (var tries = 0; tries < 5 && !on; tries++)
            {
                Pet();
                on = two.Until(() => Arrived(PairThing.HandsOnEachOther, seen.Runtime.Hands.Exists(hand => hand.Act is { Kind: ActKind.Tap })), 3000);
            }

            two.Live(5000);
            Check($"what pairs get: a pet stays on both pages for a while with how long ago it was ({Says(Hers(PairThing.HandsOnEachOther))}; there {Says(There(PairThing.HandsOnEachOther))})",
                on && Hers(PairThing.HandsOnEachOther).To.Word.EndsWith(" s", StringComparison.Ordinal) && There(PairThing.HandsOnEachOther).From.Word.EndsWith(" s", StringComparison.Ordinal));

            // One the mailbox was too long about does not show there, and her page says so for as long as it says that one came.
            aria.Mailbox.AgeTold = (_, age) => age + 900;
            Pet();
            var tooLate = two.Until(() => There(PairThing.HandsOnEachOther).From is { State: WayState.Not, Word: "not shown", Why: "It took too long to get here." }, 3000);
            aria.Mailbox.AgeTold = null;
            two.Live(5000);
            Check($"what pairs get: a pet that got there too late does not show there, and Mira's page says why, also a while after ({Says(There(PairThing.HandsOnEachOther))})",
                tooLate && There(PairThing.HandsOnEachOther).From is { State: WayState.Not, Why: "It took too long to get here." });

            // One that goes on for long is said once, and goes on there by itself: no word more is no reason to say that it did not arrive.
            aria.Deformer.AskAct(hers, true, two.AriaMira.Member, "Left shoulder", ActKind.Tap, ++serial, Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero, strokes: LinkEngine.PetStrokesMost);
            two.Until(() => Hers(PairThing.HandsOnEachOther).To.Word == "now", 3000);
            var (longest, wrong) = (0, 0);
            two.Until(() =>
            {
                longest += hers.Runtime.Hands.Exists(hand => hand.Act is { Kind: ActKind.Tap }) ? 1 : 0;
                wrong += Hers(PairThing.HandsOnEachOther).To.State == WayState.Went ? 0 : 1;
                return false;
            }, 9000);
            Check($"what pairs get: a long pet is there all along on her page ({longest} frames of it, {wrong} with anything else)", longest > 200 && wrong == 0);
            Step(1.5f);

            // ---- a round alone: a pair near sees it as she does ----
            aria.Command("intimate");
            two.Until(() => aria.Plugin.Intimate.State.Solo, 1500);
            HoldOn(hers, false, "Left side of the chest");
            var alone = two.Until(() => Hers(PairThing.HandsOnSelf).To.State == WayState.Went && Hers(PairThing.Intimate).To is { State: WayState.Went, Word: "watches" }
                                        && mira.Deformer.RoundsWatched == 1 && HoldsThere(_ => true), 4000);
            two.Live(1200);
            Check($"what pairs get: a round alone is seen by a pair near: her page says the hand went ({Says(Hers(PairThing.HandsOnSelf))}) and that Mira watches ({Says(Hers(PairThing.Intimate))}), "
                  + $"and the hand and the round are on Mira's screen ({mira.Deformer.RoundsWatched} round)", alone && mira.Deformer.RoundsWatched == 1 && HoldsThere(_ => true));
            shoot?.Invoke("alone", aria);
            LetGo(false);
            aria.Command("intimate off");
            two.Until(() => !aria.Plugin.Intimate.State.Active, 3000);

            // ---- Sync and Adjust ----
            var (loopsA, loopsM) = (new SyncChecks.Loops(), new SyncChecks.Loops());
            foreach (var (body, index, loops, time) in new[] { (two.AriaHers, 0, loopsA, 1.0f), (two.AriaMira, MiraAt, loopsA, 2.2f), (two.MiraHers, 0, loopsM, 3.1f), (two.MiraAria, AriaAt, loopsM, 0.4f) })
            {
                body.Member.Address = FakeGame.AddressAt(index);
                body.Member.Looping = true;
                loops.Add(body.Member.Address, time);
            }

            (aria.Plugin.Tools.LoopGame, mira.Plugin.Tools.LoopGame) = (loopsA, loopsM);
            two.Live(200);
            var (tools, from) = (aria.Plugin.Tools, log.Count);
            var buttons = tools.ViewOf(tools.Who(Mira));
            var none = Quiet(PairThing.SyncAdjust);
            buttons.Sync!();
            on = two.Until(() => Arrived(PairThing.SyncAdjust, Logged($"{Aria} pressed Sync", from)), 4000);
            Check($"what pairs get: a press of Sync is on both pages once Mira's plugin has it, and was on neither before ({Says(Hers(PairThing.SyncAdjust))})", none && on && Hers(PairThing.SyncAdjust).Name == "Sync");

            buttons = tools.ViewOf(tools.Who(Mira));
            buttons.LineUp.Toggle!();
            on = two.Until(() => Arrived(PairThing.SyncAdjust, mira.Plugin.Tools.LineUpWith(Aria) is { On: true }) && Hers(PairThing.SyncAdjust).From.State == WayState.Went, 5000);
            words = Says(Hers(PairThing.SyncAdjust));
            var named = Hers(PairThing.SyncAdjust).Name;
            tools.ViewOf(tools.Who(Mira)).LineUp.Toggle!();
            var pressGone = two.Until(() => mira.Plugin.Tools.LineUpWith(Aria) is { On: false } && Hers(PairThing.SyncAdjust).Name != "Sync and Adjust", 5000);
            Check($"what pairs get: Adjust is on both pages while it is on on both screens, and gone after ({words}; then {Says(Hers(PairThing.SyncAdjust))})", on && named == "Sync and Adjust" && pressGone);

            // ---- a round for two, a climax with its cum, and an animation asked for and played ----
            // She left the round she was in alone: with somebody in at once it does not begin again on her screen, and it does on Mira's.
            aria.Command("intimate");
            two.Until(() => aria.Plugin.Intimate.State.Solo, 1500);
            aria.Command("intimate off");
            two.Together();
            var left = two.Until(() => Hers(PairThing.Intimate).From is { State: WayState.Not, Why: "You left the round on your screen." } && !aria.Plugin.Intimate.State.Active && mira.Plugin.Intimate.State.Active, 8000);
            Check($"what pairs get: a round that only Mira's screen has shows as hers alone, and why ({Says(Hers(PairThing.Intimate))}; there {Says(There(PairThing.Intimate))})", left && Hers(PairThing.Intimate).To.State == WayState.Quiet);
            Step(1.5f);
            two.Until(() => !aria.Plugin.Intimate.State.Watch.Left && !mira.Plugin.Intimate.State.Active && Quiet(PairThing.Intimate), 20000);
            two.Together();
            var pace = false;
            var began = two.Until(() => aria.Plugin.Intimate.State is { Active: true, Solo: false } && mira.Plugin.Intimate.State is { Active: true, Solo: false }
                                        && Arrived(PairThing.Intimate, true) && There(PairThing.Intimate).To.State == WayState.Went, 12000);
            aria.Plugin.Intimate.View.Faster?.Invoke();
            pace = two.Until(() => Hers(PairThing.Intimate) is { } line && line.To.Word == line.From.Word && line.To.Word == IntimatePace.Labels[mira.Plugin.Intimate.State.Flow.Step].ToLowerInvariant()
                                   && aria.Plugin.Intimate.State.Flow.Step == mira.Plugin.Intimate.State.Flow.Step && line.To.Word != IntimatePace.Labels[IntimatePace.Start].ToLowerInvariant(), 5000);
            Check($"what pairs get: a round for two is on both pages with the pace of either screen ({began}, {Says(Hers(PairThing.Intimate))})", began && pace);
            tools.ViewOf(tools.Who(Mira)).LineUp.Toggle!();
            two.Until(() => mira.Plugin.Tools.LineUpWith(Aria) is { On: true }, 4000);

            var pal = aria.Pairing.Anims.Pals.First(p => p.Name == Mira);
            var asked = aria.Pairing.Anims.Ask(pal, Shots.PairParcel("Soft Hug")) && two.Until(() => mira.Pairing.Anims.Question != null, 5000);

            // Before her Entwine has said that it may be put to her, and when it never does, nothing is asked on her screen. Aria's page knows nothing of that.
            var kept = two.Until(() => There(PairThing.Animation).From is { State: WayState.Not, Word: "not shown" }, 5000) && Hers(PairThing.Animation).To is { State: WayState.Went, Word: "asked", Why: "" };
            Check($"what pairs get: a question that is not put to Mira is said not to show on her page, and only there ({Says(There(PairThing.Animation))}; {Says(Hers(PairThing.Animation))})", kept);
            if (mira.Pairing.Anims.Question is { } question)
            {
                mira.Pairing.Anims.Judge(question, true, false);
                asked &= two.Until(() => mira.Pairing.Anims.Question is { Show: true } && Hers(PairThing.Animation).To.Word == "asked" && There(PairThing.Animation).From.Word == "asks", 3000);
                mira.Pairing.Anims.Answer(mira.Pairing.Anims.Question!, true);
            }

            var plays = two.Until(() => Hers(PairThing.Animation) is { To.Word: "plays", From.Word: "plays" } && There(PairThing.Animation) is { To.Word: "plays", From.Word: "plays" }, 5000);
            Check($"what pairs get: an animation is asked for on both pages and then plays on both, as it does ({asked}, {Says(Hers(PairThing.Animation))})",
                asked && plays && aria.Pairing.Anims.Duet != null && mira.Pairing.Anims.Duet != null);

            aria.Plugin.Intimate.View.Climax?.Invoke();
            var comes = two.Until(() => Hers(PairThing.Intimate) is { To.Word: "climax", From.Word: "climax" } && mira.Plugin.Intimate.State.Flow.HasClimax, 6000);
            from = log.Count;
            var came = two.Until(() => Arrived(PairThing.Cum, Logged("cum: heard", 0)), 15000);
            Check($"what pairs get: the climax is on both pages, and the cum once Mira's plugin heard of it ({comes}, {Says(Hers(PairThing.Cum))}; there {Says(There(PairThing.Cum))})", comes && came);
            var others = CardOf(aria, Brio);
            Check($"what pairs get: the card of a third one says that they watch Adjust and the round, or why not, and the same of the animation ({Says(others[PairThing.Intimate])}; {Says(others[PairThing.SyncAdjust])}; {Says(others[PairThing.Animation])})",
                others[PairThing.SyncAdjust].To is { State: WayState.Went, Word: "watches" } or { State: WayState.Not, Why: "Adult content is off on their side." or "Their setup is not here yet." or "Nothing was heard of their Entwine yet." or "Their Entwine is from before 1.9.2." }
                && others[PairThing.Intimate].To is { State: WayState.Went, Word: "watches" } or { State: WayState.Not, Why: "Adult content is off on their side." or "Their setup is not here yet." or "Nothing was heard of their Entwine yet." or "Their Entwine is from before 1.9.2." }
                && others[PairThing.Animation] is { Name: "With somebody else", To: { State: WayState.Waits } or { State: WayState.Not, Word: "not sent", Why: "It is not in their box yet." } });
            shoot?.Invoke("round", aria);

            // Set apart in the animation itself, which goes with it and not as Adjust does without one.
            tools.ViewOf(tools.Who(Mira)).LineUp.Toggle!();
            var folded = two.Until(() => !Hers(PairThing.SyncAdjust).Name.Contains("Adjust", StringComparison.Ordinal) && !There(PairThing.SyncAdjust).Name.Contains("Adjust", StringComparison.Ordinal) || Quiet(PairThing.SyncAdjust), 25000);
            aria.Pairing.Anims.SetApart(new LineUpOffset(0.1f, 0f, 0f, 0f));
            var apart = two.Until(() => Arrived(PairThing.SyncAdjust, mira.Pairing.Anims.Apart.Near(new LineUpOffset(0.1f, 0f, 0f, 0f))) && Hers(PairThing.SyncAdjust).From.State == WayState.Went, 5000);
            card = CardOf(aria, Mira);
            Check($"what pairs get: set apart with Adjust in the animation is on both pages, and is not among what does not go ({folded}, {Says(card[PairThing.SyncAdjust])}; \"{card.Quiet}\")",
                folded && apart && card[PairThing.SyncAdjust].Name.Contains("Adjust", StringComparison.Ordinal) && !card.Quiet.Contains("Adjust", StringComparison.Ordinal));

            aria.Pairing.Anims.Stop();
            aria.Command("intimate off");
            two.Live(100);
            Step(1.5f);
            var over = two.Until(() => Quiet(PairThing.Animation) && Quiet(PairThing.Intimate) && !mira.Plugin.Intimate.State.Active && mira.Pairing.Anims.Duet == null
                                       && mira.Plugin.Tools.LineUpWith(Aria) is not { On: true } && !Hers(PairThing.SyncAdjust).From.Word.Equals("now", StringComparison.Ordinal), 25000);
            Check($"what pairs get: all of it off, neither page has it any more ({Says(Hers(PairThing.Intimate))}; {Says(Hers(PairThing.Animation))}; {Says(Hers(PairThing.SyncAdjust))})", over);

            // ---- the box does not get through ----
            aria.Mailbox.PutAnswer = (kind, _) => kind == MailKind.Live ? PutResult.Refused : null;
            HoldOn(hers, true, "Right side of the waist");
            var stuck = two.Until(() => Hers(PairThing.HandsOnSelf).To is { State: WayState.Not, Word: "not sent", Why: "The Entwine server did not take it." }, 6000);
            Check($"what pairs get: while the mailbox takes no box the hand is not sent, and Mira's plugin has nothing ({Says(Hers(PairThing.HandsOnSelf))})", stuck && !HoldsThere(_ => true) && !There(PairThing.HandsOnSelf).On);
            two.Live(1500);
            var afresh = Hers(PairThing.HandsOnSelf).To.State;
            Check($"what pairs get: opened again after a while it does not go by what it counted before ({afresh})", afresh == WayState.Waits);
            aria.Mailbox.PutAnswer = null;
            on = two.Until(() => Arrived(PairThing.HandsOnSelf, HoldsThere(_ => true)), 9000);
            Check($"what pairs get: and once it does, it arrives and says so ({Says(Hers(PairThing.HandsOnSelf))})", on);
            LetGo(true);

            mira.Config.PairingEnabled = false;
            var gone = two.Until(() => CardOf(aria, Mira) is { Connected: false, Standing: "left" }, 9000);
            Check($"what pairs get: Mira switches pairing off, and is said to have ({CardOf(aria, Mira).Trouble})", gone);
        }
        finally
        {
            FileLog.Heard -= Hear;
            foreach (var character in extra)
                character.Dispose();
        }
    }
}
