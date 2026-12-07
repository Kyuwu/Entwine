using Dalamud.Bindings.ImGui;
using Entwine.Companions;

namespace Entwine.Windows;

/// <summary> The Keys page: every key Entwine uses, in one place. First the ones to choose, then the few that are fixed. </summary>
internal sealed partial class SettingsWindow
{
    private void DrawKeys()
    {
        if (Ui.BeginCard("keys"))
        {
            // The keys do nothing while petting and holding is off; its switch is on the Touch card.
            Ui.Section(Config.ActsEnabled ? "Pet and hold" : "Pet and hold (off: switch it on in My character, Touch)");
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

            Ui.RowLine();
            Ui.Section("Companions");
            var wheel = Config.WheelKey;
            if (Ui.ChoiceRow("Emote wheel", "Opens the wheel at the mouse. /entwine wheel does too.", ref wheel, CompanionWheel.KeyNames))
            {
                Config.WheelKey = wheel;
                Config.Save();
            }
        }

        Ui.EndCard();

        // The keys that cannot be changed, so that every key is found here.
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

    /// <summary> A key that cannot be changed, and what it does, on one line. </summary>
    private static void FixedKey(string key, string does)
    {
        ImGui.TextColored(Theme.Blue, key);
        ImGui.SameLine(140f * S);
        ImGui.TextColored(Theme.Muted, does);
    }
}
