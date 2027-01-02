using System;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Recording;

/// <summary> Where a recording is. </summary>
internal enum RecordStage
{
    Idle,

    /// <summary> OBS is made ready; nothing is recorded yet. </summary>
    Prepares,

    /// <summary> Until the loop comes round to its beginning. </summary>
    Waits,

    /// <summary> OBS begins, and it is black. </summary>
    Starts,
    FadesIn,
    Films,
    FadesOut,

    /// <summary> OBS finishes the video, and everything is put back. </summary>
    Saves,

    /// <summary> Called off: everything is put back. </summary>
    Drops,
}

/// <summary> How far what plays is in its loop: its clock, how long once round takes, both in its own seconds, and how fast that goes. </summary>
internal readonly record struct LoopNow(double Clock, double Round, float Speed)
{
    /// <summary> Something that comes round, and does not stand still. </summary>
    public bool Goes => Round > 0.1 && double.IsFinite(Clock) && Speed > 0.01f;

    /// <summary> How long once round takes on this screen, in seconds. </summary>
    public double Takes => Round / Speed;
}

/// <summary> What the user wants of a recording: how many loops, or one of the two others. </summary>
internal readonly record struct RecordWish(FilmWish Film, int Loops)
{
    /// <summary> Until the user stops it, and until a moment after the climax. </summary>
    public const int UntilStop = 0, ToClimax = -1;
}

/// <summary> Takes a recording from the press of Record to the finished video. It fades in so that the picture is there as the loop begins, and fades out after the last one.
/// Nothing of the animation is changed. On the game's main thread; what OBS does goes on beside it. </summary>
internal sealed class Recorder(IFilm film, Action<string> log)
{
    /// <summary> How long it still films after a climax, in seconds. </summary>
    private const float AfterClimax = 2.5f;

    /// <summary> How long a glide of the camera takes, in seconds, where nobody knows how long the film gets. </summary>
    private const float GlidesFor = 20f;

    /// <summary> Where OBS began too late for a loop, the next one is waited for, unless a loop is longer than this, in seconds. </summary>
    private const float WaitsAgain = 5f;

    /// <summary> OBS is surely done with a fade so long after it, in seconds: it begins it a moment later than it is told. </summary>
    private const float FadeMore = 0.25f;

    /// <summary> What plays stands still, as at rest after a climax or with Outside: for so long it counts as no loop to wait for, and for so long at the most it is filmed. In seconds. </summary>
    private const float Stands = 0.5f, StandsMost = 10f;

    /// <summary> At rest the clock sways a little. It counts as going only where it gets further than it ever was, by so much, in its own seconds. </summary>
    private const double Further = 0.02;

    /// <summary> How often it is asked whether OBS still records, in milliseconds. </summary>
    private const long AsksEvery = 1000;

    /// <summary> What the user is told at the end. </summary>
    internal const string Gone = "OBS was closed or stopped answering. What it had recorded is in its folder.", Refused = "OBS didn't do as asked, so there is no video.", Ended = "OBS stopped recording by itself. What it had is in its folder.";

    private CancellationTokenSource stop = new();
    private Task? work;
    private RecordWish wish;
    private bool stops;
    private long at, last;
    private double aim, lastClock, done;
    private float climaxFor, partAt, stands, glides;
    private double furthest;
    private bool had;
    private string seenBy = string.Empty;
    private Task<string>? asks;
    private long asked;

    /// <summary> How long OBS took to begin the last time, and a little more: so much before the fade it is told to. In seconds. </summary>
    private double lead = 1.2;

    public RecordStage Stage { get; private set; }

    public bool Busy => Stage != RecordStage.Idle;

    /// <summary> What is on the screen goes into the video now. </summary>
    public bool Filming => Stage is RecordStage.Starts or RecordStage.FadesIn or RecordStage.Films or RecordStage.FadesOut;

    /// <summary> How long the picture has been there, in seconds, and how much of the film that is, 0 to 1. </summary>
    public float Shown { get; private set; }
    public float Part { get; private set; }

    /// <summary> How far the camera is on its way, 0 to 1: at the same pace to the end, also where the film is stopped early. </summary>
    public float Glide { get; private set; }

    /// <summary> What OBS is doing for it just now. </summary>
    internal Task Works => work ?? Task.CompletedTask;

    /// <summary> How long until it begins, in seconds, while it waits for the loop. </summary>
    public float StartsIn { get; private set; }

    /// <summary> It is over: where the video is, and why there is none or it is shorter, in words for the user. Both are empty where the user called it off. </summary>
    public Action<string, string>? Over { get; set; }

    private float Fade => wish.Film.Fade / 1000f;

    /// <summary> How long a film of so many loops gets, in seconds; 0 where nobody knows. </summary>
    public static float Length(int loops, in LoopNow loop, float fade) => loops > 0 && loop.Goes ? (float)(loops * loop.Takes) + 2f * fade : 0f;

    /// <summary> Record was pressed. </summary>
    public void Start(in RecordWish wanted)
    {
        if (Busy)
            return;

        stop.Dispose();
        (stop, wish, stops, Shown, Part, StartsIn, climaxFor, stands, asks) = (new CancellationTokenSource(), wanted, false, 0f, 0f, 0f, 0f, 0f, null);
        log($"recording: {(wanted.Loops > 0 ? $"{wanted.Loops} loops" : wanted.Loops == RecordWish.ToClimax ? "to the climax" : "until stopped")}, {wanted.Film.Size.Width} x {wanted.Film.Size.Height}, fades of {wanted.Film.Fade} ms");
        (furthest, had, seenBy, Glide, glides) = (double.NegativeInfinity, true, string.Empty, 0f, 0f);
        Go(RecordStage.Prepares, film.Prepare(wanted.Film, stop.Token));
    }

    /// <summary> Stop was pressed, or there is nothing to film any more: what is filmed already fades out and is kept. </summary>
    public void Stop(string why)
    {
        if (!Busy || stops)
            return;

        stops = true;
        log($"recording: stops ({why})");
        if (Stage == RecordStage.Prepares)
            stop.Cancel();
    }

    private void Go(RecordStage to, Task? with = null) => (Stage, work) = (to, with ?? work);

    /// <summary> Once a game frame. "goes": there is something to film; "climaxed": the climax of the round is over. </summary>
    public void Tick(long now, in LoopNow loop, bool goes, bool climaxed)
    {
        var dt = Math.Clamp((now - last) / 1000f, 0f, 1f);
        last = now;
        if (!Busy)
            return;
        if (work is { IsCompleted: true, IsCompletedSuccessfully: false })
        {
            Broke(work);
            return;
        }

        var ready = work is not { IsCompleted: false };
        var went = loop.Clock - lastClock;
        lastClock = loop.Clock;
        if (!loop.Goes || Math.Abs(went) > 0.5 || loop.Clock > furthest + Further)
            (furthest, stands) = (loop.Clock, 0f);
        else
            stands += dt;

        // A climax that was over before the film is none of it.
        had &= climaxed;
        var runs = loop.Goes && stands < Stands;
        switch (Stage)
        {
            case RecordStage.Prepares when ready:
                if (Said(work) is { Length: > 0 } not)
                    End(string.Empty, not);
                else
                    Go(RecordStage.Waits);
                break;

            case RecordStage.Waits:
                if (stops || !goes)
                {
                    Go(RecordStage.Drops, film.PutBack());
                    break;
                }

                // The next beginning there is still time to fade in before.
                aim = Beginning(loop);
                StartsIn = runs ? MathF.Max(0f, (float)((aim - loop.Clock) / loop.Speed) - Fade) : 0f;
                if (StartsIn <= lead)
                {
                    at = now;
                    Go(RecordStage.Starts, film.Roll(stop.Token));
                }

                break;

            case RecordStage.Starts:
                StartsIn = MathF.Max(0f, StartsIn - dt);
                if (!ready)
                    break;
                if (Said(work) is { Length: > 0 } never)
                {
                    log($"recording: {never}");
                    Go(RecordStage.Drops, Drop(never));
                    break;
                }

                if (at != 0)
                    (lead, at) = (Math.Clamp((now - at) / 1000.0 + 0.25, 0.4, 4.0), 0);
                // Nothing but black was recorded.
                if (stops || !goes)
                    Go(RecordStage.Drops, Drop(string.Empty));
                else if (!runs || Due(loop))
                    Begin(now, loop);
                break;

            case RecordStage.FadesIn or RecordStage.Films:
                Shown += dt;
                Count(loop, went, dt);
                climaxFor = climaxed && !had ? climaxFor + dt : 0f;
                var (known, left) = (wish.Loops > 0 && loop.Goes, (float)((wish.Loops - done) * loop.Takes));
                Part = Math.Clamp(known ? Shown / MathF.Max(Shown + MathF.Max(left, 0f) + Fade, 0.1f) : Shown / GlidesFor, Part, 1f);
                Glide = Part;
                if (Stage == RecordStage.FadesIn && Shown >= Fade + FadeMore)
                    Go(RecordStage.Films);
                if (Lost(now))
                    break;
                var over = stops ? "stopped" : !goes ? "nothing plays any more" : known && left <= 0f ? "all loops are filmed"
                    : climaxFor >= AfterClimax && (wish.Loops == RecordWish.ToClimax || wish.Loops > 0 && stands >= Stands) ? "the climax is over" : stands >= StandsMost && wish.Loops > 0 ? "it stands still" : null;

                // Never before the fade in is surely over.
                if (over == null || Stage == RecordStage.FadesIn || !ready)
                    break;
                log($"recording: fades out ({over})");
                (at, partAt, glides) = (now, Part, Part / MathF.Max(Shown, 0.1f));
                Go(RecordStage.FadesOut, film.Show(false));
                break;

            case RecordStage.FadesOut:
                Shown += dt;
                Glide = MathF.Min(1f, Glide + dt * glides);
                Part = partAt + (1f - partAt) * Math.Clamp((now - at) / (float)wish.Film.Fade, 0f, 1f);
                if (ready && now - at >= wish.Film.Fade + 200)
                    Go(RecordStage.Saves, film.End());
                break;

            case RecordStage.Saves when ready:
                var video = Said(work);
                End(video, video.Length > 0 ? seenBy : Ended);
                break;

            case RecordStage.Drops when ready:
                End(string.Empty, dropped);
                break;
        }
    }

    /// <summary> OBS records no more, by itself or by the user's hand there: then there is nothing to fade out. Where others begin to see it, it fades out at once. </summary>
    private bool Lost(long now)
    {
        if (asks is { IsCompleted: true } told)
        {
            (asks, asked) = (null, now);
            if (!told.IsCompletedSuccessfully)
            {
                Broke(told);
                return true;
            }

            if (told.Result == ObsFilm.Stopped)
            {
                log("recording: OBS records no more");
                Go(RecordStage.Drops, Drop(Ended));
                return true;
            }

            if (told.Result.Length > 0 && !stops)
            {
                seenBy = told.Result;
                Stop(seenBy);
            }
        }

        if (asks == null && now - asked >= AsksEvery)
            asks = film.Goes();
        return false;
    }

    private string dropped = string.Empty;

    private async Task Drop(string why)
    {
        dropped = why;
        await film.End().ConfigureAwait(false);
    }

    /// <summary> The clock of the first beginning that is at least a fade away. Below zero they are still on the way into the animation. </summary>
    private double Beginning(in LoopNow loop) => loop.Goes ? Math.Max(0.0, Math.Ceiling((loop.Clock + Fade * loop.Speed) / loop.Round - 1e-6) * loop.Round) : loop.Clock;

    /// <summary> It is time to fade in. OBS took longer than it did before: a short loop is waited for once more, and a long one begins without its first moment. </summary>
    private bool Due(in LoopNow loop)
    {
        var until = (aim - loop.Clock) / loop.Speed;
        if (until < Fade - 0.25 && loop.Takes <= WaitsAgain || until > loop.Takes + Fade)
        {
            aim = Beginning(loop);
            until = (aim - loop.Clock) / loop.Speed;
        }

        return until <= Fade + 0.01;
    }

    private void Begin(long now, in LoopNow loop)
    {
        (at, asked, Shown, StartsIn) = (now, now, 0f, 0f);
        aim = loop.Goes && aim < loop.Clock - loop.Round ? Beginning(loop) : aim;
        done = loop.Goes ? (loop.Clock - aim) / loop.Round : 0.0;
        log($"recording: fades in{(loop.Goes ? $", {(aim - loop.Clock) / loop.Speed:F2} s before the loop of {loop.Takes:F2} s begins" : ", with no loop to go by")}");
        Go(RecordStage.FadesIn, film.Show(true));
    }

    /// <summary> How many loops are filmed: by the clock of what plays, also where that goes faster or stands still. Another animation counts on from its own clock. </summary>
    private void Count(in LoopNow loop, double went, float dt)
    {
        if (loop.Round > 0.1 && Math.Abs(went - dt * loop.Speed) < 0.5)
            done += went / loop.Round;
    }

    private static string Said(Task? of) => of is Task<string> { IsCompletedSuccessfully: true } told ? told.Result : string.Empty;

    private void Broke(Task of)
    {
        var why = of.Exception?.GetBaseException();
        var (stage, called) = (Stage, of.IsCanceled || why is OperationCanceledException);
        if (!called)
            log($"recording: broke off ({stage}: {why?.GetType().Name}: {why?.Message})");

        // Ending it was what failed, or nobody is there to end it: what is left is put back once OBS is there again.
        if (called || why is ObsGone || stage is RecordStage.Saves or RecordStage.Drops)
            End(string.Empty, called ? string.Empty : why is ObsGone ? Gone : Refused);
        else
            Go(RecordStage.Drops, Drop(Refused));
    }

    private void End(string video, string why)
    {
        (Stage, work, dropped) = (RecordStage.Idle, null, string.Empty);
        Over?.Invoke(video, why);
    }
}
