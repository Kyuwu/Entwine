using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Sync in the whole plugin, with intimate mode and adult content off. </summary>
internal static unsafe class SyncChecks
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
        Console.WriteLine($"FAIL  sync, whole plugin: {name}");
    }

    /// <summary> One made-up looping animation per body, by where the body is in memory. </summary>
    internal sealed class Loops : ILoopGame
    {
        public sealed class Loop
        {
            public nint Control;
            public ushort Timeline = 3136;
            public float Time, End = 4f, Rate = 1f;
            public int Writes;
        }

        public readonly Dictionary<nint, Loop> Bodies = new();
        private nint next = 0x50000;

        public bool Works => true;

        public string? Failure => null;

        public Loop Add(nint address, float time) => Bodies[address] = new Loop { Control = next += 0x100, Time = time };

        /// <summary> The body plays its loop anew, from its start. </summary>
        public void Anew(nint address) => (Bodies[address].Control, Bodies[address].Time) = (next += 0x100, 0f);

        public void Step(float dt)
        {
            foreach (var loop in Bodies.Values)
                loop.Time = LoopMath.Wrap(loop.Time + dt * loop.Rate, loop.End);
        }

        public bool TryRead(nint character, out LoopClock clock, out LoopWhy why)
        {
            (clock, why) = (LoopClock.None, new LoopWhy(LoopNot.NotDrawn));
            if (!Bodies.TryGetValue(character, out var loop))
                return false;

            (clock, why) = (new LoopClock(loop.Control, loop.Timeline, loop.Time, 0f, loop.End, loop.Rate), default);
            return true;
        }

        public bool TrySet(nint character, in LoopClock read, float time, out int layers)
        {
            layers = 0;
            if (!Bodies.TryGetValue(character, out var loop) || loop.Control != read.Control || MathF.Abs(loop.Time - read.Time) > 1e-4f)
                return false;

            loop.Time = time;
            loop.Writes++;
            return true;
        }

        public float Apart(nint a, nint b)
        {
            var (x, y) = (Bodies[a], Bodies[b]);
            return MathF.Abs(LoopMath.Ahead(new LoopClock(1, 0, x.Time, 0f, x.End, 1f), new LoopClock(2, 0, y.Time, 0f, y.End, 1f)));
        }
    }

    /// <summary> Words that belong to adult content. </summary>
    private static readonly string[] Adult = ["plug", "socket", "vagina", "anus", "mouth", "climax", "intimate", "penis", "pace"];

    private static bool Plain(string text) => !Adult.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));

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
            Scenario(log, bodies);
        }
        finally
        {
            FileLog.Heard -= Hear;
            foreach (var body in bodies)
                body.Dispose();
        }

        Console.WriteLine($"sync, whole plugin: {passed} passed, {failed} failed");
        return failed;
    }

    private static void Scenario(List<string> log, List<FakeCharacter> made)
    {
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.Enabled = true;
        game.Config.AdultContent = false;
        game.Config.IntimateMode = false;
        game.Config.Companions = [new CompanionConfig { Name = "Lina" }];

        FakeCharacter Made(Vector3 at)
        {
            var body = FakeCharacter.WithSockets(at, 0f);
            made.Add(body);
            return body;
        }

        var aria = game.Add("Aria Vale", Made(Vector3.Zero), SetupSource.Mine);
        var mira = game.Add("Mira Sol", Made(new Vector3(2.4f, 0f, 0f)), SetupSource.None);
        var lina = game.Add("Lina", Made(new Vector3(-0.8f, 0f, 0.3f)), SetupSource.None);
        lina.Member.FromCompanion = true;
        game.Seat(aria, 0, 1);
        game.Seat(mira, 2, 1002);
        game.Seat(lina, 240, 1240);

        var loops = new Loops();
        foreach (var (body, index, time) in new[] { (aria, 0, 1.0f), (mira, 2, 2.6f), (lina, 240, 0.3f) })
        {
            body.Member.Address = FakeGame.AddressAt(index);
            body.Member.Looping = true;
            loops.Add(body.Member.Address, time);
        }

        var tools = game.Plugin.Tools;
        tools.LoopGame = loops;
        var scene = (List<SceneMember>)typeof(Deformer).GetField("scene", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(game.Deformer)!;
        var (ariaAt, miraAt, linaAt) = (aria.Member.Address, mira.Member.Address, lina.Member.Address);

        void Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                loops.Step(1f / 60f);
                lock (game.Deformer.Gate)
                {
                    foreach (var body in new[] { aria, mira, lina })
                    {
                        body.Character.ResetPose();
                        body.Editor.Begin(body.Character.Skel);
                        body.Member.Runtime.Editor = body.Editor;
                    }

                    tools.Frame(scene, aria.Member, string.Empty, game.Config.Enabled, 1f / 60f);
                    foreach (var body in new[] { aria, mira, lina })
                    {
                        body.Editor.End();
                        body.Member.Runtime.Editor = null;
                    }
                }

                tools.Tick();
            }
        }

        string Said(string start)
        {
            lock (log)
                return log.LastOrDefault(l => l.StartsWith(start, StringComparison.Ordinal)) ?? string.Empty;
        }

        int Count(string start)
        {
            lock (log)
                return log.Count(l => l.StartsWith(start, StringComparison.Ordinal));
        }

        Frames(3);

        var mine = tools.ViewOf(tools.Who());
        Check($"the user's own card acts on the nearest, Lina ({mine.Status()}): Sync can be pressed, and says it is on this screen only (\"{mine.SyncTip.Replace('\n', ' ')}\")",
            mine.Partner == "Lina" && mine.Companion && mine.MaySync && mine.Status() == "with Lina"
            && mine.SyncTip == "Puts their animation in step with yours. Yours never jumps.\nOnly on your screen.");

        game.Companions.Pretend = new Dictionary<string, CompanionView> { ["Lina"] = new(true, false, true, CompanionMode.Following, true, string.Empty, StandingIn: true) };
        Frames(2);
        loops.Anew(linaAt);
        Frames(2);
        var followed = loops.Apart(ariaAt, linaAt);
        loops.Anew(linaAt);
        Frames(30);
        Check($"Lina standing in: her loop follows the user's at its start ({followed * 1000f:F3} ms) and when it plays anew ({loops.Apart(ariaAt, linaAt) * 1000f:F3} ms), one line each, with nobody pressing",
            followed < 1e-3f && loops.Apart(ariaAt, linaAt) < 1e-3f && Count("animation sync: Lina stands in for you and starts its loop") >= 2 && loops.Bodies[linaAt].Writes == Count("animation sync: Lina stands in for you and starts its loop"));
        game.Companions.Pretend = new Dictionary<string, CompanionView>();
        Frames(2);

        var hers = tools.ViewOf(tools.Who("Mira Sol"));
        var tip = hers.SyncTip;
        hers.Sync?.Invoke();
        Frames(1);
        hers = tools.ViewOf(tools.Who("Mira Sol"));

        var first = new List<(int Index, ulong Id, byte Number, int MsAgo)>();
        tools.TakePresses(first);
        Check($"Sync on Mira's card: at the next frame her loop is where the user's is ({loops.Apart(ariaAt, miraAt) * 1000f:F3} ms), the card reads \"{hers.Status()}\" and the status line \"{hers.ToolNote}\"",
            loops.Apart(ariaAt, miraAt) < 1e-3f && loops.Bodies[miraAt].Writes == 1 && hers.SyncLit && hers.Status() == "synced with Mira" && hers.ToolNote == "Animations synced." && hers.ToolNoteFresh
            && hers.LastMove == IntimateMove.Synced && hers.LastBy == IntimateBy.You && first is [(2, 1002, 1, >= 0 and < 100)]);
        Check($"the log says what moved: \"{Said("animation sync: Mira Sol follows your loop")}\"",
            Said("animation sync: Mira Sol follows your loop").Contains("(pressed here)", StringComparison.Ordinal) && Said("tools: Mira's animation is put in step with yours.").Length > 0);

        tools.PairsKnow([(2, 1002UL, null)]);
        var maybe = tools.ViewOf(tools.Who("Mira Sol")).SyncTip;

        tools.PairsKnow([(2, 1002UL, ToolsWire.ThisBuild)]);
        hers = tools.ViewOf(tools.Who("Mira Sol"));
        var both = hers.SyncTip;
        var said = tools.Command("sync mira");
        var taken = new List<(int Index, ulong Id, byte Number, int MsAgo)>();
        tools.TakePresses(taken);
        Check($"a pair whose screen said nothing yet: \"{maybe.Replace('\n', ' ')}\"; one that knows Sync: \"{both.Replace('\n', ' ')}\", and \"/entwine sync mira\" (\"{said}\") hands pairing press 2 for Mira ({string.Join(", ", taken)})",
            tip.EndsWith("Only on your screen.", StringComparison.Ordinal) && maybe.EndsWith("\nTheir screen too, with Entwine 1.0 or newer.", StringComparison.Ordinal)
            && both.EndsWith("Their screen does the same.", StringComparison.Ordinal)
            && said == "Mira's animation is put in step with yours. On its way to their screen." && taken is [(2, 1002, 2, >= 0 and < 100)]);
        Frames(2);
        loops.Bodies[miraAt].Time = LoopMath.Wrap(loops.Bodies[miraAt].Time + 1.3f, 4f);
        tools.HearPress(2, 1002, 1, 400, false);
        Frames(1);
        hers = tools.ViewOf(tools.Who("Mira Sol"));
        Check($"a press heard from Mira's screen: her body follows the user's loop here ({loops.Apart(ariaAt, miraAt) * 1000f:F3} ms) and the status line says \"{hers.ToolNote}\"",
            loops.Apart(ariaAt, miraAt) < 1e-3f && hers.ToolNote == "Mira synced the animations." && hers.LastBy == IntimateBy.Them);
        tools.HearPress(2, 1002, 2, 5200, false);
        Frames(2);
        Check("a press heard 5.2 s late: nothing moves, one line in the log", Count("animation sync: a press on Mira Sol's screen") == 1 && loops.Bodies[miraAt].Writes == 3);

        var nearest = tools.Command("sync");
        Frames(1);
        var nobody = tools.Command("sync Zed");
        Check($"\"/entwine sync\" acts on the nearest (\"{nearest}\"), \"/entwine sync Zed\" says why nothing happened (\"{nobody}\")",
            nearest == "Lina's animation is put in step with yours. Only on your screen." && loops.Apart(ariaAt, linaAt) < 1e-3f && nobody == "Zed is not here.");

        var shown = new[] { mine.SyncTip, mine.Status(), tip, maybe, both, hers.ToolNote, hers.Status(), said, nearest, nobody };
        Check("with adult content off nothing shown says anything adult, and intimate mode never came on",
            shown.All(Plain) && !game.Plugin.Intimate.View.Active && !game.Plugin.Intimate.Window.IsOpen);
        Check($"the user's own clock was never written ({loops.Bodies[ariaAt].Writes} writes)", loops.Bodies[ariaAt].Writes == 0);

        // In a round: on by itself, told to nobody, off and on as it is pressed, and on again in the next one.
        void Round(int count, bool calm = true)
        {
            for (var i = 0; i < count; i++)
            {
                Frames(1);
                var who = tools.Who("Mira Sol");
                tools.RoundSync(who, hers = tools.ViewOf(who), calm);
            }
        }

        void Drift() => loops.Bodies[miraAt].Time = LoopMath.Wrap(loops.Bodies[ariaAt].Time + 1.7f, 4f);
        tools.TakePresses(taken);
        loops.Anew(miraAt);
        loops.Anew(ariaAt);
        Drift();
        Frames(3);
        loops.Bodies[miraAt].Timeline = loops.Bodies[ariaAt].Timeline = 3140;
        Frames(3);
        Drift();
        var before = loops.Apart(ariaAt, miraAt);
        Round(6, calm: false);
        var climax = loops.Apart(ariaAt, miraAt);
        Round(6);
        taken.Clear();
        tools.TakePresses(taken);
        Check($"a round begins with Sync on: her loop comes into step by itself ({before:F2} s apart before, {climax:F2} during a climax, {loops.Apart(ariaAt, miraAt) * 1000f:F3} ms after), it says so ({hers.SyncKeeps}, {hers.SyncHolds}), and nobody is told ({taken.Count})",
            before > 1f && climax > 1f && loops.Apart(ariaAt, miraAt) < 1e-3f && hers.SyncKeeps && hers.SyncHolds && taken.Count == 0);
        hers.SwitchSync!();
        Drift();
        Round(6);
        Check($"switched off it leaves her loop alone ({loops.Apart(ariaAt, miraAt):F2} s apart)", loops.Apart(ariaAt, miraAt) > 1f && !hers.SyncKeeps && !hers.SyncHolds);
        hers.SwitchSync!();
        Round(3);
        tools.TakePresses(taken);
        Check($"switched on again it is a press, which her screen hears of ({loops.Apart(ariaAt, miraAt) * 1000f:F3} ms apart, {taken.Count} told)", loops.Apart(ariaAt, miraAt) < 1e-3f && hers.SyncKeeps && taken.Count == 1);
        hers.SwitchSync!();
        tools.RoundSync(default, null, false);
        Drift();
        Round(6);
        Check("the next round begins with it on, whatever it was in the last", hers.SyncKeeps && hers.SyncHolds && loops.Apart(ariaAt, miraAt) < 1e-3f);
        Check($"and the user's own clock was still never written ({loops.Bodies[ariaAt].Writes} writes)", loops.Bodies[ariaAt].Writes == 0);

        tools.Command("sync lina");
        Frames(2);
        game.Config.Enabled = false;
        Frames(3);
        var off = tools.Command("sync");
        Check($"Entwine off: what was kept together lets go, said once per partner, and a press says \"{off}\"",
            off == "Entwine is off." && Count("animation sync: no longer kept together with Mira Sol (Entwine is off)") == 1 && Count("animation sync: no longer kept together with Lina (Entwine is off)") == 1);
    }
}
