using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> "How close others may get" on the Touch tab: four steps to pick from, and the places that are an exception. </summary>
internal sealed partial class PartsEditor
{
    /// <summary> The card's title, as other texts call it. </summary>
    internal const string ClosenessTitle = "How close others may get";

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

    /// <summary> The steps, what the picked one means, its exceptions, and who is touching where right now. </summary>
    private void DrawCloseness(CharacterSetup setup, SceneMember? member, HashSet<string>? has, bool adult, bool mine, string name)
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
        ClosenessSeen = phrases.Get((int)step, mine ? "you" : name, mine ? "your" : "its", step switch
        {
            Closeness.Nobody => static (who, _) => $"No other hand goes anywhere on {who}.",
            Closeness.Friendly => static (who, whose) => $"Others may pat {whose} head and touch {whose} shoulders, arms and back.",
            Closeness.Cosy => static (who, whose) => $"Others may touch {who} everywhere, except {whose} private places.",
            _ => static (who, whose) => $"Others may touch {who} everywhere, {whose} private places too.",
        });
        Ui.Wrapped(ClosenessSeen);
        DrawExceptions(setup, has, adult, step, mine);
        DrawTouchedNow(member);
    }

    /// <summary> The steps side by side, each with its icon, its name and where it allows touching. Returns the one picked now. </summary>
    private static int DrawSteps(int step, int count)
    {
        StepAt.Clear();
        var gap = 8f * S;
        var line = ImGui.GetTextLineHeight();
        var size = new Vector2((ImGui.GetContentRegionAvail().X - gap * (count - 1)) / count, line * 3f + 44f * S);
        var min = ImGui.GetCursorScreenPos();
        var list = ImGui.GetWindowDrawList();
        var rounding = 9f * S;
        for (var i = 0; i < count; i++)
        {
            var from = new Vector2(MathF.Round(min.X + i * (size.X + gap)), min.Y);
            ImGui.SetCursorScreenPos(from);
            if (ImGui.InvisibleButton(Steps[i].Name, size))
                step = i;
            var (on, hovered) = (i == step, ImGui.IsItemHovered());
            if (hovered)
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);

            var colour = StepColour(i);
            list.AddRectFilled(from, from + size, Theme.U32(on ? Vector4.Lerp(Theme.Card, colour, 0.2f) : hovered ? Theme.Raised : Theme.Window), rounding);
            list.AddRect(from, from + size, Theme.U32(on ? colour : hovered ? Theme.Muted : Theme.Line), rounding, ImDrawFlags.None, (on ? 1.6f : 1f) * S);
            if (on)
                Ui.Glow(list, from, from + size, rounding, colour, 0.7f, 3);

            var middle = from.X + size.X * 0.5f;
            Ui.IconAt(list, Steps[i].Icon, new Vector2(middle, from.Y + 21f * S), Theme.U32(on ? colour : hovered ? Theme.Muted : Theme.Faint), 1.35f);
            var top = from.Y + 38f * S;
            Centre(list, Steps[i].Name, middle, top, Theme.U32(on || hovered ? Theme.Text : Theme.Muted));
            CentreWrapped(list, Steps[i].Where, middle, top + line + 1f * S, size.X - 10f * S, Theme.U32(on ? Theme.Muted : Theme.Faint));
            StepAt.Add(from + size * 0.5f);
        }

        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(ImGui.GetContentRegionAvail().X, size.Y));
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

    private static void Centre(ImDrawListPtr list, string text, float middle, float top, uint ink)
        => list.AddText(new Vector2(MathF.Round(middle - ImGui.CalcTextSize(text).X * 0.5f), MathF.Round(top)), ink, text);

    /// <summary> The text in the middle, on two lines when it does not fit on one: split at the last space that fits. </summary>
    private static void CentreWrapped(ImDrawListPtr list, string text, float middle, float top, float room, uint ink)
    {
        var cut = text.Length;
        while (cut > 0 && ImGui.CalcTextSize(text[..cut]).X > room)
            cut = text.LastIndexOf(' ', cut - 1);
        if (cut <= 0 || cut == text.Length)
        {
            Centre(list, text, middle, top, ink);
            return;
        }

        Centre(list, text[..cut], middle, top, ink);
        Centre(list, text[(cut + 1)..], middle, top + ImGui.GetTextLineHeight(), ink);
    }

    /// <summary> "But not": each place this step allows that is switched off, a click puts it back; and a button that adds one. </summary>
    private void DrawExceptions(CharacterSetup setup, HashSet<string>? has, bool adult, Closeness step, bool mine)
    {
        ExceptionAt.Clear();
        if (step == Closeness.Nobody)
            return;

        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, mine ? "But not my" : "But not its");
        var right = ImGui.GetWindowPos().X + ImGui.GetContentRegionMax().X;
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

        const string add = "Exception";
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
