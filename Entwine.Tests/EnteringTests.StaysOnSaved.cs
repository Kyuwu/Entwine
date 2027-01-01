using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    /// <summary> "stays-saved SCENE.. [loads=2] [anus=0] [share=0.5] [seconds=3]": saved scenes as they stood, twice: as they are, and with every vagina (and anus) holding so many loads.
    /// Says how far the real skin of each belly comes out and how far its openings stay open, by the models' own vertices. No name is printed. </summary>
    public static void StaysOnSaved(string folder, float loads, float inAnus, float share, float seconds)
    {
        using var plain = new SavedTogether(folder);
        using var full = new SavedTogether(folder);
        foreach (var stage in (SavedTogether[])[plain, full])
        {
            stage.Step(1f / 60f);
            foreach (var (body, _, member) in stage.All)
                (member.Surface, member.InAnimation) = (SkinAsInGame(stage.Scene, body, member), true);
        }

        static bool Holds(SocketState socket) => socket.Setup.Template is PartTemplates.Vagina or PartTemplates.Anus;
        for (var k = 0; k < seconds * 60f; k++)
        {
            foreach (var (_, _, member) in full.All)
            {
                foreach (var socket in member.Sockets.Where(Holds))
                    socket.Setup.BulgeStays = share >= 0f ? share : socket.Setup.BulgeStays;
                LinkEngine.SayHolds(member, loads, inAnus);
            }

            plain.Step(1f / 60f);
            full.Step(1f / 60f);
        }

        var c = System.Globalization.CultureInfo.InvariantCulture;
        Console.WriteLine($"{Path.GetFileName(folder.TrimEnd('\\', '/'))}: every vagina holds {loads.ToString("0.#", c)} loads, every anus {inAnus.ToString("0.#", c)}");
        string[] skip = ["_hir", "_met", "_ear", "_nek", "_wrs", "_rir", "_ril", "b0003_top"];
        for (var b = 0; b < full.All.Count; b++)
        {
            var (body, fake, member) = full.All[b];
            var holding = member.Sockets.Where(Holds).ToList();
            if (holding.Count == 0 || member.Editor is not { } editor || !full.Now.From.Present[b] || !full.Now.To.Present[b])
            {
                Console.WriteLine($"   body {b + 1}: {(holding.Count == 0 ? "no vagina or anus" : "not in the scene at this moment")}");
                continue;
            }

            foreach (var socket in holding)
            {
                var e = socket.Enter;
                Console.WriteLine(FormattableString.Invariant($"   body {b + 1}, {socket.Setup.Template}: {(socket.Found ? "found" : "not on this body")}, {e.Stays * 100f:F0} % of a bulge stays (set to {socket.Setup.BulgeStays * 100f:F0} %, bulge {socket.Setup.BulgeSize * 100f:F0} %); the plug's own bulge {e.Bulge * 100f:F0} %, {e.Depth * 100f:F1} cm in")
                                  + FormattableString.Invariant($"; open {e.Open * 100f:F0} % of its full opening for {e.Filled:0.#} loads in it, its edge {2f * e.SpreadWorld * 1000f:F1} mm wider than the animation has it ({2f * socket.EdgeHalfWorld * 1000f:F1} mm across by its skin there, so {2f * LinkEngine.OpenHalfOf(socket) * 1000f:F1} mm now; what fills it shows {2f * Math.Clamp(LinkEngine.OpenHalfOf(socket), Cum.CumSim.BeadLeast, Cum.CumSim.BeadMost) * 1000f:F0} mm across){(socket.Setup.AutoOpen ? string.Empty : " (does not open by itself)")}")
                                  + FormattableString.Invariant($" [mix {e.DriveMix:F2}, weight {socket.Weight:F2}, fits {socket.Setup.OpenToFit} x{socket.Setup.FitWidth:F2}, half {e.FitHalf * 1000f:F1} mm, girth {e.Girth:F2}, \"Opens\" x{LinkEngine.OpeningFactor(socket.Setup):F2}]"));
            }

            var file = body.Table != null && File.Exists(body.Table) ? body.Table : Path.Combine(full.Scene.Folder, "human.pbd");
            var meshes = ModelsOf(full.Scene, body, BindOf(body), File.Exists(file) ? RaceDeform.Parse(File.ReadAllBytes(file), out _) : null,
                name => !skip.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase)), new HashSet<string>(SurfaceRules.ShaftChain, StringComparer.Ordinal), new List<string>());
            Xform Root(SavedTogether stage) => Mix(stage.Now.From.Root[b], stage.Now.To.Root[b], stage.Now.Share);
            var (root, frame) = (Root(full), BodyFrame.Of(editor));
            var (front, up, hips) = (Vector3.Normalize(Vector3.Transform(frame.Front, root.Rot)), Vector3.Normalize(Vector3.Transform(frame.Up, root.Rot)), fake.WorldNow("j_kosi", 0));
            var (most, forward, moved, low, high, elsewhere, all) = (0f, 0f, 0, float.MaxValue, float.MinValue, 0f, 0);
            var scratch = new Matrix4x4[body.Total];

            // What shows in each full opening, against the drawn skin: how near skin comes to its middle line beside it, and how much skin lies over it.
            var fills = holding.Where(s => s.Found && s.Enter.Filled > 0f && LinkEngine.StaysOpenFor(s.Setup, s.Enter.Filled) > 0f).Select(s =>
            {
                var (wide, top, sunk) = Cum.CumSim.BeadShape(LinkEngine.OpenHalfOf(s), s.Enter.Filled);
                var way = s.HasIntoBody ? -Vector3.Normalize(s.WorldIntoBody) : -Vector3.UnitY;
                return (Socket: s, Wide: wide, Tall: top + sunk, Sunk: sunk, Way: way);
            }).ToList();
            var (beside, over, near) = (Enumerable.Repeat(float.MaxValue, fills.Count).ToArray(), new int[fills.Count], new int[fills.Count]);
            // The skin's outermost level round the middle line, in rings 2 mm wide out to 16 mm.
            var rings = fills.Select(_ => Enumerable.Repeat(float.MinValue, 8).ToArray()).ToList();
            // The drawn triangles near each, for a map of the skin as seen from straight out.
            var faces = fills.Select(_ => new List<(Vector3 A, Vector3 B, Vector3 C)>()).ToList();
            foreach (var mesh in meshes)
            {
                var with = Skinned(mesh, body, root, NowOf(fake, body), scratch);
                for (var f = 0; f < fills.Count; f++)
                {
                    var spot = fills[f].Socket.CanalWorld;
                    for (var k = 0; k + 2 < mesh.Corners.Length; k += 3)
                    {
                        var (p, q, r) = (with[mesh.Corners[k]], with[mesh.Corners[k + 1]], with[mesh.Corners[k + 2]]);
                        if (Vector3.DistanceSquared(p, spot) < 0.05f * 0.05f)
                            faces[f].Add((p, q, r));
                    }
                }

                var without = Skinned(mesh, plain.All[b].Body, Root(plain), NowOf(plain.All[b].Fake, plain.All[b].Body), scratch);
                all += with.Length;
                for (var v = 0; v < with.Length; v++)
                {
                    var off = with[v] - without[v];
                    var above = Vector3.Dot(with[v] - hips, up);
                    for (var f = 0; f < fills.Count; f++)
                    {
                        var from = with[v] - fills[f].Socket.CanalWorld;
                        var level = Vector3.Dot(from, fills[f].Way);
                        var aside = (from - fills[f].Way * level).Length();
                        if (aside > 0.04f || level < -0.02f || level > 0.04f)
                            continue;

                        near[f]++;
                        if (aside < 0.016f)
                            rings[f][(int)(aside / 0.002f)] = MathF.Max(rings[f][(int)(aside / 0.002f)], level);
                        // Beside it: from its underside to its top. Over it: above its top, within the middle half of it.
                        if (level >= -fills[f].Sunk && level <= fills[f].Tall - fills[f].Sunk)
                            beside[f] = MathF.Min(beside[f], aside);
                        if (level > fills[f].Tall - fills[f].Sunk && aside < 0.5f * fills[f].Wide)
                            over[f]++;
                    }
                    if (above is < -0.12f or > 0.40f)
                        elsewhere = MathF.Max(elsewhere, off.Length());
                    (most, forward) = (MathF.Max(most, off.Length()), MathF.Max(forward, Vector3.Dot(off, front)));
                    if (off.Length() <= 0.001f)
                        continue;

                    (moved, low, high) = (moved + 1, MathF.Min(low, above), MathF.Max(high, above));
                }
            }

            Console.WriteLine(FormattableString.Invariant($"   body {b + 1}: its skin comes out {most * 1000f:F1} mm at the most ({forward * 1000f:F1} mm of it forward); {moved} of {all} points move more than 1 mm")
                              + (moved > 0 ? FormattableString.Invariant($", from {low * 100f:F0} to {high * 100f:F0} cm above the hips") : string.Empty)
                              + FormattableString.Invariant($"; far from the belly at most {elsewhere * 1000f:F2} mm"));
            for (var f = 0; f < fills.Count; f++)
                Console.WriteLine(FormattableString.Invariant($"   body {b + 1}, {fills[f].Socket.Setup.Template}: what fills it shows {2f * fills[f].Wide * 1000f:F1} mm across and {fills[f].Tall * 1000f:F1} mm high, ")
                                  + FormattableString.Invariant($"its top {(fills[f].Tall - fills[f].Sunk) * 1000f:F1} mm over the spot plugs aim for; of the {near[f]} drawn skin points near, ")
                                  + (beside[f] < float.MaxValue ? FormattableString.Invariant($"the nearest beside it is {beside[f] * 1000f:F1} mm from its middle line") : "none is beside it")
                                  + FormattableString.Invariant($", and {over[f]} lie over its middle half"));
            for (var f = 0; f < fills.Count; f++)
                Console.WriteLine("      skin's outermost level by distance from the middle line (mm, against the fill's own surface there): " + string.Join(", ", rings[f].Select((level, ring) =>
                {
                    var share = (ring * 0.002f + 0.001f) / fills[f].Wide;
                    var own = share < 1f ? fills[f].Tall * MathF.Pow(1f - share * share, 0.6f) - fills[f].Sunk : float.NaN;
                    return FormattableString.Invariant($"{ring * 2}-{ring * 2 + 2}: {(level > float.MinValue ? (level * 1000f).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) : "none")} ({(float.IsNaN(own) ? "-" : (own * 1000f).ToString("F1", System.Globalization.CultureInfo.InvariantCulture))})");
                })));
            for (var f = 0; f < fills.Count; f++)
            {
                // Rows from the front of the body to the back, columns across the opening, 2 mm apart; where cum shows is the middle (0, 0).
                var (spot, way) = (fills[f].Socket.CanalWorld, fills[f].Way);
                var across = fills[f].Socket.Enter.SpreadAcrossWorld;
                across -= way * Vector3.Dot(across, way);
                if (across.LengthSquared() < 1e-6f)
                    continue;

                across = Vector3.Normalize(across);
                // The front is away from the body's other opening (the anus lies behind the vagina); the root's own front where there is no other.
                var along = Vector3.Normalize(Vector3.Cross(way, across));
                var other = holding.FirstOrDefault(s => s.Found && s.Setup.Template != fills[f].Socket.Setup.Template);
                var ahead = other == null ? front : other.Setup.Template == PartTemplates.Anus ? spot - other.WorldPos : other.WorldPos - spot;
                if (Vector3.Dot(along, ahead) < 0f)
                    along = -along;
                var aimed = fills[f].Socket.WorldPos - spot;
                Console.WriteLine(FormattableString.Invariant($"      {fills[f].Socket.Setup.Template}: the drawn skin seen from straight out, its level in mm against where cum shows (-- nothing within 4 cm: open); ")
                                  + FormattableString.Invariant($"the spot plugs aim for is {Vector3.Dot(aimed, along) * 1000f:F1} mm to the front, {Vector3.Dot(aimed, across) * 1000f:F1} across, {Vector3.Dot(aimed, way) * 1000f:F1} out of that; ")
                                  + FormattableString.Invariant($"{faces[f].Count} triangles; the way out is {Vector3.Dot(way, up) * 100f:F0} % up and {Vector3.Dot(way, front) * 100f:F0} % front; rows front to back, columns across, 2 mm apart"));
                for (var a = 14; a >= -14; a -= 2)
                {
                    var row = new System.Text.StringBuilder(FormattableString.Invariant($"        {a,4} mm: "));
                    for (var col = -8; col <= 8; col += 2)
                    {
                        var from = spot + along * (a * 0.001f) + across * (col * 0.001f) + way * 0.03f;
                        var nearest = float.MaxValue;
                        foreach (var (p, q, r) in faces[f])
                        {
                            // A ray into the body against one triangle (either face).
                            var (e1, e2) = (q - p, r - p);
                            var h = Vector3.Cross(-way, e2);
                            var det = Vector3.Dot(e1, h);
                            if (MathF.Abs(det) < 1e-12f)
                                continue;

                            var s = from - p;
                            var u = Vector3.Dot(s, h) / det;
                            var qv = Vector3.Cross(s, e1);
                            var v = Vector3.Dot(-way, qv) / det;
                            var t = Vector3.Dot(e2, qv) / det;
                            if (u >= 0f && v >= 0f && u + v <= 1f && t > 0f && t < nearest)
                                nearest = t;
                        }

                        row.Append(nearest < 0.07f ? FormattableString.Invariant($"{(0.03f - nearest) * 1000f,5:F0}") : "   --");
                    }

                    Console.WriteLine(row.ToString());
                }
            }

            foreach (var note in full.World.Notes.Where(n => n.StartsWith($"Body{b + 1} ", StringComparison.Ordinal) && (n.Contains("of a bulge stays") || n.Contains("belly out") || n.Contains("belly bulges") || n.Contains("belly comes out") || n.Contains(" opens"))).TakeLast(6))
                Console.WriteLine($"      {note}");
        }
    }
}
