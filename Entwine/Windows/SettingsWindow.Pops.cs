using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Pops;

namespace Entwine.Windows;

/// <summary> The part of the Keys page with what the user added to it: their moodles, and effects of their mods. </summary>
internal sealed partial class SettingsWindow
{
    private const string PopsTitle = "Moodles and effects", MoodlesTitle = "Moodles", AMoodle = "A moodle", AnEffect = "An effect from a mod";
    private const string MoodleHelp = "Puts this moodle on you, or takes it off.";
    private const string AddMoodle = "add-moodle", AddEffect = "add-effect";

    private PopPicker? popPicker;

    private void DrawPops()
    {
        if (plugin.Pops is not { } service)
            return;

        Ui.RowLine();
        Ui.Section(Config.AdultContent ? PopsTitle : MoodlesTitle);
        KeyPop? gone = null;
        foreach (var one in service.All)
        {
            // Nobody looked at what an effect of a mod shows.
            if (one.Kind == KeyPopKind.Effect && !Config.AdultContent)
                continue;
            if (KeyRow(Hotkeys.PopPrefix + one.Id, one.Title, one.Kind == KeyPopKind.Moodle ? MoodleHelp : $"Shows once on you, from {one.Mod}. Only you see it.", added: true))
                gone = one;
        }

        if (gone != null)
            service.Remove(gone);

        var full = service.All.Count >= KeyPop.Most;
        var picker = popPicker ??= new PopPicker(plugin);
        ImGui.BeginDisabled(full);
        if (Ui.Button(AMoodle, FontAwesomeIcon.Plus, tooltip: full ? $"{KeyPop.Most} at the most." : "A key for a moodle you saved in Moodles: press for on, press for off."))
            picker.Open(AddMoodle, withMoodles: true, withEffects: false);
        PopPicker.See("add moodle");
        if (Config.AdultContent)
        {
            ImGui.SameLine(0f, 6f * S);
            if (Ui.Button(AnEffect, FontAwesomeIcon.Plus, tooltip: full ? $"{KeyPop.Most} at the most." : "A key for an effect in your mods that is over by itself. It shows on you, and only you see it."))
                picker.Open(AddEffect, withMoodles: false, withEffects: true);
            PopPicker.See("add effect");
        }

        ImGui.EndDisabled();

        // A pick adds the row, which then waits for its key.
        if ((picker.Draw(AddMoodle, out var picked) || picker.Draw(AddEffect, out picked)) && picked != null && service.Add(picked) is { } row)
            plugin.Hotkeys.Choose(Hotkeys.PopPrefix + row.Id);
    }
}
