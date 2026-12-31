namespace Entwine.Pairing;

/// <summary> What the user picked for a pair's animations, as the rules of playing them ask for it (<see cref="AnimSession"/>). </summary>
internal sealed partial class PairService
{
    private AnimSession NewAnims() => new() { Plays = PlaysWith, Grown = link => CloseOf(link.Identity) == PairClose.All, Picks = PickPlays, AsksAgain = KeepAsksAgain, Paused = config.IsPaused };

    /// <summary> Which of a pair's animations play, if the user had said this yes to them. </summary>
    private PairPlays PlaysWith(PairLink link, PairPlays yes)
        => PairRules.Plays(config, link.Yes == yes ? link : new PairLink { Identity = link.Identity, Mine = link.Mine, Light = link.Light, Yes = yes });

    /// <summary> Keeps that a pair asks again, or need not any more. Pausing them ends what plays as well, but takes no yes back. </summary>
    private void KeepAsksAgain(PairLink link, bool again)
    {
        if (link.AsksAgain == again || again && config.IsPaused(link))
            return;

        link.AsksAgain = again;
        FileLog.Write(again ? $"pairing: you stopped one that {link.Name} started, so they ask again until your next yes" : $"pairing: {link.Name} need not ask again, by the yes you gave them");
        config.SaveNow();
    }
}
