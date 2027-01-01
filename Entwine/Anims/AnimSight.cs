using System;
using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary> Asks how some bodies are made, before anything can be made to measure for them: seen at the next frame that has them drawn. Bodies are known by their names. With the deformer's gate held. </summary>
internal sealed class AnimSight
{
    private string[] asked = [];
    private AnimBody?[] seen = [];

    /// <summary> For pictures: how each body is made besides its bones is looked at as well. </summary>
    public bool Builds { get; init; }

    /// <summary> It is still asked how some bodies are made. </summary>
    public bool Asks => asked.Length > 0;

    /// <summary> Asks how these bodies are made, and forgets who was asked for before. </summary>
    public void Ask(params string[] who) => (asked, seen) = (who, new AnimBody?[who.Length]);

    public void Forget() => (asked, seen) = ([], []);

    /// <summary> The bodies asked for, in that order, once: null while they were not all seen. </summary>
    public AnimBody[]? Take()
    {
        if (seen.Length == 0 || Array.Exists(seen, body => body == null))
            return null;

        var all = Array.ConvertAll(seen, body => body!.Value);
        Forget();
        return all;
    }

    /// <summary> Once a frame, right after the editors began. </summary>
    public void Look(IReadOnlyList<Member> members)
    {
        for (var i = 0; i < asked.Length; i++)
        {
            if (seen[i] == null && AnimLayer.Find(members, asked[i]) is { Editor: { Ready: true } editor } member && AnimPose.BonesOf(editor, member.Race) is { } bones)
                seen[i] = new AnimBody(bones, editor.RootScale.Y, AnimLayer.TakesPart(member)) 
                {
                    Build = Builds ? AnimPose.BuildOf(editor, bones) : null,
                    Face = !Builds && member.FaceRig is { Folder: > 0 } rig && AnimPose.FaceOf(editor) is { } face ? new FaceBody(face.Bones, rig.Model, rig.Folder) : null,
                };
        }
    }
}
