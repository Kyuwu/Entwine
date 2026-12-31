using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class LinkEngine
{
    /// <summary> Holding and petting take part. </summary>
    public bool AllowActs { get; set; }

    /// <summary> How the user's own hands go about a pet: slow and light, as it comes, or quicker and closer. A pair's hands go as their own plugin says. </summary>
    public TouchFeel Feel = TouchFeel.Natural;

    /// <summary> Whether the user's own held hand goes on by itself while the mouse stands still (see <see cref="HoldRhythm"/>). </summary>
    public bool KeepsGoing = true;

    /// <summary> The user's own hands may pet and hold the user's own body too (see <see cref="SelfWhyNot"/>). </summary>
    public bool AllowSelfActs { get; set; }

    /// <summary> What landed in the last step: a pet getting to the skin. </summary>
    public readonly List<ActLanded> Landed = new();

    /// <summary> The acts that began in the last step, each with the hand that does it. </summary>
    public readonly List<(HandState Hand, ActRun Act)> Began = new();

    /// <summary> True for an act pairs may hear of: one of the user's own hands or feet on somebody else, or on the user's own body, wherever it is: how close others may get says what others may do there,
    /// not what they see (see <see cref="Member.HasTold"/>). One on a thing goes by <see cref="ThingForPairs"/>. </summary>
    public static bool ForPairs(HandState hand, ActRun act) => hand.Owner.IsLocal && (hand.Standard || hand.Foot) && act.World == null;

    /// <summary> How long a hold goes on without a word from whoever asked for it, in seconds. </summary>
    public const float HoldQuietMost = 3f;

    /// <summary> How long a pair's hand that was let go of here has been free before it goes back to where it still is on their own screen, in seconds. </summary>
    public const float GoesBackAfter = 1f;

    /// <summary> How long a pet that cannot be had just now is kept, in seconds. </summary>
    public const float AskKeptFor = 0.25f;

    /// <summary> How many pets one character lands in a second at the most. </summary>
    public const int ActsASecond = 5;

    /// <summary> How firm a pet is at the most, 0 to 1: whatever is asked, the knock of a pat never goes past this. </summary>
    public const float PetMost = 0.25f;

    /// <summary> How light a slap is at the least: less is no slap. </summary>
    public const float SlapLeast = 0.3f;

    /// <summary> How far a hold keeps on past the arm's reach, as a share of it, and for how long it may stay out there, in seconds. </summary>
    private const float ActStay = 1.2f, ActOutMost = 0.3f;

    /// <summary> How far off what it holds a limb may be shown while a hug or a kiss has the body, as a share of its reach: that near it still looks as if it is there. </summary>
    private const float ActHangs = 0.07f;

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

    /// <summary> True when a hand of the one may slap this place on the other: adult content on for both, two bodies that take part in it, two who know each other; a hand, and no penis. </summary>
    public bool MaySlap(Member actor, Member target, SpotState spot, bool foot)
        => !foot && !spot.IsShaft && AdultBetween(actor, target) && target.Setup.Adult && !actor.Stranger && !target.Stranger;

    /// <summary> True when the one may pull at the other's clothes, or at their own: adult content on for both, two bodies that take part in it, and two who know each other.
    /// A body drawn as a Lalafell or a child never does, and nobody pulls while one is with them. </summary>
    public bool MayUndress(Member actor, Member target)
        => AdultBetween(actor, target) && target.Setup.Adult && actor.KeptOut == KeptOut.No && target.KeptOut == KeptOut.No && !actor.Stranger && !target.Stranger;

    /// <summary> What comes of an act asked for: a slap where there may be none is a pet. </summary>
    private ActKind KindOf(HandState hand, ActAsk ask)
        => ActKinds.Played(ask.Kind) is var kind && kind == ActKind.Slap && (ask.World != null || !MaySlap(hand.Owner, ask.Target, ask.Spot, hand.Foot)) ? ActKind.Tap : kind;

    /// <summary> True while an act has this hand: from the moment it is taken until the hand is back where the animation has it. </summary>
    public static bool ActHas(HandState hand) => hand.Act != null;

    /// <summary> This hand is away from whatever would hold it, for a moment: its character plays an emote, or its player has it hold or pet. </summary>
    public static bool TakenAway(HandState hand) => EmoteHas(hand) || ActHas(hand);

    /// <summary> The two directions along the skin at a place, in the world, that "where on the place" and "which way" are counted in. </summary>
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

    /// <summary> Why this hand may not do this to this place right now, in a few words, or null when it may. </summary>
    public string? WhyNot(HandState hand, Member target, SpotState spot, ActKind kind, List<Member> members, bool enabled, bool going = false, Vector3? at = null)
    {
        if (!enabled || !AllowActs)
            return "switched off";

        var owner = hand.Owner;
        if (!(hand.Standard || hand.Foot) || !hand.Setup.Enabled || !hand.Found || !owner.Ready || (hand.Foot && !hand.HasPalm))
            return "no hand for it";

        var own = ReferenceEquals(target, owner);
        if (hand.Foot && (own || !target.Setup.FeetToo))
            return own ? "no such place" : "no feet there";
        // On itself: the bodies played here by this computer's own switch. A pair's is only ever asked for by their own Entwine, where theirs is.
        if ((own && !(owner.Played ? AllowSelfActs : owner.Kin == Kin.Pair)) || !Contains(members, target) || !target.Spots.Contains(spot) || (own && !owner.OwnPlaces && owner.IsClosed(spot.Setup)))
            return "no such place";
        if (!target.Ready || !spot.Found)
            return going ? null : "not here";
        if (own)
        {
            if (SelfWhyNot(hand, spot, keep: going) is { } selfWhy)
                return selfWhy;
        }
        else
        {
            if (!(kind == ActKind.Hold ? spot.Setup.Grab : spot.Setup.Pet) || (owner.Stranger && !ClosenessRules.ForStrangers(spot.Setup.Template)))
                return "not allowed there";
            if (!MayLink(owner, target))
                return "not somebody to link with";
        }

        if (spot.Adult && (!AllowAdult || !owner.Setup.Adult || !owner.TakesPart || !target.TakesPart))
            return "adults only";
        if (spot.IsShaft && ShaftWhyNot(hand, spot, kind, going) is { } shaftWhy)
            return shaftWhy;
        if (going)
            return null;
        if (EmoteHas(hand))
            return "busy with an emote";
        var both = BothHands(hand, target);
        var point = own ? OwnPoint(hand, spot, at ?? spot.WorldPos) : spot.IsShaft ? spot.WorldPos : at ?? spot.WorldPos;

        // Somebody else's place is within reach where it is pointed at, or at its middle: a limb slides on over the skin from there.
        if (Goes(point) is { } lacks && (own || point == spot.WorldPos || Goes(spot.WorldPos) != null))
            return lacks;
        if (kind != ActKind.Hold && owner.ActTimes.Count >= ActsASecond)
            return "too many at once";
        return null;

        string? Goes(Vector3 to)
            => ArmWay(hand, to, keep: false, both) ?? (!Reaches(hand, to, 1f, both, lean: !own) && !(own && OwnBendReaches(hand, spot, to, 1f, kind)) ? TooFar(hand)
                : !own && FarSideFor(hand, target, spot, to) ? OnFarSide : null);
    }

    /// <summary> How near its own shoulder a place on its own body may be for a hand to go to it, as a share of the arm's reach. </summary>
    public const float SelfNearest = FoldShare, SelfNearestKeep = FoldShare * 0.85f;

    /// <summary> Why a hand may not go to a place on its own body, in a few words, or null when it may: a place on either arm, which moves with the arms. </summary>
    public static string? SelfWhyNot(HandState hand, SpotState spot, bool keep)
    {
        if (spot.OnArm)
            return "on an arm";
        if (spot.Setup.Template == PartTemplates.Back || BehindBack(hand, spot.WorldPos, keep))
            return BehindItself;
        if (Vector3.Distance(hand.ShoulderPlain, spot.WorldPos) < hand.ReachWorld * (keep ? SelfNearestKeep : SelfNearest))
            return "too near its own shoulder";
        return null;
    }

    /// <summary> True when this hand gets to a place on its own body: <see cref="SelfWhyNot"/> has nothing against it and the point (as <see cref="OwnPoint"/> has it) is within reach without leaning over. </summary>
    public static bool ReachesOwn(HandState hand, SpotState spot, Vector3 point, float margin)
        => SelfWhyNot(hand, spot, keep: margin > 1f) == null
           && (Reaches(hand, OwnPoint(hand, spot, point), margin, lean: false) || OwnBendReaches(hand, spot, OwnPoint(hand, spot, point), margin));

    /// <summary> True when bending the back a little brings this hand to a place between its own legs. Only for fingers that would play there.
    /// Not while the other hand is on a thing, as the back is busy with that one. </summary>
    private static bool OwnBendReaches(HandState hand, SpotState spot, Vector3 point, float margin, ActKind kind = ActKind.Hold)
    {
        var owner = hand.Owner;
        return kind == ActKind.Hold && spot.Setup.Template == PartTemplates.Crotch && FingersCanPlay(owner)
               && hand.HasPalm && !hand.Foot && owner.HasLeanPivot && owner.Setup.LeanOver && !HandOnThing(owner)
               && owner.Setup.Adult && !owner.NoAdult && !PenisShown(owner) && MathF.Max(owner.HugWeight, owner.KissWeight) < 0.5f
               && ArmWay(hand, point, keep: margin > 1f, both: false) == null
               && LeanFor(owner.LeanPivot, hand.ShoulderPlain, hand.ReachWorld * margin, point, out _, FingerLeanMost);
    }

    /// <summary> The point a hand has to get to for a point on a place of its own body: the point itself. </summary>
    public static Vector3 OwnPoint(HandState hand, SpotState spot, Vector3 point)
    {
        if (!spot.IsShaft || spot.ShaftCount < 2)
            return point;

        var (low, high) = ShaftRange(spot, HandWidth(hand));
        return ShaftNearSide(hand, spot, Math.Clamp(ShaftNearest(spot, point), low, MathF.Max(low, high)));
    }

    /// <summary> Settles, before any hand is handed out, which hands their players have for an act this frame: asks are taken or dropped, acts that may no longer be are sent back. </summary>
    private void SettleActs(List<Member> members, bool enabled, float dt)
    {
        Landed.Clear();
        Began.Clear();
        foreach (var member in members)
        {
            member.HasLeanPivot = false;
            member.LeanSpine = default;
            for (var i = 0; i < LeanSpine.Bones.Length && member.Ready && member.Editor is { } body; i++)
            {
                if (LeanBone(body, member, i) is { Valid: true } bone && body.TryGet(bone, out var at))
                    member.LeanSpine.Add(body.ToWorld(at.Pos));
                else if (i == 0)
                    break;
            }

            if (member.LeanSpine.Count > 0)
                (member.LeanPivot, member.HasLeanPivot) = (member.LeanSpine.A, true);

            foreach (var hand in member.Limbs)
            {
                hand.ShoulderPlain = hand.ShoulderWorld;

                // A pair's limb on a thing: where they said, from where their body stood when they said it.
                if (hand.Asked is { Told: { } told } toldAsk && member.Editor is { } drawn)
                    toldAsk.World = ToldPlace(toldAsk, told, drawn, dt);
            }

            member.GrabbedLevel = 0f;
            member.PetPulse *= MathF.Exp(-dt / PetFelt);
            if (member.PetPulse < 0.01f)
                member.PetPulse = 0f;
            member.Sensitive *= MathF.Exp(-dt / SensitiveFelt);
            if (member.Sensitive < 0.01f)
                member.Sensitive = 0f;
            (member.EarsFelt, member.TailFelt) = (Faded(member.EarsFelt, dt), Faded(member.TailFelt, dt));
            (member.EarsSince, member.TailSince) = (member.EarsSince + dt, member.TailSince + dt);
            member.TailClock = member.TailFelt > 0f ? member.TailClock + dt : 0f;
            SettleGlad(member, dt);

            for (var i = member.ActTimes.Count - 1; i >= 0; i--)
            {
                member.ActTimes[i] += dt;
                if (member.ActTimes[i] >= 1f)
                    member.ActTimes.RemoveAt(i);
            }
        }

        foreach (var member in members)
        {
            foreach (var hand in member.Limbs)
            {
                var ask = hand.Asked;
                if (ask != null)
                    ask.Quiet += dt;
                hand.RefusedFor += dt;
                hand.FreeFor = hand.Act == null ? hand.FreeFor + dt : 0f;

                if (hand.Act is { } act)
                {
                    if (act.Phase != ActPhase.Return)
                    {
                        var own = ReferenceEquals(act.Target, member);
                        var why = EmoteHas(hand) ? "an emote began"
                            : act.World is { } onThing ? WorldWhyNot(hand, onThing, act.Kind, enabled, going: true)
                            : WhyNot(hand, act.Target, act.Spot, act.Kind, members, enabled, going: true);
                        if (why == null && act.Kind == ActKind.Hold)
                        {
                            if (ask == null || ask.Serial != act.Serial || (ask.World == null) != (act.World == null))
                                why = "let go";
                            else if (ask.Quiet > HoldQuietMost)
                                why = "no word for a while";
                            else if (act.World != null)
                            {
                                // A limb on a thing goes where the mouse has it now; where its body stood stays as it was.
                                act.World = act.World.MovedTo(ask.World!);
                                (act.Point, act.Normal) = (act.World.Point, act.World.Normal);
                            }
                            else if (ReferenceEquals(ask.Spot, act.Spot))
                                (act.StillFor, act.On, act.Pull) = (Vector2.Distance(act.On, Within(ask.On)) < StillWithin ? act.StillFor + dt : 0f, Within(ask.On), ask.Pull);
                            else if (ReferenceEquals(ask.Target, act.Target) && WhyNot(hand, ask.Target, ask.Spot, ActKind.Hold, members, enabled, going: true) == null
                                     && !(!own && !hand.Foot && ask.Spot.Found && hand.Found && FarSideOf(ask.Spot, hand)))
                                (act.StillFor, act.Spot, act.On, act.Pull) = (0f, ask.Spot, Within(ask.On), ask.Pull);

                            var both = act.World == null && BothHands(hand, act.Target);
                            // A pair's limb on a thing stays as far as it reaches here: their own screen said it gets there.
                            var far = act.World != null ? hand.Found && (act.World.Told ? ToldTooFar(hand, act.Point, act.Normal, going: true) : !ThingReaches(hand, act.Point, act.Normal, ActStay, wall: act.World.Wall))
                                : act.Target.Ready && act.Spot.Found && hand.Found && !Reaches(hand, act.Point, ActStay, both, lean: !own)
                                      && !(own && OwnBendReaches(hand, act.Spot, act.Point, ActStay));
                            // A hug or a kiss takes the lean and the hips a hold had: what the limb no longer gets to, it lets go of, or it would hang in the air before it.
                            // Round a shaft or with the fingers in, the palm is off its place as it should be: there it goes by what the arm lacks.
                            var hangs = act.Fingering || (act.World == null && act.Spot.IsShaft) ? hand.Shortfall : hand.Gap;
                            far |= MathF.Max(member.HugWeight, member.KissWeight) >= 0.5f && act.FromShare <= 0f && hangs > ActHangs * hand.ReachWorld;
                            act.OutFor = far ? act.OutFor + dt : 0f;
                            if (why == null && (act.OutFor > ActOutMost || LosesThing(hand, act)))
                            {
                                why = (hand.Found ? ArmWay(hand, act.Point, keep: true, both, thing: act.World != null) : null) ?? (hand.Foot ? "too far for your foot" : "out of reach");

                                // Pulled off somebody: that is over, as on a thing walked away from. A hug or a kiss only has the limb for a while.
                                if (act.World == null && !own && !InArms(member))
                                    hand.SnappedSerial = act.Serial;
                            }
                        }

                        if (why == null && act.Kind != ActKind.Hold && !own && hand.Found && act.Target.Ready && act.Spot.Found && ActsOnItself(member)
                            && !Reaches(hand, act.Furthest, PetStay, BothHands(hand, act.Target), lean: false))
                            why = OutOfReach;

                        if (why != null)
                            EndAct(hand, act, why);
                    }

                    if (ask != null && ask.Serial != act.Serial && KindOf(hand, ask) == ActKind.Tap && act.Kind == ActKind.Tap && act.Strokes > 1
                        && act.Phase is ActPhase.Out or ActPhase.Down or ActPhase.Stroke && ReferenceEquals(ask.Spot, act.Spot) && ReferenceEquals(ask.Target, act.Target)
                        && member.ActTimes.Count < ActsASecond)
                    {
                        var done = act.Flow.On ? act.Flow.Half : act.Phase == ActPhase.Stroke ? (int)(act.Time / act.StrokeFor) : 0;
                        act.Strokes = Math.Min(act.Strokes + 2, done + 1 + PetStrokes);
                        Began.Add((hand, new ActRun { Serial = ask.Serial, Kind = ActKind.Tap, Target = act.Target, Spot = act.Spot, On = act.On, Way = act.Way, Strength = act.Strength, Strokes = ask.Strokes, Pull = act.Pull }));
                        hand.ActSerial = ask.Serial;
                        hand.Asked = ask = null;
                        member.ActTimes.Add(0f);
                    }

                    // A slap on its way lands first: clicked quickly, one comes after the other rather than none of them getting there.
                    if (ask != null && ask.Serial != act.Serial && ask.Serial != hand.ActSerial
                        && (act.Phase == ActPhase.Return || act.Kind == ActKind.Tap || act is { Kind: ActKind.Slap, Phase: ActPhase.Lift }))
                        BeginOrSayWhyNot(hand, ask, members, enabled);
                }
                else if (ask != null && ask.Serial != hand.ActSerial)
                {
                    BeginOrSayWhyNot(hand, ask, members, enabled);
                }

                ask = hand.Asked;
                if (ask != null && (hand.Act == null || hand.Act.Serial != ask.Serial) && ask.Quiet > (ask.Kind == ActKind.Hold ? HoldQuietMost : AskKeptFor))
                    hand.Asked = null;
            }
        }

        PairShaftActs(members);
        StepFlows(members, dt);

        foreach (var member in members)
        {
            // One who kisses and is not drawn for a moment comes back bowed as it was.
            var (leaned, leanedLow) = (member.LeanWanted, member.LeanLowWanted);
            member.LeanWanted = member.Editor == null && member.KissWanted != null && InKiss(member) ? member.Lean : Vector3.Zero;
            if (member.Editor is not { } editor)
                continue;

            // With Lean over off only a hand on a thing bends the back.
            var leans = MayLean(member);
            if (!leans && !(MayLean(member, thing: true) && HandOnThing(member)))
            {
                member.LeanWanted = OwnFingerLean(member, editor) + KissLean(member, editor, dt);
                member.LeanLowWanted *= 1f - Math.Clamp(member.KissWeight, 0f, 1f);
                continue;
            }

            // A hand put on a thing this very step: its body is asked for it in the next one, and stays till then as it leans, or the back would dip between two holds.
            if (member.LeanWanted == Vector3.Zero && !InArms(member) && member.Hands.Exists(h => h.Standard && h.Act is { World: not null, Time: <= 0f }))
            {
                (member.LeanWanted, member.LeanLowWanted) = (leaned, leanedLow);
                continue;
            }

            // For a hand on a thing the hips and toes may still be on their way: the back leans for where they will be, or it would bow too deep and come back up.
            NoteComing(member, editor, UnitOr(editor.DirectionToModel(Vector3.UnitY), Vector3.UnitY));

            // How low the bend has to be for every hand to get there; then each hand's lean with the bend there.
            var spine = member.LeanSpine;
            var low = 0f;
            foreach (var hand in member.Hands)
            {
                if (!LeansFor(hand, member, out var to, out _, out var doing) || (!leans && doing?.World == null))
                    continue;

                // The bend it asks for counts also where the lean does not get the hand all the way there.
                var (from, root) = LeansFrom(member, hand, doing?.World != null);
                var bends = LeanMostFor(hand, to, doing?.World != null);
                if (doing?.World != null)
                    bends = LeanLeftFor(member, hand, doing, to, bends);
                from.Solve(root, hand.ReachWorld * LeanReach, to, out _, out var needs, bends, HeadOffFor(member, hand, doing, to));
                low = MathF.Max(low, needs);
            }

            spine.Low = member.LeanLowWanted = low;
            member.LeanHolds = false;
            var (most, more) = (LeanMost, 1f);
            var (bows, bow, both, walls) = (0, Vector3.Zero, 1f, 0);
            foreach (var hand in member.Hands)
            {
                if (!LeansFor(hand, member, out var point, out var share, out var act) || (!leans && act?.World == null))
                    continue;

                // A pair's place this body does not get to here: the back gives up on it along with the hips.
                if (act?.World is { Told: true })
                    share *= member.ReachGives;

                var deepest = LeanMostFor(hand, point, act?.World != null);
                if (act?.World != null)
                    deepest = LeanLeftFor(member, hand, act, point, deepest);
                var (from, root) = LeansFrom(member, hand, act?.World != null);
                from.Low = low;
                var wall = HeadOffFor(member, hand, act, point);
                from.For(root, hand.ReachWorld * LeanReach, point, out var lean, deepest, wall);
                if (wall.Any && walls < headWalls.Length)
                    headWalls[walls++] = (from, wall);
                member.LeanWanted += editor.DirectionToModel(lean) * share;
                if (act?.World != null && lean != Vector3.Zero && bows < thingBows.Length)
                {
                    var (shoulder, turn) = (root, lean.Length());
                    var gets = Vector3.Distance(from.Carried(shoulder, lean / turn, turn), point);
                    thingSpine = from;
                    thingBows[bows++] = new LeanSpine.Bow(shoulder, point, MathF.Max(gets, hand.ReachWorld * ThingLies) + 0.002f);
                    bow += lean * share;
                    both = MathF.Min(both, share * DeformMath.SmoothStep(0f, BowFrom * DeformMath.RadiansPerDegree, turn));
                }

                member.LeanHolds |= act is not { Kind: ActKind.Tap or ActKind.Slap } && lean != Vector3.Zero;
                most = MathF.Max(most, deepest);
                more = MathF.Max(more, spine.More(hand.ShoulderPlain));

                // Too close to the arm's own shoulder to reach, so the upper body leans away a little.
                // Uses the middle of the stroke: its ends would make the body sway back and forth.
                if (act is { Phase: not ActPhase.Return } && TooNear(hand, act.Middle)
                    && LeanAwayFor(member.LeanPivot, hand.ShoulderPlain, hand.ReachWorld * NearShare * NearLeanMore, act.Middle, editor.DirectionToWorld(Vector3.UnitY), out var away))
                    member.LeanWanted += editor.DirectionToModel(away) * spine.More(hand.ShoulderPlain);
            }

            // One bow carries both shoulders: two hands on things ask for no more of it than brings each as near as its own would. It counts as much as
            // the hand that asks the least, so the back does not step as a second hand comes, goes, or hardly needs it.
            if (bows == 2)
                member.LeanWanted -= editor.DirectionToModel(bow) * ((1f - thingSpine.ShareFor(bow, thingBows)) * both);

            // In a hug or a kiss the upper body is where that puts it: it does not lean over, or away, for a hand as well, or the two go through each other.
            var taken = Math.Clamp(MathF.Max(member.HugWeight, member.KissWeight), 0f, 1f);
            member.LeanWanted = Capped(member.LeanWanted, most * more * DeformMath.RadiansPerDegree);

            // Both hands' leans together keep the head off either's wall too.
            for (var i = 0; i < walls; i++)
            {
                var whole = editor.DirectionToWorld(member.LeanWanted);
                if (whole.Length() is > 1e-4f and var turn)
                    member.LeanWanted *= headWalls[i].Spine.Clear(whole / turn, turn, headWalls[i].Wall) / turn;
            }

            member.LeanWanted = member.LeanWanted * (1f - taken) + KissLean(member, editor, dt);

            // A kiss's lean is worked out for a back that bends all along: a hand's low bend does not carry over to it.
            member.LeanLowWanted *= 1f - Math.Clamp(member.KissWeight, 0f, 1f);
        }
    }

    /// <summary> How much longer a back takes to lean for a hand on a thing than for a pet, in seconds: the whole body goes with it, not a quick reach. </summary>
    private const float ThingLeanSlower = 0.15f;

    /// <summary> Scratch: the shoulders of two hands on things, the points they go to, and how near each has to come; and the spine the back bows with for them. </summary>
    private readonly LeanSpine.Bow[] thingBows = new LeanSpine.Bow[2];
    private LeanSpine thingSpine;

    /// <summary> Scratch: the walls the head keeps off for the hands on things, each with the spine that leans for it. </summary>
    private readonly (LeanSpine Spine, HeadLimit Wall)[] headWalls = new (LeanSpine, HeadLimit)[2];

    /// <summary> From how deep a lean of its own a hand counts in full for sharing one bow, in degrees. </summary>
    private const float BowFrom = 5f;

    /// <summary> One of the bones a body leans over with, by its place in <see cref="LeanSpine.Bones"/>: the lowest, and each higher one that carries the arms, as a bone that does not would bend the back without bringing a hand any nearer. </summary>
    private static BoneRef LeanBone(PoseEditor body, Member member, int place)
    {
        var bone = body.Find(LeanSpine.Bones[place]);
        if (place == 0 || !bone.Valid)
            return bone;

        foreach (var hand in member.Hands)
        {
            if (!hand.Found || hand.Foot)
                continue;

            var above = hand.Upper;
            for (var guard = 0; guard < 32 && above.Valid; guard++)
            {
                if (above == bone)
                    return bone;
                above = body.ParentOf(above);
            }

            return BoneRef.None;
        }

        return BoneRef.None;
    }

    /// <summary> True for a body that may lean over for its hands: it has a spine, its setup lets it, and none of its hands is on the body itself.
    /// For a hand on a thing (<paramref name="thing"/>) it always does: whoever puts one on a far table asks for just that, whatever the other hand is at. </summary>
    public static bool MayLean(Member member, bool thing = false) => member.HasLeanPivot && (thing || (member.Setup.LeanOver && !ActsOnItself(member)));

    /// <summary> True with a hand of the body out on a thing, or on its way back from one. </summary>
    internal static bool HandOnThing(Member member)
    {
        foreach (var hand in member.Hands)
        {
            if (hand.Standard && hand.Act is { World: not null })
                return true;
        }

        return false;
    }

    /// <summary> How long a petting hand that goes out waits for its body to lean over, in seconds: most of the lean's own time, so that it does not get there on a stretched arm. A hold does not wait: it follows the mouse. </summary>
    private static float LeanWait(Member member)
    {
        var angle = member.LeanWanted.Length();
        return angle > 4f * DeformMath.RadiansPerDegree ? LeanSpine.TimeFor(angle) * 0.8f : 0f;
    }

    /// <summary> How far an upper body leans over to bring a hand to a place, in degrees, at the most. </summary>
    public const float LeanMost = 30f, LeanLowMore = 25f, LeanBelowHipsMore = 10f;

    /// <summary> A target closer than this share of the arm's reach is too near for the elbow to fold.
    /// Then the other hand is used if it can reach, or else the upper body leans away. </summary>
    public const float NearShare = 0.42f;

    /// <summary> How far a lean away takes the shoulder, as a share of <see cref="NearShare"/>: a little further, so that it does not stop right at the edge. </summary>
    private const float NearLeanMore = 1.06f;

    /// <summary> How far an upper body leans away from a point too near its shoulder, in degrees, at the most. </summary>
    public const float LeanAwayMost = 14f;

    /// <summary> True when a point on another body is too near this hand's own shoulder for its arm (see <see cref="NearShare"/>), the shoulder as it is before anything leans. </summary>
    public static bool TooNear(HandState hand, Vector3 point)
        => !hand.Foot && hand.Standard && hand.ReachWorld > 0f && Vector3.Distance(hand.ShoulderPlain, point) < hand.ReachWorld * NearShare;

    /// <summary> How the upper body must lean so its shoulder is at least "least" away from a point.
    /// Leans sideways or back, never down. False when no lean is needed or it cannot tell. </summary>
    public static bool LeanAwayFor(Vector3 pivot, Vector3 shoulder, float least, Vector3 point, Vector3 up, out Vector3 lean)
    {
        lean = Vector3.Zero;
        if (!(least > 0f) || Vector3.Distance(shoulder, point) >= least)
            return false;

        var arm = shoulder - pivot;
        var away = shoulder - point;
        away -= up * Vector3.Dot(away, up);
        var axis = Vector3.Cross(arm, away);
        if (away.LengthSquared() < 1e-8f || axis.LengthSquared() < 1e-10f || arm.LengthSquared() < 1e-8f)
            return false;

        axis = Vector3.Normalize(axis);
        float Apart(float angle) => Vector3.Distance(pivot + Vector3.Transform(arm, Quaternion.CreateFromAxisAngle(axis, angle)), point);
        var most = LeanAwayMost * DeformMath.RadiansPerDegree;
        var (low, high) = (0f, most);
        if (Apart(most) > least)
        {
            for (var i = 0; i < 12; i++)
            {
                var middle = 0.5f * (low + high);
                if (Apart(middle) < least)
                    low = middle;
                else
                    high = middle;
            }
        }

        lean = axis * high;
        return float.IsFinite(lean.X + lean.Y + lean.Z);
    }

    /// <summary> How a body bends a little for its own hand that plays between its own legs with its fingers, so the arm gets there.
    /// No other act on itself bends it. </summary>
    private static Vector3 OwnFingerLean(Member member, PoseEditor editor)
    {
        if (!member.HasLeanPivot || !member.Setup.LeanOver)
            return Vector3.Zero;

        foreach (var hand in member.Hands)
        {
            if (!hand.Found || hand.Foot || hand.Act is not { Kind: ActKind.Hold, Phase: ActPhase.Held, Fingering: true, FingerMouth: false } act || !ReferenceEquals(act.Target, member))
                continue;

            var spine = member.LeanSpine;
            spine.Solve(hand.ShoulderPlain, hand.ReachWorld * LeanReach, act.Furthest, out var lean, out var low, FingerLeanMost);
            if (lean == Vector3.Zero || !float.IsFinite(lean.X + lean.Y + lean.Z))
                return Vector3.Zero;

            (member.LeanLowWanted, member.LeanHolds) = (low, true);
            var taken = Math.Clamp(MathF.Max(member.HugWeight, member.KissWeight), 0f, 1f);
            return Capped(editor.DirectionToModel(lean), FingerLeanMost * spine.More(hand.ShoulderPlain) * DeformMath.RadiansPerDegree) * (1f - taken);
        }

        return Vector3.Zero;
    }

    /// <summary> How far an upper body may lean over for a point, in degrees: <see cref="LeanMost"/>, more for a low one, and more for a <paramref name="thing"/>.
    /// Between steps, as the mouse asks, by where the body stood in the last one: the same answer as the step's own. </summary>
    public static float LeanMostFor(HandState hand, Vector3 point, bool thing = false)
    {
        var owner = hand.Owner;
        var (above, more) = (float.MaxValue, thing ? LeanThingMore : 0f);
        if (owner.Editor is { } editor)
            above = Vector3.Dot(point - editor.RootPosition, editor.DirectionToWorld(Vector3.UnitY)) / MathF.Max(editor.WorldPerModel, 0.1f);
        else if (owner.LastSize > 0f)
            above = (point.Y - owner.LastRoot.Y) / MathF.Max(owner.LastSize, 0.1f);

        return MathF.Min(LeanMost + more + LeanBelowHipsMore * (1f - DeformMath.SmoothStep(0.7f, 0.95f, above))
                         + (LeanLowMore - LeanBelowHipsMore) * (1f - DeformMath.SmoothStep(0.2f, 0.4f, above)), LeanThingMost);
    }

    /// <summary> The share of the arm's reach a lean brings the place within: near enough that the arm does not have to lock straight. </summary>
    private const float LeanReach = 0.93f;

    /// <summary> How an upper body that hinges at the lower spine alone would have to lean for a shoulder to come within <paramref name="reach"/> of a point. What is in reach goes by this, as it did before the whole back bent: a bending back gets to all of it (see <see cref="LeanSpine.Solve"/>). </summary>
    public static bool LeanFor(Vector3 pivot, Vector3 shoulder, float reach, Vector3 point, out Vector3 lean, float mostDegrees = LeanMost)
        => LeanSpine.Hinged(pivot, shoulder, reach, point, out lean, mostDegrees);

    /// <summary> How much further than its arm goes a hand may be put on somebody in a hug or a kiss, as a share: the two never stand quite still, and the fingers make up for it. </summary>
    private const float TakenReach = 1.06f;

    /// <summary> True while a hug or a kiss has the back: it leans as that has it. </summary>
    private static bool BackTaken(Member member) => MathF.Max(member.HugWeight, member.KissWeight) >= 0.5f;

    /// <summary> True when this hand gets to a point, leaning its body over if it has to and may (<paramref name="lean"/>), by so many degrees at the most. </summary>
    public static bool Reaches(HandState hand, Vector3 point, float margin, bool both = false, bool lean = true, bool thing = false, float deepest = float.MaxValue)
    {
        if (ArmWay(hand, point, keep: margin > 1f, both, thing) != null)
            return false;

        var reach = hand.ReachWorld * margin;
        if (hand.Foot)
            return Vector3.Distance(hand.ShoulderPlain, point) <= reach && FootGets(hand, point, margin);

        // A back a hug or a kiss has does not lean for a hand as well: it gets to what it gets to from where that carries its shoulder.
        var taken = BackTaken(hand.Owner);
        return Vector3.Distance(hand.ShoulderPlain, point) <= reach || (taken && Vector3.Distance(hand.ShoulderPlain + hand.Carried, point) <= reach * TakenReach)
               || (lean && !taken && MayLean(hand.Owner, thing) && LeanFor(hand.Owner.LeanPivot, hand.ShoulderPlain, reach, point, out _, MathF.Min(LeanMostFor(hand, point, thing), deepest)));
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

    /// <summary> True when the other hand of this hand's body is at the same body too, or asked to be. </summary>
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

    /// <summary> True when the other hand of this hand's body is on the twin of a place of the skin, or asked to be. </summary>
    private static bool OnTwin(HandState hand, Member target, SkinMap map, int node)
    {
        var twin = map.Twin(node);
        if (twin < 0 || OtherArm(hand) is not { } other)
            return false;

        var there = map.Nodes[twin].Spot;
        return (other.Act is { Phase: not ActPhase.Return } act && ReferenceEquals(act.Target, target) && ReferenceEquals(act.Spot, there))
               || (other.Asked is { } ask && ReferenceEquals(ask.Target, target) && ReferenceEquals(ask.Spot, there));
    }

    /// <summary> Begins what a hand is asked for if it may be. </summary>
    private void BeginOrSayWhyNot(HandState hand, ActAsk ask, List<Member> members, bool enabled)
    {
        Vector3? at = null;
        if (ReferenceEquals(ask.Target, hand.Owner) && ask.Spot.Found && ask.Spot.IsShaft)
        {
            at = ShaftAt(ask.Spot, Math.Clamp(ask.Spot.ShaftLength * 0.5f + Within(ask.On).Y, 0f, ask.Spot.ShaftLength)).At;
        }
        else if (ask.World == null && ask.Spot.Found && !ask.Spot.IsShaft && Contains(members, ask.Target))
        {
            var map = SkinFor(hand.Owner, ask.Target, ask.Kind == ActKind.Hold);
            var node = map.IndexOf(ask.Spot);
            if (node >= 0 && map.At(node, Within(ask.On)) is { } here)
                at = here.At;
        }

        var why = ask.World is { } onThing ? WorldWhyNot(hand, onThing, ask.Kind, enabled, going: false) : WhyNot(hand, ask.Target, ask.Spot, KindOf(hand, ask), members, enabled, at: at);
        if (why == null)
        {
            BeginAct(hand, ask);
            return;
        }

        // A pair's hand may be on themself for minutes and not be shown here all that time: the log hears of the same ask and the same reason twice a minute.
        var again = hand.RefusedSerial == ask.Serial;
        hand.RefusedSerial = ask.Serial;
        if (hand.Refused == why && hand.RefusedFor < (again ? 30f : 2f))
            return;

        (hand.Refused, hand.RefusedFor) = (why, 0f);
        var what = KindOf(hand, ask) switch { ActKind.Hold => "take hold of", ActKind.Slap => "slap", _ => "pet" };
        var where = ask.World is { } asked ? $"; a {asked.Kind}, {SpotWords(hand.Owner, asked.Point, asked.Normal)}, {LimbWords(hand, asked.Point)}{(HipsWords(hand.Owner) is { } hips ? $"; {hips}" : string.Empty)}" : string.Empty;
        Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" does not {what} {ask.Target.Label} \"{ask.Spot.Setup.Name}\" ({why}{where})");
    }

    /// <summary> Takes the hand for an act, at once: what held it is remembered and lets go, and the act goes on from where the hand is shown. </summary>
    private void BeginAct(HandState hand, ActAsk ask)
    {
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

        var shown = hand.ShownStep == stepCount - 1;
        var kind = KindOf(hand, ask);
        var strength = float.IsFinite(ask.Strength) ? Math.Clamp(ask.Strength, 0f, 1f) : 0f;
        // Only a pet tells its rhythm and feel there: a hold's three numbers are its pull, or how it goes on by itself.
        var (rhythm, feel) = RhythmOf(kind == ActKind.Tap ? ask.Pull : Vector3.Zero, ask.Serial, hand.Owner.Played ? Feel : TouchFeel.Natural);
        var act = new ActRun
        {
            Serial = ask.Serial,
            Kind = kind,
            Target = ask.Target,
            Spot = ask.Spot,
            On = Within(ask.On),
            Way = float.IsFinite(ask.Way.X + ask.Way.Y) && ask.Way.LengthSquared() > 1e-6f ? Vector2.Normalize(ask.Way) : Vector2.Zero,
            Strength = kind switch { ActKind.Tap => MathF.Min(strength, PetMost), ActKind.Slap => MathF.Max(strength, SlapLeast), _ => strength },
            Pull = kind switch { ActKind.Tap => RhythmSaid(rhythm, feel), ActKind.Slap => Vector3.Zero, _ => ask.Pull },
            Rhythm = rhythm,
            Feel = feel,
            Strokes = kind == ActKind.Slap ? 1 : kind != ActKind.Tap ? 0 : ask.Strokes <= 0 ? PetStrokes : Math.Min(ask.Strokes, PetStrokesMost),
            StrokeFor = (ask.Strokes == 1 ? PatStrokeFor : PetStrokeFor) * StrokeFlow.SlowerBy(feel),
            Phase = kind == ActKind.Hold ? ActPhase.Held : ActPhase.Out,
            Again = kind == ActKind.Slap && hand.Act is { Kind: ActKind.Slap, Phase: ActPhase.Lift } before && ReferenceEquals(before.Target, ask.Target),
            FromModel = shown ? hand.ShownGripModel : hand.GripModel,
            FromPalm = shown ? hand.ShownPalmModel : hand.PalmModel,
            FromFingers = shown ? hand.ShownFingersModel : hand.FingersModel,
        };

        act.GoalModel = act.FromModel;
        (act.GoalPalm, act.GoalFingers) = (act.FromPalm, act.FromFingers);
        if (hand.WristStep == stepCount - 1)
            act.FromJointSet = true;
        (act.Point, act.Normal) = (ask.Spot.WorldPos, ask.Spot.WorldOut);
        if (ask.World is { } onThing)
        {
            act.World = PlaceFor(hand, onThing);
            (act.Point, act.Normal) = (act.World.Point, act.World.Normal);
            act.ThingWas = hand.Thing;
        }

        act.Furthest = act.Nearest = act.Middle = act.Point;

        hand.Act = act;
        hand.ActSerial = ask.Serial;
        Began.Add((hand, act));

        if (kind != ActKind.Hold)
        {
            hand.Asked = null;
            hand.Owner.ActTimes.Add(0f);
        }

        hand.Partner = hand.Wanted = null;
        hand.Spot = hand.WantedSpot = null;
        hand.SpotPinned = hand.Hugging = hand.Holding = false;
        hand.TouchTargetValid = hand.HugTargetValid = hand.FoldHeld = false;
        hand.HeldGap = -1f;
        hand.LetGoShare = hand.LetGoShareVelocity = 0f;
        (hand.Weight, hand.WeightVelocity) = (1f, 0f);

        if (kind == ActKind.Hold)
            Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" takes hold of {ask.Target.Label} \"{ask.Spot.Setup.Name}\"{(act.World is { } on ? $" (a {on.Kind}, {SpotWords(hand.Owner, on.Point, on.Normal)})" : string.Empty)}");
    }

    private void EndAct(HandState hand, ActRun act, string why)
    {
        if (act.Phase == ActPhase.Return)
            return;

        if (act.Kind == ActKind.Hold)
            Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" lets go of {act.Target.Label} \"{act.Spot.Setup.Name}\" ({why}{(act.World != null ? FormattableString.Invariant($", after {act.Time:F1} s") : string.Empty)})");
        else if (!act.Landed)
            Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" does not get to {act.Target.Label} \"{act.Spot.Setup.Name}\" ({why})");

        (hand.Ended, hand.EndedSerial) = (why, act.Serial);
        act.Phase = ActPhase.Return;
        act.Time = 0f;
    }

    /// <summary> A hand in the middle of an act. </summary>
    private void UpdateAct(HandState hand, float blendTime, float dt)
    {
        var act = hand.Act!;
        hand.Holding = hand.Hugging = false;
        if (!hand.Found || !hand.Owner.Ready)
        {
            hand.Act = null;
            hand.Weight = hand.WeightVelocity = 0f;
            return;
        }

        var editor = hand.Owner.Editor!;
        var target = act.Target;
        var spot = act.Spot;
        var there = target.Ready && spot.Found;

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

        var shaft = there && spot.IsShaft;
        if (shaft)
            UpdateShaftRun(hand, act, spot, dt);
        else if (there && act.Phase != ActPhase.Return)
            act.On = map!.ForHand(node, act.On, HandWidth(hand), OnTwin(hand, target, map, node));

        var fingered = there && !shaft ? FingersFor(hand, act) : null;
        var play = default(FingerPlay);
        var playing = false;

        // On the body's real skin where its models were read: the palm rests on it, its edge keeps out of the skin beside it, the fingers close onto it.
        var real = there && !shaft && fingered == null && ByRealSkin(target, spot);
        if (real && act.Phase != ActPhase.Return)
        {
            // How far the palm has to slide is worked out anew from where it is asked to be each frame; the slide itself comes in softly, so that the
            // hand does not jump with it. The fingers go by the way the act points them, not as last shown, which would answer the slide itself.
            var fingersWay = act.WrapWay != Vector3.Zero ? editor.DirectionToWorld(act.WrapWay)
                : hand.ShownStep == stepCount - 1 && hand.ShownFingersModel != Vector3.Zero ? editor.DirectionToWorld(hand.ShownFingersModel) : Vector3.Zero;
            var wanted = RoomOnRealSkin(target, spot, hand, map!, node, act.On, HandWidth(hand), act.LineSet ? act.Line : Vector2.Zero, act.Kind == ActKind.Tap ? act.StrokeReach : 0f, fingersWay) - act.On;
            EaseRoom(act, wanted, dt);
        }
        else if (!real)
        {
            act.Room = Vector2.Zero;
        }

        var shift = there ? SkinShift(target, spot) : Vector3.Zero;
        var outer = there && !shaft && Profiled(target);
        Vector3 Skin(Vector2 on, out Vector3 facing)
        {
            if (shaft)
                return ShaftSkin(act, spot, on, out facing, out _);

            if (there && map!.At(node, real ? map.Clamp(node, on + act.Room, out _) : on) is { } found)
            {
                facing = found.Out;

                // The real skin moves with the bones that give already: only the giving's slide along the skin is the hand's to go along with.
                if (real && OnRealSkin(target, spot, hand, found.At, ref facing, out var onReal))
                    return onReal + (shift - facing * Vector3.Dot(shift, facing));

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
            var step = map!.Slope(node, real ? map.Clamp(node, on + act.Room, out _) : on, way);
            step -= facing * Vector3.Dot(step, facing);
            return step.LengthSquared() > 1e-10f ? Vector3.Normalize(step) : Vector3.Zero;
        }

        var own = ReferenceEquals(target, hand.Owner);
        var slaps = act.Kind == ActKind.Slap;
        if (there && !act.LineSet)
        {
            act.LineSet = true;
            if (slaps)
                act.Line = act.Way != Vector2.Zero ? act.Way : SwingWay(hand, editor, map!.Nodes[node]);
            if (act.Kind == ActKind.Tap)
            {
                act.Line = act.Way != Vector2.Zero ? act.Way : map!.LineOf(node);
                act.StrokeReach = map!.Nodes[node].Radius * (act.Strokes <= 1 ? 0.35f : 0.6f);

                for (var k = 0; own && !shaft && k < 4 && !(OwnStroke(hand, Skin(act.On - act.Line * act.StrokeReach, out _)) && OwnStroke(hand, Skin(act.On + act.Line * act.StrokeReach, out _))); k++)
                    act.StrokeReach *= 0.5f;
                for (var k = 0; hand.Foot && !shaft && k < 4 && !(FootStroke(hand, Skin(act.On - act.Line * act.StrokeReach, out _)) && FootStroke(hand, Skin(act.On + act.Line * act.StrokeReach, out _))); k++)
                    act.StrokeReach *= 0.5f;
            }
        }

        var palmOut = hand.Foot ? 0f : HandShape.HalfThickness * hand.PalmLength;

        var press = shaft ? -ShaftClear : outer && spot.ProfileShare > 0f ? PetPress * (1f - spot.ProfileShare) : PetPress;
        var petCurl = shaft ? HoldCurl : PetCurl;
        var from = editor.ToWorld(act.FromModel);
        var fold = hand.ReachWorld * FoldShare;
        var side = RoundSide(hand, editor);
        act.Time += dt;

        // Where a hand stroking a shaft is along it this frame, by its rhythm: from as it comes down until it has lifted off.
        var flows = shaft && act.Kind == ActKind.Tap && act.Flow.On;
        Vector2 FlowOn()
        {
            var range = act.ShaftHigh - act.ShaftLow;
            var free = spot.ShaftOutside >= spot.ShaftLength - 1e-3f && !act.ShaftShort && !hand.Foot;
            act.ShaftTwist = free && act.ShaftMate == null ? act.Flow.Roll * ShaftRollMost * DeformMath.RadiansPerDegree * ((act.Flow.Seed & 1) == 0 ? 1f : -1f) : 0f;
            act.ShaftTipWeight += ((free && act.ShaftMate != null ? act.Flow.TipWeight : 0f) - act.ShaftTipWeight) * (dt > 0f ? 1f - MathF.Exp(-dt / ShaftPartTime) : 1f);
            act.ShaftSpread = act.ShaftTipWeight * act.Flow.Along * range * 0.5f;
            return act.On + act.Line * (act.ShaftLow + act.Flow.Along * range - act.ShaftSpread - (act.On.Y + spot.ShaftLength * 0.5f));
        }

        var point = Skin(act.On, out var normal);
        var desired = point + normal * palmOut;

        // A slap: which way it swings along the skin, and where it winds up for that.
        var swing = slaps && act.Phase != ActPhase.Return ? AlongSkin(act.On, act.Line) : Vector3.Zero;
        var wound = desired + normal * SlapLift(act.Strength) - swing * SlapBack(act.Strength);
        var curl = 0f;
        var glide = 0f;
        var lands = false;
        ActPhase? next = null;
        switch (act.Phase)
        {
            case ActPhase.Out when slaps:
            {
                desired = wound;
                curl = SlapCurl;
                if (act.OutTime <= 0f)
                    act.OutTime = MathF.Max(MathF.Max(act.Again ? SlapAgain : SlapWind, Vector3.Distance(from, desired) / SlapPace), act.Again ? 0f : LeanWait(hand.Owner));

                act.FromShare = 1f - DeformMath.SmoothStep(0f, act.OutTime, act.Time);
                if (act.Time >= act.OutTime)
                {
                    act.FromShare = 0f;
                    next = ActPhase.Down;
                }

                break;
            }

            case ActPhase.Down when slaps:
            {
                // Faster and faster down to the skin.
                var share = Math.Clamp(act.Time / SlapSwing, 0f, 1f);
                desired = Vector3.Lerp(wound, desired - normal * press, share * share);
                curl = SlapCurl;
                if (share >= 1f)
                {
                    lands = true;
                    act.EndOn = act.On;
                    next = ActPhase.Lift;
                }

                break;
            }

            case ActPhase.Lift when slaps:
            {
                // On along the skin a little as it slows down, then off it.
                var share = Math.Clamp(act.Time / SlapOff, 0f, 1f);
                var on = Math.Clamp(share / 0.6f, 0f, 1f);
                act.EndOn = act.On + (swing == Vector3.Zero ? Vector2.Zero : act.Line * (SlapGoesOn * act.Strength * (1f - (1f - on) * (1f - on))));
                point = Skin(act.EndOn, out normal);
                var up = DeformMath.SmoothStep(0.25f, 1f, share);
                desired = point + normal * (palmOut + PetHover * up - press * (1f - up));
                curl = SlapCurl;
                if (share >= 1f)
                    next = ActPhase.Return;
                break;
            }

            case ActPhase.Out:
            {
                point = Skin(act.On - act.Line * act.StrokeReach, out normal);
                desired = point + normal * (palmOut + PetHover);
                if (act.OutTime <= 0f)
                    act.OutTime = MathF.Max(MathF.Max(0.3f, Vector3.Distance(from, desired) / (PetPace * (hand.Foot ? FootPace : 1f))), LeanWait(hand.Owner));

                act.FromShare = 1f - DeformMath.SmoothStep(0f, act.OutTime, act.Time);
                if (act.Time >= act.OutTime)
                {
                    act.FromShare = 0f;

                    var footBehind = hand.Foot && act.Time < act.OutTime + FootWaitMost && Vector3.Distance(hand.ShownGripWorld, desired) > FootNear;
                    if (!(shaft && act.ShaftMate is { Phase: ActPhase.Out }) && !footBehind)
                        next = ActPhase.Down;
                }

                break;
            }

            case ActPhase.Down:
            {
                point = Skin(flows ? FlowOn() : act.On - act.Line * act.StrokeReach, out normal);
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
                curl = petCurl;
                if (shaft)
                {
                    var along = flows ? FlowOn() : act.On - act.Line * act.StrokeReach;
                    point = Skin(along, out normal);
                    desired = point + normal * (palmOut - press);
                    var shaftSpeed = act.Flow.Speed * (act.ShaftHigh - act.ShaftLow);
                    ShaftGive(target, spot, act, normal, 0.6f + 0.4f * Math.Clamp(MathF.Max(MathF.Abs(shaftSpeed), MathF.Abs(act.ShaftTwist)) / 0.4f, 0f, 1f), stroking: true,
                        ToElbow(hand, point), Math.Clamp(shaftSpeed / ShaftDragSpeed, -1f, 1f));
                    if (!flows || act.Flow.Ending)
                    {
                        act.EndOn = along;
                        next = ActPhase.Lift;
                    }

                    break;
                }

                var all = act.Strokes * act.StrokeFor;
                var time = MathF.Min(act.Time, all);
                var on = act.On + act.Line * (-act.StrokeReach * MathF.Cos(MathF.PI * time / act.StrokeFor));
                point = Skin(on, out normal);
                desired = point + normal * (palmOut - press);
                if (there)
                {
                    var speed = act.StrokeReach * MathF.PI / act.StrokeFor * MathF.Sin(MathF.PI * time / act.StrokeFor);
                    PressGive(target, spot, point, normal, AlongSkin(on, act.Line) * speed);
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
                var share = Math.Clamp(act.Time / (flows ? ShaftLift : PetLift), 0f, 1f);
                var up = DeformMath.SmoothStep(0f, 1f, share);
                point = Skin(flows ? FlowOn() : act.EndOn, out normal);
                desired = point + normal * (palmOut + PetHover * up - press * (1f - up));
                curl = petCurl * (1f - up);
                if (share >= 1f)
                    next = ActPhase.Return;
                break;
            }

            case ActPhase.Held:
            {
                var speed = 0f;
                var drag = Vector3.Zero;
                if (shaft)
                {
                    point = Skin(new Vector2(0f, ShaftHoldOn(hand, act, spot, dt)), out normal);
                    speed = MathF.Abs(act.ShaftHoldVelocity);
                }
                else if (there && target.Editor is { } theirs)
                {
                    if (fingered == null && (hand.Foot || (act.FromShare <= 0f && act.Time > act.OutTime + YieldAfter)))
                    {
                        YieldOnSkin(hand, act, editor, map!, node, shift, dt);
                        if (act.Yield != Vector2.Zero)
                            point = Skin(act.On + act.Yield, out normal);
                    }

                    playing = fingered != null && PlaceFingers(hand, act, fingered, point, editor, theirs, dt, out play);
                    if (playing)
                        (point, normal) = (play.Grip + play.PalmFaces * palmOut, -play.PalmFaces);

                    var (wanted, facing) = (theirs.ToModel(point), theirs.DirectionToModel(normal));
                    if (!act.SkinSet)
                    {
                        (act.SkinModel, act.SkinVelocity, act.SkinOut, act.SkinSet) = (wanted, Vector3.Zero, facing, true);
                    }
                    else
                    {
                        var away = Vector3.Distance(act.SkinModel, wanted) * theirs.WorldPerModel / HoldLongWay;
                        var pace = FollowPace(hand, act) / (1f + away * away);
                        DeformMath.Spring(ref act.SkinModel, ref act.SkinVelocity, wanted, pace, 1f, dt);
                        var turned = Vector3.Lerp(act.SkinOut, facing, 1f - MathF.Exp(-pace * dt));
                        act.SkinOut = turned.LengthSquared() > 1e-8f ? Vector3.Normalize(turned) : facing;
                        if (!float.IsFinite(act.SkinModel.X + act.SkinModel.Y + act.SkinModel.Z + act.SkinVelocity.X + act.SkinVelocity.Y + act.SkinVelocity.Z))
                            (act.SkinModel, act.SkinVelocity, act.SkinOut) = (wanted, Vector3.Zero, facing);
                    }

                    // Fingers that play go with the opening itself: the hold's own lag would draw them out of a body that moves.
                    // Not over a far hop, though: the hold's spring still carries the hand there, and the ride comes in only once it has come.
                    var off = Vector3.Distance(act.SkinModel, wanted) * theirs.WorldPerModel;
                    var ride = playing ? play.Ride * (1f - DeformMath.SmoothStep(GlideFrom, GlideTo, off)) : 0f;
                    if (playing && off <= GlideFrom)
                        act.FingerRides = MathF.Min(act.FingerRides + MathF.Max(dt, 0f), FingerRideIn);
                    if (ride > 0f)
                    {
                        act.SkinModel = Vector3.Lerp(act.SkinModel, wanted, ride);
                        act.SkinVelocity *= 1f - ride;
                        var goesWith = Vector3.Lerp(act.SkinOut, facing, ride);
                        act.SkinOut = goesWith.LengthSquared() > 1e-8f ? Vector3.Normalize(goesWith) : facing;
                    }

                    point = theirs.ToWorld(act.SkinModel);
                    normal = theirs.DirectionToWorld(act.SkinOut);
                    speed = act.SkinVelocity.Length() * theirs.WorldPerModel;
                    glide = Vector3.Distance(act.SkinModel, wanted) * theirs.WorldPerModel;

                    if (real && !playing && OnRealSkin(target, spot, hand, point, ref normal, out var heldOn))
                        point = heldOn;
                    else if (outer && !playing)
                        point = RaiseOntoSkin(target, point, ref normal);

                    drag = playing ? Vector3.Zero : Capped(act.SkinVelocity * (theirs.WorldPerModel * HoldDrag), 0.04f);
                }

                desired = point + normal * palmOut;
                if (act.OutTime <= 0f)
                    act.OutTime = MathF.Max(0.15f, Vector3.Distance(from, desired) / (ActPace * 0.6f * (hand.Foot ? FootPace : 1f)));

                act.FromShare = 1f - DeformMath.SmoothStep(0f, act.OutTime, act.Time);
                var on = 1f - act.FromShare;

                act.SkinSpeed = speed;
                curl = HoldCurl * on * (shaft ? 1f : 1f - 0.5f * DeformMath.SmoothStep(0.06f, 0.45f, speed));
                if (on > 0.7f && there && !playing)
                    HoldGive(target, spot, point, on, shaft ? Vector3.Zero : act.Pull + drag);
                if (on > 0.7f && shaft)
                    ShaftGive(target, spot, act, normal, 0.5f + 0.5f * Math.Clamp(speed / 0.3f, 0f, 1f), stroking: false, ToElbow(hand, point), Math.Clamp(act.ShaftHoldVelocity / ShaftDragSpeed, -1f, 1f));
                break;
            }
        }

        (act.Point, act.Normal) = (point, normal);
        if (shaft)
            act.ShaftS = ShaftNearest(spot, point);
        var contact = point + normal * palmOut;

        act.Furthest = act.Nearest = act.Middle = point;

        // The body leans for the deep end of the fingers' stroke, so that it does not sway with every stroke.
        if (playing)
            act.Furthest = point + play.Deeper;
        if (there && slaps && act.Phase != ActPhase.Return)
            act.Furthest = act.Nearest = act.Middle = Skin(act.On, out _);
        if (there && act.Kind == ActKind.Tap && act.LineSet && act.Phase != ActPhase.Return)
        {
            act.Middle = Skin(act.On, out _);
            var (one, two) = (Skin(act.On - act.Line * act.StrokeReach, out _), Skin(act.On + act.Line * act.StrokeReach, out _));
            var oneFurther = Vector3.DistanceSquared(one, hand.ShoulderPlain) > Vector3.DistanceSquared(two, hand.ShoulderPlain);
            (act.Furthest, act.Nearest) = oneFurther ? (one, two) : (two, one);
        }

        Vector3 goal, palm, fingers;
        var lie = default(SkinLie);
        if (act.Phase == ActPhase.Return && !lands)
        {
            var pull = Vector3.Distance(hand.GripWorld, editor.ToWorld(act.GoalModel));
            var unhurried = act.Kind != ActKind.Hold ? MathF.Min(pull * 0.7f, 0.5f) : MathF.Min(pull * 0.4f, 0.25f);

            if (act.EndJointSet && !shaft)
            {
                var animatedJoint = Quaternion.Normalize(Quaternion.Conjugate(hand.RestLower.Rot) * hand.RestEnd.Rot);
                var left = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(act.EndJoint, animatedJoint)))) / DeformMath.RadiansPerDegree + ReturnHinge * act.EndHinge / DeformMath.RadiansPerDegree;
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

            if (!shaft && act.EndJointSet)
                (lie.KeepJoint, lie.Joint, lie.Forearm, lie.Spring) = (true, act.EndJoint, act.EndForearm, true);
        }
        else
        {
            (hand.Weight, hand.WeightVelocity) = (1f, 0f);
            act.Curl = DeformMath.Ease(act.Curl, curl, ref act.CurlVelocity, dt, 0.1f);
            curl = act.Curl;

            palm = editor.DirectionToModel(-normal);
            fingers = Vector3.Zero;
            var reach = point - hand.ShoulderWorld;
            if (hand.Foot)
                reach = shaft ? ToesOnShaft(hand, Vector3.Cross(ShaftAt(spot, act.ShaftS).Way, normal), editor) : Vector3.Zero;
            else if (shaft)
                reach = Trailing(hand, act, spot, flows, HoldFingersWay(hand, act, spot, normal, reach, editor, dt, ShaftAt(spot, act.ShaftS).Way));
            else if (playing)
                reach = play.Fingers;
            else if (act.Kind == ActKind.Hold && act.Phase == ActPhase.Held && there)
                reach = HoldFingersWay(hand, act, spot, normal, reach, editor, dt);
            else if (act.Kind != ActKind.Hold && there)
                reach = PetFingersWay(act, editor, act.Middle - hand.ShoulderWorld, dt);

            if (!shaft && !playing && hand.HasPalm && !hand.Foot)
            {
                lie.On = lie.Spring = true;
                lie.Pet = act.Kind != ActKind.Hold;
                lie.TurnOver = act.FromShare > 0f || act.Phase is ActPhase.Out;
                lie.Normal = editor.DirectionToModel(normal);
                lie.Wanted = act.Kind == ActKind.Hold && act.Phase == ActPhase.Held && there && TrunkOrLimb(spot) != Vector3.Zero ? editor.DirectionToModel(reach) : Vector3.Zero;
                lie.Lift = true;
                lie.Surface = !there ? new GripSurface { Point = editor.ToModel(point), Normal = lie.Normal }
                    : real ? WithRealSkin(GripOf(spot, point, normal, editor), target, spot, hand, editor)
                    : GripOf(spot, point, normal, editor);
                lie.Out = palmOut / MathF.Max(editor.WorldPerModel, 1e-4f);
                lie.LiftShare = 1f - act.FromShare;
                lie.FromShare = act.FromJointSet ? 0f : act.FromShare;
                (lie.Approach, lie.FromPalm, lie.FromFingers, lie.Toward) = (act.FromShare, act.FromPalm, act.FromFingers, act.GoalFingers);
            }

            var flat = reach - normal * Vector3.Dot(reach, normal);
            if (flat.LengthSquared() > 1e-6f)
            {
                fingers = editor.DirectionToModel(Vector3.Normalize(flat));

                if (shaft && !hand.Foot)
                {
                    var way = ShaftAt(spot, act.ShaftS).Way;
                    var back = flat - way * Vector3.Dot(flat, way);
                    if (back.LengthSquared() > 1e-8f)
                        desired -= Vector3.Normalize(back) * (ShaftGripShift(hand, spot, act.ShaftS) + act.ShaftBack);

                    var (palmWas, fingersWas) = hand.ShownStep == stepCount - 1 && hand.ShownPalmModel != Vector3.Zero && hand.ShownFingersModel != Vector3.Zero
                        ? (editor.DirectionToWorld(hand.ShownPalmModel), editor.DirectionToWorld(hand.ShownFingersModel))
                        : (-normal, Vector3.Normalize(flat));
                    desired += normal * (act.ShaftPush + PalmIntoShaft(hand, spot, desired, -palmWas, fingersWas)) + way * act.ShaftSlide;
                }
            }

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
        if (act is { Phase: ActPhase.Return, World: { } thing })
            grip = OverEdge(hand, grip, hand.GripWorld, goal, thing.Normal, hand.Weight);

        var room = !shaft && !hand.Foot ? RoomFor(hand, act.World != null ? null : target, there ? spot : null) : default;
        var push = Vector3.Zero;
        if (room.Any)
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

        if (act.Phase == ActPhase.Return)
            pushed *= DeformMath.SmoothStep(0f, 0.1f, hand.Weight);
        (hand.WayPush, hand.WayPushStep) = (float.IsFinite(pushed.X + pushed.Y + pushed.Z) ? pushed : Vector3.Zero, stepCount);
        if (hand.WayPush != Vector3.Zero)
            grip += editor.DirectionToWorld(hand.WayPush) * editor.WorldPerModel;

        hand.Pull = Vector3.Distance(hand.GripWorld, grip);

        // A hand held between another body's legs keeps its elbow out to its own side and down: the arm comes in from below, not across the body.
        var atCrotch = !own && !shaft && !hand.Foot && act.Kind == ActKind.Hold && act.Spot.Setup.Template == PartTemplates.Crotch;
        var elbowWay = hand.ArmStep < stepCount - 1 ? Vector3.Zero
            : own || shaft ? new Vector3(hand.IsRight ? -1f : 1f, -0.35f, -0.1f)
            : atCrotch ? new Vector3(hand.IsRight ? -1f : 1f, -0.6f, -0.25f)
            : Vector3.Zero;
        hand.ToeCurl = Math.Clamp(curl / HoldCurl, 0f, 1f);
        var shortfall = WriteArm(hand, editor.ToModel(grip), facingPalm ? palm : Vector3.Zero, facingPalm ? fingers : Vector3.Zero, facingPalm, hand.Weight, stepCount, dt, sideHint: elbowWay, softReach: true, lie: lie, room: room);
        if (hand.Foot && act.Phase != ActPhase.Return && hand.ArmStep == stepCount)
            (act.GoalPalm, act.GoalFingers) = (hand.LiePalm, hand.LieFingers);
        if (lie.On)
        {
            (act.EndJoint, act.EndJointSet, act.EndForearm, act.EndHinge) = (hand.WristJoint, true, hand.LieForearm, hand.HingeTurned);
            (act.GoalPalm, act.GoalFingers) = (hand.LiePalm, hand.LieFingers);
            act.GoalModel += lie.Normal * (hand.LieLift / MathF.Max(editor.WorldPerModel, 1e-4f));
        }
        var fingersToo = hand.HasPalm && !hand.Foot;
        if (fingersToo && playing)
        {
            PoseFingerPlay(hand, play.Closed, dt);
        }
        else if (fingersToo && (shaft || act.Kind == ActKind.Hold))
        {
            var (shape, closed) = shaft ? (HandShape.ShaftGrip, 1f) : (HandShape.BodyGrip, HoldLight);
            closed *= Math.Clamp(curl / HoldCurl, 0f, 1f);
            if (shaft && there && (act.Phase is ActPhase.Held or ActPhase.Down or ActPhase.Stroke or ActPhase.Lift || (act.Phase == ActPhase.Out && act.FromShare < 0.5f)))
                FingersOn(hand, ShaftSurface.Of(spot, editor), closed, shape, hand.Weight, dt, shaft: true, slack: flows ? StrokeFlow.SlackOf(act.Feel) * act.Flow.Loose : act.Kind == ActKind.Hold ? StrokeFlow.SlackOf(act.Feel) * act.HoldLoose : 0f);
            else if (!shaft && there && lie.On && act.Phase == ActPhase.Held)
                FingersOn(hand, lie.Surface, closed, shape, hand.Weight, dt, measured: lie.Surface.Measured);
            else
                KeepFingers(hand, closed, shape, hand.Weight, dt, shaft ? ThumbOffShaft : 0f);
        }
        else if (fingersToo)
        {
            var closed = hand.Weight > 1e-4f ? Math.Clamp(curl / hand.Weight, 0f, 1f) : 0f;
            if (lie.On && there)
                FingersOn(hand, lie.Surface, closed, HandShape.FullGrip, hand.Weight, dt, measured: lie.Surface.Measured);
            else
                PoseFingers(hand, closed, HandShape.FullGrip, hand.Weight, dt);
        }

        if (shaft && act.Phase != ActPhase.Return && !hand.Foot)
            FitOnShaft(hand, act, spot, dt);

        hand.Holding = act.Kind == ActKind.Hold && act.Phase == ActPhase.Held;
        hand.MeetWorld = act.Point;
        hand.Shortfall = shortfall * editor.WorldPerModel;
        hand.Gap = Vector3.Distance(hand.ShownGripWorld, contact);
        if (playing)
        {
            FingersDone(hand, act, fingered!, play, dt);
        }
        else
        {
            // What the fingers learnt at one opening does not go along when the hold moves on: not how far beside their place they were, nor that they fell short.
            (act.FingerTipSet, act.FingerDepth, act.Fingering, act.FingerInSaid) = (false, 0f, false, false);
            (act.FingerShortFor, act.FingerShortSaid, act.FingerFix) = (0f, false, Vector3.Zero);
        }

        if (lands)
            Land(hand, act, contact, there, swing);

        if (next is { } phase && act.Phase != ActPhase.Return)
            (act.Phase, act.Time) = (phase, 0f);
    }

    /// <summary> Which way a petting hand's fingers point: from the shoulder to the middle of the stroke.
    /// Not to the palm itself: near the shoulder the hand would flip over as it strokes past. </summary>
    private static Vector3 PetFingersWay(ActRun act, PoseEditor editor, Vector3 toMiddle, float dt)
    {
        if (!float.IsFinite(toMiddle.X + toMiddle.Y + toMiddle.Z) || toMiddle.LengthSquared() < 1e-8f)
            return act.WrapWay != Vector3.Zero ? editor.DirectionToWorld(act.WrapWay) : toMiddle;

        return TurnFingers(act, editor, Vector3.Normalize(editor.DirectionToModel(toMiddle)), dt);
    }

    /// <summary> The way a stroking hand's fingers point across a shaft, the wrist going first and the fingers trailing a little behind it. Only on a shaft that is in nothing. </summary>
    private static Vector3 Trailing(HandState hand, ActRun act, SpotState spot, bool flows, Vector3 across)
    {
        if (!flows || hand.Foot || act.ShaftShort || spot.ShaftOutside < spot.ShaftLength - 1e-3f || across.LengthSquared() < 1e-8f)
            return across;

        var angle = ShaftTrailMost * DeformMath.RadiansPerDegree * Math.Clamp(act.Flow.Trail / ShaftTrailFull, -1f, 1f);
        return Vector3.Normalize(across) - ShaftAt(spot, act.ShaftS).Way * MathF.Tan(angle);
    }

    /// <summary> How quickly two hands on a shaft part for play near the tip and come together again, in seconds. </summary>
    private const float ShaftPartTime = 0.12f;

    /// <summary> How an act's hand is pushed out round large breasts on its way (see UpdateAct): in seconds to follow, and in metres a second at the most. </summary>
    private const float PushSettle = 0.08f, PushFastest = 0.6f;

    /// <summary> From how far behind where it is asked to be a held hand counts as on its way somewhere, to fully, in metres. </summary>
    private const float GlideFrom = 0.05f, GlideTo = 0.125f;

    /// <summary> How fast a wrist turns back to the animation's as a hand comes back from an act, in degrees a second, on average. </summary>
    private const float ReturnWristPace = 300f;

    /// <summary> A hand that has come to its place waits this long before it slides after what it cannot reach, in seconds: its back may still be on the way. </summary>
    private const float YieldAfter = 0.5f;

    /// <summary> How much an upper arm turned about itself counts beside that: the forearm and the wrist turn back with it at once. </summary>
    private const float ReturnHinge = 2f;

    /// <summary> How far the fingers close in a hold, 0 to 1: firmer than a hand that only rests. </summary>
    private const float HoldCurl = 0.65f;

    /// <summary> How quickly a held hand follows where it is asked to be on the skin, in radians a second. </summary>
    private const float HoldFollow = 20f, HoldFollowFar = 9f;

    /// <summary> So little of a move is none, in metres; and from how long at the same place on a pair's hand follows that pair's own body as at home, to fully, in seconds. </summary>
    private const float StillWithin = 0.002f, StillFrom = 0.4f, StillTo = 1.2f;

    /// <summary> How quickly this hand follows. What a pair's plugin says of a hand comes a few times a second, so it goes there softly. One that stays where it is on their own body has only that body to go along
    /// with, which moves here every frame: as softly as that it would trail behind a dance by a hand's width, which it does not at home. </summary>
    private static float FollowPace(HandState hand, ActRun act)
        => hand.Owner.Played ? HoldFollow : !ReferenceEquals(act.Target, hand.Owner) ? HoldFollowFar
            : HoldFollowFar + (HoldFollow - HoldFollowFar) * DeformMath.SmoothStep(StillFrom, StillTo, act.StillFor);

    /// <summary> A way so long, in metres, that a held hand asked to be that far off follows at half its usual pace; shorter ways hardly slow it. </summary>
    private const float HoldLongWay = 0.15f;

    /// <summary> How far the skin goes along with a held hand moving over it: as far as the hand gets in this many seconds. </summary>
    private const float HoldDrag = 0.05f;

    /// <summary> A pet: how far above the skin the palm comes in and goes off, how far it presses in, how long it takes to settle and to lift, and how far its fingers close. </summary>
    private const float PetHover = 0.035f, PetPress = 0.004f, PetSettle = 0.15f, PetLift = 0.2f, PetCurl = 0.2f;

    /// <summary> A slap: how long it takes to wind up at the least, and right after another, how long the swing takes, and how long it goes on along the skin and off it, in seconds; how fast the hand goes out for it,
    /// in metres a second at the most; how far a full one goes on along the skin, in metres; and how far its fingers close: hardly. </summary>
    private const float SlapWind = 0.2f, SlapAgain = 0.15f, SlapSwing = 0.12f, SlapOff = 0.22f, SlapPace = 2.2f, SlapGoesOn = 0.06f, SlapCurl = 0.05f;

    /// <summary> How far off the skin's middle point the palm of a slap may lie by the shape of what it lands on, in metres. </summary>
    private const float SlapLies = 0.04f;

    /// <summary> How far off the skin a slap winds up, in metres, and how far back against the way it swings: more for a harder one. </summary>
    private static float SlapLift(float strength) => 0.06f + 0.12f * strength;

    /// <inheritdoc cref="SlapLift"/>
    private static float SlapBack(float strength) => 0.04f + 0.14f * strength;

    /// <summary> The way a hand swings by itself: across in front of its own body, the right one to the left. Along the skin of a place, in its two directions; zero where the skin faces that way itself. </summary>
    private static Vector2 SwingWay(HandState hand, PoseEditor editor, in SkinNode place)
    {
        var across = editor.DirectionToWorld(hand.IsRight ? Vector3.UnitX : -Vector3.UnitX);
        var way = new Vector2(Vector3.Dot(across, place.Across), Vector3.Dot(across, place.Along));
        return float.IsFinite(way.X + way.Y) && way.LengthSquared() > 0.09f ? Vector2.Normalize(way) : Vector2.Zero;
    }

    /// <summary> How fast a hand goes out to pet, in metres a second, at the most: unhurried. </summary>
    private const float PetPace = 1.5f;

    /// <summary> How many times a pet goes across when nothing else is asked for, and at the most; and how long once across takes, for a pet and for a short pat. </summary>
    public const int PetStrokes = 4, PetStrokesMost = 8;
    public const float PetStrokeFor = 0.3f, PatStrokeFor = 0.24f;

    private readonly Dictionary<(Member Target, bool Hold, bool Adult, bool Own, bool Stranger), SkinMap> skins = new();

    /// <summary> True when what is for adults is between these two at all: both take part, and it is switched on. </summary>
    private bool AdultBetween(Member actor, Member target) => AllowAdult && actor.Setup.Adult && actor.TakesPart && target.TakesPart;

    /// <summary> The skin of a body as far as this character's hand may be on it, to take hold or to pet: worked out once a frame. </summary>
    private SkinMap SkinFor(Member actor, Member target, bool hold)
    {
        var key = (target, hold, AdultBetween(actor, target), ReferenceEquals(actor, target), actor.Stranger);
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

    /// <summary> Works out the skin of a body as far as this character's hand may be on it, from the places as they were last read. </summary>
    public void BuildSkin(Member actor, Member target, bool hold, SkinMap into)
    {
        if (ReferenceEquals(actor, target))
            into.BuildOwn(target.Spots, AdultBetween(actor, target));
        else
            into.Build(target.Spots, hold, AdultBetween(actor, target), actor.Stranger);
    }

    /// <summary> What is left of a touch on the ears or the tail a moment later. </summary>
    private static float Faded(float felt, float dt)
    {
        felt *= MathF.Exp(-dt / SensitiveFelt);
        return felt < 0.01f ? 0f : felt;
    }

    /// <summary> A hand at the ears or the tail: felt there, <paramref name="level"/> 0 to 1; a pet that lands makes them twitch anew. </summary>
    private static void Tender(Member target, SpotState spot, float level, bool landed)
    {
        level = Math.Clamp(level, 0f, 1f);
        if (spot.Setup.Template == PartTemplates.Ears)
        {
            target.EarsFelt = MathF.Max(target.EarsFelt, level);
            if (landed && target.EarsSince > TwitchApart)
                target.EarsSince = 0f;
        }
        else if (spot.Setup.Template == PartTemplates.Tail)
        {
            target.TailFelt = MathF.Max(target.TailFelt, level);
            if (landed && target.TailSince > TwitchApart)
                target.TailSince = 0f;
        }
    }

    /// <summary> A pet lands on a place that feels it more (the ears, the tail, a place for adults); a slap is felt anywhere. </summary>
    private void Shudder(Member target, SpotState spot, float level, bool slap = false)
    {
        var template = spot.Setup.Template;
        var adult = PartTemplates.IsAdult(template);
        if (!AutoReactions || !target.Setup.Reacts || target.NoAdult || target.InEmote || (adult && !AllowAdult)
            || !(slap || adult || template is PartTemplates.Ears or PartTemplates.Tail) || target.React.SinceShiver <= ShiversApart)
            return;

        (target.React.Shiver, target.React.ShiverTime, target.React.SinceShiver) = ((adult ? 0.5f : 0.35f) + 0.4f * Math.Clamp(level, 0f, 1f), 0f, 0f);
    }

    /// <summary> A pet's palm comes down, or a slap's: if it got to the skin, the body feels it, once. </summary>
    /// <param name="swing"> The way a slap goes along the skin, in the world: it pushes that way a little too. </param>
    private void Land(HandState hand, ActRun act, Vector3 contact, bool there, Vector3 swing)
    {
        if (act.Landed)
            return;

        act.Landed = true;
        var target = act.Target;
        var slap = act.Kind == ActKind.Slap;
        var what = slap ? "slaps" : act.Strokes <= 1 ? "pats" : "pets";

        // A flat hand on round skin lies a little off it: that is no miss for one that swings.
        var lies = slap ? Math.Clamp(hand.LieLift, 0f, SlapLies) : 0f;
        if (!there || Vector3.Distance(hand.ShownGripWorld, contact) > LandWithin + lies)
        {
            act.Missed = true;
            Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" reaches for {target.Label} \"{act.Spot.Setup.Name}\" and does not get there");
            return;
        }

        var strength = Math.Clamp(act.Strength, 0f, slap ? 1f : PetMost);
        var into = slap ? Vector3.Normalize(swing * 0.4f - act.Normal) : -act.Normal;
        Knock(target, act.Spot, act.Point, into, strength, soft: !slap && act.Strokes > 1);
        if (slap)
            Wobble(target, act.Spot, act.Point, act.Normal, swing, strength);
        target.PetPulse = MathF.Max(target.PetPulse, strength);
        target.PetPeak = MathF.Max(target.PetPeak, strength);
        if (PartTemplates.IsAdult(act.Spot.Setup.Template))
            target.Sensitive = MathF.Max(target.Sensitive, strength);
        Tender(target, act.Spot, strength / PetMost, landed: true);
        Shudder(target, act.Spot, slap ? strength : strength / PetMost, slap);
        Landed.Add(new ActLanded(hand.Owner, target, act.Spot, act.Kind, strength, act.Point, act.Normal));
        Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" {what} {target.Label} \"{act.Spot.Setup.Name}\" ({strength * 100f:F0} % of full strength)");
    }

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

    /// <summary> The springs of a soft part on this body, made when first needed: one bone, or for a chain every link. </summary>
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

    /// <summary> Something knocks a body at one of its places, as hard as <paramref name="strength"/> (0 to 1). </summary>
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

    /// <summary> A knock at a point on a place, into the body along <paramref name="push"/> (in the world). </summary>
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

        var carried = template == PartTemplates.Head ? MathF.Max(strength, 0.6f) : DeformMath.SmoothStep(0.2f, 0.7f, strength) * strength;
        if (carried > 0f && !soft)
        {
            var carrier = SoftParts.Carrier(template);
            GivesFor(target, carrier, string.Empty, giveScratch);
            Kick(editor, giveScratch, carrier, at, push, carried * give, template);
        }
    }

    /// <summary> How much harder a slap throws what is soft than its knock alone, for how long that wobbles on, in seconds, and how little holds it back meanwhile. </summary>
    private const float SlapThrows = 1.2f, WobbleFor = 1.8f, WobbleDamping = 0.07f;

    /// <summary> How much of a slap goes on into the same part on the other side, and into the soft part next to it. </summary>
    private const float WobbleAcross = 0.45f, WobbleBeside = 0.6f;

    /// <summary> How much further than otherwise what wobbles may go, at the most; and how fast it may be thrown, as a share of what one full slap does: many in a row do not add up. </summary>
    private const float WobbleRoom = 0.6f, WobbleMost = 1.3f;

    /// <summary> A slap has landed: beside its knock into the body the soft part under it is thrown along the skin, the way of the slap and up, and swings on for a while; and it ripples into the
    /// other side and the part beside it. </summary>
    private void Wobble(Member target, SpotState spot, Vector3 point, Vector3 normal, Vector3 swing, float strength)
    {
        var give = Math.Clamp(target.Setup.Give, 0f, 1.5f);
        if (target.Editor is not { } editor || !(give > 0f) || !(strength > 0f))
            return;

        var (template, side) = (spot.Setup.Template, SoftParts.SideOf(spot.Setup));
        var at = editor.ToModel(point);
        var up = editor.DirectionToWorld(Vector3.UnitY);
        var push = swing + 0.7f * (up - normal * Vector3.Dot(up, normal));
        push = push.LengthSquared() > 1e-4f ? editor.DirectionToModel(Vector3.Normalize(push)) : Vector3.Zero;
        void Throw(string part, string on, float share)
        {
            if (SoftParts.For(part) is not { Chain: false } soft)
                return;

            GivesFor(target, soft, on, giveScratch);
            Kick(editor, giveScratch, soft, at, push, SlapThrows * share * strength * give, part);
            foreach (var state in giveScratch)
            {
                state.Wobble = MathF.Max(state.Wobble, Math.Clamp(MathF.Sqrt(strength) * MathF.Min(1f, share + 0.25f), 0f, 1f));
                var full = 2f * MathF.PI * state.Hertz * KickShare * (1f + SlapThrows) * WobbleMost * give;
                state.OffVelocity = Capped(state.OffVelocity, soft.ImpactOffset * full);
                state.TurnVelocity = Capped(state.TurnVelocity, soft.ImpactTurn * DeformMath.RadiansPerDegree * full);
                state.BulgeVelocity = Math.Clamp(state.BulgeVelocity, -soft.ImpactDent * full, soft.ImpactDent * full);
            }
        }

        // Hips have nothing soft of their own: what is hit there is the butt.
        var hit = template == PartTemplates.Hips ? PartTemplates.Butt : template;
        Throw(hit, side, template == PartTemplates.Hips ? 0.7f : 1f);
        if (hit is not (PartTemplates.Butt or PartTemplates.Chest or PartTemplates.Thighs or PartTemplates.InnerThighs))
            return;

        if (side is "l" or "r" && hit is PartTemplates.Butt or PartTemplates.Chest)
            Throw(hit, side == "l" ? "r" : "l", WobbleAcross);
        if (hit == PartTemplates.Butt)
            Throw(PartTemplates.Thighs, side, WobbleBeside);
        else if (hit is PartTemplates.Thighs or PartTemplates.InnerThighs)
            Throw(PartTemplates.Butt, side, WobbleBeside);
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

            var arm = at - now.Pos;
            var turn = arm.LengthSquared() > 1e-8f ? Vector3.Cross(Vector3.Normalize(arm), push) : Vector3.Zero;

            if (template == PartTemplates.Head && part == SoftParts.Head && turn.LengthSquared() < 0.09f)
                turn = Vector3.UnitX * 0.6f;

            give.TurnVelocity += turn * (part.ImpactTurn * DeformMath.RadiansPerDegree * amount * pace * share);
        }
    }

    /// <summary> A hold has the skin at a point: what is soft there goes where it is pulled, as far as it gives, and is squeezed a little. </summary>
    private void HoldGive(Member target, SpotState spot, Vector3 point, float on, Vector3 pull)
    {
        var level = 0.35f + 0.65f * Math.Clamp(pull.Length() / 0.08f, 0f, 1f);
        target.GrabbedLevel = MathF.Max(target.GrabbedLevel, level * on);
        if (PartTemplates.IsAdult(spot.Setup.Template))
            target.Sensitive = MathF.Max(target.Sensitive, 0.7f * level * on);
        Tender(target, spot, 0.6f * level * on, landed: false);

        if (target.Editor is not { } editor || SoftParts.For(spot.Setup.Template) is not { } part)
            return;

        var give = Math.Clamp(target.Setup.Give, 0f, 1.5f);
        if (give <= 0f)
            return;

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

    /// <summary> A pet's palm is on the skin: what is soft there gives a little under it and goes along with the stroke, and a head being petted bows a little. </summary>
    private void PressGive(Member target, SpotState spot, Vector3 point, Vector3 normal, Vector3 moving)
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

    /// <summary> Lets every giving bone swing on for this frame and writes where it is, on top of the pose as it stands. </summary>
    private bool WriteGive(List<Member> members, float dt)
    {
        TakeImpacts(members);
        var any = false;
        foreach (var member in members)
        {
            member.GiveMoved = false;

            if (member.LeanWanted != Vector3.Zero || member.Lean != Vector3.Zero || member.Rock != Vector3.Zero || member.LeanNeck != Vector3.Zero)
            {
                // The bend goes lower or higher softly; a body that begins to lean has it where it is asked for at once, and one coming up keeps it.
                if (member.Lean == Vector3.Zero)
                    member.LeanLow = member.LeanLowWanted;
                else if (member.LeanWanted != Vector3.Zero)
                    member.LeanLow += (member.LeanLowWanted - member.LeanLow) * (dt > 0f ? 1f - MathF.Exp(-dt / LeanSpine.LowTime) : 0f);

                // A pet leans softly. A hold leans quickly, as an arm that settles on a body still on its way wrings its wrist.
                // A hand on a thing takes as long as the hips do, so the back does not bend double first.
                var quick = member.LeanHolds || member.LeanWanted.LengthSquared() < member.Lean.LengthSquared();
                var pace = 4.74f / (HandOnThing(member) ? MathF.Max(LeanSpine.TimeFor(member.LeanWanted.Length()) + ThingLeanSlower, member.ReachGoes ? member.ReachTime : 0f)
                    : quick ? LeanSpine.QuickTime : LeanSpine.TimeFor(member.LeanWanted.Length()));
                DeformMath.Spring(ref member.Lean, ref member.LeanVelocity, member.LeanWanted, pace, 1f, dt);
                if (!float.IsFinite(member.Lean.X + member.Lean.Y + member.Lean.Z) || (member.LeanWanted == Vector3.Zero && member.Lean.LengthSquared() < 1e-8f && member.LeanVelocity.LengthSquared() < 1e-6f))
                    member.Lean = member.LeanVelocity = Vector3.Zero;

                // Leaning over for a hand the head stays up; leaning in for a kiss it goes along, or the neck has to crane for it.
                var headUp = LeanSpine.NeckBack * (1f - Math.Clamp(member.KissWeight, 0f, 1f));
                member.LeanNeck += (member.Lean * headUp - member.LeanNeck) * (dt > 0f ? 1f - MathF.Exp(-dt / LeanSpine.NeckLag) : 0f);
                if (!float.IsFinite(member.LeanNeck.X + member.LeanNeck.Y + member.LeanNeck.Z) || (member.Lean == Vector3.Zero && member.LeanNeck.LengthSquared() < 1e-8f))
                    member.LeanNeck = Vector3.Zero;

                if (member.Ready && member.Editor is { } own && WriteLean(own, member, dt))
                {
                    member.GiveMoved = true;
                    any = true;
                }
            }

            if (member.Give.Count == 0)
                continue;

            if (member.Editor is not { } editor || !member.Ready)
            {
                member.Give.Clear();
                continue;
            }

            for (var i = member.Give.Count - 1; i >= 0; i--)
            {
                var give = member.Give[i];
                var part = give.Part;

                if (give.HeldStep < stepCount - 1)
                {
                    give.OffTarget = give.TurnTarget = Vector3.Zero;
                    give.BulgeTarget = 0f;
                }

                var pace = 2f * MathF.PI * give.Hertz;

                // Loose for a while after a slap, then firmer and firmer as it was.
                var damping = part.Damping + (MathF.Min(part.Damping, WobbleDamping) - part.Damping) * MathF.Min(1f, 1.4f * give.Wobble);
                var further = 1.5f * (1f + WobbleRoom * give.Wobble);
                give.Wobble = give.Wobble > 0.01f ? give.Wobble * MathF.Exp(-dt / WobbleFor) : 0f;
                DeformMath.Spring(ref give.Off, ref give.OffVelocity, give.OffTarget, pace, damping, dt);
                DeformMath.Spring(ref give.Turn, ref give.TurnVelocity, give.TurnTarget, pace, damping, dt);
                var bulge = new Vector3(give.Bulge, 0f, 0f);
                var bulgeVelocity = new Vector3(give.BulgeVelocity, 0f, 0f);
                DeformMath.Spring(ref bulge, ref bulgeVelocity, new Vector3(give.BulgeTarget, 0f, 0f), pace, damping, dt);
                (give.Bulge, give.BulgeVelocity) = (bulge.X, bulgeVelocity.X);

                var softness = Math.Clamp(member.Setup.Give, 0f, 1.5f);
                give.Off = Capped(give.Off, MathF.Max(part.MostOffset, part.ImpactOffset) * softness * further);
                give.Turn = Capped(give.Turn, MathF.Max(part.MostTurn, part.ImpactTurn) * DeformMath.RadiansPerDegree * softness * further);
                give.Bulge = Math.Clamp(give.Bulge, -0.3f, 0.3f);

                var finite = float.IsFinite(give.Off.X + give.Off.Y + give.Off.Z + give.Turn.X + give.Turn.Y + give.Turn.Z + give.Bulge
                                            + give.OffVelocity.X + give.OffVelocity.Y + give.OffVelocity.Z + give.TurnVelocity.X + give.TurnVelocity.Y + give.TurnVelocity.Z + give.BulgeVelocity);
                if (!finite || (give.HeldStep < stepCount - 1 && give.AtRest))
                {
                    member.Give.RemoveAt(i);
                    continue;
                }
            }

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

    /// <summary> Bends the back by how far the body leans, each bone of the spine its share from the top down, the lowest with the rock of its strokes too; and turns the neck back so the head stays up. </summary>
    private static bool WriteLean(PoseEditor own, Member member, float dt)
    {
        var spine = new LeanSpine { Low = float.IsFinite(member.LeanLow) ? member.LeanLow : 1f };
        for (var i = 0; i < LeanSpine.Bones.Length; i++)
        {
            if (LeanBone(own, member, i) is { Valid: true } bone && own.TryGet(bone, out var at))
                spine.Add(at.Pos);
            else if (i == 0)
                return false;
        }

        var (angle, rock, moved) = (member.Lean.Length(), member.Rock.Length(), false);
        var place = spine.Count;
        for (var i = LeanSpine.Bones.Length - 1; i >= 0; i--)
        {
            if (LeanBone(own, member, i) is not { Valid: true } bone || !own.TryGet(bone, out var at))
                continue;

            place--;
            var turn = angle > 1e-5f ? Quaternion.CreateFromAxisAngle(member.Lean / angle, angle * spine.Share(place)) : Quaternion.Identity;
            if (place == 0 && rock > 1e-6f)
                turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(member.Rock / rock, rock) * turn);
            if (turn.IsIdentity)
                continue;

            own.MoveSubtree(bone, at.Pos, at.Pos, turn, includeSelf: true, exclude: BoneRef.None);
            moved = true;
        }

        // What the bow tipped it back already comes off that: a neck goes only so far.
        var craned = member.LeanNeck.Length();
        var back = MathF.Min(craned, MathF.Max(KissSolve.NeckBackMost * DeformMath.RadiansPerDegree - member.BowNeck, 0f));
        if (back > 1e-5f && own.Find("j_kubi") is { Valid: true } neck && own.TryGet(neck, out var neckAt))
        {
            own.MoveSubtree(neck, neckAt.Pos, neckAt.Pos, Quaternion.CreateFromAxisAngle(member.LeanNeck / craned, -back), includeSelf: true, exclude: BoneRef.None);
            moved = true;
        }

        // Bent well over for something its arms hang on, as they do in a bow from the hips.
        member.LeanHang = DeformMath.Ease(member.LeanHang, HandOnThing(member) ? 1f : 0f, ref member.LeanHangVelocity, dt, LeanSpine.LowTime);
        if (member.LeanHang > 0f && angle > 1e-5f)
            HangArms(member, own, Quaternion.CreateFromAxisAngle(member.Lean / angle, -angle * BowArms * member.LeanHang));

        return moved;
    }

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

        var turned = Quaternion.Normalize(Quaternion.Conjugate(editor.RootRotation) * hand.ShownWristRot * Quaternion.Conjugate(hand.RestEnd.Rot));
        hand.ShownGripModel = editor.ToModel(hand.ShownGripWorld);
        hand.ShownPalmModel = hand.HasPalm ? Vector3.Transform(hand.PalmModel, turned) : Vector3.Zero;
        hand.ShownFingersModel = hand.HasPalm ? Vector3.Transform(hand.FingersModel, turned) : Vector3.Zero;
        hand.ShownFingersWorld = hand.HasPalm ? editor.DirectionToWorld(hand.ShownFingersModel) : Vector3.Zero;
        hand.ShownForearmModel = editor.TryGet(hand.Lower, out var elbow) && editor.TryGet(hand.End, out var wrist) && (wrist.Pos - elbow.Pos).LengthSquared() > 1e-10f
            ? Vector3.Normalize(wrist.Pos - elbow.Pos) : Vector3.Zero;
        hand.ShownStep = stepCount;
    }
}
