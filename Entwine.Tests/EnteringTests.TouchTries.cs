using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> "touch-list FOLDER SCENE OUT [many=N]": the files of a spread of animations for two, both ways round, for the two bodies of a saved scene. Looking through the mods takes long; the
    /// tries read only this. </summary>
    internal static int TouchList(string folder, string scenePath, string into, string[] args)
    {
        using var library = AnimsPlay.Library(folder);
        var scene = ReadScene(scenePath);
        var me = Math.Max(scene.Bodies.FindIndex(b => b.Local), 0);
        int[] kinds = [scene.Bodies[me].Kind, scene.Bodies[me == 0 ? 1 : 0].Kind];
        var many = int.Parse(args.FirstOrDefault(a => a.StartsWith("many=", StringComparison.Ordinal))?[5..] ?? "60", CultureInfo.InvariantCulture);
        var all = library.Tiles.Where(t => t.People == 2).OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
        var picked = all.Where((_, i) => i % Math.Max(all.Count / many, 1) == 0).Concat(all.Where(t => t.Id == "54f099e322493acb")).Distinct().ToList();
        var lines = new List<string>();
        foreach (var tile in picked)
        {
            var opposite = tile.OwnSpots ? new PairView(PreviewOf(library, tile), true).Opposite : null;
            foreach (var turned in new[] { false, true })
            {
                var files = library.FilesFor(tile, turned ? [kinds[1], kinds[0]] : kinds).Files;
                if (files.All(f => f != null))
                    lines.Add(string.Join('\t', tile.Id, tile.Adult, opposite?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty, turned, files[0], files[1]));
            }
        }

        File.WriteAllLines(into, lines);
        Console.WriteLine($"{picked.Count} of {all.Count} animations, {lines.Count} ways");
        return 0;
    }

    /// <summary> How an arm stands, against the skeleton as it was made: how far the elbow is bent and how far off the way an elbow bends, how far the hand is bent against the forearm, and how far
    /// it is wrung about it from the upper arm on; all in degrees. </summary>
    private readonly record struct ArmLook(float Bent, float Hinge, float Wrist, float Wrung)
    {
        public const float BentMost = 155f, HingeMost = 45f, WristMost = 85f, WrungMost = 125f;

        /// <summary> What looks broken about it that the animation does not do by itself. </summary>
        public string Broken(in ArmLook own)
            => Bent > MathF.Max(BentMost, own.Bent + 3f) ? "elbow folded shut" : MathF.Abs(Hinge) > MathF.Max(HingeMost, MathF.Abs(own.Hinge) + 10f) ? "elbow bends the wrong way"
                : Wrist > MathF.Max(WristMost, own.Wrist + 5f) ? "wrist bent too far" : MathF.Abs(Wrung) > MathF.Max(WrungMost, MathF.Abs(own.Wrung) + 10f) ? "forearm wrung" : string.Empty;

        public static ArmLook Of(SavedBody body, Xform[] pose, bool right)
        {
            var s = right ? "r" : "l";
            var (u, l, h) = (body.At[$"j_ude_a_{s}"], body.At[$"j_ude_b_{s}"], body.At[$"j_te_{s}"]);
            var rest = body.RestModel;
            Vector3 In(Xform[] at, int bone, Vector3 way) => Vector3.Normalize(Vector3.Transform(way, Quaternion.Conjugate(at[bone].Rot)));
            var (up0, fore0) = (In(rest, u, rest[l].Pos - rest[u].Pos), In(rest, u, rest[h].Pos - rest[l].Pos));
            var (up, fore) = (In(pose, u, pose[l].Pos - pose[u].Pos), In(pose, u, pose[h].Pos - pose[l].Pos));
            var (made, now) = (fore0 - up * Vector3.Dot(fore0, up), fore - up * Vector3.Dot(fore, up));
            var bent = DeformMath.AngleDegrees(up, fore);
            var hinge = bent > 25f && made.LengthSquared() > 1e-6f && now.LengthSquared() > 1e-6f
                ? MathF.Atan2(Vector3.Dot(Vector3.Cross(Vector3.Normalize(made), Vector3.Normalize(now)), up), Vector3.Dot(Vector3.Normalize(made), Vector3.Normalize(now))) * 57.29578f : 0f;

            var axis = In(rest, l, rest[h].Pos - rest[l].Pos);
            var (elbow, elbowTwist) = Parts(Quaternion.Conjugate(Between(rest, u, l)) * Between(pose, u, l), axis);
            var (wrist, wristTwist) = Parts(Between(pose, l, h) * Quaternion.Conjugate(Between(rest, l, h)), axis);
            _ = elbow;
            return new ArmLook(bent, hinge, wrist, MathF.IEEERemainder(elbowTwist + wristTwist, 360f));

            static Quaternion Between(Xform[] at, int from, int to) => Quaternion.Normalize(Quaternion.Conjugate(at[from].Rot) * at[to].Rot);
        }

        /// <summary> A turn as a swing and a twist about an axis, in degrees. </summary>
        private static (float Swing, float Twist) Parts(Quaternion turn, Vector3 axis)
        {
            turn = Quaternion.Normalize(turn);
            var along = Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis);
            var twist = MathF.IEEERemainder(2f * MathF.Atan2(along, turn.W) * 57.29578f, 360f);
            var swing = Quaternion.Normalize(turn * Quaternion.Conjugate(Quaternion.CreateFromAxisAngle(axis, twist / 57.29578f)));
            return (2f * MathF.Acos(Math.Min(1f, MathF.Abs(swing.W))) * 57.29578f, twist);
        }
    }

    private sealed class TouchTry
    {
        public string What = string.Empty, On = string.Empty, Broken = string.Empty, Why = string.Empty;
        public bool Foot, Asked, Held;
        public float Off, Through, Fastest, Knee;
        public int Seed;
    }

    /// <summary> "touch-tries LIST SCENE [seed=N] [each=N] [case=N] [limb=hand|foot] [on=skin|thing]": hands and feet put on somebody's skin, on a seat and on the floor in the animations of a list,
    /// as the mouse would; whether they stay there and what looks broken. </summary>
    internal static int TouchTries(string list, string scenePath, string[] args)
    {
        string Arg(string name, string otherwise) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..] ?? otherwise;

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var lines = File.ReadAllLines(list).Select(l => l.Split('\t')).ToList();
        var scene = ReadScene(scenePath);
        var me = Math.Max(scene.Bodies.FindIndex(b => b.Local), 0);
        int[] who = [me, me == 0 ? 1 : 0];
        var skins = new BodySurface?[2];
        using (var first = new PlayedStage(scene, who, null, false))
        {
            first.Step(1f / 60f);
            for (var b = 0; b < 2; b++)
                skins[b] = SkinAsInGame(scene, first.Bodies[b], first.World.Members[b]);
        }

        var (seed, each, only) = (int.Parse(Arg("seed", "1")), int.Parse(Arg("each", "40")), int.Parse(Arg("case", "-1")));
        var reader = new ClipReader();
        for (var n = 0; n < each; n++)
        {
            var mine = only >= 0 ? only : seed * 10000 + n;
            if (PlayTouch(scene, who, skins, lines, reader, mine, Arg("limb", string.Empty), Arg("on", string.Empty), args.Contains("trace")) is { } one)
                Say(one);
            if (only >= 0)
                break;
        }

        Console.WriteLine($"{clock.Elapsed.TotalSeconds:F0} s");
        return 0;

        static void Say(TouchTry one)
        {
            Console.WriteLine(string.Join('\t', "try", one.Foot ? "foot" : "hand", one.On, one.Asked ? one.Held ? "held" : "lost" : "no spot", one.Broken.Length > 0 ? one.Broken : "fine",
                FormattableString.Invariant($"{one.Off * 100f:F1}\t{one.Through * 100f:F1}\t{one.Fastest:F0}\t{one.Seed}\t{one.What}\t{one.Why}")));
        }
    }

    private static TouchTry? PlayTouch(SavedScene scene, int[] who, BodySurface?[] skins, List<string[]> lines, ClipReader reader, int seed, string limbs, string on, bool trace)
    {
        var random = new Random(seed);
        float Between(float low, float high) => low + (high - low) * random.NextSingle();
        var line = lines[random.Next(lines.Count)];
        var (adult, turned) = (bool.Parse(line[1]), bool.Parse(line[3]));
        float? opposite = line[2].Length > 0 ? float.Parse(line[2], CultureInfo.InvariantCulture) : null;
        PlayedPart? one, two;
        try
        {
            (one, two) = (OpenPart(reader, line[4], adult), OpenPart(reader, line[5], adult));
        }
        catch (InvalidDataException)
        {
            // Longer than what a pair is sent, which this way of opening goes by.
            return null;
        }

        if (one == null || two == null)
            return null;

        using var stage = new PlayedStage(scene, who, skins, true);
        ClipBody[] wearers = [stage.BonesOf(0), stage.BonesOf(1)];
        AnimRole Role(PlayedPart part, int b) => new(part.Motion, part.Body, wearers[b], stage.Roots[b].Scale.Y, !adult);
        if (FittedMotion.For(turned ? [Role(one, 1), Role(two, 0)] : [Role(one, 0), Role(two, 1)], opposite, turned ? 1 : 0) is not { } fitted)
            return null;

        stage.Play.Start(turned ? [fitted[1], fitted[0]] : fitted);
        var (me, them) = (stage.World.Members[0], stage.World.Members[1]);
        (me.Setup.LeanOver, them.Setup.FeetToo) = (random.Next(2) == 0, true);
        var pace = random.Next(3) switch { 0 => 1f / 30f, 1 => 1f / 60f, _ => 1f / 100f };
        for (var t = 0f; t < 1.4f; t += pace)
            stage.Step(pace);

        var foot = limbs.Length > 0 ? limbs == "foot" : random.Next(2) == 0;
        var thing = on.Length > 0 ? on == "thing" : random.Next(3) == 0;
        var right = random.Next(2) == 0;
        var limb = (foot ? me.Feet : me.Hands).First(l => (l.Foot || l.Standard) && l.IsRight == right);
        var result = new TouchTry { Seed = seed, Foot = foot, On = thing ? "thing" : "skin" };
        var engine = stage.World.Engine;
        ActAsk? ask = null;
        var where = string.Empty;
        if (thing)
        {
            // The floor they stand on, or a seat under them, and a spot in arm's or leg's length.
            var hips = 0.5f * (me.Feet[0].ShoulderPlain + me.Feet[1].ShoulderPlain);
            var floor = stage.Roots[0].Pos.Y;
            var seat = hips.Y - floor < 0.65f ? floor : hips.Y - Between(0.1f, 0.25f);
            var (box, half) = (Matrix4x4.CreateRotationY(Between(0f, 3f)) * Matrix4x4.CreateTranslation(hips with { Y = seat - 0.2f }), new Vector3(1.6f, 0.2f, 0.5f));
            WorldProbe.Ray ray = (from, way, reach) =>
            {
                var met = seat > floor ? WorldProbe.Box(from, way, reach, box, half) : null;
                var down = way.Y < -1e-4f ? (floor - from.Y) / way.Y : -1f;
                var flat = down >= 0f && down <= reach ? new WorldProbe.Met(from + way * down, Vector3.UnitY, default, default, default, 1) : (WorldProbe.Met?)null;
                return met is { } a && (flat is not { } b || Vector3.Distance(a.Point, from) < Vector3.Distance(b.Point, from)) ? a : flat;
            };
            var pick = new ThingPick(ray) { Own = me, Right = me.Hands.FirstOrDefault(h => h.Standard && h.IsRight), Left = me.Hands.FirstOrDefault(h => h.Standard && !h.IsRight), Feet = foot };
            if (foot)
                (pick.Right, pick.Left) = (me.Feet.FirstOrDefault(f => f.IsRight), me.Feet.FirstOrDefault(f => !f.IsRight));
            pick.Bodies.Add(me);
            for (var k = 0; k < 6 && ask == null; k++)
            {
                var at = hips + Vector3.Transform(new Vector3(0f, 0f, Between(0.15f, 0.9f)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, Between(0f, 6.28f)));
                var eye = at + new Vector3(0f, 2.2f, 0f);
                if (!pick.Find(eye, -Vector3.UnitY, past: true, out var spot, out _))
                    continue;
                var to = pick.Drag(spot, limb, null, null, default);
                result.Why = to.Why ?? string.Empty;
                if (to.Why == null)
                    ask = new ActAsk { Serial = seed + 7, Kind = ActKind.Hold, Target = engine.Things, Spot = engine.Thing, World = new WorldPlace(to.Spot.Point, to.Spot.Normal, Vector3.Zero) { Wall = to.Spot.Wall, Edge = to.Spot.Edge }, Strength = 1f };
            }

            where = seat > floor ? "seat" : "floor";
        }
        else
        {
            var map = new SkinMap();
            engine.BuildSkin(me, them, hold: true, map);
            for (var k = 0; k < 6 && ask == null && map.Count > 0; k++)
            {
                var node = random.Next(map.Count);
                if (map.Nodes[node].Spot.IsShaft)
                    continue;
                var at = map.Clamp(node, new Vector2(Between(-1f, 1f), Between(-1f, 1f)) * map.Nodes[node].Radius, out _);
                if (!(map.At(node, at) is { } skin && LinkEngine.SkinGets(limb, them, map.Nodes[node].Spot, skin.At) && !LinkEngine.FarSideFor(limb, them, map.Nodes[node].Spot, skin.At)) && !LinkEngine.SkinNearer(limb, them, map, ref node, ref at))
                    continue;
                where = map.Nodes[node].Spot.Setup.Name;
                ask = new ActAsk { Serial = seed + 7, Kind = ActKind.Hold, Target = them, Spot = map.Nodes[node].Spot, On = at, Strength = 1f };
            }
        }

        result.What = $"{line[0]}{(turned ? " turned" : string.Empty)}, {limb.Setup.Name} on {where}{(me.Setup.LeanOver ? ", leans" : string.Empty)}";
        if (ask == null)
            return result;

        TouchSkin?[] real = [skins[0]?.WholeSkin is { } a0 ? new TouchSkin(a0) : null, skins[1]?.WholeSkin is { } b0 ? new TouchSkin(b0) : null];
        var stamp = 0;
        var s = limb.IsRight ? "r" : "l";
        float Deep()
        {
            // How far under the other's skin the limb runs, but for its end that lies on it.
            if (real[1] is not { } theirs || !stage.World.Editors[1].Ready || !theirs.Begin(stage.World.Editors[1], ++stamp))
                return 0f;
            var deep = 0f;
            var (knee, end) = foot ? (stage.Fakes[0].WorldNow($"j_asi_b_{s}"), stage.Fakes[0].WorldNow($"j_asi_d_{s}")) : (stage.Fakes[0].WorldNow($"j_ude_b_{s}"), stage.Fakes[0].WorldNow($"j_te_{s}"));
            for (var k = 0; k <= 4; k++)
                deep = MathF.Max(deep, -theirs.Distance(Vector3.Lerp(knee, end, 0.17f * k), out _, TouchSkin.SkipArms));
            return deep;
        }

        var ownDeep = 0f;
        stage.World.AfterStep = () => ownDeep = MathF.Max(ownDeep, Deep());
        for (var t = 0f; t < 0.4f; t += pace)
            stage.Step(pace);

        (result.Asked, limb.Asked) = (true, ask);
        var (last, time) = (limb.ShownGripWorld, 0f);
        stage.World.AfterStep = () =>
        {
            if (time < 2f)
                return;
            result.Through = MathF.Max(result.Through, Deep() - ownDeep);
            result.Off = MathF.Max(result.Off, limb.Act is { Phase: ActPhase.Held } ? MathF.Max(limb.Gap - MathF.Max(limb.LieLift, 0f), 0f) : 0f);
        };
        var broken = new Dictionary<string, int>();
        var bones = foot ? new[] { $"j_asi_a_{s}", $"j_asi_b_{s}" } : [$"j_ude_a_{s}", $"j_ude_b_{s}"];
        var was = new Quaternion?[2];
        for (; time < 3f; time += pace)
        {
            ask.Quiet = 0f;
            stage.Step(pace);
            var now = NowOf(stage.Fakes[0], stage.Bodies[0]);
            for (var i = 0; i < 2; i++)
            {
                // How fast a bone turns past what the animation does.
                var bone = stage.Bodies[0].At[bones[i]];
                var added = Quaternion.Normalize(now[bone].Rot * Quaternion.Conjugate(stage.Found[0][bone].Rot));
                if (was[i] is { } before)
                {
                    var speed = 2f * MathF.Acos(Math.Min(1f, MathF.Abs(Quaternion.Dot(before, added)))) * 57.29578f / pace;
                    result.Fastest = MathF.Max(result.Fastest, speed);
                    if (trace && speed > 700f)
                        Console.WriteLine(FormattableString.Invariant($"  FAST {time:F2} {bones[i]} {speed:F0} deg/s ({speed * pace:F0} in a frame) {limb.Act?.Phase} weight {limb.Weight:F2} from {limb.Act?.FromShare:F2} hinge {limb.HingeNow * 57.3f:F0} was turned {limb.HingeTurned * 57.3f:F0} easy {limb.EasyTurning * 57.3f:F0} steer {limb.SteerEased * 57.3f:F0} swing {limb.Swing:F0} short {limb.Shortfall * 100f:F1}"));
                }
                was[i] = added;
            }

            if (time < 2f || limb.Act is not { Phase: ActPhase.Held })
                continue;
            var how = string.Empty;
            if (!foot)
            {
                var (look, own) = (ArmLook.Of(stage.Bodies[0], now, limb.IsRight), ArmLook.Of(stage.Bodies[0], stage.Found[0], limb.IsRight));
                how = look.Broken(own);
                if (trace)
                    Console.WriteLine(FormattableString.Invariant($"  {time:F2}: bent {look.Bent:F0} hinge {look.Hinge:F0} wrist {look.Wrist:F0} wrung {look.Wrung:F0} {how} gap {limb.Gap * 100f:F1} hinge turned {limb.HingeTurned * 57.3f:F0} steer {limb.SteerEased * 57.3f:F0} said {limb.SteerSaid * 57.3f:F0} turning {limb.EasyTurning * 57.3f:F0}"));
            }
            else
            {
                // The knee in its own chest or belly.
                Vector3 At(string name) => now[stage.Bodies[0].At[name]].Pos;
                var (low, top, knee) = (At("j_kosi"), At("j_sebo_c"), At($"j_asi_b_{s}"));
                var along = Math.Clamp(Vector3.Dot(knee - low, top - low) / Vector3.DistanceSquared(top, low), 0f, 1f);
                var apart = Vector3.Distance(knee, low + (top - low) * along);
                how = apart < 0.13f ? "knee in its own body" : string.Empty;
                if (trace)
                    Console.WriteLine(FormattableString.Invariant($"  {time:F2}: forward {limb.LegShown.Flex * 57.3f:F0} out {limb.LegShown.Out * 57.3f:F0} roll {limb.LegShown.Roll * 57.3f:F0} knee {limb.LegShown.Bend * 57.3f:F0}, knee {apart * 100f:F0} cm off its own spine, {how} gap {limb.Gap * 100f:F1}; wanted forward {limb.LegSolved.Flex * 57.3f:F0} out {limb.LegSolved.Out * 57.3f:F0} roll {limb.LegSolved.Roll * 57.3f:F0} knee {limb.LegSolved.Bend * 57.3f:F0}, short {limb.Shortfall * 100f:F1}, waits {limb.LegHeld:F2}, slid {limb.Act.Yield * 100f:F0} {limb.Act.YieldWorld * 100f:F0}, through {Deep() * 100f:F1} was {ownDeep * 100f:F1}, hip to place {Vector3.Distance(limb.ShoulderWorld, limb.Act.Point) * 100f:F0}"));
            }

            if (how.Length > 0)
                broken[how] = broken.GetValueOrDefault(how) + 1;
        }

        result.Held = limb.Act is { Phase: ActPhase.Held } act && act.Serial == ask.Serial;
        if (broken.Count > 0)
            result.Broken = broken.MaxBy(b => b.Value).Key;
        if (!result.Held)
            result.Why = limb.RefusedSerial == ask.Serial ? $"refused: {limb.Refused}" : $"ended: {limb.Ended}";
        return result;
    }
}
