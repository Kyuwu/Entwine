using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> Touch: what the mouse does (Keep mouse on, Place hands), then everything a hand can do with another character, one row each in the order they get a hand, with what each is doing right now. </summary>
internal sealed partial class PartsEditor
{
    private const string OrderHelp =
        "A hand does one thing at a time. The highest row that wants it gets it, and keeps it until done. Petting and holding take it at once.";

    private static readonly string[] HugArmsChoices = ["By height", "Over the shoulders", "Round the waist"];

    private HandUse? touchAdjust;

    private readonly List<(string Hand, string What)> nowHolding = new();
    private readonly List<(string Hand, string Owner, string Place)> nowPlaced = new(), nowReach = new();
    private readonly List<(string Hand, string What)> nowAct = new();

    private static readonly string[] KeyWords = ["no key", "Alt", "Ctrl", "Shift"];

    private bool hugArms, hugPlaced;

    private readonly List<string> withoutPlaces = new();

    /// <summary> The card's title on the user's own card. </summary>
    internal const string TouchTitle = "How I touch";

    /// <summary> The two buttons of the action bar at the top of the user's own card. </summary>
    internal const string KeepOnLabel = "Keep mouse on", PlaceLabel = "Place hands", PlacingLabel = "Done placing";

    /// <summary> The button on "Where others may touch me" that opens the sliders that move a place. </summary>
    internal const string MovePlaceLabel = "Move a place";

    private readonly Phrases touchWords = new();

    /// <summary> For the checks: the action bar as last drawn: whether Keep mouse on and Place hands were lit and could be pressed, and what Place said. </summary>
    internal static (bool Drawn, bool KeepOnLit, bool KeepOnPressable, bool PlaceLit, bool PlacePressable, string Place, Vector2 KeepOnAt, Vector2 PlaceAt) TouchBarSeen { get; set; }

    /// <summary> At the top of the user's own card: the two things the mouse does, as buttons with words. </summary>
    private void DrawTouchBar(bool live)
    {
        var acts = plugin.Acts;
        var placer = plugin.Placer;
        ImGui.BeginDisabled(!live);
        if (Ui.Button(KeepOnLabel, FontAwesomeIcon.HandRock, primary: acts.KeepOn && live,
                tooltip: acts.KeepOn
                    ? "On: click others to pet and hold them, no key needed. Press again to give the mouse back to the game."
                    : "Click others to pet and hold them without holding a key, until you press it again. It stays on with this window shut.\n"
                      + "Also /entwine touch, a key (Settings, Keys), or shift-click Entwine in the server info bar."))
            acts.KeepOn = !acts.KeepOn;
        GuideMarks.Item("touch-keepon");
        var keepOnAt = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;

        ImGui.SameLine(0f, 6f * S);
        var placing = placer.Active && live;
        var place = placing ? PlacingLabel : PlaceLabel;
        if (Ui.Button(placing ? PlacingLabel + "###place" : PlaceLabel + "###place", FontAwesomeIcon.HandPointer, primary: placing,
                tooltip: placing ? "Stops placing hands. Placed hands stay where they are." : "Shows your hands as pink handles. Drag one onto a blue ring on someone."))
            placer.Toggle();
        GuideMarks.Item("touch-place");
        var placeAt = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
        ImGui.EndDisabled();
        TouchBarSeen = (true, acts.KeepOn, live, placing, live, place, keepOnAt, placeAt);
        ImGui.Dummy(new Vector2(0f, 2f * S));
    }

    private void DrawTouchCard(CharacterSetup setup, SceneMember? member, HashSet<string>? has, bool mine, string name)
    {
        var hands = setup.Hands ?? [];
        var touching = hands.Count > 0 && hands.TrueForAll(h => h.Touch);
        var spotsOn = false;
        foreach (var spot in setup.Spots ?? [])
            spotsOn |= spot.Enabled;

        if (mine && GuideMarks.TakeScroll("mine-touch"))
            ImGui.SetScrollY(MathF.Max(0f, ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y));

        var handsOff = hands.FindAll(h => !h.Enabled);
        var noHands = hands.Count > 0 && handsOff.Count == hands.Count;
        if (Ui.BeginCard("touch", (touching || setup.Hugs) && !noHands ? Theme.Blend(0.5f) : null, mine ? "mine-touch" : null))
        {
            Ui.Icon(FontAwesomeIcon.HandHoldingHeart, Theme.Blend(0.5f));
            ImGui.SameLine(0f, 7f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(mine ? TouchTitle : touchWords.Get(0, name, string.Empty, static (a, _) => $"How {a} touches"));

            Ui.Help(OrderHelp);
            Ui.RowLine();
            if (mine)
                DrawTouchBar(Config.Enabled);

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
                var room = ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(button).X - 2f * ImGui.GetStyle().FramePadding.X - ImGui.GetStyle().ItemSpacing.X;
                Ui.Icon(FontAwesomeIcon.HandPaper, Theme.Warn);
                ImGui.SameLine(0f, 7f * S);
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Warn, Ui.Fit(words, room - ImGui.GetFrameHeight()));
                if (ImGui.IsItemHovered())
                    Ui.Tooltip(mine ? "Hands are switched on and off under Body, Fine-tune, or with their key." : "Hands are switched on and off under Body, Fine-tune.");
                TouchNoticeSeen = words;
                ImGui.SameLine();
                if (Ui.Button(button))
                {
                    foreach (var hand in handsOff)
                        PartTemplates.SetOn(hand, true);
                    Config.Save();
                }
            }

            if (noHands)
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * 0.45f);

            var hugPartner = Gather(member);
            var uses = LinkEngine.HandOrder;
            for (var i = 0; i < uses.Length; i++)
            {
                ImGui.PushID(i);
                switch (uses[i])
                {
                    case HandUse.Act:
                        DrawActRow(setup, mine, name);
                        break;
                    case HandUse.Placed:
                        DrawPlacedRow(setup, member, mine, live, name);
                        break;
                    case HandUse.Hug:
                        DrawHugRow(setup, hugPartner, mine, name);
                        break;
                    case HandUse.Holding:
                        DrawHoldingRow(setup, hands, mine, name);
                        break;
                    case HandUse.Reach:
                        DrawReachRow(hands, ref touching, mine, name);
                        break;
                }

                ImGui.PopID();
            }

            if (noHands)
                ImGui.PopStyleVar();

            if (mine)
                DrawReachCheck(setup, member, touching);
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
        ImGui.TextUnformatted(Ui.Fit(mine ? "Where others may touch me" : $"Where others may touch {name}", ImGui.GetContentRegionAvail().X - 2f * ImGui.GetFrameHeight() - Ui.ButtonWidth(MovePlaceLabel)));
        Ui.Help(mine
            ? "Where other hands may rest, pet and hold you: one switch for the everyday places, one for the adult ones. Under them you see who is touching you where."
            : $"Where other hands may rest, pet and hold {name}: one switch for the everyday places, one for the adult ones. Under them you see who is touching where.");

        var adult = Config.AdultContent && !(member?.Runtime.NoAdult ?? false);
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
        DrawPlaceSwitches(setup, member, has, adult, mine, name);
        if (mine)
            GuideMarks.Row("touch-places", placesTop);

        if (adjustingPlace != null)
            DrawPlaceAdjust(setup, member, has != null, adjustable);
        Ui.EndCard();
    }

    private readonly List<(string Words, bool Ok)> reachChecks = new();
    private string reachWith = string.Empty;
    private double reachCheckedAt = double.NegativeInfinity;

    /// <summary> Under the user's own hands: why they do not reach out to the one nearby (the target, or else the nearest within a few metres), item by item, when something is missing. </summary>
    private void DrawReachCheck(CharacterSetup setup, SceneMember? member, bool touching)
    {
        var now = ImGui.GetTime();
        if (now - reachCheckedAt > 0.25)
        {
            reachCheckedAt = now;
            CheckReach(setup, member, touching);
        }

        if (reachWith.Length == 0)
            return;

        Ui.RowLine();

        // Off as it comes: one quiet line with a button, not a list of what is missing.
        if (!touching)
        {
            const string turnOn = "Turn on###reach-on";
            var right = ImGui.GetContentRegionMax().X;
            var width = Ui.ButtonWidth("Turn on");
            ImGui.PushTextWrapPos(right - width - 8f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Faint, ReachOffLine);
            ImGui.PopTextWrapPos();
            ImGui.SameLine(right - width);
            if (Ui.Button(turnOn, tooltip: "Your free hands rest on places others allow when you stand close."))
            {
                foreach (var hand in setup.Hands ?? [])
                    hand.Touch = true;
                Config.Save();
            }

            return;
        }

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

    /// <summary> Under the user's own hands while Reaching out is off and someone is near. </summary>
    internal const string ReachOffLine = "Reaching out is off: your hands only take hold of hands that come close.";

    // Made when the checks are made, a few times a second, not every frame.
    private string reachAllSet = string.Empty, reachWhy = string.Empty;
    private int reachBad;

    /// <summary> Fills <see cref="reachChecks"/> for the one nearby; <see cref="reachWith"/> empty with nobody near. </summary>
    private void CheckReach(CharacterSetup setup, SceneMember? member, bool touching)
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
        reachChecks.Add(("Your hands are off: switch them on under Body, Fine-tune.", (setup.Hands ?? []).Exists(hand => hand.Enabled)));
        reachChecks.Add(("Reaching out is off: switch it on above.", touching));
        reachChecks.Add(($"You don't link with {other.Name}: see Who my hands and parts work with in Settings, General.", deformer.MayLink(member, other)));
        reachChecks.Add((paired
            ? $"{other.Name} allows no places yet. They pick them under Where others may touch me."
            : $"{other.Name} allows no places yet. Pair with them, or set them up by hand (Settings, Help and fixes, Developer tools).", offers));
        reachChecks.Add(($"Stand closer to {other.Name}.", System.Numerics.Vector3.Distance(theirs.RootPosition, mine.RootPosition) < 1.2f));
        reachBad = reachChecks.FindAll(check => !check.Ok).Count;
        reachAllSet = $"All set with {reachWith}: your free hands reach out when you stand close.";
        reachWhy = $"Why your hands don't reach out to {reachWith}:";
    }

    /// <summary> Sorts out what each hand is doing this frame, by what moves it as the link engine says: the same as decides it. </summary>
    private Member? Gather(SceneMember? member)
    {
        nowPlaced.Clear();
        nowHolding.Clear();
        nowReach.Clear();
        nowAct.Clear();
        hugArms = hugPlaced = false;
        if (member == null || !member.Present || !Config.Enabled)
            return null;

        var runtime = member.Runtime;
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
                    nowAct.Add((hand.Setup.Name, ReferenceEquals(act.Target, runtime) ? $"your own {act.Spot.Setup.Name.ToLowerInvariant()}" : $"{act.Target.Label}'s {act.Spot.Setup.Name.ToLowerInvariant()}"));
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
                nowAct.Add((foot.Setup.Name, $"{act.Target.Label}'s {act.Spot.Setup.Name.ToLowerInvariant()}"));
        }

        return hugged;
    }

    /// <summary> The hands one row has, in a line: "Right hand holds Mira Sol" for one, "Right: Mira Sol, Left: Brio Two" for more, so two still fit beside the row's name. </summary>
    private static string Line(List<(string Hand, string What)> now, string verb)
    {
        if (now.Count == 1)
            return $"{now[0].Hand} {verb} {now[0].What}";

        var parts = new string[now.Count];
        for (var i = 0; i < now.Count; i++)
        {
            var hand = now[i].Hand;
            parts[i] = $"{(hand.EndsWith(" hand", StringComparison.Ordinal) ? hand[..^5] : hand)}: {now[i].What}";
        }

        return string.Join(", ", parts);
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

    /// <summary> What the placed hands are on, in a line that fits <paramref name="width"/>: the place's own name, side and all, as Body and Overview name it. </summary>
    private static string PlacedLine(List<(string Hand, string Owner, string Place)> nowPlaced, float width, out string whole, out string below)
    {
        var lines = new string[nowPlaced.Count];
        for (var i = 0; i < nowPlaced.Count; i++)
            lines[i] = $"{nowPlaced[i].Hand} on {nowPlaced[i].Owner}'s {nowPlaced[i].Place}";
        whole = string.Join("\n", lines);
        below = string.Empty;

        var (hand, _, place) = nowPlaced[0];
        var shortHand = hand.EndsWith(" hand", StringComparison.Ordinal) ? hand[..^5] : hand;
        string[] tries;
        string list;
        if (nowPlaced.Count == 1)
        {
            list = place;
            tries = [lines[0], $"{hand} on {place}", $"{shortHand}: {place}"];
        }
        else
        {
            var both = new string[nowPlaced.Count];
            for (var i = 0; i < nowPlaced.Count; i++)
            {
                var name = nowPlaced[i].Hand;
                both[i] = $"{(name.EndsWith(" hand", StringComparison.Ordinal) ? name[..^5] : name)}: {nowPlaced[i].Place}";
            }

            list = string.Join(", ", both);
            tries = [list, $"{nowPlaced.Count} hands: {shortHand} on {place}, ...", $"{nowPlaced.Count} hands: {place}, ..."];
        }

        foreach (var text in tries)
        {
            if (ImGui.CalcTextSize(text).X <= width)
                return text;
        }

        below = list;
        return nowPlaced.Count == 1 ? $"{hand} on" : $"{nowPlaced.Count} hands on";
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

    /// <summary> The characters here the user's hands may be put on that offer no place at all, so dragging a hand to them finds no ring: none switched on, or none on that body. </summary>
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
        "Hands only go where the other person allows. They pick places on their Touch card, under \"Where others may touch me\".";

    /// <summary> The left part of one row: its name, and what it is doing. A row under another (sub) hangs off it with a short line. </summary>
    private void OrderRow(string label, string tip, bool on, bool active, string status, Vector4 colour, float statusEnd, string? statusTip = null, bool sub = false)
    {
        var start = ImGui.GetCursorPosX();
        if (sub)
        {
            var frame = ImGui.GetFrameHeight();
            var corner = ImGui.GetCursorScreenPos();
            var side = 22f * S;
            ImGui.Dummy(new Vector2(side, frame));
            var list = ImGui.GetWindowDrawList();
            var centre = Ui.Crisp(corner + new Vector2(side * 0.5f, frame * 0.5f));
            var ink = Theme.U32(Theme.Faint, 0.8f);
            var thick = 1.3f * S;
            var above = Ui.Crisp(corner - new Vector2(0f, ImGui.GetStyle().ItemSpacing.Y)).Y;
            Ui.Line(list, new Vector2(centre.X, above), new Vector2(centre.X, centre.Y + thick * 0.5f), ink, thick);
            Ui.Line(list, centre, centre + new Vector2(8.5f * S, 0f), ink, thick);
            ImGui.SameLine(0f, 7f * S);
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(on || active ? Theme.Text : Theme.Muted, label);
        if (ImGui.IsItemHovered())
            Ui.Tooltip(tip);

        var statusX = start + 132f * S;
        ImGui.SameLine(statusX);
        var shown = Ui.Fit(status, statusEnd - 8f * S - statusX);
        TouchRowsSeen?.Add(new TouchRowSeen { Label = label, Status = shown, On = on });
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(colour, shown);
        if (ImGui.IsItemHovered() && (statusTip != null || !ReferenceEquals(shown, status)))
            Ui.Tooltip(statusTip ?? status);
    }

    /// <summary> Where the two controls at the right of a row go: its one small button, and the switch after it. </summary>
    private (float Button, float Switch) RowControls()
    {
        var switchX = ImGui.GetContentRegionMax().X - Ui.SwitchSize.X;
        return (switchX - 4f * S - ImGui.GetFrameHeight(), switchX);
    }

    /// <summary> The sliders button of a row: opens its rarely used setting under it, and closes it again. </summary>
    private void AdjustButton(HandUse use, float x, bool can)
    {
        var open = touchAdjust == use;
        ImGui.SameLine(x);
        ImGui.BeginDisabled(!can && !open);
        if (Ui.IconButton("adjust", open ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.SlidersH, open ? "Close" : "Adjust", open ? Theme.Pink : null))
            touchAdjust = open ? null : use;
        ImGui.EndDisabled();
        SeenButton(open, can || open);
    }

    /// <summary> The switch of a row, in the column of the switches. </summary>
    private static bool RowSwitch(string id, ref bool on, float x)
    {
        ImGui.SameLine(x);
        var flipped = Ui.Switch(id, ref on, Theme.Blend(0.5f));
        if (TouchRowsSeen is [.., var row])
            (row.SwitchX, row.On) = (ImGui.GetItemRectMin().X, on);
        return flipped;
    }

    /// <summary> For the preview's checks only: while not null, every row of the Touch card adds what it showed. </summary>
    internal static List<TouchRowSeen>? TouchRowsSeen { get; set; }

    /// <summary> For the checks: what the card last said above its rows about hands that are switched off, or null. </summary>
    internal static string? TouchNoticeSeen { get; private set; }

    /// <summary> One row as drawn: its name and words, where its small button and its switch are (NaN for none), and their state. </summary>
    internal sealed class TouchRowSeen
    {
        public string Label = string.Empty;
        public string Status = string.Empty;
        public float ButtonX = float.NaN;
        public float SwitchX = float.NaN;
        public bool Lit;
        public bool Pressable;
        public bool On;

        /// <summary> A row with a choice instead of a switch: where its right edge is, what it shows, and whether it is greyed. </summary>
        public float RightX = float.NaN;
        public string Choice = string.Empty;
        public bool Greyed;
    }

    private static void SeenButton(bool lit, bool pressable)
    {
        if (TouchRowsSeen is [.., var row])
            (row.ButtonX, row.Lit, row.Pressable) = (ImGui.GetItemRectMin().X, lit, pressable);
    }

    /// <summary> Petting and holding: what the hand's own player does with the mouse, which comes before everything else. </summary>
    private void DrawActRow(CharacterSetup setup, bool mine, string name)
    {
        var (buttonX, switchX) = RowControls();
        var rowTop = ImGui.GetCursorScreenPos();
        var acts = plugin.Acts;
        var one = KeyWords[Math.Clamp(Config.ActKey, 0, KeyWords.Length - 1)];
        var both = KeyWords[Math.Clamp(Config.ActBothKey, 0, KeyWords.Length - 1)];
        var statusEnd = mine ? buttonX : switchX + Ui.SwitchSize.X;

        var feet = Config.TouchWith == Configuration.TouchFeet;
        var click = feet ? "click with a foot" : "click someone";
        var how = Config.ActKey > 0 ? $"hold {one}, {click}" : Config.ActBothKey > 0 ? $"hold {both}, {click}" : $"press {KeepOnLabel}";
        var (text, colour) = nowAct.Count > 0 ? (Line(nowAct, "on"), Theme.Blend(0.5f))
            : !mine ? ("when its player does", Theme.Muted)
            : acts.KeepOn ? (acts.Status.Length > 0 ? acts.Status : feet ? "click with a foot" : "click on someone", Theme.Blue)
            : (how, Theme.Muted);
        OrderRow("Pet and hold",
            mine
                ? $"Hold {one} and click someone to pet, where they allow it. Keep the mouse button down to hold, and drag to move your hand.\n"
                  + $"Left button: left hand. Right button: right hand. {both}: both hands. Keys: Settings, Keys."
                : $"{name}'s player petting and holding with the mouse.",
            true, nowAct.Count > 0, text, colour, switchX + Ui.SwitchSize.X);

        if (!mine)
            return;

        GuideMarks.Row("touch-acts", rowTop);
        DrawLimbRow(true, statusEnd);
        DrawMarksRow(statusEnd);
        DrawSelfRow(setup, switchX, statusEnd);
        DrawRealSkinRow(switchX, statusEnd);

        if (Config.PairingEnabled && plugin.Pairing.State == Pairing.MailboxState.Reachable && !plugin.Pairing.LiveCarried)
        {
            ImGui.Indent(29f * S);
            Ui.Wrapped(OldMailboxNote, Theme.Faint);
            ImGui.Unindent(29f * S);
        }
    }

    /// <summary> The name of the row under Pet and hold for the user's own body. </summary>
    internal const string SelfRowLabel = "Touch myself";

    /// <summary> The name of the row under Pet and hold that picks hands or feet, and the switch for feet among the places. </summary>
    internal const string LimbRowLabel = "Touch with", FeetChipLabel = "Feet too";

    /// <summary> For the checks: how the switch for feet among the places stood. </summary>
    internal static bool? FeetChipSeen { get; private set; }

    private static readonly string[] LimbNames = ["Hands", "Feet", "Auto"];
    private static readonly FontAwesomeIcon[] LimbIcons = [FontAwesomeIcon.HandPaper, FontAwesomeIcon.ShoePrints, FontAwesomeIcon.Magic];

    /// <summary> Under Pet and hold, on the user's own card: whether a click pets and holds with the hands or the feet. </summary>
    private void DrawLimbRow(bool on, float statusEnd)
    {
        var one = Config.ActKey > 0 ? KeyWords[Math.Clamp(Config.ActKey, 0, KeyWords.Length - 1)] : null;
        var both = Config.ActBothKey > 0 ? KeyWords[Math.Clamp(Config.ActBothKey, 0, KeyWords.Length - 1)] : null;
        var tip = "Hands: clicks pet and hold with your hands.\n"
                  + "Feet: with your feet. Left button: left foot. Right button: right foot."
                  + (both != null ? $" {both}: both feet." : string.Empty) + " A foot only goes as far as its leg: sit or lie close.\n"
                  + (Config.AdultContent ? "On a penis one foot strokes it." + (both != null ? $" With {both}, both feet take it between them." : string.Empty) + "\n" : string.Empty)
                  + "Auto: a hand where a hand gets there, a foot where only a foot does. The mark by the mouse shows which.\n"
                  + "Each of these in turn: /entwine feet, a key (Settings, Keys), or a middle click while "
                  + (one != null ? $"you hold {one} or Keep on is on." : "Keep on is on.");
        var width = Ui.ChoicePillWidth(LimbNames, LimbIcons);
        var pillX = ImGui.GetContentRegionMax().X - width;
        OrderRow(LimbRowLabel, tip, on, false, string.Empty, Theme.Faint, MathF.Min(statusEnd, pillX), sub: true);
        ImGui.SameLine(pillX);
        ImGui.BeginDisabled(!on);
        var with = Math.Clamp(Config.TouchWith, 0, LimbNames.Length - 1);
        var picked = Ui.ChoicePill("limbs", with, LimbNames, LimbIcons, Theme.Blend(0.5f), tip);
        ImGui.EndDisabled();
        if (TouchRowsSeen is [.., var row])
            (row.RightX, row.Choice, row.Greyed) = (ImGui.GetItemRectMax().X, LimbNames[picked], !on);
        if (picked == with)
            return;

        plugin.Acts.Stop();
        Config.TouchWith = picked;
        Config.Save();
        FileLog.Write($"clicks use {Plugin.LimbWord(picked)} by the Touch tab");
    }

    /// <summary> The name of the row under Pet and hold that picks the marks over others while petting. </summary>
    internal const string MarksRowLabel = "Marks while petting";

    private static readonly FontAwesomeIcon[] MarkIcons = [FontAwesomeIcon.EyeSlash, FontAwesomeIcon.MousePointer, FontAwesomeIcon.DotCircle];

    private const string MarksHelp = "While your pet key is held, or Keep mouse on is on.\n"
                                     + "Outline: a thin line round the place under the mouse, pink where your hand gets there.\n"
                                     + "Rings: a ring on every place others allow.";

    /// <summary> Under Pet and hold, on the user's own card: the marks drawn over others while petting. </summary>
    private void DrawMarksRow(float statusEnd)
    {
        var width = Ui.ChoicePillWidth(ActInput.RingNames, MarkIcons);
        var pillX = ImGui.GetContentRegionMax().X - width;
        OrderRow(MarksRowLabel, MarksHelp, true, false, string.Empty, Theme.Faint, MathF.Min(statusEnd, pillX), sub: true);
        Ui.RowsSeen?.Add((MarksRowLabel, ActInput.RingNames));
        ImGui.SameLine(pillX);
        var now = Math.Clamp(Config.ActRings, 0, ActInput.RingNames.Length - 1);
        var picked = Ui.ChoicePill("marks", now, ActInput.RingNames, MarkIcons, Theme.Blend(0.5f), MarksHelp);
        if (TouchRowsSeen is [.., var row])
            (row.RightX, row.Choice, row.Greyed) = (ImGui.GetItemRectMax().X, ActInput.RingNames[picked], false);
        if (picked == now)
            return;

        Config.ActRings = picked;
        Config.Save();
    }

    /// <summary> Under Pet and hold while the mailbox is too old for live boxes. </summary>
    private const string OldMailboxNote = "Your pairs can't see your pets yet: the pairing server needs an update. It still works on your screen.";

    private const string SelfHelp = "Pet and hold your own body with the mouse, like you do others. Only the places your hands can reach.";

    /// <summary> Under Pet and hold, on the user's own card while that is on: the mouse on the user's own body too. </summary>
    private void DrawSelfRow(CharacterSetup setup, float switchX, float statusEnd)
    {
        var on = Config.ActsOnSelf;

        var places = false;
        foreach (var spot in setup.Spots ?? [])
            places |= spot.Template is not (PartTemplates.Shoulders or PartTemplates.UpperArms);

        var (text, colour, tip) = !on ? (string.Empty, Theme.Faint, (string?)null)
            : !places ? ("no places yet", Theme.Warn, "Your places are the ones under \"Where others may touch me\". Switched off there, they still work for you.")
            : ("where your hands reach", Theme.Muted, null);
        OrderRow(SelfRowLabel, SelfHelp, on, false, text, colour, statusEnd, tip, sub: true);
        if (RowSwitch("##self", ref on, switchX))
        {
            Config.ActsOnSelf = on;
            Config.Save();
        }
    }

    /// <summary> The name of the row under Pet and hold for hands going by the real skin. </summary>
    internal const string RealSkinRowLabel = "Real skin";

    private const string RealSkinHelp = "Hands rest on the skin your models really have, yours and theirs, clothes and hair too: no sinking in, no gap, and fingers kept off a neck beside a shoulder.\n"
                                        + "Off: hands go by the shapes guessed from the places, as before.";

    /// <summary> Under Pet and hold: hands going by the skin the models really show (see Deform.TouchSkin), or by the guessed shapes. </summary>
    private void DrawRealSkinRow(float switchX, float statusEnd)
    {
        var on = Config.TouchRealSkin;
        var (text, colour) = on ? ("hands keep to the skin", Theme.Muted) : ("guessed shapes", Theme.Faint);
        OrderRow(RealSkinRowLabel, RealSkinHelp, on, false, text, colour, statusEnd, sub: true);
        if (RowSwitch("##realskin", ref on, switchX))
        {
            Config.TouchRealSkin = on;
            Config.Save();
        }
    }

    /// <summary> 1: hands the user put somewhere by dragging, and the way to put them there. </summary>
    private void DrawPlacedRow(CharacterSetup setup, SceneMember? member, bool mine, bool live, string name)
    {
        var placer = plugin.Placer;
        if (placer.Active && !live)
            placer.Toggle();

        var hands = setup.Hands ?? [];
        var pins = 0;
        var waitingCount = 0;
        var waiting = string.Empty;
        var waitingShort = string.Empty;
        var where = string.Empty;
        var whyNot = string.Empty;
        foreach (var hand in hands)
        {
            if (hand.PinTo.Length == 0 || (hand.PinAdult && !Config.AdultContent))
                continue;

            pins++;
            where += (where.Length > 0 ? "\n" : string.Empty) + $"{hand.Name} on {hand.PinTo}'s {hand.PinSpot.ToLowerInvariant()}";
            var (full, brief) = WaitingWhy(member, hand);
            if (full.Length == 0)
                continue;

            if (waitingCount++ == 0)
                (waiting, waitingShort) = (full, brief);
            whyNot += (whyNot.Length > 0 ? "; " : string.Empty) + $"{hand.Name} ({full})";
        }

        var placing = mine && live && placer.Active;
        var switchX = RowControls().Switch;

        var statusEnd = switchX + Ui.SwitchSize.X;

        string? tip = null;
        if (pins > 0 && live && waitingCount > 0)
        {
            tip = pins == 1
                ? $"{where}\n\nNot there now: {waiting}. It goes back when it can."
                : $"{where}\n\nNot there now: {whyNot}. {(waitingCount == 1 ? "It goes" : "They go")} back when it can.";
        }
        else if (pins > 0)
        {
            tip = where;
        }

        string text;
        Vector4 colour;
        var below = string.Empty;
        if (nowPlaced.Count > 0)
        {
            var width = StatusWidth(statusEnd);
            text = PlacedLine(nowPlaced, width, out var whole, out below);
            if (live && waitingCount > 0)
            {
                var also = $"{waitingCount} waiting";
                if (below.Length == 0 && ImGui.CalcTextSize($"{text}, {also}").X <= width)
                {
                    text = $"{text}, {also}";
                }
                else
                {
                    var shorter = PlacedLine(nowPlaced, width - ImGui.CalcTextSize($", {also}").X, out _, out var shorterBelow);
                    if (shorterBelow.Length == 0 && !shorter.EndsWith(" on", StringComparison.Ordinal))
                    {
                        text = $"{shorter}, {also}";
                        below = string.Empty;
                    }
                    else
                    {
                        below = below.Length > 0 ? $"{below}, {also}" : also;
                    }
                }
            }

            colour = Theme.Blend(0.5f);
            tip ??= whole;
        }
        else
        {
            (text, colour) = placing ? ("placing", Theme.Blue)
                : pins > 0 && live && waiting.Length > 0
                    ? (ImGui.CalcTextSize($"waiting: {waiting}").X <= StatusWidth(statusEnd) ? $"waiting: {waiting}" : $"waiting: {waitingShort}", Theme.Muted)
                : pins > 0 ? (Words.Count(pins, "hand") + " placed", Theme.Muted)
                : ("none", Theme.Faint);
            if (placing)
                tip = null;
        }

        var rowStart = ImGui.GetCursorPosX();
        OrderRow("Placed hand",
            mine
                ? "A hand you dragged onto someone. It stays while you are close, also in a hug, until you lift it. Your pairs see it too."
                : $"A hand {name}'s player dragged onto someone.",
            true, nowPlaced.Count > 0, text, colour, statusEnd, tip);

        void Below()
        {
            if (below.Length == 0)
                return;

            ImGui.SetCursorPosX(rowStart + 132f * S);
            ImGui.PushTextWrapPos(ImGui.GetContentRegionMax().X);
            ImGui.TextColored(colour, below);
            ImGui.PopTextWrapPos();
            if (tip != null && ImGui.IsItemHovered())
                Ui.Tooltip(tip);
        }

        Below();
        if (!placing)
            return;

        placer.MarkShown();
        var indent = 29f * S;
        ImGui.Indent(indent);
        Ui.Wrapped(placer.Message.Length > 0 ? placer.Message : "Drag a pink handle onto a blue ring in the game.", Theme.Blue);

        if (placer.ShaftOffered)
            Ui.Wrapped("The penis has no ring: hands aren't placed there. Pet or hold it with the mouse instead (Pet and hold, above).", Theme.Muted);

        GatherWithoutPlaces(member);
        if (withoutPlaces.Count > 0)
        {
            var room = ImGui.GetContentRegionAvail().X - ImGui.GetTextLineHeight() - 8f * S;
            var shown = WithoutPlacesLine(room, out var shortened);
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Muted, shown);
            if (shortened && ImGui.IsItemHovered())
                Ui.Tooltip($"No places yet: {string.Join(", ", withoutPlaces)}.\n\n{WithoutPlacesHelp}");
            Ui.Help(WithoutPlacesHelp);
        }

        for (var i = 0; i < hands.Count; i++)
        {
            var hand = hands[i];
            if (hand.PinTo.Length == 0 || (hand.PinAdult && !Config.AdultContent))
                continue;

            ImGui.PushID($"pin{i}");
            var lift = RowControls().Button;
            var (whyFull, whyShort) = WaitingWhy(member, hand);
            var whole = $"{hand.Name} on {hand.PinTo}'s {hand.PinSpot.ToLowerInvariant()}";
            var why = whyFull;
            var room = lift - 8f * S - ImGui.GetCursorPosX();
            var withoutOwner = $"{hand.Name} on {hand.PinSpot.ToLowerInvariant()}";
            if (why.Length > 0 && ImGui.CalcTextSize(withoutOwner).X + ImGui.CalcTextSize(why).X + 10f * S > room)
                why = whyShort;
            var whyWidth = why.Length > 0 ? ImGui.CalcTextSize(why).X + 10f * S : 0f;
            ImGui.AlignTextToFramePadding();
            var pinText = PinLine(hand, room - whyWidth, out var shortened);
            ImGui.TextColored(Theme.Muted, pinText);
            if (shortened && ImGui.IsItemHovered())
                Ui.Tooltip(whyFull.Length > 0 ? $"{whole}\n\nNot there now: {whyFull}." : whole);
            if (why.Length > 0)
            {
                ImGui.SameLine(lift - whyWidth);
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Faint, why);
                if (ImGui.IsItemHovered())
                    Ui.Tooltip($"Not there now: {whyFull}. It goes back when it can.");
            }

            ImGui.SameLine(lift);
            if (Ui.IconButton("lift", FontAwesomeIcon.Times, "Lift this hand. Dragging it into empty space does the same."))
            {
                hand.PinTo = hand.PinSpot = string.Empty;
                hand.PinAdult = false;
                Config.Save();
            }

            ImGui.PopID();
        }

        ImGui.Unindent(indent);
    }

    /// <summary> How much room a row's status has, from where <see cref="OrderRow"/> puts it to <paramref name="statusEnd"/>. </summary>
    private float StatusWidth(float statusEnd) => statusEnd - 8f * S - (ImGui.GetCursorPosX() + 132f * S);

    /// <summary> 2: hugs, and under its sliders where the arms go. </summary>
    private void DrawHugRow(CharacterSetup setup, Member? hugPartner, bool mine, string name)
    {
        var (adjustX, switchX) = RowControls();
        var rowTop = ImGui.GetCursorScreenPos();
        var hugs = setup.Hugs;

        var (text, colour) = hugPartner != null && hugArms ? ($"hugging {hugPartner.Label}", Theme.Blend(0.5f))
            : hugPartner != null ? ($"leaning in with {hugPartner.Label}{(hugPlaced ? " (hands placed)" : string.Empty)}", Theme.Muted)
            : hugs ? ("face to face, close", Theme.Muted)
            : (string.Empty, Theme.Faint);
        string? tip = null;
        if (hugPartner != null && !hugArms && ImGui.CalcTextSize(text).X > StatusWidth(adjustX))
        {
            tip = $"{text}: leaning in, hands stay where they were put.";
            text = hugPlaced ? "leaning in, hands placed" : "leaning in";
        }

        OrderRow("Hug",
            "Both need this on. Stand close, face to face, for a moment to hug. Step back to end it.",
            hugs, hugPartner != null && hugArms, text, colour, adjustX, tip);

        AdjustButton(HandUse.Hug, adjustX, hugs);
        if (RowSwitch("##hugs", ref hugs, switchX))
        {
            setup.Hugs = hugs;
            Config.Save();
        }

        if (mine)
            GuideMarks.Row("touch-hug", rowTop);

        if (touchAdjust != HandUse.Hug)
            return;

        BeginRowPanel(out var top);
        var arms = (int)setup.HugArms;
        if (Ui.ChoiceRow(mine ? "My arms go" : $"{name}'s arms go", "By height: the taller one goes over the shoulders.", ref arms, HugArmsChoices))
        {
            setup.HugArms = (HugArms)arms;
            Config.Save();
        }

        EndRowPanel(top);
    }

    /// <summary> 3: holding hands, which every hand does within its own distance; the distances under its sliders. </summary>
    private void DrawHoldingRow(CharacterSetup setup, List<HandSetup> hands, bool mine, string name)
    {
        var (adjustX, switchX) = RowControls();
        var rowTop = ImGui.GetCursorScreenPos();
        var holding = setup.Holding;
        var any = holding && hands.Exists(h => h.Enabled);
        string text;
        Vector4 colour;
        if (nowHolding.Count > 0)
        {
            (text, colour) = (Line(nowHolding, "holds"), Theme.Blend(0.5f));
        }
        else if (!holding)
        {
            (text, colour) = (string.Empty, Theme.Faint);
        }
        else if (!any)
        {
            (text, colour) = ("no hand is on", Theme.Faint);
        }
        else
        {
            var most = 0f;
            var least = float.MaxValue;
            foreach (var hand in hands)
            {
                if (!hand.Enabled)
                    continue;

                most = MathF.Max(most, hand.GrabDistance);
                least = MathF.Min(least, hand.GrabDistance);
            }

            text = MathF.Abs(most - least) < 0.005f ? $"within {most * 100f:F0} cm" : $"within {least * 100f:F0} to {most * 100f:F0} cm";
            colour = Theme.Muted;
        }

        OrderRow("Holding hands",
            mine
                ? "Hands that come close take hold, and let go when they drift apart. Off: no holding hands."
                : $"Hands that come close take hold. Off: {name}'s hands hold nobody's.",
            any, nowHolding.Count > 0, text, colour, adjustX);
        AdjustButton(HandUse.Holding, adjustX, any);
        if (RowSwitch("##holding", ref holding, switchX))
        {
            setup.Holding = holding;
            Config.Save();
        }

        if (mine)
            GuideMarks.Row("touch-holding", rowTop);

        if (touchAdjust != HandUse.Holding)
            return;

        var first = hands.Find(h => h.Enabled);
        if (first == null)
            return;

        BeginRowPanel(out var top);
        var grab = first.GrabDistance * 100f;
        if (Ui.SliderRow(TakesHoldLabel, "How close another hand must come before a hand takes hold. The same for every hand.",
                ref grab, 2f, 60f, "%.0f cm", Fresh(first).GrabDistance * 100f, out var letGo))
        {
            foreach (var hand in hands)
                hand.GrabDistance = grab / 100f;
        }

        if (letGo)
            Config.Save();
        EndRowPanel(top);
    }

    /// <summary> The one slider under Holding hands. </summary>
    internal const string TakesHoldLabel = "Takes hold within";

    /// <summary> 4: hands reaching out on their own to rest on others, and under its sliders how far. </summary>
    private void DrawReachRow(List<HandSetup> hands, ref bool touching, bool mine, string name)
    {
        var rowTop = ImGui.GetCursorScreenPos();
        var (adjustX, switchX) = RowControls();
        var whole = string.Empty;
        var below = string.Empty;
        var (text, colour) = nowReach.Count > 0 ? (PlacedLine(nowReach, StatusWidth(adjustX), out whole, out below), Theme.Blend(0.5f))
            : touching && hands.Count > 0 ? ($"within {hands[0].TouchDistance * 100f:F0} cm", Theme.Muted)
            : (string.Empty, Theme.Faint);
        var tip = nowReach.Count > 0 && text != whole ? whole : null;
        var rowStart = ImGui.GetCursorPosX();
        OrderRow("Reaching out",
            mine
                ? "A free hand rests on a place the other allows when you stand close, by itself. It lets go when you move apart.\n"
                  + "They pick their places under Where others may touch me; you pick yours in the card below."
                : $"{name}'s free hands rest on places others allow, when close.",
            touching, nowReach.Count > 0, text, colour, adjustX, tip);

        AdjustButton(HandUse.Reach, adjustX, touching);
        if (RowSwitch("##reach", ref touching, switchX))
        {
            foreach (var hand in hands)
                hand.Touch = touching;
            Config.Save();
        }

        if (mine)
            GuideMarks.Row("touch-reach", rowTop);

        if (below.Length > 0)
        {
            ImGui.SetCursorPosX(rowStart + 132f * S);
            ImGui.PushTextWrapPos(ImGui.GetContentRegionMax().X);
            ImGui.TextColored(colour, below);
            ImGui.PopTextWrapPos();
            if (tip != null && ImGui.IsItemHovered())
                Ui.Tooltip(tip);
        }

        if (touchAdjust != HandUse.Reach || hands.Count == 0)
            return;

        BeginRowPanel(out var top);
        var reach = hands[0].TouchDistance * 100f;
        if (Ui.SliderRow("How far they reach out", "How far a hand reaches from where the animation has it.", ref reach, 10f, 60f, "%.0f cm", Fresh(hands[0]).TouchDistance * 100f, out var letGo))
        {
            foreach (var hand in hands)
                hand.TouchDistance = reach / 100f;
        }

        if (letGo)
            Config.Save();
        EndRowPanel(top);
    }

    /// <summary> An inset block under a row, for its rarely used setting. </summary>
    private void BeginRowPanel(out Vector2 top)
    {
        top = ImGui.GetCursorScreenPos();
        ImGui.Indent(29f * S);
        ImGui.BeginGroup();
    }

    /// <summary> Ends the block, with a line down its left side so it reads as belonging to the row above. </summary>
    private void EndRowPanel(Vector2 top)
    {
        ImGui.EndGroup();
        ImGui.Unindent(29f * S);
        var bottom = ImGui.GetItemRectMax().Y;
        var x = top.X + 11f * S;
        ImGui.GetWindowDrawList().AddLine(new Vector2(x, top.Y + 2f * S), new Vector2(x, bottom), Theme.U32(Theme.Blend(0.5f), 0.5f), 2f * S);
        ImGui.Dummy(new Vector2(0f, 2f * S));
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

    /// <summary> What the two switches showed last, and who was touching where, for the checks: "SFW places: all, NSFW places: some" and the line under them. </summary>
    internal static string PlaceSwitchesSeen { get; private set; } = string.Empty;

    internal static string TouchedNowSeen { get; private set; } = string.Empty;

    private readonly List<(string Words, bool Adult)> touchesNow = new();
    private readonly List<string> placeWords = new();

    /// <summary> Two switches instead of one a place: the everyday places, and the ones for adults (only with adult content on). </summary>
    private void DrawPlaceSwitches(CharacterSetup setup, SceneMember? member, HashSet<string>? has, bool adult, bool mine, string name)
    {
        GatherTouches(member);
        var seen = string.Empty;
        for (var group = 0; group < (adult ? 2 : 1); group++)
        {
            var forAdults = group == 1;
            var (on, total) = (0, 0);
            placeWords.Clear();
            foreach (var template in PartTemplates.Spots)
            {
                if (template.Adult != forAdults || (has != null && !Array.TrueForAll(template.Needs, has.Contains)))
                    continue;

                total++;
                if (PartTemplates.IsOffered(setup, template.Id))
                    on++;
                placeWords.Add(template.Label.ToLowerInvariant());
            }

            var label = forAdults ? "NSFW places" : "SFW places";
            var all = total > 0 && on == total;
            FontAwesomeIcon? mark = on == 0 ? null : all ? FontAwesomeIcon.Check : FontAwesomeIcon.Minus;
            var touched = touchesNow.Exists(touch => touch.Adult == forAdults);
            var tip = $"{Listed(placeWords)}. " + (on == 0
                ? "Off: no other hand goes there."
                : all ? "On: other hands may rest, pet and hold there." : $"{on} of {total} are on. Click to switch all of them on.");
            seen += $"{(group > 0 ? ", " : string.Empty)}{label}: {(on == 0 ? "off" : all ? "all" : "some")}";

            if (group > 0)
                ImGui.SameLine(0f, 6f * S);
            if (Ui.Chip(label, mark, on > 0, touched ? Theme.Blue : Theme.Blend(0.5f), tip))
            {
                foreach (var template in PartTemplates.Spots)
                {
                    if (template.Adult == forAdults)
                        PartTemplates.SetOffered(setup, template.Id, !all);
                }

                Config.Save();
            }
        }

        ImGui.SameLine(0f, 6f * S);
        var feet = setup.FeetToo;
        if (Ui.Chip(FeetChipLabel, feet ? FontAwesomeIcon.Check : null, feet, Theme.Blend(0.5f),
                feet ? (mine ? "On: others may use their feet too, where their hands may." : $"On: feet may go where hands may on {name}.")
                    : (mine ? "Off: only hands, no feet on you." : $"Off: only hands, no feet on {name}.")))
        {
            setup.FeetToo = !feet;
            Config.Save();
        }

        PlaceSwitchesSeen = seen;
        FeetChipSeen = setup.FeetToo;
        TouchedNowSeen = string.Empty;
        if (member is not { Present: true })
            return;

        if (touchesNow.Count == 0)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Faint, mine ? "Nobody is touching you right now." : $"Nobody is touching {name} right now.");
            return;
        }

        placeWords.Clear();
        foreach (var (words, _) in touchesNow)
            placeWords.Add(words);
        TouchedNowSeen = $"Right now: {string.Join(", ", placeWords)}.";
        Ui.Icon(FontAwesomeIcon.HandPaper, Theme.Blue, framed: false);
        ImGui.SameLine(0f, 6f * S);
        Ui.Wrapped(TouchedNowSeen, Theme.Text);
    }

    /// <summary> Words in a row as a sentence begins: "Shoulders, waist and head". </summary>
    private static string Listed(List<string> words)
    {
        if (words.Count == 0)
            return "No place on this body";

        var text = words.Count == 1 ? words[0] : $"{string.Join(", ", words.GetRange(0, words.Count - 1))} and {words[^1]}";
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    /// <summary> Fills <see cref="touchesNow"/>: every hand that rests on this body, and every hand that pets or holds it. </summary>
    private void GatherTouches(SceneMember? member)
    {
        touchesNow.Clear();
        if (member is not { Present: true })
            return;

        var runtime = member.Runtime;
        foreach (var spot in runtime.Spots)
        {
            var hand = spot.Wanted;
            if (hand != null && ReferenceEquals(hand.Spot, spot) && hand.Weight > 0.01f)
                touchesNow.Add(($"{Words.HandLabel(hand)} on the {spot.Setup.Name.ToLowerInvariant()}", spot.Facts.Adult));
        }

        foreach (var other in plugin.Deformer.Scene)
        {
            if (!other.Present)
                continue;

            foreach (var hand in other.Runtime.Hands)
            {
                if (hand.Act is { Phase: not ActPhase.Return } act && ReferenceEquals(act.Target, runtime))
                    touchesNow.Add(($"{Words.HandLabel(hand)} {(act.Kind == ActKind.Hold ? "holds" : "pets")} the {act.Spot.Setup.Name.ToLowerInvariant()}", act.Spot.Facts.Adult));
            }
        }
    }
}
