using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

// Holding and petting: a hand doing something on the skin of another body because its player said so,
// and the body giving under it. Whoever hosts the engine asks (HandState.Asked); everything here decides whether
// that may be, moves the arm, and lets the soft parts of the other body swing.
internal sealed partial class LinkEngine
{
    /// <summary> Holding and petting take part. Off, no act begins, and those going on end. </summary>
    public bool AllowActs { get; set; }

    /// <summary> The user's own hands may pet and hold the user's own body too (see <see cref="SelfWhyNot"/>). Off, no such act begins, and those going on end. </summary>
    public bool AllowSelfActs { get; set; }

    /// <summary> What landed in the last step: a pet getting to the skin. For a mark on screen and for telling pairs. </summary>
    public readonly List<ActLanded> Landed = new();

    /// <summary> The acts that began in the last step, each with the hand that does it. For telling pairs what the user's own hands do, as it starts. </summary>
    public readonly List<(HandState Hand, ActRun Act)> Began = new();

    /// <summary> True for an act pairs may hear of: one of the user's own two hands on somebody else. What the user does to their own body stays on this screen. </summary>
    public static bool ForPairs(HandState hand, ActRun act) => hand.Owner.IsLocal && hand.Standard && !ReferenceEquals(act.Target, hand.Owner);

    /// <summary> How long a hold goes on without a word from whoever asked for it, in seconds. A pair whose plugin went quiet lets go by itself. </summary>
    public const float HoldQuietMost = 3f;

    /// <summary> How long a pet that cannot be had just now is kept, in seconds. Past that it is dropped: nobody is petted for a click from a while ago. </summary>
    public const float AskKeptFor = 0.25f;

    /// <summary> How many pets one character lands in a second at the most. </summary>
    public const int ActsASecond = 5;

    /// <summary> How firm a pet is at the most, 0 to 1: whatever is asked, the knock of a pat never goes past this. </summary>
    public const float PetMost = 0.25f;

    /// <summary> How far a hold keeps on past the arm's reach, as a share of it, and for how long it may stay out there, in seconds. </summary>
    private const float ActStay = 1.2f, ActOutMost = 0.3f;

    /// <summary> How far past the arm's reach a pet's strokes may go while its body does not lean over, as a share of it (see <see cref="ActsOnItself"/>). </summary>
    private const float PetStay = 1.05f;

    /// <summary> How far from the middle of a place a hand may be asked to be, in metres along the skin; where it ends up is for the skin's map to say (<see cref="SkinMap"/>). </summary>
    public const float OnMost = SkinMap.OnMost;

    /// <summary> How far short of the skin a pet's palm may stop and still count as landed, in metres. </summary>
    private const float LandWithin = 0.06f;

    /// <summary> How fast an arm goes out to take hold, in metres a second, at the most, before it slows for the skin. </summary>
    private const float ActPace = 4f;

    /// <summary> How long a pat's mark on what its body feels takes to fade, in seconds. </summary>
    private const float PetFelt = 0.33f;

    /// <summary> How long a touch at a place for adults is felt as such, in seconds: an excited body trembles for it a moment longer than for a pat. </summary>
    private const float SensitiveFelt = 0.6f;

    /// <summary> True while an act has this hand: from the moment it is taken until the hand is back where the animation has it. </summary>
    public static bool ActHas(HandState hand) => hand.Act != null;

    /// <summary>
    /// This hand is away from whatever would hold it, for a moment: its character plays an emote, or its player has
    /// it hold or pet. Whatever held it lets go, nothing new takes it, and what it held it takes again right after.
    /// </summary>
    public static bool TakenAway(HandState hand) => EmoteHas(hand) || ActHas(hand);

    /// <summary>
    /// The two directions along the skin at a place, in the world, that "where on the place" and "which way" are
    /// counted in: the first to the body's own left where the skin faces front (and round the body from there), the
    /// second up along it. On top of the head, where up is the way the skin faces, the second is the body's front.
    /// </summary>
    public static void SkinFrame(SpotState spot, out Vector3 across, out Vector3 along)
    {
        var normal = spot.WorldOut;
        var up = Vector3.Transform(Vector3.UnitY, spot.FrameRot);
        across = Vector3.Cross(up, normal);
        if (across.LengthSquared() < 0.04f)
            across = Vector3.Transform(Vector3.UnitX, spot.FrameRot);

        across -= normal * Vector3.Dot(across, normal);
        across = across.LengthSquared() > 1e-8f ? Vector3.Normalize(across) : Vector3.UnitX;
        along = Vector3.Cross(normal, across);
    }

    /// <summary>
    /// Why this hand may not do this to this place right now, in a few words, or null when it may. The same answer
    /// for the user's own hand and for a pair's: whose body it is has switched the place on for it, the two may link
    /// at all, and what is for adults stays among adults. The user's own body only for the user's own hands, while
    /// <see cref="AllowSelfActs"/> is on: any of its places but those <see cref="SelfWhyNot"/> rules out, whatever
    /// others are allowed, where the hand gets to the point asked for without leaning over.
    /// </summary>
    /// <param name="going"> The act is going on already: reach is looked after by itself then, with a margin. </param>
    /// <param name="at"> On one's own body: the point on the place asked for, which the hand has to get to; the place's middle otherwise. </param>
    public string? WhyNot(HandState hand, Member target, SpotState spot, ActKind kind, List<Member> members, bool enabled, bool going = false, Vector3? at = null)
    {
        if (!enabled || !AllowActs)
            return "switched off";

        var owner = hand.Owner;
        if (!hand.Standard || !hand.Setup.Enabled || !hand.Found || !owner.Ready)
            return "no hand for it";

        var own = ReferenceEquals(target, owner);
        if ((own && !(owner.IsLocal && AllowSelfActs)) || !Contains(members, target) || !target.Spots.Contains(spot))
            return "no such place";
        if (!target.Ready || !spot.Found)
            return going ? null : "not here";
        if (own)
        {
            // Also for a hold moved on to such a place: it stays where it is instead.
            if (SelfWhyNot(hand, spot, keep: going) is { } selfWhy)
                return selfWhy;
        }
        else
        {
            if (!(kind == ActKind.Hold ? spot.Setup.Grab : spot.Setup.Pet))
                return "not allowed there";
            if (!MayLink(owner, target))
                return "not somebody to link with";
        }

        if (spot.Adult && (!AllowAdult || !owner.Setup.Adult || owner.NoAdult || target.NoAdult))
            return "adults only";
        if (spot.IsShaft && ShaftWhyNot(hand, spot, kind, going) is { } shaftWhy)
            return shaftWhy;
        if (going)
            return null;
        if (EmoteHas(hand))
            return "busy with an emote";
        var both = BothHands(hand, target);
        var point = own ? OwnPoint(hand, spot, at ?? spot.WorldPos) : spot.WorldPos;
        if (ArmWay(hand, point, keep: false, both) is { } way)
            return way;
        if (!Reaches(hand, point, 1f, both, lean: !own))
            return "out of reach";

        // One's own front faces away from one's own shoulders: the hand goes round to it, never through the body.
        if (!own && FarSideOf(spot, hand))
            return "on the far side";
        if (kind != ActKind.Hold && owner.ActTimes.Count >= ActsASecond)
            return "too many at once";
        return null;
    }

    /// <summary>
    /// How near its own shoulder a place on its own body may be for a hand to go to it, as a share of the arm's reach:
    /// as near as a hand is ever taken to its own shoulder (see <see cref="OutOfShoulder"/>). A hold that goes on keeps a
    /// little nearer.
    /// </summary>
    public const float SelfNearest = FoldShare, SelfNearestKeep = FoldShare * 0.85f;

    /// <summary>
    /// Why a hand may not go to a place on its own body, in a few words, or null when it may: a place on either arm,
    /// which moves with the arms; one on its back; or one nearer its own shoulder than <see cref="SelfNearest"/>. A
    /// hold that goes on (<paramref name="keep"/>) is let be a little further behind and nearer, as elsewhere.
    /// </summary>
    public static string? SelfWhyNot(HandState hand, SpotState spot, bool keep)
    {
        if (spot.OnArm)
            return "on an arm";
        if (spot.Setup.Template == PartTemplates.Back || BehindBack(hand, spot.WorldPos, keep))
            return "behind its own back";
        if (Vector3.Distance(hand.ShoulderPlain, spot.WorldPos) < hand.ReachWorld * (keep ? SelfNearestKeep : SelfNearest))
            return "too near its own shoulder";
        return null;
    }

    /// <summary>
    /// True when this hand gets to a place on its own body: <see cref="SelfWhyNot"/> has nothing against it and the
    /// point (as <see cref="OwnPoint"/> has it) is within reach without leaning over. For whoever turns the mouse into
    /// acts, to go by what the engine allows.
    /// </summary>
    public static bool ReachesOwn(HandState hand, SpotState spot, Vector3 point, float margin)
        => SelfWhyNot(hand, spot, keep: margin > 1f) == null && Reaches(hand, OwnPoint(hand, spot, point), margin, lean: false);

    /// <summary>
    /// The point a hand has to get to for a point on a place of its own body: the point itself; on a shaft, the point
    /// of its skin nearest that where the middle of a palm may be (see <see cref="ShaftRange"/>), on the side toward the
    /// hand's shoulder. The mouse and the engine both go by it, so what shows as in reach is what a hand goes to.
    /// </summary>
    public static Vector3 OwnPoint(HandState hand, SpotState spot, Vector3 point)
    {
        if (!spot.IsShaft || spot.ShaftCount < 2)
            return point;

        var (low, high) = ShaftRange(spot, HandWidth(hand));
        return ShaftNearSide(hand, spot, Math.Clamp(ShaftNearest(spot, point), low, MathF.Max(low, high)));
    }

    /// <summary>
    /// Settles, before any hand is handed out, which hands their players have for an act this frame: asks are taken
    /// or dropped, acts that may no longer be are sent back. An act takes its hand at once, from whatever has it.
    /// </summary>
    private void SettleActs(List<Member> members, bool enabled, float dt)
    {
        Landed.Clear();
        Began.Clear();
        foreach (var member in members)
        {
            // Where the lower spine and the shoulders are before anything leans this frame: what reach goes by.
            member.HasLeanPivot = false;
            if (member.Ready && member.Editor is { } body && body.Find("j_sebo_a") is { Valid: true } spine && body.TryGet(spine, out var lower))
            {
                member.LeanPivot = body.ToWorld(lower.Pos);
                member.HasLeanPivot = true;
            }

            foreach (var hand in member.Hands)
                hand.ShoulderPlain = hand.ShoulderWorld;

            member.GrabbedLevel = 0f;
            member.PetPulse *= MathF.Exp(-dt / PetFelt);
            if (member.PetPulse < 0.01f)
                member.PetPulse = 0f;
            member.Sensitive *= MathF.Exp(-dt / SensitiveFelt);
            if (member.Sensitive < 0.01f)
                member.Sensitive = 0f;

            for (var i = member.ActTimes.Count - 1; i >= 0; i--)
            {
                member.ActTimes[i] += dt;
                if (member.ActTimes[i] >= 1f)
                    member.ActTimes.RemoveAt(i);
            }
        }

        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
            {
                var ask = hand.Asked;
                if (ask != null)
                    ask.Quiet += dt;
                hand.RefusedFor += dt;

                if (hand.Act is { } act)
                {
                    if (act.Phase != ActPhase.Return)
                    {
                        var own = ReferenceEquals(act.Target, member);
                        var why = EmoteHas(hand) ? "an emote began" : WhyNot(hand, act.Target, act.Spot, act.Kind, members, enabled, going: true);
                        if (why == null && act.Kind == ActKind.Hold)
                        {
                            if (ask == null || ask.Serial != act.Serial)
                                why = "let go";
                            else if (ask.Quiet > HoldQuietMost)
                                why = "no word for a while";
                            else if (ReferenceEquals(ask.Spot, act.Spot))
                                (act.On, act.Pull) = (Within(ask.On), ask.Pull);
                            else if (ReferenceEquals(ask.Target, act.Target) && WhyNot(hand, ask.Target, ask.Spot, ActKind.Hold, members, enabled, going: true) == null
                                     && !(!own && ask.Spot.Found && hand.Found && FarSideOf(ask.Spot, hand)))
                                (act.Spot, act.On, act.Pull) = (ask.Spot, Within(ask.On), ask.Pull);

                            // Asked to move on to a place it may not be on, or one on the far side of the body, it stays where it is.

                            // Carried off out of reach: it keeps on a moment, then lets go. One's own body is not leaned over for.
                            var both = BothHands(hand, act.Target);
                            var far = act.Target.Ready && act.Spot.Found && hand.Found && !Reaches(hand, act.Point, ActStay, both, lean: !own);
                            act.OutFor = far ? act.OutFor + dt : 0f;
                            if (why == null && act.OutFor > ActOutMost)
                                why = (hand.Found ? ArmWay(hand, act.Point, keep: true, both) : null) ?? "out of reach";
                        }

                        // A pet on somebody else while a hand of the same body is on that body itself, so nothing leans:
                        // where the arm does not get to its strokes without it, it ends instead of stroking the air.
                        if (why == null && act.Kind != ActKind.Hold && !own && hand.Found && act.Target.Ready && act.Spot.Found && ActsOnItself(member)
                            && !Reaches(hand, act.Furthest, PetStay, BothHands(hand, act.Target), lean: false))
                            why = "out of reach";

                        if (why != null)
                            EndAct(hand, act, why);
                    }

                    // Another click on the place a pet is stroking: it strokes on, and that click is told like any other.
                    if (ask != null && ask.Serial != act.Serial && ActKinds.Played(ask.Kind) == ActKind.Tap && act.Kind == ActKind.Tap && act.Strokes > 1
                        && act.Phase is ActPhase.Out or ActPhase.Down or ActPhase.Stroke && ReferenceEquals(ask.Spot, act.Spot) && ReferenceEquals(ask.Target, act.Target)
                        && member.ActTimes.Count < ActsASecond)
                    {
                        var done = act.Phase == ActPhase.Stroke ? (int)(act.Time / act.StrokeFor) : 0;
                        act.Strokes = Math.Min(act.Strokes + 2, done + 1 + PetStrokes);
                        Began.Add((hand, new ActRun { Serial = ask.Serial, Kind = ActKind.Tap, Target = act.Target, Spot = act.Spot, On = act.On, Way = act.Way, Strength = act.Strength, Strokes = ask.Strokes }));
                        hand.ActSerial = ask.Serial;
                        hand.Asked = ask = null;
                        member.ActTimes.Add(0f);
                    }

                    // A new act while the last one is on its way back goes on from where the hand is. So does one while a pet
                    // goes on, at any moment of it: a pet is unhurried, and nobody waits for it to end before the next thing.
                    if (ask != null && ask.Serial != act.Serial && ask.Serial != hand.ActSerial
                        && (act.Phase == ActPhase.Return || act.Kind == ActKind.Tap))
                        BeginOrSayWhyNot(hand, ask, members, enabled);
                }
                else if (ask != null && ask.Serial != hand.ActSerial)
                {
                    BeginOrSayWhyNot(hand, ask, members, enabled);
                }

                // What could not be had is not kept for later, and a hold nobody speaks for any more is forgotten.
                ask = hand.Asked;
                if (ask != null && (hand.Act == null || hand.Act.Serial != ask.Serial) && ask.Quiet > (ask.Kind == ActKind.Hold ? HoldQuietMost : AskKeptFor))
                    hand.Asked = null;
            }
        }

        // Two hands of one body on one shaft go together.
        PairShaftActs(members, dt);

        // How far each upper body leans over for what its hands are at: toward a place the straight arm falls short of.
        // Not at all while a hand is on its own body: leaning over would carry that hand away from the place, also
        // when it leans for the other hand.
        foreach (var member in members)
        {
            member.LeanWanted = Vector3.Zero;
            if (member.Editor is not { } editor || !member.HasLeanPivot || ActsOnItself(member))
                continue;

            var most = LeanMost;
            foreach (var hand in member.Hands)
            {
                if (hand.Act is not { } act || act.Phase == ActPhase.Return || !hand.Found)
                    continue;

                var point = act.Furthest;
                var deepest = LeanMostFor(hand, point);
                LeanFor(member.LeanPivot, hand.ShoulderPlain, hand.ReachWorld * LeanReach, point, out var lean, deepest);
                member.LeanWanted += editor.DirectionToModel(lean);
                most = MathF.Max(most, deepest);
            }

            member.LeanWanted = Capped(member.LeanWanted, most * DeformMath.RadiansPerDegree);
        }
    }

    /// <summary> How far an upper body leans over to bring a hand to a place, in degrees, at the most; and for a place near the floor, such as a foot, how much further it bends over. </summary>
    public const float LeanMost = 30f, LeanLowMore = 25f;

    /// <summary>
    /// How far an upper body may lean over for a point, in degrees: <see cref="LeanMost"/>, and further for a point near
    /// the floor its own feet are on, as anybody sitting or kneeling by somebody's feet bends over for them. Only as
    /// far as it has to, as always.
    /// </summary>
    public static float LeanMostFor(HandState hand, Vector3 point)
    {
        if (hand.Owner.Editor is not { } editor)
            return LeanMost;

        var above = Vector3.Dot(point - editor.RootPosition, editor.DirectionToWorld(Vector3.UnitY)) / MathF.Max(editor.WorldPerModel, 0.1f);
        return LeanMost + LeanLowMore * (1f - DeformMath.SmoothStep(0.2f, 0.4f, above));
    }

    /// <summary> The share of the arm's reach a lean brings the place within: near enough that the arm does not have to lock straight. </summary>
    private const float LeanReach = 0.93f;

    /// <summary>
    /// How the upper body has to lean, about the lower spine, for a shoulder to come within <paramref name="reach"/>
    /// of a point: an axis as long as the angle in radians, in the world, never more than <see cref="LeanMost"/>.
    /// False when the point stays out of reach even so. A low place, such as a hip beside one, is reached by leaning
    /// over as anybody would, instead of not at all.
    /// </summary>
    public static bool LeanFor(Vector3 pivot, Vector3 shoulder, float reach, Vector3 point, out Vector3 lean, float mostDegrees = LeanMost)
    {
        lean = Vector3.Zero;
        var most = mostDegrees * DeformMath.RadiansPerDegree;
        var arm = shoulder - pivot;
        var to = point - pivot;
        var (armLength, toLength) = (arm.Length(), to.Length());
        if (Vector3.Distance(shoulder, point) <= reach)
            return true;
        if (armLength < 1e-4f || toLength < 1e-4f || !(reach > 0f))
            return false;

        // Turning the shoulder toward the point about the pivot brings it closest when it lies on the line to it.
        var between = MathF.Acos(Math.Clamp(Vector3.Dot(arm, to) / (armLength * toLength), -1f, 1f));
        var cosine = (armLength * armLength + toLength * toLength - reach * reach) / (2f * armLength * toLength);
        var needed = cosine >= 1f ? float.MaxValue : between - MathF.Acos(Math.Clamp(cosine, -1f, 1f));
        var axis = Vector3.Cross(arm, to);
        if (axis.LengthSquared() < 1e-10f)
            return false;

        lean = Vector3.Normalize(axis) * Math.Clamp(needed, 0f, MathF.Min(most, between));
        return needed <= most;
    }

    /// <summary>
    /// True when this hand gets to a point, leaning its body over if it has to and may (<paramref name="lean"/>; never
    /// while a hand is on its own body, see <see cref="ActsOnItself"/>); <paramref name="margin"/> above 1 allows for a
    /// place it already has; <paramref name="both"/>: one of two hands at it together (see <see cref="AcrossBody"/>).
    /// </summary>
    public static bool Reaches(HandState hand, Vector3 point, float margin, bool both = false, bool lean = true)
    {
        // An arm does not go behind its own back or through its own body, however near the place is.
        if (ArmWay(hand, point, keep: margin > 1f, both) != null)
            return false;

        // From the shoulder as it is before anything leans this frame, so a lean already there is not counted twice.
        var reach = hand.ReachWorld * margin;
        return Vector3.Distance(hand.ShoulderPlain, point) <= reach
               || (lean && hand.Owner.HasLeanPivot && !ActsOnItself(hand.Owner) && LeanFor(hand.Owner.LeanPivot, hand.ShoulderPlain, reach, point, out _, LeanMostFor(hand, point)));
    }

    /// <summary> True while a hand of this body pets or holds the body itself: the body does not lean over then, for either hand. </summary>
    public static bool ActsOnItself(Member member)
    {
        foreach (var hand in member.Hands)
        {
            if (hand.Act is { Phase: not ActPhase.Return } act && ReferenceEquals(act.Target, member))
                return true;
        }

        return false;
    }

    /// <summary>
    /// True when the other hand of this hand's body is at the same body too, or asked to be: both hands at it together,
    /// on one place or on two side by side, whoever's hands they are (a pair's are told one ask at a time). Never on
    /// its own body, where each hand keeps to its own side.
    /// </summary>
    private static bool BothHands(HandState hand, Member target)
    {
        if (ReferenceEquals(hand.Owner, target) || OtherArm(hand) is not { } other)
            return false;
        return (other.Act is { Phase: not ActPhase.Return } act && ReferenceEquals(act.Target, target))
               || (other.Asked is { } ask && ReferenceEquals(ask.Target, target));
    }

    /// <summary> True when a point is within the arm's reach from its shoulder as it is before anything leans this frame. </summary>
    private static bool InPlainReach(HandState hand, Vector3 point) => Vector3.Distance(hand.ShoulderPlain, point) <= hand.ReachWorld;

    /// <summary> True when a pet on its own body may stroke to a point: within reach without leaning over, and no nearer its shoulder than a hand is taken (see <see cref="FoldShare"/>). </summary>
    private static bool OwnStroke(HandState hand, Vector3 point)
    {
        var apart = Vector3.Distance(hand.ShoulderPlain, point);
        return apart <= hand.ReachWorld && apart >= hand.ReachWorld * FoldShare;
    }

    private static Vector2 Within(Vector2 on)
    {
        if (!float.IsFinite(on.X + on.Y))
            return Vector2.Zero;

        var length = on.Length();
        return length > OnMost ? on * (OnMost / length) : on;
    }

    /// <summary>
    /// Begins what a hand is asked for if it may be. If not, the log is told why, once: whoever wonders afterwards why
    /// a pet or a hold of theirs or of a pair's never showed finds the reason there.
    /// </summary>
    private void BeginOrSayWhyNot(HandState hand, ActAsk ask, List<Member> members, bool enabled)
    {
        // On one's own body the hand has to get to where on the place it is asked to be, not only to its middle; on a
        // shaft, to where along it it was asked for, as the mouse has it.
        Vector3? at = null;
        if (ReferenceEquals(ask.Target, hand.Owner) && ask.Spot.Found && ask.Spot.IsShaft)
        {
            at = ShaftAt(ask.Spot, Math.Clamp(ask.Spot.ShaftLength * 0.5f + Within(ask.On).Y, 0f, ask.Spot.ShaftLength)).At;
        }
        else if (ReferenceEquals(ask.Target, hand.Owner) && ask.Spot.Found && Contains(members, ask.Target))
        {
            var map = SkinFor(hand.Owner, ask.Target, ask.Kind == ActKind.Hold);
            var node = map.IndexOf(ask.Spot);
            if (node >= 0 && map.At(node, Within(ask.On)) is { } here)
                at = here.At;
        }

        var why = WhyNot(hand, ask.Target, ask.Spot, ask.Kind, members, enabled, at: at);
        if (why == null)
        {
            BeginAct(hand, ask);
            return;
        }

        if (hand.Refused == why && hand.RefusedFor < 2f)
            return;

        (hand.Refused, hand.RefusedFor) = (why, 0f);
        var what = ask.Kind == ActKind.Hold ? "take hold of" : "pet";
        Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" does not {what} {ask.Target.Label} \"{ask.Spot.Setup.Name}\" ({why})");
    }

    /// <summary> Takes the hand for an act, at once: what held it is remembered and lets go, and the act goes on from where the hand is shown. </summary>
    private void BeginAct(HandState hand, ActAsk ask)
    {
        // What the hand held it takes again right after, as after an emote. A place the user put it on keeps it by itself.
        if (hand.Act == null)
        {
            if (hand.Partner is { } partner)
            {
                (hand.ResumeHand, hand.ResumeSpot, hand.ResumeOwn, hand.ResumeLeft) = (partner, null, true, ResumeGrace);
                (partner.ResumeHand, partner.ResumeSpot, partner.ResumeOwn, partner.ResumeLeft) = (hand, null, false, ResumeGrace);
            }
            else if (hand.Spot is { } resting && !ReferenceEquals(resting, hand.PinOwner) && !hand.SpotPinned)
            {
                (hand.ResumeHand, hand.ResumeSpot, hand.ResumeOwn, hand.ResumeLeft) = (null, resting, true, ResumeGrace);
            }
        }

        // Where the hand was shown a frame ago: where a hold or a hug had it, or where the animation has it.
        // Anything but a hold is a pet, a slap from an older pair's plugin too.
        var shown = hand.ShownStep == stepCount - 1;
        var kind = ActKinds.Played(ask.Kind);
        var strength = float.IsFinite(ask.Strength) ? Math.Clamp(ask.Strength, 0f, 1f) : 0f;
        var act = new ActRun
        {
            Serial = ask.Serial,
            Kind = kind,
            Target = ask.Target,
            Spot = ask.Spot,
            On = Within(ask.On),
            Way = float.IsFinite(ask.Way.X + ask.Way.Y) && ask.Way.LengthSquared() > 1e-6f ? Vector2.Normalize(ask.Way) : Vector2.Zero,
            Strength = kind == ActKind.Tap ? MathF.Min(strength, PetMost) : strength,
            Pull = ask.Pull,
            Strokes = kind != ActKind.Tap ? 0 : ask.Strokes <= 0 ? PetStrokes : Math.Min(ask.Strokes, PetStrokesMost),
            StrokeFor = ask.Strokes == 1 ? PatStrokeFor : PetStrokeFor,
            Phase = kind == ActKind.Hold ? ActPhase.Held : ActPhase.Out,
            FromModel = shown ? hand.ShownGripModel : hand.GripModel,
            FromPalm = shown ? hand.ShownPalmModel : hand.PalmModel,
            FromFingers = shown ? hand.ShownFingersModel : hand.FingersModel,
        };

        act.GoalModel = act.FromModel;
        (act.GoalPalm, act.GoalFingers) = (act.FromPalm, act.FromFingers);
        if (hand.WristStep == stepCount - 1)
            (act.FromJoint, act.FromJointSet) = (hand.WristJoint, true);
        (act.Point, act.Normal) = (ask.Spot.WorldPos, ask.Spot.WorldOut);
        act.Furthest = act.Point;

        hand.Act = act;
        hand.ActSerial = ask.Serial;
        Began.Add((hand, act));

        // A pet is taken once and counted as it sets off, so two hands setting off together both count.
        if (kind != ActKind.Hold)
        {
            hand.Asked = null;
            hand.Owner.ActTimes.Add(0f);
        }

        // Whatever had the hand has it no longer; the arm itself goes on from where it was.
        hand.Partner = hand.Wanted = null;
        hand.Spot = hand.WantedSpot = null;
        hand.SpotPinned = hand.Hugging = hand.Holding = false;
        hand.TouchTargetValid = hand.HugTargetValid = hand.FoldHeld = false;
        hand.HeldGap = -1f;
        hand.LetGoShare = hand.LetGoShareVelocity = 0f;
        (hand.Weight, hand.WeightVelocity) = (1f, 0f);

        if (kind == ActKind.Hold)
            Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" takes hold of {ask.Target.Label} \"{ask.Spot.Setup.Name}\"");
    }

    private void EndAct(HandState hand, ActRun act, string why)
    {
        if (act.Phase == ActPhase.Return)
            return;

        if (act.Kind == ActKind.Hold)
            Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" lets go of {act.Target.Label} \"{act.Spot.Setup.Name}\" ({why})");
        else if (!act.Landed)
            Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" does not get to {act.Target.Label} \"{act.Spot.Setup.Name}\" ({why})");

        act.Why = why;
        act.Phase = ActPhase.Return;
        act.Time = 0f;
    }

    /// <summary>
    /// A hand in the middle of an act. A pet comes down softly, strokes back and forth along the skin and lifts off.
    /// A hold goes onto the skin, closes, and from then on glides to wherever on the allowed skin it is asked to be,
    /// taking the skin along. Either way this is the only thing that moves the arm meanwhile.
    /// </summary>
    private void UpdateAct(HandState hand, float blendTime, float dt)
    {
        var act = hand.Act!;
        hand.Holding = hand.Hugging = false;
        if (!hand.Found || !hand.Owner.Ready)
        {
            // Its own character is not drawn: there is no arm to bring back.
            hand.Act = null;
            hand.Weight = hand.WeightVelocity = 0f;
            return;
        }

        var editor = hand.Owner.Editor!;
        var target = act.Target;
        var spot = act.Spot;
        var there = target.Ready && spot.Found;

        // The skin the hand may be on for this, as the body's owner has it: the place itself, and on from it to its neighbours.
        SkinMap? map = null;
        var node = -1;
        if (there)
        {
            map = SkinFor(hand.Owner, target, act.Kind == ActKind.Hold);
            node = map.IndexOf(spot);
            there = node >= 0;
        }

        if (!there && act.Phase != ActPhase.Return)
            EndAct(hand, act, "not here any more");

        // A shaft is not skin to slide over but a line to go round and along (see Stroke.cs).
        var shaft = there && spot.IsShaft;
        if (shaft)
            UpdateShaftRun(hand, act, spot, dt);

        // A point on that skin, moved by how the skin itself has given; where the body is not drawn, where it was last.
        // Where a chest's outer skin was measured, out onto it as giving has moved and turned that skin.
        var shift = there ? SkinShift(target, spot) : Vector3.Zero;
        var outer = there && !shaft && Profiled(target);
        Vector3 Skin(Vector2 on, out Vector3 facing)
        {
            if (shaft)
                return ShaftSkin(act, spot, on, out facing, out _);

            if (there && map!.At(node, on) is { } found)
            {
                facing = found.Out;
                if (!outer)
                    return found.At + shift;

                return RaiseOntoSkin(target, found.At + shift, ref facing);
            }

            facing = act.Normal;
            return act.Point;
        }

        Vector3 AlongSkin(Vector2 on, Vector2 way)
        {
            if (!there || way == Vector2.Zero)
                return Vector3.Zero;

            Skin(on, out var facing);
            var step = map!.Slope(node, on, way);
            step -= facing * Vector3.Dot(step, facing);
            return step.LengthSquared() > 1e-10f ? Vector3.Normalize(step) : Vector3.Zero;
        }

        // Which way a pet strokes, settled once the place is seen: as asked, or as that part of a body is stroked.
        var own = ReferenceEquals(target, hand.Owner);
        if (there && !act.LineSet)
        {
            act.LineSet = true;
            if (act.Kind == ActKind.Tap)
            {
                act.Line = act.Way != Vector2.Zero ? act.Way : map!.LineOf(node);
                act.StrokeReach = map!.Nodes[node].Radius * (act.Strokes <= 1 ? 0.35f : 0.6f);

                // On one's own body the strokes stay where the arm gets without leaning over, and no nearer its shoulder than a
                // hand is ever taken (see OutOfShoulder), where the hand would stand off the skin: shorter where they would not.
                for (var k = 0; own && !shaft && k < 4 && !(OwnStroke(hand, Skin(act.On - act.Line * act.StrokeReach, out _)) && OwnStroke(hand, Skin(act.On + act.Line * act.StrokeReach, out _))); k++)
                    act.StrokeReach *= 0.5f;
            }
        }

        var palmOut = HandShape.HalfThickness * hand.PalmLength;

        // A pet presses into the skin a little; a hand round a shaft never does. Round a shaft the fingers close as firmly as a hold's.
        // On a chest's measured outer skin the palm stays on it: the skin giving under it is the dent.
        var press = shaft ? -ShaftClear : outer && spot.ProfileShare > 0f ? PetPress * (1f - spot.ProfileShare) : PetPress;
        var petCurl = shaft ? HoldCurl : PetCurl;
        var from = editor.ToWorld(act.FromModel);
        var fold = hand.ReachWorld * FoldShare;
        var side = RoundSide(hand, editor);
        act.Time += dt;

        var point = Skin(act.On, out var normal);
        var desired = point + normal * palmOut;
        var curl = 0f;
        var glide = 0f;
        var lands = false;
        ActPhase? next = null;
        switch (act.Phase)
        {
            case ActPhase.Out:
            {
                // To just above the skin where the first stroke begins.
                point = Skin(act.On - act.Line * act.StrokeReach, out normal);
                desired = point + normal * (palmOut + PetHover);
                if (act.OutTime <= 0f)
                    act.OutTime = MathF.Max(0.3f, Vector3.Distance(from, desired) / PetPace);

                act.FromShare = 1f - DeformMath.SmoothStep(0f, act.OutTime, act.Time);
                if (act.Time >= act.OutTime)
                {
                    act.FromShare = 0f;

                    // The other hand of a pair on a shaft not there yet: this one waits above it, and the two come down together.
                    if (!(shaft && act.ShaftMate is { Phase: ActPhase.Out }))
                        next = ActPhase.Down;
                }

                break;
            }

            case ActPhase.Down:
            {
                // Down onto the skin, softly.
                point = Skin(act.On - act.Line * act.StrokeReach, out normal);
                var share = Math.Clamp(act.Time / PetSettle, 0f, 1f);
                var down = DeformMath.SmoothStep(0f, 1f, share);
                desired = point + normal * (palmOut + PetHover * (1f - down) - press * down);
                curl = petCurl * down;
                if (share >= 1f)
                {
                    lands = true;
                    next = ActPhase.Stroke;
                }

                break;
            }

            case ActPhase.Stroke:
            {
                // Back and forth along the skin: slow at either end, and it ends at one of them. On a shaft, as its
                // plan of strokes has it (ShaftStrokes): base to over the tip, with play near the tip now and then.
                var all = act.Strokes * act.StrokeFor;
                if (shaft)
                {
                    act.ShaftPlan ??= ShaftStrokes(act.Strokes, act.ShaftMate is { } m ? Math.Min(act.Serial, m.Serial) : act.Serial);
                    all = ShaftPlanLength(act.ShaftPlan) * act.StrokeFor;
                }

                var time = MathF.Min(act.Time, all);
                var across = -act.StrokeReach * MathF.Cos(MathF.PI * time / act.StrokeFor);
                var shaftSpeed = 0f;
                if (shaft && act.ShaftPlan != null)
                {
                    var (along, twist, tip, pace) = ShaftPlanAt(act.ShaftPlan, time / act.StrokeFor);
                    var range = act.ShaftHigh - act.ShaftLow;
                    // A turn round the tip is for a hand alone there, with the tip out: beside another, its thumb would
                    // go into it; at the entrance of a socket the shaft is in, the fingers would go round into the socket.
                    // Not for a stretch cut short of the tip, where there is no tip to turn round.
                    var outside = spot.ShaftOutside >= spot.ShaftLength - 1e-3f && !act.ShaftShort;
                    act.ShaftTwist = act.ShaftMate == null && outside ? twist : 0f;
                    tip &= outside;
                    shaftSpeed = pace * range / act.StrokeFor;

                    // Two hands part for play near the tip: the one nearer the base slides down to keep it, the other plays
                    // over the top where both were, and they come together again for the long strokes. Either way the one
                    // nearer the tip is where the plan has it.
                    var middle = act.ShaftLow + along * range;
                    act.ShaftTipWeight += ((tip && act.ShaftMate != null ? 1f : 0f) - act.ShaftTipWeight) * (dt > 0f ? 1f - MathF.Exp(-dt / ShaftPartTime) : 1f);
                    act.ShaftSpread = act.ShaftTipWeight * along * range * 0.5f;
                    middle -= act.ShaftSpread;
                    across = middle - (act.On.Y + spot.ShaftLength * 0.5f);
                }

                var on = act.On + act.Line * across;
                point = Skin(on, out normal);
                desired = point + normal * (palmOut - press);
                curl = petCurl;
                if (shaft)
                {
                    // However slowly it goes, lingering over the tip or turning round it, it is petted all the while.
                    ShaftGive(target, spot, act, normal, 0.6f + 0.4f * Math.Clamp(MathF.Max(MathF.Abs(shaftSpeed), MathF.Abs(act.ShaftTwist)) / 0.4f, 0f, 1f), stroking: true);
                }
                else if (there)
                {
                    var speed = act.StrokeReach * MathF.PI / act.StrokeFor * MathF.Sin(MathF.PI * time / act.StrokeFor);
                    PressGive(target, spot, act, point, normal, AlongSkin(on, act.Line) * speed);
                }

                if (act.Time >= all)
                {
                    act.EndOn = on;
                    next = ActPhase.Lift;
                }

                break;
            }

            case ActPhase.Lift:
            {
                // Off the skin, softly.
                var share = Math.Clamp(act.Time / PetLift, 0f, 1f);
                var up = DeformMath.SmoothStep(0f, 1f, share);
                point = Skin(act.EndOn, out normal);
                desired = point + normal * (palmOut + PetHover * up - press * (1f - up));
                curl = petCurl * (1f - up);
                if (share >= 1f)
                    next = ActPhase.Return;
                break;
            }

            case ActPhase.Held:
            {
                // Where it is asked to be, followed softly: a mouse moves in steps, and what a pair says comes a few times a second.
                var speed = 0f;
                var drag = Vector3.Zero;
                if (shaft)
                {
                    // Along the shaft only, always on it, however it bends meanwhile.
                    point = Skin(new Vector2(0f, ShaftHoldOn(hand, act, spot, dt)), out normal);
                    speed = MathF.Abs(act.ShaftHoldVelocity);
                }
                else if (there && target.Editor is { } theirs)
                {
                    var (wanted, facing) = (theirs.ToModel(point), theirs.DirectionToModel(normal));
                    if (!act.SkinSet)
                    {
                        (act.SkinModel, act.SkinVelocity, act.SkinOut, act.SkinSet) = (wanted, Vector3.Zero, facing, true);
                    }
                    else
                    {
                        // Unhurried over a long way, as when the hand is asked to be on another part of the body all at once:
                        // it sets off gently and is there in a moment, instead of leaping.
                        var away = Vector3.Distance(act.SkinModel, wanted) * theirs.WorldPerModel / HoldLongWay;
                        var pace = (hand.Owner.IsLocal ? HoldFollow : HoldFollowFar) / (1f + away * away);
                        DeformMath.Spring(ref act.SkinModel, ref act.SkinVelocity, wanted, pace, 1f, dt);
                        var turned = Vector3.Lerp(act.SkinOut, facing, 1f - MathF.Exp(-pace * dt));
                        act.SkinOut = turned.LengthSquared() > 1e-8f ? Vector3.Normalize(turned) : facing;
                        if (!float.IsFinite(act.SkinModel.X + act.SkinModel.Y + act.SkinModel.Z + act.SkinVelocity.X + act.SkinVelocity.Y + act.SkinVelocity.Z))
                            (act.SkinModel, act.SkinVelocity, act.SkinOut) = (wanted, Vector3.Zero, facing);
                    }

                    point = theirs.ToWorld(act.SkinModel);
                    normal = theirs.DirectionToWorld(act.SkinOut);
                    speed = act.SkinVelocity.Length() * theirs.WorldPerModel;
                    glide = Vector3.Distance(act.SkinModel, wanted) * theirs.WorldPerModel;

                    // Gliding from one point of the skin to another, the hand goes over the outer skin, not straight through it.
                    if (outer)
                        point = RaiseOntoSkin(target, point, ref normal);

                    // The skin goes along with a hand that moves over it, a little, and comes back as the hand moves on.
                    drag = Capped(act.SkinVelocity * (theirs.WorldPerModel * HoldDrag), 0.04f);
                }

                desired = point + normal * palmOut;
                if (act.OutTime <= 0f)
                    act.OutTime = MathF.Max(0.15f, Vector3.Distance(from, desired) / (ActPace * 0.6f));

                act.FromShare = 1f - DeformMath.SmoothStep(0f, act.OutTime, act.Time);
                var on = 1f - act.FromShare;

                // Closed while it stays, more open while it moves across; round a shaft, closed all the while.
                curl = HoldCurl * on * (shaft ? 1f : 1f - 0.5f * DeformMath.SmoothStep(0.06f, 0.45f, speed));
                if (on > 0.7f && there)
                    HoldGive(target, spot, act, point, on, shaft ? Vector3.Zero : act.Pull + drag);
                if (on > 0.7f && shaft)
                    ShaftGive(target, spot, act, normal, 0.5f + 0.5f * Math.Clamp(speed / 0.3f, 0f, 1f), stroking: false);
                break;
            }
        }

        (act.Point, act.Normal) = (point, normal);
        if (shaft)
            act.ShaftS = ShaftNearest(spot, point);
        var contact = point + normal * palmOut;

        // A pet's body leans for the far end of its strokes all the while, not back and forth with each of them.
        act.Furthest = point;
        if (there && act.Kind == ActKind.Tap && act.LineSet && act.Phase != ActPhase.Return)
        {
            var (one, two) = (Skin(act.On - act.Line * act.StrokeReach, out _), Skin(act.On + act.Line * act.StrokeReach, out _));
            act.Furthest = Vector3.DistanceSquared(one, hand.ShoulderPlain) > Vector3.DistanceSquared(two, hand.ShoulderPlain) ? one : two;
        }

        Vector3 goal, palm, fingers;
        var lie = default(SkinLie);
        if (act.Phase == ActPhase.Return && !lands)
        {
            // Back to the animation from where the act last had the hand, which goes along with its own body.
            // A hand that petted takes its time; one that held is back sooner.
            var pull = Vector3.Distance(hand.GripWorld, editor.ToWorld(act.GoalModel));
            var unhurried = act.Kind == ActKind.Tap ? MathF.Min(pull * 0.7f, 0.5f) : MathF.Min(pull * 0.4f, 0.25f);

            // A wrist that has far to turn back to the animation's is given the time a wrist takes for it, so it gets there
            // as the arm does rather than being hurried at the end.
            if (act.EndJointSet && !shaft)
            {
                var animatedJoint = Quaternion.Normalize(Quaternion.Conjugate(hand.RestLower.Rot) * hand.RestEnd.Rot);
                var left = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(act.EndJoint, animatedJoint)))) / DeformMath.RadiansPerDegree;
                unhurried = MathF.Max(unhurried, left / ReturnWristPace);
            }

            hand.Weight = DeformMath.Ease(hand.Weight, 0f, ref hand.WeightVelocity, dt, MathF.Max(blendTime, 0.2f) + unhurried);
            if (hand.Weight <= 0f)
            {
                hand.Act = null;
                hand.Weight = hand.WeightVelocity = 0f;
                return;
            }

            goal = editor.ToWorld(act.GoalModel);
            (palm, fingers) = (act.GoalPalm, act.GoalFingers);
            curl = act.Curl * hand.Weight;

            // Off the skin, the hand keeps its turn against the forearm as the act last had it, fading to the animation's
            // as the arm comes back: not its palm turned to the place while the arm swings away under it.
            if (!shaft && act.EndJointSet)
                (lie.KeepJoint, lie.Joint, lie.Forearm, lie.Spring) = (true, act.EndJoint, act.EndForearm, true);
        }
        else
        {
            (hand.Weight, hand.WeightVelocity) = (1f, 0f);
            act.Curl = DeformMath.Ease(act.Curl, curl, ref act.CurlVelocity, dt, 0.1f);
            curl = act.Curl;

            // Palm to the skin, fingers on from the forearm, so the wrist stays as a wrist goes (see HandShape.OnSkin); a
            // hand that holds a limb or a waist has them across it as far as the wrist lets it, to go round.
            palm = editor.DirectionToModel(-normal);
            fingers = Vector3.Zero;
            var reach = point - hand.ShoulderWorld;
            if (shaft)
                reach = HoldFingersWay(hand, act, spot, normal, reach, editor, dt, ShaftAt(spot, act.ShaftS).Way);
            else if (act.Kind == ActKind.Hold && act.Phase == ActPhase.Held && there)
                reach = HoldFingersWay(hand, act, spot, normal, reach, editor, dt);

            if (!shaft && hand.HasPalm)
            {
                // Once on the skin, it never goes round the other way: only on its way there, while the arm swings.
                lie.On = lie.Spring = true;
                lie.Pet = act.Kind == ActKind.Tap;
                lie.Curl = lie.Pet ? curl : 0f;
                lie.TurnOver = act.FromShare > 0f || act.Phase is ActPhase.Out;
                lie.Normal = editor.DirectionToModel(normal);
                lie.Wanted = act.Kind == ActKind.Hold && act.Phase == ActPhase.Held && there && TrunkOrLimb(spot) != Vector3.Zero ? editor.DirectionToModel(reach) : Vector3.Zero;
                lie.Lift = true;
                lie.Surface = there ? GripOf(spot, point, normal, editor) : new GripSurface { Point = editor.ToModel(point), Normal = lie.Normal };
                lie.Out = palmOut / MathF.Max(editor.WorldPerModel, 1e-4f);
                lie.LiftShare = 1f - act.FromShare;
                lie.FromShare = act.FromJointSet ? 0f : act.FromShare;
                (lie.Approach, lie.FromPalm, lie.FromFingers, lie.Toward) = (act.FromShare, act.FromPalm, act.FromFingers, act.GoalFingers);
            }

            var flat = reach - normal * Vector3.Dot(reach, normal);
            if (flat.LengthSquared() > 1e-6f)
            {
                fingers = editor.DirectionToModel(Vector3.Normalize(flat));

                // Round a shaft the hand sits back toward its wrist, across the shaft, so the shaft is under the bases of the fingers.
                if (shaft)
                {
                    var way = ShaftAt(spot, act.ShaftS).Way;
                    var back = flat - way * Vector3.Dot(flat, way);
                    if (back.LengthSquared() > 1e-8f)
                        desired -= Vector3.Normalize(back) * ShaftGripShift(hand, spot, act.ShaftS);

                    // Out from it by as much as the palm, turned as the wrist turned it last frame, would go into it there, where
                    // the shaft bends or the wrist could not turn the palm flat to it, and by what was still left over then; and
                    // along it by as far as the palm ended up from where it was to be.
                    var (palmWas, fingersWas) = hand.ShownStep == stepCount - 1 && hand.ShownPalmModel != Vector3.Zero && hand.ShownFingersModel != Vector3.Zero
                        ? (editor.DirectionToWorld(hand.ShownPalmModel), editor.DirectionToWorld(hand.ShownFingersModel))
                        : (-normal, Vector3.Normalize(flat));
                    desired += normal * (act.ShaftPush + PalmIntoShaft(hand, spot, desired, -palmWas, fingersWas)) + way * act.ShaftSlide;
                }
            }

            // From where the hand was as the act took it, round the shoulder rather than through it.
            goal = desired;
            if (act.FromShare > 0f)
            {
                goal = Round(hand.ShoulderWorld, from, desired, 1f - act.FromShare, fold, side);
                palm = MixDirection(palm, act.FromPalm, act.FromShare);
                fingers = MixDirection(fingers, act.FromFingers, act.FromShare);
            }

            act.GoalModel = editor.ToModel(goal);
            (act.GoalPalm, act.GoalFingers) = (palm, fingers);
        }

        var facingPalm = hand.HasPalm && (palm != Vector3.Zero || lie.On || lie.KeepJoint);
        var grip = Round(hand.ShoulderWorld, hand.GripWorld, InReach(hand, goal), hand.Weight, fold, side);

        // Large breasts on the way: the elbow goes round them (WriteArm), and the hand's way passes them, as wide as the
        // hand is while it travels, never moving where it ends up. The push out comes and goes softly, never in a frame:
        // as a hold sets off for another place, or an act takes a hand that rested on a breast.
        var room = !shaft ? RoomFor(hand, target, there ? spot : null) : default;
        var push = Vector3.Zero;
        if (room.Count > 0)
        {
            var travels = act.Phase == ActPhase.Return ? DeformMath.SmoothStep(0f, 0.3f, hand.Weight) : act.FromShare > 0f ? act.FromShare : DeformMath.SmoothStep(GlideFrom, GlideTo, glide);
            if (travels > 0f)
            {
                var perModel = 1f / MathF.Max(editor.WorldPerModel, 1e-4f);
                var radius = (palmOut + (0.5f * hand.PalmLength - palmOut) * travels) * perModel;
                var way = room.OutOf(editor.ToModel(grip), radius, act.Phase == ActPhase.Return ? 0f : act.FromShare, out var depth);
                if (depth > 0f && float.IsFinite(depth + way.X + way.Y + way.Z))
                    push = way * (depth * DeformMath.SmoothStep(0f, 0.2f, travels));
            }
        }

        var pushed = hand.WayPushStep == stepCount - 1 ? hand.WayPush : Vector3.Zero;
        if (dt > 0f)
        {
            var step = (push - pushed) * (1f - MathF.Exp(-dt / PushSettle));
            var most = PushFastest / MathF.Max(editor.WorldPerModel, 1e-4f) * dt;
            pushed += step.Length() > most ? step * (most / step.Length()) : step;
        }

        // Gone by the time the hand is back.
        if (act.Phase == ActPhase.Return)
            pushed *= DeformMath.SmoothStep(0f, 0.1f, hand.Weight);
        (hand.WayPush, hand.WayPushStep) = (float.IsFinite(pushed.X + pushed.Y + pushed.Z) ? pushed : Vector3.Zero, stepCount);
        if (hand.WayPush != Vector3.Zero)
            grip += editor.DirectionToWorld(hand.WayPush) * editor.WorldPerModel;

        hand.Pull = Vector3.Distance(hand.GripWorld, grip);

        // On its own body the elbow goes out to the arm's own side and a little down, never in across the body. Only once
        // the act has had the arm a frame: from there it swings round at an arm's own pace, not in one frame from where
        // the animation has it.
        var elbowWay = own && hand.ArmStep >= stepCount - 1 ? new Vector3(hand.IsRight ? -1f : 1f, -0.35f, -0.1f) : Vector3.Zero;
        var shortfall = WriteArm(hand, editor.ToModel(grip), facingPalm ? palm : Vector3.Zero, facingPalm ? fingers : Vector3.Zero, facingPalm, hand.Weight, stepCount, dt, sideHint: elbowWay, softReach: true, lie: lie, room: room);
        if (lie.On)
        {
            // What it comes back from, should the act end: the hand as it lay, lifted off the skin as far as it was.
            (act.EndJoint, act.EndJointSet, act.EndForearm) = (hand.WristJoint, true, hand.LieForearm);
            (act.GoalPalm, act.GoalFingers) = (hand.LiePalm, hand.LieFingers);
            act.GoalModel += lie.Normal * (hand.LieLift / MathF.Max(editor.WorldPerModel, 1e-4f));
        }
        if (act.Kind == ActKind.Hold || spot.IsShaft)
        {
            // A holding hand closes round what is under it, as far as the hold has come on; so does one round a shaft.
            if (hand.HasPalm)
                HoldFingers(hand, act, curl / HoldCurl, (act.Phase == ActPhase.Held || (shaft && (act.Phase is ActPhase.Down or ActPhase.Stroke or ActPhase.Lift || (act.Phase == ActPhase.Out && act.FromShare < 0.5f)))) && there, dt);
        }
        else if (curl > 0f && hand.HasPalm)
        {
            // Kept out of a chest's measured outer skin while on it or coming onto it; lifting off and on the way back, what
            // was opened fades with the curl, and is not worked out anew where the hand no longer is.
            var onSkin = outer && spot.ProfileShare > 0f && act.Phase != ActPhase.Return;
            if (onSkin || act.WrapSet)
            {
                var fades = act.Phase is ActPhase.Lift or ActPhase.Return ? Math.Clamp(curl / petCurl, 0f, 1f) : 1f;
                PetFingers(hand, act, curl, fades, onSkin ? spot.ProfileShare : 0f, dt);
            }
            else
            {
                CurlFingers(hand, curl);
            }
        }

        // Round a shaft, how the hand ended up says where it goes next frame: out of it, along it, and short of the entrance of a socket it is in.
        if (shaft && act.Phase != ActPhase.Return)
            FitOnShaft(hand, act, spot, fingers, dt);

        hand.Holding = act.Kind == ActKind.Hold && act.Phase == ActPhase.Held;
        hand.MeetWorld = act.Point;
        hand.Shortfall = shortfall * editor.WorldPerModel;
        hand.Gap = Vector3.Distance(hand.ShownGripWorld, contact);

        if (lands)
            Land(hand, act, contact, there);

        if (next is { } phase && act.Phase != ActPhase.Return)
            (act.Phase, act.Time) = (phase, 0f);
    }

    /// <summary> How quickly two hands on a shaft part for play near the tip and come together again, in seconds. </summary>
    private const float ShaftPartTime = 0.12f;

    /// <summary> How an act's hand is pushed out round large breasts on its way (see UpdateAct): in seconds to follow, and in metres a second at the most. </summary>
    private const float PushSettle = 0.08f, PushFastest = 0.6f;

    /// <summary> From how far behind where it is asked to be a held hand counts as on its way somewhere, to fully, in metres: a hand dragged over the skin keeps to it, one sent to another place passes breasts on its way (see UpdateAct). </summary>
    private const float GlideFrom = 0.05f, GlideTo = 0.125f;

    /// <summary> How fast a wrist turns back to the animation's as a hand comes back from an act, in degrees a second, on average. </summary>
    private const float ReturnWristPace = 300f;

    /// <summary> How far the fingers close in a hold, 0 to 1: firmer than a hand that only rests. </summary>
    private const float HoldCurl = 0.65f;

    /// <summary> How quickly a held hand follows where it is asked to be on the skin, in radians a second: the user's own after the mouse, a pair's after what their plugin says a few times a second. </summary>
    private const float HoldFollow = 20f, HoldFollowFar = 9f;

    /// <summary> A way so long, in metres, that a held hand asked to be that far off follows at half its usual pace; shorter ways hardly slow it. </summary>
    private const float HoldLongWay = 0.15f;

    /// <summary> How far the skin goes along with a held hand moving over it: as far as the hand gets in this many seconds. </summary>
    private const float HoldDrag = 0.05f;

    /// <summary> A pet: how far above the skin the palm comes in and goes off, how far it presses in, how long it takes to settle and to lift, and how far its fingers close. </summary>
    private const float PetHover = 0.035f, PetPress = 0.004f, PetSettle = 0.15f, PetLift = 0.2f, PetCurl = 0.2f;

    /// <summary> How fast a hand goes out to pet, in metres a second, at the most: unhurried. </summary>
    private const float PetPace = 1.5f;

    /// <summary> How many times a pet goes across when nothing else is asked for, and at the most; and how long once across takes, for a pet and for a short pat. </summary>
    public const int PetStrokes = 4, PetStrokesMost = 8;
    public const float PetStrokeFor = 0.3f, PatStrokeFor = 0.24f;

    // ---- the skin a hand may be on ----

    // A body's own hands on it have a map of their own: what others are allowed has no say there.
    private readonly Dictionary<(Member Target, bool Hold, bool Adult, bool Own), SkinMap> skins = new();

    /// <summary> True when what is for adults is between these two at all: both take part, and it is switched on. </summary>
    private bool AdultBetween(Member actor, Member target) => AllowAdult && actor.Setup.Adult && !actor.NoAdult && !target.NoAdult;

    /// <summary> The skin of a body as far as this character's hand may be on it, to take hold or to pet: worked out once a frame. </summary>
    private SkinMap SkinFor(Member actor, Member target, bool hold)
    {
        var key = (target, hold, AdultBetween(actor, target), ReferenceEquals(actor, target));
        if (!skins.TryGetValue(key, out var map))
        {
            if (skins.Count > 64)
                skins.Clear();
            skins[key] = map = new SkinMap();
        }

        if (map.Step != stepCount)
        {
            BuildSkin(actor, target, hold, map);
            map.Step = stepCount;
        }

        return map;
    }

    /// <summary>
    /// Works out the skin of a body as far as this character's hand may be on it, from the places as they were last
    /// read: for the engine itself, and for whoever turns the mouse into acts. On its own body, every place found on
    /// it but those on an arm, to pet and to hold alike.
    /// </summary>
    public void BuildSkin(Member actor, Member target, bool hold, SkinMap into)
    {
        if (ReferenceEquals(actor, target))
            into.BuildOwn(target.Spots, AdultBetween(actor, target));
        else
            into.Build(target.Spots, hold, AdultBetween(actor, target));
    }

    /// <summary> A pet's palm comes down: if it got to the skin, the body feels it, once. </summary>
    private void Land(HandState hand, ActRun act, Vector3 contact, bool there)
    {
        if (act.Landed)
            return;

        act.Landed = true;
        var target = act.Target;
        var what = act.Strokes <= 1 ? "pats" : "pets";
        if (!there || Vector3.Distance(hand.ShownGripWorld, contact) > LandWithin)
        {
            Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" reaches for {target.Label} \"{act.Spot.Setup.Name}\" and does not get there");
            return;
        }

        // A pet comes down softly: the skin under it gives a little, and nothing else is knocked. A short pat is a pat.
        var strength = Math.Clamp(act.Strength, 0f, PetMost);
        Knock(target, act.Spot, act.Point, -act.Normal, strength, soft: act.Strokes > 1);
        target.PetPulse = MathF.Max(target.PetPulse, strength);
        target.PetPeak = MathF.Max(target.PetPeak, strength);
        if (PartTemplates.IsAdult(act.Spot.Setup.Template))
            target.Sensitive = MathF.Max(target.Sensitive, strength);
        Landed.Add(new ActLanded(hand.Owner, target, act.Spot, act.Kind, strength, act.Point));
        Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" {what} {target.Label} \"{act.Spot.Setup.Name}\" ({strength * 100f:F0} % of full strength)");
    }

    // ---- the body gives ----

    /// <summary> How fast a bone has to set off to swing out to a given distance and no further, as a share of that distance times its pace. </summary>
    private const float KickShare = 1.4f;

    /// <summary> True when any place of the body has a measured outer skin that counts this frame (see <see cref="ReadProfiles"/>). </summary>
    private static bool Profiled(Member body)
    {
        foreach (var spot in body.Spots)
        {
            if (spot.ProfileShare > 0f)
                return true;
        }

        return false;
    }

    /// <summary>
    /// A petting hand's fingers on a measured outer skin: closed as a pet closes them, then opened where that would have
    /// a finger in the skin, of the place or of the one beside it; never closed further than a pet closes them.
    /// <paramref name="fades"/>: how much of that opening shows, 0 to 1; <paramref name="skin"/>: how much the outer skin
    /// counts, 0 where it is not to be gone by any more, and what was opened then only closes back softly.
    /// </summary>
    private static void PetFingers(HandState hand, ActRun act, float curl, float fades, float skin, float dt)
    {
        CurlFingers(hand, curl);
        if (skin > 0f)
            FingersOffSkin(hand, act.Spot, act.Point, act.Normal, act.Wrap, ref act.WrapSet, fades * skin, dt);
        else
            FadeSkinWrap(hand, act.Wrap, ref act.WrapSet, fades, dt);
    }

    /// <summary>
    /// What a hand's fingers were opened by to keep out of a chest's outer skin (see <see cref="FingersOffSkin"/>), where
    /// there is nothing to go by: closed back softly, as fingers off the skin close, shown by <paramref name="share"/>,
    /// and forgotten once closed or not shown at all.
    /// </summary>
    private static void FadeSkinWrap(HandState hand, Span<float> wrap, ref bool set, float share, float dt)
    {
        if (!set)
            return;

        var fade = dt > 0f ? 1f - MathF.Exp(-dt / GripSettle) : 0f;
        var left = false;
        for (var i = 0; i < HandGrip.Slots; i++)
        {
            wrap[i] -= wrap[i] * fade;
            left |= MathF.Abs(wrap[i]) > 1e-3f;
        }

        var palm = Vector3.Transform(hand.PalmModel, hand.AppliedTurn);
        if (!left || !(share > 0f) || hand.Owner.Editor is not { } editor || !float.IsFinite(palm.X + palm.Y + palm.Z) || palm.LengthSquared() < 1e-8f)
        {
            wrap.Clear();
            set = false;
            return;
        }

        ApplyGrip(hand, editor, Vector3.Normalize(palm), wrap, MathF.Min(share, 1f), spread: false);
    }

    /// <summary>
    /// A hand's fingers on a chest's measured outer skin at <paramref name="point"/> (the skin under the palm, facing
    /// <paramref name="normal"/>, in the world), as they are now: each joint opened as far as it takes to keep out of it,
    /// of the place or of the one beside it, at once; closed back softly; never closed further than they are.
    /// <paramref name="wrap"/> keeps what each joint was opened by; <paramref name="share"/>: how much of that shows.
    /// A hand further from the point than that skin can be under it (on its way there or back) has nothing to go by.
    /// </summary>
    private static void FingersOffSkin(HandState hand, SpotState spot, Vector3 point, Vector3 normal, Span<float> wrap, ref bool set, float share, float dt)
    {
        var editor = hand.Owner.Editor!;
        if (!editor.TryGet(hand.End, out var wrist) || !(Vector3.Distance(editor.ToWorld(wrist.Pos + Vector3.Transform(hand.GripInHand, wrist.Rot)), point) <= SkinFingersNear * hand.PalmLength))
        {
            FadeSkinWrap(hand, wrap, ref set, share, dt);
            return;
        }

        var palm = Vector3.Transform(hand.PalmModel, hand.AppliedTurn);
        var fingers = Vector3.Transform(hand.FingersModel, hand.AppliedTurn);
        if (!float.IsFinite(palm.X + palm.Y + palm.Z + fingers.X + fingers.Y + fingers.Z) || palm.LengthSquared() < 1e-8f || fingers.LengthSquared() < 1e-8f)
            return;

        (palm, fingers) = (Vector3.Normalize(palm), Vector3.Normalize(fingers));
        Span<float> wanted = stackalloc float[HandGrip.Slots];
        wanted.Clear();
        SolveGrip(hand, editor, palm, fingers, GripOf(spot, point, normal, editor), wanted, thumbOpen: SkinThumbOpen, spread: false, fingerOpen: SkinFingerOpen);

        // Out of the skin at once; back as they were softly.
        var follow = !set ? 1f : dt > 0f ? 1f - MathF.Exp(-dt / GripSettle) : 0f;
        for (var i = 0; i < HandGrip.Slots; i++)
        {
            var open = float.IsFinite(wanted[i]) ? MathF.Min(wanted[i], 0f) : 0f;
            wrap[i] += (open - wrap[i]) * (open < wrap[i] ? 1f : follow);
        }

        set = true;
        ApplyGrip(hand, editor, palm, wrap, Math.Clamp(share, 0f, 1f), spread: false);
    }

    /// <summary> How far from the skin under it a hand's grip point may be, in palm lengths, for its fingers to go by that skin (see FingersOffSkin): as far as a palm is lifted off it, and a little more. </summary>
    private const float SkinFingersNear = 1.5f;

    /// <summary> How far the skin under a place has moved by its own giving, in the world, for a hand to go along with: only where the place sits by another bone than the one that gives. </summary>
    private static Vector3 SkinShift(Member target, SpotState spot)
    {
        if (target.Give.Count == 0 || target.Editor is not { } editor || SoftParts.For(spot.Setup.Template) is not { Chain: false } part)
            return Vector3.Zero;

        var side = SoftParts.SideOf(spot.Setup);
        foreach (var name in part.Bones)
        {
            var bone = SoftParts.Sided(name, side);
            if (bone == spot.Setup.Bone)
                return Vector3.Zero;

            foreach (var give in target.Give)
            {
                if (give.Bone == bone)
                    return editor.DirectionToWorld(give.Off) * (editor.WorldPerModel * 0.8f);
            }
        }

        return Vector3.Zero;
    }

    /// <summary> The springs of a soft part on this body, made when first needed: one bone, or for a chain every link. Empty when the body has none of its bones. </summary>
    private void GivesFor(Member target, SoftPart part, string side, List<GiveState> into)
    {
        into.Clear();
        if (target.Editor is not { } editor)
            return;

        foreach (var pattern in part.Bones)
        {
            var name = SoftParts.Sided(pattern, side);
            if (!editor.Find(name).Valid)
                continue;

            GiveState? found = null;
            foreach (var give in target.Give)
            {
                if (give.Bone == name)
                    found = give;
            }

            if (found == null)
            {
                // Toward the tip of a chain each link swings a little slower, so the tip trails.
                var trail = part.Chain && part.Bones.Length > 1 ? 1.25f - 0.5f * (Array.IndexOf(part.Bones, pattern) / (float)(part.Bones.Length - 1)) : 1f;
                found = new GiveState(name, part, part.Hertz * trail);
                if (target.Give.Count < MaxGives)
                    target.Give.Add(found);
            }

            into.Add(found);
            if (!part.Chain)
                break;
        }
    }

    /// <summary> As many bones as one body gives on at a time: far more than hands can reach. </summary>
    private const int MaxGives = 24;

    private readonly List<GiveState> giveScratch = new();

    private readonly List<(Member Target, SpotState Spot, float Strength, Vector3 Push)> impacts = new();

    /// <summary>
    /// Something knocks a body at one of its places, as hard as <paramref name="strength"/> (0 to 1): what is soft there
    /// is pushed, turned and dented and swings back, and the head or the upper body takes the rest of a hard one, as far
    /// as the body's owner lets it give. Taken at the next step. A pat landing knocks this way, gently; anything else that
    /// hits a body can too.
    /// </summary>
    /// <param name="push"> Which way, in the world; zero for straight into the body. </param>
    public void Impact(Member target, SpotState spot, float strength, Vector3 push = default)
    {
        if (impacts.Count < 16 && float.IsFinite(strength) && float.IsFinite(push.X + push.Y + push.Z))
            impacts.Add((target, spot, Math.Clamp(strength, 0f, 1f), push));
    }

    /// <summary> The impacts asked for since the last step, on bodies that are here and places that are found. </summary>
    private void TakeImpacts(List<Member> members)
    {
        foreach (var (target, spot, strength, push) in impacts)
        {
            if (!Contains(members, target) || !target.Ready || !target.Spots.Contains(spot) || !spot.Found)
                continue;

            var into = push.LengthSquared() > 1e-8f ? Vector3.Normalize(push) : -spot.WorldOut;
            Knock(target, spot, spot.WorldPos, into, strength, soft: false);
        }

        impacts.Clear();
    }

    /// <summary>
    /// A knock at a point on a place, into the body along <paramref name="push"/> (in the world): what is soft there
    /// swings, and the head or the upper body takes the rest of a hard one. <paramref name="soft"/>: only the place
    /// itself gives, at half, as under a pet's palm coming down.
    /// </summary>
    private void Knock(Member target, SpotState spot, Vector3 point, Vector3 push, float strength, bool soft)
    {
        if (target.Editor is not { } editor || strength <= 0f)
            return;

        var give = Math.Clamp(target.Setup.Give, 0f, 1.5f);
        if (give <= 0f)
            return;

        if (soft)
            give *= 0.5f;

        var at = editor.ToModel(point);
        push = editor.DirectionToModel(push);
        var side = SoftParts.SideOf(spot.Setup);
        var template = spot.Setup.Template;

        if (SoftParts.For(template) is { } part)
        {
            GivesFor(target, part, side, giveScratch);
            Kick(editor, giveScratch, part, at, push, strength * give, template);
        }

        // A light knock moves nothing but the place itself, except on top of the head, which nods.
        var carried = template == PartTemplates.Head ? MathF.Max(strength, 0.6f) : DeformMath.SmoothStep(0.2f, 0.7f, strength) * strength;
        if (carried > 0f && !soft)
        {
            var carrier = SoftParts.Carrier(template);
            GivesFor(target, carrier, string.Empty, giveScratch);
            Kick(editor, giveScratch, carrier, at, push, carried * give, template);
        }
    }

    private static void Kick(PoseEditor editor, List<GiveState> gives, SoftPart part, Vector3 at, Vector3 push, float amount, string template)
    {
        for (var i = 0; i < gives.Count; i++)
        {
            var give = gives[i];
            var bone = editor.Find(give.Bone);
            if (!bone.Valid || !editor.TryGet(bone, out var now))
                continue;

            var pace = 2f * MathF.PI * give.Hertz * KickShare;
            var share = part.Chain ? 1f / gives.Count : 1f;
            give.OffVelocity += push * (part.ImpactOffset * amount * pace);
            give.BulgeVelocity -= part.ImpactDent * amount * pace;

            // It turns as a push off its middle turns anything: about the line at a right angle to both.
            var arm = at - now.Pos;
            var turn = arm.LengthSquared() > 1e-8f ? Vector3.Cross(Vector3.Normalize(arm), push) : Vector3.Zero;

            // Straight down on top of the head there is nothing to turn it: it nods.
            if (template == PartTemplates.Head && part == SoftParts.Head && turn.LengthSquared() < 0.09f)
                turn = Vector3.UnitX * 0.6f;

            give.TurnVelocity += turn * (part.ImpactTurn * DeformMath.RadiansPerDegree * amount * pace * share);
        }
    }

    /// <summary> A hold has the skin at a point: what is soft there goes where it is pulled, as far as it gives, and is squeezed a little. Said anew every frame the hold lasts. </summary>
    /// <param name="pull"> How far it is pulled, in metres, in the body's own directions. </param>
    private void HoldGive(Member target, SpotState spot, ActRun act, Vector3 point, float on, Vector3 pull)
    {
        var level = 0.35f + 0.65f * Math.Clamp(pull.Length() / 0.08f, 0f, 1f);
        target.GrabbedLevel = MathF.Max(target.GrabbedLevel, level * on);
        if (PartTemplates.IsAdult(spot.Setup.Template))
            target.Sensitive = MathF.Max(target.Sensitive, 0.7f * level * on);

        if (target.Editor is not { } editor || SoftParts.For(spot.Setup.Template) is not { } part)
            return;

        var give = Math.Clamp(target.Setup.Give, 0f, 1.5f);
        pull = float.IsFinite(pull.X + pull.Y + pull.Z) ? pull / MathF.Max(editor.WorldPerModel, 1e-4f) : Vector3.Zero;
        var at = editor.ToModel(point);
        GivesFor(target, part, SoftParts.SideOf(spot.Setup), giveScratch);
        for (var i = 0; i < giveScratch.Count; i++)
        {
            var state = giveScratch[i];
            var bone = editor.Find(state.Bone);
            if (!bone.Valid || !editor.TryGet(bone, out var now))
                continue;

            var share = part.Chain ? 1f / giveScratch.Count : 1f;
            var arm = at - now.Pos;
            var turn = arm.LengthSquared() > 1e-8f ? Vector3.Cross(Vector3.Normalize(arm), pull) / MathF.Max(part.Lever, 0.02f) : Vector3.Zero;
            state.OffTarget = SoftParts.SoftLimit(pull * 0.8f, part.MostOffset * give) * on;
            state.TurnTarget = SoftParts.SoftLimit(turn, part.MostTurn * DeformMath.RadiansPerDegree * give * share) * on;
            state.BulgeTarget = -part.Squeeze * give * on;
            state.HeldStep = stepCount;
        }
    }

    /// <summary> How far the skin goes along with a stroking palm: as far as the palm gets in this many seconds. </summary>
    private const float PetDrag = 0.03f;

    /// <summary>
    /// A pet's palm is on the skin: what is soft there gives a little under it and goes along with the stroke, and a
    /// head being petted bows a little. Gentle, and said anew every frame the palm is there; gone as it lifts.
    /// </summary>
    /// <param name="moving"> How the palm moves along the skin, in metres a second, in the world. </param>
    private void PressGive(Member target, SpotState spot, ActRun act, Vector3 point, Vector3 normal, Vector3 moving)
    {
        if (target.Editor is not { } editor)
            return;

        var give = Math.Clamp(target.Setup.Give, 0f, 1.5f);
        if (give <= 0f)
            return;

        var template = spot.Setup.Template;
        var into = editor.DirectionToModel(-normal);
        var along = float.IsFinite(moving.X + moving.Y + moving.Z) ? editor.DirectionToModel(moving) * (PetDrag / MathF.Max(editor.WorldPerModel, 1e-4f)) : Vector3.Zero;
        var at = editor.ToModel(point);
        if (SoftParts.For(template) is { } part)
        {
            GivesFor(target, part, SoftParts.SideOf(spot.Setup), giveScratch);
            for (var i = 0; i < giveScratch.Count; i++)
            {
                var state = giveScratch[i];
                var bone = editor.Find(state.Bone);
                if (!bone.Valid || !editor.TryGet(bone, out var now))
                    continue;

                var share = part.Chain ? 1f / giveScratch.Count : 1f;
                var arm = at - now.Pos;
                var turn = arm.LengthSquared() > 1e-8f ? Vector3.Cross(Vector3.Normalize(arm), along) / MathF.Max(part.Lever, 0.02f) : Vector3.Zero;
                state.OffTarget = SoftParts.SoftLimit(into * (part.ImpactOffset * 0.14f) + along * 0.4f, MathF.Max(part.MostOffset, part.ImpactOffset) * 0.3f * give);
                state.TurnTarget = SoftParts.SoftLimit(turn, part.MostTurn * DeformMath.RadiansPerDegree * give * share * 0.3f);
                state.BulgeTarget = -part.Squeeze * 0.3f * give;
                state.HeldStep = stepCount;
            }
        }

        // A head under a petting hand bows a little, and goes along with the stroke.
        if (template is PartTemplates.Head or PartTemplates.Ears)
        {
            var head = SoftParts.Head;
            GivesFor(target, head, string.Empty, giveScratch);
            for (var i = 0; i < giveScratch.Count; i++)
            {
                var state = giveScratch[i];
                var bone = editor.Find(state.Bone);
                if (!bone.Valid || !editor.TryGet(bone, out var now))
                    continue;

                var arm = at - now.Pos;
                var turn = arm.LengthSquared() > 1e-8f ? Vector3.Cross(Vector3.Normalize(arm), into * 0.012f + along * 0.35f) / MathF.Max(head.Lever, 0.02f) : Vector3.Zero;
                if (template == PartTemplates.Head)
                    turn += Vector3.UnitX * (PetBow * DeformMath.RadiansPerDegree);
                state.TurnTarget = SoftParts.SoftLimit(turn, head.MostTurn * DeformMath.RadiansPerDegree * give * 0.5f);
                state.HeldStep = stepCount;
            }
        }
    }

    /// <summary> How far a head bows under a petting hand, in degrees. </summary>
    private const float PetBow = 2.5f;

    /// <summary>
    /// Lets every giving bone swing on for this frame and writes where it is, on top of the pose as it stands. Done
    /// before plugs, places and hands are worked out, so all of them go by the body as it has given: a hand resting
    /// on a place stays on it, and nothing with an arm below it moves once the arms are placed. True when anything
    /// was moved; such members have <see cref="Member.GiveMoved"/> set, to be read again.
    /// </summary>
    private bool WriteGive(List<Member> members, float dt)
    {
        TakeImpacts(members);
        var any = false;
        foreach (var member in members)
        {
            member.GiveMoved = false;

            // Leaning over for what its own hands are at: eased, so the body goes over and comes back up smoothly.
            if (member.LeanWanted != Vector3.Zero || member.Lean != Vector3.Zero)
            {
                DeformMath.Spring(ref member.Lean, ref member.LeanVelocity, member.LeanWanted, LeanPace, 1f, dt);
                if (!float.IsFinite(member.Lean.X + member.Lean.Y + member.Lean.Z) || (member.LeanWanted == Vector3.Zero && member.Lean.LengthSquared() < 1e-8f && member.LeanVelocity.LengthSquared() < 1e-6f))
                    member.Lean = member.LeanVelocity = Vector3.Zero;

                var angle = member.Lean.Length();
                if (angle > 1e-5f && member.Ready && member.Editor is { } own && own.Find("j_sebo_a") is { Valid: true } spine && own.TryGet(spine, out var lower))
                {
                    own.MoveSubtree(spine, lower.Pos, lower.Pos, Quaternion.CreateFromAxisAngle(member.Lean / angle, angle), includeSelf: true, exclude: BoneRef.None);
                    member.GiveMoved = true;
                    any = true;
                }
            }

            if (member.Give.Count == 0)
                continue;

            if (member.Editor is not { } editor || !member.Ready)
            {
                // Not drawn: nothing swings on unseen and shows up mid-swing later.
                member.Give.Clear();
                continue;
            }

            for (var i = member.Give.Count - 1; i >= 0; i--)
            {
                var give = member.Give[i];
                var part = give.Part;

                // A hold that has not spoken for it since the step before has let go.
                if (give.HeldStep < stepCount - 1)
                {
                    give.OffTarget = give.TurnTarget = Vector3.Zero;
                    give.BulgeTarget = 0f;
                }

                var pace = 2f * MathF.PI * give.Hertz;
                DeformMath.Spring(ref give.Off, ref give.OffVelocity, give.OffTarget, pace, part.Damping, dt);
                DeformMath.Spring(ref give.Turn, ref give.TurnVelocity, give.TurnTarget, pace, part.Damping, dt);
                var bulge = new Vector3(give.Bulge, 0f, 0f);
                var bulgeVelocity = new Vector3(give.BulgeVelocity, 0f, 0f);
                DeformMath.Spring(ref bulge, ref bulgeVelocity, new Vector3(give.BulgeTarget, 0f, 0f), pace, part.Damping, dt);
                (give.Bulge, give.BulgeVelocity) = (bulge.X, bulgeVelocity.X);

                // Never further than a part gives, however it was pushed.
                var softness = Math.Clamp(member.Setup.Give, 0f, 1.5f);
                give.Off = Capped(give.Off, MathF.Max(part.MostOffset, part.ImpactOffset) * softness * 1.5f);
                give.Turn = Capped(give.Turn, MathF.Max(part.MostTurn, part.ImpactTurn) * DeformMath.RadiansPerDegree * softness * 1.5f);
                give.Bulge = Math.Clamp(give.Bulge, -0.3f, 0.3f);

                var finite = float.IsFinite(give.Off.X + give.Off.Y + give.Off.Z + give.Turn.X + give.Turn.Y + give.Turn.Z + give.Bulge
                                            + give.OffVelocity.X + give.OffVelocity.Y + give.OffVelocity.Z + give.TurnVelocity.X + give.TurnVelocity.Y + give.TurnVelocity.Z + give.BulgeVelocity);
                if (!finite || (give.HeldStep < stepCount - 1 && give.AtRest))
                {
                    member.Give.RemoveAt(i);
                    continue;
                }
            }

            // Written in the order they were made, which for a chain is base first.
            foreach (var give in member.Give)
            {
                var bone = editor.Find(give.Bone);
                if (!bone.Valid || !editor.TryGet(bone, out var now))
                    continue;

                var angle = give.Turn.Length();
                var turn = angle > 1e-6f ? Quaternion.CreateFromAxisAngle(give.Turn / angle, angle) : Quaternion.Identity;
                var moved = new Xform(now.Pos + give.Off, Quaternion.Normalize(turn * now.Rot), now.Scale * (1f + give.Bulge));
                if (!PoseEditor.CanWrite(moved))
                    continue;

                editor.MoveSubtree(bone, now.Pos, moved.Pos, turn, includeSelf: false, exclude: BoneRef.None);
                editor.Set(bone, moved);
                member.GiveMoved = true;
                any = true;
            }
        }

        return any;
    }

    /// <summary> How quickly a body leans over for its hand and comes back up, in radians a second: most of the way in a fifth of a second. </summary>
    private const float LeanPace = 22f;

    private static Vector3 Capped(Vector3 value, float most)
    {
        var length = value.Length();
        return length > most && length > 1e-9f ? value * (most / length) : value;
    }

    /// <summary> Notes where a hand ended up this frame, in its own body's model space, for an act to go on from should one take it next frame. </summary>
    private void RememberShown(HandState hand)
    {
        if (!hand.Found || hand.Owner.Editor is not { } editor)
            return;

        // How the hand bone is turned from where the animation has it, as it is shown.
        var turned = Quaternion.Normalize(Quaternion.Conjugate(editor.RootRotation) * hand.ShownWristRot * Quaternion.Conjugate(hand.RestEnd.Rot));
        hand.ShownGripModel = editor.ToModel(hand.ShownGripWorld);
        hand.ShownPalmModel = hand.HasPalm ? Vector3.Transform(hand.PalmModel, turned) : Vector3.Zero;
        hand.ShownFingersModel = hand.HasPalm ? Vector3.Transform(hand.FingersModel, turned) : Vector3.Zero;
        hand.ShownStep = stepCount;
    }
}
