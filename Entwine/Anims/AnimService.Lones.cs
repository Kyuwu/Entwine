using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Anims;

/// <summary>
/// What somebody plays alone, for those they are paired with: the user's own dance or pose goes to the pairs near them, and what a pair plays is laid on that pair's body here. Nobody is asked, as it
/// moves nobody but whoever plays it; and it is only there while they say that it is. Their body stays where the game has it.
/// </summary>
internal sealed partial class AnimService
{
    /// <summary> What goes on between the user and their pairs of this; null where there is no pairing. </summary>
    internal ILonePairs? Lones { get; set; }

    // ---- the user's own ----

    private AnimTile? loneOf;
    private string? lonePrint;
    private Task<(LoneParcel? Parcel, string Why)>? lonePack;
    private LoneParcel? loneSent;
    private CancellationTokenSource? lonePacks;
    private long loneSince;

    /// <summary> Packing a long one is work: it begins once one has been on for so long, in milliseconds, so clicking through a few costs nothing. </summary>
    private const long LoneStays = 800;

    /// <summary> What plays alone here right now is seen by the pairs near the user; or why it is not, in words for the tab. Empty while nothing of that plays. </summary>
    private string LoneNote { get; set; } = string.Empty;
    public string ShareNote => LoneNote;

    private void ShareLone(ILonePairs pairs)
    {
        // Without a pair in sight nothing is packed.
        var now = pairs.AnySees && round is { Plays: true, Tile: { Solo: true } tile } ? tile : null;
        // With another song it is another one for them too.
        var print = now != null ? round?.Choice?.Print : null;
        if (!ReferenceEquals(now, loneOf) || print != lonePrint)
        {
            lonePacks?.Cancel();
            (lonePrint, loneOf, lonePack, lonePacks, loneSent, LoneNote, loneSince) = (print, now, null, null, null, string.Empty, Time());
        }

        if (now != null && Time() - loneSince >= LoneStays && lonePack == null && loneSent == null && LoneNote.Length == 0 && library is { } from && me.Race != 0)
        {
            var (race, chosen) = (me.Race, now);
            var calls = lonePacks = new CancellationTokenSource();
            lonePack = Task.Run(() => (AnimCast.PackLone(from, chosen, race, BodyOf, out var why, calls.Token), why), calls.Token);
        }

        if (lonePack is { IsCompleted: true } packed)
        {
            lonePack = null;
            (loneSent, var not) = packed.IsCompletedSuccessfully ? packed.Result : (null, packed.Exception != null ? Kind(packed.Exception) : "it was called off");
            LoneNote = loneSent != null ? pairs.AnySeesOf(loneSent.Adult) ? "Your pairs near you see it." : OnlyYou : not == AnimTogether.TooLong ? "Too long to show your pairs." : "Your pairs cannot see this one.";
            FileLog.Write(loneSent != null ? $"animations: {Called(now!)} goes to the pairs near you ({loneSent.Bytes.Length} bytes in {loneSent.Boxes})" : $"animations: {Called(now!)} is not shown to pairs: {not}");
        }

        lock (deformer.Gate)
        {
            // Held still in group pose it is where it is, on this screen alone; on the pairs' it goes on.
            var held = Plugin.ClientState.IsGPosing && deformer.Find(deformer.LocalName) is { GameTime: <= 0f };
            // With a pair each of the two shows their own pairs that they are in it, and those who hear it of both see it (AnimService.Watched).
            var two = now == null && duo is { Plays: true } on && layer.Plays && pairs.AnySeesWith(on.With.Pair) ? on.Duet : null;
            object? shares = two != null ? two.Parcel : now != null ? loneSent : null;
            pairs.MayWalk = Config.AnimWalks;
            if (!held || !ReferenceEquals(shares, loneShared))
            {
                if (two != null)
                {
                    // Held at the end of a last thrust this screen is not where the clock of the two is: whoever watches hears that clock, which goes on evenly, and holds the two by the round.
                    // The same while it stands still outside, or comes back to its pace from there.
                    var (at, goes) = (layer.Thrusts || layer.PausedOrStarts) && Pairs is { } both ? (both.Beat.Where(Time()), both.Beat.Speed) : (layer.Soon, layer.Speed);
                    pairs.PlaysWith(two.Pal.Identity, two.Number, two.Parcel, two.Mine == 1, two.AtMine, layer.Apart.Kept, at, goes, layer.Apart.Host);
                }
                else
                {
                    pairs.Plays(shares as LoneParcel, layer.Soon, layer.Speed);
                }
            }

            if (two != null && !ReferenceEquals(shares, loneShared))
                FileLog.Write($"animations: the pairs near you who are paired with both of you see it too ({two.Parcel.Bytes.Length} bytes in {two.Parcel.Boxes})");
            loneShared = shares;
        }
    }

    private object? loneShared;

    // ---- those of pairs ----

    /// <summary> What one pair plays alone, on their body on this screen. </summary>
    private sealed class Lone
    {
        public required LoneHeard Heard;
        public readonly AnimLayer Layer = new();
        public readonly AnimSounds Sounds = new() { Most = 8 };
        public readonly AnimEffects Effects = new();
        public IEffectOut? Out;
        public Task<(FittedMotion? Motion, bool Adult, bool Holds)>? Work;

        /// <summary> The last one that was begun, whatever became of it: there is never more than one at work for one pair, however often they begin another. </summary>
        public Task? Busy;
        public AnimBody? Body;
        public FittedMotion? Fitted;
        public bool Adult, Refused, Began;

        /// <summary> What its layer shows now is for adults, or has sounds and effects out of the user's own mods: another one may be judged by then. </summary>
        public bool ShowsAdult, ShowsMods;

        /// <summary> Another one. The same one begun again was judged and fitted already. </summary>
        public void Hears(LoneHeard heard)
        {
            if (!ReferenceEquals(Heard.Parcel, heard.Parcel))
                (Work, Fitted, Adult, Refused) = (null, null, false, false);
            (Heard, Began, OverAt) = (heard, false, 0);
        }
        public string Name = string.Empty;
        public long OverAt;
    }

    /// <summary> What this pair plays may be for adults, as far as the user and the two of them go. </summary>
    private bool Grown(Lone lone) => Config.AdultContent && !lone.Heard.Everyday;

    private readonly Dictionary<string, Lone> lones = new(StringComparer.Ordinal);
    private EffectShare? effectShare;
    private IEffectOut? ownEffects;

    /// <summary> How long one that is over keeps its place, for the way back, in milliseconds. </summary>
    private const long LoneLeaves = 1500;

    private void ShowLones(ILonePairs pairs, long now, float dt)
    {
        foreach (var heard in pairs.Heard)
        {
            if (lones.TryGetValue(heard.Pal.Identity, out var was) && was.OverAt == 0)
            {
                if (was.Heard.Number == heard.Number && was.Heard.Parcel.Mark == heard.Parcel.Mark)
                {
                    was.Heard = heard;
                    continue;
                }

                // Another one: from how they are shown now they go over into it.
                was.Hears(heard);
                continue;
            }

            if (was != null)
                was.Hears(heard);
            else
                lones[heard.Pal.Identity] = new Lone { Heard = heard };
        }

        if (lones.Count == 0)
            return;

        List<string>? gone = null;
        foreach (var (identity, lone) in lones)
        {
            var on = false;
            foreach (var heard in pairs.Heard)
                on |= heard.Pal.Identity == identity;
            if (!Goes(lone, on, now, dt))
                (gone ??= []).Add(identity);
        }

        foreach (var identity in gone ?? [])
            LetGo(identity);
    }

    /// <summary> One pair's, for one frame. False once nothing of it is left. </summary>
    private bool Goes(Lone lone, bool on, long now, float dt)
    {
        var layer = lone.Layer;
        lock (deformer.Gate)
        {
            var them = MemberOf(lone.Heard.Pal);
            if (them != null && lone.Name != them.Name)
            {
                layer.Drop();
                (lone.Name, lone.Body, lone.Fitted, lone.Work, lone.Began) = (them.Name, null, null, null, false);
            }

            // Not with Entwine off, nor without a body that takes part, nor on one that walks or that something else moves; and what is for adults only with adult content on, at any moment.
            var may = on && Config.Works && lone.OverAt == 0 && them is { Present: true } && (!them.Walks || lone.Heard.MayWalk) && AnimLayer.TakesPart(them.Runtime) && !lone.Refused && !IsHeld(them) && !InDuoWith(lone.Heard.Pal.Identity)
                      && !((lone.Adult || lone.ShowsAdult) && !Grown(lone));
            if (!may)
            {
                if (them == null || !AnimLayer.TakesPart(them.Runtime) || (lone.Adult || lone.ShowsAdult) && !Grown(lone) || InDuoWith(lone.Heard.Pal.Identity))
                {
                    layer.Drop();
                    lone.ShowsAdult = lone.ShowsMods = false;
                }
                else
                    layer.Stop();
                lone.Began = false;
                if (!on && lone.OverAt == 0)
                    lone.OverAt = now;
            }
            else if (!lone.Began)
            {
                Begins(lone, them!, now, dt);
            }
            else if (layer.Another)
            {
                // Drawn anew as another body: made to measure for that one, from where it is.
                (lone.Body, lone.Fitted, lone.Work, lone.Began) = (null, null, null, false);
            }

            if (lone.Began)
            {
                var beat = lone.Heard.Beat;
                layer.Shared = beat.Where(now) < 0.0 ? MathF.Max(0f, 1f + beat.Catch(layer.Soon, now)) : MathF.Max(0f, beat.Speed + beat.Catch(layer.Soon, now, layer.Round));
            }
        }

        lone.Effects.Tick(layer, deformer.Gate, lone.Out ??= effectShare?.Take(), Grown(lone), dt, Config.AnimEffects);
        lone.Sounds.Tick(layer, deformer.Gate, SoundOut, !Config.AnimSounds || lone.ShowsMods && !Grown(lone), dt, lone.Effects);
        return lone.OverAt == 0 || now - lone.OverAt < LoneLeaves;
    }

    private bool InDuoWith(string identity) => (coming ?? duo) is { } two && two.With.Pair == identity;

    /// <summary> Sees how they are made, judges and fits it on a worker, and begins it where they have it. With the gate held. </summary>
    private void Begins(Lone lone, SceneMember them, long now, float dt)
    {
        var layer = lone.Layer;
        if (lone.Body == null)
        {
            if (!layer.Asks)
                layer.Ask(them.Name);
            if (layer.TakeSeen() is not [{ } seen])
                return;
            lone.Body = seen;
        }

        if (lone is { Fitted: null, Work: null } && lone.Busy is not { IsCompleted: false })
        {
            var (parcel, body, from, mods) = (lone.Heard.Parcel, lone.Body.Value, Cues(), Grown(lone));
            KnowBodies(parcel.Movement.Model);
            lone.Busy = lone.Work = Task.Run(() => LoneOpen(parcel, body, from, mods));
        }

        if (lone.Work is { IsCompleted: true } done)
        {
            lone.Work = null;
            var (motion, adult, holds) = done.IsCompletedSuccessfully ? done.Result : (null, true, false);
            (lone.Fitted, lone.Adult, lone.Refused) = (motion, adult, motion == null || !holds);
            if (lone.Refused || adult && !Grown(lone))
            {
                FileLog.Write($"animations: what {them.Name}, a pair, plays alone is not shown: {(lone.Refused ? "it cannot be laid on their body" : "it is for adults, and that is off here or with them")}");
                return;
            }

            if (Config.AnimSounds)
            {
                lone.Heard.Parcel.Movement.ReadAhead();
                lone.Heard.Parcel.Into?.ReadAhead();
            }
        }

        var where = lone.Heard.Beat.Where(now);
        if (lone.Fitted is not { } cast || where < -LeadOf(lone.Heard.Parcel) || ShownElsewhere([them.Name], layer))
            return;

        layer.Begin([cast], [them.Name], [lone.Body.Value], at: where - dt);
        (lone.Began, lone.ShowsAdult, lone.ShowsMods) = (true, lone.Adult, lone.Heard.Parcel is { Movement.OfMods: true } or { Into.OfMods: true });
        FileLog.Write(FormattableString.Invariant($"animations: {them.Name}, a pair, plays {(lone.Adult ? "one for adults" : "an everyday one")} alone, and it is {where:F1} s in"));
    }

    private static float LeadOf(LoneParcel parcel) => parcel.Into?.Duration ?? 0f;

    private (FittedMotion? Motion, bool Adult, bool Holds) LoneOpen(LoneParcel parcel, AnimBody body, AnimLibrary? from, bool mods)
    {
        if (!body.TakesPart)
            return (null, true, false);

        var (adult, holds) = LoneJudge.Look(parcel, BodyOf);
        if (!holds || BodyOf(parcel.Movement.Model) is not { } made)
            return (null, adult, false);

        foreach (var motion in new[] { parcel.Movement, parcel.Into })
        {
            if (motion is { Sent: not null })
                from?.Equip(motion, null, mods, adult);
        }

        var role = new AnimRole(parcel.Movement, made, body.Bones, body.Size, !adult) { Lead = parcel.Into != null ? (parcel.Into, made) : null };
        return (FittedMotion.For([role]) is [{ } fitted] ? fitted : null, adult, true);
    }

    private void LetGo(string identity)
    {
        if (!lones.Remove(identity, out var lone))
            return;

        lock (deformer.Gate)
        {
            lone.Layer.Drop();
            deformer.Others.Remove(lone.Layer);
        }

        lone.Effects.Tick(lone.Layer, deformer.Gate, lone.Out, false, 0f);
        lone.Sounds.Tick(lone.Layer, deformer.Gate, SoundOut, true, 0f, lone.Effects);
        if (lone.Out is { } way)
            effectShare?.Drop(way);
    }

    /// <summary> Every frame, for both. </summary>
    private void TickLones(long now, float dt)
    {
        if (Lones is not { } pairs)
            return;

        ShareLone(pairs);
        ShowLones(pairs, now, dt);
        ShowWatched(pairs, now, dt);
        lock (deformer.Gate)
        {
            foreach (var lone in lones.Values)
            {
                if (!deformer.Others.Contains(lone.Layer))
                    deformer.Others.Add(lone.Layer);
            }

            foreach (var one in watched.Values)
            {
                if (!deformer.Others.Contains(one.Layer))
                    deformer.Others.Add(one.Layer);
            }
        }
    }

    /// <summary> The bodies are gone, or Entwine is: all of them end at once. </summary>
    private void LeaveLones()
    {
        foreach (var identity in new List<string>(lones.Keys))
            LetGo(identity);
        foreach (var one in watched.Values)
            LetGo(one);
        watched.Clear();
        lonePacks?.Cancel();
        (loneOf, lonePack, lonePacks, loneSent, loneShared, LoneNote) = (null, null, null, null, null, string.Empty);
        Lones?.Plays(null, 0.0, 1f);
    }
}
