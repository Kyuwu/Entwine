using System;
using System.Numerics;

namespace Entwine.Anims;

/// <summary> Those in which a hand says something: a few moments, and the way from one to the next. </summary>
internal static partial class OwnAnims
{
    /// <summary> An arm at a moment: where its hand is, which way its elbow points, and what the hand says. </summary>
    private readonly record struct ArmAt(float Time, Vector3 Hand, Vector3 Elbow, HandSign Sign);

    /// <summary> The arm between two of its moments, setting off and coming in softly. The last one is the first again. </summary>
    private static ArmAt At(ReadOnlySpan<ArmAt> moments, float t)
    {
        for (var i = 1; i < moments.Length; i++)
        {
            ref readonly var to = ref moments[i];
            if (t > to.Time)
                continue;
            ref readonly var from = ref moments[i - 1];
            var share = Math.Clamp((t - from.Time) / (to.Time - from.Time), 0f, 1f);
            share = share * share * (3f - 2f * share);
            return new ArmAt(t, Vector3.Lerp(from.Hand, to.Hand, share), Vector3.Lerp(from.Elbow, to.Elbow, share), HandSign.Between(from.Sign, to.Sign, share));
        }

        return moments[^1];
    }

    /// <summary> 1 at a moment and 0 from so far before and after it. </summary>
    private static float Bump(float t, float at, float wide)
        => MathF.Abs(t - at) < wide ? 0.5f + 0.5f * MathF.Cos(MathF.PI * (t - at) / wide) : 0f;

    private static readonly HandSign Pointing = new(V(-0.16f, 0.04f, 1f), V(-1f, -0.25f, 0f), -1f, 0.04f, 0.92f, 1f, 1f);
    private static readonly HandSign Flat = new(V(-0.55f, 0.85f, 0.25f), V(-0.55f, 0f, -1f), 0.45f, 0.10f, 0.06f, 0.12f, 0.18f);
    private static readonly HandSign Finger = new(V(-0.06f, 1f, 0.06f), V(-0.7f, 0f, -1f), 0.95f, 1f, 0f, 1f, 1f);

    /// <summary> You there: points at you, pushes the finger at you with the elbow out behind it, and turns the hand round. The arm stays well off the chest, whatever is on it. </summary>
    private static readonly ArmAt[] YouThere =
    [
        new(0f, V(0.13f, 1.28f, 0.38f), V(0.6f, -0.8f, 0.2f), Pointing),
        new(0.37f, V(0.13f, 1.28f, 0.38f), V(0.6f, -0.8f, 0.2f), Pointing),
        new(0.60f, V(0.09f, 1.29f, 0.53f), V(1f, -0.35f, 0f), Pointing),
        new(2.07f, V(0.09f, 1.29f, 0.53f), V(1f, -0.35f, 0f), Pointing),
        new(2.22f, V(0.13f, 1.29f, 0.42f), V(1f, -0.4f, 0.1f), Flat),
        new(2.36f, V(0.13f, 1.34f, 0.39f), V(0.5f, -0.65f, 0.2f), Finger),
        new(4.63f, V(0.13f, 1.34f, 0.39f), V(0.5f, -0.65f, 0.2f), Finger),
        new(4.90f, V(0.13f, 1.28f, 0.38f), V(0.6f, -0.8f, 0.2f), Pointing),
    ];

    /// <summary> A hand closed round something that points ahead and a little up: from above, fingers down round it, palm to the middle and thumb to the front. </summary>
    private static readonly HandSign Round = new(V(-0.10f, -0.95f, 0.285f), V(0.95f, -0.10f, 0f), 0.75f, 0.62f, 0.62f, 0.62f, 0.62f);

    /// <summary> How often the other hand strokes in one round: four times a second, so that each has its way there and back in any frame rate. </summary>
    private const float Strokes = 20f;

    /// <summary> Where what it strokes begins, in front of the groin, and which way that points. </summary>
    private static readonly Vector3 StrokeFrom = V(0f, 0.90f, 0.10f), StrokeWay = Vector3.Normalize(V(0f, 0.30f, 1f));

    /// <summary> The other hand strokes in front of the groin, along what it is closed round: out and back at one even speed, turning softly at both ends, each as far as the last. The arm stays bent
    /// all along, the elbow out behind it, so the stroke comes from the elbow and the shoulder hardly moves; and the wrist is above and beside what the hand holds. </summary>
    private static (Vector3 Hand, Vector3 Elbow) Stroking(float t, float seconds)
    {
        var far = MathF.Asin(0.94f * Wave(t, seconds / Strokes)) / MathF.Asin(0.94f);
        return (StrokeFrom + StrokeWay * (0.09f + 0.05f * far) + V(-0.02f, 0.07f, -0.02f), V(-1f, -0.1f, -0.7f));
    }

    private static FigurePose MiddleFinger(float t)
    {
        var arm = At(YouThere, t);

        // Up it goes, and waggles for as long as it is up: eleven times, five a second.
        var waggle = t is > 2.40f and < 4.60f ? 0.27f - 0.27f * MathF.Cos(MathF.Tau * (t - 2.40f) / 0.20f) : 0f;
        var p = Stand(default, 0f, 0.13f);

        // It leans in behind the finger while that is pushed forward.
        var push = Math.Clamp((t - 0.37f) / 0.23f, 0f, 1f) * Math.Clamp((2.30f - t) / 0.23f, 0f, 1f);
        push = push * push * (3f - 2f * push);
        (p.Lean, p.Nod) = (5f + 4f * push, 7f - 3f * push - 3f * Bump(t, 2.36f, 0.2f));
        ((p.HandR, p.ElbowR), p.SignR, p.GroinR) = (Stroking(t, 4.90f), Round, true);
        (p.HandL, p.ElbowL, p.SignL) = (arm.Hand, arm.Elbow, arm.Sign with { Crook = waggle });
        return p;
    }
}
