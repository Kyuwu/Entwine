using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;
using FFXIVClientStructs.Havok.Animation.Rig;

namespace Entwine.Tests;

/// <summary> Hair, breasts, a tail and a skirt go by the animation that is laid on the body, by the game's own physics and whatever physics mod is in it. </summary>
internal static partial class AnimsPlayTests
{
    /// <summary> A body with a made-up physics step between the game's pose and ours: what is soft lags behind what it hangs on, and the hands push it away. </summary>
    private sealed class SwungStage : IDisposable
    {
        public readonly FakeCharacter Fake;
        public readonly PoseEditor Editor = new(0, 1);
        public readonly AnimPlay Play = new();
        public readonly List<string> Soft = ["j_mune_l", "j_mune_r"];
        public readonly List<(string Bone, Quaternion Turn)> Tool = [];

        /// <summary> So far a posing tool pulls the left hand from where it finds it, with the arm after it, in metres; and it makes that forearm so much larger. </summary>
        public Vector3 Pulls;
        public float Grows;

        /// <summary> A lock of hair as modded hairstyles have it: a bone of the hair's own skeleton that no body has. </summary>
        public const string Lock = "j_ex_h0101_ke_b";

        /// <summary> The step is lent our pose; the game's pose is only right against the bones above when the step comes; the game keeps the pose of the frame before. </summary>
        public bool Lends = true, Local, Held;

        /// <summary> How near a hand pushes, in metres; and the bones that Entwine jiggles itself. </summary>
        public float Pushes;
        public string[] Own = [];

        /// <summary> Of the last frame: where physics saw each bone, how it left the soft ones, how far they lagged and were pushed, and whether the game had all else back. </summary>
        public readonly Dictionary<string, Vector3> Saw = [];
        public readonly Dictionary<string, Xform> Left = [];
        public float Lagged, Pushed, Step;

        /// <summary> How long lending and taking back took in all, and in how many frames. </summary>
        public long Took, Frames;
        public bool Back = true, Lent;

        public bool HangsOnSoft(FakePartial partial, FakeBone bone, string[]? or = null)
        {
            for (var b = bone; b != null; b = b.Parent >= 0 ? partial.Bones[b.Parent] : null)
            {
                if (Soft.Contains(b.Name) || or?.Contains(b.Name) == true)
                    return true;
            }

            return false;
        }

        public string NotBack = string.Empty;

        private readonly Dictionary<string, (Vector3 Was, Vector3 Lag)> swings = [];
        private Dictionary<string, Vector3> last = [];

        public SwungStage(ClipBody body)
        {
            Fake = AnimsPlayTests.Fake(body, lock_: Lock);
            unsafe
            {
                PoseEditor.SyncModel = pose => Synced((hkaPose*)pose);
            }
        }

        private static unsafe void Synced(hkaPose* pose)
        {
            for (var i = 0; i < pose->ModelPose.Length; i++)
            {
                if ((pose->BoneFlags.Data[i] & 2) == 0)
                    continue;
                int above = pose->Skeleton->ParentIndices.Data[i];
                var l = pose->LocalPose.Data[i];
                var m = pose->ModelPose.Data + i;
                var (at, turn) = (new Vector3(l.Translation.X, l.Translation.Y, l.Translation.Z), new Quaternion(l.Rotation.X, l.Rotation.Y, l.Rotation.Z, l.Rotation.W));
                if (above >= 0)
                {
                    var on = pose->ModelPose.Data[above];
                    var onTurn = new Quaternion(on.Rotation.X, on.Rotation.Y, on.Rotation.Z, on.Rotation.W);
                    (at, turn) = (new Vector3(on.Translation.X, on.Translation.Y, on.Translation.Z) + Vector3.Transform(at, onTurn), Quaternion.Normalize(onTurn * turn));
                }

                (m->Translation.X, m->Translation.Y, m->Translation.Z) = (at.X, at.Y, at.Z);
                (m->Rotation.X, m->Rotation.Y, m->Rotation.Z, m->Rotation.W) = (turn.X, turn.Y, turn.Z, turn.W);
                pose->BoneFlags.Data[i] &= ~2u;
            }

            pose->ModelInSync = 1;
        }

        public unsafe void Frame(float dt = 1f / 60f)
        {
            if (!Held)
                Fake.InModel();
            if (Local)
                Fake.OnlyLocal(3);
            var began = System.Diagnostics.Stopwatch.GetTimestamp();
            Lent = Lends && Editor.Lend(Fake.Skel);
            Took += System.Diagnostics.Stopwatch.GetTimestamp() - began;
            if (Local && !Lent)
                Fake.InModel();
            Editor.SeeEdits(Fake.Skel, false);
            Physics();
            Editor.SeeEdits(Fake.Skel, true);
            began = System.Diagnostics.Stopwatch.GetTimestamp();
            if (Lent)
                Editor.TakeBack(Fake.Skel);
            (Took, Frames) = (Took + System.Diagnostics.Stopwatch.GetTimestamp() - began, Frames + 1);
            Back = true;
            foreach (var (bone, p) in Fake.Partials.SelectMany((partial, p) => partial.Bones.Select(bone => (bone, p))))
            {
                if (Held || Tool.Count > 0 || Pulls != Vector3.Zero || HangsOnSoft(Fake.Partials[p], bone) || Fake.Now(bone.Name, p) is var now && now.Pos == bone.Pos && now.Rot == bone.Rot)
                    continue;
                (Back, NotBack) = (false, bone.Name);
            }

            Editor.Begin(Fake.Skel);
            foreach (var own in Own)
                Editor.JigglesItself(Editor.Find(own));
            Play.Step(dt, 1f);
            Play.Lay(0, Editor);
            Editor.End();
            var drawn = Drawn();
            Step = last.Count == 0 ? 0f : drawn.Max(b => Vector3.Distance(b.Value, last[b.Key]));
            last = drawn;
        }

        public Dictionary<string, Vector3> Drawn()
            => Fake.Partials.SelectMany((partial, p) => partial.Bones.Select(b => ($"{p}:{b.Name}", Fake.Now(b.Name, p).Pos))).GroupBy(b => b.Item1).ToDictionary(g => g.Key, g => g.First().Pos);

        private unsafe void Physics()
        {
            Saw.Clear();
            foreach (var (name, at) in Drawn())
                Saw[name] = at;

            var hand = new PoseEditor(0, 1);
            hand.Begin(Fake.Skel);
            foreach (var (name, turn) in Tool)
            {
                var bone = hand.Find(name);
                hand.TryGet(bone, out var at);
                hand.MoveSubtree(bone, at.Pos, at.Pos, Quaternion.Normalize(at.Rot * turn * Quaternion.Conjugate(at.Rot)), true, BoneRef.None);
            }

            if (Pulls != Vector3.Zero)
                Pull(hand);
            if (Grows != 0f)
            {
                var partial = Fake.Skel->PartialSkeletons[0].GetHavokPose(0);
                partial->ModelPose.Data[hand.Find("j_ude_b_l").Index].Scale.X += Grows;
            }

            (Lagged, Pushed) = (0f, 0f);
            foreach (var name in Soft)
            {
                var bone = hand.Find(name);
                hand.TryGet(bone, out var at);
                var (was, lag) = swings.TryGetValue(name, out var known) ? known : (at.Pos, Vector3.Zero);
                lag = (lag - (at.Pos - was)) * 0.85f;
                swings[name] = (at.Pos, lag);
                var to = at.Pos + lag;
                Lagged = MathF.Max(Lagged, lag.Length());
                foreach (var arm in new[] { "j_te_l", "j_te_r" })
                {
                    hand.TryGet(hand.Find(arm), out var palm);
                    var off = to - palm.Pos;
                    if (off.Length() is var near && near < Pushes && near > 1e-4f)
                    {
                        Pushed = MathF.Max(Pushed, Pushes - near);
                        to = palm.Pos + off * (Pushes / near);
                    }
                }

                hand.MoveSubtree(bone, at.Pos, to, Quaternion.Identity, true, BoneRef.None);
                hand.TryGetLocal(bone, out var left);
                Left[name] = left;
            }

            hand.End();
        }

        /// <summary> As posing tools do it with a limb: the hand goes as near as it can to so far from where it is, and the elbow gives way in the plane it bends in. </summary>
        private void Pull(PoseEditor hand)
        {
            var (upper, lower, end) = (hand.Find("j_ude_a_l"), hand.Find("j_ude_b_l"), hand.Find("j_te_l"));
            hand.TryGet(upper, out var a);
            hand.TryGet(lower, out var b);
            hand.TryGet(end, out var c);
            var (one, two, way) = (Vector3.Distance(a.Pos, b.Pos), Vector3.Distance(b.Pos, c.Pos), c.Pos + Pulls - a.Pos);
            var far = Math.Clamp(way.Length(), MathF.Abs(one - two) + 1e-3f, one + two - 1e-4f);
            way = Vector3.Normalize(way);
            var aside = b.Pos - a.Pos;
            aside = Vector3.Normalize(aside - way * Vector3.Dot(aside, way));
            var along = (one * one + far * far - two * two) / (2f * far);
            var elbow = a.Pos + way * along + aside * MathF.Sqrt(MathF.Max(one * one - along * along, 0f));
            hand.MoveSubtree(upper, a.Pos, a.Pos, Onto(b.Pos - a.Pos, elbow - a.Pos), true, BoneRef.None);
            hand.TryGet(lower, out b);
            hand.TryGet(end, out c);
            hand.MoveSubtree(lower, b.Pos, b.Pos, Onto(c.Pos - b.Pos, a.Pos + way * far - b.Pos), true, BoneRef.None);
        }

        private static Quaternion Onto(Vector3 from, Vector3 to)
        {
            (from, to) = (Vector3.Normalize(from), Vector3.Normalize(to));
            return Quaternion.Normalize(new Quaternion(Vector3.Cross(from, to), 1f + Vector3.Dot(from, to)));
        }

        public float Run(float seconds, Action? each = null)
        {
            var most = 0f;
            for (var s = 0f; s < seconds; s += 1f / 60f)
            {
                Frame();
                most = MathF.Max(most, Step);
                each?.Invoke();
            }

            return most;
        }

        public Xform Against(string name)
        {
            var hand = new PoseEditor(0, 1);
            unsafe
            {
                hand.Begin(Fake.Skel);
            }

            hand.TryGetLocal(hand.Find(name), out var at);
            hand.End();
            return at;
        }

        public void Dispose() => Fake.Dispose();
    }

    public static void RunSwung(T t)
    {
        Swung(t);
        SwungTail(t);
    }

    private static void Swung(T t)
    {
        var body = Person();
        var motion = Sits(body);
        SwungStage New(bool lends = true, Action<SwungStage>? with = null)
        {
            var stage = new SwungStage(body) { Lends = lends };
            stage.Soft.Add(SwungStage.Lock);
            with?.Invoke(stage);
            stage.Play.Start([Fit(motion, body)]);
            return stage;
        }

        // As it was: physics sees somebody who stands still, so nothing ever lags.
        using (var stiff = New(lends: false))
        {
            var most = 0f;
            stiff.Run(0.5f);
            stiff.Run(2f, () => most = MathF.Max(most, stiff.Lagged));
            t.Check($"physics: not lent our pose it has nothing to do, which is the fault ({most * 1000f:F2} mm)", most < 1e-5f);
        }

        foreach (var local in new[] { false, true })
        {
            var words = local ? " where the game's pose was not worked out in model space yet" : string.Empty;
            using var stage = New(with: s => s.Local = local);
            stage.Run(0.5f);
            var (saw, lag, drawn, back, where, which) = (0f, 0f, 0f, true, string.Empty, string.Empty);
            var before = stage.Drawn();
            stage.Run(2f, () =>
            {
                foreach (var (name, at) in stage.Saw)
                {
                    var partial = stage.Fake.Partials[name[0] - '0'];
                    if (!stage.HangsOnSoft(partial, partial.Bones[partial.IndexOf(name[2..])]))
                        (saw, which) = Vector3.Distance(at, before[name]) is var far && far > saw ? (far, name) : (saw, which);
                }

                lag = MathF.Max(lag, stage.Lagged);
                foreach (var soft in stage.Soft)
                    drawn = MathF.Max(drawn, Vector3.Distance(stage.Against(soft).Pos, stage.Left[soft].Pos));
                if (!stage.Back)
                    (back, where) = (false, stage.NotBack);
                before = stage.Drawn();
            });
            t.Check($"physics: it sees the body as it was drawn last{words} ({saw * 1000f:F3} mm off, {which})", saw < 2e-5f);
            t.Check($"physics: breasts and hair lag behind the animation{words} ({lag * 1000f:F1} mm)", lag > 0.003f);
            t.Check($"physics: and are drawn just as it left them{words} ({drawn * 1000f:F3} mm off)", drawn < 2e-5f);
            t.Check($"physics: everything else is the game's own again, to the last bit{words} {where}", back);
        }

        // Nothing soft at all: not a bit of the pose is changed.
        using (var stage = New(with: s => s.Soft.Clear()))
        {
            var (back, lent) = (true, 0);
            stage.Run(2f, () => (back, lent) = (back && stage.Back, lent + (stage.Lent ? 1 : 0)));
            t.Check($"physics: with nothing to move the game's pose comes back to the last bit {stage.NotBack}", back && lent > 100);
        }

        // Hands on the breasts push them away, where the animation has the hands.
        using (SwungStage stage = New(), idle = New(lends: false))
        {
            stage.Run(1f);
            idle.Run(1f);
            var now = stage.Drawn();
            var near = new[] { "l", "r" }.Min(s => Vector3.Distance(now["0:j_mune_l"], now[$"0:j_te_{s}"]));
            var stands = new[] { "l", "r" }.Min(s => Vector3.Distance(stage.Fake.Rest("j_mune_l").Pos, stage.Fake.Rest($"j_te_{s}").Pos));
            stage.Pushes = idle.Pushes = MathF.Min(near, stands) + MathF.Abs(near - stands) * 0.5f;
            var (pushed, stood) = (0f, 0f);
            stage.Run(1f, () => pushed = MathF.Max(pushed, stage.Pushed));
            idle.Run(1f, () => stood = MathF.Max(stood, idle.Pushed));
            t.Check($"physics: a hand pushes where the animation has it, {near * 100f:F0} cm away, and not where the game's pose has it, {stands * 100f:F0} cm ({pushed * 1000f:F0} and {stood * 1000f:F0} mm)",
                near < stands ? pushed > 0.001f && stood < 1e-5f : pushed < 1e-5f && stood > 0.001f);
        }

        // What Entwine jiggles itself physics leaves alone, and nothing else.
        using (var stage = New(with: s => s.Own = ["j_mune_l"]))
        {
            var (own, other) = (0f, 0f);
            var (rest, right) = (stage.Against("j_mune_l").Pos, stage.Against("j_mune_r").Pos);
            stage.Run(0.5f);
            stage.Run(1.5f, () => (own, other) = (MathF.Max(own, Vector3.Distance(stage.Against("j_mune_l").Pos, rest)), MathF.Max(other, Vector3.Distance(stage.Against("j_mune_r").Pos, right))));
            t.Check($"physics: a part that jiggles by Entwine's own hand is left alone ({own * 1000f:F3} mm), and the other one still goes by physics ({other * 1000f:F1} mm)", own < 2e-5f && other > 0.003f);
        }

        // A tool turns an arm in the same step: it stays on the animation as it did.
        using (SwungStage posed = New(with: s => s.Tool.Add(("j_ude_a_l", Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.5f)))), plain = New())
        {
            posed.Run(1f);
            plain.Run(1f);
            var off = Apart(plain.Against("j_ude_a_l").Rot * Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.5f), posed.Against("j_ude_a_l").Rot);
            t.Check($"physics: what a posing tool turned stays on the animation beside it ({off:F3} degrees; {posed.Play.EditsOn(0)})", off < 0.1f && posed.Play.EditsOn(0).Count == 1);
        }

        // It pulls at a hand: it finds the arm as the animation has it each time, and not as it left it, or it pulls at what it pulled already.
        foreach (var (pull, far, where) in new[] { (new Vector3(0.05f, 0f, 0.02f), 0.0539f, "a little"), (new Vector3(0.3f, 0.1f, 0.2f), 0.33f, "further than it goes") })
        {
            using SwungStage pulled = New(with: s => s.Pulls = pull), plain = New();
            pulled.Run(1f);
            plain.Run(1f);
            var (jumps, most, was, before) = (0f, 0f, Vector3.Zero, Vector3.Zero);
            for (var f = 0; f < 120; f++)
            {
                pulled.Frame();
                plain.Frame();
                var off = pulled.Drawn()["0:j_te_l"] - plain.Drawn()["0:j_te_l"];

                // Against where it would be had it gone on as in the two frames before: the animation moves the arm as well.
                (jumps, most) = (f < 2 ? 0f : MathF.Max(jumps, Vector3.Distance(off, 2f * was - before)), MathF.Max(most, off.Length()));
                (before, was) = (was, off);
            }

            t.Check($"physics: a hand that a posing tool pulls {where} is pulled, {most * 100f:F1} cm, and does not go to and fro ({jumps * 1000f:F2} mm off its way)", MathF.Abs(most - far) < 0.005f && jumps < 0.003f);
        }

        // What a tool made larger stays so, and only once: each frame begins with the game's own size.
        using (var stage = New(with: s => s.Grows = 0.25f))
        {
            stage.Run(1f);
            var (least, most) = (float.MaxValue, 0f);
            stage.Run(1f, () => (least, most) = (MathF.Min(least, stage.Against("j_ude_b_l").Scale.X), MathF.Max(most, stage.Against("j_ude_b_l").Scale.X)));
            t.Check($"physics: a size set with a posing tool stays while an animation plays ({least:F3} to {most:F3})", MathF.Abs(least - 1.25f) < 1e-3f && MathF.Abs(most - 1.25f) < 1e-3f);
        }

        // Still group pose: the game keeps what was drawn, and nothing may creep.
        using (var stage = New())
        {
            stage.Run(1f);
            stage.Held = true;
            stage.Soft.Clear();
            stage.Play.Step(0f, 0f);
            stage.Frame(0f);
            var at = stage.Drawn();
            for (var f = 0; f < 600; f++)
                stage.Frame(0f);
            var creeps = stage.Drawn().Max(b => Vector3.Distance(b.Value, at[b.Key]));
            t.Check($"physics: in a still picture nothing creeps in ten seconds ({creeps * 1000f:F3} mm)", creeps < 1e-4f);
        }

        // In and out of it as softly as before.
        using (SwungStage stage = new(body), plain = new(body) { Lends = false })
        {
            var (most, usual) = (0f, 0f);
            foreach (var (one, which) in new[] { (stage, 0), (plain, 1) })
            {
                one.Run(0.2f);
                one.Play.Start([Fit(motion, body)]);
                var step = one.Run(1f);
                one.Play.Stop();
                step = MathF.Max(step, one.Run(1f));
                (most, usual) = which == 0 ? (step, usual) : (most, step);
            }

            t.Check($"physics: the way in and back goes in steps no larger than without ({most * 1000f:F0} and {usual * 1000f:F0} mm)", most < usual * 1.5f + 0.005f);
            t.Check("physics: and after it nothing is lent any more", !stage.Lent && !stage.Editor.Laid);
        }
    }

    /// <summary> A tail and a skirt the animation moves too: what physics does to them comes on top. </summary>
    private static void SwungTail(T t)
    {
        var body = Person();
        var hangs = new[] { "n_sippo_b", "j_sk_b_a_l" }.Where(b => body.IndexOf(b) >= 0).ToArray();
        t.Check($"physics: the made-up body has a tail or a skirt ({string.Join(", ", hangs)})", hangs.Length > 0);
        var motion = Sits(body);
        using SwungStage stage = new(body), plain = new(body) { Lends = false };
        foreach (var one in new[] { stage, plain })
        {
            one.Soft.Clear();
            one.Play.Start([Fit(motion, body)]);
        }

        stage.Soft.AddRange(hangs);
        stage.Run(0.5f);
        plain.Run(0.5f);
        var (most, off) = (0f, 0f);
        for (var f = 0; f < 600; f++)
        {
            stage.Frame();
            plain.Frame();
            foreach (var bone in hangs)
            {
                var apart = Vector3.Distance(stage.Against(bone).Pos, plain.Against(bone).Pos);
                (most, off) = (MathF.Max(most, apart), MathF.Max(off, apart - stage.Lagged));
            }
        }

        t.Check($"physics: a tail and a skirt swing on top of the animation ({most * 1000f:F1} mm), by what physics did and no more, for ten seconds ({off * 1000f:F2} mm more)", most > 0.002f && off < 0.002f);
        stage.Play.Stop();
        plain.Play.Stop();
        var (step, usual) = (stage.Run(1f), plain.Run(1f));
        t.Check($"physics: and go back as softly ({step * 1000f:F0} and {usual * 1000f:F0} mm)", step < usual * 1.5f + 0.005f);
    }

    /// <summary> "anims-play physics LIST": the same with the bodies and animations of real mods, out of a list of files. Numbers only; stops by itself after most of a minute. </summary>
    public static int SwungClips(string list, float most_ = 45f)
    {
        var (files, clock) = (System.IO.File.ReadAllLines(list), System.Diagnostics.Stopwatch.StartNew());
        var (clips, bad, swings, seen, left, lag) = (0, new List<string>(), 0, 0f, 0f, new List<float>());
        var (took, frames) = (0L, 0L);
        var reader = new ClipReader();
        foreach (var file in files)
        {
            if (clock.Elapsed.TotalSeconds > most_)
                break;

            (BoneMotion Motion, ClipBody Body) one;
            try
            {
                var read = ClipFile.Read(reader.Load(file));
                var at = Array.FindIndex(read.Pap.Entries, e => e.Face == 0);
                if (at < 0 || !read.Pap.IsHuman || AnimsBodies.Dressed(read.Pap.ModelId) is not { } body)
                    continue;
                var clip = read.Of(read.Pap.Entries[at]);
                if (ClipTracks.Open(clip, body) is not { } tracks || BoneMotion.Make(clip, tracks, body) is not { } motion)
                    continue;
                one = (motion, body);
            }
            catch (System.IO.InvalidDataException)
            {
                continue;
            }

            if (FittedMotion.For([new AnimRole(one.Motion, one.Body, one.Body)]) is not { } fitted)
                continue;

            clips++;
            using var stage = new SwungStage(one.Body);
            stage.Soft.RemoveAll(b => one.Body.IndexOf(b) < 0);
            stage.Soft.AddRange(new[] { "iv_shiri_l", "iv_shiri_r", "ya_shiri_phys_l", "n_sippo_b", "j_sk_b_a_l" }.Where(b => one.Body.IndexOf(b) >= 0));
            stage.Soft.Add(SwungStage.Lock);
            stage.Play.Start(fitted);
            stage.Run(0.6f);
            var (before, far, drawn, most, back, which) = (stage.Drawn(), 0f, 0f, 0f, true, string.Empty);
            var hanging = BoneMotion.Known[BoneMotion.FirstHanging..];
            stage.Run(1.5f, () =>
            {
                foreach (var (name, at) in stage.Saw)
                {
                    var partial = stage.Fake.Partials[name[0] - '0'];
                    if (!stage.HangsOnSoft(partial, partial.Bones[partial.IndexOf(name[2..])], hanging))
                        (far, which) = Vector3.Distance(at, before[name]) is var off && off > far ? (off, name) : (far, which);
                }

                foreach (var soft in stage.Soft.Where(b => !hanging.Contains(b)))
                    drawn = MathF.Max(drawn, Vector3.Distance(stage.Against(soft).Pos, stage.Left[soft].Pos));
                (most, back, before) = (MathF.Max(most, stage.Lagged), back && stage.Back, stage.Drawn());
            });
            swings += most > 0.001f ? 1 : 0;
            (seen, left) = (MathF.Max(seen, far), MathF.Max(left, drawn));
            lag.Add(most);
            (took, frames) = (took + stage.Took, frames + stage.Frames);
            var over = which.Length > 2 && one.Body.IndexOf(which[2..]) is >= 0 and var b0 && one.Body.Parents[b0] is >= 0 and var b1 ? one.Body.Names[b1] : string.Empty;
            if (!back || far > 1e-4f || drawn > 1e-4f || !float.IsFinite(most + far + drawn))
                bad.Add($"{System.IO.Path.GetFileName(file)} on {one.Body.Model}: back {back} {stage.NotBack}, seen {far * 1000f:F3} mm off ({which} on {over}), drawn {drawn * 1000f:F3} mm off");
        }

        lag.Sort();
        Console.WriteLine($"{clips} animations in {clock.Elapsed.TotalSeconds:F0} s: physics saw the body within {seen * 1000f:F3} mm, soft parts were drawn within {left * 1000f:F3} mm of where it left them; something swung in {swings}, the middle one by {(lag.Count > 0 ? lag[lag.Count / 2] * 1000f : 0f):F0} mm. It takes {took * 1e6 / System.Diagnostics.Stopwatch.Frequency / Math.Max(frames, 1):F0} microseconds a body and frame. Wrong: {bad.Count}");
        bad.Take(60).ToList().ForEach(Console.WriteLine);
        return bad.Count == 0 && clips > 0 ? 0 : 1;
    }
}
