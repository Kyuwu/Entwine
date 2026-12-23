using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class Member
{
    /// <summary> This body's real skin for hands (see <see cref="TouchSkin"/>), while the engine keeps to it and the body's models could be read; null otherwise. </summary>
    public TouchSkin? Touch;

    /// <summary> The last one made for this body: kept while the body is not there for a moment, as making it takes a while. </summary>
    public TouchSkin? TouchMade;
}

/// <summary> A body's real skin as one hand's body sees it: questions and answers in that body's model space, as its arm and fingers work in it. </summary>
internal struct RealSkinView
{
    public TouchSkin? Skin;

    /// <summary> The body whose model space the questions come in. </summary>
    public PoseEditor? From;

    /// <summary> Whose arms' skin is left out (<see cref="TouchSkin.SkipArms"/> and the like). </summary>
    public int Skip;

    public readonly bool On => Skin != null && From != null;

    /// <summary> How far a point (model space of <see cref="From"/>) is outside the skin, in its model lengths; below zero inside, infinity where no skin is near. </summary>
    public readonly float Distance(Vector3 model, out Vector3 facing)
    {
        facing = Vector3.Zero;
        if (Skin == null || From == null)
            return float.PositiveInfinity;

        var distance = Skin.Distance(From.ToWorld(model), out var way, Skip);
        if (way != Vector3.Zero)
            facing = From.DirectionToModel(way);
        return float.IsFinite(distance) ? distance / MathF.Max(From.WorldPerModel, 1e-4f) : float.PositiveInfinity;
    }

    /// <summary> Poses the skin round a point (model space of <see cref="From"/>), as far as <paramref name="radius"/> model lengths, so that questions there cost little. </summary>
    public readonly void Prepare(Vector3 model, float radius)
    {
        if (Skin != null && From != null)
            Skin.Prepare(From.ToWorld(model), radius * From.WorldPerModel);
    }
}

internal sealed partial class LinkEngine
{
    /// <summary> Hands use the real skin of the drawn models, whatever they do (an act, resting, a hug): palms rest on it and arms stay out of it.
    /// Bodies whose models cannot be read use the guessed shapes. </summary>
    internal bool KeepToRealSkin = true;

    /// <summary> Tells one look at the bodies' bones from the next: once at the beginning of a step, and again just before the hands, after everything that moves a body. </summary>
    private long touchStamp;

    /// <summary> How far from a place's point the real skin is looked for, in metres on a body of usual size: further, the place's own shape stays. </summary>
    private const float RealNear = 0.12f;

    /// <summary> Below the first (a cosine) the skin found faces too far from the way the place faces to be the place's: it is not gone by; from the second it counts in full. </summary>
    private const float RealAgree = 0.25f, RealAgrees = 0.5f;

    /// <summary> How much of the real skin's own facing a hand on it takes, the rest from the place's: nearly all, or a palm tilted against the skin digs in at one edge and is lifted off. </summary>
    private const float RealTurn = 0.95f;

    /// <summary> Gives each body its real skin for hands, where its models were read, and none where the engine does not keep to it. </summary>
    private void ReadTouchSkins(List<Member> members)
    {
        touchStamp++;
        foreach (var member in members)
        {
            var skin = KeepToRealSkin && member.Ready ? member.Surface?.WholeSkin : null;
            if (skin == null || skin.Rough || skin.Count == 0)
            {
                member.Touch = null;
                continue;
            }

            if (!ReferenceEquals(member.TouchMade?.Skin, skin))
                member.TouchMade = new TouchSkin(skin);
            member.Touch = member.TouchMade;
        }
    }

    /// <summary> A body's real skin, its bones taken for this look, or null where it has none. </summary>
    private TouchSkin? TouchOf(Member body)
        => body.Touch is { } skin && body.Editor is { } editor && skin.Begin(editor, touchStamp) ? skin : null;

    /// <summary> Which arms' skin a hand going to a place leaves out: on its own body, the arm the hand itself is on; on another body, both arms unless the place is on an arm. </summary>
    private static int RealSkip(Member target, SpotState? spot, HandState hand)
    {
        if (ReferenceEquals(target, hand.Owner))
            return hand.Foot || !hand.Standard ? TouchSkin.SkipArms : hand.IsRight ? TouchSkin.SkipRight : TouchSkin.SkipLeft;

        // A hug's hand lies on the back, not in long hair before it. Round a far shoulder that shoulder counts, and only the arm on this side does not.
        if (spot == null && hand.Hugging)
            return TouchSkin.SkipHead | (hand.Owner is { HugWay: HugWay.Side, HugHigh: true } ? hand.Owner.HugNearRight ? TouchSkin.SkipLeft : TouchSkin.SkipRight : TouchSkin.SkipArms);
        if (spot != null && (spot.Setup.Template is PartTemplates.Shoulders or PartTemplates.UpperArms || TouchSkin.ArmSide(spot.Setup.Bone) != 0))
            return 0;
        return TouchSkin.SkipArms;
    }

    /// <summary> True when a hand at this place goes by the real skin of the body: a skin read, the place no shaft. </summary>
    private bool ByRealSkin(Member target, SpotState spot) => KeepToRealSkin && target.Touch != null && !spot.IsShaft;

    /// <summary> Moves a point of a place (or of no place, as a hug's hand has none) onto the nearest real skin, and gives the way that skin faces.
    /// False when there is no skin close enough, or it faces the wrong way. </summary>
    private bool OnRealSkin(Member target, SpotState? spot, HandState hand, Vector3 point, ref Vector3 normal, out Vector3 onSkin)
    {
        onSkin = point;
        return TouchOf(target) is { } skin && OntoSkin(skin, RealSkip(target, spot, hand), point, ref normal, out onSkin);
    }

    /// <summary> The body whose real skin the marks on screen ask about once the step is over, if any: set by whoever draws them. </summary>
    internal Member? MarkBody;

    /// <summary> Takes that body's bones as the step leaves them, so its skin answers after the step, when no body can be read any more. </summary>
    private void BeginMarkSkin(List<Member> members)
    {
        // How each body was turned this step, for questions of reach asked after it, when the editors are gone.
        foreach (var member in members)
            (member.ShownRoot, member.ShownRootSet) = member.Editor is { } editor ? (editor.RootRotation, true) : (Quaternion.Identity, false);

        if (MarkBody is { } body && Contains(members, body))
            TouchOf(body);
    }

    /// <summary> A body's real skin as the last step left it, for marks drawn after the step; null where it has none or its bones were not taken. </summary>
    private TouchSkin? MarkSkin(Member body) => KeepToRealSkin && body.Touch is { } skin && skin.Live(touchStamp) ? skin : null;

    /// <summary> As <see cref="OnRealSkin"/>, asked after the step for a mark on screen: false also where the step did not take the body's bones. </summary>
    internal bool MarkOnSkin(Member target, SpotState? spot, HandState hand, Vector3 point, ref Vector3 normal, out Vector3 onSkin)
    {
        onSkin = point;
        return (spot == null || !spot.IsShaft) && MarkSkin(target) is { } skin && OntoSkin(skin, RealSkip(target, spot, hand), point, ref normal, out onSkin);
    }

    /// <summary> Moves the points of a mark's edge onto the skin near them, each along the way the skin faces there; one with no skin within
    /// <paramref name="most"/> metres (on a body of usual size) stays where it is. </summary>
    internal void MarkEdge(Member target, SpotState? spot, HandState hand, Span<Vector3> points, float most)
    {
        if ((spot != null && spot.IsShaft) || MarkSkin(target) is not { } skin)
            return;

        var skip = RealSkip(target, spot, hand);
        foreach (ref var point in points)
        {
            var away = skin.Distance(point, out var facing, skip);
            if (float.IsFinite(away) && MathF.Abs(away) <= most * skin.Size && facing != Vector3.Zero)
                point -= facing * away;
        }
    }

    /// <summary> Moves a point onto the nearest skin of a body, and turns the way it faces to the skin's (see <see cref="OnRealSkin"/>). </summary>
    private static bool OntoSkin(TouchSkin skin, int skip, Vector3 point, ref Vector3 normal, out Vector3 onSkin)
    {
        onSkin = point;

        // The nearest skin to the place's point: it moves smoothly as the point does, where a line along the place's own facing can pass the skin by
        // where that facing is far from the skin's.
        var size = skin.Size;
        var near = RealNear * size;
        if (!skin.Nearest(point, near, skip, out var found, out var facing))
            return false;

        // Counted the less the further it faces from the place's own way and the nearer it is to as far as is looked: so that a hand stroking past
        // where the real skin stops being the place's goes over to the place's own shape little by little, not in one jump.
        var share = DeformMath.SmoothStep(RealAgree, RealAgrees, Vector3.Dot(facing, normal)) * (1f - DeformMath.SmoothStep(0.75f * near, near, Vector3.Distance(found, point)));
        if (!(share > 0f))
            return false;

        onSkin = Vector3.Lerp(point, found, share);
        var turned = Vector3.Lerp(normal, facing, RealTurn * share);
        if (turned.LengthSquared() > 1e-8f)
            normal = Vector3.Normalize(turned);
        return true;
    }

    /// <summary> How far a body's real skin stands out before a point inside it, along a way in the world, arms left out (see <see cref="TouchSkin.StandsOut"/>); false with none there. </summary>
    private bool RealSkinAhead(Member body, Vector3 point, Vector3 way, float wide, float high, out float ahead)
    {
        ahead = 0f;
        if (TouchOf(body) is not { } skin || body.Editor is not { } editor)
            return false;

        var scale = editor.WorldPerModel;
        return skin.StandsOut(point, way, Vector3.UnitY, wide * scale, high * scale, HugDepthMost * scale, TouchSkin.SkipArms, out ahead);
    }

    /// <summary> The real skin of the body a hand is on, in the hand's own body's model space: for its fingers and the palm's lie. </summary>
    private RealSkinView RealViewFor(Member target, SpotState? spot, HandState hand, PoseEditor from)
        => KeepToRealSkin && TouchOf(target) is { } skin && (spot == null || !spot.IsShaft) ? new RealSkinView { Skin = skin, From = from, Skip = RealSkip(target, spot, hand) } : default;

    /// <summary> How far a palm on the real skin is slid along it at the most in one go, in metres on a body of usual size, and in how many goes. </summary>
    private const float RoomSlideMost = 0.015f;
    private const int RoomSlides = 4;

    /// <summary> In how many directions a palm's edge is looked at round its middle. </summary>
    private const int RoomAround = 8;

    /// <summary> Where along the fingers they are looked at, past the palm's middle, as shares of the hand's length. </summary>
    private static readonly float[] FingersAlong = [0.6f, 0.95f];

    /// <summary> Slides the palm away from higher skin beside it, such as the neck next to a shoulder,
    /// so its edge does not sink in. "along" is how far a petting stroke goes each way along "line". </summary>
    private Vector2 RoomOnRealSkin(Member target, SpotState spot, HandState hand, SkinMap map, int node, Vector2 on, float width, Vector2 line, float along, Vector3 fingers)
    {
        if (TouchOf(target) is not { } skin)
            return on;

        for (var slide = 0; slide < RoomSlides; slide++)
        {
            var push = RoomPush(skin, target, spot, hand, map, node, on, width, line, along, fingers);
            if (push.LengthSquared() < 1e-10f)
                break;

            var most = RoomSlideMost * skin.Size;
            var length = push.Length();
            if (length > most)
                push *= most / length;
            on = map.Clamp(node, on + push, out _);
        }

        return on;
    }

    /// <summary> Which way, and how far, a palm at <paramref name="on"/> would have to go along the skin to be out of the skin beside it (see <see cref="RoomOnRealSkin"/>). </summary>
    private Vector2 RoomPush(TouchSkin skin, Member target, SpotState spot, HandState hand, SkinMap map, int node, Vector2 on, float width, Vector2 line, float along, Vector3 fingers)
    {
        if (map.At(node, on) is not { } middle)
            return Vector2.Zero;

        var normal = middle.Out;
        if (!OnRealSkin(target, spot, hand, middle.At, ref normal, out var at))
            return Vector2.Zero;

        var skip = RealSkip(target, spot, hand);
        var half = MathF.Max(width * 0.5f, 0.02f * skin.Size);
        var lift = (hand.Foot ? 0f : HandShape.HalfThickness * hand.PalmLength) + 0.004f * skin.Size;
        SkinFrame(spot, out var across, out var alongWay);
        var lineWorld = line.LengthSquared() > 1e-8f ? across * line.X + alongWay * line.Y : Vector3.Zero;
        lineWorld -= normal * Vector3.Dot(lineWorld, normal);
        lineWorld = lineWorld.LengthSquared() > 1e-8f ? Vector3.Normalize(lineWorld) : Vector3.Zero;
        var flatAcross = across - normal * Vector3.Dot(across, normal);
        var flatAlong = alongWay - normal * Vector3.Dot(alongWay, normal);
        if (flatAcross.LengthSquared() < 1e-6f || flatAlong.LengthSquared() < 1e-6f)
            return Vector2.Zero;

        (flatAcross, flatAlong) = (Vector3.Normalize(flatAcross), Vector3.Normalize(flatAlong));
        skin.Prepare(at, half + along + TouchSkin.Reach * skin.Size);
        var push = Vector2.Zero;
        var centre = at + normal * lift;
        for (var reach = -1; reach <= 1; reach++)
        {
            if (reach != 0 && !(along > 0f && lineWorld != Vector3.Zero))
                continue;

            var middleHere = centre + lineWorld * (along * reach);
            for (var k = 0; k < RoomAround; k++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * k / RoomAround);
                var d = skin.Distance(middleHere + (flatAcross * cos + flatAlong * sin) * half, out _, skip);
                if (d < 0f)
                    push -= new Vector2(cos, sin) * MathF.Min(-d, half);
            }

            // The fingers reach on past the palm the way they point (as last shown): where their ends would be in skin standing up there, away from it.
            var flat = fingers - normal * Vector3.Dot(fingers, normal);
            if (flat.LengthSquared() > 1e-4f)
            {
                flat = Vector3.Normalize(flat);
                var way = new Vector2(Vector3.Dot(flat, flatAcross), Vector3.Dot(flat, flatAlong));
                foreach (var share in FingersAlong)
                {
                    var d = skin.Distance(middleHere + flat * (share * hand.PalmLength), out _, skip);
                    if (d < 0f)
                        push -= way * MathF.Min(-d, hand.PalmLength);
                }
            }
        }

        return push;
    }

    /// <summary> How soon a palm's slide along the skin comes in, in seconds, and how fast at the most, in metres a second. </summary>
    private const float RoomSettle = 0.12f, RoomFastest = 0.25f;

    /// <summary> Brings a palm's slide along the skin (see <see cref="RoomOnRealSkin"/>) toward where it is wanted, softly and no faster than <see cref="RoomFastest"/>. </summary>
    private static void EaseRoom(ActRun act, Vector2 wanted, float dt)
    {
        if (!float.IsFinite(wanted.X + wanted.Y))
            wanted = Vector2.Zero;
        if (!(dt > 0f))
            return;

        var step = (wanted - act.Room) * (1f - MathF.Exp(-dt / RoomSettle));
        var most = RoomFastest * dt;
        if (step.Length() > most)
            step *= most / step.Length();
        act.Room += step;
    }

    /// <summary> Gives a hand's surface the real skin of the body it is on, where there is one. </summary>
    private GripSurface WithRealSkin(GripSurface surface, Member target, SpotState? spot, HandState hand, PoseEditor from)
    {
        surface.Real = RealViewFor(target, spot, hand, from);
        if (surface.Real.On)
            surface.Real.Prepare(surface.Point, (hand.PalmLength * 2.5f + TouchSkin.Reach) / MathF.Max(from.WorldPerModel, 1e-4f));
        return surface;
    }
}
