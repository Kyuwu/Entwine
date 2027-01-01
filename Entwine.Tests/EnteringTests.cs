using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> What a body does by itself as something goes in: it opens ahead of the tip and by the plug's thickness, closing slowly after. </summary>
internal static partial class EnteringTests
{

    public static void Run(T t)
    {
        OpensAheadAndByGirth(t);
        OpenClosesSlowly(t);
        OpenOffFollowsDepth(t);
        JawOpens(t);
        BulgeFollowsTip(t);
        BulgeStaysWhileFull(t);
        FullIsOneBellyAndOpen(t);
        ThroatBulges(t);
        OneImpactPerMeeting(t);
        ImpactsByHowSoft(t);
        ReactsByDepthAndMovement(t);
        ReactionsStopForEmotes(t);
        ReactSwitchAndStrength(t);
        NothingWithoutAdultContent(t);
        KeptPoseAndSwitchingOff(t);
        SettingsTravel(t);
        RunHold(t);
        RunFree(t);
        RunFrame(t);
        RunRim(t);
        RunFit(t);
        RunIntimate(t);
        RunEscape(t);
    }

    /// <summary> Where to put the other body so its front socket is this far in front of the plug's base. </summary>
    internal static Vector3 At(float distance) => new(0f, 0.05f, 0.05f + distance + 0.03f);

    /// <summary> Where to put the other body so its mouth is this far in front of the plug's base. </summary>
    private static Vector3 MouthAt(float distance) => new(0f, 0.85f - 1.42f, 0.05f + distance + 0.10f);

    /// <summary> A body with what opens, bulges and jiggles, laid out as on an IVCS body (Rue+). <paramref name="more"/>: what else to hang on it, as arms and a tail. </summary>
    private static FakeCharacter Body(Vector3 position, float yaw, bool plain = false, Action<FakePartial>? more = null)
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
        main.Add("iv_omanko", hips, 0, 0.80f, 0.03f);
        main.Add("iv_kuritto", main.IndexOf("iv_omanko"), 0, 0.80f, 0.05f);
        main.Add("iv_koumon", hips, 0, 0.82f, -0.05f);
        main.Add("j_mune_l", main.IndexOf("j_sebo_b"), 0.07f, 1.20f, 0.08f);
        main.Add("j_mune_r", main.IndexOf("j_sebo_b"), -0.07f, 1.20f, 0.08f);
        if (!plain)
        {
            main.Add("iv_inshin_l", hips, 0.008f, 0.80f, 0.035f);
            main.Add("iv_inshin_r", hips, -0.008f, 0.80f, 0.035f);
            main.Add("iv_koumon_l", hips, 0.002f, 0.82f, -0.055f);
            main.Add("iv_koumon_r", hips, -0.002f, 0.82f, -0.055f);
            main.Add("ya_fukubu_phys", hips, 0, 0.90f, 0f);
            main.Add("iv_fukubu_phys", main.IndexOf("j_sebo_a"), 0, 0.96f, 0.02f);
            main.Add("iv_fukubu_phys_l", main.IndexOf("j_sebo_a"), 0.04f, 0.96f, 0.02f);
            main.Add("iv_fukubu_phys_r", main.IndexOf("j_sebo_a"), -0.04f, 0.96f, 0.02f);
        }

        Legs(main, plain);
        more?.Invoke(main);
        var face = new FakePartial { ConnectedParent = (short)main.IndexOf("j_kao"), ConnectedBone = 0 }
            .Add("j_kao", -1, 0, 1.40f, 0).Add("j_f_face", 0, 0, 1.45f, 0.0f)
            .Add("j_f_ago", 1, 0, 1.43f, 0.02f)
            .Add("j_f_bero_01", 2, 0, 1.42f, 0.070f)
            .Add("j_f_bero_02", 3, 0, 1.42f, 0.085f)
            .Add("j_f_bero_03", 4, 0, 1.42f, 0.100f)
            .Add("j_f_hoho_l", 1, 0.045f, 1.44f, 0.07f)
            .Add("j_f_hoho_r", 1, -0.045f, 1.44f, 0.07f);
        return new FakeCharacter(position, yaw, 1f, main, face);
    }

    /// <summary> A body with the usual six-bone chain pointing forward, and buttocks, thighs and a chest that give. </summary>
    private static FakeCharacter PlugBody(Vector3 position, float yaw, float girth = 1f)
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
        foreach (var bone in main.Bones.Where(b => b.Name.StartsWith("iv_ochinko_", StringComparison.Ordinal)))
            bone.Scale = new Vector3(girth, girth, 1f);
        main.Add("j_mune_l", main.IndexOf("j_sebo_b"), 0.07f, 1.20f, 0.08f);
        main.Add("j_mune_r", main.IndexOf("j_sebo_b"), -0.07f, 1.20f, 0.08f);
        Legs(main, plain: false);
        return new FakeCharacter(position, yaw, 1f, main);
    }

    /// <summary> Legs from the hips down to the toes, with the bones that give on the backs of the thighs and the buttocks. </summary>
    private static void Legs(FakePartial main, bool plain)
    {
        var hips = main.IndexOf("j_kosi");
        foreach (var (side, sign) in new[] { ("r", -1f), ("l", 1f) })
        {
            main.Add($"j_asi_a_{side}", hips, sign * 0.09f, 0.86f, 0f);
            var thigh = main.Bones.Count - 1;
            main.Add($"j_asi_b_{side}", thigh, sign * 0.10f, 0.48f, 0.01f);
            main.Add($"j_asi_c_{side}", main.Bones.Count - 1, sign * 0.10f, 0.46f, 0.0f);
            main.Add($"j_asi_d_{side}", main.Bones.Count - 1, sign * 0.10f, 0.08f, -0.01f);
            main.Add($"j_asi_e_{side}", main.Bones.Count - 1, sign * 0.10f, 0.01f, 0.08f);
            if (plain)
                continue;

            main.Add($"iv_asi_oya_a_{side}", main.Bones.Count - 1, sign * 0.09f, 0.01f, 0.10f);
            main.Add($"iv_shiri_{side}", hips, sign * 0.08f, 0.84f, -0.07f);
            main.Add($"iv_daitai_phys_{side}", thigh, sign * 0.095f, 0.70f, -0.05f);
        }
    }

    private static (World World, Member A, Member B) Scene(FakeCharacter plugBody, FakeCharacter body, Action<CharacterSetup>? setUp = null)
    {
        var world = new World { Reactions = true };
        var a = world.Add(plugBody, "Aria");
        var b = world.Add(body, "Brio");
        setUp?.Invoke(b.Setup);
        return (world, a, b);
    }

    /// <summary> How far a bone is turned from where the animation has it, in degrees. </summary>
    private static float Turned(FakeCharacter body, string bone, int partial = 0)
    {
        var now = body.Now(bone, partial).Rot;
        var rest = body.Partials[partial].Bones[body.Partials[partial].IndexOf(bone)].Rot;
        return 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(now, rest)), 0f, 1f)) * 180f / MathF.PI;
    }

    /// <summary> How far a thigh has opened, in degrees: how far it is turned about the body's own front from how the animation has it, whatever else the leg does to keep its foot
    /// where it stands. For a body that stands upright. </summary>
    private static float Opened(FakeCharacter body, string bone)
    {
        var turn = Quaternion.Normalize(body.Now(bone, 0).Rot * Quaternion.Conjugate(body.Partials[0].Bones[body.Partials[0].IndexOf(bone)].Rot));
        return 2f * MathF.Atan2(MathF.Abs(turn.Z), MathF.Abs(turn.W)) * 180f / MathF.PI;
    }

    /// <summary> How far a bone is turned against another one it hangs below, from how the animation has the two, in degrees: the jaw against the face, whatever the head does. </summary>
    private static float TurnedAgainst(FakeCharacter body, string bone, string against, int partial)
    {
        var bones = body.Partials[partial].Bones;
        var now = Quaternion.Conjugate(body.Now(against, partial).Rot) * body.Now(bone, partial).Rot;
        var rest = Quaternion.Conjugate(bones[body.Partials[partial].IndexOf(against)].Rot) * bones[body.Partials[partial].IndexOf(bone)].Rot;
        return 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(now, rest)), 0f, 1f)) * 180f / MathF.PI;
    }

    /// <summary> How far apart the two sides of an opening are, beyond where the animation has them. </summary>
    private static float Spread(FakeCharacter body, string left, string right)
        => Vector3.Distance(body.Now(left).Pos, body.Now(right).Pos) - Vector3.Distance(body.Rest(left).Pos, body.Rest(right).Pos);

    /// <summary> Moves the other body to a distance, a little at a time, as a slow walk does. </summary>
    private static void Walk(World world, FakeCharacter body, Func<float, Vector3> at, float from, float to, float metresAFrame, Action? each = null)
    {
        var steps = Math.Max(1, (int)MathF.Ceiling(MathF.Abs(to - from) / metresAFrame));
        for (var k = 1; k <= steps; k++)
        {
            body.Place(at(from + (to - from) * k / steps), 180f, 1f);
            world.Frame();
            each?.Invoke();
        }
    }

    /// <summary> Moves the other body to a distance smoothly, starting and stopping gently, as a body does. </summary>
    private static void Glide(World world, FakeCharacter body, Func<float, Vector3> at, float from, float to, float seconds, Action? each = null)
    {
        var frames = Math.Max(1, (int)(seconds * 60f));
        for (var k = 1; k <= frames; k++)
        {
            body.Place(at(from + (to - from) * DeformMath.SmoothStep(0f, 1f, k / (float)frames)), 180f, 1f);
            world.Frame();
            each?.Invoke();
        }
    }

    /// <summary> Watches how far the engine moves bones from where the animation has them, frame by frame: the most in one frame, and the most that changes from one frame to the next. </summary>
    private sealed class Steps
    {
        private readonly FakeCharacter body;
        private readonly (string Name, int Partial)[] bones;
        private readonly Dictionary<string, (Vector3 Off, Vector3 Step, int Seen)> last = new();
        public float Most, MostKick;
        public string Where = string.Empty, KickWhere = string.Empty;
        private int frame;

        public Steps(FakeCharacter body, params (string, int)[] bones)
        {
            this.body = body;
            this.bones = bones;
        }

        public void Sample()
        {
            foreach (var (name, partial) in bones)
            {
                var off = SceneKit.Off(body, name, partial);
                var key = $"{name}/{partial}";
                if (last.TryGetValue(key, out var was))
                {
                    var step = off - was.Off;
                    if (step.Length() > Most)
                        (Most, Where) = (step.Length(), $"{name} at {frame}");
                    if (was.Seen > 0 && (step - was.Step).Length() > MostKick)
                        (MostKick, KickWhere) = ((step - was.Step).Length(), $"{name} at {frame}");
                    last[key] = (off, step, was.Seen + 1);
                }
                else
                {
                    last[key] = (off, Vector3.Zero, 0);
                }
            }

            frame++;
        }
    }

    private static void OpensAheadAndByGirth(T t)
    {
        var spreads = new float[2];
        var scales = new float[2];
        for (var k = 0; k < 2; k++)
        {
            var girth = k == 0 ? 1f : 1.5f;
            using var plugBody = PlugBody(Vector3.Zero, 0f, girth);
            using var body = Body(At(0.40f), 180f);
            var (world, a, b) = Scene(plugBody, body);
            world.Run(30);
            var plug = a.Plugs[0];
            var front = b.Sockets[0];
            if (k == 0)
                t.Check("opens: nothing near, nothing opens", plug.Target == null && body.PoseIsUntouched(out _));

            Walk(world, body, At, 0.40f, 0.165f, 0.004f);
            world.Run(60);
            var ahead = body.Now("iv_omanko").Scale.X;
            var aheadSpread = Spread(body, "iv_inshin_l", "iv_inshin_r");
            if (k == 0)
            {
                t.Check($"opens: ahead of the tip ({front.Enter.Gap * 100f:F1} cm short of it, {plug.Depth * 1000f:F1} mm in): wider by {(ahead - 1f) * 100f:F1} %, the sides {aheadSpread * 1000f:F2} mm apart",
                    ReferenceEquals(plug.Target, front) && plug.Depth == 0f && front.Enter.Gap < LinkEngine.AnticipateFrom && ahead > 1.02f && ahead < 1f + 0.25f * LinkEngine.Anticipation + 1e-3f && aheadSpread > 0.0005f);
            }

            Walk(world, body, At, 0.165f, 0.10f, 0.002f);
            world.Run(90);
            scales[k] = body.Now("iv_omanko").Scale.X;
            spreads[k] = Spread(body, "iv_inshin_l", "iv_inshin_r");
            var sides = Spread(body, "iv_koumon_l", "iv_koumon_r");
            if (k == 0)
            {
                t.Check($"opens: in ({plug.DepthFraction:F2} of the way), wider by {(scales[0] - 1f) * 100f:F1} %, the sides {spreads[0] * 1000f:F1} mm apart",
                    plug.Depth > 0.03f && scales[0] > 1f + 0.25f * LinkEngine.OpenAtEntrance - 1e-3f && spreads[0] > 2f * 0.004f * LinkEngine.OpenAtEntrance * 0.9f);
                t.Check("opens: only the socket something is in", MathF.Abs(sides) < 1e-5f && body.Now("iv_koumon").Scale == Vector3.One);
                t.Check("opens: the side bones only move apart, they do not grow", body.Now("iv_inshin_l").Scale == Vector3.One);
            }
        }

        t.Check($"opens: a thicker plug opens it further (sides {spreads[0] * 1000f:F1} then {spreads[1] * 1000f:F1} mm apart, {(scales[0] - 1f) * 100f:F0} then {(scales[1] - 1f) * 100f:F0} % wider)",
            spreads[1] > spreads[0] * 1.35f && scales[1] > scales[0] + 0.05f);

        using var plainPlug = PlugBody(Vector3.Zero, 0f);
        using var plain = Body(At(0.10f), 180f, plain: true);
        var (plainWorld, _, plainB) = Scene(plainPlug, plain);
        plainWorld.Run(150);
        t.Check($"opens: a body without the side bones widens the socket's own bone ({(plain.Now("iv_omanko").Scale.X - 1f) * 100f:F0} %) and logs it",
            plain.Now("iv_omanko").Scale.X > 1.1f && plainWorld.Notes.Any(n => n.Contains("no side bones")));
        t.Check("opens: and the log says which bones open on the other", plainB.Sockets[0].Enter.OpeningNoted);
    }

    private static void OpenClosesSlowly(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.10f), 180f);
        var (world, a, b) = Scene(plugBody, body);
        world.Run(150);
        var plug = a.Plugs[0];
        var open = body.Now("iv_omanko").Scale.X - 1f;
        t.Check($"closing: in to begin with, wider by {open * 100f:F0} %", plug.Depth > 0.03f && open > 0.15f);

        var outAt = -1;
        var worst = 0f;
        var last = open;
        var steadily = true;
        var frame = 0;
        Walk(world, body, At, 0.10f, 0.215f, 0.004f, () =>
        {
            frame++;
            var now = body.Now("iv_omanko").Scale.X - 1f;
            worst = MathF.Max(worst, MathF.Abs(now - last));
            if (outAt < 0 && plug.Depth == 0f)
                outAt = frame;
            last = now;
        });

        var justOut = body.Now("iv_omanko").Scale.X - 1f;
        world.Run(12);
        var later = body.Now("iv_omanko").Scale.X - 1f;
        last = later;
        var gone = -1;
        for (var k = 0; k < 300 && gone < 0; k++)
        {
            world.Frame();
            var now = body.Now("iv_omanko").Scale.X - 1f;
            steadily &= now <= last + 1e-6f;
            worst = MathF.Max(worst, MathF.Abs(now - last));
            last = now;
            if (now == 0f && Spread(body, "iv_inshin_l", "iv_inshin_r") == 0f)
                gone = k;
        }

        t.Check($"closing: out, it is still open a moment after ({justOut * 100f:F1} %, then {later * 100f:F1} % a fifth of a second later)", outAt > 0 && later > 0.04f && plug.Target != null);
        t.Check($"closing: it shuts within two seconds, only ever closing further ({gone} frames)", gone > 30 && gone < 150 && steadily);
        t.Check($"closing: never a jolt (at most {worst * 100f:F2} % a frame)", worst < 0.012f);
    }

    private static void OpenOffFollowsDepth(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.10f), 180f);
        var (world, a, b) = Scene(plugBody, body, setup => setup.Sockets![0].AutoOpen = false);
        world.Run(150);
        var plug = a.Plugs[0];
        t.Near("opens off: the socket follows depth as before", body.Now("iv_omanko").Scale.X, 1f + 0.25f * plug.DepthFraction, 1e-3f);
        t.Check("opens off: and its sides stay", MathF.Abs(Spread(body, "iv_inshin_l", "iv_inshin_r")) < 1e-5f);

        using var plugBody2 = PlugBody(Vector3.Zero, 0f);
        using var body2 = Body(At(0.10f), 180f);
        var (world2, a2, _) = Scene(plugBody2, body2, setup => setup.Sockets![0] = PartTemplates.SocketOn("iv_omanko", "Mine"));
        world2.Run(150);
        t.Near("opens off: a socket made by hand follows depth", body2.Now("iv_omanko").Scale.X, 1f + 0.25f * a2.Plugs[0].DepthFraction, 1e-3f);
    }

    private static void JawOpens(T t)
    {
        foreach (var tongue in new[] { false, true })
        {
            var who = tongue ? "a tongue" : "a plug";
            using var plugBody = tongue ? FakeCharacter.WithPlug(Vector3.Zero, 0f) : PlugBody(Vector3.Zero, 0f);
            using var body = Body(tongue ? new Vector3(0, 0, 0.21f) : MouthAt(0.40f), 180f);
            var (world, a, b) = Scene(plugBody, body, setup =>
            {
                PartTemplates.Set(setup, PartTemplates.Mouth, true);
                setup.Reacts = tongue;
            });
            if (tongue)
            {
                PartTemplates.Set(a.Setup, PartTemplates.Plug, false);
                PartTemplates.Set(a.Setup, PartTemplates.Tongue, true);
            }

            world.Run(30);
            var mouth = b.Sockets.First(s => s.Setup.Template == PartTemplates.Mouth);
            if (!tongue)
            {
                Walk(world, body, MouthAt, 0.40f, 0.165f, 0.004f);
                world.Run(60);
                t.Check($"jaw: it drops a little ahead of {who} ({Turned(body, "j_f_ago", 1):F1} degrees)", a.Plugs[0].Depth == 0f && Turned(body, "j_f_ago", 1) > 0.5f);
                Walk(world, body, MouthAt, 0.165f, 0.10f, 0.002f);
            }

            world.Run(150);
            var plug = a.Plugs.First(p => p.Weight > 0f);
            var jaw = TurnedAgainst(body, "j_f_ago", "j_f_face", 1);
            t.Check($"jaw: with {who} in the mouth the jaw is open ({jaw:F1} degrees), the tongue tip down {(SceneKit.Animated(body, "j_f_bero_03", 1).Y - body.WorldNow("j_f_bero_03", 1).Y) * 1000f:F1} mm",
                ReferenceEquals(plug.Target, mouth) && plug.Depth > 0f && (tongue ? jaw is > 2f and < LinkEngine.JawMost * 0.6f : jaw > LinkEngine.JawMost * 0.45f && jaw < LinkEngine.JawMost * 1.05f)
                && body.WorldNow("j_f_bero_03", 1).Y < SceneKit.Animated(body, "j_f_bero_03", 1).Y - 0.001f);
            var cheek = Vector3.Distance(body.Now("j_f_hoho_l", 1).Pos, body.Now("j_f_face", 1).Pos) - Vector3.Distance(body.Rest("j_f_hoho_l").Pos, body.Rest("j_f_face").Pos);
            if (tongue)
                t.Check($"jaw: the rest of the face stays as it is with {who}", MathF.Abs(cheek) < 1e-5f);
            else
                t.Check($"jaw: with {who} in the mouth the cheeks are drawn in a little, as the mouth sucks on it ({MathF.Abs(cheek) * 1000f:F1} mm), no further than they go",
                    MathF.Abs(cheek) > 1e-4f && MathF.Abs(cheek) < LinkEngine.CheekIn * 1.01f);

            if (tongue)
            {
                t.Check("jaw: a tongue makes nothing else move", b.React.Level == 0f && mouth.Enter.Bulge == 0f && world.Engine.Impacts.Count == 0
                    && Turned(body, "j_kubi") == 0f && Turned(body, "j_asi_e_l") == 0f);
                continue;
            }

            body.Place(MouthAt(0.40f), 180f, 1f);
            world.Run(12);
            var closing = Turned(body, "j_f_ago", 1);
            world.Run(240);
            t.Check($"jaw: out again it closes slowly ({closing:F1} degrees a fifth of a second after) and then all is as it was", closing > 1f && body.PoseIsUntouched(out _));
        }
    }

    private static void BulgeFollowsTip(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.40f), 180f);
        var (world, a, b) = Scene(plugBody, body, setup => setup.Reacts = false);
        Walk(world, body, At, 0.40f, 0.12f, 0.004f);
        world.Run(60);

        float Out(string bone) => -SceneKit.Off(body, bone).Z * LinkEngine.BellyCarry;
        var lower = new List<float>();
        var upper = new List<float>();
        var tips = new List<float>();
        var here = 0.12f;
        foreach (var d in new[] { 0.12f, 0.09f, 0.06f, 0.04f, 0.025f })
        {
            Walk(world, body, At, here, d, 0.002f);
            here = d;
            world.Run(60);
            lower.Add(Out("ya_fukubu_phys"));
            upper.Add(Out("iv_fukubu_phys"));
            tips.Add(b.Sockets[0].Enter.TipModel.Y);
        }

        var socket = b.Sockets[0];
        t.Check($"bulge: none while the tip is only just in ({lower[0] * 1000f:F2} mm)", lower[0] < 0.0005f && upper[0] < 0.0005f);
        t.Check($"bulge: the tip goes up the body ({string.Join(", ", tips.Select(y => $"{y:F3}"))})", tips.Zip(tips.Skip(1)).All(p => p.Second > p.First));
        t.Check($"bulge: the lower belly bulges out as the tip comes ({string.Join(", ", lower.Select(v => $"{v * 1000f:F1}"))} mm)", lower[2] > 0.002f && lower[2] > lower[1]);
        t.Check($"bulge: and the upper one the further it goes ({string.Join(", ", upper.Select(v => $"{v * 1000f:F1}"))} mm)", upper[4] > upper[2] && upper[4] > 0.002f);
        t.Check("bulge: it follows the tip: the upper belly gains on the lower",
            upper[4] / MathF.Max(lower[4], 1e-6f) > upper[2] / MathF.Max(lower[2], 1e-6f) * 1.2f);
        t.Check($"bulge: it swells across the body, not along it ({body.Now("iv_fukubu_phys").Scale}; along it only what is left of the jiggle of the stroke that brought it there)",
            MathF.Abs(body.Now("iv_fukubu_phys").Scale.Y - 1f) < 0.001f && body.Now("iv_fukubu_phys").Scale.X > 1.01f && world.Notes.Any(n => n.Contains("belly bulges (ya_fukubu_phys")));
        var full = upper[4] + lower[4];

        socket.Setup.BulgeSize = 2f;
        world.Run(60);
        var twice = Out("iv_fukubu_phys") + Out("ya_fukubu_phys");
        socket.Setup.Bulge = false;
        world.Run(90);
        var none = MathF.Abs(Out("iv_fukubu_phys")) + MathF.Abs(Out("ya_fukubu_phys"));
        t.Check($"bulge: twice the size is about twice as far out ({full * 1000f:F1} then {twice * 1000f:F1} mm), switched off it goes", twice > full * 1.7f && twice < full * 2.3f && none == 0f && socket.Enter.Bulge == 0f);
        socket.Setup.Bulge = true;
        socket.Setup.BulgeSize = 1f;
        world.Run(60);

        var worst = 0f;
        var last = Out("iv_fukubu_phys");
        Walk(world, body, At, 0.025f, 0.30f, 0.01f, () =>
        {
            var now = Out("iv_fukubu_phys");
            worst = MathF.Max(worst, MathF.Abs(now - last));
            last = now;
        });
        world.Run(60);
        t.Check($"bulge: out again, the belly is as the animation has it (at most {worst * 1000f:F2} mm a frame on the way, from {upper[4] * 1000f:F1} mm out)",
            SceneKit.Off(body, "iv_fukubu_phys").Length() == 0f && SceneKit.Off(body, "ya_fukubu_phys").Length() == 0f && body.Now("iv_fukubu_phys").Scale == Vector3.One && worst < upper[4] / 8f);

        using var plainPlug = PlugBody(Vector3.Zero, 0f);
        using var plain = Body(At(0.025f), 180f, plain: true);
        var (plainWorld, _, _) = Scene(plainPlug, plain, setup => setup.Reacts = false);
        plainWorld.Run(150);
        var spine = -SceneKit.Off(plain, "j_sebo_a").Z;
        t.Check($"bulge: a body without belly bones bulges with its lower spine, less ({spine * 1000f:F1} mm), leaving what hangs on it", spine > 0.0003f && spine < full
            && Vector3.Distance(plain.WorldNow("j_sebo_b"), SceneKit.Animated(plain, "j_sebo_b")) < 0.03f);
    }

    private static void ThroatBulges(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(MouthAt(0.40f), 180f);
        var (world, a, b) = Scene(plugBody, body, setup =>
        {
            PartTemplates.Set(setup, PartTemplates.Mouth, true);
            setup.Reacts = false;
        });
        a.Setup.Plugs![0].TipLength = 3f;
        a.Setup.Plugs[0].MaxBend = 90f;
        Walk(world, body, MouthAt, 0.40f, 0.0f, 0.003f);
        world.Run(120);
        var mouth = b.Sockets.First(s => s.Setup.Template == PartTemplates.Mouth);
        var neck = body.Now("j_kubi");
        var forward = -SceneKit.Off(body, "j_kubi").Z;
        t.Check($"throat: deep in the mouth ({a.Plugs[0].Depth * 100f:F0} cm), the throat comes forward {forward * 1000f:F1} mm (7 at the most) and swells from front to back only ({neck.Scale}), the neck no wider",
            ReferenceEquals(a.Plugs[0].Target, mouth) && neck.Scale.Z > 1.002f && neck.Scale.Z < 1.14f && neck.Scale.X == 1f && neck.Scale.Y == 1f && forward > 0.0005f && forward < 0.007f
            && world.Notes.Any(n => n.Contains("throat bulges (j_kubi)")));

        mouth.Setup.BulgeSize = CharacterSetup.MaxBulgeSize;
        world.Run(120);
        var (most, mostScale) = (-SceneKit.Off(body, "j_kubi").Z, body.Now("j_kubi").Scale);
        t.Check($"throat: with the bulge set as big as it goes it comes forward {most * 1000f:F1} mm and swells {mostScale.Z:F2}, no more than 7 mm and 1.14",
            most >= forward && most < 0.007f && mostScale.Z < 1.14f && mostScale.X == 1f);
    }

    /// <summary> The other body goes back and forth so that the plug's base meets it once each time: between a little out and a little past the entrance. Its hips stay as the
    /// animation has them ("Body reacts" off), so what is measured is the jiggle alone. </summary>
    private static (int Count, float Hardest, float Swing, World World) Thrusts(float seconds, int cycles, Action<CharacterSetup>? setUp = null, float give = 1f, float fps = 60f)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.08f), 180f);
        var (world, _, b) = Scene(plugBody, body, setUp);
        b.Setup.Give = give;

        b.Setup.Reacts = false;
        world.Run((int)(2.5f * fps), 1f / fps);
        var count = 0;
        var hardest = 0f;
        var swing = 0f;
        var frames = (int)(seconds * fps);
        for (var k = 0; k < cycles * frames; k++)
        {
            var phase = 2f * MathF.PI * k / frames;
            body.Place(At(0.03f + 0.05f * MathF.Cos(phase)), 180f, 1f);
            world.Frame(1f / fps);
            count += world.Engine.Impacts.Count;
            foreach (var hit in world.Engine.Impacts)
                hardest = MathF.Max(hardest, hit.Strength);
            swing = MathF.Max(swing, SceneKit.Off(body, "iv_shiri_l").Length());
        }

        return (count, hardest, swing, world);
    }

    private static void OneImpactPerMeeting(T t)
    {
        var slow = Thrusts(6f, 2);
        var medium = Thrusts(1.6f, 4);
        var fast = Thrusts(0.8f, 6);
        var slowFrames = Thrusts(0.8f, 6, fps: 30f);
        var quickFrames = Thrusts(0.8f, 6, fps: 144f);
        t.Check($"hits: one with every stroke, at its deepest point ({slow.Count} in 2 slow ones, {medium.Count} in 4, {fast.Count} in 6; at 30 frames a second {slowFrames.Count}, at 144 {quickFrames.Count})",
            slow.Count == 2 && medium.Count == 4 && fast.Count == 6 && slowFrames.Count == 6 && quickFrames.Count == 6);
        t.Check($"hits: as hard at any frame rate ({slowFrames.Hardest * 100f:F0} %, {fast.Hardest * 100f:F0} %, {quickFrames.Hardest * 100f:F0} %)",
            MathF.Abs(slowFrames.Hardest - fast.Hardest) < 0.12f && MathF.Abs(quickFrames.Hardest - fast.Hardest) < 0.12f);
        t.Check($"hits: as hard as the stroke is: a slow one lands softly ({slow.Hardest * 100f:F0} %), harder the faster it comes ({medium.Hardest * 100f:F0} %, then {fast.Hardest * 100f:F0} %)",
            slow.Hardest is > 0.1f and < 0.3f && medium.Hardest > slow.Hardest * 1.5f && fast.Hardest > medium.Hardest * 1.5f && fast.Hardest <= 1f);
        t.Check($"hits: the butt swings further for a harder one ({slow.Swing * 1000f:F2}, {medium.Swing * 1000f:F1}, {fast.Swing * 1000f:F1} mm)",
            slow.Swing is > 0.0005f and < 0.008f && medium.Swing > slow.Swing * 2f && fast.Swing > medium.Swing && fast.Swing < 0.04f);
        t.Check("hits: the log says so, not every time", fast.World.Notes.Count(n => n.Contains("lands in") && n.Contains("with its strokes")) is >= 1 and <= 2);

        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.08f), 180f);
        var (world, a, b) = Scene(plugBody, body);
        world.Run(150);
        var knocks = 0;
        for (var k = 0; k < 24; k++)
        {
            body.Place(At(0.08f - 0.09f * k / 23f), 180f, 1f);
            world.Frame();
            knocks += world.Engine.Impacts.Count;
        }

        // The hit is where the stroke turns, and that is known a frame or two after it has.
        var (arriving, soon) = (knocks, 0);
        for (var k = 0; k < 240; k++)
        {
            body.Place(At(-0.01f + 0.003f * MathF.Sin(k * 0.7f)), 180f, 1f);
            world.Frame();
            knocks += world.Engine.Impacts.Count;
            if (k == 5)
                soon = knocks;
        }

        t.Check($"hits: a quick push in gives one as it stops ({arriving} on the way, {soon} a tenth of a second after), held there and trembling gives no more ({knocks - soon})", arriving == 0 && soon == 1 && knocks == 1);

        using var plugBody2 = PlugBody(Vector3.Zero, 0f);
        using var body2 = Body(At(0.08f), 180f);
        var (world2, _, _) = Scene(plugBody2, body2);
        world2.Run(150);
        var slowKnocks = 0;
        Walk(world2, body2, At, 0.08f, -0.01f, 0.0005f, () => slowKnocks += world2.Engine.Impacts.Count);
        t.Check($"hits: pushed in slowly all the way, none ({slowKnocks})", slowKnocks == 0);
    }

    private static void ImpactsByHowSoft(T t)
    {
        var usual = Thrusts(0.8f, 3);
        var hard = Thrusts(0.8f, 3, give: 0f);
        var off = Thrusts(0.8f, 3, setup => setup.Sockets![0].Impacts = false);
        t.Check($"hits: a body set not to give does not swing ({hard.Swing * 1000f:F2} mm), one with \"On thrusts\" off has none ({off.Count}, {off.Swing * 1000f:F2} mm)",
            usual.Swing > 0.002f && hard.Swing == 0f && off.Count == 0 && off.Swing == 0f);

        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.08f), 180f);
        var (world, _, _) = Scene(plugBody, body);
        world.Run(150);
        var theirs = 0f;
        var own = 0f;
        for (var k = 0; k < 3 * 48; k++)
        {
            body.Place(At(0.03f + 0.05f * MathF.Cos(2f * MathF.PI * k / 48f)), 180f, 1f);
            world.Frame();
            theirs = MathF.Max(theirs, SceneKit.Off(body, "iv_shiri_l").Length());
            own = MathF.Max(own, SceneKit.Off(plugBody, "iv_shiri_l").Length());
        }

        t.Check($"hits: the plug's own body swings less ({own * 1000f:F2} against {theirs * 1000f:F2} mm)", own > 0.0002f && own < theirs * 0.6f);
    }

    /// <summary> How far the head has gone back in the body's own directions, in metres: the body faces -Z, so back is the world's +Z. </summary>
    private static float HeadBack(FakeCharacter body) => SceneKit.Off(body, "j_kao").Z;

    private static void ReactsByDepthAndMovement(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.40f), 180f);
        var (world, a, b) = Scene(plugBody, body);
        var watch = new Steps(body, ("j_kao", 0), ("j_sebo_c", 0), ("j_asi_e_l", 0), ("j_asi_b_l", 0), ("iv_omanko", 0), ("j_f_face", 1), ("j_f_bero_03", 1));
        var tip = new Steps(plugBody, ("iv_ochinko_f", 0), ("j_kao", 0));
        void Sample()
        {
            watch.Sample();
            tip.Sample();
        }

        Glide(world, body, At, 0.40f, 0.12f, 2f, Sample);
        for (var k = 0; k < 180; k++)
        {
            world.Frame();
            Sample();
        }

        var shallow = b.React.Level;
        var shallowThigh = Turned(body, "j_asi_a_l");
        Glide(world, body, At, 0.12f, 0.02f, 1f, Sample);
        for (var k = 0; k < 180; k++)
        {
            world.Frame();
            Sample();
        }

        var deep = b.React.Level;
        var deepThigh = Turned(body, "j_asi_a_l");
        t.Check($"reacts: more the deeper it is, held still ({shallow:F2} with a fifth in, {deep:F2} nearly all the way)", shallow > 0.1f && deep > shallow * 1.4f);
        t.Check($"reacts: the thighs open, more the deeper ({shallowThigh:F2} then {deepThigh:F2} degrees; knee {-SceneKit.Off(body, "j_asi_b_l").X * 1000f:F1} mm out), and the hips tilt to meet it ({Turned(body, "j_kosi"):F2} degrees)",
            shallowThigh > 0.2f && deepThigh > shallowThigh && -SceneKit.Off(body, "j_asi_b_l").X > 0.002f && Turned(body, "j_kosi") > 0.3f);
        var (back, neck, toes) = (TurnedAgainst(body, "j_sebo_b", "j_sebo_a", 0), TurnedAgainst(body, "j_kubi", "j_sebo_b", 0), TurnedAgainst(body, "j_asi_e_l", "j_asi_d_l", 0));
        t.Check($"reacts: the back, the neck and the toes stay as the animation has them (back {back:F2}, neck {neck:F2}, toes {toes:F2} degrees), and held still the head is where the hips have gone along to, no further (head {HeadBack(body) * 1000f:F1} mm back, hips {b.Along.Z * 1000f:F1})",
            back < 0.1f && neck < 0.1f && toes < 0.1f && MathF.Abs(HeadBack(body) - b.Along.Z) < 0.0005f && b.Along.Length() <= LinkEngine.AlongMost + 1e-4f);
        t.Check($"reacts: the feet stay where they stand ({Vector3.Distance(body.WorldNow("j_asi_d_r"), SceneKit.Animated(body, "j_asi_d_r")) * 1000f:F1} mm)",
            Vector3.Distance(body.WorldNow("j_asi_d_r"), SceneKit.Animated(body, "j_asi_d_r")) < 0.04f);
        t.Check($"reacts: the plug's own body lightly ({a.React.Level:F2}), its head where its hips were pushed back to, no further (head {HeadBack(plugBody) * 1000f:F1} mm, hips {a.Along.Z * 1000f:F1})",
            a.React.Level > 0.02f && a.React.Level < deep * 0.6f && MathF.Abs(HeadBack(plugBody) - a.Along.Z) < 0.0005f && a.Along.Length() <= LinkEngine.AlongBackMost + 1e-4f);

        var most = 0f;
        for (var k = 0; k < 240; k++)
        {
            body.Place(At(0.06f - 0.04f * MathF.Cos(2f * MathF.PI * k / 60f)), 180f, 1f);
            world.Frame();
            Sample();
            most = MathF.Max(most, b.React.Level);
        }

        t.Check($"reacts: more again while it moves ({most:F2})", most > deep * 1.08f);
        t.Check($"reacts: never a jolt: at most {watch.Most * 1000f:F2} mm a frame ({watch.Where}), its pace changing by {watch.MostKick * 1000f:F2} mm at the most ({watch.KickWhere})", watch.Most < 0.003f && watch.MostKick < 0.0015f);
        t.Check($"reacts: and the plug follows without a jolt ({tip.MostKick * 1000f:F2} mm, {tip.KickWhere})", tip.MostKick < 0.002f && a.Plugs[0].Weight == 1f);

        using var plugBody2 = PlugBody(Vector3.Zero, 0f);
        using var body2 = Body(At(0.12f), 180f);
        var (world2, _, b2) = Scene(plugBody2, body2);
        world2.Run(240);
        var shivered = false;
        var shaking = new Steps(body2, ("j_kao", 0), ("j_sebo_c", 0));
        for (var k = 0; k < 20; k++)
        {
            body2.Place(At(0.12f - 0.10f * k / 19f), 180f, 1f);
            world2.Frame();
            shivered |= b2.React.Shiver > 0f;
        }

        for (var k = 0; k < 60; k++)
        {
            world2.Frame();
            shaking.Sample();
            shivered |= b2.React.Shiver > 0f;
        }

        t.Check($"reacts: a quick deep entry shivers, and the shiver is over within a second, without a jolt ({shaking.MostKick * 1000f:F2} mm)", shivered && b2.React.Shiver == 0f && shaking.MostKick < 0.0015f);

        Glide(world, body, At, 0.06f - 0.04f * MathF.Cos(2f * MathF.PI * 239f / 60f), 0.40f, 1.5f);
        world.Run(150);
        t.Check("reacts: taken out, both bodies settle to just as the animation has them", b.React.Level == 0f && a.React.Level == 0f && body.PoseIsUntouched(out _) && plugBody.PoseIsUntouched(out _)
            && world.Notes.Any(n => n.Contains("Brio reacts to being entered")) && world.Notes.Any(n => n.Contains("Brio has settled")));
    }

    private static void ReactionsStopForEmotes(T t)
    {
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.03f), 180f);
        var (world, a, b) = Scene(plugBody, body);
        world.Run(240);
        var level = b.React.Level;
        var thigh = Turned(body, "j_asi_a_l");
        t.Check($"emote: reacting to begin with ({level:F2}, thighs {thigh:F2} degrees open)", level > 0.2f && thigh > 0.5f);

        var watch = new Steps(body, ("j_kao", 0), ("j_asi_e_l", 0), ("j_sebo_c", 0), ("iv_omanko", 0));
        b.Emoting = true;
        var frames = 0;
        while (frames < 150 && b.React.Level > 0f)
        {
            world.Frame();
            watch.Sample();
            frames++;
        }

        world.Frame();
        t.Check($"emote: while it plays the reactions are gone within {frames} frames, the plug staying in",
            frames is > 3 and < 60 && HeadBack(body) == 0f && Turned(body, "j_asi_e_l") == 0f && a.Plugs[0].Depth > 0.05f);
        world.Run(60);
        b.Emoting = false;
        for (var k = 0; k < 120; k++)
        {
            world.Frame();
            watch.Sample();
        }

        t.Check($"emote: after it they come back ({b.React.Level:F2}), at most {watch.Most * 1000f:F2} mm a frame either way, the pace changing by {watch.MostKick * 1000f:F2} mm ({watch.KickWhere})",
            b.React.Level > level * 0.8f && watch.Most < 0.005f && watch.MostKick < 0.0015f);
    }

    private static void ReactSwitchAndStrength(T t)
    {
        float ThighWith(Action<CharacterSetup> setUp)
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Body(At(0.03f), 180f);
            var (world, _, _) = Scene(plugBody, body, setUp);
            world.Run(240);
            return Turned(body, "j_asi_a_l");
        }

        var usual = ThighWith(_ => { });
        var half = ThighWith(setup => setup.ReactStrength = 0.5f);
        var off = ThighWith(setup => setup.Reacts = false);
        t.Check($"reacts: half the strength is about half as far ({usual:F2} then {half:F2} degrees), off is nothing ({off:F3} degrees)",
            half > usual * 0.4f && half < usual * 0.6f && off == 0f);
    }

    private static void NothingWithoutAdultContent(T t)
    {
        foreach (var why in new[] { "adult content off", "a body that takes no part" })
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Body(At(0.40f), 180f);
            var (world, _, b) = Scene(plugBody, body, setup => PartTemplates.Set(setup, PartTemplates.Mouth, true));
            world.Engine.AllowAdult = why != "adult content off";
            b.NoAdult = why == "a body that takes no part";
            var still = true;
            var frame = 0;
            Walk(world, body, At, 0.40f, 0.0f, 0.004f, () =>
            {
                frame++;
                still &= body.PoseIsUntouched(out _) && plugBody.PoseIsUntouched(out _);
            });
            for (var k = 0; k < 120; k++)
            {
                body.Place(At(0.04f + 0.04f * MathF.Cos(k * 0.2f)), 180f, 1f);
                world.Frame();
                still &= body.PoseIsUntouched(out _) && plugBody.PoseIsUntouched(out _) && world.Engine.Impacts.Count == 0;
            }

            t.Check($"adult: with {why}, nothing opens, bulges, jiggles or reacts", still && b.React.Level == 0f && b.Sockets.All(s => s.Enter.Open == 0f && s.Enter.Bulge == 0f));
        }
    }

    /// <summary> A posing tool that keeps the pose: nothing piles up. </summary>
    private static void KeptPoseAndSwitchingOff(T t)
    {
        foreach (var kept in new[] { true, false })
        {
            var how = kept ? "kept pose" : "rebuilt pose";
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Body(At(0.03f), 180f);
            var (world, a, b) = Scene(plugBody, body);
            world.Regenerate = !kept;
            world.Run(300);
            var names = new[] { "j_sebo_c", "j_asi_e_l", "iv_omanko", "iv_inshin_l", "ya_fukubu_phys", "iv_ochinko_f" };
            var early = names.Select(n => (n == "iv_ochinko_f" ? plugBody : body).Now(n)).ToArray();
            var worstName = string.Empty;
            world.Run(600);
            var worst = 0f;
            for (var i = 0; i < names.Length; i++)
            {
                var now = (names[i] == "iv_ochinko_f" ? plugBody : body).Now(names[i]);
                var change = Vector3.Distance(now.Pos, early[i].Pos) + Vector3.Distance(now.Scale, early[i].Scale);
                if (change > worst)
                    (worst, worstName) = (change, names[i]);
            }

            t.Check($"{how}: reacting and open, ten seconds more change nothing (worst {worst:E1}, {worstName})", b.React.Level > 0.2f && b.Sockets[0].Enter.Open > 0.5f && worst < 1e-5f);

            world.Enabled = false;
            var frames = 0;
            var watch = new Steps(body, ("j_kao", 0), ("j_asi_e_l", 0), ("iv_omanko", 0));

            var belly = new Steps(body, ("ya_fukubu_phys", 0));
            while (world.Engine.HasWeight && frames++ < 600)
            {
                world.Frame();
                watch.Sample();
                belly.Sample();
            }

            world.Frame();
            t.Check($"{how}: switched off it all fades within {frames} frames, at most {watch.Most * 1000f:F2} mm a frame (the belly's skin {belly.Most * LinkEngine.BellyCarry * 1000f:F2}), and leaves no trace",
                frames is > 5 and < 180 && watch.Most < 0.004f && belly.Most * LinkEngine.BellyCarry < 0.004f && body.PoseIsUntouched(out _) && plugBody.PoseIsUntouched(out _));
        }
    }

    private static void SettingsTravel(T t)
    {
        var mine = CharacterSetup.CreateDefault("Me");
        PartTemplates.Set(mine, PartTemplates.Mouth, true);
        mine.Reacts = false;
        mine.ReactStrength = 0.4f;
        mine.Sockets![0].AutoOpen = false;
        mine.Sockets[0].Bulge = false;
        mine.Sockets[1].BulgeSize = 1.7f;
        mine.Sockets[1].BulgeStays = 0.2f;
        mine.Sockets[2].Impacts = false;
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine), out var sent, out _);
        t.Check("settings: a pair gets them all", ok && !sent.Reacts && MathF.Abs(sent.ReactStrength - 0.4f) < 1e-6f && !sent.Sockets![0].AutoOpen && !sent.Sockets[0].Bulge
                                                   && MathF.Abs(sent.Sockets[1].BulgeSize - 1.7f) < 1e-6f && MathF.Abs(sent.Sockets[1].BulgeStays - 0.2f) < 1e-6f && !sent.Sockets[2].Impacts && sent.Sockets[1].AutoOpen && sent.Sockets[1].Impacts);
        ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine, adult: false), out var everyday, out _);
        t.Check("settings: with adult content off no socket goes out at all", ok && everyday.Sockets!.Count == 0);

        // None of them as usual before they are taken out: the usual ones can only be back if they were really gone.
        var later = CharacterSetup.CreateDefault("Old");
        (later.Reacts, later.ReactStrength) = (false, 0.4f);
        foreach (var socket in later.Sockets!)
            (socket.AutoOpen, socket.Bulge, socket.BulgeSize, socket.BulgeStays, socket.Impacts) = (false, false, 1.7f, 0.2f, false);
        var old = Strip(ShareCode.EncodeForPairs(later), "Reacts", "ReactStrength", "AutoOpen", "Bulge", "BulgeSize", "BulgeStays", "Impacts");
        ok = ShareCode.TryDecode(old, out var before, out _);
        t.Check("settings: a setup from before them has everything on", ok && before.Reacts && before.ReactStrength == 1f && before.Sockets!.Count == 2
            && before.Sockets.All(s => s.AutoOpen && s.Bulge && s.BulgeSize == 1f && s.BulgeStays == CharacterSetup.UsualBulgeStays && s.Impacts));

        var odd = new CharacterSetup { ReactStrength = float.NaN, Sockets = [new SocketSetup { Bone = "iv_omanko", BulgeSize = 9f, BulgeStays = 9f }, new SocketSetup { Bone = "iv_koumon", BulgeSize = -1f, BulgeStays = float.NaN }] };
        odd.Sanitize();
        t.Check("settings: values that make no sense are put right", odd.ReactStrength == 1f && odd.Sockets![0].BulgeSize == CharacterSetup.MaxBulgeSize && odd.Sockets[1].BulgeSize == 0f
            && odd.Sockets[0].BulgeStays == 1f && odd.Sockets[1].BulgeStays == CharacterSetup.UsualBulgeStays);

        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.03f), 180f);
        var (world, _, b) = Scene(plugBody, body);
        b.Kin = Kin.Pair;
        b.Setup = sent;
        world.Run(240);
        t.Check("settings: a pair's body set not to react does not, nor its front socket open by itself",
            b.React.Level == 0f && HeadBack(body) == 0f && Spread(body, "iv_inshin_l", "iv_inshin_r") == 0f && SceneKit.Off(body, "iv_fukubu_phys").Length() == 0f);
    }

    /// <summary> The same code with these settings taken out, as a plugin from before them would have sent it. </summary>
    private static string Strip(string code, params string[] names)
    {
        var packed = Convert.FromBase64String(code["ENT1:".Length..]);
        using var input = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
        using var json = new MemoryStream();
        input.CopyTo(json);
        var node = JsonNode.Parse(json.ToArray())!.AsObject();
        void Drop(JsonObject o)
        {
            foreach (var name in names)
                o.Remove(name);
        }

        Drop(node);
        foreach (var socket in node["Sockets"]!.AsArray())
            Drop(socket!.AsObject());

        var bytes = Encoding.UTF8.GetBytes(node.ToJsonString());
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            deflate.Write(bytes, 0, bytes.Length);
        return "ENT1:" + Convert.ToBase64String(output.ToArray());
    }
}
