using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Hand-holding. Two bodies stand side by side facing +Z, 60 cm apart: the first one's right hand and the second
/// one's left hand hang about 12 cm from each other.
/// </summary>
internal static unsafe class HandTests
{
    private const int Right = 0;
    private const int Left = 1;

    public static void Run(T t)
    {
        ReachMaths(t);
        BasicHold(t);
        NoFlutterAtTheEdge(t);
        TooFarApart(t);
        DriftingApartLetsGo(t);
        KeptPose(t);
        ThreeInARow(t);
        OneHandOnePartner(t);
        SwitchedOff(t);
        OutOfArmsReach(t);
        ScaledBodies(t);
        MovedGrip(t);
        PartnerAway(t);
    }

    /// <summary>
    /// The other character stops being drawn for a while and is in the scene without a skeleton. The hand that
    /// held it lets go at once, and takes hold again once it is back.
    /// </summary>
    private static void PartnerAway(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        world.Run(120);
        var right = a.Hands[Right];
        t.Check("away: holding to begin with", ReferenceEquals(right.Partner, b.Hands[Left]) && right.Weight == 1f);

        world.Away.Add(two);
        world.Frame();
        t.Check("away: the moment the other goes, the arm is as the animation has it", right.Weight == 0f && one.PoseIsUntouched(out _));
        world.Run(30);
        t.Check("away: and the hand is free", right.Partner == null && !b.Hands[Left].Found && one.PoseIsUntouched(out _));

        world.Away.Remove(two);
        world.Run(120);
        t.Check("away: back again, they hold again", ReferenceEquals(right.Partner, b.Hands[Left]) && right.Weight == 1f
                                                    && world.Notes.Count(n => n.StartsWith("One \"Right hand\" takes")) == 2);
    }

    /// <summary> The spot in a hand that meets the other hand can be moved, along the hand bone's own three directions. </summary>
    private static void MovedGrip(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");

        world.Frame();
        var right = a.Hands[Right];
        var left = b.Hands[Left];
        var reach = right.ReachWorld;
        t.NearV("moved grip: unmoved, the spot is where the bones put it", right.GripWorld, RestGrip(one, "r"), 1e-5f);

        // 2 cm toward the other body and 1 cm forward.
        var move = new Vector3(-0.02f, 0f, 0.01f);
        a.Setup.Hands![Right].Offset = move;
        world.Frame();
        t.NearV("moved grip: the spot goes where the three numbers say", right.GripWorld, RestGrip(one, "r") + move, 1e-5f);
        t.NearV("moved grip: the engine keeps where it was", right.GripBaseWorld, RestGrip(one, "r"), 1e-5f);
        t.NearV("moved grip: the other hand's spot is its own", left.GripWorld, RestGrip(two, "l"), 1e-5f);
        t.NearV("moved grip: and so is this body's other hand", a.Hands[Left].GripWorld, RestGrip(one, "l"), 1e-5f);

        world.Run(120);
        t.Check("moved grip: they hold", ReferenceEquals(right.Partner, left) && right.Weight == 1f && left.Weight == 1f);

        // The moved spot is part of the hand: it turned with it, and it is what sits on the other hand now.
        var wrist = one.Now("j_te_r");
        var inHand = (one.Rest("j_naka_a_r").Pos - one.Rest("j_te_r").Pos) * 0.5f + move;
        var spotNow = one.World(wrist.Pos + Vector3.Transform(inHand, wrist.Rot));
        var palms = Vector3.Distance(Grip(one, "r"), Grip(two, "l"));
        t.Near("moved grip: the moved spot meets the other hand", Vector3.Distance(spotNow, Grip(two, "l")), 0f, 0.001f);
        t.Check($"moved grip: so the middles of the palms no longer do ({palms * 100f:F1} cm apart)", palms > 0.015f);
        t.Check($"moved grip: neither arm is left short ({right.Shortfall * 1000f:F2} mm)", right.Shortfall < 0.0005f && left.Shortfall < 0.0005f);
        t.Near("moved grip: the forearm keeps its length", Vector3.Distance(one.Now("j_ude_b_r").Pos, one.Now("j_te_r").Pos),
            Vector3.Distance(one.Rest("j_ude_b_r").Pos, one.Rest("j_te_r").Pos), 1e-5f);
        t.Check("moved grip: every bone is a valid number", one.Now("j_te_r").IsFinite && one.Now("j_naka_b_r").IsFinite && two.Now("j_te_l").IsFinite);

        // What is drawn on the body sits on the hand as it is shown: on the raised hand while it holds, not where
        // the animation left it.
        var held = SpotMarker.Of(right);
        t.NearV("moved grip: while holding, the marker's ring is on the moved spot of the hand as shown", held.Spot, spotNow, 1e-4f);
        t.NearV("moved grip: and it starts at the middle of that hand's palm", held.From, Grip(one, "r"), 1e-4f);
        t.Check($"moved grip: which is not where the animation left the hand ({Vector3.Distance(held.From, RestGrip(one, "r")) * 100f:F1} cm from there)",
            Vector3.Distance(held.From, RestGrip(one, "r")) > 0.02f);
        t.Near("moved grip: the ring is as far from the palm's middle as the numbers say", Vector3.Distance(held.Spot, held.From), move.Length(), 1e-5f);
        t.NearV("moved grip: its X line follows the hand bone as it is now", held.X - held.From, Vector3.Transform(Vector3.UnitX, wrist.Rot) * SpotMarker.AxisLength, 1e-5f);

        // A spot further out along the forearm lets the arm reach that much further.
        var forearm = Vector3.Normalize(one.Rest("j_te_r").Pos - one.Rest("j_ude_b_r").Pos);
        a.Setup.Hands[Right].Offset = forearm * 0.03f;
        world.Frame();
        t.Near("moved grip: 3 cm further out is 3 cm more reach", right.ReachWorld - reach, 0.03f, 1e-5f);

        // Let go, and turn the hand bone. It takes its three directions with it: a quarter turn about its Z puts
        // its X where its Y was.
        world.HandsEnabled = false;
        world.Run(90);
        one.Rest("j_te_r").Rot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        a.Setup.Hands[Right].Offset = new Vector3(0.02f, 0f, 0f);
        world.Frame();
        t.Check("moved grip: hand-holding off, the hand is free again", right.Weight == 0f && !right.Holding);
        t.NearV("moved grip: a turned hand takes its directions with it", right.GripWorld - right.GripBaseWorld, new Vector3(0f, 0.02f, 0f), 1e-5f);

        var marker = SpotMarker.Of(right);
        t.NearV("moved grip: on a free hand the marker starts where the bones put the spot", marker.From, RestGrip(one, "r"), 1e-5f);
        t.NearV("moved grip: and runs to where the numbers move it", marker.Spot - marker.From, new Vector3(0f, 0.02f, 0f), 1e-5f);
        t.NearV("moved grip: its X line points the same way", marker.X - marker.From, new Vector3(0f, SpotMarker.AxisLength, 0f), 1e-5f);

        a.Setup.Hands[Right].Offset = Vector3.Zero;
        world.Frame();
        t.NearV("moved grip: put back, the spot is where the bones put it", right.GripWorld, right.GripBaseWorld, 0f);
    }

    private static Vector3 Grip(FakeCharacter body, string side)
        => (body.WorldNow($"j_te_{side}") + body.WorldNow($"j_naka_a_{side}")) * 0.5f;

    private static Vector3 RestGrip(FakeCharacter body, string side)
        => body.World((body.Rest($"j_te_{side}").Pos + body.Rest($"j_naka_a_{side}").Pos) * 0.5f);

    private static void ReachMaths(T t)
    {
        var shoulder = new Vector3(0, 1.3f, 0);
        var elbow = new Vector3(0.04f, 1.05f, -0.02f);
        var wrist = new Vector3(0.06f, 0.82f, 0.03f);
        var upper = Vector3.Distance(shoulder, elbow);
        var lower = Vector3.Distance(elbow, wrist);

        var rng = new Random(11);
        float worstMiss = 0f, worstLength = 0f, worstSide = 1f;
        for (var k = 0; k < 2000; k++)
        {
            // targets inside the reach, all around the shoulder
            var direction = Vector3.Normalize(new Vector3((float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f));
            var target = shoulder + direction * (0.08f + (float)rng.NextDouble() * (upper + lower - 0.10f));
            var miss = ReachSolver.Solve(shoulder, elbow, wrist, target, out var e, out var w);
            worstMiss = MathF.Max(worstMiss, MathF.Max(miss, Vector3.Distance(w, target)));
            worstLength = MathF.Max(worstLength, MathF.Abs(Vector3.Distance(shoulder, e) - upper));
            worstLength = MathF.Max(worstLength, MathF.Abs(Vector3.Distance(e, w) - lower));

            // the elbow stays on the side it was on, seen from the line shoulder-to-target
            var line = Vector3.Normalize(target - shoulder);
            var before = elbow - shoulder; before -= line * Vector3.Dot(before, line);
            var after = e - shoulder; after -= line * Vector3.Dot(after, line);
            if (before.Length() > 0.01f && after.Length() > 0.005f)
                worstSide = MathF.Min(worstSide, Vector3.Dot(Vector3.Normalize(before), Vector3.Normalize(after)));
        }

        t.Check($"reach: the wrist lands on any target in reach (worst {worstMiss:E1})", worstMiss < 1e-5f);
        t.Check($"reach: both bones keep their length (worst {worstLength:E1})", worstLength < 1e-5f);
        t.Check($"reach: the elbow never flips sides (lowest agreement {worstSide:F3})", worstSide > 0.999f);

        var far = shoulder + new Vector3(0, -2f, 0);
        var shortfall = ReachSolver.Solve(shoulder, elbow, wrist, far, out var fe, out var fw);
        t.Near("reach: too far, the arm goes almost straight", Vector3.Distance(shoulder, fw), (upper + lower) * 0.998f, 1e-5f);
        t.Near("reach: and says how far short it is", shortfall, 2f - (upper + lower) * 0.998f, 1e-4f);
        t.Near("reach: still the right bone lengths", Vector3.Distance(shoulder, fe) + Vector3.Distance(fe, fw), upper + lower, 1e-5f);

        ReachSolver.Solve(shoulder, elbow, wrist, shoulder, out var ce, out var cw);
        t.Check("reach: a target on the shoulder gives a valid arm", float.IsFinite(ce.X + ce.Y + ce.Z + cw.X + cw.Y + cw.Z)
                                                                       && MathF.Abs(Vector3.Distance(shoulder, ce) - upper) < 1e-5f && MathF.Abs(Vector3.Distance(ce, cw) - lower) < 1e-5f);

        // a perfectly straight arm aimed at the target has no side to keep; it must still bend sensibly
        var straightElbow = shoulder + new Vector3(0, -0.25f, 0);
        var straightWrist = shoulder + new Vector3(0, -0.48f, 0);
        ReachSolver.Solve(shoulder, straightElbow, straightWrist, shoulder + new Vector3(0, -0.30f, 0), out var se, out var sw);
        t.Check("reach: a straight arm still finds a bend", float.IsFinite(se.X + se.Y + se.Z) && Vector3.Distance(sw, shoulder + new Vector3(0, -0.30f, 0)) < 1e-5f
                                                              && MathF.Abs(Vector3.Distance(shoulder, se) - 0.25f) < 1e-5f);
    }

    private static void BasicHold(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");

        var halfway = (RestGrip(one, "r") + RestGrip(two, "l")) * 0.5f;
        t.Near("hold: the hands start 11.5 cm apart", Vector3.Distance(RestGrip(one, "r"), RestGrip(two, "l")), 0.115f, 1e-4f);

        // Fade in: watch the wrist for jumps.
        float worstStep = 0f, worstKick = 0f;
        var last = one.Now("j_te_r").Pos;
        var lastStep = Vector3.Zero;
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            var now = one.Now("j_te_r").Pos;
            var step = now - last;
            worstStep = MathF.Max(worstStep, step.Length());
            worstKick = MathF.Max(worstKick, (step - lastStep).Length());
            last = now; lastStep = step;
        }

        var right = a.Hands[Right];
        var left = b.Hands[Left];
        t.Check("hold: both arms found", right.Found && left.Found && a.Hands[Left].Found && b.Hands[Right].Found);
        t.Check("hold: the near hands hold each other", ReferenceEquals(right.Partner, left) && ReferenceEquals(left.Partner, right));
        t.Check("hold: the far hands stay free", a.Hands[Left].Partner == null && b.Hands[Right].Partner == null);
        t.Near("hold: full strength", right.Weight, 1f, 0f);
        t.Near("hold: on both sides", left.Weight, 1f, 0f);
        t.Check($"hold: takes hold smoothly (fastest {worstStep * 1000f:F2} mm per frame, largest change of pace {worstKick * 1000f:F2})", worstStep < 0.008f && worstKick < 0.003f);

        // Arms that hang almost straight have to rise a little to bring the hands together.
        t.Near("hold: the palms meet", Vector3.Distance(Grip(one, "r"), Grip(two, "l")), 0f, 0.001f);
        var met = (Grip(one, "r") + Grip(two, "l")) * 0.5f;
        t.Near("hold: exactly between the two bodies", met.X, halfway.X, 0.0005f);
        t.Check($"hold: close to halfway, raised a little ({(met.Y - halfway.Y) * 1000f:F1} mm)", Vector3.Distance(met, halfway) < 0.025f && met.Y >= halfway.Y - 1e-4f);
        t.NearV("hold: the engine reports the same meeting point", right.MeetWorld, met, 0.001f);
        t.NearV("hold: and the same one for both hands", left.MeetWorld, right.MeetWorld, 0f);
        t.Check($"hold: neither arm is left short ({right.Shortfall * 1000f:F2} mm)", right.Shortfall < 0.0005f && left.Shortfall < 0.0005f);

        foreach (var (body, side, name) in new[] { (one, "r", "first"), (two, "l", "second") })
        {
            float RestDistance(string x, string y) => Vector3.Distance(body.Rest(x).Pos, body.Rest(y).Pos);
            float NowDistance(string x, string y) => Vector3.Distance(body.Now(x).Pos, body.Now(y).Pos);

            t.Near($"hold, {name}: upper arm keeps its length", NowDistance($"j_ude_a_{side}", $"j_ude_b_{side}"), RestDistance($"j_ude_a_{side}", $"j_ude_b_{side}"), 1e-5f);
            t.Near($"hold, {name}: forearm keeps its length", NowDistance($"j_ude_b_{side}", $"j_te_{side}"), RestDistance($"j_ude_b_{side}", $"j_te_{side}"), 1e-5f);
            t.NearV($"hold, {name}: the shoulder stays", body.Now($"j_ude_a_{side}").Pos, body.Rest($"j_ude_a_{side}").Pos, 0f);
            t.NearV($"hold, {name}: the collar bone stays", body.Now($"j_sako_{side}").Pos, body.Rest($"j_sako_{side}").Pos, 0f);
            t.Check($"hold, {name}: the arm really moved", Vector3.Distance(body.Now($"j_te_{side}").Pos, body.Rest($"j_te_{side}").Pos) > 0.03f);

            // everything hanging on the arm follows as rigid pieces
            t.Near($"hold, {name}: shoulder twist bone follows the upper arm", NowDistance($"n_hkata_{side}", $"j_ude_a_{side}"), RestDistance($"n_hkata_{side}", $"j_ude_a_{side}"), 1e-5f);
            t.Near($"hold, {name}: wrist twist bone follows the forearm", NowDistance($"n_hte_{side}", $"j_ude_b_{side}"), RestDistance($"n_hte_{side}", $"j_ude_b_{side}"), 1e-5f);
            t.Near($"hold, {name}: finger follows the hand", NowDistance($"j_naka_a_{side}", $"j_te_{side}"), RestDistance($"j_naka_a_{side}", $"j_te_{side}"), 1e-5f);
            t.Near($"hold, {name}: finger tip follows too", NowDistance($"j_naka_b_{side}", $"j_te_{side}"), RestDistance($"j_naka_b_{side}", $"j_te_{side}"), 1e-5f);
            t.Near($"hold, {name}: thumb follows", NowDistance($"j_oya_a_{side}", $"j_naka_a_{side}"), RestDistance($"j_oya_a_{side}", $"j_naka_a_{side}"), 1e-5f);

            // the wrist keeps the angle it had: hand and forearm turn together
            var forearm = body.Now($"j_ude_b_{side}").Rot;
            var hand = body.Now($"j_te_{side}").Rot;
            var relative = Quaternion.Conjugate(forearm) * hand;
            var restRelative = Quaternion.Conjugate(body.Rest($"j_ude_b_{side}").Rot) * body.Rest($"j_te_{side}").Rot;
            t.Check($"hold, {name}: the wrist keeps its angle", MathF.Abs(Quaternion.Dot(relative, restRelative)) > 0.999999f);

            // the elbow stays on its side of the arm
            var line = Vector3.Normalize(body.Now($"j_te_{side}").Pos - body.Now($"j_ude_a_{side}").Pos);
            var before = body.Rest($"j_ude_b_{side}").Pos - body.Rest($"j_ude_a_{side}").Pos; before -= line * Vector3.Dot(before, line);
            var after = body.Now($"j_ude_b_{side}").Pos - body.Now($"j_ude_a_{side}").Pos; after -= line * Vector3.Dot(after, line);
            t.Check($"hold, {name}: the elbow stays on its side", Vector3.Dot(Vector3.Normalize(before), Vector3.Normalize(after)) > 0.99f);
        }

        t.NearV("hold: the first body's other arm is untouched", one.Now("j_te_l").Pos, one.Rest("j_te_l").Pos, 0f);
        t.NearV("hold: heads are untouched", one.Now("j_kao").Pos, one.Rest("j_kao").Pos, 0f);
        t.Check("hold: noted once per hand", world.Notes.Count(n => n.Contains(" takes ")) == 2);

        // Off: lets go smoothly and leaves nothing behind.
        world.Enabled = false;
        var steps = 0;
        while (world.Engine.HasWeight && steps++ < 600)
            world.Frame();
        world.Frame();
        t.Check($"hold: off lets go in {steps} frames", steps > 5 && steps < 60);
        t.Check("hold: off leaves the first body untouched", one.PoseIsUntouched(out var d1));
        t.Check("hold: off leaves the second body untouched", two.PoseIsUntouched(out var d2));
        if (d1.Length + d2.Length > 0) Console.WriteLine($"      {d1} {d2}");
    }

    private static void NoFlutterAtTheEdge(T t)
    {
        // Seen in the game: two characters whose hands hover right at the grab distance, moving a little with
        // their idle animation. The hands must not take hold and let go over and over.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.685f, 0, 0), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        world.Add(two, "Two");
        t.Near("flutter: the hands start right at the 20 cm grab distance", Vector3.Distance(RestGrip(one, "r"), RestGrip(two, "l")), 0.20f, 1e-4f);

        float worstStep = 0f;
        var last = one.Now("j_te_r").Pos;
        for (var k = 0; k < 600; k++)
        {
            // sways 1.5 cm either side of the edge, a little faster than once a second
            two.Place(new Vector3(-0.685f + 0.015f * MathF.Sin(k * 0.13f), 0, 0), 0f, 1f);
            world.Frame();
            var now = one.Now("j_te_r").Pos;
            worstStep = MathF.Max(worstStep, Vector3.Distance(now, last));
            last = now;
        }

        var takes = world.Notes.Count(n => n.StartsWith("One \"Right hand\" takes"));
        var letsGo = world.Notes.Count(n => n.StartsWith("One \"Right hand\" lets go"));
        t.Check($"flutter: took hold once and kept the pair ({takes} takes, {letsGo} lets go in 10 seconds)", takes == 1 && letsGo == 0);
        t.Check($"flutter: the arm moves gently (fastest {worstStep * 1000f:F2} mm per frame)", worstStep < 0.004f);

        // Clearly apart: now it does let go.
        two.Place(new Vector3(-0.80f, 0, 0), 0f, 1f);
        world.Run(60);
        t.Check("flutter: well past the edge it lets go", a.Hands[Right].Partner == null && one.PoseIsUntouched(out _));
    }

    private static void TooFarApart(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-1.20f, 0, 0), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        world.Run(60);
        t.Check("far: nobody holds anybody", a.Hands.All(h => h.Partner == null && h.Weight == 0f) && b.Hands.All(h => h.Partner == null));
        t.Check("far: nothing written", one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));
    }

    private static void DriftingApartLetsGo(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        world.Add(two, "Two");
        world.Run(120);
        var hand = a.Hands[Right];
        t.Near("drift: holding", hand.Weight, 1f, 0f);

        // The second body walks away at 6 cm a second.
        float worstStep = 0f, worstKick = 0f, previousWeight = 1f;
        var monotone = true;
        var last = one.Now("j_te_r").Pos;
        var lastStep = Vector3.Zero;
        for (var k = 0; k < 240; k++)
        {
            two.Place(new Vector3(-0.60f - 0.001f * k, 0, 0), 0f, 1f);
            world.Frame();
            var now = one.Now("j_te_r").Pos;
            var step = now - last;
            worstStep = MathF.Max(worstStep, step.Length());
            worstKick = MathF.Max(worstKick, (step - lastStep).Length());
            last = now; lastStep = step;
            monotone &= hand.Weight <= previousWeight + 1e-6f;
            previousWeight = hand.Weight;
        }

        t.Check("drift: the hold only ever loosens", monotone);
        t.Check("drift: let go in the end", hand.Weight == 0f && hand.Partner == null);
        t.Check($"drift: without a jump (fastest {worstStep * 1000f:F2} mm per frame, largest change of pace {worstKick * 1000f:F2})", worstStep < 0.008f && worstKick < 0.003f);
        world.Frame();
        t.Check("drift: arm back where the animation has it", one.PoseIsUntouched(out _));
    }

    private static void KeptPose(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { Regenerate = false, HandsEnabled = true, PlainHands = true };
        world.Add(one, "One");
        world.Add(two, "Two");
        world.Run(150);
        var early = one.Now("j_te_r");
        var earlyElbow = one.Now("j_ude_b_r");
        world.Run(600);
        t.NearV("kept pose: 600 more frames do not move the wrist", one.Now("j_te_r").Pos, early.Pos, 1e-6f);
        t.NearV("kept pose: nor the elbow", one.Now("j_ude_b_r").Pos, earlyElbow.Pos, 1e-6f);
        t.Check("kept pose: nor turn the hand", MathF.Abs(Quaternion.Dot(one.Now("j_te_r").Rot, early.Rot)) > 0.9999999f);
        t.Near("kept pose: the palms still meet", Vector3.Distance(Grip(one, "r"), Grip(two, "l")), 0f, 0.001f);

        world.Enabled = false;
        var steps = 0;
        while (world.Engine.HasWeight && steps++ < 600)
            world.Frame();
        world.Frame();
        t.Check("kept pose: off puts both bodies back exactly", one.PoseIsUntouched(out var d1) && two.PoseIsUntouched(out var d2));
        if (d1.Length > 0) Console.WriteLine($"      {d1}");
    }

    private static void ThreeInARow(T t)
    {
        using var middle = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var onRight = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        using var onLeft = FakeCharacter.WithSockets(new Vector3(0.60f, 0, 0), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var m = world.Add(middle, "Middle");
        var r = world.Add(onRight, "OnRight");
        var l = world.Add(onLeft, "OnLeft");
        world.Run(120);

        t.Check("three: middle's right hand holds the one on its right", ReferenceEquals(m.Hands[Right].Partner, r.Hands[Left]));
        t.Check("three: middle's left hand holds the one on its left", ReferenceEquals(m.Hands[Left].Partner, l.Hands[Right]));
        t.Near("three: right pair meets", Vector3.Distance(Grip(middle, "r"), Grip(onRight, "l")), 0f, 0.001f);
        t.Near("three: left pair meets", Vector3.Distance(Grip(middle, "l"), Grip(onLeft, "r")), 0f, 0.001f);
        t.Check("three: the outer hands stay free", r.Hands[Right].Partner == null && l.Hands[Left].Partner == null);
    }

    private static void OneHandOnePartner(T t)
    {
        // Two hands both within reach of the first body's right hand, but not of each other: one 8 cm to its
        // side, one 13 cm away in front. The nearer one gets it.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var near = FakeCharacter.WithSockets(new Vector3(-0.565f, 0, 0), 0f);
        using var further = FakeCharacter.WithSockets(new Vector3(-0.375f, 0, 0.14f), 180f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var n = world.Add(near, "Near");
        var f = world.Add(further, "Further");
        t.Near("contention: nearer hand 8 cm away", Vector3.Distance(RestGrip(one, "r"), RestGrip(near, "l")), 0.08f, 1e-4f);
        t.Near("contention: further hand 13 cm away", Vector3.Distance(RestGrip(one, "r"), RestGrip(further, "r")), 0.1304f, 1e-3f);
        t.Check("contention: the two contenders are out of each other's reach", Vector3.Distance(RestGrip(near, "l"), RestGrip(further, "r")) > 0.20f);
        world.Run(120);

        t.Check("contention: the nearer hand is held", ReferenceEquals(a.Hands[Right].Partner, n.Hands[Left]));
        t.Check("contention: a hand holds one hand only", f.Hands[Right].Partner == null && f.Hands[Right].Weight == 0f);
        var partners = new[] { a, n, f }.SelectMany(x => x.Hands).Where(h => h.Partner != null).ToArray();
        t.Check("contention: every hold is mutual", partners.All(h => ReferenceEquals(h.Partner!.Partner, h)));

        // The nearer one leaves: the hand lets go, then takes the other.
        world.Characters.RemoveAt(1);
        world.Members.RemoveAt(1);
        world.Editors.RemoveAt(1);
        world.Run(120);
        t.Check("contention: when the nearer one leaves, the hand takes the other", ReferenceEquals(a.Hands[Right].Partner, f.Hands[Right]) && a.Hands[Right].Weight == 1f);
    }

    private static void SwitchedOff(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.60f, 0, 0), 0f);
        var world = new World { PlainHands = true };
        var a = world.Add(one, "One");
        world.Add(two, "Two");
        world.Run(60);
        t.Check("hands off: nobody holds", a.Hands.All(h => h.Partner == null) && one.PoseIsUntouched(out _));

        world.HandsEnabled = true;
        world.Run(120);
        t.Near("hands off: on again, they hold", a.Hands[Right].Weight, 1f, 0f);

        // One hand switched off in its setup.
        a.Setup.Hands![Right].Enabled = false;
        world.Run(120);
        t.Check("hands off: a hand switched off in its setup lets go", a.Hands[Right].Partner == null && a.Hands[Right].Weight == 0f);
        world.Frame();
        t.Check("hands off: and its arm is back", one.PoseIsUntouched(out _));

        // Bones in the wrong order are refused with a reason.
        a.Setup.Hands[Right].Enabled = true;
        a.Setup.Hands[Right].Upper = "j_te_r";
        a.Setup.Hands[Right].End = "j_ude_a_r";
        world.Run(10);
        t.Check("hands off: arm bones in the wrong order are refused", !a.Hands[Right].Found && a.Hands[Right].Problem.Contains("below one another"));
    }

    private static void OutOfArmsReach(T t)
    {
        // Willing to grab from half a metre: the arms come up and stretch toward each other until the hands meet.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-1.00f, 0, 0), 0f);
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        a.Setup.Hands![Right].GrabDistance = 0.6f;
        b.Setup.Hands![Left].GrabDistance = 0.6f;
        world.Run(120);

        var hand = a.Hands[Right];
        t.Check("far reach: they hold", ReferenceEquals(hand.Partner, b.Hands[Left]) && hand.Weight > 0.9f);
        // At 51.5 cm they are just inside the edge of a 60 cm grab distance, where the hold is still tightening:
        // the hands have closed all but that last share of the gap.
        var restGap = Vector3.Distance(RestGrip(one, "r"), RestGrip(two, "l"));
        t.Near("far reach: the gap is closed as far as the hold is tight", Vector3.Distance(Grip(one, "r"), Grip(two, "l")), (1f - hand.Weight) * restGap, 0.001f);
        t.Check($"far reach: which is nearly all the way ({hand.Weight:F3})", hand.Weight > 0.98f && hand.Shortfall < 0.0005f);
        t.Check($"far reach: the hands came up to meet ({(Grip(one, "r").Y - RestGrip(one, "r").Y) * 100f:F0} cm higher)", Grip(one, "r").Y > RestGrip(one, "r").Y + 0.10f);
        var upper = Vector3.Distance(one.Now("j_ude_a_r").Pos, one.Now("j_ude_b_r").Pos);
        var lower = Vector3.Distance(one.Now("j_ude_b_r").Pos, one.Now("j_te_r").Pos);
        t.Near("far reach: upper arm keeps its length", upper, Vector3.Distance(one.Rest("j_ude_a_r").Pos, one.Rest("j_ude_b_r").Pos), 1e-5f);
        t.Near("far reach: forearm keeps its length", lower, Vector3.Distance(one.Rest("j_ude_b_r").Pos, one.Rest("j_te_r").Pos), 1e-5f);
        t.Check("far reach: the hand went toward the other one", one.WorldNow("j_te_r").X < one.World(one.Rest("j_te_r").Pos).X - 0.05f);
        t.Check("far reach: every bone is a valid number", one.Now("j_te_r").IsFinite && one.Now("j_naka_b_r").IsFinite && two.Now("j_te_l").IsFinite);

        // Shoulders too far apart for the hands ever to meet: they do not strain toward each other.
        HandState Arm(Vector3 shoulder, Vector3 grip, float reach) => new(a, a.Setup.Hands![Right]) { ShoulderWorld = shoulder, GripWorld = grip, ReachWorld = reach };
        var left = Arm(new Vector3(0, 1.3f, 0), new Vector3(0.45f, 1.0f, 0), 0.5f);
        var right = Arm(new Vector3(1.3f, 1.3f, 0), new Vector3(0.85f, 1.0f, 0), 0.5f);
        var point = LinkEngine.MeetingPoint(left, right, out var beyond);
        t.Check($"far reach: a meeting point nobody can get to is reported ({beyond * 100f:F1} cm out of reach)", beyond > 0.10f);
        t.NearV("far reach: the answer does not depend on who asks", LinkEngine.MeetingPoint(right, left, out _), point, 0f);

        var close = Arm(new Vector3(0.8f, 1.3f, 0), new Vector3(0.55f, 0.9f, 0), 0.5f);
        var both = LinkEngine.MeetingPoint(left, close, out var none);
        t.Check("far reach: where the arms overlap the point is in reach of both", none < 0.0005f
            && Vector3.Distance(both, left.ShoulderWorld) <= 0.5f + 1e-4f && Vector3.Distance(both, close.ShoulderWorld) <= 0.5f + 1e-4f);
    }

    private static void ScaledBodies(T t)
    {
        using var tall = FakeCharacter.WithPlug(Vector3.Zero, 0f, 1.28f);
        using var small = FakeCharacter.WithSockets(Vector3.Zero, 0f, 0.96f);
        // put the small one's left palm 10 cm from the tall one's right palm, a little lower as it would be
        small.Place(RestGrip(tall, "r") + new Vector3(-0.10f, -0.03f, 0.01f) - RestGrip(small, "l"), 0f, 0.96f);

        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(tall, "Tall");
        var b = world.Add(small, "Small");
        world.Run(120);
        t.Check("scaled: they hold", ReferenceEquals(a.Hands[Right].Partner, b.Hands[Left]) && a.Hands[Right].Weight == 1f);
        t.Near("scaled: the palms meet", Vector3.Distance(Grip(tall, "r"), Grip(small, "l")), 0f, 0.001f);
        t.Check("scaled: near halfway between where they were", Vector3.Distance(Grip(tall, "r"), (RestGrip(tall, "r") + RestGrip(small, "l")) * 0.5f) < 0.03f);
    }
}
