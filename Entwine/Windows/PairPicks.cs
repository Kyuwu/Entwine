using System;
using System.Collections.Generic;
using Dalamud.Interface;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary> The words of the page about the user and a pair: what each stop of its bars means, and what was picked in a few words. </summary>
internal static class PairPicks
{
    public const string Close = "How close", Plays = "Animations", Cum = "Their cum", Clothes = "My clothes", Rest = "Everyone else", OwnLine = "Own choices, same as everyone else";

    public const string CloseHelp = "How close a pair may get to you. Click a name, or the cog for everyone else.", PlaysHelp = "Whether a pair asks before an animation with you starts. Click a name, or the cog for everyone else.",
        CumHelp = "Where a pair's cum may go on you. Click a name, or the cog for everyone else.", PauseHelp = "Click a name, then Pause: nothing goes to them and nothing comes from them, until you resume.",
        ClothesHelp = "Whether a pair may pull your clothes off, once Clothes is on, on Body. Click a name.", RestHelp = "Counts for new pairs, and for everybody without choices of their own.";

    public static readonly string[] CloseLabels = ["Hands off", "As friends", "Nothing 18+", "Everything"], CloseLabelsEveryday = ["Hands off", "As friends", "Everything"],
        PlaysLabels = ["Never", "Ask me", "Everyday yes", "Always yes"], PlaysLabelsEveryday = ["Never", "Ask me"], CumLabels = ["Nowhere", "On my body", "Inside too", "Anywhere"], ClothesLabels = ["Never", "Ask me", "Always"];

    public static readonly FontAwesomeIcon[] CloseIcons = [FontAwesomeIcon.Ban, FontAwesomeIcon.HandsHelping, FontAwesomeIcon.HandPaper, FontAwesomeIcon.Heart],
        CloseIconsEveryday = [FontAwesomeIcon.Ban, FontAwesomeIcon.HandsHelping, FontAwesomeIcon.Heart], PlaysIcons = [FontAwesomeIcon.Ban, FontAwesomeIcon.Question, FontAwesomeIcon.Check, FontAwesomeIcon.Bolt],
        CumIcons = [FontAwesomeIcon.Ban, FontAwesomeIcon.User, FontAwesomeIcon.Tint, FontAwesomeIcon.Star], ClothesIcons = [FontAwesomeIcon.Ban, FontAwesomeIcon.Question, FontAwesomeIcon.Tshirt];

    private const string Hands = "No touch, no hugs, no kisses.", Friends = "Hugs, and hands on your head, arms and back.", Everything = "Everything you have on, as it comes.";

    public static readonly string[] CloseMeans = [Hands, Friends, "Everything you have on, but nothing 18+.", Everything], CloseMeansEveryday = [Hands, Friends, Everything],
        CumMeans = ["Nothing on you, and they pull out.", "On your body. They pull out, not on your face.", "On your body and inside, not on your face.", "On you, in you and on your face, as it comes."],
        ClothesMeans = ["They pull, and nothing comes off.", "They pull, you're asked.", "What they pull at comes off."];

    /// <summary> The stops of My clothes in their order on the bar, from least to most. </summary>
    public static readonly PairClothes[] ClothesStops = [PairClothes.Never, PairClothes.Ask, PairClothes.Always];

    /// <summary> What each stop of Animations means for somebody of this name, or for everyone else with none. "grown": what is for adults happens with them.
    /// "again": they ask although this was picked, after a Stop. </summary>
    public static string[] PlaysMeans(string name, bool adult, bool grown, PairPlays? again = null)
    {
        if (Means.TryGetValue((name, adult, grown, again), out var made))
            return made;
        if (again is { } picked)
        {
            made = [.. PlaysMeans(name, adult, grown)];
            made[(int)picked] = made[(int)PairPlays.Ask];
            return Means[(name, adult, grown, again)] = made;
        }

        if (Means.Count > 64)
            Means.Clear();
        var (they, asks) = name.Length > 0 ? (name, "asks") : ("They", "ask");
        return Means[(name, adult, grown, null)] = adult
            ?
            [
                $"{they} can't start one with you.", $"{they} {asks}. One yes counts until one of you stops.",
                grown ? $"Everyday ones just start. {they} {asks} for 18+ ones." : "Everyday ones just start. No 18+ ones.", "They all just start, 18+ ones too.",
            ]
            : [$"{they} can't start one with you.", $"{they} {asks} you every time."];
    }

    private static readonly Dictionary<(string Name, bool Adult, bool Grown, PairPlays? Again), string[]> Means = new();

    /// <summary> What is picked, as far as it shows: "Yes" is how their animations begin now, and "Again" that they ask although the user said yes, after a Stop. </summary>
    internal readonly record struct Picks(PairClose Close, PairPlays Yes, PairCum Cum, bool Again)
    {
        public static readonly Picks Usual = new(PairClose.All, PairPlays.Ask, PairCum.Anywhere, false);

        /// <summary> For a pair, or with none for everyone else. With adult content off nothing is told of what is for adults. </summary>
        public static Picks Of(Configuration config, PairLink? link)
        {
            var rule = link != null ? PairRules.For(config, link.Mine, link.Identity) : PairRules.ForRest(config);
            var adult = config.AdultContent;
            var close = !adult && rule.Close == PairClose.Everyday ? PairClose.All : rule.Close;
            var plays = link != null ? PairRules.Plays(config, link) : rule.NoPlays ? PairPlays.Never : PairPlays.Ask;
            if (!adult && plays > PairPlays.Ask)
                plays = PairPlays.Ask;
            return new Picks(close, plays, adult && close == PairClose.All ? rule.Cum : PairCum.Anywhere, plays > PairPlays.Ask && link is { AsksAgain: true });
        }
    }

    private static readonly Dictionary<(Picks, Picks), string> Short = new();

    /// <summary> What was picked in a few words, such as "As friends, everyday animations just start": only what is another than the usual; empty when nothing is. </summary>
    public static string Of(in Picks own, in Picks usual)
    {
        if (own == usual)
            return string.Empty;
        if (Short.TryGetValue((own, usual), out var made))
            return made;

        var said = new List<string>(3);
        if (own.Close != usual.Close)
            said.Add(own.Close switch { PairClose.HandsOff => "hands off", PairClose.Friends => "as friends", PairClose.Everyday => "nothing 18+", _ => "everything you have on" });
        if (own.Again)
            said.Add("asks again until your next yes");
        else if (own.Yes != usual.Yes)
            said.Add(own.Yes switch { PairPlays.Never => "no animations", PairPlays.Ask => "asks for animations", PairPlays.Everyday => "everyday animations just start", _ => "animations just start" });
        if (own.Cum != usual.Cum && own.Close == PairClose.All)
            said.Add(own.Cum switch { PairCum.Nowhere => "not on you", PairCum.Body => "only on your body", PairCum.Inside => "not on your face", _ => "on your face too" });

        var words = string.Join(", ", said);
        if (words.Length > 0)
            words = char.ToUpperInvariant(words[0]) + words[1..];
        return Short[(own, usual)] = words;
    }

    /// <summary> How long a pause still lasts, from when it is over (<see cref="PairRules.PausedUntil"/>). </summary>
    public static string Left(long until)
    {
        if (until == PairRule.Forever)
            return "Until you resume";

        var minutes = (int)Math.Clamp((until - PairRules.Now() + 59_999) / 60_000, 1, Minutes.Length - 1);
        return Minutes[minutes] ??= minutes == 1 ? "1 minute left" : $"{minutes} minutes left";
    }

    private static readonly string?[] Minutes = new string?[61];
}
