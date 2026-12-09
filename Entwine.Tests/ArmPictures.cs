using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Whole arms and bodies drawn from a few sides, for judging by eye what the arms do in a hold, such as an arm that
/// looks broken: walking hand in hand with a companion of the user's size and a bigger one, face to face with both
/// hands, side by side, seated, and three and four in a ring. "arms-pictures FOLDER WORD" writes
/// FOLDER\arms-NAME-WORD.png.
/// </summary>
internal static class ArmPictures
{
    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    /// <summary> A picture: a scene of the twist scan or of the companion's (by name), the time, a file name, and whether the second body is the user's companion walking hand in hand. </summary>
    private static readonly (string Scene, float At, string File, bool Companion)[] Pictures =
    [
        ("companion walk, starts on the left, companion size 1.00, grab 0.20, phase 1.5", 3.0f, "walk-hand-in-hand", true),
        ("companion walk, starts on the left, companion size 1.33, grab 0.20, phase 1.5", 3.0f, "walk-hand-in-hand-big", true),
        ("companion walk, starts on the left, companion size 1.33, grab 0.20, phase 1.5", 5.4f, "walk-turning-big", true),
        ("companion walk, starts on the right, companion size 1.00, grab 0.20, phase 1.5", 11.2f, "walk-turned-on-the-spot", true),
        ("companion walk, starts on the right, companion size 1.33, grab 0.20, phase 1.5", 9.5f, "standing-hand-in-hand-big", true),
        ("idle, both in both, heights 1.00 and 1.00", 4f, "face-to-face-both", false),
        ("idle, r in l, heights 1.00 and 1.00", 4f, "side-by-side", false),
        ("hold, seated beside her, hand on the seat; steps away and back", 2.9f, "seated-hand-on-seat", false),
        ("hold, seated, the standing one at her front left; steps away and back", 2.9f, "seated-front-left", false),
        ("hold, seated, left hand in left hand; steps away and back", 2.9f, "seated-left-in-left", false),
        ("hold, seated, the standing one in front of her; steps away and back", 2.9f, "seated-in-front", false),
    ];

    /// <summary> A ring of CircleTests (by name), the time, and a file name. </summary>
    private static readonly (string Ring, float At, string File)[] Rings =
    [
        ("3 in a ring r=0.36 grab=wide", 6f, "ring-of-three"),
        ("tri d=0.50 front grab=wide all free", 7f, "ring-of-three-hands-in-front"),
        ("4 in a ring r=0.42 grab=wide", 6f, "ring-of-four"),
    ];

    public static void Draw(string folder, string word)
    {
        Directory.CreateDirectory(folder);
        var rings = CircleTests.Scenes().Concat(CircleTests.Triangles()).ToList();
        foreach (var (name, at, file) in Rings)
        {
            if (rings.FirstOrDefault(r => r.Name == name) is not { } ring)
            {
                Console.WriteLine("no ring " + name);
                continue;
            }

            CircleTests.Shot = (at, Path.Combine(folder, $"arms-{file}-{word}.png"));
            try
            {
                CircleTests.Play(ring);
            }
            finally
            {
                CircleTests.Shot = null;
            }
        }

        var scenes = TwistTests.Scenes().Concat(ArmScenes.Companions()).ToList();
        foreach (var (name, at, file, companion) in Pictures)
        {
            var scene = scenes.FirstOrDefault(s => s.Name == name);
            if (scene == null)
            {
                Console.WriteLine($"no scene \"{name}\"");
                continue;
            }

            using var stage = TwistTests.Build(scene, 60f);
            if (companion)
                ArmScenes.Companion(stage);
            var frames = (int)(at * 60f);
            for (var k = 0; k < frames; k++)
            {
                scene.Move(stage, k / 60f);
                stage.World.Frame(1f / 60f);
            }

            var path = Path.Combine(folder, $"arms-{file}-{word}.png");
            var held = string.Join(", ", stage.A.Hands.Concat(stage.B.Hands).Where(h => h.Partner != null && h.Weight > 0.02f)
                .Select(h => N($"{h.Owner.Label} {(h.IsRight ? "R" : "L")}-{(h.Partner!.IsRight ? "R" : "L")} {h.Weight:F2}")));
            Save(path, stage.One, stage.Two, N($"{file} {word} at {at:F1} s: {(held.Length > 0 ? held : "nothing held")}"));
            Console.WriteLine(N($"{path}: {held}"));
        }
    }

    /// <summary> Both bodies' arms and hands, and their trunks and heads as round pieces, from the front of the first body, from its side and from above. </summary>
    public static void Save(string path, FakeCharacter one, FakeCharacter two, string caption) => Save(path, [one, two], caption);

    /// <summary> The same for any number of bodies, seen from the first one's front, back and side, and from above. </summary>
    public static void Save(string path, IReadOnlyList<FakeCharacter> bodies, string caption)
    {
        var one = bodies[0];
        var hands = new List<HandBody>();
        var solids = new List<HandPicture.Solid>();
        foreach (var body in bodies)
        {
            foreach (var side in new[] { "r", "l" })
                hands.Add(new HandBody(body, side));

            var hips = body.WorldNow("j_kosi");
            var neck = body.WorldNow("j_kubi");
            var head = body.WorldNow("j_kao");
            var width = Vector3.Distance(body.WorldNow("j_ude_a_r"), body.WorldNow("j_ude_a_l"));
            solids.Add(new HandPicture.Solid(hips, neck, width * 0.36f, width * 0.36f));
            solids.Add(new HandPicture.Solid(body.WorldNow("j_ude_a_r"), body.WorldNow("j_ude_a_l"), width * 0.12f, width * 0.12f));
            solids.Add(new HandPicture.Solid(head, head + (head - neck) * 1.2f, width * 0.3f, width * 0.3f));
        }

        // From in front of the first body, from its right side, and from above; the first body faces its own +Z turned by its yaw.
        var front = Vector3.Cross(Vector3.UnitY, one.WorldNow("j_ude_a_r") - one.WorldNow("j_ude_a_l"));
        front.Y = 0f;
        front = front.LengthSquared() > 1e-6f ? Vector3.Normalize(front) : Vector3.UnitZ;
        var right = Vector3.Cross(Vector3.UnitY, front);
        var views = new[]
        {
            new HandPicture.View(-front, Vector3.UnitY, "FRONT"),
            new HandPicture.View(front, Vector3.UnitY, "BACK"),
            new HandPicture.View(right, Vector3.UnitY, "SIDE"),
            new HandPicture.View(-Vector3.UnitY, front, "ABOVE"),
        };
        HandPicture.Save(path, hands, caption, 300, views, solids);
    }
}
