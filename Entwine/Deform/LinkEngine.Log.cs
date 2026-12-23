using System;
using System.Numerics;
using System.Text;

namespace Entwine.Deform;

internal sealed partial class ActRun
{
    /// <summary> For the log, of a hold on a thing: how long the limb has lain still there, in seconds, and whether the log was told how it lies. </summary>
    public float LieStill;
    public bool LieSaid;
}

/// <summary> What the log is told of hands and feet on things: where a spot is as seen from the body, how a limb lies there and what its body does for it. Never where in the world. </summary>
internal sealed partial class LinkEngine
{
    /// <summary> How long a limb lies still on a thing before the log hears how, in seconds; and what counts as still, in metres a second. </summary>
    private const float LieAfter = 1.5f, LieStillest = 0.02f;

    /// <summary> A spot on a thing as seen from a body: how high over the ground it stands on, how far off along that and which way, and how steep it is. </summary>
    internal static string SpotWords(Member member, Vector3 point, Vector3 normal)
    {
        var own = Vector3.Transform(point - member.LastGameRoot, Quaternion.Conjugate(Quaternion.Normalize(member.LastGameTurn)));
        var round = MathF.Atan2(-own.X, own.Z) / DeformMath.RadiansPerDegree;
        var way = MathF.Abs(round) < 10f ? "straight ahead" : FormattableString.Invariant($"{MathF.Abs(round):F0} degrees to the {(round > 0f ? "right" : "left")}");
        return FormattableString.Invariant($"{own.Y * 100f:F0} cm up, {new Vector2(own.X, own.Z).Length() * 100f:F0} cm off, {way}, {MathF.Acos(Math.Clamp(normal.Y, -1f, 1f)) / DeformMath.RadiansPerDegree:F0} degrees steep");
    }

    /// <summary> How far a spot is from where a limb goes out, and how far that limb goes by itself. </summary>
    internal static string LimbWords(HandState limb, Vector3 point)
        => FormattableString.Invariant($"{Vector3.Distance(RootStands(limb), point) * 100f:F0} cm from its {(limb.Foot ? "hip, the leg" : "shoulder, the arm")} is {limb.ReachWorld * 100f:F0}");

    /// <summary> Why a body does not go after its limbs with its hips, knees and toes; null where it does. </summary>
    private static string? HipsWords(Member member)
        => member.StanceMay >= 0.95f ? null
            : member.KissWeight > 0f || member.KissPartner != null ? "a kiss has the hips"
            : member.HugWeight > 0f || member.HugPartner != null ? "a hug has the hips"
            : HipsJoined(member) > 0f ? "the hips are joined to somebody's"
            : !member.StanceRead ? "it does not stand on both legs" : "the hips stay where they are";

    /// <summary> What a body does just now for its limbs on things: only what shows. </summary>
    private static string BodyWords(Member member)
    {
        const float rad = DeformMath.RadiansPerDegree;
        var (cm, words) = ((member.Editor?.WorldPerModel ?? member.LastSize) * 100f, new StringBuilder(120));
        void Does(string what, float much, string unit)
        {
            if (MathF.Abs(much) >= 0.5f)
                words.Append(words.Length > 0 ? ", " : string.Empty).Append(FormattableString.Invariant($"{what} {much:F0} {unit}"));
        }

        Does("bows", member.StanceBow / rad, "degrees");
        Does("hollows its back", member.StanceArch / rad, "degrees");
        Does("leans", member.Lean.Length() / rad, "degrees");
        Does("sinks in its knees", member.StanceSink * cm, "cm");
        Does("shifts its hips", member.StanceAside.Length() * cm, "cm");
        if (words.Length == 0)
            words.Append("does nothing for it");
        if (HipsWords(member) is { } why)
            words.Append($" ({why})");
        return words.ToString();
    }

    /// <summary> Once a hold on a thing has lain still for a moment the log hears how far off its place the limb is and what the body does for it. </summary>
    private void FollowLie(HandState hand, ActRun act, Vector3 desired, float dt)
    {
        if (act.LieSaid || Note == null)
            return;

        act.LieStill = act.FromShare <= 0f && act.ShownVelocity.LengthSquared() < LieStillest * LieStillest ? act.LieStill + dt : 0f;
        if (act.LieStill < LieAfter)
            return;

        act.LieSaid = true;
        var off = MathF.Max(Vector3.Distance(hand.ShownGripWorld, desired) - MathF.Max(hand.LieLift, 0f), 0f);
        Note.Invoke(FormattableString.Invariant($"{hand.Owner.Label} \"{hand.Setup.Name}\" lies on a {act.World!.Kind}, {SpotWords(hand.Owner, act.Point, act.Normal)}: {off * 100f:F1} cm off its place, {LimbWords(hand, act.Point)}; the body {BodyWords(hand.Owner)}"));
    }
}
