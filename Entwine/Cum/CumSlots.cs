using System.Numerics;

namespace Entwine.Cum;

/// <summary> The three kinds of piece a stand-in has. </summary>
internal enum CumKind : byte
{
    Drop,
    Splat,
    Tube,
}

/// <summary> Keeps track of which drop, splat and rope slots are in use on each stand-in.
/// A piece keeps its slot until it ends, so nothing jumps between stand-ins. </summary>
internal sealed class CumSlots
{
    public const int Looks = 4, StandIns = 3;
    public const int DropsEach = 64, SplatsEach = 64, TubesEach = CumStandInPose.Tubes;

    // One bit a slot, set while taken: per look and stand-in.
    private readonly ulong[] drops = new ulong[Looks * StandIns];
    private readonly ulong[] splats = new ulong[Looks * StandIns];
    private readonly ulong[] tubes = new ulong[Looks * StandIns];

    /// <summary> Takes a free slot of a kind; false when the look's stand-ins are all full of it. <paramref name="index"/> counts within the kind. </summary>
    public bool Take(int look, CumKind kind, out int stand, out int index)
    {
        var all = Bits(kind);
        var room = Room(kind);
        for (stand = 0; stand < StandIns; stand++)
        {
            var used = all[look * StandIns + stand];
            var free = ~used & Full(room);
            if (free == 0)
                continue;

            index = BitOperations.TrailingZeroCount(free);
            all[look * StandIns + stand] = used | (1UL << index);
            return true;
        }

        (stand, index) = (-1, -1);
        return false;
    }

    /// <summary> Gives a slot back. </summary>
    public void Give(int look, CumKind kind, int stand, int index)
    {
        if (look < 0 || look >= Looks || stand < 0 || stand >= StandIns || index < 0 || index >= Room(kind))
            return;

        Bits(kind)[look * StandIns + stand] &= ~(1UL << index);
    }

    public bool Taken(int look, CumKind kind, int stand, int index)
        => look is >= 0 and < Looks && stand is >= 0 and < StandIns && index >= 0 && index < Room(kind) && (Bits(kind)[look * StandIns + stand] & (1UL << index)) != 0;

    /// <summary> How many slots of a stand-in are taken. </summary>
    public int Used(int look, int stand)
    {
        var at = look * StandIns + stand;
        return BitOperations.PopCount(drops[at]) + BitOperations.PopCount(splats[at]) + BitOperations.PopCount(tubes[at]);
    }

    /// <summary> How many stand-ins a look needs now: up to the last one with anything on it. </summary>
    public int Wanted(int look)
    {
        for (var stand = StandIns - 1; stand >= 0; stand--)
        {
            if (Used(look, stand) > 0)
                return stand + 1;
        }

        return 0;
    }

    /// <summary> Whether a stand-in has three quarters of any kind taken: the next one is needed soon. </summary>
    public bool NearlyFull(int look, int stand)
    {
        var at = look * StandIns + stand;
        return 4 * BitOperations.PopCount(drops[at]) >= 3 * DropsEach || 4 * BitOperations.PopCount(splats[at]) >= 3 * SplatsEach
               || 4 * BitOperations.PopCount(tubes[at]) >= 3 * TubesEach;
    }

    /// <summary> Every slot of the look free. </summary>
    public void Clear(int look)
    {
        for (var stand = 0; stand < StandIns; stand++)
            drops[look * StandIns + stand] = splats[look * StandIns + stand] = tubes[look * StandIns + stand] = 0;
    }

    /// <summary> The model's bone for a drop or splat slot, or the first ring of a tube slot. </summary>
    public static int BoneOf(CumKind kind, int index) => kind switch
    {
        CumKind.Drop => CumStandInPose.Drops + index,
        CumKind.Splat => CumStandInPose.Splats + index,
        _ => CumStandInPose.Rings + index * CumStandInPose.RingsPerTube,
    };

    private ulong[] Bits(CumKind kind) => kind == CumKind.Drop ? drops : kind == CumKind.Splat ? splats : tubes;

    private static int Room(CumKind kind) => kind == CumKind.Drop ? DropsEach : kind == CumKind.Splat ? SplatsEach : TubesEach;

    private static ulong Full(int room) => room >= 64 ? ulong.MaxValue : (1UL << room) - 1;
}
