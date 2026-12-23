using System;
using System.IO;
using System.Linq;

namespace Entwine.Tests;

/// <summary> The kiss and hands and feet on things with the real bodies of the scenes saved on this computer (Help and fixes, Save this scene), in the animations
/// they were saved in. Made-up bodies hid real faults: flat chests, long arms, straight stances. Where no scene is saved there is nothing to check. </summary>
internal static class RealBodyTests
{
    /// <summary> The scenes saved on this computer, in order; none where there are none. </summary>
    private static string[] Scenes()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "pluginConfigs", "Entwine", "scenes");
        return Directory.Exists(root) ? Directory.GetDirectories(root).Where(d => File.Exists(Path.Combine(d, "scene.json")) && File.Exists(Path.Combine(d, "poses.bin"))).OrderBy(d => d, StringComparer.Ordinal).ToArray() : [];
    }

    /// <summary> Real bodies holding each other from behind, beside each other and face to face: a suite of its own, as it takes as long as all the rest here. </summary>
    public static void RunHolds(T t)
    {
        var scenes = Scenes();
        if (scenes.Length == 0)
        {
            Console.WriteLine("note  real holds: no scene is saved on this computer: nothing is checked");
            return;
        }

        var played = EnteringTests.HoldsPlayed(scenes.Take(2).ToArray(), 7, 6);
        var refused = played.FirstOrDefault(p => p.Ordinary && !p.Held);
        var held = played.Where(p => p.Held).ToList();
        var (palm, shake) = (held.Count > 0 ? held.Average(p => p.Palm) : 9f, held.Count > 0 ? held.Max(p => p.Shake) : 0f);
        t.Check($"real holds: of {played.Count} played {held.Count} came, every one of those who stand as people do for it ({refused?.What ?? "all"}{(refused != null ? $": {refused.Why}" : string.Empty)}); the palms {palm * 100f:F1} cm off the skin on average, "
                + $"a back turned {shake:F0} degrees a second by it at the most, let go and came back {played.Sum(p => p.Flips)} times",
            held.Count >= played.Count / 2 && refused == null && palm < 0.03f && shake < 25f && played.Sum(p => p.Flips) == 0);
    }

    public static void Run(T t)
    {
        var scenes = Scenes();
        if (scenes.Length == 0)
        {
            Console.WriteLine("note  real bodies: no scene is saved on this computer: nothing is checked");
            return;
        }

        // Of all the kisses two real bodies can stand for, the best answer is always taken, and a breath moves it only a little.
        var proof = EnteringTests.KissProven(scenes, 7, 12);
        t.Check($"real bodies: of {proof.Met} kisses that can be stood for the best answer is missed in {proof.Missed}, a breath moves it more than 4 degrees in {proof.Jumped}, the heads leave the lips {proof.HeadsOff * 1000f:F1} mm off at the most",
            proof.Met > 50 && proof.Missed == 0 && proof.Jumped <= proof.Met / 100 && proof.HeadsOff < 0.016f);

        // Walked up to, held and walked off: the lips stay together, nothing turns faster than the saved animation makes it, no kiss goes on and off.
        var kisses = EnteringTests.KissesPlayed(scenes.Take(3).ToArray(), 7, 4);
        var kissed = kisses.Where(k => k.Kissed).ToList();
        var lips = kissed.Count > 0 ? kissed.Max(k => k.LipsWorst) : 0f;
        var shake = kissed.Count > 0 ? kissed.Max(k => k.Shake - k.AnimShake) : 0f;
        var flips = kisses.Max(k => k.Flips);
        var worst = kissed.OrderByDescending(k => k.Shake - k.AnimShake).FirstOrDefault()?.What ?? string.Empty;
        var tall = kisses.Where(k => k.Apart <= 0.28f).ToList();
        var none = tall.FirstOrDefault(k => !k.Kissed);
        t.Check($"real bodies: {tall.Count} of them with the mouths up to 28 cm apart in height all kiss ({(none == null ? "all" : $"not {none.What}: {none.Why}")}), and lips that met part {kissed.Max(k => k.Parted) * 100f:F1} cm at the most before they let go",
            tall.Count >= 4 && none == null && kissed.Count(k => k.Parted >= 0f) >= kissed.Count * 3 / 4 && kissed.Max(k => k.Parted) < 0.02f);
        t.Check($"real bodies: {kissed.Count} of {kisses.Count} kisses came; the lips {lips * 100f:F1} cm apart at the worst, the heads turned {shake:F0} degrees a second faster than the animation at the most ({worst}), let go and came back {flips} times",
            kissed.Count >= kisses.Count / 2 && lips < 0.018f && shake < 70f && flips == 0);

        // Hands and feet on things: every limb the mouse lets on gets there, and is let go of leaving nothing behind.
        var things = EnteringTests.ThingsPlayed(scenes.Take(3).ToArray(), 7, 6).Where(p => p.Allowed).ToList();
        var missing = things.FirstOrDefault(p => p.Held != p.Asked);
        var (off, left, still) = (things.Count > 0 ? things.Max(p => p.Off) : 0f, things.Count > 0 ? things.Max(p => p.Left) : 0f, things.Count > 0 ? things.Max(p => p.Shake) : 0f);
        t.Check($"real bodies: of {things.Count} tries on things every limb got there ({missing?.What ?? "all"}{(missing != null ? $": {missing.Why}" : string.Empty)}); off its place {off * 100f:F1} cm at the most, "
                + $"turning {still:F0} degrees a second once there, {left * 1000f:F1} mm left after letting go",
            things.Count >= 10 && missing == null && off < 0.09f && still < 75f && left < 0.001f);

        // The mouse as it is used, over furniture made up round them: what it takes a limb for is there soon after, goes along with a drag, and nothing lets go.
        var mouse = EnteringTests.PointerRuns(scenes.Take(3).ToArray(), 7, 14).Where(p => p.InReach).ToList();
        var lost = mouse.FirstOrDefault(p => !p.Held || !p.HeldAfter || p.LetGo > 0);
        var feet = mouse.FirstOrDefault(p => p is { Auto: true, Foot: true, High: > 0.42f and < 0.95f } && p.Thing is "bench" or "table" && p.Label is "stands");
        var (far, wander, dive) = (mouse.Max(p => p.Off), mouse.Max(p => p.Wander), mouse.Max(p => p.DiveAfter));
        t.Check($"real bodies: of {mouse.Count} spots the mouse took on made-up furniture every limb was there and stayed through a drag ({(lost == null ? "all" : $"{lost.What}: {lost.Why}")}); {far * 100f:F1} cm off at the most, "
                + $"the pad wandered {wander * 100f:F1} cm with the mouse still, a head dived {dive * 100f:F1} cm too deep after a drag; on a bench or a table a hand went ({feet?.What ?? "always"})",
            mouse.Count >= 60 && lost == null && far < 0.09f && wander < 0.07f && dive < 0.09f && feet == null);
    }
}
