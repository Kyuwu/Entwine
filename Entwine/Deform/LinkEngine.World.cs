using System;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class HandState
{
    /// <summary> Why the last act this limb was in ended, in the log's words, and that act's serial: so whoever keeps asking for it knows whether to try again. </summary>
    public string? Ended;
    public int EndedSerial = int.MinValue;

    /// <summary> The serial of the last hold on somebody else that was pulled out of this limb's reach: it snapped, and is over for good. </summary>
    public int SnappedSerial = int.MinValue;
}

/// <summary> A hand or foot held on a thing in the world (furniture, a wall, the ground) as it is held on skin: the place a point and a facing instead of a body. </summary>
internal sealed partial class LinkEngine
{
    /// <summary> What a hold on a thing has for its body and its place, so every reader of an act has one: in no list, never drawn, with no places of its own. </summary>
    internal readonly Member Things = new(new CharacterSetup { Name = "the world" }, "the world");

    private SpotState? thing;

    /// <inheritdoc cref="Things"/>
    internal SpotState Thing => thing ??= new SpotState(Things, new SpotSetup { Name = "a thing", Enabled = false });

    /// <summary> Which zone the user's character is in, set by the host every frame: a limb on a thing lets go when it changes. </summary>
    public uint Zone { get; set; }

    /// <summary> How far from its place on a thing a limb may be shown and still count as there, in metres. </summary>
    public const float ThingWithin = 0.03f;

    /// <summary> How much further than the mouse asked a foot may be when its hold on a thing begins, as a share of its reach. </summary>
    private const float FootHair = 1.04f;

    /// <summary> How far behind a surface a hand's shoulder or a foot's hip may be and the surface still be taken, in metres: a wall the body leans on. </summary>
    private const float ThingBehind = 0.05f;

    /// <summary> How far past the reach a limb may be to take a place on a thing back, as a share of it: less than a held one keeps, so it does not go and come at the edge. </summary>
    private const float ThingTakeBack = 1.1f;

    /// <summary> The place on a thing this limb holds or is on its way to, as the engine has it (where its body stood included); null on its way back or on a body. </summary>
    public static WorldPlace? OnThing(HandState hand) => hand.Act is { World: { } place, Phase: not ActPhase.Return } ? place : null;

    /// <summary> The place on a thing pairs are told of for this limb: one of the user's own hands or feet held there or on its way, its body's stand known. </summary>
    public static WorldPlace? ThingForPairs(HandState hand)
        => hand.Owner.IsLocal && (hand.Standard || hand.Foot) && hand.Act is { Kind: ActKind.Hold, World: { Placed: true, Told: false } place, Phase: not ActPhase.Return } ? place : null;

    /// <summary> How long a pair's limb on a thing takes to get most of the way to where a new word of theirs puts it, in seconds: a drag heard about once
    /// a second slides rather than steps. </summary>
    private const float ToldEase = 0.45f;

    /// <summary> A pair's body stands here below this many metres and degrees a second, for this long; at the soonest and the latest this long after their word, in
    /// seconds, that is where the word was meant from. </summary>
    private const float ToldStill = 0.05f, ToldTurning = 20f, ToldStands = 0.3f, ToldSoonest = 0.5f, ToldLatest = 3f;

    /// <summary> A pair's limb is not sent after a place further than this many times its reach, and lets go of one further than that: their body is drawn
    /// somewhere else than here, as while Line up has moved it. </summary>
    private const float ToldNear = 3.4f, ToldLost = 3.9f;

    private static bool NowhereNear(HandState hand, Vector3 point, float reaches) => Vector3.Distance(hand.ShoulderPlain, point) > hand.ReachWorld * reaches;

    /// <summary> And a sole not after one that stays this much further off than its leg and hips bring it, in metres, nor kept on one past the second: the body would stand on one leg with
    /// the other held out in the air. </summary>
    private const float ToldSoleShort = 0.25f, ToldSoleLost = 0.35f;

    /// <summary> True for a place a pair told that this body here is too far from to show it. </summary>
    private static bool ToldTooFar(HandState hand, Vector3 point, Vector3 normal, bool going)
        => NowhereNear(hand, point, going ? ToldLost : ToldNear) || (hand.Foot && ThingShort(hand, point, normal) > (going ? ToldSoleLost : ToldSoleShort));

    /// <summary> The ray that meets the game's own surfaces, set by the host; none in checks without a world. </summary>
    public WorldProbe.Ray? SurfaceRay { get; set; }

    /// <summary> A pair's place laid on the surface that is there on this screen: their body stands here a few centimetres off where it does on theirs, and the palm would be in the
    /// wall by that. As they told it where nothing like it is near. </summary>
    private WorldPlace OntoSurface(WorldPlace told)
        => SurfaceRay is { } ray && WorldProbe.FindNear(ray, told.Point, told.Normal, out var there) == null
            ? told with { Point = there.Point, Normal = there.Normal, Along = WorldPlace.Laid(there.Normal, told.Along, Vector3.UnitY) } : told;

    /// <summary> How much higher than its own ground a body may be drawn, in metres: what heels lift it by. </summary>
    public const float LiftMost = 0.15f;

    /// <summary> How far a foot's sole stays off a thing, in metres: the shoe under it, on a body its heels lift. Only of one that stands, as the game lifts one that sits too. </summary>
    private static float SoleOff(HandState foot) => StandsFree(foot.Owner) ? foot.Owner.Lift : 0f;

    /// <summary> Where a pair's limb on a thing goes this step: each new word of theirs put in the world once, from where their body stands then, and kept
    /// until the next, so their body turning on this screen before it does not carry the limb off the thing; eased toward each new word. </summary>
    private WorldPlace ToldPlace(ActAsk ask, (Vector3 Point, Vector3 Normal, Vector3 Along) told, PoseEditor drawn, float dt)
    {
        var fresh = ask.ToldTarget == null;
        var (root, turn) = (drawn.GameRootPosition, drawn.GameRootRotation);

        var still = !fresh && Vector3.Distance(root, ask.ToldLast.Root) <= ToldStill * dt + 0.0005f && WorldPlace.Apart(turn, ask.ToldLast.Turn) <= ToldTurning * dt + 0.05f;
        (ask.ToldLast, ask.ToldStood) = ((root, turn), still ? ask.ToldStood + dt : 0f);
        var news = fresh || ask.ToldHeard != told;
        ask.ToldFor = news ? 0f : ask.ToldFor + dt;

        // A word can come before their body has walked up or turned here: once it stands, the word counts from there. Only once and only soon: a body that goes off
        // later leaves the thing, and the word that says so is on its way.
        var stands = !news && !ask.ToldSettled && ask.ToldFor >= ToldSoonest && ask.ToldStood >= ToldStands;
        if (news || stands)
            (ask.ToldTarget, ask.ToldHeard) = (OntoSurface(WorldPlace.FromOwn(root, turn, told.Point, told.Normal, told.Along)), told);
        ask.ToldSettled = !news && (ask.ToldSettled || stands || ask.ToldFor > ToldLatest);

        var target = ask.ToldTarget!;
        return fresh || ask.World is not { Told: true } shown ? target : shown.EasedTo(target, 1f - MathF.Exp(-MathF.Max(dt, 0f) / ToldEase));
    }

    /// <summary> Whether a pair's limb told to be on a thing waits for one of theirs on a body: skin always wins, so a pet or a hold of theirs goes first. </summary>
    public static bool ThingWaits(HandState hand, int serial)
        => (hand.Asked is { World: null } other && other.Serial != serial) || hand.Act is { World: null, Phase: not ActPhase.Return };

    /// <summary> True once a limb has got to its place on a thing and is shown there. </summary>
    public static bool AtThing(HandState hand)
        => hand.Act is { World: not null, Phase: ActPhase.Held, FromShare: <= 0f } && hand.Gap - (hand.Foot ? 0f : MathF.Max(hand.LieLift, 0f)) <= ThingWithin;

    /// <summary> Why the hold with this serial is over for good, or null while it may still come back: on a thing its body walked off, turned away or is in another zone; on somebody
    /// else it was pulled out of reach. </summary>
    public static string? GoneForGood(HandState hand, int serial)
        => hand.EndedSerial == serial && (WorldPlace.Final(hand.Ended) || hand.SnappedSerial == serial) ? hand.Ended
            : hand.RefusedSerial == serial && WorldPlace.Final(hand.Refused) ? hand.Refused
            : null;

    /// <summary> Why the limb does not get back to what this serial asks for: out of its reach, or where its arm or leg does not go. Null where it is there, where something else keeps it
    /// (an emote, one not here), and while a hug or a kiss has its body, as that lets go of it again. </summary>
    public static string? CannotReach(HandState hand, int serial)
        => hand.ActSerial != serial && hand.RefusedSerial == serial && !InArms(hand.Owner) && (IsTooFar(hand.Refused) || IsArmWay(hand.Refused) || hand.Refused == OnFarSide) ? hand.Refused : null;

    /// <summary> How far a surface may lie past a limb's root and still be taken, in metres: the top of a shelf a hand still lies on from below. </summary>
    private static float BehindFor(HandState limb, Vector3 normal)
        => limb.Foot ? ThingBehind : ThingBehind + (ShelfOver * limb.ReachWorld - ThingBehind) * DeformMath.SmoothStep(0.6f, 0.9f, normal.Y);

    /// <summary> How far over the shoulder a hand still lies on top of something, as a share of its reach. </summary>
    private const float ShelfOver = 0.55f;

    /// <summary> Why a limb is not put on a surface that faces away from where it comes from, asked of the body as it stands; null where it does not. The top of something high is no far
    /// side but out of reach, once the body is up on its toes as far as it may. </summary>
    private static string? FacesAway(HandState limb, Vector3 point, Vector3 normal)
    {
        var top = !limb.Foot && normal.Y > 0.6f;
        var root = RootStands(limb) + (top ? Vector3.UnitY * MathF.Max(limb.Owner.ReachStands.Room.Up, 0f) : Vector3.Zero);
        return Vector3.Dot(normal, root - point) >= -BehindFor(limb, normal) ? null : top ? OutOfReach : OnFarSide;
    }

    /// <summary> A place on a thing taken from where a body stood at the last step, for a hold that is to go on without the mouse; null before the body's first step. </summary>
    public static WorldPlace? PlacedNow(Member member, WorldPlace place, uint zone)
        => member.LastSize > 0f ? place.PlacedAt(member.LastGameRoot, member.LastGameTurn, zone) : null;

    /// <summary> Why this limb does not get to a spot on a thing as a hold there would, in the words acts end with; null where it does.
    /// For the mouse, after the step: it needs no editor. <paramref name="wall"/>: what stands behind the spot. </summary>
    public static string? ThingWhyNot(HandState limb, Vector3 point, Vector3 normal, float margin, bool body = true, bool alone = false, (Vector3 Point, Vector3 Normal, WallBehind Wall)? beside = null,
        WallBehind wall = default)
    {
        if (!(limb.Standard || limb.Foot) || !limb.Setup.Enabled || !limb.Found || (limb.Foot && !limb.HasPalm))
            return "no hand for it";
        if (EmoteHas(limb))
            return "busy with an emote";
        if (ArmWay(limb, point, keep: margin > 1f, both: false, thing: true) is { } way)
            return way;
        if (FacesAway(limb, point, normal) is { } away)
            return away;
        return ThingReaches(limb, point, normal, margin, body, alone, beside, strict: true, wall) ? null : TooFar(limb, point, normal, margin, beside);
    }

    /// <summary> The words for a spot past a limb's reach; for a foot whether only the other leg keeps it from there. </summary>
    internal static string TooFar(HandState limb) => limb.Foot ? FootTooFar : OutOfReach;

    /// <inheritdoc cref="TooFar(HandState)"/>
    private static string TooFar(HandState limb, Vector3 point, Vector3 normal, float margin, (Vector3 Point, Vector3 Normal, WallBehind Wall)? beside = null)
        => limb.Foot && !ThingGets(limb, point, normal, margin, beside) && ThingGets(limb, point, normal, margin, beside, alone: true) ? LegInWay : TooFar(limb);

    /// <summary> True when a hug, a kiss or joined hips have the body: it does not go after a hand or a foot then. </summary>
    internal static bool BodyTaken(Member member) => InArms(member) || HipsJoined(member) > 0f;

    /// <summary> Where a limb goes out from, asked of the body as it stands with nothing done for its hands: the shoulder, or the hip of a leg. </summary>
    internal static Vector3 RootStands(HandState limb) => limb.Foot || !(limb.Owner.ReachStands.Spine.Count > 0) ? limb.ShoulderPlain : limb.ShoulderStands;

    /// <summary> True for a body that stands on its own legs and may go after its limbs. </summary>
    internal static bool StandsFree(Member member) => member.StanceRead && member.StanceMay > 0f;

    /// <summary> True when a limb gets to a point on a thing: a hand leaning over, its hips, knees and toes helping; a foot with the hips going after it (see ThingShort).
    /// A hand being put there may not take the body away from what the other hand is on, or is put on with it (<paramref name="beside"/>); not asked with <paramref name="alone"/>,
    /// nor of one that stays. </summary>
    internal static bool ThingReaches(HandState limb, Vector3 point, Vector3 normal, float margin, bool body = true, bool alone = false, (Vector3 Point, Vector3 Normal, WallBehind Wall)? beside = null,
        bool strict = false, WallBehind wall = default)
    {
        if (limb.Foot)
            return ThingGets(limb, point, normal, margin, beside) && (alone || margin > 1f || HandsKeep(limb, point, normal, strict));

        // A body that may go after its hands is asked as it stands, whatever it does already; else the arm and the back.
        var owner = limb.Owner;
        margin *= margin <= 1f ? ThingLies : 1f;
        if (!(body && owner.ReachStands.Room.Any ? BodyReaches(limb, point, normal, margin, wall) : Reaches(limb, point, margin, both: false, lean: true, thing: true, deepest: limb.Foot ? 0f : LeanAlone(limb, point, normal, wall))))
            return false;

        // With the back held by a hug or a kiss, or not leaning at all, each hand goes by its own arm.
        if (alone || margin > ThingTakeBack || !MayLean(owner, thing: true) || MathF.Max(owner.HugWeight, owner.KissWeight) >= 0.5f)
            return true;
        if (beside is { } with)
            return OtherArm(limb) is not { } second || BothReach(limb, (point, normal, wall), margin, second, with, ThingLies);

        // One that lies there now keeps lying there, one put there in this very step too; one that hangs before its place already, as its body moved a little, has the room it had.
        return OtherArm(limb) is not { Act: { Phase: not ActPhase.Return, World: { } on } act } other
               || BothReach(limb, (point, normal, wall), margin, other, (on.Point, on.Normal, on.Wall), act.FromShare <= 0f && other.Gap > ThingWithin ? ThingTakeBack : 1f);
    }

    /// <summary> True when every hand its body has on a thing still gets to its place with a foot put on a point: a foot does not take the body away from under a hand.
    /// The mouse asks a little stricter, so a breath between its asking and the step does not turn the answer. </summary>
    private static bool HandsKeep(HandState foot, Vector3 point, Vector3 normal, bool strict)
    {
        var owner = foot.Owner;
        Span<StanceLeg> legs = stackalloc StanceLeg[2];
        if (!(owner.ReachStands.Spine.Count > 0) || !LegsWith(foot, point, normal, legs, out var which, out var space, out var up))
            return true;

        Span<ReachHand> hands = stackalloc ReachHand[2];
        var (count, facing) = (0, normal.Y > 0.7f);

        // The body as it stands for its hands, its hips where both feet would have them.
        var (aside, sink) = HipsFor(owner, legs, up, Vector3.Zero, 0f, space.WorldPerModel);
        var gone = space.ToWorld(aside - up * sink) - space.ToWorld(Vector3.Zero) - owner.ReachBase;
        foreach (var right in (ReadOnlySpan<bool>)[true, false])
        {
            if (OutOnThing(owner, right, out _) is { Act: { Phase: not ActPhase.Return } act } hand)
                hands[count++] = HandFor(hand, act.Point, act.Normal, ThingTakeBack * (strict ? 0.94f : 1f), act.World?.Wall ?? default) with { Shoulder = hand.ShoulderStands + gone };
        }

        if (count == 0)
            return true;

        var stands = owner.ReachStands;
        Span<ReachFoot> stays = stackalloc ReachFoot[2];
        for (var i = 0; i < 2; i++)
        {
            if (legs[i].Placed)
                stays[i] = new ReachFoot(space.ToWorld(legs[i].Hip) + owner.ReachBase + gone, space.ToWorld(legs[i].Ankle), legs[i].Length * space.WorldPerModel, i == which ? facing : (i == 0 ? stands.One : stands.Two).Flat);
        }

        var body = stands with
        {
            Pose = BendPose.Neutral, Spine = stands.Spine.Moved(gone), Hips = stands.Hips + gone, One = stays[0], Two = stays[1], Head = stands.Head == Vector3.Zero ? Vector3.Zero : stands.Head + gone,
            Room = RoomFor(legs, aside.Length(), sink, 0f, owner.StanceMay, space.WorldPerModel),
        };
        var aim = ReachSolve.Solve(body, hands[..count]);
        Span<float> misses = stackalloc float[2];
        var worst = 0f;
        for (var i = 0; i < count; i++)
            worst = MathF.Max(worst, misses[i] = ReachSolve.Short(body, hands[i], aim));
        if (!(worst > 0f))
            return true;

        // A hand at the edge of its reach may miss a little already, with the feet where they are: no more than that is no fault of this foot.
        var now = stands with { Pose = BendPose.Neutral };
        for (var i = 0; i < count; i++)
            hands[i] = hands[i] with { Shoulder = hands[i].Shoulder - gone };
        aim = ReachSolve.Solve(now, hands[..count]);
        for (var i = 0; i < count; i++)
        {
            if (misses[i] > 0f && misses[i] > ReachSolve.Short(now, hands[i], aim) + MissesMore)
                return false;
        }

        return true;
    }

    /// <summary> How much further than it does already a hand may miss its place for a foot put down, in metres. </summary>
    private const float MissesMore = 0.005f;

    /// <summary> A hand is put on a thing only within this share of its reach: with the arm all but straight the palm would hang a little before the surface, which on a flat thing shows. </summary>
    private const float ThingLies = 0.96f;

    /// <summary> Why this limb may not be put on a thing just now, or may not stay there (<paramref name="going"/>), in a few words; null when it may.
    /// Out of reach is said but is not final: the place waits for the limb to get there again. </summary>
    private string? WorldWhyNot(HandState hand, WorldPlace place, ActKind kind, bool enabled, bool going)
    {
        if (!enabled || !AllowActs || partOff[(int)EnginePart.Things])
            return "switched off";

        var owner = hand.Owner;
        if (!(hand.Standard || hand.Foot) || !hand.Setup.Enabled || !hand.Found || !owner.Ready || (hand.Foot && !hand.HasPalm))
            return "no hand for it";
        if (kind != ActKind.Hold || !place.IsFinite || owner.Played == place.Told || (place.Told && owner.Kin != Kin.Pair))
            return "not allowed there";

        // A pair's limb goes by what their own screen says: walking off, turning, the zone and reach are for it to judge, and it lets go there.
        if (place.Told)
            return going ? null : EmoteHas(hand) ? "busy with an emote" : ToldTooFar(hand, place.Point, place.Normal, going: false) ? TooFar(hand) : null;

        var editor = owner.Editor!;
        if (place.Left(Zone, editor.GameRootPosition, editor.GameRootRotation) is { } left)
            return left;
        if (going)
            return null;
        if (EmoteHas(hand))
            return "busy with an emote";

        // Two limbs on two things are not two hands at one place: each keeps the limits of one.
        if (ArmWay(hand, place.Point, keep: false, both: false, thing: true) is { } way)
            return way;
        if (FacesAway(hand, place.Point, place.Normal) is { } away)
            return away;

        // A palm is not put where its own body is: on the floor under its own thigh, say.
        if (!hand.Foot && TouchOf(owner) is { } skin && skin.Distance(place.Point + place.Normal * (HandShape.HalfThickness * hand.PalmLength), out _, TouchSkin.SkipArms) < 0f)
            return "under its own body";

        // A place the limb was on before is taken back with a little more room than a new one, and less than a held one keeps. A foot's with a hair more than the mouse asked
        // with, as a breath can turn what is only just in reach.
        var room = place.Placed ? ThingTakeBack : hand.Foot ? FootHair : 1f;
        return ThingReaches(hand, place.Point, place.Normal, room, wall: place.Wall) ? null : TooFar(hand, place.Point, place.Normal, room);
    }

    /// <summary> A place on a thing as a limb takes it: where its body stands, as another of its limbs on a thing has it or else now; and the way along, laid into the surface. </summary>
    private WorldPlace PlaceFor(HandState hand, WorldPlace place)
    {
        var editor = hand.Owner.Editor!;
        if (!place.Placed)
            place = OtherOnThing(hand) is { } first ? place.StoodAs(first) : place.PlacedAt(editor.GameRootPosition, editor.GameRootRotation, Zone);

        // A foot keeps its toes pointing as they are; a hand's fingers go on from the shoulder. The body's front where either says nothing.
        var wanted = place.Along != Vector3.Zero ? place.Along
            : !hand.Foot ? place.Point - hand.ShoulderPlain
            : hand.ShownStep == stepCount - 1 ? hand.ShownFingersWorld : Vector3.Zero;
        return place with { Along = WorldPlace.Laid(place.Normal, wanted, editor.DirectionToWorld(Vector3.UnitZ)) };
    }

    /// <summary> A place on a thing that another limb of the same body holds and that still stays, if any: limbs on things go by where the body stood when the first was put down. </summary>
    private WorldPlace? OtherOnThing(HandState hand)
    {
        var editor = hand.Owner.Editor!;
        foreach (var limb in hand.Owner.Limbs)
        {
            if (!ReferenceEquals(limb, hand) && limb.Act is { World: { Placed: true } other, Phase: not ActPhase.Return }
                && other.Left(Zone, editor.GameRootPosition, editor.GameRootRotation) == null)
                return other;
        }

        return null;
    }

    /// <summary> How far a hold on a thing slides to where the mouse has it next, in metres, and how much that may be turned from where it is, as a cosine: past either it lets go and goes
    /// there as to a place just picked. And for how long after that its way out may still get longer, in seconds. </summary>
    private const float ThingSlides = 0.25f, ThingSlidesFacing = 0.5f, ThingWaitsFor = 0.1f;

    /// <summary> Where on a thing the limb is shown this step: after the mouse as a hold on skin goes, softly, so a drag from the top of a table to its side goes round the edge and
    /// not through the air in a frame. </summary>
    private void ShowOnThing(HandState hand, ActRun act, WorldPlace place, float dt)
    {
        // A pair's place slides by itself, from one word of theirs to the next.
        if (!place.Told && act.ShownSet && Vector3.Distance(act.ShownAt, place.Point) <= ThingSlides && Vector3.Dot(act.ShownOut, place.Normal) >= ThingSlidesFacing)
        {
            DeformMath.Spring(ref act.ShownAt, ref act.ShownVelocity, place.Point, HoldFollow, 1f, dt);
            act.ShownOut = UnitOr(Vector3.Lerp(act.ShownOut, place.Normal, 1f - MathF.Exp(-HoldFollow * MathF.Max(dt, 0f))), place.Normal);
            if (float.IsFinite(act.ShownAt.X + act.ShownAt.Y + act.ShownAt.Z + act.ShownVelocity.X + act.ShownVelocity.Y + act.ShownVelocity.Z))
                return;
        }
        else if (!place.Told && act.ShownSet && hand.ShownStep == stepCount - 1)
        {
            // Too far or round a corner: out anew from where the limb is.
            (act.FromModel, act.FromPalm, act.FromFingers) = (hand.ShownGripModel, hand.ShownPalmModel, hand.ShownFingersModel);
            act.FromJointSet = hand.WristStep == stepCount - 1;
            (act.FromShare, act.OutTime, act.Time) = (1f, 0f, 1e-4f);
            act.ThingWas = hand.Thing;
            // How far it had slid was along the one before.
            act.YieldWorld = Vector3.Zero;
        }

        (act.ShownAt, act.ShownOut, act.ShownVelocity, act.ShownSet) = (place.Point, place.Normal, Vector3.Zero, true);
    }

    /// <summary> How far over a thing a limb goes on its way onto it, as a share of its reach; how far behind the surface it starts, as shares of that, for it to go round the edge a little and
    /// all the way; and how far under the shoulder the thing is, as shares of the reach, for there to be room for that before the body. </summary>
    private const float OverBy = 0.2f, OverFrom = 0.15f, OverTo = 0.6f, OverRoomFrom = 0.1f, OverRoomTo = 0.3f;

    /// <summary> The way from where a limb hangs to its place on a thing it hangs behind, as below a table's top: up before the edge, over it and down, not through it. How much of that by how
    /// far behind the surface it starts; the rest is the straight way. </summary>
    private static Vector3 OverEdge(HandState hand, Vector3 straight, Vector3 from, Vector3 to, Vector3 normal, float share)
    {
        var over = OverBy * hand.ReachWorld;
        var behind = -Vector3.Dot(from - to, normal);
        var much = DeformMath.SmoothStep(OverFrom * over, OverTo * over, behind)
                   * (hand.Foot ? 1f : DeformMath.SmoothStep(OverRoomFrom * hand.ReachWorld, OverRoomTo * hand.ReachWorld, Vector3.Dot(hand.ShoulderWorld - to, normal)));
        if (!(much > 0f))
            return straight;

        var (one, two) = (from + normal * (behind + over), to + normal * over);
        var (s, r) = (Math.Clamp(share, 0f, 1f), 1f - Math.Clamp(share, 0f, 1f));
        return Vector3.Lerp(straight, r * r * r * from + 3f * r * r * s * one + 3f * r * s * s * two + s * s * s * to, much);
    }

    /// <summary> With this share of its way still to go a hand's arm begins to keep out of the thing; and how far over something flat the shoulder has to be for that, as a share of the
    /// reach: up to a high shelf an arm goes from below. </summary>
    private const float ArmOffFrom = 0.65f, ArmOffOver = 0.12f;

    /// <summary> The surface a hand is on as its arm keeps out of it: all of a wall, something flat as far as it goes on toward the body. </summary>
    private static ThingRoom ArmOff(HandState hand, WorldPlace place, Vector3 point, Vector3 normal, PoseEditor editor)
    {
        var over = Vector3.Dot(hand.ShoulderWorld - point, normal);
        var wall = MathF.Abs(normal.Y) < 0.5f;
        if (hand.Act!.FromShare > ArmOffFrom || !(over > (wall ? 0.02f : ArmOffOver * hand.ReachWorld)) || !(wall || place.Edge > 0f))
            return default;

        var toward = hand.ShoulderWorld - point - normal * over;
        return new ThingRoom(editor.ToModel(point), editor.DirectionToModel(normal), wall || toward.LengthSquared() < 1e-6f ? Vector3.Zero : editor.DirectionToModel(Vector3.Normalize(toward)),
            wall ? float.MaxValue : place.Edge / MathF.Max(editor.WorldPerModel, 1e-4f));
    }

    /// <summary> A hand or foot held on a thing: the palm flat on it with the fingers straight along it, or the sole on it with the toes along it.
    /// Ends in the same arm, leg and fingers as a hold on skin; its way back is UpdateAct's own. </summary>
    private void UpdateWorldAct(HandState hand, float dt)
    {
        var act = hand.Act!;
        var place = act.World!;
        hand.Holding = hand.Hugging = false;
        if (!hand.Found || !hand.Owner.Ready)
        {
            hand.Act = null;
            hand.Weight = hand.WeightVelocity = 0f;
            return;
        }

        var editor = hand.Owner.Editor!;
        ShowOnThing(hand, act, place, dt);
        if (hand.Foot || (act.FromShare <= 0f && act.Time > act.OutTime + YieldAfter))
            YieldOnThing(hand, act, editor, dt);
        var (point, normal) = (act.ShownAt + act.YieldWorld, act.ShownOut);
        var palmOut = hand.Foot ? SoleOff(hand) : HandShape.HalfThickness * hand.PalmLength;
        var desired = point + normal * palmOut;
        var from = editor.ToWorld(act.FromModel);
        act.Time += dt;
        if (act.OutTime <= 0f)
            act.OutTime = MathF.Max(0.15f, Vector3.Distance(from, desired) / (ActPace * 0.6f * (hand.Foot ? FootPace : 1f)));

        // Where the body has to bow for it first the hand takes most of that time too, or it would hang before the surface on a stretched arm till the shoulder is there.
        if (!hand.Foot && act.Time < ThingWaitsFor && hand.Owner.ReachGoes && Vector3.Distance(hand.ShoulderStands, desired) > hand.ReachWorld)
            act.OutTime = MathF.Max(act.OutTime, 0.8f * hand.Owner.ReachTime);

        act.FromShare = 1f - DeformMath.SmoothStep(0f, act.OutTime, act.Time);
        (act.Point, act.Normal, act.SkinSpeed) = (point, normal, 0f);
        act.Furthest = act.Nearest = act.Middle = point;
        (hand.Weight, hand.WeightVelocity) = (1f, 0f);
        act.Curl = DeformMath.Ease(act.Curl, 0f, ref act.CurlVelocity, dt, 0.1f);

        // Palm or sole onto the thing, fingers or toes along it; on the way there they turn over from how the limb was shown.
        // A foot's toes go as its leg carries them, turned out as far as the sole is out to its side, so the knee turns out with them.
        var toes = hand.Foot ? ThingToes(hand, editor, point, normal) : Vector3.Zero;
        var (palm, fingers) = (editor.DirectionToModel(-normal), editor.DirectionToModel(toes != Vector3.Zero ? toes : place.Along));
        var (fold, side) = (hand.ReachWorld * FoldShare, RoundSide(hand, editor));
        var lie = default(SkinLie);
        if (!hand.Foot && hand.HasPalm)
        {
            lie.On = lie.Spring = lie.Lift = lie.OnThing = true;
            lie.TurnOver = act.FromShare > 0f;
            lie.Normal = editor.DirectionToModel(normal);
            lie.Wanted = fingers;
            lie.Surface = new GripSurface { Point = editor.ToModel(point), Normal = lie.Normal };
            lie.Out = palmOut / MathF.Max(editor.WorldPerModel, 1e-4f);
            lie.LiftShare = 1f - act.FromShare;
            lie.FromShare = act.FromJointSet ? 0f : act.FromShare;
            (lie.Approach, lie.FromPalm, lie.FromFingers, lie.Toward) = (act.FromShare, act.FromPalm, act.FromFingers, act.GoalFingers);
        }

        var goal = desired;
        if (act.FromShare > 0f)
        {
            goal = OverEdge(hand, Round(hand.ShoulderWorld, from, desired, 1f - act.FromShare, fold, side), from, desired, normal, 1f - act.FromShare);
            palm = MixDirection(palm, act.FromPalm, act.FromShare);
            fingers = MixDirection(fingers, act.FromFingers, act.FromShare);
        }

        act.GoalModel = editor.ToModel(goal);
        (act.GoalPalm, act.GoalFingers) = (palm, fingers);
        // A foot's own leg solver keeps the sole within the leg's reach as its shape has it; the hips have already gone after it.
        var grip = Round(hand.ShoulderWorld, hand.GripWorld, hand.Foot ? goal : InReach(hand, goal), hand.Weight, fold, side);
        hand.Pull = Vector3.Distance(hand.GripWorld, grip);
        (hand.WayPush, hand.WayPushStep, hand.ToeCurl) = (Vector3.Zero, stepCount, 0f);

        float shortfall;
        if (hand.Foot)
        {
            // Down on its hands a body has its shins far over its soles: the ankles give as much more as the hands are out there, as those of a foot put nowhere do.
            OutOnThing(hand.Owner, true, out var one);
            OutOnThing(hand.Owner, false, out var two);
            hand.Leg.DorsiMore = LegSolve.DorsiLow * Math.Clamp(MathF.Max(one, two), 0f, 1f);

            // The toes go the way they are asked, never round the other way: a foot put down keeps facing as it did.
            shortfall = WriteLeg(hand, editor.ToModel(grip), palm, fingers, true, hand.Weight, stepCount, dt, toesAsAsked: true);
            if (hand.ArmStep == stepCount)
                (act.GoalPalm, act.GoalFingers) = (hand.LiePalm, hand.LieFingers);
        }
        else
        {
            // On its own body's room: the elbow keeps to its own side and the arm out of its own chest; and out of the thing.
            shortfall = WriteArm(hand, editor.ToModel(grip), hand.HasPalm ? palm : Vector3.Zero, hand.HasPalm ? fingers : Vector3.Zero, hand.HasPalm, hand.Weight, stepCount, dt,
                softReach: true, lie: lie, room: RoomFor(hand, null, null, thing: ArmOff(hand, place, point, normal, editor)));
            if (lie.On)
            {
                (act.EndJoint, act.EndJointSet, act.EndForearm, act.EndHinge) = (hand.WristJoint, true, hand.LieForearm, hand.HingeTurned);
                (act.GoalPalm, act.GoalFingers) = (hand.LiePalm, hand.LieFingers);
                act.GoalModel += lie.Normal * (hand.LieLift / MathF.Max(editor.WorldPerModel, 1e-4f));
                FingersOn(hand, lie.Surface, 0f, HandShape.BodyGrip, hand.Weight, dt);
            }
        }

        hand.Holding = true;
        hand.MeetWorld = point;
        hand.Shortfall = shortfall * editor.WorldPerModel;
        hand.Gap = Vector3.Distance(hand.ShownGripWorld, desired);
        (act.FingerTipSet, act.FingerDepth, act.Fingering, act.FingerInSaid) = (false, 0f, false, false);
        FollowLie(hand, act, desired, dt);
    }
}
