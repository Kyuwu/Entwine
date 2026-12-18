using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Toys;
using Entwine.Windows;
using CharacterModes = FFXIVClientStructs.FFXIV.Client.Game.Character.CharacterModes;
using GameCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace Entwine.Preview;

/// <summary> Intimate mode once through from beginning to end, through the whole plugin, at 30, 60 and 144 frames a second. </summary>
internal static unsafe partial class Shots
{
    private static bool SameBits(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);

    private static bool Near(float a, float b, float within = 0.0005f) => MathF.Abs(a - b) <= within;

    /// <summary> What one played scene with the real speed writer shares between its parts. </summary>
    private sealed class Whole : IDisposable
    {
        public readonly PlayedScene Scene;
        public readonly AnimWorld World;
        public readonly List<string> SpeedLog = new(), MenuLog = new();
        public int OtherTouched, OtherHanded;

        public Whole(int fps, Func<long, bool> gameCalculates)
        {
            Scene = new PlayedScene(together: false, fps);
            var config = Scene.Game.Config;

            AnimWorld.Services();
            World = new AnimWorld(1f, 0.9f, () => config.Enabled && config.AdultContent && config.IntimateMode);
            Scene.Mine.Member.Address = (nint)World.Own;
            Scene.Brio.Member.Address = (nint)World.Partner;
            Scene.Cleo.Member.Address = (nint)World.Other;
            Scene.Mine.Member.Looping = Scene.Brio.Member.Looping = Scene.Cleo.Member.Looping = true;
            Scene.Service.Pace = World.Anim;
            FileLog.Heard += Hear;

            long frame = 0;
            Scene.GamePart = () => World.GameFrame(gameCalculates(frame++));
            Scene.Each = () =>
            {
                if (!SameBits(AnimWorld.SpeedOf(World.Other), 1f))
                    OtherTouched++;
                if (!Scene.Cleo.Member.Runtime.Climax.Equals(default(ClimaxBody)))
                    OtherHanded++;
            };
        }

        private void Hear(string line)
        {
            if (line.Contains("animation speed", StringComparison.Ordinal))
                SpeedLog.Add(line);
            if (line.StartsWith("intimate menu:", StringComparison.Ordinal))
                MenuLog.Add(line);
        }

        public float Own => AnimWorld.SpeedOf(World.Own);

        public float Partner => AnimWorld.SpeedOf(World.Partner);

        /// <summary> Both animations play at the game's own speed times this, as it is in memory. </summary>
        public bool Paced(float pace, float within = 0.0005f) => Near(Own, 1f * pace, within) && Near(Partner, 0.9f * pace, within);

        /// <summary> Both are exactly as the game has them, to the bit. </summary>
        public bool Untouched => SameBits(Own, 1f) && SameBits(Partner, 0.9f);

        public void Dispose()
        {
            FileLog.Heard -= Hear;
            World.Dispose();
            Scene.Dispose();
        }
    }

    /// <summary> What is seen of one round from the press of Climax to the end of the climax. </summary>
    private sealed class Round
    {
        public readonly List<(int Pulse, float Strength, float At)> Cues = new();
        public readonly List<int> MinePulses = new(), BrioPulses = new();
        public float Peak, MineFace, BrioFace, ToyMost, ClimaxAt = float.NaN, AfterAt = float.NaN;
        public int ToyBursts;
    }

    /// <summary> Presses Climax and plays on until the climax is over, looking at every frame. </summary>
    private static Round PlayRound(Whole whole)
    {
        var scene = whole.Scene;
        var state = scene.State;
        var round = new Round();
        var cues = new PulseCues();
        var ease = new ToyClimaxEase();
        var toy = new ToySetting { Name = "Toy", Min = 0.2f, Max = 0.8f };
        const float ceiling = 0.7f;
        Span<PulseCue> due = stackalloc PulseCue[Climax.Pulses];
        var pressed = scene.Seconds;
        var high = false;

        scene.Service.View.Climax?.Invoke();
        var frames = (int)MathF.Round(16f / scene.Dt);
        for (var k = 0; k < frames && state.Now.Phase != IntimatePhase.After; k++)
        {
            scene.Frame();
            var since = scene.Seconds - pressed;
            var phase = state.Now.Phase;
            if (phase == IntimatePhase.Climax && float.IsNaN(round.ClimaxAt))
                round.ClimaxAt = since;
            if (phase == IntimatePhase.After && float.IsNaN(round.AfterAt))
                round.AfterAt = since;

            var count = cues.Step(state.Times(scene.Micros), due);
            for (var i = 0; i < count; i++)
                round.Cues.Add((due[i].Pulse, due[i].Strength, since));

            round.Peak = MathF.Max(round.Peak, state.Speed);
            var (mine, brio) = (scene.Mine.Member.Runtime.Climax, scene.Brio.Member.Runtime.Climax);
            if (phase == IntimatePhase.Climax)
            {
                if (mine.PulseNumber > 0 && (round.MinePulses.Count == 0 || round.MinePulses[^1] != mine.PulseNumber))
                    round.MinePulses.Add(mine.PulseNumber);
                if (brio.PulseNumber > 0 && (round.BrioPulses.Count == 0 || round.BrioPulses[^1] != brio.PulseNumber))
                    round.BrioPulses.Add(brio.PulseNumber);
                round.MineFace = MathF.Max(round.MineFace, mine.Face);
                round.BrioFace = MathF.Max(round.BrioFace, brio.Face);
            }

            var strength = ToyMapping.Decide(false, false, 0f, toy, ToyFeel.Nothing, ease.Step(state.Toy, state.Gives, scene.Dt), ceiling);
            round.ToyMost = MathF.Max(round.ToyMost, strength);
            if (phase == IntimatePhase.Climax)
            {
                var now = state.Toy > 0.36f;
                if (now && !high)
                    round.ToyBursts++;
                high = now;
            }
        }

        return round;
    }

    private static void SceneWhole(int fps)
    {
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        var cadence = fps == 30 ? "every frame" : fps == 60 ? "every tenth frame" : "never";
        using var whole = new Whole(fps, frame => fps == 30 || (fps == 60 && frame % 10 == 0));
        var (scene, world) = (whole.Scene, whole.World);
        var (service, state, view) = (scene.Service, scene.State, scene.Service.View);
        var frame = scene.Dt;
        var at = $"whole, {fps} fps";
        var pictures = fps == 60;
        var main = new MainWindow(scene.Game.Plugin);
        main.Show(MainWindow.Tab.Overview);
        var mainSize = new Vector2(470, 560);
        var both = new Vector2(20 + 470 + 24 + 328 + 24, 20 + 560 + 20);
        void Picture(string name)
        {
            if (pictures)
                ComposeScene(name, both, main, mainSize, service);
        }

        scene.Run(0.5f);
        scene.Together();
        scene.Until(() => scene.In, 2f);
        var on = scene.Until(() => state.Active, 3f);
        SceneCheck($"{at}: on {Sec(on)} s after the plug is in, with one line in the log: \"{scene.Log.FirstOrDefault()}\"",
            MathF.Abs(on - IntimateWatch.StartAfter) <= frame + 0.01f && scene.Log.Count == 1 && scene.Log[0] == "intimate mode: on with Brio Two (own plug in, a looping animation plays)");
        SceneCheck($"{at}: the menu opens, at Normal, and the look starts to change", service.Window.IsOpen && service.Window.DrawConditions() && view is { Active: true, Partner: "Brio Two", Stage: IntimateStage.Going, Pace: 3, PaceLabel: "Normal" } && ReferenceEquals(Theme.Look, Palette.Intimate) && Theme.Fade < 1f);
        scene.Run(Theme.FadeTime + 0.1f);
        SceneCheck($"{at}: the look is wine red and gold {Sec(Theme.FadeTime)} s later", Theme.Fade == 1f && Theme.Full.Pink == Palette.Intimate[Tone.Pink] && Theme.Glow == 1f);
        SceneCheck($"{at}: beginning changes nothing: both animations play at the game's own speed to the bit, and nothing was written ({world.Model.Writes} writes)", whole.Untouched && world.Model.Writes == 0 && state.Speed == 1f && view.Note.Length == 0);

        view.Slower?.Invoke();
        view.Slower?.Invoke();
        scene.Run(2f * IntimatePace.EaseFor + PaceModel.EaseFor + 0.5f);
        SceneCheck($"{at}: Slower twice: \"{view.PaceLabel}\", both animations at x{Sec(whole.Own)} and x{Sec(whole.Partner)} (the game's own x1.00 and x0.90 times 0.55)",
            state.Flow.Step == 1 && view is { Pace: 1, PaceLabel: "Slow", LastBy: IntimateBy.You, LastMove: IntimateMove.Slower } && whole.Paced(0.55f) && view.Note.Length == 0);
        Picture("intimate-whole-1-slow");

        scene.Mine.Member.Looping = scene.Brio.Member.Looping = false;
        scene.Run(PaceModel.EaseFor + 0.3f);
        var rate = scene.Brio.Member.Runtime.Climax.Rate;
        SceneCheck($"{at}: nothing loops: both speeds are the game's own again to the bit, the menu says \"{view.Note}\", and the pace still moves Entwine's own motion (rate x{Sec(rate)})",
            whole.Untouched && view.Note == IntimateBridge.NoLoopNote && state.Flow.Step == 1 && rate is > 0.5f and < 0.99f);
        scene.Mine.Member.Looping = scene.Brio.Member.Looping = true;
        scene.Run(PaceModel.EaseFor + 0.3f);
        SceneCheck($"{at}: looping again: the pace is back on both, and the menu's line is gone", whole.Paced(0.55f) && view.Note.Length == 0);

        for (var k = 0; k < 3; k++)
            view.Faster?.Invoke();
        scene.Run(3f * IntimatePace.EaseFor + PaceModel.EaseFor + 0.5f);
        SceneCheck($"{at}: Faster three times: \"{view.PaceLabel}\", both at x{Sec(whole.Own)} and x{Sec(whole.Partner)}",
            state.Flow.Step == 4 && view is { Pace: 4, PaceLabel: "Fast", LastMove: IntimateMove.Faster } && whole.Paced(1.3f));

        var first = PlayRound(whole);
        var cuesOnTime = first.Cues.Count == Climax.Pulses && first.Cues.Select((cue, k) => cue.Pulse == k + 1 && cue.At - PulseCues.AfterPress[k] >= -0.002f && cue.At - PulseCues.AfterPress[k] <= frame + 0.002f).All(ok => ok);
        SceneCheck($"{at}: Climax: a build-up of {Sec(first.ClimaxAt)} s that goes faster (up to x{Sec(first.Peak)}), then the climax, over {Sec(first.AfterAt)} s after the press",
            MathF.Abs(first.ClimaxAt - (Climax.Lead + Climax.BuildFor)) <= frame + 0.01f && MathF.Abs(first.AfterAt - (Climax.Lead + Climax.BuildFor + Climax.ClimaxFor)) <= frame + 0.01f && first.Peak > 1.3f && first.Peak <= PaceModel.Most);
        SceneCheck($"{at}: six pulses, each told once as it reaches the tip ({string.Join(", ", first.Cues.Select(cue => Sec(cue.At)))} s after the press)", cuesOnTime);
        SceneCheck($"{at}: both bodies are handed the six pulses in turn and make their faces; the one standing by is handed nothing in any frame",
            first.MinePulses.SequenceEqual([1, 2, 3, 4, 5, 6]) && first.BrioPulses.SequenceEqual([1, 2, 3, 4, 5, 6]) && first.MineFace > 0.9f && first.BrioFace > 0.9f && whole.OtherHanded == 0);
        SceneCheck($"{at}: a toy gets a burst with each pulse that is stronger than the level between two ({first.ToyBursts} of 6), and never more than its ceiling (most {Sec(first.ToyMost)} of 0.70)",
            first.ToyBursts >= Climax.Pulses - 1 && first.ToyMost <= 0.7f + 1e-4f && first.ToyMost > 0.5f);
        SceneCheck($"{at}: in the climax and after it the menu says so", view is { Stage: IntimateStage.After, PaceLabel: "Resting", MaySlower: false, MayFaster: false, MayClimax: false, MayAgain: false });
        Picture("intimate-whole-2-afterwards");

        scene.Run(Climax.AfterEase + PaceModel.EaseFor + 0.3f);
        SceneCheck($"{at}: afterwards both animations are slow (x{Sec(whole.Own)} and x{Sec(whole.Partner)}), and Again is not ready yet", whole.Paced(Climax.AfterSpeed) && !view.MayAgain && view.AgainIn > 0f);
        var again = Climax.AfterEase + PaceModel.EaseFor + 0.3f + scene.Until(() => view.MayAgain, 6f);
        SceneCheck($"{at}: Again is ready {Sec(again)} s after the climax", MathF.Abs(again - Climax.AgainAfter) <= frame + 0.01f);
        Picture("intimate-whole-3-again-ready");
        view.Again?.Invoke();
        scene.Run(IntimatePace.AgainFor);
        var soon = whole.Own;
        scene.Run(2f);
        var slowly = IntimatePace.Of(IntimatePace.Again);
        SceneCheck($"{at}: Again: the new round begins slowly, not at the pace picked before (\"{view.PaceLabel}\": x{Sec(soon)} after {Sec(IntimatePace.AgainFor)} s, x{Sec(whole.Own)} two seconds on), and Climax rests",
            view is { Stage: IntimateStage.Going, PaceLabel: "Slow", LastMove: IntimateMove.Again, MayClimax: false } && soon > slowly - 0.05f && soon <= slowly + 0.0005f && whole.Paced(slowly, 0.005f));
        var rested = IntimatePace.AgainFor + 2f + scene.Until(() => view.MayClimax, 12f);
        SceneCheck($"{at}: Climax can be pressed again {Sec(rested)} s after Again", MathF.Abs(rested - Climax.RestAfterAgain) <= frame + 0.01f);

        var second = PlayRound(whole);
        var sameTimes = second.Cues.Count == first.Cues.Count && second.Cues.Zip(first.Cues, (a, b) => a.Pulse == b.Pulse && MathF.Abs(a.At - b.At) <= frame + 0.002f).All(ok => ok);
        SceneCheck($"{at}: a second round is the first again: six pulses at the same moments after the press, on both bodies, and as many bursts for a toy",
            sameTimes && MathF.Abs(second.ClimaxAt - first.ClimaxAt) <= frame + 0.002f && MathF.Abs(second.AfterAt - first.AfterAt) <= frame + 0.002f
            && second.MinePulses.SequenceEqual([1, 2, 3, 4, 5, 6]) && second.BrioPulses.SequenceEqual([1, 2, 3, 4, 5, 6]) && second.ToyBursts == first.ToyBursts && whole.OtherHanded == 0);

        scene.Run(1f);
        scene.Away();
        var outAt = scene.Seconds;
        scene.Until(() => !scene.In, 2f);
        var givenAt = scene.Until(() => whole.Untouched, 3f);
        var given = scene.Seconds - outAt;
        SceneCheck($"{at}: out after the climax: both speeds are the game's own to the bit {Sec(given)} s later, while intimate mode still waits: {whole.SpeedLog.LastOrDefault()}",
            !float.IsNaN(givenAt) && given < 1f && state.Active && whole.SpeedLog.LastOrDefault() == "animation speed: given back: out");
        var ended = scene.Until(() => !state.Active, 20f) + givenAt;
        SceneCheck($"{at}: out after the climax: off {Sec(ended)} s later: \"{scene.Log.LastOrDefault()}\"",
            MathF.Abs(ended - IntimateWatch.EndAfterClimax) <= frame + 0.05f && scene.Log.Count == 2 && scene.Log[1] == "intimate mode: off (out for a while after the climax)");
        scene.Run(2f);
        SceneCheck($"{at}: the look is the everyday one again, no menu, no body is handed anything", ReferenceEquals(Theme.Look, Palette.Entwine) && Theme.Fade == 1f && !view.Active && !service.Window.DrawConditions() && scene.NobodyHanded && !service.Busy);
        var reasons = whole.SpeedLog.Where(line => line.StartsWith("animation speed: given back", StringComparison.Ordinal)).Select(line => line.Split(',')[0]).ToArray();
        SceneCheck($"{at}: both speeds are given back to the bit (x{whole.Own:G9} and x{whole.Partner:G9}), nobody is tracked, and the log says why each time ({string.Join("; ", reasons)})",
            whole.Untouched && !world.Model.Tracking && world.Anim.Works
            && reasons.SequenceEqual(["animation speed: given back: the emote is over", "animation speed: given back: out", "animation speed: given back: intimate mode is over"]));

        SceneCheck($"{at}: every press that did something is one line in the log ({whole.MenuLog.Count} lines; the last: \"{whole.MenuLog.LastOrDefault()}\")",
            whole.MenuLog.SequenceEqual(
            [
                "intimate menu: Slower (pace Easy)", "intimate menu: Slower (pace Slow)", "intimate menu: Faster (pace Easy)", "intimate menu: Faster (pace Normal)", "intimate menu: Faster (pace Fast)",
                "intimate menu: Climax (pace Fast)", "intimate menu: Again (starts at pace Slow)", "intimate menu: Climax (pace Slow)",
            ]));

        world.GameSpeed[AnimWorld.ContainerOf(world.Own)] = 1.15f;
        scene.GamePart = () => world.GameFrame();
        var writes = world.Model.Writes;
        scene.Run(1f);
        SceneCheck($"{at}: after that nothing is written: a speed the game sets stays as it set it; and the one standing by was never written to in {scene.Seconds:F0} s (the game ran its speed function {cadence})",
            SameBits(whole.Own, 1.15f) && SameBits(whole.Partner, 0.9f) && world.Model.Writes == writes && whole.OtherTouched == 0);
    }

    /// <summary> The two stop: they walk off together with the plug still in, or the plug comes out. The speeds are the game's own again within a moment, while intimate mode still waits; going on before it ends brings the pace back. </summary>
    private static void SceneStops()
    {
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        using var whole = new Whole(60, frame => frame % 10 == 0);
        var (scene, world) = (whole.Scene, whole.World);
        var (state, view) = (scene.State, scene.Service.View);
        scene.Run(0.5f);
        scene.Together();
        scene.Until(() => state.Active, 4f);
        view.Slower?.Invoke();
        view.Slower?.Invoke();
        scene.Run(2f * IntimatePace.EaseFor + PaceModel.EaseFor + 0.5f);
        var paced = whole.Paced(0.55f);

        // Both walk off at walking speed, side by side, the plug still in.
        var start = scene.Seconds;
        var walked = 0f;
        void Walk()
        {
            walked += Entwine.Companions.Steering.WalkSpeed * scene.Dt;
            scene.Mine.Character.Place(new Vector3(walked, 0f, 0f), 0f, 1f);
            scene.Brio.Character.Place(new Vector3(walked, 0.05f, 0.12f), 180f, 1f);
        }

        scene.Each = Walk;
        var back = scene.Until(() => whole.Untouched, 2f);
        var slowed = 0;
        scene.Each = () =>
        {
            Walk();
            slowed += whole.Untouched ? 0 : 1;
        };
        scene.Run(1f);
        scene.Each = null;
        SceneCheck($"stops: walking off together with the plug still in, both speeds are the game's own {Sec(back)} s after the first step and stay so ({slowed} frames not), intimate mode still on: {whole.SpeedLog.LastOrDefault()}",
            paced && back < 0.6f && slowed == 0 && state.Active && scene.In && whole.SpeedLog.LastOrDefault() == "animation speed: given back: walking");

        var again = scene.Until(() => whole.Paced(0.55f), 2f);
        SceneCheck($"stops: standing again, the pace is back {Sec(again)} s later: {whole.SpeedLog.LastOrDefault()}",
            again < 1f && whole.SpeedLog.LastOrDefault() == "animation speed: the pace is back on");

        // A rough stroke: the socket out of reach for a moment, within the moment the plug waits before it lets go.
        scene.Run(0.5f);
        var plug = scene.Mine.Member.Runtime.Plugs[0];
        var (lines, waited, leaving, steady) = (whole.SpeedLog.Count, 0f, false, true);
        scene.Each = () =>
        {
            waited = MathF.Max(waited, plug.AwayFor);
            leaving |= plug.Leaving;
            steady &= whole.Paced(0.55f);
        };
        scene.Brio.Character.Place(new Vector3(walked, 0.05f, RoughStroke), 180f, 1f);
        scene.Run(0.25f);
        scene.Brio.Character.Place(new Vector3(walked, 0.05f, 0.12f), 180f, 1f);
        scene.Run(0.5f);
        scene.Each = null;
        SceneCheck($"stops: a rough stroke, the socket out of reach for 0.25 s and back: no let-go (the plug waited {Sec(waited)} s of {Sec(LinkEngine.LeaveAfter)}), the pace held throughout",
            waited > 0.1f && waited < LinkEngine.LeaveAfter && !leaving && steady && whole.SpeedLog.Count == lines && state.Active && scene.In);

        scene.Away();
        var outAt = scene.Seconds;
        scene.Until(() => whole.Untouched, 3f);
        var given = scene.Seconds - outAt;
        SceneCheck($"stops: the plug out, both speeds are the game's own {Sec(given)} s later, intimate mode still waiting: {whole.SpeedLog.LastOrDefault()}",
            given < 1f && state.Active && whole.SpeedLog.LastOrDefault() == "animation speed: given back: out");

        scene.Run(1f);
        scene.Mine.Character.Place(new Vector3(walked, 0f, 0f), 0f, 1f);
        scene.Brio.Character.Place(new Vector3(walked, 0.05f, 0.12f), 180f, 1f);
        var inAgain = scene.Until(() => whole.Paced(0.55f), 3f);
        SceneCheck($"stops: in again before intimate mode ends, the pace is back {Sec(inAgain)} s later, at the pace picked", !float.IsNaN(inAgain) && state.Active && state.Flow.Step == 1);

        scene.Away();
        scene.Until(() => !state.Active, 10f);
        scene.Run(2f);
        var writes = world.Model.Writes;
        scene.Run(1f);
        SceneCheck($"stops: after intimate mode nothing is kept or written ({world.Model.Writes - writes} writes), {scene.Seconds - start:F0} s in all",
            whole.Untouched && !world.Model.Tracking && world.Model.Writes == writes && !world.Anim.Hooked && whole.OtherTouched == 0);
    }

    /// <summary> How far ahead of the user Brio stands for a rough stroke, in metres: the socket out of reach of the plug, yet close enough that the plug waits before it lets go. </summary>
    private const float RoughStroke = 0.4f;

    /// <summary> A looping emote ends as the game has it: the mode goes back to Normal while the animation still shows it a moment. Read through the deformer's own emote watch,
    /// the pace lets go at once, not once the held loop is over (LoopHold.HoldSeconds); a loop again brings it back. </summary>
    private static void SceneEmoteOver()
    {
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        using var whole = new Whole(60, frame => frame % 10 == 0);
        var (scene, world) = (whole.Scene, whole.World);
        var (state, view) = (scene.State, scene.Service.View);
        var deformer = scene.Game.Deformer;
        const ushort dance = 3001;
        var watch = typeof(Deformer).GetField("emotes", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(deformer)!;
        var sorter = typeof(EmoteWatch).GetField("sorter", BindingFlags.NonPublic | BindingFlags.Instance)!;
        sorter.SetValue(watch, EmoteSorter.Sort([new EmoteRow(101, "Dance", 1, [(dance, "emote/dance_loop", false)])]));

        static void Plays(GameCharacter* body, bool loopMode, bool shown)
        {
            body->Mode = loopMode ? CharacterModes.EmoteLoop : CharacterModes.Normal;
            body->Timeline.TimelineSequencer.TimelineIds[0] = shown ? dance : (ushort)0;
        }

        Plays(world.Own, true, true);
        Plays(world.Partner, true, true);
        var game = scene.GamePart;
        scene.GamePart = () =>
        {
            game?.Invoke();
            deformer.WatchEmote(scene.Mine.Member, (GameObject*)world.Own, scene.Dt);
            deformer.WatchEmote(scene.Brio.Member, (GameObject*)world.Partner, scene.Dt);
        };

        scene.Run(0.5f);
        scene.Together();
        scene.Until(() => state.Active, 4f);
        view.Slower?.Invoke();
        view.Slower?.Invoke();
        scene.Run(2f * IntimatePace.EaseFor + PaceModel.EaseFor + 0.5f);
        var paced = whole.Paced(0.55f) && scene.Mine.Member is { Looping: true, LoopName: "Dance", LoopEnded: false };

        Plays(world.Own, false, true);
        var endAt = scene.Seconds;
        scene.Run(0.1f);
        Plays(world.Own, false, false);
        scene.Until(() => whole.Untouched, 2f);
        var given = scene.Seconds - endAt;
        var held = scene.Mine.Member is { Looping: true, LoopName: "Dance", LoopEnded: true };
        SceneCheck($"emote over: the mode goes to Normal, the animation shows the dance 0.1 s more: both speeds are the game's own {Sec(given)} s later, not after the held loop ({Sec(LoopHold.HoldSeconds)} s), which still holds for the rest: {whole.SpeedLog.LastOrDefault()}",
            paced && given <= PaceModel.EaseFor + 3f * scene.Dt + 0.001f && held && state.Active && whole.SpeedLog.LastOrDefault() == "animation speed: given back: the emote is over");

        scene.Run(LoopHold.HoldSeconds);
        var over = scene.Mine.Member is { Looping: false, LoopName: "" };
        Plays(world.Own, true, true);
        var again = scene.Until(() => whole.Paced(0.55f), 2f);
        SceneCheck($"emote over: the hold over too ({over}), a dance again brings the pace back {Sec(again)} s later: {whole.SpeedLog.LastOrDefault()}",
            over && again <= PaceModel.EaseFor + 3f * scene.Dt + 0.001f && !scene.Mine.Member.LoopEnded && whole.SpeedLog.LastOrDefault() == "animation speed: the pace is back on");

        sorter.SetValue(watch, null);
    }

    /// <summary> Every bone of every body in the scene as it is in memory right now, model pose and local pose. </summary>
    private static byte[] Bones(PlayedScene scene)
    {
        var all = new System.IO.MemoryStream();
        foreach (var body in scene.Game.Bodies)
        {
            var skeleton = body.Character.Skel;
            for (var p = 0; p < skeleton->PartialSkeletonCount; p++)
            {
                var pose = (FFXIVClientStructs.Havok.Animation.Rig.hkaPose*)(skeleton->PartialSkeletons + p)->HavokPoses[0];
                if (pose == null)
                    continue;

                var size = pose->ModelPose.Length * sizeof(FFXIVClientStructs.Havok.Common.Base.Math.QsTransform.hkQsTransformf);
                all.Write(new ReadOnlySpan<byte>(pose->ModelPose.Data, size));
                all.Write(new ReadOnlySpan<byte>(pose->LocalPose.Data, size));
            }
        }

        return all.ToArray();
    }

    /// <summary> The same ten seconds three times: with intimate mode on and no button pressed, with its own switch off, and with adult content off. </summary>
    private static void SceneSameBones()
    {
        var scenes = new[] { new PlayedScene(together: false), new PlayedScene(together: false), new PlayedScene(together: false) };
        try
        {
            var (on, off, plain) = (scenes[0], scenes[1], scenes[2]);
            off.Game.Config.IntimateMode = false;
            plain.Game.Config.AdultContent = false;
            foreach (var scene in scenes)
            {
                foreach (var body in new[] { scene.Mine, scene.Brio })
                    (body.Member.Runtime.Setup.Expression, body.Member.Runtime.Setup.Excited) = ("bliss", true);
            }

            var (frames, differ, apart, active, bytes) = (600, 0, 0, 0, 0L);
            for (var k = 0; k < frames; k++)
            {
                var t = k / 60f;
                foreach (var scene in scenes)
                {
                    if (t < 0.5f || t >= 8.5f)
                        scene.Away();
                    else
                        scene.Brio.Character.Place(new Vector3(0f, 0.05f, 0.12f + 0.03f * MathF.Sin(2f * MathF.PI * 0.8f * (t - 0.5f))), 180f, 1f);
                    scene.Frame();
                }

                var (a, b, c) = (Bones(on), Bones(off), Bones(plain));
                bytes += a.Length;
                if (!a.AsSpan().SequenceEqual(b))
                    differ++;
                if (!a.AsSpan().SequenceEqual(c))
                    apart++;
                if (on.State.Active)
                    active++;
            }

            SceneCheck($"on and no button pressed: every bone of the three bodies is in every frame what it is with the switch off, to the byte ({differ} of {frames} frames differ, {bytes / 1024} KiB compared, the mode on in {active} frames)",
                differ == 0 && active > 300 && !off.State.Active && !off.Service.Busy);
            SceneCheck($"...and the comparison tells scenes apart: with adult content off {apart} frames differ", apart > 300 && !plain.State.Active);
        }
        finally
        {
            foreach (var scene in scenes)
                scene.Dispose();
        }
    }

    /// <summary> The speed does not hold: something else puts its own value back every frame after Entwine's. </summary>
    private static void SceneNotHolding()
    {
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        using var whole = new Whole(60, _ => false);
        var (scene, world) = (whole.Scene, whole.World);
        var (service, state, view) = (scene.Service, scene.State, scene.Service.View);
        scene.Run(0.5f);
        scene.Together();
        scene.Until(() => state.Active, 4f);
        view.Slower?.Invoke();
        view.Slower?.Invoke();

        scene.Each = () => world.Own->Timeline.OverallSpeed = 1f;
        var after = scene.Until(() => !world.Anim.Works, 6f);
        scene.Run(1f);
        var rate = scene.Brio.Member.Runtime.Climax.Rate;
        SceneCheck($"does not hold: after {Sec(after)} s the speed writer is off for this round, both speeds are as others left them, and the menu says \"{view.Note}\"",
            !float.IsNaN(after) && after < 3.5f && SameBits(whole.Own, 1f) && SameBits(whole.Partner, 0.9f) && view.Note == IntimateBridge.NoSpeedNote && state.Active
            && whole.SpeedLog.Any(line => line.Contains("does not hold", StringComparison.Ordinal)));
        SceneCheck($"does not hold: the pace still moves Entwine's own motion (\"{view.PaceLabel}\", rate x{Sec(rate)}), and the menu's buttons still work", state.Flow.Step == 1 && rate is > 0.5f and < 0.99f && view.MayFaster);

        scene.Run(4.5f);
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        typeof(IntimateWindow).GetField("pressFor", hidden)!.SetValue(service.Window, (view.Stage, view.LastBy, view.LastMove, view.Pace));
        typeof(IntimateWindow).GetField("pressAge", hidden)!.SetValue(service.Window, 60f);
        var main = new MainWindow(scene.Game.Plugin);
        main.Show(MainWindow.Tab.Overview);
        ComposeScene("intimate-whole-4-speed-not-set", new Vector2(20 + 470 + 24 + 328 + 24, 20 + 560 + 20), main, new Vector2(470, 560), service);

        scene.Each = null;
        scene.Away();
        scene.Until(() => !state.Active, 10f);
        scene.Run(2f);
        scene.Together();
        scene.Until(() => state.Active, 4f);
        view.Slower?.Invoke();
        scene.Run(IntimatePace.EaseFor + PaceModel.EaseFor + 0.5f);
        SceneCheck($"does not hold: the next round is a new try, and there the pace holds (x{Sec(whole.Own)} and x{Sec(whole.Partner)})", world.Anim.Works && whole.Paced(0.75f) && view.Note.Length == 0);
    }
}
