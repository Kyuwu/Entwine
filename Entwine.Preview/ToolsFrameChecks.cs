using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Tests;

namespace Entwine.Preview;

/// <summary> Sync and Line up's share of every frame in the whole plugin: with two characters close and nobody pressing anything it makes no garbage. </summary>
internal static unsafe partial class ToolsFrameChecks
{
    private static int passed, failed;

    private static void Check(string name, bool ok)
    {
        if (ok)
        {
            passed++;
            return;
        }

        failed++;
        Console.WriteLine($"FAIL  sync and line up, every frame: {name}");
    }

    /// <summary> Returns how many of the checks failed. </summary>
    public static int Run()
    {
        passed = failed = 0;
        var log = new List<string>();
        void Hear(string line)
        {
            lock (log)
                log.Add(line);
        }

        FileLog.Heard += Hear;
        var bodies = new List<FakeCharacter>();
        try
        {
            Garbage(bodies);
            RealReader(bodies);
            Broken(log, bodies, "sync");
            Broken(log, bodies, "lineup");
        }
        finally
        {
            FileLog.Heard -= Hear;
            foreach (var body in bodies)
                body.Dispose();
        }

        Console.WriteLine($"sync and line up, every frame: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> A made-up screen: Aria (the user) and Mira 1.2 m in front, both in a looping animation, and a companion set up but not summoned. </summary>
    private sealed class Screen
    {
        public readonly FakeGame Game = new();
        public readonly Body Aria, Mira;
        public readonly SyncChecks.Loops Loops = new();
        public readonly List<SceneMember> Scene;

        public Screen(List<FakeCharacter> made)
        {
            Game.LogIn("Aria Vale");
            Game.Config.Enabled = true;
            Game.Config.AdultContent = false;
            Game.Config.IntimateMode = false;
            Game.Config.Companions = [new CompanionConfig { Name = "Lina" }];

            FakeCharacter Made(Vector3 at, float yaw)
            {
                var body = FakeCharacter.WithSockets(at, yaw);
                made.Add(body);
                return body;
            }

            Aria = Game.Add("Aria Vale", Made(Vector3.Zero, 0f), SetupSource.Mine);
            Mira = Game.Add("Mira Sol", Made(new Vector3(0f, 0f, 1.2f), 180f), SetupSource.None);
            Game.Seat(Aria, 0, 1);
            Game.Seat(Mira, 2, 1002);
            foreach (var (body, index, time) in new[] { (Aria, 0, 1.0f), (Mira, 2, 2.6f) })
            {
                body.Member.Address = FakeGame.AddressAt(index);
                body.Member.Looping = true;
                Loops.Add(body.Member.Address, time);
            }

            Game.Plugin.Tools.LoopGame = Loops;
            Scene = (List<SceneMember>)typeof(Deformer).GetField("scene", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Game.Deformer)!;
        }

        /// <summary> Frames as the plugin runs them: the bodies drawn, Sync and Line up told who is around, the bake, then the main thread's part and the Touch card's view. </summary>
        public long Frames(int count, bool card = true)
        {
            var tools = Game.Plugin.Tools;
            long bytes = 0;
            for (var i = 0; i < count; i++)
            {
                Loops.Step(1f / 60f);
                lock (Game.Deformer.Gate)
                {
                    foreach (var body in (ReadOnlySpan<Body>)[Aria, Mira])
                    {
                        body.Character.ResetPose();
                        body.Editor.Begin(body.Character.Skel);
                        body.Member.Runtime.Editor = body.Editor;
                    }

                    var before = GC.GetAllocatedBytesForCurrentThread();
                    tools.Frame(Scene, Aria.Member, string.Empty, Game.Config.Enabled, 1f / 60f);
                    tools.Bake();
                    bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                    foreach (var body in (ReadOnlySpan<Body>)[Aria, Mira])
                    {
                        body.Editor.End();
                        body.Member.Runtime.Editor = null;
                    }
                }

                var then = GC.GetAllocatedBytesForCurrentThread();
                tools.Tick();
                if (card)
                    _ = tools.ViewOf(tools.Who());
                bytes += GC.GetAllocatedBytesForCurrentThread() - then;
            }

            return bytes;
        }
    }

    /// <summary>
    /// Frames until the runtime is done with them: run, a pause for it to finish compiling what they ran, run again, and a pause. Code compiled anew while
    /// counting shows up as bytes on the counting thread in a long run of checks, though no frame allocates.
    /// </summary>
    private static void Settle(Screen screen)
    {
        screen.Frames(240);
        System.Threading.Thread.Sleep(250);
        screen.Frames(60);
        System.Threading.Thread.Sleep(250);
    }

    private static void Garbage(List<FakeCharacter> made)
    {
        var screen = new Screen(made);
        Settle(screen);
        var idle = screen.Frames(600);
        Check($"two characters 1.2 m apart, both in a loop, nobody pressing, the Touch card open: Sync and Line up allocate {idle} bytes in 600 frames",
            idle == 0);

        var tools = screen.Game.Plugin.Tools;
        var lined = tools.ToggleLineUp(tools.Who()).Took;
        var synced = tools.PressSync(tools.Who()).Took;
        Settle(screen);
        var held = screen.Frames(600);
        Check($"lined up and showing, and kept in step after a press of Sync: {held} bytes in 600 frames",
            lined && synced && tools.LineUpWith("Mira Sol") is { On: true, Showing: true } && held == 0);
    }

    /// <summary> An error in one part of the frame: only that part stops, for the session, with one line in the log. </summary>
    private static void Broken(List<string> log, List<FakeCharacter> made, string part)
    {
        int Count(string start)
        {
            lock (log)
                return log.Count(l => l.StartsWith(start, StringComparison.Ordinal));
        }

        var screen = new Screen(made);
        var tools = screen.Game.Plugin.Tools;
        screen.Frames(5);
        const string SyncOff = "animation sync: switched off for this session", LineUpOff = "line-up: switched off for this session";
        var (syncLines, lineUpLines) = (Count(SyncOff), Count(LineUpOff));

        if (part == "lineup")
            tools.ToggleLineUp(tools.Who());

        tools.FrameProbe = what =>
        {
            if (what == part)
                throw new InvalidOperationException("made up for the check");
        };

        var escaped = 0;
        for (var i = 0; i < 120; i++)
        {
            try
            {
                screen.Frames(1);
            }
            catch (Exception)
            {
                escaped++;
            }
        }

        tools.FrameProbe = null;
        screen.Frames(30);
        var view = tools.ViewOf(tools.Who());
        if (part == "sync")
        {
            var lined = tools.ToggleLineUp(tools.Who()).Took;
            screen.Frames(60);
            var pressed = tools.PressSync(tools.Who());
            screen.Frames(2);
            Check($"an error in Sync's part: nothing escapes the frame ({escaped} of 120), Sync is off for the session with one line ({Count(SyncOff) - syncLines}), its button says \"{view.SyncTip}\" and a press \"{pressed.Words}\"",
                escaped == 0 && tools.SyncFailure != null && Count(SyncOff) - syncLines == 1 && !view.MaySync
                && view.SyncTip == "Sync stopped working. The log says why." && !pressed.Took && screen.Loops.Bodies[screen.Mira.Member.Address].Writes == 0);
            Check("and Line up goes on: pressed after the error, Mira is lined up and drawn on the user's spot",
                lined && tools.LineUpFailure == null && tools.LineUpWith("Mira Sol") is { On: true, Showing: true } && Count(LineUpOff) == lineUpLines);
        }
        else
        {
            var pressed = tools.PressSync(tools.Who());
            screen.Frames(2);
            var mira = screen.Loops.Bodies[screen.Mira.Member.Address];
            Check($"an error in Line up's part: nothing escapes the frame ({escaped} of 120), Line up is off for the session with one line ({Count(LineUpOff) - lineUpLines}), and its button says \"{view.LineUp.WhyNot}\"",
                escaped == 0 && tools.LineUpFailure != null && Count(LineUpOff) - lineUpLines == 1 && tools.LineUpWith("Mira Sol") is { On: false, Showing: false }
                && !view.LineUp.May && view.LineUp.WhyNot == "Line up stopped working. The log says why.");
            Check($"and Sync goes on: a press after the error moves Mira's loop to the user's ({pressed.Words})",
                pressed.Took && tools.SyncFailure == null && mira.Writes == 1 && screen.Loops.Apart(screen.Aria.Member.Address, screen.Mira.Member.Address) < 1e-3f
                && Count(SyncOff) == syncLines);
        }
    }
}
