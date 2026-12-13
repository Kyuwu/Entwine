using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> Which way a face bone goes, in the face's own directions: across to its left, up, and out to the front. </summary>
internal enum FaceAxis
{
    Side,
    Up,
    Front,
}

/// <summary> One bone of a face as an expression has it at full: moved by <paramref name="Move"/> (metres on a face of usual size. </summary>
internal readonly record struct FaceMove(string Bone, Vector3 Move, float Turn = 0f, FaceAxis Axis = FaceAxis.Side);

/// <summary> One face a character can make while something is in it. </summary>
internal sealed record Expression(string Id, string Label, string Description, FaceMove[] Moves);

/// <summary> The faces a character can make while something is in it (<see cref="CharacterSetup.Expression"/>). </summary>
internal static class Expressions
{
    public const string None = "";

    /// <summary> The face of somebody pleased with a hand at their ears or tail. </summary>
    public const string Pleased = "bliss";

    public static readonly Expression[] All =
    [
        new("bliss", "Blissful", "Eyes half closed, brows up in the middle, lips apart in a small smile.",
        [
            new("j_f_mabup_01_{s}", new Vector3(0f, -0.0025f, 0f)),
            new("j_f_mabdn_01_{s}", new Vector3(0f, 0.0008f, 0f)),
            new("j_f_mmayu_{s}", new Vector3(0f, 0.0018f, 0f)),
            new("j_f_mayu_{s}", new Vector3(0f, -0.0004f, 0f)),
            new("j_f_uslip_{s}", new Vector3(0.0004f, 0.0009f, 0f)),
            new("j_f_dslip_{s}", new Vector3(0.0004f, 0.0009f, 0f)),
            new("j_f_ago", Vector3.Zero, 4f),
        ]),
        new("gasp", "Gasping", "Eyes wide, brows up, mouth open.",
        [
            new("j_f_mabup_01_{s}", new Vector3(0f, 0.0012f, 0f)),
            new("j_f_mabdn_01_{s}", new Vector3(0f, -0.0006f, 0f)),
            new("j_f_mayu_{s}", new Vector3(0f, 0.0025f, 0f)),
            new("j_f_mmayu_{s}", new Vector3(0f, 0.0028f, 0f)),
            new("j_f_ulip_01_{s}", new Vector3(0f, 0.0008f, 0f)),
            new("j_f_ago", Vector3.Zero, 13f),
        ]),
        new("dazed", "Dazed", "Eyes rolled up and half closed, mouth open, the tongue a little out.",
        [
            new("j_f_eye_{s}", Vector3.Zero, -16f),
            new("j_f_mabup_01_{s}", new Vector3(0f, -0.002f, 0f)),
            new("j_f_mmayu_{s}", new Vector3(0f, 0.0015f, 0f)),
            new("j_f_ago", Vector3.Zero, 10f),
            new("j_f_bero_01", new Vector3(0f, 0f, 0.005f)),
        ]),
        new("bite", "Biting lip", "Eyes shut, brows drawn together, the lower lip pulled up.",
        [
            new("j_f_mabup_01_{s}", new Vector3(0f, -0.0038f, 0f)),
            new("j_f_mabdn_01_{s}", new Vector3(0f, 0.0014f, 0f)),
            new("j_f_mmayu_{s}", new Vector3(-0.001f, -0.0015f, 0f)),
            new("j_f_mayu_{s}", new Vector3(0f, -0.0006f, 0f)),
            new("j_f_dlip_01_{s}", new Vector3(0f, 0.0012f, -0.0006f)),
            new("j_f_uslip_{s}", new Vector3(0f, 0f, -0.0005f)),
            new("j_f_dslip_{s}", new Vector3(0f, 0f, -0.0005f)),
        ]),
    ];

    /// <summary> The face of a climax for the body entered: eyes rolled up under half closed lids, the inner brows up, the mouth open. </summary>
    public static readonly Expression PeakTaking = new("peak-taking", "Climax", "Eyes rolled up and half closed, inner brows up, mouth open.",
    [
        new("j_f_eye_{s}", Vector3.Zero, -12f),
        new("j_f_mabup_01_{s}", new Vector3(0f, -0.0026f, 0f)),
        new("j_f_mabdn_01_{s}", new Vector3(0f, 0.0006f, 0f)),
        new("j_f_mmayu_{s}", new Vector3(-0.0006f, 0.0024f, 0f)),
        new("j_f_mayu_{s}", new Vector3(0f, -0.0005f, 0f)),
        new("j_f_ulip_01_{s}", new Vector3(0f, 0.0008f, 0f)),
        new("j_f_ago", Vector3.Zero, 13f),
    ]);

    /// <summary> The face of a climax for the body whose plug is in: eyes shut, brows drawn down and together, the mouth a little open. </summary>
    public static readonly Expression PeakGiving = new("peak-giving", "Climax", "Eyes shut, brows drawn together, mouth a little open.",
    [
        new("j_f_mabup_01_{s}", new Vector3(0f, -0.0038f, 0f)),
        new("j_f_mabdn_01_{s}", new Vector3(0f, 0.0014f, 0f)),
        new("j_f_mmayu_{s}", new Vector3(-0.0010f, -0.0012f, 0f)),
        new("j_f_mayu_{s}", new Vector3(0f, -0.0006f, 0f)),
        new("j_f_uslip_{s}", new Vector3(0.0005f, 0f, -0.0004f)),
        new("j_f_dslip_{s}", new Vector3(0.0005f, 0f, -0.0004f)),
        new("j_f_ago", Vector3.Zero, 7f),
    ]);

    /// <summary> The expression with this id, or null for none or one not known here (a newer plugin's). </summary>
    public static Expression? Find(string? id)
    {
        if (string.IsNullOrEmpty(id))
            return null;

        foreach (var expression in All)
        {
            if (expression.Id == id)
                return expression;
        }

        return null;
    }

    /// <summary> True for none, and for every expression known here. </summary>
    public static bool Known(string? id) => string.IsNullOrEmpty(id) || Find(id) != null;
}
