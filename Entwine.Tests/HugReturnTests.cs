using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using static Entwine.Tests.SceneKit;

namespace Entwine.Tests;

/// <summary>
/// Hugging, the other is not drawn for a moment (the game redraws her, as sync plugins make it do for a new glamour)
/// and is drawn again somewhere else: a step aside, beside him, behind him, turned, far off. His arms and his upper
/// body go over to where she is now at a body's own pace, or, when the stance she comes back in ends the hug, come
/// away from where they waited; nothing swings round or flings out in one frame. From the second review.
/// </summary>
internal static class HugReturnTests
{
    public static void Run(T t)
    {
        foreach (var where in new[] { "aside15", "aside25", "back20", "turn45", "turn90", "turned", "beside", "behind", "far" })
        {
            foreach (var away in new[] { 6, 40 })
                DrawnAgainElsewhere(t, where, away);
        }

        StanceEndsHug(t);
    }

    private static void PlaceAgain(FakeCharacter two, string where)
    {
        switch (where)
        {
            case "far": two.Place(new Vector3(0.3f, 0f, 1.6f), 180f, 0.94f); break;
            case "beside": two.Place(new Vector3(0.55f, 0f, 0.0f), 270f, 0.94f); break;
            case "turned": two.Place(new Vector3(0f, 0f, 0.40f), 0f, 0.94f); break;
            case "behind": two.Place(new Vector3(0f, 0f, -0.45f), 0f, 0.94f); break;
            case "aside15": two.Place(new Vector3(0.15f, 0f, 0.40f), 180f, 0.94f); break;
            case "aside25": two.Place(new Vector3(0.25f, 0f, 0.40f), 180f, 0.94f); break;
            case "back20": two.Place(new Vector3(0f, 0f, 0.60f), 180f, 0.94f); break;
            case "turn90": two.Place(new Vector3(0f, 0f, 0.40f), 270f, 0.94f); break;
            case "turn45": two.Place(new Vector3(0f, 0f, 0.40f), 225f, 0.94f); break;
        }
    }

    /// <summary>
    /// A hug in full; she is not drawn for <paramref name="away"/> frames and comes back as <paramref name="where"/>
    /// says. No bone of his upper body, face included, moves more than 5 cm in a frame, and none changes its step by
    /// more than 3 cm from one frame to the next (before, the lean swung his face 7 to 24 cm in one frame, and the arms
    /// went a fifth of the way to her each frame however far she was).
    /// </summary>
    private static void DrawnAgainElsewhere(T t, string where, int away)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
        var (world, a, b) = FieldScene(one, two);
        world.Run(240);
        var hugged = a.HugWeight > 0.99f && b.HugWeight > 0.99f;
        var his = new Jumps(one, UpperBody);
        his.Sample();
        var from = world.Notes.Count;
        for (var k = 0; k < 180; k++)
        {
            if (k == 10)
            {
                world.Away.Add(two);
                PlaceAgain(two, where);
            }

            if (k == 10 + away)
                world.Away.Remove(two);
            world.Frame();
            his.Sample();
        }

        var (name, most, at) = his.Max();
        var (kickName, kick, kickAt) = his.MaxKick();
        var ends = Count(world, "Chocola lets go of the hug", from);
        t.Check($"hug return: she is not drawn for {away} frames and is drawn again {where}: nothing of his jumps ({name} {most * 100f:F1} cm a frame at most, at {at}; kick {kickName} {kick * 100f:F1} at {kickAt}; {ends} ends)",
            hugged && most < 0.05f && kick < 0.03f);
    }

    /// <summary>
    /// Drawn again far off, which ends the hug at once: his arms do not go out toward her at all, they come away from
    /// where they waited, at the hug's own pace, and his body is left as the animation has it.
    /// </summary>
    private static void StanceEndsHug(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f, 0.94f);
        var (world, a, _) = FieldScene(one, two);
        world.Run(240);
        world.Frame();
        var waited = (one.WorldNow("j_te_r"), one.WorldNow("j_te_l"));
        world.Away.Add(two);
        two.Place(new Vector3(0.3f, 0f, 1.6f), 180f, 0.94f);
        world.Run(6);
        world.Away.Remove(two);

        // How far toward her the hands ever go beyond where they waited, and the hug fading as it ends.
        var toward = 0f;
        var her = new Vector3(0.3f, 1.1f, 1.6f);
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            if (a.HugPartner != null)
            {
                var r = one.WorldNow("j_te_r");
                var l = one.WorldNow("j_te_l");
                toward = MathF.Max(toward, MathF.Max(Vector3.Distance(waited.Item1, her) - Vector3.Distance(r, her), Vector3.Distance(waited.Item2, her) - Vector3.Distance(l, her)));
            }
        }

        t.Check($"hug return: drawn again far off, the hug ends and his hands come away from where they waited, not out toward her ({toward * 100f:F1} cm closer to her at most), his body back as the animation has it",
            toward < 0.03f && a.HugPartner == null && one.PoseIsUntouched(out _));
    }
}
