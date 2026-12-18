using System;
using Entwine.Deform;

namespace Entwine.Intimate;

/// <summary> One of the two characters whose looping animation plays at the pace, as the game has it this frame; Moving while it walks or runs;
/// Ended when its mode says its loop is over, while Loops still holds that loop a moment. </summary>
internal readonly record struct PaceTarget(nint Character, int ObjectIndex, ulong GameObjectId, bool Loops, bool OneOff, bool Companion, bool Moving = false, bool Ended = false)
{
    /// <summary> Nobody: the place of a character that is not there. </summary>
    public static readonly PaceTarget None = new(0, -1, 0, false, false, false);

    /// <summary> True while its loop is on this frame: false at once when it is over. </summary>
    public bool LoopsNow => Loops && !Ended;

    /// <summary> True when its animation plays at a speed of Entwine's: a loop, not an emote that is over by itself, and never while it walks. </summary>
    public bool Paced => LoopsNow && !OneOff && !Moving;
}

/// <summary> One character that plays its looping animation at a speed of its own (1: as the game has it). </summary>
internal readonly record struct PaceAsk(PaceTarget Target, float Speed);

/// <summary> Whoever sets the speed of the game's own animations (Interop.AnimSpeed). </summary>
internal interface IPaceWriter
{
    /// <summary> True while it can write: the hook is in and every check it makes of the game holds. </summary>
    bool Works { get; }

    /// <summary> Once a frame while intimate mode is on or fading out, before the engine's step. </summary>
    void Write(in PaceTarget own, in PaceTarget partner, float speed, float dt);

    /// <summary> Once a frame while intimate mode does not write: every character with a speed of its own. </summary>
    void WriteAll(ReadOnlySpan<PaceAsk> asks, float dt)
    {
        if (asks.Length > 0)
            Write(asks[0].Target, asks.Length > 1 ? asks[1].Target : PaceTarget.None, asks[0].Speed, dt);
    }

    /// <summary> Once a frame while intimate mode writes: the characters with a speed of their own, played at it beside intimate mode's two. </summary>
    void Beside(ReadOnlySpan<PaceAsk> asks)
    {
    }

    /// <summary> Intimate mode has faded out, one of its switches went off, or the plugin unloads: every speed goes back exactly as the game had it, and nobody is tracked any more. </summary>
    void GiveBack();

    /// <summary> The same, with why in a few words for the log. </summary>
    void GiveBack(string why) => GiveBack();

    /// <summary> A change of zone or a logout: the characters are gone. </summary>
    void Forget();
}

/// <summary> What pairing writes into the partner's live box (one IntimateWire record), and who that partner is as the game names them. </summary>
internal readonly record struct IntimateOut(int PartnerIndex, ulong PartnerId, IntimateWire.Says Says, IntimateShared Flow, bool Dirty);
