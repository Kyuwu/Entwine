using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary>
/// Touch: everything a hand can do with another character, one row each in the order they get a hand, with what
/// each is doing right now; and where on this body other hands may rest. The places are this character's own to
/// decide, like its parts.
/// </summary>
internal sealed partial class PartsEditor
{
    // The rows go in the order the link engine gives hands out in, which LinkEngine.HandOrder is: the card numbers
    // them by it, so the two can never disagree.
    private const string OrderHelp =
        "A hand does one thing at a time. When two of these want the same hand, the one higher up gets it, and keeps it until it is over: "
        + "a placed hand until you lift it or step well out of reach, a hug until you step back, a hold until the hands drift apart. "
        + "Only once the hand is back where it was can the next one take it. A grab or slap is the one exception: it takes the hand at once, and gives it back after.";

    // In the order of the HugArms values.
    private static readonly string[] HugArmsChoices = ["By height", "Over the shoulders", "Round the waist"];

    // The row whose rarely used setting is open under it, if any.
    private HandUse? touchAdjust;

    // What the hands are doing this frame, by what has them: which hand, and whom or where. A placed hand keeps
    // whose place it is apart from the place's own name, so the name can be left out where room is short.
    private readonly List<(string Hand, string What)> nowHolding = new();
    private readonly List<(string Hand, string Owner, string Place)> nowPlaced = new(), nowReach = new();
    private readonly List<(string Hand, string What)> nowAct = new();

    // Which of the three things a hand may do at a place the ticks on the places show and change.
    private Allow allowShown = Allow.Rest;
    private static readonly string[] KeyWords = ["no key", "Alt", "Ctrl", "Shift"];

    // Whether some hand goes round the one hugged this frame, and whether some hand is placed meanwhile.
    private bool hugArms, hugPlaced;

    // The characters the user's hands could be put on that offer no place at all, joined in words for the card.
    private readonly List<string> withoutPlaces = new();

    private void DrawTouchCard(CharacterSetup setup, SceneMember? member, HashSet<string>? has, bool mine, string name)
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
        Ui.Help(OrderHelp);

        // A reminder of how the rows below are ordered, at the right of the title.
        const string order = "top one gets the hand";
        ImGui.SameLine(ImGui.GetContentRegionMax().X - ImGui.CalcTextSize(order).X);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Faint, order);
        if (ImGui.IsItemHovered())
            Ui.Tooltip(OrderHelp);
        Ui.RowLine();

        // Every row needs hands switched on; until then one line says so, instead of each row.
        var live = Config.Enabled && Config.HandsEnabled;
        if (!live)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Warn, Config.Enabled ? "Hands is off: only grab and slap works." : "Entwine is off, so none of this happens.");
            ImGui.SameLine();
            if (Ui.Button("Switch it on"))
            {
                if (!Config.Enabled)
                    plugin.SetEnabled(true, announce: false);
                Config.HandsEnabled = true;
                Config.Save();
            }
        }

        var hugPartner = Gather(member);
        var uses = LinkEngine.HandOrder;
        for (var i = 0; i < uses.Length; i++)
        {
            var rank = i + 1;
            ImGui.PushID(i);
            switch (uses[i])
            {
                case HandUse.Act:
                    DrawActRow(rank, mine, name);
                    break;
                case HandUse.Placed:
                    DrawPlacedRow(rank, setup, member, mine, live, name);
                    break;
                case HandUse.Hug:
                    DrawHugRow(rank, setup, hugPartner, mine, name);
                    break;
                case HandUse.Holding:
                    DrawHoldingRow(rank, setup, hands, mine, name);
                    break;
                case HandUse.Reach:
                    DrawReachRow(rank, hands, ref touching, mine, name);
                    break;
            }

            ImGui.PopID();
        }

        Ui.RowLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, Ui.Fit(mine ? "Where others may touch me" : $"Where others may touch {name}", ImGui.GetContentRegionAvail().X - 3f * ImGui.GetFrameHeight()));
        Ui.Help(mine
            ? "The places on your body other hands may rest on, by reaching out or because their player put a hand there. Nobody can put a hand on you anywhere else. A place lights up while a hand rests on it."
            : $"The places on {name}'s body other hands may rest on, by reaching out or because their player put a hand there. A place lights up while a hand rests on it.");

        // The way to move a place, at the right of its heading; only while some place is on. A body that takes no part
        // in anything for adults has no adult places to show.
        var adult = Config.AdultContent && !(member?.Runtime.NoAdult ?? false);
        var adjustable = AdjustablePlaces(setup, has, adult);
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

        // With grabbing and slapping on, each place says three things: a small choice says which the ticks are about.
        if (!Config.ActsEnabled)
            allowShown = Allow.Rest;
        else
            DrawAllowChoice(mine, name);

        DrawSpotChips(setup, member, has, adult);
        if (adjustingPlace != null)
            DrawPlaceAdjust(setup, member, has != null, adjustable);
        if (Config.ActsEnabled)
            DrawOwnersLimits(setup, mine, name);
        Ui.EndCard();
    }

    /// <summary> Three small chips above the places: which of the things a hand may do there the ticks below show and change. </summary>
    private void DrawAllowChoice(bool mine, string name)
    {
        var whose = mine ? "you" : name;
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Faint, "A hand may");
        ImGui.SameLine(0f, 8f * S);
        if (Ui.Chip("Rest", FontAwesomeIcon.HandPaper, allowShown == Allow.Rest, Theme.Blend(0.5f), $"The ticks below say where a hand may rest on {whose}."))
            allowShown = Allow.Rest;
        ImGui.SameLine(0f, 4f * S);
        if (Ui.Chip("Grab", FontAwesomeIcon.HandRock, allowShown == Allow.Grab, Theme.Blend(0.5f), $"The ticks below say where a hand may take hold of {whose} and pull."))
            allowShown = Allow.Grab;
        ImGui.SameLine(0f, 4f * S);
        if (Ui.Chip("Pat and slap", FontAwesomeIcon.HandSparkles, allowShown == Allow.Slap, Theme.Blend(0.5f), $"The ticks below say where a hand may pat or slap {whose}. How hard at the most is set further down."))
            allowShown = Allow.Slap;
    }

    /// <summary> What the body's owner has the last word on, whoever grabs or slaps: how hard, how soft the body is, and who gets to see. Shown once some place allows it. </summary>
    private void DrawOwnersLimits(CharacterSetup setup, bool mine, string name)
    {
        var any = false;
        foreach (var spot in setup.Spots ?? [])
            any |= spot.Grab || spot.Slap;
        if (!any)
            return;

        Ui.RowLine();
        var most = setup.SlapMost * 100f;
        if (Ui.SliderRow("Hardest slap", mine
                    ? "The hardest slap anybody may give you. A harder one lands as this one. Low, and only pats get through."
                    : $"The hardest slap anybody may give {name}. A harder one lands as this one.",
                ref most, 0f, 100f, "%.0f %%", out var mostDone))
            setup.SlapMost = Math.Clamp(most / 100f, 0f, 1f);

        var soft = setup.Give * 100f;
        if (Ui.SliderRow("How soft", "How much the body gives where it is grabbed or slapped. At 0 only the hand moves.", ref soft, 0f, 150f, "%.0f %%", out var softDone))
            setup.Give = Math.Clamp(soft / 100f, 0f, 1.5f);

        if (mostDone || softDone)
            Config.Save();

        if (!mine)
            return;

        var watched = setup.Watched;
        if (Ui.SwitchRow("My pairs may see it", "When somebody grabs or slaps you, your other pairs nearby see it too, if they are paired with that person as well. Off: only the two of you see it.", ref watched, Theme.Blend(0.5f)))
        {
            setup.Watched = watched;
            Config.Save();
        }
    }

    // ---- what the hands are doing ----

    /// <summary>
    /// Sorts out what each hand is doing this frame, by what moves it as the link engine says: the same as decides
    /// it. Returns who the character hugs, if anyone: a hug goes on, leaning in, also with both hands placed; whether
    /// some hand goes round the other is <see cref="hugArms"/>.
    /// </summary>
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
                    nowAct.Add((hand.Setup.Name, $"{act.Target.Label}'s {act.Spot.Setup.Name.ToLowerInvariant()}"));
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

        return hugged;
    }

    /// <summary>
    /// The hands one row has, in a line: "Right hand holds Mira Sol" for one, "Right: Mira Sol, Left: Brio Two" for
    /// more, so two still fit beside the row's name.
    /// </summary>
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

    /// <summary>
    /// Why a hand put somewhere does not rest there right now, in a few words. A placed hand comes first, so what
    /// keeps it away is the hand switched off, the other gone or left out, the place not offered or taken by another
    /// hand, or only then the reach. Empty when it rests there, or when there is no telling because this character is
    /// not here.
    /// </summary>
    private string Waiting(SceneMember? member, HandSetup setup) => WaitingWhy(member, setup).Full;

    /// <summary> <see cref="Waiting"/>, and the same in a word or two for where room is short. </summary>
    private (string Full, string Short) WaitingWhy(SceneMember? member, HandSetup setup)
    {
        if (member is not { Present: true } || !Config.Enabled || !Config.HandsEnabled)
            return (string.Empty, string.Empty);
        if (!setup.Enabled)
            return ("hand is off", "hand is off");

        foreach (var hand in member.Runtime.Hands)
        {
            if (!ReferenceEquals(hand.Setup, setup))
                continue;

            if (hand.Use == HandUse.Placed)
                return (string.Empty, string.Empty);

            // The place has it: coming over from what it did before, or hanging until the place is near enough again.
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

    /// <summary>
    /// What the placed hands are on, in a line that fits <paramref name="width"/>: the place's own name, side and all,
    /// as My parts and the Scene tab name it. Where room is short the owner's name goes first, then the hand's; with
    /// two or more hands, a count and the first hand's place. Never a count alone and never without the side: where
    /// not even that fits, the line is only the hands, and <paramref name="below"/> is every place, for a line of its
    /// own under the row (empty otherwise). <paramref name="whole"/> is everything, one hand a line.
    /// </summary>
    private static string PlacedLine(List<(string Hand, string Owner, string Place)> nowPlaced, float width, out string whole, out string below)
    {
        var lines = new string[nowPlaced.Count];
        for (var i = 0; i < nowPlaced.Count; i++)
            lines[i] = $"{nowPlaced[i].Hand} on {nowPlaced[i].Owner}'s {nowPlaced[i].Place}";
        whole = string.Join("\n", lines);
        below = string.Empty;

        var (hand, owner, place) = nowPlaced[0];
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

        // The places on a line of their own under the row, where they wrap as they need to.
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

    /// <summary>
    /// The characters here the user's hands may be put on that offer no place at all, so dragging a hand to them
    /// finds no ring: none switched on, or none on that body. Adult places count only with adult content on.
    /// </summary>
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

    /// <summary>
    /// Who here allows no places yet, in a line that fits <paramref name="width"/>: "Dui Cat allows no places yet",
    /// "Dui Cat and Mira Sol allow no places yet" while that fits; otherwise the meaning first, "No places yet: Dui
    /// Cat, Mira Sol", or "Dui Cat and 2 more allow no places yet"; and cut short only from the end of the names, so
    /// what the line means is never what is cut off. <paramref name="shortened"/> says whether names were left out,
    /// for the full list under the mouse.
    /// </summary>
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
        "A hand can only go where the other person allows it. Each player switches on the places others may touch on their own My character tab, "
        + "in the Touch card, under \"Where others may touch me\". They need Entwine 0.7 or newer for that.";

    // ---- the four rows, in their order ----

    /// <summary>
    /// The left part of one row: its number in the order, filled in while it has a hand; its name; and what it is
    /// doing, cut short to end before <paramref name="statusEnd"/> and shown whole under the mouse.
    /// </summary>
    private void OrderRow(int rank, string label, string tip, bool on, bool active, string status, Vector4 colour, float statusEnd, string? statusTip = null)
    {
        var start = ImGui.GetCursorPosX();
        var frame = ImGui.GetFrameHeight();
        var corner = ImGui.GetCursorScreenPos();
        var side = 22f * S;
        ImGui.Dummy(new Vector2(side, frame));
        if (ImGui.IsItemHovered())
            Ui.Tooltip(OrderHelp);

        var list = ImGui.GetWindowDrawList();
        var centre = corner + new Vector2(side * 0.5f, frame * 0.5f);
        var radius = 8.5f * S;
        var accent = Theme.Blend(0.5f);
        if (active)
            list.AddCircleFilled(centre, radius, Theme.U32(accent), 20);
        else
            list.AddCircle(centre, radius - 0.5f * S, Theme.U32(on ? Theme.Muted : Theme.Faint, 0.8f), 20, 1.3f * S);
        var number = rank.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var size = ImGui.CalcTextSize(number);
        list.AddText(new Vector2(MathF.Round(centre.X - size.X * 0.5f), MathF.Round(centre.Y - size.Y * 0.5f - 0.5f * S)),
            active ? 0xFFFFFFFF : Theme.U32(on ? Theme.Muted : Theme.Faint), number);

        ImGui.SameLine(0f, 7f * S);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(on ? Theme.Text : Theme.Muted, label);
        if (ImGui.IsItemHovered())
            Ui.Tooltip(tip);

        var statusX = start + 132f * S;
        ImGui.SameLine(statusX);
        var shown = Ui.Fit(status, statusEnd - 8f * S - statusX);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(colour, shown);
        if (ImGui.IsItemHovered() && (statusTip != null || !ReferenceEquals(shown, status)))
            Ui.Tooltip(statusTip ?? status);
    }

    /// <summary> Where the two controls at the right of a row go: the sliders button, and the switch after it. </summary>
    private (float Adjust, float Switch) RowControls()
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
    }

    /// <summary> Grabbing, slapping and patting: what the hand's own player does with the mouse, which comes before everything else. </summary>
    private void DrawActRow(int rank, bool mine, string name)
    {
        var (_, switchX) = RowControls();
        var acts = plugin.Acts;
        var on = Config.ActsEnabled;
        var live = Config.Enabled && on;
        var one = KeyWords[Math.Clamp(Config.ActKey, 0, KeyWords.Length - 1)];
        var both = KeyWords[Math.Clamp(Config.ActBothKey, 0, KeyWords.Length - 1)];
        var label = acts.KeepOn ? "Done" : "Keep on";
        var buttonX = mine ? switchX - 6f * S - Ui.ButtonWidth(label, FontAwesomeIcon.HandRock) : switchX + Ui.SwitchSize.X;

        var how = Config.ActKey > 0 ? $"hold {one} and click on someone" : Config.ActBothKey > 0 ? $"hold {both} and click on someone" : "press Keep on";
        var (text, colour) = nowAct.Count > 0 ? (Line(nowAct, "on"), Theme.Blend(0.5f))
            : !on ? ("off", Theme.Faint)
            : !mine ? ("when its player does", Theme.Muted)
            : acts.KeepOn ? (acts.Status.Length > 0 ? acts.Status : "click on a ring on someone", Theme.Blue)
            : (how, Theme.Muted);
        OrderRow(rank, "Grab and slap",
            mine
                ? $"Hold {one} and click on a place somebody has switched on for it. A click is a pat, a flick of the mouse a slap, harder the faster the flick; holding the button takes hold, and dragging pulls. "
                  + $"The left button is your left hand, the right button your right. With {both} both hands go to both sides at once. It takes the hand from whatever has it, and gives it back after. The keys are in the settings."
                : $"What {name}'s player does with the mouse: pats, slaps and grabs, on places the other has switched on for it.",
            on, nowAct.Count > 0, text, colour, buttonX);

        if (!mine)
            return;

        // Without a key: the rings stay on for as long as this card is on screen and the button says so.
        ImGui.SameLine(buttonX);
        ImGui.BeginDisabled(!live);
        if (Ui.Button(label, FontAwesomeIcon.HandRock, primary: false,
                tooltip: acts.KeepOn ? "Stop showing the rings without a key held." : "Shows the rings on others without holding a key, until you press Done or close this card."))
            acts.KeepOn = !acts.KeepOn;
        ImGui.EndDisabled();
        if (acts.KeepOn)
            acts.MarkShown();

        ImGui.SameLine(switchX);
        if (Ui.Switch("##acts", ref on, Theme.Blend(0.5f)))
        {
            Config.ActsEnabled = on;
            if (!on)
                acts.KeepOn = false;
            Config.Save();
        }

        // A mailbox from before live boxes passes none of it on: said once here, so nobody waits for a pair to react.
        if (on && Config.PairingEnabled && plugin.Pairing.State == Pairing.MailboxState.Reachable && !plugin.Pairing.LiveCarried)
        {
            ImGui.Indent(29f * S);
            Ui.Wrapped("Your pairs do not see it yet: the mailbox in use does not pass on what hands do. On your own screen it works as it is.", Theme.Faint);
            ImGui.Unindent(29f * S);
        }
    }

    /// <summary> 1: hands the user put somewhere by dragging, and the way to put them there. </summary>
    private void DrawPlacedRow(int rank, CharacterSetup setup, SceneMember? member, bool mine, bool live, string name)
    {
        var placer = plugin.Placer;
        if (!live && placer.Active)
            placer.Toggle();

        // The hands put somewhere, leaving out those on an adult place while adult content is off: kept, but not used.
        // Each with where it was put; and for those not resting there right now, why.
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
        var label = placer.Active ? "Done" : "Place";
        var buttonX = ImGui.GetContentRegionMax().X - Ui.ButtonWidth(label, FontAwesomeIcon.HandPointer);
        var statusEnd = mine ? buttonX : ImGui.GetContentRegionMax().X;

        // Under the mouse, always every hand put somewhere, and why any of them is not there right now.
        string? tip = null;
        if (pins > 0 && live && waitingCount > 0)
        {
            tip = pins == 1
                ? $"{where}\n\nNot resting there right now: {waiting}. It goes there as soon as it can."
                : $"{where}\n\nNot resting there right now: {whyNot}. {(waitingCount == 1 ? "It goes" : "They go")} there as soon as it can.";
        }
        else if (pins > 0)
        {
            tip = where;
        }

        // While placing, the row only says so: what to do is said once, under it. A hand resting where it was put
        // comes first, with a word for any other that waits: after it on the row where that still fits, otherwise on
        // the line under the row. The place has the row's whole width, so the word never pushes it off the row.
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
                    // A shorter form of the place may leave room for the word on the same row; keep it only while it
                    // still names the place, side included.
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
        OrderRow(rank, "Placed hand",
            mine
                ? "A hand you put on someone by dragging it in the game. It stays there whenever you are close enough, also in a hug, until you lift it. Your pairs see it where you put it."
                : $"A hand {name}'s player put on someone by dragging it in the game.",
            pins > 0, nowPlaced.Count > 0, text, colour, statusEnd, tip);

        // Places too long for the row go on a line of their own under it, where the row's words start.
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

        if (!mine)
        {
            Below();
            return;
        }

        ImGui.SameLine(buttonX);
        ImGui.BeginDisabled(!live);
        if (Ui.Button(label, FontAwesomeIcon.HandPointer, primary: !placer.Active,
                tooltip: placer.Active
                    ? "Stop placing hands."
                    : "Shows your hands as pink handles in the game. Drag one onto a blue ring on someone: a place they allow."))
            placer.Toggle();
        ImGui.EndDisabled();
        Below();

        if (!placing)
            return;

        // While placing: what happened last, or else what to do; who here allows no places at all; and the hands put
        // somewhere so far, each with a way to lift it.
        placer.MarkShown();
        var indent = 29f * S;
        ImGui.Indent(indent);
        Ui.Wrapped(placer.Message.Length > 0 ? placer.Message : "Drag a pink handle onto a blue ring in the game.", Theme.Blue);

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

            // Each hand with where it was put, and in a word why it is not there right now, if it is not.
            // The reason in full when both fit, otherwise in a word or two: the place keeps its side either way.
            ImGui.PushID($"pin{i}");
            var lift = ImGui.GetContentRegionMax().X - ImGui.GetFrameHeight();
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
                Ui.Tooltip(whyFull.Length > 0 ? $"{whole}\n\nNot resting there right now: {whyFull}." : whole);
            if (why.Length > 0)
            {
                ImGui.SameLine(lift - whyWidth);
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Faint, why);
                if (ImGui.IsItemHovered())
                    Ui.Tooltip($"Not resting there right now: {whyFull}. It goes there as soon as it can.");
            }

            ImGui.SameLine(lift);
            if (Ui.IconButton("lift", FontAwesomeIcon.Times, "Lift this hand off again. Dragging it off into nothing in the game does the same."))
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
    private void DrawHugRow(int rank, CharacterSetup setup, Member? hugPartner, bool mine, string name)
    {
        var (adjustX, switchX) = RowControls();
        var hugs = setup.Hugs;

        // The row has the hands only while an arm goes round: with both hands placed the two still lean in together,
        // but the hands are the placed row's, and only one row lights up for them.
        var (text, colour) = hugPartner != null && hugArms ? ($"hugging {hugPartner.Label}", Theme.Blend(0.5f))
            : hugPartner != null ? ($"leaning in with {hugPartner.Label}{(hugPlaced ? " (hands placed)" : string.Empty)}", Theme.Muted)
            : hugs ? ("face to face, close", Theme.Muted)
            : ("off", Theme.Faint);
        string? tip = null;
        if (hugPartner != null && !hugArms && ImGui.CalcTextSize(text).X > StatusWidth(adjustX))
        {
            tip = $"{text}: the two lean in together, and the hands stay where they were put.";
            text = hugPlaced ? "leaning in, hands placed" : "leaning in";
        }

        OrderRow(rank, "Hug",
            "A hug takes two: both need this on. Standing face to face close for a moment, both arms go round each other, the upper bodies lean in and the heads turn aside. Stepping back ends it. A placed hand stays where it was put, also in a hug.",
            hugs, hugPartner != null && hugArms, text, colour, adjustX, tip);

        AdjustButton(HandUse.Hug, adjustX, hugs);
        ImGui.SameLine(switchX);
        if (Ui.Switch("##hugs", ref hugs, Theme.Blend(0.5f)))
        {
            setup.Hugs = hugs;
            Config.Save();
        }

        if (touchAdjust != HandUse.Hug)
            return;

        BeginRowPanel(out var top);
        var arms = (int)setup.HugArms;
        if (Ui.ChoiceRow(mine ? "My arms go" : $"{name}'s arms go", "Where the arms go in a hug. By height: the taller of the two goes over the shoulders, the other round the waist.", ref arms, HugArmsChoices))
        {
            setup.HugArms = (HugArms)arms;
            Config.Save();
        }

        EndRowPanel(top);
    }

    /// <summary> 3: holding hands, which every hand does within its own distance; the distances under its sliders. </summary>
    private void DrawHoldingRow(int rank, CharacterSetup setup, List<HandSetup> hands, bool mine, string name)
    {
        var (adjustX, switchX) = RowControls();
        var holding = setup.Holding;
        var any = holding && hands.Exists(h => h.Enabled);
        string text;
        Vector4 colour;
        if (nowHolding.Count > 0)
        {
            (text, colour) = (Line(nowHolding, "holds"), Theme.Blend(0.5f));
        }
        else if (!any || !Config.HandsEnabled)
        {
            (text, colour) = ("off", Theme.Faint);
        }
        else
        {
            // How close another hand has to come, by hand: the one number the rows above and below can be weighed against.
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

        OrderRow(rank, "Holding hands",
            mine
                ? "Two hands that come close for a moment take hold of each other, and let go when they drift apart. Off: your hands hold nobody's and nobody's hold yours, and the other rows go on as they are."
                : $"Two hands that come close for a moment take hold of each other. Off: {name}'s hands hold nobody's.",
            any && Config.HandsEnabled, nowHolding.Count > 0, text, colour, adjustX);
        AdjustButton(HandUse.Holding, adjustX, any);
        ImGui.SameLine(switchX);
        if (Ui.Switch("##holding", ref holding, Theme.Blend(0.5f)))
        {
            setup.Holding = holding;
            Config.Save();
        }

        if (touchAdjust != HandUse.Holding)
            return;

        BeginRowPanel(out var top);
        for (var i = 0; i < hands.Count; i++)
        {
            var hand = hands[i];
            if (!hand.Enabled)
                continue;

            // By place in the list: two hands of one's own making can have the same name.
            ImGui.PushID(i);
            var grab = hand.GrabDistance * 100f;
            if (Ui.SliderRow(hand.Name.Length > 0 ? hand.Name : "Unnamed", "How close another hand has to come before this one takes hold. Of two hands, the larger of their distances counts. The same setting as Takes hold within on the hand's own row above.",
                    ref grab, 2f, 60f, "%.0f cm", out var letGo))
                hand.GrabDistance = grab / 100f;
            if (letGo)
                Config.Save();
            ImGui.PopID();
        }

        EndRowPanel(top);
    }

    /// <summary> 4: hands reaching out on their own to rest on others, and under its sliders how far. </summary>
    private void DrawReachRow(int rank, List<HandSetup> hands, ref bool touching, bool mine, string name)
    {
        var (adjustX, switchX) = RowControls();
        var whole = string.Empty;
        var below = string.Empty;
        var (text, colour) = nowReach.Count > 0 ? (PlacedLine(nowReach, StatusWidth(adjustX), out whole, out below), Theme.Blend(0.5f))
            : touching && hands.Count > 0 ? ($"within {hands[0].TouchDistance * 100f:F0} cm", Theme.Muted)
            : ("off", Theme.Faint);
        var tip = nowReach.Count > 0 && text != whole ? whole : null;
        var rowStart = ImGui.GetCursorPosX();
        OrderRow(rank, "Reaching out",
            mine
                ? "A free hand rests on a place the other allows, when it is close enough for a moment. It comes away when you move apart. Only to places the other person switched on."
                : $"{name}'s free hands reach out to rest on places others allow, when close enough for a moment.",
            touching, nowReach.Count > 0, text, colour, adjustX, tip);

        AdjustButton(HandUse.Reach, adjustX, touching);
        ImGui.SameLine(switchX);
        if (Ui.Switch("##reach", ref touching, Theme.Blend(0.5f)))
        {
            foreach (var hand in hands)
                hand.Touch = touching;
            Config.Save();
        }

        // Places too long for the row on a line of their own under it, as for placed hands.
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
        if (Ui.SliderRow("How far they reach out", "How far from where the animation has it a hand reaches out to rest on someone.", ref reach, 10f, 60f, "%.0f cm", out var letGo))
        {
            foreach (var hand in hands)
                hand.TouchDistance = reach / 100f;
        }

        if (letGo)
            Config.Save();
        EndRowPanel(top);
    }

    /// <summary> An inset block under a row, for its rarely used setting. Close it with <see cref="EndRowPanel"/>. </summary>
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

    // ---- the places on this body ----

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
            if (PartTemplates.IsOffered(setup, template.Id) && (has == null || Array.TrueForAll(template.Needs, has.Contains)) && (!template.Adult || adult))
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
    private void DrawSpotChips(CharacterSetup setup, SceneMember? member, HashSet<string>? has, bool adult)
    {
        var right = ImGui.GetContentRegionMax().X;
        var gap = 6f * S;
        var first = true;
        foreach (var template in PartTemplates.Spots)
        {
            if (template.Adult && !adult)
                continue;

            var on = PartTemplates.Allows(setup, template.Id, allowShown);
            var onBody = has == null || Array.TrueForAll(template.Needs, has.Contains);

            // A tick when it is on, plain when it is off: the state reads at a glance.
            FontAwesomeIcon? mark = on && onBody ? FontAwesomeIcon.Check : null;
            var width = Ui.ChipWidth(template.Label, mark);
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
            var what = allowShown switch { Allow.Grab => " Ticked: a hand may take hold here and pull.", Allow.Slap => " Ticked: a hand may pat or slap here.", _ => string.Empty };
            var tip = !onBody
                ? $"{template.Description} This body does not have the bones for it."
                : touchedBy != null ? $"{template.Description}{what} Right now: {touchedBy}." : template.Description + what;

            ImGui.PushID(template.Id);
            ImGui.BeginDisabled(!onBody);
            if (Ui.Chip(template.Label, mark, on && onBody, colour, tip))
            {
                PartTemplates.SetAllow(setup, template.Id, allowShown, !on);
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
