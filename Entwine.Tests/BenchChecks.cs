namespace Entwine.Tests;

/// <summary> Guards for what a frame leaves and what it costs, on the scenes of "Entwine.Tests.exe bench" (see Bench.cs). </summary>
internal static class BenchChecks
{
    /// <summary> How many frames a scene's allocations are counted over, after the 600 its bones are summed over. </summary>
    private const int ByteFrames = 300;

    /// <summary> The most a scene may allocate a frame, in bytes, on average over <see cref="ByteFrames"/> frames. </summary>
    private static int BytesMost(string scene) => scene switch
    {
        "off" or "empty" => 0,
        "act-hold" or "act-pet" => 1024,
        _ => 512,
    };

    public static void Run(T t)
    {
        var recorded = Bench.Recorded();
        t.Check("bench: the recorded sums are there (bench-poses.txt beside the checks' sources)", recorded.Count > 0);
        foreach (var (size, bodies, game, skin) in Bench.Sizes)
        {
            if (game && !skin)
                continue;

            foreach (var (scene, sum, bytes, missing) in Bench.Sums(game, skin, game ? 0 : ByteFrames))
            {
                var known = recorded.TryGetValue((size, scene), out var was);
                t.Check($"bench scene \"{scene}\", {bodies}: every bone of {Bench.SumFrames} frames as recorded ({sum:x16}{(known && was != sum ? $", recorded {was:x16}; if bones were meant to move: bench poses record" : string.Empty)})",
                    known && was == sum);
                if (missing != null)
                    t.Check($"bench scene \"{scene}\", {bodies}: what it is about is going on ({missing})", false);
                if (!game)
                    t.Check($"bench scene \"{scene}\": a frame allocates {bytes:F0} bytes, at most {BytesMost(scene)}", bytes <= BytesMost(scene));
            }
        }

        var (compared, far, differ) = Bench.NearestSockets();
        t.Check($"bench: the nearest socket a plug names for the window, how far, at what angle and the plug's reach are the same as worked out in full for every socket ({compared} compared, {far} of them far out of reach, {differ} differ)",
            differ == 0 && far > 1000 && compared > far);
    }
}
