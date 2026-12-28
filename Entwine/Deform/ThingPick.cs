using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> A thing under the mouse: the spot a pad shows on, whether it is for feet, and for either side its own spot there and why that limb does not get to it (null where it does).
/// With both limbs: which side's the spot is for, and the second one's own spot. </summary>
internal struct ThingHit
{
    public bool Found, InReach, Feet;
    public WorldSpot Spot, RightSpot, LeftSpot;
    public string? RightWhy, LeftWhy;

    /// <summary> The point on the thing that was meant, before either limb had to give up any of the way to it. </summary>
    public Vector3 Aimed;
    public bool Both, PointRight, HasTwin;
    public WorldSpot Twin;
    public string? TwinWhy;
}

/// <summary> Where a limb being dragged goes: its spot, why it does not get there (null where it does), and the second limb's where that comes along. </summary>
internal struct ThingDrag
{
    public WorldSpot Spot, Twin;
    public string? Why;
    public bool Along;
}

/// <summary> Which limb of the user's a thing under the mouse is for, and where on it that limb goes. The ray is handed in and nothing here knows the game or a window, so checks can ask
/// it over saved bodies as the mouse does. </summary>
internal sealed class ThingPick(WorldProbe.Ray ray)
{
    /// <summary> The words for a spot with something between the body and it. </summary>
    public const string InTheWay = "something is in the way";

    /// <summary> How far beyond the user's own body the ray looks, in metres: what lies further shows nothing and takes no click. </summary>
    public const float Near = 2.5f;

    /// <summary> A body as the ray sees it, for a leg 0.8 m long: how thick legs, arms, trunk and head are, in metres, and how long the trunk and the head are, as shares of the leg. </summary>
    private const float LegThick = 0.08f, ArmThick = 0.06f, TrunkThick = 0.17f, HeadThick = 0.12f, TrunkShare = 0.6f, HeadShare = 0.35f, UsualLeg = 0.8f;

    /// <summary> How far from where the mouse points a limb is put at the most for what it does not reach, how far past the first spot it gets to, and how much further each of a few more
    /// tries goes where the thing is not there, in metres; and how many spots on the way are asked first. </summary>
    private const float NearerMost = 0.6f, NearerPast = 0.015f, NearerStep = 0.03f;
    private const int NearerTries = 10;

    /// <summary> A mouse that moves no more than this over a thing, in metres, stays where it is: what was found for it is kept as long as the limb gets there, with this much more room. </summary>
    private const float SameSpot = 0.006f, KeptRoom = 1.005f;

    /// <summary> That holds while the body has moved no further than this, in metres, and turned by no more than about 2.5 degrees. </summary>
    private const float StoodMost = 0.02f, TurnedLeast = 0.99976f;

    /// <summary> The other limb goes instead of the button's own where that has to give up so much more of the way to the mouse, in metres. </summary>
    private const float GivesUpMore = 0.08f;

    /// <summary> Up to this much of its facing up a surface stands upright, and from this much something lies flat enough to put a hand on top. </summary>
    private const float Upright = 0.5f, FlatTop = 0.8f;

    /// <summary> How far over a spot on the front of something its top may be for that to be meant, in metres on a usual body: for hands and for feet; how high a top may be at all, in legs
    /// over the soles; how far in from the front it is looked for; and how much room there has to be over it. </summary>
    private const float TopForHand = 0.5f, TopForFoot = 0.25f, TopHighest = 1.25f, TopIn = 0.1f, TopRoom = 0.06f;

    /// <summary> For a wall behind something flat: how high over it a head bowing there is, and how far past the spot it may be, in metres on a usual body. </summary>
    private const float HeadOver = 0.55f, HeadPast = 0.45f;

    /// <summary> How much room the fingers want before them, in palm lengths; and how near two hands or two feet may be put, in the same. </summary>
    private const float FingersLong = 1.4f, HandsApart = 1.3f, FeetApart = 0.6f;

    /// <summary> A thing this far before a spot, in metres, is in the way of the limb that goes there. </summary>
    private const float WayBefore = 0.1f;

    /// <summary> Dragged past its reach a limb slides on along what it is on, not onto something else: facing at least as much the same way, and no further off its plane, in metres. </summary>
    private const float SameFacing = 0.85f, SamePlane = 0.1f;

    /// <summary> The user's own body, and every body that is seen: a ray does not go through those. </summary>
    public Member? Own;
    public readonly List<Member> Bodies = [];

    /// <summary> The two limbs a spot is for, hands or feet; and with Auto the two feet beside the hands. </summary>
    public HandState? Right, Left, RightFoot, LeftFoot;
    public bool Feet;

    /// <summary> The spot of a thing the ray meets near the user, before any body; false where there is none. <paramref name="blocked"/>: how far along the ray the nearest body is.
    /// With <paramref name="past"/> the user's own body is looked past: a limb in the hand goes across it. </summary>
    public bool Find(Vector3 from, Vector3 way, bool past, out WorldSpot spot, out float blocked)
    {
        blocked = Blocked(from, way, past);
        spot = default;
        if (Own == null)
            return false;

        var far = Vector3.Distance(from, MiddleOf(Own)) + Near;
        var reach = float.IsFinite(far) ? MathF.Min(WorldProbe.Reach, far) : WorldProbe.Reach;
        return WorldProbe.Find(ray, from, way, out spot, reach) == null && spot.Distance < blocked;
    }

    /// <summary> How far along a ray the nearest body is, as legs, arms, trunk and head stand; endless where it meets none. The game's ray goes through bodies. The user's own body
    /// counts by its trunk and head only, so a limb of its own can still be put beside it. </summary>
    private float Blocked(Vector3 from, Vector3 way, bool past)
    {
        var nearest = float.PositiveInfinity;
        foreach (var body in Bodies)
        {
            var own = ReferenceEquals(body, Own);
            if ((own && past) || !Trunk(body, out var low, out var top, out var tip, out var size))
                continue;

            foreach (var limb in body.Limbs)
            {
                if (!own && limb.Found && (limb.Foot || limb.Standard))
                    Meets(limb.ShoulderWorld, limb.ShownGripWorld, (limb.Foot ? LegThick : ArmThick) * size);
            }

            Meets(low, top, TrunkThick * size);
            Meets(top, tip, HeadThick * size);
        }

        return nearest;

        void Meets(Vector3 a, Vector3 b, float radius)
        {
            if (WorldProbe.Passes(from, way, a, b, radius, out var along) && along < nearest)
                nearest = along;
        }
    }

    /// <summary> A body's trunk from its hips to its shoulders, and on along it to the top of its head; how large it is beside a usual one. </summary>
    internal static bool Trunk(Member body, out Vector3 low, out Vector3 top, out Vector3 tip, out float size)
    {
        var (hips, hipCount, shoulders, shoulderCount, leg) = (Vector3.Zero, 0, Vector3.Zero, 0, 0f);
        foreach (var limb in body.Limbs)
        {
            if (limb.Found && limb.Foot)
                (hips, hipCount, leg) = (hips + limb.ShoulderWorld, hipCount + 1, MathF.Max(leg, limb.ReachWorld));
            else if (limb.Found && limb.Standard)
                (shoulders, shoulderCount) = (shoulders + limb.ShoulderWorld, shoulderCount + 1);
        }

        size = SizeFor(hipCount > 0 ? leg : 0f);
        (low, top, tip) = (default, default, default);
        if (hipCount == 0 && shoulderCount == 0)
            return false;

        var length = TrunkShare * UsualLeg * size;
        top = shoulderCount > 0 ? shoulders / shoulderCount : hips / hipCount + Vector3.UnitY * length;
        low = hipCount > 0 ? hips / hipCount : top - Vector3.UnitY * length;

        // Bowed or lying, the head goes on where the trunk points.
        var along = top - low;
        tip = top + (along.LengthSquared() > 1e-4f ? Vector3.Normalize(along) : Vector3.UnitY) * (HeadShare * UsualLeg * size);
        return true;
    }

    /// <summary> How high the top of a body's head is over its shoulders, and a hand above it, in the world; endless with no shoulder found. </summary>
    public static float OverHead(Member body)
    {
        var (shoulders, count, leg) = (0f, 0, 0f);
        foreach (var limb in body.Limbs)
        {
            if (limb.Found && limb.Standard)
                (shoulders, count) = (shoulders + limb.ShoulderWorld.Y, count + 1);
            else if (limb.Found && limb.Foot)
                leg = MathF.Max(leg, limb.ReachWorld);
        }

        return count > 0 ? shoulders / count + (HeadShare + 0.15f) * UsualLeg * SizeFor(leg) : float.PositiveInfinity;
    }

    private static float SizeFor(float leg) => Math.Clamp((leg > 0f ? leg : UsualLeg) / UsualLeg, 0.4f, 1.5f);

    /// <summary> The middle of where a body's limbs come from, in the world; not a number with none found. </summary>
    public static Vector3 MiddleOf(Member body)
    {
        var (sum, count) = (Vector3.Zero, 0);
        foreach (var limb in body.Limbs)
        {
            if (limb.Found)
                (sum, count) = (sum + limb.ShoulderWorld, count + 1);
        }

        return count > 0 ? sum / count : new Vector3(float.NaN);
    }

    /// <summary> How high the user's lower sole is and how long the longer leg is, in the world. </summary>
    private bool Ground(out float soles, out float leg)
    {
        (soles, leg) = (float.PositiveInfinity, 0f);
        foreach (var foot in Own!.Feet)
        {
            if (foot.Found)
                (soles, leg) = (MathF.Min(soles, foot.ShownGripWorld.Y), MathF.Max(leg, foot.ReachWorld));
        }

        return leg > 0f && float.IsFinite(soles);
    }

    /// <summary> What a spot under the mouse comes to: which limbs it is for, each one's own place on it, and with <paramref name="both"/> the second one's. </summary>
    public ThingHit Aim(WorldSpot spot, bool both)
    {
        if (Own == null)
            return default;

        // The front of a bench means its seat.
        if (OntoTop(spot, Feet ? TopForFoot : TopForHand, out var top) && AnyOn(top))
            spot = top;

        ChooseLimbs(spot);
        both &= Right != null && Left != null;
        if (!Feet)
            spot = WithWall(spot);

        // With both the other limb goes along, so what that is on now does not count.
        var hit = new ThingHit { Found = true, Feet = Feet, Spot = spot, RightSpot = spot, LeftSpot = spot, Aimed = spot.Point };
        hit.RightWhy = OwnSpot(Right, ref hit.RightSpot, both, Vector3.Zero, null);
        hit.LeftWhy = OwnSpot(Left, ref hit.LeftSpot, both, Vector3.Zero, null);
        var (right, left) = (hit.RightWhy == null, hit.LeftWhy == null);
        var (ofRight, ofLeft) = (Vector3.DistanceSquared(hit.RightSpot.Point, spot.Point), Vector3.DistanceSquared(hit.LeftSpot.Point, spot.Point));
        if (!both)
        {
            // The one that has the least to give up says where the pad shows.
            hit.InReach = right || left;
            if (hit.InReach)
                hit.Spot = right && (!left || ofRight <= ofLeft) ? hit.RightSpot : hit.LeftSpot;
            return hit;
        }

        // The limb on the spot's own side first, the other where only that one gets there.
        (hit.Both, hit.PointRight) = (true, WorldProbe.RightOf(spot.Point, LinkEngine.RootStands(Right!), LinkEngine.RootStands(Left!)));
        if (right != left)
            hit.PointRight = right;
        (hit.InReach, hit.Spot) = (right || left, hit.PointRight ? hit.RightSpot : hit.LeftSpot);
        hit.HasTwin = Second(hit.Spot, hit.PointRight ? Left! : Right!, LinkEngine.RootStands(Right!), LinkEngine.RootStands(Left!), hit.PointRight, out hit.Twin, out hit.TwinWhy);
        return hit;
    }

    /// <summary> Which side's limb a press takes: the button's; or the other one, while it has nothing to do, where only that one gets there, or that one much nearer to it, or only that one
    /// without the whole body going after it or the legs crossing. </summary>
    public bool TakesRight(in ThingHit hit, bool right)
    {
        var (its, others) = right ? (hit.RightWhy, hit.LeftWhy) : (hit.LeftWhy, hit.RightWhy);
        var (one, two) = right ? (Right, Left) : (Left, Right);
        if (others != null || two is not { Asked: null, Act: null or { Phase: ActPhase.Return } })
            return right;

        var (ofOne, ofTwo) = right ? (hit.RightSpot, hit.LeftSpot) : (hit.LeftSpot, hit.RightSpot);
        var (oneOff, twoOff) = (Vector3.Distance(ofOne.Point, hit.Aimed), Vector3.Distance(ofTwo.Point, hit.Aimed));
        var better = its != null || oneOff > twoOff + GivesUpMore || (!Plain(one, ofOne) && Plain(two, ofTwo) && twoOff < oneOff + GivesUpMore);
        return better ? !right : right;
    }

    /// <summary> True where a hand gets to a spot with no more than the back leaning, or a foot without going across the other leg: the easier one goes first. </summary>
    private static bool Plain(HandState? limb, in WorldSpot spot)
        => limb != null && (limb.Foot ? !LinkEngine.PastOtherFoot(limb, spot.Point) : LinkEngine.ThingWhyNot(limb, spot.Point, spot.Normal, 1f, body: false, wall: spot.Wall) == null);

    /// <summary> True where any limb the user's setting allows gets to a spot. </summary>
    private bool AnyOn(in WorldSpot spot)
        => OneOn(Right, Left, spot) || OneOn(RightFoot, LeftFoot, spot);

    /// <summary> With Auto: a foot for a spot low near the feet, a hand from about hip height up, and in between a hand; a foot there only where it gets to the spot itself and no hand gets
    /// near it. One that sits or lies has its hands down there: they go first. </summary>
    private void ChooseLimbs(in WorldSpot spot)
    {
        if ((RightFoot == null && LeftFoot == null) || !Ground(out var soles, out var leg))
            return;

        var foot = WorldProbe.FootOrHand(spot.Point.Y - soles, leg) switch
        {
            // Low down with neither it is the foot that says why.
            > 0 => (Stands(spot.Point.Y, leg) && ByTheFeet(spot) && OneOn(RightFoot, LeftFoot, spot)) || !OneOn(Right, Left, spot),
            < 0 => false,
            _ => (Why(RightFoot, spot) == null || Why(LeftFoot, spot) == null) && OnlyFar(spot) && !OneOn(Right, Left, spot),
        };

        if (foot)
            (Right, Left, Feet) = (RightFoot, LeftFoot, true);
    }

    /// <summary> True for a spot nearer to a foot than to every hand that is down on something low already: with a palm on the floor what is beside that is for a hand, what is by the feet or
    /// behind them for a foot. Always true with no hand down. </summary>
    private bool ByTheFeet(in WorldSpot spot)
    {
        var (foot, hand) = (float.PositiveInfinity, float.PositiveInfinity);
        foreach (var limb in Own!.Limbs)
        {
            if (!limb.Found)
                continue;

            if (limb.Foot)
                foot = MathF.Min(foot, Vector3.DistanceSquared(limb.ShownGripWorld, spot.Point));
            else if (limb.Standard && LinkEngine.OnThing(limb) is { } on && MathF.Abs(on.Point.Y - spot.Point.Y) < LowBeside)
                hand = MathF.Min(hand, Vector3.DistanceSquared(on.Point, spot.Point));
        }

        return foot <= hand;
    }

    /// <summary> A hand on something this near in height to a spot, in metres, is down there with it. </summary>
    private const float LowBeside = 0.3f;

    /// <summary> True with the user's hips well over a spot as it stands, however low it went for its hands since: standing, a foot is what goes there. </summary>
    private bool Stands(float height, float leg)
    {
        var (hips, count) = (0f, 0);
        foreach (var foot in Own!.Feet)
        {
            if (foot.Found)
                (hips, count) = (hips + Own.Unmoved(foot.ShoulderPlain).Y, count + 1);
        }

        return count > 0 && hips / count - height >= 0.6f * leg;
    }

    /// <summary> True where one of two limbs gets to a spot, or to one a little nearer on the same thing. </summary>
    private bool OneOn(HandState? right, HandState? left, in WorldSpot spot)
    {
        var (ofRight, ofLeft) = (spot, spot);
        return OwnSpot(right, ref ofRight, alone: !Feet, Vector3.Zero, null) == null || OwnSpot(left, ref ofLeft, alone: !Feet, Vector3.Zero, null) == null;
    }

    /// <summary> True where no more than the distance, or how an arm goes, keeps both hands off a spot: one that is busy or has something in its way is no reason for a foot. </summary>
    private bool OnlyFar(in WorldSpot spot) => Far(Right, spot) && Far(Left, spot);

    private static bool Far(HandState? hand, in WorldSpot spot) => hand == null || Slides(Why(hand, spot, alone: true));

    /// <summary> Why a limb does not get to a spot on a thing, in the engine's words; null where it does. </summary>
    private static string? Why(HandState? limb, in WorldSpot spot, bool alone = false, float room = 1f)
        => limb == null ? "no hand for it" : LinkEngine.ThingWhyNot(limb, spot.Point, spot.Normal, room, alone: alone, wall: spot.Wall);

    /// <summary> The same for the second limb, the first one going to its own spot at the same time. </summary>
    private static string? Why(HandState limb, in WorldSpot spot, in WorldSpot first)
        => LinkEngine.ThingWhyNot(limb, spot.Point, spot.Normal, 1f, beside: (first.Point, first.Normal, first.Wall), wall: spot.Wall);

    /// <summary> One limb's own place for a spot: as near it as the limb gets, with room before its fingers. Why it gets nowhere near, or null. <paramref name="on"/>: the place it is on
    /// while it is dragged, which it slides along but does not leave for something else out of its reach. </summary>
    private string? OwnSpot(HandState? limb, ref WorldSpot spot, bool alone, Vector3 along, WorldPlace? on)
    {
        if (limb == null)
            return Why(limb, spot, alone);

        // With the mouse where it was the place it had stays: reach goes up and down a little with every breath, and the pad would wander with it.
        foreach (ref readonly var had in kept.AsSpan())
        {
            if (ReferenceEquals(had.Limb, limb) && had.Alone == alone && StandsAsThen(had) && Vector3.DistanceSquared(had.Asked, spot.Point) < SameSpot * SameSpot && Vector3.Dot(had.Facing, spot.Normal) > 0.999f
                && Why(limb, had.Spot with { Wall = spot.Wall }, alone, KeptRoom) == null)
            {
                spot = had.Spot with { Wall = spot.Wall, Distance = spot.Distance };
                return null;
            }
        }

        var why = Why(limb, spot, alone);
        var nearer = spot;
        if (why != null)
        {
            if (!Slides(why) || (on != null && !Same(on, spot)) || !Nearer(limb, ref nearer, alone))
                return why;
        }

        if (!limb.Foot && FingersRoom(limb, nearer, along, out var back) && Why(limb, back, alone) == null)
            nearer = back;
        if (Between(limb, nearer))
            return InTheWay;

        nearer = nearer with { Edge = limb.Foot ? 0f : EdgeOf(limb, nearer) };
        Keep(new Had(limb, alone, spot.Point, spot.Normal, nearer, Own!.LastGameRoot, Own.LastGameTurn));
        spot = nearer;
        return null;
    }

    /// <summary> How far something flat is followed from a spot toward the body for where it ends, in how many steps, and how far each may be off its plane, in metres. </summary>
    private const float EdgeMost = 0.6f, EdgeOff = 0.03f;
    private const int EdgeSteps = 8;

    /// <summary> How far something flat goes on from a hand's spot toward its shoulder before it ends, in metres; 0 for a wall. </summary>
    private float EdgeOf(HandState hand, in WorldSpot spot)
    {
        if (!(spot.Normal.Y > 0.5f))
            return 0f;

        var toward = LinkEngine.RootStands(hand) - spot.Point;
        toward -= spot.Normal * Vector3.Dot(toward, spot.Normal);
        var far = MathF.Min(toward.Length(), EdgeMost);
        if (!(far > 0.01f))
            return 0f;

        toward = Vector3.Normalize(toward);
        var goes = 0.01f;
        for (var i = 1; i <= EdgeSteps; i++)
        {
            var at = far * i / EdgeSteps;
            if (WorldProbe.FindNear(ray, spot.Point + toward * at, spot.Normal, out var there) != null || MathF.Abs(Vector3.Dot(there.Point - spot.Point, spot.Normal)) > EdgeOff)
                break;
            goes = at;
        }

        return goes;
    }

    /// <summary> What was found for a limb while the mouse was at a point of a thing, and how its body stood then. </summary>
    private readonly record struct Had(HandState? Limb, bool Alone, Vector3 Asked, Vector3 Facing, WorldSpot Spot, Vector3 Stood, Quaternion Turn);

    /// <summary> True while the body stands where it stood as a spot was found for it: one that has walked or turned is asked anew. </summary>
    private bool StandsAsThen(in Had had)
        => Vector3.DistanceSquared(had.Stood, Own!.LastGameRoot) < StoodMost * StoodMost && MathF.Abs(Quaternion.Dot(had.Turn, Own.LastGameTurn)) > TurnedLeast;
    private readonly Had[] kept = new Had[8];
    private int keptNext;

    private void Keep(in Had had)
    {
        for (var i = 0; i < kept.Length; i++)
        {
            if (ReferenceEquals(kept[i].Limb, had.Limb) && kept[i].Alone == had.Alone)
            {
                kept[i] = had;
                return;
            }
        }

        kept[keptNext] = had;
        keptNext = (keptNext + 1) % kept.Length;
    }

    /// <summary> True for a reason that a spot further along the same thing may not have. </summary>
    private static bool Slides(string? why) => LinkEngine.IsTooFar(why) || LinkEngine.IsArmWay(why);

    /// <summary> True for a spot on the thing a limb is on already. </summary>
    private static bool Same(WorldPlace on, in WorldSpot spot)
        => Vector3.Dot(on.Normal, spot.Normal) >= SameFacing && MathF.Abs(Vector3.Dot(spot.Point - on.Point, on.Normal)) <= SamePlane;

    /// <summary> A spot out of a limb's reach goes along its surface toward the limb until it gets there: who points too high up a wall gets the hand as high as it goes. No further than
    /// <see cref="NearerMost"/>, and only where the thing goes on that way. True when there is such a spot. </summary>
    private bool Nearer(HandState limb, ref WorldSpot spot, bool alone)
    {
        // On the way to the point of its surface nearest the shoulder or hip; a foot of a body down on its hands goes back toward where it stands, as the hips are behind that then.
        // From the mouse on, as what a limb gets to has holes: behind the other leg, or under the shoulder.
        var root = limb.Foot && LinkEngine.HandOnThing(Own!) ? limb.ShownGripWorld : LinkEngine.RootStands(limb);
        var toward = root - spot.Normal * Vector3.Dot(root - spot.Point, spot.Normal) - spot.Point;
        var far = toward.Length();
        if (limb.Foot && NearerSole(limb, ref spot, alone))
            return true;
        if (!(far > 1e-3f) || !float.IsFinite(far))
            return false;

        toward /= far;
        var most = MathF.Min(far, NearerMost);
        var (tooFar, gets) = (0f, -1f);
        for (var i = 1; i <= NearerTries && gets < 0f; i++)
        {
            var at = most * i / NearerTries;
            if (Why(limb, spot with { Point = spot.Point + toward * at }, alone) == null)
                gets = at;
            else
                tooFar = at;
        }

        if (gets < 0f)
            return false;

        for (var i = 0; i < 5; i++)
        {
            var middle = 0.5f * (tooFar + gets);
            if (Why(limb, spot with { Point = spot.Point + toward * middle }, alone) == null)
                gets = middle;
            else
                tooFar = middle;
        }

        // There has to be a surface there: a table ends, a wall has a window. A hair further in than the first that does, or a breath takes it out again.
        for (var i = 0; i < 3; i++)
        {
            var at = MathF.Min(gets + NearerPast + i * NearerStep, most);
            if (WorldProbe.FindNear(ray, spot.Point + toward * at, spot.Normal, out var there) == null && Why(limb, there with { Wall = spot.Wall }, alone) == null)
            {
                spot = there with { Wall = spot.Wall, Distance = spot.Distance };
                return true;
            }
        }

        return false;
    }

    /// <summary> The same for a foot, whichever way that is: right under the body, or between what its joints do, the nearest place it gets to is not toward the hip. The leg and the surface by
    /// turns say what is nearest to the other's. </summary>
    private bool NearerSole(HandState foot, ref WorldSpot spot, bool alone)
    {
        const int Turns = 6;
        var at = spot.Point;
        for (var i = 0; i < Turns; i++)
        {
            if (LinkEngine.FootNearest(foot, at) is not { } near)
                return false;

            near -= spot.Normal * Vector3.Dot(near - spot.Point, spot.Normal);

            // A hair past what it gets to at the very least, or a breath takes it out again.
            var on = near - at;
            var step = on.Length();
            if (step > 1e-4f)
                near += on / step * NearerPast;
            if (Vector3.Distance(near, spot.Point) > NearerMost)
                return false;
            if (WorldProbe.FindNear(ray, near, spot.Normal, out var there) == null && Why(foot, there with { Wall = spot.Wall }, alone) == null)
            {
                spot = there with { Wall = spot.Wall, Distance = spot.Distance };
                return true;
            }

            if (step < 0.003f)
                return false;
            at = near;
        }

        return false;
    }

    /// <summary> The top of what a spot is on the front of, a little in from its edge, where that is near over the spot and has room over it. </summary>
    private bool OntoTop(in WorldSpot face, float most, out WorldSpot top)
    {
        top = default;
        if (MathF.Abs(face.Normal.Y) >= Upright || !Ground(out var soles, out var leg))
            return false;

        var size = SizeFor(leg);
        var facing = Vector3.Normalize(face.Normal with { Y = 0f });
        var high = MathF.Min(soles + TopHighest * leg, face.Point.Y + most * size + 0.05f);
        if (!(high > face.Point.Y + 0.02f)
            || WorldProbe.Find(ray, (face.Point - facing * (TopIn * size)) with { Y = high }, -Vector3.UnitY, out top, high - face.Point.Y + 0.02f) != null || top.Normal.Y < FlatTop)
            return false;

        // Room for a hand or a foot from the front on: not the board inside a shelf.
        var before = 0.1f + TopIn * size;
        if (ray(top.Point + Vector3.UnitY * TopRoom + facing * before, -facing, before + 0.08f) != null)
            return false;

        top = top with { Distance = face.Distance };
        return true;
    }

    /// <summary> A spot on something flat with what stands behind it, as the wall a bench is against, looked for level at the height a head bows to over it. </summary>
    private WorldSpot WithWall(in WorldSpot spot)
    {
        if (!(spot.Normal.Y > 0.7f))
            return spot;

        var (middle, count) = (Vector3.Zero, 0);
        foreach (var hand in Own!.Hands)
        {
            if (hand.Found && hand.Standard)
                (middle, count) = (middle + LinkEngine.RootStands(hand), count + 1);
        }

        if (count == 0 || !Ground(out _, out var leg))
            return spot;

        middle /= count;
        var size = SizeFor(leg);
        var way = (spot.Point - middle) with { Y = 0f };
        var far = way.Length();
        var from = middle with { Y = MathF.Min(spot.Point.Y + HeadOver * size, middle.Y + 0.05f) };
        if (!(far > 0.05f) || from.Y < spot.Point.Y + 0.1f || WorldProbe.Find(ray, from, way / far, out var wall, far + HeadPast * size) != null || MathF.Abs(wall.Normal.Y) >= Upright)
            return spot;

        return spot with { Wall = new WallBehind(wall.Point, Vector3.Normalize(wall.Normal with { Y = 0f })) };
    }

    /// <summary> The spot moved back so much that the fingers have room before them, as by the wall a table stands against; false where they have it already or there is no such spot. </summary>
    private bool FingersRoom(HandState hand, in WorldSpot spot, Vector3 along, out WorldSpot back)
    {
        back = default;
        var root = LinkEngine.RootStands(hand);
        var way = WorldPlace.Laid(spot.Normal, along != Vector3.Zero ? along : spot.Point - root, Vector3.UnitY);
        var from = spot.Point + spot.Normal * 0.02f;
        var want = FingersLong * hand.PalmLength;
        if (!(want > 0f) || ray(from, way, want) is not { } met)
            return false;

        var less = want - Vector3.Dot(met.Point - from, way) + 0.005f;
        if (!(less > 0f) || WorldProbe.FindNear(ray, spot.Point - way * less, spot.Normal, out back) != null)
            return false;

        back = back with { Wall = spot.Wall, Distance = spot.Distance };
        return true;
    }

    /// <summary> True with something between where a limb comes from and its spot: somebody else's trunk or head, or a thing well before it. A hand goes over the edge of a top above its
    /// shoulder; and one that sits has its hips in the chair, so nothing is asked of its legs. </summary>
    private bool Between(HandState limb, in WorldSpot spot)
    {
        var root = LinkEngine.RootStands(limb);
        var way = spot.Point + spot.Normal * 0.03f - root;
        var far = way.Length();
        if (!(far > WayBefore + 0.02f) || !float.IsFinite(far))
            return false;

        way /= far;
        foreach (var body in Bodies)
        {
            if (ReferenceEquals(body, Own) || !Trunk(body, out var low, out var top, out var tip, out var size))
                continue;

            // Who sits in somebody's lap has its hips right at their belly: every way from there begins in them, and that is no reason.
            if (LinkEngine.OffPiece(root, low, top) < TrunkThick * size)
                continue;

            if ((WorldProbe.Passes(root, way, low, top, TrunkThick * size * 0.66f, out var along) && along < far) || (WorldProbe.Passes(root, way, top, tip, HeadThick * size * 0.66f, out along) && along < far))
                return true;
        }

        if ((spot.Normal.Y > 0.7f && spot.Point.Y > root.Y) || (limb.Foot && !LinkEngine.StandsFree(Own!)))
            return false;
        return ray(root, way, far - WayBefore) != null;
    }

    /// <summary> The second limb's place for the first one's: across the body where that is on the thing too, else beside the first on the same surface, as on a wall that stands askew; closer
    /// by as far as both get there at once. False where there is no such place; <paramref name="why"/> is said where there is one that it does not get to. </summary>
    private bool Second(in WorldSpot first, HandState limb, Vector3 right, Vector3 left, bool firstRight, out WorldSpot spot, out string? why)
    {
        (spot, why) = (default, null);
        WorldProbe.Twin(first.Point, first.Normal, right, left, firstRight, out var across, out var facing);
        var beside = across - first.Normal * Vector3.Dot(across - first.Point, first.Normal) - first.Point;
        var (wide, found) = (beside.Length(), false);
        ReadOnlySpan<float> shares = [1f, 1f, 0.8f, 0.6f, 0.4f];
        for (var i = 0; i < shares.Length; i++)
        {
            if (i > 1 && wide * shares[i] < (limb.Foot ? FeetApart : HandsApart) * limb.PalmLength)
                break;

            var (at, way) = i == 0 ? (across, facing) : (first.Point + beside * shares[i], first.Normal);
            if (WorldProbe.FindNear(ray, at, way, out var there) != null)
                continue;

            there = there with { Wall = first.Wall };
            if (!limb.Foot && FingersRoom(limb, there, Vector3.Zero, out var back))
                there = back;

            var lacks = Why(limb, there, first) ?? (Between(limb, there) ? InTheWay : null);
            if (!found || lacks == null)
                (spot, why, found) = (there, lacks, true);
            if (lacks == null)
                return true;
        }

        return found;
    }

    /// <summary> Where a limb being dragged goes for what the ray meets, and a second one along with it. <paramref name="on"/>: the place it is on or was last asked for, null before it has
    /// one; <paramref name="roots"/>: where the two limbs came from as the press began. </summary>
    public ThingDrag Drag(WorldSpot spot, HandState first, HandState? second, WorldPlace? on, (Vector3 Right, Vector3 Left) roots)
    {
        // Off the front of a table's top it stays on top, along the edge, where it gets there; one that is on the front already stays there.
        if ((on == null || !Same(on, spot)) && OntoTop(spot, first.Foot ? TopForFoot : TopForHand, out var top))
        {
            var onTop = top;
            if (OwnSpot(first, ref onTop, alone: second != null, on?.Along ?? Vector3.Zero, on) == null)
                spot = top;
        }

        if (!first.Foot)
            spot = WithWall(spot);

        // The second goes along where both get to theirs at once; where it has to stay behind, the first asks what is left for it.
        var drag = new ThingDrag { Spot = spot };
        drag.Why = OwnSpot(first, ref drag.Spot, alone: second != null, on?.Along ?? Vector3.Zero, on);
        if (second == null || drag.Why != null)
            return drag;

        drag.Along = Second(drag.Spot, second, roots.Right, roots.Left, first.IsRight, out drag.Twin, out var twinWhy) && twinWhy == null;
        if (!drag.Along)
            drag.Why = Why(first, drag.Spot);
        return drag;
    }
}
