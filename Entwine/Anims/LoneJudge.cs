using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Cum;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Anims;

/// <summary> Looks at what a pair plays alone, before it is laid on their body here. What the sender says of it is only believed when it makes it stricter; what it shows is looked at from beginning to
/// end, by the same measure as the animations in the user's own mods (<see cref="LoneLook"/>). Goes through whole movements: for a worker. </summary>
internal static class LoneJudge
{
    /// <summary> So much of it is looked at at a time, in seconds, and so far on the next piece begins: each moment is in two of them, and the last one reaches to the very end. Shorter ones call a
    /// hand that goes by an everyday dance's hips more than that. </summary>
    private const float Piece = 2f, Next = 1f;

    /// <summary> How far the hips may go from the spot, in metres: whoever dances for others stays about where they are. </summary>
    private const float MostOff = 3f;

    /// <summary> Whether it is for adults, and whether it can be played on anybody at all: the hips stay near the spot, and it moves a whole body. </summary>
    public static (bool Adult, bool Holds) Look(LoneParcel parcel, Func<int, ClipBody?> bodyOf)
    {
        if (bodyOf(parcel.Movement.Model) is not { } body)
            return (true, false);

        var (adult, holds) = (parcel.Adult, true);
        foreach (var motion in new[] { parcel.Movement, parcel.Into }.OfType<BoneMotion>())
        {
            for (var i = 0; i < motion.Count; i++)
                adult |= Array.IndexOf(BoneMotion.Known, motion.Bone(i)) is var bone && bone >= BoneMotion.FirstAdult && bone < BoneMotion.FirstHanging;

            var figure = new Figure(motion, body);
            for (var time = 0f; holds && time <= motion.Duration; time += 0.1f)
            {
                figure.At(time);
                var hips = figure.Place(Figure.FirstOfTrunk);
                holds = new Vector2(hips.X, hips.Z).Length() <= MostOff && hips.Y is > -0.5f and < 3f;
            }

            for (var at = 0f; !adult && holds; at += Next)
            {
                var from = MathF.Max(MathF.Min(at, motion.Duration - Piece), 0f);
                var length = MathF.Min(Piece, motion.Duration);

                // One that shows nothing of a body cannot be judged, and is taken for the worse.
                var tracks = new Moves(motion, body, from, MathF.Max(length, 0.1f));
                try
                {
                    adult = PreviewClip.Make(tracks.Clip, tracks, body) is not { } shown || (LoneLook.Of(shown).Signs & LoneSigns.Grown) != 0;
                }
                catch (InvalidDataException)
                {
                    adult = true;
                }

                if (from + Piece >= motion.Duration)
                    break;
            }
        }

        return (adult, holds);
    }

    /// <summary> A packed movement as a moving figure, on the body it was made on; null where there is nothing to show. For a worker. </summary>
    public static PreviewClip? Preview(BoneMotion motion, Func<int, ClipBody?> bodyOf)
    {
        if (bodyOf(motion.Model) is not { } body)
            return null;

        var tracks = new Moves(motion, body, 0f, MathF.Max(motion.Duration, 0.1f));
        return PreviewClip.Make(tracks.Clip, tracks, body);
    }

    /// <summary> A piece of a packed movement on the body it was made on, as if it were read out of a file. </summary>
    private sealed class Moves : IClipTracks
    {
        private readonly BoneMotion motion;
        private readonly ClipBody body;
        private readonly BoneTurn[] turns;
        private readonly int[] sent;
        private readonly float from;

        public Clip Clip { get; }
        public int Tracks => body.Names.Length;
        public int Frames { get; }
        public float Duration { get; }

        public Moves(BoneMotion motion, ClipBody body, float from, float length)
        {
            (this.motion, this.body, this.from, Duration, Frames) = (motion, body, from, length, Math.Max((int)(length * 30f), 3));
            turns = new BoneTurn[motion.Count];
            sent = new int[body.Names.Length];
            Array.Fill(sent, -1);
            for (var i = 0; i < motion.Count; i++)
            {
                if (body.IndexOf(motion.Bone(i)) is >= 0 and var bone)
                    sent[bone] = i;
            }

            Clip = new Clip { Animation = null!, File = null!, Duration = length, Tracks = Tracks, Bones = [.. Enumerable.Range(0, Tracks)], BonesNeeded = Tracks };
        }

        public void Sample(float time, ReadOnlySpan<bool> wanted, Span<QsTransform> into)
        {
            motion.Sample(from + Math.Clamp(time, 0f, Duration), turns);
            for (var i = 0; i < sent.Length; i++)
            {
                if (wanted.Length > 0 && !wanted[i])
                    continue;

                into[i] = body.Rest[i];
                if (sent[i] < 0)
                    continue;
                ref readonly var bone = ref turns[sent[i]];
                into[i] = into[i] with { Translation = into[i].Translation + new Vector4(bone.Move, 0f), Rotation = bone.Unturned ? into[i].Rotation : bone.Turn };
            }
        }

        public void Check()
        {
        }
    }
}
