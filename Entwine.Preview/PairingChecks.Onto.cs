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
    /// <summary> A foot and a hand in the user's hand that go onto somebody, on along them, off them onto the ground or a wall and back; and the nearest spot on somebody that a limb gets to
    /// where the mouse is on one it does not. </summary>
    internal static void OntoMouse(string fonts)
    {
        FootOnto(fonts);
        HandOnto(fonts);
        HandOverFarSide(fonts);
        NearestSpot(fonts);
    }

    private static void Alt(bool down) => ImGui.GetIO().AddKeyEvent(ImGuiKey.ModAlt, down);

    /// <summary> Puts the mouse on the user's own limb and presses it. True when it was that limb that was under the mouse. </summary>
    private static bool Grab(MouseScene scene, HandState limb, out Vector2 at)
    {
        at = scene.At(limb.ShownGripWorld);
        foreach (var off in new[] { Vector2.Zero, new(4f, 3f), new(-5f, 4f), new(6f, -5f), new(-6f, -6f) })
        {
            scene.Screen.MoveMouse(at + off);
            scene.Run(3);
            if (!ReferenceEquals(ActsField(scene.Game.Plugin.Acts, "limbUnder"), limb))
                continue;

            at += off;
            scene.Screen.Press(at);
            scene.Run(16, () => Trace(scene.Game.Plugin.Acts, limb));
            return true;
        }

        return false;
    }

    private static void Trace(ActInput acts, HandState limb)
    {
        if (Environment.GetEnvironmentVariable("ONTO_TRACE") == null)
            return;

        var press = ActsField(acts, "press");
        object? F(string n) => press?.GetType().GetField(n)!.GetValue(press);
        Console.WriteLine($"  press {(press == null ? "none" : $"thing {F("Thing")} holding {F("Holding")} has {F("HasThing")} place {F("Place")} miss {F("MissWhy")}")}; under {(ActsField(acts, "limbUnder") as HandState)?.Setup.Name} over {MouseHit(acts, "overPat")?.Spot.Setup.Name} {MouseHit(acts, "overHold")?.Spot.Setup.Name} take {ActsField(acts, "catcherTook")} {ActsField(acts, "catcherHovered")}; act {limb.Act?.Phase} {(limb.Act?.World != null ? "thing" : limb.Act?.Spot.Setup.Name)} asked {limb.Asked?.Serial} {limb.Asked?.Spot.Setup.Name} refused {limb.Refused} ended {limb.Ended} gap {limb.Gap * 100f:F1}");
    }

    private static void FootOnto(string fonts)
    {
        // Seen from Aria's left and from above, both pairs of legs in the picture.
        using var scene = new MouseScene(fonts, legs: true, apart: 0.42f, look: new Vector3(0f, 0.13f, 0.17f), view: new Vector3(-0.5f, -0.75f, 0.45f)) { KeepOn = false };
        var (game, screen, acts) = (scene.Game, scene.Screen, scene.Game.Plugin.Acts);
        var (aria, mira) = (scene.Aria.Member.Runtime, scene.Mira.Member.Runtime);
        var kept = acts.Kept;
        game.Config.TouchWith = Configuration.TouchHands;
        Alt(true);
        scene.Run(3);

        // A place on her legs that one of the feet gets to and that shows.
        var goes = (from foot in aria.Feet
            from spot in mira.Spots
            where spot.Found && !spot.IsShaft && spot.Setup.Template is PartTemplates.LowerLegs or PartTemplates.Thighs or PartTemplates.Feet && LinkEngine.SkinGets(foot, mira, spot, spot.WorldPos)
            orderby LinkEngine.FootShort(foot, spot.WorldPos)
            select (Foot: foot, Spot: spot)).ToList();
        (HandState Foot, SpotState Spot)? taken = null;
        bool Shown(Vector3 point) => scene.At(point) is var at && at.X > 25f && at.Y > 25f && at.X < scene.Size.X - 25f && at.Y < scene.Size.Y - 25f;
        foreach (var one in goes)
        {
            if (!Shown(one.Spot.WorldPos) || !Shown(one.Foot.ShownGripWorld))
                continue;

            screen.MoveMouse(scene.At(one.Spot.WorldPos));
            scene.Run(3);
            if (scene.Over() is { } over && over.Place == one.Spot.Setup.Name)
            {
                taken = one;
                break;
            }
        }

        Check($"onto: a foot gets to a place on her legs that shows ({goes.Count} pairs, {taken?.Foot.Setup.Name} and {taken?.Spot.Setup.Name})", taken != null);
        if (taken is not var (limb, place))
            return;

        bool OnHer() => limb.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held, World: null } act && ReferenceEquals(act.Target, mira);
        bool OnThing() => limb.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held, World: not null };
        var grabbed = Grab(scene, limb, out var from);
        var fastest = 0f;
        var last = limb.ShownGripWorld;
        void Watch()
        {
            fastest = MathF.Max(fastest, Vector3.Distance(limb.ShownGripWorld, last));
            Trace(acts, limb);
            last = limb.ShownGripWorld;
        }

        scene.Glide(from, scene.At(place.WorldPos), 40, Watch);
        scene.Run(60, Watch);
        var (there, gap) = (OnHer(), limb.Gap);
        screen.Release();
        scene.Run(150);
        var stays = kept.Count == 1 && kept[0] is { Feet: true, World: null, Running: true } && OnHer();
        Check($"onto: the user's own foot picked up ({grabbed}) and dragged over her leg goes onto it (there {there}, {gap * 100f:F1} cm off, {fastest * 100f:F1} cm in a frame at the most) and stays when let go of (\"{(kept.Count > 0 ? ActInput.KeptWords(kept[0]) : "nothing")}\")",
            grabbed && there && gap < 0.02f && fastest < 0.07f && stays);

        // Its mark pressed again and dragged down to the ground beside its own leg; and from there back onto her.
        var ground = (from ahead in new[] { 0.12f, 0.2f, 0.04f } from aside in new[] { 0.16f, 0.1f, 0.22f } select new Vector3(limb.IsRight ? -aside : aside, 0f, ahead)).FirstOrDefault(Shown);
        bool Drag(Vector3 to)
        {
            var at = scene.At(limb.Act?.Point ?? limb.ShownGripWorld);
            screen.MoveMouse(at);
            scene.Run(3);
            screen.Press(at);
            scene.Run(6);
            scene.Glide(at, scene.At(to), 40, Watch);
            scene.Run(60, Watch);
            screen.Release();
            scene.Run(150);
            return kept.Count == 1;
        }

        var off = Drag(ground) && OnThing() && kept[0].World != null;
        var sole = Vector3.Distance(limb.ShownGripWorld, ground);
        var back = Drag(place.WorldPos) && OnHer() && kept[0].World == null;
        Check($"onto: from her leg it is dragged down to the ground ({off}, {sole * 100f:F1} cm from the mouse) and from the ground onto her again ({back}), one hold all along ({kept.Count}), {fastest * 100f:F1} cm in a frame at the most",
            off && sole < 0.06f && back && fastest < 0.07f);

        // The touch key let go of before the button: it stays all the same.
        var pin = scene.At(limb.Act?.Point ?? limb.ShownGripWorld);
        acts.LiftAll();
        scene.Run(150);
        Alt(true);
        grabbed = Grab(scene, limb, out from);
        scene.Glide(from, scene.At(place.WorldPos), 40);
        scene.Run(30);
        Alt(false);
        scene.Run(3);
        screen.Release();
        scene.Run(200);
        Check($"onto: with the touch key let go of before the button the foot stays on her too (picked up {grabbed}, staying {kept.Count}, on her {OnHer()})", grabbed && kept.Count == 1 && OnHer());

        // A quick click on its mark takes it off.
        Alt(true);
        pin = scene.At(limb.Act?.Point ?? limb.ShownGripWorld);
        screen.MoveMouse(pin);
        scene.Run(3);
        screen.Press(pin);
        scene.Run(3);
        screen.Release();
        scene.Run(150);
        Check($"onto: a quick click on its mark takes it off her (staying {kept.Count}, act {limb.Act?.Phase.ToString() ?? "none"})", kept.Count == 0 && limb.Act == null);
        Alt(false);
    }

    private static void HandOnto(string fonts)
    {
        // The wall behind her: a hand put on it beside her comes over onto her and goes back.
        using var scene = new MouseScene(fonts, look: new Vector3(0.1f, 1.2f, 0.45f)) { WallZ = 0.62f, KeepOn = false };
        var (game, screen, acts) = (scene.Game, scene.Screen, scene.Game.Plugin.Acts);
        var mira = scene.Mira.Member.Runtime;
        var kept = acts.Kept;
        game.Config.TouchWith = Configuration.TouchHands;
        Alt(true);
        Vector2? beside = null;
        for (var x = 40f; x < scene.Size.X - 20f && beside == null; x += 12f)
        {
            screen.MoveMouse(new Vector2(x, scene.Size.Y * 0.5f));
            scene.Run(2);
            if (ThingOver(acts) is { Found: true, InReach: true })
                beside = new Vector2(x, scene.Size.Y * 0.5f);
        }

        Check($"onto: the wall beside her is within reach of a hand ({beside})", beside != null);
        if (beside is not { } wall)
            return;

        screen.Press(wall);
        scene.Run(40);
        var hand = scene.Aria.Member.Runtime.Hands.FirstOrDefault(h => h.Act is { World: not null });
        var shoulder = new[] { scene.Place("Left shoulder"), scene.Place("Right shoulder") }.FirstOrDefault(s => hand != null && LinkEngine.SkinGets(hand, mira, s, s.WorldPos));
        if (hand == null || shoulder == null)
        {
            Check($"onto: a hand is on the wall ({hand?.Setup.Name}) and gets to a shoulder ({shoulder?.Setup.Name})", false);
            return;
        }

        scene.Glide(wall, scene.At(shoulder.WorldPos), 40);
        scene.Run(60);
        var on = hand.Act is { World: null, Phase: ActPhase.Held } act && ReferenceEquals(act.Target, mira);
        scene.Glide(scene.At(shoulder.WorldPos), wall, 40);
        scene.Run(60);
        var again = hand.Act is { World: not null, Phase: ActPhase.Held };
        scene.Glide(wall, scene.At(shoulder.WorldPos), 40);
        scene.Run(30);
        screen.Release();
        scene.Run(150);
        Check($"onto: {hand.Setup.Name} dragged from the wall over to {shoulder.Setup.Name} goes onto her ({on}), back onto the wall ({again}), and stays on her when let go of there ({(kept.Count > 0 ? ActInput.KeptWords(kept[0]) : "nothing")})",
            on && again && kept.Count == 1 && kept[0].World == null && hand.Act is { World: null, Phase: ActPhase.Held });
        Alt(false);
    }

    /// <summary> Seen from behind her: where a dragged hand goes with the mouse over places on her back that it would reach, but that are on the far side of her. Never there: asked for that it lets go of
    /// what it is on. It goes to the nearest place it does go to, or stays. </summary>
    private static void HandOverFarSide(string fonts)
    {
        const BindingFlags Own = BindingFlags.NonPublic | BindingFlags.Instance;
        using var scene = new MouseScene(fonts, apart: 0.4f, look: new Vector3(0f, 0.92f, 0.3f), view: new Vector3(-0.25f, -0.15f, -1f)) { KeepOn = false };
        var (acts, mira) = (scene.Game.Plugin.Acts, scene.Mira.Member.Runtime);
        scene.Game.Config.TouchWith = Configuration.TouchHands;
        Alt(true);
        scene.Run(3);
        var (probe, within) = (typeof(ActInput).GetMethod("Probe", Own)!, typeof(ActInput).GetMethod("Within", Own)!);
        var (over, far, goes) = (0, 0, 0);
        var said = string.Empty;
        foreach (var hand in scene.Aria.Member.Runtime.Hands)
        foreach (var spot in mira.Spots.Where(s => s.Found && !s.IsShaft && LinkEngine.SkinGets(hand, mira, s, s.WorldPos) && LinkEngine.FarSideFor(hand, mira, s, s.WorldPos)).ToList())
        {
            if (scene.Project(spot.WorldPos) is not { } at)
                continue;

            scene.Screen.MoveMouse(at);
            scene.Run(3);
            var hit = probe.Invoke(acts, [true, at, null])!;
            T Of<T>(string name) => (T)hit.GetType().GetField(name)!.GetValue(hit)!;
            if (!Of<bool>("Found") || !LinkEngine.FarSideFor(hand, mira, Of<SpotState>("Spot"), Of<Vector3>("World")))
                continue;

            over++;
            object[] asked = [hand, hit];
            var takes = (bool)within.Invoke(acts, asked)!;
            hit = asked[1];
            goes += takes ? 1 : 0;
            if (takes && LinkEngine.FarSideFor(hand, mira, Of<SpotState>("Spot"), Of<Vector3>("World")))
                (far, said) = (far + 1, $" ({hand.Setup.Name} to {Of<SpotState>("Spot").Setup.Name})");
        }

        // And on her already, dragged along her onto her back: it is never said to be there.
        var (drags, told, toldAt) = (0, 0, string.Empty);
        foreach (var spot in mira.Spots.Where(s => s.Found && !s.IsShaft && scene.Aria.Member.Runtime.Hands.Any(h => LinkEngine.SkinGets(h, mira, s, s.WorldPos) && !LinkEngine.FarSideFor(h, mira, s, s.WorldPos))).ToList())
        {
            if (scene.Project(spot.WorldPos) is not { } start || start.X < 20f || start.Y < 20f || start.X > scene.Size.X - 20f || start.Y > scene.Size.Y - 20f)
                continue;

            scene.Screen.MoveMouse(start);
            scene.Run(3);
            scene.Screen.Press(start);
            scene.Run(40);
            if (ActsField(acts, "press") is { } press && press.GetType().GetField("Holding")!.GetValue(press) is true)
            {
                drags++;
                foreach (var goal in new[] { "Back, left side", "Back, right side" })
                {
                    scene.Glide(ImGui.GetIO().MousePos, scene.At(scene.Place(goal).WorldPos), 25, () =>
                    {
                        if (ActsField(acts, "press") is not { } now || now.GetType().GetField("HoldSpot")!.GetValue(now) is not SpotState on || now.GetType().GetField("Hands")!.GetValue(now) is not System.Collections.IList { Count: 1 } hands)
                            return;

                        var right = (bool)hands[0]!.GetType().GetProperty("Right")!.GetValue(hands[0])!;
                        if (LinkEngine.FarSideFor(scene.Aria.Member.Runtime.Hands.First(h => h.IsRight == right), mira, on, on.WorldPos))
                            (told, toldAt) = (told + 1, $" ({on.Setup.Name})");
                    });
                }
            }

            scene.Screen.Release();
            scene.Run(20);
            foreach (var one in acts.Kept.ToList())
                acts.Lift(one);
            scene.Run(60);
        }

        Check($"onto: a hand on her that is dragged on over her back ({drags} from) is never said to be on the far side of her ({told} frames{toldAt})", drags > 0 && told == 0);
        Check($"onto: with the mouse over {over} places on the far side of her that a hand would reach, a dragged hand is sent to none of them ({far}){said}, but to the nearest it goes to ({goes}) or nowhere", over >= 4 && far == 0);
        Alt(false);
    }

    /// <summary> At a few distances, the mouse over every place that shows: where no limb gets to it but one does near it, that is what the pad and the press are for. </summary>
    private static void NearestSpot(string fonts)
    {
        var hitField = typeof(ActInput).GetField("overPat", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var (moved, wrong, pressed, held, furthest) = (0, 0, 0, 0, 0f);
        var said = string.Empty;
        foreach (var apart in new[] { 0.7f, 0.85f, 1f })
        {
            using var scene = new MouseScene(fonts, legs: true, apart: apart, look: new Vector3(0.05f, 0.95f, apart), view: new Vector3(-0.3f, -0.05f, 1f));
            var (game, screen, acts) = (scene.Game, scene.Screen, scene.Game.Plugin.Acts);
            var (aria, mira) = (scene.Aria.Member.Runtime, scene.Mira.Member.Runtime);
            game.Config.TouchWith = Configuration.TouchAuto;
            var tried = false;
            foreach (var spot in mira.Spots.Where(s => s.Found && !s.IsShaft).ToList())
            {
                if (scene.Project(spot.WorldPos) is not { } at || at.X < 30f || at.Y < 30f || at.X > scene.Size.X - 30f || at.Y > scene.Size.Y - 30f)
                    continue;

                screen.MoveMouse(at);
                scene.Run(2);
                var hit = hitField.GetValue(acts)!;
                T Of<T>(string name) => (T)hit.GetType().GetField(name)!.GetValue(hit)!;
                if (!Of<bool>("Found") || !Of<bool>("InReach"))
                    continue;

                var (world, place) = (Of<Vector3>("World"), Of<SpotState>("Spot"));
                var gets = aria.Limbs.Any(l => l.Found && (l.Foot ? l.HasPalm : l.Standard) && LinkEngine.SkinGets(l, mira, place, world));
                var away = Vector3.Distance(world, spot.WorldPos);
                wrong += gets ? 0 : 1;
                if (!gets)
                    said = $"{spot.Setup.Name} at {apart}";
                if (away < 0.08f)
                    continue;

                (moved, furthest) = (moved + 1, MathF.Max(furthest, away));
                if (tried)
                    continue;

                // One press for each distance: it holds there.
                (tried, pressed) = (true, pressed + 1);
                screen.Press(at);
                scene.Run(70);
                var holds = aria.Limbs.Any(l => l.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } act && ReferenceEquals(act.Target, mira) && l.Gap < 0.04f);
                held += holds ? 1 : 0;
                if (!holds)
                    said += $" [pressed {spot.Setup.Name} at {apart}: {string.Join("; ", aria.Limbs.Where(l => l.Act != null || l.Refused != null).Select(l => $"{l.Setup.Name} {l.Act?.Phase} {l.Act?.Spot.Setup.Name} gap {l.Gap * 100f:F1} refused {l.Refused} ended {l.Ended}"))}]";
                screen.Release();
                scene.Run(120);
            }
        }

        Check($"onto: over a place that no limb gets to, the pad goes to the nearest one does, up to {furthest * 100f:F0} cm off ({moved} times), always within reach ({wrong} not), and a press holds there ({held} of {pressed}){said}",
            moved >= 3 && wrong == 0 && furthest <= LinkEngine.SkinNearerMost + 0.03f && pressed >= 2 && held == pressed);
    }
}
