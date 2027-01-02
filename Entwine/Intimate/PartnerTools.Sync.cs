using System;
using System.Collections.Generic;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Intimate;

/// <summary> Sync: one per partner, the partner's looping animation put in step with the user's. </summary>
internal sealed partial class PartnerTools
{
    /// <summary> How long a press waits to be handed to pairing before it is dropped, in microseconds: as long as it may be acted on. </summary>
    private const long PressKept = ToolsWire.PressFresh * 1000L;

    /// <summary> How long after a partner's view was drawn or pressed their loop counts as looked at: only then does an odd one go in the log. </summary>
    private const long LookedFor = 1_000_000;

    /// <summary> A partner's loop that does not matter right now is read once in this many frames; one kept together, pressed or looked at every frame. </summary>
    private const int IdleEvery = 8;

    /// <summary> The Sync button's tooltip while it can be pressed: with a partner whose screen does the same, a pair whose screen has said nothing yet, and anybody else. </summary>
    private const string TipBoth = ToolsView.SyncWords + "\nTheir screen does the same.",
        TipMaybe = ToolsView.SyncWords + "\n" + ReachMaybe,
        TipHere = ToolsView.SyncWords + "\nOnly on your screen.";

    /// <summary> What a press does on the screen of a pair whose screen has said nothing yet. </summary>
    internal const string ReachMaybe = ToolsView.ReachMaybe;

    /// <summary> The game part of Sync: reads and sets where a body is in its loop (Interop.LoopClocks), put here by the plugin. </summary>
    public ILoopGame? LoopGame { get; set; }

    private readonly Dictionary<string, AnimSync> syncs = new(StringComparer.Ordinal);

    private readonly Dictionary<string, StandInSync> standIns = new(StringComparer.Ordinal);

    private PaceTarget ownTarget = PaceTarget.None;
    private LoopClock ownClock = LoopClock.None;
    private LoopWhy ownWhy;
    private bool ownRead;

    /// <summary> The loop of the user's own emote is wanted, for a recording; and where it is now, as last read. </summary>
    public bool ReadsOwn { get; set; }
    public LoopClock OwnLoop { get; private set; } = LoopClock.None;
    private int syncFrames;
    private readonly Dictionary<string, PaceTarget> targets = new(StringComparer.Ordinal);

    private readonly HashSet<string> standingIn = new(StringComparer.Ordinal);
    private readonly HashSet<string> standingNow = new(StringComparer.Ordinal);

    private readonly Dictionary<(int Index, ulong Id), ToolsWire.Knows?> pairsKnow = new();

    private readonly List<(string Name, byte Number, long At)> pressesOut = new();
    private readonly Dictionary<string, long> lookedAt = new(StringComparer.Ordinal);

    private bool syncOff;

    private string? syncFailure;

    private const string SyncBroke = "Sync stopped working. The log says why.";

    private AnimSync SyncOf(string name)
    {
        if (!syncs.TryGetValue(name, out var sync))
            syncs[name] = sync = new AnimSync(FileLog.Write);
        return sync;
    }

    /// <summary> The user pressed Sync for this partner, with the gate held. </summary>
    private ToolSaid SyncPressed(in ToolPartner partner, long now)
    {
        var first = ToolsView.FirstName(partner.Name);
        if (syncFailure != null)
            return new ToolSaid(false, SyncBroke);
        if (LoopGame is not { Works: true })
            return new ToolSaid(false, "The game's animations cannot be read.");
        if (!partner.Here)
            return new ToolSaid(false, $"{first} is not here.");

        if (IsHeld(partner.Name))
            return new ToolSaid(false, heldWords);

        lookedAt[partner.Name] = now;
        var sync = SyncOf(partner.Name);
        if (!sync.Press(now))
            return new ToolSaid(false, sync.WhyNot);

        pressesOut.RemoveAll(p => now - p.At > PressKept);
        if (pressesOut.Count >= 8)
            pressesOut.RemoveAt(0);
        pressesOut.Add((partner.Name, sync.Presses.Number, now));
        var reach = partner.Companion ? Reach.Here : ReachOf(partner.Name, ToolsWire.Knows.Sync);
        return new ToolSaid(true, $"{first}'s animation is put in step with yours. {(reach == Reach.Here ? "Only on your screen." : "On its way to their screen.")}");
    }

    /// <summary> Somebody came into a round in which the pace had moved the user's own loop alone: the two are put in step again, here only. With the gate held. </summary>
    public void InStepAgain(string name)
    {
        if (syncFailure != null || LoopGame is not { Works: true } || IsHeld(name))
            return;

        var now = Clock();
        lookedAt[name] = now;
        SyncOf(name).Again(now);
    }

    // In a round Sync is on from the start and stays on: with whom, whether the user switched it off, and when the two were last put in step for it.
    private string roundWith = string.Empty;
    private bool roundKeeps;
    private long roundTried;

    /// <summary> Once a frame in a round with somebody: Sync is on by itself, and whenever the two play loops that fit and are not kept together yet, they are put in step, on this screen
    /// alone. The other's Entwine does the same on theirs, so nobody is told. Nobody: the round is over, and the next one begins with it on. </summary>
    public void RoundSync(in ToolPartner partner, ToolsView? view, bool calm)
    {
        lock (gate)
        {
            if (view == null || partner.IsNobody)
            {
                roundWith = string.Empty;
                return;
            }

            if (roundWith != partner.Name)
                (roundWith, roundKeeps, roundTried) = (partner.Name, true, 0);

            var now = Clock();
            var held = IsHeld(partner.Name);
            var reads = syncFailure == null && LoopGame is { Works: true };
            var sync = SyncOf(partner.Name);
            if (roundKeeps && calm && reads && !held && sync.May && !sync.Lock.On && !sync.InStep && now - roundTried > 1_500_000)
            {
                roundTried = now;
                sync.Again(now);
            }

            // An animation of the tab has one clock for the two, so it keeps them together as well.
            view.SyncKeeps = roundKeeps;
            view.SyncHolds = roundKeeps && (held ? heldByUs : reads && (sync.InStep || sync.Lock.On));
        }
    }

    /// <summary> The user switched Sync off in this round, or on again: on is a press as ever, which a pair's screen hears of. </summary>
    public ToolSaid SwitchSync(in ToolPartner partner)
    {
        if (partner.IsNobody)
            return new ToolSaid(false, ToolsWho.NobodyWords(null));

        lock (gate)
        {
            var first = ToolsView.FirstName(partner.Name);
            if (roundWith == partner.Name && roundKeeps)
            {
                roundKeeps = false;
                if (syncs.TryGetValue(partner.Name, out var sync))
                    sync.Reset("Sync was switched off", partner.Name);
                return new ToolSaid(true, $"Sync is off with {first}.");
            }

            (roundWith, roundKeeps, roundTried) = (partner.Name, true, Clock());
            return SyncOf(partner.Name).May ? SyncPressed(partner, roundTried) : new ToolSaid(true, $"Sync is on with {first}.");
        }
    }

    /// <summary> The Sync part of the partner's view: whether it can be pressed, its tooltip, and whether it is lit. </summary>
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

        if (IsHeld(partner.Name))
        {
            view.MaySync = false;
            view.SyncTip = heldWords;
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

    /// <summary> Sync's part of the frame on its own: an error in it switches Sync off for the session, with one line in the log, and the rest of Entwine goes on. </summary>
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
            if (!ReferenceEquals(member, own) && member.Runtime.Editor != null && !heldNames.Contains(member.Name))
                targets[member.Name] = TargetOf(member);
        }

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

        OwnLoop = !ReadsOwn || game is not { Works: true } ? LoopClock.None : ownRead ? ownClock : AnimSync.Read(game, ownTarget, out _);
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
        if (!ownRead)
        {
            ownRead = true;
            ownClock = game is { Works: true } ? AnimSync.Read(game, ownTarget, out ownWhy) : LoopClock.None;
        }

        sync.Frame(game, ownTarget, ownClock, ownWhy, target, name, !InClimax(name), Matters(sync, name, now), now, dt);
        if (sync.TakeDone(out var here))
            Told(name, IntimateDid.Synced, here ? IntimateWho.Me : IntimateWho.Partner);
    }

    /// <summary> Every sync lets go, for a reason in a few words for the log: a zone change, a logout, Entwine stopped or closed. </summary>
    private void StopSync(string why)
    {
        foreach (var (name, sync) in syncs)
            sync.Reset(why, name);
        foreach (var standIn in standIns.Values)
            standIn.Reset();

        targets.Clear();
        ownTarget = PaceTarget.None;
    }

    /// <summary> A scene character as Sync and whoever sets the animations' speed are told of it; nobody for null. </summary>
    internal static PaceTarget TargetOf(SceneMember? member)
        => member == null ? PaceTarget.None : new PaceTarget(member.Address, member.Slot.IsSet ? member.Slot.ObjectIndex : -1, member.Slot.IsSet ? member.Slot.GameObjectId : 0, member.Loops, member.Runtime.Emoting, member.FromCompanion, member.Moving,
            member.LoopEnded && !member.Runtime.Animated, member.Runtime.Animated);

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

    /// <summary> Which screens a press of this (Sync, Line up) reaches with this partner, as pairing last said. </summary>
    private Reach ReachOf(string name, ToolsWire.Knows what)
    {
        if (!targets.TryGetValue(name, out var target) || target.Companion || !pairsKnow.TryGetValue((target.ObjectIndex, target.GameObjectId), out var knows))
            return Reach.Here;

        return knows is not { } said ? Reach.Maybe : (said & what) != 0 ? Reach.Both : Reach.Here;
    }

    /// <summary> Every frame on the game's main thread: which of the user's companions stand in the user for an emote right now. </summary>
    public void Tick()
    {
        LetHeldRunOut();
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

    /// <summary> Pairing: what each shared pair in sight knows of Sync and Line up, by place in the object table and id; null for one whose screen has said nothing yet. </summary>
    public void PairsKnow(IReadOnlyList<(int Index, ulong Id, ToolsWire.Knows? Knows)> pairs)
    {
        lock (gate)
        {
            pairsKnow.Clear();
            for (var i = 0; i < pairs.Count; i++)
                pairsKnow[(pairs[i].Index, pairs[i].Id)] = pairs[i].Knows;
        }
    }

    /// <summary> Pairing: the presses of Sync made here since it last asked, for partners drawn at the last frame. </summary>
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

    /// <summary> Pairing: what the screen of the pair at this place says of their last press of Sync, with how many milliseconds ago it was (the record's own age and the mailbox's). </summary>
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
