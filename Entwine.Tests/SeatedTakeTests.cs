using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Entwine.Tests;

/// <summary>
/// Seated holds taken and let go of again a moment later. The seated body all round the standing one, facing every way,
/// arm hanging or hand on the seat, played at 30, 60 and 144 frames a second for three seconds each. A hold that swings
/// her upper arm up behind her shoulder is let go of about 0.45 s later (the let-go for an arm up behind its shoulder),
/// so such a hold is not begun: the take is played through ahead (LinkEngine.TakeStaysDown), and the elbow gets past a
/// narrow stretch a shoulder does not allow the same way at every frame rate (LinkEngine.CrossAhead). The same scene
/// ends the same way at every frame rate.
/// Run: Entwine.Tests.exe seatdrops [fps=30,60,144] [seconds=4] for the wider sweep, scene by scene.
/// </summary>
internal static class SeatedTakeTests
{
    private static readonly HoldSeatedTests.ArmPose Hanging = new(0f, 5f, 10f, 0f, 0f);
    private static readonly HoldSeatedTests.ArmPose OnTheSeat = new(-10f, 10f, 0f, 0f, -25f);

    /// <summary> What is still allowed: two of the 768 scenes are let go of at one frame rate each, where the hold's own arm comes up behind otherwise than the take played ahead had it. </summary>
    private const int LetGoMost = 1, OtherwiseMost = 2;

    public static void Run(T t)
    {
        float[] rates = [30f, 60f, 144f];
        var runs = rates.Select(fps => HoldSeatedTests.Drops(fps, 3f, [0.35f, 0.5f], [Hanging, OnTheSeat])).ToList();
        for (var r = 0; r < rates.Length; r++)
        {
            var list = runs[r];
            var lets = list.Where(d => d.UpLet).Select(d => d.Name).ToList();
            var raised = list.Sum(d => d.Raised);
            var held = list.Sum(d => d.Held);
            t.Check(N($"seated takes at {rates[r]:F0} frames a second, {list.Count} scenes: {lets.Count} let go of again for an arm up behind the shoulder ({LetGoMost} allowed){(lets.Count > 0 ? ": " + string.Join("; ", lets) : string.Empty)}"),
                lets.Count <= LetGoMost);
            t.Check(N($"seated takes at {rates[r]:F0} frames a second: the held arm up behind the shoulder in {raised} of {held} held frames ({100f * raised / Math.Max(held, 1):F2} %, 1 % allowed), {list.Count(d => d.HeldEnd)} held at the end (135 wanted)"),
                raised * 100 <= held && list.Count(d => d.HeldEnd) >= 135);
        }

        var otherwise = new List<string>();
        for (var i = 0; i < runs[0].Count; i++)
        {
            if (runs.Any(list => list[i].HeldEnd != runs[0][i].HeldEnd))
                otherwise.Add(runs[0][i].Name);
        }

        t.Check(N($"seated takes: {otherwise.Count} scenes end held at one frame rate and free at another ({OtherwiseMost} allowed){(otherwise.Count > 0 ? ": " + string.Join("; ", otherwise) : string.Empty)}"),
            otherwise.Count <= OtherwiseMost);

        // The wanted looks of the seated scenes, at every frame rate: held at the end, never let go of on the way.
        foreach (var c in HoldSeatedTests.Cases.Where(c => c.Taken && c.Drop > 0f))
        {
            var ends = new List<string>();
            var good = true;
            foreach (var fps in rates)
            {
                using var scene = new HoldSeatedTests.Scene(c);
                var lets = 0;
                var was = false;
                for (var frame = 0; frame < (int)(3f * fps); frame++)
                {
                    scene.World.Frame(1f / fps);
                    var now = scene.HandB.Weight > 0.5f;
                    lets += was && !now ? 1 : 0;
                    was = now;
                }

                ends.Add(N($"{fps:F0}: {scene.HandB.Weight:F2}, {lets} let go"));
                good &= scene.HandB.Weight > 0.99f && lets == 0;
            }

            t.Check($"seated takes, {c.Name}: held at 30, 60 and 144 frames a second, never let go of on the way ({string.Join("; ", ends)})", good);
        }
    }

    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}
