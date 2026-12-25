using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Cum;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> How a laid animation looks: tails and skirts, fingers, hands the engine has to leave where they are, everyday ones, and who bears whom. </summary>
internal static partial class AnimsPlayTests
{
    private static readonly string[] Ends = ["iv_hito_c_l", "iv_naka_c_l", "iv_kusu_c_l", "iv_ko_c_l"];
    private static readonly string[] TailBones = ["n_sippo_a", "n_sippo_b", "n_sippo_c", "n_sippo_d", "n_sippo_e"];

    /// <summary> The made-up body with a tail, a skirt and the ends of the left hand's fingers where the game's have them. </summary>
    private static ClipBody Whole()
    {
        var body = Person();
        var (names, parents, rest) = (body.Names.ToList(), body.Parents.ToList(), body.Rest.ToList());
        foreach (var end in Ends)
        {
            names.Add(end);
            parents.Add(body.IndexOf("j" + end[2..^4] + "_b_l"));
            rest.Add(AnimsClipFiles.At(new Vector3(0.025f, 0f, 0f), Quaternion.Identity));
        }

        var made = new ClipBody { Model = body.Model, Names = [.. names], Parents = [.. parents], Rest = [.. rest] };
        void Put(string bone, float x, float y, float z) => made.Rest[made.IndexOf(bone)] = AnimsClipFiles.At(new Vector3(x, y, z), Quaternion.Identity);
        Put("n_sippo_a", 0f, -0.07f, -0.09f);
        foreach (var bone in TailBones[1..])
            Put(bone, 0f, -0.09f, -0.16f);
        foreach (var (side, x) in new[] { ("_l", 1f), ("_r", -1f) })
        {
            Put("j_sk_f_a" + side, 0.07f * x, 0f, 0.10f);
            Put("j_sk_f_b" + side, 0f, -0.37f, 0.04f);
            Put("j_sk_f_c" + side, 0f, -0.11f, 0.01f);
            Put("j_sk_b_a" + side, 0.07f * x, 0f, -0.10f);
            Put("j_sk_b_b" + side, 0f, -0.17f, -0.02f);
            Put("j_sk_b_c" + side, 0f, -0.28f, -0.03f);
        }

        return made;
    }

    /// <summary> A pose that breathes, with the bones turned as told and every other bone at rest. </summary>
    private static BoneMotion Poses(ClipBody body, float hips, bool hanging, (string Bone, Vector3 About, float Turn)[]? turned = null, string swings = "")
    {
        var bones = Enumerable.Range(0, body.Names.Length).Where(i => body.Names[i] is not ("n_root" or "n_throw") && !body.Names[i].StartsWith("iv_")).ToArray();
        QsTransform At(int bone, float part)
        {
            var name = body.Names[bone];
            var turn = Quaternion.Identity;
            foreach (var (which, about, angle) in turned ?? [])
                turn = which == name ? turn * Quaternion.CreateFromAxisAngle(about, which == swings ? part : angle) : turn;
            return AnimsClipFiles.At(name == "n_hara" ? new Vector3(0f, hips, 0f) : V(body.Rest[bone]), name == "j_sebo_b" ? Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.03f * Sin(part)) : turn);
        }

        var file = ClipFile.Read(AnimsClipFiles.Pap(AnimsClipFiles.Havok(5, AnimsClipFiles.Interleaved(bones, 2f, (i, s) => At(bones[i], s / 2f))), ("cbem_test", 0, 0)));
        return BoneMotion.Make(file.Clips[0], ClipTracks.Open(file.Clips[0], body)!, body, hanging: hanging)!;
    }

    private static readonly (string, Vector3, float)[] Seated = [("j_asi_a_l", Vector3.UnitX, -1.45f), ("j_asi_a_r", Vector3.UnitX, -1.45f)];

    /// <summary> A tail and a skirt do as the animation has them, and where it says nothing the skirt lies on the legs and the tail on the floor. </summary>
    private static void Hanging(T t)
    {
        var body = Whole();
        var own = Seated.Concat([("n_sippo_a", Vector3.UnitX, 0.5f), ("n_sippo_c", Vector3.UnitY, 0.9f), ("j_sk_f_a_l", Vector3.UnitX, -1.3f), ("j_sk_f_a_r", Vector3.UnitX, -1.2f)]).ToArray();
        void Idle(Stage stage)
        {
            // The game has them swing about while it stands.
            foreach (var bone in new[] { "n_sippo_a", "j_sk_f_a_l", "j_sk_f_a_r", "j_sk_b_a_l" })
                stage.Fake.Rest(bone).Rot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.4f);
        }

        using (var stage = new Stage(body))
        {
            Idle(stage);
            var fitted = Fit(Poses(body, 0.35f, true, own), body);
            stage.Play.Start([fitted]);
            stage.Run(0.8f);
            t.Check($"hanging: a tail and a skirt go as the animation has them, whatever they do in the game's pose ({Off(stage, fitted, body) * 1000f:F1} mm off)", Off(stage, fitted, body) < 0.004f && fitted.Motion.Count > 60);
        }

        using (var stage = new Stage(body))
        {
            Idle(stage);
            stage.Play.Start([Fit(Poses(body, 0.12f, false, Seated), body)]);
            var most = stage.Run(0.8f);
            Vector3 Way(string from, string to) => Vector3.Normalize(stage.Fake.Now(to, 0).Pos - stage.Fake.Now(from, 0).Pos);
            var (skirt, tail) = (MathF.Max(Apart(Way("j_sk_f_a_l", "j_sk_f_b_l"), Way("j_asi_a_l", "j_asi_b_l")), Apart(Way("j_sk_f_a_r", "j_sk_f_b_r"), Way("j_asi_a_r", "j_asi_b_r"))), TailBones.Min(b => stage.Fake.Now(b, 0).Pos.Y));
            t.Check($"hanging: of a movement without them, as a pair gets it, the skirt lies on the thighs ({skirt:F0} degrees off them) and no tail is in the floor (lowest {tail * 100f:F1} cm; steps of {most * 1000f:F0} mm)", skirt < 15f && tail > 0.02f && most < 0.16f);
            var straight = TailBones.Zip(TailBones.Skip(1), (a, b) => Vector3.Distance(stage.Fake.Now(a, 0).Pos, stage.Fake.Now(b, 0).Pos)).Max(l => MathF.Abs(l - new Vector2(0.09f, 0.16f).Length()));
            t.Check($"hanging: and it is not stretched for it ({straight * 1000f:F2} mm)", straight < 1e-4f);
        }

        // One whose tail ends elsewhere than it began still goes round.
        var tailed = Poses(body, 0.35f, true, [.. own, ("n_sippo_b", Vector3.UnitX, 0f)], swings: "n_sippo_b");
        using (var stage = new Stage(body))
        {
            stage.Play.Start([Fit(tailed, body)]);
            stage.Run(1f);
            var most = stage.Run(4f);
            t.Check($"hanging: a tail that ends elsewhere does not make it a movement that is over, nor does it jump back ({most * 1000f:F0} mm in a frame)", tailed.Loops && most < 0.05f);
        }

        var (whole, sent) = (Poses(body, 0.35f, true, own), Poses(body, 0.35f, false, own));
        t.Check($"hanging: what is sent leaves them out ({sent.Write().Length} of {whole.Write().Length} bytes)", sent.Write().Length < whole.Write().Length && !Enumerable.Range(0, sent.Count).Any(i => sent.Bone(i).StartsWith("n_sippo") || sent.Bone(i).StartsWith("j_sk")));
    }

    /// <summary> What lies on the floor goes there from the air and round on it without a leap, however it is turned. </summary>
    private static void Lying(T t)
    {
        // Turned down by a hundredth of a degree at a time: the end has to go about 0.07 mm for that.
        var said = new List<string>();
        var (touches, comes) = (0f, 0f);
        foreach (var (high, side) in new[] { (0.25f, 8f), (0.25f, 40f), (0.05f, 8f), (0.25f, 165f) })
        {
            var (chain, last, most) = (new FloorChain([0, 1, 2]), Vector3.Zero, 0f);
            for (var k = 0; k <= 9000; k++)
            {
                var way = Quaternion.CreateFromAxisAngle(Vector3.UnitY, (90f + side) / 57.3f) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, k * -0.01f / 57.3f);
                Xform[] pose = [new(new Vector3(0f, high, -0.1f), way, Vector3.One), new(new Vector3(0.2f, 0f, 0f), Quaternion.Identity, Vector3.One), new(new Vector3(0.2f, 0f, 0f), Quaternion.Identity, Vector3.One)];
                chain.Lay(pose, [true, true, true], new Xform(Vector3.Zero, Quaternion.Identity, Vector3.One), 1f, 1f / 240f);
                var end = Hangs.Under(Hangs.Under(pose[0], pose[1]), pose[2]).Pos;
                (most, last) = (k > 0 ? MathF.Max(most, Vector3.Distance(end, last)) : 0f, end);
            }

            // One that goes ahead between the legs has to come round to the back meanwhile.
            (touches, comes) = side < 90f ? (MathF.Max(touches, most), comes) : (touches, most);
            said.Add($"{most * 1000f:F2}");
        }

        t.Check($"lying: a tail that is lowered onto the floor bit by bit lies down bit by bit ({string.Join(", ", said)} mm a step)", touches < 0.00015f && comes < 0.001f);

        // One of five bones that turns every which way for a minute, seen eight thousand times a second: what still goes far in one of those is a leap.
        var random = new Random(7);
        var speeds = Enumerable.Range(0, 24).Select(_ => 0.5f + 4f * random.NextSingle()).ToArray();
        var (tail, bones, own) = (new FloorChain([0, 1, 2, 3, 4]), new[] { true, true, true, true, true }, new Xform[5]);
        var (leap, sinks, bends, tips) = (0f, 0f, 0f, 0f);
        var tip = Quaternion.Identity;
        Vector3[] now = new Vector3[5], was = new Vector3[5];
        for (var k = 0; k < 480_000; k++)
        {
            var time = k / 8000f;
            float Sway(int of, float far) => far * MathF.Sin(speeds[of] * time + of);
            Quaternion Any(int of, float far) => Quaternion.CreateFromYawPitchRoll(Sway(of, far), Sway(of + 1, far), Sway(of + 2, far));
            for (var b = 0; b < own.Length; b++)
                own[b] = new Xform(b == 0 ? new Vector3(0f, -0.07f, -0.09f) : new Vector3(0f, -0.09f, -0.14f), Any(3 * b, b == 0 ? 1.6f : 0.6f), Vector3.One);
            var hips = new Xform(new Vector3(0f, 0.35f + Sway(20, 0.25f), 0f), Any(16, 1.2f), Vector3.One);
            var pose = (Xform[])own.Clone();
            tail.Lay(pose, bones, hips, 1f, 1f / 8000f);
            var (at, before) = (Hangs.Under(hips, pose[0]), now[4]);
            now[0] = at.Pos;
            for (var b = 1; b < now.Length; b++)
            {
                at = Hangs.Under(at, pose[b]);
                now[b] = at.Pos;
                var length = pose[b].Pos.Length();
                sinks = MathF.Max(sinks, MathF.Min(0.03f, now[b - 1].Y + 0.3f * length) - now[b].Y);
                bends = MathF.Max(bends, MathF.Abs(Vector3.Distance(now[b], now[b - 1]) - length));
            }

            for (var b = 1; k > 0 && b < now.Length; b++)
                leap = MathF.Max(leap, Vector3.Distance(now[b], was[b]));
            tips = k > 0 ? MathF.Max(tips, 114.6f * MathF.Acos(MathF.Min(MathF.Abs(Quaternion.Dot(at.Rot, tip)), 1f))) : 0f;
            tip = at.Rot;
            now.CopyTo(was, 0);
        }

        t.Check($"lying: one that turns every way for a minute never leaps ({leap * 1000f:F1} mm and {tips:F1} degrees at the most in an 8000th of a second), is never in the floor ({sinks * 1000f:F2} mm) and never stretched", leap < 0.006f && sinks < 1e-4f && bends < 1e-4f);

        // It comes in from nothing, for one that hangs into the floor in the pose before.
        var (rises, first, last0) = (0f, 0f, Vector3.Zero);
        var comesUp = new FloorChain([0, 1, 2, 3, 4]);
        for (var k = 0; k <= 4000; k++)
        {
            for (var b = 0; b < own.Length; b++)
                own[b] = new Xform(new Vector3(0f, -0.12f, -0.12f), b == 2 ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.8f) : Quaternion.Identity, Vector3.One);
            var hips = new Xform(new Vector3(0f, 0.3f, 0f), Quaternion.Identity, Vector3.One);
            comesUp.Lay(own, bones, hips, k / 4000f, 1f / 4000f);
            var at = Hangs.Under(hips, own[0]);
            for (var b = 1; b < own.Length; b++)
                at = Hangs.Under(at, own[b]);
            (rises, first, last0) = (k > 0 ? MathF.Max(rises, Vector3.Distance(at.Pos, last0)) : 0f, k == 1 ? Vector3.Distance(at.Pos, last0) : first, at.Pos);
        }

        t.Check($"lying: it comes out of the floor from nothing ({first * 1000f:F2} mm at first, then {rises * 1000f:F2} at the most in a 4000th of the way) and ends on it ({last0.Y * 100f:F1} cm)", first < 0.0015f && rises < 0.002f && last0.Y > 0.0299f);

        // On a body: a tail that lies behind, one that goes ahead between the legs and one straight down, in place of each other at any moment, and the skirt on the legs on the floor.
        var body = Whole();
        FittedMotion Tailed(float up, float hips, bool turned = false) => Fit(Poses(body, hips, true, [.. Seated, ("n_sippo_a", Vector3.UnitX, up), ("n_sippo_c", Vector3.UnitY, turned ? 0.9f : 0.1f)]), body);
        var (behind, ahead, down, sent) = (Tailed(0.3f, 0.12f, true), Tailed(-1.9f, 0.14f), Tailed(-1.05f, 0.3f), Fit(Poses(body, 0.12f, false, Seated), body));
        var worst = new Dictionary<string, float>();
        foreach (var rate in new[] { 240, 960 })
        {
            using var stage = new Stage(body);
            foreach (var (what, next, wait) in new (string, FittedMotion?, float)[] { ("start", behind, 0.7f), ("change", ahead, 0.7f), ("change", down, 0.6f), ("change", behind, 0.13f), ("change", ahead, 0.2f), ("change", sent, 0.17f), ("change", down, 0.21f), ("stop", null, 0.22f),
                ("start", ahead, 0.5f), ("change", sent, 0.6f), ("stop", null, 0.6f), ("start", down, 0.7f), ("stop", null, 0.6f) })
            {
                stage.Play.Start(next != null ? [next] : []);
                for (var k = 0; k < wait * rate; k++)
                {
                    stage.Frame(1f / rate);
                    worst[$"{what} {rate}"] = MathF.Max(worst.GetValueOrDefault($"{what} {rate}"), stage.Sudden);
                }
            }
        }

        // Away for a second while another one begins: nobody saw how it lay, so it lies as if it had always lain so.
        using (Stage gone = new(body), there = new(body))
        {
            gone.Play.Start([behind]);
            there.Play.Start([ahead]);
            gone.Run(1f);
            there.Run(3f);
            unsafe
            {
                for (var k = 0; k < 60; k++)
                {
                    gone.Editor.Begin((FFXIVClientStructs.FFXIV.Client.Graphics.Render.Skeleton*)null);
                    gone.Play.Step(1f / 60f);
                    gone.Editor.End();
                    if (k == 10)
                        gone.Play.Start([ahead]);
                }
            }

            gone.Frame();
            var off = TailBones.Max(b => Vector3.Distance(gone.Fake.Now(b, 0).Pos, there.Fake.Now(b, 0).Pos));
            t.Check($"lying: on a body that was away it lies as it should at once ({off * 1000f:F1} mm off)", off < 0.001f);
        }

        t.Check($"lying: nor on a body that begins, changes and stops, with a tail that lies another way in each ({string.Join(", ", worst.Select(w => $"{w.Key} a second {w.Value * 1000f:F1}"))} mm)", worst.Where(w => w.Key.EndsWith("960")).All(w => w.Value < 0.012f));
    }

    private static float Apart(Vector3 a, Vector3 b) => MathF.Acos(Math.Clamp(Vector3.Dot(a, b), -1f, 1f)) * 57.3f;

    /// <summary> A finger is straight or curled, never bent back: not by the pose the game plays underneath, not by the animation, and not on the way between two. </summary>
    private static void Fingers(T t)
    {
        var body = Whole();
        // The left hand's fingers point along X and close about -Z: a turn about +Z bends them back.
        float Back(Stage stage)
        {
            var most = 0f;
            foreach (var finger in new[] { "hito", "naka", "kusu", "ko" })
            {
                var before = stage.Fake.Now("j_te_l", 0).Rot;
                foreach (var bone in new[] { $"j_{finger}_a_l", $"j_{finger}_b_l", $"iv_{finger}_c_l" })
                {
                    var now = stage.Fake.Now(bone, 0).Rot;
                    var turn = Quaternion.Conjugate(before) * now;
                    most = MathF.Max(most, 114.6f * MathF.Atan2(turn.W < 0f ? -turn.Z : turn.Z, MathF.Abs(turn.W)));
                    before = now;
                }
            }

            return most;
        }

        using (var stage = new Stage(body))
        {
            foreach (var end in Ends)
                stage.Fake.Rest(end).Rot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.3f);
            stage.Frame();
            var under = Back(stage);
            stage.Play.Start([Fit(Poses(body, 0.9f, true), body)]);
            stage.Frame();
            var first = Back(stage);
            stage.Run(0.8f);
            t.Check($"fingers: the ends no animation names are straight, not as the game's pose has them ({Back(stage):F2} degrees back, {under:F0} there and {first:F0} in the first moment)", under > 15f && Back(stage) < 0.05f && MathF.Abs(first - under) < 1f);
            stage.Play.Stop();
            stage.Run(0.8f);
            t.Check("fingers: and after it they are the game's own again to the bit", !stage.Laid && stage.Fake.PoseIsUntouched(out _));
        }

        (string, Vector3, float)[] pressed = [.. new[] { "hito", "naka", "kusu", "ko" }.Select(f => ($"j_{f}_a_l", Vector3.UnitZ, 0.6f))], curled = [.. new[] { "hito", "naka", "kusu", "ko" }.SelectMany(f => new[] { ($"j_{f}_a_l", Vector3.UnitZ, -0.9f), ($"j_{f}_b_l", Vector3.UnitZ, -0.9f) })];
        using (var stage = new Stage(body))
        {
            var fitted = Fit(Poses(body, 0.9f, true, pressed), body);
            stage.Play.Start([fitted]);
            var steps = stage.Run(0.8f);
            // Where the clip has the tip of the middle finger, a hand's length from the wrist, with the arm out as at rest.
            var (wrist, end) = (stage.Fake.Now("j_te_l", 0).Pos, stage.Fake.Now("iv_naka_c_l", 0));
            var clip = wrist + new Vector3(0.07f, 0f, 0f) + Vector3.Transform(new Vector3(0.08f, 0f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.6f));
            var tip = Vector3.Distance(end.Pos + Vector3.Transform(new Vector3(0.025f, 0f, 0f), end.Rot), clip);
            t.Check($"fingers: one that the animation bends back by 34 degrees is straight, and its end stays about where that has it ({Back(stage):F2} degrees, {tip * 100f:F1} cm off)", Back(stage) < 0.05f && tip < 0.01f);
            var most = 0f;
            foreach (var next in new[] { Fit(Poses(body, 0.9f, true, curled), body), fitted, Fit(Poses(body, 0.4f, true, [.. Seated, .. curled]), body), fitted })
            {
                stage.Play.Start([next]);
                for (var k = 0; k < 14; k++)
                {
                    stage.Frame();
                    (most, steps) = (MathF.Max(most, Back(stage)), MathF.Max(steps, stage.Step));
                }
            }

            t.Check($"fingers: nor on the way from one to the other, begun in the middle of each ({most:F2} degrees, steps of {steps * 1000f:F0} mm)", most < 0.05f && steps < 0.1f);
        }

        // In from the game's own pose and out to it, all the way and turned round in the middle. That pose has the end of the little finger 3 degrees back: more than that is never seen.
        using (var stage = new Stage(body))
        {
            stage.Fake.Rest("iv_ko_c_l").Rot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.05f);
            stage.Frame();
            var (under, most, steps) = (Back(stage), 0f, 0f);
            var fitted = Fit(Poses(body, 0.9f, true, pressed), body);
            for (var k = 0; k < 240; k++)
            {
                if (k is 0 or 84)
                    stage.Play.Start([fitted]);
                else if (k is 60 or 110)
                    stage.Play.Stop();
                stage.Frame(1f / 120f);
                (most, steps) = (MathF.Max(most, Back(stage)), MathF.Max(steps, stage.Step));
            }

            t.Check($"fingers: nor on the way in from the game's own pose or out to it ({most:F2} degrees back, {under:F2} in that pose, steps of {steps * 1000f:F0} mm)", most < under + 0.05f && steps < 0.05f && !stage.Laid && stage.Fake.PoseIsUntouched(out _));
        }
    }

    /// <summary> The hands of two who play one are the animation's: no hold, no hug and no rest takes them by itself. </summary>
    private static void Hands(T t)
    {
        foreach (var hug in new[] { false, true })
        {
            using var one = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var two = FakeCharacter.WithSockets(new Vector3(hug ? 0f : -0.30f, 0f, hug ? 0.32f : 0.30f), 180f);
            var world = new World { HandsEnabled = true, PlainHands = true };
            Member[] members = [world.Add(one, "One"), world.Add(two, "Two")];
            foreach (var member in members)
            {
                member.Setup.Hugs = hug;
                foreach (var hand in member.Setup.Hands!)
                    (hand.Touch, hand.GrabDistance) = (true, 0.4f);
            }

            var laid = false;
            world.BeforeStep = () => Array.ForEach(members, m => m.Laid = laid);
            string Does() => string.Join(", ", members.Select(m => $"hug {m.HugWeight:F2} hands {string.Join('/', m.Hands.Select(h => h.Weight.ToString("F2")))}"));
            float Most() => members.Max(m => MathF.Max(m.HugWeight, m.Hands.Max(h => h.Weight)));
            world.Run(240);
            var (before, held) = (Does(), Most());
            laid = true;
            var step = 0f;
            var last = one.Partials[0].Bones.Select(b => one.Now(b.Name, 0).Pos).ToArray();
            for (var k = 0; k < 150; k++)
            {
                world.Frame();
                var now = one.Partials[0].Bones.Select(b => one.Now(b.Name, 0).Pos).ToArray();
                (step, last) = (MathF.Max(step, now.Zip(last, Vector3.Distance).Max()), now);
            }

            var off = one.Partials[0].Bones.Max(b => Vector3.Distance(one.Now(b.Name, 0).Pos, b.Pos));
            t.Check($"hands: {(hug ? "a hug" : "a hold")} that was on is let go of softly when an animation begins ({before}; steps of {step * 1000f:F0} mm)", held > 0.9f && Most() == 0f && step < 0.05f);
            t.Check($"hands: and none begins while it plays: they are where that has them ({off * 1000f:F2} mm off)", off < (hug ? 0.002f : 1e-5f));
            t.Check("hands: what the user has them do they still may", members.All(m => m.Hands.All(h => LinkEngine.MayTake(h, HandUse.Act) && LinkEngine.MayTake(h, HandUse.Placed) && !LinkEngine.MayTake(h, HandUse.Holding) && !LinkEngine.MayTake(h, HandUse.Reach))));
            laid = false;
            world.Run(240);
            t.Check($"hands: after it they do as before ({Does()})", Most() > 0.9f);
        }

        // Who is told what, from the player: also on the way back, when the pose is not the animation's own any more.
        var body = Person();
        using var stage = new Stage(body);
        var member2 = new Member(CharacterSetup.CreateDefault("One"), "One");
        string Told()
        {
            stage.Frame();
            stage.Play.Tell(0, member2, stage.Laid);
            return $"{(member2.Laid ? "laid " : "")}{(member2.Animated ? "animated " : "")}{(member2.Everyday ? "everyday" : "")}";
        }

        var said = new List<string> { Told() };
        var sits = Sits(body);
        stage.Play.Start(FittedMotion.For([new AnimRole(sits, body, body, 1f, true)])!);
        said.Add(Told());
        stage.Play.Stop();
        said.Add(Told());
        stage.Play.Start([Fit(sits, body)]);
        said.Add(Told());
        stage.Play.Stop();
        stage.Run(1f);
        said.Add(Told());
        t.Check($"hands: the engine is told ({string.Join("; ", said)})", said.SequenceEqual(["", "laid animated everyday", "laid everyday", "laid animated ", ""]));
    }

    /// <summary> No plug goes in by itself while an everyday one plays; one that the user picks does. </summary>
    private static void Everyday(T t)
    {
        var (world, a, b, plugBody, body) = EnteringTests.BentScene(60f);
        using var ownedPlug = plugBody;
        using var ownedBody = body;
        world.Run(120);
        var plug = a.Plugs[0];
        var before = plug.Weight;
        world.BeforeStep = () => a.Everyday = b.Everyday = true;
        world.Run(120);
        var (during, feet) = (plug.Weight, Vector3.Distance(plugBody.Now("j_asi_d_l", 0).Pos, plugBody.Rest("j_asi_d_l").Pos));
        (a.Pick, a.PickIn) = (SocketPick.Anus, b);
        world.Run(120);
        var picked = plug.Weight;
        world.BeforeStep = () => a.Everyday = b.Everyday = false;
        (a.Pick, a.PickIn) = (SocketPick.None, null);
        world.Run(120);
        t.Check($"everyday: a plug in reach of a socket stays out ({before:F2} before, {during:F2} while it plays, feet {feet * 1000f:F1} mm off), goes in when that is picked ({picked:F2}), and after it as ever ({plug.Weight:F2})",
            before > 0.95f && during == 0f && feet < 0.001f && picked > 0.95f && ReferenceEquals(plug.Target?.Owner, b) && plug.Weight > 0.95f);
    }

    /// <summary> Who stands on their own feet by the movement, and who sits, kneels, lies or is carried: only the first stays on the ground when the other one is drawn above it. </summary>
    private static void Standing(T t)
    {
        var body = Person();
        const float right = MathF.PI / 2f;
        (string, Vector3, float)[] Legs(float thigh, float knee) => [.. new[] { "_l", "_r" }.SelectMany(s => new[] { ("j_asi_a" + s, Vector3.UnitX, thigh), ("j_asi_b" + s, Vector3.UnitX, knee) })];
        var said = new List<string>();
        foreach (var (what, movement, stands) in new[]
        {
            ("standing", Poses(body, 0.97f, true), true), ("with bent knees", Sits(body, 2f, 0.2f), true), ("on one foot", Poses(body, 0.97f, true, [("j_asi_a_l", Vector3.UnitX, -right)]), true),
            ("made for high heels, the toes in the floor", Poses(body, 0.90f, true), true), ("carried", Poses(body, 1.3f, true), false), ("on a chair, the feet on the floor", Poses(body, 0.61f, true, Legs(-right, right)), false),
            ("on the floor, the feet too", Poses(body, 0.15f, true, Legs(-right - 0.6f, 1.4f)), false), ("kneeling", Poses(body, 0.47f, true, Legs(0f, right)), false),
            ("lying", Poses(body, 0.12f, true, [("n_hara", Vector3.UnitX, -right)]), false),
        })
        {
            // Asked of the clip: on a body of another build it is the same.
            if (Fit(movement, body).OnFeet != stands || Fit(movement, body, Person(1.3f, 101)).OnFeet != stands)
                said.Add(what);
        }

        t.Check($"standing: it is known who stands on their own feet{(said.Count == 0 ? string.Empty : ", but not " + string.Join(", ", said))}", said.Count == 0);
    }

    /// <summary> Who lies under the other bears them, nobody is lowered into the floor, and heads and trunks that touch stay together. </summary>
    private static void Bearing(T t)
    {
        var body = Person();
        // One sits on the other, who is on a bench: nobody's feet are on the floor.
        var (over, under) = (Sits(body, 2f, 0.3f, off: new Vector3(0f, 0.85f, 0f)), Sits(body, 2f, 0.3f, off: new Vector3(0f, 0.55f, 0f)));
        var cast = FittedMotion.For([new(over, body, body, 0.96f), new(under, body, body, 1.12f)])!;
        t.Check($"bearing: on a bench the one underneath stays on it ({cast[1].Aside.Y * 100f:F1} cm), and the one on top is raised ({cast[0].Aside.Y * 100f:F1} cm)", cast[1].Aside.Y == 0f && cast[0].Aside.Y > 0.03f);
        var beside = FittedMotion.For([new(under, body, body, 0.96f), new(Sits(body, 2f, 0.3f, off: new Vector3(0.3f, 0.55f, 0f)), body, body, 1.12f)])!;
        t.Check($"bearing: two side by side sit on the same one ({beside[1].Aside.Y * 100f:F1} cm)", beside[1].Aside.Y < -0.03f && beside[0].Aside.Y == 0f);

        // A giant who hangs on somebody small, and a movement that has the feet in the floor.
        var giant = FittedMotion.For([new(Sits(body, 2f, 0.3f), body, body, 0.6f), new(Sits(body, 2f, 0.3f, off: new Vector3(0f, 0.2f, 0.25f)), body, body, 2f)])!;
        var (hangs, sinks) = (new Figure(giant[1].Motion, body, giant[1]), float.MaxValue);
        hangs.At(0.3f, null, true);
        for (var i = 0; i < Figure.Points; i++)
            sinks = MathF.Min(sinks, hangs.Under(i));
        var (deep, longer) = (Sits(body, 2f, 0.3f, off: new Vector3(0f, -0.04f, 0f)), Person(1f, 101, 1.1f));
        var stands = Fit(deep, body, longer);
        var (fitted, bare, lowest, was) = (new Figure(deep, longer, stands), new Figure(deep, longer, stands), float.MaxValue, float.MaxValue);
        fitted.At(0.3f, null, true);
        bare.At(0.3f);
        for (var i = 0; i < Figure.Points; i++)
            (lowest, was) = (MathF.Min(lowest, fitted.Under(i)), MathF.Min(was, bare.Under(i)));
        t.Check($"bearing: nobody is lowered into the floor ({sinks * 100f:F1} cm, {giant[1].Aside.Y * 100f:F0} lower), nor further into it by longer legs ({lowest * 100f:F1} cm, {was * 100f:F1} without)", sinks > -0.02f && giant[1].Aside.Y < -0.05f && lowest >= MathF.Min(was, 0f) - 0.001f);

        // Somebody who bends down to the other's belly: the two trunks are in each other there, and that is meant.
        var (sits, bows) = (Sits(body, 2f, 0.1f), Sits(body, 2f, 0.4f, off: new Vector3(0f, 0f, 0.42f), round: MathF.PI, bow: 1.1f));
        var worst = 0f;
        foreach (var (one, two) in new[] { (0.96f, 1.04f), (0.96f, 1.12f), (1.1f, 0.95f) })
        {
            var made = FittedMotion.For([new(sits, body, body, one), new(bows, body, body, two)])!;
            Vector3 Between(Figure a, Figure b, float sizeA, float sizeB, bool put)
            {
                a.At(0.3f, null, put);
                b.At(0.3f, null, put);
                // How high each is comes from how large they are.
                return (b.Place(12) * sizeB - a.Place(9) * sizeA) with { Y = 0f };
            }

            var meant = Between(new Figure(sits, body), new Figure(bows, body), 1f, 1f, false) * (0.5f * (one + two));
            worst = MathF.Max(worst, Vector3.Distance(Between(new Figure(sits, body, made[0]), new Figure(bows, body, made[1]), one, two, true), meant));
        }

        t.Check($"bearing: a head at the other's belly stays there ({worst * 100f:F1} cm off at the most)", worst < 0.02f);
    }
}
