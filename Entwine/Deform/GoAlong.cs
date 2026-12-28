using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class Member
{
    /// <summary> How far its hips go along with the strokes now, in the world, in metres, and how fast that changes; where this step's strokes want them, all of them together;
    /// and how far the hips have really gone this step, as the legs let them. </summary>
    public Vector3 Along, AlongVelocity, AlongWanted, AlongGone;

    /// <summary> While its hips draw back for a pull-out (<see cref="DrawNow"/>): how far they have gone, in the world, in metres, coming after what the legs let them softly, and
    /// how fast that changes. What the legs let through can change at once from one frame of an animation to the next, and hips drawn far would jump with it. </summary>
    public Vector3 DrawWent, DrawWentVelocity;
    public bool DrawEases;

    /// <summary> And how far the head has gone back for a pull-out from its mouth, coming after what is asked as softly, and back as softly where that ends at once. </summary>
    public Vector3 LeanWent, LeanWentVelocity;
    public bool LeanEases;

    /// <summary> How much of what keeps hands and feet in place for a pull-out is on, 0 to 1, and how fast that changes: it comes after how far the hips or the head have really gone,
    /// softly. What is asked is all there within a frame or two, the hips take a few more, and hands put back by what was asked went before them. </summary>
    public float DrawHolds, DrawHoldsVelocity;

    /// <summary> While its hips are drawn: how much each leg stays where it is for it, 0 to 1, coming after what the pose says softly, how fast that changes, and whether it is known yet.
    /// A leg on the edge of carrying the body goes from staying to going with the hips within a few frames as the animation moves them a little, and its foot would snap. </summary>
    public readonly float[] DrawFeet = new float[2], DrawFeetVelocity = new float[2];
    public bool DrawFeetKnown;

    /// <summary> This step: how far its hips went for a pull-out, in the world, in metres, and where they were before that, as the animation has them. Free hands and feet of the
    /// other one that rest on them go along (<see cref="LinkEngine"/>'s AlongTheHips). </summary>
    public Vector3 DrewWorld, DrewFrom;

    /// <summary> For how long it has not been drawn while its hips were along, in seconds. </summary>
    public float AlongAway;

    /// <summary> The same a moment later, and a moment later again: what its back and shoulders go by, and its head. </summary>
    public Vector3 AlongBack, AlongHead;

    /// <summary> How much of it this body took by how it is when it was last asked, 0 to 1; and written to the log that its hips go, so it is said once until they are still. </summary>
    public float AlongStands;
    public bool AlongNoted;

    /// <summary> Of how far its hips have gone this step, what each leg stood through where it stands, in the body's own space; and the turn that takes the body's line from the
    /// hips up the back to where it was before the back leant behind the hips. What turns a leg about its hip later in the step, as thighs that open, goes by the two: a foot
    /// that stands does not slide for it as the hips go to and fro. </summary>
    public readonly Vector3[] AlongStood = new Vector3[2];
    public Quaternion AlongLeant = Quaternion.Identity;

    /// <summary> Its hands on the ground are kept there against what leans its back: how far that has come on, 0 to 1 as time goes; for how long still, in seconds; and whether
    /// this step asked for it anew. </summary>
    public float Planted, PlantedHeld;
    public bool PlantedAsked;

    /// <summary> Puts the hips back as the animation has them at once, and drops what was still to come of the hits it took. </summary>
    public void ResetAlong()
    {
        (Along, AlongVelocity, AlongWanted, AlongGone, AlongBack, AlongHead) = (Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);
        (DrawWent, DrawWentVelocity, DrawEases) = (Vector3.Zero, Vector3.Zero, false);
        (LeanWent, LeanWentVelocity, LeanEases) = (Vector3.Zero, Vector3.Zero, false);
        NotHeld();
        (AlongStands, AlongAway, AlongNoted) = (0f, 0f, false);
        (AlongStood[0], AlongStood[1], AlongLeant) = (Vector3.Zero, Vector3.Zero, Quaternion.Identity);
        (Planted, PlantedHeld, PlantedAsked) = (0f, 0f, false);
        LateKicks.Clear();
    }

    /// <summary> Nothing is kept in place for a pull-out any more. </summary>
    public void NotHeld()
    {
        (DrawHolds, DrawHoldsVelocity, DrawFeetKnown, DrewWorld, DrewFrom) = (0f, 0f, false, Vector3.Zero, Vector3.Zero);
        (DrawFeet[0], DrawFeet[1], DrawFeetVelocity[0], DrawFeetVelocity[1]) = (0f, 0f, 0f, 0f);
    }
}

/// <summary> The hips go with the strokes: of the body that takes them along the way they come, of the body that gives them a little back. Feet and knees that carry the body stay where
/// they are, so the legs give; hands on the ground it is on stay too, and what hands are placed on is theirs to keep, so the arms give; back, shoulders and head come after. </summary>
internal sealed partial class LinkEngine
{
    /// <summary> How far the hips of the body that takes it go along at the most, in metres on a body of usual size: with "Body reacts" as it comes, and however far that is set. </summary>
    public const float AlongMost = 0.035f, AlongMostEver = 0.05f;

    /// <summary> Of that, the share that goes by how much of the plug is in; the rest is by how far the two bodies press into each other. </summary>
    public const float AlongByEntry = 0.3f;

    /// <summary> Of how far the two bodies press into each other as the pose has them, the body that takes it goes this much. With what the other gives back that stays under all
    /// of it, and under it still where hips that spring go a little past: so the two skins meet on screen, and a body never backs off further than it is pushed. That holds
    /// in every pose that is held, for the press always, and for the body whose plug it is always. The one thing past it is what a hit kicks a body on by whose skin the
    /// other's does not press into: for a third of a second after that hit. </summary>
    private const float AlongTakes = 0.7f;

    /// <summary> The body whose plug it is: how much of that press pushes its own hips back, and how far at the most, as its "Body reacts" comes and however far that is set. </summary>
    public const float AlongGives = 0.2f, AlongBackMost = 0.008f, AlongBackEver = 0.012f;

    /// <summary> A stroke that lands on a body whose skin the other's only comes near, and does not press into, kicks its hips on for a moment: so that body bounces off the
    /// hit too, where nothing pushes it. By this share of the most the hips go, for a hit as hard as they come whose skins come all the way together; less by how hard it is
    /// and how near the two skins came, and nothing from where they are near no more. The body whose plug it is gets nothing of it: that one is pushed back by the press
    /// alone, where the two skins meet. </summary>
    public const float AlongBounce = 0.55f;

    /// <summary> What a hit kicks with fades over the first of these times, in seconds, and the hips are asked on by it over the second: so it comes on softly and goes softly.
    /// What is asked is at its top a thirtieth of a second after the hit is told; the hips, which follow as hips do, a good tenth of a second after that, and they are back
    /// a third of a second after the hit. Sooner than that a bone of the body's own frame would jolt. </summary>
    private const float BounceFades = 0.05f, BounceComes = 0.025f;

    /// <summary> Two skins pressed this far into each other at a stroke's deepest, in metres on a body of usual size, kick nothing at all: all of it is the push. </summary>
    private const float BounceUnder = 0.02f;

    /// <summary> Strokes that come no further apart than the first, in seconds, kick nothing, and from the second on all of it: a kick is in the hips for a third of a
    /// second, and one that came before the last was over would only have the body stand off. </summary>
    private const float BounceFast = 0.2f, BounceSlow = 0.36f;

    /// <summary> A stroke is told a moment after the plug last came further in, as it turns: up to the first of these, in seconds, it kicks all there is, and from the second
    /// on nothing. So one that came to a stop, which is told only once all has stood still for a while, lands as it does and kicks nothing. </summary>
    private const float BounceTurned = 0.12f, BounceStopped = 0.2f;

    /// <summary> Below this what is left of a kick is over, as a share of one hit: so the hips are asked nothing again, and are still. </summary>
    private const float BounceOver = 1e-4f;

    /// <summary> How much of one kick the hips are asked on by at its top, with those two times. </summary>
    private static readonly float BounceTop = BounceAt(MathF.Log(BounceFades / BounceComes) * BounceFades * BounceComes / (BounceFades - BounceComes));

    /// <summary> How much of one kick the hips are asked on by so long after it, in seconds. </summary>
    private static float BounceAt(float after)
        => BounceFades / (BounceFades - BounceComes) * (MathF.Exp(-after / BounceFades) - MathF.Exp(-after / BounceComes));

    /// <summary> One step of what the hits kick the hips on with: what is left of the kicks fades, the hips are asked on by it, and a stroke that landed in this step kicks anew
    /// by <paramref name="landed"/>, 0 to 1. The same at any frame rate. </summary>
    private static void Bounce(EnterState e, float landed, float dt)
    {
        if (dt > 0f)
        {
            var (fades, comes) = (MathF.Exp(-dt / BounceFades), MathF.Exp(-dt / BounceComes));
            e.Bounce = e.Bounce * comes + e.BounceKick * (BounceFades / (BounceFades - BounceComes)) * (fades - comes);
            e.BounceKick *= fades;
        }

        // Kicks that come before the last has faded add up, but never to more than one hit.
        if (landed > 0f)
            e.BounceKick = MathF.Min(e.BounceKick + Math.Clamp(landed, 0f, 1f) / BounceTop, 1f / BounceTop);
        if (!float.IsFinite(e.Bounce + e.BounceKick) || (e.BounceKick < BounceOver && e.Bounce < BounceOver))
            (e.Bounce, e.BounceKick) = (0f, 0f);
    }

    /// <summary> A plug's hold on the body it is in lets go over the last of its reach, from this share of it on, as the plug's own solver has it. The hips never go so far that the
    /// plug comes there by their going: of what the pose leaves of the reach before that, the two bodies take this share between them and no more, as hips that spring go a little past. </summary>
    private const float ReachHolds = 0.85f, ReachTaken = 0.8f;

    /// <summary> How the hips follow: so many turns a second, settling so soon. Below 1 they go a little past, so they spring back past where they were as the plug draws out;
    /// a slow stroke rocks them all the way, a fast one is over before they get as far. </summary>
    public const float AlongHertz = 2.4f, AlongDamping = 0.5f;

    /// <summary> Lying, a body goes along by this share of what it does standing or bent over. </summary>
    public const float AlongLying = 0.15f;

    /// <summary> How high the hips are over what carries the body, as a share of its leg, for it to count as lying still, and as up on its legs; and how far its front faces up for it to lie on its back. </summary>
    private const float StandsFrom = 0.2f, StandsFull = 0.55f, OnBackFrom = 0.5f, OnBackFull = 0.85f;

    /// <summary> A leg begins to carry the body with its knee or its foot this far below its hip, as a share of its length, and carries it all from this. </summary>
    private const float CarriesFrom = 0.15f, CarriesFull = 0.3f;

    /// <summary> A leg is all on its knee with the knee no higher over the foot than this share of what is below the knee, and not at all from this. </summary>
    private const float KneelsFrom = 0.15f, KneelsTo = 0.45f;

    /// <summary> A knee on the ground holds its hip at the thigh's length from it by this share: the rest is flesh, and what it kneels on. So two knees that are not quite alike, as
    /// two knees never are, do not turn the hips aside between them or hold them where they are. </summary>
    private const float KneeHolds = 0.75f;

    /// <summary> A leg that stands may be this much longer or shorter than its knee makes it, as a share of its length: what the ankle and the sole give, and no more than a leg
    /// is let be off its foot where it is bent to reach one. So straight legs swing from the foot with their hips, where a knee would have to fly out for a hair of length;
    /// and two of them with one foot a little before the other do not hold the hips between them. </summary>
    private const float LegGives = 0.002f;

    /// <summary> The hips answer in the upright plane their stroke goes in, and not to a side of it, for a stroke this far off straight up or down, as the sine of that, and all of
    /// it from the second on. One that goes straight up has no such plane. And a leg whose line lies this little in that plane holds nothing there, all of it from the second. </summary>
    private const float UprightFrom = 0.17f, UprightTo = 0.42f, InPlaneFrom = 0.2f, InPlaneFull = 0.5f;

    /// <summary> A leg hangs in the air with its knee, its ankle and its sole all this high over the ground its body's animation stands on, as a share of the leg, and all of it
    /// from this. Unless it is one to stand or kneel on all the same, up on a thing: down under its hip by this much of straight down and all of it from this, and standing
    /// stretched out this far of its length as well. </summary>
    private const float AirFrom = 0.25f, AirFull = 0.4f, UnderFrom = 0.7f, UnderFull = 0.85f, StretchedFrom = 0.8f, StretchedFull = 0.9f;

    /// <summary> A leg that stands is let grow no longer for the hips' sake than it is with its knee bent this little, in radians, and softly toward that; one the animation has
    /// straighter than that, no longer than it is. So the body's answer never pulls a knee straight, where the last of the way it snaps. </summary>
    private const float StraightMost = 8f * DeformMath.RadiansPerDegree;

    /// <summary> A leg that stands with its knee bent less than the first, in radians, is locked: for its hip to come a little nearer its foot the knee would have to fly out a
    /// long way at once, so the hip goes round the foot instead, forward and a little up. From the second on the knee gives as knees do. </summary>
    private const float LockedTo = 3f * DeformMath.RadiansPerDegree, LockedFrom = 8f * DeformMath.RadiansPerDegree;

    /// <summary> A hand is on the ground the body is on with its wrist within this of where the knees or feet are, as a share of the leg, and not at all from this; and it props the body
    /// with the wrist this far below its shoulder, as a share of the arm, and all of it from this. </summary>
    private const float PlantedWithin = 0.06f, PlantedNoMore = 0.12f, PropsFrom = 0.2f, PropsFull = 0.4f;

    /// <summary> Against what leans the back, hands on the ground are kept there for this long after the last hit or shiver, in seconds, so they are not let go between two
    /// strokes. That comes on over the first of these times and goes over the second, softly both: a lean or a breath may have carried a hand off by then, and it is not to
    /// jump back. A hit is in the back a tenth of a second after it lands, so by then the hands are held. </summary>
    private const float PlantedHolds = 1.2f, PlantedIn = 0.09f, PlantedOut = 0.4f;

    /// <summary> How long the back and shoulders come after the hips, and the head after them, in seconds; and how far each turns for it at the most, in degrees. </summary>
    private const float AlongBackLag = 0.08f, AlongHeadLag = 0.06f, AlongBackTurn = 4f, AlongHeadTurn = 2.5f;

    /// <summary> The head turns as if it were at least this far above the neck, in the body's own space: it nods less than a short neck alone would have it. And what it is behind the
    /// shoulders along the neck's own line it nods for by this share of what one across that line turns it. </summary>
    private const float HeadLever = 0.2f, HeadNods = 0.6f;

    /// <summary> How far the back gives in its own length at the most, for what the shoulders are behind the hips along it, in metres on a body of usual size. </summary>
    private const float AlongBackGives = 0.012f;

    /// <summary> Scratch: how each leg that stays bends; and how much each stays where it is this step, 0 to 1, with how much of that on its knee. </summary>
    private readonly KissLeg[] alongLegs = new KissLeg[2];
    private readonly (float Stays, float Kneels)[] alongFeet = new (float Stays, float Kneels)[2];

    /// <summary> Scratch: of what a leg that stands gets longer, the share that is not its knee's to give; and how much shorter it may get without its knee, in the body's own measure. </summary>
    private readonly (float Longer, float Shorter)[] alongLets = new (float Longer, float Shorter)[2];

    /// <summary> The strokes of this step, and the hips that go with them. Run where the kiss lift and the feet on things run, before anything is settled or paired, so all that follows
    /// sees the bodies where that leaves them. It goes by the pose as it stands here and by nothing it moves itself, so the two can never chase each other. </summary>
    private void GoWithStrokes(List<Member> members, bool enabled, float dt)
    {
        SenseStrokes(members, enabled, dt);
        DrawBack(members, dt);

        var moved = false;
        foreach (var member in members)
        {
            (member.AlongStood[0], member.AlongStood[1], member.AlongLeant) = (Vector3.Zero, Vector3.Zero, Quaternion.Identity);
            var wanted = member.AlongWanted;
            if (wanted == Vector3.Zero && member.DrawNow == Vector3.Zero && member.LeanNow == Vector3.Zero && !member.DrawEases && !member.LeanEases && member.Along == Vector3.Zero && member.AlongVelocity == Vector3.Zero && member.AlongBack == Vector3.Zero && member.AlongHead == Vector3.Zero)
            {
                member.AlongGone = Vector3.Zero;
                continue;
            }

            if (!member.Ready || member.NoAdult || member.Editor is not { } editor)
            {
                // Not drawn for a moment, as while the game makes the body anew: it comes back where it was. Gone for longer, it comes back as the animation has it.
                member.AlongAway += dt;
                if (member.NoAdult || member.AlongAway > PlugAwayGrace || !float.IsFinite(member.AlongAway))
                    StillAlong(member);
                else
                    member.AlongVelocity = Vector3.Zero;
                continue;
            }

            member.AlongAway = 0f;
            DeformMath.Spring(ref member.Along, ref member.AlongVelocity, wanted, 2f * MathF.PI * AlongHertz, AlongDamping, dt);
            member.Along = Capped(member.Along, AlongMostEver * MathF.Max(editor.WorldPerModel, 1e-3f));

            var finite = float.IsFinite(member.Along.X + member.Along.Y + member.Along.Z + member.AlongVelocity.X + member.AlongVelocity.Y + member.AlongVelocity.Z
                                        + member.AlongBack.X + member.AlongBack.Y + member.AlongBack.Z + member.AlongHead.X + member.AlongHead.Y + member.AlongHead.Z);
            var still = wanted == Vector3.Zero && member.DrawNow == Vector3.Zero && member.LeanNow == Vector3.Zero && !member.DrawEases && !member.LeanEases && member.Along.LengthSquared() < 1e-10f && member.AlongVelocity.LengthSquared() < 1e-8f
                        && member.AlongBack.LengthSquared() < 1e-10f && member.AlongHead.LengthSquared() < 1e-10f;
            if (!finite || still)
            {
                StillAlong(member);
                continue;
            }

            if (!WriteAlong(member, editor, dt))
            {
                member.AlongGone = Vector3.Zero;
                continue;
            }

            Read(member);
            moved = true;
            if (!member.AlongNoted && member.Along.Length() > 0.003f)
            {
                member.AlongNoted = true;
                Note?.Invoke($"{member.Label}: the hips go along with the strokes, by {member.AlongStands * 100f:F0} % for how the body is (all of it standing or bent over, hardly lying)");
            }
        }

        // What of the other one rests on hips that drew back goes along with them.
        moved |= AlongTheHips();

        // By how much that has each plug's two bodies further apart than the pose has them, along its way: what reacts to how deep a plug is goes by the depth the pose has.
        foreach (var member in members)
        {
            foreach (var socket in member.Sockets)
            {
                var e = socket.Enter;
                var apart = e.PoseSeen && e.Plug is { Friend: false } plug ? Vector3.Dot(member.AlongGone - plug.Owner.AlongGone, e.PoseWay) : 0f;
                e.AlongApart = float.IsFinite(apart) ? MathF.Max(apart, 0f) : 0f;
            }
        }

        // As after the kiss lift: the real skin is taken where the bodies now are.
        if (moved)
            touchStamp++;
    }

    /// <summary> The hips are where the animation has them again. </summary>
    private void StillAlong(Member member)
    {
        (member.Along, member.AlongVelocity, member.AlongGone, member.AlongBack, member.AlongHead, member.AlongAway) = (Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero, 0f);
        (member.DrawWent, member.DrawWentVelocity, member.DrawEases) = (Vector3.Zero, Vector3.Zero, false);
        (member.LeanWent, member.LeanWentVelocity, member.LeanEases) = (Vector3.Zero, Vector3.Zero, false);
        member.NotHeld();
        if (!member.AlongNoted)
            return;

        member.AlongNoted = false;
        Note?.Invoke($"{member.Label}: the hips are still again");
    }

    /// <summary> True for a body whose hips go along at all: it reacts, it is in no emote of its own, and it is in no kiss, where the legs and the back have the heads to keep together. </summary>
    private static bool GoesAlong(Member member) => member.Setup.Reacts && !member.InEmote && !KissHasIt(member);

    /// <summary> True for a body that kisses, or is on its way into a kiss or out of one: its legs, its back and its head are the kiss's to keep the two faces together. </summary>
    private static bool KissHasIt(Member member) => member.KissPartner != null || member.KissWeight > 0f;

    /// <summary> Grows more and more slowly toward <paramref name="most"/>, and never past it. </summary>
    private static float Soft(float value, float most) => most > 1e-6f ? most * MathF.Tanh(MathF.Max(value, 0f) / most) : 0f;

    /// <summary> How far a body's hips go along at the most, in metres in the world: as its "Body reacts" comes, and never further than that goes however it is set. </summary>
    private static float AlongMostOf(Member member)
        => MathF.Min(AlongMost * Math.Clamp(member.Setup.ReactStrength, 0f, CharacterSetup.MaxReactStrength), AlongMostEver) * MathF.Max(member.Editor?.WorldPerModel ?? 1f, 1e-3f);

    /// <summary> Where one socket's plug wants the hips of the two this step: the body it goes into along the way it comes, a little by how much of it is in and most by how far the two
    /// bodies press into each other, and on for a moment by what a hit kicked it with where they do not; its own body a little back by that press. By the pose alone:
    /// <paramref name="far"/> is how far the pose has the plug's base from the entrance, in metres. What it asks is added to what the two bodies' other plugs ask of them;
    /// and what of it the pose alone asks, without the kick, is kept on the socket for while one of the two is not drawn. </summary>
    private void WantAlong(SocketState socket, PlugState plug, PoseEditor editor, PoseEditor own, float far)
    {
        var e = socket.Enter;
        var (body, owner) = (socket.Owner, plug.Owner);
        var press = MathF.Max(-e.SkinsApart, 0f);
        var kicked = MathF.Max(e.Bounce, 0f);
        var (takes, plain, gives) = (0f, 0f, 0f);
        if (GoesAlong(body))
        {
            // The press takes over from the little by entry and is not added to it: what the body went by entry it has gone before the two skins meet, and from there on
            // it goes as far as it is pushed, never further. But for what a hit kicks it on by for a moment where nothing pushes it: off that hit it bounces.
            var most = AlongMostOf(body);
            body.AlongStands = StandsFor(body, editor);
            var pushed = MathF.Max(AlongByEntry * most * e.PoseEntry, AlongTakes * press);
            (plain, takes) = (Soft(pushed, most) * body.AlongStands * e.Strength, Soft(pushed + AlongBounce * most * kicked, most) * body.AlongStands * e.Strength);
        }

        if (GoesAlong(owner) && press > 0f)
        {
            var most = MathF.Min(AlongBackMost * Math.Clamp(owner.Setup.ReactStrength, 0f, CharacterSetup.MaxReactStrength), AlongBackEver) * MathF.Max(own.WorldPerModel, 1e-3f);
            owner.AlongStands = StandsFor(owner, own);
            gives = Soft(AlongGives * press, most) * owner.AlongStands * e.Strength;
        }

        // Never so far that the plug comes to the end of its reach by it: there its hold on the body lets go, the hips would come back for that, and go again. That end is
        // by the plug as it is set and by where the pose has the two, so nothing here goes by what the hips did.
        if (plug.ReachWorld > 0f && float.IsFinite(far))
        {
            var room = MathF.Max(ReachHolds * plug.ReachWorld - far, 0f) * ReachTaken;
            if (takes + gives > room)
            {
                var share = takes + gives > 1e-9f ? room / (takes + gives) : 0f;
                (takes, gives) = (takes * share, gives * share);
            }
        }

        // What is kept for while one of the two is not drawn is without the kick: a kick is over in a moment, and hips held where it had them would drop from there.
        (e.AlongAsked, e.AlongAskedBack) = (e.PoseWay * MathF.Min(plain, takes), -e.PoseWay * gives);
        if (!float.IsFinite(takes + plain + gives + e.AlongAsked.X + e.AlongAsked.Y + e.AlongAsked.Z))
        {
            (e.AlongAsked, e.AlongAskedBack) = (Vector3.Zero, Vector3.Zero);
            return;
        }

        body.AlongWanted += e.PoseWay * takes;
        owner.AlongWanted += e.AlongAskedBack;
    }

    /// <summary> How much a body goes along by how it is, as the pose has it: all of it up on its legs, standing or bent over, the hips high over the feet or knees that carry it;
    /// hardly at all lying, the hips down where the legs are, or on its back with the legs hanging. </summary>
    internal static float StandsFor(Member member, PoseEditor editor)
    {
        if (member.Feet.Count != 2 || !BodyFrame.At(editor, "j_kosi", out var hips))
            return AlongLying;

        var up = UnitOr(editor.DirectionToModel(Vector3.UnitY), Vector3.UnitY);
        var (low, length) = (float.MaxValue, float.MaxValue);
        foreach (var foot in member.Feet)
        {
            if (!foot.Found || !foot.HasLeg)
                return AlongLying;

            low = MathF.Min(low, MathF.Min(Vector3.Dot(foot.RestLower.Pos, up), Vector3.Dot(foot.RestEnd.Pos, up)));
            length = MathF.Min(length, foot.Leg.Thigh + foot.Leg.Piece + foot.Leg.Shin);
        }

        if (!(length > 1e-4f))
            return AlongLying;

        var stands = DeformMath.SmoothStep(StandsFrom, StandsFull, (Vector3.Dot(hips, up) - low) / length);
        var onBack = DeformMath.SmoothStep(OnBackFrom, OnBackFull, Vector3.Dot(BodyFrame.Of(editor).Front, up));
        return AlongLying + (1f - AlongLying) * stands * (1f - onBack);
    }

    /// <summary> Moves the body by how far its hips go along, all of it from the belly on; puts back every leg that carries it, so the legs give; lets the back and the head be as far
    /// behind as they still are; and keeps hands on the ground where they are. False, and nothing written, when there is nothing to move. </summary>
    private bool WriteAlong(Member member, PoseEditor editor, float dt)
    {
        var belly = editor.Find("n_hara");
        if (!belly.Valid || !editor.TryGet(belly, out var bellyAt))
            return false;

        var metres = MathF.Max(editor.WorldPerModel, 1e-4f);
        var asked = member.Along + member.DrawNow;
        var shift = editor.DirectionToModel(asked) / metres;
        if (!float.IsFinite(shift.X + shift.Y + shift.Z))
            return false;

        var up = UnitOr(editor.DirectionToModel(Vector3.UnitY), Vector3.UnitY);
        var legs = member.Feet.Count == 2;
        // How much of a draw for a pull-out is on, 0 to 1, for what the legs hold the hips to: by what is asked as well as by how far the hips are still drawn, so where a draw
        // ends at once, as with the animation, they let go as softly as the hips come back. And by how far the hips have really gone alone, for what is kept in place: what is
        // asked is there within a frame or two and the hips take a few more, and a hand put back by that would go before they do.
        var left = member.DrawEases ? member.DrawWent.Length() : 0f;
        left = float.IsFinite(left) ? left : 0f;
        var drawn = DeformMath.SmoothStep(0f, DrawnFull * metres, MathF.Max(member.DrawNow.Length(), left));
        var went = DeformMath.SmoothStep(0f, DrawnFull * metres, left);

        // A head that leans back out of it goes after what is asked softly, and comes back softly where that ends at once.
        if (member.LeanNow != Vector3.Zero || member.LeanEases)
        {
            if (!member.LeanEases || !float.IsFinite(member.LeanWent.X + member.LeanWent.Y + member.LeanWent.Z + member.LeanWentVelocity.X + member.LeanWentVelocity.Y + member.LeanWentVelocity.Z))
                (member.LeanWent, member.LeanWentVelocity, member.LeanEases) = (Vector3.Zero, Vector3.Zero, true);
            if (dt > 0f)
                DeformMath.Spring(ref member.LeanWent, ref member.LeanWentVelocity, member.LeanNow, 2f * MathF.PI * DrawHertz, 1f, dt);
            if (member.LeanNow == Vector3.Zero && member.LeanWent.LengthSquared() < 2.5e-7f)
                (member.LeanWent, member.LeanWentVelocity, member.LeanEases) = (Vector3.Zero, Vector3.Zero, false);
        }

        var lean = member.LeanEases ? member.LeanWent : Vector3.Zero;

        // Hands and feet are kept in place by how far the hips or the head have really gone, and softly: so they never go before the hips do.
        var holds = MathF.Max(went, DeformMath.SmoothStep(0f, DrawnFull * metres, lean.Length()));
        if (!float.IsFinite(member.DrawHolds + member.DrawHoldsVelocity))
            (member.DrawHolds, member.DrawHoldsVelocity) = (holds, 0f);
        else if (dt > 0f)
            member.DrawHolds = Math.Clamp(DeformMath.Ease(member.DrawHolds, holds, ref member.DrawHoldsVelocity, dt, DrawHoldTime), 0f, 1f);
        if (holds <= 0f && member.DrawHolds < 1e-3f)
            (member.DrawHolds, member.DrawHoldsVelocity) = (0f, 0f);
        var kept = member.DrawHolds;

        (alongFeet[0], alongFeet[1], alongLets[0], alongLets[1]) = (default, default, default, default);
        var draws = member.DrawNow != Vector3.Zero || member.DrawEases;

        // What of the move is the strokes' own, as the legs let that be: the draw of a pull-out goes on top of it, and softly.
        var alone = draws ? editor.DirectionToModel(member.Along) / metres : shift;
        if (!float.IsFinite(alone.X + alone.Y + alone.Z))
            alone = Vector3.Zero;
        if (legs && (shift.LengthSquared() >= 1e-12f || member.DrawEases))
        {
            for (var i = 0; i < 2; i++)
            {
                var carries = Carries(member.Feet[i], up, out alongFeet[i].Kneels);
                // Hips that draw back for a pull-out leave every leg that carries anything where it is, all of it: with a stroke a leg that carries little goes along a little.
                alongFeet[i].Stays = carries + (1f - carries) * drawn * DeformMath.SmoothStep(0f, 0.2f, carries);

                // While they are drawn, each leg goes softly to that from what the strokes had it do: one on the edge of carrying the body would let go of its foot, or take
                // it, within a few frames as the animation moves the hips by a little, and a foot that went along with the strokes would be put back at once.
                if (draws)
                {
                    if (!member.DrawFeetKnown || !float.IsFinite(member.DrawFeet[i] + member.DrawFeetVelocity[i]))
                        (member.DrawFeet[i], member.DrawFeetVelocity[i]) = (carries, 0f);
                    if (dt > 0f)
                        member.DrawFeet[i] = Math.Clamp(DeformMath.Ease(member.DrawFeet[i], alongFeet[i].Stays, ref member.DrawFeetVelocity[i], dt, DrawFeetTime), 0f, 1f);
                    alongFeet[i].Stays = member.DrawFeet[i];
                }
            }

            member.DrawFeetKnown = draws;
            if (draws && alone.LengthSquared() >= 1e-12f)
            {
                alone = RoundLegs(member, alone, up);
                if (!AlongLegs(member, alone))
                    alone = AsFarAsLegs(member, alone);
            }

            shift = RoundLegs(member, shift, up);
            if (!AlongLegs(member, shift))
                shift = AsFarAsLegs(member, shift);
        }
        else
        {
            member.DrawFeetKnown = false;
        }

        // Hips that draw back go softly to what the legs let them: that can be another thing at once from one frame of the animation to the next, and far as these go it
        // would show. Only the draw: what the strokes move the hips by stays as quick as it is.
        var drawShift = Vector3.Zero;
        if (draws)
        {
            var lets = editor.DirectionToWorld(shift - alone) * metres;
            if (!member.DrawEases || !float.IsFinite(member.DrawWent.X + member.DrawWent.Y + member.DrawWent.Z + member.DrawWentVelocity.X + member.DrawWentVelocity.Y + member.DrawWentVelocity.Z))
            {
                // It begins with the hips where the strokes have them: never with a step.
                (member.DrawWent, member.DrawWentVelocity, member.DrawEases) = (Vector3.Zero, Vector3.Zero, true);
            }

            if (dt > 0f && float.IsFinite(lets.X + lets.Y + lets.Z))
                DeformMath.Spring(ref member.DrawWent, ref member.DrawWentVelocity, lets, 2f * MathF.PI * DrawHertz, 1f, dt);

            if (member.DrawNow != Vector3.Zero || member.DrawWent.LengthSquared() > 2.5e-7f)
            {
                drawShift = editor.DirectionToModel(member.DrawWent) / metres;
                if (!float.IsFinite(drawShift.X + drawShift.Y + drawShift.Z))
                    drawShift = Vector3.Zero;

                var soft = alone + drawShift;
                if (legs && soft.LengthSquared() >= 1e-12f && !AlongLegs(member, soft))
                {
                    // As far as the legs follow, and as much of each share of it.
                    var far = AsFarAsLegs(member, soft);
                    var part = MathF.Sqrt(far.LengthSquared() / soft.LengthSquared());
                    (soft, drawShift) = (far, drawShift * (float.IsFinite(part) ? Math.Clamp(part, 0f, 1f) : 0f));
                }

                shift = soft;
            }
            else
            {
                // The pull-out is over and the hips are where the strokes have them again.
                (member.DrawWent, member.DrawWentVelocity, member.DrawEases) = (Vector3.Zero, Vector3.Zero, false);
                shift = alone;
                if (legs && shift.LengthSquared() >= 1e-12f && !AlongLegs(member, shift))
                    shift = AsFarAsLegs(member, shift);
            }
        }

        // The back and the head come after the hips as far as these have really gone: where the legs held the hips back there is nothing to come after, and the shoulders
        // are never moved against the stroke for it.
        var gone = editor.DirectionToWorld(shift) * metres;
        member.AlongGone = gone;

        // What of it is the draw of a pull-out: the shoulders do not come after that. They stay where the animation has them, and the back leans for it.
        // While it comes back after one that ended at once, the same.
        var drew = editor.DirectionToWorld(drawShift) * metres;

        var strokes = gone - drew;
        member.AlongBack += (strokes - member.AlongBack) * (dt > 0f ? 1f - MathF.Exp(-dt / AlongBackLag) : 0f);
        member.AlongHead += (member.AlongBack - member.AlongHead) * (dt > 0f ? 1f - MathF.Exp(-dt / AlongHeadLag) : 0f);
        var back = editor.DirectionToModel(member.AlongBack - strokes) / metres;
        var head = editor.DirectionToModel(member.AlongHead - member.AlongBack) / metres;
        // And a head that goes back out of it: the same lean the other way, with the hips where they are.
        var stays = editor.DirectionToModel(lean - drew) / metres;
        if (!float.IsFinite(back.X + back.Y + back.Z + head.X + head.Y + head.Z))
            (member.AlongBack, member.AlongHead, back, head) = (strokes, strokes, Vector3.Zero, Vector3.Zero);
        if (!float.IsFinite(stays.X + stays.Y + stays.Z))
            stays = Vector3.Zero;

        if (shift.LengthSquared() < 1e-12f && back.LengthSquared() < 1e-12f && head.LengthSquared() < 1e-12f && stays.LengthSquared() < 1e-12f)
            return false;

        var leans = back.LengthSquared() >= 1e-12f || stays.LengthSquared() >= 1e-12f;
        var upWas = leans ? BodyFrame.Of(editor).Up : default;
        if (shift.LengthSquared() >= 1e-12f)
        {
            // Where the hips were before, as the animation has them, and how far the draw takes them: what of the other one rests on them goes along (AlongTheHips).
            if (drew.LengthSquared() > 1e-12f)
                (member.DrewFrom, member.DrewWorld) = (editor.ToWorld(BodyFrame.At(editor, "j_kosi", out var hipsAt) ? hipsAt : bellyAt.Pos), drew);

            editor.MoveSubtree(belly, bellyAt.Pos, bellyAt.Pos + shift, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
            var keeps = kept > 0f && drawShift.LengthSquared() >= 1e-12f;
            for (var i = 0; i < 2 && legs; i++)
            {
                var foot = member.Feet[i];
                var (share, kneels) = alongFeet[i];
                // What the draw moves the hips by goes into no foot, as far as its leg reaches: a leg that carries the body little or not at all went with the hips, and its
                // foot is to stay where the animation has it as well. The knee bends for it; what the strokes move the hips by it still goes along with as it did.
                if (keeps && share < 1f)
                {
                    var from = foot.RestEnd.Pos + shift * (1f - share);
                    var ends = KeepFoot(foot, editor, shift, from, from - drawShift * ((1f - share) * kept), kneels, share > 0f ? alongLegs[i] : null);
                    member.AlongStood[i] = shift - (ends - foot.RestEnd.Pos);
                    continue;
                }

                if (!(share > 0f))
                    continue;

                PutLeg(foot, editor, shift, alongLegs[i]);
                member.AlongStood[i] = shift * share;
            }
        }

        BackBehind(editor, back);
        BackStays(editor, stays);
        HeadBehind(editor, head, BodyFrame.Of(editor).Side);
        if (leans)
        {
            var leant = DeformMath.FromToExact(BodyFrame.Of(editor).Up, upWas);
            member.AlongLeant = float.IsFinite(leant.X + leant.Y + leant.Z + leant.W) ? leant : Quaternion.Identity;
        }

        if (legs)
            KeepHands(member, editor, up, 1f, kept);
        return true;
    }

    /// <summary> How much a body's legs carry it at the least for its hips to draw back for a pull-out at all, and from how much on all the way: between, by as much more as they
    /// carry it more. One that hardly stands on them, as somebody lying on the side with a knee a little under the hip, drew all of it from a hair over the least, and was slid along
    /// the ground by that. </summary>
    private const float DrawsFrom = 0.25f, DrawsFull = 1f;

    /// <summary> Hips drawn by this much, in metres on a body of usual size, keep the legs and the hands in place in full; by less, by as much less. </summary>
    private const float DrawnFull = 0.012f;

    /// <summary> How long what keeps hands and feet in place for a pull-out takes to come after how far the hips have gone, and each leg after what the pose says, in seconds. </summary>
    private const float DrawHoldTime = 0.2f, DrawFeetTime = 0.2f;

    /// <summary> How far hips draw along the body's own back at the most, in metres on a body of usual size, softly toward that: along it the back cannot lean for the shoulders to
    /// stay, and all of the body but hands and feet would go with the hips, as with somebody bent over who draws back along the back, or upright who has to go down for it. What is
    /// left stays in, and the plug itself keeps it out of the skin (RestBefore). </summary>
    private const float DrawAlongMost = 0.025f;

    /// <summary> How far a back gives in its own length at the most for what the hips draw along it, in metres on a body of usual size: it rounds, as a back does that draws the hips
    /// under it, and the shoulders stay. </summary>
    private const float DrawBackGives = 0.02f;

    /// <summary> How fast drawn hips come after what the legs let them, in hertz: there within a fifth of a second. </summary>
    private const float DrawHertz = 2.5f;

    /// <summary> A way steeper down than this (about twenty degrees) is no way for the hips of somebody who sits or crouches to draw: they would go into what the body is on. </summary>
    private const float DrawsSteep = 0.35f;

    /// <summary> Somebody stands or kneels upright, and their hips may go down, when a leg that carries them has its thigh this upright at the least: how far the hip is above the
    /// knee, for the thigh's length. Under somebody who sits the thighs lie. </summary>
    private const float DrawsUpright = 0.6f;

    /// <summary> For a pull-out the back leans from its lowest bone so the shoulders stay where they were, never further than this, in degrees, and softly toward that. </summary>
    private const float DrawBackTurn = 24f;

    /// <summary> A pull-out, where the animation has it still in (<see cref="Member.DrawnWay"/>). Nobody is moved as a whole: one of the two draws the hips back by it, as far as
    /// the legs let them, with feet, shoulders and hands where the animation has them (<see cref="WriteAlong"/>). The one who gives, if their legs carry them and the way is not down
    /// into what they sit or lie on; else the one who takes, the other way; and where neither can, nobody. Out of a mouth the head of the one whose mouth it is leans back where the
    /// one who gives cannot draw all of it, and that one's hips never draw: they would take nothing out of a mouth. Each draws by as much as its legs carry it, and along its own
    /// back only as far as a back gives. What is then still in is kept out of the skin by the plug itself (RestBefore). Who it is stays for as long as it lasts. </summary>
    private void DrawBack(List<Member> members, float dt)
    {
        foreach (var member in members)
            (member.DrawNow, member.LeanNow, member.DrewWorld) = (Vector3.Zero, Vector3.Zero, Vector3.Zero);
        onHips.Clear();

        foreach (var giver in members)
        {
            var way = giver.DrawnWay;
            if (giver.DrawnGives && giver.DrawnWith is { } taker && way != Vector3.Zero && float.IsFinite(way.X + way.Y + way.Z) && members.Contains(taker))
            {
                (giver.DrawnKept, giver.DrawnKeptWith, giver.DrawnAway) = (way, taker, 0f);
            }
            else if (giver.DrawnBy != 0 && !giver.Ready && giver.DrawnKeptWith is { } with && members.Contains(with) && (giver.DrawnAway += dt) <= PlugAwayGrace)
            {
                // Not drawn for a moment, as while the game makes the body anew: nobody says its pull-out then. It holds as it was said last, so the other one's hips do
                // not come in and go out again for it.
                (way, taker) = (giver.DrawnKept, with);
            }
            else
            {
                (giver.DrawnBy, giver.DrawnKeptWith, giver.DrawnAway) = (0, null, 0f);
                continue;
            }

            if (giver.DrawnBy == 0)
            {
                // Not drawn for a moment: chosen once both are there.
                if (!giver.Ready || !taker.Ready)
                    continue;

                // Out of a mouth it is the head that goes back, where the one who gives cannot draw the hips all the way: the back leans, and the hips of the one whose mouth it
                // is stay, for they would take nothing out of the mouth. Else whoever's legs carry them the more draws, the one who gives where both do alike.
                var mouth = InMouth(giver, taker);
                var gives = Draws(giver, way, out var givesDown, out var whyGiver);
                var (leans, whyLeans) = (false, string.Empty);
                if (gives < 1f && mouth)
                    leans = Leans(taker, -way, out whyLeans);
                var (takes, takesDown, whyTaker) = (0f, false, mouth ? $"{(whyLeans.Length > 0 ? whyLeans + "; " : string.Empty)}out of a mouth its hips take nothing out" : whyLeans);
                if (gives < 1f && !leans && !mouth)
                    takes = Draws(taker, -way, out takesDown, out whyTaker);
                giver.DrawnBy = gives >= 1f ? (byte)1 : leans ? (byte)4 : takes > gives ? (byte)2 : gives > 0f ? (byte)1 : (byte)3;
                (giver.DrawnShare, giver.DrawnDown) = giver.DrawnBy switch { 1 => (gives, givesDown), 2 => (takes, takesDown), _ => (1f, false) };
                var drawer = giver.DrawnBy == 1 ? giver : giver.DrawnBy == 2 ? taker : null;
                var share = giver.DrawnShare < 0.995f ? FormattableString.Invariant($" by {giver.DrawnShare * 100f:F0} in 100 of the way, as far as its legs carry it,") : string.Empty;
                var along = drawer != null ? AlongBackSays(drawer, ReferenceEquals(drawer, giver) ? way : -way) : string.Empty;
                Note?.Invoke(giver.DrawnBy switch
                {
                    1 => $"{giver.Label}: draws the hips back for the pull-out{share} ({whyGiver}){along}; feet, shoulders and hands stay where the animation has them",
                    4 => $"{taker.Label}: leans the head back for the pull-out from the mouth ({whyLeans}; the one who gives: {whyGiver}); hips, feet and hands stay where the animation has them",
                    2 => $"{taker.Label}: draws the hips away for the pull-out{share} ({whyTaker}; the one who gives: {whyGiver}){along}; feet, shoulders and hands stay where the animation has them",
                    _ => $"{giver.Label}: nobody draws the hips back for the pull-out (the one who gives: {whyGiver}; the one who takes: {whyTaker}); nobody is moved, it rests before the opening",
                });
            }

            if (giver.DrawnBy == 4)
            {
                taker.LeanNow = -way;
                continue;
            }

            var who = giver.DrawnBy == 1 ? giver : giver.DrawnBy == 2 ? taker : null;
            if (who == null)
                continue;

            // Never down into what the body sits or lies on: only who stands or kneels upright goes down, on bending knees. By as much as the legs carry it, and along its back
            // only as far as a back gives: the rest stays in, and the plug itself keeps it out of the skin.
            var by = ReferenceEquals(who, giver) ? way : -way;
            if (!giver.DrawnDown)
                by.Y = MathF.Max(by.Y, 0f);
            who.DrawNow = AlongBackHeld(who, by * Math.Clamp(giver.DrawnShare, 0f, 1f));
            OnHips(who, ReferenceEquals(who, giver) ? taker : giver);
        }
    }

    /// <summary> Of a way the hips would draw, what goes along the body's own back only as far as a back gives (<see cref="DrawAlongMost"/>), softly toward that; what goes across it all.
    /// Across it the back leans and the shoulders stay; along it all of the back would go with the hips, shoulders and head. </summary>
    private static Vector3 AlongBackHeld(Member member, Vector3 by)
    {
        if (!(by.LengthSquared() > 1e-12f) || member.Editor is not { } editor || !BackLine(editor, out var line))
            return by;

        var along = Vector3.Dot(by, line);
        var held = MathF.Sign(along) * Soft(MathF.Abs(along), DrawAlongMost * MathF.Max(editor.WorldPerModel, 1e-3f));
        var kept = by - line * (along - held);
        return float.IsFinite(kept.X + kept.Y + kept.Z) ? kept : by;
    }

    /// <summary> For the log: how much of the way goes along the back of the one who draws, where that is much. </summary>
    private static string AlongBackSays(Member member, Vector3 way)
    {
        if (!(way.LengthSquared() > 1e-12f) || member.Editor is not { } editor || !BackLine(editor, out var line))
            return string.Empty;

        var along = MathF.Abs(Vector3.Dot(Vector3.Normalize(way), line));
        return along < 0.3f ? string.Empty : FormattableString.Invariant($"; the way goes {along * 100f:F0} in 100 along its back, and along it the hips go no more than {DrawAlongMost * 100f:F1} cm: the rest stays in, before the opening");
    }

    /// <summary> Which way a body's back goes, from its lowest bone to its neck, in the world. </summary>
    private static bool BackLine(PoseEditor editor, out Vector3 line)
    {
        line = Vector3.UnitY;
        var (low, top) = (editor.Find("j_sebo_a"), editor.Find("j_kubi"));
        if (!low.Valid || !top.Valid || !editor.TryGet(low, out var from) || !editor.TryGet(top, out var to) || !(Vector3.DistanceSquared(from.Pos, to.Pos) > 1e-8f))
            return false;

        line = editor.DirectionToWorld(to.Pos - from.Pos);
        if (!(line.LengthSquared() > 1e-12f) || !float.IsFinite(line.X + line.Y + line.Z))
            return false;

        line = Vector3.Normalize(line);
        return true;
    }

    /// <summary> Scratch: free hands and feet of the other one that rest on hips that draw back this step, whose hips those are, and how much they rest there, 0 to 1. </summary>
    private readonly List<(HandState Part, Member Drawer, float Share)> onHips = new();

    /// <summary> A free hand or foot of the other one rests on hips that draw back this near them, all of it, and from the second on not at all, in metres on a body of usual size from
    /// where those hips are; and this near their skin, the same way. Where that skin cannot be read: this much nearer those hips than its own. </summary>
    private const float OnHipsNear = 0.18f, OnHipsFar = 0.3f, OnSkinNear = 0.03f, OnSkinFar = 0.07f, OnHipsRather = 0.06f;

    /// <summary> Which free hands and feet of <paramref name="other"/> rest on the hips of <paramref name="drawer"/>, which draw back this step: by both bodies as the animation has them,
    /// before anything has moved for it. On that body's real skin, and nearer it than their own; by the bones where no skin is read. </summary>
    private void OnHips(Member drawer, Member other)
    {
        if (!other.Ready || other.Editor is not { } editor || !drawer.Ready || drawer.Editor is not { } theirs || !BodyFrame.At(theirs, "j_kosi", out var hipsAt))
            return;

        var hips = theirs.ToWorld(hipsAt);
        var metres = MathF.Max(theirs.WorldPerModel, 1e-3f);
        var (skin, own) = (TouchOf(drawer), TouchOf(other));
        var ownHips = BodyFrame.At(editor, "j_kosi", out var ownAt) ? editor.ToWorld(ownAt) : hips;
        var up = UnitOr(editor.DirectionToModel(Vector3.UnitY), Vector3.UnitY);

        void Part(HandState part, Vector3 at)
        {
            var share = 1f - DeformMath.SmoothStep(OnHipsNear * metres, OnHipsFar * metres, Vector3.Distance(at, hips));
            if (!(share > 0f) || !float.IsFinite(at.X + at.Y + at.Z))
                return;

            if (skin != null)
            {
                // On that skin, and not on its own that lies against it there.
                var off = skin.Off(at, TouchSkin.SkipArms);
                var mine = own?.Off(at, part.Foot ? TouchSkin.SkipArms : part.IsRight ? TouchSkin.SkipRight : TouchSkin.SkipLeft) ?? float.NaN;
                share *= float.IsNaN(off) ? 0f : 1f - DeformMath.SmoothStep(OnSkinNear * metres, OnSkinFar * metres, off);
                if (!float.IsNaN(mine))
                    share *= DeformMath.SmoothStep(0f, OnSkinNear * metres, mine - off);
            }
            else
            {
                share *= DeformMath.SmoothStep(0f, OnHipsRather * metres, Vector3.Distance(at, ownHips) - Vector3.Distance(at, hips));
            }

            if (share > 1e-3f)
                onHips.Add((part, drawer, share));
        }

        foreach (var hand in other.Hands)
        {
            if (FreeHand(hand))
                Part(hand, hand.GripWorld);
        }

        // A foot only where it carries nothing: one the body stands on stays where it stands.
        foreach (var foot in other.Feet)
        {
            if (foot is { Found: true, HasLeg: true, Act: null } && Carries(foot, up, out _) < 0.05f)
                Part(foot, editor.ToWorld(foot.RestEnd.Pos));
        }
    }

    /// <summary> After the hips have drawn back this step: free hands and feet of the other one that rest on them go along by as much as they rest there. Left where they were, they
    /// would hang in the air before those hips, or be in them where they lay round the back of them. A hand as far as its arm reaches, a foot as far as its leg does. </summary>
    private bool AlongTheHips()
    {
        var moved = false;
        foreach (var (part, drawer, share) in onHips)
        {
            if (drawer.DrewWorld == Vector3.Zero || part.Owner is not { Ready: true, Editor: { } editor } owner)
                continue;

            var metres = MathF.Max(editor.WorldPerModel, 1e-4f);
            var by = editor.DirectionToModel(drawer.DrewWorld) / metres * share;
            if (!float.IsFinite(by.X + by.Y + by.Z) || by.LengthSquared() < 1e-12f)
                continue;

            if (part.Foot)
            {
                // Its own hips may have gone with strokes of their own: the foot hangs from them as they are.
                var hip = editor.DirectionToModel(owner.AlongGone) / metres;
                hip = float.IsFinite(hip.X + hip.Y + hip.Z) ? hip : Vector3.Zero;
                var from = part.RestEnd.Pos + hip;
                KeepFoot(part, editor, hip, from, from + by, 0f, null);
            }
            else if (editor.TryGet(part.End, out var end))
            {
                HandBack(part, editor, new Xform(end.Pos + by, end.Rot, end.Scale), 1f);
            }

            Read(owner);
            moved = true;
        }

        onHips.Clear();
        return moved;
    }

    /// <summary> How much a body's hips can draw that way, 0 to 1: as much as its legs carry it, standing or kneeling (<see cref="DrawsFrom"/>), where the way is not steeply down, or
    /// it stands or kneels upright (<paramref name="mayGoDown"/>). <paramref name="why"/>: what it went by, for the log. </summary>
    internal static float Draws(Member member, Vector3 way, out bool mayGoDown, out string why)
    {
        (mayGoDown, why) = (false, "not there");
        if (!member.Ready || member.NoAdult || member.Editor is not { } editor || member.Feet.Count != 2 || !(way.LengthSquared() > 1e-12f))
            return 0f;

        var up = UnitOr(editor.DirectionToModel(Vector3.UnitY), Vector3.UnitY);
        var (carries, upright) = (0f, 0f);
        foreach (var foot in member.Feet)
        {
            var one = Carries(foot, up, out _);
            carries = MathF.Max(carries, one);
            if (one >= DrawsFrom && foot.Leg.Thigh > 1e-4f)
                upright = MathF.Max(upright, Vector3.Dot(foot.RestUpper.Pos - foot.RestLower.Pos, up) / foot.Leg.Thigh);
        }

        mayGoDown = upright >= DrawsUpright;
        var down = -MathF.Asin(Math.Clamp(Vector3.Normalize(way).Y, -1f, 1f)) / DeformMath.RadiansPerDegree;
        why = FormattableString.Invariant($"its legs carry it by {carries * 100f:F0} in 100, {(mayGoDown ? "upright" : "not upright")}, its way is {MathF.Abs(down):F0} degrees {(down > 0f ? "down" : "up")}");
        return mayGoDown || Vector3.Normalize(way).Y >= -DrawsSteep ? Math.Clamp((carries - DrawsFrom) / (DrawsFull - DrawsFrom), 0f, 1f) : 0f;
    }

    /// <summary> True where what the one has of the other is their mouth: in it, kept out of it this step, or the one it let go of last. </summary>
    private static bool InMouth(Member giver, Member taker)
    {
        foreach (var plug in giver.Plugs)
        {
            if (!plug.IsTongue && (plug.Target ?? plug.OutOf ?? plug.OutLast ?? plug.LastTarget) is { } socket && ReferenceEquals(socket.Owner, taker))
                return socket.Setup.Template == PartTemplates.Mouth;
        }

        return false;
    }

    /// <summary> A way more along the back than across it is none a head can go by leaning back. And a back that is not upright, as one bent over or lying, only lifts its
    /// head: it leans for a way that goes up at least this much, never level or down into what it lies on. </summary>
    private const float LeansAcross = 0.6f, LeansUpright = 0.45f, LeansLifts = 0.35f;

    /// <summary> True for a body whose head can go that way by leaning its back: the way goes across the back and not steeply down, and the back is upright enough, as kneeling,
    /// sitting or standing, or the way goes up. <paramref name="why"/>: what it went by, for the log. </summary>
    internal static bool Leans(Member member, Vector3 way, out string why)
    {
        why = "not there";
        if (!member.Ready || member.NoAdult || member.Editor is not { } editor || !(way.LengthSquared() > 1e-12f))
            return false;

        var (low, top) = (editor.Find("j_sebo_a"), editor.Find("j_kubi"));
        if (!low.Valid || !top.Valid || !editor.TryGet(low, out var from) || !editor.TryGet(top, out var to) || !(Vector3.DistanceSquared(from.Pos, to.Pos) > 1e-8f))
            return false;

        var up = UnitOr(editor.DirectionToModel(Vector3.UnitY), Vector3.UnitY);
        var (line, goes) = (Vector3.Normalize(to.Pos - from.Pos), UnitOr(editor.DirectionToModel(way), Vector3.Zero));
        var (upright, across) = (Vector3.Dot(line, up), (goes - line * Vector3.Dot(goes, line)).Length());
        why = FormattableString.Invariant($"its back is {upright * 100f:F0} in 100 upright, the way goes {across * 100f:F0} in 100 across it and {MathF.Abs(MathF.Asin(Math.Clamp(Vector3.Normalize(way).Y, -1f, 1f))) / DeformMath.RadiansPerDegree:F0} degrees {(way.Y < 0f ? "down" : "up")}");
        var rises = Vector3.Normalize(way).Y;
        return float.IsFinite(upright + across) && across >= LeansAcross && (upright >= LeansUpright ? rises >= -DrawsSteep : rises >= LeansLifts);
    }

    /// <summary> The hips have drawn back and the shoulders are to stay where they were: <paramref name="off"/> from where the hips have carried them, in the body's own space. The
    /// back leans that way from its lowest bone, across its own line, never further than <see cref="DrawBackTurn"/> degrees and softly toward that; and the neck turns back by as
    /// much, so the face looks where it looked. Along its own line a back cannot lean: there it gives in its own length a little, each bone above the lowest its share, as behind
    /// hips that go with a stroke, and so little is drawn along a back (<see cref="DrawAlongMost"/>). </summary>
    private static void BackStays(PoseEditor editor, Vector3 off)
    {
        if (off.LengthSquared() < 1e-12f)
            return;

        var bone = editor.Find("j_sebo_a");
        var (middle, upper, neck) = (editor.Find("j_sebo_b"), editor.Find("j_sebo_c"), editor.Find("j_kubi"));
        var end = neck.Valid ? neck : upper.Valid ? upper : middle;
        if (!bone.Valid || !end.Valid || !editor.TryGet(bone, out var at) || !editor.TryGet(end, out var top))
            return;

        var line = top.Pos - at.Pos;
        var length = line.Length();
        if (length < 1e-4f)
            return;

        line /= length;
        var along = Vector3.Dot(off, line);
        var across = off - line * along;
        var aside = across.Length();
        var angle = aside >= 1e-7f ? Soft(MathF.Atan2(aside, length), DrawBackTurn * DeformMath.RadiansPerDegree) : 0f;
        var axis = aside >= 1e-7f ? Vector3.Cross(line, across / aside) : Vector3.Zero;
        if (angle >= 1e-6f && axis.LengthSquared() >= 1e-8f && float.IsFinite(angle))
        {
            var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle);
            editor.MoveSubtree(bone, at.Pos, at.Pos, turn, includeSelf: true, exclude: BoneRef.None);
            if (neck.Valid && editor.TryGet(neck, out var neckAt))
                editor.MoveSubtree(neck, neckAt.Pos, neckAt.Pos, Quaternion.Conjugate(turn), includeSelf: true, exclude: BoneRef.None);
            line = Vector3.Transform(line, turn);
        }

        var gives = MathF.Sign(along) * Soft(MathF.Abs(along), DrawBackGives);
        if (MathF.Abs(gives) < 1e-7f || !float.IsFinite(gives))
            return;

        // Each bone of the back above the lowest goes its share and takes all that is on it along: the highest, with the shoulders on it, has gone all of it.
        if (!middle.Valid && !upper.Valid)
            middle = end;

        var step = line * (gives / ((middle.Valid ? 1 : 0) + (upper.Valid ? 1 : 0)));
        if (middle.Valid && editor.TryGet(middle, out var low))
            editor.MoveSubtree(middle, low.Pos, low.Pos + step, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
        if (upper.Valid && editor.TryGet(upper, out var high))
            editor.MoveSubtree(upper, high.Pos, high.Pos + step, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
    }


    /// <summary> The body's front for what turns a leg about its hip: as it is without the back's lean behind hips that go with the strokes. </summary>
    private static Vector3 FrontStood(Member member, in BodyFrame body)
        => member.AlongLeant.IsIdentity ? body.Front : BodyFrame.Made(body.Side, Vector3.Transform(body.Up, member.AlongLeant)).Front;

    /// <summary> Of how far the hips have gone with the strokes this step, what the leg of that side stood through where it stands, in the body's own space: nothing for a leg
    /// that went with them, or with hips that are still. </summary>
    private static Vector3 StoodThrough(Member member, bool right)
    {
        for (var i = 0; i < member.Feet.Count && i < 2; i++)
        {
            if (member.Feet[i].IsRight == right)
                return member.AlongStood[i];
        }

        return Vector3.Zero;
    }

    /// <summary> After what gives and what reacts has been written: a back that a hit has leaned or shoved, or that shivers, takes the arms with it, and hands the pose has on the
    /// ground stay there all the same. </summary>
    private void KeepPlanted(List<Member> members)
    {
        foreach (var member in members)
        {
            if (!member.GiveMoved || member.Feet.Count != 2 || !member.Ready || member.Editor is not { } editor)
                continue;

            var back = member.React.Shiver > 0f;
            foreach (var give in member.Give)
                back |= ReferenceEquals(give.Part, SoftParts.Trunk) || ReferenceEquals(give.Part, SoftParts.MidBack) || ReferenceEquals(give.Part, SoftParts.UpperBack);
            member.PlantedAsked |= back;
            if (member.Planted > 0f)
                KeepHands(member, editor, UnitOr(editor.DirectionToModel(Vector3.UnitY), Vector3.UnitY), DeformMath.SmoothStep(0f, 1f, member.Planted));
        }
    }

    /// <summary> How far the hold on a body's hands on the ground has come on, moved by a step: on while a hit is on its way into its back or in it, or it shivers, and for a
    /// while after; off otherwise. Evenly in time here, and made soft at both ends where it is used. </summary>
    private static void EasePlanted(Member member, float dt)
    {
        dt = MathF.Max(dt, 0f);
        member.PlantedHeld = member.PlantedAsked ? PlantedHolds : MathF.Max(member.PlantedHeld - dt, 0f);
        member.PlantedAsked = false;
        member.Planted = member.PlantedHeld > 0f ? MathF.Min(member.Planted + dt / PlantedIn, 1f) : MathF.Max(member.Planted - dt / PlantedOut, 0f);
        if (!float.IsFinite(member.Planted + member.PlantedHeld))
            (member.Planted, member.PlantedHeld) = (0f, 0f);
    }

    /// <summary> How much a leg carries its body where it is, 0 to 1: one whose knee or foot is well below its hip, and that does not hang in the air. And how much it does so on
    /// its knee, the foot no lower than that. </summary>
    private static float Carries(HandState foot, Vector3 up, out float kneels)
    {
        kneels = 0f;
        if (!foot.Found || !foot.HasLeg)
            return 0f;

        var (length, below) = (foot.Leg.Thigh + foot.Leg.Piece + foot.Leg.Shin, foot.Leg.Piece + foot.Leg.Shin);
        if (!(length > 1e-4f) || !(below > 1e-4f))
            return 0f;

        var (kneeHigh, ankleHigh) = (Vector3.Dot(foot.RestLower.Pos, up), Vector3.Dot(foot.RestEnd.Pos, up));
        kneels = 1f - DeformMath.SmoothStep(KneelsFrom, KneelsTo, (kneeHigh - ankleHigh) / below);
        var carries = DeformMath.SmoothStep(CarriesFrom, CarriesFull, (Vector3.Dot(foot.RestUpper.Pos, up) - MathF.Min(kneeHigh, ankleHigh)) / length);
        return carries > 0f ? carries * (1f - InAir(foot, up, kneels)) : 0f;
    }

    /// <summary> How much a leg hangs in the air and carries nothing, 0 to 1. The ground is where the body's own animation stands: a foot one stands on has its sole there, a knee
    /// one kneels on lies there. A leg with all of that well above it is held up, as of one who is carried or sits up on a thing with the legs apart: it goes with the body. But
    /// a leg that is down under its hip, to stand on stretched out or to kneel on, stands or kneels on something all the same, as the legs of a body that was put up on a thing. </summary>
    private static float InAir(HandState foot, Vector3 up, float kneels)
    {
        var length = foot.Leg.Thigh + foot.Leg.Piece + foot.Leg.Shin;
        var (hip, knee, ankle) = (foot.RestUpper.Pos, foot.RestLower.Pos, foot.RestEnd.Pos);
        var low = MathF.Min(MathF.Min(Vector3.Dot(knee, up), Vector3.Dot(ankle, up)), Vector3.Dot(foot.GripModel, up));
        var air = DeformMath.SmoothStep(AirFrom, AirFull, low / length);
        if (!(air > 0f))
            return 0f;

        var (thigh, whole) = (knee - hip, ankle - hip);
        var (thighLong, wholeLong) = (thigh.Length(), whole.Length());
        var onKnee = thighLong > 1e-5f ? DeformMath.SmoothStep(UnderFrom, UnderFull, -Vector3.Dot(thigh, up) / thighLong) : 0f;
        var onFoot = wholeLong > 1e-5f
            ? DeformMath.SmoothStep(UnderFrom, UnderFull, -Vector3.Dot(whole, up) / wholeLong) * DeformMath.SmoothStep(StretchedFrom, StretchedFull, wholeLong / length)
            : 0f;
        var under = kneels * onKnee + (1f - kneels) * onFoot;
        return float.IsFinite(under) ? air * (1f - Math.Clamp(under, 0f, 1f)) : 0f;
    }

    /// <summary> How far a leg's ankle is from its hip with the knee bent by so much more than the animation has it, in radians; straighter, below zero. As a leg is bent here. </summary>
    private static float LegSpan(HandState foot, float more)
    {
        var (hip, knee, ankle) = (foot.RestUpper.Pos, foot.RestLower.Pos, foot.RestEnd.Pos);
        var jointed = foot.Mid.Valid;
        var mid = jointed ? foot.RestMid.Pos : knee;
        var shin = Quaternion.CreateFromAxisAngle(foot.Leg.AxisWas, more);
        var piece = jointed ? Quaternion.CreateFromAxisAngle(foot.Leg.AxisWas, 0.5f * more) : shin;
        var midAt = knee + Vector3.Transform(mid - knee, piece);
        return Vector3.Distance(midAt + Vector3.Transform(ankle - mid, shin), hip);
    }

    /// <summary> The move of the hips as the legs that stay let it be, as near what was asked as that is. The hip over a leg on its knee goes round that knee, neither to it nor
    /// from it. The hip over a leg that stands goes where it is asked and the knee gives, but for two things a knee cannot do. It does not go further from the foot than the knee
    /// has left to straighten, softly, and never to where the knee is pulled straight. And over a leg that is locked it does not come nearer the foot: it goes round it instead,
    /// forward and a little up. A leg that stands gives a hair of length at its ankle either way, and the hips stay in the upright plane of their stroke. </summary>
    private Vector3 RoundLegs(Member member, Vector3 asked, Vector3 up)
    {
        Span<Vector3> hips = stackalloc Vector3[2];
        Span<Vector3> abouts = stackalloc Vector3[2];
        Span<float> least = stackalloc float[2];
        Span<float> most = stackalloc float[2];
        Span<float> nearer = stackalloc float[2];
        Span<float> further = stackalloc float[2];
        Span<bool> onKnees = stackalloc bool[2];
        var any = false;
        for (var i = 0; i < 2; i++)
        {
            var foot = member.Feet[i];
            var (stays, kneels) = alongFeet[i];
            (hips[i], abouts[i], least[i], most[i], nearer[i], further[i], onKnees[i]) = (default, default, 0f, 0f, 0f, 0f, false);
            if (!(stays > 0f))
                continue;

            var (onKnee, onFoot) = (kneels * stays, (1f - kneels) * stays);
            hips[i] = foot.RestUpper.Pos;
            if (onKnee >= onFoot)
            {
                abouts[i] = foot.RestLower.Pos;
                var thigh = Vector3.Distance(hips[i], abouts[i]);
                if (thigh > 1e-4f && float.IsFinite(thigh))
                    (least[i], most[i], nearer[i], further[i], onKnees[i]) = (thigh, thigh, KneeHolds * Math.Clamp(onKnee, 0f, 1f), KneeHolds * Math.Clamp(onKnee, 0f, 1f), true);
            }
            else
            {
                abouts[i] = foot.RestEnd.Pos;
                var was = Vector3.Distance(hips[i], abouts[i]);
                var bend = MathF.Max(foot.Leg.Was.Bend, 0f);
                var room = MathF.Max(LegSpan(foot, -MathF.Max(bend - StraightMost, 0f)) - was, 0f);
                var grows = Vector3.Distance(hips[i] + asked, abouts[i]) - was;
                var slack = LegGives * (foot.Leg.Thigh + foot.Leg.Piece + foot.Leg.Shin);
                var locked = 1f - DeformMath.SmoothStep(LockedTo, LockedFrom, bend);
                if (was > 1e-4f && float.IsFinite(was + room + grows + bend + slack))
                {
                    // Longer by what the knee has left and the ankle gives, softly; shorter without the knee by what the ankle gives, for as much as the leg is locked.
                    var shorter = locked * Soft(-grows, slack);
                    (least[i], most[i]) = (was - shorter, was + Soft(grows, room + slack));
                    (nearer[i], further[i]) = (Math.Clamp(onFoot, 0f, 1f) * locked, Math.Clamp(onFoot, 0f, 1f));
                    alongLets[i] = (room + slack > 1e-9f ? slack / (room + slack) : 0f, shorter);
                }
            }

            any |= nearer[i] > 0f || further[i] > 0f;
        }

        if (!any)
            return asked;

        // The move nearest the one asked that keeps each hip within that, by as much as its leg holds it: worked out a few times over, as a hip that goes round a knee or a
        // foot goes on a bow and not on a line.
        // The hips answer in the upright plane the stroke goes in, never to a side of it: two straight legs with one foot before the other would send them aside between
        // them, as two knees that are not alike would. So each leg holds the hips back along what of its line lies in that plane. A stroke that goes straight up or down
        // has no such plane, and there the legs hold them along their own lines.
        var aside = Vector3.Cross(asked, up);
        var (askedFar, asideFar) = (asked.Length(), aside.Length());
        var upright = askedFar > 1e-9f && asideFar > 1e-9f ? DeformMath.SmoothStep(UprightFrom, UprightTo, asideFar / askedFar) : 0f;
        aside = upright > 0f ? aside / asideFar : Vector3.Zero;

        var shift = asked;
        Span<Vector3> lines = stackalloc Vector3[2];
        Span<Vector3> ways = stackalloc Vector3[2];
        Span<double> longer = stackalloc double[2];
        Span<double> shares = stackalloc double[2];
        Span<double> holds = stackalloc double[2];
        for (var round = 0; round < 4; round++)
        {
            for (var i = 0; i < 2; i++)
            {
                (lines[i], ways[i], longer[i], shares[i], holds[i]) = (Vector3.Zero, Vector3.Zero, 0.0, 0.0, 1.0);
                if (!(nearer[i] > 0f) && !(further[i] > 0f))
                    continue;

                var now = hips[i] + shift - abouts[i];
                var far = now.Length();
                if (far < 1e-5f || !float.IsFinite(far))
                    return Vector3.Zero;

                // How far the hip would be from there with the hips moved as asked, as it looks from where they are now.
                lines[i] = now / far;
                var would = far - Vector3.Dot(lines[i], shift - asked);
                if (would > most[i])
                    (longer[i], shares[i]) = (would - most[i], further[i]);
                else if (would < least[i])
                    (longer[i], shares[i]) = (would - least[i], nearer[i]);

                // The way the hips are moved back for it, and how much of the leg's own line that is: a leg all but across the plane holds nothing in it.
                var way = lines[i] - aside * (Vector3.Dot(lines[i], aside) * upright);
                var kept = way.Length();
                ways[i] = kept > 1e-5f ? way / kept : lines[i];
                holds[i] = Vector3.Dot(lines[i], ways[i]);
                shares[i] *= DeformMath.SmoothStep(InPlaneFrom, InPlaneFull, (float)holds[i]);
                if (!(holds[i] > 1e-3) || !(shares[i] > 0.0))
                    (longer[i], shares[i], holds[i]) = (0.0, 0.0, 1.0);
            }

            // Each leg takes back its share of what is left of its own once the other has moved the hips: the two ways are not the legs' own lines, so each is measured on
            // the other's line.
            var (across0, across1) = (Vector3.Dot(lines[0], ways[1]) / holds[0], Vector3.Dot(lines[1], ways[0]) / holds[1]);
            var (long0, long1) = (longer[0] / holds[0], longer[1] / holds[1]);
            var (first, second) = (shares[0], shares[1]);
            var (back0, back1) = (0.0, 0.0);
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var both = 1.0 - across0 * across1 * first * second;
                (back0, back1) = both < 1e-6
                    ? (0.5 * long0 * Math.Sign(first), 0.5 * long1 * Math.Sign(second))
                    : (first * (long0 - across0 * second * long1) / both, second * (long1 - across1 * first * long0) / both);

                // A leg on its foot only keeps its hip within what it can do: where the other leg has brought the hip there already, it holds nothing.
                var (drop0, drop1) = (first > 0.0 && !onKnees[0] && back0 * longer[0] < 0.0, second > 0.0 && !onKnees[1] && back1 * longer[1] < 0.0);
                if (!drop0 && !drop1)
                    break;

                if (drop0)
                    first = 0.0;
                if (drop1)
                    second = 0.0;
                (back0, back1) = (0.0, 0.0);
            }

            shift = asked - ways[0] * (float)back0 - ways[1] * (float)back1;
            if (!float.IsFinite(shift.X + shift.Y + shift.Z))
                return Vector3.Zero;
        }

        return shift;
    }

    /// <summary> Works out how each leg that carries the body bends so its foot stays, with the hips moved by so much: by as much as it carries. False when a leg cannot reach
    /// its own foot. </summary>
    private bool AlongLegs(Member member, Vector3 shift)
    {
        for (var i = 0; i < 2; i++)
        {
            var (stays, kneels) = alongFeet[i];
            if (!(stays > 0f))
                continue;

            // The foot is put back whole, turned as it was.
            var foot = member.Feet[i];
            ref var leg = ref alongLegs[i];
            var ankle = foot.RestEnd.Pos + shift * (1f - stays);
            (leg.Toes, leg.Ball, leg.Heel, leg.Out) = (BoneRef.None, ankle, Quaternion.Identity, Quaternion.Identity);

            // What a leg that stands is longer or shorter for it than its knee may make it is the ankle's and the sole's to give: the knee is asked for the rest, along the
            // same line, and the foot is put where it was all the same.
            var to = ankle - (foot.RestUpper.Pos + shift);
            var (far, was) = (to.Length(), Vector3.Distance(foot.RestEnd.Pos, foot.RestUpper.Pos));
            var over = far - was;
            var given = over > 0f ? over * alongLets[i].Longer : -MathF.Min(-over, alongLets[i].Shorter);
            leg.Ankle = far > 1e-5f && float.IsFinite(given) ? ankle - to / far * given : ankle;
            if (!BendLeg(foot, shift, ref leg))
                return false;

            leg.Ankle = ankle;
            if (kneels > 0f)
                KneeStays(foot, shift, ref leg, kneels);
        }

        return true;
    }

    /// <summary> Scratch: a leg worked out to keep its foot (<see cref="KeepFoot"/>). </summary>
    private KissLeg keptLeg;

    /// <summary> A leg whose hip has gone by <paramref name="shift"/> and whose ankle is at <paramref name="from"/> for it reaches for <paramref name="wanted"/> instead, as far as it does: the knee
    /// bends for it, and the foot is put there as it lay. Gives where the ankle ends. <paramref name="based"/>: the leg as it is worked out for <paramref name="from"/>, put where it reaches
    /// nothing further; with none it is left as it is, carried by its hip. </summary>
    private Vector3 KeepFoot(HandState foot, PoseEditor editor, Vector3 shift, Vector3 from, Vector3 wanted, float kneels, KissLeg? based)
    {
        if (!foot.Found || !foot.HasLeg || !float.IsFinite(wanted.X + wanted.Y + wanted.Z))
        {
            if (based is { } leg)
                PutLeg(foot, editor, shift, leg);
            return from;
        }

        bool Reaches(float share)
        {
            var ankle = Vector3.Lerp(from, wanted, share);
            (keptLeg.Toes, keptLeg.Ball, keptLeg.Heel, keptLeg.Out, keptLeg.Ankle) = (BoneRef.None, ankle, Quaternion.Identity, Quaternion.Identity, ankle);
            if (!BendLeg(foot, shift, ref keptLeg))
                return false;

            if (kneels > 0f)
                KneeStays(foot, shift, ref keptLeg, kneels);
            return true;
        }

        // As far toward it as the leg reaches: halved until that is found, as a leg that is near straight reaches no further.
        if (!Reaches(1f))
        {
            var (low, high) = (0f, 1f);
            for (var i = 0; i < 8; i++)
            {
                var middle = 0.5f * (low + high);
                if (Reaches(middle))
                    low = middle;
                else
                    high = middle;
            }

            if (!(low > 0f) || !Reaches(low))
            {
                if (based is { } leg)
                    PutLeg(foot, editor, shift, leg);
                return from;
            }
        }

        PutLeg(foot, editor, shift, keptLeg);
        return keptLeg.Ankle;
    }

    /// <summary> A leg is worked out by its ankle alone, and reaches it with the knee anywhere on a ring round the line from hip to ankle. One on its knee is turned about that
    /// line to where the knee is nearest the place it kneels on, by as much as it is on its knee: hip and ankle stay, and so does the knee where the hips went aside of it. </summary>
    private static void KneeStays(HandState foot, Vector3 shift, ref KissLeg leg, float kneels)
    {
        var hip = foot.RestUpper.Pos + shift;
        var line = leg.Ankle - hip;
        var length = foot.Leg.Thigh + foot.Leg.Piece + foot.Leg.Shin;
        if (line.LengthSquared() < 1e-8f || !(length > 1e-4f))
            return;

        line = Vector3.Normalize(line);
        var (now, kept) = (leg.Knee - hip, foot.RestLower.Pos - hip);
        (now, kept) = (now - line * Vector3.Dot(now, line), kept - line * Vector3.Dot(kept, line));

        // A knee all but on that line has no side to tell.
        var told = DeformMath.SmoothStep(0.02f, 0.08f, MathF.Min(now.Length(), kept.Length()) / length);
        var angle = MathF.Atan2(Vector3.Dot(Vector3.Cross(now, kept), line), Vector3.Dot(now, kept)) * Math.Clamp(kneels, 0f, 1f) * told;
        if (!float.IsFinite(angle) || MathF.Abs(angle) < 1e-7f)
            return;

        var turn = Quaternion.CreateFromAxisAngle(line, Math.Clamp(angle, -0.5f, 0.5f));
        (leg.Thigh, leg.Piece, leg.Shin) = (Quaternion.Normalize(turn * leg.Thigh), Quaternion.Normalize(turn * leg.Piece), Quaternion.Normalize(turn * leg.Shin));
        (leg.Knee, leg.Mid) = (hip + Vector3.Transform(leg.Knee - hip, turn), hip + Vector3.Transform(leg.Mid - hip, turn));
    }

    /// <summary> A leg cannot reach its own foot from where the hips were to go: as much of the move as the legs can follow, so never a frame without the legs, nor one that jumps. </summary>
    private Vector3 AsFarAsLegs(Member member, Vector3 shift)
    {
        var (low, high) = (0f, 1f);
        // A long way, as hips that draw back for a pull-out go: as finely, so what is left of it does not show as steps.
        var halvings = shift.LengthSquared() > 0.05f * 0.05f ? 10 : 6;
        for (var i = 0; i < halvings; i++)
        {
            var middle = 0.5f * (low + high);
            if (AlongLegs(member, shift * middle))
                low = middle;
            else
                high = middle;
        }

        shift *= low;
        return AlongLegs(member, shift) ? shift : Vector3.Zero;
    }

    /// <summary> Hands the pose has on the ground the body is on, and that nothing else has, stay there while the hips go: the arm bends from the shoulder as it has moved, and the hand
    /// lies as it lay. A hand on a thing or on somebody is put where it belongs by what has it, later in the step. <paramref name="weight"/>: by how much of it, 0 to 1. </summary>
    /// <param name="all"> By this much, 0 to 1, every hand that nothing else has stays, wherever it is: on the other one's body as on the ground. For hips that draw back for a
    /// pull-out. </param>
    private static void KeepHands(Member member, PoseEditor editor, Vector3 up, float weight = 1f, float all = 0f)
    {
        if (member.HugWeight > 0f || !(weight > 0f))
            return;

        var (ground, length, grounded) = (float.MaxValue, float.MaxValue, true);
        foreach (var foot in member.Feet)
        {
            if (!foot.Found || !foot.HasLeg)
            {
                grounded = false;
                break;
            }

            // The ground is where the knees or the feet are; under a leg that hangs in the air, it is where the body's animation stands.
            Carries(foot, up, out var kneels);
            var level = MathF.Min(Vector3.Dot(foot.RestLower.Pos, up), Vector3.Dot(foot.RestEnd.Pos, up));
            ground = MathF.Min(ground, level * (1f - InAir(foot, up, kneels)));
            length = MathF.Min(length, foot.Leg.Thigh + foot.Leg.Piece + foot.Leg.Shin);
        }

        grounded &= length > 1e-4f && float.IsFinite(ground);
        all = float.IsFinite(all) ? Math.Clamp(all, 0f, 1f) : 0f;
        if (!grounded && !(all > 0f))
            return;

        foreach (var hand in member.Hands)
        {
            if (!FreeHand(hand))
                continue;

            var (shoulder, wrist) = (hand.RestUpper.Pos, hand.RestEnd.Pos);
            var arm = Vector3.Distance(shoulder, hand.RestLower.Pos) + Vector3.Distance(hand.RestLower.Pos, wrist);
            if (!(arm > 1e-4f))
                continue;

            var stays = grounded
                ? (1f - DeformMath.SmoothStep(PlantedWithin, PlantedNoMore, MathF.Abs(Vector3.Dot(wrist, up) - ground) / length))
                  * DeformMath.SmoothStep(PropsFrom, PropsFull, Vector3.Dot(shoulder - wrist, up) / arm)
                : 0f;
            stays = MathF.Max(stays, all) * MathF.Min(weight, 1f);
            if (stays > 0f)
                HandBack(hand, editor, hand.RestEnd, stays);
        }
    }

    /// <summary> A hand that nothing has: the pose alone says where it is. </summary>
    private static bool FreeHand(HandState hand)
        => hand.Standard && hand.Found && hand.Act == null && hand.Asked == null && hand.Partner == null && hand.Wanted == null && hand.Spot == null && hand.WantedSpot == null && !(hand.Weight > 0f);

    /// <summary> Puts a hand back where it lay, as it lay, by so much, 0 to 1, after its body has carried the arm off: the arm bends for it. </summary>
    private static void HandBack(HandState hand, PoseEditor editor, in Xform lay, float stays)
    {
        if (!editor.TryGet(hand.Upper, out var upper) || !editor.TryGet(hand.Lower, out var lower) || !editor.TryGet(hand.End, out var end))
            return;

        var target = end.Pos + (lay.Pos - end.Pos) * stays;
        if (Vector3.DistanceSquared(target, end.Pos) < 1e-12f)
            return;

        if (!ArmTo(upper.Pos, lower.Pos, end.Pos, target, out var elbow, out var at))
            return;

        var (wasUpper, nowUpper, wasFore, nowFore) = (lower.Pos - upper.Pos, elbow - upper.Pos, end.Pos - lower.Pos, at - elbow);
        if (wasUpper.LengthSquared() < 1e-10f || nowUpper.LengthSquared() < 1e-10f || wasFore.LengthSquared() < 1e-10f || nowFore.LengthSquared() < 1e-10f
            || !float.IsFinite(elbow.X + elbow.Y + elbow.Z + at.X + at.Y + at.Z))
            return;

        var turnUpper = DeformMath.FromToExact(Vector3.Normalize(wasUpper), Vector3.Normalize(nowUpper));
        var turnFore = DeformMath.FromToExact(Vector3.Normalize(wasFore), Vector3.Normalize(nowFore));
        editor.MoveSubtree(hand.Upper, upper.Pos, upper.Pos, turnUpper, includeSelf: false, exclude: hand.Lower);
        editor.Set(hand.Upper, new Xform(upper.Pos, Quaternion.Normalize(turnUpper * upper.Rot), upper.Scale));
        editor.MoveSubtree(hand.Lower, lower.Pos, elbow, turnFore, includeSelf: false, exclude: hand.End);
        editor.Set(hand.Lower, new Xform(elbow, Quaternion.Normalize(turnFore * lower.Rot), lower.Scale));

        // The hand lies as the pose had it, not as the back has turned it.
        var lies = Quaternion.Slerp(Quaternion.Identity, Quaternion.Normalize(lay.Rot * Quaternion.Conjugate(end.Rot)), stays);
        editor.MoveSubtree(hand.End, end.Pos, at, lies, includeSelf: true, exclude: BoneRef.None);
    }

    /// <summary> Where the elbow and the wrist of an arm go for its hand to be at <paramref name="target"/> again after its body has carried the whole arm off. The elbow keeps the
    /// side the pose has it on, which for an arm near straight no line to the hand's place can tell. An arm bends more for it as arms do. It is straightened no further than a
    /// leg is, softly, as the last of an elbow's way is a snap as well. And one the pose has locked keeps its length and turns from the shoulder, its hand ending a little short
    /// of the place or past it. False where the arm is not one to bend. </summary>
    private static bool ArmTo(Vector3 shoulder, Vector3 elbowWas, Vector3 wristWas, Vector3 target, out Vector3 elbow, out Vector3 wrist)
    {
        (elbow, wrist) = (elbowWas, wristWas);
        var (upper, fore) = (Vector3.Distance(shoulder, elbowWas), Vector3.Distance(elbowWas, wristWas));
        var to = target - shoulder;
        var (wanted, was) = (to.Length(), Vector3.Distance(shoulder, wristWas));
        if (!(upper > 1e-5f) || !(fore > 1e-5f) || !(wanted > 1e-5f) || !(was > 1e-5f) || !float.IsFinite(wanted + was))
            return false;

        // How far the elbow is bent, in radians: none for an arm stretched out.
        var bend = MathF.Acos(Math.Clamp(Vector3.Dot(elbowWas - shoulder, wristWas - elbowWas) / (upper * fore), -1f, 1f));
        var straightest = MathF.Sqrt(MathF.Max(upper * upper + fore * fore + 2f * upper * fore * MathF.Cos(MathF.Min(bend, StraightMost)), 0f));
        var grows = wanted - was;
        var far = grows > 0f
            ? was + Soft(grows, MathF.Max(straightest - was, 0f))
            : was + grows * DeformMath.SmoothStep(LockedTo, LockedFrom, bend);
        far = Math.Clamp(far, MathF.Abs(upper - fore) + 1e-5f, upper + fore);

        var line = to / wanted;
        var along = (upper * upper - fore * fore + far * far) / (2f * far);
        var outward = MathF.Sqrt(MathF.Max(upper * upper - along * along, 0f));

        // The side the pose has the elbow on, off the arm's own line from shoulder to wrist, carried round to the line the wrist is on now.
        var own = (wristWas - shoulder) / was;
        var side = elbowWas - shoulder;
        side -= own * Vector3.Dot(side, own);
        side = Vector3.Transform(side, DeformMath.FromToExact(own, line));
        side -= line * Vector3.Dot(side, line);
        side = side.LengthSquared() > 1e-12f ? Vector3.Normalize(side) : ReachSolver.Side(shoulder, elbowWas, line, out _);

        (elbow, wrist) = (shoulder + line * along + side * outward, shoulder + line * far);
        return float.IsFinite(elbow.X + elbow.Y + elbow.Z + wrist.X + wrist.Y + wrist.Z);
    }

    /// <summary> The back and the shoulders are still behind the hips by <paramref name="off"/>, in the body's own space. Across the spine the back leans that way from its lowest
    /// bone, never further than <see cref="AlongBackTurn"/> degrees and softly toward that. Along the spine nothing can lean, as with a body bent over or lying that is pushed along
    /// it: there the back takes it up in its own length, each bone above the lowest its share. So the shoulders are where the hips were a moment earlier and never off to a side of
    /// that: an arm that reaches what its hand is on with the hips as the animation has them, and with the hips where they have gone, reaches it all the way between. </summary>
    private static void BackBehind(PoseEditor editor, Vector3 off)
    {
        if (off.LengthSquared() < 1e-12f)
            return;

        var bone = editor.Find("j_sebo_a");
        var (middle, upper, neck) = (editor.Find("j_sebo_b"), editor.Find("j_sebo_c"), editor.Find("j_kubi"));
        var end = neck.Valid ? neck : upper.Valid ? upper : middle;
        if (!bone.Valid || !end.Valid || !editor.TryGet(bone, out var at) || !editor.TryGet(end, out var top))
            return;

        var line = top.Pos - at.Pos;
        var length = line.Length();
        if (length < 1e-4f)
            return;

        line /= length;
        var along = Vector3.Dot(off, line);
        var across = off - line * along;
        var aside = across.Length();
        if (aside >= 1e-7f)
        {
            var angle = Soft(aside / length, AlongBackTurn * DeformMath.RadiansPerDegree);
            var axis = Vector3.Cross(line, across / aside);
            if (angle >= 1e-6f && axis.LengthSquared() >= 1e-8f)
            {
                var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle);
                editor.MoveSubtree(bone, at.Pos, at.Pos, turn, includeSelf: true, exclude: BoneRef.None);
                line = Vector3.Transform(line, turn);
            }
        }

        var gives = MathF.Sign(along) * Soft(MathF.Abs(along), AlongBackGives);
        if (MathF.Abs(gives) < 1e-7f || !float.IsFinite(gives))
            return;

        // Each bone of the back above the lowest goes its share and takes all that is on it along: the highest, with the shoulders on it, has gone all of it.
        if (!middle.Valid && !upper.Valid)
            middle = end;

        var step = line * (gives / ((middle.Valid ? 1 : 0) + (upper.Valid ? 1 : 0)));
        if (middle.Valid && editor.TryGet(middle, out var low))
            editor.MoveSubtree(middle, low.Pos, low.Pos + step, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
        if (upper.Valid && editor.TryGet(upper, out var high))
            editor.MoveSubtree(upper, high.Pos, high.Pos + step, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
    }

    /// <summary> The head is still behind the shoulders by <paramref name="off"/>, in the body's own space: the neck turns for it about itself, with the head on it. Behind across the
    /// neck's own line, the head leans that way. Behind along that line nothing can lean: there it nods about the body's <paramref name="side"/>, back while the shoulders are ahead
    /// of it toward the crown, as a head does that is pushed from below. Never further than <see cref="AlongHeadTurn"/> degrees either way, and softly toward that. </summary>
    private static void HeadBehind(PoseEditor editor, Vector3 off, Vector3 side)
    {
        if (off.LengthSquared() < 1e-12f)
            return;

        var (bone, end) = (editor.Find("j_kubi"), editor.Find("j_kao"));
        if (!bone.Valid || !end.Valid || !editor.TryGet(bone, out var at) || !editor.TryGet(end, out var top))
            return;

        var line = top.Pos - at.Pos;
        var length = line.Length();
        if (length < 1e-4f)
            return;

        line /= length;
        var (reach, limit) = (MathF.Max(length, HeadLever), AlongHeadTurn * DeformMath.RadiansPerDegree);
        var along = Vector3.Dot(off, line);
        var across = off - line * along;
        var aside = across.Length();
        var turn = Quaternion.Identity;
        var turns = false;
        if (aside >= 1e-7f)
        {
            var angle = Soft(aside / reach, limit);
            var axis = Vector3.Cross(line, across / aside);
            if (angle >= 1e-6f && axis.LengthSquared() >= 1e-8f)
                (turn, turns) = (Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle), true);
        }

        var nod = Soft(MathF.Abs(along) * HeadNods / reach, limit);
        if (nod >= 1e-6f && side.LengthSquared() >= 1e-8f && float.IsFinite(side.X + side.Y + side.Z))
            (turn, turns) = (Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.Normalize(side), MathF.Sign(along) * nod) * turn), true);

        if (turns)
            editor.MoveSubtree(bone, at.Pos, at.Pos, turn, includeSelf: true, exclude: BoneRef.None);
    }
}
