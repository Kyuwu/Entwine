using System;

namespace Entwine.Companions;

/// <summary> How a companion fades in as it comes and out as it goes, in the timing of the game's own minions. Times are in milliseconds. </summary>
internal sealed class Appearing
{
    /// <summary> The game's own effects for a minion that comes and one that goes. </summary>
    public const string ComesEffect = "vfx/common/eff/comp_popf.avfx", GoesEffect = "vfx/common/eff/comp_outf.avfx";

    /// <summary> How long those are kept in the world, in seconds: neither goes round again. </summary>
    public const float ComesSeconds = 3.5f, GoesSeconds = 2.6f;

    /// <summary> When the body begins to show after the effect began, how long that takes, and how long it waits at the most for its look to be on. </summary>
    public const long FadeAt = 833, FadeFor = 500, LookWait = 2500;

    /// <summary> One that comes back by itself, as after a zone change: no effect, only this short fade. </summary>
    public const long QuietFade = 300;

    /// <summary> Going: when the fade begins, and when it is gone. Whatever happens it is gone by <see cref="GoneAtMost"/>. </summary>
    public const long GoesAt = 333, GoneAt = 900, GoneAtMost = 1500;

    /// <summary> When the hearts are drawn in to one that goes: as it is half gone. </summary>
    public const long GoesBurst = 450;

    /// <summary> No effects at all now, and those that are out go at once: the picture is another one, or about to be. </summary>
    public static bool NoEffects(bool loggedIn, bool gpose, bool cutscene, bool betweenAreas) => !loggedIn || gpose || cutscene || betweenAreas;

    private long began, fadeFrom, leftAt;
    private float leftFrom = 1f;
    private bool quiet, coming, going;

    /// <summary> How much of it shows: 0 nothing, 1 all of it. </summary>
    public float Shows { get; private set; } = 1f;

    /// <summary> It is on its way in or out: how much of it shows has to be written each tick. </summary>
    public bool Busy => coming || going;

    public bool Going => going;

    /// <summary> It began to show in the last tick. </summary>
    public bool Began { get; private set; }

    /// <summary> It comes back by itself, with no effect. </summary>
    public bool Quiet => quiet;

    /// <summary> It is drawn now: quiet for one that comes back by itself. </summary>
    public void Comes(long now, bool quietly)
    {
        (began, fadeFrom, quiet, coming, going) = (now, 0, quietly, true, false);
        Shows = 0f;
    }

    /// <summary> It is sent away now. </summary>
    public void Goes(long now) => (leftAt, leftFrom, coming, going) = (now, Shows, false, true);

    /// <summary> There at once, as in GPose. </summary>
    public void There() => (Shows, coming, going) = (1f, false, false);

    /// <summary> One tick. "Dressed": its look is on, so nobody sees it change. True once one that was going is gone. </summary>
    public bool Step(long now, bool dressed)
    {
        Began = false;
        if (going)
        {
            var since = now - leftAt;
            Shows = leftFrom * (1f - Math.Clamp((since - GoesAt) / (float)FadeFor, 0f, 1f));
            return since >= GoneAt || since < 0;
        }

        if (!coming)
            return false;

        if (fadeFrom == 0 && ((dressed && now - began >= (quiet ? 0 : FadeAt)) || now - began >= LookWait))
            (fadeFrom, Began) = (now, true);
        if (fadeFrom == 0)
            return false;

        Shows = Math.Clamp((now - fadeFrom) / (float)(quiet ? QuietFade : FadeFor), 0f, 1f);
        coming = Shows < 1f;
        return false;
    }
}
