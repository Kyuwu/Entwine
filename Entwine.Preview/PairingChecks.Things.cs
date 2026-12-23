using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class PairingChecks
{
    private static object? ActsField(ActInput acts, string name) => typeof(ActInput).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(acts);

    /// <summary> The thing under the mouse as the plugin's own mouse handling has it: found, and in reach of a limb. </summary>
    private static (bool Found, bool InReach) ThingOver(ActInput acts)
    {
        var hit = ActsField(acts, "overThing")!;
        var type = hit.GetType();
        return ((bool)type.GetField("Found")!.GetValue(hit)!, (bool)type.GetField("InReach")!.GetValue(hit)!);
    }

    /// <summary> Touching things: the ground by the feet, and a wall behind somebody. </summary>
    private static void ThingMouse(string output, string fonts)
    {
        ThingFeet(output, fonts);
        ThingsBehindBodies(fonts);
        ThingsLetGoOf(fonts);
    }

    /// <summary> The odd ways a press on the ground ends: the key let go before the button, a place the engine would not have, and the marks switched off. </summary>
    private static void ThingsLetGoOf(string fonts)
    {
        using var scene = new MouseScene(fonts, legs: true, apart: 3f, look: new Vector3(0f, 0.15f, 0.1f), view: new Vector3(0.2f, -0.75f, 0.6f)) { KeepOn = false };
        var (game, screen, acts) = (scene.Game, scene.Screen, scene.Game.Plugin.Acts);
        var kept = acts.Kept;
        var foot = scene.Aria.Member.Runtime.Feet.First(f => !f.IsRight);
        bool On() => foot.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held, World: not null };
        static void Alt(bool down) => ImGui.GetIO().AddKeyEvent(ImGuiKey.ModAlt, down);
        var near = scene.At(new Vector3(0.20f, 0f, 0.05f));
        void Press(int frames)
        {
            Alt(true);
            screen.MoveMouse(near);
            scene.Run(4);
            screen.Press(near);
            scene.Run(frames);
        }

        // Alt up a moment before the button: the foot stays, well past the time a hold nobody asks for is given, and the next Alt moves nothing.
        game.Config.TouchWith = Configuration.TouchFeet;
        Press(40);
        var held = On();
        Alt(false);
        scene.Run(3);
        screen.Release();
        scene.Run(300);
        var (stays, at) = (kept.Count == 1 && kept[0].Running && On(), foot.ShownGripWorld);
        Alt(true);
        screen.MoveMouse(new Vector2(30f, 30f));
        scene.Run(60);
        var moved = Vector3.Distance(foot.ShownGripWorld, at);
        Check($"things: the key let go before the mouse button, the foot stays on the ground all the same (held {held}, five seconds on {stays}, {kept.Count} staying), and the key held again moves nothing ({moved * 1000f:F1} mm)",
            held && stays && !scene.Pressing && moved < 0.002f);

        // With the marks off nothing shows, and a click on the foot still takes it off.
        game.Config.ActRings = 0;
        var pin = scene.At(foot.Act?.Point ?? Vector3.Zero);
        screen.MoveMouse(pin);
        scene.Run(3);
        screen.Press(pin);
        scene.Run(3);
        screen.Release();
        scene.Run(150);
        Check($"things: with Marks while petting off, a quick click on a foot that stays still takes it off (staying {kept.Count}, act {foot.Act?.Phase.ToString() ?? "none"})", kept.Count == 0 && foot.Act == null);
        game.Config.ActRings = 1;

        // The engine would not have it: let go of, it does not wait for a chance. Lost for a moment only: it comes back, and walking off ends it for good.
        Press(40);
        var serial = foot.ActSerial;
        (foot.Act, foot.Asked, foot.RefusedSerial, foot.Refused) = (null, null, serial, "under its own body");
        screen.Release();
        scene.Run(60);
        var refused = (kept.Count, foot.Act != null);
        Press(40);
        (foot.Act, foot.Asked) = (null, null);
        screen.Release();
        scene.Run(150);
        var back = kept.Count == 1 && kept[0].World is { Placed: true } && On();
        scene.Aria.Character.Place(new Vector3(0.5f, 0f, 0f), 0f, 1f);
        scene.Run(60);
        Alt(false);
        Check($"things: a place the engine would not have is not kept waiting ({refused.Item1} staying); one lost for a moment comes back ({back}), and walking off ends it for good ({kept.Count} staying)",
            refused is (0, false) && back && kept.Count == 0);

        // The middle button while a foot is held there: how the body bends for it, for adults only; the press goes on, and what a click uses stays as it is.
        scene.Aria.Character.Place(Vector3.Zero, 0f, 1f);
        scene.Run(60);
        var mine = game.Config.SetupFor(scene.Aria.Member.Name);
        void Middle()
        {
            screen.Middle(true);
            scene.Run(1);
            screen.Middle(false);
            scene.Run(6);
        }

        game.Config.AdultContent = false;
        Press(40);
        Middle();
        var without = mine.Bend == BendPose.Neutral && scene.Pressing && On();
        game.Config.AdultContent = true;
        Middle();
        var teases = mine.Bend == BendPose.Teasing && game.Config.TouchWith == Configuration.TouchFeet && scene.Pressing && On();
        screen.Release();
        scene.Run(60);

        // Its mark pressed, the middle button, let go at once: the other way again, and the foot is not taken off. With nothing pressed it is for Hands, Feet and Auto, on the mark too.
        pin = foot.Act is { } there ? scene.At(there.Point) : near;
        screen.MoveMouse(pin);
        scene.Run(3);
        screen.Press(pin);
        scene.Run(2);
        Middle();
        screen.Release();
        scene.Run(60);
        var again = mine.Bend == BendPose.Neutral && kept.Count == 1 && On();
        Middle();
        var limbs = mine.Bend == BendPose.Neutral && game.Config.TouchWith == Configuration.TouchAuto && On();
        acts.LiftAll();
        Alt(false);
        scene.Run(60);
        Check($"things: the middle button while a foot is held on the ground switches Teasing on ({teases}) and, with its mark pressed, off without taking the foot off ({again}); never without adult content ({without}); with nothing pressed it picks the limbs as ever ({limbs})",
            without && teases && again && limbs);
    }

    private static void ThingFeet(string output, string fonts)
    {
        using var scene = new MouseScene(fonts, legs: true, apart: 3f, look: new Vector3(0f, 0.15f, 0.1f), view: new Vector3(0.2f, -0.75f, 0.6f));
        var (game, screen, acts) = (scene.Game, scene.Screen, scene.Game.Plugin.Acts);
        var aria = scene.Aria.Member.Runtime;
        var kept = acts.Kept;
        HandState Foot(bool rightSide) => aria.Feet.First(f => f.IsRight == rightSide);
        ActInput.KeptHold? KeptOf(bool rightSide) => kept.FirstOrDefault(h => h.Feet && h.Right == rightSide && h.World != null);
        static bool OnThing(HandState limb) => limb.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held, World: not null };
        static void Alt(bool down) => ImGui.GetIO().AddKeyEvent(ImGuiKey.ModAlt, down);
        void Put(Vector3 at, int frames = 30)
        {
            screen.MoveMouse(scene.At(at));
            scene.Run(2);
            screen.Press(scene.At(at));
            scene.Run(frames);
            screen.Release();
            scene.Run(90);
        }

        // Just outside the left foot (Aria's left is +X): a foot gets there with the hips still.
        var near = new Vector3(0.20f, 0f, 0.05f);
        game.Config.TouchWith = Configuration.TouchFeet;
        screen.MoveMouse(scene.At(near));
        scene.Run(3);
        var quiet = ThingOver(acts);
        Put(near, 40);
        Check($"things: with Keep mouse on alone the ground takes no press (found {quiet.Found}, a foot on it {OnThing(Foot(false))}, staying {kept.Count})",
            !quiet.Found && !OnThing(Foot(false)) && kept.Count == 0);

        Alt(true);
        screen.MoveMouse(scene.At(near));
        scene.Run(3);
        var over = ThingOver(acts);
        var taken = (bool)ActsField(acts, "catcherHovered")!;
        scene.Caption = "Alt held over the ground by the left foot: the print of the sole where it would go";
        scene.Run(1);
        scene.Save(output, "thing-hover-foot");
        Check($"things: with Alt held the ground by the left foot is found and in reach, and the click is Entwine's (found {over.Found}, in reach {over.InReach}, under the mouse {taken})",
            over is { Found: true, InReach: true } && taken);

        screen.Press(scene.At(near));
        scene.Run(6);
        screen.Release();
        scene.Run(30);
        Check($"things: a quick click on the ground does nothing (a foot on it {OnThing(Foot(false))}, asked {Foot(false).Asked != null}, staying {kept.Count})",
            !OnThing(Foot(false)) && Foot(false).Asked == null && kept.Count == 0);

        var toesBefore = scene.Aria.Character.WorldNow("j_asi_e_r");
        Put(near);
        scene.Run(30);
        var placed = KeptOf(false);
        var sole = placed?.World is { } placedAt ? Vector3.Distance(Foot(false).ShownGripWorld, placedAt.Point) : -1f;
        var toesMoved = Vector3.Distance(scene.Aria.Character.WorldNow("j_asi_e_r"), toesBefore);
        scene.Caption = "Held on the ground and let go: the left foot stays there by itself";
        scene.Save(output, "thing-foot-placed");
        Check($"things: held on the ground and let go, the left foot stays by itself with Holds stay off (\"{(placed != null ? ActInput.KeptWords(placed) : "nothing")}\", sole {sole * 100f:F1} cm from the spot, right toes moved {toesMoved * 1000f:F1} mm)",
            !game.Config.HandsStay && placed != null && OnThing(Foot(false)) && sole is >= 0f and < 0.02f && toesMoved < 0.005f && ActInput.KeptWords(placed) == "Left foot on the floor");

        var pinAt = scene.At(Foot(false).Act?.Point ?? near);
        screen.MoveMouse(pinAt);
        scene.Run(2);
        screen.Press(pinAt);
        scene.Run(3);
        screen.Release();
        scene.Run(150);
        Check($"things: a quick click on the foot's mark takes it off (staying {kept.Count}, act {Foot(false).Act?.Phase.ToString() ?? "none"})", kept.Count == 0 && Foot(false).Act == null);

        // Switched off: the foot that is there lets go, and the ground takes no press until it is on again.
        Put(near);
        var wasOn = OnThing(Foot(false)) && kept.Count == 1;
        acts.SetThings(false);
        scene.Run(150);
        var letGo = kept.Count == 0 && Foot(false).Act == null;
        screen.MoveMouse(scene.At(near));
        scene.Run(3);
        var offOver = ThingOver(acts).Found;
        Put(near, 40);
        var offPut = OnThing(Foot(false)) || kept.Count > 0;
        acts.SetThings(true);
        screen.MoveMouse(scene.At(near));
        scene.Run(3);
        Check($"things: with Touch things switched off the foot on the ground lets go ({wasOn}, then {letGo}), and the ground takes no press (found {offOver}, put there {offPut}); on again it is found ({ThingOver(acts).Found})",
            wasOn && letGo && !offOver && !offPut && ThingOver(acts).Found);

        screen.MoveMouse(scene.At(near));
        scene.Run(2);
        screen.Press(scene.At(near));
        scene.Run(30);
        ImGui.GetIO().AddKeyEvent(ImGuiKey.ModShift, true);
        scene.Run(2);
        screen.Release();
        scene.Run(2);
        ImGui.GetIO().AddKeyEvent(ImGuiKey.ModShift, false);
        scene.Run(150);
        Check($"things: Shift as you let go takes the foot back (staying {kept.Count}, act {Foot(false).Act?.Phase.ToString() ?? "none"})", kept.Count == 0 && Foot(false).Act == null);

        // The bar on hands: a press on the right foot itself picks it up where it stands, and it goes aside without a jump.
        game.Config.TouchWith = Configuration.TouchHands;
        var picked = Foot(true);
        var stood = picked.ShownGripWorld;
        var onFoot = scene.At(stood) + new Vector2(4f, 3f);
        screen.MoveMouse(onFoot);
        scene.Run(3);
        var under = ReferenceEquals(ActsField(acts, "limbUnder"), picked);
        screen.Press(onFoot);
        scene.Run(16);
        var jump = picked.Asked?.World is { } first ? Vector2.Distance(new Vector2(first.Point.X, first.Point.Z), new Vector2(stood.X, stood.Z)) : -1f;
        scene.Glide(onFoot, onFoot + new Vector2(55f, 0f), 20);
        screen.Release();
        scene.Run(120);
        var aside = KeptOf(true)?.World is { } put ? stood.X - put.Point.X : -1f;
        scene.Caption = "Alt held, the right foot pressed where it stands and dragged aside: it stays where it was put";
        scene.Save(output, "thing-foot-picked");
        Check($"things: the user's own right foot is picked up with the bar on hands (under the mouse {under}), without a jump ({jump * 100f:F1} cm from where it stood), and put down {aside * 100f:F1} cm aside",
            under && jump is >= 0f and < 0.03f && aside > 0.035f && OnThing(picked));
        acts.LiftAll();
        scene.Run(150);

        game.Config.TouchWith = Configuration.TouchFeet;
        Put(near);
        var put1 = KeptOf(false) != null && OnThing(Foot(false));
        scene.Aria.Character.Place(new Vector3(0.03f, 0f, 0f), 0f, 1f);
        scene.Run(20);
        var small = KeptOf(false) != null;
        scene.Aria.Character.Place(new Vector3(0.07f, 0f, 0f), 0f, 1f);
        scene.Run(20);
        var walked = KeptOf(false) == null;
        scene.Aria.Character.Place(Vector3.Zero, 0f, 1f);
        scene.Run(150);
        Put(near);
        var put2 = KeptOf(false) != null;
        scene.Aria.Character.Place(Vector3.Zero, 30f, 1f);
        scene.Run(20);
        var turned = KeptOf(false) == null;
        scene.Aria.Character.Place(Vector3.Zero, 0f, 1f);
        scene.Run(150);
        Check($"things: a foot on the ground stays with 3 cm of walking ({small}), and lets go by itself at 7 cm ({walked}) and with a turn of 30 degrees ({turned})",
            put1 && put2 && small && walked && turned && Foot(false).Act == null);

        Put(near);
        var from = scene.At(Foot(false).Act?.Point ?? near);
        screen.MoveMouse(from);
        scene.Run(2);
        screen.Press(from);
        scene.Run(2);
        scene.Glide(from, from - new Vector2(500f, 0f), 30);
        scene.Caption = "Dragged beyond reach: the foot stays where it got to, and the ground under the mouse says too far";
        scene.Run(2);
        scene.Save(output, "thing-too-far");
        screen.Release();
        scene.Run(60);
        var last = KeptOf(false)?.World;
        var gets = last is { } held && LinkEngine.ThingWhyNot(Foot(false), held.Point, held.Normal, 1.05f) == null;
        Check($"things: dragged out of reach the foot stays where it last got to (kept {last != null}, a place it gets to {gets}, on it {OnThing(Foot(false))})", last != null && gets && OnThing(Foot(false)));
        acts.LiftAll();
        scene.Run(150);

        ImGui.GetIO().AddKeyEvent(ImGuiKey.ModCtrl, true);
        (Vector3 Right, Vector3 Left)? Both(Vector3 at)
        {
            Put(at);
            scene.Run(30);
            return KeptOf(true)?.World is { } r && KeptOf(false)?.World is { } l ? (r.Point, l.Point) : null;
        }

        var spread = Both(near);
        scene.Caption = "Ctrl and Alt held: both feet, mirrored across the body";
        scene.Save(output, "thing-both-feet");
        acts.LiftAll();
        scene.Run(150);
        var close = Both(new Vector3(0.02f, 0f, 0.15f));
        ImGui.GetIO().AddKeyEvent(ImGuiKey.ModCtrl, false);
        acts.LiftAll();
        scene.Run(150);
        Alt(false);
        Check($"things: with Ctrl both feet go, mirrored across the body ({(spread is { } s ? $"{(s.Right.X + s.Left.X) * 100f:F1} cm off the middle" : "not both")}), and near the middle a hip's width apart ({(close is { } c ? $"{(c.Left.X - c.Right.X) * 100f:F1} cm" : "not both")})",
            spread is { } a && MathF.Abs(a.Right.X + a.Left.X) < 0.01f && MathF.Abs(a.Right.Z - a.Left.Z) < 0.01f
            && close is { } b && MathF.Abs(b.Left.X - b.Right.X - 0.18f) < 0.01f);
    }

    /// <summary> Skin always wins, a press on skin keeps things off for a moment, and a body hides the wall behind it even when it allows nothing. </summary>
    private static void ThingsBehindBodies(string fonts)
    {
        using var scene = new MouseScene(fonts) { WallZ = 0.95f };
        var (game, screen, acts) = (scene.Game, scene.Screen, scene.Game.Plugin.Acts);
        var shoulder = scene.Place("Left shoulder");
        var left = scene.Hand(right: false);
        ImGui.GetIO().AddKeyEvent(ImGuiKey.ModAlt, true);
        Vector2? WallBeside()
        {
            for (var x = scene.Size.X - 20f; x > 20f; x -= 20f)
            {
                screen.MoveMouse(new Vector2(x, scene.Size.Y * 0.5f));
                scene.Run(1);
                if (ThingOver(acts).Found)
                    return new Vector2(x, scene.Size.Y * 0.5f);
            }

            return null;
        }

        screen.MoveMouse(scene.At(shoulder.WorldPos));
        scene.Run(3);
        var onSkin = ThingOver(acts).Found;
        screen.Press(scene.At(shoulder.WorldPos));
        scene.Run(40);
        var held = left.Act is { Kind: ActKind.Hold, World: null } act && ReferenceEquals(act.Spot, shoulder);
        screen.Release();
        scene.Run(150);
        Check($"things: over Mira's shoulder with a wall behind her, the skin has it (a thing found {onSkin}, the hand on her shoulder {held})", !onSkin && held);

        var wall = WallBeside();
        screen.MoveMouse(scene.At(shoulder.WorldPos));
        scene.Run(2);
        screen.Press(scene.At(shoulder.WorldPos));
        scene.Run(3);
        screen.Release();
        screen.MoveMouse(wall ?? Vector2.Zero);
        scene.Run(6);
        var soon = ThingOver(acts).Found;
        scene.Run(20);
        var later = ThingOver(acts).Found;
        Check($"things: just after a pet the wall beside Mira takes nothing (wall on screen {wall != null}, found within 0.1 s {soon}), a moment later it is there ({later})", wall != null && !soon && later);

        var linkWith = game.Config.LinkWith;
        game.Config.LinkWith = LinkWith.PairsOnly;
        screen.MoveMouse(scene.At(scene.Mira.Character.WorldNow("j_sebo_b")));
        scene.Run(3);
        var hidden = ThingOver(acts).Found;
        screen.MoveMouse(wall ?? Vector2.Zero);
        scene.Run(3);
        var beside = ThingOver(acts).Found;
        game.Config.LinkWith = linkWith;
        ImGui.GetIO().AddKeyEvent(ImGuiKey.ModAlt, false);
        scene.Run(3);
        Check($"things: with Mira not one to link with, her body still hides the wall behind it (found on her chest {hidden}), and the wall beside her is there ({beside})", !hidden && beside);
    }
}

