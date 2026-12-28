using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class PairingChecks
{
    /// <summary> Aria, the user, facing Mira, who allows everything; a camera on Aria's side, a little to one side of her. </summary>
    private static (SpotState Spot, Vector2 On, bool InReach)? MouseHit(ActInput acts, string field)
    {
        var hit = typeof(ActInput).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(acts)!;
        var type = hit.GetType();
        if (!(bool)type.GetField("Found")!.GetValue(hit)!)
            return null;

        return ((SpotState)type.GetField("Spot")!.GetValue(hit)!, (Vector2)type.GetField("On")!.GetValue(hit)!, (bool)type.GetField("InReach")!.GetValue(hit)!);
    }

    private sealed class MouseScene : IDisposable
    {
        public readonly FakeGame Game = new();
        public readonly Screen Screen;
        public readonly Body Aria, Mira;
        public readonly Vector2 Size = new(760, 620);
        private readonly FakeCharacter one, two;
        private readonly FieldInfo pressed;
        public string Caption = string.Empty;

        private readonly Vector3 lookAt, forward;

        /// <summary> Aria and Mira facing, <paramref name="apart"/> metres between them, seen round <paramref name="look"/> (Mira's upper body as it comes), looking along <paramref name="view"/>. </summary>
        public MouseScene(string fonts, bool legs = false, float apart = 0.45f, Vector3? look = null, Vector3? view = null)
        {
            lookAt = look ?? new Vector3(0.05f, 1.22f, apart);
            forward = Vector3.Normalize(view ?? new Vector3(-0.3f, -0.12f, 1f));
            Screen = new Screen((int)Size.X, (int)Size.Y, fonts);
            var screen = Screen;
            Theme.PushIconFont = () =>
            {
                ImGui.PushFont(screen.IconFont);
                return IconFontPop.Instance;
            };
            Game.LogIn("Aria Vale");
            Game.Config.Enabled = true;
            Game.Config.HandsEnabled = false;
            one = legs ? FakeCharacter.Soft(Vector3.Zero, 0f) : FakeCharacter.WithPlug(Vector3.Zero, 0f);
            two = FakeCharacter.Soft(new Vector3(0f, 0f, apart), 180f);
            Aria = Game.Add("Aria Vale", one, SetupSource.Mine);
            var theirs = CharacterSetup.CreateOpen("Mira Sol");
            foreach (var hand in theirs.Hands!)
                hand.Enabled = false;
            theirs.Sanitize();
            Mira = Game.Add("Mira Sol", two, SetupSource.Debug, theirs);
            Game.Camera = Project;
            Game.Plugin.Acts.PointerSource = Unproject;
            Game.Plugin.Acts.WorldSource = Collide;
            pressed = typeof(ActInput).GetField("press", BindingFlags.NonPublic | BindingFlags.Instance)!;
            Run(30);
        }

        /// <summary> The camera's ray through a point of the picture: along the way it looks, from well before what shows there, as the picture has no depth. </summary>
        public (Vector3 From, Vector3 Way)? Unproject(Vector2 at)
        {
            var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
            var up = Vector3.Cross(right, forward);
            var on = lookAt + right * ((at.X - Size.X * 0.5f) / 1150f) + up * ((Size.Y * 0.5f - at.Y) / 1150f);
            return (on - forward * 4f, forward);
        }

        /// <summary> A wall across the scene at this depth, facing Aria; null for none. </summary>
        public float? WallZ;

        /// <summary> The made-up world: the ground the bodies stand on, and the wall where there is one. </summary>
        private WorldProbe.Met? Collide(Vector3 from, Vector3 way, float reach)
        {
            var (best, met) = (reach, (WorldProbe.Met?)null);
            if (way.Y < -1e-6f && -from.Y / way.Y is var down and > 0f && down < best)
            {
                var at = from + way * down;
                (best, met) = (down, new WorldProbe.Met(at, Vector3.UnitY, at, at + Vector3.UnitZ, at + Vector3.UnitX, 0x4000));
            }

            if (WallZ is { } z && MathF.Abs(way.Z) > 1e-6f && (z - from.Z) / way.Z is var across and > 0f && across < best)
            {
                var at = from + way * across;
                met = new WorldProbe.Met(at, -Vector3.UnitZ, at, at + Vector3.UnitX, at + Vector3.UnitY, 0x4000);
            }

            return met;
        }

        /// <summary> Mira seen from the front, from Aria's side, unless the scene looks another way. </summary>
        public Vector2? Project(Vector3 point)
        {
            var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
            var up = Vector3.Cross(right, forward);
            var from = point - lookAt;
            return Size * 0.5f + new Vector2(Vector3.Dot(from, right), -Vector3.Dot(from, up)) * 1150f;
        }

        public Vector2 At(Vector3 point) => Project(point)!.Value;

        public SpotState Place(string name) => Mira.Member.Runtime.Spots.First(s => s.Setup.Name == name);

        public HandState Hand(bool right) => Aria.Member.Runtime.Hands.First(h => h.Standard && h.IsRight == right);

        /// <summary> The place the mouse is over, as the plugin's own mouse handling has it; null over nothing. </summary>
        public (string Place, Vector2 On, bool InReach)? Over()
            => MouseHit(Game.Plugin.Acts, "overPat") is { } hit ? (hit.Spot.Setup.Name, hit.On, hit.InReach) : null;

        public bool Pressing => pressed.GetValue(Game.Plugin.Acts) != null;

        /// <summary> As with the game's interface hidden: nothing is drawn, the game's frames go on. </summary>
        public bool InterfaceHidden;

        /// <summary> Keep mouse on: the mouse pets without a key; off, only with one held. </summary>
        public bool KeepOn = true;

        /// <summary> One frame: the engine steps, then the plugin draws over the game with the mouse where it is. </summary>
        public void Frame()
        {
            Game.Frame();
            if (InterfaceHidden)
            {
                Game.Plugin.Acts.TickHidden();
                return;
            }

            Screen.Frame(() =>
            {
                var list = ImGui.GetBackgroundDrawList();
                foreach (var body in Game.Bodies)
                {
                    for (var p = 0; p < body.Character.Partials.Length; p++)
                    {
                        var bones = body.Character.Partials[p].Bones;
                        foreach (var bone in bones)
                        {
                            if (bone.Parent < 0)
                                continue;

                            var from = At(body.Character.WorldNow(bones[bone.Parent].Name, p));
                            var to = At(body.Character.WorldNow(bone.Name, p));
                            var colour = ReferenceEquals(body, Aria) ? 0xFF9A8E86u : 0xFFD0C8C0u;
                            list.AddLine(from, to, colour, 2f);
                            list.AddCircleFilled(to, 2.2f, colour);
                        }
                    }
                }

                Game.Plugin.Acts.KeepOn = KeepOn;
                Game.Plugin.Acts.DrawOverlay();
                list.AddText(new Vector2(14, 12), 0xFFFFFFFF, Caption);
                var mouse = ImGui.GetMousePos();
                if (mouse.X > 0f && mouse.Y > 0f)
                {
                    list.AddTriangleFilled(mouse, mouse + new Vector2(0f, 16f), mouse + new Vector2(11f, 11f), 0xFFFFFFFF);
                    list.AddTriangle(mouse, mouse + new Vector2(0f, 16f), mouse + new Vector2(11f, 11f), 0xFF000000, 1.2f);
                }
            });
        }

        public void Run(int frames, Action? each = null)
        {
            for (var k = 0; k < frames; k++)
            {
                Frame();
                each?.Invoke();
            }
        }

        /// <summary> Moves the mouse there over so many frames, as a hand does: not in one go. </summary>
        public void Glide(Vector2 from, Vector2 to, int frames, Action? each = null)
        {
            for (var k = 1; k <= frames; k++)
            {
                Screen.MoveMouse(Vector2.Lerp(from, to, k / (float)frames));
                Frame();
                each?.Invoke();
            }
        }

        public void Save(string folder, string name)
        {
            var file = Path.Combine(folder, name + ".png");
            Screen.Save(file);
            Console.WriteLine(file);
        }

        public void Dispose()
        {
            one.Dispose();
            two.Dispose();
        }
    }

    /// <summary> The middle mouse button while touching: goes from hands to feet to Auto and back, and starts nothing; leaves feet chosen with the mouse over a place, for the picture. </summary>
    private static void MiddleFlips(MouseScene scene, SpotState place)
    {
        var (game, screen) = (scene.Game, scene.Screen);
        game.Config.TouchWith = Configuration.TouchHands;
        screen.MoveMouse(scene.At(place.WorldPos));
        scene.Run(3);
        void Click()
        {
            screen.Middle(true);
            scene.Run(1);
            screen.Middle(false);
            scene.Run(6);
        }

        bool Busy() => scene.Pressing || scene.Aria.Member.Runtime.Hands.Exists(h => h.Act != null) || scene.Aria.Member.Runtime.Feet.Exists(f => f.Act != null);

        Click();
        var toFeet = game.Config.TouchWith == Configuration.TouchFeet;
        var started = Busy();
        Click();
        var toAuto = game.Config.TouchWith == Configuration.TouchAuto;
        Click();
        var back = game.Config.TouchWith == Configuration.TouchHands;
        Check($"mouse: the middle button over a place goes to feet, to Auto and back to hands, and starts no pet (feet {toFeet}, Auto {toAuto}, hands again {back}, started {started || Busy()})",
            toFeet && toAuto && back && !started && !Busy());

        screen.MoveMouse(new Vector2(60f, 560f));
        scene.Run(3);
        Click();
        Check("mouse: over nothing it flips just the same", game.Config.TouchWith == Configuration.TouchFeet);

        game.Config.TouchWith = Configuration.TouchHands;
        screen.MoveMouse(scene.At(place.WorldPos));
        scene.Run(3);
        screen.Press(scene.At(place.WorldPos));
        scene.Run(10);
        var pressing = scene.Pressing;
        Click();
        var kept = game.Config.TouchWith == Configuration.TouchHands && scene.Pressing;
        screen.Release();
        scene.Run(150);
        Check($"mouse: during a press the middle button changes nothing (pressing {pressing}, still hands and pressing {kept}, let go after {!scene.Pressing})",
            pressing && kept && !scene.Pressing);
        game.Config.TouchWith = Configuration.TouchFeet;

        screen.MoveMouse(scene.At(place.WorldPos));
        scene.Caption = "Feet chosen, no foot on this body: the mark of the feet by the mouse";
        scene.Run(3);
    }

    /// <summary> Holds stay: a hold let go stays there as a placed hand, a hold elsewhere moves it, and a hold that does not stay takes it off; the key does it the other way for one hold. </summary>
    private static void StayMouse(string output, string fonts)
    {
        using var scene = new MouseScene(fonts);
        var (game, screen) = (scene.Game, scene.Screen);
        var (left, shoulder, arm) = (scene.Hand(right: false), scene.Place("Left shoulder"), scene.Place("Right side of the waist"));
        var hands = game.Config.SetupFor(scene.Aria.Member.Name).Hands!;
        var mine = hands.First(h => ReferenceEquals(h, left.Setup));
        game.Config.TouchWith = Configuration.TouchHands;
        scene.Run(3);

        bool Hold(SpotState place, bool shift)
        {
            screen.MoveMouse(scene.At(place.WorldPos));
            scene.Run(2);
            screen.Press(scene.At(place.WorldPos));
            scene.Run(75);
            var held = left.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } now && ReferenceEquals(now.Spot, place);
            ImGui.GetIO().AddKeyEvent(ImGuiKey.ModShift, shift);
            scene.Run(3);
            if (shift == !game.Config.HandsStay && place == shoulder && !game.Config.HandsStay)
            {
                scene.Caption = "Holding, Shift down: beside the hand, what letting go does";
                scene.Run(2);
                scene.Save(output, "act-stay-hint");
            }

            screen.Release();
            scene.Run(2);
            ImGui.GetIO().AddKeyEvent(ImGuiKey.ModShift, false);
            return held;
        }

        (float Least, float Step) Watch(int frames)
        {
            var (least, step, last) = (1f, 0f, scene.Aria.Character.WorldNow("j_te_l"));
            scene.Run(frames, () =>
            {
                var now = scene.Aria.Character.WorldNow("j_te_l");
                (least, step, last) = (MathF.Min(least, left.Weight), MathF.Max(step, Vector3.Distance(now, last)), now);
            });
            return (least, step);
        }

        var kept = game.Plugin.Acts.Kept;
        bool On(SpotState place) => left.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } act && ReferenceEquals(act.Spot, place);

        var plain = Hold(shoulder, shift: false);
        scene.Run(150);
        Check($"stay: with Holds stay off, a hold let go lets go as before, and nothing stays (held {plain}, staying {kept.Count})", plain && kept.Count == 0 && left.Act == null);

        var keyed = Hold(shoulder, shift: true);
        var (least, step) = Watch(150);
        Check($"stay: let go with Shift held, the hand goes on holding Mira's left shoulder, without a break (held {keyed}, \"{(kept.Count > 0 ? ActInput.KeptWords(kept[0]) : string.Empty)}\", weight {least:F2} at the least, wrist {step * 1000f:F1} mm in a frame at the most)",
            keyed && kept.Count == 1 && kept[0].Running && ActInput.KeptWords(kept[0]) == "Left hand on Mira Sol's left shoulder" && On(shoulder) && least > 0.95f && step < 0.012f);
        scene.Caption = "Let go with Shift held: the hand goes on holding";
        scene.Run(2);
        scene.Save(output, "act-stay-placed");

        game.Config.HandsStay = true;
        var moved = Hold(arm, shift: false);
        scene.Run(150);
        Check($"stay: with Holds stay on, a hold on the waist moves the hand there, and it is still one hold (held {moved}, staying {kept.Count}, on \"{(kept.Count > 0 ? kept[0].Place : string.Empty)}\")",
            moved && kept.Count == 1 && kept[0].Place == arm.Setup.Name && On(arm));

        var lifted = Hold(shoulder, shift: true);
        scene.Run(150);
        Check($"stay: with Holds stay on, Shift as you let go takes the hand off (held {lifted}, staying {kept.Count})", lifted && kept.Count == 0 && left.Act == null);

        // The game's interface hidden, as for a picture: nothing is drawn any more, and the hand has to stay all the same.
        Hold(shoulder, shift: false);
        scene.Run(60);
        var shown = kept.Count == 1 && On(shoulder);
        game.Plugin.Acts.Hidden();
        scene.InterfaceHidden = true;
        var (hiddenLeast, hiddenStep) = Watch(240);
        var stayed = kept.Count == 1 && On(shoulder);
        scene.InterfaceHidden = false;
        var (backLeast, _) = Watch(60);
        Check($"stay: with the game's interface hidden, the hand goes on holding (before {shown}, hidden {stayed}, weight {hiddenLeast:F2} at the least, wrist {hiddenStep * 1000f:F1} mm a frame), and still does when it shows again ({backLeast:F2})",
            shown && stayed && hiddenLeast > 0.95f && hiddenStep < 0.012f && backLeast > 0.95f && kept.Count == 1 && On(shoulder));

        // The interface hidden with the button still down: with Holds stay on that hold stays too.
        game.Plugin.Acts.Lift(kept[0]);
        scene.Run(150);
        screen.MoveMouse(scene.At(arm.WorldPos));
        scene.Run(2);
        screen.Press(scene.At(arm.WorldPos));
        scene.Run(75);
        var kept2 = game.Plugin.Acts.Hidden();
        scene.InterfaceHidden = true;
        scene.Run(120);
        var inHand = kept.Count == 1 && On(arm);
        scene.InterfaceHidden = false;
        screen.Release();
        scene.Run(30);
        Check($"stay: hiding the interface while holding, the hold stays (kept {kept2}, still there {inHand}, and after it shows again {kept.Count == 1 && On(arm)})", kept2 && inHand && kept.Count == 1 && On(arm));

        Hold(shoulder, shift: false);
        scene.Run(60);
        var before = kept.Count == 1 && On(shoulder);
        game.Plugin.Acts.Lift(kept[0]);
        scene.Run(150);
        Check($"stay: the cross on the card takes the hand off too (staying before {before}, after {kept.Count})", before && kept.Count == 0 && left.Act == null);

        // Mira walks off with the hand on her: it is pulled off and that is over, also once she stands there again.
        var (near, far) = (scene.Mira.Character, new Vector3(0f, 0f, 1.6f));
        Hold(shoulder, shift: false);
        scene.Run(60);
        before = kept.Count == 1 && On(shoulder);
        near.Place(far, 180f, 1f);
        scene.Run(120);
        var pulled = (kept.Count, left.Act == null);
        near.Place(new Vector3(0f, 0f, 0.45f), 180f, 1f);
        scene.Run(150);
        Check($"stay: Mira walks out of reach and the hand comes off ({pulled}); back again it stays off (staying before {before}, now {kept.Count})", before && pulled is (0, true) && kept.Count == 0 && left.Act == null);

        // An emote only has the hand for a while. With Mira gone after it, the hold is over a moment later.
        Hold(shoulder, shift: false);
        scene.Run(60);
        before = kept.Count == 1 && On(shoulder);
        var me = scene.Aria.Member.Runtime;
        me.Emoting = true;
        scene.Run(120);
        var during = kept.Count == 1 && left.Act == null;
        me.Emoting = false;
        System.Threading.Thread.Sleep(1050);
        scene.Run(90);
        var again = kept.Count == 1 && On(shoulder);
        me.Emoting = true;
        scene.Run(60);
        near.Place(far, 180f, 1f);
        me.Emoting = false;
        System.Threading.Thread.Sleep(1050);
        scene.Run(30);
        var waits = kept.Count == 1;
        System.Threading.Thread.Sleep(2050);
        scene.Run(5);
        Check($"stay: an emote takes the hand off ({before}, {during}) and it goes back after it ({again}); with Mira gone by then it is over within two seconds or so ({waits}, {kept.Count} staying)",
            before && during && again && waits && kept.Count == 0);
        near.Place(new Vector3(0f, 0f, 0.45f), 180f, 1f);
        scene.Run(60);
        game.Config.HandsStay = false;
    }

    /// <summary> With feet chosen and a body with legs: the mark of the feet beside the words under the mouse, over a place a foot reaches. </summary>
    private static void FootMouse(string output, string fonts)
    {
        using var scene = new MouseScene(fonts, legs: true, apart: 0.7f, look: new Vector3(0.05f, 0.92f, 0.7f));
        scene.Game.Config.TouchWith = Configuration.TouchFeet;
        scene.Caption = "Feet chosen: over a place a foot reaches";
        string? found = null;
        foreach (var spot in scene.Mira.Member.Runtime.Spots)
        {
            if (!spot.Found || scene.Project(spot.WorldPos) is not { } at || at.X < 40f || at.Y < 40f || at.X > scene.Size.X - 260f || at.Y > scene.Size.Y - 40f)
                continue;

            scene.Screen.MoveMouse(at);
            scene.Run(3);
            if (scene.Over() is { InReach: true } over)
            {
                found = over.Place;
                break;
            }
        }

        Console.WriteLine($"feet mouse: {found ?? "no place in reach of a foot on screen"}");
        scene.Save(output, "act-hover-foot");
    }

    /// <summary> With Auto, near and further apart: over each place a hand where a hand gets there without leaning over, a foot where only a foot does, and a click there starts the pet with that one. </summary>
    private static void AutoMouse(string output, string fonts)
    {
        var feetField = typeof(ActInput).GetField("withFeet", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var hitField = typeof(ActInput).GetField("overPat", BindingFlags.NonPublic | BindingFlags.Instance)!;

        (List<string> ByHand, List<string> ByFoot, List<string> Wrong, Vector2? FootAt) Scan(MouseScene scene)
        {
            scene.Game.Config.TouchWith = Configuration.TouchAuto;
            var acts = scene.Game.Plugin.Acts;
            var hands = scene.Aria.Member.Runtime.Hands.Where(h => h.Standard && h.Found).ToList();
            var feet = scene.Aria.Member.Runtime.Feet.Where(f => f.Found && f.HasPalm).ToList();
            var (byHand, byFoot, wrong) = (new List<string>(), new List<string>(), new List<string>());
            Vector2? footAt = null;
            foreach (var spot in scene.Mira.Member.Runtime.Spots)
            {
                if (!spot.Found || scene.Project(spot.WorldPos) is not { } at || at.X < 40f || at.Y < 40f || at.X > scene.Size.X - 40f || at.Y > scene.Size.Y - 40f)
                    continue;

                scene.Screen.MoveMouse(at);
                scene.Run(3);
                var hit = hitField.GetValue(acts)!;
                var type = hit.GetType();
                if (!(bool)type.GetField("Found")!.GetValue(hit)! || type.GetField("Spot")!.GetValue(hit) != spot)
                    continue;

                var world = (Vector3)type.GetField("World")!.GetValue(hit)!;
                var inReach = (bool)type.GetField("InReach")!.GetValue(hit)!;
                var withFeet = (bool)feetField.GetValue(acts)!;
                var handNear = hands.Exists(h => LinkEngine.Reaches(h, world, 1f, lean: false));
                var footGets = feet.Exists(f => LinkEngine.Reaches(f, world, 1f) && LinkEngine.Reaches(f, spot.WorldPos, 1f));
                var name = spot.Setup.Name;
                if (withFeet != (!handNear && footGets) || (withFeet && !inReach))
                    wrong.Add($"{name} (feet {withFeet}, hand near {handNear}, foot gets {footGets}, in reach {inReach})");
                else if (withFeet)
                {
                    byFoot.Add(name);
                    footAt ??= at;
                }
                else if (inReach)
                    byHand.Add(name);
            }

            return (byHand, byFoot, wrong, footAt);
        }

        using (var near = new MouseScene(fonts, legs: true))
        {
            var (byHand, byFoot, wrong, _) = Scan(near);
            Check($"mouse, Auto, standing close: hands where hands get there, no foot (hands: {string.Join(", ", byHand)}; feet: {string.Join(", ", byFoot)}; wrong: {string.Join("; ", wrong)})",
                wrong.Count == 0 && byHand.Count > 0 && byFoot.Count == 0);
        }

        using var scene = new MouseScene(fonts, legs: true, apart: 0.7f, look: new Vector3(0.05f, 0.92f, 0.7f));
        var far = Scan(scene);
        Check($"mouse, Auto, a step apart: a foot where only a foot gets there (hands: {string.Join(", ", far.ByHand)}; feet: {string.Join(", ", far.ByFoot)}; wrong: {string.Join("; ", far.Wrong)})",
            far.Wrong.Count == 0 && far.ByFoot.Count > 0);
        if (far.FootAt is not { } there)
            return;

        scene.Screen.MoveMouse(there);
        scene.Run(3);
        scene.Caption = "Auto: over a place only a foot reaches";
        scene.Save(output, "act-hover-auto");
        scene.Screen.Press(there);
        scene.Run(7);
        scene.Screen.Release();
        var (footOn, handOn) = (false, false);
        scene.Run(40, () =>
        {
            footOn |= scene.Aria.Member.Runtime.Feet.Exists(f => f.Act != null);
            handOn |= scene.Aria.Member.Runtime.Hands.Exists(h => h.Act != null);
        });
        var refused = string.Join(", ", scene.Aria.Member.Runtime.Limbs.Where(l => l.Refused is { Length: > 0 }).Select(l => $"{l.Setup.Name}: {l.Refused}"));
        Check($"mouse, Auto: a click there pets with a foot, not a hand (foot {footOn}, hand {handOn}{(refused.Length > 0 ? $", refused: {refused}" : string.Empty)})", footOn && !handOn);
        scene.Caption = "Auto: the click there pets with a foot";
        scene.Run(1);
        scene.Save(output, "act-pet-auto");
        scene.Run(300);

        scene.Game.Config.TouchWith = Configuration.TouchHands;
        scene.Screen.MoveMouse(there);
        scene.Run(3);
        Check("mouse, Hands: the same place is no foot's", !(bool)feetField.GetValue(scene.Game.Plugin.Acts)!);
    }

    /// <summary> The checks of the mouse on a body, and the pictures of what shows over the game meanwhile. </summary>
    public static int RunMouse(string output, string fonts)
    {
        var (passedBefore, failedBefore) = (passed, failed);
        using var scene = new MouseScene(fonts);
        var (game, screen) = (scene.Game, scene.Screen);
        var left = scene.Hand(right: false);
        var shoulder = scene.Place("Right shoulder");
        var arm = scene.Place("Right upper arm");

        screen.MoveMouse(scene.At(shoulder.WorldPos));
        scene.Run(2);
        var onRing = scene.Over();
        Check("mouse: over the middle of a place, that place is under the mouse", onRing is { Place: "Right shoulder", InReach: true } && onRing.Value.On.Length() < 0.01f);

        var map = new SkinMap();
        lock (game.Deformer.Gate)
            game.Deformer.BuildSkin(scene.Aria.Member, scene.Mira.Member, hold: true, map);
        var node = map.IndexOf(shoulder);
        var toArm = arm.WorldPos - shoulder.WorldPos;
        var way = Vector2.Normalize(new Vector2(Vector3.Dot(toArm, map.Nodes[node].Across), Vector3.Dot(toArm, map.Nodes[node].Along)));
        var offRing = map.At(node, way * 0.05f + new Vector2(-way.Y, way.X) * 0.02f)!.Value.At;
        screen.MoveMouse(scene.At(offRing));
        scene.Run(2);
        var off = scene.Over();
        Check($"mouse: well away from the middle, it still is, and where on it is known ({(off?.On.Length() ?? 0f) * 100f:F1} cm from the middle)",
            off is { Place: "Right shoulder", InReach: true } && off.Value.On.Length() is > 0.035f and < 0.075f);

        var between = map.At(node, way * 0.10f)!.Value.At;
        screen.MoveMouse(scene.At(between));
        scene.Caption = "Alt held, outline: the mouse on the skin between Mira's right shoulder and upper arm";
        scene.Run(2);
        var mid = scene.Over();
        Check($"mouse: on the skin between a shoulder and its upper arm, where no ring is, there is skin under the mouse ({mid?.Place}, {(mid?.On.Length() ?? 0f) * 100f:F1} cm from its middle)",
            mid is { InReach: true } && mid.Value.Place is "Right shoulder" or "Right upper arm" && mid.Value.On.Length() > 0.06f);
        scene.Save(output, "act-hover");

        screen.MoveMouse(new Vector2(60f, 560f));
        scene.Run(2);
        Check("mouse: over nothing, nothing is under the mouse, and a click goes to the game", scene.Over() == null);

        screen.MoveMouse(scene.At(scene.Place("Back, left side").WorldPos));
        scene.Run(2);
        var behind = scene.Over();
        Check($"mouse: a place on the far side of the body is not picked through it ({behind?.Place ?? "nothing"} under the mouse over the back's middle)",
            behind == null || !behind.Value.Place.StartsWith("Back", StringComparison.Ordinal));

        var began = new List<ActRun>();
        void Watch()
        {
            foreach (var (_, act) in game.Own.Began)
                began.Add(act);
        }

        var clickAt = scene.At(offRing);
        screen.MoveMouse(clickAt);
        scene.Run(2, Watch);
        screen.Press(clickAt);
        scene.Run(7, Watch);
        screen.Release();
        scene.Run(3, Watch);
        var pet = began.LastOrDefault();
        var petAt = Vector3.Zero;
        scene.Run(70, () =>
        {
            Watch();
            if (left.Act is { Phase: ActPhase.Stroke, Time: < 0.03f } act)
                petAt = act.Point;
        });
        Check($"mouse: a click is a pet on the place under the mouse, where it was clicked ({(pet == null ? 0f : pet.On.Length()) * 100f:F1} cm from the place's middle), with the left hand for the left button",
            pet is { Kind: ActKind.Tap, Strokes: LinkEngine.PetStrokes } && ReferenceEquals(pet.Spot, shoulder) && pet.On.Length() > 0.035f && left.Act is { Kind: ActKind.Tap } && petAt != Vector3.Zero
            && Vector3.Distance(petAt, offRing) < 0.06f);
        scene.Caption = "A click on the shoulder: the left hand pets it";
        scene.Run(1, Watch);
        scene.Save(output, "act-pet");
        scene.Run(260, Watch);

        began.Clear();
        screen.Press(clickAt);
        scene.Run(2, Watch);
        screen.Release();
        scene.Run(4, Watch);
        Check("mouse: a very quick click is a short pat", began.LastOrDefault() is { Kind: ActKind.Tap, Strokes: 1 });
        scene.Run(200, Watch);

        ActRun? Flick(float pixels)
        {
            began.Clear();
            screen.MoveMouse(clickAt);
            scene.Run(2, Watch);
            screen.Press(clickAt);
            scene.Run(1, Watch);
            scene.Glide(clickAt, clickAt + new Vector2(pixels, 0f), 5, Watch);
            screen.Release();
            scene.Run(4, Watch);
            var flicked = began.LastOrDefault();
            scene.Run(200, Watch);
            return flicked;
        }

        // What a click does: a shoulder is petted by the place, slapped with Slap, and with adult content off for one of the two it is a pet whatever is chosen.
        var wasAdult = game.Config.AdultContent;
        ActKind? Click(bool adult, ClickDoes does)
        {
            (game.Config.AdultContent, game.Config.ClickDoes) = (adult, does);
            scene.Run(3, Watch);
            began.Clear();
            screen.MoveMouse(clickAt);
            scene.Run(2, Watch);
            screen.Press(clickAt);
            scene.Run(7, Watch);
            screen.Release();
            scene.Run(4, Watch);
            if (does == ClickDoes.Slap && adult)
            {
                scene.Caption = "Slap chosen: the hand on its way to the shoulder";
                scene.Save(output, "act-slap");
            }

            var did = began.LastOrDefault()?.Kind;
            scene.Run(200, Watch);
            return did;
        }

        var clicks = (ByPlace: Click(true, ClickDoes.Auto), Slap: Click(true, ClickDoes.Slap), Pet: Click(true, ClickDoes.Pet), Off: Click(false, ClickDoes.Slap));
        Check($"mouse: a click on a shoulder pets by the place, slaps with Slap, pets with Pet, and pets with adult content off ({clicks})",
            clicks is { ByPlace: ActKind.Tap, Slap: ActKind.Slap, Pet: ActKind.Tap, Off: ActKind.Tap });
        screen.MoveMouse(clickAt);
        (game.Config.AdultContent, game.Config.ClickDoes) = (true, ClickDoes.Slap);
        scene.Run(3);
        scene.Caption = "Slap chosen: a small hand beside the pad says a click slaps";
        scene.Run(1);
        scene.Save(output, "act-slap-hover");
        (game.Config.AdultContent, game.Config.ClickDoes) = (wasAdult, ClickDoes.Auto);
        scene.Run(3);

        var (small, big) = (Flick(45f), Flick(190f));
        Check($"mouse: a quick flick pets, stroking the way of the flick, a long one as gently as a short one ({small?.Strength:F2}, {big?.Strength:F2})",
            small is { Kind: ActKind.Tap } && big is { Kind: ActKind.Tap } && small.Way.LengthSquared() > 0.5f && big.Way.LengthSquared() > 0.5f
            && small.Strength <= LinkEngine.PetMost && big.Strength <= LinkEngine.PetMost);

        began.Clear();
        screen.MoveMouse(scene.At(shoulder.WorldPos));
        scene.Run(2, Watch);
        screen.Press(scene.At(shoulder.WorldPos));
        scene.Run(40, Watch);
        var held = left.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } && ReferenceEquals(left.Act.Spot, shoulder);
        Check("mouse: the button held, the hand takes hold where it was pressed", held && began.Count == 1);

        var (worstStep, worstKick, offMouse, offAllowed) = (0f, 0f, 0f, float.MinValue);
        var (last, lastStep) = (scene.Aria.Character.WorldNow("j_te_l"), Vector3.Zero);
        var frames = 0;
        void Dragging()
        {
            Watch();
            var now = scene.Aria.Character.WorldNow("j_te_l");
            var step = now - last;
            worstStep = MathF.Max(worstStep, step.Length());
            if (frames++ > 0)
                worstKick = MathF.Max(worstKick, (step - lastStep).Length());
            (last, lastStep) = (now, step);
            if (left.Act is { } act)
                offAllowed = MathF.Max(offAllowed, MathF.Min(Vector3.Distance(act.Point, shoulder.WorldPos) - SkinMap.Radius(PartTemplates.Shoulders), FromLine(act.Point, shoulder.WorldPos, arm.WorldPos) - SkinMap.Radius(PartTemplates.UpperArms)));
        }

        static float FromLine(Vector3 point, Vector3 a, Vector3 b)
        {
            var line = b - a;
            return Vector3.Distance(point, a + line * Math.Clamp(Vector3.Dot(point - a, line) / line.LengthSquared(), 0f, 1f));
        }

        var armAt = scene.At(arm.WorldPos);
        scene.Caption = "The button held and dragged: the hand goes with the mouse over the shoulder toward the upper arm";
        scene.Glide(scene.At(shoulder.WorldPos), scene.At(between), 30, Dragging);
        scene.Save(output, "act-free-hand");
        if (left.Act is { } onTheWay)
            offMouse = Vector2.Distance(scene.At(onTheWay.Point), scene.At(between));
        scene.Glide(scene.At(between), armAt, 30, Dragging);
        scene.Run(20, Dragging);
        var onArm = left.Act is { Phase: ActPhase.Held } && ReferenceEquals(left.Act.Spot, arm) && Vector3.Distance(left.Act.Point, arm.WorldPos) < 0.02f;
        Check($"mouse: dragged, the hand follows the mouse over the skin to the upper arm ({offMouse:F0} pixels behind the mouse on the way), its place now the upper arm, in one hold", onArm && offMouse < 40f && began.Count == 1);

        var far = armAt + new Vector2(-135f, 150f);
        scene.Caption = "The mouse far off the body: the hand stays at the edge of what Mira allows";
        scene.Glide(armAt, far, 40, Dragging);
        scene.Run(20, Dragging);
        var stopped = left.Act is { Phase: ActPhase.Held } ? Vector3.Distance(left.Act.Point, arm.WorldPos) : -1f;
        scene.Save(output, "act-edge");
        Check($"mouse: with the mouse far off the body the hand stops at the edge of the last place ({stopped * 100f:F1} cm from the upper arm's middle), still holding",
            stopped > 0.04f && stopped <= SkinMap.Radius(PartTemplates.UpperArms) + 0.01f);
        Check($"mouse: all the way the hand stays on what Mira allows ({offAllowed * 100f:F1} cm past it at the most)", offAllowed < 0.025f);
        Check($"mouse: and its wrist never jumps ({worstStep * 100f:F1} cm in a frame at the most, changing by {worstKick * 100f:F2} cm between two frames)", worstStep < 0.03f && worstKick < 0.012f);

        scene.Glide(far, armAt, 30, Dragging);
        scene.Run(20, Dragging);
        var back = left.Act is { Phase: ActPhase.Held } && Vector3.Distance(left.Act.Point, arm.WorldPos) < 0.03f;

        var waist = scene.Place("Right side of the waist");
        var (stepBefore, kickBefore) = (worstStep, worstKick);
        (worstStep, worstKick) = (0f, 0f);
        scene.Glide(armAt, scene.At(waist.WorldPos), 12, Dragging);
        scene.Run(50, Dragging);
        var hopped = left.Act is { Phase: ActPhase.Held } && ReferenceEquals(left.Act.Spot, waist) && Vector3.Distance(left.Act.Point, waist.WorldPos) < 0.03f;
        Check($"mouse: moved quickly on to another part of the body that is not next to the arm, the hand goes over to it in the same hold, without a jump ({worstStep * 100f:F1} cm in a frame at the most, changing by {worstKick * 100f:F2} cm between two frames)",
            hopped && began.Count == 1 && worstStep < 0.03f && worstKick < 0.012f);
        scene.Glide(scene.At(waist.WorldPos), armAt, 12, Dragging);
        scene.Run(50, Dragging);
        back &= left.Act is { Phase: ActPhase.Held } && Vector3.Distance(left.Act.Point, arm.WorldPos) < 0.03f;
        (worstStep, worstKick) = (MathF.Max(worstStep, stepBefore), MathF.Max(worstKick, kickBefore));
        screen.Release();
        scene.Run(4, Watch);
        Check("mouse: brought back, the hand comes back with it; the button let go, it lets go", back && left.Act is null or { Phase: ActPhase.Return } && !scene.Pressing);
        scene.Run(120);

        foreach (var next in new[] { PartTemplates.UpperArms, PartTemplates.Chest, PartTemplates.Back })
            PartTemplates.SetAllow(scene.Mira.Member.Runtime.Setup, next, Allow.Grab, false);
        scene.Run(3);
        screen.MoveMouse(scene.At(shoulder.WorldPos));
        scene.Run(2);
        screen.Press(scene.At(shoulder.WorldPos));
        scene.Run(40);
        scene.Glide(scene.At(shoulder.WorldPos), armAt, 40);
        scene.Run(20);
        var kept = left.Act is { Phase: ActPhase.Held } act2 && ReferenceEquals(act2.Spot, shoulder) ? Vector3.Distance(act2.Point, shoulder.WorldPos) : -1f;
        screen.Release();
        scene.Run(150);
        Check($"mouse: with the upper arm, the chest and the back switched off for holding, a drag from the shoulder toward the arm ends at the shoulder's edge ({kept * 100f:F1} cm from its middle)",
            kept > 0.04f && kept <= SkinMap.Radius(PartTemplates.Shoulders) + 0.005f);
        foreach (var next in new[] { PartTemplates.UpperArms, PartTemplates.Chest, PartTemplates.Back })
            PartTemplates.SetAllow(scene.Mira.Member.Runtime.Setup, next, Allow.Grab, true);

        ImGui.GetIO().AddKeyEvent(ImGuiKey.ModCtrl, true);
        var right = scene.Hand(right: true);
        screen.MoveMouse(scene.At(shoulder.WorldPos));
        scene.Run(2);
        screen.Press(scene.At(shoulder.WorldPos));
        scene.Run(40);
        var bothHold = left.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } && right.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held }
                       && ReferenceEquals(left.Act.Spot, shoulder) && right.Act.Spot.Setup.Name == "Left shoulder";
        scene.Caption = "Ctrl held: both hands, dragged from the shoulders to the upper arms";
        scene.Glide(scene.At(shoulder.WorldPos), armAt, 50);
        scene.Run(25);
        var otherArm = scene.Place("Left upper arm");
        var mirrored = left.Act is { Phase: ActPhase.Held } && right.Act is { Phase: ActPhase.Held } && ReferenceEquals(left.Act.Spot, arm) && ReferenceEquals(right.Act.Spot, otherArm)
            ? MathF.Abs(Vector3.Distance(left.Act.Point, arm.WorldPos) - Vector3.Distance(right.Act.Point, otherArm.WorldPos)) : -1f;
        scene.Save(output, "act-both-hands");
        screen.Release();
        scene.Run(6);
        Check($"mouse: with the key for both hands, both take hold, one on each side, and move over the body together as in a mirror ({mirrored * 1000f:F1} mm apart in how far each is from its place's middle)",
            bothHold && mirrored is >= 0f and < 0.01f && left.Act is null or { Phase: ActPhase.Return } && right.Act is null or { Phase: ActPhase.Return });
        scene.Run(150);

        var otherShoulder = scene.Place("Left shoulder");
        screen.MoveMouse(scene.At(shoulder.WorldPos));
        scene.Run(2);
        screen.Press(scene.At(shoulder.WorldPos));
        scene.Run(40);
        scene.Caption = "Ctrl held: both hands on the shoulders, the mouse dragged over to the other shoulder";
        scene.Glide(scene.At(shoulder.WorldPos), scene.At(otherShoulder.WorldPos), 50);
        scene.Run(25);
        var sides = $"{left.Act?.Spot.Setup.Name ?? "nothing"} / {right.Act?.Spot.Setup.Name ?? "nothing"}";
        var follows = right.Act is { Phase: ActPhase.Held } ? Vector3.Distance(right.Act.Point, otherShoulder.WorldPos) : -1f;
        scene.Save(output, "act-both-hands-other-side");
        screen.Release();
        scene.Run(6);
        Check($"mouse: both hands held and the mouse over on the other side, each hand keeps its own side (left hand / right hand: {sides}) and the one there follows the mouse ({follows * 100f:F1} cm from it)",
            sides == "Right shoulder / Left shoulder" && follows is >= 0f and < 0.07f);
        ImGui.GetIO().AddKeyEvent(ImGuiKey.ModCtrl, false);
        scene.Run(150);

        game.Config.ActRings = 2;
        screen.MoveMouse(scene.At(between));
        scene.Caption = "Rings clear, as in 0.10: the same, with every place ringed";
        scene.Run(3);
        scene.Save(output, "act-rings-clear");
        game.Config.ActRings = 0;
        scene.Caption = "Rings off: only the mark under the mouse";
        scene.Run(3);
        scene.Save(output, "act-rings-off");
        Check("mouse: with the rings off, the skin under the mouse is found all the same", scene.Over() is { InReach: true });
        game.Config.ActRings = 1;
        MiddleFlips(scene, shoulder);
        scene.Save(output, "act-feet-none-in-reach");
        FootMouse(output, fonts);
        AutoMouse(output, fonts);
        StrokeMouse(output, fonts);
        SelfMouse(output, fonts);
        StayMouse(output, fonts);
        ThingMouse(output, fonts);
        OntoMouse(fonts);
        CompanionMouse(output, fonts);

        Console.WriteLine($"acts with the mouse, whole plugin: {passed - passedBefore} passed, {failed - failedBefore} failed");
        return failed - failedBefore;
    }
}
