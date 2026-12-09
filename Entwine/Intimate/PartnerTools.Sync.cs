using System;
using System.Collections.Generic;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Intimate;

/// <summary> Sync: one per partner, the partner's looping animation put in step with the user's. The user's own animation is never written. </summary>
internal sealed partial class PartnerTools
{
    /// <summary> How long a press waits to be handed to pairing before it is dropped, in microseconds: as long as it may be acted on. </summary>
    private const long PressKept = ToolsWire.PressFresh * 1000L;

    /// <summary> How long after a partner's view was drawn or pressed their loop counts as looked at: only then does an odd one go in the log. </summary>
    private const long LookedFor = 1_000_000;

    /// <summary>
    /// A partner's loop is read every frame while it matters (kept together, a press waiting, or looked at); the others
    /// only every this many frames, which is soon enough for what a press can do, and the user's own loop only in a
    /// frame that reads one of them.
    /// </summary>
    private const int IdleEvery = 8;

    /// <summary>
    /// The Sync button's tooltip while it can be pressed: with a partner whose screen does the same, a pair whose
    /// screen has said nothing yet, and anybody else.
    /// </summary>
    private const string TipBoth = ToolsView.SyncWords + "\nTheir screen does the same.",
        TipMaybe = ToolsView.SyncWords + "\n" + ReachMaybe,
        TipHere = ToolsView.SyncWords + "\nOnly on your screen.";

    /// <summary> What a press does on the screen of a pair whose screen has said nothing yet. </summary>
    internal const string ReachMaybe = ToolsView.ReachMaybe;

    /// <summary>
    /// The game part of Sync: reads and sets where a body is in its loop (Interop.LoopClocks), put here by the plugin.
    /// None offline: then the button is dim.
    /// </summary>
    public ILoopGame? LoopGame { get; set; }

    // One Sync per partner by name, kept for the session: its presses are numbered, and the partner's screen goes by the numbers.
    private readonly Dictionary<string, AnimSync> syncs = new(StringComparer.Ordinal);

    // The user's companions that stand in the user for an emote, each following the user's loop by itself.
    private readonly Dictionary<string, StandInSync> standIns = new(StringComparer.Ordinal);

    // Who was drawn at the last frame, as Sync reads them: the user's own body, and every other by name; and the user's
    // own loop as read this frame (once it is needed), with why there is none.
    private PaceTarget ownTarget = PaceTarget.None;
    private LoopClock ownClock = LoopClock.None;
    private LoopWhy ownWhy;
    private bool ownRead;
    private int syncFrames;
    private readonly Dictionary<string, PaceTarget> targets = new(StringComparer.Ordinal);

    // Which companions stand in the user right now, by name: said on the game's main thread (Tick).
    private readonly HashSet<string> standingIn = new(StringComparer.Ordinal);
    private readonly HashSet<string> standingNow = new(StringComparer.Ordinal);

    // What pairing says the pairs in sight know of Sync and Line up, by place in the object table and id: null for a
    // pair whose screen has said nothing yet this session.
    private readonly Dictionary<(int Index, ulong Id), ToolsWire.Knows?> pairsKnow = new();

    // Presses made here that pairing has not taken yet, and when each partner's view was last drawn or pressed.
    private readonly List<(string Name, byte Number, long At)> pressesOut = new();
    private readonly Dictionary<string, long> lookedAt = new(StringComparer.Ordinal);

    // Everything let go because Entwine is off: said once, not every frame.
    private bool syncOff;

    // Why Sync stopped working for the session, after an error in its part of the frame; null while it works.
    private string? syncFailure;

    private const string SyncBroke = "Sync stopped working. The log says why.";

    private AnimSync SyncOf(string name)
    {
        if (!syncs.TryGetValue(name, out var sync))
            syncs[name] = sync = new AnimSync(FileLog.Write);
        return sync;
    }

    /// <summary> The user pressed Sync for this partner, with the gate held. The partner may not be drawn right now (<see cref="ToolPartner.Here"/>). </summary>
    private ToolSaid SyncPressed(in ToolPartner partner, long now)
    {
        var first = ToolsView.FirstName(partner.Name);
        if (syncFailure != null)
            return new ToolSaid(false, SyncBroke);
        if (LoopGame is not { Works: true })
            return new ToolSaid(false, "The game's animations cannot be read.");
        if (!partner.Here)
            return new ToolSaid(false, $"{first} is not here.");

        lookedAt[partner.Name] = now;
        var sync = SyncOf(partner.Name);
        if (!sync.Press(now))
            return new ToolSaid(false, sync.WhyNot);

        // Handed to pairing at its next tick; dropped once it is too old to be acted on.
        pressesOut.RemoveAll(p => now - p.At > PressKept);
        if (pressesOut.Count >= 8)
            pressesOut.RemoveAt(0);
        pressesOut.Add((partner.Name, sync.Presses.Number, now));
        var reach = partner.Companion ? Reach.Here : ReachOf(partner.Name, ToolsWire.Knows.Sync);
        return new ToolSaid(true, $"{first}'s animation is put in step with yours. {(reach == Reach.Here ? "Only on your screen." : "On its way to their screen.")}");
    }

    /// <summary> The Sync part of the partner's view: whether it can be pressed, its tooltip, and whether it is lit. With the gate held. </summary>
    private void FillSync(ToolsView view, in ToolPartner partner, long now)
    {
        lookedAt[partner.Name] = now;
        view.SyncLit = false;
        if (syncFailure != null)
        {
            view.MaySync = false;
            view.SyncTip = SyncBroke;
            return;
        }

        if (LoopGame is not { Works: true })
        {
            view.MaySync = false;
            view.SyncTip = "The game's animations cannot be read.";
            return;
        }

        if (!partner.Here)
        {
            view.MaySync = false;
            view.SyncTip = $"{ToolsView.FirstName(partner.Name)} is not here.";
            return;
        }

        var sync = SyncOf(partner.Name);
        var reach = partner.Companion ? Reach.Here : ReachOf(partner.Name, ToolsWire.Knows.Sync);
        view.MaySync = sync.May;
        view.SyncLit = sync.Lit(now);
        view.SyncTip = !sync.May ? sync.WhyNot : reach switch
        {
            Reach.Both => TipBoth,
            Reach.Maybe => TipMaybe,
            _ => TipHere,
        };
    }

    /// <summary>
    /// Sync's part of the frame on its own: an error in it switches Sync off for the session, with one line in the
    /// log, and the rest of Entwine goes on. Nothing of Sync is written after that.
    /// </summary>
    private void FrameSyncSafely(IReadOnlyList<SceneMember> scene, SceneMember? own, bool live, float dt)
    {
        if (syncFailure != null)
            return;

        try
        {
            FrameProbe?.Invoke("sync");
            FrameSync(scene, own, live, dt);
        }
        catch (Exception e)
        {
            syncFailure = $"{e.GetType().Name}: {e.Message}";
            FileLog.Write($"animation sync: switched off for this session ({syncFailure})");
            pressesOut.Clear();
            try
            {
                StopSync(string.Empty);
            }
            catch (Exception)
            {
                // Its frame no longer runs, so nothing is written either way.
            }
        }
    }

    /// <summary> Why Sync stopped working for the session; null while it works. </summary>
    internal string? SyncFailure => syncFailure;

    /// <summary> Once a frame in the render hook, with the gate held: carries out what was pressed or heard, and keeps synced partners together. </summary>
    private void FrameSync(IReadOnlyList<SceneMember> scene, SceneMember? own, bool live, float dt)
    {
        if (!live)
        {
            if (!syncOff)
            {
                syncOff = true;
                StopSync("Entwine is off");
            }

            return;
        }

        syncOff = false;
        targets.Clear();
        ownTarget = own != null ? TargetOf(own) : PaceTarget.None;
        for (var i = 0; i < scene.Count; i++)
        {
            var member = scene[i];
            if (!ReferenceEquals(member, own) && member.Runtime.Editor != null)
                targets[member.Name] = TargetOf(member);
        }

        // Each partner drawn: what a press can do, a press that waits, and two kept together; one that matters every
        // frame, the others every IdleEvery-th. A partner no longer drawn who was kept together is stepped too, so it
        // lets go once it has been gone long enough.
        var game = LoopGame;
        var now = Clock();
        var idleDue = ++syncFrames % IdleEvery == 0;
        (ownRead, ownClock, ownWhy) = (false, LoopClock.None, default);
        foreach (var (name, target) in targets)
        {
            var sync = SyncOf(name);
            if (idleDue || Matters(sync, name, now))
                StepSync(sync, game, target, name, now, dt);
        }

        foreach (var (name, sync) in syncs)
        {
            if (!targets.ContainsKey(name) && (sync.Lock.On || sync.Asked))
                StepSync(sync, game, PaceTarget.None, name, now, dt);
        }

        // A companion that stands in the user for an emote follows the user's loop each time its own starts.
        if (game is not { Works: true })
            return;

        foreach (var (name, target) in targets)
        {
            if (!target.Companion || !standingIn.Contains(name))
            {
                if (standIns.Count > 0 && standIns.TryGetValue(name, out var was))
                    was.Reset();
                continue;
            }

            // One pressed for it is kept together by its own Sync.
            if (syncs.TryGetValue(name, out var pressed) && pressed.Lock.On)
                continue;

            if (!standIns.TryGetValue(name, out var standIn))
                standIns[name] = standIn = new StandInSync(FileLog.Write);
            standIn.Step(game, ownTarget, target, name);
        }
    }

    /// <summary> A partner whose loop is read every frame: never read yet, kept together, a press waiting, or looked at in the last second. </summary>
    private bool Matters(AnimSync sync, string name, long now)
        => sync.Unread || sync.Lock.On || sync.Asked || (lookedAt.TryGetValue(name, out var at) && now - at < LookedFor);

    private void StepSync(AnimSync sync, ILoopGame? game, in PaceTarget target, string name, long now, float dt)
    {
        // The user's own loop, read once in a frame for every partner, and only in a frame that needs it.
        if (!ownRead)
        {
            ownRead = true;
            ownClock = game is { Works: true } ? AnimSync.Read(game, ownTarget, out ownWhy) : LoopClock.None;
        }

        sync.Frame(game, ownTarget, ownClock, ownWhy, target, name, !InClimax(name), Matters(sync, name, now), now, dt);
        if (sync.TakeDone(out var here))
            Told(name, IntimateDid.Synced, here ? IntimateWho.Me : IntimateWho.Partner);
    }

    /// <summary> Every sync lets go, for a reason in a few words for the log: a zone change, a logout, Entwine stopped or closed. May come twice in a row. With the gate held. </summary>
    private void StopSync(string why)
    {
        foreach (var (name, sync) in syncs)
            sync.Reset(why, name);
        foreach (var standIn in standIns.Values)
            standIn.Reset();

        targets.Clear();
        ownTarget = PaceTarget.None;
    }

    /// <summary> A scene character as Sync reads it. </summary>
    private static PaceTarget TargetOf(SceneMember member)
        => new(member.Address, member.Slot.IsSet ? member.Slot.ObjectIndex : -1, member.Slot.IsSet ? member.Slot.GameObjectId : 0, member.Looping, member.Runtime.Emoting, member.FromCompanion);

    /// <summary> Which screens a press reaches. </summary>
    private enum Reach
    {
        /// <summary> Only this one: a companion, somebody who is not a shared pair, or a pair whose Entwine does not know it. </summary>
        Here,

        /// <summary> A shared pair whose screen has said nothing yet this session: theirs too if their Entwine knows it. </summary>
        Maybe,

        /// <summary> A shared pair whose Entwine knows it, as their newest box said. </summary>
        Both,
    }

    /// <summary> Which screens a press of this (Sync, Line up) reaches with this partner, as pairing last said. With the gate held. </summary>
    private Reach ReachOf(string name, ToolsWire.Knows what)
    {
        if (!targets.TryGetValue(name, out var target) || target.Companion || !pairsKnow.TryGetValue((target.ObjectIndex, target.GameObjectId), out var knows))
            return Reach.Here;

        return knows is not { } said ? Reach.Maybe : (said & what) != 0 ? Reach.Both : Reach.Here;
    }

    // ---- the game's main thread ----

    /// <summary> Every frame on the game's main thread: which of the user's companions stand in the user for an emote right now. </summary>
    public void Tick()
    {
        standingNow.Clear();
        if (plugin.Configuration.Companions is { Count: > 0 } configs && plugin.Companions is { } companions)
        {
            foreach (var config in configs)
            {
                if (companions.View(config).StandingIn)
                    standingNow.Add(config.Name);
            }
        }

        if (standingNow.Count == 0 && standingIn.Count == 0)
            return;

        lock (gate)
        {
            standingIn.Clear();
            standingIn.UnionWith(standingNow);
        }
    }

    // ---- pairing ----

    /// <summary>
    /// Pairing: what each shared pair in sight knows of Sync and Line up, by place in the object table and id; null
    /// for one whose screen has said nothing yet. Replaces what it said before.
    /// </summary>
    public void PairsKnow(IReadOnlyList<(int Index, ulong Id, ToolsWire.Knows? Knows)> pairs)
    {
        lock (gate)
        {
            pairsKnow.Clear();
            for (var i = 0; i < pairs.Count; i++)
                pairsKnow[(pairs[i].Index, pairs[i].Id)] = pairs[i].Knows;
        }
    }

    /// <summary>
    /// Pairing: the presses of Sync made here since it last asked, for partners drawn at the last frame: who (place in
    /// the object table and id), the press's number, and how many milliseconds ago it was. Companions are left out.
    /// </summary>
    public void TakePresses(List<(int Index, ulong Id, byte Number, int MsAgo)> into)
    {
        lock (gate)
        {
            if (pressesOut.Count == 0)
                return;

            var now = Clock();
            foreach (var (name, number, at) in pressesOut)
            {
                if (now - at <= PressKept && targets.TryGetValue(name, out var target) && !target.Companion && target.ObjectIndex >= 0)
                    into.Add((target.ObjectIndex, target.GameObjectId, number, (int)Math.Clamp((now - at) / 1000, 0, ushort.MaxValue)));
            }

            pressesOut.Clear();
        }
    }

    /// <summary>
    /// Pairing: what the screen of the pair at this place says of their last press of Sync, with how many milliseconds
    /// ago it was (the record's own age and the mailbox's). <paramref name="first"/>: the first word from that screen
    /// since its plugin or this one started.
    /// </summary>
    public void HearPress(int index, ulong id, byte number, int msAgo, bool first)
    {
        lock (gate)
        {
            if (syncFailure != null)
                return;

            foreach (var (name, target) in targets)
            {
                if (target.ObjectIndex != index || target.GameObjectId != id || target.Companion)
                    continue;

                if (SyncOf(name).Hear(number, msAgo, first, name) == SyncHeard.Follow)
                    lookedAt[name] = Clock();
                return;
            }
        }
    }
}
