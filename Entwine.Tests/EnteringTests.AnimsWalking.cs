using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Tests;

internal static partial class EnteringTests
{
    private static readonly string[] Trunk = ["n_hara", "j_kosi", "j_sebo_b", "j_sebo_c", "j_kao", "j_te_l", "j_te_r"], Feet = ["j_asi_d_l", "j_asi_d_r"];

    /// <summary> The game's walk on a saved body: hips and legs as the clip has them, as much as the game is in it, and all else as it was saved, carried along. </summary>
    private static Xform[] WalkOn(SavedBody body, Xform[] game, AnimsPlayTests.Going going, float time, float share)
    {
        going.At(time);
        var (names, parents) = (body.Skeletons[0].Names, body.Skeletons[0].Parents);
        var walks = (Xform[])game.Clone();
        for (var i = 0; i < names.Length; i++)
        {
            if (parents[i] < 0)
                continue;
            var (was, above, now) = (game[i], game[parents[i]], walks[parents[i]]);
            var back = Quaternion.Conjugate(above.Rot);
            var (place, turn) = (Vector3.Transform(was.Pos - above.Pos, back), Quaternion.Normalize(back * was.Rot));
            if ((names[i] is "n_hara" or "j_kosi" || names[i].StartsWith("j_asi")) && going.Body.IndexOf(names[i]) >= 0)
            {
                var local = going.Local(names[i]);
                turn = Quaternion.Normalize(Quaternion.Slerp(turn, local.Rotation, share));
                if (names[i] == "n_hara")
                    place = Vector3.Lerp(place, new Vector3(local.Translation.X, local.Translation.Y, local.Translation.Z), share);
            }

            walks[i] = new Xform(now.Pos + Vector3.Transform(place, now.Rot), Quaternion.Normalize(now.Rot * turn), was.Scale);
        }

        // Face and hair stay on the head.
        var (head, on) = (game[body.At["j_kao"]], walks[body.At["j_kao"]]);
        var by = Quaternion.Normalize(on.Rot * Quaternion.Conjugate(head.Rot));
        for (var i = names.Length; i < walks.Length; i++)
            walks[i] = new Xform(on.Pos + Vector3.Transform(game[i].Pos - head.Pos, by), Quaternion.Normalize(by * game[i].Rot), game[i].Scale);
        return walks;
    }

    /// <summary> "anims-walk saved FOLDER [scene=N] [each=N] [draws] [glides]": the carries of the mods on the bodies of a saved scene, with the whole engine on top, while the user walks:
    /// against the same while they stand, all but the carrier's legs has to stay as it is. "draws": the carrier's hips are drawn back by 10 cm meanwhile, as for a pull-out. "glides": without steps. </summary>
    internal static int AnimsWalkSaved(string folder, string[] args)
    {
        int Arg(string name, int otherwise) => args.FirstOrDefault(a => a.StartsWith(name + "=", StringComparison.Ordinal)) is { } one ? int.Parse(one[(name.Length + 1)..]) : otherwise;
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "pluginConfigs", "Entwine", "scenes");
        if (!Directory.Exists(root) || !Directory.Exists(AnimsFind.Mods))
            return 1;

        using var library = AnimsPlay.Library(folder);
        var tiles = library.Tiles.Where(t => t.People == 2 && t.Kind.Folder == AnimFolder.Carrying).OrderBy(t => t.Name, StringComparer.Ordinal).Where((_, i) => i % Arg("each", 1) == 0).ToArray();
        var scenes = Directory.GetDirectories(root).Order().ToArray();
        var scene = ReadScene(scenes[Math.Clamp(Arg("scene", scenes.Length - 1), 0, scenes.Length - 1)]);
        var me = Math.Max(scene.Bodies.FindIndex(b => b.Local), 0);
        var others = Enumerable.Range(0, scene.Bodies.Count).Where(i => i != me && !scene.Bodies[i].NoAdult).ToArray();
        if (others.Length == 0)
        {
            Console.WriteLine($"{Path.GetFileName(scene.Folder)}: nobody but the user in it");
            return 0;
        }

        int[] who = [me, others[0]];
        var skins = new BodySurface?[2];
        using (var first = new PlayedStage(scene, who, null, false))
        {
            first.Step(1f / 60f);
            for (var b = 0; b < 2; b++)
                skins[b] = SkinAsInGame(scene, first.Bodies[b], first.World.Members[b]);
        }

        Console.WriteLine(FormattableString.Invariant($"== {Path.GetFileName(scene.Folder)}: c{scene.Bodies[me].Kind:D4} and c{scene.Bodies[others[0]].Kind:D4}"));
        foreach (var tile in tiles)
        {
            foreach (var mine in new[] { 0, 1 })
                Console.WriteLine($"  {tile.Name} as {(mine == 0 ? "the first" : "the second")}: {WalkOne(library, tile, scene, who, skins, mine, args.Contains("draws"), args.Contains("glides"))}");
        }

        return 0;
    }

    private static string WalkOne(AnimLibrary library, AnimTile tile, SavedScene scene, int[] who, BodySurface?[] skins, int mine, bool draws, bool glides)
    {
        const float dt = 1f / 60f;
        using var walks = new PlayedStage(scene, who, skins, true) { Steps = glides ? null : new Strides() };
        using var stands = new PlayedStage(scene, who, skins, true) { Steps = new Strides() };
        var going = AnimsPlayTests.Going.Of(walks.Bodies[0].Kind);
        if (going == null)
            return "no walk";
        IReadOnlyList<FittedMotion>? cast = null;
        foreach (var stage in new[] { walks, stands })
        {
            AnimBody[] bodies = [new(stage.BonesOf(0), stage.Roots[0].Scale.Y, true), new(stage.BonesOf(1), stage.Roots[1].Scale.Y, true)];
            if (AnimCast.Open(library, tile, bodies, [mine, 1 - mine], AnimsClipWord.Dressed, out var why) is not { } opened)
                return why;
            cast = opened;
            stage.Play.Start(cast);
        }

        var carrier = cast![0].Carries ? 0 : cast[1].Carries ? 1 : -1;
        if (carrier < 0)
            return "nobody carries on these bodies";

        // The user really goes from the second second on for two and a half: in the other one only the game's pose walks, which is not seen under it.
        var (time, walking, goes) = (0f, false, 0f);
        foreach (var stage in new[] { walks, stands })
            stage.GameOf = (b, game, clock) => b == 0 && goes > 0f ? WalkOn(stage.Bodies[0], game, going, time, goes) : game;
        if (draws)
        {
            foreach (var stage in new[] { walks, stands })
                stage.AfterLay = () => (stage.World.Members[carrier].DrawnWay, stage.World.Members[carrier].DrawnGives, stage.World.Members[carrier].DrawnWith, stage.World.Members[1 - carrier].DrawnWay, stage.World.Members[1 - carrier].DrawnWith)
                    = (Vector3.Transform(new Vector3(0f, 0f, -0.1f), stage.Roots[carrier].Rot), true, stage.World.Members[1 - carrier], Vector3.Transform(new Vector3(0f, 0f, 0.1f), stage.Roots[carrier].Rot), stage.World.Members[carrier]);
        }

        var hips = new List<float>();
        var (off, laid, sudden, was, bad, high, low) = (0f, 0f, 0f, 0f, 0, 0f, 0f);
        var (worst, when) = (string.Empty, string.Empty);
        var (last, before, lastStands, beforeStands) = (new Vector3[2], new Vector3[2], new Vector3[2], new Vector3[2]);
        for (var k = 0; k < 330; k++)
        {
            time += dt;
            walking = k is >= 120 and < 270;
            goes = Math.Clamp(goes + (walking ? dt : -dt) / 0.2f, 0f, 1f);
            if (walking)
            {
                var step = Vector3.Transform(new Vector3(0f, 0f, 1.95f * dt), walks.Roots[0].Rot);
                for (var b = 0; b < 2; b++)
                    walks.Roots[b].Pos += step;
            }

            walks.Step(dt);
            stands.Step(dt);
            if (k < 60)
                continue;
            for (var b = 0; b < 2; b++)
            {
                var size = walks.Roots[b].Scale.Y;
                foreach (var bone in b == carrier ? Trunk : [.. Trunk, .. Feet])
                {
                    var (one, other) = (walks.Fakes[b].Now(bone, 0).Pos, stands.Fakes[b].Now(bone, 0).Pos);
                    bad += one.X + one.Y + one.Z is var sum && !float.IsFinite(sum) ? 1 : 0;
                    var much = Vector3.Distance(one, other) * size;
                    if (much > off)
                    {
                        // How far that is off the carrier's nearer knee in both says whether it lies on a leg and goes along with that.
                        float Knee(PlayedStage on) => new[] { "j_asi_b_l", "j_asi_b_r" }.Min(k => Vector3.Distance(on.Fakes[carrier].WorldNow(k), on.Fakes[b].WorldNow(bone)));
                        (off, worst) = (much, FormattableString.Invariant($"{(b == carrier ? "carrier" : "carried")} {bone} at {time:F2}, {Knee(walks) * 100f:F0} cm off a knee of the carrier, standing {Knee(stands) * 100f:F0}; {string.Join("; ", new[] { walks, stands }.Select(on => string.Join(", ", on.World.Members.Select(m => $"kiss {m.KissPartner?.Label} lift {m.KissLift:F3} hug {m.HugPartner?.Label} hands {string.Join('+', m.Hands.Select(h => $"{(h.Act != null ? h.Act.Phase.ToString() : h.Pinned ? "pin" : "-")}"))}"))))}"));
                    }
                }
            }

            if (k is > 180 and < 270)
                hips.Add(Vector3.Distance(walks.Fakes[carrier].Now("j_kosi", 0).Pos, walks.Found[carrier][walks.Bodies[carrier].At["j_kosi"]].Pos) * walks.Roots[carrier].Scale.Y);
            for (var f = 0; f < 2; f++)
            {
                var size = walks.Roots[carrier].Scale.Y;
                var (now, found) = (walks.Fakes[carrier].Now(Feet[f], 0).Pos * size, walks.Found[carrier][walks.Bodies[carrier].At[Feet[f]]].Pos * size);
                var nowStands = stands.Fakes[carrier].Now(Feet[f], 0).Pos * size;
                laid = MathF.Max(laid, Vector3.Distance(now, found));
                (high, low) = (MathF.Max(high, now.Y), MathF.Min(low == 0f ? 9f : low, now.Y));
                if (k > 62 && (now - 2f * last[f] + before[f]).Length() > sudden)
                {
                    var (l, r) = (walks.Game[0][walks.Bodies[0].At["j_asi_a_l"]].Pos, walks.Game[0][walks.Bodies[0].At["j_asi_a_r"]].Pos);
                    when = FormattableString.Invariant($"at {time:F2}, where the game has the user face {MathF.Atan2(-(l - r).Z, (l - r).X) * 180f / MathF.PI:F0} degrees off, hips {0.5f * (l + r).Y:F2} up");
                }

                if (k > 62)
                    (sudden, was) = (MathF.Max(sudden, (now - 2f * last[f] + before[f]).Length()), MathF.Max(was, (nowStands - 2f * lastStands[f] + beforeStands[f]).Length()));
                (before[f], last[f], beforeStands[f], lastStands[f]) = (last[f], now, lastStands[f], nowStands);
            }
        }

        return FormattableString.Invariant($"{(carrier == 0 ? "the user" : "the other")} carries; the engine has the hips {hips.Min() * 100f:F1} to {hips.Max() * 100f:F1} cm off while they walk; all but the legs {off * 1000f:F1} mm off ({worst}); the engine moves the feet {laid * 1000f:F0} mm at the most, ankles {low * 100f:F0} to {high * 100f:F0} cm, sudden {sudden * 1000f:F0} mm {when} (standing {was * 1000f:F0}); {walks.Bytes / Math.Max(walks.Lays, 1)} bytes a lay{(bad > 0 ? $"; {bad} BAD NUMBERS" : "")}");
    }
}
