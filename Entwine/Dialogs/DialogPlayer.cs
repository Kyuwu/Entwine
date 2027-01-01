using System;

namespace Entwine.Dialogs;

/// <summary> Plays a dialogue: the letters come one by one, a box stays for as long as it is to, and a click goes on. Without the game, so the checks can play it. </summary>
internal sealed class DialogPlayer
{
    /// <summary> How many letters come a second, and how long the box takes to come and to go, in seconds. </summary>
    public const float LettersPerSecond = 42f, FadeFor = 0.18f;

    /// <summary> To read a box once all of it is there: this long, and so much more for each letter, in seconds. </summary>
    private const float ReadLeast = 1.1f, ReadEach = 0.045f;

    // A copy: what plays stays as it began while the user goes on writing.
    private Dialogue? playing;
    private float shownFor, leaving = -1f;

    /// <summary> The one that plays, as it was when it began; null for none. <see cref="Of"/> is the id of the one it was made from. </summary>
    public Dialogue? Playing => playing;
    public string Of { get; private set; } = string.Empty;
    public int At { get; private set; }

    public DialogBox? Box => playing is { } one && At < one.Boxes.Count ? one.Boxes[At] : null;

    /// <summary> How fast the letters of a box come: quicker where it would else be gone before all of it is there. </summary>
    private static float Speed(DialogBox box)
        => box.Stays == DialogStays.Seconds ? MathF.Max(LettersPerSecond, box.Text.Length / MathF.Max(box.Seconds * 0.6f, 0.1f)) : LettersPerSecond;

    private static float TypesFor(DialogBox box) => box.Text.Length / Speed(box);

    /// <summary> How long a box takes, in seconds; one that waits for a click counts as if it was read. </summary>
    public static float LastsFor(DialogBox box)
        => box.Stays == DialogStays.Seconds ? box.Seconds : TypesFor(box) + ReadLeast + ReadEach * box.Text.Length;

    /// <summary> How many letters show now; never half a sign. </summary>
    public int Letters
    {
        get
        {
            if (Box is not { } box)
                return 0;

            var count = Math.Clamp((int)(shownFor * Speed(box)), 0, box.Text.Length);
            return count > 0 && count < box.Text.Length && char.IsHighSurrogate(box.Text[count - 1]) ? count + 1 : count;
        }
    }

    public bool AllThere => Box is { } box && Letters >= box.Text.Length;

    /// <summary> It waits for a click now: the little stone shows. </summary>
    public bool Waits => leaving < 0f && AllThere && Box is { Stays: DialogStays.Click };

    /// <summary> How much of it is seen, 0 to 1: it fades in at the first box and out after the last. </summary>
    public float Seen => playing == null ? 0f : leaving >= 0f ? Math.Clamp(1f - leaving / FadeFor, 0f, 1f) : At == 0 ? Math.Clamp(shownFor / FadeFor, 0f, 1f) : 1f;

    /// <summary> Begins it anew, whatever played. False for one without a box. </summary>
    public bool Play(Dialogue dialogue)
    {
        if (dialogue.Boxes.Count == 0)
            return false;

        (playing, Of, At, shownFor, leaving) = (dialogue.Copy(), dialogue.Id, 0, 0f, -1f);
        return true;
    }

    public void Stop()
    {
        if (playing != null && leaving < 0f)
            leaving = 0f;
    }

    /// <summary> A click: all letters at once, and with all of them there the next box. </summary>
    public void Next()
    {
        if (leaving >= 0f || Box is not { } box)
            return;

        if (AllThere)
            GoOn();
        else
            shownFor = TypesFor(box) + 0.001f;
    }

    private void GoOn()
    {
        if (At + 1 < playing!.Boxes.Count)
            (At, shownFor) = (At + 1, 0f);
        else
            Stop();
    }

    /// <summary> Once a frame. </summary>
    public void Step(float dt)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        if (playing == null)
            return;

        if (leaving >= 0f)
        {
            leaving += dt;
            if (leaving >= FadeFor)
                (playing, Of, At, shownFor, leaving) = (null, string.Empty, 0, 0f, -1f);
            return;
        }

        shownFor += dt;
        if (Box is { Stays: not DialogStays.Click } box && shownFor >= LastsFor(box))
            GoOn();
    }
}
