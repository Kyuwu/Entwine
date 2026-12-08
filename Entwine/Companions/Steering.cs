using System;
using System.Numerics;

namespace Entwine.Companions;

/// <summary> How a companion moves its legs. </summary>
internal enum Gait
{
    Idle,
    Walk,
    Run,
    Sprint,
}

/// <summary>
/// Where companions stand around the user: a little behind and to either side, each its own spot. The spots turn with
/// the way the user walks, not with every turn on the spot, so a companion that has arrived stays put while the user
/// looks around. Knows nothing about the game, so the offline checks run it as it is.
/// </summary>
internal static class FollowSpots
{
    /// <summary>
    /// The spots, as steps to the user's left and to the back, in metres: the first two behind either shoulder, the
    /// next two out to either side. Each is 1.3 to 1.4 m from the user and at least a metre from the others.
    /// </summary>
    private static readonly (float Left, float Back)[] Offsets =
    [
        (-0.84f, 1.00f),
        (0.84f, 1.00f),
        (-1.39f, 0.12f),
        (1.39f, 0.12f),
    ];

    public static int Count => Offsets.Length;

    /// <summary> The spot with this number for a user standing here and heading this way (the game's rotation: 0 looks along +Z). </summary>
    public static Vector3 Spot(Vector3 user, float heading, int index)
    {
        var (left, back) = Offsets[((index % Offsets.Length) + Offsets.Length) % Offsets.Length];
        var forward = new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading));
        var toLeft = new Vector3(MathF.Cos(heading), 0f, -MathF.Sin(heading));
        return user + toLeft * left - forward * back;
    }

    /// <summary> The lowest spot number none of these has. </summary>
    public static int FirstFree(ReadOnlySpan<int> taken)
    {
        for (var index = 0; index < Offsets.Length; index++)
        {
            if (taken.IndexOf(index) < 0)
                return index;
        }

        return 0;
    }
}

/// <summary>
/// The way the user is heading: the way they face while they walk, and the way they last walked while they stand.
/// Turning on the spot does not change it.
/// </summary>
internal sealed class Heading
{
    /// <summary> Slower than this, in metres a second, the user counts as standing. </summary>
    public const float Moving = 0.5f;

    /// <summary> Faster than this the user did not walk there: a teleport, a zone line. </summary>
    public const float Jump = 40f;

    private const float TurnRate = 6f;

    private Vector3 last;
    private bool known;

    public float Angle { get; private set; }

    /// <summary> How fast the user moved over the ground this step, in metres a second; 0 for a jump. </summary>
    public float Speed { get; private set; }

    public void Reset() => known = false;

    public void Update(Vector3 position, float facing, float dt)
    {
        if (!known || dt <= 0f)
        {
            known = true;
            last = position;
            Angle = facing;
            Speed = 0f;
            return;
        }

        var step = position - last;
        step.Y = 0f;
        last = position;
        Speed = step.Length() / dt;
        if (Speed > Jump)
        {
            // Not walked: the heading starts afresh from the way the user faces.
            Speed = 0f;
            Angle = facing;
            return;
        }

        if (Speed > Moving)
            Angle = Steering.TurnToward(Angle, facing, TurnRate * dt);
    }
}

/// <summary>
/// One companion finding its way to its spot: where it is, which way it faces, how fast it goes and how it moves its
/// legs. Everything is eased: its speed never jumps, it brakes into its spot, and it turns at a pace. It walks when it
/// is close and runs when it has fallen behind, a little faster the further back it is; too far behind, or behind for
/// too long, it is simply put on its spot. Once arrived it stays exactly where it is until its spot has moved clearly
/// away, so a user who stands still, or shuffles, sees it stand still too. Pure arithmetic on the ground plane: the
/// height of the ground is somebody else's business.
/// </summary>
internal sealed partial class Steering
{
    /// <summary> Within this of its spot, and slow, it has arrived. </summary>
    public const float ArriveWithin = 0.12f;

    /// <summary> Having arrived, it stays until its spot is further away than this. </summary>
    public const float LeaveBeyond = 0.75f;

    /// <summary> And for as long as the user is within this of it: it does not back away from a user who steps up to it. </summary>
    public const float StayNear = 1.9f;

    /// <summary> The game's own walking and running speeds, in metres a second: the animations fit them. </summary>
    public const float WalkSpeed = 2.4f;

    public const float RunSpeed = 6.0f;

    /// <summary> The fastest it ever goes, catching up. </summary>
    public const float TopSpeed = 9.5f;

    /// <summary> Nearer to the user than this, it never walks toward them: it goes round. Every spot lies outside it. </summary>
    public const float KeepClear = 1.15f;

    /// <summary> How far ahead, in seconds, it reckons with where a moving user will be, to step out of their way. </summary>
    public const float LookAhead = 0.35f;

    /// <summary> Running, how much faster than the user it may go to close up, in metres a second. </summary>
    public const float CatchUp = 1.5f;

    /// <summary> Further from its spot than this it runs; having run, it walks again once nearer than <see cref="WalkWithin"/>. </summary>
    public const float RunBeyond = 2.2f;

    public const float WalkWithin = 1.0f;

    /// <summary> How fast it gathers speed and how fast it brakes, in metres a second each second. </summary>
    public const float Gather = 9f;

    public const float Brake = 12f;

    /// <summary> Further from its spot than this it is put there at once. </summary>
    public const float TeleportBeyond = 20f;

    /// <summary> Further than <see cref="FarBeyond"/> from its spot for this many seconds on end, it is put there too. </summary>
    public const float TeleportAfter = 5f;

    public const float FarBeyond = 3.5f;

    /// <summary> How fast it turns, in radians a second: toward where it goes, and standing, toward the user. </summary>
    public const float TurnMoving = 9f;

    public const float TurnStanding = 3.5f;

    /// <summary> Standing, it only starts to turn toward the user once it looks this far past them, in radians. </summary>
    public const float LookSlack = 0.35f;

    public Vector3 Position { get; private set; }

    /// <summary> The game's rotation: 0 looks along +Z. </summary>
    public float Facing { get; private set; }

    /// <summary> Metres a second over the ground. </summary>
    public float Speed { get; private set; }

    public Gait Gait { get; private set; }

    /// <summary> It stands on its spot. </summary>
    public bool Arrived { get; private set; }

    /// <summary> Set by the step in which it was put on its spot rather than walking there. </summary>
    public bool Teleported { get; private set; }

    /// <summary> How far it is from its spot over the ground, as of the last step. </summary>
    public float Distance { get; private set; }

    private bool placed;
    private Vector3 lastUser;
    private Vector3 userPace;
    private bool userKnown;
    private bool running;
    private bool turning;
    private float farFor;

    /// <summary> Puts it somewhere, standing still. </summary>
    public void Place(Vector3 position, float facing)
    {
        Position = position;
        Facing = Wrap(facing);
        Speed = 0f;
        Gait = Gait.Idle;
        Arrived = true;
        placed = true;
        running = turning = false;
        userKnown = false;
        besideSpotKnown = false;
        farFor = 0f;
        Distance = 0f;
    }

    /// <summary> It is to go to its spot even though it stands as if arrived: after "Come here". </summary>
    public void Rouse() => Arrived = false;

    /// <summary>
    /// One frame of following. <paramref name="spot"/> is where it should stand, <paramref name="user"/> where the
    /// user is (to look at while standing), <paramref name="userFacing"/> the way to face after being put on its spot,
    /// and <paramref name="userSpeed"/> how fast the user moves over the ground, which decides how much faster than a
    /// plain run it may go to catch up. <paramref name="via"/> is a point on the way to head for first, round a wall
    /// (see <see cref="PathFollower"/>), and <paramref name="wayLeft"/> how long the way still is that way.
    /// </summary>
    public void Follow(Vector3 spot, Vector3 user, float userFacing, float dt, float userSpeed = 0f, Vector3? via = null, float wayLeft = 0f)
    {
        Teleported = false;
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.1f) : 0f;
        if (!placed)
        {
            Place(spot, userFacing);
            Teleported = true;
            return;
        }

        // The pace the user goes at, from where they were the frame before; a jump across the map is no pace.
        userPace = Vector3.Zero;
        if (userKnown && dt > 0f)
        {
            var pace = (user - lastUser) / dt;
            pace.Y = 0f;
            var paceSpeed = pace.Length();
            if (float.IsFinite(paceSpeed) && paceSpeed <= Heading.Jump)
                userPace = pace;
        }

        lastUser = user;
        userKnown = true;

        // Over the ground only; put on its spot, it takes the spot's own height until the ground is found.
        var to = spot - Position;
        to.Y = 0f;
        var distance = to.Length();
        Distance = distance;

        // Out of reach, or behind for too long: there in one go.
        farFor = !Arrived && distance > FarBeyond ? farFor + dt : 0f;
        if (!float.IsFinite(distance) || distance > TeleportBeyond || farFor > TeleportAfter)
        {
            Place(spot, userFacing);
            Teleported = true;
            return;
        }

        // Having arrived, it leaves its place when the user has gone off, not when they come nearer: a user who
        // walks up to it, or round it, finds it where it stood.
        var fromUser = Position - user;
        fromUser.Y = 0f;
        if (Arrived && distance > LeaveBeyond && fromUser.Length() > StayNear)
            Arrived = false;
        else if (!Arrived && distance <= ArriveWithin && Speed <= 1f)
            Arrived = true;

        var wanted = 0f;
        if (!Arrived)
        {
            // Round a wall the way is longer than the straight line: it runs and keeps its speed by that.
            var far = float.IsFinite(wayLeft) ? MathF.Max(distance, wayLeft) : distance;
            running = running ? far > WalkWithin : far > RunBeyond;

            // Walking and running at the game's own speeds, which the animations fit, and a little faster the
            // further back it is, so that it closes up on a user who keeps moving. How much faster goes by the
            // user: toward one who stands it only ever runs, behind one who sprints it sprints.
            userSpeed = float.IsFinite(userSpeed) ? MathF.Max(userSpeed, 0f) : 0f;
            var most = MathF.Max(userSpeed - RunSpeed + CatchUp, 0f);
            var cruise = running
                ? MathF.Min(RunSpeed + MathF.Min(1.2f * MathF.Max(far - 1f, 0f), most), TopSpeed)
                : WalkSpeed + Math.Clamp(0.8f * (far - 0.4f), 0f, 0.7f);

            // Never faster than it can brake before its spot, and never so slow that it does not get there.
            var canBrake = MathF.Sqrt(2f * Brake * MathF.Max(far - ArriveWithin * 0.5f, 0f));
            wanted = MathF.Min(cruise, MathF.Max(canBrake, 0.35f));
        }
        else
        {
            running = false;
        }

        Speed += Math.Clamp(wanted - Speed, -Brake * dt, Gather * dt);
        if (Speed < 0.01f && wanted == 0f)
            Speed = 0f;

        if (!Arrived && distance > 1e-4f)
        {
            var straight = to / distance;
            if (via is { } point && point - Position is var leg && (leg with { Y = 0f }).LengthSquared() > 1e-6f)
                straight = Vector3.Normalize(leg with { Y = 0f });

            var direction = RoundTheUser(straight, user);
            Position += direction * MathF.Min(Speed * dt, distance);
            if (Speed > 0.25f)
                Facing = TurnToward(Facing, MathF.Atan2(direction.X, direction.Z), TurnMoving * dt);
            turning = false;
        }
        else if (Arrived)
        {
            LookAt(user, dt);
        }

        Gait = NextGait(Gait, Speed);
    }

    /// <summary>
    /// The way to go, bent round the user where the straight way would lead through them: as when the user turns
    /// right round and its spot is suddenly on their other side. Close to the user it only ever goes along past them
    /// or away, never nearer. Its spots all lie outside this, so arriving is never in the way.
    /// </summary>
    private Vector3 RoundTheUser(Vector3 direction, Vector3 user)
    {
        // Where the user will be in a moment, at the pace they go: a user who comes its way is stepped out of the
        // way of, not only one who stands.
        var pace = userPace;
        var nearest = float.MaxValue;
        var away = Vector3.Zero;
        foreach (var ahead in (ReadOnlySpan<float>)[0f, LookAhead * 0.5f, LookAhead])
        {
            var from = Position - (user + pace * ahead);
            from.Y = 0f;
            var gap = from.Length();
            if (gap < nearest)
                (nearest, away) = (gap, from);
        }

        if (nearest >= KeepClear || nearest < 1e-3f || !float.IsFinite(nearest))
            return direction;

        away /= nearest;
        var inward = Vector3.Dot(direction, away);
        var close = 1f - nearest / KeepClear;

        // Along past the user instead of toward them; head-on, round by the left.
        var along = inward < 0f ? direction - away * inward : direction;
        if (along.LengthSquared() < 1e-4f)
            along = new Vector3(away.Z, 0f, -away.X);

        // And the nearer it has come, or the user to it, the more it also steps away.
        var bent = Vector3.Normalize(along) * (1f - close) + away * (close * 2f);
        return bent.LengthSquared() > 1e-6f ? Vector3.Normalize(bent) : direction;
    }

    /// <summary> One frame of staying where it is: it slows to a stop and stands; it does not turn. </summary>
    public void Stay(float dt)
    {
        Teleported = false;
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.1f) : 0f;
        Speed = MathF.Max(0f, Speed - Brake * dt);
        if (Speed > 0f)
            Position += new Vector3(MathF.Sin(Facing), 0f, MathF.Cos(Facing)) * (Speed * dt);

        farFor = 0f;
        running = turning = false;
        Arrived = Speed == 0f;
        Gait = NextGait(Gait, Speed);
    }

    /// <summary> Standing, it turns toward a way to face, unhurried. </summary>
    public void TurnTo(float facing, float dt)
    {
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.1f) : 0f;
        Facing = TurnToward(Facing, facing, TurnStanding * dt);
    }

    /// <summary> Sets how high it stands; the ground is found outside. </summary>
    public void SetHeight(float y) => Position = Position with { Y = y };

    /// <summary> Standing, it turns to face the user, unhurried, and only once it looks clearly past them. </summary>
    private void LookAt(Vector3 user, float dt)
    {
        var to = user - Position;
        to.Y = 0f;
        if (to.LengthSquared() < 0.09f)
        {
            turning = false;
            return;
        }

        var wanted = MathF.Atan2(to.X, to.Z);
        var off = MathF.Abs(Wrap(wanted - Facing));
        if (!turning && off > LookSlack)
            turning = true;
        else if (turning && off < 0.01f)
            turning = false;

        if (turning)
            Facing = TurnToward(Facing, wanted, TurnStanding * dt);
    }

    /// <summary> The gait for a speed, holding on to the one it has near the edges so it does not flicker between two. </summary>
    public static Gait NextGait(Gait now, float speed)
    {
        if (speed < 0.15f)
            return Gait.Idle;

        return now switch
        {
            Gait.Sprint => speed > 7.0f ? Gait.Sprint : speed > 3.4f ? Gait.Run : Gait.Walk,
            Gait.Run => speed > 7.7f ? Gait.Sprint : speed > 3.4f ? Gait.Run : Gait.Walk,
            _ => speed > 7.7f ? Gait.Sprint : speed > 4.2f ? Gait.Run : Gait.Walk,
        };
    }

    /// <summary> An angle brought into -pi to pi. </summary>
    public static float Wrap(float angle)
    {
        if (!float.IsFinite(angle))
            return 0f;

        angle %= MathF.Tau;
        if (angle > MathF.PI)
            angle -= MathF.Tau;
        else if (angle < -MathF.PI)
            angle += MathF.Tau;
        return angle;
    }

    /// <summary> An angle turned toward another the short way round, by at most this much. </summary>
    public static float TurnToward(float from, float to, float most)
    {
        var off = Wrap(to - from);
        return Wrap(MathF.Abs(off) <= most ? to : from + MathF.Sign(off) * most);
    }
}

/// <summary>
/// Where one of the user's own companions came to rest while it follows, as its pairs are told: once it has stood
/// still for <see cref="SettleSeconds"/> (not moving, not turning), its place, the way it faces and where the user
/// stands. Only a rest somewhere new counts (further than <see cref="NewBeyond"/> from the last, or turned more than
/// <see cref="TurnBeyond"/>), so a companion that shuffles or turns a little says nothing new, and nothing at all is
/// said while it walks: one word per stop. On the pair's screen it then stands exactly there for as long as its owner
/// stands where they stood (see <see cref="MirrorMotion"/>). Pure arithmetic, so the offline checks run it.
/// </summary>
internal sealed class RestSpot
{
    public const float SettleSeconds = 0.5f;
    public const float NewBeyond = 0.20f;
    public static readonly float TurnBeyond = 15f * MathF.PI / 180f;

    // Standing still means moving less than this in all, and turning less than this, since it stopped.
    private const float StillWithin = 0.03f;
    private static readonly float StillTurn = 1.5f * MathF.PI / 180f;

    private Vector3 stillAt;
    private float stillFacing;
    private float stillFor;

    /// <summary> It came to rest somewhere while following, and this is where. </summary>
    public bool Known { get; private set; }

    public Vector3 At { get; private set; }

    public float Facing { get; private set; }

    /// <summary> Where the user stood as it came to rest there. </summary>
    public Vector3 OwnerAt { get; private set; }

    /// <summary> How many times it came to rest somewhere new: each is one word to its pairs. </summary>
    public int Settled { get; private set; }

    /// <param name="following"> It follows the user right now: not staying, not sitting or getting up, not standing in the user. Otherwise nothing is known. </param>
    public void Step(bool following, Vector3 position, float facing, float speed, Vector3 user, float dt)
    {
        if (!following)
        {
            Known = false;
            stillFor = 0f;
            (stillAt, stillFacing) = (position, facing);
            return;
        }

        var moved = position - stillAt;
        moved.Y = 0f;
        if (speed > 0.01f || moved.Length() > StillWithin || MathF.Abs(Steering.Wrap(facing - stillFacing)) > StillTurn)
        {
            (stillAt, stillFacing, stillFor) = (position, facing, 0f);
            return;
        }

        stillFor += float.IsFinite(dt) ? MathF.Max(dt, 0f) : 0f;
        if (stillFor < SettleSeconds)
            return;

        var off = position - At;
        off.Y = 0f;
        if (Known && off.Length() <= NewBeyond && MathF.Abs(Steering.Wrap(facing - Facing)) <= TurnBeyond)
            return;

        (Known, At, Facing, OwnerAt) = (true, position, facing, user);
        Settled++;
    }
}

/// <summary> Easing a height toward the ground under a companion, so steps and slopes do not jolt it. </summary>
internal static class Ground
{
    /// <summary> How far above its feet the search for ground starts: higher than a step, lower than a ceiling. </summary>
    public const float Above = 1.4f;

    /// <summary> How far down from there ground is looked for. </summary>
    public const float Reach = 8f;

    public static float Ease(float now, float ground, float dt)
    {
        if (!float.IsFinite(ground))
            return now;

        // A big difference is no slope: it is there at once.
        if (MathF.Abs(ground - now) > 2.5f || dt <= 0f)
            return ground;

        return now + (ground - now) * (1f - MathF.Exp(-18f * dt));
    }
}
