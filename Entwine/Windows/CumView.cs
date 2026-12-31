using System;

namespace Entwine.Windows;

/// <summary> The intimate menu's Cum bar and Push out, as the menu shows them, and what they do. </summary>
internal sealed class CumView
{
    /// <summary> What the Cum bar says when hovered. </summary>
    public const string Tip = "Just you, right now, with no lead-up. Works outside intimate mode too. Pairs see it.";

    /// <summary> The bar shows: adult content and cum on, and the user's own body has a penis switched on, or comes from its pussy. </summary>
    public bool Shows { get; set; }

    /// <summary> A climax or a press of Cum goes on: the bar is greyed and says so. </summary>
    public bool Coming { get; set; }

    /// <summary> The bar does something. </summary>
    public bool MayCum { get; set; }

    /// <summary> Why the bar does nothing though nothing is coming, in one sentence for its hover; empty where it does, or says so itself. </summary>
    public string WhyNot { get; set; } = string.Empty;

    /// <summary> The user's own body is filled and nothing is in it: Push out shows at the bottom of the menu. </summary>
    public bool MayPushOut { get; set; }

    /// <summary> The user's own body has an opening that can hold something: Push out has its place on the menu then, also while there is nothing to let out. </summary>
    public bool Holds { get; set; }

    /// <summary> Why there is nothing to push out now, in one sentence; empty where there is. </summary>
    public string PushNot { get; set; } = string.Empty;

    /// <summary> Six pulses from the user's own penis or pussy, with no build-up. </summary>
    public Action? Cum { get; set; }

    /// <summary> Lets out what fills the user's own body. </summary>
    public Action? PushOut { get; set; }
}
