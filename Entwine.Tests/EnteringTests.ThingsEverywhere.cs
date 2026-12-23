using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> One go at things with a real body: what it was, whether every limb the mouse let on is there, and what the body did meanwhile. </summary>
    internal sealed class ThingPlayed
    {
        public string What = string.Empty, Why = string.Empty;
        public int Seed, Asked, Held, Begun;
        public float Off, Feet, Fastest, Shake, Left, Bow, Lean, Dragged;

        /// <summary> How far the middle of the head stays before a wall or over something flat it is above, in metres; the least of the whole go. </summary>
        public float Head = 9f;
        public bool Allowed;
    }

    /// <summary> "things-everywhere FOLDER.. [each=N] [seed=N] [case=N]": real bodies in the animation they were saved in put one hand, both hands or a hand and a foot on random spots of flat
    /// things and walls, in both ways of bending, at mixed frame rates; the spot is dragged along and let go of. </summary>
    public static void ThingsEverywhere(string[] folders, int seed, int each, int only)
    {
        var played = ThingsPlayed(folders, seed, each, only);

        var allowed = played.Where(p => p.Allowed).ToList();
        Console.WriteLine($"{played.Count} played, {allowed.Count} with a spot in reach; every limb there in {allowed.Count(p => p.Held == p.Asked)}; begun anew by itself in {allowed.Count(p => p.Begun > p.Asked)}");
        void Say(string word, Func<ThingPlayed, float> of, float times, string unit)
        {
            var sorted = allowed.OrderBy(of).ToList();
            if (sorted.Count > 0)
                Console.WriteLine(FormattableString.Invariant($"  {word,-40} usually {of(sorted[sorted.Count / 2]) * times,6:F1}, hardest of twenty {of(sorted[(int)(0.95f * (sorted.Count - 1))]) * times,6:F1}, most {of(sorted[^1]) * times,6:F1} {unit}   {sorted[^1].What}"));
        }

        Say("palms and soles off their place", p => p.Off, 100f, "cm");
        Say("the same while dragged", p => p.Dragged, 100f, "cm");
        Say("standing feet off where they stood", p => p.Feet, 1000f, "mm");
        Say("fastest turn of the body, going there", p => p.Fastest, 1f, "deg/s");
        Say("fastest turn of the body, once there", p => p.Shake, 1f, "deg/s");
        Say("bowed", p => p.Bow, 1f, "deg");
        Say("back leaning more", p => p.Lean, 1f, "deg");
        Say("left over after letting go", p => p.Left, 1000f, "mm");
        Say("head past 12 cm off the thing", p => MathF.Max(0.12f - p.Head, 0f), 100f, "cm");
        foreach (var bad in allowed.Where(p => p.Held != p.Asked).Take(12))
            Console.WriteLine($"  not there: {bad.What}: {bad.Why}");
    }

    /// <summary> Every body of the scenes trying things so many times, each from its own seed. </summary>
    internal static List<ThingPlayed> ThingsPlayed(string[] folders, int seed, int each, int only = -1)
    {
        var played = new List<ThingPlayed>();
        foreach (var folder in folders)
        {
            var scene = ReadScene(folder);
            for (var who = 0; who < scene.Bodies.Count; who++)
            for (var n = 0; n < each; n++)
            {
                var mine = seed * 100000 + who * 10000 + n;
                if (only < 0 || only == mine)
                    played.Add(PlayThing(scene, who, mine, only >= 0));
            }
        }

        return played;
    }

    private static ThingPlayed PlayThing(SavedScene scene, int who, int seed, bool trace)
    {
        var random = new Random(seed);
        float Between(float low, float high) => low + (high - low) * random.NextSingle();
        using var stage = new SavedStage(scene, who, random);
        var (body, fake, world, me, size, root) = (stage.Body, stage.Fake, stage.World, stage.Me, stage.Size, stage.Root);
        float Step(List<(HandState Limb, ActAsk Ask)> held) => stage.Step(held.Select(h => h.Ask));

        var asks = new List<(HandState Limb, ActAsk Ask)>();
        for (var k = 0; k < 12; k++)
            Step(asks);

        // A flat thing or a wall before it or beside it, and one or two limbs that the mouse lets onto it.
        Vector3 World(Vector3 own) => root.Pos + Vector3.Transform(own * size, root.Rot);
        var wall = random.Next(2) == 0;
        var (high, far, yaw) = (Between(0f, 1.55f), Between(0.15f, 0.85f), Between(-0.7f, 0.7f));
        var facing = wall ? Vector3.Transform(-Vector3.UnitZ, Quaternion.Normalize(root.Rot * Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw))) : Vector3.UnitY;
        var along = wall ? Vector3.Normalize(Vector3.Cross(Vector3.UnitY, facing)) : Vector3.Normalize(World(Vector3.UnitX) - World(Vector3.Zero));
        var serial = seed * 10;
        var said = new List<string>();
        Vector3 Spot(float aside, float ahead, float up)
        {
            var at = World(new Vector3(aside, up, ahead));
            return wall ? at - facing * Vector3.Dot(at - World(new Vector3(0f, up, far)), facing) : at;
        }

        var result = new ThingPlayed { Seed = seed };
        var kinds = random.Next(4) switch { 0 => new[] { 0 }, 1 => new[] { 1 }, 2 => new[] { 0, 1 }, _ => new[] { 0, 2 } };
        foreach (var kind in kinds)
        {
            var limb = kind == 2 ? me.Feet[random.Next(2)] : me.Hands.First(h => h.Standard && h.IsRight == (kind == 0));
            for (var tries = 0; tries < 12; tries++)
            {
                var spot = kind == 2 ? limb.GripWorld + Vector3.Transform(new Vector3(Between(-0.15f, 0.15f), Between(0f, 0.2f), Between(-0.05f, 0.25f)) * size, root.Rot)
                    : Spot((kind == 0 ? -1f : 1f) * Between(-0.1f, 0.5f), Math.Clamp(far + Between(-0.15f, 0.15f), 0.05f, 1f), wall ? Between(0.3f, 1.75f) : high);
                var way = kind == 2 ? Vector3.UnitY : facing;
                if (LinkEngine.ThingWhyNot(limb, spot, way, 1f) != null)
                    continue;
                var ask = new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, World = new WorldPlace(spot, way, Vector3.Zero), Strength = 1f };
                limb.Asked = ask;
                asks.Add((limb, ask));
                var own = Vector3.Transform(spot - root.Pos, Quaternion.Conjugate(root.Rot)) / size;
                said.Add(FormattableString.Invariant($"{(kind == 0 ? "right" : kind == 1 ? "left" : "foot")} {own.X * 100f:F0},{own.Y * 100f:F0},{own.Z * 100f:F0}"));
                break;
            }

            // The second limb is put on once the first is there, as a player does.
            for (var t = 0f; t < 1.2f && kinds.Length > 1;)
                t += Step(asks);
        }

        result.What = FormattableString.Invariant($"[{seed}] {Path.GetFileName(scene.Folder)[9..]} {body.Label[..Math.Min(5, body.Label.Length)]}x{size:F2} {me.Setup.Bend} {(wall ? $"wall {yaw * 57.3f:F0} deg" : "flat")} {string.Join(" + ", said)} {(stage.Pace > 0f ? $"{stage.Pace:F0}" : "uneven")}");
        (result.Asked, result.Allowed) = (asks.Count, asks.Count > 0);
        if (asks.Count == 0)
            return result;

        float Off(HandState limb, ActAsk ask) => limb.Act is not { Phase: ActPhase.Held } ? 1f
            : Vector3.Distance(limb.ShownGripWorld, ask.World!.Point + ask.World.Normal * (limb.Foot ? 0f : HandShape.HalfThickness * limb.PalmLength + limb.LieLift));
        var was = new Quaternion?[3];
        void Watch(float dt, ref float fastest)
        {
            var names = new[] { "j_kosi", "j_sebo_c", "j_kao" };
            for (var i = 0; i < 3; i++)
            {
                var added = Quaternion.Normalize(fake.Now(names[i]).Rot * Quaternion.Conjugate(stage.Before[body.At[names[i]]].Rot));
                if (was[i] is { } last)
                {
                    var speed = 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(last, added)), 0f, 1f)) * 57.29578f / MathF.Max(dt, 1f / 144f);
                    fastest = MathF.Max(fastest, speed);
                    if (trace && speed > 150f)
                        Console.WriteLine(FormattableString.Invariant($"    {stage.Clock:F3} s: {names[i]} turns {speed:F0} deg/s; bow {me.StanceBow * 57.3f:F1} (wanted {me.ReachBowWanted * 57.3f:F1}) arch {me.StanceArch * 57.3f:F1} lean {me.Lean.Length() * 57.3f:F1} sink {me.StanceSink * 100f:F1} aside {me.StanceAside * 100f:F1} may {me.StanceMay:F2} acts {string.Join(",", asks.Select(a => a.Limb.Act?.Phase.ToString() ?? "-"))} weights {string.Join(",", asks.Select(a => a.Limb.Weight.ToString("F2")))}"));
                }

                was[i] = added;
            }

            for (var i = 0; i < 2; i++)
            {
                var foot = me.Feet[i];
                if (foot.Act != null || foot.Weight > 0f)
                    continue;
                var name = foot.IsRight ? "j_asi_e_r" : "j_asi_e_l";
                result.Feet = MathF.Max(result.Feet, Vector3.Distance(fake.WorldNow(name), Vector3.Transform(stage.Before[body.At[name]].Pos, MatrixOf(root))));
            }

            (result.Bow, result.Lean) = (MathF.Max(result.Bow, me.StanceBow * 57.3f), MathF.Max(result.Lean, me.Lean.Length() * 57.3f));

            // The joint of the head; over something flat it counts only where the thing surely is, by a hand on it.
            var head = fake.WorldNow("j_kao");
            foreach (var (limb, ask) in asks)
            {
                if (limb.Foot || limb.Act is not { World: { } on, Phase: not ActPhase.Return } || ask.World == null)
                    continue;
                if (!wall && (Vector2.Distance(new Vector2(head.X, head.Z), new Vector2(on.Point.X, on.Point.Z)) > 0.25f || on.Point.Y > me.Hands[0].ShoulderStands.Y - 0.1f))
                    continue;

                var off = Vector3.Dot(head - on.Point, on.Normal) / size;
                if (trace && off < result.Head - 0.005f)
                    Console.WriteLine(FormattableString.Invariant($"    {stage.Clock:F2} s: head {off * 100f:F1} cm off, bow {me.StanceBow * 57.3f:F0} lean {me.Lean.Length() * 57.3f:F0} (wanted {me.ReachBowWanted * 57.3f:F0}) neck {me.LeanNeck.Length() * 57.3f:F0}/{me.BowNeck * 57.3f:F0} knees {me.StanceSink * 100f:F0} hips {Vector3.Dot(fake.WorldNow("j_kosi") - on.Point, on.Normal) / size * 100f:F0} shoulders {Vector3.Dot(0.5f * (fake.WorldNow("j_ude_a_l") + fake.WorldNow("j_ude_a_r")) - on.Point, on.Normal) / size * 100f:F0} off, standing {Vector3.Dot(me.Hands[0].ShoulderStands - on.Point, on.Normal) / size * 100f:F0}"));
                result.Head = MathF.Min(result.Head, off);
            }
        }

        for (var t = 0f; t < 1.6f;)
        {
            var dt = Step(asks);
            t += dt;
            Watch(dt, ref result.Fastest);
        }

        // Once there it goes with the animation and no more.
        for (var t = 0f; t < 1.5f;)
        {
            var dt = Step(asks);
            t += dt;
            Watch(dt, ref result.Shake);
            foreach (var (limb, ask) in asks)
            {
                result.Off = MathF.Max(result.Off, Off(limb, ask));
                if (trace && Off(limb, ask) > 0.03f)
                    Console.WriteLine(FormattableString.Invariant($"    held {t:F2} s: feet {me.ReachStands.One.Leg:F2} {(me.ReachStands.One.Leg > 0f ? Vector3.Distance(me.ReachStands.One.Hip, me.ReachStands.One.Ankle) / me.ReachStands.One.Leg : 0f):F2} {me.ReachStands.Two.Leg:F2} {(me.ReachStands.Two.Leg > 0f ? Vector3.Distance(me.ReachStands.Two.Hip, me.ReachStands.Two.Ankle) / me.ReachStands.Two.Leg : 0f):F2} base {me.ReachBase:F2} wanted bow {me.ReachBowWanted * 57.3f:F0} down {me.ReachDownWanted:F2}; {(limb.Foot ? "foot" : "hand")} off {Off(limb, ask) * 100f:F1} cm, gap {limb.Gap * 100f:F1}, shortfall {limb.Shortfall * 100f:F1}, from {limb.Act?.FromShare:F2}, bow {me.StanceBow * 57.3f:F0} sink {me.StanceSink * 100f:F1} aside {me.StanceAside * 100f:F1} lean {me.Lean.Length() * 57.3f:F0}"));
                if (trace && limb.Foot && Off(limb, ask) > 0.03f && t < 0.05f)
                {
                    var goal = ask.World!.Point;
                    Console.WriteLine(FormattableString.Invariant($"      foot: hip {limb.ShoulderWorld:F3} to spot {goal:F3} is {Vector3.Distance(limb.ShoulderWorld, goal) * 100f:F1} of {limb.ReachWorld * 100f:F1}; sole shown {limb.ShownGripWorld:F3}, sole was {limb.GripWorld:F3}; short by the leg {LinkEngine.FootShort(limb, goal) * 100f:F1}, with the hips {LinkEngine.ThingShort(limb, goal, ask.World.Normal) * 100f:F1}; toes up {me.ReachRise * 100f:F1} lift {me.KissLiftWanted * 100f:F1}; may {me.StanceMay:F2}; bend {limb.Leg.Thigh:F3} {limb.Leg.Piece:F3} {limb.Leg.Shin:F3}; engine why {LinkEngine.ThingWhyNot(limb, goal, ask.World.Normal, 1f)}"));
                }
                if (trace && !limb.Foot && (Off(limb, ask) > 0.03f || result.Head < 0.1f) && t < 0.1f)
                {
                    var stands = me.ReachStands;
                    var one = new[] { new ReachHand(limb.ShoulderStands, limb.ReachWorld * 0.93f, ask.World!.Point, ask.World.Normal, LinkEngine.LeanMostFor(limb, ask.World.Point, true)) };
                    var aim = ReachSolve.Solve(stands, one);
                    Console.WriteLine(FormattableString.Invariant($"      solver: level {aim.Level * 100f:F1} rise {aim.Rise * 100f:F1} bow {aim.Bow * 57.3f:F1}; lean left {ReachSolve.LeanLeft(stands, one[0], aim.Bow, aim.Shift(stands), 90f):F1} of {one[0].LeanMost:F0}, short {ReachSolve.Short(stands, one[0], aim) * 100f:F1}; coming bow {me.ReachComing.Bow * 57.3f:F1} shift {me.ReachComingShift * 100f:F1} lean left {ReachSolve.LeanLeft(stands, one[0], me.ReachComing.Bow, me.ReachComingShift, 90f):F1}, wanted lean {me.LeanWanted.Length() * 57.3f:F1}, arm {limb.ReachWorld * 100f:F0} from {Vector3.Distance(limb.ShoulderWorld, ask.World.Point) * 100f:F1}, room {stands.Room}"));
                }
            }
        }

        result.Held = asks.Count(a => a.Limb.Act is { World: not null, Phase: ActPhase.Held });
        result.Why = string.Join("; ", asks.Where(a => a.Limb.Act == null).Select(a => a.Limb.Ended ?? a.Limb.Refused ?? "nothing said"));

        // Dragged ten centimetres along the thing and back, as far as the mouse lets it.
        var (moving, first) = (asks[0], asks[0].Ask.World!);
        for (var t = 0f; t < 1.5f;)
        {
            var dt = Step(asks);
            t += dt;
            var spot = first.Point + along * (0.10f * size * MathF.Sin(t / 1.5f * MathF.Tau));
            if (LinkEngine.ThingWhyNot(moving.Limb, spot, first.Normal, 1f) == null)
                moving.Ask.World = first with { Point = spot };
            Watch(dt, ref result.Fastest);
            result.Dragged = MathF.Max(result.Dragged, MathF.Min(Off(moving.Limb, moving.Ask), 0.99f));
            if (trace)
                Console.WriteLine(FormattableString.Invariant($"    drag {t:F2} s: {(moving.Limb.Foot ? "foot" : "hand")} off {Off(moving.Limb, moving.Ask) * 100f:F1} cm, phase {moving.Limb.Act?.Phase}, gap {moving.Limb.Gap * 100f:F1}, shortfall {moving.Limb.Shortfall * 100f:F1}, from {moving.Limb.Act?.FromShare:F2}, sink {me.StanceSink * 100f:F1} aside {me.StanceAside * 100f:F1}"));
        }

        result.Begun = world.Notes.Count(note => note.Contains("takes hold of the world"));
        foreach (var (limb, _) in asks)
            limb.Asked = null;
        asks.Clear();
        for (var t = 0f; t < 2.5f;)
            t += Step(asks);
        for (var i = 0; i < stage.Before.Length; i++)
            result.Left = MathF.Max(result.Left, Vector3.Distance(fake.Now(NameAt(body, i, out var partial), partial).Pos, stage.Before[i].Pos));
        if (trace)
            Console.WriteLine($"{result.What}: held {result.Held} of {result.Asked}, {result.Why}\n  {string.Join("\n  ", world.Notes.TakeLast(12))}");
        return result;
    }

    private static string NameAt(SavedBody body, int index, out int partial)
    {
        partial = 0;
        while (partial + 1 < body.First.Length && index >= body.First[partial + 1])
            partial++;
        return body.Skeletons[partial].Names[index - body.First[partial]];
    }
}
