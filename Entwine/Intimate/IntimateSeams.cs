using System;
using Entwine.Deform;

namespace Entwine.Intimate;

/// <summary> One of the two characters whose looping animation plays at the pace, as the game has it this frame; Moving while it walks or runs;
/// Ended when its mode says its loop is over, while Loops still holds that loop a moment; Ours while an animation of Entwine's own is laid on it, whose clock takes the pace itself. </summary>
internal readonly record struct PaceTarget(nint Character, int ObjectIndex, ulong GameObjectId, bool Loops, bool OneOff, bool Companion, bool Moving = false, bool Ended = false, bool Ours = false)
{
    /// <summary> Nobody: the place of a character that is not there. </summary>
    public static readonly PaceTarget None = new(0, -1, 0, false, false, false);

    /// <summary> True while its loop is on this frame: false at once when it is over. </summary>
    public bool LoopsNow => Loops && !Ended;

    /// <summary> True when the game's animation on it plays at a speed of Entwine's: a loop, not an emote that is over by itself, never while it walks, and never under an animation of Entwine's own. </summary>
    public bool Paced => LoopsNow && !OneOff && !Moving && !Ours;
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

    /// <summary> The same, each of the two at a speed of its own: a partner who has just come or left eases while the user goes on. </summary>
    void Write(in PaceTarget own, in PaceTarget partner, float speed, float partnerSpeed, float dt) => Write(own, partner, speed, dt);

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

/// <summary> Why whoever keeps the character in place let go by itself. </summary>
internal enum StayEnd
{
    None,

    /// <summary> The user kept trying to move. </summary>
    KeptMoving,

    /// <summary> A switch went off, or the game needs the character free: a fight, a cutscene, a change of zone. </summary>
    GameNeedsIt,

    /// <summary> It stopped working. </summary>
    Failed,
}

/// <summary> Whoever keeps the user's own character from walking off by a key (Interop.MoveLock). </summary>
internal interface IStayPut
{
    /// <summary> Why it cannot hold, in a few words; null while it can, as far as is known. </summary>
    string? Failure { get; }

    /// <summary> True while it holds the character. </summary>
    bool Holding { get; }

    /// <summary> Why it let go by itself since <see cref="LetGo"/> was last called; it holds no more until then. </summary>
    StayEnd Ended { get; }

    /// <summary> Once a frame of the render pass while the character should stay: it holds for the next few frames. </summary>
    void Hold();

    /// <summary> Lets go at once, and forgets why it last ended. </summary>
    void LetGo(string why);
}

/// <summary> What pairing writes into the partner's live box (one IntimateWire record), and who that partner is as the game names them. </summary>
internal readonly record struct IntimateOut(int PartnerIndex, ulong PartnerId, IntimateWire.Says Says, IntimateShared Flow, bool Dirty, RoundWire.Has Has = RoundWire.Has.None,
    SocketPick Pick = SocketPick.None);
