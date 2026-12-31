using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> What the user holds inside, on Overview: one button on their own line, and the small list it opens with the plugs and Push out. </summary>
internal sealed partial class MainWindow
{
    private const string HeldPopup = "held-list";

    /// <summary> What the button says: the word alone, or with how many loads. As wide as the widest of these, so nothing beside it moves. </summary>
    private static readonly string[] PlugLabels = ["Plug", "Plug 1", "Plug 2", "Plug 3", "Plug 4", "Plug 5", "Plug 6", "Plug 7", "Plug 8", "Plug 9", "Plug 10"];

    private static readonly string[] HeldNames = ["Vagina", "Anus"];

    private const string PlugTip = "Keeps in what fills you. Click for the plug and Push out.";

    /// <summary> The same with little room: only the number beside the sign, and only the sign while there is none. </summary>
    private static readonly string[] SlimLabels = ["", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10"];

    /// <summary> How wide it is: 0 with the word, 1 with only the number, 2 with only its sign. </summary>
    private static float HeldChipWidth(int slim) => OwnChipWidth(slim switch { 0 => PlugLabels[^1], 1 => SlimLabels[^1], _ => string.Empty }, FontAwesomeIcon.Tint);

    /// <summary> There is something to hold it in: adult content and cum on, for a body that takes part and has one of the two switched on. </summary>
    private bool HeldShows(SceneMember? own)
        => Config is { AdultContent: true, CumEnabled: true } && own is { Runtime.NoAdult: false } && plugin.Cum is { } cum && (cum.OwnOpen(0) || cum.OwnOpen(1));

    /// <summary> How much the user holds in all, in loads. </summary>
    private float HeldLoads() => plugin.Cum is { } cum ? cum.OwnNow(0).Loads + cum.OwnNow(1).Loads : 0f;

    private void DrawHeldChip(int slim, OverviewSeen? seen)
    {
        var cum = plugin.Cum!;
        var loads = HeldLoads();
        var on = loads > 0f || cum.OwnNow(0).Plug || cum.OwnNow(1).Plug;
        var keptOut = cum.OwnKeptOut;
        var label = slim == 2 ? string.Empty : (slim == 1 ? SlimLabels : PlugLabels)[HeldWords.Rounded(loads)];
        var tip = keptOut ? CumService.KeptOutWords : loads > 0f ? phrases.Get(140, HeldWords.You(loads), string.Empty, static (a, _) => $"{a} Click for the plug and Push out.") : PlugTip;
        if (OwnChip(label, FontAwesomeIcon.Tint, on, tip, seen, may: !keptOut, HeldChipWidth(slim), "held") && !keptOut)
            ImGui.OpenPopup(HeldPopup);
    }

    /// <summary> The list: for each opening how much, what it does and its plug; then Push out; then what others near hold. </summary>
    private void DrawHeldList(CumService cum, OverviewSeen? seen)
    {
        if (!ImGui.BeginPopup(HeldPopup))
            return;

        if (cum.OwnKeptOut)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }

        var scale = Theme.Scale;
        var (left, wide) = (ImGui.GetCursorPosX(), 330f * scale);
        ImGui.TextColored(Theme.Muted, "What you hold");
        ImGui.SameLine(left + wide - (Ui.SwitchSize.X + ImGui.CalcTextSize("Plug").X) * 0.5f);
        ImGui.TextColored(Theme.Muted, "Plug");

        for (var o = 0; o < CumHeld.Openings; o++)
        {
            if (!cum.OwnOpen(o))
                continue;

            var now = cum.OwnNow(o);
            var words = HeldLine(now);
            HeldRow(HeldNames[o], words, now.Loads, left);
            ImGui.SameLine(left + wide - Ui.SwitchSize.X);
            var plug = now.Plug;
            ImGui.PushID(o);
            ImGui.BeginDisabled(!cum.On);
            if (Ui.Switch("plug", ref plug) && cum.On)
                cum.Plug(o, plug);
            ImGui.EndDisabled();
            ImGui.PopID();
            if (ImGui.IsItemHovered())
                Ui.Tooltip(now.Plug ? "In: it stays until you take it out, or somebody goes in." : "Out. In, it keeps in what fills you, also once they are out.");
            seen?.HeldRows.Add((HeldNames[o], words, now.Plug, Middle()));
        }

        ImGui.Spacing();
        var may = cum.MayPushHeld(out var why);
        ImGui.BeginDisabled(!may);
        if (Ui.Button("Push out", FontAwesomeIcon.AngleDoubleDown, primary: may, tooltip: may ? "Lets out what you hold. A plug comes out with it." : why) && may)
            cum.PushOut();
        ImGui.EndDisabled();
        if (seen != null)
            (seen.PushAt, seen.PushMay, seen.PushWhy) = (Middle(), may, why);

        // Others last: they come and go, and nothing is under them that could move.
        var any = false;
        foreach (var other in plugin.Deformer.Scene)
        {
            if (!other.Present || other.Runtime is not { NoAdult: false, IsLocal: false, KeptOut: KeptOut.No })
                continue;

            var key = CumService.KeyOf(other.Name);
            var (one, two) = (cum.Held.Of(key, 0), cum.Held.Of(key, 1));
            if (one.Loads + two.Loads <= 0f || one.Is == HeldIs.Waits || two.Is == HeldIs.Waits)
                continue;

            if (!any)
                ImGui.Separator();
            any = true;
            var words = HeldLine(Both(one, two));
            HeldRow(First(other.Name), words, one.Loads + two.Loads, left);
            seen?.HeldOthers.Add((First(other.Name), words));
        }

        ImGui.EndPopup();
    }

    /// <summary> Two openings in one: how much in all, and what they do where that is true of both. </summary>
    private static HeldNow Both(in HeldNow one, in HeldNow two)
    {
        if (one.Loads <= 0f || two.Loads <= 0f)
            return one.Loads > 0f ? one : two;
        return new HeldNow(one.Is == two.Is ? one.Is : HeldIs.Empty, one.Loads + two.Loads, one.Plug && two.Plug, MathF.Max(one.Left, two.Left));
    }

    private string HeldLine(in HeldNow now) => phrases.Get(141, HeldWords.Of(now.Loads), HeldWords.Does(now), static (a, b) => b.Length > 0 ? $"{a}, {b}" : a);

    /// <summary> A name, a bar of how full it is, and the words, each at its own place in every row. </summary>
    private static void HeldRow(string name, string words, float loads, float left)
    {
        var scale = Theme.Scale;
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(Ui.Fit(name, 66f * scale));
        ImGui.SameLine(left + 72f * scale);
        var y = ImGui.GetCursorPosY();
        ImGui.SetCursorPosY(y + (ImGui.GetFrameHeight() - 6f * scale) * 0.5f);
        Ui.LinkBar(loads / CumHeld.Room, 50f * scale);
        ImGui.SameLine(left + 130f * scale);
        ImGui.SetCursorPosY(y);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(loads > 0f ? Theme.Lilac : Theme.Faint, words);
    }
}
