using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Anims;

namespace Entwine.Portraits;

/// <summary> Somebody who is to be in a picture as themselves: their name, by which their look is found, and how their body is. An empty name is nobody: a figure of bones of a usual body. </summary>
internal readonly record struct Sitter(string Name, AnimBody Body);

/// <summary> The people of a preview as themselves, in the order of its parts: how each moves, whose look each has, and from where they are seen. Worked out once, on a worker. </summary>
internal sealed class BodyScene
{
    public BodyPose[] People { get; }
    public string[] Names { get; }
    public PairView View { get; }

    /// <summary> The box round all of them as it is seen, tails and ears too: from its lower left to its upper right, in metres from the point the eye looks at. </summary>
    public (Vector2 From, Vector2 To) Whole { get; private set; }

    /// <summary> What they sit on, from corner to corner of its board; null for nothing. And how high the floor is: where the feet of who sits are. </summary>
    public (Vector3 From, Vector3 To)? Seat { get; private set; }
    public float Floor { get; private set; }

    private BodyScene(BodyPose[] people, string[] names, PairView view) => (People, Names, View) = (people, names, view);

    /// <summary> Bones whose ends are further out than the joints of a figure, and how much further what hangs on each goes, in metres. </summary>
    private static readonly (string Bone, float Beyond)[] Outer = [("n_sippo_c", 0.05f), ("n_sippo_e", 0.1f), ("j_kao", 0.24f)];

    /// <summary> Moments that are looked at to see how much room they take. </summary>
    private const int Moments = 24;

    /// <summary> Null when somebody of it has no joints to show. </summary>
    public static BodyScene? Make(IReadOnlyList<FittedMotion> motions, IReadOnlyList<Sitter> who, AnimPlace place)
    {
        var (people, names, clips) = (new BodyPose[who.Count], new string[who.Count], new PreviewClip[who.Count]);
        var moments = new List<Vector3[]>();
        for (var p = 0; p < people.Length; p++)
        {
            names[p] = who[p].Name;
            people[p] = new BodyPose(motions[p], who[p].Body.Bones, who[p].Body.Size) { Build = who[p].Body.Build };
            if (Seen(people[p], moments) is not { } clip)
                return null;
            clips[p] = clip;
        }

        var made = new BodyScene(people, names, new PairView(clips, false, place));
        made.Reach();
        if (made.View.Seat is { } bones)
        {
            var seat = BodySeat.For(moments, Array.ConvertAll(people, pose => pose.Size));
            (made.Seat, made.Floor) = seat is var (from, to, floor) ? ((from, to), floor) : (bones, 0f);
        }

        return made;
    }

    private void Reach()
    {
        var (_, right, up) = PairView.Eye(View.Round, View.High);
        var (from, to) = (View.BoxMiddle - View.BoxSize * 0.5f, View.BoxMiddle + View.BoxSize * 0.5f);
        foreach (var pose in People)
        {
            for (var k = 0; k < Moments / 3; k++)
            {
                pose.Move(pose.Seconds * 3 * k / Moments);
                foreach (var (bone, beyond) in Outer)
                {
                    if (pose.Place(bone) is not { } at)
                        continue;
                    var seen = new Vector2(Vector3.Dot(at - View.Middle, right), Vector3.Dot(at - View.Middle, up));
                    (from, to) = (Vector2.Min(from, seen - new Vector2(beyond)), Vector2.Max(to, seen + new Vector2(beyond)));
                }
            }
        }

        Whole = (from, to);
    }

    /// <summary> The joints over one round, for finding the best side to look from. </summary>
    private static PreviewClip? Seen(BodyPose pose, List<Vector3[]> moments)
    {
        var joints = new Vector3[Moments * PreviewClip.Joints];
        for (var k = 0; k < Moments; k++)
        {
            pose.Move(pose.Seconds * k / Moments);
            if (!pose.Joints(joints.AsSpan(k * PreviewClip.Joints, PreviewClip.Joints)))
                return null;
            moments.Add(joints.AsSpan(k * PreviewClip.Joints, PreviewClip.Joints).ToArray());
        }

        return PreviewClip.Of(joints, Moments, pose.Seconds, pose.Body.Model);
    }
}
