using System;
using System.Collections.Generic;

namespace Entwine.Anims;

/// <summary> How somebody comes to play along. </summary>
internal enum AnimJoins : byte
{
    /// <summary> Is there and starts at once: a companion that is out, or an actor of a posing tool. </summary>
    AtOnce,

    /// <summary> Has to be summoned first: a companion that is not out. </summary>
    Summoned,

    /// <summary> Another player, who has to say yes. </summary>
    SaysYes,

    /// <summary> Nobody: the user plays their part alone. </summary>
    Alone,
}

/// <summary> Somebody an animation may be played with. Name is empty for nobody. <paramref name="Pair"/> says which pair of the user's it is, as two can have one name; empty for everybody else.
/// <paramref name="Actor"/>: one of a posing tool's (<see cref="IAnimActors"/>). </summary>
internal readonly record struct AnimPerson(string Name, AnimJoins Joins, string Pair = "", bool Actor = false)
{
    public static readonly AnimPerson Nobody = new(string.Empty, AnimJoins.Alone);

    public string First => ActorRules.First(Name);
}

/// <summary> What goes on in the tab. </summary>
internal enum AnimState : byte
{
    Nothing,

    /// <summary> Chosen, and waiting for the other one, to be summoned, drawn, or to say yes; or for the user to stand still. </summary>
    Waiting,

    Playing,
}

/// <summary> What the Animations tab needs of whoever finds and plays the animations: the plugin's own service, or a made-up one for the pictures. On the game's main thread. </summary>
internal interface IAnimStage
{
    /// <summary> The list is there; until then how far it is, 0 to 1. </summary>
    bool Ready { get; }
    float Progress { get; }

    /// <summary> Why there is no list at all, in one short line for the tab; empty while there may be one. </summary>
    string Problem { get; }

    /// <summary> What may be shown now, in the order of the wall: hearts first. The same list object until it changes. </summary>
    IReadOnlyList<AnimTile> Tiles { get; }

    /// <summary> What was played last, the last one first. Only what really came to play, and only what is in <see cref="Tiles"/> now. The same list object until it changes. </summary>
    IReadOnlyList<AnimTile> Lately { get; }

    /// <summary> So many of those at the most. </summary>
    const int MostLately = 12;

    /// <summary> The moving figures of a tile, always in the order of its parts: which of them the user is says <see cref="Mine"/>. Null while they are being made. Asked every frame for what is on
    /// the screen. </summary>
    IReadOnlyList<PreviewClip>? Preview(AnimTile tile);

    /// <summary> Which person of the animation the user plays: 0 for the first of the parts. As Entwine decides, or as the user swapped it. </summary>
    int Mine(AnimTile tile);

    /// <summary> The user has the giver's colour in this one, and the other the receiver's; or the other way round. Null: while no tile is meant, or for one that a pair chose. </summary>
    bool Gives(AnimTile? tile);

    /// <summary> Who it may be played with, the likeliest first, nobody last; and who is picked. </summary>
    IReadOnlyList<AnimPerson> People { get; }
    AnimPerson With { get; }
    void Pick(AnimPerson person);

    // ---- a companion in the user's place ----

    /// <summary> Who can have the user's place in the tab: the user first (<see cref="AnimPerson.Nobody"/>), then their companions. And who has it. </summary>
    IReadOnlyList<AnimPerson> Leads => JustUser;
    AnimPerson Lead => AnimPerson.Nobody;
    static readonly AnimPerson[] JustUser = [AnimPerson.Nobody];

    void PickLead(AnimPerson person)
    {
    }

    /// <summary> What the tab shows: this one, or with a companion in the user's place what that one plays. The user's own goes on beside it. </summary>
    IAnimStage Tab => this;

    /// <summary> What goes on besides what is shown here: of the user's companions, and of the user while a companion has their place. Good until it is asked for again. </summary>
    IReadOnlyList<AnimBeside> Besides => [];

    /// <summary> What keeps this companion busy, in a few words for the list of people; empty for nothing. </summary>
    string Busy(AnimPerson person) => string.Empty;

    /// <summary> How many animations the companions play without the user right now; and ends all of them. </summary>
    int Running => 0;
    void StopRunning()
    {
    }

    /// <summary> Why nothing can be played with this one right now, in a few words for a tooltip; empty when it can. Asked for a pair, who may be too far away or have an Entwine that cannot do it yet. </summary>
    string WhyNotWith(AnimPerson person);

    /// <summary> While <see cref="Now"/> is on its way to a pair: how much of it is sent, 0 to 1, or less than 0 while it is made ready. Null when there is nothing to wait for that would take longer than a moment. </summary>
    float? Load => null;

    /// <summary> What plays on while a pair is asked for <see cref="Now"/>, or a companion for it is on its way; null for nothing. <see cref="Stop"/> only takes that one back
    /// then, and <see cref="StopAll"/> ends both. </summary>
    AnimPicture? Still => null;

    /// <summary> What is chosen or plays, and how far it is. For a moment also one that came to nothing, with <see cref="AnimState.Nothing"/>: <see cref="Words"/> then say why. Null while one plays
    /// that a pair chose: there is no tile for it here. </summary>
    AnimTile? Now { get; }
    AnimState State { get; }

    /// <summary> Why this one cannot be played right now with who is picked, in a few words for a tooltip; empty when it can. </summary>
    string WhyNot(AnimTile tile);

    /// <summary> What the user should know of it before the click, in a few words for a tooltip; empty for nothing. </summary>
    string Note(AnimTile tile);

    /// <summary> A click on a tile: plays it, in place of what plays. On the one that plays already it does nothing. With a pair it asks them first, and what plays goes on until they say yes. One for
    /// one person (<see cref="AnimTile.Solo"/>) is the user's alone, whoever is picked: nobody is asked or summoned for it. </summary>
    void Play(AnimTile tile);

    /// <summary> It is over. While a pair is asked for the next one this takes only that question back. </summary>
    void Stop();

    /// <summary> All of it is over, a question to a pair and what plays: the user ended the round it was in. </summary>
    void StopAll(string why) => Stop();

    /// <summary> The two change parts, while it plays; kept for this animation. With a pair on both screens. </summary>
    void Swap();

    /// <summary> What its mod lets one pick for this animation, and what is picked. Null until that is known. Asked every frame for what is on the screen. </summary>
    TileChoice? Choices(AnimTile tile);

    /// <summary> A click on an option: it is picked from now on, or switched. In Penumbra as well. Why that did not work, in a few words; empty when it did. </summary>
    string Pick(AnimTile tile, AnimSetting setting, AnimOption option);

    bool Loved(AnimTile tile);
    void Love(AnimTile tile, bool loved);

    /// <summary> The line under "Entwine is on" for <see cref="Now"/>: what plays and with whom, what is waited for, or why it came to nothing. Empty without one. </summary>
    string Words { get; }

    /// <summary> The people of a picture as themselves: the user, and whoever has this name. Null while that is made, and where they cannot be: then there are the figures of <see
    /// cref="Preview(AnimPicture)"/>. Asked every frame for what is on the screen. </summary>
    Portraits.BodyScene? Themselves(AnimPicture picture, string who) => null;

    /// <summary> How somebody's body is who is near, or is one of the user's own, for a picture of them; null while that is not known. Asked every frame for whom is on the screen. </summary>
    AnimBody? BodyFor(string name) => null;

    // ---- for the Overview tab ----

    /// <summary> What plays or is waited for, also one that a pair chose; null for nothing. The same object until it changes. </summary>
    AnimPicture? Shown => State != AnimState.Nothing && Now is { } tile ? AnimPicture.Of(tile) : null;

    /// <summary> Which part the user has in <see cref="Shown"/>, and whether that is the giver's. </summary>
    (int Mine, bool Gives) PartIn(AnimPicture shown) => shown.Tile is { } tile ? (Mine(tile), Gives(tile)) : (0, Gives(null));

    /// <summary> The moving figures of a picture, as <see cref="Preview(AnimTile)"/> has them. </summary>
    IReadOnlyList<PreviewClip>? Preview(AnimPicture picture) => picture.Tile is { } tile ? Preview(tile) : null;

    /// <summary> What played before this and is over; null for nothing, or while it may not be shown. And for how long, in seconds. </summary>
    AnimLast? Last => null;
    float LastAgo => float.MaxValue;

    /// <summary> Why that one cannot be played again right now, in a few words; empty when it can. And plays it, with whom it was with: a pair is asked again. </summary>
    string WhyNotAgain => string.Empty;
    void Again()
    {
    }

    /// <summary> Why one that was chosen came to nothing, in words, for a moment; empty when nothing did, or when <see cref="Last"/> says it. </summary>
    string Refused => State == AnimState.Nothing ? Words : string.Empty;

    /// <summary> What a pair asks the user, while they may answer; null for nothing. For how much longer, in seconds. And the answer. </summary>
    AnimAsk? Asks => null;
    float AskLeft => 0f;
    void Answer(bool yes)
    {
    }

    /// <summary> Who of the others play one together right now, where the user sees it. Good until it is asked for again. </summary>
    IReadOnlyList<AnimCouple> Couples => [];

    /// <summary> Somebody the user sees, by their name, as <see cref="Pick(AnimPerson)"/> takes them; null for whom nothing can be played with. </summary>
    AnimPerson? PersonOf(string name)
    {
        foreach (var person in People)
        {
            if (person.Name == name && name.Length > 0)
                return person;
        }

        return null;
    }
}
