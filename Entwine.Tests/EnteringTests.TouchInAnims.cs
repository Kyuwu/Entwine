using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> "touch-anims FOLDER SCENE [name=Chair 14,..] [other=LABEL] [parts=both|first|second] [up=CM] [each=N]": two saved bodies in an animation of the mods. For every spot on the
    /// other's skin, and every spot of a seat under them, whether the first one's hands and feet get there as the mouse asks it, and what keeps them off. </summary>
    internal static int TouchInAnims(string folder, string scenePath, string[] args)
    {
        string Arg(string name, string otherwise) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..] ?? otherwise;
        if (!Directory.Exists(AnimsFind.Mods))
            return 1;

        var clock = System.Diagnostics.Stopwatch.StartNew();
        using var library = AnimsPlay.Library(folder);
        var listed = clock.Elapsed.TotalSeconds;
        var scene = ReadScene(scenePath);
        var me = Math.Max(scene.Bodies.FindIndex(b => b.Local), 0);
        var other = scene.Bodies.FindIndex(b => !b.Local && b.Label.Contains(Arg("other", string.Empty), StringComparison.OrdinalIgnoreCase));
        int[] who = [me, other];
        var skins = new BodySurface?[2];
        using (var first = new PlayedStage(scene, who, null, false))
        {
            first.Step(1f / 60f);
            for (var b = 0; b < 2; b++)
                skins[b] = SkinAsInGame(scene, first.Bodies[b], first.World.Members[b]);
        }

        var skinned = clock.Elapsed.TotalSeconds;
        var names = Arg("name", "Chair 14").Split(',');
        var tiles = names is ["*"] ? library.Tiles.Where(t => t.People == 2).Where((_, i) => i % int.Parse(Arg("each", "15")) == 0).ToList()
            : names.Select(n => library.Tiles.FirstOrDefault(t => t.People == 2 && (t.Id == n || (t.Adult ? t.Anim.Cover : t.Name) == n))).OfType<AnimTile>().ToList();
        if (Arg("chunk", string.Empty).Split('/') is [var nth, var of])
            tiles = [.. tiles.Where((_, i) => i % int.Parse(of) == int.Parse(nth))];
        var sum = new TouchTally();
        foreach (var tile in tiles)
        {
            foreach (var parts in Arg("parts", "second") switch { "both" => new[] { new[] { 0, 1 }, [1, 0] }, "first" => [[0, 1]], _ => [[1, 0]] })
            {
                using var stage = new PlayedStage(scene, who, skins, true);
                AnimBody[] bodies = [new(stage.BonesOf(0), stage.Roots[0].Scale.Y, true), new(stage.BonesOf(1), stage.Roots[1].Scale.Y, true)];
                if (AnimCast.Open(library, tile, bodies, parts, AnimsClipWord.Dressed, out var why) is not { } cast)
                {
                    Console.WriteLine($"{Shown(tile)}: {why}");
                    continue;
                }

                stage.Roots[1].Pos += new Vector3(0f, float.Parse(Arg("up", "0"), System.Globalization.CultureInfo.InvariantCulture) / 100f, 0f);
                stage.World.Engine.AllowSelfActs = true;
                stage.World.Members[1].Setup.FeetToo = true;
                stage.Play.Start(cast);
                for (var k = 0; k < 90; k++)
                    stage.Step(1f / 60f);

                if (args.Contains("detail"))
                    SkinDetail(stage);
                var one = new TouchTally();
                for (var at = 0; at < 4; at++)
                {
                    for (var k = 0; k < 17; k++)
                        stage.Step(1f / 60f);
                    AskSkin(stage, one);
                    AskSeat(stage, one);
                }

                if (tiles.Count <= 4)
                    one.Say($"{Shown(tile)}, you are the {(parts[0] == 0 ? "first" : "second")}");
                sum.Add(one);
            }
        }

        if (tiles.Count > 4)
            sum.Say($"{tiles.Count} animations");
        if (Nears.Count > 0)
            Console.WriteLine(FormattableString.Invariant($"looking for the nearest spot: {Nears.Order().ElementAt(Nears.Count / 2):F2} ms in the middle, {Nears.Order().ElementAt((int)(Nears.Count * 0.95)):F2} at 95 in 100, {Nears.Max():F1} most"));
        Console.WriteLine(FormattableString.Invariant($"list {listed:F0} s, skins {skinned - listed:F0} s, the rest {clock.Elapsed.TotalSeconds - skinned:F0} s"));
        return 0;
    }

    /// <summary> How often each limb gets to spots of a place, and what keeps it off. </summary>
    private sealed class TouchTally
    {
        private readonly SortedDictionary<string, SortedDictionary<string, int>> counts = new(StringComparer.Ordinal);

        public void Count(string what, string how)
        {
            var row = counts.TryGetValue(what, out var had) ? had : counts[what] = new(StringComparer.Ordinal);
            row[how] = row.GetValueOrDefault(how) + 1;
        }

        public void Add(TouchTally other)
        {
            foreach (var (what, row) in other.counts)
            foreach (var (how, n) in row)
            {
                var mine = counts.TryGetValue(what, out var had) ? had : counts[what] = new(StringComparer.Ordinal);
                mine[how] = mine.GetValueOrDefault(how) + n;
            }
        }

        public void Say(string title)
        {
            Console.WriteLine($"== {title}");
            foreach (var (what, row) in counts)
            {
                var all = row.Values.Sum();
                Console.WriteLine($"  {what,-34} {all,5}: {string.Join(", ", row.OrderByDescending(r => r.Value).Select(r => $"{r.Key} {100f * r.Value / all:F0} %"))}");
            }
        }
    }

    /// <summary> Every spot of the other's skin a few centimetres apart, asked as ActInput does. </summary>
    private static void AskSkin(PlayedStage stage, TouchTally tally)
    {
        var (me, them) = (stage.World.Members[0], stage.World.Members[1]);
        var map = new SkinMap();
        stage.World.Engine.BuildSkin(me, them, hold: true, map);
        for (var node = 0; node < map.Count; node++)
        {
            var place = map.Nodes[node];
            if (place.Spot.IsShaft)
                continue;

            var name = place.Spot.Setup.Template;
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
            {
                var on = map.Clamp(node, new Vector2(x, y) * place.Radius * 0.8f, out _);
                if (map.At(node, on) is not { } skin)
                    continue;

                var (hands, feet) = (false, false);
                foreach (var limb in me.Limbs)
                {
                    if (!limb.Found || !(limb.Foot || limb.Standard))
                        continue;

                    var how = SkinWhy(limb, them, place.Spot, skin.At);
                    if (how != "yes")
                    {
                        var (near, there) = (node, on);
                        var began = System.Diagnostics.Stopwatch.GetTimestamp();
                        if (LinkEngine.SkinNearer(limb, them, map, ref near, ref there))
                            how = map.At(near, there) is { } to && Vector3.Distance(to.At, skin.At) is var off ? off < 0.1f ? "yes, within 10 cm" : off < 0.2f ? "yes, within 20 cm" : "yes, within 35 cm" : how;
                        Nears.Add(System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                    }

                    (hands, feet) = (hands || (!limb.Foot && how.StartsWith("yes")), feet || (limb.Foot && how.StartsWith("yes")));
                    tally.Count($"skin, {(limb.Foot ? "foot" : "hand")}, {name}", how);
                    tally.Count($"skin, {(limb.Foot ? "foot" : "hand")}, all", how);
                }

                tally.Count("skin, any limb", hands && feet ? "both" : hands ? "hand only" : feet ? "foot only" : "none");
            }
        }
    }

    /// <summary> For each place on the other: how far it is from each hip, how far the sole stays from it, and how the leg stands at the nearest it gets. </summary>
    private static void SkinDetail(PlayedStage stage)
    {
        var (me, them) = (stage.World.Members[0], stage.World.Members[1]);
        foreach (var foot in me.Feet)
        {
            var w = foot.Leg.Was;
            Console.WriteLine($"  {foot.Setup.Name} as the animation has it: {Angles(w)}; roll may go {foot.Leg.RollLow * 57.3f:F0}..{foot.Leg.RollHigh * 57.3f:F0}");
        }

        foreach (var spot in them.Spots.Where(s => s.Found && !s.IsShaft).OrderBy(s => s.Setup.Name))
        {
            foreach (var foot in me.Feet)
            {
                var leg = foot.Leg;
                leg.HasOther = false;
                var from = spot.WorldPos - foot.ShoulderPlain;
                Vector3 Way(Vector3 way) => Vector3.Normalize(foot.LegSpace.ToWorld(leg.Hip + way) - foot.LegSpace.ToWorld(leg.Hip));
                var found = LegSolve.Nearest(leg, new LegGoal { SoleAt = foot.LegSpace.ToModel(spot.WorldPos) }, 30);
                Console.WriteLine(FormattableString.Invariant($"  {spot.Setup.Name,-18} {(foot.IsRight ? "R" : "L")} {from.Length() * 100f,4:F0} cm (out {Vector3.Dot(from, Way(leg.Outward)) * 100f:F0} up {Vector3.Dot(from, Way(leg.Up)) * 100f:F0} ahead {Vector3.Dot(from, Way(leg.Front)) * 100f:F0}), misses {found.Short * foot.LegSpace.WorldPerModel * 100f,4:F1} cm at {Angles(found.Angles)}"));
            }
        }

        static string Angles(in LegAngles a) => FormattableString.Invariant($"forward {a.Flex * 57.3f:F0} out {a.Out * 57.3f:F0} roll {a.Roll * 57.3f:F0} knee {a.Bend * 57.3f:F0}");
    }

    private static readonly List<double> Nears = [];

    private static string SkinWhy(HandState limb, Member them, SpotState spot, Vector3 at)
    {
        if (LinkEngine.Reaches(limb, at, 1f))
            return LinkEngine.FarSideFor(limb, them, spot, at) ? "far side" : "yes";
        if (!limb.Foot)
            return LinkEngine.ArmWay(limb, at, keep: false) ?? "too far";
        if (Vector3.Distance(limb.ShoulderPlain, at) > limb.ReachWorld)
            return "too far";
        if (LinkEngine.FootShort(limb, at, alone: true) <= 0.02f)
            return "the other leg";
        return TooNear(limb, at) ? "too near the hip" : "the leg's joints";
    }

    /// <summary> True for a point nearer the hip than a sole comes with the knee bent all it goes. </summary>
    private static bool TooNear(HandState foot, Vector3 at)
        => Vector3.Distance(foot.ShoulderPlain, at) < (LegSolve.Reach(foot.Leg.Thigh, foot.Leg.Piece, foot.Leg.Shin, LegSolve.BendMost) - foot.Leg.InFoot.Length()) * foot.LegSpace.WorldPerModel;

    /// <summary> A seat as far under them as the lower one's hips have it, seen from all round: what the mouse on it comes to. </summary>
    private static void AskSeat(PlayedStage stage, TouchTally tally)
    {
        var (me, them) = (stage.World.Members[0], stage.World.Members[1]);
        Vector3 Hips(Member of) => 0.5f * (of.Feet[0].ShoulderPlain + of.Feet[1].ShoulderPlain);
        var middle = Hips(me);
        var top = MathF.Min(middle.Y, Hips(them).Y) - 0.11f;
        var (box, half) = (Matrix4x4.CreateRotationY(0.7f) * Matrix4x4.CreateTranslation(middle with { Y = top - 0.2f }), new Vector3(1.6f, 0.2f, 0.45f));
        WorldProbe.Ray ray = (from, way, reach) => WorldProbe.Box(from, way, reach, box, half);
        HandState? Of(List<HandState> limbs, bool right) => limbs.FirstOrDefault(l => l.Found && (l.Foot || l.Standard) && l.IsRight == right);
        for (var turn = 0; turn < 8; turn++)
        {
            var eye = middle + Vector3.Transform(new Vector3(0f, 1.6f, 2.4f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn * MathF.PI / 4f));
            for (var x = -4; x <= 4; x++)
            for (var z = -4; z <= 4; z++)
            {
                var goal = middle with { Y = top } + new Vector3(x, 0f, z) * 0.15f;
                if (Vector2.Distance(new(goal.X, goal.Z), new(middle.X, middle.Z)) > 0.75f)
                    continue;

                var pick = new ThingPick(ray) { Own = me, Right = Of(me.Hands, true), Left = Of(me.Hands, false), RightFoot = Of(me.Feet, true), LeftFoot = Of(me.Feet, false) };
                pick.Bodies.AddRange([me, them]);
                var way = Vector3.Normalize(goal - eye);
                if (ray(eye, way, 10f) == null)
                    continue;
                if (!pick.Find(eye, way, past: false, out var spot, out _))
                {
                    tally.Count("seat, the mouse", "a body before it");
                    continue;
                }

                var hit = pick.Aim(spot, both: false);
                var could = new[] { pick.RightFoot, pick.LeftFoot }.Any(f => f != null && LinkEngine.ThingWhyNot(f, spot.Point, spot.Normal, 1f) == null);
                tally.Count("seat, the mouse", hit.InReach ? hit.Feet ? "a foot goes" : "a hand goes" : could ? "none, though a foot gets there" : $"none ({hit.RightWhy}; {hit.LeftWhy})");
                foreach (var foot in me.Feet)
                {
                    var short_ = LinkEngine.ThingWhyNot(foot, spot.Point, spot.Normal, 1f);
                    tally.Count("seat, a foot by itself", short_ == null ? "yes" : Vector3.Distance(foot.ShoulderPlain, spot.Point) > foot.ReachWorld ? "too far"
                        : LinkEngine.FootShort(foot, spot.Point, alone: true) <= 0.02f ? short_ : TooNear(foot, spot.Point) ? "too near the hip" : "the leg's joints");
                }
            }
        }
    }
}
