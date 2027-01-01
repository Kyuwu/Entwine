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

/// <summary> Intimate mode through the whole plugin, played frame by frame as the game would. </summary>
internal static partial class Shots
{
    private static int scenePassed, sceneFailed;

    private static void SceneCheck(string name, bool ok)
    {
        if (ok)
        {
            scenePassed++;

            if (Environment.GetEnvironmentVariable("ENTWINE_ALL") == "1")
                Console.WriteLine($"ok    intimate mode: {name}");
            return;
        }

        sceneFailed++;
        Console.WriteLine($"FAIL  intimate mode: {name}");
    }

    /// <summary> Only these checks and their pictures. </summary>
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

        /// <param name="hugs"> Whether the three have hugs on. Off unless a scene shows a hug: these scenes show hands that hold, and Aria and Brio face to face would hug instead. </param>
        public PlayedScene(bool together = true, int fps = 60, bool hugs = false)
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
            foreach (var name in new[] { "Aria Vale", "Brio Two", "Cleo Wren" })
                Game.Config.SetupFor(name).Hugs = hugs;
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
        SceneHug();
        SceneCumSkins();

        foreach (var fps in new[] { 30, 60, 144 })
            SceneWhole(fps);
        SceneNotHolding();
        SceneStops();
        SceneEmoteOver();
        SceneStays();
        SceneHeld();
        AnimWorld.FreeAll();
        SceneSameBones();

        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        Console.WriteLine($"intimate mode, whole plugin: {scenePassed} passed, {sceneFailed} failed");
        return sceneFailed;
    }

    private static string Sec(float seconds) => seconds.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    private static void SceneSettings()
    {
        var fresh = new Configuration();
        fresh.Prepare();
        SceneCheck("settings: a new user has the mode on, no key, no rocking; and no adult content, so none of it does anything",
            fresh is { IntimateMode: true, IntimateKey: 0, RockWhenStill: false, AdultContent: false } && Configuration.CurrentVersion == 17
            && fresh.KeyBinds?.ContainsKey(Entwine.Windows.Hotkeys.Menu) != true);

        var mine = CharacterSetup.CreateDefault("Aria Vale");
        mine.Sanitize();
        var before = new Configuration { Version = 11, Enabled = true, AdultContent = true, Setups = [mine], SceneNames = ["Aria Vale"] };
        before.Prepare();
        var file = Newtonsoft.Json.Linq.JObject.FromObject(before);
        foreach (var name in new[] { "IntimateMode", "IntimateCompact", "IntimateNewMenu", "IntimateMenuStays", "IntimateStay", "IntimateKey", "IntimatePullOut", "IntimateAim", "RockWhenStill", "ClimaxBuildUp", "ClimaxTimer", "KeyBinds", "ServerBar", "IntimateSounds", "IntimateVolume", "PlapSounds", "MouthSounds", "CumSounds", "ActsOnSelf" })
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
            && old is { IntimateMode: true, IntimateCompact: false, IntimateNewMenu: true, IntimateMenuStays: true, IntimateStay: true, IntimateKey: 0, IntimatePullOut: false, IntimateAim: 0, RockWhenStill: false, ClimaxTimer: 0f, ServerBar: true, IntimateSounds: true, IntimateVolume: 0.7f, PlapSounds: { Source: SoundSource.Own, Files.Count: 0 }, MouthSounds: { Source: SoundSource.Own, Files.Count: 0 }, CumSounds: { Source: SoundSource.Own, Files.Count: 0 }, Enabled: true, AdultContent: true, ActsOnSelf: false }
            && old.ClimaxBuildUp == Deform.Climax.BuildFor
            && old.Setups is [{ Name: "Aria Vale", Climax: true, ClimaxFace: true, ClimaxStrength: 1f }] && old.SceneNames is ["Aria Vale"]);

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

    /// <summary> With its setting on, as it comes, the menu stays once a round is over by itself: until the user closes it, by any of the ways, or the next round begins. </summary>
    private static void SceneStays()
    {
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        using var scene = new PlayedScene(together: false);
        var (service, config) = (scene.Service, scene.Game.Config);
        var (view, state, window) = (service.View, scene.State, service.Window);
        bool Shows() => window.IsOpen && window.DrawConditions();
        bool Round()
        {
            scene.Together();
            var on = scene.Until(() => state.Active, 6f);
            scene.Run(0.5f);
            return state.Active && Shows() && !view.Lingers;
        }

        bool Over()
        {
            scene.Away();
            scene.Until(() => !state.Active, 12f);
            scene.Run(0.5f);
            return !state.Active;
        }

        (config.IntimateNewMenu, config.IntimateMenuStays) = (true, true);
        scene.Run(0.5f);
        SceneCheck("stays: no menu before the first round", !Shows() && !view.Lingers);
        SceneCheck("stays: a round over by itself leaves its menu", Round() && Over() && view.Lingers && Shows() && view is { Active: false, MayClimax: false, MayFaster: false, MayStart: true });
        // Whoever was in it still hears that it is over, as without the menu.
        var tells = service.TryShare(out var told, anyone: true);
        SceneCheck($"stays: nothing goes on behind it: the everyday look ({ReferenceEquals(Theme.Look, Palette.Entwine)}), and nobody is told of a round ({tells}, {told.Says})", ReferenceEquals(Theme.Look, Palette.Entwine) && (told.Says & IntimateWire.Says.On) == 0);
        scene.Run(20f);
        SceneCheck("stays: also after a while", view.Lingers && Shows());
        SceneCheck("stays: the next round goes on in it", Round() && Over() && view.Lingers);

        view.Shut!.Invoke();
        scene.Run(0.5f);
        SceneCheck("stays: its cross closes it", !view.Lingers && !Shows());
        SceneCheck("stays: and the next round opens it again", Round());
        view.Leave!.Invoke();
        scene.Run(0.5f);
        SceneCheck("stays: ended by the user it goes at once", !state.Active && !view.Lingers && !Shows());
        Over();
        scene.Run(4f);

        SceneCheck("stays: hidden in the round, nothing stays", Round() && Hide() && Over() && !view.Lingers && !Shows());
        SceneCheck("stays: closed with Escape after it, it is closed", Round() && Over() && view.Lingers && Hide() && !view.Lingers && !Shows());
        SceneCheck("stays: its key closes it as well", Round() && Over() && view.Lingers && Flip() && !view.Lingers && !Shows() && !state.Active);

        SceneCheck("stays: Start begins a round alone in it", Round() && Over() && Start() && state.Solo && !view.Lingers && Shows());
        service.EndRound(says: false);
        scene.Run(4f);

        SceneCheck("stays: with adult content off it is gone", Round() && Over() && view.Lingers && Set(() => config.AdultContent = false) && !Shows());
        SceneCheck("stays: and not back with that on again", Set(() => config.AdultContent = true) && !view.Lingers && !Shows());
        SceneCheck("stays: switched off it is gone, and goes with the next round", Round() && Over() && view.Lingers && Set(() => config.IntimateMenuStays = false) && !Shows() && Round() && Over() && !view.Lingers && !Shows());
        Theme.Snap(true);

        bool Hide()
        {
            window.IsOpen = false;
            scene.Run(0.2f);
            return true;
        }

        bool Flip()
        {
            service.FlipMenu();
            scene.Run(0.2f);
            return true;
        }

        bool Start()
        {
            view.Start!.Invoke();
            scene.Run(0.2f);
            return state.Active;
        }

        bool Set(Action what)
        {
            what();
            scene.Run(0.3f);
            return true;
        }
    }

    /// <summary> With cum on, a body's whole skin is read once a plug is in it, and kept until cum is switched off.
    /// A body that only stands by is never read. </summary>
    private static void SceneCumSkins()
    {
        using var scene = new PlayedScene(together: false);
        var config = scene.Game.Config;
        (config.AdultContent, config.CumEnabled, config.LegacyTouch, config.IntimateMode) = (true, true, true, false);
        const System.Reflection.BindingFlags Inside = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var skin = (SkinReader)typeof(Deformer).GetField("skin", Inside)!.GetValue(scene.Game.Deformer)!;
        var choose = typeof(Deformer).GetMethod("ChooseWholeSkins", Inside)!;
        scene.Each = () => choose.Invoke(scene.Game.Deformer, [config]);
        bool Whole(Body body) => skin.WholeSkinFor.Contains(body.Member.Runtime);

        scene.Run(0.5f);
        var apart = (Mine: Whole(scene.Mine), Brio: Whole(scene.Brio), Cleo: Whole(scene.Cleo));
        scene.Together();
        scene.Until(() => scene.In, 2f);
        scene.Run(0.2f);
        SceneCheck($"cum, whole skins: apart only the user's ({apart}); with the plug in and intimate mode off, Brio's too ({Whole(scene.Brio)}), never Cleo's ({Whole(scene.Cleo)})",
            apart is { Mine: true, Brio: false, Cleo: false } && scene.In && !scene.State.Active && Whole(scene.Mine) && Whole(scene.Brio) && !Whole(scene.Cleo));

        scene.Away();
        scene.Until(() => !scene.In, 2f);
        scene.Run(0.5f);
        var kept = Whole(scene.Brio);
        config.CumEnabled = false;
        scene.Run(0.2f);
        var off = (Mine: Whole(scene.Mine), Brio: Whole(scene.Brio));
        config.CumEnabled = true;
        scene.Run(0.2f);
        SceneCheck($"cum, whole skins: Brio's kept once the plug is out ({kept}), none with cum off ({off}), and Brio's not again with cum back on and apart ({Whole(scene.Brio)})",
            !scene.In && kept && off is { Mine: false, Brio: false } && Whole(scene.Mine) && !Whole(scene.Brio));
    }

    /// <summary> With hugs on, as a new setup has them, two face to face hug through the mode instead of holding hands. </summary>
    private static void SceneHug()
    {
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        using var scene = new PlayedScene(together: false, hugs: true);
        var service = scene.Service;
        var main = new MainWindow(scene.Game.Plugin);
        main.Show(MainWindow.Tab.Overview);

        scene.Run(0.5f);
        scene.Together();
        scene.Until(() => scene.In, 2f);
        var on = scene.Until(() => scene.State.Active, 3f);
        scene.Run(Theme.FadeTime + 1f);
        var runtime = scene.Mine.Member.Runtime;
        SceneCheck($"hugs on: the mode starts as usual ({Sec(on)} s after the plug is in), and Aria hugs Brio with both arms",
            scene.State.Active && runtime.HugPartner?.Label == "Brio Two" && runtime.HugWeight > 0.5f && runtime.Hands.Count(Words.IsHugging) == 2);
        ComposeScene("intimate-scene-hug", new Vector2(20 + 470 + 24 + 328 + 24, 20 + 560 + 20), main, new Vector2(470, 560), service);
    }

    private static void SceneOn()
    {
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        using var scene = new PlayedScene(together: false);
        var service = scene.Service;
        var state = scene.State;
        var view = service.View;
        var main = new MainWindow(scene.Game.Plugin);
        main.Show(MainWindow.Tab.Overview);
        var mainSize = new Vector2(470, 560);
        var both = new Vector2(20 + 470 + 24 + 328 + 24, 20 + 560 + 20);

        scene.Run(0.5f);
        SceneCheck("apart: nothing is in, nothing begins", !scene.In && !state.Active && scene.Log.Count == 0);

        scene.Together();
        var inAfter = scene.Until(() => scene.In, 2f);
        scene.Run(1f);
        SceneCheck($"one second after the plug is in (it counts {Sec(inAfter)} s after stepping up): not on yet, the everyday look, no menu",
            scene.In && !state.Active && !view.Active && !service.Window.IsOpen && ReferenceEquals(Theme.Look, Palette.Entwine) && Theme.Fade == 1f && scene.Log.Count == 0 && scene.NobodyHanded);
        ComposeScene("intimate-scene-1-before", both, main, mainSize, service);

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

        service.Pace = scene.Pace;
        scene.Mine.Member.Looping = true;
        scene.Run(0.5f);
        var written = scene.Pace.Written;
        SceneCheck($"the speed is written once a frame for the two ({written.Count} frames), who each is as the game names them",
            written.Count == 30 && written.All(w => w.Own is { ObjectIndex: 0, GameObjectId: 1, Loops: true, Companion: false } && w.Partner is { ObjectIndex: 5, GameObjectId: 1005, Loops: false } && w.Speed == 1f));
        SceneCheck("with a loop playing and the speed set, the menu's line is its usual one", view.Note.Length == 0);

        view.Faster?.Invoke();
        scene.Run(1.5f);
        SceneCheck($"Faster on the menu: the pace is \"{view.PaceLabel}\", and the speed written is x{Sec(written[^1].Speed)}", state.Flow.Step == 4 && view is { Pace: 4, PaceLabel: "Fast", LastBy: IntimateBy.You, LastMove: IntimateMove.Faster } && MathF.Abs(written[^1].Speed - 1.3f) < 0.01f);

        var shared = service.TryShare(out var said);
        SceneCheck("for pairing: who the partner is as the game names them, that it is on, and that there is news", shared && said is { PartnerIndex: 5, PartnerId: 1005, Says: IntimateWire.Says.On, Dirty: true } && said.Flow is { Step: 4, HasClimax: false });
        service.Told();
        SceneCheck("for pairing: told, the news is no news", service.TryShare(out said) && !said.Dirty);
        SceneCheck("from pairing: what somebody else says is dropped", !service.Hear(9, 1009, IntimateWire.Says.On, new IntimateShared((ushort)(said.Flow.Rev + 1), 0, false, 0), 80, true) && state.Flow.Step == 4);
        var took = service.Hear(5, 1005, IntimateWire.Says.On, new IntimateShared((ushort)(said.Flow.Rev + 1), 3, false, 0), 80, true);
        scene.Frame();
        SceneCheck("from pairing: what the partner says is taken, and the menu says who", took && state.Flow.Step == 3 && view is { InStep: true, Pace: 3, LastBy: IntimateBy.Them, LastMove: IntimateMove.Slower });

        service.Window.IsOpen = false;
        scene.Run(0.5f);
        SceneCheck("the menu closed: the mode goes on, the menu stays closed", state.Active && !service.Window.IsOpen);
        main.Show(MainWindow.Tab.Intimate);
        ComposeScene("intimate-scene-show-the-menu", both, main, mainSize, service);
        SceneCheck($"going on, the Intimate tab says so (\"{IntimatePanel.StatusSeen}\") and has {IntimatePanel.OpenMenuLabel}",
            IntimatePanel.MenuButtonSeen && IntimatePanel.StatusSeen.StartsWith("Going on", StringComparison.Ordinal));
        main.Show(MainWindow.Tab.Overview);
        var chat = scene.Game.Chat.Count;
        scene.Game.Command("intimate");
        SceneCheck("asked for (/entwine intimate): it is back, and nothing is said in the chat", service.Window.IsOpen && scene.Game.Chat.Count == chat);

        var asked = scene.Game.Deformer.SoundsAsked;
        var (he, her) = (scene.Mine.Member.Runtime, scene.Brio.Member.Runtime);
        (he.Race, her.Race) = (101, 801);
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

        // Whose voices they are, pulse by pulse: each of the two has one of their own sex, two men never the same by themselves, and a body that takes no part has none.
        (string He, string Her) Heard(int gives, int takes, string picked = "")
        {
            (he.Race, her.Race, her.Setup.Voice) = (gives, takes, picked);
            var moans = asked[(int)Entwine.Sound.SoundKind.Moan];
            scene.Until(() => asked[(int)Entwine.Sound.SoundKind.Moan] > moans, 2f);
            scene.Frame();
            var both = scene.Game.Deformer;
            return (both.GivesSeen.Voice?.Id ?? "none", both.TakesSeen.Voice?.Id ?? "none");
        }

        bool Is(string id, bool woman) => Entwine.Sound.Voices.Find(id) is { } voice && voice.Woman == woman;
        var (two, men, small, chosen) = (Heard(101, 801), Heard(101, 301), Heard(101, 1201), Heard(101, 801, "gentle"));
        her.Setup.Voice = string.Empty;
        SceneCheck($"moans in the climax: his and hers ({two.He} and {two.Her}), two men each their own ({men.He} and {men.Her}), none of a body that takes no part ({small.Her}), and the voice that is picked ({chosen.Her})",
            Is(two.He, false) && Is(two.Her, true) && Is(men.He, false) && Is(men.Her, false) && men.He != men.Her && small.Her == "none" && chosen.Her == "gentle" && state.Now.Phase == IntimatePhase.Climax);

        // Whoever of the two takes, and whoever picked: the pick stays, else the voice of the user's own character does.
        (string He, string Her) Rule(string his, string hers, bool heTakes)
        {
            (he.Race, her.Race, he.Setup.Voice, her.Setup.Voice) = (101, 301, his, hers);
            var (takes, gives) = heTakes ? Entwine.Deform.Deformer.VoicesOf(he, her) : Entwine.Deform.Deformer.VoicesOf(her, he);
            (he.Setup.Voice, her.Setup.Voice) = (string.Empty, string.Empty);
            return heTakes ? (takes!.Id, gives!.Id) : (gives!.Id, takes!.Id);
        }

        var usual = Rule(string.Empty, string.Empty, true);
        var wrong = new[] { true, false }.SelectMany(way => new[]
        {
            (Why: "nothing picked", Got: Rule("", "", way), Want: usual), (Why: "the other picked the user's", Got: Rule("", usual.He, way), Want: (He: usual.Her, Her: usual.He)),
            (Why: "a pack that is not here", Got: Rule("", "own:00000000", way), Want: usual), (Why: "the user picked", Got: Rule("gentle", "", way), Want: (He: "gentle", Her: "rough")),
            (Why: "both picked the same", Got: Rule("rough", "rough", way), Want: (He: "rough", Her: "rough")),
        }).Where(one => one.Got != one.Want).Select(one => $"{one.Why}: {one.Got}").ToList();
        SceneCheck($"moans: two together never sound the same by themselves, whoever takes, and what somebody picked stays ({(wrong.Count == 0 ? "all" : string.Join("; ", wrong))})", usual.He != usual.Her && wrong.Count == 0);
        (he.Race, her.Race) = (0, 0);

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

        service.Window.IsOpen = false;
        scene.Game.Config.IntimateMode = true;
        var again = scene.Until(() => state.Active, 3f);
        SceneCheck($"the switch on again: on {Sec(again)} s later, at Normal, and the menu opens again", MathF.Abs(again - IntimateWatch.StartAfter) < 0.05f && service.Window.IsOpen && view is { Pace: 3, LastMove: IntimateMove.None } && scene.Log.Count == 3);

        scene.Away();
        scene.Until(() => !scene.In, 2f);
        var ended = scene.Until(() => !state.Active, 10f);
        SceneCheck($"out: off {Sec(ended)} s later: \"{scene.Log.LastOrDefault()}\"", MathF.Abs(ended - IntimateWatch.EndAfter) < 0.1f && scene.Log.Count == 4 && scene.Log[3] == "intimate mode: off (out for a while)");
        scene.Run(1.5f);
        SceneCheck("...and the look is the everyday one again", ReferenceEquals(Theme.Look, Palette.Entwine) && Theme.Fade == 1f && !view.Active && scene.NobodyHanded && scene.Pace.GaveBack == 2);

        scene.Together();
        scene.Until(() => state.Active, 4f);
        var left = service.Leave();
        scene.Frame();
        SceneCheck($"leaving: off at once: \"{scene.Log.LastOrDefault()}\"", left && !state.Active && scene.Log.Count == 6 && scene.Log[5] == "intimate mode: off (left by the user)");
        scene.Run(3f);
        var stays = !state.Active && scene.In;
        main.Show(MainWindow.Tab.Intimate);
        ComposeScene("intimate-scene-round-ended", both, main, mainSize, service);
        SceneCheck($"ended with the plug still in, the Intimate tab says the round ended and has {IntimatePanel.StartAgainLabel}, not Waiting (\"{IntimatePanel.StatusSeen}\")",
            stays && IntimatePanel.StartAgainSeen && !IntimatePanel.MenuButtonSeen && IntimatePanel.StatusSeen == IntimatePanel.RoundEnded && service.Status is { Running: false, Left: true });
        main.Show(MainWindow.Tab.Overview);
        chat = scene.Game.Chat.Count;
        scene.Game.Command("intimate");
        var line = scene.Game.Chat.Count == chat + 1 ? scene.Game.Chat[^1] : string.Empty;
        var atOnce = state.Solo;
        var back = scene.Until(() => state.Partner != null, 3f);
        SceneCheck($"...it stays off with the plug in; asked for (/entwine intimate), the chat says \"{line}\", it is on at once and with the partner {Sec(back)} s later",
            stays && atOnce && line == "[Entwine] Solo is on. Its menu is open." && MathF.Abs(back - IntimateWatch.StartAfter) < 0.05f && service.Window.IsOpen);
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
        SceneCheck($"apart, /entwine intimate says \"{(scene.Game.Chat.Count > chat ? scene.Game.Chat[^1] : string.Empty)}\", and it is on alone with its menu open",
            scene.Game.Chat.Count == chat + 1 && scene.Game.Chat[^1] == "[Entwine] Solo is on. Its menu is open." && state.Solo && service.Window.IsOpen);
        scene.Together();
        scene.Until(() => state.Partner != null, 4f);

        scene.Run(1f);
        var paced = scene.Pace.Written.Count > 0;
        var (gaveBefore, logBefore) = (scene.Pace.GaveBack, scene.Log.Count);
        var toastsBefore = scene.Game.Plugin.Toasts.All.Count;
        var heard = service.Hear(5, 1005, IntimateWire.Says.Left, default(IntimateShared), 80, true);
        var told = scene.Game.Plugin.Toasts.All.Count > toastsBefore ? scene.Game.Plugin.Toasts.All[^1] : null;
        SceneCheck($"the partner ended the round: a toast says so, with the whole name of a Brio actor and how to go on (\"{told?.Title}\": \"{told?.Message}\")",
            told is { Title: IntimateService.RoundOverTitle } && told.Message == "Brio Two ended the round. It starts again once you pull out.");
        var endedAtOnce = !state.Active;
        scene.Run(1.5f);
        SceneCheck($"the partner ended the round (End, their key or /entwine intimate off): it ends here too, and the speeds go back (paced before: {paced}, {scene.Pace.GaveBack - gaveBefore} given back): \"{string.Join("\", \"", scene.Log.Skip(logBefore))}\"",
            heard && endedAtOnce && !state.Active && scene.Log.Skip(logBefore).Contains("intimate mode: off (the partner ended it)") && scene.Pace.GaveBack > gaveBefore);
        scene.Game.Command("intimate");
        scene.Until(() => state.Active, 4f);

        var gaveBack = scene.Pace.GaveBack;
        typeof(IntimateService).GetMethod("Forget", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(service, null);
        SceneCheck("a change of zone: the speeds are forgotten, not given back", scene.Pace.Forgot == 1 && scene.Pace.GaveBack == gaveBack && !service.TryShare(out _));
    }

    /// <summary> The main window and, when it is there, the menu beside it, in whatever look the theme shows right now. </summary>
    private static void ComposeScene(string name, Vector2 size, MainWindow main, Vector2 mainSize, IntimateService service)
    {
        var (look, fade) = (Theme.Look, Theme.Fade);
        var windows = new List<Placed> { new(main, new Vector2(20, 20), mainSize) };
        if (service.Window.IsOpen && service.Window.DrawConditions())
            windows.Add(new Placed(service.Window, new Vector2(20 + 470 + 24, 20)));
        Compose(name, size, 1f, null, windows.ToArray());
        if (fade >= 1f)
            Theme.Snap(look);
    }
}
