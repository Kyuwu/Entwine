using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Recording;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Record mode: the intimate menu turned over, the small window, the frame over the game and the Recording page, as pictures and with everything in them pressed. </summary>
internal static partial class Shots
{
    /// <summary> Makes no video and is always ready. </summary>
    private sealed class PretendFilm : IFilm
    {
        public readonly List<string> Told = new();
        public FilmWish Wish;
        public bool Edges { get; set; }

        private Task<string> Say(string what, string answer = "")
        {
            Told.Add(what);
            return Task.FromResult(answer);
        }

        public Task<string> Prepare(FilmWish wish, CancellationToken cancel)
        {
            Wish = wish;
            return Say("prepare");
        }

        public Task<string> Roll(CancellationToken cancel) => Say("roll");
        public Task Show(bool film) => Say(film ? "film" : "black");
        public Task<string> End() => Say("end", "C:/Users/somebody/Videos/2027-01-02 20-15-00.mkv");
        public Task<string> PutBack(CancellationToken cancel = default) => Say("back");
        public Task<string> Goes() => Task.FromResult(string.Empty);
    }

    /// <summary> A screen with the game on it, the frame, and the menu or the small window, as the plugin draws them. </summary>
    private sealed class RecordDesk : IDisposable
    {
        public readonly FakeGame Game = new();
        public readonly PretendFilm Film = new();
        public readonly RecordService Service;
        public readonly IntimateWindow Menu;
        public readonly RecordWindow Small;
        public readonly FrameWindow Frame;
        private readonly Screen screen;
        private readonly IntimateView menuView;
        public double Time = 100.0, Round = 3.0;
        public bool Goes = true, HasMenu = true, Both, OnlyFrame;
        public Vector2 MenuAt = new(900f, 200f);
        public Vector2? SmallAt;
        public readonly List<string> Shown = new();

        /// <summary> Where each window was, and how large. </summary>
        public readonly Dictionary<Window, (Vector2 At, Vector2 Size)> Lay = new();

        public RecordDesk(Vector2 on, float scale = 1f, bool friend = false)
        {
            screen = new Screen((int)on.X, (int)on.Y, fonts, scale);
            var icons = screen;
            Theme.PushIconFont = () =>
            {
                ImGui.PushFont(icons.IconFont);
                return FontPop.Instance;
            };
            Theme.Snap(Palette.Intimate);
            (Game.Config.Enabled, Game.Config.AdultContent, Game.Config.IntimateMode, Game.Config.ObsEnabled) = (true, true, true, true);
            Service = new RecordService(Game.Plugin, Film)
            {
                LinkIs = ObsState.Connected, Time = () => (long)(Time * 1000.0), Plays = () => (Goes, new LoopNow(Time, Round, 1f)),
                OnMain = does =>
                {
                    does();
                    return Task.CompletedTask;
                },
            };
            Game.Records = Service;
            Game.Shot.Set(true);
            Game.Shot.Pose = new ShotPose(0f, 0f, 0f, 0f, 0f, 1f);
            var view = AtMoment(_ => { }, friend);
            view.Record = Service.View;
            menuView = view;
            Menu = new IntimateWindow(view, () => HasMenu && !Service.HidesMenu) { WindowName = "Entwine intimate###record-menu" };
            Small = new RecordWindow(Service.View, () => (Both || !HasMenu || Service.HidesMenu) && !Service.HidesSmall, () => Game.Shot.On, on => Game.Shot.Set(on)) { WindowName = "Entwine record###record-small" };
            Frame = new FrameWindow(Service) { WindowName = "Entwine frame###record-frame" };
        }

        public RecordDesk Frames(int count)
        {
            for (var k = 0; k < count; k++)
            {
                Time += 1.0 / 60.0;
                (Game.Plugin.Intimate.View.Active, Game.Plugin.Intimate.Window.IsOpen, Game.Config.IntimateNewMenu) = (HasMenu, HasMenu, !Both);
                Service.Tick();
                screen.Frame(() =>
                {
                    Shown.Clear();
                    Lay.Clear();
                    foreach (var window in OnlyFrame ? (Window[])[Frame] : [Frame, Menu, Small])
                    {
                        if (!window.DrawConditions())
                            continue;

                        window.PreDraw();
                        if (window == Menu || window == Small && SmallAt == null && Service.View.SmallTo == null)
                            ImGui.SetNextWindowPos(MenuAt);
                        else if (window == Small && Service.View.SmallTo == null)
                            ImGui.SetNextWindowPos(SmallAt!.Value);
                        ImGui.Begin(window.WindowName, window.Flags);
                        window.Draw();
                        Lay[window] = (ImGui.GetWindowPos(), ImGui.GetWindowSize());
                        ImGui.End();
                        window.PostDraw();
                        Shown.Add(window == Frame ? "frame" : window == Menu ? "menu" : "small");
                    }
                });
            }

            return this;
        }

        /// <summary> The arrows of Adjust are open. </summary>
        public void Opens(bool on) => (menuView.Tools.LineUp.On, menuView.Tools.NudgesOpen) = (on, on);

        public void Click(Vector2 at, bool right = false)
        {
            screen.MoveMouse(at);
            Frames(2);
            if (right)
                ImGui.GetIO().AddMouseButtonEvent(1, true);
            else
                screen.Press(at);
            Frames(2);
            if (right)
                ImGui.GetIO().AddMouseButtonEvent(1, false);
            else
                screen.Release();
            Frames(2);
            screen.MoveMouse(new Vector2(-10_000f));
            Frames(2);
        }

        public void Draw(Vector2 from, Vector2 to)
        {
            screen.MoveMouse(from);
            Frames(2);
            screen.Press(from);
            Frames(2);
            screen.MoveMouse(Vector2.Lerp(from, to, 0.5f));
            Frames(2);
            screen.MoveMouse(to);
            Frames(2);
            screen.Release();
            Frames(2);
            screen.MoveMouse(new Vector2(-10_000f));
            Frames(2);
        }

        public bool Takes(Vector2 at)
        {
            screen.MoveMouse(at);
            Frames(3);
            var takes = ImGui.GetIO().WantCaptureMouse;
            screen.MoveMouse(new Vector2(-10_000f));
            Frames(2);
            return takes;
        }

        public byte[] Picture() => screen.Picture();

        public void Save(string name)
        {
            var file = Path.Combine(output, name + ".png");
            screen.Save(file);
            Console.WriteLine(file);
        }

        public void Dispose()
        {
            Service.Dispose();
            (Ui.Filmed, Theme.PushIconFont) = (false, null);
            Theme.Snap(Palette.Entwine);
        }
    }

    /// <summary> Returns how many of the checks failed. </summary>
    public static int RunRecord(string outputFolder, string fontFolder)
    {
        (output, fonts) = (outputFolder, fontFolder);
        Directory.CreateDirectory(output);
        var (passed, failed) = (0, 0);
        void Check(string name, bool ok)
        {
            (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
            if (!ok)
                Console.WriteLine($"FAIL  record: {name}");
        }

        RecordTurns(Check);
        RecordPresses(Check);
        RecordFilms(Check);
        RecordPlaces(Check);
        RecordKeeps(Check);
        RecordFrames(Check);
        RecordPictures();
        Console.WriteLine($"record: {passed} passed, {failed} failed");
        return failed;
    }

    private static void RecordTurns(Action<string, bool> check)
    {
        foreach (var friend in new[] { false, true })
        {
            using var desk = new RecordDesk(new Vector2(1400, 800), friend: friend);
            desk.Frames(12);
            var (size, act, pace) = (desk.Lay[desk.Menu].Size, desk.Menu.ActAt, desk.Menu.PaceAt[3]);
            check("the dot is there, and only the menu's own side shows", desk.Menu.RecordAt.Dot != Vector2.Zero && desk.Menu.RecordAt.Press == Vector2.Zero && !desk.Service.On && desk.Shown.SequenceEqual(["menu"]));
            desk.Click(desk.Menu.RecordAt.Dot);
            check($"a click on it turns the menu, and nothing above moves{(friend ? ", with a friend" : string.Empty)} ({size} and {desk.Lay[desk.Menu].Size})",
                desk.Service.On && desk.Menu.RecordAt.Press != Vector2.Zero && desk.Lay[desk.Menu].Size == size && desk.Menu.ActAt == act && desk.Menu.PaceAt[3] == pace && desk.Shown.SequenceEqual(["frame", "menu"]));
            check("the places and switches are not there then", desk.Menu.PlaceAt.All(p => p == Vector2.Zero) && desk.Menu.SyncAt == Vector2.Zero);
            desk.Click(desk.Menu.RecordAt.Heart);
            check("the heart turns it back, and the frame goes", !desk.Service.On && desk.Menu.PlaceAt[0] != Vector2.Zero && desk.Lay[desk.Menu].Size == size && desk.Shown.SequenceEqual(["menu"]));
        }

        using var none = new RecordDesk(new Vector2(1400, 800));
        none.Game.Config.ObsEnabled = false;
        none.Frames(6);
        check("without Record with OBS the menu has nothing of it", none.Menu.RecordAt.Dot == Vector2.Zero && none.Service.Turn(true, "a check") == RecordService.OffWords && !none.Service.On);
        none.Game.Config.ObsEnabled = true;
        none.Goes = false;
        check("with nothing to film it says so", none.Service.Turn(true, "a check") == ShotControl.NothingWords);
    }

    private static void RecordPresses(Action<string, bool> check)
    {
        using var desk = new RecordDesk(new Vector2(1600, 900));
        var config = desk.Game.Config;
        desk.MenuAt = new Vector2(1250f, 300f);
        desk.Frames(3);
        desk.Service.Turn(true, "a check");
        desk.Frames(3);
        var (seen, view) = (desk.Menu.RecordAt, desk.Service.View);
        check($"it says how long two loops of 3 s get, with both fades ({seen.Word} {seen.Under})", seen is { Word: "Record", Under: "8 s" } && view.Length == "2 loops" && view.Fade == "Fade 1 s");
        desk.Click(seen.Length);
        check("a click is one loop more", config.RecordLoops == 3 && seen.Under == "11 s");
        desk.Click(seen.Length, right: true);
        desk.Click(seen.Length, right: true);
        check("the other button one less", config.RecordLoops == 1 && view.Length == "1 loop" && seen.Under == "5 s");
        desk.Click(seen.Length, right: true);
        check($"and round the corner it is until stopped, with no round to come in left out ({view.Length})", config.RecordLoops == RecordWish.UntilStop && seen.Under == "until stop");
        desk.Click(seen.Length);
        desk.Click(seen.Fade);
        check("the fade goes to two seconds", config.RecordFade == 2f && view.Fade == "Fade 2 s" && seen.Under == "7 s");
        desk.Click(seen.Fade);
        check("and to half a one", config.RecordFade == 0.5f && seen.Under == "4 s");

        desk.Click(seen.Camera);
        check("the camera drifts, as the good shot's own switch has it", config.ShotDrifts && view.Camera == RecordView.Drifts);
        desk.Click(seen.Camera);
        check("and glides", view.Camera == RecordView.Glides);
        desk.Game.Shot.Set(false);
        desk.Frames(2);
        desk.Click(seen.Camera);
        check("without the good shot the camera is none to pick", view.CameraNot.Length > 0 && view.Camera == RecordView.Glides);
        desk.Game.Shot.Set(true);
        desk.Frames(2);

        for (var i = 0; i < 4; i++)
        {
            var was = desk.Service.Frame;
            desk.Click(seen.Shapes[i]);
            var (now, ratio) = (desk.Service.Frame, FrameBox.Shapes[i].Ratio);
            check($"the shape {FrameBox.Shapes[i].Name}", config.RecordShape == i && (ratio <= 0f ? now == was : MathF.Abs(now.Size.X / now.Size.Y / ratio - 1f) < 0.01f));
        }

        desk.Click(seen.Shapes[3]);
        check("the same once more is as large as the screen has room for", MathF.Abs(desk.Service.Frame.Size.Y - 900f) < 0.5f && MathF.Abs(desk.Service.Frame.Size.X - 900f) < 0.5f);

        foreach (var (state, word) in new[] { (ObsState.NotRunning, "is not on"), (ObsState.Password, "password"), (ObsState.Connecting, "looking"), (ObsState.Problem, "problem") })
        {
            desk.Service.LinkIs = state;
            desk.Frames(2);
            desk.Click(seen.Press);
            check($"{state}: the button says so, and begins nothing", seen.Word == "OBS" && seen.Under == word && !desk.Service.Busy);
        }
    }

    private static void RecordFilms(Action<string, bool> check)
    {
        using var desk = new RecordDesk(new Vector2(1600, 900));
        var (config, service) = (desk.Game.Config, desk.Service);
        (config.RecordLoops, config.RecordFade) = (1, 0.5f);
        desk.MenuAt = new Vector2(1270f, 300f);
        desk.Frames(3);
        service.Turn(true, "a check");
        desk.Frames(2);
        service.Frame = new FrameBox(new Vector2(100f, 50f), new Vector2(1200f, 668.75f));
        desk.Frames(2);
        desk.Click(desk.Menu.RecordAt.Camera);
        desk.Click(desk.Menu.RecordAt.Camera);
        desk.Game.Shot.Pose = new ShotPose(1f, 0f, 0f, 0f, 0f, 1f);
        desk.Click(desk.Menu.RecordAt.Press);
        check("Record begins, with what is in the frame", service.Busy && desk.Film.Told[0] == "prepare" && desk.Film.Wish.Size == (1100, 618) && desk.Film.Wish.Fade == 500);
        while (!service.Filming)
            desk.Frames(1);
        desk.Frames(10);
        check("beside the frame the menu stays while it films", desk.Shown.SequenceEqual(["frame", "menu"]));
        check("the camera glides from the one view to the other", desk.Game.Shot.Filmed is { Films: true, Way: { } way } && way.From.Round == 0f && way.To.Round == 1f);
        check("words at the mouse are off meanwhile", Ui.Filmed);
        desk.Click(desk.Menu.RecordAt.Shapes[1]);
        check("the shapes can't be picked meanwhile", config.RecordShape == 1 && MathF.Abs(service.Frame.Size.X - 1100f) < 0.5f);
        desk.Click(desk.Menu.RecordAt.Heart);
        check("turned back it films on, with the frame there", service is { On: false, Busy: true } && desk.Shown.SequenceEqual(["frame", "menu"]) && desk.Menu.PlaceAt[0] != Vector2.Zero);
        desk.Click(desk.Menu.RecordAt.Dot);
        for (var i = 0; i < 600 && service.Busy; i++)
            desk.Frames(1);
        check($"one loop later it is done ({string.Join(" ", desk.Film.Told)})", !service.Busy && desk.Film.Told.SequenceEqual(["prepare", "roll", "film", "black", "end"]) && !Ui.Filmed && desk.Game.Shot.Filmed == (false, null));

        // Beside the frame nobody moves it, and it does not grow: the arrows of Adjust stay shut while it films.
        desk.MenuAt = new Vector2(1270f, 300f);
        desk.Frames(2);
        desk.Click(desk.Menu.RecordAt.Press);
        while (!service.Filming)
            desk.Frames(1);
        desk.Frames(2);
        var high = desk.Lay[desk.Menu].Size;
        desk.Opens(true);
        desk.Click(desk.Menu.RecordAt.Heart);
        check("the menu stays, nobody moves it, and it does not grow as it turns", desk.Shown.SequenceEqual(["frame", "menu"]) && desk.Menu.Flags.HasFlag(ImGuiWindowFlags.NoMove) && desk.Lay[desk.Menu].Size == high && !desk.Menu.NudgesShown);
        desk.Opens(false);
        desk.Click(desk.Menu.RecordAt.Dot);
        service.SwitchedOff();
        for (var i = 0; i < 600 && service.Busy; i++)
            desk.Frames(1);
        check("Record with OBS switched off ends what is filmed", !service.Busy && !service.On && desk.Film.Told[^1] == "end");
        config.ObsEnabled = true;
        service.Turn(true, "a check");
        desk.Frames(2);
        check("it can be moved again", !desk.Menu.Flags.HasFlag(ImGuiWindowFlags.NoMove));

        // In the frame it hides.
        desk.MenuAt = new Vector2(900f, 300f);
        desk.Frames(2);
        desk.Click(desk.Menu.RecordAt.Press);
        while (!service.Filming)
            desk.Frames(1);
        desk.Frames(2);
        check("in the frame the menu hides while it films", desk.Shown.SequenceEqual(["frame"]));
        check("the key stops it", service.Next("a key").Length == 0);
        for (var i = 0; i < 600 && service.Busy; i++)
            desk.Frames(1);
        desk.Frames(2);
        check("and it is there again after", desk.Shown.SequenceEqual(["frame", "menu"]) && !service.Busy);

        (config.RecordLoops, desk.Round) = (8, 20.0);
        check("nor does a film of some minutes", service.Press("a check") == RecordService.NoKey && !service.Busy);
        (config.RecordLoops, desk.Round) = (RecordWish.UntilStop, 3.0);
        desk.Frames(2);
        check("until stopped, with the menu in the frame and no key set, it does not begin", service.Press("a check") == RecordService.NoKey && !service.Busy);
        config.KeyBinds = new Dictionary<string, KeyChord> { [Hotkeys.Record] = new() { Key = (int)ImGuiKey.F8 } };
        check("with a key it does", service.Press("a check").Length == 0 && service.Busy);
        service.Press("a check");
        desk.Frames(5);

        // Nothing plays any more.
        desk.Goes = false;
        desk.Frames(60 * 4);
        check("record mode goes off a while after the last thing to film", service is { On: false, Busy: false } && desk.Shown.SequenceEqual(["menu"]));

        // The small window, for an animation without a round.
        (desk.Goes, desk.HasMenu, config.RecordLoops) = (true, false, 2);
        service.Turn(true, "a check");
        desk.Frames(4);
        check("without the menu the rows are in a small window", desk.Shown.SequenceEqual(["frame", "small"]) && desk.Small.Seen.Press != Vector2.Zero);
        desk.Click(desk.Small.ShotAt);
        check("its camera sign switches the good shot", !desk.Game.Shot.On);
        desk.Click(desk.Small.EndAt);
        check("its cross ends record mode", !service.On && desk.Shown.Count == 0);
    }

    /// <summary> Which of the two windows hides while it films, each by its own place. </summary>
    private static void RecordPlaces(Action<string, bool> check)
    {
        RecordDesk Desk(Vector2 menu, Vector2? small, bool both, bool hasMenu = true)
        {
            var desk = new RecordDesk(new Vector2(1600, 900)) { MenuAt = menu, SmallAt = small, Both = both, HasMenu = hasMenu };
            (desk.Game.Config.RecordLoops, desk.Game.Config.RecordFade) = (4, 0.5f);
            desk.Frames(3);
            desk.Service.Turn(true, "a check");
            desk.Frames(2);
            desk.Service.Frame = new FrameBox(new Vector2(100f, 50f), new Vector2(1200f, 668.75f));
            desk.Frames(3);
            return desk;
        }

        void Films(RecordDesk desk)
        {
            desk.Service.Press("a check");
            while (!desk.Service.Filming)
                desk.Frames(1);
            desk.Frames(4);
        }

        var (beside, inside) = (new Vector2(1250f, 200f), new Vector2(500f, 300f));
        using (var desk = Desk(inside, beside, both: true))
        {
            Films(desk);
            check($"an old menu in the frame hides, and the small window beside it stays ({string.Join(" ", desk.Shown)})", desk.Shown.SequenceEqual(["frame", "small"]));
        }

        using (var desk = Desk(beside, inside, both: true))
        {
            desk.Game.Config.RecordLoops = RecordWish.UntilStop;
            desk.Frames(2);
            check("the small window in the frame, the old menu beside it: without a key it does not begin", desk.Service.Press("a check") == RecordService.NoKey && !desk.Service.Busy);
            desk.Game.Config.RecordLoops = 4;
            Films(desk);
            check("and the old menu stays", desk.Shown.SequenceEqual(["frame", "menu"]));
        }

        using (var desk = Desk(beside, inside, both: false))
        {
            Films(desk);
            desk.HasMenu = false;
            for (var i = 0; i < 4; i++)
            {
                desk.Frames(1);
                check($"the menu goes in the middle: the small window takes its place, and never shows in the picture ({(desk.Lay.TryGetValue(desk.Small, out var at) ? at.At : null)})", desk.Shown.SequenceEqual(["frame", "small"]) && desk.Lay[desk.Small].At == beside);
            }
        }

        using (var desk = Desk(inside, beside, both: false, hasMenu: false))
        {
            Films(desk);
            desk.HasMenu = true;
            desk.Frames(1);
            check($"a menu that opens in the middle does not show where nobody knows its place, and the small window stays ({string.Join(" ", desk.Shown)})", desk.Shown.SequenceEqual(["frame", "small"]) && desk.Lay[desk.Small].At == beside);
        }

        // The menu goes while it still waits for the loop, and the small window is in the frame: nobody could stop it.
        using (var desk = Desk(beside, inside, both: true))
        {
            desk.Both = false;
            (desk.Game.Config.RecordLoops, desk.Round) = (RecordWish.UntilStop, 20.0);
            desk.Frames(2);
            check("until stopped, with the menu beside the frame, it waits for the loop", desk.Service.Press("a check").Length == 0 && desk.Frames(30).Service is { Busy: true, Filming: false });
            check("and from the press on both windows stay where they are", desk.Menu.Flags.HasFlag(ImGuiWindowFlags.NoMove));
            desk.HasMenu = false;
            desk.Frames(4);
            check("the menu gone and the small window in the frame, it is called off before OBS records", !desk.Service.Busy && !desk.Film.Told.Contains("roll"));
        }

        // OBS cuts the frame out of the picture as large as it was.
        using (var desk = Desk(beside, inside, both: false))
        {
            Films(desk);
            desk.Frames(150);
            desk.Service.Screen = (Vector2.Zero, new Vector2(1280f, 720f));
            desk.Service.Tick();
            for (var i = 0; i < 300 && desk.Service.Busy; i++)
                desk.Frames(1);
            check("the game's window changes its size in the middle: it fades out at once, and keeps what is filmed", !desk.Service.Busy && desk.Film.Told[^1] == "end" && desk.Film.Told.Contains("black"));
        }

        // It was the small window's place only for that film.
        using (var desk = Desk(beside, null, both: false))
        {
            Films(desk);
            desk.HasMenu = false;
            desk.Frames(2);
            var there = desk.Small.WindowName;
            for (var i = 0; i < 1200 && desk.Service.Busy; i++)
                desk.Frames(1);
            desk.Frames(2);
            check("in the menu's place it is a window of its own, so the user's is where they have it", there != desk.Small.WindowName && desk.Small.WindowName.EndsWith("entwine-record", StringComparison.Ordinal));
            (desk.Frame.IsOpen, desk.Small.IsOpen) = (false, false);
            desk.Frame.PreOpenCheck();
            desk.Small.PreOpenCheck();
            check("nothing closes the frame or the small window for good", desk.Frame.IsOpen && desk.Small.IsOpen);
        }
    }

    /// <summary> What is the user's stays as they had it. </summary>
    private static void RecordKeeps(Action<string, bool> check)
    {
        using var desk = new RecordDesk(new Vector2(1600, 900)) { MenuAt = new Vector2(1270f, 300f) };
        var (config, service) = (desk.Game.Config, desk.Service);
        config.RecordLoops = 1;
        desk.Frames(3);
        service.Turn(true, "a check");
        desk.Frames(3);
        desk.Click(desk.Menu.RecordAt.Camera);
        desk.Click(desk.Menu.RecordAt.Camera);
        check("the drift stepped over on the way to Glides is not left on", service.View.Camera == RecordView.Glides && !config.ShotDrifts);
        service.Turn(false, "a check");
        desk.Frames(2);
        check("nor after record mode", !config.ShotDrifts);
        service.Turn(true, "a check");
        config.ShotDrifts = true;
        desk.Frames(3);
        desk.Click(desk.Menu.RecordAt.Camera);
        check("a drift the user switched on somewhere else meanwhile stays on", service.View.Camera == RecordView.Glides && config.ShotDrifts);
        config.ShotDrifts = false;
        service.Turn(false, "a check");

        // The good shot that record mode switched on goes with it, also when the menu was turned to and fro meanwhile.
        desk.Game.Shot.Set(false);
        desk.Frames(2);
        var watch = desk.Game.Plugin.Intimate.State.Watch;
        watch.GetType().GetProperty(nameof(watch.Active))!.SetValue(watch, true);
        service.Turn(true, "a check");
        desk.Frames(2);
        var came = desk.Game.Shot.On;
        service.Press("a check");
        desk.Frames(5);
        desk.Click(desk.Menu.RecordAt.Heart);
        desk.Click(desk.Menu.RecordAt.Dot);
        for (var i = 0; i < 900 && service.Busy; i++)
            desk.Frames(1);
        service.Turn(false, "a check");
        check($"the shot that came with record mode goes with it ({came})", came && !desk.Game.Shot.On);

        service.Turn(true, "a check");
        desk.Frames(3);
        service.View.Press!();
        desk.Frames(6);
        service.View.Press!();
        check("the second click of a double click does not stop what the first one began", service.Busy);
        desk.Frames(40);
        service.View.Press!();
        for (var i = 0; i < 900 && service.Busy; i++)
            desk.Frames(1);
        check("a later one does", !service.Busy);

        config.RecordShape = 2;
        service.Frame = FrameBox.Largest(2, service.Screen.Size);
        service.Screen = (Vector2.Zero, new Vector2(3440f, 1440f));
        check($"on a screen of another shape 9:16 is still that ({service.Frame.Size})", MathF.Abs(service.Frame.Size.X / service.Frame.Size.Y - 9f / 16f) < 0.002f && MathF.Abs(service.Frame.Size.Y - 1440f) < 1f);
    }

    private static void RecordFrames(Action<string, bool> check)
    {
        foreach (var scale in new[] { 1f, 1.5f })
        {
            using var desk = new RecordDesk(new Vector2(1600, 900), scale);
            desk.OnlyFrame = true;
            desk.Game.Config.RecordShape = 0;
            desk.Service.Turn(true, "a check");
            desk.Frames(2);
            desk.Service.Frame = new FrameBox(new Vector2(300f, 200f), new Vector2(900f, 600f));
            desk.Frames(3);
            check("the mouse is the game's in the frame and round it", !desk.Takes(new Vector2(600f, 400f)) && !desk.Takes(new Vector2(100f, 100f)));
            check("and the frame's at its edge and corner", desk.Takes(new Vector2(600f, 201f)) && desk.Takes(new Vector2(899f, 599f)));
            desk.Draw(new Vector2(600f, 200f), new Vector2(650f, 230f));
            check($"an edge moves it ({desk.Service.Frame.Min})", Vector2.Distance(desk.Service.Frame.Min, new Vector2(350f, 230f)) < 1f && Vector2.Distance(desk.Service.Frame.Size, new Vector2(600f, 400f)) < 1f);
            desk.Draw(new Vector2(949f, 629f), new Vector2(1049f, 579f));
            check($"a corner sizes it ({desk.Service.Frame.Size})", Vector2.Distance(desk.Service.Frame.Min, new Vector2(350f, 230f)) < 1f && Vector2.Distance(desk.Service.Frame.Size, new Vector2(700f, 350f)) < 1.5f);
            desk.Draw(new Vector2(700f, 400f), new Vector2(800f, 500f));
            check("inside it does nothing", Vector2.Distance(desk.Service.Frame.Min, new Vector2(350f, 230f)) < 1f);

            // What is filmed has nothing of the frame in it.
            desk.Service.Frame = new FrameBox(new Vector2(200f, 120f), new Vector2(1000f, 570f));
            desk.Service.Press("a check");
            while (!desk.Service.Filming)
                desk.Frames(1);
            desk.Frames(2);
            var with = desk.Picture();
            using var empty = new RecordDesk(new Vector2(1600, 900), scale);
            empty.OnlyFrame = true;
            empty.Frames(2);
            var without = empty.Picture();
            var (inside, outside) = (0, 0);
            for (var y = 0; y < 900; y++)
            {
                for (var x = 0; x < 1600; x++)
                {
                    var at = (y * 1600 + x) * 4;
                    if (with[at] == without[at] && with[at + 1] == without[at + 1] && with[at + 2] == without[at + 2])
                        continue;
                    if (x is >= 200 and < 1000 && y is >= 120 and < 570)
                        inside++;
                    else
                        outside++;
                }
            }

            check($"at {scale * 100f:F0} % not a pixel in the picture is the frame's while it films ({inside} in it, {outside} round it)", inside == 0 && outside > 10_000);
        }
    }

    private static void RecordPictures()
    {
        foreach (var (scale, name) in new[] { (1f, "100"), (1.5f, "150") })
        {
            using var desk = new RecordDesk(new Vector2(1280, 720) * scale, scale);
            desk.MenuAt = new Vector2(930f, 220f) * scale;
            (desk.Game.Config.RecordShape, desk.Time, desk.Round) = (1, 100.9, 6.0);
            desk.Frames(3);
            desk.Save($"record-menu-heart-{name}");
            desk.Service.Turn(true, "a check");
            desk.Frames(2);
            desk.Service.Frame = new FrameBox(new Vector2(40f, 120f) * scale, new Vector2(880f, 592.5f) * scale);
            desk.Frames(3);
            desk.Save($"record-set-{name}");
            desk.Service.Press("a check");
            desk.Frames(20);
            desk.Save($"record-waits-{name}");
            while (desk.Service.Recorder.Stage != RecordStage.Films)
                desk.Frames(1);
            desk.Frames(240);
            desk.Save($"record-films-{name}");
        }

        using (var small = new RecordDesk(new Vector2(1280, 720)))
        {
            (small.HasMenu, small.MenuAt, small.Game.Config.RecordShape) = (false, new Vector2(930f, 280f), 2);
            small.Service.Turn(true, "a check");
            small.Frames(3);
            small.Save("record-small");
            small.Service.LinkIs = ObsState.NotRunning;
            small.Frames(3);
            small.Save("record-small-no-obs");
        }

        var game = new FakeGame();
        using var service = new RecordService(game.Plugin, new PretendFilm());
        game.Records = service;
        (game.Config.Enabled, game.Config.ObsPassword) = (true, "not shown");
        foreach (var (state, on) in new[] { (ObsState.Off, false), (ObsState.NotRunning, true), (ObsState.Password, true), (ObsState.Connected, true) })
        {
            (service.LinkIs, game.Config.ObsEnabled) = (state, on);
            var settings = new SettingsWindow(game.Plugin) { WindowName = $"Entwine settings###record-page-{state}" };
            settings.Show(SettingsWindow.Page.Recording);
            Compose($"record-page-{state}", new Vector2(720, 520), 1f, null, new Placed(settings, new Vector2(10, 10), new Vector2(700, 500)));
        }
    }
}
