using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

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
            Ui.Section(Config.ActsEnabled ? "Pet and hold" : "Pet and hold (off: switch it on in the Touch tab)");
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
        }

        Ui.EndCard();

        if (Ui.BeginCard("hotkeys"))
        {
            Ui.Wrapped("Click a button, then press the key, with Ctrl, Alt or Shift if you like. Esc or a click stops. The game gets the key too.", Theme.Muted);
            var group = string.Empty;
            foreach (var action in Hotkeys.Actions)
            {
                if (action.Group == Hotkeys.GroupIntimate && !Config.AdultContent)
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
            foreach (var template in Hotkeys.Parts(Config.AdultContent))
                KeyRow(Hotkeys.PartPrefix + template.Id, template.Label, $"Switches your {template.Label.ToLowerInvariant()} on or off. /entwine part {template.Label.ToLowerInvariant()} does too.");
        }

        Ui.EndCard();

        if (Ui.BeginCard("fixed-keys"))
        {
            Ui.Section("Always the same");
            FixedKey("Esc, right-click", "closes the emote wheel");
            FixedKey("Ctrl-click", "types a number into a slider");
            if (Config.AdultContent)
                FixedKey("Shift-click", "ends a plug's chain early when picking bones");
        }

        Ui.EndCard();
    }

    /// <summary> One thing a key can do: its name, the key on a button that starts choosing a new one, and a way to have none. </summary>
    private void KeyRow(string id, string label, string description)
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
        if (chord != null)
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
    }

    /// <summary> A key that cannot be changed, and what it does, on one line. </summary>
    private static void FixedKey(string key, string does)
    {
        ImGui.TextColored(Theme.Blue, key);
        ImGui.SameLine(140f * S);
        ImGui.TextColored(Theme.Muted, does);
    }
}
