using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary> Somebody who is to play a part. </summary>
/// <param name="Motion"> What they do. </param>
/// <param name="MadeOn"> The bones of the body it was made on, or null when those are not known: then it is laid by the height of the hips alone. </param>
/// <param name="Wearer"> Their own bones. </param>
/// <param name="Size"> How large they are drawn: the scale of their root. </param>
/// <param name="Everyday"> The animation is an everyday one. </param>
internal readonly record struct AnimRole(BoneMotion Motion, ClipBody? MadeOn, ClipBody Wearer, float Size = 1f, bool Everyday = false)
{
    /// <summary> The way into it, made on this body; null for none. </summary>
    public (BoneMotion Motion, ClipBody MadeOn)? Lead { get; init; }
}

/// <summary>
/// A movement made to measure for one body among those it plays with. Each bone turns as far from its rest as it does in the movement: at rest a woman's hips and feet are turned a few
/// degrees otherwise than a man's (<see cref="Bone"/>). Where the body is as a whole is set right for its build: what stands on the floor or lies on something in the movement does so here
/// (<see cref="lifts"/>), and two who touch stay together (<see cref="Aside"/>), which bodies of unlike height would not by themselves.
/// Worked out once, on a worker: it goes through the whole movement. Never changes after that.
/// </summary>
internal sealed class FittedMotion
{
    public BoneMotion Motion { get; }

    /// <summary> It is an everyday one: nothing for adults begins by itself while it plays (<see cref="Member.Everyday"/>). </summary>
    public bool Everyday { get; }

    /// <summary> How many times as large as the body it was made on this one is, by the height of the hips. </summary>
    public float Grown { get; }

    /// <summary> By the movement it stands on its own feet, for most of the time: it does not sit, kneel or lie, and nobody carries it. </summary>
    public bool OnFeet { get; }

    /// <summary> How far the body stands off its spot for the others, in its own space: the same all the time, so that it adds no movement. </summary>
    public Vector3 Aside { get; private set; }

    /// <summary> True when this one faces the one who stays from a spot of its own, and how far off that is. </summary>
    private readonly bool facing;
    private readonly float far;

    /// <summary> The way into this movement, played once before it, at the same place as this; null for none. </summary>
    public FittedMotion? Lead { get; private set; }

    /// <summary> How far in front of the one who stays this one's own spot is, in its own space; 0 for on the same one. </summary>
    public float Far => facing ? far : 0f;

    /// <summary> How much higher the hips have to be over the time it takes, for the feet to be where the movement has them; empty for a body like the one it was made on. </summary>
    private readonly float[] lifts = [];

    /// <summary> The most the hips are higher or lower for that, in metres. </summary>
    public float Highest
    {
        get
        {
            var most = 0f;
            foreach (var lift in lifts)
                most = MathF.Abs(lift) > MathF.Abs(most) ? lift : most;
            return most;
        }
    }

    /// <summary> For each bone of the movement what is turned before and after the turn it has there, for a body that is turned otherwise at rest; null for one that is not. </summary>
    private readonly (Quaternion Before, Quaternion After)[]? ways;

    /// <summary> Where a bone is against the one it hangs on, and how it is turned, on this body. </summary>
    /// <param name="k"> Which bone, in the order of the movement. </param>
    /// <param name="bone"> How the movement has it now. </param>
    /// <param name="rest"> Where it is at rest on this body, and <paramref name="restTurn"/> how it is turned then. </param>
    public (Vector3 At, Quaternion Turn) Bone(int k, in BoneTurn bone, Vector3 rest, Quaternion restTurn)
    {
        if (ways == null)
            return (rest + bone.Move * Grown, bone.Unturned ? restTurn : bone.Turn);

        ref readonly var way = ref ways[k];
        return (rest + Vector3.Transform(bone.Move, way.Before) * Grown, bone.Unturned ? restTurn : Quaternion.Normalize(way.Before * bone.Turn * way.After));
    }

    private static (Quaternion, Quaternion)[]? Ways(BoneMotion motion, ClipBody made, ClipBody wearer)
    {
        var ways = new (Quaternion, Quaternion)[motion.Count];
        var any = false;
        for (var k = 0; k < ways.Length; k++)
        {
            var (theirs, own) = (made.IndexOf(motion.Bone(k)), wearer.IndexOf(motion.Bone(k)));
            ways[k] = (Quaternion.Identity, Quaternion.Identity);
            if (theirs < 0 || own < 0)
                continue;

            var (above, after) = (Between(made.Parents[theirs], wearer.Parents[own]), Between(theirs, own));
            ways[k] = (Quaternion.Conjugate(above), after);
            any |= MathF.Abs(above.W) < 0.999999f || MathF.Abs(after.W) < 0.999999f;
        }

        return any ? ways : null;

        Quaternion Between(int theirs, int own) => theirs < 0 || own < 0 ? Quaternion.Identity : Quaternion.Normalize(Quaternion.Conjugate(Whole(made, theirs)) * Whole(wearer, own));
        static Quaternion Whole(ClipBody body, int bone)
        {
            var turn = Quaternion.Identity;
            for (var b = bone; b >= 0; b = body.Parents[b])
                turn = Quaternion.Normalize(Quaternion.Normalize(body.Rest[b].Rotation) * turn);
            return turn;
        }
    }

    private FittedMotion(in AnimRole role, float? opposite)
    {
        (Motion, Everyday) = (role.Motion, role.Everyday);
        var own = Figure.HipsAtRest(role.Wearer);
        Grown = Motion.Height > 0.2f && own > 0.2f ? Math.Clamp(own / Motion.Height, 0.4f, 2.5f) : 1f;
        (facing, far) = (opposite != null, (opposite ?? 0f) * Grown);
        OnFeet = Stands(role);
        if (role.MadeOn is not { } made || made.Print == role.Wearer.Print)
            return;

        ways = Ways(Motion, made, role.Wearer);
        lifts = Lifts(role, made);
    }

    private static bool Stands(in AnimRole role)
    {
        var (body, stands) = (new Figure(role.Motion, role.MadeOn ?? role.Wearer), 0);
        for (var s = 0; s < Moments; s++)
        {
            body.At(role.Motion.Duration * s / Moments);
            stands += body.OnFeet ? 1 : 0;
        }

        return stands * 2 > Moments;
    }

    /// <summary> Where the hips go at a moment of the movement (in its own seconds) that has them at a place: the bone everything hangs on, in the space of the body. </summary>
    /// <param name="apart"> How far the user set this one off by hand from where the movement has it (<see cref="AnimApart"/>), in metres and against the one who stays: all of the body as one piece, turned on
    /// its own spot. </param>
    /// <param name="size"> How large the body is drawn, so that a centimetre is one. </param>
    public (Vector3 At, Quaternion Turn) Put(float time, Vector3 at, Quaternion turn, in LineUpOffset apart = default, float size = 1f)
    {
        at.Y += Lift(time);
        if (facing)
            (at, turn) = (new Vector3(-at.X, at.Y, far - at.Z), Quaternion.Normalize(HalfRound * turn));
        at += Aside;
        if (apart == LineUpOffset.Zero || !(size > 0f))
            return (at, turn);

        var spot = new Vector3(0f, 0f, Far);
        return (spot + Vector3.Transform(at - spot, apart.Turning) + apart.Local / size, Quaternion.Normalize(apart.Turning * turn));
    }

    private static readonly Quaternion HalfRound = new(0f, 1f, 0f, 0f);

    private float Lift(float time)
    {
        if (lifts.Length == 0)
            return 0f;
        if (Motion.Duration <= 0f || !float.IsFinite(time))
            return lifts[0];

        var part = time / Motion.Duration;
        part = (Motion.Loops ? part - MathF.Floor(part) : Math.Clamp(part, 0f, 1f)) * (lifts.Length - 1);
        var first = Math.Min((int)part, lifts.Length - 2);
        return lifts[first] + (lifts[first + 1] - lifts[first]) * (part - first);
    }

    // ---- making them ----

    /// <summary> Everybody of one animation, made to measure for each other. <paramref name="opposite"/>: how far in front of each other the two stand, when they are made for spots of
    /// their own (<see cref="PairView.Opposite"/>). <paramref name="still"/> is who stays where the movement has them while the others come to them: the user. Null for a body that has no part
    /// in animations at all (<see cref="Bodies.TakesNoPart"/>), and then there is none for anybody. Goes through whole movements: for a worker. </summary>
    public static FittedMotion[]? For(IReadOnlyList<AnimRole> roles, float? opposite = null, int still = 0)
    {
        var made = new FittedMotion[roles.Count];
        still = Math.Clamp(still, 0, Math.Max(made.Length - 1, 0));
        for (var i = 0; i < made.Length; i++)
        {
            if (Bodies.TakesNoPart(roles[i].Wearer.Model))
                return null;
            // Whichever of the two the user is, it is the other one who is turned round: seen from either it is the same.
            made[i] = new FittedMotion(roles[i], i != still ? opposite : null);
        }

        // One after another comes to whom they touch most of those who have their place already.
        var placed = new List<int> { still };
        while (placed.Count < made.Length)
        {
            var (most, next, to) = (0f, -1, 0);
            var (raised, stands) = (0f, Vector3.Zero);
            for (var i = 0; i < made.Length; i++)
            {
                foreach (var one in placed.Contains(i) ? [] : placed)
                {
                    if (Meeting(roles[one], made[one], roles[i], made[i]) is not var (much, up, aside) || much <= most)
                        continue;
                    (most, next, to, raised, stands) = (much, i, one, up, aside);
                }
            }

            if (next < 0)
                break;
            made[next].Aside = stands;
            made[to].Aside += new Vector3(0f, raised, 0f);
            placed.Add(next);
        }

        // The way in ends where the movement begins, so it is as far aside.
        for (var i = 0; i < made.Length; i++)
        {
            if (roles[i].Lead is { } lead)
            {
                var into = new FittedMotion(roles[i] with { Motion = lead.Motion, MadeOn = lead.MadeOn, Lead = null }, i != still ? opposite : null) { Aside = made[i].Aside };
                if (Flows(into, made[i], roles[i].Wearer))
                    made[i].Lead = into;
            }
        }

        return made;
    }

    /// <summary> No joint may be further than this, in metres, from where the movement has it as the way in ends. </summary>
    private const float FlowsWithin = 0.15f;

    /// <summary> A way in ends where the movement it leads to begins. Half of those in people's mods do not: they are the game's own, or another animation's, that came along, and the body would
    /// leap from one to the other. </summary>
    private static bool Flows(FittedMotion lead, FittedMotion main, ClipBody wearer)
    {
        var (ends, begins) = (new Figure(lead.Motion, wearer, lead), new Figure(main.Motion, wearer, main));
        ends.At(lead.Motion.Duration * 0.9999f);
        begins.At(0f);
        for (var i = 0; i < Figure.Points; i++)
        {
            if (ends.Has(i) && begins.Has(i) && !(Vector3.Distance(ends.Place(i), begins.Place(i)) <= FlowsWithin))
                return false;
        }

        return true;
    }

    /// <summary> Moments a second, and at the most, that are looked at: a dance that goes on for a whole song has as many for each of its steps as a short one, or the feet leave the floor between them. </summary>
    private const float PerSecond = 15f;
    private const int MostMoments = (int)(BoneMotion.LongestHere * PerSecond);

    /// <summary> How much higher the hips of the wearer have to be at each moment, so that what bears the body is as high as it is on the body the movement was made on. What bears it is
    /// whatever is lowest: feet, or the back, or knees and hands. </summary>
    private float[] Lifts(in AnimRole role, ClipBody made)
    {
        var (motion, grown) = (role.Motion, Grown);
        var count = motion.Duration > 0f ? Math.Clamp((int)MathF.Ceiling(motion.Duration * PerSecond), 1, MostMoments) + 1 : 2;
        var lifts = new float[count];
        var (theirs, own) = (new Figure(motion, made), new Figure(motion, role.Wearer, this));
        var most = 0f;
        for (var s = 0; s < count; s++)
        {
            // Not quite the end, where a loop is at its beginning again.
            var time = motion.Duration * MathF.Min((float)s / (count - 1), 0.9999f);
            theirs.At(time);
            own.At(time);
            var (low, ownLow) = (float.MaxValue, float.MaxValue);
            for (var i = 0; i < Figure.Points; i++)
                (low, ownLow) = (MathF.Min(low, theirs.Under(i)), MathF.Min(ownLow, own.Under(i)));
            var (sum, all) = (0f, 0f);
            for (var i = 0; i < Figure.Points; i++)
            {
                if (!theirs.Has(i) || !own.Has(i))
                    continue;
                var share = MathF.Exp((low - theirs.Under(i)) / Bears);
                sum += share * (theirs.Under(i) * grown - own.Under(i));
                all += share;
            }

            lifts[s] = all > 0f ? sum / all : 0f;
            // On the floor nothing goes into it, though the rest of the body be a little higher for it. In the air an arm may hang lower.
            if (low < OnFloor)
                lifts[s] = MathF.Max(lifts[s], low * grown - ownLow - Sinks);
            // Nor is anybody lowered into it, however deep the movement goes: the skin is lower than the bones tell, that of a foot most of all.
            lifts[s] = MathF.Max(lifts[s], MathF.Min(-ownLow, 0f));
            most = MathF.Max(most, MathF.Abs(lifts[s]));
        }

        return most < 0.0005f ? [] : lifts;
    }

    /// <summary> How much higher than the lowest something may be and still bear the body, in metres. </summary>
    private const float Bears = 0.025f;

    /// <summary> How low the lowest is of a body that is on the floor, and how far it may be in it on another body before that one is raised, in metres. </summary>
    private const float OnFloor = 0.04f, Sinks = 0.008f;

    /// <summary> How near two have to be to count as touching, and how high above the floor somebody is who is borne by nothing on it. </summary>
    private const float Touches = 0.05f, Floats = 0.12f;

    /// <summary> Moments of the longest part that are looked at to see how two meet. </summary>
    private const int Moments = 32;

    /// <summary> How much lower than the other's a trunk has to be to be under it and bear it, in metres. </summary>
    private const float Under = 0.1f;

    /// <summary> How far the second has to stand aside for the places where the two touch to be together as they are in the movement; null when they never touch. And how much they touch.
    /// Up and down goes only who does not stand on the floor by itself, for the floor is as true as the other one: that can be the first, who sits on the lap of somebody large. How deep the two
    /// are in each other has no say in it: whoever was moved for that lost more of what touches than they won (tried on the saved bodies). </summary>
    private static (float Much, float Up, Vector3 Aside)? Meeting(in AnimRole one, FittedMotion first, in AnimRole two, FittedMotion second)
    {
        if (one.MadeOn is not { } madeOne || two.MadeOn is not { } madeTwo)
            return null;

        var (a, b) = (new Figure(one.Motion, madeOne), new Figure(two.Motion, madeTwo));
        var (ownA, ownB) = (new Figure(one.Motion, one.Wearer, first), new Figure(two.Motion, two.Wearer, second));
        var between = 0.5f * (first.Grown * one.Size + second.Grown * two.Size);
        var seconds = MathF.Max(one.Motion.Duration, two.Motion.Duration);
        var (sum, all) = (Vector3.Zero, 0f);
        var (highA, highB) = (0f, 0f);
        var (leastA, leastB, trunkA, trunkB) = (float.MaxValue, float.MaxValue, float.MaxValue, float.MaxValue);
        for (var s = 0; s < Moments; s++)
        {
            var time = seconds * s / Moments;
            var (timeA, timeB) = (AnimPlay.TimeOf(one.Motion, seconds, time), AnimPlay.TimeOf(two.Motion, seconds, time));
            a.At(timeA);
            b.At(timeB, second.facing ? second.far / second.Grown : null);
            ownA.At(timeA, null, true);
            ownB.At(timeB, null, true);
            var (lowA, lowB) = (float.MaxValue, float.MaxValue);
            for (var i = 0; i < Figure.Points; i++)
            {
                (lowA, lowB) = (MathF.Min(lowA, a.Under(i)), MathF.Min(lowB, b.Under(i)));
                (leastA, leastB) = (MathF.Min(leastA, ownA.Under(i) * one.Size), MathF.Min(leastB, ownB.Under(i) * two.Size));
                if (i >= Figure.FirstOfTrunk && i <= Figure.LastOfTrunk)
                    (trunkA, trunkB) = (MathF.Min(trunkA, a.Under(i)), MathF.Min(trunkB, b.Under(i)));
            }

            (highA, highB) = (highA + lowA / Moments, highB + lowB / Moments);
            for (var i = 0; i < Figure.Points; i++)
            {
                for (var j = 0; j < Figure.Points; j++)
                {
                    if (!a.Has(i) || !b.Has(j) || !ownA.Has(i) || !ownB.Has(j))
                        continue;
                    var gap = Vector3.Distance(a.Place(i), b.Place(j)) - a.Thick(i) - b.Thick(j);
                    if (gap > 3f * Touches)
                        continue;
                    var share = MathF.Exp(-MathF.Max(gap, 0f) / Touches);
                    sum += share * (ownA.Place(i) * one.Size - ownB.Place(j) * two.Size - (a.Place(i) - b.Place(j)) * between);
                    all += share;
                }
            }
        }

        if (all < 0.5f)
            return null;

        // Two who both sit on a bench sit on the same one, the first one's. Who lies on it under the other bears that one, and stays.
        var aside = sum / all;
        var (borneA, borneB) = (Math.Clamp(highA / Floats - 0.4f, 0f, 1f), Math.Clamp(highB / Floats - 0.4f, 0f, 1f));
        if (trunkB < trunkA - Under)
            borneB *= 1f - borneA;
        // Nobody is lowered into the floor for it.
        var up = MathF.Max(-aside.Y * (1f - borneB) * borneA, MathF.Min(-leastA, 0f));
        aside.Y = MathF.Max(aside.Y * borneB, MathF.Min(-leastB, 0f));
        return (all, up / one.Size, aside / two.Size);
    }
}
