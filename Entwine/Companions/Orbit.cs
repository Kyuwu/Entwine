using System;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Companions;

/// <summary> What an orbit is told in a frame: where the user is, and how the round is to be. </summary>
internal struct OrbitInput
{
    /// <summary> Where the game has the user's character. </summary>
    public Vector3 Game;

    /// <summary> Where its body is drawn this frame, its chest and its head; null for what could not be read. </summary>
    public Vector3? Root, Chest, Head;

    /// <summary> The camera; null when it is not known. </summary>
    public Vector3? Camera;

    /// <summary> Where it shows, when that is not on its round; null when it is. </summary>
    public Vector3? Shown;

    public bool Mounted;

    /// <summary> It hangs still in the air, as in GPose, where the picture stands still too. </summary>
    public bool Still;

    /// <summary> It is to be there: false sends it away. </summary>
    public bool Wanted;

    /// <summary> Seconds since the frame before. </summary>
    public float Seconds;

    public float Distance, Height, Size, Speed;

    /// <summary> How it is pushed along its round by the others there, from -1 (back) to 1 (on), so they spread out over it. </summary>
    public float Push;

    /// <summary> How far it is in one of the user's openings, 0 to 1: so far it no longer shrinks before a camera that comes close, which would hide it inside the body. </summary>
    public float Docked;
}

/// <summary> Works out where the thing that circles the user is in each frame: a leaning round about the chest that wanders slowly, bobs,
/// hangs back a little as they run, and spirals in and out as it comes and goes. </summary>
/// <remarks> Only what is relative to the user is smoothed, never the place in the world, so it is not a frame behind them and a teleport needs nothing special. </remarks>
internal sealed class Orbit
{
    /// <summary> How narrow the round is the other way, how far it leans, and the seconds of one round and of one slow turn of that lean. </summary>
    private const float Narrow = 0.82f, Tilt = 12f * DeformMath.RadiansPerDegree, Period = 7f, Wander = 53f;

    private const float BobHigh = 0.05f, BobSeconds = 3.1f;

    /// <summary> The middle of the round stays this far above the ground the user stands on, in metres for a body of usual size. </summary>
    private const float Low = 0.55f;

    /// <summary> From chest to head on a body of usual size, in metres: how big the user is goes by it. </summary>
    private const float ChestToHead = 0.22f;

    // How long each thing takes to follow, in seconds.
    private const float AnchorTime = 0.45f, PaceTime = 0.3f, WideTime = 0.8f, RunTime = 0.4f, SettingTime = 0.25f;

    private const float Trail = 0.1f, TrailMost = 0.45f;
    private const float LeanOrbit = 0.4f, LeanPace = 0.04f, LeanMost = 0.53f;
    private const float TurnRate = 6f;

    /// <summary> How long it takes to come and to go, in seconds. </summary>
    public const float ComesIn = 1.1f, GoesIn = 0.7f;

    private const float SpiralOut = 1.2f, FromAbove = 0.6f;

    /// <summary> How fast others there push it along at the most, in radians a second. </summary>
    private const float PushRate = 0.8f;

    /// <summary> Faster than this is a jump, not a run, in metres a second; a body drawn further than this from its place is not used. </summary>
    private const float JumpSpeed = 60f, AnchorFar = 8f;

    private float around, wander, bob, yaw, body = 1f, wide, run = 1f;
    private float distance, height, size, speed;
    private Vector3 chest = new(0f, 1.2f, 0f), pace, lastGame, lastAnchor;
    private bool gameKnown, chestKnown, byGame, yawKnown, set;

    /// <summary> "which" of the user's it is: each begins at another place of the round, and bobs in its own time. </summary>
    public Orbit(int which = 0) => (around, bob) = (which * MathF.Tau / FriendState.Count, which * 2.1f);

    /// <summary> Which way from the middle of its round it is, seen from above, in radians. </summary>
    public float Angle => around + wander;

    /// <summary> How far another there pushes it along: more the nearer the two are, none once they are as far apart as "room" in radians. "first": which goes on where both are at one place. </summary>
    public static float Pushed(float mine, float theirs, float room, bool first)
    {
        var apart = MathF.IEEERemainder(mine - theirs, MathF.Tau);
        var near = 1f - MathF.Abs(apart) / room;
        return !float.IsFinite(near) || near <= 0f ? 0f : near * (MathF.Abs(apart) < 1e-3f ? first ? 1f : -1f : MathF.Sign(apart));
    }

    /// <summary> How far it is there: 0 gone, 1 on its round. </summary>
    public float There { get; private set; }

    public Vector3 Place { get; private set; }

    public Quaternion Turn { get; private set; } = Quaternion.Identity;

    /// <summary> Times the model's own size. </summary>
    public float Size { get; private set; }

    /// <summary> The middle of its round in the last frame. </summary>
    public Vector3 Middle { get; private set; }

    /// <summary> While it is not on its round, the round goes on from the side something lies on: so it comes back there, and not from behind the user. </summary>
    public void Face(Vector3 side)
    {
        // Along the round's own two directions, as Step has them.
        var (ws, wc) = MathF.SinCos(wander);
        var (x, y) = (side.X * wc + side.Z * ws, (-side.X * ws + side.Z * wc) / Narrow);
        if (float.IsFinite(x + y) && x * x + y * y > 1e-6f)
            around = MathF.Atan2(y, x);
    }

    /// <summary> Gone at once, with no way out: the next time it comes in anew. </summary>
    public void Vanish() => (There, Size) = (0f, 0f);

    private static float Part(float seconds, float time) => 1f - MathF.Exp(-seconds / time);

    private static bool Ok(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    /// <summary> One frame. False while there is nothing to show. </summary>
    public bool Step(in OrbitInput input)
    {
        if (!Ok(input.Game))
            return false;

        var raw = float.IsFinite(input.Seconds) && input.Seconds > 0f ? input.Seconds : 0f;
        var dt = MathF.Min(raw, 0.1f);

        // How fast the user goes, by the time that really went by; a jump says nothing.
        if (gameKnown && raw > 1e-4f)
        {
            var now = (input.Game - lastGame) / raw;
            if (Ok(now) && now.Length() <= JumpSpeed)
                pace += (now - pace) * Part(dt, PaceTime);
        }

        (lastGame, gameKnown) = (input.Game, true);
        Follow(input, dt);

        var part = set ? Part(dt, SettingTime) : 1f;
        distance += (input.Distance - distance) * part;
        height += (input.Height - height) * part;
        size += (input.Size - size) * part;
        speed += (input.Speed - speed) * part;
        set = true;

        var turning = MathF.Tau / Period * speed;

        // Not there yet: it waits where it will come in.
        if (There <= 0f && !input.Wanted)
            dt = 0f;
        around = (around + (turning + PushRate * Math.Clamp(float.IsFinite(input.Push) ? input.Push : 0f, -1f, 1f)) * run * dt) % MathF.Tau;
        wander = (wander + MathF.Tau / Wander * run * dt) % MathF.Tau;
        bob = (bob + MathF.Tau / BobSeconds * run * dt) % MathF.Tau;
        There = Math.Clamp(There + (input.Wanted ? dt / ComesIn : -dt / GoesIn), 0f, 1f);
        var away = 1f - There;
        away = away * away * away;

        var reach = distance * body * (1f + 0.8f * wide) * (1f + SpiralOut * away);
        var (ws, wc) = MathF.SinCos(wander);
        var (ts, tc) = MathF.SinCos(Tilt);
        var (s, c) = MathF.SinCos(around);
        var one = new Vector3(wc, 0f, ws);
        var other = new Vector3(-ws * tc, ts, wc * tc);
        var off = one * (reach * c) + other * (reach * Narrow * s);
        var way = (other * (reach * Narrow * c) - one * (reach * s)) * turning * run;

        var middle = lastAnchor + new Vector3(0f, height * body + 0.3f * wide, 0f);
        middle.Y = MathF.Max(middle.Y, input.Game.Y + Low * body);
        Middle = middle;
        var trail = pace * (-Trail / (1f + pace.Length() * Trail / TrailMost));
        var place = middle + off + trail + new Vector3(0f, BobHigh * body * MathF.Sin(bob) + FromAbove * away, 0f);
        if (!Ok(place))
            return false;

        // Its nose goes the way it really goes.
        var going = way + pace;
        if (going.X * going.X + going.Z * going.Z > 0.04f)
        {
            var to = MathF.Atan2(going.X, going.Z);
            yaw = yawKnown ? Steering.TurnToward(yaw, to, TurnRate * dt) : to;
            yawKnown = true;
        }

        // It leans into the bend, and into a run.
        var pull = off * (-turning * turning * run);
        var lean = new Vector3(pull.X * LeanOrbit + pace.X * LeanPace, 0f, pull.Z * LeanOrbit + pace.Z * LeanPace);
        var most = lean.Length();
        if (most > LeanMost)
            lean *= LeanMost / most;

        // A twirl as it comes and as it goes.
        var twirl = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw + away * MathF.Tau * 1.5f);
        (Place, Turn) = (place, Quaternion.Normalize(DeformMath.FromTo(Vector3.UnitY, Vector3.Normalize(Vector3.UnitY + lean)) * twirl));

        // Right before the camera it would fill the screen.
        var near = input.Camera is { } camera && Ok(camera) ? DeformMath.SmoothStep(0.25f, 0.55f, Vector3.Distance(camera, input.Shown ?? place)) : 1f;
        near += (1f - near) * Math.Clamp(float.IsFinite(input.Docked) ? input.Docked : 0f, 0f, 1f);
        Size = size * Pop(There) * near;
        return Size > 1e-3f;
    }

    /// <summary> How big it is on its way in: it grows a little past its size and settles. </summary>
    internal static float Pop(float there)
    {
        var t = Math.Clamp(there / 0.6f, 0f, 1f) - 1f;
        return t <= -1f ? 0f : 1f + 2.2f * t * t * t + 1.2f * t * t;
    }

    /// <summary> The point the round goes about: the user's chest, smoothed relative to them. </summary>
    private void Follow(in OrbitInput input, float dt)
    {
        var root = input.Root is { } drawn && Ok(drawn) && Vector3.Distance(drawn, input.Game) <= AnchorFar ? drawn : (Vector3?)null;
        var useGame = input.Mounted || root == null;
        var at = useGame ? input.Game : root!.Value;

        // The point it hangs from changes: what is kept is kept from the new one, so nothing jumps.
        if (chestKnown && useGame != byGame && Vector3.Distance(lastAnchor, at) < 4f)
            chest = lastAnchor - at;
        byGame = useGame;

        if (input.Chest is { } bone && Ok(bone) && Vector3.Distance(bone, at) < AnchorFar)
        {
            chest = chestKnown ? chest + (bone - at - chest) * Part(dt, AnchorTime) : bone - at;
            if (input.Head is { } head && Ok(head))
            {
                var big = Math.Clamp(Vector3.Distance(head, bone) / ChestToHead, 0.6f, 1.5f);
                body = chestKnown ? body + (big - body) * Part(dt, AnchorTime) : big;
            }

            chestKnown = true;
        }

        lastAnchor = at + chest;
        wide += ((input.Mounted ? 1f : 0f) - wide) * Part(dt, WideTime);
        run += ((input.Still ? 0f : 1f) - run) * Part(dt, RunTime);
    }
}
