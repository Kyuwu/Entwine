using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class Member
{
    /// <summary> Who this character is to kiss this frame, and who it kisses. </summary>
    public Member? KissWanted, KissPartner;

    /// <summary> How far the kiss has come, 0 to 1, and how fast that changes. </summary>
    public float KissWeight, KissVelocity;

    /// <summary> How much of the kiss's face shows, 0 to 1: lips out, as the lips come near; how much of it the heads asked for last, and how fast it changes. </summary>
    public float KissFace, KissFaceWanted, KissFaceVelocity;

    /// <summary> How far its eyes are shut for the kiss, 0 to 1, and how fast that changes. They shut once the kiss is well on its way and stay shut,
    /// however near the lips get: a head that cannot reach, or one that moves, leaves no eye half open. </summary>
    public float KissEyes, KissEyesVelocity;

    /// <summary> Its eyes are to be shut, as the kiss stood when the heads were last moved. </summary>
    public bool KissEyesWanted;

    /// <summary> Set by the host, from the game's main thread: the game's own shut-eyes face has these eyes shut (see <see cref="ShutEyesFace"/>), so the kiss leaves the lids to it. </summary>
    public volatile bool EyesShutByFace;

    /// <summary> How much of the kiss's shut eyes the lid bones still do, 0 to 1: the game's face takes over from them softly, and gives them back the same way. </summary>
    public float KissEyesBones = 1f;

    /// <summary> How far apart the two mouths were last, in metres; -1 while not kissing. </summary>
    public float KissGap = -1f;

    /// <summary> How far the kiss is on the way to its end, 0 to 1. </summary>
    public float KissEnding;

    /// <summary> The kiss was let go of and is on its way out. It comes back only when the two stand for it as two who begin one,
    /// not by swaying back over the line it ended at. </summary>
    public bool KissLetGo;

    /// <summary> It was let go of because the two bodies no longer got there, though they stood close enough. </summary>
    public bool KissStrained;

    /// <summary> It was let go of because one of the two walked off, hopped, sat or lay down: the back is up again sooner than from a kiss that ends by itself. </summary>
    public bool KissLeaves;

    /// <summary> For the first of two who kiss: how much higher the other's chest is, as it has been for the last while, and the step that was last looked at in. </summary>
    public float KissHigh;
    public long KissHighStep = -1;

    /// <summary> Why there is no kiss with the nearest other that has it on, how near that one is and who it is; the reason of the step before, for how long, and the one the log was told. </summary>
    public KissMiss KissMissed, KissMissWas, KissMissedSaid;
    public float KissMissedAt = float.MaxValue, KissMissedFor;
    public Member? KissMissedOf;

    /// <summary> How long it has kissed, in seconds: the heads move a little by it. </summary>
    public float KissClock;

    /// <summary> How far its chest's real skin is before its chest bone, in metres, for a hug: as taken up softly, and as last looked for, and how long ago; 0 with none measured. </summary>
    public float HugDepth, HugDepthSeen, HugDepthAge;

    /// <summary> Ends its kiss at once, and forgets what its head, back and legs did for it. </summary>
    public void ResetKiss()
    {
        KissWanted = KissPartner = KissBendWith = KissMissedOf = null;
        (KissWeight, KissVelocity, KissEyes, KissEyesVelocity, KissEyesWanted) = (0f, 0f, 0f, 0f, false);
        (KissFace, KissFaceWanted, KissFaceVelocity) = (0f, 0f, 0f);
        (KissGap, KissEnding, KissLetGo, KissStrained, KissLeaves, KissClock) = (-1f, 0f, false, false, false, 0f);
        (KissMissed, KissMissWas, KissMissedSaid, KissMissedAt, KissMissedFor) = (KissMiss.None, KissMiss.None, KissMiss.None, float.MaxValue, 0f);
        (KissLift, KissLiftVelocity, KissLiftWanted, KissUp, KissLiftFull, KissLiftWas) = (0f, 0f, 0f, 0f, 0f, 0f);
        (KissShift, KissLegsTo, KissKnees, KissJoined, KissShown) = (Vector3.Zero, Vector3.Zero, Vector2.Zero, 0f, 0f);
        (KissBends, KissAnswer, KissOff, KissOffAge, KissWay) = (default, default, default, 0f, Vector3.Zero);
        (KissBent, KissHeadBent, KissBentWay, KissBentIn) = (default, default, Vector3.Zero, Vector3.Zero);
        (KissLeft, KissStrain, KissAway, KissMouthWent, KissBackCame, KissApartPace) = (0f, 0f, 0f, Vector3.Zero, 0f, 0f);
        KissBendStep = KissMouthStep = KissHeadStep = KissApartStep = KissHighStep = KissFacingStep = -1;
    }
}

/// <summary> What keeps two who both have kisses on from kissing. </summary>
internal enum KissMiss : byte
{
    None,

    /// <summary> They stand too far from each other. </summary>
    Apart,

    /// <summary> One stands beside or behind the other, or a head looks away. </summary>
    Turned,

    /// <summary> One of them lies, or hangs over: a kiss is for two who are up. </summary>
    Lying,

    /// <summary> Something else is in or on one of the mouths. </summary>
    Busy,

    /// <summary> Their lips do not meet whatever both bodies do. </summary>
    High,
}

/// <summary> The kiss: two who both have it on and stand close, face to face, lean in until their lips meet, tilt their heads and shut their eyes. It goes with a hug. </summary>
internal sealed partial class LinkEngine
{
    /// <summary> How long a kiss takes to come and to go, in seconds; how much longer where one of the two bows deep for it; and how long to go once one of them leaves. </summary>
    public const float KissTime = 1.0f, KissTimeDeep = 0.5f, KissTimeLeaves = 0.5f;

    /// <summary> How far a head turns aside to the other and tilts over at the most, and how far a neck and a head go for what is left once both are bent (see
    /// <see cref="KissSolve"/>), in degrees. </summary>
    public const float KissTurnMost = 30f, KissTilt = 20f, KissLastMost = 18f;

    /// <summary> How far apart two mouths may stay with all that both bodies do for it, in metres on a face of usual size: for a kiss to begin, and for it to go on.
    /// Further than that nobody bows for it. </summary>
    public const float KissLeftBegins = 0.015f, KissLeftKeeps = 0.05f;

    /// <summary> And how far past what a body does at the most it may have to bend for it, in degrees. </summary>
    public const float KissStrainBegins = 4f, KissStrainKeeps = 12f;

    /// <summary> How long two have to stand for a kiss again whose bodies only just got there, and how long two whose bodies do not get there are not asked again, in seconds. </summary>
    private const float KissAgain = 1.2f, KissAsksAgain = 0.25f;

    /// <summary> How well two heads have to face each other for a kiss to begin, and for it to go on (see <see cref="Heads"/>): backs do not bow for a head that looks away. </summary>
    private const float KissFacesBegins = 0.5f, KissFacesKeeps = 0.05f;

    /// <summary> How near two chests have to be along the ground for a kiss with no hug, in metres on bodies of usual size: nearer than for a hug, so the bodies stay upright and
    /// the heads do it. Chests that stand out far may be so much further apart than they touch; two who sit or kneel, with their legs between them, so many times as far. </summary>
    public const float KissDistance = 0.4f, KissPastTouch = 0.05f, KissSitting = 1.5f;

    /// <summary> How upright two bodies have to be for a kiss, to begin it and to go on (a cosine): the whole of it is worked out between two who are up, not for two who lie. </summary>
    private const float KissUpBegins = 0.5f, KissUpKeeps = 0.35f;

    /// <summary> How long a back is from its lowest bone to the neck on a body of usual size, in metres: how big a body is, whatever its race and height. </summary>
    private const float KissBackLong = 0.355f;

    /// <summary> While they kiss the heads move a little: how far the tilt sways, in degrees, and how far the lips press to and fro, in metres on a face of usual size; and how often, in turns a second. </summary>
    public const float KissSway = 5f, KissPress = 0.008f, KissSwayHertz = 0.23f, KissPressHertz = 0.31f;

    /// <summary> On a face of usual size, in metres: how far apart the lips' bones stay, which lie half to one centimetre behind the lips' own skin, so that the lips press a little and do not
    /// go into each other; and between which two distances apart the kiss's face comes on. </summary>
    internal const float KissLips = 0.014f;
    private const float KissFaceNear = 0.04f, KissFaceFar = 0.13f;

    /// <summary> How far a kiss has come when the eyes shut, and how far it has gone when they open again; how far apart two mouths may be for it, in
    /// metres on a face of usual size; how long the lids take to shut and to open, and the lips to go out and back, in seconds. </summary>
    private const float KissEyesAt = 0.25f, KissEyesUntil = 0.2f, KissEyesFar = 0.25f, KissEyesShut = 0.16f, KissEyesOpen = 0.3f, KissFaceTime = 0.18f;

    /// <summary> How far apart in height two mouths come together by necks alone, in metres on a face of usual size: the legs go for the rest (see <see cref="LiftForKisses"/>). </summary>
    private const float KissRise = 0.045f;

    /// <summary> Where the mouth is when the body has no lip bones to tell: below the eyes' height and in front of the head bone, in the model's own measure. </summary>
    private const float MouthAbove = 0.02f, MouthInFront = 0.085f;

    private static readonly string[] LipBones = ["j_f_ulip_01_l", "j_f_ulip_01_r", "j_f_dlip_01_l", "j_f_dlip_01_r"];

    private readonly Dictionary<(int, int), (float Seconds, long Step)> kissesNear = new();
    private readonly List<(float Score, Member A, Member B)> kissPairs = new();

    /// <summary> Every hand of a setup is switched off, which switches all of its touch off: the card's own switch. </summary>
    internal static bool TouchOff(CharacterSetup setup) => setup.Hands is { Count: > 0 } hands && hands.TrueForAll(static hand => hand is not { Enabled: true });

    /// <summary> A character kisses, and may be kissed: it has kisses on, its touch is not switched off, and its body is not one that takes part in hands and hugs only. </summary>
    internal static bool Kisses(Member member) => member.Setup.Kiss && !member.NoAdult && !TouchOff(member.Setup);

    /// <summary> The same for hugs. </summary>
    private static bool HugsOn(Member member) => member.Setup.Hugs && !TouchOff(member.Setup);

    /// <summary> Decides who kisses whom: two who both have kisses on, placed as for a hug, for a moment. </summary>
    private void PairKisses(List<Member> members, bool allowed, float dt)
    {
        var any = false;
        foreach (var member in members)
        {
            // A body that turns out to be one kept out of it ends a kiss in the same step, for both.
            if (member.NoAdult && (member.KissPartner != null || member.KissWeight > 0f || member.KissFace > 0f || member.KissEyes > 0f))
            {
                if (member.KissPartner is { } other && ReferenceEquals(other.KissPartner, member))
                    other.ResetKiss();
                member.ResetKiss();
            }

            member.KissWanted = null;
            (member.KissMissWas, member.KissMissed, member.KissMissedAt, member.KissMissedOf) = (member.KissMissed, KissMiss.None, float.MaxValue, null);
            any |= member.KissPartner != null || member.KissWeight > 0f || member.KissEyes > 0f || member.KissFace > 0f || member.Setup.Kiss;
        }

        if (!any)
            return;

        if (allowed)
        {
            kissPairs.Clear();
            WaitForKisses(members, dt);
            for (var i = 0; i < members.Count; i++)
            {
                var a = members[i];
                if (!Kisses(a) || a.Emoting || !Chest(a, out var chestA, out var frontA, out _, out _))
                    continue;

                for (var j = i + 1; j < members.Count; j++)
                {
                    var b = members[j];
                    if (!Kisses(b) || b.Emoting || !MayLink(a, b) || !Chest(b, out var chestB, out var frontB, out _, out _))
                        continue;

                    // One that was let go of is held to what begins a kiss; one that goes on, to the looser lines that keep it.
                    var kissing = ReferenceEquals(a.KissPartner, b) && ReferenceEquals(b.KissPartner, a);

                    // Nobody steps in between two who kiss: only asking for it would bend them for the wrong mouth.
                    if (!kissing && (InKiss(a) || InKiss(b)))
                        continue;

                    var keeps = kissing && !a.KissLetGo;

                    // In a hug the chests come together by themselves; without one the two have to stand nearer, however tall each is.
                    var held = ReferenceEquals(a.HugPartner, b) && ReferenceEquals(b.HugPartner, a);
                    var hugged = held && MathF.Min(a.HugWeight, b.HugWeight) > 0.3f;
                    var miss = MissesKiss(a, b, chestA, chestB, keeps, hugged, dt, out var distance, out var close);
                    var stands = miss is KissMiss.None or KissMiss.Apart;

                    // One who walks off, sits or lies down is let go of at once: nobody leans after them. A small step that stays near is no leaving.
                    if (kissing && (WalksOff(a, b, dt), Sinks(a, b, chestB.Y - chestA.Y, dt)) is var (walks, sinks) && (walks || sinks))
                    {
                        a.KissLeaves = b.KissLeaves = a.KissLeaves || sinks || miss != KissMiss.None;
                        stands = keeps = a.KissStrained = b.KissStrained = false;
                    }

                    // Their hug is only coming back (one was not drawn for a moment): the kiss waits for it and is not let go of for good.
                    var hugComing = stands && !close && keeps && held && ReferenceEquals(a.HugWanted, b) && ReferenceEquals(b.HugWanted, a);
                    stands &= close;
                    if (stands && !(FacesFor(a, b) > (keeps ? KissFacesKeeps : KissFacesBegins)))
                        (stands, miss) = (false, KissMiss.Turned);
                    if (stands && (MouthBusy(a, members) || MouthBusy(b, members)))
                        (stands, miss) = (false, KissMiss.Busy);

                    // Two who were just told no are not asked again at once: it is a whole kiss worked out, each step, for nothing.
                    var key = a.Id < b.Id ? (a.Id, b.Id) : (b.Id, a.Id);
                    var stood = kissesNear.TryGetValue(key, out var near) && near.Step == stepCount - 1 ? near.Seconds : 0f;
                    if (stands && !kissing && stood < 0f)
                    {
                        kissesNear[key] = (MathF.Min(stood + dt, 0f), stepCount);
                        MissedBy(a, b, KissMiss.High, distance);
                        continue;
                    }

                    // Lips that do not meet whatever both bodies do: then nobody bows over for it.
                    var placed = stands;
                    stands = stands && BendsStand(a, b, keeps, dt);
                    if (placed && !stands && !kissing)
                        (kissesNear[key], miss) = ((-KissAsksAgain, stepCount), KissMiss.High);

                    if (!stands)
                    {
                        MissedBy(a, b, miss, distance);
                        if (kissing && !hugComing)
                        {
                            // Bodies that only just get there would let go and take it up again all the time: those stand for it a good while first.
                            if (keeps)
                                a.KissStrained = b.KissStrained = placed;
                            a.KissLetGo = b.KissLetGo = true;
                        }

                        continue;
                    }

                    // One that begins, or that was let go of, has to be stood for a while first.
                    if (!keeps)
                    {
                        var seconds = near.Step == stepCount - 1 ? MathF.Max(stood, 0f) + dt : 0f;
                        kissesNear[key] = (seconds, stepCount);
                        if (seconds < (kissing && a.KissStrained ? KissAgain : TakeAfter))
                            continue;
                    }

                    if (kissing)
                        a.KissLetGo = b.KissLetGo = a.KissLeaves = b.KissLeaves = false;

                    kissPairs.Add((kissing ? distance * 0.5f : distance, a, b));
                }
            }

            kissPairs.Sort(static (x, y) => x.Score.CompareTo(y.Score));
            foreach (var (_, a, b) in kissPairs)
            {
                if (a.KissWanted == null && b.KissWanted == null)
                    (a.KissWanted, b.KissWanted) = (b, a);
            }

            if (kissesNear.Count > 32)
                kissesNear.Clear();
        }

        foreach (var member in members)
            SayKissMissed(member, dt);

        foreach (var member in members)
        {
            if (!ReferenceEquals(member.KissPartner, member.KissWanted) && (member.KissWeight <= GoneAt || member.KissPartner == null))
            {
                if (member.KissWanted != null)
                    Note?.Invoke($"{member.Label} kisses {member.KissWanted.Label}");
                else if (member.KissPartner != null)
                    Note?.Invoke($"{member.Label} ends the kiss with {member.KissPartner.Label}");

                member.KissPartner = member.KissWanted;
                member.KissWeight = member.KissVelocity = member.KissEnding = 0f;
                member.KissGap = -1f;
                member.KissShown = 0f;
                member.KissFacingSaid = false;
                (member.KissLetGo, member.KissStrained, member.KissLeaves, member.KissAway) = (false, false, false, 0f);
                member.KissApartStep = member.KissHighStep = -1;
                (member.KissBent, member.KissHeadBent, member.KissBentWay, member.KissBentIn, member.KissBackCame) = (default, default, default, default, 0f);
            }

            // While the other is waited for the kiss stays as far as it had come.
            var other = member.KissPartner;
            var both = other != null && ReferenceEquals(member.KissWanted, other) && ReferenceEquals(other.KissPartner, member);
            var want = both ? 1f : 0f;
            if (both && !(member.Ready && other!.Ready))
                member.KissVelocity = 0f;
            else
                member.KissWeight = other == null ? 0f : DeformMath.Ease(member.KissWeight, want, ref member.KissVelocity, dt, KissTimeFor(member, other));
            if (!float.IsFinite(member.KissWeight) || (want <= 0f && member.KissWeight < 1e-3f))
                member.KissWeight = member.KissVelocity = 0f;
            member.KissClock = member.KissWeight > 0f ? member.KissClock + dt : 0f;
            member.KissEnding = other == null ? 0f : Ending(member.KissEnding, !ReferenceEquals(member.KissWanted, other), dt);

            // The lips and the eyes go by themselves: as the kiss stood a frame ago, and back softly however it ended.
            member.KissFace = DeformMath.Ease(member.KissFace, member.KissFaceWanted, ref member.KissFaceVelocity, dt, KissFaceTime);
            if (!float.IsFinite(member.KissFace) || (member.KissFaceWanted <= 0f && member.KissFace < 1e-3f))
                member.KissFace = member.KissFaceVelocity = 0f;
            member.KissFaceWanted = 0f;

            var shut = member.KissEyesWanted && other != null && member.KissWeight > 0f ? 1f : 0f;
            member.KissEyesWanted = false;
            member.KissEyes = DeformMath.Ease(member.KissEyes, shut, ref member.KissEyesVelocity, dt, shut > member.KissEyes ? KissEyesShut : KissEyesOpen);
            if (!float.IsFinite(member.KissEyes) || (shut <= 0f && member.KissEyes < 1e-3f))
                member.KissEyes = member.KissEyesVelocity = 0f;

            // A quarter second each way, so neither the game's face coming on nor its going shows a jump of the lids.
            member.KissEyesBones = Math.Clamp(member.KissEyesBones + (member.EyesShutByFace ? -dt : dt) / 0.25f, 0f, 1f);
        }
    }

    /// <summary> Whether two stand placed for a kiss, and if not, what is in the way: near enough along the ground for their size (<paramref name="close"/>; further only in a hug), upright, each
    /// before the other and turned to it. How far their mouths are apart in height does not count here: whether that can be bridged is worked out after. </summary>
    private KissMiss MissesKiss(Member a, Member b, Vector3 chestA, Vector3 chestB, bool keeps, bool hugged, float dt, out float distance, out bool close)
    {
        (distance, close) = (float.MaxValue, false);
        if (a.Editor is not { } ea || b.Editor is not { } eb)
            return KissMiss.Apart;

        // Two big ones touch where two of usual size are an arm apart; small ones need not come any nearer than those.
        var size = MathF.Max(0.5f * (KissSize(ea) + KissSize(eb)), 1f);
        if (LegsBetween(a, ea) && LegsBetween(b, eb))
            size *= KissSitting;
        var way = chestB - chestA;
        way.Y = 0f;
        distance = way.Length();
        var stay = keeps ? StayFactor : 1f;
        if (distance >= HugDistance * size * stay)
            return KissMiss.Apart;

        if (MathF.Min(KissUpright(a, ea), KissUpright(b, eb)) < (keeps ? KissUpKeeps : KissUpBegins))
            return KissMiss.Lying;
        if (!PlacedForHug(Vector3.Zero, ChestFront(ea), way / size, ChestFront(eb), keeps, out _, out _))
            return KissMiss.Turned;

        close = hugged || distance < KissDistance * size * stay;
        if (close)
            return KissMiss.None;

        // Large chests touch before two are as near as that.
        MeasureKissRounds(a, ea, dt);
        MeasureKissRounds(b, eb, dt);
        close = distance < (ChestStands(a, ea, way) + ChestStands(b, eb, -way) + KissPastTouch * size) * stay;
        return close ? KissMiss.None : KissMiss.Apart;
    }

    /// <summary> How big a body is against a usual one, by how long its back is: each race and height has its own bones. </summary>
    private static float KissSize(PoseEditor editor)
    {
        var (sum, was) = (0f, (Vector3?)null);
        foreach (var name in (ReadOnlySpan<string>)["j_sebo_a", "j_sebo_b", "j_sebo_c", "j_kubi"])
        {
            if (!BodyFrame.At(editor, name, out var at))
                continue;
            sum += was is { } last ? Vector3.Distance(last, at) : 0f;
            was = at;
        }

        return Math.Clamp(sum * editor.WorldPerModel / KissBackLong, 0.4f, 2.5f);
    }

    /// <summary> How upright a body is by itself, without what its hips do for its hands on things: 1 standing, 0 lying. </summary>
    private static float KissUpright(Member member, PoseEditor editor)
        => Vector3.Transform(Vector3.Normalize(editor.DirectionToWorld(BodyFrame.Of(editor).Up)), Quaternion.Conjugate(member.StanceTurn)).Y;

    /// <summary> True for one whose legs do not stand under it: it sits or kneels, and its knees keep the other off. </summary>
    private static bool LegsBetween(Member member, PoseEditor editor)
    {
        var up = editor.DirectionToModel(Vector3.UnitY);
        foreach (var foot in member.Feet)
        {
            var length = foot.Leg.Thigh + foot.Leg.Piece + foot.Leg.Shin;
            if (foot.Found && foot.HasLeg && length > 1e-4f && -Vector3.Dot(foot.RestEnd.Pos - foot.RestUpper.Pos, up) < 0.72f * length)
                return true;
        }

        return false;
    }

    /// <summary> How far a body's chest stands out before its chest bone toward the other of a kiss, in metres; 0 while that is not known. </summary>
    private static float ChestStands(Member member, PoseEditor editor, Vector3 way)
    {
        if (member.KissRoundCount != KissRounds.Length || !ChestBone(editor, out var chest) || LevelWay(way) is var ahead && ahead == Vector3.Zero)
            return 0f;

        var (most, turned) = (0f, Quaternion.Normalize(chest.Rot));
        for (var i = 0; i < member.KissRoundCount; i++)
            most = MathF.Max(most, Vector3.Dot(editor.DirectionToWorld(Vector3.Transform(member.KissRoundAt[i], turned)) * editor.WorldPerModel, ahead) + member.KissRoundSize[i]);
        return most;
    }

    /// <summary> True while a mouth has something else in or on it: a plug, or a hand that is held there. </summary>
    private static bool MouthBusy(Member member, List<Member> members)
    {
        if (MouthShown(member) > 0.05f)
            return true;

        foreach (var other in members)
        {
            foreach (var plug in other.Plugs)
            {
                if (!plug.IsTongue && plug.Weight > 0.05f && plug.Target is { } socket && ReferenceEquals(socket.Owner, member) && InThroat(socket))
                    return true;
            }

            foreach (var hand in other.Hands)
            {
                if (hand.Act is { Kind: ActKind.Hold, Phase: not ActPhase.Return, Spot: { Setup.Template: PartTemplates.Lips } lips } && ReferenceEquals(lips.Owner, member))
                    return true;
            }
        }

        return false;
    }

    /// <summary> Keeps why two near each other do not kiss, of the nearest there is for each. </summary>
    private static void MissedBy(Member a, Member b, KissMiss miss, float distance)
    {
        if (miss == KissMiss.None || distance > KissMissedNear)
            return;
        if (distance < a.KissMissedAt)
            (a.KissMissed, a.KissMissedAt, a.KissMissedOf) = (miss, distance, b);
        if (distance < b.KissMissedAt)
            (b.KissMissed, b.KissMissedAt, b.KissMissedOf) = (miss, distance, a);
    }

    /// <summary> How near somebody with kisses on has to be for the tile and the log to say why there is no kiss, in metres; and how long it is so before the log is told, in seconds. </summary>
    private const float KissMissedNear = 1.2f, KissMissedSays = 1.5f;

    /// <summary> Once somebody has stood for a kiss that does not come for a while, the log says why: from there a report can be traced to its rule. </summary>
    private void SayKissMissed(Member member, float dt)
    {
        member.KissMissedFor = member.KissMissed != KissMiss.None && member.KissMissed == member.KissMissWas ? member.KissMissedFor + dt : 0f;
        if (member.KissMissedFor < KissMissedSays || member.KissMissedSaid == member.KissMissed || member.KissMissedOf is not { } other || member.Id > other.Id)
            return;

        member.KissMissedSaid = member.KissMissed;
        var lips = member.KissMissed == KissMiss.High && member.KissLeft < 10f ? FormattableString.Invariant($"; at their best the lips stay {member.KissLeft * 100f:F1} cm apart, with a body {member.KissStrain:F0} degrees past what it does") : string.Empty;
        Note?.Invoke(FormattableString.Invariant($"{member.Label} and {other.Label} do not kiss: {MissWords(member.KissMissed)} ({member.KissMissedAt * 100f:F0} cm apart along the ground{lips})"));
    }

    /// <summary> What is in the way of a kiss, in a few words. </summary>
    internal static string MissWords(KissMiss miss) => miss switch
    {
        KissMiss.Apart => "too far apart",
        KissMiss.Turned => "not turned to each other",
        KissMiss.Lying => "one of them lies down",
        KissMiss.Busy => "a mouth is busy",
        KissMiss.High => "their lips do not reach each other",
        _ => string.Empty,
    };

    /// <summary> How long the kiss of two takes to come and to go, in seconds, by who of them bows the deepest: the same for both. </summary>
    private static float KissTimeFor(Member one, Member two)
    {
        if (one.KissLeaves || two.KissLeaves)
            return KissTimeLeaves;

        var deep = MathF.Max(MathF.Max(MathF.Abs(one.KissBends.Lean), MathF.Abs(one.KissBent.Lean)), MathF.Max(MathF.Abs(two.KissBends.Lean), MathF.Abs(two.KissBent.Lean)));
        return KissTime + KissTimeDeep * DeformMath.SmoothStep(15f, 45f, deep / DeformMath.RadiansPerDegree);
    }

    /// <summary> In a kiss that is not let go of. </summary>
    private static bool InKiss(Member member) => member.KissPartner is { } other && ReferenceEquals(other.KissPartner, member) && !member.KissLetGo;

    /// <summary> One of two who kiss is not drawn for a moment, as when what it wears changes: the other stays as it is and waits for it, as in a hug, so its head does not
    /// jump out of the kiss and back in. </summary>
    private void WaitForKisses(List<Member> members, float dt)
    {
        foreach (var member in members)
        {
            if (!member.Ready || !InKiss(member) || member.KissPartner is not { } gone)
                continue;

            if (gone.Ready && Contains(members, gone))
                member.KissAway = 0f;
            else if (!Kisses(member) || !Kisses(gone) || member.Emoting || (member.KissAway += dt) >= HugAwayGrace)
                member.KissLetGo = gone.KissLetGo = true;
            else
                kissPairs.Add((0f, member, gone));
        }
    }

    /// <summary> How well two heads face each other, 0 to 1, each by the way along the ground from neck to neck. </summary>
    private static float FacesFor(Member a, Member b)
        => a.Editor is { } ea && b.Editor is { } eb && NeckRoot(ea, out var neckA) && NeckRoot(eb, out var neckB) && LevelWay(neckB - neckA) is var way && way != Vector3.Zero
            ? Heads(ea, way) * Heads(eb, -way) : 0f;

    /// <summary> How fast two who kiss may come apart before one of them is walking off, or hops, in metres a second, and how long that takes to tell, in seconds: a
    /// place that jumps a little to and fro, as another player's does, is no walking. </summary>
    private const float KissWalksOff = 0.6f, KissWalkTime = 0.08f;

    /// <summary> One of two who kiss walks away from the other. </summary>
    private bool WalksOff(Member a, Member b, float dt) => ApartPace(a, b, dt) > KissWalksOff;

    /// <summary> How much further two who kiss come apart in height than they have stood, before one of them is on the way down or up out of it, in metres; and how long that looks
    /// back, in seconds: two who ride up and down together stay well within it. </summary>
    private const float KissSinks = 0.14f, KissSinkTime = 1f;

    /// <summary> One of two who kiss sits or lies down, kneels, or gets up: the other's chest comes to be higher or lower (<paramref name="high"/>) than it has been. </summary>
    private bool Sinks(Member a, Member b, float high, float dt)
    {
        var goes = a.KissHighStep == stepCount - 1;
        a.KissHigh = goes ? a.KissHigh + (high - a.KissHigh) * (1f - MathF.Exp(-MathF.Max(dt, 0f) / KissSinkTime)) : high;
        a.KissHighStep = stepCount;
        var size = a.Editor is { } ea && b.Editor is { } eb ? 0.5f * (KissSize(ea) + KissSize(eb)) : 1f;
        return MathF.Abs(high - a.KissHigh) > KissSinks * size;
    }

    /// <summary> How fast two who kiss come apart, in metres a second, below zero closer: by where the characters stand, whatever their bodies do. Looked at once a step. </summary>
    private float ApartPace(Member a, Member b, float dt)
    {
        if (a.KissApartStep == stepCount)
            return a.KissApartPace;
        if (a.Editor is not { } ea || b.Editor is not { } eb)
            return 0f;

        var line = ea.ToWorld(Vector3.Zero) - eb.ToWorld(Vector3.Zero);
        var apart = new Vector2(line.X, line.Z).Length() + MathF.Abs(line.Y);
        var goes = a.KissApartStep == stepCount - 1 && dt > 1e-5f;
        var speed = goes ? (apart - a.KissApart) / dt : 0f;
        a.KissApartPace = goes ? a.KissApartPace + (speed - a.KissApartPace) * (1f - MathF.Exp(-dt / KissWalkTime)) : 0f;
        (a.KissApart, a.KissApartStep) = (apart, stepCount);
        return a.KissApartPace;
    }

    /// <summary> Where a character's mouth is, in its own model space: between its lips, or with no lip bones a little in front of the head bone. </summary>
    internal static bool MouthOf(PoseEditor editor, out Vector3 mouth, out BoneRef head, out Xform headAt)
    {
        mouth = default;
        headAt = default;
        head = editor.Find("j_kao");
        if (!head.Valid || !editor.TryGet(head, out headAt) || !headAt.IsFinite)
            return false;

        var (sum, count) = (Vector3.Zero, 0);
        foreach (var name in LipBones)
        {
            var lip = editor.Find(name);
            if (lip.Valid && editor.TryGet(lip, out var at) && at.IsFinite)
                (sum, count) = (sum + at.Pos, count + 1);
        }

        if (count == LipBones.Length)
        {
            mouth = sum / count;
        }
        else
        {
            var face = BodyFrame.OfFace(editor, BodyFrame.Of(editor));
            mouth = headAt.Pos + face.Up * MouthAbove + face.Front * MouthInFront;
        }

        return float.IsFinite(mouth.X + mouth.Y + mouth.Z);
    }

    /// <summary> How far an upper body leans in for its kiss, as a turn in its own model space: its part of what is worked out for both. </summary>
    private Vector3 KissLean(Member member, PoseEditor editor, float dt)
    {
        if (member.KissWeight <= 1e-4f || member.KissPartner is not { } partner)
            return Vector3.Zero;

        // A kiss that ends goes back from where it was: nobody bends after one who walks off out of it, hops or runs into the other. One not drawn for a moment is waited for the same way.
        var bends = false;
        if (ReferenceEquals(member.KissWanted, partner) && partner is { Ready: true, Editor: not null })
        {
            var (a, b) = member.Id < partner.Id ? (member, partner) : (partner, member);
            bends = MathF.Abs(ApartPace(a, b, dt)) <= KissWalksOff && BendsStand(a, b, keeps: true, dt);
        }

        // The way it bent stays its own meanwhile: whoever turns round to leave is not bent over backwards.
        if (bends)
            (member.KissBent, member.KissBentWay, member.KissBentIn) = (member.KissBends.To(member.KissBent, member.KissEnding), member.KissWay, editor.DirectionToModel(member.KissWay));
        else if (member.KissBentIn != Vector3.Zero)
            member.KissBentWay = editor.DirectionToWorld(member.KissBentIn);

        var lean = editor.DirectionToModel(Vector3.Cross(Vector3.UnitY, member.KissBentWay) * member.KissBent.Lean) * member.KissWeight;
        return float.IsFinite(lean.X + lean.Y + lean.Z) ? lean : Vector3.Zero;
    }

    /// <summary> Where a point the upper body carries is once its hug has leaned it in, in the world, and the turn that brought it there. </summary>
    private static Vector3 HugLeaned(Member member, PoseEditor editor, Vector3 point, out Quaternion turn)
    {
        turn = Quaternion.Identity;
        var angle = member.HugIn * Shown(Math.Clamp(member.HugWeight, 0f, 1f), member.HugEnding);
        if (!member.HasLeanPivot || member.HugToward == Vector3.Zero || !(angle > 1e-4f))
            return point;

        var axis = editor.DirectionToWorld(Vector3.Cross(Vector3.UnitY, member.HugToward));
        if (axis.LengthSquared() < 1e-8f)
            return point;

        turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle);
        var pivot = member.LeanSpine.A;
        return pivot + Vector3.Transform(point - pivot, turn);
    }

    /// <summary> Brings the mouths of those who kiss together, after the bodies have leaned: each head turns to the other, tilts aside, and its neck and head bend until the lips all but meet. </summary>
    private bool WriteKisses(List<Member> members, float dt)
    {
        var any = false;
        foreach (var a in members)
        {
            if (a.KissPartner is not { } b || !ReferenceEquals(b.KissPartner, a))
                continue;

            var there = b.Ready && Contains(members, b);
            if (a.Ready && !there)
                any |= WriteKissAlone(a, b, dt);
            if (a.Id >= b.Id || !a.Ready || !there)
                continue;

            (a.KissShown, b.KissShown) = (0f, 0f);

            // A kiss that is ending has gone all the way to nothing by the time it is let go of.
            var ending = MathF.Max(a.KissEnding, b.KissEnding);
            var weight = Shown(MathF.Min(a.KissWeight, b.KissWeight), ending);
            if (weight <= 1e-4f || a.Editor is not { } ea || b.Editor is not { } eb || !MouthOf(ea, out _, out _, out var headA) || !MouthOf(eb, out _, out _, out var headB))
            {
                a.KissGap = b.KissGap = -1f;
                continue;
            }

            // The way along the ground from one to the other goes by the roots of their necks: the heads of two who bow far may come right over each other.
            if (!NeckRoot(ea, out var rootA) || !NeckRoot(eb, out var rootB) || LevelWay(rootB - rootA) is var way && way == Vector3.Zero)
                continue;

            // Only two who turn to each other: with a head turned well aside, as bodies bent some other way have it, the heads are left alone. How far up or down each looks does not count.
            var facing = Heads(ea, way) * Heads(eb, -way);

            // Taken up softly, so a head at the edge of it cannot let the kiss go and take it again frame by frame; said once a kiss in the log.
            a.KissFacing = Softly(a.KissFacing, ref a.KissFacingStep, facing, dt, KissFacingTime);
            if (a.KissFacing < 0.5f && weight > 0.9f && !a.KissFacingSaid)
            {
                a.KissFacingSaid = true;
                Note?.Invoke($"{a.Label} and {b.Label}: the kiss lets the heads go for a moment, as one is turned too far aside");
            }

            weight *= a.KissFacing;
            if (weight <= 1e-4f)
            {
                a.KissGap = b.KissGap = -1f;
                continue;
            }

            (a.KissShown, b.KissShown) = (weight, weight);

            var sway = SwayOf(a);
            var scale = 0.5f * (FaceScale(ea) * ea.WorldPerModel + FaceScale(eb) * eb.WorldPerModel);
            // The heads come once the backs are nearly there; whatever holds a back up, they do not wait for it long.
            var come = weight;
            weight *= DeformMath.SmoothStep(0f, 1f, MathF.Min(BackCame(a, ea, dt), BackCame(b, eb, dt)));
            if (weight <= 1e-4f)
                continue;

            // First each face turns to the other and tilts over; then both necks and heads bend, worked out together from where the leans have brought the bodies.
            // Once it ends each goes back from how it was: no head turns, bends or reaches after one who walks off.
            var goes = ReferenceEquals(a.KissWanted, b);
            var (wayA, wayB) = goes || a.KissBentWay == Vector3.Zero || b.KissBentWay == Vector3.Zero ? (way, -way) : (a.KissBentWay, b.KissBentWay);
            FaceTo(ea, wayA, weight, sway);
            FaceTo(eb, wayB, weight, sway);
            var origin = ea.ToWorld(headA.Pos);
            var press = scale * KissPress * weight * MathF.Sin(2f * MathF.PI * KissPressHertz * a.KissClock + 1f);
            if (!KissBodyOf(a, ea, origin, way, null, out var one) || !KissBodyOf(b, eb, origin, -way, null, out var two))
                continue;

            // While the backs are on their way each head goes to where it is to be in the end, not after the lips as they are now: those would meet, part again and meet once more.
            var near = DeformMath.SmoothStep(KissLastFrom, 1f, MathF.Min(a.KissBackCame, b.KissBackCame));
            var apart = KissLips * scale;
            if (goes)
            {
                var (bendA, bendB) = KissSolve.Finish(one, two, a.KissBends, b.KissBends, apart, near);
                (a.KissHeadBent, b.KissHeadBent) = (HeadGoes(a, bendA.To(a.KissHeadBent, ending), dt), HeadGoes(b, bendB.To(b.KissHeadBent, ending), dt));
            }

            BendTo(ea, wayA, a.KissHeadBent, weight);
            BendTo(eb, wayB, b.KissHeadBent, weight);

            // What is left goes aside: two who do not stand quite before each other. The lips press to and fro a little meanwhile.
            if (!MouthOf(ea, out var mouthA, out _, out _) || !MouthOf(eb, out var mouthB, out _, out _))
                continue;

            var mid = (ea.ToWorld(mouthA) + eb.ToWorld(mouthB)) * 0.5f + way * press;
            LastBit(a, ea, mouthA, mid - way * (apart * 0.5f), goes ? way : null, near, weight, scale, dt);
            LastBit(b, eb, mouthB, mid + way * (apart * 0.5f), goes ? way : null, near, weight, scale, dt);

            var gap = MouthOf(ea, out mouthA, out _, out _) && MouthOf(eb, out mouthB, out _, out _) ? Vector3.Distance(ea.ToWorld(mouthA), eb.ToWorld(mouthB)) : float.MaxValue;
            var face = DeformMath.SmoothStep(0.25f, 0.85f, weight) * (1f - DeformMath.SmoothStep(KissFaceNear * scale, KissFaceFar * scale, gap));
            (a.KissFaceWanted, b.KissFaceWanted, a.KissGap, b.KissGap) = (face, face, gap, gap);

            // Eyes that are shut stay shut a little longer than it takes to shut them, so they do not flutter.
            var were = MathF.Max(a.KissEyes, b.KissEyes) > 0.5f;
            var eyes = come >= (were ? KissEyesUntil : KissEyesAt) && gap < KissEyesFar * scale * (were ? 1.2f : 1f);
            (a.KissEyesWanted, b.KissEyesWanted) = (eyes, eyes);
            a.GiveMoved = b.GiveMoved = true;
            any = true;
        }

        return any;
    }

    /// <summary> How far the heads tilt to and fro in a kiss just now, in degrees, by the first of the two. </summary>
    private static float SwayOf(Member first) => KissSway * MathF.Sin(2f * MathF.PI * KissSwayHertz * first.KissClock);

    /// <summary> One whose other is not drawn: it stays in the kiss as it was for a moment, and goes back from there when the other does not come. </summary>
    private bool WriteKissAlone(Member member, Member gone, float dt)
    {
        var first = member.Id < gone.Id ? member : gone;
        first.KissFacingStep = stepCount;
        member.KissShown = Shown(member.KissWeight, member.KissEnding) * first.KissFacing;
        var weight = member.KissShown * DeformMath.SmoothStep(0f, 1f, member.KissBackCame);
        if (!(weight > 1e-4f) || member.Editor is not { } editor || member.KissBentWay == Vector3.Zero || !MouthOf(editor, out _, out _, out _))
        {
            member.KissGap = -1f;
            return false;
        }

        FaceTo(editor, member.KissBentWay, weight, SwayOf(first));
        member.KissHeadStep = stepCount;
        BendTo(editor, member.KissBentWay, member.KissHeadBent, weight);
        if (MouthOf(editor, out var mouth, out _, out _))
            LastBit(member, editor, mouth, default, null, 0f, weight, FaceScale(editor) * editor.WorldPerModel, dt);

        // Shut eyes stay shut while it waits; the lips go back with the rest.
        member.KissEyesWanted = ReferenceEquals(member.KissWanted, gone) && member.KissEyes > 0.5f;
        member.KissFaceWanted = MathF.Min(member.KissFace, DeformMath.SmoothStep(0.25f, 0.85f, weight));
        member.GiveMoved = true;
        return true;
    }

    /// <summary> How fast a neck and a head bend for a kiss at the most, in degrees a second, and a mouth goes the last bit, in metres a second on a face of usual size: as fast as
    /// hips that thrust ask for, so only one who is pulled away or put elsewhere is followed less far. </summary>
    private const float KissHeadPace = 110f, KissMouthPace = 0.12f;

    /// <summary> How a neck and a head bend this step: as wanted, no faster than they go. </summary>
    private KissBend HeadGoes(Member member, KissBend wanted, float dt)
    {
        var goes = member.KissHeadStep == stepCount - 1;
        member.KissHeadStep = stepCount;
        if (!goes)
            return wanted;

        var most = KissHeadPace * DeformMath.RadiansPerDegree * MathF.Max(dt, 0f);
        var was = member.KissHeadBent;
        return new KissBend(0f, was.Neck + Math.Clamp(wanted.Neck - was.Neck, -most, most), was.Head + Math.Clamp(wanted.Head - was.Head, -most, most));
    }

    /// <summary> Brings a mouth the last bit to a point in the world, as far as the kiss has come and no faster than it goes: aside from the start, the rest once the backs are
    /// <paramref name="near"/>. In a kiss that ends, with no <paramref name="way"/> to the other, as far as it went last. </summary>
    private void LastBit(Member member, PoseEditor editor, Vector3 mouth, Vector3 goal, Vector3? way, float near, float weight, float scale, float dt)
    {
        var known = member.KissMouthStep == stepCount - 1;
        member.KissMouthStep = stepCount;
        if (way != null || !known)
        {
            var wanted = Vector3.Zero;
            if (way is { } ahead)
            {
                var (whole, side) = (goal - editor.ToWorld(mouth), Vector3.Cross(Vector3.UnitY, ahead));
                var aside = side * Vector3.Dot(whole, side);
                wanted = editor.ToModel(editor.ToWorld(mouth) + aside + (whole - aside) * near) - mouth;
            }

            var (change, most) = (wanted - member.KissMouthWent, KissMouthPace * scale * MathF.Max(dt, 0f) / MathF.Max(editor.WorldPerModel, 1e-4f));
            member.KissMouthWent = !known || change.LengthSquared() <= most * most ? wanted : member.KissMouthWent + Vector3.Normalize(change) * most;
        }

        MouthTo(editor, editor.ToWorld(mouth + member.KissMouthWent * weight));
    }

    /// <summary> How far a back has come of its lean for the kiss, 0 to 1: the most so far, so a body that moves meanwhile sends no head back. </summary>
    private static float BackCame(Member member, PoseEditor editor, float dt)
    {
        var wanted = editor.DirectionToModel(Vector3.Cross(Vector3.UnitY, member.KissBentWay) * member.KissBent.Lean);
        var far = wanted.Length() / DeformMath.RadiansPerDegree;
        var share = far > 0.5f ? Vector3.Dot(member.Lean, wanted) / wanted.LengthSquared() : 1f;

        // A few degrees are nothing to wait for.
        share = MathF.Max(share / KissBackThere, 1f - DeformMath.SmoothStep(1f, 6f, far));
        share = MathF.Min(MathF.Max(share, (member.KissClock - KissBackWaits) / KissTime), member.KissBackCame + MathF.Max(dt, 0f) / KissBackTime);
        return member.KissBackCame = Math.Clamp(MathF.Max(member.KissBackCame, share), 0f, 1f);
    }

    /// <summary> With this much of its lean a back is there; how long the heads wait for it at the most, and how long they take to come once it is there at once, in seconds. </summary>
    private const float KissBackThere = 0.85f, KissBackWaits = 1f, KissBackTime = 0.65f;

    /// <summary> From how much of that on the heads finish what the backs leave over. </summary>
    private const float KissLastFrom = 0.8f;

    /// <summary> How well a head is turned to a way along the ground, 0 to 1, whatever it looks up or down: by which way its two sides lie. </summary>
    private static float Heads(PoseEditor editor, Vector3 way)
        => DeformMath.SmoothStep(0.2f, 0.6f, Vector3.Dot(HeadWay(editor), way));

    /// <summary> Which way along the ground a head is turned, whatever it looks up or down; zero with it lying on its side. </summary>
    private static Vector3 HeadWay(PoseEditor editor)
    {
        var face = BodyFrame.OfFace(editor, BodyFrame.Of(editor));
        var ahead = LevelWay(Vector3.Cross(editor.DirectionToWorld(Vector3.Cross(face.Up, face.Front)), Vector3.UnitY));
        return Vector3.Dot(ahead, editor.DirectionToWorld(face.Front) - editor.DirectionToWorld(face.Up) * MathF.Sign(editor.DirectionToWorld(face.Front).Y)) < 0f ? -ahead : ahead;
    }

    /// <summary> How far a head turns aside, in radians about the world's up, to look along the ground at the other of its kiss. </summary>
    private static float TurnsTo(PoseEditor editor, Vector3 way)
    {
        if (HeadWay(editor) is var flat && flat == Vector3.Zero)
            return 0f;

        var most = KissTurnMost * DeformMath.RadiansPerDegree;
        return Math.Clamp(MathF.Atan2(Vector3.Dot(Vector3.Cross(flat, way), Vector3.UnitY), Vector3.Dot(flat, way)), -most, most);
    }

    /// <summary> Turns a head aside to a way along the ground, as far as the kiss has come, and tilts it over to its own side so two noses pass. How far up or down it looks stays. </summary>
    private static void FaceTo(PoseEditor editor, Vector3 way, float weight, float sway)
    {
        var head = editor.Find("j_kao");
        if (!head.Valid || !editor.TryGet(head, out var at))
            return;

        var forward = BodyFrame.OfFace(editor, BodyFrame.Of(editor)).Front;
        var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(editor.DirectionToModel(Vector3.UnitY)), TurnsTo(editor, way) * weight);
        var tilt = Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Transform(forward, turn)), (KissTilt + sway) * DeformMath.RadiansPerDegree * weight);
        editor.MoveSubtree(head, at.Pos, at.Pos, Quaternion.Normalize(tilt * turn), includeSelf: true, exclude: BoneRef.None);
    }

    /// <summary> Bends a neck about its root and a head on it, toward a way along the ground, as far as the kiss has come. </summary>
    private static void BendTo(PoseEditor editor, Vector3 way, KissBend bend, float weight)
    {
        var axis = Vector3.Normalize(editor.DirectionToModel(Vector3.Cross(Vector3.UnitY, way)));
        foreach (var (name, angle) in (ReadOnlySpan<(string, float)>)[("j_kubi", bend.Neck), ("j_kao", bend.Head)])
        {
            var bone = editor.Find(name);
            if (bone.Valid && editor.TryGet(bone, out var at) && MathF.Abs(angle * weight) > 1e-6f)
                editor.MoveSubtree(bone, at.Pos, at.Pos, Quaternion.CreateFromAxisAngle(axis, angle * weight), includeSelf: true, exclude: BoneRef.None);
        }
    }

    /// <summary> Brings a mouth the last bit to a point in the world with the neck and the head, as an arm reaches with two bones: the head bends on the neck until the mouth
    /// is as far from the neck's root as the point is, then the neck turns it there. </summary>
    private static void MouthTo(PoseEditor editor, Vector3 point)
    {
        var neck = editor.Find("j_kubi");
        if (!MouthOf(editor, out var mouth, out var head, out var headAt) || !neck.Valid || !editor.TryGet(neck, out var neckAt))
            return;

        var target = editor.ToModel(point);
        var (upper, lower) = (headAt.Pos - neckAt.Pos, mouth - headAt.Pos);
        var (l1, l2) = (upper.Length(), lower.Length());
        if (l1 > 1e-4f && l2 > 1e-4f)
        {
            var reach = Math.Clamp(Vector3.Distance(target, neckAt.Pos), MathF.Abs(l1 - l2) + 1e-4f, l1 + l2 - 1e-4f);
            var now = MathF.Acos(Math.Clamp(Vector3.Dot(-upper / l1, lower / l2), -1f, 1f));
            var wanted = MathF.Acos(Math.Clamp((l1 * l1 + l2 * l2 - reach * reach) / (2f * l1 * l2), -1f, 1f));
            var axis = Vector3.Cross(-upper, lower);
            if (axis.LengthSquared() > 1e-10f)
            {
                var most = KissLastMost * DeformMath.RadiansPerDegree;
                var bend = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), Math.Clamp(wanted - now, -most, most));
                editor.MoveSubtree(head, headAt.Pos, headAt.Pos, bend, includeSelf: true, exclude: BoneRef.None);
            }
        }

        if (!MouthOf(editor, out mouth, out _, out _))
            return;

        var (u, v) = (mouth - neckAt.Pos, target - neckAt.Pos);
        var about = Vector3.Cross(u, v);
        if (about.LengthSquared() < 1e-10f || u.LengthSquared() < 1e-8f || v.LengthSquared() < 1e-8f)
            return;

        var angle = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(u), Vector3.Normalize(v)), -1f, 1f));
        var swing = Quaternion.CreateFromAxisAngle(Vector3.Normalize(about), MathF.Min(angle, KissLastMost * DeformMath.RadiansPerDegree));
        editor.MoveSubtree(neck, neckAt.Pos, neckAt.Pos, swing, includeSelf: true, exclude: BoneRef.None);
    }
}
