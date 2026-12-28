using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class EnterState
{
    /// <summary> The strokes of the plug that counts here, told by the pose alone, before anything answers to them: one beat at the deepest point of each, the same the sound goes by. And the plug they are of. </summary>
    public readonly Sound.StrokeBeat Strokes = new();
    public PlugState? StrokesOf;

    /// <summary> True while the strokes here are followed: what is below is this step's. </summary>
    public bool PoseSeen;

    /// <summary> As the pose has the two bodies this step: how far the plug's base is from the entrance (below zero: past it), how deep that has it, both in metres, and how much of
    /// its length that is, 0 to 1. Never by where a stroke has moved a body. </summary>
    public float PoseOutside, PoseDepth, PoseEntry;

    /// <summary> How far the base is short of the entrance along the way it goes, in metres: what is left of that before the skin that stands in its way is how far the two bodies are apart. </summary>
    public float PoseShort;

    /// <summary> Last step's <see cref="PoseDepth"/>, and whether the plug was on its way in then. </summary>
    public float PoseWas;
    public bool PoseComing;

    /// <summary> For how long the pose has not had the plug come further in, in seconds: a stroke that turns is told a moment after it last did, one that came to a stop
    /// and stands only long after. </summary>
    public float PoseStood = float.MaxValue;

    /// <summary> The way the strokes go, in the world: the way the base travels as it comes to the entrance; zero for none yet. </summary>
    public Vector3 PoseWay;

    /// <summary> The same as it is kept: in the axes of the body the plug goes into, so two who turn together where they stand keep their way. And the line from the base to the
    /// entrance a step ago, which the way is told by, if there was one; in those axes too, in metres. </summary>
    public Vector3 PoseWayOwn, PoseTo;
    public bool PoseToSeen;

    /// <summary> What the way is told by: how far the base has gone against the entrance lately, in metres, along each direction and along each two of them together, in the axes of
    /// the body the plug goes into. A table of three by three that reads the same either way round, so six numbers: x, y and z by themselves, and x with y, x with z, y with z.
    /// In and out are the same in it. </summary>
    public Vector3 WayGone, WayGoneMixed;

    /// <summary> What this plug's strokes asked of the hips when they were last told, in the world, in metres: of the body it goes into, and of its own. They are asked the same
    /// while one of the two is not drawn for a moment: for how long that has been, in seconds. </summary>
    public Vector3 AlongAsked, AlongAskedBack;
    public float AlongKept;

    /// <summary> How much further apart the hips' going along has the two bodies than the pose has them, along the way, in metres: the plug is that much less far in than the pose has it. </summary>
    public float AlongApart;

    /// <summary> How far this body's skin stands out toward the body that comes, where that body's way meets it, in metres before the entrance (below zero: further back than the entrance):
    /// as shown, eased, and as last measured; whether that was by its real skin; whether it was measured at all, and how long ago, in seconds. </summary>
    public float SkinOut, SkinOutSeen;
    public bool SkinReal, SkinKnown;
    public float SkinSince;

    /// <summary> How far the two skins are apart where the plug is this step, in metres: at zero and below they meet. And of the stroke that goes on, on its way in: how near they
    /// came, 0 to 1, and how far apart they still were at their nearest, in metres. </summary>
    public float SkinsApart, NearLately, ApartLately = float.MaxValue;

    /// <summary> How hard a stroke landed in this step, 0 to 1 as its beat has it; 0 for none. The sound takes its plap from here too, so what is heard is what lands. </summary>
    public float Hit;

    /// <summary> What the strokes that landed lately still kick the hips on with, and how much of that the hips are asked on by now: on softly after each hit and off softly
    /// again, so the body bounces off it and nothing of its own frame jolts. 1 at its top for one hit as hard as they come whose skins come all the way together and do
    /// not press into each other. </summary>
    public float BounceKick, Bounce;
}

/// <summary> A part of a hit that lands a moment after it: in how many seconds (below zero: begun that long ago), which part, where the hit was and which way it pushed, in the body's
/// own model space, how hard, and how much of it the body has got so far, 0 to 1. </summary>
internal readonly record struct LateKick(float In, int Stage, Vector3 At, Vector3 Push, float Strength, float Given);

internal sealed partial class Member
{
    /// <summary> What is still to come of the hits this body took: butt first, then thighs and belly, then up the back. </summary>
    public readonly List<LateKick> LateKicks = new();
}

/// <summary> What the sounds hear of the strokes in one step: the socket the stroke is heard in, whether the plug is in there for the sounds, how deep and by what share of
/// itself, and how hard a stroke landed on the body in the step before this, 0 for none; null where nothing tells the strokes and the sound tells them from the depth. </summary>
internal readonly record struct StrokeSaid(SocketState? Socket, bool Inside, float Depth, float Share, float? Told);

internal sealed partial class LinkEngine
{
    /// <summary> How much of a hit a body gets whose skin the other's never comes near: the stroke itself. The rest goes by how near the two skins come. </summary>
    public const float ThrustLeast = 0.35f;

    /// <summary> How far apart two skins are near no more, in metres on a body of usual size: at zero they meet, and the hit is all there. </summary>
    public const float SkinsFar = 0.05f;

    /// <summary> The way the strokes go. How far the base has to be from the entrance for the line between them to say on which side the entrance lies, in metres on a body of usual
    /// size. How fast the two have to come together or part for that to count as a stroke, in metres a second: slower is a body swaying where it is, and tells nothing. Over how much
    /// of that travel the way follows it, in metres. And the least the way keeps of the line to the entrance while the base is well before it, so it never turns from the entrance. </summary>
    private const float WayFrom = 0.03f, WaySlow = 0.03f, WayOver = 0.06f, WayLeast = 0.15f;

    /// <summary> The way is the one the two have mostly gone against each other lately: over how much travel what was is forgotten, in metres on a body of usual size, so a body that
    /// bobs up and down by itself between two strokes does not turn it. How much travel the first guess counts as. And the least the way keeps of where the plug points, so it never
    /// comes to point out of the body it goes into. </summary>
    private const float WayRecalls = 0.6f, WayFirst = 0.06f, WayByPlug = 0.1f;

    /// <summary> Where the skin that stands in the base's way is looked for: where that way meets the entrance, no further beside it than this; from this far inside the body, this far
    /// to either side and up and down, and no further out before the entrance than this, in metres on a body of usual size; how often, in seconds; and over how long what is found comes in. </summary>
    private const float FrontBeside = 0.25f, FrontInside = 0.12f, FrontWide = 0.09f, FrontHigh = 0.05f, FrontMost = 0.2f, FrontEvery = 0.1f, FrontTime = 0.08f;

    /// <summary> Where a body's skin could not be read: how much flesh is taken to lie over its hip joints and over the bones of its buttocks, and how far that stands out at the most, in metres
    /// on a body of usual size. </summary>
    private const float GuessHip = 0.06f, GuessButt = 0.04f, GuessMost = 0.09f;

    /// <summary> A full hit as a share of a full slap on the same soft parts; and the plug's own body's share of it. </summary>
    private const float ImpactShare = 0.55f, PlugSideShare = 0.3f;

    /// <summary> The parts of a hit in the order they land: the butt, thighs and belly, the chest, the lower back, the upper back; and of one in a mouth: the chest, the head. </summary>
    private const int ButtKick = 0, ThighKick = 1, ChestKick = 2, BackKick = 3, UpperBackKick = 4, FaceChestKick = 5, FaceKick = 6;

    /// <summary> How long after a hit each part of it lands, in seconds; and over how long. What is soft is kicked at once and swings by itself. The back and the head are of the body's
    /// own frame: they are pushed, softly on and softly off, so no bone of it ever jolts. </summary>
    private static readonly float[] KickAfter = [0f, 0.05f, 0.10f, 0.10f, 0.16f, 0f, 0f];
    private static readonly float[] KickOver = [0f, 0f, 0f, 0.14f, 0.14f, 0f, 0.12f];

    /// <summary> How much of a hit at its hardest is carried on into the lower back: a small wave, with every stroke and as strong as the stroke is. And how much of that the
    /// upper back gets. </summary>
    private const float BackShare = 0.2f, UpperBackShare = 0.6f;

    /// <summary> What of a hit goes along the spine shoves the back along its own length: by this far for all of a hit carried into it, in metres on a body of usual size. </summary>
    private const float BackShoves = 0.03f;

    /// <summary> As many parts of hits as wait on one body at a time. </summary>
    private const int MaxLateKicks = 24;

    /// <summary> How often the log says how the hits go, in seconds. </summary>
    private const float ImpactNoteEvery = 5f;

    private static readonly string[] Sides = ["l", "r"];

    /// <summary> The bodies stand where this step has them, and nothing has answered to a stroke yet: tells each plug's strokes by that pose, lets every one of them land on the body it goes
    /// into, and says how far the hips of the two are to go along with it. </summary>
    private void SenseStrokes(List<Member> members, bool enabled, float dt)
    {
        Impacts.Clear();
        var on = enabled && AllowAdult && AutoReactions;
        foreach (var member in members)
        {
            member.AlongWanted = Vector3.Zero;
            LandLate(member, on, dt);
        }

        foreach (var member in members)
        {
            foreach (var socket in member.Sockets)
            {
                var e = socket.Enter;
                e.Hit = 0f;
                if (on && SeeStroke(socket, members, dt))
                {
                    e.AlongKept = 0f;
                    continue;
                }

                // One of the two is not drawn for a moment, as while the game makes a body anew, and the plug keeps its socket: the hips of both are asked what this plug's
                // strokes last asked of them, so they stay where those had them, and what comes after begins anew, so the time between is no stroke. Not for longer than a
                // plug keeps its socket at all.
                if (on && KeptPlug(socket, members) is { } kept && (e.AlongKept += MathF.Max(dt, 0f)) <= PlugAwayGrace)
                {
                    member.AlongWanted += e.AlongAsked;
                    kept.Owner.AlongWanted += e.AlongAskedBack;
                    e.Strokes.Reset(dt);
                    (e.PoseToSeen, e.PoseComing, e.PoseStood, e.BounceKick, e.Bounce) = (false, false, float.MaxValue, 0f, 0f);
                    continue;
                }

                // The time goes on while no stroke is followed: how long ago the last hit was is by the clock, so the first one after is kicked on as any other.
                e.Strokes.Reset(dt);
                (e.StrokesOf, e.PoseSeen, e.PoseComing, e.SkinKnown, e.NearLately, e.ApartLately, e.PoseWay, e.PoseWayOwn, e.PoseToSeen)
                    = (null, false, false, false, 0f, float.MaxValue, Vector3.Zero, Vector3.Zero, false);
                (e.AlongAsked, e.AlongAskedBack, e.AlongApart, e.PoseStood, e.BounceKick, e.Bounce) = (Vector3.Zero, Vector3.Zero, 0f, float.MaxValue, 0f, 0f);
            }
        }

        // What all of a body's plugs and all the plugs in it ask of its hips is asked together: and never more of that than its hips go for one.
        foreach (var member in members)
        {
            member.AlongWanted = Capped(member.AlongWanted, AlongMostOf(member));
            if (!float.IsFinite(member.AlongWanted.X + member.AlongWanted.Y + member.AlongWanted.Z))
                member.AlongWanted = Vector3.Zero;

            // After the hits of this step: a hit that has just landed has the hands held by the time it is in the back.
            EasePlanted(member, dt);
            member.ThrustLanded = false;
        }
    }

    /// <summary> The stroke one hears, for the plug that is in as intimate mode has it. Where the bodies' answer to strokes tells them: how deep the pose has the plug, and how
    /// hard a stroke landed on the body in the step before this, 0 for none. So what one hears is the hit itself. Elsewhere the depth as it was solved and nothing told: the
    /// sound tells its strokes from that.
    /// A stroke lands by how the plug was held a step ago, and by now the plug may count as in no more, as one whose hold on the body wavers just then: intimate mode has no
    /// socket for it then. So the socket the sounds were in is asked once more on the one step after: a stroke that landed there is heard where it landed, as the mouth or
    /// the body it landed in. <paramref name="wasIn"/> is that socket, kept by whoever asks from one step to the next. A plug that only lies beside a socket hears nothing of
    /// what another's plug lands there. </summary>
    public static StrokeSaid StrokeHeard(in IntimateLink link, ref SocketState? wasIn)
    {
        var socket = link.Socket;
        var inside = link.In && !link.Outside && socket != null;
        var left = inside ? null : wasIn;
        wasIn = inside ? socket : null;
        if (inside)
            return socket!.Enter is { PoseSeen: true } seen ? new StrokeSaid(socket, true, seen.PoseDepth, link.Share, seen.Hit) : new StrokeSaid(socket, true, link.Depth, link.Share, null);

        if (left is { Enter: { PoseSeen: true, Hit: > 0f } landed })
            return new StrokeSaid(left, true, landed.PoseDepth, landed.Share, landed.Hit);

        return new StrokeSaid(socket, false, link.Depth, link.Share, null);
    }

    /// <summary> The plug that is in a socket while it or the socket's body is not drawn for a moment; null when both are there, or nothing is in, or the plug is none of its
    /// body's any more. </summary>
    private static PlugState? KeptPlug(SocketState socket, List<Member> members)
    {
        var e = socket.Enter;
        var plug = e.Plug ?? (e.LastPlug is { Unseen: true } last ? last : null);
        if (plug == null || !ReferenceEquals(plug.Target, socket) || !Contains(members, plug.Owner) || !plug.Owner.Plugs.Contains(plug))
            return null;

        return plug.Unseen || !plug.Owner.Ready || !socket.Owner.Ready ? plug : null;
    }

    /// <summary> With the strokes switched off by an error: nothing of them is left behind. </summary>
    private void ForgetStrokes(List<Member> members)
    {
        Impacts.Clear();
        foreach (var member in members)
        {
            member.ResetAlong();
            foreach (var socket in member.Sockets)
            {
                socket.Enter.Strokes.Reset();
                (socket.Enter.StrokesOf, socket.Enter.PoseSeen, socket.Enter.PoseToSeen, socket.Enter.PoseComing, socket.Enter.PoseStood, socket.Enter.Hit) = (null, false, false, false, float.MaxValue, 0f);
                (socket.Enter.AlongAsked, socket.Enter.AlongAskedBack, socket.Enter.AlongKept, socket.Enter.AlongApart) = (Vector3.Zero, Vector3.Zero, 0f, 0f);
                (socket.Enter.BounceKick, socket.Enter.Bounce) = (0f, 0f);
            }
        }
    }

    /// <summary> One socket's plug this step: how deep the pose has it, how near the skins are, and a hit when a stroke turns. False where no stroke is to be told. </summary>
    private bool SeeStroke(SocketState socket, List<Member> members, float dt)
    {
        var e = socket.Enter;
        var body = socket.Owner;
        if (e.Plug is not { } plug || e.Light || !socket.Setup.Enabled || !socket.Found || !body.Ready || body.NoAdult || body.Editor is not { } editor || !(e.Length > 1e-4f))
            return false;

        var owner = plug.Owner;
        if (plug.Unseen || !plug.Found || plug.Count < 2 || !ReferenceEquals(plug.Target, socket) || owner.NoAdult || !owner.Ready || owner.Editor is not { } own || !Contains(members, owner))
            return false;

        if (!ReferenceEquals(e.StrokesOf, plug))
        {
            e.Strokes.Reset();
            (e.StrokesOf, e.PoseWay, e.PoseWayOwn, e.PoseToSeen, e.PoseComing, e.SkinKnown, e.NearLately, e.ApartLately) = (plug, Vector3.Zero, Vector3.Zero, false, false, false, 0f, float.MaxValue);
            (e.AlongAsked, e.AlongAskedBack, e.PoseStood, e.BounceKick, e.Bounce) = (Vector3.Zero, Vector3.Zero, float.MaxValue, 0f, 0f);
        }

        var size = MathF.Max(editor.WorldPerModel, 1e-3f);
        var to = socket.WorldPos - own.ToWorld(plug.Rest[0].Pos);
        var far = to.Length();
        if (!float.IsFinite(far))
            return false;

        SeeWay(socket, plug, editor, own, to, far, size, dt);

        // What the body whose plug it is does with its hips by itself is a part of its strokes: it rocks by the clock, and presses in for its climax.
        var push = HipsPush(owner, ClimaxOf(owner));
        var was = e.PoseSeen ? e.PoseDepth : float.NaN;
        var along = Vector3.Dot(to, e.PoseWay);
        e.PoseShort = along - push;

        // How much of the plug is still outside is by the line to the entrance, however far beside the entrance its way leads. Close to the entrance that line says little,
        // and it is by how far the base is short along its way. And one that goes past is past, and not on its way out again: where the pose has the base past the
        // entrance's level, the line is how far beside it the way leads and no more, as it is where the base is level with it, and every bit the base goes further is a
        // bit deeper, however far beside. The hips' own push is no part of the line, nor of what counts as past. So the depth never falls while the base still comes in,
        // nor while the hips still push in, and it does not stand still for them either: a stroke turns where the base turns.
        var line = along < 0f ? (to - e.PoseWay * along).Length() : far;
        var byLine = DeformMath.SmoothStep(WayFrom * size, 2f * WayFrom * size, line);
        e.PoseOutside = along < 0f ? e.PoseShort + line * byLine : e.PoseShort + (line - push - e.PoseShort) * byLine;
        e.PoseDepth = e.Length - e.PoseOutside;
        e.PoseEntry = Math.Clamp(e.PoseDepth / e.Length, 0f, 1f);
        e.PoseSeen = true;

        // A mouth has no skin standing before it: there it is the base itself coming to the face.
        var throat = InThroat(socket);
        SeeSkin(socket, editor, to, size, throat, dt);
        e.SkinsApart = throat ? far - push : e.PoseShort - e.SkinOut;
        var near = 1f - DeformMath.SmoothStep(0f, SkinsFar * size, e.SkinsApart);

        // How near the skins come is that of the stroke on its way in: a new one begins as it turns to come in again.
        if (float.IsFinite(was) && e.PoseDepth != was)
        {
            var coming = e.PoseDepth > was;
            if (coming && !e.PoseComing)
                (e.NearLately, e.ApartLately) = (0f, float.MaxValue);
            e.PoseComing = coming;
        }

        if (e.PoseComing)
            (e.NearLately, e.ApartLately) = (MathF.Max(e.NearLately, near), MathF.Min(e.ApartLately, e.SkinsApart));
        e.PoseStood = float.IsFinite(was) && e.PoseDepth > was ? 0f : MathF.Min(e.PoseStood + MathF.Max(dt, 0f), 10f);
        e.PoseWas = e.PoseDepth;

        // A stroke is told a moment after it has turned: how near the skins came is that of its way in, not of where the plug is by then. And only one of a plug that is in is
        // a stroke at all, as intimate mode counts that and as the sound does: one that turns before the opening lands on nobody. That is by how deep the plug was solved a step
        // ago, which is all there is of it this early in the step, with what the hips have gone apart taken off it again: so it is by the depth the animation has, and hips
        // that are still off from the last hit never make the next stroke count as out. How hard, when and how near are by the pose alone.
        var sinceLast = e.Strokes.Since + MathF.Max(dt, 0f);
        var hard = e.Strokes.Step(e.PoseDepth, dt);
        // An animation's last thrust is held where it is deepest, and the hips press on from there into the climax: so the depth goes on rising, and the hit would only be
        // told as the first pulse eases, half a second after it landed.
        if (owner.ThrustLanded && !plug.IsTongue)
            hard = MathF.Max(hard, e.Strokes.Turn());
        var lands = hard > 0f && e.PoseDepth > 0f && IntimateWatch.CountsAsIn(AsPosed(e).Depth, e.Length, e.Strength);
        var (nearest, pressed) = (MathF.Max(e.NearLately, near), MathF.Max(-MathF.Min(e.ApartLately, e.SkinsApart), 0f));
        if (lands)
            Land(socket, plug, hard * e.Strength, nearest, MathF.Min(e.ApartLately, e.SkinsApart), throat);

        if (throat)
        {
            (e.AlongAsked, e.AlongAskedBack, e.BounceKick, e.Bounce) = (Vector3.Zero, Vector3.Zero, 0f, 0f);
        }
        else
        {
            // Off a hit the body bounces: by how hard it was and how near the two skins came. Not where they press into each other: there the body is pushed, in time with
            // the stroke, and a kick on top of that would only have it later and further off. Less the faster the strokes come, or the body would never be back for the
            // next one and only stand off. And only for a stroke that turned: one that came to a stop is told long after, when all stands still.
            if (GoesAlong(body))
            {
                var free = 1f - DeformMath.SmoothStep(0f, BounceUnder * size, pressed);
                var turned = 1f - DeformMath.SmoothStep(BounceTurned, BounceStopped, e.PoseStood);
                var pace = DeformMath.SmoothStep(BounceFast, BounceSlow, sinceLast);
                Bounce(e, lands ? hard * nearest * free * turned * pace : 0f, dt);
            }
            else
            {
                (e.BounceKick, e.Bounce) = (0f, 0f);
            }

            WantAlong(socket, plug, editor, own, far);
        }

        return true;
    }

    /// <summary> The way the strokes go: the way the base travels as the two come together and part, as the pose has them. Two bodies of different sizes are seldom in line, and the
    /// base may come to a stop well beside the entrance, or pass under it: the line between the two then swings with every stroke, and the way they really move does not. Nor is
    /// every move a stroke: a body may bob up and down by itself while the other holds still. So the way is the one the two have mostly gone lately, out as much as in, and it
    /// turns only as they travel. Which end of it is in, is by where the plug points and where the entrance lies. All of it is kept in the axes of the body the plug goes
    /// into: two who turn together where they stand, or are turned, keep their way, where one kept in the world would point where they no longer are. </summary>
    private static void SeeWay(SocketState socket, PlugState plug, PoseEditor editor, PoseEditor own, Vector3 to, float far, float size, float dt)
    {
        var e = socket.Enter;
        var pointsWorld = UnitOr(own.DirectionToWorld(plug.Rest[1].Pos - plug.Rest[0].Pos), socket.HasIntoBody ? socket.WorldIntoBody : editor.DirectionToWorld(Vector3.UnitZ));
        var points = UnitOr(editor.DirectionToModel(pointsWorld), Vector3.UnitZ);
        to = editor.DirectionToModel(to);
        var line = far > 1e-6f ? to / far : Vector3.Zero;
        var way = e.PoseWayOwn;
        if (way == Vector3.Zero || !float.IsFinite(way.X + way.Y + way.Z))
        {
            // Nothing to go by yet: the way the plug points, and as much the line to the entrance while the base is away from it. That counts as a little travel that way.
            way = far > WayFrom * size ? UnitOr(points + line, points) : points;
            e.WayGone = way * way * (WayFirst * size);
            e.WayGoneMixed = new Vector3(way.X * way.Y, way.X * way.Z, way.Y * way.Z) * (WayFirst * size);
        }
        else if (e.PoseToSeen && dt > 0f)
        {
            var came = e.PoseTo - to;
            var step = came.Length();
            var counts = step - WaySlow * size * dt;
            if (counts > 0f && float.IsFinite(step))
            {
                // Out is the same way as in, the other way round: what is kept of the travel has no in or out to it.
                var along = came / step;
                var keeps = MathF.Exp(-counts / (WayRecalls * size));
                e.WayGone = e.WayGone * keeps + along * along * counts;
                e.WayGoneMixed = e.WayGoneMixed * keeps + new Vector3(along.X * along.Y, along.X * along.Z, along.Y * along.Z) * counts;

                // A step toward the way they have mostly gone, from the way so far: so it keeps its end, and turns no further than they have travelled.
                var (gone, mixed) = (e.WayGone, e.WayGoneMixed);
                var mostly = new Vector3(gone.X * way.X + mixed.X * way.Y + mixed.Y * way.Z, mixed.X * way.X + gone.Y * way.Y + mixed.Z * way.Z, mixed.Y * way.X + mixed.Z * way.Y + gone.Z * way.Z);
                if (float.IsFinite(mostly.X + mostly.Y + mostly.Z) && mostly.LengthSquared() > 1e-16f)
                    way = UnitOr(Vector3.Lerp(way, Vector3.Normalize(mostly), 1f - MathF.Exp(-counts / (WayOver * size))), way);
            }
        }

        // A plug goes in the way it points, more or less: the way never comes to point against that.
        var with = Vector3.Dot(points, way);
        if (with < WayByPlug)
            way = UnitOr(way + points * (WayByPlug - with), points);

        // The entrance lies ahead while the base is well before it: the way never turns from it. A base that has gone past the entrance has it behind, and tells nothing here.
        if (far > WayFrom * size && Vector3.Dot(line, points) > 0f)
        {
            var ahead = Vector3.Dot(line, way);
            if (ahead < WayLeast)
                way = UnitOr(way + line * (WayLeast - ahead), line);
        }

        (e.PoseWayOwn, e.PoseTo, e.PoseToSeen) = (way, to, true);
        e.PoseWay = UnitOr(editor.DirectionToWorld(way), pointsWorld);
    }

    /// <summary> How far a body's skin stands out toward whoever comes, where that one's way meets it: by its real skin where that was read, looked at a few times a second and eased,
    /// and by a guess from its bones where it was not. What hangs loose from it, a tail or a skirt, is none of it. A mouth has none. </summary>
    private void SeeSkin(SocketState socket, PoseEditor editor, Vector3 to, float size, bool throat, float dt)
    {
        var e = socket.Enter;
        e.SkinSince += dt;
        if (throat || e.PoseOutside > e.Length + FrontMost * size)
        {
            (e.SkinOut, e.SkinOutSeen, e.SkinKnown, e.SkinReal) = (0f, 0f, false, false);
            return;
        }

        if (!e.SkinKnown || e.SkinSince >= FrontEvery)
        {
            var back = -e.PoseWay;
            var (found, real) = (0f, false);
            if (TouchOf(socket.Owner) is { } skin)
            {
                var frame = BodyFrame.Of(editor);
                var up = Vector3.Cross(back, editor.DirectionToWorld(frame.Side));
                if (up.LengthSquared() < 0.05f)
                    up = Vector3.Cross(back, editor.DirectionToWorld(frame.Up));
                if (up.LengthSquared() > 1e-6f)
                {
                    real = true;

                    // The base's way meets the body beside the entrance where the two are not in line: there is the skin it comes to, and with none there it meets nothing.
                    var beside = to - e.PoseWay * Vector3.Dot(to, e.PoseWay);
                    var wide = beside.Length();
                    if (wide > FrontBeside * size)
                        beside *= FrontBeside * size / wide;

                    var inside = FrontInside * size;
                    found = skin.StandsOut(socket.WorldPos - beside - back * inside, back, Vector3.Normalize(up), FrontWide * size, FrontHigh * size, inside + FrontMost * size, TouchSkin.SkipArms, out var ahead, loose: false)
                        ? ahead - inside
                        : -inside;
                }
            }

            if (!real)
                found = SkinGuess(socket, editor, back, size);
            if (!float.IsFinite(found))
                found = 0f;

            if (!e.SkinKnown)
                e.SkinOut = found;
            (e.SkinOutSeen, e.SkinReal, e.SkinKnown, e.SkinSince) = (found, real, true, 0f);
        }

        e.SkinOut += (e.SkinOutSeen - e.SkinOut) * (dt > 0f ? 1f - MathF.Exp(-dt / FrontTime) : 0f);
    }

    private static readonly (string Bone, float Flesh)[] GuessBones = [("j_asi_a_{s}", GuessHip), ("iv_shiri_{s}", GuessButt), ("ya_shiri_phys_{s}", GuessButt)];

    /// <summary> The same where the skin was not read, from the bones: the flesh over the hip joints and the buttocks, as far as it lies toward whoever comes. </summary>
    private static float SkinGuess(SocketState socket, PoseEditor editor, Vector3 back, float size)
    {
        var most = 0f;
        foreach (var (pattern, flesh) in GuessBones)
        {
            foreach (var side in Sides)
            {
                if (BodyFrame.At(editor, SoftParts.Sided(pattern, side), out var at))
                    most = MathF.Max(most, Vector3.Dot(editor.ToWorld(at) - socket.WorldPos, back) + flesh * size);
            }
        }

        return Math.Clamp(most, 0f, GuessMost * size);
    }

    /// <summary> A stroke at its deepest point: the body it goes into takes it along the way it came, as hard as the stroke was and as near as the two skins got, the plug's own body a smaller
    /// one the other way. In a mouth only what meets the face counts. <paramref name="apart"/>: how far apart the skins still were at their nearest, in metres, for the log. </summary>
    private void Land(SocketState socket, PlugState plug, float strength, float near, float apart, bool mouth)
    {
        var e = socket.Enter;
        var body = socket.Owner;
        e.Hit = strength;
        var amount = strength * (mouth ? near : ThrustLeast + (1f - ThrustLeast) * near);
        if (!socket.Setup.Impacts || !body.Setup.Jiggles || !(amount > 0.01f))
            return;

        Impacts.Add(new EnterImpact(socket, plug, amount));

        // No face for it while its animation stands still with nothing begun (Member.Waits), as for what is in.
        if (!body.Waits)
            body.React.Knock = MathF.Max(body.React.Knock, strength * near);
        if (body.Editor is { } editor)
            KnockBody(body, editor.ToModel(socket.WorldPos), editor.DirectionToModel(e.PoseWay), amount, mouth);

        var owner = plug.Owner;
        if (owner.Editor is { } own && !owner.NoAdult && owner.Setup.Jiggles)
            KnockBody(owner, plug.Rest[0].Pos, own.DirectionToModel(-e.PoseWay), amount * PlugSideShare, mouth: false);

        e.ImpactCount++;
        e.ImpactHardest = MathF.Max(e.ImpactHardest, amount);
        var now = enterClock;
        if (now - e.ImpactNoted >= ImpactNoteEvery)
        {
            Note?.Invoke($"{owner.Label} \"{plug.Setup.Name}\" lands in {body.Label} \"{socket.Setup.Name}\" with its strokes: {e.ImpactCount} hit(s), the hardest {e.ImpactHardest * 100f:F0} %; "
                         + $"at this one the skins came {(apart > 0.0005f ? $"within {apart * 100f:F1} cm" : "together")} ({(mouth ? "a mouth: by the plug's base" : e.SkinReal ? "by the real skin" : "guessed from the bones")})");
            e.ImpactNoted = now;
            e.ImpactCount = 0;
            e.ImpactHardest = 0f;
        }
    }

    /// <summary> One body takes a hit at a point, pushed along a way in its model space: what is nearest at once, the rest a moment after, each in its turn. </summary>
    private void KnockBody(Member body, Vector3 at, Vector3 push, float strength, bool mouth)
    {
        if (!(strength > 0f) || push.LengthSquared() < 1e-8f || !float.IsFinite(at.X + at.Y + at.Z + push.X + push.Y + push.Z) || !(Math.Clamp(body.Setup.Give, 0f, 1.5f) > 0f))
            return;

        // Every hit goes on up the back. But not in a kiss: there the back and the head have the two faces to keep together, and what is soft swings alone.
        push = Vector3.Normalize(push);
        var carried = !mouth && !KissHasIt(body);
        var (first, last) = mouth ? (FaceChestKick, FaceKick) : (ButtKick, carried ? UpperBackKick : ChestKick);

        // Hands the body has on the ground are held there from now: the hit is in the back, and the arms with it, a moment from now.
        body.PlantedAsked |= carried;
        for (var stage = first; stage <= last; stage++)
        {
            if (KickAfter[stage] <= 0f && KickOver[stage] <= 0f)
                Kicks(body, stage, at, push, strength, 1f);
            else if (body.LateKicks.Count < MaxLateKicks)
                body.LateKicks.Add(new LateKick(KickAfter[stage], stage, at, push, strength, 0f));
        }
    }

    /// <summary> The parts of earlier hits whose moment has come: a kick all at once, a push by as much of it as this step is of its time. </summary>
    private void LandLate(Member member, bool on, float dt)
    {
        var late = member.LateKicks;
        if (late.Count == 0)
            return;

        if (!on || !member.Ready || member.NoAdult || member.Editor == null)
        {
            late.Clear();
            return;
        }

        for (var i = late.Count - 1; i >= 0; i--)
        {
            var kick = late[i] with { In = late[i].In - dt };
            if (kick.In > 0f)
            {
                late[i] = kick;
                continue;
            }

            var over = KickOver[kick.Stage];
            var given = over > 0f ? PushedBy(Math.Clamp(-kick.In / over, 0f, 1f)) : 1f;
            if (given > kick.Given)
                Kicks(member, kick.Stage, kick.At, kick.Push, kick.Strength, given - kick.Given);

            if (given >= 1f)
                late.RemoveAt(i);
            else
                late[i] = kick with { Given = given };
        }
    }

    /// <summary> How much of a push is given by a share of its time: none of it at first, the most of it midway, none at the end, so what it pushes sets off and settles softly. </summary>
    private static float PushedBy(float time) => time >= 1f ? 1f : time <= 0f ? 0f : time - MathF.Sin(2f * MathF.PI * time) / (2f * MathF.PI);

    /// <summary> One part of a hit on one body, or a share of it: its soft parts there are kicked along the push and swing back by themselves. </summary>
    private void Kicks(Member body, int stage, Vector3 at, Vector3 push, float strength, float share)
    {
        var give = Math.Clamp(body.Setup.Give, 0f, 1.5f);
        if (body.Editor is not { } editor || give <= 0f || !(share > 0f))
            return;

        var amount = strength * give * ImpactShare * share;

        // What is carried on into the back is as strong as the hit: a light one a little, and none of it once the body is in a kiss.
        var carried = KissHasIt(body) ? 0f : strength * BackShare * give * share;
        switch (stage)
        {
            case ButtKick:
                KickSoft(body, editor, PartTemplates.Butt, at, push, amount);
                break;
            case ThighKick:
                KickSoft(body, editor, PartTemplates.Thighs, at, push, amount);
                KickSoft(body, editor, PartTemplates.Belly, at, push, amount);
                break;
            case ChestKick:
                KickSoft(body, editor, PartTemplates.Chest, at, push, amount);
                break;
            case BackKick when carried > 0f:
                KickBack(body, editor, SoftParts.Trunk, SoftParts.MidBack, at, push, carried);
                break;
            case UpperBackKick when carried > 0f:
                KickBack(body, editor, SoftParts.UpperBack, SoftParts.UpperBack, at, push, carried * UpperBackShare);
                break;
            case FaceChestKick:
                KickSoft(body, editor, PartTemplates.Chest, at, push, amount * 0.6f);
                break;
            case FaceKick:
                GivesFor(body, SoftParts.Head, string.Empty, giveScratch);
                Kick(editor, giveScratch, SoftParts.Head, at, push, amount * 0.5f, string.Empty);
                break;
        }
    }

    /// <summary> What of a hit is carried into the back. Across the spine <paramref name="part"/> leans about where the hit was, as a stiff body does. A body bent over or lying is
    /// hit along its spine, and nothing leans for that: there <paramref name="shoved"/> is pushed along the back's own length, with all that is on it, and springs back. So the wave
    /// goes up the back however the body is, and it never takes the shoulders off to a side. </summary>
    private void KickBack(Member body, PoseEditor editor, SoftPart part, SoftPart shoved, Vector3 at, Vector3 push, float amount)
    {
        GivesFor(body, part, string.Empty, giveScratch);
        Kick(editor, giveScratch, part, at, push, amount, string.Empty);

        var up = BodyFrame.Of(editor).Up;
        var along = Vector3.Dot(push, up);
        if (MathF.Abs(along) <= 1e-3f || !float.IsFinite(along))
            return;

        GivesFor(body, shoved, string.Empty, giveScratch);
        foreach (var give in giveScratch)
            give.OffVelocity += up * (along * BackShoves * amount * 2f * MathF.PI * give.Hertz * KickShare);
    }

    /// <summary> Kicks what gives at a ready-made place: on both sides where it has two. </summary>
    private void KickSoft(Member body, PoseEditor editor, string template, Vector3 at, Vector3 push, float amount)
    {
        if (SoftParts.For(template) is not { } part)
            return;

        foreach (var side in Sides)
        {
            GivesFor(body, part, side, giveScratch);
            Kick(editor, giveScratch, part, at, push, amount, string.Empty);

            // A part with no sides has one bone, and is kicked once.
            if (SoftParts.Sided(part.Bones[0], side).Equals(SoftParts.Sided(part.Bones[0], "x"), StringComparison.Ordinal))
                break;
        }
    }
}
