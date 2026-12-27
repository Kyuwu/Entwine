using System;
using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Intimate;

/// <summary> Sync for the rounds of others: where two pairs near are in a round with each other, their two looping animations are put in step on this screen, as Sync has them on
/// theirs. Each of the two says it of their own animation, and only the animation of the one who says it is ever put anywhere. </summary>
internal sealed partial class PartnerTools
{
    private readonly Dictionary<(int Index, ulong Id), WatchedSync> watchedSyncs = new();
    private readonly List<WatchedCouple> watchedCouples = new();
    private readonly List<(int Index, ulong Id)> watchedOver = new();
    private int watchedFrame;
    private string? watchedFailure;

    /// <summary> For the checks: how many of the others are looked at right now to be kept in step with whoever their round is with. </summary>
    internal int WatchedKept
    {
        get
        {
            lock (gate)
                return watchedSyncs.Count;
        }
    }

    /// <summary> For the checks: how often an animation of somebody else's was put in step for a round of theirs since the plugin started. </summary>
    internal int WatchedWrites { get; private set; }

    /// <summary> What the user's Entwine says to the pairs who watch their round (RoundWire.Has.InStep): Sync keeps this partner's looping animation and the user's together on this
    /// screen. Since a press; or by itself in a round (<paramref name="bySelf"/>: the menu that has Sync on from the start), until the user switches it off. Never while Sync
    /// cannot work here at all. </summary>
    internal bool KeepsInStep(string name, bool bySelf)
    {
        if (name.Length == 0)
            return false;

        lock (gate)
        {
            // A screen that cannot read the game's animations keeps nothing in step, whatever its menu says.
            if (syncFailure != null || LoopGame is not { Works: true })
                return false;

            if (syncs.TryGetValue(name, out var sync) && sync.Lock.On)
                return true;

            return bySelf && (roundKeeps || !string.Equals(roundWith, name, StringComparison.Ordinal));
        }
    }

    /// <summary> This part of the frame on its own: an error in it leaves the animations of others alone for the session, with one line in the log, and Sync itself goes on. </summary>
    private void FrameWatchedSafely(SceneMember? own, bool live)
    {
        if (watchedFailure != null)
            return;

        try
        {
            FrameWatched(own, live);
        }
        catch (Exception e)
        {
            watchedFailure = $"{e.GetType().Name}: {e.Message}";
            watchedSyncs.Clear();
            FileLog.Write($"animation sync: the animations of others in a round are left alone for this session ({watchedFailure})");
        }
    }

    /// <summary> Once a frame in the render hook, with the gate held, after the user's own Sync: each couple of others in a round that this screen shows has the animation of the one
    /// who says theirs is in step put where the other's is. </summary>
    private void FrameWatched(SceneMember? own, bool live)
    {
        watchedCouples.Clear();
        if (!live || syncFailure != null || LoopGame is not { Works: true } game)
        {
            watchedSyncs.Clear();
            return;
        }

        plugin.Deformer.WatchedCouples(watchedCouples);
        if (watchedCouples.Count == 0)
        {
            watchedSyncs.Clear();
            return;
        }

        var now = Clock();
        watchedFrame++;
        foreach (var couple in watchedCouples)
        {
            // Whoever says their animation is in step is the one that is put there, never the other: the later one in the game's table where both say it.
            SceneMember leads, follows;
            if (couple.TwoInStep && MayFollow(couple.Two, own))
                (leads, follows) = (couple.One, couple.Two);
            else if (couple.OneInStep && MayFollow(couple.One, own))
                (leads, follows) = (couple.Two, couple.One);
            else
                continue;

            if (!MayLead(leads, own))
                continue;

            (int Index, ulong Id) key = (follows.Slot.ObjectIndex, follows.Slot.GameObjectId);
            if (!watchedSyncs.TryGetValue(key, out var sync))
                watchedSyncs[key] = sync = new WatchedSync(FileLog.Write);

            sync.SeenIn = watchedFrame;
            if (sync.Step(game, TargetOf(leads), TargetOf(follows), leads.Name, follows.Name, couple.Calm, now))
                WatchedWrites++;
        }

        // Whoever was not looked at this frame is over: the next time begins anew.
        watchedOver.Clear();
        foreach (var (who, kept) in watchedSyncs)
        {
            if (kept.SeenIn != watchedFrame)
                watchedOver.Add(who);
        }

        foreach (var who in watchedOver)
            watchedSyncs.Remove(who);
    }

    /// <summary> A body whose animation may be read for a round of its own: somebody else's, drawn, not held still in group pose, and with the game's own animation on it: none of
    /// the Animations tab, none that another plugin plays. One that is held still leads nobody: whoever followed it would jump back to it again and again. </summary>
    private bool MayLead(SceneMember member, SceneMember? own)
        => !ReferenceEquals(member, own) && !member.Runtime.IsLocal && !member.FromCompanion && member.Address != 0 && member.Slot.IsSet && member.GameTime > 0f
           && !member.Runtime.Animated && !heldNames.Contains(member.Name);

    /// <summary> And one whose animation may be put somewhere for it: it stands, and the user's own Sync or round has nothing to say of it. </summary>
    private bool MayFollow(SceneMember member, SceneMember? own)
        => MayLead(member, own) && !member.Moving
           && !(syncs.TryGetValue(member.Name, out var mine) && (mine.Lock.On || mine.Asked))
           && !string.Equals(member.Name, roundWith, StringComparison.Ordinal) && !string.Equals(member.Name, intimate, StringComparison.Ordinal);
}
