using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text.Json;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Companions;

/// <summary> One moving part of a model: how it stands to the whole at a moment, in the model's own space. </summary>
internal readonly record struct OrbiterPart(Vector3 At, Quaternion Turn, float Size)
{
    public static readonly OrbiterPart Still = new(Vector3.Zero, Quaternion.Identity, 1f);
}

/// <summary> How a model lies in a hand, in its own space: the point the fist closes round, which way past the thumb and which way its front lies, how thick it is there
/// as a radius in metres (0 for one with no handle, which floats just over the hand), and its size there. </summary>
internal readonly record struct OrbiterGrip(Vector3 At, float Radius, float Size)
{
    public static OrbiterGrip Over(float low, float size) => new(new Vector3(0f, low - 0.09f / size, 0f), 0f, size);
}

/// <summary> How a model goes into an opening, in its own space: its tip, the way it points (from its base to its tip), how far it goes in from the tip, and how thick it is
/// on the way, as a radius; in metres at its own size. </summary>
internal readonly record struct OrbiterFit(Vector3 Tip, Vector3 Way, float Length, float Radius);

/// <summary> A model's own look, for one of the user's own: its material file, and the textures that material names, by game path, with the file each is read from. </summary>
internal sealed record OrbiterLook(string Material, IReadOnlyDictionary<string, string> Textures);

/// <summary> One model that can circle the user: its shape, its paints, and how its parts move. Its middle is at the origin, up is +y and its front is +z. </summary>
internal sealed class OrbiterModel
{
    /// <summary> How it goes into an opening; null for one that does not. </summary>
    public OrbiterFit? Fit { get; init; }

    /// <summary> Only with adult content on, and never for a body that takes no part in it: not in the list then, and not shown. </summary>
    public bool Adult { get; set; }

    /// <summary> In the climax of a round alone it is in, it pumps and cums. </summary>
    public bool Cums { get; init; }

    /// <summary> How many slices the shaft of one that goes in is cut into, one bone each, bones 1 up from where it stops going in to its tip: its chain of bones in an opening,
    /// bent there as a penis is (FriendState), and how it pumps. </summary>
    public const int Slices = FriendState.Bones;

    /// <summary> Its shaft is in slices: one that goes in. </summary>
    public bool Sliced => Fit != null && Parts > Slices;

    /// <summary> The bone its balls are on, which swing a little as it moves; -1 for none. Where they hang from, and their middle, in its own space. </summary>
    public int Balls { get; init; } = -1;
    public Vector3 BallsFrom { get; init; }
    public Vector3 BallsMiddle { get; init; }

    /// <summary> Where its shaft's middle line runs, across its way (+y), in its own space at its own size: its slices swell round it. </summary>
    public Vector3 Line { get; init; }

    /// <summary> Where each joint of its chain lies in its own space, on its shaft's own middle, its tip past the last (Slices + 1 points): a model of the user's own, measured,
    /// whose shaft may be a little bent. Null for one made straight on its line. </summary>
    public Vector3[]? Joints { get; init; }

    /// <summary> The slice bone a point of its shaft is on: 1 up from where it stops going in to its tip, by how far along it is; 0 short of there. </summary>
    public static int SliceOf(Vector3 at, OrbiterFit fit)
    {
        var stop = fit.Tip - fit.Way * fit.Length;
        var share = Vector3.Dot(at - stop, fit.Way) / MathF.Max(fit.Length, 1e-4f);
        return share < 0f ? 0 : 1 + Math.Clamp((int)(share * Slices), 0, Slices - 1);
    }

    /// <summary> Where joint "k" of its chain lies, in its own space: on its middle, k slices along from where it stops going in; its tip for k = Slices. </summary>
    public Vector3 Joint(int k)
        => Joints is { } joints && k >= 0 && k < joints.Length ? joints[k] : Fit is { } fit ? fit.Tip - fit.Way * (fit.Length * (1f - (float)k / Slices)) : Vector3.Zero;

    /// <summary> How slice "k" turns to lie along its line, for a shaft a little bent: from its own way, joint to joint, to its line's (+y, as it is laid along a way in).
    /// None for a straight one. </summary>
    public Quaternion Straightened(int k)
        => Joints != null && Joint(k + 1) - Joint(k) is var own && own.LengthSquared() > 1e-10f ? DeformMath.FromTo(Vector3.Normalize(own), Vector3.UnitY) : Quaternion.Identity;

    /// <summary> Puts it in the pose with its shaft swelling: "swell" says how much thicker it is at a share of the way from where it stops (0) to its tip (1); 1 is as it is.
    /// Only for one that <see cref="Cums"/>; it neither spins nor moves its parts. </summary>
    public void Pose(CumStandInPose pose, Vector3 place, Quaternion turn, float size, Func<float, float> swell)
    {
        Array.Clear(pose.Bones);
        for (var i = 0; i < Parts; i++)
        {
            var slice = i >= 1 && i <= Slices && Sliced;
            var s = slice ? Math.Clamp(swell((i - 0.5f) / Slices), 0.5f, 2f) : 1f;
            var scale = new Vector3(s, 1f, s);

            // Round each slice's own middle: a measured shaft's lies off a straight line.
            var middle = slice ? Joint(i - 1) : Line;
            var line = new Vector3(middle.X, 0f, middle.Z) * size;

            // Wider round its middle line, not round the model's middle: the line stays where it is.
            pose.Bones[i] = new CumBonePose { At = place + Vector3.Transform(line - line * scale, turn), Turn = turn, Size = scale * size };
        }

        pose.Used = Parts;
    }

    /// <summary> Bends its shaft along its chain as the engine left it in an opening: each slice from its joint as the chain has it there, turned as the chain is and as thin as it
    /// is left there, its swelling kept; a shaft a little bent lies along the chain, each slice turned straight. How much of the bend shows goes by how much of the chain shows:
    /// with none it lies as it floats. Its base and balls go with the first joint. </summary>
    public void Bend(CumStandInPose pose, Vector3 place, Quaternion turn, float size, FriendState chain)
    {
        if (!Sliced || !(chain.Shown > 0f))
            return;

        var shown = Math.Clamp(chain.Shown, 0f, 1f);
        Vector3 Where(int k) => place + Vector3.Transform(Joint(k) * size, turn);
        for (var k = 0; k < Slices; k++)
        {
            var bone = pose.Bones[1 + k];
            var joint = Joint(k);

            // Where the engine bent it, from where it lay straight for the engine: so what it shows now stays where it floats now, as the bend comes and goes.
            var at = chain.Bent[k] + (Where(k) - chain.Straight[k]) * (1f - shown);
            var turned = Quaternion.Normalize(chain.Turned[k] * turn * Quaternion.Slerp(Quaternion.Identity, Straightened(k), shown));
            var thin = Math.Clamp(chain.Thinned[k], 0.05f, 1f);
            var scale = new Vector3(bone.Size.X * thin, bone.Size.Y, bone.Size.Z * thin);
            pose.Bones[1 + k] = new CumBonePose { At = at - Vector3.Transform(joint * scale, turned), Turn = turned, Size = scale };
        }

        var first = chain.Bent[0] + (Where(0) - chain.Straight[0]) * (1f - shown);
        var shift = first - Where(0);
        for (var i = 0; i < Parts; i++)
        {
            if (i == 0 || i > Slices)
                pose.Bones[i].At += shift;
        }
    }

    /// <summary> Swings its balls about where they hang from, so that their middle is "off" further, in the world: a little, as it moves. </summary>
    public void Swing(CumStandInPose pose, Vector3 off)
    {
        if (Balls < 0 || Balls >= Parts)
            return;

        var root = pose.Bones[0];
        var from = root.At + Vector3.Transform(BallsFrom * root.Size, root.Turn);
        var lever = Vector3.Transform((BallsMiddle - BallsFrom) * root.Size, root.Turn);
        var swing = lever.LengthSquared() > 1e-10f && (lever + off).LengthSquared() > 1e-10f ? DeformMath.FromTo(Vector3.Normalize(lever), Vector3.Normalize(lever + off)) : Quaternion.Identity;
        var turned = Quaternion.Normalize(swing * root.Turn);
        pose.Bones[Balls] = new CumBonePose { At = from - Vector3.Transform(BallsFrom * root.Size, turned), Turn = turned, Size = root.Size };
    }

    /// <summary> Where the middle of its balls is in the world, in the pose as it stands; for their swing. </summary>
    public Vector3 BallsAt(CumStandInPose pose)
    {
        var root = pose.Bones[0];
        return root.At + Vector3.Transform(BallsMiddle * root.Size, root.Turn);
    }

    /// <summary> Its own material and textures, for a model of the user's own; null for paints of Entwine's own. </summary>
    public OrbiterLook? Look { get; init; }

    /// <summary> Its mesh when it was read from a file, not made by <see cref="Shape"/>. </summary>
    public CumModelWriter.Mesh? Made { get; init; }

    /// <summary> What the settings know it by, and its files are named for: never changed once it is out. </summary>
    public required string Id { get; init; }

    /// <summary> What the window calls it. </summary>
    public required string Name { get; init; }

    public required CumMaterial.Paint[] Paints { get; init; }

    /// <summary> How many parts move by themselves: the first bones, one each. </summary>
    public int Parts { get; init; } = 1;

    /// <summary> Where part "part" is after "seconds". </summary>
    public Func<int, float, OrbiterPart> Move { get; init; } = (_, _) => OrbiterPart.Still;

    /// <summary> A turn of its own about its middle line, in radians a second. </summary>
    public float Spin { get; init; }

    /// <summary> How it lies in a hand. Up in the model (+y) goes out past the thumb, its front (+z) the way the palm faces. </summary>
    public required OrbiterGrip Grip { get; init; }

    public required Action<OrbiterShapes> Shape { get; init; }

    public CumModelWriter.Mesh Build()
    {
        if (Made != null)
            return Made;

        var shapes = new OrbiterShapes();
        Shape(shapes);
        var mesh = shapes.Done();

        // One that goes in has its shaft in slices: its chain of bones in an opening.
        if (Sliced && Fit is { } fit)
        {
            for (var v = 0; v < mesh.Vertices.Length; v++)
                mesh.Vertices[v].Bone = SliceOf(mesh.Vertices[v].At, fit);
        }

        return mesh;
    }

    /// <summary> Puts its parts in the pose, all else folded away. </summary>
    public void Pose(CumStandInPose pose, Vector3 place, Quaternion turn, float size, float seconds)
    {
        Array.Clear(pose.Bones);
        var whole = Quaternion.Normalize(turn * Quaternion.CreateFromAxisAngle(Vector3.UnitY, Spin * seconds % MathF.Tau));
        for (var i = 0; i < Parts; i++)
        {
            var part = Move(i, seconds);
            pose.Bones[i] = new CumBonePose
            {
                At = place + Vector3.Transform(part.At * size, whole),
                Turn = Quaternion.Normalize(whole * part.Turn),
                Size = new Vector3(size * part.Size),
            };
        }

        pose.Used = Parts;
    }
}

/// <summary> The models to pick from: a beating heart, and with adult content on a dildo. They are made here in code: nothing of the game's or of anybody else's is in them.
/// Any other is one of the user's own, read from a file on their computer (OwnModels). </summary>
internal static class OrbiterModels
{
    private static readonly Vector3 Pink = new(1f, 0.45f, 0.68f), Blush = new(1f, 0.6f, 0.7f), Lilac = new(0.72f, 0.58f, 1f);

    /// <summary> Every movement of every model goes round a whole number of times in this many seconds, so its clock can begin anew unseen. </summary>
    public const float WholeSeconds = 1716f;

    public static readonly IReadOnlyList<OrbiterModel> All = [Heart(), Dildo()];

    /// <summary> The models that may be picked and shown now: those for adults only with adult content on. </summary>
    public static IEnumerable<OrbiterModel> Allowed(bool adult)
    {
        foreach (var model in All)
        {
            if (adult || !model.Adult)
                yield return model;
        }
    }

    /// <summary> A model of the user's own is one for adults too once the .json beside it says how it goes into an opening, that it cums or that it has balls. One whose .json cannot
    /// be read, or is far too long for one, counts as one, as nobody knows what it says. </summary>
    internal static bool OwnIsAdult(string path)
    {
        try
        {
            var side = Path.ChangeExtension(path, ".json");
            if (!File.Exists(side))
                return false;
            if (new FileInfo(side).Length >= 1 << 20)
                return true;

            using var document = JsonDocument.Parse(File.ReadAllText(side), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = document.RootElement;
            bool Yes(string key) => root.TryGetProperty(key, out var said) && said.ValueKind == JsonValueKind.True;
            return root.TryGetProperty("tip", out _) || root.TryGetProperty("stop", out _) || Yes("cums") || Yes("balls");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException or JsonException)
        {
            return true;
        }
    }

    /// <summary> The model with this id; the first for one that is not known. </summary>
    public static OrbiterModel Of(string? id)
    {
        foreach (var model in All)
        {
            if (string.Equals(model.Id, id, StringComparison.OrdinalIgnoreCase))
                return model;
        }

        return All[0];
    }

    private static OrbiterModel Heart() => new()
    {
        Id = "heart", Name = "Heart", Grip = OrbiterGrip.Over(-0.09f, 0.7f), Paints = [new(Pink, 0.3f, 0.2f, 0f, 1f)],
        Move = (_, seconds) =>
        {
            // Two quick beats, then a rest.
            var t = seconds % 1.3f;
            var beat = MathF.Exp(-MathF.Pow((t - 0.12f) / 0.07f, 2f)) + 0.6f * MathF.Exp(-MathF.Pow((t - 0.38f) / 0.08f, 2f));
            return OrbiterPart.Still with { Size = 1f + 0.1f * beat };
        },
        Shape = shapes => shapes.Cushion(0, 0, HeartLine(56), 0.045f, scale: 1f, rows: 6),
    };

    /// <summary> For adults only: a toy of pink silicone on a lilac base like a suction cup, 18.6 cm high, of which 15 cm go in, 3.5 cm thick. Held by the shaft above its base;
    /// in a round alone it goes into the user's own vagina or anus. Made here in code, like the heart. </summary>
    private static OrbiterModel Dildo()
    {
        // From the tip to the middle of the base: the head with its ridge, a shaft a little thicker toward the base, and the base's flare.
        (float, float)[] profile =
        [
            (0f, 0.0930f), (0.0045f, 0.0925f), (0.0085f, 0.0905f), (0.0120f, 0.0870f), (0.0148f, 0.0825f), (0.0168f, 0.0772f), (0.0182f, 0.0715f), (0.0190f, 0.0660f),
            (0.0193f, 0.0625f), (0.0186f, 0.0600f), (0.0165f, 0.0580f), (0.0158f, 0.0555f),
            (0.0160f, 0.0500f), (0.0163f, 0.0300f), (0.0167f, 0.0100f), (0.0171f, -0.0100f), (0.0175f, -0.0300f), (0.0178f, -0.0500f),
            (0.0185f, -0.0600f), (0.0210f, -0.0660f), (0.0250f, -0.0700f), (0.0300f, -0.0730f), (0.0340f, -0.0760f), (0.0355f, -0.0800f), (0.0350f, -0.0850f),
            (0.0330f, -0.0890f), (0.0290f, -0.0915f), (0.0150f, -0.0930f), (0f, -0.0930f),
        ];
        // Rows every few millimetres along its shaft, so every slice of its chain has some to bend.
        var rows = new List<(float, float)>(profile[..12]);
        for (var i = 11; i < 17; i++)
        {
            var ((a, top), (b, low)) = (profile[i], profile[i + 1]);
            var steps = Math.Max(1, (int)MathF.Ceiling((top - low) / 0.005f));
            for (var k = 1; k <= steps; k++)
                rows.Add((a + (b - a) * k / steps, top + (low - top) * k / steps));
        }

        var shaftEnd = rows.Count - 1;
        rows.AddRange(profile[18..]);
        var shaped = rows.ToArray();
        return new OrbiterModel
        {
            Id = "dildo", Name = "Dildo", Adult = true, Parts = 1 + OrbiterModel.Slices, Grip = new OrbiterGrip(new Vector3(0f, -0.025f, 0f), 0.0175f, 1f),
            Fit = new OrbiterFit(new Vector3(0f, 0.093f, 0f), Vector3.UnitY, 0.151f, 0.0175f),
            Paints = [new(Pink, 0.02f, 0.2f, 0f, 1f), new(Blush, 0.02f, 0.22f, 0f, 1f), new(Lilac, 0.02f, 0.3f, 0f, 0.9f)],
            Shape = shapes => shapes.Lathe(0, shaped, band => band < 11 ? 0 : band < shaftEnd ? 1 : 2, 36, crease: 55f),
        };
    }

    /// <summary> The outline of a heart, about its middle: 15 cm wide. </summary>
    internal static Vector2[] HeartLine(int points)
    {
        var line = new Vector2[points];
        for (var k = 0; k < points; k++)
        {
            var t = MathF.Tau * k / points;
            var s = MathF.Sin(t);
            line[k] = new Vector2(16f * s * s * s, 13f * MathF.Cos(t) - 5f * MathF.Cos(2f * t) - 2f * MathF.Cos(3f * t) - MathF.Cos(4f * t) + 1f) * 0.0048f;
        }

        return line;
    }
}
