using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Deform;
using Entwine.Recording;

namespace Entwine.Tests;

/// <summary> Recording through OBS: the connection and everything done in OBS against a made-up one, and when a recording begins, fades and ends. </summary>
internal static class RecordTests
{
    public static void Run(T t)
    {
        var (retry, every, sees, starts) = (ObsLink.RetryAfter, ObsFilm.LooksEvery, ObsFilm.SeesWithin, ObsFilm.StartsWithin);
        (ObsLink.RetryAfter, ObsFilm.LooksEvery, ObsFilm.SeesWithin, ObsFilm.StartsWithin) = (TimeSpan.FromMilliseconds(100), 30, 1500, 700);
        try
        {
            Frames(t);
            Sizes(t);
            Glides(t);
            Times(t);
            Connects(t);
            Whole(t);
            SaysNo(t);
            Edges(t);
            Crashes(t);
            Oddly(t);
            Live(t);
        }
        finally
        {
            (ObsLink.RetryAfter, ObsFilm.LooksEvery, ObsFilm.SeesWithin, ObsFilm.StartsWithin) = (retry, every, sees, starts);
        }
    }

    private static bool Until(Func<bool> done, int seconds = 20)
    {
        var since = Stopwatch.StartNew();
        while (since.Elapsed.TotalSeconds < seconds)
        {
            if (done())
                return true;
            Thread.Sleep(5);
        }

        return done();
    }

    // ---- the frame ----

    private static void Frames(T t)
    {
        var screen = new Vector2(2560, 1440);
        t.Check("record, frame: the largest of each shape fits the screen exactly one way", Enumerable.Range(0, 4).All(s =>
        {
            var box = FrameBox.Largest(s, screen);
            return box.Min.X >= -0.01f && box.Min.Y >= -0.01f && (MathF.Abs(box.Size.X - screen.X) < 0.01f || MathF.Abs(box.Size.Y - screen.Y) < 0.01f) && Shaped(box, s);
        }));
        var middle = FrameBox.Largest(1, screen, 0.5f);
        t.Check("record, frame: an edge moves it, a corner sizes it, and inside and far off it is nobody's",
            middle.At(middle.Min) == FrameHold.LeftTop && middle.At(middle.Max) == FrameHold.RightBottom && middle.At(new Vector2(middle.Max.X, middle.Min.Y)) == FrameHold.RightTop
            && middle.At(new Vector2(middle.Min.X, middle.Max.Y + 4f)) == FrameHold.LeftBottom && middle.At(new Vector2(middle.Middle.X, middle.Min.Y - 5f)) == FrameHold.Edge
            && middle.At(middle.Middle) == FrameHold.None && middle.At(middle.Min - new Vector2(30f)) == FrameHold.None);
        t.Check("record, frame: another shape stays at its place, as high as before", middle.As(2, screen) is var tall && Vector2.Distance(tall.Middle, middle.Middle) < 0.01f && MathF.Abs(tall.Size.Y - middle.Size.Y) < 0.01f && Shaped(tall, 2));
        t.Check("record, frame: near the screen's edge it goes to the edge", middle.Drawn(FrameHold.Edge, new Vector2(-middle.Min.X + 6f, 0f), 1, screen).Min.X == 0f);

        var random = new Random(4455);
        var (wrong, worst) = (0, string.Empty);
        for (var run = 0; run < 400; run++)
        {
            var on = new Vector2(random.Next(800, 5200), random.Next(600, 2200));
            var shape = random.Next(4);
            var box = FrameBox.Largest(shape, on, 0.3f + 0.7f * random.NextSingle());
            for (var k = 0; k < 50; k++)
            {
                if (random.Next(8) == 0)
                {
                    shape = random.Next(4);
                    box = box.As(shape, on);
                }

                var by = (FrameHold)random.Next(6);
                box = box.Drawn(by, new Vector2(random.Next(-900, 900), random.Next(-900, 900)), shape, on);
                var back = FrameBox.Of(box.Shares(on), on);
                if (Inside(box, on) && Shaped(box, shape) && box.Size.X >= 66f && box.Size.Y >= 66f && Vector2.Distance(back.Min, box.Min) < 0.5f && Vector2.Distance(back.Max, box.Max) < 0.5f)
                    continue;
                wrong++;
                worst = $"{on} {shape} {by} {box.Min} {box.Max}";
            }
        }

        t.Check($"record, frame: drawn 20,000 times any way it stays in the screen and in its shape, and is saved as it is ({wrong} wrong {worst})", wrong == 0);
        t.Check("record, frame: odd numbers in the settings give the middle of the screen", FrameBox.Of(new Vector4(float.NaN), screen) == FrameBox.Largest(0, screen, 0.8f) && FrameBox.Of(default, screen) == FrameBox.Largest(0, screen, 0.8f));
        t.Check("record, frame: a window beside it is not in the picture, one that reaches in is", !middle.Covers(Vector2.Zero, middle.Min) && middle.Covers(Vector2.Zero, middle.Min + Vector2.One));
    }

    private static bool Inside(FrameBox box, Vector2 screen) => box.Min.X >= -0.05f && box.Min.Y >= -0.05f && box.Max.X <= screen.X + 0.05f && box.Max.Y <= screen.Y + 0.05f;

    private static bool Shaped(FrameBox box, int shape) => FrameBox.Shapes[shape].Ratio is var ratio && (ratio <= 0f || MathF.Abs(box.Size.X / box.Size.Y / ratio - 1f) < 0.003f);

    private static void Glides(T t)
    {
        var (a, b) = (new ShotPose(3.0f, 0.1f, 0f, 0f, 0f, 1f), new ShotPose(-3.0f, 0.5f, 0.2f, 0f, 0f, 2f));
        bool Near(in ShotPose x, in ShotPose y) => MathF.Abs(MathF.IEEERemainder(x.Round - y.Round, MathF.Tau)) + MathF.Abs(x.Rise - y.Rise) + MathF.Abs(x.Right - y.Right) + MathF.Abs(x.Zoom - y.Zoom) < 1e-4f;
        var steps = Enumerable.Range(0, 101).Select(i => ShotPose.Between(a, b, i / 100f)).ToList();
        t.Check("record, camera: it glides from the one view to the other, the shorter way round, with no leap",
            Near(steps[0], a) && Near(steps[^1], b) && steps.Zip(steps.Skip(1)).All(p => MathF.Abs(p.Second.Round - p.First.Round) < 0.01f) && Near(ShotPose.Between(a, b, float.NaN), b) && Near(ShotPose.Between(a, b, -1f), a));
    }

    /// <summary> Not one switch came while the last fade still ran. </summary>
    private static bool Smooth(FakeObs obs) => obs.Jumps == 0;

    private static FilmWish Wish(int fade = 300) => new(0.25f, 0.1f, 0.55f, 0.9f, 1920, 1080, fade);

    private static void Sizes(T t)
    {
        t.Check($"record: the video is as large as the frame ({Wish().Size})", Wish().Size == (576, 864));
        t.Check("record: no wider than OBS can, in the same shape", new FilmWish(0f, 0f, 1f, 1f, 5120, 1440, 300).Size == (4096, 1152));
        var random = new Random(7);
        t.Check("record: always in the steps OBS takes", Enumerable.Range(0, 2000).All(_ =>
        {
            var (a, b) = (random.NextSingle() * 0.8f, random.NextSingle() * 0.8f);
            var (w, h) = new FilmWish(a, b, a + 0.2f * random.NextSingle(), b + 0.2f * random.NextSingle(), random.Next(800, 7680), random.Next(600, 4320), 300).Size;
            return w % 4 == 0 && h % 2 == 0 && w is > 0 and <= 4096 && h is > 0 and <= 4096;
        }));
    }

    // ---- when it begins and ends, with made-up time ----

    /// <summary> Makes no video, and says when it was told what. </summary>
    private sealed class NoFilm(Func<double> time) : IFilm
    {
        public readonly List<(string What, double At)> Told = new();
        public double Begins = 0.3;
        public string Not = string.Empty, NoStart = string.Empty;
        public Exception? Breaks;
        private TaskCompletionSource<string>? rolls;
        private double rollsAt;

        public bool Edges => false;
        public double At(string what, int which = 0) => Told.Where(a => a.What == what).Select(a => a.At).ElementAtOrDefault(which);
        public int Times(string what) => Told.Count(a => a.What == what);

        public void Tick()
        {
            if (rolls is { Task.IsCompleted: false } && time() >= rollsAt + Begins)
                rolls.SetResult(NoStart);
        }

        private Task<string> Say(string what, string answer = "")
        {
            Told.Add((what, time()));
            return Breaks != null && what == "film" ? Task.FromException<string>(Breaks) : Task.FromResult(answer);
        }

        public Task<string> Prepare(FilmWish wish, CancellationToken cancel) => Say("prepare", Not);

        public Task<string> Roll(CancellationToken cancel)
        {
            Say("roll");
            (rolls, rollsAt) = (new TaskCompletionSource<string>(), time());
            return rolls.Task;
        }

        public Task Show(bool film) => Say(film ? "film" : "black");
        public Task<string> End() => Say("end", "video.mkv");
        public Task<string> PutBack(CancellationToken cancel = default) => Say("back");

        public string Ends = string.Empty;
        public Task<string> Goes() => Task.FromResult(Ends);
    }

    private sealed class Scene
    {
        public double Time, Clock, Round = 2.0;
        public float Speed = 1f;
        public bool Goes = true, Climaxed, Stands, Sways;

        /// <summary> How long a frame is, in seconds; and the steps the time is known in, as Windows has it. </summary>
        public double Frame = 1.0 / 60.0, Ticks = 0.001;
        public readonly NoFilm Film;
        public readonly Recorder Recorder;
        public (string Video, string Why)? Over;
        public readonly List<float> Parts = new();

        public Scene()
        {
            Film = new NoFilm(() => Time);
            Recorder = new Recorder(Film, _ => { }) { Over = (video, why) => Over = (video, why) };
            Recorder.Tick(0, Now, true, false);
        }

        public LoopNow Now => new(Clock, Round, Speed);

        public Scene Start(int loops, int fade = 500)
        {
            Recorder.Start(new RecordWish(Wish(fade), loops));
            return this;
        }

        public Scene Go(double seconds, Action<Scene>? each = null)
        {
            var step = Frame;
            for (var end = Time + seconds; Time < end;)
            {
                // At rest the clock sways to and fro, as the two breathe.
                var sway = Sways ? 0.11 * Math.Sin(Time * 2.1) : 0.0;
                Time += step;
                Clock += Sways ? 0.11 * Math.Sin(Time * 2.1) - sway : Stands ? 0.0 : step * Speed;
                each?.Invoke(this);
                Film.Tick();
                Recorder.Tick((long)(Math.Floor(Time / Ticks + 1e-6) * Ticks * 1000.0), Now, Goes, Climaxed);
                Parts.Add(Recorder.Part);
            }

            return this;
        }
    }

    private static void Times(T t)
    {
        foreach (var (round, speed, fade, loops) in new[] { (2.0, 1f, 500, 2), (0.9, 1f, 1000, 4), (12.0, 1f, 1000, 1), (3.3, 0.65f, 2000, 3), (1.4, 1.8f, 500, 8) })
        {
            var scene = new Scene { Round = round, Speed = speed, Clock = 0.37 * round };
            double began = 0, ended = 0;
            scene.Start(loops, fade).Go(round / speed * (loops + 3) + 8.0, s =>
            {
                began = began == 0 && s.Film.Times("film") == 1 ? s.Clock + fade / 1000.0 * speed : began;
                ended = ended == 0 && s.Film.Times("black") == 1 ? s.Clock : ended;
            });
            var (from, to) = (began / round, ended / round);
            t.Check($"record: loops of {round} s at {speed:F2}, {loops} of them, fades of {fade} ms: the picture is there as one begins ({from:F3}) and goes as the last is over ({to - from:F3})",
                Math.Abs(from - Math.Round(from)) * round < 0.06 && Math.Abs(to - from - loops) * round < 0.08 && scene.Over is { Video: "video.mkv", Why: "" } && !scene.Recorder.Busy);
            t.Check($"record: and black before it for a second or two, not more ({scene.Film.At("film") - scene.Film.At("roll"):F2} s)", scene.Film.At("film") - scene.Film.At("roll") < Math.Max(1.6, Math.Min(round / speed, 5.0) + 1.6));
            t.Check("record: it ends once the picture is black", scene.Film.At("end") - scene.Film.At("black") is var dark && dark >= fade / 1000.0 + 0.19 && dark < fade / 1000.0 + 0.3);
            t.Check("record: and fades out only once it has surely faded in", scene.Film.At("black") - scene.Film.At("film") >= fade / 1000.0 + 0.24);
            var all = scene.Parts.Where(p => p > 0f).ToList();
            t.Check("record: how far it is only ever goes on, to the end", all.Zip(all.Skip(1)).All(p => p.Second >= p.First) && all[^1] > 0.99f);
        }

        var slower = new Scene().Start(4).Go(6.0);
        slower.Speed = 0.4f;
        slower.Go(20.0);
        t.Check("record: where the pace changes it still films whole loops", slower.Over is { Why: "" } && slower.Film.At("black") - slower.Film.At("film") is > 10.0 and < 20.0);

        var long1 = new Scene { Round = 40.0, Clock = 3.0 }.Start(1).Go(5.0);
        t.Check($"record: a long dance is waited for before OBS records ({long1.Recorder.StartsIn:F0} s to go)", long1.Recorder.Stage == RecordStage.Waits && long1.Recorder.StartsIn is > 30f and < 32.5f && long1.Film.Times("roll") == 0);
        long1.Recorder.Stop("a check");
        long1.Go(0.2);
        t.Check("record: called off while it waits there is no video and nothing to say", long1.Over is { Video: "", Why: "" } && long1.Film.Times("roll") == 0 && long1.Film.Times("back") == 1);

        var late = new Scene { Round = 30.0, Clock = 28.0 };
        late.Film.Begins = 3.0;
        late.Start(1).Go(5.0);
        t.Check("record: OBS slow to begin, a long dance loses its first moment rather than half a minute going by in black", late.Film.Times("film") == 1 && late.Film.At("film") - late.Film.At("roll") < 3.1);

        var climax = new Scene().Start(RecordWish.ToClimax).Go(9.0);
        var films = climax.Recorder.Stage == RecordStage.Films;
        climax.Climaxed = true;
        climax.Go(2.0);
        var still = climax.Recorder.Stage == RecordStage.Films;
        climax.Go(3.0);
        t.Check("record: to the climax, and a moment more", films && still && climax.Over is { Why: "" });

        var rests = new Scene().Start(8).Go(7.0);
        (rests.Climaxed, rests.Sways) = (true, true);
        rests.Go(5.5);
        t.Check("record: at rest after a climax in the middle of eight loops it does not film on for ever", rests.Over is { Video: "video.mkv", Why: "" });

        var goesOn = new Scene().Start(3).Go(5.0);
        goesOn.Climaxed = true;
        goesOn.Go(6.0);
        t.Check("record: but where they go on through it, all loops are filmed", goesOn.Over is { Why: "" } && goesOn.Film.At("black") - goesOn.Film.At("film") is > 6.3 and < 6.7);

        var outside = new Scene().Start(4).Go(5.0);
        outside.Stands = true;
        outside.Go(5.0);
        outside.Stands = false;
        outside.Go(9.0);
        t.Check("record: a pause in the middle is filmed, and its loops are whole after it", outside.Over is { Why: "" } && outside.Film.At("black") - outside.Film.At("film") is > 13.3 and < 13.7);

        var still0 = new Scene { Stands = true, Clock = 0.3 }.Start(2).Go(3.0);
        t.Check("record: pressed while it stands still it does not wait for a loop that does not come", still0.Film.Times("film") == 1);

        var rested = new Scene().Start(RecordWish.UntilStop).Go(5.0);
        (rested.Climaxed, rested.Sways) = (true, true);
        rested.Go(15.0);
        t.Check("record: until stopped goes on through a climax and the rest after it", rested.Recorder.Stage == RecordStage.Films);

        var early2 = new Scene { Climaxed = true, Sways = true }.Start(2).Go(6.0);
        films = early2.Recorder.Stage == RecordStage.Films;
        (early2.Climaxed, early2.Sways) = (false, false);
        early2.Go(8.0);
        t.Check("record: loops picked at rest are filmed once they go on again", films && early2.Over is { Video: "video.mkv", Why: "" } && early2.Film.At("black") - early2.Film.At("film") > 8.0);

        foreach (var (frame, ticks) in new[] { (1.0 / 30.0, 0.001), (1.0 / 60.0, 0.015625), (1.0 / 144.0, 0.015625) })
        {
            var (out1, rest1) = (new Scene { Frame = frame, Ticks = ticks, Sways = true, Clock = 0.4 }.Start(2).Go(4.0), new Scene { Frame = frame, Ticks = ticks, Stands = true, Clock = 0.4 }.Start(2).Go(4.0));
            t.Check($"record: at {1.0 / frame:F0} frames a second, pressed while they rest or stand it begins", out1.Film.Times("film") == 1 && rest1.Film.Times("film") == 1);
            out1.Go(12.0);
            rest1.Go(12.0);
            t.Check("record: and ends by itself", out1.Over is { Why: "" } && rest1.Over is { Why: "" });
            var slow1 = new Scene { Frame = frame, Ticks = ticks, Speed = 0.2f, Round = 1.0 }.Start(2).Go(22.0);
            t.Check("record: but a slow pace is not taken for that", slow1.Over is { Why: "" } && slow1.Film.At("black") - slow1.Film.At("film") is > 10.3 and < 10.8);
        }

        var way = new Scene { Clock = -4.5 }.Start(2, 1000);
        var (into, out2) = (0.0, 0.0);
        way.Go(14.0, s =>
        {
            into = into == 0 && s.Film.Times("film") == 1 ? s.Clock + 1.0 : into;
            out2 = out2 == 0 && s.Film.Times("black") == 1 ? s.Clock : out2;
        });
        t.Check($"record: the way into an animation is not filmed as a loop ({into:F2} to {out2:F2})", Math.Abs(into) < 0.06 && Math.Abs(out2 - 4.0) < 0.08);

        var again = new Scene { Climaxed = true, Sways = true }.Start(RecordWish.ToClimax).Go(8.0);
        films = again.Recorder.Stage == RecordStage.Films;
        (again.Climaxed, again.Sways) = (false, false);
        again.Go(5.0);
        again.Climaxed = true;
        again.Go(4.5);
        t.Check("record: to the climax, pressed while they still rest from the last one, it goes on to the next", films && again.Over is { Video: "video.mkv", Why: "" });

        var glide = new Scene { Round = 0.0 }.Start(RecordWish.UntilStop, 1000).Go(6.0);
        var (pace, from1) = (glide.Recorder.Glide / glide.Recorder.Shown, glide.Recorder.Glide);
        glide.Recorder.Stop("a check");
        var fastest = 0f;
        var before1 = from1;
        glide.Go(1.1, s =>
        {
            fastest = MathF.Max(fastest, s.Recorder.Glide - before1);
            before1 = s.Recorder.Glide;
        });
        t.Check($"record: stopped early the camera keeps its pace to the end, and does not race ({fastest * 60f:F3} a second, {pace:F3} before)", fastest * 60f < pace * 1.2f && glide.Recorder.Glide > from1);

        var seen = new Scene().Start(RecordWish.UntilStop).Go(5.0);
        seen.Film.Ends = ObsFilm.Camera;
        seen.Go(4.0);
        t.Check("record: where others begin to see it in the middle, it fades out at once", seen.Film.Times("black") == 1 && seen.Over == ("video.mkv", ObsFilm.Camera));

        var full = new Scene().Start(RecordWish.UntilStop).Go(5.0);
        full.Film.Ends = ObsFilm.Stopped;
        full.Go(1.5);
        t.Check("record: OBS stops by itself in the middle: seen within a second or so, and said", full.Over == ("", Recorder.Ended) && !full.Recorder.Busy);

        var hand = new Scene { Round = 0.0 }.Start(RecordWish.UntilStop).Go(30.0);
        films = hand.Recorder.Stage == RecordStage.Films && hand.Recorder.Shown is > 28f and < 30f;
        hand.Recorder.Stop("a check");
        hand.Go(1.5);
        t.Check("record: with nothing that loops it begins at once and goes on until it is stopped, and fades out then", films && hand.Over is { Video: "video.mkv", Why: "" } && hand.Film.Times("black") == 1);

        var early = new Scene { Clock = 1.0 }.Start(3).Go(0.1);
        early.Recorder.Stop("a check");
        early.Go(1.0);
        t.Check("record: stopped while it is still black there is no fade, and nobody is told of a video", early.Film.Times("film") == 0 && early.Film.Times("end") == 1 && early.Over is { Video: "", Why: "" });

        var fades = new Scene { Clock = 1.2 }.Start(3, 1000);
        while (fades.Recorder.Stage != RecordStage.FadesIn)
            fades.Go(0.02);
        fades.Go(0.2);
        fades.Recorder.Stop("a check");
        fades.Go(3.0);
        t.Check("record: stopped in the fade in, that is finished first", fades.Film.At("black") - fades.Film.At("film") is > 1.24 and < 1.35 && fades.Over is { Why: "" });

        var gone = new Scene().Start(6).Go(5.0);
        gone.Goes = false;
        gone.Go(0.1);
        t.Check("record: what plays is over, so it fades out at once", gone.Recorder.Stage == RecordStage.FadesOut);

        var other = new Scene().Start(4).Go(6.0);
        (other.Clock, other.Round) = (0.0, 5.0);
        other.Go(30.0);
        t.Check("record: another animation in the middle is counted on by its own loops", other.Over is { Why: "" } && other.Film.At("black") - other.Film.At("film") is > 9.0 and < 20.0);

        var no = new Scene();
        no.Film.Not = ObsFilm.Streams;
        no.Start(2).Go(0.2);
        t.Check("record: where OBS cannot, the user is told why", no.Over == ("", ObsFilm.Streams) && !no.Recorder.Busy);

        var never = new Scene();
        never.Film.NoStart = ObsFilm.NoStart;
        never.Start(2).Go(3.0);
        t.Check("record: where it does not begin all is put back, and the user is told", never.Over == ("", ObsFilm.NoStart) && never.Film.Times("end") == 1);

        foreach (var (breaks, words, ends) in new (Exception, string, int)[] { (new ObsGone("x"), Recorder.Gone, 0), (new ObsRefused("x", 205, "y"), Recorder.Refused, 1) })
        {
            var broke = new Scene();
            broke.Film.Breaks = breaks;
            broke.Start(2).Go(8.0);
            t.Check($"record: {breaks.GetType().Name} in the middle: the user is told, and it can be tried again", broke.Over == ("", words) && !broke.Recorder.Busy && broke.Film.Times("end") == ends);
        }
    }

    // ---- with a made-up OBS ----

    private static ObsLink Linked(FakeObs obs, string? password = null)
    {
        var link = new ObsLink();
        link.Start(obs.Port, password ?? obs.Password);
        Until(() => link.State is ObsState.Connected or ObsState.Password);
        return link;
    }

    private static void Connects(T t)
    {
        t.Check("record, OBS: the password is proved as in OBS's own document",
            ObsLink.Proof("supersecretpassword", "lM1GncleQOaCu9lT1yeUZhFYnqhsLLP1G5lAGo3ixaI=", "+IxH4CnCiqpX1rM9scsNynZzbOe4KhDeYcTNS3PDaeY=") == "1Ct943GAT+6YQUUX47Ia/ncufilbe6+oD6lY+5kaCu4=");

        using var obs = new FakeObs().Open();
        using (var link = Linked(obs))
        {
            t.Check("record, OBS: connects with the password", link.State == ObsState.Connected && link.Version == "32.0.1");
            var refused = Assert<ObsRefused>(() => link.Ask("GetNothing"));
            t.Check("record, OBS: what OBS says no to comes back with its reason", refused is { Code: 204 });
            obs.Close();
            t.Check("record, OBS: closed, it says so", Until(() => link.State == ObsState.NotRunning) && Assert<ObsGone>(() => link.Ask("GetSceneList")) != null);
            obs.Open();
            t.Check("record, OBS: and is found again", Until(() => link.State == ObsState.Connected));
        }

        var before = obs.Connections;
        using (var wrong = Linked(obs, "another"))
        {
            Thread.Sleep(400);
            t.Check("record, OBS: with a wrong password it asks for one, and does not try that one again and again", wrong.State == ObsState.Password && obs.Connections == before + 1);
            wrong.Start(obs.Port, obs.Password);
            t.Check("record, OBS: the right one typed, it connects", Until(() => wrong.State == ObsState.Connected));
        }

        using (var none = Linked(obs, string.Empty))
        {
            t.Check("record, OBS: without one it asks for one", none.State == ObsState.Password);
            var had = obs.Password;
            obs.Password = string.Empty;
            t.Check("record, OBS: and where OBS wants none any more, it connects by itself", Until(() => none.State == ObsState.Connected));
            obs.Password = had;
        }

        using (var late = Linked(obs, "typed here first"))
        {
            var had = obs.Password;
            obs.Password = "typed here first";
            late.Again();
            late.Start(obs.Port, "typed here first");
            t.Check("record, OBS: a password that OBS took over later is tried once it is typed again", Until(() => late.State == ObsState.Connected));
            obs.Password = had;
        }

        obs.Password = string.Empty;
        using (var open = Linked(obs, "not asked for"))
            t.Check("record, OBS: an OBS that wants none gets none", open.State == ObsState.Connected);

        using var nobody = new ObsLink();
        nobody.Start(9, "x");
        t.Check("record, OBS: nobody there is said, and switching off is quiet", Until(() => nobody.State == ObsState.NotRunning));
        nobody.Stop();
        t.Check("record, OBS: off is off", nobody.State == ObsState.Off);
    }

    private static TError? Assert<TError>(Func<Task> does) where TError : Exception
    {
        try
        {
            does().GetAwaiter().GetResult();
        }
        catch (TError e)
        {
            return e;
        }

        return null;
    }

    /// <summary> What the settings keep of how OBS was. </summary>
    private sealed class Kept
    {
        public ObsKept? Was;
        public int Times;

        public ObsFilm Film(IObs obs) => new(obs, () => Was, was =>
        {
            (Was, Times) = (was, Times + 1);
            return Task.CompletedTask;
        }, _ => { });
    }

    private static void Whole(T t)
    {
        using var obs = new FakeObs().Open();
        using var link = Linked(obs);
        var (kept, looks) = (new Kept(), obs.Looks());
        var film = kept.Film(link);
        var ready = film.Prepare(Wish(), CancellationToken.None).Result;
        t.Check($"record, OBS: made ready ({ready})", ready.Length == 0 && kept.Was is { Scene: "My game", BaseWidth: 1920, OutHeight: 720, SetWidth: 576, SetHeight: 864 });
        t.Check("record, OBS: it shows black, in the size of the frame, and nothing is recorded yet", obs.Program == ObsFilm.Black && (obs.BaseWide, obs.BaseHigh, obs.OutWide, obs.OutHigh) == (576, 864, 576, 864) && !obs.Recording);
        var cut = obs.PlaceIn(ObsFilm.Film, ObsFilm.Game)!;
        double Of(string side) => cut[side]!.GetValue<double>();
        t.Check("record, OBS: and the film has that part of the game", Of("cropLeft") == 480 && Of("cropRight") == 864 && Of("cropTop") == 108 && Of("cropBottom") == 108 && Of("boundsWidth") == 576 && Of("boundsHeight") == 864);
        t.Check("record, OBS: in the black scene the game lies beside the picture", obs.PlaceIn(ObsFilm.Black, ObsFilm.Game)!["positionX"]!.GetValue<double>() >= 576);

        t.Check("record, OBS: it records, in black", film.Roll(CancellationToken.None).Result.Length == 0 && obs.Recording);
        film.Show(true).Wait();
        film.Show(false).Wait();
        Thread.Sleep(350);
        var path = film.End().Result;
        t.Check("record, OBS: the video begins black, fades in, and fades to black", obs.Video.Select(v => (v.Scene, v.Fade)).Take(3).SequenceEqual([(ObsFilm.Black, 0), (ObsFilm.Film, 300), (ObsFilm.Black, 300)]) && obs.Video.All(v => (v.Wide, v.High) == (576, 864)));
        t.Check($"record, OBS: and it ends after the fade ({obs.VideoFor - obs.Video[2].At} ms)", obs.VideoFor - obs.Video[2].At >= 300 && path.EndsWith(".mkv", StringComparison.Ordinal));
        t.Check($"record, OBS: then OBS is as it was ({obs.Looks()})", obs.Looks() == looks && kept.Was == null && !obs.Recording);
        t.Check("record, OBS: and no switch came before the last fade was over, however soon it was asked for", Smooth(obs));

        obs.By(o => o.Leaves(ObsFilm.Film));
        t.Check("record, OBS: a scene of Entwine's that was left there is no hindrance, and goes", film.Prepare(Wish(), CancellationToken.None).Result.Length == 0 && film.PutBack().Result.Length == 0 && obs.Looks() == looks);
    }

    private static void SaysNo(T t)
    {
        foreach (var (what, set, words) in new (string, Action<FakeObs>, string)[]
                 {
                     ("recording already", o => o.Records(), ObsFilm.Records), ("streaming", o => o.Streams = true, ObsFilm.Streams), ("with its virtual camera on", o => o.Camera = true, ObsFilm.Camera), ("in Studio Mode", o => o.Studio = true, ObsFilm.Studio),
                     ("without a fade", o => o.NoFade = true, ObsFilm.NoFade), ("not for Windows", o => o.NotWindows = true, ObsFilm.NotWindows), ("blind to the game", o => o.NeverSees = true, ObsFilm.NoGame),
                 })
        {
            using var obs = new FakeObs();
            set(obs);
            obs.Open();
            using var link = Linked(obs);
            var (kept, looks) = (new Kept(), obs.Looks());
            var said = kept.Film(link).Prepare(Wish(), CancellationToken.None).Result;
            t.Check($"record, OBS {what}: \"{said}\", and nothing of it is changed", said == words && obs.Looks() == looks && kept.Was == null);
        }

        using var stuck = new FakeObs { NeverStarts = true }.Open();
        using var to = Linked(stuck);
        var (was, before) = (new Kept(), stuck.Looks());
        var film = was.Film(to);
        film.Prepare(Wish(), CancellationToken.None).Wait();
        var not = film.Roll(CancellationToken.None).Result;
        film.End().Wait();
        t.Check("record, OBS that never begins: said, and put back", not == ObsFilm.NoStart && stuck.Looks() == before && was.Was == null);

        using var called = new FakeObs { NeverSees = true }.Open();
        using var off = Linked(called);
        var (had, looked) = (new Kept(), called.Looks());
        using var stop = new CancellationTokenSource();
        var makes = had.Film(off).Prepare(Wish(), stop.Token);
        Until(() => called.Program == ObsFilm.Black);
        stop.Cancel();
        t.Check("record, OBS: called off while it is made ready, all is put back", Assert<OperationCanceledException>(() => makes) != null && called.Looks() == looked && had.Was == null);
    }

    private static void Edges(T t)
    {
        static Action<FakeObs> Advanced(params (string Name, string Value)[] has) => o =>
        {
            o.Set["Output/Mode"] = "Advanced";
            foreach (var (name, value) in has)
                o.Set["AdvOut/" + name] = value;
        };

        foreach (var (what, set) in new (string, Action<FakeObs>)[]
                 {
                     ("a replay buffer runs", o => o.OtherRuns = true), ("recordings are scaled to a size of the user's", Advanced(("RecEncoder", "jim_nvenc"), ("RecRescaleFilter", "2"))),
                     ("an older OBS scales them", Advanced(("RecEncoder", "obs_x264"), ("RecRescale", "true"))), ("they use the stream's encoder, which is scaled", Advanced(("RescaleFilter", "3"), ("RecRescaleFilter", "0"))),
                     ("FFmpeg scales them", Advanced(("RecType", "FFmpeg"), ("FFRescale", "true"))),
                 })
        {
            using var obs = new FakeObs();
            set(obs);
            obs.Open();
            using var link = Linked(obs);
            var (kept, looks) = (new Kept(), obs.Looks());
            var film = kept.Film(link);
            var ready = film.Prepare(Wish(), CancellationToken.None).Result;
            var cut = obs.PlaceIn(ObsFilm.Film, ObsFilm.Game);
            t.Check($"record, OBS: where {what} the size stays, and the whole part goes into that with black edges",
                ready.Length == 0 && film.Edges && obs.BaseWide == 1920 && cut?["boundsWidth"]!.GetValue<double>() == 1920 && cut["boundsHeight"]!.GetValue<double>() == 1080 && cut["cropLeft"]!.GetValue<double>() == 480);
            film.End().Wait();
            t.Check("record, OBS: and it is as it was after", obs.Looks() == looks && kept.Was == null);
        }

        foreach (var (what, set) in new (string, Action<FakeObs>)[]
                 {
                     ("an old setting for that is left over and off by now", Advanced(("RecEncoder", "jim_nvenc"), ("RecRescale", "true"), ("RecRescaleFilter", "0"))),
                     ("only the stream is scaled", Advanced(("RecEncoder", "jim_nvenc"), ("RescaleFilter", "3"))), ("there is no virtual camera at all", o => o.NoCamera = true),
                 })
        {
            using var obs = new FakeObs();
            set(obs);
            obs.Open();
            using var link = Linked(obs);
            var film = new Kept().Film(link);
            t.Check($"record, OBS: where {what} the video has the size of the frame", film.Prepare(Wish(), CancellationToken.None).Result.Length == 0 && !film.Edges && obs.BaseWide == 576
                && obs.PlaceIn(ObsFilm.Film, ObsFilm.Game)!["boundsType"]!.GetValue<string>() == "OBS_BOUNDS_SCALE_OUTER");
            film.End().Wait();
        }
    }

    private static void Oddly(T t)
    {
        // Put back right in the middle of a fade: the user's own scene comes once that is over.
        using (var fades = new FakeObs().Open())
        {
            using var link = Linked(fades);
            var (kept, looks) = (new Kept(), fades.Looks());
            var film = kept.Film(link);
            film.Prepare(Wish(600), CancellationToken.None).Wait();
            film.Roll(CancellationToken.None).Wait();
            film.Show(true).Wait();
            film.End().Wait();
            t.Check("record, OBS: ended in the middle of a fade, that is waited for before the user's own scene is back", Smooth(fades) && fades.Looks() == looks && kept.Was == null);
        }

        // Called off while OBS is busy with the new size: only once that is done it is known what to put back.
        using (var busy = new FakeObs { ResizesAfter = 200 }.Open())
        {
            using var link = Linked(busy);
            var (kept, looks) = (new Kept(), busy.Looks());
            using var stop = new CancellationTokenSource();
            var makes = kept.Film(link).Prepare(Wish(), stop.Token);
            Until(() => kept.Was != null);
            Thread.Sleep(60);
            stop.Cancel();
            var ended = Assert<OperationCanceledException>(() => makes) != null;
            Thread.Sleep(450);
            t.Check($"record, OBS: called off in the middle of another size, the user's own is there again ({busy.BaseWide} x {busy.BaseHigh})", ended && busy.Looks() == looks && kept.Was == null);
        }

        // A stream or the camera goes on while the loop is waited for.
        foreach (var (words, goes, ends) in new (string, Action<FakeObs>, Action<FakeObs>)[] { (ObsFilm.Streams, o => o.Streams = true, o => o.Streams = false), (ObsFilm.Camera, o => o.Camera = true, o => o.Camera = false) })
        {
            using var live = new FakeObs().Open();
            using var link = Linked(live);
            var (kept, looks) = (new Kept(), live.Looks());
            var film = kept.Film(link);
            film.Prepare(Wish(), CancellationToken.None).Wait();
            live.By(goes);
            var said = film.Roll(CancellationToken.None).Result;
            film.End().Wait();
            var shows = live.Program == "My game" && !live.Recording;
            live.By(ends);
            t.Check($"record, OBS: others can see it by the time it would begin, so it does not: \"{said}\"", said == words && shows && kept.Film(link).PutBack().Result.Length == 0 && live.Looks() == looks);
        }

        // A screen so wide that OBS would not take its own size again.
        using (var wide = new FakeObs { BaseWide = 5120, BaseHigh = 1440, OutWide = 5120, OutHigh = 1440 }.Open())
        {
            using var link = Linked(wide);
            var (kept, looks) = (new Kept(), wide.Looks());
            var film = kept.Film(link);
            var ready = film.Prepare(Wish(), CancellationToken.None).Result;
            var stays = wide.BaseWide == 5120 && film.Edges;
            film.End().Wait();
            t.Check("record, OBS wider than it may be set to: its size is left alone, and all is as it was", ready.Length == 0 && stays && wide.Looks() == looks && kept.Was == null);
        }

        using (var slow = new FakeObs { FreesAfter = 400 }.Open())
        {
            using var link = Linked(slow);
            var (kept, looks) = (new Kept(), slow.Looks());
            var film = kept.Film(link);
            var first = film.Prepare(Wish(), CancellationToken.None).Result;
            film.End().Wait();
            var second = film.Prepare(Wish(), CancellationToken.None).Result;
            film.End().Wait();
            t.Check($"record, OBS still at its last transition: the next recording waits for that ({second})", first.Length == 0 && second.Length == 0 && slow.Looks() == looks && kept.Was == null);
        }

        // The user begins a recording of their own while Entwine waits for the loop.
        using (var theirs = new FakeObs().Open())
        {
            using var link = Linked(theirs);
            var (kept, looks) = (new Kept(), theirs.Looks());
            var film = kept.Film(link);
            film.Prepare(Wish(), CancellationToken.None).Wait();
            theirs.By(o => o.Records());
            var said = film.Roll(CancellationToken.None).Result;
            film.End().Wait();
            t.Check("record, OBS: a recording of the user's is never ended", said == ObsFilm.Records && theirs.Recording && kept.Was != null);
            theirs.By(o => o.StopsByItself());
            t.Check("record, OBS: and once it is over the rest is put back", kept.Film(link).PutBack().Result.Length == 0 && theirs.Looks() == looks && kept.Was == null);
        }

        foreach (var (what, does) in new (string, Action<FakeObs>)[]
                 {
                     ("the collection renamed", o => { o.Collection = "Renamed"; o.Collections[0] = "Renamed"; }), ("the profile renamed", o => { o.Profile = "Renamed"; o.Profiles[0] = "Renamed"; }),
                 })
        {
            using var obs = new FakeObs().Open();
            using var link = Linked(obs);
            var (kept, looks) = (new Kept(), obs.Looks());
            kept.Film(link).Prepare(Wish(), CancellationToken.None).Wait();
            obs.By(does);
            t.Check($"record, crash: {what} meanwhile, all is put back", kept.Film(link).PutBack().Result.Length == 0 && obs.Looks() == looks && kept.Was == null);
        }

        using var gone = new FakeObs().Open();
        using var to = Linked(gone);
        var was = new Kept { Was = new ObsKept { Collection = "Deleted", Profile = "Deleted", Scene = "x", BaseWidth = 1920, BaseHeight = 1080, OutWidth = 1920, OutHeight = 1080, SetWidth = 576, SetHeight = 864 } };
        var before = gone.Looks();
        t.Check("record, crash: what it was in is deleted: forgotten, and nothing else changed", was.Film(to).PutBack().Result.Length == 0 && was.Was == null && gone.Looks() == before);
    }

    private static void Crashes(T t)
    {
        using var obs = new FakeObs().Open();
        var (kept, looks) = (new Kept(), obs.Looks());
        using (var link = Linked(obs))
        {
            var film = kept.Film(link);
            film.Prepare(Wish(), CancellationToken.None).Wait();
            film.Roll(CancellationToken.None).Wait();
            film.Show(true).Wait();
        }

        t.Check("record, crash: the game is gone in the middle, and OBS records on", obs.Recording && kept.Was != null && obs.Looks() != looks);
        using (var again = Linked(obs))
            t.Check("record, crash: the next time Entwine is there it ends that and puts all back", kept.Film(again).PutBack().Result.Length == 0 && obs.Looks() == looks && !obs.Recording && kept.Was == null);

        using var link2 = Linked(obs);
        kept.Film(link2).Prepare(Wish(), CancellationToken.None).Wait();
        obs.By(o => (o.BaseWide, o.BaseHigh) = (1600, 900));
        kept.Film(link2).PutBack().Wait();
        t.Check("record, crash: a size the user set since is theirs", obs.BaseWide == 1600 && kept.Was == null);

        obs.By(o => (o.BaseWide, o.BaseHigh, o.OutWide, o.OutHigh) = (1920, 1080, 1280, 720));
        kept.Film(link2).Prepare(Wish(), CancellationToken.None).Wait();
        obs.By(o => o.OtherRuns = true);
        var still = kept.Film(link2).PutBack().Result;
        obs.By(o => o.OtherRuns = false);
        t.Check("record, crash: something else of OBS runs meanwhile: the user is told what to stop, and then it is put back",
            still == ObsFilm.StillRuns && kept.Was != null && kept.Film(link2).PutBack().Result.Length == 0 && obs.Looks() == looks && kept.Was == null);

        kept.Film(link2).Prepare(Wish(), CancellationToken.None).Wait();
        obs.By(o => o.Profile = "Another");
        var left = kept.Film(link2).PutBack().Result;
        var waits = kept.Was is { SetWidth: 576, Scene: "" } && left.Contains("Untitled", StringComparison.Ordinal);
        obs.By(o => o.Profile = "Untitled");
        t.Check("record, crash: another profile open, the size waits until the first one is open again", waits && kept.Film(link2).PutBack().Result.Length == 0 && obs.Looks() == looks && kept.Was == null);

        kept.Film(link2).Prepare(Wish(), CancellationToken.None).Wait();
        obs.By(o => o.Opens("Another"));
        var open = kept.Film(link2).PutBack().Result;
        waits = kept.Was is { SetWidth: 0, Scene: "My game" } && open.Contains("Untitled", StringComparison.Ordinal);
        obs.By(o => o.Opens("Untitled"));
        t.Check("record, crash: and so do the scenes for their collection", waits && kept.Film(link2).PutBack().Result.Length == 0 && obs.Looks() == looks && kept.Was == null);
    }

    /// <summary> All of it, as long as it really takes: a made-up OBS, a loop that goes round, and the press of Record. </summary>
    private static void Live(T t)
    {
        using var obs = new FakeObs().Open();
        using var link = Linked(obs);
        var (kept, looks) = (new Kept(), obs.Looks());
        (string Video, string Why)? over = null;
        var recorder = new Recorder(kept.Film(link), _ => { }) { Over = (video, why) => over = (video, why) };
        var time = Stopwatch.StartNew();
        const double round = 1.3;
        double began = 0, ended = 0;

        void Run(Func<bool> until)
        {
            Until(() =>
            {
                var clock = time.Elapsed.TotalSeconds;
                recorder.Tick(time.ElapsedMilliseconds, new LoopNow(clock, round, 1f), true, false);
                began = began == 0 && recorder.Stage == RecordStage.FadesIn ? clock : began;
                ended = ended == 0 && recorder.Stage == RecordStage.FadesOut ? clock : ended;
                return until();
            }, 30);
        }

        recorder.Start(new RecordWish(Wish(400), 2));
        Run(() => over != null);
        var (from, to) = ((began + 0.4) / round, ended / round);
        t.Check($"record, live: two loops from a beginning to an end ({from:F2} to {to:F2}), saved, and OBS as it was",
            over is { Video.Length: > 0, Why: "" } && Smooth(obs) && Math.Abs(from - Math.Round(from)) < 0.08 && Math.Abs(to - from - 2.0) < 0.1 && obs.Looks() == looks && obs.Video.Count >= 3);

        (over, began, ended) = (null, 0, 0);
        recorder.Start(new RecordWish(Wish(400), RecordWish.UntilStop));
        Run(() => recorder.Stage == RecordStage.Films);
        obs.Close();
        Run(() => over != null || recorder.Shown > 1.2f);
        recorder.Stop("a check");
        Run(() => over != null);
        t.Check($"record, live: OBS closed in the middle: said ({over?.Why}), and how it was is not forgotten", over is { Video: "", Why: Recorder.Gone } && kept.Was != null && !recorder.Busy);
        obs.Open();
        Until(() => link.State == ObsState.Connected);
        t.Check("record, live: opened again, it is put back", kept.Film(link).PutBack().Result.Length == 0 && obs.Looks() == looks && kept.Was == null);
    }
}
