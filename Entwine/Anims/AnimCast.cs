using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Entwine.Pairing;

namespace Entwine.Anims;

/// <summary> Somebody an animation is opened for. </summary>
/// <param name="Bones"> Their bones as they stand there (<see cref="AnimPose.BonesOf"/>). </param>
/// <param name="Size"> How large they are drawn: the scale of their root. </param>
/// <param name="TakesPart"> False for a body that has no part in animations, however it is known: then there is none for anybody. </param>
internal readonly record struct AnimBody(ClipBody Bones, float Size, bool TakesPart);

/// <summary> Opens an animation for the bodies that are to play it: finds everybody's file, reads the movement out of it and makes it to measure. Everything slow is here, so this is for a
/// worker; what comes of it is given to <see cref="AnimPlay"/> as it is. </summary>
internal static class AnimCast
{
    /// <summary> What each body does, in the order of the bodies; null when it cannot be played, with why in a few words for the log. </summary>
    /// <param name="parts"> Which part of the animation each body plays; the two of a pair change parts with the numbers the other way round. The first body, the user, stays where the
    /// movement has it, and the others come to it. </param>
    /// <param name="bodyOf"> The bones of a body by its model, as the library was given them: whose clip it is says which. Asked from several threads at once. </param>
    public static IReadOnlyList<FittedMotion>? Open(AnimLibrary library, AnimTile tile, IReadOnlyList<AnimBody> bodies, IReadOnlyList<int> parts, Func<int, ClipBody?> bodyOf, out string why)
    {
        why = string.Empty;
        var people = tile.People;
        if (bodies.Count != people || parts.Count != people)
        {
            why = $"it is for {people}, not for {bodies.Count}";
            return null;
        }

        var (races, by) = (new int[people], new int[people]);
        Array.Fill(by, -1);
        for (var b = 0; b < people; b++)
        {
            if (!bodies[b].TakesPart || Bodies.TakesNoPart(bodies[b].Bones.Model))
                why = "a body that has no part in this";
            else if ((uint)parts[b] >= (uint)people || by[parts[b]] >= 0)
                why = "two bodies for one part";
            if (why.Length > 0)
                return null;
            (races[parts[b]], by[parts[b]]) = (bodies[b].Bones.Model, b);
        }

        var choice = library.ChoiceOf(tile, (races[0], people > 1 ? races[1] : 0));
        var (make, files) = library.FilesFor(tile, races, choice);
        var (roles, seen) = (new AnimRole[people], new PreviewClip?[people]);
        // Everybody's at the same time: packing a long movement takes a while.
        var whys = new string[people];
        Parallel.For(0, people, p => whys[p] = files[p] is { } path ? Read(path, p) : $"there is no file for c{races[p]:D4}");
        foreach (var said in whys)
        {
            if (said.Length == 0)
                continue;
            why = said;
            return null;
        }

        var opposite = seen is [{ } one, { } two] ? new PairView([one, two], true).Opposite : null;
        if (FittedMotion.For(roles, opposite, parts[0]) is not { } fitted)
        {
            why = "a body that has no part in this";
            return null;
        }

        var cast = new FittedMotion[people];
        for (var b = 0; b < people; b++)
            cast[b] = fitted[parts[b]];
        return cast;

        string Read(string path, int p) => Load(library, tile, path, bodyOf, (clip, tracks, made) =>
        {
            clip.Effects = library.EffectsOf(path, tile.Adult, clip.Effects, clip, tracks, made, choice);
            clip.Sounds = library.SoundsOf(path, clip.Sounds, choice);
            if (BoneMotion.Make(clip, tracks, made, adult: tile.Adult, longest: BoneMotion.LongestHere) is not { } motion)
                return false;

            // Read aside: the animation does not wait for them.
            foreach (var cue in motion.Sounds)
                cue.Sound = cue.Foot ? null : library.SoundOf(path, cue.Path, choice);

            roles[p] = new AnimRole(motion, made, bodies[by[p]].Bones, bodies[by[p]].Size, !tile.Adult);
            seen[p] = tile.OwnSpots ? PreviewClip.Make(clip, tracks, made) : null;
            return true;
        }) is { Length: > 0 } said ? said : Lead(p);

        // A way in that cannot be read, or shows more than the animation it leads to, is left out: then it begins with the movement itself.
        string Lead(int p)
        {
            if (library.StartOf(make, p, races[p]) is { } path && ReadLead(path, tile.Adult, bodyOf, cue => library.SoundOf(path, cue, choice), (cues, clip, tracks, made) => library.EffectsOf(path, tile.Adult, cues, clip, tracks, made, choice), sounds: cues => library.SoundsOf(path, cues, choice)) is { } lead)
                roles[p] = roles[p] with { Lead = lead };
            return string.Empty;
        }
    }

    /// <summary> Longer than this no way in is waited for, in seconds. </summary>
    private const float LongestLead = 30f;

    private static (BoneMotion Motion, ClipBody MadeOn)? ReadLead(string path, bool adult, Func<int, ClipBody?> bodyOf, Func<string, System.Threading.Tasks.Task<Sound.ModSound?>> soundOf,
        Func<IReadOnlyList<EffectCue>, Clip, IClipTracks, ClipBody, IReadOnlyList<EffectCue>> effects, float longest = LongestLead, float? near = null, Func<IReadOnlyList<SoundCue>, IReadOnlyList<SoundCue>>? sounds = null)
    {
        try
        {
            var bytes = new ClipReader().Load(path);
            var file = ClipFile.Read(bytes);
            var at = Array.FindIndex(file.Pap.Entries, e => e.Face == 0);
            if (at < 0 || !file.Pap.IsHuman || Bodies.TakesNoPart(file.Pap.ModelId) || bodyOf(file.Pap.ModelId) is not { } made)
                return null;

            var clip = file.Of(file.Pap.Entries[at]);
            if (clip.Duration < 0.1f || clip.Duration > longest || ClipTracks.Open(clip, made) is not { } tracks)
                return null;
            tracks.Check();
            if (!adult && ClipFacts.IsLewd(clip, tracks, made))
                return null;

            clip.Faces = ClipFaces.Read(bytes.Span, file.Pap.Timelines, at);
            clip.Sounds = ClipSounds.Read(bytes.Span, file.Pap.Timelines, at);
            clip.Sounds = sounds?.Invoke(clip.Sounds) ?? clip.Sounds;
            clip.Effects = effects(ClipEffects.Read(bytes.Span, file.Pap.Timelines, at), clip, tracks, made);
            if ((near is { } step ? BoneMotion.Make(clip, tracks, made, step, adult, hanging: false) : BoneMotion.Make(clip, tracks, made, adult: adult)) is not { } motion)
                return null;
            foreach (var cue in motion.Sounds)
                cue.Sound = cue.Foot ? null : soundOf(cue.Path);
            return (motion, made);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary> Reads the movement out of a file and gives it on; why not, in a few words for the log, or empty. </summary>
    private static string Load(AnimLibrary library, AnimTile tile, string path, Func<int, ClipBody?> bodyOf, Func<Clip, IClipTracks, ClipBody, bool> take)
    {
        // A file for adults is not named: people pass the log on.
        var name = tile.Adult ? "a file" : Path.GetFileName(path);
        try
        {
            if (OwnAnims.Is(tile))
                return OwnAnims.Open(path, bodyOf) is { } own && take(own.Clip, own, own.Body) ? string.Empty : $"{tile.Name} cannot be made for these bodies";

            var bytes = new ClipReader().Load(path);
            var file = ClipFile.Read(bytes);
            var at = Array.FindIndex(file.Pap.Entries, e => e.Face == 0);
            if (!library.IsSeen(tile, path, bytes.Span, at))
                return $"{name} is another one than was looked at";
            if (at < 0 || bodyOf(file.Pap.ModelId) is not { } made)
                return $"{name} is for a body that is not known";

            var clip = file.Of(file.Pap.Entries[at]);
            clip.Faces = ClipFaces.Read(bytes.Span, file.Pap.Timelines, at);
            clip.Sounds = ClipSounds.Read(bytes.Span, file.Pap.Timelines, at);
            clip.Effects = ClipEffects.Read(bytes.Span, file.Pap.Timelines, at);
            var tracks = ClipTracks.Open(clip, made);
            tracks?.Check();
            return tracks == null || !take(clip, tracks, made) ? $"{name} moves no whole body, or lasts too long" : string.Empty;
        }
        catch (InvalidDataException e)
        {
            return $"{name}: {e.Message}";
        }
    }

    // ---- for pairs ----

    /// <summary> How fine a movement for one is tried, in metres, the finest first: it has all the room, so mostly the first does. </summary>
    private static readonly float[] LoneNears = [0.001f, 0.002f, 0.004f, 0.008f];

    /// <summary> An animation for one as the pairs near the user get it; null when it cannot be sent, with why in a few words for the log. For a worker. </summary>
    public static LoneParcel? PackLone(AnimLibrary library, AnimTile tile, int race, Func<int, ClipBody?> bodyOf, out string why, CancellationToken cancel = default)
    {
        var choice = library.ChoiceOf(tile, (race, 0));
        var (make, files) = library.FilesFor(tile, [race], choice);
        if (files is not [{ } path])
        {
            why = "there is no file for this body";
            return null;
        }

        (Clip Clip, IClipTracks Tracks, ClipBody Made) read = default;
        why = Load(library, tile, path, bodyOf, (clip, tracks, made) =>
        {
            clip.Effects = library.EffectsOf(path, tile.Adult, clip.Effects, clip, tracks, made, choice);
            clip.Sounds = library.SoundsOf(path, clip.Sounds, choice);
            read = (clip, tracks, made);
            return clip.Duration <= LoneParcel.Longest;
        });
        if (why.Length > 0)
            return null;

        try
        {
            var into = library.StartOf(make, 0, race) is { } start
                && ReadLead(start, tile.Adult, bodyOf, _ => null!, (cues, clip, tracks, on) => library.EffectsOf(start, tile.Adult, cues, clip, tracks, on, choice), AnimParcel.LongestLead, WayInNear, cues => library.SoundsOf(start, cues, choice)) is { } way
                && way.Motion.Model == read.Made.Model ? way.Motion : null;
            foreach (var near in LoneNears)
            {
                foreach (var hanging in new[] { true, false })
                {
                    cancel.ThrowIfCancellationRequested();
                    if (BoneMotion.Make(read.Clip, read.Tracks, read.Made, near, tile.Adult, hanging, LoneParcel.Longest) is not { } motion)
                    {
                        why = "a movement that moves no whole body, or lasts too long";
                        return null;
                    }

                    // Whether the way in belongs to it is only looked at once.
                    if (into != null && FittedMotion.For([new AnimRole(motion, read.Made, read.Made) { Lead = (into, read.Made) }]) is not [{ Lead: not null }])
                        into = null;
                    if (LoneParcel.Make(tile.Adult, motion, into, library.InGame, out var size) is { } parcel)
                        return parcel;

                    // Far too large: a step finer than it needs is not tried first with the tail and then without.
                    if (size > 2 * LoneParcel.MostBytes)
                        break;
                }
            }

            why = AnimTogether.TooLong;
            return null;
        }
        catch (Exception e) when (e.GetBaseException() is InvalidDataException wrong)
        {
            why = wrong.Message;
            return null;
        }
    }

    // ---- for a pair ----

    /// <summary> How far off a joint may be in what is sent, in metres, the finest first. </summary>
    private static readonly float[] Nears = [0.0007f, 0.0008f, 0.001f, 0.0012f, 0.0015f, 0.0018f, 0.002f, 0.0025f, 0.003f, 0.0037f, 0.0045f, 0.0051f, 0.0058f, 0.0065f, 0.0072f, 0.008f];

    /// <summary> And how far for the tail and the skirt to go along: what is coarser than this without them is as it is with them left out, and rather that than hands that hover. </summary>
    private static readonly int CoarsestHanging = Array.IndexOf(Nears, 0.003f);

    /// <summary> And in what is sent of a way in: it is seen once, and in passing. </summary>
    private const float WayInNear = 0.003f;

    /// <summary> And what comes with those takes no more than this, in bytes, or they stay here. </summary>
    private const int MostWithThem = 160;

    /// <summary> An animation as it is sent to a pair: both movements, as near as they go into what may be sent, with the tail and the skirt where there is room for them. Null when it cannot be, with why
    /// in a few words for the log, which is <see cref="AnimTogether.TooLong"/> where it is only that. </summary>
    /// <param name="races"> The bodies the two parts are played by, in the order of the parts. </param>
    /// <param name="mine"> Which part the user, who asks, plays. </param>
    /// <param name="cancel"> Nobody waits for it any more. Looked at between the tries. </param>
    public static AnimParcel? Pack(AnimLibrary library, AnimTile tile, int[] races, int mine, Func<int, ClipBody?> bodyOf, out string why, CancellationToken cancel = default)
    {
        var choice = library.ChoiceOf(tile, (races[0], races[1]));
        var (make, files) = library.FilesFor(tile, races, choice);
        var (read, seen, whys) = (new (Clip Clip, IClipTracks Tracks, ClipBody Made)[2], new PreviewClip?[2], new string[2]);
        if (files is not [not null, not null])
        {
            why = "there are no files for these two bodies";
            return null;
        }

        Parallel.For(0, 2, p => whys[p] = Load(library, tile, files[p]!, bodyOf, (clip, tracks, made) =>
        {
            clip.Effects = library.EffectsOf(files[p]!, tile.Adult, clip.Effects, clip, tracks, made, choice);
            clip.Sounds = library.SoundsOf(files[p]!, clip.Sounds, choice);
            read[p] = (clip, tracks, made);
            seen[p] = tile.OwnSpots ? PreviewClip.Make(clip, tracks, made) : null;
            return true;
        }));
        why = whys[0].Length > 0 ? whys[0] : whys[1];
        if (why.Length > 0)
            return null;

        // What is only played here may go on for longer than what is sent.
        if (MathF.Max(read[0].Clip.Duration, read[1].Clip.Duration) > BoneMotion.LongestSeconds)
        {
            why = AnimTogether.TooLong;
            return null;
        }

        var opposite = seen is [{ } one, { } two] ? new PairView([one, two], true).Opposite : null;
        var opening = AnimParts.OpeningOf(tile.Anim, make);
        var firstGives = tile.Anim.Parts[0].Side != PartSide.Takes;
        BoneMotion?[] into = [null, null];
        Func<string, bool>? names = library.InGame;
        var said = string.Empty;
        try
        {
            // First the movements, as fine as they go in; what comes with them goes before not being sent at all.
            var whole = Best(out var step, out var hung);
            if (whole == null && said == AnimTogether.TooLong)
            {
                names = null;
                whole = Best(out step, out hung);
            }

            why = whole == null ? said : string.Empty;
            return whole != null && names != null ? WithWaysIn(whole, step, hung) : whole;
        }
        catch (Exception e) when (e.GetBaseException() is InvalidDataException wrong)
        {
            why = wrong.Message;
            return null;
        }

        // The ways in, where there is room for them, or some is made by a movement that is a little less fine, and where they show no more than the movements do.
        AnimParcel WithWaysIn(AnimParcel whole, int step, bool hung)
        {
            Parallel.For(0, 2, p =>
            {
                if (library.StartOf(make, p, races[p]) is { } path && ReadLead(path, tile.Adult, bodyOf, _ => null!, (cues, clip, tracks, on) => library.EffectsOf(path, tile.Adult, cues, clip, tracks, on, choice), AnimParcel.LongestLead, WayInNear, cues => library.SoundsOf(path, cues, choice)) is { } way
                    && way.Motion.Model == read[p].Made.Model && way.Motion.Shifts() is { Hips: <= AnimParcel.MostHips, Other: <= AnimParcel.MostOther }
                    && FittedMotion.For([new AnimRole(p == 0 ? whole.First : whole.Second, read[p].Made, read[p].Made) { Lead = way }]) is [{ Lead: not null }])
                    into[p] = way.Motion;
            });
            if (into is [null, null])
                return whole;

            var takes = into.Sum(way => way?.Write().Length ?? 0) + MostWithThem;
            if (whole.Bytes.Length + takes > AnimParcel.MostBytes)
            {
                // The size goes about as a power of the step: the step that would do, and only that one is tried.
                var enough = Nears[step] * MathF.Pow((float)whole.Bytes.Length / Math.Max(AnimParcel.MostBytes - takes, 1), 1.6f);
                step = Math.Max(Array.FindIndex(Nears, near => near >= enough), step + 1);
                if (enough > Nears[CoarsestHanging] || step > CoarsestHanging)
                    return whole;
            }

            return Try(step, hung).Parcel is { } all && !ShowsMore(all) ? all : whole;
        }

        // The other screen looks at them too, and would take an everyday one for something else.
        bool ShowsMore(AnimParcel parcel)
        {
            var (one, two) = (new AnimBody(read[0].Made, 1f, true), new AnimBody(read[1].Made, 1f, true));
            return !tile.Adult && parcel.Leading is { } leads && AnimTogether.Look(leads, one, two, bodyOf) is not { Adult: false, Holds: true };
        }

        AnimParcel? Best(out int step, out bool hung)
        {
            (step, hung) = (0, true);

            // Most go in as fine as can be, all of them. Of the others the coarsest is next: one that is too long even then is so after two tries, and each goes through both movements.
            var (finest, best) = Try(0, true);
            if (finest == 0)
                said = "a movement that moves no whole body, or lasts too long";
            if (finest == 0 || best != null)
                return best;
            var (coarsest, found) = Try(Nears.Length - 1, false);
            if (found == null)
            {
                said = AnimTogether.TooLong;
                return null;
            }

            // Then the finest that goes in, with the tail and the skirt when they do at their coarsest. How large it is at the two ends says where to look, for the size goes about as a power of the step.
            var (low, high, hanging) = (-1, Nears.Length - 1, false);
            if (Size(Nears[CoarsestHanging]) < 1.15 * AnimParcel.MostBytes && Try(CoarsestHanging, true) is (var size, { } all))
                (found, coarsest, low, high, hanging) = (all, size, 0, CoarsestHanging, true);
            while (high - low > 1)
            {
                var near = Math.Clamp(Array.FindIndex(Nears, n => Size(n) <= AnimParcel.MostBytes), low + 1, high - 1);
                var (much, made) = Try(near, hanging);
                if (made != null)
                    (found, coarsest, high) = (made, much, near);
                else
                    (finest, low) = (much, near);
            }

            (step, hung) = (high, hanging);
            return found;

            double Size(float near)
            {
                var (from, to) = (Math.Log(Nears[Math.Max(low, 0)]), Math.Log(Nears[high]));
                return Math.Exp(double.Lerp(Math.Log(finest), Math.Log(coarsest), (Math.Log(near) - from) / (to - from)));
            }
        }

        // With how many bytes that takes, 0 when there is no such movement at all. Without the tail and the skirt the one is as it is at rest and the other goes with the legs.
        (int Size, AnimParcel? Parcel) Try(int near, bool hanging)
        {
            cancel.ThrowIfCancellationRequested();
            var motions = new BoneMotion?[2];
            Parallel.For(0, 2, p => motions[p] = BoneMotion.Make(read[p].Clip, read[p].Tracks, read[p].Made, Nears[near], tile.Adult, hanging));
            if (motions is not [{ } first, { } second])
                return (0, null);

            var parcel = AnimParcel.Make(tile.Anim.Title, tile.Adult, opening, firstGives, opposite, mine, first, second, out var size, unsaid: tile.Adult && !AnimParts.NamesSay(tile),
                into[0], into[1], names);
            return (size, parcel);
        }
    }
}
