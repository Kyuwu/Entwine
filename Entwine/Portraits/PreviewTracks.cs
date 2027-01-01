using System;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Portraits;

/// <summary> The piece of a movement that a preview shows, as a movement of its own that goes round: the same piece and the same way back to its beginning as <see cref="PreviewClip"/>. </summary>
internal sealed class PreviewTracks : IClipTracks
{
    private readonly IClipTracks whole;
    private readonly float start, over;
    private readonly QsTransform[] before;

    /// <summary> Tracks that end where they begin: they need no way back. </summary>
    private readonly bool[] closed;

    public int Tracks => whole.Tracks;
    public int Frames { get; }
    public float Duration { get; }

    public PreviewTracks(Clip clip, IClipTracks whole)
    {
        this.whole = whole;
        (start, Duration) = PreviewClip.Window(clip.Duration);
        over = MathF.Min(0.5f, 0.2f * Duration);
        Frames = Math.Max(2, (int)MathF.Round(Duration * 30f) + 1);
        before = new QsTransform[whole.Tracks];
        closed = new bool[whole.Tracks];
        if (over <= 0f)
            return;

        var first = new QsTransform[whole.Tracks];
        whole.Sample(start, [], first);
        whole.Sample(start + Duration, [], before);
        for (var i = 0; i < closed.Length; i++)
        {
            closed[i] = Apart(first[i].Translation, before[i].Translation) < 0.01f && MathF.Abs(Quaternion.Dot(first[i].Rotation, before[i].Rotation)) > 0.9997f
                && Apart(first[i].Scale, before[i].Scale) < 0.02f;
        }
    }

    /// <summary> How far two places or two sizes are apart. The fourth number does not count: some tools leave rubbish in it. </summary>
    private static float Apart(Vector4 a, Vector4 b) => (a - b).AsVector3().Length();

    /// <summary> The clip with this in the place of its own movement, without its sounds and faces. </summary>
    public Clip Of(Clip clip) => new() { Animation = clip.Animation, File = clip.File, Duration = Duration, Tracks = clip.Tracks, Bones = clip.Bones, BonesNeeded = clip.BonesNeeded };

    public void Sample(float time, ReadOnlySpan<bool> wanted, Span<QsTransform> into)
    {
        whole.Sample(start + time, wanted, into);
        var part = over > 0f ? (time - (Duration - over)) / over : 0f;
        if (part <= 0f)
            return;

        // The last moments go over into what comes before the beginning.
        part = part * part * (3f - 2f * part);
        whole.Sample(MathF.Max(start + time - Duration, 0f), wanted, before);
        for (var i = 0; i < into.Length; i++)
        {
            if (closed[i] || wanted.Length > 0 && !wanted[i])
                continue;
            ref var one = ref into[i];
            one = new QsTransform(Vector4.Lerp(one.Translation, before[i].Translation, part), Quaternion.Normalize(Quaternion.Slerp(one.Rotation, before[i].Rotation, part)), Vector4.Lerp(one.Scale, before[i].Scale, part));
        }
    }

    public void Check() => whole.Check();
}
