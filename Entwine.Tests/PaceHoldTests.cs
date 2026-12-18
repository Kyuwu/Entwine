using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Tests;

/// <summary> The pace lets go of the two as soon as they stop (PaceHold, MoveWatch): their speeds ease back to the game's own while intimate mode still waits to end, and come back if they go on. </summary>
internal static class PaceHoldTests
{
    public static void Run(T t)
    {
        Out(t);
        BackIn(t);
        Walking(t);
        PartnerWalks(t);
        EmoteOver(t);
        LoopEnded(t);
        OnlyOneLoops(t);
        LineUpMoved(t);
        AfterClimaxWalkAway(t);
        BothScreens(t);
        Words(t);
        Moves(t);
    }

    private const float Dt = 1f / 60f;

    private sealed class Game : IPaceGame
    {
        public readonly Dictionary<nint, float> Speeds = new();

        public float Read(nint place) => Speeds[place];

        public void Write(nint place, float speed) => Speeds[place] = speed;

        public bool Still(nint place, ulong mark) => Speeds.ContainsKey(place);
    }

    /// <summary> One screen: intimate mode, the pace's hold and the speed model, with the two characters as the game has them. </summary>
    private sealed class Screen
    {
        public const nint OwnAt = 0x10, PartnerAt = 0x20;
        public const float OwnGame = 1f, PartnerGame = 0.9f;

        public readonly IntimateState State = new();
        public readonly PaceHold Hold = new();
        public readonly PaceModel Model = new();
        public readonly Game Game = new();
        private readonly object partner = new();
        private readonly PaceWant[] wants = new PaceWant[2];

        public bool In = true, Joined = true, OwnLoops = true, PartnerLoops = true, OwnMoving, PartnerMoving, OwnEnded;
        public long Micros = 1_000_000;
        public float Seconds;
        public readonly List<PaceHoldChange> Changes = new();
        public readonly List<string> Whys = new();

        /// <summary> The largest change of either speed from one frame to the next, as a share of the game's own. </summary>
        public float Steepest;

        public Screen()
        {
            Game.Speeds[OwnAt] = OwnGame;
            Game.Speeds[PartnerAt] = PartnerGame;
        }

        public float Own => Game.Speeds[OwnAt];

        public float Partner => Game.Speeds[PartnerAt];

        public bool Untouched => Same(Own, OwnGame) && Same(Partner, PartnerGame);

        public bool Paced(float pace, float within = 0.002f) => MathF.Abs(Own - OwnGame * pace) <= within && MathF.Abs(Partner - PartnerGame * pace) <= within;

        private static bool Same(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);

        private static PaceWho Who(in PaceTarget target)
            => target.ObjectIndex < 0 ? PaceWho.Nobody : new PaceWho(target.Character, target.ObjectIndex, target.GameObjectId, ((ulong)target.ObjectIndex << 32) | 7, target.Paced);

        public void Frame()
        {
            Seconds += Dt;
            Micros += 16_667;
            var (ownWas, partnerWas) = (Own, Partner);
            State.Step(new IntimateSeen(In, partner, true, OwnLoops || PartnerLoops, true), true, Micros, Dt);
            var own = new PaceTarget(OwnAt, 1, 101, OwnLoops, false, false, OwnMoving, OwnEnded);
            var with = new PaceTarget(PartnerAt, 5, 105, PartnerLoops, false, false, PartnerMoving);
            var change = Hold.Step(State.Active, Joined, own, with, Dt);
            if (change != PaceHoldChange.None)
            {
                Changes.Add(change);
                if (change == PaceHoldChange.LetGo)
                    Whys.Add(Hold.Why);
            }

            if (State.Active || State.Shown > 0f)
            {
                wants[0] = new PaceWant(Who(Hold.Apply(own)), State.Speed);
                wants[1] = new PaceWant(Who(Hold.Apply(with)), State.Speed);
                Model.Frame(wants, Dt, Game);
            }
            else if (Model.Tracking)
            {
                Model.GiveBack(Game);
            }

            Steepest = MathF.Max(Steepest, MathF.Max(MathF.Abs(Own - ownWas) / OwnGame, MathF.Abs(Partner - partnerWas) / PartnerGame));
        }

        public void Run(float seconds)
        {
            for (var k = 0; k < (int)MathF.Round(seconds / Dt); k++)
                Frame();
        }

        /// <summary> Goes on until something is so; how long it took in seconds, or NaN. </summary>
        public float Until(Func<bool> so, float most = 20f)
        {
            for (var k = 1; k <= (int)MathF.Round(most / Dt); k++)
            {
                Frame();
                if (so())
                    return k * Dt;
            }

            return float.NaN;
        }

        /// <summary> Intimate mode on, two presses of Slower, and the speeds settled at that pace. </summary>
        public static Screen Slowed()
        {
            var screen = new Screen();
            screen.Until(() => screen.State.Active, 3f);
            screen.State.Press(IntimateButton.Slower, screen.Micros);
            screen.State.Press(IntimateButton.Slower, screen.Micros);
            screen.Run(3f);
            screen.Steepest = 0f;
            return screen;
        }
    }

    /// <summary> At most this long from the moment that counts to both speeds being the game's own to the bit, in seconds: the ease and two frames. </summary>
    private const float Quick = PaceModel.EaseFor + 2f * Dt + 0.001f;

    /// <summary> The steepest a smooth ease of the pace from 0.55 to 1 over PaceModel.EaseFor takes a frame, with room. </summary>
    private const float NoSnap = 0.05f;

    private static string F(float value) => value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    private static void Out(T t)
    {
        var s = Screen.Slowed();
        t.Check($"pace hold, out: before, both play at the pace (x{F(s.Own)} and x{F(s.Partner)})", s.Paced(0.55f) && s.Hold.Held);

        s.In = s.Joined = false;
        var back = s.Until(() => s.Untouched, 2f);
        t.Check($"pace hold, out: the plug lets go and both speeds are the game's own to the bit {F(back)} s later, with no snap (steepest {s.Steepest:F3} a frame), while intimate mode still waits",
            back <= PaceHold.OutAfter + Quick && s.Steepest < NoSnap && s.State.Active && s.Whys is ["out"]);

        var ended = s.Until(() => !s.State.Active, 10f);
        var faded = s.Until(() => s.State.Shown == 0f, 3f);
        s.Frame();
        t.Check($"pace hold, out: intimate mode ends {F(ended)} s later as before, and {F(faded)} s after it nobody is kept and nothing is held",
            ended > 4f && faded < 1.5f && s.Untouched && !s.Model.Tracking && !s.Hold.Held && s.Hold.For == 0f);
    }

    private static void BackIn(T t)
    {
        var s = Screen.Slowed();
        s.In = s.Joined = false;
        s.Run(1.5f);
        var off = s.Untouched;
        s.In = s.Joined = true;
        var again = s.Until(() => s.Paced(0.55f, 0.0005f), 2f);
        t.Check($"pace hold, back in within the wait: off while out ({off}), the pace back on both {F(again)} s after going in again, eased (steepest {s.Steepest:F3} a frame)",
            off && again <= Quick && s.Steepest < NoSnap && s.State.Active && s.Changes is [PaceHoldChange.LetGo, PaceHoldChange.Again]);
    }

    private static void Walking(T t)
    {
        var s = Screen.Slowed();
        s.OwnMoving = true;
        s.OwnLoops = false;
        var back = s.Until(() => s.Untouched, 2f);
        var slowed = 0;
        for (var k = 0; k < 120; k++)
        {
            s.Frame();
            slowed += s.Untouched ? 0 : 1;
        }

        t.Check($"pace hold, walking: both speeds are the game's own {F(back)} s after the user starts walking, even with the plug still in, and stay so while walking ({slowed} frames not)",
            back <= Quick && slowed == 0 && s.Steepest < NoSnap && s.Whys is ["walking"] && s.State.Active);

        s.OwnMoving = false;
        s.OwnLoops = true;
        var again = s.Until(() => s.Paced(0.55f, 0.0005f), 2f);
        t.Check($"pace hold, walking: standing and looping again with the plug in, the pace is back {F(again)} s later", again <= Quick && s.Changes is [PaceHoldChange.LetGo, PaceHoldChange.Again]);
    }

    private static void PartnerWalks(T t)
    {
        var s = Screen.Slowed();
        s.PartnerMoving = true;
        var back = s.Until(() => s.Untouched, 2f);
        t.Check($"pace hold, the partner walks: both speeds are the game's own {F(back)} s later, the user's too", back <= Quick && s.Whys is ["walking"]);

        var target = new PaceTarget(Screen.OwnAt, 1, 101, true, false, false, Moving: true);
        t.Check("pace hold, walking: a character that walks is never paced, whoever asks (a speed of its setup too)", !target.Paced && (target with { Moving = false }).Paced);
    }

    private static void EmoteOver(T t)
    {
        var s = Screen.Slowed();
        s.OwnLoops = false;
        var back = s.Until(() => s.Untouched, 2f);
        t.Check($"pace hold, the emote is over: both speeds are the game's own {F(back)} s later, the partner's still looping one too", back <= Quick && s.Whys is ["the emote is over"] && s.State.Active);

        s.OwnLoops = true;
        var again = s.Until(() => s.Paced(0.55f, 0.0005f), 2f);
        t.Check($"pace hold, the emote is over: a loop again with the plug in, and the pace is back {F(again)} s later", again <= Quick && s.Changes is [PaceHoldChange.LetGo, PaceHoldChange.Again]);
    }

    /// <summary> The mode says the loop is over while the held loop still says it plays (see Deform.LoopHold): the pace lets go at once, not once the hold is over. </summary>
    private static void LoopEnded(T t)
    {
        var s = Screen.Slowed();
        s.OwnEnded = true;
        var back = s.Until(() => s.Untouched, 2f);
        t.Check($"pace hold, the loop is over as the mode says, the held loop still on: both speeds are the game's own {F(back)} s later, with no snap (steepest {s.Steepest:F3} a frame)",
            back <= Quick && s.Steepest < NoSnap && s.Whys is ["the emote is over"] && s.State.Active);

        s.OwnEnded = false;
        var again = s.Until(() => s.Paced(0.55f, 0.0005f), 2f);
        t.Check($"pace hold, the loop is over as the mode says: a loop again, and the pace is back {F(again)} s later", again <= Quick && s.Changes is [PaceHoldChange.LetGo, PaceHoldChange.Again]);

        var ended = new PaceTarget(1, 1, 1, true, false, false, Ended: true);
        t.Check("pace hold: a loop that is over as the mode says is never paced", !ended.Paced && !ended.LoopsNow && (ended with { Ended = false }).Paced);
    }

    private static void OnlyOneLoops(T t)
    {
        var s = new Screen { PartnerLoops = false };
        s.Until(() => s.State.Active, 3f);
        s.State.Press(IntimateButton.Slower, s.Micros);
        s.Run(3f);
        t.Check($"pace hold, only the user loops: the pace holds on (x{F(s.Own)}), the partner as the game has it", s.Hold.Held && MathF.Abs(s.Own - 0.75f) < 0.002f && s.Partner == Screen.PartnerGame && s.Changes.Count == 0);
    }

    private static void LineUpMoved(T t)
    {
        var s = Screen.Slowed();
        s.Hold.Moved();
        var back = s.Until(() => s.Untouched, 2f);
        t.Check($"pace hold, Line up let go as one of the two moved away: both speeds are the game's own {F(back)} s later", back <= Quick && s.Whys is ["moved away"]);

        var again = s.Until(() => s.Paced(0.55f, 0.0005f), 3f);
        t.Check($"pace hold, Line up let go: still in and looping, the pace is back after the moment it waits ({F(again)} s)", again > PaceHold.MovedFor - Quick && again <= PaceHold.MovedFor + Quick);

        var off = new PaceHold();
        off.Moved();
        var stays = off.Step(true, true, new PaceTarget(1, 1, 1, true, false, false), new PaceTarget(2, 2, 2, true, false, false), Dt);
        t.Check("pace hold, Line up let go with intimate mode off: nothing is kept for later", stays == PaceHoldChange.None && off.Held);
    }

    private static void AfterClimaxWalkAway(T t)
    {
        var s = Screen.Slowed();
        s.State.Press(IntimateButton.Climax, s.Micros);
        s.Until(() => s.State.Now.Phase == IntimatePhase.After, 20f);
        s.Run(Climax.AfterEase + 0.5f);
        t.Check($"pace hold, after a climax: still in, both play slowly (x{F(s.Own)} and x{F(s.Partner)})", s.Paced(Climax.AfterSpeed, 0.01f) && s.Hold.Held);

        s.Steepest = 0f;
        s.OwnMoving = true;
        s.In = false;
        var back = s.Until(() => s.Untouched, 2f);
        t.Check($"pace hold, after a climax, walking away: both speeds are the game's own {F(back)} s later (steepest {s.Steepest:F3} a frame), while intimate mode still waits",
            back <= Quick && s.Steepest < 0.08f && s.State.Active && s.State.Now.Phase == IntimatePhase.After);

        s.Joined = false;
        s.OwnMoving = false;
        var ended = s.Until(() => !s.State.Active, 20f);
        var writes = 0;
        s.Run(1f);
        var model = s.Model.Writes;
        s.Run(1f);
        writes = s.Model.Writes - model;
        t.Check($"pace hold, after a climax, walked away: intimate mode ends {F(ended)} s later, and after it nothing is kept or written ({writes} writes)",
            !float.IsNaN(ended) && s.Untouched && !s.Model.Tracking && writes == 0 && !s.Hold.Held);
    }

    /// <summary> Each screen decides from what it sees of the two: the one who walks off is seen walking on both. </summary>
    private static void BothScreens(T t)
    {
        var (mine, theirs) = (Screen.Slowed(), Screen.Slowed());
        mine.OwnMoving = theirs.PartnerMoving = true;
        mine.In = theirs.In = false;
        var backMine = mine.Until(() => mine.Untouched, 2f);
        var backTheirs = theirs.Until(() => theirs.Untouched, 2f);
        t.Check($"pace hold, pairs: the user walks off, and both screens give both speeds back ({F(backMine)} s here, {F(backTheirs)} s on the partner's)",
            backMine <= Quick && backTheirs <= Quick && mine.State.Active && theirs.State.Active);
    }

    private static void Words(T t)
    {
        var hold = new PaceHold();
        var own = new PaceTarget(1, 1, 1, true, false, false);
        var first = hold.Step(true, true, own, PaceTarget.None, Dt);
        t.Check("pace hold: intimate mode beginning holds the pace with nothing to tell", first == PaceHoldChange.None && hold.Held && hold.Apply(own).Paced);

        var whys = new List<string>();
        foreach (var (joined, ownAs) in new (bool, PaceTarget)[] { (false, own), (true, own with { Moving = true }), (true, own with { Loops = false }) })
        {
            hold.Reset();
            hold.Step(true, true, own, PaceTarget.None, Dt);
            for (var k = 0; k < 20; k++)
            {
                if (hold.Step(true, joined, ownAs, PaceTarget.None, Dt) == PaceHoldChange.LetGo)
                    whys.Add(hold.Why);
            }

            if (!hold.Apply(own).Paced == hold.Held)
                whys.Add("odd");
        }

        t.Check($"pace hold: each reason is told once, in words for the log ({string.Join(", ", whys)})", whys is ["out", "walking", "the emote is over"]);

        var walker = new PaceHold();
        var firstOff = walker.Step(true, true, own with { Moving = true }, PaceTarget.None, Dt);
        var why = walker.Why;
        var then = walker.Step(true, true, own, PaceTarget.None, Dt);
        t.Check($"pace hold: off from intimate mode's first frame, it lets go then and says why (\"{why}\"), so the pace coming back has its let-go before it",
            firstOff == PaceHoldChange.LetGo && why == "walking" && then == PaceHoldChange.Again && walker.Held);
        hold.Step(false, false, own, PaceTarget.None, Dt);
        t.Check("pace hold: intimate mode over, nothing is held", !hold.Held && !hold.Apply(own).Paced);
    }

    /// <summary> Who walks, from where the game has a character each frame. </summary>
    private static void Moves(T t)
    {
        float Walk(int fps, float speed, int every = 1, float most = 2f)
        {
            var watch = new MoveWatch();
            var dt = 1f / fps;
            var at = Vector3.Zero;
            var shown = at;
            for (var k = 1; k <= most * fps; k++)
            {
                at += new Vector3(speed * dt, 0f, 0f);
                if (k % every == 0)
                    shown = at;
                if (watch.Step(shown, dt))
                    return k * dt;
            }

            return float.NaN;
        }

        var (walk60, run144, walk30, jerky) = (Walk(60, 2.4f), Walk(144, 6f), Walk(30, 2.4f), Walk(144, 2.4f, every: 4));
        t.Check($"moves: walking is seen {F(walk60)} s after the first step at 60 fps, running {F(run144)} s at 144 fps, walking {F(walk30)} s at 30 fps, and {F(jerky)} s with a place that changes every fourth frame",
            walk60 <= 0.2f && run144 <= 0.2f && walk30 <= 0.25f && jerky <= 0.25f);

        var still = new MoveWatch();
        var moved = false;
        for (var k = 0; k < 600; k++)
        {
            var sway = new Vector3(0.03f * MathF.Sin(2f * MathF.PI * 0.8f * k * Dt), 0f, 0.02f * MathF.Cos(2f * MathF.PI * 1.3f * k * Dt));
            var snap = k >= 200 ? new Vector3(0.3f, 0.5f, 0f) : Vector3.Zero;
            var jump = k >= 400 ? new Vector3(25f, 0f, 0f) : Vector3.Zero;
            moved |= still.Step(sway + snap + jump, Dt);
        }

        t.Check("moves: swaying on the spot, a step of 30 cm as when sitting down, and a jump of 25 m are not walking", !moved);

        var stops = new MoveWatch();
        var x = 0f;
        for (var k = 0; k < 60; k++)
        {
            x += 2.4f * Dt;
            stops.Step(new Vector3(x, 0f, 0f), Dt);
        }

        var walking = stops.Moving;
        var stood = float.NaN;
        for (var k = 1; k <= 120; k++)
        {
            if (!stops.Step(new Vector3(x, 0f, 0f), Dt))
            {
                stood = k * Dt;
                break;
            }
        }

        t.Check($"moves: having walked, it stands again {F(stood)} s after the last step", walking && stood <= MoveWatch.StopAfter + MoveWatch.Window + Dt);

        var gone = new MoveWatch();
        for (var k = 0; k < 30; k++)
            gone.Step(new Vector3(k * 0.04f, 0f, 0f), Dt);
        var was = gone.Moving;
        gone.Step(new Vector3(float.NaN), Dt);
        t.Check("moves: a character not drawn is not walking", was && !gone.Moving);
    }
}
