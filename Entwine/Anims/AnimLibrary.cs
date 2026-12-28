using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Anims;

/// <summary>
/// One tile of the tab: an animation for two or more, or for one, and the clips its preview is drawn from, one for each person. Of two the first is who gives, as far as that is known
/// (<see cref="AnimPart.SideSure"/>). <paramref name="OwnSpots"/>: they are made to stand on a spot each, one opposite the other, and not on the same one as all others.
/// </summary>
internal sealed record AnimTile(FoundAnim Anim, IReadOnlyList<ClipFacts> Clips, bool OwnSpots)
{
    public string Id => Anim.Id;
    public string Name => Anim.Name;
    public bool Adult => Anim.Adult;
    public float Sure => Anim.Sure;
    public int People => Anim.People;

    /// <summary> For one person. </summary>
    public bool Solo => People == 1;

    /// <summary> How its people are: which folder of the tab it is in, and what that can be narrowed to with it still there. </summary>
    public AnimKind Kind { get; init; }

    /// <summary> Every file that was looked at for the list it is in, by its place, with what was seen: nothing else is ever given to anybody. </summary>
    public IReadOnlyDictionary<string, ClipFacts?> Files { get; init; } = new Dictionary<string, ClipFacts?>();

    /// <summary> True for a heart that was given to this animation, also when it was found in another mod then. </summary>
    public bool Is(string id) => Anim.Id == id || Anim.SameIds.Contains(id);
}

/// <summary>
/// The animations for two and more in the player's mods, and those for one, as the tab shows them. <see cref="Refresh"/> looks for them in the background and <see cref="Tiles"/> is the list, whole or
/// not there yet; those for one come a moment after the others. Every animation file is opened once: what it shows is kept on disk, and nothing at all is done while no mod and no skeleton changed.
/// <para> Reads the mods and writes only into its own folder. The game's thread may ask it anything at any time. </para>
/// </summary>
internal sealed partial class AnimLibrary : IDisposable
{
    /// <summary> Previews that stay in memory, some screens full; and what is said about one look at the mods. </summary>
    private const int MostShown = 96, MostNotes = 100;

    /// <summary> Milliseconds after which a preview is on no screen any more. </summary>
    private const int Gone = 1000;

    private readonly string mods;
    private readonly Func<int, ClipBody?> bodyOf;
    private readonly PreviewCache previews;
    private readonly AnimIndex index;
    private readonly CancellationTokenSource stop = new();
    private readonly Lock gate = new();
    private Task work = Task.CompletedTask;
    private bool again, whole, loaded;
    private ulong looked;
    private volatile Sight? last;
    private volatile IReadOnlyList<AnimTile> tiles = [];
    private volatile bool ready, complete, away;
    private int done, total, opened;

    /// <summary> <paramref name="mods"/> is Penumbra's folder, <paramref name="cache"/> one of Entwine's own. <paramref name="bodyOf"/> gives the bones of a body by its model, best those of
    /// the skeleton the player has, for the game's own lacks what many animations move; it is asked from several threads at once. </summary>
    public AnimLibrary(string mods, string cache, Func<int, ClipBody?> bodyOf)
    {
        (this.mods, this.bodyOf) = (mods, bodyOf);
        sounds = new ModSounds(mods, path => GameFile?.Invoke(path));
        effects = new ModEffects(mods, Path.Combine(cache, "effects"), path => GameFile?.Invoke(path));
        ModEffects.Clear(Path.Combine(cache, "effects"));
        previews = new PreviewCache(Path.Combine(cache, "previews"));
        index = new AnimIndex(Path.Combine(cache, "animations.index"));
    }

    private readonly ModSounds sounds;
    private readonly ModEffects effects;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, AttachPoints> places = new();

    private AttachPoints PlacesOf(int model) => places.GetOrAdd(model, one => GameFile?.Invoke(AttachPoints.FileOf(one)) is { } list ? AttachPoints.Read(list) : AttachPoints.None);

    /// <summary> The game itself has this file, whatever a mod has in its place. </summary>
    public bool InGame(string path) => GameFile?.Invoke(path) != null;

    /// <summary> Looks for the sounds and effects that came with a movement by name. Whoever chose the animation has it in a file of their own, <paramref name="own"/>, and that one's mod goes first.
    /// Without <paramref name="mods"/> only the game's own are: a pair could name anything there is in the user's mods. </summary>
    public void Equip(BoneMotion motion, string? own, bool mods, bool adult)
    {
        if (motion.Sent is not { } sent)
            return;

        var inside = own != null ? Path.GetRelativePath(this.mods, own).Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], 2) : [];
        var (mod, file) = (inside.Length > 0 ? inside[0] : string.Empty, inside.Length > 1 ? inside[1] : string.Empty);
        var (found, named) = (new List<SoundCue>(), sounds.Sent(mod, mods));
        foreach (var one in sent.Sounds)
            found.Add(one.Foot ? new SoundCue(one.At, string.Empty, 0, false) { Foot = true } : new SoundCue(one.At, one.Name.Path, one.Index, one.Endless) { Later = named(one.Name) });

        var shows = new List<EffectCue>();
        var points = sent.Effects.Count > 0 ? PlacesOf(motion.Model).With(sent.Held) : AttachPoints.None;
        foreach (var one in sent.Effects)
        {
            shows.Add(new EffectCue(one.At, one.Name.Path, one.Seconds, one.Point, one.Off, one.Turn, one.Size)
            {
                Places = points, Unseen = !adult, Rest = MathF.Max(motion.Duration - one.At, 0.1f), Voice = sound => mods ? sounds.Get(mod, sound) : sounds.OfGame(sound), Effect = effects.Named(mod, file, one.Name, mods),
            });
        }

        motion.Found(found, shows, mods);
    }

    /// <summary> The effects an animation file asks for, each being read aside, with where they go on the body. </summary>
    public IReadOnlyList<EffectCue> EffectsOf(string file, bool adult, IReadOnlyList<EffectCue> cues, Clip clip, IClipTracks tracks, ClipBody made, TileChoice? choice = null)
    {
        var (mod, inside) = Inside(file);
        if (choice != null)
            cues = [.. cues.Where(cue => Of(choice, mod, cue.Path).From != CueFrom.Off || InGame(cue.Path))];
        if (cues.Count == 0)
            return cues;

        var points = PlacesOf(made.Model).For(clip, tracks, made);
        var picked = choice != null && string.Equals(choice.Mod, mod, StringComparison.OrdinalIgnoreCase) ? choice : null;
        foreach (var cue in cues)
        {
            (cue.Places, cue.Unseen, cue.Rest, cue.Voice, cue.Effect) = (points, !adult, MathF.Max(clip.Duration - cue.At, 0.1f), sound => SoundOf(file, sound, choice), effects.Get(mod, inside, cue.Path, picked));
            cue.Exactly = picked?.Exactly(cue.Path);
        }

        return cues;
    }

    /// <summary> A sound that an animation file asks for, read aside. </summary>
    public System.Threading.Tasks.Task<Sound.ModSound?> SoundOf(string file, string path, TileChoice? choice = null)
    {
        var mod = Inside(file).Mod;
        return Of(choice, mod, path) switch
        {
            (CueFrom.File, var picked) => sounds.Of(mod, picked),
            (CueFrom.Off, _) => sounds.OfGame(path),
            _ => sounds.Get(mod, path),
        };
    }

    /// <summary> The tiles by name, those for one behind the others; the same list until there is another one. </summary>
    public IReadOnlyList<AnimTile> Tiles => tiles;

    /// <summary> False until the mods were looked through for the first time, and how far that is (0 to 1): for two, as those for one keep nobody waiting. </summary>
    public bool Ready => ready;

    /// <summary> And those for one were looked for as well: only then it is known that there are none. </summary>
    public bool Complete => complete;
    public float Progress => ready ? 1f : total == 0 ? 0f : Math.Min(1f, (float)Volatile.Read(ref done) / total);

    /// <summary> The mods' folder is not there right now, as on a drive that is away. The list stays as it was, and so does what is kept. </summary>
    public bool Away => away;

    /// <summary> What went wrong the last time, for the log; null when nothing did. </summary>
    public Exception? Failed { get; private set; }

    /// <summary> What was left out the last time and why, for the log: mods and animations that could not be read. Nothing for adults is named in it, and no
    /// mod nor file: players pass the log on, and an everyday one can be in a pack of the others. </summary>
    public IReadOnlyList<string> Notes { get; private set; } = [];

    /// <summary> The kind of error that keeps what was seen from being written down, for the log: the figures are there all the same, but every file is opened again the next time. </summary>
    public string? NotKept => previews.Trouble;

    /// <summary> How many animation files were opened so far. </summary>
    public int Opened => Volatile.Read(ref opened);

    /// <summary> Looks whether any mod changed, and if so makes the list anew, in the background. For whenever the tab is opened, and every few seconds while it stays open: then
    /// <paramref name="onlyMods"/>, as another skeleton can wait until it is opened again. </summary>
    public Task Refresh(bool onlyMods = false)
    {
        lock (gate)
        {
            if (stop.IsCancellationRequested)
                return Task.CompletedTask;
            whole |= !onlyMods;
            if (!work.IsCompleted)
            {
                again = true;
                return work;
            }

            return work = Task.Run(Work);
        }
    }

    private void Work()
    {
        while (true)
        {
            bool all;
            lock (gate)
                (all, whole) = (whole, false);
            try
            {
                if (Look(all))
                    Failed = null;
            }
            catch (Exception) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                // Nobody waits for this task, so it is said here; the old list stays.
                Failed = e;
            }
            finally
            {
                readers.Clear();
            }

            lock (gate)
            {
                if (!again)
                    return;
                again = false;
            }
        }
    }

    /// <summary> Readers nobody uses right now, while the mods are looked at. A loop takes its workers away and gives it new ones several times a second, and a new reader for each has the
    /// game clear up a gigabyte. </summary>
    private readonly ConcurrentBag<ClipReader> readers = [];

    private ClipReader Reader() => readers.TryTake(out var free) ? free : new ClipReader();

    /// <summary> What one look at the mods learns: every body and every file is asked for once, so that the whole list is made of the same things. </summary>
    private sealed class Sight(Func<int, ClipBody?> bodyOf)
    {
        public readonly ConcurrentDictionary<int, ClipBody?> Bodies = new();

        /// <summary> Every file by its place, null for one that is not there. </summary>
        public readonly ConcurrentDictionary<string, ClipFacts?> Files = new(StringComparer.OrdinalIgnoreCase);

        /// <summary> Something went wrong that may only have been the moment. </summary>
        public volatile bool Missed;

        /// <summary> Every file that was not there, could not be opened or was none that can be played, with its size and date then: a mod that is still being unpacked, or copied. </summary>
        private readonly ConcurrentDictionary<string, (long Size, long Changed)> bad = new(StringComparer.OrdinalIgnoreCase);

        private static readonly (long, long) Gone = (-1, -1), Shut = (-2, -2);

        public void Bad(string path, FileInfo? now) => bad[path] = now is { Exists: true } ? (now.Length, now.LastWriteTimeUtc.Ticks) : Gone;

        /// <summary> There, but somebody has it open. Or it is another one than was looked at. </summary>
        public void BadNow(string path) => bad[path] = Shut;

        /// <summary> True when one of those is there now, can be read, or is another one. </summary>
        public bool Mended() => bad.Any(b =>
        {
            var now = new FileInfo(b.Key);
            return b.Value == Shut ? Reads(b.Key) : b.Value != (now.Exists ? (now.Length, now.LastWriteTimeUtc.Ticks) : Gone);
        });

        /// <summary> To its end, as the look itself does: one that opens and then cannot be read, as on a bad disk, would have every mod looked at again every few seconds. </summary>
        private static bool Reads(string path)
        {
            var reader = new ClipReader();
            try
            {
                reader.Load(path);
                return true;
            }
            catch (InvalidDataException)
            {
                return !reader.Missed;
            }
        }

        public ClipBody? Body(int model) => Bodies.GetOrAdd(model, bodyOf);

        public ulong Bones(int model) => Body(model)?.Print ?? 0;

        /// <summary> True when every body has the bones it had: another skeleton shows other things. </summary>
        public bool Holds() => Bodies.All(b => (bodyOf(b.Key)?.Print ?? 0) == (b.Value?.Print ?? 0));
    }

    /// <summary> Makes the list; false when nothing changed, so there was nothing to do. </summary>
    private bool Look(bool all)
    {
        if (!loaded)
            index.Load();
        loaded = true;

        var now = ModFiles.Print(mods);
        away = now == 0;
        if (away)
            return false;

        // A file that is there only now or that somebody else had open, and a body that was not there yet, are worth another look also when no mod changed.
        var same = now == looked;
        looked = now;
        if (!same)
        {
            sounds.Stale();
            effects.Stale();
            ForgetChoices();
        }
        if (same && (!all || Failed == null && last is { Missed: false } && last.Holds()) && last?.Mended() != true)
            return false;

        var notes = new ConcurrentQueue<string>();
        var sight = new Sight(bodyOf);
        var read = ModFiles.ReadAll(mods, ".pap", stop.Token, list =>
        {
            sight.BadNow(list);
            notes.Enqueue("a mod whose list could not be opened");
        });
        var found = Finder.Each(read, stop.Token, notes.Enqueue).Where(f => f.Sure >= 0.2f).ToArray();
        (total, done) = (found.Length, 0);
        var made = new List<AnimTile>[found.Length];
        var options = new ParallelOptions { MaxDegreeOfParallelism = ModFiles.AFew.MaxDegreeOfParallelism, CancellationToken = stop.Token };
        Parallel.For(0, found.Length, options, Reader, (i, _, reader) =>
        {
            try
            {
                made[i] = Seen(found[i], sight, reader);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // One that nobody could foresee costs itself and nothing else. It may only have been the moment, so it is tried again.
                sight.Missed = true;
                notes.Enqueue($"{(found[i].Adult ? "one for adults" : $"\"{found[i].Title}\"")} is left out ({e.GetType().Name} in {e.TargetSite?.Name})");
                made[i] = [];
            }

            Interlocked.Increment(ref done);
            return reader;
        }, readers.Add);

        // Gone in the middle of it: then nothing was there to be found.
        away = !Directory.Exists(mods);
        if (away)
        {
            looked = 0;
            return false;
        }

        // Fewer than there were finds, so some need no number behind their name any more.
        var once = Once.Of(made.SelectMany(m => m), p => sight.Files[PathOf(p, p.Shown!)]!).Where(t => t.Sure >= FoundAnim.SureEnough).DistinctBy(t => t.Id).ToDictionary(t => t.Id);
        AnimTile[] list = [.. Finder.Named(once.Values.Select(t => t.Anim)).Select(a => once[a.Id] with { Anim = a, Files = sight.Files })];
        Parallel.For(0, list.Length, options, i => list[i] = list[i] with { Kind = KindOf(list[i]) });

        // Nobody waits for those for one: until they are looked through they are there as they were.
        tiles = [.. list, .. solos];
        (last, ready) = (sight, true);
        index.Save(forget: false);
        solos = Alone(read, list, sight, options, notes).ConvertAll(t => t with { Files = sight.Files });
        away = !Directory.Exists(mods);
        if (away)
        {
            looked = 0;
            return false;
        }

        tiles = [.. list, .. solos];
        complete = true;
        Notes = [.. notes.Take(MostNotes)];
        index.Save();
        previews.Trim(20_000);
        return true;
    }

    /// <summary>
    /// A find with what its clips say. Every file of every make is looked at: one that is not there or cannot be played is left out, a make that lacks somebody's as well, and makes that move
    /// in another way than the one shown are animations of their own. Empty when no make has all of its files.
    /// </summary>
    private List<AnimTile> Seen(FoundAnim found, Sight sight, ClipReader reader)
    {
        var makes = new List<(AnimVariant Make, ClipFacts[] Clips)>();
        var all = new HashSet<ClipFacts>(ReferenceEqualityComparer.Instance);
        foreach (var variant in found.Variants)
        {
            var parts = new AnimPart[variant.Parts.Count];
            var clips = new ClipFacts[parts.Length];
            for (var p = 0; p < parts.Length; p++)
            {
                var part = variant.Parts[p];
                var there = part.Files.Where(f => Facts(PathOf(part, f.Value), sight, reader) is { Why: null }).ToDictionary();
                if (there.Count == 0)
                    break;

                part = part with { Files = there.Count == part.Files.Count ? part.Files : there };
                parts[p] = part with { Shown = Shown(part, p) };
                clips[p] = sight.Files[PathOf(part, parts[p].Shown!)]!;
            }

            if (parts[^1] == null)
                continue;
            makes.Add((variant with { Parts = parts }, clips));
            all.UnionWith(parts.SelectMany(p => p.Files.Values.Select(f => sight.Files[PathOf(p, f)]!)));
        }

        // By every file there is of it, for each of them can be played.
        found = Settle.Adults(found, all);
        var made = new List<AnimTile>();
        while (makes.Count > 0)
        {
            var (shown, clips) = makes[0];
            var (own, others) = (new List<AnimVariant> { shown }, new List<(AnimVariant, ClipFacts[])>());
            foreach (var (make, theirs) in makes.Skip(1))
            {
                var order = Makes.Order(clips, theirs, out var off);
                if (Makes.Another(off))
                    others.Add((make, theirs));
                else
                    own.Add(Makes.Turned(make, order, off));
            }

            var one = made.Count == 0 ? found : found with { Id = Finder.Id($"{found.Id}|{Words.Squeeze(shown.Note)}|{made.Count}") };
            one = Settle.With(one with { Variants = own }, clips, (a, b) => Fit(clips[a], clips[b]));
            var left = one.Parts.Select(p => sight.Files[PathOf(p, p.Shown!)]!).ToArray();
            made.Add(new AnimTile(one, left, left.Length == 2 && Fit(left[0], left[1]).OwnSpots));
            makes = others;
        }

        return made;
    }

    /// <summary> Why a find has no tile, in words, for the log and for whoever wonders where one is. Opens its files: not for the thread that draws. </summary>
    public string WhyNot(FoundAnim found)
    {
        var (reader, sight) = (new ClipReader(), new Sight(bodyOf));
        for (var p = 0; p < found.Parts.Count; p++)
        {
            var path = PathOf(found.Parts[p], Shown(found.Parts[p], p));
            if (Facts(path, sight, reader) is not { } facts)
                return $"{Path.GetFileName(path)} is not there";
            if (facts.Why != null)
                return $"{Path.GetFileName(path)}: {facts.Why}";
        }

        return Seen(found, sight, reader) is [var tile, ..] ? $"{tile.Anim.Why} ({tile.Sure})" : "no make of it is whole";
    }

    /// <summary> Whose file of a part is shown: a man's for who gives and a woman's for who takes where there is one of each, which is what most are made for. </summary>
    private static string Shown(AnimPart part, int nth)
    {
        var first = part.Side == PartSide.Takes || part.Side == PartSide.Unknown && nth > 0 ? 801 : 101;
        return part.Files.TryGetValue(first, out var file) ? file : part.Files.TryGetValue(first == 101 ? 801 : 101, out file) ? file : part.Files.First().Value;
    }

    /// <summary> Where a file of a part is on the disk. </summary>
    public string PathOf(AnimPart part, string file) => Path.Combine(mods, part.Mod, file);

    /// <summary>
    /// The files two or more bodies play, given in the order of the parts (who gives first), out of the make that fits them best; null for a body that has none. All of them are null when one
    /// of the bodies has no part in this (<see cref="Bodies.TakesNoPart"/>): a Lalafell or a child. Only files that were looked at are given, and for an everyday one none that shows what
    /// only those for adults do, or could.
    /// </summary>
    /// <param name="choice"> What is picked in its mod; what was worked out last where none is given. </param>
    public (AnimVariant Make, string?[] Files) FilesFor(AnimTile tile, ReadOnlySpan<int> races, TileChoice? choice = null)
    {
        var make = (choice ?? LastChoice(tile))?.Make(races) ?? tile.Anim.For(races);
        var files = new string?[make.Parts.Count];
        foreach (var race in races)
            if (Bodies.TakesNoPart(race))
                return (make, files);

        if (OwnAnims.Is(tile))
        {
            for (var i = 0; i < files.Length && races.Length == files.Length; i++)
                files[i] = OwnAnims.PathFor(tile, i, races);
            return (make, files);
        }

        for (var i = 0; i < files.Length && i < races.Length; i++)
            if (make.Parts[i].FileFor(races[i]) is { } file && PathOf(make.Parts[i], file) is var path && tile.Files.GetValueOrDefault(path) is { Why: null } facts && (tile.Adult || facts is { Lewd: false, Seen: true }))
                files[i] = path;
        return (make, files);
    }

    /// <summary> The way into what somebody plays: the place of its file, null for none. Nobody looked at it when the list was made, so whoever opens it does (<see cref="AnimCast"/>). </summary>
    public string? StartOf(AnimVariant make, int part, int race)
        => make.Parts[part].StartFor(race) is { } file && PathOf(make.Parts[part], file) is var path && File.Exists(path) ? path : null;

    private ClipFacts? Facts(string path, Sight sight, ClipReader reader)
    {
        if (sight.Files.TryGetValue(path, out var seen))
            return seen;

        stop.Token.ThrowIfCancellationRequested();
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            sight.Bad(path, null);
            return sight.Files[path] = null;
        }

        var later = false;
        if (index.Find(path, info, sight.Bones) is not { } facts)
        {
            Interlocked.Increment(ref opened);
            facts = ClipFacts.Read(reader, path, sight.Body, previews, out later);
            if (!later)
                index.Keep(path, info, facts);
        }

        if (later)
            sight.BadNow(path);
        else if (facts.Why != null)
            sight.Bad(path, info);
        return sight.Files[path] = facts;
    }

    /// <summary>
    /// True when a file, as it was read just now, is the one that was looked at for the list. A mod can be updated in place, and what lies there since then nobody has seen, so it is not to be
    /// played as what it was: it is looked at anew the next time.
    /// </summary>
    public bool IsSeen(AnimTile tile, string path, ReadOnlySpan<byte> bytes, int animation)
    {
        if (tile.Files.GetValueOrDefault(path) is { } facts && PreviewCache.Key(bytes, animation, facts.Bones) == facts.Key)
            return true;

        index.Forget(path);
        last?.BadNow(path);
        return false;
    }

    /// <summary> How the people of a tile are, from its previews. Kept with what was seen of the files, so each is looked at once. </summary>
    private AnimKind KindOf(AnimTile tile)
    {
        if (index.Find(tile) is { } known)
            return known;

        var clips = new PreviewClip?[tile.Clips.Count];
        try
        {
            for (var i = 0; i < clips.Length; i++)
                clips[i] = Clip(tile, i);
        }
        catch (Exception)
        {
            // One that nobody could foresee costs this one its folder and not everybody the list.
        }

        var kind = AnimKind.Of(tile.Anim.Place, tile.OwnSpots, clips);

        // Without somebody's preview it is only a guess, for this time.
        if (Array.IndexOf(clips, null) < 0)
            index.Keep(tile, kind);
        return kind;
    }

    private PairFit Fit(ClipFacts a, ClipFacts b)
    {
        if (index.Find(a, b) is { } known)
            return known;

        // Without both previews there is nothing to say: apart, and in nobody's way.
        if (previews.Find(a.Key) is not { } one || previews.Find(b.Key) is not { } two)
            return new PairFit(0f, 1f, 1f, 0f);

        var fit = PairFit.Of(one, two, a, b);
        index.Keep(a, b, fit);
        return fit;
    }

    // ---- previews ----

    private sealed class Shelf
    {
        public PreviewClip[]? Clips;
        public long Asked;
    }

    /// <summary> By the clips themselves, not by the tile's id: after a mod changed the same animation can have others. </summary>
    private readonly Dictionary<object, Shelf> shelf = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// What to draw for a tile, a clip for each person; null for the moment it takes to get it from the disk, and for one that cannot be drawn. For the thread that draws: ask for the
    /// tiles that are on the screen, every frame, and nothing else.
    /// </summary>
    public IReadOnlyList<PreviewClip>? Preview(AnimTile tile)
    {
        if (OwnAnims.Is(tile))
            return OwnAnims.Preview(tile, bodyOf);

        var now = Environment.TickCount64;
        lock (shelf)
        {
            if (shelf.TryGetValue(tile.Clips, out var known))
            {
                known.Asked = now;
                return known.Clips;
            }

            // What is on the screen stays, however much that is: thrown out it would be asked for again in the next frame.
            while (shelf.Count >= MostShown && shelf.MinBy(s => s.Value.Asked) is { Value.Asked: var oldest } first && now - oldest > Gone)
                shelf.Remove(first.Key);
            shelf[tile.Clips] = known = new Shelf { Asked = now };
            Task.Run(() => Fetch(tile, known));
            return null;
        }
    }

    /// <summary> The preview of one person, from the disk. Where somebody emptied that folder it is made once more out of the mod. </summary>
    private PreviewClip? Clip(AnimTile tile, int person)
    {
        if (previews.Find(tile.Clips[person].Key) is { } kept)
            return kept;
        ClipFacts.Read(new ClipReader(), PathOf(tile.Anim.Parts[person], tile.Anim.Parts[person].Shown!), bodyOf, previews, out _);
        return previews.Find(tile.Clips[person].Key);
    }

    private void Fetch(AnimTile tile, Shelf into)
    {
        var clips = new PreviewClip[tile.Clips.Count];
        for (var i = 0; i < clips.Length; i++)
        {
            if (Clip(tile, i) is not { } clip)
                return;
            clips[i] = clip;
        }

        lock (shelf)
            into.Clips = clips;
    }

    /// <summary> Stops looking; what was found stays. </summary>
    public void Dispose() => stop.Cancel();
}
