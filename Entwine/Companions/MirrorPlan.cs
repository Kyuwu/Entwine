using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Companions;

/// <summary> One of the user's pairs whose character is in sight right now, with what their plugin says about their companions. </summary>
/// <param name="Identity"> The pair as pairing names them: name, an @, and the number of their home world. </param>
/// <param name="ObjectIndex"> Where their character is in the game's list of objects. </param>
/// <param name="Distance"> How far their character stands from the user's, in yalms. </param>
/// <param name="Synced"> A sync plugin syncs the user with this character: it wears on the user's screen the look the sync plugin gives it. </param>
/// <param name="Companions"> What their companion box says; empty or null for nothing. </param>
/// <param name="Setup"> The setup they share with the user; null or empty for none. </param>
internal sealed record OwnerInSight(string Identity, string Name, int ObjectIndex, ulong GameObjectId, float Distance, bool Synced, string? Companions, string? Setup);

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
/// <param name="Key"> Who it is, whatever it is called here: its owner and its own name. </param>
/// <param name="Original"> Its name on its owner's screen. </param>
/// <param name="Shown"> The name it goes by here; the same unless that one is taken here. </param>
/// <param name="Modded"> A copy of its owner, who a sync plugin syncs the user with: it wears what the sync plugin gives its owner here. </param>
/// <param name="Scene"> The setup it takes part in the scene with (see <see cref="MirrorSetup"/>); empty for none. </param>
internal sealed record MirrorWish(string Key, string Owner, string OwnerName, string Original, string Shown, int OwnerIndex, ulong OwnerId, SharedCompanion State, bool Modded, string Scene);

/// <summary>
/// How a pair's companion moves on the user's screen: by the same steering as on its owner's, with its owner's
/// character here as the one it follows. Following, it keeps its own spot by its owner, worked out from where its owner
/// walks here, so nothing about where it walks has to travel; once it came to rest on its owner's screen, it goes to
/// exactly that spot and faces that way, for as long as its owner stands where they stood then. Staying, or sitting or
/// lying, it goes to where it stays on its owner's screen, stands there, and turns the way it faces there. Pure
/// arithmetic, so the offline checks run it.
/// </summary>
internal static class MirrorMotion
{
    /// <summary> How far its owner here may be from where they stood on their own screen as it came to rest, in metres, for that resting spot to count. </summary>
    public const float RestOwnerWithin = 1.0f;

    /// <summary> Further from its resting spot than this it walks there, in metres; nearer, it stands. Arriving brings it within <see cref="Steering.ArriveWithin"/>. </summary>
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

    /// <param name="held"> It sits or lies, or is getting up: it stays put, wherever it is. </param>
    public static void Step(Steering steer, Heading heading, SharedCompanion state, Vector3 owner, float ownerFacing, float dt, bool held)
    {
        if (held || (state.Mode == SharedMode.Staying && !state.Anchored))
        {
            steer.Stay(dt);
            return;
        }

        // Come to rest on its owner's screen, with its owner standing where they stood then: exactly there.
        if (Resting(state, heading, owner))
        {
            var away = state.RestAt - steer.Position;
            away.Y = 0f;
            if (away.Length() > RestWithin)
            {
                if (steer.Arrived)
                    steer.Rouse();
                steer.Follow(state.RestAt, owner, state.RestFacing, dt);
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
                steer.Follow(state.At, owner, state.Facing, dt);
            }

            return;
        }

        steer.Follow(FollowSpots.Spot(owner, heading.Angle, state.Spot), owner, ownerFacing, dt, heading.Speed);
    }
}

/// <summary> A pair's companion as the window lists it. </summary>
internal readonly record struct MirrorRow(string Key, string Owner, string OwnerName, string Original, MirrorStatus Status, string Why, bool Modded = false);

/// <summary>
/// Which of the pairs' companions are shown on the user's screen, and under which names. Pure: it is told who is in
/// sight and what their plugins say, and decides. Only pairs in sight, only while their plugin said so lately (a
/// companion box whose stamp is old belongs to a plugin that stopped without a word), never one the user hid, never
/// more than the user allows at once (the nearest owners first), and none at all while the user has pairs'
/// companions switched off. A name that is taken here (the user's own, one of their companions', anybody's in
/// sight, another shown companion's) is swapped for one made with the owner's name; one shown keeps the name it got.
/// </summary>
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

    /// <param name="show"> The user's switch for seeing their pairs' companions. </param>
    /// <param name="most"> How many at once. </param>
    /// <param name="hidden"> The ones the user hid, by key. </param>
    /// <param name="taken"> Whether a name is taken here, by anything but a pair's companion. </param>
    /// <param name="named"> The names the ones shown so far go by, by key, to keep them. </param>
    public static MirrorPlan Decide(IReadOnlyList<OwnerInSight> owners, bool show, int most, IReadOnlySet<string> hidden, Func<string, bool> taken,
        IReadOnlyDictionary<string, string> named, long nowUnixMs, Func<string?, string>? scene = null)
    {
        var plan = new MirrorPlan();
        most = Math.Clamp(most, 1, MostAllowed);
        scene ??= MirrorSetup.From;

        // The nearest owners first: they get the room there is.
        var sorted = new List<OwnerInSight>(owners);
        sorted.Sort(static (a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : string.CompareOrdinal(a.Identity, b.Identity));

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

        // Names in use by the ones that keep the name they had, and by those given one now.
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, _, key) in candidates)
        {
            if (show && !hidden.Contains(key) && named.TryGetValue(key, out var had))
                used.Add(had);
        }

        var shown = 0;
        foreach (var (owner, companion, key) in candidates)
        {
            var modded = companion.CopyOfOwner && owner.Synced;
            if (!show)
            {
                plan.Rows.Add(new MirrorRow(key, owner.Identity, owner.Name, companion.Name, MirrorStatus.NotShown, "showing your pairs' companions is switched off"));
                continue;
            }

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

            // The name it had, as long as nothing else here took it meanwhile; otherwise the first free one.
            var name = named.TryGetValue(key, out var kept) && !taken(kept) ? kept : string.Empty;
            if (name.Length == 0)
            {
                name = MirrorNames.Pick(companion.Name, owner.Name, candidate => taken(candidate) || used.Contains(candidate));
                if (name.Length == 0)
                {
                    plan.Rows.Add(new MirrorRow(key, owner.Identity, owner.Name, companion.Name, MirrorStatus.NotShown, "every name it could have is taken here"));
                    continue;
                }

                used.Add(name);
            }

            shown++;
            plan.Wishes.Add(new MirrorWish(key, owner.Identity, owner.Name, companion.Name, name, owner.ObjectIndex, owner.GameObjectId, companion, modded, scene(owner.Setup)));
            plan.Rows.Add(new MirrorRow(key, owner.Identity, owner.Name, companion.Name, MirrorStatus.Shown, string.Empty, modded));
        }

        return plan;
    }
}
