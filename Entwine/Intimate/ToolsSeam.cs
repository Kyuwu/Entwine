using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Windows;

namespace Entwine.Intimate;

/// <summary> One other character drawn this frame, as Sync and Line up may pick it. </summary>
internal readonly record struct ToolCandidate(string Name, Vector3 Place, bool Companion);

/// <summary> Who Sync and Line up act on. </summary>
internal readonly record struct ToolPartner(string Name, bool Companion, bool Here, float Distance)
{
    public static readonly ToolPartner Nobody = new(string.Empty, false, false, float.NaN);

    public bool IsNobody => Name.Length == 0;
}

/// <summary> What a press came to: whether it did anything, and one short line for the chat and the log. </summary>
internal readonly record struct ToolSaid(bool Took, string Words);

/// <summary> Who Sync and Line up act on: the rules, with no game types, so they run offline as in the game. </summary>
internal static class ToolsWho
{
    /// <summary> On the user's own card, and for a command without a name: the nearest other character within this many metres. </summary>
    public const float Reach = 3f;

    /// <summary> Who the user's own card and a command without a name act on, in the same words wherever it is said. </summary>
    public const string Whom = "For the one you're with, else the nearest within 3 m.";

    /// <summary> What a command says when there is nobody to act on. </summary>
    public static string NobodyWords(string? asked) => asked is { Length: > 0 } ? $"{asked} is not here." : "Nobody within 3 m.";

    /// <summary> The partner to act on. </summary>
    public static ToolPartner Pick(IReadOnlyList<ToolCandidate> around, Vector3? own, string intimate, string? card, string? asked)
    {
        if (card != null)
            return Named(around, own, card);

        if (asked is { Length: > 0 })
        {
            var best = ToolPartner.Nobody;
            var bestRank = int.MaxValue;
            for (var i = 0; i < around.Count; i++)
            {
                var who = around[i];
                var first = ToolsView.FirstName(who.Name);
                var rank = who.Name.Equals(asked, StringComparison.OrdinalIgnoreCase) ? 0
                    : first.Equals(asked, StringComparison.OrdinalIgnoreCase) ? 1
                    : who.Name.StartsWith(asked, StringComparison.OrdinalIgnoreCase) ? 2
                    : int.MaxValue;
                if (rank == int.MaxValue)
                    continue;

                var distance = DistanceOf(who, own);
                if (rank < bestRank || (rank == bestRank && Closer(distance, best.Distance)))
                    (best, bestRank) = (new ToolPartner(who.Name, who.Companion, true, distance), rank);
            }

            return best;
        }

        if (intimate.Length > 0)
            return Named(around, own, intimate);

        if (own == null)
            return ToolPartner.Nobody;

        var nearest = ToolPartner.Nobody;
        for (var i = 0; i < around.Count; i++)
        {
            var who = around[i];
            var distance = DistanceOf(who, own);
            if (distance <= Reach && Closer(distance, nearest.Distance))
                nearest = new ToolPartner(who.Name, who.Companion, true, distance);
        }

        return nearest;
    }

    /// <summary> One character by the name the scene has; not drawn when it is not among those around. </summary>
    private static ToolPartner Named(IReadOnlyList<ToolCandidate> around, Vector3? own, string name)
    {
        for (var i = 0; i < around.Count; i++)
        {
            var who = around[i];
            if (who.Name == name)
                return new ToolPartner(who.Name, who.Companion, true, DistanceOf(who, own));
        }

        return name.Length > 0 ? new ToolPartner(name, false, false, float.NaN) : ToolPartner.Nobody;
    }

    private static float DistanceOf(in ToolCandidate who, Vector3? own)
        => own is { } at && float.IsFinite(who.Place.X + who.Place.Y + who.Place.Z) ? Vector3.Distance(at, who.Place) : float.NaN;

    private static bool Closer(float distance, float than) => float.IsFinite(distance) && (!float.IsFinite(than) || distance < than);
}
