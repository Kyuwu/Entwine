using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> "friends-saved FOLDER...": three floating friends at once on every saved real body, against one at a time; and in every saved scene as it was, with everybody in it,
    /// against the same scene without them: what somebody has stays theirs. Numbers only, no name is printed. </summary>
    internal static int FriendsSaved(string[] args)
    {
        var folders = args.Where(Directory.Exists).ToArray();
        var said = new List<string>[folders.Length];
        var bad = 0;
        Parallel.For(0, folders.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            var lines = said[i] = [];
            var scene = ReadScene(folders[i]);
            for (var who = 0; who < scene.Bodies.Count; who++)
            {
                if (scene.Bodies[who].NoAdult || !(scene.Bodies[who].Setup.Sockets?.Any(s => s.Enabled) ?? false))
                    continue;

                System.Threading.Interlocked.Add(ref bad, ThreeOnBody(folders[i], who, lines));
            }

            System.Threading.Interlocked.Add(ref bad, ThreeInScene(folders[i], lines));
        });

        for (var i = 0; i < folders.Length; i++)
        {
            Console.WriteLine($"scene {i + 1}");
            foreach (var line in said[i])
                Console.WriteLine("  " + line);
        }

        Console.WriteLine($"friends on {folders.Length} saved scenes: {bad} bad");
        return bad > 0 ? 1 : 0;
    }

    /// <summary> The three on one real body alone: how deep each went and how far its opening opened, beside what one alone did there. </summary>
    private static int ThreeOnBody(string folder, int who, List<string> lines)
    {
        var alone = new (float Deep, float Open, float Fast)?[3];
        for (var k = 0; k < 3; k++)
            alone[k] = GoIn(folder, who, [k])[k];
        var all = GoIn(folder, who, [0, 1, 2]);
        var (bad, words) = (0, new List<string>());
        for (var k = 0; k < 3; k++)
        {
            if (alone[k] is not { } one || all[k] is not { } three)
                continue;

            var fine = MathF.Abs(one.Deep - three.Deep) < 0.02f && MathF.Abs(one.Open - three.Open) < 0.1f && three.Fast < MathF.Max(one.Fast * 1.5f, one.Fast + 1f);
            bad += fine ? 0 : 1;
            words.Add(FormattableString.Invariant($"{(FriendSocket)(k + 1)} {one.Deep * 100f:F1} / {three.Deep * 100f:F1} cm, opens {one.Open:F2} / {three.Open:F2}, tip at {one.Fast:F1} / {three.Fast:F1} m/s{(fine ? string.Empty : " BAD")}"));
        }

        lines.Add($"body {who + 1}, one alone / with all three: {string.Join("; ", words)}");
        return bad;
    }

    private static (float Deep, float Open, float Fast)?[] GoIn(string folder, int who, int[] which)
    {
        // Read anew each time: a stage changes the setup it is given.
        var scene = ReadScene(folder);
        var body = scene.Bodies[who];
        var (plugs, sockets) = (body.Setup.Plugs, body.Setup.Sockets);
        using var stage = new SavedStage(scene, who, new Random(7));
        (body.Setup.Plugs, body.Setup.Sockets) = (plugs, sockets);
        stage.World.Reactions = true;
        var (me, engine) = (stage.Me, stage.World.Engine);
        for (var k = 0; k < 20; k++)
            stage.Step([]);

        var fit = OrbiterModels.Of("dildo").Fit!.Value;
        var strokes = new InAndOut[] { new(), new(), new() };
        var seen = new (float Deep, float Open, float Fast)?[3];
        var tips = new Vector3?[3];
        for (var clock = 0f; clock < 3f;)
        {
            foreach (var k in which)
            {
                var friend = me.Friends[k];
                (friend.Asked, friend.Socket, friend.Most, friend.Radius, friend.Depth, friend.Seated) = (true, (FriendSocket)(k + 1), fit.Length, fit.Radius, strokes[k].Depth, true);
            }

            var dt = stage.Step([]);
            clock += dt;
            foreach (var k in which)
            {
                if (!engine.FriendAnswered(me, k))
                    continue;

                strokes[k].Step(true, fit.Length, 1f, dt);
                var friend = me.Friends[k];
                if (!engine.FriendIn(me, k, out var at, out var depth, out _))
                    continue;

                // Against the opening it is in, which moves with the body.
                var tip = friend.Tip - friend.Open;
                var fast = tips[k] is { } was && dt > 0f && clock > 1f ? Vector3.Distance(tip, was) / dt : 0f;
                tips[k] = tip;
                var so = seen[k] ?? default;
                seen[k] = (MathF.Max(so.Deep, depth), MathF.Max(so.Open, at!.Enter.Open), MathF.Max(so.Fast, float.IsFinite(fast) ? fast : 999f));
            }
        }

        return seen;
    }

    /// <summary> A saved scene as it was, with and without three friends at the user's own body: who is with whom stays the same in every frame, and no friend is what is in an opening somebody has. </summary>
    private static int ThreeInScene(string folder, List<string> lines)
    {
        var (without, _, _, _) = PlayWith(folder, friends: false);
        var (with, taken, clash, inFrames) = PlayWith(folder, friends: true);
        if (with.Count == 0)
        {
            lines.Add("no own body in it");
            return 0;
        }

        var other = with.Zip(without, (a, b) => a.In != b.In || a.Partner != b.Partner || a.Gives != b.Gives ? 1 : 0).Sum();
        var both = with.Zip(without).Where(p => p.First.In && p.Second.In).Select(p => MathF.Abs(p.First.Depth - p.Second.Depth)).DefaultIfEmpty(0f).Max();
        if (Environment.GetEnvironmentVariable("FRIENDS_WHERE") != null)
        {
            var far = with.Zip(without).Select((p, n) => (n, p.First, p.Second)).Where(p => p.First.In != p.Second.In || (p.First.In && MathF.Abs(p.First.Depth - p.Second.Depth) > 0.003f)).ToArray();
            lines.Add(string.Join(" ", far.Take(60).Select(p => FormattableString.Invariant($"{p.n}:{(p.Second.In ? p.Second.Depth * 1000f : -1f):F0}>{(p.First.In ? p.First.Depth * 1000f : -1f):F0}"))));
        }

        var names = new[] { "vagina", "anus", "mouth" };
        lines.Add(FormattableString.Invariant($"everybody in it, {with.Count} frames, with somebody in {with.Count(f => f.In)}: that is other with the friends in {other}, by {both * 1000f:F1} mm of depth at the most; somebody has the {string.Join(", ", names.Select((n, k) => $"{n} in {taken[k]}"))}; a friend is in {string.Join(" / ", inFrames)}; a friend counted in one that is taken: {clash}"));
        return (other > 0 ? 1 : 0) + (clash > 0 ? 1 : 0);
    }

    private static (List<(bool In, int Partner, bool Gives, float Depth)> Links, int[] Taken, int Clash, int[] In) PlayWith(string folder, bool friends)
    {
        var scene = ReadScene(folder);
        var (links, taken, clash, into) = (new List<(bool, int, bool, float)>(), new int[3], 0, new int[3]);
        var own = scene.Bodies.FindIndex(b => b.Local);
        if (own < 0 || scene.Bodies[own].NoAdult)
            return (links, taken, clash, into);

        var world = new World { HandsEnabled = true, Reactions = true };
        var fakes = scene.Bodies.Select(FakeOf).ToArray();
        try
        {
            var members = scene.Bodies.Select((b, i) => world.Add(fakes[i], $"Body {i + 1}", b.Setup)).ToArray();
            for (var i = 0; i < members.Length; i++)
                (members[i].IsLocal, members[i].NoAdult) = (i == own, scene.Bodies[i].NoAdult);
            var me = members[own];
            var strokes = new InAndOut[] { new(), new(), new() };
            var fit = OrbiterModels.Of("dildo").Fit!.Value;

            // To and fro through what was saved, for some seconds.
            var frames = scene.Frames.Where(f => f.Present.All(p => p)).ToArray();
            if (frames.Length == 0)
                return (links, taken, clash, into);
            for (var n = 0; n < 360; n++)
            {
                var k = n % (2 * frames.Length);
                var frame = frames[k < frames.Length ? k : 2 * frames.Length - 1 - k];
                for (var i = 0; i < members.Length; i++)
                    Pose(fakes[i], scene.Bodies[i], frame.Root[i], frame.Before[i]);
                if (friends)
                {
                    foreach (var friend in me.Friends)
                    {
                        if (Environment.GetEnvironmentVariable("FRIENDS_JUST") is { } just && !just.Contains((char)('0' + friend.Which)))
                            continue;

                        // As the friend's service does: out of an opening somebody has.
                        var stroke = strokes[friend.Which];
                        var free = LinkEngine.FriendSocketOf(me, (FriendSocket)(friend.Which + 1)) is { Taken: false };
                        stroke.Step(free && world.Engine.FriendAnswered(me, friend.Which), fit.Length, 1f, 1f / 60f);
                        if (free || stroke.Depth > 0f)
                            (friend.Asked, friend.Socket, friend.Most, friend.Radius, friend.Depth, friend.Seated) = (true, (FriendSocket)(friend.Which + 1), fit.Length, fit.Radius, stroke.Depth, true);
                    }
                }

                world.Frame(1f / 60f);
                var link = LinkEngine.IntimateLinkOf(me);
                links.Add((link.In, Array.IndexOf(members, link.Partner), link.Gives, link.Depth));
                for (var s = 0; s < 3; s++)
                {
                    if (LinkEngine.FriendSocketOf(me, (FriendSocket)(s + 1)) is not { } socket)
                        continue;

                    taken[s] += socket.Taken ? 1 : 0;
                    into[s] += world.Engine.FriendIn(me, s, out _, out _, out _) ? 1 : 0;
                    clash += socket.Taken && socket.Enter.Plug is { Friend: true } ? 1 : 0;
                }
            }
        }
        finally
        {
            foreach (var fake in fakes)
                fake.Dispose();
        }

        return (links, taken, clash, into);
    }
}
