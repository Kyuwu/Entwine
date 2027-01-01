using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> A share of the bulge stays on the belly while an opening holds loads, with nothing in as well, and goes as that runs out. </summary>
    private static void BulgeStaysWhileFull(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.40f), 180f);
        var (world, _, b) = Scene(plugBody, body, setup => setup.Reacts = false);
        world.Run(60);
        var socket = b.Sockets[0];
        var e = socket.Enter;
        float Out(string bone) => -SceneKit.Off(body, bone).Z * LinkEngine.BellyCarry;
        float Belly() => Out("iv_fukubu_phys") + Out("ya_fukubu_phys");
        bool Flat() => SceneKit.Off(body, "iv_fukubu_phys").Length() == 0f && SceneKit.Off(body, "ya_fukubu_phys").Length() == 0f && body.Now("iv_fukubu_phys").Scale == Vector3.One;

        t.Check("stays: holding nothing, with nothing in, the belly is as the animation has it", Flat() && e.Stays == 0f);

        // Nothing is in: the plug's body stands 40 cm off.
        e.Holds = 2f;
        world.Run(150);
        var (lower, upper, held) = (Out("ya_fukubu_phys"), Out("iv_fukubu_phys"), Belly());
        var share = LinkEngine.StaysFor(socket.Setup, 2f);
        var most = LinkEngine.BellySkin * share * 1.01f;
        t.Check($"stays: holding 2 loads with nothing in, {share * 100f:F0} % of a bulge stays on the whole belly ({lower * 1000f:F1} mm low, {upper * 1000f:F1} mm high), and the plug's own bulge is none ({e.Bulge})",
            e.Bulge == 0f && MathF.Abs(e.Stays - share) < 1e-4f && share > 0.45f && share < 0.5f && lower > 0.004f && upper > 0.004f && lower < most && upper < most);
        var scale = body.Now("iv_fukubu_phys").Scale;
        t.Check($"stays: it swells across the body, not along it ({scale}), and the log says why", MathF.Abs(scale.Y - 1f) < 0.001f && scale.X > 1.01f && world.Notes.Any(n => n.Contains("% of a bulge stays on the belly")));

        socket.Setup.BulgeStays = 1f;
        world.Run(150);
        var all = Belly();
        socket.Setup.BulgeStays = 0f;
        world.Run(180);
        var none = Flat();
        socket.Setup.BulgeStays = CharacterSetup.UsualBulgeStays;
        world.Run(150);
        t.Check($"stays: set to all of it, it is twice as far out ({held * 1000f:F1} then {all * 1000f:F1} mm); set to none, the belly is flat", all > held * 1.9f && all < held * 2.1f && none);

        socket.Setup.BulgeSize = 2f;
        world.Run(150);
        var big = Belly();
        socket.Setup.Bulge = false;
        world.Run(180);
        var off = Flat();
        (socket.Setup.Bulge, socket.Setup.BulgeSize) = (true, 1f);
        world.Run(150);
        t.Check($"stays: it is a share of the bulge as it is set: twice as big, twice as far ({big * 1000f:F1} mm); with the bulge off, nothing stays", big > held * 1.9f && big < held * 2.1f && off);

        b.KeptOut = KeptOut.Near;
        world.Run(180);
        var keptOut = Flat();
        b.KeptOut = KeptOut.No;
        world.Engine.AllowAdult = false;
        world.Run(180);
        var noAdult = Flat();
        world.Engine.AllowAdult = true;
        world.Run(150);
        t.Check($"stays: not while a body that takes no part is near, nor with adult content off; after both it is back ({Belly() * 1000f:F1} mm)", keptOut && noAdult && MathF.Abs(Belly() - held) < held * 0.02f);

        // The plug goes deep in while the two loads are held, and out again.
        e.Holds = 0f;
        Walk(world, body, At, 0.40f, 0.025f, 0.004f);
        world.Run(120);
        var plain = (Lower: Out("ya_fukubu_phys"), Upper: Out("iv_fukubu_phys"));
        e.Holds = 2f;
        world.Run(150);
        var full = (Lower: Out("ya_fukubu_phys"), Upper: Out("iv_fukubu_phys"));
        t.Check($"stays: a plug deep in a full belly bulges it no further at its tip than in an empty one ({MathF.Max(full.Lower, full.Upper) * 1000f:F1} and {MathF.Max(plain.Lower, plain.Upper) * 1000f:F1} mm), "
                + $"and nowhere less (low {full.Lower * 1000f:F1} and {plain.Lower * 1000f:F1}, high {full.Upper * 1000f:F1} and {plain.Upper * 1000f:F1})",
            MathF.Max(full.Lower, full.Upper) <= MathF.Max(plain.Lower, plain.Upper) * 1.02f && full.Lower >= plain.Lower - 1e-4f && full.Upper >= plain.Upper - 1e-4f && MathF.Max(plain.Lower, plain.Upper) > lower);

        var low = float.MaxValue;
        Walk(world, body, At, 0.025f, 0.40f, 0.01f, () => low = MathF.Min(low, Belly()));
        world.Run(150);
        var after = Belly();
        t.Check($"stays: out again, the belly does not go flat on the way (at least {low * 1000f:F1} mm) and stays out as before ({after * 1000f:F1} mm, {held * 1000f:F1} then)",
            e.Bulge == 0f && low > held * 0.9f && MathF.Abs(after - held) < held * 0.03f);

        // It runs out within four seconds, as a push has it.
        var (worst, last) = (0f, Belly());
        for (var k = 1; k <= 240; k++)
        {
            e.Holds = 2f * (1f - k / 240f);
            world.Frame();
            var now = Belly();
            (worst, last) = (MathF.Max(worst, MathF.Abs(now - last)), now);
        }

        world.Run(180);
        t.Check($"stays: as it runs out the belly goes down evenly (at most {worst * 1000f:F2} mm a frame), and empty it is as the animation has it", worst < 0.0003f && Flat() && e.Stays == 0f && !e.Active);

        using var plainPlug = PlugBody(Vector3.Zero, 0f);
        using var spineBody = Body(At(0.40f), 180f, plain: true);
        var (spineWorld, _, s) = Scene(plainPlug, spineBody, setup => setup.Reacts = false);
        spineWorld.Run(60);
        s.Sockets[0].Enter.Holds = 2f;
        spineWorld.Run(150);
        var spine = -SceneKit.Off(spineBody, "j_sebo_a").Z;
        s.Sockets[0].Enter.Holds = 0f;
        spineWorld.Run(180);
        t.Check($"stays: a body without belly bones keeps it with its lower spine, less ({spine * 1000f:F1} mm), and loses it when empty", spine > 0.001f && spine < lower && SceneKit.Off(spineBody, "j_sebo_a").Length() == 0f);

        using var mouthPlug = PlugBody(Vector3.Zero, 0f);
        using var mouthBody = Body(MouthAt(0.40f), 180f);
        var (mouthWorld, _, m) = Scene(mouthPlug, mouthBody, setup =>
        {
            PartTemplates.Set(setup, PartTemplates.Mouth, true);
            setup.Reacts = false;
        });
        mouthWorld.Run(60);
        var mouth = m.Sockets.First(one => one.Setup.Template == PartTemplates.Mouth);
        mouth.Enter.Holds = 3f;
        mouthWorld.Run(150);
        t.Check("stays: a mouth holds nothing, so no throat stays out", mouth.Enter.Stays == 0f && SceneKit.Off(mouthBody, "j_kubi").Length() == 0f && mouthBody.Now("j_kubi").Scale == Vector3.One);

        var setup = new SocketSetup();
        t.Check($"stays: it comes at {setup.BulgeStays * 100f:F0} %, is about three quarters there at one load ({LinkEngine.StaysFor(setup, 1f):F2}) and all there from two ({LinkEngine.StaysFor(setup, 2f):F2}, {LinkEngine.StaysFor(setup, 5f):F2} at five)",
            setup.BulgeStays == CharacterSetup.UsualBulgeStays && LinkEngine.StaysFor(setup, 0f) == 0f && LinkEngine.StaysFor(setup, float.NaN) == 0f
            && LinkEngine.StaysFor(setup, 1f) is > 0.36f and < 0.40f && LinkEngine.StaysFor(setup, 2f) > 0.48f && LinkEngine.StaysFor(setup, 5f) <= 0.5f);
    }

    /// <summary> A body has one belly for what its vagina and anus hold together, and each of the two stays a little open for its own while no plug shuts it. </summary>
    private static void FullIsOneBellyAndOpen(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.40f), 180f);
        var (world, _, b) = Scene(plugBody, body, setup => setup.Reacts = false);
        world.Run(60);
        var vagina = b.Sockets.First(s => s.Setup.Template == PartTemplates.Vagina);
        var anus = b.Sockets.First(s => s.Setup.Template == PartTemplates.Anus);
        float Belly() => -(SceneKit.Off(body, "iv_fukubu_phys").Z + SceneKit.Off(body, "ya_fukubu_phys").Z) * LinkEngine.BellyCarry;
        // How far the skin at its edge is open, beyond how the animation has it: it follows the bones either side by so much.
        float Front() => Spread(body, "iv_inshin_l", "iv_inshin_r") * LinkEngine.SideEdgeCarry;
        float Behind() => Spread(body, "iv_koumon_l", "iv_koumon_r") * LinkEngine.SideEdgeCarry;

        // As the deformer says it each frame, before the engine's step.
        void Hold(int frames, float inVagina, float inAnus, bool vaginaShut = false, bool anusShut = false, Action? each = null)
        {
            for (var k = 0; k < frames; k++)
            {
                LinkEngine.SayHolds(b, inVagina, inAnus, vaginaShut, anusShut);
                world.Frame();
                each?.Invoke();
            }
        }

        Hold(150, 2f, 0f);
        var (front, frontOpen, frontBehind) = (Belly(), Front(), Behind());
        Hold(150, 0f, 2f);
        var (behind, behindOpen, behindFront) = (Belly(), Behind(), Front());
        Hold(150, 1f, 1f);
        var both = Belly();
        Hold(150, 2f, 2f);
        var full = Belly();
        t.Check($"full: one belly for both openings: 2 loads in the vagina, 2 in the anus or 1 in each bulge it alike ({front * 1000f:F1}, {behind * 1000f:F1}, {both * 1000f:F1} mm), "
                + $"and 2 in each no more than a share of a bulge allows ({full * 1000f:F1} mm)",
            front > 0.008f && MathF.Abs(behind - front) < front * 0.02f && MathF.Abs(both - front) < front * 0.02f && full < front * 1.05f
            && vagina.Enter.Holds == 4f && anus.Enter.Holds == 0f && anus.Enter.Stays == 0f);

        t.Check($"full: each opening stays a little open for its own: the vagina {frontOpen * 1000f:F1} mm wider with 2 loads in it (the anus {frontBehind * 1000f:F2}), "
                + $"the anus {behindOpen * 1000f:F1} mm with 2 in it (the vagina {behindFront * 1000f:F2})",
            frontOpen is > 0.002f and < 0.02f && MathF.Abs(frontBehind) < 1e-4f && behindOpen is > 0.001f and < 0.02f && MathF.Abs(behindFront) < 1e-4f
            && MathF.Abs(vagina.Enter.Open - LinkEngine.StaysOpenFor(vagina.Setup, 2f)) < 1e-3f);

        Hold(150, 2f, 0f);
        Hold(420, 2f, 0f, vaginaShut: true);
        var (shut, shutBelly) = (Front(), Belly());
        Hold(150, 2f, 0f);
        vagina.Setup.BulgeStays = anus.Setup.BulgeStays = 0f;
        Hold(420, 2f, 0f);
        var (none, noneBelly) = (Front(), Belly());
        vagina.Setup.BulgeStays = anus.Setup.BulgeStays = CharacterSetup.UsualBulgeStays;
        vagina.Setup.AutoOpen = false;
        Hold(420, 2f, 0f);
        var byHand = Front();
        vagina.Setup.AutoOpen = true;
        b.KeptOut = KeptOut.Near;
        Hold(420, 2f, 0f);
        var keptOut = Front();
        b.KeptOut = KeptOut.No;
        Hold(300, 2f, 0f);
        t.Check($"full: a plug shuts it while the belly stays ({shut * 1000f:F2} mm open, belly {shutBelly * 1000f:F1} mm); with \"Stays while full\" at 0 nothing shows ({none * 1000f:F2} mm, belly {noneBelly * 1000f:F2}); "
                + $"nor does it open where it does not open by itself ({byHand * 1000f:F2}) or while a body that takes no part is near ({keptOut * 1000f:F2}); after all that it is open again ({Front() * 1000f:F1} mm)",
            MathF.Abs(shut) < 1e-4f && MathF.Abs(shutBelly - front) < front * 0.02f && MathF.Abs(none) < 1e-4f && MathF.Abs(noneBelly) < 1e-5f && MathF.Abs(byHand) < 1e-4f
            && MathF.Abs(keptOut) < 1e-4f && MathF.Abs(Front() - frontOpen) < frontOpen * 0.03f);

        // The plug goes deep into the full vagina, and out again.
        var most = 0f;
        for (var k = 1; k <= 100; k++)
        {
            body.Place(At(0.40f + (0.025f - 0.40f) * k / 100f), 180f, 1f);
            Hold(1, 2f, 0f);
            most = MathF.Max(most, Front());
        }

        Hold(120, 2f, 0f, each: () => most = MathF.Max(most, Front()));
        var least = float.MaxValue;
        for (var k = 1; k <= 40; k++)
        {
            body.Place(At(0.025f + (0.40f - 0.025f) * k / 40f), 180f, 1f);
            Hold(1, 2f, 0f);
            least = MathF.Min(least, Front());
        }

        Hold(240, 2f, 0f, each: () => least = MathF.Min(least, Front()));
        var after = Front();
        t.Check($"full: a plug opens it far wider ({most * 1000f:F1} mm); out again it closes only as far as it stays open for what it holds ({after * 1000f:F1} mm, never under {least * 1000f:F1} on the way), no less than before",
            most > frontOpen * 2f && after >= frontOpen * 0.97f && after < most * 0.6f && least >= after * 0.97f && vagina.Enter.Depth <= 0f);

        // It runs out within four seconds, as a push has it.
        var (worst, last) = (0f, Front());
        for (var k = 1; k <= 240; k++)
        {
            Hold(1, 2f * (1f - k / 240f), 0f);
            var now = Front();
            (worst, last) = (MathF.Max(worst, MathF.Abs(now - last)), now);
        }

        Hold(420, 0f, 0f);
        t.Check($"full: as it runs out the opening closes evenly (at most {worst * 1000f:F3} mm a frame), and empty it is shut and the belly flat ({Front() * 1000f:F2} mm, {Belly() * 1000f:F2})",
            worst < 0.0002f && MathF.Abs(Front()) < 1e-5f && MathF.Abs(Belly()) < 1e-6f && vagina.Enter is { Open: 0f, Stays: 0f });

        // What stays goes along with a plug's bulge to the other opening, and back, with nothing jumping.
        Hold(150, 2f, 0f);
        var stayed = vagina.Enter.Stays;
        anus.Enter.BulgeSet = true;
        LinkEngine.SayHolds(b, 2f, 0f);
        var (moved, left) = (anus.Enter.Stays, vagina.Enter.Stays);
        anus.Enter.BulgeSet = false;
        LinkEngine.SayHolds(b, 2f, 0f);
        t.Check($"full: while a plug bulges the belly by the anus, what stays counts there ({moved * 100f:F0} % of a bulge, {left * 100f:F0} % left by the vagina), and after it is back ({vagina.Enter.Stays * 100f:F0} %)",
            stayed > 0.4f && moved == stayed && left == 0f && vagina.Enter.Stays == stayed && anus.Enter.Stays == 0f && vagina.Enter.Holds == 2f && anus.Enter.Holds == 0f);

        // One that opens to fit what is in it and not otherwise, with nothing seen to go in (a pair who comes in sight full).
        Hold(420, 0f, 0f);
        vagina.Setup.OpenToFit = true;
        PartTemplates.SetOpening(vagina.Setup, 0f);
        Hold(240, 2f, 0f);
        var fitted = Front();
        Hold(420, 0f, 0f);
        t.Check($"full: an opening that fits what is in it stays open as for a plug of usual thickness where nothing was seen to go in ({fitted * 1000f:F1} mm), and shuts when empty ({Front() * 1000f:F2} mm)",
            fitted is > 0.003f and < 0.02f && MathF.Abs(Front()) < 1e-5f && vagina.Enter.FitHalf == 0f);

        var usual = new SocketSetup { Template = PartTemplates.Vagina };
        var mouth = new SocketSetup { Template = PartTemplates.Mouth };
        t.Check($"full: it stays open by {LinkEngine.StaysOpenFor(usual, 1f) * 100f:F0} % of its full opening at one load and {LinkEngine.StaysOpenFor(usual, 5f) * 100f:F0} % at five; a mouth holds nothing",
            LinkEngine.StaysOpenFor(usual, 0f) == 0f && LinkEngine.StaysOpenFor(usual, float.NaN) == 0f && LinkEngine.StaysOpenFor(usual, 1f) is > 0.13f and < 0.14f
            && LinkEngine.StaysOpenFor(usual, 5f) <= LinkEngine.OpenWhileFull && LinkEngine.StaysOpenFor(mouth, 3f) == 0f);

        // How wide the opening is now, for what shows in it: as the engine has its edge, and wider by what it is opened.
        vagina.Setup.OpenToFit = false;
        PartTemplates.SetOpening(vagina.Setup, 1f);
        Hold(420, 0f, 0f);
        var (shutHalf, shutEdge) = (LinkEngine.OpenHalfOf(vagina), Front());
        Hold(150, 2f, 0f);
        var (openHalf, openEdge) = (LinkEngine.OpenHalfOf(vagina), Front());
        t.Check($"full: the engine tells how wide an opening is now: {2f * shutHalf * 1000f:F1} mm across shut, {2f * openHalf * 1000f:F1} mm with 2 loads in it, "
                + $"wider by what its edge opened ({(openEdge - shutEdge) * 1000f:F1} mm)",
            shutHalf > 0.0005f && MathF.Abs(shutHalf - vagina.EdgeHalfWorld) < 1e-5f && MathF.Abs(2f * (openHalf - shutHalf) - (openEdge - shutEdge)) < 0.0008f && openHalf > shutHalf + 0.002f);
    }
}
