using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

// What a body does by itself as something goes into one of its sockets: the socket opens (here), the soft parts
// jiggle when a plug meets the body at its base (Impacts.cs), the belly or throat bulges where the tip is (Bulge.cs),
// and the body itself moves a little (SocketReactions.cs). All of it is worked out on each screen from the setups
// as they are, so a pair sees the same on theirs, and all of it only ever writes bones.

/// <summary> One socket as something comes into it: what the plugs say this frame, and what is carried from frame to frame. </summary>
internal sealed partial class EnterState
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

    /// <summary> The bones that open and bulge here were written to the log since it was last shut and flat. </summary>
    public bool OpeningNoted, BulgeNoted;

    /// <summary>
    /// What the log said last of how far it is open (centimetres across, or degrees for a jaw) and how far the belly
    /// or throat is out (centimetres), and when, by the engine's clock: 0 for nothing said since it was last shut or flat.
    /// </summary>
    public float SaidOpen, SaidBulge, SaidOpenAt = -100f, SaidBulgeAt = -100f;

    /// <summary> The amount said before the last one, and the range a loop goes back and forth in once that was told (0 for none): see LinkEngine.SayAmount. </summary>
    public float SaidOpenBefore, SaidBulgeBefore, OpenLow, OpenHigh, BulgeLow, BulgeHigh;

    /// <summary> How long the belly or throat has been flat, in seconds. </summary>
    public float FlatFor = 10f;

    /// <summary>
    /// What the opening asked of the bones either side this frame: how far each went out along <see cref="AskedAcross"/>,
    /// in the body's model space (0 for nothing asked). And how far they still were out at the end of the frame, after
    /// everything else the engine wrote (see LinkEngine.CheckHeld).
    /// </summary>
    public float AskedOut, HeldOut;
    public Vector3 AskedAcross;

    /// <summary> For the log: when the held check last ran and last said something, and what it said. </summary>
    public float CheckedAt = -100f, HeldSaidAt = -100f, HeldSaidAsked, HeldSaidHeld;

    /// <summary> True while anything here still shows. </summary>
    public bool Active => Open > 0f || Bulge > 0f || Mouth > 0f || Hollow > 0f;
}

/// <summary> How much one body reacts by itself to what is in it, carried from frame to frame. </summary>
internal sealed partial class ReactState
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

    /// <summary>
    /// What the reaction asked this frame, in degrees: the back's arch, the head's turn (back and aside together) and
    /// the toes' curl. And what those joints still held at the end of the frame (see LinkEngine.CheckHeld).
    /// </summary>
    public float AskedBack, AskedHead, AskedToes, HeldBack, HeldHead, HeldToes;

    /// <summary> For the log: when the held check last ran and last said something, and the back it told of. </summary>
    public float CheckedAt = -100f, HeldSaidAt = -100f, HeldSaidAsked, HeldSaidHeld;

    /// <summary> How far this body is entered, 0 to about 1, without the setup's strength: for its face and its trembling, which go on with the reactions off. </summary>
    public float Entered;

    /// <summary> A plug meeting it at the base just now, 0 to 1 by how hard, fading within a moment. </summary>
    public float Knock;

    /// <summary> How much of its expression shows, 0 to 1, and how fast that changes. </summary>
    public float Face, FaceVelocity;

    /// <summary> How much it trembles, 0 to about 2 with the setup's strength in it, how fast that changes, and how long it has trembled, in seconds. </summary>
    public float Excite, ExciteVelocity, ExciteTime;

    /// <summary> Written to the log that it makes its face, or trembles, so each is said once until it stops. </summary>
    public bool FaceNoted, ExciteNoted;

    public bool Active => Level > 0f || Shiver > 0f || Face > 0f || Excite > 0f;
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

    /// <summary> A hand just at one of its places for adults, 0 to 1 by how firmly, fading within a moment: it trembles for it while it is excited. </summary>
    public float Sensitive;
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

    /// <summary>
    /// How far the edge of an opening moves out on either side at full opening, in metres on a body of usual size, for
    /// a plug of usual thickness and the "Opens" setting as it comes: about as far as such a plug is thick from its
    /// middle (a plug's skin lies some 1.5 cm out from its bones), so the edge goes round it instead of the plug
    /// showing through it. The bones on either side move further than that by as much as the edge follows them less
    /// (see <see cref="SideEdgeCarry"/>).
    /// </summary>
    public const float LabiaSkin = 0.014f, AnusSkin = 0.010f;

    /// <summary>
    /// How much of the skin the bones either side of an opening carry at the most, where the body's models were not
    /// measured: about a third, as on Rue+ (IVCS), on the outer lips. And the least share believed from a measure.
    /// The skin they carry most is kept within <see cref="SideSkinMost"/>.
    /// </summary>
    public const float SideCarry = 0.33f, SideCarryLeast = 0.15f;

    /// <summary>
    /// How much the edge of an opening follows the bones either side, where the body's models were not measured: on
    /// Rue+ the skin those bones move follows them 16 % on average, and the edge itself 10 to 25 %. And the least share
    /// believed from a measure.
    /// </summary>
    public const float SideEdgeCarry = 0.16f, SideEdgeLeast = 0.08f;

    /// <summary> The furthest the skin either side goes out, however thick the plug and however far the setting goes, in metres: for the edge, and for the skin the bones carry most. </summary>
    private const float SideSkinMost = 0.035f;

    /// <summary> The furthest the bones either side go out, in metres on a body of usual size. </summary>
    public const float SideBoneMost = 0.11f;

    /// <summary> How far the jaw opens for a plug of usual thickness, in degrees. </summary>
    public const float JawMost = 16f;

    /// <summary> How often at the most the log says how far something is open or out, in seconds. </summary>
    private const float AmountNoteEvery = 2f;

    /// <summary> How long a belly or throat has to stay flat before the log says so, in seconds: a plug going in and out is one bulge. </summary>
    private const float FlatFor = 1.5f;

    /// <summary> How often at the most the log says that an amount left the range it went back and forth in, in seconds. </summary>
    private const float SwingNoteEvery = 10f;

    // ---- what the plugs say ----

    /// <summary>
    /// After the plugs are worked out: tells each socket about the plug that counts there, lets it open or close,
    /// sees whether a base met the body, and works out how much each body is to react next step.
    /// </summary>
    private void SenseEntering(List<Member> members, bool enabled, float dt)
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
                e.AskedOut = 0f;
                e.PumpIn = e.PumpTip = 1f;
                FadeFill(member, e, dt);
            }
        }

        if (on)
        {
            foreach (var member in members)
            {
                foreach (var plug in member.Plugs)
                    Offer(plug);
            }

            // A plug in its climax swells: the socket it counts in opens and bulges with that (Climax.cs).
            foreach (var member in members)
            {
                foreach (var plug in member.Plugs)
                {
                    if (plug.Target is not { } socket || !ReferenceEquals(socket.Enter.Plug, plug))
                        continue;

                    var solver = plug.Solver;
                    OfferPump(plug, socket.Enter, solver.Length > 1e-6f ? solver.PathLength / (solver.Length * MathF.Max(solver.Stretch, 1e-3f)) : 0f);
                }
            }
        }

        foreach (var member in members)
        {
            foreach (var socket in member.Sockets)
            {
                FollowPump(socket.Enter, dt);
                Settle(socket, on, dt);
            }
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
            e.Girth = e.GirthOwn = Math.Clamp(solver.Girth, 0.25f, 4f);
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

        // The plug in it, or the body it is on, not drawn for a moment (made anew) while the plug keeps it: it stays
        // as open as it was, and is the same opening with the same plug once both are back.
        if (on && e.Plug == null && e.LastPlug is { Unseen: true } kept && ReferenceEquals(kept.Target, socket))
            return;

        var ready = on && socket.Setup.Enabled && socket.Found && socket.Owner.Ready && !socket.Owner.NoAdult;

        // Another plug, or none: what was measured of the last one says nothing about this one.
        if (!ReferenceEquals(e.Plug, e.LastPlug))
        {
            e.LastDepth = e.LastOutside = -1f;
            e.Approach = 0f;
            e.Armed = false;
            e.WasShare = e.Share;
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
                want = MouthOpening(socket, socket.Setup.Kind == SocketKind.Ring ? 1f : OpenAtEntrance + (1f - OpenAtEntrance) * e.Full);
            want = MathF.Max(want, Anticipation * (1f - DeformMath.SmoothStep(0f, AnticipateFrom, e.Gap)));
            if (e.Light)
                want *= 0.5f;
            want *= e.Strength;
        }

        e.Open = DeformMath.Ease(e.Open, want, ref e.OpenVelocity, dt, want > e.Open ? OpenTime : CloseTime);
        e.DriveMix = DeformMath.Ease(e.DriveMix, OpensBySelf(socket) ? 1f : 0f, ref e.DriveVelocity, dt, 0.3f);
        SettleMouth(socket, ready, dt);

        // Shut again: the next time it opens is told anew. A plug that lets go and takes hold again before then is
        // still the same opening.
        if (e.Open <= 0f)
        {
            e.OpeningNoted = false;
            e.SaidOpenBefore = e.OpenLow = e.OpenHigh = 0f;
            if (e.SaidOpen > 0f)
            {
                e.SaidOpen = 0f;
                Note?.Invoke($"{socket.Owner.Label} \"{socket.Setup.Name}\" has closed again");
            }
        }

        CheckImpact(socket, ready, dt);
        SettleBulge(socket, ready, dt);

        // Flat again for a moment, not just between two thrusts: the next bulge is told anew.
        e.FlatFor = e.Bulge > 0f ? 0f : e.FlatFor + dt;
        if (e.FlatFor < FlatFor)
            return;

        e.BulgeNoted = false;
        e.SaidBulgeBefore = e.BulgeLow = e.BulgeHigh = 0f;
        if (e.SaidBulge > 0f)
        {
            e.SaidBulge = 0f;
            Note?.Invoke($"{socket.Owner.Label} \"{socket.Setup.Name}\": the {(InThroat(socket) ? "throat" : "belly")} is flat again");
        }
    }

    // ---- the socket opens ----

    /// <summary> The bones on either side of a ready-made opening that move apart as it opens: left, then right, and how far their skin goes out. </summary>
    private static (string Left, string Right, float Skin)? OpeningSides(SocketState socket) => socket.Setup.Template switch
    {
        PartTemplates.Vagina => ("iv_inshin_l", "iv_inshin_r", LabiaSkin),
        PartTemplates.Anus => ("iv_koumon_l", "iv_koumon_r", AnusSkin),
        _ => null,
    };

    /// <summary>
    /// How far the "Opens" setting takes the sides apart against how it comes: 1 at its usual 25 %, twice as far at
    /// its most, none at 0.
    /// </summary>
    public static float OpeningFactor(SocketSetup socket) => MathF.Sqrt(Math.Clamp(PartTemplates.GetOpening(socket) / 0.25f, 0f, 4f));

    /// <summary>
    /// How much of the skin a bone of this body carries at the most, as measured from the models it shows (see
    /// <see cref="BodySurface.TryCarry"/>), never less than <paramref name="least"/>; <paramref name="fallback"/> where
    /// that was not measured or no shown model carries it.
    /// </summary>
    internal static float CarryOf(Member member, string bone, float fallback, float least)
    {
        var surface = member.Surface;
        return surface != null && surface.TryCarry(bone, out var most) && most > 0f ? Math.Clamp(most, least, 1f) : fallback;
    }

    /// <summary>
    /// How much the edge of an opening follows the bone beside it: what that bone carries on average of the skin it
    /// moves, as measured from the body's models, never less than <see cref="SideEdgeLeast"/>; <see cref="SideEdgeCarry"/>
    /// where that was not measured.
    /// </summary>
    internal static float EdgeCarryOf(Member member, string bone)
    {
        var surface = member.Surface;
        return surface != null && surface.TryTypical(bone, out var typical) && typical > 0f ? Math.Clamp(typical, SideEdgeLeast, 1f) : SideEdgeCarry;
    }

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

        // The edge either side goes out by so much, about as far as the plug is thick; the bones go as much further as
        // the edge follows them less, but not so far that the skin they carry most goes further than it may.
        var across = l.Pos - r.Pos;
        var side = across.LengthSquared() > 1e-10f ? Vector3.Normalize(across) : BodyFrame.Of(editor).Side;
        var skin = MathF.Min(sides.Skin * level * OpeningFactor(socket.Setup) * Math.Clamp(e.Girth, 0.6f, 1.8f), SideSkinMost);
        if (skin <= 1e-6f)
            return;

        var outLeft = SideOut(socket.Owner, sides.Left, skin);
        var outRight = SideOut(socket.Owner, sides.Right, skin);
        var movedLeft = new Xform(l.Pos + side * outLeft, l.Rot, l.Scale);
        var movedRight = new Xform(r.Pos - side * outRight, r.Rot, r.Scale);
        if (!PoseEditor.CanWrite(movedLeft) || !PoseEditor.CanWrite(movedRight))
            return;

        // With what hangs on them: some skeletons carry the lips on bones of their own below these.
        editor.MoveSubtree(left, l.Pos, movedLeft.Pos, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
        editor.MoveSubtree(right, r.Pos, movedRight.Pos, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
        e.AskedOut = 0.5f * (outLeft + outRight);
        e.AskedAcross = side;
        NoteOpening(socket, sides);

        // The socket's own bone widened before this (UpdateSocket): by how much, for the log.
        var widened = 0f;
        if (socket.Bone.Valid && editor.TryGet(socket.Bone, out var own) && editor.TryGetUnwritten(socket.Bone, out var before) && before.Scale.X > 1e-6f)
            widened = own.Scale.X / before.Scale.X - 1f;

        var edge = 0.5f * (EdgeCarryOf(socket.Owner, sides.Left) + EdgeCarryOf(socket.Owner, sides.Right));
        var shown = 2f * e.AskedOut * edge * 100f;
        if (SayAmount(ref e.SaidOpen, ref e.SaidOpenAt, ref e.SaidOpenBefore, ref e.OpenLow, ref e.OpenHigh, shown, e.OpenVelocity, "cm across", out var swing))
            Note?.Invoke(swing != null
                ? $"{socket.Owner.Label} \"{socket.Setup.Name}\" opens and closes with the plug's moves, {swing}; told again when that changes"
                : $"{socket.Owner.Label} \"{socket.Setup.Name}\" opens {shown:F1} cm across at its edge: {sides.Left} and {sides.Right} each {e.AskedOut * 100f:F1} cm out, "
                  + $"the edge following them {edge * 100f:F0} %{(socket.Owner.Surface?.TryTypical(sides.Left, out _) == true ? " (measured)" : " (not measured, as on Rue+)")}"
                  + (widened > 0.001f ? $"; {socket.Setup.Bone} {widened * 100f:F0} % wider" : string.Empty));
    }

    /// <summary> How far a bone beside an opening goes out for its edge to go out by <paramref name="skin"/>, in the body's model space. </summary>
    private static float SideOut(Member owner, string bone, float skin)
    {
        var edge = EdgeCarryOf(owner, bone);
        var most = CarryOf(owner, bone, SideCarry, SideCarryLeast);
        return MathF.Min(MathF.Min(skin / edge, SideSkinMost / most), SideBoneMost);
    }

    /// <summary>
    /// True when it is time to say how far something opened or bulged: once it has settled there, when that is a change
    /// worth a line (a quarter more or less than what was said last, and at least two millimetres or degrees), at most
    /// every <see cref="AmountNoteEvery"/> seconds. What is said is what was written to the bones this frame. An amount
    /// that comes back to about what was said before the last is a loop (a plug going in and out): that is told once as
    /// a range (<paramref name="swing"/>), and then nothing more while it stays within it, so a thrust that goes on for
    /// minutes does not fill the log.
    /// </summary>
    private bool SayAmount(ref float said, ref float saidAt, ref float before, ref float low, ref float high, float amount, float pace, string unit, out string? swing)
    {
        swing = null;
        if (Note == null || amount < 0.2f || MathF.Abs(pace) > 0.08f)
            return false;

        if (high > 0f)
        {
            if (amount >= low / 1.25f - 0.2f && amount <= high * 1.25f + 0.2f)
                return false;

            // Out of the range it went back and forth in: said as it is, now and then at the most.
            if (enterClock - saidAt < SwingNoteEvery)
                return false;

            (low, high, before, said, saidAt) = (0f, 0f, 0f, amount, enterClock);
            return true;
        }

        if (enterClock - saidAt < AmountNoteEvery || (said > 0f && !Changed(said, amount)))
            return false;

        if (before > 0f && !Changed(before, amount))
        {
            low = MathF.Min(amount, MathF.Min(said, before));
            high = MathF.Max(amount, MathF.Max(said, before));
            swing = $"between {low:F1} and {high:F1} {unit}";
        }

        (before, said, saidAt) = (said, amount, enterClock);
        return true;

        static bool Changed(float was, float now) => MathF.Abs(now - was) >= MathF.Max(0.2f, 0.25f * was);
    }

    private void NoteOpening(SocketState socket, (string Left, string Right, float Skin)? sides)
    {
        if (socket.Enter.OpeningNoted)
            return;

        socket.Enter.OpeningNoted = true;
        Note?.Invoke(sides is { } found
            ? $"{socket.Owner.Label} \"{socket.Setup.Name}\" opens: {found.Left} and {found.Right} move apart, {socket.Setup.Bone} widens"
            : $"{socket.Owner.Label} \"{socket.Setup.Name}\" opens: this body has no side bones there, only {socket.Setup.Bone} widens");
    }

    /// <summary>
    /// Before the plugs: a mouth that opens by itself drops its jaw, as far as it is open. While a plug is in it the mouth
    /// face (MouthFace.cs) takes the jaw over as far as it shows, and goes round the plug. Returns true when it moved.
    /// </summary>
    private bool WriteJaw(Member member, PoseEditor editor, in BodyFrame body)
    {
        var moved = false;
        foreach (var socket in member.Sockets)
        {
            var e = socket.Enter;
            if (socket.Setup.Template != PartTemplates.Mouth)
                continue;

            var level = e.Open * e.DriveMix * socket.Weight;
            var mouth = MouthShows(socket);
            if (level <= 1e-4f && mouth <= 1e-4f)
                continue;

            var jaw = editor.Find("j_f_ago");
            if (!jaw.Valid || !editor.TryGet(jaw, out var now))
            {
                moved |= mouth > 1e-4f && WriteMouthFace(member, socket, editor, BodyFrame.OfFace(editor, body), mouth, BoneRef.None, default, Quaternion.Identity, 0f);
                continue;
            }

            var face = BodyFrame.OfFace(editor, body);
            var plain = JawMost * DeformMath.RadiansPerDegree * level * Math.Clamp(e.Girth, 0.6f, 1.5f);
            var angle = mouth > 1e-4f ? plain + (MouthJaw(socket, editor, face, jaw, now.Pos) - plain) * mouth : plain;
            var turn = Quaternion.CreateFromAxisAngle(face.Side, angle);
            editor.MoveSubtree(jaw, now.Pos, now.Pos, turn, includeSelf: true, exclude: BoneRef.None);
            moved = true;
            if (!e.OpeningNoted)
            {
                e.OpeningNoted = true;
                Note?.Invoke($"{member.Label} \"{socket.Setup.Name}\" opens: the jaw (j_f_ago) drops");
            }

            var degrees = angle / DeformMath.RadiansPerDegree;
            if (SayAmount(ref e.SaidOpen, ref e.SaidOpenAt, ref e.SaidOpenBefore, ref e.OpenLow, ref e.OpenHigh, degrees, e.OpenVelocity, "degrees", out var swing))
                Note?.Invoke(swing != null
                    ? $"{member.Label} \"{socket.Setup.Name}\": the jaw opens and closes with the plug's moves, {swing}; told again when that changes"
                    : $"{member.Label} \"{socket.Setup.Name}\" opens: the jaw drops {degrees:F0} degrees");

            if (mouth > 1e-4f)
                WriteMouthFace(member, socket, editor, face, mouth, jaw, now.Pos, turn, angle - plain);
        }

        return moved;
    }
}
