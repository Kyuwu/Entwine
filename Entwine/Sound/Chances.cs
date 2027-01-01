namespace Entwine.Sound;

/// <summary> Numbers by chance, the same ones each time for the same seed. Never keep it in a readonly field: it would give the same number for ever. </summary>
internal struct Chances(uint seed)
{
    // From 0 it would never get away.
    private uint at = seed == 0 ? 0x9E3779B9u : seed;

    public uint Next()
    {
        at ^= at << 13;
        at ^= at >> 17;
        at ^= at << 5;
        return at;
    }

    /// <summary> From 0 to 1. </summary>
    public float Share() => (Next() >> 8 & 0xFFFF) / 65535f;
}
