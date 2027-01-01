using System.IO;
using System.Numerics;
using Entwine.Anims;

namespace Entwine.Portraits;

/// <summary> Somebody's head for a small round picture: they stand still, turned a little aside. There is no movement behind it, so a few points are put on the body, as
/// with <see cref="PairSitting"/>. </summary>
internal sealed class FaceSitting
{
    /// <summary> How far they are turned from who looks at them, in degrees; from how high they are seen; and how much room there is round a head, times how tall it is. </summary>
    private const float Turned = 24f, High = 0.04f, Room = 1.66f;

    /// <summary> How far up the head the middle of the picture is: the chin is below where it begins, and ears and hair go on above the crown. </summary>
    private const float Middle = 0.28f;

    public BodyPose[] People { get; }
    public string[] Names { get; }

    private readonly AnimBody made;
    private readonly Vector3 head;
    private readonly float tall;

    private FaceSitting(string name, AnimBody body)
    {
        (made, Names, People) = (body, [name], [new BodyPose(body)]);
        var rig = new OwnRig(People[0].Body);
        var pose = OwnAnims.Stand(Vector3.Zero, Turned);
        rig.Stand(pose, null, null, rig.Legs, false, 0f);
        rig.Hold(pose, null, null);
        People[0].Take(rig);

        var joints = new Vector3[PreviewClip.Joints];
        if (!People[0].Joints(joints))
            throw new InvalidDataException("this body has no head to look at");
        var (neck, crown) = (joints[(int)FigureJoint.Head], joints[(int)FigureJoint.Crown]);
        (head, tall) = (Vector3.Lerp(neck, crown, Middle), Vector3.Distance(neck, crown));
    }

    /// <summary> The one before while it is still of this body; null for a body that lacks a bone. </summary>
    public static FaceSitting? Of(FaceSitting? before, string name, AnimBody body)
    {
        if (before != null && before.Names[0] == name && before.made.Like(body))
        {
            before.People[0].Build = body.Build;
            return before;
        }

        try
        {
            return new FaceSitting(name, body);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    public BodyCamera Camera(Vector2 room)
    {
        var (back, right, up) = PairView.Eye(0f, High);
        return new BodyCamera(head, back, right, up, PairView.Far, room * 0.5f, room.Y / (tall * Room) * PairView.Far);
    }
}
