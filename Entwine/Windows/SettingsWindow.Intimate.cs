using System;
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

        // How the climax comes: a longer build-up, and a climax by itself after a while. Both are presses the partner's
        // Entwine already knows, so they work with any partner (Intimate.ClimaxPlan).
        if (Ui.BeginCard("intimate-climax"))
        {
            Ui.Section("The climax");
            ImGui.BeginDisabled(!on);
            var build = Config.ClimaxBuildUp;
            if (Ui.SliderRow("Build-up", "From pressing Climax to the climax. Longer than 6 s: the pace first steps up to the fastest by itself. Slower holds back.",
                    ref build, Intimate.ClimaxPlan.BuildLeast, Intimate.ClimaxPlan.BuildMost, "%.0f s", out var buildDone))
                Config.ClimaxBuildUp = build;
            if (buildDone)
                Config.Save();

            var timer = Config.ClimaxTimer;
            if (Ui.SliderRow("Climax by itself", "After this many minutes at a pace, with the build-up above. 0: never. The menu counts down.",
                    ref timer, 0f, Intimate.ClimaxPlan.TimerMost, timer < 0.5f ? "never" : "%.0f min", out var timerDone))
                Config.ClimaxTimer = MathF.Round(timer);
            if (timerDone)
                Config.Save();

            ImGui.EndDisabled();
        }

        Ui.EndCard();

        // The menu opens by itself; this is how it comes back once it was closed, and the way out.
        if (Ui.BeginCard("intimate-menu"))
        {
            Ui.Section("The menu");
            ImGui.BeginDisabled(!on);
            var key = plugin.Hotkeys.Of(Hotkeys.Menu);
            if (key != null)
                Command(Hotkeys.Words(key), "shows or hides it");
            Command("/entwine intimate", "brings it back");
            Command("/entwine intimate off", "leaves intimate mode");
            ImGui.EndDisabled();
            if (key == null)
            {
                const string keys = "Choose a key";
                if (Ui.Button(keys, FontAwesomeIcon.Keyboard, tooltip: "A key that shows or hides the menu. On the Keys page."))
                    page = Page.Keys;
            }
        }

        Ui.EndCard();
    }
}
