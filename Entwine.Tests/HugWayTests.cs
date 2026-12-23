using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The other ways of holding somebody: from behind, and side by side. One stands at the origin facing +Z; +X is its left. </summary>
internal static class HugWayTests
{
    public static void Run(T t)
    {
        OffUnlessAsked(t);
        FromBehind(t);
        SideBySide(t);
        TakesTwo(t);
        FaceToFaceFirst(t);
        HandsStillHold(t);
        SwitchedOff(t);
        HighAndLow(t);
        Heights(t);
        NoElbowPop(t);
        TheWayRound(t);
        BentOrTooFar(t);
        AtTheEdge(t);
        HeldHandsStay(t);
        ForPairs(t);
    }

    /// <summary> Two who stand at the very edge of a hold's reach, swaying over it and back: the hold lets go once and stays let go. It comes
    /// back when they stand close as two who begin one, not before. </summary>
    private static void AtTheEdge(T t)
    {
        foreach (var (name, yaw, behind) in new[] { ("from behind", 0f, true), ("face to face", 180f, false) })
        {
            // How the weight goes while the other sways 3 cm either way round a place, 1.5 times a second.
            (int Rises, float Rose, int LetGo, int Back, float Weight, bool Paired) Sway(World world, Member a, FakeCharacter two, float round, int frames, int from)
            {
                var (rises, rose, low, falling) = (0, 0f, a.HugWeight, false);
                for (var k = 0; k < frames; k++)
                {
                    two.Place(new Vector3(0f, 0f, round + 0.03f * MathF.Sin(k / 60f * 2f * MathF.PI * 1.5f)), yaw, 1f);
                    var was = a.HugWeight;
                    world.Frame();
                    if (a.HugWeight < was - 1e-4f)
                        (falling, low) = (true, a.HugWeight);
                    else if (falling && a.HugWeight > low + 0.02f)
                    {
                        rises++;
                        falling = false;
                    }

                    if (falling)
                        low = MathF.Min(low, a.HugWeight);
                    else
                        rose = MathF.Max(rose, a.HugWeight - low);
                }

                return (rises, rose, SceneKit.Count(world, "One lets go of the hug", from), SceneKit.Count(world, "One and Two hold on after all", from), a.HugWeight, a.HugPartner != null);
            }

            (World, Member, FakeCharacter, FakeCharacter, int) Held()
            {
                var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
                var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.35f), yaw);
                var (world, a, _) = Scene(one, two, behind: behind, hugs: !behind);
                world.Run(150);
                return (world, a, one, two, world.Notes.Count);
            }

            // Over the edge and back, again and again: let go once, never taken up again from out there.
            var edge = LinkEngine.HugDistance * 1.25f;
            var (world1, a1, one1, two1, from1) = Held();
            using (one1)
            using (two1)
            {
                var full = a1.HugWeight;
                var far = Sway(world1, a1, two1, edge, 300, from1);
                t.Check($"at the edge, {name}: swaying over the edge of a hold's reach and back, it lets go once and stays let go "
                        + $"(held at {full:F2}; then the weight came back up {far.Rises} times, {far.LetGo} let go, {far.Back} taken up again, {far.Weight:F2} at the end)",
                    full > 0.95f && far.Rises == 0 && far.LetGo == 1 && far.Back == 0 && !far.Paired);
            }

            // Let go of out there, then close again before it is gone: it holds on after all, and says so.
            var (world2, a2, one2, two2, from2) = Held();
            using (one2)
            using (two2)
            {
                two2.Place(new Vector3(0f, 0f, edge + 0.05f), yaw, 1f);
                world2.Run(12);
                var going = a2.HugWeight;
                var back = Sway(world2, a2, two2, 0.35f, 120, from2);
                t.Check($"at the edge, {name}: close again before it is gone, the two hold on after all (the weight was down to {going:F2}, then back at {back.Weight:F2}; {back.LetGo} let go, {back.Back} taken up again)",
                    going < 0.95f && going > 0.05f && back.Weight > 0.95f && back.LetGo == 0 && back.Back == 1 && back.Paired);
            }

            // Let go of out there, then back only to just inside the edge: that keeps a hold, it does not bring one back.
            var (world3, a3, one3, two3, from3) = Held();
            using (one3)
            using (two3)
            {
                two3.Place(new Vector3(0f, 0f, edge + 0.05f), yaw, 1f);
                world3.Run(12);
                var inside = Sway(world3, a3, two3, edge - 0.06f, 180, from3);
                t.Check($"at the edge, {name}: back to just inside the edge does not bring it back ({inside.Rises} rises, {inside.LetGo} let go, {inside.Back} taken up again, {inside.Weight:F2} at the end)",
                    inside.Rises == 0 && inside.LetGo == 1 && inside.Back == 0 && !inside.Paired);
            }
        }
    }

    /// <summary> Who is held from behind does not reach back for the one who holds: its hands stay as the animation has them. </summary>
    private static void HeldHandsStay(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.30f), 0f);
        var (world, a, b) = Scene(one, two, behind: true, hugs: false);

        // The one behind may be touched on the belly, the hips and the waist, and the one in front has hands that touch by themselves.
        foreach (var place in new[] { PartTemplates.Waist, PartTemplates.Belly, PartTemplates.Hips })
            PartTemplates.Set(a.Setup, place, true);
        foreach (var hand in b.Setup.Hands!)
            (hand.Enabled, hand.Touch, hand.TouchDistance) = (true, true, 0.4f);
        world.Run(240);
        var touched = b.Hands.Count(h => h.Spot != null || h.WantedSpot != null);
        t.Check($"held from behind: its hands do not reach back for the one who holds it ({touched} touching, {SceneKit.Count(world, "Two \"")} notes of its hands; held at {b.HugWeight:F2})",
            ReferenceEquals(b.HugPartner, a) && b.HugWay == HugWay.Held && b.HugWeight > 0.95f && touched == 0 && SceneKit.Count(world, "Two \"") == 0);

        // The hold off, the same two as they stand: now those hands may, where they reach.
        (a.Setup.HugBehind, b.Setup.HugBehind) = (false, false);
        world.Run(240);
        var free = b.Hands.Count(h => h.Spot != null);
        t.Check($"held from behind: with the hold off the same hands touch as they always did ({free} touching)", b.HugPartner == null && free > 0);
    }

    /// <summary> As a hold begins and as it ends, the elbows go where the hands and the body take them: none swings round by itself. </summary>
    private static void NoElbowPop(T t)
    {
        foreach (var (name, at, side, arms) in new[]
                 {
                     ("face to face", new Vector3(0f, 0f, 0.40f), false, HugArms.Automatic),
                     ("from behind, round the waist", new Vector3(0f, 0f, 0.30f), false, HugArms.Low), ("from behind, over the shoulders", new Vector3(0f, 0f, 0.30f), false, HugArms.High),
                     ("side by side, round the waist", new Vector3(-0.40f, 0f, 0f), true, HugArms.Low), ("side by side, round the shoulders", new Vector3(-0.40f, 0f, 0f), true, HugArms.High),
                 })
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            var facing = arms == HugArms.Automatic;
            using var two = FakeCharacter.WithSockets(at, facing ? 180f : 0f);
            var (world, a, b) = Scene(one, two, behind: !side, side: side);
            (a.Setup.HugArms, b.Setup.HugArms) = (arms, arms);
            var bones = new[] { "j_ude_b_r", "j_ude_b_l", "j_te_r", "j_te_l", "j_kubi" };
            var was = new[] { one, two }.Select(body => bones.Select(bone => body.Now(bone).Pos).ToArray()).ToArray();
            var (worst, fastest, when, fast) = (0f, 0f, string.Empty, string.Empty);
            var speed = new float[2, 2];
            void Frames(int count, string what, Vector3? to = null)
            {
                for (var k = 0; k < count; k++)
                {
                    // Walking off, not gone in one frame: nobody is.
                    if (to is { } there)
                        two.Place(Vector3.Lerp(at, there, DeformMath.SmoothStep(0f, 1f, (k + 1f) / count)), facing ? 180f : 0f, 1f);
                    world.Frame();
                    var body = 0;
                    foreach (var each in new[] { one, two })
                    {
                        var now = bones.Select(bone => each.Now(bone).Pos).ToArray();
                        var moved = now.Zip(was[body], Vector3.Distance).ToArray();
                        for (var e = 0; e < 2; e++)
                        {
                            // A swing by itself shows as a jolt: the elbow suddenly faster or slower than a frame before.
                            var jolt = MathF.Abs(moved[e] - speed[body, e]);
                            speed[body, e] = moved[e];
                            if (jolt > worst)
                                (worst, when) = (jolt, $"{(body == 0 ? "One" : "Two")}'s {(e == 0 ? "right" : "left")} elbow, {what}, frame {k}, weight {a.HugWeight:F2}");
                            if (moved[e] > fastest)
                                (fastest, fast) = (moved[e], $"{(body == 0 ? "One" : "Two")}'s {(e == 0 ? "right" : "left")} elbow, {what}, frame {k}, weight {a.HugWeight:F2}");
                        }

                        was[body++] = now;
                    }
                }
            }

            Frames(150, "coming");
            var held = a.HugWeight;
            Frames(60, "going", at * 3f);
            Frames(90, "gone");
            t.Check($"{name}: no elbow pops as the hold comes and goes (its speed changes by {worst * 1000f:F1} mm a frame at the most from one frame to the next{(worst > 0.012f ? ": " + when : string.Empty)}; "
                    + $"the fastest an elbow goes is {fastest * 100f:F1} cm a frame: {fast})", held > 0.95f && a.HugPartner == null && worst < 0.02f && fastest < 0.045f);
        }
    }

    private static (World World, Member A, Member B) Scene(FakeCharacter one, FakeCharacter two, bool behind = false, bool side = false, bool hugs = true)
    {
        var world = new World { HandsEnabled = true, PlainHands = true };
        var a = world.Add(one, "One");
        var b = world.Add(two, "Two");
        (a.Setup.Hugs, b.Setup.Hugs) = (hugs, hugs);
        (a.Setup.HugBehind, b.Setup.HugBehind) = (behind, behind);
        (a.Setup.HugSide, b.Setup.HugSide) = (side, side);

        // Nothing but the holds: no plug that reaches for the one in front, no hands that take hold.
        (a.Setup.Sockets, a.Setup.Plugs, b.Setup.Sockets, b.Setup.Plugs) = ([], [], [], []);
        (a.Setup.Holding, b.Setup.Holding) = (false, false);
        return (world, a, b);
    }

    private static void OffUnlessAsked(T t)
    {
        var fresh = CharacterSetup.CreateOpen("Someone");
        t.Check("holds: a new setup has neither From behind nor Side by side on", !fresh.HugBehind && !fresh.HugSide);

        using (var one = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        using (var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.30f), 0f))
        {
            var (world, a, _) = Scene(one, two);
            world.Run(150);
            t.Check("holds: with the tiles off, standing behind somebody does nothing", a.HugPartner == null && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));
        }

        using (var one = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        using (var two = FakeCharacter.WithSockets(new Vector3(-0.40f, 0f, 0f), 0f))
        {
            var (world, a, _) = Scene(one, two);
            world.Run(150);
            t.Check("holds: nor does standing beside somebody", a.HugPartner == null && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));
        }
    }

    private static void FromBehind(T t)
    {
        using var scene = RealSkinTests.Make(new Vector3(0f, 0f, 0.30f), 0f, 1f, skin: true, keep: true);
        var (world, a, b, one, two) = (scene.World, scene.A, scene.B, scene.One, scene.Two);
        (a.Setup.HugBehind, b.Setup.HugBehind) = (true, true);
        a.Setup.HugArms = HugArms.Low;
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = true;

        var (neckOne, neckTwo) = (one.WorldNow("j_kubi"), two.WorldNow("j_kubi"));
        var theirWrists = (two.WorldNow("j_te_r"), two.WorldNow("j_te_l"));
        var frames = 0;
        while (frames < 120 && a.HugPartner == null)
        {
            world.Frame();
            frames++;
        }

        t.Check($"from behind: the one behind takes the one in front in its arms after a moment ({frames / 60f:F2} s), and each knows which it is ({a.HugWay} and {b.HugWay})",
            ReferenceEquals(a.HugPartner, b) && ReferenceEquals(b.HugPartner, a) && a.HugWay == HugWay.Behind && b.HugWay == HugWay.Held && frames >= (int)(LinkEngine.TakeAfter * 60f));

        var (palm, arm, step, n) = (0f, float.NegativeInfinity, 0f, 0);
        var was = new Vector3[2];
        world.AfterStep = () =>
        {
            n++;
            if (n < 240 || scene.Skinned() is not { } skin)
                return;

            foreach (var hand in a.Hands.Where(h => h.Standard && h.Hugging))
            {
                var letter = hand.IsRight ? "r" : "l";
                var (shoulder, elbow, wrist) = (one.WorldNow($"j_ude_a_{letter}"), one.WorldNow($"j_ude_b_{letter}"), one.WorldNow($"j_te_{letter}"));
                palm = MathF.Max(palm, MathF.Abs(skin.Distance(hand.ShownGripWorld, out _, TouchSkin.SkipArms) - HandShape.HalfThickness * hand.PalmLength));
                for (var s = 0; s <= 6; s++)
                {
                    arm = MathF.Max(arm, 0.03f - skin.Distance(Vector3.Lerp(elbow, wrist, 0.8f * s / 6f), out _, TouchSkin.SkipArms));
                    arm = MathF.Max(arm, 0.035f - skin.Distance(Vector3.Lerp(shoulder, elbow, 0.3f + 0.7f * s / 6f), out _, TouchSkin.SkipArms));
                }

                var side = hand.IsRight ? 0 : 1;
                if (n > 240)
                    step = MathF.Max(step, Vector3.Distance(wrist, was[side]));
                was[side] = wrist;
            }
        };
        world.Run(300);
        world.AfterStep = null;

        var hugging = a.Hands.Where(h => h.Standard && h.Hugging && h.Weight > 0.95f).ToList();
        var spine = two.WorldNow("j_sebo_a");
        var before = hugging.Count == 2 ? hugging.Min(h => h.ShownGripWorld.Z - spine.Z) : 0f;
        t.Check($"from behind: both arms go round to the front ({hugging.Count} hands, {before * 100f:F1} cm before the spine at the least), each on its own side "
                + $"({string.Join(" and ", hugging.Select(h => $"{(h.IsRight ? "right" : "left")} {(h.ShownGripWorld.X - spine.X) * 100f:F1} cm"))})",
            hugging.Count == 2 && before > 0.05f && hugging.All(h => h.IsRight ? h.ShownGripWorld.X < spine.X + 0.02f : h.ShownGripWorld.X > spine.X - 0.02f));
        t.Check($"from behind: the palms lie on the skin ({palm * 1000f:F0} mm off it at the most), the arms stay out of the body ({arm * 1000f:F0} mm in at the most) and hold still ({step * 1000f:F2} mm a frame)",
            palm < 0.02f && arm < 0.015f && step < 0.002f);

        var (leanOne, leanTwo) = (one.WorldNow("j_kubi").Z - neckOne.Z, neckTwo.Z - two.WorldNow("j_kubi").Z);
        t.Check($"from behind: the one behind leans in ({leanOne * 100f:F1} cm at the neck) and the one held leans back into it, less ({leanTwo * 100f:F1} cm)",
            leanOne > 0.02f && leanTwo > 0.003f && leanTwo < leanOne);

        var heads = one.WorldNow("j_kao") - two.WorldNow("j_kao");
        t.Check($"from behind: the head of the one behind comes past the other's, to one side ({MathF.Abs(heads.X) * 100f:F1} cm aside, {new Vector2(heads.X, heads.Z).Length() * 100f:F1} cm apart)",
            MathF.Abs(heads.X) > 0.04f && new Vector3(heads.X, 0f, heads.Z).Length() > 0.11f);

        var moved = MathF.Max(Vector3.Distance(two.WorldNow("j_te_r"), theirWrists.Item1), Vector3.Distance(two.WorldNow("j_te_l"), theirWrists.Item2));
        t.Check($"from behind: the one held keeps its own arms (no hand of it goes round anybody; they hang a little aside, {moved * 100f:F1} cm)",
            b.Hands.All(h => !h.Hugging) && b.HugWeight > 0.95f && moved is > 0.05f and < 0.30f);

        // Two arms are eight or nine centimetres thick between them: the forearms that go round do not go through the arms that hang there.
        var between = float.MaxValue;
        foreach (var s in new[] { "r", "l" })
        {
            Vector3[] round = [one.WorldNow($"j_ude_b_{s}"), one.WorldNow($"j_te_{s}")], hangs = [two.WorldNow($"j_ude_a_{s}"), two.WorldNow($"j_ude_b_{s}"), two.WorldNow($"j_te_{s}")];
            for (var k = 0; k <= 20; k++)
            for (var m = 0; m <= 40; m++)
                between = MathF.Min(between, Vector3.Distance(Vector3.Lerp(round[0], round[1], k / 20f), m < 20 ? Vector3.Lerp(hangs[0], hangs[1], m / 20f) : Vector3.Lerp(hangs[1], hangs[2], (m - 20) / 20f)));
        }

        t.Check($"from behind: the arms that go round pass the ones that hang there ({between * 100f:F1} cm apart at the least, bone to bone)", between > 0.06f);
        t.Check("from behind: and it says so", world.Notes.Any(n2 => n2 == "One holds from behind: Two") && world.Notes.Any(n2 => n2 == "Two is held from behind by One"));

        // The one in front turns round: that is no longer from behind, and after it has let go the two hug face to face if they have that on.
        (a.Setup.Hugs, b.Setup.Hugs) = (true, true);
        two.Place(new Vector3(0f, 0f, 0.38f), 180f, 1f);
        world.Run(240);
        t.Check($"from behind: when the one in front turns round, the hold ends and the two hug face to face ({a.HugWay}, {a.HugWeight:F2})",
            ReferenceEquals(a.HugPartner, b) && a.HugWay == HugWay.Front && b.HugWay == HugWay.Front && a.HugWeight > 0.9f && b.Hands.Count(h => h.Hugging) == 2);
    }

    /// <summary> An arm goes round somebody as the hold comes and back round as it goes, not through their hips or their shoulder: how deep the palm and the wrist get on the way. </summary>
    private static void TheWayRound(T t)
    {
        foreach (var (name, at, side, arms, most) in new[]
                 {
                     ("from behind, round the waist", new Vector3(0f, 0f, 0.36f), false, HugArms.Low, 0.03f), ("from behind, over the shoulders", new Vector3(0f, 0f, 0.36f), false, HugArms.High, 0.05f),
                     ("side by side, round the waist", new Vector3(-0.40f, 0f, 0f), true, HugArms.Low, 0.03f), ("side by side, round the shoulders", new Vector3(-0.40f, 0f, 0f), true, HugArms.High, 0.04f),
                 })
        {
            using var scene = RealSkinTests.Make(at, 0f, 1f, skin: true, keep: true);
            var (world, a, b, one) = (scene.World, scene.A, scene.B, scene.One);
            (a.Setup.HugBehind, b.Setup.HugBehind, a.Setup.HugSide, b.Setup.HugSide, a.Setup.HugArms) = (!side, !side, side, side, arms);
            foreach (var hand in b.Setup.Hands!)
                hand.Enabled = true;

            var (deep, when) = (0f, string.Empty);
            world.AfterStep = () =>
            {
                if (a.HugPartner == null || a.HugWeight is < 0.03f or > 0.97f || scene.Skinned() is not { } skin)
                    return;

                foreach (var hand in a.Hands.Where(h => h.Standard && h.Hugging))
                {
                    var wrist = one.WorldNow(hand.IsRight ? "j_te_r" : "j_te_l");
                    var into = -MathF.Min(skin.Distance(hand.ShownGripWorld, out _, TouchSkin.SkipArms | TouchSkin.SkipHead), skin.Distance(wrist, out _, TouchSkin.SkipArms | TouchSkin.SkipHead));
                    if (into > deep)
                        (deep, when) = (into, $"{(hand.IsRight ? "right" : "left")}, weight {a.HugWeight:F2}, {(a.HugEnding > 0f ? "going" : "coming")}");
                }
            };
            world.Run(150);
            var held = a.HugWeight;
            (a.Setup.HugBehind, a.Setup.HugSide) = (false, false);
            world.Run(120);
            world.AfterStep = null;
            t.Check($"the way round, {name}: the hand goes round and back without going through the other ({deep * 1000f:F0} mm in at the most{(deep > 0.01f ? $": {when}" : string.Empty)})",
                held > 0.95f && a.HugPartner == null && deep < most);
        }
    }

    /// <summary> No hold from behind or beside begins round somebody bent over, nor where the arms are too short to get round; a pair's arms do not go through each other's. </summary>
    private static void BentOrTooFar(T t)
    {
        // Bent over from the hips by so much, as somebody at a table is in an emote.
        static void Bow(FakeCharacter body, float degrees)
            => EnteringTests.TurnBones(body, (_, bone) => !bone.Name.StartsWith("j_asi", StringComparison.Ordinal) && bone.Name is not ("n_root" or "n_hara" or "j_kosi"), body.Rest("n_hara").Pos,
                Quaternion.CreateFromAxisAngle(Vector3.UnitX, degrees * DeformMath.RadiansPerDegree));

        var said = new List<string>();
        var good = true;
        foreach (var (degrees, begins) in new[] { (0f, true), (15f, true), (50f, false) })
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.30f), 0f);
            Bow(two, degrees);
            var (world, a, _) = Scene(one, two, behind: true, hugs: false);
            world.Run(90);
            good &= a.HugPartner != null == begins;
            said.Add($"{degrees:F0} degrees: {(a.HugPartner != null ? "held" : "not held")}");
        }

        foreach (var (size, apart, begins) in new[] { (1f, 0.45f, true), (0.5f, 0.45f, false), (0.5f, 0.2f, true) })
        {
            using var one = FakeCharacter.Soft(Vector3.Zero, 0f, size);
            using var two = FakeCharacter.Soft(new Vector3(0f, 0f, apart), 0f, size);
            var (world, a, _) = Scene(one, two, behind: true, hugs: false);
            world.Run(90);
            good &= a.HugPartner != null == begins;
            said.Add($"size {size:F1} at {apart * 100f:F0} cm: {(a.HugPartner != null ? "held" : "not held")}");
        }

        t.Check($"from behind: only somebody who stands upright, and only where the arms get round ({string.Join("; ", said)})", good);
    }

    private static void SideBySide(T t)
    {
        using var scene = RealSkinTests.Make(new Vector3(-0.40f, 0f, 0f), 0f, 1f, skin: true, keep: true);
        var (world, a, b, one, two) = (scene.World, scene.A, scene.B, scene.One, scene.Two);
        (a.Setup.HugSide, b.Setup.HugSide) = (true, true);
        a.Setup.HugArms = HugArms.Low;
        foreach (var hand in b.Setup.Hands!)
            hand.Enabled = true;

        var farWrist = one.WorldNow("j_te_l");
        var (palm, arm, step, n) = (0f, float.NegativeInfinity, 0f, 0);
        var was = Vector3.Zero;
        world.AfterStep = () =>
        {
            n++;
            if (n < 300 || scene.Skinned() is not { } skin)
                return;

            foreach (var hand in a.Hands.Where(h => h.Standard && h.Hugging))
            {
                var letter = hand.IsRight ? "r" : "l";
                var (shoulder, elbow, wrist) = (one.WorldNow($"j_ude_a_{letter}"), one.WorldNow($"j_ude_b_{letter}"), one.WorldNow($"j_te_{letter}"));
                palm = MathF.Max(palm, MathF.Abs(skin.Distance(hand.ShownGripWorld, out _, TouchSkin.SkipArms) - HandShape.HalfThickness * hand.PalmLength));
                for (var s = 0; s <= 6; s++)
                    arm = MathF.Max(arm, 0.03f - skin.Distance(Vector3.Lerp(elbow, wrist, 0.8f * s / 6f), out _, TouchSkin.SkipArms));

                if (n > 300)
                    step = MathF.Max(step, Vector3.Distance(wrist, was));
                was = wrist;
            }
        };
        world.Run(360);
        world.AfterStep = null;

        t.Check($"side by side: two who stand close beside each other hold each other ({a.HugWay} and {b.HugWay}, {a.HugWeight:F2})",
            ReferenceEquals(a.HugPartner, b) && a.HugWay == HugWay.Side && b.HugWay == HugWay.Side && a.HugWeight > 0.95f && b.HugWeight > 0.95f);

        var (mine, theirs) = (a.Hands.Where(h => h.Standard && h.Hugging).ToList(), b.Hands.Where(h => h.Standard && h.Hugging).ToList());
        t.Check($"side by side: each puts the arm on the other's side round ({mine.Count} and {theirs.Count} hands: {(mine.Count == 1 ? mine[0].IsRight ? "right" : "left" : "?")} and {(theirs.Count == 1 ? theirs[0].IsRight ? "right" : "left" : "?")})",
            mine.Count == 1 && mine[0].IsRight && theirs.Count == 1 && !theirs[0].IsRight);

        var spine = two.WorldNow("j_sebo_a");
        var grip = mine.Count == 1 ? mine[0].ShownGripWorld : default;
        t.Check($"side by side: the hand lies on the other's far side, behind its back ({(spine.X - grip.X) * 100f:F1} cm past its middle, {(spine.Z - grip.Z) * 100f:F1} cm behind it), "
                + $"on the skin ({palm * 1000f:F0} mm off), the forearm out of the body ({arm * 1000f:F0} mm in at the most), holding still ({step * 1000f:F2} mm a frame)",
            spine.X - grip.X > 0.05f && spine.Z - grip.Z > 0.02f && palm < 0.02f && arm < 0.03f && step < 0.002f);

        var far = Vector3.Distance(one.WorldNow("j_te_l"), farWrist);
        t.Check($"side by side: the other arm stays free ({far * 100f:F1} cm from where the animation has it, with the body's lean)", a.Hands.Count(h => h.Standard && !h.Hugging && h.Weight == 0f) >= 1 && far < 0.05f);

        // +X is One's left, and Two stands at its right: One's head tilts to -X, Two's to +X.
        var (tiltOne, tiltTwo) = (-MathF.Asin(Vector3.Transform(Vector3.UnitY, one.Now("j_kao").Rot).X) * 57.29578f, MathF.Asin(Vector3.Transform(Vector3.UnitY, two.Now("j_kao").Rot).X) * 57.29578f);
        var apart = Vector3.Distance(one.WorldNow("j_kao"), two.WorldNow("j_kao"));
        t.Check($"side by side: the heads tilt toward each other ({tiltOne:F1} and {tiltTwo:F1} degrees) and keep apart ({apart * 100f:F1} cm)",
            tiltOne > 4f && tiltTwo > 4f && tiltOne < 15f && apart > 0.2f);
        t.Check("side by side: and it says so", world.Notes.Any(n2 => n2 == "One puts an arm round Two"));

        // The other walks through to the other side: the arms let go and the ones at the right sides go round.
        for (var k = 0; k <= 60; k++)
        {
            two.Place(new Vector3(-0.40f + 0.80f * k / 60f, 0f, 0f), 0f, 1f);
            world.Frame();
        }

        world.Run(300);
        var swapped = a.Hands.Where(h => h.Standard && h.Hugging).ToList();
        t.Check($"side by side: the other gone through to the other side, the arms at that side go round ({a.HugWay}, {a.HugWeight:F2}, {(swapped.Count == 1 ? swapped[0].IsRight ? "right" : "left" : $"{swapped.Count} hands")})",
            a.HugWeight > 0.95f && a.HugWay == HugWay.Side && swapped.Count == 1 && !swapped[0].IsRight);

        // Stepping apart to where hands hold: the arms let go.
        two.Place(new Vector3(0.65f, 0f, 0f), 0f, 1f);
        world.Run(120);
        t.Check($"side by side: stepping apart lets go ({a.HugWeight:F2})", a.HugPartner == null && a.Hands.All(h => !h.Hugging));
    }

    private static void TakesTwo(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.30f), 0f);
        var (world, a, b) = Scene(one, two, behind: true);
        b.Setup.HugBehind = false;
        world.Run(150);
        t.Check("holds: From behind takes two: with it off on one side, nobody is held", a.HugPartner == null && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));

        using var three = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var four = FakeCharacter.WithSockets(new Vector3(-0.40f, 0f, 0f), 0f);
        var (other, c, d) = Scene(three, four, side: true);
        c.Setup.HugSide = false;
        other.Run(150);
        t.Check("holds: so does Side by side", c.HugPartner == null && d.HugPartner == null && three.PoseIsUntouched(out _));

        using var five = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var six = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.30f), 0f);
        var (third, e, _) = Scene(five, six, behind: true, hugs: false);
        third.Run(150);
        t.Check($"holds: From behind works by itself, with the hug face to face off ({e.HugWay}, {e.HugWeight:F2})", e.HugPartner != null && e.HugWay == HugWay.Behind && e.HugWeight > 0.9f);
    }

    private static void FaceToFaceFirst(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.40f), 180f);
        var (world, a, b) = Scene(one, two, behind: true, side: true);
        world.Run(200);
        t.Check($"holds: with all three on, two face to face hug as ever ({a.HugWay}, {a.HugWeight:F2}, {a.Hands.Count(h => h.Hugging)} and {b.Hands.Count(h => h.Hugging)} hands)",
            a.HugWay == HugWay.Front && b.HugWay == HugWay.Front && a.HugWeight > 0.99f && a.Hands.Count(h => h.Hugging) == 2 && b.Hands.Count(h => h.Hugging) == 2);
    }

    private static void HandsStillHold(T t)
    {
        // At the distance hands hold at, beside each other: no arm goes round, and hands take hold as they always did.
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(-0.52f, 0f, 0f), 0f);
        var (world, a, b) = Scene(one, two, side: true);
        (a.Setup.Holding, b.Setup.Holding) = (true, true);
        world.Run(200);
        var held = a.Hands.Count(h => h.Partner != null);
        t.Check($"holds: half a metre apart beside each other no arm goes round ({(a.HugPartner == null ? "none" : a.HugWay.ToString())}), and hands that come close still take hold ({held})",
            a.HugPartner == null && a.Hands.All(h => !h.Hugging));

        // Nearer, the arm goes round instead: the hand that held lets go for it.
        two.Place(new Vector3(-0.40f, 0f, 0f), 0f, 1f);
        world.Run(240);
        t.Check($"holds: stepping in close, the arm goes round ({a.HugWay}, {a.HugWeight:F2}, {a.Hands.Count(h => h.Hugging)} hand)",
            a.HugPartner != null && a.HugWay == HugWay.Side && a.HugWeight > 0.9f && a.Hands.Count(h => h.Hugging) == 1);
    }

    private static void SwitchedOff(T t)
    {
        using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var two = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.30f), 0f);
        var (world, a, b) = Scene(one, two, behind: true);
        world.Run(200);
        var held = a.HugWeight;
        b.Setup.HugBehind = false;
        world.Run(200);
        t.Check($"holds: switching the tile off lets go ({held:F2} to {a.HugWeight:F2}) and leaves the bodies as the animation has them",
            held > 0.9f && a.HugPartner == null && a.HugWeight == 0f && one.PoseIsUntouched(out _) && two.PoseIsUntouched(out _));
        t.Check("holds: and the log says why", world.Notes.Any(n => n.Contains("from behind switched off for Two")));
    }

    private static void HighAndLow(T t)
    {
        float Height(HugArms arms, bool side)
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var two = FakeCharacter.WithSockets(side ? new Vector3(-0.40f, 0f, 0f) : new Vector3(0f, 0f, 0.30f), 0f);
            var (world, a, _) = Scene(one, two, behind: !side, side: side);
            a.Setup.HugArms = arms;
            world.Run(240);
            var hands = a.Hands.Where(h => h.Hugging).ToList();
            return hands.Count == 0 ? float.NaN : hands.Average(h => h.ShownGripWorld.Y);
        }

        var (behindHigh, behindLow) = (Height(HugArms.High, false), Height(HugArms.Low, false));
        var (sideHigh, sideLow) = (Height(HugArms.High, true), Height(HugArms.Low, true));
        t.Check($"holds: 'My arms go' counts for these too: from behind over the shoulders or round the waist ({behindHigh * 100f:F0} and {behindLow * 100f:F0} cm up), "
                + $"beside each other round the shoulders or the waist ({sideHigh * 100f:F0} and {sideLow * 100f:F0} cm up)",
            behindHigh - behindLow > 0.08f && sideHigh - sideLow > 0.12f);

        // Over the shoulders from behind: the elbows are up on the shoulders of the one in front, the hands before its chest; the arms go round nothing they are in.
        using (var scene = RealSkinTests.Make(new Vector3(0f, 0f, 0.30f), 0f, 1f, skin: true, keep: true))
        {
            var (world, a, b, one, two) = (scene.World, scene.A, scene.B, scene.One, scene.Two);
            (a.Setup.HugBehind, b.Setup.HugBehind, a.Setup.HugArms) = (true, true, HugArms.High);
            foreach (var hand in b.Setup.Hands!)
                hand.Enabled = true;

            var (arm, n) = (float.NegativeInfinity, 0);
            world.AfterStep = () =>
            {
                n++;
                if (n < 300 || scene.Skinned() is not { } skin)
                    return;

                foreach (var letter in new[] { "r", "l" })
                {
                    var (shoulder, elbow, wrist) = (one.WorldNow($"j_ude_a_{letter}"), one.WorldNow($"j_ude_b_{letter}"), one.WorldNow($"j_te_{letter}"));
                    for (var s = 0; s <= 8; s++)
                    {
                        arm = MathF.Max(arm, -skin.Distance(Vector3.Lerp(elbow, wrist, 0.8f * s / 8f), out _, TouchSkin.SkipArms));
                        arm = MathF.Max(arm, -skin.Distance(Vector3.Lerp(shoulder, elbow, 0.3f + 0.7f * s / 8f), out _, TouchSkin.SkipArms));
                    }
                }
            };
            world.Run(360);
            world.AfterStep = null;
            var theirs = two.WorldNow("j_ude_a_r").Y;
            var (elbowR, elbowL) = (one.WorldNow("j_ude_b_r"), one.WorldNow("j_ude_b_l"));
            var hands = a.Hands.Where(h => h.Hugging).ToList();
            var chest = two.WorldNow("j_sebo_c");
            t.Check($"from behind, over the shoulders: the elbows are up on the other's shoulders ({(elbowR.Y - theirs) * 100f:F0} and {(elbowL.Y - theirs) * 100f:F0} cm above them), the hands lie before its chest "
                    + $"({string.Join(" and ", hands.Select(h => $"{(h.ShownGripWorld.Z - chest.Z) * 100f:F0} cm before it, {(h.ShownGripWorld.X - chest.X) * 100f:F0} aside"))}) and the arms go through nothing ({arm * 1000f:F0} mm inside the skin at the most)",
                hands.Count == 2 && elbowR.Y > theirs + 0.03f && elbowL.Y > theirs + 0.03f && elbowR.Y < theirs + 0.2f && elbowL.Y < theirs + 0.2f
                && hands.All(h => h.ShownGripWorld.Z > chest.Z + 0.04f && MathF.Abs(h.ShownGripWorld.X - chest.X) < 0.12f) && arm < 0.005f);
        }
    }

    private static void Heights(T t)
    {
        foreach (var (big, little) in new[] { (1.08f, 0.92f), (0.92f, 1.08f) })
        foreach (var side in new[] { false, true })
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f, big);
            using var two = FakeCharacter.WithSockets(side ? new Vector3(-0.40f, 0f, 0f) : new Vector3(0f, 0f, 0.30f), 0f, little);
            var (world, a, b) = Scene(one, two, behind: !side, side: side);
            world.Run(240);
            var worst = 0f;
            var was = a.Hands.Select(h => h.ShownGripWorld).ToArray();
            for (var k = 0; k < 60; k++)
            {
                world.Frame();
                for (var h = 0; h < a.Hands.Count; h++)
                {
                    if (a.Hands[h].Hugging)
                        worst = MathF.Max(worst, Vector3.Distance(a.Hands[h].ShownGripWorld, was[h]));
                    was[h] = a.Hands[h].ShownGripWorld;
                }
            }

            var finite = a.Hands.Concat(b.Hands).All(h => float.IsFinite(h.ShownGripWorld.X + h.ShownGripWorld.Y + h.ShownGripWorld.Z));
            t.Check($"holds, heights {big:F2} and {little:F2}, {(side ? "side by side" : "from behind")}: they hold ({a.HugWeight:F2}), the taller one high ({(a.HugHigh ? "One" : side && b.HugHigh ? "Two" : "nobody")}), "
                    + $"steady ({worst * 1000f:F2} mm a frame)",
                a.HugWeight > 0.95f && finite && worst < 0.002f && a.HugHigh == big > little);
        }
    }

    private static void ForPairs(T t)
    {
        var setup = CharacterSetup.CreateOpen("Someone");
        var plain = ShareCode.EncodeForPairs(setup);
        (setup.HugBehind, setup.HugSide) = (true, true);
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out var sent, out _);
        t.Check("holds: the two switches go to pairs", ok && sent.HugBehind && sent.HugSide);
        (setup.HugBehind, setup.HugSide) = (false, false);
        t.Check("holds: and cost nothing in what goes to pairs while they are off", ShareCode.EncodeForPairs(setup) == plain && !plain.Contains("HugBehind", StringComparison.Ordinal));

        (setup.HugBehind, setup.HugSide) = (true, true);
        foreach (var hand in setup.Hands!)
            hand.Enabled = false;
        ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(setup), out sent, out _);
        t.Check("holds: with every hand switched off, touch is off and neither goes along", ok && !sent.HugBehind && !sent.HugSide);

        (setup.HugBehind, setup.HugSide) = (true, true);
        PartTemplates.Apply(setup, SetupPreset.Nothing);
        t.Check("holds: 'Nothing' switches them off too", !setup.HugBehind && !setup.HugSide);
    }
}
