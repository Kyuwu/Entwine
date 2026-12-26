using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> What came of the floating friend's way to an aimed place and back: how deep it went through the body on the way and at the place, beyond what it does before the opening, and
    /// which part of the body; the fastest its tip and its root went and it turned, on the body's own time; and how far its tip was from the place at the end. </summary>
    internal readonly record struct AimedWay(bool Known, float Before, float Through, string Part, float At, string There, float Fastest, float Turns, float Off, bool Aims);

    private static readonly string[] AimPartNames = ["hips", "trunk", "neck", "head", "left upper arm", "left forearm", "right upper arm", "right forearm", "left thigh", "left shin", "right thigh", "right shin"];

    /// <summary> How deep the friend is in the body with its tip there, turned so: the deepest of all parts, by their rounds. </summary>
    private static (float Deep, string Part) Through(PoseEditor body, Vector3 tip, Quaternion turn, float length, float round)
    {
        var (deep, part) = (float.MinValue, string.Empty);
        var bars = new BodyBar[BodyBar.Count];
        BodyBar.Of(body, bars);
        for (var i = 0; i < bars.Length; i++)
        {
            for (var k = 0; k <= 16; k++)
            {
                if (bars[i].Deep(tip - Vector3.Transform(Vector3.UnitY, turn) * (length * k / 16f), round) is var now && now > deep)
                    (deep, part) = (now, AimPartNames[i]);
            }
        }

        return (deep, part);
    }

    /// <summary> The way there and back at a body the engine steps, "frame" by frame: before the opening for a while, then there, a while at the place, and back. </summary>
    internal static AimedWay FlyAimed(World world, Member me, Func<float> frame, FriendSocket which, FinishAim aim, float length, float round, float size, Action<string>? say = null)
    {
        var (engine, friend, flight, dock) = (world.Engine, me.Friend, new AimFlight(), new Flight());
        var (clock, waited, before, known) = (0f, 0f, 0f, false);
        var (through, part, at, there, off, fastest, turns, aims) = (float.MinValue, string.Empty, float.MinValue, string.Empty, 0f, 0f, 0f, true);
        (Vector3 Tip, Vector3 Root, Quaternion Turn)? last = null;
        var dt = 0f;
        world.AfterStep = () =>
        {
            if (me.Editor is not { Ready: true } body)
                return;

            // As OrbiterService.FlyIn does: flown to before the opening, out there for a moment, then there.
            var answered = engine.FriendAnswered(me) && friend.At != null;
            flight.Sees(aim, answered ? friend.Aimed : null, size);
            waited += dock.Seated ? dt : 0f;
            flight.Step(waited is > 0.5f and < 3.5f, dt);
            var user = body.RootPosition;
            var middle = user + new Vector3(0f, 1.2f * size, 0f);
            var (point, turn) = dock.Step(answered ? new Dock(friend.Open, -friend.Into, friend.Under, Into: true) : null, user, middle, middle + new Vector3(0.6f, 0f, 0.5f), Quaternion.Identity, true, dt, -0.07f * size);
            (friend.Asked, friend.Socket, friend.Most, friend.Radius, friend.Aim, friend.Seated, friend.Depth) = (true, which, length, round, flight.For, false, -0.07f * size);
            if (!answered)
                return;

            known |= flight.Known;
            (point, turn) = flight.Along(point, turn, size, friend.Bars, length, round);
            var (now, which_) = Through(body, point, turn, length, round);
            var root = point - Vector3.Transform(Vector3.UnitY, turn) * length;
            if (dock.Seated && !flight.Off)
                before = MathF.Max(before, now);
            if (flight.Share is > 0.25f and < 1f && now > through)
                (through, part) = (now, which_);
            if (flight.At is { } place)
            {
                (at, there) = now > at ? (now, which_) : (at, there);
                off = MathF.Max(off, MathF.Abs(Vector3.Distance(point, place) - AimFlight.Away * size));
                aims &= Vector3.Dot(Vector3.Normalize(place - point), Vector3.Transform(Vector3.UnitY, turn)) > 0.999f;
            }

            if (last is { } was && dt > 0f && flight.Off)
            {
                fastest = MathF.Max(fastest, MathF.Max(Vector3.Distance(point, was.Tip), Vector3.Distance(root, was.Root)) / dt);
                turns = MathF.Max(turns, 2f * MathF.Acos(MathF.Min(MathF.Abs(Quaternion.Dot(turn, was.Turn)), 1f)) / dt);
            }

            say?.Invoke(FormattableString.Invariant($"{clock:F2} {flight.Share:F2} deep {now * 100f:F1} {which_}"));
            last = (point, root, turn);
        };
        while (clock < 12f && waited < 4.5f)
        {
            dt = frame();
            clock += dt;
        }

        world.AfterStep = null;
        friend.Asked = false;
        return new AimedWay(known && waited > 1.5f, before, through, part, at, there, fastest, turns, off, aims);
    }

    /// <summary> "friend-aim FOLDER... [each=N] [say]": the floating friend's way to each aimed place and back, on the bodies of saved scenes. </summary>
    internal static int FriendAims(string[] args)
    {
        var each = args.FirstOrDefault(a => a.StartsWith("each=", StringComparison.Ordinal)) is { } n ? int.Parse(n[5..]) : 1;
        var all = new List<(string What, AimedWay Got)>();
        foreach (var folder in args.Where(Directory.Exists))
        {
            var scene = ReadScene(folder);
            var random = new Random(7);
            for (var who = 0; who < scene.Bodies.Count; who++)
            {
                if (scene.Bodies[who].NoAdult)
                    continue;
                for (var k = 0; k < each; k++)
                foreach (var which in new[] { FriendSocket.Vagina, FriendSocket.Anus, FriendSocket.Mouth })
                foreach (var aim in new[] { FinishAim.Face, FinishAim.Chest, FinishAim.Belly, FinishAim.Back })
                {
                    using var stage = new SavedStage(scene, who, random);
                    stage.Me.Setup.Sockets = [PartTemplates.NewSocket(PartTemplates.Vagina), PartTemplates.NewSocket(PartTemplates.Anus), PartTemplates.NewSocket(PartTemplates.Mouth)];
                    for (var f = 0; f < 10; f++)
                        stage.Step([]);
                    var got = FlyAimed(stage.World, stage.Me, () => stage.Step([]), which, aim, 0.18f * stage.Size, 0.02f * stage.Size, stage.Size, args.Contains("say") ? Console.WriteLine : null);
                    all.Add(($"{Path.GetFileName(folder.TrimEnd('\\', '/'))[4..]} body {who + 1} x{stage.Size:F2}, {which} to {aim}", got));
                }
            }
        }

        foreach (var (what, got) in all.OrderByDescending(a => a.Got.Known ? a.Got.Through : -1f).Take(args.Contains("all") ? 1000 : 12))
            Console.WriteLine(FormattableString.Invariant($"  {what}: {(got.Known ? $"before {got.Before * 100f:F1}, through {got.Through * 100f:F1} cm ({got.Part}), there {got.At * 100f:F1} ({got.There}); at most {got.Fastest:F1} m/s, {got.Turns:F1} rad/s; off {got.Off * 1000f:F1} mm, aims {got.Aims}" : "no such place")}"));
        var ways = all.Where(a => a.Got.Known).Select(a => a.Got).ToArray();
        foreach (var group in all.GroupBy(a => a.What[(a.What.IndexOf(',') + 2)..]))
            Console.WriteLine(FormattableString.Invariant($"{group.Key}: {group.Count(g => g.Got.Known)} of {group.Count()}, through over 2 cm in {group.Count(g => g.Got.Known && g.Got.Through > g.Got.Before + 0.02f)}, the worst {group.Where(g => g.Got.Known).Select(g => g.Got.Through).DefaultIfEmpty(-1f).Max() * 100f:F1} cm"));
        Console.WriteLine(FormattableString.Invariant($"{ways.Length} ways of {all.Count}: over 2 cm through the body in {ways.Count(w => w.Through > w.Before + 0.02f)}, at the place in {ways.Count(w => w.At > 0f)}; fastest {ways.Max(w => w.Fastest):F1} m/s, turns {ways.Max(w => w.Turns):F1} rad/s; all aim: {ways.All(w => w.Aims)}"));
        return 0;
    }
}
