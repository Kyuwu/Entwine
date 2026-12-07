using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

// What a body does by itself as something goes into one of its sockets: the socket opens (here), the soft parts
// jiggle when a plug meets the body at its base (Impacts.cs), the belly or throat bulges where the tip is (Bulge.cs),
// and the body itself moves a little (SocketReactions.cs). All of it is worked out on each screen from the setups
// as they are, so a pair sees the same on theirs, and all of it only ever writes bones.

/// <summary> One socket as something comes into it: what the plugs say this frame, and what is carried from frame to frame. </summary>
internal sealed class EnterState
{
    // ---- this frame, from the plug that counts (see LinkEngine.SenseEntering) ----

    /// <summary> The plug that counts: the one furthest in, or failing that the one whose tip is nearest. Null for none. </summary>
    public PlugState? Plug;

    /// <summary> That plug's own strength, 0 to 1. </summary>
    public float Strength;

    /// <summary> How far the plug is in, in metres. </summary>
    public float Depth;

    /// <summary> How much of the plug's whole length is in, 0 to 1. </summary>
    public float Share;

    /// <summary> How far in it is as the socket counts it, 0 to 1: 1 from its "Fully in at" on. </summary>
    public float Full;

    /// <summary> How far the tip is short of the entrance while it is not in yet, in metres. </summary>
    public float Gap;

    /// <summary> How much of the plug is still outside, from its base to the entrance along the way it goes, in metres. </summary>
    public float Outside;

    /// <summary> The plug's whole length, in metres. </summary>
    public float Length;

    /// <summary> How thick the plug is at the entrance, 1 for a bone of usual size. Kept as it was once the plug has gone, for closing. </summary>
    public float Girth = 1f;

    /// <summary> The plug's tip and base, and the way in, in the socket's own body's model space. </summary>
    public Vector3 TipModel, BaseModel, InwardModel;

    /// <summary> The plug is a tongue: the jaw opens a little for it, and nothing else happens. </summary>
    public bool Light;

    // ---- carried from frame to frame ----

    /// <summary> How far the socket is open, 0 to about 1, and how fast that changes. </summary>
    public float Open, OpenVelocity;

    /// <summary> How much the opening drives the socket's own widening instead of plain depth, 0 to 1, eased so switching never jumps. </summary>
    public float DriveMix, DriveVelocity;

    /// <summary> How fast the plug goes in and out, in metres a second, smoothed. </summary>
    public float Motion;

    /// <summary> Last frame's depth and outside length, in metres, and the plug they were of; below 0 for none. </summary>
    public float LastDepth = -1f, LastOutside = -1f;
    public PlugState? LastPlug;

    /// <summary> How fast the base came toward the entrance lately, in metres a second: the fastest of the last moment. </summary>
    public float Approach;

    /// <summary> The plug has been far enough out since the last time its base met the body, so the next meeting is an impact. </summary>
    public bool Armed;

    /// <summary> Seconds since the last impact. </summary>
    public float SinceImpact = 10f;

    /// <summary> For the log: knocks since the last line about them, the hardest of them, and when that line was (long ago for none yet in this link). </summary>
    public int ImpactCount;
    public float ImpactHardest, ImpactNoted = -100f;

    /// <summary> How big the bulge is, eased, and where it is, following the tip, in the socket's own body's model space. </summary>
    public float Bulge, BulgeVelocity;
    public Vector3 BulgeAt, BulgeAtVelocity;
    public bool BulgeSet;

    /// <summary> How much of the plug was in last frame: a deep entry is told by crossing a share. </summary>
    public float WasShare;

    /// <summary> The bones that open and bulge here were written to the log for this link. </summary>
    public bool OpeningNoted, BulgeNoted;

    /// <summary> True while anything here still shows. </summary>
    public bool Active => Open > 0f || Bulge > 0f;
}

/// <summary> How much one body reacts by itself to what is in it, carried from frame to frame. </summary>
internal sealed class ReactState
{
    /// <summary> How much to react, from what its sockets and plugs did in the last step; the setup's strength is in it. </summary>
    public float Want;

    /// <summary> How much it reacts now, eased toward <see cref="Want"/>, and how fast that changes. </summary>
    public float Level, LevelVelocity;

    /// <summary> The socket it reacts for is on the hips: the hips and thighs take part. Otherwise only back, head and feet. </summary>
    public bool Hips;

    /// <summary> How much the hips and thighs take part, 0 to 1, eased so they never stop all at once. </summary>
    public float HipShare, HipVelocity;

    /// <summary> Where the socket is, and which way the plug comes from, in this body's model space: the hips tilt so the socket goes to meet it. </summary>
    public Vector3 Socket, Toward;

    /// <summary> Which way the hips tilt, -1 to 1, eased so it never flips. </summary>
    public float Tilt, TiltVelocity;

    /// <summary> A short shiver, 0 to 1, fading by itself; how long it has gone on, and how long since the last one began. </summary>
    public float Shiver, ShiverTime, SinceShiver = 10f;

    /// <summary> Seconds this body has reacted, for a slow sway of the head. </summary>
    public float Time;

    /// <summary> Written to the log that it reacts, so it is said once until it stops. </summary>
    public bool Noted;

    public bool Active => Level > 0f || Shiver > 0f;
}

internal sealed partial class SocketState
{
    /// <summary> What happens here as something comes in: see <see cref="EnterState"/>. </summary>
    public readonly EnterState Enter = new();
}

internal sealed partial class Member
{
    /// <summary> How much this body reacts by itself: see <see cref="ReactState"/>. </summary>
    public readonly ReactState React = new();
}

/// <summary> One plug meeting a body at its base, for the checks and for whoever wants to show it. </summary>
internal readonly record struct EnterImpact(SocketState Socket, PlugState Plug, float Strength);

/// <summary> A body's own directions in its model space, from the bones it has: its left, up and front. </summary>
internal readonly record struct BodyFrame(Vector3 Side, Vector3 Up, Vector3 Front)
{
    public static readonly BodyFrame Plain = new(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);

    /// <summary> From the hips and the spine: across from the right leg to the left, up from the hips to the chest. </summary>
    public static BodyFrame Of(PoseEditor editor)
    {
        var side = Between(editor, "j_asi_a_r", "j_asi_a_l") ?? Between(editor, "j_ude_a_r", "j_ude_a_l") ?? Vector3.UnitX;
        var up = Between(editor, "j_kosi", "j_sebo_c") ?? Between(editor, "j_kosi", "j_sebo_b") ?? Between(editor, "j_kosi", "j_kubi") ?? Vector3.UnitY;
        return Made(side, up);
    }

    /// <summary> The face's own: across between the cheeks (or ears), up as the body's. </summary>
    public static BodyFrame OfFace(PoseEditor editor, in BodyFrame body)
    {
        var side = Between(editor, "j_f_hoho_r", "j_f_hoho_l") ?? Between(editor, "j_mimi_r", "j_mimi_l") ?? body.Side;
        var up = Between(editor, "j_kubi", "j_kao") ?? body.Up;
        return Made(side, up);
    }

    /// <summary> Made square: up kept, front at a right angle to the two, side made square to both. </summary>
    public static BodyFrame Made(Vector3 side, Vector3 up)
    {
        var front = Vector3.Cross(side, up);
        if (front.LengthSquared() < 1e-6f)
            return Plain;

        front = Vector3.Normalize(front);
        side = Vector3.Normalize(Vector3.Cross(up, front));
        return new BodyFrame(side, Vector3.Normalize(up), front);
    }

    /// <summary> The way from one bone to another, as a unit, or null when either is missing or the two sit together. </summary>
    public static Vector3? Between(PoseEditor editor, string from, string to)
    {
        if (!At(editor, from, out var a) || !At(editor, to, out var b))
            return null;

        var d = b - a;
        return d.LengthSquared() > 1e-8f && float.IsFinite(d.X + d.Y + d.Z) ? Vector3.Normalize(d) : null;
    }

    public static bool At(PoseEditor editor, string bone, out Vector3 position)
    {
        position = default;
        var found = editor.Find(bone);
        if (!found.Valid || !editor.TryGet(found, out var now))
            return false;

        position = now.Pos;
        return true;
    }
}

internal sealed partial class LinkEngine
{
    /// <summary>
    /// What bodies do by themselves as something goes into them: opening, jiggling at the base, bulging and moving a
    /// little. Each takes part only as the setups say, and only with adult content on. On in the plugin; the checks of
    /// older scenes switch it off so the bodies there keep as still as they did.
    /// </summary>
    public bool AutoReactions { get; set; } = true;

    /// <summary> The plugs that met a body at their base in the last step. </summary>
    public readonly List<EnterImpact> Impacts = new();

    /// <summary> Seconds the engine has stepped, for the log. </summary>
    private float enterClock;

    /// <summary> How far a socket opens before anything is in, at the most, as a share of its full opening; and from how far off the tip it begins, in metres. </summary>
    public const float Anticipation = 0.3f, AnticipateFrom = 0.04f;

    /// <summary> How far open a socket is with a plug just in, as a share of its full opening; deeper in, it goes to full. </summary>
    public const float OpenAtEntrance = 0.65f;

    /// <summary> How long a socket takes to open, and to close again after, in seconds. </summary>
    public const float OpenTime = 0.18f, CloseTime = 1.2f;

    /// <summary> How far the two sides of an opening move apart at full opening, in metres on a body of usual size, for the "Opens" setting as it comes. </summary>
    private const float LabiaSpread = 0.004f, AnusSpread = 0.003f;

    /// <summary> How far the jaw opens for a plug of usual thickness, in degrees. </summary>
    public const float JawMost = 14f;

    // ---- what the plugs say ----

    /// <summary>
    /// After the plugs are worked out: tells each socket about the plug that counts there, lets it open or close,
    /// sees whether a base met the body, and works out how much each body is to react next step.
    /// </summary>
    private void SenseEntering(IReadOnlyList<Member> members, bool enabled, float dt)
    {
        Impacts.Clear();
        enterClock += dt;
        var on = enabled && AllowAdult && AutoReactions;

        foreach (var member in members)
        {
            foreach (var socket in member.Sockets)
            {
                var e = socket.Enter;
                e.Plug = null;
                e.Strength = e.Depth = e.Share = e.Full = e.Outside = e.Length = 0f;
                e.Gap = float.MaxValue;
                e.Light = false;
            }
        }

        if (on)
        {
            foreach (var member in members)
            {
                foreach (var plug in member.Plugs)
                    Offer(plug);
            }
        }

        foreach (var member in members)
        {
            foreach (var socket in member.Sockets)
                Settle(socket, on, dt);
        }

        foreach (var member in members)
            WantReactions(member, on);
    }

    /// <summary> A plug tells the socket it is linked with how far it is in, if it counts for more there than any other so far. </summary>
    private static void Offer(PlugState plug)
    {
        var owner = plug.Owner;
        if (plug.Target is not { } socket || !plug.Solved || plug.Weight <= 0f || owner.NoAdult || !owner.Ready || owner.Editor is not { } plugEditor)
            return;

        var body = socket.Owner;
        if (body.NoAdult || !body.Ready || body.Editor is not { } editor || !socket.Found)
            return;

        var solver = plug.Solver;
        var metres = plugEditor.WorldPerModel;
        var depth = solver.Depth * metres;
        var gap = MathF.Max(solver.PathLength - solver.Length * solver.Stretch, 0f) * metres;

        // The deepest counts, and of those not in, the one whose tip is nearest.
        var e = socket.Enter;
        if (e.Plug != null && (depth * plug.Weight < e.Depth * e.Strength || (depth <= 0f && e.Depth <= 0f && gap >= e.Gap)))
            return;

        e.Plug = plug;
        e.Strength = Math.Clamp(plug.Weight, 0f, 1f);
        e.Depth = depth;
        e.Length = solver.Length * metres;
        e.Share = solver.Length > 1e-6f ? Math.Clamp(solver.Depth / solver.Length, 0f, 1f) : 0f;
        e.Full = Math.Clamp(plug.DepthFraction, 0f, 1f);
        e.Gap = depth > 0f ? 0f : gap;
        e.Outside = solver.PathLength * metres;
        if (depth > 0f)
            e.Girth = Math.Clamp(solver.Girth, 0.25f, 4f);
        e.TipModel = editor.ToModel(plug.ChainWorld[plug.Count]);
        e.BaseModel = editor.ToModel(plug.ChainWorld[0]);
        var inward = socket.HasIntoBody ? socket.WorldIntoBody : plug.InwardWorld;
        e.InwardModel = inward.LengthSquared() > 1e-8f ? Vector3.Normalize(editor.DirectionToModel(inward)) : Vector3.UnitZ;
        e.Light = plug.Setup.Template == PartTemplates.Tongue;
    }

    /// <summary> A ready-made socket that opens by itself, while that is switched on. </summary>
    private bool OpensBySelf(SocketState socket)
        => AutoReactions && socket.Setup.AutoOpen && socket.Setup.Template is PartTemplates.Vagina or PartTemplates.Anus or PartTemplates.Mouth;

    private void Settle(SocketState socket, bool on, float dt)
    {
        var e = socket.Enter;
        var ready = on && socket.Setup.Enabled && socket.Found && socket.Owner.Ready && !socket.Owner.NoAdult;

        // Another plug, or none: what was measured of the last one says nothing about this one.
        if (!ReferenceEquals(e.Plug, e.LastPlug))
        {
            e.LastDepth = e.LastOutside = -1f;
            e.Approach = 0f;
            e.Armed = false;
            e.WasShare = e.Share;
            e.OpeningNoted = e.BulgeNoted = false;
            e.ImpactCount = 0;
            e.ImpactHardest = 0f;
            e.ImpactNoted = -100f;
            e.LastPlug = e.Plug;
        }

        // How fast it goes in and out.
        var shown = e.Depth * e.Strength;
        if (e.Plug != null && e.LastDepth >= 0f && dt > 0f)
            e.Motion += (MathF.Abs(shown - e.LastDepth) / dt - e.Motion) * (1f - MathF.Exp(-dt / 0.25f));
        else
            e.Motion *= MathF.Exp(-dt / 0.3f);
        e.LastDepth = e.Plug != null ? shown : -1f;

        // Open: a little as the tip comes, by the plug's thickness once it is in, a little more deeper in.
        var want = 0f;
        if (ready && e.Plug != null)
        {
            // A ring has something through it or not: it opens all the way.
            if (e.Depth > 0f)
                want = socket.Setup.Kind == SocketKind.Ring ? 1f : OpenAtEntrance + (1f - OpenAtEntrance) * e.Full;
            want = MathF.Max(want, Anticipation * (1f - DeformMath.SmoothStep(0f, AnticipateFrom, e.Gap)));
            if (e.Light)
                want *= 0.5f;
            want *= e.Strength;
        }

        e.Open = DeformMath.Ease(e.Open, want, ref e.OpenVelocity, dt, want > e.Open ? OpenTime : CloseTime);
        e.DriveMix = DeformMath.Ease(e.DriveMix, OpensBySelf(socket) ? 1f : 0f, ref e.DriveVelocity, dt, 0.3f);

        CheckImpact(socket, ready, dt);
        SettleBulge(socket, ready, dt);
    }

    // ---- the socket opens ----

    /// <summary> The bones on either side of a ready-made opening that move apart as it opens: left, then right. </summary>
    private static (string Left, string Right, float Spread)? OpeningSides(SocketState socket) => socket.Setup.Template switch
    {
        PartTemplates.Vagina => ("iv_inshin_l", "iv_inshin_r", LabiaSpread),
        PartTemplates.Anus => ("iv_koumon_l", "iv_koumon_r", AnusSpread),
        _ => null,
    };

    /// <summary>
    /// After the socket's own reactions: the two sides of a ready-made opening move apart, as far as it is open, as
    /// thick as the plug is and as far as its "Opens" setting says. The socket's own bone widens through its reaction
    /// (see UpdateSocket); a body without the side bones has only that.
    /// </summary>
    private void WriteOpening(SocketState socket)
    {
        var e = socket.Enter;
        var level = e.Open * e.DriveMix * socket.Weight;
        if (level <= 1e-4f || !socket.Found || !socket.Owner.Ready || socket.Owner.NoAdult || socket.Owner.Editor is not { } editor || OpeningSides(socket) is not { } sides)
            return;

        var left = editor.Find(sides.Left);
        var right = editor.Find(sides.Right);
        if (!left.Valid || !right.Valid || !editor.TryGet(left, out var l) || !editor.TryGet(right, out var r))
        {
            NoteOpening(socket, null);
            return;
        }

        var across = l.Pos - r.Pos;
        var side = across.LengthSquared() > 1e-10f ? Vector3.Normalize(across) : BodyFrame.Of(editor).Side;
        var opening = Math.Clamp(PartTemplates.GetOpening(socket.Setup) / 0.25f, 0f, 4f);
        var spread = sides.Spread * level * opening * Math.Clamp(e.Girth, 0.5f, 2f);
        if (spread <= 1e-6f)
            return;

        var movedLeft = new Xform(l.Pos + side * spread, l.Rot, l.Scale);
        var movedRight = new Xform(r.Pos - side * spread, r.Rot, r.Scale);
        if (!PoseEditor.CanWrite(movedLeft) || !PoseEditor.CanWrite(movedRight))
            return;

        editor.Set(left, movedLeft);
        editor.Set(right, movedRight);
        NoteOpening(socket, sides);
    }

    private void NoteOpening(SocketState socket, (string Left, string Right, float Spread)? sides)
    {
        if (socket.Enter.OpeningNoted)
            return;

        socket.Enter.OpeningNoted = true;
        Note?.Invoke(sides is { } found
            ? $"{socket.Owner.Label} \"{socket.Setup.Name}\" opens: {found.Left} and {found.Right} move apart, {socket.Setup.Bone} widens"
            : $"{socket.Owner.Label} \"{socket.Setup.Name}\" opens: this body has no side bones there, only {socket.Setup.Bone} widens");
    }

    /// <summary> Before the plugs: a mouth that opens by itself drops its jaw, as far as it is open. Returns true when it moved. </summary>
    private bool WriteJaw(Member member, PoseEditor editor, in BodyFrame body)
    {
        var moved = false;
        foreach (var socket in member.Sockets)
        {
            var e = socket.Enter;
            if (socket.Setup.Template != PartTemplates.Mouth)
                continue;

            var level = e.Open * e.DriveMix * socket.Weight;
            if (level <= 1e-4f)
                continue;

            var jaw = editor.Find("j_f_ago");
            if (!jaw.Valid || !editor.TryGet(jaw, out var now))
                continue;

            var face = BodyFrame.OfFace(editor, body);
            var angle = JawMost * DeformMath.RadiansPerDegree * level * Math.Clamp(e.Girth, 0.6f, 1.5f);
            editor.MoveSubtree(jaw, now.Pos, now.Pos, Quaternion.CreateFromAxisAngle(face.Side, angle), includeSelf: true, exclude: BoneRef.None);
            moved = true;
            if (!e.OpeningNoted)
            {
                e.OpeningNoted = true;
                Note?.Invoke($"{member.Label} \"{socket.Setup.Name}\" opens: the jaw (j_f_ago) drops");
            }
        }

        return moved;
    }
}
