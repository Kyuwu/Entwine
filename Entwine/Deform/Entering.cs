using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> One socket as something comes into it: what the plugs say this frame, and what is carried from frame to frame. </summary>
internal sealed partial class EnterState
{
    /// <summary> The plug that counts: the one furthest in, or failing that the one whose tip is nearest. </summary>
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

    /// <summary> How thick the plug is at the entrance, 1 for a bone of usual size. </summary>
    public float Girth = 1f;

    /// <summary> Half as wide as the plug is where it passes the entrance, in the socket's own body's model space, eased; for an opening that fits what is in it. </summary>
    public float FitHalf;

    /// <summary> The plug's tip and base, and the way in, in the socket's own body's model space. </summary>
    public Vector3 TipModel, BaseModel, InwardModel;

    /// <summary> The plug is a tongue: the jaw opens a little for it, and nothing else happens. </summary>
    public bool Light;

    /// <summary> How far the socket is open, 0 to about 1, and how fast that changes. </summary>
    public float Open, OpenVelocity;

    /// <summary> How much the opening drives the socket's own widening instead of plain depth, 0 to 1, eased so switching never jumps. </summary>
    public float DriveMix, DriveVelocity;

    /// <summary> How fast the plug goes in and out, in metres a second, smoothed. </summary>
    public float Motion;

    /// <summary> Last frame's depth, in metres, and the plug it was of; below 0 for none. </summary>
    public float LastDepth = -1f;
    public PlugState? LastPlug;

    /// <summary> For the log: hits since the last line about them, the hardest of them, and when that line was (long ago for none yet in this link). </summary>
    public int ImpactCount;
    public float ImpactHardest, ImpactNoted = -100f;

    /// <summary> How big the bulge is, eased, and where it is, following the tip, in the socket's own body's model space. </summary>
    public float Bulge, BulgeVelocity;
    public Vector3 BulgeAt, BulgeAtVelocity;
    public bool BulgeSet;

    /// <summary> How many loads the body holds, on the one opening that says so for its belly (LinkEngine.SayHolds); said anew each frame, 0 for none. </summary>
    public float Holds;

    /// <summary> How many loads this very opening holds with no plug keeping them in: it stays a little open for them. Said anew each frame as well. </summary>
    public float Filled;

    /// <summary> How big the bulge is that stays for what it holds, with nothing in as well: eased, in full bulges. And the log said so. </summary>
    public float Stays, StaysVelocity;
    public bool StaysNoted;

    /// <summary> How much of the plug was in last frame: a deep entry is told by crossing a share. </summary>
    public float WasShare;

    /// <summary> The bones that open and bulge here were written to the log since it was last shut and flat. </summary>
    public bool OpeningNoted, BulgeNoted;

    /// <summary> What the log said last of how far it is open and how far the belly or throat is out, and when: 0 for nothing said since it was last shut. </summary>
    public float SaidOpen, SaidBulge, SaidOpenAt = -100f, SaidBulgeAt = -100f;

    /// <summary> The amount said before the last one, and the range a loop goes back and forth in once that was told (0 for none): see LinkEngine.SayAmount. </summary>
    public float SaidOpenBefore, SaidBulgeBefore, OpenLow, OpenHigh, BulgeLow, BulgeHigh;

    /// <summary> How long the belly or throat has been flat, in seconds. </summary>
    public float FlatFor = 10f;

    /// <summary> What the opening asked of the bones either side this frame: how far each went out along <see cref="AskedAcross"/>, in the body's model space (0 for nothing asked). </summary>
    public float AskedOut, HeldOut;
    public Vector3 AskedAcross;

    /// <summary> For the guide lines: how far the edge of the opening is out either side this frame, in metres in the world, and the way across it there. 0 while nothing spreads it. </summary>
    public float SpreadWorld;
    public Vector3 SpreadAcrossWorld;

    /// <summary> For the log: when the held check last ran and last said something, and what it said. </summary>
    public float CheckedAt = -100f, HeldSaidAt = -100f, HeldSaidAsked, HeldSaidHeld;

    /// <summary> True while anything here still shows. </summary>
    public bool Active => Open > 0f || Bulge > 0f || Stays > 0f || Mouth > 0f || Hollow > 0f;
}

/// <summary> How much one body reacts by itself to what is in it, carried from frame to frame. </summary>
internal sealed partial class ReactState
{
    /// <summary> How much to react, from what its sockets and plugs did in the last step; the setup's strength is in it. </summary>
    public float Want;

    /// <summary> How much it reacts now, eased toward <see cref="Want"/>, and how fast that changes. </summary>
    public float Level, LevelVelocity;

    /// <summary> The socket it reacts for is on the hips: the hips and thighs take part. </summary>
    public bool Hips;

    /// <summary> How much the hips and thighs take part, 0 to 1, eased so they never stop all at once. </summary>
    public float HipShare, HipVelocity;

    /// <summary> Where the socket is, and which way the plug comes from, in this body's model space: the hips tilt so the socket goes to meet it. </summary>
    public Vector3 Socket, Toward;

    /// <summary> Which way the hips tilt, -1 to 1, eased so it never flips. </summary>
    public float Tilt, TiltVelocity;

    /// <summary> A short shiver, 0 to 1, fading by itself; how long it has gone on, and how long since the last one began. </summary>
    public float Shiver, ShiverTime, SinceShiver = 10f;

    /// <summary> Written to the log that it reacts, so it is said once until it stops. </summary>
    public bool Noted;

    /// <summary> How far this body is entered, 0 to about 1, without the setup's strength: for its face and its trembling, which go on with the reactions off. </summary>
    public float Entered;

    /// <summary> <see cref="Entered"/> is of a hand at one of its places for adults, not of something in it. </summary>
    public bool Touched;

    /// <summary> How pleased its face is with a hand at its ears or its tail, eased, and how fast that changes. </summary>
    public float Pleased, PleasedVelocity;

    /// <summary> A plug meeting it at the base just now, 0 to 1 by how hard, fading within a moment. </summary>
    public float Knock;

    /// <summary> How much of its expression shows, 0 to 1, and how fast that changes. </summary>
    public float Face, FaceVelocity;

    /// <summary> How much of the face it keeps on shows, the setup's strength in it, and which face that is: a new one comes once the old one is gone. </summary>
    public float Held, HeldVelocity;
    public string HeldShown = string.Empty;

    /// <summary> How much it trembles, 0 to about 2 with the setup's strength in it, how fast that changes, and how long it has trembled, in seconds. </summary>
    public float Excite, ExciteVelocity, ExciteTime;

    /// <summary> Written to the log that it makes its face, or trembles, so each is said once until it stops. </summary>
    public bool FaceNoted, ExciteNoted;

    public bool Active => Level > 0f || Shiver > 0f || Face > 0f || Excite > 0f || Held > 0f;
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

    /// <summary> A hand is at its ears, or at its tail, 0 to 1, fading within a moment: they twitch and sway, and it looks pleased. </summary>
    public float EarsFelt, TailFelt;

    /// <summary> How long ago a pet last landed on its ears and on its tail, in seconds: each twitches anew with it. </summary>
    public float EarsSince = 10f, TailSince = 10f;

    /// <summary> How long its tail has swayed, in seconds: it goes on from where it was. </summary>
    public float TailClock;
}

/// <summary> One stroke of a plug landing on a body, as hard as the body takes it, for the checks and for whoever wants to show it. </summary>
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

    /// <summary> The face's own: across between the cheeks (or ears), up as the head is turned; where that cannot be told, up along the neck. </summary>
    public static BodyFrame OfFace(PoseEditor editor, in BodyFrame body)
    {
        var side = Between(editor, "j_f_hoho_r", "j_f_hoho_l") ?? Between(editor, "j_mimi_r", "j_mimi_l") ?? body.Side;
        var up = HeadUp(editor) ?? Between(editor, "j_kubi", "j_kao") ?? body.Up;
        return Made(side, up);
    }

    /// <summary> The way the top of the head points: straight up in the skeleton's own pose at rest, turned as the head bone is turned now. </summary>
    public static Vector3? HeadUp(PoseEditor editor)
    {
        var head = editor.Find("j_kao");
        if (!head.Valid || !editor.TryGet(head, out var now) || !editor.TryGetRestModelTurn(head, out var rest))
            return null;

        var up = Vector3.Transform(Vector3.UnitY, Quaternion.Normalize(now.Rot) * Quaternion.Inverse(rest));
        return float.IsFinite(up.X + up.Y + up.Z) && up.LengthSquared() > 0.25f ? Vector3.Normalize(up) : null;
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
    /// <summary> What bodies do by themselves as something goes into them: opening, jiggling with each stroke, bulging and moving a little. </summary>
    public bool AutoReactions { get; set; } = true;

    /// <summary> The strokes that landed on a body in the last step: each at its deepest point. </summary>
    public readonly List<EnterImpact> Impacts = new();

    /// <summary> Seconds the engine has stepped, for the log. </summary>
    private float enterClock;

    /// <summary> How far a socket opens before anything is in, at the most, as a share of its full opening; and from how far off the tip it begins, in metres. </summary>
    public const float Anticipation = 0.3f, AnticipateFrom = 0.04f;

    /// <summary> How far open a socket is with a plug just in, as a share of its full opening; deeper in, it goes to full. </summary>
    public const float OpenAtEntrance = 0.65f;

    /// <summary> How long a socket takes to open, and to close again after, in seconds. </summary>
    public const float OpenTime = 0.18f, CloseTime = 1.2f;

    /// <summary> How far a vagina or anus stays open while it is full of loads, as a share of its full opening. </summary>
    public const float OpenWhileFull = 0.18f;

    /// <summary> How far the edge of an opening is from its middle now, opened as it is this frame, in the world (m). </summary>
    public static float OpenHalfOf(SocketState socket) => socket.EdgeHalfWorld + socket.Enter.SpreadWorld;

    /// <summary> How far an opening stays open for the loads it holds: most of that at one load, all of it from two. None with "Stays while full" at 0. </summary>
    public static float StaysOpenFor(SocketSetup setup, float loads)
        => setup is { BulgeStays: > 0f, Template: PartTemplates.Vagina or PartTemplates.Anus } && loads > 0f && float.IsFinite(loads) ? OpenWhileFull * MathF.Tanh(loads) : 0f;

    /// <summary> How far the edge of an opening moves out on either side at full opening. </summary>
    public const float LabiaSkin = 0.014f, AnusSkin = 0.010f;

    /// <summary> How much of the skin the bones either side of an opening carry at the most, where the body's models were not measured. </summary>
    public const float SideCarry = 0.33f, SideCarryLeast = 0.15f;

    /// <summary> How much the edge of an opening follows the bones either side, where the body's models were not measured. </summary>
    public const float SideEdgeCarry = 0.16f, SideEdgeLeast = 0.08f;

    /// <summary> The furthest the skin either side goes out, however thick the plug and however far the setting goes, in metres: for the edge, and for the skin the bones carry most. </summary>
    private const float SideSkinMost = 0.035f;

    /// <summary> The furthest the bones either side go out, in metres on a body of usual size. </summary>
    public const float SideBoneMost = 0.11f;

    /// <summary> An opening that fits what is in it: how far its edge is taken to be from its middle at rest where its skin was not measured, in metres. </summary>
    public const float FitRestHalf = 0.003f, FitTime = 0.08f;

    /// <summary> How far the jaw opens for a plug of usual thickness, in degrees. </summary>
    public const float JawMost = 16f;

    /// <summary> How often at the most the log says how far something is open or out, in seconds. </summary>
    private const float AmountNoteEvery = 2f;

    /// <summary> How long a belly or throat has to stay flat before the log says so, in seconds: a plug going in and out is one bulge. </summary>
    private const float FlatFor = 1.5f;

    /// <summary> How often at the most the log says that an amount left the range it went back and forth in, in seconds. </summary>
    private const float SwingNoteEvery = 10f;

    /// <summary> After the plugs are worked out: tells each socket about the plug that counts there. </summary>
    private void SenseEntering(List<Member> members, bool enabled, float dt)
    {
        enterClock += dt;
        var on = enabled && AllowAdult && AutoReactions;

        foreach (var member in members)
        {
            foreach (var socket in member.Sockets)
            {
                var e = socket.Enter;
                e.Plug = e.Beside = null;
                e.Strength = e.Depth = e.Share = e.Full = e.Outside = e.Length = 0f;
                e.Gap = float.MaxValue;
                e.Light = false;
                e.AskedOut = e.SpreadWorld = 0f;
                socket.RimCount = 0;
                e.PumpIn = e.PumpTip = 1f;
                FadeFill(member, e, dt);
            }
        }

        if (on)
        {
            foreach (var member in members)
            {
                foreach (var plug in member.Plugs)
                {
                    Offer(plug);
                    if (plug.OutOf is { } beside && plug.OutSolved && plug.OutWeight >= OutCounts && !member.NoAdult)
                        beside.Enter.Beside = plug;
                }
            }

            // The floating friends', bent into the user's own openings just before: taken as a person's plug is, by no body of the scene.
            foreach (var member in members)
            {
                foreach (var friend in member.Friends)
                {
                    if (friend is { Plug: { } theirs, At.Taken: false } && friend.ShapeStep == stepCount)
                        Offer(theirs);
                }
            }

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
                Settle(socket, on, members, dt);
            }
        }

        foreach (var member in members)
            WantReactions(member, on);
    }

    /// <summary> A plug tells the socket it is linked with how far it is in, if it counts for more there than any other so far. Gliding over to another socket, it tells each of the two
    /// as much of it as the glide shows there. </summary>
    private static void Offer(PlugState plug)
    {
        var owner = plug.Owner;
        if (plug.Target is not { } socket || !plug.Solved || plug.Weight <= 0f || owner.NoAdult || !owner.Ready || owner.Editor is not { } plugEditor)
            return;

        var shown = Glided(plug);
        OfferTo(plug, socket, plug.Solver, plug.SwapFrom != null ? plug.ToFull : plug.DepthFraction, plug.Weight * shown, plugEditor);
        if (plug.SwapFrom is { } leaving && shown < 1f)
            OfferTo(plug, leaving, plug.SwapSolver, plug.FromFull, plug.Weight * (1f - shown), plugEditor);
    }

    /// <summary> The same for one socket, by one solve, at a strength. </summary>
    private static void OfferTo(PlugState plug, SocketState socket, PlugSolver solver, float full, float strength, PoseEditor plugEditor)
    {
        var body = socket.Owner;
        if (strength <= 0f || body.NoAdult || !body.Ready || body.Editor is not { } editor || !socket.Found)
            return;

        var metres = plugEditor.WorldPerModel;
        var depth = solver.Depth * metres;
        var gap = MathF.Max(solver.PathLength - solver.Length * solver.Stretch, 0f) * metres;

        var e = socket.Enter;
        if (e.Plug != null && (depth * strength < e.Depth * e.Strength || (depth <= 0f && e.Depth <= 0f && gap >= e.Gap)))
            return;

        e.Plug = plug;
        e.Strength = Math.Clamp(strength, 0f, 1f);
        e.Depth = depth;
        e.Length = solver.Length * metres;
        e.Share = solver.Length > 1e-6f ? Math.Clamp(solver.Depth / solver.Length, 0f, 1f) : 0f;
        e.Full = Math.Clamp(full, 0f, 1f);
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

    private void Settle(SocketState socket, bool on, List<Member> members, float dt)
    {
        var e = socket.Enter;

        if (on && e.Plug == null && e.LastPlug is { Unseen: true } kept && ReferenceEquals(kept.Target, socket))
        {
            // Kept while its body is still here and still has it: a plug taken out of its body's setup meanwhile is as gone as a body that left.
            var here = Contains(members, kept.Owner);
            if (here && kept.Owner.Plugs.Contains(kept))
                return;

            Note?.Invoke($"{kept.Owner.Label} \"{kept.Setup.Name}\" let go of {socket.Owner.Label} \"{socket.Setup.Name}\": {kept.Owner.Label} {(here ? "has it no more" : "left the scene")} while drawn anew");
            kept.Unseen = false;
            Take(kept, null);
        }

        var ready = on && socket.Setup.Enabled && socket.Found && socket.Owner.Ready && !socket.Owner.NoAdult;

        if (!ReferenceEquals(e.Plug, e.LastPlug))
        {
            e.LastDepth = -1f;
            e.WasShare = PoseShare(e);
            e.ImpactCount = 0;
            e.ImpactHardest = 0f;
            e.ImpactNoted = -100f;
            e.LastPlug = e.Plug;
        }

        // How fast it goes in and out is by the animation as well: what the hips have gone along with the strokes is not taken off it.
        var shown = AsPosed(e).Depth * e.Strength;
        if (e.Plug != null && e.LastDepth >= 0f && dt > 0f)
            e.Motion += (MathF.Abs(shown - e.LastDepth) / dt - e.Motion) * (1f - MathF.Exp(-dt / 0.25f));
        else
            e.Motion *= MathF.Exp(-dt / 0.3f);
        e.LastDepth = e.Plug != null ? shown : -1f;

        e.Fingers = FingersIn(socket, ready);
        var (want, tight) = (0f, 0f);
        if (e.Fingers)
        {
            var full = OpenAtEntrance + (1f - OpenAtEntrance) * e.FingerFull;
            want = (socket.Setup.Template == PartTemplates.Mouth ? MouthOpening(socket, full, e.FingerDepth) : full) * e.FingerStrength;
            e.Girth = e.GirthOwn = FingerGirth;
            if (socket.Setup.OpenToFit && socket.Owner.Editor is { } body)
            {
                var half = e.FingerHalf / MathF.Max(body.WorldPerModel, 1e-4f);
                if (float.IsFinite(half))
                    e.FitHalf = e.FitHalf <= 0f ? half : e.FitHalf + (half - e.FitHalf) * (1f - MathF.Exp(-dt / FitTime));
            }
        }
        else if (ready && e.Plug != null)
        {
            if (e.Depth > 0f)
                want = MouthOpening(socket, socket.Setup.Kind == SocketKind.Ring ? 1f : OpenAtEntrance + (1f - OpenAtEntrance) * e.Full);
            want = MathF.Max(want, Anticipation * (1f - DeformMath.SmoothStep(0f, AnticipateFrom, e.Gap)));
            if (e.Light)
                want *= 0.5f;
            want *= e.Strength;

            // Glided into just now, it is tight at first: it opens less and slower until the plug has broken in.
            tight = Tightness(e.Plug, socket);
            want *= 1f - BreakOpens * tight;
        }

        // Full of loads it stays a little open with nothing in, until they have run out. Not while a body that takes no part is near.
        if (ready && socket.Owner.KeptOut == KeptOut.No && StaysOpenFor(socket.Setup, e.Filled) is > 0f and var forLoads)
        {
            want = MathF.Max(want, forLoads);

            // One that fits what is in it, where nothing was seen to go in: as wide as for a plug of usual thickness.
            if (socket.Setup.OpenToFit && e.FitHalf <= 0f && e.Plug == null && !e.Fingers)
                e.FitHalf = ShaftRadiusUsual;
        }

        e.Open = DeformMath.Ease(e.Open, want, ref e.OpenVelocity, dt, want > e.Open ? OpenTime * (1f + BreakSlower * tight) : CloseTime);

        if (!e.Fingers && ready && e.Plug is { } passing && socket.Setup.OpenToFit && socket.Owner.Editor is { } own)
        {
            var half = RadiusAtEntrance(passing, e.Outside, e.Girth) * (1f - BreakSqueeze * tight) / MathF.Max(own.WorldPerModel, 1e-4f);
            if (float.IsFinite(half))
                e.FitHalf = e.FitHalf <= 0f ? half : e.FitHalf + (half - e.FitHalf) * (1f - MathF.Exp(-dt / FitTime));
        }
        e.DriveMix = DeformMath.Ease(e.DriveMix, OpensBySelf(socket) ? 1f : 0f, ref e.DriveVelocity, dt, 0.3f);
        SettleMouth(socket, ready, dt);

        if (e.Open <= 0f)
        {
            e.FitHalf = 0f;
            e.OpeningNoted = false;
            e.SaidOpenBefore = e.OpenLow = e.OpenHigh = 0f;
            if (e.SaidOpen > 0f)
            {
                e.SaidOpen = 0f;
                Note?.Invoke($"{socket.Owner.Label} \"{socket.Setup.Name}\" has closed again");
            }
        }

        SettleBulge(socket, ready, dt);
        if (e.Stays > 0f != e.StaysNoted)
        {
            e.StaysNoted = e.Stays > 0f;
            if (e.StaysNoted)
                Note?.Invoke($"{socket.Owner.Label} \"{socket.Setup.Name}\" holds {e.Holds:F1} loads: {StaysFor(socket.Setup, e.Holds) * 100f:F0} % of a bulge stays on the belly, less as it runs out");
        }

        e.FlatFor = e.Bulge > 0f || e.Stays > 0f ? 0f : e.FlatFor + dt;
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

    /// <summary> The bones on either side of a ready-made opening that move apart as it opens: left, then right, and how far their skin goes out. </summary>
    private static (string Left, string Right, float Skin)? OpeningSides(SocketState socket) => socket.Setup.Template switch
    {
        PartTemplates.Vagina => ("iv_inshin_l", "iv_inshin_r", LabiaSkin),
        PartTemplates.Anus => ("iv_koumon_l", "iv_koumon_r", AnusSkin),
        _ => null,
    };

    /// <summary> How far the "Opens" setting takes the sides apart against how it comes: 1 at its usual 25 %, twice as far at its most, none at 0. </summary>
    public static float OpeningFactor(SocketSetup socket) => MathF.Sqrt(Math.Clamp(PartTemplates.GetOpening(socket) / 0.25f, 0f, 4f));

    /// <summary> How much of the skin a bone of this body carries at the most. </summary>
    internal static float CarryOf(Member member, string bone, float fallback, float least)
    {
        var surface = member.Surface;
        return surface != null && surface.TryCarry(bone, out var most) && most > 0f ? Math.Clamp(most, least, 1f) : fallback;
    }

    /// <summary> How much the edge of an opening follows the bone beside it: what that bone carries on average of the skin it moves. </summary>
    internal static float EdgeCarryOf(Member member, string bone)
    {
        var surface = member.Surface;
        return surface != null && surface.TryTypical(bone, out var typical) && typical > 0f ? Math.Clamp(typical, SideEdgeLeast, 1f) : SideEdgeCarry;
    }

    /// <summary> Set by the host while the guide lines show the openings: only then is the skin round them worked out. </summary>
    public bool WantRims { get; set; }

    private Xform[] rimBones = new Xform[16];

    /// <summary> At the end of a frame, after everything that moves a bone: where the edge of each opening a plug is at lies now. </summary>
    private void ReadRims(List<Member> members)
    {
        if (!WantRims)
            return;

        foreach (var member in members)
        {
            if (member.Editor is not { } editor || member.Surface is not { } surface || surface.RimCount == 0 || !member.Ready || member.NoAdult)
                continue;

            foreach (var socket in member.Sockets)
            {
                if (socket.Enter.Plug == null || !socket.Found || !surface.TryRim(socket.Setup.Template, out var rim))
                    continue;

                if (rimBones.Length < rim.Bones.Length)
                    rimBones = new Xform[rim.Bones.Length];

                var read = true;
                for (var i = 0; i < rim.Bones.Length && read; i++)
                {
                    var bone = editor.Find(rim.Bones[i]);
                    read = bone.Valid && editor.TryGet(bone, out rimBones[i]);
                }

                if (!read)
                    continue;

                var count = Math.Min(rim.Count, socket.RimWorld.Length);
                rim.Place(rimBones.AsSpan(0, rim.Bones.Length), socket.RimWorld.AsSpan(0, count));
                var whole = true;
                for (var i = 0; i < count; i++)
                {
                    socket.RimWorld[i] = editor.ToWorld(socket.RimWorld[i]);
                    whole &= float.IsFinite(socket.RimWorld[i].X + socket.RimWorld[i].Y + socket.RimWorld[i].Z);
                }

                socket.RimCount = whole ? count : 0;

                if (whole && !ReferenceEquals(socket.RimSaid, rim))
                {
                    socket.RimSaid = rim;
                    var apart = SurfaceMeasure.SidesApart(rim, socket.RimWorld.AsSpan(0, count), out var between);
                    Note?.Invoke($"{member.Label} \"{socket.Setup.Name}\": guide lines show its edge as the skin has it: {count} points, its two sides {apart * 100f:F1} cm apart now, "
                                 + $"its middle {Vector3.Distance(between, socket.WorldPos) * 100f:F1} cm from the spot plugs aim for");
                }
            }
        }
    }

    /// <summary> After the socket's own reactions: the two sides of a ready-made opening move apart, as far as it is open, as thick as the plug is and as far as its "Opens" setting says. </summary>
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
        var fits = socket.Setup.OpenToFit && e.FitHalf > 0f;
        var (fitCarry, fitRest, fitSkin) = FitEdge(socket, sides);
        float skin;
        if (fits)
        {
            var open = Math.Clamp(e.Open / OpenAtEntrance, 0f, 1f) * e.DriveMix * socket.Weight;
            var wide = e.FitHalf * Math.Clamp(socket.Setup.FitWidth, CharacterSetup.MinFitWidth, CharacterSetup.MaxFitWidth);
            skin = MathF.Min(MathF.Max(wide - fitRest, 0f) * open, SideSkinMost);
        }
        else
        {
            skin = MathF.Min(sides.Skin * level * OpeningFactor(socket.Setup) * Math.Clamp(e.Girth, 0.6f, 1.8f), SideSkinMost);
        }

        if (skin <= 1e-6f)
            return;

        var outLeft = fits ? SideOut(socket.Owner, sides.Left, skin, fitCarry) : SideOut(socket.Owner, sides.Left, skin);
        var outRight = fits ? SideOut(socket.Owner, sides.Right, skin, fitCarry) : SideOut(socket.Owner, sides.Right, skin);
        var movedLeft = new Xform(l.Pos + side * outLeft, l.Rot, l.Scale);
        var movedRight = new Xform(r.Pos - side * outRight, r.Rot, r.Scale);
        if (!PoseEditor.CanWrite(movedLeft) || !PoseEditor.CanWrite(movedRight))
            return;

        editor.MoveSubtree(left, l.Pos, movedLeft.Pos, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
        editor.MoveSubtree(right, r.Pos, movedRight.Pos, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
        e.AskedOut = 0.5f * (outLeft + outRight);
        e.AskedAcross = side;
        NoteOpening(socket, sides);

        var widened = 0f;
        if (socket.Bone.Valid && editor.TryGet(socket.Bone, out var own) && editor.TryGetUnwritten(socket.Bone, out var before) && before.Scale.X > 1e-6f)
            widened = own.Scale.X / before.Scale.X - 1f;

        var edge = fits ? fitCarry : 0.5f * (EdgeCarryOf(socket.Owner, sides.Left) + EdgeCarryOf(socket.Owner, sides.Right));
        e.SpreadWorld = e.AskedOut * edge * editor.WorldPerModel;
        e.SpreadAcrossWorld = editor.DirectionToWorld(side);
        var shown = 2f * ((fits ? fitRest : 0f) + e.AskedOut * edge) * 100f;
        if (SayAmount(ref e.SaidOpen, ref e.SaidOpenAt, ref e.SaidOpenBefore, ref e.OpenLow, ref e.OpenHigh, shown, e.OpenVelocity, "cm across", out var swing))
            Note?.Invoke(swing != null
                ? $"{socket.Owner.Label} \"{socket.Setup.Name}\" opens and closes with the plug's moves, {swing}; told again when that changes"
                : fits
                    ? $"{socket.Owner.Label} \"{socket.Setup.Name}\" opens to fit what is in it: {shown:F1} cm across at its edge for a plug {2f * e.FitHalf * 100f:F1} cm thick there"
                      + $"{(MathF.Abs(socket.Setup.FitWidth - 1f) > 0.005f ? $" (set to {socket.Setup.FitWidth * 100f:F0} % of that)" : string.Empty)}: "
                      + $"{sides.Left} and {sides.Right} each {e.AskedOut * 100f:F1} cm out, the edge following them {edge * 100f:F0} % {(fitSkin ? "(as its skin was measured)" : "(its skin not measured)")}"
                      + (shown < 2f * e.FitHalf * socket.Setup.FitWidth * 100f * 0.9f && e.Open >= OpenAtEntrance ? "; that is as far as it goes" : string.Empty)
                    : $"{socket.Owner.Label} \"{socket.Setup.Name}\" opens {shown:F1} cm across at its edge: {sides.Left} and {sides.Right} each {e.AskedOut * 100f:F1} cm out, "
                      + $"the edge following them {edge * 100f:F0} %{(socket.Owner.Surface?.TryTypical(sides.Left, out _) == true ? " (measured)" : " (not measured, as on Rue+)")}"
                      + (widened > 0.001f ? $"; {socket.Setup.Bone} {widened * 100f:F0} % wider" : string.Empty));
    }

    /// <summary> For an opening that fits what is in it: how much its edge follows the bones either side, and how far the edge is from its middle at rest, in the body's model space. </summary>
    internal static (float Carry, float AtRest, bool Skin) FitEdge(SocketState socket, (string Left, string Right, float Skin) sides)
    {
        if (socket.Owner.Surface is { } surface && surface.TryRim(socket.Setup.Template, out var rim) && rim.Carry > 0f)
            return (Math.Clamp(rim.Carry, SideEdgeLeast, 1f), rim.HalfApart, true);

        return (0.5f * (EdgeCarryOf(socket.Owner, sides.Left) + EdgeCarryOf(socket.Owner, sides.Right)), FitRestHalf, false);
    }

    /// <summary> How far a bone beside an opening goes out for its edge to go out by <paramref name="skin"/>, in the body's model space. </summary>
    private static float SideOut(Member owner, string bone, float skin) => SideOut(owner, bone, skin, EdgeCarryOf(owner, bone));

    /// <summary> The same, for an edge that follows the bone by <paramref name="edge"/>. </summary>
    private static float SideOut(Member owner, string bone, float skin, float edge)
    {
        var most = CarryOf(owner, bone, SideCarry, SideCarryLeast);
        return MathF.Min(MathF.Min(skin / edge, SideSkinMost / most), SideBoneMost);
    }

    /// <summary> True when it is time to say how far something opened or bulged. </summary>
    private bool SayAmount(ref float said, ref float saidAt, ref float before, ref float low, ref float high, float amount, float pace, string unit, out string? swing)
    {
        swing = null;
        if (Note == null || amount < 0.2f || MathF.Abs(pace) > 0.08f)
            return false;

        if (high > 0f)
        {
            if (amount >= low / 1.25f - 0.2f && amount <= high * 1.25f + 0.2f)
                return false;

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

    /// <summary> Before the plugs: a mouth that opens by itself drops its jaw, as far as it is open. </summary>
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
            {
                (e.HeadMeets, e.HeadMeetsVelocity, e.HeadMeetsWant, e.HeadMeetsNoted) = (Vector2.Zero, Vector2.Zero, Vector2.Zero, false);
                (e.JawDropWant, e.JawDropNow, e.JawDropVelocity, e.JawDropShown) = (0f, 0f, 0f, 0f);
                continue;
            }

            moved |= WriteHeadMeets(member, socket, editor, body, mouth);
            var jaw = editor.Find("j_f_ago");
            if (!jaw.Valid || !editor.TryGet(jaw, out var now))
            {
                moved |= mouth > 1e-4f && WriteMouthFace(member, socket, editor, BodyFrame.OfFace(editor, body), mouth, BoneRef.None, default, Quaternion.Identity, 0f);
                continue;
            }

            var face = BodyFrame.OfFace(editor, body);
            var drop = JawDrops(e, editor, mouth);
            if (drop > 1e-5f)
            {
                editor.MoveSubtree(jaw, now.Pos, now.Pos - face.Up * drop, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
                if (!editor.TryGet(jaw, out now))
                    continue;
            }

            var plain = JawMost * DeformMath.RadiansPerDegree * level * Math.Clamp(e.Girth, 0.6f, 1.5f);
            var angle = mouth > 1e-4f ? plain + (MouthJaw(socket, editor, face, jaw, now.Pos) - plain) * mouth : plain;
            var turn = Quaternion.CreateFromAxisAngle(face.Side, angle);
            (e.JawTurn, e.JawFell, e.JawStep) = (turn, face.Up * MathF.Max(drop, 0f), stepCount);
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
