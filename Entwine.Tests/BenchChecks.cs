namespace Entwine.Tests;

/// <summary>
/// Guards for what a frame leaves and what it costs, on the scenes of "Entwine.Tests.exe bench" (see Bench.cs).
///
/// What it leaves: every scene is played for 600 frames, on the checks' own bodies and on bodies with as many bones
/// as in the game and their skin measured, and a sum over every bone of every body after every frame has to be the
/// one in bench-poses.txt.
/// A change to the engine that is meant to change no pose passes as it is. After one that is meant to move bones,
/// look at what moved, then write the file anew: Entwine.Tests.exe bench poses record.
///
/// What it costs: the engine's step allocates nothing while a scene just goes on, so the game never has to stop to
/// tidy up after it. Each scene has a generous limit in bytes a frame; time is not checked here, it depends on what
/// else the computer is doing (the bench prints it).
/// </summary>
internal static class BenchChecks
{
    /// <summary> How many frames a scene's allocations are counted over, after the 600 its bones are summed over. </summary>
    private const int ByteFrames = 300;

    /// <summary>
    /// The most a scene may allocate a frame, in bytes, on average over <see cref="ByteFrames"/> frames. Measured at
    /// the time of writing: 160 in every scene with a character in it (two places in the hand code that walk the
    /// list of characters through its interface, 40 bytes a walk, left as they were while that code was being
    /// rewritten), and a log line now and then on top. Before the rest was looked after, one character alone made
    /// 1,680 bytes a frame and eight made 16,912.
    /// </summary>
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
            // Game-sized bodies without measured skin are left to "bench poses": the small ones go the same ways, and those with skin are as large.
            if (game && !skin)
                continue;

            foreach (var (scene, sum, bytes) in Bench.Sums(game, skin, game ? 0 : ByteFrames))
            {
                var known = recorded.TryGetValue((size, scene), out var was);
                t.Check($"bench scene \"{scene}\", {bodies}: every bone of {Bench.SumFrames} frames as recorded ({sum:x16}{(known && was != sum ? $", recorded {was:x16}; if bones were meant to move: bench poses record" : string.Empty)})",
                    known && was == sum);
                if (!game)
                    t.Check($"bench scene \"{scene}\": a frame allocates {bytes:F0} bytes, at most {BytesMost(scene)}", bytes <= BytesMost(scene));
            }
        }

        // A plug looks closely only at sockets near enough to count; of the far ones it keeps the nearest, for the window to name.
        var (compared, far, differ) = Bench.NearestSockets();
        t.Check($"bench: the nearest socket a plug names for the window, how far, at what angle and the plug's reach are the same as worked out in full for every socket ({compared} compared, {far} of them far out of reach, {differ} differ)",
            differ == 0 && far > 1000 && compared > far);
    }
}
