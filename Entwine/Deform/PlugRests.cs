using System;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class LinkEngine
{
    /// <summary> How much further a plug resting before an opening may be turned to keep its whole thickness off the skin, once its middle is out of the body, in radians:
    /// between thighs or buttocks no turn gets all of it clear, and it is not thrown aside for that. </summary>
    private const float RestSoftMore = 0.35f;

    /// <summary> Over this much of that, at its far end, it is taken less and less: in radians. </summary>
    private const float RestSoftFades = 0.12f;

    /// <summary> In how many steps its turn is looked through. </summary>
    private const int RestScan = 8;

    /// <summary> How deep under the skin its middle has to go to count as in the body, rather than brushing a thigh, in metres on a body of usual size; and how near
    /// the skin it counts as lying on it. </summary>
    private const float RestGraze = 0.01f, RestLiesNear = 0.015f;

    /// <summary> How much of the shaft from its root on may be too near whatever it is turned: pressed to a thigh or a buttock there, no turn frees it. </summary>
    internal const float RestStuckShare = 0.34f;

    /// <summary> How far its middle may sink under the skin where its whole thickness cannot be kept off it, in metres on a body of usual size: pressed into a
    /// buttock a little, it is not thrown aside. And how long its turn takes to come up, and to go back where it is held further than is good, in seconds. </summary>
    internal const float RestSink = 0.004f;
    private const float RestRise = 0.1f, RestBack = 0.15f;

    /// <summary> Where no turn frees it, more turn counts as helping only if it keeps it this much further out over the whole of what was tried, in metres. </summary>
    private const float RestHelps = 0.012f;

    /// <summary> While the animation waits outside nothing strokes: a turn that is further than it has to be is held only this long, and taken back in this, in seconds. </summary>
    private const float RestStillHold = 0.15f, RestStillSettle = 0.35f;

    /// <summary> For how long it stays turned as it was while the other body's skin is not read (a redraw of that body throws it away, and it is measured anew in the
    /// background), in seconds. Past that it lies by that body's bones, as for one whose skin is never known. </summary>
    internal const float RestBlindMost = 6f;

    /// <summary> Keeps a plug before a body's opening as the animation has it: neither laid along the body nor bent. It is turned at its root as a whole, and only as far as
    /// keeps it out of that body's real skin: none where the animation has it out already. Which way it turns is taken once: the way the skin faces where it is in its way,
    /// over the side of the body it is on, or toward its head, whichever asks the least. Hair is none of that skin. Neither body is moved for it. False where the real
    /// skin is not known, and was not a moment ago. </summary>
    private bool RestBefore(PlugState plug, SocketState socket, PoseEditor body, PoseEditor editor, ReadOnlySpan<Xform> rest, float tip, float thick, bool fresh, float dt)
    {
        var n = rest.Length;
        if (!KeepToRealSkin || n < 2 || n > PlugSolver.MaxBones)
            return false;

        // The other body's real skin as it stands now, taken anew once a step.
        if (outSkinStep != stepCount)
        {
            outSkinStep = stepCount;
            touchStamp++;
        }

        var skin = socket.Owner.Touch == null ? null : TouchOf(socket.Owner);
        if (skin == null)
        {
            // Not read for a moment, and it rested there until now: it stays turned as it was, rather than lie along that body for those seconds and come back.
            if (fresh || plug.OutRestBlind >= RestBlindMost)
                return false;

            plug.OutRestBlind += dt;
        }
        else
        {
            plug.OutRestBlind = 0f;
        }

        var root = rest[0].Pos;
        var end = rest[n - 1].Pos + (rest[n - 1].Pos - rest[n - 2].Pos) * tip;
        var reach = Vector3.Distance(end, rest[n - 1].Pos);
        for (var i = 0; i + 1 < n; i++)
            reach += Vector3.Distance(rest[i].Pos, rest[i + 1].Pos);
        var ahead = end - root;
        if (reach < 1e-5f || ahead.LengthSquared() < 1e-12f || !float.IsFinite(reach + ahead.X + ahead.Y + ahead.Z))
            return false;

        ahead = Vector3.Normalize(ahead);
        Span<Vector3> ways = stackalloc Vector3[3];
        if (skin == null)
        {
            // As far as it was turned and the way it was, on from how the animation has it now: so it goes on with its own body, and nothing jumps once the skin is back.
            if (plug.OutSwing > 0f)
            {
                RestWays(plug, body, editor, ahead, ways);
                if (RestTaken(plug, ways) is var kept && kept != Vector3.Zero)
                    plug.OutGoes = ahead * MathF.Cos(plug.OutSwing) + kept * MathF.Sin(plug.OutSwing);
            }

            return LayTurned(plug, rest, plug.OutSwing > 0f ? plug.OutGoes : Vector3.Zero, tip);
        }

        var size = skin.Size;
        var metres = MathF.Max(editor.WorldPerModel, 1e-4f);
        var gap = OutGap * size;
        var radius = SkinRadius(plug) * metres * thick;

        // All of the skin it can come near, however it is turned, is posed once: each of the many questions below then finds it there.
        skin.Prepare(editor.ToWorld(root), reach * metres + TouchSkin.Reach * size);

        // The places along it that are measured, each as the animation has it from its root: from a little past that on to its tip, a step apart. Its middle keeps just off
        // the skin; its whole thickness too where that can be had, less so toward its tip, which is round.
        Span<Vector3> chain = stackalloc Vector3[StraightPlacesMost];
        Span<float> along = stackalloc float[StraightPlacesMost];
        Span<float> hard = stackalloc float[StraightPlacesMost];
        Span<float> soft = stackalloc float[StraightPlacesMost];
        var step = MathF.Max(StraightStep * size / metres, reach / (StraightPlacesMost - 1));
        var count = 0;
        for (var at = StraightFrom * size / metres; count < chain.Length; at += step)
        {
            var last = at >= reach || count + 1 == chain.Length;
            along[count] = last ? reach : at;
            chain[count] = AlongChain(rest, end, along[count]) - root;
            hard[count] = -RestSink * size;
            soft[count] = gap + radius * Math.Clamp((reach - along[count]) * metres / MathF.Max(2f * radius, 1e-5f), 0f, 1f);
            count++;
            if (last)
                break;
        }

        chain = chain[..count];
        along = along[..count];
        hard = hard[..count];
        soft = soft[..count];
        Span<float> off = stackalloc float[count];
        RestOff(skin, editor, root, Quaternion.Identity, chain, off);
        var clear = true;
        for (var i = 0; i < count; i++)
            clear &= off[i] >= soft[i];

        // The ways it may turn, each square to the way it points: the way the skin faces where it is in its way (taken once, and kept as that body has it), over the
        // side of the body it is on (its front, or its back), or toward its head.
        // Which of them is taken anew each time it has come back to as the animation has it: the next thing in its way may be another.
        if (fresh || (clear && plug.OutSwing < 0.01f))
            (plug.OutTurnPick, plug.OutTurnWay) = (0, Vector3.Zero);
        if (!clear && plug.OutTurnPick == 0)
            plug.OutTurnWay = body.DirectionToModel(FacingWhereNear(skin, editor, root, chain, soft, off, RestGraze * 2f * size));
        RestWays(plug, body, editor, ahead, ways);
        if (ways[0] == Vector3.Zero && ways[1] == Vector3.Zero && ways[2] == Vector3.Zero)
            return false;

        var need = 0f;
        if (!clear && plug.OutTurnPick == 0)
        {
            // Whichever gets its middle out of the body with the least turn; where none does, whichever keeps it out best.
            var (best, bestTurn, bestClears, bestClear) = (-1, float.MaxValue, false, float.MinValue);
            for (var w = 0; w < ways.Length; w++)
            {
                if (ways[w] == Vector3.Zero)
                    continue;

                var tried = RestTurn(skin, editor, root, ahead, ways[w], chain, along, hard, reach, 0f, StraightTurnMost);
                if (best < 0 || (tried.Clears == bestClears ? tried.Clears ? tried.Turn < bestTurn - 0.02f : tried.Clear > bestClear + 0.002f : tried.Clears))
                    (best, bestTurn, bestClears, bestClear) = (w, tried.Turn, tried.Clears, tried.Clear);
            }

            plug.OutTurnPick = best + 1;
        }

        var turns = RestTaken(plug, ways);
        var axis = Vector3.Normalize(Vector3.Cross(ahead, turns));
        if (!clear)
        {
            var middle = RestTurn(skin, editor, root, ahead, turns, chain, along, hard, reach, 0f, StraightTurnMost);
            // Its whole thickness too, where a little more turn gets all of it clear: the nearer that comes to the most it may take, the less of it is taken, down to
            // none. So it never flicks between the two as the other body sways, and where it lies pressed between thighs or buttocks it stays snug there.
            // Against what was looked through: near the most it may turn at all that is less, and it fades to none there as well.
            var room = MathF.Max(MathF.Min(RestSoftMore, StraightTurnMost - middle.Turn), 0f);
            var whole = RestTurn(skin, editor, root, ahead, turns, chain, along, soft, reach, middle.Turn, middle.Turn + room);
            var more = whole.Clears ? Math.Clamp(whole.Turn - middle.Turn, 0f, room) : room;
            need = middle.Turn + more * Math.Clamp((room - more) / RestSoftFades, 0f, 1f);
        }

        // Held through the strokes of an animation that goes on; one that stands still has none, and there it comes back at once.
        var waits = plug.Owner.Still;

        SwingTo(plug, need, fresh, dt, RestRise, waits ? RestStillHold : StraightHold, waits ? RestStillSettle : StraightSettle);

        // Held turned further than it has to be now, for the strokes: as the two stand now that may be in the body where what it has to be is not. Then it is not held.
        if (plug.OutSwing > need + StraightNear)
        {
            RestOff(skin, editor, rest[0].Pos, Quaternion.CreateFromAxisAngle(axis, plug.OutSwing), chain, off);
            var held = float.MaxValue;
            for (var i = 0; i < count; i++)
                held = MathF.Min(held, off[i] - hard[i]);
            if (held < 0f)
            {
                plug.OutSwingHeld = StraightHold;
                plug.OutSwing = DeformMath.Ease(plug.OutSwing, need, ref plug.OutSwingVelocity, dt, RestBack);
            }
        }

        plug.OutGoes = ahead * MathF.Cos(plug.OutSwing) + turns * MathF.Sin(plug.OutSwing);
        if (!LayTurned(plug, rest, plug.OutSwing > 0f ? plug.OutGoes : Vector3.Zero, tip))
            return false;

        // How much of it lies on the body as it is shown: that goes up and down with each stroke, and is the rub that is felt.
        RestOff(skin, editor, rest[0].Pos, plug.OutSwing > 0f ? Quaternion.CreateFromAxisAngle(axis, plug.OutSwing) : Quaternion.Identity, chain, off);
        // Each place counts the more the nearer it is, so it goes up and down smoothly and never by a whole place at once.
        var lies = 0f;
        for (var i = 0; i < count; i++)
            lies += (i > 0 ? along[i] - along[i - 1] : along[0]) * (1f - DeformMath.SmoothStep(0f, RestLiesNear * size, off[i] - soft[i]));

        plug.OutLies = lies;
        (plug.OutJoin, plug.OutJoinVelocity, plug.OutJoinWant) = (0f, 0f, -1f);
        return true;
    }

    /// <summary> The ways a plug resting before a body may turn, each square to the way it points: the way that body's skin faced where it was in its way (taken once,
    /// and kept as that body has it), over the side of the body it is on (its front, or its back), or toward its head. Nothing of this asks for that body's skin. </summary>
    private static void RestWays(PlugState plug, PoseEditor body, PoseEditor editor, Vector3 ahead, Span<Vector3> ways)
    {
        var frame = BodyFrame.Of(body);
        ways[0] = Square(editor, body, plug.OutTurnWay, ahead);
        ways[1] = Square(editor, body, frame.Front * (plug.OutSide < 0 ? -1f : 1f), ahead);
        ways[2] = Square(editor, body, frame.Up, ahead);
    }

    /// <summary> The one of them that is taken; where the two have moved so that it says nothing any more, the next that does. Nothing where none does. </summary>
    private static Vector3 RestTaken(PlugState plug, ReadOnlySpan<Vector3> ways)
    {
        var taken = Math.Clamp(plug.OutTurnPick - 1, 0, ways.Length - 1);
        for (var w = 0; w < ways.Length && ways[taken] == Vector3.Zero; w++)
            taken = (taken + 1) % ways.Length;
        return ways[taken];
    }

    /// <summary> What of a body is none of the skin it rests before: its arms, which lie anywhere, and its hair, which hangs down a back and is no body. </summary>
    internal const int RestSkips = TouchSkin.SkipArms | TouchSkin.SkipHair;

    /// <summary> The way a body's skin faces where a plug, as the animation has it, is nearer to it than it is to keep, in the world: summed over those places, the more
    /// the nearer. Deep in the body it says nothing: there the skin nearest by faces any way. Nothing where it is nowhere too near. </summary>
    private static Vector3 FacingWhereNear(TouchSkin skin, PoseEditor editor, Vector3 root, ReadOnlySpan<Vector3> chain, ReadOnlySpan<float> keeps, ReadOnlySpan<float> off, float deep)
    {
        var sum = Vector3.Zero;
        for (var i = 0; i < chain.Length; i++)
        {
            if (off[i] >= keeps[i] || off[i] < -deep)
                continue;

            if (!float.IsNaN(skin.Off(editor.ToWorld(root + chain[i]), out var facing, RestSkips)))
                sum += facing * (keeps[i] - off[i] + 0.002f);
        }

        return sum.LengthSquared() > 1e-10f && float.IsFinite(sum.X + sum.Y + sum.Z) ? Vector3.Normalize(sum) : Vector3.Zero;
    }

    /// <summary> A way of the other body, in the plug's own body's space and square to the way the plug points: a unit; nothing where the two are too near one line to say. </summary>
    private static Vector3 Square(PoseEditor editor, PoseEditor body, Vector3 way, Vector3 ahead)
    {
        var away = editor.DirectionToModel(body.DirectionToWorld(way));
        if (away.LengthSquared() < 1e-12f || !float.IsFinite(away.X + away.Y + away.Z))
            return Vector3.Zero;

        away = Vector3.Normalize(away);
        away -= ahead * Vector3.Dot(away, ahead);
        return away.LengthSquared() > 0.09f ? Vector3.Normalize(away) : Vector3.Zero;
    }

    /// <summary> The place so far along a plug from its root, as the animation has it; past its last bone, on toward the end of its tip. </summary>
    private static Vector3 AlongChain(ReadOnlySpan<Xform> rest, Vector3 end, float at)
    {
        var n = rest.Length;
        for (var i = 0; i < n; i++)
        {
            var (from, to) = (rest[i].Pos, i + 1 < n ? rest[i + 1].Pos : end);
            var length = Vector3.Distance(from, to);
            if (at <= length || i + 1 == n)
                return length > 1e-9f ? from + (to - from) * Math.Clamp(at / length, 0f, 1f) : from;

            at -= length;
        }

        return end;
    }

    /// <summary> How far the middle of each place of a plug is off a body's real skin, in metres, with the plug turned so at its root: below 0 under it. It is walked out from
    /// the root: deep in a body no skin is near, and there it is still under it. </summary>
    private static void RestOff(TouchSkin skin, PoseEditor editor, Vector3 root, Quaternion turn, ReadOnlySpan<Vector3> chain, Span<float> off)
    {
        var deep = TouchSkin.Reach * skin.Size;
        var under = false;
        for (var i = 0; i < chain.Length; i++)
        {
            var here = skin.Off(editor.ToWorld(root + Vector3.Transform(chain[i], turn)), RestSkips);
            if (float.IsNaN(here))
                here = under ? -deep : deep;
            else
                under = here < 0f;
            off[i] = here;
        }
    }

    /// <summary> How far a plug turned so at its root keeps out at its nearest, in metres past what each place is to keep: below 0 where one is too near, or in.
    /// The places no turn frees are left out. </summary>
    private static float RestClear(TouchSkin skin, PoseEditor editor, Vector3 root, Vector3 axis, float swing, ReadOnlySpan<Vector3> chain, ReadOnlySpan<float> keeps, ReadOnlySpan<bool> stuck,
        Span<float> off)
    {
        RestOff(skin, editor, root, swing == 0f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(axis, swing), chain, off);
        var least = float.MaxValue;
        for (var i = 0; i < chain.Length; i++)
        {
            if (!stuck[i])
                least = MathF.Min(least, off[i] - keeps[i]);
        }

        return least;
    }

    /// <summary> The least turn of a plug at its root, between two, that keeps every place of it as far off a body's real skin as it is to keep: the first of the two where
    /// it does so there already; where none does, the one that keeps it out best. By its root, what is too near at both ends of the turn is left out: no turn frees that. </summary>
    private static (float Turn, bool Clears, float Clear) RestTurn(TouchSkin skin, PoseEditor editor, Vector3 root, Vector3 ahead, Vector3 across, ReadOnlySpan<Vector3> chain,
        ReadOnlySpan<float> along, ReadOnlySpan<float> keeps, float reach, float from, float to)
    {
        var count = chain.Length;
        var axis = Vector3.Cross(ahead, across);
        if (axis.LengthSquared() < 1e-12f)
            return (from, false, float.MinValue);

        axis = Vector3.Normalize(axis);
        Span<float> off = stackalloc float[count];
        Span<bool> stuck = stackalloc bool[count];
        stuck.Clear();
        var clearFrom = RestClear(skin, editor, root, axis, from, chain, keeps, stuck, off);
        if (clearFrom >= 0f)
            return (from, true, clearFrom);
        if (!(to > from))
            return (from, false, clearFrom);

        Span<bool> near = stackalloc bool[count];
        for (var i = 0; i < count; i++)
            near[i] = off[i] - keeps[i] < 0f;
        RestClear(skin, editor, root, axis, to, chain, keeps, stuck, off);
        var any = false;
        for (var i = 0; i < count; i++)
        {
            stuck[i] = near[i] && off[i] - keeps[i] < 0f && along[i] <= reach * RestStuckShare;
            any |= stuck[i];
        }

        if (any)
        {
            clearFrom = RestClear(skin, editor, root, axis, from, chain, keeps, stuck, off);
            if (clearFrom >= 0f)
                return (from, true, clearFrom);
        }

        var (at, best, bestClear) = (from, from, clearFrom);
        for (var k = 1; k <= RestScan; k++)
        {
            var next = from + (to - from) * k / RestScan;
            var clearNext = RestClear(skin, editor, root, axis, next, chain, keeps, stuck, off);
            if (clearNext >= 0f)
            {
                // Clear here and not a step before: where between the two, finely.
                for (var pass = 0; pass < 4; pass++)
                {
                    var middle = 0.5f * (at + next);
                    var clear = RestClear(skin, editor, root, axis, middle, chain, keeps, stuck, off);
                    if (clear >= 0f)
                        (next, clearNext) = (middle, clear);
                    else
                        (at, clearFrom) = (middle, clear);
                }

                return (at + (next - at) * Math.Clamp(-clearFrom / MathF.Max(clearNext - clearFrom, 1e-6f), 0f, 1f), true, 0f);
            }

            // Only where it really helps: between thighs or buttocks more turn frees nothing, and there it stays where it is.
            if (clearNext > bestClear + RestHelps * (next - best) / MathF.Max(to - from, 1e-6f))
                (best, bestClear) = (next, clearNext);
            (at, clearFrom) = (next, clearNext);
        }

        return (best, false, bestClear);
    }

    /// <summary> A plug as the animation has it, turned at its root as a whole so that it points the way given; as it is for no way. </summary>
    private static bool LayTurned(PlugState plug, ReadOnlySpan<Xform> rest, Vector3 goes, float tip)
    {
        var n = rest.Length;
        if (n < 2 || n > PlugSolver.MaxBones)
            return false;

        var root = rest[0].Pos;
        var end = rest[n - 1].Pos + (rest[n - 1].Pos - rest[n - 2].Pos) * tip;
        var turn = Quaternion.Identity;
        if (goes.LengthSquared() > 1e-12f)
        {
            var ahead = end - root;
            if (ahead.LengthSquared() < 1e-12f || !float.IsFinite(goes.X + goes.Y + goes.Z))
                return false;

            turn = DeformMath.FromTo(Vector3.Normalize(ahead), Vector3.Normalize(goes));
        }

        var laid = plug.OutLaid;
        for (var i = 0; i < n; i++)
            laid[i] = root + Vector3.Transform(rest[i].Pos - root, turn);
        laid[n] = root + Vector3.Transform(end - root, turn);
        return WriteLie(plug, rest, laid.AsSpan(0, n + 1));
    }
}
