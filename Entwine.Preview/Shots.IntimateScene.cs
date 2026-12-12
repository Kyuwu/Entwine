using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// Intimate mode through the whole plugin, played frame by frame as the game would: the deformer steps it before
/// each step of its engine, the service hears of it and is drawn before the windows. That it begins 1.2 seconds
/// after a plug is in and ends as it should, with one line in the log each time and why; that the menu opens on each
/// start and the look changes with it; what whoever sets the animations' speed and pairing are handed; and that with
/// adult content, its own switch or Entwine off nothing at all changes. And two pictures of the same played scene:
/// before it begins, and after.
/// </summary>
internal static partial class Shots
{
    private static int scenePassed, sceneFailed;

    private static void SceneCheck(string name, bool ok)
    {
        if (ok)
        {
            scenePassed++;

            // ENTWINE_ALL=1 also lists the checks that pass, with what each one measured.
            if (Environment.GetEnvironmentVariable("ENTWINE_ALL") == "1")
                Console.WriteLine($"ok    intimate mode: {name}");
            return;
        }

        sceneFailed++;
        Console.WriteLine($"FAIL  intimate mode: {name}");
    }

    /// <summary> Only these checks and their pictures. Returns how many of the checks failed. </summary>
    public static int RunIntimateScene(string outputFolder, string fontFolder)
    {
        output = outputFolder;
        fonts = fontFolder;
        return IntimateScene();
    }

    /// <summary> Stands in for whoever sets the speed of the game's animations: keeps what it was told. </summary>
    private sealed class NotedPace : IPaceWriter
    {
        public bool Works { get; set; } = true;
        public readonly List<(PaceTarget Own, PaceTarget Partner, float Speed)> Written = new();
        public int GaveBack, Forgot;

        public void Write(in PaceTarget own, in PaceTarget partner, float speed, float dt) => Written.Add((own, partner, speed));

        public void GiveBack() => GaveBack++;

        public void Forget() => Forgot++;
    }

    /// <summary> The user (Aria Vale, whose plug it is), Brio Two set up by hand, and Cleo Wren standing by; with the plugin's frame as the game runs it. </summary>
    private sealed class PlayedScene : IDisposable
    {
        /// <summary> How long a frame is, in seconds: sixty a second unless the scene is played at another rate. </summary>
        public readonly float Dt;

        private readonly int rate;
        private long frames;

        /// <summary> The game's own part of a frame, before the render hook's; and whoever looks at each frame once it is over. </summary>
        public Action? GamePart, Each;

        /// <summary> How long the scene has been played, in seconds. </summary>
        public float Seconds => frames * Dt;

        public readonly FakeGame Game = new();
        public readonly Body Mine, Brio, Cleo;
        public readonly IntimateService Service;
        public readonly NotedPace Pace = new();
        public readonly List<string> Log = new();
        public long Micros = 2_000_000;

        public PlayedScene(bool together = true, int fps = 60)
        {
            rate = fps;
            Dt = 1f / fps;
            Game.LogIn("Aria Vale");
            Game.Config.Enabled = true;
            Mine = Game.Add("Aria Vale", FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);
            Brio = Game.Add("Brio Two", FakeCharacter.WithSockets(Apart, 180f), SetupSource.Debug);
            Cleo = Game.Add("Cleo Wren", FakeCharacter.WithSockets(new Vector3(-1.6f, 0f, 0.4f), 90f), SetupSource.Debug);
            Game.Seat(Mine, 0, 1);
            Game.Seat(Brio, 5, 1005);
            Game.Seat(Cleo, 9, 1009);
            Service = Game.Plugin.Intimate;
            Service.Clock = () => Micros;
            FileLog.Heard += Hear;
            if (together)
                Together();
        }

        private static readonly Vector3 Apart = new(0f, 0f, 1.5f);

        private void Hear(string line)
        {
            if (line.Contains("intimate mode", StringComparison.Ordinal))
                Log.Add(line);
        }

        /// <summary> Brio steps up to Aria, so the plug is well in (the socket some four centimetres in front of the plug's base); or away again. </summary>
        public void Together() => Brio.Character.Place(new Vector3(0f, 0.05f, 0.12f), 180f, 1f);

        public void Away() => Brio.Character.Place(Apart, 180f, 1f);

        public bool In => LinkEngine.IntimateLinkOf(Mine.Member.Runtime).In;

        public IntimateState State => Service.State;

        /// <summary> One frame as the plugin has it: the render hook's work, then what Plugin.Draw does before the windows. </summary>
        public void Frame()
        {
            // The clock is the frames' own count, so it does not drift from them at any rate.
            frames++;
            Micros = 2_000_000 + frames * 1_000_000L / rate;
            GamePart?.Invoke();
            Game.Frame(Dt);
            Theme.Tick(Game.Config.Enabled, Dt);
            Service.Draw();
            Each?.Invoke();
        }

        public void Run(float seconds)
        {
            var frames = (int)MathF.Round(seconds / Dt);
            for (var k = 0; k < frames; k++)
                Frame();
        }

        /// <summary> Goes on until something is so; how long it took in seconds, or NaN when it never was within the time. </summary>
        public float Until(Func<bool> so, float most = 20f)
        {
            var frames = (int)MathF.Round(most / Dt);
            for (var k = 1; k <= frames; k++)
            {
                Frame();
                if (so())
                    return k * Dt;
            }

            return float.NaN;
        }

        /// <summary> True when no body in the scene is handed anything of a climax. </summary>
        public bool NobodyHanded => Game.Bodies.All(body => body.Member.Runtime.Climax.Equals(default(ClimaxBody)));

        public void Dispose()
        {
            FileLog.Heard -= Hear;
            foreach (var body in Game.Bodies)
                body.Character.Dispose();
        }
    }

    /// <summary> Returns how many of the checks failed. </summary>
    private static int IntimateScene()
    {
        scenePassed = sceneFailed = 0;
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);

        SceneSettings();
        SceneOff();
        SceneOn();

        // The whole of it once through, at three frame rates, with the real speed writer on made-up memory.
        foreach (var fps in new[] { 30, 60, 144 })
            SceneWhole(fps);
        SceneNotHolding();
        AnimWorld.FreeAll();
        SceneSameBones();

        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        Console.WriteLine($"intimate mode, whole plugin: {scenePassed} passed, {sceneFailed} failed");
        return sceneFailed;
    }

    private static string Sec(float seconds) => seconds.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    // ---- the settings ----

    private static void SceneSettings()
    {
        var fresh = new Configuration();
        fresh.Prepare();
        SceneCheck("settings: a new user has the mode, its look and its sharing on, no key, no rocking; and no adult content, so none of it does anything",
            fresh is { IntimateMode: true, IntimateLook: true, IntimateShare: true, IntimateKey: 0, RockWhenStill: false, AdultContent: false } && Configuration.CurrentVersion == 13
            && fresh.KeyBinds?.ContainsKey(Entwine.Windows.Hotkeys.Menu) != true);

        // Settings from version 11, as Dalamud reads them from a file that has none of the new names.
        var mine = CharacterSetup.CreateDefault("Aria Vale");
        mine.Sanitize();
        var before = new Configuration { Version = 11, Enabled = true, AdultContent = true, ActsEnabled = true, Setups = [mine], SceneNames = ["Aria Vale"] };
        before.Prepare();
        var file = Newtonsoft.Json.Linq.JObject.FromObject(before);
        foreach (var name in new[] { "IntimateMode", "IntimateLook", "IntimateShare", "IntimateKey", "RockWhenStill", "ClimaxBuildUp", "ClimaxTimer", "KeyBinds", "ServerBar", "IntimateSounds", "IntimateVolume", "PlapSound", "MouthSound", "CumSound", "PlapFiles", "MouthFiles", "CumFiles", "ActsOnSelf" })
            file.Remove(name);
        foreach (var setup in (Newtonsoft.Json.Linq.JArray)file["Setups"]!)
        {
            ((Newtonsoft.Json.Linq.JObject)setup).Remove("Climax");
            ((Newtonsoft.Json.Linq.JObject)setup).Remove("ClimaxFace");
            ((Newtonsoft.Json.Linq.JObject)setup).Remove("ClimaxStrength");
        }

        file["Version"] = 11;
        var text = file.ToString(Newtonsoft.Json.Formatting.None);
        var old = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(text)!;
        var was = old.Version;
        old.Prepare();
        SceneCheck("settings: settings from before intimate mode are brought to the current version with the same defaults, and every other switch as it was",
            was == 11 && !text.Contains("Intimate") && !text.Contains("Climax") && old.Version == Configuration.CurrentVersion
            && old is { IntimateMode: true, IntimateLook: true, IntimateShare: true, IntimateKey: 0, RockWhenStill: false, ClimaxTimer: 0f, ServerBar: true, IntimateSounds: true, IntimateVolume: 0.7f, PlapSound: SoundSource.Default, MouthSound: SoundSource.Default, CumSound: SoundSource.Default, PlapFiles.Count: 0, MouthFiles.Count: 0, CumFiles.Count: 0, Enabled: true, AdultContent: true, ActsEnabled: true, ActsOnSelf: false }
            && old.ClimaxBuildUp == Deform.Climax.BuildFor
            && old.Setups is [{ Name: "Aria Vale", Climax: true, ClimaxFace: true, ClimaxStrength: 1f }] && old.SceneNames is ["Aria Vale"]);

        // Before 1.1 the menu's key was one of a short list; it is carried over as a key like every other, and a number
        // that was no key on that list gives no key at all.
        var kept = new Configuration { Version = 12, IntimateKey = 1 };
        kept.Prepare();
        var odd = new Configuration { Version = 12, IntimateKey = 99 };
        odd.Prepare();
        var low = new Configuration { Version = 12, IntimateKey = -3 };
        low.Prepare();
        SceneCheck("settings: an old key for the menu is carried over as its key, and a number that was no key gives none",
            kept.KeyBinds?.TryGetValue(Entwine.Windows.Hotkeys.Menu, out var chord) == true && chord is { Key: var key, Alt: true, Ctrl: false, Shift: false, Mouse: 0 } && key == Entwine.Windows.Hotkeys.FromOld(1)!.Key
            && odd.KeyBinds?.ContainsKey(Entwine.Windows.Hotkeys.Menu) != true && low.KeyBinds?.ContainsKey(Entwine.Windows.Hotkeys.Menu) != true
            && kept.IntimateKey == 0 && odd.IntimateKey == 0 && low.IntimateKey == 0);
    }

    // ---- off: nothing at all ----

    private static void SceneOff()
    {
        foreach (var (what, set) in new (string, Action<Configuration>)[]
                 {
                     ("its own switch off", config => config.IntimateMode = false),
                     ("adult content off", config => config.AdultContent = false),
                     ("Entwine off", config => config.Enabled = false),
                 })
        {
            using var scene = new PlayedScene(together: false);
            var service = scene.Service;
            service.Pace = scene.Pace;
            set(scene.Game.Config);
            scene.Run(0.5f);
            scene.Together();
            scene.Run(5f);

            // The plug is in all the same where the engine still works on such parts: the mode is what is off.
            var meaningful = what != "its own switch off" || scene.In;
            SceneCheck($"{what}: a plug in for five seconds begins nothing, and the log hears nothing of it", meaningful && !scene.State.Active && scene.State.Shown == 0f && !service.Busy && scene.Log.Count == 0);
            SceneCheck($"{what}: no menu, no look", !service.View.Active && !service.Window.IsOpen && !service.Window.DrawConditions() && ReferenceEquals(Theme.Look, Palette.Entwine) && Theme.Fade == 1f && Theme.Glow == 0f);
            SceneCheck($"{what}: no body is handed anything, no speed is written or given back", scene.NobodyHanded && scene.Pace.Written.Count == 0 && scene.Pace.GaveBack == 0);
            SceneCheck($"{what}: nothing for the partner, and nothing taken from anybody",
                !service.TryShare(out _) && !service.Hear(5, 1005, IntimateWire.Says.On, new IntimateShared(4, 1, true, 300, true), 50, true) && scene.State.Flow.Rev == 0 && !scene.State.Active);
            SceneCheck($"{what}: the menu cannot be asked for, and a press of its buttons does nothing", service.OpenMenu() == IntimateService.MenuAsked.NotOn && !service.Window.IsOpen && Pressed(service.View) == 0 && scene.State.Flow.Rev == 0);
            Theme.Snap(true);
        }
    }

    /// <summary> Presses all four of the view's buttons; how many changes the flow counts afterwards is the caller's to look at. </summary>
    private static int Pressed(IntimateView view)
    {
        view.Slower?.Invoke();
        view.Faster?.Invoke();
        view.Climax?.Invoke();
        view.Again?.Invoke();
        return 0;
    }

    // ---- on: one played scene ----

    private static void SceneOn()
    {
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        using var scene = new PlayedScene(together: false);
        var service = scene.Service;
        var state = scene.State;
        var view = service.View;
        var main = new MainWindow(scene.Game.Plugin);
        main.Show(MainWindow.Tab.Scene);
        var mainSize = new Vector2(470, 560);
        var both = new Vector2(20 + 470 + 24 + 328 + 24, 20 + 560 + 20);

        scene.Run(0.5f);
        SceneCheck("apart: nothing is in, nothing begins", !scene.In && !state.Active && scene.Log.Count == 0);

        // Brio steps up. One second on: the plug is in, but it has not begun.
        scene.Together();
        var inAfter = scene.Until(() => scene.In, 2f);
        scene.Run(1f);
        SceneCheck($"one second after the plug is in (it counts {Sec(inAfter)} s after stepping up): not on yet, the everyday look, no menu",
            scene.In && !state.Active && !view.Active && !service.Window.IsOpen && ReferenceEquals(Theme.Look, Palette.Entwine) && Theme.Fade == 1f && scene.Log.Count == 0 && scene.NobodyHanded);
        ComposeScene("intimate-scene-1-before", both, main, mainSize, service);

        // 1.2 seconds after in: on, one line in the log, the menu open, the look on its way.
        var more = scene.Until(() => state.Active, 2f);
        SceneCheck($"on {Sec(1f + more)} s after the plug is in, with one line in the log: \"{scene.Log.FirstOrDefault()}\"",
            MathF.Abs(1f + more - IntimateWatch.StartAfter) < 0.05f && scene.Log.Count == 1 && scene.Log[0] == "intimate mode: on with Brio Two (own plug in, no looping animation)");
        SceneCheck("the menu opens by itself and is drawn", service.Window.IsOpen && service.Window.DrawConditions() && view is { Active: true, Partner: "Brio Two", Stage: IntimateStage.Going, Pace: 3, PaceLabel: "Normal" });
        SceneCheck("a character set up by hand follows nobody: \"Only on your screen\"", !view.InStep);
        SceneCheck("the look is on its way to wine red and gold as it begins", ReferenceEquals(Theme.Look, Palette.Intimate) && Theme.Fade < 1f);
        scene.Run(Theme.FadeTime + 0.05f);
        SceneCheck($"...and there {Sec(Theme.FadeTime)} s later", Theme.Fade == 1f && Theme.Full.Pink == Palette.Intimate[Tone.Pink] && Theme.Glow == 1f);
        SceneCheck("with nobody to set the animations' speed, the menu says so in one line", view.Note == IntimateBridge.NoLoopNote);
        ComposeScene("intimate-scene-2-after", both, main, mainSize, service);
        SceneCheck("starting changed nothing on the bodies: the speed is as it was, nobody shows anything", state.Speed == 1f && !scene.Mine.Member.Runtime.Climax.Shows && !scene.Brio.Member.Runtime.Climax.Shows && scene.Cleo.Member.Runtime.Climax.Equals(default(ClimaxBody)));

        // Whoever sets the animations' speed: told every frame, of these two and nobody else.
        service.Pace = scene.Pace;
        scene.Mine.Member.Looping = true;
        scene.Run(0.5f);
        var written = scene.Pace.Written;
        SceneCheck($"the speed is written once a frame for the two ({written.Count} frames), who each is as the game names them",
            written.Count == 30 && written.All(w => w.Own is { ObjectIndex: 0, GameObjectId: 1, Loops: true, Companion: false } && w.Partner is { ObjectIndex: 5, GameObjectId: 1005, Loops: false } && w.Speed == 1f));
        SceneCheck("with a loop playing and the speed set, the menu's line is its usual one", view.Note.Length == 0);

        // A press of the menu reaches the state, and the speed that is written follows.
        view.Faster?.Invoke();
        scene.Run(1.5f);
        SceneCheck($"Faster on the menu: the pace is \"{view.PaceLabel}\", and the speed written is x{Sec(written[^1].Speed)}", state.Flow.Step == 4 && view is { Pace: 4, PaceLabel: "Fast", LastBy: IntimateBy.You, LastMove: IntimateMove.Faster } && MathF.Abs(written[^1].Speed - 1.3f) < 0.01f);

        // Pairing's way in and out. Brio is nobody's pair here, but the seam is the same: who, what, and when.
        var shared = service.TryShare(out var said);
        SceneCheck("for pairing: who the partner is as the game names them, that it is on, and that there is news", shared && said is { PartnerIndex: 5, PartnerId: 1005, Says: IntimateWire.Says.On, Dirty: true } && said.Flow is { Step: 4, HasClimax: false });
        service.Told();
        SceneCheck("for pairing: told, the news is no news", service.TryShare(out said) && !said.Dirty);
        SceneCheck("from pairing: what somebody else says is dropped", !service.Hear(9, 1009, IntimateWire.Says.On, new IntimateShared((ushort)(said.Flow.Rev + 1), 0, false, 0), 80, true) && state.Flow.Step == 4);
        var took = service.Hear(5, 1005, IntimateWire.Says.On, new IntimateShared((ushort)(said.Flow.Rev + 1), 3, false, 0), 80, true);
        scene.Frame();
        SceneCheck("from pairing: what the partner says is taken, and the menu says who", took && state.Flow.Step == 3 && view is { InStep: true, Pace: 3, LastBy: IntimateBy.Them, LastMove: IntimateMove.Slower });
        scene.Game.Config.IntimateShare = false;
        SceneCheck("sharing off: nothing for the partner, nothing taken", !service.TryShare(out _) && !service.Hear(5, 1005, IntimateWire.Says.On, new IntimateShared((ushort)(said.Flow.Rev + 5), 0, false, 0), 80, true) && state.Flow.Step == 3);
        scene.Game.Config.IntimateShare = true;

        // The menu closed: the mode goes on. Asked for again: it is back.
        service.Window.IsOpen = false;
        scene.Run(0.5f);
        SceneCheck("the menu closed: the mode goes on, the menu stays closed", state.Active && !service.Window.IsOpen);
        var chat = scene.Game.Chat.Count;
        scene.Game.Command("intimate");
        SceneCheck("asked for (/entwine intimate): it is back, and nothing is said in the chat", service.Window.IsOpen && scene.Game.Chat.Count == chat);

        // The climax: the two bodies are handed it, the one standing by nothing.
        var asked = scene.Game.Deformer.SoundsAsked;
        var gushesBefore = asked[(int)Entwine.Sound.SoundKind.Cum];
        view.Climax?.Invoke();
        scene.Until(() => state.Now.Phase == IntimatePhase.Climax, 10f);
        scene.Run(0.6f);
        var (mine, brio, cleo) = (scene.Mine.Member.Runtime.Climax, scene.Brio.Member.Runtime.Climax, scene.Cleo.Member.Runtime.Climax);
        SceneCheck($"in the climax the two bodies are handed it (level {Sec(mine.Level)}, pulse {mine.PulseNumber}), each in its part; the one standing by nothing",
            mine is { Level: > 0.9f, PulseNumber: 1, Gives: true } && brio is { Level: > 0.9f, PulseNumber: 1, Gives: false } && cleo.Equals(default(ClimaxBody)) && view is { Stage: IntimateStage.Climax, PaceLabel: "Together" });
        scene.Run(1.6f);
        var gushes = asked[(int)Entwine.Sound.SoundKind.Cum] - gushesBefore;
        SceneCheck($"sounds: no gush before the climax, then two to four in its first 2.2 s ({gushes})",
            gushesBefore == 0 && gushes is >= 2 and <= 4);

        // Its own switch off in the middle of it: off within the frame, the look goes back, everything is given back.
        var writes = written.Count;
        scene.Game.Config.IntimateMode = false;
        scene.Frame();
        SceneCheck($"its switch off in the middle of the climax: off within the frame, and the log says why: \"{scene.Log.LastOrDefault()}\"",
            !state.Active && !view.Active && !service.Window.DrawConditions() && scene.Log.Count == 2 && scene.Log[1] == "intimate mode: off (its switch is off)" && ReferenceEquals(Theme.Look, Palette.Entwine));
        scene.Run(1.5f);
        var sockets = scene.Game.Bodies.SelectMany(body => body.Member.Runtime.Sockets).ToList();
        SceneCheck("...then the bodies are as they were, nothing of the climax is left in a socket, the speed was eased back and given back once, and nothing more is written",
            scene.NobodyHanded && !service.Busy && scene.Pace.GaveBack == 1 && written.Count > writes && MathF.Abs(written[^1].Speed - 1f) < 0.002f && Theme.Fade == 1f && Theme.Full.Pink == Palette.Entwine[Tone.Pink]
            && sockets.Count > 0 && sockets.All(socket => socket.Enter is { Fill: 0f, FillTop: 0f, FillShown: 0f, FillBy: null, PumpTip: 1f }));
        writes = written.Count;
        scene.Run(1f);
        SceneCheck("...and stays so", written.Count == writes && scene.Log.Count == 2 && !state.Active);

        // Switched on again with the plug still in: it begins as ever, and the menu opens again though it was closed.
        service.Window.IsOpen = false;
        scene.Game.Config.IntimateMode = true;
        var again = scene.Until(() => state.Active, 3f);
        SceneCheck($"the switch on again: on {Sec(again)} s later, at Normal, and the menu opens again", MathF.Abs(again - IntimateWatch.StartAfter) < 0.05f && service.Window.IsOpen && view is { Pace: 3, LastMove: IntimateMove.None } && scene.Log.Count == 3);

        // Out: six seconds, then off with the reason.
        scene.Away();
        scene.Until(() => !scene.In, 2f);
        var ended = scene.Until(() => !state.Active, 10f);
        SceneCheck($"out: off {Sec(ended)} s later: \"{scene.Log.LastOrDefault()}\"", MathF.Abs(ended - IntimateWatch.EndAfter) < 0.1f && scene.Log.Count == 4 && scene.Log[3] == "intimate mode: off (out for a while)");
        scene.Run(1.5f);
        SceneCheck("...and the look is the everyday one again", ReferenceEquals(Theme.Look, Palette.Entwine) && Theme.Fade == 1f && !view.Active && scene.NobodyHanded && scene.Pace.GaveBack == 2);

        // In again, then the user leaves (/entwine intimate off): off at once; asked back, it begins again.
        scene.Together();
        scene.Until(() => state.Active, 4f);
        var left = service.Leave();
        scene.Frame();
        SceneCheck($"leaving: off at once: \"{scene.Log.LastOrDefault()}\"", left && !state.Active && scene.Log.Count == 6 && scene.Log[5] == "intimate mode: off (left by the user)");
        scene.Run(3f);
        var stays = !state.Active && scene.In;
        chat = scene.Game.Chat.Count;
        scene.Game.Command("intimate");
        var line = scene.Game.Chat.Count == chat + 1 ? scene.Game.Chat[^1] : string.Empty;
        var back = scene.Until(() => state.Active, 3f);
        SceneCheck($"...it stays off with the plug in; asked back (/entwine intimate), the chat says \"{line}\" and it is on {Sec(back)} s later",
            stays && line == "[Entwine] Intimate mode will start again by itself." && MathF.Abs(back - IntimateWatch.StartAfter) < 0.05f && service.Window.IsOpen);
        chat = scene.Game.Chat.Count;
        scene.Game.Command("intimate off");
        scene.Frame();
        scene.Game.Command("intimate off");
        SceneCheck($"/entwine intimate off: \"{string.Join("\", \"", scene.Game.Chat.Skip(chat))}\"",
            !state.Active && scene.Game.Chat.Skip(chat).SequenceEqual(["[Entwine] Left intimate mode.", "[Entwine] Intimate mode isn't going on right now."]));
        scene.Away();
        scene.Run(IntimateWatch.LeftFor + 0.5f);
        chat = scene.Game.Chat.Count;
        scene.Game.Command("intimate");
        SceneCheck($"apart, /entwine intimate says \"{(scene.Game.Chat.Count > chat ? scene.Game.Chat[^1] : string.Empty)}\"", scene.Game.Chat.Count == chat + 1 && scene.Game.Chat[^1] == "[Entwine] Intimate mode is on and waiting: it starts by itself once a penis goes in. Its menu opens then." && !state.Active);
        scene.Together();
        scene.Until(() => state.Active, 4f);

        // A change of zone: whoever sets the speed forgets, and is not asked to give anything back.
        var gaveBack = scene.Pace.GaveBack;
        typeof(IntimateService).GetMethod("Forget", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(service, null);
        SceneCheck("a change of zone: the speeds are forgotten, not given back", scene.Pace.Forgot == 1 && scene.Pace.GaveBack == gaveBack && !service.TryShare(out _));
    }

    /// <summary> The main window and, when it is there, the menu beside it, in whatever look the theme shows right now. </summary>
    private static void ComposeScene(string name, Vector2 size, MainWindow main, Vector2 mainSize, IntimateService service)
    {
        // Compose leaves the everyday look behind: what the theme was doing is put back after.
        var (look, fade) = (Theme.Look, Theme.Fade);
        var windows = new List<Placed> { new(main, new Vector2(20, 20), mainSize) };
        if (service.Window.IsOpen && service.Window.DrawConditions())
            windows.Add(new Placed(service.Window, new Vector2(20 + 470 + 24, 20)));
        Compose(name, size, 1f, null, windows.ToArray());
        if (fade >= 1f)
            Theme.Snap(look);
    }
}
