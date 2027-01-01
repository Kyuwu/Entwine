using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary> What is done to a bone of a face, seen from the one it hangs on: turned about that one's own place, then shifted, and its size that many times over. </summary>
internal readonly record struct FaceChange(Quaternion Turn, Vector3 Shift, Vector3 Size)
{
    /// <summary> This one on top of what <paramref name="first"/> did. </summary>
    public FaceChange After(in FaceChange first) => new(Quaternion.Normalize(Turn * first.Turn), Shift + Vector3.Transform(first.Shift, Turn), Size * first.Size);
}

/// <summary> One movement of a face out of a file, and when the animation asks for it. </summary>
internal sealed class FacePiece
{
    /// <summary> Beyond what any face has: the largest seen with mods has some two hundred bones. </summary>
    private const int MostBones = 512;

    public required FacePlay Play { get; init; }

    /// <summary> The bones it moves by their names, one for each track; empty for a track that is left out. </summary>
    public required string[] Bones { get; init; }

    private readonly IClipTracks tracks;
    private readonly QsTransform[] rest;
    private readonly bool[] wanted;
    private QsTransform[] sampled = [];

    /// <summary> It is made to go on top of what the face does, as the game's own faces and lips are; the whole faces of most mods take the place of that. </summary>
    public bool OnTop { get; }

    private FacePiece(IClipTracks tracks, QsTransform[] rest, bool additive, bool[] wanted) => (this.tracks, this.rest, OnTop, this.wanted) = (tracks, rest, additive, wanted);

    /// <summary> Reads one of a file's movements for a face with these bones; null where it has none of this name, or one that is made for another face. The file's bytes must
    /// stay as they are. </summary>
    public static FacePiece? Read(ClipFile file, FacePlay play, ClipBody face)
    {
        var at = Array.FindIndex(file.Pap.Entries, e => e.Name == play.Name);
        if (at < 0 || face.Names.Length is 0 or > MostBones)
            return null;

        var clip = file.Of(file.Pap.Entries[at]);
        if (clip.Tracks == 0 || clip.BonesNeeded > face.Names.Length || ClipTracks.Open(clip, face) is not { } tracks)
            return null;
        tracks.Check();

        var (bones, rest, wanted) = (new string[clip.Tracks], new QsTransform[clip.Tracks], new bool[clip.Tracks]);
        for (var i = 0; i < bones.Length; i++)
        {
            // What the face hangs on by is the head's own.
            var bone = clip.Bones[i];
            wanted[i] = face.Parents[bone] >= 0;
            (bones[i], rest[i]) = (wanted[i] ? face.Names[bone] : string.Empty, face.Rest[bone]);
        }

        return Array.IndexOf(wanted, true) < 0 ? null : new FacePiece(tracks, rest, clip.Additive, wanted) { Play = play, Bones = bones };
    }

    /// <summary> What it does to every bone at a moment of the animation, in its seconds. One that is shorter than it is asked for goes round. </summary>
    public void Sample(float time, Span<FaceChange> into)
    {
        var at = MathF.Max(time - Play.At, 0f) + Play.Start;
        if (tracks.Duration > 0f && at > tracks.Duration)
            at %= tracks.Duration;
        if (sampled.Length == 0)
            sampled = new QsTransform[rest.Length];
        tracks.Sample(at, wanted, sampled);
        for (var i = 0; i < rest.Length; i++)
        {
            if (!wanted[i])
                continue;

            ref readonly var now = ref sampled[i];
            var (turn, shift, size) = (now.Rotation, At(now), new Vector3(now.Scale.X, now.Scale.Y, now.Scale.Z));
            if (!OnTop)
            {
                // A whole face: by how far it is from the face at rest, so that what else the game does to it, as to blink, stays.
                ref readonly var home = ref rest[i];
                turn = Quaternion.Normalize(turn * Quaternion.Conjugate(home.Rotation));
                (shift, size) = (shift - Vector3.Transform(At(home), turn), size / Vector3.Max(new Vector3(home.Scale.X, home.Scale.Y, home.Scale.Z), new Vector3(0.01f)));
            }

            into[i] = new FaceChange(turn, shift, size);
        }

        static Vector3 At(in QsTransform t) => new(t.Translation.X, t.Translation.Y, t.Translation.Z);
    }
}

/// <summary> What a mod itself does to a face while an animation plays: faces the game has not got, and lips that move to a song. Made for one face, and played bone by bone (<see cref="FacePose"/>).
/// Not sent to pairs: theirs is the movement of the body. </summary>
internal sealed class FaceMotion
{
    /// <summary> In the order they begin. </summary>
    public IReadOnlyList<FacePiece> Pieces { get; }

    private FaceMotion(List<FacePiece> pieces) => Pieces = pieces;

    /// <summary> Reads the movements an animation asks for. <paramref name="own"/> gives the files they may be in, in the order the game would look, with whether a mod made it:
    /// of the game's own only the lips are taken, as it plays its faces itself (<see cref="Deform.AnimFace"/>). Null when there is nothing in them for this face. </summary>
    public static FaceMotion? Read(FaceAsk ask, ClipBody face, IEnumerable<(byte[] Bytes, bool OfMod)> own)
    {
        var (found, files) = (new List<FacePiece>(), new List<(ClipFile File, bool OfMod)>());
        foreach (var (bytes, ofMod) in own)
        {
            try
            {
                files.Add((ClipFile.Read(bytes), ofMod));
            }
            catch (InvalidDataException)
            {
                // Without this one the rest of the face still moves.
            }
        }

        foreach (var play in ask.Plays)
        {
            foreach (var (file, ofMod) in files)
            {
                if (!ofMod && !play.Lips)
                    continue;
                try
                {
                    if (FacePiece.Read(file, play, face) is not { } piece)
                        continue;
                    found.Add(piece);
                    break;
                }
                catch (InvalidDataException)
                {
                    // Damaged: the next file may have it whole.
                }
            }
        }

        return found.Count > 0 ? new FaceMotion(found) : null;
    }

    /// <summary> The face, or what the lips do, at this moment: the one that began last. Null for none. </summary>
    public FacePiece? At(float time, bool lips)
    {
        for (var i = Pieces.Count - 1; i >= 0; i--)
        {
            if (Pieces[i].Play is var play && play.Lips == lips && time >= play.At && time < play.Until)
                return Pieces[i];
        }

        return null;
    }
}
