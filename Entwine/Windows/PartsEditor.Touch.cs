using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary>
/// Touch: whether this character's hands reach out to rest on other characters, and where on this body other
/// hands may rest. The places are this character's own to decide, like its parts.
/// </summary>
internal sealed partial class PartsEditor
{
    private void DrawTouchCard(CharacterSetup setup, SceneMember? member, HashSet<string>? has, bool mine)
    {
        var hands = setup.Hands ?? [];
        var touching = hands.Count > 0 && hands.TrueForAll(h => h.Touch);
        var spotsOn = false;
        foreach (var spot in setup.Spots ?? [])
            spotsOn |= spot.Enabled;

        if (!Ui.BeginCard("touch", touching || spotsOn ? Theme.Blend(0.5f) : null, mine ? "mine-touch" : null))
        {
            Ui.EndCard();
            return;
        }

        Ui.Icon(FontAwesomeIcon.HandHoldingHeart, Theme.Blend(0.5f));
        ImGui.SameLine(0f, 7f * S);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Touch");
        Ui.Help(mine
            ? "Hands can rest on a shoulder, a waist, the top of a head. Your hands only reach out when you switch that on, and only to places the other person allows. Others only touch the places you choose below. Holding hands always wins."
            : "Whether this character's hands reach out to rest on others, and where on this body other hands may rest.");
        Ui.RowLine();

        if (Ui.SwitchRow(mine ? "My hands reach out to touch" : "Its hands reach out to touch",
                "A free hand rests on a place another character allows, when it is close enough for a moment. It comes away when you move apart.",
                ref touching, Theme.Blend(0.5f)))
        {
            foreach (var hand in hands)
                hand.Touch = touching;
            Config.Save();
        }

        if (touching && hands.Count > 0)
        {
            var reach = hands[0].TouchDistance * 100f;
            if (Ui.SliderRow("How far they reach out", "How far from where the animation has it a hand reaches out to rest on someone.", ref reach, 10f, 60f, "%.0f cm", out var letGo))
            {
                foreach (var hand in hands)
                    hand.TouchDistance = reach / 100f;
            }

            if (letGo)
                Config.Save();
        }

        Ui.RowLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, mine ? "Where others may touch me" : "Where others may touch it");
        DrawSpotChips(setup, member, has);
        Ui.EndCard();
    }

    /// <summary> One chip for each ready-made place, wrapping onto a new line when the row is full. </summary>
    private void DrawSpotChips(CharacterSetup setup, SceneMember? member, HashSet<string>? has)
    {
        var right = ImGui.GetContentRegionMax().X;
        var gap = 6f * S;
        var first = true;
        foreach (var template in PartTemplates.Spots)
        {
            var on = PartTemplates.IsOn(setup, template.Id);
            var onBody = has == null || Array.TrueForAll(template.Needs, has.Contains);
            var width = Ui.ChipWidth(template.Label, FontAwesomeIcon.HandPaper);
            if (!first)
            {
                ImGui.SameLine(0f, gap);
                if (ImGui.GetCursorPosX() + width > right)
                    ImGui.NewLine();
            }

            first = false;

            // Lights up while a hand rests there.
            var touchedBy = TouchedBy(member, template.Id);
            var colour = touchedBy != null ? Theme.Blue : Theme.Blend(0.5f);
            var tip = !onBody
                ? $"{template.Description} This body does not have the bones for it."
                : touchedBy != null ? $"{template.Description} Right now: {touchedBy}." : template.Description;

            ImGui.PushID(template.Id);
            ImGui.BeginDisabled(!onBody);
            if (Ui.Chip(template.Label, FontAwesomeIcon.HandPaper, on && onBody, colour, tip))
            {
                PartTemplates.Set(setup, template.Id, !on);
                Config.Save();
            }

            ImGui.EndDisabled();
            ImGui.PopID();
        }
    }

    /// <summary> Whose hand rests on one of the spots a ready-made place is made of, in words; null when none. </summary>
    private static string? TouchedBy(SceneMember? member, string template)
    {
        if (member == null)
            return null;

        foreach (var spot in member.Runtime.Spots)
        {
            var hand = spot.Wanted;
            if (spot.Setup.Template == template && hand != null && ReferenceEquals(hand.Spot, spot) && hand.Weight > 0.01f)
                return $"{Words.HandLabel(hand)} on the {spot.Setup.Name.ToLowerInvariant()}";
        }

        return null;
    }
}
