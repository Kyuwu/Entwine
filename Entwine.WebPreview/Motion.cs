using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Tests;

namespace Entwine.WebPreview;

/// <summary> What a body on the stage does by itself, as the game's animation would: the pose the engine then changes. </summary>
internal enum Doing
{
    Stand,
    Wave,
    Dance,
    Kneel,
}

/// <summary> Makes the pose of one body for each frame, from a few turns per bone. </summary>
internal sealed class Motion
{
    private readonly FakeCharacter body;
    private readonly Vector3[][] rest;
    private readonly Dictionary<string, Quaternion> turns = new();
    private readonly Dictionary<string, Quaternion> shown = new();
    private Vector3 lift, liftShown;

    /// <summary> How fast it walks just now, in metres a second, and how far along its step it is, in turns. </summary>
    public float Speed;
    private float stride, walk, clock, since;

    public Doing Doing { get; private set; }

    public Motion(FakeCharacter body, float start)
    {
        this.body = body;
        clock = start;
        rest = new Vector3[body.Partials.Length][];
        for (var p = 0; p < rest.Length; p++)
            rest[p] = body.Partials[p].Bones.ConvertAll(b => b.Pos).ToArray();
    }

    public void Do(Doing what)
    {
        if (Doing != what)
            (Doing, since) = (what, 0f);
    }

    /// <summary> It plays an emote that ends by itself: its hands are its own that long. </summary>
    public bool Emoting => Doing == Doing.Wave;

    private static Quaternion About(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * MathF.PI / 180f);

    private void Turn(string bone, float x, float y, float z) => turns[bone] = About(Vector3.UnitY, y) * About(Vector3.UnitX, x) * About(Vector3.UnitZ, z);

    public void Frame(float dt)
    {
        clock += dt;
        since += dt;
        if (Doing == Doing.Wave && since > 2.6f)
            Do(Doing.Stand);

        walk += (Math.Clamp(Speed / 0.9f, 0f, 1f) - walk) * (1f - MathF.Exp(-dt * 9f));
        stride = (stride + dt * (0.35f + 0.62f * Speed)) % 1f;

        turns.Clear();
        lift = Vector3.Zero;
        Stand();
        switch (Doing)
        {
            case Doing.Wave: Wave(); break;
            case Doing.Dance: Dance(); break;
            case Doing.Kneel: Kneel(); break;
        }

        if (walk > 0.01f)
            Walk(walk);

        // From one pose to the next in about a third of a second.
        var share = 1f - MathF.Exp(-dt * 11f);
        foreach (var partial in body.Partials)
        {
            foreach (var bone in partial.Bones)
            {
                var want = turns.GetValueOrDefault(bone.Name, Quaternion.Identity);
                shown[bone.Name] = shown.TryGetValue(bone.Name, out var was) ? Quaternion.Normalize(Quaternion.Slerp(was, want, share)) : want;
            }
        }

        liftShown += (lift - liftShown) * share;
        Write();
    }

    private static float Wave(float turns) => MathF.Sin(turns * MathF.Tau);

    private void Stand()
    {
        var breath = Wave(clock * 0.24f);
        var sway = Wave(clock * 0.09f);
        Turn("j_sebo_a", 0.4f * breath, 0f, 0.5f * sway);
        Turn("j_sebo_b", -1.1f * breath, 0f, 0f);
        Turn("j_kubi", 0.6f * breath, 0f, 0f);
        Turn("j_kao", 1.5f * Wave(clock * 0.07f + 0.3f), 4f * Wave(clock * 0.053f), 1.2f * sway);
        foreach (var (side, sign) in new[] { ("l", 1f), ("r", -1f) })
        {
            Turn($"j_ude_a_{side}", -1f + 0.6f * breath, 0f, sign * (2.5f + 0.5f * breath));
            Turn($"j_ude_b_{side}", -7f, 0f, 0f);
            Fingers(side, sign, 12f, 14f);
        }

        for (var k = 0; k < 5; k++)
            Turn($"n_sippo_{(char)('a' + k)}", (k < 2 ? -7f : 9f) + 1.5f * Wave(clock * 0.21f - k * 0.1f), 5f * Wave(clock * 0.17f - k * 0.13f), 0f);
    }

    /// <summary> An idle hand's fingers, a little closed toward the palm. </summary>
    private void Fingers(string side, float sign, float first, float second)
    {
        var step = 0f;
        foreach (var stem in new[] { "hito", "naka", "kusu", "ko" })
        {
            Turn($"j_{stem}_a_{side}", 0f, 0f, -sign * (first + step));
            Turn($"j_{stem}_b_{side}", 0f, 0f, -sign * (second + step));
            Turn($"iv_{stem}_c_{side}", 0f, 0f, -sign * second * 0.7f);
            step += 3f;
        }
    }

    private void Wave()
    {
        var up = Math.Clamp(MathF.Min(since / 0.35f, (2.6f - since) / 0.4f), 0f, 1f);
        Turn("j_sako_r", 0f, 0f, -10f * up);
        Turn("j_ude_a_r", -12f * up, 0f, -112f * up);
        Turn("j_ude_b_r", 0f, 0f, (-52f + 20f * Wave(since * 1.7f)) * up);
        Turn("j_te_r", 0f, -80f * up, 9f * Wave(since * 1.7f - 0.12f) * up);
        Fingers("r", -1f, 3f, 4f);
        Turn("j_kao", -3f, 0f, 6f * up);
        Turn("j_sebo_b", 0f, 0f, 3f * up);
    }

    private void Dance()
    {
        var beat = clock * 0.95f;
        var side = Wave(beat * 0.5f);
        var bounce = 0.5f - 0.5f * MathF.Cos(beat * MathF.Tau);
        lift = new Vector3(0.035f * side, -0.022f - 0.02f * bounce, 0f);
        Turn("j_kosi", 0f, 7f * side, 5f * side);
        Turn("j_sebo_a", 2f, -5f * side, -5f * side);
        Turn("j_sebo_b", 0f, -6f * side, -4f * side);
        Turn("j_kao", 3f * bounce, 6f * side, 6f * side);
        foreach (var (name, sign) in new[] { ("l", 1f), ("r", -1f) })
        {
            var swing = Wave(beat * 0.5f + (sign > 0f ? 0f : 0.5f));
            Turn($"j_ude_a_{name}", -28f - 16f * swing, 0f, sign * (14f + 6f * bounce));
            Turn($"j_ude_b_{name}", -78f - 14f * swing, 0f, 0f);

            // The knees give with the bounce, and the feet stay about where they are.
            var knee = 20f + 12f * bounce;
            Turn($"j_asi_a_{name}", -knee * 0.5f, -7f * side, -5f * side - 1.7f * side);
            Turn($"j_asi_b_{name}", knee, 0f, 0f);
            Turn($"j_asi_d_{name}", -knee * 0.5f, 0f, 1.7f * side);
        }
    }

    private void Kneel()
    {
        lift = new Vector3(0f, -0.70f, 0f);
        Turn("j_kosi", 0f, 0f, 0f);
        Turn("n_sippo_a", 32f, 6f * Wave(clock * 0.17f), 0f);
        Turn("n_sippo_b", 14f, 6f * Wave(clock * 0.17f - 0.13f), 0f);
        foreach (var (side, sign) in new[] { ("l", 1f), ("r", -1f) })
        {
            Turn($"j_asi_a_{side}", -78f, sign * 9f, 0f);
            Turn($"j_asi_b_{side}", 80f, 0f, 0f);
            Turn($"j_asi_c_{side}", 83f, 0f, 0f);
            Turn($"j_asi_d_{side}", 62f, 0f, 0f);
            Turn($"j_ude_a_{side}", -24f, 0f, sign * 1f);
            Turn($"j_ude_b_{side}", -46f, 0f, -sign * 8f);
        }
    }

    private void Walk(float much)
    {
        var step = Wave(stride);
        lift.Y -= 0.012f * much * MathF.Abs(step);
        void Mix(string bone, float x, float y, float z)
            => turns[bone] = Quaternion.Slerp(turns.GetValueOrDefault(bone, Quaternion.Identity), About(Vector3.UnitY, y) * About(Vector3.UnitX, x) * About(Vector3.UnitZ, z), much);

        Mix("j_kosi", 0f, -5f * step, 0f);
        Mix("j_sebo_b", 1.5f, 5f * step, 0f);
        foreach (var (side, sign) in new[] { ("l", 1f), ("r", -1f) })
        {
            var phase = stride + (sign > 0f ? 0f : 0.5f);
            var thigh = -24f * Wave(phase);

            // The knee bends while its leg comes forward.
            var knee = 6f + 46f * MathF.Pow(MathF.Max(0f, Wave(phase + 0.21f)), 1.5f);
            Mix($"j_asi_a_{side}", thigh - knee * 0.28f, 0f, 0f);
            Mix($"j_asi_b_{side}", knee, 0f, 0f);
            Mix($"j_asi_c_{side}", 0f, 0f, 0f);
            Mix($"j_asi_d_{side}", -thigh * 0.45f - knee * 0.4f, 0f, 0f);
            Mix($"j_ude_a_{side}", 17f * Wave(phase), 0f, sign * 3f);
            Mix($"j_ude_b_{side}", -13f + 5f * Wave(phase), 0f, 0f);
        }
    }

    /// <summary> Puts the turns on the bones: each is carried by the one it hangs on, the face and the hair by the head. </summary>
    private void Write()
    {
        var headAt = Vector3.Zero;
        var headTurn = Quaternion.Identity;
        var headRest = Vector3.Zero;
        for (var p = 0; p < body.Partials.Length; p++)
        {
            var bones = body.Partials[p].Bones;
            for (var i = 0; i < bones.Count; i++)
            {
                var bone = bones[i];
                var own = shown[bone.Name];
                if (bone.Parent >= 0)
                {
                    var above = bones[bone.Parent];
                    bone.Pos = above.Pos + Vector3.Transform(rest[p][i] - rest[p][bone.Parent], above.Rot);
                    bone.Rot = Quaternion.Normalize(above.Rot * own);
                }
                else if (p > 0)
                {
                    // The head's own turn is in the main skeleton already.
                    bone.Pos = headAt + Vector3.Transform(rest[p][i] - headRest, headTurn);
                    bone.Rot = headTurn;
                }
                else
                {
                    (bone.Pos, bone.Rot) = (rest[p][i], own);
                }

                if (p == 0 && bone.Name == "n_hara")
                    bone.Pos += liftShown;
                if (p == 0 && bone.Name == "j_kao")
                    (headAt, headTurn, headRest) = (bone.Pos, bone.Rot, rest[p][i]);
            }
        }
    }
}
