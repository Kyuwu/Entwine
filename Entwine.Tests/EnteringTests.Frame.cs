using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// Seen in the game: the log said the opening went 4 cm out a side and the body reacted, yet neither showed while the
/// bulge did. These run the engine's whole frame on a body laid out as the user's (Rue+ on a skeleton with
/// nofflebones: the opening's side bones hang on the hips with bones of their own on them, turned as that skeleton has
/// them, its own plug, arms and hands), still and thrusting, and read the pose as the game would draw it: after
/// everything the engine wrote in the frame. What was asked has to be what is held.
/// </summary>
internal static partial class EnteringTests
{
    /// <summary> The crotch of the user's skeleton (nofflebones + YAS for c0801), in model space, against its iv_omanko. </summary>
    private static readonly (string Name, string Parent, Vector3 Off, Quaternion Rot)[] RueCrotch =
    [
        ("iv_inshin_l", "j_kosi", new Vector3(0.0062f, -0.0043f, 0.0049f), new Quaternion(-0.403f, 0.581f, 0.403f, -0.581f)),
        ("iv_inshin_r", "j_kosi", new Vector3(-0.0066f, -0.0043f, 0.0049f), new Quaternion(-0.581f, 0.403f, -0.581f, 0.403f)),
        ("iv_kuritto", "j_kosi", new Vector3(-0.0002f, -0.0046f, 0.0334f), new Quaternion(-0.280f, 0.649f, 0.280f, -0.649f)),
        ("iv_koumon", "j_kosi", new Vector3(0.0009f, 0.0065f, -0.0207f), new Quaternion(-0.665f, 0.240f, 0.665f, -0.240f)),
        ("iv_koumon_l", "j_kosi", new Vector3(0.0009f, 0.0065f, -0.0207f), new Quaternion(-0.510f, 0.503f, -0.336f, 0.611f)),
        ("iv_koumon_r", "j_kosi", new Vector3(0.0009f, 0.0065f, -0.0207f), new Quaternion(-0.336f, 0.633f, -0.509f, 0.477f)),
        ("nf_labia_inner_l", "iv_inshin_l", new Vector3(0.0044f, -0.0211f, 0.0111f), new Quaternion(-0.403f, 0.581f, 0.403f, -0.581f)),
        ("nf_labia_outer_l", "iv_inshin_l", new Vector3(0.0057f, -0.0179f, 0.0586f), new Quaternion(-0.482f, 0.517f, 0.482f, -0.517f)),
        ("nf_labia_inner_r", "iv_inshin_r", new Vector3(-0.0048f, -0.0211f, 0.0111f), new Quaternion(-0.581f, 0.403f, -0.581f, 0.403f)),
        ("nf_labia_outer_r", "iv_inshin_r", new Vector3(-0.0061f, -0.0179f, 0.0586f), new Quaternion(-0.517f, 0.482f, -0.517f, 0.482f)),
    ];

    /// <summary>
    /// The user's body as far as being entered goes: <see cref="Body"/>'s spine, legs, belly and face, the crotch as in
    /// <see cref="RueCrotch"/>, a plug of its own pointing forward, arms with hands, and the face's brows, lids and lips.
    /// </summary>
    private static FakeCharacter RueBody(Vector3 position, float yaw)
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.90f, 0)
            .Add("j_kosi", 1, 0, 0.90f, 0)
            .Add("j_sebo_a", 1, 0, 1.00f, 0);
        main.Add("j_sebo_b", main.IndexOf("j_sebo_a"), 0, 1.12f, 0);
        main.Add("j_sebo_c", main.IndexOf("j_sebo_b"), 0, 1.24f, 0);
        main.Add("j_kubi", main.IndexOf("j_sebo_c"), 0, 1.30f, 0);
        main.Add("j_kao", main.IndexOf("j_kubi"), 0, 1.40f, 0);
        var hips = main.IndexOf("j_kosi");
        var socket = new Vector3(0, 0.80f, 0.03f);
        main.Add("iv_omanko", hips, socket.X, socket.Y, socket.Z);
        main.Bones[^1].Rot = new Quaternion(-0.393f, 0.588f, 0.393f, -0.588f);
        foreach (var (name, parent, off, rot) in RueCrotch)
        {
            var at = socket + off;
            main.Add(name, main.IndexOf(parent), at.X, at.Y, at.Z);
            main.Bones[^1].Rot = Quaternion.Normalize(rot);
        }

        main.Add("j_mune_l", main.IndexOf("j_sebo_b"), 0.07f, 1.20f, 0.08f);
        main.Add("j_mune_r", main.IndexOf("j_sebo_b"), -0.07f, 1.20f, 0.08f);
        main.Add("ya_fukubu_phys", hips, 0, 0.90f, 0f);
        main.Add("iv_fukubu_phys", main.IndexOf("j_sebo_a"), 0, 0.96f, 0.02f);
        main.Add("iv_fukubu_phys_l", main.IndexOf("j_sebo_a"), 0.04f, 0.96f, 0.02f);
        main.Add("iv_fukubu_phys_r", main.IndexOf("j_sebo_a"), -0.04f, 0.96f, 0.02f);
        main.Add("iv_ochinko_a", hips, 0, 0.83f, 0.07f);
        for (var i = 1; i < 6; i++)
            main.Add($"iv_ochinko_{(char)('a' + i)}", main.Bones.Count - 1, 0, 0.83f - 0.02f * i, 0.07f + 0.01f * i);
        Legs(main, plain: false);
        FakeCharacter.AddArms(main, "j_sebo_c");
        var face = new FakePartial { ConnectedParent = (short)main.IndexOf("j_kao"), ConnectedBone = 0 }
            .Add("j_kao", -1, 0, 1.40f, 0).Add("j_f_face", 0, 0, 1.45f, 0.0f)
            .Add("j_f_ago", 1, 0, 1.43f, 0.02f)
            .Add("j_f_bero_01", 2, 0, 1.42f, 0.070f)
            .Add("j_f_bero_02", 3, 0, 1.42f, 0.085f)
            .Add("j_f_bero_03", 4, 0, 1.42f, 0.100f)
            .Add("j_f_hoho_l", 1, 0.045f, 1.44f, 0.07f)
            .Add("j_f_hoho_r", 1, -0.045f, 1.44f, 0.07f);
        foreach (var (side, sign) in new[] { ("l", 1f), ("r", -1f) })
        {
            face.Add($"j_f_mayu_{side}", 1, sign * 0.035f, 1.52f, 0.085f);
            face.Add($"j_f_mmayu_{side}", 1, sign * 0.012f, 1.515f, 0.09f);
            face.Add($"j_f_eye_{side}", 1, sign * 0.03f, 1.49f, 0.075f);
            face.Add($"j_f_mab_{side}", 1, sign * 0.03f, 1.49f, 0.08f);
            face.Add($"j_f_mabup_01_{side}", face.Bones.Count - 1, sign * 0.03f, 1.497f, 0.085f);
            face.Add($"j_f_mabdn_01_{side}", face.IndexOf($"j_f_mab_{side}"), sign * 0.03f, 1.483f, 0.084f);
            face.Add($"j_f_ulip_01_{side}", 1, sign * 0.008f, 1.425f, 0.095f);
            face.Add($"j_f_uslip_{side}", 1, sign * 0.022f, 1.42f, 0.088f);
            face.Add($"j_f_dlip_01_{side}", 2, sign * 0.008f, 1.41f, 0.093f);
            face.Add($"j_f_dslip_{side}", 1, sign * 0.022f, 1.414f, 0.086f);
        }

        return new FakeCharacter(position, yaw, 1f, main, face);
    }

    /// <summary> What one run of frames showed: what was asked and what the final pose held, at the most and on average, and how big the reaction was. </summary>
    private sealed class FrameWatch
    {
        public float AskedOut, HeldOut, PoseOut, ChildOut, AskedBack, HeldBack, PoseBack, AskedHead, HeldHead, AskedToes, HeldToes, Level;
        public float WorstOutShare = float.MaxValue, WorstBackShare = float.MaxValue, WorstCheck;
        public int Frames, OpenFrames, ReactFrames, Checks;
        private float lastChecked = -100f;

        public void Sample(FakeCharacter body, Member member)
        {
            Frames++;
            var e = member.Sockets[0].Enter;
            var react = member.React;
            Level += react.Level;
            if (e.AskedOut > 1e-4f)
            {
                // Measured on the pose itself, as the game would draw it: how far each side is out along the way across.
                var across = e.AskedAcross;
                var pose = 0.5f * (Vector3.Dot(body.Now("iv_inshin_l").Pos - body.Now("iv_inshin_r").Pos, across)
                                   - Vector3.Dot(body.Rest("iv_inshin_l").Pos - body.Rest("iv_inshin_r").Pos, across));
                var child = 0.5f * (Vector3.Dot(body.Now("nf_labia_inner_l").Pos - body.Now("nf_labia_inner_r").Pos, across)
                                    - Vector3.Dot(body.Rest("nf_labia_inner_l").Pos - body.Rest("nf_labia_inner_r").Pos, across));
                OpenFrames++;
                AskedOut += e.AskedOut;
                HeldOut += e.HeldOut;
                PoseOut += pose;
                ChildOut += child;
                WorstOutShare = MathF.Min(WorstOutShare, pose / e.AskedOut);

                // The check runs once a second: on its frames it says what the pose holds.
                if (e.CheckedAt != lastChecked)
                {
                    lastChecked = e.CheckedAt;
                    Checks++;
                    WorstCheck = MathF.Max(WorstCheck, MathF.Abs(e.HeldOut - pose));
                }
            }

            if (react.AskedBack > 0.05f)
            {
                var spine = Quaternion.Conjugate(body.Now("j_sebo_a").Rot) * body.Now("j_sebo_b").Rot;
                var rest = Quaternion.Conjugate(body.Rest("j_sebo_a").Rot) * body.Rest("j_sebo_b").Rot;
                var pose = 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(spine, rest)), 0f, 1f)) * 180f / MathF.PI;
                ReactFrames++;
                AskedBack += react.AskedBack;
                HeldBack += react.HeldBack;
                PoseBack += pose;
                AskedHead += react.AskedHead;
                HeldHead += react.HeldHead;
                AskedToes += react.AskedToes;
                HeldToes += react.HeldToes;
                WorstBackShare = MathF.Min(WorstBackShare, pose / react.AskedBack);
            }
        }

        public string Say()
        {
            float O(float v) => OpenFrames > 0 ? v / OpenFrames * 100f : 0f;
            float R(float v) => ReactFrames > 0 ? v / ReactFrames : 0f;
            return $"opening asked {O(AskedOut):F2} cm a side, the pose holds {O(PoseOut):F2} (the check says {O(HeldOut):F2}), a bone on a side bone {O(ChildOut):F2}, worst frame {WorstOutShare * 100f:F0} %; "
                   + $"reaction {Level / Math.Max(Frames, 1):F2}: back asked {R(AskedBack):F1} degrees, the pose holds {R(PoseBack):F1} (check {R(HeldBack):F1}), head {R(AskedHead):F1}/{R(HeldHead):F1}, toes {R(AskedToes):F1}/{R(HeldToes):F1}";
        }
    }

    /// <summary> Runs the user's body with the plug in: held still at a depth, or thrusting between two. Hands and everything on. </summary>
    private static (FrameWatch Watch, World World, Member Body) RunRue(float near, float far, float period, float seconds, Action<Member>? setUp = null, Func<int, bool>? emoting = null)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = RueBody(At(0.30f), 180f);
        var world = new World { Reactions = true, HandsEnabled = true };
        world.Add(plugBody, "Chocowo");
        var b = world.Add(body, "Chocola");
        setUp?.Invoke(b);
        Glide(world, body, At, 0.30f, far, 1.5f);
        world.Run(120);
        var watch = new FrameWatch();
        var frames = (int)(seconds * 60f);
        for (var k = 0; k < frames; k++)
        {
            var d = period <= 0f ? near : near + (far - near) * 0.5f * (1f + MathF.Cos(2f * MathF.PI * k / (period * 60f)));
            body.Place(At(d), 180f, 1f);
            b.Emoting = emoting?.Invoke(k) ?? false;
            world.Frame();
            watch.Sample(body, b);
        }

        return (watch, world, b);
    }

    /// <summary> Where the minute of thrusting's log lines go, for "frame". </summary>
    private static Action<string>? Log;

    /// <summary> Prints what a still and a thrusting run show: "Entwine.Tests.exe frame". </summary>
    public static void ProbeFrame()
    {
        var still = RunRue(0.03f, 0.03f, 0f, 4f);
        Console.WriteLine($"still, deep in:       {still.Watch.Say()}");
        var shallow = RunRue(0.08f, 0.08f, 0f, 4f);
        Console.WriteLine($"still, a little in:   {shallow.Watch.Say()}");
        var thrust = RunRue(0.02f, 0.09f, 1.6f, 6f);
        Console.WriteLine($"thrusting:            {thrust.Watch.Say()}");
        foreach (var note in thrust.World.Notes.Where(n => n.Contains("asked", StringComparison.Ordinal)).Take(6))
            Console.WriteLine($"   log: {note}");
        Console.WriteLine("a minute of going in and out, the log:");
        Log = Console.WriteLine;
        var t = new T();
        RunFrame(t);
        Log = null;
        Console.WriteLine($"{t.Passed} passed, {t.Failed} failed");
    }

    private static void RunFrame(T t)
    {
        var still = RunRue(0.03f, 0.03f, 0f, 4f);
        var thrust = RunRue(0.02f, 0.09f, 1.6f, 6f);
        foreach (var (name, run) in new[] { ("still", still), ("thrusting", thrust) })
        {
            var w = run.Watch;
            t.Check($"whole frame, {name}: the pose holds the opening that was asked ({w.Say()})",
                w.OpenFrames > 100 && w.WorstOutShare > 0.97f && w.Checks >= 3 && w.WorstCheck < 1e-4f);
            t.Check($"whole frame, {name}: what hangs on the side bones goes with them ({w.ChildOut / Math.Max(w.OpenFrames, 1) * 100f:F2} cm a side)", MathF.Abs(w.ChildOut - w.PoseOut) < 1e-4f * w.OpenFrames);
            t.Check($"whole frame, {name}: and the reaction that was asked", w.ReactFrames > 100 && w.WorstBackShare > 0.97f);
        }

        // Seen in the game: going in and out for minutes, the log said how far the belly was out every few seconds.
        var minute = RunRue(0.01f, 0.10f, 5f, 60f);
        int Lines(string text) => minute.World.Notes.Count(n => n.Contains(text, StringComparison.Ordinal));
        var amounts = Lines("belly out") + Lines("goes out and in") + Lines("cm across at its edge") + Lines("opens and closes");
        var asked = Lines("the opening asked") + Lines("reacts: back asked");
        t.Check($"log: a minute of going in and out says how far it opens and bulges a few times, not every few seconds ({amounts} lines, {Lines("goes out and in") + Lines("opens and closes")} of them a range; {asked} of what the bones hold)",
            amounts <= 6 && asked <= 10);
        foreach (var note in minute.World.Notes.Where(n => n.Contains("belly", StringComparison.Ordinal) || n.Contains("across", StringComparison.Ordinal) || n.Contains("asked", StringComparison.Ordinal)))
            Log?.Invoke($"   {note}");
    }
}
