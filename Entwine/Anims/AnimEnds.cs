using System;
using System.Numerics;

namespace Entwine.Anims;

/// <summary> What the plugin sees of the user and of the other one while an animation is chosen or plays, once a frame. </summary>
internal readonly record struct AnimSees()
{
    /// <summary> Entwine is on; its adult content is; and what lays the animation did not let go of it by itself, as after an error (in words for the log). </summary>
    public bool On { get; init; } = true;
    public bool Adult { get; init; } = true;
    public string Broke { get; init; } = string.Empty;

    /// <summary> Something else has the user's body now, in words after "you": "are in a fight". Empty for nothing. </summary>
    public string Busy { get; init; } = string.Empty;

    /// <summary> A cutscene shows, as far as the game says: it says the same for a moment as group pose begins and ends. </summary>
    public bool Cutscene { get; init; }

    /// <summary> Group pose is on: tools may put the user's copy anywhere there, and which emote it shows says nothing. </summary>
    public bool Posing { get; init; }

    /// <summary> The user walks, and where the game has them. </summary>
    public bool Walks { get; init; }
    public Vector3 Place { get; init; }

    /// <summary> And that ends nothing: neither a step of the user nor one of the other's (Configuration.AnimWalks). </summary>
    public bool MayWalk { get; init; }

    /// <summary> Where the game has the other one, when that is another player: they walk by themselves. Not finite for a companion, and while they are not drawn. </summary>
    public Vector3 OtherPlace { get; init; } = new(float.NaN);

    /// <summary> The looping emote the user plays, and the animation of one that is over by itself (0 for none). </summary>
    public string Loop { get; init; } = string.Empty;
    public ushort Once { get; init; }

    /// <summary> Another plugin plays an animation on one of the two. </summary>
    public bool Held { get; init; }

    /// <summary> The two are drawn; a body of theirs takes no part in this. </summary>
    public bool MeHere { get; init; } = true;
    public bool OtherHere { get; init; } = true;
    public bool NoPart { get; init; }

    /// <summary> The other one is out, or comes back by itself in a moment; and is only just being made. </summary>
    public bool OtherOut { get; init; } = true;
    public bool OtherComes { get; init; }
}

/// <summary> When an animation ends by itself, and why in a few words for the log. The rules only, without the game. </summary>
internal sealed class AnimEnds
{
    /// <summary> How long one of the two may not be drawn, in seconds: a redraw takes a moment, and a companion that is made anew, as when group pose begins, longer. </summary>
    public const float GoneMost = 4f, MadeAnewMost = 25f;

    /// <summary> How long whoever is waited for may take to come, in seconds: reading a look file alone may take twenty. </summary>
    public const float ComesWithin = 45f;

    /// <summary> How far the user may be from where it began, in metres: no key is needed to be moved, as by following somebody. </summary>
    public const float MovedMost = 0.3f;

    /// <summary> How long a cutscene has to show to be one, in seconds. </summary>
    private const float CutsceneFor = 0.5f;

    /// <summary> How long after group pose the user's own body is let settle before it counts again, in seconds. </summary>
    private const float SettlesIn = 2f;

    /// <summary> What the log names an emote that has no name in the game's list with: a pose of standing or sitting, which the game takes up by itself. </summary>
    private const string Unnamed = "emote #";

    /// <summary> Whoever was waited for did not come: could not be summoned, or not in time. </summary>
    public const string NotCome = "the other one did not come";

    /// <summary> The pair it is played with was seen to walk off, or to be moved. </summary>
    public const string TheyMoved = "the other one moved";

    private Vector3 began, theirs;
    private string loop = string.Empty;
    private ushort once;
    private float meGone, otherGone, waited, settles, watches;

    /// <summary> Chosen: from now on it is waited for. </summary>
    public void Choose() => meGone = otherGone = waited = watches = 0f;

    /// <summary> The two begin to play now. </summary>
    public void Begin(in AnimSees now)
    {
        (began, theirs, loop, once) = (now.Place, now.OtherPlace, now.Loop, now.Once);
        meGone = otherGone = settles = 0f;
    }

    /// <summary> Why it is over, empty while it goes on. </summary>
    /// <param name="plays"> The two play it; false while it is only chosen and somebody is waited for. </param>
    /// <param name="adult"> It is one for adults. </param>
    public string Why(in AnimSees now, float dt, bool plays, bool adult)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        meGone = now.MeHere ? 0f : meGone + dt;
        otherGone = now.OtherHere ? 0f : otherGone + dt;
        waited = plays ? 0f : waited + dt;
        watches = now.Cutscene && !now.Posing ? watches + dt : 0f;

        if (!now.On)
            return "Entwine is off";
        if (now.NoPart)
            return "a body that takes no part in animations";
        if (now.Broke.Length > 0)
            return now.Broke;
        if (adult && !now.Adult)
            return "adult content is off";
        if (now.Held)
            return "another plugin plays an animation on one of the two";
        if (now.Busy.Length > 0)
            return $"you {now.Busy}";
        if (watches > CutsceneFor)
            return "a cutscene";
        if (!now.OtherOut)
            return plays ? "the other one was sent away" : NotCome;
        if (!plays)
            return waited <= ComesWithin ? string.Empty : now.OtherHere ? "it did not begin in time" : NotCome;

        settles = now.Posing ? SettlesIn : MathF.Max(0f, settles - dt);
        if (settles > 0f)
            (loop, once) = (now.Loop, now.Once);
        else if (now.MayWalk)
            began = float.IsFinite(now.Place.X) ? now.Place : began;
        else if (now.Walks || float.IsFinite(now.Place.X) && Vector3.Distance(now.Place, began) > MovedMost)
            return "you moved";

        if (settles > 0f || now.MayWalk || !float.IsFinite(theirs.X))
            theirs = now.OtherPlace;
        else if (float.IsFinite(now.OtherPlace.X) && Vector3.Distance(now.OtherPlace, theirs) > MovedMost)
            return TheyMoved;

        // A loop goes on from before or is over: only one that begins is the user's wish for something else. The same with one that is over by itself.
        if (now.Loop != loop)
        {
            loop = now.Loop;
            if (loop.Length > 0 && !loop.StartsWith(Unnamed, StringComparison.Ordinal))
                return $"you began an emote ({loop})";
        }

        if (now.Once != once)
        {
            once = now.Once;
            if (once != 0)
                return "you began an emote";
        }

        if (meGone > GoneMost)
            return "your character is not drawn";
        return otherGone > (now.OtherComes ? MadeAnewMost : GoneMost) ? "the other one is not drawn" : string.Empty;
    }
}
