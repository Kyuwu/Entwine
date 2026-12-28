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

/// <summary> One bone of a face as an expression has it at full: moved by <paramref name="Move"/> (metres on a face of usual size, X to its left) and turned by <paramref name="Turn"/> degrees about <paramref name="Axis"/>. "{s}" in the name stands for both sides. </summary>
internal readonly record struct FaceMove(string Bone, Vector3 Move, float Turn = 0f, FaceAxis Axis = FaceAxis.Side, FacePart Part = FacePart.Whole)
{
    /// <summary> The same bone on the face's left side and its right, where the name leaves the side open: worked out once, as faces are written every frame. </summary>
    public string? Left { get; } = Bone.Contains("{s}", System.StringComparison.Ordinal) ? Bone.Replace("{s}", "l", System.StringComparison.Ordinal) : null;
    public string? Right { get; } = Bone.Contains("{s}", System.StringComparison.Ordinal) ? Bone.Replace("{s}", "r", System.StringComparison.Ordinal) : null;

    /// <summary> How much of this move shows at a level of the face. </summary>
    public float At(float level) => Part switch
    {
        FacePart.Early => MathF.Max(level, MathF.Min(1f, level * 2.5f)),
        FacePart.Late => level < 1f ? MathF.Max(0f, (level - 0.6f) / 0.4f) : level,
        _ => level,
    };
}

/// <summary> When a move of a face comes as the face comes on: with it, all there by two fifths, or only over the last two fifths. A tongue is up before it is out, and hangs only once it is out. </summary>
internal enum FacePart
{
    Whole,
    Early,
    Late,
}

/// <summary> One face a character can make while something is in it. </summary>
internal sealed record Expression(string Id, string Label, string Description, FaceMove[] Moves, bool Adult = false);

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
        ], Adult: true),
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
        new("smile", "Smile", "A warm smile with the lips together.",
        [
            new("j_f_uslip_{s}", new Vector3(0.0030f, 0.0042f, -0.0012f)),
            new("j_f_dslip_{s}", new Vector3(0.0030f, 0.0042f, -0.0012f)),
            new("j_f_hoho_{s}", new Vector3(0.0008f, 0.0022f, 0.0006f)),
            new("j_f_mabdn_01_{s}", new Vector3(0f, 0.0009f, 0f)),
        ]),
        new("grin", "Grin", "A wide smile with the mouth a little open, eyes narrowed.",
        [
            new("j_f_uslip_{s}", new Vector3(0.0042f, 0.0046f, -0.0018f)),
            new("j_f_dslip_{s}", new Vector3(0.0042f, 0.0040f, -0.0018f)),
            new("j_f_ulip_01_{s}", new Vector3(0f, 0.0016f, 0f)),
            new("j_f_hoho_{s}", new Vector3(0.0010f, 0.0030f, 0.0008f)),
            new("j_f_mabdn_01_{s}", new Vector3(0f, 0.0012f, 0f)),
            new("j_f_mabup_01_{s}", new Vector3(0f, -0.0008f, 0f)),
            new("j_f_ago", Vector3.Zero, 5f),
        ]),
        new("smirk", "Smirk", "One corner of the mouth up, the other brow raised.",
        [
            new("j_f_uslip_l", new Vector3(0.0036f, 0.0046f, -0.0012f)),
            new("j_f_dslip_l", new Vector3(0.0036f, 0.0046f, -0.0012f)),
            new("j_f_hoho_l", new Vector3(0.0008f, 0.0020f, 0f)),
            new("j_f_mayu_r", new Vector3(0f, 0.0032f, 0f)),
            new("j_f_mmayu_r", new Vector3(0f, 0.0020f, 0f)),
            new("j_f_mabup_01_{s}", new Vector3(0f, -0.0010f, 0f)),
        ]),
        new("pout", "Pout", "Lips pushed out and together, brows a little down.",
        [
            new("j_f_ulip_01_{s}", new Vector3(-0.0010f, -0.0004f, 0.0040f)),
            new("j_f_dlip_01_{s}", new Vector3(-0.0010f, 0.0018f, 0.0045f)),
            new("j_f_uslip_{s}", new Vector3(-0.0040f, 0f, 0.0015f)),
            new("j_f_dslip_{s}", new Vector3(-0.0040f, 0.0004f, 0.0015f)),
            new("j_f_mmayu_{s}", new Vector3(-0.0008f, -0.0016f, 0f)),
        ]),
        new("shy", "Shy", "Eyes down, brows up in the middle, a small smile.",
        [
            new("j_f_eye_{s}", Vector3.Zero, 9f),
            new("j_f_mabup_01_{s}", new Vector3(0f, -0.0014f, 0f)),
            new("j_f_mmayu_{s}", new Vector3(0f, 0.0026f, 0f)),
            new("j_f_mayu_{s}", new Vector3(0f, -0.0006f, 0f)),
            new("j_f_uslip_{s}", new Vector3(0.0012f, 0.0016f, 0f)),
            new("j_f_dslip_{s}", new Vector3(0.0012f, 0.0016f, 0f)),
        ]),
        new("angry", "Angry", "Brows down and together, eyes narrowed, mouth tight.",
        [
            new("j_f_mmayu_{s}", new Vector3(-0.0018f, -0.0040f, 0f)),
            new("j_f_mayu_{s}", new Vector3(0f, 0.0010f, 0f)),
            new("j_f_mabup_01_{s}", new Vector3(0f, -0.0012f, 0f)),
            new("j_f_mabdn_01_{s}", new Vector3(0f, 0.0007f, 0f)),
            new("j_f_uslip_{s}", new Vector3(-0.0010f, -0.0022f, 0f)),
            new("j_f_dslip_{s}", new Vector3(-0.0010f, -0.0022f, 0f)),
        ]),
        new("sad", "Sad", "Brows up in the middle, eyes lowered, the corners of the mouth down.",
        [
            new("j_f_mmayu_{s}", new Vector3(0.0006f, 0.0040f, 0f)),
            new("j_f_mayu_{s}", new Vector3(0f, -0.0018f, 0f)),
            new("j_f_mabup_01_{s}", new Vector3(0f, -0.0012f, 0f)),
            new("j_f_eye_{s}", Vector3.Zero, 5f),
            new("j_f_uslip_{s}", new Vector3(0f, -0.0032f, 0f)),
            new("j_f_dslip_{s}", new Vector3(0f, -0.0032f, 0f)),
        ]),
        new("sleepy", "Sleepy", "Eyes almost shut, the face slack.",
        [
            new("j_f_mabup_01_{s}", new Vector3(0f, -0.0031f, 0f)),
            new("j_f_mabdn_01_{s}", new Vector3(0f, 0.0004f, 0f)),
            new("j_f_mayu_{s}", new Vector3(0f, -0.0014f, 0f)),
            new("j_f_mmayu_{s}", new Vector3(0f, -0.0008f, 0f)),
            new("j_f_ago", Vector3.Zero, 2.5f),
        ]),
        new("wink", "Wink", "One eye shut, a smile.",
        [
            new("j_f_mabup_01_l", new Vector3(0f, -0.0038f, 0f)),
            new("j_f_mabdn_01_l", new Vector3(0f, 0.0016f, 0f)),
            new("j_f_hoho_l", new Vector3(0f, 0.0022f, 0f)),
            new("j_f_mayu_l", new Vector3(0f, -0.0012f, 0f)),
            new("j_f_mayu_r", new Vector3(0f, 0.0014f, 0f)),
            new("j_f_uslip_{s}", new Vector3(0.0026f, 0.0036f, -0.0010f)),
            new("j_f_dslip_{s}", new Vector3(0.0026f, 0.0036f, -0.0010f)),
        ]),
        new("tongue", "Tongue out", "Mouth open, the tongue out, cheeky.",
        [
            new("j_f_ago", Vector3.Zero, 12f),
            new("j_f_bero_01", new Vector3(0f, 0.0050f, 0f), -3f, Part: FacePart.Early),
            new("j_f_bero_01", new Vector3(0f, 0f, 0.0170f)),
            new("j_f_bero_02", Vector3.Zero, 8f, Part: FacePart.Late),
            new("j_f_bero_03", Vector3.Zero, 14f, Part: FacePart.Late),
            new("j_f_uslip_{s}", new Vector3(0.0022f, 0.0026f, 0f)),
            new("j_f_dslip_{s}", new Vector3(0.0022f, 0.0026f, 0f)),
            new("j_f_mabup_01_{s}", new Vector3(0f, -0.0006f, 0f)),
        ]),
        new("ahegao", "Ahegao", "Eyes rolled up, mouth wide, the tongue far out.",
        [
            new("j_f_eye_{s}", Vector3.Zero, -20f),
            new("j_f_mabup_01_{s}", new Vector3(0f, -0.0016f, 0f)),
            new("j_f_mmayu_{s}", new Vector3(-0.0004f, 0.0036f, 0f)),
            new("j_f_mayu_{s}", new Vector3(0f, 0.0008f, 0f)),
            new("j_f_hoho_{s}", new Vector3(0f, 0.0012f, 0f)),
            new("j_f_uslip_{s}", new Vector3(0.0016f, 0.0018f, 0f)),
            new("j_f_dslip_{s}", new Vector3(0.0016f, 0.0018f, 0f)),
            new("j_f_ago", Vector3.Zero, 21f),
            new("j_f_bero_01", new Vector3(0f, 0.0045f, 0f), -3f, Part: FacePart.Early),
            new("j_f_bero_01", new Vector3(0f, 0f, 0.0250f)),
            new("j_f_bero_02", Vector3.Zero, 16f, Part: FacePart.Late),
            new("j_f_bero_03", Vector3.Zero, 24f, Part: FacePart.Late),
        ], Adult: true),
    ];

    /// <summary> The face of a kiss: lips pushed out and together, the inner brows up a little. The eyes shut by their lids turning (<see cref="LinkEngine.LidDown"/>). </summary>
    public static readonly Expression Kiss = new("kiss", "Kiss", "Lips out and together.",
    [
        new("j_f_mmayu_{s}", new Vector3(0f, 0.0008f, 0f)),
        new("j_f_ulip_01_{s}", new Vector3(-0.0008f, -0.0003f, 0.0032f)),
        new("j_f_dlip_01_{s}", new Vector3(-0.0008f, 0.0012f, 0.0034f)),
        new("j_f_uslip_{s}", new Vector3(-0.0034f, 0f, 0.0012f)),
        new("j_f_dslip_{s}", new Vector3(-0.0034f, 0.0003f, 0.0012f)),
    ]);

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

    /// <summary> The face of who is worn out after a climax: heavy lids, brows up in the middle, the mouth hanging open. </summary>
    public static readonly Expression Spent = new("spent", "Worn out", "Eyes half closed, inner brows up, mouth hanging open.",
    [
        new("j_f_mabup_01_{s}", new Vector3(0f, -0.0024f, 0f)),
        new("j_f_mabdn_01_{s}", new Vector3(0f, 0.0004f, 0f)),
        new("j_f_mmayu_{s}", new Vector3(-0.0003f, 0.0019f, 0f)),
        new("j_f_mayu_{s}", new Vector3(0f, -0.0004f, 0f)),
        new("j_f_uslip_{s}", new Vector3(0f, -0.0003f, 0f)),
        new("j_f_dslip_{s}", new Vector3(0f, -0.0005f, 0f)),
        new("j_f_ago", Vector3.Zero, 6f),
    ]);

    /// <summary> And how much further the mouth goes with the breath, in at it and out of it. </summary>
    public static readonly Expression Huff = new("huff", "Out of breath", "The mouth opens for the breath.",
    [
        new("j_f_ulip_01_{s}", new Vector3(0f, 0.0006f, 0f)),
        new("j_f_ago", Vector3.Zero, 5.5f),
    ]);

    /// <summary> The face a character makes while something is in it; null for none, or with its faces off. </summary>
    public static Expression? During(CharacterSetup setup) => setup.Faces ? Find(setup.Expression) : null;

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

    /// <summary> Reads what is typed after "/entwine face": a face by its name or the start of it, with or without how strong in per cent, or "off". No face (null) with a strength keeps the face there is. </summary>
    public static bool Ask(string typed, bool adult, out string? id, out float? strength, out string problem)
    {
        (id, strength, problem) = (null, null, string.Empty);
        var words = new System.Collections.Generic.List<string>(typed.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (words.Count > 0 && float.TryParse(words[^1].TrimEnd('%'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var percent) && float.IsFinite(percent))
        {
            strength = Math.Clamp(percent / 100f, 0.1f, CharacterSetup.MaxFaceStrength);
            words.RemoveAt(words.Count - 1);
        }

        var name = string.Join(' ', words);
        if (name.Length == 0)
        {
            problem = strength == null ? "Add a face, as in /entwine face smile 80. Or /entwine face off." : string.Empty;
            return strength != null;
        }

        if (name.Equals("off", StringComparison.OrdinalIgnoreCase) || name.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            id = None;
            return true;
        }

        Expression? found = null;
        foreach (var expression in All)
        {
            if (expression.Adult && !adult)
                continue;
            if (expression.Id.Equals(name, StringComparison.OrdinalIgnoreCase) || expression.Label.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                found = expression;
                break;
            }

            if (found == null && expression.Label.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                found = expression;
        }

        if (found == null)
        {
            var names = new System.Collections.Generic.List<string>();
            foreach (var expression in All)
            {
                if (!expression.Adult || adult)
                    names.Add(expression.Label.ToLowerInvariant());
            }

            problem = $"No face called \"{name}\". There are: {string.Join(", ", names)}.";
            return false;
        }

        id = found.Id;
        return true;
    }

    /// <summary> True for none, and for every expression known here. </summary>
    public static bool Known(string? id) => string.IsNullOrEmpty(id) || Find(id) != null;
}
