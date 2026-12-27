using System;
using Entwine.Deform;

namespace Entwine.Intimate;

/// <summary> Two others who are in a round with each other: the looping animation of the one who follows is put where the other's is, on this screen, and put back when one of them
/// plays it anew or the two have come apart. Only loops made for each other (as long as each other), and never during the climax. The one who leads is only read. </summary>
internal sealed class WatchedSync
{
    /// <summary> Loops that came apart by themselves are put back this often at the most, in microseconds, as a round's own Sync does it; one that plays anew, this soon after the last time. </summary>
    public const long ApartEvery = 1_500_000, AnewEvery = 250_000;

    private readonly Action<string> log;
    private nint leaderControl, followerControl;
    private long triedAt;
    private bool tried;

    /// <summary> The frame it was last stepped in, as PartnerTools counts them: one that was not stepped is over. </summary>
    public int SeenIn;

    /// <summary> How often the one who follows was put in step. </summary>
    public int Count { get; private set; }

    /// <summary> The two play loops made for each other at the same point right now, whoever saw to that. </summary>
    public bool InStep { get; private set; }

    public WatchedSync(Action<string> log) => this.log = log;

    /// <summary> One frame, with the gate held. True when the follower's animation was put somewhere. </summary>
    public bool Step(ILoopGame game, in PaceTarget leader, in PaceTarget follower, string leaderName, string followerName, bool calm, long now)
    {
        InStep = false;
        if (!game.Works || leader.Character == 0 || follower.Character == 0 || leader.Character == follower.Character)
            return false;

        var a = AnimSync.Read(game, leader, out _);
        var b = AnimSync.Read(game, follower, out _);
        if (!a.Valid || !b.Valid || !LoopMath.Matched(a, b))
            return false;

        if (LoopMath.Together(a, b))
        {
            // As they are: these are the clocks a loop that plays anew is told by.
            InStep = true;
            (leaderControl, followerControl) = (a.Control, b.Control);
            return false;
        }

        if (!calm)
            return false;

        var anew = !tried || a.Control != leaderControl || b.Control != followerControl;
        if (tried && now - triedAt < (anew ? AnewEvery : ApartEvery))
            return false;

        (tried, triedAt) = (true, now);
        var time = LoopMath.Follow(a, b);
        if (!game.TrySet(follower.Character, b, time, out var layers))
            return false;

        (leaderControl, followerControl) = (a.Control, b.Control);
        InStep = true;
        Count++;
        if (Count == 1 || anew)
            log($"animation sync: {followerName} and {leaderName}, both pairs, are in a round: {followerName}'s loop follows {leaderName}'s on this screen, {b.Time:F2} -> {time:F2} s ({a.Period:F2} s loops){(layers > 0 ? $"; {layers} more moved with it" : string.Empty)}");
        return true;
    }
}
