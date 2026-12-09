using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> A key, with Ctrl, Alt and Shift held or not, or the fourth or fifth mouse button. As the settings keep it. </summary>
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

/// <summary>
/// Every key Entwine has besides the held keys of petting and holding: one chosen per thing it does, any key with or
/// without Ctrl, Alt and Shift, or a side mouse button. Polled once a frame before the windows; dead while the user
/// types and while a key is being chosen. The key goes to the game as well, as it always did.
/// </summary>
internal sealed class Hotkeys
{
    public const string Toggle = "toggle", Hide = "hide", Window = "window", Touch = "touch", Wheel = "wheel", Menu = "intimate-menu",
        Climax = "climax", Faster = "faster", Slower = "slower", Again = "again", Leave = "leave", Sync = "sync", LineUp = "lineup";

    /// <summary> A part of the user's own character switched on or off: this, then the ready-made part's id. </summary>
    public const string PartPrefix = "part:";

    public const string GroupEntwine = "Entwine", GroupCompanions = "Companions", GroupPartner = "With a partner", GroupIntimate = "Intimate mode", GroupParts = "My parts";

    /// <summary> Everything but the parts, in the order the Keys page lists them. </summary>
    public static readonly HotkeyAction[] Actions =
    [
        new(Toggle, GroupEntwine, "Entwine on or off", "Switches Entwine on or off, as the switch in its window."),
        new(Window, GroupEntwine, "Main window", "Opens or closes Entwine's window."),
        new(Hide, GroupEntwine, "Hide everything", "Hides all of Entwine on screen, for pictures and videos: windows, menus, rings. Bodies still move. Press again to show it."),
        new(Touch, GroupEntwine, "Touch without a key", "Press once: clicks on others pet and hold, no key needed. Press again to give the mouse back."),
        new(Wheel, GroupCompanions, "Emote wheel", "Opens the companion wheel at the mouse. Let go over a slice to pick it."),
        new(Sync, GroupPartner, "Sync", "Puts their animation in step with yours: the one you're with, or the nearest within 3 m."),
        new(LineUp, GroupPartner, "Line up", "Draws them onto your spot, or lets go."),
        new(Menu, GroupIntimate, "Intimate menu", "Shows or hides the menu while intimate mode is on."),
        new(Climax, GroupIntimate, "Climax", "As the button: with the build-up set on the Intimate page. Pressed again while building up: at once."),
        new(Faster, GroupIntimate, "Faster", "One pace faster."),
        new(Slower, GroupIntimate, "Slower", "One pace slower; during a build-up it holds back."),
        new(Again, GroupIntimate, "Again", "Starts again after resting."),
        new(Leave, GroupIntimate, "Leave intimate mode", "Leaves intimate mode, as /entwine intimate off."),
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

    private readonly Plugin plugin;

    // The keys held last frame, by what they do: a key does its thing once as it goes down.
    private readonly HashSet<string> held = new();

    // The frame a click put an end to choosing a key, so the same click does not start choosing again.
    private int stoppedAt = -1;

    public Hotkeys(Plugin plugin) => this.plugin = plugin;

    /// <summary> What a key is being chosen for, while one is: the next key pressed becomes it. </summary>
    public string? Choosing { get; private set; }

    /// <summary> Starts choosing a key for this, or stops when it was already being chosen for it. </summary>
    public void Choose(string id)
    {
        if (stoppedAt == ImGui.GetFrameCount())
            return;
        Choosing = Choosing == id ? null : id;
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

    /// <summary> True while this one's key is held: for the wheel, which picks as its key is let go. Never while typing or choosing. </summary>
    public bool Held(string id) => Choosing == null && Of(id) is { } chord && Down(chord) && !plugin.Acts.Typing();

    /// <summary> True while this key is held, with exactly its Ctrl, Alt and Shift. </summary>
    public static bool Down(KeyChord chord)
    {
        var io = ImGui.GetIO();
        if (io.KeyCtrl != chord.Ctrl || io.KeyAlt != chord.Alt || io.KeyShift != chord.Shift)
            return false;
        return chord.Mouse is 4 or 5 ? ImGui.IsMouseDown((ImGuiMouseButton)(chord.Mouse - 1)) : chord.Key > 0 && ImGui.IsKeyDown((ImGuiKey)chord.Key);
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

    /// <summary> Once a frame before the windows: a key being chosen, or else every key that went down does its thing. </summary>
    public void Poll()
    {
        if (Choosing != null)
        {
            PollChoosing();
            return;
        }

        var binds = plugin.Configuration.KeyBinds;
        if (binds == null || binds.Count == 0)
            return;

        var typing = plugin.Acts.Typing();
        foreach (var (id, chord) in binds)
        {
            if (typing || chord is not { IsSet: true } || !Down(chord))
            {
                held.Remove(id);
                continue;
            }

            // The wheel looks at its key itself: it opens as it goes down and picks as it is let go.
            if (held.Add(id) && id != Wheel)
                Do(id);
        }
    }

    private void PollChoosing()
    {
        var io = ImGui.GetIO();
        if (ImGui.IsKeyPressed(ImGuiKey.Escape) || ImGui.IsMouseClicked(ImGuiMouseButton.Left) || ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            Choosing = null;
            stoppedAt = ImGui.GetFrameCount();
            return;
        }

        KeyChord? chosen = null;
        if (ImGui.IsMouseClicked((ImGuiMouseButton)3))
            chosen = new KeyChord { Mouse = 4 };
        else if (ImGui.IsMouseClicked((ImGuiMouseButton)4))
            chosen = new KeyChord { Mouse = 5 };
        else
        {
            foreach (var key in Bindable)
            {
                if (ImGui.IsKeyPressed(key))
                {
                    chosen = new KeyChord { Key = (int)key };
                    break;
                }
            }
        }

        if (chosen == null || Choosing is not { } id)
            return;

        (chosen.Ctrl, chosen.Alt, chosen.Shift) = (io.KeyCtrl, io.KeyAlt, io.KeyShift);
        var config = plugin.Configuration;
        config.KeyBinds ??= new Dictionary<string, KeyChord>();
        config.KeyBinds[id] = chosen;
        config.Save();

        // Held right now: it does nothing until it is let go and pressed again.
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
                plugin.Toasts.Say(config.Enabled ? "Entwine on" : "Entwine off", config.Enabled ? "Switched on." : "It changes nothing now.", ToastKind.Info, TimeSpan.FromSeconds(2));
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
            case Sync:
            case LineUp:
                plugin.Toasts.Say(id == Sync ? "Sync" : "Line up", plugin.Tools.Command(id == Sync ? "sync" : "lineup"), ToastKind.Info, TimeSpan.FromSeconds(3));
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
                plugin.Intimate.Leave();
                break;
            default:
                if (id.StartsWith(PartPrefix, StringComparison.Ordinal))
                    plugin.FlipPart(id[PartPrefix.Length..], inChat: false);
                break;
        }
    }
}
