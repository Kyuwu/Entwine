using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The Keys page: every key Entwine uses, in one place. </summary>
internal sealed partial class SettingsWindow
{
    private readonly Dictionary<string, string> keysSeen = new();

    private void DrawKeys()
    {
        keysSeen.Clear();
        if (Ui.BeginCard("keys"))
        {
            Ui.Section("Pet and hold");
            var one = Config.ActKey;
            if (Ui.ChoiceRow("One hand", "Hold it and click someone: left button for the left hand, right for the right.", ref one, ActInput.KeyNames))
            {
                Config.ActKey = one;
                Config.Save();
            }

            var both = Config.ActBothKey;
            if (Ui.ChoiceRow("Both hands", "Hold it and click someone to use both hands.", ref both, ActInput.KeyNames))
            {
                Config.ActBothKey = both;
                Config.Save();
            }

            var stay = Config.StayKey;
            if (Ui.ChoiceRow("Hold stays", "Held as you let go, the hand or foot stays; with Holds stay on it lets go instead.\nOn the ground or a thing it always takes it back.\nNot one of the two keys above.", ref stay, ActInput.KeyNames))
            {
                Config.StayKey = stay;
                Config.Save();
            }
        }

        Ui.EndCard();

        if (Ui.BeginCard("hotkeys"))
        {
            Ui.Wrapped("Click a button, then press the key, with Ctrl, Alt or Shift if you like. Esc or a click stops. The game gets the key too.", Theme.Muted);
            var group = string.Empty;
            foreach (var action in Hotkeys.Actions)
            {
                if ((action.Group == Hotkeys.GroupIntimate || action.Id == Hotkeys.Slap) && !Config.AdultContent)
                    continue;

                if (action.Group != group)
                {
                    group = action.Group;
                    Ui.RowLine();
                    Ui.Section(group == Hotkeys.GroupIntimate && !Config.IntimateMode ? $"{group} (off: switch it on in the Intimate tab)" : group);
                }

                KeyRow(action.Id, action.Label, action.Description);
            }

            Ui.RowLine();
            Ui.Section(Hotkeys.GroupParts);
            if (Config.AdultContent)
            {
                foreach (var role in Hotkeys.Roles)
                    KeyRow(role.Id, role.Label, role.Description);
            }

            foreach (var template in Hotkeys.Parts(Config.AdultContent))
                KeyRow(Hotkeys.PartPrefix + template.Id, Hotkeys.PartLabel(template), PartHelp(template));

            if (Config.Dialogues is { Count: > 0 } dialogues)
            {
                Ui.RowLine();
                Ui.Section("Dialogs");
                foreach (var one in dialogues)
                    KeyRow(Hotkeys.DialogPrefix + one.Id, one.Title, "Plays this dialogue, or ends it.");
            }

            DrawPops();
        }

        Ui.EndCard();

        if (Ui.BeginCard("fixed-keys"))
        {
            Ui.Section("Always the same");
            FixedKey("Esc, right-click", "closes the emote wheel");
            FixedKey("Ctrl-click", "types a number into a slider");
        }

        Ui.EndCard();
    }

    /// <summary> One thing a key can do: its name, the key on a button that starts choosing a new one, and a way to have none.
    /// "added": the user added it, so the cross is always there and takes the row away. True when that was pressed. </summary>
    private bool KeyRow(string id, string label, string description, bool added = false)
    {
        var keys = plugin.Hotkeys;
        var chord = keys.Of(id);
        var choosing = keys.Choosing == id;
        var button = 130f * S;
        var clear = ImGui.GetFrameHeight() + 4f * S;

        ImGui.PushID(id);
        Ui.BeginRow(label, description, button + clear);
        if (Ui.Button(choosing ? "Press a key..." : Hotkeys.Words(chord), primary: choosing, width: button,
                tooltip: choosing ? "Press the key now. Esc or a click stops." : "Click, then press the key you want."))
            keys.Choose(id);

        ImGui.SameLine(0f, 4f * S);
        var goes = added && Ui.IconButton("away", FontAwesomeIcon.Times, "Takes this row away, and its key.");
        if (added)
        {
            PopPicker.See($"away {label}");
        }
        else if (chord != null)
        {
            if (Ui.IconButton("clear", FontAwesomeIcon.Times, "No key"))
                keys.Clear(id);
        }
        else
        {
            ImGui.Dummy(new Vector2(ImGui.GetFrameHeight(), ImGui.GetFrameHeight()));
        }

        Ui.EndRow();

        if (chord != null)
        {
            var words = Hotkeys.Words(chord);
            if (keysSeen.TryGetValue(words, out var other))
                Ui.Wrapped($"{other} has the same key: it does both.", Theme.Warn);
            else
                keysSeen[words] = label;
        }

        ImGui.PopID();
        return goes;
    }

    private static readonly Dictionary<string, string> partHelp = new(StringComparer.Ordinal);

    /// <summary> What a part's key does, made once for each part. </summary>
    private static string PartHelp(PartTemplate template)
    {
        if (partHelp.TryGetValue(template.Id, out var known))
            return known;

        var label = Hotkeys.PartLabel(template);
        return partHelp[template.Id] = $"Switches {(template.Id is PartTemplates.Mouth or PartTemplates.Tongue ? label : $"your {label.ToLowerInvariant()}")} on or off. /entwine part {label.ToLowerInvariant()} does too.";
    }

    /// <summary> A key that cannot be changed, and what it does, on one line. </summary>
    private static void FixedKey(string key, string does)
    {
        ImGui.TextColored(Theme.Blue, key);
        Search.Named(key, does, row: true);
        ImGui.SameLine(140f * S);
        ImGui.TextColored(Theme.Muted, does);
    }
}
