using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Deform;

namespace Entwine.Pops;

/// <summary> The moodles and effects that come by themselves, each at the moment the user picked it for on the Intimate tab. </summary>
internal sealed partial class PopService
{
    private readonly MomentSight sight = new();
    private readonly MomentWatch watch = new();
    private readonly HashSet<Guid> wanted = new();

    /// <summary> Why what is picked for a moment did not come the last time; and what the log was told of it already, as a moment comes again and again. </summary>
    private readonly Dictionary<string, string> whyNot = new(StringComparer.Ordinal);
    private readonly HashSet<(string Moment, string Why)> noted = new();
    private MomentMoodles? keeper;

    private MomentMoodles Keeper => keeper ??= new(moodles) { NotTaken = NoteMoodle };

    /// <summary> What is picked, by the moment's <see cref="Moments.All"/> key. </summary>
    private Dictionary<string, KeyPop> Picks => Config.MomentPops ??= new(StringComparer.Ordinal);

    /// <summary> What Entwine put on and did not take off yet. </summary>
    private List<WornMoodle> Worn => Config.MomentMoodles ??= [];

    /// <summary> For the checks: the moments that are on right now. </summary>
    public Moment On => watch.On;

    public int Picked => Picks.Count;

    public KeyPop? PickOf(string moment) => Picks.GetValueOrDefault(moment);

    /// <summary> Why what is picked for this moment did not come the last time, in words; empty when it did. </summary>
    public string WhyNot(string moment) => whyNot.GetValueOrDefault(moment, string.Empty);

    /// <summary> What comes at this moment from now on; null for nothing. </summary>
    public void Pick(string moment, KeyPop? one)
    {
        if (one == null)
            Picks.Remove(moment);
        else
            Picks[moment] = one;
        whyNot.Remove(moment);
        noted.RemoveWhere(line => line.Moment == moment);
        Config.Save();
    }

    private void StepMoments(float dt)
    {
        // On the way to another zone or logged out nobody can be asked: what is still on goes as soon as they are back.
        if (Away())
        {
            ForgetMoments();
            return;
        }

        var (begun, on) = (Moment.None, Config is { Works: true, AdultContent: true, MomentPopsOn: true } && Picks.Count > 0);
        lock (plugin.Deformer.Gate)
        {
            if (on && Own() is { } own)
            {
                var was = watch.On;
                begun = watch.Step(sight.See(plugin, own.Runtime, was, dt), dt);
                Tell(was, watch.On);
            }
            else if (!on)
            {
                ForgetMoments();
            }
            else
            {
                watch.Step(Moment.None, dt);
            }
        }

        wanted.Clear();
        foreach (var (moment, key, _, _) in Moments.All)
        {
            if ((watch.On & moment) == 0 || PickOf(key) is not { } pick)
                continue;
            if (pick.Kind == KeyPopKind.Moodle)
            {
                wanted.Add(pick.Moodle);
            }
            else if ((begun & moment) != 0 && !StillShows(Moments.IdPrefix + key))
            {
                whyNot.Remove(key);
                if (Show(Moments.IdPrefix + key, pick) is { Length: > 0 } why)
                    Note(key, why);
            }
        }

        // Also with nothing wanted, so that one the user had on already is looked at anew the next time.
        var (putOn, tookOff) = Keeper.Step(wanted, Worn, plugin.Deformer.LocalName, dt);
        if (putOn)
        {
            // In the file soon, for a crash. One that only went off can wait: the next start sees that it is not on.
            Config.Save();
            foreach (var (key, pick) in Picks)
            {
                if (pick.Kind == KeyPopKind.Moodle && Worn.Exists(one => one.Moodle == pick.Moodle))
                    whyNot.Remove(key);
            }
        }
        else if (tookOff)
        {
            Config.SaveWithNext();
        }
    }

    /// <summary> This moodle did not go on: every moment it is picked for says so. </summary>
    private void NoteMoodle(Guid moodle)
    {
        var saved = moodles.Saved();
        foreach (var (key, pick) in Picks)
        {
            if (pick.Kind == KeyPopKind.Moodle && pick.Moodle == moodle)
                Note(key, saved == null ? NoMoodles : saved.Any(one => one.Id == moodle) ? NotTaken : MoodleGone);
        }
    }

    /// <summary> The effect of this moment is there from the last time: it does not begin anew. </summary>
    private bool StillShows(string id)
    {
        lock (plugin.Deformer.Gate)
            return plugin.Deformer.Pops.Has(id);
    }

    private void ForgetMoments()
    {
        watch.Clear();
        sight.Clear();
    }

    /// <summary> As the plugin unloads, on the game's main thread: every moodle a moment put on goes. One that cannot goes at the next start. </summary>
    public void TakeOff()
    {
        wanted.Clear();
        if (Worn.Count > 0 && !Away() && Keeper.Step(wanted, Worn, plugin.Deformer.LocalName, MomentMoodles.AsksAgain).Off)
            Config.SaveWithNext();
    }

    private void ByHand(Guid moodle)
    {
        if (MomentMoodles.ByHand(moodle, Worn, plugin.Deformer.LocalName))
            Config.Save();
    }

    private static void Tell(Moment was, Moment now)
    {
        if (was == now)
            return;
        foreach (var (moment, _, name, _) in Moments.All)
        {
            if (((was ^ now) & moment) != 0)
                FileLog.Write($"moments: {name} {((now & moment) != 0 ? "begins" : "is over")}");
        }
    }

    /// <summary> A moment never makes a toast, or the screen would fill with them: its row says it, and the log has it once. </summary>
    private void Note(string moment, string why)
    {
        whyNot[moment] = why;
        if (noted.Add((moment, why)))
            FileLog.Write($"moments: {Array.Find(Moments.All, one => one.Key == moment).Name}: {why}");
    }
}
