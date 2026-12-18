using System.Numerics;

namespace Entwine.Cum;

/// <summary> Where one piece of a stand-in's cum model is, in the world: its middle, its turn, how big as times the model's own piece (drop and splat 1 cm across the radius, ring 0.5 cm); a zero size: folded away, not shown. </summary>
internal struct CumBonePose
{
    public Vector3 At;
    public Quaternion Turn;
    public Vector3 Size;
}

/// <summary> One stand-in's worth of cum, for one look: a pose for each of its 256 pieces (0-63 drops, 64-127 splats, 128-255 rope rings: ring k of tube t is 128 + 8t + k). </summary>
internal sealed class CumStandInPose
{
    public const int Pieces = 256, Drops = 0, Splats = 64, Rings = 128, Tubes = 16, RingsPerTube = 8;
    public readonly CumBonePose[] Bones = new CumBonePose[Pieces];
    public int Look;
    public int Used;
}
