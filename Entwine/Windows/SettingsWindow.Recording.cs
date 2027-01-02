using System;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Recording;

namespace Entwine.Windows;

/// <summary> The Recording page: the link to OBS Studio, which films what plays. What is filmed is set in record mode itself. </summary>
internal sealed partial class SettingsWindow
{
    private static readonly string[] ObsSteps =
    [
        "1.  In OBS: Tools, WebSocket Server Settings.", "2.  Tick Enable WebSocket server, and Apply.", "3.  Show Connect Info, and copy the password to here.",
    ];

    private bool showObsPort;
    private string obsPasswordText = string.Empty, obsPortText = string.Empty;
    private bool obsPasswordEditing, obsPortEditing;

    private void DrawRecording()
    {
        var records = plugin.Records;
        records?.SeenInSettings();
        var on = Config.ObsEnabled;
        var state = records?.Link ?? ObsState.Off;
        if (Ui.BeginCard("obslink", on ? Theme.Pink : null))
        {
            if (Ui.SwitchRow("Record with OBS",
                    "OBS Studio is a free app that records your screen. Entwine tells it what to film, on this computer only.", ref on))
            {
                Config.ObsEnabled = on;
                Config.Save();
                if (!on)
                    records?.SwitchedOff();
            }

            if (on)
            {
                switch (state)
                {
                    case ObsState.Connected:
                        Ui.Pill("Connected", Theme.Good, framed: false);
                        ImGui.SameLine(0f, 8f * S);
                        ImGui.TextColored(Theme.Muted, records is { Version.Length: > 0 } ? records.Version : "OBS");
                        break;
                    case ObsState.Password:
                        Status("Password", Theme.Warn, Config.ObsPassword.Length > 0 ? "That is not the one OBS has." : "OBS wants the password it shows.");
                        break;
                    case ObsState.NotRunning:
                        Status("Not found", Theme.Warn, "Start OBS. The first time, do the three things below there.");
                        break;
                    case ObsState.Problem:
                        Status("Problem", Theme.Bad, "Something else answers there. Look at the port below.");
                        break;
                    default:
                        Ui.Pill("Connecting", Theme.Warn, "Looking for OBS.", framed: false);
                        break;
                }

                Ui.RowLine();
                DrawObsPassword();

                // Under the field, so that it stays where it is as they come and go.
                if (state is ObsState.NotRunning or ObsState.Password or ObsState.Problem)
                {
                    for (var i = 0; i < ObsSteps.Length; i++)
                        ImGui.TextColored(Theme.Muted, ObsSteps[i]);
                }
            }
        }

        Ui.EndCard();
        if (on)
            DrawObsKnow();
        if (BeginFold("obsport", FontAwesomeIcon.Link, "OBS port", ref showObsPort))
            DrawObsPort();
        Ui.EndCard();
    }

    private void DrawObsKnow()
    {
        if (Ui.BeginCard("obsknow"))
        {
            Ui.Wrapped(Config is { AdultContent: true, IntimateMode: true, IntimateNewMenu: true } ? "The dot beside the heart on the intimate menu, and the one on the card of the Animations tab, open record mode." : "The dot on the card of the Animations tab opens record mode.", Theme.Muted);
            Ui.Wrapped("The sound is what OBS has under Settings, Audio: also your microphone, if it is on there. Sound you put into a scene of your own is not in the video.", Theme.Muted);
            Ui.Wrapped("Entwine's windows stay out of the picture. Those of other plugins don't: close them, or put them beside the frame.", Theme.Muted);
        }

        Ui.EndCard();
    }

    private void DrawObsPassword()
    {
        if (!obsPasswordEditing)
            obsPasswordText = Config.ObsPassword;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Password");
        Search.Named("Password", "The one OBS shows under Show Connect Info.", row: true);
        ImGui.SameLine(130f * S);
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        ImGui.InputTextWithHint("##obspassword", "Paste it here", ref obsPasswordText, 200, ImGuiInputTextFlags.Password);
        obsPasswordEditing = ImGui.IsItemActive();

        // Also the same one once more: OBS may have taken it over since.
        if (ImGui.IsItemDeactivated())
            plugin.Records?.PasswordTyped();
        if (!ImGui.IsItemDeactivatedAfterEdit())
            return;

        Config.ObsPassword = obsPasswordText.Trim();
        Config.Save();
    }

    private void DrawObsPort()
    {
        Ui.Wrapped("Where OBS listens. Only change it if you changed it there.");
        if (!obsPortEditing)
            obsPortText = Config.ObsPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
        ImGui.SetNextItemWidth(90f * S);
        ImGui.InputTextWithHint("##obsport", "4455", ref obsPortText, 5, ImGuiInputTextFlags.CharsDecimal);
        obsPortEditing = ImGui.IsItemActive();
        if (ImGui.IsItemDeactivatedAfterEdit() && int.TryParse(obsPortText, out var port) && port is > 0 and < 65536)
        {
            Config.ObsPort = port;
            Config.Save();
        }

        ImGui.SameLine();
        if (Ui.Button("Default", FontAwesomeIcon.Undo, tooltip: $"Back to {ObsLink.DefaultPort}."))
        {
            Config.ObsPort = ObsLink.DefaultPort;
            Config.Save();
        }
    }
}
