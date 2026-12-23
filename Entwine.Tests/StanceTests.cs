using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The hips going after a foot put on a thing: by arithmetic on the made-up body's legs, then a standing foot put aside on a floor,
/// the other foot staying where it stands. </summary>
internal static class StanceTests
{
    private const float Length = 0.782756f;
    private static readonly Vector3 Up = Vector3.UnitY, Front = Vector3.UnitZ;
    private static int serial = 97000;

    public static void Run(T t)
    {
        Arithmetic(t);
        Eased(t);
        FootAside(t);
        BothUp(t);
    }

    /// <summary> One foot up on a step 20 cm high stands there; the other foot up on it too would leave nothing on the ground to stand on, so it is not put there. </summary>
    private static void BothUp(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        var me = world.Add(body, "Aria");
        (me.IsLocal, me.Setup.Sockets, me.Setup.Plugs) = (true, [], []);
        world.Run(3);

        var (right, left) = (me.Feet.First(f => f.IsRight), me.Feet.First(f => !f.IsRight));
        ActAsk Step(HandState foot, float aside) => new() { Serial = ++serial, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing,
            World = new WorldPlace(foot.GripWorld + new Vector3(aside, 0.20f, 0.10f), Vector3.UnitY, Vector3.Zero), Strength = 1f };
        var up = Step(right, -0.05f);
        right.Asked = up;
        for (var k = 0; k < 90; k++)
        {
            up.Quiet = 0f;
            world.Frame();
        }

        var second = Step(left, 0.05f);
        left.Asked = second;
        for (var k = 0; k < 30; k++)
        {
            (up.Quiet, second.Quiet) = (0f, 0f);
            world.Frame();
        }

        t.Check($"stance: one foot up on a step 20 cm high stands there ({right.Act?.Phase}); the other up on it too is not put there ({left.Act?.Phase.ToString() ?? "no act"}, {left.Refused ?? "not refused"}), so the body never folds its legs up in the air",
            right.Act is { Phase: ActPhase.Held } && left.Act == null && left.Refused is "too far for your foot");
        (right.Asked, left.Asked) = (null, null);
    }

    /// <summary> Both legs of the made-up body as the animation has them, the right one at -X; a sole moved by right or left lies on the ground there. </summary>
    private static StanceLeg[] Legs(Vector3 right, Vector3 left = default)
    {
        var legs = new StanceLeg[2];
        for (var i = 0; i < 2; i++)
        {
            var sign = i == 0 ? -1f : 1f;
            var (sole, ankle) = (new Vector3(sign * 0.10f, -0.003682f, 0.026f), new Vector3(sign * 0.10f, 0.08f, -0.01f));
            legs[i] = StanceLeg.Standing(new Vector3(sign * 0.09f, 0.86f, 0f), Length, sole, ankle);
            var by = i == 0 ? right : left;
            if (by == Vector3.Zero)
                continue;

            legs[i].Sole = sole + by;
            legs[i].Ankle = StanceSolve.AnkleOn(legs[i].Sole, Up, Front, sole, ankle, -Up, Front);
            legs[i].Placed = true;
        }

        return legs;
    }

    private static float Long(in StanceLeg leg, in StanceAim aim) => Vector3.Distance(leg.Ankle, leg.Hip + aim.Shift(Up)) / leg.Length;

    private static void Arithmetic(T t)
    {
        var aside = Legs(new Vector3(-0.30f, 0f, 0f));
        var one = StanceSolve.Solve(aside, Up, Front);
        t.Check($"stance: one sole 30 cm aside, the hips go half way along ({one.Aside.X * 100f:F1} cm, all of the middle's move) and down {one.Sink * 100f:F1} cm; "
                + $"the placed leg {Long(aside[0], one) * 100f:F1} % long, the standing one {Long(aside[1], one) * 100f:F1} %, neither longer than 97 %, nothing short ({one.Short * 1000f:F1} mm)",
            MathF.Abs(one.Aside.X + 0.15f) < 0.002f && one.Sink > 0.01f && Long(aside[0], one) <= 0.9705f && Long(aside[1], one) <= 0.9705f && one.Short <= 0f);

        var still = StanceSolve.Solve(Legs(Vector3.Zero, Vector3.Zero), Up, Front);
        var both = Legs(new Vector3(-0.15f, 0f, 0f), new Vector3(0.15f, 0f, 0f));
        var spread = StanceSolve.Solve(both, Up, Front);
        t.Check($"stance: no sole moved, nothing moves ({still.Aside.Length() * 1000f:F2} mm, {still.Sink * 1000f:F2} mm); both soles 15 cm out, no move along ({spread.Aside.Length() * 1000f:F2} mm) and {spread.Sink * 100f:F1} cm down, both legs 97 %",
            still.Aside == Vector3.Zero && still.Sink < 1e-5f && spread.Aside.Length() < 1e-4f && spread.Sink > 0.02f && MathF.Abs(Long(both[0], spread) - 0.97f) < 0.002f);

        var small = StanceSolve.Solve(Legs(new Vector3(-0.02f, 0f, 0f)), Up, Front);
        t.Check($"stance: a sole 2 cm aside moves the hips a centimetre ({small.Aside.X * 1000f:F1} mm) and hardly down ({small.Sink * 1000f:F1} mm): a small move bends no knee",
            MathF.Abs(small.Aside.X + 0.01f) < 0.001f && small.Sink < 0.004f);

        var far = StanceSolve.Solve(Legs(new Vector3(-1.2f, 0f, 0f)), Up, Front);
        t.Check($"stance: a sole 1.2 m aside is out of reach whatever the hips do ({far.Short * 100f:F0} cm short), so the hips give it up (waits from {StanceSolve.WaitFrom * 100f:F0} cm)",
            far.Short > StanceSolve.WaitTo);

        var wall = StanceSolve.AnkleOn(Vector3.Zero, -Vector3.UnitZ, Vector3.UnitY, new Vector3(0f, -0.003682f, 0.026f), new Vector3(0f, 0.08f, -0.01f), -Up, Front);
        t.Check($"stance: on a wall the ankle stands out from the sole as high as over the ground and lies back along the toes, here down the wall ({wall.Y * 100f:F1}, {wall.Z * 100f:F1} cm)",
            wall.Y < -0.03f && wall.Z < -0.08f);
    }

    private static void Eased(T t)
    {
        var aim = new Vector3(-0.15f, 0f, 0f);
        var share = new List<float>();
        var (over, fastest) = (false, 0f);
        foreach (var rate in new[] { 30f, 60f, 144f })
        {
            var (aside, speed, sink, sinkSpeed) = (Vector3.Zero, Vector3.Zero, 0f, 0f);
            var dt = 1f / rate;
            var last = aside;
            for (var k = 0; k < (int)(rate / 3f); k++)
            {
                StanceSolve.Ease(ref aside, ref speed, aim, dt);
                sink = StanceSolve.Toward(sink, 0.04f, ref sinkSpeed, dt);
                over |= aside.X < aim.X - 1e-6f || sink > 0.04f + 1e-6f;
                fastest = MathF.Max(fastest, Vector3.Distance(aside, last) / dt);
                last = aside;
            }

            share.Add(aside.X / aim.X);
        }

        t.Check($"stance: the hips get there in a third of a second the same at 30, 60 and 144 frames a second ({string.Join(", ", share.Select(s => $"{s * 100f:F1} %"))}), never past it, at {fastest:F2} m/s at the most",
            share.All(s => s > 0.97f) && share.Max() - share.Min() < 0.02f && !over && fastest < 1.2f);
    }

    /// <summary> A standing foot put 30 cm aside on the floor: the hips follow, the other foot stays, no leg is longer than it is, and it all goes back. </summary>
    private static void FootAside(T t)
    {
        using var body = FakeCharacter.Soft(Vector3.Zero, 0f);
        var world = new World { HandsEnabled = true };
        world.Engine.AllowActs = true;
        var me = world.Add(body, "Aria");
        (me.IsLocal, me.Setup.Sockets, me.Setup.Plugs) = (true, [], []);
        world.Run(3);

        var right = me.Feet.First(f => f.IsRight);
        string[] sides = ["l", "r"];
        Vector3 At(string bone) => body.WorldNow(bone);
        float Leg(string s) => Vector3.Distance(At($"j_asi_a_{s}"), At($"j_asi_b_{s}")) + Vector3.Distance(At($"j_asi_c_{s}"), At($"j_asi_d_{s}"));
        var (hipsWere, legWere, toesWere, ankleWere) = (At("j_kosi"), sides.Select(Leg).ToArray(), At("j_asi_e_l"), At("j_asi_d_l"));
        var target = right.GripWorld + new Vector3(-0.30f, 0f, 0f);
        var ask = new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, World = new WorldPlace(target, Vector3.UnitY, Vector3.Zero), Strength = 1f };
        right.Asked = ask;
        var (moved, kick, last) = (0f, 0f, hipsWere);
        for (var k = 0; k < 120; k++)
        {
            ask.Quiet = 0f;
            world.Frame();
            var hips = At("j_kosi");
            kick = MathF.Max(kick, Vector3.Distance(hips, last));
            last = hips;
            moved = MathF.Max(moved, MathF.Max(Vector3.Distance(At("j_asi_e_l"), toesWere), Vector3.Distance(At("j_asi_d_l"), ankleWere)));
        }

        var shift = At("j_kosi") - hipsWere;
        var sole = Vector3.Distance(right.ShownGripWorld, target);
        var longer = sides.Select((s, i) => Leg(s) - legWere[i]).Max();
        t.Check($"stance: a standing foot put 30 cm aside on the floor gets there ({right.Act?.Phase}, {sole * 100f:F1} cm off), the hips follow {-shift.X * 100f:F1} cm aside and {-shift.Y * 100f:F1} cm down, "
                + $"the other foot stays ({moved * 1000f:F2} mm), no leg longer ({longer * 1000f:F2} mm), {kick * 1000f:F1} mm a frame at the most",
            right.Act is { Phase: ActPhase.Held } && sole < 0.02f && shift.X < -0.08f && shift.Y < -0.005f && moved < 0.001f && longer < 0.0005f && kick < 0.02f);

        right.Asked = null;
        world.Run(150);
        t.Check($"stance: let go, the hips come back ({Vector3.Distance(At("j_kosi"), hipsWere) * 1000f:F2} mm) and the body stands as the animation has it",
            right.Act == null && me.StanceAside == Vector3.Zero && me.StanceSink == 0f && body.PoseIsUntouched(out _));
    }
}
