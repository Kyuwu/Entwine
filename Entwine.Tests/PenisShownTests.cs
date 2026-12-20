using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A penis plug takes part only while its body shows an erect penis. </summary>
internal static class PenisShownTests
{
    public static void Run(T t)
    {
        Measured(t);
        TheEnd(t);
        Soft(t);
        Missing(t);
        Names(t);
        Engine(t);
    }

    private static string N(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

    /// <summary> How far in front the made-up chain's bones lie: the first at the front of the waist, the last some 14 cm out. </summary>
    private static float ChainZ(int i) => 0.13f + 0.028f * i;

    /// <summary> A made-up skeleton: a waist and the penis chain in front of it. </summary>
    private static BindPose Bind()
    {
        var bind = new BindPose();
        bind.Add("n_root", -1, Vector3.Zero);
        bind.Add("j_kosi", 0, new Vector3(0f, 0.9f, 0f));
        for (var i = 0; i < 6; i++)
            bind.Add(SurfaceRules.ShaftChain[i], i == 0 ? 1 : i + 1, new Vector3(0f, 0.85f, ChainZ(i)));
        return bind;
    }

    /// <summary> The bones a soft penis hangs on in the usual mods: of its own, not the chain an erect one follows. </summary>
    private static readonly string[] SoftChain = ["iv_funyachin_phy_a", "iv_funyachin_phy_b", "iv_funyachin_phy_c", "iv_funyachin_phy_d", "iv_funyachin_phy_e", "iv_funyachin_phy_f"];

    /// <summary> A made-up body model: skin round the waist, and with <paramref name="penis"/> rings of skin round the chain too. </summary>
    private static MdlGeometry Model(bool penis, bool soft = false, bool rigid = false, bool hangs = false, bool head = false, float cloth = float.NaN, bool knot = false)
    {
        var maker = new ModelMaker();
        var chain = soft ? SoftChain : SurfaceRules.ShaftChain;
        maker.Bone("j_kosi");
        foreach (var bone in chain)
            maker.Bone(bone);
        for (var k = 0; k < 48; k++)
        {
            var angle = k * MathF.PI * 2f / 48f;
            maker.Add(new Vector3(MathF.Cos(angle) * 0.15f, 0.9f, MathF.Sin(angle) * 0.12f), ("j_kosi", 255));
        }

        for (var i = 0; penis && i < 6; i++)
        {
            for (var k = 0; k < 24; k++)
            {
                var angle = k * MathF.PI * 2f / 24f;
                maker.Add(hangs
                    ? new Vector3(MathF.Cos(angle) * 0.02f, 0.83f - 0.025f * i, ChainZ(0) + MathF.Sin(angle) * 0.02f)
                    : new Vector3(MathF.Cos(angle) * 0.02f, 0.85f + MathF.Sin(angle) * 0.02f, ChainZ(i)), (rigid ? "j_kosi" : chain[i], 255));
            }
        }

        // Clothes on the waist: a sheet across the line, this far in front of the chain's fourth bone (behind it, below zero).
        for (var row = 0; !float.IsNaN(cloth) && row <= 30; row++)
        {
            for (var column = 0; column <= 30; column++)
                maker.Add(new Vector3(-0.15f + 0.01f * column, 0.70f + 0.01f * row, ChainZ(3) + cloth), ("j_kosi", 255));
        }

        // A knot on the waist that hangs in front, past the fourth bone: small, and not on along the line.
        for (var k = 0; knot && k < 24; k++)
        {
            var angle = k * MathF.PI * 2f / 24f;
            maker.Add(new Vector3(MathF.Cos(angle) * 0.015f, 0.85f + MathF.Sin(angle) * 0.015f, ChainZ(3) + 0.004f + 0.002f * (k % 3)), ("j_kosi", 255));
        }

        for (var ring = 1; head && ring <= HeadRings.Length; ring++)
        {
            for (var k = 0; k < 24; k++)
            {
                var angle = k * MathF.PI * 2f / 24f;
                var round = HeadRings[ring - 1];
                maker.Add(new Vector3(MathF.Cos(angle) * round, 0.85f + MathF.Sin(angle) * round, ChainZ(5) + HeadStep * ring), (chain[5], 255));
            }
        }

        return maker.Make();
    }

    /// <summary> A made-up head past the last bone: rings of skin this far apart, as thick as the shaft at first and then narrowing to the end. </summary>
    private const float HeadStep = 0.01f;

    private static readonly float[] HeadRings = [0.02f, 0.02f, 0.02f, 0.017f, 0.012f, 0.004f];

    private static BodySurface? Measure(bool penis, bool unreadable, out List<string> said, bool soft = false, string why = "made up", bool rigid = false, bool hangs = false, bool head = false,
        float cloth = float.NaN, bool knot = false)
    {
        var job = new SurfaceJob { Kind = 101, Bind = Bind(), PenisPlug = true };
        job.Models.Add(new SurfaceJob.ModelSeen("body.mdl", string.Empty, uint.MaxValue));
        if (unreadable)
            job.Models.Add(new SurfaceJob.ModelSeen("other.mdl", string.Empty, uint.MaxValue));
        said = new List<string>();
        var model = Model(penis, soft, rigid, hangs, head, cloth, knot);
        return SurfaceWork.Run(job, path => path == "other.mdl" ? (null, why) : (model, string.Empty), null, said);
    }

    /// <summary> From the models: no penis on them is known as such; one shown, or a model that could not be read, is not. </summary>
    private static void Measured(T t)
    {
        var none = Measure(penis: false, unreadable: false, out var saidNone);
        t.Check(N($"penis shown: a body whose models show no penis is known to show none ({string.Join("; ", saidNone.Where(x => x.Contains("penis")))})"),
            none is { ShaftHidden: true, ShaftSkin: 0 } && saidNone.Any(x => x.Contains("no erect one is shown", StringComparison.Ordinal)));

        var shown = Measure(penis: true, unreadable: false, out _);
        t.Check(N($"penis shown: one with a penis on its model shows one ({shown?.ShaftSkin} vertices on the chain)"),
            shown is { ShaftHidden: false, ShaftSkin: > SurfaceMeasure.ShaftLeast } && shown.ShaftCount > 0);

        var unread = Measure(penis: false, unreadable: true, out _);
        t.Check("penis shown: where one of its models could not be read, it is not taken to show none", unread is { ShaftHidden: false });

        var job = new SurfaceJob { Kind = 101, Bind = Bind() };
        job.Models.Add(new SurfaceJob.ModelSeen("body.mdl", string.Empty, uint.MaxValue));
        var plain = SurfaceWork.Run(job, _ => (Model(false), string.Empty), null, new List<string>());
        t.Check("penis shown: a body with no penis plug or penis place is not measured for one", plain is not { ShaftHidden: true });
    }

    /// <summary> The skin past the last bone: how far it goes on is measured, and it does not count as thickness. </summary>
    private static void TheEnd(T t)
    {
        var bare = Measure(penis: true, unreadable: false, out _);
        t.Check(N($"penis shown: with no skin past the last bone, no end is measured ({bare?.ShaftTip * 100f:F1} cm)"), bare is { ShaftTip: 0f, ShaftTipRound: 0f });

        var whole = Measure(penis: true, unreadable: false, out var said, head: true);
        var length = HeadStep * HeadRings.Length;
        var last = 0f;
        var known = whole != null && whole.TryShaft(SurfaceRules.ShaftChain[5], out last);
        t.Check(N($"penis shown: skin that goes on {length * 100f:F1} cm past the last bone is measured as that ({whole?.ShaftTip * 100f:F1} cm), narrower at the end ({whole?.ShaftTipRound * 100f:F1} cm) than along it"),
            whole != null && MathF.Abs(whole.ShaftTip - length) < 0.006f && whole.ShaftTipRound is > 0.003f and < 0.019f
            && said.Any(x => x.Contains("past the last bone", StringComparison.Ordinal)));
        t.Check(N($"penis shown: round the last bone it is as thick as the skin is there ({last * 100f:F1} cm for 2.0), however far it goes on"), known && MathF.Abs(last - 0.02f) < 0.003f);
    }

    /// <summary> A soft penis hangs on bones of its own: shown, it is still no erect one, and the plug takes no part; nor when it hangs on the waist. </summary>
    private static void Soft(T t)
    {
        var soft = Measure(penis: true, unreadable: false, out var said, soft: true);
        t.Check(N($"penis shown: a soft penis on its own bones is no erect one ({soft?.ShaftSkin} vertices on the erect chain; {string.Join("; ", said.Where(x => x.Contains("penis")))})"),
            soft is { ShaftHidden: true, ShaftSkin: 0 } && said.Any(x => x.Contains("no erect one is shown", StringComparison.Ordinal)));

        var hanging = Measure(penis: true, unreadable: false, out _, rigid: true, hangs: true);
        var rigid = Measure(penis: true, unreadable: false, out var saidRigid, rigid: true);
        t.Check(N($"penis shown: one that hangs down on the waist is no erect one ({hanging?.ShaftHidden}); a rigid one on the waist that stands out takes part ({rigid?.ShaftHidden}: {string.Join("; ", saidRigid.Where(x => x.Contains("penis")))})"),
            hanging is { ShaftHidden: true } && rigid is { ShaftHidden: false, ShaftSkin: 0 } && saidRigid.Any(x => x.Contains("stand out where one is", StringComparison.Ordinal)));

        // Clothes are no penis: a top that stands off the belly near where one begins, a skirt that stands out across the line, a knot that hangs there.
        var worn = Measure(penis: false, unreadable: false, out var saidWorn, cloth: -0.03f);
        var skirt = Measure(penis: false, unreadable: false, out var saidSkirt, cloth: 0.03f);
        var knot = Measure(penis: false, unreadable: false, out _, knot: true);
        t.Check(N($"penis shown: clothes near where one would stand are no penis: a top that stands off the belly ({worn?.ShaftHidden}), a skirt across the line ({skirt?.ShaftHidden}: {string.Join("; ", saidSkirt.Where(x => x.Contains("penis")))}), a knot that hangs there ({knot?.ShaftHidden})"),
            worn is { ShaftHidden: true } && skirt is { ShaftHidden: true } && knot is { ShaftHidden: true }
            && saidWorn.Any(x => x.Contains("no erect one is shown", StringComparison.Ordinal)) && saidSkirt.Any(x => x.Contains("clothes or the body", StringComparison.Ordinal)));

        var under = Measure(penis: true, unreadable: false, out _, rigid: true, cloth: -0.03f);
        t.Check(N($"penis shown: a rigid one on the waist still takes part with a top worn behind it ({under?.ShaftHidden})"), under is { ShaftHidden: false });
    }

    /// <summary> A model the game has loaded but that cannot be read (its file gone from the disk since, or cut short) may show a penis: the plug takes part, and the log says why. </summary>
    private static void Missing(T t)
    {
        var missing = Measure(penis: false, unreadable: true, out var saidMissing, why: SurfaceWork.NotThere);
        var broken = Measure(penis: false, unreadable: true, out var saidBroken, why: "the file is cut short");
        var shown = Measure(penis: true, unreadable: true, out _, why: SurfaceWork.NotThere);
        t.Check(N($"penis shown: a model whose file is gone ({missing?.ShaftHidden}) or cut short ({broken?.ShaftHidden}) may show one, so the plug takes part ({string.Join("; ", saidBroken.Where(x => x.Contains("penis")))}); a penis shown beside it is shown ({shown?.ShaftHidden})"),
            missing is { ShaftHidden: false } && broken is { ShaftHidden: false } && saidBroken.Any(x => x.Contains("could not be read and may show one", StringComparison.Ordinal))
            && saidMissing.Any(x => x.Contains("could not be read and may show one", StringComparison.Ordinal)) && shown is { ShaftHidden: false });
    }

    /// <summary> The name of a file the game loaded: UTF-8, so a mod folder with a sign such as a note or a flower in its name is found. </summary>
    private static void Names(T t)
    {
        var note = "E:\\Mods\\\u266a belly piercing\\\u266a\\c0201a0042_ril.mdl";
        var flower = "E:\\Mods\\\u2740 floofers\\c0801t0008_til.mdl";
        var fromPenumbra = SurfaceWork.FilePath(System.Text.Encoding.UTF8.GetBytes("|0_1_2|" + note));
        var plain = SurfaceWork.FilePath(System.Text.Encoding.UTF8.GetBytes(flower));
        var game = SurfaceWork.FilePath("chara/equipment/e0000/model/c0201e0000_sho.mdl"u8);
        var odd = SurfaceWork.FilePath("|unclosed"u8);
        t.Check(N($"file names: a file's name is read as UTF-8 ({fromPenumbra == note}, {plain == flower}), without Penumbra's |collection| ({!fromPenumbra.Contains('|')}); a game path stays as it is ({game}); a lone | is no collection ({odd})"),
            fromPenumbra == note && plain == flower && game == "chara/equipment/e0000/model/c0201e0000_sho.mdl" && odd == "|unclosed");
    }

    /// <summary> In the engine: a penis plug on a body that shows no penis goes into no socket; once one is shown it does, as before. </summary>
    private static void Engine(T t)
    {
        using var plugBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        using var socketBody = FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.30f), 180f);
        var scene = new World();
        var p = scene.Add(plugBody, "Plug");
        scene.Add(socketBody, "Socket");
        p.Setup.Plugs![0].Template = PartTemplates.Plug;

        p.Surface = new BodySurface { ShaftHidden = true };
        scene.Run(90);
        var hidden = p.Plugs[0].Target == null && plugBody.PoseIsUntouched(out _) && socketBody.PoseIsUntouched(out _);

        p.Surface = new BodySurface();
        scene.Run(90);
        var shown = p.Plugs[0].Target != null;

        p.Surface = new BodySurface { ShaftHidden = true };
        scene.Run(60);
        var kept = p.Plugs[0].Target != null;
        scene.Run((int)(LinkEngine.HiddenGrace * 60f) + 60);
        var letGo = p.Plugs[0].Target == null;

        p.Surface = null;
        scene.Run(90);
        var unknown = p.Plugs[0].Target != null;

        t.Check(N($"penis shown: a penis plug on a body that shows no penis goes nowhere and moves nothing ({hidden}); shown, it goes in ({shown}); hidden again, it keeps its socket a moment ({kept}) and then lets go ({letGo}); not measured, it goes in as before ({unknown})"),
            hidden && shown && kept && letGo && unknown);
    }
}
