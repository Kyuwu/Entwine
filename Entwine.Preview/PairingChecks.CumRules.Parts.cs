using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairs;

namespace Entwine.Preview;

internal static partial class PairingChecks
{
    /// <summary> What comes out of a penis and of a pussy, each with its own switch, with two whole plugins: Aria's plug is in Mira, both come, and what each has on or off holds on both screens. </summary>
    private static void CumComesOut(bool shoots, bool squirts)
    {
        // The one picked; with one of the two off, the other.
        static int From(int picked, bool shoots, bool squirts) => new Configuration { CumFrom = picked, CumShoots = shoots, CumSquirts = squirts }.ComesFrom;
        static CumShare? Told(bool shoots, bool squirts) => CumService.Share(new Configuration { AdultContent = true, CumEnabled = true, CumShoots = shoots, CumSquirts = squirts });
        if (shoots && squirts)
        {
            Check("comes out: with both on, or both off, it is the one picked; with one off it is the other",
                From(0, true, true) == 0 && From(1, true, true) == 1 && From(0, false, false) == 0 && From(1, false, false) == 1
                && From(0, false, true) == 1 && From(1, false, true) == 1 && From(0, true, false) == 0 && From(1, true, false) == 0);
            Check("comes out: pairs are told which of the two is off", Told(true, true) is { NoShots: false, Squirt: not null }
                && Told(false, true) is { NoShots: true, From: 1, Squirt: not null } && Told(true, false) is { NoShots: false, From: 0, Squirt: null });
        }

        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        var (a, m) = (aria.Plugin.Intimate.View, mira.Plugin.Intimate.View);
        foreach (var game in new[] { aria, mira })
            (game.Config.AdultContent, game.Config.IntimateMode, game.Config.CumEnabled, game.StepsCum) = (true, true, true, true);

        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000);
        two.Together();
        ready &= two.Until(() => a.Active && m.Active && a.InStep && m.InStep, 8000);

        // Switched off in the middle of a round, as a player would.
        (aria.Config.CumShoots, mira.Config.CumSquirts) = (shoots, squirts);
        var told = two.Until(() => two.MiraAria.Member.Runtime.Setup.Cum is { } his && his.NoShots == !shoots && two.AriaMira.Member.Runtime.Setup.Cum is { } hers && hers.Squirt != null == squirts, 6000);
        two.Live(200);
        var button = a.Cum.Shows;
        var said = shoots ? string.Empty : aria.Plugin.Cum.Shoot();

        float In(FakeGame game) => game.Plugin.Cum.Sim.FillOf(CumService.KeyOf("Mira Sol"), 0);
        a.Climax?.Invoke();
        bool Both(IntimatePhase phase) => aria.Plugin.Intimate.State.Now.Phase == phase && mira.Plugin.Intimate.State.Now.Phase == phase;
        var came = two.Until(() => Both(IntimatePhase.Climax), 20000) && two.Until(() => Both(IntimatePhase.After), 10000);
        var (here, there) = (In(aria), In(mira));
        var (sprays, spraysThere) = (aria.Plugin.Cum.Sim.Counts.Squirts, mira.Plugin.Cum.Sim.Counts.Squirts);
        Check($"comes out, two plugins: Aria's penis {(shoots ? "on" : "off")}, Mira's vagina {(squirts ? "on" : "off")}: on both screens it {(shoots ? "fills" : "does not fill")} Mira ({here:F2}, {there:F2}) and she {(squirts ? "squirts" : "does not squirt")} ({sprays}, {spraysThere})",
            ready && told && came && (shoots ? here > 0.3f && there > 0.3f : here == 0f && there == 0f) && (squirts ? sprays > 0 && spraysThere > 0 : sprays == 0 && spraysThere == 0));
        Check($"comes out, two plugins: Aria's Cum button {(shoots ? "is there" : "is gone, and its key says why")} (\"{said}\")", button == shoots && (shoots || said == CumService.SwitchedOffWords));
    }
}
