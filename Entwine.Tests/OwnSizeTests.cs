using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> A penis keeps its own size and length through animations that reshape it. </summary>
internal static class OwnSizeTests
{
    private static readonly string[] Chain = SurfaceRules.ShaftChain;

    private static float Off(FakeCharacter body, float wanted)
        => Chain.Max(name => Vector3.Distance(body.Now(name).Scale, new Vector3(wanted)));

    private static float LengthOf(FakeCharacter body)
        => Enumerable.Range(0, Chain.Length - 1).Sum(i => Vector3.Distance(body.Now(Chain[i]).Pos, body.Now(Chain[i + 1]).Pos));

    private static void Size(FakeCharacter body, float first, float last)
    {
        for (var i = 0; i < Chain.Length; i++)
            body.Rest(Chain[i]).Scale = new Vector3(i < Chain.Length - 2 ? first : last);
    }

    public static void Run(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        {
            using var body = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            var world = new World();
            var member = world.Add(body, "A");
            void For(float seconds, Action<float>? each = null)
            {
                for (var k = 0; k < seconds * fps; k++)
                {
                    each?.Invoke(k / fps);
                    world.Frame(1f / fps);
                }
            }

            Size(body, 1.3f, 1.3f);
            For(1f);
            var length = LengthOf(body);
            t.Check($"own size, {fps:F0} fps: with no animation it is shown as it is", Off(body, 1.3f) < 1e-3f && member.Size is { Known: true, Weight: 0f });

            member.InAnimation = true;
            For(1.5f, at => Size(body, 1.3f, 0.8f + 0.5f * MathF.Cos(at * 6f)));
            t.Check($"own size, {fps:F0} fps: an animation that makes the tip smaller and bigger again leaves it at its own size ({Off(body, 1.3f):F3} off)", Off(body, 1.3f) < 0.01f);

            // Stretched to one and a half times as long, by where its bones are.
            var at0 = body.Rest(Chain[0]).Pos;
            var places = Chain.Select(name => body.Rest(name).Pos).ToArray();
            for (var i = 0; i < Chain.Length; i++)
                body.Rest(Chain[i]).Pos = at0 + (places[i] - at0) * 1.5f;
            For(1.5f);
            t.Check($"own size, {fps:F0} fps: and stretched by an animation, in nobody, it keeps its length ({LengthOf(body) * 100f:F1} cm against {length * 100f:F1})", MathF.Abs(LengthOf(body) / length - 1f) < 0.02f);

            world.Engine.KeepOwnSize = false;
            Size(body, 1.3f, 0.6f);
            For(1.5f);
            t.Check($"own size, {fps:F0} fps: switched off it is as the animation has it", MathF.Abs(body.Now(Chain[^1]).Scale.X - 0.6f) < 1e-3f && LengthOf(body) > 1.4f * length);

            world.Engine.KeepOwnSize = true;
            member.InAnimation = false;
            Size(body, 1.1f, 1.1f);
            For(1f);
            member.InAnimation = true;
            Size(body, 1.1f, 0.5f);
            For(1f);
            t.Check($"own size, {fps:F0} fps: another size while no animation plays is its new own one", Off(body, 1.1f) < 0.01f);
        }

        using (var late = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        {
            // First seen in the middle of an animation, tiny at the tip all the while, one bone turned inside out.
            var world = new World();
            var member = world.Add(late, "A");
            member.InAnimation = true;
            Size(late, 1.4f, 0.4f);
            late.Rest(Chain[^1]).Scale = new Vector3(0.02f, -0.14f, 0.36f);
            for (var k = 0; k < 90; k++)
                world.Frame();
            t.Check($"own size: first seen in an animation with a tiny tip, the tip gets the size of the rest ({Off(late, 1.4f):F3} off)", Off(late, 1.4f) < 0.01f && member.Size is { Known: false });

            // Squashed one way all the while, the other two coming and going.
            using var flat = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            var flatWorld = new World();
            flatWorld.Add(flat, "B").InAnimation = true;
            for (var k = 0; k < 180; k++)
            {
                Size(flat, 1.1f, 1.1f);
                var wide = 0.8f + 0.3f * MathF.Sin(k * 0.1f);
                flat.Rest(Chain[^1]).Scale = new Vector3(0.49f, wide, wide);
                flatWorld.Frame();
            }

            t.Check($"own size: a tip squashed one way only gets that back too ({Off(flat, 1.1f):F3} off)", Off(flat, 1.1f) < 0.02f);
            world.Engine.AllowAdult = false;
            for (var k = 0; k < 5; k++)
                world.Frame();
            t.Check("own size: with adult content off nothing of it is touched", MathF.Abs(late.Now(Chain[^1]).Scale.Y + 0.14f) < 1e-3f);
        }

        OnPurpose(t);
        AnotherLook(t);
    }

    /// <summary> Looking another way in the middle of an emote: another size is taken over, on and off as well, and the same body drawn anew keeps the one it had. </summary>
    private static void AnotherLook(T t)
    {
        foreach (var fps in new[] { 30f, 60f, 144f })
        foreach (var known in new[] { true, false })
        foreach (var (what, to) in new[] { ("a smaller", 1f / 3f), ("a larger", 2f), ("the same", 1f) })
        {
            using var body = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            var world = new World();
            var member = world.Add(body, "A");
            member.Race = 1401;
            var clock = 0f;
            var own = 1.5f;
            void For(float seconds, bool shrinks = true)
            {
                for (var k = 0; k < seconds * fps; k++)
                {
                    clock += 1f / fps;
                    Size(body, own, shrinks && member.InAnimation ? own * (0.65f + 0.35f * MathF.Cos(clock * 9f)) : own);
                    world.Frame(1f / fps);
                }
            }

            var at = $"own size, {fps:F0} fps, {(known ? "seen standing" : "first seen in the emote")}, {what} look in the middle of it";
            member.InAnimation = !known;
            For(1f);
            member.InAnimation = true;
            For(1.5f);

            // Drawn anew, its clothes a few frames after, and Customize+ a moment after those: until then the size of before is still on it.
            member.Looks++;
            For(0.1f);
            member.Looks++;
            For(0.2f);
            own *= to;
            member.Looks++;
            For(3f);
            t.Check($"{at}: it has the size of the new one ({Off(body, own):F3} off)", Off(body, own) < 0.03f * own);
            t.Check($"{at}: the size seen before is {(to == 1f ? "kept" : "forgotten")}", member.Size!.Known == (known && to == 1f));
            world.Enabled = false;
            For(1f);
            world.Enabled = true;
            For(1f);
            t.Check($"{at}: switched off and on again it is the same size ({Off(body, own):F3} off)", Off(body, own) < 0.03f * own);
            member.InAnimation = false;
            For(1f);
            member.InAnimation = true;
            For(1f);
            t.Check($"{at}: the emote stopped and begun again, it is learned anew", member.Size is { Known: true } && Off(body, own) < 0.03f * own);
        }

        // Into group pose the body is a copy, held by a posing tool where the animation has it small: it keeps its size.
        using var posed = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        var pose = new World();
        var copy = pose.Add(posed, "A");
        Size(posed, 1.3f, 1.3f);
        pose.Run(60);
        copy.InAnimation = true;
        Size(posed, 1.3f, 0.5f);
        pose.Run(60);
        copy.Posed = true;
        for (var k = 0; k < 200; k++)
        {
            copy.Looks += k is 0 or 5 or 20 ? 1 : 0;
            pose.Frame();
        }

        t.Check($"own size: a copy for group pose keeps the size of the body it is of ({Off(posed, 1.3f):F3} off)", copy.Size is { Known: true } && Off(posed, 1.3f) < 0.01f);
    }

    /// <summary> Bodies made another size on purpose, or that no animation reshapes, stay as they are. </summary>
    private static unsafe void OnPurpose(T t)
    {
        static World Stage(FakeCharacter body, out Member member)
        {
            var world = new World();
            member = world.Add(body, "A");
            return world;
        }

        static float Largest(FakeCharacter body) => Chain.Max(name => body.Now(name).Scale.Length());

        // Made next to nothing by another plugin after it was seen in its usual size.
        using (var hidden = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        {
            var world = Stage(hidden, out var member);
            Size(hidden, 1.3f, 1.3f);
            world.Run(60);
            member.InAnimation = true;
            world.Run(60);
            member.InAnimation = false;
            Size(hidden, 0.02f, 0.02f);
            world.Run(60);
            member.InAnimation = true;
            world.Run(60);
            t.Check($"own size: hidden since, it does not come back with the next animation ({Largest(hidden):F2})", Largest(hidden) < 0.1f);
        }

        // Drawn anew as another body in the middle of an animation.
        using (var other = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        {
            var world = Stage(other, out var member);
            member.Race = 801;
            Size(other, 1.3f, 1.3f);
            world.Run(60);
            (member.InAnimation, member.Race) = (true, 1401);
            Size(other, 0.9f, 0.9f);
            world.Run(60);
            t.Check($"own size: another body is not given the size of the one before it ({Off(other, 0.9f):F3} off)", Off(other, 0.9f) < 0.01f);
        }

        // Customize+ shifts bones the way they are turned: its pieces get longer and shorter as it bends, the whole of it hardly.
        using (var shifted = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        {
            var world = Stage(shifted, out var member);
            var places = Chain.Select(name => shifted.Rest(name).Pos).ToArray();
            world.Run(60);
            member.InAnimation = true;
            var same = true;
            for (var k = 0; k < 120; k++)
            {
                for (var i = 0; i < Chain.Length; i++)
                    shifted.Rest(Chain[i]).Pos = places[i] + new Vector3(0f, 0f, i % 2 == 0 ? 0f : 0.004f * MathF.Sin(k * 0.05f));
                world.Frame();
                same &= shifted.PoseIsUntouched(out _);
            }

            t.Check("own size: pieces that get longer and shorter while the whole keeps its length are left as they are, to the bit", same);
        }

        // In group pose somebody makes its end larger with a posing tool, which holds the pose of an animation that has it tiny.
        foreach (var linked in new[] { false, true })
        {
            using var posed = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            var world = Stage(posed, out var member);
            world.Run(60);
            (member.InAnimation, member.Posed) = (true, true);
            Size(posed, 1f, 0.5f);
            for (var k = 0; k < 60; k++)
            {
                // It moves, as bodies in animations do, but the hips do not.
                posed.Rest("j_te_l").Pos.Y += 0.0005f;
                posed.Rest(Chain[^1]).Scale = new Vector3(0.6f + 0.1f * MathF.Cos(k * 0.2f));
                world.Frame();
            }

            var kept = Off(posed, 1f);
            world.Regenerate = false;
            if (linked)
                world.BeforeStep = () => member.Editor!.Set(member.Editor.Find("j_sebo_b"), new Xform(new Vector3(0f, 1.16f, 0f), Quaternion.Identity, Vector3.One));
            world.Run(30);
            t.Check($"own size: held by a posing tool{(linked ? ", with more of the body moved" : string.Empty)}, it is as large as before ({kept:F3} off, then {Off(posed, 1f):F3})", kept < 0.01f && Off(posed, 1f) < 0.01f);
            var pose = posed.Skel->PartialSkeletons[0].GetHavokPose(0);
            var end = posed.Partials[0].IndexOf(Chain[^1]);
            for (var k = 1; k <= 30; k++)
            {
                (pose->ModelPose.Data[end].Scale.X, pose->ModelPose.Data[end].Scale.Y, pose->ModelPose.Data[end].Scale.Z) = (1f + 0.02f * k, 1f + 0.02f * k, 1f + 0.02f * k);
                world.Frame();
            }

            world.Run(60);
            t.Check($"own size: made larger in a posing tool{(linked ? ", with more of the body moved" : string.Empty)}, it stays so ({posed.Now(Chain[^1]).Scale.X:F2})", MathF.Abs(posed.Now(Chain[^1]).Scale.X - 1.6f) < 0.01f);
        }

        // An animation of the Animations tab leaves every bone the size the game has it, so another size meanwhile is the body's own; only where its bones are is that animation's.
        using (var laid = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        {
            var world = Stage(laid, out var member);
            world.Run(60);
            var length = LengthOf(laid);
            (member.Laid, member.Animated) = (true, true);
            var places = Chain.Select(name => laid.Rest(name).Pos).ToArray();
            for (var i = 0; i < Chain.Length; i++)
                laid.Rest(Chain[i]).Pos = places[0] + (places[i] - places[0]) * 1.5f;
            world.Run(60);
            t.Check($"own size: stretched by an animation of the tab it keeps its length ({LengthOf(laid) * 100f:F1} cm against {length * 100f:F1})", MathF.Abs(LengthOf(laid) / length - 1f) < 0.02f);
            Size(laid, 1.4f, 0.8f);
            world.Frame();
            t.Check("own size: made another size during one of the tab, it shows at once", MathF.Abs(laid.Now(Chain[0]).Scale.X - 1.4f) < 1e-3f && MathF.Abs(laid.Now(Chain[^1]).Scale.X - 0.8f) < 1e-3f);
        }

        // Drawn anew as another body while an animation of the tab plays: where its bones are says nothing of its length then, and how long the last one was even less.
        using (var other = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        {
            var world = Stage(other, out var member);
            member.Race = 801;
            world.Run(60);
            var places = Chain.Select(name => other.Rest(name).Pos).ToArray();
            for (var i = 0; i < Chain.Length; i++)
                other.Rest(Chain[i]).Pos = places[0] + (places[i] - places[0]) * 1.5f;
            (member.Race, member.Laid, member.Animated) = (1401, true, true);
            world.Run(90);
            t.Check("own size: another body during an animation of the tab is not given the length of the one before it", member.Size is { Known: true } && other.PoseIsUntouched(out _));
        }

        // Entwine switched off in the middle of an animation: back to what that has, and not in one frame.
        using (var off = FakeCharacter.WithPlug(Vector3.Zero, 0f))
        {
            var world = Stage(off, out var member);
            world.Run(60);
            member.InAnimation = true;
            Size(off, 1f, 0.3f);
            world.Run(60);
            world.Enabled = false;
            var (last, most) = (off.Now(Chain[^1]).Scale.X, 0f);
            for (var k = 0; k < 60; k++)
            {
                world.Frame();
                most = MathF.Max(most, MathF.Abs(off.Now(Chain[^1]).Scale.X - last));
                last = off.Now(Chain[^1]).Scale.X;
            }

            t.Check($"own size: switched off it goes back softly ({most:F2} in a frame at the most), and then nothing is written any more", most < 0.15f && off.PoseIsUntouched(out _) && !world.Engine.HasWeight);
        }
    }

    /// <summary> "size-saved SCENE..": what the saved scenes' animations make of a penis, and what is shown of it. No name is printed. </summary>
    public static void OnSaved(string[] folders)
    {
        foreach (var folder in folders)
            EnteringTests.SizeOnSaved(folder);
    }
}

internal static partial class EnteringTests
{
    public static void SizeOnSaved(string folder)
    {
        using var stage = new SavedTogether(folder);
        foreach (var one in stage.All)
        {
            // In nobody: what a body makes thinner inside is not asked here.
            one.Member.InAnimation = true;
            foreach (var socket in one.Body.Setup.Sockets ?? [])
                socket.Enabled = false;
        }

        var chain = SurfaceRules.ShaftChain;
        static float Least(Vector3 v) => MathF.Min(v.X, MathF.Min(v.Y, v.Z));
        var least = stage.All.Select(_ => (Raw: 9f, Shown: 9f)).ToArray();
        for (var k = 0; k < 360; k++)
        {
            stage.Step(1f / 60f);
            for (var b = 0; b < stage.All.Count && k > 60; b++)
            {
                var (body, fake, member) = stage.All[b];
                if (member.Size == null || !stage.Now.From.Present[b] || !stage.Now.To.Present[b])
                    continue;

                var first = Least(fake.Rest(chain[1]).Scale);
                foreach (var name in chain.Skip(2))
                    least[b] = (MathF.Min(least[b].Raw, Least(fake.Rest(name).Scale) / first), MathF.Min(least[b].Shown, Least(fake.Now(name).Scale) / first));
            }
        }

        Console.WriteLine($"{Path.GetFileName(folder.TrimEnd('\\', '/'))}: smallest place against the second bone, in the animation -> shown: "
                          + string.Join(", ", least.Select((l, b) => l.Raw > 8f ? $"body {b + 1} -" : FormattableString.Invariant($"body {b + 1} {l.Raw:F2} -> {l.Shown:F2}"))));
    }
}
