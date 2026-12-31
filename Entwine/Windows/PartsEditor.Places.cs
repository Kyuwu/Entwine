using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The last page of the Touch tab. For the user: the places nobody may touch, as who may come how close is picked per person on Pairs. For a companion, who has no page there:
/// "How close others get", four steps to pick from and the places that are an exception. </summary>
internal sealed partial class PartsEditor
{
    internal const string AddNever = "Place", AddException = "Exception";

    /// <summary> What closes and opens all places for adults at once, and the whole body. </summary>
    internal const string PrivatePlaces = "Private places", WholeBody = "Whole body";

    private static readonly (string Name, string Where, FontAwesomeIcon Icon)[] Steps =
    [
        ("Nobody", "Hands off", FontAwesomeIcon.Ban),
        ("Friendly", "Head, arms, back", FontAwesomeIcon.HandPaper),
        ("Cosy", "All but private", FontAwesomeIcon.HandHoldingHeart),
        ("Intimate", "Everywhere", FontAwesomeIcon.Fire),
    ];

    /// <summary> For the checks: where each step was drawn last, the exceptions shown, and the line under the steps. </summary>
    internal static readonly List<Vector2> StepAt = new();

    internal static readonly Dictionary<string, Vector2> ExceptionAt = new(StringComparer.Ordinal);

    internal static string ClosenessSeen { get; private set; } = string.Empty;

    internal static string TouchedNowSeen { get; private set; } = string.Empty;

    private readonly Phrases phrases = new();
    private readonly List<string> touchesNow = new();

    /// <summary> The places nobody may touch, each as a chip that opens it again, a button that adds one, and the way to who may touch the user at all. </summary>
    private void DrawNever(CharacterSetup setup, SceneMember? member, HashSet<string>? has, bool adult)
    {
        ExceptionAt.Clear();
        StepAt.Clear();
        var right = ImGui.GetWindowPos().X + ImGui.GetContentRegionMax().X;
        var (all, grown, closed, grownClosed) = (0, 0, 0, 0);
        foreach (var place in PartTemplates.Spots)
        {
            if (!CanExcept(place, has, adult, Closeness.Intimate))
                continue;

            var off = !PartTemplates.IsOffered(setup, place.Id);
            (all, closed) = (all + 1, closed + (off ? 1 : 0));
            if (place.Adult)
                (grown, grownClosed) = (grown + 1, grownClosed + (off ? 1 : 0));
        }

        var first = true;
        if (all > 0 && closed == all)
        {
            if (Closed(WholeBody, WholeBody, "Click to let others touch you again. Private places stay closed until you open them too."))
                SetPlaces(setup, adult, static place => !place.Adult, true);
        }
        else
        {
            var together = grown > 1 && grownClosed == grown;
            foreach (var place in PartTemplates.Spots)
            {
                if (CanExcept(place, has, adult, Closeness.Intimate) && !PartTemplates.IsOffered(setup, place.Id) && !(together && place.Adult)
                    && Closed(place.Id, place.Label, "Click to allow it again."))
                    SetPlace(setup, place, true);
            }

            if (together && Closed(PrivatePlaces, PrivatePlaces, "Click to allow them again."))
                SetPlaces(setup, adult, static place => place.Adult, true);
            if (!setup.FeetToo && Closed(TheirFeet, "With their feet", "Only hands now. Click to let others use their feet too."))
                SetFeet(setup, true);
        }

        const string add = AddNever;
        if (!first && closed < all)
            NextOnLine(right, Ui.ButtonWidth(add, FontAwesomeIcon.Plus));
        if (closed < all && Ui.Button(add, FontAwesomeIcon.Plus, tooltip: "Pick a place nobody may touch, not even your pairs."))
            ImGui.OpenPopup("add-never");
        if (ImGui.BeginPopup("add-never"))
        {
            foreach (var place in PartTemplates.Spots)
            {
                if (CanExcept(place, has, adult, Closeness.Intimate) && PartTemplates.IsOffered(setup, place.Id) && ImGui.Selectable(place.Label))
                    SetPlace(setup, place, false);
            }

            if (grown > 1 && grownClosed < grown && ImGui.Selectable(PrivatePlaces))
                SetPlaces(setup, adult, static place => place.Adult, false);
            // Private places too, also while they are not shown.
            if (ImGui.Selectable(WholeBody))
                SetPlaces(setup, true, static _ => true, false);
            if (setup.FeetToo && ImGui.Selectable("Anything with their feet (hands only)"))
                SetFeet(setup, false);
            ImGui.EndPopup();
        }

        Ui.Wrapped(NeverLine, Theme.Faint);
        DrawTouchedNow(member);

        bool Closed(string id, string label, string tip)
        {
            if (!first)
                NextOnLine(right, Ui.ChipWidth(label, FontAwesomeIcon.Times));
            first = false;
            var opens = Ui.Chip(label, FontAwesomeIcon.Times, true, Theme.Pink, tip);
            ExceptionAt[id] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
            return opens;
        }
    }

    internal const string NeverLine = "How close each person may come is picked on the Pairs page.";

    /// <summary> The chip for hands only, among the places. </summary>
    internal const string TheirFeet = "feet of others";

    private void SetFeet(CharacterSetup setup, bool on)
    {
        setup.FeetToo = on;
        Config.Save();
    }

    /// <summary> Opens or closes all places of a kind at once, also those only another body has, such as a tail. Private ones are left alone while they are not shown. </summary>
    private void SetPlaces(CharacterSetup setup, bool adult, Predicate<PartTemplate> which, bool on)
    {
        foreach (var place in PartTemplates.Spots)
        {
            if (which(place) && (adult || !place.Adult))
                PartTemplates.SetOffered(setup, place.Id, on);
        }

        Config.Save();
    }

    /// <summary> A companion's steps, what the picked one means, its exceptions, and who is touching where right now. </summary>
    private void DrawCloseness(CharacterSetup setup, SceneMember? member, HashSet<string>? has, bool adult, string name)
    {
        var step = ClosenessRules.Of(setup, adult);
        var picked = DrawSteps((int)step, adult ? Steps.Length : Steps.Length - 1);
        if (picked != (int)step)
        {
            step = (Closeness)picked;
            ClosenessRules.Set(setup, step);
            Config.Save();
        }

        ImGui.Spacing();
        ClosenessSeen = phrases.Get((int)step, name, "its", step switch
        {
            Closeness.Nobody => static (who, _) => $"No other hand goes anywhere on {who}.",
            Closeness.Friendly => static (who, whose) => $"Others may pat {whose} head and touch {whose} shoulders, arms and back.",
            Closeness.Cosy => static (who, whose) => $"Others may touch {who} everywhere, except {whose} private places.",
            _ => static (who, whose) => $"Others may touch {who} everywhere, {whose} private places too.",
        });
        Ui.Wrapped(ClosenessSeen);
        DrawExceptions(setup, has, adult, step);
        DrawTouchedNow(member);
    }

    /// <summary> The steps side by side in one low row, each with its icon and its name; where it allows touching is said under the row and on the tile's tip. Returns the one picked now. </summary>
    private static int DrawSteps(int step, int count)
    {
        StepAt.Clear();
        var row = Ui.BeginTiles(count);
        for (var i = 0; i < count; i++)
        {
            if (Ui.Tile(row, i, Steps[i].Icon, Steps[i].Name, Steps[i].Where, i == step, StepColour(i)))
                step = i;
            if (ImGui.IsItemHovered())
                Ui.Tooltip(Steps[i].Where);
            StepAt.Add(row.At(i) + row.Size * 0.5f);
        }

        Ui.EndTiles(row);
        return step;
    }

    /// <summary> Quiet for nobody, then blue, purple and pink the closer others may get. </summary>
    private static Vector4 StepColour(int step) => step switch
    {
        0 => Theme.Muted,
        1 => Theme.Blue,
        2 => Ui.RoleColour(3),
        _ => Theme.Pink,
    };

    /// <summary> "But not": each place this step allows that is switched off, a click puts it back; and a button that adds one. </summary>
    private void DrawExceptions(CharacterSetup setup, HashSet<string>? has, bool adult, Closeness step)
    {
        ExceptionAt.Clear();
        if (step == Closeness.Nobody)
            return;

        var right = ImGui.GetWindowPos().X + ImGui.GetContentRegionMax().X;
        var any = HasExceptions(setup, has, adult, step);
        if (any)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(Theme.Muted, "But not its");
        }

        foreach (var place in PartTemplates.Spots)
        {
            if (!CanExcept(place, has, adult, step) || PartTemplates.IsOffered(setup, place.Id))
                continue;

            NextOnLine(right, Ui.ChipWidth(place.Label, FontAwesomeIcon.Times));
            if (Ui.Chip(place.Label, FontAwesomeIcon.Times, true, StepColour((int)step), "Click to allow it again."))
                SetPlace(setup, place, true);
            ExceptionAt[place.Id] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
        }

        if (!setup.FeetToo && step >= Closeness.Cosy)
        {
            const string theirFeet = "Their feet";
            NextOnLine(right, Ui.ChipWidth(theirFeet, FontAwesomeIcon.Times));
            if (Ui.Chip(theirFeet, FontAwesomeIcon.Times, true, StepColour((int)step), "Only hands now. Click to let others use their feet too."))
            {
                setup.FeetToo = true;
                Config.Save();
            }
        }

        const string add = AddException;
        if (any)
            NextOnLine(right, Ui.ButtonWidth(add, FontAwesomeIcon.Plus));
        if (Ui.Button(add, FontAwesomeIcon.Plus, tooltip: "Pick a place nobody may touch."))
            ImGui.OpenPopup("add-exception");
        if (!ImGui.BeginPopup("add-exception"))
            return;

        foreach (var place in PartTemplates.Spots)
        {
            if (CanExcept(place, has, adult, step) && PartTemplates.IsOffered(setup, place.Id) && ImGui.Selectable(place.Label))
                SetPlace(setup, place, false);
        }

        if (setup.FeetToo && step >= Closeness.Cosy && ImGui.Selectable("Their feet (hands only)"))
        {
            setup.FeetToo = false;
            Config.Save();
        }

        ImGui.EndPopup();
    }

    /// <summary> Whether anything this step allows is switched off, so there is something to say "But not" about. </summary>
    private static bool HasExceptions(CharacterSetup setup, HashSet<string>? has, bool adult, Closeness step)
    {
        if (!setup.FeetToo && step >= Closeness.Cosy)
            return true;

        foreach (var place in PartTemplates.Spots)
        {
            if (CanExcept(place, has, adult, step) && !PartTemplates.IsOffered(setup, place.Id))
                return true;
        }

        return false;
    }

    /// <summary> Whether a place can be an exception: the step allows it, this body has it, and adult ones only with adult content on. </summary>
    private static bool CanExcept(PartTemplate place, HashSet<string>? has, bool adult, Closeness step)
        => ClosenessRules.Allows(step, place) && (adult || !place.Adult) && (has == null || Array.TrueForAll(place.Needs, has.Contains));

    private void SetPlace(CharacterSetup setup, PartTemplate place, bool on)
    {
        PartTemplates.SetOffered(setup, place.Id, on);
        Config.Save();
    }

    /// <summary> Goes on beside what was drawn last when this much still fits there, or else on the next line. </summary>
    private static void NextOnLine(float right, float width)
    {
        if (ImGui.GetItemRectMax().X + 6f * S + width <= right)
            ImGui.SameLine(0f, 6f * S);
    }

    /// <summary> Who is touching where right now; nothing while nobody is. </summary>
    private void DrawTouchedNow(SceneMember? member)
    {
        GatherTouches(member);
        TouchedNowSeen = touchesNow.Count == 0 ? string.Empty : $"Right now: {string.Join(", ", touchesNow)}.";
        if (touchesNow.Count == 0)
            return;

        Ui.Icon(FontAwesomeIcon.HandPaper, Theme.Blue, framed: false);
        ImGui.SameLine(0f, 6f * S);
        Ui.Wrapped(TouchedNowSeen, Theme.Text);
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
                touchesNow.Add($"{Words.HandLabel(hand)} on the {spot.Setup.Name.ToLowerInvariant()}");
        }

        foreach (var other in plugin.Deformer.Scene)
        {
            if (!other.Present)
                continue;

            foreach (var hand in other.Runtime.Hands)
            {
                if (hand.Act is { Phase: not ActPhase.Return } act && ReferenceEquals(act.Target, runtime))
                    touchesNow.Add($"{Words.HandLabel(hand)} {(act.Kind == ActKind.Hold ? "holds" : "pets")} the {act.Spot.Setup.Name.ToLowerInvariant()}");
            }
        }
    }
}
