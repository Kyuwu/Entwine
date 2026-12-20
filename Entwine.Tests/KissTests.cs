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
        FaceEarsAndTail(t);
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

    private static float Heads(FakeCharacter one, FakeCharacter two) => Vector3.Distance(one.WorldNow("j_kao"), two.WorldNow("j_kao"));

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
        var (neckWas, neckMost) = (MathF.Max(Neck(one), Neck(two)), 0f);
        for (var frame = 0; frame < 240; frame++)
        {
            world.Frame();
            neckMost = MathF.Max(neckMost, MathF.Max(Neck(one), Neck(two)));
            var heads = Heads(one, two);
            step = MathF.Max(step, MathF.Abs(heads - headsWere));
            headsWere = heads;
            last = Gap(a, b);
            worst = MathF.Max(worst, MathF.Abs(a.KissWeight - b.KissWeight));
        }

        var label = $"kiss, {apart * 100f:F0} cm apart, heights {scaleA:F2} and {scaleB:F2}";
        t.Check($"{label}: the two kiss ({a.KissWeight:F2} and {b.KissWeight:F2}), the heads come from {before * 100f:F1} cm to {headsWere * 100f:F1} cm apart and the mouths to {last * 100f:F1} cm, {step * 1000f:F1} mm in a frame at the most",
            ReferenceEquals(a.KissPartner, b) && ReferenceEquals(b.KissPartner, a) && a.KissWeight > 0.97f && worst < 0.05f && last < 0.02f && headsWere < before - 0.08f && step < 0.012f);
        t.Check($"{label}: their eyes shut and lips go out ({a.KissFace:F2} and {b.KissFace:F2}), the bodies lean in ({a.Lean.Length() * 57.3f:F0} and {b.Lean.Length() * 57.3f:F0} degrees) with the necks bent {neckMost - neckWas:F0} degrees more at the most, and nobody hugs",
            neckMost - neckWas < 16f && a.KissFace > 0.9f && b.KissFace > 0.9f && a.Lean.Length() * 57.3f is > 2f and <= LinkEngine.KissLeanMost * 1.8f + 1f && a.HugPartner == null);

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
        var (lids, lips, ears) = (Between(one, "j_f_mabup_01_l", "j_f_mabdn_01_l"), Between(one, "j_f_uslip_l", "j_f_uslip_r"), Turned(one, "j_mimi_l", "j_f_face"));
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

        var (lidsNow, lipsNow) = (Between(one, "j_f_mabup_01_l", "j_f_mabdn_01_l"), Between(one, "j_f_uslip_l", "j_f_uslip_r"));
        t.Check($"kiss, whole faces: the two kiss (mouths {a.KissGap * 100f:F1} cm apart), the eyes shut (lids from {lids * 1000f:F1} to {lidsNow * 1000f:F1} mm apart) and the lips come together (corners from {lips * 1000f:F1} to {lipsNow * 1000f:F1} mm)",
            a.KissWeight > 0.97f && a.KissGap is >= 0f and < 0.02f && lidsNow < lids - 0.003f && lipsNow < lips - 0.004f);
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
