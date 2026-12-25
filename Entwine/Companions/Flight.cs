using System;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Companions;

/// <summary> Where a floating thing lies when it is with the user instead of on its round: a point, the way out of it, and which way its front goes. In the world, new every frame.
/// Into: it goes into an opening tip first, so it lies with its up (+y) along the way in, and past the point by as deep as it is asked to go. </summary>
internal readonly record struct Dock(Vector3 At, Vector3 Out, Vector3 Front, bool Into = false);

/// <summary> What the round's climax asks of the floating friend's strokes: one is coming, and how long till it begins, in seconds; it is on, and how long since it began; whether it
/// pulls out for it, and how far before the opening it hovers then, in metres (below 0); and whether it pulls out to fly to a place it is aimed at, out of the opening in time to
/// be there as the climax begins. Nothing of it, as by default, is no climax. </summary>
internal readonly record struct StrokeCue(bool Coming = false, float Till = 0f, bool On = false, float Since = 0f, bool PullOut = false, float Hover = -0.07f, bool Aimed = false);

/// <summary> How deep the floating friend is in one of the user's openings in a round alone: in slowly to the middle of its strokes, then in and out with the pace, and out again
/// when it is no longer to be there. Toward a climax its last stroke is slow and long, back to just inside, and it rams in deep as the climax begins; it stays deep then, pressing in
/// with each pulse, or pulls out just before the first and hovers before the opening. Pure arithmetic: no game, no window. </summary>
internal sealed class InAndOut
{
    /// <summary> How fast it goes in to begin with and comes out at the end, in metres a second; and how long its strokes are, as a share of how far it may go in, and at the least and the most, in metres. </summary>
    public const float EasesIn = 0.10f, EasesOut = 0.20f, StrokeShare = 0.45f, StrokeLeast = 0.02f, StrokeMost = 0.12f;

    /// <summary> Its strokes never go less far in than this share of how far it may go. </summary>
    public const float Shallowest = 0.3f;

    /// <summary> How far out it hovers at the most, in metres. </summary>
    public const float HoverMost = 0.15f;

    /// <summary> Its last stroke begins at the deep end of a thrust from this long before the climax, in seconds (a whole thrust before the latest, at a slow pace longer), and this
    /// long before at the latest, carrying on the thrust's own motion; it is back by a short rest before the ram, which takes it from there to deep in as fast as this, in metres
    /// a second, so that it is deep as the climax begins. </summary>
    public const float LastFor = 2.4f, LastLatest = 1.1f, RestBefore = 0.15f, RamFastest = 1.8f;

    /// <summary> How long before the climax its last stroke may begin at this pace: a whole thrust and a bit before the latest, so there is always the deep end of one to begin at. </summary>
    public static float LastFrom(float tempo) => MathF.Max(LastFor, LastLatest + 1.1f * HoldRhythm.UsualPeriod / Math.Clamp(float.IsFinite(tempo) ? tempo : 1f, 0.2f, 3f));

    /// <summary> Pulled out to an aimed place: how long it takes to fly there from before the opening, in seconds; it is out that long before the climax. </summary>
    public const float AimFly = 1f;

    /// <summary> How far in it stays at the end of its last stroke: this share of how far it may go, and at the least this far, in metres; and how slowly it goes back at the least and the most, in metres a second. </summary>
    public const float BackShare = 0.1f, BackLeast = 0.015f, BackSlowest = 0.03f, BackFastest = 0.35f;

    /// <summary> In the climax, between pulses it eases back this far, in metres, and presses in deep again with each, over about this long, in seconds; pulled out, it leaves this long before the first. </summary>
    public const float Press = 0.012f, PressFor = 0.1f, PullFor = 0.32f;

    private HoldRhythm rhythm;

    /// <summary> How fast it went in the last frame, in metres a second, in as more; and its last stroke as planned: from this depth and speed at this long before the climax,
    /// to this depth at that long before it. </summary>
    private float speed;
    private bool lasting;
    private float lastFrom, lastFromSpeed, lastFromTill, lastTo, lastToTill;

    /// <summary> How far its tip is in, in metres. </summary>
    public float Depth { get; private set; }

    /// <summary> Its last stroke toward a climax is on: from the deep end of a thrust, slowly back. </summary>
    public bool Lasting => lasting;

    /// <summary> It goes in and out with the pace now. </summary>
    public bool Stroking { get; private set; }

    public void Reset() => (Depth, Stroking, rhythm, speed, lasting) = (0f, false, default, 0f, false);

    /// <summary> However the room inside changes, it moves no faster than this between two frames, in metres a second, but for its ram. </summary>
    public const float Fastest = 1f;

    /// <summary> One frame. "In": it lies at the opening and is to be in; else it comes out. "Most": how far in it may go now, in metres; "tempo": times the usual pace; "cue":
    /// where the round's climax is. </summary>
    public float Step(bool @in, float most, float tempo, float seconds, in StrokeCue cue = default)
    {
        var dt = float.IsFinite(seconds) ? Math.Clamp(seconds, 0f, 0.1f) : 0f;
        most = float.IsFinite(most) ? MathF.Max(most, 0f) : 0f;
        var was = Depth;
        var wants = 0f;
        var fastest = Fastest;
        var hover = Math.Clamp(cue.Hover, -HoverMost, 0f);
        var nearing = @in && most > 0.01f && cue.Coming && float.IsFinite(cue.Till) && cue.Till <= LastFrom(tempo);
        if (!nearing)
            lasting = false;

        if (@in && most > 0.01f && cue.On && cue.Since >= 0f && float.IsFinite(cue.Since))
        {
            // The climax: deep, pressing in with each pulse; or out before the first, to hover before the opening; or out already, at the place it is aimed at.
            (Stroking, lasting) = (false, false);
            var outAt = Climax.FirstPulse - PullFor;
            if (cue.Aimed || (cue.PullOut && cue.Since >= outAt))
                wants = hover;
            else
                (wants, fastest) = (cue.PullOut ? most : most - Press * (1f - Pressed(cue.Since)), cue.Since < PressFor ? RamFastest : Fastest);
        }
        else if (nearing && lasting)
        {
            // The last stroke as planned from the thrust it began on; then a moment's rest, and the ram (or, aimed, out before the opening to fly from there).
            Stroking = false;
            var ramFor = cue.Aimed ? 0f : (most - lastTo) / RamFastest;
            if (cue.Till > lastToTill)
                wants = MathF.Min(Planned(cue.Till), most);
            else if (cue.Aimed || cue.Till > ramFor)
                wants = lastTo;
            else
                (wants, fastest) = (most, RamFastest);
        }
        else if (@in && most > 0.01f)
        {
            var travel = Math.Clamp(StrokeShare * most, StrokeLeast, StrokeMost);
            var middle = MathF.Max(most - 0.55f * travel, Shallowest * most);
            if (!Stroking)
            {
                wants = was > middle ? MathF.Max(was - EasesOut * dt, middle) : MathF.Min(was + EasesIn * dt, middle);
                if (MathF.Abs(wants - middle) < 1e-3f)
                    (Stroking, rhythm) = (true, default);
            }

            if (Stroking)
            {
                (rhythm.Period, rhythm.Length, rhythm.Going) = (HoldRhythm.UsualPeriod, travel, true);
                rhythm.Step(dt, float.IsFinite(tempo) ? Math.Clamp(tempo, 0f, 3f) : 1f);
                wants = rhythm.Around(middle, Shallowest * most, most);
            }

            // Near the climax the last stroke begins where a thrust turns at its deep end, so the long way back goes on from the thrust's own motion; at the latest from
            // wherever it is, as fast as it goes then. Slowly back to just inside, or, aimed, all the way out in time to fly to its place.
            var turned = Stroking && speed > 1e-5f && dt > 0f && wants - was <= 0f;
            if (nearing && (turned || cue.Till <= LastLatest))
            {
                var back = cue.Aimed ? hover : MathF.Min(MathF.Max(BackShare * most, BackLeast), most);
                var ramFor = cue.Aimed ? 0f : (most - back) / RamFastest;
                var ends = cue.Aimed ? AimFly : ramFor + RestBefore;
                // As though it began a frame ago from where it was, going as it went: so this frame is the first step along it, and the next the second.
                (lasting, Stroking) = (true, false);
                (lastFrom, lastFromSpeed, lastFromTill, lastTo, lastToTill) = (was, turned ? 0f : speed, cue.Till + dt, back, MathF.Min(ends, cue.Till - 0.05f));
                wants = MathF.Min(Planned(cue.Till), most);
            }
        }
        else
        {
            // Out: from in, back to the opening; held out before it, it leaves from there.
            Stroking = false;
            wants = was > 0f ? MathF.Max(was - EasesOut * dt, 0f) : was;
        }

        Depth = float.IsFinite(wants) ? Math.Clamp(wants, MathF.Max(was - fastest * dt, -HoverMost), was + fastest * dt) : was;
        speed = dt > 0f ? (Depth - was) / dt : speed;
        return Depth;
    }

    /// <summary> Where the last stroke has it this long before the climax: a smooth curve from where it began, going on as it went then, to where it ends, still there. </summary>
    private float Planned(float till)
    {
        var span = MathF.Max(lastFromTill - lastToTill, 1e-3f);
        var u = Math.Clamp((lastFromTill - till) / span, 0f, 1f);
        var (u2, u3) = (u * u, u * u * u);
        return (2f * u3 - 3f * u2 + 1f) * lastFrom + (u3 - 2f * u2 + u) * span * lastFromSpeed + (3f * u2 - 2f * u3) * lastTo;
    }

    /// <summary> How far it is pressed in this far into the climax, 0 to 1: all the way at each pulse, and back between them. </summary>
    public static float Pressed(float since)
    {
        var pressed = 0f;
        foreach (var at in Climax.PulseAt)
        {
            var off = (since - at) / PressFor;
            pressed = MathF.Max(pressed, MathF.Exp(-off * off));
        }

        return since < Climax.FirstPulse ? MathF.Max(pressed, 1f - DeformMath.SmoothStep(0f, Climax.FirstPulse, since)) : pressed;
    }
}

/// <summary> Takes the thing that circles the user from its round to a hand and back. Both ends are worked out anew every frame, and only how far along it is is kept: so it is
/// never a frame behind, and whatever interrupts it, it goes on from where it is. </summary>
internal sealed class Flight
{
    /// <summary> How long the way there and the way back take, in seconds. </summary>
    public const float There = 1.1f, Back = 0.9f;

    /// <summary> How far before the hand it stops, to slide in from there along its own line, in metres, and how fast it slides in and out, in metres a second. </summary>
    public const float Before = 0.2f, SlideIn = 0.4f, SlideOut = 0.6f;

    /// <summary> How long the fingers take to close and to open, in seconds. </summary>
    public const float Close = 0.25f, Open = 0.2f;

    /// <summary> On its round it goes this many times as fast to the side of the hand, and sets off from wherever it is after this many seconds. </summary>
    public const float Hurry = 2.5f, HurryFor = 4f;

    private float hurried;
    private Vector3 dockOut = Vector3.UnitY, dockFront = Vector3.UnitZ, dockFromUser;
    private bool docked, lost, dockInto;

    /// <summary> The hand was gone for a moment and is somewhere else now: from where to where it lay, how it lay, and how much of that is left. </summary>
    private Vector3 slipFrom;
    private Quaternion lay = Quaternion.Identity, slipLay = Quaternion.Identity;
    private float slip;
    private const float SlipTime = 0.35f;

    /// <summary> How it was turned in the last frame, and that it was turned just as it should: on the way it turns no faster than this, in radians a second. </summary>
    private Quaternion shown = Quaternion.Identity;
    private bool turnedRight = true;
    internal const float TurnFastest = 7f;

    /// <summary> How far it is on its way: 0 on its round, 1 before the hand. </summary>
    public float Share { get; private set; }

    /// <summary> How far it still has to slide, in metres. </summary>
    public float Left { get; private set; } = Before;

    /// <summary> How far the fingers are closed, 0 to 1. </summary>
    public float Closed { get; private set; }

    /// <summary> It is off its round: a hand is to be asked for a place for it. </summary>
    public bool Away => Share > 0f;

    /// <summary> Nothing of its round shows in where it is: the round can be put where it is to come back to. </summary>
    public bool OffRound => Share >= 1f;

    /// <summary> It lies in the hand and the fingers are closed. </summary>
    public bool Held => Closed >= 1f;

    /// <summary> It is right at its place, nothing left to slide: at an opening it may go in from here. </summary>
    public bool Seated => Share >= 1f && Left <= 0f;

    /// <summary> It is hurrying round to the side of the hand. </summary>
    public bool Hurries { get; private set; }

    /// <summary> Back on its round at once. </summary>
    public void Reset() => (Share, Left, Closed, hurried, Hurries, docked, lost, slip) = (0f, Before, 0f, 0f, false, false, false, 0f);

    /// <summary> One frame. Gives where the thing's grip goes and how the thing is turned, from its place and turn on the round. </summary>
    /// <param name="dock"> Where it goes; null when no hand has a place for it, and it goes back to its round. </param>
    /// <param name="user"> Where the user stands: a dock that went is kept from there while it flies off. </param>
    /// <param name="middle"> The middle of its round, which it keeps clear of. </param>
    /// <param name="turn"> How it is turned when it lies there with its way along +y and its front along +z. </param>
    /// <param name="deep"> At an opening: how far past its point it goes in, in metres. Asked for only once it is <see cref="Seated"/>, and back to 0 before it leaves. </param>
    public (Vector3 Place, Quaternion Turn) Step(Dock? dock, Vector3 user, Vector3 middle, Vector3 place, Quaternion turn, bool wanted, float seconds, float deep = 0f)
    {
        var dt = float.IsFinite(seconds) ? Math.Clamp(seconds, 0f, 0.1f) : 0f;
        var here = dock is { } said && Ok(said.At) && Ok(said.Out) && Ok(said.Front) ? said : (Dock?)null;
        slip = MathF.Max(0f, slip - dt / SlipTime);
        if (here is { } now)
        {
            // A place that was gone a moment, or one of the other kind (a hand, an opening), is glided over to, not jumped to.
            if ((lost || now.Into != dockInto) && docked && Share > 0f)
            {
                var part = DeformMath.SmoothStep(0f, 1f, slip);
                (slipFrom, slipLay, slip) = (dockFromUser + slipFrom * part - (now.At - user), lay, 1f);
            }

            (dockFromUser, dockOut, dockFront, docked, dockInto) = (now.At - user, now.Out, now.Front, true, now.Into);
        }

        lost = here == null;

        var goes = wanted && here != null;
        Hurries = false;
        if (goes && Share <= 0f && hurried < HurryFor && !SameSide(place - middle, user + dockFromUser - middle))
        {
            // It sets off from the side the hand is on: from the other one it would fly through the user.
            hurried += dt;
            Hurries = true;
        }
        else if (goes)
        {
            Share = MathF.Min(1f, Share + dt / There);
            if (Share >= 1f)
                Left = MathF.Max(0f, Left - SlideIn * dt);
            if (Left <= 0f)
                Closed = MathF.Min(1f, Closed + dt / Close);
        }
        else
        {
            hurried = 0f;

            // The fingers open first, then it slides out, then it flies off.
            Closed = MathF.Max(0f, Closed - dt / Open);
            if (Closed <= 0f && Share >= 1f && Left < Before)
                Left = MathF.Min(Before, Left + SlideOut * dt);
            else if (Closed <= 0f)
                Share = MathF.Max(0f, Share - dt / Back);
        }

        if (!docked || Share <= 0f)
        {
            Left = Before;

            // Back on its round it may have a last bit to turn.
            return (place, Turned(turn, !docked || turnedRight, dt));
        }

        var slips = DeformMath.SmoothStep(0f, 1f, slip);
        lay = Lies(dockInto ? -dockOut : dockOut, dockFront);
        if (slips > 0f)
            lay = Quaternion.Normalize(Quaternion.Slerp(lay, slipLay, slips));

        // It slides in along the way out of its place, which at a hand is its own up and at an opening is against it: it goes in tip first.
        var way = Vector3.Transform(Vector3.UnitY, lay);
        var outward = dockInto ? -way : way;
        var at = user + dockFromUser + slipFrom * slips;
        var past = dockInto && float.IsFinite(deep) ? MathF.Max(deep, -Before) : 0f;
        var end = at + outward * (Left - past);
        var from = at + outward * Before;

        // A bend away from the body on the way.
        var side = at - middle;
        side.Y = 0f;
        side = side.LengthSquared() > 1e-4f ? Vector3.Normalize(side) : Vector3.UnitX;
        var t = DeformMath.SmoothStep(0f, 1f, Share);
        var u = 1f - t;
        var (one, two) = (from + side * 0.35f + new Vector3(0f, 0.15f, 0f), from + outward * 0.15f);
        var path = place * (u * u * u) + one * (3f * u * u * t) + two * (3f * u * t * t) + from * (t * t * t);
        var wants = Quaternion.Normalize(Quaternion.Slerp(turn, lay, DeformMath.SmoothStep(0.35f, 0.95f, Share)));
        return (Share >= 1f ? end : path, Turned(wants, turnedRight && Share >= 1f && slip <= 0f, dt));
    }

    /// <summary> Turned as it should be, or as near as it gets in this frame. Between two turns that face away from each other the short way round changes sides, and it would flip. </summary>
    private Quaternion Turned(Quaternion wants, bool atOnce, float dt)
    {
        var angle = 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(shown, wants)), 0f, 1f));
        turnedRight = atOnce || angle <= TurnFastest * dt;
        return shown = turnedRight ? wants : Quaternion.Normalize(Quaternion.Slerp(shown, wants, TurnFastest * dt / angle));
    }

    private static bool Ok(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static bool SameSide(Vector3 a, Vector3 b)
    {
        var (x, y) = (new Vector2(a.X, a.Z), new Vector2(b.X, b.Z));
        return x.LengthSquared() < 1e-4f || y.LengthSquared() < 1e-4f || Vector2.Dot(Vector2.Normalize(x), Vector2.Normalize(y)) > 0.4f;
    }

    /// <summary> The turn that puts +y along "way" and +z as near to "front" as that leaves. </summary>
    internal static Quaternion Lies(Vector3 way, Vector3 front)
    {
        way = Vector3.Normalize(way);
        front -= way * Vector3.Dot(front, way);
        front = front.LengthSquared() > 1e-6f ? Vector3.Normalize(front) : Vector3.Normalize(Vector3.Cross(way, MathF.Abs(way.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ));
        var across = Vector3.Cross(way, front);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
            across.X, across.Y, across.Z, 0f, way.X, way.Y, way.Z, 0f, front.X, front.Y, front.Z, 0f, 0f, 0f, 0f, 1f)));
    }
}
