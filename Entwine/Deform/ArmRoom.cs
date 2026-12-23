using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> The surface of a thing a hand is on, for its arm to stay out of: a point of it, the way out of it, the way along it toward the body and how far it goes on that way before it
/// ends (endless for a wall), all in the arm's model lengths. </summary>
internal readonly record struct ThingRoom(Vector3 At, Vector3 Out, Vector3 Toward, float Edge)
{
    public bool On => Edge > 0f;

    /// <summary> How far under the surface a point is; far above it past its edge. </summary>
    public float Under(Vector3 point) => Vector3.Dot(point - At, Toward) > Edge ? float.MinValue : -Vector3.Dot(point - At, Out);
}

/// <summary> What an arm keeps out of: the measured outer skin round large breasts (see <see cref="SkinProfile"/>), the real skin of the body it goes to and of its own (see
/// <see cref="TouchSkin"/>), and the thing its hand is on. </summary>
internal struct ArmRoom
{
    /// <summary> How much room an arm keeps from the skin past its own thickness, in metres at the body's usual size. </summary>
    public const float Margin = 0.005f;

    private SkinView a, b, c, d;
    private bool touchedA, touchedB, touchedC, touchedD;

    public int Count;

    /// <summary> How thick the upper arm is, and the forearm at the elbow and at the wrist, as radii in the arm's model lengths. </summary>
    public float Upper, ForearmFrom, ForearmTo;

    /// <summary> The arm is on its own body: its elbow keeps to its own side of the body's middle. </summary>
    public bool Own;

    /// <summary> The real skin of the body the hand goes to (not its own), and of its own body, its arms left out. </summary>
    public RealSkinView Body, OwnBody;

    /// <summary> The thing the hand is on. </summary>
    public ThingRoom Thing;

    /// <summary> How far down the forearm, and how much of the arm's thickness, is kept out of a thing: the wrist lies on it. </summary>
    private const float ThingForearm = 0.7f, ThingThick = 0.6f;

    /// <summary> True when there is anything at all to keep out of. </summary>
    public readonly bool Any => Count > 0 || Body.On || OwnBody.On || Thing.On;

    /// <summary> True when the elbow goes round it softly: what is touched all the time would swing it at every move. </summary>
    public readonly bool Soft => Body.On || Thing.On;

    public void Add(in SkinView view, bool touched)
    {
        switch (Count)
        {
            case 0: (a, touchedA) = (view, touched); break;
            case 1: (b, touchedB) = (view, touched); break;
            case 2: (c, touchedC) = (view, touched); break;
            case 3: (d, touchedD) = (view, touched); break;
            default: return;
        }

        Count++;
    }

    private readonly SkinView At(int i, out bool touched)
    {
        switch (i)
        {
            case 0: touched = touchedA; return a;
            case 1: touched = touchedB; return b;
            case 2: touched = touchedC; return c;
            default: touched = touchedD; return d;
        }
    }

    /// <summary> How deep an arm from <paramref name="shoulder"/> through <paramref name="elbow"/> to <paramref name="wrist"/> goes into any of the slabs.
    /// Once it is known to be deeper than <paramref name="enough"/> no more is asked: then it says some depth past that. </summary>
    public readonly float Into(Vector3 shoulder, Vector3 elbow, Vector3 wrist, float enough = float.MaxValue)
    {
        var deepest = float.MinValue;
        if (Body.On)
        {
            for (var k = 0; k < Samples; k++)
            {
                if (deepest > enough)
                    return deepest;

                var t = k / (float)(Samples - 1);
                deepest = MathF.Max(deepest, RealDepth(Vector3.Lerp(shoulder, elbow, 0.3f + 0.7f * t), Upper));
                deepest = MathF.Max(deepest, RealDepth(Vector3.Lerp(elbow, wrist, 0.8f * t), ForearmFrom + (ForearmTo - ForearmFrom) * 0.8f * t));
            }
        }

        for (var k = 0; k < Samples && Thing.On; k++)
        {
            var t = k / (float)(Samples - 1);
            deepest = MathF.Max(deepest, Upper * ThingThick + Thing.Under(Vector3.Lerp(shoulder, elbow, 0.5f + 0.5f * t)));
            deepest = MathF.Max(deepest, ForearmFrom * ThingThick + Thing.Under(Vector3.Lerp(elbow, wrist, ThingForearm * t)));
        }

        return MathF.Max(deepest, IntoSlabs(shoulder, elbow, wrist));
    }

    /// <summary> The same, for the measured outer skin round breasts alone. </summary>
    public readonly float IntoSlabs(Vector3 shoulder, Vector3 elbow, Vector3 wrist)
    {
        var deepest = float.MinValue;
        for (var i = 0; i < Count; i++)
        {
            var view = At(i, out var touched);
            for (var k = 0; k < Samples; k++)
            {
                var t = k / (float)(Samples - 1);
                var up = 0.3f + 0.7f * t;
                deepest = MathF.Max(deepest, DepthAt(view, Vector3.Lerp(shoulder, elbow, up), Upper));
                var fore = touched ? 0.8f * t : t;
                deepest = MathF.Max(deepest, DepthAt(view, Vector3.Lerp(elbow, wrist, fore), ForearmFrom + (ForearmTo - ForearmFrom) * fore));
            }
        }

        return deepest;
    }

    private const int Samples = 6;

    /// <summary> Where a point of the hand's way is deeper under a body's real skin than <paramref name="depth"/> says: how deep, and the way out. </summary>
    private static void Deeper(in RealSkinView view, Vector3 point, float radius, float share, ref float depth, ref Vector3 way)
    {
        if (!view.On || !(share > 0f))
            return;

        var under = (radius - view.Distance(point, out var facing)) * share;
        if (float.IsFinite(under) && under > depth && facing != Vector3.Zero)
            (depth, way) = (under, facing);
    }

    /// <summary> How deep a round piece of the arm is in the real skin of the body being touched.
    /// The arm's own body is not checked here; OutOf handles that for the hand's way. </summary>
    private readonly float RealDepth(Vector3 point, float radius)
    {
        var distance = Body.Distance(point, out _);
        return float.IsFinite(distance) ? radius + Margin - RealSlack - distance : float.MinValue;
    }

    /// <summary> How far an arm may go into the other body's skin before it is steered away, in model lengths.
    /// The arm's thickness is a guess, so without this the elbow would swing with every stroke. </summary>
    private const float RealSlack = 0.012f;

    private static float DepthAt(in SkinView view, Vector3 point, float radius)
    {
        var reach = radius + Margin / view.ToTable;
        var local = view.Local(point);
        var reachTable = reach * view.ToTable;
        if (local.X > reachTable + 0.02f || local.X < -view.Floor - reachTable || local.Y * local.Y + local.Z * local.Z > (SkinProfile.Reach + reachTable) * (SkinProfile.Reach + reachTable))
            return float.MinValue;

        var above = view.Above(point);
        return float.IsFinite(above) ? (reach - above) * view.Share : float.MinValue;
    }

    /// <summary> How far a point of the hand's way is under the outer skin of any slab but the one the hand is on, or under the real skin. </summary>
    public readonly Vector3 OutOf(Vector3 point, float radius, float touchedShare, out float depth)
    {
        depth = 0f;
        var way = Vector3.Zero;
        // The body the hand goes to counts as the slab it is on does: fully on the way there, not at all once the hand is on it (or a dragged hold
        // would be lifted off the very skin it holds).
        Deeper(Body, point, radius, touchedShare, ref depth, ref way);
        Deeper(OwnBody, point, radius, Own ? touchedShare : 1f, ref depth, ref way);

        for (var i = 0; i < Count; i++)
        {
            var view = At(i, out var touched);
            var share = touched ? touchedShare : 1f;
            if (share <= 0f)
                continue;

            var local = view.Local(point);
            if (local.X < -view.Floor || !view.Under(local, out var skin, out var faces, out var carried, out var x, out var y))
                continue;

            var under = (radius - (local.X - skin.X) * faces / view.ToTable) * view.Share * share;
            if (under <= depth)
                continue;

            var facing = view.Facing(x, y, carried);
            (depth, way) = (under, facing != Vector3.Zero ? facing : view.Out);
        }

        return way;
    }
}
