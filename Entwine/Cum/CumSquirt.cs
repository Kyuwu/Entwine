using System;
using System.Numerics;

namespace Entwine.Cum;

/// <summary> Squirt: a thin stream out of a vagina that breaks up into spray, weak spurts before it and drips after.
/// All of it is drops: they wet the skin, run down it fast and pool on the floor. </summary>
internal sealed partial class CumSim
{
    /// <summary> How much of a squirt's way is out of the opening, and how much toward the body's front. </summary>
    public const float SquirtOut = 0.55f, SquirtFront = 0.85f;

    /// <summary> How far a squirt sprays unless its owner set another, 0 to 1. </summary>
    public const float UsualFar = 0.5f;

    /// <summary> The stream lets out a drop this often, in seconds: close enough that they overlap in the air. </summary>
    public const float StreamStep = 1f / 60f;

    /// <summary> A squirt's drops may land on the body they came out of once this far from it, in metres: past its own lips, not past its thighs. </summary>
    public const float SquirtClear = 0.03f;

    /// <summary> A drop of the stream is drawn this much longer for each m/s, up to <see cref="JetMost"/> times, and this wide across. </summary>
    public const float JetBySpeed = 3.2f, JetMost = 9f, JetAcross = 0.62f;

    /// <summary> Squirt runs down skin this much faster than cum, and for this much longer. </summary>
    public const float WaterRuns = 2.4f, WaterRunsFor = 1.6f;

    /// <summary> Running squirt leaves its trail this far apart, as a share of a trail's length: end to end, not three deep as cum's, or the streak turns white. </summary>
    public const float WaterTrailEvery = 0.9f;

    /// <summary> A drop of squirt spreads this much wider on the floor than one of cum. </summary>
    public const float WaterSpreads = 3.2f;

    /// <summary> Squirt landing this near a puddle joins it: further than cum, so a stream leaves a few puddles and not a row of spots. </summary>
    public const float WaterPoolReach = 0.13f;

    /// <summary> After a squirt its opening drips for this long, in seconds, the first drip this long after the last pulse. </summary>
    public const float WetFor = 7f, WetAfter = 0.7f;

    private struct Squirter
    {
        public ulong Key;
        public CumLook Look;
        public float Far;
        public bool Stranger;

        /// <summary> When its look was last set, by the simulation's clock: with every place taken, whoever was set longest ago makes room. </summary>
        public double SetAt;

        /// <summary> Wet from a squirt: it drips until then, next at <see cref="Next"/>. </summary>
        public double Until, Next;
        public CumRandom Random;

        /// <summary> Drops of its last pulse wait to come out until then, from this far off the opening's middle. </summary>
        public double LetsUntil;
        public Vector3 Offset;
    }

    private readonly Squirter[] squirters = new Squirter[MostShooters];
    private int squirterCount;

    private int SquirterIndex(ulong key)
    {
        for (var k = 0; k < squirterCount; k++)
        {
            if (squirters[k].Key == key)
                return k;
        }

        var at = 0;
        if (squirterCount < squirters.Length)
        {
            at = squirterCount++;
        }
        else
        {
            // Full: whoever was set longest ago makes room, as with the looks of shooters.
            for (var k = 1; k < squirters.Length; k++)
            {
                if (squirters[k].SetAt < squirters[at].SetAt)
                    at = k;
            }
        }

        squirters[at] = new Squirter { Key = key, Look = CumLook.UsualSquirt, Far = UsualFar, SetAt = Now };
        return at;
    }

    /// <summary> Sets how a body's squirt looks and how far it sprays (0 to 1). "stranger" as in <see cref="SetLook"/>. </summary>
    public void SetSquirt(ulong shooter, in CumLook look, float far, bool stranger = false)
    {
        ref var squirter = ref squirters[SquirterIndex(shooter)];
        squirter.SetAt = Now;
        squirter.Look = look;
        squirter.Far = float.IsFinite(far) ? Math.Clamp(far, 0f, 1f) : UsualFar;
        squirter.Stranger = stranger;
    }

    private int SquirtLookFor(int squirter, out CumLook look, out float stays)
    {
        look = squirters[squirter].Look;
        var l = LookIndex(look.Key);
        if (!looks[l].Own && looks[l].Key == look.Key)
            looks[l].Look = look;
        stays = squirters[squirter].Stranger ? MathF.Min(look.Seconds, CumLook.StrangerMost) : look.Seconds;
        return l;
    }

    /// <summary> One pulse out of a vagina: a stream that breaks up into spray, or below <see cref="Weak"/> a spurt that wells out.
    /// The same seed gives the same shapes on both screens. Its opening drips for a while after. </summary>
    public CumShot Squirt(ulong shooter, Vector3 at, Vector3 way, float strength, uint seed)
    {
        if (!float.IsFinite(at.X + at.Y + at.Z))
            return default;

        way = Whole(way, -Vector3.UnitY);
        var s = float.IsFinite(strength) ? Math.Clamp(strength, 0f, 1f) : 0.5f;
        var q = SquirterIndex(shooter);
        var look = SquirtLookFor(q, out var lk, out var stays);
        var much = lk.Much / CumLook.UsualMuch;
        var reach = 0.45f + 1.1f * squirters[q].Far;
        var random = new CumRandom(seed ^ 0x5A17E5u);
        var drops = 0;
        Counts.Squirts++;

        if (s >= Weak)
        {
            // The stream: drops one behind the other on one line. A little apart in speed, so it holds together near the body and breaks up further out.
            var aim = Vector3.Normalize(random.InCone(way, 4f * MathF.PI / 180f));
            var v0 = (1.1f + 2.1f * s) * reach * (0.92f + 0.16f * random.Float());
            var stream = Math.Clamp((int)MathF.Round((5f + 9f * s) * MathF.Sqrt(much)), 4, 18);
            for (var k = 0; k < stream; k++)
            {
                var dir = Vector3.Normalize(random.InCone(aim, 1.5f * MathF.PI / 180f));
                var d = StartDrop(shooter, look, stays, at, dir * v0 * (0.965f + 0.07f * random.Float()), 0.0034f * (0.85f + 0.3f * random.Float()), k * StreamStep, true);
                if (d < 0)
                    continue;

                (blobs[d].ClearAfter, blobs[d].Water, blobs[d].Jet) = (SquirtClear, true, true);
                drops++;
            }

            // The spray round it: finer drops, wider and slower, while the stream lasts and a moment after.
            var spray = Math.Clamp((int)MathF.Round((2f + 6f * s) * much), 2, 14);
            for (var k = 0; k < spray; k++)
            {
                var dir = Vector3.Normalize(random.InCone(aim, 13f * MathF.PI / 180f));
                var d = StartDrop(shooter, look, stays, at, dir * v0 * (0.45f + 0.5f * random.Float()), 0.0022f * (0.7f + 0.6f * random.Float()), random.Float() * (stream * StreamStep + 0.06f), true);
                if (d < 0)
                    continue;

                (blobs[d].ClearAfter, blobs[d].Water) = (SquirtClear, true);
                drops++;
            }
        }
        else
        {
            // A weak spurt: a few slow drops that fall close by.
            var count = 2 + (int)(random.Float() * 3f);
            for (var k = 0; k < count; k++)
            {
                var dir = Vector3.Normalize(random.InCone(way, 16f * MathF.PI / 180f));
                var speed = (0.3f + 0.9f * s) * reach * (0.7f + 0.6f * random.Float());
                var d = StartDrop(shooter, look, stays, at, dir * speed, 0.0026f * (0.8f + 0.4f * random.Float()), k * 0.04f, true);
                if (d < 0)
                    continue;

                (blobs[d].ClearAfter, blobs[d].Water) = (OpeningClear, true);
                drops++;
            }
        }

        ref var squirter = ref squirters[q];
        var b = BodyIndex(shooter);
        squirter.Offset = b >= 0 && world.OpeningOf(b, 0, out var opening) ? at - opening.At : Vector3.Zero;
        squirter.LetsUntil = Now + 0.5;
        squirter.Random = new CumRandom(seed ^ 0xD21Fu);
        squirter.Until = Now + WetFor;
        squirter.Next = Now + WetAfter + (s >= Weak ? 0f : 0.2f);
        return new CumShot(0, drops);
    }

    /// <summary> Once a frame: a squirt's drops waiting to come out follow the opening they come out of, as a shot's follow the tip. </summary>
    private void FollowOpenings()
    {
        for (var q = 0; q < squirterCount; q++)
        {
            ref var squirter = ref squirters[q];
            if (Now > squirter.LetsUntil)
                continue;

            var b = BodyIndex(squirter.Key);
            if (b < 0 || !world.OpeningOf(b, 0, out var opening) || !float.IsFinite(opening.At.X + opening.At.Y + opening.At.Z))
                continue;

            var from = opening.At + squirter.Offset;
            for (var k = 0; k < blobs.Length; k++)
            {
                ref var blob = ref blobs[k];
                if (blob.Stage == BlobStage.Waiting && blob.Water && blob.Shooter == squirter.Key)
                    blob.At = blob.Launch = from;
            }
        }
    }

    /// <summary> Once a frame: what is wet from a squirt drips, by turns a drop that falls and some that runs down the skin below. </summary>
    private void StepSquirts()
    {
        for (var q = 0; q < squirterCount; q++)
        {
            ref var squirter = ref squirters[q];
            if (squirter.Until <= 0 || Now < squirter.Next)
                continue;

            if (Now >= squirter.Until)
            {
                squirter.Until = 0;
                continue;
            }

            squirter.Next = Now + squirter.Random.Range(0.45f, 1.1f);
            var b = BodyIndex(squirter.Key);
            if (b < 0 || !world.OpeningOf(b, 0, out var opening))
                continue;

            var look = SquirtLookFor(q, out _, out var stays);
            var radius = 0.0026f * squirter.Random.Range(0.8f, 1.25f);
            // One in three runs down the skin, the others fall: more of them on one path would lie layer over layer.
            var runs = squirter.Random.Next() % 3 == 0;
            var d = runs
                ? SplatAt(b, squirter.Key, look, stays, opening.Low + Across(opening.Out) * squirter.Random.Range(-0.008f, 0.008f), opening.Out, radius * 1.2f)
                : StartDrop(squirter.Key, look, stays, opening.Low + opening.Out * 0.003f, opening.Out * 0.05f, radius, 0f, true);
            if (d < 0)
                continue;

            blobs[d].Water = true;
            if (runs)
                blobs[d].RunUntil = Now + RunFor * WaterRunsFor;
            else
                blobs[d].ClearAfter = OpeningClear;
            Counts.Dribbles++;
        }
    }

    /// <summary> A body, or with 0 every body, drips no more: it was cleaned. </summary>
    private void DrySquirts(ulong body)
    {
        for (var q = 0; q < squirterCount; q++)
        {
            if (body == 0 || squirters[q].Key == body)
                squirters[q].Until = 0;
        }
    }
}
