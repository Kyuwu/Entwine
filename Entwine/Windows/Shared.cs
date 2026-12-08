using System;
using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Entwine.Bones;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Entwine.Windows;

/// <summary> Things said, and judged, the same way in every window. </summary>
internal static class Words
{
    /// <summary> How long ago something happened, in plain words. </summary>
    public static string Ago(long tickCount)
    {
        var seconds = Math.Max(0, (Environment.TickCount64 - tickCount) / 1000);
        if (seconds < 5)
            return "just now";
        if (seconds < 90)
            return $"{seconds} seconds ago";
        return seconds < 5400 ? $"{Count((int)(seconds / 60), "minute")} ago" : $"{Count((int)(seconds / 3600), "hour")} ago";
    }

    public static string Count(int number, string what) => number == 1 ? $"1 {what}" : $"{number} {what}s";

    /// <summary> What a setup holds, in a few words. </summary>
    /// <param name="adult"> Adult content is on; off, plugs and sockets are not counted, as they are not there. </param>
    public static string Summary(CharacterSetup setup, bool adult)
    {
        var plugs = 0;
        var sockets = 0;
        var hands = 0;
        foreach (var plug in adult ? setup.Plugs ?? [] : [])
            plugs += plug.Enabled ? 1 : 0;
        foreach (var socket in adult ? setup.Sockets ?? [] : [])
            sockets += socket.Enabled ? 1 : 0;
        foreach (var hand in setup.Hands ?? [])
            hands += hand.Enabled ? 1 : 0;

        if (plugs + sockets + hands == 0)
            return "every part is off";

        return adult ? $"{Count(plugs, "plug")}, {Count(sockets, "socket")}, {Count(hands, "hand")}" : Count(hands, "hand");
    }

    public static string NameOf(SocketSetup socket)
        => socket.Name.Length > 0 ? socket.Name : BoneNames.PlainName(socket.Bone) ?? socket.Bone;

    public static string NameOf(PlugSetup plug) => plug.Name.Length > 0 ? plug.Name : "Plug";

    /// <summary> Somebody else's socket, named so it is clear whose it is. </summary>
    public static string SocketLabel(SocketState socket) => $"{socket.Owner.Label}'s {NameOf(socket.Setup).ToLowerInvariant()}";

    public static string HandLabel(HandState hand) => $"{hand.Owner.Label}'s {hand.Setup.Name.ToLowerInvariant()}";

    // What a part is doing. The top of the main window, the Scene tab and the list of parts all judge it here, so
    // they never disagree.

    /// <summary> The plug bends toward a socket, strongly enough to show. </summary>
    public static bool IsLinked(PlugState plug) => plug.Found && plug.Target != null && plug.Solved && plug.Weight > 0.01f;

    /// <summary> The plug's tip is past the socket's entrance. </summary>
    public static bool IsInside(PlugState plug) => plug.Depth > 0.0005f;

    /// <summary> The hand holds another hand, strongly enough to show. </summary>
    public static bool IsHolding(HandState hand) => hand.Found && hand.Partner != null && hand.Weight > 0.01f;

    /// <summary> A hand rests on a spot on another character. </summary>
    public static bool IsTouching(HandState hand) => hand.Found && hand.Spot != null && hand.Weight > 0.01f;

    /// <summary> One of the game's hands goes round somebody in a hug, as the link engine moved it this frame. </summary>
    public static bool IsHugging(HandState hand) => hand.Use == HandUse.Hug;

    /// <summary> Somebody else's spot, named so it is clear whose it is: "Mira's left side of the waist". </summary>
    public static string SpotLabel(SpotState spot) => $"{spot.Owner.Label}'s {spot.Setup.Name.ToLowerInvariant()}";

    /// <summary> A plug is in the socket far enough for it to react. </summary>
    public static bool IsReacting(SocketState socket) => socket.Occupant != null && socket.Amount > 0.001f;

    /// <summary> A linked plug: in the socket, or reaching for it while still outside. </summary>
    public static string Linked(PlugState plug)
    {
        var target = plug.Target;
        if (target == null)
            return string.Empty;

        return IsInside(plug) ? $"in {SocketLabel(target)}" : $"reaching for {SocketLabel(target)}";
    }

    public static string Holding(HandState hand) => hand.Partner is { } partner ? $"holding {HandLabel(partner)}" : string.Empty;

    public static string ReactingTo(SocketState socket) => socket.Occupant is { } plug ? $"reacting to {plug.Owner.Label}" : string.Empty;
}

/// <summary> Choosing a character from the game. </summary>
internal static class Pick
{
    public static IGameObject? Target()
        => Plugin.ClientState.IsGPosing ? Plugin.Targets.GPoseTarget ?? Plugin.Targets.Target : Plugin.Targets.Target;

    public static unsafe bool HasCharacterModel(IGameObject? actor)
    {
        if (actor == null)
            return false;

        var native = (GameObject*)actor.Address;
        if (native == null)
            return false;

        var draw = native->DrawObject;
        return draw != null && draw->GetObjectType() == ObjectType.CharacterBase;
    }

    /// <summary>
    /// The entries of a menu that chooses a character: the target, the user's own character, or anybody nearby.
    /// Call between BeginPopup and EndPopup. Returns the character chosen this frame, if any.
    /// </summary>
    public static IGameObject? Menu()
    {
        IGameObject? picked = null;
        var target = Target();
        var targetName = HasCharacterModel(target) ? target!.Name.TextValue : string.Empty;

        ImGui.BeginDisabled(targetName.Length == 0);
        if (ImGui.MenuItem(targetName.Length > 0 ? $"My target: {targetName}" : "My target (nobody targeted)"))
            picked = target;
        ImGui.EndDisabled();

        var local = Plugin.ObjectTable.LocalPlayer;
        ImGui.BeginDisabled(local == null);
        if (ImGui.MenuItem("Myself"))
            picked = local;
        ImGui.EndDisabled();

        ImGui.Separator();
        ImGui.TextColored(Theme.Faint, "Nearby");
        var any = false;
        foreach (var actor in Plugin.ObjectTable)
        {
            if (!HasCharacterModel(actor))
                continue;

            var name = actor.Name.TextValue;
            if (name.Length == 0)
                continue;

            any = true;
            if (ImGui.MenuItem($"{name}##{actor.ObjectIndex}"))
                picked = actor;
        }

        if (!any)
            ImGui.TextColored(Theme.Muted, "nobody with a name is in sight");

        return HasCharacterModel(picked) ? picked : null;
    }
}

/// <summary>
/// A drop-down with every bone on a character: common ones first, searchable by bone name or by plain words.
/// Only one can be open at a time, so one list and one search text serve them all.
/// </summary>
internal sealed class BoneCombo
{
    private BoneNames.PickList list = new();
    private string filter = string.Empty;

    /// <summary> Returns the bone that was clicked this frame, if any. </summary>
    public string? Draw(string id, Func<List<string>> bones, string current, string label = "Pick...")
    {
        string? picked = null;
        ImGui.SetNextItemWidth(96f * Theme.Scale);
        if (!ImGui.BeginCombo(id, label, ImGuiComboFlags.HeightLarge))
            return null;

        if (ImGui.IsWindowAppearing())
        {
            list = BoneNames.BuildPickList(bones());
            filter = string.Empty;
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(280f * Theme.Scale);
        ImGui.InputTextWithHint("##filter", "search, e.g. head, hand or kao", ref filter, 64);

        if (list.All.Count == 0)
        {
            ImGui.TextColored(Theme.Muted, "This character is not here right now.");
        }
        else if (filter.Length > 0)
        {
            var any = false;
            foreach (var entry in list.All)
            {
                if (!entry.Matches(filter))
                    continue;

                any = true;
                if (ImGui.Selectable(entry.Label, entry.Bone == current))
                    picked = entry.Bone;
            }

            if (!any)
                ImGui.TextColored(Theme.Muted, "no bone matches");
        }
        else
        {
            // Every section is drawn, also on the frame one of them is clicked.
            var common = Section("Common", list.Common, current);
            var ivcs = Section("IVCS", list.Ivcs, current);
            var all = Section("All bones, A to Z", list.All, current);
            picked = common ?? ivcs ?? all;
        }

        ImGui.EndCombo();
        return picked;
    }

    private static string? Section(string title, List<BoneNames.PickEntry> entries, string current)
    {
        if (entries.Count == 0)
            return null;

        string? picked = null;
        ImGui.Spacing();
        ImGui.TextColored(Theme.Faint, title);
        ImGui.Separator();

        // The same bone can sit in two groups, so each group needs its own ID scope.
        ImGui.PushID(title);
        foreach (var entry in entries)
        {
            if (ImGui.Selectable(entry.Label, entry.Bone == current))
                picked = entry.Bone;
        }

        ImGui.PopID();
        return picked;
    }
}
