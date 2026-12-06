using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Toys;

namespace Entwine.Windows;

/// <summary>
/// The Toys page: the link to Intiface Central, a way to stop everything at once, and how each toy is driven.
/// Only shown with adult content on.
/// </summary>
internal sealed partial class SettingsWindow
{
    // In the order of the ToySource and ToyCurve values.
    private static readonly string[] SourceChoices = ["Everything", "Being entered", "Entering", "Being touched", "Holding hands", "Being hugged", "Being grabbed", "Being slapped or patted"];
    private static readonly string[] CurveChoices = ["Gently", "Evenly", "Quickly"];

    private bool showToyAddress;
    private string toyAddressText = string.Empty;
    private bool toyAddressEditing;

    private void DrawToys()
    {
        var toys = plugin.Toys;
        var link = toys.Link;
        var on = Config.ToysEnabled;

        if (Ui.BeginCard("toylink", on ? Theme.Pink : null))
        {
            if (Ui.SwitchRow("Connect to Intiface Central",
                    "Intiface Central is a free app that talks to toys. Entwine connects only to it, on this computer, never to anything else. Your toys follow what your own character feels; nobody can control anyone else's toy, and a pair's toys follow the same moment because each of you sees the same scene.",
                    ref on))
            {
                Config.ToysEnabled = on;
                Config.Save();
                if (!on)
                    link.Stop();
            }

            switch (link.State)
            {
                case ToyState.Off:
                    break;
                case ToyState.Connecting:
                    Ui.Pill("Connecting", Theme.Warn, "Looking for Intiface Central.", framed: false);
                    break;
                case ToyState.Connected:
                    var count = link.Devices.Count;
                    Ui.Pill("Connected", Theme.Good, framed: false);
                    ImGui.SameLine(0f, 8f * S);
                    ImGui.TextColored(Theme.Muted, count == 0 ? "No toy yet" : Words.Count(count, "toy"));
                    if (toys.Paused.Length > 0)
                    {
                        ImGui.SameLine(0f, 8f * S);
                        Ui.Pill("Paused", Theme.Muted, $"Every toy is still: {toys.Paused}.", framed: false);
                    }

                    break;
                case ToyState.NotRunning:
                    Status("Not running", Theme.Warn, "Start Intiface Central and press Start Server. Entwine keeps trying.");
                    break;
                default:
                    Status("Problem", Theme.Bad, link.Problem.Length > 0 ? link.Problem : "Intiface Central answered strangely.");
                    break;
            }
        }

        Ui.EndCard();

        if (Ui.BeginCard("toystop"))
        {
            // The way out, big and always in the same place.
            ImGui.PushStyleColor(ImGuiCol.Text, Theme.Text);
            if (Ui.Button("Stop all toys", FontAwesomeIcon.StopCircle, primary: true, width: ImGui.GetContentRegionAvail().X,
                    tooltip: "Stops every toy at once and switches the link off. In chat: /entwine toys stop."))
                toys.StopEverything();
            ImGui.PopStyleColor();

            Ui.RowLine();
            var most = Config.ToyMost * 100f;
            if (Ui.SliderRow("Strongest any toy runs", "A ceiling for every toy, whatever its own settings say.", ref most, 5f, 100f, "%.0f %%", out var letGo))
                Config.ToyMost = most / 100f;
            if (letGo)
                Config.Save();

            var pause = Config.ToysPauseInCombat;
            if (Ui.SwitchRow("Still in combat", "Every toy stays still while you are in combat.", ref pause))
            {
                Config.ToysPauseInCombat = pause;
                Config.Save();
            }
        }

        Ui.EndCard();

        if (link.State == ToyState.Connected)
        {
            var devices = link.Devices;
            if (devices.Count == 0)
            {
                if (Ui.BeginCard("notoys"))
                    Ui.Wrapped("Switch your toy on: Entwine asks Intiface Central to look for it. It shows here once found.");
                Ui.EndCard();
            }

            foreach (var device in devices)
                DrawToy(toys, device);
        }

        DrawToyAddress();
    }

    private void DrawToy(ToyService toys, ToyDevice device)
    {
        var setting = toys.SettingFor(device.Name);
        ImGui.PushID($"toy{device.Index}");
        if (Ui.BeginCard("toy", setting.Enabled ? Theme.Pink : null))
        {
            var enabled = setting.Enabled;
            if (Ui.SwitchRow(device.Name, $"{Words.Count(device.Motors.Length, "motor")} that Entwine drives.", ref enabled))
            {
                setting.Enabled = enabled;
                Config.Save();
            }

            // How strongly it runs right now.
            Ui.LinkBar(toys.Link.LastSent(device.Index), ImGui.GetContentRegionAvail().X, $"{toys.Link.LastSent(device.Index) * 100f:F0} %");

            if (setting.Enabled)
            {
                var source = (int)setting.Source;
                if (Ui.ChoiceRow("Follows", "What makes it run. Everything takes the strongest, with holding and hugs counting for less; a slap is a short pulse as strong as it was hard, a hand that has taken hold a steady level.", ref source, SourceChoices))
                {
                    setting.Source = (ToySource)source;
                    Config.Save();
                }

                var min = setting.Min * 100f;
                if (Ui.SliderRow("Starts at", "How strongly it runs as soon as anything is felt.", ref min, 0f, 100f, "%.0f %%", out var minDone))
                {
                    setting.Min = min / 100f;
                    setting.Max = MathF.Max(setting.Max, setting.Min);
                }

                var max = setting.Max * 100f;
                if (Ui.SliderRow("At most", "How strongly it runs at the most. The ceiling above still holds.", ref max, 0f, 100f, "%.0f %%", out var maxDone))
                {
                    setting.Max = max / 100f;
                    setting.Min = MathF.Min(setting.Min, setting.Max);
                }

                if (minDone || maxDone)
                    Config.Save();

                var curve = (int)setting.Curve;
                if (Ui.ChoiceRow("Rises", "How the strength rises with what is felt.", ref curve, CurveChoices))
                {
                    setting.Curve = (ToyCurve)curve;
                    Config.Save();
                }

                var movement = setting.FollowMovement;
                if (Ui.SwitchRow("Follows movement too", "Rises with movement as well as with how deep: a thrust is felt more than holding still.", ref movement))
                {
                    setting.FollowMovement = movement;
                    Config.Save();
                }

                ImGui.BeginDisabled(toys.Paused.Length > 0);
                if (Ui.Button("Try it", FontAwesomeIcon.Play, tooltip: "Runs it gently for a second, to see which toy this is, never above the ceiling."))
                    toys.Try(device.Index);
                ImGui.EndDisabled();
            }
        }

        Ui.EndCard();
        ImGui.PopID();
    }

    private void DrawToyAddress()
    {
        if (BeginFold("toyaddress", FontAwesomeIcon.Link, "Address", ref showToyAddress))
        {
            Ui.Wrapped("Where Intiface Central listens. Leave it as it is unless you changed the port in Intiface Central.");
            if (!toyAddressEditing)
                toyAddressText = Config.ToyAddress;

            var reset = "Default";
            ImGui.SetNextItemWidth(MathF.Max(120f * S, ImGui.GetContentRegionAvail().X - Ui.ButtonWidth(reset, FontAwesomeIcon.Undo) - ImGui.GetStyle().ItemSpacing.X));
            ImGui.InputTextWithHint("##toyaddress", ToyLink.DefaultAddress, ref toyAddressText, 100);
            toyAddressEditing = ImGui.IsItemActive();
            if (ImGui.IsItemDeactivatedAfterEdit())
                SetToyAddress(toyAddressText);

            ImGui.SameLine();
            if (Ui.Button(reset, FontAwesomeIcon.Undo, tooltip: "Back to " + ToyLink.DefaultAddress + "."))
                SetToyAddress(ToyLink.DefaultAddress);

            if (!ToyLink.TryParse(toyAddressText, out _))
                Ui.Wrapped("That is not an address on this computer. It has to look like " + ToyLink.DefaultAddress + ".", Theme.Bad);
        }

        Ui.EndCard();
    }

    private void SetToyAddress(string text)
    {
        text = (text ?? string.Empty).Trim();
        if (!ToyLink.TryParse(text, out _))
            return;

        toyAddressText = text;
        if (Config.ToyAddress == text)
            return;

        Config.ToyAddress = text;
        Config.Save();
    }
}
