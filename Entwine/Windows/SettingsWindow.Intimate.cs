using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Companions;

namespace Entwine.Windows;

/// <summary>
/// The Intimate page: what is set once about intimate mode and then left alone. Its look, whether the menu's presses
/// go to the partner, and rocking when no animation loops; and how the menu is brought back. The mode's own switch is
/// on the Intimate card of the Touch tab, its key on the Keys page. Only shown with adult content on.
/// </summary>
internal sealed partial class SettingsWindow
{
    private void DrawIntimate()
    {
        var on = Config.IntimateMode;
        if (Ui.BeginCard("intimate-mode", on ? Theme.Pink : null))
        {
            // The switch itself is on the Touch tab. While it is off nothing here does anything: one line says so,
            // and the rows are gray.
            if (!on)
            {
                Status("Off", Theme.Muted, "Intimate mode is off. Switch it on in the Touch tab.");
                Ui.RowLine();
            }

            ImGui.BeginDisabled(!on);
            var look = Config.IntimateLook;
            if (Ui.SwitchRow("Wine red and gold look", "Entwine's windows turn wine red and gold while intimate mode is on. Off: they stay pink and blue.", ref look))
            {
                Config.IntimateLook = look;
                Config.Save();
            }

            var share = Config.IntimateShare;
            if (Ui.SwitchRow("Share with my partner",
                    "With a pair made in Entwine, what you press goes to them and what they press comes to you. Off: only your screen.",
                    ref share))
            {
                Config.IntimateShare = share;
                Config.Save();
            }

            var rock = Config.RockWhenStill;
            if (Ui.SwitchRow("Rock when still", "With no looping animation to slow, the hips rock at the pace.", ref rock))
            {
                Config.RockWhenStill = rock;
                Config.Save();
            }

            ImGui.EndDisabled();
        }

        Ui.EndCard();

        // The menu opens by itself; this is how it comes back once it was closed, and the way out.
        if (Ui.BeginCard("intimate-menu"))
        {
            Ui.Section("The menu");
            ImGui.BeginDisabled(!on);
            var key = Config.IntimateKey;
            if (key > 0 && key < CompanionWheel.KeyNames.Length)
                Command(CompanionWheel.KeyNames[key], "shows or hides it");
            Command("/entwine intimate", "brings it back");
            Command("/entwine intimate off", "leaves intimate mode");
            ImGui.EndDisabled();
            if (key <= 0)
            {
                const string keys = "Choose a key";
                if (Ui.Button(keys, FontAwesomeIcon.Keyboard, tooltip: "A key that shows or hides the menu. On the Keys page."))
                    page = Page.Keys;
            }
        }

        Ui.EndCard();
    }
}
