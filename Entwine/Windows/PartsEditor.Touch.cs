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
        "A hand does one thing at a time. The highest row that wants it gets it, and keeps it until done. Petting and holding take it at once.";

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

        // The guide's steps about this card bring it into view first: its top at the top of what scrolls.
        if (mine && GuideMarks.TakeScroll("mine-touch"))
            ImGui.SetScrollY(MathF.Max(0f, ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y));

        // Two cards: what this character's hands do, and where others may touch it. They used to be one, and the two
        // directions were easy to mix up.
        if (Ui.BeginCard("touch", touching || setup.Hugs ? Theme.Blend(0.5f) : null, mine ? "mine-touch" : null))
        {
            Ui.Icon(FontAwesomeIcon.HandHoldingHeart, Theme.Blend(0.5f));
            ImGui.SameLine(0f, 7f * S);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(mine ? "What my hands do" : $"What {name}'s hands do");

            // How the rows are ordered: behind the sign, and under the rings of the rows.
            Ui.Help(OrderHelp);
            Ui.RowLine();

            // Every row needs Entwine switched on; until then one line says so, instead of each row.
            var live = Config.Enabled;
            if (!live)
            {
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Warn, "Entwine is off.");
                ImGui.SameLine();
                if (Ui.Button("Switch it on"))
                    plugin.SetEnabled(true, announce: false);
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
                        DrawActRow(rank, setup, mine, name);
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

            // Sync and Line up with someone close, under the hands' rows (PartsEditor.InStep.cs).
            DrawInStepRow(mine, name, live);

            // Why the hands do not reach out to the one nearby, when something is missing.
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
        ImGui.TextUnformatted(Ui.Fit(mine ? "Where others may touch me" : $"Where others may touch {name}", ImGui.GetContentRegionAvail().X - 4f * ImGui.GetFrameHeight()));
        Ui.Help(mine
            ? "Where other hands may rest, pet and hold you: theirs reach out to these places by themselves when close. A place lights up while a hand is on it."
            : $"Where other hands may rest, pet and hold {name}. A place lights up while a hand is on it.");

        // The way to move a place, at the right of its heading; only while some place is on. A body that takes no part
        // in anything for adults has no adult places to show.
        var adult = Config.AdultContent && !(member?.Runtime.NoAdult ?? false);
        var adjustable = AdjustablePlaces(setup, has, adult);
        if (adjustable.Count > 0)
        {
            ImGui.SameLine(ImGui.GetContentRegionMax().X - ImGui.GetFrameHeight());
            if (Ui.IconButton("spot-adjust", adjustingPlace != null ? FontAwesomeIcon.ChevronUp : FontAwesomeIcon.SlidersH,
                    adjustingPlace != null ? "Close" : "Move a place, if hands rest too high, too low or inside the body.",
                    adjustingPlace != null ? Theme.Pink : null))
                adjustingPlace = adjustingPlace != null ? null : adjustable[0].Id;
        }
        else
        {
            adjustingPlace = null;
        }

        Ui.RowLine();
        DrawSpotChips(setup, member, has, adult);
        if (mine)
            GuideMarks.Row("touch-places", placesTop);

        // Quick choices: every place shown, the usual places for a friendly hand (the adult ones stay as they are), or none.
        if (Ui.Button("All", FontAwesomeIcon.CheckDouble, tooltip: adult ? "Every place, the ones for adults too." : "Every place."))
            SetAllPlaces(setup, adult);
        ImGui.SameLine(0f, 4f * S);
        if (Ui.Button("The usual places", FontAwesomeIcon.Check, tooltip: "Shoulders, upper arms, waist, back and head. Places for adults stay as they are."))
            SetUsualPlaces(setup, true);
        ImGui.SameLine(0f, 4f * S);
        if (Ui.Button("None", tooltip: "No place at all: no other hand rests on, pets or holds this body. Places for adults too."))
            SetUsualPlaces(setup, false);

        if (adjustingPlace != null)
            DrawPlaceAdjust(setup, member, has != null, adjustable);
        if (Config.ActsEnabled)
            DrawOwnersLimits(setup, mine, name);
        Ui.EndCard();
    }

    /// <summary> The places "The usual places" switches on. </summary>
    private static readonly string[] UsualPlaces = [PartTemplates.Shoulders, PartTemplates.UpperArms, PartTemplates.Waist, PartTemplates.Back, PartTemplates.Head];

    /// <summary> Every place on that is shown: the adult ones only with <paramref name="adult"/>, as their chips are. </summary>
    private void SetAllPlaces(CharacterSetup setup, bool adult)
    {
        foreach (var template in PartTemplates.Spots)
        {
            if (!template.Adult || adult)
                PartTemplates.SetOffered(setup, template.Id, true);
        }

        Config.Save();
    }

    /// <summary> On: the usual places on, the rest as they are. Off: every place off, the adult ones too. </summary>
    private void SetUsualPlaces(CharacterSetup setup, bool on)
    {
        foreach (var template in PartTemplates.Spots)
        {
            if (on && Array.IndexOf(UsualPlaces, template.Id) >= 0)
                PartTemplates.SetOffered(setup, template.Id, true);
            else if (!on)
                PartTemplates.SetOffered(setup, template.Id, false);
        }

        Config.Save();
    }

    // What the check under the hands found, with whom, and when: looked at again a few times a second, not every frame.
    private readonly List<(string Words, bool Ok)> reachChecks = new();
    private string reachWith = string.Empty;
    private double reachCheckedAt = double.NegativeInfinity;

    /// <summary>
    /// Under the user's own hands: why they do not reach out to the one nearby (the target, or else the nearest within a
    /// few metres), item by item, when something is missing; one quiet line when all is set. Nothing with nobody near.
    /// </summary>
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
        var bad = reachChecks.FindAll(check => !check.Ok);
        if (bad.Count == 0)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Faint, $"All set with {reachWith}: your free hands reach out when you stand close.");
            return;
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, $"Why your hands don't reach out to {reachWith}:");
        foreach (var (words, _) in bad)
        {
            ImGui.Indent(14f * S);
            Ui.Icon(FontAwesomeIcon.Times, Theme.Warn, framed: false);
            ImGui.SameLine(0f, 6f * S);
            Ui.Wrapped(words, Theme.Text);
            ImGui.Unindent(14f * S);
        }
    }

    /// <summary> Fills <see cref="reachChecks"/> for the one nearby; <see cref="reachWith"/> empty with nobody near. With the deformer's gate held. </summary>
    private void CheckReach(CharacterSetup setup, SceneMember? member, bool touching)
    {
        reachChecks.Clear();
        reachWith = string.Empty;
        if (member is not { Present: true } || member.Runtime.Editor is not { } mine)
            return;

        // The target when it is someone in the scene; otherwise the nearest within a few metres.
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
        reachChecks.Add(("Your hands are off: switch them on under My character.", (setup.Hands ?? []).Exists(hand => hand.Enabled)));
        reachChecks.Add(("Reaching out is off: switch it on above.", touching));
        reachChecks.Add(($"You don't link with {other.Name}: see Who can link with me in Settings, General.", deformer.MayLink(member, other)));
        reachChecks.Add((paired
            ? $"{other.Name} allows no places yet. They pick them under Where others may touch me."
            : $"{other.Name} allows no places yet. Pair with them, or set them up in Settings, Other characters.", offers));
        reachChecks.Add(($"Stand closer to {other.Name}.", System.Numerics.Vector3.Distance(theirs.RootPosition, mine.RootPosition) < 1.2f));
    }

    /// <summary> What the body's owner has the last word on, whoever holds or pets: how soft the body is, and who gets to see. Shown once some place allows it. </summary>
    private void DrawOwnersLimits(CharacterSetup setup, bool mine, string name)
    {
        var any = false;
        foreach (var spot in setup.Spots ?? [])
            any |= spot.Grab || spot.Pet;
        if (!any)
            return;

        Ui.RowLine();
        var soft = setup.Give * 100f;
        if (Ui.SliderRow("How soft", mine
                ? "How much your body gives and jiggles under a hand or a bump. 0 %: firm. 100 %: normal. 150 %: extra soft."
                : $"How much {name}'s body gives and jiggles under a hand or a bump. 0 %: firm. 100 %: normal. 150 %: extra soft.",
                ref soft, 0f, 150f, "%.0f %%", out var softDone))
            setup.Give = Math.Clamp(soft / 100f, 0f, 1.5f);

        if (softDone)
            Config.Save();

        if (!mine)
            return;

        var watched = setup.Watched;
        if (Ui.SwitchRow("My pairs may see it", "When someone holds or pets you, your other pairs nearby see it too. Off: only the two of you.", ref watched, Theme.Blend(0.5f)))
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
    /// not here. Both in full, and in a word or two for where room is short.
    /// </summary>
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
    /// Who here allows no places yet, in a line that fits <paramref name="width"/>: "Lina Faye allows no places yet",
    /// "Lina Faye and Mira Sol allow no places yet" while that fits; otherwise the meaning first, "No places yet: Lina
    /// Faye, Mira Sol", or "Lina Faye and 2 more allow no places yet"; and cut short only from the end of the names, so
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
        "Hands only go where the other person allows. They pick places on their Touch card, under \"Where others may touch me\".";

    // ---- the four rows, in their order ----

    /// <summary>
    /// The left part of one row: its number in the order, filled in while it has a hand; its name; and what it is
    /// doing, cut short to end before <paramref name="statusEnd"/> and shown whole under the mouse. A row that is part
    /// of the one above it (<paramref name="sub"/>) has no ring of its own, only a small line up to that row.
    /// </summary>
    private void OrderRow(int rank, string label, string tip, bool on, bool active, string status, Vector4 colour, float statusEnd, string? statusTip = null, bool sub = false)
    {
        var start = ImGui.GetCursorPosX();
        var frame = ImGui.GetFrameHeight();
        var corner = ImGui.GetCursorScreenPos();
        var side = 22f * S;
        ImGui.Dummy(new Vector2(side, frame));
        if (ImGui.IsItemHovered() && !sub)
            Ui.Tooltip(OrderHelp);

        var list = ImGui.GetWindowDrawList();
        var centre = corner + new Vector2(side * 0.5f, frame * 0.5f);
        var radius = 8.5f * S;
        var accent = Theme.Blend(0.5f);
        if (sub)
        {
            var ink = Theme.U32(Theme.Faint, 0.8f);
            var above = corner.Y - ImGui.GetStyle().ItemSpacing.Y - (frame * 0.5f - radius * 0.75f);
            list.AddLine(new Vector2(centre.X, above), centre, ink, 1.3f * S);
            list.AddLine(centre, centre + new Vector2(radius, 0f), ink, 1.3f * S);
        }
        // A ring that fills while the row has a hand; no number: the order is in the help behind the card's title.
        else if (active)
            list.AddCircleFilled(centre, radius * 0.75f, Theme.U32(accent), 20);
        else
            list.AddCircle(centre, radius * 0.75f - 0.5f * S, Theme.U32(on ? Theme.Muted : Theme.Faint, 0.8f), 20, 1.3f * S);

        ImGui.SameLine(0f, 7f * S);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(on ? Theme.Text : Theme.Muted, label);
        if (ImGui.IsItemHovered())
            Ui.Tooltip(tip);

        var statusX = start + 132f * S;
        ImGui.SameLine(statusX);
        var shown = Ui.Fit(status, statusEnd - 8f * S - statusX);
        TouchRowsSeen?.Add(new TouchRowSeen { Label = label, Status = shown });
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

    /// <summary>
    /// The small button of a row that starts and stops something, where the sliders buttons are: lit while it is on,
    /// the way a sliders button is while its setting is open.
    /// </summary>
    private static bool RowToggle(string id, FontAwesomeIcon icon, bool on, float x, bool can, string tooltip)
    {
        ImGui.SameLine(x);
        ImGui.BeginDisabled(!can);
        var clicked = Ui.IconButton(id, icon, tooltip, on ? Theme.Pink : null);
        ImGui.EndDisabled();
        SeenButton(on, can);
        return clicked;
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

    /// <summary>
    /// For the preview's checks only: while not null, every row of the Touch card adds what it showed. Null in the
    /// plugin, so nothing is kept.
    /// </summary>
    internal static List<TouchRowSeen>? TouchRowsSeen { get; set; }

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
    }

    private static void SeenButton(bool lit, bool pressable)
    {
        if (TouchRowsSeen is [.., var row])
            (row.ButtonX, row.Lit, row.Pressable) = (ImGui.GetItemRectMin().X, lit, pressable);
    }

    /// <summary> Petting and holding: what the hand's own player does with the mouse, which comes before everything else. </summary>
    private void DrawActRow(int rank, CharacterSetup setup, bool mine, string name)
    {
        var (buttonX, switchX) = RowControls();
        var rowTop = ImGui.GetCursorScreenPos();
        var acts = plugin.Acts;
        var on = Config.ActsEnabled;
        var live = Config.Enabled && on;
        var one = KeyWords[Math.Clamp(Config.ActKey, 0, KeyWords.Length - 1)];
        var both = KeyWords[Math.Clamp(Config.ActBothKey, 0, KeyWords.Length - 1)];
        var statusEnd = mine ? buttonX : switchX + Ui.SwitchSize.X;

        // The switch says whether it is on; the words only what to do, or what it is doing. Another character's row
        // has no switch, so there "off" is said.
        var how = Config.ActKey > 0 ? $"hold {one}, click someone" : Config.ActBothKey > 0 ? $"hold {both}, click someone" : "press the fist button";
        var (text, colour) = nowAct.Count > 0 ? (Line(nowAct, "on"), Theme.Blend(0.5f))
            : !on ? (mine ? string.Empty : "off", Theme.Faint)
            : !mine ? ("when its player does", Theme.Muted)
            : acts.KeepOn ? (acts.Status.Length > 0 ? acts.Status : "click on someone", Theme.Blue)
            : (how, Theme.Muted);
        OrderRow(rank, "Pet and hold",
            mine
                ? $"Hold {one} and click someone to pet, where they allow it. Keep the mouse button down to hold, and drag to move your hand.\n"
                  + $"Left button: left hand. Right button: right hand. {both}: both hands. Keys: Settings, Keys."
                : $"{name}'s player petting and holding with the mouse.",
            on, nowAct.Count > 0, text, colour, statusEnd);

        if (!mine)
            return;

        // Without a key: on until it is pressed again, also with this card shut. /entwine touch, its key and the
        // server info bar flip the same.
        if (RowToggle("keep-on", FontAwesomeIcon.HandRock, acts.KeepOn, buttonX, live,
                acts.KeepOn
                    ? "Keep on: press again to give the mouse back to the game."
                    : "Keep on: use the mouse on others without holding a key, until you press it again. It stays on with this window shut.\n"
                      + "Also /entwine touch, a key (Settings, Keys), or shift-click Entwine in the server info bar."))
            acts.KeepOn = !acts.KeepOn;

        if (RowSwitch("##acts", ref on, switchX))
        {
            Config.ActsEnabled = on;
            if (!on)
                acts.KeepOn = false;
            Config.Save();
        }

        GuideMarks.Row("touch-acts", rowTop);
        if (on)
            DrawSelfRow(setup, switchX, statusEnd);

        // A mailbox from before live boxes passes none of it on: said once here, so nobody waits for a pair to react. Its
        // words name others: Touch myself, drawn just above it, never goes to pairs.
        if (on && Config.PairingEnabled && plugin.Pairing.State == Pairing.MailboxState.Reachable && !plugin.Pairing.LiveCarried)
        {
            ImGui.Indent(29f * S);
            Ui.Wrapped(OldMailboxNote, Theme.Faint);
            ImGui.Unindent(29f * S);
        }
    }

    /// <summary> The name of the row under Pet and hold for the user's own body. </summary>
    internal const string SelfRowLabel = "Touch myself";

    /// <summary> Under Pet and hold while the mailbox is too old for live boxes. </summary>
    private const string OldMailboxNote = "Your pairs don't see you pet and hold them: your mailbox is too old for it. It still works on your screen.";

    private const string SelfHelp = "Pet and hold your own body with the mouse, like you do others. Only the places your hands can reach.";

    /// <summary>
    /// Under Pet and hold, on the user's own card while that is on: the mouse on the user's own body too. Its words and
    /// switch line up with the rows'; it has no ring, as it is part of the row above.
    /// </summary>
    private void DrawSelfRow(CharacterSetup setup, float switchX, float statusEnd)
    {
        var on = Config.ActsOnSelf;

        // The places it goes by are the body's own, whatever others may do there. With only arm places there is nothing to touch.
        var places = false;
        foreach (var spot in setup.Spots ?? [])
            places |= spot.Template is not (PartTemplates.Shoulders or PartTemplates.UpperArms);

        var (text, colour, tip) = !on ? (string.Empty, Theme.Faint, (string?)null)
            : !places ? ("no places yet", Theme.Warn, "Your places are the ones under \"Where others may touch me\". Switched off there, they still work for you.")
            : ("where your hands reach", Theme.Muted, null);
        OrderRow(0, SelfRowLabel, SelfHelp, on, false, text, colour, statusEnd, tip, sub: true);
        if (RowSwitch("##self", ref on, switchX))
        {
            Config.ActsOnSelf = on;
            Config.Save();
        }
    }

    /// <summary> 1: hands the user put somewhere by dragging, and the way to put them there. </summary>
    private void DrawPlacedRow(int rank, CharacterSetup setup, SceneMember? member, bool mine, bool live, string name)
    {
        // Switched off, placed hands stay saved but are not used, and there is nothing to place.
        var placer = plugin.Placer;
        var used = setup.PlacedHands;
        if (placer.Active && (!live || (mine && !used)))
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
            var (full, brief) = used ? WaitingWhy(member, hand) : (string.Empty, string.Empty);
            if (full.Length == 0)
                continue;

            if (waitingCount++ == 0)
                (waiting, waitingShort) = (full, brief);
            whyNot += (whyNot.Length > 0 ? "; " : string.Empty) + $"{hand.Name} ({full})";
        }

        var placing = mine && live && placer.Active;
        var (buttonX, switchX) = RowControls();

        // The words end where the small buttons are, also on another character's card, which has none on this row.
        var statusEnd = buttonX;

        // Under the mouse, always every hand put somewhere, and why any of them is not there right now.
        string? tip = null;
        if (pins > 0 && !used)
        {
            tip = $"{where}\n\nSaved for when you switch this on.";
        }
        else if (pins > 0 && live && waitingCount > 0)
        {
            tip = pins == 1
                ? $"{where}\n\nNot there now: {waiting}. It goes back when it can."
                : $"{where}\n\nNot there now: {whyNot}. {(waitingCount == 1 ? "It goes" : "They go")} back when it can.";
        }
        else if (pins > 0)
        {
            tip = where;
        }

        // While placing, the row only says so: what to do is said once, under it. A hand resting where it was put
        // comes first, with a word for any other that waits: after it on the row where that still fits, otherwise on
        // the line under the row. The place has the row's whole width, so the word never pushes it off the row.
        // Switched off, the row says so, also while a hand is still coming away.
        string text;
        Vector4 colour;
        var below = string.Empty;
        if (used && nowPlaced.Count > 0)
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
                : !used ? (string.Empty, Theme.Faint)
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
                ? "A hand you dragged onto someone. It stays while you are close, also in a hug, until you lift it. Your pairs see it too. Off: kept, but not used."
                : $"A hand {name}'s player dragged onto someone. Off: not used.",
            used, used && nowPlaced.Count > 0, text, colour, statusEnd, tip);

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

        // Only the user's own hands can be placed here; the switch is on every card, as the other rows' are.
        if (mine)
        {
            if (RowToggle("place", FontAwesomeIcon.HandPointer, placer.Active, buttonX, live && used,
                    placer.Active ? "Place: press again to stop placing hands." : "Place: shows your hands as pink handles. Drag one onto a blue ring on someone."))
                placer.Toggle();
            GuideMarks.Item("touch-place");
        }

        if (RowSwitch("##placed", ref used, switchX))
        {
            setup.PlacedHands = used;
            if (!used && mine && placer.Active)
                placer.Toggle();
            Config.Save();
        }

        Below();
        if (!placing)
            return;

        // While placing: what happened last, or else what to do; who here allows no places at all; and the hands put
        // somewhere so far, each with a way to lift it.
        placer.MarkShown();
        var indent = 29f * S;
        ImGui.Indent(indent);
        Ui.Wrapped(placer.Message.Length > 0 ? placer.Message : "Drag a pink handle onto a blue ring in the game.", Theme.Blue);

        // The one place that has no ring here: it is for the mouse, under Pet and hold.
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

            // Each hand with where it was put, and in a word why it is not there right now, if it is not.
            // The reason in full when both fit, otherwise in a word or two: the place keeps its side either way. The way
            // to lift it is in the column of the rows' small buttons.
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
    private void DrawHugRow(int rank, CharacterSetup setup, Member? hugPartner, bool mine, string name)
    {
        var (adjustX, switchX) = RowControls();
        var rowTop = ImGui.GetCursorScreenPos();
        var hugs = setup.Hugs;

        // The row has the hands only while an arm goes round: with both hands placed the two still lean in together,
        // but the hands are the placed row's, and only one row lights up for them.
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

        OrderRow(rank, "Hug",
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
    private void DrawHoldingRow(int rank, CharacterSetup setup, List<HandSetup> hands, bool mine, string name)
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
            // The switch says it.
            (text, colour) = (string.Empty, Theme.Faint);
        }
        else if (!any || !Config.HandsEnabled)
        {
            (text, colour) = ("no hand is on", Theme.Faint);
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
                ? "Hands that come close take hold, and let go when they drift apart. Off: no holding hands."
                : $"Hands that come close take hold. Off: {name}'s hands hold nobody's.",
            any && Config.HandsEnabled, nowHolding.Count > 0, text, colour, adjustX);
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

        BeginRowPanel(out var top);
        for (var i = 0; i < hands.Count; i++)
        {
            var hand = hands[i];
            if (!hand.Enabled)
                continue;

            // By place in the list: two hands of one's own making can have the same name.
            ImGui.PushID(i);
            var grab = hand.GrabDistance * 100f;
            if (Ui.SliderRow(hand.Name.Length > 0 ? hand.Name : "Unnamed", "How close another hand must come before this one takes hold.",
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
        var rowTop = ImGui.GetCursorScreenPos();
        var (adjustX, switchX) = RowControls();
        var whole = string.Empty;
        var below = string.Empty;
        var (text, colour) = nowReach.Count > 0 ? (PlacedLine(nowReach, StatusWidth(adjustX), out whole, out below), Theme.Blend(0.5f))
            : touching && hands.Count > 0 ? ($"within {hands[0].TouchDistance * 100f:F0} cm", Theme.Muted)
            : (string.Empty, Theme.Faint);
        var tip = nowReach.Count > 0 && text != whole ? whole : null;
        var rowStart = ImGui.GetCursorPosX();
        OrderRow(rank, "Reaching out",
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
        if (Ui.SliderRow("How far they reach out", "How far a hand reaches from where the animation has it.", ref reach, 10f, 60f, "%.0f cm", out var letGo))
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
            if (template.Movable && PartTemplates.IsOffered(setup, template.Id) && (has == null || Array.TrueForAll(template.Needs, has.Contains)) && (!template.Adult || adult))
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

            // One switch a place: on, a hand may rest there, hold and pet.
            var on = PartTemplates.IsOffered(setup, template.Id);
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
            var tip = !onBody
                ? $"{template.Description} This body lacks the bones for it."
                : touchedBy != null ? $"{template.Description} Right now: {touchedBy}." : template.Description;

            ImGui.PushID(template.Id);
            ImGui.BeginDisabled(!onBody);
            if (Ui.Chip(template.Label, mark, on && onBody, colour, tip))
            {
                PartTemplates.SetOffered(setup, template.Id, !on);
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
