using System;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Portraits;

/// <summary> The user and somebody else as the picture on the Pairs page has them: standing beside each other, with a hand held out or hand in hand. There is no movement behind it, so a few points
/// are put on both bodies, as with Entwine's own animations (<see cref="OwnRig"/>). </summary>
internal sealed class PairSitting
{
    /// <summary> How a tail hangs on who stands: a little to the outer side, and it wags slowly. </summary>
    private const float TailUp = -14f, TailAside = 24f, TailCurl = 11f, TailSweep = 4f, TailWag = 6f, TailSeconds = 4.2f;

    /// <summary> The user first. An empty name is somebody who cannot be shown as themselves: a figure of bones, as large as the user. </summary>
    public BodyPose[] People { get; }
    public string[] Names { get; }

    private readonly (AnimBody Mine, AnimBody? Theirs) made;
    private readonly OwnRig[] rigs;

    private PairSitting(string me, AnimBody mine, string them, AnimBody? theirs)
    {
        made = (mine, theirs);
        Names = [me, theirs != null ? them : string.Empty];
        People = [new BodyPose(mine), new BodyPose(theirs ?? mine with { Build = null })];
        rigs = Array.ConvertAll(People, one => new OwnRig(one.Body));
    }

    /// <summary> The one before while it is still of these two; null for a body that lacks a bone. </summary>
    public static PairSitting? Of(PairSitting? before, string me, AnimBody mine, string them, AnimBody? theirs)
    {
        if (before != null && before.Names[0] == me && before.Names[1] == (theirs != null ? them : string.Empty) && before.made.Mine.Like(mine)
            && before.made.Theirs.HasValue == theirs.HasValue && (theirs is not { } now || before.made.Theirs!.Value.Like(now)))
        {
            before.People[0].Build = mine.Build;
            if (theirs is { } there)
                before.People[1].Build = there.Build;
            return before;
        }

        try
        {
            return new PairSitting(me, mine, them, theirs);
        }
        catch (System.IO.InvalidDataException)
        {
            return null;
        }
    }

    /// <summary> Puts the two there. "joints" are those of the figures of bones, the user's first, "turned" how far each is turned, in radians, and "held" how much of the way the hand between them
    /// has gone to where it is in those: the user's left and the other's right. </summary>
    public void Stand(ReadOnlySpan<Vector3> joints, (float Mine, float Theirs) turned, (float Mine, float Theirs) held, double time)
    {
        var mine = Pose(joints[..PreviewClip.Joints], turned.Mine, held.Mine, true);
        var theirs = Pose(joints[PreviewClip.Joints..], turned.Theirs, held.Theirs, false);
        var wide = (rigs[0].Legs + rigs[1].Legs) * 0.5f;
        rigs[0].Stand(mine, theirs, rigs[1], wide, false, Breath(time, 0f));
        rigs[1].Stand(theirs, mine, rigs[0], wide, false, Breath(time, 1.3f));
        rigs[0].Hold(mine, rigs[1], theirs);
        rigs[1].Hold(theirs, rigs[0], mine);
        for (var p = 0; p < People.Length; p++)
        {
            rigs[p].Tail(new OwnRig.TailWay(TailUp, p == 0 ? -TailAside : TailAside, TailCurl, TailSweep, TailWag), (float)(time / TailSeconds % 1.0) + 0.3f * p);
            People[p].Take(rigs[p]);
        }
    }

    private static float Breath(double time, float apart) => 0.7f * MathF.Sin((float)(time * 1.55 % Math.Tau) + apart);

    private static FigurePose Pose(ReadOnlySpan<Vector3> joints, float turned, float held, bool left)
    {
        var pose = OwnAnims.Stand(joints[(int)FigureJoint.Hips] with { Y = 0f }, turned * 180f / MathF.PI);
        if (left)
            pose.HandL = Vector3.Lerp(pose.HandL, joints[(int)FigureJoint.HandL], held);
        else
            pose.HandR = Vector3.Lerp(pose.HandR, joints[(int)FigureJoint.HandR], held);
        return pose;
    }

    /// <summary> Taller than this nobody fits under the top of the picture, in metres; and how much hair and ears go on over a crown. </summary>
    private const float Tallest = 1.86f, Over = 0.1f;

    /// <summary> How much smaller the two are drawn so that the taller one fits. </summary>
    public float Smaller
    {
        get
        {
            Span<Vector3> joints = stackalloc Vector3[PreviewClip.Joints];
            var high = 0f;
            foreach (var one in People)
            {
                if (one.Joints(joints))
                    high = MathF.Max(high, joints[(int)FigureJoint.Crown].Y + Over);
            }

            return MathF.Min(1f, Tallest / MathF.Max(high, 0.1f));
        }
    }

    /// <summary> Where the top of the other one's head is. </summary>
    public Vector3 Crown
    {
        get
        {
            Span<Vector3> joints = stackalloc Vector3[PreviewClip.Joints];
            People[1].Joints(joints);
            return joints[(int)FigureJoint.Crown];
        }
    }
}
