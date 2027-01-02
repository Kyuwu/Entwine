using System;
using System.Numerics;

namespace Entwine.Deform;

/// <summary> A body as far as it is in the way of a view: the places its limbs run between, in the world. </summary>
internal sealed class ShotBody
{
    /// <summary> The bones, in the order of <see cref="At"/>. </summary>
    public static readonly string[] Bones =
    [
        "j_kosi", "j_sebo_b", "j_sebo_c", "j_kao", "j_ude_a_l", "j_ude_b_l", "j_te_l", "j_ude_a_r", "j_ude_b_r", "j_te_r", "j_asi_a_l", "j_asi_b_l", "j_asi_d_l", "j_asi_a_r", "j_asi_b_r", "j_asi_d_r",
    ];

    public const int Hips = 0, Chest = 2, Head = 3, LeftShoulder = 4, RightShoulder = 7;

    /// <summary> The way the chest faces; zero where the bones do not tell. </summary>
    public Vector3 Front
    {
        get
        {
            var front = Vector3.Cross(At[LeftShoulder] - At[RightShoulder], At[Chest] - At[Hips]);
            return front.LengthSquared() > 1e-6f ? Vector3.Normalize(front) : Vector3.Zero;
        }
    }

    /// <summary> What runs from where to where, and how thick, in metres. </summary>
    public static readonly (int From, int To, float Thick)[] Limbs =
    [
        (0, 1, 0.11f), (1, 2, 0.10f), (2, 3, 0.06f), (3, 3, 0.11f), (4, 5, 0.045f), (5, 6, 0.035f), (7, 8, 0.045f), (8, 9, 0.035f), (0, 10, 0.09f), (10, 11, 0.08f), (11, 12, 0.055f), (0, 13, 0.09f), (13, 14, 0.08f), (14, 15, 0.055f),
    ];

    public readonly Vector3[] At = new Vector3[Bones.Length];

    /// <summary> It is there this frame. </summary>
    public bool Here;

    private readonly BoneRef[] found = new BoneRef[Bones.Length];
    private PoseEditor? of;
    private int rigs;

    /// <summary> Where a body is now. A bone it does not have counts as where the one before it in the list is. </summary>
    public void Take(PoseEditor? editor)
    {
        Here = false;
        if (editor is not { Ready: true })
            return;

        if (!ReferenceEquals(of, editor) || rigs != editor.Rigs)
        {
            (of, rigs) = (editor, editor.Rigs);
            for (var k = 0; k < Bones.Length; k++)
                found[k] = editor.Find(Bones[k]);
        }

        for (var k = 0; k < Bones.Length; k++)
        {
            if (found[k].Valid && editor.TryGet(found[k], out var at))
                At[k] = editor.ToWorld(at.Pos);
            else if (k == Hips)
                return;
            else
                At[k] = At[k - 1];
        }

        Here = true;
    }
}

/// <summary> What a shot needs of a frame: the user, the other one (null alone), where they meet, and which way it goes in there (zero when unknown).
/// "Whole": show all of them, as in a dance. "Turn" changes with every animation, and "Going" is true while they are on their way into it. </summary>
internal readonly record struct ShotSight(ShotBody One, ShotBody? Two, Vector3 At, Vector3 Into, bool Whole = false, int Turn = 0, bool Going = false);

/// <summary> Where a shot looks from: round the two and how steeply, aside of them and leaning, in radians, and how many times as far off as by itself. </summary>
internal readonly record struct ShotPose(float Round, float Rise, float Right, float Up, float Twist, float Zoom)
{
    /// <summary> On the way from one to the other, the shorter way round, slow at both ends. </summary>
    public static ShotPose Between(in ShotPose a, in ShotPose b, float part)
    {
        part = float.IsFinite(part) ? Math.Clamp(part, 0f, 1f) : 1f;
        part = part * part * (3f - 2f * part);
        static float Turn(float from, float to, float by) => from + MathF.IEEERemainder(to - from, MathF.Tau) * by;
        return new ShotPose(Turn(a.Round, b.Round, part), float.Lerp(a.Rise, b.Rise, part), float.Lerp(a.Right, b.Right, part), float.Lerp(a.Up, b.Up, part), Turn(a.Twist, b.Twist, part), float.Lerp(a.Zoom, b.Zoom, part));
    }
}

/// <summary> Finds a good shot from outside: near where the two meet with no limb before it, or all of them in a dance or a hug.
/// It averages what each angle shows, moves only for a clearly better one, and never by itself once the user turned the view. </summary>
internal sealed class ShotLook
{
    /// <summary> The places looked over: so many round, at each of these heights in degrees; and how many of them a frame. </summary>
    private const int Round = 16, AFrame = 8;
    private static readonly float[] Heights = [2f, 18f, 36f, 58f];

    /// <summary> How long what a place shows is averaged over, how long the view stays at least, and how much better another has to be. </summary>
    private const float KeptFor = 1f, StaysFor = 4f, Better = 0.22f;

    /// <summary> How long the view takes to go to another place, how soon what the user turned is gone on the way, how long it takes to follow the two, to go further off again after something was in the way,
    /// and to come to rest, all in seconds. </summary>
    private const float GoesFor = 1.6f, GlideFor = 0.45f, FollowFor = 0.6f, BackFor = 0.3f, RestsFor = 0.2f;

    /// <summary> How near and how far it is by itself, in metres, for the place where they meet and for all of them; how many times as far as they reach; and never nearer than this. </summary>
    private const float Nearest = 1.15f, Furthest = 2.5f, FurthestWhole = 5f, Fits = 2.3f, NearestEver = 0.4f;

    /// <summary> How many times nearer and further the user can zoom. </summary>
    private const float ZoomLeast = 0.4f, ZoomMost = 3.5f;

    private readonly float[] shows = new float[Round * Heights.Length];
    private readonly ViewDrag drag = new();
    private int next, pick = -1;
    private float since, far, stands, zoom = 1f, zoomLast;
    private Vector3 focus, middle;
    private bool begun, whole;

    /// <summary> Where round the two it is without what the user turned, how fast that changes, and where it goes: to the place picked last, or nowhere. In radians. </summary>
    private float yaw, pitch, yawBy, pitchBy, aimYaw, aimPitch;

    /// <summary> After a new animation began: how long the two take to be in it, when before that all places are looked at anew, and how much of it is left, in seconds. The view stays where it is meanwhile;
    /// and turned by less than this then, in radians, it goes to its own all the same. </summary>
    private const float SettlesFor = 1.1f, LooksAnew = 0.4f, Nudge = 0.26f;
    private float settles;

    /// <summary> Which animation it is the shot of; and how long it waited for the two to be in it, in seconds, which it does for so long at the most: held still in group pose they never are. </summary>
    private int turn;
    private float waited;
    private const float WaitsMost = 8f;

    /// <summary> How many places are still to be looked at anew, and what the keys turned goes back by itself. </summary>
    private int anew;
    private bool eases;

    /// <summary> It swings slowly to and fro round the two by itself: how far, in radians, and how long that takes, in seconds. </summary>
    public bool Drifts;
    private const float DriftYaw = 20f * MathF.PI / 180f, DriftPitch = 3f * MathF.PI / 180f, DriftFor = 42f, DriftPitchFor = 29f, DriftIn = 2f;
    private float drift, drifted;

    /// <summary> How far the keys have it look aside of where it would, to the right and up, and how far it leans to the right, in radians; and how far they can, and how steeply it can look at all. Group pose
    /// has 50 degrees to either side as well, and less up and down, for it is about one who stands. </summary>
    private float right, up, twist;
    private const float AsideMost = 50f * MathF.PI / 180f, LooksMost = 85f * MathF.PI / 180f;

    /// <summary> It goes nowhere else by itself: it is filmed. </summary>
    public bool Stays;

    /// <summary> Where it is without the drift, as the user has it; and a way it goes instead while that is not null, and how much of it is done. </summary>
    public ShotPose Pose => new(yaw + drag.Yaw, pitch + drag.Pitch, right, up, twist, zoom);
    public (ShotPose From, ShotPose To, float Part)? Glides;

    /// <summary> Where the view is from, and what it turns round. </summary>
    public Vector3 From { get; private set; }

    public Vector3 Centre => Vector3.Lerp(focus, middle, 0.3f);

    /// <summary> How far a wall lets the view go back from there, this way; as far as asked where there is none. </summary>
    public Func<Vector3, Vector3, float, float>? Room;

    /// <summary> For the checks: how well the picked place shows it, 0 to about 1; and how well the best one would. </summary>
    public float Shows => pick >= 0 ? shows[pick] : 0f;
    public float Best => shows[BestPlace()];

    /// <summary> Everything anew at the next frame. </summary>
    public void Reset()
    {
        (begun, whole, pick, next, since, zoom, zoomLast) = (false, false, -1, 0, 0f, 1f, 0f);
        (right, up, twist, yawBy, pitchBy) = (0f, 0f, 0f, 0f, 0f);
        (eases, settles, waited, anew, drift, drifted) = (false, 0f, 0f, 0, 0f, 0f);
        (Stays, Glides) = (false, null);
        drag.Reset();
    }

    /// <summary> Another animation begins: what the user turned was for the one before, and so was the angle. Once the two are in it, the view goes to where that shows best. How near it is stays. </summary>
    public void Fresh()
    {
        if (!begun)
            return;

        TakeOver();
        (settles, waited) = (SettlesFor, 0f);
    }

    private int BestPlace()
    {
        var best = 0;
        for (var k = 1; k < shows.Length; k++)
            if (shows[k] > shows[best])
                best = k;
        return best;
    }

    private void Pick(int place)
    {
        (pick, since) = (place, 0f);
        (aimYaw, aimPitch) = AnglesOf(place);
    }

    /// <summary> The view goes on by itself from where the user had it, and at first nowhere: nothing jumps. </summary>
    private void TakeOver()
    {
        yaw = MathF.IEEERemainder(yaw + drag.Yaw, MathF.Tau);
        pitch = Math.Clamp(pitch + drag.Pitch, -ViewDrag.PitchMost, ViewDrag.PitchMost);
        (aimYaw, aimPitch) = (yaw, pitch);
        drag.Back();
        eases = true;
    }

    /// <summary> The keys of group pose, which does it just so: they turn the camera where it is, at the speed set for the keyboard, and it stays so until it is put back. </summary>
    public void Steer(in Entwine.Intimate.ShotKeys keys, float speed, float dt, float padSpeed = 0.5f)
    {
        if (keys.Back)
        {
            PutBack();
            return;
        }

        // Where it looks comes first there as well; and a stick goes up and down half as fast.
        var (by, pad) = (Turns(speed), Turns(padSpeed));
        var (toRight, toUp) = (keys.Right * by + keys.PadRight * pad, keys.Up * by + keys.PadUp * pad * 0.5f);
        Aside(toRight, toUp, toRight == 0f && toUp == 0f ? keys.Twist * by : 0f);

        float Turns(float at) => (Math.Clamp(float.IsFinite(at) ? at : 0.5f, 0f, 1f) * MathF.PI + MathF.PI / 6f) * 0.4f * Math.Clamp(dt, 0f, 0.1f);
    }

    /// <summary> Looks so much further to the right and up, and leans so much more to the right: no further than it goes, but what is further already is not taken back for that. </summary>
    public void Aside(float byRight, float byUp, float byTwist)
    {
        if (!float.IsFinite(byRight + byUp + byTwist) || (byRight == 0f && byUp == 0f && byTwist == 0f))
            return;

        eases = false;
        right = Towards(right, byRight, -AsideMost, AsideMost);
        if (byUp != 0f)
        {
            // Only what is to be seen of it, or the way back would do nothing at first: also where the mouse went further since.
            var rise = pitch + drag.Pitch + Swing.Rise;
            up = Math.Clamp(rise + up, -LooksMost, LooksMost) - rise;
            up = Towards(up, byUp, MathF.Max(-AsideMost, -LooksMost - rise), MathF.Min(AsideMost, LooksMost - rise));
        }

        twist = Towards(twist, byTwist, -MathF.PI, MathF.PI);
    }

    private static float Towards(float at, float by, float least, float most)
        => by > 0f ? MathF.Max(at, MathF.Min(at + by, most)) : by < 0f ? MathF.Min(at, MathF.Max(at + by, least)) : at;

    /// <summary> Straight at it again, as the key for that does: the shot may also go where it shows best again. </summary>
    public void PutBack()
    {
        (right, up, twist, eases) = (0f, 0f, 0f, false);
        drag.Back();
        if (pick >= 0)
            (aimYaw, aimPitch) = AnglesOf(pick);
    }

    /// <summary> The user turned it themselves: it goes nowhere else by itself. </summary>
    private bool ByHand => drag.Used || !eases && (right != 0f || up != 0f || twist != 0f);

    /// <summary> The game's own view of this frame, and how far off its camera is asked to be: what the user turned and zoomed there. </summary>
    public void Turned(in Matrix4x4 view, float distance)
    {
        drag.Turned(view);
        if (!(distance > 0.1f) || !float.IsFinite(distance))
            return;
        if (zoomLast > 0f)
            Zooms(distance / zoomLast);
        zoomLast = distance;
    }

    /// <summary> The same by the angles the game's camera looks along (<see cref="ViewDrag.Turned(float, float)"/>). </summary>
    public void Turned(float yawNow, float pitchNow) => drag.Turned(yawNow, pitchNow);

    /// <summary> So many times as far off as it was. </summary>
    public void Zooms(float by)
    {
        if (by > 0f && float.IsFinite(by))
            zoom = Math.Clamp(zoom * by, ZoomLeast, ZoomMost);
    }

    /// <summary> The game's camera was put somewhere else, and not by the user, as when group pose begins and ends: the shot stays as it is, and goes by what is turned from there on. </summary>
    public void Rebase()
    {
        drag.Rebase();
        zoomLast = 0f;
    }

    /// <summary> Where the two are this frame. </summary>
    public void Follow(in ShotSight sight, float dt)
    {
        var (one, two, at, into) = (sight.One, sight.Two, sight.At, sight.Into);
        if (!one.Here || !Ok(at) || !float.IsFinite(dt))
            return;

        dt = MathF.Max(dt, 0f);
        if (begun && sight.Turn != turn)
            Fresh();
        else if (!begun && sight.Going)
            (settles, waited) = (SettlesFor, 0f);
        turn = sight.Turn;
        if (two is { Here: false })
            two = null;

        // From where they meet to all of them, or back: what each place shows is something else then.
        if (begun && whole != sight.Whole)
            anew = shows.Length;
        whole = sight.Whole;

        var centre = two == null ? Trunk(one) : (Trunk(one) + Trunk(two)) * 0.5f;
        if (whole)
            at = centre;
        var part = begun ? Part(dt, FollowFor) : 1f;
        (focus, middle) = (Vector3.Lerp(focus, at, part), Vector3.Lerp(middle, centre, part));

        // Far enough for both trunks and heads, or for all of them.
        var wide = 0f;
        foreach (var body in (ReadOnlySpan<ShotBody?>)[one, two])
            for (var k = 0; body != null && k < (whole ? body.At.Length : ShotBody.Head + 1); k++)
                wide = MathF.Max(wide, Vector3.Distance(body.At[k], Centre));
        var wants = Math.Clamp(wide * Fits, Nearest, whole ? FurthestWhole : Furthest);
        far = begun ? float.Lerp(far, wants, part) : wants;
        stands = begun ? float.Lerp(stands, far * zoom, Part(dt, BackFor)) : far * zoom;

        var low = float.MaxValue;
        foreach (var body in (ReadOnlySpan<ShotBody?>)[one, two])
            for (var k = 0; body != null && k < body.At.Length; k++)
                low = MathF.Min(low, body.At[k].Y);

        // Not while they are still on their way.
        if (settles > 0f && sight.Going && waited < WaitsMost)
        {
            waited += dt;
            settles = SettlesFor;
        }

        var before = settles;
        settles = MathF.Max(0f, settles - MathF.Min(dt, 0.1f));
        if (before > LooksAnew && settles <= LooksAnew)
            anew = shows.Length;

        for (var k = begun ? AFrame : shows.Length; k > 0; k--)
        {
            var now = Judge(next, one, two, into, low);
            shows[next] = begun && anew <= 0 ? float.Lerp(shows[next], now, Part(dt * shows.Length / AFrame, KeptFor)) : now;
            anew = Math.Max(0, anew - 1);
            next = (next + 1) % shows.Length;
        }

        since += dt;
        var best = BestPlace();
        if (pick < 0)
        {
            Pick(best);
        }
        else if (before > 0f && settles <= 0f)
        {
            // They are in it now. What the user turned meanwhile stays, but for a nudge.
            if (!ByHand || TurnedBy() < Nudge)
            {
                TakeOver();
                Pick(best);
            }
        }
        else if (!Stays && !ByHand && settles <= 0f && since > StaysFor && shows[best] > shows[pick] + Better)
        {
            Pick(best);
        }

        if (eases)
        {
            var back = Part(dt, GlideFor);
            (right, up, twist) = (float.Lerp(right, 0f, back), float.Lerp(up, 0f, back), float.Lerp(twist, 0f, back));
            if (MathF.Abs(right) + MathF.Abs(up) + MathF.Abs(twist) < 1e-3f)
                (right, up, twist, eases) = (0f, 0f, 0f, false);
        }

        drift = Math.Clamp(drift + (Drifts ? 1f : -1f) * MathF.Min(dt, 0.1f) / DriftIn, 0f, 1f);
        drifted = drift > 0f ? drifted + MathF.Min(dt, 0.1f) : 0f;

        if (!begun)
        {
            (yaw, pitch, yawBy, pitchBy) = (aimYaw, aimPitch, 0f, 0f);
        }
        else if (settles > 0f)
        {
            // Comes to rest where it is.
            var step = MathF.Min(dt, 0.1f);
            (yaw, pitch) = (MathF.IEEERemainder(yaw + yawBy * step, MathF.Tau), Math.Clamp(pitch + pitchBy * step, -ViewDrag.PitchMost, ViewDrag.PitchMost));
            var rests = MathF.Exp(-step / RestsFor);
            (yawBy, pitchBy, aimYaw, aimPitch) = (yawBy * rests, pitchBy * rests, yaw, pitch);
        }
        else
        {
            // Slow at both ends: it sets off gently and arrives so.
            yaw = MathF.IEEERemainder(DeformMath.Ease(yaw, yaw + MathF.IEEERemainder(aimYaw - yaw, MathF.Tau), ref yawBy, dt, GoesFor), MathF.Tau);
            pitch = DeformMath.Ease(pitch, aimPitch, ref pitchBy, dt, GoesFor);
        }

        begun = true;
        drag.Limit(pitch);
    }

    /// <summary> Where the drift has it now. </summary>
    private (float Round, float Rise) Swing
    {
        get
        {
            var much = drift * drift * (3f - 2f * drift);
            return (much * DriftYaw * MathF.Sin(drifted * MathF.Tau / DriftFor), much * DriftPitch * MathF.Sin(drifted * MathF.Tau / DriftPitchFor));
        }
    }

    /// <summary> How far the user turned it themselves, all in all, in radians. </summary>
    private float TurnedBy() => MathF.Abs(drag.Yaw) + MathF.Abs(drag.Pitch) + (eases ? 0f : MathF.Abs(right) + MathF.Abs(up) + MathF.Abs(twist));

    /// <summary> The view from there, as the game has its own. </summary>
    public Matrix4x4 View()
    {
        var (swing, at) = (Glides == null ? Swing : default, Glides is { } way0 ? ShotPose.Between(way0.From, way0.To, way0.Part) : Pose);
        var (round, rise) = (at.Round + swing.Round, at.Rise + swing.Rise);
        var way = Way(round, Math.Clamp(rise, -ViewDrag.PitchMost, ViewDrag.PitchMost));

        // Before a wall or a bedpost at once, and away from it again softly.
        if (Room != null)
            stands = MathF.Min(stands, Room(Centre, -way, stands));
        stands = MathF.Max(stands, NearestEver);
        var off = Glides == null ? stands : MathF.Max(far * at.Zoom, NearestEver);
        From = Centre - way * (Glides != null && Room != null ? MathF.Max(MathF.Min(off, Room(Centre, -way, off)), NearestEver) : off);
        var looks = Way(round - at.Right, Math.Clamp(rise + at.Up, -LooksMost, LooksMost));
        return Matrix4x4.CreateLookAt(From, From + looks, Vector3.Transform(Vector3.UnitY, Quaternion.CreateFromAxisAngle(looks, at.Twist)));
    }

    private static (float Yaw, float Pitch) AnglesOf(int place) => (place % Round * MathF.Tau / Round, -Heights[place / Round] * MathF.PI / 180f);

    private static Vector3 Way(float yaw, float pitch)
    {
        var (sin, cos) = MathF.SinCos(yaw);
        var (rise, flat) = MathF.SinCos(pitch);
        return new Vector3(sin * flat, rise, cos * flat);
    }

    /// <summary> How well a place shows it: most of all where they meet with nothing before it, then the heads, and rather from the side than along the two. </summary>
    private float Judge(int place, ShotBody one, ShotBody? two, Vector3 into, float low)
    {
        var (toYaw, toPitch) = AnglesOf(place);
        var way = Way(toYaw, toPitch);
        var from = Centre - way * far;
        if (from.Y < low + 0.1f)
            return 0f;
        if (Room != null && Room(Centre, -way, far) < far * 0.7f)
            return 0f;

        if (whole)
        {
            // All of them: faces and trunks with nothing before them, and rather from where they face.
            var (trunks, faces, front) = (Free(from, one.At[ShotBody.Chest], one, two), Free(from, one.At[ShotBody.Head], one, two), -Vector3.Dot(one.Front, way));
            if (two != null)
                (trunks, faces, front) = ((trunks + Free(from, two.At[ShotBody.Chest], one, two)) * 0.5f, (faces + Free(from, two.At[ShotBody.Head], one, two)) * 0.5f, (front - Vector3.Dot(two.Front, way)) * 0.5f);
            return 0.3f * trunks + 0.4f * faces + 0.25f * MathF.Max(0f, 0.5f + 0.5f * front) - 0.0012f * MathF.Abs(-toPitch * 57.3f - 12f);
        }

        // Where they meet and right round it.
        var up = Vector3.Normalize(Vector3.UnitY - way * way.Y);
        var side = Vector3.Cross(way, up);
        var meets = (2f * Free(from, focus, one, two) + Free(from, focus + up * 0.07f, one, two) + Free(from, focus + side * 0.07f, one, two) + Free(from, focus - side * 0.07f, one, two)) / 5f;
        var heads = Free(from, one.At[ShotBody.Head], one, two);
        if (two != null)
            heads = (heads + Free(from, two.At[ShotBody.Head], one, two)) * 0.5f;

        var line = into.LengthSquared() > 0.25f ? into : two != null ? two.At[ShotBody.Hips] - one.At[ShotBody.Hips] : one.At[ShotBody.Chest] - one.At[ShotBody.Hips];
        var along = line.LengthSquared() > 1e-4f ? MathF.Abs(Vector3.Dot(Vector3.Normalize(line), way)) : 0f;
        return 0.6f * meets + 0.15f * heads + 0.2f * (1f - along * along) - 0.0012f * MathF.Abs(-toPitch * 57.3f - 20f);
    }

    /// <summary> How free the way is from the view to a place: 1 with nothing near it, 0 with something right before it. The last bit does not count, where the two touch anyhow. </summary>
    private static float Free(Vector3 from, Vector3 to, ShotBody one, ShotBody? two)
    {
        var length = Vector3.Distance(from, to);
        if (length < 0.3f)
            return 0f;

        to = Vector3.Lerp(from, to, 1f - 0.13f / length);
        var free = 1f;
        foreach (var body in (ReadOnlySpan<ShotBody?>)[one, two])
        {
            if (body == null)
                continue;
            foreach (var (a, b, thick) in ShotBody.Limbs)
            {
                LinkEngine.Closest(from, to, body.At[a], body.At[b], out var near, out var on);
                var gap = Vector3.Distance(near, on) - thick;
                if (gap < 0.03f)
                    free = MathF.Min(free, MathF.Max(0f, (gap + 0.02f) / 0.05f));
                if (free <= 0f)
                    return 0f;
            }
        }

        return free;
    }

    /// <summary> Where two bodies meet as far as their bones tell: the hips of the one with the hips or the mouth of the other, whichever are nearest; faces only when they are much nearer. </summary>
    public static Vector3 Meets(ShotBody one, ShotBody two)
    {
        var (hips, others, face, theirs) = (one.At[ShotBody.Hips], two.At[ShotBody.Hips], one.At[ShotBody.Head], two.At[ShotBody.Head]);
        var (best, at) = (Vector3.Distance(hips, others), (hips + others) * 0.5f);
        if (Vector3.Distance(hips, theirs) is var a && a < best)
            (best, at) = (a, hips);
        if (Vector3.Distance(face, others) is var b && b < best)
            (best, at) = (b, others);
        return Vector3.Distance(face, theirs) + 0.3f < best ? (face + theirs) * 0.5f : at;
    }

    private static Vector3 Trunk(ShotBody of) => (of.At[ShotBody.Hips] + of.At[ShotBody.Chest]) * 0.5f;

    private static float Part(float dt, float time) => 1f - MathF.Exp(-MathF.Max(dt, 0f) / time);

    private static bool Ok(Vector3 of) => float.IsFinite(of.X + of.Y + of.Z);
}

/// <summary> When a shot has been long enough: once the animation that played in it is over. Another one that begins right after it goes on in the same shot; where none played at all it is not for this to
/// say. </summary>
internal sealed class ShotUntil
{
    /// <summary> How long nothing may play, in milliseconds: from one animation to the next takes most of a second. </summary>
    private const long Waits = 1200;

    private long since;

    /// <summary> There was an animation in it: it is over with that, and not with a round. </summary>
    public bool Animated { get; private set; }

    public void Begin() => (Animated, since) = (false, 0);

    /// <param name="plays"> An animation of the Animations tab plays on the user. </param>
    /// <param name="coming"> One was chosen and its files are still being opened: that keeps the shot, but one that never begins was none. </param>
    public bool Over(bool plays, bool coming, long now)
    {
        Animated |= plays;
        if (plays || coming)
            since = now;
        return Animated && now - since > Waits;
    }
}
