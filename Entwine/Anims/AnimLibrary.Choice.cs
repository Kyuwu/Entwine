using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Entwine.Anims;

/// <summary>
/// What is picked in the mods, and what that means for each animation (<see cref="TileChoice"/>). The game's thread says what is picked and asks about the tiles on the screen; the files are read by one
/// worker, the tile asked for last first, and only for as long as somebody asks.
/// </summary>
internal sealed partial class AnimLibrary
{
    /// <summary> What is picked in one mod; another object as soon as that is something else. </summary>
    private sealed record Picks(IReadOnlyDictionary<string, IReadOnlyList<string>>? Of)
    {
        public bool Same(IReadOnlyDictionary<string, IReadOnlyList<string>>? other)
            => ReferenceEquals(Of, other) || Of != null && other != null && Of.Count == other.Count && Of.All(p => other.TryGetValue(p.Key, out var names) && p.Value.SequenceEqual(names, StringComparer.Ordinal));
    }

    private sealed class Chosen
    {
        public TileChoice? Choice;
        public long Asked;
    }

    /// <summary> A tile and the bodies it is for; the tile itself, not one that is the same. </summary>
    private readonly record struct For(AnimTile Tile, (int First, int Second) Races)
    {
        public bool Equals(For other) => ReferenceEquals(Tile, other.Tile) && Races == other.Races;
        public override int GetHashCode() => HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Tile), Races);
    }

    private static readonly Picks AsItComes = new((IReadOnlyDictionary<string, IReadOnlyList<string>>?)null);

    private readonly object choosing = new(), reading = new();
    private readonly Dictionary<string, Picks> picks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<For, Chosen> chosen = new();
    private readonly Dictionary<AnimTile, TileChoice> lastly = new(ReferenceEqualityComparer.Instance);
    private bool choosesNow;

    /// <summary> What the mods have, as far as somebody asked, and what their files ask for, by their place in the mods' folder. Behind <see cref="reading"/>. </summary>
    private readonly Dictionary<string, ModOptions?> lists = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ClipAsks> asks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IReadOnlyList<string>> effectAsks = new(StringComparer.OrdinalIgnoreCase);

    /// <summary> The mods changed: everything is read anew. </summary>
    private void ForgetChoices()
    {
        lock (reading)
        {
            lists.Clear();
            asks.Clear();
            effectAsks.Clear();
        }

        lock (choosing)
        {
            chosen.Clear();
            lastly.Clear();
        }
    }

    /// <summary> What is picked in a mod now, as Penumbra has it. </summary>
    public void Picked(string mod, IReadOnlyDictionary<string, IReadOnlyList<string>>? now)
    {
        lock (choosing)
        {
            if (!picks.TryGetValue(mod, out var known) || !known.Same(now))
                picks[mod] = new Picks(now);
        }
    }

    private Picks PicksOf(string mod)
    {
        lock (choosing)
            return picks.GetValueOrDefault(mod) ?? AsItComes;
    }

    /// <summary> This was made of what is picked now. </summary>
    public bool Holds(TileChoice choice) => ReferenceEquals(choice.Stamp, PicksOf(choice.Mod));

    /// <summary> What can be picked for a tile, for the thread that draws; null until it is known. After something else was picked it is what it was until that is worked out. </summary>
    public TileChoice? Choices(AnimTile tile, (int First, int Second) races)
    {
        if (OwnAnims.Is(tile))
            return null;

        lock (choosing)
        {
            if (!chosen.TryGetValue(new For(tile, races), out var one))
                chosen[new For(tile, races)] = one = new Chosen();
            one.Asked = Environment.TickCount64;
            if (!choosesNow && Old(tile, one))
            {
                choosesNow = true;
                Task.Run(Choose);
            }

            return one.Choice;
        }
    }

    private bool Old(AnimTile tile, Chosen one) => one.Choice is not { } made || !ReferenceEquals(made.Stamp, picks.GetValueOrDefault(tile.Anim.Mod) ?? AsItComes);

    /// <summary> One after the other, until nobody asks for any that is not known. </summary>
    private void Choose()
    {
        while (true)
        {
            For? next = null;
            lock (choosing)
            {
                var (now, last) = (Environment.TickCount64, long.MinValue);
                foreach (var (what, one) in chosen)
                    if (now - one.Asked < Gone && one.Asked > last && Old(what.Tile, one))
                        (next, last) = (what, one.Asked);
                if (next == null || stop.IsCancellationRequested)
                {
                    choosesNow = false;
                    return;
                }
            }

            var made = ChoiceOf(next.Value.Tile, next.Value.Races);
            lock (choosing)
            {
                // The mods may have changed meanwhile, and with them the list.
                if (chosen.TryGetValue(next.Value, out var one))
                    (one.Choice, lastly[next.Value.Tile]) = (made, made);
            }
        }
    }

    /// <summary> What is picked for a tile, worked out right now: opens files, so it is for a worker. </summary>
    public TileChoice ChoiceOf(AnimTile tile, (int First, int Second) races)
    {
        var stamp = PicksOf(tile.Anim.Mod);
        lock (choosing)
        {
            if (chosen.TryGetValue(new For(tile, races), out var known) && known.Choice is { } made && ReferenceEquals(made.Stamp, stamp))
                return made;
        }

        lock (reading)
        {
            var mod = tile.Anim.Mod;
            if (OwnAnims.Is(tile))
                return new TileChoice(tile.Anim, null, null, races, default) { Stamp = stamp };
            try
            {
                if (!lists.TryGetValue(mod, out var options))
                    lists[mod] = options = ModFiles.Read(Path.Combine(mods, mod)) is { } read ? new ModOptions(read) : null;
                return new TileChoice(tile.Anim, options, stamp.Of, races, new TileChoice.Reads(file => AsksOf(mod, file), file => EffectAsksOf(mod, file))) { Stamp = stamp };
            }
            catch (Exception)
            {
                // Mods are made by strangers: one that nobody could foresee has nothing to pick, and plays as it did before there was anything to pick.
                return new TileChoice(tile.Anim, null, null, races, default) { Stamp = stamp };
            }
        }
    }

    /// <summary> What was worked out last for a tile, whatever is picked by now: which of its makes plays has one answer, whoever asks. </summary>
    private TileChoice? LastChoice(AnimTile tile)
    {
        lock (choosing)
            return lastly.GetValueOrDefault(tile);
    }

    /// <summary> Keeps what one that is to play now was opened with. </summary>
    public void Keep(AnimTile tile, TileChoice choice)
    {
        lock (choosing)
        {
            if (!chosen.TryGetValue(new For(tile, choice.Races), out var one))
                chosen[new For(tile, choice.Races)] = one = new Chosen();
            (one.Choice, lastly[tile]) = (choice, choice);
        }
    }

    private ClipAsks AsksOf(string mod, string file)
    {
        var place = Path.Combine(mods, mod, file);
        if (asks.TryGetValue(place, out var known))
            return known;

        try
        {
            var bytes = new ClipReader().Load(place).Span;
            var pap = PapFile.Read(bytes);
            var at = Array.FindIndex(pap.Entries, e => e.Face == 0);
            known = at < 0 ? ClipAsks.Nothing : new ClipAsks([.. ClipSounds.Read(bytes, pap.Timelines, at).Where(s => !s.Foot).Select(s => s.Path).Distinct()], [.. ClipEffects.Read(bytes, pap.Timelines, at).Select(e => e.Path).Distinct()]);
        }
        catch (InvalidDataException)
        {
            known = ClipAsks.Nothing;
        }

        return asks[place] = known;
    }

    private IReadOnlyList<string> EffectAsksOf(string mod, string file)
    {
        var place = Path.Combine(mods, mod, file);
        if (effectAsks.TryGetValue(place, out var known))
            return known;

        try
        {
            known = new FileInfo(place) is { Exists: true, Length: < EffectFile.Largest } ? [.. EffectFile.Read(File.ReadAllBytes(place)).Names.Select(n => n.Path).Distinct()] : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException)
        {
            known = [];
        }

        return effectAsks[place] = known;
    }

    // ---- for what plays ----

    /// <summary> The folder of the mod a file is in, and its place in there. </summary>
    private (string Mod, string File) Inside(string path)
        => Path.GetRelativePath(mods, path).Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], 2) is [var mod, var file] ? (mod, file) : (string.Empty, string.Empty);

    /// <summary> Where a sound or an effect comes from that a file asks for. The choice is about one mod; the same animation can be in others too, and those are as they were. </summary>
    private static (CueFrom From, string File) Of(TileChoice? choice, string mod, string path)
        => choice != null && string.Equals(choice.Mod, mod, StringComparison.OrdinalIgnoreCase) ? choice.Of(path) : (CueFrom.Any, string.Empty);

    /// <summary> The sounds a file asks for, without those that are off, and how a pair is told which file is meant. </summary>
    public IReadOnlyList<SoundCue> SoundsOf(string file, IReadOnlyList<SoundCue> cues, TileChoice? choice)
    {
        var mod = Inside(file).Mod;
        return cues.Count == 0 || choice == null ? cues
            : [.. cues.Where(cue => cue.Foot || Of(choice, mod, cue.Path).From != CueFrom.Off || InGame(cue.Path)).Select(cue => cue.Foot || Of(choice, mod, cue.Path).From != CueFrom.File ? cue : cue with { Exactly = choice.Exactly(cue.Path) })];
    }
}
