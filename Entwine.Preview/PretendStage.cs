using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Entwine.Anims;
using Entwine.Tests;

namespace Entwine.Preview;

/// <summary> The Animations tab's stage without the game: a list that is given, people who are made up, and playing that only remembers what was asked. </summary>
internal sealed class PretendStage : IAnimStage
{
    public static readonly AnimPerson Lina = new("Lina Faye", AnimJoins.AtOnce), Mira = new("Mira Sol", AnimJoins.SaysYes), Tali = new("Tali Moon", AnimJoins.Summoned);

    private readonly Dictionary<string, IReadOnlyList<PreviewClip>> clips;
    private readonly HashSet<string> hearts, swapped = new(StringComparer.Ordinal);
    private readonly AnimTile[] given;
    private IReadOnlyList<AnimTile> tiles = [];
    private readonly List<AnimTile> played = new();
    private Func<AnimTile, bool> shows = _ => true;

    /// <summary> Names that can not be played now, and why. </summary>
    public readonly Dictionary<string, string> Not = new(StringComparer.Ordinal);

    /// <summary> What the tab asked for, in order: "play Long hug", "stop", "swap", "love Long hug", "pick Mira Sol". </summary>
    public readonly List<string> Asked = new();

    /// <summary> Gives a preview in another list each time it is asked for, with the same clips in it. </summary>
    public bool NewLists;

    /// <summary> The tiles whose previews were asked for since it was last emptied, and which previews do not come. </summary>
    public readonly HashSet<string> Looked = new(StringComparer.Ordinal);
    public Func<AnimTile, bool> Bare { get; set; } = _ => false;

    public PretendStage(IEnumerable<(AnimTile Tile, IReadOnlyList<PreviewClip> Clips)> anims, params string[] loved)
    {
        var all = anims.ToArray();
        given = [.. all.Select(a => a.Tile.Kind.Folder != AnimFolder.None ? a.Tile : a.Tile with { Kind = AnimKind.Of(a.Tile.Anim.Place, a.Tile.OwnSpots, a.Clips) })];
        clips = all.ToDictionary(a => a.Tile.Id, a => a.Clips, StringComparer.Ordinal);
        hearts = new HashSet<string>(loved, StringComparer.Ordinal);
        Sort();
    }

    private void Sort()
    {
        tiles = [.. given.Where(shows).OrderBy(tile => hearts.Contains(tile.Name) ? 0 : 1)];
        SortPlayed();
    }

    private void SortPlayed()
    {
        var now = played.Where(shows).Take(IAnimStage.MostLately).ToList();
        if (!now.SequenceEqual(Lately, ReferenceEqualityComparer.Instance))
            Lately = now;
    }

    /// <summary> Which of its tiles there are now: as when a mod is gone, or adult content is off. </summary>
    public Func<AnimTile, bool> Shows
    {
        set
        {
            shows = value;
            Sort();
        }
    }

    /// <summary> These were played before, the last one first. </summary>
    public void Played(IEnumerable<string> names)
    {
        played.Clear();
        played.AddRange(names.Select(name => given.First(t => t.Name == name)));
        SortPlayed();
    }

    /// <summary> This one plays now: only that makes it the last played. </summary>
    private void Plays(AnimTile tile)
    {
        played.RemoveAll(t => t.Id == tile.Id);
        played.Insert(0, tile);
        SortPlayed();
    }

    public bool Ready { get; set; } = true;
    public float Progress { get; set; } = 1f;
    public string Problem { get; set; } = string.Empty;
    public IReadOnlyList<AnimTile> Tiles => tiles;

    public IReadOnlyList<PreviewClip>? Preview(AnimTile tile)
    {
        Looked.Add(tile.Name);
        if (Bare(tile))
            return null;
        return clips.GetValueOrDefault(tile.Id) is { } own ? NewLists ? [.. own] : own : null;
    }

    /// <summary> Whose people were asked for as themselves since it was last emptied, and what comes of it; null for the bones. </summary>
    public readonly HashSet<string> Sat = new(StringComparer.Ordinal);
    public Portraits.BodyScene? Bodies;

    public Portraits.BodyScene? Themselves(AnimPicture picture, string who)
    {
        Sat.Add(picture.Title);
        return Bodies;
    }

    public IReadOnlyList<AnimTile> Lately { get; private set; } = [];

    public int Mine(AnimTile tile) => !tile.Solo && swapped.Contains(tile.Id) ? 1 : 0;

    /// <summary> The user picked Receiver on Body. </summary>
    public bool Receiver { get; set; }

    public bool Gives(AnimTile? tile) => tile is { Adult: true } ? Mine(tile) == 0 : !Receiver;

    public IReadOnlyList<AnimPerson> People { get; set; } = [Lina, Mira, Tali, AnimPerson.Nobody];
    public AnimPerson With { get; private set; } = Lina;

    public void Pick(AnimPerson person)
    {
        // One for the user alone goes on.
        Asked.Add($"pick {person.Name}");
        (With, Now, State) = Now is { Solo: true } alone ? (person, alone, State) : (person, null, AnimState.Nothing);
        Say();
    }

    /// <summary> People nothing can be played with now, and why. </summary>
    public readonly Dictionary<string, string> NotWith = new(StringComparer.Ordinal);

    public string WhyNotWith(AnimPerson person) => NotWith.GetValueOrDefault(person.Name, string.Empty);

    public AnimTile? Now { get; private set; }
    public AnimState State { get; private set; }
    public string WhyNot(AnimTile tile) => Not.GetValueOrDefault(tile.Name, string.Empty);

    /// <summary> What the user is told of a tile before the click, by its name. </summary>
    public readonly Dictionary<string, string> Notes = new(StringComparer.Ordinal);

    public string ShareNote { get; set; } = string.Empty;

    public string Note(AnimTile tile) => tile.Solo ? With.Joins == AnimJoins.SaysYes ? AnimService.OnlyYou : string.Empty : Notes.GetValueOrDefault(tile.Name, string.Empty);

    /// <summary> What was clicked is on its way to a pair. </summary>
    public float? Load { get; private set; }
    public void Loads(float? share, string words) => (Load, Words) = (share, words);

    /// <summary> One that a pair chose plays: there is no tile for it here. </summary>
    public void PlaysTheirs(string title) => (Now, State, Words, theirs) = (null, AnimState.Playing, $"{title} with {With.Name}", new AnimPicture(title, false));

    private AnimPicture? theirs;
    public AnimPicture? Shown => State == AnimState.Nothing ? null : Now is { } tile ? AnimPicture.Of(tile) : theirs;

    /// <summary> Who else plays meanwhile, and what plays on while a pair is asked. </summary>
    public IReadOnlyList<AnimBeside> Besides { get; set; } = [];
    public AnimPicture? Still { get; set; }
    public void StopAll(string why)
    {
        Asked.Add("stop all");
        (Still, State, Now) = (null, AnimState.Nothing, null);
        Say();
    }

    public void Play(AnimTile tile)
    {
        Asked.Add($"play {tile.Name}");
        State = !tile.Solo && With.Joins is AnimJoins.SaysYes or AnimJoins.Summoned && State != AnimState.Playing ? AnimState.Waiting : AnimState.Playing;
        Now = tile;
        if (State == AnimState.Playing)
            Plays(tile);
        Say();
    }

    /// <summary> Whoever was waited for is there, or said yes. </summary>
    public void Comes()
    {
        (State, Load) = (AnimState.Playing, null);
        Plays(Now!);
        Say();
    }

    /// <summary> Whoever was waited for does not come, and why. </summary>
    public void Fails(string why) => (State, Words) = (AnimState.Nothing, why);

    public void Stop()
    {
        Asked.Add("stop");
        (Now, State) = (null, AnimState.Nothing);
        Say();
    }

    /// <summary> What the Overview tab reads besides: what ended and why, what a pair asks, and who of the others play one. </summary>
    public AnimLast? Last { get; set; }
    public float LastAgo { get; set; }
    public string WhyNotAgain { get; set; } = string.Empty;
    public AnimAsk? Asks { get; set; }
    public float AskLeft { get; set; } = 24f;
    public IReadOnlyList<AnimCouple> Couples { get; set; } = [];

    /// <summary> What plays is over, for this reason; empty for the user's own doing. </summary>
    public void Ends(string why)
    {
        var (tile, person) = (Now!, With);
        (Last, LastAgo) = (new AnimLast(AnimPicture.Of(tile), tile.Solo ? AnimPerson.Nobody : person, why, Mine(tile), Gives(tile)), 3f);
        (Now, State) = (null, AnimState.Nothing);
        Say();
    }

    public void Again()
    {
        Asked.Add("again");
        if (Last?.Picture.Tile is { } tile)
            Play(tile);
    }

    public void Answer(bool yes)
    {
        Asked.Add(yes ? "yes" : "no");
        Asks = null;
    }

    public void Swap()
    {
        Asked.Add("swap");
        if (Now != null && !swapped.Remove(Now.Id))
            swapped.Add(Now.Id);
    }

    /// <summary> What can be picked, by the name of a tile, and what a click on an option is answered with. </summary>
    public readonly Dictionary<string, TileChoice> Picks = new(StringComparer.Ordinal);
    public Func<AnimTile, AnimSetting, AnimOption, string> Picking { get; set; } = (_, _, _) => string.Empty;
    public TileChoice? Choices(AnimTile tile) => Picks.GetValueOrDefault(tile.Name);

    public string Pick(AnimTile tile, AnimSetting setting, AnimOption option)
    {
        Asked.Add($"pick {setting.Name} > {option.Name} of {tile.Name}");
        return Picking(tile, setting, option);
    }

    public bool Loved(AnimTile tile) => hearts.Contains(tile.Name);

    public void Love(AnimTile tile, bool loved)
    {
        Asked.Add($"{(loved ? "love" : "unlove")} {tile.Name}");
        if (loved)
            hearts.Add(tile.Name);
        else
            hearts.Remove(tile.Name);
        Sort();
    }

    public string Words { get; private set; } = string.Empty;

    private void Say() => Words = Now is not { } now ? string.Empty
        : State == AnimState.Waiting ? $"Waiting for {With.First}"
        : now.Solo || With.Joins == AnimJoins.Alone ? now.Name : $"{now.Name} with {With.Name}";

    /// <summary> The everyday animations out of the mods on this computer, for pictures. Anything that could be for adults is left out, whatever its name.
    /// Only reads the mods. Empty where there are none. </summary>
    public static (AnimTile Tile, IReadOnlyList<PreviewClip> Clips)[] Everyday(string mods)
    {
        if (!Directory.Exists(mods))
            return [];

        AnimsBodies.Dressed(101);
        using var library = new AnimLibrary(mods, Path.Combine(AppContext.BaseDirectory, "anims-cache"), AnimsBodies.Dressed);
        library.Refresh().Wait();
        if (library.Failed is { } bad)
            Console.WriteLine(bad);
        var made = new List<(AnimTile, IReadOnlyList<PreviewClip>)>();
        foreach (var tile in library.Tiles.Where(t => !t.Adult && t.People == 2 && t.Sure >= 0.8f && t.Clips.All(c => !c.Lewd)))
        {
            var clips = library.Preview(tile);
            for (var i = 0; clips == null && i < 200; i++)
            {
                Thread.Sleep(5);
                clips = library.Preview(tile);
            }

            if (clips != null)
                made.Add((tile, clips));
        }

        return [.. made];
    }
}
