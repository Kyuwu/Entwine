using System;
using System.IO;
using System.Numerics;

namespace Entwine.Anims;

/// <summary> What the clip of somebody alone shows that matters for the list. Kept with what is known of its file. </summary>
[Flags]
internal enum LoneSigns : ushort
{
    None = 0,

    /// <summary> Wild: it goes many metres away, or moves as nobody does. Or it lies still far from its spot, where the mod draws something that is not here. </summary>
    Away = 1,

    /// <summary> Still, and beside its spot: made for whoever, or whatever, is on that spot. </summary>
    Aside = 2,

    /// <summary> With nothing under it: up in the air, on a seat that is not there, or over an edge with the legs down. On a chair or in a bed that is as it should be. </summary>
    Hangs = 4,

    /// <summary> As much as a slow dance; and as a dance that is one without anybody saying so, on the feet. </summary>
    Moves = 8,
    Dances = 16,

    /// <summary> The same measure as for two (<see cref="AnimWays"/>). </summary>
    Calm = 32,
    Lively = 64,

    /// <summary> The hands are where they are in one for adults, or the pose is one of those. It can be nothing, but nobody can tell. </summary>
    Grown = 128,

    /// <summary> It goes on: its end is its beginning. Only asked for an emote that is over by itself. </summary>
    Round = 256,

    /// <summary> What is calm and what is lively for a dance: by the measure for all others none would be calm and nearly every one lively. </summary>
    Gentle = 512,
    Swift = 1024,

    All = Away | Aside | Hangs | Moves | Dances | Calm | Lively | Grown | Round | Gentle | Swift,
}

/// <summary> How somebody alone is over the time of their preview, in metres and seconds. </summary>
/// <param name="Off"> How far off their spot the hips are over the floor on average, and <paramref name="Far"/> at the most. </param>
/// <param name="Low"> How high over the floor the lowest joint is at its lowest. </param>
/// <param name="Beside"> How far the hips are beside everything of them that is on the floor, while they are up. </param>
/// <param name="Moves"> Metres a joint moves in a second, on average. </param>
/// <param name="Hands"> For how much of the time a hand is between the legs, 0 to 1; and <paramref name="Knees"/> how far these are apart. </param>
internal readonly record struct LoneLook(AnimKind.Pose Pose, float Off, float Far, float Low, float Beside, float Moves, float Hands, float Knees)
{
    private const int Moments = 32;

    /// <summary> Metres a joint moves in a second. The slowest of the game's own dances has 0.2, the slowest that mods call one 0.13, and what is still seldom more than 0.03. </summary>
    private const float Slow = 0.12f, Dance = 0.18f, Wild = 6f;

    /// <summary> The same for a dance that is calm, up to the first, and for one that is lively, from the second on: the quarters of a real list of seventy-five. </summary>
    private const float Gentle = 0.25f, Swift = 0.75f;

    public LoneSigns Signs
    {
        get
        {
            var still = Moves < Dance;
            var made = Far > 3f || Moves > Wild || Low < -1f || still && Off > 0.7f ? LoneSigns.Away : LoneSigns.None;
            made |= still && Off > 0.3f ? LoneSigns.Aside : LoneSigns.None;
            made |= Low is > 0.14f or < -0.3f || Pose == AnimKind.Pose.Sits && Beside > 0.2f ? LoneSigns.Hangs : LoneSigns.None;
            made |= Moves >= Slow ? LoneSigns.Moves : LoneSigns.None;
            made |= !still && Pose == AnimKind.Pose.Stands ? LoneSigns.Dances : LoneSigns.None;
            made |= Moves <= AnimKind.Quiet ? LoneSigns.Calm : Moves >= AnimKind.Busy ? LoneSigns.Lively : LoneSigns.None;
            made |= Moves is >= Slow and <= Gentle ? LoneSigns.Gentle : Moves >= Swift ? LoneSigns.Swift : LoneSigns.None;
            made |= Hands > 0.3f || Pose == AnimKind.Pose.Bends || Pose == AnimKind.Pose.Lies && Knees > 0.6f ? LoneSigns.Grown : LoneSigns.None;
            return made;
        }
    }

    public static LoneLook Of(PreviewClip clip)
    {
        Span<Vector3> joints = stackalloc Vector3[PreviewClip.Joints];
        ReadOnlySpan<FigureJoint> fingers = [FigureJoint.HandL, FigureJoint.HandR, FigureJoint.FingersL, FigureJoint.FingersR];
        var (pose, moves) = AnimKind.One(clip);
        var (middle, far, low, beside, hands, knees) = (Vector2.Zero, 0f, float.MaxValue, 0f, 0f, 0f);
        for (var k = 0; k < Moments; k++)
        {
            clip.At(clip.Shown * k / Moments, joints);
            var (hips, waist) = (joints[(int)FigureJoint.Hips], joints[(int)FigureJoint.Waist]);
            var spot = Floor(hips);
            (middle, far) = (middle + spot / Moments, MathF.Max(far, spot.Length()));
            var (from, to) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
            foreach (var joint in joints)
            {
                low = MathF.Min(low, joint.Y);
                if (joint.Y < 0.16f)
                    (from, to) = (Vector2.Min(from, Floor(joint)), Vector2.Max(to, Floor(joint)));
            }

            if (hips.Y > 0.3f && from.X <= to.X)
                beside += Vector2.Distance(spot, Vector2.Clamp(spot, from, to)) / Moments;

            var front = Vector3.Cross(joints[(int)FigureJoint.HipL] - joints[(int)FigureJoint.HipR], waist - hips);
            var between = hips + 0.08f * (Vector3.Normalize(hips - waist) + Vector3.Normalize(front));
            var near = float.MaxValue;
            foreach (var finger in fingers)
                near = MathF.Min(near, Vector3.Distance(joints[(int)finger], between));
            hands += near < 0.12f ? 1f / Moments : 0f;
            knees += Vector3.Distance(joints[(int)FigureJoint.KneeL], joints[(int)FigureJoint.KneeR]) / Moments;
        }

        return new LoneLook(pose, middle.Length(), far, low, beside, moves, hands, knees);

        static Vector2 Floor(Vector3 at) => new(at.X, at.Z);
    }

    /// <summary>
    /// Whether a clip goes round, and is not over like a wave: it ends where it began, and either goes on moving over the end or is no way of standing about there, where the game's own emotes
    /// begin and end. False for a file that cannot be read.
    /// </summary>
    public static bool GoesRound(ClipReader reader, string path, Func<int, ClipBody?> bodyOf)
    {
        try
        {
            var file = ClipFile.Read(reader.Load(path));
            Span<int> bones = stackalloc int[2 * PreviewClip.Joints];
            var at = Array.FindIndex(file.Pap.Entries, e => e.Face == 0);
            if (at < 0 || bodyOf(file.Pap.ModelId) is not { } body || !PreviewClip.Find(body, bones))
                return false;
            var clip = file.Of(file.Pap.Entries[at]);
            if (clip.Duration < 0.5f || ClipTracks.Open(clip, body) is not { } tracks)
                return false;

            const float step = 1f / 15f;
            Span<Vector3> first = stackalloc Vector3[PreviewClip.Joints], next = stackalloc Vector3[PreviewClip.Joints], before = stackalloc Vector3[PreviewClip.Joints], last = stackalloc Vector3[PreviewClip.Joints];
            var pose = new ClipPose(clip, tracks, body, bones);
            PreviewClip.Take(pose, bones, 0f, first);
            PreviewClip.Take(pose, bones, step, next);
            PreviewClip.Take(pose, bones, clip.Duration - step, before);
            PreviewClip.Take(pose, bones, clip.Duration, last);
            var (apart, away, back, turn) = (0f, 0f, 0f, 0f);
            for (var j = 0; j < first.Length; j++)
            {
                apart += Vector3.Distance(first[j], last[j]) / first.Length;
                away += Vector3.Distance(next[j], first[j]) / (first.Length * step);
                back += Vector3.Distance(last[j], before[j]) / (first.Length * step);
                turn += Vector3.Distance(next[j] - first[j], last[j] - before[j]) / (first.Length * step);
            }

            var (hips, neck) = (first[(int)FigureJoint.Hips], first[(int)FigureJoint.Neck]);
            var stands = Vector3.Normalize(neck - hips).Y > 0.9f && hips.Y - MathF.Max(first[(int)FigureJoint.FootL].Y, first[(int)FigureJoint.FootR].Y) > 0.6f;
            return apart < 0.02f && (!stands || MathF.Min(away, back) > 0.08f && turn < 0.5f * MathF.Max(away, back));
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
