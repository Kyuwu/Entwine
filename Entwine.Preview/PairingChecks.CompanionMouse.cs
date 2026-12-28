using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class PairingChecks
{
    /// <summary> The mouse with a companion's hands: Aria is the companion here and Mira the user, so the picture is the one of the user's own mouse. </summary>
    private static void CompanionMouse(string output, string fonts)
    {
        CompanionTouches(output, fonts);
        CompanionOnThings(fonts);
    }

    private static void AsCompanion(MouseScene scene)
    {
        scene.Game.LogIn(scene.Mira.Name);
        scene.Game.Config.Companions = [new CompanionConfig { Name = scene.Aria.Name }];
        scene.Aria.Member.FromCompanion = true;
        scene.KeepOn = false;
    }

    private static void CompanionTouches(string output, string fonts)
    {
        using var scene = new MouseScene(fonts);
        var (game, screen, acts) = (scene.Game, scene.Screen, scene.Game.Plugin.Acts);
        AsCompanion(scene);
        var name = scene.Aria.Name;
        var (left, shoulder, waist) = (scene.Hand(right: false), scene.Place("Left shoulder"), scene.Place("Right side of the waist"));
        var saved = left.Setup;
        IReadOnlyList<ActInput.KeptHold> Its() => acts.KeptBy(name);
        bool On(SpotState place) => left.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } act && ReferenceEquals(act.Spot, place);
        bool Hold(SpotState place, bool shift)
        {
            screen.MoveMouse(scene.At(place.WorldPos));
            scene.Run(2);
            screen.Press(scene.At(place.WorldPos));
            scene.Run(75);
            var held = On(place);
            ImGui.GetIO().AddKeyEvent(ImGuiKey.ModShift, shift);
            scene.Run(3);
            screen.Release();
            scene.Run(2);
            ImGui.GetIO().AddKeyEvent(ImGuiKey.ModShift, false);
            return held;
        }

        var without = Hold(shoulder, shift: false);
        acts.PlayWith(name);
        scene.Run(3);
        var over = scene.Over();
        var plain = Hold(shoulder, shift: false);
        scene.Run(120);
        Check($"companion's hands: with none given the mouse moves them not ({without}); given, it takes hold of the user's shoulder ({over?.Place}, {plain}) and lets go like one's own ({left.Act?.Phase.ToString() ?? "free"}, {Its().Count} staying)",
            !without && plain && left.Act == null && Its().Count == 0 && saved.PinTo.Length == 0);

        var keyed = Hold(shoulder, shift: true);
        scene.Run(150);
        var words = Its().Count > 0 ? ActInput.KeptWords(Its()[0]) : string.Empty;
        var pairs = PlacedPins.Of(game.Config.SetupFor(name), adult: false);
        Check($"companion's hands: let go with Shift it stays by the same hold ({keyed}, \"{words}\"), is saved in its setup (\"{saved.PinSpot}\") and goes to pairs ({pairs.Length} characters); the user's own holds have none of it ({acts.Kept.Count})",
            keyed && On(shoulder) && Its().Count == 1 && words == "Aria's left hand on your left shoulder" && saved.PinTo == scene.Mira.Name && saved.PinSpot == "Left shoulder" && pairs.Contains("Left shoulder") && acts.Kept.Count == 0);
        scene.Caption = "A companion's hand, moved with the mouse: the same marks as for your own";
        scene.Run(2);
        scene.Save(output, "act-companion-stays");

        // Picked up by its pad and dragged: the saved place goes along with it.
        var pad = scene.At(left.Act?.Point ?? shoulder.WorldPos);
        screen.MoveMouse(pad);
        scene.Run(3);
        screen.Press(pad);
        scene.Run(4);
        scene.Glide(pad, scene.At(waist.WorldPos), 60);
        scene.Run(60);
        screen.Release();
        scene.Run(60);
        Check($"companion's hands: its pad picked up and dragged to the waist, it stays there and is saved there (\"{saved.PinSpot}\", {Its().Count} staying)",
            Its().Count == 1 && saved.PinSpot != "Left shoulder" && saved.PinSpot.Length > 0 && left.Act?.Spot.Setup.Name == saved.PinSpot);

        // Its card gone, the user has their own hands back, and what stays goes on. After a restart it is there again, from the setup alone.
        acts.MarkShown();
        scene.Run(4);
        var back = acts.PlayAs.Length == 0 && Its().Count == 1 && left.Act != null;
        var where = saved.PinSpot;
        ((System.Collections.IDictionary)typeof(ActInput).GetField("keptOf", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(acts)!).Clear();
        (left.Asked, left.Act) = (null, null);
        scene.Run(120);
        Check($"companion's hands: its card closed, the mouse has the user's own again and the hand stays ({back}); after a restart it is held there again ({left.Act?.Spot.Setup.Name ?? "nothing"})",
            back && left.Act?.Spot.Setup.Name == where && left.Act.Phase == ActPhase.Held);

        // Lifted by its chip.
        acts.Lift(Its()[0]);
        scene.Run(120);
        var lifted = left.Act == null && saved.PinTo.Length == 0 && Its().Count == 0;
        (saved.PinTo, saved.PinSpot) = (scene.Mira.Name, "Left shoulder");
        scene.Run(120);
        var there = On(shoulder);
        (saved.PinTo, saved.PinSpot) = (string.Empty, string.Empty);
        scene.Run(120);
        Check($"companion's hands: the cross on its chip takes it off, saved place and all ({lifted}); placed and lifted in the setup by something else, the hand follows ({there}, {left.Act == null})",
            lifted && there && left.Act == null && Its().Count == 0);

        // The user walks off with a companion's hand on them: it is over, saved place and all. One of its setup that has not been there yet waits for them.
        var stood = new Vector3(0f, 0f, 0.45f);
        acts.PlayWith(name);
        scene.Run(3);
        var placed = Hold(shoulder, shift: true);
        scene.Run(60);
        placed &= Its().Count == 1 && saved.PinTo.Length > 0;
        scene.Mira.Character.Place(stood + new Vector3(0f, 0f, 1.2f), 180f, 1f);
        scene.Run(120);
        var pulled = (Its().Count, saved.PinTo.Length, left.Act == null);
        (saved.PinTo, saved.PinSpot) = (scene.Mira.Name, "Left shoulder");
        scene.Run(5);
        System.Threading.Thread.Sleep(2100);
        scene.Run(5);
        var waits = Its().Count == 1 && left.Act == null;
        scene.Mira.Character.Place(stood, 180f, 1f);
        scene.Run(120);
        var found = On(shoulder);
        (saved.PinTo, saved.PinSpot) = (string.Empty, string.Empty);
        scene.Run(120);
        Check($"companion's hands: the user walks off with its hand on them ({placed}) and it comes off for good, saved place and all ({pulled}); one from its setup that was not there yet waits for them ({waits}, {found})",
            placed && pulled is (0, 0, true) && waits && found);

        acts.PlayWith(name);
        screen.MoveMouse(scene.At(shoulder.WorldPos));
        scene.Run(3);
        screen.Press(scene.At(shoulder.WorldPos));
        scene.Run(4);
        screen.Release();
        var pets = false;
        scene.Run(60, () => pets |= left.Act is { Kind: ActKind.Tap });
        scene.Aria.Member.FromCompanion = false;
        scene.Run(3);
        Check($"companion's hands: a click pets with them ({pets}), and with the companion gone the mouse has the user's own (\"{acts.PlayAs}\")", pets && acts.PlayAs.Length == 0);
    }

    private static void CompanionOnThings(string fonts)
    {
        using var scene = new MouseScene(fonts, legs: true, apart: 3f, look: new Vector3(0f, 0.15f, 0.1f), view: new Vector3(0.2f, -0.75f, 0.6f));
        var (game, screen, acts) = (scene.Game, scene.Screen, scene.Game.Plugin.Acts);
        AsCompanion(scene);
        game.Config.TouchWith = Configuration.TouchFeet;
        acts.PlayWith(scene.Aria.Name);
        var foot = scene.Aria.Member.Runtime.Feet.First(f => !f.IsRight);
        bool On() => foot.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held, World: not null };
        var near = scene.At(new Vector3(0.20f, 0f, 0.05f));
        ImGui.GetIO().AddKeyEvent(ImGuiKey.ModAlt, true);
        screen.MoveMouse(near);
        scene.Run(4);
        screen.Press(near);
        scene.Run(40);
        var held = On();
        screen.Release();
        ImGui.GetIO().AddKeyEvent(ImGuiKey.ModAlt, false);
        scene.Run(200);
        var kept = acts.KeptBy(scene.Aria.Name);
        var (stays, words) = (On() && kept.Count == 1, kept.Count > 0 ? ActInput.KeptWords(kept[0]) : string.Empty);
        scene.Aria.Character.Place(new Vector3(0.5f, 0f, 0f), 0f, 1f);
        scene.Run(60);
        Check($"companion's hands: its foot goes on the ground and stays ({held}, {stays}, \"{words}\"), and comes off as it walks away ({kept.Count})",
            held && stays && words == "Aria's left foot on the floor" && kept.Count == 0);
    }
}
