using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> What Touch says about right now: what every hand does, why a hand does not rest or is not where it was put, and the sliders that move a place (the pages: PartsEditor.TouchPages). </summary>
internal sealed partial class PartsEditor
{
    private const string OrderHelp =
        "A hand does one thing at a time: pet or hold first, then a hug, holding hands, resting last.";

    private static readonly string[] HugArmsChoices = ["By height", "Over the shoulders", "Round the waist"];

    private readonly List<(string Hand, string What)> nowHolding = new();
    private readonly List<(string Hand, string Owner, string Place)> nowPlaced = new(), nowReach = new();
    private readonly List<(string Hand, string What)> nowAct = new();

    private static readonly string[] KeyWords = ["no key", "Alt", "Ctrl", "Shift"];

    private bool hugArms, hugPlaced, kissNow, kissNever;

    /// <summary> What keeps this character from kissing somebody near it who may, once that has been so for a moment. </summary>
    private KissMiss kissMiss;

    /// <summary> How the one drawn holds its hug's other right now. </summary>
    private HugWay hugWay;

    /// <summary> The card's title on the user's own card. </summary>
    internal const string TouchTitle = "How I touch";

    /// <summary> The tile that keeps the mouse on the user's hands, or on a companion's on its card. </summary>
    internal const string KeepOnLabel = "Keep mouse on";

    /// <summary> The button on the last card that opens the sliders that move a place. </summary>
    internal const string MovePlaceLabel = "Move a place";

    private readonly Phrases touchWords = new();

    /// <summary> Where the switch in the card's title was drawn last, for the checks. </summary>
    internal static Vector2 TouchSwitchAt;

    private readonly List<(string Words, bool Ok)> reachChecks = new();
    private string reachWith = string.Empty;
    private double reachCheckedAt = double.NegativeInfinity;

    /// <summary> Looks a few times a second why the hands do not go to the one nearby: the target, or else the nearest within a few metres. </summary>
    private void CheckReachNow(CharacterSetup setup, SceneMember? member)
    {
        var now = ImGui.GetTime();
        if (now - reachCheckedAt <= 0.25)
            return;

        reachCheckedAt = now;
        CheckReach(setup, member);
    }

    /// <summary> On the page of Rest a hand, while it is on: why they do not go to the one nearby, item by item, when something is missing. </summary>
    private void DrawReachCheck(CharacterSetup setup, SceneMember? member)
    {
        CheckReachNow(setup, member);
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
        if (member is not { Present: true })
            return;

        var deformer = plugin.Deformer;
        var targetName = Plugin.Targets.Target?.Name.TextValue ?? string.Empty;
        SceneMember? other = null;
        var nearest = 6f;
        foreach (var candidate in deformer.Scene)
        {
            if (ReferenceEquals(candidate, member) || !candidate.Present)
                continue;

            var distance = Together.Apart(member.Runtime, candidate.Runtime);
            if (candidate.Name == targetName && float.IsFinite(distance))
            {
                (other, nearest) = (candidate, distance);
                break;
            }

            if (distance < nearest)
                (other, nearest) = (candidate, distance);
        }

        if (other == null)
            return;

        reachWith = other.Name;
        var offers = false;
        foreach (var spot in other.Runtime.Spots)
            offers |= spot.Setup.Enabled && spot.Found && (!spot.Adult || (Config.AdultContent && !member.Runtime.NoAdult && !other.Runtime.NoAdult));

        var paired = other.FromPairs;
        reachChecks.Add((Config.OffWords, Config.Works));
        reachChecks.Add(("Your hands are off: switch them on at the top of the Touch tab.", (setup.Hands ?? []).Exists(hand => hand.Enabled)));
        if (other.Received is { Close: Pairing.PairClose.HandsOff } sent)
        {
            var own = sent.Whose.Length == 0 || Pairing.PairRules.IsOwn(Config, plugin.Pairing.Identity, sent.Whose);
            reachChecks.Add(($"You picked Hands off for {(own ? other.Name : "everyone else")}, on the Pairs page.", false));
        }
        else
        {
            reachChecks.Add(($"You don't link with {other.Name}: see Who my hands and parts work with in Settings, General.", deformer.MayLink(member, other)));
            reachChecks.Add((paired
                ? $"{other.Name} allows no places yet. They pick them on their Touch page."
                : $"{other.Name} allows no places yet. Ask them to pair, or set them up by hand (Settings, Help and fixes, Developer tools).", offers));
        }

        reachChecks.Add(($"Stand closer to {other.Name}.", nearest < 1.2f));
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
        if (member == null || !member.Present || !Config.Works)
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
        if (member is not { Present: true } || !Config.Works)
            return (string.Empty, string.Empty);
        if (!setup.Enabled)
            return ("hand is off", "hand is off");

        foreach (var hand in member.Runtime.Hands)
        {
            if (!ReferenceEquals(hand.Setup, setup))
                continue;

            // A companion's is held there as by the mouse, and rests there where it may not be held.
            if (hand.Use == HandUse.Placed || (hand.Use == HandUse.Act && hand.Act is { } act && act.Target.Label == setup.PinTo && act.Spot.Setup.Name == setup.PinSpot))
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
