using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Anims;

/// <summary>
/// What two of the user's pairs play together, shown on both of their bodies here. Each of the two says it of themself, so nobody's body moves by what somebody else says; and whoever is paired with one of
/// them alone sees nothing of it. As on their own screens the one is only drawn where the other stands.
/// </summary>
internal sealed partial class AnimService
{
    /// <summary> What two pairs play together, on this screen. </summary>
    private sealed class Watched
    {
        public required DuoHeard Heard;
        public readonly AnimLayer Layer = new();
        public readonly AnimSounds Sounds = new() { Most = 8 };
        public readonly AnimEffects Effects = new();
        public IEffectOut? Out;

        public Task<WatchedMade>? Work;

        /// <summary> The last one that was begun, whatever became of it: never more than one at work for one couple. </summary>
        public Task? Busy;
        public AnimBody[]? Bodies;

        /// <summary> Made to measure: the host first, and the guest. </summary>
        public WatchedMade? Made;

        /// <summary> Which part the host has in what is laid now; below 0 for nothing. </summary>
        public int Plays = -1;
        public bool ShowsAdult, ShowsMods;
        public string Host = string.Empty, Guest = string.Empty;
        public long HeardAt, OverAt, ThrustAt = long.MinValue / 2;

        public void Forget() => (Bodies, Made, Work, Plays) = (null, null, null, -1);
    }

    /// <param name="Cast"> Null where it cannot be laid on these two. </param>
    /// <param name="Apart"> How they were set apart when it was looked at. </param>
    /// <param name="Out"> The moment at which the one who gives is just out: where it stands still while the two say that theirs does (<see cref="OutMoment"/>). Null for none. </param>
    private sealed record WatchedMade(FittedMotion[]? Cast, int HostPart, bool Adult, LineUpOffset Apart, double? Out = null);

    private readonly Dictionary<(uint Couple, string Host, string Guest), Watched> watched = new();

    /// <summary> One of the two may be a box behind the other, as when they change parts: for so long it goes on without both saying the same, in milliseconds. </summary>
    private const long WatchedKeeps = 2500;

    /// <summary> And once it is over, the one who was drawn at the other's spot is this long on the way back at the most, in milliseconds. </summary>
    private const long WatchedLeaves = 5000;

    private void ShowWatched(ILonePairs pairs, long now, float dt)
    {
        foreach (var heard in pairs.HeardOfTwo)
        {
            var key = (heard.Couple, heard.Host.Identity, heard.Guest.Identity);
            if (!watched.TryGetValue(key, out var one))
                watched[key] = one = new Watched { Heard = heard };
            (one.Heard, one.HeardAt, one.OverAt) = (heard, now, 0);
        }

        if (watched.Count == 0)
            return;

        List<(uint, string, string)>? gone = null;
        foreach (var (key, one) in watched)
        {
            // Not both of them any more: over. Both, but not of one mind yet: a moment for that.
            if (one.OverAt == 0 && one.HeardAt != now && !pairs.StillOn(one.Heard.Couple))
                one.OverAt = now;
            if (!Goes(one, now, dt))
                (gone ??= []).Add(key);
        }

        foreach (var key in gone ?? [])
        {
            if (watched.Remove(key, out var over))
                LetGo(over);
        }
    }

    /// <summary> One couple, for one frame. False once nothing of it is left. </summary>
    private bool Goes(Watched one, long now, float dt)
    {
        var (layer, heard) = (one.Layer, one.Heard);
        if (one.OverAt == 0 && now - one.HeardAt > WatchedKeeps)
            one.OverAt = now;

        lock (deformer.Gate)
        {
            var (host, guest) = (MemberOf(heard.Host), MemberOf(heard.Guest));
            if (host != null && one.Host != host.Name || guest != null && one.Guest != guest.Name)
            {
                layer.Drop();
                one.Forget();
                (one.Host, one.Guest) = (host?.Name ?? one.Host, guest?.Name ?? one.Guest);
            }

            // Let go of by itself, as when one of them was drawn as somebody who takes no part: it begins again from the start of this once it may.
            if (one.Plays >= 0 && !layer.Plays)
                one.Plays = -1;

            // Set apart another way while adult content was on, and off now: what nobody looked at is not shown until it was.
            var unseen = !Config.AdultContent && one.Plays >= 0 && one.Made is { } made && !layer.Apart.Kept.Near(made.Apart);
            var grown = (one.Made is { Adult: true } || one.ShowsAdult || unseen) && !Config.AdultContent;
            var withMe = InDuoWith(heard.Host.Identity) || InDuoWith(heard.Guest.Identity);
            var parts = host != null && guest != null && AnimLayer.TakesPart(host.Runtime) && AnimLayer.TakesPart(guest.Runtime);
            var may = one.OverAt == 0 && Config.Works && layer.Failure == null && parts && host is { Present: true } && guest is { Present: true } && (heard.MayWalk || !host.Walks && !guest.Walks) && one.Made is not { Cast: null } && !withMe && !grown
                      && !IsHeld(host) && !IsHeld(guest) && !layer.Guest.TooFar;
            if (!may)
            {
                // Switched off, nobody is looked at any more: there would be no way back.
                if (!parts || grown || withMe || !Config.Works)
                {
                    layer.Drop();
                    one.ShowsAdult = one.ShowsMods = false;
                    // Set apart another way, or the parts changed, since it was looked at: looked at anew, and until then not shown.
                    if (unseen || one.Made is { } old && (old.HostPart != heard.HostPart || !heard.Apart.Near(old.Apart)))
                        (one.Made, one.Work) = (null, null);
                }
                else
                {
                    layer.Stop();
                }

                one.Plays = -1;
            }
            else
            {
                Watches(one, host!, guest!, now, dt);
            }

            if (one.Plays >= 0)
            {
                // As for the two themselves: on the last thrust this screen makes its own, and comes back to their clock after it; softly, where they rested.
                var beat = heard.Beat;
                if (layer.Thrusts)
                    one.ThrustAt = layer.Rested ? long.MinValue / 2 : now;
                var back = !layer.Thrusts && now - one.ThrustAt < ThrustBack;
                layer.Shared = beat.Where(now) < 0.0 ? MathF.Max(0f, 1f + beat.Catch(layer.Soon, now))
                    : MathF.Max(0f, layer.Thrusts || layer.ToRest || layer.PausedOrStarts ? beat.Speed : beat.Toward(layer.Soon, now, layer.Round, back));

                // With adult content off only once it was looked at, so set apart (Watches).
                if ((layer.Apart.Kept != heard.Apart || layer.Apart.Host != heard.Off) && (Config.AdultContent || one.Made is { } seen && heard.Apart.Near(seen.Apart)))
                    layer.Apart.Follow(heard.Apart, heard.Off);
            }
        }

        one.Effects.Tick(layer, deformer.Gate, one.Out ??= effectShare?.Take(), Config.AdultContent, dt, Config.AnimEffects);
        one.Sounds.Tick(layer, deformer.Gate, SoundOut, !Config.AnimSounds || one.ShowsMods && !Config.AdultContent, dt, one.Effects);
        return one.OverAt == 0 || layer.Shows && now - one.OverAt < WatchedLeaves;
    }

    /// <summary> Sees how the two are made, judges it and makes it to measure on a worker, and begins it where they have it; again when they change parts. With the gate held. </summary>
    private void Watches(Watched one, SceneMember host, SceneMember guest, long now, float dt)
    {
        var (layer, heard) = (one.Layer, one.Heard);

        // Drawn anew as another body: made to measure for that one, from where it is.
        if (one.Plays >= 0 && layer.Another)
            one.Forget();
        if (one.Bodies == null)
        {
            if (!layer.Asks)
                layer.Ask(host.Name, guest.Name);
            if (layer.TakeSeen() is not [{ } first, { } second])
                return;
            one.Bodies = [first, second];
        }

        var fits = one.Made is { } made && made.HostPart == heard.HostPart && (Config.AdultContent || heard.Apart.Near(made.Apart));
        if (!fits && one.Work == null && one.Busy is not { IsCompleted: false })
        {
            var (parcel, part, apart, bodies, from, mods) = (heard.Parcel, heard.HostPart, heard.Apart, one.Bodies, Cues(), Config.AdultContent);
            KnowBodies(parcel.First.Model, parcel.Second.Model);
            one.Busy = one.Work = Task.Run(() => WatchedOpen(parcel, part, apart, bodies[0], bodies[1], from, mods));
        }

        if (one.Work is { IsCompleted: true } done)
        {
            one.Work = null;
            one.Made = done.IsCompletedSuccessfully ? done.Result : new WatchedMade(null, heard.HostPart, true, heard.Apart);
            if (one.Made is { Cast: null } or { Adult: true } && (one.Made.Cast == null || !Config.AdultContent))
            {
                FileLog.Write($"animations: what {host.Name} and {guest.Name}, both pairs, play together is not shown: {(one.Made.Cast == null ? "it cannot be laid on them" : "it is for adults, and adult content is off")}");
                return;
            }

            if (Config.AnimSounds)
                ReadAhead(heard.Parcel);
        }

        if (one.Made is not { Cast: { } cast } ready || ready.Adult && !Config.AdultContent)
            return;

        // As it was just looked at, if they are further along already: that is looked at next.
        if (one.Plays >= 0 && !Config.AdultContent && !layer.Apart.Kept.Near(ready.Apart))
            layer.Apart.Follow(ready.Apart, heard.Off);
        if (one.Plays == ready.HostPart)
            return;

        var where = heard.Beat.Where(now);
        string[] who = [host.Name, guest.Name];
        if (one.Plays < 0 && (where < -heard.Parcel.LeadSeconds || ShownElsewhere(who, layer) || WhyNotNear(host, guest).Length > 0 || !layer.FreeFor(who, guest.Name)))
            return;

        // Where the pair has them is where it is looked at; set apart another way since, they go there from here.
        var goesOn = one.Plays >= 0;
        // Where theirs stands still outside it does here, once both say so (Deformer.WatchRounds): never by itself, so it is not held as it begins.
        var hostGives = (ready.HostPart == 0) == heard.Parcel.FirstGives;
        layer.Begin(cast, who, one.Bodies, goesOn, at: where - dt, spots: new AnimSpots(ready.HostPart, false, Config.AdultContent ? heard.Apart : ready.Apart, Host: heard.Off, Out: ready.Out, Gives: who[hostGives ? 0 : 1]));
        layer.Guest.Begin(host.Name, guest.Name, layer.OnFeet(guest.Name));
        layer.Meant(ready.Adult ? heard.Parcel.Opening : string.Empty, who[hostGives ? 0 : 1], who[hostGives ? 1 : 0]);
        (one.Plays, one.ShowsAdult, one.ShowsMods) = (ready.HostPart, ready.Adult, OfMods(heard.Parcel));
        if (!goesOn)
            FileLog.Write(FormattableString.Invariant($"animations: {host.Name} and {guest.Name}, both pairs, play {(ready.Adult ? "one for adults" : "an everyday one")} together, and it is {where:F1} s in"));
    }

    /// <summary> One of these is still shown in something else of a pair's, if only on the way back from it: that ends first, or the two would take the body from each other. With the gate held. </summary>
    private bool ShownElsewhere(ReadOnlySpan<string> who, AnimLayer but)
    {
        foreach (var name in who)
        {
            if (layer.Has(name))
                return true;
            foreach (var other in deformer.Others)
            {
                if (!ReferenceEquals(other, but) && other.Has(name))
                    return true;
            }
        }

        return false;
    }

    /// <summary> What was sent, looked at by this Entwine's own rules as before a yes, and made to measure. For a worker. </summary>
    private WatchedMade WatchedOpen(AnimParcel parcel, int hostPart, LineUpOffset apart, AnimBody host, AnimBody guest, AnimLibrary? from, bool mods)
    {
        if (!host.TakesPart || !guest.TakesPart)
            return new WatchedMade(null, hostPart, true, apart);

        var looked = AnimTogether.Look(parcel, host, guest, BodyOf, apart);
        var cast = looked.Holds ? AnimTogether.Fit(parcel, hostPart, true, host, guest, BodyOf, from != null ? (motion, _) => from.Equip(motion, null, mods, looked.Adult) : null) : null;
        return new WatchedMade(cast, hostPart, looked.Adult, apart, cast != null && looked.Adult ? OutMoment.Of(cast, [host, guest]) : null);
    }

    private void LetGo(Watched one)
    {
        lock (deformer.Gate)
        {
            one.Layer.Drop();
            deformer.Others.Remove(one.Layer);
        }

        one.Effects.Tick(one.Layer, deformer.Gate, one.Out, false, 0f);
        one.Sounds.Tick(one.Layer, deformer.Gate, SoundOut, true, 0f, one.Effects);
        if (one.Out is { } way)
            effectShare?.Drop(way);
    }
}
