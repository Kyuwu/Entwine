using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Tests;

/// <summary>
/// Intimate mode on the made-up skeletons, for looking at: "intimate [part]" prints what the climax and the bodies do,
/// in numbers. Parts: timeline, pump (the swelling bone by bone and each pulse on both bodies), rock, step, structs,
/// "plugskin FILE.mdl" for how much of a real model's skin the plug's bones carry, and "chart FOLDER" for the two
/// pictures (EnteringTests.ClimaxChart.cs). "intimate checks" runs the checks of all this (EnteringTests.Climax.cs).
/// Here too: the two bodies and the couple those checks run on.
/// </summary>
internal static partial class EnteringTests
{
    private static string F(float value, string format = "F2") => value.ToString(format, CultureInfo.InvariantCulture);

    public static void ProbeIntimateMode(string[] args)
    {
        var at = Array.IndexOf(args, "intimate");
        var part = at + 1 < args.Length ? args[at + 1] : "all";
        if (part == "checks")
        {
            // The checks of the climax on bodies by themselves: "intimate checks", and "all" to list what passes.
            var only = new T { ShowPasses = args.Contains("all") };
            RunClimax(only);
            Console.WriteLine($"{only.Passed} passed, {only.Failed} failed");
            Environment.ExitCode = only.Failed == 0 ? 0 : 1;
            return;
        }

        if (part is "all" or "timeline")
            ProbeTimeline();
        if (part is "all" or "pump")
            ProbePump();
        if (part is "all" or "rock")
            ProbeRock();
        if (part is "all" or "step")
            ProbeLoopStep();
        if (part is "all" or "structs")
            ProbeStructs();
        if (part == "chart" && at + 2 < args.Length)
            WriteClimaxCharts(args[at + 2]);
        if (part == "plugskin" && at + 2 < args.Length)
            ProbePlugSkin(args[at + 2]);
    }

    // ---- the timeline, as numbers ----

    private static void ProbeTimeline()
    {
        Console.WriteLine("== timeline ==");
        Console.WriteLine($"paces: {string.Join(", ", IntimatePace.Speeds.Select((s, i) => $"{i + 1} {IntimatePace.Labels[i]} x{F(s)}"))}; begins at {IntimatePace.Start + 1}; one step eases over {F(IntimatePace.EaseFor, "F1")} s");
        Console.WriteLine($"build-up {F(Climax.BuildFor, "F1")} s (speed there after {F(Climax.BuildRamp, "F1")} s), from each pace to: {string.Join(", ", IntimatePace.Speeds.Select(s => $"x{F(s)} -> x{F(Climax.Peak(s))}"))}");
        Console.WriteLine($"climax {F(Climax.ClimaxFor)} s at x{F(Climax.HoldSpeed)}: {Climax.Pulses} pulses at {string.Join(", ", Climax.PulseAt.Select(t => F(t)))} s, strengths {string.Join(", ", Climax.PulseStrengths.Select(s => F(s)))}");
        Console.WriteLine($"one pulse {F(Climax.PulseFor)} s; the swelling is at the tip after {F(Climax.TipAt, "F3")} s (where a sound and an effect would go); gaps {string.Join(", ", Climax.PulseAt.Zip(Climax.PulseAt.Skip(1), (a, b) => F(b - a)))} s");
        Console.WriteLine($"afterwards x{F(Climax.AfterSpeed)}; \"Again\" after {F(Climax.AgainAfter, "F1")} s; from the press: build-up at {F(Climax.Lead, "F1")} s, first pulse at {F(Climax.Lead + Climax.BuildFor + Climax.PulseAt[0])} s, afterwards at {F(Climax.Lead + Climax.BuildFor + Climax.ClimaxFor)} s, \"Again\" at {F(Climax.Lead + Climax.BuildFor + Climax.ClimaxFor + Climax.AgainAfter)} s");
        Console.WriteLine("  t      phase    speed  level  pulse  beat   face   toy");
        foreach (var t in new[] { 0f, 1.5f, 3f, 4.5f, 5.99f, 6.0f, 6.25f, 6.5f, 6.6f, 6.75f, 7.0f, 7.25f, 7.4f, 8.2f, 9.2f, 10.3f, 11.6f, 12.3f, 12.99f, 13.1f, 14f, 15f, 17f, 19f, 23f })
        {
            var now = Climax.At(t, 1f);
            Console.WriteLine($"  {F(t),5}  {now.Phase,-7}  {F(now.Speed)}   {F(now.Level)}   {(now.Pulse >= 0 ? (now.Pulse + 1).ToString() : "-"),3}    {F(now.Body)}   {F(now.Face)}   {F(now.Toy)}");
        }

        Console.WriteLine($"breath after, degrees of chest rise at its top: {string.Join(", ", new[] { 1f, 3f, 6f, 10f, 15f, 20f, 25f }.Select(a => $"{a:F0} s {F(Climax.BreathTurn * DeformMath.SmoothStep(0f, 0.6f, a) * MathF.Exp(-a / Climax.BreathFades) * (1f - DeformMath.SmoothStep(22f, 30f, a)))}"))}");
        Console.WriteLine();
    }

    // ---- two bodies ----

    /// <summary> <see cref="PlugBody"/> with the face of <see cref="RueBody"/>, so the body whose plug is in has a face to make; and with arms, for holding hands. </summary>
    private static FakeCharacter PlugBodyWithFace(Vector3 position, float yaw, bool arms = false)
    {
        var main = new FakePartial()
            .Add("n_root", -1, 0, 0, 0)
            .Add("n_hara", 0, 0, 0.90f, 0)
            .Add("j_kosi", 1, 0, 0.90f, 0)
            .Add("j_sebo_a", 1, 0, 1.00f, 0);
        main.Add("j_sebo_b", main.IndexOf("j_sebo_a"), 0, 1.12f, 0);
        main.Add("j_kubi", main.IndexOf("j_sebo_b"), 0, 1.30f, 0);
        main.Add("j_kao", main.IndexOf("j_kubi"), 0, 1.40f, 0);
        var hips = main.IndexOf("j_kosi");
        main.Add("iv_ochinko_a", hips, 0, 0.85f, 0.050f);
        for (var i = 1; i < 6; i++)
            main.Add($"iv_ochinko_{(char)('a' + i)}", main.Bones.Count - 1, 0, 0.85f, 0.050f + 0.025f * i);
        main.Add("iv_kougan_l", main.IndexOf("iv_ochinko_a"), 0.015f, 0.82f, 0.055f);
        main.Add("iv_kougan_r", main.IndexOf("iv_ochinko_a"), -0.015f, 0.82f, 0.055f);
        main.Add("j_mune_l", main.IndexOf("j_sebo_b"), 0.07f, 1.20f, 0.08f);
        main.Add("j_mune_r", main.IndexOf("j_sebo_b"), -0.07f, 1.20f, 0.08f);
        Legs(main, plain: false);
        if (arms)
            FakeCharacter.AddArms(main, "j_sebo_b");
        var face = new FakePartial { ConnectedParent = (short)main.IndexOf("j_kao"), ConnectedBone = 0 }
            .Add("j_kao", -1, 0, 1.40f, 0).Add("j_f_face", 0, 0, 1.45f, 0.0f)
            .Add("j_f_ago", 1, 0, 1.43f, 0.02f)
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
            face.Add($"j_f_dslip_{side}", 1, sign * 0.022f, 1.414f, 0.086f);
        }

        return new FakeCharacter(position, yaw, 1f, main, face);
    }

    /// <summary>
    /// Aria, whose plug it is, and Brio, whom it is in, with intimate mode run as the plugin runs it: each frame the
    /// state is stepped with what the bridge makes of what the engine saw the frame before, and the bridge hands the
    /// bodies what they are to show. Brio is the user's own body unless <c>ownGives</c>.
    /// </summary>
    private sealed class Couple : IDisposable
    {
        public readonly World World = new() { Reactions = true };
        public readonly FakeCharacter Giver, Taker;
        public readonly Member A, B, Own, Other;
        public readonly IntimateState State = new();
        public double Seconds;
        public bool Allowed = true, Loop;

        /// <summary> How far the socket is in front of the plug's base, by the time, in metres; null: where it was put last. </summary>
        public Func<float, float>? Distance;

        /// <summary> Where the body entered stands for a distance: <see cref="At"/> for its front socket. </summary>
        public Func<float, Vector3> Where = At;

        public long Micros => (long)Math.Round(Seconds * 1_000_000.0);

        public Couple(bool ownGives = false, bool tremble = true, FakeCharacter? giver = null, FakeCharacter? taker = null, bool hands = false)
        {
            World.HandsEnabled = hands;
            Giver = giver ?? PlugBodyWithFace(Vector3.Zero, 0f);
            Taker = taker ?? RueBody(At(0.30f), 180f);
            A = World.Add(Giver, "Aria");
            B = World.Add(Taker, "Brio");
            (Own, Other) = ownGives ? (A, B) : (B, A);
            Own.IsLocal = true;
            B.Setup.Expression = "bliss";
            B.Setup.Excited = tremble;
            A.Setup.Expression = "bite";
        }

        private bool Drawn(Member member) => !World.Away.Contains(World.Characters[World.Members.IndexOf(member)]);

        public void Frame(float dt)
        {
            var link = LinkEngine.IntimateLinkOf(Own);
            State.Step(IntimateBridge.See(State, Own, link, Drawn, _ => Loop, Allowed), link.Gives, Micros, dt);
            IntimateBridge.Bodies(State, World.Members, Own);
            if (Distance != null)
                Taker.Place(Where(Distance((float)Seconds)), 180f, 1f);
            World.Frame(dt);
            Seconds += dt;
        }

        public void Run(float seconds, float dt, Action? each = null)
        {
            var frames = (int)MathF.Round(seconds / dt);
            for (var k = 0; k < frames; k++)
            {
                Frame(dt);
                each?.Invoke();
            }
        }

        /// <summary> Goes on until something is so, for at most this long; false when it never was. </summary>
        public bool Until(Func<bool> so, float dt, float most = 40f, Action? each = null)
        {
            var frames = (int)MathF.Round(most / dt);
            for (var k = 0; k < frames; k++)
            {
                Frame(dt);
                each?.Invoke();
                if (so())
                    return true;
            }

            return false;
        }

        /// <summary> The socket glides to a distance in front of the plug's base, gently, and stays. </summary>
        public void GlideTo(float from, float to, float seconds, float dt, Action? each = null)
        {
            var began = (float)Seconds;
            Distance = t => from + (to - from) * DeformMath.SmoothStep(0f, 1f, (t - began) / seconds);
            Run(seconds, dt, each);
            Distance = _ => to;
        }

        /// <summary> In, and intimate mode on: the plug glides well in and both hold still for a moment. </summary>
        public Couple Begin(float dt, float to = 0.04f)
        {
            GlideTo(0.30f, to, 1.5f, dt);
            Run(2f, dt);
            return this;
        }

        /// <summary> Presses a button as the user does: at the frame's own moment, or this many microseconds before it, between two frames. </summary>
        public bool Press(IntimateButton button, long earlier = 0) => State.Press(button, Micros - earlier);

        /// <summary> How much wider than the animation has it a chain bone of the plug is, across the chain: 1 for no wider. </summary>
        public float Girth(int bone) => Wide(bone).Across;

        /// <summary> A chain bone's scale against the animation's: across the chain (the mean of the two), and along it. </summary>
        public (float Across, float Along) Wide(int bone)
        {
            var name = $"iv_ochinko_{(char)('a' + bone)}";
            var now = Giver.Now(name);
            var next = bone < 5 ? Giver.Now($"iv_ochinko_{(char)('a' + bone + 1)}").Pos - now.Pos : now.Pos - Giver.Now($"iv_ochinko_{(char)('a' + bone - 1)}").Pos;
            var along = DeformMath.DominantAxis(Vector3.Transform(Vector3.Normalize(next), Quaternion.Conjugate(now.Rot)));
            var rest = Giver.Rest(name).Scale;
            float Of(int axis) => axis == 0 ? now.Scale.X / rest.X : axis == 1 ? now.Scale.Y / rest.Y : now.Scale.Z / rest.Z;
            return (0.5f * (Of((along + 1) % 3) + Of((along + 2) % 3)), Of(along));
        }

        /// <summary> How long the plug is along its bones as they are now, in metres. </summary>
        public float PlugLength()
        {
            var length = 0f;
            for (var i = 0; i < 5; i++)
                length += Vector3.Distance(Giver.Now($"iv_ochinko_{(char)('a' + i)}").Pos, Giver.Now($"iv_ochinko_{(char)('a' + i + 1)}").Pos);
            return length;
        }

        /// <summary> How far the hips of the body whose plug it is are pushed toward the other, in millimetres. </summary>
        public float Hips() => Vector3.Dot(SceneKit.Off(Giver, "j_kosi"), Vector3.UnitZ) * 1000f;

        /// <summary> How much wider the front opening of the body entered is at its edge, in millimetres. </summary>
        public float Opening() => Spread(Taker, "iv_inshin_l", "iv_inshin_r") * LinkEngine.SideEdgeCarry * 1000f;

        /// <summary> How far the belly's skin of the body entered is out, in millimetres. </summary>
        public float Belly() => Vector3.Dot(Taker.Now("iv_fukubu_phys").Pos - Taker.Rest("iv_fukubu_phys").Pos, Vector3.UnitZ) * LinkEngine.BellyCarry * 1000f;

        public void Dispose()
        {
            Giver.Dispose();
            Taker.Dispose();
        }
    }

    // ---- what the bodies do, pulse by pulse ----

    private static void ProbePump()
    {
        Console.WriteLine("== pump (60 fps; Aria's six-bone plug 15 cm long, about 11 cm of it in Brio, both holding still) ==");
        const float dt = 1f / 60f;
        using var c = new Couple();
        c.GlideTo(0.30f, 0.04f, 1.5f, dt);
        c.Run(2f, dt);
        var link = LinkEngine.IntimateLinkOf(c.B);
        Console.WriteLine($"intimate mode on: {c.State.Active} after {F(c.State.Watch.For)} s of it, with {(c.State.Partner as Member)?.Label}; Brio gives: {c.State.Gives}; in {F(link.Depth * 100f, "F1")} cm ({F(link.Share * 100f, "F0")} % of the plug)");

        // As it is before the climax: what everything is measured against.
        var e = c.B.Sockets[0].Enter;
        float OpenNow() => Spread(c.Taker, "iv_inshin_l", "iv_inshin_r") * LinkEngine.SideEdgeCarry * 1000f;
        float Belly() => Vector3.Dot(c.Taker.Now("iv_fukubu_phys").Pos - c.Taker.Rest("iv_fukubu_phys").Pos, Vector3.UnitZ) * 1000f;
        float Hips() => SceneKit.Off(c.Giver, "j_kosi").Length() * 1000f;
        var before = (Spread: OpenNow(), Belly: Belly(), Bulge: e.Bulge, Arch: Turned(c.Taker, "j_sebo_b"), Head: Turned(c.Taker, "j_kubi"), Toes: Turned(c.Taker, "j_asi_e_l"), Depth: c.A.Plugs[0].Depth,
            Lid: -FaceMoved(c.Taker, "j_f_mabup_01_l").Y * 1000f, Jaw: TurnedAgainst(c.Taker, "j_f_ago", "j_f_face", 1), Excite: c.B.React.Excite);
        Console.WriteLine($"before: opening {F(before.Spread, "F1")} mm wider at its edge, belly bone {F(before.Belly, "F1")} mm forward (bulge {F(before.Bulge)}), back {F(before.Arch, "F1")} deg, head {F(before.Head, "F1")} deg, toes {F(before.Toes, "F1")} deg, "
                          + $"Brio's lids {F(before.Lid, "F1")} mm down and jaw {F(before.Jaw, "F1")} deg (Blissful), trembling {F(before.Excite)}");

        c.State.Press(IntimateButton.Climax, c.Micros);
        var pressed = c.Seconds;

        // The build-up.
        c.Run(Climax.Lead + Climax.BuildFor - 0.02f, dt);
        Console.WriteLine($"end of build-up ({F((float)(c.Seconds - pressed))} s after the press): speed x{F(c.State.Speed)}, plug {F((c.Girth(2) - 1f) * 100f, "F1")} % thicker, back {F(Turned(c.Taker, "j_sebo_b"), "F1")} deg, "
                          + $"Brio's lids {F(-FaceMoved(c.Taker, "j_f_mabup_01_l").Y * 1000f, "F1")} mm down, eyes {F(TurnedAgainst(c.Taker, "j_f_eye_l", "j_f_face", 1), "F1")} deg up, jaw {F(TurnedAgainst(c.Taker, "j_f_ago", "j_f_face", 1), "F1")} deg; "
                          + $"Aria's lids {F(-FaceMoved(c.Giver, "j_f_mabup_01_l").Y * 1000f, "F1")} mm down, jaw {F(TurnedAgainst(c.Giver, "j_f_ago", "j_f_face", 1), "F1")} deg; trembling {F(c.B.React.Excite)}");

        // The pulses: the swelling bone by bone through the first, and each pulse's most.
        var rows = new List<string>();
        var peaks = new Dictionary<int, (float[] Girth, float Hips, float Depth, float Spread, float Belly, float Bulge, float Arch, float Shiver, float Lid, float Eye, float Jaw, float GiverLid, float GiverJaw, float Fill)>();
        var soundAt = new List<float>();
        var lastTau = -1f;
        c.Run(Climax.ClimaxFor + 0.04f, dt, () =>
        {
            var now = c.State.Now.Climax;
            if (now.Pulse < 0)
                return;

            if (!peaks.TryGetValue(now.Pulse, out var p))
                p = (new float[6], 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f);
            for (var i = 0; i < 6; i++)
                p.Girth[i] = MathF.Max(p.Girth[i], c.Girth(i));
            p.Hips = MathF.Max(p.Hips, Hips());
            p.Depth = MathF.Max(p.Depth, c.A.Plugs[0].Depth);
            p.Spread = MathF.Max(p.Spread, OpenNow());
            p.Belly = MathF.Max(p.Belly, Belly());
            p.Bulge = MathF.Max(p.Bulge, e.Bulge);
            p.Arch = MathF.Max(p.Arch, Turned(c.Taker, "j_sebo_b"));
            p.Shiver = MathF.Max(p.Shiver, c.B.React.Shiver);
            p.Lid = MathF.Max(p.Lid, -FaceMoved(c.Taker, "j_f_mabup_01_l").Y * 1000f);
            p.Eye = MathF.Max(p.Eye, TurnedAgainst(c.Taker, "j_f_eye_l", "j_f_face", 1));
            p.Jaw = MathF.Max(p.Jaw, TurnedAgainst(c.Taker, "j_f_ago", "j_f_face", 1));
            p.GiverLid = MathF.Max(p.GiverLid, -FaceMoved(c.Giver, "j_f_mabup_01_l").Y * 1000f);
            p.GiverJaw = MathF.Max(p.GiverJaw, TurnedAgainst(c.Giver, "j_f_ago", "j_f_face", 1));
            p.Fill = e.Fill;
            peaks[now.Pulse] = p;

            // The frame just played was stepped a frame's time before where the clock is now.
            if (lastTau < Climax.TipAt && now.PulseTau >= Climax.TipAt)
                soundAt.Add((float)(c.Seconds - pressed) - dt);
            lastTau = now.PulseTau;

            if (now.Pulse == 0 && (int)MathF.Round(now.PulseTau * 60f) % 3 == 0)
                rows.Add($"  {F(now.PulseTau)}   {string.Join("  ", Enumerable.Range(0, 6).Select(i => F(c.Girth(i), "F3")))}   {F(Hips(), "F1"),5}   {F(OpenNow(), "F1"),5}   {F(e.Bulge)}");
        });

        Console.WriteLine("first pulse, every 0.05 s: how much wider each bone is (base a ... tip f), hips pushed in (mm), opening wider at its edge (mm), bulge");
        Console.WriteLine("  tau    a      b      c      d      e      f      hips    open   bulge");
        foreach (var row in rows)
            Console.WriteLine(row);

        Console.WriteLine("each pulse at its most:");
        foreach (var (k, p) in peaks.OrderBy(kv => kv.Key))
        {
            Console.WriteLine($"  {k + 1}: plug +{string.Join("/", p.Girth.Select(g => F((g - 1f) * 100f, "F0")))} % (a..f), hips {F(p.Hips, "F1")} mm in, depth {F(p.Depth * 100f, "F1")} cm (before {F(before.Depth * 100f, "F1")}), "
                              + $"opening {F(p.Spread, "F1")} mm (before {F(before.Spread, "F1")}), belly bone {F(p.Belly, "F0")} mm = skin {F(p.Belly * LinkEngine.BellyCarry, "F1")} mm (before {F(before.Belly * LinkEngine.BellyCarry, "F1")}), bulge {F(p.Bulge)} with fill {F(p.Fill)}, "
                              + $"back {F(p.Arch, "F1")} deg, shiver x{F(p.Shiver, "F1")}");
        }

        var first = peaks[0];
        Console.WriteLine($"faces at the first pulse: Brio lids {F(first.Lid, "F1")} mm down, eyes {F(first.Eye, "F1")} deg up, jaw {F(first.Jaw, "F1")} deg; Aria lids {F(first.GiverLid, "F1")} mm down, jaw {F(first.GiverJaw, "F1")} deg");
        Console.WriteLine($"the swelling at the tip, seconds after the press (the first frame at 60 fps): {string.Join(", ", soundAt.Select(s => F(s)))}; to the millisecond: {string.Join(", ", Climax.PulseAt.Select(p => F(Climax.Lead + Climax.BuildFor + p + Climax.TipAt, "F3")))}");

        // Afterwards.
        var afterBegan = pressed + Climax.Lead + Climax.BuildFor + Climax.ClimaxFor;
        foreach (var wait in new[] { 1f, 3f, 5f, 10f, 20f })
        {
            // The breath's own rise and fall around that moment: the most and the least the back is turned.
            c.Run(wait - 0.75f - (float)(c.Seconds - afterBegan), dt);
            float high = 0f, low = 1000f;
            c.Run(0.75f, dt, () => (high, low) = (MathF.Max(high, Turned(c.Taker, "j_sebo_b")), MathF.Min(low, Turned(c.Taker, "j_sebo_b"))));
            var said = $"afterwards +{wait:F0} s: speed x{F(c.State.Speed)}, again {c.State.Now.MayAgain}, plug +{F((c.Girth(2) - 1f) * 100f, "F1")} %, hips {F(Hips(), "F1")} mm, "
                       + $"Brio lids {F(-FaceMoved(c.Taker, "j_f_mabup_01_l").Y * 1000f, "F1")} mm, eyes {F(TurnedAgainst(c.Taker, "j_f_eye_l", "j_f_face", 1), "F1")} deg, jaw {F(TurnedAgainst(c.Taker, "j_f_ago", "j_f_face", 1), "F1")} deg, bulge {F(e.Bulge)} fill {F(e.Fill)}, trembling {F(c.B.React.Excite)}";
            c.Run(0.75f, dt, () => (high, low) = (MathF.Max(high, Turned(c.Taker, "j_sebo_b")), MathF.Min(low, Turned(c.Taker, "j_sebo_b"))));
            Console.WriteLine($"{said}, back between {F(low, "F1")} and {F(high, "F1")} deg with the breath");
        }

        c.State.Press(IntimateButton.Again, c.Micros);
        c.Run(3f, dt);
        Console.WriteLine($"3 s after \"Again\": phase {c.State.Now.Phase}, speed x{F(c.State.Speed)}, climax may be pressed: {c.State.Now.MayClimax}");

        // Out, and intimate mode over: everything back as the animation has it.
        c.GlideTo(0.04f, 0.40f, 1.5f, dt);
        c.Run(IntimateWatch.EndAfter + 3f, dt);
        Console.WriteLine($"out again: intimate mode on {c.State.Active} ({c.State.Watch.Why}), shown {F(c.State.Shown)}; both poses untouched: {c.Giver.PoseIsUntouched(out var whyA)} {whyA} / {c.Taker.PoseIsUntouched(out var whyB)} {whyB}");
        Console.WriteLine();
    }

    // ---- no looping animation: the pace sets Entwine's own rocking ----

    private static void ProbeRock()
    {
        Console.WriteLine("== nothing loops (two still poses): the body whose plug is in rocks its hips by itself, at the pace picked (60 fps) ==");
        const float dt = 1f / 60f;
        using var c = new Couple();
        c.State.RockWhenStill = true;
        c.GlideTo(0.30f, 0.075f, 1.5f, dt);
        c.Run(3f, dt);
        var e = c.B.Sockets[0].Enter;
        for (var presses = 0; presses < 5; presses++)
        {
            // From the slowest pace up: pressed down to it first.
            if (presses == 0)
            {
                for (var k = 0; k < 4; k++)
                    c.State.Press(IntimateButton.Slower, c.Micros);
            }
            else
            {
                c.State.Press(IntimateButton.Faster, c.Micros);
            }

            c.Run(2.5f, dt);
            float low = 10f, high = 0f, hardest = 0f, openLow = 1000f, openHigh = 0f, motion = 0f, tremble = 0f, lastDepth = c.A.Plugs[0].Depth, lastWay = 0f;
            var knocks = 0;
            var turns = 0;
            const float watch = 12f;
            c.Run(watch, dt, () =>
            {
                var depth = c.A.Plugs[0].Depth;
                (low, high) = (MathF.Min(low, depth), MathF.Max(high, depth));
                var way = MathF.Sign(depth - lastDepth);
                if (way > 0f && lastWay < 0f)
                    turns++;
                if (way != 0f)
                    lastWay = way;
                lastDepth = depth;
                knocks += c.World.Engine.Impacts.Count;
                foreach (var hit in c.World.Engine.Impacts)
                    hardest = MathF.Max(hardest, hit.Strength);
                var open = Spread(c.Taker, "iv_inshin_l", "iv_inshin_r") * LinkEngine.SideEdgeCarry * 1000f;
                (openLow, openHigh) = (MathF.Min(openLow, open), MathF.Max(openHigh, open));
                motion = MathF.Max(motion, e.Motion);
                tremble = MathF.Max(tremble, c.B.React.Excite);
            });

            Console.WriteLine($"pace {c.State.Flow.Step + 1} ({IntimatePace.Labels[c.State.Flow.Step]}, x{F(c.State.Speed)}): {F(turns / watch)} strokes a second, in between {F(low * 100f, "F1")} and {F(high * 100f, "F1")} cm, "
                              + $"at most {F(motion * 100f, "F1")} cm a second, {knocks} knocks (hardest {F(hardest * 100f, "F0")} %), opening between {F(openLow, "F1")} and {F(openHigh, "F1")} mm at its edge, trembling {F(tremble)}, its rate x{F(c.B.Climax.Rate)}");
        }

        c.State.Press(IntimateButton.Climax, c.Micros);
        c.Run(Climax.Lead + Climax.BuildFor + 3f, dt);
        var rockNow = c.A.Climax.Rock;
        c.Run(0.5f, dt);
        Console.WriteLine($"3 s into the climax: speed x{F(c.State.Speed)}, the rocking moves {F(MathF.Abs(c.A.Climax.Rock - rockNow) * 1000f / 0.5f, "F1")} mm a second; in {F(c.A.Plugs[0].Depth * 100f, "F1")} cm");
        c.Loop = true;
        c.Run(2f, dt);
        Console.WriteLine($"a looping emote begins: 2 s later the rocking is {F(c.A.Climax.Rock * 1000f, "F1")} mm");
        Console.WriteLine();
    }

    // ---- two loops in step ----

    private static void ProbeLoopStep()
    {
        Console.WriteLine("== two looping animations brought in step by speed alone (a loop of 4.0 s, as the pose mod's; the one that follows trims its speed by at most 25 %) ==");
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            var dt = 1f / fps;
            var said = new List<string>();
            foreach (var (pace, behind) in new[] { (1f, 2.0f), (1f, 0.5f), (0.4f, 2.0f), (0.4f, 0.5f), (1.6f, 1.0f) })
            {
                const float length = 4f;
                float lead = 1.3f, follow = (1.3f - behind + length) % length, t = 0f, most = 0f;
                while (t < 120f)
                {
                    var trim = LoopStep.Trim(lead, length, follow, length);
                    most = MathF.Max(most, MathF.Abs(trim - 1f));
                    lead = (lead + dt * pace) % length;
                    follow = (follow + dt * pace * trim) % length;
                    t += dt;
                    if (MathF.Abs(LoopStep.Ahead(lead, follow, length)) < LoopStep.InStep)
                        break;
                }

                said.Add($"x{F(pace, "F1")} and {F(behind, "F1")} s behind: in step after {F(t, "F1")} s");
            }

            Console.WriteLine($"{fps:F0} fps: {string.Join("; ", said)}");
        }

        // Loops not made for each other are left alone.
        Console.WriteLine($"loops of 4.00 and 4.02 s count as made for each other: {LoopStep.Trim(1f, 4f, 0.5f, 4.02f) != 1f}; of 4.0 and 3.5 s: {LoopStep.Trim(1f, 4f, 0.5f, 3.5f) != 1f}");

        // Across two screens: the one that follows hears where the other's loop is once a second, as a byte, some
        // 150 ms later than the mailbox can tell, and trims its own by at most 10 %.
        {
            const float length = 4f, dt = 1f / 60f, pace = 1f, unknown = 0.15f;
            float lead = 0.7f, follow = 2.9f, heard = 0f, heardAt = -10f, t = 0f, settled = -1f, worstAfter = 0f;
            while (t < 90f)
            {
                if (t - heardAt >= 1f)
                {
                    // What was written 'unknown' ago, to the nearest 256th of the loop.
                    var then = ((lead - unknown * pace) % length + length) % length;
                    heard = MathF.Round(then / length * 256f) % 256f / 256f * length;
                    heardAt = t;
                }

                // Where the lead is believed to be now: what was heard, played on at the pace.
                var believed = (heard + (t - heardAt) * pace) % length;
                var ahead = LoopStep.Ahead(believed, follow, length);
                var trim = MathF.Abs(ahead) < 0.05f ? 1f : 1f + Math.Clamp(ahead / LoopStep.TrimFullAt, -1f, 1f) * 0.10f;
                lead = (lead + dt * pace) % length;
                follow = (follow + dt * pace * trim) % length;
                t += dt;
                var off = MathF.Abs(LoopStep.Ahead(lead, follow, length));
                if (settled < 0f && off < 0.25f)
                    settled = t;
                if (settled >= 0f && t > settled + 5f)
                    worstAfter = MathF.Max(worstAfter, off);
            }

            Console.WriteLine($"across two screens, 2.2 s apart at first: within a quarter of a second after {F(settled, "F1")} s, and then never more than {F(worstAfter * 1000f, "F0")} ms apart (the mailbox's own delay)");
        }

        Console.WriteLine();
    }

    // ---- where the game keeps an animation's speed and time ----

    private static void ProbeStructs()
    {
        Console.WriteLine("== the game's own fields for an animation's speed and time, as the FFXIVClientStructs this is built against has them ==");
        var assembly = typeof(FFXIVClientStructs.FFXIV.Client.Graphics.Render.Skeleton).Assembly;
        Console.WriteLine($"{assembly.GetName().Name} {assembly.GetName().Version}");
        foreach (var (type, fields) in new (string, string[])[]
                 {
                     ("FFXIVClientStructs.FFXIV.Client.Game.Character.Character", ["Timeline", "Mode"]),
                     ("FFXIVClientStructs.FFXIV.Client.Game.Character.TimelineContainer", ["TimelineSequencer", "OverallSpeed", "BaseOverride", "OwnerObject"]),
                     ("FFXIVClientStructs.FFXIV.Client.Game.Control.ActionTimelineSequencer", ["_timelineIds", "_timelineSpeeds", "_schedulerTimelines"]),
                     ("FFXIVClientStructs.FFXIV.Client.System.Scheduler.Base.TimelineController", ["CurrentTimestamp"]),
                     ("FFXIVClientStructs.FFXIV.Client.Graphics.Render.PartialSkeleton", ["_havokAnimatedSkeletons"]),
                     ("FFXIVClientStructs.Havok.Animation.Playback.hkaAnimatedSkeleton", ["AnimationControls"]),
                     ("FFXIVClientStructs.Havok.Animation.Playback.Control.hkaAnimationControl", ["LocalTime", "Weight", "Binding"]),
                     ("FFXIVClientStructs.Havok.Animation.Playback.Control.Default.hkaDefaultAnimationControl", ["PlaybackSpeed", "MasterWeight", "OverflowCount"]),
                     ("FFXIVClientStructs.Havok.Animation.Animation.hkaAnimation", ["Duration"]),
                 })
        {
            var found = assembly.GetType(type);
            if (found == null)
            {
                Console.WriteLine($"  {type}: NOT THERE");
                continue;
            }

            var size = found.StructLayoutAttribute?.Size ?? 0;
            var said = new List<string>();
            foreach (var name in fields)
            {
                var field = found.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                var offset = field?.GetCustomAttribute<FieldOffsetAttribute>()?.Value;
                said.Add(field == null ? $"{name} NOT THERE" : $"{name} +0x{offset:X} ({field.FieldType.Name})");
            }

            var methods = found.GetMethods(BindingFlags.Instance | BindingFlags.Public).Where(m => m.Name is "SetSlotSpeed" or "GetSlotSpeed" or "CalculateAndApplyOverallSpeed" or "PlayTimeline" or "GetHavokAnimatedSkeleton").Select(m => m.Name).Distinct();
            Console.WriteLine($"  {found.Name} (0x{size:X} bytes): {string.Join(", ", said)}{(methods.Any() ? "; " + string.Join(", ", methods) + "()" : string.Empty)}");
        }

        var modes = assembly.GetType("FFXIVClientStructs.FFXIV.Client.Game.Character.CharacterModes");
        if (modes != null)
            Console.WriteLine($"  CharacterModes: {string.Join(", ", Enum.GetNames(modes).Zip(Enum.GetValues(modes).Cast<object>(), (n, v) => $"{n}={Convert.ToInt32(v, CultureInfo.InvariantCulture)}"))}");
        Console.WriteLine();
    }

    // ---- how much of a real model's skin the plug's bones carry ----

    private static void ProbePlugSkin(string path)
    {
        Console.WriteLine($"== the plug's bones on a real model: {Path.GetFileName(path)} ==");
        var model = MdlGeometry.Parse(File.ReadAllBytes(path), out var why);
        if (model == null)
        {
            Console.WriteLine($"not read: {why}");
            return;
        }

        var chain = new[] { "iv_ochinko_a", "iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f" };
        var soft = new[] { "iv_funyachin_phy_a", "iv_funyachin_phy_b", "iv_funyachin_phy_c", "iv_funyachin_phy_d" };
        var below = new[] { "iv_kougan_l", "iv_kougan_r" };
        Console.WriteLine($"{model.VertexCount} vertices in {model.Meshes.Length} meshes, {model.Bones.Length} bones; of the plug's: {string.Join(", ", chain.Concat(soft).Concat(below).Where(b => model.Bones.Contains(b)))}");

        // Every vertex a chain bone carries at all: how much of it the chain carries together, and which bone most.
        var points = new List<(Vector3 At, float OnChain, int Most, float MostWeight, float[] Each)>();
        foreach (var mesh in model.Meshes)
        {
            for (var v = 0; v < mesh.Positions.Length; v++)
            {
                var each = new float[chain.Length];
                var total = 0f;
                for (var k = 0; k < mesh.Influences; k++)
                {
                    var bone = mesh.BoneOf[v * mesh.Influences + k];
                    var weight = mesh.Weights[v * mesh.Influences + k] / 255f;
                    if (bone == MdlGeometry.NoBone || bone >= model.Bones.Length || weight <= 0f)
                        continue;

                    var at = Array.IndexOf(chain, model.Bones[bone]);
                    if (at >= 0)
                    {
                        each[at] += weight;
                        total += weight;
                    }
                }

                if (total > 0f)
                    points.Add((mesh.Positions[v], total, Array.IndexOf(each, each.Max()), each.Max(), each));
            }
        }

        if (points.Count == 0)
        {
            Console.WriteLine("no vertex is carried by the chain");
            return;
        }

        // The plug's own line: through the middles of the skin each bone carries most, first to last.
        var middles = new Vector3[chain.Length];
        var counts = new int[chain.Length];
        foreach (var p in points.Where(p => p.OnChain > 0.9f))
        {
            middles[p.Most] += p.At;
            counts[p.Most]++;
        }

        var have = Enumerable.Range(0, chain.Length).Where(i => counts[i] > 0).ToArray();
        foreach (var i in have)
            middles[i] /= counts[i];
        var axis = Vector3.Normalize(middles[have[^1]] - middles[have[0]]);
        var origin = middles[have[0]];
        Console.WriteLine($"{points.Count} vertices on the chain; {points.Count(p => p.OnChain > 0.99f)} of them wholly, {points.Count(p => p.OnChain > 0.9f)} over 90 %, {points.Count(p => p.OnChain < 0.5f)} under half (the skin round the base, shared with the hips)");
        Console.WriteLine("  bone            vertices it carries most   on the chain (avg)   its own share (avg)   across (mm, avg / most)   along from the first (mm)");
        for (var i = 0; i < chain.Length; i++)
        {
            var mine = points.Where(p => p.Most == i).ToList();
            if (mine.Count == 0)
            {
                Console.WriteLine($"  {chain[i],-14}  none");
                continue;
            }

            var radii = mine.Select(p => (p.At - origin - axis * Vector3.Dot(p.At - origin, axis)).Length() * 1000f).ToList();
            Console.WriteLine($"  {chain[i],-14}  {mine.Count,6}                     {F(mine.Average(p => p.OnChain) * 100f, "F0"),4} %               {F(mine.Average(p => p.MostWeight) * 100f, "F0"),4} %                 {F(radii.Average(), "F1"),5} / {F(radii.Max(), "F1"),5}              {F(mine.Average(p => Vector3.Dot(p.At - origin, axis)) * 1000f, "F0"),5}");
        }

        // What a swelling of 22 % on one bone does to the skin: each vertex goes out by its distance from the line
        // times that bone's share of it. And on all of them at once, as at the top of the first pulse (32 %).
        for (var i = 0; i < chain.Length; i++)
        {
            var share = points.Sum(p => p.Each[i]);
            var moved = points.Select(p => (p.At - origin - axis * Vector3.Dot(p.At - origin, axis)).Length() * p.Each[i] * Climax.WaveGirth * 1000f).Where(m => m > 0.05f).ToList();
            Console.WriteLine(moved.Count > 0
                ? $"  {chain[i]} 22 % wider: carries {F(share, "F0")} vertices' worth of skin; {moved.Count} vertices move, {F(moved.Average(), "F1")} mm on average, {F(moved.Max(), "F1")} mm at the most"
                : $"  {chain[i]} 22 % wider: carries {F(share, "F0")} vertices' worth of skin; nothing moves");
        }

        var shaft = points.Where(p => p.OnChain > 0.9f).Select(p => (Across: (p.At - origin - axis * Vector3.Dot(p.At - origin, axis)).Length() * 1000f, p.OnChain)).ToList();
        foreach (var more in new[] { 0.32f, 0.15f, 0.06f })
            Console.WriteLine($"  the whole chain {more * 100f:F0} % wider: the shaft's skin goes out {F(shaft.Average(p => p.Across * p.OnChain * more), "F1")} mm on average, {F(shaft.Max(p => p.Across * p.OnChain * more), "F1")} mm at the most");
        var below2 = model.Bones.Where(b => below.Contains(b)).ToList();
        Console.WriteLine($"  bones below the base on this model: {(below2.Count > 0 ? string.Join(", ", below2) : "none")}");
        Console.WriteLine();
    }
}
