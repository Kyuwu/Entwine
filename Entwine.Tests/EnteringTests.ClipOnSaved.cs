using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> Before the opening by this much along the way in, and this far off its middle, a penis's skin is no longer at the opening, in metres. </summary>
    private const float ClipBefore = 0.015f, ClipAround = 0.045f;

    /// <summary> The bones of the other body a place under its skin is told by, and what each is called here. </summary>
    private static readonly (string Bone, string Called)[] ClipParts =
    [
        ("j_kosi", "the hips"), ("iv_shiri_l", "the left buttock"), ("iv_shiri_r", "the right buttock"), ("j_asi_a_l", "the left thigh"), ("j_asi_a_r", "the right thigh"),
        ("iv_koumon", "the anus"), ("iv_omanko", "the vulva"), ("j_sebo_a", "the lower back"), ("j_asi_b_l", "the left knee"), ("j_asi_b_r", "the right knee"),
    ];

    /// <summary> "clip-saved FOLDER [seconds=8] [every=6] [pick=vagina|anus]": a saved scene with a penis in an opening, measured for how far the penis's own skin goes under the
    /// other body's real skin before it gets to the opening (a buttock, a thigh): as the game showed it when the scene was saved, as this replay has it, and as this replay has
    /// it with no hand put on a thing. The hands the scene shows on a thing are put back on it, so the body leans as it did there. A scene keeps no word of what was picked in
    /// intimate mode's menu: "pick" hands it to the replays, as the menu does, and measures at that opening. No name is printed. </summary>
    public static void ClipOnSaved(string folder, float seconds, int every, SocketPick pick = SocketPick.None, WayIn? way = null, float left = 0f)
    {
        var onThings = ThingsSeen(folder);
        using var stage = new SavedTogether(folder);
        using var free = new SavedTogether(folder);
        stage.PutOnThings(onThings);
        var giverAt = stage.All.FindIndex(one => one.Member.Setup.Plugs?.Any(p => p is { Enabled: true, Template: PartTemplates.Plug }) == true);
        var takerAt = giverAt < 0 ? -1 : stage.All.FindIndex(one => !ReferenceEquals(one.Member, stage.All[giverAt].Member));
        Console.WriteLine(FormattableString.Invariant($"== {Path.GetFileName(folder.TrimEnd('\\', '/'))}: {seconds:F0} s at 60 fps, {onThings.Count} hand(s) put back on a thing as the scene shows them =="));
        if (giverAt < 0 || takerAt < 0)
        {
            Console.WriteLine("  nobody with a penis plug and somebody else: nothing to measure");
            return;
        }

        // Both bodies once more, posed as the game showed them and with nothing done to them: the engine is off in that world.
        var seenScene = ReadScene(folder);
        var seenFakes = seenScene.Bodies.Select(FakeOf).ToArray();
        var seenWorld = new World { Enabled = false };
        var seen = seenFakes.Select((fake, b) => seenWorld.Add(fake, $"Seen{b + 1}", seenScene.Bodies[b].Setup)).ToArray();

        const float dt = 1f / 60f;
        stage.Step(dt);
        free.Step(dt);

        // Measured as the plugin measures in the game: the penis as well, and the edges of the openings.
        foreach (var one in new[] { stage, free })
        {
            foreach (var (body, _, member) in one.All)
                member.Surface = SkinAsInGame(one.Scene, body, member);
        }

        var (giver, taker) = (stage.All[giverAt].Member, stage.All[takerAt].Member);
        foreach (var one in new[] { stage, free })
            (one.All[giverAt].Member.Pick, one.All[giverAt].Member.PickIn) = (pick, pick == SocketPick.None ? null : one.All[takerAt].Member);
        var picked = pick == SocketPick.None ? null : taker.Sockets.FirstOrDefault(s => s.Setup.Enabled && LinkEngine.PickOf(s) == pick);
        if (pick != SocketPick.None)
            Console.WriteLine($"  picked in the menu, as the replays are told: {picked?.Setup.Name ?? "an opening the other body does not have"}");

        // "left": the body whose plug it is stands so far to the other's left in the replays, as a nudge of the line-up would put it (the game's pose is as it was).
        if (left != 0f && stage.Scene.Frames.FirstOrDefault(f => f.Present[takerAt]) is { } first)
        {
            var leftWay = Vector3.Transform(Vector3.UnitX, first.Root[takerAt].Rot);
            leftWay.Y = 0f;
            leftWay = leftWay.LengthSquared() > 1e-8f ? Vector3.Normalize(leftWay) : Vector3.UnitX;
            foreach (var one in new[] { stage, free })
                one.Shift[giverAt] = leftWay * left;
            Console.WriteLine(FormattableString.Invariant($"  the replays have the body whose plug it is {left * 100f:F1} cm to the other's left"));
        }

        // "way": the way in of the other body's openings, for the replays only (the game's pose is as it was).
        if (way is { } wayIn)
        {
            foreach (var one in new[] { stage, free })
            {
                foreach (var socket in one.All[takerAt].Member.Setup.Sockets ?? [])
                    socket.WayIn = wayIn;
            }

            Console.WriteLine($"  the replays' openings take the way in {wayIn}");
        }
        var plug = giver.Plugs.FirstOrDefault(p => p.Setup.Enabled && p.Setup.Template == PartTemplates.Plug);
        var freePlug = free.All[giverAt].Member.Plugs.FirstOrDefault(p => p.Setup.Enabled && p.Setup.Template == PartTemplates.Plug);
        if (plug == null || freePlug == null || taker.Surface?.WholeSkin is not { } whole || giver.Surface?.ShaftSample is not { Count: > 0 } shaft)
        {
            Console.WriteLine($"  nothing to measure: {(plug == null ? "the penis plug is not on the body" : taker.Surface?.WholeSkin == null ? "the other body's skin was not read" : "the penis's own skin was not read")}");
            return;
        }

        var size = giver.Editor?.WorldPerModel ?? 1f;
        Console.WriteLine(FormattableString.Invariant($"  the penis's skin: {shaft.Count} points on {shaft.Bones.Length} bones, {shaft.Chain.Length} of its chain over {(shaft.ChainAlong.Length > 0 ? shaft.ChainAlong[^1] * size * 100f : 0f):F1} cm; ")
                          + FormattableString.Invariant($"as thick as {string.Join(", ", plug.Names.Take(plug.Count).Select(name => giver.Surface.TryShaft(name, out var round) ? FormattableString.Invariant($"{round * size * 200f:F1}") : "?"))} cm across at its bones"));

        var (gameSkin, ownSkin, freeSkin) = (new TouchSkin(whole), new TouchSkin(whole), new TouchSkin(whole));
        long stamp = 1L << 41;
        var points = new Vector3[shaft.Count];
        var now = new Xform[shaft.Bones.Length];

        // Where the opening is in its own bone's space and the way into the body there: taken from the replay at each step, and carried by that bone into each pose.
        var (socketBone, socketName, lastHow) = (string.Empty, "-", string.Empty);
        var carriers = false;
        var (openingLocal, intoLocal) = (Vector3.Zero, Vector3.Zero);
        void Opening(SocketState? socket, PoseEditor? editor)
        {
            if (socket is not { Found: true, HasIntoBody: true } || editor is not { Ready: true })
                return;

            var back = Quaternion.Conjugate(socket.Rest.Rot);
            openingLocal = Vector3.Transform(editor.ToModel(socket.WorldPos) - socket.Rest.Pos, back);
            intoLocal = Vector3.Transform(editor.DirectionToModel(socket.WorldIntoBody), back);
            (socketBone, socketName) = (socket.Setup.Bone, socket.Setup.Name);
        }

        // How far the penis's skin goes under the other's skin before the opening at the most, how far along the penis at rest that is, and by which part of the other body;
        // and how many of its points (one in three) are more than half a centimetre under.
        (float Under, float Along, string Part, int Count) Measure(TouchSkin skin, PoseEditor? own, PoseEditor? other)
        {
            var none = (float.NaN, 0f, string.Empty, 0);
            if (socketBone.Length == 0 || own is not { Ready: true } || other is not { Ready: true } || !skin.Begin(other, ++stamp))
                return none;

            var bone = other.Find(socketBone);
            if (!bone.Valid || !other.TryGet(bone, out var at))
                return none;

            var opening = other.ToWorld(at.Pos + Vector3.Transform(openingLocal, at.Rot));
            var into = other.DirectionToWorld(Vector3.Transform(intoLocal, at.Rot));
            if (into.LengthSquared() < 1e-10f)
                return none;

            into = Vector3.Normalize(into);
            for (var i = 0; i < now.Length; i++)
            {
                var found = own.Find(shaft.Bones[i]);
                if (!found.Valid || !own.TryGet(found, out now[i]))
                    return none;
            }

            shaft.Place(now, points);
            var (worst, along, worstAt, count) = (float.MinValue, 0f, Vector3.Zero, 0);
            for (var v = 0; v < points.Length; v += 3)
            {
                // At the opening and past it the penis is in the body, as it should be.
                var p = own.ToWorld(points[v]);
                if (Vector3.Dot(p - opening, into) > -ClipBefore || Vector3.Distance(p, opening) < ClipAround)
                    continue;

                var under = -skin.Distance(p, out _, TouchSkin.SkipArms);
                if (!float.IsFinite(under))
                    continue;

                count += under > 0.005f ? 1 : 0;
                if (under > worst)
                    (worst, along, worstAt) = (under, shaft.Along[v], p);
            }

            if (worst == float.MinValue)
                return none;

            // Where the penis's middle line meets the opening's plane, off the opening's middle; the way it goes in there against the way into the body; and where the
            // worst point is from the opening: back along the way out, and to the body's left and up, in centimetres.
            var frame = BodyFrame.Of(other);
            var (side, up) = (other.DirectionToWorld(frame.Side), other.DirectionToWorld(frame.Up));
            var axis = new List<Vector3>();
            foreach (var name in plug.Names.Take(plug.Count))
            {
                var found = own.Find(name);
                if (found.Valid && own.TryGet(found, out var x))
                    axis.Add(own.ToWorld(x.Pos));
            }

            if (axis.Count >= 2)
                axis.Add(axis[^1] + (axis[^1] - axis[^2]) * MathF.Max(plug.Setup.TipLength, 0f));
            var crossing = "its middle line does not reach the opening";
            for (var i = 0; i + 1 < axis.Count; i++)
            {
                var (a, b) = (Vector3.Dot(axis[i] - opening, into), Vector3.Dot(axis[i + 1] - opening, into));
                if (a > 0f || b <= 0f)
                    continue;

                var meets = Vector3.Lerp(axis[i], axis[i + 1], -a / (b - a)) - opening;
                var goes = Vector3.Normalize(axis[i + 1] - axis[i]);
                crossing = FormattableString.Invariant($"its middle line goes in {meets.Length() * 100f:F1} cm off the opening's middle ({Vector3.Dot(meets, side) * 100f:+0.0;-0.0} left, {Vector3.Dot(meets, up) * 100f:+0.0;-0.0} up), ")
                           + FormattableString.Invariant($"{MathF.Acos(Math.Clamp(Vector3.Dot(goes, into), -1f, 1f)) / DeformMath.RadiansPerDegree:F0} degrees off the way in ({Vector3.Dot(goes, side) * 100f:+0;-0} left, {Vector3.Dot(goes, up) * 100f:+0;-0} up in a hundred)");
                break;
            }

            var off = worstAt - opening;
            lastHow = FormattableString.Invariant($"{crossing}; the worst point {-Vector3.Dot(off, into) * 100f:F1} cm before the opening, {Vector3.Dot(off, side) * 100f:+0.0;-0.0} left, {Vector3.Dot(off, up) * 100f:+0.0;-0.0} up of it");

            // The room round the way in, 2.5 cm before the opening: how far from the line into the body the skin is, in eight ways round it (the body's left first, then on
            // toward its front), in centimetres; "-" where there is no skin within 8 cm.
            var square = Vector3.Normalize(side - into * Vector3.Dot(side, into));
            var other2 = Vector3.Cross(into, square);
            var before = opening - into * 0.025f;
            var room = new List<string>();
            for (var w = 0; w < 8; w++)
            {
                var angle = w * MathF.PI / 4f;
                var way = square * MathF.Cos(angle) + other2 * MathF.Sin(angle);
                var found = "-";
                for (var r = 0.002f; r <= 0.08f; r += 0.002f)
                {
                    if (skin.Distance(before + way * r, out _, TouchSkin.SkipArms) < 0f)
                    {
                        found = FormattableString.Invariant($"{r * 100f:F1}");
                        break;
                    }
                }

                room.Add(found);
            }

            // The penis's base against the plane through the opening that halves the other body (its way in and its front): to the left of it above 0.
            if (own.Find(plug.Names[0]) is { Valid: true } baseBone && own.TryGet(baseBone, out var baseAt))
            {
                var halves = Vector3.Cross(into, other.DirectionToWorld(frame.Front));
                halves = halves.LengthSquared() > 1e-10f ? Vector3.Normalize(halves) : side;
                halves *= Vector3.Dot(halves, side) >= 0f ? 1f : -1f;
                var from = own.ToWorld(baseAt.Pos) - opening;
                lastHow += FormattableString.Invariant($"; the penis's base {Vector3.Dot(from, halves) * 100f:+0.0;-0.0} cm left of the body's middle, {-Vector3.Dot(from, into) * 100f:F1} cm out from the opening");
            }

            var toward = Vector3.Dot(other2, other.DirectionToWorld(frame.Front)) >= 0f ? "front" : "back";
            lastHow += $"; room round the way in 2.5 cm out (left, then on round toward the {toward}, right, the other way): {string.Join(" ", room)}";

            // Which bones carry the other's skin nearest the worst point (the 30 nearest of its points), and how much of it each: whether a bone there could move that skin aside.
            if (carriers)
            {
                var whole = skin.Skin;
                var influences = whole.Count > 0 ? whole.BoneOf.Length / whole.Count : 0;
                var posed = new Matrix4x4[whole.Bones.Length];
                var ok = new bool[whole.Bones.Length];
                for (var b = 0; b < posed.Length; b++)
                {
                    var found = other.Find(whole.Bones[b]);
                    if (found.Valid && other.TryGet(found, out var x))
                        (posed[b], ok[b]) = (Matrix4x4.CreateScale(x.Scale) * Matrix4x4.CreateFromQuaternion(x.Rot) * Matrix4x4.CreateTranslation(x.Pos), true);
                }

                var nearby = new List<(float Far, int Point, float Total)>();
                for (var i = 0; i < whole.Count && influences > 0; i++)
                {
                    var (spot, total) = (Vector3.Zero, 0f);
                    for (var k = 0; k < influences; k++)
                    {
                        var slot = i * influences + k;
                        int b = whole.BoneOf[slot];
                        if (b >= posed.Length || !ok[b] || whole.Weight[slot] <= 0f)
                            continue;
                        spot += Vector3.Transform(whole.Local[slot], posed[b]) * whole.Weight[slot];
                        total += whole.Weight[slot];
                    }

                    var far = total < 0.5f ? float.MaxValue : Vector3.Distance(other.ToWorld(spot / total), worstAt);
                    if (far < 0.06f)
                        nearby.Add((far, i, total));
                }

                var shares = new Dictionary<string, float>();
                var taken = nearby.OrderBy(n => n.Far).Take(30).ToList();
                foreach (var (_, i, total) in taken)
                {
                    for (var k = 0; k < influences; k++)
                    {
                        var slot = i * influences + k;
                        int b = whole.BoneOf[slot];
                        if (b < posed.Length && whole.Weight[slot] > 0f)
                            shares[whole.Bones[b]] = shares.GetValueOrDefault(whole.Bones[b]) + whole.Weight[slot] / total;
                    }
                }

                lastHow += taken.Count == 0 ? "; no skin point within 6 cm of the worst"
                    : FormattableString.Invariant($"; the {taken.Count} skin points nearest the worst ({taken[0].Far * 100f:F1} to {taken[^1].Far * 100f:F1} cm off) are carried by ")
                      + string.Join(", ", shares.OrderByDescending(s => s.Value).Take(6).Select(s => FormattableString.Invariant($"{s.Key} {100f * s.Value / taken.Count:F0} %")));
            }

            var (part, nearest) = (string.Empty, float.MaxValue);
            foreach (var (name, called) in ClipParts)
            {
                var found = other.Find(name);
                if (!found.Valid || !other.TryGet(found, out var x))
                    continue;

                var far = Vector3.Distance(other.ToWorld(x.Pos), worstAt);
                if (far < nearest)
                    (part, nearest) = (called, far);
            }

            return (worst, along * size, part, count);
        }

        var game = (Under: float.NaN, Along: 0f, Part: string.Empty, Count: 0);
        var (own, freeOwn) = (game, game);
        var (gameHow, ownHow) = (string.Empty, string.Empty);
        stage.World.AfterStep = () =>
        {
            Opening(picked ?? plug.Target, taker.Editor);
            lastHow = string.Empty;
            own = Measure(ownSkin, giver.Editor, taker.Editor);
            ownHow = lastHow;
        };
        var freeHow = string.Empty;
        free.World.AfterStep = () =>
        {
            lastHow = string.Empty;
            freeOwn = Measure(freeSkin, free.All[giverAt].Member.Editor, free.All[takerAt].Member.Editor);
            freeHow = lastHow;
        };
        seenWorld.AfterStep = () =>
        {
            lastHow = string.Empty;
            game = Measure(gameSkin, seen[giverAt].Editor, seen[takerAt].Editor);
            gameHow = lastHow;
        };

        var rows = new List<(float Game, float Own, float Free, string GamePart, string OwnPart)>();
        var frames = (int)(seconds / dt);
        string Said((float Under, float Along, string Part, int Count) m)
            => !float.IsFinite(m.Under) ? "not measured" : m.Under <= 0f
                ? FormattableString.Invariant($"clear of the skin by {-m.Under * 100f:F1} cm at the least")
                : FormattableString.Invariant($"{m.Under * 100f:F1} cm under the skin at {m.Along * 100f:F0} cm along ({m.Part}), {m.Count} points more than 0.5 cm under");
        for (var k = 0; k < frames; k++)
        {
            stage.Step(dt);
            free.Step(dt);

            // The game's pose of this same moment: as the plugin left the bones when the scene was saved.
            var (from, to, share) = stage.Now;
            for (var b = 0; b < seenFakes.Length; b++)
            {
                if (!from.Present[b] || !to.Present[b])
                    continue;

                var bones = new Xform[from.After[b].Length];
                for (var i = 0; i < bones.Length; i++)
                    bones[i] = Mix(from.After[b][i], to.After[b][i], share);
                var root = Mix(from.Root[b], to.Root[b], share);
                Pose(seenFakes[b], seenScene.Bodies[b], root, bones);
            }

            carriers = k % Math.Max(every, 1) == 0;
            seenWorld.Frame(dt);
            carriers = false;
            rows.Add((game.Under, own.Under, freeOwn.Under, game.Part, own.Part));
            if (k % Math.Max(every, 1) != 0)
                continue;

            var (takerFake, giverFake) = (stage.All[takerAt].Fake, stage.All[giverAt].Fake);
            string Off(FakeCharacter fake, int b, string bone)
            {
                var (animated, inGame, here) = (SceneKit.Animated(fake, bone), stage.SeenAt(b, bone), fake.WorldNow(bone));
                return FormattableString.Invariant($"{Vector3.Distance(inGame, animated) * 100f:F1} cm ({(inGame - animated).Y * 100f:+0.0;-0.0} up) in the game, {Vector3.Distance(here, animated) * 100f:F1} here");
            }

            Console.WriteLine(FormattableString.Invariant($"  {stage.Clock,6:F3} s: in {plug.Target?.Setup.Name ?? "-"} {plug.Depth * 100f:F1} cm (weight {plug.Weight:F2}), measured at {socketName}; ")
                              + $"the opening off the animation {Off(takerFake, takerAt, socketBone.Length > 0 ? socketBone : "j_kosi")}, the penis's base {Off(giverFake, giverAt, plug.Names[0])}");
            Console.WriteLine($"           the game: {Said(game)}{(gameHow.Length > 0 ? "; " + gameHow : string.Empty)}");
            Console.WriteLine($"           this replay: {Said(own)}{(ownHow.Length > 0 ? "; " + ownHow : string.Empty)}");
            Console.WriteLine($"           with no hand on a thing: {Said(freeOwn)}{(freeHow.Length > 0 ? "; " + freeHow : string.Empty)}");
        }

        void Sum(string who, Func<(float Game, float Own, float Free, string GamePart, string OwnPart), float> of, Func<(float Game, float Own, float Free, string GamePart, string OwnPart), string>? partOf = null)
        {
            var taken = rows.Where(r => float.IsFinite(of(r))).ToList();
            if (taken.Count == 0)
            {
                Console.WriteLine($"  {who}: not measured");
                return;
            }

            var sorted = taken.Select(of).OrderBy(u => u).ToList();
            var parts = partOf == null ? string.Empty : "; by " + string.Join(", ", taken.Where(r => of(r) > 0.005f).GroupBy(partOf).OrderByDescending(g => g.Count()).Select(g => FormattableString.Invariant($"{g.Key} {g.Count()}")));
            Console.WriteLine(FormattableString.Invariant($"  {who}, {taken.Count} frames: the penis's skin goes more than 0.5 cm under the other's before the opening in {taken.Count(r => of(r) > 0.005f)} ({100f * taken.Count(r => of(r) > 0.005f) / taken.Count:F0} %), ")
                              + FormattableString.Invariant($"more than 1 cm in {taken.Count(r => of(r) > 0.01f)}, more than 2 cm in {taken.Count(r => of(r) > 0.02f)}; {sorted[^1] * 100f:F1} cm at the most, {sorted[sorted.Count / 2] * 100f:F1} in the middle frame{parts}"));
        }

        Sum("the game", r => r.Game, r => r.GamePart);
        Sum("this replay", r => r.Own, r => r.OwnPart);
        Sum("this replay with no hand on a thing", r => r.Free);
        foreach (var fake in seenFakes)
            fake.Dispose();
    }

    /// <summary> A saved body's skin as the plugin measures it in the game: its whole skin, its places, the penis where it has a penis plug, and the edges of its openings. </summary>
    private static BodySurface? SkinAsInGame(SavedScene scene, SavedBody body, Member member)
    {
        var job = new SurfaceJob { Kind = body.Kind, Bind = BindOf(body), WholeSkin = true, PenisPlug = member.Plugs.Any(p => p.Setup.Enabled && p.Setup.Template == PartTemplates.Plug) };
        foreach (var seen in body.Models)
            job.Models.Add(new SurfaceJob.ModelSeen(seen.Copy != null ? Path.Combine(scene.Folder, seen.Copy) : seen.Path, seen.GamePath.Length > 0 ? seen.GamePath : seen.Path, seen.Attributes));
        foreach (var spot in member.Spots)
        {
            var setup = spot.Setup;
            if (SurfaceRules.For(setup.Template).Kind == SurfaceRules.Kind.None && setup.Template != PartTemplates.Shaft)
                continue;

            job.Spots.Add(new SpotSetup { Name = setup.Name, Template = setup.Template, Bone = setup.Bone, Toward = setup.Toward, Along = setup.Along, Out = setup.Out, Depth = setup.Depth, Shift = setup.Shift, Offset = setup.Offset });
        }

        foreach (var socket in member.Sockets)
        {
            if (socket.Setup.Enabled && SurfaceRules.HasEdge(socket.Setup.Template) && !job.Openings.Contains(socket.Setup.Template))
                job.Openings.Add(socket.Setup.Template);
        }

        var file = body.Table != null && File.Exists(body.Table) ? body.Table : Path.Combine(scene.Folder, "human.pbd");
        return SurfaceWork.Run(job, path => (File.Exists(path) ? MdlGeometry.Parse(File.ReadAllBytes(path), out _) : null, "the file is not there"),
            File.Exists(file) ? RaceDeform.Parse(File.ReadAllBytes(file), out _) : null, new List<string>());
    }
}
