using Entwine.Pairing;

namespace Entwine.Anims;

/// <summary> What a moving picture is of: an animation out of the user's own list, or one that a pair sent, for which there is no tile here. </summary>
internal sealed record AnimPicture(string Title, bool Adult, AnimTile? Tile = null, AnimParcel? Parcel = null)
{
    public static AnimPicture Of(AnimTile tile) => new(tile.Name, tile.Adult, tile);
    public static AnimPicture Of(AnimParcel parcel, bool adult) => new(parcel.Title, adult, Parcel: parcel);

    /// <summary> Two with the same are drawn from the same clips. </summary>
    public object Key => Tile is { } tile ? tile.Clips : Parcel!;

    /// <summary> For the user alone; the two have a spot each, opposite each other; and what it is made for. </summary>
    public bool Solo => Tile is { Solo: true };
    public bool OwnSpots => Tile?.OwnSpots ?? Parcel?.Opposite != null;
    public AnimPlace Place => Tile?.Anim.Place ?? AnimPlace.Free;
}

/// <summary> An animation that played and is over: with whom, which part the user had, and why it ended.
/// The reason goes on after "ended:", and is empty when the user stopped it. </summary>
internal sealed record AnimLast(AnimPicture Picture, AnimPerson With, string Why, int Mine, bool Gives);

/// <summary> A pair asks the user to play this. <paramref name="Not"/>: what was in the way as the user said yes; empty for nothing. </summary>
internal sealed record AnimAsk(AnimPicture Picture, AnimPerson Who, int Mine, bool Gives, string Not = "");

/// <summary> Two others who play one together, as the user sees it. </summary>
internal readonly record struct AnimCouple(string One, string Other, string Title);

/// <summary> One that goes on besides the one that is shown: who has the first place in it, empty for the user, and who is with them, empty for nobody. "Gives": the first one has the giver's part.
/// "Waits": it did not begin yet, as one of them is still to come or to say yes. </summary>
internal readonly record struct AnimBeside(string One, string Other, string Title, bool Gives, bool Waits = false);

/// <summary> Why one ended, for the user. The log has words of its own (<see cref="AnimEnds"/>). </summary>
internal static class AnimWhy
{
    /// <summary> The user picked that nothing for adults goes with this pair. </summary>
    public const string NothingAdult = "nothing for adults goes with them";

    /// <summary> What goes on after "ended:", empty for what the user did on purpose. <paramref name="first"/>: the first name of the other one. </summary>
    public static string Words(string why, string first) => why switch
    {
        "you moved" => "you moved",
        "you jump" => "you jumped",
        "you cast" => "you cast something",
        "you change zones" or "a change of zone" => "you changed zones",
        "you do something else" => "you did something else",
        "a cutscene" => "a cutscene began",
        "Entwine is off" => "Entwine was off",
        "adult content is off" => "adult content went off",
        NothingAdult => $"nothing 18+ with {first}",
        "your character is not drawn" => "you were not drawn",
        "another plugin plays an animation on one of the two" => "another plugin plays an animation",
        "one of the two has another body now" => "a body changed",
        "the one cannot be drawn so far from where they are" => "too far apart",
        "an error" => "an error, see the log",
        AnimEnds.TheyMoved => $"{first} moved",
        "the other one was sent away" => ActorRules.IsBrios(first) ? $"{first} is gone" : $"{first} was sent home",
        "the other one is not drawn" => $"{first} is gone",
        _ when why.StartsWith("you began an emote", System.StringComparison.Ordinal) => "you began an emote",
        _ when why.StartsWith("you are ", System.StringComparison.Ordinal) => why,
        _ => string.Empty,
    };
}
