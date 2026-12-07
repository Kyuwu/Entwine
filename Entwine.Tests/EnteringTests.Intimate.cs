using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// The face a body makes while something is in it, and the trembling of an excited one: each only as its setup says,
/// only with adult content on, gone during a one-off emote, never with a jolt, and the face as the game has it again
/// once it is over. And both travel to pairs, so older plugins skip them.
/// </summary>
internal static partial class EnteringTests
{
    private static void RunIntimate(T t)
    {
        FaceComesAndGoes(t);
        FaceForEachExpression(t);
        TrembleWithinLimits(t);
        TrembleWhenTouched(t);
        FaceAndTrembleStopForEmotes(t);
        IntimateSwitchesApart(t);
        IntimateNeedsAdult(t);
        IntimateTravels(t);
    }

    /// <summary> Where a face bone is against the face itself (j_f_face), beyond where the animation has it: what the expression did, whatever the head does. </summary>
    private static Vector3 FaceMoved(FakeCharacter body, string bone)
    {
        var bones = body.Partials[1].Bones;
        var face = body.Now("j_f_face", 1);
        var faceRest = bones[body.Partials[1].IndexOf("j_f_face")];
        var now = Vector3.Transform(body.Now(bone, 1).Pos - face.Pos, Quaternion.Conjugate(face.Rot));
        var rest = Vector3.Transform(bones[body.Partials[1].IndexOf(bone)].Pos - faceRest.Pos, Quaternion.Conjugate(faceRest.Rot));
        return now - rest;
    }

    /// <summary> How far a face bone moved against the face, in metres. </summary>
    private static float FaceOff(FakeCharacter body, string bone) => FaceMoved(body, bone).Length();

    /// <summary> How far any of the face's own bones moved against the face, in metres. </summary>
    private static float FaceMost(FakeCharacter body) => body.Partials[1].Bones.Where(b => b.Name.StartsWith("j_f_", StringComparison.Ordinal) && b.Name != "j_f_face").Max(b => FaceOff(body, b.Name));

    /// <summary> The user's body with a plug body before it, set up as asked, and the plug glided in to a depth. </summary>
    private static (World World, Member Body, FakeCharacter Fake, FakeCharacter Plug) Entered(Action<CharacterSetup> setUp, float depth = 0.04f)
    {
        var plugBody = PlugBody(Vector3.Zero, 0f);
        var body = RueBody(At(0.30f), 180f);
        var world = new World { Reactions = true };
        world.Add(plugBody, "Aria");
        var b = world.Add(body, "Brio");
        setUp(b.Setup);
        Glide(world, body, At, 0.30f, depth, 1.5f);
        world.Run(120);
        return (world, b, body, plugBody);
    }

    private static void FaceComesAndGoes(T t)
    {
        var (world, b, body, plugBody) = Entered(s => s.Expression = "bliss");
        using var keepBody = body;
        using var keepPlug = plugBody;
        var lid = FaceOff(body, "j_f_mabup_01_l");
        var lidDown = -FaceMoved(body, "j_f_mabup_01_l").Y;
        var brow = FaceMoved(body, "j_f_mmayu_r").Y;
        t.Check($"face: with something in, the face is blissful ({b.React.Face:F2}): lids {lidDown * 1000f:F1} mm down, inner brows {brow * 1000f:F1} mm up, the log says so",
            b.React.Face > 0.6f && lidDown > 0.0012f && brow > 0.0009f && world.Notes.Any(n => n.Contains("Brio makes a face: Blissful", StringComparison.Ordinal)));
        t.Check("face: both sides alike, mirrored", MathF.Abs(FaceOff(body, "j_f_mabup_01_l") - FaceOff(body, "j_f_mabup_01_r")) < 1e-5f && lid > 0f);

        // Out again: the face goes back to just as the game has it, smoothly.
        var worst = 0f;
        var last = FaceMoved(body, "j_f_mabup_01_l");
        Walk(world, body, At, 0.04f, 0.40f, 0.01f, () =>
        {
            var now = FaceMoved(body, "j_f_mabup_01_l");
            worst = MathF.Max(worst, Vector3.Distance(now, last));
            last = now;
        });

        var frames = 0;
        while (b.React.Face > 0f && frames++ < 300)
        {
            world.Frame();
            var now = FaceMoved(body, "j_f_mabup_01_l");
            worst = MathF.Max(worst, Vector3.Distance(now, last));
            last = now;
        }

        world.Run(200);
        t.Check($"face: out again, it hands the face back within {frames} frames, at most {worst * 1000f:F2} mm a frame, and leaves no trace",
            b.React.Face == 0f && frames < 200 && worst < 0.0005f && body.PoseIsUntouched(out _));

        // None chosen: the face is left alone.
        var (plainWorld, plainB, plain, plainPlug) = Entered(_ => { });
        using var ___ = plain;
        using var ____ = plainPlug;
        t.Check($"face: none chosen, the face stays as the game has it ({FaceMost(plain) * 1000f:F3} mm)", plainB.React.Face == 0f && FaceMost(plain) < 1e-5f);
    }

    private static void FaceForEachExpression(T t)
    {
        var moved = new System.Collections.Generic.List<string>();
        foreach (var expression in Expressions.All)
        {
            var (_, b, body, plugBody) = Entered(s => s.Expression = expression.Id);
            var most = FaceMost(body);
            moved.Add($"{expression.Label} {most * 1000f:F1} mm");
            t.Check($"face: {expression.Label} moves the face ({most * 1000f:F1} mm at the most) and nothing of it goes wild", b.React.Face > 0.6f && most > 0.0015f && most < 0.02f);
            body.Dispose();
            plugBody.Dispose();
        }

        t.Check("face: an expression not known here (a newer plugin's) is none", Expressions.Find("frown-of-the-future") == null && !Expressions.Known("frown-of-the-future") && Expressions.Known(string.Empty));
    }

    /// <summary> Watches the bones a tremble moves, frame by frame: the most in one frame and the most the pace changes, beyond the reaction's own moves. </summary>
    private static (float Most, float Kick, string Where, float Level, float Thigh) Trembling(float strength, int frames, bool thrust)
    {
        var (world, b, body, plugBody) = Entered(s =>
        {
            s.Excited = true;
            s.ExcitedStrength = strength;
        });
        using var keepBody = body;
        using var keepPlug = plugBody;
        var watch = new Steps(body, ("j_asi_b_l", 0), ("j_asi_b_r", 0), ("j_te_l", 0), ("j_te_r", 0), ("j_kao", 0), ("iv_omanko", 0));
        var level = 0f;
        var thigh = 0f;
        for (var k = 0; k < frames; k++)
        {
            if (thrust)
                body.Place(At(0.05f - 0.03f * MathF.Cos(2f * MathF.PI * k / 90f)), 180f, 1f);
            world.Frame();
            watch.Sample();
            level = MathF.Max(level, b.React.Excite);
            thigh = MathF.Max(thigh, MathF.Abs(SceneKit.Off(body, "j_asi_b_l").X));
        }

        return (watch.Most, watch.MostKick, watch.Where + " / " + watch.KickWhere, level, thigh);
    }

    private static void TrembleWithinLimits(T t)
    {
        var usual = Trembling(1f, 360, thrust: false);
        var most = Trembling(CharacterSetup.MaxExcitedStrength, 360, thrust: true);
        t.Check($"excited: it trembles while something is in ({usual.Level:F2}; the knee {usual.Thigh * 1000f:F1} mm at the most), as much again at twice the strength ({most.Level:F2})",
            usual.Level > 0.4f && usual.Thigh > 0.0005f && most.Level > usual.Level * 1.5f);
        t.Check($"excited: never a jolt, at the most strength and thrusting: at most {most.Most * 1000f:F2} mm a frame, the pace changing by {most.Kick * 1000f:F2} mm ({most.Where})",
            most.Most < 0.003f && most.Kick < 0.0015f);

        // Off: not a tremble.
        var (_, b, body, plugBody) = Entered(_ => { });
        using var ___ = body;
        using var ____ = plugBody;
        t.Check("excited: off to begin with, and off it does not tremble", !CharacterSetup.CreateDefault("x").Excited && b.React.Excite == 0f);
    }

    private static void TrembleWhenTouched(T t)
    {
        using var body = RueBody(Vector3.Zero, 0f);
        var world = new World { Reactions = true };
        var b = world.Add(body, "Brio");
        b.Setup.Excited = true;
        world.Run(30);
        var still = b.React.Excite;
        for (var k = 0; k < 90; k++)
        {
            b.Sensitive = 0.8f;
            world.Frame();
        }

        var touched = b.React.Excite;
        world.Run(360);
        t.Check($"excited: a hand at an intimate place makes it tremble with nothing in ({still:F2}, then {touched:F2}), and it settles after ({b.React.Excite:F2})",
            still == 0f && touched > 0.4f && b.React.Excite == 0f && body.PoseIsUntouched(out _));
    }

    private static void FaceAndTrembleStopForEmotes(T t)
    {
        var (world, b, body, plugBody) = Entered(s =>
        {
            s.Expression = "gasp";
            s.Excited = true;
        });
        using var keepBody = body;
        using var keepPlug = plugBody;
        var face = b.React.Face;
        var excite = b.React.Excite;
        var watch = new Steps(body, ("j_kao", 0), ("j_asi_b_l", 0), ("j_te_l", 0));
        var faceStep = 0f;
        var lastFace = FaceMoved(body, "j_f_mabup_01_l");
        void Sample()
        {
            watch.Sample();
            var now = FaceMoved(body, "j_f_mabup_01_l");
            faceStep = MathF.Max(faceStep, Vector3.Distance(now, lastFace));
            lastFace = now;
        }

        b.Emoting = true;
        var frames = 0;
        while (frames < 150 && (b.React.Face > 0f || b.React.Excite > 0f || b.React.Level > 0f))
        {
            world.Frame();
            Sample();
            frames++;
        }

        world.Run(30);
        var gone = FaceMost(body) < 1e-5f && Turned(body, "j_te_l") < 1e-3f && Turned(body, "j_asi_a_l") < 1e-3f && Turned(body, "j_kubi") < 1e-3f;
        b.Emoting = false;
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            Sample();
        }

        t.Check($"emote: the face ({face:F2}) and the trembling ({excite:F2}) go within {frames} frames while it plays, the face as the game has it, and come back after ({b.React.Face:F2}, {b.React.Excite:F2})",
            face > 0.5f && excite > 0.3f && frames < 60 && gone && b.React.Face > face * 0.8f && b.React.Excite > 0.2f);
        t.Check($"emote: never a jolt either way: at most {watch.Most * 1000f:F2} mm a frame, the pace changing by {watch.MostKick * 1000f:F2} mm ({watch.KickWhere}); the lids at most {faceStep * 1000f:F2} mm a frame",
            watch.Most < 0.005f && watch.MostKick < 0.0015f && faceStep < 0.0005f);
    }

    private static void IntimateSwitchesApart(T t)
    {
        // The face and the trembling go on with the reactions off, and the reactions without them.
        var (_, b, body, plugBody) = Entered(s =>
        {
            s.Reacts = false;
            s.Expression = "dazed";
            s.Excited = true;
        });
        using var _1 = body;
        using var _2 = plugBody;
        t.Check($"switches: reactions off, the face ({b.React.Face:F2}) and the trembling ({b.React.Excite:F2}) still show, the back does not arch",
            b.React.Level == 0f && b.React.Face > 0.6f && b.React.Excite > 0.3f && b.React.AskedBack == 0f);

        var (_, c, body2, plugBody2) = Entered(_ => { });
        using var _3 = body2;
        using var _4 = plugBody2;
        t.Check($"switches: with only the reactions on, there is no face and no trembling ({c.React.Level:F2})", c.React.Level > 0.3f && c.React.Face == 0f && c.React.Excite == 0f);

        // Spread, Bulge and Jiggle off on every socket at once: nothing opens or bulges.
        var (world3, d, body3, plugBody3) = Entered(s =>
        {
            foreach (var socket in s.Sockets!)
                (socket.AutoOpen, socket.Bulge, socket.Impacts) = (false, false, false);
        });
        using var _5 = body3;
        using var _6 = plugBody3;
        t.Check("switches: spread and bulge off on every socket, the sides stay and the belly stays flat",
            MathF.Abs(Spread(body3, "iv_inshin_l", "iv_inshin_r")) < 1e-5f && d.Sockets.All(s => s.Enter.Bulge == 0f) && world3.Engine.Impacts.Count == 0);
    }

    private static void IntimateNeedsAdult(T t)
    {
        foreach (var why in new[] { "adult content off", "a body that takes no part" })
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = RueBody(At(0.30f), 180f);
            var world = new World { Reactions = true };
            world.Add(plugBody, "Aria");
            var b = world.Add(body, "Brio");
            (b.Setup.Expression, b.Setup.Excited) = ("bite", true);
            world.Engine.AllowAdult = why != "adult content off";
            b.NoAdult = why == "a body that takes no part";
            var still = true;
            Glide(world, body, At, 0.30f, 0.03f, 1.5f, () => still &= body.PoseIsUntouched(out _));
            for (var k = 0; k < 60; k++)
            {
                b.Sensitive = 1f;
                world.Frame();
                still &= body.PoseIsUntouched(out _);
            }

            t.Check($"adult: with {why}, no face and no trembling", still && b.React.Face == 0f && b.React.Excite == 0f);
        }
    }

    private static void IntimateTravels(T t)
    {
        var mine = CharacterSetup.CreateDefault("Me");
        (mine.Expression, mine.Excited, mine.ExcitedStrength) = ("gasp", true, 1.6f);
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine), out var sent, out _);
        t.Check("pairs: the face and the trembling go to pairs", ok && sent.Expression == "gasp" && sent.Excited && MathF.Abs(sent.ExcitedStrength - 1.6f) < 1e-6f);

        ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine, adult: false), out var everyday, out _);
        t.Check("pairs: with adult content off, neither goes out", ok && everyday.Expression.Length == 0 && !everyday.Excited);

        var old = Strip(ShareCode.EncodeForPairs(CharacterSetup.CreateDefault("Old")), "Expression", "Excited", "ExcitedStrength");
        ok = ShareCode.TryDecode(old, out var before, out _);
        t.Check("pairs: a setup from before them has no face and no trembling", ok && !old.Contains("Excited") && before.Expression.Length == 0 && !before.Excited && before.ExcitedStrength == 1f);

        var odd = new CharacterSetup { Expression = "frown-of-the-future", ExcitedStrength = 9f };
        odd.Sanitize();
        t.Check("pairs: a face not known here is none, and the strength is kept in range", odd.Expression.Length == 0 && odd.ExcitedStrength == CharacterSetup.MaxExcitedStrength);

        // A pair's body with the setup it sent, on this screen: it makes its face and trembles.
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = RueBody(At(0.30f), 180f);
        var world = new World { Reactions = true };
        world.Add(plugBody, "Aria");
        var pair = world.Add(body, "Brio", sent);
        pair.Kin = Kin.Pair;
        Glide(world, body, At, 0.30f, 0.04f, 1.5f);
        world.Run(120);
        t.Check($"pairs: a pair's body makes the face it sent ({pair.React.Face:F2}) and trembles ({pair.React.Excite:F2}) on this screen", pair.React.Face > 0.6f && pair.React.Excite > 0.3f);
    }
}
