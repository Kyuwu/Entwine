using System;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Bones;
using Entwine.Cum;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace Entwine.Companions;

/// <summary> The thing that circles the user, as its card shows it. </summary>
internal readonly record struct OrbiterView(bool Out, bool Shown, string Note);

/// <summary> The little thing that circles the user: summoned and sent away from the Companions tab, on this screen alone. It is no companion:
/// it is in no list pairs are told of, has no body to touch, and takes none of the companions' places. </summary>
internal sealed unsafe class OrbiterService : IDisposable
{
    /// <summary> How long after the game's effect it comes, and the longest it may take to be gone, in milliseconds. </summary>
    private const long ComesAfter = 350, GoneAtMost = 1500;

    private readonly Plugin plugin;
    private readonly OrbiterBody body;
    private readonly Orbit orbit = new();
    private readonly Flight flight = new();
    private readonly CumStandInPose pose = new();
    private readonly ActorSlot actor = new();
    private readonly BoneSlot chest = new() { Name = "j_sebo_c" }, head = new() { Name = "j_kao" };
    private readonly Stopwatch clock = Stopwatch.StartNew();

    private volatile bool asked;
    private OrbiterModel? current;
    private bool leaving, ready, announced, disposed;
    private long leftAt, readyAt, lastFrame;
    private float seconds;

    /// <summary> Where it showed last: on its round, on its way or in the hand. </summary>
    private Vector3 shownAt;

    /// <summary> The hand it goes to, and until when it takes no other: a short emote would have it fly to and fro. </summary>
    private bool rightHand = true;
    private long handAgainAt;
    private float handSize = 1f;
    private const long HandWaitMs = 600;
    private string broken = string.Empty;

    /// <summary> The model of the user's own, read from its file away from the game's thread, and read again once that file changes. </summary>
    private OrbiterModel? own;
    private string ownPath = string.Empty, ownProblem = string.Empty;
    private (long, long, long, long) ownStamp;
    private long ownCheckedAt;
    private Task<(OrbiterModel? Model, string Problem)>? ownReading;
    private const long OwnCheckMs = 2000;

    /// <summary> In one of the user's openings: how deep it is and how it goes in and out; that it lies at an opening, which it then leaves first; and which opening that is. </summary>
    private readonly InAndOut stroke = new();

    /// <summary> For a model that cums, in an opening of the user's: where its tip was in the last frame and which way it points, in the world, and that it was there;
    /// how far into the climax the round is (below 0: not in one) and how far into the build-up (0 to 1). </summary>
    private Vector3 shotTip, shotWay;
    private bool shotSet;

    /// <summary> Pulled out and flown to an aimed place: that place, its shots aimed there; null for straight ahead. </summary>
    private Vector3? shotAim;
    private float climaxTime = -1f, buildUp;

    /// <summary> How far before the opening it hovers when it pulls out to cum, in metres at its own size; how much thicker a pulse makes its shaft where it is, and over how much of it. </summary>
    private const float Hover = 0.07f, PumpMore = 0.14f, PumpWide = 0.16f;

    /// <summary> Its chain as the engine bent it into the user's opening in the last step, to pose its shaft by; null while it lies straight. </summary>
    private FriendState? bend;

    /// <summary> Pulled out to an aimed place: its way there from before the opening, and back. </summary>
    private readonly AimFlight aimed = new();

    /// <summary> For the log while it is at an opening: frames since the last line, and of those how many had the engine's answer, lay seated, stroked, and were bent in;
    /// how deep it went at the most, and the worst miss and slant where its chain crossed the opening. </summary>
    private int toldFrames, toldAnswered, toldSeated, toldStroking, toldBent;
    private float toldDeepest, toldMiss, toldSlant, toldFor;

    /// <summary> How often the log says how it goes at an opening, in seconds. </summary>
    private const float TellEvery = 2f;

    /// <summary> Its balls' swing: how far their middle is off where they hang and how fast it goes, in the world; and where they hung in the last frame. </summary>
    private Vector3 ballsOff, ballsSpeed, ballsWere;
    private bool ballsKnown;

    /// <summary> How they swing: how often a second, how soon that dies down (0 to 1), how far at the most in metres at its own size, and how fast where they hang may move before it counts as a jump. </summary>
    private const float BallsHertz = 2.2f, BallsDamping = 0.22f, BallsMost = 0.012f, BallsJump = 6f;
    private bool atBody;
    private FriendSocket atSocket;

    /// <summary> Whether the user's body, as it was drawn last, takes part in what is for adults: seen on the body itself in every frame, so it is never behind, whether Entwine is on
    /// or not. Null until one was seen; while it is drawn anew it stays what it was. </summary>
    private bool? takesPart;

    /// <summary> For the offline preview, which has no game to summon into: what its card is to show. </summary>
    internal OrbiterView? Pretend { get; set; }

    /// <summary> For the offline preview: the model of the user's own is read and can go in. </summary>
    internal bool PretendGoesIn { get; set; }

    /// <summary> The models for adults are there to pick: with adult content on, but not while the user plays a body that takes no part in it. </summary>
    internal bool OffersAdult => plugin.Configuration.AdultContent && takesPart != false;

    /// <summary> This model may show now. One for adults only once the body is known to take part: never in a doubt, and never for a frame. </summary>
    private bool MayShow(OrbiterModel model) => !model.Adult || (plugin.Configuration.AdultContent && takesPart == true);

    /// <summary> The model it is now can go into an opening: one of the user's own, which says how or is measured, also before it is summoned and read; or one of Entwine's own
    /// that says how, such as the dildo. For a body that takes part, with adult content on. </summary>
    internal bool GoesIn => OffersAdult && (Config.Model == OwnModels.Id ? Config.OwnModel.Length > 0 || PretendGoesIn : OrbiterModels.Of(Config.Model).Fit != null);

    /// <summary> A round alone of intimate mode is on. </summary>
    internal bool InRoundAlone => plugin.Intimate is { State: { Active: true, Solo: true } };

    public OrbiterService(Plugin plugin, StandInTurns turns)
    {
        this.plugin = plugin;
        body = new OrbiterBody(new GameStandInWorld("Entwine Orbiter", "orbiter"), PenumbraTemp.Game,
            new OrbiterFiles(OrbiterFiles.DefaultFolder, path => Plugin.Data.GetFile(path)?.Data), turns, plugin.Deformer.Gate, FileLog.Write);
        Plugin.ClientState.Logout += OnLogout;
    }

    private OrbiterConfig Config => plugin.Configuration.Orbiter ??= new OrbiterConfig();

    public OrbiterView View() => Pretend ?? new OrbiterView(asked, body.Ready, broken.Length > 0 ? broken
        : Config.Model == OwnModels.Id && ownProblem.Length > 0 ? ownProblem : asked ? body.Problem : string.Empty);

    /// <summary> The model it is to be now: one of Entwine's own, or the user's own once its file is read. </summary>
    private OrbiterModel? Wanted(long now)
    {
        var config = Config;
        if (config.Model != OwnModels.Id)
            return OrFirst(OrbiterModels.Of(config.Model));

        var path = config.OwnModel;
        if (path.Length == 0)
        {
            (own, ownPath, ownProblem) = (null, string.Empty, "Pick the .obj file of your own model.");
            return null;
        }

        if (ownReading is { IsCompleted: true } done)
        {
            (own, ownProblem) = done.IsCompletedSuccessfully ? done.Result : (null, "Its file could not be read.");
            ownReading = null;
            if (own != null)
                FileLog.Write($"orbiter: your own model {own.Name} read from {Path.GetFileName(ownPath)}, {own.Made?.Vertices.Length ?? 0} points{(own.Fit is { } fit ? FormattableString.Invariant($", goes in {fit.Length * 100f:F1} cm, {fit.Radius * 200f:F1} cm thick") : ", goes in nowhere")}{(own.Look != null ? ", in its own look" : string.Empty)}");
            else
                FileLog.Write($"orbiter: your own model could not be used: {ownProblem}");
        }

        // Read again when it is another file, or the same one or the .json beside it changed.
        if (ownReading == null && (path != ownPath || now - ownCheckedAt >= OwnCheckMs))
        {
            ownCheckedAt = now;
            var stamp = OwnModels.Stamp(path);
            if (path != ownPath || stamp != ownStamp)
            {
                (ownPath, ownStamp) = (path, stamp);
                ownReading = Task.Run(() => (LoadOwn(path, out var why), why));
            }
        }

        return path == ownPath && own != null ? OrFirst(own) : null;
    }

    /// <summary> This model, or the first in its place while it may not show: one for adults with adult content off, or for a body that takes no part in it. The choice is kept for
    /// when it may again. None while that body was not seen yet. </summary>
    private OrbiterModel? OrFirst(OrbiterModel model) => MayShow(model) ? model : plugin.Configuration.AdultContent && takesPart == null ? null : OrbiterModels.All[0];

    private static OrbiterModel? LoadOwn(string path, out string problem)
    {
        // Asked before and after, as its .json may be saved anew right while the model is read.
        var adult = OrbiterModels.OwnIsAdult(path);
        var model = OwnModels.Load(path, out problem);
        if (model != null)
            model.Adult = adult || OrbiterModels.OwnIsAdult(path);
        return model;
    }

    public void Summon()
    {
        asked = true;
        FileLog.Write($"orbiter: {Config.Model} summoned");
    }

    public void Dismiss()
    {
        asked = false;
        FileLog.Write("orbiter: sent away");
    }

    private void OnLogout(int type, int code) => asked = false;

    /// <summary> Every frame on the game's main thread: makes and removes it. </summary>
    public void Tick()
    {
        if (disposed)
            return;

        try
        {
            if (broken.Length > 0)
            {
                body.Tick(null);
                return;
            }

            Upkeep(Environment.TickCount64);
        }
        catch (Exception e)
        {
            Broke(e);
        }
    }

    private void Upkeep(long now)
    {
        // What may not show any more is gone at once, not faded out.
        Self();
        if (current != null && !MayShow(current))
            Vanish();

        var wanted = asked ? Wanted(now) : null;
        if (current == null)
            (current, leaving, announced) = (wanted, false, false);
        else if (ReferenceEquals(wanted, current))
            leaving = false;
        else if (!leaving)
        {
            (leaving, leftAt) = (true, now);
            if (Plugin.ClientState.IsGPosing)
                Vanish();
            else if (ready && orbit.There > 0f)
            {
                plugin.Vfx?.Spawn(Appearing.GoesEffect, shownAt, 0.5f, Appearing.GoesSeconds);
                plugin.Bursts?.Add(shownAt, 0f, 7, rings: false, going: true, 100);
            }
        }

        // On its way out it is let finish, unless it cannot be seen or nobody moves it any more.
        if (leaving && (orbit.There <= 0f || !body.Ready || now - leftAt > GoneAtMost))
        {
            Vanish();
            (current, leaving, announced) = (wanted, false, false);
        }

        body.Tick(current);
        if (body.Ready == ready)
            return;

        ready = body.Ready;
        Vanish();
        readyAt = now;
        if (!ready || announced)
            return;

        // Only when it was asked for: coming back after a zone change it just flies in.
        announced = true;
        if (Plugin.ClientState.IsGPosing)
            return;

        plugin.Vfx?.Spawn(Appearing.ComesEffect, orbit.Place, 0.5f, Appearing.ComesSeconds);
        plugin.Bursts?.Add(orbit.Place, 0f, 7, rings: false, going: false, ComesAfter);
    }

    private void Vanish()
    {
        orbit.Vanish();
        flight.Reset();
        stroke.Reset();
        (bend, ballsKnown, shotAim) = (null, false, null);
        aimed.Reset();
        atBody = shotSet = false;
    }

    /// <summary> In the render hook, after the game's animation and Entwine's own: puts it where it belongs this frame. </summary>
    public void Frame()
    {
        if (disposed || broken.Length > 0)
            return;

        try
        {
            lock (plugin.Deformer.Gate)
                Place();
        }
        catch (Exception e)
        {
            Broke(e);
        }
    }

    private void Place()
    {
        var now = clock.ElapsedMilliseconds;
        var passed = lastFrame == 0 ? 0f : (now - lastFrame) / 1000f;
        lastFrame = now;

        // It cums only from where it shows at an opening in this very frame.
        shotSet = false;
        if (current is not { } model || !Read(passed, out var input))
        {
            body.Render(null);
            return;
        }

        // The body as it is drawn in this frame says whether one for adults may be there: one that takes no part never has it, not even in the frame it came to be one.
        if (!MayShow(model))
        {
            Vanish();
            body.Render(null);
            return;
        }

        if (flight.Hurries)
            input.Speed *= Flight.Hurry;
        var shows = orbit.Step(input);
        var (place, turn, size) = Fly(model, input);
        shownAt = place;
        if (!input.Still)
            seconds = (seconds + MathF.Min(passed, 0.1f)) % OrbiterModels.WholeSeconds;
        if (shows && body.Ready)
        {
            if (model.Cums)
                model.Pose(pose, place, turn, size, Swell);
            else
                model.Pose(pose, place, turn, size, seconds);

            // In an opening its shaft bends as the engine bent its chain, as a penis's does; its balls swing as it moves.
            if (bend != null)
                model.Bend(pose, place, turn, size, bend);
            if (model.Balls >= 0)
                model.Swing(pose, SwingBalls(model, size, passed));
        }
        else
        {
            ballsKnown = shotSet = false;
        }

        body.Render(shows ? pose : null);
    }

    /// <summary> Takes it to the user's hand and back, when it is to be there: where it is now, how it is turned and its size. </summary>
    private (Vector3 Place, Quaternion Turn, float Size) Fly(OrbiterModel model, in OrbitInput input)
    {
        // At an opening it goes on there until it is out and back on its round, whatever was picked meanwhile.
        if (model.Fit is { } fit && (Config.Goes is OrbiterPlace.Vagina or OrbiterPlace.Anus or OrbiterPlace.Mouth || (atBody && flight.Away)))
            return FlyIn(model, fit, input);

        atBody = false;
        var grip = model.Grip;
        var wanted = Config.Goes == OrbiterPlace.Hand && body.Ready && !leaving && orbit.There >= 1f && HandAllowed();
        var hand = wanted || flight.Away ? HandFor(wanted) : null;
        var held = DeformMath.SmoothStep(0f, 1f, flight.Share);

        // As large as the hand is: a small hand gets a small one. The last hand's size is kept for the way back.
        if (hand != null)
            handSize = Math.Clamp(hand.PalmLength / LinkEngine.UsualPalm, 0.6f, 1.6f);

        // The point it is held by, on its round as in the hand: so nothing jumps between the two.
        var size = orbit.Size * (1f + (grip.Size * handSize - 1f) * held);
        Dock? dock = null;
        if (hand != null)
        {
            (hand.CarryAsked, hand.CarryAdult) = (true, model.Adult);
            hand.CarryRadius = grip.Radius * Config.Size * grip.Size * handSize;
            hand.CarryClosed = flight.Closed;
            if (plugin.Deformer.HoldsThing(hand))
                dock = grip.Radius > 0f ? new Dock(hand.CarryAt, hand.CarryAlong, hand.CarryPalm) : new Dock(hand.CarryAt, Vector3.UnitY, Front(hand.CarryAt));
        }

        var (point, turn) = flight.Step(dock, input.Game, orbit.Middle, orbit.Place + Vector3.Transform(grip.At * size, orbit.Turn), orbit.Turn, wanted, input.Seconds);
        if (flight.OffRound)
            orbit.Face(point - orbit.Middle);
        return (point - Vector3.Transform(grip.At * size, turn), turn, size);
    }

    /// <summary> Takes it into the opening of the user's own that was picked, in a round alone, and in and out there with the pace; out again and back to its round when the round
    /// is over or anything else stops it. Where it is now, how it is turned and its size. </summary>
    private (Vector3 Place, Quaternion Turn, float Size) FlyIn(OrbiterModel model, OrbiterFit fit, in OrbitInput input)
    {
        var deformer = plugin.Deformer;
        var me = deformer.Find(deformer.LocalName)?.Runtime;
        if (Config.Goes is OrbiterPlace.Vagina or OrbiterPlace.Anus or OrbiterPlace.Mouth && !(atBody && flight.Away))
            atSocket = SocketOf(Config.Goes);
        var wanted = me != null && Config.Goes is OrbiterPlace.Vagina or OrbiterPlace.Anus or OrbiterPlace.Mouth && SocketOf(Config.Goes) == atSocket
                     && body.Ready && !leaving && orbit.There >= 1f && BodyAllowed(me);
        var size = orbit.Size;

        // Where the step just done had the opening, and the way in; as deep as the menu's Depth says of how far it goes. Its underside to the side the engine says is lower, as balls hang.
        Dock? dock = null;
        var most = 0f;
        if (me != null && deformer.FriendAnswered(me) && me.Friend.At != null)
        {
            var friend = me.Friend;
            // As deep as the Depth slider says, all of it at the most: as a person's goes in until their body meets the opening, it goes in until its base does.
            most = fit.Length * size * Math.Clamp(Config.Depth, OrbiterConfig.DepthLeast, OrbiterConfig.DepthMost);
            dock = new Dock(friend.Open, -friend.Into, friend.Under, Into: true);
        }

        atBody |= wanted;

        // The place it is aimed at is the engine's to say in its step, as the opening is: by now the body's pose is let go of.
        var pulls = model.Cums && Config.PullOut;
        var aim = pulls ? (FinishAim)Math.Clamp(Config.Aim, 0, (int)FinishAim.Back) : FinishAim.Auto;
        aimed.Sees(aim, dock != null ? me?.Friend.Aimed : null, size);

        // Toward the climax its last stroke is slow and long and it rams in as the climax begins; it stays deep then, or pulls out to cum over the opening, as the menu's Finish says.
        var times = plugin.Intimate is { State.Active: true } round ? round.State.Times(round.Clock()) : default;
        (climaxTime, buildUp) = (times.Phase == IntimatePhase.Climax ? times.StageTime : -1f, times.Phase == IntimatePhase.Build && times.StageLength > 0f ? Math.Clamp(times.StageTime / times.StageLength, 0f, 1f) : 0f);
        var coming = times.Phase is IntimatePhase.Build || (times.Phase == IntimatePhase.Flow && times.Leading && times.StageLength > 0f);
        var till = MathF.Max(times.StageLength - times.StageTime, 0f);
        var aims = aim != FinishAim.Auto && aimed.For == aim && aimed.Known;
        var climax = times.Phase == IntimatePhase.Climax;

        // Off to that place it stays out, until it is before the opening again.
        var cue = aimed.Off && !(aims && climax) ? new StrokeCue(On: true, Since: Climax.FirstPulse, PullOut: true, Hover: -Hover * size)
            : new StrokeCue(coming, till, climax, times.StageTime, pulls, -Hover * size, aims);
        var depth = stroke.Step(wanted && dock != null && flight.Seated, most, me?.Tempo ?? 1f, input.Seconds, cue);

        // Pulled out to an aimed place, it flies there once it is out, in time to be there as the climax begins, and back to the opening after it.
        aimed.Step(aims && wanted && dock != null && depth <= 0f && (climax || (coming && till <= InAndOut.AimFly + 0.05f)), input.Seconds);

        // Not out yet: it stays at the opening until it is; flown to an aimed place, it stays there until it is back.
        var keep = wanted || depth > 0f || aimed.Off;
        var tip = fit.Tip * size;
        var (point, turn) = flight.Step(dock, input.Game, orbit.Middle, orbit.Place + Vector3.Transform(tip, orbit.Turn), orbit.Turn, keep, input.Seconds, depth);
        if (me != null)
            (point, turn) = aimed.Along(point, turn, size, me.Friend.Bars, fit.Length * size, fit.Radius * size);
        if (flight.OffRound)
            orbit.Face(point - orbit.Middle);
        if (!flight.Away)
            atBody = false;

        // The next step is asked anew for as long as it is on its way, there or in; once it lies at the opening its chain is bent in there, out before it while it slides in.
        if (me != null && (keep || flight.Away) && atSocket != FriendSocket.None)
        {
            var friend = me.Friend;
            (friend.Asked, friend.Socket, friend.Most, friend.Radius) = (true, atSocket, fit.Length * size, fit.Radius * size);
            friend.Aim = aimed.For;
            (friend.Seated, friend.Depth) = (flight.Share >= 1f && !aimed.Off, flight.Share >= 1f ? depth - flight.Left : 0f);
        }

        bend = me != null && model.Sliced && !aimed.Off && deformer.FriendShaped(me) ? me.Friend : null;
        Tell(me, dock != null, depth, most, input.Seconds);
        shotAim = aims ? aimed.At : null;

        (shotTip, shotWay, shotSet) = (point, Vector3.Normalize(Vector3.Transform(fit.Way, turn)), model.Cums && flight.OffRound && dock != null);
        return (point - Vector3.Transform(tip, turn), turn, size);
    }

    /// <summary> Every <see cref="TellEvery"/> seconds while it is at one of the user's openings, a line for the log of how it went there: what only the game shows. </summary>
    private void Tell(Member? me, bool answered, float depth, float most, float seconds)
    {
        if (me == null || !flight.Away || atSocket == FriendSocket.None)
        {
            (toldFrames, toldFor) = (0, 0f);
            return;
        }

        var friend = me.Friend;
        toldFrames++;
        toldAnswered += answered ? 1 : 0;
        toldSeated += flight.Seated ? 1 : 0;
        toldStroking += stroke.Stroking || stroke.Lasting ? 1 : 0;
        toldBent += bend != null ? 1 : 0;
        toldDeepest = MathF.Max(toldDeepest, depth);
        if (bend != null && float.IsFinite(friend.Miss))
            (toldMiss, toldSlant) = (MathF.Max(toldMiss, friend.Miss), MathF.Max(toldSlant, friend.Slant));
        toldFor += float.IsFinite(seconds) ? MathF.Max(seconds, 0f) : 0f;
        if (toldFor < TellEvery)
            return;

        var frames = (float)Math.Max(toldFrames, 1);
        FileLog.Write(FormattableString.Invariant($"orbiter: at the {atSocket.ToString().ToLowerInvariant()}: {toldAnswered / frames:P0} of frames answered, {toldSeated / frames:P0} seated, {toldStroking / frames:P0} stroking, {toldBent / frames:P0} bent in; in to {toldDeepest * 100f:F1} cm ({stroke.Depth * 100f:F1} now, {most * 100f:F1} at the deepest the Depth slider lets it); its chain crosses the opening {toldMiss * 1000f:F1} mm off at the most, {toldSlant:F1} degrees off the way in"));
        (toldFrames, toldAnswered, toldSeated, toldStroking, toldBent, toldDeepest, toldMiss, toldSlant, toldFor) = (0, 0, 0, 0, 0, 0f, 0f, 0f, 0f);
    }

    /// <summary> How far its balls swing off where they hang this frame: as a weight on a spring from there, that lags behind as it moves and swings back after. </summary>
    private Vector3 SwingBalls(OrbiterModel model, float size, float passed)
    {
        var at = model.BallsAt(pose);
        var dt = Math.Clamp(passed, 0f, 0.1f);
        var anchor = dt > 0f ? (at - ballsWere) / dt : Vector3.Zero;
        if (!ballsKnown || !(dt > 0f) || !float.IsFinite(at.X + at.Y + at.Z) || anchor.Length() > BallsJump)
        {
            (ballsOff, ballsSpeed, ballsWere, ballsKnown) = (Vector3.Zero, Vector3.Zero, at, float.IsFinite(at.X + at.Y + at.Z));
            return Vector3.Zero;
        }

        ballsWere = at;
        var w = MathF.Tau * BallsHertz;
        ballsSpeed += (-w * w * ballsOff - 2f * BallsDamping * w * (ballsSpeed - anchor)) * dt;
        ballsOff += (ballsSpeed - anchor) * dt;
        var far = BallsMost * size;
        if (ballsOff.Length() > far)
            (ballsOff, ballsSpeed) = (Vector3.Normalize(ballsOff) * far, anchor + (ballsSpeed - anchor) * 0.5f);
        return float.IsFinite(ballsOff.X + ballsOff.Y + ballsOff.Z) ? ballsOff : Vector3.Zero;
    }

    /// <summary> How much thicker the shaft of one that cums is at a share of the way from where it stops (0) to its tip (1) this frame: a swelling that runs up it with each pulse
    /// of the climax, as a penis's does (Climax.WaveAt), and a little all over in the build-up. </summary>
    private float Swell(float along)
    {
        var swell = 1f + 0.03f * buildUp;
        for (var k = 0; climaxTime >= 0f && k < Climax.Pulses; k++)
        {
            var tau = climaxTime - Climax.PulseAt[k];
            if (tau is < 0f or > Climax.PulseFor)
                continue;

            var off = (along - Climax.WaveAt(tau)) / PumpWide;
            swell += PumpMore * Climax.PulseStrengths[k] * MathF.Exp(-off * off);
        }

        return swell;
    }

    /// <summary> For the cum service, under the gate: the model cums and was in or at one of the user's openings in the last frame; where its tip is and which way it points,
    /// in the world; and the opening it is in, null while it is out. </summary>
    internal bool Shoots(out Vector3 tip, out Vector3 way, out SocketState? inside, out Vector3? aimed)
    {
        (tip, way, inside, aimed) = (shotTip, shotWay, null, shotAim);
        if (!shotSet || disposed || broken.Length > 0 || current is not { Cums: true })
            return false;

        if (plugin.Deformer.LocalName.Length > 0 && plugin.Deformer.Find(plugin.Deformer.LocalName)?.Runtime is { } me && plugin.Deformer.FriendIn(me, out var socket, out _, out _))
            inside = socket;
        return true;
    }

    /// <summary> The model it is now cums: one of the user's own whose .json says so. </summary>
    internal bool Cums => Config.Model == OwnModels.Id ? own?.Cums == true : OrbiterModels.Of(Config.Model).Cums;

    /// <summary> The opening a place is, for the engine. </summary>
    internal static FriendSocket SocketOf(OrbiterPlace place) => place switch
    {
        OrbiterPlace.Vagina => FriendSocket.Vagina,
        OrbiterPlace.Anus => FriendSocket.Anus,
        OrbiterPlace.Mouth => FriendSocket.Mouth,
        _ => FriendSocket.None,
    };

    /// <summary> It may go into one of the user's own openings now: in a round alone of intimate mode, with Entwine, adult content and intimate mode on, for a body that takes part,
    /// with nothing that keeps them from being alone, not in a fight and not on a mount. The engine says no again for what it sees itself. </summary>
    private bool BodyAllowed(Member me)
    {
        var config = plugin.Configuration;
        return config.Enabled && config.AdultContent && config.IntimateMode && plugin.Deformer.Fault == null
               && plugin.Intimate is { State: { Active: true, Solo: true }, WhyNotAlone.Length: 0, Stopped: false }
               && me.IsLocal && me.TakesPart && !me.NoAdult
               && !Plugin.Condition[ConditionFlag.InCombat] && !Plugin.Condition[ConditionFlag.Mounted] && !Plugin.Condition[ConditionFlag.RidingPillion];
    }

    /// <summary> One that only floats over the hand looks away from the user. </summary>
    private Vector3 Front(Vector3 at)
    {
        var away = (at - orbit.Middle) with { Y = 0f };
        return away.LengthSquared() > 1e-4f ? Vector3.Normalize(away) : Vector3.UnitZ;
    }

    /// <summary> Not while the hands have something to do in the game itself. </summary>
    private static bool HandAllowed()
        => !Plugin.Condition[ConditionFlag.InCombat] && !Plugin.Condition[ConditionFlag.Mounted] && !Plugin.Condition[ConditionFlag.RidingPillion]
           && Plugin.ObjectTable.LocalPlayer is { } local && !local.StatusFlags.HasFlag(Dalamud.Game.ClientState.Objects.Enums.StatusFlags.WeaponOut);

    /// <summary> The hand it lies in or goes to: the same one while that is free, else, once it is back on its round, the other. Null for none. </summary>
    private HandState? HandFor(bool wanted)
    {
        if (!plugin.Configuration.Enabled || plugin.Deformer.Find(plugin.Deformer.LocalName)?.Runtime is not { } me)
            return null;

        HandState? Free(bool right)
        {
            foreach (var hand in me.Hands)
            {
                if (hand.IsRight == right && LinkEngine.FreeForThing(hand))
                    return hand;
            }

            return null;
        }

        var now = Environment.TickCount64;
        if (Free(rightHand) is { } same)
            return flight.Away || now >= handAgainAt ? same : null;

        handAgainAt = now + HandWaitMs;
        if (!wanted || flight.Away || Free(!rightHand) is not { } other)
            return null;

        rightHand = !rightHand;
        return other;
    }

    /// <summary> Where the user is this frame; false while there is nobody to circle. </summary>
    private bool Read(float passed, out OrbitInput input)
    {
        input = default;
        var there = Self();
        if (there == null)
            return false;

        var gpose = Plugin.ClientState.IsGPosing;
        var config = Config;
        var skeleton = PoseEditor.FindSkeleton(there);
        var (chestAt, headAt) = (chest.Read(there), head.Read(there));
        input = new OrbitInput
        {
            Game = there->Position,
            Root = skeleton != null ? (Vector3)skeleton->Transform.Position : null,
            Chest = chestAt.Ok ? chestAt.Position : null,
            Head = headAt.Ok ? headAt.Position : null,
            Camera = Camera(),
            Shown = flight.Away ? shownAt : null,
            Mounted = !gpose && (Plugin.Condition[ConditionFlag.Mounted] || Plugin.Condition[ConditionFlag.RidingPillion]),
            Still = gpose,
            Wanted = body.Ready && !leaving && Environment.TickCount64 - readyAt >= ComesAfter,
            Seconds = passed,
            Distance = config.Distance,
            Height = config.Height,
            Size = config.Size,
            Speed = config.Speed,
            Docked = atBody ? DeformMath.SmoothStep(0f, 1f, flight.Share) : 0f,
        };
        return true;
    }

    /// <summary> The user's own character as the game has it now, in GPose its copy there; null for none. Whether its body takes part in what is for adults is seen with it. </summary>
    private GameObject* Self()
    {
        if (Plugin.ObjectTable.LocalPlayer is not { } local)
            return null;

        if (!actor.IsSet || actor.GameObjectId != local.GameObjectId || actor.ObjectIndex != local.ObjectIndex)
        {
            actor.Set(local);
            takesPart = null;
        }

        var there = actor.Resolve(Plugin.ClientState.IsGPosing, out _);
        takesPart = Deformer.TakesPart(there) ?? takesPart;
        return there;
    }

    private static Vector3? Camera()
    {
        var cameras = CameraManager.Instance();
        return cameras == null || cameras->Camera == null ? null : (Vector3)cameras->Camera->CameraBase.SceneCamera.Object.Position;
    }

    /// <summary> Something failed: it goes, and stays away until Entwine is loaded again. The rest of Entwine goes on. </summary>
    private void Broke(Exception e)
    {
        broken = "Off after an error, until Entwine is loaded again.";
        Plugin.Log.Error(e, "Entwine's floating friend failed; it is taken away.");
        FileLog.Write($"orbiter: ERROR, switched off for this session: {e}");
    }

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;
        Plugin.ClientState.Logout -= OnLogout;
        body.Dispose();
    }
}
