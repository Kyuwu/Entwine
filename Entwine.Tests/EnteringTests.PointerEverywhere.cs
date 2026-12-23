using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> One point of the mouse on a made-up thing near a real body: what the pointer said, and what became of the limb it sent there. </summary>
    internal sealed class PointerPlayed
    {
        public string Thing = string.Empty, What = string.Empty, Why = string.Empty;

        /// <summary> Whether the body stands on its own legs. </summary>
        public string Label = string.Empty;
        public int Seed;

        /// <summary> The ray met the thing before a body; a limb gets there; that limb is a foot; it was there at the end, and again after the mouse went on. </summary>
        public bool Met, InReach, Foot, Auto, Held, HeldAfter;

        /// <summary> How far the place is from where the mouse pointed, how far off its place the limb is, how far its place wanders with the mouse still, all in metres. </summary>
        public float Moved, Off, OffAfter, Wander;

        /// <summary> The least room the middle of the head, and an elbow, had to anything in the room, in metres. </summary>
        public float Head = 9f, Elbow = 9f;

        /// <summary> How often the engine let go of the limb while the button was held, and how high over the soles the mouse pointed, on a body of the usual size. </summary>
        public int LetGo;
        public float High;

        /// <summary> How much deeper the head went on the way than it was before and after, on the way there and in the drag, in metres on a body of the usual size: a dive and up again. </summary>
        public float Dive, DiveAfter;
    }

    /// <summary> "pointer-everywhere FOLDER.. [each=N] [seed=N] [case=N]": the mouse as the window code uses it, over made-up benches, tables, walls and steps round real bodies from cameras all
    /// round. The limb it takes goes where it says, the mouse stays a moment, then goes on to another spot. </summary>
    public static void PointerEverywhere(string[] folders, int seed, int each, int only)
    {
        var played = PointerRuns(folders, seed, each, only);
        foreach (var group in played.GroupBy(p => p.Thing).OrderBy(g => g.Key))
        {
            var met = group.Where(p => p.Met).ToList();
            var on = met.Where(p => p.InReach).ToList();
            var auto = on.Where(p => p.Auto).ToList();
            Console.WriteLine($"{group.Key,-22} {met.Count,3} pointed at, {on.Count,3} taken (Auto: {auto.Count(p => !p.Foot)} hands, {auto.Count(p => p.Foot)} feet), there {on.Count(p => p.Held)}, after a drag {on.Count(p => p.HeldAfter)}, "
                              + $"let go {on.Sum(p => p.LetGo)}; off {Most(on, p => p.Off)}, after {Most(on, p => p.OffAfter)}, from the mouse {Most(on, p => p.Moved)}, wanders {Most(on, p => p.Wander)}, "
                              + $"head {Least(on, p => p.Head)}, elbow {Least(on, p => p.Elbow)}, dives {Most(on, p => p.Dive)}, after {Most(on, p => p.DiveAfter)}");
        }

        foreach (var no in played.Where(p => p is { Met: true, InReach: false }).OrderBy(p => p.Thing))
            Console.WriteLine($"  not taken {no.What}: {no.Why}");
        foreach (var bad in played.Where(p => p.InReach && (!p.Held || !p.HeldAfter || p.LetGo > 0)).Take(20))
            Console.WriteLine($"  look at {bad.What}: {(bad.Held ? "there" : "not there")}, then {(bad.HeldAfter ? "there" : "not there")}, let go {bad.LetGo}: {bad.Why}");
        foreach (var (word, worst) in new (string, Func<PointerPlayed, float>)[]
                 { ("off", p => p.Off), ("off after", p => p.OffAfter), ("wanders", p => p.Wander), ("head", p => 0.12f - p.Head), ("elbow", p => 0.02f - p.Elbow), ("dive", p => p.Dive), ("dive after", p => p.DiveAfter) })
        {
            foreach (var bad in played.Where(p => p.InReach && worst(p) > (word is "head" or "elbow" ? 0f : 0.02f)).OrderByDescending(worst).Take(5))
                Console.WriteLine($"  worst {word} {(word == "head" ? bad.Head : word == "elbow" ? bad.Elbow : worst(bad)) * 100f:F1} cm: {bad.What}{(bad.Foot ? ", a foot" : string.Empty)}");
        }

        static string Most(List<PointerPlayed> of, Func<PointerPlayed, float> what)
        {
            var sorted = of.Select(what).Order().ToList();
            return sorted.Count == 0 ? "none" : $"{sorted[sorted.Count / 2] * 100f:F1}/{sorted[(int)(0.95f * (sorted.Count - 1))] * 100f:F1}/{sorted[^1] * 100f:F1}";
        }

        static string Least(List<PointerPlayed> of, Func<PointerPlayed, float> what)
        {
            var sorted = of.Select(what).OrderDescending().ToList();
            return sorted.Count == 0 ? "none" : $"{sorted[sorted.Count / 2] * 100f:F0}/{sorted[(int)(0.95f * (sorted.Count - 1))] * 100f:F0}/{sorted[^1] * 100f:F0}";
        }
    }

    /// <summary> "reach-map FOLDER [seed=WHICH BODY]": where a real body's hands and feet get to as the engine says, seen from above, one map to a height: spots ten centimetres apart, on
    /// something flat and on a wall that faces the body. R and L one hand, B both, f only a foot, a dot nothing. </summary>
    public static void ReachMap(string[] folders, int who, int each, int only)
    {
        var scene = ReadScene(folders[0]);
        using var stage = new SavedStage(scene, who, new Random(4));
        for (var k = 0; k < 12; k++)
            stage.Step([]);
        var me = stage.Me;
        var (right, left) = (me.Hands.First(h => h.Standard && h.IsRight), me.Hands.First(h => h.Standard && !h.IsRight));
        Console.WriteLine(FormattableString.Invariant($"{stage.Body.Label} x{stage.Size:F2}, {me.Setup.Bend}; to the left is their right, up is ahead; in centimetres of a body of the usual size"));

        // How far the face goes before the joint of the head, which is what is kept off a wall.
        var joint = stage.Fake.WorldNow("j_kao");
        var hips = 0.5f * (me.Feet[0].ShoulderPlain + me.Feet[1].ShoulderPlain);
        var faces = new[] { "j_f_uhana", "j_f_hana_l", "j_f_ulip_01_l", "j_f_dago", "j_f_mayu_l", "j_f_mmayu_l" }.Where(b => stage.Body.Skeletons.Any(k => k.Names.Contains(b)))
            .Select(b => FormattableString.Invariant($"{b} {Vector3.Dot(stage.Fake.WorldNow(b) - joint, Vector3.Normalize((stage.Fake.WorldNow("j_f_uhana") - joint) with { Y = 0f })) / stage.Size * 100f:F1}"));
        Console.WriteLine(FormattableString.Invariant($"face before the head's joint: {string.Join(", ", faces)}; the joint {(joint.Y - hips.Y) / stage.Size * 100f:F1} over the hips"));
        foreach (var wall in new[] { false, true })
        {
            var heights = wall ? new[] { 30, 60, 90, 120, 150, 180, 200 } : [0, 15, 30, 45, 60, 75, 90, 105, 120, 140];
            foreach (var part in heights.Chunk(5))
            {
                Console.WriteLine(string.Join("   ", part.Select(h => $"{(wall ? "wall" : "flat")} {h}".PadRight(17))));
                for (var z = 110; z >= -30; z -= 10)
                {
                    Console.WriteLine(string.Join("   ", part.Select(h => string.Concat(Enumerable.Range(-8, 17).Select(x =>
                    {
                        var spot = stage.At(new Vector3(-x * -0.1f, h / 100f, z / 100f));
                        var facing = wall ? Vector3.Transform(-Vector3.UnitZ, stage.Root.Rot) : Vector3.UnitY;
                        bool Gets(HandState limb) => LinkEngine.ThingWhyNot(limb, spot, facing, 1f, alone: true) == null;
                        var (r, l) = (Gets(right), Gets(left));
                        return r && l ? 'B' : r ? 'R' : l ? 'L' : me.Feet.Any(Gets) ? 'f' : x == 0 && z == 0 ? '+' : '.';
                    })))) + $"  {z}");
                }
            }
        }
    }

    internal static List<PointerPlayed> PointerRuns(string[] folders, int seed, int each, int only = -1)
    {
        var played = new List<PointerPlayed>();
        foreach (var folder in folders)
        {
            var scene = ReadScene(folder);
            for (var who = 0; who < scene.Bodies.Count; who++)
            for (var n = 0; n < each; n++)
            {
                var mine = seed * 100000 + who * 10000 + n;
                if (only < 0 || only == mine)
                    played.Add(PlayPointer(scene, who, mine, only >= 0));
            }
        }

        return played;
    }

    /// <summary> The things a room is made of, each before the body and as wide as they come; how far they are and how they are turned is drawn by lot. </summary>
    private static readonly string[] PointerThings = ["bench", "bench against a wall", "table", "counter", "step", "wall", "chair", "low table", "floor", "shelf on a wall"];

    /// <summary> Where the mouse may point on them, in the thing's own terms, and what room they make. </summary>
    private static (Room Room, Func<Vector3> Point) Furnish(string thing, SavedStage stage, Random random)
    {
        float Between(float low, float high) => low + (high - low) * random.NextSingle();
        var room = new Room().Add(new Vector3(0f, -0.5f, 0f), new Vector3(60f, 1f, 60f));

        // Its front is this far ahead of the middle of the feet, in metres of the world: the things keep their size, the bodies do not.
        var (ahead, aside, yaw) = (Between(0.14f, 0.6f), Between(-0.3f, 0.3f), Between(-35f, 35f));
        var turn = Quaternion.Normalize(stage.Root.Rot * Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw * DeformMath.RadiansPerDegree));
        var heading = MathF.Atan2(Vector3.Transform(Vector3.UnitZ, turn).X, Vector3.Transform(Vector3.UnitZ, turn).Z) / DeformMath.RadiansPerDegree;
        Vector3 Out(Vector3 own) => stage.Root.Pos + Vector3.Transform(own + new Vector3(aside, 0f, ahead), turn);
        void Box(float x, float y, float z, float wide, float high, float deep) => room.Add(Out(new Vector3(x, y, z)), new Vector3(wide, high, deep), heading);

        // The front of the thing is at nought, its top so high; a mouse on it points at the top four times of five.
        Func<Vector3> OnTop(float top, float deep, float wide) => () => random.Next(5) > 0
            ? Out(new Vector3(Between(-0.45f, 0.45f) * wide, top, Between(0.04f, 0.92f) * deep))
            : Out(new Vector3(Between(-0.45f, 0.45f) * wide, Between(0.5f, 0.98f) * top, 0f));
        Func<Vector3> OnWall(float at) => () => Out(new Vector3(Between(-0.6f, 0.6f), Between(0.2f, 1.9f), at));
        switch (thing)
        {
            case "bench":
            case "bench against a wall":
            {
                var (high, deep) = (Between(0.40f, 0.50f), Between(0.35f, 0.5f));
                Box(0f, high / 2f, deep / 2f, 1.6f, high, deep);
                if (thing != "bench")
                    Box(0f, 1.5f, deep + 0.1f, 5f, 3f, 0.2f);
                return (room, OnTop(high, deep, 1.4f));
            }
            case "table":
            {
                // A thin top on legs.
                var (high, deep) = (Between(0.70f, 0.80f), Between(0.6f, 0.9f));
                Box(0f, high - 0.02f, deep / 2f, 1.5f, 0.04f, deep);
                foreach (var (x, z) in new[] { (-0.7f, 0.05f), (0.7f, 0.05f), (-0.7f, deep - 0.05f), (0.7f, deep - 0.05f) })
                    Box(x, (high - 0.04f) / 2f, z, 0.05f, high - 0.04f, 0.05f);
                return (room, () => Out(new Vector3(Between(-0.65f, 0.65f), high, Between(0.04f, 0.92f) * deep)));
            }
            case "counter":
            {
                var (high, deep) = (Between(0.90f, 1.05f), Between(0.5f, 0.7f));
                Box(0f, high / 2f, deep / 2f, 2f, high, deep);
                return (room, OnTop(high, deep, 1.6f));
            }
            case "step":
            {
                var high = Between(0.10f, 0.25f);
                Box(0f, high / 2f, 1f, 3f, high, 2f);
                return (room, OnTop(high, 0.5f, 1.2f));
            }
            case "wall":
                Box(0f, 1.5f, 0.1f, 5f, 3f, 0.2f);
                return (room, OnWall(0f));
            case "chair":
                Box(0f, 0.225f, 0.225f, 0.45f, 0.45f, 0.45f);
                Box(0f, 0.7f, 0.43f, 0.45f, 0.5f, 0.05f);
                return (room, OnTop(0.45f, 0.35f, 0.45f));
            case "low table":
            {
                var high = Between(0.28f, 0.38f);
                Box(0f, high / 2f, 0.35f, 1f, high, 0.7f);
                return (room, OnTop(high, 0.7f, 1f));
            }
            case "shelf on a wall":
            {
                var high = Between(1.2f, 1.7f);
                Box(0f, 1.5f, 0.4f, 5f, 3f, 0.2f);
                Box(0f, high, 0.15f, 1f, 0.03f, 0.3f);
                return (room, () => Out(new Vector3(Between(-0.45f, 0.45f), high + 0.015f, Between(0.03f, 0.25f))));
            }
            default:
                return (room, () => Out(new Vector3(Between(-0.5f, 0.5f), 0f, Between(-0.3f, 0.6f))));
        }
    }

    /// <summary> How a foot's leg stands against its goal, with and without the other leg to keep clear of. </summary>
    private static void TraceLeg(HandState foot, Vector3 point, Func<Vector3, string> own)
    {
        var space = foot.LegSpace;
        var (free, held) = (foot.Leg, foot.Leg);
        free.HasOther = false;
        var goal = new LegGoal { SoleAt = space.ToModel(point) };
        var (one, two) = (LegSolve.Nearest(free, goal, 30), LegSolve.Nearest(held, goal, 30));
        Span<Vector3> at = stackalloc Vector3[5];
        LegSolve.Points(held, foot.LegShown, at);
        var shown = string.Join(" ", at.ToArray().Select(p => own(space.ToWorld(p))));
        var other = held.HasOther ? string.Join(" ", Enumerable.Range(0, 5).Select(i => own(space.ToWorld(foot.Leg.Other[i])))) : "none";
        string Deg(LegAngles a) => FormattableString.Invariant($"flex {a.Flex * 57.3f:F0} out {a.Out * 57.3f:F0} roll {a.Roll * 57.3f:F0} bend {a.Bend * 57.3f:F0}");
        Console.WriteLine(FormattableString.Invariant($"        alone {one.Short * space.WorldPerModel * 100f:F1} ({Deg(one.Angles)}), with the other leg {two.Short * space.WorldPerModel * 100f:F1} ({Deg(two.Angles)}), solved {Deg(foot.LegSolved)}, shown {Deg(foot.LegShown)}, was {Deg(held.Was)}, into {LegSolve.Into(held, foot.LegShown) * space.WorldPerModel * 100f:F1}, FootShort {LinkEngine.FootShort(foot, point) * 100f:F1}"));
        Console.WriteLine($"        leg {shown}\n        other {other}; room {string.Join(" ", Enumerable.Range(0, LegSolve.ClearPoints).Select(i => FormattableString.Invariant($"{foot.Leg.Room[i] * space.WorldPerModel * 100f:F0}")))}");
    }

    private static PointerPlayed PlayPointer(SavedScene scene, int who, int seed, bool trace)
    {
        var random = new Random(seed);
        float Between(float low, float high) => low + (high - low) * random.NextSingle();
        using var stage = new SavedStage(scene, who, random);
        var me = stage.Me;

        // In the body's own terms, in centimetres on a body of the usual size: left, up, ahead.
        string Own(Vector3 point)
        {
            var own = Vector3.Transform(point - stage.Root.Pos, Quaternion.Conjugate(stage.Root.Rot)) / stage.Size * 100f;
            return FormattableString.Invariant($"{own.X:F0},{own.Y:F0},{own.Z:F0}");
        }

        var asks = new List<ActAsk>();
        for (var k = 0; k < 12; k++)
            stage.Step(asks);

        var result = new PointerPlayed { Seed = seed, Thing = PointerThings[random.Next(PointerThings.Length)] };
        var (room, point) = Furnish(result.Thing, stage, random);

        // A camera somewhere round the body, on either side of its head's height, looking at the spot past the body where that is in the way.
        Vector3 eye = default, target = default;
        var pick = new ThingPick(room.Ray) { Own = me };
        pick.Bodies.Add(me);
        WorldSpot spot = default;
        for (var tries = 0; tries < 8 && !result.Met; tries++)
        {
            target = point();
            var (round, far) = (Between(-MathF.PI, MathF.PI), Between(1.6f, 4f));
            eye = stage.Root.Pos + new Vector3(MathF.Sin(round) * far, Between(0.9f, 2.4f), MathF.Cos(round) * far);
            result.Met = pick.Find(eye, Vector3.Normalize(target - eye), past: false, out spot, out _) && Vector3.Distance(spot.Point, target) < 0.02f;
        }

        var set = random.Next(6) switch { 0 => "Hands", 1 => "Feet", _ => "Auto" };
        result.Auto = set == "Auto";
        result.High = (spot.Point.Y - stage.Root.Pos.Y) / stage.Size;
        result.Label = LinkEngine.StandsFree(me) ? "stands" : "sits or lies";
        result.What = FormattableString.Invariant($"[{seed}] {Path.GetFileName(scene.Folder)[9..]} {stage.Body.Label[..Math.Min(5, stage.Body.Label.Length)]}x{stage.Size:F2} {me.Setup.Bend} {result.Thing}, {set}, at {Own(spot.Point)}");
        if (!result.Met)
            return result;

        void Limbs()
        {
            var (right, left) = (me.Hands.First(h => h.Standard && h.IsRight), me.Hands.First(h => h.Standard && !h.IsRight));
            var (rightFoot, leftFoot) = (me.Feet.First(f => f.IsRight), me.Feet.First(f => !f.IsRight));
            (pick.Right, pick.Left, pick.RightFoot, pick.LeftFoot, pick.Feet) = set == "Feet" ? (rightFoot, leftFoot, null, null, true)
                : set == "Hands" ? (right, left, null, null, false) : (right, left, rightFoot, leftFoot, false);
        }

        Limbs();
        var hit = pick.Aim(spot, both: false);
        (result.InReach, result.Foot, result.Why) = (hit.InReach, hit.Feet, hit.InReach ? string.Empty : $"{(hit.Feet ? "foot" : "hand")}: {hit.RightWhy} / {hit.LeftWhy}");
        if (trace)
            Console.WriteLine(FormattableString.Invariant($"{result.What}: spot {spot.Point:F3} facing {spot.Normal:F2}; for {(hit.Feet ? "feet" : "hands")}, right {hit.RightWhy ?? "gets there"} at {hit.RightSpot.Point:F3}, left {hit.LeftWhy ?? "gets there"} at {hit.LeftSpot.Point:F3}, wall {hit.Spot.Wall}"));
        if (!hit.InReach)
        {
            // How the body stands, and how much every hand still misses with all it may do.
            var stands = me.ReachStands;
            var hips = me.Feet.Average(f => f.ShoulderPlain.Y) - me.Feet.Min(f => f.GripWorld.Y);
            var misses = me.Hands.Where(h => h.Standard).Select(h =>
            {
                var one = new[] { new ReachHand(h.ShoulderStands, h.ReachWorld, spot.Point, spot.Normal, LinkEngine.LeanMostFor(h, spot.Point, thing: true), hit.Spot.Wall) };
                var aim = ReachSolve.Solve(stands with { Pose = BendPose.Neutral }, one);
                if (trace)
                {
                    var (pivot, shoulder) = (aim.Carry(stands, stands.Spine.A, upper: false), aim.Carry(stands, h.ShoulderStands, upper: true));
                    LeanSpine.Hinged(pivot, shoulder, h.ReachWorld, spot.Point, out var lean, ReachSolve.LeanLeft(stands, one[0], aim.Bow, aim.Shift(stands), one[0].LeanMost));
                    var at = lean.Length() > 1e-6f ? pivot + Vector3.Transform(shoulder - pivot, Quaternion.CreateFromAxisAngle(Vector3.Normalize(lean), lean.Length())) : shoulder;
                    Console.WriteLine(FormattableString.Invariant($"    {(h.IsRight ? "right" : "left")}: hips {Own(stands.Hips)} pivot {Own(stands.Spine.A)} shoulder {Own(h.ShoulderStands)} arm {h.ReachWorld / stage.Size * 100f:F0} leg {me.Feet[0].ReachWorld / stage.Size * 100f:F0}; then pivot {Own(pivot)} shoulder {Own(shoulder)} leaning {lean.Length() * 57.3f:F0} to {Own(at)}, spot {Own(spot.Point)}"));
                }

                return FormattableString.Invariant($"{(h.IsRight ? "right" : "left")} {ReachSolve.Short(stands, one[0], aim) * 100f:F0} short (bow {aim.Bow * 57.3f:F0} lean {ReachSolve.LeanLeft(stands, one[0], aim.Bow, aim.Shift(stands), one[0].LeanMost):F0} down {-aim.Rise * 100f:F0} along {aim.Level.Length() * 100f:F0})");
            });
            result.Why += FormattableString.Invariant($"; hips {hips / me.Feet[0].ReachWorld:F2} leg, may {me.StanceMay:F1}/{stands.Room.Bow * 57.3f:F0} deg {stands.Room.Down * 100f:F0} cm, {string.Join(", ", misses)}");
            if (!(stands.Room.Any))
                result.Why += $"; hips {Own(0.5f * (me.Feet[0].ShoulderPlain + me.Feet[1].ShoulderPlain))}, shoulders {string.Join(" ", me.Hands.Where(h => h.Standard).Select(h => Own(h.ShoulderPlain)))}, head {Own(stage.Fake.WorldNow("j_kao"))}, feet {string.Join(" ", me.Feet.Select(f => Own(f.GripWorld)))}";
            return result;
        }

        var takesRight = pick.TakesRight(hit, random.Next(2) == 0);
        var limb = takesRight ? pick.Right! : pick.Left!;
        ActAsk? ask = null;
        WorldPlace? on = null;

        // The mouse stays a moment, then goes on to another spot and stays there.
        void Play(Vector3 from, Vector3 to, float moving, float staying, ref float off, ref float dive, bool wander)
        {
            var (begun, was) = (0f, (Vector3?)null);
            var (first, lowest) = (stage.Fake.WorldNow("j_kao").Y, float.MaxValue);
            for (var t = 0f; t < moving + staying;)
            {
                var at = Vector3.Lerp(from, to, moving > 0f ? DeformMath.SmoothStep(0f, 1f, t / moving) : 1f);
                if (pick.Find(eye, Vector3.Normalize(at - eye), past: true, out var there, out _))
                {
                    var place = (limb.Act?.Serial == ask?.Serial ? LinkEngine.OnThing(limb) : null) ?? on;
                    var drag = pick.Drag(there, limb, null, place, default);
                    if (drag.Why == null)
                    {
                        on = new WorldPlace(drag.Spot.Point, drag.Spot.Normal, Vector3.Zero) { Wall = drag.Spot.Wall, Edge = drag.Spot.Edge };
                        if (ask == null)
                            asks.Add(limb.Asked = ask = new ActAsk { Serial = seed * 10 + 1, Kind = ActKind.Hold, Target = stage.World.Engine.Things, Spot = stage.World.Engine.Thing, World = on, Strength = 1f });
                        else
                            ask.World = on;
                    }
                    else if (trace && t < 0.02f)
                    {
                        Console.WriteLine($"    {stage.Clock:F2} s: does not go there: {drag.Why}");
                    }
                }

                var dt = stage.Step(asks);
                t += dt;

                // From where the head is as the mouse comes to rest: on the way it may have pointed lower.
                if (t <= moving + 0.05f)
                    (first, lowest) = (stage.Fake.WorldNow("j_kao").Y, float.MaxValue);
                lowest = MathF.Min(lowest, stage.Fake.WorldNow("j_kao").Y);
                dive = MathF.Max(0f, MathF.Min(first, stage.Fake.WorldNow("j_kao").Y) - lowest) / stage.Size;
                if (ask == null)
                    continue;
                if (limb.Act == null && limb.EndedSerial == ask.Serial)
                {
                    result.LetGo++;
                    result.Why = limb.Ended ?? limb.Refused ?? "nothing said";
                    asks.Clear();
                    asks.Add(limb.Asked = ask = new ActAsk { Serial = ask.Serial + 1, Kind = ActKind.Hold, Target = ask.Target, Spot = ask.Spot, World = on!, Strength = 1f });
                }

                begun += dt;
                if (trace && on != null && (begun % 0.1f < dt || (was != null && Vector3.Distance(was.Value, on.Point) > 0.03f)))
                {
                    Console.WriteLine(FormattableString.Invariant($"    {begun:F2} s: asked at {Own(on.Point)}, shown at {Own(limb.ShownGripWorld)}, {limb.Act?.Phase}, gap {limb.Gap * 100f:F1} cm, from {limb.Act?.FromShare:F2}{(limb.Foot ? "" : FormattableString.Invariant($", elbow {Own(stage.Fake.WorldNow(limb.IsRight ? "j_ude_b_r" : "j_ude_b_l"))} {room.Clear(stage.Fake.WorldNow(limb.IsRight ? "j_ude_b_r" : "j_ude_b_l")) * 100f:F1} clear, shoulder {Own(limb.ShoulderWorld)} edge {on.Edge * 100f:F0}, steered {limb.SteerEased * 57.3f:F0}, head {room.Clear(stage.Fake.WorldNow("j_kao")) * 100f:F1}, bow {me.StanceBow * 57.3f:F0}/{me.ReachBowWanted * 57.3f:F0} arch {me.StanceArch * 57.3f:F0} lean {me.Lean.Length() * 57.3f:F0}/{me.LeanWanted.Length() * 57.3f:F0} sink {me.StanceSink * 100f:F0}/{me.ReachDownWanted * 100f:F0}, hips {room.Clear(0.5f * (me.Feet[0].ShoulderWorld + me.Feet[1].ShoulderWorld)) * 100f:F0}"))}"));
                    if (limb.Foot && begun % 0.5f < dt)
                        TraceLeg(limb, on.Point, Own);
                }

                result.Head = MathF.Min(result.Head, room.Clear(stage.Fake.WorldNow("j_kao")));
                if (!limb.Foot && limb.Act is { Phase: ActPhase.Held })
                    result.Elbow = MathF.Min(result.Elbow, room.Clear(stage.Fake.WorldNow(limb.IsRight ? "j_ude_b_r" : "j_ude_b_l")));
                if (wander && t > moving + 0.3f && was is { } last && on != null)
                    result.Wander = MathF.Max(result.Wander, Vector3.Distance(last, on.Point));
                if (t > moving + 0.3f)
                    was ??= on?.Point;
                if (t > moving + staying - 0.3f)
                    off = MathF.Max(off, limb.Act is not { Phase: ActPhase.Held } || on == null ? 0.99f
                        : Vector3.Distance(limb.ShownGripWorld, on.Point + on.Normal * (limb.Foot ? 0f : HandShape.HalfThickness * limb.PalmLength + limb.LieLift)));
            }
        }

        Play(target, target, 0f, 1.6f, ref result.Off, ref result.Dive, wander: true);
        result.Held = limb.Act is { World: not null, Phase: ActPhase.Held };
        result.Moved = on == null ? 0.99f : Vector3.Distance(on.Point, target);
        if (trace)
            Console.WriteLine(FormattableString.Invariant($"  {(takesRight ? "right" : "left")} {(limb.Foot ? "foot" : "hand")}: at {on?.Point:F3} facing {on?.Normal:F2}, held {result.Held}, {result.Off * 100f:F1} cm off, {result.Moved * 100f:F1} cm from the mouse; bow {me.StanceBow * 57.3f:F0} lean {me.Lean.Length() * 57.3f:F0}, head {result.Head * 100f:F0} elbow {result.Elbow * 100f:F0} cm clear"));

        var next = point();
        Play(target, next, Between(0.3f, 1.1f), 1.0f, ref result.OffAfter, ref result.DiveAfter, wander: false);
        result.HeldAfter = limb.Act is { World: not null, Phase: ActPhase.Held };
        if (trace)
            Console.WriteLine(FormattableString.Invariant($"  then to {next:F3}: at {on?.Point:F3} facing {on?.Normal:F2}, held {result.HeldAfter}, {result.OffAfter * 100f:F1} cm off; let go {result.LetGo}\n  {string.Join("\n  ", stage.World.Notes.TakeLast(10))}"));
        return result;
    }
}
