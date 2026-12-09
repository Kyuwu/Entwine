using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Windows;

namespace Entwine.Intimate;

// Sync and Line up, with and without intimate mode. Neither is an adult feature: both work before a plug is in and
// with adult content off.
//
// Who: one partner at a time, named as Entwine's scene names them (ToolsWho.Pick). On the user's own Touch card and
// for a command without a name: the one intimate mode is on with, else the nearest other character drawn within 3 m
// (a companion counts). On another character's card: that character. "/entwine sync Mira": that one, at any
// distance. Never the game's target.
// State: one Sync and one Line up per partner, in memory for the session only (no names in the settings file),
// under Deformer.Gate (PartnerTools). The intimate menu and the Touch card draw the partner's one ToolsView.
//
// How a press reaches a paired partner's screen, in and out of intimate mode:
// - What a screen knows: every box ends in three bytes (ToolsWire.TailAt, 317-319): bit 0 knows Sync, bit 1 knows
//   Line up. A box has 17 + 10 x 30 = 317 bytes of records in its 320; plugins from before read 17 + count x 30 and
//   no further, and wrote 0 there, which reads as "knows neither". PairLive writes them in every box it writes anyway
//   and keeps the newest per pair (PairLive.KnowsOf). Until a box of theirs was read, the tooltips end with "Their
//   screen too, with Entwine 1.0 or newer" and the nudges say nothing of it. Intimate mode's record (kind 16) carries
//   the same two bits in byte 5.
// - When boxes go: nothing is asked of the mailbox for Sync and Line up while nothing is pressed. A press (or a
//   line-up that is on, or changed less than 30 s ago) has this screen tell and hear that pair (PairService.ToolsPairs),
//   and knock once: its setup box for them is written again with a mark (PairSync.Knock). Their screen holds a
//   question about that box anyway, so it hears at once, and reads this screen's live box for 30 s.
// - A Sync press: its number (byte 14: 1 to 255, 0 for none) and the ms since it (bytes 6-7, aged at write) sit at
//   the same places in kind 16 and kind 18. While a kind-16 record goes in that pair's box it carries the press;
//   otherwise, for 3 s after the press (ToolsWire.PressFresh), a kind-18 record does. The reader takes the press
//   from either (ToolsWire.TryReadPress) in every newer box of every pair, whatever its own mode, for that pair's
//   one Sync: a newer number at most 3 s old (record age plus mailbox age) is acted on; an older one is logged once.
// - Line up: kind 17 (LineUpWire: byte 5 bit 0 on, bit 1 in the sender's frame; 6-7 change number; 8-9, 10-11,
//   12-13 ahead, right and up in mm; 14-15 turn in 1/100 degree; 16-29 zero) in that pair's box once either side
//   pressed anything of the line-up with them this session, in or out of the mode; written at once on a change.
// - Every record keeps bytes 0-3 and 27-28 at 0. Kinds 16, 17 and 18 each take one of the box's 10 places, in that
//   order after the pets and holds; the oldest pets give way, never a hold. 0.19 skips every kind above 2; 0.20.x
//   and socket-choice builds read kind 16 alone and skip 17 and 18 (proved on frozen copies, PairLiveTests.Wire.cs).
// - Pairing asks what to write, as it does for intimate mode (IntimateService.TryShare): nothing here calls into
//   pairing with the gate held.

/// <summary> One other character drawn this frame, as Sync and Line up may pick it. </summary>
/// <param name="Name"> As Entwine's scene names it. </param>
/// <param name="Place"> Where its body is drawn. </param>
/// <param name="Companion"> One of the user's own companions. </param>
internal readonly record struct ToolCandidate(string Name, Vector3 Place, bool Companion);

/// <summary> Who Sync and Line up act on. </summary>
/// <param name="Here"> Drawn this frame. </param>
/// <param name="Distance"> How far from the user's own body, in metres; not a number while either is not drawn. </param>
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
    /// <param name="around"> Every other character drawn this frame; never the user's own. </param>
    /// <param name="own"> Where the user's own body is drawn; null while it is not. </param>
    /// <param name="intimate"> The one intimate mode is on with, by name; empty while it is off. </param>
    /// <param name="card"> The character whose card it is; null for the user's own card and for a command. </param>
    /// <param name="asked"> A name typed after the command, whole or its first word, any case; null for none. </param>
    public static ToolPartner Pick(IReadOnlyList<ToolCandidate> around, Vector3? own, string intimate, string? card, string? asked)
    {
        if (card != null)
            return Named(around, own, card);

        if (asked is { Length: > 0 })
        {
            // The whole name first, then its first word, then the start of it; of several, the nearest.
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

    // A distance that is a number beats one that is not; of two numbers the smaller.
    private static bool Closer(float distance, float than) => float.IsFinite(distance) && (!float.IsFinite(than) || distance < than);
}
