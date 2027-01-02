using System;
using System.Numerics;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Companions;

/// <summary> The user's floating friends, three at the most: each its own model and place, and never two at one opening. What the menu says of depth and finish goes for all of them.
/// On this screen alone, as each of them is. </summary>
internal sealed class OrbiterGroup : IDisposable
{
    public const int Most = FriendState.Count;

    private readonly Plugin plugin;
    private readonly OrbiterService[] all = new OrbiterService[Most];

    /// <summary> When each was last sent somewhere, by count: with none free, the menu moves the one that went longest ago. </summary>
    private readonly int[] sentAt = new int[Most];
    private int sent;

    /// <summary> For the offline preview, which has no bodies: the openings somebody else has. </summary>
    internal bool[]? PretendTaken { get; set; }

    public OrbiterGroup(Plugin plugin, StandInTurns turns)
    {
        this.plugin = plugin;
        for (var i = 0; i < Most; i++)
            all[i] = new OrbiterService(plugin, turns, this, i);
    }

    public OrbiterService this[int which] => all[which];

    public OrbiterConfig ConfigOf(int which) => plugin.Configuration.OrbiterAt(which);

    /// <summary> Depth, finish and aim are the first one's, for all of them. </summary>
    public OrbiterConfig Shared => ConfigOf(0);

    public static bool IsOpening(OrbiterPlace place) => place is OrbiterPlace.Vagina or OrbiterPlace.Anus or OrbiterPlace.Mouth;

    public bool AnyOut => Array.Exists(all, one => one.View().Out);

    /// <summary> How many that are out have a model that goes in. </summary>
    public int GoingIn
    {
        get
        {
            var count = 0;
            foreach (var one in all)
                count += one.View().Out && one.GoesIn ? 1 : 0;
            return count;
        }
    }

    public bool AnyGoesIn => GoingIn > 0;

    /// <summary> One that is out and goes in has a model that cums. </summary>
    public bool AnyCums => Array.Exists(all, one => one.View().Out && one.GoesIn && one.Cums);

    /// <summary> One whose model cums is still sent to an opening that nobody else has: where the finish says so, it pulls out of there by itself. </summary>
    public bool AnyPullsOut => Shared.PullOut && Array.Exists(all, one => one.View().Out && one.GoesIn && one.Cums && PlaceOf(one.Which) is var place && IsOpening(place) && !IsTaken(place));

    /// <summary> Which of those that are out goes to this opening; -1 for none. "but" is left out. </summary>
    public int HolderOf(OrbiterPlace place, int but = -1)
    {
        for (var i = 0; i < Most; i++)
        {
            if (i != but && ConfigOf(i).Into == place && all[i].View().Out && all[i].GoesIn)
                return i;
        }

        return -1;
    }

    /// <summary> Where this one is to be now: in a round the opening the menu sent it to, unless one before it has that; else where its card has it. </summary>
    public OrbiterPlace PlaceOf(int which)
    {
        var (goes, into) = (ConfigOf(which).Goes, ConfigOf(which).Into);
        return IsOpening(into) && all[which].InRound && all[which].GoesIn && !(HolderOf(into, which) is >= 0 and var holder && holder < which) ? into : goes;
    }

    /// <summary> Another of them is still at this opening, or on its way there or back. </summary>
    public bool OtherAt(int which, FriendSocket socket)
    {
        foreach (var one in all)
        {
            if (one.Which != which && one.IsAt(socket))
                return true;
        }

        return false;
    }

    /// <summary> Another of them has this hand. </summary>
    public bool OtherHas(int which, HandState hand)
    {
        foreach (var one in all)
        {
            if (one.Which != which && ReferenceEquals(one.InHand, hand))
                return true;
        }

        return false;
    }

    /// <summary> Somebody else is in this opening of the user's, or about to be: a person, fingers or a kiss. </summary>
    public bool IsTaken(OrbiterPlace place)
    {
        if (!IsOpening(place))
            return false;
        if (PretendTaken is { } pretend)
            return pretend[place - OrbiterPlace.Vagina];

        return Me() is { } me && LinkEngine.FriendSocketOf(me, OrbiterService.SocketOf(place)) is { Taken: true };
    }

    private Member? Me() => plugin.Deformer.LocalName.Length > 0 ? plugin.Deformer.Find(plugin.Deformer.LocalName)?.Runtime : null;

    /// <summary> Why this one cannot be sent there now, in one plain sentence; empty when it can. </summary>
    public string WhyNot(int which, OrbiterPlace place)
    {
        if (place == OrbiterPlace.Hand)
        {
            var hands = 0;
            for (var i = 0; i < Most; i++)
                hands += i != which && all[i].View().Out && ConfigOf(i).Goes == OrbiterPlace.Hand ? 1 : 0;
            return hands >= 2 ? "Both your hands have a floating friend." : string.Empty;
        }

        return !IsOpening(place) ? string.Empty
            : HolderOf(place, which) is >= 0 and var holder ? $"Floating friend {holder + 1} has it."
            : IsTaken(place) ? "Somebody is there right now." : string.Empty;
    }

    /// <summary> A place where the user has none yet; -1 with all of them there. </summary>
    public int Free
    {
        get
        {
            for (var i = 0; i < Most; i++)
            {
                if (ConfigOf(i).Unused)
                    return i;
            }

            return -1;
        }
    }

    /// <summary> One more for the user, a heart as the first one comes; which one it is, -1 for no room. </summary>
    public int Add()
    {
        var which = Free;
        if (which < 0)
            return -1;

        Set(which, new OrbiterConfig { PullOut = Shared.PullOut, Depth = Shared.Depth, Aim = Shared.Aim });
        FileLog.Write($"floating friends: one more, as {which + 1}");
        return which;
    }

    /// <summary> Sends all of them away. </summary>
    public void Dismiss()
    {
        foreach (var one in all)
        {
            if (one.View().Out)
                one.Dismiss();
        }
    }

    /// <summary> This one goes for good: it is sent away, and nothing of what was set for it stays. </summary>
    public void Remove(int which)
    {
        all[which].Dismiss();
        Set(which, new OrbiterConfig { Unused = true, PullOut = Shared.PullOut, Depth = Shared.Depth, Aim = Shared.Aim });
        FileLog.Write($"floating friends: {which + 1} deleted");
    }

    private void Set(int which, OrbiterConfig to)
    {
        ConfigOf(which);
        if (which == 0)
            plugin.Configuration.Orbiter = to;
        else
            plugin.Configuration.MoreOrbiters![which - 1] = to;
        plugin.Configuration.Save();
    }

    /// <summary> What it is called in the list: its model, with its number where another of the user's has the same. </summary>
    public string NameOf(int which)
    {
        var name = all[which].ModelName;
        for (var i = 0; i < Most; i++)
        {
            if (i != which && !ConfigOf(i).Unused && all[i].ModelName == name)
                return $"{name} {which + 1}";
        }

        return name;
    }

    /// <summary> Sends this one there, and keeps it: an opening for the rounds, as the menu does, or where it is as a rule, as its card does; then it is in no opening any more. </summary>
    public void Send(int which, OrbiterPlace place)
    {
        ConfigOf(which).Into = IsOpening(place) ? place : OrbiterPlace.Round;
        if (!IsOpening(place))
            ConfigOf(which).Goes = place;
        sentAt[which] = ++sent;
        plugin.Configuration.Save();
    }

    /// <summary> An opening was pressed in the menu: the one that has it floats round the user again; else one that is free goes there, or with none free the one that was sent
    /// longest ago. Says which it was, and whether it goes in; -1 for nothing to send. </summary>
    public (int Which, bool In) Toggle(OrbiterPlace place)
    {
        if (HolderOf(place) is >= 0 and var holder)
        {
            Send(holder, ConfigOf(holder).Goes);
            return (holder, false);
        }

        if (IsTaken(place))
            return (-1, false);

        var best = -1;
        for (var i = 0; i < Most; i++)
        {
            if (all[i].View().Out && all[i].GoesIn && (best < 0 || Before(i, best)))
                best = i;
        }

        if (best >= 0)
            Send(best, place);
        return (best, best >= 0);

        // One on its round, then one in a hand, then one in another opening.
        bool Before(int a, int b)
        {
            var (one, two) = (Busy(a), Busy(b));
            return one != two ? one < two : one == 2 && sentAt[a] < sentAt[b];
        }

        int Busy(int which) => PlaceOf(which) switch { OrbiterPlace.Round => 0, OrbiterPlace.Hand => 1, _ => 2 };
    }

    /// <summary> How far the others on their round push this one along it, so they spread out: -1 to 1. </summary>
    public float PushOf(int which)
    {
        if (all[which].RoundAt is not { } mine)
            return 0f;

        var on = 0;
        foreach (var one in all)
            on += one.RoundAt != null ? 1 : 0;
        if (on < 2)
            return 0f;

        var push = 0f;
        foreach (var one in all)
        {
            if (one.Which != which && one.RoundAt is { } theirs)
                push += Orbit.Pushed(mine, theirs, 0.95f * MathF.Tau / on, which > one.Which);
        }

        return Math.Clamp(push, -1f, 1f);
    }

    public void Tick()
    {
        foreach (var one in all)
            one.Tick();
    }

    public void Frame()
    {
        foreach (var one in all)
            one.Frame();
    }

    public void Dispose()
    {
        foreach (var one in all)
            one.Dispose();
    }
}
