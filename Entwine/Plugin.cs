using System;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Command;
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

    private const string CommandName = "/entwine";

    internal Configuration Configuration { get; }
    internal LinkTracker Tracker { get; }
    internal Deformer Deformer { get; }
    internal RenderHook RenderHook { get; }
    internal Overlay Overlay { get; }
    internal BonePicker Picker { get; }

    /// <summary> Putting the user's hands on others by dragging them there. </summary>
    internal HandPlacer Placer { get; }

    /// <summary> Holding and petting with the mouse, while its key is held. </summary>
    internal ActInput Acts { get; }
    internal IpcProvider Ipc { get; }

    /// <summary> Entwine's own pairing. Does nothing, and connects to nothing, until the user switches it on. </summary>
    internal PairService Pairing { get; }

    /// <summary> Pairing in the game itself: the menu entry on players, and the notifications for requests. </summary>
    internal PairPrompts Prompts { get; }

    /// <summary> Entwine's own toasts, drawn as Lightless draws its notifications. </summary>
    internal ToastWindow Toasts { get; }

    /// <summary> The user's companions: characters made on this computer that are summoned beside them and follow them. </summary>
    internal Companions.CompanionService Companions { get; }

    /// <summary> The toy link to Intiface Central. Connects to nothing until the user switches it on. </summary>
    internal Toys.ToyService Toys { get; }

    /// <summary> Intimate mode's sounds, played by the plugin itself (see Sound.SoundService). </summary>
    internal Sound.SoundService Sounds { get; }

    /// <summary> The companions' emote wheel at the mouse: /entwine wheel, or its key. </summary>
    internal EmoteWheel Wheel { get; }

    /// <summary> Intimate mode: its state, its menu and its look. Does nothing without adult content and its own switch. </summary>
    internal IntimateService Intimate { get; }

    /// <summary> Sync and Line up with one partner, with or without intimate mode: the Touch card, the menu's bottom row, /entwine sync and /entwine lineup. </summary>
    internal PartnerTools Tools { get; }

    /// <summary>
    /// Sets the speed the two characters of intimate mode play their looping animations at, on this computer only.
    /// When its place in the game is not found it stays out of the game and the pace moves Entwine's own motion only.
    /// </summary>
    internal AnimSpeed AnimSpeed { get; }

    private readonly WindowSystem windowSystem = new("Entwine");
    private readonly MainWindow mainWindow;
    private readonly SettingsWindow settingsWindow;
    private readonly GuideWindow guideWindow;
    private readonly ChangelogWindow changelogWindow;

    /// <summary> Entwine in the game's server info bar: on or off at a click. </summary>
    private readonly ServerBar serverBar;

    /// <summary> Every key the user chose, for everything but the held keys of petting and holding. </summary>
    internal Hotkeys Hotkeys { get; }

    /// <summary> Nothing of Entwine shows on screen: for pictures and videos. The bodies still move, keys still work. </summary>
    internal bool Hidden { get; private set; }

    // Failures of the upkeep that runs every frame: said once, then at most once a minute (see Faults).
    private readonly Faults faults = new();

    // How many framework updates this plugin has seen, and when it was loaded.
    private int updates;
    private readonly long loadedAt = Environment.TickCount64;

    /// <summary> "What's new" does not open by itself in the first moments after a load, in milliseconds: those frames have enough to do. </summary>
    private const long NewsNotBefore = 1000;

    public Plugin()
    {
        FileLog.Start(PluginInterface.GetPluginConfigDirectory());

        // What the first frames would otherwise stop the game for is done beside it, starting now, before the rest of
        // the loading (see Warmup).
        Warmup.Start();

        Configuration = LoadConfiguration();
        Configuration.Prepare();

        // Gray from the start while the main switch is off; the colour only eases when it is flipped.
        Theme.Snap(Configuration.Enabled);

        Tracker = new LinkTracker(Configuration);
        Deformer = new Deformer(this);

        // Which animations are emotes: read beside the game as well, so the first upkeep finds it done or under way.
        System.Threading.Tasks.Task.Run(Deformer.BuildEmotes);
        Pairing = new PairService(Configuration, Deformer, typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "0");
        Toasts = new ToastWindow();
        Prompts = new PairPrompts(this);
        Toys = new Toys.ToyService(this);
        Sounds = new Sound.SoundService(this);
        Companions = new Companions.CompanionService(this);

        // What the user's companions tell their pairs goes out through pairing; the pairs' come back through it.
        Pairing.CompanionsOut = Companions.SharedCode;
        Pairing.LooksOut = Companions.SharedLooks;
        Overlay = new Overlay(this);
        Picker = new BonePicker(this);
        Placer = new HandPlacer(this);
        Acts = new ActInput(this) { Typing = IsTyping };
        Theme.PushIconFont = () => PluginInterface.UiBuilder.IconFontHandle.Push();
        mainWindow = new MainWindow(this) { IsOpen = Configuration.WindowOpen };
        settingsWindow = new SettingsWindow(this);
        windowSystem.AddWindow(mainWindow);
        windowSystem.AddWindow(settingsWindow);
        Wheel = new EmoteWheel(this);
        windowSystem.AddWindow(Wheel);

        // Intimate mode: the deformer steps it, this owns it, and its menu is a window like the others.
        Intimate = new IntimateService(this);
        windowSystem.AddWindow(Intimate.Window);
        Tools = new PartnerTools(this);

        // Sync reads where a body is in its loop and sets the partner's: plain reads and one float, no hook. It
        // switches itself off for good when the game is not laid out as it expects.
        Tools.LoopGame = new LoopClocks();

        // Its pace sets the speed of the two characters' looping animations. Behind the same switches as the mode:
        // with Entwine, adult content or the mode's switch off nothing is written, and what was goes back at once.
        // Nothing of it goes into the game here: its hook is made the first time the mode sets a speed, and is in
        // the game only while it does.
        AnimSpeed = new AnimSpeed(() => Configuration.Enabled && Configuration.AdultContent && Configuration.IntimateMode);
        Intimate.Pace = AnimSpeed;

        // What's new: shows itself once after an update, see OnFrameworkUpdate.
        changelogWindow = new ChangelogWindow(this);
        windowSystem.AddWindow(changelogWindow);

        // Last, so it draws after the windows it points into and finds where things are this very frame.
        guideWindow = new GuideWindow(this, tab => mainWindow.Show(tab), page => settingsWindow.Show(page));
        windowSystem.AddWindow(guideWindow);
        windowSystem.AddWindow(Toasts);

        serverBar = new ServerBar(this);
        Hotkeys = new Hotkeys(this);

        // The hook finds its place in the game by signature. When that fails it stays out of the game entirely
        // and the plugin only shows why.
        RenderHook = new RenderHook();
        RenderHook.BeforeOriginal += OnBeforeOriginal;
        RenderHook.AfterPoseEdits += OnAfterPoseEdits;
        Framework.Update += OnFrameworkUpdate;

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Opens or closes Entwine.\n\n"
                          + "Commands:\n"
                          + $"    {CommandName} settings - Opens the settings\n"
                          + $"    {CommandName} guide - Opens the guide\n"
                          + $"    {CommandName} changelog - Shows what's new\n"
                          + $"    {CommandName} on|off|toggle - Turns Entwine on or off\n"
                          + $"    {CommandName} hide - Hides everything of Entwine, for pictures (again to show)\n"
                          + $"    {CommandName} touch - Lets you pet and hold without a key (again to stop)\n"
                          + $"    {CommandName} part <name> - Turns one of your parts on or off\n"
                          + $"    {CommandName} wheel - Opens the companions' emote wheel\n"
                          + $"    {CommandName} sync [name] - Puts their animation in step with yours\n"
                          + $"    {CommandName} lineup [name] - Draws them onto your spot, or lets go\n"
                          + $"    {CommandName} lineup reset [name] - Clears the line-up nudges\n"
                          + $"    {CommandName} toys stop - Stops every toy and turns the toy link off\n"
                          + $"    {CommandName} intimate - Opens the intimate menu (18+)\n"
                          + $"    {CommandName} intimate off - Leaves intimate mode\n"
                          + $"    {CommandName} climax|faster|slower|again - As in the intimate menu\n"
                          + "Without a name, sync and lineup act on the one you're with, else the nearest within 3 m.",
        });

        // The windows and the overlay are meant for GPose, where plugin windows are hidden by default.
        PluginInterface.UiBuilder.DisableGposeUiHide = true;
        PluginInterface.UiBuilder.Draw += Draw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;
        PluginInterface.UiBuilder.OpenConfigUi += OpenSettingsUi;

        FileLog.Write(RenderHook.Failure == null
            ? $"render hook at ffxiv_dx11.exe+{RenderHook.ModuleOffset:X}; main switch {(Configuration.Enabled ? "on" : "off")}; {Deformer.Scene.Count} character(s) remembered"
            : $"render hook NOT installed: {RenderHook.Failure}");

        if (RenderHook.Failure != null)
            Chat.PrintError($"[Entwine] Switched off: {RenderHook.Failure}");

        // Last, so that a plugin answering "ready" finds everything in place.
        Ipc = new IpcProvider(PluginInterface, Deformer);
        Ipc.AnnounceReady();
    }

    /// <summary> A settings file that cannot be read must not keep the plugin from loading. </summary>
    private static Configuration LoadConfiguration()
    {
        try
        {
            TakeOverSettingsFromWorkingName();
            return PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        }
        catch (Exception e)
        {
            Log.Error(e, "Entwine could not read its settings and starts with fresh ones.");
            FileLog.Write($"settings could not be read, starting fresh: {e.Message}");
            return new Configuration();
        }
    }

    /// <summary>
    /// Before it had its name this plugin was called Dovetail. Settings saved under that name are taken over the
    /// first time, so nobody who used it then has to set their characters up again.
    /// </summary>
    private static void TakeOverSettingsFromWorkingName()
    {
        var file = PluginInterface.ConfigFile;
        if (file.Exists || file.DirectoryName == null)
            return;

        var old = System.IO.Path.Combine(file.DirectoryName, "Dovetail.json");
        if (!System.IO.File.Exists(old))
            return;

        // The file names its types by the old name; nothing else in it contains that word.
        System.IO.File.WriteAllText(file.FullName, System.IO.File.ReadAllText(old).Replace("Dovetail", "Entwine"));
        FileLog.Write("settings taken over from the working name Dovetail");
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

        // The toys before anything else: a toy left running is the one thing that must not happen.
        Toys.Dispose();
        Sounds.Dispose();

        // The summoned characters go while the game is still as the plugin knows it.
        Companions.Dispose();

        // First, so that no other plugin calls into a plugin that is half gone.
        Ipc.Dispose();
        Prompts.Dispose();
        Pairing.Dispose();

        Framework.Update -= OnFrameworkUpdate;
        RenderHook.Dispose();

        // After the hook is gone nothing writes any more; put back whatever is still in place.
        // Poses belong to the game's main thread, so that is where this has to happen. Intimate mode ends with it,
        // and whatever it changed of an animation's speed goes back.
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

        // Once more in case the game's own thread has not got to it yet: off that thread it only takes the hook out
        // of the game and writes nothing; the speeds still go back when that thread does get to it. Doing it twice is
        // safe. Before the log stops, so its last line is kept.
        try
        {
            AnimSpeed.Dispose();
        }
        catch (Exception e)
        {
            Log.Error(e, "Could not take the animation speed hook out while unloading.");
        }

        windowSystem.RemoveAllWindows();

        // Settings changed in the last moments, or small ones that wait for a save (the main window open or shut).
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

        // The log writes on a background task; the last lines reach the disk before the plugin goes away.
        FileLog.Stop();
    }

    /// <summary> On the game's own thread: every bone goes back, intimate mode ends, and then the speeds of the two animations go back and the hook comes out. </summary>
    private void ReleaseEverything()
    {
        Deformer.ReleaseAll();
        Tools.Dispose();
        Intimate.Dispose();
        AnimSpeed.Dispose();
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        if (updates < int.MaxValue)
            updates++;

        Tracker.OnFrameworkUpdate(framework);
        Companions.Tick();
        Sounds.Tick((float)framework.UpdateDelta.TotalSeconds);
        try
        {
            Deformer.Maintain();
        }
        catch (Exception e)
        {
            Failed("scene", "Entwine scene upkeep failed.", e);
        }

        // Which companions stand in the user for an emote: their loop then follows the user's by itself.
        try
        {
            Tools.Tick();
        }
        catch (Exception e)
        {
            Failed("sync", "Entwine could not look at the companions for Sync.", e);
        }

        // The first time a character is logged in with Entwine, the guide shows itself once.
        if (!Configuration.GuideShown && ClientState.IsLoggedIn && ObjectTable.LocalPlayer != null)
            guideWindow.Start();

        // After an update, what is new shows itself once: never over the guide, and not in the middle of something.
        // Not in the first second after a load either, when the first frames have the scene and pairing to set up.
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
            // Pairing starts a frame after the scene's first upkeep, so the two do not land in the same frame.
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

        // Settings changed in a window are written here, once they have stood still for a moment.
        try
        {
            Configuration.SaveWhenDue();
        }
        catch (Exception e)
        {
            Failed("saving", "Entwine could not save its settings.", e);
        }
    }

    /// <summary>
    /// Something that runs every frame failed. It is said in both logs the first time, and after that once a minute
    /// at most, with how often it came in between: a fault that stays must not write a log entry every frame.
    /// </summary>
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
        Theme.Tick(Configuration.Enabled, ImGui.GetIO().DeltaTime);
        if (!Hidden)
            Overlay.Draw();
        Hotkeys.Poll();
        Wheel.PollKey();
        Intimate.Draw();
        if (!Hidden)
            windowSystem.Draw();
    }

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
        // Sync and Line up keep the name typed after them as it was typed; so does a part's name.
        var words = args.Trim().Split(' ', 2);
        var first = words[0].ToLowerInvariant();
        if (first is "sync" or "lineup")
        {
            Chat.Print($"[Entwine] {Tools.Command(args)}");
            return;
        }

        if (first == "part")
        {
            FlipPart(words.Length > 1 ? words[1].Trim() : string.Empty, inChat: true);
            return;
        }

        // The intimate menu's buttons, for macros: as pressed in the menu. Without adult content and its switch they
        // mean nothing, as any other word.
        if (first is "climax" or "faster" or "slower" or "again" && words.Length == 1 && Configuration.AdultContent && Configuration.IntimateMode)
        {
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
            case "show":
                FlipHidden(inChat: true);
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
            case "wheel":
                if (!Wheel.Flip())
                    Chat.Print("[Entwine] No companion is out.");
                break;
            case "toys stop":
            case "stop toys":
                Toys.StopEverything();
                Chat.Print("[Entwine] Toys stopped. The toy link is off.");
                break;

            // Intimate mode's menu, and the way out of it. Without adult content these words mean nothing; with its
            // switch off they say where to switch it on.
            case "intimate" when Configuration.AdultContent && Configuration.IntimateMode:
                switch (Intimate.OpenMenu())
                {
                    case IntimateService.MenuAsked.Returns:
                        Chat.Print("[Entwine] Intimate mode will start again by itself.");
                        break;
                    case IntimateService.MenuAsked.NotOn:
                        Chat.Print("[Entwine] Intimate mode is on and waiting: it starts by itself once a penis goes in. Its menu opens then.");
                        break;
                }

                break;
            case "intimate off" when Configuration.AdultContent && Configuration.IntimateMode:
                Chat.Print(Intimate.Leave() ? "[Entwine] Left intimate mode." : "[Entwine] Intimate mode isn't going on right now.");
                break;

            case "intimate" or "intimate off" when Configuration.AdultContent:
                Chat.Print("[Entwine] Intimate mode is off. Switch it on in the Touch tab.");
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

            // Switched on again, the mouse is the game's until touch without a key is asked for again.
            Acts.KeepOn = false;
        }

        Configuration.Save();
        FileLog.Write($"main switch {(enabled ? "on" : "off")}");
        if (announce)
            Chat.Print($"[Entwine] Switched {(enabled ? "on" : "off")}.");
    }

    internal void ToggleMainUi() => mainWindow.Toggle();

    /// <summary> Hides all of Entwine on screen, or shows it again: from /entwine hide and its key. A hold under way lets go first. </summary>
    internal void FlipHidden(bool inChat)
    {
        Hidden = !Hidden;
        if (Hidden)
        {
            Acts.KeepOn = false;
            Acts.Stop();
        }

        FileLog.Write(Hidden ? "hidden: nothing of Entwine shows" : "shown again");
        if (inChat)
            Chat.Print(Hidden ? "[Entwine] Hidden. /entwine hide again, or its key, to show it." : "[Entwine] Showing again.");
    }

    /// <summary>
    /// Switches one of the user's own ready-made parts on or off, by its id (from a key) or its name as the parts list
    /// shows it (from chat, any case). What came of it is said in chat for the command, and in a toast otherwise.
    /// </summary>
    internal void FlipPart(string which, bool inChat)
    {
        string title, words;
        var template = PartTemplates.Find(which);
        if (template == null)
        {
            foreach (var candidate in Windows.Hotkeys.Parts(Configuration.AdultContent))
            {
                if (string.Equals(candidate.Label, which, StringComparison.OrdinalIgnoreCase))
                    template = candidate;
            }
        }

        var local = ObjectTable.LocalPlayer?.Name.TextValue ?? string.Empty;
        if (template == null || template.Kind == PartKind.Spot || (template.Adult && !Configuration.AdultContent))
        {
            (title, words) = ("Parts", which.Length == 0 ? "Add a part's name, as in /entwine part penis." : $"No part called \"{which}\".");
        }
        else if (local.Length == 0)
        {
            (title, words) = ("Parts", "Log in to a character first.");
        }
        else
        {
            bool on;
            lock (Deformer.Gate)
            {
                var setup = Configuration.SetupFor(local);
                on = !PartTemplates.IsOn(setup, template.Id);
                PartTemplates.Set(setup, template.Id, on);
            }

            Configuration.Save();
            FileLog.Write($"part {template.Label} {(on ? "on" : "off")} by key or command");
            (title, words) = (template.Label, on ? "On." : "Off.");
        }

        if (inChat)
            Chat.Print($"[Entwine] {title}: {words}");
        else
            Toasts.Say(title, words, ToastKind.Info, TimeSpan.FromSeconds(2));
    }

    /// <summary>
    /// Petting and holding without a key, on or off: from /entwine touch, its key and the server info bar. What came of
    /// it is said in chat for the command, and in a toast otherwise.
    /// </summary>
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

    /// <summary> Opens the guide at its first step. </summary>
    internal void OpenGuide() => guideWindow?.Start();

    /// <summary> Opens "What's new": what each version of Entwine brought. </summary>
    internal void OpenChangelog() => changelogWindow?.Show();

    private void OpenSettingsUi() => OpenSettings();

    /// <summary> Opens the settings window on a page; for the Other characters page, on one character. </summary>
    internal void OpenSettings(SettingsWindow.Page page = SettingsWindow.Page.General, string? character = null)
        => settingsWindow.Show(page, character);
}
