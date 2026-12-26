using System;
using System.Collections.Generic;

namespace Entwine.Pairing;

/// <summary> How one thing stands between the user and a pair, one way. </summary>
internal enum WayState : byte
{
    /// <summary> Nothing of it is on right now. </summary>
    Quiet,

    /// <summary> On, and it got there; or it happened a moment ago, and did. </summary>
    Went,

    /// <summary> On, and on its way. </summary>
    Waits,

    /// <summary> On, and not sent or not shown. </summary>
    Not,
}

/// <summary> One thing one way: how it stands, the short word or time for it, and why it does not arrive, as a sentence; with <see cref="WayState.Went"/> something worth knowing about it. </summary>
internal readonly record struct PairWay(WayState State, string Word, string Why = "")
{
    public static readonly PairWay Quiet = new(WayState.Quiet, "-");
}

/// <summary> One line of the page: what it is, and how it goes to them and comes from them. </summary>
internal sealed class PairLine(string name)
{
    public string Name = name;
    public PairWay To = PairWay.Quiet, From = PairWay.Quiet;

    /// <summary> Since when it is on without having arrived, each way: for a moment it is only on its way. </summary>
    public long ToSince = BoxNotes.Never, FromSince = BoxNotes.Never;

    public bool On => To.State != WayState.Quiet || From.State != WayState.Quiet;
    public bool Stuck => To.State == WayState.Not || From.State == WayState.Not;
}

/// <summary> What the lines of the page are, in their order. </summary>
internal enum PairThing
{
    Setup,
    Companions,
    HandsOnEachOther,
    HandsOnOthers,
    HandsOnSelf,
    HandsOnThings,
    Intimate,
    Cum,
    SyncAdjust,
    Animation,
}

/// <summary> One pair close by, as the page has them. </summary>
internal sealed class PairCard(string identity)
{
    /// <summary> The things by their everyday names, both ways of them; and as the line of what is not on names them. </summary>
    private static readonly string[] Names =
    [
        "Setup and places", "Companions", "Hands on each other", "Hands on others", "Hands on own body", "Hands and feet on things", "Intimate mode", "Cum", "Sync and Adjust", "Animation together",
    ];

    private static readonly string[] Short = ["setup", "companions", "on each other", "on others", "on own body", "on things", "intimate mode", "cum", "Sync, Adjust", "an animation"];

    public readonly string Identity = identity;
    public string Name = string.Empty;

    /// <summary> Whether they are connected, in a word, and what is wrong with it when they are not. </summary>
    public bool Connected;
    public string Standing = string.Empty, Trouble = string.Empty;

    /// <summary> What is known of their Entwine; and that it is an older one. </summary>
    public string Entwine = string.Empty;
    public bool Older;

    /// <summary> When the page last had them on it: since when something is on its way is forgotten while nobody looks. </summary>
    public long FilledAt = BoxNotes.Never;

    /// <summary> How long ago anything was last written for them, and by them. </summary>
    public string Sent = string.Empty, Heard = string.Empty;

    public readonly PairLine[] Lines = Array.ConvertAll(Names, name => new PairLine(name));

    public PairLine this[PairThing thing] => Lines[(int)thing];

    /// <summary> What neither goes to them nor comes from them right now, in one line. </summary>
    public string Quiet { get; private set; } = string.Empty;
    private int quietFor = -1;

    /// <summary> Says anew what goes neither way, when that changed. Without adult content what is for adults is not named. </summary>
    public void SayQuiet(bool adult)
    {
        var which = 0;
        for (var i = 1; i < Lines.Length; i++)
            which |= !Lines[i].On && (adult || (PairThing)i is not (PairThing.Intimate or PairThing.Cum)) ? 1 << i : 0;
        if (which == quietFor)
            return;

        quietFor = which;
        var (off, hands) = (new List<string>(), false);
        for (var i = 0; i < Lines.Length; i++)
        {
            if ((which & (1 << i)) == 0)
                continue;

            // That these are hands is said once, by the first of the four.
            var hand = (PairThing)i is >= PairThing.HandsOnEachOther and <= PairThing.HandsOnThings;
            off.Add(hand && !hands ? $"hands {Short[i]}" : Short[i]);
            hands |= hand;
        }

        Quiet = off.Count == 0 ? string.Empty : Array.TrueForAll(Lines[1..], line => !line.On) ? "Nothing else goes now." : $"Nothing goes now: {string.Join(", ", off)}.";
    }

    /// <summary> How a thing is called while only this of it is on. </summary>
    public void Call(PairThing thing, string? name) => this[thing].Name = name ?? Names[(int)thing];
}

/// <summary> What every pair close by gets of the user right now and what comes from them, by what really was in the boxes. Made anew a few times a second while the page is open, and only then. </summary>
internal sealed class PairReport
{
    /// <summary> What keeps everything from everybody, such as pairing being off; empty for nothing. </summary>
    public string Trouble = string.Empty;

    public readonly List<PairCard> Pairs = new();

    /// <summary> The pairs in sight who no longer fit on the page, those who are not in sight, and the players near who are no pairs, each in one line; empty for none. </summary>
    public string More = string.Empty, Away = string.Empty, Strangers = string.Empty;

    /// <summary> How long ago, in the fewest letters. </summary>
    public static string Ago(long milliseconds) => milliseconds switch
    {
        < 4_000 => "now",
        < 90_000 => $"{milliseconds / 1000} s",
        < 90 * 60_000 => $"{milliseconds / 60_000} min",
        < 36 * 3_600_000L => $"{milliseconds / 3_600_000} h",
        _ => $"{Math.Min(milliseconds / 86_400_000, 999)} days",
    };

    /// <summary> A few names and how many more there are. </summary>
    public static string NamesOf(List<string> names, int most)
        => names.Count <= most ? string.Join(", ", names) : $"{string.Join(", ", names.GetRange(0, most))} and {names.Count - most} more";
}
