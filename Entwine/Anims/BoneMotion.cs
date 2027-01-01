using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Cum;

namespace Entwine.Anims;

/// <summary> One bone at a moment of a movement: its turn from its parent, and how far it is from where it rests, in metres.
/// "Unturned" means it is turned as at rest, and "Turn" says nothing. </summary>
internal readonly record struct BoneTurn(bool Unturned, Quaternion Turn, Vector3 Move);

/// <summary> The whole movement of one body in a few kilobytes, to send to a pair without the mod: a curve for each bone's turn, and for its place where that moves.
/// Each curve makes up for what the bone before it is off. Hair, breasts and helper bones are left out, as they follow by themselves. </summary>
internal sealed class BoneMotion
{
    private const byte Version = 1;

    /// <summary> Longest movement that is sent or read, in seconds, and the points all curves of one may have together. And the longest that is played here only: a dance goes on for the whole song. </summary>
    public const float LongestSeconds = 180f, LongestHere = 600f;
    private const int MostPoints = 1 << 19;
    private const float PerSecond = 30f;

    /// <summary> Every bone that is sent, a parent before its children: a movement names bones by their place in this list, so nothing may be put in between, only at the end. </summary>
    public static readonly string[] Known = MakeKnown();

    /// <summary> Where the bones begin in <see cref="Known"/> that only bodies made for adult things have. </summary>
    public static readonly int FirstAdult = Array.IndexOf(Known, "iv_ochinko_a");

    /// <summary> Where the bones begin of what hangs on a body: the tail and the skirt. </summary>
    public static readonly int FirstHanging = Array.IndexOf(Known, "n_sippo_a");

    private static string[] MakeKnown()
    {
        var names = new List<string> { "n_hara", "j_kosi", "j_sebo_a", "j_sebo_b", "j_sebo_c", "j_kubi", "j_kao" };
        foreach (var side in new[] { "_l", "_r" })
        {
            foreach (var bone in new[] { "j_sako", "j_ude_a", "n_hkata", "j_ude_b", "j_te", "j_oya_a", "j_oya_b" })
                names.Add(bone + side);
            foreach (var finger in new[] { "hito", "naka", "kusu", "ko" })
                names.AddRange(["j_" + finger + "_a" + side, "j_" + finger + "_b" + side, "iv_" + finger + "_c" + side]);
        }

        foreach (var side in new[] { "_l", "_r" })
        {
            foreach (var bone in new[] { "j_asi_a", "j_asi_b", "j_asi_c", "j_asi_d", "j_asi_e" })
                names.Add(bone + side);
            foreach (var toe in new[] { "oya", "hito", "naka", "kusu", "ko" })
                names.AddRange(["iv_asi_" + toe + "_a" + side, "iv_asi_" + toe + "_b" + side]);
        }

        names.AddRange(["iv_ochinko_a", "iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f", "iv_kuritto", "iv_inshin_l", "iv_inshin_r",
            "iv_omanko", "iv_koumon", "iv_koumon_l", "iv_koumon_r"]);
        names.AddRange(["n_sippo_a", "n_sippo_b", "n_sippo_c", "n_sippo_d", "n_sippo_e"]);
        foreach (var side in new[] { "_l", "_r" })
        {
            foreach (var panel in new[] { "f", "s", "b" })
                names.AddRange(["j_sk_" + panel + "_a" + side, "j_sk_" + panel + "_b" + side, "j_sk_" + panel + "_c" + side]);
        }

        return names.ToArray();
    }

    /// <summary> How a turn or a shift is kept. </summary>
    private enum Kept
    {
        Rest,

        /// <summary> The same all the time. </summary>
        Still,

        /// <summary> A curve of three numbers: the turn away from a middle one, or the shift. </summary>
        Curve,

        /// <summary> A curve of the four numbers of the turn itself, for a bone that goes round and round. </summary>
        Round,

        /// <summary> Moment by moment, as it was looked at: for a picture on this screen, and never sent. </summary>
        Frames,
    }

    private sealed class Line
    {
        public Kept Kept;
        public Quaternion Middle = Quaternion.Identity;
        public Vector3 At;
        public bool Loop;
        public int Stretches, Channels;

        /// <summary> A step of 1 in the numbers, as a power of the square root of 2. </summary>
        public int Fine;
        public int[] Numbers = [];
        public float[] Points = [];

        public static float Step(int fine) => MathF.Pow(2f, -0.5f * fine);

        /// <summary> The curve's points as they come out of the numbers; whoever packed it looks at the same ones as who reads it. </summary>
        public void Open()
        {
            var step = Step(Fine);
            Points = new float[Numbers.Length];
            for (var i = 0; i < Points.Length; i++)
                Points[i] = Numbers[i] * step;
        }

        public void Read(float part, Span<float> into)
        {
            Span<float> weights = stackalloc float[4];
            var first = CurveFit.Weights(part * Stretches, Stretches, Loop, weights);
            for (var c = 0; c < Channels; c++)
                into[c] = CurveFit.At(Points, c, Channels, Stretches, Loop, first, weights);
        }

        public Quaternion Turn(float part)
        {
            if (Kept is Kept.Still or Kept.Rest)
                return Middle;
            if (Kept == Kept.Frames)
            {
                var (first, over) = Between(part, 4);
                var (one, two) = (new Quaternion(Points[first], Points[first + 1], Points[first + 2], Points[first + 3]), new Quaternion(Points[first + 4], Points[first + 5], Points[first + 6], Points[first + 7]));
                return Quaternion.Normalize(Quaternion.Lerp(one, two, over));
            }

            Span<float> n = stackalloc float[4];
            Read(part, n);
            if (Kept == Kept.Curve)
                return Quaternion.Normalize(Middle * Exp(new Vector3(n[0], n[1], n[2])));

            var turn = new Quaternion(n[0], n[1], n[2], n[3]);
            var length = turn.Length();
            return length > 1e-3f ? turn * (1f / length) : Middle;
        }

        /// <summary> Where in the numbers the moment before this one begins, and how far on from it this is. </summary>
        private (int First, float Over) Between(float part, int each)
        {
            var at = Math.Clamp(part, 0f, 1f) * (Points.Length / each - 1);
            var first = Math.Min((int)at, Points.Length / each - 2);
            return (each * first, at - first);
        }

        public Vector3 Move(float part)
        {
            if (Kept == Kept.Frames)
            {
                var (first, over) = Between(part, 3);
                return Vector3.Lerp(new Vector3(Points[first], Points[first + 1], Points[first + 2]), new Vector3(Points[first + 3], Points[first + 4], Points[first + 5]), over);
            }

            if (Kept != Kept.Curve)
                return At;

            Span<float> n = stackalloc float[4];
            Read(part, n);
            return At + new Vector3(n[0], n[1], n[2]);
        }
    }

    private int[] bones = [];
    private Line[] turns = [], moves = [];

    /// <summary> Seconds. </summary>
    public float Duration { get; private set; }

    /// <summary> It ends as it began, and may go round. </summary>
    public bool Loops { get; private set; }

    /// <summary> How high the hips are at rest on the body it was made on, in metres: whoever is larger shifts as much further. </summary>
    public float Height { get; private set; }

    /// <summary> The body it was made on: 801 for c0801. </summary>
    public int Model { get; private set; }

    /// <summary> The game's faces that go with it, by name and moment. Pairs get them too (<see cref="Pairing.AnimExtras"/>); what a mod itself does to a face (<see
    /// cref="Moves"/>) stays here. </summary>
    public IReadOnlyList<FaceCue> Faces { get; private set; } = [];

    /// <summary> What the mod itself does to the face meanwhile, for the one it is played on here; null for nothing. And what came of looking for it, for the log. </summary>
    public FaceMotion? Moves { get; private set; }
    public string MovesSaid { get; private set; } = string.Empty;

    public void Face(FaceMotion? moves, string said) => (Moves, MovesSaid) = (moves, said);

    /// <summary> And the sounds, the same way. </summary>
    public IReadOnlyList<SoundCue> Sounds { get; private set; } = [];

    /// <summary> And the effects. </summary>
    public IReadOnlyList<EffectCue> Effects { get; private set; } = [];

    /// <summary> Of one that a pair sent: the sounds and effects that came with it by name, until they are looked for on this computer. </summary>
    public Pairing.SentCues? Sent { get; private set; }

    /// <summary> What came with one that was sent. </summary>
    public void Comes(IReadOnlyList<FaceCue> faces, Pairing.SentCues sent) => (Faces, Sent) = (faces, sent);

    /// <summary> And what of that is there on this computer. Once. </summary>
    public void Found(IReadOnlyList<SoundCue> sounds, IReadOnlyList<EffectCue> effects, bool mods) => (Sounds, Effects, OfMods, Sent) = (sounds, effects, mods, null);

    /// <summary> That was looked for in the user's own mods as well. A pair named it and nobody here looked at what it is, so with adult content off it is silent, for as long as there is this movement. </summary>
    public bool OfMods { get; private set; }

    /// <summary> Its first sounds are read ahead, so they are there when their moment comes. </summary>
    public void ReadAhead()
    {
        for (var i = 0; i < Math.Min(Sounds.Count, 8); i++)
            _ = Sounds[i].Sound;
    }

    public int Count => bones.Length;

    public string Bone(int i) => Known[bones[i]];

    /// <summary> All bones at a moment, in seconds: one place per bone, in the order of <see cref="Bone"/>. A loop goes round, anything else holds at its ends. </summary>
    public void Sample(float time, Span<BoneTurn> into)
    {
        var part = 0f;
        if (Duration > 0f && float.IsFinite(time))
            part = Loops ? time / Duration - MathF.Floor(time / Duration) : Math.Clamp(time / Duration, 0f, 1f);
        for (var i = 0; i < bones.Length; i++)
            into[i] = new BoneTurn(turns[i].Kept == Kept.Rest, turns[i].Turn(part), moves[i].Move(part));
    }

    /// <summary> The furthest it can shift the hips from their rest at any moment, and any other bone, in metres. Never less than it does: a curve stays between its points. </summary>
    public (float Hips, float Other) Shifts()
    {
        var (hips, other) = (0f, 0f);
        for (var i = 0; i < bones.Length; i++)
        {
            if (Known[bones[i]] is "n_hara" or "j_kosi")
                hips = MathF.Max(hips, Shift(i));
            else
                other = MathF.Max(other, Shift(i));
        }

        return (hips, other);
    }

    /// <summary> The same for one bone, against the one it hangs on. </summary>
    public float Shift(int i)
    {
        var (line, most) = (moves[i], Vector3.Zero);
        for (var k = 0; line.Kept is Kept.Curve or Kept.Frames && k + 2 < line.Points.Length; k += 3)
            most = Vector3.Max(most, Vector3.Abs(new Vector3(line.Points[k], line.Points[k + 1], line.Points[k + 2])));
        return (Vector3.Abs(line.At) + most).Length();
    }

    // ---- making one ----

    /// <summary> How far the joints of a packed movement are from the real one, in millimetres: 99 in 100 of all joints and moments within <paramref name="Most99"/>. </summary>
    public readonly record struct Error(float Middle, float Most99, float Most);

    /// <summary> The error of the last <see cref="Make"/>, of all but the tail and the skirt. </summary>
    public Error Off { get; private set; }

    /// <summary> Takes a clip as it is, for a picture on this screen: nothing is packed, which is what takes the time. It cannot be sent. </summary>
    public static BoneMotion? Show(Clip clip, IClipTracks tracks, ClipBody body, bool adult) => Make(clip, tracks, body, 0f, adult);

    /// <summary> Packs a clip. "near" is about how far off a joint may be, in metres; "adult" and "hanging" also take those bones.
    /// Null for a clip that moves no body or is longer than "longest". A damaged movement throws InvalidDataException. </summary>
    public static BoneMotion? Make(Clip clip, IClipTracks tracks, ClipBody body, float near = 0.001f, bool adult = true, bool hanging = true, float longest = LongestSeconds)
    {
        var hips = body.IndexOf("j_kosi");
        if (clip.Additive || clip.Duration > longest || hips < 0)
            return null;
        var plain = near <= 0f;
        near = plain ? 0f : Math.Clamp(near, 0.0002f, 0.01f);

        var motion = new BoneMotion { Duration = clip.Duration, Model = body.Model, Faces = clip.Faces, Sounds = clip.Sounds, Effects = clip.Effects };
        var at = new List<int>();
        var sent = new List<int>();
        for (var i = 0; i < Known.Length; i++)
        {
            var bone = i < FirstAdult || (i < FirstHanging ? adult : hanging) ? body.IndexOf(Known[i]) : -1;
            if (bone < 0 || Array.IndexOf(clip.Bones, bone) < 0)
                continue;
            sent.Add(i);
            at.Add(bone);
        }

        if (sent.Count == 0 || sent[0] >= FirstHanging)
            return null;
        motion.bones = sent.ToArray();

        // The real movement, thirty times a second as they are made, in the animation's space.
        var pose = new ClipPose(clip, tracks, body, at.ToArray());
        motion.Height = Rest(body, hips).Place.Y;
        // A tail that ends elsewhere than it began does not make it a movement that is over.
        motion.Loops = Closes(pose, clip.Duration, at.Take(sent.Count(i => i < FirstHanging)).ToList());
        var stretches = Math.Max((int)MathF.Round(clip.Duration * (plain ? ShownPerSecond : PerSecond)), 1);
        var samples = stretches + 1;
        var real = new Dictionary<int, (Vector3 At, Quaternion Turn)[]>();
        foreach (var bone in at)
        {
            real[bone] = new (Vector3, Quaternion)[samples];
            if (body.Parents[bone] is >= 0 and var parent)
                real.TryAdd(parent, new (Vector3, Quaternion)[samples]);
        }

        var local = new QsTransform[at.Count][];
        for (var k = 0; k < local.Length; k++)
            local[k] = new QsTransform[samples];
        for (var s = 0; s < samples; s++)
        {
            pose.Move(clip.Duration * s / stretches);
            for (var k = 0; k < local.Length; k++)
                local[k][s] = pose.Local(at[k]);
            foreach (var (bone, moments) in real)
                moments[s] = (pose.Place(bone), pose.Turn(bone));
        }

        // What a bone hangs on that the clip moves and that is not sent stays at rest on whoever this is laid on: that is the root, which a few clips turn. Its part is in the bone's own then.
        foreach (var root in at.Select(b => body.Parents[b]).Where(p => p >= 0 && !at.Contains(p) && Array.IndexOf(clip.Bones, p) >= 0).Distinct().ToArray())
        {
            var (place, turn) = Rest(body, root);
            Array.Fill(real[root], (place, turn));
            for (var k = 0; k < local.Length; k++)
                for (var s = 0; body.Parents[at[k]] == root && s < samples; s++)
                {
                    var (there, turned) = real[at[k]][s];
                    var back = Quaternion.Conjugate(turn);
                    local[k][s] = local[k][s] with { Translation = new Vector4(Vector3.Transform(there - place, back), 0f), Rotation = Quaternion.Normalize(back * turned) };
                }
        }

        motion.Fit(body, at, real, local, near);
        return motion;
    }

    /// <summary> Packs a clip into no more than so many bytes, as near as that goes; null when even 8 mm off does not fit. Without the tail and the skirt, which
    /// would be a sixth of it. </summary>
    public static BoneMotion? MakeWithin(Clip clip, IClipTracks tracks, ClipBody body, int mostBytes, bool adult = true)
    {
        foreach (var near in new[] { 0.0007f, 0.001f, 0.0015f, 0.002f, 0.003f, 0.0045f, 0.0065f, 0.008f })
        {
            var made = Make(clip, tracks, body, near, adult, false);
            if (made == null || made.Write().Length <= mostBytes)
                return made;
        }

        return null;
    }

    /// <summary> Where a bone is on a body at rest, and how it is turned. </summary>
    private static (Vector3 Place, Quaternion Turn) Rest(ClipBody body, int bone)
    {
        var rest = body.Rest[bone];
        for (var b = body.Parents[bone]; b >= 0; b = body.Parents[b])
            rest = body.Rest[b].Then(rest);
        return (V(rest.Translation), Quaternion.Normalize(rest.Rotation));
    }

    private static Vector3 V(Vector4 v) => new(v.X, v.Y, v.Z);

    /// <summary> Whether the last moment is the first again: every bone within a few degrees, and the hips within a finger's width. </summary>
    private static bool Closes(ClipPose pose, float duration, List<int> bones)
    {
        var first = new QsTransform[bones.Count];
        pose.Move(0f);
        for (var i = 0; i < first.Length; i++)
            first[i] = pose.Local(bones[i]);
        pose.Move(duration);
        for (var i = 0; i < first.Length; i++)
        {
            var last = pose.Local(bones[i]);
            if (Angle(first[i].Rotation, last.Rotation) > 0.06f || Vector3.Distance(V(first[i].Translation), V(last.Translation)) > 0.01f)
                return false;
        }

        return duration > 0.1f;
    }

    private void Fit(ClipBody body, List<int> at, Dictionary<int, (Vector3 At, Quaternion Turn)[]> real, QsTransform[][] local, float near)
    {
        var samples = local[0].Length;
        var count = at.Count;
        turns = new Line[count];
        moves = new Line[count];
        var plans = new Dictionary<(int, bool), CurveFit.Plan>();
        var reach = Reach(body, at);
        // How the bones come out, in the animation's space.
        var made = new Dictionary<int, (Vector3 At, Quaternion Turn)[]>();
        var want = new Quaternion[samples];
        var shift = new Vector3[samples];
        for (var k = 0; k < count; k++)
        {
            var bone = at[k];
            var parent = body.Parents[bone];
            // A parent that is not sent (n_root) is where the clip has it.
            var on = parent >= 0 ? made.GetValueOrDefault(parent) ?? real[parent] : null;
            var rest = body.Rest[bone];
            var place = V(rest.Translation);
            for (var s = 0; s < samples; s++)
            {
                var (from, turned) = on != null ? on[s] : (Vector3.Zero, Quaternion.Identity);
                want[s] = Quaternion.Normalize(Quaternion.Conjugate(turned) * real[bone][s].Turn);
                shift[s] = Vector3.Transform(real[bone][s].At - from, Quaternion.Conjugate(turned)) - place;
                if (!(shift[s].Length() <= Farthest))
                    throw new InvalidDataException("a movement that goes too far");
            }

            if (Loops && bones[k] >= FirstHanging)
                Meet(want, shift);

            // Nobody sees a tail that is a little off.
            var within = bones[k] >= FirstHanging ? HangingNear * near : near;
            if (near <= 0f)
            {
                (turns[k], moves[k]) = (Frames(want), Frames(shift));
                continue;
            }

            turns[k] = FitTurn(want, local[k], Quaternion.Normalize(rest.Rotation), within / reach[k], plans);
            moves[k] = FitMove(shift, local[k], place, within, plans);

            var come = made[bone] = new (Vector3, Quaternion)[samples];
            for (var s = 0; s < samples; s++)
            {
                var (from, turned) = on != null ? on[s] : (Vector3.Zero, Quaternion.Identity);
                var part = (float)s / (samples - 1);
                come[s] = (from + Vector3.Transform(place + moves[k].Move(part), turned), Quaternion.Normalize(turned * turns[k].Turn(part)));
            }
        }

        if (near <= 0f)
            return;

        var off = new List<float>(samples * count);
        for (var k = 0; k < count; k++)
            for (var s = 0; bones[k] < FirstHanging && s < samples; s++)
                off.Add(1000f * Vector3.Distance(made[at[k]][s].At, real[at[k]][s].At));
        off.Sort();
        Off = new Error(off[off.Count / 2], off[(int)(0.99 * (off.Count - 1))], off[^1]);
    }

    /// <summary> How many moments a second are looked at for a picture. </summary>
    private const float ShownPerSecond = 15f;

    private static Line Frames(Quaternion[] turns)
    {
        var points = new float[4 * turns.Length];
        for (var s = 0; s < turns.Length; s++)
        {
            // Of the two ways to say a turn the one nearer to the last, so that halfway is between them.
            if (s > 0 && Quaternion.Dot(turns[s], turns[s - 1]) < 0f)
                turns[s] = -turns[s];
            (points[4 * s], points[4 * s + 1], points[4 * s + 2], points[4 * s + 3]) = (turns[s].X, turns[s].Y, turns[s].Z, turns[s].W);
        }

        return new Line { Kept = Kept.Frames, Points = points };
    }

    private static Line Frames(Vector3[] shifts)
    {
        var still = true;
        foreach (var shift in shifts)
            still &= Vector3.DistanceSquared(shift, shifts[0]) < 1e-9f;
        if (still)
            return new Line { Kept = shifts[0].LengthSquared() < 1e-9f ? Kept.Rest : Kept.Still, At = shifts[0] };

        var points = new float[3 * shifts.Length];
        for (var s = 0; s < shifts.Length; s++)
            shifts[s].CopyTo(points, 3 * s);
        return new Line { Kept = Kept.Frames, Points = points };
    }

    /// <summary> How long the end of a tail's movement goes over into its beginning where the two do not meet, in seconds: the game's physics hides that jump, and here is none. </summary>
    private const float MeetsFor = 0.5f;

    private static void Meet(Quaternion[] want, Vector3[] shift)
    {
        if (Angle(want[0], want[^1]) < 0.06f && Vector3.Distance(shift[0], shift[^1]) < 0.01f)
            return;

        var from = Math.Max(want.Length - 1 - (int)(MeetsFor * PerSecond), 0);
        for (var s = from; s < want.Length; s++)
        {
            var part = (float)(s - from) / (want.Length - 1 - from);
            var share = part * part * (3f - 2f * part);
            (want[s], shift[s]) = (Quaternion.Slerp(want[s], want[0], share), Vector3.Lerp(shift[s], shift[0], share));
        }
    }

    /// <summary> How many times as far off as a joint the tail and the skirt may be. </summary>
    private const float HangingNear = 4f;

    /// <summary> How far the skin and the next joints are that a bone carries, which is what a wrong turn is seen by. </summary>
    private float[] Reach(ClipBody body, List<int> at)
    {
        var reach = new float[at.Count];
        for (var k = 0; k < reach.Length; k++)
        {
            var name = Known[bones[k]];
            reach[k] = name.StartsWith("j_sebo") || name is "j_kosi" or "j_kao" ? 0.12f : name.StartsWith("n_") || name.StartsWith("iv_asi") ? 0.03f : 0.05f;
            for (var c = 0; c < reach.Length; c++)
                if (body.Parents[at[c]] == at[k])
                    reach[k] = MathF.Max(reach[k], V(body.Rest[at[c]].Translation).Length());
        }

        return reach;
    }

    private static readonly int[] Hops = [1, 2, 3, 4, 5, 6, 8, 10, 12, 15, 20, 25, 30, 40, 60];

    private Line FitTurn(Quaternion[] want, QsTransform[] local, Quaternion rest, float near, Dictionary<(int, bool), CurveFit.Plan> plans)
    {
        // One turn for all of it, when that is near enough: the clip's own, or none.
        if (Within(want, rest, near))
            return new Line { Kept = Kept.Rest, Middle = rest };

        var still = Squeezed(Quaternion.Normalize(local[local.Length / 2].Rotation));
        if (Within(want, still, near))
            return new Line { Kept = Kept.Still, Middle = still };

        // Without the jumps between a turn and its negative, which is the same turn.
        var smooth = new Quaternion[want.Length];
        var sum = default(Quaternion);
        for (var s = 0; s < want.Length; s++)
        {
            smooth[s] = s > 0 && Quaternion.Dot(want[s], smooth[s - 1]) < 0f ? -want[s] : want[s];
            sum += smooth[s];
        }

        var middle = Squeezed(sum.Length() > 0.05f * want.Length ? Quaternion.Normalize(sum) : smooth[0]);
        var closes = Loops && Quaternion.Dot(smooth[^1], smooth[0]) > 0f;
        var rows = new float[3][];
        for (var c = 0; c < 3; c++)
            rows[c] = new float[want.Length];
        var widest = 0f;
        for (var s = 0; s < want.Length; s++)
        {
            var v = Log(Quaternion.Conjugate(middle) * smooth[s]);
            widest = MathF.Max(widest, v.Length());
            (rows[0][s], rows[1][s], rows[2][s]) = (v.X, v.Y, v.Z);
        }

        if (widest > 4.5f || !closes && Loops)
        {
            var four = new float[4][];
            for (var c = 0; c < 4; c++)
                four[c] = new float[want.Length];
            for (var s = 0; s < want.Length; s++)
                (four[0][s], four[1][s], four[2][s], four[3][s]) = (smooth[s].X, smooth[s].Y, smooth[s].Z, smooth[s].W);
            return Best(Kept.Round, four, middle, default, closes, near * 0.5f, plans, (line, part, s) => Angle(line.Turn(part), want[s]) / near);
        }

        return Best(Kept.Curve, rows, middle, default, closes, near, plans, (line, part, s) => Angle(line.Turn(part), want[s]) / near);
    }

    private Line FitMove(Vector3[] shift, QsTransform[] local, Vector3 place, float near, Dictionary<(int, bool), CurveFit.Plan> plans)
    {
        // Whether it shifts at all is asked of the clip itself: what the parents are off is not for this bone to take back when it only turns.
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        foreach (var frame in local)
        {
            low = Vector3.Min(low, V(frame.Translation));
            high = Vector3.Max(high, V(frame.Translation));
        }

        var middle = (low + high) * 0.5f - place;
        if ((high - low).Length() < 2f * near)
        {
            if (middle.Length() < near)
                return new Line();
            return new Line { Kept = Kept.Still, At = Squeezed(middle) };
        }

        middle = Squeezed(middle);
        var rows = new float[3][];
        for (var c = 0; c < 3; c++)
        {
            rows[c] = new float[shift.Length];
            for (var s = 0; s < shift.Length; s++)
                rows[c][s] = shift[s][c] - middle[c];
        }

        return Best(Kept.Curve, rows, Quaternion.Identity, middle, Loops, near, plans, (line, part, s) => Vector3.Distance(line.Move(part), shift[s]) / near);
    }

    /// <summary> The curve with the fewest points that stays near enough: 98 in 100 moments within what is allowed, and none beyond three times that. </summary>
    private Line Best(Kept kept, float[][] rows, Quaternion middle, Vector3 at, bool loop, float step, Dictionary<(int, bool), CurveFit.Plan> plans, Func<Line, float, int, float> off)
    {
        // The last moment of a loop is its first again, and not asked for twice.
        var all = rows[0].Length - 1;
        var samples = loop ? all : all + 1;
        var fine = (int)MathF.Round(-2f * MathF.Log2(step));
        var (low, high) = (0, Hops.Length - 1);
        while (high > 0 && all / Hops[high] < (loop ? 4 : 1))
            high--;
        Line? best = null;
        while (low <= high)
        {
            var hop = (low + high) / 2;
            var line = One(hop);
            if (Near(line))
            {
                best = line;
                low = hop + 1;
            }
            else
            {
                high = hop - 1;
            }
        }

        return best ?? One(0);

        Line One(int hop)
        {
            var stretches = Math.Max((all + Hops[hop] - 1) / Hops[hop], 1);
            if (!plans.TryGetValue((stretches, loop), out var plan))
                plans[(stretches, loop)] = plan = new CurveFit.Plan(samples, stretches, loop);
            var line = new Line { Kept = kept, Middle = middle, At = at, Loop = loop, Stretches = stretches, Channels = rows.Length, Fine = fine, Numbers = new int[plan.Count * rows.Length] };
            for (var c = 0; c < rows.Length; c++)
            {
                var points = plan.Fit(rows[c].AsSpan(0, samples));
                for (var i = 0; i < points.Length; i++)
                    line.Numbers[i * rows.Length + c] = (int)MathF.Round(points[i] / Line.Step(fine));
            }

            line.Open();
            return line;
        }

        bool Near(Line line)
        {
            var beyond = 0;
            for (var s = 0; s < samples; s++)
            {
                var far = off(line, (float)s / all, s);
                if (far > 3f)
                    return false;
                if (far > 1f)
                    beyond++;
            }

            return beyond <= samples / 50;
        }
    }

    private static bool Within(Quaternion[] want, Quaternion one, float near)
    {
        foreach (var turn in want)
            if (Angle(turn, one) > near)
                return false;
        return true;
    }

    // ---- numbers ----

    private const float TurnSteps = 8191f, MoveStep = 0.0002f;

    /// <summary> A turn as it comes out after being kept in three numbers of 14 bits. </summary>
    private static Quaternion Squeezed(Quaternion turn)
    {
        var (a, b, c) = Squeeze(turn);
        return Expand(a, b, c);
    }

    private static (int, int, int) Squeeze(Quaternion turn)
    {
        var v = Log(turn) * (TurnSteps / MathF.PI);
        return ((int)MathF.Round(v.X), (int)MathF.Round(v.Y), (int)MathF.Round(v.Z));
    }

    private static Quaternion Expand(int a, int b, int c) => Exp(new Vector3(a, b, c) * (MathF.PI / TurnSteps));

    private static Vector3 Squeezed(Vector3 v) => new Vector3(MathF.Round(v.X / MoveStep), MathF.Round(v.Y / MoveStep), MathF.Round(v.Z / MoveStep)) * MoveStep;

    /// <summary> A turn as an axis as long as the angle. The turn's sign is kept, so angles go from 0 to a whole round. </summary>
    private static Vector3 Log(Quaternion q)
    {
        var axis = new Vector3(q.X, q.Y, q.Z);
        var sin = axis.Length();
        return sin < 1e-7f ? axis * 2f : axis * (2f * MathF.Atan2(sin, q.W) / sin);
    }

    private static Quaternion Exp(Vector3 v)
    {
        var angle = v.Length();
        var part = angle < 1e-6f ? 0.5f : MathF.Sin(angle * 0.5f) / angle;
        return new Quaternion(v * part, MathF.Cos(angle * 0.5f));
    }

    /// <summary> The angle between two turns; exact for small ones too, which the cosine is not. </summary>
    private static float Angle(Quaternion a, Quaternion b)
    {
        var d = Quaternion.Conjugate(a) * b;
        return 2f * MathF.Atan2(new Vector3(d.X, d.Y, d.Z).Length(), MathF.Abs(d.W));
    }

    // ---- bytes ----

    /// <summary> The likelihoods of everything but the header; turns and shifts of large and small bones differ by their step already. </summary>
    private sealed class Book
    {
        public readonly NumberPacker.Chance[] Yes = Fresh(16);
        public readonly NumberPacker.Model Hop = new(), Fine = new(), Large = new();
        public readonly NumberPacker.Model[] Turn = NumberPacker.RowModels(), Move = NumberPacker.RowModels();

        private static NumberPacker.Chance[] Fresh(int count)
        {
            var made = new NumberPacker.Chance[count];
            Array.Fill(made, NumberPacker.Chance.Even);
            return made;
        }
    }

    public byte[] Write()
    {
        if (Array.Exists(turns, line => line.Kept == Kept.Frames))
            throw new InvalidOperationException("a movement for a picture is not sent");

        var to = new NumberPacker();
        var book = new Book();
        to.Plain(Version, 4);
        to.Plain(Loops ? 1u : 0u, 1);
        to.Plain((uint)MathF.Round(Duration * 10000f), 21);
        to.Plain((uint)Math.Clamp(MathF.Round(Height * 1000f), 0f, 4095f), 12);
        to.Plain((uint)Model, 14);
        // How many bones there were to name: more are added in time.
        to.Plain((uint)Known.Length, 8);
        var next = 0;
        for (var i = 0; i < Known.Length; i++)
        {
            var has = next < bones.Length && bones[next] == i;
            to.Bit(ref book.Yes[0], has);
            if (has)
                next++;
        }

        for (var i = 0; i < bones.Length; i++)
        {
            WriteLine(to, book, turns[i], true);
            WriteLine(to, book, moves[i], false);
        }

        return to.Done();
    }

    private void WriteLine(NumberPacker to, Book book, Line line, bool turn)
    {
        var kind = turn ? 1 : 5;
        to.Bit(ref book.Yes[kind], line.Kept != Kept.Rest);
        if (line.Kept == Kept.Rest)
            return;
        to.Bit(ref book.Yes[kind + 1], line.Kept != Kept.Still);
        var (a, b, c) = turn ? Squeeze(line.Middle) : ((int)MathF.Round(line.At.X / MoveStep), (int)MathF.Round(line.At.Y / MoveStep), (int)MathF.Round(line.At.Z / MoveStep));
        foreach (var number in new[] { a, b, c })
            to.Number(book.Large, number, turn ? 1 << 10 : 1 << 5, 0);
        if (line.Kept == Kept.Still)
            return;

        if (turn)
            to.Bit(ref book.Yes[kind + 2], line.Kept == Kept.Round);
        if (Loops)
            to.Bit(ref book.Yes[kind + 3], line.Loop);
        to.Number(book.Hop, line.Stretches, 0, 0);
        to.Number(book.Fine, line.Fine, 0, 0);
        var points = CurveFit.Points(line.Stretches, line.Loop);
        for (var channel = 0; channel < line.Channels; channel++)
            to.Row(turn ? book.Turn : book.Move, line.Numbers, channel, line.Channels, points);
    }

    /// <summary> Reads a packed movement. It comes from somebody else's computer, so every count is held against what a movement can be: an <see cref="InvalidDataException"/> for the rest. </summary>
    public static BoneMotion Read(ReadOnlySpan<byte> bytes, float longest = LongestSeconds)
    {
        var from = new NumberUnpacker(bytes);
        if (from.Plain(4) != Version)
            throw new InvalidDataException("a packed movement of another version");

        var book = new Book();
        var motion = new BoneMotion { Loops = from.Plain(1) != 0, Duration = from.Plain(21) / 10000f, Height = from.Plain(12) / 1000f, Model = (int)from.Plain(14) };
        if (motion.Duration > longest)
            throw new InvalidDataException("a packed movement that is too long");

        var known = (int)from.Plain(8);
        if (known > Known.Length)
            throw new InvalidDataException("a packed movement of a newer version");

        var bones = new List<int>();
        for (var i = 0; i < known; i++)
            if (from.Bit(ref book.Yes[0]))
                bones.Add(i);
        motion.bones = bones.ToArray();
        motion.turns = new Line[bones.Count];
        motion.moves = new Line[bones.Count];
        var points = 0;
        for (var i = 0; i < bones.Count; i++)
        {
            motion.turns[i] = motion.ReadLine(ref from, book, true, ref points);
            motion.moves[i] = motion.ReadLine(ref from, book, false, ref points);
        }

        return motion;
    }

    private Line ReadLine(ref NumberUnpacker from, Book book, bool turn, ref int all)
    {
        var kind = turn ? 1 : 5;
        var line = new Line();
        if (!from.Bit(ref book.Yes[kind]))
            return line;

        var moving = from.Bit(ref book.Yes[kind + 1]);
        var before3 = turn ? 1 << 10 : 1 << 5;
        var (a, b, c) = (from.Number(book.Large, before3, 0), from.Number(book.Large, before3, 0), from.Number(book.Large, before3, 0));
        if (turn)
            line.Middle = Quaternion.Normalize(Expand(a, b, c));
        else
            line.At = Bounded(new Vector3(a, b, c) * MoveStep);
        line.Kept = Kept.Still;
        if (!moving)
            return line;

        line.Kept = turn && from.Bit(ref book.Yes[kind + 2]) ? Kept.Round : Kept.Curve;
        line.Loop = Loops && from.Bit(ref book.Yes[kind + 3]);
        line.Stretches = from.Number(book.Hop, 0, 0);
        line.Fine = from.Number(book.Fine, 0, 0);
        line.Channels = line.Kept == Kept.Round ? 4 : 3;
        if (line.Stretches < 1 || line.Stretches > LongestSeconds * PerSecond + 1 || line.Fine is < 0 or > 48)
            throw new InvalidDataException("a packed movement with a curve that is none");

        var points = CurveFit.Points(line.Stretches, line.Loop);
        all += points * line.Channels;
        if (all > MostPoints)
            throw new InvalidDataException("a packed movement of too many points");

        line.Numbers = new int[points * line.Channels];
        for (var channel = 0; channel < line.Channels; channel++)
            from.Row(turn ? book.Turn : book.Move, line.Numbers, channel, line.Channels, points);

        line.Open();
        for (var i = 0; i < line.Points.Length; i++)
            if (MathF.Abs(line.Points[i]) > Farthest)
                throw new InvalidDataException("a packed movement that goes too far");
        return line;
    }

    /// <summary> No bone goes further than this from its rest, in metres (or turns further than this from its middle, which is three rounds). </summary>
    private const float Farthest = 20f;

    private static Vector3 Bounded(Vector3 v) => v.Length() <= Farthest ? v : throw new InvalidDataException("a packed movement that goes too far");
}
