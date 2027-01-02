using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> A key, with Ctrl, Alt and Shift held or not, or the fourth or fifth mouse button. </summary>
[Serializable]
public sealed class KeyChord
{
    /// <summary> The key, as an ImGuiKey; 0 for a mouse button. </summary>
    public int Key { get; set; }

    /// <summary> 4 or 5 for those mouse buttons; 0 for a key. </summary>
    public int Mouse { get; set; }

    public bool Ctrl { get; set; }
    public bool Alt { get; set; }
    public bool Shift { get; set; }

    public bool IsSet => Key > 0 || Mouse is 4 or 5;
}

/// <summary> Something a key can do: its name in the settings, what it does, and the group it is listed under. </summary>
internal readonly record struct HotkeyAction(string Id, string Group, string Label, string Description);

/// <summary> Every key Entwine has besides the held keys of petting and holding: one chosen per thing it does, any key with or without Ctrl, Alt and Shift, or a side mouse button. </summary>
internal sealed class Hotkeys
{
    public const string Toggle = "toggle", Hide = "hide", Window = "window", Touch = "touch", Feet = "feet", Slap = "slap", Wheel = "wheel", Menu = "intimate-menu",
        Climax = "climax", Faster = "faster", Slower = "slower", Again = "again", Leave = "leave", Sync = "sync", Adjust = "adjust", LineUp = "lineup", CumNow = "cum", PushOut = "push-out", Plug = "plug", Dress = "dress", Shot = "shot", Record = "record";

    /// <summary> A part of the user's own character switched on or off: this, then the ready-made part's id. </summary>
    public const string PartPrefix = "part:";

    /// <summary> What the id of a dialogue's key begins with; the rest is <see cref="Dialogs.Dialogue.Id"/>. </summary>
    public const string DialogPrefix = "dialog:";

    /// <summary> What the id of the key of a moodle or an effect begins with; the rest is <see cref="Pops.KeyPop.Id"/>. </summary>
    public const string PopPrefix = "pop:";

    /// <summary> What the user does picked by a key: this, then touch, give, receive or both, as /entwine role takes them. </summary>
    public const string RolePrefix = "role:";

    /// <summary> The keys for What I do, in the order the Keys page lists them under My parts (adult content only). </summary>
    public static readonly HotkeyAction[] Roles =
    [
        new(RolePrefix + "touch", GroupParts, "What I do: Just touch", "Hands, hugs and petting. Nothing goes in. /entwine role touch does too."),
        new(RolePrefix + "give", GroupParts, "What I do: Giver", "You go into others. /entwine role give does too."),
        new(RolePrefix + "receive", GroupParts, "What I do: Receiver", "Others go into you. /entwine role receive does too."),
        new(RolePrefix + "both", GroupParts, "What I do: Both", "Giver and Receiver at once. /entwine role both does too."),
    ];

    /// <summary> A part's name on the Keys page and in /entwine part: the mouth and the tongue by what Body calls them. </summary>
    public static string PartLabel(PartTemplate template) => template.Id switch
    {
        PartTemplates.Mouth => "Penis in my mouth",
        PartTemplates.Tongue => "My tongue in them",
        _ => template.Label,
    };

    public const string GroupEntwine = "Entwine", GroupCompanions = "Companions", GroupAnims = "Animations", GroupPartner = "With a partner", GroupIntimate = "Intimate mode", GroupParts = "My parts";

    /// <summary> Everything but the parts, in the order the Keys page lists them. </summary>
    public static readonly HotkeyAction[] Actions =
    [
        new(Toggle, GroupEntwine, "Entwine on or off", "Switches Entwine on or off, as the switch in its window."),
        new(Window, GroupEntwine, "Main window", "Opens or closes Entwine's window."),
        new(Hide, GroupEntwine, "Hide everything", "Hides all of Entwine on screen, for pictures and videos. Bodies still move."),
        new(Touch, GroupEntwine, "Keep mouse on", "Clicks on others pet and hold, with no key held. Press again to give the mouse back."),
        new(Feet, GroupEntwine, "Hands, feet or Auto", "Switches what a click pets and holds with: your hands, your feet, or whatever reaches."),
        new(Slap, GroupEntwine, "Pet or slap", "Switches what a click does: by place, always a pet, or always a slap."),
        new(Wheel, GroupCompanions, "Emote wheel", "Opens the companion wheel at the mouse. Let go over a slice to pick it."),
        new(Shot, GroupAnims, ShotControl.Name, "A good shot of the animation you're in, and the usual camera again."),
        new(Record, GroupAnims, Recording.RecordService.Name, "Record mode. Once that is on: starts filming with OBS, and stops it."),
        new(Sync, GroupPartner, "Sync", "Puts their animation in step with yours: the one you're with, or the nearest within 3 m."),
        new(Adjust, GroupPartner, "Adjust", "Moves and turns them, you or both from where you are, or lets go. Also while an animation plays."),
        new(LineUp, GroupPartner, "Line up", "Puts one of you exactly on the other's spot, or lets go."),
        new(Menu, GroupIntimate, "Intimate menu", "Starts intimate mode on your own; while it goes on, shows or hides its menu."),
        new(Climax, GroupIntimate, "Climax (with the lead-up)", "As the button, with the lead-up from Pace and climax. Again during it: at once."),
        new(Faster, GroupIntimate, "Faster", "One pace faster."),
        new(Slower, GroupIntimate, "Slower", "One pace slower; during the lead-up it holds back."),
        new(Again, GroupIntimate, "Go again", "Starts again slowly after resting."),
        new(Leave, GroupIntimate, "End the round", "Ends the round, its animation and the shot, as the cross on the menu and /entwine intimate off."),
        new(CumNow, GroupIntimate, "Cum now (just me)", "You cum now, with or without intimate mode. Needs cum on in the Intimate tab."),
        new(PushOut, GroupIntimate, "Push out", "Lets out the cum that fills you."),
        new(Plug, GroupIntimate, "Plug in or out", "In, it keeps in what fills you, also once they are out."),
        new(Dress, GroupIntimate, "Get dressed", "Puts back on what a hand pulled off, on you and your companions."),
    ];

    /// <summary> The ready-made parts that can have a key: not the places, which are on the Touch tab. </summary>
    public static IEnumerable<PartTemplate> Parts(bool adult)
    {
        foreach (var template in PartTemplates.All)
        {
            if (template.Kind != PartKind.Spot && (adult || !template.Adult))
                yield return template;
        }
    }

    /// <summary> Every key there is on a keyboard, as ImGui knows them: not the ones that are only held with another (Ctrl and so on), not Esc, which stops choosing. </summary>
    private static readonly ImGuiKey[] Bindable = Enum.GetValues<ImGuiKey>()
        .Where(key => (int)key >= (int)ImGuiKey.NamedKeyBegin && (int)key < (int)ImGuiKey.NamedKeyEnd && !LeftOut(key.ToString()))
        .Distinct()
        .ToArray();

    private static bool LeftOut(string name)
        => name.Contains("Ctrl", StringComparison.Ordinal) || name.Contains("Shift", StringComparison.Ordinal) || name.Contains("Alt", StringComparison.Ordinal)
           || name.Contains("Super", StringComparison.Ordinal) || name.StartsWith("Gamepad", StringComparison.Ordinal) || name.StartsWith("Mouse", StringComparison.Ordinal)
           || name.StartsWith("Reserved", StringComparison.Ordinal) || name.StartsWith("NamedKey", StringComparison.Ordinal) || name.StartsWith("Mod", StringComparison.Ordinal)
           || name == "Escape" || name == "None";

    /// <summary> Whether a Windows virtual key is held right now. </summary>
    internal static Func<int, bool> KeyHeld { get; set; } = HeldInGame;

    private const int VkShift = 0x10, VkCtrl = 0x11, VkAlt = 0x12, VkEscape = 0x1B, VkMouse4 = 0x05, VkMouse5 = 0x06;

    /// <summary> Every key a key can be chosen from, with the Windows virtual key that is it. </summary>
    internal static readonly (ImGuiKey Key, int Vk)[] KeyCodes = BuildKeyCodes();

    private static (ImGuiKey Key, int Vk)[] BuildKeyCodes()
    {
        var codes = new List<(ImGuiKey, int)>();
        void Add(string name, int vk)
        {
            if (Enum.TryParse<ImGuiKey>(name, out var key) && Array.IndexOf(Bindable, key) >= 0)
                codes.Add((key, vk));
        }

        for (var i = 0; i < 26; i++)
            Add(((char)('A' + i)).ToString(), 0x41 + i);
        for (var i = 0; i < 10; i++)
        {
            Add($"Key{i}", 0x30 + i);
            Add($"Keypad{i}", 0x60 + i);
        }

        for (var i = 1; i <= 24; i++)
            Add($"F{i}", 0x6F + i);

        (string Name, int Vk)[] named =
        [
            ("Tab", 0x09), ("LeftArrow", 0x25), ("UpArrow", 0x26), ("RightArrow", 0x27), ("DownArrow", 0x28), ("PageUp", 0x21),
            ("PageDown", 0x22), ("Home", 0x24), ("End", 0x23), ("Insert", 0x2D), ("Delete", 0x2E), ("Backspace", 0x08), ("Space", 0x20),
            ("Enter", 0x0D), ("Apostrophe", 0xDE), ("Comma", 0xBC), ("Minus", 0xBD), ("Period", 0xBE), ("Slash", 0xBF), ("Semicolon", 0xBA),
            ("Equal", 0xBB), ("LeftBracket", 0xDB), ("Backslash", 0xDC), ("RightBracket", 0xDD), ("GraveAccent", 0xC0), ("CapsLock", 0x14),
            ("ScrollLock", 0x91), ("NumLock", 0x90), ("PrintScreen", 0x2C), ("Pause", 0x13), ("KeypadDecimal", 0x6E), ("KeypadDivide", 0x6F),
            ("KeypadMultiply", 0x6A), ("KeypadSubtract", 0x6D), ("KeypadAdd", 0x6B), ("Menu", 0x5D), ("Oem102", 0xE2), ("AppBack", 0xA6),
            ("AppForward", 0xA7),
        ];
        foreach (var (name, vk) in named)
            Add(name, vk);

        return codes.ToArray();
    }

    /// <summary> The Windows virtual key of a key as the settings keep it; 0 for one Entwine cannot read. </summary>
    private static int VkOf(int key)
    {
        foreach (var (imgui, vk) in KeyCodes)
        {
            if ((int)imgui == key)
                return vk;
        }

        return 0;
    }

    private static bool HeldInGame(int vk) => GameInFront() && (GetAsyncKeyState(vk) & 0x8000) != 0;

    /// <summary> Whether a mouse button is down, asked of Windows itself: ImGui does not hear of a click that is the game's. </summary>
    internal static bool ButtonHeld(bool right) => HeldInGame(right ? 0x02 : 0x01);

    /// <summary> True while a window of the game's own process is the one in front, so keys pressed elsewhere do nothing. </summary>
    internal static bool GameInFront()
    {
        var window = GetForegroundWindow();
        if (window == nint.Zero)
            return false;

        GetWindowThreadProcessId(window, out var process);
        return process == (uint)Environment.ProcessId;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    private readonly Plugin plugin;

    private readonly HashSet<string> held = new();

    private int stoppedAt = -1;

    private readonly HashSet<int> wasHeld = new();

    public Hotkeys(Plugin plugin) => this.plugin = plugin;

    /// <summary> What a key is being chosen for, while one is: the next key pressed becomes it. </summary>
    public string? Choosing { get; private set; }

    /// <summary> Starts choosing a key for this, or stops when it was already being chosen for it. </summary>
    public void Choose(string id)
    {
        if (stoppedAt == ImGui.GetFrameCount())
            return;
        Choosing = Choosing == id ? null : id;

        wasHeld.Clear();
        foreach (var vk in KeyCodes.Select(code => code.Vk).Append(VkMouse4).Append(VkMouse5).Append(VkEscape))
        {
            if (KeyHeld(vk))
                wasHeld.Add(vk);
        }
    }

    /// <summary> The key chosen for this; null for none. </summary>
    public KeyChord? Of(string id)
        => plugin.Configuration.KeyBinds is { } binds && binds.TryGetValue(id, out var chord) && chord is { IsSet: true } ? chord : null;

    /// <summary> No key for this any more. </summary>
    public void Clear(string id)
    {
        if (plugin.Configuration.KeyBinds?.Remove(id) == true)
            plugin.Configuration.Save();
    }

    /// <summary> True while this one's key is held: for the wheel, which picks as its key is let go. </summary>
    public bool Held(string id) => Choosing == null && Of(id) is { } chord && Down(chord) && !plugin.Acts.Typing();

    /// <summary> True while this key is held, with exactly its Ctrl, Alt and Shift. </summary>
    public static bool Down(KeyChord chord)
    {
        if (KeyHeld(VkCtrl) != chord.Ctrl || KeyHeld(VkAlt) != chord.Alt || KeyHeld(VkShift) != chord.Shift)
            return false;
        if (chord.Mouse is 4 or 5)
            return KeyHeld(chord.Mouse == 4 ? VkMouse4 : VkMouse5);

        var vk = VkOf(chord.Key);
        return vk != 0 && KeyHeld(vk);
    }

    /// <summary> A key in words: "Ctrl+Q", "Mouse 4", "F5". </summary>
    public static string Words(KeyChord? chord)
    {
        if (chord is not { IsSet: true })
            return "none";

        var name = chord.Mouse is 4 or 5 ? $"Mouse {chord.Mouse}" : KeyName((ImGuiKey)chord.Key);
        return $"{(chord.Ctrl ? "Ctrl+" : string.Empty)}{(chord.Alt ? "Alt+" : string.Empty)}{(chord.Shift ? "Shift+" : string.Empty)}{name}";
    }

    private static string KeyName(ImGuiKey key)
    {
        var name = key.ToString();
        if (name.Length == 4 && name.StartsWith("Key", StringComparison.Ordinal) && char.IsDigit(name[3]))
            return name[3..];
        if (name.StartsWith("Keypad", StringComparison.Ordinal))
            return $"Num {name[6..]}";
        return name.EndsWith("Arrow", StringComparison.Ordinal) ? name[..^5] : name;
    }

    /// <summary> The keys of the wheel and the intimate menu before 1.1, by their place in Companions.CompanionWheel.KeyNames. </summary>
    public static KeyChord? FromOld(int key) => key switch
    {
        1 => new KeyChord { Key = (int)ImGuiKey.Q, Alt = true },
        2 => new KeyChord { Key = (int)ImGuiKey.E, Alt = true },
        3 => new KeyChord { Key = (int)ImGuiKey.Q, Ctrl = true },
        4 => new KeyChord { Key = (int)ImGuiKey.E, Ctrl = true },
        5 => new KeyChord { Mouse = 4 },
        6 => new KeyChord { Mouse = 5 },
        _ => null,
    };

    /// <summary> Once a frame before the windows: the key being chosen. </summary>
    public void Poll()
    {
        if (Choosing != null)
            PollChoosing();
    }

    /// <summary> Once a game frame, also while the game's interface is hidden: every key that went down does its thing. </summary>
    public void Tick()
    {
        if (Choosing != null)
            return;

        var binds = plugin.Configuration.KeyBinds;
        if (binds == null || binds.Count == 0)
            return;

        var typing = plugin.Acts.Typing();
        foreach (var (id, chord) in binds)
        {
            if (chord is not { IsSet: true } || !Down(chord))
            {
                held.Remove(id);
                continue;
            }

            // Still down as the chat closes, it was typed there: it counts once it has been let go.
            if (typing)
            {
                held.Add(id);
                continue;
            }

            if (held.Add(id) && id != Wheel)
            {
                FileLog.Write($"keys: {Words(chord)} for {id}");
                Do(id);
            }
        }
    }

    private void PollChoosing()
    {
        bool WentDown(int vk)
        {
            if (!KeyHeld(vk))
            {
                wasHeld.Remove(vk);
                return false;
            }

            return wasHeld.Add(vk);
        }

        if (WentDown(VkEscape) || ImGui.IsMouseClicked(ImGuiMouseButton.Left) || ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            Choosing = null;
            stoppedAt = ImGui.GetFrameCount();
            return;
        }

        KeyChord? chosen = null;
        if (WentDown(VkMouse4))
            chosen = new KeyChord { Mouse = 4 };
        else if (WentDown(VkMouse5))
            chosen = new KeyChord { Mouse = 5 };
        else
        {
            foreach (var (key, vk) in KeyCodes)
            {
                if (WentDown(vk))
                {
                    chosen = new KeyChord { Key = (int)key };
                    break;
                }
            }
        }

        if (chosen == null || Choosing is not { } id)
            return;

        (chosen.Ctrl, chosen.Alt, chosen.Shift) = (KeyHeld(VkCtrl), KeyHeld(VkAlt), KeyHeld(VkShift));
        var config = plugin.Configuration;
        config.KeyBinds ??= new Dictionary<string, KeyChord>();
        config.KeyBinds[id] = chosen;
        config.Save();

        held.Add(id);
        Choosing = null;
    }

    /// <summary> What a key does, by what it is for. </summary>
    private void Do(string id)
    {
        var config = plugin.Configuration;
        var intimate = config.AdultContent && config.IntimateMode;
        switch (id)
        {
            case Toggle:
                plugin.SetEnabled(!config.Enabled, announce: false);
                plugin.Toasts.Say(config.Enabled ? "Entwine on" : "Entwine off", config.Works ? "Switched on." : config.Enabled ? config.OffWords : "It changes nothing now.", ToastKind.Info, TimeSpan.FromSeconds(2));
                break;
            case Window:
                plugin.ToggleMainUi();
                break;
            case Hide:
                plugin.FlipHidden(inChat: false);
                break;
            case Touch:
                plugin.FlipTouch(inChat: false);
                break;
            case Feet:
                plugin.FlipFeet(inChat: false);
                break;
            case Slap:
                plugin.FlipSlap(inChat: false);
                break;
            case Sync:
            case Adjust:
            case LineUp:
                plugin.Toasts.Say(id switch { Sync => "Sync", Adjust => "Adjust", _ => "Line up" }, plugin.Tools.Command(id), ToastKind.Info, TimeSpan.FromSeconds(3));
                break;
            case Shot:
                if (plugin.Shots is { } shots && shots.Set(!shots.On, "a key") is { Length: > 0 } not)
                    plugin.Toasts.Say(ShotControl.Name, not, ToastKind.Info, TimeSpan.FromSeconds(3));
                break;
            case Record:
                if (plugin.Records?.Next("a key") is { Length: > 0 } why)
                    plugin.Toasts.Say(Recording.RecordService.Name, why, ToastKind.Info, TimeSpan.FromSeconds(5));
                break;
            case Menu when intimate:
                plugin.Intimate.FlipMenu();
                break;
            case Climax when intimate:
                plugin.Intimate.Press(IntimateButton.Climax);
                break;
            case Faster when intimate:
                plugin.Intimate.Press(IntimateButton.Faster);
                break;
            case Slower when intimate:
                plugin.Intimate.Press(IntimateButton.Slower);
                break;
            case Again when intimate:
                plugin.Intimate.Press(IntimateButton.Again);
                break;
            case Leave when intimate:
                plugin.Intimate.EndRound();
                break;
            case CumNow when config.AdultContent && plugin.Cum != null:
                if (plugin.Cum.Shoot() is var shot && shot != Cum.CumService.Cumming)
                    plugin.Toasts.Say("Cum", shot, ToastKind.Info, TimeSpan.FromSeconds(3));
                break;
            case PushOut when config.AdultContent && plugin.Cum != null:
                if (plugin.Cum.PushOut() is var pushed && pushed != Cum.CumService.Pushing)
                    plugin.Toasts.Say("Push out", pushed, ToastKind.Info, TimeSpan.FromSeconds(3));
                break;
            case Plug when config.AdultContent && plugin.Cum != null:
                plugin.Toasts.Say("Plug", plugin.Cum.Plug(), ToastKind.Info, TimeSpan.FromSeconds(3));
                break;
            case Dress when config.AdultContent && plugin.Clothes != null:
                plugin.Toasts.Say("Clothes", plugin.Clothes.DressAgain(null), ToastKind.Info, TimeSpan.FromSeconds(3));
                break;
            default:
                if (id.StartsWith(PartPrefix, StringComparison.Ordinal))
                    plugin.FlipPart(id[PartPrefix.Length..], inChat: false);
                else if (id.StartsWith(DialogPrefix, StringComparison.Ordinal))
                    plugin.Dialogs.FlipById(id[DialogPrefix.Length..]);
                else if (id.StartsWith(PopPrefix, StringComparison.Ordinal))
                    plugin.Pops.Press(id[PopPrefix.Length..]);
                else if (id.StartsWith(RolePrefix, StringComparison.Ordinal) && config.AdultContent)
                    plugin.SetRole(id[RolePrefix.Length..], inChat: false);
                break;
        }
    }
}
