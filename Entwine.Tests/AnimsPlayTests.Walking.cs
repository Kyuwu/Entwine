using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> Whoever carries somebody walks on their own legs while the two go on: with the steps of whoever really walks, on the ground, and all over the legs as the animation has it. </summary>
internal static partial class AnimsPlayTests
{
    private static readonly string[] LegBones = ["j_asi_a", "j_asi_b", "j_asi_c", "j_asi_d", "j_asi_e"];

    /// <summary> The game's own way of going, on a body: every bone at a moment, and which way it goes, in metres a second. </summary>
    internal sealed class Going
    {
        private readonly ClipPose pose;
        private readonly Clip clip;
        public readonly ClipBody Body;
        public readonly Vector3 Way;

        private Going(Clip clip, ClipBody body, Vector3 way)
            => (this.clip, Body, Way, pose) = (clip, body, way, new ClipPose(clip, ClipTracks.Open(clip, body)!, body, default));

        /// <summary> Null without the game, or where a body has none of its own. </summary>
        public static Going? Of(int model, ClipBody? on = null, string name = "cbnm_01f_lp0", float pace = 2.4f, string file = "resident/move_a")
        {
            if ((on ?? AnimsBodies.Body(model)) is not { } body || GameInstall.Read($"chara/human/c{model:D4}/animation/a0001/bt_common/{file}.pap") is not { } bytes)
                return null;
            var read = ClipFile.Read(bytes);
            return Array.Find(read.Pap.Entries, e => e.Name == name) is { Name: not null } entry ? new Going(read.Of(entry), body, name.Contains("l_lp") ? new Vector3(pace, 0f, 0f) : name.Contains("r_lp") ? new Vector3(-pace, 0f, 0f) : new Vector3(0f, 0f, pace)) : null;
        }

        public float Seconds => clip.Duration;

        public void At(float time) => pose.Move(time % clip.Duration);
        public Vector3 Place(string bone) => pose.Place(Body.IndexOf(bone));
        public QsTransform Local(string bone) => pose.Local(Body.IndexOf(bone));
        public Quaternion Turn(string bone) => pose.Turn(Body.IndexOf(bone));

        /// <summary> Has the game show it on a body made of these bones. </summary>
        public void Show(FakeCharacter fake)
        {
            var bones = fake.Partials[0].Bones;
            for (var i = 0; i < bones.Count; i++)
                (bones[i].Pos, bones[i].Rot) = (pose.Place(i), pose.Turn(i));
        }
    }

    /// <summary> A movement with the whole body somewhere else and turned round: the game's own idle that way is somebody who stands lower, is held up, or faces back. </summary>
    private sealed class Elsewhere(IClipTracks inner, int hips, Vector3 off, float yaw, float sways = 0f) : IClipTracks
    {
        public int Tracks => inner.Tracks;
        public int Frames => inner.Frames;
        public float Duration => inner.Duration;
        public void Check() => inner.Check();

        public void Sample(float time, ReadOnlySpan<bool> wanted, Span<QsTransform> into)
        {
            inner.Sample(time, wanted, into);
            if (!wanted.IsEmpty && !wanted[hips])
                return;
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
            var push = new Vector3(0f, 0f, sways * MathF.Sin(MathF.Tau * 4f * time / Duration));
            into[hips] = into[hips] with { Translation = new Vector4(Vector3.Transform(V(into[hips]) + push, turn) + off, 0f), Rotation = Quaternion.Normalize(turn * into[hips].Rotation) };
        }
    }

    private static BoneMotion? Stood(int model, ClipBody body, Vector3 off, float yaw = 0f, float sways = 0f)
    {
        if (GameInstall.Read($"chara/human/c{model:D4}/animation/a0001/bt_common/resident/idle.pap") is not { } bytes)
            return null;
        var clip = ClipFile.Read(bytes).Clips.First(c => !c.Additive);
        var hips = Array.IndexOf(clip.Bones, body.IndexOf("n_hara"));
        return BoneMotion.Make(clip, new Elsewhere(ClipTracks.Open(clip, body)!, hips, off, yaw, sways), body);
    }

    /// <summary> The user, and somebody with them on one spot, played by the layer while the user really goes somewhere. </summary>
    internal sealed class Carry : IDisposable
    {
        public readonly AnimLayer Layer = new();
        public readonly FakeCharacter[] Fakes;
        public readonly Member[] Members;
        public readonly float[] Sizes;
        public readonly int Carrier;
        public Vector3 At = new(3f, 0.2f, -2f);
        public float Yaw = 0.7f, Time;
        public Going? Goes;

        /// <summary> How much higher than its place each is drawn, in metres. </summary>
        public readonly float[] Raised = new float[2];

        /// <summary> Whether the user really moves, or only the game's pose does. </summary>
        public bool Moves = true;
        private Vector3[] last = [], before = [];
        public float Sudden;
        public long Bytes;

        /// <summary> <paramref name="cast"/>: what each body does, in the order of the bodies. </summary>
        public Carry(ClipBody[] bodies, float[] sizes, int carrier, FittedMotion[] cast, string guest = "", string host = "")
        {
            (Sizes, Carrier) = (sizes, carrier);
            Fakes = [.. bodies.Select((b, i) => Fake(b, sizes[i], At, Yaw * 180f / MathF.PI))];
            Members = [.. Fakes.Select((_, i) => new Member(new CharacterSetup { Name = $"{i}" }, $"{i}") { Editor = new PoseEditor(i, (ulong)i + 1), Race = bodies[i].Model, IsLocal = i == 0 })];
            Layer.Begin(cast, ["0", "1"], [.. bodies.Select((b, i) => new AnimBody(b, sizes[i], true))], at: 0.0);
            if (guest.Length > 0)
                Layer.Guest.Begin(host, guest, Layer.OnFeet(guest));
        }

        /// <summary> Who really walks, by index: whose game pose goes. </summary>
        public int Walker;

        public unsafe void Frame(float dt = 1f / 60f)
        {
            Time += dt;
            if (Goes != null && Moves)
                At += Vector3.Transform(Goes.Way * dt, Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw));
            for (var i = 0; i < Fakes.Length; i++)
            {
                Fakes[i].Place(At + new Vector3(0f, Raised[i], 0f), Yaw * 180f / MathF.PI, Sizes[i]);
                if (i == Walker && Goes != null)
                {
                    Goes.At(Time);
                    Goes.Show(Fakes[i]);
                }

                Fakes[i].ResetPose();
                Members[i].Editor!.Begin(Fakes[i].Skel);
            }

            var had = GC.GetAllocatedBytesForCurrentThread();
            Layer.Frame(Members, dt);
            Bytes += GC.GetAllocatedBytesForCurrentThread() - had;
            foreach (var member in Members)
                member.Editor!.End();
            var now = LegBones.SelectMany(b => new[] { Ankle(b + "_l"), Ankle(b + "_r") }).ToArray();
            Sudden = before.Length == 0 ? 0f : now.Select((p, i) => (p - 2f * last[i] + before[i]).Length()).Max();
            (before, last) = (last, now);
        }

        public void Run(float seconds, float dt = 1f / 60f)
        {
            for (var s = 0f; s < seconds; s += dt)
                Frame(dt);
        }

        /// <summary> A bone of the carrier as it is shown, seen from their spot, in metres. </summary>
        public Vector3 Ankle(string bone) => Fakes[Carrier].Now(bone, 0).Pos * Sizes[Carrier];

        public void Dispose()
        {
            foreach (var fake in Fakes)
                fake.Dispose();
        }
    }

    /// <summary> What a carrier's legs do against the walker's own, at the most: a foot off its way, its height and its tip, its sole over that one's or under the floor,
    /// how fast a planted foot slides and how far it turns; knees bent the wrong way; all but the legs off the animation; how near the legs come to each other; and how suddenly a joint of theirs turns off. </summary>
    internal readonly record struct Steps(float Off, float High, float Tipped, float Over, float Under, float Slides, float Theirs, float Turns, float Knees, float Rest, float Legs, float TheirLegs, float Sudden, float TheirSudden)
    {
        public override string ToString() => FormattableString.Invariant($"off {Off * 100f:F1} cm, high {High * 100f:F1}, tipped {Tipped:F0} deg, sole {Under * 100f:F1} under to {Over * 100f:F1} over; planted {Slides:F2} m/s of {Theirs:F2}, turning {Turns:F0} deg; knees back {Knees * 100f:F1} cm; legs apart {Legs * 100f:F1} of {TheirLegs * 100f:F1}; sudden {Sudden * 1000f:F0} mm of {TheirSudden * 1000f:F0}; the rest {Rest * 1000f:F2} mm{(Rest > 0.001f ? " " + Worst : string.Empty)}");
    }

    private readonly record struct Foot(Vector3 At, Vector3 Up, float Sole, float Yaw);

    internal static Steps Compare(Carry with, Carry without, float seconds, float dt = 1f / 60f)
    {
        var (walks, size, large) = (with.Goes!, with.Sizes[with.Walker], with.Sizes[with.Carrier]);
        var (walker, back) = (with.Fakes[with.Walker], with.Fakes[with.Carrier]);
        var (own, theirs) = (new List<Foot[]>(), new List<Foot[]>());
        var (knees, rest, legs, theirLegs, sudden, theirSudden) = (0f, 0f, float.MaxValue, float.MaxValue, 0f, 0f);
        var (last, before) = (new Vector3[4], new Vector3[4]);
        for (var s = 0f; s < seconds; s += dt)
        {
            with.Frame(dt);
            without.Frame(dt);
            walks.At(with.Time);
            own.Add([FootOf("_l", b => (back.Now(b, 0).Pos, back.Now(b, 0).Rot), back, large), FootOf("_r", b => (back.Now(b, 0).Pos, back.Now(b, 0).Rot), back, large)]);
            theirs.Add([FootOf("_l", b => (walks.Place(b), walks.Turn(b)), walker, size), FootOf("_r", b => (walks.Place(b), walks.Turn(b)), walker, size)]);
            var left = back.Now("j_asi_a_l", 0).Pos - back.Now("j_asi_a_r", 0).Pos;
            var front = Vector3.Normalize(new Vector3(-left.Z, 0f, left.X));
            foreach (var side in new[] { "_l", "_r" })
            {
                var (top, knee, foot) = (back.Now("j_asi_a" + side, 0).Pos, back.Now("j_asi_b" + side, 0).Pos, back.Now("j_asi_d" + side, 0).Pos);
                var line = Vector3.Normalize(foot - top);
                knees = MathF.Max(knees, -Vector3.Dot(knee - top - line * Vector3.Dot(knee - top, line), front));
            }

            legs = MathF.Min(legs, Between(b => back.Now(b, 0).Pos * large));
            theirLegs = MathF.Min(theirLegs, Between(b => walks.Place(b) * size));
            sudden = MathF.Max(sudden, with.Sudden);
            Vector3[] now = [walks.Place("j_asi_d_l") * size, walks.Place("j_asi_d_r") * size, walks.Place("j_asi_e_l") * size, walks.Place("j_asi_e_r") * size];
            if (own.Count > 2)
                theirSudden = MathF.Max(theirSudden, now.Select((p, i) => (p - 2f * last[i] + before[i]).Length()).Max());
            (before, last) = (last, now);
            for (var i = 0; i < 2; i++)
            {
                var (one, other) = (with.Fakes[i], without.Fakes[i]);
                var bones = one.Partials[0].Bones;
                bool OnLeg(FakeBone bone) => bone.Name.StartsWith("j_asi") || bone.Parent >= 0 && OnLeg(bones[bone.Parent]);
                foreach (var bone in bones)
                {
                    if (i == with.Carrier && (OnLeg(bone) || bone.Name.StartsWith("j_sk")))
                        continue;
                    var much = Vector3.Distance(one.Now(bone.Name, 0).Pos, other.Now(bone.Name, 0).Pos);
                    if (much > rest)
                        Worst = $"{i} {bone.Name}";
                    rest = MathF.Max(rest, much);
                }
            }
        }

        // Each foot goes as the one on its own side, which on somebody who faces back is the other one.
        var best = new Steps(float.MaxValue, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f);
        for (var swap = 0; swap < 2; swap++)
        {
            var steps = new Steps(0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, knees, rest, legs, theirLegs, sudden, theirSudden);
            for (var side = 0; side < 2; side++)
            {
                var pairs = own.Zip(theirs, (o, w) => (Own: o[side], Their: w[side ^ swap])).ToArray();
                var middle = pairs.Aggregate(Vector3.Zero, (sum, p) => sum + p.Own.At - p.Their.At) / pairs.Length;
                foreach (var (o, w) in pairs)
                {
                    steps = steps with
                    {
                        Off = MathF.Max(steps.Off, ((o.At - w.At - middle) with { Y = 0f }).Length()), High = MathF.Max(steps.High, MathF.Abs(o.At.Y - w.At.Y)),
                        Tipped = MathF.Max(steps.Tipped, Vector3.Distance(o.Up, w.Up) * 180f / MathF.PI), Over = MathF.Max(steps.Over, o.Sole - w.Sole), Under = MathF.Max(steps.Under, -o.Sole),
                    };
                }

                // How far a foot has turned about the upright since it came down.
                var (since, theirSince) = (0f, 0f);
                for (var k = 1; k < pairs.Length; k++)
                {
                    if (pairs[k].Their.At.Y > 0.02f || pairs[k - 1].Their.At.Y > 0.02f)
                    {
                        (since, theirSince) = (0f, 0f);
                        continue;
                    }

                    since += MathF.IEEERemainder(pairs[k].Own.Yaw - pairs[k - 1].Own.Yaw, 360f);
                    theirSince += MathF.IEEERemainder(pairs[k].Their.Yaw - pairs[k - 1].Their.Yaw, 360f);
                    steps = steps with { Turns = MathF.Max(steps.Turns, MathF.Abs(since) - MathF.Abs(theirSince)) };
                    float Pace(Vector3 now, Vector3 was) => ((now - was) with { Y = 0f } + walks.Way * dt).Length() / dt;
                    steps = steps with { Slides = MathF.Max(steps.Slides, Pace(pairs[k].Own.At, pairs[k - 1].Own.At)), Theirs = MathF.Max(steps.Theirs, Pace(pairs[k].Their.At, pairs[k - 1].Their.At)) };
                }
            }

            best = steps.Off < best.Off ? steps : best;
        }

        return best;
    }

    /// <summary> The ankle, up from where it is at rest; which way the foot's upper side faces; how high the lowest of the sole is, under the ankle or the toes; and the way the toes point. </summary>
    private static Foot FootOf(string side, Func<string, (Vector3 At, Quaternion Turn)> now, FakeCharacter of, float size)
    {
        var (ankle, toes, rest) = (now("j_asi_d" + side), now("j_asi_e" + side), of.Reference("j_asi_d" + side));
        var turned = ankle.Turn * Quaternion.Conjugate(rest.Rot);
        var sole = MathF.Min((ankle.At + Vector3.Transform(new Vector3(0f, -rest.Pos.Y, 0f), turned)).Y, toes.At.Y - of.Reference("j_asi_e" + side).Pos.Y);
        var toe = Vector3.Transform(Vector3.UnitZ, turned);
        return new Foot((ankle.At - new Vector3(0f, rest.Pos.Y, 0f)) * size, Vector3.Transform(Vector3.UnitY, turned), sole * size, MathF.Atan2(toe.X, toe.Z) * 180f / MathF.PI);
    }

    /// <summary> How near the shins of the two legs, knee to ankle, come to each other. </summary>
    private static float Between(Func<string, Vector3> place)
    {
        var least = float.MaxValue;
        var (a, b, c, d) = (place("j_asi_c_l"), place("j_asi_d_l"), place("j_asi_c_r"), place("j_asi_d_r"));
        for (var i = 0; i <= 8; i++)
        {
            for (var j = 0; j <= 8; j++)
                least = MathF.Min(least, Vector3.Distance(Vector3.Lerp(a, b, i / 8f), Vector3.Lerp(c, d, j / 8f)));
        }

        return least;
    }

    private static string Worst = "";

    /// <summary> Two on the game's own bodies: one who stands so much lower than in the idle, turned by so much, and the other one up in the air before them, or on the ground beside them. </summary>
    private static Carry Pair(int model, float size, int carrier, int walker, float low, float yaw = 0f, float up = 0.6f, float sways = 0f, string name = "cbnm_01f_lp0", float pace = 1.95f, bool moves = true, int others = 801)
    {
        var (body, other) = (AnimsBodies.Body(model)!, AnimsBodies.Body(others)!);
        AnimRole[] roles = [new(Stood(model, body, new Vector3(0f, -low, 0f), yaw, sways)!, body, body, size), new(Stood(others, other, new Vector3(0f, up, 0.3f), yaw + MathF.PI)!, other, other)];
        var cast = FittedMotion.For(roles)!;
        var carry = carrier == 0 ? new Carry([body, other], [size, 1f], 0, [cast[0], cast[1]], walker == 1 ? "0" : "", "1") : new Carry([other, body], [1f, size], 1, [cast[1], cast[0]]);
        (carry.Walker, carry.Goes, carry.Moves) = (walker, Going.Of(others, null, name, pace, name.Contains("l_lp") || name.Contains("r_lp") ? "resident/move_b" : "resident/move_a"), moves);
        return carry;
    }

    private static void Walking(T t)
    {
        if (Going.Of(801) == null)
        {
            Console.WriteLine("note  the game is not on this computer: nobody walks in the checks of animations");
            return;
        }

        const string back = "cbnm_01b_lp0", runs = "cbnm_02f_lp0";
        foreach (var (what, model, size, carrier, walker, low, yaw, name, pace, near) in new (string, int, float, int, int, float, float, string, float, float)[]
        {
            // The last: how far a foot may be off its height, in metres. With straight legs it cannot get as far as in the walk, whose hips go down for it.
            // A heel kicked up over the hips has the knee under them, and a little behind.
            ("with bent knees", 801, 1f, 0, 0, 0.15f, 0f, "cbnm_01f_lp0", 1.95f, 0.002f), ("with straight legs", 801, 1f, 0, 0, 0.03f, 0f, "cbnm_01f_lp0", 1.95f, 0.065f),
            ("running", 801, 1f, 0, 0, 0.15f, 0f, runs, 5f, 0.002f), ("backward", 801, 1f, 0, 0, 0.15f, 0f, back, -1.95f, 0.002f),
            ("a companion, who is a man and larger", 101, 1.1f, 1, 0, 0.15f, 0f, "cbnm_01f_lp0", 1.95f, 0.01f), ("a small companion", 801, 0.85f, 1, 0, 0.1f, 0f, "cbnm_01f_lp0", 1.95f, 0.065f),
            ("the user, drawn at the spot of a pair who walks", 801, 1f, 0, 1, 0.15f, 0f, "cbnm_01f_lp0", 1.95f, 0.002f),
            ("facing back", 801, 1f, 0, 0, 0.15f, MathF.PI, "cbnm_01f_lp0", 1.95f, 0.08f), ("facing back, running", 801, 1f, 0, 0, 0.15f, MathF.PI, runs, 5f, 0.35f),
            ("facing aside", 801, 1f, 0, 0, 0.15f, MathF.PI / 2f, "cbnm_01f_lp0", 1.95f, 0.03f), ("half turned", 801, 1f, 0, 0, 0.15f, 0.6f, "cbnm_01f_lp0", 1.95f, 0.01f),
            ("a small companion under a man who sprints, heels as high as its hips", 801, 0.8f, 1, 0, 0.14f, 0f, "cbnm_sprint_lp0", 6.9f, 0.05f), ("a small companion, running", 801, 0.85f, 1, 0, 0.15f, 0f, runs, 5f, 0.03f),
            ("to the left", 801, 1f, 0, 0, 0.15f, 0f, "cbnm_01l_lp0", 1.95f, 0.01f), ("running to the right", 801, 1f, 0, 0, 0.15f, 0f, "cbnm_02r_lp0", 5f, 0.01f),
            ("to the right, facing back", 801, 1f, 0, 0, 0.15f, MathF.PI, "cbnm_01r_lp0", 1.95f, 0.08f),
        })
        {
            var others = name.Contains("sprint") ? 101 : 801;
            using var with = Pair(model, size, carrier, walker, low, yaw, name: name, pace: pace, others: others);
            using var without = Pair(model, size, carrier, walker, low, yaw, name: name, pace: pace, moves: false, others: others);
            with.Run(2f);
            without.Run(2f);
            var s = Compare(with, without, 2f * with.Goes!.Seconds);
            with.Bytes = 0;
            with.Run(1f);
            t.Check($"walking: {what}: whoever carries takes the walker's steps, on the ground, and all over the legs stays ({s}; {with.Bytes} bytes)",
                s.Off < 0.08f && s.High < near && s.Under < 0.02f && s.Slides < s.Theirs + 0.6f && s.Turns < 12f && s.Knees < (others == 101 ? 0.1f : 0.005f) && s.Rest < 1e-5f && s.Legs > 0.05f && s.Sudden < s.TheirSudden + 0.012f && with.Bytes == 0);
        }

        // The hips push four times in the idle: the feet go straight on.
        {
            using var still = Pair(801, 1f, 0, 0, 0.15f);
            using var sways = Pair(801, 1f, 0, 0, 0.15f, sways: 0.05f);
            using var stands = Pair(801, 1f, 0, 0, 0.15f, sways: 0.05f, moves: false);
            still.Run(2f);
            sways.Run(2f);
            stands.Run(2f);
            var (feet, hips) = (0f, 0f);
            for (var k = 0; k < 120; k++)
            {
                still.Frame();
                sways.Frame();
                stands.Frame();
                feet = MathF.Max(feet, MathF.Max(Vector3.Distance(still.Ankle("j_asi_d_l"), sways.Ankle("j_asi_d_l")), Vector3.Distance(still.Ankle("j_asi_d_r"), sways.Ankle("j_asi_d_r"))));
                hips = MathF.Max(hips, Vector3.Distance(stands.Ankle("j_kosi"), sways.Ankle("j_kosi")));
            }

            t.Check($"walking: hips that push 5 cm to and fro go on as they do ({hips * 1000f:F2} mm off) and take the feet along by {feet * 100f:F1} cm at the most", hips < 1e-5f && feet < 0.025f);
        }

        // Setting off and standing again, at any rate: no leap, and then the legs are the animation's.
        foreach (var fps in new[] { 30, 60, 144 })
        {
            using var pair = Pair(801, 1f, 0, 0, 0.1f);
            using var stands = Pair(801, 1f, 0, 0, 0.1f, moves: false);
            var (dt, most, walks) = (1f / fps, 0f, 0f);
            pair.Moves = false;
            void Both(float seconds, bool goes)
            {
                pair.Moves = goes;
                for (var s = 0f; s < seconds; s += dt)
                {
                    pair.Frame(dt);
                    stands.Frame(dt);
                    var off = LegBones.Max(b => MathF.Max(Vector3.Distance(pair.Ankle(b + "_l"), stands.Ankle(b + "_l")), Vector3.Distance(pair.Ankle(b + "_r"), stands.Ankle(b + "_r"))));
                    (walks, most) = (off, MathF.Max(most, pair.Sudden / (dt * dt)));
                }
            }

            Both(1f, false);
            var (before, standing) = (walks, most);
            Both(1f, true);
            var during = walks;
            Both(1f, false);
            t.Check($"walking: at {fps} a second nobody leaps setting off or standing again ({most:F0} m/s2 at the most, {standing:F0} on the way into the animation), and before and after the legs are the animation's ({before * 1000f:F2} and {walks * 1000f:F2} mm off, {during * 100f:F0} cm meanwhile)",
                most < 260f && before < 1e-5f && walks < 1e-5f && during > 0.05f && pair.Members[0].Strides == 0f);
        }

        // A companion with longer legs of its own, drawn that much higher for them: its feet are on the user's ground.
        foreach (var longer in new[] { 0f, 0.02f })
        {
            using var pair = Pair(801, 1f, 1, 0, 0.15f);
            pair.Raised[1] = 2f * longer;
            foreach (var bone in pair.Fakes[1].Partials[0].Bones)
            {
                var down = bone.Name.StartsWith("j_asi_b") || bone.Name.StartsWith("j_asi_c") ? longer : bone.Name.StartsWith("j_asi_d") || bone.Name.StartsWith("j_asi_e") ? 2f * longer : 0f;
                bone.Pos -= new Vector3(0f, down, 0f);
            }

            pair.Run(3f);
            var most = 0f;
            for (var k = 0; k < 60; k++)
            {
                pair.Frame();
                pair.Goes!.At(pair.Time);
                foreach (var foot in new[] { "j_asi_d_l", "j_asi_d_r" })
                    most = MathF.Max(most, MathF.Abs(pair.Ankle(foot).Y + pair.Raised[1] - pair.Goes.Place(foot).Y));
            }

            t.Check($"walking: a companion with legs {2f * longer * 100f:F0} cm longer and drawn that much higher steps on the user's ground ({most * 1000f:F1} mm off)", most < 0.004f);
        }

        // The two go over to a dance of the user's alone as they walk: nobody is left walking.
        {
            using var pair = Pair(801, 1f, 1, 0, 0.15f);
            pair.Run(1.5f);
            var before = pair.Members[1].Strides;
            var alone = FittedMotion.For([new AnimRole(Stood(801, AnimsBodies.Body(801)!, default)!, AnimsBodies.Body(801), AnimsBodies.Body(801)!)])!;
            pair.Layer.Begin(alone, ["0"], [new AnimBody(AnimsBodies.Body(801)!, 1f, true)]);
            pair.Run(1.5f);
            t.Check($"walking: with one for the user alone in its place whoever carried walks no more ({before:F1}, then {pair.Members[1].Strides:F1})", before > 0.99f && pair.Members[1].Strides == 0f && pair.Members[0].Strides == 0f && pair.Layer.Plays);
        }

        // Whom it is not for.
        {
            using var beside = Pair(801, 1f, 0, 0, 0.1f, up: 0f);
            using var besideStands = Pair(801, 1f, 0, 0, 0.1f, up: 0f, moves: false);
            using var off = Pair(801, 1f, 0, 0, 0.1f);
            using var stands = Pair(801, 1f, 0, 0, 0.1f, moves: false);
            using var posed = Pair(801, 1f, 0, 0, 0.1f);
            off.Layer.Steps = false;
            posed.Members[0].Posed = true;
            var (two, switched, inPose) = (0f, 0f, 0f);
            for (var k = 0; k < 120; k++)
            {
                foreach (var pair in new[] { beside, besideStands, off, stands, posed })
                    pair.Frame();
                (two, switched, inPose) = (MathF.Max(two, Vector3.Distance(beside.Ankle("j_asi_d_l"), besideStands.Ankle("j_asi_d_l"))), MathF.Max(switched, Vector3.Distance(off.Ankle("j_asi_d_l"), stands.Ankle("j_asi_d_l"))),
                    MathF.Max(inPose, Vector3.Distance(posed.Ankle("j_asi_d_l"), stands.Ankle("j_asi_d_l"))));
            }

            t.Check($"walking: nobody's legs walk where both stand ({two * 1000f:F2} mm), with the switch off ({switched * 1000f:F2}) or in group pose ({inPose * 1000f:F2})", two < 1e-5f && switched < 1e-5f && inPose < 1e-5f);
        }
    }

    private static readonly string[] Shown = ["j_kosi", "j_sebo_b", "j_sebo_c", "j_kubi", "j_kao", "j_kao", "j_ude_a_l", "j_ude_b_l", "j_te_l", "j_naka_b_l", "j_ude_a_r", "j_ude_b_r", "j_te_r", "j_naka_b_r",
        "j_asi_a_l", "j_asi_b_l", "j_asi_d_l", "j_asi_e_l", "j_asi_a_r", "j_asi_b_r", "j_asi_d_r", "j_asi_e_r"];

    /// <summary> "anims-walk look PICTURE": the carrier of a made-up pair as a figure of bones, a row for each way of going and nine moments of a round in each, half seen from the side. </summary>
    internal static int WalkLook(string picture)
    {
        (float Low, float Yaw, string Name, float Pace)[] rows = [(0.12f, 0f, "cbnm_01f_lp0", 1.95f), (0.03f, 0f, "cbnm_01f_lp0", 1.95f), (0.12f, 0f, "cbnm_02f_lp0", 5f), (0.12f, 0f, "cbnm_01l_lp0", 1.95f), (0.12f, MathF.PI, "cbnm_01f_lp0", 1.95f), (0.12f, MathF.PI, "cbnm_02f_lp0", 5f), (0.12f, MathF.PI / 2f, "cbnm_01f_lp0", 1.95f)];
        const int size = 200, columns = 9;
        var (width, height) = (size * columns, size * rows.Length);
        var rgb = new byte[width * height * 3];
        for (var i = 0; i < rgb.Length; i += 3)
            (rgb[i], rgb[i + 1], rgb[i + 2]) = (24, 26, 32);
        for (var r = 0; r < rows.Length; r++)
        {
            using var pair = Pair(801, 1f, 0, 0, rows[r].Low, rows[r].Yaw, name: rows[r].Name, pace: rows[r].Pace);
            pair.Run(2f);
            for (var c = 0; c < columns; c++)
            {
                pair.Run(pair.Goes!.Seconds / columns - 1f / 120f);
                var joints = Shown.Select(pair.Ankle).ToArray();
                joints[(int)FigureJoint.Crown] = joints[(int)FigureJoint.Head] + Vector3.Normalize(joints[(int)FigureJoint.Head] - joints[(int)FigureJoint.Neck]) * 0.17f;
                AnimsClipLook.Panel(rgb, width, c * size, r * size, size, [joints], new Vector3(0f, 0.8f, 0f), 1.9f, 1.15f);
            }
        }

        System.IO.File.WriteAllBytes(picture, HandPicture.Png(width, height, rgb));
        return 0;
    }

    /// <summary> "anims-walk clips": how the game's own ways of going are: how high the hips are, how fast a foot on the ground goes back, and which bones a carry shows otherwise. </summary>
    internal static int WalkClips()
    {
        foreach (var model in new[] { 101, 201, 801, 1101, 1401 })
        {
            foreach (var (name, file) in new[] { ("cbnm_id0", "resident/idle"), ("cbnm_01f_lp0", "resident/move_a"), ("cbnm_02f_lp0", "resident/move_a"), ("cbnm_sprint_lp0", "resident/move_a"), ("cbnm_01b_lp0", "resident/move_a"),
                ("cbnm_01l_lp0", "resident/move_b"), ("cbnm_01r_lp0", "resident/move_b"), ("cbnm_02l_lp0", "resident/move_b"), ("cbnm_02r_lp0", "resident/move_b") })
            {
                if (Going.Of(model, null, name, 0f, file) is not { } going)
                    continue;
                going.At(0f);
                var rest = going.Body;
                var (hips, mid, low, back, stride, root) = (new List<float>(), new List<Vector3>(), new List<float>(), new List<float>(), new List<float>(), 0f);
                var (least, most) = (180f, -180f);
                Vector3? was = null;
                const int all = 120;
                for (var k = 0; k <= all; k++)
                {
                    going.At(going.Seconds * k / all);
                    var foot = going.Place("j_asi_d_l");
                    hips.Add(going.Place("j_asi_a_l").Y);
                    var across = going.Place("j_asi_a_l") - going.Place("j_asi_a_r");
                    var turned = MathF.Atan2(-across.Z, across.X) * 180f / MathF.PI;
                    (least, most) = (MathF.Min(least, turned), MathF.Max(most, turned));
                    mid.Add(0.5f * (going.Place("j_asi_a_l") + going.Place("j_asi_a_r")));
                    low.Add(foot.Y);
                    stride.Add(foot.Z);
                    root = MathF.Max(root, going.Place("n_root").Length() + (going.Place("n_hara") - going.Place("n_hara")).Length() + 1f - MathF.Abs(going.Turn("n_root").W));
                    if (was is { } w)
                        back.Add((w.Z - foot.Z) / (going.Seconds / all));
                    was = foot;
                }

                var planted = back.Zip(low, (b, h) => (b, h)).Where(p => p.h < low.Min() + 0.02f).Select(p => p.b).Order().ToArray();
                Console.WriteLine(FormattableString.Invariant($"c{model:D4} {name,-16} {going.Seconds:F2} s; hip joint {hips.Min():F3} to {hips.Max():F3}, middle z {mid.Min(m => m.Z):F3} to {mid.Max(m => m.Z):F3}; ankle {low.Min():F3} to {low.Max():F3}, z {stride.Min():F2} to {stride.Max():F2}; on the ground it goes back at {(planted.Length > 0 ? planted[planted.Length / 2] : 0f):F2} m/s; hips turned {least:F0} to {most:F0} degrees; root {root:F4}"));
            }
        }

        return 0;
    }
}
