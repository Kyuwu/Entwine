using System;
using System.Collections.Generic;

namespace Entwine.Companions;

/// <summary> What a chat command asks of the companions. </summary>
internal enum CompanionAsk
{
    Summon,
    Dismiss,
    Toggle,
    DismissAll,
}

/// <summary> "/entwine summon Name", "/entwine dismiss Name", "/entwine dismiss" and "/entwine companion Name". </summary>
internal static class CompanionCommand
{
    /// <summary> Reads what comes after "/entwine": false where it is not about a companion. </summary>
    public static bool Read(string args, out CompanionAsk ask, out string name)
    {
        var words = args.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        name = words.Length > 1 ? words[1].Trim().Trim('"') : string.Empty;
        ask = CompanionAsk.Toggle;
        switch (words.Length > 0 ? words[0].ToLowerInvariant() : string.Empty)
        {
            case "summon":
                ask = CompanionAsk.Summon;
                return true;
            case "dismiss":
                ask = name.Length > 0 ? CompanionAsk.Dismiss : CompanionAsk.DismissAll;
                return true;
            case "companion":
                return true;
            default:
                return false;
        }
    }

    /// <summary> The companion a typed name means: the one called so, else the only one whose name starts with it; with nothing typed, the only one there is. </summary>
    public static CompanionConfig? Pick(IReadOnlyList<CompanionConfig> all, string typed, out string problem)
    {
        problem = string.Empty;
        if (all.Count == 0)
        {
            problem = "You have no companion yet. Make one in the Companions tab.";
            return null;
        }

        var fits = new List<CompanionConfig>();
        foreach (var one in all)
        {
            if (typed.Length > 0 && string.Equals(one.Name, typed, StringComparison.OrdinalIgnoreCase))
                return one;
            if (one.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
                fits.Add(one);
        }

        if (fits.Count == 1)
            return fits[0];

        problem = typed.Length == 0 ? $"Which one? You have {Names(all)}."
            : fits.Count == 0 ? $"No companion is called \"{typed}\". You have {Names(all)}."
            : $"\"{typed}\" fits {Names(fits)}. Type more of the name.";
        return null;
    }

    private static string Names(IReadOnlyList<CompanionConfig> some)
    {
        var names = new string[some.Count];
        for (var i = 0; i < names.Length; i++)
            names[i] = some[i].Name;
        return names.Length <= 2 ? string.Join(" and ", names) : $"{string.Join(", ", names, 0, names.Length - 1)} and {names[^1]}";
    }
}
