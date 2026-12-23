using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> One leg for the hips to go by, all in one space: its hip joint and its length, where its sole and ankle are as the animation has them,
/// where they are wanted, and whether the sole is put on something (else it stands where the animation has it). </summary>
internal struct StanceLeg
{
    public Vector3 Hip, SoleWas, AnkleWas, Sole, Ankle;
    public float Length;
    public bool Placed;

    /// <summary> A leg that stands where the animation has it. </summary>
    public static StanceLeg Standing(Vector3 hip, float length, Vector3 sole, Vector3 ankle)
        => new() { Hip = hip, Length = length, SoleWas = sole, AnkleWas = ankle, Sole = sole, Ankle = ankle };
}

/// <summary> Where the hips go: along the ground and down; and how far a sole put somewhere still stays beyond its leg's reach from there. </summary>
internal readonly record struct StanceAim(Vector3 Aside, float Sink, float Short)
{
    /// <summary> The whole move of the hips. </summary>
    public Vector3 Shift(Vector3 up) => Aside - up * Sink;
}

/// <summary> The hips going after the feet: a sole put somewhere draws them part of the way after it and down until each leg reaches its ankle
/// with a little bend left; a sole put up high draws them over the other foot instead. Pure arithmetic: no game, no window. </summary>
internal static class StanceSolve
{
    /// <summary> Of how far the middle between the soles goes along the ground, the share the hips go after it: all of it, so one foot put aside
    /// makes an even wide stance rather than a lunge over the other leg. </summary>
    public const float ShiftShare = 1f;

    /// <summary> How far, in metres, a sole may still stay out of reach before the hips begin, and have done, giving up on it: they stay home rather than crouch after it. </summary>
    public const float WaitFrom = 0.02f, WaitTo = 0.08f;

    /// <summary> A sole put higher than the other by these shares of its leg begins, and has done, drawing the hips over the other foot instead. </summary>
    public const float LiftFrom = 0.05f, LiftTo = 0.35f;

    /// <summary> How far toward the standing foot's ankle the hips go once the other foot is up, across the body, as a share of the way. </summary>
    public const float StandShare = 0.6f;

    /// <summary> How far the hips go along the ground and down at the most, as shares of the shorter leg. </summary>
    public const float AsideMost = 0.3f, SinkMost = 0.3f;

    /// <summary> How far down they go at the most for a hand that has to be low, as a share of the shorter leg: a deep crouch, calves on thighs, as nobody gets a palm on the floor without. </summary>
    public const float DownMost = 0.63f;

    /// <summary> How long a leg may be from hip to ankle, as a share of its pieces: a little bend left. </summary>
    public const float ReachShare = 0.97f;

    /// <summary> Until a sole has moved this share of its leg, a leg the animation has straighter may stay that straight: a small move bends no knee. </summary>
    public const float TightTo = 0.15f;

    /// <summary> How long the hips take to get where they go, in seconds. </summary>
    public const float EaseTime = 0.25f;

    /// <summary> How far toes turn out at the most, in degrees, and how far out to its own side the sole is by then, as a share of its leg. </summary>
    public const float ToesOutMost = 35f, ToesOutFull = 0.4f;

    /// <summary> Where the hips go for two legs; up and front are the body's own. A hand far off may ask them along the ground (<paramref name="pull"/>)
    /// and down (<paramref name="down"/>) as well: within the same most, and with both feet reached as ever. </summary>
    public static StanceAim Solve(ReadOnlySpan<StanceLeg> legs, Vector3 up, Vector3 front, Vector3 pull = default, float down = 0f)
    {
        if (legs.Length != 2 || !(MathF.Min(legs[0].Length, legs[1].Length) > 1e-4f))
            return default;

        up = Unit(up, Vector3.UnitY);
        var side = Unit(Vector3.Cross(up, front), Vector3.UnitX);
        var shortest = MathF.Min(legs[0].Length, legs[1].Length);

        // Along the ground the hips go part of the way the middle between the soles went, so the animation's own stance stays.
        var (middle, moved) = (Vector3.Zero, 0f);
        for (var i = 0; i < 2; i++)
        {
            middle += 0.5f * (legs[i].Sole - legs[i].SoleWas);
            if (legs[i].Placed)
                moved = MathF.Max(moved, Vector3.Distance(legs[i].Sole, legs[i].SoleWas) / legs[i].Length);
        }

        var aside = Flat(middle, up) * ShiftShare;

        // A sole put up higher than the other draws the hips across the body, over the other foot, instead.
        var (high, rise) = (-1, 0f);
        for (var i = 0; i < 2; i++)
        {
            var over = Vector3.Dot(legs[i].Sole - legs[i].SoleWas, up) / legs[i].Length - Vector3.Dot(legs[1 - i].Sole - legs[1 - i].SoleWas, up) / legs[1 - i].Length;
            if (legs[i].Placed && over > rise)
                (high, rise) = (i, over);
        }

        if (high >= 0)
        {
            var hips = 0.5f * (legs[0].Hip + legs[1].Hip);
            var toward = side * (Vector3.Dot(legs[1 - high].Ankle - hips, side) * StandShare);
            aside = Vector3.Lerp(aside, toward, DeformMath.SmoothStep(LiftFrom, LiftTo, rise));
        }

        aside += Flat(pull, up);
        var (most, size) = (AsideMost * shortest, aside.Length());
        if (size > most)
            aside *= most / size;

        var sink = MathF.Min(MathF.Max(SinkFor(legs, up, aside, DeformMath.SmoothStep(0f, TightTo, moved)), down), Math.Clamp(down / shortest, SinkMost, DownMost) * shortest);
        var beyond = 0f;
        for (var i = 0; i < 2; i++)
        {
            if (legs[i].Placed)
                beyond = MathF.Max(beyond, Vector3.Distance(legs[i].Ankle, legs[i].Hip + aside - up * sink) - legs[i].Length);
        }

        return new StanceAim(aside, sink, beyond);
    }

    /// <summary> How far the hips go down, moved along the ground by aside, for each leg to reach its ankle a little bent: at tight 0 no leg need be
    /// more bent than the animation has it, at 1 none is longer than ReachShare of it. A hip joint a bow moves goes by so much more (<paramref name="turned"/>).
    /// Far more than any leg gets when one cannot reach at all. </summary>
    public static float SinkFor(ReadOnlySpan<StanceLeg> legs, Vector3 up, Vector3 aside, float tight, ReadOnlySpan<Vector3> turned = default)
    {
        var sink = 0f;
        for (var i = 0; i < legs.Length; i++)
        {
            var leg = legs[i];
            if (!(leg.Length > 1e-4f))
                continue;

            var loose = MathF.Max(Vector3.Distance(leg.AnkleWas, leg.Hip) / leg.Length, ReachShare);
            var limit = leg.Length * (loose + (ReachShare - loose) * Math.Clamp(tight, 0f, 1f));
            var to = leg.Ankle - (leg.Hip + aside + (i < turned.Length ? turned[i] : Vector3.Zero));
            var along = Vector3.Dot(to, up);
            var room = limit * limit - (to.LengthSquared() - along * along);
            sink = MathF.Max(sink, room > 0f ? -along - MathF.Sqrt(room) : float.MaxValue);
        }

        return sink;
    }

    /// <summary> Where an ankle goes with its sole at sole on a surface facing normal (length one), the toes along toes: as high over the sole and as far
    /// back along the foot as the animation has it. </summary>
    public static Vector3 AnkleOn(Vector3 sole, Vector3 normal, Vector3 toes, Vector3 soleWas, Vector3 ankleWas, Vector3 soleFacesWas, Vector3 toesWas)
    {
        var shape = ankleWas - soleWas;
        var faces = Unit(soleFacesWas, -normal);
        var over = -Vector3.Dot(shape, faces);
        var along = Vector3.Dot(shape, Unit(toesWas - faces * Vector3.Dot(toesWas, faces), Vector3.UnitZ));
        return sole + normal * over + Unit(toes - normal * Vector3.Dot(toes, normal), Vector3.Zero) * along;
    }

    /// <summary> How far a sole's toes turn out, in degrees: none while the sole is no further out to its own side than the leg carries it, up to ToesOutMost. </summary>
    public static float ToesOut(float aside, float length)
        => length > 1e-4f ? ToesOutMost * DeformMath.SmoothStep(0f, ToesOutFull, aside / length) : 0f;

    /// <summary> The way toes point on a surface facing normal (length one): as the leg carries them, laid onto it, turned toward outward by ToesOut degrees. </summary>
    public static Vector3 ToesWay(Vector3 normal, Vector3 carried, Vector3 outward, float aside, float length)
    {
        WorldProbe.Lay(normal, carried, out var along, out var across);
        var side = Vector3.Dot(across, outward) >= 0f ? across : -across;
        var (sin, cos) = MathF.SinCos(ToesOut(aside, length) * DeformMath.RadiansPerDegree);
        return Vector3.Normalize(along * cos + side * sin);
    }

    /// <summary> Eases a move toward where it goes, the same at any frame rate: as DeformMath.Ease, but it stops only when there and still, so a slowly moving aim is
    /// followed softly with no small jumps. </summary>
    public static void Ease(ref Vector3 move, ref Vector3 velocity, Vector3 to, float dt, float time = EaseTime)
    {
        move.X = Toward(move.X, to.X, ref velocity.X, dt, time);
        move.Y = Toward(move.Y, to.Y, ref velocity.Y, dt, time);
        move.Z = Toward(move.Z, to.Z, ref velocity.Z, dt, time);
    }

    /// <inheritdoc cref="Ease"/>
    public static float Toward(float current, float target, ref float velocity, float dt, float time = EaseTime)
    {
        if (!(dt > 0f))
            return current;

        var omega = 4.74f / time;
        var x = omega * dt;
        var decay = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        var change = current - target;
        var temp = (velocity + omega * change) * dt;
        velocity = (velocity - omega * temp) * decay;
        var next = target + (change + temp) * decay;
        if ((target > current) == (next > target) || (MathF.Abs(next - target) < 1e-5f && MathF.Abs(velocity) < 1e-4f))
        {
            velocity = 0f;
            return target;
        }

        return next;
    }

    private static Vector3 Flat(Vector3 value, Vector3 up) => value - up * Vector3.Dot(value, up);

    private static Vector3 Unit(Vector3 value, Vector3 otherwise) => value.LengthSquared() > 1e-10f ? Vector3.Normalize(value) : otherwise;
}

