using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> The soft parts that move with the body's own motion. </summary>
internal static partial class EnteringTests
{
    public static void RunSway(T t)
    {
        SwayOffAndOn(t);
        SwaySameAtEveryRate(t);
        SwayWalking(t);
        SwayAmounts(t);
        SwayTravels(t);
        SwayOrPhysics(t);
    }

    /// <summary> The game's physics, and the physics mod in it, leaves alone what the body's own jiggle moves, and nothing else. </summary>
    private static void SwayOrPhysics(T t)
    {
        string Left(Action<CharacterSetup> setUp)
        {
            using var bobbing = new Bobbing(setUp);
            bobbing.Bob(0.2f, 60f, 0.02f, 2f);
            var bones = bobbing.Body.Partials[0].Bones;
            return string.Join(" ", bones.Where((_, i) => bobbing.Member.Editor!.IsOwnJiggle(i)).Select(b => b.Name[..^2]).Distinct().Order());
        }

        var (off, usual, chest, card) = (Left(s => s.Sway = false), Left(_ => { }), Left(s => s.SwayChest = 1f), Left(s => s.Jiggles = false));
        t.Check($"sway: switched off, the game's physics has every part ({off}; with the whole card off {card})", off == string.Empty && card == string.Empty);
        t.Check($"sway: switched on, it is left out of what that moves ({usual}), and the chest stays the game's until its own slider is up ({chest})", usual.Contains("iv_shiri") && !usual.Contains("j_mune") && chest.Contains("j_mune"));
    }

    /// <summary> One body alone whose whole pose bobs up and down, and what its soft bones did. </summary>
    private sealed class Bobbing : IDisposable
    {
        public readonly World World = new();
        public readonly FakeCharacter Body;
        public readonly Member Member;
        private readonly Vector3[] rest;
        public float Time;

        public Bobbing(Action<CharacterSetup>? setUp = null, bool soft = true)
        {
            Body = soft ? RueBody(Vector3.Zero, 180f)
                : new FakeCharacter(Vector3.Zero, 180f, 1f, new FakePartial().Add("n_root", -1, 0, 0, 0).Add("n_hara", 0, 0, 0.90f, 0).Add("j_kosi", 1, 0, 0.90f, 0).Add("j_sebo_a", 1, 0, 1.00f, 0));
            Member = World.Add(Body, "Brio");
            Member.Setup.Sway = true;
            setUp?.Invoke(Member.Setup);
            rest = Body.Partials[0].Bones.Select(b => b.Pos).ToArray();
        }

        /// <summary> Lets the pose bob for so long: this far up and down, so often a second. The furthest each of these bones got from where the pose has it. </summary>
        public float[] Bob(float seconds, float fps, float height, float hertz, params string[] bones)
        {
            var far = new float[bones.Length];
            var dt = 1f / fps;
            for (var k = 0; k < (int)MathF.Round(seconds * fps); k++)
            {
                Time += dt;
                Shift(new Vector3(0f, height * MathF.Sin(2f * MathF.PI * hertz * Time), 0f));
                World.Frame(dt);
                for (var i = 0; i < bones.Length; i++)
                    far[i] = MathF.Max(far[i], Off(bones[i]).Length());
            }

            return far;
        }

        public void Shift(Vector3 by)
        {
            var bones = Body.Partials[0].Bones;
            for (var i = 1; i < bones.Count; i++)
                bones[i].Pos = rest[i] + by;
        }

        /// <summary> How far a bone is from where the pose has it, in the body's own space. </summary>
        public Vector3 Off(string bone) => Body.Now(bone, 0).Pos - Body.Partials[0].Bones[Body.Partials[0].IndexOf(bone)].Pos;

        public void Dispose() => Body.Dispose();
    }

    private static void SwayOffAndOn(T t)
    {
        using (var off = new Bobbing(s => s.Sway = false))
        {
            var far = off.Bob(2f, 60f, 0.03f, 2.5f, "iv_shiri_l", "iv_daitai_phys_l", "iv_fukubu_phys", "j_mune_l");
            t.Check($"jiggle: switched off, nothing moves ({far.Max() * 1000f:F3} mm) and nothing is kept", far.Max() < 1e-6f && off.Member.Sway.Count == 0);
        }

        using var on = new Bobbing();
        var moved = on.Bob(3f, 60f, 0.03f, 2.5f, "iv_shiri_l", "iv_shiri_r", "iv_daitai_phys_l", "iv_fukubu_phys", "j_mune_l", "j_kosi");
        t.Check($"jiggle: a bobbing body's butt, thighs and belly move with it ({moved[0] * 1000f:F1}, {moved[2] * 1000f:F1} and {moved[3] * 1000f:F1} mm), both sides alike, and the log says which parts",
            moved[0] is > 0.003f and < 0.028f && moved[2] is > 0.001f and < 0.012f && moved[3] is > 0.001f and < 0.012f && MathF.Abs(moved[0] - moved[1]) < 1e-5f
            && on.World.Notes.Any(n => n.Contains("soft parts move with the body: chest, butt, thighs, belly", StringComparison.Ordinal)));
        t.Check($"jiggle: the chest stays the game's to begin with, and the hips are never moved ({moved[4] * 1000f:F3} and {moved[5] * 1000f:F3} mm)", moved[4] < 1e-6f && moved[5] < 1e-6f);

        on.Shift(Vector3.Zero);
        var after = new List<float>();
        for (var k = 0; k < 240; k++)
        {
            on.World.Frame();
            after.Add(on.Off("iv_shiri_l").Length());
        }

        t.Check($"jiggle: when the body stops, it swings out and comes to rest ({after[6] * 1000f:F2} mm just after, {after[^1] * 1000f:F4} mm four seconds on)", after[6] > 0.0005f && after[^1] < 2e-6f);

        on.Bob(1f, 60f, 0.03f, 2.5f);
        on.World.Enabled = false;
        var (last, jump) = (on.Off("iv_shiri_l"), 0f);
        for (var k = 0; k < 240 && on.World.Engine.HasWeight; k++)
        {
            on.Shift(Vector3.Zero);
            on.World.Frame();
            (jump, last) = (MathF.Max(jump, (on.Off("iv_shiri_l") - last).Length()), on.Off("iv_shiri_l"));
        }

        t.Check($"jiggle: switched off in the middle, it swings out with no jump ({jump * 1000f:F2} mm in a frame at the most) and then nothing is kept",
            jump < 0.004f && on.Member.Sway.Count == 0 && !on.World.Engine.HasWeight);

        using var firm = new Bobbing(s => s.Give = 0f);
        t.Check("jiggle: a body set to firm does not move", firm.Bob(2f, 60f, 0.03f, 2.5f, "iv_shiri_l")[0] < 1e-6f);

        using var small = new Bobbing();
        small.Member.NoAdult = true;
        t.Check("jiggle: a body that takes no part in anything for adults does not move", small.Bob(2f, 60f, 0.03f, 2.5f, "iv_shiri_l")[0] < 1e-6f);

        using var plain = new Bobbing(soft: false);
        var none = plain.Bob(1f, 60f, 0.03f, 2.5f, "j_kosi");
        var told = plain.World.Notes.Count(n => n.Contains("no soft bones", StringComparison.Ordinal));
        t.Check($"jiggle: a body with no soft bones is left alone, and the log says so once ({told} times, {plain.Member.Sway.Count} bones found)", none[0] < 1e-6f && plain.Member.Sway.Count == 0 && told == 1);
    }

    private static void SwaySameAtEveryRate(T t)
    {
        float Most(float fps)
        {
            using var body = new Bobbing();
            return body.Bob(3f, fps, 0.03f, 2.5f, "iv_shiri_l")[0];
        }

        var (slow, usual, fast) = (Most(30f), Most(60f), Most(144f));
        t.Check($"jiggle: the same at 30, 60 and 144 frames a second ({slow * 1000f:F2}, {usual * 1000f:F2} and {fast * 1000f:F2} mm)",
            MathF.Abs(slow / usual - 1f) < 0.12f && MathF.Abs(fast / usual - 1f) < 0.08f);

        float Hitch(float dt)
        {
            using var body = new Bobbing();
            body.Bob(1f, 60f, 0.03f, 2.5f);
            body.Shift(new Vector3(0f, 0.03f, 0f));
            body.World.Frame(dt);
            return body.Off("iv_shiri_l").Length();
        }

        t.Check($"jiggle: a long frame throws nothing far ({Hitch(0.1f) * 1000f:F1} mm after a tenth of a second)", Hitch(0.1f) < 0.03f);
    }

    private static void SwayWalking(T t)
    {
        (float Start, float Steady, float Along) Walk(float fps, float speed)
        {
            using var body = new Bobbing();
            body.World.Run(30, 1f / fps);
            var (start, steady, along, x, dt) = (0f, 0f, 0f, 0f, 1f / fps);
            for (var k = 0; k < (int)(3f * fps); k++)
            {
                x += speed * dt;
                body.Body.Place(new Vector3(x, 0f, 0f), 180f, 1f);
                body.World.Frame(dt);
                var off = body.Off("iv_shiri_l");
                if (k * dt < 0.6f && off.Length() > start)
                    (start, along) = (off.Length(), Vector3.Dot(Vector3.Transform(off, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI)), Vector3.UnitX));
                if (k * dt > 2.5f)
                    steady = MathF.Max(steady, off.Length());
            }

            return (start, steady, along);
        }

        var (start, steady, along) = Walk(60f, 6f);
        t.Check($"jiggle: setting off at a run, the butt stays behind for a moment ({start * 1000f:F1} mm, {along * 1000f:F1} mm of it against the way) and is back in place while running on ({steady * 1000f:F4} mm)",
            start is > 0.002f and < 0.028f && along < -0.002f && steady < 2e-5f);
        var (slow, fast) = (Walk(30f, 6f).Start, Walk(144f, 6f).Start);
        t.Check($"jiggle: setting off is the same at 30 and 144 frames a second ({slow * 1000f:F2} and {fast * 1000f:F2} mm against {start * 1000f:F2})", MathF.Abs(slow / start - 1f) < 0.15f && MathF.Abs(fast / start - 1f) < 0.1f);

        using var jumper = new Bobbing();
        jumper.World.Run(30);
        jumper.Body.Place(new Vector3(40f, 2f, -30f), 180f, 1f);
        var far = 0f;
        for (var k = 0; k < 60; k++)
        {
            jumper.World.Frame();
            far = MathF.Max(far, jumper.Off("iv_shiri_l").Length());
        }

        t.Check($"jiggle: a jump to another place moves nothing ({far * 1000f:F4} mm)", far < 1e-6f);
    }

    private static void SwayAmounts(T t)
    {
        float Most(Action<CharacterSetup> setUp, string bone = "iv_shiri_l", float hertz = 2.5f)
        {
            using var body = new Bobbing(setUp);
            return body.Bob(3f, 60f, 0.015f, hertz, bone)[0];
        }

        var (half, whole, twice) = (Most(s => s.SwayButt = 0.5f), Most(_ => { }), Most(s => s.SwayButt = 2f));
        t.Check($"jiggle: the amount of a part scales it ({half * 1000f:F2}, {whole * 1000f:F2} and {twice * 1000f:F2} mm at 50, 100 and 200 %), and 0 is off",
            half < whole * 0.62f && twice > whole * 1.4f && Most(s => s.SwayButt = 0f) < 1e-6f);
        var chest = Most(s => s.SwayChest = 1f, "j_mune_l");
        t.Check($"jiggle: the chest moves when asked to ({chest * 1000f:F2} mm)", chest > 0.001f);
        var (firm, heavy) = (Most(s => s.SwayFeel = SwayFeel.Firm), Most(s => s.SwayFeel = SwayFeel.Heavy));
        t.Check($"jiggle: firm moves less than soft, heavy more ({firm * 1000f:F2}, {whole * 1000f:F2} and {heavy * 1000f:F2} mm)", firm < whole * 0.8f && heavy > whole * 1.15f);
        var softer = Most(s => s.Give = 1.5f);
        t.Check($"jiggle: a softer body moves more ({softer * 1000f:F2} mm against {whole * 1000f:F2})", softer > whole * 1.2f);
    }

    private static void SwayTravels(T t)
    {
        var mine = CharacterSetup.CreateDefault("Mine");
        (mine.Sway, mine.SwayChest, mine.SwayButt, mine.SwayThighs, mine.SwayBelly, mine.SwayFeel) = (true, 0.4f, 1.6f, 0.8f, 0.2f, SwayFeel.Heavy);
        var ok = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine, adult: false), out var sent, out _);
        t.Check("jiggle, pairs: the switch, the amounts and the feel go to pairs", ok && sent!.Sway && MathF.Abs(sent.SwayChest - 0.4f) < 1e-4f && MathF.Abs(sent.SwayButt - 1.6f) < 1e-4f
            && MathF.Abs(sent.SwayThighs - 0.8f) < 1e-4f && MathF.Abs(sent.SwayBelly - 0.2f) < 1e-4f && sent.SwayFeel == SwayFeel.Heavy);

        var old = Strip(ShareCode.EncodeForPairs(mine), "Sway", "SwayChest", "SwayButt", "SwayThighs", "SwayBelly", "SwayFeel");
        ok = ShareCode.TryDecode(old, out var before, out _);
        t.Check("jiggle, pairs: a setup from before it has it off", ok && !before!.Sway && before.SwayButt == 1f && before.SwayChest == 0f);

        var odd = new CharacterSetup { SwayButt = 40f, SwayThighs = float.NaN, SwayChest = -3f, SwayFeel = (SwayFeel)9, Bend = (BendPose)7 };
        odd.Sanitize();
        t.Check("jiggle, pairs: amounts are kept in range, an unknown feel is soft and an unknown way of bending neutral",
            odd.SwayButt == CharacterSetup.MaxSway && odd.SwayThighs == 1f && odd.SwayChest == 0f && odd.SwayFeel == SwayFeel.Soft && odd.Bend == BendPose.Neutral);
    }
}
