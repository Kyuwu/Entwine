using System;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Recording;

/// <summary> Record mode: a part of the screen and so many loops of what plays, filmed by OBS. On the game's main thread. </summary>
internal sealed class RecordService : IDisposable
{
    /// <summary> What a key, the command and a toast call it. </summary>
    internal const string Name = "Record";

    /// <summary> What it says where it cannot be. </summary>
    internal const string TidiesWords = "One moment: OBS is still put back as it was.", OffWords = "Switch on Record with OBS in the settings first.", NoKey = "These buttons are in the frame, so they hide while it films. Move them beside it, or set a key for Record.", Resized = "The game's window changed its size, so it stops here.";

    /// <summary> How long nothing may play before record mode goes off by itself, and how often what was left in OBS is tried again, in milliseconds. </summary>
    private const long Waits = 3000, TriesEvery = 10_000;

    /// <summary> A film longer than this, in seconds, is one the user may want to stop: the menu hidden, that takes a key. </summary>
    private const float LongFilm = 45f;

    /// <summary> The lengths and fades to pick from, in loops and seconds. </summary>
    private static readonly int[] Lengths = [1, 2, 3, 4, 6, 8, RecordWish.ToClimax, RecordWish.UntilStop];
    private static readonly float[] Fades = [0.5f, 1f, 2f];

    private readonly Plugin plugin;
    private readonly ObsLink link = new();
    private readonly IFilm film;
    private Task<string>? backs;
    private long backsAt = long.MinValue / 2, goesAt, settingsAt = long.MinValue / 2;
    private bool wantsShot, hadShot, shotOn, went;

    /// <summary> Whether the good shot drifts by the user's own setting, and what was last written there by stepping through the cameras. </summary>
    private bool drifted, wrote;
    private long startedAt = long.MinValue / 2;

    /// <summary> The second click of a double click is not meant to stop what the first one began, in milliseconds. </summary>
    private const long TwiceWithin = 400;
    private string leftSaid = string.Empty;
    private ShotPose? glideFrom, glideTo;
    private readonly LoopTrack emote = new();
    private (string Under, int Key) timed = (string.Empty, int.MinValue);

    /// <summary> Does something on the game's main thread; the checks do it at once. </summary>
    internal Func<Action, Task> OnMain { get; set; } = static does => Plugin.Framework.RunOnFrameworkThread(does);

    /// <summary> The time in milliseconds; the checks have their own. </summary>
    internal Func<long> Time { get; set; } = static () => Environment.TickCount64;

    /// <param name="pretends"> Whoever makes the video in the checks, in place of OBS. </param>
    public RecordService(Plugin plugin, IFilm? pretends = null)
    {
        this.plugin = plugin;
        film = pretends ?? new ObsFilm(link, () => Config.ObsKept, Keep, static words => FileLog.Write($"recording: {words}"));
        Recorder = new Recorder(film, static words => FileLog.Write(words)) { Over = Over };
        View.Turn = on => Say(Turn(on, "the menu"));
        View.Press = () =>
        {
            if (!Busy || Time() - startedAt > TwiceWithin)
                Say(Press("the menu"));
        };
        View.MenuLies = MenuLies;
        View.SmallLies = (min, max) => (smallAt, smallTick) = ((min, max), ticks);
        View.PickShape = PickShape;
        View.StepLength = by =>
        {
            var round = Round;
            var at = Math.Max(0, Array.IndexOf(Lengths, Loops));
            do
                at = (at + by + Lengths.Length) % Lengths.Length;
            while (Lengths[at] == RecordWish.ToClimax && !round);
            Config.RecordLoops = Lengths[at];
            Config.Save();
            Fill();
        };
        View.StepFade = by =>
        {
            Config.RecordFade = Fades[(Math.Max(0, Array.IndexOf(Fades, Config.RecordFade)) + by + Fades.Length) % Fades.Length];
            Config.Save();
            Fill();
        };
        View.StepCamera = by => PickCamera((View.Camera + by + 3) % 3);
    }

    /// <summary> For the checks: how the connection stands, and what plays. </summary>
    internal ObsState? LinkIs { get; set; }
    internal Func<(bool Goes, LoopNow Loop)>? Plays { get; set; }

    private Configuration Config => plugin.Configuration;

    /// <summary> What the rows show. </summary>
    public RecordView View { get; } = new();

    internal Recorder Recorder { get; }

    /// <summary> How the connection stands, for the settings; and the version of OBS. </summary>
    public ObsState Link => LinkIs ?? link.State;
    public string Version => link.Version;

    public bool On { get; private set; }
    public bool Busy => Recorder.Busy;
    public bool Filming => Recorder.Filming;

    /// <summary> Where the game's picture is on the desktop, and how large, in pixels: as the frame saw it last. </summary>
    public (Vector2 At, Vector2 Size) Screen { get; set; } = (Vector2.Zero, new Vector2(1920f, 1080f));

    /// <summary> The frame over the game, from the left top of that. </summary>
    public FrameBox Frame
    {
        // In its shape also on a screen of another one.
        get => Config.RecordFrame is { Length: 4 } f ? FrameBox.Of(new Vector4(f[0], f[1], f[2], f[3]), Screen.Size).As(Config.RecordShape, Screen.Size) : FrameBox.Largest(Config.RecordShape, Screen.Size, 0.7f);
        set
        {
            var shares = value.Shares(Screen.Size);
            Config.RecordFrame = [shares.X, shares.Y, shares.Z, shares.W];
        }
    }

    /// <summary> The user let go of it. </summary>
    public void FrameSet() => Config.Save();

    /// <summary> Something that lies here on the desktop is in the picture. </summary>
    public bool Covers(Vector2 min, Vector2 max) => Frame.Covers(min - Screen.At, max - Screen.At);

    /// <summary> Where the menu and the small window were drawn last, empty for never; where the menu was beside the frame in this film; and at which tick the small one was drawn. </summary>
    private (Vector2 Min, Vector2 Max) menuAt, smallAt, menuBeside;
    private long ticks, smallTick = -10;

    private bool Hides(in (Vector2 Min, Vector2 Max) at) => at.Max.X <= at.Min.X || Covers(at.Min, at.Max);

    /// <summary> It is filmed just now, and the menu would be in the video, or nobody knows where it will be. </summary>
    public bool HidesMenu => Filming && Hides(menuAt);

    /// <summary> The same for the small window. Where that only comes in the middle of a film, it comes where the menu was. </summary>
    public bool HidesSmall => Filming && View.SmallTo == null && Hides(smallAt);

    /// <summary> The rows are in the small window: there is no menu with them, or it hides now and the button that stops it has to be somewhere. </summary>
    public bool InSmall => (!InMenu || HidesMenu) && !HidesSmall;

    private void MenuLies(Vector2 min, Vector2 max)
    {
        menuAt = (min, max);
        if (Filming && !Hides(menuAt))
            menuBeside = menuAt;
    }

    private bool smallNew;

    /// <summary> Record with OBS was switched off: a recording ends with that, and keeps what it has. </summary>
    public void SwitchedOff()
    {
        Turn(false, "the settings");
        Recorder.Stop("Record with OBS was switched off");
    }

    /// <summary> The intimate menu has the rows: then they need no window of their own. </summary>
    public bool InMenu => Config.AdultContent && Config.IntimateMode && Config.IntimateNewMenu && plugin.Intimate is { Window.IsOpen: true, View: { Active: true } or { Lingers: true } };

    // ---- on and off ----

    /// <summary> Record mode on or off; why not, in words for the user, or nothing. </summary>
    public string Turn(bool on, string by)
    {
        if (on == On)
            return string.Empty;
        if (on)
        {
            if (!Config.ObsEnabled)
                return OffWords;
            if (!Config.Works)
                return Config.OffWords;
            if (!Goes)
                return ShotControl.NothingWords;
            goesAt = Time();

            // Turned back to in the middle of a film, the shot is as it is.
            if (!Busy)
            {
                (wantsShot, hadShot, drifted, wrote) = (true, plugin.Shots is { On: true }, Config.ShotDrifts, Config.ShotDrifts);
                if (!hadShot)
                    plugin.Shots?.Set(true, "record mode");
            }
        }

        On = on;
        FileLog.Write($"record mode: {(on ? "on" : "off")} ({by})");
        if (!on && !Busy)
            Leave();
        Fill();
        return string.Empty;
    }

    /// <summary> The shot it switched on goes off with it. </summary>
    private void Leave()
    {
        glideFrom = glideTo = null;
        View.Camera = Config.ShotDrifts ? RecordView.Drifts : RecordView.Still;
        if (wantsShot && !hadShot && plugin.Shots is { On: true } shots)
            shots.Set(false, "record mode is over");
        wantsShot = false;
    }

    /// <summary> From its key and the command: record mode, and once that is on a recording, and its end. </summary>
    public string Next(string by) => On || Busy ? Press(by) : Turn(true, by);

    private void Say(string words)
    {
        if (words.Length > 0)
            plugin.Toasts?.Say(Name, words, ToastKind.Info, TimeSpan.FromSeconds(5));
    }

    // ---- what goes on ----

    /// <summary> A round of intimate mode goes on. </summary>
    private bool Round => Config.AdultContent && Config.IntimateMode && plugin.Intimate is { State.Active: true };

    /// <summary> There is something to film. </summary>
    private bool Goes => Config.Works && (Plays?.Invoke().Goes ?? (plugin.Deformer.Anims.Plays || Round));

    /// <summary> How many loops, as far as it can be now: to the climax only in a round. </summary>
    private int Loops => Array.IndexOf(Lengths, Config.RecordLoops) is var at && at < 0 ? Lengths[1] : Lengths[at] == RecordWish.ToClimax && !Round ? RecordWish.UntilStop : Lengths[at];

    /// <summary> The loop it goes by: of the animation that plays, and else of the user's own emote. </summary>
    private LoopNow Loop()
    {
        if (Plays != null)
            return Plays().Loop;

        var anims = plugin.Deformer.Anims;
        lock (plugin.Deformer.Gate)
        {
            if (anims.Plays)
                return new LoopNow(anims.Clock, anims.Round > 0.0 ? anims.Round : anims.Longest, anims.Speed);
            return plugin.Tools is { } tools ? emote.See(tools.OwnLoop) : default;
        }
    }

    // ---- the button ----

    /// <summary> Records, or stops that: what is filmed already fades out and is kept. Why not, in words for the user, or nothing. </summary>
    public string Press(string by)
    {
        if (Busy)
        {
            Recorder.Stop($"by {by}");
            Fill();
            return string.Empty;
        }

        if (Link != ObsState.Connected)
        {
            link.Again();
            plugin.OpenSettings(SettingsWindow.Page.Recording);
            return string.Empty;
        }

        if (!Goes)
            return ShotControl.NothingWords;
        if (backs is { IsCompleted: false })
            return TidiesWords;

        if (NobodyStops(Loop()))
            return NoKey;

        var (box, size) = (Frame, Screen.Size);
        (filmed, ends) = (size, false);
        var shares = box.Shares(size);
        glideTo = glideFrom != null ? plugin.Shots?.Camera?.Pose : null;
        startedAt = Time();
        Recorder.Start(new RecordWish(new FilmWish(shares.X, shares.Y, shares.Z, shares.W, (int)size.X, (int)size.Y, (int)(Config.RecordFade * 1000f)), Loops));
        Fill();
        return string.Empty;
    }

    /// <summary> Where the menu hides and it takes long, or nobody knows how long, only a key can stop it: whether there is none. </summary>
    private bool NobodyStops(in LoopNow loop)
    {
        var at = InMenu ? menuAt : smallAt;
        return (Loops <= 0 || !loop.Goes || Recorder.Length(Loops, loop, Config.RecordFade) > LongFilm) && Covers(at.Min, at.Max)
            && !(Config.KeyBinds?.TryGetValue(Hotkeys.Record, out var key) == true && key is { IsSet: true });
    }

    /// <summary> How large the game's picture was as Record was pressed, which OBS cuts the frame out of; and whether it ends because of something that changed since. </summary>
    private Vector2 filmed;
    private bool ends;

    /// <summary> Ends it where something changed since Record was pressed: another part of the screen would be filmed, or nobody could stop it any more. </summary>
    private void Changed(in LoopNow loop)
    {
        var why = Screen.Size != filmed ? Resized : Recorder.Stage is RecordStage.Prepares or RecordStage.Waits or RecordStage.Starts && NobodyStops(loop) ? NoKey : string.Empty;
        if (ends || why.Length == 0)
            return;

        ends = true;
        Recorder.Stop(why == Resized ? "the game's window has another size" : "its buttons went into the frame");
        Say(why);
    }

    private void Over(string video, string why)
    {
        FileLog.Write($"recording: {(video.Length > 0 ? $"saved as {Path.GetFileName(video)}" : why.Length > 0 ? why : "called off")}");
        if (video.Length > 0)
            Recorded(video, why);
        else
            Say(why);
        glideTo = null;
        if (!On)
            Leave();
    }

    /// <summary> Where the video is, and why it is shorter if it is. With a button that opens its folder, where the user has such notes pop up. </summary>
    private void Recorded(string video, string why)
    {
        var words = Path.GetFileName(video) + (film.Edges ? ". It has black edges, as OBS kept its own size." : string.Empty) + (why.Length > 0 ? $" It ended early: {why}" : string.Empty);
        var pops = Config.NoteOf(ToastKind.Success).Where is NoteWhere.PopUp or NoteWhere.Both;
        var toast = new Toast { Title = "Recorded", Message = words, Kind = ToastKind.Success, Duration = TimeSpan.FromSeconds(10) };
        if (pops && Path.GetDirectoryName(video) is { Length: > 0 } folder && Directory.Exists(folder))
        {
            toast.Duration *= Config.NotesTime;
            toast.Actions.Add(new ToastAction { Label = "Open folder", Icon = Dalamud.Interface.FontAwesomeIcon.FolderOpen, OnClick = () => SettingsWindow.Open(folder) });
        }

        plugin.Toasts?.Show(toast);
    }

    private void PickShape(int shape)
    {
        // The one it has already: as large as it gets.
        Frame = shape == Config.RecordShape ? FrameBox.Largest(shape, Screen.Size) : Frame.As(shape, Screen.Size);
        Config.RecordShape = shape;
        Config.Save();
        Fill();
    }

    private void PickCamera(int camera)
    {
        glideFrom = camera == RecordView.Glides ? plugin.Shots?.Camera?.Pose : null;

        // Stepped over on the way to Glides, the good shot's own setting is as it was.
        Config.ShotDrifts = wrote = camera == RecordView.Glides ? drifted : camera == RecordView.Drifts;
        Config.Save();

        // Without a view to glide from there is none.
        View.Camera = camera == RecordView.Glides && glideFrom == null ? RecordView.Still : camera;
    }

    // ---- each frame ----

    /// <summary> The settings show how the connection stands: it is made for that as well. </summary>
    public void SeenInSettings() => settingsAt = Time();

    /// <summary> The user typed the password there. </summary>
    public void PasswordTyped() => link.Again();

    private Task Keep(ObsKept? was) => OnMain(() =>
    {
        Config.ObsKept = was;
        leftSaid = was == null ? string.Empty : leftSaid;
        Config.Save();
        Config.Flush();
    });

    /// <summary> Once a game frame, before the shot. </summary>
    public void Tick()
    {
        var now = Time();
        if (LinkIs != null)
        {
            // Nobody to connect to in the checks.
        }
        else if (Busy || Config.ObsKept != null || Config.ObsEnabled && (On || now - settingsAt < Waits))
            link.Start(Config.ObsPort, Config.ObsPassword);
        else if (link.State != ObsState.Off)
            link.Stop();

        PutsBack(now);
        if (plugin.Tools is { } tools)
            tools.ReadsOwn = (On || Busy) && !plugin.Deformer.Anims.Plays;
        var goes = Goes;
        var films = Filming;
        if (Busy)
        {
            var loop = Loop();
            Changed(loop);
            Recorder.Tick(now, loop, goes, plugin.Intimate is { Rested: true });
        }

        // The small window was not there as the film began: should the menu go or hide meanwhile, it takes its place.
        ticks++;
        if (Filming && !films)
            (smallNew, menuBeside) = (ticks - smallTick > 2, Hides(menuAt) ? default : menuAt);
        View.SmallTo = Filming && smallNew && !Hides(menuBeside) ? menuBeside.Min : null;
        Shot(now, goes);
        Ui.Filmed = Filming;
        Fill();
    }

    /// <summary> A recording that broke off left something in OBS: put back as soon as OBS is there. </summary>
    private void PutsBack(long now)
    {
        if (backs is { IsCompleted: true } done)
        {
            var left = done.IsCompletedSuccessfully ? done.Result : done.Exception?.GetBaseException().Message ?? string.Empty;
            if (left != leftSaid || left.Length == 0)
                FileLog.Write($"recording: {(left.Length > 0 ? $"OBS is not as it was yet: {left}" : "OBS is as it was before")}");
            // Tried again and again, and said once.
            if (done.IsCompletedSuccessfully && left != leftSaid)
                Say(left);
            (leftSaid, backs) = (left, null);
        }

        if (Busy || backs != null || Config.ObsKept == null || Link != ObsState.Connected || now - backsAt < TriesEvery)
            return;

        backsAt = now;
        backs = film.PutBack();
    }

    /// <summary> Record mode goes off a moment after the last thing there was to film, and the shot is there for each new animation unless the user switched it off. </summary>
    private void Shot(long now, bool goes)
    {
        if (goes || Busy)
            goesAt = now;
        if (On && !Busy && now - goesAt > Waits)
            Turn(false, "nothing plays any more");

        // Gone while something plays, the user switched it off; gone with the last animation, it comes with the next.
        var shot = plugin.Shots is { On: true };
        wantsShot &= shot || !shotOn || !goes;
        if (On && wantsShot && !shot && goes && !went)
            plugin.Shots?.Set(true, "record mode");
        (shotOn, went) = (shot, goes);

        var way = glideFrom is { } from && glideTo is { } to && Busy ? (from, to, Recorder.Glide) : ((ShotPose, ShotPose, float)?)null;
        plugin.Shots?.Camera?.Film(Busy, way);
    }

    private const string EdgesTip = "It begins as the loop does. Click to call it off.\nOBS keeps its own size this time, so the video gets black edges.";

    private static string Clock(float seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

    /// <summary> The same words as long as the number is the same. </summary>
    private string Timed(int kind, float seconds)
    {
        var key = kind * 100_000 + (int)seconds;
        if (timed.Key != key)
            timed = (kind == 0 ? $"{(int)seconds} s" : Clock(seconds), key);
        return timed.Under;
    }

    /// <summary> What the rows say now. </summary>
    private void Fill()
    {
        (View.Offered, View.On, View.Busy, View.Filming) = (Config.ObsEnabled, On, Busy, Filming);
        if (!On && !Busy)
            return;

        // Switched by the user somewhere else meanwhile, that is their own setting now.
        if (Config.ShotDrifts != wrote)
            drifted = wrote = Config.ShotDrifts;
        View.Shape = Config.RecordShape;
        var loops = Loops;
        View.Length = loops switch { RecordWish.UntilStop => "Until stop", RecordWish.ToClimax => "To climax", 1 => "1 loop", 2 => "2 loops", 3 => "3 loops", 4 => "4 loops", 6 => "6 loops", _ => "8 loops" };
        View.Fade = Config.RecordFade switch { < 0.75f => "Fade 0.5 s", < 1.5f => "Fade 1 s", _ => "Fade 2 s" };
        View.CameraNot = plugin.Shots is { On: true } ? string.Empty : "Only with the good shot on.";
        if (View.Camera != RecordView.Glides || glideFrom == null)
            View.Camera = Config.ShotDrifts ? RecordView.Drifts : RecordView.Still;

        var loop = Loop();
        (View.Word, View.Under, View.Tip, View.May, View.Stops, View.Part) = Recorder.Stage switch
        {
            RecordStage.Idle => Link switch
            {
                ObsState.Connected => ("Record", loops > 0 && loop.Goes ? Timed(0, MathF.Round(Recorder.Length(loops, loop, Config.RecordFade))) : loops == RecordWish.ToClimax ? "to climax" : "until stop",
                    loops > 0 && !loop.Goes ? "Nothing loops right now, so it films until you stop it." : loops > 0 ? "Films from the beginning of the loop, with a fade from black and to black.\nOnly what is in the frame." : "Films from the beginning of the loop, and fades out at the end.\nOnly what is in the frame.", true, false, 0f),
                ObsState.Password => ("OBS", "password", "OBS wants its password. Click to type it in the settings.", true, false, 0f),
                ObsState.NotRunning => ("OBS", "is not on", "Start OBS. Click for how to set it up.", true, false, 0f),
                ObsState.Problem => ("OBS", "problem", "Something else answers in place of OBS. Click for the settings.", true, false, 0f),
                _ => ("OBS", "looking", "Looking for OBS. Click for the settings.", true, false, 0f),
            },
            RecordStage.Prepares => ("Wait", "for OBS", "OBS is made ready. Click to call it off.", true, false, 0f),
            RecordStage.Waits => ("Waits", Timed(1, MathF.Ceiling(Recorder.StartsIn)), film.Edges ? EdgesTip : "It begins as the loop does. Click to call it off.", true, false, 0f),
            RecordStage.Saves or RecordStage.Drops => ("Saving", "a moment", string.Empty, false, false, 1f),
            _ => ("Stop", Timed(1, Recorder.Shown), "Fades out now, and keeps what is filmed.", Recorder.Stage != RecordStage.FadesOut, true, Recorder.Part),
        };
    }

    public void Dispose()
    {
        // The main thread waits here, so nothing may wait for it.
        OnMain = static does =>
        {
            does();
            return Task.CompletedTask;
        };
        if (Busy && Link == ObsState.Connected)
        {
            try
            {
                Recorder.Stop("Entwine is unloaded");
                Task.Run(Ends).Wait(TimeSpan.FromSeconds(4));
            }
            catch (Exception e)
            {
                FileLog.Write($"recording: OBS is put back the next time ({e.GetBaseException().Message})");
            }
        }

        link.Dispose();
    }

    /// <summary> What OBS was told last is done first, and then it ends. </summary>
    private async Task Ends()
    {
        try
        {
            await Recorder.Works.ConfigureAwait(false);
        }
        catch (Exception e) when (e is ObsRefused or ObsGone or OperationCanceledException)
        {
            // It ends all the same.
        }

        await film.End().ConfigureAwait(false);
    }

    /// <summary> An emote's loop as a clock that only goes on: the game's begins anew each time round. </summary>
    internal sealed class LoopTrack
    {
        private nint of;
        private double rounds;
        private float last, period;

        public LoopNow See(in LoopClock clock)
        {
            if (!clock.Valid)
            {
                of = 0;
                return default;
            }

            var at = clock.Time - clock.Start;
            if (clock.Control != of || MathF.Abs(clock.Period - period) > 1e-3f)
                (of, period, rounds) = (clock.Control, clock.Period, 0.0);
            else if (at < last - period * 0.5f)
                rounds++;
            last = at;
            return new LoopNow(rounds * period + at, period, clock.Rate);
        }
    }
}
