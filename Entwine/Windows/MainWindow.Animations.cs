using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Anims;

namespace Entwine.Windows;

/// <summary> Animations: a card that says who plays what, and under it a folder for each kind there is, every one with a moving picture out of it. A click on a folder opens it, and then it is
/// nothing but moving previews: the tile clicked is the one that plays. </summary>
internal sealed partial class MainWindow
{
    /// <summary> Previews that move on in one frame, besides the one that plays and the one under the mouse. Where more are on the screen they take turns, so a large window costs hardly more than a small one. </summary>
    private const int MostMoving = 12;

    /// <summary> Tiles whose figures are kept; the ones out of view go first. </summary>
    private const int MostFigures = 96;

    /// <summary> How much taller a tile is than wide. </summary>
    private const float TileTall = 1.2f;

    /// <summary> Seconds a preview takes to come up once it is there. </summary>
    private const float FigureFade = 0.15f;

    /// <summary> The figures of one tile: from where they are seen, and how they were drawn last. Its clips come in the order of the animation's parts, whoever the user is. </summary>
    private sealed class AnimFigure
    {
        public readonly FigureShape Shape = new();

        /// <summary> The same people as themselves. </summary>
        public readonly Portraits.BodyFigure Themselves = new();
        private AnimPicture? picture;
        public Vector2 Room;
        public int Made = -1, Seen;
        public float There;

        private volatile PairView? view;
        private volatile IReadOnlyList<PreviewClip>? clips;

        public PairView? View => view;

        /// <summary> What it shows, for whoever is to be shown as themselves. </summary>
        public AnimPicture PictureOf(AnimTile tile) => ReferenceEquals(picture?.Tile, tile) ? picture! : picture = AnimPicture.Of(tile);

        /// <summary> Other clips: from where to look at them takes a moment to work out, so that is done aside. </summary>
        public void Take(IReadOnlyList<PreviewClip> given, AnimTile tile) => Take(given, tile.OwnSpots, tile.Anim.Place);

        public void Take(IReadOnlyList<PreviewClip> given, bool ownSpots, AnimPlace place)
        {
            if (!Same(given, clips))
                Look(clips = given, ownSpots, place);
        }

        /// <summary> By the clips in it: the list itself may be made anew each time it is asked for. </summary>
        private static bool Same(IReadOnlyList<PreviewClip> given, IReadOnlyList<PreviewClip>? known)
        {
            if (known == null || given.Count != known.Count)
                return false;
            for (var i = 0; i < given.Count; i++)
                if (!ReferenceEquals(given[i], known[i]))
                    return false;
            return true;
        }

        private void Look(IReadOnlyList<PreviewClip> given, bool spots, AnimPlace place) => Task.Run(() =>
        {
            var made = new PairView(given, spots, place);
            if (ReferenceEquals(given, clips))
                view = made;
        });
    }

    /// <summary> What goes on while the tab is drawn. </summary>
    private readonly record struct AnimNow(IAnimStage Stage, AnimTile? On, AnimState State, AnimPerson With)
    {
        public bool Waiting => State == AnimState.Waiting;
        public bool Alone => With.Joins == AnimJoins.Alone;

        /// <summary> A companion has the user's place: what is seen here is theirs, and the user's own goes on beside it. </summary>
        public bool Led => Stage.Lead.Name.Length > 0;
        public bool Is(AnimTile tile) => Same(On, tile);

        /// <summary> The colour of the user and of the other one, in a tile or in what goes on: the giver's and the receiver's, as on Body and Overview. </summary>
        public Vector4 Mine(AnimTile? tile) => Ui.RoleColour(Stage.Gives(tile) ? 1 : 2);
        public Vector4 Theirs(AnimTile? tile) => Ui.RoleColour(Stage.Gives(tile) ? 2 : 1);

        /// <summary> What stands under a tile: its name, or what it waits for, or for a moment why it came to nothing. </summary>
        public string Under(AnimTile tile) => State != AnimState.Playing && Same(Stage.Now, tile) && Stage.Words is { Length: > 0 } words ? words : tile.Name;

        private static bool Same(AnimTile? one, AnimTile tile) => one != null && (ReferenceEquals(one, tile) || one.Id == tile.Id);
    }

    /// <summary> For the offline checks: while not null, where things are in the tab, as last drawn. </summary>
    internal sealed class AnimsSeen
    {
        public readonly List<(string Name, Vector2 Min, Vector2 Max)> Tiles = new();
        public readonly List<(string Name, Vector2 Middle)> Narrows = new();
        public Vector2 Lead, Who, WhoEnd, Swap, End, Search, Close, Back, BackStart, BackEnd, Shot, Record, Tools, Again, MainAt, Adjust, Picks, TakeBack;

        /// <summary> What the button at the end of the card is called, what the card names, and what it says behind that. </summary>
        public string Main = string.Empty, Title = string.Empty, Said = string.Empty;

        /// <summary> The others who play meanwhile, as the small faces on the card have them, and where each is. </summary>
        public readonly List<(string One, string Other, string Title, Vector2 Middle)> Besides = new();

        /// <summary> Which animation is the picture of each folder, and whether it is there to be seen. </summary>
        public readonly List<(string Folder, string Name, bool There)> Pictures = new();

        /// <summary> What stands under each folder: its name, as much of that as is to be read, and how many there are where that is said. </summary>
        public readonly List<(string Name, string Shown, string Count)> Named = new();
        public string Quiet = string.Empty;

        /// <summary> What was said last of where the tile under the mouse is from: its mod, and its option after a bar. </summary>
        public string From = string.Empty;

        /// <summary> What the tile under the mouse says besides its name. </summary>
        public string Note = string.Empty;

        /// <summary> Whose settings are open, empty for none; every option in there with its setting and whether it is on; and the tiles that have the sign for them. </summary>
        public string PicksOf = string.Empty;
        public Vector2 PicksClose;
        public readonly List<(string Setting, string Name, bool On, Vector2 Middle)> Options = new();
        public readonly List<string> Signs = new();
    }

    internal static AnimsSeen? AnimSeen { get; set; }

    private readonly Dictionary<object, AnimFigure> animFigures = new(ReferenceEqualityComparer.Instance);
    private readonly List<object> animGone = new();

    /// <summary> All tiles in the order they have on the wall, and which of them are shown: those of the open folder, or what a search leaves of all. </summary>
    private readonly List<AnimTile> animWall = new();
    private readonly List<int> animFound = new();

    /// <summary> The stage's list the wall was made from, and a later one that has the same tiles in another order. </summary>
    private IReadOnlyList<AnimTile>? animTaken, animReordered;
    private AnimTile? animFoundOn;
    private (string Search, AnimFolder Folder, AnimWays Only) animFoundFor = (string.Empty, AnimFolder.None, AnimWays.None);
    private bool animFoundOld = true;
    private int animOnAt = -1;

    /// <summary> For how long the second click of a double click may come, in seconds. </summary>
    private const double SwapWaits = 0.4;

    /// <summary> When and where a folder was opened or left. For as long after that a click at the same place is the second one of a double click, and meant for nothing the first one brought there. </summary>
    private (double At, Vector2 Where) animTurned = (double.MinValue, default);
    private bool SecondClick => ImGui.GetTime() - animTurned.At < SwapWaits && Vector2.Distance(ImGui.GetMousePos(), animTurned.Where) < 12f * Theme.Scale;

    private string animSearch = string.Empty;
    private bool animToTop;

    /// <summary> How far down the wall was, and of which folder and choice, before anything was typed into the search: closing it leads back there. </summary>
    private (AnimFolder Folder, AnimWays Only, float Y) animDown;
    private int animFrame = -2, animSeenNow, animEvery = 1, animLeft;
    private float animClock;

    /// <summary> One folder as it is drawn: which tiles are in it, by their places in <see cref="animWall"/>, and which of those is its picture. </summary>
    private sealed class AnimCard(AnimFolder folder, string name)
    {
        public readonly AnimFolder Folder = folder;
        public readonly string Name = name;
        public readonly List<int> In = new();
        public int Picture;
        public string Count = string.Empty;

        /// <summary> The id of its picture: that stays while others come and go. </summary>
        public string Shows = string.Empty;

        /// <summary> Seconds the mouse rests on it, and it leafs through what is in it; or seconds without a picture. </summary>
        public float Rested;
    }

    /// <summary> Every folder there can be, in the order they are shown; one with nothing in it is not. </summary>
    private readonly AnimCard[] animCards =
    [
        new(AnimFolder.Loved, "Loved"), new(AnimFolder.Lately, "Last played"), new(AnimFolder.Cuddles, "Cuddles"),
        new(AnimFolder.Standing, "Standing"), new(AnimFolder.Carrying, "Carrying"), new(AnimFolder.Sitting, "Sitting"), new(AnimFolder.OneLies, "One lying down"),
        new(AnimFolder.BothLie, "Both lying down"), new(AnimFolder.Seat, "Chair or bench"), new(AnimFolder.Bed, "In bed"),
        new(AnimFolder.Dances, "Dances"), new(AnimFolder.Solo, "Solo"), new(AnimFolder.Own, "Test animations"),
    ];

    /// <summary> The ones shown; none while there are too few animations for folders, and then they are all on one wall. </summary>
    private readonly List<AnimCard> animFolders = new();
    private bool animFoldersOld = true;
    private IReadOnlyList<AnimTile>? animLately;
    private AnimTile? animFoldersOn;

    /// <summary> The open folder and what it is narrowed to. Both stay whatever plays and with whom, until the user goes back. </summary>
    private AnimFolder animFolder;
    private AnimWays animOnly;

    /// <summary> The open one; null while all of them are shown, or none. </summary>
    private AnimCard? OpenCard => animFolder != AnimFolder.None && animFolders.Count > 0 ? Card(animFolder) : null;

    /// <summary> What a folder can be narrowed to, one at a time. </summary>
    private static readonly (AnimWays Way, string Name)[] Ways =
        [(AnimWays.None, "All"), (AnimWays.Facing, "Face to face"), (AnimWays.Behind, "From behind"), (AnimWays.Calm, "Calm"), (AnimWays.Lively, "Lively")];

    /// <summary> What the open folder offers of these, with how many are left of it. </summary>
    private readonly List<(AnimWays Way, string Name, string Count)> animWays = new();

    /// <summary> The same for the bar: the names, how many are left of each, and that of the whole folder alone. </summary>
    private string[] animWayNames = [], animWayCounts = [], animWayFirst = [];

    /// <summary> So many animations are one wall without folders; a folder with so many is not narrowed any further; and with fewer than the last there is neither a choice nor a folder for a place. </summary>
    private const int FewTiles = 24, FewInFolder = 24, FewInWay = 4;

    /// <summary> How low a folder can get before they are scrolled instead, and how wide the only few there are. </summary>
    private const float LeastFolder = 90f, WidestFolder = 300f;

    /// <summary> And how narrow one can be for the longest of their names. </summary>
    private const float NarrowestFolder = 106f;

    /// <summary> Seconds until a folder under the mouse shows the next one in it. </summary>
    private const float LeafEvery = 1.3f;

    /// <summary> The first time the folders wait for their pictures, for so many seconds at the most: they come all at once, and none of them with nothing in it. </summary>
    private const float MostWaited = 0.5f;
    private float animWaited;

    private bool Typed => !string.IsNullOrWhiteSpace(animSearch);

    private void DrawAnimationsTab()
    {
        if (AnimSeen is { } seen)
        {
            seen.Tiles.Clear();
            seen.Narrows.Clear();
            seen.Pictures.Clear();
            seen.Named.Clear();
            seen.Options.Clear();
            seen.Signs.Clear();
            seen.PicksOf = string.Empty;
            (seen.Swap, seen.End, seen.Back, seen.TakeBack, seen.Quiet, seen.Note) = (default, default, default, default, string.Empty, string.Empty);
            (seen.Search, seen.Close) = (default, default);
        }

        if (plugin.Animations is not { Tab: var stage })
        {
            AnimWords("Animations are not there right now.");
            return;
        }

        GatherWall(stage);
        var now = NowOn(stage);
        GatherFolders(now);
        DrawAnimCard(now);

        // A click on the card counts at once, also one that puts somebody else in the user's place.
        now = NowOn(stage.Tab);
        GatherFolders(now);

        // All of it under the card is a part of its own: where that has to be scrolled, the card with Stop stays as it is.
        Ui.BeforePages(UnderCard);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var there = ImGui.BeginChild(UnderCard, Vector2.Zero, false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (there)
        {
            DrawUnderCard(now);
            Ui.AfterPages(UnderCard);
        }

        ImGui.EndChild();
    }

    private const string UnderCard = "under-card";

    private void DrawUnderCard(in AnimNow now)
    {
        animPages.Follow(AnimPages, AnimHome);
        if (animPages.Shows(Topic.AnimOptions))
            DrawAnimOptions();
        if (animPages.Shows(Topic.Home))
            DrawAnimHome(now);
        if (animPages.BeginNext(out var next))
        {
            if (next == Topic.Home)
                DrawAnimHome(now);
            else
                DrawAnimOptions();
            animPages.EndNext();
        }
    }

    /// <summary> As high as this the folders or the wall are in the lowest window; what is under the card is scrolled then. </summary>
    private const float LeastUnder = 130f;

    /// <summary> What a click was on is gone or elsewhere now: for a moment the second click of a double click is meant for nothing that stands there instead. </summary>
    private void Turned() => animTurned = (ImGui.GetTime(), ImGui.GetMousePos());

    /// <summary> The folders are in sight, and not one that is open or what a search finds. </summary>
    private bool ShowsFolders => animFolders.Count > 0 && animFolder == AnimFolder.None && !Typed;

    private static AnimNow NowOn(IAnimStage stage)
    {
        var state = stage.State;
        return new AnimNow(stage, state == AnimState.Nothing ? null : stage.Now, state, stage.With);
    }

    /// <summary> Everything under the card: the way back and the search, what an open folder is narrowed to, and the folders or the wall with the panel beside them. </summary>
    private void DrawAnimHome(in AnimNow now)
    {
        // A click on the way back, or an emptied search, counts at once.
        DrawAnimNav();
        GatherFolders(now);
        var folders = ShowsFolders;
        if (!folders)
        {
            if (!Typed)
                DrawAnimWays();
            GatherFound(now);
        }

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var (from, room, scale) = (ImGui.GetCursorScreenPos(), ImGui.GetContentRegionAvail(), Theme.Scale);
        room.Y = MathF.Max(room.Y, LeastUnder * scale);
        var picks = folders && !(animPicksCard && animPicks.Length > 0) ? 0f : PicksWidth(room.X, scale);
        var shown = ImGui.BeginChild(folders ? "folders" : "wall", new Vector2(room.X - picks, room.Y), false, ImGuiWindowFlags.None);
        ImGui.PopStyleVar();
        if (shown && folders)
            DrawAnimFolders(now);
        else if (shown)
            DrawAnimWall(now);
        ImGui.EndChild();
        if (picks > 0f)
            DrawAnimPicks(now, new Vector2(from.X + room.X - picks + ChoicesGap * scale, from.Y), new Vector2(picks - ChoicesGap * scale, room.Y), scale);
    }

    // ---- which tiles ----

    /// <summary> Takes the stage's list. While the tab stays open a list with the same tiles in another order waits until it is opened again: a heart never moves a tile away under the mouse. </summary>
    private void GatherWall(IAnimStage stage)
    {
        var frame = ImGui.GetFrameCount();
        var opened = frame - animFrame is not (0 or 1);
        animFrame = frame;
        animFoldersOld |= opened;
        var tiles = stage.Tiles;
        if (ReferenceEquals(tiles, animTaken) || ReferenceEquals(tiles, animReordered) && !opened)
            return;

        if (!opened && SameTiles(tiles))
        {
            animReordered = tiles;
            return;
        }

        (animTaken, animReordered, animFoundOld, animFoldersOld) = (tiles, null, true, true);
        animWall.Clear();
        animWall.AddRange(tiles);
    }

    private AnimCard Card(AnimFolder folder) => animCards[(int)folder - 1];

    /// <summary> Puts the tiles into their folders, when any of that changed. While one is open nothing in it moves: a heart given there, or what was played, counts from when the folders are seen again. </summary>
    private void GatherFolders(in AnimNow now)
    {
        var lately = now.Stage.Lately;
        if (!animFoldersOld && (animFolder != AnimFolder.None || ReferenceEquals(lately, animLately) && ReferenceEquals(now.On, animFoldersOn)))
            return;

        (animFoldersOld, animFoundOld, animLately, animFoldersOn) = (false, true, lately, now.On);
        animFolders.Clear();
        animWays.Clear();
        foreach (var card in animCards)
            card.In.Clear();
        if (animWall.Count <= FewTiles)
        {
            // With none at all, as between two zones, the open folder is only away for a moment.
            if (animWall.Count > 0)
                (animFolder, animOnly) = (AnimFolder.None, AnimWays.None);
            return;
        }

        // Everyday ones for two are the cuddles; where there are many of them and no others they are sorted by how the two are, as those would be. For one person they have folders of their own.
        var (places, couples) = (new Dictionary<string, int>(StringComparer.Ordinal), animWall.Count(static tile => !tile.Solo && !OwnAnims.Is(tile)));
        var mixed = couples <= FewTiles || animWall.Exists(static tile => tile is { Adult: true, Solo: false });

        // Whoever looks for a carry looks for all of them, everyday ones too. With next to none they are where they would be without that folder.
        var carries = animWall.Count(static tile => tile.Kind.Folder == AnimFolder.Carrying && !OwnAnims.Is(tile)) >= FewInWay;
        for (var i = 0; i < animWall.Count; i++)
        {
            var tile = animWall[i];
            places[tile.Id] = i;
            var carry = tile.Kind.Folder == AnimFolder.Carrying;
            Card(OwnAnims.Is(tile) ? AnimFolder.Own : carry && carries ? AnimFolder.Carrying : mixed && tile is { Adult: false, Solo: false } ? AnimFolder.Cuddles : carry ? AnimFolder.Standing : tile.Kind.Folder).In.Add(i);
            if (now.Stage.Loved(tile))
                Card(AnimFolder.Loved).In.Add(i);
        }

        // What is on goes first, also while somebody is still waited for. When nothing comes of it, it is gone from here with that.
        var last = Card(AnimFolder.Lately).In;
        if (now.On is { } on && places.TryGetValue(on.Id, out var first))
            last.Add(first);
        foreach (var tile in lately)
            if (last.Count < IAnimStage.MostLately && places.TryGetValue(tile.Id, out var at) && !last.Contains(at))
                last.Add(at);

        // A chair or a bed with next to nothing for it is no folder of its own.
        Join(AnimFolder.Seat, AnimFolder.Sitting);
        Join(AnimFolder.Bed, AnimFolder.BothLie);

        var pictured = new HashSet<int>();
        if (last.Count > 0)
            pictured.Add(last[0]);
        foreach (var card in animCards)
        {
            if (card.In.Count == 0)
                continue;
            animFolders.Add(card);
            (card.Picture, card.Rested, card.Count) = (card.Folder == AnimFolder.Lately ? 0 : PictureOf(card, pictured), 0f, $"{card.In.Count}");
            card.Shows = animWall[card.In[card.Picture]].Id;
        }

        // One or two kinds are no choice; what is for two and what is for one person is.
        var kinds = animFolders.Count(card => card.Folder > AnimFolder.Lately);
        if (Card(AnimFolder.Own).In.Count == 0 && kinds < (animFolders.Exists(card => card.Folder >= AnimFolder.Dances) ? 2 : 3))
            animFolders.Clear();
        if (OpenCard is not { In.Count: > 0 })
            animFolder = AnimFolder.None;
        GatherWays();

        void Join(AnimFolder small, AnimFolder into)
        {
            var from = Card(small).In;
            if (from.Count >= FewInWay)
                return;
            Card(into).In.AddRange(from);
            Card(into).In.Sort();
            from.Clear();
        }
    }

    /// <summary> Which one in a folder is its picture: one that shows what the folder is called, and that is not the picture of another. The one it was stays as long as it is that. </summary>
    private int PictureOf(AnimCard card, HashSet<int> pictured)
    {
        var any = card.Folder is AnimFolder.Loved or AnimFolder.Cuddles;
        var at = card.In.FindIndex(i => animWall[i].Id == card.Shows && Fits(i) && pictured.Add(i));
        if (at < 0)
            at = card.In.FindIndex(i => Fits(i) && pictured.Add(i));
        return at >= 0 ? at : Math.Max(0, card.In.FindIndex(pictured.Add));

        // A carry is only a picture of carrying, also where there are too few for that folder.
        bool Fits(int i) => any || animWall[i].Kind.Plain && (animWall[i].Kind.Folder != AnimFolder.Carrying || card.Folder == AnimFolder.Carrying);
    }

    /// <summary> What the open folder can be narrowed to. A small one is seen at a glance as it is. </summary>
    private void GatherWays()
    {
        animWays.Clear();
        if (OpenCard is { In: { Count: > FewInFolder } all })
            foreach (var (way, name) in Ways)
            {
                var left = 0;
                foreach (var i in all)
                    left += way == AnimWays.None || (animWall[i].Kind.Ways & way) != 0 ? 1 : 0;
                if (left >= FewInWay && (way == AnimWays.None || left < all.Count))
                    animWays.Add((way, name, $"{left}"));
            }

        if (animWays.Count < 2)
            animWays.Clear();
        if (!animWays.Exists(w => w.Way == animOnly))
            animOnly = AnimWays.None;
        animWayNames = [.. animWays.Select(static w => w.Name)];
        animWayCounts = [.. animWays.Select(static w => w.Count)];
        animWayFirst = [.. animWays.Select(static (w, i) => i == 0 ? w.Count : string.Empty)];
    }

    private void OpenFolder(AnimCard card)
    {
        (animFolder, animOnly, animSearch) = (card.Folder, AnimWays.None, string.Empty);
        Turned();
        GatherWays();
    }

    private void CloseFolder()
    {
        (animFolder, animOnly) = (AnimFolder.None, AnimWays.None);
        Turned();
        GatherAnew();
    }

    /// <summary> As if the tab was opened again: what was played and loved meanwhile is in its place now. Only where the whole wall changes anyway, so no tile moves away under the mouse. </summary>
    private void GatherAnew() => (animFoldersOld, animFrame) = (true, -2);

    private bool SameTiles(IReadOnlyList<AnimTile> tiles)
    {
        if (tiles.Count != animWall.Count)
            return false;
        var known = new HashSet<object>(animWall, ReferenceEqualityComparer.Instance);
        for (var i = 0; i < tiles.Count; i++)
            if (!known.Contains(tiles[i]))
                return false;
        return true;
    }

    /// <summary> What is on the wall: a search looks through everything, whatever folder is open, and every word is in the name or the maker's. Otherwise it is the open folder, narrowed or not.
    /// The one that plays always stays among those it belongs to, or it would play and not be there. </summary>
    private void GatherFound(in AnimNow now)
    {
        var wanted = Typed ? (Search: animSearch, Folder: AnimFolder.None, Only: AnimWays.None) : (Search: string.Empty, Folder: animFolder, Only: animOnly);
        if (!animFoundOld && ReferenceEquals(animFoundOn, now.On) && animFoundFor == wanted)
            return;

        animToTop |= animFoundFor != wanted;
        (animFoundOld, animFoundOn, animFoundFor, animOnAt) = (false, now.On, wanted, -1);
        animFound.Clear();
        var words = wanted.Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var folder = wanted.Folder == AnimFolder.None ? null : OpenCard?.In;
        for (var k = 0; k < (folder?.Count ?? animWall.Count); k++)
        {
            var i = folder?[k] ?? k;
            var on = now.Is(animWall[i]);
            if (!on && (!Fits(animWall[i], words) || wanted.Only != AnimWays.None && (animWall[i].Kind.Ways & wanted.Only) == 0))
                continue;
            if (on)
                animOnAt = animFound.Count;
            animFound.Add(i);
        }

        static bool Fits(AnimTile tile, string[] words)
        {
            foreach (var word in words)
                if (!tile.Name.Contains(word, StringComparison.OrdinalIgnoreCase) && !tile.Anim.Maker.Contains(word, StringComparison.OrdinalIgnoreCase))
                    return false;
            return true;
        }
    }

    // ---- the way back and the search ----

    /// <summary> How wide the search is inside a folder, and in a narrow window; on the folders it takes the whole line. And how much larger the folder's name is than other words. </summary>
    private const float SearchWide = 170f, SearchNarrow = 140f, NarrowRoom = 420f, FolderName = 1.22f;

    /// <summary> Inside a folder the way out of it, with its name, and at the right the search; on the folders the search alone. Each has one place, whoever is picked and whatever plays. </summary>
    private void DrawAnimNav()
    {
        var (scale, frame) = (Theme.Scale, ImGui.GetFrameHeight());
        var (min, width) = (ImGui.GetCursorScreenPos(), ImGui.GetContentRegionAvail().X);
        var open = OpenCard;
        var field = open == null ? width : (width < NarrowRoom * scale ? SearchNarrow : SearchWide) * scale;
        if (open != null && !Typed)
            DrawAnimBack(min, width - field - 8f * scale, frame, open, scale);
        else if (open != null)
            ImGui.GetWindowDrawList().AddText(new Vector2(min.X + 4f * scale, MathF.Round(min.Y + (frame - ImGui.GetTextLineHeight()) * 0.5f)), Theme.U32(Theme.Muted), FoundWords());
        DrawAnimSearch(new Vector2(min.X + width - field, min.Y), field, frame, open == null, scale);
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, frame));
    }

    private (int Count, string Words) animFoundSaid = (-1, string.Empty), animAllSaid = (-1, string.Empty);

    private string FoundWords()
    {
        if (animFoundSaid.Count != animFound.Count)
            animFoundSaid = (animFound.Count, $"{animFound.Count} found");
        return animFoundSaid.Words;
    }

    private string SearchHint(bool whole)
    {
        if (!whole || animWall.Count == 0)
            return "Search";
        if (animAllSaid.Count != animWall.Count)
            animAllSaid = (animWall.Count, $"Search {animWall.Count} animations");
        return animAllSaid.Words;
    }

    /// <summary> The one way out of a folder: an arrow and the name of where the user is, both to click. </summary>
    private void DrawAnimBack(Vector2 min, float room, float frame, AnimCard card, float scale)
    {
        var list = ImGui.GetWindowDrawList();
        var font = ImGui.GetFontSize() * FolderName;
        var name = Ui.Fit(card.Name, (room - frame) / FolderName);
        var size = ImGui.CalcTextSize(name) * FolderName;
        var whole = new Vector2(frame + size.X, frame);
        var from = min;
        ImGui.SetCursorScreenPos(from);
        if (ImGui.InvisibleButton("back", whole) && !SecondClick)
            CloseFolder();
        var hovered = ImGui.IsItemHovered();
        if (AnimSeen is { } seen)
            (seen.Back, seen.BackStart, seen.BackEnd) = (from + whole * 0.5f, from, from + whole);
        if (hovered)
        {
            list.AddRectFilled(from, from + new Vector2(frame), Theme.U32(Theme.Raised), 6f * scale);
            Ui.Tooltip("Back to the folders.");
        }

        Ui.IconAt(list, FontAwesomeIcon.ChevronLeft, from + new Vector2(frame * 0.5f), Theme.U32(hovered ? Theme.Text : Theme.Muted));
        list.AddText(ImGui.GetFont(), font, new Vector2(MathF.Round(from.X + frame + 2f * scale), MathF.Round(min.Y + (frame - size.Y) * 0.5f)), Theme.U32(Theme.Text), name);

        // How many there are, where the row under it does not say that already.
        if (animWays.Count == 0)
            list.AddText(new Vector2(MathF.Round(from.X + whole.X + 9f * scale), MathF.Round(min.Y + (frame - ImGui.GetTextLineHeight()) * 0.5f + scale)), Theme.U32(Theme.Muted), card.Count);
    }

    /// <summary> Looks through everything, whatever folder is open. </summary>
    private void DrawAnimSearch(Vector2 min, float width, float frame, bool whole, float scale)
    {
        var list = ImGui.GetWindowDrawList();
        var typed = Typed;
        list.AddRectFilled(min, min + new Vector2(width, frame), Theme.U32(Theme.Raised), ImGui.GetStyle().FrameRounding);
        Ui.IconAt(list, FontAwesomeIcon.Search, min + new Vector2(16f * scale, frame * 0.5f), Theme.U32(Theme.Muted), 0.8f);

        // The second click of a double click on the way back is none into here.
        if (SecondClick)
        {
            ImGui.SetCursorScreenPos(min);
            ImGui.InvisibleButton("second", new Vector2(width, frame));
        }

        ImGui.SetCursorScreenPos(min);
        var finds = ImGui.InvisibleButton("find", new Vector2(20f * scale, frame));
        var over = ImGui.IsItemHovered();
        ImGui.SetCursorScreenPos(min + new Vector2(20f * scale, 0f));
        ImGui.SetNextItemWidth(width - 20f * scale - (typed ? frame : 4f * scale));
        ImGui.PushStyleColor(ImGuiCol.FrameBg, Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.TextDisabled, Theme.Muted);
        if (finds)
            ImGui.SetKeyboardFocusHere();
        ImGui.InputTextWithHint("##search", SearchHint(whole), ref animSearch, 48);
        ImGui.PopStyleColor(2);
        animTyping = ImGui.IsItemActive();
        if (ImGui.IsItemDeactivated() && ImGui.IsKeyPressed(ImGuiKey.Escape))
            escapedAt = Environment.TickCount64;
        if ((over || ImGui.IsItemHovered()) && !animTyping && !typed)
            Ui.Tooltip("By name or maker.");
        var cross = new Vector2(min.X + width - frame, min.Y);
        if (typed)
        {
            ImGui.SetCursorScreenPos(cross);
            if (Ui.IconButton("close", FontAwesomeIcon.Times, times: 0.8f))
                animSearch = string.Empty;
        }

        if (typed && !Typed)
            GatherAnew();
        if (AnimSeen is { } seen)
            (seen.Search, seen.Close) = (min + new Vector2(width * 0.5f, frame * 0.5f), typed ? cross + new Vector2(frame * 0.5f) : default);
    }

    /// <summary> Something is being typed into the search: Escape only ends that, and does not shut the window. </summary>
    private bool animTyping;

    private const string LeadTip = "Put a companion in your place, or an actor of Brio's in group pose, and two of them play together.\nWhat you play goes on.", StopTheirs = "Stop my companions";

    private const string AnimShotTip = "A good shot of it, from where it shows best.\nStops by itself with the animation.";

    /// <summary> Everybody it can be played with ("who"), the likeliest first, and what it takes behind who does not start at once; or who can have the first place ("first").
    /// While there is nobody yet, the way to somebody. </summary>
    private void DrawAnimPeople(in AnimNow now, string popup, Vector2 at)
    {
        if (!ImGui.IsPopupOpen(popup))
            return;

        var scale = Theme.Scale;
        var row = ImGui.GetFrameHeight() + 3f * scale;
        ImGui.SetNextWindowPos(at);
        ImGui.SetNextWindowSizeConstraints(Vector2.Zero, new Vector2(float.MaxValue, 10.5f * (row + 2f * scale)));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(5f, 5f) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(0f, 2f * scale));
        if (ImGui.BeginPopup(popup))
        {
            var list = ImGui.GetWindowDrawList();
            var size = new Vector2((PeopleWide - 10f) * scale, row);
            var leads = popup == "first";
            var people = leads ? now.Stage.Leads : now.Stage.People;
            for (var i = 0; i < people.Count; i++)
            {
                var person = people[i];
                var alone = person.Joins == AnimJoins.Alone;
                var chosen = person == (leads ? now.Stage.Lead : now.With);
                var not = leads ? string.Empty : now.Stage.WhyNotWith(person);
                var busy = alone || !leads && chosen ? string.Empty : now.Stage.Busy(person);
                var note = not.Length > 0 ? "Not now" : busy.Length > 0 ? busy : person.Joins switch { AnimJoins.SaysYes => "Has to say yes", AnimJoins.Summoned => "Will be summoned", _ => person.Actor ? "Brio" : string.Empty };
                var noteWide = note.Length > 0 ? ImGui.CalcTextSize(note).X + 12f * scale : 0f;
                var name = alone ? leads ? Me : Nobody : Ui.Fit(person.Name, size.X - 45f * scale - noteWide);
                var ink = alone || leads ? now.Mine(now.On) : now.Theirs(now.On);
                ImGui.PushID(i);
                if (Row(FontAwesomeIcon.User, name, chosen, !chosen ? not.Length > 0 ? Theme.Muted : Theme.Text : ink, alone ? leads ? plugin.Deformer.LocalName : string.Empty : person.Name, chosen ? ink : not.Length > 0 ? Theme.Faint : Theme.Muted) && !chosen)
                {
                    if (leads)
                        now.Stage.PickLead(person);
                    else
                        now.Stage.Pick(person);
                }

                ImGui.PopID();
                var cut = !alone && name.Length != person.Name.Length;
                if ((cut || not.Length > 0) && ImGui.IsItemHovered())
                    Ui.Tooltip(!cut ? not : not.Length == 0 ? person.Name : phrases.Get(83, person.Name, not, static (a, b) => $"{a}\n{b}"));
                var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                if (note.Length > 0)
                    list.AddText(new Vector2(max.X + 3f * scale - noteWide, min.Y + (size.Y - ImGui.GetTextLineHeight()) * 0.5f), Theme.U32(Theme.Muted), note);
            }

            if (leads && now.Stage.Running > 0 && Row(FontAwesomeIcon.Stop, StopTheirs, false, Theme.Text))
                now.Stage.StopRunning();
            if (people.Count == 1 && !now.Led && Row(FontAwesomeIcon.Walking, "Make a companion", false, Theme.Text))
                MakeCompanion();
            ImGui.EndPopup();

            // A row about somebody has their face, the others a sign.
            bool Row(FontAwesomeIcon icon, string words, bool lit, Vector4 ink, string? face = null, Vector4 ring = default)
            {
                var min = ImGui.GetCursorScreenPos();
                var clicked = ImGui.InvisibleButton(words, size);
                var hovered = ImGui.IsItemHovered();
                if (hovered || lit)
                    list.AddRectFilled(min, min + size, Theme.U32(hovered ? Theme.RaisedHover : Theme.Raised), 6f * scale);
                var sign = new Vector2(min.X + 17f * scale, min.Y + size.Y * 0.5f);
                if (face != null)
                    DrawFace(list, sign, 10.5f * scale, face, ring, scale, again: false);
                else
                    Ui.IconAt(list, icon, sign, Theme.U32(Theme.Muted), 0.72f);
                list.AddText(new Vector2(min.X + 36f * scale, min.Y + (size.Y - ImGui.GetTextLineHeight()) * 0.5f), Theme.U32(ink), words);
                if (clicked)
                    ImGui.CloseCurrentPopup();
                return clicked;
            }
        }

        ImGui.PopStyleVar(2);
    }

    // ---- the folders ----

    /// <summary> All folders at once, as large as the window lets them be: nothing to scroll in a window of the usual size. </summary>
    private void DrawAnimFolders(in AnimNow now)
    {
        var scale = Theme.Scale;
        var list = ImGui.GetWindowDrawList();
        var from = ImGui.GetCursorScreenPos();
        var (gap, sheets) = (5f * scale, 7f * scale);
        var room = new Vector2(ImGui.GetWindowWidth(), ImGui.GetWindowHeight());
        var rows = FolderRows(room, gap, sheets, scale);

        // Every line is full, whatever their number: the first ones have one more, and the last ones are a little wider.
        var (each, longer) = (animFolders.Count / rows, animFolders.Count % rows);
        var tall = MathF.Floor((room.Y - gap * (rows - 1)) / rows - sheets);
        if (tall < LeastFolder * scale)
            (tall, room.X) = (LeastFolder * scale, room.X - ImGui.GetStyle().ScrollbarSize - 5f * scale);
        tall = MathF.Min(tall, MathF.Floor(Wide(longer > 0 ? each + 1 : each) * TileTall));

        StartFigures();
        if (animWaited < MostWaited && !PicturesThere(now))
        {
            animWaited += ImGui.GetIO().DeltaTime;
            AnimWords(AnimProgress(1f));
            EndFigures();
            return;
        }

        animWaited = MostWaited;
        var lit = -1;
        for (var i = 0; i < animFolders.Count; i++)
            if (now.On != null && animFolders[i].Folder == AnimFolder.Lately)
                lit = i;
            else
                Draw(now, i, false);
        if (lit >= 0)
            Draw(now, lit, true);
        EndFigures();

        FadeEnds(list, from.X, room.X, scale);
        ImGui.SetCursorScreenPos(from);
        ImGui.Dummy(new Vector2(room.X, rows * (tall + sheets + gap) - gap));

        // Two or three alone in a wide window are not made larger than this.
        float Wide(int beside) => MathF.Floor(MathF.Min((room.X - gap * (beside - 1)) / beside, rows > 1 ? float.MaxValue : WidestFolder * scale));

        void Draw(in AnimNow now, int i, bool on)
        {
            var late = i - longer * (each + 1);
            var (row, at, beside) = late < 0 ? (i / (each + 1), i % (each + 1), each + 1) : (longer + late / each, late % each, each);
            DrawAnimFolder(now, list, animFolders[i], from + new Vector2(at * (Wide(beside) + gap), row * (tall + sheets + gap) + sheets), new Vector2(Wide(beside), tall), on, sheets, scale);
        }
    }

    /// <summary> In how many lines the folders stand: as it makes the lowest of them highest, as long as the longest name fits under each. </summary>
    private int FolderRows(Vector2 room, float gap, float sheets, float scale)
    {
        var (count, best, most) = (animFolders.Count, 0, 0f);
        for (var rows = 1; rows <= count; rows++)
        {
            var beside = (count + rows - 1) / rows;
            var wide = (room.X - gap * (beside - 1)) / beside;
            var tall = MathF.Min((room.Y - gap * (rows - 1)) / rows - sheets, wide * TileTall);
            if (best > 0 && tall <= most || beside > 1 && wide < NarrowestFolder * scale)
                continue;
            (best, most) = (rows, tall);
        }

        return Math.Max(best, 1);
    }

    /// <summary> One folder: a tile with more sheets behind it, one of its animations, its name and how many there are. What plays is always the first of the last played, so that folder is lit
    /// as the tile itself is on the wall. </summary>
    private void DrawAnimFolder(in AnimNow now, ImDrawListPtr list, AnimCard card, Vector2 min, Vector2 size, bool on, float sheets, float scale)
    {
        var max = min + size;
        AnimSeen?.Tiles.Add((card.Name, min, max));
        ImGui.SetCursorScreenPos(min - new Vector2(0f, sheets));
        ImGui.PushID((int)card.Folder);
        if (ImGui.InvisibleButton("folder", size + new Vector2(0f, sheets)) && !SecondClick)
            OpenFolder(card);
        var hovered = ImGui.IsItemHovered();
        ImGui.PopID();

        // Two more sheets look out behind it, each a little narrower and darker than the one before.
        for (var sheet = 2; sheet > 0; sheet--)
        {
            var (aside, up) = (sheet * 7f * scale, (sheet == 2 ? 7f : 4f) * scale);
            var (low, high) = (new Vector2(min.X + aside, min.Y - up), new Vector2(max.X - aside, min.Y + 8f * scale));
            var tone = Vector4.Lerp(Theme.Card, Theme.RaisedHover, (sheet == 2 ? 0.45f : 0.85f) + (hovered ? 0.15f : 0f));
            list.AddRectFilled(low - new Vector2(scale), high, Theme.U32(Theme.Window with { W = 1f }), 5f * scale, ImDrawFlags.RoundCornersTop);
            list.AddRectFilled(low, high, Theme.U32(tone), 4f * scale, ImDrawFlags.RoundCornersTop);
        }

        list.AddRectFilled(min - new Vector2(0f, scale), min + new Vector2(size.X, 12f * scale), Theme.U32(Theme.Window with { W = 1f }), 6f * scale, ImDrawFlags.RoundCornersTop);
        var place = card.In[card.Picture];
        var strip = ImGui.GetTextLineHeight() + 7f * scale;
        var room = size - new Vector2(0f, strip - 5f * scale);
        if (on)
            LitTile(now, list, min, max, scale);
        else
            list.AddRectFilled(min, max, Theme.U32(hovered ? Theme.Raised : Theme.Card), 6f * scale);
        var drawn = DrawAnimFigure(now, list, animWall[place], place, min, room, on || hovered || now.State == AnimState.Nothing ? 1f : 0.78f, on && now.Waiting ? 0.25f : 1f, true, scale);
        AnimSeen?.Pictures.Add((card.Name, animWall[place].Name, drawn));
        if (on)
            LitFrame(now, list, min, max, scale);
        else
            Leaf(now, card, hovered, !drawn);

        var y = MathF.Round(max.Y - strip + (strip - ImGui.GetTextLineHeight()) * 0.5f);
        var count = ImGui.CalcTextSize(card.Count).X;

        // The whole name, and how many there are where there is room for that as well: with hundreds in one folder the least window has none.
        var counted = ImGui.CalcTextSize(card.Name).X + count <= size.X - 20f * scale;
        var name = Ui.Fit(card.Name, size.X - 14f * scale);
        AnimSeen?.Named.Add((card.Name, name, counted ? card.Count : string.Empty));
        list.AddText(new Vector2(min.X + 8f * scale, y), Theme.U32(Theme.Text), name);
        if (counted)
            list.AddText(new Vector2(max.X - 8f * scale - count, y), Theme.U32(Theme.Muted), card.Count);
        if (card.Folder is AnimFolder.Loved or AnimFolder.Lately)
            Ui.IconAt(list, card.Folder == AnimFolder.Loved ? FontAwesomeIcon.Heart : FontAwesomeIcon.History, new Vector2(max.X - 13f * scale, min.Y + 13f * scale),
                Theme.U32(card.Folder == AnimFolder.Loved ? Theme.Pink : Theme.Muted), 0.72f);
    }

    /// <summary> True once every folder has its picture. All of them are asked for at once. </summary>
    private bool PicturesThere(in AnimNow now)
    {
        var there = true;
        foreach (var card in animFolders)
            there &= FigureOf(now, animWall[card.In[card.Picture]]).View != null;
        return there;
    }

    /// <summary> While the mouse rests on a folder it shows one after the other of what is in it. A picture that does not come (<paramref name="bare"/>) gives way to the next one as well. </summary>
    private void Leaf(in AnimNow now, AnimCard card, bool rests, bool bare)
    {
        card.Rested = rests || bare ? card.Rested + ImGui.GetIO().DeltaTime : 0f;
        if (card.Rested == 0f || card.In.Count < 2)
            return;

        // Under the mouse the next one is made ready before it is its turn, its people as well. It does not wait for those: they may never come.
        var next = (card.Picture + 1) % card.In.Count;
        var tile = animWall[card.In[next]];
        var coming = rests ? FigureOf(now, tile) : null;
        if (coming != null)
            Themselves(plugin.Portraits, now.Stage, coming.PictureOf(tile), now.Alone ? string.Empty : now.With.Name);
        if (card.Rested >= LeafEvery && (coming?.View != null || bare))
            (card.Picture, card.Rested, card.Shows) = (next, 0f, tile.Id);
    }

    // ---- what a folder is narrowed to ----

    /// <summary> One bar in a large folder: all of it, or one kind. One of them is always lit, and the first brings everything back. With how many are behind each, where there
    /// is room for that. </summary>
    private void DrawAnimWays()
    {
        if (animWays.Count == 0)
            return;

        var (min, width, tall) = (ImGui.GetCursorScreenPos(), ImGui.GetContentRegionAvail().X, ImGui.GetFrameHeight());
        var (names, counts) = (animWayNames, animWayCounts);
        var chosen = 0;
        for (var i = 0; i < animWays.Count; i++)
            chosen = animWays[i].Way == animOnly ? i : chosen;

        // Where not all of them fit, only how many there are in the folder.
        if (Ui.PickBarWidth(names, counts) > width)
            counts = animWayFirst;
        var pressed = Ui.PickBar("ways", chosen, names, width, behind: counts);
        if (pressed >= 0 && !SecondClick)
            animOnly = animWays[pressed].Way;
        if (AnimSeen is not { } seen)
            return;

        var (from, more) = (min.X, (width - Ui.PickBarWidth(names, counts)) / animWays.Count);
        for (var i = 0; i < animWays.Count; i++)
        {
            var wide = Ui.PickBarWidth(names.AsSpan(i, 1), counts.AsSpan(i, 1)) + more;
            seen.Narrows.Add((names[i], new Vector2(from + wide * 0.5f, min.Y + tall * 0.5f)));
            from += wide;
        }
    }

    // ---- the wall ----

    private void DrawAnimWall(in AnimNow now)
    {
        var scale = Theme.Scale;
        if (animToTop)
            ImGui.SetScrollY(!Typed && (animFolder, animOnly) == (animDown.Folder, animDown.Only) ? animDown.Y : 0f);
        else if (!Typed)
            animDown = (animFolder, animOnly, ImGui.GetScrollY());
        animToTop = false;

        if (animFound.Count == 0)
        {
            AnimWords(animWall.Count > 0 ? "Nothing found"
                : now.Stage.Problem is { Length: > 0 } problem ? problem
                : now.Stage.Ready ? "No animations in your mods yet"
                : AnimProgress(now.Stage.Progress));
            return;
        }

        var list = ImGui.GetWindowDrawList();
        var from = ImGui.GetCursorScreenPos();
        var gap = 4f * scale;
        var (across, tile) = MeasureWall(ImGui.GetWindowWidth(), gap, scale);
        var room = across * (tile.X + gap) - gap;
        var rows = (animFound.Count + across - 1) / across;
        var top = ImGui.GetWindowPos().Y;
        var bottom = top + ImGui.GetWindowHeight();
        Vector2 Place(int i) => from + new Vector2(i % across * (tile.X + gap), i / across * (tile.Y + gap));
        if (animPicksKeep.Length > 0 && ImGui.GetWindowWidth() != animPicksWide)
        {
            var at = animFound.FindIndex(i => animWall[i].Id == animPicksKeep);
            var (up, down) = (at / across * (tile.Y + gap), at / across * (tile.Y + gap) + tile.Y - ImGui.GetWindowHeight());
            if (at >= 0 && (ImGui.GetScrollY() > up || ImGui.GetScrollY() < down))
                ImGui.SetScrollY(Math.Clamp(ImGui.GetScrollY(), MathF.Max(down, 0f), MathF.Max(up, 0f)));
            animPicksKeep = string.Empty;
        }

        animPicksWide = ImGui.GetWindowWidth();

        StartFigures();
        var first = Math.Max(0, (int)((top - from.Y) / (tile.Y + gap))) * across;
        var last = Math.Min(animFound.Count, ((int)((bottom - from.Y) / (tile.Y + gap)) + 1) * across);

        // The one that plays keeps its place like any other, for Stop is on the card above, which never scrolls. It is drawn last: its glow lies over the tiles beside it.
        for (var i = first; i < last; i++)
            if (i != animOnAt)
                DrawAnimTile(now, list, animFound[i], Place(i), tile, false, scale);
        if (animOnAt >= first && animOnAt < last)
            DrawAnimTile(now, list, animFound[animOnAt], Place(animOnAt), tile, true, scale);
        EndFigures();

        FadeEnds(list, from.X, room, scale);
        ImGui.SetCursorScreenPos(from);
        ImGui.Dummy(new Vector2(room, MathF.Max(0f, rows * (tile.Y + gap) - gap)));
    }

    /// <summary> What goes on above and below, once it is scrolled, fades out. </summary>
    private static void FadeEnds(ImDrawListPtr list, float left, float room, float scale)
    {
        var top = ImGui.GetWindowPos().Y;
        var bottom = top + ImGui.GetWindowHeight();
        var (clear, dark) = (Theme.U32(Theme.Window with { W = 0f }), Theme.U32(Theme.Window with { W = 0.9f }));
        if (ImGui.GetScrollY() > 1f)
            list.AddRectFilledMultiColor(new Vector2(left, top), new Vector2(left + room, top + 22f * scale), dark, dark, clear, clear);
        if (ImGui.GetScrollY() < ImGui.GetScrollMaxY() - 1f)
            list.AddRectFilledMultiColor(new Vector2(left, bottom - 30f * scale), new Vector2(left + room, bottom), clear, clear, dark, dark);
    }

    private void StartFigures()
    {
        var dt = ImGui.GetIO().DeltaTime;
        animClock += dt is > 0f and < 1f ? dt : 0f;
        (animLeft, animSeenNow) = (MostMoving, 0);
    }

    private void EndFigures()
    {
        animEvery = Math.Max(1, (animSeenNow + MostMoving - 1) / MostMoving);
        DropFigures();
    }

    /// <summary> How many tiles go side by side and how large each is. By the whole wall or folder, so they keep their size while a search or a choice leaves only a few. </summary>
    private (int Across, Vector2 Tile) MeasureWall(float width, float gap, float scale)
    {
        var bar = ImGui.GetStyle().ScrollbarSize + 5f * scale;
        var across = Math.Max(2, (int)((width - bar + gap) / (126f * scale + gap)));
        var rows = (((Typed ? null : OpenCard)?.In.Count ?? animWall.Count) + across - 1) / across;
        var tile = Size(width, across, gap);
        return (across, rows * (tile.Y + gap) - gap <= ImGui.GetWindowHeight() ? tile : Size(width - bar, across, gap));

        static Vector2 Size(float room, int across, float gap)
        {
            var wide = (room - gap * (across - 1)) / across;
            return new Vector2(MathF.Floor(wide), MathF.Floor(wide * TileTall));
        }
    }

    /// <summary> A quiet line in the middle, where there are no tiles. </summary>
    private static void AnimWords(string words)
    {
        if (AnimSeen is { } seen)
            seen.Quiet = words;
        var scale = Theme.Scale;
        var from = ImGui.GetCursorScreenPos();
        var room = ImGui.GetContentRegionAvail().X;
        var wide = ImGui.CalcTextSize(words).X;
        if (wide <= room - 24f * scale)
        {
            ImGui.GetWindowDrawList().AddText(from + new Vector2(MathF.Round((room - wide) * 0.5f), 40f * scale), Theme.U32(Theme.Muted), words);
            return;
        }

        ImGui.SetCursorScreenPos(from + new Vector2(12f * scale, 40f * scale));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + room - 24f * scale);
        ImGui.TextColored(Theme.Muted, words);
        ImGui.PopTextWrapPos();
    }

    private (int Percent, string Words) animProgress = (-1, string.Empty);

    private string AnimProgress(float share)
    {
        var percent = (int)(Math.Clamp(share, 0f, 1f) * 100f);
        if (percent != animProgress.Percent)
            animProgress = (percent, $"Looking through your mods, {percent}%");
        return animProgress.Words;
    }

    /// <summary> One tile: the two, or the user alone, with the name under them, in a strip of its own, so they are as large whatever goes on. The one that plays is framed in the colours of the two,
    /// and while the other one has not said yes only the user's half of it is lit. </summary>
    private void DrawAnimTile(in AnimNow now, ImDrawListPtr list, int place, Vector2 min, Vector2 size, bool on, float scale)
    {
        var tile = animWall[place];
        var max = min + size;
        AnimSeen?.Tiles.Add((tile.Name, min, max));
        var waiting = on && now.Waiting;
        var why = on ? string.Empty : now.Stage.WhyNot(tile);
        var loved = now.Stage.Loved(tile);

        // The small signs are asked before the tile they lie on, so a click on one is no click on the tile.
        ImGui.PushID(place);
        var half = new Vector2(12f * scale);
        var heartAt = new Vector2(max.X - 13f * scale, min.Y + 13f * scale);
        var signAt = min + new Vector2(13f * scale);
        var (heart, sign) = (false, false);
        if (!waiting)
        {
            ImGui.SetCursorScreenPos(heartAt - half);
            if (ImGui.InvisibleButton("heart", half * 2f) && !SecondClick)
                now.Stage.Love(tile, loved = !loved);
            heart = ImGui.IsItemHovered();
        }

        var choice = now.Stage.Choices(tile);
        var has = choice is { Settings.Count: > 0 };
        if (has)
        {
            ImGui.SetCursorScreenPos(signAt - half);
            if (ImGui.InvisibleButton("picks", half * 2f) && !SecondClick)
                TogglePicks(tile);
            sign = ImGui.IsItemHovered();
            if (sign)
                Ui.Tooltip(ChoicesSign);
        }

        ImGui.SetCursorScreenPos(min);
        if (ImGui.InvisibleButton("tile", size) && !on && why.Length == 0 && !SecondClick)
            now.Stage.Play(tile);
        var over = ImGui.IsItemHovered();
        ImGui.PopID();
        if (over || sign)
            AskPicks(tile, has);
        var hovered = over || heart || sign;
        var open = tile.Id == animPicks;
        var raised = hovered && why.Length == 0;

        var words = now.Under(tile);
        var shown = Ui.Fit(words, size.X - 12f * scale);
        var note = over && !on && why.Length == 0 ? now.Stage.Note(tile) : why;
        if (over && AnimSeen is { } seen)
            seen.Note = note;
        if (over)
            AnimHover(tile, words, note, shown.Length != words.Length, choice);

        var strip = ImGui.GetTextLineHeight() + 9f * scale;
        var room = size - new Vector2(0f, strip - 4f * scale);
        if (on)
        {
            LitTile(now, list, min, max, scale);
            DrawAnimFigure(now, list, tile, place, min, room, 1f, waiting ? 0.25f : 1f, true, scale);
            LitFrame(now, list, min, max, scale);
            if (waiting && now.Stage.Load is { } load)
                Ui.LoadBar(list, new Vector2(min.X + 10f * scale, max.Y - strip - 4f * scale), new Vector2(size.X - 20f * scale, 4f * scale), load, now.Mine(tile), now.Theirs(tile));
        }
        else
        {
            list.AddRectFilled(min, max, Theme.U32(raised || open ? Theme.Raised : Theme.Card), 6f * scale);
            var lit = why.Length > 0 ? 0.42f : now.State != AnimState.Nothing && !hovered ? 0.78f : 1f;
            DrawAnimFigure(now, list, tile, place, min, room, lit, 1f, raised, scale);
        }

        var ink = on || raised ? Theme.Text : why.Length > 0 ? Theme.Faint : Theme.Muted;
        var wide = ImGui.CalcTextSize(shown);
        list.AddText(new Vector2(MathF.Round((min.X + max.X - wide.X) * 0.5f), MathF.Round(max.Y - strip + (strip - wide.Y) * 0.5f)), Theme.U32(ink), shown);
        if (has)
        {
            Ui.IconAt(list, FontAwesomeIcon.SlidersH, signAt, Theme.U32(open ? Theme.Pink : sign ? Theme.Text : hovered ? Theme.Muted : Theme.Faint), 0.66f);
            AnimSeen?.Signs.Add(tile.Name);
        }

        if (!waiting && (hovered || loved))
            Ui.IconAt(list, FontAwesomeIcon.Heart, heartAt, Theme.U32(loved ? Theme.Pink : heart ? Theme.Text : Theme.Faint), 0.72f);
    }

    /// <summary> How long the mouse rests on a tile before it says where it is from, in seconds: not for every one it only passes. </summary>
    internal static double AnimRests { get; set; } = 0.35;

    private AnimTile? animOver;
    private double animOverSince, animOverLast;
    private (string Mod, string Option) animFrom;
    private TileChoice? animFromOf;
    private float animPicksWide;

    /// <summary> Under the mouse: what has to be known before a click, at once, and once the mouse rests there which mod it is from, and which option of it where that says more. </summary>
    private void AnimHover(AnimTile tile, string words, string note, bool cut, TileChoice? choice)
    {
        var now = ImGui.GetTime();
        if (!ReferenceEquals(tile, animOver) || now - animOverLast > 0.2)
            (animOver, animOverSince, animFrom, animFromOf) = (tile, now, AnimSource.Of(tile), null);

        // What is picked now says more than which option it was found in.
        if (choice != null && !ReferenceEquals(choice, animFromOf))
        {
            animFromOf = choice;
            if (choice.Settings.Count > 0)
                animFrom = (animFrom.Mod, PickedWords(choice) is { Length: > 0 } picked ? $"{picked}\n{ChoicesHint}" : ChoicesHint);
        }
        animOverLast = now;
        var rests = now - animOverSince >= AnimRests;
        if (!rests && note.Length == 0 && !cut)
            return;

        var first = !cut ? note : note.Length == 0 ? words : phrases.Get(81, words, note, static (a, b) => $"{a}\n{b}");
        var (mod, option) = rests ? animFrom : (string.Empty, string.Empty);
        if (AnimSeen is { } seen)
            seen.From = option.Length > 0 ? $"{mod} | {option}" : mod;
        if (first.Length + mod.Length + option.Length > 0)
            Ui.Tooltip(first, mod, option);
    }

    /// <summary> What lies under and round the one that plays, on the wall as on its folder. </summary>
    private static void LitTile(in AnimNow now, ImDrawListPtr list, Vector2 min, Vector2 max, float scale)
    {
        var edge = new Vector2(2f * scale);
        var (left, right) = (Theme.U32(Vector4.Lerp(Theme.Card, now.Mine(now.On), 0.15f)), Theme.U32(Vector4.Lerp(Theme.Card, LitEnd(now), now.Waiting ? 0.35f : 0.15f)));
        list.AddRectFilled(min, max, Theme.U32(Theme.Card), 6f * scale);
        list.AddRectFilledMultiColor(min + edge, max - edge, left, right, right, left);
    }

    private static void LitFrame(in AnimNow now, ImDrawListPtr list, Vector2 min, Vector2 max, float scale)
    {
        Ui.Glow(list, min, max, 6f * scale, Theme.Blend(now.Waiting ? 1f : 0.5f), now.Waiting ? 0.35f : 0.8f, 3);
        Ui.GradientFrame(list, min, max, 5f * scale, 2f * scale, now.Mine(now.On), LitEnd(now));
    }

    private static Vector4 LitEnd(in AnimNow now) => now.Waiting ? Theme.Line : now.Alone || now.On is { Solo: true } ? now.Mine(now.On) : now.Theirs(now.On);

    /// <summary> The figures of a tile, as large as fits: blue for the giver, pink for the receiver. "lit" dims both, and "there" only the one who has not come yet.
    /// "lively": they move on in every frame. False while there is nothing to draw yet. </summary>
    private bool DrawAnimFigure(in AnimNow now, ImDrawListPtr list, AnimTile tile, int place, Vector2 min, Vector2 room, float lit, float there, bool lively, float scale)
    {
        var frame = ImGui.GetFrameCount();
        var figure = FigureOf(now, tile);
        animSeenNow++;
        if (figure.View is not { } view)
            return false;

        // Only laid out: a figure made now would keep the colours nobody can see.
        if (Ui.Unseen)
            return true;

        var due = figure.Made < 0 || figure.There < 1f || figure.Room != room || (uint)(frame - figure.Made) >= animEvery;
        var moves = lively || due && animLeft > 0;
        if (moves)
        {
            animLeft--;
            figure.There = figure.Made < 0 ? 0.25f : MathF.Min(1f, figure.There + Math.Max(1, frame - figure.Made) * ImGui.GetIO().DeltaTime / FigureFade);
            (figure.Made, figure.Room) = (frame, room);
        }

        if (DrawThemselves(list, plugin.Portraits, figure.Themselves, Themselves(plugin.Portraits, now.Stage, figure.PictureOf(tile), now.Alone ? string.Empty : now.With.Name), min, room, moves, animClock + place * 0.37f,
                Lights(now.Stage.Gives(tile), now.Stage.Mine(tile), now.Alone, lit, there), scale))
            return true;

        if (moves)
        {
            // Alone the other one is an empty grey place: nobody, not somebody still to come.
            lit *= figure.There;
            var other = now.Alone ? Vector4.Lerp(Theme.Card, Theme.Muted, 0.28f * lit) : Vector4.Lerp(Theme.Card, now.Theirs(tile), lit * there);
            Figures.Make(figure.Shape, view, animClock + place * 0.37f, room, scale,
                new FigureLook(Vector4.Lerp(Theme.Card, now.Mine(tile), lit), other, Vector4.Lerp(Theme.Card, Vector4.Lerp(Theme.Muted, Theme.Blue, 0.2f), 0.38f * lit), now.Stage.Mine(tile)));
        }

        if (figure.Made >= 0)
            figure.Shape.Draw(list, min, room);
        return true;
    }

    /// <summary> The figures of a tile, which are made aside the first time they are asked for. </summary>
    private AnimFigure FigureOf(in AnimNow now, AnimTile tile)
    {
        if (!animFigures.TryGetValue(tile.Clips, out var figure))
            animFigures[tile.Clips] = figure = new AnimFigure();
        figure.Seen = ImGui.GetFrameCount();
        if (now.Stage.Preview(tile) is { Count: > 0 } clips)
            figure.Take(clips, tile);
        return figure;
    }

    /// <summary> Lets go of the figures of tiles that are out of view, once there are many. </summary>
    private void DropFigures()
    {
        if (animFigures.Count <= MostFigures)
            return;
        var frame = ImGui.GetFrameCount();
        foreach (var (key, figure) in animFigures)
            if (figure.Seen != frame)
                animGone.Add(key);
        foreach (var key in animGone)
        {
            plugin.Portraits?.Drop(animFigures[key].Themselves);
            animFigures.Remove(key);
        }

        animGone.Clear();
    }
}
