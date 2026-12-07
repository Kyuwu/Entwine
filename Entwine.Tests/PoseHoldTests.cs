using System;
using System.Collections.Generic;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// A held pose as the game shows it, from the field: the user stood in Stand pose 4 (emote 107: its loop is animation
/// 3182, led in by 3181) for minutes, and her animation slots showed 3181 for a fraction of a second, then nothing,
/// then 3181 again, over and over. Her companion, which does what she does, stopped the pose at every gap and started
/// it again at every return, every 0.1 to 0.5 s; the log said "plays a looping emote" anew each time. The on and off
/// times below are the ones the log showed. A loop is only over once it has not shown for <see cref="LoopHold.HoldSeconds"/>.
/// </summary>
internal static class PoseHoldTests
{
    private const ushort PoseLoop = 3182, PoseStart = 3181, SitLoop = 650, Wave = 201;

    // Seconds the pose showed and then did not, in turn, as the log of the field has them (the longest stretches cut to 3 s).
    private static readonly (float On, float Off)[] Field =
    [
        (2.062f, 0.204f), (0.400f, 0.186f), (0.728f, 0.153f), (0.633f, 0.408f), (1.528f, 0.064f), (3f, 0.546f), (0.946f, 0.094f),
        (3f, 0.322f), (0.196f, 0.144f), (0.249f, 0.123f), (0.437f, 0.067f), (0.326f, 0.144f), (0.421f, 0.083f), (0.512f, 0.061f),
        (2.223f, 0.052f), (3f, 0.064f), (0.031f, 0.141f), (0.334f, 0.095f), (1.115f, 0.069f), (0.387f, 0.089f), (0.374f, 0.016f),
        (0.789f, 0.126f), (1.500f, 0.128f), (0.190f, 0.117f), (0.261f, 0.099f), (2.921f, 0.138f), (0.352f, 0.130f), (0.488f, 0.107f),
        (0.249f, 0.092f), (1.346f, 0.067f), (1.953f, 0.162f), (1.751f, 0.120f), (0.465f, 0.179f), (0.878f, 0.290f), (0.241f, 0.204f),
        (1.720f, 0.103f), (0.115f, 0.041f), (0.124f, 0.041f), (3f, 0.675f),
    ];

    public static void Run(T t)
    {
        foreach (var fps in new[] { 60, 30, 144 })
            Flicker(t, fps);
        Before(t);
        WaveOnTop(t);
        AnotherLoop(t);
        StandsIn(t);
    }

    private static EmoteSorter Sorter() => EmoteSorter.Sort(
    [
        new EmoteRow(107, string.Empty, 0, [(PoseLoop, "emote/pose03_loop", true), (PoseStart, "emote/pose03_start", false)]),
        new EmoteRow(50, "Sit", 3, [(SitLoop, "emote/sit", true)]),
        new EmoteRow(16, "Wave", 0, [(Wave, "emote/hello", false)]),
    ]);

    private static EmoteBook Book() => EmoteBook.Build(
    [
        new EmoteEntry(107, string.Empty, false, 0, [new EmoteAnimation(PoseLoop, "emote/pose03_loop", true), new EmoteAnimation(PoseStart, "emote/pose03_start", false)]),
        new EmoteEntry(50, "Sit", true, 3, [new EmoteAnimation(SitLoop, "emote/sit", true)]),
        new EmoteEntry(16, "Wave", true, 0, [new EmoteAnimation(Wave, "emote/hello", false)]),
    ]);

    /// <summary> The slots frame by frame: the pattern of the field, then <paramref name="quiet"/> seconds of nothing. </summary>
    private static IEnumerable<ushort> Frames(int fps, float quiet, ushort shown = PoseStart)
    {
        foreach (var (on, off) in Field)
        {
            for (var i = 0; i < (int)MathF.Round(on * fps); i++)
                yield return shown;
            for (var i = 0; i < Math.Max(1, (int)MathF.Round(off * fps)); i++)
                yield return 0;
        }

        for (var i = 0; i < (int)MathF.Round(quiet * fps); i++)
            yield return 0;
    }

    private static void Flicker(T t, int fps)
    {
        var sorter = Sorter();
        var book = Book();
        var hold = new LoopHold();
        var logged = new LoopHold();
        var mirror = new EmoteMirror();
        var dt = 1f / fps;
        var slots = new ushort[4];
        var (plays, stops, logs, frame, lastShown, stoppedAt) = (0, 0, 0, 0, -1, -1);
        var name = string.Empty;
        var patternFrames = 0;
        foreach (var (on, off) in Field)
            patternFrames += (int)MathF.Round(on * fps) + Math.Max(1, (int)MathF.Round(off * fps));

        foreach (var shown in Frames(fps, quiet: 2f))
        {
            slots[0] = shown;
            var raw = sorter.Read(slots);
            if (raw.Kind == EmoteKind.Loop)
                lastShown = frame;

            // The companion that does what the user does.
            if (mirror.Step(book, hold.Step(raw, dt), out var play))
            {
                stops++;
                stoppedAt = frame;
            }

            if (play != null)
                plays++;

            // The log's "plays a looping emote", as the scene tells it.
            var held = logged.Step(raw, dt);
            var now = held.Kind == EmoteKind.Loop ? held.Name : string.Empty;
            if (now != name)
            {
                name = now;
                if (now.Length > 0)
                    logs++;
            }

            frame++;
        }

        t.Check($"held pose, {fps} frames a second: through four minutes' worth of the field's flicker the companion starts the pose once ({plays} times)", plays == 1);
        t.Check($"held pose, {fps} frames a second: and never stops it while the user holds it ({stops} stops in all, the last after the pattern)", stops == 1 && stoppedAt >= patternFrames);
        var after = (stoppedAt - lastShown) / (float)fps;
        t.Check($"held pose, {fps} frames a second: once the user's pose is really over, it stops {after:F2} s later", after >= LoopHold.HoldSeconds - 1.5f / fps && after <= LoopHold.HoldSeconds + 1.5f / fps);
        t.Check($"held pose, {fps} frames a second: the log says the user plays the pose once, not at every return ({logs} times)", logs == 1);
    }

    /// <summary> The same flicker read as it is, as before: the restarts the field showed. </summary>
    private static void Before(T t)
    {
        var sorter = Sorter();
        var book = Book();
        var mirror = new EmoteMirror();
        var slots = new ushort[4];
        var (plays, stops) = (0, 0);
        foreach (var shown in Frames(60, quiet: 0f))
        {
            slots[0] = shown;
            if (mirror.Step(book, sorter.Read(slots), out var play))
                stops++;
            if (play != null)
                plays++;
        }

        t.Check($"held pose: read as it is, the same flicker started the pose {plays} times and stopped it {stops} times, as in the field", plays == Field.Length && stops == Field.Length);
    }

    /// <summary> A wave in the middle of a held pose shows at once, and the pose goes on under it without starting again. </summary>
    private static void WaveOnTop(T t)
    {
        var sorter = Sorter();
        var book = Book();
        var hold = new LoopHold();
        var mirror = new EmoteMirror();
        var slots = new ushort[4];
        var played = new List<string>();
        var stops = 0;
        for (var frame = 0; frame < 60 * 6; frame++)
        {
            // The pose, flickering; a wave from 2 s to 3 s in the second slot.
            slots[0] = frame % 20 < 14 ? PoseStart : (ushort)0;
            slots[1] = frame is >= 120 and < 180 ? Wave : (ushort)0;
            if (mirror.Step(book, hold.Step(sorter.Read(slots), 1f / 60f), out var play))
                stops++;
            if (play is { } emote)
                played.Add(emote.Name);
        }

        t.Check($"held pose: a wave on top shows at once and the pose is not started again after it ({string.Join(", ", played)})",
            played.Count == 2 && played[0] == "Stand pose 4" && played[1] == "Wave" && stops == 0);
    }

    /// <summary> Another loop right after the pose begins at once: holding the pose never delays what comes next. </summary>
    private static void AnotherLoop(T t)
    {
        var sorter = Sorter();
        var book = Book();
        var hold = new LoopHold();
        var mirror = new EmoteMirror();
        var slots = new ushort[4];
        var sitAt = -1;
        for (var frame = 0; frame < 120; frame++)
        {
            slots[0] = frame < 60 ? PoseStart : SitLoop;
            mirror.Step(book, hold.Step(sorter.Read(slots), 1f / 60f), out var play);
            if (play is { Name: "Sit (chair) 1" })
                sitAt = frame;
        }

        t.Check($"held pose: sitting down right after it begins at once (frame {sitAt})", sitAt == 60);
    }

    /// <summary> Standing in the user for a flickering loop (sitting): it steps in once and out once, not at every flicker. </summary>
    private static void StandsIn(T t)
    {
        var sorter = Sorter();
        var book = Book();
        var slots = new ushort[4];
        int Run(bool held)
        {
            var hold = new LoopHold();
            var stand = new StandIn();
            var changes = 0;
            foreach (var shown in Frames(60, quiet: 2f, shown: SitLoop))
            {
                slots[0] = shown;
                var raw = sorter.Read(slots);
                var step = stand.Step(true, true, null, book, held ? hold.Step(raw, 1f / 60f) : raw);
                changes += (step.Began ? 1 : 0) + (step.Ended ? 1 : 0);
            }

            return changes;
        }

        var before = Run(held: false);
        var now = Run(held: true);
        t.Check($"held pose: standing in the user for a flickering loop, it steps in and out once ({now} times; read as it is, {before})", now == 2 && before > 20);
    }
}
