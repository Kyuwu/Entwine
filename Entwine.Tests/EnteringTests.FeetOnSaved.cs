using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> "feet-saved FOLDER INTO WORD": the two bodies of a saved scene, at rest and put face to face, one's feet on the other's penis; says how the legs and soles come out on real skeletons, and draws them. </summary>
    public static unsafe void FeetOnSavedScene(string folder, string into, string word)
    {
        var scene = ReadScene(folder);
        if (scene.Bodies.Count < 2)
        {
            Console.WriteLine("two bodies are needed");
            return;
        }

        var has = scene.Bodies.FindIndex(body => (body.Setup.Plugs ?? []).Any(p => p.Enabled && p.Template == PartTemplates.Plug));
        if (has < 0)
        {
            Console.WriteLine("nobody in the scene has a penis");
            return;
        }

        var (giverBody, takerBody) = (scene.Bodies[has == 0 ? 1 : 0], scene.Bodies[has]);
        foreach (var (name, drop, lower, away, both, kind) in new[] { ("seated-both", 0.42f, 0.12f, 0.62f, true, ActKind.Hold), ("seated-one", 0.42f, 0.12f, 0.62f, false, ActKind.Hold), ("seated-stroke", 0.42f, 0.12f, 0.62f, true, ActKind.Tap), ("standing-one", 0f, 0.08f, 0.75f, false, ActKind.Hold) })
        {
            using var giver = FakeOf(giverBody);
            using var taker = FakeOf(takerBody);
            giver.Skel->Transform.Position = new Vector3(0f, -drop, 0f);
            taker.Skel->Transform.Position = new Vector3(0f, -drop - lower, away);
            taker.Skel->Transform.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);

            var world = new World { HandsEnabled = true };
            world.Engine.AllowActs = true;
            world.Engine.AllowAdult = true;
            var a = world.Add(giver, "Giver", giverBody.Setup);
            var b = world.Add(taker, "Taker", takerBody.Setup);
            (a.IsLocal, b.Kin) = (true, Kin.Pair);
            a.Setup.Sockets = [];
            a.Setup.Plugs = [];
            b.Setup.Sockets = [];
            b.Setup.FeetToo = true;
            PartTemplates.SetAllow(b.Setup, PartTemplates.Shaft, Allow.Pet, true);
            PartTemplates.SetAllow(b.Setup, PartTemplates.Shaft, Allow.Grab, true);
            world.Run(3);
            var spot = b.Spots.FirstOrDefault(s => s.IsShaft && s.Found);
            if (spot == null)
            {
                Console.WriteLine($"{name}: no penis found as a place");
                continue;
            }

            var lengths = new Dictionary<string, float[]>();
            foreach (var s in new[] { "r", "l" })
            {
                Vector3[] at = [giver.Now($"j_asi_a_{s}").Pos, giver.Now($"j_asi_b_{s}").Pos, giver.Now($"j_asi_c_{s}").Pos, giver.Now($"j_asi_d_{s}").Pos, giver.Now($"j_asi_e_{s}").Pos];
                lengths[s] = [Vector3.Distance(at[0], at[1]), Vector3.Distance(at[1], at[2]), Vector3.Distance(at[2], at[3]), Vector3.Distance(at[3], at[4])];
            }

            var asks = new List<ActAsk>();
            foreach (var foot in a.Feet)
            {
                if (!both && !foot.IsRight)
                    continue;

                var ask = new ActAsk { Serial = 95000 + asks.Count, Kind = kind, Target = b, Spot = spot, Strength = 0.25f };
                (foot.Asked, _) = (ask, 0);
                asks.Add(ask);
            }

            var worstJump = 0f;
            var last = a.Feet.Select(f => f.ShownGripWorld).ToArray();
            for (var frame = 0; frame < 150; frame++)
            {
                foreach (var ask in asks)
                    ask.Quiet = 0f;
                world.Frame();
                for (var f = 0; f < a.Feet.Count; f++)
                {
                    if (frame > 0)
                        worstJump = MathF.Max(worstJump, Vector3.Distance(a.Feet[f].ShownGripWorld, last[f]));
                    last[f] = a.Feet[f].ShownGripWorld;
                }

                if (kind == ActKind.Tap && a.Feet[0].Act is { Phase: ActPhase.Stroke } stroking && stroking.Time > stroking.StrokeFor * 1.5f)
                    break;
            }

            Console.WriteLine($"{name}: {string.Join(" | ", world.Notes.Where(n => n.Contains("foot", StringComparison.OrdinalIgnoreCase)).TakeLast(4))}");
            foreach (var foot in a.Feet)
            {
                if (foot.Act == null)
                {
                    Console.WriteLine($"  {foot.Setup.Name}: does nothing");
                    continue;
                }

                var s = foot.IsRight ? "r" : "l";
                Vector3[] at = [giver.Now($"j_asi_a_{s}").Pos, giver.Now($"j_asi_b_{s}").Pos, giver.Now($"j_asi_c_{s}").Pos, giver.Now($"j_asi_d_{s}").Pos, giver.Now($"j_asi_e_{s}").Pos];
                var stretched = 0f;
                for (var i = 0; i < 4; i++)
                    stretched = MathF.Max(stretched, MathF.Abs(Vector3.Distance(at[i], at[i + 1]) - lengths[s][i]));
                var (first, second) = (DeformMath.AngleDegrees(at[1] - at[0], at[2] - at[1]), DeformMath.AngleDegrees(at[2] - at[1], at[3] - at[2]));
                var along = LinkEngine.ShaftNearest(spot, foot.ShownGripWorld);
                var here = LinkEngine.ShaftAt(spot, along);
                var gap = Vector3.Distance(foot.ShownGripWorld, here.At) - here.Radius;
                var (sole, toes) = FootActTests.Lies(giver, foot);
                var faces = DeformMath.AngleDegrees(sole, here.At - foot.ShownGripWorld);
                var ankle = DeformMath.AngleDegrees(giver.World(at[4]) - giver.World(at[3]), giver.World(at[3]) - giver.World(at[2]));
                var knee = giver.World(at[1]);
                Console.WriteLine(FormattableString.Invariant($"  {foot.Setup.Name}: {foot.Act.Phase}, sole {gap * 1000f:F1} mm off the skin at {along * 100f:F1} of {spot.ShaftLength * 100f:F1} cm, facing it {faces:F0} degrees off; knee bends {first:F0}+{second:F0} degrees, knee at {knee.X:F2} {knee.Y:F2} {knee.Z:F2}; foot against the shin {ankle:F0} degrees (at rest {AnkleAtRest(giverBody, s):F0}); leg lengths {stretched * 1000f:F2} mm off; toes point {toes.X:F2} {toes.Y:F2} {toes.Z:F2}; weight {foot.Weight:F2}"));
            }

            Console.WriteLine(FormattableString.Invariant($"  biggest move of a sole in one frame {worstJump * 100f:F1} cm"));
            FootActTests.Picture(giver, taker, a, spot, into, $"feet-saved-{name}", word, $"{name}: real skeletons at rest");
        }
    }

    private static float AnkleAtRest(SavedBody body, string side)
    {
        if (!body.At.TryGetValue($"j_asi_c_{side}", out var shin) || !body.At.TryGetValue($"j_asi_d_{side}", out var ankle) || !body.At.TryGetValue($"j_asi_e_{side}", out var toes))
            return 0f;

        return DeformMath.AngleDegrees(body.RestModel[toes].Pos - body.RestModel[ankle].Pos, body.RestModel[ankle].Pos - body.RestModel[shin].Pos);
    }
}
