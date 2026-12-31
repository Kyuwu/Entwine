using System;
using System.Numerics;

namespace Entwine.Cum;

/// <summary> Drool: what runs out of a mouth down the face. A small bead runs down the skin from a corner of the mouth
/// and lays one smooth strand behind it; under the jaw it stops, and a thin drip may hang from it there. </summary>
internal sealed partial class CumSim
{
    /// <summary> Drool comes out this far along the lip, 1 being the corner: just past it, on the skin beside the mouth. </summary>
    public const float CornerFrom = 1.06f, CornerTo = 1.16f;

    /// <summary> How long drool that goes all the way runs, in <see cref="RunFor"/>s: to the jaw on any face, where it stops. </summary>
    public const float ToTheJaw = 2.4f;

    /// <summary> A strand's points lie this far apart (m), and it has this many at the most. </summary>
    public const float StrandStep = 0.004f;
    public const int StrandPoints = RopePoints;

    /// <summary> A strand's radius as a share of its bead's, how thin it is where it began against its end, and how wide a bead gets fed more (m, times thickness). </summary>
    public const float StrandShare = 0.5f, StrandThin = 0.6f, BeadWidest = 0.0036f;

    /// <summary> More drool coming out this near where a strand begins runs down that strand: anywhere by the same corner. </summary>
    public const float StrandJoins = 0.01f;

    /// <summary> Skin facing down more than this (its normal's y) is the underside of the jaw: drool stops there and hangs.
    /// Well past how far down the skin under a lower lip faces. </summary>
    public const float HangsFrom = -0.65f;

    /// <summary> Drool that stopped short of the jaw drips only this far from the lip at least (m, on a mouth of usual size);
    /// after pulling out it may drip for this long past when the mouth begins to swallow (s). </summary>
    public const float DroolFrom = 0.022f, DroolDripsFor = 6f;

    /// <summary> A bead of drool moves on to the next skin point once it is this far from its own (m). </summary>
    public const float DroolHop = 0.0025f;

    // Why a bead of drool stopped, for the log.
    private const byte StoppedInTime = 0, StoppedNoSkin = 1, StoppedAtJaw = 2, StoppedFull = 3, StoppedNoStrand = 4;

    /// <summary> Once for a bead that stopped: how far it ran and why, in the log. </summary>
    private void TellDrool(ref Blob blob)
    {
        blob.Told = true;
        if (Note == null)
            return;

        var points = StrandOf(in blob, out var r) ? ropes[r].Count : 0;
        var why = blob.Why switch
        {
            StoppedNoSkin => "skin it does not stay on", StoppedAtJaw => "under the jaw, where it hangs", StoppedFull => "as long as a strand gets", StoppedNoStrand => "its strand is gone",
            _ => "its time was up",
        };
        Note($"cum: drool on {Name(blob.Anchor.Body)} stopped after {MathF.Max(points - 1, 0) * StrandStep * 100f:F1} cm ({why}), facing {blob.Normal.Y:F2} up");
    }

    /// <summary> The strand a bead lays, while that rope is still its own. </summary>
    private bool StrandOf(in Blob blob, out int r)
    {
        r = blob.Strand - 1;
        return r >= 0 && ropes[r].On && ropes[r].Kind == RopeKind.Drool && ropes[r].Born == blob.StrandBorn;
    }

    /// <summary> The bead at the end of a strand, while it still lies there. </summary>
    private bool HeadOf(in Rope rope, int r, out int k)
    {
        k = rope.Head - 1;
        return k >= 0 && blobs[k].Stage == BlobStage.Skin && blobs[k].Landed == rope.HeadLanded && blobs[k].Strand == r + 1;
    }

    /// <summary> A bead by a mouth starts to run for <paramref name="runs"/> times the usual while, with a strand behind it.
    /// Without a tube left for one it stays a bead where it is. </summary>
    private void StartStrand(int k, int b, float runs)
    {
        ref var blob = ref blobs[k];
        var r = NewRope(blob.Look, 2, RopeKind.Drool);
        if (r < 0 || !Place(b, blob.Anchor, out var at, out var n))
        {
            if (r >= 0)
                EndRope(r);
            return;
        }

        ref var rope = ref ropes[r];
        rope.Owner = rope.Shooter = blob.Shooter;
        rope.Of = blob.Of;
        rope.Thick = LookAt(blob.Look).Thick;
        rope.Stays = blob.Stays;
        rope.Ends = blob.Ends;
        rope.Spacing = StrandStep;
        rope.Count = 2;
        (rope.Head, rope.HeadLanded) = (k + 1, blob.Landed);
        (blob.Strand, blob.StrandBorn) = ((short)(r + 1), rope.Born);
        blob.RunUntil = Now + RunFor * runs;
        blob.Ran = 0f;
        for (var i = 0; i < 2; i++)
            StrandPoint(ref points[r * RopePoints + i], in blob, at, n);
        Taper(r, in blob);
        Note?.Invoke($"cum: drool starts on {Name(blob.Anchor.Body)}, to run {RunFor * runs:F1} s, facing {n.Y:F2} up");
    }

    /// <summary> A strand's point where its bead is now, lying on the skin there. </summary>
    private static void StrandPoint(ref RopePoint p, in Blob blob, Vector3 at, Vector3 n)
    {
        var lift = 0.5f * StrandShare * blob.Wide;
        p.State = PointState.Pinned;
        p.Anchor = blob.Anchor;
        p.Anchor.Local.Y += lift;
        p.At = p.Prev = at + n * lift;
        p.Normal = n;
        p.Clear = true;
    }

    /// <summary> Thin where it began, as wide as half its bead at its end: a strand thins as it draws out. </summary>
    private void Taper(int r, in Blob blob)
    {
        var count = ropes[r].Count;
        for (var i = 0; i < count; i++)
            points[r * RopePoints + i].Radius = StrandShare * blob.Wide * (StrandThin + (1f - StrandThin) * i / (count - 1));
    }

    /// <summary> Once a frame for a bead that ran: its strand's end goes with it, and a new point is left behind every step. </summary>
    private void LayStrand(ref Blob blob, Vector3 at, Vector3 n)
    {
        if (!StrandOf(in blob, out var r))
        {
            (blob.RunUntil, blob.Why) = (0, StoppedNoStrand);
            return;
        }

        ref var rope = ref ropes[r];
        var first = r * RopePoints;
        StrandPoint(ref points[first + rope.Count - 1], in blob, at, n);
        if (blob.Ran >= StrandStep)
        {
            blob.Ran = 0f;
            if (rope.Count >= StrandPoints)
            {
                (blob.RunUntil, blob.Why) = (0, StoppedFull);
            }
            else
            {
                points[first + rope.Count] = points[first + rope.Count - 1];
                rope.Count++;
            }
        }

        Taper(r, in blob);

        // Round the jaw to its underside: no further. It hangs there, and may drip.
        if (n.Y < HangsFrom)
            (blob.RunUntil, blob.Hangs, blob.Why) = (0, true, StoppedAtJaw);
    }

    /// <summary> More drool where a strand of this body already begins: its bead grows a little and runs on. False for none there. </summary>
    private bool FeedStrand(ulong body, int look, Vector3 at, float runs, float thick, float stays, in Givers of)
    {
        for (var r = 0; r < ropes.Length; r++)
        {
            ref var rope = ref ropes[r];
            if (!rope.On || rope.Kind != RopeKind.Drool || rope.Owner != body || rope.Look != look || !HeadOf(in rope, r, out var k)
                || Vector3.DistanceSquared(points[r * RopePoints].At, at) > StrandJoins * StrandJoins)
                continue;

            ref var blob = ref blobs[k];
            blob.Of = rope.Of = With(blob.Of, of);
            blob.Wide = MathF.Max(blob.Wide, MathF.Min(blob.Wide * 1.12f, BeadWidest * thick));
            blob.Ends = rope.Ends = Now + stays;
            if (!blob.Hangs && rope.Count < StrandPoints)
                (blob.RunUntil, blob.Why, blob.Told) = (Math.Max(blob.RunUntil, Now + RunFor * runs), StoppedInTime, false);
            Taper(r, in blob);
            return true;
        }

        return false;
    }

    /// <summary> The bead of this body's drool a drip hangs from: the lowest that hangs under the jaw, else the lowest that has stopped
    /// at least <paramref name="least"/> from the lip. -1 for none. </summary>
    private int DroolEnd(ulong body, Vector3 lip, float least)
    {
        var (best, low, hangs) = (-1, float.MaxValue, false);
        for (var k = 0; k < blobs.Length; k++)
        {
            ref var blob = ref blobs[k];
            if (blob.Stage != BlobStage.Skin || !blob.Fine || !blob.Placed || blob.Shooter != body || blob.Anchor.Body != body || Now < blob.RunUntil
                || !StrandOf(in blob, out var r) || ropes[r].Count < 4 || Now > blob.Ends - ShrinkFor
                || (!blob.Hangs && Vector3.DistanceSquared(blob.At, lip) < least * least))
                continue;

            if ((blob.Hangs && !hangs) || (blob.Hangs == hangs && blob.At.Y < low))
                (best, low, hangs) = (k, blob.At.Y, blob.Hangs);
        }

        return best;
    }

    /// <summary> Where a drip that hangs from a bead of drool is held now; false once the bead is gone. </summary>
    private bool DroolHolds(in Rope rope, out Vector3 at)
    {
        ref var blob = ref blobs[rope.Head - 1];
        at = rope.From;
        if (blob.Stage != BlobStage.Skin || blob.Landed != rope.HeadLanded)
            return false;

        if (blob.Placed)
            at = blob.At + blob.Normal * 0.0005f;
        return true;
    }

    /// <summary> The drip at a body's penis tip ends without a drop: its tip went into an opening, where nothing may hang or fall from it. </summary>
    public void StopTipDrip(ulong owner)
    {
        for (var r = 0; r < ropes.Length; r++)
        {
            if (ropes[r].On && ropes[r].Kind == RopeKind.Drip && ropes[r].Owner == owner && ropes[r].Socket < 0)
                EndRope(r);
        }
    }
}
