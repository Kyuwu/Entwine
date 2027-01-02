using System;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Entwine.Bones;
using Entwine.Deform;
using Entwine.Interop;
using Entwine.Intimate;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Windows;

namespace Entwine;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static ITargetManager Targets { get; private set; } = null!;
    [PluginService] internal static IPartyList Party { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static ISigScanner SigScanner { get; private set; } = null!;
    [PluginService] internal static IGameInteropProvider Interop { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static IContextMenu ContextMenu { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IDataManager Data { get; private set; } = null!;
    [PluginService] internal static IDtrBar DtrBar { get; private set; } = null!;
    [PluginService] internal static IGameConfig GameConfig { get; private set; } = null!;
    [PluginService] internal static ITextureProvider Textures { get; private set; } = null!;
    [PluginService] internal static ITextureSubstitutionProvider Replaced { get; private set; } = null!;

    private const string CommandName = "/entwine";

    internal Configuration Configuration { get; }
    internal LinkTracker Tracker { get; }
    internal Deformer Deformer { get; }
    internal RenderHook RenderHook { get; }

    private readonly PosingHook posingHook;
    internal Overlay Overlay { get; }
    internal BonePicker Picker { get; }

    /// <summary> Holding and petting with the mouse, while its key is held. </summary>
    internal ActInput Acts { get; }
    internal IpcProvider Ipc { get; }

    /// <summary> Entwine's own pairing. </summary>
    internal PairService Pairing { get; }

    /// <summary> Pairing in the game itself: the menu entry on players, and the notifications for requests. </summary>
    internal PairPrompts Prompts { get; }

    /// <summary> Entwine's own toasts, drawn as Lightless draws its notifications. </summary>
    internal ToastWindow Toasts { get; }

    /// <summary> The user's companions: characters made on this computer that are summoned beside them and follow them. </summary>
    internal Companions.CompanionService Companions { get; }

    /// <summary> Customize+ tells here that it changed somebody's body. </summary>
    private readonly Dalamud.Plugin.Ipc.ICallGateSubscriber<ushort, Guid, object> reshaped;

    /// <summary> The little things that circle the user, on this screen alone. </summary>
    internal Companions.OrbiterGroup Orbiters { get; }

    /// <summary> The game's own effects, for companions that come and go. </summary>
    internal GameVfx Vfx { get; }
    private readonly GameEffects? effectsOut, popsOut;

    /// <summary> True while none of those effects may show (see <see cref="Entwine.Companions.Appearing.NoEffects"/>). </summary>
    internal static bool NoEffectsNow => NoEffects(ClientState.IsGPosing);

    /// <summary> The same for those that are part of an animation: they go on in group pose, as the animation does. </summary>
    internal static bool NoHeldEffectsNow => NoEffects(false);

    private static bool NoEffects(bool gpose) => Entwine.Companions.Appearing.NoEffects(ClientState.IsLoggedIn && !Condition[ConditionFlag.LoggingOut], gpose,
        Condition[ConditionFlag.OccupiedInCutSceneEvent] || Condition[ConditionFlag.WatchingCutscene] || Condition[ConditionFlag.WatchingCutscene78],
        Condition[ConditionFlag.BetweenAreas] || Condition[ConditionFlag.BetweenAreas51]);

    /// <summary> The hearts that go with them. </summary>
    internal Bursts Bursts { get; } = new();

    /// <summary> The toy link to Intiface Central. </summary>
    internal Toys.ToyService Toys { get; }

    /// <summary> The characters cum is drawn with: client characters with the cum model, posed piece by piece. </summary>
    internal Cum.CumStandIns StandIns { get; }

    /// <summary> Cum: shots, what lands and stays, what fills and flows out (see Cum.CumService), stepped by the deformer. </summary>
    internal Cum.CumService Cum { get; }

    /// <summary> Clothes that come off under a hand that pulls, and go back on (see Clothes.ClothesService). </summary>
    internal Clothes.ClothesService Clothes { get; }
    internal Dialogs.DialogService Dialogs { get; }

    /// <summary> The moodles and the effects of mods that the user has keys for. </summary>
    internal Pops.PopService Pops { get; }

    /// <summary> Intimate mode's sounds, played by the plugin itself (see Sound.SoundService). </summary>
    internal Sound.SoundService Sounds { get; }

    /// <summary> A round nobody is in, to hear what is set on the Sounds page. </summary>
    internal Sound.ARound Hearing { get; }

    /// <summary> The companions' emote wheel at the mouse: /entwine wheel, or its key. </summary>
    internal EmoteWheel Wheel { get; }

    /// <summary> Intimate mode: its state, its menu and its look. </summary>
    internal IntimateService Intimate { get; }

    /// <summary> Sync and Adjust with one partner, with or without intimate mode: Overview, the menu's bottom row, /entwine sync, /entwine adjust and /entwine lineup. </summary>
    internal PartnerTools Tools { get; }

    /// <summary> Sets the speed the two characters of intimate mode play their looping animations at, on this computer only. </summary>
    internal AnimSpeed AnimSpeed { get; }

    /// <summary> Finds and plays the animations in the user's mods, for the Animations tab; null where there is nobody who does. </summary>
    internal Anims.IAnimStage? Animations { get; private set; }

    private readonly Anims.AnimService animations;

    /// <summary> Shows the people of the animations' pictures as they look. </summary>
    internal Portraits.BodyPictures? Portraits { get; }

    /// <summary> Keeps the user's own character in place while the intimate menu's lock is on. </summary>
    internal MoveLock MoveLock { get; }

    /// <summary> A good shot of the two: whoever draws it, and whatever switches it on and off. </summary>
    internal ShotCamera ShotCamera { get; }
    internal ShotControl Shots { get; }

    /// <summary> Record mode: OBS films what plays. Null where there is none, as in some of the checks. </summary>
    internal Recording.RecordService? Records { get; }

    private ShotSpeeds cameraSettings = ShotSpeeds.Usual;
    private long cameraSettingsAt = long.MinValue / 2;

    /// <summary> What the user set in the game for its camera, looked at once a second; group pose goes by it as well. </summary>
    private ShotSpeeds CameraSettings()
    {
        var now = Environment.TickCount64;
        if (now - cameraSettingsAt < 1000)
            return cameraSettings;

        cameraSettingsAt = now;
        return cameraSettings = new ShotSpeeds(Speed(Dalamud.Game.Config.UiControlOption.KeyboardSpeed), Set(Dalamud.Game.Config.UiControlOption.MouseTpsXReverse),
            Set(Dalamud.Game.Config.UiControlOption.MouseTpsYReverse), Speed(Dalamud.Game.Config.UiControlOption.PadSpeed), Set(Dalamud.Game.Config.UiControlOption.PadTpsXReverse),
            Set(Dalamud.Game.Config.UiControlOption.PadTpsYReverse));

        static float Speed(Dalamud.Game.Config.UiControlOption option) => GameConfig.TryGet(option, out float speed) ? speed : 0.5f;
        static bool Set(Dalamud.Game.Config.UiControlOption option) => GameConfig.TryGet(option, out bool on) && on;
    }

    private readonly WindowSystem windowSystem = new("Entwine");

    /// <summary> The intimate menu, the frame and record mode's rows: all that is still drawn while it films. </summary>
    private readonly WindowSystem roundSystem = new("Entwine round");

    /// <summary> The dialogue that plays: a system of its own, as it shows too while everything else is hidden. And the game's own letters for it. </summary>
    private readonly WindowSystem dialogSystem = new("Entwine dialogue");
    private readonly IFontHandle talkFont;

    /// <summary> The game's interface is hidden and Dalamud draws no plugin then: a dialogue that plays still shows, and nothing else of Entwine does. </summary>
    private bool onlyDialog;
    private readonly MainWindow mainWindow;
    private readonly SettingsWindow settingsWindow;
    private readonly GuideWindow guideWindow;
    private readonly ChangelogWindow changelogWindow;

    /// <summary> Entwine in the game's server info bar: on or off at a click. </summary>
    private readonly ServerBar serverBar;

    /// <summary> Every key the user chose, for everything but the held keys of petting and holding. </summary>
    internal Hotkeys Hotkeys { get; }

    /// <summary> Nothing of Entwine shows on screen: for pictures and videos. </summary>
    internal bool Hidden { get; private set; }

    private readonly Faults faults = new();

    private int updates;
    private readonly DrawWatch drawWatch = new();
    private readonly long loadedAt = Environment.TickCount64;

    /// <summary> "What's new" does not open by itself in the first moments after a load, in milliseconds: those frames have enough to do. </summary>
    private const long NewsNotBefore = 1000;

    public Plugin()
    {
        FileLog.Start(PluginInterface.GetPluginConfigDirectory());

        Warmup.Start();

        Configuration = LoadConfiguration();
        if (Configuration.Version == 0 && PluginInterface.ConfigFile is { Exists: true } unread)
        {
            // Fresh though there is a file: the first save writes over it, and every setup the user made is in it.
            try
            {
                unread.CopyTo(unread.FullName + ".unreadable", overwrite: true);
                FileLog.Write($"the settings that could not be read are kept as {unread.Name}.unreadable");
            }
            catch (Exception e)
            {
                FileLog.Write($"the settings that could not be read could not be kept either: {e.Message}");
            }
        }

        Configuration.Prepare();

        Theme.Snap(Configuration.Works);

        Tracker = new LinkTracker(Configuration);
        Portraits = new Portraits.BodyPictures(static () => PluginInterface.UiBuilder.DeviceHandle)
        {
            Folder = System.IO.Path.Combine(PluginInterface.GetPluginConfigDirectory(), "animations", "looks"),
            Keeps = name => name == Deformer?.LocalName || Configuration.Companions is { } own && own.Exists(one => one.Name == name),
        };
        Deformer = new Deformer(this);
        reshaped = PluginInterface.GetIpcSubscriber<ushort, Guid, object>("CustomizePlus.Profile.OnUpdate");
        reshaped.Subscribe(Deformer.OnReshaped);

        System.Threading.Tasks.Task.Run(Deformer.BuildEmotes);
        Pairing = new PairService(Configuration, Deformer, typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "0");
        Toasts = new ToastWindow { Settings = Configuration, Ring = PlayChatSound, Print = static text => Chat.Print(text) };
        Prompts = new PairPrompts(this);
        Toys = new Toys.ToyService(this);
        Sounds = new Sound.SoundService(this);
        Hearing = new Sound.ARound(Sounds);
        Vfx = new GameVfx();
        Companions = new Companions.CompanionService(this);
        var turns = new Entwine.Cum.StandInTurns();
        StandIns = new Entwine.Cum.CumStandIns(new Entwine.Cum.GameStandInWorld(waits: () => Configuration.Paused.Length > 0), Entwine.Cum.PenumbraTemp.Game,
            new Entwine.Cum.CumFiles(Entwine.Cum.CumFiles.DefaultFolder, path => Data.GetFile(path)?.Data), Deformer.Gate, FileLog.Write, turns: turns);
        Orbiters = new Companions.OrbiterGroup(this, turns);
        Cum = new Entwine.Cum.CumService(this, StandIns);
        Clothes = new Entwine.Clothes.ClothesService(this);
        Dialogs = new Entwine.Dialogs.DialogService(this);

        Pairing.CompanionsOut = Companions.SharedCode;
        Pairing.LooksOut = Companions.SharedLooks;
        Overlay = new Overlay(this);
        Picker = new BonePicker(this);
        Acts = new ActInput(this) { Typing = IsTyping };
        Deformer.SurfaceRay = Acts.Surface;
        Theme.PushIconFont = () => PluginInterface.UiBuilder.IconFontHandle.Push();
        mainWindow = new MainWindow(this) { IsOpen = Configuration.WindowOpen };
        settingsWindow = new SettingsWindow(this);
        windowSystem.AddWindow(mainWindow);
        windowSystem.AddWindow(settingsWindow);
        Wheel = new EmoteWheel(this);
        windowSystem.AddWindow(Wheel);

        Intimate = new IntimateService(this);
        Tools = new PartnerTools(this);

        Tools.LoopGame = new LoopClocks();
        Deformer.FaceGame = new FaceSlot(Deformer.BodyOf, Deformer.PoseKeptOf);

        AnimSpeed = new AnimSpeed(() => Configuration.Works && ((Configuration.AdultContent && Configuration.IntimateMode) || Tools is { SpeedAsked: true }));
        Intimate.Pace = AnimSpeed;
        // For the round, or for a shot of any animation.
        Shots = new ShotControl(this);
        MoveLock = new MoveLock(() => Configuration.Works && (Configuration.AdultContent && Configuration.IntimateMode || Shots.On));
        Intimate.StayPut = MoveLock;
        ShotCamera = new ShotCamera
        {
            Room = (from, way, wants) => Acts.Surface(from, way, wants + 0.2f) is { } wall ? MathF.Min(wants, System.Numerics.Vector3.Distance(from, wall.Point) - 0.2f) : wants,
            Steered = () => MoveLock.Steered,
            Speed = CameraSettings,
            Drifts = () => Configuration.ShotDrifts && Records is not { View.Camera: Recording.RecordView.Glides },
            Of = () => Deformer.ShotOf,
        };
        (Shots.Camera, Shots.Clear) = (ShotCamera, new ShotClear());

        Records = new Recording.RecordService(this);
        Intimate.View.Record = Records.View;
        roundSystem.AddWindow(new FrameWindow(Records));
        roundSystem.AddWindow(Intimate.Window);
        roundSystem.AddWindow(new RecordWindow(Records.View, () => Records.InSmall, () => Shots.On, on =>
        {
            if (Shots.Set(on, "record mode") is { Length: > 0 } words)
                Toasts?.Say(ShotControl.Name, words, ToastKind.Info, TimeSpan.FromSeconds(3));
        }));

        Animations = animations = new Anims.AnimService(this, System.IO.Path.Combine(PluginInterface.GetPluginConfigDirectory(), "animations")) { Actors = new BrioActors(this), SoundOut = Sounds, EffectOut = effectsOut = new GameEffects(Vfx) };

        var popCopies = System.IO.Path.Combine(PluginInterface.GetPluginConfigDirectory(), "pops");
        Anims.ModEffects.Clear(popCopies);
        Pops = new Entwine.Pops.PopService(this, new GameMoodles(), popCopies, () => animations.ModsFolder(), animations.OfGame, IsOfGame) { EffectOut = popsOut = new GameEffects(Vfx, "Entwine keys") };

        changelogWindow = new ChangelogWindow(this);
        windowSystem.AddWindow(changelogWindow);

        guideWindow = new GuideWindow(this, tab => mainWindow.Show(tab), page => settingsWindow.Show(page));
        windowSystem.AddWindow(guideWindow);
        windowSystem.AddWindow(Toasts);
        dialogSystem.AddWindow(new DialogWindow(this));
        talkFont = PluginInterface.UiBuilder.FontAtlas.NewGameFontHandle(new GameFontStyle(GameFontFamilyAndSize.Axis18));
        DialogDraw.Font = () => talkFont.Available ? talkFont.Push() : null;

        serverBar = new ServerBar(this);
        Hotkeys = new Hotkeys(this);

        RenderHook = new RenderHook();
        RenderHook.BeforeOriginal += OnBeforeOriginal;
        RenderHook.AfterPoseEdits += OnAfterPoseEdits;
        posingHook = new PosingHook();
        posingHook.Step += after => Deformer.AroundPhysics(after, posingHook.Tools);
        Framework.Update += OnFrameworkUpdate;

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Opens or closes Entwine.\n\n"
                          + "Commands:\n"
                          + $"    {CommandName} settings - Opens the settings\n"
                          + $"    {CommandName} guide - Opens the guide\n"
                          + $"    {CommandName} changelog - Shows what's new\n"
                          + $"    {CommandName} say <name> - Plays a dialogue of yours\n"
                          + $"    {CommandName} on|off|toggle - Turns Entwine on or off\n"
                          + $"    {CommandName} hide - Hides everything of Entwine, for pictures (again to show)\n"
                          + $"    {CommandName} touch - Lets you pet and hold without a key (again to stop)\n"
                          + $"    {CommandName} feet - Clicks use your hands, your feet, or whatever reaches, in turn\n"
                          + $"    {CommandName} feel gentle|natural|firm - How your hands pet and stroke\n"
                          + $"    {CommandName} stay - A hold stays when you let go (again to stop)\n"
                          + $"    {CommandName} lift - Takes every hand and foot that stays off\n"
                          + $"    {CommandName} keeps - A hand you moved to and fro on a penis strokes on by itself (18+)\n"
                          + $"    {CommandName} part <name> - Turns one of your parts on or off\n"
                          + $"    {CommandName} role give|receive|both|touch - What you do (18+)\n"
                          + $"    {CommandName} shot - A good shot of the animation you're in (again for the usual camera)\n"
                          + $"    {CommandName} record - Record mode, and once that is on: films with OBS, and stops\n"
                          + $"    {CommandName} wheel - Opens the companions' emote wheel\n"
                          + $"    {CommandName} sync [name] - Puts their animation in step with yours\n"
                          + $"    {CommandName} adjust [name] - Moves and turns them, you or both from where you are, or lets go\n"
                          + $"    {CommandName} adjust reset [name] - Back to where you both really are\n"
                          + $"    {CommandName} lineup [name] - Puts one of you exactly on the other's spot, or lets go\n"
                          + $"    {CommandName} toys stop - Stops every toy and turns the toy link off\n"
                          + $"    {CommandName} intimate - Opens the intimate menu, or starts on your own (18+)\n"
                          + $"    {CommandName} intimate off - Ends the round\n"
                          + $"    {CommandName} climax|faster|slower|again - As in the intimate menu\n"
                          + $"    {CommandName} cum - You cum now (18+, cum on)\n"
                          + $"    {CommandName} cum push - Pushes out the cum that fills you\n"
                          + $"    {CommandName} plug [vagina|anus] - Keeps in what fills you, or lets it run out\n"
                          + $"    {CommandName} dress - Puts your clothes back on, and your companions' (18+)\n"
                          + $"    {CommandName} clean - Cleans the cum off you, on your pairs' screens too\n"
                          + $"    {CommandName} clean all - Cleans all cum on your screen\n"
                          + "Without a name, sync, adjust and lineup act on the one you're with, else the nearest within 3 m.",
        });

        PluginInterface.UiBuilder.DisableGposeUiHide = true;
        PluginInterface.UiBuilder.Draw += Draw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;
        PluginInterface.UiBuilder.OpenConfigUi += OpenSettingsUi;

        FileLog.Write(RenderHook.Failure == null
            ? $"render hook at ffxiv_dx11.exe+{RenderHook.ModuleOffset:X}; main switch {(Configuration.Works ? "on" : "off")}; {Deformer.Scene.Count} character(s) remembered"
            : $"render hook NOT installed: {RenderHook.Failure}");

        if (RenderHook.Failure != null)
            Chat.PrintError($"[Entwine] Switched off: {RenderHook.Failure}");

        Ipc = new IpcProvider(PluginInterface, Deformer, Tools);
        Ipc.AnnounceReady();
    }

    /// <summary> A settings file that cannot be read must not keep the plugin from loading. </summary>
    private static Configuration LoadConfiguration()
    {
        try
        {
            return PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        }
        catch (Exception e)
        {
            Log.Error(e, "Entwine could not read its settings and starts with fresh ones.");
            FileLog.Write($"settings could not be read, starting fresh: {e.Message}");
            return new Configuration();
        }
    }

    public void Dispose()
    {
        Warmup.Stop();
        PluginInterface.UiBuilder.Draw -= Draw;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;
        PluginInterface.UiBuilder.OpenConfigUi -= OpenSettingsUi;
        CommandManager.RemoveHandler(CommandName);
        serverBar.Dispose();
        Theme.PushIconFont = null;

        try
        {
            reshaped.Unsubscribe(Deformer.OnReshaped);
        }
        catch (Exception e)
        {
            Log.Error(e, "Could not stop listening to Customize+ while unloading.");
        }

        try
        {
            Orbiters.Dispose();
            Bursts.Clear();
        }
        catch (Exception e)
        {
            Log.Error(e, "Could not take the floating friends away while unloading.");
        }

        Records?.Dispose();
        Toys.Dispose();
        Sounds.Dispose();

        animations.Dispose();
        Companions.Dispose();
        Vfx.Dispose();
        effectsOut?.Dispose();
        popsOut?.Dispose();
        Cum.Dispose();
        StandIns.Dispose();

        Ipc.Dispose();
        Prompts.Dispose();
        Pairing.Dispose();

        Framework.Update -= OnFrameworkUpdate;
        ShotCamera.Dispose();
        posingHook.Dispose();
        RenderHook.Dispose();

        try
        {
            if (Framework.IsInFrameworkUpdateThread)
                ReleaseEverything();
            else
                Framework.RunOnFrameworkThread(ReleaseEverything).Wait(2000);
        }
        catch (Exception e)
        {
            Log.Error(e, "Could not put the bones back while unloading.");
        }

        try
        {
            AnimSpeed.Dispose();
            MoveLock.Dispose();
        }
        catch (Exception e)
        {
            Log.Error(e, "Could not take a hook out while unloading.");
        }

        windowSystem.RemoveAllWindows();
        roundSystem.RemoveAllWindows();
        dialogSystem.RemoveAllWindows();
        DialogDraw.Font = null;
        DialogDraw.Forget();
        talkFont.Dispose();

        try
        {
            Configuration.Flush();
        }
        catch (Exception e)
        {
            Log.Error(e, "Entwine could not save its settings while unloading.");
            FileLog.Write($"settings could not be saved while unloading: {e.GetType().Name}: {e.Message}");
        }

        FileLog.Write("---- plugin unloaded ----");

        FileLog.Stop();
    }

    /// <summary> The game itself has such a file. Asked by workers, for paths strangers made up. </summary>
    private static bool IsOfGame(string path)
    {
        try
        {
            return Data.FileExists(path);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary> On the game's own thread: every bone goes back, intimate mode ends, the speeds of the two animations go back and the hook comes out. Last go the moodles. </summary>
    private void ReleaseEverything()
    {
        Shots.Clear?.Keep(false);
        Deformer.DropFaces();
        Deformer.ReleaseAll();
        Tools.Dispose();
        Intimate.Dispose();
        AnimSpeed.Dispose();
        MoveLock.Dispose();
        Portraits?.Dispose();
        Pops.TakeOff();
    }

    /// <summary> Every frame, before anything asks whether Entwine is on: in a duty and in a fight it waits, unless the user has it otherwise. </summary>
    internal void WatchBusy()
    {
        var busy = !Configuration.OffInDuty ? string.Empty : Condition[ConditionFlag.InCombat] ? "in combat"
            : Condition[ConditionFlag.BoundByDuty] || Condition[ConditionFlag.BoundByDuty56] || Condition[ConditionFlag.BoundByDuty95] ? "in a duty" : string.Empty;
        if (busy == Configuration.Paused)
            return;

        Configuration.Paused = busy;
        if (busy.Length > 0 && Deformer != null)
            Deformer.TestRunning = false;
        FileLog.Write(busy.Length > 0 ? $"paused: {busy}" : "goes on: no duty and no fight any more");
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        if (updates < int.MaxValue)
            updates++;

        WatchBusy();
        Tracker.OnFrameworkUpdate();
        posingHook.Tick(Deformer.Animates);
        Companions.Tick();
        StandIns.Tick(Cum.On, Entwine.Cum.CumStandIns.TestAllowed(Configuration.Works, Configuration.AdultContent));
        Orbiters.Tick();
        Sounds.Tick((float)framework.UpdateDelta.TotalSeconds);
        Hearing.Tick((float)framework.UpdateDelta.TotalSeconds, Intimate.State.Active);
        Dialogs.Tick((float)framework.UpdateDelta.TotalSeconds);
        try
        {
            if (drawWatch.Tick())
            {
                var stays = Acts.Hidden();
                FileLog.Write($"the game's interface is hidden: a hand held with the mouse {(stays ? "stays" : "lets go")}; hands that stay, keys, timers and sounds go on");
            }

            if (!drawWatch.Showing)
                Acts.TickHidden();

            Hotkeys.Tick();
            Intimate.Tick();

            var alone = Dialogs.Player.Playing != null && GameGui.GameUiHidden && !drawWatch.Showing;
            if (alone != onlyDialog)
                PluginInterface.UiBuilder.DisableUserUiHide = onlyDialog = alone;
        }
        catch (Exception e)
        {
            Failed("intimate", "Entwine intimate mode upkeep failed.", e);
        }

        try
        {
            Deformer.Maintain();
        }
        catch (Exception e)
        {
            Failed("scene", "Entwine scene upkeep failed.", e);
        }

        try
        {
            Clothes.Tick();
        }
        catch (Exception e)
        {
            Failed("clothes", "Entwine could not see to the clothes.", e);
        }

        try
        {
            Deformer.KissFaces();
        }
        catch (Exception e)
        {
            Failed("faces", "Entwine could not put on or take off the shut-eyes face of a kiss.", e);
        }

        try
        {
            Tools.Tick();
        }
        catch (Exception e)
        {
            Failed("sync", "Entwine could not look at the companions for Sync.", e);
        }

        try
        {
            animations.Tick();
            Portraits?.Tick();
        }
        catch (Exception e)
        {
            Failed("animations", "Entwine could not go on with an animation.", e);
            animations.Fail();
        }

        try
        {
            Pops.Tick((float)framework.UpdateDelta.TotalSeconds);
        }
        catch (Exception e)
        {
            Failed("pops", "Entwine could not go on with a moodle or an effect.", e);
        }

        try
        {
            Records?.Tick();
            Shots.Tick();
        }
        catch (Exception e)
        {
            Failed("shot", "Entwine could not go on with the shot.", e);
        }

        if (!Configuration.GuideShown && ClientState.IsLoggedIn && ObjectTable.LocalPlayer != null)
            guideWindow.Start();

        if (Environment.TickCount64 - loadedAt >= NewsNotBefore)
            changelogWindow.OpenWhenDue(guideWindow.IsOpen);

        try
        {
            Toys.Tick();
        }
        catch (Exception e)
        {
            Failed("toys", "Entwine toy link upkeep failed.", e);
            Toys.Link.StopAll();
        }

        try
        {
            if (updates > 1)
            {
                Pairing.Tick();
                Prompts.Tick();
            }
        }
        catch (Exception e)
        {
            Failed("pairing", "Entwine pairing upkeep failed.", e);
        }

        try
        {
            serverBar.Tick();
        }
        catch (Exception e)
        {
            Failed("bar", "Entwine could not update its entry in the server info bar.", e);
        }

        try
        {
            Configuration.SaveWhenDue();
        }
        catch (Exception e)
        {
            Failed("saving", "Entwine could not save its settings.", e);
        }
    }

    /// <summary> Something that runs every frame failed. </summary>
    private void Failed(string what, string message, Exception e)
    {
        if (!faults.Due(what, out var more))
            return;

        var words = Faults.Words(message, more);
        Log.Error(e, words);
        FileLog.Write($"ERROR: {words} {e}");
    }

    /// <summary> Runs in the render hook: first the bone changes, then the read the window and overlay show. </summary>
    private void OnAfterPoseEdits()
    {
        if (!Configuration.WriteEarly)
            Deformer.Run();

        ShotCamera?.Frame(Deformer.Shown, (float)Framework.UpdateDelta.TotalSeconds);
        Orbiters.Frame();
        Tracker.OnAfterPoseEdits();
    }

    /// <summary> The fallback write point, chosen in the diagnostics. </summary>
    private void OnBeforeOriginal()
    {
        if (Configuration.WriteEarly)
            Deformer.Run();
    }

    private void Draw()
    {
        if (onlyDialog)
        {
            dialogSystem.Draw();
            return;
        }

        drawWatch.Drawn();
        Theme.Tick(Configuration.Works, ImGui.GetIO().DeltaTime);
        try
        {
            if (!Hidden)
                Overlay.Draw(Records is { Filming: true });
        }
        catch (Exception e)
        {
            // Else nothing after it draws either: every window gone, and the log filled once a frame.
            Failed("overlay", "Entwine could not draw over the game.", e);
        }

        Hotkeys.Poll();
        Wheel.PollKey();

        // Nobody sees it while it films, so nothing is picked on it.
        if (Records is { Filming: true })
            Wheel.IsOpen = false;
        if (Records != null)
            Records.Screen = (ImGui.GetMainViewport().Pos, ImGui.GetMainViewport().Size);
        Intimate.Draw();
        if (!Hidden)
            roundSystem.Draw();
        if (!Hidden && Records is not { Filming: true })
            windowSystem.Draw();
        dialogSystem.Draw();
    }

    /// <summary> Plays one of the game's chat sounds, 1 to 16 as in &lt;se.1&gt;, as loud as the game has its system sounds. </summary>
    private static void PlayChatSound(int sound) => Framework.RunOnFrameworkThread(() =>
    {
        try
        {
            FFXIVClientStructs.FFXIV.Client.UI.UIGlobals.PlayChatSoundEffect((uint)sound);
        }
        catch (Exception e)
        {
            Log.Warning(e, "A notification's sound did not play.");
        }
    });

    /// <summary> True while the user types: in one of Entwine's own fields, or in the game's chat or any other text field of its. </summary>
    private static unsafe bool IsTyping()
    {
        if (ImGui.GetIO().WantTextInput)
            return true;

        var module = FFXIVClientStructs.FFXIV.Client.UI.RaptureAtkModule.Instance();
        return module != null && module->IsTextInputActive();
    }

    private void OnCommand(string command, string args)
    {
        var words = args.Trim().Split(' ', 2);
        var first = words[0].ToLowerInvariant();
        if (first is "sync" or "adjust" or "lineup")
        {
            Chat.Print($"[Entwine] {Tools.Command(args)}");
            return;
        }

        if (Entwine.Companions.CompanionCommand.Read(args, out var ask, out var typed))
        {
            Chat.Print($"[Entwine] {Companions.Command(ask, typed)}");
            return;
        }

        if (first == "speed")
        {
            var local = ObjectTable.LocalPlayer?.Name.TextValue ?? string.Empty;
            if (local.Length == 0)
            {
                Chat.Print("[Entwine] Animation speed: log in to a character first.");
            }
            else if (HandSpeed.Read(args.Trim()[5..], out var asked))
            {
                lock (Deformer.Gate)
                    Configuration.SetupFor(local).AnimSpeed = asked;
                Configuration.Save();
                Chat.Print($"[Entwine] Animation speed: {(HandSpeed.Set(asked) ? $"{asked * 100f:F0} %. Pairs with Entwine see it too." : "the game's own.")}");
            }
            else
            {
                Chat.Print("[Entwine] Animation speed: add per cent, as in /entwine speed 70. Or /entwine speed off.");
            }

            return;
        }

        if (first == "face")
        {
            SetFace(args.Trim()[4..]);
            return;
        }

        if (first == "part")
        {
            FlipPart(words.Length > 1 ? words[1].Trim() : string.Empty, inChat: true);
            return;
        }

        if (first == "feel")
        {
            SetFeel(words.Length > 1 ? words[1].Trim() : string.Empty);
            return;
        }

        if (first == "role")
        {
            SetRole(words.Length > 1 ? words[1].Trim() : string.Empty, inChat: true);
            return;
        }

        if (first == "record")
        {
            var films = Records is { Busy: true };
            Chat.Print($"[Entwine] {Recording.RecordService.Name}: {(Records?.Next("a command") is { Length: > 0 } why ? why : films ? "stops." : Records is { Busy: true } ? "begins. /entwine record again stops it." : Records is { On: true } ? "on. /entwine record again films." : "off.")}");
            return;
        }

        if (first == "shot")
        {
            var asked = words.Length > 1 ? words[1].Trim().ToLowerInvariant() : string.Empty;
            Chat.Print($"[Entwine] {asked switch { "" => FlipShot(), _ => $"Unknown: /entwine {args.Trim()}. Try /entwine shot." }}");
            return;
        }

        if (first is "cum" or "clean" && Configuration.AdultContent)
        {
            var rest = words.Length > 1 ? words[1].Trim().ToLowerInvariant() : string.Empty;
            var said = (first, rest) switch
            {
                ("cum", "") => Cum.Shoot(),
                ("cum", "push" or "push out") => Cum.PushOut(),
                ("clean", "") => Cum.Clean(all: false),
                ("clean", "all") => Cum.Clean(all: true),
                _ => $"Unknown: /entwine {args.Trim()}. Try /entwine cum, /entwine cum push, /entwine clean or /entwine clean all.",
            };
            Chat.Print($"[Entwine] {said}");
            return;
        }

        if (first == "say")
        {
            if (Dialogs.Command(words.Length > 1 ? words[1] : string.Empty) is { Length: > 0 } said)
                Chat.Print($"[Entwine] {said}");
            return;
        }

        if (first == "dress" && Configuration.AdultContent)
        {
            Chat.Print($"[Entwine] {Clothes.DressAgain(null)}");
            return;
        }

        if (first == "plug" && Configuration.AdultContent)
        {
            var rest = words.Length > 1 ? words[1].Trim().ToLowerInvariant() : string.Empty;
            Chat.Print($"[Entwine] {rest switch
            {
                "" => Cum.Plug(),
                "vagina" => Cum.Plug(0),
                "anus" => Cum.Plug(1),
                _ => $"Unknown: /entwine {args.Trim()}. Try /entwine plug, /entwine plug vagina or /entwine plug anus.",
            }}");
            return;
        }

        if (first is "climax" or "faster" or "slower" or "again" && words.Length == 1 && Configuration.AdultContent && Configuration.IntimateMode)
        {
            if (!Intimate.Status.Running)
            {
                Chat.Print("[Entwine] Intimate mode isn't going on right now.");
                return;
            }

            Intimate.Press(first switch
            {
                "climax" => Deform.IntimateButton.Climax,
                "faster" => Deform.IntimateButton.Faster,
                "slower" => Deform.IntimateButton.Slower,
                _ => Deform.IntimateButton.Again,
            });
            return;
        }

        switch (args.Trim().ToLowerInvariant())
        {
            case "off":
                SetEnabled(false);
                break;
            case "on":
                SetEnabled(true);
                break;
            case "toggle":
                SetEnabled(!Configuration.Enabled);
                break;
            case "hide":
            case "show" when Hidden:
                FlipHidden(inChat: true);
                break;
            case "show":
                Chat.Print("[Entwine] Nothing is hidden.");
                break;
            case "settings":
            case "config":
                OpenSettings();
                break;
            case "guide":
            case "help":
            case "tutorial":
                OpenGuide();
                break;
            case "changelog":
            case "whatsnew":
            case "news":
                OpenChangelog();
                break;
            case "touch":
                FlipTouch(inChat: true);
                break;
            case "feet":
            case "foot":
                FlipFeet(inChat: true);
                break;
            case "slap":
            case "pet":
                FlipSlap(inChat: true);
                break;
            case "stay":
                Configuration.HandsStay = !Configuration.HandsStay;
                Configuration.Save();
                Chat.Print(Configuration.HandsStay ? "[Entwine] Holds stay: your hand or foot stays where you let go." : "[Entwine] Holds stay is off: a hold lets go when you do.");
                break;
            case "keeps" or "keepsgoing" or "keeps going" when Configuration.AdultContent:
                Configuration.KeepsGoing = !Configuration.KeepsGoing;
                Configuration.Save();
                Chat.Print(Configuration.KeepsGoing ? "[Entwine] Keeps going: a hand you moved to and fro strokes on while the mouse is still." : "[Entwine] Keeps going is off: a held hand stays where the mouse is.");
                break;
            case "lift":
                LiftHands();
                break;
            case "world" when Configuration.DeveloperTools:
                Acts.WorldTrial = !Acts.WorldTrial;
                Chat.Print(Acts.WorldTrial ? "[Entwine] World trial on: a print shows where the pointer meets the world. /entwine world again to stop." : "[Entwine] World trial off.");
                break;
            case "wheel":
                if (!Wheel.Flip())
                    Chat.Print($"[Entwine] {EmoteWheel.NobodyOut}");
                break;
            case "toys stop":
            case "stop toys":
                Toys.StopEverything();
                Chat.Print("[Entwine] Toys stopped. The toy link is off.");
                break;

            case "intimate" when Configuration.AdultContent && Configuration.IntimateMode:
                switch (Intimate.OpenMenu())
                {
                    case IntimateService.MenuAsked.Started:
                        Chat.Print("[Entwine] Solo is on. Its menu is open.");
                        break;
                    case IntimateService.MenuAsked.NotNow:
                        Chat.Print($"[Entwine] {Intimate.NotNowWords}");
                        break;
                    case IntimateService.MenuAsked.NotOn:
                        Chat.Print($"[Entwine] {Configuration.OffWords}");
                        break;
                }

                break;
            case "intimate off" when Configuration.AdultContent && Configuration.IntimateMode:
                Chat.Print(Intimate.EndRound(says: false) ? "[Entwine] Left intimate mode." : "[Entwine] Intimate mode isn't going on right now.");
                break;

            case "intimate" or "intimate off" or "climax" or "faster" or "slower" or "again" when Configuration.AdultContent:
                Chat.Print("[Entwine] Intimate mode is off. Switch it on, on the Intimate tab.");
                break;
            default:
                ToggleMainUi();
                break;
        }
    }

    internal void SetEnabled(bool enabled, bool announce = true)
    {
        Configuration.Enabled = enabled;
        if (!enabled)
        {
            Deformer.TestRunning = false;

            Acts.KeepOn = false;
            Companions.AskDismissAll("Entwine is switched off");
            Orbiters.Dismiss();
        }

        Configuration.Save();
        FileLog.Write($"main switch {(enabled ? "on" : "off")}");
        if (announce)
            Chat.Print($"[Entwine] Switched {(enabled ? "on" : "off")}.{(enabled && Configuration.Paused.Length > 0 ? $" It waits while you're {Configuration.Paused}." : string.Empty)}");
    }

    internal void ToggleMainUi() => mainWindow.Toggle();

    /// <summary> Hides all of Entwine on screen, or shows it again: from /entwine hide and its key. </summary>
    internal void FlipHidden(bool inChat)
    {
        Hidden = !Hidden;
        if (Hidden)
        {
            Acts.KeepOn = false;
            Acts.Stop();

            // The button that frees the character is out of sight now, so it is free.
            if (Intimate?.View is { Stay: true } view)
            {
                view.Stay = false;
                view.SetStay?.Invoke(false);
            }
        }

        FileLog.Write(Hidden ? "hidden: nothing of Entwine shows" : "shown again");
        if (inChat)
            Chat.Print(Hidden ? "[Entwine] Hidden. /entwine hide again, or its key, to show it." : "[Entwine] Showing again.");
    }

    /// <summary> Switches one of the user's own ready-made parts on or off, by its id (from a key) or its name as the parts list shows it (from chat, any case). </summary>
    internal void FlipPart(string which, bool inChat)
    {
        string title, words;
        var template = PartTemplates.Find(which);
        if (template == null)
        {
            foreach (var candidate in Windows.Hotkeys.Parts(Configuration.AdultContent))
            {
                if (string.Equals(candidate.Label, which, StringComparison.OrdinalIgnoreCase) || string.Equals(Windows.Hotkeys.PartLabel(candidate), which, StringComparison.OrdinalIgnoreCase))
                    template = candidate;
            }
        }

        var local = ObjectTable.LocalPlayer?.Name.TextValue ?? string.Empty;
        if (template == null || template.Kind == PartKind.Spot || (template.Adult && !Configuration.AdultContent))
        {
            (title, words) = ("Parts", which.Length == 0 ? "Add a part's name, as in /entwine part left hand." : $"No part called \"{which}\".");
        }
        else if (local.Length == 0)
        {
            (title, words) = ("Parts", "Log in to a character first.");
        }
        else
        {
            bool on;
            PlayRole was, now;
            lock (Deformer.Gate)
            {
                var setup = Configuration.SetupFor(local);
                on = !PartTemplates.IsOn(setup, template.Id);
                was = setup.Role;
                PartTemplates.Switch(setup, template.Id, on);
                now = setup.Role;
            }

            Configuration.Save();
            FileLog.Write($"part {template.Label} {(on ? "on" : "off")} by key or command{(now != was ? $", what I do widened to {PlayRoles.Name(now)}" : string.Empty)}");

            // Switching on a part the role left out widens the role: said, so it is no surprise.
            (title, words) = (Windows.Hotkeys.PartLabel(template), !on ? "Off." : now != was ? $"On. What I do is {PlayRoles.Name(now)} now." : "On.");
        }

        if (inChat)
            Chat.Print($"[Entwine] {title}: {words}");
        else
            Toasts.Say(title, words, ToastKind.Info, TimeSpan.FromSeconds(2));
    }

    /// <summary> What the user's character does, from /entwine role and its keys: touch, give, receive or both. Sent to pairs at once, as a pick on Body is. </summary>
    internal void SetRole(string which, bool inChat)
    {
        PlayRole? role = which.Trim().ToLowerInvariant() switch
        {
            "touch" or "just touch" => PlayRole.Touch,
            "give" or "giver" or "gives" => PlayRole.Give,
            "receive" or "receiver" or "receives" => PlayRole.Receive,
            "both" => PlayRole.Both,
            _ => null,
        };

        var local = ObjectTable.LocalPlayer?.Name.TextValue ?? string.Empty;
        string words;
        if (!Configuration.AdultContent)
        {
            words = "switch adult content on first, in Settings, General.";
        }
        else if (role is not { } picked)
        {
            words = "add touch, give, receive or both, as in /entwine role give.";
        }
        else if (local.Length == 0)
        {
            words = "log in to a character first.";
        }
        else
        {
            lock (Deformer.Gate)
                PlayRoles.Pick(Configuration.SetupFor(local), picked, mainWindow.BodyFor(local));
            Configuration.Save();
            Deformer.Refresh();
            FileLog.Write($"what I do: {PlayRoles.Name(picked)} by key or command");
            words = $"{PlayRoles.Name(picked)}. Your pairs get it now.";
        }

        if (inChat)
            Chat.Print($"[Entwine] What I do: {words}");
        else
            Toasts.Say("What I do", char.ToUpperInvariant(words[0]) + words[1..], ToastKind.Info, TimeSpan.FromSeconds(3));
    }

    /// <summary> The face the user's character keeps on, from /entwine face. </summary>
    internal void SetFace(string typed)
    {
        var local = ObjectTable.LocalPlayer?.Name.TextValue ?? string.Empty;
        string words;
        if (local.Length == 0)
        {
            words = "Log in to a character first.";
        }
        else if (!Expressions.Ask(typed, Configuration.AdultContent, out var id, out var strength, out var problem))
        {
            words = problem;
        }
        else
        {
            lock (Deformer.Gate)
            {
                var setup = Configuration.SetupFor(local);
                setup.HeldFace = id ?? setup.HeldFace;
                if (id is { Length: > 0 })
                    setup.Faces = true;
                setup.HeldFaceStrength = strength ?? setup.HeldFaceStrength;
                words = Expressions.Find(setup.HeldFace) is { } face ? $"{face.Label} at {setup.HeldFaceStrength * 100f:F0} %." : "Off.";
            }

            Configuration.Save();
            FileLog.Write($"face by command: {words}");
        }

        Chat.Print($"[Entwine] Face: {words}");
    }

    /// <summary> Petting and holding without a key, on or off: from /entwine touch, its key and the server info bar. </summary>
    internal void FlipTouch(bool inChat)
    {
        var why = Acts.FlipKeepOn();
        var (title, words) = why != null ? ("Touch", why)
            : Acts.KeepOn ? ("Touch on", "Click on someone to pet them, keep the button down to hold. Again to give the mouse back.")
            : ("Touch off", "The mouse is the game's again.");
        if (inChat)
            Chat.Print($"[Entwine] {title}: {words}");
        else
            Toasts.Say(title, words, ToastKind.Info, TimeSpan.FromSeconds(why != null ? 5 : 3));
    }

    /// <summary> What a click pets and holds with, in turn hands, feet and Auto: from /entwine feet, its key and the middle button. </summary>
    internal void FlipFeet(bool inChat, string by = "key or command")
    {
        Acts.Stop();
        Configuration.TouchWith = (Math.Clamp(Configuration.TouchWith, 0, 2) + 1) % 3;
        Configuration.Save();
        var (title, words) = Configuration.TouchWith switch
        {
            Configuration.TouchFeet => ("Feet", "Clicks use your feet now. Left button: left foot. Right button: right foot."),
            Configuration.TouchAuto => ("Auto", "Clicks use your hands. Your feet for the ground and low steps, or where no hand gets there."),
            _ => ("Hands", "Clicks use your hands again."),
        };
        FileLog.Write($"clicks use {LimbWord(Configuration.TouchWith)} by {by}");
        if (inChat)
            Chat.Print($"[Entwine] {title}: {words}");
        else
            Toasts.Say(title, words, ToastKind.Info, TimeSpan.FromSeconds(3));
    }

    /// <summary> What a quick click does, in turn by the place, a pet and a slap: from /entwine slap and its key. </summary>
    internal void FlipSlap(bool inChat)
    {
        var (title, words) = ("Pet", "A click pets. Slapping needs adult content on.");
        if (Configuration.AdultContent)
        {
            Configuration.ClickDoes = (Deform.ClickDoes)(((int)Configuration.ClickDoes + 1) % 3);
            Configuration.Save();
            var now = PartsEditor.ClickChoices[(int)Configuration.ClickDoes];
            (title, words) = (now.Name, now.Words);
            FileLog.Write($"a click does: {title.ToLowerInvariant()}, by key or command");
        }

        if (inChat)
            Chat.Print($"[Entwine] {title}: {words}");
        else
            Toasts.Say(title, words, ToastKind.Info, TimeSpan.FromSeconds(3));
    }

    /// <summary> The good shot on or off, from /entwine shot: what came of it. </summary>
    private string FlipShot()
    {
        var on = !Shots.On;
        return Shots.Set(on, "a command") is { Length: > 0 } why ? $"{ShotControl.Name}: {why}" : $"{ShotControl.Name}: {(on ? "on. /entwine shot again for the usual camera." : "off.")}";
    }

    /// <summary> Takes every hand and foot of the user's own character that stays off, from /entwine lift. </summary>
    private void LiftHands()
    {
        var lifted = Acts.LiftAll();
        lock (Deformer.Gate)
        {
            foreach (var hand in Deformer.LocalName.Length > 0 ? Configuration.SetupFor(Deformer.LocalName).Hands ?? [] : [])
            {
                lifted += hand.PinTo.Length > 0 ? 1 : 0;
                (hand.PinTo, hand.PinSpot, hand.PinAdult, hand.PinAcross, hand.PinAlong) = (string.Empty, string.Empty, false, 0f, 0f);
            }
        }

        if (lifted > 0)
            Configuration.Save();
        Chat.Print(lifted > 0 ? "[Entwine] Every hold lifted." : "[Entwine] No hand or foot is staying.");
    }

    /// <summary> How your hands pet and stroke, from /entwine feel: gentle, natural or firm; with no word it says which it is. </summary>
    private void SetFeel(string word)
    {
        if (word.Length > 0)
        {
            if (!Enum.TryParse<Deform.TouchFeel>(word, ignoreCase: true, out var feel) || !Enum.IsDefined(feel) || int.TryParse(word, out _))
            {
                Chat.Print("[Entwine] Feel: pick gentle, natural or firm.");
                return;
            }

            Configuration.TouchFeel = feel;
            Configuration.Save();
        }

        Chat.Print($"[Entwine] Feel: {Configuration.TouchFeel.ToString().ToLowerInvariant()}.");
    }

    /// <summary> The choice of <see cref="Configuration.TouchWith"/> in a word, for the log. </summary>
    internal static string LimbWord(int with) => with switch { Configuration.TouchFeet => "feet", Configuration.TouchAuto => "hands or feet, what reaches", _ => "hands" };

    /// <summary> Opens the guide at its first step. </summary>
    internal void OpenGuide() => guideWindow?.Start();

    /// <summary> Opens "What's new": what each version of Entwine brought. </summary>
    internal void OpenChangelog() => changelogWindow?.Show();

    private void OpenSettingsUi() => OpenSettings();

    /// <summary> The other character Body and Touch show, in whichever window they are; empty for the user's own. </summary>
    internal string EditingWho
    {
        get => editingWho ?? string.Empty;
        set => editingWho = value;
    }

    private string? editingWho;

    /// <summary> Whether an item is a tab of the main window now; if not, it is a page of the settings. </summary>
    private bool IsTab(MainItem item) => MainMenu.IsTab(Configuration.MainOrder, Configuration.MainShown, Configuration.AdultContent, item);

    /// <summary> Opens the settings: as they were left, or on a page. A page the user made a tab of the main window opens there instead. </summary>
    internal void OpenSettings(SettingsWindow.Page? page = null)
    {
        if (page is { } asked && SettingsWindow.ItemOf(asked) is { } item && IsTab(item) && mainWindow != null)
            ShowInMain(item);
        else
            settingsWindow?.Show(page);
    }

    /// <summary> Opens the page about the user and one pair, on Pairs wherever that is: as a tab of the main window or a page of the settings. </summary>
    internal void OpenPair(string mine, string identity)
    {
        if (IsTab(MainItem.Pairs) && mainWindow != null)
        {
            mainWindow.ShowPerson(mine, identity);
            mainWindow.BringToFront();
            return;
        }

        settingsWindow?.Show(SettingsWindow.Page.Pairs);
        settingsWindow?.ShowPerson(mine, identity);
    }

    /// <summary> Opens Body on another character's parts: this one, or the first there is. False when there is no window to open it in. </summary>
    internal bool OpenCharacter(string? name)
    {
        if (IsTab(MainItem.Body) || settingsWindow == null)
            mainWindow?.ShowCharacter(name);
        else
            settingsWindow.ShowCharacter(name);
        return mainWindow != null;
    }

    /// <summary> Brings a tab to the front where it lives: in the main window's row, or as a page of the settings when the user took it out of the row. </summary>
    internal bool OpenMain(MainWindow.Tab tab)
    {
        var item = (MainItem)tab;
        if (IsTab(item) || settingsWindow == null)
            ShowInMain(item);
        else
            settingsWindow.ShowTab(item);
        return mainWindow != null;
    }

    /// <summary> Brings a tab of the main window to the front, for the settings' search; false when there is no main window. </summary>
    internal bool ShowInMain(MainItem item)
    {
        if (mainWindow == null)
            return false;

        mainWindow.Show((MainWindow.Tab)item);
        mainWindow.BringToFront();
        return true;
    }

    /// <summary> Goes to something the main window's search found, in the window it lives in, and marks it there. </summary>
    internal void GoToSetting(SearchEntry entry)
    {
        if (Search.ItemOf(entry.Place) == null)
            settingsWindow?.Show(SettingsWindow.Page.About);
        settingsWindow?.GoTo(entry);
    }

    /// <summary> Opens Companions on one of them, where that tab lives. </summary>
    internal bool OpenCompanion(Entwine.Companions.CompanionConfig? companion)
    {
        if (mainWindow == null)
            return false;

        if (IsTab(MainItem.Companions) || settingsWindow == null)
        {
            ShowInMain(MainItem.Companions);
            mainWindow.ShowCompanion(companion);
        }
        else
        {
            settingsWindow.ShowCompanion(companion);
        }

        return true;
    }

    /// <summary> Opens Settings, Help and fixes on the backup of one character's setup. </summary>
    internal void OpenSetupTools(string name)
    {
        if (IsTab(MainItem.Tools) && mainWindow != null)
        {
            mainWindow.ShowSetupTools(name);
            mainWindow.BringToFront();
        }
        else
        {
            settingsWindow?.ShowSetupTools(name);
        }
    }
}
