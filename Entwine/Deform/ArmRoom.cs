using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary>
/// The large breasts an arm keeps out of: the measured outer skin round chests (see <see cref="SkinProfile"/>), each
/// as a slab from where the breast stands out of the body to its skin, in the arm's own body's model space. Up to
/// four (the arm's own body's two and those of the body it touches). Plain numbers, made once a frame for an arm.
/// </summary>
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

    /// <summary>
    /// How deep an arm from <paramref name="shoulder"/> through <paramref name="elbow"/> to <paramref name="wrist"/> goes into
    /// any of the slabs, its own thickness and <see cref="Margin"/> counted, at the most, in model lengths; below zero, that
    /// far clear. The upper arm from a third of the way out (the shoulder itself sits beside a breast), the forearm all the
    /// way, but against the breast the hand is on only up to a fifth short of the wrist.
    /// </summary>
    public readonly float Into(Vector3 shoulder, Vector3 elbow, Vector3 wrist)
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

    private static float DepthAt(in SkinView view, Vector3 point, float radius)
    {
        // Far off first: out past the top, behind where the breast stands out of the body, or beside the table.
        var reach = radius + Margin / view.ToTable;
        var local = view.Local(point);
        var reachTable = reach * view.ToTable;
        if (local.X > reachTable + 0.02f || local.X < -view.Floor - reachTable || local.Y * local.Y + local.Z * local.Z > (SkinProfile.Reach + reachTable) * (SkinProfile.Reach + reachTable))
            return float.MinValue;

        var above = view.Above(point);
        return float.IsFinite(above) ? (reach - above) * view.Share : float.MinValue;
    }

    /// <summary>
    /// How far a point of the hand's way is under the outer skin of any slab but the one the hand is on, its own
    /// thickness (<paramref name="radius"/>) counted, at the most (in model lengths), and which way the skin faces there,
    /// to push it out along. The one the hand is on counts by <paramref name="touchedShare"/>. Zero where it is clear.
    /// </summary>
    public readonly Vector3 OutOf(Vector3 point, float radius, float touchedShare, out float depth)
    {
        depth = 0f;
        var way = Vector3.Zero;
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
