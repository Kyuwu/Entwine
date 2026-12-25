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
