using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Intimate;

/// <summary> One other character drawn this frame, as Sync and Adjust may pick it, and where the game has it against the user. </summary>
internal readonly record struct ToolCandidate(string Name, Vector3 Place, bool Companion, LineUpOffset Real = default);

/// <summary> Who Sync and Adjust act on. </summary>
internal readonly record struct ToolPartner(string Name, bool Companion, bool Here, float Distance, LineUpOffset Real = default)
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
                    (best, bestRank) = (new ToolPartner(who.Name, who.Companion, true, distance, who.Real), rank);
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
                nearest = new ToolPartner(who.Name, who.Companion, true, distance, who.Real);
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
                return new ToolPartner(who.Name, who.Companion, true, DistanceOf(who, own), who.Real);
        }

        return name.Length > 0 ? new ToolPartner(name, false, false, float.NaN) : ToolPartner.Nobody;
    }

    private static float DistanceOf(in ToolCandidate who, Vector3? own)
        => own is { } at && float.IsFinite(who.Place.X + who.Place.Y + who.Place.Z) ? Vector3.Distance(at, who.Place) : float.NaN;

    private static bool Closer(float distance, float than) => float.IsFinite(distance) && (!float.IsFinite(than) || distance < than);
}

/// <summary> An animation speed set by hand: how slow and how fast it goes, and how it is typed. </summary>
internal static class HandSpeed
{
    public const float Least = 0.4f, Most = Entwine.Deform.PaceModel.Most;

    /// <summary> Within the range, and 1 (the game's own) for no number. </summary>
    public static float Clamp(float speed) => float.IsFinite(speed) ? System.Math.Clamp(speed, Least, Most) : 1f;

    /// <summary> True for a speed that is not the game's own. </summary>
    public static bool Set(float speed) => float.IsFinite(speed) && System.MathF.Abs(speed - 1f) > 0.005f;

    /// <summary> Reads what is typed after "/entwine speed": per cent, or "off" for the game's own. </summary>
    public static bool Read(string typed, out float speed)
    {
        speed = 1f;
        var word = typed.Trim().TrimEnd('%');
        if (word.Equals("off", System.StringComparison.OrdinalIgnoreCase) || word.Equals("reset", System.StringComparison.OrdinalIgnoreCase))
            return true;
        if (!float.TryParse(word, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var percent) || !float.IsFinite(percent))
            return false;

        speed = System.Math.Clamp(percent / 100f, Least, Most);
        return true;
    }
}
