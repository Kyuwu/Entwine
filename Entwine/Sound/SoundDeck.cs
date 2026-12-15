using System;

namespace Entwine.Sound;

/// <summary> A category's sounds as a shuffled deck: each plays once before any plays twice, and never the same one twice in a row. </summary>
internal sealed class SoundDeck
{
    private readonly int[] cards;
    private int next;
    private int last = -1;
    private uint random;

    public SoundDeck(int count, uint seed)
    {
        cards = new int[Math.Max(0, count)];
        for (var i = 0; i < cards.Length; i++)
            cards[i] = i;
        random = seed == 0 ? 0x9E3779B9u : seed;
        next = cards.Length;
    }

    public int Count => cards.Length;

    /// <summary> The next sound to play; -1 for an empty deck. </summary>
    public int Draw()
    {
        if (cards.Length == 0)
            return -1;

        if (next >= cards.Length)
        {
            Shuffle();
            if (cards.Length > 1 && cards[0] == last)
            {
                var swap = 1 + (int)(Next() % (uint)(cards.Length - 1));
                (cards[0], cards[swap]) = (cards[swap], cards[0]);
            }

            next = 0;
        }

        last = cards[next++];
        return last;
    }

    private void Shuffle()
    {
        for (var i = cards.Length - 1; i > 0; i--)
        {
            var j = (int)(Next() % (uint)(i + 1));
            (cards[i], cards[j]) = (cards[j], cards[i]);
        }
    }

    private uint Next()
    {
        random ^= random << 13;
        random ^= random >> 17;
        random ^= random << 5;
        return random;
    }
}
