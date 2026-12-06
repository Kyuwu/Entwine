using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

// Grabbing, slapping and patting: a hand doing something to a place on another body because its player said so,
// and the body giving under it. Whoever hosts the engine asks (HandState.Asked); everything here decides whether
// that may be, moves the arm, and lets the soft parts of the other body swing.
internal sealed partial class LinkEngine
{
    /// <summary> Grabbing and slapping take part. Off, no act begins, and those going on end. </summary>
    public bool AllowActs { get; set; }

    /// <summary> What landed in the last step: a slap or a tap getting to the skin. For a mark on screen and for telling pairs. </summary>
    public readonly List<ActLanded> Landed = new();

    /// <summary> The acts that began in the last step, each with the hand that does it. For telling pairs what the user's own hands do, as it starts. </summary>
    public readonly List<(HandState Hand, ActRun Act)> Began = new();

    /// <summary> How long a hold goes on without a word from whoever asked for it, in seconds. A pair whose plugin went quiet lets go by itself. </summary>
    public const float HoldQuietMost = 3f;

    /// <summary> How long a tap or slap that cannot be had just now is kept, in seconds. Past that it is dropped: nobody is slapped for a click from a while ago. </summary>
    public const float AskKeptFor = 0.25f;

    /// <summary> How many taps and slaps one character lands in a second at the most. </summary>
    public const int SlapsASecond = 5;

    /// <summary> How far a hold keeps on past the arm's reach, as a share of it, and for how long it may stay out there, in seconds. </summary>
    private const float ActStay = 1.2f, ActOutMost = 0.3f;

    /// <summary> How far from the middle of a place a hand may land, in metres. </summary>
    public const float OnMost = 0.08f;

    /// <summary> How far short of the skin a swing may end and still count as landed, in metres. </summary>
    private const float LandWithin = 0.06f;

    /// <summary> How fast an arm goes out to where an act starts, in metres a second, at the most. </summary>
    private const float ActPace = 4f;

    /// <summary> How long a slap's mark on what its body feels takes to fade, in seconds. </summary>
    private const float SlapFelt = 0.33f;

    /// <summary> True while an act has this hand: from the moment it is taken until the hand is back where the animation has it. </summary>
    public static bool ActHas(HandState hand) => hand.Act != null;

    /// <summary>
    /// This hand is away from whatever would hold it, for a moment: its character plays an emote, or its player has
    /// it grab or slap. Whatever held it lets go, nothing new takes it, and what it held it takes again right after.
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
    /// at all, and what is for adults stays among adults.
    /// </summary>
    /// <param name="going"> The act is going on already: reach is looked after by itself then, with a margin. </param>
    public string? WhyNot(HandState hand, Member target, SpotState spot, ActKind kind, IReadOnlyList<Member> members, bool enabled, bool going = false)
    {
        if (!enabled || !AllowActs)
            return "switched off";

        var owner = hand.Owner;
        if (!hand.Standard || !hand.Setup.Enabled || !hand.Found || !owner.Ready)
            return "no hand for it";
        if (ReferenceEquals(target, owner) || !Contains(members, target) || !target.Spots.Contains(spot))
            return "no such place";
        if (!target.Ready || !spot.Found)
            return going ? null : "not here";
        if (!(kind == ActKind.Hold ? spot.Setup.Grab : spot.Setup.Slap))
            return "not allowed there";
        if (!MayLink(owner, target))
            return "not somebody to link with";
        if (spot.Adult && (!AllowAdult || !owner.Setup.Adult || owner.NoAdult || target.NoAdult))
            return "adults only";
        if (going)
            return null;
        if (EmoteHas(hand))
            return "busy with an emote";
        if (!Reaches(hand, spot.WorldPos, 1f))
            return "out of reach";
        if (FarSide(spot, hand, -0.15f))
            return "on the far side";
        if (kind != ActKind.Hold && owner.SlapTimes.Count >= SlapsASecond)
            return "too many at once";
        return null;
    }

    /// <summary>
    /// Settles, before any hand is handed out, which hands their players have for an act this frame: asks are taken
    /// or dropped, acts that may no longer be are sent back. An act takes its hand at once, from whatever has it.
    /// </summary>
    private void SettleActs(IReadOnlyList<Member> members, bool enabled, float dt)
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
            member.SlapPulse *= MathF.Exp(-dt / SlapFelt);
            if (member.SlapPulse < 0.01f)
                member.SlapPulse = 0f;

            for (var i = member.SlapTimes.Count - 1; i >= 0; i--)
            {
                member.SlapTimes[i] += dt;
                if (member.SlapTimes[i] >= 1f)
                    member.SlapTimes.RemoveAt(i);
            }
        }

        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
            {
                var ask = hand.Asked;
                if (ask != null)
                    ask.Quiet += dt;

                if (hand.Act is { } act)
                {
                    if (act.Phase != ActPhase.Return)
                    {
                        var why = EmoteHas(hand) ? "an emote began" : WhyNot(hand, act.Target, act.Spot, act.Kind, members, enabled, going: true);
                        if (why == null && act.Kind == ActKind.Hold)
                        {
                            if (ask == null || ask.Serial != act.Serial)
                                why = "let go";
                            else if (ask.Quiet > HoldQuietMost)
                                why = "no word for a while";
                            else
                                (act.On, act.Pull) = (Within(ask.On), ask.Pull);

                            // Carried off out of reach: it keeps on a moment, then lets go.
                            var far = act.Target.Ready && act.Spot.Found && hand.Found && !Reaches(hand, act.Spot.WorldPos, ActStay);
                            act.OutFor = far ? act.OutFor + dt : 0f;
                            if (why == null && act.OutFor > ActOutMost)
                                why = "out of reach";
                        }

                        if (why != null)
                            EndAct(hand, act, why);
                    }

                    // A new tap or slap while the last one is on its way back goes on from where the hand is.
                    if (act.Phase == ActPhase.Return && ask != null && ask.Serial != act.Serial
                        && WhyNot(hand, ask.Target, ask.Spot, ask.Kind, members, enabled) == null)
                        BeginAct(hand, ask);
                }
                else if (ask != null && ask.Serial != hand.ActSerial && WhyNot(hand, ask.Target, ask.Spot, ask.Kind, members, enabled) == null)
                {
                    BeginAct(hand, ask);
                }

                // What could not be had is not kept for later, and a hold nobody speaks for any more is forgotten.
                ask = hand.Asked;
                if (ask != null && (hand.Act == null || hand.Act.Serial != ask.Serial) && ask.Quiet > (ask.Kind == ActKind.Hold ? HoldQuietMost : AskKeptFor))
                    hand.Asked = null;
            }
        }

        // How far each upper body leans over for what its hands are at: toward a place the straight arm falls short of.
        foreach (var member in members)
        {
            member.LeanWanted = Vector3.Zero;
            if (member.Editor is not { } editor || !member.HasLeanPivot)
                continue;

            foreach (var hand in member.Hands)
            {
                if (hand.Act is not { } act || act.Phase == ActPhase.Return || !hand.Found)
                    continue;

                var point = act.Target.Ready && act.Spot.Found ? act.Spot.WorldPos : act.Point;
                LeanFor(member.LeanPivot, hand.ShoulderPlain, hand.ReachWorld * LeanReach, point, out var lean);
                member.LeanWanted += editor.DirectionToModel(lean);
            }

            member.LeanWanted = Capped(member.LeanWanted, LeanMost * DeformMath.RadiansPerDegree);
        }
    }

    /// <summary> How far an upper body leans over to bring a hand to a place, in degrees, at the most. </summary>
    public const float LeanMost = 30f;

    /// <summary> The share of the arm's reach a lean brings the place within: near enough that the arm does not have to lock straight. </summary>
    private const float LeanReach = 0.93f;

    /// <summary>
    /// How the upper body has to lean, about the lower spine, for a shoulder to come within <paramref name="reach"/>
    /// of a point: an axis as long as the angle in radians, in the world, never more than <see cref="LeanMost"/>.
    /// False when the point stays out of reach even so. A low place, such as a hip beside one, is reached by leaning
    /// over as anybody would, instead of not at all.
    /// </summary>
    public static bool LeanFor(Vector3 pivot, Vector3 shoulder, float reach, Vector3 point, out Vector3 lean)
    {
        lean = Vector3.Zero;
        var most = LeanMost * DeformMath.RadiansPerDegree;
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

    /// <summary> True when this hand gets to a point, leaning its body over if it has to; <paramref name="margin"/> above 1 allows for a place it already has. </summary>
    public static bool Reaches(HandState hand, Vector3 point, float margin)
    {
        // From the shoulder as it is before anything leans this frame, so a lean already there is not counted twice.
        var reach = hand.ReachWorld * margin;
        return Vector3.Distance(hand.ShoulderPlain, point) <= reach
               || (hand.Owner.HasLeanPivot && LeanFor(hand.Owner.LeanPivot, hand.ShoulderPlain, reach, point, out _));
    }

    private static Vector2 Within(Vector2 on)
    {
        if (!float.IsFinite(on.X + on.Y))
            return Vector2.Zero;

        var length = on.Length();
        return length > OnMost ? on * (OnMost / length) : on;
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
        var shown = hand.ShownStep == stepCount - 1;
        var most = ask.Kind == ActKind.Hold ? 1f : Math.Clamp(ask.Target.Setup.SlapMost, 0f, 1f);
        var strength = float.IsFinite(ask.Strength) ? Math.Clamp(ask.Strength, 0f, most) : 0f;
        var act = new ActRun
        {
            Serial = ask.Serial,
            Kind = ask.Kind,
            Target = ask.Target,
            Spot = ask.Spot,
            On = Within(ask.On),
            Way = float.IsFinite(ask.Way.X + ask.Way.Y) && ask.Way.LengthSquared() > 1e-6f ? Vector2.Normalize(ask.Way) : Vector2.Zero,
            Strength = ask.Kind == ActKind.Tap ? MathF.Min(strength, 0.25f) : strength,
            Pull = ask.Pull,
            Phase = ask.Kind == ActKind.Hold ? ActPhase.Held : ActPhase.Back,
            FromModel = shown ? hand.ShownGripModel : hand.GripModel,
            FromPalm = shown ? hand.ShownPalmModel : hand.PalmModel,
            FromFingers = shown ? hand.ShownFingersModel : hand.FingersModel,
        };

        act.GoalModel = act.FromModel;
        (act.GoalPalm, act.GoalFingers) = (act.FromPalm, act.FromFingers);
        (act.Point, act.Normal) = (ask.Spot.WorldPos, ask.Spot.WorldOut);

        hand.Act = act;
        hand.ActSerial = ask.Serial;
        Began.Add((hand, act));

        // A tap or slap is taken once and counted as it sets off, so two hands setting off together both count.
        if (ask.Kind != ActKind.Hold)
        {
            hand.Asked = null;
            hand.Owner.SlapTimes.Add(0f);
        }

        // Whatever had the hand has it no longer; the arm itself goes on from where it was.
        hand.Partner = hand.Wanted = null;
        hand.Spot = hand.WantedSpot = null;
        hand.SpotPinned = hand.Hugging = hand.Holding = false;
        hand.TouchTargetValid = hand.HugTargetValid = hand.FoldHeld = false;
        hand.HeldGap = -1f;
        hand.LetGoShare = hand.LetGoShareVelocity = 0f;
        (hand.Weight, hand.WeightVelocity) = (1f, 0f);

        if (ask.Kind == ActKind.Hold)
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
    /// A hand in the middle of an act. A tap or slap goes out to where its swing starts, swings down to the skin,
    /// lands when the palm gets there, slides on a little and comes back. A hold goes onto the place, closes, and
    /// follows the skin it pulls until it lets go. Either way this is the only thing that moves the arm meanwhile.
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
        if (!there && act.Phase != ActPhase.Return)
            EndAct(hand, act, "not here any more");

        // The place on the skin: its middle, moved by where on it the hand goes and by how the skin itself has given.
        if (there)
        {
            SkinFrame(spot, out var across, out var along);
            act.Normal = spot.WorldOut;
            act.Point = spot.WorldPos + across * act.On.X + along * act.On.Y + SkinShift(target, spot);
            act.Along = act.Way == Vector2.Zero ? Vector3.Zero : Vector3.Normalize(across * act.Way.X + along * act.Way.Y);
        }

        var normal = act.Normal;
        var contact = act.Point + normal * (HandShape.HalfThickness * hand.PalmLength);
        var strength = act.Strength;
        var from = editor.ToWorld(act.FromModel);
        var fold = hand.ReachWorld * FoldShare;
        var side = RoundSide(hand, editor);
        act.Time += dt;

        var desired = contact;
        var curl = 0f;
        var lands = false;
        switch (act.Phase)
        {
            case ActPhase.Back:
            {
                // Lifted off the skin and back against the way of the swing: further for a harder one.
                desired = contact + normal * (0.05f + 0.13f * strength) - act.Along * (0.04f + 0.11f * strength);
                if (act.OutTime <= 0f)
                    act.OutTime = MathF.Max(0.09f + 0.08f * strength, Vector3.Distance(from, desired) / ActPace);

                act.FromShare = 1f - DeformMath.SmoothStep(0f, act.OutTime, act.Time);
                if (act.Time >= act.OutTime)
                {
                    act.FromShare = 0f;
                    (act.Phase, act.Time) = (ActPhase.Swing, 0f);
                }

                break;
            }

            case ActPhase.Swing:
            {
                // Faster and faster down to the skin.
                var back = contact + normal * (0.05f + 0.13f * strength) - act.Along * (0.04f + 0.11f * strength);
                var share = Math.Clamp(act.Time / (0.085f - 0.035f * strength), 0f, 1f);
                desired = Vector3.Lerp(back, contact, share * share);
                if (share >= 1f)
                {
                    lands = true;
                    (act.Phase, act.Time) = (act.Kind == ActKind.Tap || act.Along == Vector3.Zero ? ActPhase.Return : ActPhase.Slide, 0f);
                }

                break;
            }

            case ActPhase.Slide:
            {
                var share = Math.Clamp(act.Time / 0.07f, 0f, 1f);
                desired = contact + act.Along * ((0.02f + 0.05f * strength) * share);
                if (share >= 1f)
                    (act.Phase, act.Time) = (ActPhase.Return, 0f);
                break;
            }

            case ActPhase.Held:
            {
                if (act.OutTime <= 0f)
                    act.OutTime = MathF.Max(0.15f, Vector3.Distance(from, desired) / (ActPace * 0.6f));

                act.FromShare = 1f - DeformMath.SmoothStep(0f, act.OutTime, act.Time);
                var on = 1f - act.FromShare;
                curl = HoldCurl * on;
                if (on > 0.7f && there)
                    HoldGive(target, spot, act, on);
                break;
            }
        }

        Vector3 goal, palm, fingers;
        if (act.Phase == ActPhase.Return && !lands)
        {
            // Back to the animation from where the act last had the hand, which goes along with its own body.
            var pull = Vector3.Distance(hand.GripWorld, editor.ToWorld(act.GoalModel));
            hand.Weight = DeformMath.Ease(hand.Weight, 0f, ref hand.WeightVelocity, dt, MathF.Max(blendTime, 0.2f) + MathF.Min(pull * 0.4f, 0.25f));
            if (hand.Weight <= 0f)
            {
                hand.Act = null;
                hand.Weight = hand.WeightVelocity = 0f;
                return;
            }

            goal = editor.ToWorld(act.GoalModel);
            (palm, fingers) = (act.GoalPalm, act.GoalFingers);
            if (act.Kind == ActKind.Hold)
                curl = HoldCurl * hand.Weight;
        }
        else
        {
            (hand.Weight, hand.WeightVelocity) = (1f, 0f);

            // Palm to the skin, fingers on the way the arm reached, as a resting hand lies.
            palm = editor.DirectionToModel(-normal);
            fingers = Vector3.Zero;
            var reach = act.Point - hand.ShoulderWorld;
            var flat = reach - normal * Vector3.Dot(reach, normal);
            if (flat.LengthSquared() > 1e-6f)
                fingers = editor.DirectionToModel(Vector3.Normalize(flat));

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

        var facing = hand.HasPalm && palm != Vector3.Zero;
        var point = Round(hand.ShoulderWorld, hand.GripWorld, InReach(hand, goal), hand.Weight, fold, side);
        hand.Pull = Vector3.Distance(hand.GripWorld, point);
        var shortfall = WriteArm(hand, editor.ToModel(point), facing ? palm : Vector3.Zero, facing ? fingers : Vector3.Zero, facing, hand.Weight, stepCount, dt, softReach: true);
        if (curl > 0f && hand.HasPalm)
            CurlFingers(hand, curl);

        hand.Holding = act.Kind == ActKind.Hold && act.Phase == ActPhase.Held;
        hand.MeetWorld = act.Point;
        hand.Shortfall = shortfall * editor.WorldPerModel;
        hand.Gap = Vector3.Distance(hand.ShownGripWorld, contact);

        if (lands)
            Land(hand, act, contact, there);
    }

    /// <summary> How far the fingers close in a hold, 0 to 1: firmer than a hand that only rests. </summary>
    private const float HoldCurl = 0.65f;

    /// <summary> The swing is at its end: if the palm got to the skin, the body takes the knock, once. </summary>
    private void Land(HandState hand, ActRun act, Vector3 contact, bool there)
    {
        if (act.Landed)
            return;

        act.Landed = true;
        var target = act.Target;
        if (!there || Vector3.Distance(hand.ShownGripWorld, contact) > LandWithin)
        {
            Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" swings at {target.Label} \"{act.Spot.Setup.Name}\" and does not get there");
            return;
        }

        // The body's owner has the last word on how hard, also when that changed since the swing began.
        var strength = MathF.Min(act.Strength, Math.Clamp(target.Setup.SlapMost, 0f, 1f));
        Knock(target, act.Spot, act, strength);
        target.SlapPulse = MathF.Max(target.SlapPulse, strength);
        target.SlapPeak = MathF.Max(target.SlapPeak, strength);
        Landed.Add(new ActLanded(hand.Owner, target, act.Spot, act.Kind, strength, act.Point));
        Note?.Invoke($"{hand.Owner.Label} \"{hand.Setup.Name}\" {(act.Kind == ActKind.Tap ? "taps" : "slaps")} {target.Label} \"{act.Spot.Setup.Name}\" ({strength * 100f:F0} % of full strength)");
    }

    // ---- the body gives ----

    /// <summary> How fast a bone has to set off to swing out to a given distance and no further, as a share of that distance times its pace. </summary>
    private const float KickShare = 1.4f;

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

    /// <summary> A slap or a tap has landed: what is soft there is pushed, turned and dented and swings back, and the head or the upper body takes the rest of the knock. </summary>
    private void Knock(Member target, SpotState spot, ActRun act, float strength)
    {
        if (target.Editor is not { } editor || strength <= 0f)
            return;

        var give = Math.Clamp(target.Setup.Give, 0f, 1.5f);
        if (give <= 0f)
            return;

        // Into the body, and along the way the hand was going.
        var push = editor.DirectionToModel(act.Along == Vector3.Zero ? -act.Normal : Vector3.Normalize(act.Along * 0.7f - act.Normal * 0.7f));
        var at = editor.ToModel(act.Point);
        var side = SoftParts.SideOf(spot.Setup);
        var template = spot.Setup.Template;

        if (SoftParts.For(template) is { } part)
        {
            GivesFor(target, part, side, giveScratch);
            Kick(editor, giveScratch, part, at, push, strength * give, template);
        }

        // A light tap moves nothing but the place itself, except on top of the head, which nods.
        var carried = template == PartTemplates.Head ? MathF.Max(strength, 0.6f) : DeformMath.SmoothStep(0.2f, 0.7f, strength) * strength;
        if (carried > 0f)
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
            give.OffVelocity += push * (part.SlapOffset * amount * pace);
            give.BulgeVelocity -= part.SlapDent * amount * pace;

            // It turns as a push off its middle turns anything: about the line at a right angle to both.
            var arm = at - now.Pos;
            var turn = arm.LengthSquared() > 1e-8f ? Vector3.Cross(Vector3.Normalize(arm), push) : Vector3.Zero;

            // Straight down on top of the head there is nothing to turn it: it nods.
            if (template == PartTemplates.Head && part == SoftParts.Head && turn.LengthSquared() < 0.09f)
                turn = Vector3.UnitX * 0.6f;

            give.TurnVelocity += turn * (part.SlapTurn * DeformMath.RadiansPerDegree * amount * pace * share);
        }
    }

    /// <summary> A hold has the place: what is soft there goes where it is pulled, as far as it gives, and is squeezed a little. Said anew every frame the hold lasts. </summary>
    private void HoldGive(Member target, SpotState spot, ActRun act, float on)
    {
        var level = 0.35f + 0.65f * Math.Clamp(act.Pull.Length() / 0.08f, 0f, 1f);
        target.GrabbedLevel = MathF.Max(target.GrabbedLevel, level * on);

        if (target.Editor is not { } editor || SoftParts.For(spot.Setup.Template) is not { } part)
            return;

        var give = Math.Clamp(target.Setup.Give, 0f, 1.5f);
        var pull = float.IsFinite(act.Pull.X + act.Pull.Y + act.Pull.Z) ? act.Pull / MathF.Max(editor.WorldPerModel, 1e-4f) : Vector3.Zero;
        var at = editor.ToModel(act.Point);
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

    /// <summary>
    /// Lets every giving bone swing on for this frame and writes where it is, on top of the pose as it stands. Done
    /// before plugs, places and hands are worked out, so all of them go by the body as it has given: a hand resting
    /// on a place stays on it, and nothing with an arm below it moves once the arms are placed. True when anything
    /// was moved; such members have <see cref="Member.GiveMoved"/> set, to be read again.
    /// </summary>
    private bool WriteGive(IReadOnlyList<Member> members, float dt)
    {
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
                give.Off = Capped(give.Off, MathF.Max(part.MostOffset, part.SlapOffset) * softness * 1.5f);
                give.Turn = Capped(give.Turn, MathF.Max(part.MostTurn, part.SlapTurn) * DeformMath.RadiansPerDegree * softness * 1.5f);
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
