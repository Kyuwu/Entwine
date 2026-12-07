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
    [PluginService] internal static INotificationManager Notifications { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IDataManager Data { get; private set; } = null!;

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

    /// <summary> The companions' emote wheel at the mouse: /entwine wheel, or its key. </summary>
    internal EmoteWheel Wheel { get; }

    private readonly WindowSystem windowSystem = new("Entwine");
    private readonly MainWindow mainWindow;
    private readonly SettingsWindow settingsWindow;
    private readonly GuideWindow guideWindow;
    private readonly ChangelogWindow changelogWindow;

    public Plugin()
    {
        FileLog.Start(PluginInterface.GetPluginConfigDirectory());

        Configuration = LoadConfiguration();
        Configuration.Prepare();

        // Gray from the start while the main switch is off; the colour only eases when it is flipped.
        Theme.Snap(Configuration.Enabled);

        Tracker = new LinkTracker(Configuration);
        Deformer = new Deformer(this);
        Pairing = new PairService(Configuration, Deformer, typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "0");
        Toasts = new ToastWindow();
        Prompts = new PairPrompts(this);
        Toys = new Toys.ToyService(this);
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

        // What's new: shows itself once after an update, see OnFrameworkUpdate.
        changelogWindow = new ChangelogWindow(this);
        windowSystem.AddWindow(changelogWindow);

        // Last, so it draws after the windows it points into and finds where things are this very frame.
        guideWindow = new GuideWindow(this, tab => mainWindow.Show(tab), page => settingsWindow.Show(page));
        windowSystem.AddWindow(guideWindow);
        windowSystem.AddWindow(Toasts);

        // The hook finds its place in the game by signature. When that fails it stays out of the game entirely
        // and the plugin only shows why.
        RenderHook = new RenderHook();
        RenderHook.BeforeOriginal += OnBeforeOriginal;
        RenderHook.AfterPoseEdits += OnAfterPoseEdits;
        Framework.Update += OnFrameworkUpdate;

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Opens or closes Entwine. Add settings, guide, changelog, on or off.",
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
        PluginInterface.UiBuilder.Draw -= Draw;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;
        PluginInterface.UiBuilder.OpenConfigUi -= OpenSettingsUi;
        CommandManager.RemoveHandler(CommandName);
        Theme.PushIconFont = null;

        // The toys before anything else: a toy left running is the one thing that must not happen.
        Toys.Dispose();

        // The summoned characters go while the game is still as the plugin knows it.
        Companions.Dispose();

        // First, so that no other plugin calls into a plugin that is half gone.
        Ipc.Dispose();
        Prompts.Dispose();
        Pairing.Dispose();

        Framework.Update -= OnFrameworkUpdate;
        RenderHook.Dispose();

        // After the hook is gone nothing writes any more; put back whatever is still in place.
        // Poses belong to the game's main thread, so that is where this has to happen.
        try
        {
            if (Framework.IsInFrameworkUpdateThread)
                Deformer.ReleaseAll();
            else
                Framework.RunOnFrameworkThread(Deformer.ReleaseAll).Wait(2000);
        }
        catch (Exception e)
        {
            Log.Error(e, "Could not put the bones back while unloading.");
        }

        windowSystem.RemoveAllWindows();
        FileLog.Write("---- plugin unloaded ----");

        // The log writes on a background task; the last lines reach the disk before the plugin goes away.
        FileLog.Stop();
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        Tracker.OnFrameworkUpdate(framework);
        Companions.Tick();
        try
        {
            Deformer.Maintain();
        }
        catch (Exception e)
        {
            Log.Error(e, "Entwine scene upkeep failed.");
        }

        // The first time a character is logged in with Entwine, the guide shows itself once.
        if (!Configuration.GuideShown && ClientState.IsLoggedIn && ObjectTable.LocalPlayer != null)
            guideWindow.Start();

        // After an update, what is new shows itself once: never over the guide, and not in the middle of something.
        changelogWindow.OpenWhenDue(guideWindow.IsOpen);

        try
        {
            Toys.Tick();
        }
        catch (Exception e)
        {
            Log.Error(e, "Entwine toy link upkeep failed.");
            Toys.Link.StopAll();
        }

        try
        {
            Pairing.Tick();
            Prompts.Tick();
        }
        catch (Exception e)
        {
            Log.Error(e, "Entwine pairing upkeep failed.");
        }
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
        Overlay.Draw();
        Wheel.PollKey();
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
        switch (args.Trim().ToLowerInvariant())
        {
            case "off":
                SetEnabled(false);
                break;
            case "on":
                SetEnabled(true);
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
            case "wheel":
                if (!Wheel.Flip())
                    Chat.Print("[Entwine] No companion is out.");
                break;
            case "toys stop":
            case "stop toys":
                Toys.StopEverything();
                Chat.Print("[Entwine] Toys stopped. The toy link is off.");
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
            Deformer.TestRunning = false;

        Configuration.Save();
        FileLog.Write($"main switch {(enabled ? "on" : "off")}");
        if (announce)
            Chat.Print($"[Entwine] Switched {(enabled ? "on" : "off")}.");
    }

    private void ToggleMainUi() => mainWindow.Toggle();

    /// <summary> Opens the guide at its first step. </summary>
    internal void OpenGuide() => guideWindow?.Start();

    /// <summary> Opens "What's new": what each version of Entwine brought. </summary>
    internal void OpenChangelog() => changelogWindow?.Show();

    private void OpenSettingsUi() => OpenSettings();

    /// <summary> Opens the settings window on a page; for the Other characters page, on one character. </summary>
    internal void OpenSettings(SettingsWindow.Page page = SettingsWindow.Page.General, string? character = null)
        => settingsWindow.Show(page, character);
}
