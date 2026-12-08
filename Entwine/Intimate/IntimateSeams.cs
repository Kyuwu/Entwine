using Entwine.Deform;

namespace Entwine.Intimate;

// The seams of intimate mode: what the parts built beside each other hand to one another. Each is written down in
// INTIMATE-INTERFACES.md at the top of the repository; change one only together with that file.

/// <summary> One of the two characters whose looping animation plays at the pace, as the game has it this frame. </summary>
/// <param name="Character"> Where the character is in the game's memory this frame (a Character*); 0 while it is not drawn. Never keep it for a later frame. </param>
/// <param name="ObjectIndex"> Its place in the game's object table, and <paramref name="GameObjectId"/> its id: who it is from frame to frame. </param>
/// <param name="Loops"> It plays a looping animation: the game's own mode says a looping emote or a pose held in place, a companion is held in its animation by Entwine, or the emote table knows the loop. </param>
/// <param name="OneOff"> It plays an emote that is over by itself: its speed is the game's own meanwhile. </param>
/// <param name="Companion"> One of the user's own companions. </param>
internal readonly record struct PaceTarget(nint Character, int ObjectIndex, ulong GameObjectId, bool Loops, bool OneOff, bool Companion)
{
    /// <summary> Nobody: the place of a character that is not there. </summary>
    public static readonly PaceTarget None = new(0, -1, 0, false, false, false);
}

/// <summary>
/// Whoever sets the speed of the game's own animations (stage 3, Interop.AnimSpeed). Called from the render hook with
/// Deformer.Gate held, on the thread the game draws on. It writes to these two characters and to no other, and only on
/// this computer. While there is none (the hook is off, or was never built), the pace still drives Entwine's own
/// motion and the menu says so.
/// </summary>
internal interface IPaceWriter
{
    /// <summary> True while it can write: the hook is in and every check it makes of the game holds. False for good once one fails. </summary>
    bool Works { get; }

    /// <summary>
    /// Once a frame while intimate mode is on or fading out, before the engine's step. <paramref name="speed"/> is
    /// what both play at against the game's own speed (1: as the game has it); it is back at 1 by the end of the fade.
    /// A target that does not loop, or plays a one-off emote, is eased back to the game's own speed and left alone.
    /// </summary>
    void Write(in PaceTarget own, in PaceTarget partner, float speed, float dt);

    /// <summary> Intimate mode has faded out, one of its switches went off, or the plugin unloads: every speed goes back exactly as the game had it, and nobody is tracked any more. </summary>
    void GiveBack();

    /// <summary> A change of zone or a logout: the characters are gone. Forget them and write nothing. </summary>
    void Forget();
}

/// <summary> What pairing writes into the partner's live box (one IntimateWire record), and who that partner is as the game names them. </summary>
/// <param name="PartnerIndex"> The partner's place in the game's object table, and <paramref name="PartnerId"/> their id: pairing knows the pair by these, as it does for a pet or a hold. </param>
/// <param name="Says"> On while intimate mode is on with them; Left once the user left; nothing when it is simply over. </param>
/// <param name="Flow"> The flow as it is right now; means nothing unless <paramref name="Says"/> has On. </param>
/// <param name="Dirty"> Something changed that the partner has not been told: write at once, then call IntimateService.Told. </param>
internal readonly record struct IntimateOut(int PartnerIndex, ulong PartnerId, IntimateWire.Says Says, IntimateShared Flow, bool Dirty);
