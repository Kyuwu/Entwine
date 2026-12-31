using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Entwine.Clothes;

namespace Entwine.Pairing;

/// <summary> A pull at a pair's clothes, and theirs at the user's (<see cref="ClothesService"/>). Only for pairs made by hand: nobody can prove who is behind the others. </summary>
internal sealed partial class PairService
{
    /// <summary> How near somebody stands who has a hand on the user's clothes, in metres, with room for a lagging place. </summary>
    private const float PullWithin = 6f;

    /// <summary> At most so many pulls of one pair are looked at in so long, in milliseconds. </summary>
    private const int PullsAtOnce = 6;
    internal static long PullsIn { get; set; } = 10_000;

    /// <summary> The number of the user's last pull: from any one on, so a plugin that began anew is not taken for its last word. </summary>
    private byte pullNumber = (byte)RandomNumberGenerator.GetInt32(1, 256);

    private readonly Dictionary<string, (byte Number, Piece Piece, bool Off, bool Heard)> pulled = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<long>> pullsHeard = new(StringComparer.Ordinal);
    private readonly List<PullIn> pullsIn = new();

    /// <summary> The pair, when they may pull at the user's clothes as far as pairing goes, else null.
    /// Made by hand, not paused, let that close, adult content on for both, and two bodies that take part in it. </summary>
    public PairLink? MayPull(string identity)
        => config.AdultContent && RealPair(identity) is { Auto: false, Light: false } link && link.Clothes != PairClothes.Never && GrownWith(identity)
           && here.TryGetValue(identity, out var seen) && deformer.PairShows(seen.ObjectIndex, seen.GameObjectId) is { Adult: true, NoPart: false }
           && deformer.PairBodyKnown(seen.ObjectIndex, seen.GameObjectId) ? link : null;

    /// <summary> What this pair may do to the user's clothes, for the setup that goes to them. </summary>
    private Loose LooseFor(string identity)
        => config.AdultContent && deformer.ClothesService is { } clothes && RealPair(identity) is { Auto: false, Light: false } link && CloseOf(identity) == PairClose.All ? clothes.OffersTo(link) & ~clothes.OwnBare : Loose.None;

    /// <summary> What can be done to the user's clothes is another by now: it goes to pairs with the next box. </summary>
    public void ClothesChanged() => lastTick = 0;

    /// <summary> The user pulled at this pair's clothes. False when it can't be said to them. </summary>
    public bool PullAt(string identity, Piece piece, bool off)
    {
        pullNumber = pullNumber == byte.MaxValue ? (byte)1 : (byte)(pullNumber + 1);
        if (live is not { Carried: true } work || !work.SayPull(identity, pullNumber, piece, off))
            return false;

        pulled[identity] = (pullNumber, piece, off, false);
        FileLog.Write($"pairing: you pulled {NameOf(identity)}'s {Garments.Word(piece)} {(off ? "off" : "back on")}: they are asked");
        return true;
    }

    /// <summary> What the user's Entwine says to a pull of theirs. </summary>
    public void AnswerPull(string identity, byte number, PullAnswer answer) => live?.SayPullAnswer(identity, number, answer);

    /// <summary> Whether this pair may take the user's clothes off from now on. </summary>
    public void PickClothes(PairLink link, PairClothes clothes)
    {
        link.Clothes = clothes;
        if (clothes != PairClothes.Always)
            deformer.ClothesService?.AskAgain(link);
        FileLog.Write($"pairing: {link.Name} may take your clothes off: {clothes}");
        Changed();
    }

    /// <summary> Every frame: pulls of pairs at the user's clothes, and answers to the user's own. </summary>
    private void PullTick(PairLive work)
    {
        pullsIn.Clear();
        work.TakePulls(pullsIn);
        foreach (var heard in pullsIn)
        {
            if (heard.Answer != PullAnswer.None)
            {
                // An answer to anything but the last pull is about nothing any more, and each pull gets one: asked first, and then yes or no.
                if (!pulled.TryGetValue(heard.From, out var mine) || mine.Number != heard.Number || heard.Answer == PullAnswer.Heard && mine.Heard)
                    continue;

                if (heard.Answer == PullAnswer.Heard)
                    pulled[heard.From] = mine with { Heard = true };
                else
                    pulled.Remove(heard.From);
                deformer.ClothesService?.Answered(NameOf(heard.From), mine.Piece, mine.Off, heard.Answer);
                continue;
            }

            // Somebody who keeps on pulling gets no answers either: each would cost a box.
            if (TooMany(heard.From))
                continue;

            var answer = MayPull(heard.From) is not { } link || here[heard.From].Distance > PullWithin || deformer.ClothesService is not { } clothes
                ? PullAnswer.No : clothes.Hear(link, NameOf(heard.From), heard.Number, heard.Piece, heard.Off);
            work.SayPullAnswer(heard.From, heard.Number, answer);
        }
    }

    private bool TooMany(string identity)
    {
        var now = Environment.TickCount64;
        if (!pullsHeard.TryGetValue(identity, out var times))
            pullsHeard[identity] = times = new List<long>();
        times.RemoveAll(at => now - at > PullsIn);
        times.Add(now);
        return times.Count > PullsAtOnce;
    }
}
