using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// The mouth face without steps: the shaft through deep strokes, and the face as the plug leaves the mouth while deep
/// (adult content switched off, the plug switched off, pulled out fast). Each against the same with the mouth face off.
/// </summary>
internal static partial class EnteringTests
{
    private static readonly string[] ShaftBones = ["iv_ochinko_a", "iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f"];

    /// <summary> Deep strokes, from 10 cm away to all the way in at 1.5 Hz: the quickest change of speed of any bone of the plug, in m/s2, and where. </summary>
    private static (float Kick, string Where) ShaftKick(float girth, bool mouthFace, float fps, float seconds = 4f)
    {
        var (world, a, b, plugBody, face) = MouthScene(girth, s => s.MouthFace = mouthFace);
        using var keepPlug = plugBody;
        using var keepFace = face;
        var dt = 1f / fps;
        MouthGlide(world, face, 0.40f, 0.10f, 1.5f, fps);
        world.Run((int)fps, dt);
        var steps = new Steps(plugBody, ShaftBones.Select(n => (n, 0)).ToArray());
        var frames = (int)MathF.Round(seconds * fps);
        for (var k = 1; k <= frames; k++)
        {
            face.Place(FaceMouthAt(0.10f + (DeepIn - 0.10f) * 0.5f * (1f - MathF.Cos(2f * MathF.PI * 1.5f * k * dt))), 180f, 1f);
            world.Frame(dt);
            steps.Sample();
        }

        return (steps.MostKick / (dt * dt), steps.KickWhere);
    }

    /// <summary> How the plug leaves the mouth while 7 cm in. </summary>
    internal enum Leaves
    {
        AdultOff,
        PlugOff,
        PulledOut,
    }

    /// <summary> A 1.4 plug held 7 cm in, then it leaves: the quickest change of speed of a face bone (m/s2) and the fastest jaw (deg/s) from then on. </summary>
    private static (float Kick, float Jaw, float Depth) FaceAsItLeaves(Leaves how, bool mouthFace, float fps)
    {
        var (world, a, b, plugBody, face) = MouthScene(1.4f, s => s.MouthFace = mouthFace);
        using var keepPlug = plugBody;
        using var keepFace = face;
        var dt = 1f / fps;
        MouthGlide(world, face, 0.40f, 0.05f, 1.5f, fps);
        world.Run((int)(2f * fps), dt);
        var depth = a.Plugs[0].Depth;
        var last = new Dictionary<string, (Vector3 Off, Vector3 Velocity)>();
        float kick = 0f, jawSpeed = 0f, lastJaw = Jaw(face);
        var frames = 0;
        void Sample()
        {
            foreach (var name in MouthWatched)
            {
                var off = FaceMoved(face, name);
                if (last.TryGetValue(name, out var was))
                {
                    var velocity = (off - was.Off) / dt;
                    if (frames > 1)
                        kick = MathF.Max(kick, (velocity - was.Velocity).Length() / dt);
                    last[name] = (off, velocity);
                }
                else
                {
                    last[name] = (off, Vector3.Zero);
                }
            }

            var jaw = Jaw(face);
            jawSpeed = MathF.Max(jawSpeed, MathF.Abs(jaw - lastJaw) / dt);
            lastJaw = jaw;
            frames++;
        }

        Sample();
        world.Frame(dt);
        Sample();
        switch (how)
        {
            case Leaves.AdultOff:
                world.Engine.AllowAdult = false;
                break;
            case Leaves.PlugOff:
                a.Setup.Plugs![0].Enabled = false;
                break;
        }

        if (how == Leaves.PulledOut)
            MouthGlide(world, face, 0.05f, 0.40f, 0.25f, fps, Sample);

        for (var k = 0; k < (int)(2f * fps); k++)
        {
            world.Frame(dt);
            Sample();
        }

        return (kick, jawSpeed, depth);
    }


    private static void MouthRound(T t)
    {
        // Deep strokes: the plug's shaft no less smooth with the mouth face on than with it off.
        var strokes = new List<string>();
        var smooth = true;
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            var (on, off) = (ShaftKick(1f, true, fps), ShaftKick(1f, false, fps));
            strokes.Add($"{fps:F0} fps: {on.Kick:F1} m/s2 on ({on.Where}), {off.Kick:F1} off");
            smooth &= on.Kick <= 1.2f * off.Kick;
        }

        t.Check($"mouth{FaceWord}, round: deep strokes, from 10 cm away to all the way in at 1.5 Hz: the plug's quickest change of speed with the mouth face on is at most 1.2 times that with it off ({string.Join("; ", strokes)})", smooth);

        // The plug leaves while 9 cm in: the face closes from where it was, without a step.
        var leaves = new List<string>();
        var closes = true;
        foreach (var how in new[] { Leaves.AdultOff, Leaves.PlugOff, Leaves.PulledOut })
        {
            var (slow, fast) = (FaceAsItLeaves(how, true, 60f), FaceAsItLeaves(how, true, 144f));
            leaves.Add($"{how}: {slow.Kick:F1} and {fast.Kick:F1} m/s2, jaw {slow.Jaw:F0} and {fast.Jaw:F0} deg/s");
            closes &= how == Leaves.PulledOut
                ? fast.Kick < 10f && fast.Kick < 1.5f * slow.Kick + 1f && fast.Jaw < 160f
                : slow.Kick < 6f && fast.Kick < 6f && fast.Jaw < 160f;
        }

        t.Check($"mouth{FaceWord}, round: the plug leaves while deep, at 60 and 144 fps: the face closes without a step ({string.Join("; ", leaves)})", closes);
    }
}
