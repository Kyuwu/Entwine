using System;

namespace Entwine.Windows;

/// <summary> Where the two are in the flow: going at a pace, building up, the climax, and resting after it. </summary>
internal enum IntimateStage
{
    /// <summary> Going at the pace chosen. </summary>
    Going,

    /// <summary> From the press of Climax to the climax: a short while of going faster. Slower holds it back. </summary>
    BuildUp,

    /// <summary> The climax itself, for both at once. </summary>
    Climax,

    /// <summary> After it: slow, until one of them presses Again. </summary>
    After,
}

/// <summary> Who pressed last. </summary>
internal enum IntimateBy
{
    Nobody,
    You,
    Them,
}

/// <summary> What was pressed last. Held back: Slower during the build-up, which called the climax off. </summary>
internal enum IntimateMove
{
    None,
    Slower,
    Faster,
    Again,
    Climax,
    HeldBack,
}

/// <summary>
/// What the intimate menu shows, and what its buttons do. Whoever runs the mode fills this in and keeps it up to date
/// (Intimate.IntimateBridge.Fill, once a frame), for both screens alike; the window only reads it and calls back.
/// Nothing in here touches the game: the preview fills it from a flow on a made-up clock to take its pictures.
/// </summary>
internal sealed class IntimateView
{
    /// <summary> How many paces there are, from the slowest to the fastest. </summary>
    public const int Paces = 5;

    /// <summary> The mode is on: the menu shows. </summary>
    public bool Active { get; set; }

    /// <summary> Who the user is with, by name. </summary>
    public string Partner { get; set; } = string.Empty;

    /// <summary> True when the other's screen follows this one: a pair who has the mode too. False for a companion, or somebody who is not paired. </summary>
    public bool InStep { get; set; }

    public IntimateStage Stage { get; set; }

    /// <summary> The pace picked, from 0, the slowest, to <see cref="Paces"/> - 1, the fastest. It stays as picked through the climax and after it. </summary>
    public int Pace { get; set; }

    /// <summary> What the menu calls the pace right now: its name while going and building up, "Together" during the climax, "Resting" afterwards. </summary>
    public string PaceLabel { get; set; } = string.Empty;

    /// <summary> How long the stage has been going, in seconds. What moves in the menu follows this, so both screens move alike. </summary>
    public float StageTime { get; set; }

    /// <summary> How long the build-up or the climax lasts, in seconds; afterwards, how long until Again is ready. 0 while going at a pace. </summary>
    public float StageLength { get; set; }

    /// <summary> Afterwards: how many seconds until Again does something; 0 once it does. </summary>
    public float AgainIn { get; set; }

    /// <summary> Going at a pace: how many seconds until Climax does something again after Again; 0 once it does. </summary>
    public float ClimaxIn { get; set; }

    // Which buttons do something right now. They come from the flow, never from the stage: a button the flow would
    // not take is dim and deaf.

    /// <summary> Slower does something: a step slower, or during the build-up it holds back. </summary>
    public bool MaySlower { get; set; }

    /// <summary> Faster does something. </summary>
    public bool MayFaster { get; set; }

    /// <summary> Either of the two pace buttons does something. </summary>
    public bool MayPace => MaySlower || MayFaster;

    /// <summary> Climax does something: not during a climax, and not in the first seconds after Again. </summary>
    public bool MayClimax { get; set; }

    /// <summary> Again does something: a few seconds after the climax. </summary>
    public bool MayAgain { get; set; }

    /// <summary> Who pressed last, and what: for the line of status. </summary>
    public IntimateBy LastBy { get; set; }

    public IntimateMove LastMove { get; set; }

    /// <summary>
    /// One plain line the menu shows in place of its usual status while something of the mode cannot work, such as
    /// "No looping animation to slow."; empty for none. A press still shows for a few seconds first.
    /// </summary>
    public string Note { get; set; } = string.Empty;

    /// <summary> The menu stays where it is and stays open. </summary>
    public bool Pinned { get; set; }

    /// <summary> A step slower. During the build-up this holds back: the climax is called off and the pace goes on a step slower. </summary>
    public Action? Slower { get; set; }

    /// <summary> A step faster. </summary>
    public Action? Faster { get; set; }

    /// <summary> Starts the build-up to the climax, for both. </summary>
    public Action? Climax { get; set; }

    /// <summary> After the climax: goes on. </summary>
    public Action? Again { get; set; }

    /// <summary> Pinned or not, as the user just chose. </summary>
    public Action<bool>? Pin { get; set; }

    /// <summary> The user closed the menu. The mode goes on; the key or /entwine intimate brings the menu back. </summary>
    public Action? Close { get; set; }
}
