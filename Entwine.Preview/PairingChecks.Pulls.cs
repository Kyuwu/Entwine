using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dalamud.Bindings.ImGui;
using Entwine.Clothes;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> How far the mouse has to go before clothes come off, on the bodies of the scenes saved on this computer, seen as in the game. </summary>
internal static partial class PairingChecks
{
    /// <summary> One body of a saved scene and how it moved. Its first two seconds, over and over. </summary>
    private sealed unsafe class SavedForm : IDisposable
    {
        public readonly FakeCharacter Character;
        public readonly bool Local;
        public readonly CharacterSetup Setup;
        private readonly List<(Xform Root, Xform[] Bones)> frames;
        private readonly int[] first;
        private int at;

        private SavedForm(FakeCharacter character, bool local, CharacterSetup setup, int[] first, List<(Xform, Xform[])> frames)
            => (Character, Local, Setup, this.first, this.frames) = (character, local, setup, first, frames);

        public Vector3 Root => frames[0].Root.Pos;

        /// <summary> The next frame of how it moved. </summary>
        public void Step()
        {
            var (root, bones) = frames[at++ % frames.Count];
            (Character.Skel->Transform.Position, Character.Skel->Transform.Rotation, Character.Skel->Transform.Scale) = (root.Pos, root.Rot, root.Scale);
            for (var p = 0; p < Character.Partials.Length; p++)
            {
                for (var i = 0; i < Character.Partials[p].Bones.Count; i++)
                {
                    var (bone, now) = (Character.Partials[p].Bones[i], bones[first[p] + i]);
                    (bone.Pos, bone.Rot, bone.Scale) = (now.Pos, now.Rot, now.Scale);
                }
            }
        }

        public void Dispose() => Character.Dispose();

        private static Xform Then(in Xform above, in Xform local) => new(above.Pos + Vector3.Transform(local.Pos * above.Scale, above.Rot), Quaternion.Normalize(above.Rot * local.Rot), above.Scale * local.Scale);

        private static Xform Back(in Xform x)
        {
            var (rot, scale) = (Quaternion.Conjugate(x.Rot), Vector3.One / x.Scale);
            return new Xform(Vector3.Transform(-x.Pos, rot) * scale, rot, scale);
        }

        public static string[] Folders()
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "pluginConfigs", "Entwine", "scenes");
            return Directory.Exists(root) ? Directory.GetDirectories(root).Where(static d => File.Exists(Path.Combine(d, "scene.json")) && File.Exists(Path.Combine(d, "poses.bin"))).OrderBy(static d => d, StringComparer.Ordinal).ToArray() : [];
        }

        public static List<SavedForm> Read(string folder, int most = 120)
        {
            var json = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "scene.json")))!;
            var members = json["members"]!.AsArray();
            var skeletons = members.Select(static node => node!["skeletons"]!.AsArray().Select(static s => (
                On: (int)s!["hangsOn"]!, By: (int)s["hangsBy"]!, Names: s["bones"]!.AsArray().Select(static n => (string?)n ?? string.Empty).ToArray(),
                Parents: s["parents"]!.AsArray().Select(static n => (int)n!).ToArray(), Values: s["rest"]!.AsArray().Select(static n => (float)n!).ToArray())).ToArray()).ToArray();
            var totals = skeletons.Select(static body => body.Sum(static s => s.Names.Length)).ToArray();
            var frames = members.Select(static _ => new List<(Xform, Xform[])>()).ToArray();
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(folder, "poses.bin")));
            if (reader.ReadInt32() != SceneRecorder.Magic || reader.ReadInt32() != SceneRecorder.Version)
                return [];
            var count = reader.ReadInt32();
            for (var b = 0; b < count; b++)
            {
                for (var left = reader.ReadInt32(); left > 0; left--)
                    reader.ReadInt32();
            }

            Xform One() => new(new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()), new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
            for (var f = 0; f < most && reader.BaseStream.Position < reader.BaseStream.Length; f++)
            {
                reader.ReadSingle();
                for (var b = 0; b < count; b++)
                {
                    if (!reader.ReadBoolean())
                        continue;

                    var (root, bones) = (One(), new Xform[totals[b]]);
                    for (var i = 0; i < bones.Length; i++)
                        bones[i] = One();
                    for (var i = 0; i < bones.Length; i++)
                        One();
                    frames[b].Add((root, bones));
                }
            }

            var all = new List<SavedForm>();
            for (var b = 0; b < count; b++)
            {
                if (frames[b].Count == 0)
                    continue;

                var (parts, first, rest, pose) = (skeletons[b], new int[skeletons[b].Length], new Xform[totals[b]], frames[b][0].Item2);
                var partials = new FakePartial[parts.Length];
                for (var (p, begins) = (0, 0); p < parts.Length; begins += parts[p].Names.Length, p++)
                {
                    var (on, by, names, parents, values) = parts[p];
                    first[p] = begins;
                    var chain = new Xform[names.Length];
                    for (var i = 0; i < names.Length; i++)
                    {
                        var v = values.AsSpan(i * 10, 10);
                        var local = new Xform(new Vector3(v[0], v[1], v[2]), new Quaternion(v[3], v[4], v[5], v[6]), new Vector3(v[7], v[8], v[9]));
                        chain[i] = parents[i] >= 0 && parents[i] < i ? Then(chain[parents[i]], local) : local;
                    }

                    var hung = new Xform(Vector3.Zero, Quaternion.Identity, Vector3.One);
                    if (p > 0 && on >= 0 && on < parts[0].Names.Length && by >= 0 && by < names.Length)
                        hung = Then(Then(rest[on], Then(Back(pose[on]), pose[begins + by])), Back(chain[by]));
                    partials[p] = new FakePartial { ConnectedParent = (short)on, ConnectedBone = (short)by };
                    for (var i = 0; i < names.Length; i++)
                    {
                        var bone = rest[begins + i] = p > 0 ? Then(hung, chain[i]) : chain[i];
                        partials[p].Bones.Add(new FakeBone { Name = names[i], Parent = parents[i], Pos = bone.Pos, Rot = bone.Rot, Scale = bone.Scale });
                    }
                }

                var setup = members[b]!["setup"].Deserialize<CharacterSetup>(new JsonSerializerOptions { IncludeFields = true })!;
                all.Add(new SavedForm(new FakeCharacter(Vector3.Zero, 0f, 1f, partials), (bool)members[b]!["local"]!, setup, first, frames[b]));
            }

            return all;
        }
    }

    /// <summary> The user and somebody else on a screen as big as the user's, seen by a camera as far off as in the game. </summary>
    private sealed class PullScene : IDisposable
    {
        public readonly FakeGame Game = new();
        public readonly Screen Screen;
        public readonly Body Mine, Other;
        private readonly Vector2 size = new(2560f, 1440f);
        private readonly SavedForm[] forms;
        private Vector3 eye, look;

        public PullScene(string fonts, SavedForm mine, SavedForm other)
        {
            forms = [mine, other];
            Screen = new Screen((int)size.X, (int)size.Y, fonts);
            var screen = Screen;
            Theme.PushIconFont = () =>
            {
                ImGui.PushFont(screen.IconFont);
                return IconFontPop.Instance;
            };
            Game.LogIn("Aria Vale");
            (Game.Config.Enabled, Game.Config.HandsEnabled, Game.Config.AdultContent, Game.Config.ActsOnSelf) = (true, false, true, true);
            foreach (var form in forms)
                form.Step();
            Mine = Game.Add("Aria Vale", mine.Character, SetupSource.Mine);
            var theirs = CharacterSetup.CreateOpen("Mira Sol");
            foreach (var hand in theirs.Hands!)
                hand.Enabled = false;
            theirs.Sanitize();
            Other = Game.Add("Mira Sol", other.Character, SetupSource.Debug, theirs);
            Game.Config.Companions = [new CompanionConfig { Name = Other.Name }];
            Game.Companions.Pretend = new Dictionary<string, CompanionView> { [Other.Name] = new(true, false, true, CompanionMode.Following, false, string.Empty) };
            Other.Member.FromCompanion = true;
            Game.Seat(Mine, 0, 1);
            Game.Seat(Other, 210, 1210);
            Game.Camera = Project;
            Game.Config.SetupFor(Mine.Name).Clothes.On = true;
            Game.Config.SetupFor(Other.Name).Clothes.On = true;
        }

        public void See(Body whom, float round, float far)
        {
            var hips = whom.Character.WorldNow("j_kosi");
            var chest = whom.Character.WorldNow("j_sebo_c");
            look = Vector3.Lerp(hips, chest, 0.5f);
            var forward = Vector3.Transform(Vector3.UnitZ, whom.Character.Rotation());
            eye = look + Vector3.Transform(new Vector3(forward.X, 0f, forward.Z), Quaternion.CreateFromAxisAngle(Vector3.UnitY, round)) * far + new Vector3(0f, 0.25f * far, 0f);
        }

        private Vector2? Project(Vector3 point)
        {
            var way = Vector3.Normalize(look - eye);
            var right = Vector3.Normalize(Vector3.Cross(way, Vector3.UnitY));
            var up = Vector3.Cross(right, way);
            var from = point - eye;
            var depth = Vector3.Dot(from, way);
            return depth < 0.1f ? null : size * 0.5f + new Vector2(Vector3.Dot(from, right), -Vector3.Dot(from, up)) * (size.Y / (0.822f * depth));
        }

        public Vector2? At(Vector3 point) => Project(point);

        public void Frame()
        {
            foreach (var form in forms)
                form.Step();
            Game.Frame();
            Screen.Frame(() =>
            {
                Game.Plugin.Acts.KeepOn = true;
                Game.Plugin.Acts.DrawOverlay();
            });
        }

        public void Run(int frames)
        {
            for (var k = 0; k < frames; k++)
                Frame();
        }

        public void Dispose()
        {
            foreach (var form in forms)
                form.Dispose();
        }
    }

    private static unsafe Quaternion Rotation(this FakeCharacter character) => character.Skel->Transform.Rotation;

    /// <summary> Pulls at every place with clothes on the bodies of a saved scene, eight ways, and says how far the mouse went. </summary>
    public static int RunPulls(string fonts, int which, char how)
    {
        var folders = SavedForm.Folders();
        var tally = new SortedDictionary<string, List<float>>(StringComparer.Ordinal);
        foreach (var folder in folders.Skip(which).Take(1))
        {
            var forms = SavedForm.Read(folder);
            if (forms.Find(static f => f.Local) is not { } mine || forms.Find(static f => !f.Local) is not { } other)
                continue;

            using var scene = new PullScene(fonts, mine, other);
            scene.Run(30);
            foreach (var whom in new[] { scene.Mine, scene.Other })
            foreach (var (round, far) in how is 'r' or 'l' or 's' ? new[] { (0.3f, 2.4f), (MathF.PI, 3f) } : [(0f, 3f), (0.7f, 2.2f), (MathF.PI, 3f)])
            {
                scene.See(whom, round, far);
                scene.Run(5);
                foreach (var spot in whom.Member.Runtime.Spots.ToList())
                {
                    if (!spot.Found || Grip.At(spot.Setup.Template) is (false, false))
                        continue;

                    for (var way = 0; way < 8; way += how is 'r' or 'l' or 's' ? 2 : 1)
                    {
                        var off = Pull(scene, whom, spot, way, how);
                        if (off == null)
                            break;

                        var at = Grip.At(spot.Setup.Template) switch { (true, true) => "waist and belly", (true, _) => "top", _ => "bottom" };
                        foreach (var name in new[] { "all", $"{(whom == scene.Mine ? "me   " : "other")} {at}", $"way {way * 45:000}" })
                        {
                            if (!tally.TryGetValue(name, out var list))
                                tally[name] = list = new();
                            list.Add(off.Value);
                        }
                    }
                }
            }
        }

        foreach (var (name, list) in tally)
        {
            var off = list.Where(static far => far < 9999f).Order().ToList();
            Console.WriteLine($"passed pulls {name,-24} {list.Count,4} tries, {off.Count,4} off: within 150 px {off.Count(static far => far <= 150f) * 100 / list.Count,3}%, 250 px {off.Count(static far => far <= 250f) * 100 / list.Count,3}%, 400 px {off.Count(static far => far <= 400f) * 100 / list.Count,3}%, 700 px {off.Count * 100 / list.Count,3}%; in the middle {(off.Count > 0 ? off[off.Count / 2] : 0f):0} px");
        }

        return 0;
    }

    /// <summary> Whether the hold under way is on clothes that may come off: not where a penis or a face shows in front of the place aimed at. </summary>
    private static bool OnClothes(ActInput acts)
    {
        const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        return typeof(ActInput).GetField("press", inside)!.GetValue(acts) is { } press && (Loose)press.GetType().GetField("Loose")!.GetValue(press)! != Loose.None;
    }

    /// <summary> Takes hold there and pulls that way, 0 to the right and on round clockwise, as fast as a hand does. How many pixels it took; 9999 when nothing came off within 700; null where no hand gets hold. </summary>
    private static float? Pull(PullScene scene, Body whom, SpotState spot, int way, char how)
    {
        if (scene.At(spot.WorldPos) is not { } from)
            return null;

        var (game, service) = (scene.Game, scene.Game.Plugin.Clothes);
        foreach (var (body, index) in new[] { (scene.Mine, 0), (scene.Other, 210) })
        {
            var clothes = game.Config.SetupFor(body.Name).Clothes;
            (clothes.Top.Before, clothes.Bottom.Before) = (null, null);
            (game.Wardrobe[index, Piece.Top], game.Wardrobe[index, Piece.Bottom]) = (new WornNow(FakeWardrobe.Shirt, 7, 0, string.Empty), new WornNow(FakeWardrobe.Trousers, 7, 0, string.Empty));
        }

        var put = game.Wardrobe.Log.Count;
        game.ClothesClock = (game.ClothesClock ?? 1_000_000) + 60_000;
        scene.Screen.MoveMouse(from);
        scene.Run(2);
        if (how == 'k')
        {
            // Let go it stays, as with Holds stay on; the next press takes it by its mark.
            game.Config.HandsStay = true;
            scene.Screen.Press(from);
            scene.Run(40);
            scene.Screen.Release();
            scene.Run(6);
            if (game.Plugin.Acts.Kept is not [{ Running: true, World: null }])
            {
                game.Plugin.Acts.LiftAll();
                scene.Run(30);
                return null;
            }
        }

        scene.Screen.Press(from);
        scene.Run(20);
        if (game.Plugin.Acts.Status is not { } status || !status.StartsWith("holding", StringComparison.Ordinal) || !OnClothes(game.Plugin.Acts))
        {
            scene.Screen.Release();
            scene.Run(3);
            return null;
        }

        var held = status;
        var goes = new Vector2(MathF.Cos(way * MathF.PI / 4f), MathF.Sin(way * MathF.PI / 4f));
        var far = 9999f;
        var metre = Vector2.Distance(scene.At(spot.WorldPos) ?? from, scene.At(spot.WorldPos + Vector3.UnitY * 0.1f) ?? from) * 10f;
        var (step, frames) = how switch { 'k' or 'f' => (14f, 22), 's' => (5f, 150), 'r' => (0f, 150), 'l' => (0f, 180), _ => (14f, 58) };
        for (var k = 1; k <= frames; k++)
        {
            // Rubbing: 14 cm from end to end, two times a second. A long stroke: 30 cm there and back again, 20 cm a second at its fastest.
            var gone = how switch { 'r' => 0.07f * metre * MathF.Sin(k / 60f * MathF.Tau * 2f), 'l' => 0.15f * metre * (1f - MathF.Cos(k / 60f * 1.33f)), _ => MathF.Min(700f, k * step) };
            scene.Screen.MoveMouse(from + goes * gone);
            scene.Frame();
            service.Tick();
            if (game.Wardrobe.Log.Count == put)
                continue;

            far = gone;
            break;
        }

        // A flick, and let go: it counts when the button comes up at the latest.
        if (how is 'k' or 'f' && far > 999f)
        {
            scene.Screen.Release();
            scene.Run(2);
            service.Tick();
            if (game.Wardrobe.Log.Count > put)
                far = 308f;
        }

        if (far < 999f == (how is 'r' or 'l') && Environment.GetEnvironmentVariable("ENTWINE_SAY") == "1")
            Console.WriteLine($"{(far > 999f ? "never" : "off")}: {whom.Name[..4]} {spot.Setup.Name} way {way * 45} [{held}] ends [{game.Plugin.Acts.Status}] tight {game.Plugin.Acts.TugSeen.Tight:F2}");

        scene.Screen.Release();
        scene.Run(3);
        for (var k = 0; k < 40 && game.Plugin.Acts.Status.StartsWith("holding", StringComparison.Ordinal); k++)
            scene.Frame();
        scene.Run(12);
        if (how == 'k' && far > 999f)
        {
            game.Plugin.Acts.LiftAll();
            scene.Run(30);
        }

        return far;
    }
}
