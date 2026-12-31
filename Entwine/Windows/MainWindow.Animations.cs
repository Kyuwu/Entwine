using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Anims;

namespace Entwine.Windows;

/// <summary> Animations: one line that says with whom, and under it a folder for each kind there is, every one with a moving picture out of it. A click on a folder opens it, and then it is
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
        public Vector2 Room;
        public int Made = -1, Seen;
        public float There;

        private volatile PairView? view;
        private volatile IReadOnlyList<PreviewClip>? clips;

        public PairView? View => view;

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
        public Vector2 Who, WhoEnd, Swap, End, Search, Close, Back, BackStart, BackEnd, Shot, Tools;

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

    /// <summary> When the tile that is on became that (ImGui's time), and for how long after that its swap sign takes no click: the second one of a double click on the tile lands on it. </summary>
    private double animOnSince;
    private const double SwapWaits = 0.4;

    /// <summary> When and where a folder was opened or left. For as long after that a click at the same place is the second one of a double click, and meant for nothing the first one brought there. </summary>
    private (double At, Vector2 Where) animTurned = (double.MinValue, default);
    private bool SecondClick => ImGui.GetTime() - animTurned.At < SwapWaits && Vector2.Distance(ImGui.GetMousePos(), animTurned.Where) < 12f * Theme.Scale;

    private string animSearch = string.Empty;
    private bool animSearching, animFocus, animToTop;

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

    /// <summary> So many animations are one wall without folders; a folder with so many is not narrowed any further; and with fewer than the last there is neither a choice nor a folder for a place. </summary>
    private const int FewTiles = 24, FewInFolder = 24, FewInWay = 4;

    /// <summary> How low a folder can get before they are scrolled instead, and how wide the only few there are. </summary>
    private const float LeastFolder = 90f, WidestFolder = 300f;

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
            (seen.Swap, seen.End, seen.Back, seen.Quiet, seen.Note) = (default, default, default, string.Empty, string.Empty);
        }

        if (plugin.Animations is not { } stage)
        {
            AnimWords("Animations are not there right now.");
            return;
        }

        GatherWall(stage);
        var state = stage.State;
        var now = new AnimNow(stage, state == AnimState.Nothing ? null : stage.Now, state, stage.With);
        GatherFolders(now);
        DrawAnimLine(now);

        // A click on the line counts at once.
        state = stage.State;
        now = new AnimNow(stage, state == AnimState.Nothing ? null : stage.Now, state, stage.With);
        GatherFolders(now);
        var folders = animFolders.Count > 0 && animFolder == AnimFolder.None && !Typed;
        if (!folders)
        {
            if (!Typed)
                DrawAnimWays();
            GatherFound(now);
        }

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        var (from, room, scale) = (ImGui.GetCursorScreenPos(), ImGui.GetContentRegionAvail(), Theme.Scale);
        var picks = folders ? 0f : PicksWidth(room.X, scale);
        var shown = ImGui.BeginChild(folders ? "folders" : "wall", new Vector2(room.X - picks, 0f), false, ImGuiWindowFlags.None);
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
    }

    /// <summary> A search that was opened and left empty is closed with it: its field stands where the way back is. </summary>
    private void OpenFolder(AnimCard card)
    {
        (animFolder, animOnly, animSearching, animSearch) = (card.Folder, AnimWays.None, false, string.Empty);
        animTurned = (ImGui.GetTime(), ImGui.GetMousePos());
        GatherWays();
    }

    private void CloseFolder()
    {
        (animFolder, animOnly) = (AnimFolder.None, AnimWays.None);
        animTurned = (ImGui.GetTime(), ImGui.GetMousePos());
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

        if (!ReferenceEquals(animFoundOn, now.On))
            animOnSince = ImGui.GetTime();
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

    // ---- the line ----

    /// <summary> "Me and Lina Faye" in the colours the two have in every preview, and at the other end the search, with Stop beside it while one plays. What is typed into the search goes on the
    /// other side of Stop, so that Stop is always in the same place. In a folder the way back has a place of its own between the two and Stop, whoever is picked and whatever plays. </summary>
    private void DrawAnimLine(in AnimNow now)
    {
        var scale = Theme.Scale;
        var list = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var frame = ImGui.GetFrameHeight();
        var typing = animSearching ? MathF.Min(150f * scale, width * 0.32f) - frame : 0f;
        var typed = Typed;
        var tools = AnimToolsWidth(frame, scale);
        var ends = width - frame;
        var (end, endIcon) = now.Waiting ? ("Cancel", FontAwesomeIcon.Times) : ("Stop", FontAwesomeIcon.Stop);

        // The arrows that swap the two are on the tile that plays. One that a pair chose has none here, so they are beside Stop.
        var swapWide = now is { State: AnimState.Playing, On: null } ? frame + 2f * scale : 0f;

        // The shot of what plays, beside them.
        var shots = plugin.Shots is { } control && (now.State == AnimState.Playing || control.On || control.Plays) ? control : null;
        var shotWide = shots != null ? frame + 2f * scale : 0f;

        var pad = 9f * scale;
        var arrow = 20f * scale;
        var (me, and) = now.Alone ? (JustMe, string.Empty) : ("Me", " and ");
        var (meWide, andWide) = (ImGui.CalcTextSize(me).X, now.Alone ? 0f : ImGui.CalcTextSize(and).X);
        var folder = !animSearching && OpenCard is { } open ? open.Name : string.Empty;
        var back = folder.Length > 0 ? MathF.Min(Math.Clamp(width - BackEnds * scale, BackAt * scale, BackMost * scale), ends - tools - MathF.Max(Ui.ButtonWidth("Cancel", FontAwesomeIcon.Times), swapWide > 0f ? swapWide + shotWide + frame + 6f * scale : 0f) - 12f * scale - WidestBack(scale)) : 0f;

        // In a narrow window the way out has only its sign: the shot is always there.
        var taken = back > 0f ? back + BackWidth(folder, scale) + 12f * scale : pad * 2f + meWide + andWide + (now.Alone ? 0f : MathF.Min(ImGui.CalcTextSize(now.With.Name).X, LeastName * scale)) + arrow + 12f * scale;
        var free = ends - tools - typing - taken;
        var sides = swapWide + shotWide + 6f * scale;
        var worded = shots == null || free >= sides + Ui.ButtonWidth(end, endIcon);
        var endWide = now.State != AnimState.Nothing || shots != null ? sides + (now.State == AnimState.Nothing ? 0f : worded ? Ui.ButtonWidth(end, endIcon) : frame) : 0f;
        var name = now.Alone ? string.Empty : Ui.Fit(now.With.Name, (back > 0f ? back - 6f * scale : ends - tools - typing - endWide - 12f * scale) - meWide - andWide - pad * 2f - arrow);
        var size = new Vector2(pad * 2f + meWide + andWide + (name.Length > 0 ? ImGui.CalcTextSize(name).X : 0f) + arrow, frame);
        if (ImGui.InvisibleButton("with", size) && !SecondClick)
            ImGui.OpenPopup("who");
        GuideMarks.Item("animations-with");
        Search.Named("Play with", "Who animations are played with: a companion, a pair, or just you.");
        var hovered = ImGui.IsItemHovered();
        list.AddRectFilled(min, min + size, Theme.U32(hovered || ImGui.IsPopupOpen("who") ? Theme.RaisedHover : Theme.Raised), ImGui.GetStyle().FrameRounding);
        if (hovered && name.Length != (now.Alone ? 0 : now.With.Name.Length))
            Ui.Tooltip(now.With.Name);

        var at = new Vector2(min.X + pad, min.Y + (frame - ImGui.GetTextLineHeight()) * 0.5f);
        list.AddText(at, Theme.U32(now.Mine(now.On)), me);
        if (!now.Alone)
        {
            list.AddText(at + new Vector2(meWide, 0f), Theme.U32(Theme.Muted), and);
            list.AddText(at + new Vector2(meWide + andWide, 0f), Theme.U32(now.Theirs(now.On)), name);
        }

        Ui.IconAt(list, FontAwesomeIcon.ChevronDown, new Vector2(min.X + size.X - pad - 5f * scale, min.Y + frame * 0.5f), Theme.U32(Theme.Muted), 0.62f);
        DrawAnimPeople(now, min + new Vector2(0f, frame + 4f * scale));
        if (folder.Length > 0)
            DrawAnimBack(list, min + new Vector2(back, 0f), new Vector2(BackWidth(folder, scale), frame), folder, scale);

        if (swapWide > 0f)
        {
            ImGui.SetCursorScreenPos(new Vector2(min.X + ends - endWide + shotWide, min.Y));
            if (Ui.IconButton("swap", FontAwesomeIcon.ExchangeAlt, "Swap"))
                now.Stage.Swap();
            if (AnimSeen is { } seen)
                seen.Swap = Middle();
        }

        if (now.State != AnimState.Nothing)
        {
            ImGui.SetCursorScreenPos(new Vector2(min.X + ends - endWide + shotWide + swapWide, min.Y));
            if (Ui.Button(worded ? end : EndSign, endIcon, primary: !now.Waiting, width: worded ? 0f : frame))
                now.Stage.Stop();
            if (!worded && ImGui.IsItemHovered())
                Ui.Tooltip(end + ".");
            if (AnimSeen is { } seen)
                seen.End = Middle();
        }

        if (shots != null)
            DrawAnimShot(shots, min + new Vector2(ends - endWide, 0f));

        ImGui.SetCursorScreenPos(new Vector2(min.X + width - frame, min.Y));
        if (animSearching && typing > 0f)
        {
            // One field with its cross, unless Stop stands between the two.
            var field = new Vector2(min.X + ends - endWide - typing, min.Y);
            var wide = endWide > 0f ? typing - 6f * scale : typing;
            list.AddRectFilled(field, field + new Vector2(endWide > 0f ? wide : typing + frame, frame), Theme.U32(Theme.Raised), ImGui.GetStyle().FrameRounding);
            Ui.IconAt(list, FontAwesomeIcon.Search, field + new Vector2(14f * scale, frame * 0.5f), Theme.U32(Theme.Muted), 0.8f);
            ImGui.SetCursorScreenPos(field + new Vector2(18f * scale, 0f));
            ImGui.SetNextItemWidth(wide - 18f * scale);
            ImGui.PushStyleColor(ImGuiCol.FrameBg, Vector4.Zero);
            if (animFocus)
                ImGui.SetKeyboardFocusHere();
            animFocus = false;
            ImGui.InputTextWithHint("##search", "Name or maker", ref animSearch, 48);
            ImGui.PopStyleColor();
            ImGui.SetCursorScreenPos(new Vector2(min.X + width - frame, min.Y));
            if (Ui.IconButton("close", FontAwesomeIcon.Times))
                (animSearching, animSearch) = (false, string.Empty);
            if (typed && !Typed)
                GatherAnew();
            if (AnimSeen is { } seen)
                (seen.Who, seen.Close) = (min + size * 0.5f, Middle());
        }
        else
        {
            if (Ui.IconButton("search", FontAwesomeIcon.Search, "Search"))
                (animSearching, animFocus) = (true, true);
            if (AnimSeen is { } seen)
                (seen.Who, seen.WhoEnd, seen.Search) = (min + size * 0.5f, min + size, Middle());
        }

        DrawAnimTools(now, min + new Vector2(ends - endWide - tools, 0f), frame, scale);
        if (AnimSeen is { } last)
            last.Tools = animSearching ? Vector2.Zero : min + new Vector2(ends - endWide - tools + frame * 0.5f, frame * 0.5f);
        if (shots == null && AnimSeen is { } none)
            none.Shot = Vector2.Zero;
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, frame));

        static Vector2 Middle() => (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
    }

    private const string EndSign = "###end-sign";

    /// <summary> So much of a name is always to be read on the line, unless it is shorter. </summary>
    private const float LeastName = 70f;

    /// <summary> The shot of what plays, as on the intimate menu. </summary>
    private void DrawAnimShot(ShotControl shots, Vector2 at)
    {
        var (on, cannot) = (shots.On, shots.Note.Length > 0);
        ImGui.SetCursorScreenPos(at);
        if (Ui.IconButton("shot", FontAwesomeIcon.Video, cannot ? $"{IntimateWindow.ShotCannotTip}{shots.Note}." : on ? IntimateWindow.ShotOnTip : AnimShotTip, on ? Theme.Pink : cannot ? Theme.Faint : null) && !cannot
            && shots.Set(!on, "the Animations tab") is { Length: > 0 } words)
            plugin.Toasts.Say(ShotControl.Name, words, ToastKind.Info, TimeSpan.FromSeconds(3));
        if (AnimSeen is { } seen)
            seen.Shot = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f;
    }

    private const string AnimShotTip = "A good shot of it, from where it shows best.\nStops by itself with the animation.";

    /// <summary> Where the way back is on the line: further on in a wider window, where so much is left for it and what is behind it, until the longest name of a companion goes before it. Not in one
    /// so narrow that the longest folder would not go before Cancel there. </summary>
    private const float BackAt = 170f, BackMost = 232f, BackEnds = 276f;

    private static float BackWidth(string name, float scale) => ImGui.CalcTextSize(name).X + 32f * scale;

    private float WidestBack(float scale)
    {
        var widest = 0f;
        foreach (var card in animCards)
            widest = MathF.Max(widest, BackWidth(card.Name, scale));
        return widest;
    }

    /// <summary> The one way out of a folder: a button with an arrow and the name of where the user is. </summary>
    private void DrawAnimBack(ImDrawListPtr list, Vector2 min, Vector2 size, string name, float scale)
    {
        ImGui.SetCursorScreenPos(min);
        if (ImGui.InvisibleButton("back", size))
            CloseFolder();
        var hovered = ImGui.IsItemHovered();
        if (AnimSeen is { } seen)
            (seen.Back, seen.BackStart, seen.BackEnd) = (min + size * 0.5f, min, min + size);
        list.AddRectFilled(min, min + size, Theme.U32(hovered ? Theme.RaisedHover : Theme.Raised), ImGui.GetStyle().FrameRounding);
        Ui.IconAt(list, FontAwesomeIcon.ChevronLeft, min + new Vector2(13f * scale, size.Y * 0.5f), Theme.U32(hovered ? Theme.Text : Theme.Muted), 0.62f);
        list.AddText(new Vector2(MathF.Round(min.X + 23f * scale), min.Y + (size.Y - ImGui.GetTextLineHeight()) * 0.5f), Theme.U32(Theme.Text), name);
    }

    private const string JustMe = "Just me";

    /// <summary> Everybody it can be played with, the likeliest first, and what it takes behind who does not start at once. While there is nobody yet, the way to somebody. </summary>
    private void DrawAnimPeople(in AnimNow now, Vector2 at)
    {
        if (!ImGui.IsPopupOpen("who"))
            return;

        var scale = Theme.Scale;
        var row = ImGui.GetFrameHeight();
        ImGui.SetNextWindowPos(at);
        ImGui.SetNextWindowSizeConstraints(Vector2.Zero, new Vector2(float.MaxValue, 10.5f * (row + 2f * scale)));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(5f, 5f) * scale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(0f, 2f * scale));
        if (ImGui.BeginPopup("who"))
        {
            var list = ImGui.GetWindowDrawList();
            var size = new Vector2(252f * scale, row);
            var people = now.Stage.People;
            for (var i = 0; i < people.Count; i++)
            {
                var person = people[i];
                var alone = person.Joins == AnimJoins.Alone;
                var chosen = person == now.With;
                var not = now.Stage.WhyNotWith(person);
                var note = not.Length > 0 ? "Not now" : person.Joins switch { AnimJoins.SaysYes => "Has to say yes", AnimJoins.Summoned => "Will be summoned", _ => string.Empty };
                var noteWide = note.Length > 0 ? ImGui.CalcTextSize(note).X + 12f * scale : 0f;
                var name = alone ? JustMe : Ui.Fit(person.Name, size.X - 41f * scale - noteWide);
                var icon = person.Joins == AnimJoins.SaysYes ? FontAwesomeIcon.Handshake : alone ? FontAwesomeIcon.User : FontAwesomeIcon.Walking;
                ImGui.PushID(i);
                if (Row(icon, name, chosen, !chosen ? not.Length > 0 ? Theme.Muted : Theme.Text : alone ? now.Mine(now.On) : now.Theirs(now.On)) && !chosen)
                    now.Stage.Pick(person);
                ImGui.PopID();
                var cut = !alone && name.Length != person.Name.Length;
                if ((cut || not.Length > 0) && ImGui.IsItemHovered())
                    Ui.Tooltip(!cut ? not : not.Length == 0 ? person.Name : phrases.Get(83, person.Name, not, static (a, b) => $"{a}\n{b}"));
                var (min, max) = (ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
                if (note.Length > 0)
                    list.AddText(new Vector2(max.X + 3f * scale - noteWide, min.Y + (size.Y - ImGui.GetTextLineHeight()) * 0.5f), Theme.U32(Theme.Muted), note);
            }

            if (people.Count == 1 && Row(FontAwesomeIcon.Walking, "Make a companion", false, Theme.Text))
                MakeCompanion();
            ImGui.EndPopup();

            bool Row(FontAwesomeIcon icon, string words, bool lit, Vector4 ink)
            {
                var min = ImGui.GetCursorScreenPos();
                var clicked = ImGui.InvisibleButton(words, size);
                var hovered = ImGui.IsItemHovered();
                if (hovered || lit)
                    list.AddRectFilled(min, min + size, Theme.U32(hovered ? Theme.RaisedHover : Theme.Raised), 6f * scale);
                Ui.IconAt(list, icon, new Vector2(min.X + 17f * scale, min.Y + size.Y * 0.5f), Theme.U32(Theme.Muted), 0.72f);
                list.AddText(new Vector2(min.X + 32f * scale, min.Y + (size.Y - ImGui.GetTextLineHeight()) * 0.5f), Theme.U32(ink), words);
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
        var across = Math.Max(3, (int)((room.X + gap) / (210f * scale + gap)));
        var rows = (animFolders.Count + across - 1) / across;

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

    /// <summary> One folder: a tile with more sheets behind it, one of its animations, its name and how many there are. What plays is always the first of the last played, so that folder is lit
    /// as the tile itself is on the wall. </summary>
    private void DrawAnimFolder(in AnimNow now, ImDrawListPtr list, AnimCard card, Vector2 min, Vector2 size, bool on, float sheets, float scale)
    {
        var max = min + size;
        AnimSeen?.Tiles.Add((card.Name, min, max));
        ImGui.SetCursorScreenPos(min - new Vector2(0f, sheets));
        ImGui.PushID((int)card.Folder);
        if (ImGui.InvisibleButton("folder", size + new Vector2(0f, sheets)))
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
        var name = Ui.Fit(card.Name, size.X - 18f * scale);
        AnimSeen?.Named.Add((card.Name, name, counted ? card.Count : string.Empty));
        list.AddText(new Vector2(min.X + 9f * scale, y), Theme.U32(Theme.Text), name);
        if (counted)
            list.AddText(new Vector2(max.X - 9f * scale - count, y), Theme.U32(Theme.Muted), card.Count);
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

        // Under the mouse the next one is made ready before it is its turn.
        var next = (card.Picture + 1) % card.In.Count;
        var ready = rests && FigureOf(now, animWall[card.In[next]]).View != null;
        if (card.Rested >= LeafEvery && (ready || bare))
            (card.Picture, card.Rested, card.Shows) = (next, 0f, animWall[card.In[next]].Id);
    }

    // ---- what a folder is narrowed to ----

    /// <summary> One row in a large folder: all of it, or one kind. One of them is always lit, and the first brings everything back. </summary>
    private void DrawAnimWays()
    {
        if (animWays.Count == 0)
            return;

        var scale = Theme.Scale;
        var list = ImGui.GetWindowDrawList();
        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var (gap, between) = (4f * scale, 5f * scale);
        var tall = ImGui.GetTextLineHeight() + 7f * scale;

        // With how many are left behind each, where there is room for that.
        var (names, counts) = (0f, 0f);
        for (var i = 0; i < animWays.Count; i++)
        {
            names += ImGui.CalcTextSize(animWays[i].Name).X + (i == 0 ? between + ImGui.CalcTextSize(animWays[i].Count).X : 0f);
            counts += i == 0 ? 0f : between + ImGui.CalcTextSize(animWays[i].Count).X;
        }

        var free = width - names - gap * (animWays.Count - 1);
        var all = free - counts >= animWays.Count * 9f * scale;
        var pad = Math.Clamp((all ? free - counts : free) / (2f * animWays.Count), 2f * scale, 10f * scale);
        var (x, chosen) = (min.X, animOnly);
        for (var i = 0; i < animWays.Count; i++)
        {
            var (way, name, count) = animWays[i];
            var counted = all || i == 0;
            var nameWide = ImGui.CalcTextSize(name).X;
            var size = new Vector2(MathF.Floor(pad * 2f + nameWide + (counted ? between + ImGui.CalcTextSize(count).X : 0f)), tall);
            var at = new Vector2(x, min.Y);
            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton(name, size) && !SecondClick)
                chosen = way;
            AnimSeen?.Narrows.Add((name, at + size * 0.5f));
            var (hovered, on, narrows) = (ImGui.IsItemHovered(), animOnly == way, way != AnimWays.None);
            if (on && narrows)
            {
                list.AddRectFilled(at, at + size, Theme.U32(Theme.Pink, hovered ? 0.42f : 0.32f), 6f * scale);
                list.AddRect(at, at + size, Theme.U32(Theme.Pink, 0.95f), 6f * scale, ImDrawFlags.None, 1.5f * scale);
            }
            else
                list.AddRectFilled(at, at + size, Theme.U32(hovered || on ? Theme.RaisedHover : Theme.Card), 6f * scale);
            var y = MathF.Round(min.Y + (tall - ImGui.GetTextLineHeight()) * 0.5f);
            list.AddText(new Vector2(MathF.Round(x + pad), y), Theme.U32(on || hovered ? Theme.Text : Theme.Muted), name);
            if (counted)
                list.AddText(new Vector2(MathF.Round(x + pad + nameWide + between), y), Theme.U32(on ? Theme.Muted : Theme.Faint), count);
            x += size.X + gap;
        }

        animOnly = chosen;
        ImGui.SetCursorScreenPos(min);
        ImGui.Dummy(new Vector2(width, tall));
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

        // The one that plays keeps its place like any other, for Stop is on the line above, which never scrolls. It is drawn last: its glow lies over the tiles beside it.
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
        var swapAt = min + new Vector2(13f * scale);
        var (heart, swap, sign) = (false, false, false);
        if (!waiting)
        {
            ImGui.SetCursorScreenPos(heartAt - half);
            if (ImGui.InvisibleButton("heart", half * 2f) && !SecondClick)
                now.Stage.Love(tile, loved = !loved);
            heart = ImGui.IsItemHovered();
        }

        var swaps = on && !waiting && !now.Alone && !tile.Solo;
        if (swaps)
        {
            ImGui.SetCursorScreenPos(swapAt - half);
            if (ImGui.InvisibleButton("swap", half * 2f) && ImGui.GetTime() - animOnSince > SwapWaits)
                now.Stage.Swap();
            swap = ImGui.IsItemHovered();
            if (swap)
                Ui.Tooltip("Swap");
        }

        var choice = now.Stage.Choices(tile);
        var has = choice is { Settings.Count: > 0 };
        if (has && !swaps)
        {
            ImGui.SetCursorScreenPos(swapAt - half);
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
        var hovered = over || heart || swap || sign;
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
            if (swaps)
                Ui.IconAt(list, FontAwesomeIcon.ExchangeAlt, swapAt, Theme.U32(swap ? Theme.Text : Theme.Muted), 0.72f);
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
        if (has && !swaps)
        {
            Ui.IconAt(list, FontAwesomeIcon.SlidersH, swapAt, Theme.U32(open ? Theme.Pink : sign ? Theme.Text : hovered ? Theme.Muted : Theme.Faint), 0.66f);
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
        if (lively || due && animLeft > 0)
        {
            animLeft--;
            figure.There = figure.Made < 0 ? 0.25f : MathF.Min(1f, figure.There + Math.Max(1, frame - figure.Made) * ImGui.GetIO().DeltaTime / FigureFade);
            (figure.Made, figure.Room) = (frame, room);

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
            animFigures.Remove(key);
        animGone.Clear();
    }
}
