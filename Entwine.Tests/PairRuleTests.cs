using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// How hands are paired, beyond two bodies: a rest after wrists that would have to turn too far keeps only that pair
/// apart; a hold that shows nothing gives its hand to one well within reach; the log says why two hands close together
/// do not hold; and three or four people have their pairs chosen together, so a ring closes and nobody holds both hands
/// of one while a third stands by, whatever order the bodies come in. "pairrules" on the command line runs only these.
/// </summary>
internal static class PairRuleTests
{
    private const float Frame = 1f / 60f;

    public static void Run(T t)
    {
        WristRestIsThePairs(t);
        WristsThatDoNotReach(t);
        NothingGivesWay(t);
        SaysWhyNot(t);
        RingOfThree(t);
        RingOfFour(t);
        NotAcrossTheRing(t);
        AnyOrder(t);
        BigGroups(t);
    }

    private static string N(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private static Vector3 RestGrip(FakeCharacter body, string side)
        => body.World((body.Rest($"j_te_{side}").Pos + body.Rest($"j_naka_a_{side}").Pos) * 0.5f);

    /// <summary>
    /// One walks round the other holding hands until the wrists would have to turn too far, and the hold lets go. That
    /// rest is the pair's: a third hand within reach of the hand that let go is taken about as soon as the hand is
    /// back, rather than either hand taking nobody at all for 1.5 s. And the two take each other again only when a new
    /// hold would not have a wrist as far round again.
    /// </summary>
    private static void WristRestIsThePairs(T t)
    {
        var scene = TwistTests.Scenes().First(s => s.Name == "walking round, r in l, 45 cm, facing along, one way");
        foreach (var withThird in new[] { true, false })
        {
            using var stage = TwistTests.Build(scene, 60f);
            using var third = FakeCharacter.WithSockets(new Vector3(-3f, 0f, 0f), 0f);
            Member? c = null;
            if (withThird)
            {
                // Beside the first body, on its right: its left hand hangs 10 cm from that body's right hand.
                third.Place(new Vector3(-3f, 0f, 0f) + (RestGrip(stage.One, "r") + new Vector3(-0.10f, 0f, 0f) - RestGrip(third, "l")), 0f, 1f);
                c = stage.World.Add(third, "Third");
                c.Setup.Hugs = false;
                foreach (var hand in c.Setup.Hands!)
                    hand.Enabled = false;
            }

            var seen = 0;
            var (rested, took, restedThird, takesAgain, wrungAgain) = (-1, -1, false, 0, 0);
            var lastTake = -1000;
            var frames = (int)(scene.Seconds * 60f);
            for (var k = 0; k < frames; k++)
            {
                scene.Move(stage, k / 60f);
                stage.World.Frame(Frame);
                for (; seen < stage.World.Notes.Count; seen++)
                {
                    var note = stage.World.Notes[seen];
                    if (note.Contains("would have to turn too far", StringComparison.Ordinal))
                    {
                        if (rested < 0)
                        {
                            rested = k;
                            if (c != null)
                            {
                                c.Setup.Hands!.First(h => h.End == "j_te_l").Enabled = true;
                                var one = stage.A.Hands.First(h => h.IsRight);
                                restedThird = stage.World.Engine.TooFar(one, stage.B.Hands.First(h => !h.IsRight)) && !stage.World.Engine.TooFar(one, c.Hands.First(h => !h.IsRight));
                            }
                        }

                        if (k - lastTake < 60)
                            wrungAgain++;
                    }
                    else if (note.StartsWith("One \"Right hand\" takes Third", StringComparison.Ordinal) && took < 0)
                    {
                        took = k;
                    }
                    else if (note.StartsWith("One \"Right hand\" takes Two", StringComparison.Ordinal) && rested >= 0)
                    {
                        takesAgain++;
                        lastTake = k;
                    }
                }
            }

            if (withThird)
            {
                t.Check("pair rules: wrists that would turn too far rest that pair, not the hand (the rest is on the two, and not on a third hand)", rested >= 0 && restedThird);
                t.Check(N($"pair rules: a third hand within reach is taken {(took - rested) / 60f:F2} s after the wrists let go (under 1.2 s, not 1.5 s of rest and then the usual wait)"),
                    rested >= 0 && took > rested && (took - rested) / 60f < 1.2f);
            }
            else
            {
                t.Check(N($"pair rules: after the wrists let go, the two take each other again {takesAgain} times in {scene.Seconds:F0} s, and are never let go for the wrists within a second of that ({wrungAgain} times)"),
                    rested >= 0 && wrungAgain == 0);
            }
        }
    }

    /// <summary>
    /// A hold is not begun where a wrist would have to turn further than a wrist goes (LinkEngine.WristsFit): the pair
    /// is not on offer at all, so the log says why, nothing is taken and let go of meanwhile, and a hand that has
    /// another hand to hold takes that one and keeps it. The scene: face to face, a taller one's right hand and a
    /// shorter one's left, which reach each other only once the arms have swayed round (about 5 s in).
    /// </summary>
    private static void WristsThatDoNotReach(T t)
    {
        var scene = TwistTests.Scenes().Where(s => s.Name == "idle, r in l, heights 1.10 and 0.85").ElementAt(1);
        foreach (var withThird in new[] { false, true })
        {
            using var stage = TwistTests.Build(scene, 60f);
            using var third = FakeCharacter.WithSockets(new Vector3(-3f, 0f, 0f), 0f);
            if (withThird)
            {
                // Beside the first body, on its right: its left hand hangs 10 cm from that body's right hand.
                scene.Move(stage, 0f);
                third.Place(new Vector3(-3f, 0f, 0f) + (RestGrip(stage.One, "r") + new Vector3(-0.10f, 0f, 0f) - RestGrip(third, "l")), 0f, 1f);
                var c = stage.World.Add(third, "Third");
                c.Setup.Hugs = false;
                foreach (var hand in c.Setup.Hands!)
                    hand.Enabled = hand.End == "j_te_l";
            }

            var (said, saidAt, tookTwo, tookThird, takes, letGoes) = (0, -1f, -1f, -1f, 0, 0);
            var seen = 0;
            var frames = (int)(scene.Seconds * 60f);
            for (var k = 0; k < frames; k++)
            {
                scene.Move(stage, k / 60f);
                stage.World.Frame(Frame);
                for (; seen < stage.World.Notes.Count; seen++)
                {
                    var note = stage.World.Notes[seen];
                    var now = (k + 1) * Frame;
                    if (note.Contains("does not take", StringComparison.Ordinal) && note.EndsWith(": their wrists would have to turn too far", StringComparison.Ordinal))
                    {
                        said++;
                        if (saidAt < 0f)
                            saidAt = now;
                    }
                    else if (note.StartsWith("One \"Right hand\" takes Two", StringComparison.Ordinal))
                    {
                        takes++;
                        if (tookTwo < 0f)
                            tookTwo = now;
                    }
                    else if (note.StartsWith("One \"Right hand\" takes Third", StringComparison.Ordinal))
                    {
                        takes++;
                        if (tookThird < 0f)
                            tookThird = now;
                    }
                    else if (note.StartsWith("One \"Right hand\" lets go", StringComparison.Ordinal))
                    {
                        letGoes++;
                    }
                }
            }

            if (Environment.GetEnvironmentVariable("PAIRRULES_NOTES") != null)
                Console.WriteLine("  " + string.Join(" | ", stage.World.Notes.Where(n => n.Contains("hand", StringComparison.Ordinal) && !n.Contains("found", StringComparison.Ordinal))));
            if (!withThird)
            {
                t.Check(N($"pair rules: a hold a wrist does not reach is not begun, and the log says why ({said} times in {scene.Seconds:F0} s, first after {saidAt:F1} s; the hold begins after {tookTwo:F1} s, once the wrists reach)"),
                    said is >= 1 and <= 2 && saidAt is >= 1f and < 2f && tookTwo > saidAt);
                t.Check(N($"pair rules: and nothing is taken and let go of meanwhile ({takes} takes, {letGoes} lets go)"), takes == 1 && letGoes == 0);
            }
            else
            {
                t.Check(N($"pair rules: with another hand to hold beside it, the hand takes that one instead (after {tookThird:F2} s) and keeps it ({takes} takes, {letGoes} lets go in {scene.Seconds:F0} s)"),
                    tookThird is > 0f and < 1f && tookTwo < 0f && takes == 1 && letGoes == 0);
            }
        }
    }

    /// <summary> Three bodies as in HandSwitchTests: the user, a pair on her right holding right hand in left hand, and a companion in front with its right hand near hers. </summary>
    private sealed class Three : IDisposable
    {
        public readonly FakeCharacter Aria = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        public readonly FakeCharacter Brio = FakeCharacter.WithSockets(new Vector3(-0.565f, 0, 0), 0f);
        public readonly FakeCharacter Companion = FakeCharacter.WithSockets(new Vector3(-0.375f, 0, 0.14f), 180f);
        public readonly World World = new() { HandsEnabled = true, PlainHands = true };
        public readonly Member A, B, C;
        private readonly Vector3 grip, brioBase, brioWay, companionBase, companionWay;

        public Three()
        {
            A = World.Add(Aria, "Aria Vale");
            B = World.Add(Brio, "Brio Two");
            C = World.Add(Companion, "Companion");
            grip = RestGrip(Aria, "r");
            (brioBase, companionBase) = (RestGrip(Brio, "l"), RestGrip(Companion, "r"));
            brioWay = Vector3.Normalize(brioBase - grip);
            companionWay = Vector3.Normalize(companionBase - grip);
        }

        public void BrioAt(float distance) => Brio.Place(new Vector3(-0.565f, 0, 0) + (grip + brioWay * distance - brioBase), 0f, 1f);

        public void CompanionAt(float distance) => Companion.Place(new Vector3(-0.375f, 0, 0.14f) + (grip + companionWay * distance - companionBase), 180f, 1f);

        public HandState Hand => A.Hands[0];

        public bool HoldsBrio => ReferenceEquals(Hand.Partner, B.Hands[1]);

        public bool HoldsCompanion => ReferenceEquals(Hand.Partner, C.Hands[0]);

        public void Dispose()
        {
            Aria.Dispose();
            Brio.Dispose();
            Companion.Dispose();
        }
    }

    /// <summary>
    /// A hold whose hands have drifted past the grab distance shows nothing, and does not keep both hands from anybody
    /// who does not come closer than half as far: a hand well within reach gets the hand after about a second; a
    /// hold that still shows a little keeps it, and so does one at nothing from a hand that is itself barely in reach.
    /// </summary>
    private static void NothingGivesWay(T t)
    {
        float Changed(float brio, float companion, out bool toCompanion)
        {
            using var scene = new Three();

            // Only the three hands in question: the user's right, the pair's left, the companion's right.
            scene.A.Setup.Hands!.First(h => h.End == "j_te_l").Enabled = false;
            scene.B.Setup.Hands!.First(h => h.End == "j_te_r").Enabled = false;
            scene.C.Setup.Hands!.First(h => h.End == "j_te_l").Enabled = false;
            scene.CompanionAt(0.5f);
            scene.World.Run(120);
            scene.BrioAt(brio);
            scene.CompanionAt(companion);
            var at = -1f;
            for (var frame = 0; frame < 300; frame++)
            {
                scene.World.Frame(Frame);
                if (at < 0f && !scene.HoldsBrio)
                    at = (frame + 1) * Frame;
            }

            toCompanion = scene.HoldsCompanion;
            if (Environment.GetEnvironmentVariable("PAIRRULES_NOTES") != null)
                Console.WriteLine($"  brio {brio} companion {companion}: " + string.Join(" | ", scene.World.Notes.Where(n => n.Contains("hand", StringComparison.Ordinal) && !n.Contains("found", StringComparison.Ordinal))));
            return at;
        }

        // 22 cm with a 20 cm grab distance: the hold is on and shows nothing. 13 cm is well within reach, further than half as far.
        var nothing = Changed(0.22f, 0.13f, out var went);
        t.Check(N($"pair rules: a hold that shows nothing gives its hand to one well within reach (after {nothing:F2} s; between 1 and 2 s)"), went && nothing is > 1f and < 2f);

        var shows = Changed(0.19f, 0.13f, out var stayed);
        t.Check(N($"pair rules: a hold that still shows a little keeps its hand from the same one ({(shows < 0f ? "all 5 s" : N($"let go after {shows:F2} s"))})"), shows < 0f && !stayed);

        var edge = Changed(0.22f, 0.18f, out var hopped);
        t.Check(N($"pair rules: and a hold at nothing keeps it from a hand that is itself at the edge of reach ({(edge < 0f ? "all 5 s" : N($"let go after {edge:F2} s"))})"), edge < 0f && !hopped);
    }

    /// <summary>
    /// Two face to face, 30 cm apart, with only their right hands on and a grab distance of 60 cm: right in right is not
    /// a pair there (see LinkEngine.Paired), so the hands hang within reach and do not hold. The log says so once, a
    /// second after, and not again for a while.
    /// </summary>
    private static void SaysWhyNot(T t)
    {
        using var one = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.30f), 180f);
        var world = new World { HandsEnabled = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        foreach (var member in new[] { a, b })
        {
            member.Setup.Hugs = false;
            foreach (var hand in member.Setup.Hands!)
            {
                hand.Enabled = hand.End == "j_te_r";
                hand.GrabDistance = 0.6f;
            }
        }

        var said = new List<(float At, string Note)>();
        var seen = 0;
        for (var frame = 0; frame < 60 * 12; frame++)
        {
            world.Frame(Frame);
            for (; seen < world.Notes.Count; seen++)
            {
                if (world.Notes[seen].Contains("does not take", StringComparison.Ordinal))
                    said.Add(((frame + 1) * Frame, world.Notes[seen]));
            }
        }

        t.Check(N($"pair rules: two hands that stay within reach and do not hold get one line in the log saying why ({said.Count} in 12 s{(said.Count > 0 ? N($", after {said[0].At:F1} s: {said[0].Note}") : string.Empty)})"),
            said.Count == 1 && said[0].At is >= 1f and < 2f && said[0].Note.EndsWith(": not the two hands to hold as they stand", StringComparison.Ordinal)
            && said[0].Note.Contains("One \"Right hand\"", StringComparison.Ordinal) && said[0].Note.Contains("Two \"Right hand\"", StringComparison.Ordinal));
        t.Check("pair rules: and nothing is held meanwhile", a.Hands.All(h => h.Partner == null) && b.Hands.All(h => h.Partner == null));
    }

    /// <summary> Two face to face 40 cm apart and a third at the side, as in CircleTests.Triangles, calm: everybody's grab distance 40 cm, hands hanging. </summary>
    private static CircleTests.Ring CalmTriangle(string name, bool walksIn, float seconds = 30f)
    {
        (Vector3, float) Place(int k, float s) => k switch
        {
            0 => (Vector3.Zero, 0f),
            1 => (new Vector3(0f, 0f, 0.40f), 180f),
            _ => (new Vector3(walksIn ? 0.42f + (1.6f - 0.42f) * (1f - Math.Clamp((s - 4f) / 2f, 0f, 1f)) : 0.42f, 0f, 0.20f), -90f),
        };

        return new CircleTests.Ring(name, 3, 0f, "wide", seconds) { Placement = Place, Emoter = -1 };
    }

    /// <summary>
    /// Three in that stance. All there from the start: the ring closes with three right-in-left pairs, nobody
    /// changing hands. The third walking in to two who hold both of each other's hands: they change over to it once,
    /// and stay.
    /// </summary>
    private static void RingOfThree(T t)
    {
        var there = CircleTests.Play(CalmTriangle("pair rules: three there from the start", walksIn: false));
        t.Check(N($"pair rules: three in a triangle hold as a ring of three right-in-left pairs ({there.RingClosedShare * 100f:F0} % of the second half, {there.UnnaturalPairSeconds:F1} pair-s of other holds, {there.Swaps} hands changed partners)"),
            there.RingClosedShare > 0.8f && there.UnnaturalPairSeconds < 0.5f && there.Swaps == 0);

        var walks = CircleTests.Play(CalmTriangle("pair rules: the third walks in", walksIn: true));
        t.Check(N($"pair rules: a third walking in to two who hold both hands: the ring closes ({walks.RingClosedShare * 100f:F0} % of the second half, closed at the end: {walks.RingClosedAtEnd})"),
            walks.RingClosedShare > 0.8f && walks.RingClosedAtEnd);
        t.Check(N($"pair rules: with one change of hands, said once in the log: the two let go, come back and take the third's ({walks.Swaps} hands changed partners, {walks.Changes} changes said, {walks.Takes} takes and {walks.LetGoes} lets go in all, a hand turning {walks.MostTravel:F0} degrees within a second at most)"),
            walks.Swaps == 2 && walks.Changes == 1 && walks.Takes == 4 && walks.LetGoes == 1 && walks.MostTravel < 200f);
    }

    /// <summary> Four in a ring 42 cm from its middle, hands in front, everybody's grab distance 40 cm; the two across from each other (the first and third) have their hands on from the start, the other two after 3 s. </summary>
    private static CircleTests.Ring Four()
        => new("pair rules: four in a ring, two across first", 4, 0.42f, "wide", 30f) { Emoter = -1, Front = true, FreeAt = [0f, 0f, 3f, 3f, 0f, 0f, 3f, 3f] };

    /// <summary>
    /// Four in a ring with their hands in front. The two across from each other are there first and hold both of each
    /// other's hands; when the other two join, everybody changes over once to the neighbours' hands and the ring of four
    /// closes. (Hands hanging, across is out of reach and the ring forms by itself.)
    /// </summary>
    private static void RingOfFour(T t)
    {
        var four = CircleTests.Play(Four());
        t.Check(N($"pair rules: four in a ring, the two across holding first: the ring of four closes ({four.RingClosedShare * 100f:F0} % of the second half, {four.AcrossPairSeconds:F1} pair-s held across before it), with one change of hands ({four.Changes} said, {four.Swaps} hands changed partners)"),
            four.RingClosedShare > 0.9f && four.RingClosedAtEnd && four.Changes == 1 && four.Swaps == 8 && four.AcrossPairSeconds < 15f);
    }

    /// <summary>
    /// A ring drawn from a seed, the seeds kept as they are: each body at its own angle, distance and
    /// turn, swaying, hands switched on one by one in the first six seconds, everybody's grab distance the same.
    /// </summary>
    private static CircleTests.Ring Drawn(string name, int seed, float radius, float grab, bool front, bool four)
    {
        var rng = new Random(seed);
        int n;
        float[] free;
        float[] angles, radii, yaws;
        var emoter = -1;
        var seconds = 30f;
        if (four)
        {
            n = 4;
            angles = Enumerable.Range(0, 4).Select(k => 90f * k + 16f * (rng.NextSingle() - 0.5f)).ToArray();
            radii = Enumerable.Range(0, 4).Select(_ => radius + 0.05f * (rng.NextSingle() - 0.5f)).ToArray();
            yaws = Enumerable.Range(0, 4).Select(_ => 40f * (rng.NextSingle() - 0.5f)).ToArray();
            free = Enumerable.Range(0, 8).Select(_ => 5f * rng.NextSingle()).ToArray();
            seconds = 40f;
        }
        else
        {
            n = rng.Next(2) == 0 ? 3 : 4;
            var r = radius = n == 3 ? 0.28f + 0.14f * rng.NextSingle() : 0.36f + 0.14f * rng.NextSingle();
            grab = new[] { 0.2f, 0.3f, 0.4f }[rng.Next(3)];
            angles = Enumerable.Range(0, n).Select(k => 360f * k / n + 20f * (rng.NextSingle() - 0.5f)).ToArray();
            radii = Enumerable.Range(0, n).Select(_ => r + 0.06f * (rng.NextSingle() - 0.5f)).ToArray();
            yaws = Enumerable.Range(0, n).Select(_ => 60f * (rng.NextSingle() - 0.5f)).ToArray();
            free = Enumerable.Range(0, 2 * n).Select(_ => 6f * rng.NextSingle()).ToArray();
            front = rng.Next(2) == 0;
            emoter = rng.Next(2) == 0 ? rng.Next(n) : -1;
        }

        (Vector3, float) Place(int k, float s)
        {
            var angle = angles[k] + 2f * MathF.Sin(s * (0.37f + 0.11f * k) + k);
            var rad = angle * MathF.PI / 180f;
            return (new Vector3(MathF.Sin(rad), 0f, MathF.Cos(rad)) * radii[k], angle + 180f + yaws[k]);
        }

        return new CircleTests.Ring(name, n, radius, grab.ToString("F2", CultureInfo.InvariantCulture), seconds)
        {
            Placement = Place, FreeAt = free, Front = front, Emoter = emoter, StepJitter = 0.02f,
        };
    }

    /// <summary>
    /// In a ring of four with hands in front, three neighbour pairs hold and the fourth comes and goes at the edge of
    /// reach; once it shows nothing, the four pairs straight across the ring could outnumber the three, and everybody
    /// would let go and take both hands of the one opposite, arms crossing in the middle. In another ring two neighbour
    /// pairs could give way to four pairs across. A pair straight across a ring counts for half a neighbour's when sets
    /// are compared, and one the wrong way round for nothing.
    /// </summary>
    private static void NotAcrossTheRing(T t)
    {
        var pumping = CircleTests.Play(Drawn("pair rules: a ring of four, one neighbour pair at the edge of reach", 519, 0f, 0f, false, four: false));
        t.Check(N($"pair rules: a ring of four whose fourth neighbour pair keeps coming and going does not change over to holds across the ring ({pumping.AcrossPairSeconds:F1} pair-s across, {pumping.Changes} changes, {pumping.Swaps} hands changed partners)"),
            pumping.AcrossPairSeconds < 0.5f && pumping.Changes == 0 && pumping.Swaps == 0);

        var small = CircleTests.Play(Drawn("pair rules: a small ring of four, hands in front", 916, 0.37f, 0.30f, true, four: true));
        t.Check(N($"pair rules: a small ring of four with hands in front does not end up holding across it ({small.AcrossPairSeconds:F1} pair-s across of {small.Seconds:F0} s, at most 20)"),
            small.AcrossPairSeconds <= 20f);
    }

    /// <summary>
    /// The pairs of a group are chosen together. Trying every set, twelve or sixteen standing close in a ring would
    /// have it look at up to 160,000 sets in a frame (4 to 15 ms a frame on average, 41 at the worst); it looks at no
    /// more than
    /// <see cref="LinkEngine.MatchLooks"/> a group. Sixteen in a ring 30 cm apart,
    /// grab distance 20 cm: well under the time of a frame.
    /// </summary>
    private static void BigGroups(T t)
    {
        const int n = 16;
        var world = new World { HandsEnabled = true };
        var bodies = new List<FakeCharacter>();
        var arms = new List<(int Body, string Side, ArmMover Arm)>();
        try
        {
            for (var k = 0; k < n; k++)
            {
                var body = FakeCharacter.WithSockets(new Vector3(0f, 0f, 5f + k), 0f);
                bodies.Add(body);
                foreach (var hand in world.Add(body, $"Body{k}").Setup.Hands!)
                    hand.GrabDistance = 0.2f;
                arms.Add((k, "r", new ArmMover(body, "r")));
                arms.Add((k, "l", new ArmMover(body, "l")));
            }

            var radius = 0.30f / (2f * MathF.Sin(MathF.PI / n));
            var watch = new System.Diagnostics.Stopwatch();
            var times = new List<double>();
            var mostLooks = 0;
            for (var f = 0; f < 600; f++)
            {
                var s = f / 60f;
                for (var k = 0; k < n; k++)
                {
                    var angle = 360f * k / n + 2f * MathF.Sin(s * (0.37f + 0.11f * k) + k);
                    var rad = angle * MathF.PI / 180f;
                    bodies[k].Place(new Vector3(MathF.Sin(rad), 0f, MathF.Cos(rad)) * (radius + 0.03f * MathF.Sin(s * (0.9f + 0.23f * k) + 2f * k)), angle + 180f + 6f * MathF.Sin(s * (1.3f + 0.17f * k) + 0.7f * k), 1f);
                }

                // Hands in front by the belly, swaying.
                foreach (var (k, side, arm) in arms)
                {
                    var phase = side == "r" ? 0f : MathF.PI;
                    arm.Pose(20f + 3f * MathF.Sin(s * 1.3f + k + phase), -10f + 2f * MathF.Sin(s * 0.9f + k), 61f + 4f * MathF.Sin(s * 1.1f + 1f + k), 5f * MathF.Sin(s * 0.7f + k), 3f * MathF.Sin(s * 1.9f + k));
                }
                watch.Restart();
                world.Frame(1f / 60f);
                watch.Stop();
                if (f >= 120)
                    times.Add(watch.Elapsed.TotalMilliseconds);
                mostLooks = Math.Max(mostLooks, world.Engine.MostPairLooks);
            }

            times.Sort();
            var mean = times.Average();
            t.Check(N($"pair rules: sixteen standing close in a ring: choosing pairs looks at {mostLooks} sets in a group at most in a frame ({LinkEngine.MatchLooks} allowed), and a frame takes {mean:F2} ms on average (at most 5)"),
                mostLooks <= LinkEngine.MatchLooks && mean < 5.0);
        }
        finally
        {
            foreach (var body in bodies)
                body.Dispose();
        }
    }

    /// <summary>
    /// The same scenes with the members in every other order, as other clients have them: the same pairs for the same
    /// time, the same takes and changes.
    /// </summary>
    private static void AnyOrder(T t)
    {
        var scenes = new List<CircleTests.Ring>
        {
            CalmTriangle("pair rules: the third walks in", walksIn: true),
            // By the ends of their names: the distances in them are written as the computer writes numbers.
            CircleTests.Triangles().Last(r => r.Name.EndsWith(" front grab=wide all free", StringComparison.Ordinal)),
            CircleTests.Triangles().First(r => r.Name.EndsWith(" hang grab=field Brio L late", StringComparison.Ordinal)),
            CircleTests.Random(1, 40)[0],
            Four(),
        };

        var differ = new List<string>();
        var runs = 0;
        foreach (var ring in scenes)
        {
            var orders = ring.Count == 3
                ? new[] { new[] { 1, 0, 2 }, new[] { 2, 1, 0 }, new[] { 1, 2, 0 } }
                : new[] { new[] { 3, 2, 1, 0 }, new[] { 2, 0, 3, 1 } };
            var first = CircleTests.Play(ring);
            foreach (var order in orders)
            {
                runs++;
                var other = CircleTests.Play(ring, order: order);
                if (!other.SamePairs(first))
                    differ.Add($"{ring.Name} in order {string.Join(",", order)}: {other.Pairs()} instead of {first.Pairs()}");
            }
        }

        t.Check($"pair rules: the same pairs whatever order the members are in ({runs} runs of {scenes.Count} scenes in other orders{(differ.Count > 0 ? "; " + differ[0] : string.Empty)})", differ.Count == 0);
    }
}
