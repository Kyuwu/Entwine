using System;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class PlugState
{
    /// <summary> How deep the line of each of its bones lies under the skin of the body it is in, in metres, as last asked: below 0 where it is out of it; infinity where that skin is far. </summary>
    public readonly float[] UnderSkin = new float[PlugSolver.MaxBones];

    /// <summary> How deep there is room for it in the socket it is in, in metres, eased; 0 while it is in none. </summary>
    public float RoomSkin;
    public SocketState? RoomIn;
}

/// <summary> What is in a body stays under its real skin: each bone of a plug is made as thin as the skin round it asks, in the vagina, the anus and the throat alike. </summary>
internal sealed partial class LinkEngine
{
    /// <summary> In how many steps along each bone the skin round it is asked for. </summary>
    private const int UnderSteps = 2;

    /// <summary> A plug asked a body's skin this step. </summary>
    private bool skinInsideAsked;

    /// <summary> The deepest anything goes, in metres on a body of usual size: past the hips, and down a throat. What is longer is packed closer together before that. </summary>
    private const float DeepestHips = 0.16f, DeepestThroat = 0.20f;

    /// <summary> Where the way in runs out of the body, it ends: from this deep on, wholly so from the second, its line has to lie this far under the skin; and it ends this much before the place where it does not.
    /// Nearer the opening the skin is always close, and what is in is only made thinner. In metres on a body of usual size. </summary>
    private const float EndFrom = 0.03f, EndFull = 0.07f, EndUnder = 0.014f, EndBefore = 0.008f, EndLeast = 0.04f;

    /// <summary> How finely the way in is looked along, in metres on a body of usual size; and how quickly the room gets smaller and bigger again, in metres a second. </summary>
    private const float EndStep = 0.012f, RoomLess = 1.2f, RoomMore = 0.25f;

    /// <summary> Solves a plug in its socket, no deeper than there is room under the body's own skin, and as thin as that skin asks. </summary>
    private bool SolveInside(PlugState plug, SocketState socket, ReadOnlySpan<Xform> rest, SocketTarget target, in PlugSettings settings, float dt)
    {
        var solver = plug.Solver;
        if (!ReferenceEquals(plug.RoomIn, socket))
            (plug.RoomIn, plug.RoomSkin) = (socket, 0f);
        if (!SkinInside || socket.Setup.Kind != SocketKind.Hole || plug.Owner.Editor is not { Ready: true } editor || socket.Owner.Editor is not { Ready: true } body)
            return solver.Solve(rest, target, settings);

        var throat = InThroat(socket);
        var size = body.WorldPerModel;
        var metres = MathF.Max(editor.WorldPerModel, 1e-4f);
        var most = (throat ? DeepestThroat : DeepestHips) * size;
        target.RoomMost = most / metres;
        if (!solver.Solve(rest, target, settings))
            return false;

        // Looked along as deep as it would go: where it ends then does not depend on where it ended a frame ago.
        var room = solver.Tubed && solver.Depth > 0f && TouchOf(socket.Owner) is { } skin ? MathF.Min(most, RoomUnder(solver, rest.Length, editor, skin, throat, size, most)) : most;
        plug.RoomSkin = plug.RoomSkin > 0f ? plug.RoomSkin + Math.Clamp(room - plug.RoomSkin, -RoomLess * size * dt, RoomMore * size * dt) : room;
        if (plug.RoomSkin < most - 1e-4f)
        {
            target.RoomMost = plug.RoomSkin / metres;
            if (!solver.Solve(rest, target, settings))
                return false;
        }

        KeepUnderSkin(plug, socket, settings.SkinRadius);
        return true;
    }

    /// <summary> How deep along the chain as solved, in metres past the entrance, its line first comes too near the body's skin, or out of it; "most" where it does not. </summary>
    private float RoomUnder(PlugSolver solver, int n, PoseEditor editor, TouchSkin skin, bool throat, float size, float most)
    {
        skinInsideAsked = true;
        var skip = TouchSkin.SkipArms | (throat ? TouchSkin.SkipHead : 0);
        var entrance = solver.EntranceAt * editor.WorldPerModel;
        var (along, lastInto, lastSpare) = (0f, 0f, float.PositiveInfinity);
        for (var i = 0; i < n; i++)
        {
            var (from, to) = (editor.ToWorld(solver.Bones[i].Pos), editor.ToWorld(i + 1 < n ? solver.Bones[i + 1].Pos : solver.TipEnd));
            var length = Vector3.Distance(from, to);
            var steps = Math.Clamp((int)MathF.Ceiling(length / (EndStep * size)), 1, 6);
            for (var s = 1; s <= steps; s++)
            {
                var into = along + length * s / steps - entrance;
                if (into < EndFrom * size)
                    continue;

                // Far from any skin is deep inside.
                var under = -skin.Distance(Vector3.Lerp(from, to, s / (float)steps), out _, skip);
                var spare = float.IsFinite(under) ? under - EndUnder * size * DeformMath.SmoothStep(EndFrom * size, EndFull * size, into) : float.PositiveInfinity;
                if (spare < 0f)
                {
                    var share = float.IsFinite(lastSpare) ? lastSpare / (lastSpare - spare) : 0.5f;
                    return Math.Clamp((lastInto > 0f ? lastInto + (into - lastInto) * share : into) - EndBefore * size, EndLeast * size, most);
                }

                (lastInto, lastSpare) = (into, spare);
            }

            along += length;
        }

        return most;
    }

    /// <summary> Right after a plug was solved in its socket: makes thinner what the body's own skin has no room for. Bodies whose skin was not read go by their measured width alone, as before. </summary>
    private void KeepUnderSkin(PlugState plug, SocketState socket, float radius)
    {
        var solver = plug.Solver;
        var under = plug.UnderSkin;
        Array.Fill(under, float.PositiveInfinity);
        var n = Math.Min(plug.Count, PlugSolver.MaxBones);
        if (!SkinInside || n < 2 || socket.Setup.Kind != SocketKind.Hole || !(radius > 0f) || plug.Owner.Editor is not { Ready: true } editor)
            return;

        var first = 1;
        while (first < n && !(solver.SkinShare(first) > 0f))
            first++;
        if (first >= n || TouchOf(socket.Owner) is not { } skin)
            return;

        // The head's own skin is that of its mouth too, which lies round what is in it: down the throat the neck's counts, and the body's under it.
        skinInsideAsked = true;
        var skip = TouchSkin.SkipArms | (InThroat(socket) ? TouchSkin.SkipHead : 0);
        var metres = MathF.Max(editor.WorldPerModel, 1e-4f);
        var last = float.PositiveInfinity;
        for (var i = first - 1; i < n; i++)
        {
            var (from, to) = (editor.ToWorld(solver.Bones[i].Pos), editor.ToWorld(i + 1 < n ? solver.Bones[i + 1].Pos : solver.TipEnd));
            var least = last;
            for (var s = 1; s <= UnderSteps; s++)
            {
                // The half of a bone's piece on to the next one is the next one's to carry as well.
                last = -skin.Distance(Vector3.Lerp(from, to, s / (float)UnderSteps), out _, skip);
                if (last == float.NegativeInfinity)
                    last = float.PositiveInfinity;
                least = MathF.Min(least, last);
            }

            under[i] = least;
            if (i >= first && float.IsFinite(least))
                solver.ThinToSkin(i, OwnSkin(plug, i, radius) * solver.AcrossOf(i, plug.Rest[i].Scale), least / metres);
        }
    }

    /// <summary> How far a plug's skin stands from its line at the most along one of its bones, where that is of scale 1, in its body's own measure: at least what it was taken to be on the whole. </summary>
    private static float OwnSkin(PlugState plug, int bone, float radius)
    {
        if (plug.Friend || plug.Owner.Surface is not { } surface || bone >= plug.Names.Length)
            return radius;

        var most = radius;
        var name = plug.Names[bone];
        if (surface.TryShaftAcross(name, out var half))
            most = MathF.Max(most, half);
        var next = bone + 1 < Math.Min(plug.Count, plug.Names.Length) ? plug.Names[bone + 1] : null;
        for (var s = 0; next != null && s <= 2; s++)
        {
            if (surface.TryShaftShape(name, next, s / 2f, out var over, out var under, out var wide))
                most = MathF.Max(most, MathF.Max(wide, MathF.Max(over, under)));
        }

        // Never more than half as thick again: a measure that far off is not the shaft's.
        return float.IsFinite(most) ? MathF.Min(most, 1.5f * radius) : radius;
    }
}
