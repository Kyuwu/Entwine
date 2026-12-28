using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> "anims-pullout FOLDER [each=N] [skip=N] [scene=N] [other=N] [first] [seconds=N] [name=TEXT] [trace]": a pull-out at the climax in the animations for two, on the bodies of a
    /// saved scene with their real skins. Three times each: with all of one body moved for it, as it was; with the hips drawing back; and with nobody drawing, all else alike, to tell
    /// what the draw itself does from all the engine does besides (a kiss, a hold, the strokes' own going along). For each spot of each body, how far it is from where the animation has
    /// it while it is held out, and how far the draw alone moved it; who draws and how far of what was asked; how far the chest and the head went against the hips; how suddenly
    /// anything moves on the way, knees and elbows too, and how fast those bend; and how deep the plug's line is under the other's skin there. It says when it stops for time. </summary>
    internal static int AnimsPullOut(string folder, string[] args)
    {
        string Word(string name) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..] ?? string.Empty;
        int Arg(string name, int otherwise) => Word(name) is { Length: > 0 } one ? int.Parse(one) : otherwise;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "pluginConfigs", "Entwine", "scenes");
        using var library = AnimsPlay.Library(folder);
        var tiles = library.Tiles.Where(t => t.People == 2 && t.Adult).OrderBy(t => t.Id, StringComparer.Ordinal).ToList();
        var named = Word("name").Split(',', StringSplitOptions.RemoveEmptyEntries);
        tiles = named.Length > 0 ? [.. tiles.Where(t => named.Any(n => t.Anim.Cover.Contains(n.Replace('_', ' '), StringComparison.OrdinalIgnoreCase)))]
            : [.. tiles.Skip(Arg("skip", 0)).Where((_, i) => i % Arg("each", 9) == 0)];
        var (all, path) = (Stopwatch.StartNew(), Directory.GetDirectories(root).Order().Skip(Arg("scene", 11)).First());
        var scene = ReadScene(path);
        var me = Math.Max(scene.Bodies.FindIndex(b => b.Local), 0);
        int[] who = [me, Enumerable.Range(0, scene.Bodies.Count).Where(i => i != me && !scene.Bodies[i].NoAdult).Skip(Arg("other", 0)).First()];
        int[] plays = args.Contains("first") ? [0, 1] : [1, 0];
        var trace = args.Contains("trace");
        Console.WriteLine($"{Path.GetFileName(path)}: c{scene.Bodies[who[0]].Kind:D4} and c{scene.Bodies[who[1]].Kind:D4}, {tiles.Count} to try");

        var skins = new BodySurface?[2];
        using (var first = new PlayedStage(scene, who, null, false))
        {
            first.Step(1f / 60f);
            for (var b = 0; b < 2; b++)
                skins[b] = SkinAsInGame(scene, first.Bodies[b], first.World.Members[b]);
        }

        const float Dt = 1f / 60f;
        // Hands, feet, hips, chest, head, knees, elbows: what the body is kept by, what it is moved by, and what bends between.
        string[] spots = ["j_te_l", "j_te_r", "j_asi_d_l", "j_asi_d_r", "j_kosi", "j_sebo_c", "j_kao", "j_asi_b_l", "j_asi_b_r", "j_ude_b_l", "j_ude_b_r"];
        const int Hips = 4, Chest = 5, Head = 6;
        long stamp = 1L << 41;
        var rows = new List<(Held Whole, Held Drawn, Held None)>();
        var (tried, nothingIn, unknown) = (0, 0, 0);
        foreach (var tile in tiles)
        {
            if (all.Elapsed.TotalSeconds > Arg("seconds", 240))
            {
                Console.WriteLine($"  stopped for time after {tried} of {tiles.Count}");
                break;
            }

            Held? Run(bool whole, bool none, out string why)
            {
                why = string.Empty;
                using var stage = new PlayedStage(scene, who, skins, true) { Thrust = new LastThrust(), WholeSlide = whole, NoDraw = none };
                AnimBody[] bodies = [new(stage.BonesOf(0), stage.Roots[0].Scale.Y, true), new(stage.BonesOf(1), stage.Roots[1].Scale.Y, true)];
                if (AnimCast.Open(library, tile, bodies, plays, AnimsClipWord.Dressed, out var cannot) is not { } cast)
                {
                    why = $"cannot be played ({cannot})";
                    return null;
                }

                stage.Play.Start(cast);
                var said = string.Empty;
                stage.World.Engine.Note += line =>
                {
                    if (line.Contains("for the pull-out", StringComparison.Ordinal))
                        said = line[(line.IndexOf(':') + 2)..];
                };
                // Where the animation alone has each spot this frame: read as it is laid, less what all of the body was moved by. In each body's own space, in metres of the
                // world: where a body is drawn is the engine's to say in its step, so its place in the world is not the same before that and after.
                var laid = new Vector3[2][];
                Vector3[] Now(int b)
                {
                    var editor = stage.World.Editors[b];
                    return [.. spots.Select(s => stage.Fakes[b].Now(s, 0).Pos * editor.WorldPerModel)];
                }

                // How far each knee and elbow is bent, in degrees: thigh against shin, upper arm against forearm.
                float[] Bends(int b)
                {
                    float Bend(string a, string m, string c, string d)
                    {
                        Vector3 At(string bone) => stage.Fakes[b].Now(bone, 0).Pos;
                        var (one, two) = (At(m) - At(a), At(d) - At(c));
                        return one.LengthSquared() < 1e-10f || two.LengthSquared() < 1e-10f ? 0f : MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(one), Vector3.Normalize(two)), -1f, 1f)) * 180f / MathF.PI;
                    }

                    return [Bend("j_asi_a_l", "j_asi_b_l", "j_asi_c_l", "j_asi_d_l"), Bend("j_asi_a_r", "j_asi_b_r", "j_asi_c_r", "j_asi_d_r"), Bend("j_ude_a_l", "j_ude_b_l", "j_ude_b_l", "j_te_l"), Bend("j_ude_a_r", "j_ude_b_r", "j_ude_b_r", "j_te_r")];
                }

                stage.AfterLay = () =>
                {
                    for (var b = 0; b < 2; b++)
                    {
                        var slid = stage.World.Editors[b].DirectionToModel(stage.Slid[b]);
                        laid[b] = [.. Now(b).Select(p => p - slid)];
                    }
                };

                var (seen, usualDeep) = (0, float.MinValue);
                for (var t = 0f; t < 8f; t += Dt)
                {
                    stage.Step(Dt);
                    if (t >= 2f && float.IsFinite(stage.Plugged))
                        (seen, usualDeep) = (seen + 1, MathF.Max(usualDeep, stage.Plugged));
                }

                if (trace)
                    Console.WriteLine(FormattableString.Invariant($"    {Kind(whole, none)} by itself: {string.Join("; ", Enumerable.Range(0, 2).Select(b => string.Join(" ", Now(b).Take(7).Zip(laid[b], (n, l) => (Vector3.Distance(n, l) * 100f).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)))))} cm off as laid (hands, feet, hips, chest, head of each)"));
                if (seen < 150 || usualDeep < 0.01f)
                {
                    why = "nothing of the one is in the other";
                    return null;
                }

                void Outs(bool on)
                {
                    stage.World.Members[0].KeepOut = on && stage.FirstGives ? stage.World.Members[1] : null;
                    stage.World.Members[1].KeepOut = on && !stage.FirstGives ? stage.World.Members[0] : null;
                }

                Vector3[] last = [], before = [];
                float[] bentLast = [];
                var (began, jerk, fast, bending) = (false, 0f, 0f, 0f);
                var jerkAt = string.Empty;
                void Go()
                {
                    stage.Step(Dt);
                    var now = Now(0).Concat(Now(1)).ToArray();
                    var bent = Bends(0).Concat(Bends(1)).ToArray();
                    if (began && last.Length > 0)
                        fast = MathF.Max(fast, now.Zip(last, Vector3.Distance).Max());
                    if (began && bentLast.Length > 0)
                        bending = MathF.Max(bending, bent.Zip(bentLast, (x, y) => MathF.Abs(x - y)).Max());
                    if (began && before.Length > 0)
                    {
                        var sudden = now.Select((p, i) => (p - 2f * last[i] + before[i]).Length()).ToArray();
                        var at = Array.IndexOf(sudden, sudden.Max());
                        if (sudden.Max() > jerk)
                            (jerk, jerkAt) = (sudden.Max(), $"{spots[at % spots.Length]} of body {at / spots.Length + 1}");
                        if (trace && sudden.Max() > 0.004f)
                            Console.WriteLine(FormattableString.Invariant($"    {Kind(whole, none)} sudden: {sudden.Max() * 1000f:F1} mm at {spots[at % spots.Length]} of body {at / spots.Length + 1}, clock {stage.Play.Clock:F3}, clears {stage.Thrust.Clears * 100f:F2}, cue till {stage.Cue.Till:F2} since {stage.Cue.Since:F2}"));
                    }

                    (before, last, bentLast) = (last, now, bent);
                }

                for (var t = 6f; t > 0.5f * Dt; t -= Dt)
                {
                    stage.Cue = new StrokeCue(true, t, PullOut: true);
                    Outs(t <= IntimateState.PullOutLead);
                    Go();
                    began |= stage.Thrust.On;
                    if (trace && t < 0.9f && !whole && !none)
                        Console.WriteLine(FormattableString.Invariant($"    till {t:F3}: clock {stage.Play.Clock:F3} clears {stage.Thrust.Clears * 100f:F2}; {string.Join("; ", stage.World.Members.Take(2).Select((m, b) => $"body {b + 1} asked {m.DrawNow.Length() * 100f:F2} went {m.AlongGone.Length() * 100f:F2} along {m.Along.Length() * 100f:F2} hips off {Vector3.Distance(Now(b)[Hips], laid[b][Hips]) * 100f:F2} by {m.DrawnBy}"))}"));
                }

                if (!began)
                {
                    why = "no stroke known to end on";
                    return null;
                }

                var gives = stage.FirstGives ? 0 : 1;
                var (giver, taker) = (stage.World.Members[gives], stage.World.Members[1 - gives]);
                var plug = giver.Plugs.FirstOrDefault(p => p.Found && !p.IsTongue);
                var held = new Held { Gives = gives, Off = [new float[spots.Length], new float[spots.Length]] };
                var (frames, under, deepest) = (0, -1f, Vector3.Zero);
                var clock = 0f;
                stage.World.AfterStep = () =>
                {
                    if (clock < 1.2f || plug == null)
                        return;

                    // The plug's line as it is drawn, and how deep it is under the other's skin, walked out from its root.
                    var editor = stage.World.Editors[gives];
                    var line = new List<Vector3>();
                    for (var i = 0; i < plug.Count; i++)
                        line.Add(editor.ToWorld(BodyFrame.At(editor, plug.Names[i], out var at) ? at : stage.Fakes[gives].Now(plug.Names[i]).Pos));
                    if (line.Count >= 2)
                        line.Add(line[^1] + (line[^1] - line[^2]) * MathF.Max(plug.Setup.TipLength, 0f));
                    var inside = false;
                    if (taker.Touch is { } skin && stage.World.Editors[1 - gives] is { } body && skin.Begin(body, stamp++))
                    {
                        for (var i = 0; i + 1 < line.Count; i++)
                        {
                            for (var k = i == 0 ? 1 : 0; k <= 3; k++)
                            {
                                var off = skin.Off(Vector3.Lerp(line[i], line[i + 1], k / 3f), LinkEngine.RestSkips);
                                if (float.IsNaN(off))
                                    off = inside ? -TouchSkin.Reach * skin.Size : TouchSkin.Reach * skin.Size;
                                else
                                    inside = off < 0f;
                                if (-off > under)
                                {
                                    (under, deepest) = (-off, Vector3.Lerp(line[i], line[i + 1], k / 3f));
                                    // Where on the other body that is: the bone of theirs it is nearest.
                                    string[] near = ["j_kao", "j_kubi", "j_sebo_c", "j_sebo_b", "j_mune_l", "j_mune_r", "j_kosi", "j_asi_a_l", "j_asi_a_r", "j_asi_b_l", "j_asi_b_r", "j_te_l", "j_te_r"];
                                    var found = near.Select(n => BodyFrame.At(body, n, out var at) ? (Name: n, Far: Vector3.Distance(body.ToWorld(at), deepest)) : (Name: n, Far: float.PositiveInfinity)).Where(x => float.IsFinite(x.Far)).ToList();
                                    held.UnderAt = found.Count > 0 && found.MinBy(x => x.Far) is var (name, far) ? FormattableString.Invariant($"{name}, {far * 100f:F0} cm from it, {(i + k / 3f) / MathF.Max(line.Count - 1, 1) * 100f:F0} in 100 of the way from the root") : string.Empty;
                                }
                            }
                        }
                    }

                    held.Turned = MathF.Max(held.Turned, plug.OutSwing * 180f / MathF.PI);
                };

                for (var t = 0f; t < 1.7f; t += Dt)
                {
                    clock = t;
                    stage.Cue = new StrokeCue(On: true, Since: t, PullOut: true);
                    Outs(true);
                    Go();
                    if (trace && !whole && !none && t == 0f)
                    {
                        // How the legs of each are, for what they let the hips do: all in the body's own space, up as the world has it.
                        for (var b = 0; b < 2; b++)
                        {
                            var (member, editor) = (stage.World.Members[b], stage.World.Editors[b]);
                            var up = Vector3.Normalize(editor.DirectionToModel(Vector3.UnitY));
                            var (asked, went) = (editor.DirectionToModel(member.DrawNow) * 100f, (Now(b)[Hips] - laid[b][Hips]) * 100f);
                            string Ways(Vector3 v) => FormattableString.Invariant($"{v.Length():F1} cm ({Vector3.Dot(v, up):F1} up, {(v - up * Vector3.Dot(v, up)).Length():F1} level)");
                            Console.WriteLine($"    body {b + 1}: asked {Ways(asked)}, went {Ways(went)}");
                            foreach (var foot in member.Feet)
                            {
                                var (hip, knee, ankle) = (foot.RestUpper.Pos, foot.RestLower.Pos, foot.RestEnd.Pos);
                                var (thigh, shin) = (knee - hip, ankle - knee);
                                Console.WriteLine(FormattableString.Invariant($"      leg: thigh {Vector3.Dot(-thigh, up) / MathF.Max(thigh.Length(), 1e-5f):F2} upright, shin {Vector3.Dot(-shin, up) / MathF.Max(shin.Length(), 1e-5f):F2} upright, knee bent {foot.Leg.Was.Bend / DeformMath.RadiansPerDegree:F0} degrees, hip {Vector3.Dot(hip, up) * editor.WorldPerModel * 100f:F0}, knee {Vector3.Dot(knee, up) * editor.WorldPerModel * 100f:F0}, ankle {Vector3.Dot(ankle, up) * editor.WorldPerModel * 100f:F0} cm up"));
                            }
                        }
                    }

                    if (trace && (int)(t * 60f + 0.5f) % 12 == 0)
                        Console.WriteLine(FormattableString.Invariant($"    {Kind(whole, none)} {t:F2} s: clears {stage.Thrust.Clears * 100f:F1}, hips of the giver {Vector3.Distance(Now(gives)[Hips], laid[gives][Hips]) * 100f:F1}, of the taker {Vector3.Distance(Now(1 - gives)[Hips], laid[1 - gives][Hips]) * 100f:F1} cm off; plug turned {(plug?.OutSwing ?? 0f) * 180f / MathF.PI:F0} ({plug?.OutTurnPick}), shown {plug?.OutWeight ?? 0f:F2}, pose depth {stage.Deep * 100f:F1}"));
                    if (t < 1.2f)
                        continue;

                    frames++;
                    var both = new Vector3[2][];
                    for (var b = 0; b < 2; b++)
                    {
                        var now = both[b] = Now(b);
                        for (var i = 0; i < spots.Length; i++)
                            held.Off[b][i] += Vector3.Distance(now[i], laid[b][i]) * 100f;
                    }

                    held.Frames.Add(both);
                }

                stage.World.AfterStep = null;
                for (var b = 0; b < 2; b++)
                {
                    for (var i = 0; i < spots.Length; i++)
                        held.Off[b][i] /= Math.Max(frames, 1);
                }

                (held.Clears, held.Jerk, held.JerkAt, held.Fast, held.Bending, held.Under, held.Said) = (stage.Thrust.Clears * 100f, jerk * 1000f, jerkAt, fast * 100f, bending, under * 100f, said);
                held.By = whole ? (byte)(Enumerable.Range(0, 2).FirstOrDefault(b => stage.Slid[b] != Vector3.Zero, -1) is var slid and >= 0 ? slid == gives ? 1 : 2 : 3) : none ? (byte)3 : giver.DrawnBy;
                var drawer = held.By == 1 ? giver : held.By is 2 or 4 ? taker : null;
                (held.Asked, held.Gone) = (drawer == null || whole ? 0f : (drawer.DrawNow.Length() + drawer.LeanNow.Length()) * 100f, drawer == null || whole ? 0f : held.By == 4 ? held.Off[1 - gives][Head] : drawer.AlongGone.Length() * 100f);
                held.Mouth = giver.Plugs.Any(p => !p.IsTongue && (p.Target ?? p.OutOf ?? p.OutLast ?? p.LastTarget) is { } socket && ReferenceEquals(socket.Owner, taker) && socket.Setup.Template == PartTemplates.Mouth);
                // A hand of the other one that lies near the hips that drew back.
                if (drawer != null)
                {
                    var (mover, other) = (ReferenceEquals(drawer, giver) ? gives : 1 - gives, ReferenceEquals(drawer, giver) ? 1 - gives : gives);
                    Vector3 World(int b, string spot) => stage.World.Editors[b].ToWorld(stage.Fakes[b].Now(spot, 0).Pos);
                    held.HandNearHips = MathF.Min(Vector3.Distance(World(other, "j_te_l"), World(mover, "j_kosi")), Vector3.Distance(World(other, "j_te_r"), World(mover, "j_kosi"))) * 100f;
                }

                return held;
            }

            var before = Run(true, false, out var why);
            if (before == null)
            {
                (nothingIn, unknown) = (nothingIn + (why.StartsWith("nothing", StringComparison.Ordinal) ? 1 : 0), unknown + (why.StartsWith("no stroke", StringComparison.Ordinal) ? 1 : 0));
                if (trace || named.Length > 0)
                    Console.WriteLine($"  {tile.Anim.Cover}: {why}");
                continue;
            }

            if (Run(false, false, out why) is not { } after)
            {
                Console.WriteLine($"  {tile.Anim.Cover}: {why}, with the hips drawing back only");
                continue;
            }

            if (Run(false, true, out why) is not { } none || none.Frames.Count != after.Frames.Count)
            {
                Console.WriteLine($"  {tile.Anim.Cover}: {why}, with nobody drawing");
                continue;
            }

            // What the draw itself moved each spot by, against the same moment with nobody drawing.
            for (var b = 0; b < 2; b++)
            {
                after.ByDraw[b] = new float[spots.Length];
                for (var i = 0; i < spots.Length; i++)
                    after.ByDraw[b][i] = after.Frames.Zip(none.Frames, (d, n) => Vector3.Distance(d[b][i], n[b][i]) * 100f).Average();
            }

            tried++;
            rows.Add((before, after, none));
            string Limbs(Held h, int b, float[]? of = null) => FormattableString.Invariant($"hands {(of ?? h.Off[b])[0]:F1} {(of ?? h.Off[b])[1]:F1}, feet {(of ?? h.Off[b])[2]:F1} {(of ?? h.Off[b])[3]:F1}, knees {(of ?? h.Off[b])[7]:F1} {(of ?? h.Off[b])[8]:F1}, elbows {(of ?? h.Off[b])[9]:F1} {(of ?? h.Off[b])[10]:F1}, hips {(of ?? h.Off[b])[Hips]:F1}, chest {(of ?? h.Off[b])[Chest]:F1}, head {(of ?? h.Off[b])[Head]:F1}");
            string Who(Held h) => h.By == 1 ? "the giver" : h.By == 2 ? "the taker" : h.By == 4 ? "the taker's head" : "nobody";
            Console.WriteLine(FormattableString.Invariant($"  {tile.Anim.Cover}: out by {after.Clears:F1} cm{(after.Mouth ? ", of a mouth" : string.Empty)}"));
            Console.WriteLine(FormattableString.Invariant($"    all of {Who(before)} moved: giver {Limbs(before, before.Gives)}; taker {Limbs(before, 1 - before.Gives)}; jerk {before.Jerk:F1}, under the skin {before.Under:F1}, turned {before.Turned:F0}"));
            Console.WriteLine(FormattableString.Invariant($"    hips of {Who(after)} draw {after.Gone:F1} of {after.Asked:F1}: giver {Limbs(after, after.Gives)}; taker {Limbs(after, 1 - after.Gives)}; jerk {after.Jerk:F1} ({after.JerkAt}), bends {after.Bending:F1} degrees a frame at the most, under the skin {after.Under:F1}{(after.UnderAt.Length > 0 ? $" (by {after.UnderAt})" : string.Empty)}, turned {after.Turned:F0}{(after.By is 1 or 2 && after.HandNearHips < 22f ? FormattableString.Invariant($"; a hand of the other one {after.HandNearHips:F0} cm from those hips") : "")}"));
            Console.WriteLine(FormattableString.Invariant($"    of that the draw itself, against nobody drawing: giver {Limbs(after, after.Gives, after.ByDraw[after.Gives])}; taker {Limbs(after, 1 - after.Gives, after.ByDraw[1 - after.Gives])}; nobody drawing, under the skin {none.Under:F1}"));
            Console.WriteLine($"      {after.Said}");
            if (Moved(after) is >= 0 and var moved && after.ByDraw[moved][Hips] > 3f && MathF.Max(after.ByDraw[moved][Chest], after.ByDraw[moved][Head]) > 0.5f * after.ByDraw[moved][Hips])
                Console.WriteLine(FormattableString.Invariant($"    {tile.Anim.Cover}: chest and head of the one who draws go {after.ByDraw[moved][Chest]:F1} and {after.ByDraw[moved][Head]:F1} cm with hips that go {after.ByDraw[moved][Hips]:F1}: more than half of it"));
        }

        Console.WriteLine($"{tried} pulled out; {nothingIn} with nothing in, {unknown} with no stroke known; {all.Elapsed.TotalSeconds:F0} s");
        if (rows.Count == 0)
            return 0;

        string Say(IEnumerable<float> of)
        {
            var list = of.Select(v => (double)v).ToList();
            return list.Count == 0 ? "none" : FormattableString.Invariant($"{AnimsClipWord.At(list, 0.5):F1} in the middle, {AnimsClipWord.At(list, 0.9):F1} at 90 in 100, {list.Max():F1} at the most");
        }

        // The body that moved, by its hips: its hands and its feet.
        static int Moved(Held h) => h.By == 1 ? h.Gives : h.By is 2 or 4 ? 1 - h.Gives : -1;
        IEnumerable<float> Of(Func<(Held Whole, Held Drawn, Held None), Held> pick, int from, int to, bool mover, bool byDraw = false)
            => rows.Select(pick).Where(h => Moved(h) >= 0).SelectMany(h => (byDraw ? h.ByDraw : h.Off)[mover ? Moved(h) : 1 - Moved(h)].Skip(from).Take(to - from));
        IEnumerable<float> OfDrawn(int from, int to, bool mover) => rows.Where(r => Moved(r.Drawn) >= 0).SelectMany(r => r.Drawn.ByDraw[mover ? Moved(r.Drawn) : 1 - Moved(r.Drawn)].Skip(from).Take(to - from));
        Console.WriteLine($"of a mouth: {rows.Count(r => r.Drawn.Mouth)} of {rows.Count}; there the head of the one whose mouth it is leans back in {rows.Count(r => r.Drawn.By == 4)}, the giver's hips draw in {rows.Count(r => r.Drawn.Mouth && r.Drawn.By == 1)}, the taker's in {rows.Count(r => r.Drawn.Mouth && r.Drawn.By == 2)}");
        Console.WriteLine($"who draws: the giver {rows.Count(r => r.Drawn.By == 1)}, the taker {rows.Count(r => r.Drawn.By == 2)}, nobody {rows.Count(r => r.Drawn.By == 3)}; before, all of the giver moved {rows.Count(r => r.Whole.By == 1)}, of the taker {rows.Count(r => r.Whole.By == 2)}, nobody {rows.Count(r => r.Whole.By == 3)}");
        Console.WriteLine($"asked for, cm: {Say(rows.Select(r => r.Drawn.Clears))}");
        Console.WriteLine($"the hips went, of what was asked, in 100: {Say(rows.Where(r => r.Drawn.Asked > 0.1f).Select(r => 100f * r.Drawn.Gone / r.Drawn.Asked))}");
        Console.WriteLine($"hands of the one who moved, cm off: before {Say(Of(r => r.Whole, 0, 2, true))}; now {Say(Of(r => r.Drawn, 0, 2, true))}; by the draw itself {Say(OfDrawn(0, 2, true))}");
        Console.WriteLine($"feet of the one who moved, cm off: before {Say(Of(r => r.Whole, 2, 4, true))}; now {Say(Of(r => r.Drawn, 2, 4, true))}; by the draw itself {Say(OfDrawn(2, 4, true))}");
        Console.WriteLine($"chest of the one who moved, cm off: before {Say(Of(r => r.Whole, 5, 6, true))}; now {Say(Of(r => r.Drawn, 5, 6, true))}; by the draw itself {Say(OfDrawn(5, 6, true))}");
        Console.WriteLine($"head of the one who moved, cm off: before {Say(Of(r => r.Whole, 6, 7, true))}; now {Say(Of(r => r.Drawn, 6, 7, true))}; by the draw itself {Say(OfDrawn(6, 7, true))}");
        var larger = rows.Where(r => Moved(r.Drawn) is >= 0 and var m && r.Drawn.ByDraw[m][Hips] >= 4f).ToList();
        Console.WriteLine($"where the draw took the hips 4 cm or more ({larger.Count}): chest or head went more than half as far in {larger.Count(r => MathF.Max(r.Drawn.ByDraw[Moved(r.Drawn)][Chest], r.Drawn.ByDraw[Moved(r.Drawn)][Head]) > 0.5f * r.Drawn.ByDraw[Moved(r.Drawn)][Hips])}, 80 in 100 or more in {larger.Count(r => r.Drawn.ByDraw[Moved(r.Drawn)][Chest] >= 0.8f * r.Drawn.ByDraw[Moved(r.Drawn)][Hips])}");
        Console.WriteLine($"knees and elbows of the one who moved, by the draw itself, cm: knees {Say(OfDrawn(7, 9, true))}, elbows {Say(OfDrawn(9, 11, true))}; bent the most in a frame on the way, degrees: before {Say(rows.Select(r => r.Whole.Bending))}; now {Say(rows.Select(r => r.Drawn.Bending))}");
        Console.WriteLine($"hands and feet of the other one, cm off: before {Say(Of(r => r.Whole, 0, 4, false))}; now {Say(Of(r => r.Drawn, 0, 4, false))}; by the draw itself {Say(OfDrawn(0, 4, false))}");
        Console.WriteLine($"where nobody draws, hands and feet of both, cm off: {Say(rows.Where(r => r.Drawn.By == 3).SelectMany(r => r.Drawn.Off[0].Take(4).Concat(r.Drawn.Off[1].Take(4))))}");
        Console.WriteLine($"most sudden move on the way, mm a frame a frame, knees and elbows too: before {Say(rows.Select(r => r.Whole.Jerk))}; now {Say(rows.Select(r => r.Drawn.Jerk))}");
        Console.WriteLine($"the plug's line under the other's skin, cm: before {Say(rows.Select(r => r.Whole.Under))}, under at all {rows.Count(r => r.Whole.Under > 0f)}; now {Say(rows.Select(r => r.Drawn.Under))}, under at all {rows.Count(r => r.Drawn.Under > 0f)}; with nobody drawing {Say(rows.Select(r => r.None.Under))}");
        Console.WriteLine($"the plug turned at its root, degrees: before {Say(rows.Select(r => r.Whole.Turned))}; now {Say(rows.Select(r => r.Drawn.Turned))}; with nobody drawing {Say(rows.Select(r => r.None.Turned))}");
        Console.WriteLine($"a hand of the other one within 22 cm of the hips that drew: {rows.Count(r => r.Drawn.By is 1 or 2 && r.Drawn.HandNearHips < 22f)} of {rows.Count(r => r.Drawn.By is 1 or 2)}");
        return 0;

        static string Kind(bool whole, bool none) => whole ? "whole" : none ? "nobody" : "drawn";
    }

    /// <summary> One pull-out as it is held: how far each spot of each body is from where the animation has it, in cm, and where each was in every frame of that. </summary>
    private sealed class Held
    {
        public int Gives;
        public float[][] Off = [];
        public float[][] ByDraw = new float[2][];
        public readonly List<Vector3[][]> Frames = new();
        public float Clears, Jerk, Fast, Bending, Under, Turned, Asked, Gone, HandNearHips = float.MaxValue;
        public string JerkAt = string.Empty, UnderAt = string.Empty;
        public byte By;
        public bool Mouth;
        public string Said = string.Empty;
    }
}
