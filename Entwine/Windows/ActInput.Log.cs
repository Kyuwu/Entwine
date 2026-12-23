using System;
using System.Text;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> What the log is told of presses on things: what was under the mouse, which limb goes there and why the others do not; and why a press came to nothing. Never where in the world. </summary>
internal sealed partial class ActInput
{
    /// <summary> For so many frames a button that went down may still turn out to be a press of Entwine's: ImGui hears of a click a frame or two later. </summary>
    private const int TakenWithin = 3;

    /// <summary> The buttons as they were last frame; and a press nothing has taken yet: its line and the frame it came in. </summary>
    private bool leftWas = true, rightWas = true;
    private string? untaken;
    private int untakenFrame;

    private static string ButtonName(ImGuiMouseButton button) => button == ImGuiMouseButton.Right ? "right button" : "left button";

    /// <summary> A thing under the mouse, and for every limb a click may use whether it gets there. With the scene's gate held. </summary>
    private string ThingWords(in ThingHit hit, ImGuiMouseButton button)
    {
        var me = mine!.Runtime;
        var words = new StringBuilder(320);
        words.Append(ButtonName(button)).Append(" on a ").Append(hit.Spot.Kind).Append(" (").Append(hit.Spot.Material == 0 ? "a box round furniture" : "the game's collision").Append(", ")
            .Append(LinkEngine.SpotWords(me, hit.Aimed, hit.Spot.Normal)).Append("); clicks use ").Append(Plugin.LimbWord(plugin.Configuration.TouchWith)).Append('.');
        foreach (var limb in me.Limbs)
        {
            if (!(limb.Foot || limb.Standard) || (limb.Foot != hit.Feet && plugin.Configuration.TouchWith != Configuration.TouchAuto))
                continue;

            // The set that goes has found each limb its own spot, maybe nearer; the other one is asked at the spot as pointed at.
            var (spot, own) = (limb.Foot != hit.Feet ? hit.Spot : limb.IsRight ? hit.RightSpot : hit.LeftSpot, limb.Foot == hit.Feet);
            var why = own ? limb.IsRight ? hit.RightWhy : hit.LeftWhy : LinkEngine.ThingWhyNot(limb, hit.Aimed, spot.Normal, 1f, alone: hit.Both, wall: spot.Wall);
            var nearer = own ? System.Numerics.Vector3.Distance(spot.Point, hit.Aimed) : 0f;
            words.Append(' ').Append(limb.Setup.Name).Append(": ").Append(why ?? "gets there").Append(why == null && nearer > 0.01f ? FormattableString.Invariant($", {nearer * 100f:F0} cm nearer") : string.Empty)
                .Append(" (").Append(LinkEngine.LimbWords(limb, hit.Aimed)).Append(").");
        }

        return words.ToString();
    }

    /// <summary> A press on a thing is over and no limb went there: the log hears why. </summary>
    private void SayNothingCame(Press ended, double held)
    {
        if (ended is { Thing: true, Holding: false, Picked: false })
            FileLog.Write(held <= Gesture.TapWithin
                ? FormattableString.Invariant($"touch: let go after {held:F2} s, which does nothing on a thing: a hold takes {Gesture.TapWithin:F1} s")
                : FormattableString.Invariant($"touch: held for {held:F1} s and put nowhere ({ended.MissWhy ?? "nothing under the mouse"})"));
    }

    /// <summary> At the end of every frame with the touch key held: a button that goes down and that nothing of Entwine's takes has a line too, with why. ImGui may never hear of such a
    /// click, as it is the game's, so the button itself is looked at. </summary>
    private void WatchPress()
    {
        var frame = ImGui.GetFrameCount();
        if (untaken != null && press != null)
        {
            untaken = null;
        }
        else if (untaken != null && frame - untakenFrame >= TakenWithin)
        {
            FileLog.Write($"touch: {untaken}");
            untaken = null;
        }

        if (WorldSource != null || !ThingKey())
        {
            (leftWas, rightWas) = (true, true);
            return;
        }

        var (left, right) = (Hotkeys.ButtonHeld(right: false), Hotkeys.ButtonHeld(right: true));
        var button = left && !leftWas ? ImGuiMouseButton.Left : right && !rightWas ? ImGuiMouseButton.Right : (ImGuiMouseButton?)null;
        (leftWas, rightWas) = (left, right);
        if (button is not { } went || press != null || untaken != null)
            return;

        lock (plugin.Deformer.Gate)
            untaken = UntakenWords(went);
        untakenFrame = frame;
    }

    /// <summary> Why a press with the touch key held came to nothing, by what the mouse found this frame. With the scene's gate held. </summary>
    private string UntakenWords(ImGuiMouseButton button)
    {
        var name = ButtonName(button);
        var config = plugin.Configuration;
        var off = HandsOff() ? "every hand is switched off" : !config.Enabled ? "Entwine is off" : plugin.Placer.Active ? "a hand is being put on a place"
            : Plugin.Condition[ConditionFlag.InCombat] ? "you are in combat" : Typing() ? "you are typing" : mine == null ? "your body is not read" : null;
        if (off != null)
            return $"{name}, not taken: {off}";

        var skin = overPat.Found ? overPat : overHold;
        if (skin.Found)
            return $"{name}, not taken: on {Whose(skin.Body.Own ? null : skin.Body.Owner.Name, skin.Spot.Setup.Name)}, {(skin.InReach ? "in reach, but the click went to the game" : "out of reach")}";
        if (overThing.Found)
            return $"{ThingWords(overThing, button)} Not taken: {(overThing.InReach ? "the click went to the game" : "no limb gets there")}";
        return $"{name}, not taken: {(ImGui.GetTime() - skinEndedAt < SkinGuard ? "a press on skin has only just ended" : GameWindowUnder() ? "a window of the game lies there" : !catcherTook && ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow) ? "a window lies there" : "no thing near enough under the mouse, or a body before it")}";
    }
}
