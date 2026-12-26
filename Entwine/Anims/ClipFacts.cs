using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary>
/// What one animation file shows, in a few numbers: enough to say who belongs with whom without opening it again. <paramref name="Why"/> is the reason it can not be shown, null when
/// it can. <paramref name="Key"/> is where its preview is kept, and the same for two files with the same content. <paramref name="Shaft"/> and <paramref name="Open"/> say how much
/// it does with the bones only bodies for adults have: degrees, and centimetres.
/// </summary>
internal sealed record ClipFacts(string? Why, string Key, float Seconds, int Model, float Shaft, float ShaftMoves, float Open)
{
    private static readonly string[] ShaftBones = ["iv_ochinko_a", "iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f"];
    private static readonly string[] OpenBones = ["iv_koumon", "iv_koumon_l", "iv_koumon_r", "iv_omanko", "iv_inshin_l", "iv_inshin_r"];

    /// <summary> Bones that body mods add and that move in a hug as well: the fingers' ends, the toes, and the muscles of the upper arms. </summary>
    private static readonly string[] EverydayBones = ["iv_hito_c_", "iv_naka_c_", "iv_kusu_c_", "iv_ko_c_", "iv_asi_", "iv_nitoukin_"];

    /// <summary> Looked at this many times over its length. </summary>
    private const int Moments = 16;

    /// <summary> True when it moves something an everyday animation leaves alone. </summary>
    public bool Lewd => ShaftMoves > 2f || Shaft > 10f || Open > 0.2f || Stirs;

    /// <summary> True when any bone goes to and fro that only bodies for adults have, a buttock too. Not when it only lies elsewhere than at rest: that is so on every other version of the same body mod. </summary>
    public bool Stirs { get; init; }

    /// <summary> True when the body it was looked at on has every bone it moves. Otherwise it moves some that nobody can name, and nothing can be said about those. </summary>
    public bool Seen { get; init; }

    /// <summary> How it moves, for holding it against another; null when it can not be shown. </summary>
    public ClipShape? Shape { get; init; }

    /// <summary> The body whose bones were asked for, 0 for none, and the print of those bones (<see cref="ClipBody.Print"/>), 0 when they were not known: all of this is only true for them. </summary>
    public int Asked { get; init; }
    public ulong Bones { get; init; }

    private static ClipFacts Not(string why, string key = "") => new(why, key, 0f, 0, 0f, 0f, 0f);

    /// <summary>
    /// Reads a file, and keeps its preview. <paramref name="bodyOf"/> gives the bones of a body by its model (801 for c0801), null for one that is not known.
    /// <paramref name="again"/>: the file could not be opened this time, which says nothing about it, so it is worth another look later.
    /// </summary>
    public static ClipFacts Read(ClipReader reader, string path, Func<int, ClipBody?> bodyOf, PreviewCache previews, out bool again)
    {
        again = false;
        var (key, asked, bones) = ("", 0, 0ul);
        try
        {
            var bytes = reader.Load(path);
            var file = ClipFile.Read(bytes);
            if (!file.Pap.IsHuman)
                return Not("it is not for a person");

            var at = Array.FindIndex(file.Pap.Entries, e => e.Face == 0);
            if (at < 0)
                return Not("it only moves a face");

            var clip = file.Of(file.Pap.Entries[at]);
            asked = file.Pap.ModelId;
            if (Bodies.TakesNoPart(asked))
                return Not("it is made on a body that has no part in this");
            if (bodyOf(asked) is not { } body)
                return Not($"no bones are known for body {asked}") with { Asked = asked };

            // With other bones it is another picture.
            bones = body.Print;
            key = PreviewCache.Key(bytes.Span, at, bones);
            if (ClipTracks.Open(clip, body) is not { } tracks)
                return Not($"its movement cannot be read ({clip.Format})", key) with { Asked = asked, Bones = bones };
            if (previews.Find(key) is null)
            {
                if (PreviewClip.Make(clip, tracks, body) is not { } preview)
                    return Not("it does not move a whole body", key) with { Asked = asked, Bones = bones };
                previews.Keep(key, preview);
            }

            var (shaft, moves, open, stirs) = Signs(clip, tracks, body);
            return new ClipFacts(null, key, clip.Duration, asked, shaft, moves, open)
            {
                Stirs = stirs, Seen = Array.TrueForAll(clip.Bones, b => b < body.Names.Length), Shape = ClipShape.Of(clip, tracks, body), Asked = asked, Bones = bones,
            };
        }
        catch (InvalidDataException e)
        {
            again = reader.Missed;
            return Not(e.Message, key) with { Asked = asked, Bones = bones };
        }
    }

    /// <summary> The same as <see cref="Lewd"/>, for a movement nobody kept anything of; also true for one that moves bones nobody can name. </summary>
    public static bool IsLewd(Clip clip, IClipTracks tracks, ClipBody body)
    {
        var (shaft, moves, open, stirs) = Signs(clip, tracks, body);
        return new ClipFacts(null, "", clip.Duration, 0, shaft, moves, open) { Stirs = stirs }.Lewd || !Array.TrueForAll(clip.Bones, b => b < body.Names.Length);
    }

    /// <summary> How far the bones of a penis are turned from rest and how much they go on turning, added up; how far an opening is from rest at the most; and <see cref="Stirs"/>. </summary>
    private static (float Shaft, float Moves, float Open, bool Stirs) Signs(Clip clip, IClipTracks tracks, ClipBody body)
    {
        var (shaft, open) = (Find(ShaftBones), Find(OpenBones));
        var any = new bool[clip.Tracks];
        for (var track = 0; track < clip.Tracks; track++)
            any[track] = clip.Bones[track] is var bone && bone < body.Names.Length && body.Names[bone].StartsWith("iv_", StringComparison.Ordinal) && !Array.Exists(EverydayBones, b => body.Names[bone].StartsWith(b, StringComparison.Ordinal));
        if (Array.IndexOf(any, true) < 0)
            return default;

        var sampled = new QsTransform[clip.Tracks];
        var first = new QsTransform[clip.Tracks];
        var (off, most, away, stirs) = (new float[shaft.Count], new float[shaft.Count], new float[open.Count], false);
        for (var k = 0; k < Moments; k++)
        {
            tracks.Sample(clip.Duration * k / Moments, any, sampled);
            if (k == 0)
                sampled.CopyTo(first, 0);
            for (var i = 0; !stirs && i < any.Length; i++)
                stirs = any[i] && (Angle(sampled[i].Rotation, first[i].Rotation) > 2f || Vector3.Distance(Place(sampled[i]), Place(first[i])) > 0.002f);
            for (var i = 0; i < shaft.Count; i++)
            {
                var turn = sampled[shaft[i].Track].Rotation;
                off[i] += Angle(turn, body.Rest[shaft[i].Bone].Rotation) / Moments;
                most[i] = MathF.Max(most[i], Angle(turn, first[shaft[i].Track].Rotation));
            }

            for (var i = 0; i < open.Count; i++)
                away[i] += Vector3.Distance(Place(sampled[open[i].Track]), Place(body.Rest[open[i].Bone])) * 100f / Moments;
        }

        var (sum, moves, widest) = (0f, 0f, 0f);
        for (var i = 0; i < shaft.Count; i++)
            (sum, moves) = (sum + off[i], moves + most[i]);
        foreach (var one in away)
            widest = MathF.Max(widest, one);
        return (sum, moves, widest, stirs);

        List<(int Track, int Bone)> Find(string[] names)
        {
            var found = new List<(int, int)>();
            foreach (var name in names)
                if (body.IndexOf(name) is var bone and >= 0 && Array.IndexOf(clip.Bones, bone) is var track and >= 0)
                    found.Add((track, bone));
            return found;
        }

        static Vector3 Place(QsTransform t) => new(t.Translation.X, t.Translation.Y, t.Translation.Z);
        static float Angle(Quaternion a, Quaternion b) => 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(a, b)), 0f, 1f)) * 180f / MathF.PI;
    }
}
