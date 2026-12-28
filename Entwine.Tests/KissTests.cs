using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The kiss: two who both have it on and stand face to face lean in until their lips meet, shut their eyes, and come apart again when one steps back. With a hug it goes along. </summary>
internal static unsafe class KissTests
{
    public static void Run(T t)
    {
        Alone(t, 0.34f, 1f, 1f);
        Alone(t, 0.30f, 1f, 0.92f);
        TooFar(t);
        AtTheEdge(t);
        OnToes(t);
        PressedClose(t);
        FaceEarsAndTail(t);
        EyesShut(t);
        EyesOnTheGameFace(t);
        EyesStayShut(t);
        SameInEveryRun(t);
        OnlyOne(t);
        WithAHug(t);
        WithHandsOnTheHips(t, hugs: false);
        WithHandsOnTheHips(t, hugs: true);
        TouchOff(t);
        Shared(t);
    }

    /// <summary> A kiss with both hands held on the other's hips as well: the bodies lean no further for the hands, and do not go through each other. </summary>
    private static void WithHandsOnTheHips(T t, bool hugs)
    {
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.32f), 180f);
        var (world, a, b) = Scene(one, two, true, true, hugs);
        world.Run(300);
        var (lean, chests) = (a.Lean.Length() * 57.3f, Vector3.Distance(one.WorldNow("j_sebo_c"), two.WorldNow("j_sebo_c")));
        world.Engine.AllowActs = true;
        PartTemplates.SetAllow(b.Setup, PartTemplates.Hips, Allow.Grab, true);
        var serial = 900;
        foreach (var hand in a.Hands.Where(h => h.Standard))
        {
            var place = b.Spots.First(s => s.Setup.Name == (hand.IsRight ? "Left hip" : "Right hip"));
            hand.Asked = new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = b, Spot = place, Strength = 0.6f };
        }

        var (most, nearest, gapMost, held) = (0f, float.MaxValue, 0f, 0);
        for (var frame = 0; frame < 300; frame++)
        {
            world.Frame();
            held = Math.Max(held, a.Hands.Count(h => h.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held }));
            most = MathF.Max(most, a.Lean.Length() * 57.3f);
            nearest = MathF.Min(nearest, Vector3.Distance(one.WorldNow("j_sebo_c"), two.WorldNow("j_sebo_c")));
            gapMost = frame > 120 ? MathF.Max(gapMost, a.KissGap) : gapMost;
        }

        var label = hugs ? "kiss in a hug, hands on the hips" : "kiss, hands on the hips";
        t.Check($"{label}: with {held} hands held there, the body leans no further for its hands ({lean:F0} degrees before, {most:F0} at the most), the chests stay as they were ({chests * 100f:F0} cm, {nearest * 100f:F0} at the nearest) and the lips stay together ({gapMost * 100f:F1} cm)",
            held > 0 && a.KissWeight > 0.97f && most < lean + 3f && nearest > chests - 0.03f && gapMost is >= 0f and < 0.03f);

        // The other goes back bit by bit with the kiss going on: a hand that comes off then is not over for good, one that comes off with no kiss is.
        var (inKiss, forGood, after, lost) = (0, 0, 0, 0);
        foreach (var hand in a.Hands.Where(h => h.Standard))
        {
            var place = b.Spots.First(s => s.Setup.Name == (hand.IsRight ? "Left hip" : "Right hip"));
            hand.Asked = new ActAsk { Serial = ++serial, Kind = ActKind.Hold, Target = b, Spot = place, Strength = 0.6f };
        }

        for (var frame = -90; frame < 900; frame++)
        {
            two.Place(new Vector3(0f, 0f, 0.32f + 0.002f * Math.Max(frame, 0)), 180f, 1f);
            var before = a.Hands.Where(h => h.Standard).Select(h => h.Act is { Phase: ActPhase.Held } act ? act.Serial : -1).ToArray();
            foreach (var hand in a.Hands.Where(h => h.Asked != null))
                hand.Asked!.Quiet = 0f;
            var kissed = a.KissWeight > 0f || a.HugWeight > 0f || a.KissPartner != null || a.HugPartner != null;
            world.Frame();
            var at = 0;
            foreach (var hand in a.Hands.Where(h => h.Standard))
            {
                if (before[at++] is not (>= 0 and var was) || hand.EndedSerial != was)
                    continue;

                var over = LinkEngine.GoneForGood(hand, was) != null;
                (inKiss, forGood, after, lost) = kissed ? (inKiss + 1, forGood + (over ? 1 : 0), after, lost) : (inKiss, forGood, after + 1, lost + (over ? 1 : 0));
            }
        }

        t.Check($"{label}: the other going back, {inKiss} hands come off in the kiss and may come back ({forGood} for good), {after} after it and are over for good ({lost})", inKiss + after > 0 && forGood == 0 && lost == after);
    }

    /// <summary> Every hand of one switched off, the card's own switch: no hug either. </summary>
    private static void TouchOff(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.38f), 180f);
        var (world, a, b) = Scene(one, two, true, true, hugs: true);
        foreach (var hand in a.Setup.Hands!)
            hand.Enabled = false;
        world.Run(240);
        t.Check("touch switched off: with every hand of one off, the two neither hug nor kiss, and nothing moves",
            a.HugPartner == null && b.HugPartner == null && a.KissPartner == null && a.HugWeight == 0f && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));

        foreach (var hand in a.Setup.Hands!)
            hand.Enabled = true;
        world.Run(300);
        t.Check($"touch switched on again: they hug ({a.HugWeight:F2}) and kiss ({a.KissWeight:F2})", a.HugWeight > 0.9f && a.KissWeight > 0.9f);
    }

    /// <summary> What pairs get: the kiss goes along, and with every hand off neither kiss nor hug does. </summary>
    private static void Shared(T t)
    {
        var setup = CharacterSetup.CreateDefault("Mira Sol");
        (setup.Kiss, setup.Hugs) = (true, true);
        var on = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var seen, out _) && seen is { Kiss: true, Hugs: true };
        setup.Kiss = false;
        var plain = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var without, out _) && without is { Kiss: false, Hugs: true };
        setup.Kiss = true;
        foreach (var hand in setup.Hands!)
            hand.Enabled = false;
        var off = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var none, out _) && none is { Kiss: false, Hugs: false };
        t.Check("kiss: pairs get it with the setup, and with every hand switched off they get neither kiss nor hug", on && plain && off);

        // A body that takes no part in anything for adults: every screen keeps it out of a kiss for itself, but an Entwine from before 1.8 does not, so it is said.
        foreach (var hand in setup.Hands!)
            hand.Enabled = true;
        (setup.Jiggles, setup.Sway, setup.HugBehind) = (true, true, true);
        var usual = ShareCode.Trimmed(setup, adult: false);
        var small = ShareCode.Trimmed(setup, adult: false, noPart: true);
        var read = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup, adult: false, noPart: true), out var told, out _) && told is { Kiss: false, Sway: false, Hugs: true, HugBehind: true };
        t.Check($"kiss: a body that takes no part in anything for adults sends its kiss and the jiggle of its soft parts as off (kiss {small.Kiss}, jiggle {small.Sway}; any other body {usual.Kiss}, {usual.Sway}), "
                + "and hugs, the Jiggle card and how it reacts as they are set",
            usual is { Kiss: true, Sway: true } && small is { Kiss: false, Sway: false, Hugs: true, HugBehind: true, Jiggles: true } && small.Reacts == usual.Reacts && small.KissEyes == usual.KissEyes && read);
        t.Check("kiss: a new setup has it off", !CharacterSetup.CreateDefault("x").Kiss);
    }

    /// <summary> How far apart the two mouths are, as the engine measured them after it moved the heads; with no kiss on, far. </summary>
    private static float Gap(Member a, Member b) => a.KissGap >= 0f ? a.KissGap : float.MaxValue;

    /// <summary> How far a neck is bent out of the line of its back, in degrees. </summary>
    private static float Neck(FakeCharacter body)
    {
        var (back, neck) = (body.WorldNow("j_kubi") - body.WorldNow("j_sebo_c"), body.WorldNow("j_kao") - body.WorldNow("j_kubi"));
        return MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(back), Vector3.Normalize(neck)), -1f, 1f)) * 180f / MathF.PI;
    }

    /// <summary> Two who kiss at the very edge of a kiss's reach, swaying over it and back: the kiss ends once and stays ended; it comes
    /// back when they stand close as two who begin one. </summary>
    private static void AtTheEdge(T t)
    {
        var edge = LinkEngine.KissDistance * 1.25f;
        foreach (var (name, back, returns) in new[] { ("swaying over the edge and back", edge, false), ("back to just inside the edge", edge - 0.045f, false), ("close again before it is gone", 0.32f, true) })
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.32f), 180f);
            var (world, a, _) = Scene(one, two, true, true, hugs: false);
            world.Run(180);
            var (full, from) = (a.KissWeight, world.Notes.Count);
            if (back < edge || returns)
            {
                two.Place(new Vector3(0f, 0f, edge + 0.04f), 180f, 1f);
                world.Run(6);
            }

            var going = a.KissWeight;
            var (rises, low, falling) = (0, a.KissWeight, back < edge || returns);
            for (var k = 0; k < 300; k++)
            {
                two.Place(new Vector3(0f, 0f, back + 0.03f * MathF.Sin(k / 60f * 2f * MathF.PI * 1.5f)), 180f, 1f);
                var was = a.KissWeight;
                world.Frame();
                if (a.KissWeight < was - 1e-4f)
                    (falling, low) = (true, MathF.Min(low, a.KissWeight));
                else if (falling && a.KissWeight > low + 0.02f)
                {
                    rises++;
                    falling = false;
                }
            }

            var (ended, began) = (SceneKit.Count(world, $"{a.Label} ends the kiss", from), SceneKit.Count(world, $"{a.Label} kisses", from));
            t.Check($"kiss at the edge, {name}: {(returns ? "the two kiss on" : "it ends once and stays ended")} "
                    + $"(kissed at {full:F2}{(going < full ? $", down to {going:F2}" : string.Empty)}; then the weight came back up {rises} times, {ended} ended, {began} begun anew, {a.KissWeight:F2} at the end)",
                full > 0.95f && (returns
                    ? going < 0.95f && going > 0.05f && rises == 1 && ended == 0 && began == 0 && a.KissWeight > 0.95f
                    : rises == 0 && ended == 1 && began == 0 && a.KissPartner == null));
        }
    }

    private static float Heads(FakeCharacter one, FakeCharacter two) => Vector3.Distance(one.WorldNow("j_kao"), two.WorldNow("j_kao"));

    /// <summary> Two of different height meet with their legs too: the small one comes up on its toes, the tall one goes down in its knees,
    /// and the feet of both stay where they stand. Two of one height do neither. </summary>
    private static void OnToes(T t)
    {
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.32f), 180f);
            var (world, a, b) = Scene(one, two, true, true, hugs: false);
            (a.Setup.Plugs, a.Setup.Sockets, b.Setup.Plugs, b.Setup.Sockets) = ([], [], [], []);
            var most = 0f;
            for (var frame = 0; frame < 240; frame++)
            {
                world.Frame();
                most = MathF.Max(most, MathF.Max(MathF.Abs(a.KissLift), MathF.Abs(b.KissLift)));
            }

            t.Check($"kiss on toes, two of one height: they kiss ({a.KissWeight:F2}) and nobody's legs do anything for it ({most * 1000f:F1} mm at the most)", a.KissWeight > 0.97f && most == 0f);
        }

        using var tall = FakeCharacter.Soft(Vector3.Zero, 0f, 1f);
        using var small = FakeCharacter.Soft(new Vector3(0f, 0f, 0.30f), 180f, 0.92f);
        var (scene, high, low) = Scene(tall, small, true, true, hugs: false);
        // The small one has an opening, found and with nothing in it: an empty socket joins no hips.
        var empty = PartTemplates.NewSocket(PartTemplates.Vagina);
        empty.Bone = "iv_fukubu_phys";
        (high.Setup.Plugs, high.Setup.Sockets, low.Setup.Plugs, low.Setup.Sockets) = ([], [], [], [empty]);
        scene.Run(2);
        string[] sides = ["l", "r"];
        Vector3 At(FakeCharacter body, string bone) => body.WorldNow(bone);
        float Leg(FakeCharacter body, string side) => Vector3.Distance(At(body, $"j_asi_a_{side}"), At(body, $"j_asi_b_{side}")) + Vector3.Distance(At(body, $"j_asi_c_{side}"), At(body, $"j_asi_d_{side}"));
        var toesWere = sides.SelectMany(s => new[] { At(tall, $"j_asi_e_{s}"), At(small, $"j_asi_e_{s}") }).ToArray();
        var (ankleTall, ankleSmall) = (At(tall, "j_asi_d_l"), At(small, "j_asi_d_l"));
        var (hipsTall, hipsSmall, kneeTall) = (At(tall, "j_kosi"), At(small, "j_kosi"), At(tall, "j_asi_b_l"));
        var (legTall, legSmall) = (Leg(tall, "l"), Leg(small, "l"));
        var mouthsWere = MathF.Abs(At(tall, "j_kao").Y - At(small, "j_kao").Y);
        var from = scene.Notes.Count;
        var (step, hipsLast) = (0f, At(small, "j_kosi"));
        for (var frame = 0; frame < 300; frame++)
        {
            scene.Frame();
            var hips = At(small, "j_kosi");
            step = MathF.Max(step, Vector3.Distance(hips, hipsLast));
            hipsLast = hips;
            if (frame == 120)
                from = scene.Notes.Count;
        }

        var toes = sides.SelectMany(s => new[] { At(tall, $"j_asi_e_{s}"), At(small, $"j_asi_e_{s}") }).ToArray();
        var toesOff = toes.Zip(toesWere, Vector3.Distance).Max();
        var (up, down) = (low.KissUp, high.KissUp);
        var label = $"kiss on toes, heights 1.00 and 0.92 (the small one's empty opening found: {low.Sockets.Any(s => s.Found)}, shown {low.Sockets.Sum(s => s.Weight):F2})";
        t.Check($"{label}: heads {mouthsWere * 100f:F1} cm apart in height, the small one comes up {up * 1000f:F1} mm on its toes and the tall one goes down {-down * 1000f:F1} mm in its knees, "
                + $"about as much each, and they kiss ({high.KissWeight:F2}, lips {Gap(high, low) * 100f:F1} cm apart)",
            up is > 0.012f and < 0.03f && down is < -0.012f and > -0.03f && MathF.Abs(up + down) < 0.004f && high.KissWeight > 0.97f && Gap(high, low) < 0.02f);
        t.Check($"{label}: the hips go with it (small {(At(small, "j_kosi").Y - hipsSmall.Y) * 1000f:F1} mm, tall {(At(tall, "j_kosi").Y - hipsTall.Y) * 1000f:F1} mm), "
                + $"the toes of both stay where they stand ({toesOff * 1000f:F2} mm), the tall one's ankle too ({Vector3.Distance(At(tall, "j_asi_d_l"), ankleTall) * 1000f:F2} mm), "
                + $"the small one's heel is up {(At(small, "j_asi_d_l").Y - ankleSmall.Y) * 1000f:F1} mm, the tall one's knee goes forward {(At(tall, "j_asi_b_l").Z - kneeTall.Z) * 1000f:F1} mm, "
                + $"and no leg changes length ({MathF.Abs(Leg(tall, "l") - legTall) * 1000f:F2} and {MathF.Abs(Leg(small, "l") - legSmall) * 1000f:F2} mm)",
            MathF.Abs(At(small, "j_kosi").Y - hipsSmall.Y - up) < 0.0015f && MathF.Abs(At(tall, "j_kosi").Y - hipsTall.Y - down) < 0.0015f && toesOff < 0.0005f
            && Vector3.Distance(At(tall, "j_asi_d_l"), ankleTall) < 0.0005f && At(small, "j_asi_d_l").Y - ankleSmall.Y > up * 0.7f && At(tall, "j_asi_b_l").Z - kneeTall.Z > 0.005f
            && MathF.Abs(Leg(tall, "l") - legTall) < 0.0005f && MathF.Abs(Leg(small, "l") - legSmall) < 0.0005f);

        var (liftWas, still) = (low.KissLift, 0f);
        for (var frame = 0; frame < 90; frame++)
        {
            scene.Frame();
            still = MathF.Max(still, MathF.Abs(low.KissLift - liftWas));
        }

        var (ended, began) = (SceneKit.Count(scene, $"{high.Label} ends the kiss", from), SceneKit.Count(scene, $"{high.Label} kisses", from));
        t.Check($"{label}: it comes softly ({step * 1000f:F1} mm in a frame at the most), then stands still ({still * 1000f:F2} mm over 90 frames), and the kiss goes on all the while ({ended} ended, {began} begun anew)",
            step < 0.004f && still < 0.0001f && ended == 0 && began == 0);

        scene.Enabled = false;
        scene.Run(240);
        t.Check($"{label}: Entwine switched off while up on its toes, the legs come back down ({low.KissLift * 1000f:F1} and {high.KissLift * 1000f:F1} mm) and both stand as the animation has them",
            low.KissLift == 0f && high.KissLift == 0f && tall.PoseIsUntouched(out _) && small.PoseIsUntouched(out _));

        // In a hug as well: the arms stay round each other while the legs share the height, and nothing lets go or begins anew.
        {
            using var big = FakeCharacter.Soft(Vector3.Zero, 0f, 1f);
            using var little = FakeCharacter.Soft(new Vector3(0f, 0f, 0.30f), 180f, 0.92f);
            var (held, top, bottom) = Scene(big, little, true, true, hugs: true);
            (top.Setup.Plugs, top.Setup.Sockets, bottom.Setup.Plugs, bottom.Setup.Sockets) = ([], [], [], []);
            held.Run(2);
            var feetWere = sides.SelectMany(s => new[] { At(big, $"j_asi_e_{s}"), At(little, $"j_asi_e_{s}") }).ToArray();
            held.Run(150);
            var since = held.Notes.Count;
            string[] wrists = ["j_te_l", "j_te_r"];
            var (jump, liftMoves, liftLast) = (0f, 0f, bottom.KissLift);
            var handsLast = wrists.SelectMany(w => new[] { At(big, w), At(little, w) }).ToArray();
            for (var frame = 0; frame < 240; frame++)
            {
                held.Frame();
                var hands = wrists.SelectMany(w => new[] { At(big, w), At(little, w) }).ToArray();
                jump = MathF.Max(jump, hands.Zip(handsLast, Vector3.Distance).Max());
                handsLast = hands;
                liftMoves = MathF.Max(liftMoves, MathF.Abs(bottom.KissLift - liftLast));
                liftLast = bottom.KissLift;
            }

            var feetOff = sides.SelectMany(s => new[] { At(big, $"j_asi_e_{s}"), At(little, $"j_asi_e_{s}") }).Zip(feetWere, Vector3.Distance).Max();
            var (let, anew) = (SceneKit.Count(held, "lets go of the hug", since) + SceneKit.Count(held, "ends the kiss", since), SceneKit.Count(held, $"{top.Label} kisses", since));
            t.Check($"kiss on toes in a hug, heights 1.00 and 0.92: they hug ({top.HugWeight:F2}) and kiss ({top.KissWeight:F2}, lips {Gap(top, bottom) * 100f:F1} cm apart), "
                    + $"the small one {bottom.KissUp * 1000f:F1} mm up and the tall one {-top.KissUp * 1000f:F1} mm down; settled, no hand moves more than {jump * 1000f:F2} mm in a frame, "
                    + $"the lift stands still ({liftMoves * 1000f:F2} mm), the toes stay ({feetOff * 1000f:F2} mm), and nothing lets go or begins anew ({let} and {anew})",
                top.HugWeight > 0.97f && top.KissWeight > 0.97f && Gap(top, bottom) < 0.02f && bottom.KissUp > 0.005f && top.KissUp < -0.005f && jump < 0.001f && liftMoves < 0.0001f
                && feetOff < 0.0005f && let == 0 && anew == 0);
        }

        // One who sits does not get up for it: only the one who stands goes down a little.
        using var seated = FeetTests.Body(Vector3.Zero, 0f, seated: true);
        using var stands = FakeCharacter.Soft(new Vector3(0f, 0f, 0.34f), 180f, 0.85f);
        var (third, sits, other) = Scene(seated, stands, true, true, hugs: false);
        (sits.Setup.Plugs, sits.Setup.Sockets, other.Setup.Plugs, other.Setup.Sockets) = ([], [], [], []);
        var (sat, ducked) = (0f, 0f);
        for (var frame = 0; frame < 300; frame++)
        {
            third.Frame();
            (sat, ducked) = (MathF.Max(sat, MathF.Abs(sits.KissLift)), MathF.Max(ducked, MathF.Abs(other.KissLift)));
        }

        t.Check($"kiss on toes, one sits: the one who sits stays as it sits ({sat * 1000f:F1} mm), the one who stands moves {ducked * 1000f:F1} mm at the most (they {(sits.KissPartner != null ? "kiss" : "do not kiss")})",
            sat == 0f && ducked is > 0.01f and < 0.12f);
    }

    /// <summary> What a kiss of a tall one with a small one came to: see <see cref="Pressed"/>. </summary>
    private readonly record struct PressedKiss(float Kiss, float Hug, float Lips, float Rest, float Face, float Up, float Back, float Look, float Tip, float Down, float Lean, float Neck, float Over, float Shake, float Jerk, float JerkTall, float Shown);

    /// <summary> A tall one (1.00) with real skin and breasts of <paramref name="bust"/> m kisses a small one (0.86) so far apart, settled six seconds and watched
    /// two; hips joined as a plug held in the small one's opening, the way the engine counts a join. </summary>
    private static PressedKiss Pressed(float apart, bool hugs, bool joined, float bust, bool sways = false, bool uneven = false, float size = 0.86f)
    {
        using var tall = FakeCharacter.Soft(Vector3.Zero, 0f, 1f);
        using var small = FakeCharacter.Soft(new Vector3(0f, 0f, apart), 180f, size);
        var (world, a, b) = Scene(tall, small, true, true, hugs);
        (a.Setup.Plugs, a.Setup.Sockets, b.Setup.Plugs, b.Setup.Sockets) = ([], [], [], []);
        if (joined)
            (a.Setup.Plugs, b.Setup.Sockets) = ([PartTemplates.NewPlug(PartTemplates.Plug)], [PartTemplates.NewSocket(PartTemplates.Vagina)]);

        TouchSkin? chest = null;
        var (stamp, frame, rest, face) = (7_000_000L, 0, float.NaN, float.MaxValue);
        world.BeforeStep = () =>
        {
            if (chest == null && world.Editors[0].Ready)
            {
                var skin = RealSkinTests.BodySkin(world.Editors[0], bust: bust);
                a.Surface = new BodySurface { WholeSkin = skin };
                chest = new TouchSkin(skin);
            }

            // Neither part is found on these bodies: the plug is held in the opening by hand, as the kiss counts hips joined.
            if (joined && a.Plugs.FirstOrDefault(p => !p.IsTongue) is { } plug && b.Sockets.FirstOrDefault() is { } socket)
                (plug.Target, plug.Weight) = (socket, 1f);
        };
        world.AfterStep = () =>
        {
            var off = FaceOff(world, chest, ref stamp);
            if (++frame == 2)
                rest = off;
            else if (frame > 360 && !float.IsNaN(off))
                face = MathF.Min(face, off);
        };

        world.Run(2);
        var (backWas, lookWas, neckWas) = (small.WorldNow("j_sebo_c").Z, Look(small), Neck(tall));
        var (lips, over, shake, jerk, jerkTall, shown) = (0f, float.MinValue, 0f, 0f, 0f, 1f);
        var headsWere = (tall.WorldNow("j_kao"), small.WorldNow("j_kao"));
        var stepsWere = (Vector3.Zero, Vector3.Zero);
        for (var k = 0; k < 480; k++)
        {
            // Swaying a little as a body breathes, at a frame rate that goes up and down as a game's does.
            if (sways)
                small.Place(new Vector3(0.004f * MathF.Sin(k / 60f * 2f * MathF.PI * 0.4f), 0.003f * MathF.Sin(k / 60f * 2f * MathF.PI * 0.3f), apart), 180f, size);
            world.Frame(uneven ? 1f / (60f + 40f * MathF.Sin(k * 0.7f)) : 1f / 60f);
            // How far a head moved this frame, and how suddenly that changed from the frame before: a head that flips between two poses jerks.
            var heads = (tall.WorldNow("j_f_face"), small.WorldNow("j_f_face"));
            var steps = (heads.Item1 - headsWere.Item1, heads.Item2 - headsWere.Item2);
            if (k >= 360)
            {
                shake = MathF.Max(shake, MathF.Max(steps.Item1.Length(), steps.Item2.Length()));
                jerk = MathF.Max(jerk, MathF.Max((steps.Item1 - stepsWere.Item1).Length(), (steps.Item2 - stepsWere.Item2).Length()));
                jerkTall = MathF.Max(jerkTall, (steps.Item1 - stepsWere.Item1).Length());
                shown = MathF.Min(shown, a.KissShown);
            }
            (headsWere, stepsWere) = (heads, steps);
            if (k < 360)
                continue;

            lips = MathF.Max(lips, Gap(a, b));
            // How far the tall face points below the line to the small head, in degrees: its cheeks are 4 cm over and 7 cm before its head bone at rest.
            var cheeks = (tall.WorldNow("j_f_hoho_l") + tall.WorldNow("j_f_hoho_r")) * 0.5f - tall.WorldNow("j_kao");
            var line = small.WorldNow("j_kao") - tall.WorldNow("j_kao");
            over = MathF.Max(over, (MathF.Atan2(0.04f, 0.07f) - MathF.Atan2(cheeks.Y, cheeks.Z) - MathF.Atan2(-line.Y, line.Z)) / DeformMath.RadiansPerDegree);
        }

        var look = Look(small);
        return new PressedKiss(a.KissWeight, a.HugWeight, lips, rest, face, b.KissUp, small.WorldNow("j_sebo_c").Z - backWas, look.World - lookWas.World, look.Back - lookWas.Back,
            -a.KissUp, a.Lean.Length() / DeformMath.RadiansPerDegree, Neck(tall) - neckWas, over, shake, jerk, jerkTall, shown);
    }

    /// <summary> How far the small one's lips, chin and cheeks are off the tall one's chest at the nearest, in metres, below zero inside, float.MaxValue with none
    /// near: skin above the tall one's neck is where faces meet and does not count. Asked through the editors, before they end. </summary>
    private static float FaceOff(World world, TouchSkin? chest, ref long stamp)
    {
        var (mine, theirs) = (world.Editors[1], world.Editors[0]);
        if (chest == null || !chest.Begin(theirs, ++stamp) || !LinkEngine.MouthOf(mine, out var mouth, out _, out _) || !BodyFrame.At(theirs, "j_kubi", out var neck))
            return float.NaN;

        var face = BodyFrame.OfFace(mine, BodyFrame.Of(mine));
        var points = new List<Vector3> { mine.ToWorld(mouth), mine.ToWorld(mouth - face.Up * 0.04f - face.Front * 0.01f) };
        foreach (var cheek in new[] { "j_f_hoho_l", "j_f_hoho_r" })
        {
            if (BodyFrame.At(mine, cheek, out var at))
                points.Add(mine.ToWorld(at));
        }

        var (below, least) = (theirs.ToWorld(neck).Y, float.MaxValue);
        foreach (var p in points)
        {
            var d = chest.Distance(p, out var way, TouchSkin.SkipArms);
            if (float.IsFinite(d) && way != Vector3.Zero && (p - way * d).Y < below)
                least = MathF.Min(least, d);
        }

        return least;
    }

    /// <summary> How far a body that faces along -z looks up, in degrees, by the way from its head bone to its face bone; and the same against its upper back. </summary>
    private static (float World, float Back) Look(FakeCharacter body)
    {
        static float Up(Vector3 way) => MathF.Atan2(way.Y, -way.Z) / DeformMath.RadiansPerDegree;
        var face = Up(body.WorldNow("j_f_face") - body.WorldNow("j_kao"));
        return (face, face - Up(body.WorldNow("j_kubi") - body.WorldNow("j_sebo_c")));
    }

    private static string Cm(float metres) => float.IsNaN(metres) ? "?" : metres >= 1f ? "over 8" : (metres * 100f).ToString("F1");

    /// <summary> A small one pressed close to a tall one with big breasts, as in standing sex: the small face stays out of the tall chest, the small one looks up
    /// and leans back a little, the tall one bows, and the lips meet; in a hug and not, hips joined and not. With no breasts and room enough, none of it. </summary>
    private static void PressedClose(T t)
    {
        foreach (var hugs in new[] { false, true })
        foreach (var joined in new[] { false, true })
        {
            // The small one sways a little all the while, as a body breathes: the heads follow it smoothly, and the kiss never lets them go.
            var r = Pressed(0.20f, hugs, joined, bust: 0.09f, sways: true);
            var label = $"kiss pressed close, 1.00 with breasts and 0.86{(hugs ? ", in a hug" : string.Empty)}{(joined ? ", hips joined" : string.Empty)}";
            t.Check($"{label}: they kiss ({r.Kiss:F2}{(hugs ? $", hug {r.Hug:F2}" : string.Empty)}, lips {r.Lips * 100f:F1} cm apart at the most), the small face {Cm(r.Rest)} cm off the tall chest at first "
                    + $"and {Cm(r.Face)} at the nearest once settled; the small one {r.Up * 1000f:F0} mm up, {r.Back * 1000f:F0} mm back, looking up {r.Look:F0} degrees more ({r.Tip:F0} against its back); "
                    + $"the tall one {r.Down * 1000f:F0} mm down, leaning {r.Lean:F0} degrees, its neck {r.Neck:F0} degrees down, its face {r.Over:F0} degrees below the small head; "
                    + $"swaying, the faces move {r.Shake * 1000f:F2} mm a frame at the most and change pace by {r.Jerk * 1000f:F2} mm, the kiss shown {r.Shown:F2} at the least",
                r.Kiss > 0.97f && (!hugs || r.Hug > 0.9f) && r.Face > (joined ? -0.008f : 0f) && r.Lips < (joined ? 0.02f : 0.015f) && r.Back > 0.005f && r.Look > 5f && r.Tip < 55f && r.Lean > 15f && r.Neck > 4f && r.Jerk < 0.001f && r.Shown > 0.99f
                && (joined ? r.Up == 0f && r.Down == 0f : r.Up > 0.02f));
        }

        // At a frame rate that goes up and down as a game's does, three sizes, in a hug and not: the kiss stays on and the faces never jump.
        foreach (var hugs in new[] { false, true })
        foreach (var size in new[] { 0.84f, 0.86f, 0.90f })
        {
            var r = Pressed(0.22f, hugs, joined: false, bust: 0.07f, sways: true, uneven: true, size);
            t.Check($"kiss pressed close, 1.00 and {size:F2}{(hugs ? ", in a hug" : string.Empty)}, swaying at a frame rate that goes up and down: the faces move {r.Shake * 1000f:F2} mm a frame at the most, the kiss shown {r.Shown:F2} at the least (lips {r.Lips * 100f:F1} cm)",
                r.Kiss > 0.97f && r.Shake < 0.004f && r.Shown > 0.99f && r.Lips < 0.02f);
        }

        var flat = Pressed(0.32f, hugs: false, joined: false, bust: 0f);
        t.Check($"kiss, 1.00 with no breasts and 0.86, 32 cm apart: room enough, so the small one leans in ({-flat.Back * 1000f:F0} mm), its face {Cm(flat.Face)} cm off the chest, and the lips meet ({flat.Lips * 100f:F1} cm)",
            flat.Kiss > 0.97f && flat.Back < 0f && flat.Face > 0.01f && flat.Lips < 0.015f);
    }

    private static (World World, Member A, Member B) Scene(FakeCharacter one, FakeCharacter two, bool kissA, bool kissB, bool hugs)
    {
        var (world, a, b) = SceneKit.FieldScene(one, two);
        (a.Setup.Kiss, b.Setup.Kiss) = (kissA, kissB);
        (a.Setup.Hugs, b.Setup.Hugs) = (hugs, hugs);
        (a.Setup.Holding, b.Setup.Holding) = (false, false);
        foreach (var hand in a.Setup.Hands!.Concat(b.Setup.Hands!))
            hand.Touch = false;
        return (world, a, b);
    }

    /// <summary> No hug: the upper bodies lean in and the heads do the rest. </summary>
    private static void Alone(T t, float apart, float scaleA, float scaleB)
    {
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f, scaleA);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, apart), 180f, scaleB);
        var (world, a, b) = Scene(one, two, true, true, hugs: false);
        world.Run(3);
        var before = Heads(one, two);
        var (step, last, worst, headsWere) = (0f, float.MaxValue, 0f, before);
        var (wasOne, wasTwo, mostOne, mostTwo) = (Neck(one), Neck(two), 0f, 0f);
        for (var frame = 0; frame < 240; frame++)
        {
            world.Frame();
            (mostOne, mostTwo) = (MathF.Max(mostOne, Neck(one)), MathF.Max(mostTwo, Neck(two)));
            var heads = Heads(one, two);
            step = MathF.Max(step, MathF.Abs(heads - headsWere));
            headsWere = heads;
            last = Gap(a, b);
            worst = MathF.Max(worst, MathF.Abs(a.KissWeight - b.KissWeight));
        }

        var label = $"kiss, {apart * 100f:F0} cm apart, heights {scaleA:F2} and {scaleB:F2}";
        t.Check($"{label}: the two kiss ({a.KissWeight:F2} and {b.KissWeight:F2}), the heads come from {before * 100f:F1} cm to {headsWere * 100f:F1} cm apart and the mouths to {last * 100f:F1} cm, {step * 1000f:F1} mm in a frame at the most",
            ReferenceEquals(a.KissPartner, b) && ReferenceEquals(b.KissPartner, a) && a.KissWeight > 0.97f && worst < 0.05f && last < 0.02f && headsWere < before - 0.08f && step < 0.012f);
        // The higher one bows its neck as far as one that bows may; the lower one, and two of one height, no further than before.
        float Most(bool bows) => scaleA == scaleB ? 20f : bows ? KissSolve.NeckMost : 22f;
        t.Check($"{label}: their eyes shut ({a.KissEyes:F2} and {b.KissEyes:F2}) and lips go out ({a.KissFace:F2} and {b.KissFace:F2}), the bodies lean in ({a.Lean.Length() * 57.3f:F0} and {b.Lean.Length() * 57.3f:F0} degrees) with the necks bent {mostOne - wasOne:F0} and {mostTwo - wasTwo:F0} degrees more at the most, and nobody hugs",
            mostOne - wasOne < Most(scaleA > scaleB) && mostTwo - wasTwo < Most(scaleB > scaleA) && a.KissEyes > 0.9f && b.KissEyes > 0.9f && a.KissFace > 0.9f && b.KissFace > 0.9f && a.Lean.Length() * 57.3f is > 2f and <= KissSolve.LeanMost * 1.8f + 1f && a.HugPartner == null);

        two.Place(new Vector3(0f, 0f, 1.2f), 180f, scaleB);
        world.Run(240);
        t.Check($"{label}: one steps back, and the kiss is over: faces, heads and backs as the animation has them",
            a.KissPartner == null && b.KissPartner == null && a.KissFace == 0f && a.Lean == Vector3.Zero && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _)
            && world.Notes.Any(note => note.Contains("ends the kiss")));
    }

    /// <summary> Further apart than a kiss reaches, and no hug: nobody bows over for it. </summary>
    private static void TooFar(T t)
    {
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.46f), 180f);
        var (world, a, b) = Scene(one, two, true, true, hugs: false);
        world.Run(180);
        t.Check("kiss: standing as far apart as a hug reaches, with no hug, nobody kisses and nothing moves",
            a.KissPartner == null && b.KissPartner == null && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));
    }

    private static float Between(FakeCharacter body, string one, string two) => Vector3.Distance(body.Now(one, 1).Pos, body.Now(two, 1).Pos);

    private static float Turned(FakeCharacter body, string bone, string against)
        => 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(body.Now(bone, 1).Rot), Quaternion.Normalize(body.Now(against, 1).Rot))), 0f, 1f)) * 180f / MathF.PI;

    /// <summary> On bodies with a whole face, ears and a tail: the eyes shut, the lips come together, the ears fold and twitch, the tail wags; and all of it goes again. </summary>
    private static void FaceEarsAndTail(T t)
    {
        using var one = BenchBody.Make(Vector3.Zero, 0f);
        using var two = BenchBody.Make(new Vector3(0f, 0f, 0.32f), 180f);
        var (world, a, b) = Scene(one, two, true, true, hugs: false);
        world.Reactions = true;
        world.Run(3);
        var (lips, ears) = (Between(one, "j_f_uslip_l", "j_f_uslip_r"), Turned(one, "j_mimi_l", "j_f_face"));
        var (fold, twitch, least, most, headFar, headStep) = (0f, 0f, float.MaxValue, float.MinValue, 0f, 0f);
        var (headFirst, headWas) = (Vector3.Zero, Vector3.Zero);
        for (var frame = 0; frame < 720; frame++)
        {
            world.Frame();
            if (frame < 240)
                continue;

            var ear = MathF.Abs(Turned(one, "j_mimi_l", "j_f_face") - ears);
            (fold, twitch) = (frame == 240 ? ear : MathF.Min(fold, ear), MathF.Max(twitch, ear));
            var tip = one.WorldNow("n_sippo_e").X;
            (least, most) = (MathF.Min(least, tip), MathF.Max(most, tip));
            var head = one.WorldNow("j_f_face", 1);
            if (frame == 240)
                (headFirst, headWas) = (head, head);
            (headFar, headStep, headWas) = (MathF.Max(headFar, Vector3.Distance(head, headFirst)), MathF.Max(headStep, Vector3.Distance(head, headWas)), head);
        }

        var (upper, lower, lipsNow) = (LidPoints(one, "j_f_mabup_01_l"), LidPoints(one, "j_f_mabdn_01_l"), Between(one, "j_f_uslip_l", "j_f_uslip_r"));
        t.Check($"kiss, whole faces: the two kiss (mouths {a.KissGap * 100f:F1} cm apart), the eyes shut (the upper lid turned {-upper:F1} degrees down round the eye, the lower one {lower:F1} up) and the lips come together (corners from {lips * 1000f:F1} to {lipsNow * 1000f:F1} mm)",
            a.KissWeight > 0.97f && a.KissGap is >= 0f and < 0.02f && upper < -30f * LinkEngine.KissEyesShare && lower > 8f * LinkEngine.KissEyesShare && lipsNow < lips - 0.004f);
        t.Check($"kiss, ears and tail: glad ({a.Glad:F2}), the ears fold back ({fold:F1} degrees at the least) and twitch ({twitch:F1} at the most), the tail wags ({(most - least) * 100f:F1} cm at its tip)",
            a.Glad > 0.5f && fold > 1.5f && twitch > fold + 2f && most - least > 0.02f);
        t.Check($"kiss: the heads move a little while they kiss ({headFar * 1000f:F1} mm to and fro, {headStep * 1000f:F2} mm in a frame at the most)", headFar is > 0.003f and < 0.03f && headStep < 0.001f);

        a.Setup.Reacts = false;
        world.Run(120);
        t.Check($"kiss, ears and tail: with \"Reacts\" off the kiss goes on ({a.KissWeight:F2}) and the ears and tail keep still ({a.Glad:F2})", a.KissWeight > 0.97f && a.Glad == 0f && b.Glad > 0.5f);

        two.Place(new Vector3(0f, 0f, 1.2f), 180f, 1f);
        world.Run(300);
        t.Check("kiss, whole faces: stepping apart, faces, ears and tails are as the animation has them", a.Glad == 0f && b.Glad == 0f && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));
    }

    /// <summary> How far up from straight ahead a lid's bone points, round the eye, in degrees; below zero, down. Straight ahead is as the bone it hangs on has it. </summary>
    private static float LidPoints(FakeCharacter body, string lid)
    {
        var local = Quaternion.Normalize(Quaternion.Conjugate(body.Now("j_f_mab_" + lid[^1], 1).Rot) * body.Now(lid, 1).Rot);
        return -MathF.IEEERemainder(2f * MathF.Atan2(local.X, local.W), 2f * MathF.PI) * 180f / MathF.PI;
    }

    /// <summary> Eyes in a kiss: the lids turn shut round the eye, by as much as the face's own pose at rest tells, a blink of the animation gives way, and it can be switched off. </summary>
    private static void EyesShut(T t)
    {
        const float rad = MathF.PI / 180f;
        using var one = BenchBody.Make(Vector3.Zero, 0f);
        using var two = BenchBody.Make(new Vector3(0f, 0f, 0.32f), 180f);

        // The second face tells where its lids are, as a real one does: at rest the upper lids point 20 degrees up from the eye, the lower ones 30 down.
        foreach (var side in new[] { "l", "r" })
        {
            two.Rest("j_f_mabup_01_" + side).Rot = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -20f * rad);
            two.Rest("j_f_mabdn_01_" + side).Rot = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 30f * rad);
        }

        two.TakeReference();
        var (world, a, b) = Scene(one, two, true, true, hugs: false);
        world.Reactions = true;
        world.Run(3);
        var open = (LidPoints(two, "j_f_mabup_01_l"), LidPoints(two, "j_f_mabdn_01_l"));
        world.Run(240);

        var plain = (Up: LidPoints(one, "j_f_mabup_01_l"), Down: LidPoints(one, "j_f_mabdn_01_r"));
        var (down, up) = ((LinkEngine.LidDown * LinkEngine.KissEyesShare) * LinkEngine.EyeOpenUsual, (LinkEngine.LidUp * LinkEngine.KissEyesShare) * LinkEngine.EyeOpenUsual);
        t.Check($"kiss, eyes: on a face that tells nothing of its lids, they turn as on a usual eye: the upper one {-plain.Up:F1} degrees down, the lower one {plain.Down:F1} up, the same on both sides",
            a.KissFace > 0.95f && MathF.Abs(-plain.Up - down) < 0.5f && MathF.Abs(plain.Down - up) < 0.5f
            && MathF.Abs(LidPoints(one, "j_f_mabup_01_r") - plain.Up) < 0.01f && MathF.Abs(LidPoints(one, "j_f_mabdn_01_l") - plain.Down) < 0.01f);

        var told = (Up: LidPoints(two, "j_f_mabup_01_l"), Down: LidPoints(two, "j_f_mabdn_01_l"));
        t.Check($"kiss, eyes: a face whose lids are {open.Item1 - open.Item2:F0} degrees apart at rest (upper at {open.Item1:F0}, lower at {open.Item2:F0}) closes by that, a little: the upper lid comes to {told.Up:F1}, the lower one to {told.Down:F1}, still {told.Up - told.Down:F1} degrees apart",
            MathF.Abs(open.Item1 - 20f) < 0.1f && MathF.Abs(open.Item2 + 30f) < 0.1f && MathF.Abs(told.Up - (20f - LinkEngine.LidDown * LinkEngine.KissEyesShare * 50f)) < 0.5f && MathF.Abs(told.Down - (-30f + LinkEngine.LidUp * LinkEngine.KissEyesShare * 50f)) < 0.5f && told.Down < told.Up);

        // The animation blinks: the eye that is shut stays as it is.
        one.Rest("j_f_mabup_01_l").Rot = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 25f * rad);
        world.Run(2);
        var blink = LidPoints(one, "j_f_mabup_01_l");
        one.Rest("j_f_mabup_01_l").Rot = Quaternion.Identity;
        world.Run(2);
        t.Check($"kiss, eyes: a blink of the animation does not show in an eye that is shut (the lid stays at {blink:F1} degrees, {MathF.Abs(blink - plain.Up):F2} off)", MathF.Abs(blink - plain.Up) < 0.5f);

        // The game's shut-eyes face has the eyes shut: the lids are left to it, and come back to the kiss without it, each over a quarter second.
        a.EyesShutByFace = true;
        world.Run(30);
        var left = (Up: LidPoints(one, "j_f_mabup_01_l"), Down: LidPoints(one, "j_f_mabdn_01_l"));
        a.EyesShutByFace = false;
        world.Run(30);
        t.Check($"kiss, eyes: with the game's shut-eyes face on, the lids are as the animation has them ({left.Up:F2} and {left.Down:F2} degrees), the other's still turned shut; without it they turn shut again",
            MathF.Abs(left.Up) < 0.01f && MathF.Abs(left.Down) < 0.01f && a.KissWeight > 0.97f && MathF.Abs(LidPoints(two, "j_f_mabup_01_l") - told.Up) < 0.5f
            && MathF.Abs(LidPoints(one, "j_f_mabup_01_l") - plain.Up) < 0.5f);

        a.Setup.KissEyes = false;
        world.Run(30);
        var (stays, lips) = (LidPoints(one, "j_f_mabup_01_l"), Between(one, "j_f_uslip_l", "j_f_uslip_r"));
        t.Check($"kiss, eyes: switched off, the eyes stay as the animation has them ({stays:F2} and {LidPoints(one, "j_f_mabdn_01_l"):F2} degrees) while the kiss goes on ({a.KissWeight:F2}, lip corners {lips * 1000f:F1} mm apart); the other's stay shut ({LidPoints(two, "j_f_mabup_01_l"):F1})",
            MathF.Abs(stays) < 0.01f && MathF.Abs(LidPoints(one, "j_f_mabdn_01_l")) < 0.01f && a.KissWeight > 0.97f && lips < 0.04f && MathF.Abs(LidPoints(two, "j_f_mabup_01_l") - told.Up) < 0.5f);

        two.Place(new Vector3(0f, 0f, 1.2f), 180f, 1f);
        world.Run(300);
        t.Check("kiss, eyes: stepping apart, both faces are as the animation has them", one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));

        var setup = CharacterSetup.CreateDefault("Mira Sol");
        var on = setup.KissEyes && ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var seen, out _) && seen.KissEyes && !ShareCode.Encode(setup).Contains(nameof(CharacterSetup.KissEyes));
        setup.KissEyes = false;
        var off = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var without, out _) && !without.KissEyes;
        t.Check("kiss, eyes: on in every setup, new or from before; pairs get it switched off with the setup", on && off);
    }

    private static readonly string[] GameLids = ["j_f_mabup_01_", "j_f_mabup_02out_", "j_f_mabup_03in_", "j_f_mabdn_01_", "j_f_mabdn_02out_", "j_f_mabdn_03in_"];

    /// <summary> How a lid bone of the game's face is turned against the eye it hangs on: degrees up about the eye's own hinge, and how far it is turned any other way.
    /// The hinge of either eye points to the body's right, so up is the same way round on both. </summary>
    private static (float Up, float Off) GameLid(FakeCharacter body, string lid)
    {
        var local = Quaternion.Normalize(Quaternion.Conjugate(body.Now("j_f_mab_" + lid[^1], 1).Rot) * body.Now(lid, 1).Rot);
        if (local.W < 0f)
            local = Quaternion.Negate(local);
        var up = MathF.IEEERemainder(2f * MathF.Atan2(local.Z, local.W), 2f * MathF.PI) * 180f / MathF.PI;
        return (up, 2f * MathF.Asin(Math.Clamp(MathF.Sqrt(local.X * local.X + local.Y * local.Y), 0f, 1f)) * 180f / MathF.PI);
    }

    /// <summary> Eyes on the game's own face skeleton, where the outer and inner bones of a lid hang on its middle one and the lids turn about an eye that looks a little outward. </summary>
    private static void EyesOnTheGameFace(T t)
    {
        const float rad = MathF.PI / 180f;
        using var one = EnteringTests.GameFaceBody(Vector3.Zero, 0f, turnedAsInGame: true);
        using var two = EnteringTests.GameFaceBody(new Vector3(0f, 0f, 0.3f), 180f, turnedAsInGame: true);

        // The second face is one whose middle lid bones tell nothing at rest while the outer and inner ones do, as a Lalafell's: 11 degrees up, 12 down.
        foreach (var side in new[] { "l", "r" })
        {
            var eye = two.Rest("j_f_mab_" + side).Rot;
            foreach (var lid in GameLids)
            {
                var at = lid.Contains("_01_") ? 0f : lid.Contains("mabup") ? 11f : -12f;
                two.Rest(lid + side).Rot = Quaternion.Normalize(eye * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, at * rad));
            }
        }

        two.TakeReference();
        var (world, a, b) = Scene(one, two, true, true, hugs: false);
        world.Reactions = true;
        world.Run(3);
        var open = GameLids.Select(lid => GameLid(one, lid + "l")).ToArray();
        var openRight = GameLids.Select(lid => GameLid(one, lid + "r")).ToArray();
        world.Run(240);

        // Au Ra, as the game's files have her: upper lids 10 degrees up at rest, lower ones 20 down, 30 apart.
        var (upAt, downAt) = (10f - (LinkEngine.LidDown * LinkEngine.KissEyesShare) * 30f, -20f + (LinkEngine.LidUp * LinkEngine.KissEyesShare) * 30f);
        var said = new List<string>();
        var (fine, straight, most) = (a.KissEyes > 0.99f, true, 0f);
        foreach (var side in new[] { "l", "r" })
        {
            for (var i = 0; i < GameLids.Length; i++)
            {
                var lid = GameLids[i];
                var (up, off) = GameLid(one, lid + side);
                var want = lid.Contains("mabup") ? upAt : downAt;
                fine &= MathF.Abs(up - want) < 0.5f;

                // The outer and inner bones stand 10 degrees out of the hinge's plane at rest: that stays as it was.
                var more = MathF.Abs(off - (side == "l" ? open[i] : openRight[i]).Off);
                straight &= more < 0.5f;
                most = MathF.Max(most, more);
                if (side == "l")
                    said.Add($"{lid[4..^1]} {up:F1}");
            }
        }

        t.Check($"kiss, eyes, the game's own face: with the outer and inner bones of a lid hanging on its middle one, all three end at the same turn, no bone turned twice: upper lids from {open[0].Up:F0} to {upAt:F1} degrees, lower ones from {open[3].Up:F0} to {downAt:F1}, on both eyes ({string.Join(", ", said)})",
            MathF.Abs(open[0].Up - 10f) < 0.2f && MathF.Abs(open[3].Up + 20f) < 0.2f && fine);
        t.Check($"kiss, eyes, the game's own face: the lids turn about the eye's own hinge, which looks a little outward, and no other way ({most:F2} degrees more off it than at rest, at the most)", straight);

        var (outerUp, outerDown, middleUp, middleDown) = (GameLid(two, "j_f_mabup_02out_l").Up, GameLid(two, "j_f_mabdn_03in_r").Up, GameLid(two, "j_f_mabup_01_r").Up, GameLid(two, "j_f_mabdn_01_l").Up);
        var (wantUp, wantDown) = (11f - (LinkEngine.LidDown * LinkEngine.KissEyesShare) * 23f, -12f + (LinkEngine.LidUp * LinkEngine.KissEyesShare) * 23f);
        t.Check($"kiss, eyes, the game's own face: where the middle lid bones tell nothing and the outer ones are 23 degrees apart, the eye shuts by those 23: the outer bones come to {outerUp:F1} and {outerDown:F1} degrees, the middle ones turn by as much ({middleUp:F1} and {middleDown:F1})",
            b.KissEyes > 0.99f && MathF.Abs(outerUp - wantUp) < 0.5f && MathF.Abs(outerDown - wantDown) < 0.5f
            && MathF.Abs(middleUp + (LinkEngine.LidDown * LinkEngine.KissEyesShare) * 23f) < 0.5f && MathF.Abs(middleDown - (LinkEngine.LidUp * LinkEngine.KissEyesShare) * 23f) < 0.5f);

        two.Place(new Vector3(0f, 0f, 1.2f), 180f, 1f);
        world.Run(300);
        t.Check("kiss, eyes, the game's own face: stepping apart, both faces are as the animation has them", one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));
    }

    /// <summary> Eyes in a kiss as bodies in the game have it: lips that cannot meet, a head that keeps moving, a kiss cut short, a hand at the ears. </summary>
    private static void EyesStayShut(T t)
    {
        var shutAt = -(LinkEngine.LidDown * LinkEngine.KissEyesShare) * LinkEngine.EyeOpenUsual;

        // One taller than the other, with a hug and without: however near the mouths get, the eyes are shut.
        var said = new List<string>();
        var all = true;
        foreach (var (big, little, apart, hugs) in new[] { (1.06f, 0.94f, 0.34f, true), (1.08f, 0.92f, 0.34f, true), (1.08f, 0.92f, 0.42f, true), (1.06f, 0.94f, 0.3f, false), (1.08f, 0.92f, 0.3f, false) })
        {
            using var tall = BenchBody.Make(Vector3.Zero, 0f, big);
            using var small = BenchBody.Make(new Vector3(0f, 0f, apart), 180f, little);
            var (world, a, b) = Scene(tall, small, true, true, hugs);
            world.Reactions = true;
            world.Run(360);
            var (up, other) = (LidPoints(tall, "j_f_mabup_01_l"), LidPoints(small, "j_f_mabup_01_r"));
            var fine = a.KissWeight > 0.97f && a.KissGap is >= 0f and < 0.03f && a.KissEyes > 0.99f && b.KissEyes > 0.99f && MathF.Abs(up - shutAt) < 0.5f && MathF.Abs(other - shutAt) < 0.5f;
            all &= fine;
            said.Add($"{big:F2} and {little:F2}{(hugs ? " in a hug" : string.Empty)}: mouths {a.KissGap * 100f:F1} cm apart, lips out {a.KissFace:F2}, eyes {a.KissEyes:F2} with the lids at {up:F1} and {other:F1}{(fine ? string.Empty : " (WRONG)")}");
        }

        t.Check($"kiss, different heights: with mouths up to 23 cm apart in height the two kiss, in a hug as without one, and their eyes are shut (lids at {shutAt:F1} degrees) ({string.Join("; ", said)})", all);

        // Mouths a third of a metre apart in height still meet: the taller one bows down, the other comes up on its toes.
        using (var tall = BenchBody.Make(Vector3.Zero, 0f, 1.12f))
        using (var small = BenchBody.Make(new Vector3(0f, 0f, 0.34f), 180f, 0.88f))
        {
            var (world, a, b) = Scene(tall, small, true, true, hugs: true);
            world.Run(360);
            t.Check($"kiss, different heights: with mouths 34 cm apart in height they kiss too (lips {a.KissGap * 100f:F1} cm apart, the taller one leaning {a.Lean.Length() * 57.3f:F0} degrees)",
                a.KissWeight > 0.97f && a.KissGap is >= 0f and < LinkEngine.KissLips + 0.006f);
        }

        // Too far apart in height to meet: nobody bows over for nothing.
        using (var tall = BenchBody.Make(Vector3.Zero, 0f, 1.35f))
        using (var small = BenchBody.Make(new Vector3(0f, 0f, 0.34f), 180f, 0.80f))
        {
            var (world, a, b) = Scene(tall, small, true, true, hugs: true);
            world.Reactions = true;
            world.Run(360);
            t.Check($"kiss, different heights: with mouths 80 cm apart in height nobody kisses and nobody bows for it (lean {a.Lean.Length() * 57.3f:F1} degrees, eyes {a.KissEyes:F2})",
                a.KissPartner == null && b.KissPartner == null && a.Lean == Vector3.Zero && a.KissEyes == 0f && LidPoints(tall, "j_f_mabup_01_l") > -0.5f);
        }

        using var one = BenchBody.Make(Vector3.Zero, 0f);
        using var two = BenchBody.Make(new Vector3(0f, 0f, 0.32f), 180f);
        {
            var (world, a, b) = Scene(one, two, true, true, hugs: false);
            world.Reactions = true;

            // The lids come down before the lips meet, and in one go.
            var (shutFrame, nearFrame, back) = (-1, -1, 0f);
            var was = LidPoints(one, "j_f_mabup_01_l");
            for (var frame = 0; frame < 240; frame++)
            {
                world.Frame();
                var lid = LidPoints(one, "j_f_mabup_01_l");
                back = MathF.Max(back, lid - was);
                was = lid;
                if (shutFrame < 0 && lid < shutAt + 1f)
                    shutFrame = frame;
                if (nearFrame < 0 && a.KissGap is >= 0f and < 0.02f)
                    nearFrame = frame;
            }

            t.Check($"kiss, eyes: the lids come down in one go ({back:F2} degrees back up at the most) and are shut {(nearFrame - shutFrame) / 60f:F2} s before the lips meet",
                shutFrame > 0 && nearFrame > shutFrame && back < 0.05f);

            // The other keeps moving, to and fro and up and down, as an animation that breathes and shifts its weight.
            var (least, most, gapMost, faceLeast) = (float.MaxValue, float.MinValue, 0f, 1f);
            for (var frame = 0; frame < 360; frame++)
            {
                var sway = MathF.Sin(frame / 60f * 2f * MathF.PI * 1.3f);
                two.Place(new Vector3(0.02f * sway, 0.015f * MathF.Sin(frame / 60f * 5f), 0.335f + 0.035f * sway), 180f, 1f);
                world.Frame();
                var lid = LidPoints(one, "j_f_mabup_01_l");
                (least, most) = (MathF.Min(least, lid), MathF.Max(most, lid));
                (gapMost, faceLeast) = (MathF.Max(gapMost, a.KissGap), MathF.Min(faceLeast, a.KissFace));
            }

            t.Check($"kiss, eyes: while the other sways 7 cm to and fro the lids keep still ({most - least:F2} degrees between the most and the least shut; mouths up to {gapMost * 100f:F1} cm apart, lips out {faceLeast:F2} at the least)",
                a.KissWeight > 0.9f && most - least < 0.5f && MathF.Abs(least - shutAt) < 0.5f);

            // A hand at the ears while they kiss: the pleased face waits, the mouth stays shut and the lids where they are.
            two.Place(new Vector3(0f, 0f, 0.32f), 180f, 1f);
            world.Run(90);
            Quaternion Jaw() => Quaternion.Normalize(Quaternion.Conjugate(one.Now("j_f_face", 1).Rot) * one.Now("j_f_ago", 1).Rot);
            var (jaw, lidWas) = (Jaw(), LidPoints(one, "j_f_mabup_01_l"));
            world.BeforeStep = () => a.EarsFelt = 1f;
            world.Run(120);
            world.BeforeStep = null;
            var opened = 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(jaw, Jaw())), 0f, 1f)) * 180f / MathF.PI;
            t.Check($"kiss, eyes: petted at the ears meanwhile (pleased {a.React.Pleased:F2}), the jaw stays as it was ({opened:F2} degrees) and the lids too ({LidPoints(one, "j_f_mabup_01_l") - lidWas:F2} degrees)",
                a.React.Pleased > 0.3f && opened < 0.2f && MathF.Abs(LidPoints(one, "j_f_mabup_01_l") - lidWas) < 0.2f);
            world.Run(120);

            // Cut short: the other is gone in one frame. The eyes open softly, not in a frame.
            two.Place(new Vector3(0f, 0f, 1.5f), 180f, 1f);
            var (fastest, openAfter) = (0f, -1);
            was = LidPoints(one, "j_f_mabup_01_l");
            for (var frame = 0; frame < 120; frame++)
            {
                world.Frame();
                var lid = LidPoints(one, "j_f_mabup_01_l");
                fastest = MathF.Max(fastest, MathF.Abs(lid - was));
                was = lid;
                if (openAfter < 0 && MathF.Abs(lid) < 0.5f)
                    openAfter = frame;
            }

            t.Check($"kiss, eyes: the other gone in one frame, the eyes open in {openAfter / 60f:F2} s, {fastest:F1} degrees in a frame at the most", openAfter is > 6 and < 60 && fastest < 8f);
        }
    }

    /// <summary> The frames at which the first of two kissing bodies twitches an ear, for ten seconds. </summary>
    private static List<int> EarTwitches()
    {
        using var one = BenchBody.Make(Vector3.Zero, 0f);
        using var two = BenchBody.Make(new Vector3(0f, 0f, 0.32f), 180f);
        var (world, a, _) = Scene(one, two, true, true, hugs: false);
        world.Reactions = true;
        var (at, count) = (new List<int>(), 0);
        for (var frame = 0; frame < 600; frame++)
        {
            world.Frame();
            if (a.EarsCount != count)
                at.Add(frame);
            count = a.EarsCount;
        }

        return at;
    }

    /// <summary> What a body does must not go by what else was made in the same run: the recorded poses are played in runs of their own. </summary>
    private static void SameInEveryRun(T t)
    {
        var first = EarTwitches();
        for (var k = 0; k < 7; k++)
            _ = new Member(CharacterSetup.CreateDefault("nobody"), "nobody");
        var again = EarTwitches();
        t.Check($"kiss, ears: they twitch at the same moments however many characters were made before ({first.Count} twitches in ten seconds, the first at frame {(first.Count > 0 ? first[0] : -1)})",
            first.Count >= 3 && first.SequenceEqual(again));
    }

    /// <summary> Both must have it on. </summary>
    private static void OnlyOne(T t)
    {
        using var one = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var two = FakeCharacter.Soft(new Vector3(0f, 0f, 0.32f), 180f);
        var (world, a, b) = Scene(one, two, true, false, hugs: false);
        world.Run(180);
        t.Check("kiss: with only one of the two having it on, nobody kisses and nothing moves", a.KissPartner == null && b.KissPartner == null && a.KissWeight == 0f && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));

        b.Setup.Kiss = true;
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = false;
        world.Run(180);
        t.Check("kiss: with every hand of one switched off, nobody kisses either", a.KissPartner == null && a.KissWeight == 0f);
    }

    /// <summary> With hugs on too: the two hug and kiss, the heads face to face rather than passing beside each other. </summary>
    private static void WithAHug(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.38f), 180f);
        var (world, a, b) = Scene(one, two, true, true, hugs: true);
        world.Run(300);
        var gap = Gap(a, b);
        t.Check($"kiss in a hug: the two hug ({a.HugWeight:F2}) and kiss ({a.KissWeight:F2}), mouths {gap * 100f:F1} cm apart, faces on ({a.KissFace:F2})",
            ReferenceEquals(a.HugPartner, b) && a.HugWeight > 0.9f && a.KissWeight > 0.97f && gap < 0.03f && a.KissFace > 0.8f);

        (a.Setup.Kiss, b.Setup.Kiss) = (false, false);
        world.Run(240);
        t.Check($"kiss in a hug: kisses switched off, the kiss ends and the hug goes on ({a.HugWeight:F2}), the faces as they were",
            a.KissPartner == null && a.KissFace == 0f && a.HugWeight > 0.9f);
    }
}
