using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Companions;

/// <summary> One of the user's pairs whose character is in sight right now, with what their plugin says about their companions. </summary>
internal sealed record OwnerInSight(string Identity, string Name, int ObjectIndex, ulong GameObjectId, float Distance, bool Synced, string? Companions, string? Setup,
    Pairs.Trust Trust = Pairs.Trust.Pair, Pairing.PairClose Close = Pairing.PairClose.All);

/// <summary> Whether a pair's companion shows on the user's screen. </summary>
internal enum MirrorStatus
{
    Shown,

    /// <summary> The user pressed Hide. </summary>
    Hidden,

    /// <summary> Not shown, for a reason the row says. </summary>
    NotShown,
}

/// <summary> A pair's companion that is to be on the user's screen, and everything it takes to put it there. </summary>
internal sealed record MirrorWish(string Key, string Owner, string OwnerName, string Original, string Shown, int OwnerIndex, ulong OwnerId, SharedCompanion State, bool Modded, string Scene, Pairs.Trust Trust = Pairs.Trust.Pair,
    Pairing.PairClose Close = Pairing.PairClose.All);

/// <summary> How a pair's companion moves on the user's screen: by the same steering as on its owner's, with its owner's character here as the one it follows. </summary>
internal static class MirrorMotion
{
    /// <summary> How far its owner here may be from where they stood on their own screen as it came to rest, in metres, for that resting spot to count. </summary>
    public const float RestOwnerWithin = 1.0f;

    /// <summary> Further from its resting spot than this it walks there, in metres; nearer, it stands. </summary>
    public const float RestWithin = 0.15f;

    /// <summary> True when its resting spot on its owner's screen counts here now: its owner stands, where they stood then. </summary>
    public static bool Resting(SharedCompanion state, Heading heading, Vector3 owner)
    {
        if (!state.Rest || state.Anchored || heading.Speed >= Heading.Moving)
            return false;

        var off = owner - state.RestOwnerAt;
        off.Y = 0f;
        return off.Length() <= RestOwnerWithin;
    }

    public static void Step(Steering steer, Heading heading, SharedCompanion state, Vector3 owner, float ownerFacing, float dt, bool held)
    {
        if (held || (state.Mode == SharedMode.Staying && !state.Anchored))
        {
            steer.Stay(dt);
            return;
        }

        if (Resting(state, heading, owner))
        {
            var away = state.RestAt - steer.Position;
            away.Y = 0f;
            if (away.Length() > RestWithin)
            {
                if (steer.Arrived)
                    steer.Rouse();
                steer.Follow(state.RestAt, owner, state.RestFacing, dt, faces: !state.KeepsFacing);
            }
            else
            {
                steer.Stay(dt);
                steer.TurnTo(state.RestFacing, dt);
            }

            return;
        }

        if (state.Anchored)
        {
            var off = state.At - steer.Position;
            off.Y = 0f;
            if (steer.Arrived && off.Length() <= Steering.LeaveBeyond)
            {
                steer.Stay(dt);
                steer.TurnTo(state.Facing, dt);
            }
            else
            {
                steer.Follow(state.At, owner, state.Facing, dt, faces: !state.KeepsFacing);
            }

            return;
        }

        var distance = state.Mode == SharedMode.Coming ? CompanionConfig.FollowLeast : state.FollowDistance;
        steer.Follow(FollowSpots.Spot(owner, heading.Angle, state.Spot, distance), owner, ownerFacing, dt, heading.Speed, leash: Steering.Leash(distance), faces: !state.KeepsFacing);
    }
}

/// <summary> A pair's companion as the window lists it. </summary>
internal readonly record struct MirrorRow(string Key, string Owner, string OwnerName, string Original, MirrorStatus Status, string Why, bool Modded = false);

/// <summary> Which of the pairs' companions are shown on the user's screen, and under which names. </summary>
internal sealed class MirrorPlan
{
    /// <summary> As many pairs' companions as the user may choose to see at once. </summary>
    public const int MostAllowed = 4;

    public List<MirrorWish> Wishes { get; } = new();

    public List<MirrorRow> Rows { get; } = new();

    /// <summary> What could not be read, by owner: for the log. </summary>
    public List<(string Owner, string OwnerName, string Problem)> Unreadable { get; } = new();

    /// <summary> What each owner's plugin says, and whether it said so lately: for the log. </summary>
    public List<(OwnerInSight Owner, SharedCompanions Said, bool Fresh)> Heard { get; } = new();

    public static string KeyOf(string owner, string companion) => $"{owner}|{companion}";

    public static MirrorPlan Decide(IReadOnlyList<OwnerInSight> owners, int most, IReadOnlySet<string> hidden, Func<string, bool> taken,
        IReadOnlyDictionary<string, string> named, long nowUnixMs, Func<string?, string>? scene = null, NameRule rule = NameRule.TwoWords)
    {
        var plan = new MirrorPlan();
        most = Math.Clamp(most, 1, MostAllowed);
        scene ??= MirrorSetup.From;

        var sorted = new List<OwnerInSight>(owners);
        // Those of real pairs first, however far off: only so many show.
        sorted.Sort(static (a, b) => (a.Trust == Pairs.Trust.Pair) != (b.Trust == Pairs.Trust.Pair) ? (a.Trust == Pairs.Trust.Pair ? -1 : 1) : a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : string.CompareOrdinal(a.Identity, b.Identity));

        var candidates = new List<(OwnerInSight Owner, SharedCompanion Companion, string Key)>();
        foreach (var owner in sorted)
        {
            if (string.IsNullOrEmpty(owner.Companions))
                continue;

            if (!CompanionShare.TryDecode(owner.Companions, out var said, out var problem))
            {
                plan.Unreadable.Add((owner.Identity, owner.Name, problem));
                continue;
            }

            var fresh = CompanionShare.Fresh(said.Stamp, nowUnixMs);
            plan.Heard.Add((owner, said, fresh));
            foreach (var companion in said.Companions)
            {
                var key = KeyOf(owner.Identity, companion.Name);
                if (!fresh)
                    plan.Rows.Add(new MirrorRow(key, owner.Identity, owner.Name, companion.Name, MirrorStatus.NotShown, $"{owner.Name}'s Entwine has not said anything about it for a while"));
                else
                    candidates.Add((owner, companion, key));
            }
        }

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, _, key) in candidates)
        {
            if (!hidden.Contains(key) && named.TryGetValue(key, out var had))
                used.Add(had);
        }

        var shown = 0;
        foreach (var (owner, companion, key) in candidates)
        {
            var modded = companion.CopyOfOwner && owner.Synced;
            if (hidden.Contains(key))
            {
                plan.Rows.Add(new MirrorRow(key, owner.Identity, owner.Name, companion.Name, MirrorStatus.Hidden, "you hid it", modded));
                continue;
            }

            if (shown >= most)
            {
                plan.Rows.Add(new MirrorRow(key, owner.Identity, owner.Name, companion.Name, MirrorStatus.NotShown, $"you show at most {most} of your pairs' companions at once"));
                continue;
            }

            var name = named.TryGetValue(key, out var kept) && !taken(kept) ? kept : string.Empty;
            if (name.Length == 0)
            {
                name = MirrorNames.Pick(companion.Name, owner.Name, candidate => taken(candidate) || used.Contains(candidate), rule);
                if (name.Length == 0)
                {
                    plan.Rows.Add(new MirrorRow(key, owner.Identity, owner.Name, companion.Name, MirrorStatus.NotShown, "every name it could have is taken here"));
                    continue;
                }

                used.Add(name);
            }

            shown++;
            plan.Wishes.Add(new MirrorWish(key, owner.Identity, owner.Name, companion.Name, name, owner.ObjectIndex, owner.GameObjectId, companion, modded,
                MirrorSetup.With(scene(owner.Setup), companion.Pins), owner.Trust, owner.Close));
            plan.Rows.Add(new MirrorRow(key, owner.Identity, owner.Name, companion.Name, MirrorStatus.Shown, string.Empty, modded));
        }

        return plan;
    }
}
