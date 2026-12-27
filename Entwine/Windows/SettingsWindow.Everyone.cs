using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary> The stage Everyone on the Pairs page: what is said before it is picked for the first time, its switch for adult content, and who near the user is paired through it. </summary>
internal sealed partial class SettingsWindow
{
    internal const string EveryoneAdultTitle = "Adult content with Everyone";
    private const string EveryoneAdultHelp = "People you don't know can see and touch what you allow, and you them. Only with those who have this on too.";

    /// <summary> Everyone was picked for the first time, and the question before it is on screen. </summary>
    private bool everyoneAsks;

    private int everyonePage;
    private readonly Dictionary<string, (long Came, int Frame)> everyoneCame = new(StringComparer.Ordinal);

    /// <summary> For the offline checks: what of this was drawn last. </summary>
    internal static (bool Asks, bool Switch, string Line, List<(string Name, string Pill)> Rows) EveryoneSeen = (false, false, string.Empty, []);

    /// <summary> Before Everyone is picked for the first time: what it means, in two lines, and the two answers. </summary>
    private void DrawEveryoneAsk(PairService pairing)
    {
        Ui.Wrapped("Pair with everyone near you?", Theme.Text);
        Ui.Wrapped("Whoever near you picked this too sees your setup, companions and dances, without a question. Nobody checks who is who, and anyone who knows your name can look up that you use Entwine: see it as public.");
        if (Ui.Button("Turn on", FontAwesomeIcon.Globe, primary: true))
            TurnOnEveryone(pairing);
        ImGui.SameLine();
        if (Ui.Button("Not now"))
            everyoneAsks = false;
    }

    private void TurnOnEveryone(PairService pairing)
    {
        everyoneAsks = false;
        Config.EveryoneKnown = true;
        pairing.SetStage(PairStage.Everyone);
        plugin.Deformer.Refresh();
    }

    /// <summary> Under the stage: whether light pairs see and do what is for adults. Not there with adult content off. </summary>
    private void DrawEveryoneAdult()
    {
        if (!Config.AdultContent)
            return;

        var on = Config.EveryoneAdult;
        if (!Ui.SwitchRow(EveryoneAdultTitle, EveryoneAdultHelp, ref on))
            return;

        Config.EveryoneAdult = on;
        Config.Save();
    }

    /// <summary> Why nobody is paired through it right now, or that nobody is there. </summary>
    private string EveryoneLine(PairService pairing)
        => pairing.EveryoneFits == false ? "This mailbox can't do that yet."
            : Config.Paused.Length > 0 ? $"Waits while you're {Config.Paused}."
            : pairing.EveryoneTaken ? "Your name is in use by Entwine on another computer, so nobody finds you here."
            : pairing.Identity.Length == 0 ? "Log in with a character first."
            : "Nobody near you is on Everyone right now.";

    /// <summary> Who near the user is paired through Everyone, the nearest first, and who is kept away from it. </summary>
    private void DrawEveryone(PairService pairing)
    {
        EveryoneSeen.Rows.Clear();
        EveryoneSeen.Line = string.Empty;
        if (Config.Stage != PairStage.Everyone)
            return;

        if (!Ui.BeginCard("everyone", null, "pairs-everyone"))
        {
            Ui.EndCard();
            return;
        }

        var lights = pairing.LightsHere;
        Ui.CardTitle(FontAwesomeIcon.Globe, lights.Count == 0 ? "Near you through Everyone" : $"Near you through Everyone ({lights.Count})",
            "Paired without a question, for as long as you're near each other. They don't count toward your pairs.");
        if (lights.Count == 0)
        {
            EveryoneSeen.Line = EveryoneLine(pairing);
            Ui.Wrapped(EveryoneSeen.Line);
        }

        var frame = ImGui.GetFrameCount();
        var (from, to) = Ui.PageOf(ref everyonePage, lights.Count, PairsPerPage);
        for (var i = from; i < to; i++)
        {
            Ui.RowLine();
            DrawEveryoneRow(pairing, lights[i].Link, lights[i].Grown, i, frame);
        }

        if (lights.Count > PairsPerPage)
        {
            Ui.RowLine();
            Ui.Pager(ref everyonePage, lights.Count, PairsPerPage);
        }

        // Whoever left slides in anew when they are back.
        if (everyoneCame.Count > lights.Count)
        {
            foreach (var who in new List<string>(everyoneCame.Keys))
            {
                if (!lights.Exists(light => light.Link.Identity == who))
                    everyoneCame.Remove(who);
            }
        }

        if ((Config.EveryoneSkip ?? []).Count is > 0 and var kept)
            DrawKeptAway(kept, lineFirst: true, "You kept them away from Everyone.", "Everyone may pair you with them again.", pairing.LetBackLights);
        Ui.EndCard();
    }

    private void DrawEveryoneRow(PairService pairing, PairLink link, bool grown, int index, int frame)
    {
        // A new one slides in from the left and comes up on the way.
        var tick = Environment.TickCount64;
        if (!everyoneCame.TryGetValue(link.Identity, out var came))
            came = (tick, frame);
        everyoneCame[link.Identity] = (came.Came, frame);
        var shown = 1f - MathF.Pow(1f - Math.Clamp((tick - came.Came) / 350f, 0f, 1f), 3f);

        ImGui.PushID(2000 + index);
        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * MathF.Max(shown, 0.05f));
        var list = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight());
        var breath = 0.5f + 0.5f * MathF.Sin((float)(ImGui.GetTime() * Math.PI * 0.6));
        if (grown)
            Ui.RowGlow(list, min - new Vector2(4f * S, 2f * S), min + size + new Vector2(4f * S, 2f * S), Theme.Pink, 0.14f + 0.06f * breath);

        ImGui.SetCursorPosX(ImGui.GetCursorPosX() - 18f * S * (1f - shown));
        Ui.Dot(grown ? Theme.Pink : Theme.Blue);
        ImGui.SameLine(0f, 7f * S);

        var status = pairing.StatusOf(link);
        var (pill, colour, tip) = grown ? ("18+", Theme.Pink, "You both have adult content on with Everyone.")
            : !string.IsNullOrEmpty(status.Received) ? ("Ready", Theme.Blue, "Their setup is here.")
            : ("Nearby", Theme.Muted, pairing.IsSilent(link.Identity) ? "Nothing of theirs comes. Maybe you are still on their list of pairs: then let them remove you there." : "Their setup is on its way.");

        const string label = "Pair for real";
        var bin = ImGui.GetFrameHeight();
        var gap = 8f * S;
        var pillWidth = Ui.PillWidth(pill);
        var right = ImGui.GetContentRegionMax().X;
        var wide = Ui.ButtonWidth(label, FontAwesomeIcon.Link);

        // With little room the button is its icon alone, so the name stays readable.
        var roomy = right - ImGui.GetCursorPosX() - ImGui.CalcTextSize(link.Name).X - wide - bin - pillWidth - gap * 4f > 0f;
        var ask = roomy ? wide : bin;
        var room = right - bin - ask - pillWidth - gap * 3f - ImGui.GetCursorPosX();
        ImGui.AlignTextToFramePadding();
        var name = Ui.Fit(link.Name, room);
        ImGui.TextUnformatted(name);
        if (link.World.Length > 0 && room > ImGui.CalcTextSize(name).X + ImGui.CalcTextSize(link.World).X + 6f * S)
        {
            ImGui.SameLine(0f, 6f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Faint, link.World);
        }

        ImGui.SameLine(right - bin - ask - pillWidth - gap * 2f);
        Ui.Pill(pill, colour, tip);
        EveryoneSeen.Rows.Add((link.Name, pill));

        ImGui.SameLine(right - bin - ask - gap);
        var why = string.Empty;
        var can = pairing.SeenHere(link.Identity) is { } seen && pairing.CanAsk(seen, out why);
        var words = can ? $"Sends {link.Name} a pair request. Then you stay paired, and everything you allow your pairs goes." : why;
        ImGui.BeginDisabled(!can);
        if ((roomy ? Ui.Button(label, FontAwesomeIcon.Link, tooltip: words) : Ui.IconButton("##real", FontAwesomeIcon.Link, words)) && pairing.SeenHere(link.Identity) is { } them)
            plugin.Prompts.Ask(them);
        ImGui.EndDisabled();

        ImGui.SameLine(right - bin);
        if (Ui.IconButton("##away", FontAwesomeIcon.TrashAlt, $"Keep {link.Name} away. You can let them back below."))
            pairing.KeepAwayLight(link.Identity);
        ImGui.PopStyleVar();
        ImGui.PopID();
    }
}
