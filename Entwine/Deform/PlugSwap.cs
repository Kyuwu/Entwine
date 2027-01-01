using System;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class PlugState
{
    /// <summary> Two solves, so that it can be in two sockets at once while it glides from one to the next: <see cref="Solver"/> is that of the one it is in. </summary>
    private readonly PlugSolver[] solvers = [new(), new()];
    private int solverIn;

    /// <summary> While it glides over to another socket: its solve in the one it leaves. </summary>
    public PlugSolver SwapSolver => solvers[1 - solverIn];

    /// <summary> The solve of the socket it is in becomes that of the one it leaves; the other solve is for the socket it goes into. </summary>
    public void FlipSolvers() => solverIn = 1 - solverIn;

    /// <summary> The picked socket it waits to glide over to at the far end of a stroke, and how long it has waited, in seconds. </summary>
    public SocketState? SwapTo;
    public float SwapWaited;

    /// <summary> The picked socket the log was last told it goes over to without a glide, so it is said once. </summary>
    public SocketState? SwapNoted;

    /// <summary> The picked socket a glide turned back from because it held the plug much worse: the next glide into it goes on all the same. </summary>
    public SocketState? SwapWeak;

    /// <summary> The socket it glides out of, into <see cref="Target"/>; null while it glides out of none. How far over it is, 0 to 1, and how long that takes, in seconds. </summary>
    public SocketState? SwapFrom;
    public float SwapShare, SwapFor;

    /// <summary> Where it aims in the socket it leaves: that socket's spot as the glide began, against its bone and turned with it, so it goes with the body but not with the opening as it closes. </summary>
    public Vector3 SwapAim;

    /// <summary> For the socket it leaves, as for the one it is in: where it aims with its softness, how deep there was room, how much the skin counts and how deep each bone was under it. </summary>
    public Vector3 SwapSpringPos, SwapSpringVel;
    public bool SwapSpringValid;
    public SocketState? SwapRoomIn;
    public float SwapRoomSkin, SwapUnderCounts;
    public readonly float[] SwapUnder = new float[PlugSolver.MaxBones];

    /// <summary> While it glides: how much of it counts as in the socket it leaves and in the one it goes into, 0 to 1, and how far it is in the one it leaves, in metres. </summary>
    public float FromFull, ToFull, FromDepth;

    /// <summary> Its strokes in the socket it is in: how deep it is and how fast it goes in (below 0 out), in metres and metres a second; where the last stroke turned out and in,
    /// and the fastest of late; and for how long they have been followed, in seconds. </summary>
    public SocketState? StrokeIn;
    public float StrokeDepth, StrokeSpeed, StrokeLow, StrokeHigh, StrokeFast, StrokeFor;

    /// <summary> Which way the stroke goes now, the shallowest and deepest it has been since it last turned, and how long ago that was, in seconds. </summary>
    public bool StrokeGoesIn;
    public float StrokeRunLow, StrokeRunHigh, StrokeSinceTurn = float.MaxValue;

    /// <summary> Where the glide shows it as it began, 0 to 1, and how fast and how sharply that changed then, over the whole glide: 0 for one from rest, something else for one
    /// that turned back on its way. </summary>
    public float SwapStart, SwapPace, SwapBend;

    /// <summary> The socket it glided into: tight at first, it gives way as the plug goes deeper. How much of that is left, 0 to 1, the deepest it went there in metres, where its edge is
    /// along the chain (below 0 not known yet), how long since it glided there in seconds, and whether it gave way. </summary>
    public SocketState? BreakIn;
    public float BreakLeft, BreakDeepest, BreakAt = -1f, BreakSince;
    public bool BreakGave;

    /// <summary> The socket it glided out of while that was still tight for it: how much of that is left, 0 to 1, going with time, and where its edge is along the chain. </summary>
    public SocketState? WasTight;
    public float WasTightLeft, WasTightAt = -1f;
}

/// <summary> Going over to a picked socket of the same body: the plug stays where it is until a stroke is at its far end, then glides over, and the new one is tight at first. </summary>
internal sealed partial class LinkEngine
{
    /// <summary> How far apart two holes of one body may be for a plug to glide from one to the other, in metres on a body of usual size (both at the hips, never the mouth);
    /// and how strongly it has to be in the one it leaves. Otherwise it goes out and in again. </summary>
    public const float SwapNear = 0.2f, SwapLeast = 0.25f;

    /// <summary> How long it waits for the far end of a stroke at the most, and where nothing strokes, in seconds. </summary>
    public const float SwapWaitMost = 3f, SwapStill = 0.25f;

    /// <summary> How long the glide takes: a third of a stroke, between the first two; where nothing strokes, the third; and never longer than the fourth, in seconds.
    /// Nor quicker than it goes this far a second on a body of usual size, in metres: openings far apart take longer. </summary>
    public const float SwapQuickest = 0.22f, SwapSlowest = 0.5f, SwapStillFor = 0.7f, SwapLongest = 0.9f, SwapPace = 0.2f;

    /// <summary> A stroke shorter than this is none, in metres on a body of usual size; how long strokes are followed before they count, and how long after the last turn they
    /// still do, in seconds. </summary>
    public const float StrokeLeast = 0.012f, StrokeLearn = 0.5f, StrokeTurnWithin = 2.5f;

    /// <summary> A glide turns back only while it shows this little of the socket it goes into, or less; further on it ends there first. </summary>
    public const float SwapTurnsBefore = 0.85f;

    /// <summary> Near the far end of a stroke: within this share of it from its shallowest. And how much less strongly the socket it glides into has to hold it than the one it
    /// leaves for the glide to turn back. </summary>
    public const float SwapFarShare = 0.3f, SwapWorse = 0.2f;

    /// <summary> How soon where the strokes turned and how fast they went is forgotten where they stop, and how soon the speed follows, in seconds; and how fast a stroke has to go
    /// the other way to count as turned, in metres a second on a body of usual size. </summary>
    private const float StrokeForget = 6f, StrokeSmooth = 0.05f, StrokeTurns = 0.01f;

    /// <summary> Breaking in: how much less the new socket opens at first and how much thinner the plug is where it passes its edge, as shares; and how many times slower it opens. </summary>
    public const float BreakOpens = 0.45f, BreakSqueeze = 0.16f, BreakSlower = 4f;

    /// <summary> How much deeper than it has been there it has to go to break in all the way: this far on a body of usual size, in metres, or this many of its strokes, so the first
    /// one takes half; how long it takes at the most, and where nothing strokes, in seconds; and how little tightness is left when it gives way, and that body shivers for it. </summary>
    public const float BreakWorks = 0.07f, BreakStrokes = 2f, BreakLongest = 3f, BreakStillFor = 1.2f, BreakGives = 0.35f;

    /// <summary> How much of the glide shows, 0 (all in the socket it leaves) to 1 (all in the one it goes into): from where it began, at the pace and bend it had then, to all of
    /// it at rest, so nothing jumps, nor where it turned back. 1 while it glides from none. </summary>
    internal static float Glided(PlugState plug) => plug.SwapFrom == null ? 1f : Math.Clamp(GlideAt(plug, plug.SwapShare).Shown, 0f, 1f);

    /// <summary> The glide so far along it (0 to 1 of its time): how much shows, and how fast and how sharply that changes, over the whole glide. </summary>
    private static (float Shown, float Pace, float Bend) GlideAt(PlugState plug, float along)
    {
        var u = Math.Clamp(along, 0f, 1f);
        var (u2, u3) = (u * u, u * u * u);
        var (u4, u5) = (u3 * u, u3 * u2);
        var (p, m, a) = (plug.SwapStart, plug.SwapPace, plug.SwapBend);
        var shown = p * (1f - 10f * u3 + 15f * u4 - 6f * u5) + m * (u - 6f * u3 + 8f * u4 - 3f * u5) + a * (0.5f * u2 - 1.5f * u3 + 1.5f * u4 - 0.5f * u5) + (10f * u3 - 15f * u4 + 6f * u5);
        var pace = p * (-30f * u2 + 60f * u3 - 30f * u4) + m * (1f - 18f * u2 + 32f * u3 - 15f * u4) + a * (u - 4.5f * u2 + 6f * u3 - 2.5f * u4) + (30f * u2 - 60f * u3 + 30f * u4);
        var bend = p * (-60f * u + 180f * u2 - 120f * u3) + m * (-36f * u + 96f * u2 - 60f * u3) + a * (1f - 9f * u + 18f * u2 - 10f * u3) + (60f * u - 180f * u2 + 120f * u3);
        return (shown, pace, bend);
    }

    /// <summary> True while a plug strokes in a socket: it turned within <see cref="StrokeTurnWithin"/>, and its last stroke was long enough to count. </summary>
    private static bool Strokes(PlugState plug, SocketState socket)
        => ReferenceEquals(plug.StrokeIn, socket) && plug.StrokeFor >= StrokeLearn && plug.StrokeSinceTurn <= StrokeTurnWithin
           && plug.StrokeHigh - plug.StrokeLow >= StrokeLeast * (socket.Owner.Editor?.WorldPerModel ?? 1f);

    /// <summary> How tight a socket still is for the plug that broke into it, 0 to 1, also while it glides out of it again: it comes and goes as the glide shows that socket. </summary>
    internal static float Tightness(PlugState plug, SocketState socket)
    {
        var left = ReferenceEquals(plug.BreakIn, socket) ? plug.BreakLeft : ReferenceEquals(plug.WasTight, socket) ? plug.WasTightLeft : 0f;
        if (left <= 0f)
            return 0f;

        var share = ReferenceEquals(plug.Target, socket) ? Glided(plug) : ReferenceEquals(plug.SwapFrom, socket) ? 1f - Glided(plug) : 0f;
        return MathF.Min(left, 1f) * share;
    }

    /// <summary> Where the edge of a socket that is still tight is along the chain; below 0 where that is not known. </summary>
    private static float TightAt(PlugState plug, SocketState socket)
        => ReferenceEquals(plug.BreakIn, socket) ? plug.BreakAt : ReferenceEquals(plug.WasTight, socket) ? plug.WasTightAt : -1f;

    /// <summary> The socket a plug goes for this frame, given the one it would go for (<paramref name="best"/>): while a picked one waits for the far end of a stroke, or it glides
    /// there, the one it is in. At that end the glide begins. </summary>
    private SocketState? Swap(PlugState plug, SocketState? best, float dt)
    {
        if (plug.SwapFrom is { } leaving)
            return Gliding(plug, leaving, best);

        if (plug.Target is not { } from || best == null || ReferenceEquals(best, from) || !IsPicked(plug, best))
        {
            (plug.SwapTo, plug.SwapWaited, plug.SwapNoted, plug.SwapWeak) = (null, 0f, null, null);
            return best;
        }

        if (Glides(plug, from, best, out var apart) is not NoGlide.None and var why)
        {
            if (!ReferenceEquals(plug.SwapNoted, best))
                Note?.Invoke($"{plug.Owner.Label} \"{plug.Setup.Name}\" goes over from \"{from.Setup.Name}\" to \"{best.Setup.Name}\" out and in again: " + why switch
                {
                    NoGlide.TwoBodies => "they are on two bodies",
                    NoGlide.NotHips => "one of them is no hole at the hips",
                    NoGlide.HardlyIn => FormattableString.Invariant($"it is hardly in ({plug.Weight * 100f:0} %)"),
                    NoGlide.NotDrawn => "one of them is not drawn",
                    _ => FormattableString.Invariant($"they are {apart * 100f:0.0} cm apart"),
                });
            (plug.SwapTo, plug.SwapWaited, plug.SwapNoted) = (null, 0f, best);
            return best;
        }

        if (!ReferenceEquals(plug.SwapTo, best))
            (plug.SwapTo, plug.SwapWaited) = (best, 0f);
        plug.SwapWaited += float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;

        // Held in reach only a moment ago, it is not glided into yet.
        if (plug.PickHeld || !AtFarEnd(plug, from))
            return from;

        BeginGlide(plug, best);
        return best;
    }

    /// <summary> Why a plug does not glide between two sockets. </summary>
    private enum NoGlide : byte
    {
        None,
        TwoBodies,
        NotHips,
        HardlyIn,
        NotDrawn,
        FarApart,
    }

    /// <summary> Why a plug does not glide between two sockets, or None where it does: holes of one body near each other, the first with the plug well in it. And how far apart
    /// they are, in metres. </summary>
    private static NoGlide Glides(PlugState plug, SocketState from, SocketState to, out float apart)
    {
        apart = Vector3.Distance(from.WorldPos, to.WorldPos);
        if (!ReferenceEquals(from.Owner, to.Owner))
            return NoGlide.TwoBodies;
        if (from.Setup.Kind != SocketKind.Hole || to.Setup.Kind != SocketKind.Hole || TemplateOf(from) == PartTemplates.Mouth || TemplateOf(to) == PartTemplates.Mouth)
            return NoGlide.NotHips;
        // Its strength is what it had last frame: nothing there was solved yet this one.
        if (plug.Weight < SwapLeast || plug.Unseen)
            return NoGlide.HardlyIn;
        if (!from.Found || !to.Found)
            return NoGlide.NotDrawn;

        return apart <= SwapNear * (to.Owner.Editor?.WorldPerModel ?? 1f) ? NoGlide.None : NoGlide.FarApart;
    }

    /// <summary> True once the plug may glide out of the socket it is in: a stroke is near its far end, nothing strokes for a moment, or it has waited long enough. </summary>
    private static bool AtFarEnd(PlugState plug, SocketState from)
    {
        var waited = plug.SwapWaited;
        if (waited >= SwapWaitMost)
            return true;
        if (plug.Owner.Still || from.Owner.Still)
            return waited >= SwapStill;
        if (!ReferenceEquals(plug.StrokeIn, from) || plug.StrokeFor < StrokeLearn)
            return false;
        if (!Strokes(plug, from))
            return waited >= SwapStill;

        // Still on the way out (or resting at its end) near the far end: then the glide is halfway as the stroke turns. Past that it waits for the next one.
        var range = plug.StrokeHigh - plug.StrokeLow;
        var over = plug.StrokeDepth - plug.StrokeLow;
        return over <= SwapFarShare * range && !plug.StrokeGoesIn;
    }

    /// <summary> The glide begins: what the plug had in the socket it leaves is kept for that one, the socket it goes into is its own from now on, at the strength it had. </summary>
    private void BeginGlide(PlugState plug, SocketState to)
    {
        var from = plug.Target!;
        var size = from.Owner.Editor?.WorldPerModel ?? 1f;
        var range = plug.StrokeHigh - plug.StrokeLow;
        var stroking = !(plug.Owner.Still || from.Owner.Still) && Strokes(plug, from) && plug.StrokeFast > 1e-3f;

        // A stroke this long at this speed takes about this long, as one that goes to and fro evenly does.
        var period = stroking ? MathF.PI * range / plug.StrokeFast : 0f;
        var far = Vector3.Distance(from.WorldPos, to.WorldPos) / (SwapPace * size);
        plug.SwapFor = MathF.Min(MathF.Max(stroking ? Math.Clamp(period / 3f, SwapQuickest, SwapSlowest) : SwapStillFor, far), SwapLongest);
        Note?.Invoke(FormattableString.Invariant($"{plug.Owner.Label} \"{plug.Setup.Name}\" glides from {from.Owner.Label} \"{from.Setup.Name}\" into \"{to.Setup.Name}\" over {plug.SwapFor:0.00} s after {plug.SwapWaited:0.00} s, ")
            + (stroking ? FormattableString.Invariant($"at the far end of a stroke: {plug.StrokeDepth * 100f:0.0} cm in, the stroke {plug.StrokeLow * 100f:0.0} to {plug.StrokeHigh * 100f:0.0}") : "where nothing strokes"));

        plug.FlipSolvers();
        plug.SwapAim = OnBone(from);
        (plug.SwapRoomIn, plug.SwapRoomSkin, plug.SwapUnderCounts) = (plug.RoomIn, plug.RoomSkin, plug.UnderCounts);
        Array.Copy(plug.UnderSkin, plug.SwapUnder, plug.SwapUnder.Length);
        (plug.SwapSpringPos, plug.SwapSpringVel, plug.SwapSpringValid) = (plug.SpringPos, plug.SpringVel, plug.SpringValid);
        (plug.FromFull, plug.FromDepth, plug.ToFull) = (plug.DepthFraction, plug.Depth, plug.DepthFraction);
        (plug.LastTarget, plug.SinceLetGo) = (from, 0f);
        (plug.SwapFrom, plug.Target, plug.SwapShare, plug.SwapStart, plug.SwapPace, plug.SwapBend) = (from, to, 0f, 0f, 0f, 0f);
        (plug.RoomIn, plug.RoomSkin, plug.SpringValid) = (null, 0f, false);
        (plug.AwayFor, plug.Changing, plug.SwapTo, plug.SwapWaited) = (0f, false, null, 0f);

        // What is left of the tightness of the one it leaves stays with that one, so the plug does not get thicker all at once.
        if (ReferenceEquals(plug.BreakIn, from))
            (plug.WasTight, plug.WasTightLeft, plug.WasTightAt) = (from, plug.BreakLeft, plug.BreakAt);
        else if (!ReferenceEquals(plug.WasTight, from))
            (plug.WasTight, plug.WasTightLeft, plug.WasTightAt) = (null, 0f, -1f);
        (plug.BreakIn, plug.BreakLeft, plug.BreakDeepest, plug.BreakAt, plug.BreakSince, plug.BreakGave) = (to, 1f, -1f, -1f, 0f, false);
    }

    /// <summary> While it glides: it goes on, or back to the one it leaves where that one is picked again, or the other is out of reach or (once for a pick) holds it much worse.
    /// Kept out of that body, or not allowed in there any more, it goes for none: its strength goes while the glide runs on, so nothing jumps. </summary>
    private SocketState? Gliding(PlugState plug, SocketState leaving, SocketState? best)
    {
        // How strongly each of the two would hold it, as they were solved last frame.
        var (holdsInto, holdsLeaving) = (plug.Solver.Engage, plug.SwapSolver.Engage);
        var into = plug.Target;
        var weaker = holdsInto < holdsLeaving - SwapWorse && !ReferenceEquals(plug.SwapWeak, into);
        var back = ReferenceEquals(best, into) ? plug.PickHeld || weaker
            : ReferenceEquals(best, leaving) && !plug.PickHeld && holdsLeaving >= holdsInto - SwapWorse;
        if (back && Glided(plug) <= SwapTurnsBefore)
        {
            if (ReferenceEquals(best, into) && !plug.PickHeld)
                plug.SwapWeak = into;
            BackGlide(plug);
        }

        return plug.Target is { } now && (KeptOutOf(plug, now) || !now.Setup.Enabled || !now.Owner.TakesPart || !MayLink(plug.Owner, now.Owner)) ? null : plug.Target;
    }

    /// <summary> The glide turns back where it is: the socket it went into is the one it leaves now, and it goes on from where it shows, at the pace it had, slowing down and
    /// turning as smoothly as the glide itself. </summary>
    private static void BackGlide(PlugState plug)
    {
        var back = plug.SwapFrom!;
        var (shown, pace, bend) = GlideAt(plug, plug.SwapShare);
        (plug.SwapStart, plug.SwapPace, plug.SwapBend) = (1f - Math.Clamp(shown, 0f, 1f), -pace, -bend);
        plug.SwapAim = plug.Target is { } leaving ? OnBone(leaving) : plug.SwapAim;
        plug.FlipSolvers();
        (plug.RoomIn, plug.SwapRoomIn) = (plug.SwapRoomIn, plug.RoomIn);
        (plug.RoomSkin, plug.SwapRoomSkin) = (plug.SwapRoomSkin, plug.RoomSkin);
        (plug.UnderCounts, plug.SwapUnderCounts) = (plug.SwapUnderCounts, plug.UnderCounts);
        for (var i = 0; i < plug.SwapUnder.Length; i++)
            (plug.UnderSkin[i], plug.SwapUnder[i]) = (plug.SwapUnder[i], plug.UnderSkin[i]);
        (plug.SpringPos, plug.SwapSpringPos) = (plug.SwapSpringPos, plug.SpringPos);
        (plug.SpringVel, plug.SwapSpringVel) = (plug.SwapSpringVel, plug.SpringVel);
        (plug.SpringValid, plug.SwapSpringValid) = (plug.SwapSpringValid, plug.SpringValid);
        (plug.FromFull, plug.ToFull) = (plug.ToFull, plug.FromFull);
        plug.FromDepth = plug.SwapSolver.Depth * (plug.Owner.Editor?.WorldPerModel ?? 1f);
        (plug.SwapFrom, plug.Target, plug.SwapShare) = (plug.Target, back, 0f);
        (plug.SwapTo, plug.SwapWaited) = (null, 0f);
    }

    /// <summary> True for a socket let go of while the picked one of the same body was in this plug's reach a moment ago: it is not taken again at once then. </summary>
    private static bool PickedElsewhere(PlugState plug, SocketState socket)
    {
        if (IsPicked(plug, socket))
            return false;

        foreach (var (seen, _) in plug.Lately)
        {
            if (seen != null && ReferenceEquals(seen.Owner, socket.Owner) && IsPicked(plug, seen))
                return true;
        }

        return false;
    }

    /// <summary> A socket's spot against its bone, in the bone's own turn: as it is now. </summary>
    private static Vector3 OnBone(SocketState socket) => Vector3.Transform(socket.WorldPos - socket.BoneWorld, Quaternion.Conjugate(socket.WorldRot));

    /// <summary> The glide is over, or cannot go on: only the socket it is in counts from now on. </summary>
    private static void EndGlide(PlugState plug) => (plug.SwapFrom, plug.SwapShare, plug.SwapRoomIn) = (null, 0f, null);

    /// <summary> Nothing of a glide, a wait for one or a break-in carries over to whatever the plug takes next. </summary>
    private static void ForgetSwap(PlugState plug)
    {
        EndGlide(plug);
        (plug.SwapTo, plug.SwapWaited, plug.SwapWeak, plug.BreakIn, plug.BreakAt) = (null, 0f, null, null, -1f);
        (plug.WasTight, plug.WasTightLeft, plug.WasTightAt) = (null, 0f, -1f);
    }

    /// <summary> While it glides, before the socket it goes into is solved: the one it leaves, as though it were still in it. Where that cannot be had this frame its last solve stays. </summary>
    private void SolveLeaving(PlugState plug, ReadOnlySpan<Xform> rest, in PlugSettings settings, float dt)
    {
        if (plug.SwapFrom is not { Found: true, Owner.Ready: true } from || plug.Owner.Editor is not { } editor)
            return;

        var solver = plug.SwapSolver;
        var spot = from.BoneWorld + Vector3.Transform(plug.SwapAim, from.WorldRot);
        var aim = Sprung(plug, editor.ToModel(float.IsFinite(spot.X + spot.Y + spot.Z) ? spot : from.WorldPos), dt, ref plug.SwapSpringPos, ref plug.SwapSpringVel, ref plug.SwapSpringValid,
            solver.Length, plug.FromFull);
        var target = TargetFor(plug, from, aim, inside: true);
        (target.WasIn, target.Held) = (Math.Clamp(plug.FromFull * plug.Weight, 0f, 1f), HeldIn(plug));
        if (!SolveInside(plug, from, rest, target, settings, dt, leaving: true))
            return;

        solver.EaseThin(true, dt);
        plug.FromFull = ShareOfFull(from, solver);
        plug.FromDepth = solver.Depth * editor.WorldPerModel;
    }

    /// <summary> At the end of a step with the plug in a socket: its strokes there, by how deep it is (metres). </summary>
    private static void FollowStroke(PlugState plug, SocketState socket, float depth, float dt)
    {
        if (!float.IsFinite(depth))
            return;

        // Gliding over, the same strokes go on in the other socket: only where their depth counts from is another.
        if (plug.StrokeIn != null && !ReferenceEquals(plug.StrokeIn, socket) && ReferenceEquals(plug.StrokeIn, plug.SwapFrom) && float.IsFinite(plug.StrokeDepth))
        {
            var off = depth - plug.StrokeDepth;
            (plug.StrokeIn, plug.StrokeDepth) = (socket, depth);
            (plug.StrokeLow, plug.StrokeHigh) = (plug.StrokeLow + off, plug.StrokeHigh + off);
            (plug.StrokeRunLow, plug.StrokeRunHigh) = (plug.StrokeRunLow + off, plug.StrokeRunHigh + off);
            return;
        }

        if (!ReferenceEquals(plug.StrokeIn, socket) || !float.IsFinite(plug.StrokeDepth))
        {
            (plug.StrokeIn, plug.StrokeDepth, plug.StrokeSpeed, plug.StrokeLow, plug.StrokeHigh, plug.StrokeFast, plug.StrokeFor) = (socket, depth, 0f, depth, depth, 0f, 0f);
            (plug.StrokeGoesIn, plug.StrokeRunLow, plug.StrokeRunHigh, plug.StrokeSinceTurn) = (false, depth, depth, float.MaxValue);
            return;
        }

        if (!(dt > 0f))
            return;

        plug.StrokeSpeed += ((depth - plug.StrokeDepth) / dt - plug.StrokeSpeed) * (1f - MathF.Exp(-dt / StrokeSmooth));
        plug.StrokeSinceTurn = plug.StrokeSinceTurn < float.MaxValue ? plug.StrokeSinceTurn + dt : float.MaxValue;

        // Turned the other way: the stroke it ends went as far as it did since it last turned.
        var turns = StrokeTurns * (socket.Owner.Editor?.WorldPerModel ?? 1f);
        if (plug.StrokeGoesIn ? plug.StrokeSpeed < -turns : plug.StrokeSpeed > turns)
        {
            if (plug.StrokeGoesIn)
                (plug.StrokeHigh, plug.StrokeRunLow) = (plug.StrokeRunHigh, depth);
            else
                (plug.StrokeLow, plug.StrokeRunHigh) = (plug.StrokeRunLow, depth);
            (plug.StrokeGoesIn, plug.StrokeSinceTurn) = (!plug.StrokeGoesIn, 0f);
        }

        (plug.StrokeRunLow, plug.StrokeRunHigh) = (MathF.Min(plug.StrokeRunLow, depth), MathF.Max(plug.StrokeRunHigh, depth));
        var forget = 1f - MathF.Exp(-dt / StrokeForget);
        plug.StrokeLow = depth < plug.StrokeLow ? depth : plug.StrokeLow + (depth - plug.StrokeLow) * forget;
        plug.StrokeHigh = depth > plug.StrokeHigh ? depth : plug.StrokeHigh + (depth - plug.StrokeHigh) * forget;
        var fast = MathF.Abs(plug.StrokeSpeed);
        plug.StrokeFast = fast > plug.StrokeFast ? fast : plug.StrokeFast + (fast - plug.StrokeFast) * forget;
        (plug.StrokeDepth, plug.StrokeFor) = (depth, plug.StrokeFor + dt);
    }

    /// <summary> After the plug was solved in the socket it glided into: each time it goes deeper there than it has been, some of the tightness gives, and the rest with time. </summary>
    private void BreakingIn(PlugState plug, SocketState socket, float depth, float dt)
    {
        if (!ReferenceEquals(plug.BreakIn, socket))
        {
            // Turned back out of it, it stays as tight as it was until the glide is over, however deep the plug goes there meanwhile.
            if (ReferenceEquals(plug.BreakIn, plug.SwapFrom))
                (plug.BreakAt, plug.BreakDeepest) = (plug.SwapSolver.EntranceAt, MathF.Max(plug.BreakDeepest, plug.FromDepth));
            else
                (plug.BreakIn, plug.BreakAt) = (null, -1f);
            return;
        }

        var size = socket.Owner.Editor?.WorldPerModel ?? 1f;
        var works = MathF.Max(BreakWorks * size, BreakStrokes * (plug.StrokeHigh - plug.StrokeLow));
        if (plug.BreakDeepest < 0f)
            plug.BreakDeepest = depth;
        else if (depth > plug.BreakDeepest)
            (plug.BreakLeft, plug.BreakDeepest) = (plug.BreakLeft - (depth - plug.BreakDeepest) / works, depth);

        var still = plug.Owner.Still || socket.Owner.Still || (plug.StrokeFor >= StrokeLearn && !Strokes(plug, socket));
        plug.BreakLeft -= (float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f) / (still ? BreakStillFor : BreakLongest);
        plug.BreakSince += float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        plug.BreakAt = plug.Solver.EntranceAt;
        if (!plug.BreakGave && plug.BreakLeft <= BreakGives)
        {
            // It gives way: the body it goes into shivers for it, as for a deep stroke.
            plug.BreakGave = true;
            var react = socket.Owner.React;
            if (socket.Owner.Setup.Reacts && !socket.Owner.Waits && react.SinceShiver > ShiversApart)
                (react.Shiver, react.ShiverTime, react.SinceShiver) = (0.6f, 0f, 0f);
            Note?.Invoke(FormattableString.Invariant($"{plug.Owner.Label} \"{plug.Setup.Name}\" breaks into {socket.Owner.Label} \"{socket.Setup.Name}\" {plug.BreakSince:0.00} s after it glided there, {depth * 100f:0.0} cm in"));
        }

        if (plug.BreakLeft <= 0f)
            (plug.BreakIn, plug.BreakAt) = (null, -1f);
    }

    /// <summary> What was left of the tightness of a socket it glided out of goes with time. </summary>
    private static void Loosen(PlugState plug, float dt)
    {
        if (plug.WasTight is not { } was)
            return;

        plug.WasTightLeft -= (float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f) / BreakStillFor;
        if (ReferenceEquals(was, plug.Target))
            plug.WasTightAt = plug.Solver.EntranceAt;
        else if (ReferenceEquals(was, plug.SwapFrom))
            plug.WasTightAt = plug.SwapSolver.EntranceAt;
        if (plug.WasTightLeft <= 0f)
            (plug.WasTight, plug.WasTightLeft, plug.WasTightAt) = (null, 0f, -1f);
    }
}
