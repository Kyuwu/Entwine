using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> How the soft parts move with the body: firm, soft or heavy. </summary>
public enum SwayFeel
{
    Firm,
    Soft,
    Heavy,
}

/// <summary> One soft part that moves with the body's own motion. </summary>
internal sealed class SwayPart
{
    public string Label { get; init; } = string.Empty;

    /// <summary> The bones to try, the first one the body has being the one; <c>{s}</c> stands for the side. </summary>
    public string[] Bones { get; init; } = [];

    public bool Sided { get; init; } = true;

    /// <summary> How fast it swings, in turns a second, and how soon it settles. </summary>
    public float Hertz { get; init; }
    public float Damping { get; init; }

    /// <summary> How much of the lag shows, and how far it goes at the most, in metres. </summary>
    public float Loose { get; init; }
    public float Most { get; init; }

    /// <summary> How much of this part moves, from the body's setup. </summary>
    public Func<CharacterSetup, float> Amount { get; init; } = _ => 0f;
}

/// <summary> The soft parts that move with the body. </summary>
internal static class SwayParts
{
    public static readonly SwayPart Chest = new()
    {
        Label = "chest", Bones = ["j_mune_{s}"], Hertz = 2.0f, Damping = 0.24f, Loose = 0.20f, Most = 0.030f, Amount = s => s.SwayChest,
    };

    public static readonly SwayPart Butt = new()
    {
        Label = "butt", Bones = ["iv_shiri_{s}", "ya_shiri_phys_{s}"], Hertz = 2.4f, Damping = 0.26f, Loose = 0.20f, Most = 0.028f, Amount = s => s.SwayButt,
    };

    public static readonly SwayPart Thigh = new()
    {
        Label = "thighs", Bones = ["iv_daitai_phys_{s}", "ya_daitai_phys_{s}"], Hertz = 3.2f, Damping = 0.30f, Loose = 0.14f, Most = 0.012f, Amount = s => s.SwayThighs,
    };

    public static readonly SwayPart Belly = new()
    {
        Label = "belly", Bones = ["iv_fukubu_phys", "ya_fukubu_phys"], Sided = false, Hertz = 2.6f, Damping = 0.32f, Loose = 0.14f, Most = 0.012f, Amount = s => s.SwayBelly,
    };

    public static readonly SwayPart[] All = [Chest, Butt, Thigh, Belly];

    /// <summary> How a feel changes the pace, the settling and how much shows. </summary>
    public static (float Pace, float Settle, float Shows) Of(SwayFeel feel) => feel switch
    {
        SwayFeel.Firm => (1.35f, 1.4f, 0.6f),
        SwayFeel.Heavy => (0.72f, 0.8f, 1.5f),
        _ => (1f, 1f, 1f),
    };

    /// <summary> True when the body has a bone for this part: any of these names is among its bones. </summary>
    public static bool Has(SwayPart part, IReadOnlySet<string> bones)
    {
        foreach (var pattern in part.Bones)
        {
            if (bones.Contains(SoftParts.Sided(pattern, "l")))
                return true;
        }

        return false;
    }
}

/// <summary> One soft bone that lags behind the body's motion and swings back, carried from frame to frame. </summary>
internal sealed class SwayState
{
    public readonly SwayPart Part;
    public readonly string Bone;

    /// <summary> Where the bone was in the body's own space, and how fast it went, the last time it was seen. </summary>
    public Vector3 Last, Speed;
    public bool Seen;

    /// <summary> How far the soft part lags, in the body's own space, and how fast that changes. </summary>
    public Vector3 Lag, LagVelocity;

    /// <summary> What is written this frame. </summary>
    public Vector3 Shown;

    public SwayState(SwayPart part, string bone)
    {
        Part = part;
        Bone = bone;
    }
}

internal sealed partial class Member
{
    /// <summary> The soft bones that move with the body, found when first needed; empty while nothing of it is on. </summary>
    public readonly List<SwayState> Sway = new();

    /// <summary> Where the body stood the last time its soft parts were stepped, and the skeleton they were found on. </summary>
    public Vector3 SwayRoot;
    public bool SwayRootSeen, SwayLooked;
    public PoseEditor? SwayOn;
}

internal sealed partial class LinkEngine
{
    /// <summary> How fast the body's own walking counts for at the most, in metres a second: starting and stopping is sudden in the game. </summary>
    private const float SwayWalkMost = 2.5f;

    /// <summary> How fast a bone can go in its own body, and a body in the world, before it counts as a jump and not as motion, in metres a second. </summary>
    private const float SwayBoneJump = 8f, SwayRootJump = 25f;

    /// <summary> Over how long a change of speed is felt, in seconds: the same at every frame rate. </summary>
    private const float SwaySmooth = 0.05f;

    /// <summary> True when this body's soft parts move with it now. </summary>
    private bool Sways(Member member)
        => stepOn && member.Setup is { Jiggles: true, Sway: true } && !member.NoAdult && member.Ready && Math.Clamp(member.Setup.Give, 0f, 1.5f) > 0f;

    /// <summary> Before anything is written: sees how every soft bone moved since the last frame and lets it lag and swing. </summary>
    private void ReadSway(List<Member> members, float dt)
    {
        foreach (var member in members)
        {
            var on = Sways(member);
            if (!on && member.Sway.Count == 0)
            {
                member.SwayLooked = false;
                continue;
            }

            if (member.Editor is not { } editor || !member.Ready)
            {
                member.Sway.Clear();
                member.SwayRootSeen = false;
                continue;
            }

            if (!ReferenceEquals(member.SwayOn, editor))
            {
                member.Sway.Clear();
                member.SwayOn = editor;
                member.SwayLooked = member.SwayRootSeen = false;
            }

            if (on && !member.SwayLooked)
            {
                member.SwayLooked = true;
                FindSway(member, editor);
            }

            var root = editor.RootPosition;
            var walked = Vector3.Zero;
            if (member.SwayRootSeen && dt > 1e-4f)
            {
                var speed = (root - member.SwayRoot) / dt;
                if (speed.Length() < SwayRootJump)
                    walked = Vector3.Transform(Capped(speed, SwayWalkMost), Quaternion.Conjugate(editor.RootRotation)) / Vector3.Max(editor.RootScale, new Vector3(1e-3f));
            }

            (member.SwayRoot, member.SwayRootSeen) = (root, true);
            var (pace, settle, shows) = SwayParts.Of(member.Setup.SwayFeel);
            var soft = Math.Clamp(member.Setup.Give, 0f, 1.5f);
            var blend = dt > 0f ? 1f - MathF.Exp(-dt / SwaySmooth) : 0f;
            var still = true;
            foreach (var sway in member.Sway)
            {
                var bone = editor.Find(sway.Bone);
                if (!bone.Valid || !editor.TryGet(bone, out var now) || dt <= 1e-4f)
                {
                    sway.Shown = Vector3.Zero;
                    continue;
                }

                var amount = Math.Clamp(sway.Part.Amount(member.Setup), 0f, CharacterSetup.MaxSway);
                if (on && amount > 0f)
                    editor.JigglesItself(bone);
                var went = sway.Seen ? (now.Pos - sway.Last) / dt : Vector3.Zero;
                var jumped = !sway.Seen || went.Length() > SwayBoneJump;
                (sway.Last, sway.Seen) = (now.Pos, true);
                if (!jumped && on)
                {
                    var speed = sway.Speed + (went + walked - sway.Speed) * blend;
                    sway.LagVelocity -= speed - sway.Speed;
                    sway.Speed = speed;
                }

                DeformMath.Spring(ref sway.Lag, ref sway.LagVelocity, Vector3.Zero, 2f * MathF.PI * sway.Part.Hertz * pace, Math.Clamp(sway.Part.Damping * settle, 0.05f, 1f), dt);
                if (!float.IsFinite(sway.Lag.X + sway.Lag.Y + sway.Lag.Z + sway.LagVelocity.X + sway.LagVelocity.Y + sway.LagVelocity.Z))
                    (sway.Lag, sway.LagVelocity, sway.Speed) = (Vector3.Zero, Vector3.Zero, Vector3.Zero);

                sway.Lag = Capped(sway.Lag, 1f);
                sway.Shown = amount > 0f ? SoftParts.SoftLimit(sway.Lag * (sway.Part.Loose * shows * amount * soft), sway.Part.Most * MathF.Min(amount, 1.5f) * MathF.Max(soft, 0.5f)) : Vector3.Zero;
                still &= sway.Lag.LengthSquared() < 1e-10f && sway.LagVelocity.LengthSquared() < 1e-8f;
            }

            if (!on && still)
            {
                member.Sway.Clear();
                member.SwayLooked = member.SwayRootSeen = false;
            }
        }
    }

    /// <summary> The body's soft bones, as many of them as it has. </summary>
    private void FindSway(Member member, PoseEditor editor)
    {
        var found = new List<string>();
        foreach (var part in SwayParts.All)
        {
            foreach (var side in part.Sided ? SwaySides : SwayNoSide)
            {
                foreach (var pattern in part.Bones)
                {
                    var name = SoftParts.Sided(pattern, side);
                    if (!editor.Find(name).Valid)
                        continue;

                    member.Sway.Add(new SwayState(part, name));
                    if (!found.Contains(part.Label))
                        found.Add(part.Label);
                    break;
                }
            }
        }

        Note?.Invoke(found.Count > 0
            ? $"{member.Label}: soft parts move with the body: {string.Join(", ", found)}"
            : $"{member.Label}: no soft bones for the body's own motion on this body");
    }

    private static readonly string[] SwaySides = ["l", "r"], SwayNoSide = [string.Empty];

    /// <summary> After the knocks and holds are written: every soft bone where its lag has it, on top of the pose as it stands. </summary>
    private bool WriteSway(List<Member> members)
    {
        var any = false;
        foreach (var member in members)
        {
            if (member.Sway.Count == 0 || member.Editor is not { } editor || !member.Ready)
                continue;

            foreach (var sway in member.Sway)
            {
                if (sway.Shown.LengthSquared() < 1e-10f)
                    continue;

                var bone = editor.Find(sway.Bone);
                if (!bone.Valid || !editor.TryGet(bone, out var now))
                    continue;

                var moved = new Xform(now.Pos + sway.Shown, now.Rot, now.Scale);
                if (!PoseEditor.CanWrite(moved))
                    continue;

                editor.MoveSubtree(bone, now.Pos, moved.Pos, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
                member.GiveMoved = true;
                any = true;
            }
        }

        return any;
    }
}
