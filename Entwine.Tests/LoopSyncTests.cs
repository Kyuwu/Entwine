using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Tests;

/// <summary>
/// Sync without the game: the maths of two loops (LoopMath), the presses on either screen (SyncPress), what keeps two
/// bodies together after (SyncLock), a partner's whole Sync (AnimSync) and a companion that stands in the user
/// (StandInSync), all on a made-up game whose animation controls step exactly as the game's own do
/// (hkaDefaultAnimationControl's update, read from ffxiv_dx11.exe: crop at the start taken off, time times speed added,
/// wrapped at the loop's length, crop put back; an intro's crop set once it has played). In every case the user's own
/// body is never written. Then two screens through their real live boxes (PairLiveTests.Sync.cs).
/// "sync" on the command line runs these alone.
/// </summary>
internal static partial class LoopSyncTests
{
    public static void Run(T t)
    {
        Maths(t);
        Presses(t);
        Follow(t);
        Heard(t);
        Keep(t);
        Safety(t);
        StandIn(t);
        PairLiveTests.SyncChecks(t);
    }

    // ---- the made-up game ----

    /// <summary> One animation control, stepped as the game steps its own. </summary>
    internal sealed class Control
    {
        public nint Id;
        public float Time, CropStart, Duration = 4f, Speed = 1f, Weight = 1f;

        // The crop at the end, and how many times it plays (0: loops by itself), as the game's own fields.
        public float CropEnd = 0f;
        public int MaxCycles = 0;
        public uint Overflow;
        public bool InIntro;
        public ushort IntroFrames;

        public float End => Duration - CropEnd;

        /// <summary> The game's update of one control for one frame, as its code does it. </summary>
        public void Update(float dt)
        {
            var period = MathF.Max(0f, Duration - CropEnd - CropStart);
            var t = Time - CropStart;
            if (t < 0f)
                t = 0f;
            if (period > 0f)
            {
                t += dt * Speed;
                if (t > period)
                {
                    var n = (int)(t / period);
                    Overflow += (uint)n;
                    t = MathF.Max(t - n * period, 0f);
                }
                else if (t < 0f)
                {
                    var n = (int)(-t / period);
                    t = MathF.Min(t + (n + 1) * period, period);
                }

                if (MaxCycles > 0 && Overflow >= MaxCycles)
                {
                    t = period;
                    Speed = 0f;
                }
            }

            Time = CropStart + t;

            // The intro's check: once its frames have played, the loop begins after them.
            if (InIntro && (int)(Time * 30f) >= IntroFrames)
            {
                CropStart = IntroFrames / 30f;
                if (CropStart > Time)
                    Time = CropStart;
                InIntro = false;
            }
        }
    }

    internal sealed class Body
    {
        public nint Address;
        public ushort Timeline = 3136;
        public bool Drawn = true;
        public readonly List<Control> Controls = new();
        public int Writes;

        public Control Main => Controls[0];
    }

    private static nint nextId = 0x10000;

    internal static Control NewControl(float time, float duration = 4f, float speed = 1f) => new() { Id = nextId += 0x100, Time = time, Duration = duration, Speed = speed };

    /// <summary> The game as Sync reaches it: the bodies of one screen, read and set as Interop.LoopClocks does. </summary>
    internal sealed class Game : ILoopGame
    {
        public readonly Dictionary<nint, Body> Bodies = new();
        public bool Working = true;

        public bool Works => Working;

        public string? Failure => Working ? null : "made up to be off";

        public Body Add(nint address, float time, float duration = 4f, float speed = 1f)
        {
            var body = new Body { Address = address };
            body.Controls.Add(NewControl(time, duration, speed));
            Bodies[address] = body;
            return body;
        }

        public void Step(float dt)
        {
            foreach (var body in Bodies.Values)
            {
                foreach (var control in body.Controls)
                    control.Update(dt);
            }
        }

        public bool TryRead(nint character, out LoopClock clock, out LoopWhy why)
        {
            clock = LoopClock.None;
            why = new LoopWhy(LoopNot.NotDrawn);
            if (!Bodies.TryGetValue(character, out var body) || !body.Drawn || body.Controls.Count == 0)
                return false;

            var main = body.Controls.Where(c => c.Weight >= 0.5f).OrderByDescending(c => c.Weight).FirstOrDefault();
            if (main == null)
            {
                why = new LoopWhy(LoopNot.NoneLoops, LoopNot.LowWeight, body.Controls.Count);
                return false;
            }

            clock = new LoopClock(main.Id, body.Timeline, main.Time, main.CropStart, main.End, main.Speed);
            why = default;
            return true;
        }

        public bool TrySet(nint character, in LoopClock read, float time, out int layers)
        {
            layers = 0;
            if (!Bodies.TryGetValue(character, out var body) || !body.Drawn)
                return false;

            var wanted = read.Control;
            var main = body.Controls.FirstOrDefault(c => c.Id == wanted);
            if (main == null || MathF.Abs(main.Time - read.Time) > 1e-4f)
                return false;

            var shift = time - main.Time;
            var mainTime = main.Time;
            main.Time = time;
            foreach (var other in body.Controls)
            {
                if (other == main || MathF.Abs(other.End - main.End) > 1f / 60f || MathF.Abs(other.CropStart - main.CropStart) > 1f / 60f || MathF.Abs(other.Time - mainTime) > LoopMath.SameLength)
                    continue;

                var clock = new LoopClock(other.Id, 0, other.Time, other.CropStart, other.End, other.Speed);
                other.Time = LoopMath.TimeFor(clock, other.Time + shift);
                layers++;
            }

            body.Writes++;
            return true;
        }
    }

    internal static PaceTarget Target(Body body, int index, bool companion = false)
        => new(body.Drawn ? body.Address : 0, index, (ulong)(0x1000 + index), true, false, companion);

    internal static LoopClock ClockOf(Control c) => new(c.Id, 0, c.Time, c.CropStart, c.End, c.Speed);

    /// <summary> How far apart two bodies are in their loops, in seconds, the short way round. </summary>
    internal static float Apart(Body a, Body b) => MathF.Abs(LoopMath.Ahead(ClockOf(a.Main), ClockOf(b.Main)));

    // ---- the maths ----

    private static void Maths(T t)
    {
        t.Near("sync: a time 0.5 s before a 4 s loop's start wraps to 3.5 s", LoopMath.Wrap(-0.5f, 4f), 3.5f, 1e-5f);
        t.Near("sync: 8 s into a 4 s loop is its start", LoopMath.Wrap(8f, 4f), 0f, 1e-5f);
        t.Check("sync: a time that is no number wraps to 0", LoopMath.Wrap(float.NaN, 4f) == 0f && LoopMath.Wrap(1f, 0f) == 0f);

        var cropped = new LoopClock(1, 0, 1.5f, 0.5f, 4.5f, 1f);
        t.Near("sync: with an intro of 0.5 s played, 1.5 s into the animation is 1 s into the loop", LoopMath.Phase(cropped), 1f, 1e-5f);
        t.Near("sync: and 5 s into the animation is 0.5 s into the 4 s loop: 1.0 s", LoopMath.TimeFor(cropped, 5f), 1f, 1e-5f);

        var a = new LoopClock(1, 0, 3.9f, 0f, 4f, 1f);
        var b = new LoopClock(2, 0, 0.1f, 0f, 4f, 1f);
        t.Near("sync: 3.9 s against 0.1 s of a 4 s loop is 0.2 s behind, the short way round", LoopMath.Ahead(a, b), -0.2f, 1e-4f);
        t.Check("sync: loops of 4.00 and 4.02 s are made for each other, of 4.0 and 3.5 s not", LoopMath.Matched(a, b with { End = 4.02f }) && !LoopMath.Matched(a, b with { End = 3.5f }));

        var past = new LoopClock(1, 0, 2.7f, 0.5f, 4.5f, 1f);
        t.Near("sync: one that follows lands on the leader's very frame", LoopMath.Follow(past, b with { End = 4.5f }), 2.7f, 1e-5f);
        var inIntro = new LoopClock(2, 0, 0.2f, 0f, 4.5f, 1f);
        var (ta, tb) = LoopMath.Restart(past, inIntro, 0f);
        t.Check($"sync: a shared restart (kept, unused) starts both on the same frame past the intro of one: {ta:F2} and {tb:F2} s", MathF.Abs(ta - 0.5f) < 1e-5f && MathF.Abs(tb - 0.5f) < 1e-5f);
    }

    // ---- the presses ----

    private static void Presses(T t)
    {
        t.Check("sync: press numbers count round past 255 to 1, never 0", ToolsWire.Next(255) == 1 && ToolsWire.Next(0) == 1 && ToolsWire.Next(7) == 8);
        t.Check("sync: 1 comes after 255, 255 not after 1, anything after none, none after nothing",
            ToolsWire.Newer(1, 255) && !ToolsWire.Newer(255, 1) && ToolsWire.Newer(5, 0) && !ToolsWire.Newer(0, 5) && !ToolsWire.Newer(4, 4));

        var here = new SyncPress();
        t.Check("sync: nothing pressed: nothing to tell", here.Share(1_000_000) == (0, 0));
        here.Press(1_000_000);
        t.Check("sync: a press here: number 1, and 0.25 s later it is told as 250 ms ago", here.Number == 1 && here.Share(1_250_000) == (1, 250));
        t.Check("sync: told an hour later: 65535 ms ago at the most", here.Share(3_601_000_000) == (1, 65535));

        var there = new SyncPress();
        t.Check("sync: heard: a new press 400 ms old is followed", there.Hear(1, 400, false) == SyncHeard.Follow && there.Heard == 1);
        t.Check("sync: the same press heard again: nothing", there.Hear(1, 450, false) == SyncHeard.Nothing);
        t.Check("sync: a new press 5.2 s old: too old", there.Hear(2, 5200, false) == SyncHeard.TooOld && there.Heard == 2);
        t.Check("sync: an older number: nothing", there.Hear(1, 100, false) == SyncHeard.Nothing);
        t.Check("sync: exactly 3 s old is still followed, 3.001 s not", there.Hear(3, 3000, false) == SyncHeard.Follow && there.Hear(4, 3001, false) == SyncHeard.TooOld);

        var start = new SyncPress();
        t.Check("sync: the first word from a screen, its press 5 minutes old: only where counting starts, nothing moves, nothing said",
            start.Hear(9, 65535, true) == SyncHeard.Started && start.Heard == 9 && start.Hear(10, 200, false) == SyncHeard.Follow);
        t.Check("sync: the first word from a screen, its press 1 s old: followed", new SyncPress().Hear(4, 1000, true) == SyncHeard.Follow);

        var again = new SyncPress();
        again.Hear(200, 100, false);
        again.Hear(0, 0, true);
        t.Check("sync: their plugin started anew (the first word, no press yet): its next press 1 is new", again.Heard == 0 && again.Hear(1, 100, false) == SyncHeard.Follow);
        var round = new SyncPress();
        round.Hear(255, 100, false);
        t.Check("sync: after 255 their next press is 1, and new", round.Hear(1, 100, false) == SyncHeard.Follow);
    }

    // ---- the partner follows ----

    private enum Kind
    {
        Companion,
        PlayerWithoutEntwine,
        OlderEntwine,
        Pair,
        PairPressedThere,
    }

    private static void Follow(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            foreach (var intro in new[] { false, true })
            {
                foreach (var kind in Enum.GetValues<Kind>())
                {
                    var game = new Game();
                    var own = game.Add(0x100, 2.31f, 4.5f, 0.75f);
                    var them = game.Add(0x200, 0.2f, 4.5f, 0.75f);
                    if (intro)
                    {
                        // Both have an intro of a second: the user's has played, theirs is still in it.
                        own.Main.CropStart = 1f;
                        them.Main.InIntro = true;
                        them.Main.IntroFrames = 30;
                        them.Main.Time = 0.1f;
                    }

                    // A face that came with their loop, as long and at the same time: it goes with it.
                    var face = NewControl(them.Main.Time, 4.5f, 0.75f);
                    face.InIntro = them.Main.InIntro;
                    face.IntroFrames = them.Main.IntroFrames;
                    them.Controls.Add(face);

                    var lines = new List<string>();
                    var sync = new AnimSync(lines.Add);
                    var dt = 1f / fps;
                    long micros = 1_000_000;
                    var companion = kind == Kind.Companion;
                    void Frame()
                    {
                        micros += (long)Math.Round(dt * 1_000_000.0);
                        game.Step(dt);
                        sync.Frame(game, Target(own, 0), Target(them, 1, companion), "Mira Sol", true, true, micros, dt);
                    }

                    Frame();

                    // A player without Entwine and an older Entwine never say a press; a pair's comes as a press here or one heard.
                    var took = kind switch
                    {
                        Kind.OlderEntwine => sync.Hear(0, 0, true, "Mira Sol") == SyncHeard.Nothing && sync.Press(micros),
                        Kind.PairPressedThere => sync.Hear(1, 300, false, "Mira Sol") == SyncHeard.Follow,
                        _ => sync.Press(micros),
                    };
                    Frame();
                    var next = Apart(own, them);
                    var done = sync.TakeDone(out var pressedHere);
                    var worst = 0f;
                    for (var i = 0; i < fps * 60; i++)
                    {
                        Frame();
                        worst = MathF.Max(worst, Apart(own, them));
                    }

                    var where = $"{fps:F0} fps{(intro ? ", theirs in its intro" : string.Empty)}, {kind}";
                    t.Check($"sync, {where}: at the next frame they are where the user is ({next * 1000f:F3} ms apart), over a minute at x0.75 at most {worst * 1000f:F3} ms, the user's own body written {own.Writes} times",
                        took && next < 1e-3f && worst < 1e-3f && own.Writes == 0 && them.Writes == 1 && done && pressedHere == (kind != Kind.PairPressedThere));
                    if (fps == 60f && !intro)
                    {
                        var line = lines.FirstOrDefault(l => l.StartsWith("animation sync: Mira Sol follows your loop", StringComparison.Ordinal)) ?? "(none)";
                        t.Check($"sync, {where}: their face went with their loop, and one line says it: \"{line}\"",
                            MathF.Abs(face.Time - them.Main.Time) < 1e-4f && line.Contains("yours left as it was; 1 more animation moved with it", StringComparison.Ordinal)
                            && line.Contains(kind == Kind.PairPressedThere ? $"pressed on their screen {0.3f:F1} s ago" : "pressed here", StringComparison.Ordinal));
                    }
                }
            }
        }
    }

    // ---- a press heard ----

    private static void Heard(T t)
    {
        var game = new Game();
        var own = game.Add(0x100, 1.0f);
        var them = game.Add(0x200, 3.0f);
        var lines = new List<string>();
        var sync = new AnimSync(lines.Add);
        long micros = 1_000_000;
        void Run(float seconds)
        {
            for (var i = 0; i < seconds * 60f; i++)
            {
                micros += 16_667;
                game.Step(1f / 60f);
                sync.Frame(game, Target(own, 0), Target(them, 1), "Mira Sol", true, true, micros, 1f / 60f);
            }
        }

        // The mode starts with a partner whose record holds a press from five minutes ago: nothing moves.
        Run(0.2f);
        var heard = sync.Hear(12, 65535, true, "Mira Sol");
        Run(1f);
        t.Check("sync: a partner whose record holds a press from 5 minutes ago: nothing moves when their first word comes, and the log says nothing",
            heard == SyncHeard.Started && them.Writes + own.Writes == 0 && lines.Count == 0 && Apart(own, them) > 0.5f);

        var old = sync.Hear(13, 5200, false, "Mira Sol");
        Run(0.5f);
        sync.Hear(13, 5300, false, "Mira Sol");
        Run(0.5f);
        t.Check("sync: a press heard 5.2 s after it: nothing moves, the log says so once",
            old == SyncHeard.TooOld && them.Writes + own.Writes == 0 && lines.Count(l => l == $"animation sync: a press on Mira Sol's screen {5.2f:F1} s ago, too old, nothing done") == 1 && lines.Count == 1);

        var fresh = sync.Hear(14, 2500, false, "Mira Sol");
        Run(0.1f);
        t.Check($"sync: a press heard 2.5 s after it: their body follows the user's loop here ({Apart(own, them) * 1000f:F3} ms), the user's own never written, and the menu is told it came from their screen",
            fresh == SyncHeard.Follow && Apart(own, them) < 1e-3f && own.Writes == 0 && them.Writes == 1 && sync.TakeDone(out var here) && !here);
        t.Check("sync: the button reads Synced for 2 s after", sync.Lit(micros) && !sync.Lit(micros + AnimSync.LitFor));
    }

    // ---- kept together, and let go ----

    private static void Keep(T t)
    {
        var game = new Game();
        var own = game.Add(0x100, 1.0f, 4f, 1f);
        var them = game.Add(0x200, 2.5f, 4f, 1f);
        var lines = new List<string>();
        var sync = new AnimSync(lines.Add);
        long micros = 1_000_000;
        const float dt = 1f / 60f;
        void Run(float seconds)
        {
            for (var i = 0; i < seconds * 60f; i++)
            {
                micros += 16_667;
                game.Step(dt);
                sync.Frame(game, Target(own, 0), Target(them, 1, true), "Mira Sol", true, true, micros, dt);
            }
        }

        Run(0.1f);
        sync.Press(micros);
        Run(1f);

        // Their body is made anew: for a third of a second there is none, then a new one plays the loop from its start.
        them.Drawn = false;
        Run(0.35f);
        them.Drawn = true;
        them.Controls[0] = NewControl(0f, 4f, 1f);
        Run(0.1f);
        var back = Apart(own, them);
        t.Check($"sync: their body drawn anew after a sync: put back where the user is ({back * 1000f:F3} ms apart), the user's own still never written, one line",
            back < 1e-3f && own.Writes == 0 && them.Writes == 2 && lines.Count(l => l.Contains("Mira Sol's loop plays anew", StringComparison.Ordinal)) == 1);

        // The user's own loop plays anew: theirs is put back with it, the user's is not touched.
        own.Controls[0] = NewControl(0f, 4f, 1f);
        Run(0.1f);
        var withMine = Apart(own, them);
        t.Check($"sync: the user's own loop plays anew: theirs follows it ({withMine * 1000f:F3} ms apart), the user's own still never written",
            withMine < 1e-3f && own.Writes == 0 && them.Writes == 3 && lines.Count(l => l.StartsWith("animation sync: your loop plays anew; Mira Sol's put back in step with it", StringComparison.Ordinal)) == 1);

        // One plays a little faster: said once, nothing jumps for it.
        them.Main.Speed = 1.1f;
        var writes = them.Writes;
        Run(3f);
        t.Check("sync: one playing 10 % faster: said once that they are apart again, and nothing jumps", lines.Count(l => l.Contains("apart again", StringComparison.Ordinal)) == 1 && them.Writes == writes);
        them.Main.Speed = 1f;

        // Another emote on the user's side: let go, and nothing is written from then on.
        own.Timeline = 3137;
        own.Controls[0] = NewControl(0f, 6.53f, 1f);
        Run(0.1f);
        writes = them.Writes + own.Writes;
        Run(5f);
        t.Check("sync: another emote: no longer kept together, said why, and nothing written after",
            !sync.Lock.On && lines.Any(l => l.Contains($"no longer kept together, your loop changed ({4f:F2} s to {6.53f:F2} s)", StringComparison.Ordinal)) && them.Writes + own.Writes == writes);

        // Gone for longer than a redraw takes: let go too.
        Run(0.1f);
        sync.Press(micros);
        Run(0.2f);
        var heldAgain = sync.Lock.On;
        them.Drawn = false;
        Run(3.5f);
        t.Check("sync: a body gone for 3.5 s: let go", heldAgain && !sync.Lock.On && lines.Any(l => l.EndsWith("their loop is gone", StringComparison.Ordinal)));

        // Not the same length: put together all the same, and the log says they come apart.
        them.Drawn = true;
        them.Controls[0] = NewControl(0.7f, 3.5f, 1f);
        Run(0.1f);
        sync.Press(micros);
        Run(0.1f);
        t.Check("sync: loops of 6.53 and 3.50 s: put together all the same, and the line says they come apart again", lines.Any(l => l.Contains("not the same length", StringComparison.Ordinal)) && own.Writes == 0);

        // Let go for a reason from outside (a zone change): one line, and nothing written after.
        writes = them.Writes;
        sync.Reset("zone change", "Mira Sol");
        sync.Reset("zone change", "Mira Sol");
        Run(1f);
        t.Check("sync: a zone change lets go at once: one line, nothing written after", !sync.Lock.On && lines.Count(l => l == "animation sync: no longer kept together with Mira Sol (zone change)") == 1 && them.Writes == writes);
    }

    // ---- what is never done ----

    private static void Safety(T t)
    {
        var good = new LoopClock(1, 0, 1f, 0f, 4f, 1f);
        t.Check("sync: a clock that cannot be believed is no clock: no number, a loop of 0.1 s or 700 s, a time outside its loop, a speed of 5",
            good.Valid && !(good with { Time = float.NaN }).Valid && !(good with { End = 0.1f }).Valid && !(good with { End = 700f }).Valid
            && !(good with { Time = 4.2f }).Valid && !(good with { Rate = 5f }).Valid && !(good with { End = float.PositiveInfinity }).Valid && !(good with { Control = 0 }).Valid);

        // The game part switched itself off: one line, a dim button, and nothing written whatever is pressed.
        var game = new Game { Working = false };
        var own = game.Add(0x100, 1f);
        var them = game.Add(0x200, 2f);
        var lines = new List<string>();
        var sync = new AnimSync(lines.Add);
        long micros = 1_000_000;
        for (var i = 0; i < 120; i++)
        {
            micros += 16_667;
            sync.Frame(game, Target(own, 0), Target(them, 1), "Mira Sol", true, true, micros, 1f / 60f);
            sync.Press(micros);
        }

        t.Check("sync: the game part off: said once, the button dim, nothing written",
            lines.Count == 1 && lines[0].StartsWith("animation sync: off", StringComparison.Ordinal) && !sync.May && sync.WhyNot == "The game's animations cannot be read." && own.Writes + them.Writes == 0);
        sync.Frame(null, Target(own, 0), Target(them, 1), "Mira Sol", true, true, micros, 1f / 60f);
        t.Check("sync: no game part at all (offline): dim, nothing written", !sync.May && !sync.Press(micros) && own.Writes + them.Writes == 0);

        // A body that plays no loop: the button is dim and says why, and a press does nothing.
        game.Working = true;
        var still = new PaceTarget(them.Address, 1, 0x1001, false, false, false);
        micros += 16_667;
        sync.Frame(game, Target(own, 0), still, "Mira Sol", true, true, micros, 1f / 60f);
        t.Check($"sync: they play no loop: the button is dim (\"{sync.WhyNot}\") and a press does nothing", !sync.May && sync.WhyNot == "They need a looping emote or pose." && !sync.Press(micros));
        var oneOff = new PaceTarget(own.Address, 0, 0x1000, true, true, false);
        sync.Frame(game, oneOff, Target(them, 1), "Mira Sol", true, true, micros, 1f / 60f);
        t.Check($"sync: the user plays an emote that is over by itself: dim (\"{sync.WhyNot}\")", !sync.May && sync.WhyNot == "You need a looping emote or pose.");

        // From the press of Climax until the climax is over: dim, and a press heard meanwhile does nothing either.
        sync.Frame(game, Target(own, 0), Target(them, 1), "Mira Sol", false, true, micros, 1f / 60f);
        var pressed = sync.Press(micros);
        sync.Hear(1, 100, false, "Mira Sol");
        sync.Frame(game, Target(own, 0), Target(them, 1), "Mira Sol", false, true, micros, 1f / 60f);
        t.Check($"sync: during the climax: dim (\"{sync.WhyNot}\"), a press does nothing, and one heard meanwhile is not done", !sync.May && sync.WhyNot == "Not during the climax." && !pressed && own.Writes + them.Writes == 0);

        // Handed the user's own body as the partner: never written.
        sync.Frame(game, Target(own, 0), Target(own, 1), "Mira Sol", true, true, micros, 1f / 60f);
        t.Check("sync: the user's own body as the partner: dim, and never written", !sync.May && !sync.Press(micros) && own.Writes == 0);

        // Kept together, then handed the user's own body as the partner while the user's loop plays anew, three times:
        // nothing is written to it, and the log says so once (no assert that could close the game).
        var game2 = new Game();
        var mine = game2.Add(0x400, 1f);
        var hers = game2.Add(0x500, 2.5f);
        var said = new List<string>();
        var kept = new AnimSync(said.Add);
        micros += 16_667;
        kept.Frame(game2, Target(mine, 0), Target(hers, 1), "Mira Sol", true, true, micros, 1f / 60f);
        var took = kept.Press(micros);
        micros += 16_667;
        kept.Frame(game2, Target(mine, 0), Target(hers, 1), "Mira Sol", true, true, micros, 1f / 60f);
        var held = kept.Lock.On && hers.Writes == 1;
        for (var i = 0; i < 3; i++)
        {
            mine.Controls[0] = NewControl(0.3f + i * 0.1f);
            micros += 16_667;
            kept.Frame(game2, Target(mine, 0), Target(mine, 1), "Mira Sol", true, true, micros, 1f / 60f);
        }

        var refused = said.Count(l => l.Contains("drawn as your own body", StringComparison.Ordinal));
        t.Check($"sync: kept together, then handed the user's own body as the partner as its loop plays anew three times: nothing written to it, one line in the log ({refused})",
            took && held && mine.Writes == 0 && hers.Writes == 1 && refused == 1);
    }

    // ---- a companion that stands in the user ----

    private static void StandIn(T t)
    {
        var game = new Game();
        var own = game.Add(0x100, 1.37f, 4f, 1f);
        var lina = game.Add(0x300, 0f, 4f, 1f);
        var lines = new List<string>();
        var stand = new StandInSync(lines.Add);
        const float dt = 1f / 60f;
        var followed = 0;
        void Run(float seconds)
        {
            for (var i = 0; i < seconds * 60f; i++)
            {
                game.Step(dt);
                followed += stand.Step(game, Target(own, 0), Target(lina, 2, true), "Lina") ? 1 : 0;
            }
        }

        Run(0.05f);
        var first = Apart(own, lina);
        Run(10f);
        t.Check($"sync, standing in: the companion's loop starts and follows the user's by itself ({first * 1000f:F3} ms apart), stays so for 10 s, the user's own clock never written, one line",
            first < 1e-3f && Apart(own, lina) < 1e-3f && followed == 1 && own.Writes == 0 && lina.Writes == 1
            && lines.Count == 1 && lines[0].StartsWith("animation sync: Lina stands in for you and starts its loop; it follows yours", StringComparison.Ordinal));

        // It plays its loop anew, then another one: each start is followed, one line each.
        lina.Controls[0] = NewControl(0f, 4f, 1f);
        Run(0.5f);
        var anew = Apart(own, lina);
        lina.Timeline = 3140;
        lina.Controls[0] = NewControl(0.2f, 4f, 1f);
        Run(0.5f);
        t.Check($"sync, standing in: its loop played anew and another started: each followed ({anew * 1000f:F3} and {Apart(own, lina) * 1000f:F3} ms apart), one line per start, the user's own never written",
            anew < 1e-3f && Apart(own, lina) < 1e-3f && followed == 3 && lines.Count == 3 && own.Writes == 0);

        // The user's own loop is not there for a moment: it waits, and follows once there is one.
        own.Drawn = false;
        lina.Controls[0] = NewControl(1.0f, 4f, 1f);
        Run(0.3f);
        var waited = followed;
        own.Drawn = true;
        Run(0.1f);
        t.Check("sync, standing in: without the user's loop it waits, and follows as soon as there is one", waited == 3 && followed == 4 && Apart(own, lina) < 1e-3f && own.Writes == 0);

        // It steps out and in again: its loop as it is counts as a start once more.
        stand.Reset();
        Run(0.1f);
        t.Check("sync, standing in again: followed once more", followed == 5 && stand.Count == 5 && lines.Count == 5);

        // Never the user's own body, and nothing with the game part off.
        var none = stand.Step(game, Target(own, 0), Target(own, 0, true), "Lina");
        game.Working = false;
        lina.Controls[0] = NewControl(0.5f, 4f, 1f);
        var off = stand.Step(game, Target(own, 0), Target(lina, 2, true), "Lina");
        t.Check("sync, standing in: never the user's own body, nothing with the game part off", !none && !off && own.Writes == 0 && followed == 5);
    }
}
