using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Which limb the mouse takes for a thing and where on it that goes, in made-up rooms: benches, tables, walls, steps and shelves as they stand in houses. What it says
/// a limb gets to, the limb gets to. </summary>
internal static class ThingPickTests
{
    private const float Yaw = 50f;
    private static readonly Quaternion Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw * DeformMath.RadiansPerDegree);
    private static readonly Vector3 Root = new(3f, 0f, -2f);
    private static int serial = 131000;

    public static void Run(T t)
    {
        WhichLimb(t);
        OntoTheTop(t);
        AlongTheEdge(t);
        BothHands(t);
        InTheWay(t);
        TheMouseStill(t);
        TheBodyWalks(t);
        TheOtherFoot(t);
        TooHigh(t);
        PalmsDown(t);
    }

    /// <summary> A body on a floor with things round it, and the mouse from over its left shoulder or wherever an eye is put. All places in the body's own terms: left, up, ahead, in metres. </summary>
    private sealed class Stage : IDisposable
    {
        public readonly FakeCharacter Body = FakeCharacter.Soft(Root, Yaw);
        public readonly World World = new() { HandsEnabled = true };
        public readonly Room Room = new Room().Add(new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f));
        public readonly Member Me;
        public readonly ThingPick Pick;
        public readonly List<ActAsk> Asks = [];
        private string with;

        public Stage(string with = "Auto")
        {
            this.with = with;
            World.Engine.AllowActs = true;
            Me = World.Add(Body, "Aria");
            (Me.IsLocal, Me.Setup.Sockets, Me.Setup.Plugs) = (true, [], []);
            Pick = new ThingPick(Room.Ray) { Own = Me };
            Pick.Bodies.Add(Me);
            World.Run(3);
        }

        public static Vector3 At(float left, float up, float ahead) => Root + Vector3.Transform(new Vector3(left, up, ahead), Turn);

        public Stage Box(float left, float up, float ahead, float wide, float high, float deep, float yaw = 0f)
        {
            Room.Add(At(left, up, ahead), new Vector3(wide, high, deep), Yaw + yaw);
            return this;
        }

        /// <summary> The user sets which limbs the mouse is for. </summary>
        public void For(string limbs) => with = limbs;

        /// <summary> What the mouse says with a point under it; the limbs as the user's setting has them. </summary>
        public ThingHit Point(Vector3 at, bool both = false, Vector3? eye = null, bool past = false)
        {
            var (right, left) = (Me.Hands.First(h => h.Standard && h.IsRight), Me.Hands.First(h => h.Standard && !h.IsRight));
            var (rightFoot, leftFoot) = (Me.Feet.First(f => f.IsRight), Me.Feet.First(f => !f.IsRight));
            (Pick.Right, Pick.Left, Pick.RightFoot, Pick.LeftFoot, Pick.Feet) = with switch
            {
                "Feet" => (rightFoot, leftFoot, (HandState?)null, (HandState?)null, true),
                "Hands" => (right, left, null, null, false),
                _ => (right, left, rightFoot, leftFoot, false),
            };
            var from = eye ?? At(1.3f, 1.9f, -1.1f);
            return Pick.Find(from, Vector3.Normalize(at - from), past, out var spot, out _) ? Pick.Aim(spot, both) : default;
        }

        /// <summary> Presses there with one of the two buttons and holds on for a while: the limb that went, how far off its place it is then. </summary>
        public (HandState Limb, float Off) Press(in ThingHit hit, bool rightButton, int frames = 110)
        {
            var takes = Pick.TakesRight(hit, rightButton);
            var (limb, spot) = takes ? (Pick.Right!, hit.RightSpot) : (Pick.Left!, hit.LeftSpot);
            Asks.Add(limb.Asked = new ActAsk
            {
                Serial = ++serial, Kind = ActKind.Hold, Target = World.Engine.Things, Spot = World.Engine.Thing, Strength = 1f,
                World = new WorldPlace(spot.Point, spot.Normal, Vector3.Zero) { Wall = spot.Wall, Edge = spot.Edge },
            });
            Keep(frames);
            var there = spot.Point + spot.Normal * (limb.Foot ? 0f : HandShape.HalfThickness * limb.PalmLength + limb.LieLift);
            return (limb, limb.Act is { World: not null, Phase: ActPhase.Held } ? Vector3.Distance(limb.ShownGripWorld, there) : 9f);
        }

        public void Keep(int frames)
        {
            for (var k = 0; k < frames; k++)
            {
                foreach (var ask in Asks)
                    ask.Quiet = 0f;
                World.Frame();
            }
        }

        public void Dispose() => Body.Dispose();
    }

    private static string Says(in ThingHit hit) => !hit.Found ? "nothing" : hit.InReach ? hit.Feet ? "a foot" : "a hand" : $"{(hit.Feet ? "a foot" : "a hand")}, {hit.RightWhy}";

    /// <summary> Everything that stands in a house, one at a time: with Auto a hand from a low table up and a foot for the floor and steps, by either button; and that limb is there soon after. </summary>
    private static void WhichLimb(T t)
    {
        (string Name, Action<Stage> Build, Vector3 At, bool Foot)[] things =
        [
            ("floor", _ => { }, Stage.At(0.15f, 0f, 0.35f), true),
            ("step", s => s.Box(0f, 0.08f, 0.75f, 2f, 0.16f, 1f), Stage.At(-0.1f, 0.16f, 0.4f), true),
            ("low table", s => s.Box(0f, 0.17f, 0.6f, 1.2f, 0.34f, 0.6f), Stage.At(-0.1f, 0.34f, 0.5f), false),
            ("bench", s => s.Box(0f, 0.225f, 0.5f, 1.6f, 0.45f, 0.45f), Stage.At(0.15f, 0.45f, 0.45f), false),
            ("chair", s => s.Box(0f, 0.225f, 0.55f, 0.45f, 0.45f, 0.45f).Box(0f, 0.7f, 0.75f, 0.45f, 0.5f, 0.05f), Stage.At(-0.1f, 0.45f, 0.5f), false),
            ("table", s => s.Box(0f, 0.73f, 0.65f, 1.5f, 0.04f, 0.8f), Stage.At(0.1f, 0.75f, 0.5f), false),
            ("counter", s => s.Box(0f, 0.5f, 0.6f, 2f, 1f, 0.6f), Stage.At(-0.2f, 1f, 0.5f), false),
            ("wall", s => s.Box(0f, 1.5f, 0.6f, 5f, 3f, 0.2f), Stage.At(-0.2f, 1.2f, 0.5f), false),
            ("shelf", s => s.Box(0f, 1.35f, 0.45f, 1f, 0.03f, 0.3f), Stage.At(-0.2f, 1.365f, 0.42f), false),
        ];

        var (wrong, worst, where) = (new List<string>(), 0f, string.Empty);
        foreach (var (name, build, at, foot) in things)
        foreach (var with in new[] { "Auto", "Hands", "Feet" })
        foreach (var button in new[] { true, false })
        {
            using var stage = new Stage(with);
            build(stage);

            // Seen from above and before, so nothing of the thing hides the point.
            var hit = stage.Point(at, eye: name is "shelf" ? Stage.At(1.1f, 2.4f, -0.5f) : null);
            var wants = with == "Feet" || (with == "Auto" && foot);

            // A foot does not go up on a counter, a wall or a shelf from the floor: with Feet that may be said. Where one just gets to it on a wall, with its sole flat on that, it slides down it by
            // a centimetre to touch it: so there it is a little further off the spot than anything else.
            if (with == "Feet" && name is "counter" or "wall" or "shelf" && !hit.InReach)
                continue;
            if (!hit.InReach || hit.Feet != wants)
            {
                wrong.Add($"{name} with {with}: {Says(hit)}");
                continue;
            }

            var (limb, off) = stage.Press(hit, button);
            if (off > worst)
                (worst, where) = (off, $"{name} with {with}, the {(limb.IsRight ? "right" : "left")} {(limb.Foot ? "foot" : "hand")}");
        }

        t.Check($"pick: with Auto a hand from a low table up, a foot for the floor and steps; Hands and Feet as they say ({(wrong.Count > 0 ? string.Join("; ", wrong) : "all")})", wrong.Count == 0);
        t.Check($"pick: and by either button that limb lies there soon after ({worst * 100f:F1} cm off at the most, {where})", worst < 0.035f);
    }

    /// <summary> The front of a bench means its seat, where there is room over it; the front of a cupboard stays its front. A wall behind the seat is known. </summary>
    private static void OntoTheTop(T t)
    {
        using var bench = new Stage();
        bench.Box(0f, 0.225f, 0.55f, 1.6f, 0.45f, 0.4f).Box(0f, 1.5f, 0.85f, 5f, 3f, 0.2f);
        var seat = bench.Point(Stage.At(-0.1f, 0.3f, 0.35f), eye: Stage.At(-0.9f, 0.9f, -1.4f));
        using var cupboard = new Stage();
        cupboard.Box(0f, 1f, 0.6f, 1f, 2f, 0.4f);
        var front = cupboard.Point(Stage.At(-0.1f, 1.0f, 0.4f), eye: Stage.At(-1.2f, 1.4f, -1.2f));
        using var shelves = new Stage();
        shelves.Box(0f, 0.2f, 0.6f, 1f, 0.4f, 0.4f).Box(0f, 0.47f, 0.6f, 1f, 0.03f, 0.4f);
        var board = shelves.Point(Stage.At(-0.1f, 0.3f, 0.4f), eye: Stage.At(-0.9f, 0.9f, -1.4f));
        t.Check($"pick: the front of a bench means its seat ({Says(seat)} at {seat.Spot.Point.Y:F2} m, facing up {seat.Spot.Normal.Y:F2}), and the wall behind it is known ({seat.Spot.Wall.Any})",
            seat.InReach && !seat.Feet && seat.Spot.Normal.Y > 0.99f && MathF.Abs(seat.Spot.Point.Y - 0.45f) < 0.01f && seat.Spot.Wall.Any);
        t.Check($"pick: the front of a cupboard stays its front ({Says(front)}, facing up {front.Spot.Normal.Y:F2}), and a board with no room over it is not lain on ({Says(board)} at {board.Spot.Point.Y:F2} m)",
            front.InReach && MathF.Abs(front.Spot.Normal.Y) < 0.01f && (!board.InReach || MathF.Abs(board.Spot.Point.Y - 0.4f) > 0.01f));
    }

    /// <summary> Dragged off a table's edge a hand stays on it, along the edge; out of its reach it goes as far as it gets on the same top; it never lets go for it. </summary>
    private static void AlongTheEdge(T t)
    {
        using var stage = new Stage("Hands");
        stage.Box(0f, 0.73f, 0.75f, 2.4f, 0.04f, 0.9f);
        var eye = Stage.At(0f, 2.2f, -1.2f);
        var hit = stage.Point(Stage.At(-0.2f, 0.75f, 0.5f), eye: eye);
        var (limb, _) = stage.Press(hit, rightButton: true);
        var (step, off, onTop, asked, last) = (0f, 0f, true, 0, limb.ShownGripWorld);
        var at = limb.Act?.World;
        for (var k = 0; k < 240; k++)
        {
            // To the front edge and over it, along it to the side, and out far past the arm.
            var s = k / 240f;
            var to = s < 0.35f ? Stage.At(-0.2f, 0.75f - 0.35f * MathF.Max(s - 0.2f, 0f) / 0.15f, 0.5f - 0.35f * s / 0.35f)
                : s < 0.6f ? Stage.At(-0.2f - 0.3f * (s - 0.35f) / 0.25f, 0.4f, 0.28f) : Stage.At(-0.5f + 0.9f * (s - 0.6f) / 0.4f, 0.75f, 0.4f + 0.75f * (s - 0.6f) / 0.4f);
            if (stage.Pick.Find(eye, Vector3.Normalize(to - eye), past: true, out var spot, out _) && stage.Pick.Drag(spot, limb, null, at, default) is { Why: null } drag && drag.Spot.Point.Y > 0.1f)
            {
                at = new WorldPlace(drag.Spot.Point, drag.Spot.Normal, Vector3.Zero) { Wall = drag.Spot.Wall, Edge = drag.Spot.Edge };
                stage.Asks[0].World = at;
                (asked, onTop) = (asked + 1, onTop && drag.Spot.Normal.Y > 0.99f);
            }

            stage.Keep(1);
            (step, last) = (MathF.Max(step, Vector3.Distance(last, limb.ShownGripWorld)), limb.ShownGripWorld);
        }

        stage.Keep(60);
        off = at == null ? 9f : Vector3.Distance(limb.ShownGripWorld, at.Point + at.Normal * (HandShape.HalfThickness * limb.PalmLength + limb.LieLift));
        t.Check($"pick: dragged over the edge of a table, along it and out past the arm the hand stays on the top ({onTop}, asked {asked} times), goes no further than {step * 100f:F1} cm a frame and ends {off * 100f:F1} cm off its place",
            limb.Act is { Phase: ActPhase.Held } && onTop && asked > 120 && step < 0.05f && off < 0.02f);
    }

    /// <summary> Both hands on a wall that stands askew: the second one finds the same wall beside the first, and both get there. </summary>
    private static void BothHands(T t)
    {
        var said = new List<string>();
        var good = true;
        foreach (var yaw in new[] { 0f, 20f, -20f, 35f, -35f })
        {
            using var stage = new Stage("Hands");
            stage.Box(0f, 1.5f, 0.65f, 5f, 3f, 0.2f, yaw);
            var way = Quaternion.CreateFromAxisAngle(Vector3.UnitY, (Yaw + yaw) * DeformMath.RadiansPerDegree);
            var face = Stage.At(0f, 0f, 0.65f) - Vector3.Transform(Vector3.UnitZ, way) * 0.1f;
            var hit = stage.Point(face + Vector3.Transform(new Vector3(-0.2f, 1.2f, 0f), way), both: true, eye: Stage.At(1.4f, 2.3f, -0.9f));
            var fine = hit is { InReach: true, HasTwin: true, TwinWhy: null } && MathF.Abs(stage.Room.Clear(hit.Twin.Point)) < 0.005f && Vector3.Dot(hit.Twin.Normal, hit.Spot.Normal) > 0.99f
                       && Vector3.Distance(hit.Twin.Point, hit.Spot.Point) is > 0.15f and < 0.6f;
            good &= fine;
            said.Add($"{yaw:F0} degrees {(fine ? $"{Vector3.Distance(hit.Twin.Point, hit.Spot.Point) * 100f:F0} cm apart" : hit.TwinWhy ?? Says(hit))}");
        }

        t.Check($"pick: both hands go on a wall however it stands, beside each other ({string.Join(", ", said)})", good);
    }

    /// <summary> With a partition or somebody between the body and a spot the hand does not go through; beside them it goes. </summary>
    private static void InTheWay(T t)
    {
        using var stage = new Stage("Hands");
        stage.Box(0f, 0.73f, 0.75f, 2f, 0.04f, 0.7f).Box(0f, 0.8f, 0.35f, 1.6f, 1.6f, 0.04f);
        var above = Stage.At(0f, 2.6f, 1.6f);
        var behind = stage.Point(Stage.At(-0.1f, 0.75f, 0.55f), eye: above);

        using var second = new Stage("Hands");
        second.Box(0f, 0.73f, 0.85f, 2f, 0.04f, 0.7f);
        using var other = FakeCharacter.Soft(Stage.At(0f, 0f, 0.33f), Yaw + 180f);
        var they = second.World.Add(other, "Mira");
        second.World.Run(3);
        second.Pick.Bodies.Add(they);
        var past = second.Point(Stage.At(0f, 0.75f, 0.65f), eye: above);
        t.Check($"pick: no hand through a partition ({Says(behind)}) or through somebody ({Says(past)})",
            behind is { Found: true, InReach: false } && past is { Found: true, InReach: false } && past.RightWhy == ThingPick.InTheWay);
    }

    /// <summary> The mouse still on a spot out of reach, the body swaying a little as it breathes: the pad stays where it is. </summary>
    private static void TheMouseStill(T t)
    {
        var (worst, seen, said) = (0f, 0, new List<string>());
        foreach (var at in new[] { new Vector3(-0.2f, 1.95f, 0.5f), new Vector3(0.75f, 0.75f, 0.6f), new Vector3(-0.3f, 0.75f, 1.05f) })
        {
            using var stage = new Stage("Hands");
            if (at.Y > 1f)
                stage.Box(0f, 1.5f, 0.6f, 5f, 3f, 0.2f);
            else
                stage.Box(0f, 0.73f, 0.8f, 2.4f, 0.04f, 1f);
            Vector3? first = null;
            var why = string.Empty;
            for (var k = 0; k < 180; k++)
            {
                stage.Body.Place(Root + new Vector3(0.006f * MathF.Sin(k / 9f), 0.004f * MathF.Sin(k / 14f), 0.006f * MathF.Cos(k / 11f)), Yaw + 0.6f * MathF.Sin(k / 17f), 1f);
                stage.Keep(1);
                var hit = stage.Point(Stage.At(at.X, at.Y, at.Z), eye: Stage.At(1.3f, 2.4f, -0.7f));
                if (!hit.InReach)
                {
                    why = Says(hit);
                    continue;
                }

                seen++;
                first ??= hit.Spot.Point;
                worst = MathF.Max(worst, Vector3.Distance(first.Value, hit.Spot.Point));
            }

            if (why.Length > 0)
                said.Add($"{at.X:F2} {at.Y:F2} {at.Z:F2}: {why}");
        }

        t.Check($"pick: with the mouse still the pad stays while the body breathes ({worst * 100f:F1} cm at the most, {seen} of 540 frames{(said.Count > 0 ? $", {string.Join("; ", said)}" : string.Empty)})", worst < 0.02f && seen > 500);
    }

    /// <summary> The mouse stays where it is and the body walks off and comes back: what was found for it as it stood elsewhere is forgotten, there and back here. </summary>
    private static void TheBodyWalks(T t)
    {
        var (worst, most) = (0f, 0f);
        foreach (var walks in new[] { 0.7f, 0.8f, 0.9f, 1f })
        {
            using var stage = new Stage("Feet");
            Vector3 Spot() => stage.Point(Stage.At(0.22f, 0f, 0.1f), eye: Stage.At(0.4f, 2.2f, -0.9f)) is { InReach: true } hit ? hit.LeftSpot.Point : new Vector3(float.NaN);
            var fresh = Spot();
            stage.Body.Place(Root + Vector3.Transform(new Vector3(walks, 0f, 0f), Turn), Yaw, 1f);
            stage.Keep(20);
            var there = Spot();
            stage.Body.Place(Root, Yaw, 1f);
            stage.Keep(20);
            worst = MathF.Max(worst, Vector3.Distance(fresh, Spot()));
            most = MathF.Max(most, Vector3.Distance(fresh, there));
        }

        t.Check($"pick: with the mouse still and the body walked off and back, a foot goes where it went at first ({worst * 100f:F1} cm off at the most; from over there up to {most * 100f:F0} cm)", worst < 0.01f && most > 0.05f);
    }

    /// <summary> A spot on the other foot's side is for that foot, whichever button; on the very spot where the other foot stands this one does not go; and a foot put in front of the other one goes
    /// round it. </summary>
    private static void TheOtherFoot(T t)
    {
        var (sides, said) = (true, new List<string>());
        foreach (var button in new[] { true, false })
        foreach (var x in new[] { -0.45f, 0.45f })
        {
            using var stage = new Stage();
            var hit = stage.Point(Stage.At(x, 0f, 0.25f));
            var (limb, off) = stage.Press(hit, button);
            sides &= limb.Foot && limb.IsRight == x < 0f && off < 0.02f;
            said.Add($"{(button ? "right" : "left")} button at {x * 100f:F0} cm: {(limb.IsRight ? "right" : "left")} foot, {off * 100f:F1} cm off");
        }

        t.Check($"pick: a spot on the floor is for the foot of its own side ({string.Join("; ", said)})", sides);

        using var crossed = new Stage("Feet");
        var (right, left) = (crossed.Me.Feet.First(f => f.IsRight), crossed.Me.Feet.First(f => !f.IsRight));
        var on = left.ShownGripWorld with { Y = 0f };
        var why = LinkEngine.ThingWhyNot(right, on, Vector3.UnitY, 1f);

        // One foot at work, the other is asked across it: it gets where it may go and stays clear.
        var ahead = left.ShownGripWorld with { Y = 0f } + Vector3.Transform(new Vector3(0.12f, 0f, 0.45f), Turn);
        var gets = LinkEngine.ThingWhyNot(right, ahead, Vector3.UnitY, 1f);
        crossed.Asks.Add(right.Asked = new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = crossed.World.Engine.Things, Spot = crossed.World.Engine.Thing, Strength = 1f, World = new WorldPlace(ahead, Vector3.UnitY, Vector3.Zero) });
        var nearest = float.MaxValue;
        for (var k = 0; k < 120; k++)
        {
            crossed.Keep(1);
            nearest = MathF.Min(nearest, LegsApart(crossed.Body));
        }

        var across = right.Act is { Phase: ActPhase.Held } ? Vector3.Distance(right.ShownGripWorld, ahead) : 9f;
        t.Check($"pick: a foot does not go onto the other one ({why ?? "it may"}); asked across it ({gets ?? "it may"}) it is there, {across * 100f:F1} cm off, the legs {nearest * 100f:F1} cm apart at the least on the way, bone to bone",
            why == LinkEngine.LegInWay && gets == null && across < 0.02f && nearest > 0.035f);
    }

    /// <summary> How near the two legs come from the middle of the thighs down, bone to bone, in metres. </summary>
    private static float LegsApart(FakeCharacter body)
    {
        Vector3[] Leg(string s) => [Vector3.Lerp(body.WorldNow($"j_asi_a_{s}"), body.WorldNow($"j_asi_b_{s}"), 0.5f), body.WorldNow($"j_asi_b_{s}"), body.WorldNow($"j_asi_c_{s}"), body.WorldNow($"j_asi_d_{s}")];
        var (one, two, nearest) = (Leg("r"), Leg("l"), float.MaxValue);
        for (var i = 0; i < 3; i++)
        for (var k = 0; k <= 10; k++)
        for (var j = 0; j < 3; j++)
        for (var m = 0; m <= 10; m++)
            nearest = MathF.Min(nearest, Vector3.Distance(Vector3.Lerp(one[i], one[i + 1], k / 10f), Vector3.Lerp(two[j], two[j + 1], m / 10f)));
        return nearest;
    }

    /// <summary> The top of a tall cupboard is out of reach, not on some far side; a spot high on a wall gets the hand as high as it goes. </summary>
    private static void TooHigh(T t)
    {
        using var stage = new Stage("Hands");
        stage.Box(0f, 1.1f, 0.6f, 1f, 2.2f, 0.4f);
        var top = stage.Point(Stage.At(0f, 2.2f, 0.55f), eye: Stage.At(0.6f, 3.4f, -0.8f));
        using var wall = new Stage("Hands");
        wall.Box(0f, 1.8f, 0.55f, 5f, 3.6f, 0.2f);
        var high = wall.Point(Stage.At(-0.2f, 2.1f, 0.45f), eye: Stage.At(0.8f, 1.8f, -1.4f));
        var (limb, off) = high.InReach ? wall.Press(high, rightButton: true, frames: 150) : (null!, 9f);
        t.Check($"pick: the top of a cupboard 2.2 m high is out of reach ({Says(top)}); high up a wall the hand goes as high as it gets ({(limb != null ? $"{high.Spot.Point.Y:F2} m, {off * 100f:F1} cm off" : Says(high))})",
            top is { Found: true, InReach: false } && top.RightWhy == "out of reach" && high.Spot.Point.Y is > 1.6f and < 2.1f && off < 0.03f);
    }

    /// <summary> With one palm or both on the floor already: by the feet, beside and behind them the floor is for a foot, by the palms for a hand; and the palms stay down as that foot goes. </summary>
    private static void PalmsDown(T t)
    {
        var (wrong, off, worst, soles, down) = (new List<string>(), 0f, 0f, float.MaxValue, true);
        foreach (var both in new[] { false, true })
        foreach (var (x, z, foot) in new[] { (-0.1f, 0f, true), (-0.4f, 0.1f, true), (-0.15f, -0.2f, true), (-0.15f, -0.45f, true), (-0.4f, -0.3f, true), (-0.2f, 0.7f, false) })
        {
            // The palms one after the other, as a user puts them there.
            using var stage = new Stage("Hands");
            var hands = new List<HandState>();
            foreach (var left in both ? new[] { -0.2f, 0.2f } : [-0.2f])
            {
                var floor = Stage.At(left, 0f, 0.55f);
                hands.Add(stage.Press(stage.Point(floor, eye: floor + new Vector3(0f, 2f, 0f), past: true), rightButton: left < 0f).Limb);
            }

            down &= hands.All(LinkEngine.AtThing) && hands.Distinct().Count() == (both ? 2 : 1);
            stage.For("Auto");
            var at = Stage.At(x, 0f, z);
            var hit = stage.Point(at, eye: at + new Vector3(0f, 2f, 0f), past: true);
            if (!hit.InReach || hit.Feet != foot)
            {
                wrong.Add($"{x * 100f:F0} {z * 100f:F0} with {hands.Count}: {Says(hit)}");
                continue;
            }

            if (!foot)
                continue;

            var (limb, gap) = stage.Press(hit, rightButton: true, frames: 150);
            off = MathF.Max(off, limb.Foot ? gap : 9f);
            soles = MathF.Min(soles, stage.Body.WorldNow($"j_asi_e_{(limb.IsRight ? "r" : "l")}").Y);
            foreach (var hand in hands)
                worst = MathF.Max(worst, hand.Act is { World: { } on, Phase: ActPhase.Held } ? Vector3.Distance(hand.ShownGripWorld, on.Point + on.Normal * (HandShape.HalfThickness * hand.PalmLength + hand.LieLift)) : 9f);
        }

        t.Check($"pick: with palms on the floor what is by the feet and behind them is for a foot, what is by the palms for a hand ({(wrong.Count > 0 ? string.Join("; ", wrong) : "all")}; the palms down before: {down})", down && wrong.Count == 0);
        t.Check($"pick: that foot lies there soon after ({off * 100f:F1} cm off at the most, its toes no lower than {soles * 100f:F1} cm) and no palm comes off for it ({worst * 100f:F1} cm at the most)", off < 0.02f && soles > 0f && worst < 0.03f);
    }
}
