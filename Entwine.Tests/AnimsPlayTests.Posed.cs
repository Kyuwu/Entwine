using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> What a posing tool changes on a body (LivePose, Brio) stays on it while an animation plays there. </summary>
internal static partial class AnimsPlayTests
{
    /// <summary> A body on which a tool turns and shifts bones each frame, between the game's pose and ours, as those tools do. </summary>
    private sealed class PosedStage(ClipBody body) : IDisposable
    {
        public readonly FakeCharacter Fake = AnimsPlayTests.Fake(body);
        public readonly PoseEditor Editor = new(0, 1);
        public readonly AnimPlay Play = new();
        public readonly List<(string Bone, Quaternion Turn, Vector3 Shift)> Tool = [], Later = [];

        /// <summary> The game's pose is only right against the bones above when the tool comes; and the tool is not seen at all. </summary>
        public bool Local, Unseen;
        public float Step;
        private Vector3[] last = [];

        public unsafe void Frame(float dt = 1f / 60f)
        {
            Fake.InModel();
            if (Local)
                Fake.OnlyLocal(3);
            if (!Unseen)
                Editor.SeeEdits(Fake.Skel, false);
            Fake.InModel();
            Put(Tool);
            if (!Unseen)
                Editor.SeeEdits(Fake.Skel, true);
            Put(Later);

            Editor.Begin(Fake.Skel);
            Play.Step(dt, 1f);
            Play.Lay(0, Editor);
            Editor.End();
            var now = Fake.Partials[0].Bones.Select(b => Fake.Now(b.Name, 0).Pos).ToArray();
            Step = last.Length == 0 ? 0f : now.Zip(last, Vector3.Distance).Max();
            last = now;
        }

        public float Run(float seconds)
        {
            var most = 0f;
            for (var s = 0f; s < seconds; s += 1f / 60f)
            {
                Frame();
                most = MathF.Max(most, Step);
            }

            return most;
        }

        /// <summary> As the tools do it: a turn in the bone's own axes and a shift in model space, and all that hangs on the bone goes along. </summary>
        private unsafe void Put(List<(string Bone, Quaternion Turn, Vector3 Shift)> changes)
        {
            foreach (var (name, turn, shift) in changes)
            {
                var hand = new PoseEditor(0, 1);
                hand.Begin(Fake.Skel);
                var bone = hand.Find(name);
                hand.TryGet(bone, out var at);
                hand.MoveSubtree(bone, at.Pos, at.Pos + shift, Quaternion.Normalize(at.Rot * turn * Quaternion.Conjugate(at.Rot)), true, BoneRef.None);
                hand.End();
            }
        }

        public Xform Local0(string name)
        {
            var bone = Fake.Rest(name);
            var (now, on) = (Fake.Now(name, 0), bone.Parent >= 0 ? Fake.Now(Fake.Partials[0].Bones[bone.Parent].Name, 0) : new Xform(Vector3.Zero, Quaternion.Identity, Vector3.One));
            var back = Quaternion.Conjugate(on.Rot);
            return new Xform(Vector3.Transform(now.Pos - on.Pos, back), Quaternion.Normalize(back * now.Rot), now.Scale);
        }

        public void Dispose() => Fake.Dispose();
    }

    private static float Apart(Quaternion a, Quaternion b)
    {
        var way = Quaternion.Conjugate(a) * b;
        return 2f * MathF.Asin(Math.Clamp(new Vector3(way.X, way.Y, way.Z).Length(), 0f, 1f)) * 180f / MathF.PI;
    }

    private static void Posed(T t)
    {
        var body = Person();
        var motion = Sits(body);
        var arm = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(0.3f, 1f, 0.2f)), 0.7f);
        var chest = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.25f);
        var knee = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.3f);
        var up = new Vector3(0f, 0.06f, 0f);

        PosedStage New(bool tool, bool local = false)
        {
            var stage = new PosedStage(body) { Local = local };
            if (tool)
                stage.Tool.AddRange([("n_hara", Quaternion.Identity, up), ("j_sebo_b", chest, Vector3.Zero), ("j_ude_a_l", arm, Vector3.Zero), ("j_asi_b_r", knee, Vector3.Zero)]);
            stage.Play.Start([Fit(motion, body)]);
            return stage;
        }

        // How far each bone of the one is from the other's with the changes on top, over a whole round.
        (float Turn, float At, string Worst) Differ(PosedStage posed, PosedStage plain, bool changed)
        {
            var (turn, at, worst) = (0f, 0f, string.Empty);
            for (var f = 0; f < 130; f++)
            {
                posed.Frame();
                plain.Frame();
                foreach (var name in body.Names)
                {
                    if (name.StartsWith("n_sippo") || name.StartsWith("j_sk_") || name.StartsWith("n_hhiji") || name.StartsWith("n_hte"))
                        continue;
                    var (is_, was) = (posed.Local0(name), plain.Local0(name));
                    var wanted = !changed ? was.Rot : name switch { "j_sebo_b" => was.Rot * chest, "j_ude_a_l" => was.Rot * arm, "j_asi_b_r" => was.Rot * knee, _ => was.Rot };
                    var off = Apart(wanted, is_.Rot);
                    if (off > turn)
                        (turn, worst) = (off, name);
                    at = MathF.Max(at, Vector3.Distance(is_.Pos, was.Pos + (changed && name == "n_hara" ? up : Vector3.Zero)));
                }
            }

            return (turn, at, worst);
        }

        using (PosedStage posed = New(true), plain = New(false))
        {
            posed.Run(1f);
            plain.Run(1f);
            var (turn, at, worst) = Differ(posed, plain, true);
            t.Check($"posed: what a tool turned and shifted stays on the animation, and every other bone moves as without it ({turn:F3} degrees, {worst}; {at * 1000f:F3} mm)", turn < 0.1f && at < 1e-4f);
            t.Check($"posed: the log knows how many and which ({posed.Play.EditsOn(0)})", posed.Play.EditsOn(0) is { Count: 4, Most: "j_ude_a_l", Degrees: > 39f and < 41f } && plain.Play.EditsOn(0).Count == 0);

            // A frame or two in which nothing was seen, and then the tool is gone.
            posed.Unseen = true;
            var leap = posed.Run(0.05f);
            posed.Unseen = false;
            plain.Run(0.05f);
            t.Check($"posed: a frame that did not see the tool changes nothing ({leap * 1000f:F1} mm)", leap < 0.05f);
            posed.Tool.Clear();
            posed.Run(3f);
            plain.Run(3f);
            (turn, at, worst) = Differ(posed, plain, false);
            t.Check($"posed: put back in the tool, the animation is as it was ({turn:F3} degrees, {worst}; {at * 1000f:F3} mm)", turn < 0.1f && at < 1e-4f);
        }

        using (PosedStage posed = New(true, local: true), plain = New(false))
        {
            posed.Run(1f);
            plain.Run(1f);
            var (turn, at, worst) = Differ(posed, plain, true);
            t.Check($"posed: the same where the game's pose was not worked out in model space yet ({turn:F3} degrees, {worst}; {at * 1000f:F3} mm)", turn < 0.1f && at < 1e-4f);
        }

        // The way in and out goes as softly as without a tool.
        using (PosedStage posed = new(body), plain = new(body))
        {
            posed.Tool.AddRange([("j_sebo_b", chest, Vector3.Zero), ("j_ude_a_l", arm, Vector3.Zero)]);
            var (most, usual) = (0f, 0f);
            posed.Run(0.2f);
            plain.Run(0.2f);
            foreach (var stage in new[] { posed, plain })
                stage.Play.Start([Fit(motion, body)]);
            (most, usual) = (posed.Run(1f), plain.Run(1f));
            foreach (var stage in new[] { posed, plain })
                stage.Play.Stop();
            (most, usual) = (MathF.Max(most, posed.Run(1f)), MathF.Max(usual, plain.Run(1f)));
            t.Check($"posed: the way into it and back goes in steps no larger than without a tool ({most * 1000f:F0} and {usual * 1000f:F0} mm)", most < usual * 1.4f + 0.005f);
            t.Check($"posed: and ends at the pose the tool has", Apart(posed.Local0("j_ude_a_l").Rot, body.Rest[body.IndexOf("j_ude_a_l")].Rotation * arm) < 0.1f);
        }

        // Customize+ comes after the tools: a longer thigh counts once, as it always did.
        using (PosedStage both = New(false), without = New(false))
        {
            foreach (var stage in new[] { both, without })
                stage.Later.Add(("j_asi_a_l", Quaternion.Identity, new Vector3(0f, -0.012f, 0f)));
            without.Unseen = true;
            both.Run(1f);
            without.Run(1f);
            var (turn, at, worst) = Differ(both, without, false);
            t.Check($"posed: what Customize+ makes of a body is not taken for a tool's ({at * 1000f:F3} mm, {both.Play.EditsOn(0).Count} bones)", turn < 0.01f && at < 1e-5f && both.Play.EditsOn(0).Count == 0);
        }
    }
}
