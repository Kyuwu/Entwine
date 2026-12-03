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

        if (!Ui.BeginCard("touch", touching || spotsOn || setup.Hugs ? Theme.Blend(0.5f) : null, mine ? "mine-touch" : null))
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

        if (mine)
            DrawPlaceHands(setup, member);

        Ui.RowLine();
        var hugs = setup.Hugs;
        if (Ui.SwitchRow(mine ? "Hug when we face each other close" : "Hugs when face to face",
                "A hug takes two: both of you need this on. Standing face to face close for a moment, your arms let go of whatever they hold and go round each other, your upper bodies lean in and your heads turn aside. Stepping back ends it.",
                ref hugs, Theme.Blend(0.5f)))
        {
            setup.Hugs = hugs;
            Config.Save();
        }

        if (setup.Hugs)
        {
            var arms = (int)setup.HugArms;
            if (Ui.ChoiceRow(mine ? "My arms go" : "Its arms go", "Where the arms go in a hug. By height: the taller of the two goes over the shoulders, the other round the waist.", ref arms, HugArmsChoices))
            {
                setup.HugArms = (HugArms)arms;
                Config.Save();
            }
        }

        Ui.RowLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, mine ? "Where others may touch me" : "Where others may touch it");

        // The way to move a place, at the right of its heading; only while some place is on.
        var adjustable = AdjustablePlaces(setup, has, Config.AdultContent);
        if (adjustable.Count > 0)
        {
            ImGui.SameLine(ImGui.GetContentRegionMax().X - ImGui.GetFrameHeight());
            if (Ui.IconButton("spot-adjust", adjustingPlace != null ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.SlidersH,
                    adjustingPlace != null ? "Close" : "Move a place on the body, for a body where the hand rests too high, too low or in the skin.",
                    adjustingPlace != null ? Theme.Pink : null))
                adjustingPlace = adjustingPlace != null ? null : adjustable[0].Id;
        }
        else
        {
            adjustingPlace = null;
        }

        DrawSpotChips(setup, member, has);
        if (adjustingPlace != null)
            DrawPlaceAdjust(setup, member, has != null, adjustable);
        Ui.EndCard();
    }

    /// <summary> Putting the user's own hands on others by dragging them, and the hands put somewhere so far. </summary>
    private void DrawPlaceHands(CharacterSetup setup, SceneMember? member)
    {
        var placer = plugin.Placer;
        Ui.RowLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Place my hands");
        Ui.Help("Drag one of your hands, a pink handle in the game, onto a blue ring on someone: a place they allow. It stays there whenever you are close enough, without reaching out on its own. Drag it off into nothing to lift it. Your pairs see it where you put it.");

        // Placed hands rest only while Entwine and hand-holding are both on; until then there is nothing to drag.
        var live = Config.Enabled && Config.HandsEnabled;
        if (!live && placer.Active)
            placer.Toggle();

        var label = placer.Active ? "Done" : "Drag in the game";
        ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.ButtonWidth(label, FontAwesomeIcon.HandPointer));
        ImGui.BeginDisabled(!live);
        if (Ui.Button(label, FontAwesomeIcon.HandPointer, primary: !placer.Active))
            placer.Toggle();
        ImGui.EndDisabled();

        if (!live)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Warn, Config.Enabled ? "Placed hands only rest while hand-holding is on." : "Placed hands only rest while Entwine is on.");
            ImGui.SameLine();
            if (Ui.Button("Switch it on"))
            {
                if (!Config.Enabled)
                    plugin.SetEnabled(true, announce: false);
                Config.HandsEnabled = true;
                Config.Save();
            }
        }
        else if (placer.Active)
        {
            placer.MarkShown();
            Ui.Wrapped(placer.Message.Length > 0 ? placer.Message : "Drag a pink handle onto a blue ring in the game.", Theme.Blue);
        }

        var hands = setup.Hands ?? [];
        for (var i = 0; i < hands.Count; i++)
        {
            // A hand put on an adult place is kept, but neither shown nor used while adult content is off.
            var hand = hands[i];
            if (hand.PinTo.Length == 0 || (hand.PinAdult && !Config.AdultContent))
                continue;

            ImGui.PushID($"pin{i}");
            Ui.Icon(FontAwesomeIcon.HandPaper, Theme.Blend(0.5f), framed: true);
            ImGui.SameLine(0f, 6f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Muted, $"{hand.Name} on {hand.PinTo}'s {hand.PinSpot.ToLowerInvariant()}");

            // Whether it rests there right now, or waits until the other is near enough.
            var resting = member != null && member.Runtime.Hands.Exists(h => ReferenceEquals(h.Setup, hand) && h.Pinned);
            if (live && !resting)
            {
                ImGui.SameLine(0f, 6f * S);
                Ui.Pill("Out of reach", Theme.Faint, $"It goes there as soon as {hand.PinTo} is near enough, and the place is on.", framed: true);
            }
            ImGui.SameLine(ImGui.GetContentRegionMax().X - ImGui.GetFrameHeight());
            if (Ui.IconButton("lift", FontAwesomeIcon.Times, "Lift this hand off again."))
            {
                hand.PinTo = hand.PinSpot = string.Empty;
                hand.PinAdult = false;
                Config.Save();
            }

            ImGui.PopID();
        }
    }

    // In the order of the HugArms values.
    private static readonly string[] HugArmsChoices = ["By height", "Over the shoulders", "Round the waist"];

    // The ready-made place whose position is being moved, which side, and whether both sides move alike.
    private string? adjustingPlace;
    private bool adjustingRight;
    private bool placesMirrored = true;

    /// <summary> The ready-made places that are on, on a body that has their bones. </summary>
    private static List<PartTemplate> AdjustablePlaces(CharacterSetup setup, HashSet<string>? has, bool adult)
    {
        var list = new List<PartTemplate>();
        foreach (var template in PartTemplates.Spots)
        {
            if (PartTemplates.IsOn(setup, template.Id) && (has == null || Array.TrueForAll(template.Needs, has.Contains)) && (!template.Adult || adult))
                list.Add(template);
        }

        return list;
    }

    /// <summary>
    /// Moves one ready-made place: which place, which side, and three sliders along the character's own left, up and
    /// front. The two sides of a place move as mirror images unless that is switched off.
    /// </summary>
    private void DrawPlaceAdjust(CharacterSetup setup, SceneMember? member, bool bodyHere, List<PartTemplate> adjustable)
    {
        var place = adjustable.Find(t => t.Id == adjustingPlace) ?? adjustable[0];
        adjustingPlace = place.Id;
        var spots = (setup.Spots ?? []).FindAll(s => s.Template == place.Id);
        if (spots.Count == 0)
            return;

        var indent = 22f * S;
        var top = ImGui.GetCursorScreenPos();
        ImGui.Indent(indent);
        ImGui.BeginGroup();

        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, "Place");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(150f * S);
        if (ImGui.BeginCombo("##place", place.Label))
        {
            foreach (var template in adjustable)
            {
                if (ImGui.Selectable(template.Label, template.Id == place.Id))
                    adjustingPlace = template.Id;
            }

            ImGui.EndCombo();
        }

        var twoSides = spots.Count == 2;
        if (twoSides)
        {
            ImGui.SameLine(0f, 12f * S);
            var mirrored = placesMirrored;
            if (Ui.LabeledSwitch("Both sides alike", ref mirrored, "Moving one side moves the other the same way, mirrored: further out on one side is further out on the other."))
                placesMirrored = mirrored;

            if (!placesMirrored)
            {
                ImGui.SameLine(0f, 10f * S);
                if (Ui.Chip("Left", FontAwesomeIcon.HandPaper, !adjustingRight, Theme.Blend(0.5f)))
                    adjustingRight = false;
                ImGui.SameLine(0f, 4f * S);
                if (Ui.Chip("Right", FontAwesomeIcon.HandPaper, adjustingRight, Theme.Blend(0.5f)))
                    adjustingRight = true;
            }
        }

        // Spots of a place are made left first, then right.
        var spot = twoSides && !placesMirrored && adjustingRight ? spots[1] : spots[0];
        var other = twoSides && placesMirrored ? spots[1] : null;
        if (other != null)
            plugin.Overlay.ShowSpotOf(other);

        DrawSpotSliders(spot, spot.Offset, v =>
            {
                spot.Offset = v;

                // The other side, mirrored: its left is this side's right.
                if (other != null)
                    other.Offset = new Vector3(-v.X, v.Y, v.Z);
            }, member, bodyHere,
            "Moves where a hand rests on this place.",
            "the character's own left, up and front", "Where a hand rests");

        ImGui.EndGroup();
        ImGui.Unindent(indent);

        // A line down the left side, so it reads as belonging to the places above.
        var bottom = ImGui.GetItemRectMax().Y;
        ImGui.GetWindowDrawList().AddLine(top + new Vector2(8f * S, 2f * S), new Vector2(top.X + 8f * S, bottom), Theme.U32(Theme.Blend(0.5f), 0.5f), 2f * S);
    }

    /// <summary> One chip for each ready-made place, wrapping onto a new line when the row is full. </summary>
    private void DrawSpotChips(CharacterSetup setup, SceneMember? member, HashSet<string>? has)
    {
        var right = ImGui.GetContentRegionMax().X;
        var gap = 6f * S;
        var first = true;
        foreach (var template in PartTemplates.Spots)
        {
            if (template.Adult && !Config.AdultContent)
                continue;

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
