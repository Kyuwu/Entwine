using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Bones;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Pairing;

namespace Entwine.Anims;

/// <summary> The Animations tab in the game: finds the animations in the user's mods, and plays one on the user and a companion or pair.
/// It reads the movement itself: the game loads nothing and plays no emote, and the user's own place is never written. </summary>
internal sealed partial class AnimService : IAnimStage, IDisposable
{
    private const string NeedsPenumbra = "Needs Penumbra: the animations are those in your mods.";
    private const string NotTheseBodies = "Not for one of these two bodies.", NotForYou = "There are none for this body.", NotReadable = "This one cannot be played. The log says why.", ModsAway = "Penumbra's folder of mods is not there right now.",
        NotHere = "Not while your character is not there.", StandStill = "Stand still", OnlyAdult = "The animations in your mods are for adults. Adult content is off.";

    /// <summary> Not asked for the list for this long, the tab was closed; and how often its people and bodies are looked at anew while it is open, and the mods, in milliseconds. </summary>
    private const long ClosedAfter = 500, LookEvery = 2000, ModsEvery = 5000;

    /// <summary> How long it is said why one that was chosen came to nothing, in milliseconds. </summary>
    private const long SaidFor = 8000;

    /// <summary> What was left out of the list is told to the log, so many lines of it at the most. </summary>
    private const int NotesSaid = 8;

    /// <summary> What has the user's body so that an animation has no place on it: in words after "you" for the log, and for a tile. </summary>
    /// <param name="Passes"> It is over by itself in a moment: while a pair is only asked it does not count. </param>
    private readonly record struct Other(string Does, string Not, bool Passes = false)
    {
        public static readonly Other Nothing = new(string.Empty, string.Empty);
    }

    private static readonly Other Fight = new("are in a fight", "Not in a fight."), Pvp = new("are in PvP", "Not in PvP."), Out = new("are knocked out", "Not while you are knocked out."),
        Mount = new("are on a mount", "Not on a mount."), Jump = new("jump", "Not while you jump.", true), Cast = new("cast", "Not while you cast.", true), Work = new("do something else", "Not while you do something else."),
        Zone = new("change zones", "Not while you change zones.");

    private static readonly (ConditionFlag Flag, Other Is)[] Instead =
    [
        (ConditionFlag.InCombat, Fight), (ConditionFlag.Unconscious, Out),
        (ConditionFlag.Mounted, Mount), (ConditionFlag.Mounting, Mount), (ConditionFlag.Mounting71, Mount), (ConditionFlag.RidingPillion, Mount),
        (ConditionFlag.Jumping, Jump), (ConditionFlag.Jumping61, Jump), (ConditionFlag.Casting, Cast), (ConditionFlag.Casting87, Cast),
        (ConditionFlag.Crafting, Work), (ConditionFlag.Gathering, Work), (ConditionFlag.Fishing, Work), (ConditionFlag.Performing, Work),
        (ConditionFlag.BetweenAreas, Zone), (ConditionFlag.BetweenAreas51, Zone),
    ];

    /// <summary> In group pose these are on as well, and there it may go on. </summary>
    private static readonly ConditionFlag[] Cutscenes = [ConditionFlag.OccupiedInCutSceneEvent, ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78];

    /// <summary> How soon a companion that was asked for has to be on its way, in milliseconds: it is asked for in the game's next update. </summary>
    private const long OnItsWay = 500;

    /// <summary> One animation that is chosen, from the click until it ends. </summary>
    private sealed class Round
    {
        public required AnimTile Tile;

        /// <summary> Who it is played with, empty for nobody. </summary>
        public required string With;

        /// <summary> The companion that dances along where it stands, in one for the user alone; empty for nobody. </summary>
        public string Along = string.Empty;

        /// <summary> And one there is no file for in it; and who stood on top at the click, or was picked after it. </summary>
        public string CannotAlong = string.Empty, OnTop = string.Empty;

        /// <summary> Which pair of the user's that is, empty for a companion or nobody; and for a pair, both movements being packed for them, and that they were asked. </summary>
        public string Pair = string.Empty;
        public Task<(AnimParcel? Parcel, string Not)>? Pack;
        public CancellationTokenSource? Packs;

        /// <summary> The pair's Entwine plays a long one too (<see cref="IAnimPairs.TakesLong"/>), as it was packed. </summary>
        public bool Longer;
        public bool Sent;

        /// <summary> Which part the user plays, and in what was opened last. </summary>
        public required int Mine;

        /// <summary> The bodies as they were when it was made to measure for them; null until they were all seen. </summary>
        public AnimBody[]? Bodies;

        /// <summary> Being opened, for these bodies and parts. </summary>
        public Task<Opened>? Work;

        /// <summary> The two play it. </summary>
        public bool Plays;

        /// <summary> What was picked in its mod as it was opened; and that it is opened anew only because that is something else now. </summary>
        public TileChoice? Choice;
        public bool Again;

        /// <summary> When it was chosen. </summary>
        public required long Since;

        public string First => ActorRules.First(With);

        /// <summary> For a pair: them as the list of people has them. </summary>
        public AnimPerson Person => new(With, AnimJoins.SaysYes, Pair);
    }

    /// <summary> What came of opening one: everybody's part, or why it cannot be played. </summary>
    /// <param name="Out"> The moment at which the one who gives is just out, for two it can stand still at (<see cref="OutMoment"/>); null for none. </param>
    private sealed record Opened(int Mine, AnimBody[] Bodies, IReadOnlyList<FittedMotion>? Cast, string Opening, string Why, double? Out = null)
    {
        /// <summary> What was picked in its mod then. </summary>
        public TileChoice? Choice { get; init; }
    }

    private readonly Plugin plugin;
    private readonly Deformer deformer;
    private readonly AnimLayer layer;
    private readonly string kept;
    private readonly AnimEnds ends = new();

    /// <summary> Where Penumbra has its mods; null while it is not there. The offline checks answer themselves. </summary>
    internal Func<string?> ModsFolder { get; set; } = AskModsFolder;

    /// <summary> For the offline checks, whose bodies are made up: the bones of a body by its model. </summary>
    internal Func<int, ClipBody?>? PretendBody { get; set; }

    /// <summary> Milliseconds that only go up; the offline checks have their own. </summary>
    internal Func<long> Time { get; set; } = () => Environment.TickCount64;

    private AnimLibrary? library;
    private string folder = string.Empty, problem = string.Empty;
    private long readAt = long.MinValue / 2, openedAt, lookedAt, lastTick;
    private bool opened;
    private IReadOnlyList<string>? notesSaid;
    private Exception? failureSaid;

    private IReadOnlyList<AnimTile> tiles = [];
    private IReadOnlyList<AnimTile>? sortedFrom;
    private (bool Adult, bool Own, bool? NoPart, int Hearts) sortedFor;

    /// <summary> There are some, but none that may be shown: they are for adults, and adult content is off. </summary>
    private bool onlyAdult;
    private readonly HashSet<string> hearts = new(StringComparer.Ordinal);
    private int heartChanges;

    private AnimPerson[] people = [AnimPerson.Nobody];
    private readonly List<AnimPerson> gathered = new();
    private AnimPerson with = AnimPerson.Nobody;

    /// <summary> The user picked who themself; and companions whose bodies turned out to take no part when they were last drawn. </summary>
    private bool picked;
    private readonly HashSet<string> noPart = new(StringComparer.Ordinal);

    private Round? round;

    /// <summary> What goes on on the bodies while another one is being opened in its place. </summary>
    private Round? before;

    /// <summary> One that was chosen came to nothing: why, in words for the user, and since when that is said. </summary>
    private (AnimTile? Tile, string Why, long At)? sorry;

    private AnimSide me, other;

    /// <summary> The user's own body takes no part in this. Null while that was not read, and then there is nothing for it either. </summary>
    private bool? meNoPart;
    private readonly SkeletonView myView = new(), theirView = new();
    private readonly Dictionary<AnimTile, int> parts = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<AnimTile, string> fits = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<AnimTile> unreadable = new(ReferenceEqualityComparer.Instance);
    private string notNow = string.Empty, words = string.Empty;
    private (AnimTile? Tile, AnimState State, bool There, string With, (int, int) Way) wordsFor;

    /// <param name="keeps"> The folder what was seen of the mods is kept in. </param>
    public AnimService(Plugin plugin, string keeps)
    {
        this.plugin = plugin;
        (deformer, layer, kept) = (plugin.Deformer, plugin.Deformer.Anims, keeps);
        Pairs = plugin.Pairing?.Anims;
        Lones = plugin.Pairing?.Lones;
        hearts.UnionWith(Config.AnimHearts ?? []);
        Plugin.ClientState.TerritoryChanged += OnZone;
        Plugin.ClientState.Logout += OnLogout;
    }

    private Configuration Config => plugin.Configuration;

    // ---- the list ----

    /// <summary> With those for two only as long as there are any to be seen: that there are none is said once all were looked for. </summary>
    public bool Ready => library is { Ready: true } found && (tiles.Count > 0 || found.Complete || found.Failed != null);
    public float Progress => library?.Progress ?? 0f;
    public string Problem => meNoPart == true ? NotForYou : library == null ? problem : meNoPart == null ? NotHere : library.Away && !library.Ready ? ModsAway : library.Failed != null && !library.Ready ? "Your mods could not be read. The log says why." : onlyAdult && Ready ? OnlyAdult : string.Empty;

    /// <summary> Read in every frame while the tab is open and never otherwise: the first time after a while it was opened. </summary>
    public IReadOnlyList<AnimTile> Tiles
    {
        get
        {
            var now = Time();
            if (now - readAt > ClosedAfter)
            {
                opened = true;
                See();
            }

            readAt = now;
            Sort();
            return tiles;
        }
    }

    /// <summary> Those for two and for the user alone that may be shown, hearts first; made anew only when something of that changed. A body that takes no part gets none at all. </summary>
    private void Sort()
    {
        var all = library?.Tiles;
        var sort = (Config.AdultContent, Config.DeveloperTools, meNoPart, heartChanges);
        if (ReferenceEquals(all, sortedFrom) && sort == sortedFor)
            return;

        if (!ReferenceEquals(all, sortedFrom))
        {
            parts.Clear();
            fits.Clear();
            unreadable.Clear();
            tooLong.Clear();
            plainly.Clear();
            leadParts.Clear();
            leadFits.Clear();
        }

        (sortedFrom, sortedFor) = (all, sort);
        // Entwine's own are behind those of the mods, and only there for whoever has Developer tools on.
        tiles = all == null || meNoPart != false ? [] : [.. (Config.DeveloperTools ? all.Concat(OwnAnims.Tiles) : all).Where(tile => tile.People <= 2 && (!tile.Adult || Config.AdultContent)).OrderBy(tile => Loved(tile) ? 0 : 1)];
        onlyAdult = all != null && meNoPart == false && tiles.Count == 0 && all.Any(tile => tile.People <= 2);
        FindLately();
    }

    public IReadOnlyList<PreviewClip>? Preview(AnimTile tile) => library?.Preview(tile);

    public IReadOnlyList<AnimTile> Lately { get; private set; } = [];

    /// <summary> How many ids are kept of what was played: more than are shown, so that what is gone or hidden for now leaves no gap, and has its place again when it is back. </summary>
    private const int KeptLately = 60;

    private void FindLately()
    {
        var found = new List<AnimTile>();
        foreach (var id in Config.AnimLately ?? [])
        {
            // The same animation can have been played out of two mods.
            if (found.Count < IAnimStage.MostLately && (tiles.FirstOrDefault(tile => tile.Id == id) ?? tiles.FirstOrDefault(tile => tile.Is(id))) is { } there && !found.Contains(there, ReferenceEqualityComparer.Instance))
                found.Add(there);
        }

        if (!found.SequenceEqual(Lately, ReferenceEqualityComparer.Instance))
            Lately = found;
    }

    /// <summary> This one plays, so it is the last played now. True when that is news. </summary>
    private bool KeepLately(AnimTile tile)
    {
        var kept = Config.AnimLately ??= [];
        if (kept.Count > 0 && kept[0] == tile.Id)
            return false;

        kept.RemoveAll(tile.Is);
        kept.Insert(0, tile.Id);
        if (kept.Count > KeptLately)
            kept.RemoveRange(KeptLately, kept.Count - KeptLately);
        FindLately();
        return true;
    }

    public bool Loved(AnimTile tile) => hearts.Count > 0 && Find(tile, hearts.Contains) != null;

    public void Love(AnimTile tile, bool loved)
    {
        // A heart given to the same one in another mod goes too.
        hearts.Remove(tile.Id);
        foreach (var id in tile.Anim.SameIds)
            hearts.Remove(id);
        if (loved)
            hearts.Add(tile.Id);
        heartChanges++;
        Config.AnimHearts = [.. hearts];
        Config.Save();
    }

    /// <summary> The id of an animation something is kept under: its own, or that of the same one in another mod. </summary>
    private static string? Find(AnimTile tile, Func<string, bool> has)
    {
        if (has(tile.Id))
            return tile.Id;
        var same = tile.Anim.SameIds;
        for (var i = 0; i < same.Count; i++)
        {
            if (has(same[i]))
                return same[i];
        }

        return null;
    }

    /// <summary> The tab was opened: the list is made, or looked over. Or it is still open (<paramref name="onlyMods"/>): only for mods that came or changed meanwhile. </summary>
    private void OpenLibrary(bool onlyMods)
    {
        var now = ModsFolder();
        if (string.IsNullOrEmpty(now))
        {
            problem = NeedsPenumbra;
            return;
        }

        problem = string.Empty;
        onlyMods &= library != null && now == folder;
        foreach (var model in onlyMods ? [] : Bodies.All)
        {
            if (!Bodies.TakesNoPart(model))
                bodyFiles[model] = AskFileFor(SkeletonOf(model));
        }

        if (library == null || now != folder)
        {
            library?.Dispose();
            (library, folder) = (cues is { } ready && cuesOf == now ? ready : new AnimLibrary(now, kept, BodyOf) { GameFile = OfGame, WornFile = WornFile }, now);
            if (!ReferenceEquals(cues, library))
                cues?.Dispose();
            cues = null;
        }

        // The list can be the same one as before, and what could not be opened then may be there again.
        if (!onlyMods || library.Away)
            unreadable.Clear();
        library.Refresh(onlyMods);
    }

    /// <summary> Where the sounds and effects of one that a pair chose are looked for: the user's own list, or one that nobody looked through yet, as the tab was never opened. Null without Penumbra. </summary>
    private AnimLibrary? Cues()
    {
        if (library != null)
            return library;
        if (cues == null && ModsFolder() is { Length: > 0 } now)
            (cues, cuesOf) = (new AnimLibrary(now, kept, BodyOf) { GameFile = OfGame, WornFile = WornFile }, now);
        return cues;
    }

    private AnimLibrary? cues;
    private string cuesOf = string.Empty;

    private void SayNotes()
    {
        if (library?.Failed is { } failed && !ReferenceEquals(failed, failureSaid))
        {
            failureSaid = failed;
            FileLog.Write($"animations: the mods could not be looked through: {Kind(failed)}");
        }

        if (library is not { Complete: true } found || ReferenceEquals(found.Notes, notesSaid))
            return;

        notesSaid = found.Notes;
        FileLog.Write($"animations: {found.Tiles.Count(tile => !tile.Solo)} for two or more and {found.Tiles.Count(tile => tile.Solo)} for one in your mods, {found.Opened} files opened; left out because they could not be read: {found.Notes.Count}");
        foreach (var note in found.Notes.Take(NotesSaid))
            FileLog.Write($"animations: {note}");
        if (found.NotKept is { } why)
            FileLog.Write($"animations: what was seen of them cannot be written down in Entwine's folder ({why}), so every file is opened again the next time");
    }

    /// <summary> An error for the log, without its own words: those may have the place of a file in them, and with it the name of a mod for adults. </summary>
    private static string Kind(Exception error) => $"{error.GetBaseException().GetType().Name}{Environment.NewLine}{error.GetBaseException().StackTrace}";

    // ---- the bodies the animations were made on ----

    private readonly ConcurrentDictionary<int, string> bodyFiles = new();
    private readonly ConcurrentDictionary<int, (string File, long Size, long Changed, ClipBody? Body)> bodies = new();

    private static string SkeletonOf(int model) => $"chara/human/c{model:D4}/skeleton/base/b0001/skl_c{model:D4}b0001.sklb";

    /// <summary> The bones of a body by its model, out of the skeleton the user has for it: a mod's, or the game's own. Asked by workers, several at once. </summary>
    private ClipBody? BodyOf(int model)
    {
        if (PretendBody != null)
            return PretendBody(model);
        if (!bodyFiles.TryGetValue(model, out var file))
            return null;

        try
        {
            var (size, changed) = (0L, 0L);
            if (Path.IsPathRooted(file) && new FileInfo(file) is { Exists: true } info)
                (size, changed) = (info.Length, info.LastWriteTimeUtc.Ticks);
            if (bodies.TryGetValue(model, out var known) && known.File == file && known.Size == size && known.Changed == changed)
                return known.Body;

            var bytes = Path.IsPathRooted(file) ? File.ReadAllBytes(file) : Plugin.Data?.GetFile(file)?.Data;
            var body = bytes != null ? ClipBody.Read(bytes) : null;
            bodies[model] = (file, size, changed, body);
            return body;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            FileLog.Write($"animations: the skeleton of c{model:D4} cannot be read ({e.Message})");
            return null;
        }
    }

    /// <summary> For the offline preview, which has no game: its files. </summary>
    internal Func<string, byte[]?>? PretendFile { get; set; }

    /// <summary> A file of the game itself, whatever a mod has in its place; null for one that is not there. Asked by workers, also for paths strangers made up. </summary>
    internal byte[]? OfGame(string path)
    {
        if (PretendFile is { } pretends)
            return pretends(path);
        try
        {
            return Plugin.Data?.GetFile(path)?.Data;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary> The file the user's mods have for one of the game's now, asked of Penumbra on the game's thread; null where that is the game's own. For a worker. </summary>
    private string? WornFile(string path)
    {
        if (PretendFile != null || Plugin.Framework is not { } framework)
            return null;
        try
        {
            var asked = framework.RunOnFrameworkThread(() => AskFileFor(path));
            return asked.Wait(WornWaits) && Path.IsPathRooted(asked.Result) ? asked.Result : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary> Milliseconds a worker waits for the game's thread: while that loads a zone the face is the game's. </summary>
    private const int WornWaits = 1500;

    private static string? AskModsFolder()
    {
        try
        {
            return Plugin.PluginInterface.GetIpcSubscriber<string>("Penumbra.GetModDirectory").InvokeFunc();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string AskFileFor(string gamePath)
    {
        try
        {
            var path = Plugin.PluginInterface.GetIpcSubscriber<string, int, string>("Penumbra.ResolveGameObjectPath").InvokeFunc(gamePath, 0);
            return string.IsNullOrEmpty(path) ? gamePath : path;
        }
        catch (Exception)
        {
            return gamePath;
        }
    }

    // ---- who with ----

    public IReadOnlyList<AnimPerson> People => people;
    public AnimPerson With => with;

    public void Pick(AnimPerson person)
    {
        if ((person.Name != with.Name || person.Pair != with.Pair) && !GoesOnAlone(person))
            StopAll("somebody else was picked", byHand: false);
        if (last != null && (last.With.Name != person.Name || last.With.Pair != person.Pair))
            last = null;
        (with, picked, sorry) = (person, true, null);
        pickedBeside = besideNow;
        look = true;
        See();
    }

    /// <summary> Looks who there is: the companions that are out, then the actors of a posing tool, then the pairs in sight, then the companions to summon, then nobody. </summary>
    private void Gather()
    {
        gathered.Clear();
        for (var pass = 0; pass < 2 && Config.Companions is { } saved; pass++)
        {
            foreach (var config in saved)
            {
                var here = plugin.Companions.View(config);
                // One that is not there, or not yet, can have got another body since, or be another one of that name: that is seen when she is drawn, and before that nothing is laid on her.
                if ((here.Out || here.ComingBack) != (pass == 0) || noPart.Contains(config.Name) && deformer.Find(config.Name) != null)
                    continue;
                gathered.Add(new AnimPerson(config.Name, pass == 0 ? AnimJoins.AtOnce : AnimJoins.Summoned));
            }

            if (pass == 0)
            {
                GatherActors();
                GatherPairs();
            }
        }

        if (Config.Companions == null)
        {
            GatherActors();
            GatherPairs();
        }

        gathered.Add(AnimPerson.Nobody);
        var same = gathered.Count == people.Length;
        for (var i = 0; same && i < people.Length; i++)
            same = gathered[i] == people[i];
        if (!same)
            people = gathered.ToArray();

        // Who was picked stays, also when they went away or came: the same companion. Without a pick it is whoever the user is with, and only then a companion.
        var at = PlaceOf(with);
        var free = round == null && (coming ?? duo) == null;
        if (free && Beside(out var joined) is >= 0 and var beside)
        {
            // A pick from before they came gives way to them, but that of another pair only once the two are in intimate mode.
            besideNow = (people[beside].Name, people[beside].Pair, joined);
            if (picked && besideNow != pickedBeside && (joined || at < 0 || people[at].Joins != AnimJoins.SaysYes))
                picked = false;
            at = picked ? at : beside;
        }
        else if (free)
        {
            besideNow = default;
            if (!picked && at >= 0 && people[at].Joins != AnimJoins.AtOnce)
                at = Likeliest();
        }

        if (at < 0)
            (at, picked) = (Likeliest(), false);
        look |= people[at] != with;
        with = people[at];
    }

    /// <summary> A pair this near is who the user is with, and stays it up to the second, in metres: a step back changes nothing. </summary>
    private const float BesideReach = ToolsWho.Reach, BesideKeeps = 5f;

    /// <summary> Who the user was with last, and who that was when they picked somebody themself. </summary>
    private (string Name, string Pair, bool Joined) besideNow, pickedBeside;

    /// <summary> Where among the people the one is that the user is with: in intimate mode ("joined"), or else the pair nearest to them. -1 for nobody. With the gate held. </summary>
    private int Beside(out bool joined)
    {
        joined = false;
        var partner = plugin.Intimate?.State is { Active: true, Partner: Member of } ? of : null;
        var own = deformer.Find(deformer.LocalName);
        var (best, near, stays) = (-1, BesideReach, -1);
        for (var i = 0; i < people.Length; i++)
        {
            var person = people[i];
            var pair = person.Joins == AnimJoins.SaysYes;
            if (!pair && partner == null || person.Joins == AnimJoins.Alone || BodyOf(person) is not { } body)
                continue;

            // One who cannot be asked at all is not chosen; one who is chosen stays while they wait after a no.
            var same = pair && person.Pair == with.Pair;
            if (pair && !same && (PalOf(person.Pair) is not { } pal || Pairs?.WhyNot(pal) is not { Length: 0 }))
                continue;
            if (ReferenceEquals(body.Runtime, partner))
            {
                joined = true;
                return i;
            }

            var far = pair && own != null ? System.Numerics.Vector3.Distance(own.Place, body.Place) : float.NaN;
            if (same && !picked && far <= BesideKeeps)
                stays = i;
            if (far <= near)
                (best, near) = (i, far);
        }

        return stays >= 0 ? stays : best;
    }

    /// <summary> Who is out and nearest; with nobody out who it was the last time, or else the first there is to summon. Nobody at all only where there is no companion, or none but those who took
    /// no part the last time: those the user may try. An actor of a posing tool stands as it was posed, so only the user picks one. </summary>
    private int Likeliest()
    {
        var (best, near) = (-1, float.MaxValue);
        var own = deformer.Find(deformer.LocalName);
        for (var i = 0; i < people.Length && people[i].Joins == AnimJoins.AtOnce; i++)
        {
            if (people[i].Actor || noPart.Contains(people[i].Name) || InRun(people[i].Name))
                continue;
            var far = own != null && deformer.Find(people[i].Name) is { } there ? System.Numerics.Vector3.Distance(own.Place, there.Place) : float.NaN;
            if (best < 0 || far < near)
                (best, near) = (i, float.IsFinite(far) ? far : near);
        }

        if (best >= 0)
            return best;
        if (PlaceOf(new AnimPerson(Config.AnimWith, AnimJoins.Summoned)) is >= 0 and var last && Config.AnimWith.Length > 0 && !noPart.Contains(Config.AnimWith))
            return last;
        for (best = 0; people[best].Actor || people[best].Joins == AnimJoins.SaysYes || noPart.Contains(people[best].Name); best++)
        {
        }

        return best;
    }

    /// <summary> Where somebody is among the people, whether they are out by now or not, -1 for nowhere. </summary>
    private int PlaceOf(AnimPerson person)
    {
        for (var i = 0; i < people.Length; i++)
        {
            if (people[i].Name == person.Name && people[i].Pair == person.Pair)
                return i;
        }

        return -1;
    }

    private CompanionConfig? Companion(string name)
    {
        if (name.Length == 0 || Config.Companions is not { } saved)
            return null;

        foreach (var config in saved)
        {
            if (config.Name == name)
                return config;
        }

        return null;
    }

    // ---- who takes which part ----

    private bool look = true;

    /// <summary> Looks at the user, whoever is picked and what they do: enough for the tab to say who may play what. </summary>
    private void See()
    {
        lock (deformer.Gate)
        {
            var own = deformer.LocalName.Length > 0 ? deformer.Find(deformer.LocalName) : null;
            foreach (var member in deformer.Scene)
            {
                if (!member.MadeHere)
                    continue;
                if (member.Runtime.NoAdult ? noPart.Add(member.Name) : member.Present && noPart.Remove(member.Name))
                    look = true;
            }

            Gather();
            // With Entwine off the user is not in the scene, and a moment after it goes on not looked at there yet: then as they are drawn.
            meNoPart = own is { Runtime.Race: not 0 } ? TakesNoPart(own) : deformer.ReadOwnSkeleton(myView, out var small) ? small : null;
            var now = Time();
            var them = BodyOf(with);
            if (look || now - lookedAt > LookEvery || (own?.Runtime.Race ?? 0) != me.Race || (them?.Runtime.Race ?? 0) != other.Race)
            {
                (look, lookedAt) = (false, now);
                var (mine, theirs) = (SideOf(Config.SavedSetup(deformer.LocalName), own, myView),
                    SideOf(with.Joins == AnimJoins.SaysYes ? them?.Runtime.Setup : with.Name.Length > 0 ? Config.SavedSetup(with.Name) : null, them, theirView));
                if (mine != me || theirs != other)
                {
                    (me, other) = (mine, theirs);
                    parts.Clear();
                    fits.Clear();
                    unreadable.Clear();
                }
            }

            (notNow, aloneNot) = (WhyNotNow(own, them), WhyNotNow(own, null));
            if (notNow.Length == 0 && with.Joins == AnimJoins.Summoned && plugin.Companions.Full)
                notNow = NoRoom;
            if (notNow.Length == 0)
                notNow = WhyNotActor(with, own, them);
            pairNot = with.Joins == AnimJoins.SaysYes ? WhyNotPair(with) : string.Empty;
            SeeTheirs();
        }
    }

    /// <summary> Somebody's body as it is drawn takes no part in animations. False as well while it was not looked at yet: nothing is laid on it by then either. </summary>
    private static bool TakesNoPart(SceneMember? member) => member != null && (member.Runtime.NoAdult || member.Runtime.Race != 0 && Bodies.TakesNoPart(member.Runtime.Race));

    private AnimSide SideOf(CharacterSetup? setup, SceneMember? member, SkeletonView view)
    {
        var body = BodyHas.Unknown;
        if (member != null && deformer.ReadSkeleton(member, view))
            body = BodyHas.From(view.Names, member.Runtime.Surface?.ShaftHidden, member.Runtime.NoAdult);

        // One that is not out is most often a copy of the user; what it is shows once it is there.
        var race = member?.Runtime.Race ?? 0;
        return new AnimSide(race, setup?.Role ?? PlayRole.Unset, setup is { RoleGuessed: false } && setup.Role != PlayRole.Unset, body);
    }

    public int Mine(AnimTile tile)
    {
        // The one that plays stays as it is, whatever is learned about the two meanwhile.
        if (round is { } now && now.Tile.Id == tile.Id)
            return now.Mine;
        if ((coming ?? duo) is { Tile: { } on } both && on.Id == tile.Id)
            return both.Duet.Mine;
        return MineOf(tile);
    }

    private int MineOf(AnimTile tile)
    {
        if (tile.Solo)
            return 0;
        if (Config.AnimParts is { Count: > 0 } swapped && Find(tile, swapped.ContainsKey) is { } id)
            return swapped[id] == 1 ? 1 : 0;
        if (!parts.TryGetValue(tile, out var part))
            parts[tile] = part = AnimParts.Of(tile, me, other);
        return part;
    }

    // ---- what may be played ----

    public string WhyNot(AnimTile tile)
    {
        if (tile.Solo)
            return WhyNotAlone(tile);
        if (notNow.Length > 0)
            return notNow;
        if (pairNot.Length > 0)
            return pairNot;
        if (tile.Adult && WhyNotGrown(with) is { Length: > 0 } grown)
            return grown;
        if (unreadable.Contains(tile))
            return NotReadable;
        if (with.Joins == AnimJoins.SaysYes && tooLong.TryGetValue(tile, out var forAll) && (forAll || Pairs?.TakesLong(with.Pair) != true))
            return forAll ? AnimTogether.TooLong : AnimTogether.TooLongForOlder;
        if (!fits.TryGetValue(tile, out var why))
            fits[tile] = why = library != null && RacesFor(tile, Mine(tile)) != null ? string.Empty : NotTheseBodies;
        return why;
    }

    /// <summary> The bodies the two parts are played by, in the order of the parts; null when there is no file for one of them. Where only the user is known, the other one is taken to be whatever
    /// body the animation has a file for. </summary>
    private int[]? RacesFor(AnimTile tile, int mine) => RacesFor(tile, mine, me.Race, with.Name.Length > 0 ? other.Race : 0);

    /// <summary> The same for any two: "own" has the part "mine", and the other one's body is 0 where it is not known. </summary>
    private int[]? RacesFor(AnimTile tile, int mine, int own, int others)
    {
        if (own == 0 || library is not { } from)
            return null;

        if (others != 0)
            return Whole(others);

        if (Whole(own) is { } alike)
            return alike;
        foreach (var race in tile.Anim.Variants.SelectMany(make => make.Parts[1 - mine].Files.Keys).Distinct())
        {
            if (Whole(race) is { } races)
                return races;
        }

        return null;

        int[]? Whole(int theirs)
        {
            int[] races = mine == 0 ? [own, theirs] : [theirs, own];
            return from.FilesFor(tile, races).Files is [not null, not null] ? races : null;
        }
    }

    private const string Stopped = "Entwine stopped after an error. The log says why.", NoCutscene = "Not in a cutscene.";

    /// <summary> What keeps the user from playing anything with this one right now, for a tooltip; empty for nothing. With the gate held. <paramref name="waits"/>: but for what is over in a moment. </summary>
    private string WhyNotNow(SceneMember? own, SceneMember? them, bool waits = false)
    {
        if (!Config.Works)
            return Config.OffWords;
        if (deformer.Fault != null || layer.Failure != null)
            return Stopped;
        if (own is not { Present: true })
            return NotHere;
        if (Busy() is { Not.Length: > 0 } busy && !(waits && busy.Passes))
            return busy.Not;
        if (InCutscene())
            return NoCutscene;
        return IsHeld(own) || them != null && IsHeld(them) ? AnimHold.Words : string.Empty;
    }

    private bool IsHeld(SceneMember member)
        => plugin.Tools?.Held is { On: true } held && held.Has(member.Address, member.Slot.IsSet ? member.Slot.ObjectIndex : -1);

    private static Other Busy()
    {
        if (Plugin.ClientState.IsPvPExcludingDen)
            return Pvp;
        foreach (var (flag, what) in Instead)
        {
            if (Plugin.Condition[flag])
                return what;
        }

        return Other.Nothing;
    }

    internal static bool InCutscene() => !Plugin.ClientState.IsGPosing && Array.Exists(Cutscenes, flag => Plugin.Condition[flag]);

    // ---- playing ----

    public AnimTile? Now => round != null ? round.Tile : (coming ?? duo) is { } both ? both.Tile : sorry?.Tile;

    public AnimState State => round is not { } now ? (coming ?? duo) is not { } both ? AnimState.Nothing : both.Held.Length > 0 ? AnimState.Waiting : AnimState.Playing
        : now.Pair.Length > 0 ? AnimState.Waiting
        : now.Plays || AllThere(now) && (before != null || deformer.Find(deformer.LocalName) is not { Walks: true }) ? AnimState.Playing : AnimState.Waiting;

    public string Words
    {
        get
        {
            if (round is not { } chosen)
                return sorry?.Why ?? ((coming ?? duo) is { } both ? both.Held.Length > 0 ? both.Held : both.Says : string.Empty);

            var there = chosen.Pair.Length == 0 && AllThere(chosen);
            var way = WayOf(chosen);
            var now = (chosen.Tile, State, there, chosen.With, way?.Kilobytes ?? (-1, -1));
            if (now != wordsFor)
            {
                wordsFor = now;
                words = way is { } goes ? goes.All > 0 ? $"Sending {goes.Words}" : "Getting ready"
                    : now.State == AnimState.Waiting ? there ? StandStill : $"Waiting for {chosen.First}"
                    : chosen.With.Length > 0 ? $"{chosen.Tile.Name} with {chosen.With}" : chosen.Tile.Name;
            }

            return words;
        }
    }

    public void Play(AnimTile tile)
    {
        See();
        if (WhyNot(tile).Length > 0 || round?.Tile.Id == tile.Id)
            return;

        var (top, along) = (with.Name, tile.Solo ? ForMeAlone(tile) : string.Empty);
        if (with.Joins == AnimJoins.SaysYes && !tile.Solo)
        {
            AskPair(tile);
            return;
        }

        // Back to the one that still plays, before the other one was ready.
        if (before is { } still && still.Tile.Id == tile.Id)
        {
            (round, before) = (still, null);
            return;
        }

        // A companion is in one animation at a time: the user's counts.
        if (!tile.Solo)
            EndRunOf(with.Name);

        // What plays goes on until this one is ready to take its place.
        before = round is { Plays: true } ? round : before;
        round = new Round { Tile = tile, With = tile.Solo ? string.Empty : with.Name, Along = along, OnTop = top, Mine = Mine(tile), Since = Time() };
        sorry = null;
        lock (deformer.Gate)
            layer.Ask();
        ends.Choose();
        lastTick = Time();
        FileLog.Write(tile.Solo ? $"animations: {Called(tile)} is chosen, for you alone{(along.Length > 0 ? $"; {along} dances along where it stands" : string.Empty)}"
            : $"animations: {Called(tile)} is chosen, {(with.Name.Length > 0 ? $"with {with.Name}" : "alone")}; you are {(round.Mine == 0 ? "the first" : "the second")} of the two");
        if (!tile.Solo && with.Joins == AnimJoins.Summoned && Companion(with.Name) is { } config)
            plugin.Companions.AskSummon(config);
    }

    /// <summary> An animation as the log names it: one for adults by the name that says nothing. </summary>
    private static string Called(AnimTile tile) => tile.Adult ? $"\"{(tile.Anim.Cover.Length > 0 ? tile.Anim.Cover : "one for adults")}\"" : $"\"{tile.Name}\"";

    public void Stop()
    {
        // What plays with the pair goes on without that question.
        if (round is { Pair.Length: > 0 })
            TakeBack("taken back");
        else if (StillOwn is { } still)
        {
            // Nor does what they play by themself or with somebody else end, while the companion for the next one is still on its way.
            BackTo(still);
        }
        else
            StopAll("stopped by hand");
    }

    /// <summary> What was chosen last is taken back before it began, and what still plays goes on. </summary>
    private void BackTo(Round still)
    {
        FileLog.Write($"animations: {Called(round!.Tile)} is taken back, and {Called(still.Tile)} goes on");
        (round, before) = (still, null);
    }

    public void StopAll(string why) => StopAll(why, byHand: true);

    private void StopAll(string why, bool byHand)
    {
        End(why);
        EndDuo(why, byHand: byHand);
    }

    /// <summary> It is over: both go back softly, or <paramref name="atOnce"/>, and the companion to where it stood. </summary>
    private void End(string why, bool atOnce = false)
    {
        if (round is { Pair.Length: > 0 })
            TakeBack(why);
        if (round is not { } was)
            return;

        FileLog.Write($"animations: {Called(was.Tile)} is over: {why}");
        if ((before ?? was) is { Plays: true } played)
            KeepLast(played, why);
        KeepApart(Time(), atOnce: true);
        (round, before) = (null, null);
        plugin.Companions?.AskWithYou(string.Empty);
        plugin.Companions?.AskStay(string.Empty);
        lock (deformer.Gate)
        {
            if (atOnce)
                layer.Drop();
            else
                layer.Stop();
        }
    }

    public void Swap()
    {
        if (round == null && (coming ?? duo) is { } both)
        {
            // Pairing says so to both screens, and the bodies follow what it says.
            if (both.Tile is { } mine)
                Keep(mine, 1 - both.Duet.Mine);
            Pairs?.Swap();
            return;
        }

        if (round is not { Pair.Length: 0, Tile.Solo: false } now)
            return;

        now.Mine = 1 - now.Mine;
        now.Work = null;
        Keep(now.Tile, now.Mine);
        FileLog.Write($"animations: the two change parts in {Called(now.Tile)}; you are {(now.Mine == 0 ? "the first" : "the second")} now");
    }

    /// <summary> Which part the user has in this one from now on: they said so themselves. </summary>
    private void Keep(AnimTile tile, int mine)
    {
        var kept = Config.AnimParts ??= new Dictionary<string, int>(StringComparer.Ordinal);
        kept.Remove(Find(tile, kept.ContainsKey) ?? tile.Id);
        kept[tile.Id] = mine;
        fits.Clear();
        Config.Save();
    }

    /// <summary> Where the sounds of an animation go; null for nowhere. </summary>
    public Sound.ISoundOut? SoundOut { get; set; }

    private readonly AnimSounds sounds = new();
    private Footsteps? footsteps;
    private int groundsSaid;

    /// <summary> What the game says of the ground under a place; for the offline preview, which has no ground. </summary>
    internal Func<Vector3, ulong>? PretendGround { get; set; }

    /// <summary> A foot of somebody in the animation comes down where they are drawn: what that sounds like there, or null. On the game's main thread. </summary>
    private Task<Sound.ModSound?>? StepOn(int person, Vector3 at)
    {
        var ground = Footsteps.GroundOf(PretendGround?.Invoke(at) ?? GameGround(at));
        if ((groundsSaid & 1 << ground) == 0)
        {
            groundsSaid |= 1 << ground;
            FileLog.Write($"animations: steps on the game's ground {ground}{(Footsteps.FileOf(ground, 101).Length == 0 ? ", which has no sound" : string.Empty)}");
        }

        footsteps ??= new Footsteps(path =>
        {
            // With a mod for steps on it is that one's, as for every other step of the user's.
            var file = PretendFile == null ? AskFileFor(path) : path;
            return Path.IsPathRooted(file) && File.Exists(file) ? () => File.ReadAllBytes(file) : () => OfGame(path);
        });
        return footsteps.On(ground, layer.BodyOf(person), Time());
    }

    /// <summary> So far down the ground is looked for, in metres. </summary>
    private const float GroundWithin = 3f;

    private static ulong GameGround(Vector3 at)
    {
        try
        {
            return FFXIVClientStructs.FFXIV.Common.Component.BGCollision.BGCollisionModule.RaycastMaterialFilter(at, -Vector3.UnitY, out var hit, GroundWithin) ? hit.Material : 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary> Where the effects of an animation go; null for nowhere. </summary>
    public IEffectOut? EffectOut { get; set; }

    private readonly AnimEffects effects = new();

    /// <summary> Every frame on the game's main thread, after the companions were looked after. </summary>
    public void Tick()
    {
        var now = Time();
        var dt = Math.Clamp((now - lastTick) / 1000f, 0f, 0.25f);
        lastTick = now;
        if (opened || now - readAt < ClosedAfter && now - openedAt > ModsEvery)
        {
            OpenLibrary(onlyMods: !opened);
            (opened, openedAt) = (false, now);
        }

        if (sorry is { } said && now - said.At > SaidFor)
            sorry = null;

        if (EffectOut != null && effectShare == null)
            ownEffects = (effectShare = new EffectShare(EffectOut)).Take();
        effects.Tick(layer, deformer.Gate, EffectOut != null ? ownEffects : null, Config.AdultContent, dt, Config.AnimEffects);
        sounds.Steps ??= StepOn;

        // Standing still outside is off the moment its switch is, also in the middle of one; and with a pair theirs counts the same.
        var pauses = Config is { AnimPauses: true, AdultContent: true, IntimateMode: true } && ((coming ?? duo) is not { } two || Pauses(two.Duet.Pal));
        lock (deformer.Gate)
            layer.Pauses = pauses;
        sounds.Tick(layer, deformer.Gate, SoundOut, !Config.AnimSounds || duo is { TheirMods: true } && !Config.AdultContent, dt, effects);
        TickLones(now, dt);

        SayNotes();
        KeepApart(now);
        TickPortraits(now);
        TickPairs(now, dt);
        TickActors(now - readAt < ClosedAfter);
        TickRuns(now, dt);
        if (round == null && (coming ?? duo) == null && now - readAt > ClosedAfter)
            return;

        See();
        if (round is not { } chosen)
            return;
        if (chosen.Pair.Length > 0)
        {
            if (Pairs is { } pairs)
                TickAsk(chosen, pairs, now, dt);
            return;
        }

        var (sees, adult) = (Sees(chosen), chosen.Tile.Adult || before is { Tile.Adult: true });
        if (ends.Why(sees, dt, chosen.Plays || before != null, adult) is { Length: > 0 } why)
        {
            End(why, atOnce: adult && !sees.Adult);

            // Somebody was waited for in vain, or cannot play along at all: nobody would know why nothing comes of the click.
            if (why == AnimEnds.NotCome)
                sorry = (chosen.Tile, Companion(chosen.With) is { } config && plugin.Companions.View(config).Note is { Length: > 0 } note ? note : $"{chosen.First} could not come.", now);
            else if (sees.NoPart && meNoPart == false)
                sorry = (chosen.Tile, $"Not with {chosen.First}.", now);
            return;
        }

        bool far;
        lock (deformer.Gate)
            far = before == null && chosen.Plays && IsActor(chosen.With) && layer.Guest.TooFar;
        if (far)
        {
            End("the one cannot be drawn so far from where they are");
            sorry = (chosen.Tile, FarActor, now);
            return;
        }

        KeepAlong(chosen);
        FollowPicks(chosen);
        Prepare(chosen, sees);
        if ((before ?? round) is { Plays: true, With.Length: > 0 } shown)
            plugin.Companions.AskWithYou(IsActor(shown.With) ? string.Empty : shown.With);
        AskAlong();
    }

    /// <summary> Everybody it is played by is there: the companion is out, drawn and out of what it played without the user, or it is for the user alone. </summary>
    private bool AllThere(Round now)
        => now.With.Length == 0 || !InRun(now.With) && IsOut(now.With);

    private AnimSees Sees(Round now)
    {
        lock (deformer.Gate)
        {
            if (now.Pair.Length > 0)
                return Sees(BodyOf(now.Person), false, waits: true);

            var them = now.With.Length > 0 ? deformer.Find(now.With) : null;
            var there = ViewOf(now.With);
            var alone = now.With.Length == 0;
            return Sees(them, (before ?? now).Plays) with
            {
                OtherHere = alone || them is { Present: true }, OtherOut = alone || there.Out || there.ComingBack || Time() - now.Since < OnItsWay, OtherComes = there.ComingBack || !there.Drawn,
            };
        }
    }

    /// <summary> What is seen of the user, and of what matters of the other one whoever that is. With the gate held. <paramref name="waits"/>: nothing plays yet, so what is over in a moment does not count. </summary>
    private AnimSees Sees(SceneMember? them, bool plays, bool waits = false)
    {
        var own = deformer.Find(deformer.LocalName);
        var busy = Busy();
        return new AnimSees
        {
            On = Config.Works, Adult = Config.AdultContent,
            Broke = deformer.Fault != null || layer.Failure != null ? "Entwine stopped after an error" : plays && !layer.Plays ? "Entwine let go of every bone" : string.Empty,
            Busy = waits && busy.Passes ? string.Empty : busy.Does, Cutscene = InCutscene(), Posing = Plugin.ClientState.IsGPosing, Walks = own is { Walks: true }, MayWalk = Config.AnimWalks, Place = own?.Place ?? new System.Numerics.Vector3(float.NaN),
            Loop = own?.LoopName ?? string.Empty, Once = own?.EmoteTimeline ?? 0,
            Held = own != null && IsHeld(own) || them != null && IsHeld(them),
            MeHere = own is { Present: true }, NoPart = TakesNoPart(own) || TakesNoPart(them),
        };
    }

    /// <summary> Brings what was chosen to the bodies, a step at a time: they are looked at, the files are opened for them on a worker, and then the two begin. The same again when the parts
    /// were swapped, or a body has become another one. </summary>
    private void Prepare(Round now, in AnimSees sees)
    {
        lock (deformer.Gate)
        {
            var anew = now is { Plays: true, Work: null, Bodies: not null } && layer.Another;
            if (anew)
            {
                FileLog.Write($"animations: one of the two has another body now, so {Called(now.Tile)} is made to measure anew");
                now.Bodies = null;
            }

            if (now.Bodies == null)
            {
                if (!AllThere(now))
                    return;

                // Asked again as well where the layer forgot it, as it does when Entwine lets go of every bone.
                if (anew || !layer.Asks)
                    layer.Ask(Who(now));
                now.Bodies = layer.TakeSeen();
                if (now.Bodies == null)
                    return;
                (now.Work, needs) = (null, true);

                // Now that both are there it is known what they are: only then it is settled who takes which part.
                look = true;
                See();
                if (!now.Plays)
                    now.Mine = MineOf(now.Tile);
            }
        }

        if (now.Work == null && (needs || !now.Plays || now.Mine != playing))
        {
            needs = false;
            var (tile, mine, bodies, from) = (now.Tile, now.Mine, now.Bodies, library!);
            LearnPicks(from, tile, now: true);
            now.Work = Task.Run(() => Open(from, tile, mine, bodies) with { Choice = ChoiceIn(from, tile, mine, bodies) });
        }

        // Somebody who still walks begins once they stand.
        if (now.Work is not { IsCompleted: true } work || sees.Walks && !now.Plays && before == null)
            return;

        // An actor is only drawn where the user is, and not before whoever was drawn there last is back in their place.
        if (!now.Plays && before == null && IsActor(now.With) && !layer.Guest.FreeFor(now.With))
            return;

        now.Work = null;
        var made = work.IsCompletedSuccessfully ? work.Result : new Opened(now.Mine, now.Bodies!, null, string.Empty, work.Exception != null ? Kind(work.Exception) : "it was called off");
        if (made.Cast == null)
            CannotPlay(now, made);
        else if (made.Mine == now.Mine)
            Begin(now, made, sees);
    }

    /// <summary> What the two play has to be opened anew; and which part of it the user has on the bodies now. </summary>
    private bool needs;
    private int playing = -1;

    private void Begin(Round now, Opened made, in AnimSees sees)
    {
        var who = Who(now)[..made.Cast!.Count];
        if (who.Length < 2 && now.Along.Length > 0)
            (now.CannotAlong, now.Along) = (now.Along, string.Empty);
        var goesOn = now.Plays;
        var (again, dances) = (goesOn && now.Again, now.Tile.Solo);
        (now.Choice, now.Again) = (made.Choice, false);
        var spots = now.With.Length > 0 ? new AnimSpots(made.Mine, false, ApartIn(now.Tile), Either: true, Host: OwnIn(now.Tile)) : new AnimSpots(made.Mine, false, default);
        if (!goesOn)
            KeepApart(Time(), atOnce: true);
        lock (deformer.Gate)
        {
            var iGive = (made.Mine == 0) == (now.Tile.Anim.Parts[0].Side != PartSide.Takes);
            spots = StandsOut(spots, made.Out, now.With, iGive ? deformer.LocalName : now.With);
            // With another song a dance begins again, or the two would not be in time. Two who are in something go on, and hear it from the next round on.
            layer.Begin(made.Cast!, who, made.Bodies, goesOn && !(again && dances), at: again && dances ? 0.0 : null, spots: spots);
            if (again && !dances)
                layer.SoundsAnew();
            layer.Apart.Shared = false;
            layer.Meant(now.With.Length > 0 ? made.Opening : string.Empty, iGive ? deformer.LocalName : now.With, iGive ? now.With : deformer.LocalName);
            layer.Along = now.Tile.Solo;
            if (IsActor(now.With))
                layer.Guest.Begin(deformer.LocalName, now.With, layer.OnFeet(now.With));
            else
                layer.Guest.Stop();
        }

        (now.Plays, playing) = (true, made.Mine);
        if (goesOn)
            return;

        WatchApart(now.With.Length > 0 ? now.Tile : null, spots.Apart, spots.Host);

        // One that takes the place of another goes on from where that began: the user has not moved since.
        if (before == null)
            ends.Begin(sees);
        before = null;

        // Who is the first to offer the next time that nobody is out.
        var news = KeepLately(now.Tile);
        if (now.With.Length > 0 && Config.AnimWith != now.With && !IsActor(now.With))
            (Config.AnimWith, news) = (now.With, true);
        if (news)
            Config.Save();

        FileLog.Write($"animations: {Called(now.Tile)} plays{(made.Opening.Length > 0 ? $", made for the {PartTemplates.Find(made.Opening)?.Label.ToLowerInvariant()}" : string.Empty)}{WaitsWords(spots)}");
        SayFaces(made.Cast!);
    }

    /// <summary> For the log: that it stands still as it begins, and at which moment of it. </summary>
    private static string WaitsWords(in AnimSpots spots)
        => spots is { Held: true, Out: { } at } ? FormattableString.Invariant($"; it stands still {at:F2} s in, {spots.Gives} as the animation has it there, until a place is picked") : string.Empty;

    /// <summary> How two begin an animation that can stand still outside: held there until a place is picked, unless one is picked already.
    /// "at" is that moment, null for none. "both": with a pair, their screen stands still too. </summary>
    private AnimSpots StandsOut(AnimSpots spots, double? at, string with, string gives, bool both = true)
    {
        if (at == null || with.Length == 0 || !both || deformer.OutsideOf(with, gives) is not { } outside)
            return spots;

        return spots with { Out = at, Held = !deformer.PlacePicked(with), Gives = outside };
    }

    private void CannotPlay(Round now, Opened made)
    {
        FileLog.Write($"animations: {Called(now.Tile)} cannot be played{(now.Plays ? " that way round" : string.Empty)}: {made.Why}");
        if (now.Plays && playing >= 0 && playing != now.Mine)
        {
            // Only the other way round there is none: it goes on as it was.
            now.Mine = playing;
            Keep(now.Tile, playing);
            return;
        }

        unreadable.Add(now.Tile);
        if (before is { } was)
        {
            (round, before) = (was, null);
            return;
        }

        End("it cannot be played");
        sorry = (now.Tile, NotReadable, Time());
    }

    /// <summary> What became of the faces and the lips that an animation brings itself, for the log: no mod and no file is named. </summary>
    private static void SayFaces(IReadOnlyList<FittedMotion> cast)
    {
        for (var i = 0; i < cast.Count; i++)
        {
            if (cast[i].Motion.MovesSaid is { Length: > 0 } said)
                FileLog.Write($"animations: face of {(i == 0 ? "the first" : "the second")}: {said}");
        }
    }

    /// <summary> On a worker: finds the files for the bodies, reads the movements out of them and makes them to measure. </summary>
    private Opened Open(AnimLibrary from, AnimTile tile, int mine, AnimBody[] bodies)
    {
        if (tile.Solo)
            return OpenAlone(from, tile, bodies);

        var all = bodies;
        if (bodies.Length < tile.People)
        {
            // Alone, the other part is still opened, for a body it has a file for: how the two were made to stand together says where the user is.
            var mates = new[] { bodies[0].Bones.Model }.Concat(tile.Anim.Variants.SelectMany(make => make.Parts[1 - mine].Files.Keys)).Distinct();
            foreach (var race in mates)
            {
                int[] races = mine == 0 ? [bodies[0].Bones.Model, race] : [race, bodies[0].Bones.Model];
                if (from.FilesFor(tile, races).Files is not [not null, not null] || BodyOf(race) is not { } bones)
                    continue;
                all = [bodies[0], new AnimBody(bones, 1f, true)];
                break;
            }
        }

        var cast = AnimCast.Open(from, tile, all, mine == 0 ? [0, 1] : [1, 0], BodyOf, out var why);
        if (cast == null)
            return new Opened(mine, bodies, null, string.Empty, why);

        int[] order = mine == 0 ? [all[0].Bones.Model, all[1].Bones.Model] : [all[1].Bones.Model, all[0].Bones.Model];
        return new Opened(mine, bodies, cast.Take(bodies.Length).ToArray(), AnimParts.OpeningOf(tile.Anim, from.FilesFor(tile, order).Make), string.Empty,
            bodies.Length == 2 && tile.Adult ? OutMoment.Of(cast, bodies) : null);
    }

    /// <summary> What was picked for the bodies it was opened for. </summary>
    private static TileChoice ChoiceIn(AnimLibrary from, AnimTile tile, int mine, AnimBody[] bodies)
    {
        var (own, theirs) = (bodies[0].Bones.Model, bodies.Length > 1 ? bodies[1].Bones.Model : 0);
        var choice = from.ChoiceOf(tile, tile.Solo ? (own, 0) : mine == 0 ? (own, theirs) : (theirs, own));
        from.Keep(tile, choice);
        return choice;
    }

    // ---- the end of it all ----

    private void OnZone(uint territory) => Leave("a change of zone");

    private void OnLogout(int type, int code)
    {
        Leave("you logged out");
        (picked, last) = (false, null);
    }

    /// <summary> The bodies are gone, so there is no way back to show. </summary>
    private void Leave(string why)
    {
        End(why);
        LeavePairs(why);
        LeaveLones();
        LeaveRuns(why);
        lock (deformer.Gate)
            layer.Drop();
    }

    /// <summary> Something in here went wrong: what plays ends, and the rest goes on. </summary>
    public void Fail()
    {
        StopAll("an error", byHand: false);
        EndRuns("an error");
    }

    public void Dispose()
    {
        Plugin.ClientState.TerritoryChanged -= OnZone;
        Plugin.ClientState.Logout -= OnLogout;
        Leave("Entwine closed");
        library?.Dispose();
        cues?.Dispose();
    }
}
