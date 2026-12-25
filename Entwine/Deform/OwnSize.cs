using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class Member
{
    /// <summary> An animation other than standing about plays on it (a looping emote, one that is over by itself, one of the Animations tab): what its bones have then may be the animation's own. </summary>
    public bool InAnimation;

    /// <summary> What is known of the size its penis has without an animation; null until it is first looked at. </summary>
    public OwnSize? Size;
}

/// <summary> The size and length of a body's penis as the body itself has them, with what Customize+ makes of it: learned while no animation plays, for the game's own ones leave those bones alone. </summary>
internal sealed class OwnSize
{
    public int Count;
    public bool Known;
    public readonly Vector3[] Scale = new Vector3[PlugSolver.MaxBones], Most = new Vector3[PlugSolver.MaxBones], Last = new Vector3[PlugSolver.MaxBones];
    public readonly float[] Length = new float[PlugSolver.MaxBones];
    public float Still, Weight, WeightVelocity, Out, OutVelocity;
    public bool Said;

    /// <summary> The size a bone is to have: the one learned, or without one the most the animation itself shows; a bone that stays far smaller than the first ones, be it one way only, gets theirs that way. </summary>
    public Vector3 Wanted(int bone)
    {
        if (Known)
            return Scale[bone];

        var (sum, first) = (0f, Math.Max(1, Count / 2));
        for (var i = 0; i < first; i++)
            sum += Mean(Most[i]) / first;
        var most = Most[bone];
        return new Vector3(most.X < Smaller * sum ? sum : most.X, most.Y < Smaller * sum ? sum : most.Y, most.Z < Smaller * sum ? sum : most.Z);
    }

    /// <summary> A bone this much smaller than the first ones on average was made so by the animation. </summary>
    private const float Smaller = 0.7f;

    private static float Mean(Vector3 v) => (v.X + v.Y + v.Z) / 3f;
}

internal sealed partial class LinkEngine
{
    /// <summary> A penis keeps its own size through animations that shrink, grow or stretch it; off, it is shown as the animation has it. </summary>
    public bool KeepOwnSize { get; set; } = true;

    /// <summary> How long its size has to stay the same with no animation playing before it is taken for its own, in seconds; and how quickly it goes back to it. </summary>
    private const float SizeStill = 0.5f, SizeBack = 0.25f;

    /// <summary> Before anything else looks at the bones: a penis an animation has reshaped gets its own size back, and its own length while it is in nobody. </summary>
    private void KeepSizes(List<Member> members, bool enabled, float dt)
    {
        Span<BoneRef> chain = stackalloc BoneRef[PlugSolver.MaxBones];
        Span<Xform> now = stackalloc Xform[PlugSolver.MaxBones];
        foreach (var member in members)
        {
            if (!AllowAdult || member.NoAdult || member.Editor is not { Ready: true } editor)
                continue;

            var n = 0;
            foreach (var name in SurfaceRules.ShaftChain)
            {
                var bone = editor.Find(name);
                if (!bone.Valid || !editor.TryGet(bone, out now[n]) || !now[n].IsFinite || (n > 0 && bone.Partial != chain[n - 1].Partial))
                    break;
                chain[n++] = bone;
            }

            if (n < 2)
                continue;

            var size = member.Size ??= new OwnSize();
            if (size.Count != n)
            {
                // Another body, or other bones: nothing learned of the last one holds.
                (size.Count, size.Known, size.Still, size.Weight, size.WeightVelocity) = (n, false, 0f, 0f, 0f);
                Array.Clear(size.Most);
            }

            LearnSize(member, size, now[..n], dt);
            var want = enabled && KeepOwnSize && member.InAnimation;
            size.Weight = DeformMath.Ease(size.Weight, want ? 1f : 0f, ref size.WeightVelocity, dt, SizeBack);
            var held = false;
            foreach (var plug in member.Plugs)
                held |= plug.Target != null && plug.Weight > 0f;
            size.Out = DeformMath.Ease(size.Out, held ? 0f : 1f, ref size.OutVelocity, dt, SizeBack);
            if (size.Weight > 0f)
                WriteSize(member, size, editor, chain[..n], now[..n]);
        }
    }

    private static void LearnSize(Member member, OwnSize size, ReadOnlySpan<Xform> now, float dt)
    {
        var same = true;
        for (var i = 0; i < now.Length; i++)
        {
            same &= Vector3.Distance(size.Last[i], now[i].Scale) < 0.01f;
            size.Last[i] = now[i].Scale;
            if (member.InAnimation)
                size.Most[i] = Vector3.Max(size.Most[i], Vector3.Abs(now[i].Scale));
        }

        size.Still = same && !member.InAnimation ? size.Still + dt : 0f;
        if (size.Still < SizeStill)
            return;

        // Hidden by being made next to nothing, as some bodies do: that is no size to go back to.
        foreach (var bone in now)
        {
            if (MathF.Min(bone.Scale.X, MathF.Min(bone.Scale.Y, bone.Scale.Z)) < 0.1f)
                return;
        }

        size.Known = true;
        Array.Clear(size.Most);
        for (var i = 0; i < now.Length; i++)
        {
            size.Scale[i] = now[i].Scale;
            size.Length[i] = i + 1 < now.Length ? Vector3.Distance(now[i].Pos, now[i + 1].Pos) : 0f;
        }
    }

    private void WriteSize(Member member, OwnSize size, PoseEditor editor, ReadOnlySpan<BoneRef> chain, ReadOnlySpan<Xform> now)
    {
        var at = now[0].Pos;
        var least = 1f;
        for (var i = 0; i < now.Length; i++)
        {
            var wanted = size.Wanted(i);
            least = MathF.Min(least, MathF.Min(now[i].Scale.X, MathF.Min(now[i].Scale.Y, now[i].Scale.Z)) / MathF.Max(MathF.Min(wanted.X, MathF.Min(wanted.Y, wanted.Z)), 1e-3f));
            var after = now[i] with { Pos = at, Scale = Vector3.Lerp(now[i].Scale, wanted, size.Weight) };
            var moved = Vector3.Distance(at, now[i].Pos) > 1e-5f;
            if (moved)
                editor.MoveSubtree(chain[i], now[i].Pos, at, Quaternion.Identity, includeSelf: false, exclude: i + 1 < now.Length ? chain[i + 1] : BoneRef.None);
            if (moved || Vector3.Distance(after.Scale, now[i].Scale) > 1e-3f)
                editor.Set(chain[i], after);
            if (i + 1 >= now.Length)
                break;

            var piece = now[i + 1].Pos - now[i].Pos;
            var length = piece.Length();
            var share = size.Known && length > 1e-5f && size.Length[i] > 1e-5f ? size.Weight * size.Out : 0f;
            at += piece * (share > 0f ? 1f + (size.Length[i] / length - 1f) * share : 1f);
        }

        if (!size.Said && least < 0.8f)
        {
            size.Said = true;
            Note?.Invoke($"{member.Label}: the animation makes the penis smaller, down to {MathF.Max(least, 0f) * 100f:F0} % at one place; it keeps its own size ({(size.Known ? "as it was before the animation" : "worked out from the animation, as none was seen before it")})");
        }
    }
}
