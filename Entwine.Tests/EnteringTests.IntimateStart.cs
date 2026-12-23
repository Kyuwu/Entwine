using System;
using System.Linq;
using System.Numerics;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Tests;

/// <summary> Intimate mode begun and ended by what the real engine leaves on the made-up skeletons, through the bridge, frame by frame as the deformer does it. </summary>
internal static partial class EnteringTests
{
    private static string Num(float value, string format = "F2") => value.ToString(format, System.Globalization.CultureInfo.InvariantCulture);

    public static void RunIntimateStart(T t)
    {
        WhatCountsAsIn(t);
        WithOneKeptOut(t);
        foreach (var fps in new[] { 30f, 60f, 144f })
            BegunAndEndedByTheEngine(t, fps);
    }

    /// <summary> One that takes no part in anything for adults beside two that are joined changes nothing; in the arms of one of them, nothing stays in until it is gone. </summary>
    private static void WithOneKeptOut(T t)
    {
        foreach (var gives in new[] { true, false })
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Body(At(0.30f), 180f);
            var (world, a, b) = Scene(plugBody, body);
            Glide(world, body, At, 0.30f, 0.04f, 1.5f);
            world.Run(30);
            bool In() => LinkEngine.IntimateLinkOf(a).In && LinkEngine.IntimateLinkOf(b).In;
            var joined = In();
            var held = gives ? a : b;
            held.KeptOut = KeptOut.Near;
            world.Run(60);
            var near = In();
            held.KeptOut = KeptOut.With;
            world.Run(90);
            var with = LinkEngine.IntimateLinkOf(a).In || LinkEngine.IntimateLinkOf(b).In;
            held.KeptOut = KeptOut.No;
            world.Run(120);
            t.Check($"mode, one that takes no part: beside {(gives ? "the one who gives" : "the one who takes")} it goes on ({joined}, {near}), in their arms nothing stays in ({!with}), and gone it goes on again ({In()})", joined && near && !with && In());
        }
    }

    private static void WhatCountsAsIn(T t)
    {
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Body(At(0.30f), 180f);
            var (world, a, b) = Scene(plugBody, body);
            world.Run(30);
            var apart = LinkEngine.IntimateLinkOf(a).In || LinkEngine.IntimateLinkOf(b).In;
            Glide(world, body, At, 0.30f, 0.04f, 1.5f);
            world.Run(30);
            var gives = LinkEngine.IntimateLinkOf(a);
            var takes = LinkEngine.IntimateLinkOf(b);
            t.Check($"mode, in: a plug {Num(takes.Depth * 100f, "F1")} cm in a socket is in for both bodies, each in its part",
                !apart && gives is { In: true, Gives: true } && ReferenceEquals(gives.Partner, b) && takes is { In: true, Gives: false } && ReferenceEquals(takes.Partner, a) && takes.Depth > 0.05f);

            Glide(world, body, At, 0.04f, 0.145f, 1.5f);
            world.Run(30);
            var brush = LinkEngine.IntimateLinkOf(b);
            t.Check($"mode, in: a plug {Num(a.Plugs[0].Depth * 1000f, "F0")} mm in does not count", a.Plugs[0].Depth is > 0f and < IntimateWatch.InFrom && !brush.In && !LinkEngine.IntimateLinkOf(a).In);
        }

        {
            using var tongueBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
            using var body = Body(new Vector3(0, 0, 0.21f), 180f);
            var (world, a, b) = Scene(tongueBody, body, setup => PartTemplates.Set(setup, PartTemplates.Mouth, true));
            PartTemplates.Set(a.Setup, PartTemplates.Plug, false);
            PartTemplates.Set(a.Setup, PartTemplates.Tongue, true);
            world.Run(180);
            var tongue = a.Plugs.FirstOrDefault(p => p.Weight > 0f);
            t.Check($"mode, in: a tongue {Num((tongue?.Depth ?? 0f) * 1000f, "F0")} mm in a mouth does not count",
                tongue is { Depth: > 0f } && tongue.Setup.Template == PartTemplates.Tongue && !LinkEngine.IntimateLinkOf(a).In && !LinkEngine.IntimateLinkOf(b).In);
        }

        foreach (var small in new[] { "the one entered", "the one whose plug it is" })
        {
            using var plugBody = PlugBody(Vector3.Zero, 0f);
            using var body = Body(At(0.30f), 180f);
            var (world, a, b) = Scene(plugBody, body);
            (small == "the one entered" ? b : a).NoAdult = true;
            b.IsLocal = true;
            var state = new IntimateState();
            long micros = 0;
            var on = false;
            void Each()
            {
                micros += 16_667;
                var link = LinkEngine.IntimateLinkOf(b);
                state.Step(IntimateBridge.See(state, b, link, _ => true, _ => false, switches: true), link.Gives, micros, 1f / 60f);
                IntimateBridge.Bodies(state, world.Members, b);
                on |= state.Active || link.In;
            }

            Glide(world, body, At, 0.30f, 0.04f, 1.5f, Each);
            for (var k = 0; k < 300; k++)
            {
                world.Frame();
                Each();
            }

            t.Check($"mode, in: a body that takes no part in adult content, {small}: never", !on && !state.Active && state.Shown == 0f);
        }
    }

    private static void BegunAndEndedByTheEngine(T t, float fps)
    {
        var dt = 1f / fps;
        var frame = 1.5f * dt;
        using var plugBody = PlugBody(Vector3.Zero, 0f);
        using var body = Body(At(0.30f), 180f);
        using var third = Body(new Vector3(3f, 0f, 3f), 0f);
        var (world, a, b) = Scene(plugBody, body);
        var c = world.Add(third, "Cleo");
        b.IsLocal = true;

        var state = new IntimateState();
        var switches = true;
        double seconds = 0;
        float inAt = float.NaN, onAt = float.NaN, outAt = float.NaN, offAt = float.NaN;
        var othersHanded = false;
        var watchOut = false;
        Func<float, float> distance = _ => 0.30f;
        Func<Member, bool> drawn = member => !world.Away.Contains(world.Characters[world.Members.IndexOf(member)]);

        void Frame()
        {
            var link = LinkEngine.IntimateLinkOf(b);
            var seen = IntimateBridge.See(state, b, link, drawn, _ => false, switches);
            var was = state.Active;
            state.Step(seen, link.Gives, (long)Math.Round(seconds * 1_000_000.0), dt);
            IntimateBridge.Bodies(state, world.Members, b);
            othersHanded |= !c.Climax.Equals(default(ClimaxBody));

            var now = (float)seconds;
            if (seen.In && float.IsNaN(inAt))
                inAt = now;
            if (!seen.In && watchOut && float.IsNaN(outAt))
                outAt = now;
            if (state.Active && !was && float.IsNaN(onAt))
                onAt = now;
            if (!state.Active && was)
                offAt = now;

            body.Place(At(distance((float)seconds)), 180f, 1f);
            world.Frame(dt);
            seconds += dt;
        }

        void Run(float time)
        {
            var frames = (int)MathF.Round(time / dt);
            for (var k = 0; k < frames; k++)
                Frame();
        }

        void GlideTo(float from, float to, float time)
        {
            var began = (float)seconds;
            distance = at => from + (to - from) * DeformMath.SmoothStep(0f, 1f, (at - began) / time);
            Run(time);
            distance = _ => to;
        }

        Run(0.5f);
        var before = !state.Active && float.IsNaN(inAt);
        GlideTo(0.30f, 0.04f, 1.0f);
        Run(2f);
        t.Check($"mode, engine at {fps:F0} fps: on {Num(onAt - inAt)} s after the plug counts as in, with the body it is in",
            before && state.Active && MathF.Abs(onAt - inAt - IntimateWatch.StartAfter) < frame && ReferenceEquals(state.Partner, a) && !state.Gives);

        world.Away.Add(plugBody);
        Run(0.45f);
        var whileAway = state.Active && !LinkEngine.IntimateLinkOf(b).In;
        world.Away.Remove(plugBody);
        Run(2f);
        t.Check($"mode, engine at {fps:F0} fps: a partner drawn anew for 0.45 s is still the partner", whileAway && state.Active && float.IsNaN(offAt) && LinkEngine.IntimateLinkOf(b).In);

        watchOut = true;
        GlideTo(0.04f, 0.30f, 1.0f);
        Run(7f);
        t.Check($"mode, engine at {fps:F0} fps: off {Num(offAt - outAt)} s after out ({state.Watch.Why})", !state.Active && MathF.Abs(offAt - outAt - IntimateWatch.EndAfter) < frame && state.Watch.Why == "out for a while");

        switches = false;
        (inAt, onAt) = (float.NaN, float.NaN);
        GlideTo(0.30f, 0.04f, 1.0f);
        Run(3f);
        var never = !state.Active && float.IsNaN(onAt) && state.Shown == 0f && a.Climax.Equals(default(ClimaxBody)) && b.Climax.Equals(default(ClimaxBody));
        switches = true;
        var allowedAt = (float)seconds;
        Run(2f);
        t.Check($"mode, engine at {fps:F0} fps: with a switch off nothing begins; switched on, it does {Num(onAt - allowedAt)} s later", never && state.Active && MathF.Abs(onAt - allowedAt - IntimateWatch.StartAfter) < frame);

        switches = false;
        Frame();
        t.Check($"mode, engine at {fps:F0} fps: a switch going off ends it at once, and a body standing by was never handed anything", !state.Active && !othersHanded);
    }
}
