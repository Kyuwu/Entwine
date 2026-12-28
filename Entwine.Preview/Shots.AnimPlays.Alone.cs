using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Intimate;
using Entwine.Tests;
using GameCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

namespace Entwine.Preview;

/// <summary> Animations for the user alone, in the whole plugin: dances and poses, by themselves and with a companion that dances along where it stands. </summary>
internal static partial class Shots
{
    private const string AloneShuffle = "Shuffle", AloneTwirl = "Long Twirl", AloneMind = "Quiet Mind", AloneLate = "Vaginal Show";

    /// <summary> The files of made-up mods for one person, in a folder the finder knows nothing of: it has no list. </summary>
    private static string AloneMods(string root, string name)
    {
        root = Path.Combine(root, name);
        var mods = Path.Combine(root, "mods");
        MadeUpMods(mods);
        var place = Directory.CreateDirectory(Path.Combine(mods, "alone")).FullName;
        foreach (var (file, pap) in new[]
        {
            // The same dance for a man and for a woman, who stands a little further back in it.
            ("shuffle-m", AnimPap(new Vector3(0f, 0f, 0.10f), 0f, 2f, 0.03f)), ("shuffle-f", AnimPap(new Vector3(0f, 0f, -0.10f), 0f, 2f, 0.03f)),
            ("twirl", AnimPap(new Vector3(-0.12f, 0f, 0f), 90f, 3f, 0.02f)), ("mind", AnimPap(new Vector3(0.12f, -0.02f, 0f), 0f, 4f, 0.01f)), ("late", AnimPap(new Vector3(0f, -0.03f, 0.14f), 0f, 1f, 0.03f)),
        })
            File.WriteAllBytes(Path.Combine(place, $"{file}.pap"), pap);
        return root;
    }

    /// <summary> Puts them among what a library found, as the finder makes them: one part, which nobody gives or takes, and Dances or Solo for their folder. </summary>
    private static void AddAlone(AnimLibrary library, string root)
    {
        object Of(string field) => typeof(AnimLibrary).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(library)!;
        var mods = Path.Combine(root, "mods");
        AnimTile Tile(string name, AnimFolder folder, bool adult, params (int Race, string File)[] files)
        {
            var part = new AnimPart("alone", "", new EmoteId(AnimPlace.Free, 1, "emote/dance01_loop"), files.ToDictionary(f => f.Race, f => f.File), PartSide.Unknown, 0f, "") { Shown = files[0].File };
            var seen = files.Select(f => f.File).Distinct().ToDictionary(f => Path.Combine(mods, "alone", f),
                f => (ClipFacts?)ClipFacts.Read(new ClipReader(), Path.Combine(mods, "alone", f), model => AnimsClipFiles.Person(0, model), (PreviewCache)Of("previews"), out _));
            var anim = new FoundAnim { Id = $"alone/{name}", Name = name, Title = name, Mod = "alone", ModName = "Alone", Author = "", Sure = 1f, Why = "made up", Adult = adult, AdultWhy = "", Variants = [new AnimVariant("", [part])] };
            return new AnimTile(anim, [seen.Values.First()!], false) { Files = seen, Kind = new AnimKind(folder, AnimWays.None, true) };
        }

        typeof(AnimLibrary).GetField("tiles", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(library, (IReadOnlyList<AnimTile>)
        [
            Tile(AloneShuffle, AnimFolder.Dances, false, (101, "shuffle-m.pap"), (801, "shuffle-f.pap")), Tile(AloneTwirl, AnimFolder.Dances, false, (101, "twirl.pap")),
            Tile(AloneMind, AnimFolder.Solo, false, (101, "mind.pap")), Tile(AloneLate, AnimFolder.Dances, true, (101, "late.pap")), .. library.Tiles,
        ]);
    }

    private static AnimLibrary LibraryOf(AnimService service) => (AnimLibrary)typeof(AnimService).GetField("library", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(service)!;

    private static AnimScene AloneScene(string root, bool adult = true)
    {
        var scene = new AnimScene(root, adult);
        AddAlone(LibraryOf(scene.Service), root);
        scene.Until(() => scene.Hand.Seen.Tiles.Any(t => t.Name == AloneShuffle), 200, draws: true);
        return scene;
    }

    /// <summary> Where somebody's hips are against their own spot, in their own frame. </summary>
    private static Vector3 OnTheirSpot(AnimScene scene, Body body, float yaw)
        => Vector3.Transform(scene.Hips(body) - body.Character.WorldNow("n_root"), Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw * MathF.PI / 180f));

    private static void AnimAlone(string root)
    {
        root = AloneMods(root, "alone");
        AloneStillLooked(root);
        AloneByThemself(root);
        AloneAlong(root);
        AloneShot(root);
        AloneLeft(root);
        AloneChanges(root);
        AloneEnds(root);
        AloneStays(root);
    }

    /// <summary> Those for two are there first. Where there is none that may be seen, nothing is said of that until those for one were looked for as well. </summary>
    private static void AloneStillLooked(string root)
    {
        using var scene = AloneScene(root, adult: false);
        var library = LibraryOf(scene.Service);
        void Put(string field, object value) => typeof(AnimLibrary).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(library, value);
        string Says(bool complete, params AnimTile[] tiles)
        {
            Put("complete", complete);
            Put("tiles", (IReadOnlyList<AnimTile>)tiles);
            scene.Run(0.1f);
            scene.Hand.Frames(3);
            return scene.Hand.Seen.Quiet;
        }

        var late = library.Tiles.First(t => t is { Adult: true, Solo: false });
        var (none, noneYet, grown, grownYet) = (Says(true), Says(false), Says(true, late), Says(false, late));
        AnimCheck($"while those for one are still looked for nobody is told that there are none (\"{noneYet}\", then \"{none}\"; \"{grownYet}\", then \"{grown}\")",
            none == "No animations in your mods yet" && noneYet == "Looking through your mods, 100%" && grown == "The animations in your mods are for adults. Adult content is off." && grownYet == noneYet);
    }

    // ---- by themself ----

    private static void AloneByThemself(string root)
    {
        using (var scene = AloneScene(root))
        {
            AnimCheck($"what is for one person is on the wall with the rest ({string.Join(", ", scene.Hand.Seen.Tiles.Select(t => t.Name))})", scene.Service.Tiles.Count == 8 && scene.Hand.Seen.Tiles.Count == 8);
            IReadOnlyList<PreviewClip>? preview = null;
            scene.Until(() => (preview = scene.Service.Preview(scene.Service.Tiles.First(t => t.Name == AloneShuffle))) != null, 600, draws: true);
            AnimCheck("its preview is one figure", preview is { Count: 1 });

            scene.Service.Pick(AnimPerson.Nobody);
            var (user, most, last) = (scene.At, 0f, Array.Empty<Vector3>());
            scene.Each = () =>
            {
                var now = scene.Goes(scene.Aria, scene.Lina);
                for (var i = 0; i < last.Length; i++)
                    most = MathF.Max(most, Vector3.Distance(now[i], last[i]));
                last = now;
            };
            var plays = scene.Click(AloneShuffle);
            scene.Run(1f);
            AnimCheck(FormattableString.Invariant($"\"Just me\": one click, and it plays on the user where they stand (hips {scene.OffSpot(scene.Aria).Z:F3} m before the spot) and on nobody else (\"{scene.Service.Words}\")"),
                plays && MathF.Abs(scene.OffSpot(scene.Aria).Z - 0.10f) < 0.04f && Vector3.Distance(scene.Aria.Character.WorldNow("n_root"), user) < 1e-5f && scene.Lina.Character.PoseIsUntouched(out _) && scene.Service.Words == AloneShuffle && scene.Service.State == AnimState.Playing);
            var clock = scene.Layer.Clock;
            scene.Run(1f);
            AnimCheck(FormattableString.Invariant($"it goes by its own clock ({scene.Layer.Clock - clock:F3} s in a second), and to everything else the user loops"), Math.Abs(scene.Layer.Clock - clock - 1.0) < 0.02 && scene.Aria.Member is { Loops: true, Moving: false, Runtime: { Laid: true, Everyday: true } });
            AnimCheck("it is the last played now, and takes a heart as any other", scene.Service.Lately is [{ Name: AloneShuffle }] && Hearts(scene) == AloneShuffle);
            scene.Service.Swap();
            scene.Run(0.5f);
            AnimCheck("there are no parts to swap in it", scene.Service.Mine(scene.Service.Now!) == 0 && scene.Game.Config.AnimParts == null && scene.Playing == AloneShuffle);
            scene.Hand.Frames(2);
            scene.Hand.Click(scene.Hand.Seen.End);
            scene.Run(3f);
            AnimCheck(FormattableString.Invariant($"Stop: the user is as the game has them again, and nobody snapped ({most * 1000f:F0} mm in a frame at the most)"), scene.Untouched && !scene.Layer.Shows && scene.Service is { State: AnimState.Nothing, Words: "" } && most < 0.13f);
        }

        using (var scene = AloneScene(root))
        {
            // Lina is picked and out, but this is no dance. Tali is at home: she is not summoned for one either.
            var plays = scene.Click(AloneMind);
            scene.Run(1f);
            AnimCheck($"in Solo it is the user only, though a companion is picked (\"{scene.Service.With.Name}\", \"{scene.Service.Words}\")",
                plays && MathF.Abs(scene.OffSpot(scene.Aria).X - 0.12f) < 0.02f && scene.Lina.Character.PoseIsUntouched(out _) && scene.Game.Companions is { WithYouNow: "", StayNow: "" } && scene.Service.With.Name == "Lina Faye" && scene.Service.Words == AloneMind);
            // Out, but it does not show yet: nobody waits for it.
            scene.Service.Stop();
            scene.Run(1f);
            scene.Game.Companions.Pretend!["Lina Faye"] = Following with { Unseen = true };
            plays = scene.Click(AloneShuffle);
            scene.Run(1f);
            AnimCheck("a companion that does not show yet is not waited for, nor does it dance along unseen", plays && scene.Aria.Editor.Laid && scene.Lina.Character.PoseIsUntouched(out _) && scene.Game.Companions.StayNow.Length == 0);
            scene.Game.Companions.Pretend["Lina Faye"] = Following;
            var asked = (Queue<Action>)typeof(CompanionService).GetField("asked", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(scene.Game.Companions)!;
            scene.Service.Pick(scene.Service.People[1]);
            asked.Clear();
            plays = scene.Click(AloneShuffle);
            scene.Run(1f);
            AnimCheck($"a companion at home is not summoned for a dance: the user dances at once, and it stays picked ({scene.Service.With})",
                plays && asked.Count == 0 && scene.Service.With == new AnimPerson("Tali Moon", AnimJoins.Summoned) && scene.Aria.Editor.Laid && scene.Lina.Character.PoseIsUntouched(out _) && scene.Game.Config.AnimWith.Length == 0);
        }

        static string Hearts(AnimScene scene)
        {
            scene.Service.Love(scene.Service.Now!, true);
            return scene.Service.Tiles[0].Name;
        }
    }

    // ---- a companion dances along ----

    private static void AloneAlong(string root)
    {
        using var scene = AloneScene(root);
        var (home, most, last) = (scene.Lina.Character.WorldNow("n_root"), 0f, Array.Empty<Vector3>());
        void Watch()
        {
            var now = scene.Goes(scene.Aria, scene.Lina);
            for (var i = 0; i < last.Length; i++)
                most = MathF.Max(most, Vector3.Distance(now[i], last[i]));
            last = now;
        }

        scene.Each = Watch;
        var plays = scene.Click(AloneShuffle);
        scene.Run(1f);
        var (own, theirs) = (OnTheirSpot(scene, scene.Aria, scene.Yaw), OnTheirSpot(scene, scene.Lina, 90f));
        AnimCheck(FormattableString.Invariant($"in a dance the companion that is picked dances along, each by the file for their own body (hips {own.Z:F3} and {theirs.Z:F3} m before their own spot)"),
            plays && MathF.Abs(own.Z - 0.10f) < 0.04f && MathF.Abs(theirs.Z + 0.10f) < 0.04f && MathF.Abs(own.X) < 0.01f && MathF.Abs(theirs.X) < 0.01f);
        AnimCheck(FormattableString.Invariant($"it stays on its own spot and facing ({Vector3.Distance(home, scene.Lina.Character.WorldNow("n_root")) * 1000f:F1} mm off), and is asked to stay there and not with the user"),
            Vector3.Distance(home, scene.Lina.Character.WorldNow("n_root")) < 1e-5f && !scene.WithOf(scene.Lina).Away && scene.Game.Companions is { WithYouNow: "", StayNow: "Lina Faye" });
        var apart = 0f;
        for (var k = 0; k < 120; k++)
        {
            scene.Frame();
            apart = MathF.Max(apart, MathF.Abs(OnTheirSpot(scene, scene.Aria, scene.Yaw).Z - 0.10f - (OnTheirSpot(scene, scene.Lina, 90f).Z + 0.10f)));
        }

        AnimCheck(FormattableString.Invariant($"both go by the one clock ({apart * 1000f:F1} mm apart in it at the most), and the header says only what plays (\"{scene.Service.Words}\")"), apart < 0.002f && scene.Service.Words == AloneShuffle);
        scene.Each = null;
        (scene.Game.LayBytes, scene.Game.LayMs) = (0, 0);
        scene.Run(5f);
        AnimCheck(FormattableString.Invariant($"in the render hook nothing new is made ({scene.Game.LayBytes} bytes in 300 frames)"), scene.Game.LayBytes == 0);

        // Drawn anew for a moment, sent away and back, as a larger body: the user dances on all the time.
        var clock = scene.Layer.Clock;
        scene.Lina.Member.Present = false;
        scene.Run(1f);
        var alone = scene.Aria.Editor.Laid;
        scene.Lina.Member.Present = true;
        scene.Run(0.1f);
        AnimCheck("drawn anew it is back in the middle of it", alone && scene.Lina.Editor.Laid && scene.Playing == AloneShuffle);
        scene.Leaves(scene.Lina);
        scene.Run(2f);
        alone = scene.Aria.Editor.Laid && scene.Playing == AloneShuffle;
        scene.Returns(scene.Lina);
        scene.Run(0.5f);
        AnimCheck(FormattableString.Invariant($"sent away in the middle of it: the user dances on, and once it is back it does too ({scene.Layer.Clock - clock:F1} s later)"), alone && scene.Lina.Editor.Laid && scene.Playing == AloneShuffle && Math.Abs(scene.Layer.Clock - clock - 3.6) < 0.1);
        var (taller, before) = (AnimBones(801, false), scene.Log.Count);
        for (var i = 0; i < taller.Rest.Length; i++)
            taller.Rest[i] = taller.Rest[i] with { Translation = taller.Rest[i].Translation * 1.15f };
        PairScene.Wears(scene.Lina, taller, 801, home, 90f, 1.1f);
        var refits = scene.Until(() => scene.Log.Skip(before).Any(l => l.Contains("made to measure anew", StringComparison.Ordinal)), 200);
        scene.Run(0.5f);
        Thread.Sleep(50);
        scene.Run(1f);
        AnimCheck($"with another body it is made to measure anew after {refits} frames, and both go on", refits > 0 && !scene.Layer.Another && scene.Aria.Editor.Laid && scene.Lina.Editor.Laid && scene.Playing == AloneShuffle);

        (most, last, scene.Each) = (0f, [], Watch);
        scene.Service.Stop();
        scene.Run(3f);
        AnimCheck(FormattableString.Invariant($"Stop: both are as the game has them again, it goes on with what it did, and nobody snaps ({most * 1000f:F0} mm in a frame)"),
            scene.Untouched && scene.Game.Companions.StayNow.Length == 0 && most < 0.16f && Vector3.Distance(home, scene.Lina.Character.WorldNow("n_root")) < 1e-5f);
    }

    /// <summary> The shot of a dance with somebody who dances along on a spot of their own: with them while they are near enough, and no sway to and fro over that changes it. </summary>
    private static void AloneShot(string root)
    {
        using var scene = AloneScene(root);
        var plays = scene.Click(AloneShuffle);
        scene.Game.Plugin.Shots.Set(true, "a check");
        bool With(float apart)
        {
            var (most, least) = (0, 0);
            scene.Moves(scene.Lina, scene.At + new Vector3(apart, 0f, 0f));
            scene.Run(0.1f);
            for (var k = 0; k < 90; k++)
            {
                scene.Frame();
                _ = scene.Game.Deformer.Shown?.Two != null ? most++ : least++;
            }

            AnimCheck($"shot: with who dances along {apart:F1} m off it is one or the other all the time ({most} and {least} frames)", most == 0 || least == 0);
            return most > 0;
        }

        var has = new[] { 2f, 4.9f, 5.2f, 5.6f, 6.6f, 5.6f, 5.4f, 4.6f }.Select(With).ToArray();
        AnimCheck($"shot: somebody who dances along is in it from less than 5 m off, and until they are more than 6 m off ({string.Join(", ", has)})", plays && scene.Game.Shot.On && has.SequenceEqual([true, true, true, true, false, false, false, true]));
    }

    /// <summary> Whoever only dances along is let go of, and the user dances on. </summary>
    private static void AloneLeft(string root)
    {
        using (var scene = AloneScene(root))
        {
            foreach (var adult in new[] { false, true })
            {
                var plays = scene.Click(adult ? AloneLate : AloneShuffle);
                scene.Run(0.6f);
                plays &= scene.Aria.Editor.Laid && scene.Lina.Editor.Laid;
                scene.Lina.Member.Runtime.NoAdult = true;
                var (hers, his) = (0, 0);
                for (var k = 0; k < 60; k++)
                {
                    scene.Frame();
                    hers += scene.Lina.Editor.Laid || scene.Lina.Member.Runtime.Laid ? 1 : 0;
                    his += scene.Aria.Editor.Laid ? 1 : 0;
                }

                AnimCheck($"the one that dances along becomes a body that takes no part ({(adult ? "for adults" : "everyday")}): from that very frame on nothing is on it ({hers} of 60), and the user dances on ({his})", plays && hers == 0 && his == 60 && scene.Service.State == AnimState.Playing && scene.Game.Companions.StayNow.Length == 0);
                scene.Service.Stop();
                scene.Lina.Member.Runtime.NoAdult = false;
                scene.Run(1f);
                scene.Service.Pick(scene.Service.People.First(p => p.Name == "Lina Faye"));
            }

            scene.Lina.Member.Runtime.NoAdult = true;
            var alone = scene.Click(AloneShuffle);
            scene.Run(0.5f);
            AnimCheck("and with such a body it never dances along", alone && scene.Aria.Editor.Laid && !scene.Lina.Editor.Laid);
            scene.Aria.Member.Runtime.NoAdult = true;
            var laid = 0;
            for (var k = 0; k < 30; k++)
            {
                scene.Frame();
                laid += scene.Aria.Editor.Laid ? 1 : 0;
            }

            AnimCheck($"a user whose body takes no part gets none of these either ({scene.Service.Tiles.Count} tiles, laid on {laid} of 30 frames)", laid == 0 && scene.Service is { State: AnimState.Nothing, Tiles.Count: 0 });
        }

        using (var scene = AloneScene(root))
        {
            scene.Click(AloneShuffle);
            scene.Run(0.6f);
            scene.Game.Plugin.Tools.HoldAnimation([new HeldActor(5, 0x15000)], true);
            scene.Run(1f);
            AnimCheck("another plugin takes the one that dances along: it is let go of, and the user dances on", scene.Lina.Character.PoseIsUntouched(out _) && scene.Aria.Editor.Laid && scene.Service.State == AnimState.Playing);
            scene.Game.Plugin.Tools.HoldAnimation([], false);
            scene.Service.Stop();
            scene.Run(1f);

            // Somebody else is picked meanwhile.
            scene.Click(AloneShuffle);
            scene.Run(0.6f);
            var danced = scene.Lina.Editor.Laid;
            scene.Service.Pick(scene.Service.People.First(p => p.Name == "Tali Moon"));
            scene.Run(1f);
            AnimCheck($"somebody else picked: the user dances on, and the one that danced along stops ({scene.Service.With.Name})", danced && scene.Playing == AloneShuffle && scene.Aria.Editor.Laid && scene.Lina.Character.PoseIsUntouched(out _) && scene.Game.Companions.StayNow.Length == 0 && scene.Service.With.Name == "Tali Moon");
        }

        using (var scene = AloneScene(root))
        {
            // Nobody picked anybody: she stands on top as the last one, and is not out yet.
            scene.Leaves(scene.Lina);
            scene.Run(0.2f);
            var top = scene.Service.With;
            var plays = scene.Click(AloneShuffle);
            scene.Run(0.5f);
            scene.Returns(scene.Lina);
            AnimCheck($"a companion that stood on top at the click and is out only after it dances along then ({top})", plays && top == new AnimPerson("Lina Faye", AnimJoins.Summoned) && scene.Until(() => scene.Lina.Editor.Laid, 300) > 0);
        }

        using (var scene = AloneScene(root))
        {
            // Nobody is picked first, and then the companion that is out; and one that comes out only in the middle of it, while the first is still on its way out of the dance.
            scene.Service.Pick(AnimPerson.Nobody);
            scene.Click(AloneShuffle);
            scene.Run(1f);
            var (alone, home, clock) = (!scene.Lina.Editor.Laid, scene.Lina.Character.WorldNow("n_root"), scene.Layer.Clock);
            var (his, frames, most, last) = (0, 0, 0f, Array.Empty<Vector3>());
            scene.Each = () =>
            {
                var now = scene.Goes(scene.Aria, scene.Lina);
                for (var i = 0; i < last.Length; i++)
                    most = MathF.Max(most, Vector3.Distance(now[i], last[i]));
                (last, frames, his) = (now, frames + 1, his + (scene.Aria.Editor.Laid ? 1 : 0));
            };
            scene.Service.Pick(scene.Service.People.First(p => p.Name == "Lina Faye"));
            var joins = scene.Until(() => scene.Lina.Editor.Laid, 300) >= 0;
            scene.Run(1f);
            var apart = MathF.Abs(OnTheirSpot(scene, scene.Aria, scene.Yaw).Z - 0.10f - (OnTheirSpot(scene, scene.Lina, 90f).Z + 0.10f));
            AnimCheck(FormattableString.Invariant($"a companion picked in the middle of a dance dances along from there on, on its own spot and by the same clock ({apart * 1000f:F1} mm apart in it, {most * 1000f:F0} mm in a frame at the most)"),
                alone && joins && apart < 0.002f && scene.Layer.Clock > clock + 1.0 && Vector3.Distance(home, scene.Lina.Character.WorldNow("n_root")) < 1e-5f && scene.Game.Companions.StayNow == "Lina Faye" && most < 0.13f);
            scene.Each = () => (frames, his) = (frames + 1, his + (scene.Aria.Editor.Laid ? 1 : 0));
            scene.Service.Pick(scene.Service.People.First(p => p.Name == "Tali Moon"));
            var tali = scene.Comes("Tali Moon", 6, scene.At + new Vector3(1.2f, 0f, 0.5f));
            scene.Game.Companions.Pretend!["Tali Moon"] = Following;
            joins = scene.Until(() => tali.Editor.Laid, 300) >= 0;
            scene.Run(1f);
            AnimCheck($"one that comes out in the middle of it does as well, the first has stopped, and the user never did ({his} of {frames} frames)", joins && scene.Lina.Character.PoseIsUntouched(out _) && his == frames && scene.Game.Companions.StayNow == "Tali Moon" && scene.Playing == AloneShuffle);

            // Neither a body that has no part in it nor one whose file is gone is tried again in every frame.
            scene.Each = null;
            var lines = scene.Log.Count;
            tali.Member.Runtime.Race = 1101;
            scene.Run(1f);
            var quiet = !tali.Editor.Laid && scene.Aria.Editor.Laid && scene.Log.Count - lines == 1;
            scene.Service.Stop();
            scene.Run(1f);
            scene.Service.Pick(scene.Service.People.First(p => p.Name == "Lina Faye"));
            var file = Path.Combine(root, "mods", "alone", "shuffle-f.pap");
            File.Move(file, file + ".gone");
            lines = scene.Log.Count;
            var dances = scene.Click(AloneShuffle);
            for (var k = 0; k < 100; k++)
            {
                scene.Frame();
                Thread.Sleep(1);
            }

            File.Move(file + ".gone", file);
            AnimCheck($"a companion that cannot dance along is asked once and no more ({string.Join("; ", scene.Log.Skip(lines))})", quiet && dances && scene.Aria.Editor.Laid && !scene.Lina.Editor.Laid && scene.Log.Count - lines == 3);
        }
    }

    // ---- one after another, and what goes on beside it ----

    private static void AloneChanges(string root)
    {
        using (var scene = AloneScene(root))
        {
            var home = scene.Lina.Character.WorldNow("n_root");
            var (most, last) = (0f, Array.Empty<Vector3>());
            scene.Each = () =>
            {
                var now = scene.Goes(scene.Aria, scene.Lina);
                for (var i = 0; i < last.Length; i++)
                    most = MathF.Max(most, Vector3.Distance(now[i], last[i]));
                last = now;
            };
            var two = scene.Click(AnimHug);
            scene.Run(1f);
            two &= Vector3.Distance(scene.Lina.Character.WorldNow("n_root"), scene.At) < 1e-4f;
            var dance = scene.Click(AloneShuffle);
            scene.Run(1f);
            AnimCheck(FormattableString.Invariant($"a dance after one for two: the companion goes back to its own spot ({Vector3.Distance(home, scene.Lina.Character.WorldNow("n_root")) * 1000f:F1} mm off) and dances there"),
                two && dance && Vector3.Distance(home, scene.Lina.Character.WorldNow("n_root")) < 1e-4f && scene.Lina.Editor.Laid && scene.Game.Companions is { WithYouNow: "", StayNow: "Lina Faye" });
            two = scene.Click(AnimHug);
            scene.Run(1f);
            AnimCheck("and one for two after that: it comes to the user again", two && Vector3.Distance(scene.Lina.Character.WorldNow("n_root"), scene.At) < 1e-4f && scene.Game.Companions is { WithYouNow: "Lina Faye", StayNow: "" } && scene.Service.Words == $"{AnimHug} with Lina Faye");
            scene.Click(AloneMind);
            scene.Run(1f);
            AnimCheck("a pose after it lets go of the companion", scene.Lina.Character.PoseIsUntouched(out _) && scene.Game.Companions is { WithYouNow: "", StayNow: "" } && Vector3.Distance(home, scene.Lina.Character.WorldNow("n_root")) < 1e-4f);
            scene.Click(AloneTwirl);
            scene.Run(1f);
            AnimCheck(FormattableString.Invariant($"one dance after another, and nobody snapped in all of that ({most * 1000f:F0} mm in a frame at the most)"), scene.Playing == AloneTwirl && scene.Lina.Editor.Laid && most < 0.16f);
        }

        using (var scene = AloneScene(root))
        {
            // Adjusted before: nobody is put anywhere for a dance, so that stays as it is.
            var tools = scene.Game.Plugin.Tools;
            tools.ViewOf(tools.Who("Lina Faye")).LineUp.Toggle?.Invoke();
            scene.Run(0.5f);
            var on = tools.LineUpWith("Lina Faye") is { On: true };
            scene.Click(AloneShuffle);
            scene.Run(1f);
            var view = tools.ViewOf(tools.Who("Lina Faye"));
            AnimCheck($"Adjust from before the click goes on beside a dance (\"{view.LineUp.WhyNot}\")", on && tools.LineUpWith("Lina Faye") is { On: true } && view.LineUp.WhyNot.Length == 0 && scene.Lina.Editor.Laid && scene.Playing == AloneShuffle);
            scene.Click(AnimHug);
            scene.Run(0.5f);
            AnimCheck("and one for two ends it as ever", tools.LineUpWith("Lina Faye") is { On: false } && scene.Playing == AnimHug);
        }

        using (var scene = AloneScene(root))
        {
            // One for adults, and whose name has a word in it for something two do.
            scene.Click(AloneLate);
            scene.Run(1f);
            AnimCheck("nobody is told to go into anybody by one for one person, whatever it is called", scene.Lina.Editor.Laid && scene.Layer.Opening.Length == 0 && scene.Aria.Member.Runtime.AskIn == null && scene.Lina.Member.Runtime.AskIn == null && scene.Aria.Member.Runtime is { Laid: true, Everyday: false });
            scene.Game.Config.AdultContent = false;
            scene.Frame();
            scene.Frame();
            AnimCheck($"adult content off takes it away at once and off the wall ({string.Join(", ", scene.Service.Tiles.Select(t => t.Name))})", !scene.Aria.Editor.Laid && !scene.Lina.Editor.Laid && scene.Service.State == AnimState.Nothing && scene.Service.Tiles.All(t => !t.Adult) && scene.Service.Tiles.Count == 6);
        }

        using (var scene = AloneScene(root))
        {
            // Group pose takes the companion away until it is made again.
            scene.Click(AloneShuffle);
            scene.Run(1f);
            scene.Game.Conditions.Add(ConditionFlag.WatchingCutscene);
            scene.Run(0.1f);
            scene.Game.GPosing = true;
            scene.Game.Companions.Pretend!["Lina Faye"] = new(false, true, false, CompanionMode.Following, false, string.Empty);
            (scene.Lina.Member.Present, scene.Aria.Member.Present) = (false, false);
            scene.Run(0.2f);
            scene.Aria.Member.Present = true;
            scene.Run(6f);
            var goes = scene.Playing == AloneShuffle && scene.Aria.Editor.Laid;
            scene.Game.Companions.Pretend["Lina Faye"] = Following;
            scene.Lina.Member.Present = true;
            scene.Run(0.5f);
            AnimCheck("in group pose it goes on for the user's copy, and for the companion's once that is made", goes && scene.Playing == AloneShuffle && scene.Lina.Editor.Laid);
        }
    }

    // ---- how it ends ----

    private static void AloneEnds(string root)
    {
        foreach (var (what, does, says) in new (string, Action<AnimScene>, string)[]
        {
            ("the user walks", s => s.At += new Vector3(0f, 0f, 2.4f * AnimScene.Dt), "you moved"), ("a fight", s => s.Game.Conditions.Add(ConditionFlag.InCombat), "you are in a fight"),
            ("a looping emote of the user's own", s => s.Aria.Member.LoopName = "Dance", "you began an emote (Dance)"), ("Entwine goes off", s => s.Game.Config.Enabled = false, "Entwine is off"),
            ("another plugin takes the user", s => s.Game.Plugin.Tools.HoldAnimation([new HeldActor(0, 0x10000)], true), "another plugin plays an animation on one of the two"),
        })
        {
            using var scene = AloneScene(root);
            var plays = scene.Click(AloneShuffle);
            scene.Run(0.8f);
            plays &= scene.Lina.Editor.Laid;
            scene.Each = () => does(scene);
            var frames = scene.Until(() => scene.Service.State == AnimState.Nothing, 330);
            scene.Each = null;
            scene.Run(2f);
            AnimCheck($"a dance ends for both: {what}, after {frames} frames (\"{scene.Log.LastOrDefault(l => l.Contains("is over", StringComparison.Ordinal))}\") {scene.Left}",
                plays && frames is >= 0 and < 320 && scene.Log.Any(l => l.EndsWith($"is over: {says}", StringComparison.Ordinal)) && !scene.Layer.Shows && scene.Untouched && scene.Game.Companions.StayNow.Length == 0);
        }

        using (var scene = AloneScene(root))
        {
            // Clicked while walking.
            var walks = true;
            scene.Each = () => scene.At += walks ? new Vector3(0f, 0f, 2.4f * AnimScene.Dt) : Vector3.Zero;
            scene.Run(0.5f);
            scene.Service.Play(scene.Service.Tiles.First(t => t.Name == AloneShuffle));
            Thread.Sleep(100);
            scene.Run(1.5f);
            var (waits, words) = (scene.Service.State == AnimState.Waiting && !scene.Layer.Plays, scene.Service.Words);
            walks = false;
            AnimCheck($"clicked while walking it begins once the user stands (\"{words}\"), and the companion still dances along", waits && words == "Stand still" && scene.Until(() => scene.Aria.Editor.Laid && scene.Lina.Editor.Laid, 200) >= 0);

            // Its file is gone.
            scene.Service.Stop();
            scene.Run(1f);
            var file = Path.Combine(root, "mods", "alone", "mind.pap");
            File.Move(file, file + ".gone");
            var mind = scene.Service.Tiles.First(t => t.Name == AloneMind);
            scene.Service.Play(mind);
            scene.Until(() => scene.Service.State == AnimState.Nothing, 300);
            File.Move(file + ".gone", file);
            AnimCheck($"one whose file is gone says so (\"{scene.Service.WhyNot(mind)}\"), and the others still play", scene.Service.WhyNot(mind) == "This one cannot be played. The log says why." && scene.Service.WhyNot(scene.Service.Tiles.First(t => t.Name == AloneShuffle)).Length == 0);
        }
    }

    // ---- where the companion stands meanwhile ----

    /// <summary> The companion service's own step, on a character that is only memory: one that follows turns to the user by and by, and one that dances along does not. </summary>
    private static unsafe void AloneStays(string root)
    {
        using var scene = AloneScene(root);
        var service = scene.Game.Companions;
        var kind = typeof(CompanionService).GetNestedType("Summoned", BindingFlags.NonPublic)!;
        var memory = (GameCharacter*)NativeMemory.AllocZeroed((nuint)sizeof(GameCharacter));
        try
        {
            var companion = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(kind);
            foreach (var field in kind.GetFields())
                if (field.Name is not ("Pair" or "Member") && field.FieldType != typeof(string) && field.GetValue(companion) == null && field.FieldType.GetConstructor(Type.EmptyTypes) is { } maker)
                    field.SetValue(companion, maker.Invoke(null));
            kind.GetField("Name")!.SetValue(companion, "Lina Faye");
            kind.GetField("Config")!.SetValue(companion, scene.Game.Config.Companions![0]);
            var steer = (Steering)kind.GetField("Steer")!.GetValue(companion)!;
            var home = scene.At + new Vector3(-1.2f, 0f, 0.5f);
            steer.Place(home, 0f);
            var (move, heading) = (typeof(CompanionService).GetMethod("Move", BindingFlags.NonPublic | BindingFlags.Instance)!, new Heading());
            float Turns(float seconds)
            {
                var from = steer.Facing;
                for (var k = 0; k < seconds * 60f; k++)
                {
                    heading.Update(scene.At, 0.5f, AnimScene.Dt);
                    move.Invoke(service, [companion, Pointer.Box(memory, typeof(GameCharacter*)), scene.At, 0.5f, heading, AnimScene.Dt, 1L]);
                }

                return MathF.Abs(Steering.Wrap(steer.Facing - from));
            }

            service.AskStay("Lina Faye");
            var (held, there) = (Turns(1f), steer.Position == home);
            service.AskStay(string.Empty);
            var after = Turns(1f);
            AnimCheck(FormattableString.Invariant($"one that dances along keeps its spot and its facing ({held * 180f / MathF.PI:F1} degrees in a second), and turns to the user again afterwards ({after * 180f / MathF.PI:F0})"), held == 0f && there && after > 0.5f);
        }
        finally
        {
            NativeMemory.Free(memory);
        }
    }
}
