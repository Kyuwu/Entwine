using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Tests;

namespace Entwine.Preview;

/// <summary> The effects an animation of the tab asks for, in the whole plugin: a game that only notes down what it is asked to show. </summary>
internal static partial class Shots
{
    private sealed class NotedEffects : IEffectOut
    {
        public readonly Dictionary<nint, (string Path, Vector3 At, Quaternion Turn, Vector3 Size)> Out = new();
        public readonly List<string> Asked = new();
        public Dictionary<string, string> Files = new();
        public bool Takes = true, Loses;
        public int Carried;
        private nint next;

        public bool Carry(IReadOnlyDictionary<string, string> files)
        {
            Carried++;
            Files = Takes ? new Dictionary<string, string>(files) : new Dictionary<string, string>();
            return Takes;
        }

        public nint Show(string path, Vector3 at, Quaternion turn, Vector3 size, float seconds)
        {
            Asked.Add(path);
            if (!Files.TryGetValue(path, out var file) || !File.Exists(file))
                return 0;
            Out[++next] = (path, at, turn, size);
            return next;
        }

        public bool Move(nint effect, Vector3 at, Quaternion turn, Vector3 size)
        {
            if (Loses || !Out.TryGetValue(effect, out var one))
                return false;
            Out[effect] = (one.Path, at, turn, size);
            return true;
        }

        public void End(nint effect) => Out.Remove(effect);
    }

    private sealed class NotedSounds : Sound.ISoundOut
    {
        public readonly List<Sound.ModVoice> Voices = new();
        public void Needed()
        {
        }

        public (float Left, float Right) HeardAt(Vector3 at) => (1f, 1f);
        public void Start(Sound.ModVoice voice) => Voices.Add(voice);
    }

    /// <summary> Feet that come down in an animation are heard on the ground there is. </summary>
    private static void AnimSteps(string root)
    {
        byte[] With(byte[] pap, byte[] timeline) => [.. pap.AsSpan(0, pap.Length - 16), .. timeline];
        MadeUpMod(Path.Combine(root, "mods"), AnimHug, "Gsit 1 2", ("j_pose01", With(AnimPap(new Vector3(0f, 0f, -0.15f), 0f, 2f, 0.03f), AnimEffectFiles.Steps(15, 45))), ("j_pose02", AnimPap(new Vector3(0f, 0f, 0.15f), 180f, 2f, 0.03f)));
        using var scene = new AnimScene(root);
        var (heard, asked, ground) = (new NotedSounds(), new List<string>(), 4UL);
        var step = AnimSoundFiles.One();
        (scene.Service.SoundOut, scene.Service.PretendGround) = (heard, _ => ground);
        scene.Service.PretendFile = path =>
        {
            lock (asked)
                asked.Add(path);
            return path.StartsWith("sound/foot/", StringComparison.Ordinal) ? step : null;
        };
        int In(float seconds)
        {
            var before = heard.Voices.Count;
            for (var i = 0; i < seconds * 60f; i++)
            {
                scene.Frame();
                System.Threading.Thread.Sleep(i % 4 == 0 ? 1 : 0);
            }

            return heard.Voices.Count - before;
        }

        scene.Click(AnimHug);
        scene.Until(() => scene.Playing == AnimHug, 400);
        In(2f);
        var (stone, name) = (In(4f), asked.LastOrDefault(a => a.StartsWith("sound/foot/", StringComparison.Ordinal)) ?? "none");
        ground = 0x700A;
        var carpet = In(4f);
        var other = asked.Last(a => a.StartsWith("sound/foot/", StringComparison.Ordinal));
        ground = 0;
        var none = In(4f);
        ground = 4;
        scene.Game.Config.AnimSounds = false;
        var muted = In(4f);
        scene.Game.Config.AnimSounds = true;
        AnimCheck($"steps: two in each round, heard on the ground there is ({stone} in two rounds, {name}; then {carpet}, {other}); none on no ground ({none}), and none while they are muted ({muted})",
            stone == 4 && carpet == 4 && none == 0 && muted == 0 && name.Contains("fs_stone_", StringComparison.Ordinal) && other.Contains("fs_carpet_", StringComparison.Ordinal));
        scene.Service.Stop();
        AnimCheck("steps: and none once it is over", In(3f) == 0);
    }

    private static void AnimEffectsShow(string root)
    {
        // A hug with a glow in the hand of the first and hearts at the feet of the second, which go on without an end; and one for adults with the same.
        byte[] With(byte[] pap, byte[] timeline) => [.. pap.AsSpan(0, pap.Length - 16), .. timeline];
        byte[] Glow(short at, int frames) => AnimEffectFiles.Timeline((at, frames, "vfx/x/glow.avfx", -1, default, default, 0.5f));
        var hearts = AnimEffectFiles.Timeline((0, 0, "vfx/x/hearts.avfx", -1, default, default, 1f));
        void Mod(string name, string emotes, (string, byte[]) one, (string, byte[]) two)
        {
            MadeUpMod(Path.Combine(root, "mods"), name, emotes, one, two);
            var place = Path.Combine(root, "mods", name);
            File.WriteAllBytes(Path.Combine(place, "glow.avfx"), AnimEffectFiles.Effect([5], 30, ["vfx/somebody/one.atex"]));
            File.WriteAllBytes(Path.Combine(place, "hearts.avfx"), AnimEffectFiles.Effect([-1], -1, []));
            File.WriteAllBytes(Path.Combine(place, "one.atex"), [1]);
            var meta = Path.Combine(place, "meta.json");
            File.WriteAllText(meta, File.ReadAllText(meta).Replace("\"Files\": { ", "\"Files\": { \"vfx/x/glow.avfx\": \"glow.avfx\", \"vfx/x/hearts.avfx\": \"hearts.avfx\", \"vfx/somebody/one.atex\": \"one.atex\", "));
        }

        Mod(AnimHug, "Gsit 1 2", ("j_pose01", With(AnimPap(new Vector3(0f, 0f, -0.15f), 0f, 2f, 0.03f), Glow(15, 0))), ("j_pose02", With(AnimPap(new Vector3(0f, 0f, 0.15f), 180f, 2f, 0.03f), hearts)));
        Mod(AnimJoined, "Gsit 3 4", ("j_pose03", With(AnimPap(new Vector3(0f, 0f, -0.10f), 0f, 1f, 0.012f), Glow(0, 15))), ("j_pose04", AnimPap(new Vector3(0f, 0.05f, 0.02f), 180f, 1f, 0.001f)));

        using var scene = new AnimScene(root);
        var game = new NotedEffects();
        (scene.Service.EffectOut, scene.Service.PretendFile) = (game, path => path.Contains("/eid_", StringComparison.Ordinal) ? AnimEffectFiles.Points(("j_te_r", 5, default, default)) : null);
        scene.Click(AnimHug);
        var came = scene.Until(() => game.Out.Count == 2, 400);
        scene.Run(0.1f);
        var hand = scene.Aria.Character.Now("j_te_r", 0).Pos;
        var glow = game.Out.Values.FirstOrDefault(o => o.Size.X < 0.9f);
        var feet = game.Out.Values.FirstOrDefault(o => o.Size.X > 0.9f);
        var inHand = MathF.Min(Vector3.Distance(glow.At, InWorld(scene.Aria, hand)), Vector3.Distance(glow.At, InWorld(scene.Lina, scene.Lina.Character.Now("j_te_r", 0).Pos)));
        AnimCheck(FormattableString.Invariant($"effects: both of an everyday one come after {came} frames, one in a hand ({inHand * 100f:F1} cm off it) at half its size, one at somebody's feet ({MathF.Min(Vector3.Distance(feet.At, InWorld(scene.Aria, default)), Vector3.Distance(feet.At, InWorld(scene.Lina, default))) * 100f:F1} cm)"),
            came >= 0 && inHand < 0.03f && MathF.Abs(glow.Size.X - 0.5f) < 1e-3f && MathF.Min(Vector3.Distance(feet.At, InWorld(scene.Aria, default)), Vector3.Distance(feet.At, InWorld(scene.Lina, default))) < 0.03f);
        AnimCheck("effects: the game is only asked for paths of Entwine's own, which lead to files that are there", game.Asked.All(a => a.StartsWith(ModEffects.Own, StringComparison.Ordinal)) && game.Files.Count == 3 && game.Files.Values.All(File.Exists));

        var most = 0;
        for (var i = 0; i < 60 * 9; i++)
        {
            scene.Frame();
            most = Math.Max(most, game.Out.Count);
        }

        AnimCheck($"effects: round after round there are no more than belong there ({most} at once, {game.Asked.Count} shown in all, the files told {game.Carried} times)", most <= 4 && game.Asked.Count is >= 5 and <= 8 && game.Carried <= 2);

        // At another pace what lasts to the end of the round does so still: no gap, and never two.
        scene.Game.Config.SetupFor("Aria Vale").AnimSpeed = 0.5f;
        scene.Run(4f);
        var (least, two) = (9, 0);
        for (var i = 0; i < 60 * 8; i++)
        {
            scene.Frame();
            var endless = game.Out.Values.Count(o => o.Size.X > 0.9f);
            (least, two) = (Math.Min(least, endless), Math.Max(two, endless));
        }

        scene.Game.Config.SetupFor("Aria Vale").AnimSpeed = 1f;
        AnimCheck($"effects: at half the pace one without an end is there all along ({least} to {two}), and is the same one", least == 1 && two == 1);

        // Over, in every way there is.
        scene.Service.Stop();
        scene.Run(0.1f);
        var gone = game.Out.Count == 0;
        scene.Run(4f);
        AnimCheck($"effects: over with the animation, and a little later their files as well ({game.Files.Count})", gone && game.Files.Count == 0 && scene.Untouched);
        scene.Click(AnimHug);
        scene.Until(() => game.Out.Count == 2, 400);
        scene.Click(AnimJoined);
        scene.Until(() => scene.Playing == AnimJoined, 400);
        scene.Run(0.3f);
        AnimCheck($"effects: another animation takes over: those of the one before are gone ({game.Out.Count})", game.Out.Count == 1);
        scene.Leaves(scene.Lina);
        scene.Run(1f);
        AnimCheck("effects: and with the other one gone there are none", game.Out.Count == 0);
        scene.Returns(scene.Lina);
        scene.Run(1f);

        // The game took it away by itself, as at a change of zone: it is let go of, and comes again with the next round.
        scene.Click(AnimHug);
        scene.Until(() => game.Out.Count == 2, 400);
        game.Loses = true;
        game.Out.Clear();
        scene.Run(0.2f);
        game.Loses = false;
        var none = game.Out.Count == 0;
        AnimCheck("effects: one the game took away by itself is let go of, and comes again with the next round", none && scene.Until(() => game.Out.Count == 2, 300) >= 0);
        scene.Service.Stop();
        scene.Run(1f);

        // Penumbra is not there: nothing is shown, and it is not asked again and again.
        (game.Takes, game.Carried) = (false, 0);
        game.Asked.Clear();
        scene.Run(4f);
        scene.Click(AnimHug);
        scene.Run(5f);
        AnimCheck($"effects: without Penumbra the animation plays and nothing is shown ({game.Asked.Count} asked, told {game.Carried} times)", scene.Playing == AnimHug && game.Out.Count == 0 && game.Asked.Count == 0 && game.Carried <= 3);
        scene.Service.Stop();

        // Adult content off: nobody looked at what a mod's effect shows.
        using var mild = new AnimScene(root, adult: false, kept: "mild");
        var second = new NotedEffects();
        mild.Service.EffectOut = second;
        mild.Click(AnimHug);
        mild.Run(4f);
        AnimCheck("effects: with adult content off none of a mod's own is shown, as nobody looked at what is in it", mild.Playing == AnimHug && second.Asked.Count == 0);

        static unsafe Vector3 InWorld(Body of, Vector3 model)
        {
            var root = ((FFXIVClientStructs.FFXIV.Client.Graphics.Render.Skeleton*)of.Character.Skel)->Transform;
            return (Vector3)root.Position + Vector3.Transform(model * (Vector3)root.Scale, (Quaternion)root.Rotation);
        }
    }
}
