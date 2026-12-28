using System;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary>
/// The last thrust of an animation toward a climax: a stroke of its own is let run so that it is in deep just as the climax begins. It goes there from where it is, at about its own pace and
/// slower as it comes to be there, with no way back to take a run and no stop on the way; there it stays, pressing in with each pulse, and rests there afterwards until the two go on:
/// not standing, but going on a little, in and back by what it eased back between the pulses (<see cref="Rocks"/>).
/// Rather than hurry it is there a moment late. With a pull-out it comes to rest where it is least deep. It only says which moment of the animation is shown, so whatever the animator made is what is seen. When a stroke is deep it learns from how deep the pose
/// has the plug, frame by frame (<see cref="DepthOf"/>); where there are no strokes the animation goes on as it is. Pure arithmetic.
/// <para> How deep a plug is, is no clean curve: held still it goes on settling by some millimetres, many a stroke dips at its deep end, and a plug that is all the way in or all the way out reads the
/// same for a while. So a turn counts by how far the strokes go, an end is the middle of where it stayed, and on its last way it goes by what it sees rather than by what it expected. </para>
/// <para> No two strokes are spaced quite alike either, but an animation that goes round does the same again: where one is known to, the ends of its strokes are those of the round before, and
/// only where it is not are they reckoned from how long a stroke takes. Whatever it still learns on the way, the moment shown goes there softly and never in a frame. </para>
/// </summary>
internal sealed class LastThrust
{
    /// <summary> A turn of a stroke counts once it goes the other way by this much, in metres, and by this share of how far the strokes go. What is within <see cref="Flat"/> of an end is that end.
    /// Strokes shorter than <see cref="Least"/> are none. </summary>
    private const float Turns = 0.004f, TurnShare = 0.3f, Flat = 0.002f, Least = 0.015f;

    /// <summary> Strokes quicker or slower than this, in the animation's own seconds, are none either, nor where one takes this share longer than the one before. Nothing reading as in
    /// for up to <see cref="Gap"/> of its seconds is no end of them. </summary>
    private const double Quickest = 0.18, Slowest = 8.0, Even = 0.25, Gap = 0.15;

    /// <summary> Held in deep it is this share of a stroke less deep between the pulses, at the least and at the most, in metres (<see cref="InAndOut.Press"/>). </summary>
    private const float PressShare = 0.12f, PressLeast = 0.005f, PressMost = InAndOut.Press;

    /// <summary> Held in deep and not yet as deep as its strokes went, it goes on for this long at the most, this far past where it was to be as a share of a stroke, and by so much of the
    /// animation's pace only while the moment shown is within <see cref="SeeksNear"/> of its seconds (at pace 1) of where it is to be: that follows softly, so it comes to about half the pace. After that long it has to be deep, and may fail to be for <see cref="MissedFor"/> before the
    /// animation goes on instead. In seconds. It only goes on while that takes it deeper: by <see cref="GainsShare"/> of what a stroke gains on its way in, over the last
    /// <see cref="GainsOver"/> of the animation's seconds. </summary>
    private const float SeeksFor = 0.6f, SeeksPast = 0.5f, SeeksFast = 1f, Arrives = 0.5f, MissedFor = 0.25f;
    private const double SeeksNear = 0.05, GainsOver = 0.03;
    private const float GainsShare = 0.25f;

    /// <summary> How long before the climax it takes the clock at the soonest: so many strokes, and so many seconds at the least and at the most. Until so long before, in strokes and in seconds,
    /// it may still wait for a stroke that fits better; pulled out, until this long before the plug is kept out. Pulled out it is there a breath before the climax. With less than <see cref="LeastFor"/> left there is none. </summary>
    private const float TakesStrokes = 2f, TakesLeast = 1f, TakesMost = InAndOut.LastFor, WaitsStrokes = 1f, WaitsLeast = 0.6f, WaitsMost = 1.2f, OutBefore = 0.25f, Breath = 0.18f, LeastFor = 0.35f;

    /// <summary> How far it has to go to an end of a stroke, against what the animation would go by itself in the time that is left. It begins at its own pace and ends at rest, so with
    /// <see cref="Sweet"/> it is as fast as the animation for most of the way and nowhere faster than a fifth more: one that is still above that is waited for. Down to <see cref="Slow"/>
    /// it is a slower stroke; below that it is there sooner, as though it were <see cref="Early"/>, and waits. Above <see cref="Sweet"/> a stroke that ends at rest would have to be
    /// faster on the way than the animation is, so where it is in deep it does not come to rest first: the further, the more of its pace it still has as it is there (the hips are
    /// at rest at a deep end anyhow), all of it at <see cref="Quick"/>, so that it is at its fastest about a fifth faster all along; past the deep end it comes to rest softly
    /// (<see cref="ComesToRest"/>). Further than that, up to <see cref="Hurried"/> and only where there is nothing else, it does not hurry but is there late, into the climax. And with no end of a stroke in reach, the one just behind, if that is no further than
    /// this share of the way. A way out for a pull-out always ends at rest, and may be quicker. </summary>
    private const double Sweet = 0.88, Slow = 0.4, Quick = 1.15, Early = 0.6, Hurried = 1.5, BackNear = 0.35;

    /// <summary> Whatever makes the moment it is to show another (a stroke that turns sooner, a deep end that is elsewhere, the other end asked for), it goes there as a weight on a spring that
    /// does not swing: so stiff, in 1/s, which is nine tenths of the way in a fifth of a second. Against where it is to be it never picks up speed faster than <see cref="Quickens"/>,
    /// in the animation's seconds a second each second, and never loses it faster than <see cref="Brakes"/>: where it was going fast and is to be somewhere else all at once, it
    /// slows down over a few frames and not in one, less quickly than a pulse of the climax moves it. </summary>
    private const double Follows = 20.0, Quickens = 10.0, Brakes = 15.0;

    /// <summary> Where it goes back to an end of a stroke it has passed, it takes this many seconds over that, and waits there if there is time left; with less than that left it
    /// is still on its way back as the climax begins, rather than there in a hurry. </summary>
    private const float BackFor = 0.3f;

    /// <summary> Where it is still going as it is in deep (<see cref="toSpeed"/>), it comes to rest as a weight on a spring this stiff, in 1/s: at its furthest a thirtieth of a
    /// second of the animation past the deep end at its full pace, where the hips hardly move, and back there within a quarter of a second. </summary>
    private const double ComesToRest = 12.0;

    /// <summary> The clock never goes back or on faster than this in a frame, against time: a net under all of it, far above what any of it asks for. Where the climax came before it was there,
    /// and where it has to make up for something all at once (<see cref="calm"/>), it goes there no faster than this against the animation's pace, and it has caught up once it is
    /// within <see cref="CalmWithin"/> of the animation's seconds. </summary>
    private const double BackFastest = 2.5, OnFastest = 8.0, ArrivesFast = 1.25, CalmWithin = 0.01;

    /// <summary> It landed once the moment shown is within this of where it is held, in the animation's seconds, and within what it sways by there. On its last way in it is past its deep
    /// end once it reads less deep than it was by this share of how far the strokes go, and by <see cref="Turns"/> at the least, for this long in seconds: it comes in slowly there, and how
    /// deep the pose has it is the same at any pace, so it takes far less than a turn of a stroke at speed does. </summary>
    private const double LandsWithin = 0.004;
    private const float FellFor = 0.05f, PastShare = 0.05f;

    /// <summary> A round is the one before again where the newest ends of its strokes were there a round ago too: within so long, in the animation's seconds, and as deep within this share of
    /// how far the strokes go. </summary>
    private const double SameAt = 0.05;
    private const float SameShare = 0.2f;

    /// <summary> How much the bodies go on moving where it is held: deep, as a share of how far it eases back between the pulses and of the stroke's way, whichever is more; out, as a share of
    /// the stroke's way. </summary>
    private const double Alive = 0.25, AliveLeast = 0.03, AliveOut = 0.1;

    /// <summary> While the two rest it goes on a little: in all the way and back again, by as much as it eased back between the pulses of the climax at the most, so by about a
    /// centimetre of a long stroke and half of that of a short one (<see cref="Press"/>). One of these takes about <see cref="RocksEvery"/> seconds, no two are quite alike, and it
    /// stays a little longer where it is deep (<see cref="RocksLingers"/>). That comes in over <see cref="RocksIn"/> seconds as the climax is over. On the animation's clock it may
    /// go back further than between the pulses, up to <see cref="RocksMost"/> of the stroke's way, and by <see cref="RocksUnknown"/> of it where it was not seen how the plug came in:
    /// how far that is, is then seen by the plug itself. Whatever it was reckoned to be, once it is less deep by it than between the pulses it goes back less far from then on
    /// (<see cref="Learns"/>): by what it is where it was in all the way last, which counts while it is within <see cref="RocksInAt"/> of that. Never by more than
    /// <see cref="RocksLessFast"/> of it in a frame, as a plug may read as elsewhere for a frame or two; and what it gave up for that it takes back, by <see cref="RocksMore"/>
    /// each time it went back and was less deep by under <see cref="RocksShort"/> of what it may be for how far back that was. </summary>
    private const double RocksEvery = 2.4, RocksLingers = 0.3, RocksMost = 0.45, RocksUnknown = 0.25, RocksInAt = 0.1, RocksLessFast = 0.05, RocksMore = 1.15;
    private const float RocksIn = 1.5f, RocksShort = 0.6f;

    /// <summary> How long it takes until the animation goes on at its own pace, in seconds; and out of the rest after a climax, where the two begin again slowly. </summary>
    private const float LetsFor = 0.9f;
    internal const float RestLetsFor = 2.5f;

    /// <summary> How long it takes until the two have sunk together as they come to rest, in seconds. </summary>
    private const float SinksFor = 3f;

    /// <summary> Where the other end of a stroke is asked for while the two rest, it goes there at this pace of the animation at the least: they are worn out, but on their way. </summary>
    private const float RestGoes = 0.5f;

    /// <summary> The two rest and there was no last thrust here (nothing was known of the strokes yet, or this screen only sees them now): it comes to rest at the next deep end by itself,
    /// a little slower than the animation goes, and sets out for one that is this far off at the least, in seconds. </summary>
    private const float JoinsAt = 0.8f, JoinsLeast = 0.5f;

    private enum Does : byte
    {
        Watches,
        Comes,
        Holds,
        Lets,
    }

    private Does does;

    /// <summary> One end of a stroke as it is being seen: from when to when it was as deep as that, give or take <see cref="Flat"/>, on the animation's clock. Where it turned is the middle of that. </summary>
    private struct End
    {
        public double From, Till;
        public float Depth, FromDepth;

        public readonly double At => (From + Till) * 0.5;

        public void Begin(double clock, float depth) => (From, Till, Depth, FromDepth) = (clock, clock, depth, depth);

        /// <summary> One more moment of it: of the deep end if <paramref name="deeper"/>, of the other if not. </summary>
        public void See(double clock, float depth, bool deeper)
        {
            var past = deeper ? depth - Depth : Depth - depth;
            if (past > 0f)
            {
                if ((deeper ? depth - FromDepth : FromDepth - depth) > Flat)
                    (From, FromDepth) = (clock, depth);
                (Till, Depth) = (clock, depth);
            }
            else if (past >= -Flat)
            {
                Till = clock;
            }
        }
    }

    // The strokes so far: where they turned, on the animation's clock, and how deep it was. The two ends as they are being seen, and how far a stroke goes.
    private (double At, float Depth) deep, shallow, deepBefore, deepFirst, shallowBefore;
    private End high, low;
    private float reach;
    private bool goesIn, known;
    private double seenAt = double.NaN;

    // Every turn that was seen, the newest last: what a round that is the one before again is known by. Where the watching began is no turn.
    private readonly (double At, float Depth, bool Deep)[] turns = new (double, float, bool)[256];
    private int turnCount;
    private bool fresh;

    /// <summary> How long a stroke takes, on the animation's clock: by the deep ends and by the others, as neither is seen at quite the same moment of each stroke. </summary>
    private double Period => ((deep.At - deepFirst.At) * 0.5 + (shallow.At - shallowBefore.At)) * 0.5;

    /// <summary> How far it has to go the other way to have turned, and how much less deep it is between the pulses, in metres. </summary>
    private float Turn => MathF.Max(Turns, TurnShare * reach);

    private float Press => Math.Clamp(PressShare * reach, PressLeast, PressMost);

    // The one that is on: from where it was and how fast it went, to the end of a stroke it stays at: the deepest moment, or the least deep one before it for a pull-out. How deep the two are,
    // by what was seen, and so long before the climax it is there.
    private double from, fromSpeed, toSpeed, least, most, outFrom;
    private float fromTill, rests, shallowAim, deepAim;
    private float letsFor, heldFor, missedFor, fellFor;
    private bool outside, wayIn, seeks, landed, outs, byRound, rested;

    // On its way to rest without a last thrust before it: so many seconds until it is there; not a number while it is not. How often it did not get there in this rest.
    private float joins = float.NaN;
    private int failed;

    // While they rest: how much of the way back it goes that was reckoned, how deep it was where it was last in all the way, and whether it is there now.
    // And of the time it went back last: how far back that was at the most, of 1, and by how much less deep it was then.
    private double rockScale = 1.0, rockBack;
    private float rockDeep = float.NaN, rockLess;
    private bool rockIn;

    // For how long it has looked for where it is deepest.
    private float seekFor;
    private double seeksTill, sought, pressBack, arrived;

    // What it is to show became another moment all at once (the round went on while time stood still for the two, or the other end of the stroke was asked for with no time left to
    // lay a way there): it makes up for that no faster than the animation goes, until it has.
    private bool calm;

    // On its way there: whether the plug is on a way in, as it is seen now, and how little deep it was since it last was not.
    private bool rises;
    private float lowest;

    // How fast the moment shown went in the frame before, and how long that was; and where the round was in the two frames before: less than nothing so long before the climax, more so long into it.
    private double speedNow, letsFrom, was, wasBefore;
    private float dtBefore;

    // Its way in as it was seen, the last part of it: how long before the moment it is held at it was still short of how deep it is there.
    private readonly (double At, float Depth)[] went = new (double, float)[48];
    private int wentCount;
    private float clearsVelocity;

    /// <summary> The furthest the two are drawn apart for a pull-out, in metres. </summary>
    private const float ClearsMost = 0.16f;

    /// <summary> It is pulled out, or on its way there. </summary>
    private bool Clearing => outside && does is Does.Comes or Does.Holds;

    /// <summary> How deep it still is where it is held for a pull-out, in metres; 0 while it is not. The bodies are drawn so much further apart. </summary>
    public float Clears { get; private set; }

    /// <summary> It has the clock. </summary>
    public bool On => does != Does.Watches;

    /// <summary> It is on its way there or held there, and not letting go. </summary>
    public bool Holding => does is Does.Comes or Does.Holds;

    /// <summary> The climax is over and the two rest where the last thrust ended, until they go on. </summary>
    public bool Rests => rested && does == Does.Holds;

    /// <summary> The same, and also while it lets the animation go on out of that rest. </summary>
    public bool Rested => rested && On;

    /// <summary> It may come to rest after a climax without a last thrust before it: the animation was on during that climax, or whoever plays it says that they rest. </summary>
    public bool MayJoin { get; set; }

    /// <summary> How far the animation will have fallen behind one that goes on at this pace all along, once it goes at that pace again out of the rest: in its own seconds, from now on. For
    /// the clock two screens share: set back by that, both come out of the rest on it, and neither has to hurry after. </summary>
    public double Lags(float pace)
    {
        if (!Rested)
            return 0.0;

        // What is left under one minus the soft step the speed takes (see Step): from as fast as it goes where it rests, which is not quite nothing (Rocks), or went as it let go.
        var u = does == Does.Lets ? Math.Clamp(letsFor / RestLetsFor, 0f, 1f) : 0.0;
        return (pace - (does == Does.Lets ? letsFrom : speedNow)) * RestLetsFor * (0.5 - u + u * u * u - 0.5 * u * u * u * u);
    }

    /// <summary> What it knows of the strokes and where it is going, for the probe that measures it on saved bodies. </summary>
    public string Tells => $"least {least:F3} most {most:F3} by {(byRound ? "round" : "pace")} rests {rests:F2} speed {speedNow:F2} deep {deep.At:F3}/{deep.Depth * 100f:F1} before {deepBefore.At:F3} shallow {shallow.At:F3}/{shallow.Depth * 100f:F1} reach {reach * 100f:F1} press {pressBack:F3} seeks {seeks} in {goesIn}";

    /// <summary> It is known when a stroke is deep, so there can be a last one. </summary>
    public bool Ready => known;

    /// <summary> It goes by the round before, and not by how long a stroke takes; and the stroke it ends on, from where that is least deep to where it is deepest, on the animation's clock. </summary>
    public bool ByRound => byRound;

    public (double Least, double Most) Stroke => (least, most);

    /// <summary> In this frame its last way in begins: from here on it goes by what it sees of the plug. Where the animation was there before (a pull-out that was taken back, say,
    /// after it went back out), what sounds on that way is to be heard once more (<see cref="AnimPlay.HearAgain"/>). </summary>
    public bool WayInBegins { get; private set; }

    /// <summary> In this frame it is in as deep as it goes and held there: that is where its stroke ends, though the hips may press on into the climax. </summary>
    public bool Lands { get; private set; }

    /// <summary> How near the climax of a round is, by its times. It is on until the two go on, as they rest where it ended until then; pulled out, the plug stays out as long
    /// (<see cref="IntimateState.PulledOut"/>). </summary>
    /// <param name="rests"> False for two whose own screens let the animation go on by itself after the climax, as an Entwine from before 1.10.0 does. </param>
    public static StrokeCue CueOf(in IntimateTimes times, bool pullOut, bool rests = true)
    {
        var after = (pullOut || rests) && times.Phase == IntimatePhase.After;
        return new(times.Phase == IntimatePhase.Build || times is { Phase: IntimatePhase.Flow, Leading: true, StageLength: > 0f }, MathF.Max(times.StageLength - times.StageTime, 0f),
            after || times.Phase == IntimatePhase.Climax, after ? Climax.ClimaxFor + times.StageTime : times.StageTime, pullOut);
    }

    /// <summary> How deep one of two bodies is in the other, in metres, as the engine had it in its last step, or not a number while nothing is; which way in is, in the world, and whether it is the first that is in.
    /// <para> Where the engine follows the strokes it is how deep the pose alone has it (<see cref="EnterState.PoseDepth"/>), and <paramref name="byPose"/> says so; else how deep the plug itself is. A stroke
    /// pushes the two bodies along and off each other: so the plug itself is deepest sooner and deeper the faster it comes, and less deep standing still than it was there in passing. The
    /// pose is the same at any pace, and where that is deepest is where a stroke that comes to rest is deepest. The two are not one measure: what was learnt by the one says nothing of the other. </para> </summary>
    public static float DepthOf(Member first, Member second, ref Vector3 inward, ref bool firstGives, out bool byPose)
    {
        var (depth, posed) = (float.NaN, float.NaN);
        for (var side = 0; side < 2; side++)
        {
            var (giver, taker) = side == 0 ? (first, second) : (second, first);
            foreach (var plug in giver.Plugs)
            {
                // Not a tongue: in a kiss that is in a mouth too, and no pull-out takes it out.
                if (plug.IsTongue || !plug.Solved || plug.Weight < 0.4f || !ReferenceEquals(plug.Target?.Owner, taker) || !float.IsFinite(plug.Depth) || plug.Depth <= depth)
                    continue;
                depth = plug.Depth;
                posed = plug.Target.Enter is { PoseSeen: true } follows && ReferenceEquals(follows.StrokesOf, plug) ? follows.PoseDepth : float.NaN;
                (inward, firstGives) = (plug.InwardWorld, side == 0);
            }
        }

        byPose = float.IsFinite(posed);
        return byPose ? posed : depth;
    }

    /// <summary> How far the hips of this one of the two have to go for it to be out while it is pulled out, in the world: back along the way in for the one who gives, on along it
    /// for the one who takes. Nobody is moved as a whole for it: what plays the animation hands this to the engine, which has one of them draw the hips back by it. </summary>
    public Vector3 Draw(Vector3 inward, bool gives)
        => Clears > 0f && inward.LengthSquared() > 0.01f ? Vector3.Normalize(inward) * (gives ? -Clears : Clears) : default;

    /// <summary> How much further off the one who is moved would be if all of that body were moved for it, as it was before the hips drew back (<see cref="Draw"/>): away along the way
    /// in, never down into the floor. Kept to measure against. </summary>
    public Vector3 Slide(Vector3 inward, bool movedGives)
    {
        if (!(Clears > 0f) || !(inward.LengthSquared() > 0.01f))
            return default;

        var off = Vector3.Normalize(inward) * (movedGives ? -Clears : Clears);
        off.Y = MathF.Max(off.Y, 0f);
        return off;
    }

    /// <summary> A way in steeper than this (about twenty degrees) and pointing down for the one who is moved: drawn away along it they would go into the floor, so the other one is
    /// drawn away instead, upward. </summary>
    private const float Steep = 0.35f;

    /// <summary> How much further off this one of the two is drawn while it is pulled out. One of the two is: the one who is moved (<paramref name="moved"/>), unless that would be
    /// down into the floor; then the other one, upward by the same. </summary>
    /// <param name="gives"> This one is the one who is in the other. </param>
    public Vector3 Slide(Vector3 inward, bool gives, bool moved)
    {
        if (!(inward.LengthSquared() > 0.01f))
            return default;

        var up = Vector3.Normalize(inward).Y * (gives ? -1f : 1f);
        return (moved ? up >= -Steep : up > Steep) ? Slide(inward, gives) : default;
    }

    public void Reset()
    {
        (does, seenAt, Clears, clearsVelocity, wayIn, seeks, WayInBegins, missedFor, landed, Lands, outs, byRound, speedNow) = (Does.Watches, double.NaN, 0f, 0f, false, false, false, 0f, false, false, false, false, 0.0);
        (calm, sought, toSpeed, arrived, rested, joins) = (false, 0.0, 0.0, 0.0, false, float.NaN);
        Forget(0.0, 0f);
    }

    /// <summary> What was seen of the strokes says nothing any more: it begins anew at this moment. </summary>
    private void Forget(double clock, float depth)
    {
        (known, goesIn, deep, shallow, deepBefore, deepFirst, shallowBefore, reach, turnCount, fresh) = (false, false, default, default, default, default, default, 0f, 0, true);
        high.Begin(clock, depth);
        low.Begin(clock, depth);
    }

    /// <summary> One frame, before the animation is laid: the moment it is to show, or null for the one it would show anyway. </summary>
    /// <param name="clock"> The moment shown last, and <paramref name="depth"/> how deep the plug was then, in metres; not a number while nothing is in. </param>
    /// <param name="pace"> How fast the animation goes. </param>
    /// <param name="round"> After how many of its seconds the animation begins again as it was (<see cref="AnimPlay.Round"/>); 0 where it never does. </param>
    public double? Step(double clock, float depth, in StrokeCue said, float pace, float dt, double round = 0.0)
    {
        var cue = said;
        (WayInBegins, Lands) = (false, false);
        if (!cue.On)
            failed = 0;
        if (!(dt > 0f) || !double.IsFinite(clock))
        {
            // Time stands still, and so does it: it goes on from rest. The round may go on meanwhile; what it has to make up for then, it does calmly (Follow).
            if (On)
                speedNow = 0.0;
            return On ? clock : null;
        }

        var runs = Math.Clamp(pace, 0.2f, 3f);
        runsNow = runs;
        if (does == Does.Watches)
        {
            Watch(clock, depth);
            if (known && float.IsFinite(depth) && MayJoin && failed < 2 && Resting(cue) && !cue.PullOut)
                cue = new(true, JoinsIn(clock, runs));
            if (!known || !cue.Coming || !float.IsFinite(depth))
                return null;
            if (cue.Till > Math.Clamp(TakesStrokes * (float)Period / runs, TakesLeast, TakesMost) || !Aims(clock, pace, cue, runs, dt, round, anyhow: false))
                return null;

            // As though it began a frame ago from where it was, going as it went: so this frame is its first step, and not one in which nothing moves.
            goesBackIn = false;
            (does, outside, heldFor, wayIn, seeks, missedFor, landed, outs, calm, sought, seekFor) = (Does.Comes, cue.PullOut, 0f, false, false, 0f, false, false, false, 0.0, 0f);
            // What is seen of its way from here on goes on from what was seen of the strokes.
            (rises, lowest, fellFor, wentCount, pressBack) = (goesIn, low.Depth, 0f, 0, 0.0);
            (rockScale, rockDeep, rockIn, rockBack, rockLess) = (1.0, float.NaN, false, 0.0, 0f);
            (speedNow, dtBefore, was, wasBefore) = (pace, dt, -(double)(cue.Till + dt), -(double)(cue.Till + 2f * dt));
            joins = Resting(said) ? cue.Till : float.NaN;
        }
        else if (!float.IsNaN(joins))
        {
            // On its way to rest by itself: that far off still, and then it is there as after any last thrust.
            joins -= dt;
            if (does == Does.Comes && Resting(cue) && !cue.PullOut && joins > 0f)
                cue = new(true, joins);
        }

        if (does == Does.Comes && !cue.Coming && !cue.On || does == Does.Holds && (!cue.On || Missed(depth, Resting(cue), dt)))
        {
            // Not deep where it was to rest: it goes on, and tries that once more.
            failed += does == Does.Holds && Resting(cue) ? 1 : 0;
            (does, letsFor, letsFrom) = (Does.Lets, 0f, speedNow);
        }

        // Out it is only as far as the animation has it, and that is often still a little in: the rest of the way the two are drawn apart, and together again afterwards. A soft beginning and end.
        var clearing = Clearing && (does == Does.Holds || cue.On || cue.Till < Breath + 0.6f);
        var goal = clearing ? Math.Clamp(shallowAim, 0f, ClearsMost) + 0.02f : 0f;
        Clears = DeformMath.Ease(Clears, goal, ref clearsVelocity, dt, clearing ? 0.25f : 0.5f);
        if (goal == 0f && Clears < 1e-4f)
            (Clears, clearsVelocity) = (0f, 0f);

        switch (does)
        {
            case Does.Comes when cue.Coming:
                if (cue.PullOut != outside)
                {
                    // The other end of a stroke is asked for now: it goes there from where it is and as it goes. With too little time left to choose anew, to the other end of the same stroke.
                    (outside, goesBackIn) = (cue.PullOut, !cue.PullOut);
                    // No time to lay a way there: only the end is another, and it goes there as fast as the animation goes and no faster, late if it has to be.
                    if (!Aims(clock, speedNow, cue, runs, dt, round, anyhow: true))
                        (rests, toSpeed, calm) = (outside ? Breath : 0f, 0.0, true);
                    (wayIn, seeks, sought, outs, rises, lowest, fellFor) = (false, false, 0.0, false, false, float.PositiveInfinity, 0f);
                }

                if (outside)
                    Outs(clock, depth, cue.Till, dt);
                else
                    Nears(clock, depth, 0.0, cue.Till, runs, dt);
                // Out of waiting outside it gets going softly, and what it lacks for that it does not make up for in a rush.
                return Follow(clock, -cue.Till, dt, goesBackIn ? ArrivesFast * runs : OnFastest, runs);
            case Does.Comes or Does.Holds:
                // In deep just as the climax begins, and still going as it was to be: that is the speed it comes to rest from.
                if (does == Does.Comes)
                    arrived = !outside && !cue.PullOut && rests == 0f && cue.Since < 0.1f ? toSpeed : 0.0;
                if (does == Does.Comes)
                    runsIn = runs;
                does = Does.Holds;
                heldFor += dt;
                var resting = Resting(cue);
                var goes = Math.Max(Math.Max(runs, runsIn), resting ? RestGoes : 0f);
                // Pull out is taken back while they rest: from here its way in begins, whatever was before.
                if (outside && !cue.PullOut)
                    (wayIn, seeks, landed, sought, seekFor, rises, lowest, fellFor) = (false, false, false, 0.0, 0f, false, float.PositiveInfinity, 0f);
                outside = cue.PullOut;
                // How long it may look for the deepest moment counts from where it is nearly there, where it goes there as slowly as they are or has a while to make up for.
                if (!(resting || calm) || clock >= most - SeeksNear)
                    seekFor += dt;
                // Also where the climax came before it was on its last way in: it goes there now. Once it has landed it stays where it is: what it does there with each pulse is no stroke.
                if (!outside && !landed)
                    Nears(clock, depth, dt * SeeksFast * goes, 0f, goes, dt);
                // Where the climax came before it was there (time stood still for the two, say), it goes there little faster than the animation goes by itself.
                // And where the two rest and the other end is picked, it goes there as slowly as they are.
                var next = Follow(clock, cue.Since, dt, resting ? ArrivesFast * MathF.Max(runs, RestGoes) : landed || outside ? OnFastest : ArrivesFast * goes, goes);
                // Landed once it is where it stays, or past that: not while it still goes on in to where it is deepest, and not with nothing in, or hardly (Missed).
                if (!landed && !outside && !seeks && depth >= shallowAim + TurnShare * reach && next >= Held(cue.Since, heldFor) - LandsWithin - AliveLeast * Math.Max(most - least, 0.0))
                    (Lands, landed) = (float.IsNaN(joins), true);
                // They rest once it is where it stays, and then as long as this climax is what they rest from: not in the next one, which may have begun while time stood still.
                rested = resting && (rested || landed || outside);
                if (rested && landed && !outside && !seeks)
                    Learns(depth, cue.Since - dt);
                return next;
            default:
                letsFor += dt;
                var share = Math.Clamp(letsFor / (rested ? RestLetsFor : LetsFor), 0f, 1f);
                if (share >= 1f && Clears <= 0f)
                {
                    Reset();
                    return null;
                }

                // From as fast as it went to the animation's own pace.
                speedNow = letsFrom + (pace - letsFrom) * share * share * (3f - 2f * share);
                return clock + dt * speedNow;
        }
    }

    /// <summary> The climax is over and the two rest, by what the round says. </summary>
    private static bool Resting(in StrokeCue cue) => cue.On && cue.Since >= Climax.ClimaxFor;

    /// <summary> In how many seconds it is at the next deep end it can come to rest at, if it goes there a little slower than the animation does. </summary>
    private float JoinsIn(double clock, float runs)
    {
        var (last, period) = (deep.At, Period);
        var next = last + period * (Math.Floor((clock - last) / period) + 1.0);
        while (!((next - clock) / (JoinsAt * runs) >= JoinsLeast))
            next += period;
        return (float)((next - clock) / (JoinsAt * runs));
    }

    /// <summary> The moment to show: where it is to be, gone to softly from where it is and as fast as it went. Whatever was learnt since the frame before made it another moment; that is
    /// made up for as a weight on a spring would, so nothing of it is seen as a jolt. </summary>
    /// <param name="at"> Where the round is: less than nothing so long before the climax, more so long into it. </param>
    private double Follow(double clock, double at, float dt, double onFastest, float runs)
    {
        // The round went on by far more than this frame: time stood still for the two while the round's did not, or a frame took very long. What the plan went on by meanwhile is no
        // step of it and no speed of it; it is something to make up for, as anything else is.
        if (Math.Abs(at - was - dt) > 2.0 * dt)
            (was, wasBefore, dtBefore, calm) = (at - dt, at - 2.0 * dt, dt, true);

        // Where it is to be now, and where it was to be in the two frames before by what is known now: how far off that it is, and how much faster than that it goes.
        var (to, before, earlier) = (Plan(at, at), Plan(was, at), Plan(wasBefore, at));
        var (off, offSpeed) = (clock - before, speedNow - (before - earlier) / dtBefore);
        var eased = (off + (offSpeed + Follows * off) * dt) * Math.Exp(-Follows * dt);
        var (slower, quicker) = (Brakes * dt, Quickens * dt);
        var gains = Math.Clamp((eased - off) / dt, offSpeed > slower ? offSpeed - slower : Math.Min(offSpeed, 0.0) - quicker, offSpeed < -slower ? offSpeed + slower : Math.Max(offSpeed, 0.0) + quicker);
        var fastest = calm ? Math.Min(onFastest, ArrivesFast * runs) : onFastest;
        var steps = Math.Clamp(to + off + gains * dt - clock, -dt * Math.Min(BackFastest, fastest), dt * fastest);
        (speedNow, dtBefore, wasBefore, was) = (steps / dt, dt, was, at);
        if (calm && Math.Abs(to - clock - steps) <= CalmWithin)
            calm = false;
        return clock + steps;
    }

    /// <summary> Where it is to be at a moment of the round, as seen from <paramref name="now"/>. Held, it is so all along: where the climax came before it was there, the way there is the
    /// spring's and not one that was laid out. Where it was still going as the climax began, it goes on from that and comes to rest (<see cref="ComesToRest"/>). </summary>
    private double Plan(double at, double now)
        => does == Does.Holds ? Held((float)Math.Max(at, 0.0), (float)Math.Max(heldFor - (now - at), 0.0)) + arrived * (at < 0.0 ? at : at * Math.Exp(-ComesToRest * at)) : Coming((float)-at);

    /// <summary> Chooses the end of a stroke it stays at, and lays out the way there from where it is and as fast as it goes. False where it is to go on by itself: for now, as a stroke that
    /// fits better is near, or for good. </summary>
    /// <param name="anyhow"> It is on its way already and only the end is another: there is no waiting. </param>
    private bool Aims(double clock, double speed, in StrokeCue cue, float runs, float dt, double round, bool anyhow)
    {
        var by = round >= Quickest && Repeats(round) ? round : 0.0;
        // By the round before, where that is to go by; and where what it says is no stroke, by how long the strokes take.
        return by > 0.0 && AimsBy(by, clock, speed, cue, runs, dt, anyhow) is { } aimed ? aimed : AimsBy(0.0, clock, speed, cue, runs, dt, anyhow) ?? false;
    }

    private bool? AimsBy(double by, double clock, double speed, in StrokeCue cue, float runs, float dt, bool anyhow)
    {
        var (period, deepEnd) = (Period, !cue.PullOut);
        var left = cue.Till - (deepEnd ? 0f : Breath);
        if (left < LeastFor)
            return false;

        // The last end of a stroke it comes to before then at its own pace, and the first it does not.
        (double At, float Depth) sooner = default, later = default;
        var (hasSooner, hasLater, gone) = (false, false, left * (double)runs);
        // The next one is asked for a moment after each: by the round one turn may be in there twice, a moment apart.
        var end = TurnBy(deepEnd, clock, by, after: true);
        for (var k = 0; k < 8 && !hasLater; k++, end = TurnBy(deepEnd, end.At + SameAt, by, after: true))
        {
            if (!(end.At > clock))
                return null;
            if (end.At - clock <= gone)
                (sooner, hasSooner) = (end, true);
            else
                (later, hasLater) = (end, true);
        }

        var (slower, faster) = (hasSooner ? (sooner.At - clock) / gone : double.NaN, hasLater ? (later.At - clock) / gone : double.NaN);
        // Pulled out, the plug is kept out from a while before the climax, and nothing is seen of the strokes from then on: it has the clock before that.
        var must = anyhow || cue.Till <= MathF.Max(Math.Clamp(WaitsStrokes * (float)period / runs, WaitsLeast, WaitsMost), deepEnd ? 0f : IntimateState.PullOutLead + OutBefore);
        // That one is still nearly as far as the animation goes by itself: a little later it is just what a stroke that ends at rest takes.
        if (slower > Sweet && !must)
            return false;

        var (to, early) = (sooner, 0f);
        // Not a number where there is none before then: that is no slower stroke either.
        if (!(slower >= Slow))
        {
            if (faster <= Quick)
            {
                to = later;
            }
            else if (hasSooner)
            {
                // Too near to take all that time over: it is there sooner, and waits.
                early = left - (float)((sooner.At - clock) / runs / Early);
            }
            else if (faster <= Hurried)
            {
                to = later;
            }
            else
            {
                // None in reach: the one it has just come from, where that is near.
                var behind = TurnBy(deepEnd, clock, by, after: false);
                if (clock - behind.At <= BackNear * gone)
                    to = behind;
                else if (!anyhow || !hasLater)
                    return false;
                else
                    to = later.At - clock < clock - behind.At ? later : behind;
                // Not at any distance: what is further than a hurried stroke is left, and the caller does what it does with no way laid.
                if (Math.Abs(to.At - clock) > Hurried * gone)
                    return false;
            }
        }

        // The stroke that end is of: where it is least deep before it is deepest.
        var other = deepEnd ? TurnBy(false, to.At, by, after: false) : TurnBy(true, to.At, by, after: true);
        var (lo, hi) = deepEnd ? (other, to) : (to, other);
        if (!(hi.At - lo.At >= 0.25 * Quickest && hi.At - lo.At <= Slowest && hi.Depth - lo.Depth >= 0.5f * Least))
            return null;

        var (keeps, late) = deepEnd && !(early > 0f) ? Haste(to.At - clock, left, runs, speed) : default;
        (least, most, shallowAim, deepAim, byRound) = (lo.At, hi.At, lo.Depth, hi.Depth, by > 0.0);
        (from, fromSpeed, toSpeed, fromTill, rests) = (clock, speed, keeps * runs, cue.Till + dt, (deepEnd ? 0f : Breath) + MathF.Max(early, 0f) - late);
        (reach, seeksTill) = (MathF.Max(deepAim - shallowAim, 0f), most + SeeksPast * period);
        // Pulled out, a turn only counts on the way out to where it stays: from where it was deepest before that.
        outFrom = deepEnd ? least : TurnBy(true, least, by, after: false).At;
        return true;
    }

    /// <summary> In deep and further than a stroke that ends at rest goes without haste (<see cref="Sweet"/>): how much of its pace it still has as it is there, only as much as keeps
    /// it from being faster on the way; and by how many seconds it is late for what is further still, rather than faster than a quarter above its pace. </summary>
    /// <param name="way"> How far it is to there, in the animation's seconds, and <paramref name="left"/> the seconds until the climax. </param>
    /// <param name="speed"> How fast it goes now. From less than the animation's pace, as while it waited outside, it would have to be faster in the middle for it: then it is later rather than that. </param>
    private static (double Keeps, float Late) Haste(double way, float left, float runs, double speed)
    {
        var share = way / Math.Max(left * (double)runs, 1e-6);
        var (keeps, late) = share > Sweet ? (Math.Min((share - Sweet) / (Quick - Sweet), 1.0), MathF.Max((float)(way / (Quick * runs)) - left, 0f)) : default;
        var most = Math.Max(ArrivesFast * runs, speed);
        for (var tries = 0; tries < 60 && Peak(way / Math.Max(left + late, 1e-3), speed, keeps * runs) > most; tries++)
            late += LaterBy;
        return (keeps, late);
    }

    /// <summary> Pull out was taken back on the way: it goes in from where it waited. </summary>
    private bool goesBackIn;

    /// <summary> And by so much later at a time, in seconds. </summary>
    private const float LaterBy = 0.02f;

    /// <summary> How fast the clock goes at the most on a way laid as <see cref="Coming"/> has it: <paramref name="mean"/> all in all, from one speed to the other. </summary>
    private static double Peak(double mean, double first, double last)
    {
        var (bend, slope) = (3.0 * (first + last) - 6.0 * mean, 6.0 * mean - 4.0 * first - 2.0 * last);
        var at = bend < 0.0 ? -slope / (2.0 * bend) : 0.0;
        return at is > 0.0 and < 1.0 ? first - slope * slope / (4.0 * bend) : Math.Max(first, last);
    }

    /// <summary> The first end of a stroke after a moment of the animation, or the last one up to it; of the deep ends or of the others. By the round before where there is one to go by: every
    /// turn of a round is one of the next. And else by how long a stroke takes. </summary>
    private (double At, float Depth) TurnBy(bool deepEnd, double moment, double by, bool after)
    {
        if (by > 0.0)
        {
            var found = (At: after ? double.PositiveInfinity : double.NegativeInfinity, Depth: 0f);
            // A turn is only seen once it is well over: so half a stroke more than a round, and what is in there twice says the same twice.
            var since = seenAt - by - 0.5 * Period;
            for (var back = 0; TurnAt(back, out var turn) && turn.At > since; back++)
            {
                if (turn.Deep != deepEnd)
                    continue;
                var at = turn.At + by * (Math.Floor((moment - turn.At) / by) + (after ? 1.0 : 0.0));
                // Reckoned to the last bit it may come out as the moment itself.
                if (after && !(at > moment))
                    at += by;
                if (after ? at < found.At : at > found.At)
                    found = (at, turn.Depth);
            }

            if (double.IsFinite(found.At))
                return found;
        }

        var (last, period) = (deepEnd ? deep : shallow, Period);
        var then = last.At + period * (Math.Floor((moment - last.At) / period) + (after ? 1.0 : 0.0));
        if (after && !(then > moment))
            then += period;
        return (then, last.Depth);
    }

    /// <summary> The turn so many before the newest one; false where there are not so many any more. </summary>
    private bool TurnAt(int back, out (double At, float Depth, bool Deep) turn)
    {
        turn = default;
        if (back >= Math.Min(turnCount, turns.Length))
            return false;
        turn = turns[(turnCount - 1 - back) % turns.Length];
        return true;
    }

    /// <summary> The strokes of the round before are those of this one: the newest deep end and the newest of the others were there a round ago too, as deep as now. So it has been watched
    /// for more than a round, and nothing made it another since. </summary>
    private bool Repeats(double round)
    {
        var (deeps, shallows) = (false, false);
        for (var back = 0; !(deeps && shallows) && TurnAt(back, out var turn); back++)
        {
            if (turn.Deep ? deeps : shallows)
                continue;

            var like = false;
            for (var older = back + 1; !like && TurnAt(older, out var other) && other.At >= turn.At - round - SameAt; older++)
                like = other.Deep == turn.Deep && Math.Abs(other.At - (turn.At - round)) <= SameAt && MathF.Abs(other.Depth - turn.Depth) <= MathF.Max(2f * Flat, SameShare * reach);
            if (!like)
                return false;
            (deeps, shallows) = (deeps || turn.Deep, shallows || !turn.Deep);
        }

        return deeps && shallows;
    }

    /// <summary> On its way out for a pull-out: no stroke is quite as the one before, and where this one turns sooner than was to be, that is where it stays. Only a turn as clear as those of
    /// the strokes counts, and only out where they turn: slowed down, a plug that is deep goes on settling, and that is no turn. </summary>
    private void Outs(double clock, float depth, float till, float dt)
    {
        if (!float.IsFinite(depth) || till <= rests || clock < outFrom)
            return;
        if (!outs)
        {
            outs = true;
            low.Begin(clock, depth);
        }

        low.See(clock, depth, deeper: false);
        // From there on the way out is over: it goes back to that moment, from where it is and as it goes, and stays; not on up the way in.
        if (depth > low.Depth + Turn && low.Depth < shallowAim + TurnShare * reach && low.At > outFrom + 0.1 * (least - outFrom) && low.At < least)
        {
            (most, least) = (low.At + (most - least), low.At);
            (from, fromSpeed, toSpeed, fromTill, rests) = (clock, speedNow, 0.0, till + dt, till - BackIn(clock - low.At));
        }
    }

    /// <summary> On its way to where it is deepest, and as it comes to be there: what it sees of the plug goes before what it expected. A deep end it passes is where it stays if that is
    /// the one it was going to, and says when the next ones are if it was not (<see cref="Passed"/>); and there and not yet as deep as the strokes went, it goes on by
    /// <paramref name="on"/> for as long as that takes it deeper. </summary>
    /// <param name="till"> So long until the climax, in seconds; 0 once that is on. </param>
    private void Nears(double clock, float depth, double on, float till, float runs, float dt)
    {
        // Its last way in begins: from where the stroke it ends on is least deep, or from where it is as the climax begins.
        if (!wayIn && (heldFor > 0f || clock >= least || most <= from))
            (WayInBegins, wayIn, seeks, sought) = (true, true, true, 0.0);

        if (float.IsFinite(depth))
        {
            var past = MathF.Max(Turns, PastShare * reach);
            if (!rises)
            {
                lowest = MathF.Min(lowest, depth);
                if (depth > lowest + past)
                {
                    // A way in begins: what is kept of it is from here.
                    (rises, fellFor, wentCount) = (true, 0f, 0);
                    high.Begin(clock, depth);
                }
            }

            if (rises)
            {
                // The newest moment always, and before it only what is apart: so the last part of the way is in there, however slow it is and however many frames that takes.
                var apart = Math.Max(1.0 / 60.0, (most - least) / 64.0);
                if (wentCount >= 2 && Math.Abs(clock - went[(wentCount - 2) % went.Length].At) < apart)
                    went[(wentCount - 1) % went.Length] = (clock, depth);
                else
                    went[wentCount++ % went.Length] = (clock, depth);

                high.See(clock, depth, deeper: true);
                fellFor = depth < high.Depth - past ? fellFor + dt : 0f;
                // While they rest it is known where that is: nothing on the way there is another end of a stroke.
                if (fellFor >= FellFor && !rested)
                {
                    // Past a deep end.
                    (rises, lowest, fellFor) = (false, depth, 0f);
                    Passed(clock, till, runs, dt);
                }
            }

            // The climax is on and it is where it was to be. As deep as the strokes went, or going on would not take it deeper: that is where it stays. Still on its way in: on with it.
            if (seeks && heldFor > 0f && (depth >= deepAim - Press || clock >= most - Math.Max(on, SeeksNear * runs)))
            {
                if (depth < deepAim - Press && rises && depth >= high.Depth - Flat && most < seeksTill && StillGoesIn())
                {
                    var more = Math.Min(on, seeksTill - most);
                    (most, sought) = (most + more, sought + more);
                }
                else
                {
                    Stays(clock, depth);
                }
            }
        }

        if (seeks && seekFor > SeeksFor + MathF.Max(-rests, 0f))
        {
            // No further in than it came.
            if (!(depth >= deepAim - Press))
                most = Math.Min(most, Math.Max(clock, least));
            Stays(clock, depth);
        }
    }

    /// <summary> It goes on in no further. Where it went on looking and is not as deep as the strokes went, it stays where it is: what it still meant to look at lies past where it
    /// saw the plug at its deepest. </summary>
    private void Stays(double clock, float depth)
    {
        if (!(depth >= deepAim - Press))
            most -= Math.Min(sought, Math.Max(most - clock, 0.0));
        (seeks, sought, pressBack) = (false, 0.0, EasesBack());
    }

    /// <summary> It has just passed a deep end of a stroke, as it sees by the plug. The one it was going to: that is where it stays, and it goes back the little it went past. One of the
    /// strokes before that one: when the next ones are deep is reckoned from this one, which is nearer than what it went by. And where it is neither (the strokes are not what they were
    /// taken for, and it would come to rest somewhere on the way), it goes on to the next that it can still be at in time, or else back to this one. </summary>
    private void Passed(double clock, float till, float runs, float dt)
    {
        var (at, way, period) = (high.At, most - least, Period);
        // Something on the way and no deep end of a stroke, or long ago.
        if (high.Depth < shallowAim + 0.5f * reach || !(period > 0.0))
            return;

        if (clock - at > 0.5 * period)
            return;

        var strokes = Math.Round((most - at) / period);
        var off = Math.Abs(most - at - strokes * period);
        if (Math.Abs(most - at) <= 0.25 * period)
        {
            // By the round it is known to within a moment: only where this is clearly another one.
            if (!byRound || Math.Abs(most - at) > SameAt)
                Back(clock, at, way, till, dt);
            (seeks, sought, pressBack) = (false, 0.0, EasesBack());
            return;
        }

        if (byRound)
            return;

        if (strokes >= 1.0 && off <= 0.25 * period)
        {
            var shift = at + strokes * period - most;
            (most, least, seeksTill) = (most + shift, least + shift, seeksTill + shift);
            // More than a moment elsewhere: the way there is laid anew from where it is and as it goes, by the same measure as when it began.
            if (till > 0f && Math.Abs(shift) > CalmWithin)
            {
                var (keeps, late) = Haste(most - clock, till, runs, speedNow);
                (from, fromSpeed, toSpeed, fromTill, rests) = (clock, speedNow, keeps * runs, till + dt, -late);
            }

            return;
        }

        // The strokes are not what they were taken for, so when the next one is deep is a guess: only where there is time to go there calmly, and to see on the way whether it is. The
        // first of them that is not too near for the time that is left; and else back to this one, which it has seen, and there until the climax.
        var gone = Math.Max(till, 0f) * (double)runs;
        var next = at + period;
        while (next - clock < Slow * gone && next + period - clock <= Sweet * gone)
            next += period;
        if (till >= LeastFor && next - clock <= Sweet * gone)
        {
            (most, least, seeksTill) = (next, next - way, next + SeeksPast * period);
            (from, fromSpeed, toSpeed, fromTill, rests) = (clock, speedNow, 0.0, till + dt, 0f);
            (wayIn, seeks, sought) = (false, false, 0.0);
        }
        else
        {
            Back(clock, at, way, till, dt);
            (seeks, sought, pressBack) = (false, 0.0, EasesBack());
        }
    }

    /// <summary> The deep end it stays at is this one, which it has just passed. More than a moment back and before the climax, the way there is laid anew from where it is and as it
    /// goes; the little that is left else, and all of it once the climax is on, is the spring's (<see cref="Follow"/>). </summary>
    private void Back(double clock, double at, double way, float till, float dt)
    {
        var far = Math.Abs(most - at) > CalmWithin;
        (most, least) = (at, at - way);
        if (till > 0f && far)
            (from, fromSpeed, toSpeed, fromTill, rests) = (clock, speedNow, 0.0, till + dt, till - BackIn(clock - at));
    }

    /// <summary> How long it takes to go back so far, in seconds: <see cref="BackFor"/>, or as long as it takes for the animation to run back no faster than it may run on. </summary>
    private float BackIn(double way)
    {
        var span = BackFor;
        while (span < 3f && way > 0.0 && Peak(way / span, -speedNow, 0.0) > ArrivesFast * runsNow)
            span += LaterBy;
        return span;
    }

    /// <summary> The animation's pace in this frame, and as the climax began: that one falls right after it, and what is still on its way in is not to starve on it. </summary>
    private float runsNow = 1f, runsIn = 1f;

    /// <summary> On its way in it still gets deeper as the animation goes on: over the last moments of it, by at least this share of what a stroke gains on its way in. Where it does
    /// not, it is at the deep end, however deep that is this time: going on would only take it out again. </summary>
    private bool StillGoesIn()
    {
        if (wentCount < 2)
            return true;

        var newest = went[(wentCount - 1) % went.Length];
        for (var back = 2; back <= Math.Min(wentCount, went.Length); back++)
        {
            var one = went[(wentCount - back) % went.Length];
            if (newest.At - one.At >= GainsOver)
                return newest.Depth - one.Depth >= GainsShare * reach * (newest.At - one.At) / Math.Max(most - least, GainsOver);
        }

        return true;
    }

    /// <summary> How long before the moment it is held at it was still short of how deep it came by what it eases back between the pulses: from its own way in, as that is the stroke it is on.
    /// Between two frames, as a plug may go in by centimetres in one. </summary>
    private double EasesBack()
    {
        // And what was learnt of the way back while they rested was of another one.
        (rockScale, rockDeep, rockIn, rockBack, rockLess) = (1.0, float.NaN, false, 0.0, 0f);
        var (till, nearly) = (Math.Min(most, high.At), high.Depth - Press);
        (double At, float Depth) later = default;
        for (var back = 1; back <= Math.Min(wentCount, went.Length); back++)
        {
            var one = went[(wentCount - back) % went.Length];
            if (one.At > till)
                continue;
            if (one.Depth < nearly)
                return most - (later.Depth > one.Depth ? one.At + (later.At - one.At) * (nearly - one.Depth) / (later.Depth - one.Depth) : one.At);
            later = one;
        }

        return 0.0;
    }

    /// <summary> Held in deep it is not deep: it slipped out, or the stroke was not where it was thought to be. The animation goes on then, rather than standing where nothing is. Not once
    /// the two rest: they may do so for minutes, and somebody drawn anew meanwhile has nothing in for a moment. </summary>
    private bool Missed(float depth, bool resting, float dt)
    {
        if (outside || rested || (resting ? seekFor : heldFor) < Arrives || depth >= shallowAim + TurnShare * reach)
            missedFor = 0f;
        else
            missedFor += dt;
        return missedFor > MissedFor;
    }

    /// <summary> Where it is so long before the climax: one smooth way from where it was, going on as fast as it went, to where it stays; at rest as it comes to be there, or still
    /// with <see cref="toSpeed"/> of its pace where it is in deep just as the climax begins. </summary>
    private double Coming(float till)
    {
        if (till <= rests)
            return Waits(rests - till);
        // Before it began it went as it went.
        if (till > fromTill)
            return from - fromSpeed * (till - fromTill);

        var span = Math.Max(fromTill - rests, 1e-3f);
        var u = (double)(fromTill - till) / span;
        var (u2, u3) = (u * u, u * u * u);
        return (2.0 * u3 - 3.0 * u2 + 1.0) * from + (u3 - 2.0 * u2 + u) * span * fromSpeed + (3.0 * u2 - 2.0 * u3) * (outside ? least : most) + (u3 - u2) * span * toSpeed;
    }

    /// <summary> How a body that stays put goes on moving a little all the same, with the seconds it has been there. </summary>
    private static double Sways(double held) => Math.Sin(held * 2.3) * 0.65 + Math.Sin(held * 3.7 + 1.0) * 0.35;

    /// <summary> There before the climax: where it stays, and never quite still. </summary>
    private double Waits(float waited)
    {
        var way = Math.Max(most - least, 0.0);
        var grows = Math.Min(1.0, waited * 2.0);
        return outside ? least + way * AliveOut * Sways(waited) * grows : most - way * AliveLeast * 0.5 * (1.0 + Sways(waited)) * grows;
    }

    /// <summary> During the climax: deep, and in again with every pulse; or out, where it was least deep. Never quite still: a little of the animation's own movement goes on. </summary>
    private double Held(float since, float held)
    {
        var way = Math.Max(most - least, 0.0);
        var pulse = Pressed(since);
        var sways = Sways(held);
        if (outside)
        {
            // The wait before the climax goes on in it: the same sway, and the pulses come in from nothing.
            var stayed = held + Math.Max(rests, 0f);
            return least + way * (AliveOut * Sways(stayed) * Math.Min(1.0, stayed * 2.0) + 0.06 * pulse * DeformMath.SmoothStep(0f, Climax.FirstPulse, since));
        }

        if (seeks)
            return most;

        // By how deep it is and not by the clock: one animation is at its deepest for a moment, another for half a stroke, and before that many go in all at once. So it never eases back further
        // than to where it was that much less deep, and what goes on moving does so on the deep side of that: it is how far it eases back that sways, so at a pulse it is in all the way
        // and comes to be there as softly as the pulse itself does.
        // And once the last pulse is over they sink together again: half of that is gone while they rest.
        var back = Math.Clamp(pressBack, 0.04 * way, 0.3 * way) * (1.0 - 0.5 * DeformMath.SmoothStep(Climax.ClimaxFor, Climax.ClimaxFor + SinksFor, since));
        // Come to rest with no pulse to begin with, it eases back as softly.
        if (!float.IsNaN(joins))
            back *= DeformMath.SmoothStep(0f, SinksFor, held);
        var alive = Math.Min(back, Math.Max(Alive * back, AliveLeast * way)) * 0.5 * (1.0 + sways) * Math.Min(1.0, held * 2.0);
        var eased = (1.0 - pulse) * (back - alive);
        var rocks = DeformMath.SmoothStep(Climax.ClimaxFor, Climax.ClimaxFor + RocksIn, since);
        if (!(rocks > 0f))
            return most - eased;

        // While they rest: on a little, in and back. By the round's own time, which the two screens and whoever watches have alike, so all of them see the same.
        var swing = (pressBack > 0.0 ? Math.Clamp(pressBack, 0.04 * way, RocksMost * way) : RocksUnknown * way) * rockScale;
        if (!float.IsNaN(joins))
            swing *= DeformMath.SmoothStep(0f, SinksFor, held);
        return most - (eased + (swing * Rocks(since - Climax.ClimaxFor) - eased) * rocks);
    }

    /// <summary> While they rest and it goes in and back: where the plug is less deep by that than between the pulses, it goes back less far from here on. How far back that is on
    /// the animation's clock was reckoned from its way in, and that was not always seen, or was another way than this. Against how deep it was when it was last in all the way, as
    /// a plug that stays goes on settling. How deep it is goes with about the square of how far back it is, near where it is deepest. </summary>
    /// <param name="since"> How far into the climax the moment was that <paramref name="depth"/> is of. </param>
    private void Learns(float depth, float since)
    {
        if (!float.IsFinite(depth) || since < Climax.ClimaxFor)
            return;

        var back = Rocks(since - Climax.ClimaxFor);
        if (back < RocksInAt)
        {
            // In all the way again. It went back and that showed too little for how far back it was: something made it go less far that is over, and it takes that back.
            if (!rockIn && rockBack > 2.0 * RocksInAt && rockLess < RocksShort * Press * rockBack * rockBack)
                rockScale = Math.Min(1.0, rockScale * RocksMore);
            (rockDeep, rockIn, rockBack, rockLess) = (rockIn && rockDeep > depth ? rockDeep : depth, true, 0.0, 0f);
            return;
        }

        rockIn = false;
        var less = rockDeep - depth;
        if (!float.IsFinite(less))
            return;

        (rockBack, rockLess) = (Math.Max(rockBack, back), MathF.Max(rockLess, less));
        if (less > Press)
            rockScale *= Math.Max(Math.Sqrt(Press / less), 1.0 - RocksLessFast);
    }

    /// <summary> How far back it is so long into the rest, from 0, in all the way, to 1. Now a little longer and now shorter, now further and now less far; quicker where it is back
    /// than where it is in, so it is in for most of the time. </summary>
    internal static double Rocks(double rested)
    {
        var turn = Math.Tau * rested / RocksEvery;
        var uneven = turn + 0.4 * Math.Sin(0.31 * turn + 0.7);
        var far = 0.8 + 0.2 * Math.Sin(0.17 * turn + 2.1);
        return 0.5 * (1.0 + Math.Cos(uneven + RocksLingers * Math.Sin(uneven))) * far;
    }

    /// <summary> How far it is pressed in this far into the climax, 0 to 1: all the way as it begins and at each pulse, and back between them, as the floating friend is
    /// (<see cref="InAndOut.Pressed"/>). But one curve without a corner where the first pulse takes over from the easing back: whole bodies move by it, and a corner in it is a jolt. </summary>
    private static double Pressed(float since)
    {
        var back = since < Climax.FirstPulse ? (double)DeformMath.SmoothStep(0f, Climax.FirstPulse, since) : 1.0;
        foreach (var at in Climax.PulseAt)
        {
            var off = (since - at) / InAndOut.PressFor;
            back *= 1.0 - Math.Exp(-off * off);
        }

        return 1.0 - back;
    }

    /// <summary> Learns the strokes: where on the animation's clock they turn, at the deep end and at the other. </summary>
    private void Watch(double clock, float depth)
    {
        if (!float.IsFinite(depth))
        {
            // Nothing reads as in. For a moment that is no end of the strokes: where a plug is all the way in, the engine's hold on it may dip for a frame or two. For longer it is.
            if (double.IsNaN(seenAt) || clock < seenAt || clock - seenAt > Gap)
            {
                Forget(clock, depth);
                seenAt = double.NaN;
            }

            return;
        }

        // Another animation, or a moment that is not after the last: what was seen says nothing any more.
        if (double.IsNaN(seenAt) || clock < seenAt || clock - seenAt > 0.6)
        {
            Forget(clock, depth);
            seenAt = clock;
            return;
        }

        seenAt = clock;
        high.See(clock, depth, deeper: true);
        low.See(clock, depth, deeper: false);
        if (goesIn && depth < high.Depth - Turn)
        {
            (deepFirst, deepBefore, deep) = (deepBefore, deep, (high.At, high.Depth));
            Saw(deep, deepEnd: true);
            goesIn = false;
            low.Begin(clock, depth);
            reach = MathF.Max(deep.Depth - shallow.Depth, 0f);
            var (period, before) = (deep.At - deepBefore.At, deepBefore.At - deepFirst.At);
            // As long from one deep end to the next as the time before, and as long between the other ends: only then is it known when the next ones are.
            known = deepFirst.At > 0.0 && shallow.At > deepBefore.At && shallowBefore.At > 0.0 && period is >= Quickest and <= Slowest && reach >= Least
                && Math.Abs(period - before) <= Even * Math.Max(period, before) && Math.Abs(shallow.At - shallowBefore.At - period) <= Even * period;
        }
        else if (!goesIn && depth > low.Depth + Turn)
        {
            (shallowBefore, shallow) = (shallow, (low.At, low.Depth));
            Saw(shallow, deepEnd: false);
            goesIn = true;
            high.Begin(clock, depth);
            if (deep.At > 0.0)
                reach = MathF.Max(deep.Depth - shallow.Depth, 0f);
        }
        else if (deep.At > 0.0 && clock - deep.At > (deepBefore.At > 0.0 ? 2.5 * Math.Max(deep.At - deepBefore.At, Quickest) : 1.35 * Slowest))
        {
            // No turn where one was long due: these are no strokes any more, or far smaller ones. Also after a single deep end: where the watching began stands for the other end
            // until one is seen, and that may lie far below the strokes (the way in at the start of an animation), so that none of them is a turn. It begins anew from here.
            Forget(clock, depth);
        }
    }

    /// <summary> A turn that was seen. Not the first after the watching began: that is where it began, and no turn of a stroke. </summary>
    private void Saw((double At, float Depth) turn, bool deepEnd)
    {
        if (fresh)
            fresh = false;
        else
            turns[turnCount++ % turns.Length] = (turn.At, turn.Depth, deepEnd);
    }
}
