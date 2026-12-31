using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;

namespace Entwine.Tests;

/// <summary> Which folder of the tab an animation is in and what that can be narrowed to, on small previews made up here: somebody stands, sits, kneels or lies, and goes to and fro. </summary>
internal static class AnimsKindTests
{
    public static void Run(T t)
    {
        Folders(t);
        Choices(t);
        Moves(t);
        Odd(t);
        Alone(t);
        Kept(t);
    }

    // ---- made-up people ----

    private enum Legs { Down, Forward, Under, Along, Knees }

    /// <summary> Somebody with their hips there, facing <paramref name="Yaw"/> degrees round from +Z, their trunk leant forward and to the side by so many. </summary>
    private readonly record struct Pose(Vector3 Hips, float Yaw, Legs Legs, float Lean = 0f, float Aside = 0f, float Size = 1f)
    {
        public Pose Moved(float x) => this with { Hips = Hips + new Vector3(x, 0f, 0f) };
    }

    private static Pose Stands(float x, float z, float yaw) => new(new Vector3(x, 0.93f, z), yaw, Legs.Down);
    private static Pose Sits(float x, float z, float yaw, float seat = 0f) => new(new Vector3(x, seat + 0.1f, z), yaw, seat > 0f ? Legs.Under : Legs.Forward);
    private static Pose Kneels(float x, float z, float yaw, float lean = 0f) => new(new Vector3(x, 0.46f, z), yaw, Legs.Under, lean);

    /// <summary> With the knees on the floor under the hips, however high those are. </summary>
    private static Pose OnKnees(float x, float z, float yaw, float hips, float lean = 90f) => new(new Vector3(x, hips, z), yaw, Legs.Knees, lean);
    private static Pose OnFront(float x, float z, float yaw, float hips = 0.12f) => new(new Vector3(x, hips, z), yaw, Legs.Along, 88f);
    private static Pose OnBack(float x, float z, float yaw) => new(new Vector3(x, 0.1f, z), yaw, Legs.Along, -88f);
    private static Pose OnSide(float x, float z, float yaw) => new(new Vector3(x, 0.15f, z), yaw, Legs.Along, 0f, 86f);

    private static void Joints(Pose pose, Span<Vector3> into)
    {
        const float round = MathF.PI / 180f;
        var facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, pose.Yaw * round);
        var trunk = facing * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pose.Lean * round) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -pose.Aside * round);
        Vector3 On(Quaternion q, float x, float y, float z) => new Vector3(pose.Hips.X, pose.Hips.Y * pose.Size, pose.Hips.Z) + Vector3.Transform(new Vector3(x, y, z) * pose.Size, q);
        for (var (j, up) = ((int)FigureJoint.Hips, new[] { 0f, 0.1f, 0.28f, 0.46f, 0.55f, 0.75f }); j <= (int)FigureJoint.Crown; j++)
            into[j] = On(trunk, 0f, up[j], 0f);
        foreach (var (side, arm, leg) in new[] { (1f, (int)FigureJoint.ShoulderL, (int)FigureJoint.HipL), (-1f, (int)FigureJoint.ShoulderR, (int)FigureJoint.HipR) })
        {
            for (var k = 0; k < 4; k++)
                into[arm + k] = On(trunk, side * 0.17f, 0.43f - 0.24f * k, 0.02f * k);
            var (q, knee, foot) = pose.Legs switch
            {
                Legs.Down => (facing, new Vector3(0f, -0.42f, 0.02f), new Vector3(0f, -0.84f, 0f)),
                Legs.Forward => (facing, new Vector3(0f, 0.04f, 0.42f), new Vector3(0f, -0.02f, 0.84f)),
                Legs.Under => (facing, new Vector3(0f, -0.1f, 0.4f), new Vector3(0f, -0.4f, 0.1f)),
                Legs.Knees => (facing, new Vector3(0f, 0.05f - pose.Hips.Y, 0.05f), new Vector3(0f, 0.07f - pose.Hips.Y, -0.36f)),
                _ => (trunk, new Vector3(0f, -0.42f, 0.02f), new Vector3(0f, -0.84f, 0f)),
            };
            into[leg] = On(q, side * 0.09f, 0f, 0f);
            into[leg + 1] = On(q, side * 0.09f + knee.X, knee.Y, knee.Z);
            into[leg + 2] = On(q, side * 0.09f + foot.X, foot.Y, foot.Z);
            into[leg + 3] = On(q, side * 0.09f + foot.X, foot.Y - 0.02f, foot.Z + 0.12f);
        }
    }

    private delegate void Fill(float part, Span<Vector3> joints);

    /// <summary> A preview as it is read from the disk, with everybody where <paramref name="at"/> puts them at so much of a round. </summary>
    private static PreviewClip Clip(Fill at, float seconds = 2f, int keys = 24)
    {
        var numbers = new int[3 * PreviewClip.Joints * keys];
        Span<Vector3> joints = stackalloc Vector3[PreviewClip.Joints];
        for (var k = 0; k < keys; k++)
        {
            at((float)k / keys, joints);
            for (var i = 0; i < 3 * PreviewClip.Joints; i++)
                numbers[3 * PreviewClip.Joints * k + i] = (int)MathF.Round(joints[i / 3][i % 3] / 0.002f);
        }

        return PreviewClip.Read(Bytes(numbers, keys, seconds, seconds));
    }

    private static byte[] Bytes(int[] numbers, int keys, float seconds, float shown)
    {
        var to = new NumberPacker();
        to.Plain(1, 8);
        to.Plain((uint)keys, 6);
        to.Plain(101, 16);
        to.Plain(BitConverter.SingleToUInt32Bits(seconds), 32);
        to.Plain(BitConverter.SingleToUInt32Bits(shown), 32);
        var models = NumberPacker.RowModels();
        for (var i = 0; i < 3 * PreviewClip.Joints; i++)
            to.Row(models, numbers, i, 3 * PreviewClip.Joints, keys);
        return to.Done();
    }

    private static PreviewClip Still(Pose pose) => Clip((_, joints) => Joints(pose, joints));

    /// <summary> Somebody all of whom goes to and fro, so many metres a second on average. </summary>
    private static PreviewClip Moving(Pose pose, float speed) => Clip((part, joints) => Joints(pose.Moved(speed * 2f / 4f * MathF.Sin(MathF.Tau * part)), joints));

    /// <summary> Of two, and the same whichever of them is asked for first. </summary>
    private static AnimKind Of(PreviewClip? a, PreviewClip? b, AnimPlace place = AnimPlace.Ground, bool ownSpots = false)
    {
        var (one, other) = (AnimKind.Of(place, ownSpots, [a, b]), AnimKind.Of(place, ownSpots, [b, a]));
        return one == other ? one : throw new InvalidOperationException($"{one} one way round and {other} the other");
    }

    private static AnimKind Of(Pose a, Pose b, AnimPlace place = AnimPlace.Ground, bool ownSpots = false) => Of(Still(a), Still(b), place, ownSpots);

    // ---- the folders ----

    private static void Folders(T t)
    {
        void Is(string what, AnimKind kind, AnimFolder folder, bool plain = true) => t.Check($"folders: {what} ({kind})", kind.Folder == folder && kind.Plain == plain);

        Is("two who stand", Of(Stands(0f, -0.15f, 0f), Stands(0f, 0.15f, 180f)), AnimFolder.Standing);
        Is("one who stands and one who kneels are standing, and no picture of it", Of(Stands(0f, -0.2f, 0f), Kneels(0f, 0.2f, 180f)), AnimFolder.Standing, plain: false);
        Is("one who stands and one across their arms", Of(Stands(0f, -0.1f, 0f), OnBack(0f, 0.2f, 90f) with { Hips = new Vector3(0f, 1f, 0.2f) }), AnimFolder.Carrying);
        Is("one who has the other on their back", Of(Stands(0f, 0.1f, 0f), Sits(0f, -0.15f, 0f) with { Hips = new Vector3(0f, 1.05f, -0.15f) }), AnimFolder.Carrying);
        Is("one who has the other before them, legs round them", Of(Stands(0f, -0.1f, 0f), Sits(0f, 0.12f, 180f) with { Hips = new Vector3(0f, 0.86f, 0.12f) }), AnimFolder.Carrying);
        Is("one who has the other over their shoulder", Of(Stands(0f, 0f, 0f), Sits(0f, 0.1f, 180f) with { Hips = new Vector3(0f, 1.35f, 0.1f), Lean = 170f }), AnimFolder.Carrying);
        foreach (var size in new[] { 0.85f, 1.3f })
            Is($"the same with one {size} times as large", Of(Stands(0f, -0.1f, 0f) with { Size = size }, OnBack(0f, 0.2f, 90f) with { Hips = new Vector3(0f, 1f, 0.2f) }), AnimFolder.Carrying);
        Is("one held up by somebody who kneels", Of(Kneels(0f, 0f, 0f), OnBack(0f, 0.2f, 90f) with { Hips = new Vector3(0f, 1f, 0.2f) }), AnimFolder.Sitting);
        Is("one held up by somebody on a chair", Of(Stands(0f, 0f, 0f), OnBack(0f, 0.2f, 90f) with { Hips = new Vector3(0f, 1f, 0.2f) }, AnimPlace.Chair), AnimFolder.Seat, plain: false);
        Is("two who sit on the ground", Of(Sits(-0.2f, 0f, 0f), Sits(0.2f, 0f, 0f)), AnimFolder.Sitting);
        Is("two who kneel, and one bent over on their knees", Of(Kneels(0f, -0.2f, 0f), Kneels(0f, 0.25f, 0f, lean: 80f)), AnimFolder.Sitting);
        Is("one who lies on the back, and one who kneels", Of(OnBack(0f, 0f, 0f), Kneels(0f, 0.4f, 180f)), AnimFolder.OneLies);
        Is("one who lies, and one who stands", Of(OnBack(0f, 0f, 0f), Stands(0f, 0.6f, 180f)), AnimFolder.OneLies);
        Is("two who lie, on the back and on the side", Of(OnBack(-0.2f, 0f, 0f), OnSide(0.2f, 0f, 0f)), AnimFolder.BothLie);
        Is("made for a chair, and both sit", Of(Sits(-0.2f, 0f, 0f, seat: 0.45f), Sits(0.2f, 0f, 0f, seat: 0.45f), AnimPlace.Chair), AnimFolder.Seat);
        Is("made for a chair, one stands: no picture of it", Of(Stands(0f, -0.3f, 0f), Sits(0f, 0f, 0f, seat: 0.45f), AnimPlace.Chair), AnimFolder.Seat, plain: false);
        Is("made for a bed, and both lie", Of(OnSide(0f, -0.15f, 0f), OnSide(0f, 0.15f, 0f), AnimPlace.Bed), AnimFolder.Bed);
        Is("made for a bed, one sits: no picture of it", Of(Sits(0f, -0.3f, 0f), OnBack(0f, 0.2f, 90f), AnimPlace.Bed), AnimFolder.Bed, plain: false);
        Is("an emote is made for no place", Of(OnBack(-0.2f, 0f, 0f), OnBack(0.2f, 0f, 0f), AnimPlace.Free), AnimFolder.BothLie);

        // On hands and knees is not lying, and a few centimetres change nothing about that.
        var low = new[] { 0.24f, 0.28f, 0.32f, 0.35f, 0.38f, 0.46f }.Select(h => (Hips: h, Kind: Of(Kneels(0f, -0.3f, 0f), OnKnees(0f, 0f, 0f, h)))).ToArray();
        t.Check($"folders: one on hands and knees before one who kneels, however low the hips are ({string.Join("; ", low.Where(l => l.Kind.Folder != AnimFolder.Sitting))})", low.All(l => l.Kind.Folder == AnimFolder.Sitting));
        Is("on their knees over somebody who lies is lying on them", Of(OnBack(0f, 0f, 0f), OnKnees(0f, 0f, 180f, 0.3f)), AnimFolder.BothLie);
        Is("lying on the back with the hips up and the legs under them is lying", Of(Sits(0f, -0.4f, 0f), OnKnees(0f, 0f, 0f, 0.3f, lean: -105f)), AnimFolder.OneLies);

        // Somebody can lie on something as well.
        foreach (var high in new[] { 0.45f, 0.6f, 0.88f })
            Is($"on the back on a table {high} high, and one who stands", Of(OnBack(0f, 0f, 0f) with { Hips = new Vector3(0f, high, 0f) }, Stands(0f, 0.35f, 180f)), AnimFolder.OneLies);
        Is("on the side on a couch, and one who kneels before it", Of(OnSide(0f, 0f, 0f) with { Hips = new Vector3(0f, 0.5f, 0f) }, Kneels(0f, 0.5f, 180f)), AnimFolder.OneLies);
        Is("one lying on the other", Of(OnBack(0f, 0f, 0f), OnFront(0f, 0f, 180f, 0.42f)), AnimFolder.BothLie);
        Is("bent over somebody on their knees, nobody lies", Of(OnKnees(0f, 0f, 0f, 0.3f), new Pose(new Vector3(0f, 0.6f, -0.2f), 0f, Legs.Forward, 80f)), AnimFolder.Sitting);
    }

    // ---- the row ----

    private static void Choices(T t)
    {
        void Is(string what, AnimKind kind, AnimWays ways) => t.Check($"choices: {what} ({kind.Ways})", kind.Ways == ways);

        const AnimWays calm = AnimWays.Calm;
        Is("two who stand at each other are face to face", Of(Stands(0f, -0.15f, 0f), Stands(0f, 0.15f, 180f)), AnimWays.Facing | calm);
        Is("and turned a little away still", Of(Stands(0f, -0.15f, 25f), Stands(0f, 0.15f, 210f)), AnimWays.Facing | calm);
        Is("one on the other's lap", Of(Sits(0f, 0f, 0f), Kneels(0f, 0.15f, 180f)), AnimWays.Facing | calm);
        Is("one behind the other", Of(Stands(0f, -0.15f, 0f), Stands(0f, 0.15f, 0f)), AnimWays.Behind | calm);
        Is("and lying, both on the same side", Of(OnSide(0f, -0.15f, 0f), OnSide(0.04f, 0.15f, 0f)), AnimWays.Behind | calm);
        Is("side by side is neither", Of(Stands(-0.2f, 0f, 0f), Stands(0.2f, 0f, 0f)), calm);
        Is("back to back is neither", Of(Sits(0f, -0.12f, 180f), Sits(0f, 0.12f, 0f)), calm);
        Is("at right angles is neither", Of(Stands(0f, -0.15f, 0f), Stands(0f, 0.15f, 90f)), calm);
        Is("a metre apart is neither, however they are turned", Of(Stands(0f, -0.5f, 0f), Stands(0f, 0.5f, 180f)), calm);
        Is("one on hands and knees, and one who stands behind", Of(OnKnees(0f, 0f, 0f, 0.4f, lean: 80f), Stands(0f, -0.34f, 0f) with { Lean = 30f }), AnimWays.Behind | calm);
        Is("one bent low over somebody on the back, and up on their knees", Of(OnBack(0f, 0f, 0f), OnKnees(0f, 0.15f, 180f, 0.55f, lean: 35f)), AnimWays.Facing | calm);
        Is("a head at the other's hips is neither", Of(Stands(0f, -0.3f, 0f), OnKnees(0f, 0f, 180f, 0.47f, lean: 0f)), calm);
        Is("one on the other, heads at the same end", Of(OnBack(0f, 0f, 0f), OnFront(0f, 0f, 180f, 0.35f)), AnimWays.Facing | calm);
        Is("...and head to foot, which is neither", Of(OnBack(0f, 0f, 0f), OnFront(0f, 0f, 0f, 0.35f)), calm);
        Is("on spots of their own nobody knows it from the clips", Of(Stands(0f, 0f, 0f), Stands(0f, 0f, 0f), ownSpots: true), calm);

        // Of who moves most, whatever the other one does.
        var (front, back) = (Stands(0f, -0.15f, 0f), Stands(0f, 0.15f, 180f));
        AnimKind Goes(float one, float other) => Of(Moving(front, one), Moving(back, other));
        Is("who hardly moves is calm", Goes(0.03f, 0.02f), AnimWays.Facing | calm);
        Is("who moves a lot is lively", Goes(0.3f, 0.02f), AnimWays.Facing | AnimWays.Lively);
        Is("in between is neither", Goes(0.1f, 0.12f), AnimWays.Facing);
        t.Check("choices: how much somebody moves is told in metres a second, however long a round is", MathF.Abs(AnimKind.One(Moving(front, 0.1f)).Moves - 0.1f) < 0.01f
            && MathF.Abs(AnimKind.One(Clip((part, joints) => Joints(front.Moved(0.15f * MathF.Sin(MathF.Tau * part)), joints), 6f)).Moves - 0.1f) < 0.01f);
    }

    // ---- what changes, and who is large ----

    private static void Moves(T t)
    {
        PreviewClip Turns(Pose first, Pose then, float at) => Clip((part, joints) => Joints(part < at ? first : then, joints), 4f, 48);
        var (stands, lies) = (Stands(0f, -0.15f, 0f), OnBack(0f, -0.15f, 0f));
        var other = Still(Kneels(0f, 0.3f, 180f));
        var (more, less) = (Of(Turns(stands, lies, 0.75f), other), Of(Turns(stands, lies, 0.25f), other));
        t.Check($"in the middle: it is what somebody does for most of the time ({more}; {less})", more.Folder == AnimFolder.Standing && less.Folder == AnimFolder.OneLies);
        var half = Of(Turns(stands, lies, 0.5f), other);
        t.Check($"in the middle: half of the time each is one of the two or neither, and always the same ({half})", half.Folder is AnimFolder.Standing or AnimFolder.OneLies or AnimFolder.Sitting && half == Of(Turns(stands, lies, 0.5f), other));
        var both = Of(Turns(stands, lies, 0.4f), Turns(Stands(0f, 0.15f, 180f), OnBack(0f, 0.15f, 0f), 0.4f));
        t.Check($"in the middle: both lie down ({both})", both.Folder == AnimFolder.BothLie);
        var round = Of(Turns(Stands(0f, -0.15f, 0f), Stands(0f, -0.15f, 180f), 0.5f), Still(Stands(0f, 0.15f, 180f)));
        t.Check($"in the middle: one who turns round is neither at the other nor behind them ({round.Ways})", (round.Ways & (AnimWays.Facing | AnimWays.Behind)) == 0 && round.Folder == AnimFolder.Standing);

        foreach (var size in new[] { 0.85f, 1.3f, 1.5f })
        {
            Pose Large(Pose pose) => pose with { Size = size };
            var kinds = new[]
            {
                (Of(Large(Stands(0f, -0.2f, 0f)), Stands(0f, 0.15f, 180f)), new AnimKind(AnimFolder.Standing, AnimWays.Facing | AnimWays.Calm, true)),
                (Of(Large(Stands(0f, -0.2f, 0f)), Stands(0f, 0.15f, 0f)), new AnimKind(AnimFolder.Standing, AnimWays.Behind | AnimWays.Calm, true)),
                (Of(Large(Sits(0f, 0f, 0f)), Kneels(0f, 0.2f, 180f)), new AnimKind(AnimFolder.Sitting, AnimWays.Facing | AnimWays.Calm, true)),
                (Of(Large(OnBack(0f, 0f, 0f)), Kneels(0f, 0.6f, 180f)), new AnimKind(AnimFolder.OneLies, AnimWays.Calm, true)),
                (Of(Large(OnSide(0f, -0.2f, 0f)), OnSide(0f, 0.15f, 0f)), new AnimKind(AnimFolder.BothLie, AnimWays.Behind | AnimWays.Calm, true)),
            };
            t.Check($"large: somebody {size} times as large as the other is sorted as anybody ({string.Join("; ", kinds.Where(k => k.Item1 != k.Item2).Select(k => $"{k.Item1} and not {k.Item2}"))})", kinds.All(k => k.Item1 == k.Item2));
        }
    }

    // ---- what says nothing, and what is wrong ----

    private static void Odd(T t)
    {
        static bool Fine(AnimKind kind) => kind.Folder is >= AnimFolder.Standing and <= AnimFolder.Bed && (kind.Ways & ~AnimWays.All) == 0
            && (kind.Ways & (AnimWays.Calm | AnimWays.Lively)) != (AnimWays.Calm | AnimWays.Lively) && (kind.Ways & (AnimWays.Facing | AnimWays.Behind)) != (AnimWays.Facing | AnimWays.Behind);

        var stands = Still(Stands(0f, 0f, 0f));
        var lone = Of(stands, null);
        t.Check($"odd: one whose preview is missing: by the other one, no picture, and nothing about the two ({lone})", lone == new AnimKind(AnimFolder.Standing, AnimWays.Calm, false) && Of(Still(OnBack(0f, 0f, 0f)), null).Folder == AnimFolder.OneLies);
        t.Check("odd: with nobody seen only the place is known, and it is no picture", new[] { (AnimPlace.Chair, AnimFolder.Seat), (AnimPlace.Bed, AnimFolder.Bed), (AnimPlace.Ground, AnimFolder.Sitting), (AnimPlace.Free, AnimFolder.Sitting) }
            .All(p => Of(null, null, p.Item1) == new AnimKind(p.Item2, AnimWays.None, false) && AnimKind.Of(p.Item1, false, []) == new AnimKind(p.Item2, AnimWays.None, false)));

        var one = Clip((_, joints) => Joints(Stands(0f, 0f, 0f), joints), 0f, 1);
        t.Check($"odd: a clip of a single moment is what it shows ({Of(one, one)})", Of(one, one) is { Folder: AnimFolder.Standing, Plain: true, Ways: AnimWays.Behind or (AnimWays.Behind | AnimWays.Calm) or AnimWays.Calm });
        var point = Clip((_, joints) => joints.Fill(new Vector3(0f, 0.5f, 0f)));
        t.Check($"odd: all of somebody in one point says nothing, and breaks nothing ({Of(point, point)}, {Of(point, stands)})", Of(point, point) == new AnimKind(AnimFolder.Sitting, AnimWays.Calm, true) && Fine(Of(point, stands)));
        t.Check("odd: three are sorted as two are", AnimKind.Of(AnimPlace.Ground, false, [stands, stands, stands]) == new AnimKind(AnimFolder.Standing, AnimWays.Calm, true)
            && AnimKind.Of(AnimPlace.Ground, false, [stands, Still(OnBack(1f, 0f, 0f)), Still(OnBack(-1f, 0f, 0f))]).Folder == AnimFolder.BothLie);

        // Numbers that are none never become a preview, and the largest and smallest there are do no harm.
        var plain = new int[3 * PreviewClip.Joints * 8];
        var refused = new[] { (float.NaN, 1f), (1f, float.NaN), (float.PositiveInfinity, 1f), (-1f, 1f), (1f, -1f) }.All(times =>
        {
            try
            {
                PreviewClip.Read(Bytes(plain, 8, times.Item1, times.Item2));
                return false;
            }
            catch (InvalidDataException)
            {
                return true;
            }
        });
        t.Check("odd: a length that is no number is no preview", refused);
        var random = new Random(5);
        var (fine, all) = (0, 0);
        for (var i = 0; i < 1500; i++)
        {
            var (far, seconds) = (MathF.Pow(10f, random.Next(-3, 2)) * 4f, i % 7 == 0 ? 0f : 6f * random.NextSingle());
            PreviewClip Wild() => Clip((_, joints) =>
            {
                foreach (ref var joint in joints)
                    joint = new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * far;
            }, seconds, 1 + random.Next(12));
            var (a, b) = (Wild(), Wild());
            var (place, spots) = ((AnimPlace)random.Next(6), random.Next(4) == 0);
            var kind = AnimKind.Of(place, spots, [a, b]);
            all++;
            fine += Fine(kind) && kind == AnimKind.Of(place, spots, [a, b]) && AnimKind.One(a).Moves is >= 0f and < float.PositiveInfinity ? 1 : 0;
        }

        t.Check($"odd: joints anywhere are always in one folder, and never calm and lively at once ({fine} of {all})", fine == all);
    }

    // ---- somebody alone ----

    private static void Alone(T t)
    {
        LoneSigns Signs(PreviewClip clip) => LoneLook.Of(clip).Signs;
        void Is(string what, PreviewClip clip, LoneSigns signs) => t.Check($"alone: {what} ({Signs(clip)})", Signs(clip) == signs);
        const LoneSigns dances = LoneSigns.Moves | LoneSigns.Dances;

        Is("who stands and hardly moves is calm, and that is all", Still(Stands(0f, 0f, 0f)), LoneSigns.Calm);
        Is("who moves on their feet dances", Moving(Stands(0f, 0f, 0f), 0.3f), dances | LoneSigns.Lively);
        Is("...a little is no dance unless it is called one", Moving(Stands(0f, 0f, 0f), 0.15f), LoneSigns.Moves | LoneSigns.Gentle);
        Is("a slow dance is a calm one for a dance", Moving(Stands(0f, 0f, 0f), 0.2f), dances | LoneSigns.Gentle);
        Is("and a wild one is lively for a dance too", Moving(Stands(0f, 0f, 0f), 0.9f), dances | LoneSigns.Lively | LoneSigns.Swift);
        Is("...and neither is who moves on the floor", Moving(Sits(0f, 0f, 0f), 0.3f), LoneSigns.Moves | LoneSigns.Lively);
        Is("still beside the spot is made for whoever is on it", Still(Stands(0f, 0.45f, 0f)), LoneSigns.Calm | LoneSigns.Aside);
        Is("a dance can go there", Moving(Stands(0f, 0.45f, 0f), 0.3f), dances | LoneSigns.Lively);
        Is("still a step away is away", Still(Stands(0f, 0.9f, 0f)), LoneSigns.Calm | LoneSigns.Aside | LoneSigns.Away);
        Is("nobody goes four metres off", Moving(Stands(0f, 4f, 0f), 0.3f), dances | LoneSigns.Lively | LoneSigns.Away);
        Is("up in the air is on something that is not here", Still(Stands(0f, 0f, 0f) with { Hips = new Vector3(0f, 1.4f, 0f) }), LoneSigns.Calm | LoneSigns.Hangs);
        PreviewClip Seated(float ahead) => Clip((_, joints) =>
        {
            Joints(Sits(0f, 0f, 0f, seat: 0.45f), joints);
            foreach (var foot in new[] { FigureJoint.FootL, FigureJoint.FootR, FigureJoint.ToesL, FigureJoint.ToesR })
                joints[(int)foot].Z = ahead;
        });
        Is("so is who sits with the feet before them, on a chair that is not here", Seated(0.45f), LoneSigns.Calm | LoneSigns.Hangs);
        Is("but not who squats on them", Seated(0.05f), LoneSigns.Calm);
        Is("bent over on their knees can be for adults", Still(OnKnees(0f, 0f, 0f, 0.3f)), LoneSigns.Calm | LoneSigns.Grown);

        // The hands of somebody who sits, from the knees to between the legs.
        PreviewClip Hands(float ahead) => Clip((_, joints) =>
        {
            Joints(Sits(0f, 0f, 0f), joints);
            foreach (var hand in new[] { FigureJoint.HandL, FigureJoint.HandR, FigureJoint.FingersL, FigureJoint.FingersR })
                joints[(int)hand] = joints[(int)FigureJoint.Hips] + new Vector3(0f, 0f, ahead);
        });
        t.Check($"alone: hands on the knees are nothing, and between the legs nobody can tell ({Signs(Hands(0.4f))}; {Signs(Hands(0.1f))})", Signs(Hands(0.4f)) == LoneSigns.Calm && Signs(Hands(0.1f)) == (LoneSigns.Calm | LoneSigns.Grown));

        var point = Clip((_, joints) => joints.Fill(new Vector3(0f, 0.05f, 0f)));
        t.Check($"alone: all of somebody in one point breaks nothing ({LoneLook.Of(point)})", (Signs(point) & ~LoneSigns.All) == 0);
    }

    // ---- kept ----

    private static void Kept(T t) => AnimsLibraryTests.InFolder((mods, kept) =>
    {
        AnimsLibraryTests.Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", AnimsLibraryTests.Left), ("j_pose02", AnimsLibraryTests.Right));
        AnimsLibraryTests.Mod(mods, "chair", "Bench Cuddle [Sit 1 2]", ("s_pose01", AnimsLibraryTests.Pap(new Vector3(-0.16f, 0f, 0f), 0f, 3f)), ("s_pose02", AnimsLibraryTests.Pap(new Vector3(0.16f, 0f, 0f), 0f, 3f)));
        static string Kinds(AnimLibrary library) => string.Join("; ", library.Tiles.Select(tile => $"{tile.Name}: {tile.Kind}"));
        string first;
        using (var library = AnimsLibraryTests.Open(mods, kept))
        {
            first = Kinds(library);
            t.Check($"kept: the list comes sorted ({first})", library.Tiles.Count == 2 && library.Tiles.Single(a => a.Anim.Mod == "hug").Kind is { Folder: AnimFolder.Standing, Plain: true, Ways: AnimWays.Facing or (AnimWays.Facing | AnimWays.Calm) }
                && library.Tiles.Single(a => a.Anim.Mod == "chair").Kind.Folder == AnimFolder.Seat);
        }

        // Without the previews nobody could sort anything, short of opening the mods again.
        Directory.Delete(Path.Combine(kept, "previews"), true);
        using (var library = AnimsLibraryTests.Open(mods, kept))
            t.Check($"kept: the next time nothing is sorted again ({library.Opened} opened)", Kinds(library) == first && library.Opened == 0 && !Directory.Exists(Path.Combine(kept, "previews")));

        // The file as it was before there were folders: it ends where they begin. What it knows is still good, and only the sorting is made up for.
        var index = Path.Combine(kept, "animations.index");
        var bytes = File.ReadAllBytes(index);
        var ends = Enumerable.Range(16, bytes.Length - 24).Single(i => BitConverter.ToInt32(bytes, i) == AnimIndex.Sorting && BitConverter.ToInt32(bytes, i + 4) == 2 && bytes.AsSpan(i + 8).IndexOf("|"u8) is > 0 and < 4);
        void Write(byte[] made)
        {
            var sum = 14695981039346656037ul;
            foreach (var b in made.AsSpan(16))
                sum = (sum ^ b) * 1099511628211ul;
            BitConverter.TryWriteBytes(made.AsSpan(8), sum);
            File.WriteAllBytes(index, made);
        }

        Write(bytes[..ends]);
        using (var library = AnimsLibraryTests.Open(mods, kept))
            t.Check($"kept: what was seen before there were folders is not opened again for them ({library.Opened} opened)", Kinds(library) == first && library.Opened == 0);
        t.Check("kept: and then the folders are written down as well", File.ReadAllBytes(index).Length == bytes.Length);

        // Another way of sorting, and a folder nobody knows.
        foreach (var (what, at, value) in new[] { ("sorted another way", ends, (byte)99), ("in no folder there is", bytes.Length - 3, (byte)77), ("in none", bytes.Length - 3, (byte)0) })
        {
            var made = bytes.ToArray();
            made[at] = value;
            Write(made);
            using var library = AnimsLibraryTests.Open(mods, kept);
            t.Check($"kept: {what} it is sorted anew", Kinds(library) == first && library is { Opened: 0, Failed: null });
        }

        // Sorted another way, what is known of those for one is still good: it stands behind the folders.
        {
            var (beside, facts) = (Path.Combine(kept, "alone.index"), new ClipFacts(null, "one", 2f, 801, 0f, 0f, 0f));
            AnimTile tile;
            using (var library = AnimsLibraryTests.Open(mods, kept))
                tile = library.Tiles[0];
            var written = new AnimIndex(beside);
            written.Keep(tile, new AnimKind(AnimFolder.Sitting, AnimWays.Calm, true));
            written.KeepAlone(facts, false, LoneSigns.Calm);
            written.Save(false);
            var made = File.ReadAllBytes(beside);
            // After the mark, the sum and two empty lists.
            made[24] = (byte)(AnimIndex.Sorting - 1);
            var sum = 14695981039346656037ul;
            foreach (var b in made.AsSpan(16))
                sum = (sum ^ b) * 1099511628211ul;
            BitConverter.TryWriteBytes(made.AsSpan(8), sum);
            File.WriteAllBytes(beside, made);
            var read = new AnimIndex(beside);
            read.Load();
            t.Check($"kept: sorted another way only the folders are made anew, and not what is known of those for one ({read.FindAlone(facts, false)})", read.FindAlone(facts, false) == LoneSigns.Calm && read.Find(tile) == null);
        }

        // A disk that takes no previews: a file stands where their folder should be. What was seen of the files is known, or it is not.
        if (Directory.Exists(Path.Combine(kept, "previews")))
            Directory.Delete(Path.Combine(kept, "previews"), true);
        File.WriteAllText(Path.Combine(kept, "previews"), "no folder");
        foreach (var known in new[] { true, false })
        {
            Write(known ? bytes[..ends] : new byte[24]);
            using (var library = AnimsLibraryTests.Open(mods, kept))
            {
                IReadOnlyList<PreviewClip>? clips = null;
                for (var i = 0; clips == null && i < 100; i++)
                {
                    clips = library.Preview(library.Tiles[0]);
                    System.Threading.Thread.Sleep(5);
                }

                t.Check($"kept: where no preview can be written they are sorted as well, and have their pictures ({Kinds(library)}, {library.Opened} opened)", Kinds(library) == first && clips is { Count: 2 } && library.Opened == (known ? 0 : 4));
            }

            using (var library = AnimsLibraryTests.Open(mods, kept))
                t.Check($"kept: ...once, and not every time ({library.Opened} opened)", Kinds(library) == first && library.Opened == 0 && File.ReadAllBytes(index).Length == bytes.Length);
        }
    });
}
