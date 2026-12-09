using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary>
/// The mouth face switched on while a plug is already in the mouth: by its own switch, by intimate mode's switch (the
/// engine's MouthFaces), or by a pair's setup arriving with it on. The face eases in rather than at once, and the face,
/// the jaw and the plug stay under the same bars as when the plug comes in, at 30, 60 and 144 frames a second.
/// </summary>
internal static partial class EnteringTests
{
    /// <summary> How the mouth face comes on while the plug is in. </summary>
    internal enum MouthOn
    {
        OwnSwitch,
        IntimateSwitch,
        PairSetup,
    }

    /// <summary> What one switch-on showed from the moment it was switched: face bones, jaw, plug, and how much of the mouth face showed when. </summary>
    private readonly record struct SwitchedOn(float Speed, float Kick, float Jaw, float PlugKick, float AtTenth, float AtHalf, float AtTwo, float Depth);

    private static SwitchedOn MouthSwitchedOn(MouthOn how, float fps)
    {
        var (world, a, b, plugBody, face) = MouthScene(1.2f, s => s.MouthFace = how == MouthOn.IntimateSwitch);
        using var keepPlug = plugBody;
        using var keepFace = face;
        var dt = 1f / fps;
        if (how == MouthOn.IntimateSwitch)
            world.Engine.MouthFaces = false;
        if (how == MouthOn.PairSetup)
            b.Kin = Kin.Pair;

        MouthGlide(world, face, 0.40f, 0.09f, 1.5f, fps);
        world.Run((int)fps, dt);
        var depth = a.Plugs[0].Depth;

        var last = new Dictionary<string, (Vector3 Off, Vector3 Velocity)>();
        float speed = 0f, kick = 0f, jawSpeed = 0f, lastJaw = Jaw(face);
        var frames = 0;
        var plug = new Steps(plugBody, ShaftBones.Select(n => (n, 0)).ToArray());
        void Sample()
        {
            foreach (var name in MouthWatched)
            {
                var off = FaceMoved(face, name);
                if (last.TryGetValue(name, out var was))
                {
                    var velocity = (off - was.Off) / dt;
                    speed = MathF.Max(speed, velocity.Length());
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
            plug.Sample();
            frames++;
        }

        Sample();
        world.Frame(dt);
        Sample();
        switch (how)
        {
            case MouthOn.OwnSwitch:
                b.Setup.MouthFace = true;
                break;
            case MouthOn.IntimateSwitch:
                world.Engine.MouthFaces = true;
                break;
            case MouthOn.PairSetup:
                ShareCode.TryDecode(ShareCode.EncodeForPairs(b.Setup), out var sent, out _);
                sent.MouthFace = true;
                sent.Reacts = false;
                b.Setup = sent;
                break;
        }

        float atTenth = 0f, atHalf = 0f;
        var total = (int)(2f * fps);
        for (var k = 1; k <= total; k++)
        {
            world.Frame(dt);
            Sample();
            if (k == (int)MathF.Round(0.1f * fps))
                atTenth = MouthOf(b).Enter.Mouth;
            if (k == (int)MathF.Round(0.5f * fps))
                atHalf = MouthOf(b).Enter.Mouth;
        }

        return new SwitchedOn(speed, kick, jawSpeed, plug.MostKick / (dt * dt), atTenth, atHalf, MouthOf(b).Enter.Mouth, depth);
    }

    private static void MouthSwitchedOnWhileIn(T t)
    {
        foreach (var how in new[] { MouthOn.OwnSwitch, MouthOn.IntimateSwitch, MouthOn.PairSetup })
        {
            var rows = new[] { 30f, 60f, 144f }.Select(fps => (Fps: fps, Run: MouthSwitchedOn(how, fps))).ToArray();
            var text = string.Join("; ", rows.Select(r => FormattableString.Invariant(
                $"{r.Fps:F0} fps: face {r.Run.Speed * 100f:F1} cm/s, {r.Run.Kick:F1} m/s2, jaw {r.Run.Jaw:F0} deg/s, plug {r.Run.PlugKick:F1} m/s2; shown {r.Run.AtTenth:F2} at 0.1 s, {r.Run.AtHalf:F2} at 0.5 s, {r.Run.AtTwo:F2} at 2 s")));
            t.Check($"mouth{FaceWord}, switched on while in ({how}, the plug {Cm(rows[0].Run.Depth)} cm in): it eases in and stays under the bars at every frame rate ({text})",
                rows.All(r => r.Run.Depth > 0.02f && r.Run.Speed < 0.3f && r.Run.Kick < 6f && r.Run.Jaw < 160f && r.Run.AtTenth < 0.35f && r.Run.AtHalf > 0.8f && r.Run.AtTwo > 0.99f)
                && rows.Max(r => r.Run.Kick) < 1.5f * rows.Min(r => r.Run.Kick) + 0.5f && rows.Max(r => r.Run.PlugKick) < 1.5f * rows.Min(r => r.Run.PlugKick) + 0.5f);
        }
    }
}
