using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Client.Game.Character;

namespace Entwine.Companions;

/// <summary> What companions do besides the rest: react when petted, walk hand in hand, find a way round walls,
/// fill the emote wheel, and wear a look from a file. </summary>
internal sealed unsafe partial class CompanionService
{
    /// <summary> What this file keeps for one companion. </summary>
    private sealed class Extra
    {
        public readonly PathFollower Path = new();
        public readonly PetReaction Reaction = new();

        /// <summary> Hand in hand: the side of the user it walks on (true for their right), or none; and whether it walks so this frame. </summary>
        public bool? Side;
        public bool HandOn;
        public bool HandTold;
        public long HandFrame = -1;

        /// <summary> The user's hands as last read: which are free; and how far beside the user it walks, by the two bodies' shoulders and how high their hands hang. </summary>
        public (bool Right, bool Left) Hands = (true, true);
        public float Beside = HandInHand.Beside;

        /// <summary> That distance has been read from the two bodies: from then on it settles on a new one unhurried (see HandInHand.BesideSettled). </summary>
        public bool BesideRead;

        /// <summary> When the log last heard of a pet on it. </summary>
        public long PetToldAt = long.MinValue / 2;

        /// <summary> Its look from a file, while it has one or is reading one. </summary>
        public FileLook? File;
    }

    private readonly Dictionary<Summoned, Extra> extras = new();
    private readonly RealmPaths paths = new();
    private readonly Random dice = new();
    private bool leftoversCleared;

    /// <summary> The name of the companion the wheel was last used for, to open on it again. </summary>
    internal string? WheelLast { get; set; }

    private Extra ExtraOf(Summoned companion)
    {
        if (!extras.TryGetValue(companion, out var extra))
            extras[companion] = extra = new Extra();
        return extra;
    }

    /// <summary> A plugin that finds paths answers. </summary>
    internal bool PathsPresent => paths.Present;

    /// <summary> Before the companions are looked after this frame: the pets that landed since, each noted on the companion it landed on. </summary>
    private void TakePets(long tick)
    {
        var petted = plugin.Deformer.Petted;
        while (petted.TryDequeue(out var name))
        {
            foreach (var companion in summoned)
            {
                if (companion.Name != name)
                    continue;

                var choice = companion.Pair is { } pair ? pair.State.Reacts : companion.Config.Reacts;
                if (choice == CompanionReaction.Off)
                    break;

                var extra = ExtraOf(companion);
                var emotes = extra.Reaction.Petted(choice, tick, dice.Next(PetReaction.OneIn));
                if (emotes || tick - extra.PetToldAt > 10_000)
                {
                    extra.PetToldAt = tick;
                    FileLog.Write($"companions: {Called(companion)} is petted and leans into the hand{(emotes ? "; a happy emote follows in a moment" : string.Empty)}");
                }

                break;
            }
        }
    }

    /// <summary> After a companion moved and was animated this frame: what the link engine is to know of it, and a happy emote that is due. </summary>
    private void Extras(Summoned companion, Character* chara, bool there, long tick)
    {
        var extra = ExtraOf(companion);
        var runtime = companion.Member?.Runtime ?? (companion.Pair != null && companion.InScene ? plugin.Deformer.Find(companion.Name)?.Runtime : null);
        if (runtime != null)
        {
            var reacts = companion.Pair is { } pair ? pair.State.Reacts : companion.Config.Reacts;
            runtime.LeansIntoPets = there && reacts != CompanionReaction.Off;
            runtime.HandInHand = there && extra.HandOn && extra.HandFrame == frame;
            runtime.HandInHandSide = runtime.HandInHand && extra.Side is { } right ? right ? 1 : -1 : 0;
        }

        var free = there && companion.Loop == null && companion.Waiting == null && !companion.StandIn.Active && !companion.With.Away && !AskedStay(companion) && companion.Steer.Gait == Gait.Idle && companion.RiseUntil == 0;
        if (extra.Reaction.Due(tick, free))
        {
            if (PetReaction.Pick(Emotes, dice.Next()) is { } happy)
                Play(companion, chara, happy, "it was petted");
            else
                FileLog.Write($"companions: {Called(companion)} would play a happy emote, but the game has none of {string.Join(", ", PetReaction.Happy)}");
        }

        if (there && companion.Pair == null)
            StepFile(companion, chara, extra, tick);
    }

    /// <summary> When a companion is gone: whatever this file kept for it goes too. </summary>
    private void ExtrasGone(Summoned companion)
    {
        if (!extras.Remove(companion, out var extra))
            return;

        if (extra.File is { } file)
            McdfLook.Drop(companion.Name, file);
    }

    /// <summary> One frame of following, or coming to the user: beside the user's free hand when it walks hand in hand. </summary>
    private void FollowStep(Summoned companion, Vector3 user, float userFacing, Heading heading, float dt)
    {
        var extra = ExtraOf(companion);
        var steer = companion.Steer;
        if (companion.Config.HandInHand && companion.Pair == null)
        {
            var (rightFree, leftFree) = extra.Hands = UserHandsFree(companion, extra.Hands, ref extra.Beside, ref extra.BesideRead, dt);
            var side = HandInHand.Side(rightFree, leftFree, extra.Side, HandInHand.OnRight(user, heading.Angle, steer.Position));
            if (side != extra.Side || !extra.HandTold)
            {
                extra.HandTold = true;
                FileLog.Write(side is { } right
                    ? $"companions: {companion.Name} walks hand in hand with you, on your {(right ? "right" : "left")}"
                    : $"companions: {companion.Name} would walk hand in hand, but both your hands are busy: it follows on its spot meanwhile");
            }

            extra.Side = side;
            if (side is { } onRight)
            {
                extra.HandOn = true;
                extra.HandFrame = frame;
                extra.Path.Reset();
                steer.FollowBeside(HandInHand.Spot(user, heading.Angle, onRight, extra.Beside), user, heading.Angle, dt, heading.Speed);
                return;
            }
        }
        else if (extra.HandOn || extra.HandTold)
        {
            FileLog.Write($"companions: {companion.Name} no longer walks hand in hand");
            extra.HandTold = false;
            extra.Side = null;
            extra.BesideRead = false;
        }

        extra.HandOn = false;
        // Called over, it comes all the way; following, it keeps the distance set for it.
        var distance = companion.Mode == CompanionMode.Coming ? CompanionConfig.FollowLeast : companion.Config.FollowDistance;
        var spot = FollowSpots.Spot(user, heading.Angle, companion.Spot, distance);
        Vector3? via = null;
        if (Config.CompanionPaths)
        {
            via = extra.Path.Via(steer.Position, spot, dt, paths);
            if (extra.Path.TakeSaid() is { Length: > 0 } said)
                FileLog.Write($"companions: {companion.Name}: {said}");
        }
        else
        {
            extra.Path.Reset();
        }

        steer.Follow(spot, user, userFacing, dt, heading.Speed, via, extra.Path.WayLeft, Steering.Leash(distance), companion.Config.LooksAtMe != CompanionGaze.Never);
    }

    /// <summary> Which of the user's hands are free for this companion to hold: holding nobody else, on nobody, not in a hug or an act. </summary>
    private (bool Right, bool Left) UserHandsFree(Summoned companion, (bool Right, bool Left) last, ref float beside, ref bool besideRead, float dt)
    {
        var mine = companion.Member?.Runtime;
        var (right, left) = (true, true);
        if (!System.Threading.Monitor.TryEnter(plugin.Deformer.Gate))
            return last;

        try
        {
            Member? user = null;
            foreach (var member in plugin.Deformer.Scene)
            {
                if (!member.Runtime.IsLocal)
                    continue;

                user = member.Runtime;

                foreach (var hand in member.Runtime.Hands)
                {
                    if (!hand.Standard)
                        continue;

                    var free = hand.Act == null && hand.Spot == null && !hand.Hugging && (hand.Partner == null || ReferenceEquals(hand.Partner.Owner, mine));
                    if (hand.IsRight)
                        right &= free;
                    else
                        left &= free;
                }
            }

            if (user != null && mine != null && LinkEngine.HandInHandBody(user, out _, out _, out _) && LinkEngine.HandInHandBody(mine, out _, out _, out _))
            {
                beside = HandInHand.BesideSettled(beside, HandInHand.BesideFor(user, mine), dt, !besideRead);
                besideRead = true;
            }
        }
        finally
        {
            System.Threading.Monitor.Exit(plugin.Deformer.Gate);
        }

        return (right, left);
    }

    /// <summary> The user's own companions that are out, for the wheel: each with whether it is picked in Entwine. </summary>
    internal List<(CompanionConfig Config, string Name, bool Picked)> WheelChoices()
    {
        var list = new List<(CompanionConfig, string, bool)>();
        foreach (var config in Config.Companions ?? [])
        {
            var view = View(config);
            if (view.Out && view.Drawn)
                list.Add((config, config.Name, view.Targeted));
        }

        return list;
    }

    /// <summary> "Come here": it gets up if it sits, and walks to the user; then it follows or stays as it is set to. </summary>
    public void AskCome(CompanionConfig config) => Ask(() =>
    {
        if (Find(config) is not { } companion)
            return;

        var body = Mine(companion);
        if (companion.Loop is { Holds: true } && body != null)
            StopLoop(companion, body, "told to come");

        companion.Returning = false;
        companion.Mode = CompanionMode.Coming;
        companion.Steer.Rouse();
        FileLog.Write($"companions: {companion.Name} is told to come here (wheel)");
    });

    /// <summary> "Stay here": it stays where it is until it is called. </summary>
    public void AskStay(CompanionConfig config) => Ask(() =>
    {
        if (Find(config) is not { } companion)
            return;

        companion.Returning = false;
        companion.Mode = CompanionMode.Staying;
        FileLog.Write($"companions: {companion.Name} is told to stay here (wheel)");
    });

    /// <summary> For a companion whose look is to come from a file, as what it wears or its body is about to go on: true while the file is not read and with Penumbra yet. </summary>
    private bool FileWaits(Summoned companion, LookPlan plan)
    {
        if (companion.Config.Look != CompanionLook.File)
            return false;

        var extra = ExtraOf(companion);
        if (extra.File is { } file && file.Path == companion.Config.LookFile && (file.Ready || file.Problem.Length > 0))
            return false;

        BeginFile(companion, extra);
        plan.Nothing();
        return true;
    }

    /// <summary> Starts reading a companion's look file, unless the one it is to wear is read or being read already. </summary>
    private void BeginFile(Summoned companion, Extra extra)
    {
        if (extra.File != null && extra.File.Path == companion.Config.LookFile)
            return;

        if (extra.File is { } old)
            McdfLook.Drop(companion.Name, old);
        if (!leftoversCleared)
        {
            leftoversCleared = true;
            McdfLook.ClearLeftovers();
        }

        extra.File = McdfLook.Start(companion.Name, companion.Config.LookFile);
    }

    /// <summary> How long at the most a new companion is kept from being drawn while its look file is read, in milliseconds. </summary>
    private const long FileHoldMs = 20_000;

    /// <summary> For a new companion whose look is a file: true while it must wait before it is drawn.
    /// The file's mods go into a Penumbra collection first, so it is drawn only once. </summary>
    private bool FileHolds(Summoned companion, Character* chara, long tick)
    {
        if (companion.Config.Look != CompanionLook.File || companion.Config.LookFile.Length == 0)
            return false;

        var extra = ExtraOf(companion);
        BeginFile(companion, extra);
        StepFile(companion, chara, extra, tick);
        var file = extra.File!;
        if (file.Ready || file.Problem.Length > 0)
            return false;
        if (tick - companion.MadeAt < FileHoldMs)
            return true;

        FileLog.Write($"companions: {companion.Name}: its look file is not read after {FileHoldMs / 1000} s; it is drawn now and takes the file's look once it is");
        return false;
    }

    /// <summary> What it wears, from its look file; null when its look comes from elsewhere. </summary>
    private LookResult? FileDress(Summoned companion, out bool applied)
    {
        applied = false;
        if (companion.Config.Look != CompanionLook.File || ExtraOf(companion).File is not { } file)
            return null;

        return file.Problem.Length > 0 && !file.Ready ? new LookResult(LookOutcome.Failed, file.Problem) : McdfLook.Glamour(companion.Name, file, companion.ObjectIndex, out applied);
    }

    /// <summary> The Customize+ body from the companion's look file, or none if the file has none.
    /// Null when its look does not come from a file. </summary>
    private LookResult? FileShape(Summoned companion)
    {
        if (companion.Config.Look != CompanionLook.File || companion.Config.LookFile.Length == 0)
            return null;

        if (ExtraOf(companion).File is { Ready: true } file && file.Loaded!.Header.CustomizePlus.Length > 0)
            return McdfLook.Shape(companion.Name, file, companion.ObjectIndex, Looks, ref companion.CustomizeProfile);

        if (companion.CustomizeProfile is { } before)
        {
            Looks.DropProfile(companion.Name, before);
            companion.CustomizeProfile = null;
        }

        return LookResult.Fine;
    }

    /// <summary> A file being read: once it is, its mods go to Penumbra, the companion is drawn anew with them, and what it wears and its body go on. </summary>
    private void StepFile(Summoned companion, Character* chara, Extra extra, long tick)
    {
        if (extra.File is not { Reading: { IsCompleted: true } reading } file || file.Ready || file.Problem.Length > 0 || file.Loaded != null)
            return;

        if (!reading.IsCompletedSuccessfully)
        {
            var error = reading.Exception?.GetBaseException();
            file.Problem = error is McdfException known ? known.Message : McdfProblems.Unreadable;
            FileLog.Write($"companions: {companion.Name}: the look file could not be used: {file.Problem}{(error is McdfException { Detail.Length: > 0 } more ? $" ({more.Detail})" : error is not McdfException and not null ? $" ({error.GetType().Name}: {error.Message})" : string.Empty)}");
            companion.Dress.Begin(tick, 0);
            companion.Dress.Report(new LookResult(LookOutcome.Failed, file.Problem), tick);
            return;
        }

        file.Loaded = reading.Result;
        var header = file.Loaded.Header;
        FileLog.Write($"companions: {companion.Name}: the look file is read in {(tick - file.StartedAt) / 1000f:F1} s: {header.Files.Count} files ({header.TotalBytes / 1048576f:F1} MB), {header.Swaps.Count} swaps"
                      + $"{(header.Glamourer.Length > 0 ? ", a Glamourer look" : ", no Glamourer look")}{(header.CustomizePlus.Length > 0 ? ", a Customize+ body" : string.Empty)}");

        var problem = McdfLook.GiveMods(companion.Name, file, companion.ObjectIndex);
        companion.CollectionProblem = problem;
        file.Ready = true;
        companion.Dress.Begin(tick, LookPlan.SettleMs);
        if (header.CustomizePlus.Length > 0 || companion.CustomizeProfile != null)
            companion.Shape.Begin(tick, LookPlan.SettleMs);
        if (file.Collection != Guid.Empty && companion.Drawn)
            Redraw(companion, chara, "its look file's mods are with Penumbra", tick);
    }

    /// <summary> Its look was changed or is tried again: a look file it no longer wears, or wears anew, goes. </summary>
    private bool FileChanged(Summoned companion, bool again)
    {
        var extra = ExtraOf(companion);
        if (extra.File is not { } file || (!again && companion.Config.Look == CompanionLook.File && file.Path == companion.Config.LookFile))
            return false;

        var redraw = file.Collection != Guid.Empty;
        McdfLook.Drop(companion.Name, file);
        extra.File = null;
        companion.CollectionProblem = string.Empty;
        return redraw;
    }
}
