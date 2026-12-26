using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class Member
{
    /// <summary> The game plays an animation on it other than standing about (a looping emote, one that is over by itself), or its pose is held: how large its bones are then may be the animation's own.
    /// One of the Animations tab is not told here but by <see cref="Laid"/>: it leaves bones as large as the game has them, and only puts them elsewhere. </summary>
    public bool InAnimation;

    /// <summary> It is a body in group pose: a posing tool may hold its pose, and what changes there then is done by hand. </summary>
    public bool Posed;

    /// <summary> Counted up by the host whenever the body may look another way: drawn anew, with other models, or with another Customize+ profile. What is known of its size is then looked at again. </summary>
    public int Looks;

    /// <summary> What is known of the size its penis has without an animation; null until it is first looked at. </summary>
    public OwnSize? Size;
}

/// <summary> The size and length of a body's penis as the body itself has them, with what Customize+ makes of it: learned while no animation plays, for the game's own ones leave those bones alone. </summary>
internal sealed class OwnSize
{
    public int Count, Race;
    public bool Known;
    public readonly Vector3[] Scale = new Vector3[PlugSolver.MaxBones], Most = new Vector3[PlugSolver.MaxBones], Last = new Vector3[PlugSolver.MaxBones];
    public readonly float[] Length = new float[PlugSolver.MaxBones];
    public float Still, Weight, WeightVelocity, Out, OutVelocity;
    public bool Said;

    /// <summary> The skeleton it was last seen on, and where the rest of the body was then (<see cref="LinkEngine.SeeHand"/>); and whether somebody has changed its size by hand since, in group pose. </summary>
    public PoseEditor? On;
    public Vector3 Rest;
    public bool ByHand;

    /// <summary> The body may look another way since (<see cref="Member.Looks"/>): how long ago that was, in seconds, below 0 for no question; how large its bones were in the frame before it, and the most
    /// they have been since it settled. And how long it has been in group pose, or out of it. </summary>
    public float Asked = -1f, PosedFor;
    public int LooksSeen;
    public bool WasPosed;
    public readonly Vector3[] Before = new Vector3[PlugSolver.MaxBones], Fresh = new Vector3[PlugSolver.MaxBones];

    /// <summary> True when the sizes seen since are those of the look before, the most the animation showed or as it was held: another shirt, or the same body drawn anew. </summary>
    public bool SameAsBefore() => Alike(Most) || Alike(Before);

    private bool Alike(Vector3[] was)
    {
        for (var i = 0; i < Count; i++)
        {
            var (a, b) = (Mean(Fresh[i]), Mean(was[i]));
            if (MathF.Abs(a - b) > AlikeWithin * MathF.Max(a, b))
                return false;
        }

        return true;
    }

    private const float AlikeWithin = 0.15f;

    /// <summary> Something of it is shown otherwise than the animation has it. </summary>
    public bool Shows => Weight > 0f || Out > 0f;

    /// <summary> It is shown as the animation has it from now on, at once. </summary>
    public void Drop() => Weight = WeightVelocity = Out = OutVelocity = 0f;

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

    /// <summary> How far the whole of it has to be from its own length before that is an animation's doing, and from where on all of it is: Customize+ shifts bones the way they are turned, so on some bodies
    /// a piece is a quarter longer or shorter as it bends, and the whole of it up to a twelfth. </summary>
    private const float StretchFrom = 0.08f, StretchFull = 0.16f;

    /// <summary> Before anything else looks at the bones: a penis an animation has reshaped gets its own size back, and its own length while it is in nobody. </summary>
    private void KeepSizes(List<Member> members, bool enabled, float dt)
    {
        Span<BoneRef> chain = stackalloc BoneRef[PlugSolver.MaxBones];
        Span<Xform> now = stackalloc Xform[PlugSolver.MaxBones];
        foreach (var member in members)
        {
            // A body that takes no part is another one than it was, or none that was ever looked at.
            if (member.NoAdult)
                member.Size = null;
            if (!AllowAdult || member.NoAdult || member.Editor is not { Ready: true } editor)
            {
                if (!AllowAdult || !enabled)
                    member.Size?.Drop();
                continue;
            }

            var n = 0;
            foreach (var name in SurfaceRules.ShaftChain)
            {
                var bone = editor.Find(name);
                if (!bone.Valid || !editor.TryGet(bone, out now[n]) || !now[n].IsFinite || (n > 0 && bone.Partial != chain[n - 1].Partial))
                    break;
                chain[n++] = bone;
            }

            if (n < 2)
            {
                member.Size?.Drop();
                continue;
            }

            var size = member.Size ??= new OwnSize();
            if (size.Count != n || size.Race != member.Race)
            {
                // Another body, or other bones: nothing learned of the last one holds.
                (size.Count, size.Race, size.Known, size.Still) = (n, member.Race, false, 0f);
                size.Drop();
                Array.Clear(size.Most);
                Array.Clear(size.Length);
            }

            SeeHand(member, size, editor, now[..n]);
            SeeLook(member, size, now[..n], dt);
            LearnSize(member, size, now[..n], dt);
            var want = enabled && KeepOwnSize && !size.ByHand;
            size.Weight = DeformMath.Ease(size.Weight, want && member.InAnimation ? 1f : 0f, ref size.WeightVelocity, dt, SizeBack);
            var held = false;
            foreach (var plug in member.Plugs)
                held |= plug.Target != null && plug.Weight > 0f;
            size.Out = DeformMath.Ease(size.Out, want && !held && (member.InAnimation || member.Laid) ? 1f : 0f, ref size.OutVelocity, dt, SizeBack);
            if (size.Shows)
                WriteSize(member, size, editor, chain[..n], now[..n]);
        }
    }

    /// <summary> What tells that no animation moves a body: the hips, the head and both hands are all where they were, to the bit. </summary>
    private static readonly string[] Resting = ["j_kosi", "j_kao", "j_te_l", "j_te_r"];

    /// <summary> In group pose its size may be changed by hand, in a posing tool or in Customize+: it changes while the rest of the body does not move at all, which it does not in an animation. Then it is
    /// meant, and stays as it is until the body is seen without an animation again, or group pose is over. </summary>
    internal static void SeeHand(Member member, OwnSize size, PoseEditor editor, ReadOnlySpan<Xform> now)
    {
        var seen = ReferenceEquals(size.On, editor);
        if (!seen)
            (size.On, size.ByHand) = (editor, false);
        if (!member.Posed)
        {
            size.Rest = new Vector3(float.NaN);
            return;
        }

        var rest = Vector3.Zero;
        foreach (var name in Resting)
        {
            if (editor.TryGet(editor.Find(name), out var bone))
                rest += bone.Pos;
        }

        for (var i = 0; seen && rest == size.Rest && i < now.Length; i++)
            size.ByHand |= Vector3.Distance(size.Last[i], now[i].Scale) > 1e-4f;
        size.Rest = rest;
    }

    /// <summary> How long a body is left to settle after it may have changed its look, as its clothes load and Customize+ comes a moment after them, and how long its size is then seen before that is judged,
    /// in seconds; and how long nothing is asked after group pose began or ended, where it is the same body in a copy, perhaps held in the middle of an animation. </summary>
    private const float LookSettles = 0.5f, LookSeen = 1f, PoseSettles = 2f;

    /// <summary> In the middle of an animation the size a body had is not its own any more once it looks another way: it is seen for a moment, and where it is another size the one before is forgotten.
    /// With no animation there is nothing to ask: its size is learned anew by itself. </summary>
    private void SeeLook(Member member, OwnSize size, ReadOnlySpan<Xform> now, float dt)
    {
        size.PosedFor = member.Posed == size.WasPosed ? size.PosedFor + dt : 0f;
        size.WasPosed = member.Posed;
        if (size.LooksSeen != member.Looks)
        {
            size.LooksSeen = member.Looks;
            if (member.InAnimation && size.PosedFor >= PoseSettles)
            {
                if (size.Asked < 0f)
                    size.Last.CopyTo(size.Before, 0);
                size.Asked = 0f;
                Array.Clear(size.Fresh);
            }
        }

        if (size.Asked < 0f)
            return;

        if (!member.InAnimation)
        {
            size.Asked = -1f;
            return;
        }

        size.Asked += dt;
        if (size.Asked < LookSettles)
            return;

        for (var i = 0; i < now.Length; i++)
            size.Fresh[i] = Vector3.Max(size.Fresh[i], Vector3.Abs(now[i].Scale));
        if (size.Asked < LookSettles + LookSeen)
            return;

        size.Asked = -1f;
        if (size.SameAsBefore())
            return;

        // From here on it goes by what the animation shows of the new look, until it is seen without one.
        size.Known = false;
        size.Drop();
        size.Fresh.CopyTo(size.Most, 0);
        Array.Clear(size.Length);
        Note?.Invoke($"{member.Label}: looks another way in the middle of an animation, and the penis is another size: the one before is forgotten");
    }

    private static void LearnSize(Member member, OwnSize size, ReadOnlySpan<Xform> now, float dt)
    {
        var same = true;
        for (var i = 0; i < now.Length; i++)
        {
            same &= Vector3.Distance(size.Last[i], now[i].Scale) < 0.01f;
            size.Last[i] = now[i].Scale;
            if (member.InAnimation && size.Asked < 0f)
                size.Most[i] = Vector3.Max(size.Most[i], Vector3.Abs(now[i].Scale));
        }

        size.Still = same && !member.InAnimation ? size.Still + dt : 0f;
        if (size.Still < SizeStill)
            return;

        // Hidden by being made next to nothing, as some bodies do: that is no size to go back to, and neither is the one it had before that.
        size.ByHand = false;
        var tiny = 0;
        foreach (var bone in now)
        {
            if (MathF.Min(bone.Scale.X, MathF.Min(bone.Scale.Y, bone.Scale.Z)) < 0.1f)
                tiny++;
        }

        if (tiny == now.Length)
        {
            size.Known = false;
            Array.Clear(size.Most);
        }

        if (tiny > 0)
            return;

        // Where its bones are says nothing of the body while an animation of the tab puts them there.
        size.Known = true;
        Array.Clear(size.Most);
        for (var i = 0; i < now.Length; i++)
        {
            size.Scale[i] = now[i].Scale;
            if (!member.Laid)
                size.Length[i] = i + 1 < now.Length ? Vector3.Distance(now[i].Pos, now[i + 1].Pos) : 0f;
        }
    }

    private void WriteSize(Member member, OwnSize size, PoseEditor editor, ReadOnlySpan<BoneRef> chain, ReadOnlySpan<Xform> now)
    {
        var at = now[0].Pos;
        var least = 1f;
        var (whole, own) = (0f, 0f);
        for (var i = 0; i + 1 < now.Length; i++)
            (whole, own) = (whole + Vector3.Distance(now[i].Pos, now[i + 1].Pos), own + size.Length[i]);
        var off = own > 1e-4f ? Math.Clamp((MathF.Abs(whole / own - 1f) - StretchFrom) / (StretchFull - StretchFrom), 0f, 1f) : 0f;
        var stretched = size.Known ? size.Out * off * off * (3f - 2f * off) : 0f;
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
            var share = length > 1e-5f && size.Length[i] > 1e-5f ? stretched : 0f;
            at += piece * (share > 0f ? 1f + (size.Length[i] / length - 1f) * share : 1f);
        }

        if (!size.Said && size.Weight > 0f && least < 0.8f)
        {
            size.Said = true;
            Note?.Invoke($"{member.Label}: the animation makes the penis smaller, down to {MathF.Max(least, 0f) * 100f:F0} % at one place; it keeps its own size ({(size.Known ? "as it was before the animation" : "worked out from the animation, as none was seen before it")})");
        }
    }
}
