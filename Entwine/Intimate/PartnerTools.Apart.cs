using Entwine.Anims;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Intimate;

/// <summary> Adjust while an animation of the Animations tab plays on the user and this partner: the same arrows, but they set the two apart in the animation itself (<see cref="AnimApart"/>), which goes on. Nothing
/// is on or off here: what is set counts with the arrows open or not. Line up has nothing to do then, as both are on one spot. With a companion the arrows can move the user instead, too. </summary>
internal sealed partial class PartnerTools
{
    /// <summary> With whom the arrows are open on top of the animation, by name; empty while they are folded. </summary>
    private string apartOpen = string.Empty;

    /// <summary> How the user and this one are set apart in the animation they play; null while they play none together. With the gate held. </summary>
    private AnimApart? ApartWith(string name) => plugin.Deformer.Anims is { } layer && name.Length > 0 && layer.With == name ? layer.Apart : null;

    /// <summary> Opens the arrows on what is set, or folds them again: what was set stays. </summary>
    private ToolSaid ApartToggled(in ToolPartner partner, AnimApart apart)
    {
        var first = ToolsView.FirstName(partner.Name);
        if (apartOpen == partner.Name)
        {
            FoldApart();
            return new ToolSaid(true, $"Adjust is off with {first}. What you set stays.");
        }

        if (InClimax(partner.Name))
            return new ToolSaid(false, NotInClimax);

        apartOpen = partner.Name;
        Told(partner.Name, IntimateDid.Adjusts, IntimateWho.Me);
        FileLog.Write($"line-up: the arrows are open on top of the animation, with {partner.Name} ({LineUpMath.Describe(apart.View)} of where it has them)");
        return new ToolSaid(true, $"Adjust is on with {first}, on top of the animation.");
    }

    /// <summary> The arrows fold: pressed again, or what they were open on is over. The line that says it is on is not to stay for longer than it is. </summary>
    private void FoldApart()
    {
        if (told.TryGetValue(apartOpen, out var last) && last.Did == IntimateDid.Adjusts)
            told[apartOpen] = last with { At = long.MinValue / 2 };
        apartOpen = string.Empty;
    }

    /// <summary> Which of the two the arrows move, with a companion. Both stay where they are. </summary>
    private static bool ApartMover(in ToolPartner partner, AnimApart apart, bool self)
    {
        if (!apart.Choose(self))
            return false;

        FileLog.Write($"line-up: the arrows move {(self ? "you" : partner.Name)} now, with {partner.Name}, on top of the animation: {LineUpMath.Describe(apart.Rows)} of where the other one is");
        return true;
    }

    private static bool ApartNudged(in ToolPartner partner, AnimApart apart, LineUpAxis axis, int direction, LineUpStep step)
    {
        if (!apart.Nudge(axis, direction, step))
            return false;

        FileLog.Write($"line-up: nudge {axis} {(direction > 0 ? "+" : "-")}{(step == LineUpStep.Small ? string.Empty : $" ({step})")} for {(apart.MoveMe ? "you" : partner.Name)}, on top of the animation: {LineUpMath.Describe(apart.Rows)}");
        return true;
    }

    private static bool ApartPlaced(in ToolPartner partner, AnimApart apart, in LineUpOffset offset, bool done)
    {
        var moved = apart.Place(offset);
        if (done)
            FileLog.Write($"line-up: placed by hand for {(apart.MoveMe ? "you" : partner.Name)}, on top of the animation: {LineUpMath.Describe(apart.Rows)}");
        return moved;
    }

    /// <summary> Reset: the two are as the animation has them. </summary>
    private static ToolSaid ApartReset(in ToolPartner partner, AnimApart apart)
    {
        if (!apart.Back())
            return new ToolSaid(false, "The animation has you both that way already.");

        FileLog.Write($"line-up: back to where the animation has both, with {partner.Name}");
        return new ToolSaid(true, "You are both as the animation has you again.");
    }

    private void FillApart(LineUpView view, in ToolPartner partner, AnimApart apart)
    {
        (view.InAnimation, view.On, view.WhyNot) = (true, apartOpen == partner.Name, InClimax(partner.Name) ? NotInClimax : string.Empty);
        (view.May, view.Both, view.Alone, view.Stays) = (view.WhyNot.Length == 0, apart.Shared, !apart.Shared, apart.Stays || apart.Shared);

        // Whoever is moved with a pair, the arrows move the other one as the user sees it. And a companion's place is not the animation's: pairs see her where she stood.
        (view.Offset, view.Real, view.Opposite, view.Stuck) = (apart.Rows, LineUpOffset.Zero, apart.Opposite, apart.Stuck());
        (view.Companion, view.MoveMe, view.Far, view.BothMoved, view.Ended) = (false, apart.MoveMe, false, apart.Own != LineUpOffset.Zero, string.Empty);
        (view.Chooses, view.MeTaken, view.MeElsewhere) = (apart.Chooses, string.Empty, false);
        foreach (var axis in LineUpView.Rows)
            view.Room[(int)axis] = apart.RangeOf(axis);
    }
}
