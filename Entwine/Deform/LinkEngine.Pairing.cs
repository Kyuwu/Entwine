using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> What choosing pairs of hands keeps on a hand (see <see cref="LinkEngine"/>, PairHands and after). </summary>
internal sealed partial class HandState
{
    /// <summary> How long the hold this hand is in has shown nothing, in seconds (see <see cref="LinkEngine.NothingAfter"/>). </summary>
    public float NothingFor;

    /// <summary> Scratch for this frame's pairing: the step in which this hand has a hold it may keep, or one to take up again after an emote. </summary>
    public long KeptStep = -10;

    /// <summary> Scratch for this frame's pairing: the hand this one waits for, which has not stayed close long enough yet (see LinkEngine.ChoosePairs). </summary>
    public HandState? Reserved;

    /// <summary> Scratch for this frame's pairing: the hand this one would hold in the set of pairs that holds the most (see LinkEngine.Contest). </summary>
    public HandState? Best;

    /// <summary>
    /// The hand this one would hold instead, were all the pairs of its group chosen anew (none: it would hold nobody),
    /// how long that has been so without a break, in seconds, and the step it was last so (see LinkEngine.Contest).
    /// </summary>
    public HandState? ContestWith;
    public float ContestFor;
    public long ContestStep = -10;

    /// <summary>
    /// While <see cref="PledgeLeft"/> is above zero the hand is changing over to a set of pairs chosen together: it
    /// takes only <see cref="Pledge"/> (nobody when that is null), and lets go of any other. After it, the hand takes
    /// no part in another change for <see cref="ContestQuiet"/> seconds.
    /// </summary>
    public HandState? Pledge;
    public float PledgeLeft, ContestQuiet;
}

internal sealed partial class LinkEngine
{
    // ---- holds that show nothing ----

    /// <summary>
    /// A hold whose two hands have both shown this little of it or less for <see cref="NothingAfter"/> seconds no
    /// longer counts as a hold when sets of pairs are compared (see <see cref="Contest"/>): among three or more, a
    /// pair well within reach that needs one of its hands gets it, after <see cref="ContestAfter"/>. It stays on
    /// otherwise, so it comes back by itself when the hands do, and no hand goes from one to the next at the edge of
    /// reach. Without that, hands that drift past the grab distance would stay a pair, showing nothing, up to
    /// <see cref="StayFactor"/> grab distances, with nobody able to take either hand unless it came closer than half
    /// as far. Not walking hand in hand, where only the two beside each other hold.
    /// </summary>
    public const float NothingBelow = 0.02f, NothingAfter = 0.3f;

    /// <summary> This hand's hold has shown nothing for a moment (see <see cref="NothingAfter"/>). </summary>
    public static bool IdleHold(HandState hand)
        => hand.Partner is { } partner && ReferenceEquals(partner.Partner, hand) && !WalkHolds(hand, partner)
           && MathF.Min(hand.NothingFor, partner.NothingFor) >= NothingAfter;

    /// <summary>
    /// Two hands take hold only where their arms can bring them together: the point they would meet at no further
    /// than this out of the worse arm's reach, in metres. Past it the hold would show next to nothing (UpdateHand lets
    /// it go between 2 and 8 cm) and only keep both hands from others.
    /// </summary>
    public const float ShortTake = 0.065f;

    /// <summary>
    /// A hand that held another hand less than this many seconds ago, or still holds one that shows nothing, takes a
    /// new one only within <see cref="ContestShare"/> of the grab distance: with several hands at the edge of reach it
    /// would go from one to the next and back (16 to 30 times a minute in made-up rings of four).
    /// </summary>
    public const float SwitchWithin = 3f;

    /// <summary> This hand held, or still holds, a hand other than <paramref name="other"/> a moment ago (see <see cref="SwitchWithin"/>). </summary>
    private static bool LetGoOfAnother(HandState hand, HandState other)
        => hand.HeldLast != null && !ReferenceEquals(hand.HeldLast, other) && hand.SinceHeld < SwitchWithin;

    // ---- wrists that would have to turn too far ----

    /// <summary> A pair of hands that let go because no arrangement suited both wrists: how long ago, how long since the two were last within reach of each other, and whether the wrists have come back since. </summary>
    private readonly record struct WristRest(float Since, float Unseen, bool Eased);

    private readonly Dictionary<(int, int), WristRest> wristRests = new();
    private readonly List<(int, int)> restKeys = new();

    /// <summary>
    /// Two hands that let go because their wrists would have to turn too far take each other again once a hold taken
    /// up anew would have neither wrist within this many degrees of as far round as a wrist goes
    /// (<see cref="HandShape.RollMost"/>), and no sooner than <see cref="WristRestLeast"/> seconds after: taken again
    /// while it would, the hand is only turned right round the other way, and lets go again.
    /// </summary>
    public const float WristRestBack = 20f, WristRestLeast = 1.5f;

    /// <summary> How long two such hands may be out of each other's reach before that is forgotten, in seconds. </summary>
    public const float WristRestForget = 2f;

    private static (int, int) PairKey(HandState a, HandState b) => a.Id < b.Id ? (a.Id, b.Id) : (b.Id, a.Id);

    /// <summary>
    /// These two hands let go of each other because no arrangement suited both wrists, and the wrists have not come
    /// back yet (see <see cref="WristRestBack"/>). It keeps only these two from each other: either is free for any
    /// other hand meanwhile.
    /// </summary>
    public bool TooFar(HandState a, HandState b) => wristRests.TryGetValue(PairKey(a, b), out var rest) && !rest.Eased;

    /// <summary> No arrangement suits both wrists of this hold any more: the two let go, and rest from each other (see <see cref="TooFar"/>). </summary>
    private void RestWrists(HandState first, HandState second)
    {
        if (!TooFar(first, second))
            Note?.Invoke($"{first.Owner.Label} \"{first.Setup.Name}\" lets go of {second.Owner.Label} \"{second.Setup.Name}\": their wrists would have to turn too far");
        wristRests[PairKey(first, second)] = new WristRest(0f, 0f, false);
    }

    private void AgeWristRests(float dt)
    {
        if (wristRests.Count == 0)
            return;

        restKeys.Clear();
        restKeys.AddRange(wristRests.Keys);
        foreach (var key in restKeys)
        {
            var rest = wristRests[key];
            rest = rest with { Since = rest.Since + dt, Unseen = rest.Unseen + dt };

            // Once the wrists are back the pair only still counts as one that did not let go for being apart (see
            // RetakeShare); that is over when RetakeShare would be.
            if (rest.Unseen > WristRestForget || (rest.Eased && rest.Since > HandRetakeWithin) || !float.IsFinite(rest.Since + rest.Unseen))
                wristRests.Remove(key);
            else
                wristRests[key] = rest;
        }
    }

    // ---- an arm raised up behind the shoulder ----

    /// <summary>
    /// A pair of hands that let go because an arm went up behind its shoulder (see UpBehind): how long ago, how long
    /// since the two were last within reach of each other, and where each one's shoulder was then, seen from the
    /// other's (the first hand's and the second's by <see cref="PairKey"/>; see <see cref="SeenFromShoulder"/>).
    /// </summary>
    private readonly record struct ArmRest(float Since, float Unseen, Vector3 First, Vector3 Second);

    private readonly Dictionary<(int, int), ArmRest> armRests = new();

    /// <summary>
    /// Two hands that let go because an arm went up behind its shoulder take each other again only once that is this
    /// many seconds ago, and one of the two has moved by <see cref="ArmRestMoved"/> of an arm's reach, seen from the
    /// other's shoulder: as they stand, the arm would only go up again. Taken again sooner, the hold would go on and
    /// off every 3 s, the arm going up each time. Out of each other's reach for <see cref="WristRestForget"/> seconds,
    /// it is forgotten.
    /// </summary>
    public const float ArmRestLeast = 2f, ArmRestMoved = 0.25f;

    /// <summary> These two hands let go of each other as an arm went up behind its shoulder, and have not moved enough since (see <see cref="ArmRestLeast"/>). Either is free for any other hand meanwhile. </summary>
    private bool ArmsRest(HandState a, HandState b) => armRests.Count > 0 && armRests.ContainsKey(PairKey(a, b));

    /// <summary> An arm of this hold went up behind its shoulder: the two let go, and rest from each other. </summary>
    private void RestArms(HandState first, HandState second)
    {
        var key = PairKey(first, second);
        if (!armRests.ContainsKey(key))
            Note?.Invoke($"{first.Owner.Label} \"{first.Setup.Name}\" lets go of {second.Owner.Label} \"{second.Setup.Name}\": an arm would go up behind its back");

        var (a, b) = first.Id < second.Id ? (first, second) : (second, first);
        armRests[key] = new ArmRest(0f, 0f, SeenFromShoulder(a, b.ShoulderWorld), SeenFromShoulder(b, a.ShoulderWorld));
    }

    /// <summary>
    /// For a pair resting as an arm went up behind its shoulder (see <see cref="ArmsRest"/>), now within reach of each
    /// other: whether they go on resting. Once they have rested long enough and stand otherwise, the rest is over.
    /// </summary>
    private bool StillArmRest(HandState a, HandState b)
    {
        var key = PairKey(a, b);
        if (!armRests.TryGetValue(key, out var rest))
            return false;

        var (first, second) = a.Id < b.Id ? (a, b) : (b, a);
        var moved = MathF.Max(Vector3.Distance(SeenFromShoulder(first, second.ShoulderWorld), rest.First), Vector3.Distance(SeenFromShoulder(second, first.ShoulderWorld), rest.Second));
        if (rest.Since >= ArmRestLeast && moved > ArmRestMoved)
        {
            armRests.Remove(key);
            return false;
        }

        armRests[key] = rest with { Unseen = 0f };
        return true;
    }

    /// <summary> A point as seen from a hand's shoulder, in its body's own frame (out to its side, up, to the front), in arm's reaches. </summary>
    private static Vector3 SeenFromShoulder(HandState hand, Vector3 point)
    {
        if (!OwnFrame(hand, out var side, out var front, out _) || !(hand.ReachWorld > 1e-4f))
            return Vector3.Zero;

        var up = hand.IsRight ? Vector3.Cross(side, front) : Vector3.Cross(front, side);
        var from = point - hand.ShoulderWorld;
        var seen = new Vector3(Vector3.Dot(from, side), Vector3.Dot(from, up), Vector3.Dot(from, front)) / hand.ReachWorld;
        return float.IsFinite(seen.X + seen.Y + seen.Z) ? seen : Vector3.Zero;
    }

    private void AgeArmRests(float dt)
    {
        if (armRests.Count == 0)
            return;

        restKeys.Clear();
        restKeys.AddRange(armRests.Keys);
        foreach (var key in restKeys)
        {
            var rest = armRests[key];
            rest = rest with { Since = rest.Since + dt, Unseen = rest.Unseen + dt };
            if (rest.Unseen > WristRestForget || !float.IsFinite(rest.Since + rest.Unseen))
                armRests.Remove(key);
            else
                armRests[key] = rest;
        }
    }

    /// <summary> Whether a hold of these two taken up anew, as the arms are now, would have both wrists clear of as far round as a wrist goes (see <see cref="WristRestBack"/>). </summary>
    private bool RollEased(HandState a, HandState b, float dt)
    {
        if (!a.HasPalm || !b.HasPalm || !a.Setup.FacePalms || !b.Setup.FacePalms || a.Owner.Editor == null || b.Owner.Editor == null)
            return true;

        var (first, second) = a.Id < b.Id ? (a, b) : (b, a);
        var meet = MeetingPoint(first, second, out _);
        Expect(first, meet, dt, out var forearmA, out var palmA, out _);
        Expect(second, meet, dt, out var forearmB, out var palmB, out _);
        var contact = HandShape.ContactNormal(forearmA, palmA, forearmB, palmB, second.GripWorld - first.GripWorld, Vector3.Zero);
        var rollA = HandShape.Roll(forearmA, palmA, contact);
        var rollB = HandShape.Roll(forearmB, palmB, -contact);
        var most = MathF.Max(float.IsFinite(rollA) ? MathF.Abs(rollA) : 0f, float.IsFinite(rollB) ? MathF.Abs(rollB) : 0f);
        return most < (HandShape.RollMost - WristRestBack) * DeformMath.RadiansPerDegree;
    }

    // ---- which pairs, chosen together ----

    /// <summary> Two hands that could hold each other this frame, and what choosing among them goes by. </summary>
    private struct HandOffer
    {
        public HandState A, B;

        /// <summary> How far apart the pair counts as, in metres (a hold that is on: half as far); and with what choosing adds to it (see <see cref="SideCost"/>). </summary>
        public float Score, Cost;

        /// <summary> For choosing among sets with as many solid pairs and as many pairs: more is better. </summary>
        public int Rank;

        /// <summary> What the pair counts for when sets are compared, first of all (see <see cref="PairPoints"/>). </summary>
        public int Points;

        /// <summary> The two hold each other now; or would take up again what an emote broke off. </summary>
        public bool Held, Kept;

        /// <summary> Settled before the rest are chosen: a firm hold, or a pair of a set being changed over to. </summary>
        public bool Fixed;

        /// <summary> One of the two is in a settled pair with another hand: this pair only counts for whether another set would hold more. </summary>
        public bool Busy;

        /// <summary> They have stayed close long enough; and may be taken, or kept, this frame. </summary>
        public bool Waited, Ready;

        /// <summary> A solid pair: a new one well within the grab distance (see <see cref="ContestShare"/>), or a hold that is on and shows. </summary>
        public bool Sure;

        /// <summary> Within the grab distance, and not holding each other: worth a word in the log if they stay so (see <see cref="TellRefusals"/>). </summary>
        public bool Near;

        public bool Pledged, Walk;

        /// <summary> A hold that has shown nothing for a moment: it does not count when sets of pairs are compared (see <see cref="NothingAfter"/>). </summary>
        public bool Idle;

        /// <summary> In the set chosen this frame: wanted if <see cref="Ready"/>, otherwise waited for. </summary>
        public bool Chosen;

        /// <summary> Which bodies it is among (see <see cref="GroupOffers"/>). </summary>
        public int Group;
    }

    private readonly List<HandOffer> handOffers = new();
    private readonly List<Member> offerBodies = new();
    private readonly List<int> offerRoots = new();
    private readonly List<int> matchEdges = new(), matchNow = new(), matchBest = new();
    private readonly List<HandState> contestHands = new(), matchHands = new();
    private readonly uint[] matchClash = new uint[MatchMost];
    private readonly ulong[] matchHandBits = new ulong[MatchMost];
    private int matchBestPoints, matchBestRank, matchNodes;
    private float matchBestCost;

    /// <summary> Past this many pairs on offer among one group of bodies they are handed out nearest first instead of being chosen together. </summary>
    public const int MatchMost = 24;

    /// <summary>
    /// How many sets of pairs choosing together looks at, at the most, in one frame and one group: the nearest pairs
    /// first, so what it has found by then is the nearest of the best sets it got to. Without a bound, twelve and
    /// sixteen standing close in a ring have it look at up to 160,000, taking up to 40 ms a frame.
    /// </summary>
    public const int MatchLooks = 3000;

    /// <summary> The most sets of pairs choosing together looked at in one group this frame (see <see cref="MatchLooks"/>), for the checks. </summary>
    public int MostPairLooks { get; private set; }

    /// <summary>
    /// Among three or more bodies, how far over on its own side a hand's partner has to stand for the pair to count in
    /// full when sets of pairs are compared, and up to how far on its far side it counts for half (as
    /// <see cref="SideCost"/>, in metres): a neighbour's hand in full, one straight across a ring for half, one the
    /// wrong way round for nothing. So a ring of four holding hands round is not given up for two holding both of
    /// each other's hands straight across it.
    /// </summary>
    public const float SideFull = 0.05f, SideHalf = 0.15f;

    /// <summary> What a pair counts for, first of all, when sets of pairs are compared: two for a solid pair, nothing for one barely in reach; among three or more bodies, one for a solid pair straight across, nothing for one the wrong way round (see <see cref="SideFull"/>). </summary>
    private static int PairPoints(in HandOffer offer, int bodies)
        => !offer.Sure ? 0 : bodies < 3 ? 2 : SidePoints(SideCost(offer.A, offer.B));

    private static int SidePoints(float side) => side < SideFull ? 2 : side < SideHalf ? 1 : 0;

    /// <summary>
    /// Among three or more bodies, how much further apart a pair counts for choosing, in metres, when the other body
    /// stands a half shoulder width and more over on the far side of either hand; half of it for one straight in
    /// front; nothing for one as far over on each hand's own side. So in a ring each hand goes for its neighbour's
    /// rather than for one straight across, where both are as near.
    /// </summary>
    public const float SideCostMost = 0.2f;

    /// <summary>
    /// A hold that is firm gives way only when another set of pairs among the same bodies would hold more hands
    /// solidly, or as many with the bodies clearly better placed for them (<see cref="SideWin"/>), and has for
    /// <see cref="ContestAfter"/> seconds on end: then the hands change over to that set, and for
    /// <see cref="CommitFor"/> seconds take nothing else, so they let go, come back, take hold once (see
    /// <see cref="ChangePause"/>) and do not go back and forth. A pair counts for such a set only when its hands are within <see cref="ContestShare"/> of their grab
    /// distance: nobody lets go of a hand for one barely in reach. A hand that changed over takes no part in another
    /// change for <see cref="ContestRest"/> seconds after.
    /// </summary>
    public const float ContestAfter = 1f, CommitFor = 2.5f, ContestShare = 0.8f, ContestRest = 4f;

    /// <summary>
    /// Changing over, how long a hand that has let go of one hand is back where the animation has it before it takes
    /// the next, in seconds: its wrist comes back from the one hold before it turns into the other, often the other
    /// way round. Without it a hand can turn up to 290 degrees within a second as it changes over.
    /// </summary>
    public const float ChangePause = 0.6f;

    /// <summary> This hand has let go of whatever it held before <paramref name="next"/>, and been back for <see cref="ChangePause"/>. </summary>
    private static bool BackFrom(HandState hand, HandState next)
        => hand.Partner == null && (hand.HeldLast == null || ReferenceEquals(hand.HeldLast, next) || hand.SinceHeld >= ChangePause);

    /// <summary>
    /// How much less a set of as many pairs has to count by where the bodies stand (see <see cref="SideCostMost"/>),
    /// in metres summed, for firm holds to give way to it: two holds straight across a ring of four for two between
    /// neighbours, or one the wrong way round for one the right way. One hold straight across is not worth a change.
    /// </summary>
    public const float SideWin = 0.15f;

    /// <summary> What keeping a pair that is on, and one a change was already heading for, is worth among sets that are otherwise as good, in metres: more than any distance between hands. </summary>
    private const float KeepWorth = 10f;

    /// <summary> 1 when two hands are changing over to each other, -1 when either is changing over to another hand or to none, 0 when neither is changing over (see <see cref="ContestAfter"/>). </summary>
    private static int PledgeOf(HandState a, HandState b)
    {
        var first = a.PledgeLeft > 0f;
        var second = b.PledgeLeft > 0f;
        if (!first && !second)
            return 0;

        return first && second && ReferenceEquals(a.Pledge, b) && ReferenceEquals(b.Pledge, a) ? 1 : -1;
    }

    private static void AgeChangeOver(HandState hand, float dt)
    {
        if (hand.PledgeLeft > 0f)
        {
            hand.PledgeLeft -= dt;
            if (!(hand.PledgeLeft > 0f))
                (hand.Pledge, hand.PledgeLeft, hand.ContestQuiet) = (null, 0f, ContestRest);
        }
        else if (hand.ContestQuiet > 0f)
        {
            hand.ContestQuiet = MathF.Max(0f, hand.ContestQuiet - dt);
        }

        if (!float.IsFinite(hand.PledgeLeft + hand.ContestQuiet + hand.ContestFor))
            (hand.Pledge, hand.PledgeLeft, hand.ContestQuiet, hand.ContestFor) = (null, 0f, 0f, 0f);
    }

    /// <summary> How much further apart a pair counts among three or more bodies for where the two bodies stand (see <see cref="SideCostMost"/>). </summary>
    private static float SideCost(HandState a, HandState b)
    {
        if (!Toward(a, b, out var towardA, out _, out _) || !Toward(b, a, out var towardB, out _, out _))
            return 0f;

        return SideCostMost * 0.5f * (1f - Math.Clamp(MathF.Min(towardA, towardB), -1f, 1f));
    }

    /// <summary> Puts two hands in an order that does not go by which was made first: by where their shoulders are. </summary>
    private static int CompareHands(HandState x, HandState y)
    {
        var by = x.ShoulderWorld.X.CompareTo(y.ShoulderWorld.X);
        if (by == 0)
            by = x.ShoulderWorld.Y.CompareTo(y.ShoulderWorld.Y);
        if (by == 0)
            by = x.ShoulderWorld.Z.CompareTo(y.ShoulderWorld.Z);
        return by != 0 ? by : x.IsRight.CompareTo(y.IsRight);
    }

    /// <summary> The same for two pairs on offer: the nearer first, then by where the hands are. </summary>
    private static int CompareOffers(in HandOffer x, in HandOffer y)
    {
        var by = x.Cost.CompareTo(y.Cost);
        if (by != 0)
            return by;

        var (xLow, xHigh) = CompareHands(x.A, x.B) <= 0 ? (x.A, x.B) : (x.B, x.A);
        var (yLow, yHigh) = CompareHands(y.A, y.B) <= 0 ? (y.A, y.B) : (y.B, y.A);
        by = CompareHands(xLow, yLow);
        return by != 0 ? by : CompareHands(xHigh, yHigh);
    }

    /// <summary> Two pairs that cannot both be: they share a hand, or they are the two pairs of the same two bodies and cross each other (see <see cref="Crossing"/>). </summary>
    private static bool Clash(in HandOffer x, in HandOffer y)
    {
        if (ReferenceEquals(x.A, y.A) || ReferenceEquals(x.A, y.B) || ReferenceEquals(x.B, y.A) || ReferenceEquals(x.B, y.B))
            return true;

        var otherA = OtherArm(x.A);
        var otherB = OtherArm(x.B);
        if (otherA == null || otherB == null)
            return false;
        if (!(ReferenceEquals(otherA, y.A) && ReferenceEquals(otherB, y.B)) && !(ReferenceEquals(otherA, y.B) && ReferenceEquals(otherB, y.A)))
            return false;

        return Crossing(x.A, x.B, otherA, otherB) > (x.Held && y.Held ? CrossKeep : CrossTake);
    }

    /// <summary> Sorts the bodies with pairs on offer into groups: two bodies are in one group when a pair is on offer between them, or each with a third. </summary>
    private void GroupOffers()
    {
        offerBodies.Clear();
        offerRoots.Clear();
        for (var k = 0; k < handOffers.Count; k++)
        {
            var offer = handOffers[k];
            var a = RootOf(BodyOf(offer.A.Owner));
            var b = RootOf(BodyOf(offer.B.Owner));
            if (a != b)
                offerRoots[Math.Max(a, b)] = Math.Min(a, b);
        }

        for (var k = 0; k < handOffers.Count; k++)
        {
            var offer = handOffers[k];
            offer.Group = RootOf(BodyOf(offer.A.Owner));
            offer.Chosen = false;
            handOffers[k] = offer;
        }
    }

    private int BodyOf(Member member)
    {
        var at = offerBodies.IndexOf(member);
        if (at >= 0)
            return at;

        offerBodies.Add(member);
        offerRoots.Add(offerBodies.Count - 1);
        return offerBodies.Count - 1;
    }

    private int RootOf(int body)
    {
        while (offerRoots[body] != body)
            body = offerRoots[body] = offerRoots[offerRoots[body]];
        return body;
    }

    private int BodiesIn(int group)
    {
        var count = 0;
        for (var k = 0; k < offerBodies.Count; k++)
        {
            if (RootOf(k) == group)
                count++;
        }

        return count;
    }

    /// <summary>
    /// Hands out this frame's pairs. Holds that are settled stay (PairHands). Of the rest, among each group of bodies
    /// the set with the most solid pairs is chosen (a hold that is on and shows, or a new pair within
    /// <see cref="ContestShare"/> of its grab distance: hands at the edge of reach do not outvote a pair well within
    /// it; among three or more, one straight across counted for half and one the wrong way round for nothing, see
    /// <see cref="PairPoints"/>), of those the one with the most pairs, and of those the nearest. Pairs still waiting to have stayed close
    /// count too, and the hands of one that is chosen wait for it rather than take another meanwhile, so which pairs
    /// come about does not go by which hands happened to come close first. A hold that is on is not given up for a
    /// pair that still waits. Then, among three or more bodies, whether another set altogether would hold more (see
    /// <see cref="Contest"/>).
    /// </summary>
    private void ChoosePairs(float dt)
    {
        MostPairLooks = 0;
        GroupOffers();
        for (var group = 0; group < offerBodies.Count; group++)
        {
            if (offerRoots[group] != group)
                continue;

            var bodies = BodiesIn(group);
            matchEdges.Clear();
            for (var k = 0; k < handOffers.Count; k++)
            {
                var offer = handOffers[k];
                if (offer.Group != group || offer.Fixed || offer.Busy || offer.Pledged || offer.A.Wanted != null || offer.B.Wanted != null)
                    continue;
                if (!offer.Ready && (offer.A.KeptStep == stepCount || offer.B.KeptStep == stepCount))
                    continue;
                if (CrossesTheOther(offer.A, offer.B))
                    continue;

                offer.Cost = offer.Score + (bodies >= 3 ? SideCost(offer.A, offer.B) : 0f);
                offer.Rank = offer.Ready ? 1 : 0;
                offer.Points = PairPoints(offer, bodies);
                handOffers[k] = offer;
                matchEdges.Add(k);
            }

            Match(readyOnly: true);
            foreach (var k in matchBest)
            {
                var offer = handOffers[k];
                offer.Chosen = true;
                handOffers[k] = offer;
                if (offer.Ready)
                    (offer.A.Wanted, offer.B.Wanted) = (offer.B, offer.A);
                else
                    (offer.A.Reserved, offer.B.Reserved) = (offer.B, offer.A);
            }

            if (bodies >= 3)
                Contest(group, dt);
        }
    }

    /// <summary>
    /// Whether the pairs of one group of three or more bodies, all chosen anew, holds that are firm included, would
    /// hold more hands solidly than they do now, counted by where the bodies stand (see <see cref="PairPoints"/>): as
    /// when two hold both of each other's hands and a third stands by, where a ring of three holds three. Once that has stayed so for <see cref="ContestAfter"/>, each hand that would
    /// hold another is given it, and changes over (see <see cref="HandState.Pledge"/>).
    /// </summary>
    private void Contest(int group, float dt)
    {
        var now = 0;
        var solidNow = 0;
        var pointsNow = 0;
        var sideNow = 0f;
        matchEdges.Clear();
        contestHands.Clear();
        for (var k = 0; k < handOffers.Count; k++)
        {
            var offer = handOffers[k];
            if (offer.Group != group)
                continue;

            // Not with one walking hand in hand, nor while hands are still changing over.
            if (offer.Walk || offer.Pledged || offer.A.PledgeLeft > 0f || offer.B.PledgeLeft > 0f)
                return;

            // A hold that shows nothing is no hold to keep: its hands count as free.
            if (offer.Idle)
                continue;

            var current = offer.Fixed || offer.Chosen;
            var side = SideCost(offer.A, offer.B);
            offer.Points = offer.Sure ? SidePoints(side) : 0;
            if (current)
            {
                now++;
                solidNow += offer.Sure ? 1 : 0;
                pointsNow += offer.Points;
                sideNow += side;
            }

            if (!contestHands.Contains(offer.A))
                contestHands.Add(offer.A);
            if (!contestHands.Contains(offer.B))
                contestHands.Add(offer.B);
            if (!current && !(offer.Kept && !offer.Busy) && !(offer.Waited && offer.Sure))
                continue;

            // Of sets that hold as many, the one the bodies are best placed for (to the millimetre, so it does not
            // go by the last digit); of those the one that changes least, and the one it was a moment ago.
            offer.Rank = -(int)MathF.Round(side * 1000f);
            offer.Cost = offer.Score - (current ? KeepWorth : 0f) - (offer.A.ContestStep == stepCount - 1 && ReferenceEquals(offer.A.ContestWith, offer.B) ? 0.5f * KeepWorth : 0f);
            handOffers[k] = offer;
            matchEdges.Add(k);
        }

        if (matchEdges.Count > MatchMost)
            return;

        Match(readyOnly: false);
        var sideBest = 0f;
        var solidBest = 0;
        var pointsBest = 0;
        foreach (var k in matchBest)
        {
            sideBest += SideCost(handOffers[k].A, handOffers[k].B);
            solidBest += handOffers[k].Sure ? 1 : 0;
            pointsBest += handOffers[k].Points;
        }

        // A solid pair more, counted by where the bodies stand (see SideFull): a neighbour's hand, or two straight
        // across for two neighbours', or one the wrong way round for one the right way; one straight across alone is
        // not worth a change, nor a pair that counts for nothing (one the wrong way round would take a hand from a
        // ring). Or as much and as many, and the bodies clearly better placed.
        var more = pointsBest - pointsNow >= 2
                   || (pointsBest == pointsNow && matchBest.Count == now && sideNow - sideBest >= SideWin);
        if (!more)
            return;

        foreach (var hand in contestHands)
            hand.Best = null;
        foreach (var k in matchBest)
        {
            var offer = handOffers[k];
            (offer.A.Best, offer.B.Best) = (offer.B, offer.A);
        }

        var least = float.MaxValue;
        var quiet = false;
        var movers = 0;
        foreach (var hand in contestHands)
        {
            if (ReferenceEquals(hand.Best, hand.Wanted ?? hand.Reserved))
                continue;

            movers++;
            quiet |= hand.ContestQuiet > 0f;
            hand.ContestFor = hand.ContestStep == stepCount - 1 && ReferenceEquals(hand.ContestWith, hand.Best) ? hand.ContestFor + dt : 0f;
            (hand.ContestWith, hand.ContestStep) = (hand.Best, stepCount);
            least = MathF.Min(least, hand.ContestFor);
        }

        if (movers == 0 || quiet || least < ContestAfter)
            return;

        string? who = null;
        for (var k = 0; k < contestHands.Count; k++)
        {
            var hand = contestHands[k];
            if (ReferenceEquals(hand.Best, hand.Wanted ?? hand.Reserved))
                continue;

            // Each body named once.
            var named = false;
            for (var j = 0; j < k && !named; j++)
                named = ReferenceEquals(contestHands[j].Owner, hand.Owner) && contestHands[j].PledgeLeft > 0f;
            (hand.Pledge, hand.PledgeLeft, hand.ContestFor) = (hand.Best, CommitFor, 0f);
            if (!named)
                who = who == null ? hand.Owner.Label : $"{who}, {hand.Owner.Label}";
        }

        Note?.Invoke(solidBest > solidNow
            ? $"{who} change hands: {solidBest} {(solidBest == 1 ? "pair" : "pairs")} instead of {solidNow}"
            : $"{who} change hands, each to the one on its own side");
    }

    /// <summary>
    /// Among the pairs listed in matchEdges, the set with no two that clash (see <see cref="Clash"/>) that counts for
    /// the most (see <see cref="PairPoints"/>); of those the most pairs; of those the highest ranks summed; of those
    /// the least far apart summed. Into matchBest. Tried in an order that goes by where the hands are, so the answer is
    /// the same whatever order they came in; no more than <see cref="MatchLooks"/> sets are looked at.
    /// </summary>
    /// <param name="readyOnly"> Past <see cref="MatchMost"/> pairs they are handed out nearest first: then only those that may be taken this frame. </param>
    private void Match(bool readyOnly)
    {
        matchBest.Clear();
        matchNow.Clear();
        if (matchEdges.Count == 0)
            return;

        // By hand: a few entries, and no delegate to make every frame.
        for (var i = 1; i < matchEdges.Count; i++)
        {
            var moved = matchEdges[i];
            var j = i - 1;
            for (; j >= 0 && CompareOffers(handOffers[matchEdges[j]], handOffers[moved]) > 0; j--)
                matchEdges[j + 1] = matchEdges[j];
            matchEdges[j + 1] = moved;
        }

        if (matchEdges.Count > MatchMost)
        {
            for (var i = 0; i < matchEdges.Count; i++)
            {
                var offer = handOffers[matchEdges[i]];
                if ((!readyOnly || offer.Ready) && !Clashes(offer, matchBest))
                    matchBest.Add(matchEdges[i]);
            }

            return;
        }

        // Which pairs cannot go with which, and which hands each takes, as bits: looking at a set is then a few steps.
        var count = matchEdges.Count;
        matchHands.Clear();
        for (var i = 0; i < count; i++)
        {
            var offer = handOffers[matchEdges[i]];
            matchHandBits[i] = HandBit(offer.A) | HandBit(offer.B);
            var clash = 0u;
            for (var j = 0; j < count; j++)
            {
                if (j != i && Clash(offer, handOffers[matchEdges[j]]))
                    clash |= 1u << j;
            }

            matchClash[i] = clash;
        }

        (matchBestPoints, matchBestRank, matchBestCost, matchNodes) = (0, 0, float.PositiveInfinity, 0);
        Search(count == 32 ? uint.MaxValue : (1u << count) - 1u, 0, 0, 0f);
        MostPairLooks = Math.Max(MostPairLooks, matchNodes);
        for (var i = 0; i < matchBest.Count; i++)
            matchBest[i] = matchEdges[matchBest[i]];
    }

    /// <summary> This hand's bit among the hands of the pairs being chosen from (see <see cref="Match"/>). </summary>
    private ulong HandBit(HandState hand)
    {
        var at = matchHands.IndexOf(hand);
        if (at < 0)
        {
            at = matchHands.Count;
            matchHands.Add(hand);
        }

        return at < 64 ? 1ul << at : 0ul;
    }

    private bool Clashes(in HandOffer offer, List<int> chosen)
    {
        foreach (var k in chosen)
        {
            if (Clash(offer, handOffers[k]))
                return true;
        }

        return false;
    }

    /// <param name="open"> The pairs that may still be added: later in the order than any chosen, and clashing with none. </param>
    private void Search(uint open, int points, int rank, float cost)
    {
        matchNodes++;
        var count = matchNow.Count;
        var better = points != matchBestPoints ? points > matchBestPoints
            : count != matchBest.Count ? count > matchBest.Count
            : rank != matchBestRank ? rank > matchBestRank
            : cost < matchBestCost;
        if (count > 0 && (matchBest.Count == 0 || better))
        {
            (matchBestPoints, matchBestRank, matchBestCost) = (points, rank, cost);
            matchBest.Clear();
            matchBest.AddRange(matchNow);
        }

        if (open == 0u || matchNodes >= MatchLooks)
            return;

        // Not enough left to catch up: no more pairs than there are hands for, nor points than those pairs have.
        var hands = 0ul;
        var most = 0;
        for (var rest = open; rest != 0u; rest &= rest - 1u)
        {
            var k = System.Numerics.BitOperations.TrailingZeroCount(rest);
            hands |= matchHandBits[k];
            most += handOffers[matchEdges[k]].Points;
        }

        var pairs = Math.Min(System.Numerics.BitOperations.PopCount(open), System.Numerics.BitOperations.PopCount(hands) / 2);
        most = Math.Min(most, 2 * pairs);
        if (points + most < matchBestPoints || (points + most == matchBestPoints && count + pairs < matchBest.Count))
            return;

        for (var rest = open; rest != 0u && matchNodes < MatchLooks; rest &= rest - 1u)
        {
            var k = System.Numerics.BitOperations.TrailingZeroCount(rest);
            var offer = handOffers[matchEdges[k]];
            var later = k >= 31 ? 0u : ~((1u << (k + 1)) - 1u);
            matchNow.Add(k);
            Search(open & later & ~matchClash[k], points + offer.Points, rank + offer.Rank, cost + offer.Cost);
            matchNow.RemoveAt(matchNow.Count - 1);
        }
    }

    // ---- a word in the log on two hands that stay close and do not hold ----

    private readonly List<(HandState A, HandState B, string Why)> handRefusals = new();
    private readonly Dictionary<(int, int), (float Near, long Step, double SaidAt, string? Said)> handNotes = new();
    private double pairClock;

    /// <summary>
    /// Two free hands within their grab distance that have not held for <see cref="NoteAfter"/> seconds get a line in
    /// the log saying why, at most once in <see cref="NoteEvery"/> seconds for the pair, and the same reason again
    /// only after <see cref="NoteSameEvery"/>.
    /// </summary>
    public const float NoteAfter = 1f, NoteEvery = 5f, NoteSameEvery = 30f;

    private const string WhyWrists = "their wrists would have to turn too far",
        WhyStand = "not the two hands to hold as they stand",
        WhySits = "a hand would be across its own body or behind its back",
        WhyArm = "an arm would have to go in behind its back",
        WhyUp = "an arm would go up behind its shoulder",
        WhyRaised = "an arm went up behind its back and they stand as they did",
        WhyReach = "their arms do not reach",
        WhyAgain = "they let go a moment ago and are not close enough yet",
        WhyWait = "they have not stayed close long enough",
        WhySwitch = "a hand let go of another a moment ago",
        WhyOther = "another pair comes first";

    private void Refuse(HandState a, HandState b, string why) => handRefusals.Add((a, b, why));

    /// <summary> Says why, for the pairs noted this frame whose hands both stayed free (see <see cref="NoteAfter"/>). </summary>
    private void TellRefusals(float dt)
    {
        for (var k = 0; k < handOffers.Count; k++)
        {
            var offer = handOffers[k];
            if (offer.Near && !offer.Fixed && !offer.Busy && !(offer.Chosen && offer.Ready))
                handRefusals.Add((offer.A, offer.B, !offer.Waited ? WhyWait : !offer.Ready ? WhySwitch : WhyOther));
        }

        foreach (var (a, b, why) in handRefusals)
        {
            if (a.Wanted != null || b.Wanted != null || a.Partner != null || b.Partner != null)
                continue;

            var key = PairKey(a, b);
            var note = handNotes.TryGetValue(key, out var kept) ? kept : (Near: 0f, Step: -10L, SaidAt: double.NegativeInfinity, Said: (string?)null);
            if (note.Step == stepCount)
                continue;

            note.Near = note.Step == stepCount - 1 ? note.Near + dt : 0f;
            note.Step = stepCount;
            var since = pairClock - note.SaidAt;
            if (note.Near >= NoteAfter && Note != null && since >= NoteEvery && (!ReferenceEquals(why, note.Said) || since >= NoteSameEvery))
            {
                var (first, second) = a.Id < b.Id ? (a, b) : (b, a);
                Note.Invoke($"{first.Owner.Label} \"{first.Setup.Name}\" does not take {second.Owner.Label} \"{second.Setup.Name}\": {why}");
                (note.SaidAt, note.Said) = (pairClock, why);
            }

            handNotes[key] = note;
        }

        if (handNotes.Count > 64)
        {
            restKeys.Clear();
            restKeys.AddRange(handNotes.Keys);
            foreach (var key in restKeys)
            {
                if (handNotes[key].Step < stepCount && pairClock - handNotes[key].SaidAt > NoteSameEvery)
                    handNotes.Remove(key);
            }
        }
    }
}
