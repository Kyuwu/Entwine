using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Entwine.Anims;

/// <summary> The part of the list that is for one person. It is looked for when those for two are already there to be seen, and changes nothing about them. </summary>
internal sealed partial class AnimLibrary
{
    /// <summary> Metres a joint: a clip as near to the game's own is that one, with other ears or a sound. </summary>
    private const float Own = 0.02f;

    /// <summary> Reads a file of the game by its path, for telling a clip that is only the game's own once more; null for one that is not there. Without it those are in the list too. </summary>
    internal Func<string, byte[]?>? GameFile { get; init; }

    /// <summary> Those for one, as the last look found them. </summary>
    private IReadOnlyList<AnimTile> solos = [];

    private List<AnimTile> Alone(List<ModFiles> read, IReadOnlyList<AnimTile> two, Sight sight, ParallelOptions options, ConcurrentQueue<string> notes)
    {
        var taken = new HashSet<string>(two.SelectMany(t => t.Anim.Variants).SelectMany(v => v.Parts).SelectMany(p => p.Files.Values.Select(f => PathOf(p, f))), StringComparer.OrdinalIgnoreCase);
        var halves = taken.Select(p => sight.Files.GetValueOrDefault(p)).OfType<ClipFacts>().Where(f => f.Why == null).DistinctBy(f => f.Key).ToLookup(f => (f.Model, Seconds: (int)MathF.Round(f.Seconds * 10f)));
        var found = Finder.Alone(read, (mod, file) => taken.Contains(Path.Combine(mods, mod, file)), stop.Token, notes.Enqueue);
        var seen = new Solos.Seen?[found.Count];
        var half = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
        var own = new ConcurrentDictionary<string, ClipShape?>(StringComparer.Ordinal);
        Parallel.For(0, found.Count, options, Reader, (i, _, reader) =>
        {
            try
            {
                seen[i] = SeenAlone(found[i], sight, reader, own);

                // The same clip is in one for two of any mod: then all of that option is for them.
                if (seen[i] is { } one && Enumerable.Range(-1, 3).SelectMany(d => halves[(one.Clip.Model, (int)MathF.Round(one.Clip.Seconds * 10f) + d)]).Any(h => Makes.Same(h, one.Clip)))
                    half[one.Lone.Option] = 0;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                sight.Missed = true;
                notes.Enqueue($"one for one person is left out ({e.GetType().Name} in {e.TargetSite?.Name})");
            }

            return reader;
        }, readers.Add);

        return Solos.Of([.. seen.OfType<Solos.Seen>().Where(s => !half.ContainsKey(s.Lone.Option))], [.. two.Select(t => Words.Squeeze(t.Name))], stop.Token.ThrowIfCancellationRequested);
    }

    /// <summary> A find with what its clips say, or null for one with nothing to see, for somebody who is not there, or too long to be played. </summary>
    private Solos.Seen? SeenAlone(Finder.Lone lone, Sight sight, ClipReader reader, ConcurrentDictionary<string, ClipShape?> own)
    {
        var part = lone.Part;
        var there = part.Files.Where(f => Facts(PathOf(part, f.Value), sight, reader) is { Why: null }).ToDictionary();
        if (there.Count == 0)
            return null;

        part = part with { Files = there.Count == part.Files.Count ? part.Files : there };
        part = part with { Shown = Shown(part, 0) };
        var path = PathOf(part, part.Shown!);
        var clip = sight.Files[path]!;
        var ends = !part.Emote.Loops;
        if (clip.Seconds > BoneMotion.LongestHere || Signs(clip, path, ends, reader) is not { } signs || ends && (signs & LoneSigns.Round) == 0 || (signs & LoneSigns.Away) != 0)
            return null;

        // On a chair or in a bed the hips are off the spot, and so they are on the emote for leaning on something. Who does something alone does it where the mod wants it.
        var place = part.Emote.Place is AnimPlace.Chair or AnimPlace.Bed;
        if (!place && (signs & LoneSigns.Hangs) != 0 || !place && !lone.Told && (signs & LoneSigns.Aside) != 0 && part.Emote.Key != "emote/loop_emot23_loop" || IsTheGames(clip, part.Emote, own))
            return null;

        // The clip can only make it stricter: a name that is an everyday one, and hands that are not.
        var anim = Settle.Adults(lone.Anim with { Variants = [lone.Anim.Variants[0] with { Parts = [part] }] }, [.. there.Values.Select(f => sight.Files[PathOf(part, f)]!)]);
        if (!anim.Adult && (signs & LoneSigns.Grown) != 0)
            anim = anim with { Adult = true, AdultWhy = "its pose, or where its hands are, can be that of one for adults" };
        return new Solos.Seen(lone with { Anim = anim }, clip, signs);
    }

    /// <summary> What a clip shows, from what is kept or else from its preview. Null when that cannot be had. </summary>
    private LoneSigns? Signs(ClipFacts clip, string path, bool ends, ClipReader reader)
    {
        if (index.FindAlone(clip, ends) is { } known)
            return known;
        if (previews.Find(clip.Key) is not { } preview)
            return null;

        var signs = LoneLook.Of(preview).Signs | (ends && LoneLook.GoesRound(reader, path, bodyOf) ? LoneSigns.Round : LoneSigns.None);
        index.KeepAlone(clip, ends, signs);
        return signs;
    }

    /// <summary> The game's own ways of standing, sitting and lying about, by the names of their files; the last one plays dead. </summary>
    private static readonly string[] Still =
    [
        "emote/pose01_loop", "emote/pose02_loop", "emote/pose03_loop", "emote/pose04_loop", "emote/pose05_loop", "emote/pose06_loop", "emote/jmn", "emote/j_pose01_loop", "emote/j_pose02_loop", "emote/j_pose03_loop",
        "emote/sit", "emote/s_pose01_loop", "emote/s_pose02_loop", "emote/s_pose03_loop", "emote/s_pose04_loop", "emote/bed_liedown_loop", "emote/l_pose01_loop", "emote/l_pose02_loop", "emote/loop_emot07_loop",
    ];

    /// <summary> True for a clip that is the game's own once more: of the emote it stands in for, or a way of standing about. There is nothing to see in it that the game does not have. </summary>
    private bool IsTheGames(ClipFacts clip, EmoteId emote, ConcurrentDictionary<string, ClipShape?> own)
        => GameFile != null && clip.Shape is { } shape && Still.Prepend(emote.Key).Any(name => own.GetOrAdd($"chara/human/c{clip.Model:D4}/animation/a0001/bt_common/{name}.pap", ShapeOf) is { } known && known.Near(shape, Own));

    private ClipShape? ShapeOf(string game)
    {
        try
        {
            if (GameFile!(game) is not { } bytes)
                return null;
            var file = ClipFile.Read(bytes);
            var at = Array.FindIndex(file.Pap.Entries, e => e.Face == 0);
            if (at < 0)
                return null;
            var clip = file.Of(file.Pap.Entries[at]);
            return bodyOf(file.Pap.ModelId) is { } body && ClipTracks.Open(clip, body) is { } tracks ? ClipShape.Of(clip, tracks, body) : null;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Whatever is the matter with a file of the game: it says nothing about the mods, and at the worst one of the game's own is in the list too.
            return null;
        }
    }
}
