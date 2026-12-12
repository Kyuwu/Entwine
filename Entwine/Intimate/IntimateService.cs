using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Intimate;

/// <summary>
/// Intimate mode in the plugin: it owns the state (when it is on, the pace, the climax), the menu's view and the menu
/// itself, and stands between them and everybody else. The deformer steps the state once a frame in the render hook
/// and tells this what it saw; the windows are drawn from the view; the look changes with it; whoever sets the
/// animations' speed, the toys and pairing each have one way in here (IntimateSeams.cs).
/// With adult content or the "Intimate mode" switch off, none of it does anything at all.
/// </summary>
internal sealed class IntimateService : IDisposable
{
    /// <summary> What asking for the menu came to (/entwine intimate). </summary>
    public enum MenuAsked
    {
        /// <summary> It is on: the menu shows. </summary>
        Shown,

        /// <summary> The user had left it: it starts again by itself once the two are joined for a moment. </summary>
        Returns,

        /// <summary> It is not on, or not allowed. </summary>
        NotOn,
    }

    /// <summary> How long after intimate mode last could begin, was on or still showed, pairing keeps listening for it, in seconds: time for its last word to go out. </summary>
    public const float EngagedFor = 5f;
    private readonly Plugin plugin;
    private readonly object gate;

    /// <summary> When it is on, with whom, the pace and the climax. Guarded by Deformer.Gate: read and press it with that held. </summary>
    public IntimateState State { get; } = new();

    /// <summary> What the menu shows. Filled once a frame before the windows are drawn; only ever touched while drawing. </summary>
    public IntimateView View { get; } = new();

    /// <summary> The menu. </summary>
    public IntimateWindow Window { get; }

    /// <summary>
    /// Whoever sets the speed of the game's own animations (Interop.AnimSpeed, put here by the plugin); used only
    /// while it works. Without it the pace still drives Entwine's own motion, and the menu says so in one line.
    /// </summary>
    public IPaceWriter? Pace { get; set; }

    /// <summary> The one clock (IntimateBridge.Now). The offline preview puts a made-up one here. </summary>
    public Func<long> Clock { get; set; } = IntimateBridge.Now;

    // When the plan last stepped, on Clock; 0 before the first step.
    private long planAt;

    // What the deformer left of the last frame, under the gate.
    private string partnerName = string.Empty;
    private PaceTarget partner = PaceTarget.None;
    private bool anyLoop, busy, paced;
    private int starts;
    private float engagedFor;
    private volatile bool engaged;

    // What the drawing side has done about it.
    private int startsSeen;
    private bool lookOn;

    /// <summary> A longer build-up and a climax by itself (see <see cref="ClimaxPlan"/>): stepped once a frame before the windows. </summary>
    public ClimaxPlan Plan { get; } = new();

    // The menu's own presses, before the plan stands in front of "Climax" and "Slower".
    private Action? pressSlower, pressFaster, pressClimax, pressAgain;

    // The plan's line in the menu, as it was last made: made anew once a second at most.
    private (bool Rising, int Seconds, float Timer) planWordsFor = (false, -1, -1f);

    public IntimateService(Plugin plugin)
    {
        this.plugin = plugin;
        gate = plugin.Deformer.Gate;
        Window = new IntimateWindow(View, () => plugin.Configuration.AdultContent && plugin.Configuration.IntimateMode)
        {
            IsOpen = false,

            // The first time ever it sits beside where the main window first opens; after that, where it was left.
            Position = new Vector2(546f, 60f),
            PositionCondition = ImGuiCond.FirstUseEver,
        };

        IntimateBridge.Wire(View, State, gate, () => Clock(), Pressed, Picked);

        // "Climax" goes by the plan first, which may step the pace up before it; "Slower" calls a rising build-up off.
        (pressSlower, pressFaster, pressClimax, pressAgain) = (View.Slower, View.Faster, View.Climax, View.Again);
        View.Climax = AskClimax;
        View.Slower = () =>
        {
            Plan.Cancel();
            pressSlower?.Invoke();
        };
        Plugin.ClientState.TerritoryChanged += OnZone;
        Plugin.ClientState.Logout += OnLogout;
    }

    /// <summary> A button of the menu did something: one line in the log, so what was pressed can be read back beside what the bodies did. </summary>
    private void Pressed(IntimateButton button)
    {
        string pace;
        IntimateDid did;
        lock (gate)
        {
            pace = IntimatePace.Labels[IntimatePace.Clamp(State.Flow.Step)];
            did = State.LastDid;
        }

        FileLog.Write(button switch
        {
            IntimateButton.Climax => $"intimate menu: Climax (pace {pace})",
            IntimateButton.Again => $"intimate menu: Again (back to pace {pace})",
            IntimateButton.Slower when did == IntimateDid.HeldBack => $"intimate menu: Slower, held back (pace {pace})",
            _ => $"intimate menu: {button} (pace {pace})",
        });
    }

    /// <summary> What the plan needs to know of the flow right now. With the gate held. </summary>
    private PlanSees SeePlan(long now)
        => new(State.Active, State.Flow.HasClimax, State.Flow.Step, State.Flow.TopStep, State.May(IntimateButton.Faster, now), State.May(IntimateButton.Climax, now));

    /// <summary> "Climax", from the menu or its key: at once, or after the pace has gone up for the build-up set in the settings. </summary>
    public void AskClimax()
    {
        var build = plugin.Configuration.ClimaxBuildUp;
        PlanSees sees;
        lock (gate)
            sees = SeePlan(Clock());

        if (Plan.Ask(sees, build))
        {
            FileLog.Write($"intimate menu: Climax, building up over {build:0} s");
            return;
        }

        pressClimax?.Invoke();
    }

    /// <summary> The other buttons of the menu, for their keys: as if pressed in the menu, also while it is hidden. </summary>
    public void Press(IntimateButton button)
    {
        switch (button)
        {
            case IntimateButton.Slower:
                View.Slower?.Invoke();
                break;
            case IntimateButton.Faster:
                pressFaster?.Invoke();
                break;
            case IntimateButton.Climax:
                AskClimax();
                break;
            case IntimateButton.Again:
                pressAgain?.Invoke();
                break;
        }
    }

    /// <summary> Once a frame before the windows: the plan's presses, and its line in the menu. </summary>
    private void StepPlan()
    {
        var config = plugin.Configuration;
        var now = Clock();
        PlanSees sees;
        lock (gate)
            sees = SeePlan(now);

        // The time since the last step, on the service's own clock (microseconds), so it also works outside a drawn frame.
        var dt = planAt == 0 ? 0f : (now - planAt) / 1_000_000f;
        planAt = now;

        switch (Plan.Tick(sees, dt, config.ClimaxBuildUp, config.ClimaxTimer))
        {
            case PlanPress.Faster:
                pressFaster?.Invoke();
                break;
            case PlanPress.Climax:
                FileLog.Write(Plan.ByTimer ? "intimate mode: Climax by itself (the timer)" : "intimate mode: Climax at the end of the build-up");
                pressClimax?.Invoke();
                break;
        }

        var left = Plan.Rising ? Plan.RisingLeft : config.ClimaxTimer * 60f - Plan.GoingFor;
        var key = (Plan.Rising, (int)MathF.Ceiling(left), config.ClimaxTimer);
        if (key == planWordsFor)
            return;

        planWordsFor = key;
        View.AutoNote = Plan.Words(config.ClimaxTimer);
        View.AutoRising = Plan.Rising;
    }

    /// <summary> A socket of the menu's row was pressed: one line in the log, by its name. </summary>
    private void Picked(SocketPick pick, PickResult result)
    {
        string name;
        lock (gate)
            name = State.Sockets.NameOf(pick);

        FileLog.Write(result == PickResult.Taken ? $"intimate menu: {name} picked" : $"intimate menu: {name} picked, out of reach");
    }

    // ---- the frame, from the render hook ----

    /// <summary> True while anything of intimate mode is on, or still fading from the bodies. With the gate held. </summary>
    public bool Busy => busy || State.Active || State.Shown > 0f;

    /// <summary> Whether intimate mode is going on now, and with whom: for the window, which says so under its switch. Any thread. </summary>
    public (bool Running, string With) Status
    {
        get
        {
            lock (gate)
                return (State.Active, State.Active ? partnerName : string.Empty);
        }
    }

    /// <summary>
    /// True while intimate mode could begin any moment (allowed, and a plug is in), is on or still shows, and for
    /// <see cref="EngagedFor"/> seconds after: only then does pairing listen to the partner's screen for it. Any thread.
    /// </summary>
    public bool Engaged => engaged;

    /// <summary>
    /// Once a frame after the state was stepped, in the render hook with the gate held: tells the log as it begins and
    /// ends, keeps who it is with for the menu and for pairing, and has the animations' speed set.
    /// </summary>
    /// <param name="was"> It was on before this frame's step. </param>
    /// <param name="own"> The user's own character as the game has it this frame. </param>
    /// <param name="with"> The partner's, and <paramref name="name"/> their name; nobody once it has faded out. </param>
    /// <param name="loop"> One of the two plays a looping animation. </param>
    /// <param name="whyOff"> Why it ended, in words for the log; only read on the frame it ends. </param>
    /// <param name="near"> It is allowed and a plug is in: it may begin in a moment. </param>
    public void Stepped(bool was, in PaceTarget own, in PaceTarget with, string name, bool loop, string whyOff, float dt, bool near = false)
    {
        var on = State.Active;
        engagedFor = near || on || State.Shown > 0f ? EngagedFor : MathF.Max(0f, engagedFor - MathF.Max(dt, 0f));
        engaged = engagedFor > 0f;
        if (on && !was)
        {
            starts++;
            FileLog.Write($"intimate mode: on with {name} ({(State.Gives ? "own plug in" : "entered")}, {(loop ? "a looping animation plays" : "no looping animation")})");
        }
        else if (!on && was)
        {
            FileLog.Write($"intimate mode: off ({whyOff})");
        }

        if (on)
            (partner, partnerName) = (with, name);

        anyLoop = loop;
        busy = on || State.Shown > 0f;
        if (busy)
        {
            if (Pace is { Works: true } pace)
            {
                pace.Write(own, with, State.Speed, dt);
                paced = true;
            }
        }
        else if (paced)
        {
            // Faded out: every speed goes back exactly as the game had it.
            paced = false;
            Pace?.GiveBack();
        }
    }

    /// <summary> A frame in which intimate mode is neither allowed nor showing anything: pairing stops listening for it a while later. With the gate held. </summary>
    public void Idle(float dt)
    {
        if (engagedFor <= 0f)
            return;

        engagedFor = MathF.Max(0f, engagedFor - MathF.Max(dt, 0f));
        engaged = engagedFor > 0f;
    }

    /// <summary>
    /// The deformer let go of every bone (an error, or the plugin unloads): intimate mode is off at once with nothing
    /// left to fade, and every speed goes back. With the gate held.
    /// </summary>
    public void Released()
    {
        if (State.Active)
            FileLog.Write("intimate mode: off (Entwine let go of every bone)");

        State.Stop("let go");
        busy = false;
        engagedFor = 0f;
        engaged = false;
        if (paced)
        {
            paced = false;
            Pace?.GiveBack();
        }
    }

    // ---- the windows ----

    /// <summary>
    /// Once a frame before the windows are drawn: fills the menu's view, opens the menu as intimate mode begins,
    /// changes the look, and listens for the menu's key.
    /// </summary>
    public void Draw()
    {
        var config = plugin.Configuration;
        var allowed = config.AdultContent && config.IntimateMode;

        // Off and nothing of it left anywhere: nothing is read, nothing is touched.
        if (!allowed && !View.Active && !lookOn && startsSeen == starts)
            return;

        bool on, loop;
        int started;
        string with;
        lock (gate)
        {
            var now = Clock();
            IntimateBridge.Fill(View, State, partnerName, State.InStep(now), now);
            (on, loop, started, with) = (State.Active, anyLoop, starts, partnerName);
        }

        StepPlan();

        // Sync and Line up with the partner: the very view the Touch card draws for them.
        if (on)
            View.Tools = plugin.Tools.ViewOf(plugin.Tools.Who(with));

        // One plain line while the pace cannot set an animation's speed: nothing loops, or the speed cannot be set.
        View.Note = IntimateBridge.NoteFor(on, loop, Pace is { Works: true });

        // The menu opens by itself each time intimate mode begins, also after it was closed the time before.
        if (started != startsSeen)
        {
            startsSeen = started;
            Window.IsOpen = true;
        }

        // Wine red and gold while it is on, for every window of Entwine; back as it ends. Theme eases between them.
        var look = on && allowed && config.IntimateLook;
        if (look != lookOn)
        {
            lookOn = look;
            Theme.Use(look ? Palette.Intimate : Palette.Entwine);
        }

        menuLive = allowed && on;
    }

    // Whether the menu may be shown or hidden by its key: intimate mode is allowed and on. Kept by the frame.
    private bool menuLive;

    /// <summary> The menu's key, as Windows.Hotkeys hears it: shows the menu, or hides it again, while intimate mode is on. </summary>
    public void FlipMenu()
    {
        if (menuLive)
            Window.IsOpen = !Window.IsOpen;
    }


    /// <summary>
    /// Brings the menu back, as /entwine intimate does; after the user left, intimate mode starts again by itself
    /// once the two are joined for a moment, and the menu opens with it.
    /// </summary>
    public MenuAsked OpenMenu()
    {
        var config = plugin.Configuration;
        if (!config.AdultContent || !config.IntimateMode)
            return MenuAsked.NotOn;

        bool on, left;
        lock (gate)
        {
            left = State.Watch.Left;
            State.Return();
            on = State.Active;
        }

        if (on)
            Window.IsOpen = true;
        return on ? MenuAsked.Shown : left ? MenuAsked.Returns : MenuAsked.NotOn;
    }

    /// <summary> The user leaves intimate mode, as /entwine intimate off does: off at once, and not on again until nothing has been in for a moment. False when it was not on. </summary>
    public bool Leave()
    {
        lock (gate)
        {
            var was = State.Active;
            State.Leave();
            if (was)
                FileLog.Write("intimate mode: off (left by the user)");
            return was;
        }
    }

    // ---- pairing ----

    /// <summary> True while what the menu's buttons do is told to the partner, and the partner's is taken: adult content, the mode and its sharing all on. </summary>
    public bool Sharing
    {
        get
        {
            var config = plugin.Configuration;
            return config.Enabled && config.AdultContent && config.IntimateMode && config.IntimateShare;
        }
    }

    /// <summary>
    /// What pairing is to write for the partner right now. False when there is nothing to say to anybody: sharing is
    /// off, or the partner is a companion or nobody the game names. After it ends, the last partner is still named,
    /// so one last record can say so. Any thread.
    /// </summary>
    public bool TryShare(out IntimateOut said)
    {
        said = default;
        if (!Sharing)
            return false;

        lock (gate)
        {
            if (partner.ObjectIndex < 0 || partner.Companion)
                return false;

            said = new IntimateOut(partner.ObjectIndex, partner.GameObjectId, State.Says, State.Share(Clock()), State.Dirty);
            return true;
        }
    }

    /// <summary> Pairing wrote the last change for the partner. Any thread. </summary>
    public void Told()
    {
        lock (gate)
            State.Dirty = false;
    }

    /// <summary>
    /// The partner's screen said this, in a record this many milliseconds old by the mailbox's own clock. Taken only
    /// while sharing is on, intimate mode is on here, and it is on with exactly this character: what anybody else
    /// says is dropped, and nothing said ever begins it. True when it changed the flow here. Any thread.
    /// </summary>
    /// <param name="theirsWinsTies"> True on exactly one of the two screens: the partner's identity is the lower one. </param>
    public bool Hear(int fromIndex, ulong fromId, IntimateWire.Says says, in IntimateShared theirs, int ageMilliseconds, bool theirsWinsTies)
    {
        if (!Sharing)
            return false;

        lock (gate)
        {
            if (!State.Active || partner.Companion || partner.ObjectIndex != fromIndex || partner.GameObjectId != fromId)
                return false;

            var now = Clock();
            return State.Hear(says, theirs, IntimateBridge.Before(now, ageMilliseconds), theirsWinsTies, now);
        }
    }

    // ---- when the game changes under it ----

    private void OnZone(uint territory) => Forget();

    private void OnLogout(int type, int code) => Forget();

    /// <summary> A change of zone or a logout: whoever sets the speed forgets its characters and writes nothing. </summary>
    private void Forget()
    {
        try
        {
            lock (gate)
            {
                paced = false;
                partner = PaceTarget.None;
                Pace?.Forget();
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Entwine could not forget the animation speeds.");
        }
    }

    /// <summary> As the plugin unloads, on the game's main thread: every speed goes back as the game had it. </summary>
    public void Dispose()
    {
        Plugin.ClientState.TerritoryChanged -= OnZone;
        Plugin.ClientState.Logout -= OnLogout;
        try
        {
            lock (gate)
            {
                paced = false;
                Pace?.GiveBack();
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Entwine could not give the animation speeds back.");
        }
    }
}
