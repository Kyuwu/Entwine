using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The Pairs page in the hands of chance: thousands of clicks, hovers and turns of the wheel anywhere on it, while people come, go, ask, answer and leave, the server goes away and another
/// character logs in. After each frame it is looked whether what must always be so still is. ENTWINE_STATE=clicks-chance, ENTWINE_SEED for another evening, ENTWINE_STEPS for a longer one. </summary>
internal static partial class Shots
{
    /// <summary> Somebody else in the game, with what their own Entwine does. </summary>
    private sealed class ChancePerson(int seat, string name, uint world, string worldName)
    {
        public readonly string Name = name, World = worldName, Identity = PairCrypto.Identity(name, world);
        public readonly Seen Seen = new(seat, (ulong)(1000 + seat), name, world, worldName, Address: FakeGame.AddressAt(seat));

        /// <summary> On Anyone near, with 18+ on, sending nothing; can be found, and be asked; synced by a sync plugin. </summary>
        public bool Anyone, Adult, Silent, Finds, Takes, Syncs;

        public readonly PairKey Key = PairKey.Make()!;

        /// <summary> For which of the user's marks and names theirs is left already. </summary>
        public readonly HashSet<string> Told = new(StringComparer.Ordinal);

        /// <summary> Their own attempt to pair with the user, and for which of the user's characters. </summary>
        public PairingSession? Tries;
        public CancellationTokenSource? Stop;
        public bool Tried;

        public string First => Name.Split(' ')[0];
    }

    /// <summary> What stands on the page after a frame. </summary>
    private sealed record ChanceShot(string View, string Title, string Person, string Pill, string First, string Text, Dictionary<string, Vector2> At, List<(string Name, string Group, bool Here, string Sign, Vector2 At)> Rows,
        List<(string Id, Vector2[] At)> Bars, Vector2 Pause, Vector2 Like, Vector2 Bin, Vector2 BarMin, Vector2 BarMax, float CardLeft, float Top, bool List, bool Narrow, string Asked)
    {
        /// <summary> What the card is about: another one of these is another card. The page without a list is one, whatever stands on it. </summary>
        public string Sign => Steps ? "first page" : $"{View}|{(View == "Running" ? Asked : Person.Length > 0 ? Person : Title)}{(List ? string.Empty : ", no list")}";

        /// <summary> Where the list begins at its left. </summary>
        public float ListLeft => CardLeft - (Narrow ? 139f : 187f);

        public bool Steps => Rows.Exists(static row => row.Group == "Step");

        /// <summary> Whom it names, whole. </summary>
        public bool Names(string name) => Person == name || Title == name || Title.Contains(name.Split(' ')[0], StringComparison.Ordinal);
    }

    /// <summary> What the user has picked, and what goes on: only a click may change it. </summary>
    private sealed record ChanceFacts(Dictionary<string, string> Picks, HashSet<string> Links, HashSet<string> Kept, string Session, bool Failed, int Answered, string Switches, PairingSession? Goes);

    private sealed class ChancePlayer
    {
        private static readonly string[] Clocks = ["cardSince", "showNextUntil", "letBackUntil", "namesSettle", "findsFrom", "removeArmedAt", "askingSince", "turnedOnAt"];
        private static readonly (string Name, uint World, string WorldName)[] Everybody =
        [
            ("Mira Sol", 42, "Phoenix"), ("Tali Moon", 42, "Phoenix"), ("Zara Vale", 73, "Twintania"), ("Ana Brook", 42, "Phoenix"), ("Cael Dorn", 56, "Lich"), ("Wren Hollis", 56, "Lich"), ("Kio Aster", 56, "Lich"),
            ("Lena Fair", 42, "Phoenix"), ("Oro Finch", 42, "Phoenix"), ("Bastian Overlongname", 56, "Lich"), ("Nia Rowe", 56, "Lich"), ("Theo Lindqvist", 42, "Phoenix"), ("Kit Harrow", 73, "Twintania"),
            ("Ivy Dunn", 42, "Phoenix"), ("Abel Frost", 42, "Phoenix"), ("June Ash", 56, "Lich"),
        ];

        private const string Me = "Aria Vale", MyOther = "Nara Vale";

        private readonly Random dice;
        private readonly PairsEvening evening;
        private readonly PairsHand hand;
        private readonly bool tab;
        private readonly List<ChancePerson> people = [];
        private readonly List<nint> synced = [];
        private readonly Action<string, string, List<string>> breach;
        private readonly CharacterSetup setup = CharacterSetup.CreateDefault("Lena Fair");
        private readonly Queue<string> trace = new();

        private ChanceShot shot, pressShot;
        private Vector2 mouse = new(-10_000f), pressAt;
        private long ahead, turnedAt, movedAt, pressedAt;
        private bool pressing, releasing, outside;
        private string turnedFrom = string.Empty;
        private Vector2 size;

        public int Steps, Clicks, Changes;

        public static readonly SortedDictionary<string, int> Did = new(StringComparer.Ordinal);

        private static void Count(string what) => Did[what] = Did.GetValueOrDefault(what) + 1;

        private FakeGame Game => evening.Game;
        private Configuration Config => evening.Config;
        private PairService Pairing => evening.Pairing;

        public ChancePlayer(Random dice, bool tab, Action<string, string, List<string>> breach)
        {
            (this.dice, this.tab, this.breach) = (dice, tab, breach);
            setup.Sanitize();
            var stage = dice.Next(6) switch { 0 => PairStage.ByHand, 1 => PairStage.AutoAsk, _ => PairStage.Everyone };
            evening = new PairsEvening(stage, near: false, away: false);
            Config.Links = [];
            Config.PairRules = [];
            Game.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => synced;
            for (var i = 0; i < Everybody.Length; i++)
            {
                var (name, world, worldName) = Everybody[i];
                people.Add(new ChancePerson(40 + i, name, world, worldName)
                {
                    Anyone = dice.Next(3) > 0, Adult = dice.Next(2) == 0, Silent = dice.Next(6) == 0, Finds = dice.Next(3) == 0, Takes = dice.Next(4) > 0, Syncs = dice.Next(4) == 0,
                });
            }

            // Some evenings begin without a pair.
            foreach (var person in people.Take(dice.Next(4) == 0 ? 0 : 3 + dice.Next(5)))
                Pair(person);
            foreach (var person in people)
            {
                if (dice.Next(3) == 0)
                    Comes(person);
            }

            Config.Findable = dice.Next(2) == 0;
            hand = new PairsHand(evening, tab);
            size = Widths()[0];
            shot = pressShot = Take();
            turnedAt = 0;
        }

        private Vector2[] Widths() => tab ? [new(470f, 660f), new(430f, 560f), new(430f, 460f)] : [new(800f, 580f), new(660f, 420f), new(720f, 500f)];

        /// <summary> The time as the page has it: what passes at once is put on top of the computer's. </summary>
        private long Now => Environment.TickCount64 + ahead;

        private void Note(string what)
        {
            trace.Enqueue(what);
            while (trace.Count > 34)
                trace.Dequeue();
        }

        private void Breach(string kind, string detail) => breach(kind, detail, [.. trace]);

        // ---- the others ----

        private string? MyIdentity() => Game.LocalName.Length > 0 ? Game.Identity : null;

        private void Pair(ChancePerson person)
        {
            var mine = person.Name == "Wren Hollis" ? MyOther : Me;
            var link = Game.Paired(person.Name, person.Seen.World, person.World, mine: PairCrypto.Identity(mine, FakeGame.HomeWorld));
            link.Auto = person.Syncs;
            Speaks(link);
            if (person.Name == "Mira Sol")
                Speaks(Game.Paired(person.Name, person.Seen.World, person.World, mine: PairCrypto.Identity(MyOther, FakeGame.HomeWorld)));
        }

        /// <summary> A pair's own Entwine lays out what they have on. "empty": they took the user off their list. </summary>
        private void Speaks(PairLink link, bool empty = false)
        {
            var (secret, later) = (link.SecretBytes()!, empty ? 5000 : 0);
            var address = PairCrypto.BoxAddress(secret, link.Identity);
            Game.Mailbox.Plant(MailKind.Box, address, PairCrypto.Seal(secret, link.Identity, address,
                new BoxContent(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + later, link.Identity, empty ? string.Empty : ShareCode.EncodeForPairs(setup), Knows: ToolsWire.ThisBuild)));
        }

        private bool IsNear(ChancePerson person) => Game.Players.Exists(player => player.Name == person.Name);

        private void Comes(ChancePerson person)
        {
            Game.Players.Add(person.Seen);
            person.Told.Clear();
            if (person.Syncs)
                synced.Add(person.Seen.Address);
        }

        private void Leaves(ChancePerson person)
        {
            Game.Players.RemoveAll(player => player.Name == person.Name);
            synced.Remove(person.Seen.Address);
            Quits(person);
            if (Game.Target?.Name == person.Name)
                Game.Target = null;
        }

        private static void Quits(ChancePerson person)
        {
            person.Stop?.Cancel();
            (person.Stop, person.Tries) = (null, null);
        }

        /// <summary> Their Entwine begins to pair with the user: a question to them, or the yes to theirs. </summary>
        private void Tries(ChancePerson person, bool auto = false)
        {
            if (person.Tries is { Stage: not PairingStage.Failed } || MyIdentity() is not { } me)
                return;
            Quits(person);
            person.Tried = true;
            var meet = PairCrypto.Meet(person.Identity, me);
            Game.Mailbox.Remove(MailKind.Meet, meet.PromiseMine);
            Game.Mailbox.Remove(MailKind.Meet, meet.KeyMine);
            (person.Stop, person.Tries) = (new CancellationTokenSource(), new PairingSession(Game.Mailbox, RandomNumberGenerator.GetBytes(32), person.Identity, me, Game.LocalName, FakeGame.HomeWorldName) { Auto = auto, Accepted = auto });
            _ = person.Tries.RunAsync(person.Stop.Token);
        }

        /// <summary> What everybody's own Entwine does by itself, for whichever of the user's characters is there. </summary>
        private void OthersGoOn()
        {
            if (MyIdentity() is not { } me)
                return;
            foreach (var person in people)
            {
                if (!IsNear(person))
                    continue;
                if (person.Told.Add("marks"))
                {
                    Game.Mailbox.Plant(MailKind.Meet, PairCrypto.Open(person.Identity), person.Anyone ? [1, .. person.Key.PublicKey] : [0]);
                    Game.Mailbox.Plant(MailKind.Meet, PairCrypto.Here(person.Identity), person.Finds ? [1, person.Takes ? (byte)1 : (byte)0] : [0]);
                }

                if (person.Syncs && person.Told.Add($"synced {me}"))
                    Game.Mailbox.Plant(MailKind.Meet, PairCrypto.AutoMark(person.Identity, me).Mine, AutoPairs.On);
                if (person.Syncs && !AutoPairs.Asks(me, person.Identity) && Config.AutoPair && !Pairing.IsPaired(person.Identity) && person.Told.Add($"synced asks {me}"))
                    Tries(person, auto: true);
                if (person.Anyone && !person.Silent && Game.Mailbox.Peek(MailKind.Meet, PairCrypto.Open(me)) is { Length: > 1 } mark && person.Told.Add($"{me} {Convert.ToHexString(mark)} {person.Adult}"))
                {
                    var secret = PairCrypto.OpenSecret(person.Key, mark[1..], person.Identity, me, person.Seen.GameObjectId, 1);
                    var address = PairCrypto.BoxAddress(secret, person.Identity);
                    var box = PairCrypto.Seal(secret, person.Identity, address, new BoxContent(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), person.Identity, ShareCode.EncodeForPairs(setup), Grown: person.Adult));
                    Game.Mailbox.Plant(MailKind.Brief, address, box);
                    Game.Mailbox.Plant(MailKind.Box, address, box);
                }
            }
        }

        private void Tick()
        {
            OthersGoOn();
            Game.PairingTick();
            evening.Prompts.Tick();
            var lights = Pairing.LightsHere;
            foreach (var (light, _) in lights)
            {
                if (Pairing.IsKeptAway(light.Identity))
                    Breach("somebody kept away is paired by itself", light.Name);
            }

            foreach (var request in Pairing.Requests)
            {
                if (request.Auto && Pairing.IsKeptAway(request.Identity))
                    Breach("somebody kept away is asked about by itself", request.Name);
            }
        }

        /// <summary> So much time goes by at once, for the page and for what it goes by. </summary>
        private void Later(long wait)
        {
            ahead += wait;
            foreach (var clock in Clocks)
            {
                if (typeof(SettingsWindow).GetField(clock, AnyOf) is { } field && (long)field.GetValue(hand.Page)! is > 0 and var was)
                    field.SetValue(hand.Page, was - wait);
            }

            if (Pairing.JustPairedAt > 0)
                typeof(PairService).GetProperty(nameof(PairService.JustPairedAt))!.SetValue(Pairing, Pairing.JustPairedAt - wait);
            var silent = (Dictionary<string, long>)typeof(PairService).GetField("silentLights", AnyOf)!.GetValue(Pairing)!;
            foreach (var who in silent.Keys.ToList())
                silent[who] -= silent[who] == 0 ? 0 : wait;
            if (wait >= 1000 && Pairing.Session is { Stage: PairingStage.Compare })
                Pairing.Confirm();
        }

        private T? Any<T>(IEnumerable<T> from) where T : class => from.ToList() is { Count: > 0 } all ? all[dice.Next(all.Count)] : null;

        /// <summary> Something happens that is not the user's doing on this page. </summary>
        private void Happens()
        {
            var said = string.Empty;
            switch (dice.Next(34))
            {
                case 0 or 1 or 2 or 3:
                    if (Any(people.Where(one => !IsNear(one))) is { } comes)
                    {
                        Comes(comes);
                        said = $"{comes.Name} comes";
                    }

                    break;
                case 4 or 5 or 6:
                    if (Any(people.Where(IsNear)) is { } leaves)
                    {
                        Leaves(leaves);
                        said = $"{leaves.Name} walks off";
                    }

                    break;
                case 7 or 8 or 9 or 10:
                    if (Any(people.Where(one => IsNear(one) && one.Tries is not { Stage: not PairingStage.Failed })) is { } asks)
                    {
                        Tries(asks);
                        said = $"{asks.Name} asks";
                    }

                    break;
                case 11 or 12:
                    if (Any(people.Where(one => one.Tries != null)) is { } backs)
                    {
                        Quits(backs);
                        said = $"{backs.Name} takes their question back";
                    }

                    break;
                case 13 or 14:
                    if (Any(plugin.Toasts.All.Where(toast => !toast.Leaving && toast.Id.Contains("pair_request", StringComparison.Ordinal))) is { } toast)
                    {
                        toast.Leaving = true;
                        if (dice.Next(2) == 0)
                        {
                            toast.RanOut?.Invoke();
                            said = $"the pop-up runs out: {toast.Id}";
                        }
                        else
                        {
                            var which = toast.Actions[dice.Next(2)];
                            which.OnClick();
                            said = $"on the pop-up {which.Label}: {toast.Id}";
                        }

                        Wipe();
                    }

                    break;
                case 15 or 16 or 17:
                    if (Pairing.Session is { Stage: PairingStage.Starting or PairingStage.WaitingForThem } waits && people.Find(one => one.Identity == waits.Theirs) is { } asked)
                    {
                        var how = dice.Next(3);
                        said = $"{asked.Name} {(how == 0 ? "says yes" : how == 1 ? "says no" : "does not answer")}";
                        if (how == 0)
                            Tries(asked);
                        else if (how == 1)
                            Game.Mailbox.Plant(MailKind.Meet, PairCrypto.Meet(asked.Identity, waits.Mine).PromiseMine, PairingSession.Declined);
                        else
                            evening.Fails($"No answer from {asked.Name}. Maybe pairing is off for them, or they let nobody ask.");
                    }

                    break;
                case 18:
                    if (Any((Config.Links ?? []).Where(one => one.IsFor(Pairing.Identity))) is { } ends)
                    {
                        Speaks(ends, empty: true);
                        said = $"{ends.Name} ends it on their side";
                    }

                    break;
                case 19:
                    Game.Mailbox.Reachable = !Game.Mailbox.Reachable;
                    said = Game.Mailbox.Reachable ? "the server is back" : "the server is gone";
                    break;
                case 20 or 21:
                    var stage = Config.Stage != PairStage.Off && dice.Next(3) > 0 ? PairStage.Off : (PairStage)dice.Next(4);
                    if (Config.Stage == PairStage.Off)
                        stage = (PairStage)(1 + dice.Next(3));
                    Pairing.SetStage(stage);
                    said = $"the stage is {stage}, from elsewhere";
                    break;
                case 22:
                    Config.AdultContent = !Config.AdultContent;
                    said = $"adult content is {(Config.AdultContent ? "on" : "off")}";
                    break;
                case 23:
                    var name = dice.Next(5) == 0 ? string.Empty : Game.LocalName == Me ? MyOther : Me;
                    Game.LogIn(name);
                    foreach (var one in people)
                        Quits(one);
                    said = name.Length > 0 ? $"{name} logs in" : "logged out";
                    break;
                case 24 or 25 or 26:
                    var target = dice.Next(4);
                    Game.Target = target == 0 ? null : target == 1 && dice.Next(3) == 0 ? Pairing.Me() : Any(people.Where(IsNear)) is { } seen ? seen.Seen : null;
                    said = $"in the game {(Game.Target is { } clicked ? clicked.Name : "nobody")} is clicked";
                    break;
                case 27:
                    if (Any(Config.Links ?? []) is { } pause)
                    {
                        if (Config.IsPaused(pause))
                            Pairing.Resume(pause.Mine, pause.Identity);
                        else
                            Pairing.Pause(pause.Mine, pause.Identity, dice.Next(2) == 0 ? null : TimeSpan.FromHours(1));
                        said = $"{pause.Name} is {(Config.IsPaused(pause) ? "paused" : "resumed")} in the game's menu";
                    }

                    break;
                case 28:
                    Config.Paused = Config.Paused.Length > 0 ? string.Empty : "in a duty";
                    said = Config.Paused.Length > 0 ? "a duty begins" : "the duty is over";
                    break;
                case 29:
                    if (Any(people) is { } changes)
                    {
                        (changes.Anyone, changes.Adult, changes.Finds, changes.Takes) = (dice.Next(3) > 0, dice.Next(2) == 0, dice.Next(2) == 0, dice.Next(3) > 0);
                        changes.Told.Clear();
                        said = $"{changes.Name}: Anyone near {changes.Anyone}, 18+ {changes.Adult}, found {changes.Finds}, may be asked {changes.Takes}";
                    }

                    break;
                case 30:
                    Config.AcceptPairRequests = !Config.AcceptPairRequests || dice.Next(3) == 0;
                    said = $"others may ask {Config.AcceptPairRequests}, from elsewhere";
                    break;
                case 31 or 32:
                    if ((Config.Links ?? []).Count < 3 && Any(people.Where(one => !(Config.Links ?? []).Exists(link => link.Identity == one.Identity) && !Pairing.IsKeptAway(one.Identity))) is { } anew)
                    {
                        Pair(anew);
                        said = $"{anew.Name} is a pair, from another computer's settings";
                    }

                    break;
                default:
                    // Not a way there is now, but else nobody would be left in a long evening.
                    if (dice.Next(2) == 0 && shot.View != "Kept" && typeof(SettingsWindow).GetField("sentOff", AnyOf)!.GetValue(hand.Page) == null)
                    {
                        Pairing.LetBack();
                        said = "everybody is let back";
                    }

                    break;
            }

            if (said.Length == 0)
                return;
            Count($"world: {string.Join(' ', said.Split(' ').Where(word => word.Length == 0 || !char.IsUpper(word[0]) || word is "Accept" or "Decline" or "Ask").Take(5))}");
            Note($"* {said}");
        }

        private Plugin plugin => Game.Plugin;

        /// <summary> Pop-ups on their way out are gone. </summary>
        private void Wipe() => ((List<Toast>)typeof(ToastWindow).GetField("toasts", AnyOf)!.GetValue(plugin.Toasts)!).RemoveAll(static toast => toast.Leaving || toast.Actions.Count == 0);

        // ---- the hand ----

        private bool Drawn => (int)typeof(SettingsWindow).GetField("pairsFrame", AnyOf)!.GetValue(hand.Page)! == Dalamud.Bindings.ImGui.ImGui.GetFrameCount();

        private ChanceShot Take()
        {
            var (now, person) = (hand.Now, SettingsWindow.PersonPageSeen);
            var rows = now.Rows.ToList();
            var list = rows.Exists(row => row.Group is "Here" or "Away" or "Your pairs" or "Add" or "Asks" or "Asked" or "Failed") && !rows.Exists(row => row.Group == "Step");
            var narrow = tab || size.X < 734f;
            var middle = list ? rows.Find(row => row.Group is not ("Kept" or "Step")).At.X : 0f;
            var name = person?.Name ?? string.Empty;
            if (name.EndsWith("...", StringComparison.Ordinal))
                name = Everybody.Select(static one => one.Name).FirstOrDefault(one => one.StartsWith(name[..^3], StringComparison.Ordinal)) ?? name;
            return new ChanceShot(now.View, now.Title, name, person?.Pill ?? string.Empty, person?.First ?? string.Empty, now.Text, new(now.At), rows, [.. (Ui.StageRowsSeen ?? []).Select(bar => (bar.Id, bar.At))],
                person?.PauseAt ?? default, person?.LikeAt ?? default, person?.BinAt ?? default, person?.BarMin ?? default, person?.BarMax ?? default, list ? middle + (narrow ? 77f : 101f) : -1000f,
                now.At.GetValueOrDefault("switch").Y + 34f, list, narrow, Pairing.Session?.TheirName ?? string.Empty);
        }

        private ChanceFacts Know()
        {
            var requests = typeof(PairService).GetField("requests", AnyOf)!.GetValue(Pairing);
            var answered = requests == null ? 0 : ((HashSet<string>)typeof(PairRequests).GetField("answered", AnyOf)!.GetValue(requests)!).Count;
            var session = Pairing.Session;
            return new ChanceFacts(hand.Picks(), [.. (Config.Links ?? []).Select(link => $"{link.Mine}|{link.Identity}")], [.. (Config.AutoPairSkip ?? []).Concat(Config.EveryoneSkip ?? [])],
                session?.Theirs ?? string.Empty, session is { Stage: PairingStage.Failed }, answered, $"{Config.Stage} {Config.AcceptPairRequests} {Config.Findable} {Config.EveryoneAdult} {Config.EveryoneKnown}", session);
        }

        private static bool Beside(Vector2 at, Vector2 middle, float wide, float high = 14.5f) => middle != default && MathF.Abs(at.X - middle.X) <= wide && MathF.Abs(at.Y - middle.Y) <= high;

        /// <summary> What lies there, by the shot. </summary>
        private string Under(ChanceShot what, Vector2 at)
        {
            if (what.List && at.X < what.CardLeft && at.X > what.ListLeft)
            {
                foreach (var row in what.Rows)
                {
                    if (row.Group != "Kept" && MathF.Abs(at.Y - row.At.Y) <= 13.5f)
                        return $"{row.Group} {row.Name}";
                }
            }

            foreach (var (name, place) in new[] { ("Pause or Resume", what.Pause), ("like", what.Like), ("bin", what.Bin) })
            {
                if (Beside(at, place, name.Length > 5 ? 45f : 13f))
                    return $"{name} of {what.Person}";
            }

            if (what.BarMax.X > 0f && at.X >= what.BarMin.X && at.X <= what.BarMax.X && at.Y >= what.BarMin.Y && at.Y <= what.BarMax.Y)
                return $"how long of {what.Person}";
            foreach (var (id, stops) in what.Bars)
            {
                if (MathF.Abs(at.Y - stops[0].Y) <= 20f && at.X >= what.CardLeft)
                    return $"{id} of {what.Person}";
            }

            foreach (var row in what.Rows)
            {
                if (row.Group == "Kept" && Beside(at, row.At, 45f, 16f))
                    return $"Let back {row.Name}";
            }

            foreach (var (name, place) in what.At.OrderBy(one => Vector2.DistanceSquared(one.Value, at)))
            {
                if (Beside(at, place, name.Length > 8 ? 85f : 45f, 20f))
                    return name;
            }

            return "nothing";
        }

        /// <summary> One frame, and whether what changed in it is what was pressed. </summary>
        private void Frame()
        {
            var before = Know();
            try
            {
                hand.Rig.Frames(1);
            }
            catch (Exception e)
            {
                Breach("it threw", $"{e.GetType().Name}: {e.Message} {e.StackTrace?.Split('\n').FirstOrDefault(line => line.Contains("Windows", StringComparison.Ordinal))?.Trim()}");
                throw;
            }

            if (!Drawn)
            {
                (turnedAt, stood, cardHeld, restsFor) = (0, string.Empty, false, 0);
                return;
            }

            var (was, now) = (shot, shot = Take());
            Judge(before, Know(), was, now);

            var stands = $"{Config.Stage} {Pairing.Identity}";

            // Another card, and not by a click in the list or at the top. What that brings about in the list, and so where the card lies, may take a frame more.
            var aside = pressAt.X < pressShot.CardLeft || pressAt.Y < pressShot.Top;
            (sinceClick, sinceOutside) = (releasing ? 0 : sinceClick + 1, outside ? 0 : sinceOutside + 1);
            if (now.Sign != was.Sign)
            {
                var moves = now.Sign.Split(',')[0] == was.Sign.Split(',')[0];
                var movedBefore = movedAt + 60;
                (turnedFrom, movedAt) = (was.Sign, Now);
                turnedAt = outside || aside && (releasing || moves && sinceClick < 4) ? 0 : Now;
                var over = was.View is "Asks" or "Running" or "Failed" or "Gone" or "Paired" or "Back" && !moves;
                if (sinceClick > 3 && !outside && cardHeld && !over && !moves && !was.Steps && sinceOutside > 3 && !pressing && Now - movedBefore > 0 && (long)typeof(SettingsWindow).GetField("namesSettle", AnyOf)!.GetValue(hand.Page)! < Environment.TickCount64 && !now.Names(was.Title) && Now - answeredAt > 3100 && stands == stood && Game.Target?.Name == targetWas)
                    Breach("the card turned under the mouse by itself", $"{was.Sign} to {now.Sign}; {Inside()}");
            }

            // Asked for from elsewhere: the mouse was not on the page, so it takes clicks at once.
            turnedAt = outside ? 0 : turnedAt;
            outside = false;
            Count($"on the card: {(now.Steps ? "the first page" : now.View)}{(now.List || now.Steps ? string.Empty : ", no list")}");
            cardHeld = mouse.X >= now.CardLeft + 6f && mouse.X < size.X && mouse.Y >= now.Top + 4f && mouse.Y < size.Y && mouse.X > 0f;
            foreach (var twice in now.Rows.Where(row => row.Group is "Here" or "Away" or "Your pairs").GroupBy(row => row.Name).Where(group => group.Count() > 1))
                Breach("somebody stands in the list twice", twice.Key);
            if (now.List ? now.View.Length == 0 || now.Title.Length + now.Person.Length == 0 : now.Rows.Count(row => row.Group == "Step") != 3 && now.Title.Length + now.Person.Length == 0)
                Breach("an empty card", $"view \"{now.View}\", before \"{was.Sign}\"");

            // The names lie still under the mouse, unless it was clicked or the wheel turned.
            restsFor = mouse == mouseWas && stands == stood ? restsFor + 1 : 0;
            if (restsFor > 2 && !pressing && !releasing && !wheeled && was.List && now.List && mouse.X > was.ListLeft + 2f && mouse.X < was.CardLeft - 7f && mouse.Y > was.Top && mouse.Y < size.Y + 8f && Under(was, mouse) is var one && Under(now, mouse) is var two && one != two
                && !one.StartsWith("Add ", StringComparison.Ordinal) && !one.StartsWith("Asked ", StringComparison.Ordinal) && was.Rows.Exists(row => $"{row.Group} {row.Name}" == one) && now.Rows.Exists(row => $"{row.Group} {row.Name}" == two) && was.Rows.First(row => $"{row.Group} {row.Name}" == one).Name != now.Rows.First(row => $"{row.Group} {row.Name}" == two).Name)
                Breach("a name moved under the mouse", $"{one}, now {two}; new {string.Join(", ", now.Rows.Select(row => row.Name).Except(was.Rows.Select(row => row.Name)))}, gone {string.Join(", ", was.Rows.Select(row => row.Name).Except(now.Rows.Select(row => row.Name)))}; {Inside()}");
            (stood, targetWas, mouseWas) = (stands, Game.Target?.Name, mouse);
        }

        /// <summary> For a breach: how the page itself sees it. </summary>
        private string Inside() => $"{string.Join(", ", new[] { "moment", "showNextUntil", "cardHovered", "listHovered", "namesStale", "namesSettle", "pairsView", "pairPicked" }.Select(one => $"{one} {typeof(SettingsWindow).GetField(one, AnyOf)!.GetValue(hand.Page)}"))}, now {Environment.TickCount64}, mouse {mouse}, card from {shot.CardLeft}, {shot.Top}, window {size}";

        private string stood = string.Empty;
        private string? targetWas;

        /// <summary> When and where pairing was switched on by hand last, and when a question was answered. </summary>
        private long onAt = -10_000, answeredAt = -10_000;
        private Vector2 onPlace;
        private Vector2 mouseWas;
        private int restsFor;

        private bool wheeled;
        private int sinceClick = 100, sinceOutside = 100;

        /// <summary> The mouse was on the card in the frame before. </summary>
        private bool cardHeld;

        /// <summary> Of whom the bin was pressed last: the second time removes them. </summary>
        private string binOf = string.Empty;

        /// <summary> Whatever changed for anybody in this frame: was it on the card, and was the way to it what was pressed. </summary>
        private void Judge(ChanceFacts before, ChanceFacts after, ChanceShot was, ChanceShot now)
        {
            var news = new List<(string What, string Who, bool Fits)>();
            var (at, on) = (pressAt, pressShot);
            string NameOf(string who) => who.Split('|')[^1].Split('@')[0];
            bool Shown(string name) => on.Names(name) && was.Names(name);
            bool Button(string label, float wide = 85f) => Beside(at, on.At.GetValueOrDefault(label), wide) && Beside(at, was.At.GetValueOrDefault(label), wide + 10f, 20f);
            bool AskIt(string name) => Button("Ask to pair") || Button("Accept") || Button($"Ask {name}", 110f);
            var onBar = on.Bars.Exists(bar => MathF.Abs(at.Y - bar.At[0].Y) <= 20f);
            foreach (var who in after.Picks.Keys.Union(before.Picks.Keys))
            {
                if (after.Picks.GetValueOrDefault(who) == before.Picks.GetValueOrDefault(who))
                    continue;

                // Gone or back with the pair itself.
                if (before.Links.Contains(who) != after.Links.Contains(who))
                    continue;
                var name = NameOf(who);
                var (own, mine) = (Pairing.Identity.Length == 0 || who.StartsWith(Pairing.Identity, StringComparison.Ordinal), on.Pill);
                var right = name.Length == 0 ? on.Person == "Everyone else" && was.Person == on.Person : Shown(name) && (mine != "other character" || !own) && (mine is not ("Ready" or "Nearby" or "Not nearby" or "problem" or "sent" or "received") || own);
                news.Add(($"what is picked ({before.Picks.GetValueOrDefault(who)} to {after.Picks.GetValueOrDefault(who)})", $"{who} {mine}", right && (onBar || Beside(at, on.Pause, 50f) || Beside(at, on.Like, 14f) || at.Y <= on.BarMax.Y + 1f && at.Y >= on.BarMin.Y - 1f || Button("Resume"))));
            }

            foreach (var gone in before.Links.Except(after.Links))
                news.Add(("removed", gone, Shown(NameOf(gone)) && Beside(at, on.Bin, 14f) && binOf == on.Person || Button("Keep away") && Shown(NameOf(gone))));
            foreach (var back in after.Links.Except(before.Links))
                news.Add(("a pair again", back, Button("Undo") && on.Title.Contains(NameOf(back).Split(' ')[0], StringComparison.Ordinal)));
            foreach (var kept in after.Kept.Except(before.Kept))
                news.Add(("kept away", kept, Shown(NameOf(kept)) && (Beside(at, on.Bin, 14f) || Button("Keep away") || Button("Decline"))));
            foreach (var back in before.Kept.Except(after.Kept))
                news.Add(("let back", back, Button("Undo") && on.Title.Contains(NameOf(back).Split(' ')[0], StringComparison.Ordinal) || on.Rows.Exists(row => row.Group == "Kept" && row.Name == NameOf(back) && Beside(at, row.At, 50f, 18f))));
            if (after.Session != before.Session || after.Failed != before.Failed)
            {
                if (after.Session.Length > 0 && after.Session != before.Session)
                {
                    news.Add(("asked", after.Session, Shown(NameOf(after.Session)) && AskIt(NameOf(after.Session)) || Button($"Ask {NameOf(after.Session)}", 110f)));
                    if (before.Session.Length > 0 && !before.Failed && !(on.View == "Asks" && (Button("Accept") || Button("Ask to pair"))))
                        news.Add(("a request ended by another", before.Session, false));
                }
                else if (after.Session.Length == 0 && !before.Failed)
                {
                    // One from a sync plugin ends with the step that brought it, and one that failed just now with any other click.
                    news.Add(("a request cancelled", before.Session, on.View == "Running" && Button("Cancel") || after.Switches != before.Switches || before.Goes is { Stage: PairingStage.Failed }));
                }
            }

            if (after.Answered > before.Answered && after.Session == before.Session)
                news.Add(("a question answered", on.Title, on.View == "Asks" && was.View == "Asks" && on.Title == was.Title && (Button("Accept") || Button("Decline") || Button("Keep away"))));
            if (after.Switches != before.Switches)
                news.Add(("a switch", $"{before.Switches} to {after.Switches}", Button("switch") || Button("Others may ask me") || Button("Let them ask") || Button("Others can find me") || Button("18+ with people I just met")
                    || Button("Turn on") || on.View == "How" && on.At.TryGetValue("By asking", out var steps) && MathF.Abs(at.Y - steps.Y) <= 24f));

            if (releasing && Beside(at, was.Bin, 14f))
                binOf = was.Person;
            if (before.Switches.StartsWith("Off", StringComparison.Ordinal) && !after.Switches.StartsWith("Off", StringComparison.Ordinal) && releasing && at.Y < on.Top)
                (onAt, onPlace) = (Now, at);
            if (after.Answered > before.Answered)
                answeredAt = Now;
            foreach (var (what, who, fits) in news)
            {
                Changes++;
                Count($"change: {what.Split(" (")[0]}");
                var where = $"{who}; pressed {Under(on, at)} on \"{on.Sign}\", let go on \"{was.Sign}\", now \"{now.Sign}\"";
                if (!releasing)
                    Breach($"{what.Split(" (")[0]} without a click", $"{what}: {where}");
                else if (!fits)
                    Breach($"{what.Split(" (")[0]} by a click on something else", $"{what}: {where}");
                else if (at.X >= on.CardLeft && at.Y >= on.Top && pressedAt - turnedAt < 460)
                    Breach($"{what.Split(" (")[0]} by a click {(pressedAt - turnedAt < 0 ? "before" : "right after")} the card turned", $"{what}: {where}, {pressedAt - turnedAt} ms after \"{turnedFrom}\"");
            }

            // A click on a name shows that one.
            if (!releasing || !on.List || at.X >= on.CardLeft || at.Y < on.Top + 6f || at.Y > size.Y - 10f)
                return;
            foreach (var row in on.Rows)
            {
                if (row.Group is "Kept" or "Step" or "Failed" || MathF.Abs(row.At.Y - at.Y) > 12f || MathF.Abs(row.At.X - at.X) > 60f || !was.Rows.Exists(there => there.Name == row.Name && there.Group == row.Group && MathF.Abs(there.At.Y - at.Y) <= 12f))
                    continue;
                var right = row.Group switch { "Add" => now.View == "Add", "Asks" => now.View == "Asks" && now.Title == row.Name, "Asked" => now.View is "Running" or "Failed", _ => now.View == "Somebody" && now.Names(row.Name) };
                Count("click on a row");
                if (!right && !(row.Group == "Asks" && !Pairing.Requests.Exists(request => request.Name == row.Name)))
                    Breach("a click on a name shows another card", $"{row.Group} {row.Name}: {now.Sign}");
            }
        }

        /// <summary> The other way round: what was pressed well inside of it does what it says. </summary>
        private void Works(ChanceFacts before, ChanceFacts after, ChanceShot on, ChanceShot now, Vector2 at)
        {
            bool Middle(string label) => Beside(at, on.At.GetValueOrDefault(label), 12f, 6f);
            var changed = after.Links.Count != before.Links.Count || after.Kept.Count != before.Kept.Count;
            void Must(string label, bool did)
            {
                if (!Middle(label) || now.At.TryGetValue(label, out var there) && there != on.At[label])
                    return;
                Count($"works: {label}");
                if (!did)
                    Breach($"{label} does nothing", $"on \"{on.Sign}\", now \"{now.Sign}\"; session {before.Session} to {after.Session}, answered {before.Answered} to {after.Answered}, {after.Switches}; {pressedAt - movedAt} ms after the card changed, by hand {turnedAt == 0}, page {Environment.TickCount64 - (long)typeof(SettingsWindow).GetField("cardSince", AnyOf)!.GetValue(hand.Page)!}; {label} at {on.At.GetValueOrDefault(label)}, now {now.At.GetValueOrDefault(label)}, pressed at {at}, mouse {Dalamud.Bindings.ImGui.ImGui.GetIO().MousePos}, scrolls {string.Join(", ", Ui.PagesSeen!.Select(one => $"{one.Key} {one.Value}"))}; {Inside()}");
            }

            Must("switch", after.Switches != before.Switches || pressedAt - onAt < 500);

            // A question that waited for the mouse to leave the card comes up as it does, and the cog turns away from it. And right after Turn on the cog lies where that was.
            var second = pressedAt - onAt < 460;
            Must("cog", now.View != on.View || on.Steps != now.Steps || on.View == "How" || Pairing.Requests.Count > 0 || before.Session.Length > 0 || second);
            if (second && now.View == "How" && (on.Steps || on.View is "Somebody" or "Add") && Vector2.Distance(at, onPlace) < 20f)
                Breach("the second click on Turn on presses the cog", $"\"{on.Sign}\", now \"{now.Sign}\"");
            if (at.Y < on.Top)
                return;
            Must("Cancel", after.Session.Length == 0);
            Must("OK", after.Session.Length == 0);
            Must("Undo", changed);
            Must("Decline", changed || after.Answered > before.Answered);
            Must("Keep away", changed || after.Answered > before.Answered);
            Must("back", now.View != on.View);
            Must("Let them ask", after.Switches != before.Switches || Config.AcceptPairRequests);
            Must("Others may ask me", after.Switches != before.Switches);
            Must("Others can find me", after.Switches != before.Switches);
            Must("What everyone else may do", now.View == "Rest" || on.View != "How");
            Must("Kept away", now.View == "Kept" || on.View != "How");
            Must("What others can see", now.View == "See" || on.View != "How");
            if (on.View == "Asks" && (Middle("Accept") || Middle("Ask to pair")))
                Must(Middle("Accept") ? "Accept" : "Ask to pair", after.Session.StartsWith(on.Title, StringComparison.Ordinal) || !IsNear(people.Find(one => one.Name == on.Title)!) || plugin.Toasts.All.Any(static toast => toast.Title == "Could not pair"));
            else if (Middle("Ask to pair") && before.Session.Length == 0 && people.Find(one => one.Name == (on.Person.Length > 0 ? on.Person : on.Title)) is { } asked && IsNear(asked) && Pairing.CanAsk(asked.Seen, out _) && !now.Text.Contains("lets nobody ask", StringComparison.Ordinal)
                     && !now.Text.Contains("Not near you", StringComparison.Ordinal))
                Must("Ask to pair", after.Session == asked.Identity);
            foreach (var row in on.Rows)
            {
                if (row.Group == "Kept" && row.Sign != "Is back" && Beside(at, row.At, 12f, 6f) && before.Kept.Any(who => who.StartsWith(row.Name, StringComparison.Ordinal)))
                {
                    Count("works: Let back");
                    if (after.Kept.Any(who => who.StartsWith(row.Name, StringComparison.Ordinal)))
                        Breach("Let back does nothing", row.Name);
                }
            }

            if (on.Person.Length == 0 || on.Pause == default || !Beside(at, on.Pause, 12f, 6f) || !(Config.Links ?? []).Exists(link => link.Name == on.Person))
                return;
            Count("works: Pause or Resume");
            var asks = on.At.ContainsKey("Ask to pair") && Beside(on.At["Ask to pair"], on.Pause, 2f, 2f);
            if (!asks && !before.Picks.Any(pick => pick.Value != after.Picks.GetValueOrDefault(pick.Key)))
                Breach("Pause or Resume does nothing", $"{on.Sign}, {on.Pill} \"{on.First}\"; at {at}, it is at {on.Pause}, now {now.Pause}; {string.Join(", ", before.Picks.Where(pick => pick.Key.Contains(on.Person, StringComparison.Ordinal)))} to {string.Join(", ", after.Picks.Where(pick => pick.Key.Contains(on.Person, StringComparison.Ordinal)))}; {Inside()}");
        }

        /// <summary> Nothing came in between the press and the release. </summary>
        private bool quiet;

        private void Move(Vector2 to)
        {
            if (to.X > 0f)
                Note($"the mouse at {to.X:0},{to.Y:0}");
            mouse = to;
            hand.Rig.Mouse(to);
        }

        /// <summary> Presses and lets go, sometimes with something going on in between. </summary>
        private void Click(Vector2 at)
        {
            Clicks++;
            (pressAt, pressShot, pressedAt, pressing, mouse) = (at, shot, Now, true, at);
            Note($"click {Under(shot, at)} at {at.X:0},{at.Y:0} on \"{shot.Sign}\"");
            var known = Know();
            hand.Rig.Down(at);
            Frame();
            quiet = dice.Next(4) > 0;
            if (!quiet)
            {
                Tick();
                Frame();
            }

            (pressing, releasing) = (false, true);
            hand.Rig.Up();
            var let = shot;
            Frame();
            releasing = false;
            if (!quiet || pressShot.Sign != let.Sign || pressedAt - movedAt <= 540 && at.Y > pressShot.Top || at.Y < pressShot.Top - 40f || at.Y > size.Y - 4f || at.X > size.X + 16f)
                return;

            // Where it leads is on the card in the frame after.
            Frame();
            if (known.Session == Know().Session && pressShot.At.ContainsKey("Resume") && !shot.At.ContainsKey("Resume"))
                movedAt = Now;
            Works(known, Know(), let, shot, at);
        }

        private Vector2 Somewhere()
        {
            var places = new List<(Vector2 At, float Weight)>();
            foreach (var (name, at) in shot.At)
                places.Add((at, name switch { "switch" => 0.4f, "cog" => 1.2f, "add" => 1.5f, "more" => 2f, "Turn on" => 1.5f, "back" => 1f, _ => 3f }));
            foreach (var row in shot.Rows)
                places.Add((row.At, row.Group switch { "Asks" or "Asked" or "Failed" => 2.5f, "Kept" => 2f, "Step" => 0.2f, _ => 0.45f }));
            foreach (var bar in shot.Bars)
                places.AddRange(bar.At.Select(at => (at, 0.5f)));
            foreach (var at in new[] { shot.Pause, shot.Like })
                places.Add((at, at == default ? 0f : 2f));
            if (shot.BarMax.X > 0f)
                places.Add((Vector2.Lerp(shot.BarMin, shot.BarMax, 0.2f + 0.6f * dice.NextSingle()), 2f));
            var left = places.Sum(one => one.Weight) * dice.NextSingle();
            foreach (var (at, weight) in places)
            {
                left -= weight;
                if (left <= 0f)
                    return at + new Vector2(dice.Next(-4, 5), dice.Next(-4, 5));
            }

            return Anywhere();
        }

        private Vector2 Anywhere()
        {
            var from = shot.List ? shot.Rows.Find(row => row.Group is not ("Kept" or "Step")).At.X - 80f : shot.At.GetValueOrDefault("switch").X - 300f;
            var (right, bottom) = (size.X + 10f, size.Y + 10f);
            return new Vector2(from + (right - from) * dice.NextSingle(), shot.Top - 40f + (bottom - shot.Top + 40f) * dice.NextSingle());
        }

        /// <summary> One thing the player does, or a while in which something else happens. </summary>
        public void Step()
        {
            Steps++;
            wheeled = false;
            if (!Drawn)
            {
                Tick();
                if (dice.Next(3) == 0)
                {
                    Note("the page is opened");
                    Open(true);
                    outside = true;
                    Frame();
                    Frame();
                }

                Frame();
                return;
            }

            if (dice.Next(5) < 2)
            {
                Frame();
                Later(dice.Next(6) == 0 ? 5000 + dice.Next(70_000) : 520 + dice.Next(600));
            }

            switch (dice.Next(100))
            {
                case < 38:
                    var at = Somewhere();
                    Click(at);

                    // The impatient click again, at the very same place.
                    for (var more = dice.Next(6); more is 1 or 2; more--)
                        Click(at);
                    break;
                case < 46:
                    Click(Anywhere());
                    break;
                case < 52:
                    if (shot.Bin != default)
                    {
                        Click(shot.Bin);
                        if (dice.Next(3) > 0 && shot.Bin != default)
                            Click(shot.Bin);
                    }

                    break;
                case < 60:
                    Move(dice.Next(3) == 0 ? new Vector2(-10_000f) : dice.Next(2) == 0 ? Somewhere() : Anywhere());
                    break;
                case < 64:
                    mouse = Anywhere();
                    wheeled = true;
                    hand.Rig.Turn(mouse, dice.Next(-3, 4));
                    Frame();
                    Frame();
                    break;
                case < 66:
                    if (shot.At.ContainsKey("find") || (bool)typeof(SettingsWindow).GetField("findOpen", AnyOf)!.GetValue(hand.Page)!)
                    {
                        if (shot.At.TryGetValue("find", out var find))
                            Click(find);
                        Note("types in the box");
                        hand.Rig.Type(new[] { "or", "mi", "a", "x", "  " }[dice.Next(5)]);
                        if (dice.Next(2) == 0)
                            hand.Rig.Erase(6);
                        Again();
                    }

                    break;
                case < 67:
                    if (dice.Next(3) == 0)
                    {
                        Note("another page is opened");
                        Open(false);
                        outside = true;
                    }
                    else if (dice.Next(2) == 0)
                    {
                        var person = Any(Config.Links ?? []);
                        Note($"the page is asked for {person?.Name ?? "everyone else"}");
                        hand.Page.ShowPerson(person?.Mine ?? string.Empty, person?.Identity ?? string.Empty);
                        outside = true;
                    }

                    break;
                case < 68:
                    size = Widths()[dice.Next(3)];
                    Note($"the window is {size.X}x{size.Y}");
                    hand.Rig.Size(size);
                    wheeled = true;
                    Frame();
                    break;
                default:
                    Happens();
                    if (dice.Next(3) == 0)
                        Thread.Sleep(25);
                    break;
            }

            if (dice.Next(4) > 0)
                Tick();
            Frame();
            if (Steps % 9 == 0)
                Rests();
        }

        private void Open(bool pairs)
        {
            if (hand.Rig.Window is MainWindow main)
            {
                // A tab is laid out for some frames before it shows, and takes no click until then.
                main.Show(pairs ? MainWindow.Tab.Pairs : MainWindow.Tab.Overview);
                hand.Rig.Frames(4);
                if (pairs)
                    Again();
            }
            else
                hand.Page.Show(pairs ? SettingsWindow.Page.Pairs : SettingsWindow.Page.General);
        }

        /// <summary> With the mouse off the page and everything told: whoever is a pair, asks or is asked can be reached, and what the card says is so. </summary>
        public void Rests(bool looks = false)
        {
            if (!Drawn)
                return;
            Move(new Vector2(-10_000f));
            var wrong = new List<(string Kind, string Detail)>();
            for (var tries = 0; tries < 4; tries++)
            {
                if (tries > 0)
                    Thread.Sleep(40);
                Tick();
                Frame();
                Frame();
                Tick();
                wrong = Untrue();
                if (wrong.Count == 0)
                    break;
            }

            foreach (var (kind, detail) in wrong)
                Breach(kind, detail);
            if (looks)
                Looks();
        }

        private List<(string, string)> Untrue()
        {
            var wrong = new List<(string, string)>();
            var links = Config.Links ?? [];
            var finds = (string)typeof(SettingsWindow).GetField("pairsFind", AnyOf)!.GetValue(hand.Page)!;
            var (requests, session, on) = (Config.PairingEnabled ? Pairing.Requests : [], Pairing.Session, Config.PairingEnabled);
            string[] names = [.. shot.Rows.Where(row => row.Group is "Here" or "Away" or "Your pairs").Select(row => row.Name)];
            if (finds.Trim().Length == 0)
            {
                foreach (var link in links.DistinctBy(link => link.Identity))
                {
                    if (!names.Contains(link.Name) && !(Pairing.IsLight(link.Identity) && shot.At.ContainsKey("more")))
                        wrong.Add(("a pair stands nowhere", $"{link.Name}; light {Pairing.IsLight(link.Identity)}, near {people.Exists(one => one.Name == link.Name && IsNear(one))}, kept away {Pairing.IsKeptAway(link.Identity)}; on \"{shot.Sign}\", list {string.Join(", ", names)}"));
                }

                foreach (var name in names)
                {
                    if (!links.Exists(link => link.Name == name) && people.Find(one => one.Name == name) is { } stranger && Pairing.IsKeptAway(stranger.Identity))
                        wrong.Add(("somebody kept away stands in the list", $"{name}; {shot.Sign}"));
                }
            }

            foreach (var twice in shot.Rows.Where(row => row.Group is "Asks" or "Asked").GroupBy(row => row.Name).Where(group => group.Count() > 1))
                wrong.Add(("somebody has two rows at the top", $"{twice.Key}: {string.Join(", ", twice.Select(row => row.Sign))}"));
            foreach (var request in requests)
            {
                // A card without a list beside it leads to the next question by an answer, and one behind the cog by the way back.
                if (!shot.Rows.Exists(row => row.Group == "Asks" && row.Name == request.Name) && !(shot.View == "Asks" && shot.Title == request.Name) && (shot.List || shot.Steps))
                    wrong.Add(("a question can't be reached", $"{request.Name} on \"{shot.Sign}\""));
            }

            if (session is { Stage: not PairingStage.Failed } or { Auto: false } && !shot.Rows.Exists(row => row.Group is "Asked" or "Failed" && row.Name == session.TheirName) && shot.View is not ("Running" or "Failed") && (shot.List || shot.Steps))
                wrong.Add(("a request can't be reached", $"{session.TheirName} {session.Stage} on \"{shot.Sign}\""));

            bool Paired(string first) => links.Exists(link => link.Name.StartsWith(first, StringComparison.Ordinal));
            var kept = (Config.AutoPairSkip ?? []).Concat(Config.EveryoneSkip ?? []).ToHashSet();
            var about = shot.Title.Split(' ')[0];
            var gone = typeof(SettingsWindow).GetField("sentOff", AnyOf)!.GetValue(hand.Page) is { } off ? (PairLink?)off.GetType().GetProperty("Link")!.GetValue(off) : null;
            if (shot.Title.Contains("is removed", StringComparison.Ordinal) && (gone == null || links.Exists(link => link.Identity == gone.Identity && link.Mine == gone.Mine) || !kept.Contains(gone.Identity)))
                wrong.Add(("the card says removed of somebody who is not", $"\"{shot.Title}\", a pair {Paired(about)}"));
            if (shot.Title.Contains("is kept away", StringComparison.Ordinal) && !kept.Any(who => who.StartsWith(about, StringComparison.Ordinal)))
                wrong.Add(("the card says kept away of somebody who is not", $"\"{shot.Title}\", a pair {Paired(about)}"));
            if (shot.View == "Paired" && !Paired(shot.Title.Split(' ')[2]))
                wrong.Add(("the card says paired of somebody who is not", shot.Title));
            if (shot.Text.Contains("back in a moment", StringComparison.Ordinal) && kept.Any(who => who.StartsWith(about, StringComparison.Ordinal)))
                wrong.Add(("the card says back of somebody kept away", shot.Title));
            if (shot.View == "Somebody" && shot.Person.Length > 0 && !links.Exists(link => link.Name == shot.Person))
                wrong.Add(("the card is of a pair that is none", shot.Person));
            if (shot.View == "Running" && session is not { Stage: not PairingStage.Failed })
                wrong.Add(("the card says a request runs and none does", shot.Title));
            if (shot.View is "Somebody" or "Add" && shot.Text.Contains("Paired until you part", StringComparison.Ordinal) && !Pairing.LightsHere.Exists(light => light.Link.Name == shot.Title))
                wrong.Add(("the card says paired until you part of somebody not met", shot.Title));
            if (shot.View is "Somebody" or "Add" && shot.Text.Contains("Not paired with you", StringComparison.Ordinal) && people.Find(one => one.Name == shot.Title) is { } none && Pairing.IsPaired(none.Identity))
                wrong.Add(("the card says not paired of a pair", shot.Title));
            if (shot.View == "Add" && shot.Text.Contains("does not work any more", StringComparison.Ordinal) && links.Find(link => link.Name == shot.Title && link.IsFor(Pairing.Identity)) is { } works && Pairing.StatusOf(works) is { Received: not { Length: 0 }, Problem.Length: 0 })
                wrong.Add(("the card says broken of a pair that works", $"{shot.Title}, light {Pairing.IsLight(works.Identity)}"));
            if (shot.View == "Running" && shot.Text.Contains("Found each other", StringComparison.Ordinal) && session is { Stage: PairingStage.Starting or PairingStage.WaitingForThem } && people.Find(one => one.Identity == session.Theirs) is { Tried: false })
                wrong.Add(("the card says the two found each other and nobody answered", $"{shot.Title}, {session.Stage}"));
            foreach (var row in shot.Rows.Where(row => row.Group is "Here" or "Away"))
            {
                var there = people.Find(one => one.Name == row.Name);
                if (row.Here && there != null && !IsNear(there))
                    wrong.Add(("somebody far off is shown as here", $"{row.Name}, {shot.Sign}"));
                if (!row.Here && links.Find(link => link.Name == row.Name && link.IsFor(Pairing.Identity)) is { } link && Pairing.IsHere(link) && !Pairing.IsLight(link.Identity))
                    wrong.Add(("a pair who is here is shown as away", $"{row.Name}, {shot.Sign}"));
            }

            if (hand.Now.Head != (on ? "Pairing is on" : "Pairing is off"))
                wrong.Add(("the head is wrong", hand.Now.Head));
            if (!on && shot.Rows.Exists(row => row.Here && row.Group != "Step"))
                wrong.Add(("somebody is here with pairing off", string.Join(", ", shot.Rows.Where(row => row.Here).Select(row => row.Name))));
            if (!Config.AdultContent && hand.Rig.Words().FirstOrDefault(run => run.Shows && (run.Text.Contains("18", StringComparison.Ordinal) || run.Text.Contains("cum", StringComparison.OrdinalIgnoreCase) || run.Text.Contains("adult", StringComparison.OrdinalIgnoreCase))) is { Text: not null } grown)
                wrong.Add(("a word for adults with adult content off", $"\"{grown.Text}\" on \"{shot.Sign}\""));
            if (hand.Said().Length + hand.Said(list: true).Length < 12)
                wrong.Add(("nothing to read", shot.Sign));
            return wrong;
        }

        /// <summary> Words that are cut or lie over each other, once everything is at rest. </summary>
        private void Looks()
        {
            Later(2000);
            hand.Rig.Settle();
            shot = Take();
            Count("looked over");
            // Whoever comes or asks meanwhile moves a row away under the look: what is wrong stays wrong.
            var lies = PairsLies(hand.Rig);
            if (lies.Count > 0)
                lies = [.. lies.Intersect(PairsLies(hand.Rig))];
            foreach (var lie in lies.Where(lie => !lie.StartsWith("\"Pairing with", StringComparison.Ordinal) && !lie.Contains(": did", StringComparison.Ordinal) && !(lie.Contains("somebody on the picture", StringComparison.Ordinal) && Ui.PagesSeen!.Any(static part => part.Value.At > 0f))))
                Breach("it looks wrong", $"{lie}; {size.X}x{size.Y}, \"{shot.Sign}\", 18+ {Config.AdultContent}");
            Again();
        }

        /// <summary> Frames went by that nobody looked at: as if the card had turned in the last one. </summary>
        private void Again()
        {
            hand.Rig.Frames(1);
            shot = Take();
            (turnedAt, movedAt, stood, cardHeld, sinceClick) = (0, Now, string.Empty, false, 100);
        }

        public void Save(string name) => hand.Rig.Save(name);

        public void Done()
        {
            foreach (var person in people)
            {
                Quits(person);
                person.Key.Dispose();
            }

            evening.Done();
            Pairing.Dispose();
        }
    }

    private static void PairsChance(Action<string, bool> check)
    {
        var seed = int.TryParse(Environment.GetEnvironmentVariable("ENTWINE_SEED"), out var asked) ? asked : 1;
        var steps = int.TryParse(Environment.GetEnvironmentVariable("ENTWINE_STEPS"), out var many) ? many : 1500;
        var paces = new[] { typeof(PairService), typeof(PairRequests), typeof(Strangers), typeof(AutoPairs), typeof(PairSync), typeof(PairLive) }
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Static).Where(one => one.PropertyType == typeof(TimeSpan) && one.CanWrite)).Select(one => (one, one.GetValue(null))).ToList();
        (PairService.RoundEvery, PairRequests.RetryAfter, PairRequests.NearGrace) = (TimeSpan.FromMilliseconds(12), TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(400));
        (Strangers.RetryAfter, Strangers.MakeAgainAfter, Strangers.KeptFor) = (TimeSpan.FromMilliseconds(60), TimeSpan.FromMilliseconds(200), TimeSpan.FromSeconds(4));
        (AutoPairs.RetryAfter, PairService.AutoRetryAfter) = (TimeSpan.FromMilliseconds(60), TimeSpan.FromSeconds(2));
        (PairSync.FetchEvery, PairSync.FetchRetryAfter, PairSync.RetryAfter) = (TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(80), TimeSpan.FromMilliseconds(80));
        var (all, clicks, changes, evenings) = (0, 0, 0, 0);
        var found = new SortedDictionary<string, (int Times, List<string> Says)>(StringComparer.Ordinal);
        ChancePlayer? player = null;
        var threw = 0;
        void Breach(string kind, string detail, List<string> trace)
        {
            var (times, says) = found.TryGetValue(kind, out var had) ? had : (0, []);
            if (times < 3)
            {
                says.Add($"{detail}\n        {string.Join("\n        ", trace)}");
                player?.Save($"chance-{seed}-{kind.Replace(' ', '-').Replace('+', 'p')}-{times}");
            }

            found[kind] = (times + 1, says);
        }

        ChancePlayer.Did.Clear();
        var whole = Stopwatch.StartNew();
        try
        {
            while (all < steps && threw < 3 && whole.Elapsed < TimeSpan.FromSeconds(80))
            {
                var dice = new Random(seed * 1000 + evenings);
                player = new ChancePlayer(dice, tab: (seed + evenings) % 3 == 0, Breach);
                evenings++;
                try
                {
                    for (var i = 0; i < 500 && all < steps && whole.Elapsed < TimeSpan.FromSeconds(80); i++, all++)
                    {
                        player.Step();
                        if (i % 60 == 59)
                            player.Rests(looks: true);
                    }
                }
                catch (Exception e)
                {
                    threw++;
                    Breach("it threw", e.ToString(), []);
                }

                (clicks, changes) = (clicks + player.Clicks, changes + player.Changes);
                player.Done();
            }
        }
        finally
        {
            foreach (var (one, was) in paces)
                one.SetValue(null, was);
        }

        if (Environment.GetEnvironmentVariable("ENTWINE_SAY") == "1")
            Console.WriteLine($"  {string.Join("\n  ", ChancePlayer.Did.Select(one => $"{one.Value,6} {one.Key}"))}");
        foreach (var (kind, (times, says)) in found)
        {
            foreach (var one in says)
                Console.WriteLine($"  {kind}: {one}");
            check($"by chance (seed {seed}): {kind}, {times} times", false);
        }

        check(string.Create(CultureInfo.InvariantCulture, $"by chance (seed {seed}): {all} steps on {evenings} evenings, {clicks} clicks and {changes} changes by them in {whole.Elapsed.TotalSeconds:0} s"), all > 0 && changes > 0);
    }

    /// <summary> What chance found, each in as few steps as it takes. ENTWINE_STATE=clicks-found. </summary>
    private static void PairsFoundClicks(Action<string, bool> check)
    {
        // The list comes or goes beside a card that stays: all on it lies somewhere else then.
        foreach (var tab in new[] { false, true })
        {
            var where = tab ? "as a tab" : "in the settings";
            var alone = new PairsEvening(PairStage.Everyone, near: false, away: false);
            alone.Config.Links = [];
            alone.Meet(["Lena Fair"], []);
            var first = new PairsHand(alone, tab);
            first.Rig.Click(first.Now.At["cog"]);
            var (names, step) = (first.Names.Length, first.Now.At["By asking"]);
            first.Rig.Click(step, stays: true);
            first.Rig.Click(step, stays: true);
            check($"{where}: with nobody but one just met in the list, a double click on By asking picks that ({alone.Config.Stage}; {names} in the list, then {first.Names.Length}; By asking at {step.X:0}, then {first.Now.At["By asking"].X:0})", alone.Config.Stage == PairStage.ByHand);
            alone.Done();

            alone = new PairsEvening(PairStage.Everyone, near: false, away: false);
            alone.Config.Links = [];
            alone.Tick(() => true);
            first = new PairsHand(alone, tab);
            first.Rig.Click(first.Now.At["cog"]);
            first.Press("What everyone else may do");
            Thread.Sleep(600);
            var stop = first.Rig.Bar("close").At[1];
            first.Rig.Hover(stop);
            alone.Meet(["Lena Fair"], []);
            first.Rig.Frames(1);
            first.Rig.Click(stop, stays: true);
            check($"{where}: a click on As friends for everyone else, just as the first one is met and the list comes, picks nothing else ({PairRules.ForRest(alone.Config).Close}; As friends at {stop.X:0}, then {first.Rig.Bar("close").At[1].X:0})",
                PairRules.ForRest(alone.Config).Close is PairClose.All or PairClose.Friends);
            alone.Done();

            // Turn on, twice. The cog comes to lie under its left half.
            alone = new PairsEvening(PairStage.ByHand, near: false, away: false);
            alone.Config.Links = [];
            alone.Pairing.SetStage(PairStage.Off);
            alone.Game.PairingTick();
            first = new PairsHand(alone, tab);
            var on = first.Now.At["switch"] - new Vector2(8f, 0f);
            first.Rig.Click(on, stays: true);
            first.Rig.Click(on, stays: true);
            first.Rig.Frames(2);
            check($"{where}: a double click on Turn on turns pairing on and opens nothing ({alone.Config.Stage}, \"{first.Card}\")", alone.Config.Stage == PairStage.ByHand && StepsOf(first).Length > 0);
            alone.Done();
        }

        // Somebody clicked in the game who is met a moment later, while the pairs are away.
        var evening = new PairsEvening(PairStage.Everyone, near: false);
        var hand = new PairsHand(evening);
        var rig = hand.Rig;
        rig.Frames(3);
        Put(hand.Page, "namesSettle", 0L);
        evening.Game.Target = evening.Comes("Lena Fair");
        evening.Tick(() => true);
        rig.Frames(3);
        var before = hand.Card;
        rig.Hover(hand.Now.At["Ask to pair"]);
        evening.Game.Players.Clear();
        evening.Meet(["Lena Fair"], []);
        rig.Frames(3);
        check($"somebody clicked in the game stays on the card as they are met and get a place in the list ({before}, {hand.Card})", before == "Add Lena Fair" && hand.Card.EndsWith("Lena Fair", StringComparison.Ordinal));
        evening.Done();

        // Somebody clicked in the game and asked, who does not answer while the user is at the card that is there by itself.
        evening = new PairsEvening(PairStage.ByHand);
        hand = new PairsHand(evening);
        rig = hand.Rig;
        evening.Game.Target = evening.Comes("Kit Harrow", FakeGame.HomeWorld, FakeGame.HomeWorldName);
        evening.Tick(() => true);
        evening.Pairing.StartPairing();
        evening.Tick(() => evening.Pairing.Session?.Stage == PairingStage.WaitingForThem);
        rig.Click(hand.Now.At["cog"]);
        Reopen(hand);
        before = hand.Card;
        rig.Click(rig.Bar("close").At[1], stays: true);
        evening.Fails("No answer from Kit Harrow. Maybe pairing is off for them, or they let nobody ask.");
        evening.Game.PairingTick();
        rig.Frames(3);
        check($"the card of the first one stays under the mouse as somebody clicked in the game does not answer ({before}, {hand.Card})", before == "Somebody Mira Sol" && hand.Card == before);
        evening.Done();

        // Asked by hand while the page still asks whether to ask them.
        evening = new PairsEvening(PairStage.AutoAsk);
        hand = new PairsHand(evening);
        rig = hand.Rig;
        evening.Game.Target = evening.Synced("Ivy Dunn");
        evening.Tick(() => true);
        rig.Frames(3);
        hand.PressList("add");
        hand.Press("Ask to pair");
        evening.Tick(() => evening.Pairing.Session?.Stage == PairingStage.WaitingForThem);
        rig.Frames(3);
        check($"somebody of the sync plugin asked from Add a friend: the card says that they were asked ({hand.Card}: \"{hand.Now.Text}\")", hand.Card == "Running Asked Ivy" && hand.Now.Text == "They have three minutes to say yes.");
        evening.Done();

        // Resume, twice, for somebody who is no pair: Ask to pair comes in its place.
        evening = new PairsEvening(PairStage.ByHand, away: false);
        hand = new PairsHand(evening);
        rig = hand.Rig;
        var tali = evening.Link("Tali Moon");
        evening.Pairing.Pause(tali.Mine, tali.Identity, null);
        hand.Pick("Tali Moon");
        hand.Press("bin");
        hand.Press("bin");
        evening.Game.Target = evening.Game.Players.First(player => player.Name == "Tali Moon");
        evening.Tick(() => true);
        hand.PressList("add");
        Thread.Sleep(600);
        var resume = hand.Now.At["Resume"] + new Vector2(0f, 7f);
        rig.Click(resume, stays: true);
        rig.Click(resume, stays: true);
        check($"a double click on Resume asks nobody to pair (\"{evening.Pairing.Session?.TheirName}\", {hand.Card})", evening.Pairing.Session == null && !evening.Pairing.IsPaused(tali.Identity));
        evening.Done();

        // Removed, pairing off, and Undo once the list lies still.
        evening = new PairsEvening(PairStage.ByHand, away: false);
        hand = new PairsHand(evening);
        rig = hand.Rig;
        hand.Pick("Tali Moon");
        hand.Press("bin");
        hand.Press("bin");
        hand.Press("switch");
        evening.Game.PairingTick();
        rig.Frames(3);
        Put(hand.Page, "namesSettle", 0L);
        hand.Press("Undo");
        rig.Frames(5);
        check($"Undo with pairing off brings them back in the list too ({hand.Card}; {string.Join(", ", hand.Names)})", hand.Card == "Somebody Tali Moon" && hand.Names.Contains("Tali Moon"));
        evening.Done();

        // A pair the other side ended, met on Anyone near, who walked off.
        evening = new PairsEvening(PairStage.Everyone, away: false);
        evening.EndsAndMeets("Zara Vale");
        hand = new PairsHand(evening);
        evening.Game.Players.RemoveAll(player => player.Name == "Zara Vale");
        evening.Tick(() => !evening.Pairing.LightsHere.Exists(one => one.Link.Name == "Zara Vale"));
        Reopen(hand);
        check($"a pair who ended it, was met and walked off is in the list once the page is opened anew ({string.Join(", ", hand.Names)})", hand.Names.Contains("Zara Vale"));
        evening.Done();

        // Met with 18+ on, walked off, and then adult content goes off.
        evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        hand = new PairsHand(evening);
        evening.Leave("Lena Fair");
        hand.Rig.Frames(3);
        var far = hand.Row("Lena Fair").Sign;
        evening.Config.AdultContent = false;
        evening.Game.PairingTick(100);
        hand.Rig.Frames(3);
        check($"nobody in the list has 18+ behind the name with adult content off (\"{far}\", then \"{hand.Row("Lena Fair").Sign}\")", !hand.Said(list: true).Contains("18+", StringComparison.Ordinal));
        evening.Done();

        // Removed, asked by them, and accepted on the pop-up: a minute later.
        evening = new PairsEvening(PairStage.ByHand, away: false);
        hand = new PairsHand(evening);
        rig = hand.Rig;
        hand.Pick("Tali Moon");
        hand.Press("bin");
        hand.Press("bin");
        rig.Frames(3);
        evening.Asks(evening.Game.Players.First(player => player.Name == "Tali Moon"));
        evening.Prompts.Answer(PairCrypto.Identity("Tali Moon", 42), true);
        evening.Tick(() => evening.Pairing.IsPaired(PairCrypto.Identity("Tali Moon", 42)));
        rig.Frames(4);
        before = hand.Card;
        typeof(PairService).GetProperty(nameof(PairService.JustPairedAt))!.SetValue(evening.Pairing, evening.Pairing.JustPairedAt - 61_000);
        rig.Frames(4);
        check($"somebody removed who is a pair again by the pop-up is not called removed a minute later ({before}; {hand.Card})", before == "Paired You and Tali are paired" && !hand.Card.Contains("removed", StringComparison.Ordinal));
        evening.Done();

        // What came by itself in the frame after a click in the list.
        evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        hand = new PairsHand(evening);
        rig = hand.Rig;
        var ivy = evening.Comes("Ivy Dunn");
        evening.Game.PairingTick();
        rig.Down(hand.Row("Tali Moon").At);
        rig.Frames(1);
        rig.Up();
        using var stops = new CancellationTokenSource();
        _ = new PairingSession(evening.Game.Mailbox, RandomNumberGenerator.GetBytes(32), ivy.Identity, evening.Game.Identity, evening.Game.LocalName, FakeGame.HomeWorldName).RunAsync(stops.Token);
        rig.Frames(1);
        evening.Tick(() => evening.Pairing.Requests.Count > 0);
        rig.Frames(1);
        before = hand.Card;
        rig.Click(hand.Now.At["Decline"]);
        check($"a question in the frame after a click on a name takes no click at once either ({before}; {evening.Pairing.Requests.Count} still asks)", before == "Asks Ivy Dunn" && evening.Pairing.Requests.Count == 1);
        stops.Cancel();
        evening.Done();

        // The box that looks for a name, left empty, and a click on a name under it.
        evening = new PairsEvening(PairStage.ByHand);
        hand = new PairsHand(evening);
        rig = hand.Rig;
        rig.Click(hand.Now.At["find"]);
        rig.Frames(4);
        var dara = hand.Row("Dara Finn").At;
        rig.Click(dara, stays: true);
        rig.Frames(2);
        check($"with the empty box to find a name open a click on a name shows them ({hand.Card}; Dara at {dara.Y}, then {hand.Row("Dara Finn").At.Y})", hand.Card == "Somebody Dara Finn");
        evening.Done();

        // Paired while the mouse lies on the list.
        evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        hand = new PairsHand(evening);
        rig = hand.Rig;
        var nia = evening.Comes("Nia Rowe", 56, "Lich");
        evening.Asks(nia);
        rig.Frames(3);
        hand.Press("Accept");
        rig.Frames(3);
        var ana = hand.Row("Ana Brook").At;
        rig.Hover(ana);
        evening.Tick(() => evening.Pairing.IsPaired(nia.Identity));
        rig.Frames(3);
        check($"a new pair moves no name while the mouse is on the list ({ana.Y}, {hand.Row("Ana Brook").At.Y})", hand.Row("Ana Brook").At == ana);
        evening.Done();
    }

    /// <summary> A few more double clicks, and words that have to agree. ENTWINE_STATE=clicks-verify. </summary>
    private static void PairsVerifyClicks(Action<string, bool> check)
    {
        foreach (var tab in new[] { false, true })
        {
            var alone = new PairsEvening(PairStage.Everyone, near: false, away: false);
            alone.Config.Links = [];
            alone.Meet(["Lena Fair"], []);
            var first = new PairsHand(alone, tab);
            first.Rig.Click(first.Now.At["cog"]);
            var step = first.Now.At["Synced people too"];
            first.Rig.Click(step, stays: true);
            first.Rig.Click(step, stays: true);
            check($"tab {tab}: a double click on Synced people too leaves Anyone near ({alone.Config.Stage}; {step.X:0}, then {first.Now.At["Synced people too"].X:0} and Anyone near {first.Now.At["Anyone near too"].X:0})", alone.Config.Stage == PairStage.AutoAsk);
            alone.Done();
        }

        // The question whether to ask, answered with yes: the row and the card.
        var evening = new PairsEvening(PairStage.AutoAsk);
        var hand = new PairsHand(evening);
        evening.Synced("Ivy Dunn");
        hand.Rig.Frames(3);
        var before = hand.Card;
        hand.Press("Ask to pair");
        evening.Tick(() => evening.Pairing.Session?.Stage == PairingStage.WaitingForThem);
        hand.Rig.Frames(3);
        var words = string.Join(" / ", hand.Now.Rows.Where(row => row.Group == "Asked").Select(row => row.Sign));
        check($"after yes to Ask Ivy the row says what the card says ({before}; {hand.Card}: \"{hand.Now.Text}\"; row \"{words}\")", words == "Asked Ivy" && hand.Card == "Running Asked Ivy");
        evening.Done();

        // Took their question back just before Accept.
        evening = new PairsEvening(PairStage.ByHand);
        hand = new PairsHand(evening);
        var nia = evening.Comes("Nia Rowe", 56, "Lich");
        var stop = evening.Asks(nia);
        hand.Rig.Frames(3);
        before = hand.Card;
        hand.Ready();
        var accept = hand.Now.At["Accept"];
        hand.Rig.Down(accept);
        hand.Rig.Frames(1);
        stop.Cancel();
        hand.Rig.Up();
        hand.Rig.Frames(1);
        for (var i = 0; i < 40; i++)
        {
            evening.Game.PairingTick();
            Thread.Sleep(100);
        }

        hand.Rig.Frames(3);
        var early = hand.Card;
        for (var i = 0; i < 70; i++)
        {
            evening.Game.PairingTick();
            Thread.Sleep(100);
        }

        hand.Rig.Frames(3);
        check($"accepted what was taken back ({before}; after 4 s {early}; after 11 s {hand.Card}: \"{hand.Now.Text}\", {evening.Pairing.Session?.Stage})", !hand.Now.Text.Contains("Found each other", StringComparison.Ordinal));
        evening.Done();

        // The only pair ended it, was met, and walked off.
        evening = new PairsEvening(PairStage.Everyone, away: false);
        evening.Config.Links!.RemoveAll(link => link.Name != "Zara Vale");
        evening.EndsAndMeets("Zara Vale");
        hand = new PairsHand(evening);
        before = string.Join(", ", hand.Names);
        evening.Game.Players.RemoveAll(player => player.Name == "Zara Vale");
        evening.Tick(() => !evening.Pairing.LightsHere.Exists(one => one.Link.Name == "Zara Vale"));
        hand.Rig.Frames(3);
        var open = string.Join(", ", hand.Now.Rows.Select(row => $"{row.Name} [{row.Group}]"));
        Reopen(hand);
        check($"the only pair is still in the list ({before}; walked off, page open: {open}; opened anew: {string.Join(", ", hand.Now.Rows.Select(row => $"{row.Name} [{row.Group}]"))})", hand.Names.Contains("Zara Vale"));
        evening.Done();

        // Adult content off in the settings with the page in the same window: opened anew by that.
        evening = new PairsEvening(PairStage.Everyone, met: MetByAll);
        hand = new PairsHand(evening);
        evening.Leave("Lena Fair");
        hand.Rig.Frames(3);
        var far = hand.Row("Lena Fair").Sign;
        evening.Config.AdultContent = false;
        evening.Game.PairingTick(100);
        Reopen(hand);
        check($"adult content off on General in the same window (grey \"{far}\", then {(hand.Names.Contains("Lena Fair") ? "still listed" : "not listed")})", !hand.Said(list: true).Contains("18+", StringComparison.Ordinal));
        evening.Done();

        // Clicked in the game before the page was opened, and met then.
        evening = new PairsEvening(PairStage.Everyone, near: false);
        evening.Game.Target = evening.Comes("Lena Fair");
        evening.Tick(() => true);
        hand = new PairsHand(evening);
        Put(hand.Page, "namesSettle", 0L);
        before = hand.Card;
        evening.Game.Players.Clear();
        evening.Meet(["Lena Fair"], []);
        hand.Rig.Frames(3);
        check($"clicked before the page was opened, then met ({before}, {hand.Card})", hand.Card.EndsWith("Lena Fair", StringComparison.Ordinal));
        evening.Done();
    }
}
