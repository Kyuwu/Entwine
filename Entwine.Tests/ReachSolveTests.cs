using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> How a body goes after a far hand: its hips, knees, toes and back, by arithmetic alone; then whole bodies doing it. </summary>
internal static class ReachSolveTests
{
    // A body of usual size: the hips at 0.85 m, the back from 1.0 m up, the shoulder at 1.35 m, an arm that reaches 0.55 m, and room as the engine gives it.
    private static readonly ReachRoom Room = new(0.15f, 0.42f, 0.05f, ReachSolve.BowMost * DeformMath.RadiansPerDegree, ReachSolve.ArchMost * DeformMath.RadiansPerDegree);
    private static readonly ReachBody Body = Standing();
    private static readonly Vector3 Shoulder = new(-0.17f, 1.35f, 0f);

    private static ReachBody Standing()
    {
        var spine = default(LeanSpine);
        foreach (var high in new[] { 1.0f, 1.12f, 1.24f })
            spine.Add(new Vector3(0f, high, 0f));
        return new ReachBody(spine, new Vector3(0f, 0.85f, 0f), Vector3.UnitZ, Vector3.UnitY, Room);
    }

    private static ReachHand Hand(Vector3 point, Vector3 facing, float lean = 58f, bool right = true) => new(right ? Shoulder : Shoulder with { X = 0.17f }, 0.55f, point, facing, lean);

    private static (Vector3 Shift, float Rise, float Bow, float Arch, float Short) At(Vector3 point, Vector3 facing, BendPose pose = BendPose.Neutral, float lean = 58f)
    {
        var teases = -1f;
        return At(point, facing, pose, ref teases, lean);
    }

    /// <summary> The same going on from how much of the teasing pose it did before, as a body does from one frame to the next. </summary>
    private static (Vector3 Shift, float Rise, float Bow, float Arch, float Short) At(Vector3 point, Vector3 facing, BendPose pose, ref float teases, float lean = 58f)
    {
        var (hand, body) = (Hand(point, facing, lean), Body with { Pose = pose });
        var aim = ReachSolve.Solve(body, [hand], ref teases, 0.02f);
        return (aim.Shift(body), aim.Rise, aim.Bow / DeformMath.RadiansPerDegree, aim.Arch / DeformMath.RadiansPerDegree, ReachSolve.Short(body, hand, aim));
    }

    public static void Run(T t)
    {
        var (up, back) = (Vector3.UnitY, -Vector3.UnitZ);
        var (near, eased) = (At(new Vector3(-0.17f, 1.1f, 0.45f), up), At(new Vector3(-0.17f, 1.2f, 0.60f), back));
        t.Check($"reach: within the arm, or with the back leaning a little, nothing else moves ({near.Bow:F1} and {eased.Bow:F1} degrees)", near is { Shift: { X: 0f, Y: 0f, Z: 0f }, Bow: 0f } && eased is { Shift: { X: 0f, Y: 0f, Z: 0f }, Bow: 0f });

        var wall = At(new Vector3(-0.17f, 1.3f, 0.80f), back);
        var table = At(new Vector3(-0.17f, 0.95f, 0.71f), up);
        var bench = At(new Vector3(-0.17f, 0.45f, 0.45f), up);
        var beside = At(new Vector3(-0.60f, 0.45f, 0.05f), up);
        var floor = At(new Vector3(-0.17f, 0f, 0.35f), up);
        var high = At(new Vector3(-0.17f, 1.93f, 0.15f), back);
        t.Check($"reach: a wall too far ahead draws the hips toward it ({wall.Shift.Z * 100f:F1} cm); for a table the body bows from its hips ({table.Bow:F0} degrees) and its knees stay ({table.Rise * 100f:F1} cm), for a bench it bows ({bench.Bow:F0}) "
                + $"and bends its knees a little ({bench.Rise * 100f:F1} cm), for the floor both more ({floor.Bow:F0}, {floor.Rise * 100f:F1} cm), for a bench beside it the knees do it ({beside.Rise * 100f:F1} cm, {beside.Bow:F0} degrees); a high spot has it up on its toes "
                + $"({high.Rise * 100f:F1} cm); all are had ({wall.Short:F2}, {table.Short:F2}, {bench.Short:F2}, {beside.Short:F2}, {floor.Short:F2}, {high.Short:F2})",
            wall.Shift.Z is > 0.02f and <= 0.151f && table.Bow is > 8f and < 50f && table.Rise == 0f && bench.Bow > 25f && bench.Rise > -0.20f && floor.Bow > 45f && floor.Rise < -0.08f && beside.Rise < -0.05f && beside.Bow < 15f
            && high.Rise > 0.01f && wall.Short + table.Short + bench.Short + beside.Short + floor.Short + high.Short == 0f);

        // A wall 20 cm before the hips leaves them 5 cm to go; and nothing is had far past everything.
        var close = At(new Vector3(-0.95f, 1.2f, 0.20f), back);
        var never = At(new Vector3(-0.17f, 1.2f, 2.5f), back);
        t.Check($"reach: the hips stay 15 cm off a wall ({close.Shift.Z * 100f:F1} cm toward one 20 cm off); far past everything it stays short ({never.Short * 100f:F0} cm) and no part goes past its room",
            close.Shift.Z <= 0.0501f && never.Short > 0.5f && (never.Shift with { Y = 0f }).Length() <= 0.151f);

        // Two hands on one wall: no further than one asks; one high and one low: neither undoes the other, one height for the body.
        var (one, two) = (Hand(new Vector3(-0.17f, 1.3f, 0.80f), back), Hand(new Vector3(0.17f, 1.3f, 0.80f), back, right: false));
        var both = ReachSolve.Solve(Body, [one, two]);
        var (left, right) = (ReachSolve.Short(Body, one, both), ReachSolve.Short(Body, two, both));
        t.Check($"reach: both hands on a wall ask the hips no further than one does ({both.Shift(Body).Z * 100f:F1} cm against {wall.Shift.Z * 100f:F1}), and both have it ({left:F2}, {right:F2})",
            MathF.Abs(both.Shift(Body).Z - wall.Shift.Z) < 0.02f && left + right == 0f);

        // From near to too far in small steps, straight ahead, to the floor, up and aside: every part goes along smoothly, however the body bends.
        foreach (var pose in new[] { BendPose.Neutral, BendPose.Teasing })
        {
            var (worst, turned, where, gaveUp) = (0f, 0f, string.Empty, 0);
            foreach (var (way, facing) in new[] { (new Vector3(0f, -0.35f, 1f), up), (new Vector3(0f, -0.8f, 1f), up), (new Vector3(0.3f, -1f, 0.5f), up), (new Vector3(0f, 1f, 0.25f), back), (new Vector3(-1f, -0.2f, 0.2f), Vector3.UnitX), (new Vector3(0f, 0.1f, 1f), back) })
            {
                var teases = -1f;
                var last = At(Shoulder + Vector3.Normalize(way) * 0.3f, facing, pose, ref teases);
                var drops = 0;
                for (var far = 0.3f; far < 1.4f; far += 0.002f)
                {
                    var did = teases;
                    var now = At(Shoulder + Vector3.Normalize(way) * far, facing, pose, ref teases);

                    // Where the pose no longer does it is given up at once, which the body does softly; but not again and again.
                    if (teases < did - 0.25f)
                    {
                        (last, drops) = (now, drops + 1);
                        gaveUp = Math.Max(gaveUp, drops);
                        continue;
                    }

                    if (last.Short == 0f && now.Short == 0f && Vector3.Distance(now.Shift, last.Shift) > worst)
                        (worst, where) = (Vector3.Distance(now.Shift, last.Shift), FormattableString.Invariant($"{way.X:F1} {way.Y:F1} {way.Z:F1} at {far:F2}"));
                    turned = last.Short == 0f && now.Short == 0f ? MathF.Max(turned, MathF.Abs(now.Bow - last.Bow) + MathF.Abs(now.Arch - last.Arch)) : turned;
                    last = now;
                }
            }

            t.Check($"reach, {pose}: drawn out 2 mm at a time the body follows smoothly ({worst * 1000f:F1} mm and {turned:F1} degrees a step at the most, {where}; the pose given up {gaveUp} times on one way at the most)", worst < 0.02f && turned < 8f && gaveUp <= 2);
        }

        // One that teases: bowed and hollow already where no reach asks for it, the hand still has its place; and it gets to all a neutral body does.
        var (at, plain) = (At(new Vector3(-0.17f, 1.2f, 0.50f), back, BendPose.Teasing), At(new Vector3(-0.17f, 1.2f, 0.50f), back));
        var random = new Random(5);
        var (tried, had, lost) = (0, 0, 0);
        for (var n = 0; n < 1500; n++)
        {
            var point = Shoulder + new Vector3(random.NextSingle() * 1.4f - 1f, random.NextSingle() * 2.1f - 1.35f, random.NextSingle());
            var facing = random.Next(2) == 0 ? up : back;
            tried++;
            var neutral = At(point, facing).Short == 0f;
            had += neutral ? 1 : 0;
            lost += neutral && At(point, facing, BendPose.Teasing).Short > 0.0105f ? 1 : 0;
        }

        t.Check($"reach, teasing: at a wall an arm away the hips are back ({at.Shift.Z * 100f:F1} cm against {plain.Shift.Z * 100f:F1}) and bowed ({at.Bow:F0} degrees against {plain.Bow:F0}), the back hollow ({at.Arch:F0}), the hand on it all the same ({at.Short:F2}); "
                + $"of {tried} places {had} are had by a neutral body, {lost} of those not by this one", at.Shift.Z < -0.08f && at.Bow > 20f && at.Arch > 15f && at.Short == 0f && had > 300 && lost == 0);

        var none = At(new Vector3(float.NaN, 1f, 1f), up);
        t.Check("reach: a number that is none moves nothing and is not had", none.Shift == Vector3.Zero && none.Bow == 0f && none.Short > 1f);
        Bodies(t);
    }

    private static int serial = 98000;

    /// <summary> A whole body reaching for things its back alone does not get to: it goes along, softly, its feet stay where they stand, what the mouse is told
    /// is the same before and after, and let go of, it stands as before. With Lean over off just the same: that is for reaching others. </summary>
    private static void Bodies(T t)
    {
        foreach (var (name, way, share, wall) in new[] { ("a table far ahead", new Vector3(0f, -0.45f, 1f), 1.42f, false), ("a wall high up", new Vector3(-0.05f, 1f, 0.3f), 1.04f, true),
                     ("a spot near the floor", new Vector3(-0.05f, -1f, 0.45f), 1.55f, false), ("a table far to the side", new Vector3(-1f, -0.5f, 0.25f), 1.36f, false) })
        foreach (var leans in new[] { true, false })
        {
            using var body = FakeCharacter.Soft(new Vector3(3f, 0f, -2f), 50f);
            var world = new World { HandsEnabled = true };
            world.Engine.AllowActs = true;
            var me = world.Add(body, "Aria");
            (me.IsLocal, me.Setup.Sockets, me.Setup.Plugs, me.Setup.LeanOver) = (true, [], [], leans);
            world.Run(3);

            var hand = StrokeTests.HandOf(me, right: true);
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 50f * DeformMath.RadiansPerDegree);
            var point = hand.ShoulderWorld + Vector3.Transform(Vector3.Normalize(way), turn) * hand.ReachWorld * share;
            var facing = wall ? Vector3.Transform(-Vector3.UnitZ, turn) : Vector3.UnitY;
            var why = LinkEngine.ThingWhyNot(hand, point, facing, 1f);
            var ask = new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = world.Engine.Things, Spot = world.Engine.Thing, World = new WorldPlace(point, facing, Vector3.Zero), Strength = 1f };
            hand.Asked = ask;
            string[] bones = ["j_kosi", "j_asi_e_l", "j_asi_e_r", "j_asi_d_r"];
            var were = bones.Select(b => body.WorldNow(b)).ToArray();
            var (last, kick, toes, changed, reached, deepest) = (were[0], 0f, 0f, 0, false, 0f);
            for (var k = 0; k < 150; k++)
            {
                ask.Quiet = 0f;
                world.Frame();
                deepest = MathF.Max(deepest, me.Lean.Length() / DeformMath.RadiansPerDegree);
                kick = MathF.Max(kick, Vector3.Distance(body.WorldNow("j_kosi"), last));
                last = body.WorldNow("j_kosi");
                toes = MathF.Max(toes, MathF.Max(Vector3.Distance(body.WorldNow("j_asi_e_l"), were[1]), Vector3.Distance(body.WorldNow("j_asi_e_r"), were[2])));
                changed += LinkEngine.ThingWhyNot(hand, point, facing, 1f) == why ? 0 : 1;
            }

            var off = Vector3.Distance(hand.ShownGripWorld, point + facing * (HandShape.HalfThickness * hand.PalmLength + hand.LieLift));
            reached = hand.Act is { Phase: ActPhase.Held } && off < 0.03f;
            var (went, heel) = (last - were[0], body.WorldNow("j_asi_d_r").Y - were[3].Y);
            var (leaned, ended) = (me.Lean.Length() / DeformMath.RadiansPerDegree, hand.Ended);
            hand.Asked = null;
            world.Run(200);
            t.Check($"reach{(leans ? string.Empty : ", Lean over off")}: {name} ({share:F2} of an arm away) is had ({why ?? "in reach"}, {ended}, {off * 100f:F1} cm off): hips {(went with { Y = 0f }).Length() * 100f:F1} cm along and {went.Y * 100f:F1} up, heel {heel * 100f:F1} up, "
                    + $"leaning {leaned:F0} degrees and never past {deepest:F0}; {kick * 1000f:F1} mm a frame at the most, the toes stay ({toes * 1000f:F2} mm), the mouse is told the same all along ({changed} times not), and after it all is as it was",
                why == null && reached && (name.StartsWith("a table", StringComparison.Ordinal) || went.Length() > 0.015f) && deepest < leaned + 4f && kick < 0.02f && toes < 0.001f && changed == 0 && body.PoseIsUntouched(out _));
        }
    }
}
