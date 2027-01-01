using System;
using System.Numerics;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary> A clip on a body: where bones are at a moment, in the space of the animation, whose middle is the spot the body stands on. </summary>
internal sealed class ClipPose
{
    private readonly ClipBody body;
    private readonly IClipTracks tracks;
    private readonly int[] trackOf;
    private readonly bool additive;
    private readonly bool[] wanted, needed;
    private readonly QsTransform[] sampled;
    private readonly Vector3[] places;
    private readonly Quaternion[] turns;

    /// <summary> For a clip and the body it was made on. <paramref name="bones"/> are the ones that will be asked for (null for all): only their parents are worked out besides. </summary>
    public ClipPose(Clip clip, IClipTracks tracks, ClipBody body, ReadOnlySpan<int> bones)
    {
        this.body = body;
        this.tracks = tracks;
        additive = clip.Additive;
        var count = body.Names.Length;
        needed = new bool[count];
        foreach (var bone in bones)
            for (var b = bone; b >= 0 && !needed[b]; b = body.Parents[b])
                needed[b] = true;
        if (bones.IsEmpty)
            Array.Fill(needed, true);

        // A bone that is named twice moves as the last one says, which is the one the game writes last.
        trackOf = new int[count];
        Array.Fill(trackOf, -1);
        wanted = new bool[clip.Tracks];
        for (var i = 0; i < clip.Tracks; i++)
            if (clip.Bones[i] < count && needed[clip.Bones[i]])
                trackOf[clip.Bones[i]] = i;
        foreach (var track in trackOf)
            if (track >= 0)
                wanted[track] = true;

        sampled = new QsTransform[clip.Tracks];
        places = new Vector3[count];
        turns = new Quaternion[count];
    }

    /// <summary> A bone relative to its parent, as the last <see cref="Move"/> left it. </summary>
    public QsTransform Local(int bone)
    {
        var track = trackOf[bone];
        if (track < 0)
            return body.Rest[bone];
        return additive ? body.Rest[bone].Then(sampled[track]) : sampled[track];
    }

    /// <summary> Where a bone is in the animation's space, and how it is turned. </summary>
    public Vector3 Place(int bone) => places[bone];

    public Quaternion Turn(int bone) => turns[bone];

    public ReadOnlySpan<Vector3> Places => places;
    public ReadOnlySpan<Quaternion> Turns => turns;

    /// <summary> Puts the body in the pose of a moment, in seconds. A bone's own size is left out: as far as is known Havok makes what hangs on it larger, but does not
    /// put it further away. Few clips change the size of an arm or a leg, and then by a few parts in a hundred. </summary>
    public void Move(float time)
    {
        tracks.Sample(time, wanted, sampled);
        for (var i = 0; i < places.Length; i++)
        {
            if (!needed[i])
                continue;

            var local = Local(i);
            var place = new Vector3(local.Translation.X, local.Translation.Y, local.Translation.Z);
            var parent = body.Parents[i];
            places[i] = parent < 0 ? place : places[parent] + Vector3.Transform(place, turns[parent]);
            turns[i] = Quaternion.Normalize(parent < 0 ? local.Rotation : turns[parent] * local.Rotation);
        }
    }
}
