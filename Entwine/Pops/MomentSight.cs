using System;
using Entwine.Deform;
using Entwine.Sound;

namespace Entwine.Pops;

/// <summary> Sees which moments are there for the user's own body, by what the round, its sounds and the cum go by as well. With the deformer's gate held. </summary>
internal sealed class MomentSight
{
    /// <summary> What the engine worked out longer ago than this says nothing of now, in milliseconds. </summary>
    private const long StaleAfterMs = 250;

    /// <summary> Each place twice: first in the user's own body, then the user in somebody else's. </summary>
    private const int Count = Moments.PlacesCount * 2;

    private readonly StrokeBeat[] beats = Array.ConvertAll(new int[Count], static _ => new StrokeBeat());
    private readonly StrokesByPlace strokes = new();
    private readonly PlacesLast places = new();

    /// <summary> Something was in since the round began; and a floating friend was, as it goes to the climax. </summary>
    private bool wasIn, friendWasIn;

    /// <summary> What the engine says of the places in this frame. </summary>
    private readonly ref struct InFrame(Span<float> deep, Span<bool> isIn, Span<bool> goesTo)
    {
        /// <summary> How deep it is, by the pose where that is known: before the bodies answer to it. Below 0 where nothing goes to. </summary>
        public readonly Span<float> Deep = deep;

        /// <summary> Something counts as in there; and somebody's plug goes there, in or not. </summary>
        public readonly Span<bool> IsIn = isIn, GoesTo = goesTo;
    }

    public void Clear()
    {
        (wasIn, friendWasIn) = (false, false);
        strokes.Clear();
        places.Clear();
        Array.ForEach(beats, static beat => beat.Reset());
    }

    /// <summary> Once a frame, with the moments that are on already. </summary>
    public Moment See(Plugin plugin, Member own, Moment on, float dt)
    {
        if (own.NoAdult || own.KeptOut != KeptOut.No || Environment.TickCount64 - plugin.Deformer.LastStepAt > StaleAfterMs)
            return Moment.None;

        var now = new InFrame(stackalloc float[Count], stackalloc bool[Count], stackalloc bool[Count]);
        now.Deep.Fill(-1f);

        // An animation that stands still with nothing begun: what is in there is not felt yet.
        var friend = false;
        if (own.Waits || EndedByHand(plugin, own))
        {
            strokes.Clear();
        }
        else
        {
            foreach (var socket in own.Sockets)
                friend |= Look(socket, now, 0) && socket.Enter.Plug is { Friend: true };
            foreach (var plug in own.Plugs)
            {
                if (LinkEngine.EnteredBy(plug) is { } socket)
                    Look(socket, now, Moments.PlacesCount);
            }
        }

        var seen = places.Step(now.IsIn, now.GoesTo, on, dt);
        seen |= OfRound(plugin, seen, friend);

        // A loop goes on slowly while it comes and while they rest: that is no thrusting.
        var rests = (seen & (Moment.Climax | Moment.Resting)) != 0;
        Span<bool> lands = stackalloc bool[Count], left = stackalloc bool[Count];
        for (var i = 0; i < Count; i++)
        {
            // Followed also where a stroke goes out all the way; but only what is in by its deepest point is one.
            left[i] = now.Deep[i] < 0f;
            if (left[i])
                beats[i].Reset(dt);
            else
                lands[i] = beats[i].Step(now.Deep[i], dt) > 0f && now.IsIn[i] && !rests;
        }

        if (strokes.Step(lands, left, dt))
            seen |= Moment.Thrusting;
        if (plugin.Cum is { } cum && (cum.OwnNow(0).Loads > 0f || cum.OwnNow(1).Loads > 0f))
            seen |= Moment.Full;
        return seen;
    }

    /// <summary> The round was ended by one of the two, and with an emote the bodies are still in each other: nothing is there until they were apart, as no round begins before that.
    /// The cross ends an animation too, so one that plays now is another one. </summary>
    private static bool EndedByHand(Plugin plugin, Member own)
        => plugin.Configuration.IntimateMode && !own.Animated && plugin.Intimate is { State: { Active: false, Watch.Left: true } };

    /// <summary> Writes down what goes to this socket, where it is one of the places; true when it counts as in. Never a tongue. </summary>
    private static bool Look(SocketState socket, InFrame now, int from)
    {
        var place = LinkEngine.TemplateOf(socket) switch { PartTemplates.Vagina => 0, PartTemplates.Anus => 1, PartTemplates.Mouth => 2, _ => -1 };
        if (place < 0 || socket.Enter is not { Plug: { } plug, Light: false } e)
            return false;

        var (i, isIn) = (from + place, LinkEngine.HasIn(socket));
        now.Deep[i] = MathF.Max(now.Deep[i], MathF.Max(e.PoseSeen ? e.PoseDepth : e.Depth, 0f));
        now.IsIn[i] |= isIn;
        now.GoesTo[i] |= !plug.Friend;
        return isIn;
    }

    /// <summary> What only a round has: how far it is to the climax and after, and being pulled out. </summary>
    private Moment OfRound(Plugin plugin, Moment seen, bool friend)
    {
        if (plugin.Intimate is not { State.Active: true } round)
        {
            (wasIn, friendWasIn) = (false, false);
            return Moment.None;
        }

        var (state, now) = (round.State, round.Clock());
        var times = state.Times(now);
        var stage = times.Phase switch
        {
            IntimatePhase.Climax => Moment.Climax,
            IntimatePhase.After => Moment.Resting,
            _ => times.Phase == IntimatePhase.Build || times.Leading || round.Plan.Rising || round.PartnerRisingLeft > 0f ? Moment.Close : Moment.None,
        };

        // A floating friend pulls out by itself for the climax, where the menu says so, and is back at the opening after. One that was sent away before is not pulled out.
        wasIn |= (seen & Moments.Places) != 0;
        friendWasIn = friend || (friendWasIn && stage is Moment.Close or Moment.Climax);
        var friendOut = friendWasIn && !friend && stage == Moment.Climax && plugin.Orbiters is { AnyPullsOut: true };
        return friendOut || (wasIn && state.KeepsOut(now)) ? stage | Moment.PulledOut : stage;
    }
}
