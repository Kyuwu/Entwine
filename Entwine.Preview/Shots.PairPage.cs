using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The card about the user and a pair: every state as a picture, a click on every stop, and that it is as long in each of them. </summary>
internal static partial class Shots
{
    /// <summary> One window that stays open from click to click, in the size and scale given. </summary>
    private sealed class PairRig
    {
        public readonly Window Window;
        private readonly Screen screen;
        private readonly Vector2 at = new(20f, 20f);
        private Vector2 size;

        public PairRig(Window window, Vector2 size, float scale = 1f)
        {
            (Window, this.size) = (window, size * scale * Zoom);
            screen = new Screen((int)this.size.X + 40, (int)this.size.Y + 40, fonts, scale * Zoom);
            var icons = screen;
            Theme.PushIconFont = () =>
            {
                ImGui.PushFont(icons.IconFont);
                return FontPop.Instance;
            };
            (Ui.PagesSeen, Ui.StageRowsSeen, PairPicture.BonesSeen) = (new(), [], []);
            Frames(8);
        }

        public static SettingsWindow.PersonSeen Page => SettingsWindow.PersonPageSeen!;

        /// <summary> The bars as last drawn, by their names. </summary>
        public (string Id, Vector2[] At, int Picked, float Filled, string Words, bool Still) Bar(string id) => Ui.StageRowsSeen!.Last(row => row.Id == id);

        public bool HasBar(string id) => Ui.StageRowsSeen!.Exists(row => row.Id == id);

        public void Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                Ui.StageRowsSeen!.Clear();
                PairPicture.BonesSeen!.Clear();
                screen.Frame(() =>
                {
                    Window.PreDraw();
                    ImGui.SetNextWindowPos(at);
                    ImGui.SetNextWindowSize(size);
                    ImGui.Begin(Window.WindowName, Window.Flags | ImGuiWindowFlags.NoCollapse);
                    Window.Draw();
                    ImGui.End();
                    Window.PostDraw();
                });
            }
        }

        /// <summary> The hand in pieces, without a frame in between: where the mouse is, the button down and up, the wheel, and how large the window is. </summary>
        public void Mouse(Vector2 to) => screen.MoveMouse(to);

        public void Down(Vector2 where) => screen.Press(where);

        public void Up() => screen.Release();

        public void Turn(Vector2 where, float amount) => screen.Wheel(where, amount);

        public void Size(Vector2 to) => size = to * Zoom;

        public void Click(Vector2 where, bool stays = false)
        {
            screen.Press(where);
            Frames(2);
            screen.Release();
            Frames(2);
            if (!stays)
                Away();
        }

        /// <summary> Turns the wheel over the right part of the window. </summary>
        public void Wheel(float amount)
        {
            screen.Wheel(at + new Vector2(size.X * 0.75f, size.Y * 0.7f), amount);
            Frames(4);
            Away();
        }

        public void Away()
        {
            screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            Frames(2);
        }

        public void Hover(Vector2 where)
        {
            screen.MoveMouse(where);
            Frames(4);
        }

        /// <summary> Long enough for the picture and the bars to have come to rest. </summary>
        public void Settle() => Frames(90);

        /// <summary> What stands on the screen now, word by word as it was drawn. </summary>
        public List<DrawnWords.Run> Words() => DrawnWords.Read(screen);

        /// <summary> Turns the wheel with the mouse at a place. </summary>
        public void Wheel(Vector2 where, float amount)
        {
            screen.Wheel(where, amount);
            Frames(4);
        }

        public void Erase(int letters)
        {
            for (var i = 0; i < letters * 2; i++)
            {
                ImGui.GetIO().AddKeyEvent(ImGuiKey.Backspace, i % 2 == 0);
                Frames(1);
            }
        }

        /// <summary> Types into whatever box has the keyboard. </summary>
        public void Type(string text)
        {
            foreach (var letter in text)
                ImGui.GetIO().AddInputCharacter(letter);
            Frames(3);
        }

        public void Save(string name)
        {
            var file = Path.Combine(output, name + ".png");
            screen.Save(file);
            Console.WriteLine(file);
        }

        public (float At, float Most, float Length) Scroll(string page) => Ui.PagesSeen!.TryGetValue(page, out var seen) ? seen : default;

        public static void Done() => (Ui.PagesSeen, Ui.StageRowsSeen, PairPicture.BonesSeen) = (null, null, null);
    }

    /// <summary> Somebody paired with, whose box says that their Entwine is of today; one made with <see cref="FakeGame.Paired"/> alone is from before. </summary>
    private static PairLink PairedOfToday(FakeGame game, string name, int at, uint world, string worldName)
    {
        var setup = CharacterSetup.CreateDefault(name);
        setup.Sanitize();
        game.Player(name, at, world, worldName);
        var link = game.Paired(name, world, worldName);
        var address = PairCrypto.BoxAddress(link.SecretBytes()!, link.Identity);
        game.Mailbox.Plant(MailKind.Box, address, PairCrypto.Seal(link.SecretBytes()!, link.Identity, address,
            new BoxContent(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), link.Identity, ShareCode.EncodeForPairs(setup), Knows: ToolsWire.ThisBuild)));
        return link;
    }

    private static FakeGame PairPageGame()
    {
        var game = Populated();
        game.Config.AdultContent = true;
        game.Config.PairingEnabled = true;
        PairedOfToday(game, "Lina Faye", 50, 42, "Phoenix");
        var mira = CharacterSetup.CreateDefault("Mira Sol");
        mira.Sanitize();
        game.Player("Mira Sol", 12, 42, "Phoenix");
        game.Paired("Mira Sol", 42, "Phoenix", mira);
        game.Paired("Kio Aster", 56, "Lich");
        game.Paired("Nym Tavi", FakeGame.HomeWorld, FakeGame.HomeWorldName);
        WaitFor(() =>
        {
            game.PairingTick();
            return game.Pairing.KeepsCum(PairCrypto.Identity("Lina Faye", 42)) == true && game.Pairing.KeepsCum(PairCrypto.Identity("Mira Sol", 42)) == false;
        });
        System.Threading.Thread.Sleep((int)SyncFeedback.ShowFor + 200);
        game.PairingTick();
        return game;
    }

    private static PairLink LinkNamed(FakeGame game, string name) => game.Config.Links!.First(link => link.Name == name);

    /// <summary> Returns how many of the checks failed. </summary>
    private static int PairPage()
    {
        var (passed, failed) = (0, 0);
        var say = Environment.GetEnvironmentVariable("ENTWINE_SAY") == "1";
        void Check(string name, bool ok)
        {
            (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
            if (say || !ok)
                Console.WriteLine($"{(ok ? "ok  " : "FAIL")}  pair page: {name}");
        }

        var made = PairPageGame();
        PairPagePictures(made);
        PairPageClicks(made, Check);
        PairPageLists(Check);
        PairPauseChecks(Check);
        PairRig.Done();
        SettingsWindow.PairsNow = null;
        PairRules.Now = static () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Console.WriteLine($"the page about a pair: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> Nothing picked for anybody, nobody paused, and no yes. </summary>
    private static void ForgetPicks(FakeGame game)
    {
        game.Config.PairRules = [];
        foreach (var link in game.Config.Links ?? [])
            (link.Yes, link.AsksAgain) = (PairPlays.Ask, false);
        game.PairingTick();
    }

    /// <summary> A click on every stop and every button of the card, and that nothing on it moves for any of them. </summary>
    private static void PairPageClicks(FakeGame game, Action<string, bool> check)
    {
        ForgetPicks(game);
        var (config, pairing, lina) = (game.Config, game.Pairing, LinkNamed(game, "Lina Faye"));
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Pairs, "Aria Vale");
        var now = SettingsWindow.PairsNow = new();
        var rig = new PairRig(settings, new Vector2(800, 580));
        PairRule Rule() => PairRules.For(config, lina.Mine, lina.Identity);
        Vector2 Row(string name) => SettingsWindow.PairLinesSeen.First(row => row.Name == name).At;

        var lines = SettingsWindow.PairLinesSeen.Select(row => (row.Name, row.Line)).ToList();
        check($"all four are on the list, and as it comes none has choices of their own ({string.Join("; ", lines)})", lines.Count == 4 && lines.All(row => row.Line.Length == 0));
        rig.Click(Row("Lina Faye"));
        check($"a click on a name shows their card ({SettingsWindow.PersonPageSeen?.Name}, {SettingsWindow.PersonPageSeen?.Pill})", SettingsWindow.PersonPageSeen is { Name: "Lina Faye", Pill: "Ready", Paused: false });

        // Where everything is, and how long the card is, in every state from here on.
        var (stops, first) = (rig.Bar("close").At.Concat(rig.Bar("plays").At).Concat(rig.Bar("cum").At).ToArray(), PairRig.Page);
        var moved = new List<string>();
        bool Scrolls() => rig.Scroll("settings").Most > 0f || rig.Scroll("pairperson") is not { Length: > 0f, Most: 0f };
        void Same(string when)
        {
            var page = SettingsWindow.PersonPageSeen;
            var bars = rig.Bar("close").At.Concat(rig.Bar("plays").At).Concat(rig.Bar("cum").At).ToArray();
            if (page == null || !bars.SequenceEqual(stops) || page.Height != first.Height || page.PauseAt != first.PauseAt || page.BinAt != first.BinAt || page.BackAt != first.BackAt || Scrolls())
                moved.Add(when);
        }

        check(FormattableString.Invariant($"the whole card fits the settings window as it first opens ({first.Height:0} px, {rig.Scroll("pairperson").Most:0} to scroll)"), first.Height > 300f && !Scrolls());
        check($"as it comes nothing is picked: \"{first.First}\", with no way back to everyone else", first is { First: "Same as everyone else.", Second: "" } && first.LikeAt == default && !PairRules.IsOwn(config, lina.Mine, lina.Identity));

        foreach (var close in new[] { PairClose.HandsOff, PairClose.Friends, PairClose.Everyday, PairClose.All })
        {
            rig.Click(rig.Bar("close").At[(int)close]);
            Same($"close {close}");
            check($"How close, stop {(int)close + 1}: {Rule().Close}, \"{rig.Bar("close").Words}\"", Rule().Close == close && PairRules.IsOwn(config, lina.Mine, lina.Identity) && rig.Bar("close").Picked == (int)close && rig.Bar("close").Words == PairPicks.CloseMeans[(int)close]);
        }

        foreach (var plays in new[] { PairPlays.Always, PairPlays.Never, PairPlays.Everyday, PairPlays.Ask })
        {
            rig.Click(rig.Bar("plays").At[(int)plays]);
            Same($"plays {plays}");
            check($"Animations, {plays}: {PairRules.Plays(config, lina)}, \"{rig.Bar("plays").Words}\"", PairRules.Plays(config, lina) == plays && rig.Bar("plays").Picked == (int)plays
                && (rig.Bar("plays").Words == PairPicks.PlaysMeans("Lina", true, true)[(int)plays] || rig.Bar("plays").Words == PairPicks.PlaysMeans(string.Empty, true, true)[(int)plays]));
        }

        foreach (var cum in new[] { PairCum.Nowhere, PairCum.Body, PairCum.Inside, PairCum.Anywhere })
        {
            rig.Click(rig.Bar("cum").At[(int)cum]);
            Same($"cum {cum}");
            check($"Their cum, {cum}: {pairing.CumOf(lina.Identity)}, \"{rig.Bar("cum").Words}\"", pairing.CumOf(lina.Identity) == cum && rig.Bar("cum").Picked == (int)cum);
        }

        // More than one bar on its way at the same time: each goes on from where it is.
        rig.Settle();
        rig.Click(rig.Bar("cum").At[0]);
        rig.Click(rig.Bar("close").At[0]);
        rig.Settle();
        rig.Click(rig.Bar("close").At[3]);
        var (one, two) = (rig.Bar("close").Filled, rig.Bar("cum").Filled);
        rig.Click(rig.Bar("cum").At[3]);
        var (oneOn, twoOn) = (rig.Bar("close").Filled, rig.Bar("cum").Filled);
        rig.Settle();
        check(FormattableString.Invariant($"two bars glide to their stops at the same time ({one:0.0} and {two:0.0}, then {oneOn:0.0} and {twoOn:0.0}, at last {rig.Bar("close").Filled:0.0} and {rig.Bar("cum").Filled:0.0})"),
            one is > 1.1f and < 3.9f && oneOn > one && oneOn < 3.99f && twoOn is > 1.05f and < 3.9f && rig.Bar("close").Filled > 3.99f && rig.Bar("cum").Filled > 3.99f);

        // The mouse on another stop says what that would mean, and picks nothing.
        rig.Hover(rig.Bar("plays").At[3]);
        check($"the mouse on Always yes says what it would mean (\"{rig.Bar("plays").Words}\") and picks nothing", rig.Bar("plays") is { Words: "They all just start, 18+ ones too.", Picked: 1 } && PairRules.Plays(config, lina) == PairPlays.Ask);
        Same("the mouse on a stop");

        // What can't be picked says why.
        rig.Click(rig.Bar("plays").At[3]);
        rig.Click(rig.Bar("close").At[1]);
        rig.Settle();
        check($"as friends only everyday ones just start ({rig.Bar("plays").Picked}), their cum is off and says so (\"{rig.Bar("cum").Words}\")", rig.Bar("plays").Picked == 2 && rig.Bar("cum") is { Still: true, Picked: 0, Words: "Off, as nothing 18+ happens with Lina." });
        rig.Click(rig.Bar("cum").At[2]);
        check($"...and a click there picks nothing ({Rule().Cum})", Rule().Cum == PairCum.Anywhere);
        rig.Hover(rig.Bar("plays").At[3]);
        check($"...and Always yes says why not (\"{rig.Bar("plays").Words}\")", rig.Bar("plays").Words == "Not while nothing 18+ happens with them.");
        rig.Click(rig.Bar("close").At[0]);
        rig.Hover(rig.Bar("plays").At[2]);
        var why = rig.Bar("plays").Words;
        rig.Click(rig.Bar("plays").At[2]);
        check($"hands off: they ask, and no yes can be picked (\"{why}\", {PairRules.Plays(config, lina)})", why == "Not while it is hands off." && PairRules.Plays(config, lina) == PairPlays.Ask && rig.Bar("plays").Picked == 1);
        Same("hands off");
        rig.Click(rig.Bar("close").At[3]);
        check($"everything again: the yes from before holds as it was ({PairRules.Plays(config, lina)})", PairRules.Plays(config, lina) == PairPlays.Always);

        // After a Stop they ask again, until the same stop is pressed once more.
        lina.AsksAgain = true;
        rig.Settle();
        var again = PairRig.Page.First;
        Same("after Stop");
        rig.Save("pairpage-after-stop");
        rig.Click(rig.Bar("plays").At[3]);
        check($"after a Stop it says that they ask (\"{again}\"), and a press on the picked yes is the next yes (\"{PairRig.Page.First}\")",
            again == "You pressed Stop, so Lina asks until your next yes." && lina is { Yes: PairPlays.Always, AsksAgain: false } && PairRig.Page.First == "Only for Lina.");

        // Hold still, and look at the picture.
        rig.Settle();
        var hands = PairPicture.Seen;
        rig.Click(PairRig.Page.PauseAt);
        rig.Settle();
        var apart = PairPicture.Seen;
        Same("paused");
        check(FormattableString.Invariant($"hand in hand while all just start, and paused far apart, the other one turned away and pale ({hands.Gap:0.00} m to {apart.Gap:0.00} m, {apart.Turn:0.0}, {apart.Pale:0.0})"),
            hands is { Holds: > 0.99f, Gap: < 1f, Bubble: < 0.01f } && apart is { Holds: < 0.01f, Gap: > 3.5f, Turn: < -2f, Pale: > 0.99f });
        var toast = game.Plugin.Toasts.All.LastOrDefault();
        check($"Pause pauses until the user resumes, with a word on it (\"{toast?.Title}\", \"{toast?.Message}\")", pairing.IsPaused(lina.Identity) && PairRules.PausedUntil(config, lina.Mine, lina.Identity) == PairRule.Forever
            && toast is { Title: "Lina is paused", Message: "Nothing goes to them and nothing comes from them." });
        check($"...and what was picked is kept (\"{PairRig.Page.First}\", {PairRig.Page.Pill})", PairRig.Page is { First: "Your picks for Lina are kept.", Pill: "Paused" } && Rule().Close == PairClose.All && lina.Yes == PairPlays.Always);
        rig.Click(rig.Bar("close").At[0]);
        rig.Click(rig.Bar("cum").At[0]);
        check($"while paused no stop can be picked ({Rule().Close}, {Rule().Cum})", Rule() is { Close: PairClose.All, Cum: PairCum.Anywhere } && rig.Bar("close").Still);
        rig.Click(PairRig.Page.HourAt);
        var left = PairRules.PausedUntil(config, lina.Mine, lina.Identity) - PairRules.Now();
        check($"For 1 hour ends in an hour ({left / 60000} minutes)", left is > 59 * 60_000 and <= 60 * 60_000);
        rig.Save("pairpage-paused-hour");
        rig.Click(PairRig.Page.ForeverAt);
        check("...and Until I resume takes that back", PairRules.PausedUntil(config, lina.Mine, lina.Identity) == PairRule.Forever);
        rig.Click(PairRig.Page.PauseAt);
        check("Resume is at the same spot, and all is as it was", !pairing.IsPaused(lina.Identity) && PairRules.Plays(config, lina) == PairPlays.Always && !PairRig.Page.Paused);
        Same("resumed");

        // Back to what counts for everyone: a yes is no part of that.
        rig.Click(PairRig.Page.LikeAt);
        check($"Like everyone else takes back all of it, the yes too (\"{PairRig.Page.First}\", {lina.Yes})", !PairRules.IsOwn(config, lina.Mine, lina.Identity) && lina.Yes == PairPlays.Ask && PairRig.Page is { First: "Same as everyone else." } && PairRig.Page.LikeAt == default);
        Same("like everyone else");

        // The bin asks once, in the line that is there.
        rig.Click(PairRig.Page.BinAt);
        Same("the bin asks");
        check($"one click on the bin only asks (\"{PairRig.Page.First}\")", PairRig.Page.First == "Click again to remove Lina." && config.Links!.Contains(lina));
        rig.Save("pairpage-remove-asked");
        rig.Click(PairRig.Page.BinAt);
        check($"a second one removes the pair, and the card says so ({config.Links!.Count} pairs, {now.Title})", !config.Links!.Contains(lina) && SettingsWindow.PersonPageSeen == null && now.Title == "Lina is removed");
        check($"nothing on the card moved in any state ({(moved.Count == 0 ? "nowhere" : string.Join(", ", moved))})", moved.Count == 0);

        // Somebody else is played: the card says whose pair they are. The pair goes: somebody else is on the card.
        var mira = LinkNamed(game, "Mira Sol");
        settings.ShowPerson(mira.Mine, mira.Identity);
        rig.Frames(3);
        pairing.Pick(mira.Mine, mira.Identity, rule => rule.Cum = PairCum.Nowhere);
        rig.Settle();
        var older = PairRig.Page.Second;
        rig.Save("pairpage-older");
        check($"an Entwine from before is said to keep it only here (\"{older}\")", older == "On Mira's older Entwine it can still land on you.");
        pairing.Pick(mira.Mine, mira.Identity, rule => rule.Close = PairClose.Friends);
        rig.Frames(2);
        check("...and not while nothing 18+ happens, as they keep to that", PairRig.Page.Second.Length == 0);
        game.LogIn("Tessa Rill");
        game.PairingTick();
        rig.Frames(2);
        check($"another character logs in: they stay on the card, and it says for whom they count (\"{PairRig.Page.First}\")", PairRig.Page is { Name: "Mira Sol", First: "Paired as Aria. It counts while you play them." });
        game.LogIn("Aria Vale");
        game.PairingTick();
        settings.ShowPerson(mira.Mine, mira.Identity);
        rig.Frames(2);
        pairing.Remove(mira);
        rig.Frames(2);
        check($"the pair goes elsewhere: the next one is on the card ({PairRig.Page.Name}), and they are not on the list", PairRig.Page.Name is "Kio Aster" or "Nym Tavi" && !SettingsWindow.PairRowsSeen.Contains("Mira Sol"));

        // Everyone else: the same bars, without a pause, a bin or a yes.
        ForgetPicks(game);
        rig.Frames(3);
        rig.Click(now.At["cog"]);
        rig.Click(now.At["What everyone else may do"]);
        Put(settings, "cardSince", 0L);
        check($"behind the cog is the same card for everyone else, with no pause and no bin (\"{PairRig.Page.First}\")", PairRig.Page is { Name: "Everyone else", Pill: "" } && PairRig.Page.PauseAt == default && PairRig.Page.BinAt == default && rig.HasBar("cum"));
        rig.Hover(rig.Bar("plays").At[2]);
        why = rig.Bar("plays").Words;
        rig.Click(rig.Bar("plays").At[3]);
        check($"a yes is for one person at a time (\"{why}\")", why == "Only for one person at a time." && rig.Bar("plays").Picked == 1);
        rig.Click(rig.Bar("plays").At[0]);
        rig.Click(rig.Bar("close").At[1]);
        rig.Click(PairRig.Page.BackAt);
        lines = SettingsWindow.PairLinesSeen.Select(row => (row.Name, row.Line)).ToList();
        var door = rig.Words().Find(run => run.Text.StartsWith("As friends", StringComparison.Ordinal)).Text;
        check($"what is picked there counts for the pairs, and is said on the way to it alone (\"{door}\"; {string.Join("; ", lines)})", PairRules.For(config, mira.Mine, mira.Identity) is { Close: PairClose.Friends, NoPlays: true }
            && door is "As friends, no animations" or ['A', 's', ' ', 'f', .., '.', '.', '.'] && lines.All(row => row.Line.Length == 0));
        check($"the arrow leads back to How you pair ({now.Title})", now.Title == "How you pair");

        // With adult content off.
        ForgetPicks(game);
        config.AdultContent = false;
        var kio = LinkNamed(game, "Kio Aster");
        pairing.Pick(kio.Mine, kio.Identity, rule => (rule.Close, rule.Cum) = (PairClose.Everyday, PairCum.Nowhere));
        pairing.PickPlays(kio, PairPlays.Always);
        rig.Frames(2);
        var quiet = SettingsWindow.PairLinesSeen.First(row => row.Name == "Kio Aster").Line;
        settings.ShowPerson(kio.Mine, kio.Identity);
        rig.Settle();
        rig.Save("pairpage-everyday");
        var said = string.Join(" ", new[] { quiet, PairRig.Page.First, PairRig.Page.Second, rig.Bar("close").Words, rig.Bar("plays").Words });
        check($"adult content off: three stops, two stops, no third bar, and no word of what is for adults ({rig.Bar("close").At.Length}, {rig.Bar("plays").At.Length}, \"{said.Trim()}\")",
            rig.Bar("close") is { At.Length: 3, Picked: 2 } && rig.Bar("plays") is { At.Length: 2, Picked: 1, Words: "Kio asks you every time." } && !rig.HasBar("cum") && !said.Contains("18") && !said.Contains("cum"));
        rig.Click(rig.Bar("close").At[2]);
        check($"...and a click on the stop that shows picked leaves what was picked before ({PairRules.For(config, kio.Mine, kio.Identity).Close})", PairRules.For(config, kio.Mine, kio.Identity).Close == PairClose.Everyday);
        rig.Click(rig.Bar("close").At[1]);
        var lower = PairRules.For(config, kio.Mine, kio.Identity).Close;
        rig.Click(rig.Bar("close").At[2]);
        check($"...and lowered and put back there it is Nothing 18+ still, so no no is lost unseen ({lower}, {PairRules.For(config, kio.Mine, kio.Identity).Close})",
            lower == PairClose.Friends && PairRules.For(config, kio.Mine, kio.Identity).Close == PairClose.Everyday);
        config.AdultContent = true;

        // After a Stop the bar shows the yes that waits, and its words say how it is.
        pairing.PickLikeRest(kio);
        pairing.PickPlays(kio, PairPlays.Always);
        kio.AsksAgain = true;
        rig.Settle();
        check($"after a Stop the words beside Animations say that they ask (\"{rig.Bar("plays").Words}\", \"{PairRig.Page.First}\")", rig.Bar("plays").Words.StartsWith("Kio asks", StringComparison.Ordinal) && PairRig.Page.First.StartsWith("You pressed Stop", StringComparison.Ordinal));
        pairing.PickPlays(kio, PairPlays.Ask);

        // Where their cum goes on their own screen depends on how new their Entwine is, and that is not known yet.
        pairing.Pick(kio.Mine, kio.Identity, rule => rule.Cum = PairCum.Body);
        rig.Settle();
        check($"while their Entwine is not known the second line says from which one on it holds there (\"{PairRig.Page.Second}\")", pairing.KeepsCum(kio.Identity) != null || PairRig.Page.Second.Contains("1.11", StringComparison.Ordinal));

        // Put back by hand to what everyone else has: still choices of their own, and the list says so.
        pairing.Pick(kio.Mine, kio.Identity, rule => rule.Cum = PairCum.Anywhere);
        settings.ShowPairList();
        rig.Settle();
        var same = SettingsWindow.PairLinesSeen.First(row => row.Name == "Kio Aster").Line;
        check($"own choices that are the same as everyone else's are named in the list (\"{same}\")", same == PairPicks.OwnLine);
        pairing.PickLikeRest(kio);
    }

    /// <summary> The list and the card with many pairs and long names, in the narrowest windows and larger ones; and the order of the names. </summary>
    private static void PairPageLists(Action<string, bool> check)
    {
        var game = PairPageGame();
        var (config, pairing) = (game.Config, game.Pairing);
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Pairs, "Aria Vale");
        var rig = new PairRig(settings, new Vector2(800, 900));
        string[] Order() => SettingsWindow.PairLinesSeen.Select(row => row.Name).ToArray();
        Vector2[] Places() => SettingsWindow.PairLinesSeen.Select(row => row.At).ToArray();

        // Paused on their card: the row stays where it is, although they are not here any more. Another page and back changes nothing about that either.
        var (before, places) = (Order(), Places());
        var lina = LinkNamed(game, "Lina Faye");
        settings.ShowPerson(lina.Mine, lina.Identity);
        rig.Frames(3);
        rig.Click(PairRig.Page.PauseAt);
        game.PairingTick();
        rig.Frames(3);
        check($"paused, no row moves ({string.Join(", ", Order())}; {string.Join(", ", SettingsWindow.PairPillsSeen)})", pairing.IsPaused(lina.Identity) && Order().SequenceEqual(before) && Places().SequenceEqual(places) && SettingsWindow.PairPillsSeen[0] == "Paused");
        settings.ShowPerson(LinkNamed(game, "Kio Aster").Mine, LinkNamed(game, "Kio Aster").Identity);
        rig.Frames(4);
        settings.ShowPairList();
        rig.Frames(2);
        check("...nor after a look at somebody else", Order().SequenceEqual(before));
        SetPage(settings, SettingsWindow.Page.Keys, "Aria Vale");
        rig.Frames(3);
        SetPage(settings, SettingsWindow.Page.Pairs, "Aria Vale");
        rig.Frames(3);
        check($"opened anew, those nearby come first, one who is paused as well ({string.Join(", ", Order())})", Order().SequenceEqual(["Lina Faye", "Mira Sol", "Kio Aster", "Nym Tavi"]));
        pairing.Resume(lina.Mine, lina.Identity);

        var words = string.Join("; ", new[]
        {
            PairPicks.Of(new(PairClose.Friends, PairPlays.Everyday, PairCum.Anywhere, false), PairPicks.Picks.Usual), PairPicks.Of(new(PairClose.All, PairPlays.Ask, PairCum.Inside, false), PairPicks.Picks.Usual),
            PairPicks.Of(new(PairClose.All, PairPlays.Always, PairCum.Anywhere, false), PairPicks.Picks.Usual), PairPicks.Of(PairPicks.Picks.Usual, new(PairClose.Friends, PairPlays.Never, PairCum.Anywhere, false)),
        });
        check($"what is picked in a few words ({words})", words == "As friends, everyday animations just start; Not on your face; Animations just start; Everything you have on, asks for animations");

        // Forty of them, one with the longest name there can be, and much picked for them.
        for (var i = 1; i <= 35; i++)
            game.Paired($"Pair {i:00} Test", 40, i % 2 == 0 ? "Twintania" : "Phoenix");
        game.Player("Wwwwwwwwwwwwwwwwwwww Mmmmmmmmm", 60, 42, "Mandragora");
        var longest = game.Paired("Wwwwwwwwwwwwwwwwwwww Mmmmmmmmm", 42, "Mandragora");
        pairing.PickPlays(longest, PairPlays.Everyday);
        pairing.Pick(longest.Mine, longest.Identity, rule => (rule.Close, rule.Cum) = (PairClose.All, PairCum.Inside));
        game.PairingTick(300);
        config.MainShown = new Dictionary<string, bool> { ["Pairs"] = true };
        foreach (var (width, scale) in new[] { (406f + 24f, 1f), (470f, 1f), (430f, 1.5f), (660f, 1f), (800f, 1.5f) })
        {
            Window window;
            Action<string, string> show;
            if (width < 600f)
            {
                var main = new MainWindow(game.Plugin);
                main.Show(MainWindow.Tab.Pairs);
                (window, show) = (main, main.ShowPerson);
            }
            else
            {
                var own = new SettingsWindow(game.Plugin);
                SetPage(own, SettingsWindow.Page.Pairs, "Aria Vale");
                (window, show) = (own, own.ShowPerson);
            }

            var page = window is MainWindow ? "main" : "settings";
            var tight = new PairRig(window, new Vector2(width, 900f), scale);
            var name = FormattableString.Invariant($"{(window is MainWindow ? "main" : "settings")}-{width:0}-{scale * 100:0}");
            tight.Save($"pairpage-many-{name}");
            var right = 20f + (width - 12f) * scale * Zoom;
            var lies = PairsLies(tight);
            check($"{name}: all 40 on one list that scrolls by itself, without a page turner, and nothing cut or over another ({SettingsWindow.PairRowsSeen.Count}; {string.Join("; ", lies)})",
                SettingsWindow.PairRowsSeen.Count == 40 && tight.Scroll("pairlist").Most > 0f && lies.Count == 0);
            show(longest.Mine, longest.Identity);
            tight.Settle();
            tight.Save($"pairpage-long-{name}");
            var (seen, plays) = (PairRig.Page, tight.Bar("plays"));
            lies = PairsLies(tight);
            check($"{name}: with the longest name nothing lies over another ({seen.Name}, \"{plays.Words}\"; {string.Join("; ", lies)})", seen.PauseAt.X < right && seen.BinAt.X < right && plays.At[3].X < right && plays.Words.Length > 0 && lies.Count == 0);
            var (bin, stops) = (seen.BinAt, tight.Bar("cum").At);
            tight.Click(seen.PauseAt);
            tight.Settle();
            tight.Save($"pairpage-long-paused-{name}");
            lies = PairsLies(tight);
            check($"{name}: paused, nothing has moved and nothing lies over another ({string.Join("; ", lies)})", PairRig.Page is { Paused: true } && PairRig.Page.BinAt == bin && tight.Bar("cum").At.SequenceEqual(stops) && tight.Scroll(page) is { Length: > 0f, Most: 0f } && lies.Count == 0);
            tight.Click(PairRig.Page.PauseAt);
        }

        // In the look of a round every colour is another one.
        Theme.Snap(Palette.Intimate);
        var wine = new SettingsWindow(game.Plugin);
        SetPage(wine, SettingsWindow.Page.Pairs, "Aria Vale");
        var red = new PairRig(wine, new Vector2(800, 580));
        wine.ShowPerson(LinkNamed(game, "Mira Sol").Mine, LinkNamed(game, "Mira Sol").Identity);
        red.Settle();
        red.Save("pairpage-round-look");
        Theme.Snap(Palette.Entwine);

        // What a frame of the page leaves for the garbage collector.
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        red.Frames(100);
        var each = (GC.GetAllocatedBytesForCurrentThread() - bytes) / 100;
        wine.ShowPairList();
        SetPage(wine, SettingsWindow.Page.About, "Aria Vale");
        red.Frames(5);
        bytes = GC.GetAllocatedBytesForCurrentThread();
        red.Frames(100);
        var none = (GC.GetAllocatedBytesForCurrentThread() - bytes) / 100;
        check($"a frame of the page makes next to nothing for the garbage collector ({each} bytes a frame, and {none} with About open)", each - none < 3000);
        config.MainShown = null;
    }

    /// <summary> Pausing from everywhere else: the game's menu, Overview, the menu of a round, and a pause that runs out. </summary>
    private static void PairPauseChecks(Action<string, bool> check)
    {
        var game = PairPageGame();
        var (config, pairing, toasts) = (game.Config, game.Pairing, game.Plugin.Toasts);
        var (lina, mira) = (LinkNamed(game, "Lina Faye"), LinkNamed(game, "Mira Sol"));
        typeof(Plugin).GetProperty(nameof(Plugin.ContextMenu), BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, Stand.Make<Dalamud.Plugin.Services.IContextMenu>());
        using var prompts = new PairPrompts(game.Plugin);
        var settings = new SettingsWindow(game.Plugin);
        typeof(Plugin).GetField("settingsWindow", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(game.Plugin, settings);

        // The game's menu on a player.
        Seen On(string name) => game.Players.First(player => player.Name == name);
        string Menu(string name) => string.Join(", ", prompts.MenuFor(On(name)).Select(entry => entry.Name));
        game.Player("Oro Finch", 70, 42, "Phoenix");
        var (pair, stranger) = (Menu("Lina Faye"), Menu("Oro Finch"));
        check($"the game's menu: a pair can be paused, and has the page ({pair}); anybody else is asked to pair ({stranger})", pair == "Pause in Entwine, You two in Entwine" && stranger == "Send Entwine Pair Request");
        prompts.MenuFor(On("Lina Faye"))[0].Press();
        game.PairingTick();
        check($"...and once paused the way back stands there ({Menu("Lina Faye")}; \"{toasts.All[^1].Title}\")", pairing.IsPaused(lina.Identity) && Menu("Lina Faye") == "Resume in Entwine, You two in Entwine" && toasts.All[^1].Title == "Lina is paused");
        prompts.MenuFor(On("Lina Faye"))[1].Press();
        var rig = new PairRig(settings, new Vector2(800, 580));
        check($"You two in Entwine opens the page ({SettingsWindow.PersonPageSeen?.Name})", SettingsWindow.PersonPageSeen is { Name: "Lina Faye", Paused: true });

        // A search for something behind the cog takes the place of the card.
        var found = new List<SearchEntry>();
        Search.Find("how close", true, false, found);
        check($"the search finds How close on Pairs ({(found.Count > 0 ? $"{found[0].Label} on {found[0].Place}" : "nothing")})", found.Exists(entry => entry is { Label: "How close", Place: "Pairs" }));
        foreach (var (label, where) in new[] { ("Animations", "pairrest"), ("Their cum", "pairrest"), ("Everyone else", "pairrest"), ("Pause", "pairlist"), ("Kept away", "pairkept") })
            check($"...and {label}", Search.All.Any(entry => entry.Label == label && entry.Place == "Pairs" && entry.Card == where));
        check("...but not Their cum with adult content off", Search.Find("their cum", false, false, found) == 0);
        settings.GoTo(Search.All.First(entry => entry is { Place: "Pairs", Card: "pairing", Under.Length: > 0 }));
        rig.Frames(20);
        check("one found behind the cog takes the place of the card", SettingsWindow.PersonPageSeen == null && rig.Words().Exists(run => run.Text == "How you pair"));
        Search.Forget();
        prompts.MenuFor(On("Lina Faye"))[0].Press();
        check($"Resume in Entwine says so (\"{toasts.All[^1].Title}\")", !pairing.IsPaused(lina.Identity) && toasts.All[^1].Title == "Lina is no longer paused.");

        // One removed while paused has the way back all the same.
        pairing.Pause(lina.Mine, lina.Identity, null);
        var links = config.Links;
        config.Links = [.. links!.Where(link => link != lina)];
        game.PairingTick();
        check($"one who is no pair any more, but still paused: the way back is there ({Menu("Lina Faye")})", Menu("Lina Faye") == "Resume in Entwine");
        config.Links = links;
        pairing.Resume(lina.Mine, lina.Identity);
        game.PairingTick(100);

        // Overview: behind the dots, and the quiet line while they are paused.
        var main = new MainWindow(game.Plugin);
        var shown = OverviewOf(main, new Vector2(470, 760));
        var card = shown.Now.Name == "Mira Sol" ? shown.Now : null;
        var tile = shown.Tiles.FirstOrDefault(one => one.Name == "Mira Sol");
        check($"Overview: Mira is on it ({shown.Now.Name}; {string.Join(", ", shown.Tiles.Select(one => one.Name))}), and nobody is paused", (card != null || tile.Name == "Mira Sol") && shown.Paused.Length == 0);
        var over = new PairRig(main, new Vector2(470, 760));
        MainWindow.OverviewSeen Now()
        {
            MainWindow.OverviewSeenNow = new();
            over.Frames(1);
            var now = MainWindow.OverviewSeenNow!;
            MainWindow.OverviewSeenNow = null;
            return now;
        }

        if (card == null)
            over.Click(tile.At);
        var person = card != null ? Now().Now : Now().Open.First(one => one.Name == "Mira Sol");
        check($"behind the dots of a pair is \"{person.May}\"", person.May == "What Mira may do");
        over.Click(person.MenuAt, stays: true);
        var open = Now();
        person = card != null ? open.Now : open.Open.First(one => one.Name == "Mira Sol");
        over.Save("pairpage-overview-menu");
        over.Click(person.MayAt);
        rig.Frames(3);
        check($"...which opens the page ({SettingsWindow.PersonPageSeen?.Name})", SettingsWindow.PersonPageSeen is { Name: "Mira Sol" });

        // Both windows were on one screen just now: the other one is away again before the next click.
        over.Frames(3);
        over.Click(person.MenuAt, stays: true);
        open = Now();
        person = card != null ? open.Now : open.Open.First(one => one.Name == "Mira Sol");
        over.Click(person.PauseAt);
        game.PairingTick();
        game.Bodies.First(body => body.Name == "Mira Sol").Member.Source = Entwine.Pairs.SetupSource.None;
        open = Now();
        check($"Pause there pauses her, and a quiet line says so (\"{open.Paused}\"; {string.Join("; ", open.Aside)})", pairing.IsPaused(mira.Identity) && open.Paused == "Paused: Mira" && !open.Aside.Any(line => line.Contains("Mira")));
        over.Save("pairpage-overview-paused");
        over.Click(open.PausedAt);
        game.PairingTick();
        check("a click on that line resumes", !pairing.IsPaused(mira.Identity) && Now().Paused.Length == 0);

        // A pause that runs out says so.
        pairing.Pause(lina.Mine, lina.Identity, TimeSpan.FromHours(1));
        var later = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        PairRules.Now = () => later + 18 * 60_000;
        check($"how long is left is said in minutes (\"{PairPicks.Left(PairRules.PausedUntil(config, lina.Mine, lina.Identity))}\")", PairPicks.Left(PairRules.PausedUntil(config, lina.Mine, lina.Identity)) is "42 minutes left" or "43 minutes left");
        PairRules.Now = () => later + 61 * 60_000;
        game.PairingTick();
        check($"a pause that runs out says so (\"{toasts.All[^1].Title}\")", !pairing.IsPaused(lina.Identity) && toasts.All[^1].Title == "Lina is no longer paused.");
        PairRules.Now = static () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        // The menu of a round: the sign is there with a real pair only, and one press is enough.
        foreach (var moments in new[] { true, false })
        {
            var view = AtMoment(_ => { });
            view.Moments = moments;
            var pauses = 0;
            view.PausePair = () => pauses++;
            using var menu = new DeskRig(new IntimateWindow(view, () => true) { WindowName = $"Entwine intimate###pause-{moments}" }, new Vector2(200, 200), new Vector2(1000, 800));
            menu.Frames(20);
            var (size, shot, end, without) = (menu.Size, menu.Window.ShotAt, menu.Window.EndAt, menu.Window.PauseAt);
            view.MayPause = true;
            menu.Frames(20);
            var at = menu.Window.PauseAt;
            check($"{(moments ? "the new menu" : "the menu of before")}: Pause is there with a pair, left of the rest, and moves nothing", without == default && at != default && at.X < shot.X && at.X < end.X && menu.Size == size && menu.Window.ShotAt == shot && menu.Window.EndAt == end);
            menu.Save(Path.Combine(output, $"pairpage-round-menu-{(moments ? "new" : "before")}.png"));
            menu.Click(at);
            check("...and one press pauses", pauses == 1);
        }
    }

    private static void PairPagePictures(FakeGame game)
    {
        var config = game.Config;
        var pairing = game.Pairing;
        var (lina, mira, kio) = (LinkNamed(game, "Lina Faye"), LinkNamed(game, "Mira Sol"), LinkNamed(game, "Kio Aster"));
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Pairs, "Aria Vale");
        var rig = new PairRig(settings, new Vector2(800, 580));
        rig.Save("pairpage-list-plain");

        void Page(PairLink link, string name)
        {
            settings.ShowPerson(link.Mine, link.Identity);
            rig.Settle();
            rig.Save($"pairpage-{name}");
        }

        Page(lina, "usual");
        pairing.PickPlays(lina, PairPlays.Always);
        Page(lina, "partner");
        pairing.PickPlays(lina, PairPlays.Everyday);
        pairing.Pick(lina.Mine, lina.Identity, rule => rule.Cum = PairCum.Inside);
        Page(lina, "not-face");
        pairing.PickPlays(mira, PairPlays.Everyday);
        pairing.Pick(mira.Mine, mira.Identity, rule => rule.Close = PairClose.Friends);
        Page(mira, "friend");
        pairing.Pause(kio.Mine, kio.Identity, null);
        Page(kio, "paused");
        settings.ShowPairList();
        rig.Settle();
        rig.Save("pairpage-list");
        settings.ShowPerson(string.Empty, string.Empty);
        rig.Settle();
        rig.Save("pairpage-rest");
    }
}
