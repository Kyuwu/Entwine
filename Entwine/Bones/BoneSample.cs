using System.Numerics;
using Entwine.Deform;

namespace Entwine.Bones;

internal enum BoneStatus : byte
{
    Ok,
    NoCharacter,
    CharacterGone,
    NoModel,
    NotACharacterModel,
    NoSkeleton,
    BoneNotFound,
    PoseNotReady,
}

public enum BoneAxis
{
    PlusX,
    MinusX,
    PlusY,
    MinusY,
    PlusZ,
    MinusZ,
}

/// <summary> Where in the frame the bones are read. </summary>
public enum SamplePoint
{
    /// <summary> After animation, physics and other plugins' bone edits, before drawing. </summary>
    RenderHook = 0,

    /// <summary> At the plugin framework update, before the frame's animation. One frame old; for comparison only. </summary>
    FrameworkUpdate = 1,
}

/// <summary> One bone's world transform at one moment. </summary>
internal struct BoneSample
{
    public BoneStatus Status;
    public Vector3 Position;
    public Quaternion Rotation;

    // For the diagnostics display.
    public Vector3 ModelPosition;
    public int Partial;
    public int Index;

    public readonly bool Ok => Status == BoneStatus.Ok;

    /// <summary> The given bone axis as a unit vector in world space. </summary>
    public readonly Vector3 Axis(BoneAxis axis) => Vector3.Transform(axis.ToVector(), Rotation);
}

internal struct LinkSnapshot
{
    public BoneSample A;
    public BoneSample B;
    public long Frame;
    public SamplePoint Point;

    public readonly bool Ok => A.Ok && B.Ok;
}

internal static class BoneMath
{
    public static Vector3 ToVector(this BoneAxis axis) => axis switch
    {
        BoneAxis.PlusX => Vector3.UnitX,
        BoneAxis.MinusX => -Vector3.UnitX,
        BoneAxis.PlusY => Vector3.UnitY,
        BoneAxis.MinusY => -Vector3.UnitY,
        BoneAxis.PlusZ => Vector3.UnitZ,
        _ => -Vector3.UnitZ,
    };

    public static string Label(this BoneAxis axis) => axis switch
    {
        BoneAxis.PlusX => "+X",
        BoneAxis.MinusX => "-X",
        BoneAxis.PlusY => "+Y",
        BoneAxis.MinusY => "-Y",
        BoneAxis.PlusZ => "+Z",
        _ => "-Z",
    };

    /// <summary>
    /// Angle between two directions in degrees, worked out as DeformMath.AngleDegrees does, except that it is NaN
    /// rather than 0 when either has no length: for showing, where no number is better than a made-up one.
    /// </summary>
    public static float AngleDegrees(Vector3 u, Vector3 v)
        => u.Length() < 1e-6f || v.Length() < 1e-6f ? float.NaN : DeformMath.AngleDegrees(u, v);

    /// <summary> Size of the rotation that turns one orientation into the other, in degrees. </summary>
    public static float RotationDegrees(Quaternion a, Quaternion b)
    {
        var dot = System.Math.Clamp(System.MathF.Abs(Quaternion.Dot(a, b)), 0f, 1f);
        return 2f * System.MathF.Acos(dot) * (180f / System.MathF.PI);
    }

    public static string Describe(this BoneStatus status) => status switch
    {
        BoneStatus.Ok => "ok",
        BoneStatus.NoCharacter => "no character picked",
        BoneStatus.CharacterGone => "character is gone",
        BoneStatus.NoModel => "character has no model loaded",
        BoneStatus.NotACharacterModel => "not a character model",
        BoneStatus.NoSkeleton => "skeleton not loaded",
        BoneStatus.BoneNotFound => "bone not found on this character",
        BoneStatus.PoseNotReady => "pose not ready",
        _ => status.ToString(),
    };
}
