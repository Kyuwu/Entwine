using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary> The animation that plays on the bodies of the scene: who has which part, and how fast its clock goes.
/// The service says what to play, and the deformer lays it in the render hook. Bodies go by name, so one that is drawn anew goes on. </summary>
internal sealed partial class AnimLayer
{
    /// <summary> What Sync, Line up and the menu say while they leave the two alone. </summary>
    public const string Words = "An animation plays.";

    /// <summary> How long a body has to be another one than the animation was made to measure for before that counts, in seconds: one that is drawn anew changes a few times in a moment. </summary>
    private const float AnotherFor = 0.4f;

    private readonly AnimPlay play = new();
    private readonly string[] names = new string[AnimPlay.Most];
    private readonly Member?[] on = new Member?[AnimPlay.Most];
    private readonly AnimBody[] fits = new AnimBody[AnimPlay.Most];
    private float another;

    // What is to begin once somebody else has left the place it needs.
    private IReadOnlyList<FittedMotion>? next;
    private string[] nextNames = [];
    private AnimBody[] nextFits = [];
    private AnimSpots nextSpots;

    private readonly AnimSight sight = new();
    private readonly Strides strides = new();

    private float share, shareVelocity;

    /// <summary> How fast it goes over to the pace that two screens have together: two thirds of the way in this time, in seconds. </summary>
    private const float SharedEase = 0.15f;

    public AnimLayer() => Array.Fill(names, string.Empty);

    /// <summary> Why nothing is laid any more, in words for the log; null while it works. </summary>
    public string? Failure { get; private set; }

    /// <summary> It plays, or is about to: not stopped. </summary>
    public bool Plays => play.Playing || next != null;

    /// <summary> Somebody is still shown in it, if only on the way back. </summary>
    public bool Shows => play.Shows || next != null || Guest.Shows;

    /// <summary> How far its clock is, in its own seconds; and how fast that goes: 1 as it was made. </summary>
    public double Clock => play.Clock;

    /// <summary> And how far it will be in the frame that comes, for telling a pair and for what they say: seen from between two frames the clock is a frame behind, and that is another time on a screen
    /// that makes thirty a second than on one that makes a hundred. </summary>
    public double Soon => play.Clock + step;
    private double step;
    public float Speed { get; private set; } = 1f;

    /// <summary> After how many of its seconds everybody begins again together, 0 for never (<see cref="AnimPlay.Round"/>). </summary>
    public double Round => play.Round;

    /// <summary> How long its longest part is, in its own seconds. </summary>
    public double Longest => play.Seconds;

    /// <summary> How fast this screen alone would let it run: the user's own speed, or intimate mode's pace. For telling a pair, so it says where that is going and not how far on the way it is:
    /// their screen takes the same steps a moment later, and the two would each correct the other on the way. </summary>
    public float Wish { get; private set; } = 1f;

    /// <summary> How fast it has to go while it is played with a pair, for both screens to be at the same place in it; null for as this screen alone has it. </summary>
    public float? Shared { get; set; }

    /// <summary> The one of the two who is only drawn where the other stands: with a pair, an actor, or two companions. </summary>
    public AnimGuest Guest { get; } = new();

    /// <summary> How the two are made that a pair would like to play an animation on, whatever plays or is chosen meanwhile. </summary>
    public AnimSight Pair { get; } = new();

    /// <summary> And for the pictures. </summary>
    public AnimSight Seats { get; } = new() { Builds = true };

    /// <summary> The other one of the two it plays on, by name; empty while it plays on nobody or on the user alone, and in a dance, where whoever dances along stands on a spot of their own. </summary>
    public string With => Together && play.Playing && play.People == 2 && next == null ? names[1] : string.Empty;

    /// <summary> What the strokes of two others in it sound like here, for whoever watches them; and the socket and the place they were heard in last. </summary>
    public Sound.SoundDirector Strokes { get; } = new();
    public SocketState? StrokesIn;
    public Vector3 StrokesAt;

    /// <summary> How hard a stroke of the two landed in the last step, 0 for none: for the voice of a round of theirs (Deformer.RoundSounds). </summary>
    public float StrokesHard;
    public bool StrokesLand;

    /// <summary> The two it plays on right now, as they are on this screen; null for either while it does not. </summary>
    public (Member? One, Member? Other) Two => play.Playing && play.People == 2 && next == null ? (Playing(names[0]), Playing(names[1])) : default;

    /// <summary> How the two are set apart by hand in what plays: it stays as it was until the next one begins. </summary>
    public AnimApart Apart { get; } = new();

    /// <summary> How fast it goes while no pace is set: as the user set the speed of their own animations. </summary>
    public float Rest { get; set; } = 1f;

    /// <summary> How fast time goes for those it plays on, where that is not the user: 0 in a still group pose. </summary>
    public float World { get; set; } = 1f;

    /// <summary> One of the bodies it plays on has other bones or another size than it was made to measure for, and has had them for a moment. </summary>
    public bool Another => another > AnotherFor;

    /// <summary> Where the user's own body stood when it was last laid, and the way it faced (radians); not finite before. </summary>
    public (Vector3 At, float Facing) Spot { get; private set; } = (new Vector3(float.NaN), 0f);

    /// <summary> Which opening it is made for (a ready-made one, <see cref="PartTemplates"/>), empty for none; who goes in and who takes. </summary>
    public string Opening { get; private set; } = string.Empty;
    public string Gives { get; private set; } = string.Empty;
    public string Takes { get; private set; } = string.Empty;

    /// <summary> Who of the two is outside while it stands still there; empty for one that never does. </summary>
    public string OutGives { get; private set; } = string.Empty;

    // ---- the bodies, before it can be made to measure ----

    /// <summary> It is still asked how some bodies are made. </summary>
    public bool Asks => sight.Asks;

    /// <summary> Asks how these bodies are made, and forgets who was asked for before: seen at the next frame that has them all drawn. </summary>
    public void Ask(params string[] who) => sight.Ask(who);

    /// <summary> The bodies asked for, in that order, once: null while they were not all seen. </summary>
    public AnimBody[]? TakeSeen() => sight.Take();

    /// <summary> Whether an animation may ever be laid on this body, everyday ones too: not on a Lalafell or a child, and not on one of which that was not read. </summary>
    internal static bool TakesPart(Member member) => !member.NoAdult && !Bodies.TakesNoPart(member.Race);

    // ---- playing ----

    /// <summary> Plays this instead of what plays; everybody goes there softly from how they are shown.
    /// "goesOn": the same animation with other parts or bodies, so it stays at its moment. Otherwise it begins "at" so many seconds. </summary>
    public void Begin(IReadOnlyList<FittedMotion> cast, string[] who, AnimBody[] bodies, bool goesOn = false, double? at = null, AnimSpots spots = default)
    {
        if (Failure != null)
            return;

        (next, another) = (null, 0f);
        for (var i = 0; i < who.Length; i++)
        {
            // Somebody else is still on their way out of this place, and would snap there: they go first.
            if (names[i].Length == 0 || names[i] == who[i] || !play.ShowsOn(i))
                continue;

            play.Stop();
            (next, nextNames, nextFits, nextSpots) = (cast, who, bodies, spots);
            return;
        }

        for (var i = 0; i < who.Length; i++)
            (names[i], fits[i]) = (who[i], bodies[i]);
        if (goesOn && play.Playing)
        {
            play.Swap(cast);
            spots = spots with { Apart = Apart.Kept, Host = Apart.Host };
            // Whoever gave may take now: a last thrust that is on knows nothing of these parts.
            thrust.Reset();
        }
        else
        {
            var held = spots is { Held: true, Out: not null };
            play.Start(cast, held ? spots.Out : at);
            thrust.Reset();
            still.Reset();
            (came, started, unsaid) = (false, false, 0f);
            if (held)
                still.Begin(spots.Out!.Value);
            Turn++;
        }

        // Parts changed, it stands where it stood.
        outAt = spots.Out ?? (goesOn ? outAt : null);
        OutGives = spots.Gives ?? (goesOn ? OutGives : string.Empty);

        var moved = spots.IMove ? 0 : 1;
        Apart.Begin(spots, cast.Count == 2 ? cast[moved].Far * bodies[moved].Size : 0f);
    }

    /// <summary> What sounds and shows of it now is over at once, and comes up anew as it goes on: other sounds and effects belong to it from here on. </summary>
    public void SoundsAnew() => Turn++;

    /// <summary> Nobody else is on their way out of the places these two would have, so they can begin at once. </summary>
    public bool FreeFor(string[] who, string guest)
    {
        for (var i = 0; i < who.Length; i++)
        {
            if (names[i].Length > 0 && names[i] != who[i] && play.ShowsOn(i))
                return false;
        }

        return Guest.FreeFor(guest);
    }

    // ---- the last thrust toward a climax ----

    private readonly LastThrust thrust = new();
    private Companions.StrokeCue coming;
    private int comingAge = int.MaxValue;

    /// <summary> For how many frames what was last said of a climax counts: said every frame while intimate mode goes on, and nothing of it must stay when that stops saying it. </summary>
    private const int ComingKeeps = 3;

    /// <summary> How a climax of the two in it comes near, as the round of intimate mode has it; nothing outside of one. To be said every frame. </summary>
    public Companions.StrokeCue Coming
    {
        get => comingAge <= ComingKeeps ? coming : default;
        set => (coming, comingAge) = (value, 0);
    }

    // ---- standing still outside ----

    private readonly OutHold still = new();
    private double? outAt;
    private bool pauses, pausesMine, started;
    private int pausesAge = int.MaxValue;
    private float unsaid;

    /// <summary> How long it takes back to that moment from anywhere in it, and how long it stands still with nobody saying that it is to, in seconds: then it goes on by itself. </summary>
    private const float OutFor = 0.9f, UnsaidMost = 1.5f;

    /// <summary> The switch for it is on, here and on the screen of a pair it is played with: off in the middle of one, it goes on by itself. Said every frame by whoever plays it. </summary>
    public bool Pauses { get; set; } = true;

    /// <summary> It can stand still outside: between two of whom one can go into the other, and both screens do. </summary>
    public bool MayPause => Pauses && outAt != null && play.Playing && play.People == 2 && !Along && next == null;

    /// <summary> It stands still outside; and the same or on its way back to its own pace from there. </summary>
    public bool Paused => still.Holds;
    public bool PausedOrStarts => still.On;

    /// <summary> Whether it is to stand still outside, as the round of the two has it. To be said in every frame of one. </summary>
    /// <param name="mine"> That it goes on now is the user's own doing: then this screen says where the two go on from. </param>
    public void Pause(bool outside, bool mine = false) => (pauses, pausesMine, pausesAge) = (outside, mine, 0);

    /// <summary> True once, after it went on by the user's own doing. </summary>
    public bool TakeStarted()
    {
        var was = started;
        started = false;
        return was;
    }

    /// <summary> Stands still, begins to, or lets go: by what was said last. </summary>
    private void StandStill(float span)
    {
        var said = pausesAge <= ComingKeeps;
        unsaid = said ? 0f : unsaid + span;
        if (said && pauses && !still.Holds && MayPause && !play.Leads)
        {
            still.Begin(outAt!.Value);
            play.Jump(outAt.Value, OutFor);
        }
        else if (still.Holds && (!Pauses || (said ? !pauses : unsaid > UnsaidMost)))
        {
            still.LetGo();
            // Gone on with nobody saying so, it only goes after the clock of the two, as it is.
            started = Pauses && said && pausesMine;
        }

        if (still.On)
            thrust.Reset();
    }

    private int afterAge = int.MaxValue;

    /// <summary> The climax of the two in it is over and they have not gone on, whether the animation rests then or not. To be said in every frame that is so, as <see cref="Coming"/> is. </summary>
    public bool Afterwards
    {
        get => afterAge <= ComingKeeps;
        set => afterAge = value ? 0 : int.MaxValue;
    }

    /// <summary> The last thrust before a climax is the animation's to make (<see cref="LastThrust"/>): the user's switch. </summary>
    public bool LastThrusts { get; set; } = true;

    /// <summary> It is on its last thrust, or held at the end of that. </summary>
    public bool Thrusts => thrust.On;

    /// <summary> And that is where it stays, until the two go on after the climax: for telling whoever watches them (RoundWire.Has.Rests). </summary>
    public bool Stays => thrust.Holding;

    /// <summary> The climax is over and the two rest where that ended, held still, until they go on; and the same while they slowly begin again. </summary>
    public bool Rests => thrust.Rests;
    public bool Rested => thrust.Rested;

    /// <summary> Where the clock that two screens share is to be, for this one to be on it once it goes on out of the rest: a little behind where it is held, as it begins slowly. </summary>
    public double GoesOnAt => Soon - (still.On ? still.Lags(Wish) : thrust.Lags(Wish));

    /// <summary> Whoever plays this says that they rest: it comes to rest here too, also where this screen saw nothing of their last thrust. </summary>
    public bool TheyRest { get; set; }

    /// <summary> It is still to come to rest here: until it has, it goes at the pace of the two and hurries after no clock, nor waits for one. </summary>
    public bool ToRest { get; private set; }

    /// <summary> What plays was on during the climax the two rest from. One begun after it is another one and goes on, slowly, until they go again. </summary>
    private bool came;

    /// <summary> The climax is over and the two rest, outside. </summary>
    private bool restsOut;

    /// <summary> Which way in is, as the user's body stands, and whether it is the user's own that is in: from the last step in which one was while the last thrust was not on. Kept against the body it
    /// turns with the two; and once the last thrust is on it stays what it was, as with a pull-out the plug is kept out, and another of theirs may be all that is left to see. </summary>
    private Vector3 inward;
    private bool userGives, byPose;
    private int otherFor;

    /// <summary> The depth is read another way only once it has been for this many frames: for a frame or two another plug may be the deepest, and what was learnt of the strokes is
    /// not to be forgotten for that. </summary>
    private const int OtherFor = 3;

    /// <summary> How deep the one of the two is in the other, in metres; not a number while nothing is, and in one for one person or with somebody along. </summary>
    private float SeeDepth()
    {
        if (play.People != 2 || Along || on[0] is not { } user || on[1] is not { } other)
            return float.NaN;

        var (way, gives) = (Vector3.Zero, false);
        var depth = LastThrust.DepthOf(user, other, ref way, ref gives, out var posed);
        if (float.IsFinite(depth) && !thrust.On && Kept() is { Editor: { Ready: true } editor })
            (inward, userGives) = (Vector3.Transform(way, Quaternion.Conjugate(editor.RootRotation)), gives);

        // By the pose where the engine follows the strokes, and else by the plug itself: when that becomes the other, what was learnt of the strokes is of another measure. Until it
        // has stayed the other, nothing is read: a frame or two of nothing is no end of the strokes.
        if (!float.IsFinite(depth))
            return depth;
        if (posed == byPose)
        {
            otherFor = 0;
            return depth;
        }

        if (++otherFor < OtherFor)
            return float.NaN;
        (byPose, otherFor) = (posed, 0);
        if (!thrust.On)
            thrust.Reset();
        return depth;
    }

    /// <summary> How far the hips of this one of the two have to go for it to be out while it is pulled out, in the world (<see cref="LastThrust.Draw"/>). The way in stays what it
    /// was for as long as the last thrust is on. </summary>
    private Vector3 Draws(int person)
    {
        // Drawn anew that one is not there for a moment, and the way in stays what it was meanwhile.
        if (Kept() is { Editor: { Ready: true } editor })
            userTurn = editor.RootRotation;
        return thrust.Draw(Vector3.Transform(inward, userTurn), (person == 0) == userGives);
    }

    private Quaternion userTurn = Quaternion.Identity;

    /// <summary> Whose facing the way in is kept against: the user's, unless the user is only drawn at the pair's spot. Then it is the pair's,
    /// as the user is turned along with them every frame. </summary>
    private Member? Kept()
    {
        if (Guest.Shows && Guest.Name.Length > 0 && names[0] == Guest.Name && on[1] is { } host)
            return host;
        return on[0];
    }

    /// <summary> Time goes on by a frame: as the last thrust has it while that is on, and else at the animation's own pace. </summary>
    private void Go(float dt, float runs)
    {
        var span = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        if (play.Leads)
            thrust.Reset();

        // With a pair each screen makes its own last thrust, and goes back to their shared clock after it. Switched off halfway, it lets go softly.
        // Not in slow motion. Two who rest after the climax go on resting through it.
        var says = LastThrusts ? Coming : default;
        var resting = says.On && says.Since >= Climax.ClimaxFor;
        came = says.Coming || says.On && (came || !resting) || came && Afterwards;
        thrust.MayJoin = came || TheyRest;
        StandStill(span);
        restsOut = resting && still.Holds;
        if (still.On)
        {
            ToRest = false;
            play.Go(still.Step(play.Clock, Speed * runs, runs > 0f ? span : 0f), span);
            return;
        }

        ToRest = resting && thrust is { MayJoin: true, On: false };
        var cue = resting || runs <= 0f || Speed * runs >= PaceModel.Least ? says : default;
        if (!play.Leads && (LastThrusts || thrust.On) && thrust.Step(play.Clock, SeeDepth(), cue, Speed * runs, runs > 0f ? span : 0f, play.Round) is { } moment)
        {
            if (thrust.WayInBegins)
                play.HearAgain();
            // The hit of that stroke is told as it lands, and not once the hips have done pressing in.
            if (thrust.Lands && (userGives ? on[0] : on[1]) is { } gives)
                gives.ThrustLanded = true;
            play.Go(moment, span);
        }
        else
        {
            play.Step(dt, Speed * runs);
        }
    }

    /// <summary> Another number for every animation that begins, for whoever plays its sounds; and whether one is on that may be heard. </summary>
    public int Turn { get; private set; }
    public bool Sounds => play.People > 0 && Failure == null;

    private readonly Vector3[] heardAt = new Vector3[AnimPlay.Most];

    /// <summary> Where somebody in it is drawn, a little over the ground, in the world. </summary>
    public Vector3 PlaceOf(int person) => heardAt[person];

    /// <summary> The body somebody in it has, by its number; 0 for nobody. </summary>
    public int BodyOf(int person) => person < on.Length && on[person] is { } who ? who.Race : 0;

    /// <summary> The sounds that came up since this was last asked, and who of the animation makes them. </summary>
    public void TakeSounds(List<(int Person, SoundCue Cue)> into) => play.TakeSounds(into);

    /// <summary> The effects that came up since this was last asked, and who of the animation makes them. </summary>
    public void TakeEffects(List<(int Person, EffectCue Cue)> into) => play.TakeEffects(into);

    /// <summary> The effects that are out, each to be told where it is. </summary>
    public List<EffectSpot> Spots { get; } = new();

    /// <summary> Somebody in it takes no part in anything for adults. </summary>
    public bool Shy
    {
        get
        {
            for (var i = 0; i < play.People && i < on.Length; i++)
            {
                if (on[i] is { NoAdult: true })
                    return true;
            }

            return false;
        }
    }

    /// <summary> Once a frame, after everything is where it ends up: where the effects that are out go. </summary>
    public void Place()
    {
        foreach (var spot in Spots)
        {
            if (spot.Person >= on.Length || on[spot.Person] is not { Animated: true, Editor: { Ready: true } editor })
                continue;
            if (play.TimeIn(spot.Person, spot.Cue, out var time))
                spot.Time = time;

            var (at, turn) = spot.On.Of(spot.Time);
            var bone = spot.On.Bone == AttachPoints.Feet.Bone ? default : editor.Find(spot.On.Bone);
            if (spot.On.Bone != AttachPoints.Feet.Bone && bone.Valid && editor.TryGet(bone, out var held))
                (at, turn) = (held.Pos + Vector3.Transform(at, held.Rot), held.Rot * turn);

            at += Vector3.Transform(spot.Cue.Off, turn);
            (spot.At, spot.Turn, spot.Size) = (editor.ToWorld(at), Quaternion.Normalize(editor.RootRotation * turn * spot.Cue.Turn), spot.Cue.Size * MathF.Abs(editor.RootScale.Y));
            spot.Known = float.IsFinite(spot.At.X + spot.At.Y + spot.At.Z) && float.IsFinite(spot.Turn.X + spot.Turn.Y + spot.Turn.Z + spot.Turn.W);
        }
    }

    /// <summary> Says which opening it is made for, for as long as it plays; empty for none. </summary>
    public void Meant(string opening, string gives, string takes) => (Opening, Gives, Takes) = (opening, gives, takes);

    /// <summary> Everybody goes back to what the game has them do. </summary>
    public void Stop()
    {
        (next, Shared, Along, outAt) = (null, null, false, null);
        play.Stop();
        still.Reset();
        Guest.Stop();
        Meant(string.Empty, string.Empty, string.Empty);
        sight.Forget();
    }

    /// <summary> Lets go of everybody at once: the bodies are gone, or Entwine is. </summary>
    public void Drop()
    {
        Stop();
        play.Drop();
        thrust.Reset();
        still.Reset();
        Guest.Drop();
        Array.Fill(names, string.Empty);
        Array.Clear(on);
        (share, shareVelocity, Speed) = (0f, 0f, Rest);
    }

    /// <summary> Something in it went wrong: it lets go, and lays nothing any more until Entwine is loaded again. </summary>
    public void Fail(string why)
    {
        Failure ??= why;
        Drop();
    }

    /// <summary> Once a frame, before <see cref="Frame"/> or after it: the pace of intimate mode while it is on, eased to and back from. <paramref name="goal"/>: what that is on its way to, where it is
    /// going over from one to another. </summary>
    public void Pace(bool paced, float pace, float dt, float? goal = null)
    {
        share = Math.Clamp(DeformMath.Ease(share, paced ? 1f : 0f, ref shareVelocity, dt, PaceModel.EaseFor), 0f, 1f);
        Wish = paced ? PaceModel.Clamp(goal ?? pace) : Rest;
        if (Shared == null)
            Speed = Rest + (PaceModel.Clamp(pace) - Rest) * share;
    }

    /// <summary> Once a frame, right after the editors began: moves the clock on and lays everybody as the animation has them now.
    /// "time" is how fast the game goes, 0 in a still group pose. "other": this one is somebody else's, so bodies that are taken already are left alone. </summary>
    public void Frame(IReadOnlyList<Member> members, float dt, float time = 1f, bool other = false)
    {
        step = 0.0;
        comingAge = Math.Min(comingAge, ComingKeeps) + 1;
        afterAge = Math.Min(afterAge, ComingKeeps) + 1;
        pausesAge = Math.Min(pausesAge, ComingKeeps) + 1;
        for (var i = 0; !other && i < members.Count; i++)
        {
            members[i].Animated = members[i].Laid = members[i].Everyday = members[i].Waits = members[i].Still = members[i].Spent = false;
            members[i].FaceMoves = members[i].FaceMoved = false;
            members[i].Strides = 0f;
            members[i].NotDrawn();
            members[i].SpentTime = 1f;
        }

        if (Failure != null)
            return;

        if (sight.Asks)
            sight.Look(members);
        if (Pair.Asks)
            Pair.Look(members);
        if (Seats.Asks)
            Seats.Look(members);
        if (next != null && !play.Shows)
            Begin(next, nextNames, nextFits, spots: nextSpots);
        if (!play.Shows)
            return;

        if (Shared is { } both)
            Speed += (both - Speed) * (1f - MathF.Exp(-(float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f) / SharedEase));

        // Looked at before anybody is laid. Where one of them is drawn as a body that takes no part, as after a redraw, it is over for all in this same frame, without a way back.
        for (var i = 0; i < names.Length; i++)
        {
            if (names[i].Length == 0)
                continue;

            on[i] = Find(members, names[i]);
            if (other && on[i] is { Laid: true } or { Animated: true })
            {
                Drop();
                return;
            }

            if (!play.ShowsOn(i) || on[i] is not { Editor.Ready: true } drawn || TakesPart(drawn) || LetGoOf(i))
                continue;

            Drop();
            return;
        }

        // Before anybody is laid: after that the legs of whoever walks are the animation's.
        strides.See(Steps && play.Carries && Walker() is { Posed: false } walker ? walker.Editor : null, dt);
        step = -play.Clock;
        var runs = float.IsFinite(time) ? Math.Clamp(time, 0f, 1f) : 1f;
        Go(dt, runs);
        step += play.Clock;
        Apart.Step(dt);
        var changed = false;
        for (var i = 0; i < names.Length; i++)
        {
            if (names[i].Length == 0 || on[i] is not { Editor: { Ready: true } editor } member)
                continue;

            // Nothing has begun while it stands still: not once a climax is coming or on, which is felt wherever the plug is. Pulled out for a climax nothing strokes either: what
            // is kept out lies as it has to now, and is not held turned as it had to be on the way out.
            strides.Floor = Floor(member, i);
            var laid = play.Lay(i, editor, play.People == 2 ? Apart.ShownOf(user: i == 0) : default, steps: strides);
            play.Tell(i, member, laid, still.Holds && Coming is { Coming: false, On: false }, still.Holds || thrust.Clears > 0f);
            play.Face(i, editor, member);
            member.Strides = play.WalksOn(i);
            if (!member.Animated)
                continue;

            // Pulled out, the animation often has it a little in still. Nobody is moved for that: the engine has one of the two draw the hips back, feet and hands where they are.
            if (play.People == 2 && on[1 - i] is { } withWhom)
                (member.DrawnWay, member.DrawnGives, member.DrawnWith) = (Draws(i), (i == 0) == userGives, withWhom);

            // Held still they are no statues: out of breath, both of them, for as long as time goes on for them.
            (member.Spent, member.SpentTime) = (thrust.Rests || restsOut, runs);
            SayEdits(i);
            heardAt[i] = editor.GameRootPosition + new Vector3(0f, 0.8f, 0f);
            changed |= member.Race != fits[i].Bones.Model || editor.BonesIn(0) != fits[i].Bones.Names.Length || MathF.Abs(editor.RootScale.Y - fits[i].Size) > 0.01f;
            if (member.IsLocal)
                Spot = (editor.GameRootPosition, LineUpMath.Yaw(editor.GameRootRotation));
        }

        another = changed ? another + (float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f) : 0f;
    }

    /// <summary> Whoever carries the other one walks on their own legs while the two go on: the user's switch. </summary>
    public bool Steps { get; set; } = true;

    /// <summary> How much higher the ground is under whoever walks than under this one, by where the two are drawn without their shoes. A companion with longer legs of its own
    /// is drawn that much higher; whoever is drawn at the other's spot stands on the same ground. </summary>
    private float Floor(Member member, int person)
    {
        if (Walker() is not { Editor: { Ready: true } theirs } walker || ReferenceEquals(walker, member) || Guest.Shows && names[person] == Guest.Name || member.Editor is not { } own)
            return 0f;

        var apart = theirs.RootPosition.Y - walker.Lift - (own.RootPosition.Y - member.Lift);
        return float.IsFinite(apart) ? Math.Clamp(apart, -LinkEngine.LiftMost, LinkEngine.LiftMost) : 0f;
    }

    /// <summary> Whose own steps the two go by: of the one at whose spot the other is drawn, and else the user, as a companion is put where they are. </summary>
    private Member? Walker()
    {
        var host = Guest.Shows && Array.IndexOf(names, Guest.Name) >= 0 ? Array.IndexOf(names, Guest.Host) : 0;
        return on[Math.Max(host, 0)];
    }

    /// <summary> Once a frame after <see cref="Frame"/>, before the engine's step: whoever is only drawn where the other one stands goes there (<see cref="AnimGuest"/>). </summary>
    public void Place(Member? host, Member? guest, float dt)
    {
        if (Failure == null && Guest.Name.Length > 0)
            Guest.Place(host, guest, OnFeet(Guest.Name), dt);
    }

    /// <summary> Somebody of this name is shown in it, if only on the way back, or is about to be. </summary>
    public bool Has(string name)
    {
        for (var i = 0; name.Length > 0 && i < names.Length; i++)
        {
            if (names[i] == name && play.ShowsOn(i))
                return true;
        }

        return next != null && Array.IndexOf(nextNames, name) >= 0 || Guest.Shows && Guest.Name == name;
    }

    /// <summary> The body of this name that it plays on this frame; null when it does not. </summary>
    public Member? Playing(string name)
    {
        for (var i = 0; name.Length > 0 && i < names.Length; i++)
        {
            if (names[i] == name && on[i] is { Animated: true } member)
                return member;
        }

        return null;
    }

    /// <summary> By what is played, or about to be, somebody stands on their own feet in it (<see cref="FittedMotion.OnFeet"/>). </summary>
    public bool OnFeet(string name)
    {
        var at = Array.IndexOf(next != null ? nextNames : names, name);
        return at >= 0 && (next != null ? next[at] : play.MotionOf(at)) is { OnFeet: true };
    }

    internal static Member? Find(IReadOnlyList<Member> members, string name)
    {
        for (var i = 0; i < members.Count; i++)
        {
            if (string.Equals(members[i].Label, name, StringComparison.Ordinal))
                return members[i];
        }

        return null;
    }
}
