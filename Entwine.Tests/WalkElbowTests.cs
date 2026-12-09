using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

namespace Entwine.Tests;

/// <summary>
/// Walking hand in hand with a companion, a held elbow that has to go round where a shoulder lets it be swings round
/// over several frames, never in one: the companion's 32 walking and drifting scenes (<see cref="ArmScenes.Companions"/>)
/// at 60 and 144 frames a second. The look-ahead a held elbow takes past a narrow stretch of the shoulder
/// (LinkEngine.CrossAhead) is left out walking hand in hand, where it would make the elbow cross 50 to 70 mm in a single
/// frame.
/// Run: Entwine.Tests.exe only walkelbow, or "walkelbow [word] [fps=60,144]" for the scenes one by one.
/// </summary>
internal static class WalkElbowTests
{
    /// <summary>
    /// The most the elbow may move beyond the animation in a sixtieth of a second, less what the two bodies turning and
    /// parting move a held hand (the arm scan's own step, <see cref="ArmScan.Worst.ElbowStep"/>), in millimetres: at 60
    /// and at 144 frames a second. Two frames at 144 make up that sixtieth.
    /// </summary>
    private const float ScanMost60 = 45f, ScanMost144 = 55f;

    /// <summary>
    /// At 144 frames a second, the most the elbow may move beyond the animation in a single frame while both hands of a
    /// pair hold firmly (over half), in millimetres. At 60 a body turning while it holds moves a held arm about as far.
    /// </summary>
    private const float FrameMost144 = 45f;

    /// <summary> A kick: a frame the elbow moves over this many millimetres beyond the animation, and over <see cref="KickTimes"/> times what it moved the frame before. Shown, not held to a limit. </summary>
    private const float KickFrom = 20f, KickTimes = 3f;

    internal sealed record Result(float Fps, float Worst, string Where, int Kicks, float Scan, string ScanWhere, List<(string Scene, float Worst, int Kicks, float Scan)> Scenes);

    public static void Run(T t)
    {
        var at60 = Measure(60f);
        t.Check(N($"walking hand in hand at 60 frames a second, {at60.Scenes.Count} scenes: the elbow moves at most {at60.Scan:F1} mm in a frame beyond the animation and the bodies' turning ({ScanMost60:F0} allowed; {at60.ScanWhere})"),
            at60.Scan <= ScanMost60);

        var at144 = Measure(144f);
        t.Check(N($"walking hand in hand at 144 frames a second, {at144.Scenes.Count} scenes: the elbow moves at most {at144.Worst:F1} mm in one frame beyond the animation ({FrameMost144:F0} allowed; {at144.Where}; {at144.Kicks} kicks)"),
            at144.Worst <= FrameMost144);
        t.Check(N($"walking hand in hand at 144 frames a second: the elbow moves at most {at144.Scan:F1} mm in a sixtieth of a second beyond the animation and the bodies' turning ({ScanMost144:F0} allowed; {at144.ScanWhere})"),
            at144.Scan <= ScanMost144);
    }

    /// <summary> Plays every companion scene at <paramref name="fps"/> and measures each arm's elbow from frame to frame. </summary>
    internal static Result Measure(float fps, string? only = null)
    {
        var scenes = new List<(string, float, int, float)>();
        var (worst, where, kicks) = (0f, "none", 0);
        var (scan, scanWhere) = (0f, "none");
        foreach (var scene in ArmScenes.Companions())
        {
            if (only != null && !scene.Name.Contains(only, StringComparison.OrdinalIgnoreCase))
                continue;

            var last = new Dictionary<string, Vector3>();
            var lastStep = new Dictionary<string, float>();
            var (sceneWorst, sceneKicks) = (0f, 0);
            var w = ArmScan.Play(scene, fps, ArmScenes.Companion, (stage, k, meters) =>
            {
                foreach (var m in meters)
                {
                    var f = m.Frames[^1];
                    var off = f.Elbow - f.ElbowAnim;
                    var firm = f.Weight > 0.5f && m.Frames.Count > 1 && m.Frames[^2].Weight > 0.5f;
                    if (firm && last.TryGetValue(m.Label, out var was))
                    {
                        var step = Vector3.Distance(off, was) * 1000f;
                        if (lastStep.TryGetValue(m.Label, out var before) && step > KickFrom && step > KickTimes * before)
                            sceneKicks++;
                        lastStep[m.Label] = step;
                        if (step > sceneWorst)
                            sceneWorst = step;
                        if (step > worst)
                            (worst, where) = (step, N($"{scene.Name}, arm {m.Label}, frame {k}"));
                    }
                    else
                    {
                        lastStep.Remove(m.Label);
                    }

                    last[m.Label] = off;
                }
            });
            kicks += sceneKicks;
            if (w.ElbowStep > scan)
                (scan, scanWhere) = (w.ElbowStep, scene.Name + ", " + w.StepAt);
            scenes.Add((scene.Name, sceneWorst, sceneKicks, w.ElbowStep));
        }

        return new Result(fps, worst, where, kicks, scan, scanWhere, scenes);
    }

    /// <summary> "walkelbow [word] [fps=60,144]": each scene's biggest one-frame elbow move and kicks. </summary>
    public static void Probe(string? only, float[] rates)
    {
        foreach (var fps in rates)
        {
            var r = Measure(fps, only);
            Console.WriteLine(N($"{fps:F0} fps, {r.Scenes.Count} scenes: elbow at most {r.Worst:F1} mm in a frame ({r.Where}); kicks {r.Kicks}; arm scan step {r.Scan:F1} mm as at 60 ({r.ScanWhere})"));
            foreach (var (scene, w, k, a) in r.Scenes.OrderByDescending(s => s.Worst))
                Console.WriteLine(N($"   {w,6:F1} mm  {k,3} kicks  scan {a,5:F1}  {scene}"));
        }
    }

    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}
