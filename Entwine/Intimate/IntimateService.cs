using System;
using System.Numerics;
using System.Threading;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Intimate;

/// <summary> Intimate mode in the plugin: it owns the state (when it is on, the pace, the climax), the menu's view and the menu itself, and stands between them and everybody else. </summary>
internal sealed class IntimateService : IDisposable
{
    /// <summary> What asking for the menu came to (/entwine intimate). </summary>
    public enum MenuAsked
    {
        /// <summary> It is on: the menu shows. </summary>
        Shown,

        /// <summary> It was not on: it is now, with nobody in it yet, and its menu shows. </summary>
        Started,

        /// <summary> Something keeps the user from being in it alone (<see cref="WhyNotAlone"/>): it starts by itself once the two are joined for a moment. </summary>
        NotNow,

        /// <summary> Not allowed: one of its switches is off. </summary>
        NotOn,
    }

    private readonly Plugin plugin;
    private readonly object gate;

    /// <summary> When it is on, with whom, the pace and the climax. </summary>
    public IntimateState State { get; } = new();

    /// <summary> What the menu shows. </summary>
    public IntimateView View { get; } = new();

    /// <summary> The climax of the round is over, and nobody pressed Again yet. </summary>
    public bool Rested
    {
        get
        {
            lock (gate)
                return State.Active && State.Flow.WasHad(Clock());
        }
    }

    /// <summary> The menu. </summary>
    public IntimateWindow Window { get; }

    /// <summary> Whoever sets the speed of the game's own animations (Interop.AnimSpeed, put here by the plugin); used only while it works. </summary>
    public IPaceWriter? Pace { get; set; }

    /// <summary> Whoever keeps the user's own character in place while the menu's lock is on (Interop.MoveLock, put here by the plugin). </summary>
    public IStayPut? StayPut { get; set; }


    /// <summary> Kept in place, the own character walked off all the same (something the lock does not hold): seen in the render pass, acted on in the frame update. </summary>
    private volatile bool stayWalked;

    /// <summary> A round has just begun, and with it Stay in place is still to come on; and the character stands still, as last seen. </summary>
    private volatile bool stayNew, ownStands;

    /// <summary> Frames in a row in which the lock was on and nothing held the character; and after how many it goes off. </summary>
    private int stayIdle;
    private const int StayIdleMost = 30;

    /// <summary> The toast when the user kept moving until the lock let go. </summary>
    internal const string StayFreeTitle = "Free to move", StayFreeWords = "You kept trying to move, so Stay in place is off.";

    /// <summary> What the toast says when something that is no key moved the character, like following somebody: that cannot be held. </summary>
    internal const string StayMovedWords = "Something moved you, like /follow, so Stay in place is off.";

    /// <summary> The one clock (IntimateBridge.Now). </summary>
    public Func<long> Clock { get; set; } = IntimateBridge.Now;

    private long planAt;
    private bool roseLast;

    /// <summary> The partner's longer build-up is rising: when their plugin presses Climax, by this clock; 0 for none. </summary>
    private long partnerRisesUntil;

    /// <summary> How long until the partner's rising build-up presses Climax, in seconds; 0 while none rises. </summary>
    public float PartnerRisingLeft
    {
        get
        {
            var until = Interlocked.Read(ref partnerRisesUntil);
            return until == 0 ? 0f : MathF.Max(0f, (until - Clock()) / 1_000_000f);
        }
    }

    private string partnerName = string.Empty;
    private PaceTarget partner = PaceTarget.None;

    /// <summary> The round alone that goes on is the floating friend's: pairs are told nothing of it. </summary>
    private bool friendMoves;

    /// <summary> Who the round was with in the last step, null for alone; and how much the pace shows on the user's own loop while a hand of theirs takes it instead. </summary>
    private object? roundWith;
    private float loopShare = 1f, loopVelocity, setShare = 1f, setVelocity;

    /// <summary> The user's own held hand strokes at their own places, or did a moment ago. Written by the deformer with the gate held. </summary>
    public bool HandAt { get; set; }

    /// <summary> The speed the user set for their own emotes (1 is the game's): alone the pace goes from there. Written by the deformer with the gate held. </summary>
    public float OwnSet { get; set; } = 1f;

    /// <summary> What keeps the user from being in it alone right now, in words after "Not": empty while nothing does. Written by the deformer with the gate held. </summary>
    public string WhyNotAlone { get; set; } = string.Empty;

    /// <summary> The user's own body takes no part in anything for adults: nothing ever starts for it. Written by the deformer with the gate held. </summary>
    public bool OwnTakesNoPart { get; set; }
    private bool anyLoop, busy, paced;

    /// <summary> Another plugin plays the animation of one of the two (see <see cref="AnimHold"/>): the pace leaves it alone, or that plugin follows it. </summary>
    private bool heldStill, heldPaced;

    /// <summary> An animation of Entwine's own is laid on the user (see Anims.AnimLayer): the pace goes to its clock, which both bodies go by. </summary>
    private bool ours;

    /// <summary> Alone, the pace has had the user's loop at another speed than everybody else's: it is out of step with them. </summary>
    private bool drifted, stepAgain;

    // The animation of the tab the two play stays where its last thrust ends, by this screen: whoever watches them is told.
    private bool stays;
    private int starts;

    private int startsSeen;
    private bool lookOn;

    /// <summary> Whether the pace is on the two this frame: off as soon as they are out, walk away or stop their loop, while intimate mode still waits to end. </summary>
    private readonly PaceHold hold = new();

    /// <summary> Somebody played at the pace last frame; and the log was told the pace let go, and not yet that it is back. </summary>
    private bool pacing, toldOff;

    /// <summary> A longer build-up and a climax by itself (see <see cref="ClimaxPlan"/>): stepped once a frame before the windows. </summary>
    public ClimaxPlan Plan { get; } = new();

    private Action? pressSlower, pressFaster, pressClimax, pressAgain;

    private (bool Rising, int Seconds, float Timer) planWordsFor = (false, -1, -1f);

    public IntimateService(Plugin plugin)
    {
        this.plugin = plugin;
        gate = plugin.Deformer.Gate;
        // While it films it hides where it would be in the picture.
        Window = new IntimateWindow(View, () => plugin.Configuration.AdultContent && plugin.Configuration.IntimateMode && plugin.Records is not { HidesMenu: true })
        {
            IsOpen = false,

            Position = new Vector2(546f, 60f),
            PositionCondition = ImGuiCond.FirstUseEver,
        };

        IntimateBridge.Wire(View, State, gate, () => Clock(), Pressed, Picked, Finished);
        View.SetSounds = on =>
        {
            plugin.Configuration.IntimateSounds = on;
            plugin.Configuration.Save();
            plugin.Sounds.Refresh();
            FileLog.Write($"sounds: switched {(on ? "on" : "off")} in the menu");
        };
        View.PickFriend = opening =>
        {
            if (opening is < 0 or > 2 || plugin.Orbiters is not { } friends)
                return;

            var (which, goesIn) = friends.Toggle(Companions.OrbiterPlace.Vagina + opening);
            if (which >= 0)
                FileLog.Write($"intimate menu: floating friend {which + 1} goes {(goesIn ? $"into the {IntimateView.FriendNames[opening].ToLowerInvariant()}" : "out again")}");
        };
        View.PickFriendAim = aim =>
        {
            var friend = plugin.Configuration.Orbiter ??= new Companions.OrbiterConfig();
            friend.Aim = Math.Clamp(aim, 0, (int)FinishAim.Back);
            plugin.Configuration.Save();
            FileLog.Write($"intimate menu: the floating friend pulls out aimed {IntimateBridge.AimNames[friend.Aim].ToLowerInvariant()}");
        };
        View.SetFriendDepth = (share, done) =>
        {
            var friend = plugin.Configuration.Orbiter ??= new Companions.OrbiterConfig();
            friend.Depth = Math.Clamp(share, Companions.OrbiterConfig.DepthLeast, Companions.OrbiterConfig.DepthMost);
            if (!done)
                return;

            plugin.Configuration.Save();
            FileLog.Write($"intimate menu: the floating friend goes {friend.Depth * 100f:F0} % of the way in");
        };
        View.PickFriendFinish = pull =>
        {
            var friend = plugin.Configuration.Orbiter ??= new Companions.OrbiterConfig();
            friend.PullOut = pull;
            plugin.Configuration.Save();
            FileLog.Write($"intimate menu: the floating friend {(pull ? "pulls out to cum" : "cums inside")}");
        };
        View.SetStay = on =>
        {
            FileLog.Write($"intimate menu: stay in place {(on ? "on" : "off")}");
            (stayWalked, stayIdle) = (false, 0);
            StayPut?.LetGo(on ? "asked anew" : "switched off in the menu");
        };
        View.KeepStay = on =>
        {
            plugin.Configuration.IntimateStay = on;
            plugin.Configuration.Save();
        };
        View.SetShot = on => SayShot(plugin.Shots?.Set(on, "the intimate menu"));
        View.Compact = plugin.Configuration.IntimateCompact;
        View.Moments = plugin.Configuration.IntimateNewMenu;
        View.SetCompact = on =>
        {
            plugin.Configuration.IntimateCompact = on;
            plugin.Configuration.Save();
        };

        View.Start = () =>
        {
            FileLog.Write("intimate menu: Start");
            OpenMenu();
        };
        View.Shut = ShutMenu;
        View.Leave = () =>
        {
            FileLog.Write("intimate menu: End");
            EndRound();
        };
        View.PausePair = () =>
        {
            if (PartnerPair() is not { } pair)
                return;

            FileLog.Write("intimate menu: Pause");
            Windows.PairPrompts.Pause(plugin, pair.Mine, pair.Identity, null);
        };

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
            IntimateButton.Again => $"intimate menu: Again (starts at pace {pace})",
            IntimateButton.Slower when did == IntimateDid.HeldBack => $"intimate menu: Slower, held back (pace {pace})",
            _ => $"intimate menu: {button} (pace {pace})",
        });
    }

    /// <summary> What the plan needs to know of the flow right now. </summary>
    private PlanSees SeePlan(long now)
        => new(State.Active, State.Flow.HasClimax, State.Flow.Step, State.Flow.TopStep, State.May(IntimateButton.Faster, now), State.May(IntimateButton.Climax, now),
            State.Solo, State.Solo ? ClimaxPlan.RingDrive(State.Touch, ownLoop, IntimatePace.Of(State.Flow.Step)) : 0f, State.Flow.WasHad(now));

    /// <summary> The user's own looping animation plays this frame. </summary>
    private bool ownLoop;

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

    /// <summary> Once a game frame, also while the game's interface is hidden: the build-up and the timer go on. </summary>
    public void Tick()
    {
        var config = plugin.Configuration;
        View.Compact = config.IntimateCompact;
        View.Moments = config.IntimateNewMenu;
        View.Sounds = config.IntimateSounds;
        StepStay(config);
        (View.Shot, View.ShotNote) = (plugin.Shots is { On: true }, plugin.Shots?.Note ?? string.Empty);
        if (Interlocked.Exchange(ref overWords, null) is { } over)
            plugin.Toasts.Say(RoundOverTitle, over, Windows.ToastKind.Info, TimeSpan.FromSeconds(5));
        if (config.AdultContent && config.IntimateMode || View.Active)
            StepPlan();
    }

    /// <summary> Stay in place goes off by itself: with the round or intimate mode's switches, when the user walks off or keeps trying to,
    /// when the game needs the character free, and when nothing holds it any more. </summary>
    private void StepStay(Configuration config)
    {
        View.StayNote = StayPut?.Failure ?? string.Empty;
        if (!View.Stay && !stayNew)
            return;

        bool on;
        lock (gate)
            on = State.Active;

        // A round begins with it. Not before the character stands still: the last step into it is nobody trying to move. And not while its lock is out of sight.
        if (stayNew && (!on || ownStands))
        {
            stayNew = false;
            if (on && !View.Stay && config.IntimateStay && !config.AnimWalks && StayPut != null && View.StayNote.Length == 0 && !plugin.Hidden)
            {
                (View.Stay, stayWalked, stayIdle) = (true, false, 0);
                StayPut.LetGo("a round began");
                FileLog.Write("intimate menu: stay in place on, as the round begins");
            }
        }

        if (!View.Stay)
            return;

        var ended = StayPut?.Ended ?? StayEnd.None;
        stayIdle = StayPut is { Holding: false } ? stayIdle + 1 : 0;
        var why = !(config.Works && config.AdultContent && config.IntimateMode) ? "intimate mode is off"
            : !on ? "the round is over"
            : ended == StayEnd.KeptMoving ? "the user kept moving"
            : ended != StayEnd.None || View.StayNote.Length > 0 ? "the game needs the character free, or it cannot hold"
            : stayWalked ? "the character walked off"
            : stayIdle > StayIdleMost ? "nothing held it any more"
            : null;
        if (why == null)
            return;

        var walked = stayWalked && on && ended == StayEnd.None && View.StayNote.Length == 0;
        View.Stay = false;
        (stayWalked, stayIdle) = (false, 0);
        StayPut?.LetGo(why);
        FileLog.Write($"intimate menu: stay in place off ({why})");
        if (ended == StayEnd.KeptMoving && on)
            plugin.Toasts.Say(StayFreeTitle, StayFreeWords, Windows.ToastKind.Info, TimeSpan.FromSeconds(4));
        else if (walked)
            plugin.Toasts.Say(StayFreeTitle, StayMovedWords, Windows.ToastKind.Info, TimeSpan.FromSeconds(4));
    }

    /// <summary> Why the shot did not do as asked, if it did not. </summary>
    private void SayShot(string? words)
    {
        if (words is { Length: > 0 })
            plugin.Toasts.Say(ShotControl.Name, words, Windows.ToastKind.Info, TimeSpan.FromSeconds(3));
        View.Shot = plugin.Shots is { On: true };
    }

    /// <summary> The plan's presses, and its line in the menu. </summary>
    private void StepPlan()
    {
        var config = plugin.Configuration;
        var now = Clock();
        PlanSees sees;
        lock (gate)
            sees = SeePlan(now);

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

        if (Plan.Rising != roseLast)
        {
            roseLast = Plan.Rising;
            lock (gate)
                State.Dirty = true;
        }

        if (!sees.Active || sees.HasClimax || sees.Solo)
            Interlocked.Exchange(ref partnerRisesUntil, 0);

        var theirs = Plan.Rising ? 0f : PartnerRisingLeft;
        var rising = Plan.Rising || theirs > 0f;
        var left = Plan.Rising ? Plan.RisingLeft : theirs > 0f ? theirs : config.ClimaxTimer * 60f - Plan.GoingFor;
        View.Ring = sees.Solo ? Plan.Ring : 0f;
        var key = (rising, (int)MathF.Ceiling(left), sees.Solo ? -1f : config.ClimaxTimer);
        if (key == planWordsFor)
            return;

        planWordsFor = key;
        View.AutoNote = theirs > 0f ? ClimaxPlan.RisingWords(theirs) : Plan.Words(config.ClimaxTimer, sees.Solo);
        View.AutoRising = rising;
    }

    /// <summary> A socket of the menu's row was pressed: one line in the log, by its name. </summary>
    private void Picked(SocketPick pick, PickResult result)
    {
        string name;
        lock (gate)
            name = State.Sockets.NameOf(pick);

        FileLog.Write(result == PickResult.Taken ? $"intimate menu: {name} picked" : $"intimate menu: {name} picked, out of reach");
    }

    /// <summary> How the climax ends was picked on the menu: kept for the next round, with one line in the log. Without a place the one kept stays: the rule moved it, not the user. </summary>
    private void Finished(bool pullOut, FinishAim? aim)
    {
        var config = plugin.Configuration;
        config.IntimatePullOut = pullOut;
        if (aim is { } onto)
            config.IntimateAim = (int)onto;
        config.Save();
        FileLog.Write($"intimate menu: finish {(!pullOut ? "inside" : aim is { } to ? $"pulled out, aimed {IntimateBridge.AimNames[(int)to].ToLowerInvariant()}" : "pulled out")}");
    }

    /// <summary> True while anything of intimate mode is on, or still fading from the bodies. </summary>
    public bool Busy => busy || State.Active || State.Shown > 0f;

    /// <summary> Whether intimate mode is running and with whom, for the window; with nobody for a round alone.
    /// "Left": the round was ended, and it waits until nothing is in before it may start again. </summary>
    public (bool Running, string With, bool Left) Status
    {
        get
        {
            lock (gate)
                return (State.Active, State.Active && !State.Solo ? partnerName : string.Empty, !State.Active && State.Watch is { Left: true, LeftSomebody: true });
        }
    }

    /// <summary> What a toast is still to say of a round that something ended by itself; null for nothing. </summary>
    private string? overWords;

    /// <summary> The toast's title when a round is ended, and what it says when the user ended it. </summary>
    internal const string RoundOverTitle = "Round over", RoundOverWords = "Ended for both of you. It starts again once you pull out.",
        RoundAndAnimationWords = "Ended for both of you, and the animation with it.";

    /// <summary> The cross on the menu, the Leave key or /entwine intimate off: the round ends for both, and with it whatever animation plays on the user and the shot. A toast says so, unless
    /// <paramref name="says"/> is off; alone the menu just goes. False while there is no round. On the game's main thread. </summary>
    public bool EndRound(bool says = true)
    {
        bool solo, on;
        lock (gate)
            (solo, on) = (State.Solo, State.Active);
        if (!on && View.Lingers)
        {
            ShutMenu();
            return true;
        }

        if (!Leave())
            return false;

        // At once, not a moment after the animation as when that ends by itself.
        // But not while it is filmed: that fades out first, and the shot goes off with it.
        if (plugin.Records is not { Filming: true })
        {
            if (plugin.Shots is { On: true } shots)
                shots.Set(false, "the round was ended");
            View.Shot = false;
        }

        var played = plugin.Animations is { State: not Anims.AnimState.Nothing };
        plugin.Animations?.StopAll("the round was ended");
        if (says && !solo)
            plugin.Toasts.Say(RoundOverTitle, played ? RoundAndAnimationWords : RoundOverWords, Windows.ToastKind.Info, TimeSpan.FromSeconds(5));
        return true;
    }

    /// <summary> What the toast says when the partner ended the round. </summary>
    internal static string PartnerEndedWords(string name) => $"{Windows.ToolsView.FirstName(name)} ended the round. It starts again once you pull out.";

    /// <summary> Once a frame after the state was stepped, in the render hook with the gate held. Joined: the plug is still in a socket of the partner, at any depth. </summary>
    public void Stepped(bool was, in PaceTarget own, in PaceTarget with, string name, bool loop, string whyOff, float dt, bool joined = true, string tells = "")
    {
        if (tells.Length > 0)
            Interlocked.Exchange(ref overWords, tells);
        var on = State.Active;
        var now = on ? State.Partner : null;
        var joins = on && now != null && (!was || !ReferenceEquals(now, roundWith));
        var leaves = on && was && now == null && roundWith != null;
        roundWith = now;
        // As the pace had let go of the two already, no speed of it is left to ease out.
        if (leaves && !hold.Held)
            State.Flow.DropOver();
        if (joins || leaves)
            hold.Reset();
        if (on && !was && now == null)
        {
            starts++;
            stayNew = true;
            FileLog.Write($"intimate mode: on, alone ({(State.Watch.ByStart ? "started from the menu" : "begun by the user's own hand")})");
        }
        else if (leaves)
        {
            FileLog.Write($"intimate mode: goes on alone ({State.Watch.Why})");
        }

        if (joins)
        {
            (stepAgain, drifted) = (was && drifted, false);
            starts++;
            stayNew = true;
            FileLog.Write($"intimate mode: on with {name} ({(State.Gives ? "own plug in" : "entered")}, {(loop ? "a looping animation plays" : "no looping animation")}{(was ? ", over from alone" : string.Empty)})");

            // The one who gives begins with the finish they picked last: said to the partner like any pick.
            var config = plugin.Configuration;
            if (State.Gives && config.IntimatePullOut)
                State.BeginFinish(true, (FinishAim)Math.Clamp(config.IntimateAim, 0, (int)FinishAim.Back));
        }
        else if (!on && was)
        {
            FileLog.Write($"intimate mode: off ({whyOff})");
        }

        // Gone on alone, or begun alone: there is nobody to write for any more, only pairs who watch.
        if (now != null)
            (partner, partnerName) = (with, name);
        else if (on)
            partner = PaceTarget.None;

        // Moved by the floating friend it is the user's alone, also while the friend rests at the climax it brought on: with cum off nobody else keeps count of that.
        friendMoves = on && now == null && (State.Touch.Does == Deform.SoloHand.Friend || plugin.Cum is { FriendBrings: true } || (friendMoves && State.Flow.HasClimax));

        // Kept in place: held for as long as the round goes on and the character does not walk off by something other than a key.
        ownStands = !own.Moving;
        if (on && View.Stay)
        {
            if (own.Moving)
                stayWalked = true;
            else
                StayPut?.Hold();
        }

        (anyLoop, ownLoop) = (loop, own.LoopsNow);
        var keeps = plugin.Tools?.Held is { On: true } keeper && (keeper.Has(own) || keeper.Has(with)) ? keeper : null;
        // Another plugin took over or let go: the loops seen until now were not the game's own, so the pace looks at the two anew.
        if ((heldStill || heldPaced) != (keeps != null) || ours != own.Ours)
            hold.Reset();
        (heldStill, heldPaced, ours) = (keeps is { Follows: false }, keeps is { Follows: true }, own.Ours);
        busy = on || State.Shown > 0f;

        // Alone the pace is the user's hand's while that goes on, and their loop goes back to its own speed.
        var solo = on && now == null;
        if (on && !was)
            (setShare, setVelocity) = (solo ? 1f : 0f, 0f);
        else if (on)
            setShare = DeformMath.Ease(setShare, solo ? 1f : 0f, ref setVelocity, dt, IntimatePace.EaseFor);
        loopShare = DeformMath.Ease(loopShare, solo && HandAt ? 0f : 1f, ref loopVelocity, dt, IntimatePace.EaseFor);
        var held = plugin.Tools?.Held;
        var (seenOwn, seenWith) = (held?.Seen(own) ?? own, held?.Seen(with) ?? with);
        var change = hold.Step(on, joined || solo, seenOwn, solo ? PaceTarget.None : seenWith, dt);
        var works = busy && Pace is { Works: true };
        if (change == PaceHoldChange.LetGo && works && (pacing || own.Paced || with.Paced))
        {
            FileLog.Write($"animation speed: given back: {hold.Why}");
            toldOff = true;
        }
        else if (change == PaceHoldChange.Again && toldOff)
        {
            FileLog.Write("animation speed: the pace is back on");
            toldOff = false;
        }

        if (!on)
            toldOff = false;

        var ownSpeed = (1f + (State.Speed - 1f) * loopShare) * (1f + (OwnSet - 1f) * setShare);

        // An animation of the Animations tab makes its last thrust by the round's climax: with somebody, not alone, and only the one the animation is with.
        plugin.Deformer.Anims.LastThrusts = plugin.Configuration.AnimLastThrust;
        // After the climax it rests there where the other one's screen does that as well; a companion has none of its own.
        var rests = partner.Companion || State.PartnerRests;
        stays = on && !solo && rests && plugin.Deformer.Anims.Stays;
        var (inIt, times) = (on && !solo && name.Length > 0 && name == plugin.Deformer.Anims.With, State.Times(Clock()));
        plugin.Deformer.Anims.Coming = inIt ? Anims.LastThrust.CueOf(times, State.Socket.Out, rests) : default;
        // Also where one of the two screens does not rest right now: once both do, this one still can.
        plugin.Deformer.Anims.Afterwards = inIt && times.Phase == IntimatePhase.After;
        plugin.Deformer.Anims.Pace(busy && ours && hold.Held, ownSpeed, dt, on && !solo && State.Now.Phase == IntimatePhase.Flow ? IntimatePace.Of(State.Now.Step) : null);
        var (ownAsk, withAsk) = (new PaceAsk(hold.Apply(own), ownSpeed), new PaceAsk(hold.Apply(with), State.PartnerSpeed));
        if (held is { On: true })
        {
            held.Pace(works && hold.Held, ownSpeed, dt);
            (ownAsk, withAsk) = (held.Ask(own, ownAsk.Target, ownAsk.Speed), held.Ask(with, withAsk.Target, withAsk.Speed));
        }

        pacing = works && (ownAsk.Target.Paced || withAsk.Target.Paced);
        if (stepAgain && now != null && MathF.Abs(State.Flow.Over) < 0.005f && setShare < 0.005f)
        {
            stepAgain = false;
            plugin.Tools?.InStepAgain(name);
        }

        stepAgain &= now != null;
        drifted = on && (drifted || (solo && pacing && MathF.Abs(ownSpeed - 1f) > 0.02f));
        if (busy)
        {
            if (Pace is { Works: true } pace)
            {
                pace.Write(ownAsk.Target, withAsk.Target, ownAsk.Speed, withAsk.Speed, dt);
                paced = true;
            }
        }
        else if (paced)
        {
            paced = false;
            held?.NoPace();
            Pace?.GiveBack("intimate mode is over");
        }
    }

    /// <summary> Line up let go of someone because one of the two moved away: with the partner, the pace lets go too. </summary>
    public void Moved(string name)
    {
        if (State is { Active: true, Solo: false } && string.Equals(name, partnerName, StringComparison.Ordinal))
            hold.Moved();
    }

    /// <summary> The deformer let go of every bone (an error, or the plugin unloads): intimate mode is off at once with nothing left to fade, and every speed goes back. </summary>
    public void Released()
    {
        if (State.Active)
            FileLog.Write("intimate mode: off (Entwine let go of every bone)");

        State.Stop("let go");
        hold.Reset();
        pacing = toldOff = false;
        busy = false;
        if (paced)
        {
            paced = false;
            Pace?.GiveBack("Entwine let go of every bone");
        }
    }

    /// <summary> The real pair the round is with; null alone, with a companion or with anybody else. </summary>
    private Pairing.PairLink? PartnerPair()
    {
        int index;
        ulong id;
        lock (gate)
            (index, id) = State is { Active: true, Solo: false } && !partner.Companion ? (partner.ObjectIndex, partner.GameObjectId) : (-1, 0UL);
        return index >= 0 ? plugin.Pairing?.RealPair(index, id) : null;
    }

    /// <summary> Once a frame before the windows are drawn: fills the menu's view, opens the menu as intimate mode begins, changes the look, and listens for the menu's key. </summary>
    /// <summary> The menu's row for the floating friends, in a round with one out and a model that goes in: which of the user's openings are on, which have a friend and which somebody else has. Under the gate. </summary>
    private void FillFriend(bool on)
    {
        var (friend, friends) = (plugin.Configuration.Orbiter, plugin.Orbiters);
        View.ShowFriend = on && friend != null && friends is { AnyGoesIn: true };
        View.FriendCums = View.ShowFriend && friends!.AnyCums;
        View.FriendPullOut = friend?.PullOut == true;
        View.FriendDepth = friend?.Depth ?? Companions.OrbiterConfig.DepthMost;
        View.FriendAim = Math.Clamp(friend?.Aim ?? 0, 0, (int)FinishAim.Back);
        if (!View.ShowFriend)
        {
            // Sent away, or none goes in any more: nobody of them is anywhere. Which openings there are stays, so the menu's places do.
            Array.Clear(View.FriendIn);
            Array.Clear(View.FriendTaken);
            return;
        }

        var me = plugin.Deformer.LocalName.Length > 0 ? plugin.Deformer.Find(plugin.Deformer.LocalName)?.Runtime : null;
        string[] templates = [Deform.PartTemplates.Vagina, Deform.PartTemplates.Anus, Deform.PartTemplates.Mouth];
        for (var i = 0; i < templates.Length; i++)
            View.FriendReach[i] = me?.Sockets.Exists(socket => socket.Setup.Template == templates[i] && socket.Setup.Enabled && socket.Found) == true;
        for (var i = 0; i < templates.Length; i++)
        {
            var place = Companions.OrbiterPlace.Vagina + i;
            (View.FriendIn[i], View.FriendTaken[i]) = (friends!.HolderOf(place) >= 0, friends.IsTaken(place));
        }

        View.FriendsOut = friends!.GoingIn;
    }

    public void Draw()
    {
        var config = plugin.Configuration;
        var allowed = config.AdultContent && config.IntimateMode;

        if (!allowed && !View.Active && !lingers && !lookOn && startsSeen == starts)
            return;

        bool on, loop, solo, kept, own, byFriend;
        int started;
        string with;
        lock (gate)
        {
            var now = Clock();
            solo = State.Solo;
            IntimateBridge.Fill(View, State, solo ? string.Empty : partnerName, State.InStep(now), now, ownLoop);

            // The round of the last frame ended, and not because one of the two ended it: the menu stays. Out of sight while the user could not start one either.
            if (State.Active)
                (lingers, lastAlone, lastWith) = (false, solo, solo ? lastWith : partnerName);
            else
                lingers = (lingers || menuLive) && allowed && config.IntimateMenuStays && Window.IsOpen;
            View.Lingers = lingers && config.Works && !OwnTakesNoPart && WhyNotAlone.Length == 0;
            View.MayStart = View.Lingers && State.Watch.MayStart && !Stopped;
            if (View.Lingers)
                IntimateBridge.Linger(View, lastAlone);

            FillFriend(State.Active);
            plugin.Cum?.FillHolds(View.OwnHolds, View.TheirHolds, lastWith);
            byFriend = solo && friendMoves;
            (on, loop, started, with) = (State.Active, anyLoop, starts, partnerName);
            kept = heldStill;
            loop |= heldPaced;
            own = ours;
        }

        // Entwine's own animation needs nothing of the game's to go faster or slower.
        var works = own || Pace is { Works: true };

        View.MaySlower |= Plan.Rising;
        View.MayPause = on && !solo && PartnerPair() != null;
        if (on || View.Lingers)
            View.Tools = View.Solo ? noTools : plugin.Tools.ViewOf(plugin.Tools.Who(on ? with : lastWith));

        // Sync is on by itself in a round with somebody; with the menu of before it is a press, as it was.
        if (on && !solo && View.Moments)
            plugin.Tools.RoundSync(plugin.Tools.Who(with), View.Tools, View.Stage == Windows.IntimateStage.Going);
        else
            plugin.Tools.RoundSync(default, null, false);

        View.Note = solo ? on && View.Moves == SoloMoves.Emote && !works ? IntimateBridge.NoSpeedNote : string.Empty
            : on && kept ? AnimHold.Words : IntimateBridge.NoteFor(on, loop, works);
        // Pairs near see a round alone with Cum switched off too. One the floating friend moves, or a climax it brings on, is told to nobody (TryShare): pairs see nothing of it then.
        View.OnlyHere = !config.PairingEnabled || byFriend;
        plugin.Cum?.FillView(View.Cum);

        if (started != startsSeen)
        {
            startsSeen = started;
            Window.IsOpen = true;
        }

        var look = on && allowed;
        if (look != lookOn)
        {
            lookOn = look;
            Theme.Use(look ? Palette.Intimate : Palette.Entwine);
        }

        menuLive = allowed && on;
    }

    private bool menuLive;

    /// <summary> No round goes on, and the menu of the last one stays until the user closes it; whether they were alone in that, and who was last with them. </summary>
    private bool lingers, lastAlone;
    private string lastWith = string.Empty;

    /// <summary> Closes the menu that stayed after a round. </summary>
    private void ShutMenu()
    {
        lingers = View.Lingers = Window.IsOpen = false;
        FileLog.Write("intimate menu: closed after the round");
    }

    /// <summary> Sync and Line up of a round alone: nothing to press. </summary>
    private readonly ToolsView noTools = new();

    /// <summary> The menu's key, as Windows.Hotkeys hears it: shows the menu, or hides it again, while intimate mode is on; while it is not, it starts one alone. </summary>
    public void FlipMenu()
    {
        if (!menuLive && View.Lingers)
        {
            ShutMenu();
            return;
        }

        if (!menuLive)
        {
            if (OpenMenu() == MenuAsked.NotNow)
                plugin.Toasts.Say("Not now", NotNowWords, Windows.ToastKind.Info, TimeSpan.FromSeconds(4));
            return;
        }

        Window.IsOpen = !Window.IsOpen;

        // Hidden, its lock is out of sight: the character is free, as when everything is hidden.
        if (!Window.IsOpen && View.Stay)
        {
            View.Stay = false;
            View.SetStay?.Invoke(false);
        }
    }

    /// <summary> Why a round alone does not start now, in one plain sentence. </summary>
    public string NotNowWords => Stopped ? "Entwine stopped after an error." : WhyNotAlone.Length > 0 ? $"Not {WhyNotAlone}." : "Not while your character is not there.";

    /// <summary> Bones are no longer moved, after an error or without the hook: a round would be a menu and nothing else. </summary>
    public bool Stopped => plugin.Deformer.Fault != null || plugin.RenderHook is { Failure: not null };

    /// <summary> Opens the menu, as its button, its key and /entwine intimate do: brings it back while a round goes on, and starts one alone while none does. </summary>
    public MenuAsked OpenMenu()
    {
        var config = plugin.Configuration;
        if (!config.Works || !config.AdultContent || !config.IntimateMode)
            return MenuAsked.NotOn;

        bool on, started;
        lock (gate)
        {
            started = !Stopped && State.Begin();
            on = State.Active;
        }

        if (on)
            Window.IsOpen = true;
        return started ? MenuAsked.Started : on ? MenuAsked.Shown : MenuAsked.NotNow;
    }

    /// <summary> The round alone is over: off at once, and not on again until nothing has been in for a moment. What the user presses is <see cref="EndRound"/>. </summary>
    public bool Leave()
    {
        lock (gate)
        {
            var was = State.Active;
            State.Leave();
            menuLive = lingers = false;
            if (was)
                FileLog.Write("intimate mode: off (left by the user)");
            return was;
        }
    }

    /// <summary> True while what the menu's buttons do is told to the partner, and the partner's is taken: Entwine, adult content and intimate mode all on. </summary>
    public bool Sharing
    {
        get
        {
            var config = plugin.Configuration;
            return config.Works && config.AdultContent && config.IntimateMode;
        }
    }

    /// <summary> What pairing is to write for the partner right now. </summary>
    /// <param name="anyone"> Also a round alone or with a companion, which has no partner to write for: for the pairs near who watch. Nobody is named then. </param>
    public bool TryShare(out IntimateOut said, bool anyone = false)
    {
        said = default;
        if (!Sharing)
            return false;

        lock (gate)
        {
            var nobody = partner.ObjectIndex < 0 || partner.Companion;
            if (nobody && !(anyone && State.Active))
                return false;

            // Alone, what the floating friend moves is told to nobody, as the menu says (IntimateView.OnlyHere).
            if (nobody && State.Solo && friendMoves)
                return false;

            var rising = Plan.Rising ? Math.Max(100, (int)(Plan.RisingLeft * 1000f)) : 0;
            said = new IntimateOut(nobody ? -1 : partner.ObjectIndex, nobody ? 0UL : partner.GameObjectId, nobody ? IntimateWire.Says.On : State.Says, State.Share(Clock()) with { RisingIn = rising },
                State.Dirty, (State.Gives ? RoundWire.Has.Gives : 0) | (State.Socket.Out ? RoundWire.Has.Out : 0) | (State.Rocks ? RoundWire.Has.Rocks : 0)
                             | (plugin.Configuration.AnimLastThrust ? RoundWire.Has.Thrusts : 0) | (stays ? RoundWire.Has.Rests : 0) | (State.Solo ? RoundWire.Has.Alone : 0) | (State.Solo && loopShare > 0.5f ? RoundWire.Has.Loops : 0)
                             | (!nobody && !State.Solo && plugin.Tools is { } tools && tools.KeepsInStep(partnerName, plugin.Configuration.IntimateNewMenu) ? RoundWire.Has.InStep : 0), State.Socket.Pick);
            return true;
        }
    }

    /// <summary> Whether this screen shows what pairs near say of rounds of their own: Entwine and adult content on. The switch of intimate mode is for the user's own rounds. </summary>
    public bool Watching => plugin.Configuration is { Works: true, AdultContent: true };

    /// <summary> Pairing wrote the last change for the partner. </summary>
    public void Told()
    {
        lock (gate)
            State.Dirty = false;
    }

    /// <summary> The partner's screen said this, in a record this many milliseconds old by the mailbox's own clock. </summary>
    public bool Hear(int fromIndex, ulong fromId, IntimateWire.Says says, in IntimateShared theirs, int ageMilliseconds, bool theirsWinsTies)
    {
        if (!Sharing)
            return false;

        string ended;
        lock (gate)
        {
            if (!State.Active || State.Solo || partner.Companion || partner.ObjectIndex != fromIndex || partner.GameObjectId != fromId)
                return false;

            // The partner ended the round (End on their menu, their Leave key, or /entwine intimate off): it ends here too, so both speeds go back.
            if ((says & IntimateWire.Says.Left) == 0 || (says & IntimateWire.Says.On) != 0)
            {
                var now = Clock();
                var left = (says & IntimateWire.Says.On) != 0 && theirs.RisingIn > 0 ? theirs.RisingIn - Math.Max(ageMilliseconds, 0) : 0;
                Interlocked.Exchange(ref partnerRisesUntil, left > 0 ? now + left * 1000L : 0);
                return State.Hear(says, theirs, IntimateBridge.Before(now, ageMilliseconds), theirsWinsTies, now);
            }

            State.Leave();
            menuLive = lingers = false;
            FileLog.Write("intimate mode: off (the partner ended it)");
            ended = partnerName;
        }

        // Said outside the lock: the menu just goes, so a toast says why.
        plugin.Toasts.Say(RoundOverTitle, ended.Length > 0 ? PartnerEndedWords(ended) : "The round was ended. It starts again once you pull out.", Windows.ToastKind.Info, TimeSpan.FromSeconds(6));
        return true;
    }

    private void OnZone(uint territory) => Forget();

    private void OnLogout(int type, int code)
    {
        Forget();
        lock (gate)
            menuLive = lingers = false;
    }

    /// <summary> A change of zone or a logout: whoever sets the speed forgets its characters and writes nothing. </summary>
    private void Forget()
    {
        try
        {
            lock (gate)
            {
                if (State.EndFor("a change of zone"))
                    FileLog.Write("intimate mode: off (a change of zone)");
                paced = false;
                partner = PaceTarget.None;
                hold.Reset();
                pacing = toldOff = false;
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
