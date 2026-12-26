using System;
using System.Runtime.CompilerServices;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace Entwine.Companions;

/// <summary> Which names the user's game takes. The Chinese game names its players otherwise, and the Glamourer and Customize+ made for it ask the game itself. </summary>
internal static class ClientNames
{
    private static NameRule? known;

    /// <summary> Stands in for the game's own answer where there is no game. </summary>
    internal static Func<string, bool>? Pretend
    {
        get => pretend;
        set => (pretend, known) = (value, null);
    }

    private static Func<string, bool>? pretend;

    /// <summary> How a name has to look here. As long as the game cannot tell: two words, as nearly everywhere. </summary>
    public static NameRule Rule
    {
        get
        {
            if (known is { } rule)
                return rule;

            known = CompanionNames.RuleOf(Takes);
            if (known == NameRule.OneWord)
                FileLog.Write("companions: names in this game are one word of up to six characters, so companions are named that way too");
            return known ?? NameRule.TwoWords;
        }
    }

    /// <summary> Whether the game itself takes this as a player's name. </summary>
    public static bool Takes(string name)
    {
        if (pretend != null)
            return pretend(name);

        try
        {
            return Asked(name);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary> On its own, so that a game library without this is an answer like any other and no crash. </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Asked(string name) => UIGlobals.IsValidPlayerCharacterName(name);

    /// <summary> What keeps a name from being one here, in words for the window; empty when it is fine. </summary>
    public static string Problem(string name)
    {
        var rule = Rule;
        var problem = CompanionNames.Problem(name, rule);
        return problem.Length == 0 && rule == NameRule.OneWord && !Takes(name) ? "Your game does not take that name. Try another." : problem;
    }
}
