using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

namespace Entwine.Windows;

/// <summary> What the tooltip at the mouse says on Touch, Body, Intimate, Companions, Dialogs and the options of Animations: what the row under it does, anywhere on that row, or why it does nothing
/// now. The other pages have a small question mark behind what they explain. </summary>
internal static class HelpLine
{
    /// <summary> How long the mouse rests on something before the first tooltip, in seconds, and how soon after one the next comes at once. </summary>
    private const double RestFor = 0.25, NextWithin = 0.4;

    /// <summary> True while a page is drawn whose rows say what they do wherever the mouse is on them: no question marks there. </summary>
    internal static bool On { get; private set; }

    private static string words = string.Empty, more = string.Empty;
    private static bool warns;

    // Since when the mouse is on something, and when a tooltip was last there.
    private static double restsSince = double.NaN, lastThere = double.NegativeInfinity;

    private static string why = string.Empty, soft = string.Empty;
    private static Action? fix;

    private static readonly System.Collections.Generic.Dictionary<(string First, string Second), string> Joined = new();

    /// <summary> For the checks: what there was to say about what is under the mouse, and whether the tooltip was there to say it. </summary>
    internal static string Seen { get; private set; } = string.Empty;
    internal static bool There { get; private set; }

    /// <summary> For the checks only: while not null, every row that does nothing now adds its name and why. </summary>
    internal static System.Collections.Generic.Dictionary<string, string>? GreySeen { get; set; }

    /// <summary> A row of this name is drawn: written down for <see cref="GreySeen"/> when it does nothing now. </summary>
    internal static void Named(string label)
    {
        if (GreySeen != null && why.Length > 0)
            GreySeen[label] = why;
    }

    /// <summary> A page whose rows say what they do begins. </summary>
    internal static void Begin()
    {
        On = true;
        (words, more, warns) = (string.Empty, string.Empty, false);
    }

    internal static void End() => On = false;

    /// <summary> Everything as before a page is drawn, whatever happened in the middle of one. </summary>
    internal static void Forget() => (On, why, soft, fix) = (false, string.Empty, string.Empty, null);

    /// <summary> What a tooltip says: with a reason why nothing here works now that goes before it. </summary>
    internal static void Tip(string text) => Say(why.Length > 0 ? why : text, warn: why.Length > 0);

    // The frame in which a tooltip said why something does nothing.
    private static int whyAt = -1;

    /// <summary> What a tooltip says on the other pages: first why nothing here works now, and only in a second one in the same frame what it does. </summary>
    internal static bool SaysWhy(out string reason)
    {
        reason = why;
        if (why.Length == 0 || whyAt == ImGui.GetFrameCount())
            return false;

        whyAt = ImGui.GetFrameCount();
        return true;
    }

    /// <summary> What the tooltip will say; said last wins. </summary>
    internal static void Say(string text, bool warn = false) => (words, warns) = Ui.Unseen ? (words, warns) : (text, warn);

    /// <summary> Something to add to what is said already, such as how a slider goes back to usual. </summary>
    internal static void Add(string text) => more = Ui.Unseen ? more : more.Length == 0 ? text : Join(more, text);

    private static string Join(string first, string second)
    {
        if (Joined.TryGetValue((first, second), out var both))
            return both;

        if (Joined.Count > 128)
            Joined.Clear();
        return Joined[(first, second)] = $"{first} {second}";
    }

    /// <summary> The rows drawn until <see cref="Works"/> do nothing right now, for this reason; a click on one does <paramref name="go"/>. An empty reason: they do work. </summary>
    internal static void Because(string reason, Action? go = null)
    {
        (why, fix) = (reason, go);
        ImGui.BeginDisabled(reason.Length > 0);
    }

    /// <summary> Ends <see cref="Because"/>. </summary>
    internal static void Works()
    {
        ImGui.EndDisabled();
        (why, fix) = (string.Empty, null);
    }

    /// <summary> The rows drawn until it is said again with nothing are left out by the role, but can still be set. </summary>
    internal static void Kept(string reason) => soft = reason;

    /// <summary> A row of settings begins here: with the mouse anywhere on it the tooltip says what it does, or why it does nothing now. </summary>
    internal static void Row(Vector2 min, Vector2 max, string description)
    {
        if (Ui.Unseen || !On && why.Length == 0 && soft.Length == 0)
            return;

        if (!ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) || !ImGui.IsMouseHoveringRect(min, max))
            return;

        if (why.Length > 0)
        {
            if (On)
                Say(why, warn: true);
            else
                Ui.Tooltip(why);
            if (fix is not { } go)
                return;

            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                go();
            return;
        }

        if (!On)
        {
            Ui.Tooltip(soft);
            return;
        }

        Say(soft.Length == 0 ? description : description.Length == 0 ? soft : Join(soft, description));
    }

    /// <summary> After a page: the tooltip, once the mouse has rested a moment, and never while a button is down, as it would lie over what is dragged. </summary>
    internal static void Draw()
    {
        var now = ImGui.GetTime();
        Seen = words.Length == 0 ? more : more.Length == 0 ? words : Join(words, more);
        There = false;
        if (Seen.Length == 0 || ImGui.IsMouseDown(ImGuiMouseButton.Left) || ImGui.IsMouseDown(ImGuiMouseButton.Right))
        {
            restsSince = double.NaN;
            return;
        }

        if (double.IsNaN(restsSince))
            restsSince = now;
        if (now - restsSince < RestFor && now - lastThere > NextWithin)
            return;

        (There, lastThere) = (true, now);
        Ui.TooltipAtMouse(words, more, string.Empty, warns ? Theme.Warn : null);
    }
}
