using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// One hand between two others it could hold, as in the field: the user's right hand held a pair's left hand, the
/// user's own companion stood close with its hand near as well, and the right hand went from one to the other and back
/// five times in under half a second (00:03:26 to 00:03:27: takes, lets go, takes, lets go, takes the other, 13 to 60 ms
/// apart). A hand that holds one keeps it unless the other is clearly better for a moment, and one that let go of one
/// does not take another within <see cref="LinkEngine.SwitchAfter"/>. "switchprobe" on the command line prints the
/// changes of each scene.
/// </summary>
internal static class HandSwitchTests
{
    private const int Right = 0, Left = 1;
    private const float Frame = 1f / 60f;

    public static bool Verbose;

    /// <summary> How far the pair's hand is in a hold at the very edge, in metres: just inside the 20 cm grab distance, where the hold shows about a quarter. </summary>
    private const float EdgeHold = 0.19f;

    public static void Run(T t)
    {
        JustLetGo(t);
        CameCloser(t);
        Flicks(t);
        Steady(t);
        TakesBack(t);
    }

    private static Vector3 RestGrip(FakeCharacter body, string side)
        => body.World((body.Rest($"j_te_{side}").Pos + body.Rest($"j_naka_a_{side}").Pos) * 0.5f);

    /// <summary>
    /// The scene: the user ("Chocola") with the pair ("Emi") on her right, holding right hand to left hand, and her
    /// companion in front of her to that side, its right hand near hers. Each can be put with its hand a given distance
    /// from her right hand, along the way it lies from there.
    /// </summary>
    private sealed class Scene : IDisposable
    {
        public readonly FakeCharacter Chocola = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        public readonly FakeCharacter Emi = FakeCharacter.WithSockets(new Vector3(-0.565f, 0, 0), 0f);
        public readonly FakeCharacter Companion = FakeCharacter.WithSockets(new Vector3(-0.375f, 0, 0.14f), 180f);
        public readonly World World = new() { HandsEnabled = true, PlainHands = true };
        public readonly Member A, E, C;
        private readonly Vector3 grip, emiBase, emiWay, companionBase, companionWay;

        public Scene()
        {
            A = World.Add(Chocola, "Chocola");
            E = World.Add(Emi, "Emi");
            C = World.Add(Companion, "Companion");
            grip = RestGrip(Chocola, "r");
            (emiBase, companionBase) = (RestGrip(Emi, "l"), RestGrip(Companion, "r"));
            emiWay = Vector3.Normalize(emiBase - grip);
            companionWay = Vector3.Normalize(companionBase - grip);
        }

        public void EmiAt(float distance) => Emi.Place(new Vector3(-0.565f, 0, 0) + (grip + emiWay * distance - emiBase), 0f, 1f);

        public void CompanionAt(float distance) => Companion.Place(new Vector3(-0.375f, 0, 0.14f) + (grip + companionWay * distance - companionBase), 180f, 1f);

        public HandState Hand => A.Hands[Right];

        public bool HoldsEmi => ReferenceEquals(Hand.Partner, E.Hands[Left]);

        public bool HoldsCompanion => ReferenceEquals(Hand.Partner, C.Hands[Right]);

        public void Dispose()
        {
            Chocola.Dispose();
            Emi.Dispose();
            Companion.Dispose();
        }
    }

    /// <summary> Runs frames one at a time, noting when the user's right hand took or let go of a hand, in seconds from the start. </summary>
    private static List<(float At, string What)> Play(Scene scene, int frames, Action<int>? each = null)
    {
        var changes = new List<(float, string)>();
        for (var frame = 0; frame < frames; frame++)
        {
            each?.Invoke(frame);
            var before = scene.World.Notes.Count;
            scene.World.Frame(Frame);
            for (var i = before; i < scene.World.Notes.Count; i++)
            {
                var note = scene.World.Notes[i];
                if (note.StartsWith("Chocola \"Right hand\" takes", StringComparison.Ordinal) || note.StartsWith("Chocola \"Right hand\" lets go of", StringComparison.Ordinal))
                    changes.Add(((frame + 1) * Frame, note));
            }
        }

        if (Verbose)
        {
            Console.WriteLine($"  {changes.Count} changes");
            foreach (var (at, what) in changes)
                Console.WriteLine($"    {at:F3} s  {what}");
        }

        return changes;
    }

    /// <summary>
    /// A hold at the very edge (the pair's hand 19 cm away with a grab distance of 20: the hold still shows a little),
    /// with the companion's hand near all along; then the pair's hand is gone. Before, the hand took the companion's in
    /// the very frame it let go of the pair's (as at 00:03:27.105 to .118 in the field, 13 ms); now only a moment later.
    /// These scenes had the pair's hand at 22 cm, where the hold is on but shows nothing: such a hold now gives its hand
    /// to one well within reach after about a second (LinkEngine.NothingAfter; PairRuleTests checks that), so the edge
    /// hold here is one that shows.
    /// </summary>
    private static void JustLetGo(T t)
    {
        if (Verbose)
            Console.WriteLine("just let go:");
        using var scene = new Scene();
        scene.CompanionAt(0.5f);
        scene.World.Run(120);
        t.Check("one hand, two partners: the user's hand holds the pair's", scene.HoldsEmi);
        scene.EmiAt(EdgeHold);
        scene.CompanionAt(0.15f);
        scene.World.Run(60);
        t.Check("one hand, two partners: a hold at its very edge stays the hand's own, with another hand nearer than the edge", scene.HoldsEmi);

        var changes = Play(scene, 90, frame =>
        {
            if (frame == 0)
                scene.EmiAt(1.2f);
        });

        var took = changes.FirstOrDefault(change => change.What.Contains("takes Companion", StringComparison.Ordinal));
        t.Check($"one hand, two partners: the pair's hand gone, the hand takes the companion's ({changes.Count} changes)", took.What != null && scene.HoldsCompanion);
        t.Check($"one hand, two partners: but not within {LinkEngine.SwitchAfter:F1} s of letting go ({(took.What != null ? $"after {took.At:F2} s" : "never")})",
            took.What != null && took.At >= LinkEngine.SwitchAfter);
    }

    /// <summary>
    /// The same edge hold; the companion's hand, near for a while already, comes clearly nearer and stays. Before, the
    /// hand went over in the very frame; now once it has been clearly nearer for a moment.
    /// </summary>
    private static void CameCloser(T t)
    {
        if (Verbose)
            Console.WriteLine("came closer:");
        using var scene = new Scene();
        scene.CompanionAt(0.5f);
        scene.World.Run(120);
        scene.EmiAt(EdgeHold);
        scene.CompanionAt(0.15f);
        scene.World.Run(60);

        var changes = Play(scene, 90, frame =>
        {
            if (frame == 0)
                scene.CompanionAt(0.06f);
        });

        var took = changes.FirstOrDefault(change => change.What.Contains("takes Companion", StringComparison.Ordinal));
        t.Check($"one hand, two partners: a hand that comes clearly nearer and stays is taken ({changes.Count} changes)", took.What != null && scene.HoldsCompanion);
        t.Check($"one hand, two partners: once it has been clearly nearer for {LinkEngine.SwitchAfter:F1} s, not the frame it came ({(took.What != null ? $"after {took.At:F2} s" : "never")})",
            took.What != null && took.At >= LinkEngine.SwitchAfter);
    }

    /// <summary>
    /// The same edge hold; the companion's hand swings clearly nearer for a fifth of a second at a time, again and again,
    /// as an animation swings it. Before, every swing took the hand over; now none does.
    /// </summary>
    private static void Flicks(T t)
    {
        if (Verbose)
            Console.WriteLine("flicks:");
        using var scene = new Scene();
        scene.CompanionAt(0.5f);
        scene.World.Run(120);
        scene.EmiAt(EdgeHold);
        scene.CompanionAt(0.15f);
        scene.World.Run(60);

        var changes = Play(scene, 60 * 4, frame => scene.CompanionAt(frame % 36 < 12 ? 0.06f : 0.15f));
        t.Check($"one hand, two partners: another hand swinging nearer for a fifth of a second at a time does not take the hand over ({changes.Count} changes in 4 s)",
            changes.Count == 0 && scene.HoldsEmi);
    }

    /// <summary> A firm hold, with the companion's hand closer than the pair's all the while: the firm hold stays, as it always did. </summary>
    private static void Steady(T t)
    {
        if (Verbose)
            Console.WriteLine("steady:");
        using var scene = new Scene();
        scene.CompanionAt(0.5f);
        scene.World.Run(120);
        var changes = Play(scene, 60 * 3, frame => scene.CompanionAt(0.04f + 0.03f * MathF.Sin(frame * 0.4f)));
        t.Check($"one hand, two partners: a firm hold is kept whatever hand comes nearer ({changes.Count} changes in 3 s)", changes.Count == 0 && scene.HoldsEmi && scene.Hand.Weight > 0.9f);
        var holds = new[] { scene.A, scene.E, scene.C }.SelectMany(m => m.Hands).Where(h => h.Partner != null).ToArray();
        t.Check("one hand, two partners: every hold stays mutual", holds.All(h => ReferenceEquals(h.Partner!.Partner, h)));
    }

    /// <summary> The same hand back is never held up: a hold broken for a moment by a step is taken up again as before. </summary>
    private static void TakesBack(T t)
    {
        using var scene = new Scene();
        scene.CompanionAt(1.5f);
        scene.World.Run(120);
        scene.EmiAt(0.9f);
        scene.World.Run(60);
        t.Check("one hand, two partners: stepped away, the hand lets go", scene.Hand.Partner == null);
        scene.EmiAt(0.08f);
        scene.World.Run(60);
        t.Check("one hand, two partners: with nobody else near, the same hand is taken back as before", scene.HoldsEmi && scene.Hand.Weight > 0.9f);
    }
}
