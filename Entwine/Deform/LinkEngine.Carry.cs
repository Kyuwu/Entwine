using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> A thing that is no body and lies in one of the user's own hands, such as the friend that floats round them: what is asked of the hand, and where the thing goes in it.
/// On this screen alone, and for everybody: it starts no act, so pairs are told nothing. </summary>
internal sealed partial class HandState
{
    /// <summary> Asked anew for every step: a thing is to lie in this hand. How thick its handle is as a radius in metres (0 leaves the fingers alone), and how far the fingers close round it, 0 to 1. </summary>
    public bool CarryAsked;
    public float CarryRadius, CarryClosed;

    /// <summary> Asked with it: the thing is one for adults, which a body that takes no part in that never holds. </summary>
    public bool CarryAdult;

    /// <summary> Where the middle of the handle goes, the way along it toward the thumb and the way the palm faces, in the world; and the step that was worked out. </summary>
    public Vector3 CarryAt, CarryAlong, CarryPalm;
    public long CarryStep = -10;

    /// <summary> The fingers are posed round a thing, or on their way back from it; and set aside at the start of a step, so whatever else takes the hand begins as with a free one. </summary>
    public bool CarryFingers, CarryAside;

    /// <summary> How each finger bone lay to the one before it round the thing, and how much of that still shows once something else has the hand, 1 to 0. </summary>
    public readonly Quaternion[] CarryLay = new Quaternion[15];
    public float CarryFade;
}

internal sealed partial class LinkEngine
{
    /// <summary> Where a handle lies in a fist: this much of the hand's size off the palm's skin, and this much from the middle of the hand toward the fingers.
    /// Tried on the saved real bodies: there the fingers get closest round something thinner than a shaft. </summary>
    private const float CarryOff = 0.03f, CarryToFingers = 0.42f;

    /// <summary> The wrist to the middle finger's base on a hand of usual size, in metres: what lies in a hand is made as much larger or smaller. </summary>
    public const float UsualPalm = 0.09f;

    /// <summary> True for a hand of the game's own that nothing else has or is about to have: a thing in it ranks below everything a hand can do. </summary>
    public static bool FreeForThing(HandState hand)
        => hand.Standard && hand.Setup.Enabled && hand.Found && hand.HasPalm
           && !hand.Owner.Laid
           && Owner(hand) == HandUse.None && !EmoteHas(hand) && !HugOnItsWay(hand);

    /// <summary> True when the last step worked out where a thing lies in this hand. </summary>
    public bool Carries(HandState hand) => hand.CarryStep == stepCount;

    /// <summary> How long the fingers take from a thing to whatever else takes the hand, in seconds. </summary>
    private const float CarryFadeTime = 0.35f;

    /// <summary> At the start of a step: fingers that lay round a thing are set aside, so nothing else goes on from their grip as if it were its own. </summary>
    private void SetThingsAside(List<Member> members)
    {
        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
            {
                // Round something for adults, on a body that takes no part in that now: the fingers are the animation's from this very step on, not eased back to it.
                if (hand.CarryAdult && member.NoAdult && (hand.CarryFingers || hand.CarryFade > 0f))
                    (hand.FingerStep, hand.FingerShare, hand.CarryFingers, hand.CarryFade) = (-10, 0f, false, 0f);

                hand.CarryAside = hand.CarryFingers && hand.FingerStep == stepCount - 1 && hand.FingerShare > 0f;
                hand.CarryFingers = hand.CarryAside;
                if (hand.CarryAside)
                    hand.FingerStep = -10;
            }
        }
    }

    /// <summary> Nothing else took the fingers in this step: they go on from where they were, round the thing or back to the animation. </summary>
    private void GoOn(HandState hand)
    {
        if (!hand.CarryAside)
            return;

        hand.CarryAside = false;
        hand.FingerStep = stepCount - 1;
    }

    /// <summary> Something else poses the fingers from here on: they fade over to it from how they lay. </summary>
    private static void TakenFromThing(HandState hand)
    {
        hand.CarryFade = hand.CarryAside ? 1f : 0f;
        hand.CarryAside = hand.CarryFingers = false;
    }

    private static void FadeFromThing(HandState hand, float dt) => hand.CarryFade = MathF.Max(0f, hand.CarryFade - MathF.Max(dt, 0f) / CarryFadeTime);

    /// <summary> How a finger bone is shown to the one before it: kept while the fingers are round a thing, and faded over from that after. </summary>
    private static Quaternion AsRoundThing(HandState hand, int bone, Quaternion lies)
    {
        if (hand.CarryFingers)
            hand.CarryLay[bone] = lies;
        else if (hand.CarryFade > 0f)
            return Quaternion.Slerp(lies, hand.CarryLay[bone], DeformMath.SmoothStep(0f, 1f, hand.CarryFade));
        return lies;
    }

    /// <summary> Once every arm is where it goes this frame: the fingers of a hand that is asked to hold a thing close round it, and it is noted where the thing goes. </summary>
    private void CarryThings(List<Member> members, float dt)
    {
        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
            {
                if (!hand.CarryAsked)
                    continue;

                hand.CarryAsked = false;
                if (stepOn && member.IsLocal && !(hand.CarryAdult && member.NoAdult) && FreeForThing(hand) && hand.FingerStep != stepCount)
                {
                    GoOn(hand);
                    CarryThing(hand, dt);
                }
            }
        }
    }

    private void CarryThing(HandState hand, float dt)
    {
        if (hand.Owner.Editor is not { } editor || !editor.TryGet(hand.End, out var wrist))
            return;

        // The hand as it is now, after what moved the arm.
        var turn = Quaternion.Normalize(wrist.Rot * Quaternion.Conjugate(hand.RestEnd.Rot));
        var (palm, fingers) = (Vector3.Transform(hand.PalmModel, turn), Vector3.Transform(hand.FingersModel, turn));
        var along = hand.IsRight ? Vector3.Cross(fingers, palm) : Vector3.Cross(palm, fingers);
        if (!(along.LengthSquared() > 0.01f) || !(hand.PalmLength > 0.01f))
            return;

        along = Vector3.Normalize(along);
        var perWorld = 1f / MathF.Max(editor.WorldPerModel, 1e-4f);
        var (length, radius) = (hand.PalmLength, Math.Clamp(hand.CarryRadius, 0f, 0.05f));
        var at = wrist.Pos + Vector3.Transform(hand.GripInHand, wrist.Rot)
                 + palm * (((HandShape.HalfThickness + CarryOff) * length + radius + ShaftClear) * perWorld)
                 + fingers * (CarryToFingers * length * perWorld);
        if (radius > 0f)
        {
            var handle = new ShaftSurface { Count = 2 };
            handle.Points[0] = new Vector4(at - along * (length * perWorld), radius * perWorld);
            handle.Points[1] = new Vector4(at + along * (length * perWorld), radius * perWorld);
            if (hand.FingerStep < stepCount - 1)
                hand.CarryFade = 0f;
            hand.CarryFingers = hand.CarryFade <= 0f;
            FingersOn(hand, handle, Math.Clamp(hand.CarryClosed, 0f, 1f), HandShape.ShaftGrip, 1f, dt, shaft: true);
        }

        (hand.CarryAt, hand.CarryAlong, hand.CarryPalm) = (editor.ToWorld(at), editor.DirectionToWorld(along), editor.DirectionToWorld(palm));
        hand.CarryStep = stepCount;
    }
}
