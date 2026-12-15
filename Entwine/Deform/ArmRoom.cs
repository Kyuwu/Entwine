using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> What an arm keeps out of: the measured outer skin round large breasts (see <see cref="SkinProfile"/>), and the real skin of the body it goes to and of its own (see <see cref="TouchSkin"/>). </summary>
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

    /// <summary> True when there is anything at all to keep out of. </summary>
    public readonly bool Any => Count > 0 || Body.On || OwnBody.On;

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

    /// <summary> How deep an arm from <paramref name="shoulder"/> through <paramref name="elbow"/> to <paramref name="wrist"/> goes into any of the slabs. </summary>
    public readonly float Into(Vector3 shoulder, Vector3 elbow, Vector3 wrist)
    {
        var deepest = float.MinValue;
        if (Body.On)
        {
            for (var k = 0; k < Samples; k++)
            {
                var t = k / (float)(Samples - 1);
                deepest = MathF.Max(deepest, RealDepth(Vector3.Lerp(shoulder, elbow, 0.3f + 0.7f * t), Upper));
                deepest = MathF.Max(deepest, RealDepth(Vector3.Lerp(elbow, wrist, 0.8f * t), ForearmFrom + (ForearmTo - ForearmFrom) * 0.8f * t));
            }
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

    /// <summary>
    /// How deep a round piece of the arm about a point goes into the real skin of the body the hand goes to (the forearm's last fifth is left to the hand
    /// on it). The arm's own body is not looked at here: an arm hangs against its own side by itself, and only the hand's way keeps out of it (<see cref="OutOf"/>).
    /// </summary>
    private readonly float RealDepth(Vector3 point, float radius)
    {
        var distance = Body.Distance(point, out _);
        return float.IsFinite(distance) ? radius + Margin - RealSlack - distance : float.MinValue;
    }

    /// <summary>
    /// How far an arm may lie in the other body's real skin before it is steered round it, in model lengths. The arm's thickness here is a guess from the
    /// hand's size, and the skin's surface is smoothed over its points: steered at every touch, the elbow would swing about with every stroke.
    /// </summary>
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
