using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The face a character keeps on, how strong a face shows, and the faces there are. </summary>
internal static partial class EnteringTests
{
    public static void RunFaces(T t)
    {
        FaceKeptOn(t);
        FaceStrength(t);
        FacesWellMade(t);
        FaceTyped(t);
        FaceShared(t);
        CumEyeWithFace(t);
        GladWithIt(t);
    }

    /// <summary> Ears and a tail go by the same as the faces: glad with something in, still with "Reacts" off. </summary>
    private static void GladWithIt(T t)
    {
        var (world, b, body, plugBody) = Entered(s => s.Expression = "bliss");
        using var keepBody = body;
        using var keepPlug = plugBody;
        var glad = b.Glad;
        b.Setup.Reacts = false;
        world.Run(120);
        t.Check($"ears and tail: with something in they are glad ({glad:F2}), and not with \"Reacts\" off ({b.Glad:F2})", glad > 0.5f && b.Glad == 0f);
    }

    private static void CumEyeWithFace(T t)
    {
        // Cum on the left eye: alone it shuts the lid; with a face that already has the eyes nearly shut, the lid goes no further than shut.
        var lids = new float[2];
        var faces = new[] { string.Empty, "sleepy" };
        for (var k = 0; k < 2; k++)
        {
            var (world, b, body) = Alone(faces[k]);
            using var keep = body;
            world.Engine.AllowAdult = true;
            (b.CumEye[0], b.CumEyeFor[0]) = (1f, 30f);
            world.Run(120);
            lids[k] = -FaceMoved(body, "j_f_mabup_01_l").Y;
        }

        t.Check($"faces: cum on an eye shuts it ({lids[0] * 1000f:F1} mm), and with sleepy eyes on as well it goes no further than shut ({lids[1] * 1000f:F1} mm)",
            lids[0] > 0.0035f && lids[1] > 0.0035f && lids[1] < 0.0040f);
    }

    /// <summary> A body alone, with a face kept on. </summary>
    private static (World World, Member Body, FakeCharacter Fake) Alone(string face, float strength = 1f)
    {
        var body = RueBody(At(0.30f), 180f);
        var world = new World { Reactions = true };
        var b = world.Add(body, "Brio");
        (b.Setup.HeldFace, b.Setup.HeldFaceStrength) = (face, strength);
        world.Run(120);
        return (world, b, body);
    }

    private static void FaceKeptOn(T t)
    {
        var (world, b, body) = Alone("smile");
        using var keep = body;
        var corner = FaceMoved(body, "j_f_uslip_l");
        t.Check($"faces: a face kept on shows with nobody near ({b.React.Held:F2}): the corner of the mouth {corner.Y * 1000f:F1} mm up, and the log says so",
            b.React.Held > 0.98f && corner.Y > 0.003f && world.Notes.Any(n => n.Contains("Brio keeps a face on: Smile at 100 %", StringComparison.Ordinal)));
        t.Check("faces: both sides alike, mirrored", MathF.Abs(FaceMoved(body, "j_f_uslip_l").X + FaceMoved(body, "j_f_uslip_r").X) < 1e-5f && MathF.Abs(corner.X) > 0.001f);

        b.Setup.HeldFace = "sad";
        var (worst, last, low) = (0f, FaceMoved(body, "j_f_uslip_l").Y, float.MaxValue);
        for (var i = 0; i < 150; i++)
        {
            world.Frame(1f / 60f);
            var y = FaceMoved(body, "j_f_uslip_l").Y;
            (worst, last, low) = (MathF.Max(worst, MathF.Abs(y - last)), y, MathF.Min(low, FaceMost(body)));
        }

        t.Check($"faces: another face comes after the first is gone, with no jump (most in a frame {worst * 1000f:F2} mm, least on the way {low * 1000f:F2} mm, corner now {last * 1000f:F1} mm)",
            worst < 0.0006f && low < 0.0003f && last < -0.002f && b.React.HeldShown == "sad");

        b.Setup.HeldFace = string.Empty;
        world.Run(120);
        t.Check($"faces: with none chosen the face is the game's own again ({FaceMost(body) * 1000f:F3} mm)", FaceMost(body) < 1e-5f && b.React.Held == 0f);

        b.Setup.HeldFace = "wink";
        world.Run(120);
        t.Check("faces: a wink shuts one eye only", -FaceMoved(body, "j_f_mabup_01_l").Y > 0.003f && FaceOff(body, "j_f_mabup_01_r") < 1e-5f);

        world.Enabled = false;
        world.Run(120);
        t.Check($"faces: switched off, the face goes ({FaceMost(body) * 1000f:F3} mm)", FaceMost(body) < 1e-5f);
        world.Enabled = true;

        b.Setup.HeldFace = "ahegao";
        world.Engine.AllowAdult = false;
        world.Run(120);
        var hidden = FaceMost(body);
        world.Engine.AllowAdult = true;
        world.Run(120);
        t.Check($"faces: a face for adults only shows with adult content on ({hidden * 1000f:F3} mm without, {FaceMost(body) * 1000f:F1} mm with)", hidden < 1e-5f && FaceMost(body) > 0.004f);

        b.NoAdult = true;
        b.Setup.HeldFace = "smile";
        world.Run(160);
        t.Check($"faces: a body that takes no part in anything for adults still smiles ({FaceMoved(body, "j_f_uslip_l").Y * 1000f:F1} mm)", FaceMoved(body, "j_f_uslip_l").Y > 0.003f);
    }

    private static void FaceStrength(T t)
    {
        float Corner(float strength)
        {
            var (_, _, body) = Alone("smile", strength);
            using var keep = body;
            return FaceMoved(body, "j_f_uslip_l").Y;
        }

        var (half, whole, more) = (Corner(0.5f), Corner(1f), Corner(1.5f));
        t.Check($"faces: the strength scales the kept face ({half * 1000f:F2}, {whole * 1000f:F2} and {more * 1000f:F2} mm at 50, 100 and 150 %)",
            MathF.Abs(half / whole - 0.5f) < 0.02f && MathF.Abs(more / whole - 1.5f) < 0.02f);

        float Lid(float strength)
        {
            var (_, _, body, plugBody) = Entered(s => (s.Expression, s.ExpressionStrength) = ("bliss", strength));
            using var keepBody = body;
            using var keepPlug = plugBody;
            return -FaceMoved(body, "j_f_mabup_01_l").Y;
        }

        var (soft, usual) = (Lid(0.5f), Lid(1f));
        t.Check($"faces: the strength scales the face of being entered too ({soft * 1000f:F2} and {usual * 1000f:F2} mm)", usual > 0.0012f && MathF.Abs(soft / usual - 0.5f) < 0.03f);

        var (world, b, fake, plug) = Entered(s => (s.Expression, s.HeldFace) = ("gasp", "smile"));
        using var keepFake = fake;
        using var keepOther = plug;
        var corner = FaceMoved(fake, "j_f_uslip_l").Y;
        t.Check($"faces: with something in, the kept face gives way to that face (entered {b.React.Face:F2}, corner {corner * 1000f:F2} mm of the smile's 4.2)",
            b.React.Face > 0.6f && corner < 0.0042f * (1f - b.React.Face) + 0.0003f);
    }

    private static void FacesWellMade(T t)
    {
        var ids = Expressions.All.Select(e => e.Id).ToArray();
        t.Check($"faces: {ids.Length} faces, each with its own id and name", ids.Length >= 15 && ids.Distinct().Count() == ids.Length && Expressions.All.Select(e => e.Label).Distinct().Count() == ids.Length);

        var known = GameFace.Select(g => g.Name).ToHashSet();
        var odd = Expressions.All.SelectMany(e => e.Moves.SelectMany(m => m.Bone.Contains("{s}", StringComparison.Ordinal)
            ? new[] { (e.Id, Bone: m.Bone.Replace("{s}", "l")), (e.Id, Bone: m.Bone.Replace("{s}", "r")) } : [(e.Id, m.Bone)])).Where(x => !known.Contains(x.Bone)).ToArray();
        t.Check($"faces: every face moves only bones the game's face has{(odd.Length > 0 ? $" (not: {string.Join(", ", odd.Select(o => $"{o.Id} {o.Bone}"))})" : string.Empty)}", odd.Length == 0);

        var far = Expressions.All.SelectMany(e => e.Moves.Select(m => (e.Id, m.Bone, Far: m.Move.Length(), m.Turn)))
            .Where(m => (m.Far > 0.007f && !m.Bone.Contains("bero", StringComparison.Ordinal)) || m.Far > 0.026f || MathF.Abs(m.Turn) > (m.Bone.Contains("bero", StringComparison.Ordinal) ? 25f : 22f)).ToArray();
        t.Check($"faces: no bone goes further than a face can (7 mm, the tongue 26 mm, 22 degrees, the tongue 25){(far.Length > 0 ? $" (not: {string.Join(", ", far.Select(o => $"{o.Id} {o.Bone}"))})" : string.Empty)}", far.Length == 0);

        var (early, late, whole) = (new FaceMove("j_f_bero_01", Vector3.UnitY, Part: FacePart.Early), new FaceMove("j_f_bero_03", Vector3.Zero, 10f, Part: FacePart.Late), new FaceMove("j_f_ago", Vector3.Zero, 10f));
        var steady = true;
        for (var level = 0f; level < 1.5f; level += 0.01f)
        {
            foreach (var move in new[] { early, late, whole })
                steady &= move.At(level + 0.01f) >= move.At(level) - 1e-5f && move.At(level + 0.01f) - move.At(level) < 0.03f;
        }

        t.Check($"faces: a tongue is up before it is out and hangs only once it is out (at 40 %: up {early.At(0.4f) * 100f:F0} %, hanging {late.At(0.4f) * 100f:F0} %; at 100 % both whole; at 150 % both 150 %), with no jump on the way",
            steady && MathF.Abs(early.At(0.4f) - 1f) < 1e-4f && late.At(0.4f) == 0f && late.At(0.6f) == 0f && MathF.Abs(early.At(1f) - 1f) < 1e-4f && MathF.Abs(late.At(1f) - 1f) < 1e-4f
            && MathF.Abs(early.At(1.5f) - 1.5f) < 1e-4f && MathF.Abs(late.At(1.5f) - 1.5f) < 1e-4f && whole.At(0.4f) == 0.4f && early.At(0f) == 0f);

        var through = Expressions.All.Where(e => e.Moves.Where(m => m.Bone == "j_f_bero_01").Sum(m => m.Move.Z) > 0.012f
            && !(e.Moves.Any(m => m.Bone == "j_f_bero_01" && m.Part == FacePart.Early && m.Move.Y >= 0.004f) && e.Moves.Where(m => m.Bone is "j_f_bero_02" or "j_f_bero_03").All(m => m.Part == FacePart.Late))).Select(e => e.Id).ToArray();
        t.Check($"faces: a tongue that comes out past the lip comes up over it first, and curls down last{(through.Length > 0 ? $" (not: {string.Join(", ", through)})" : string.Empty)}", through.Length == 0);
        t.Check("faces: the faces for adults only are marked so", Expressions.Find("ahegao") is { Adult: true } && Expressions.Find("dazed") is { Adult: true } && Expressions.Find("smile") is { Adult: false });
    }

    private static void FaceTyped(T t)
    {
        bool Reads(string typed, bool adult, string? id, float? strength)
            => Expressions.Ask(typed, adult, out var gotId, out var gotStrength, out _) && gotId == id && (strength == null ? gotStrength == null : gotStrength is { } s && MathF.Abs(s - strength.Value) < 1e-4f);

        t.Check("faces, typed: a name, a name with how strong, and a name of two words",
            Reads("smile", false, "smile", null) && Reads("Smile 80", false, "smile", 0.8f) && Reads("tongue out 120%", false, "tongue", 1.2f) && Reads("biting lip", false, "bite", null));
        t.Check("faces, typed: the start of a name is enough, and off drops the face", Reads("sle", false, "sleepy", null) && Reads("off", false, string.Empty, null) && Reads("none", true, string.Empty, null));
        t.Check("faces, typed: only a number keeps the face and changes how strong, inside what is allowed", Reads("50", false, null, 0.5f) && Reads("900", false, null, 1.5f) && Reads("1", false, null, 0.1f));
        var adultOnly = !Expressions.Ask("ahegao", false, out _, out _, out var why) && Expressions.Ask("ahegao", true, out var withAdult, out _, out _) && withAdult == "ahegao";
        t.Check($"faces, typed: a face for adults needs adult content, and the answer names the others (\"{why}\")", adultOnly && why.Contains("smile") && !why.Contains("dazed") && !why[(why.IndexOf("There are", StringComparison.Ordinal))..].Contains("ahegao"));
        t.Check("faces, typed: nothing typed says how", !Expressions.Ask(" ", false, out _, out _, out var how) && how.Contains("/entwine face smile"));
    }

    private static void FaceShared(T t)
    {
        var mine = CharacterSetup.CreateDefault("Mine");
        (mine.HeldFace, mine.HeldFaceStrength, mine.Expression, mine.ExpressionStrength) = ("smile", 1.3f, "gasp", 0.6f);
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine, adult: true), out var sent, out _);
        t.Check("faces, pairs: the kept face and both strengths go to pairs",
            ok && sent!.HeldFace == "smile" && MathF.Abs(sent.HeldFaceStrength - 1.3f) < 1e-4f && MathF.Abs(sent.ExpressionStrength - 0.6f) < 1e-4f);

        ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine, adult: false), out var plain, out _);
        t.Check("faces, pairs: with adult content off a plain kept face still goes, the face of being entered does not", ok && plain!.HeldFace == "smile" && plain.Expression.Length == 0);

        mine.HeldFace = "ahegao";
        ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine, adult: false), out var hidden, out _);
        t.Check("faces, pairs: a kept face for adults does not go with adult content off", ok && hidden!.HeldFace.Length == 0);

        var odd = new CharacterSetup { HeldFace = "frown-of-the-future", HeldFaceStrength = 9f, ExpressionStrength = float.NaN };
        odd.Sanitize();
        t.Check("faces, pairs: a kept face not known here is none, and the strengths are kept in range",
            odd.HeldFace.Length == 0 && odd.HeldFaceStrength == CharacterSetup.MaxFaceStrength && odd.ExpressionStrength == 1f);
    }
}
