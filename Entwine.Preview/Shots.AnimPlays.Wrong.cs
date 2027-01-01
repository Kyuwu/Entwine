using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Tests;
using Entwine.Windows;
using GameCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;

namespace Entwine.Preview;

/// <summary> Animations in the whole plugin, where something is not as it should be: a body that takes no part, an error elsewhere, a frame that takes long, nobody there who could come. And what
/// the first click of somebody who never read anything does. </summary>
internal static partial class Shots
{
    // ---- bodies that take no part ----

    private static void AnimNoPart(string root)
    {
        using (var scene = new AnimScene(root))
        {
            // As the render hook has it: what a body is, is read in the very frame it is drawn in, right before the animations.
            foreach (var (what, user, redraw, does) in new (string, bool, bool, Action<Member>)[]
            {
                ("the companion, as she stands there", false, false, m => m.NoAdult = true), ("the user", true, false, m => m.NoAdult = true),
                ("the companion, drawn anew", false, true, m => (m.NoAdult, m.Race) = (true, 1101)), ("the user, drawn anew", true, true, m => (m.NoAdult, m.Race) = (true, 1101)),
                ("the companion, as something nobody knows", false, true, m => m.Race = 0),
            })
            {
                var who = user ? scene.Aria : scene.Lina;
                var plays = scene.Click(AnimJoined);
                scene.Run(0.6f);
                plays &= scene.Aria.Editor.Laid && scene.Lina.Editor.Laid && scene.Aria.Member.Runtime is { Laid: true, Everyday: false } && scene.Lina.Member.Runtime is { Laid: true, Everyday: false };
                if (redraw)
                {
                    who.Member.Present = false;
                    scene.Run(0.5f);
                    who.Member.Present = true;
                }

                var (race, laid) = (who.Member.Runtime.Race, 0);
                does(who.Member.Runtime);
                for (var k = 0; k < 60; k++)
                {
                    scene.Frame();
                    laid += scene.Aria.Editor.Laid || scene.Lina.Editor.Laid || scene.Aria.Member.Runtime.Laid || scene.Lina.Member.Runtime.Laid ? 1 : 0;
                }

                AnimCheck($"one for adults plays, and a body becomes one that takes no part ({what}): from that very frame on nothing of it is on anybody ({laid} of 60), and it is over (\"{scene.Log[^1]}\")",
                    plays && laid == 0 && scene.Service.State == AnimState.Nothing && scene.Game.Companions.WithYouNow.Length == 0 && !scene.Layer.Shows);
                (who.Member.Runtime.NoAdult, who.Member.Runtime.Race) = (false, race);
                scene.Run(0.5f);
            }

            scene.Click(AnimJoined);
            scene.Run(0.6f);
            scene.Game.Config.AdultContent = false;
            scene.Frame();
            scene.Frame();
            AnimCheck("adult content off takes one for adults away at once, not softly", !scene.Aria.Editor.Laid && !scene.Lina.Editor.Laid && scene.Service.State == AnimState.Nothing);
        }

        // Tali's body is not known until she is drawn: then nothing is ever laid, and one line says why.
        using (var scene = new AnimScene(root))
        {
            scene.Leaves(scene.Lina);
            scene.Service.Pick(new AnimPerson("Tali Moon", AnimJoins.Summoned));
            scene.Service.Play(scene.Service.Tiles.First(t => t.Name == AnimJoined));
            scene.Game.Companions.Pretend!["Tali Moon"] = Following;
            var laid = false;
            scene.Each = () => laid |= scene.Aria.Editor.Laid;
            scene.Run(0.1f);
            var tali = scene.Comes("Tali Moon", 6, scene.At + new Vector3(1f, 0f, 0f), 1101);
            tali.Member.Runtime.NoAdult = true;
            scene.Run(1f);
            scene.Hand.Frames(2);
            AnimCheck($"a companion that turns out to take no part: nothing is laid, a line says so (\"{MainWindow.HeaderSeen}\"), she is offered no more, and she is not who it was played with last",
                !laid && !tali.Editor.Laid && scene.Service is { State: AnimState.Nothing, Words: "Not with Tali.", Now.Name: AnimJoined } && MainWindow.HeaderSeen == "Not with Tali." && scene.Service.People.All(p => p.Name != "Tali Moon") && scene.Game.Config.AnimWith.Length == 0);
            scene.Run(9f);
            AnimCheck("that line goes again", scene.Service is { Now: null, Words: "" });

            // Sent away and made anew under the same name, with another body: she can be picked again, but by the user alone.
            scene.Leaves(tali);
            scene.Game.Config.Companions!.RemoveAll(c => c.Name is "Tali Moon" or "Lina Faye");
            scene.Game.Config.Companions.Add(new CompanionConfig { Name = "Tali Moon" });
            scene.Run(0.1f);
            var (offered, by) = (scene.Service.People.ToArray(), scene.Service.With);
            // Summoned she is out for a while before she is drawn. Until then nobody knows better: she is not who Entwine picks, but stays who the user did.
            scene.Game.Companions.Pretend!["Tali Moon"] = Following with { Drawn = false };
            scene.Run(0.1f);
            by = by == AnimPerson.Nobody ? scene.Service.With : by;
            scene.Service.Pick(scene.Service.People[0]);
            scene.Service.Play(scene.Service.Tiles.First(t => t.Name == AnimJoined));
            scene.Run(0.5f);
            var waited = scene.Service.With;
            (tali.Member.Runtime.NoAdult, tali.Member.Runtime.Race) = (false, 801);
            scene.Returns(tali);
            var plays = scene.Until(() => tali.Editor.Laid, 600) >= 0;
            AnimCheck($"sent away she is offered again, for she may have another body by then ({string.Join(", ", offered.Select(p => p.Name.Length > 0 ? p.Name : "nobody"))}, \"{by.Name}\" picked by itself), is the one it is for until she is there (\"{waited.Name}\"), and with one that takes part she plays",
                offered.SequenceEqual([new AnimPerson("Tali Moon", AnimJoins.Summoned), AnimPerson.Nobody]) && by == AnimPerson.Nobody && waited.Name == "Tali Moon" && plays && scene.Service.With == new AnimPerson("Tali Moon", AnimJoins.AtOnce));

            // Known as one that takes no part, sent away, picked again, and she still is one.
            tali.Member.Runtime.NoAdult = true;
            scene.Run(0.5f);
            scene.Leaves(tali);
            scene.Run(0.5f);
            (laid, scene.Each) = (false, () => laid |= scene.Aria.Editor.Laid || tali.Editor.Laid);
            scene.Service.Pick(scene.Service.People[0]);
            scene.Service.Play(scene.Service.Tiles.First(t => t.Name == AnimJoined));
            var asked = scene.Service.Words;
            scene.Returns(tali);
            scene.Run(2f);
            AnimCheck($"picked once more with the body that takes no part, nothing is ever laid (\"{asked}\", then \"{scene.Service.Words}\")", !laid && asked == "Waiting for Tali" && scene.Service is { State: AnimState.Nothing, Words: "Not with Tali." });
        }

        // Mods with nothing but animations for adults, and adult content off: there are some, so it is not said that there are none.
        var only = Path.Combine(root, "only");
        MadeUpMod(Path.Combine(only, "mods"), AnimJoined, "Gsit 3 4", ("j_pose03", AnimPap(new Vector3(0f, 0f, -0.10f), 0f, 1f, 0.012f)), ("j_pose04", AnimPap(new Vector3(0f, 0.05f, 0.02f), 180f, 1f, 0.001f)));
        using (var scene = new AnimScene(only))
        {
            (int, string) Wall(bool adult, bool small)
            {
                (scene.Game.Config.AdultContent, scene.Aria.Member.Runtime.NoAdult) = (adult, small);
                scene.Run(0.1f);
                scene.Hand.Frames(3);
                return (scene.Hand.Seen.Tiles.Count, scene.Hand.Seen.Quiet);
            }

            var (on, off, none, again) = (Wall(true, false), Wall(false, false), Wall(false, true), Wall(true, false));
            AnimCheck($"mods with none but for adults, and adult content off: that is said, and not that there are none (\"{off.Item2}\"); to a body that takes no part it is not (\"{none.Item2}\"), and with it on they are there ({on.Item1}, {again.Item1})",
                on == (1, string.Empty) && again == on && off.Item1 == 0 && off.Item2.Contains("Adult content is off", StringComparison.Ordinal) && none == (0, "There are none for this body."));
        }

        // The user's own body, in the scene and out of it, as with Entwine off.
        using (var scene = new AnimScene(root))
        {
            int Seen()
            {
                scene.Run(0.1f);
                scene.Hand.Frames(3);
                return scene.Service.Tiles.Count + scene.Hand.Seen.Tiles.Count;
            }

            scene.Game.Config.Enabled = false;
            ((List<SceneMember>)scene.Game.Deformer.Scene).Remove(scene.Aria.Member);
            var (unread, unreadSays) = (Seen(), scene.Hand.Seen.Quiet);
            (scene.Game.OwnBody, scene.Game.OwnSmall) = (scene.Aria.Character, true);
            var (small, smallSays) = (Seen(), scene.Hand.Seen.Quiet);
            scene.Game.OwnSmall = false;
            var usual = Seen();
            AnimCheck($"with Entwine off the wall is there ({usual / 2} tiles), but not for a user whose body takes no part ({small}, \"{smallSays}\") nor for one who is not drawn ({unread}, \"{unreadSays}\")",
                usual == 8 && small == 0 && unread == 0 && smallSays == "There are none for this body." && unreadSays == "Not while your character is not there.");
        }
    }

    // ---- errors, and long frames ----

    private static void AnimMishaps(string root)
    {
        using (var scene = new AnimScene(root, adult: false))
        {
            void LetGo()
            {
                lock (scene.Game.Deformer.Gate)
                    scene.Layer.Drop();
            }

            // An error in a part of the engine that nothing else needs has it let go of every bone, and says nothing to anybody.
            scene.Click(AnimHug);
            scene.Run(1f);
            LetGo();
            scene.Run(1f);
            var over = scene.Service is { State: AnimState.Nothing, Words: "" } && !scene.WithOf(scene.Lina).Away && scene.Untouched;
            AnimCheck($"Entwine lets go of every bone after an error elsewhere: the tab knows it is over (\"{scene.Log[^1]}\"), and the companion is back where she stood", over);
            AnimCheck("and a click plays it again", scene.Click(AnimHug));
            scene.Service.Stop();
            scene.Run(1f);

            // The same in the moment in which the two are being looked at.
            scene.Service.Play(scene.Service.Tiles.First(t => t.Name == AnimHug));
            scene.Service.Tick();
            LetGo();
            AnimCheck("let go of right after the click: it is begun all the same", scene.Until(() => scene.Layer.Plays, 300) >= 0);
        }

        using (var scene = new AnimScene(root))
        {
            // What people pass on when they ask for help: the names of what is for adults are not in it, whatever goes wrong.
            var file = Path.Combine(root, "mods", AnimJoined, "j_pose03.pap");
            var whole = File.ReadAllBytes(file);
            File.WriteAllBytes(file, whole[..(whole.Length / 2)]);
            scene.Service.Play(scene.Service.Tiles.First(t => t.Name == AnimJoined));
            scene.Until(() => scene.Service.State == AnimState.Nothing);
            var broken = scene.Service.Words;
            File.Delete(file);
            scene.Service.Pick(AnimPerson.Nobody);
            typeof(AnimService).GetMethod("OpenLibrary", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(scene.Service, [false]);
            scene.Run(0.5f);
            File.WriteAllBytes(file, whole);
            AnimCheck($"one for adults that cannot be read: the tab says so (\"{broken}\") and the log tells why without a name ({scene.Log.FirstOrDefault(l => l.Contains("cannot be played", StringComparison.Ordinal))})",
                broken.Length > 0 && scene.Log.Any(l => l.Contains("cannot be played", StringComparison.Ordinal)) && !scene.Log.Any(l => l.Contains("Vaginal", StringComparison.OrdinalIgnoreCase) || l.Contains("j_pose03", StringComparison.Ordinal)));
        }

        AnimLongFrame(root);
    }

    /// <summary> A frame that takes long, as while somebody is drawn anew: the companion stays where the animation has it. The companion service's own steps, on a character that is only memory. </summary>
    private static unsafe void AnimLongFrame(string root)
    {
        using var scene = new AnimScene(root);
        var service = scene.Game.Companions;
        var kind = typeof(CompanionService).GetNestedType("Summoned", BindingFlags.NonPublic)!;
        var pointer = typeof(GameCharacter).MakePointerType();
        var memory = (GameCharacter*)NativeMemory.AllocZeroed((nuint)sizeof(GameCharacter));
        var user = (GameCharacter*)NativeMemory.AllocZeroed((nuint)sizeof(GameCharacter));
        var body = (FFXIVClientStructs.FFXIV.Client.Graphics.Scene.DrawObject*)NativeMemory.AllocZeroed((nuint)sizeof(FFXIVClientStructs.FFXIV.Client.Graphics.Scene.DrawObject));
        user->GameObject.DrawObject = body;
        var home = scene.At + new Vector3(-1.2f, 0f, 0.5f);

        (object Companion, Steering Steer) Make()
        {
            var made = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(kind);
            foreach (var field in kind.GetFields())
                if (field.Name is not ("Pair" or "Member") && field.FieldType != typeof(string) && field.GetValue(made) == null && field.FieldType.GetConstructor(Type.EmptyTypes) is { } maker)
                    field.SetValue(made, maker.Invoke(null));
            kind.GetField("Name")!.SetValue(made, "Lina Faye");
            kind.GetField("Config")!.SetValue(made, scene.Game.Config.Companions![0]);
            var steer = (Steering)kind.GetField("Steer")!.GetValue(made)!;
            steer.Place(home, 1f);
            return (made, steer);
        }

        void Do(string what, params object[] with) => typeof(CompanionService).GetMethod(what, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(service, with);
        bool Does(string what, params object[] with) => (bool)typeof(CompanionService).GetMethod(what, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(service, with)!;

        try
        {
            var (one, steer) = Make();
            void Stands(float dt) => Do("StandsWithYou", one, Pointer.Box(memory, pointer), scene.At, 0.5f, dt);
            service.AskWithYou("Lina Faye");
            for (var k = 0; k < 40; k++)
                Stands(AnimScene.Dt);
            var there = steer.Position == scene.At;
            Thread.Sleep(300);
            Stands(0.1f);
            AnimCheck($"a frame of 300 ms: the companion stays on the user's spot ({Vector3.Distance(steer.Position, scene.At) * 1000f:F0} mm off)", there && steer.Position == scene.At);

            // The animation is over and Line up is pressed at once, while she is still on her way back: the line-up does not wait for her, and she goes to it all the same.
            var (late, lined) = Make();
            var (far, was, ramp, off) = (0f, scene.At, 0f, false);
            for (var k = 0; k < 90; k++)
            {
                if (k == 40)
                    service.AskWithYou(string.Empty);
                if (k > 43)
                    service.AskLineUp("Lina Faye", new CompanionLineUp(scene.At + new Vector3(0.5f, 0f, 0f), 0.5f, LineUpMath.Ease(ramp += AnimScene.Dt / LineUpState.EaseTime)));
                if (!Does("StandsWithYou", late, Pointer.Box(memory, pointer), scene.At, 0.5f, AnimScene.Dt))
                    off |= Does("LinedUp", late, Pointer.Box(memory, pointer), AnimScene.Dt);
                if (k > 0)
                    far = MathF.Max(far, Vector3.Distance(lined.Position, was));
                was = lined.Position;
            }

            service.AskWithYou("Lina Faye");
            AnimCheck(FormattableString.Invariant($"Line up right as an animation is over: she goes to it from where she stood, {far * 100f:F0} cm in a frame at the most, and is there ({Vector3.Distance(lined.Position, scene.At + new Vector3(0.5f, 0f, 0f)) * 1000f:F0} mm off)"),
                off && far < 0.2f && Vector3.Distance(lined.Position, scene.At + new Vector3(0.5f, 0f, 0f)) < 1e-3f);

            // The user in shoes of 8 cm and she in some of 3: how high her place is above theirs.
            float Shod()
            {
                (scene.Game.OwnAddress, user->GameObject.DrawOffset, memory->GameObject.DrawOffset) = ((nint)user, new Vector3(0f, 0.08f, 0f), new Vector3(0f, 0.03f, 0f));
                body->Object.Position = scene.At + new Vector3(0f, 0.08f, 0f);
                for (var k = 0; k < 40; k++)
                    Stands(AnimScene.Dt);
                memory->GameObject.DrawOffset = default;
                return memory->GameObject.Position.Y - scene.At.Y;
            }

            var held = Shod();

            // The user sits on a chair: their place is on the seat, and they are drawn before it with their feet on the floor. She goes where they are drawn, whether she stands there or not.
            Vector3 Sat()
            {
                (user->GameObject.DrawOffset, body->Object.Position) = (default, scene.At + new Vector3(-0.42f, -0.48f, 0.05f));
                for (var k = 0; k < 40; k++)
                    Stands(AnimScene.Dt);
                return (Vector3)memory->GameObject.Position - scene.At;
            }

            var sat = Sat();

            // In group pose a tool may move it, and its place is then where the tool put it: for good, also for the next animation.
            var (posed, still) = Make();
            void Poses() => Do("PosedWithYou", posed, Pointer.Box(memory, pointer), AnimScene.Dt);
            typeof(AnimLayer).GetProperty(nameof(AnimLayer.Spot))!.SetValue(scene.Layer, (scene.At, 0.5f));
            Poses();
            there = Vector3.Distance(memory->GameObject.Position, scene.At) < 1e-4f;
            var tool = scene.At + new Vector3(0.6f, 0f, 0.3f);
            memory->GameObject.Position = tool;
            Thread.Sleep(300);
            Poses();
            Poses();
            var kept = Vector3.Distance(memory->GameObject.Position, tool) < 1e-4f;
            service.AskWithYou(string.Empty);
            Poses();
            kept &= Vector3.Distance(memory->GameObject.Position, tool) < 1e-4f;
            service.AskWithYou("Lina Faye");
            Poses();
            var again = Vector3.Distance(memory->GameObject.Position, scene.At) < 1e-4f;
            service.AskWithYou(string.Empty);
            Poses();
            AnimCheck($"in group pose a long frame does not undo what a posing tool set, and after the next animation it goes back there ({Vector3.Distance(memory->GameObject.Position, tool) * 1000f:F0} mm off)",
                there && kept && again && Vector3.Distance(memory->GameObject.Position, tool) < 1e-3f);

            // The user's copy, in shoes of 8 cm, was put a metre up by a tool: that leaves its place in the game where it was.
            scene.Click(AnimHug);
            (posed, still) = Make();
            scene.Aria.Member.Runtime.Lift = 0.08f;
            typeof(AnimLayer).GetProperty(nameof(AnimLayer.Spot))!.SetValue(scene.Layer, (scene.At + new Vector3(0f, 1.08f, 0f), 0.5f));
            service.AskWithYou("Lina Faye");
            Poses();
            var height = memory->GameObject.Position.Y - scene.At.Y;
            var stands = Shod();
            var satStands = Sat();

            // She was made while the user sat, and is drawn as far off her own place as they are: whether the game says so or not, she comes to lie where they do.
            var own = NativeMemory.AllocZeroed((nuint)sizeof(FFXIVClientStructs.FFXIV.Client.Graphics.Scene.DrawObject));
            float Made(bool told)
            {
                var seat = new Vector3(-0.42f, -0.48f, 0.05f);
                var shown = (FFXIVClientStructs.FFXIV.Client.Graphics.Scene.DrawObject*)own;
                memory->GameObject.DrawOffset = told ? seat : default;
                memory->GameObject.DrawObject = shown;
                (user->GameObject.DrawOffset, body->Object.Position) = (default, scene.At + seat);
                for (var k = 0; k < 60; k++)
                {
                    // Drawn where the frame before put her.
                    shown->Object.Position = (Vector3)memory->GameObject.Position + seat;
                    Stands(AnimScene.Dt);
                }

                var off = Vector3.Distance((Vector3)memory->GameObject.Position + seat, scene.At + seat);
                memory->GameObject.DrawOffset = default;
                memory->GameObject.DrawObject = null;
                return off;
            }

            var (madeTold, madeUntold) = (Made(true), Made(false));
            NativeMemory.Free(own);
            AnimCheck(FormattableString.Invariant($"one that was made while the user sat, and is drawn off her place as they are, lies where they do all the same ({madeTold * 100f:F1} cm off, and {madeUntold * 100f:F1} where the game does not say so)"),
                madeTold < 0.005f && madeUntold < 0.005f);
            AnimCheck(FormattableString.Invariant($"the user sits on a chair and is drawn 42 cm before their place and 48 cm below it: she is put there and not on the seat ({sat.X:F2} {sat.Y:F2} {sat.Z:F2}; one that stands {satStands.X:F2} {satStands.Y:F2} {satStands.Z:F2})"),
                Vector3.Distance(sat, new Vector3(-0.42f, -0.48f, 0.05f)) < 1e-4f && Vector3.Distance(satStands, sat) < 1e-4f && user->GameObject.Position == default(FFXIVClientStructs.FFXIV.Common.Math.Vector3));
            AnimCheck(FormattableString.Invariant($"beside a user in high shoes she is put as high as they are drawn ({held * 1000f:F0} mm), on the ground where she stands on her own feet ({stands * 1000f:F0}), and the user's place is not written"),
                MathF.Abs(held - 0.05f) < 1e-4f && MathF.Abs(stands) < 1e-4f && user->GameObject.Position == default(FFXIVClientStructs.FFXIV.Common.Math.Vector3));
            AnimCheck(FormattableString.Invariant($"in group pose one that stands is put on the ground under the user, wherever a tool has put them ({height:F2} m up)"), scene.Layer.OnFeet("Lina Faye") && MathF.Abs(height - 1f) < 1e-4f);
        }
        finally
        {
            scene.Game.OwnAddress = 0;
            NativeMemory.Free(memory);
            NativeMemory.Free(user);
            NativeMemory.Free(body);
        }
    }

    // ---- the first click ----

    private static void AnimFirstClick(string root)
    {
        using (var scene = new AnimScene(root))
        {
            // Nobody is out and nothing was ever played: the click still means the companion there is.
            scene.Leaves(scene.Lina);
            var asked = (Queue<Action>)typeof(CompanionService).GetField("asked", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(scene.Game.Companions)!;
            asked.Clear();
            scene.Run(0.1f);
            var with = scene.Service.With;
            scene.Hand.Frames(2);
            scene.Hand.Click(scene.Hand.On(AnimHug));
            var waits = scene.Service is { State: AnimState.Waiting, Words: "Waiting for Lina" } && asked.Count == 1;
            scene.Returns(scene.Lina);
            var plays = scene.Until(() => scene.Layer.Plays, 900) >= 0 && scene.Playing == AnimHug;
            AnimCheck($"the first click ever, with a companion at home: she is offered ({with.Name}, {with.Joins}), summoned, and the two play", with == new AnimPerson("Lina Faye", AnimJoins.Summoned) && waits && plays && scene.Game.Config.AnimWith == "Lina Faye");
        }

        using (var scene = new AnimScene(root))
        {
            // One that was picked cannot come: a line says so for a moment, and what the companions know of why.
            scene.Service.Pick(scene.Service.People[1]);
            string Tried(CompanionView view)
            {
                scene.Game.Companions.Pretend!["Tali Moon"] = view;
                scene.Hand.Frames(2);
                scene.Hand.Click(scene.Hand.On(AnimHug));
                scene.Run(1f);
                scene.Hand.Frames(2);
                return scene.Service.State == AnimState.Nothing ? MainWindow.HeaderSeen : "she comes";
            }

            var (plain, known) = (Tried(default), Tried(default(CompanionView) with { Note = "The game made no character: no free slot." }));
            AnimCheck($"a companion that cannot be summoned is not waited for, and that is said (\"{plain}\", \"{known}\"; \"{scene.Log[^1]}\")",
                plain == "Tali could not come." && known == "The game made no character: no free slot." && scene.Log[^1].EndsWith(AnimEnds.NotCome, StringComparison.Ordinal));
            scene.Service.Pick(scene.Service.People[0]);
            AnimCheck("somebody else picked: that is no news any more", scene.Service is { Now: null, Words: "" });

            // Walking: it begins once the user stands, and says so until then.
            scene.Each = () => scene.At += new Vector3(0f, 0f, 2.4f * AnimScene.Dt);
            scene.Run(0.5f);
            scene.Hand.Frames(2);
            scene.Hand.Click(scene.Hand.On(AnimHug));
            scene.Run(1f);
            scene.Hand.Frames(2);
            var (walks, header) = (scene.Service.State == AnimState.Waiting && !scene.Layer.Plays, MainWindow.HeaderSeen);
            scene.Each = null;
            AnimCheck($"a click while walking: the tab says what it waits for (\"{header}\"), and once the user stands the two play", walks && header == "Stand still" && scene.Until(() => scene.Layer.Plays, 300) >= 0 && scene.Service.State == AnimState.Playing);

            // On Overview the card is about it then, also while the other one is not drawn for a moment.
            var look = typeof(MainWindow).GetMethod("LookNow", BindingFlags.NonPublic | BindingFlags.Instance)!;
            string Own() => look.Invoke(scene.Main, [scene.Aria.Member])!.ToString()!;
            scene.Lina.Member.Present = false;
            var card = Own();
            scene.Lina.Member.Present = true;
            AnimCheck($"the card on Overview is about it too ({card[..Math.Min(card.Length, 120)]})", card.Contains("Name = Lina Faye", StringComparison.Ordinal) && card.Contains("Is = Plays", StringComparison.Ordinal) && card.Contains($"Title = {AnimHug}", StringComparison.Ordinal));

            // Stop, with the search open and without.
            scene.Hand.Frames(2);
            var stop = scene.Hand.Seen.End;
            scene.Hand.Click(scene.Hand.Seen.Search);
            scene.Hand.Frames(3);
            Dalamud.Bindings.ImGui.ImGui.GetIO().AddInputCharacter('h');
            scene.Hand.Frames(3);
            var searching = scene.Hand.Seen.End;
            scene.Hand.Click(scene.Hand.Seen.Close);
            AnimCheck($"Stop stays where it is while something is typed ({stop} and {searching})", stop != default && Vector2.Distance(stop, searching) < 0.5f);
        }

        using (var scene = new AnimScene(root))
        {
            // The second half of a double click is no click on what comes up under the mouse.
            var tile = scene.Service.Tiles.First(t => t.Name == AnimHug);
            var before = scene.Service.Mine(tile);
            scene.Hand.Click(scene.Hand.Sign(AnimHug), 2);
            scene.Until(() => scene.Layer.Plays);
            AnimCheck("a double click in a tile's corner only plays it", scene.Playing == AnimHug && scene.Service.Mine(tile) == before && scene.Game.Config.AnimParts == null);

            // A mod that is installed while the tab is open.
            var fresh = Path.Combine(root, "mods", "Sofa Hug");
            Directory.CreateDirectory(fresh);
            File.WriteAllBytes(Path.Combine(fresh, "j_pose01.pap"), AnimPap(new Vector3(0.1f, 0f, -0.2f), 30f, 5f, 0.06f));
            File.WriteAllBytes(Path.Combine(fresh, "j_pose02.pap"), AnimPap(new Vector3(-0.1f, 0f, 0.2f), 210f, 5f, 0.06f));
            File.WriteAllText(Path.Combine(fresh, "meta.json"), File.ReadAllText(Path.Combine(root, "mods", AnimHug, "meta.json")).Replace(AnimHug, "Sofa Hug"));
            var frames = scene.Until(() => scene.Service.Tiles.Any(t => t.Name == "Sofa Hug"), 900);
            Directory.Delete(fresh, true);
            AnimCheck($"a mod installed while the tab is open is there after {frames / 60f:F1} s, and what plays goes on", frames >= 0 && scene.Playing == AnimHug);
        }

        using (var scene = new AnimScene(root))
        {
            // No companion at all: the menu leads to one.
            scene.Leaves(scene.Lina);
            scene.Game.Config.Companions = [];
            scene.Run(0.1f);
            scene.Hand.Frames(2);
            var alone = scene.Service.People.SequenceEqual([AnimPerson.Nobody]);
            scene.Hand.Click(scene.Hand.Seen.Who);
            scene.Hand.Frames(2);
            scene.Hand.Click(Hand.RowUnder(scene.Hand.Seen.Who, 1));
            var shown = (MainWindow.Tab)typeof(MainWindow).GetField("tab", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(scene.Main)!;
            AnimCheck($"no companion yet: the menu has a line that makes one and leads to it ({string.Join(", ", scene.Game.Config.Companions.Select(c => c.Name))}, {shown})", alone && scene.Game.Config.Companions.Count == 1 && shown == MainWindow.Tab.Companions);
        }
    }
}
