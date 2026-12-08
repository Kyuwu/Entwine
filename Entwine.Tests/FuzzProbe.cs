using System;
using System.Reflection;

namespace Entwine.Tests;

/// <summary> gh-plan: "fuzzseeds" prints FarSideTests' three-walking-about fuzz per seed (worst wrist step, kick, elbow), to compare builds. </summary>
internal static class FuzzProbe
{
    public static void Run()
    {
        var run = typeof(FarSideTests).GetMethod("FuzzRun", BindingFlags.NonPublic | BindingFlags.Static)!;
        for (var seed = 1; seed <= 12; seed++)
        {
            var result = run.Invoke(null, [seed])!;
            var wrists = result.GetType().GetField("Item1")!.GetValue(result)!;
            var elbows = result.GetType().GetField("Item2")!.GetValue(result)!;
            Console.WriteLine($"seed {seed,2}: wrists {Show(wrists)} | elbows {Show(elbows)}");
        }
    }

    private static string Show(object worst)
    {
        var step = worst.GetType().GetProperty("Step")!.GetValue(worst)!;
        var kick = worst.GetType().GetProperty("Kick")!.GetValue(worst)!;
        float Most(object t) => (float)t.GetType().GetField("Item1")!.GetValue(t)!;
        string Where(object t) => (string)t.GetType().GetField("Item2")!.GetValue(t)!;
        return $"step {Most(step) * 100f:F1} cm {Where(step)}, kick {Most(kick) * 100f:F1} {Where(kick)}";
    }
}
