using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> Touch: what hands do by themselves when someone is close and what the mouse does with them, as tiles (see PartsEditor.TouchTiles), then how close others may get. </summary>
internal sealed partial class PartsEditor
{
    private const string OrderHelp =
        "A hand does one thing at a time: pet or hold first, then a hug, holding hands, resting last.";

    private static readonly string[] HugArmsChoices = ["By height", "Over the shoulders", "Round the waist"];

    /// <summary> The tiles that have a setting of their own under them, behind their sliders button. </summary>
    private enum TileSetting { Holding, Hug, Kiss, Reach }

    private TileSetting? touchAdjust;

    private readonly List<(string Hand, string What)> nowHolding = new();
    private readonly List<(string Hand, string Owner, string Place)> nowPlaced = new(), nowReach = new();
    private readonly List<(string Hand, string What)> nowAct = new();

    private static readonly string[] KeyWords = ["no key", "Alt", "Ctrl", "Shift"];

    private bool hugArms, hugPlaced, kissNow, kissNever;

    /// <summary> What keeps this character from kissing somebody near it who may, once that has been so for a moment. </summary>
    private KissMiss kissMiss;

    /// <summary> How the one drawn holds its hug's other right now. </summary>
    private HugWay hugWay;

    private readonly List<string> withoutPlaces = new();

    /// <summary> The card's title on the user's own card. </summary>
    internal const string TouchTitle = "How I touch";

    /// <summary> The tile that keeps the mouse on the user's hands, and the button on a companion's card that places its hands. </summary>
    internal const string KeepOnLabel = "Keep mouse on", PlaceLabel = "Place hands", PlacingLabel = "Done placing";

    /// <summary> The button on "How close others may get" that opens the sliders that move a place. </summary>
    internal const string MovePlaceLabel = "Move a place";

    private readonly Phrases touchWords = new();

    /// <summary> Where the switch in the card's title was drawn last, for the checks. </summary>
    internal static Vector2 TouchSwitchAt;

    private void DrawTouchCard(CharacterSetup setup, SceneMember? member, HashSet<string>? has, bool mine, string name)
    {
        var hands = setup.Hands ?? [];
        var touching = hands.Count > 0 && hands.TrueForAll(h => h.Touch);
        var spotsOn = false;
        foreach (var spot in setup.Spots ?? [])
            spotsOn |= spot.Enabled;

        if (mine && GuideMarks.TakeScroll("mine-touch"))
            ImGui.SetScrollY(MathF.Max(0f, ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y));

        // Placing a companion's hands goes on while this card is scrolled out of view: only a card that is gone ends it.
        if (!mine && Config.IsCompanion(name) && Config.Enabled && plugin.Placer.Active)
            plugin.Placer.MarkShown();

        var handsOff = hands.FindAll(h => !h.Enabled);
        var noHands = hands.Count > 0 && handsOff.Count == hands.Count;
        if (Ui.BeginCard("touch", (touching || setup.Hugs || setup.HugBehind || setup.HugSide) && !noHands ? Theme.Blend(0.5f) : null, mine ? "mine-touch" : null))
        {
            Ui.Icon(FontAwesomeIcon.HandHoldingHeart, Theme.Blend(0.5f));
            ImGui.SameLine(0f, 7f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(mine ? TouchTitle : touchWords.Get(0, name, string.Empty, static (a, _) => $"How {a} touches"));
            if (mine)
                Search.Named(TouchTitle, OrderHelp, title: true);

            Ui.Help(OrderHelp);
            if (hands.Count > 0)
            {
                // The card's own switch: every hand on or off at once, as most cards have one in their title.
                ImGui.SameLine(ImGui.GetContentRegionMax().X - Ui.SwitchSize.X);
                var on = !noHands;
                var flipped = Ui.Switch("##touch-on", ref on, Theme.Blend(0.5f));
                TouchSwitchAt = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
                if (ImGui.IsItemHovered())
                    Ui.Tooltip(mine ? "Off: your hands do none of this."
                        : $"Off: {name}'s hands do none of this.");
                if (flipped)
                {
                    foreach (var hand in hands)
                        PartTemplates.SetOn(hand, on);
                    if (!on && mine)
                        plugin.Acts.Stop();
                    Config.Save();
                    FileLog.Write($"{name}: touch switched {(on ? "on" : "off")} by its card");
                }
            }

            Ui.RowLine();
            var placeable = !mine && Config.IsCompanion(name);
            var live = Config.Enabled;
            if (!live)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Warn, "Entwine is off.");
                ImGui.SameLine();
                if (Ui.Button("Switch it on"))
                    plugin.SetEnabled(true, announce: false);
            }

            TouchNoticeSeen = null;
            if (handsOff.Count > 0)
            {
                var whose = mine ? "Your" : $"{name}'s";
                var words = noHands ? $"{whose} hands are off: none of this happens." : handsOff.Count == 1 ? $"{whose} {handsOff[0].Name.ToLowerInvariant()} is off." : $"Some of {(mine ? "your" : $"{name}'s")} hands are off.";
                var button = handsOff.Count > 1 ? "Switch them on" : "Switch it on";
                // With every hand off the switch in the title is the one way back; the button is for a single hand.
                var room = ImGui.GetContentRegionAvail().X - (noHands ? 0f : ImGui.CalcTextSize(button).X + 2f * ImGui.GetStyle().FramePadding.X + ImGui.GetStyle().ItemSpacing.X);
                Ui.Icon(FontAwesomeIcon.HandPaper, Theme.Warn);
                ImGui.SameLine(0f, 7f * S);
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Warn, Ui.Fit(words, room - ImGui.GetFrameHeight()));
                if (ImGui.IsItemHovered())
                    Ui.Tooltip(noHands ? "The switch above switches them on again." : mine ? "Hands are switched on and off under Body, Fine-tune, or with their key." : "Hands are switched on and off under Body, Fine-tune.");
                TouchNoticeSeen = words;
                if (!noHands)
                    ImGui.SameLine();
                if (!noHands && Ui.Button(button))
                {
                    foreach (var hand in handsOff)
                        PartTemplates.SetOn(hand, true);
                    Config.Save();
                }
            }

            if (noHands)
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * 0.45f);

            var hugPartner = Gather(member);
            DrawNow(setup, member, hugPartner, mine, live, name);
            DrawCloseTiles(setup, hands, touching, hugPartner, mine, name);
            if (mine)
                DrawMouseTiles(setup, member, live);
            else if (placeable)
                DrawCompanionPlacing(setup, member, live);

            if (noHands)
                ImGui.PopStyleVar();

            if (mine)
            {
                if (touching)
                    DrawReachCheck(setup, member);
                DrawTouchMore();
            }
        }

        Ui.EndCard();

        if (!Ui.BeginCard("touch-body", spotsOn ? Theme.Blend(0.5f) : null))
        {
            Ui.EndCard();
            return;
        }

        var placesTop = ImGui.GetCursorScreenPos();
        Ui.Icon(FontAwesomeIcon.Child, Theme.Blend(0.5f));
        ImGui.SameLine(0f, 7f * S);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(Ui.Fit(mine ? ClosenessTitle : $"How close others may get to {name}", ImGui.GetContentRegionAvail().X - 2f * ImGui.GetFrameHeight() - Ui.ButtonWidth(MovePlaceLabel)));
        if (mine)
            Search.Named(ClosenessTitle, "Where other hands may rest, pet and hold you.", title: true);
        Ui.Help(mine
            ? "Where other hands may rest, pet and hold you. Pick a step, then leave places out."
            : $"Where other hands may rest, pet and hold {name}. Pick a step, then leave places out.");

        var adult = IntimateShown(member, lookedSmall);
        var adjustable = AdjustablePlaces(setup, has, adult);
        if (adjustable.Count > 0)
        {
            var moveLabel = adjustingPlace != null ? "Close###move-place" : $"{MovePlaceLabel}###move-place";
            ImGui.SameLine(ImGui.GetContentRegionMax().X - MathF.Max(Ui.ButtonWidth(MovePlaceLabel), Ui.ButtonWidth("Close")));
            if (Ui.Button(moveLabel, width: MathF.Max(Ui.ButtonWidth(MovePlaceLabel), Ui.ButtonWidth("Close")), primary: adjustingPlace != null,
                    tooltip: adjustingPlace != null ? "Done moving places." : "Hands sit wrong? Move a place up or down, left or right, forward or back."))
                adjustingPlace = adjustingPlace != null ? null : adjustable[0].Id;
        }
        else
        {
            adjustingPlace = null;
        }

        Ui.RowLine();
        DrawCloseness(setup, member, has, adult, mine, name);
        if (mine)
            GuideMarks.Row("touch-places", placesTop);

        if (adjustingPlace != null)
            DrawPlaceAdjust(setup, member, has != null, adjustable);
        Ui.EndCard();
    }

    private readonly List<(string Words, bool Ok)> reachChecks = new();
    private string reachWith = string.Empty;
    private double reachCheckedAt = double.NegativeInfinity;

    /// <summary> Under the tiles, while Rest a hand is on: why they do not go to the one nearby (the target, or else the nearest within a few metres), item by item, when something is missing. </summary>
    private void DrawReachCheck(CharacterSetup setup, SceneMember? member)
    {
        var now = ImGui.GetTime();
        if (now - reachCheckedAt > 0.25)
        {
            reachCheckedAt = now;
            CheckReach(setup, member);
        }

        if (reachWith.Length == 0)
            return;

        Ui.RowLine();

        if (reachBad == 0)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Faint, reachAllSet);
            return;
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, reachWhy);
        foreach (var (words, ok) in reachChecks)
        {
            if (ok)
                continue;

            ImGui.Indent(14f * S);
            Ui.Icon(FontAwesomeIcon.Times, Theme.Warn, framed: false);
            ImGui.SameLine(0f, 6f * S);
            Ui.Wrapped(words, Theme.Text);
            ImGui.Unindent(14f * S);
        }
    }

    // Made when the checks are made, a few times a second, not every frame.
    private string reachAllSet = string.Empty, reachWhy = string.Empty;
    private int reachBad;

    /// <summary> Fills <see cref="reachChecks"/> for the one nearby; <see cref="reachWith"/> empty with nobody near. </summary>
    private void CheckReach(CharacterSetup setup, SceneMember? member)
    {
        reachChecks.Clear();
        reachWith = string.Empty;
        if (member is not { Present: true } || member.Runtime.Editor is not { } mine)
            return;

        var deformer = plugin.Deformer;
        var targetName = Plugin.Targets.Target?.Name.TextValue ?? string.Empty;
        SceneMember? other = null;
        var nearest = 6f;
        foreach (var candidate in deformer.Scene)
        {
            if (ReferenceEquals(candidate, member) || !candidate.Present || candidate.Runtime.Editor is not { } editor)
                continue;

            var distance = System.Numerics.Vector3.Distance(editor.RootPosition, mine.RootPosition);
            if (candidate.Name == targetName)
            {
                other = candidate;
                break;
            }

            if (distance < nearest)
                (other, nearest) = (candidate, distance);
        }

        if (other?.Runtime.Editor is not { } theirs)
            return;

        reachWith = other.Name;
        var offers = false;
        foreach (var spot in other.Runtime.Spots)
            offers |= spot.Setup.Enabled && spot.Found && (!spot.Adult || (Config.AdultContent && !member.Runtime.NoAdult && !other.Runtime.NoAdult));

        var paired = other.FromPairs;
        reachChecks.Add(("Entwine is off.", Config.Enabled));
        reachChecks.Add(("Your hands are off: switch them on at the top of the Touch tab.", (setup.Hands ?? []).Exists(hand => hand.Enabled)));
        reachChecks.Add(($"You don't link with {other.Name}: see Who my hands and parts work with in Settings, General.", deformer.MayLink(member, other)));
        reachChecks.Add((paired
            ? $"{other.Name} allows no places yet. They pick them under How close others may get."
            : $"{other.Name} allows no places yet. Pair with them, or set them up by hand (Settings, Help and fixes, Developer tools).", offers));
        reachChecks.Add(($"Stand closer to {other.Name}.", System.Numerics.Vector3.Distance(theirs.RootPosition, mine.RootPosition) < 1.2f));
        reachBad = reachChecks.FindAll(check => !check.Ok).Count;
        reachAllSet = $"All set with {reachWith}: your free hands rest on them when you stand close.";
        reachWhy = $"Why your hands don't rest on {reachWith}:";
    }

    /// <summary> Sorts out what each hand is doing this frame, by what moves it as the link engine says: the same as decides it. </summary>
    private Member? Gather(SceneMember? member)
    {
        nowPlaced.Clear();
        nowHolding.Clear();
        nowReach.Clear();
        nowAct.Clear();
        (hugArms, hugPlaced, kissNow, kissNever, kissMiss) = (false, false, false, member?.Runtime.NoAdult ?? false, KissMiss.None);
        if (member == null || !member.Present || !Config.Enabled)
            return null;

        var runtime = member.Runtime;
        kissNow = Config.HandsEnabled && runtime.KissWeight > 0.05f && runtime.KissPartner != null;
        kissMiss = Config.HandsEnabled && !kissNow && runtime.KissMissedFor > 0.4f ? runtime.KissMissed : KissMiss.None;
        hugWay = runtime.HugWay;
        var hugged = Config.HandsEnabled && runtime.HugWeight > 0.01f ? runtime.HugPartner : null;
        foreach (var hand in runtime.Hands)
        {
            if (!hand.Setup.Enabled || !hand.Found)
                continue;

            hugArms |= hand.Use == HandUse.Hug;
            hugPlaced |= hand.Use == HandUse.Placed;
            switch (hand.Use)
            {
                case HandUse.Act when hand.Act is { } act:
                    nowAct.Add((hand.Setup.Name, act.World is { } onThing ? $"the {onThing.Kind}"
                        : ReferenceEquals(act.Target, runtime) ? $"your own {act.Spot.Setup.Name.ToLowerInvariant()}" : $"{act.Target.Label}'s {act.Spot.Setup.Name.ToLowerInvariant()}"));
                    break;
                case HandUse.Placed when hand.Spot != null:
                    nowPlaced.Add((hand.Setup.Name, hand.Spot.Owner.Label, hand.Spot.Setup.Name.ToLowerInvariant()));
                    break;
                case HandUse.Holding when hand.Partner != null:
                    nowHolding.Add((hand.Setup.Name, hand.Partner.Owner.Label));
                    break;
                case HandUse.Reach when hand.Spot != null:
                    nowReach.Add((hand.Setup.Name, hand.Spot.Owner.Label, hand.Spot.Setup.Name.ToLowerInvariant()));
                    break;
            }
        }

        foreach (var foot in runtime.Feet)
        {
            if (foot.Act is { } act)
                nowAct.Add((foot.Setup.Name, act.World is { } onThing ? $"the {onThing.Kind}" : $"{act.Target.Label}'s {act.Spot.Setup.Name.ToLowerInvariant()}"));
        }

        return hugged;
    }

    /// <summary> Why a hand put somewhere does not rest there right now, in a few words. </summary>
    private (string Full, string Short) WaitingWhy(SceneMember? member, HandSetup setup)
    {
        if (member is not { Present: true } || !Config.Enabled)
            return (string.Empty, string.Empty);
        if (!setup.Enabled)
            return ("hand is off", "hand is off");

        foreach (var hand in member.Runtime.Hands)
        {
            if (!ReferenceEquals(hand.Setup, setup))
                continue;

            if (hand.Use == HandUse.Placed)
                return (string.Empty, string.Empty);

            if (hand.PinOwner is { } owner && !hand.PinLetGo && owner.Setup.Name == setup.PinSpot && owner.Owner.Label == setup.PinTo)
                return hand.Use != HandUse.None ? ("on its way", "on its way") : ("just out of reach", "out of reach");
        }

        var deformer = plugin.Deformer;
        var other = deformer.Find(setup.PinTo);
        if (other is not { Present: true })
            return ($"{setup.PinTo} is not here", "not here");
        if (!deformer.MayLink(member, other))
            return ($"not linking with {setup.PinTo}", "not linking");

        SpotState? place = null;
        foreach (var spot in other.Runtime.Spots)
        {
            if (spot.Setup.Enabled && spot.Found && spot.Setup.Name == setup.PinSpot)
                place = spot;
        }

        if (place == null || (place.Adult && !Config.AdultContent))
            return ($"{setup.PinTo} doesn't offer it now", "not offered");
        if (place.Wanted is { } taken && !ReferenceEquals(taken.Setup, setup))
            return ("another hand has it", "taken");
        return ("out of reach", "out of reach");
    }

    /// <summary> One placed hand in words, for the list while placing: whole when it fits, otherwise without the owner's name, never without the side. </summary>
    private static string PinLine(HandSetup hand, float width, out bool shortened)
    {
        var whole = $"{hand.Name} on {hand.PinTo}'s {hand.PinSpot.ToLowerInvariant()}";
        shortened = false;
        if (ImGui.CalcTextSize(whole).X <= width)
            return whole;

        shortened = true;
        var place = hand.PinSpot.ToLowerInvariant();
        var shortHand = hand.Name.EndsWith(" hand", StringComparison.Ordinal) ? hand.Name[..^5] : hand.Name;
        foreach (var text in new[] { $"{hand.Name} on {place}", $"{shortHand}: {place}" })
        {
            if (ImGui.CalcTextSize(text).X <= width)
                return text;
        }

        return Ui.Fit($"{shortHand}: {place}", width);
    }

    /// <summary> The characters here a companion's hands may be put on that offer no place at all, so dragging a hand to them finds no ring: none switched on, or none on that body. </summary>
    private void GatherWithoutPlaces(SceneMember? mine)
    {
        withoutPlaces.Clear();
        if (mine is not { Present: true })
            return;

        var deformer = plugin.Deformer;
        foreach (var other in deformer.Scene)
        {
            if (ReferenceEquals(other, mine) || !other.Present || !deformer.MayLink(mine, other))
                continue;

            var offers = false;
            foreach (var spot in other.Runtime.Spots)
                offers |= spot.Setup.Enabled && spot.Found && (!spot.Adult || Config.AdultContent);

            if (!offers)
                withoutPlaces.Add(other.Name);
        }
    }

    /// <summary> Who here allows no places yet, in a line that fits <paramref name="width"/>. </summary>
    private string WithoutPlacesLine(float width, out bool shortened)
    {
        var names = string.Join(", ", withoutPlaces);
        var sentence = withoutPlaces.Count switch
        {
            1 => $"{withoutPlaces[0]} allows no places yet",
            2 => $"{withoutPlaces[0]} and {withoutPlaces[1]} allow no places yet",
            _ => $"{string.Join(", ", withoutPlaces.GetRange(0, withoutPlaces.Count - 1))} and {withoutPlaces[^1]} allow no places yet",
        };

        shortened = false;
        if (ImGui.CalcTextSize(sentence).X <= width)
            return sentence;

        var first = $"No places yet: {names}";
        if (ImGui.CalcTextSize(first).X <= width)
            return first;

        shortened = true;
        if (withoutPlaces.Count > 1)
        {
            var more = $"{withoutPlaces[0]} and {withoutPlaces.Count - 1} more allow no places yet";
            if (ImGui.CalcTextSize(more).X <= width)
                return more;
        }

        return Ui.Fit(first, width);
    }

    private const string WithoutPlacesHelp =
        "Hands only go where the other allows. They pick places on their Touch card.";

    private string? adjustingPlace;
    private bool adjustingRight;
    private bool placesMirrored = true;

    /// <summary> The ready-made places that are on, on a body that has their bones. </summary>
    private static List<PartTemplate> AdjustablePlaces(CharacterSetup setup, HashSet<string>? has, bool adult)
    {
        var list = new List<PartTemplate>();
        foreach (var template in PartTemplates.Spots)
        {
            if (template.Movable && PartTemplates.IsOffered(setup, template.Id) && (has == null || Array.TrueForAll(template.Needs, has.Contains)) && (!template.Adult || adult))
                list.Add(template);
        }

        return list;
    }

    /// <summary> Moves one ready-made place: which place, which side, and three sliders along the character's own left, up and front. </summary>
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
            if (Ui.LabeledSwitch("Both sides alike", ref mirrored, "Moving one side moves the other, mirrored."))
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

        var spot = twoSides && !placesMirrored && adjustingRight ? spots[1] : spots[0];
        var other = twoSides && placesMirrored ? spots[1] : null;
        if (other != null)
            plugin.Overlay.ShowSpotOf(other);

        DrawSpotSliders(spot, spot.Offset, v =>
            {
                spot.Offset = v;

                if (other != null)
                    other.Offset = new Vector3(-v.X, v.Y, v.Z);
            }, member, bodyHere,
            "Moves where a hand rests on this place.", Quaternion.Identity, "Where a hand rests");

        ImGui.EndGroup();
        ImGui.Unindent(indent);

        var bottom = ImGui.GetItemRectMax().Y;
        ImGui.GetWindowDrawList().AddLine(top + new Vector2(8f * S, 2f * S), new Vector2(top.X + 8f * S, bottom), Theme.U32(Theme.Blend(0.5f), 0.5f), 2f * S);
    }
}
