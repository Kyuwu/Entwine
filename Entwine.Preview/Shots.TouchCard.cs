using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary>
/// The Touch card's five rows in both looks and at both sizes, in the states its buttons and switches can be in:
/// nothing placed, placing, a hand resting where it was put, a hand waiting, Keep on on, Pet and hold off, placed
/// hands off, Touch myself on (with and without places of one's own), and another character's card. And what the
/// switch for placed hands does: off, nothing rests where it was put, nothing of it goes to pairs, the row says off,
/// and the places stay saved.
/// </summary>
internal static partial class Shots
{
    private static readonly (string Name, Palette Look)[] TouchLooks = [("everyday", Palette.Entwine), ("intimate", Palette.Intimate)];

    // The Touch card's rows, in their order.
    private static readonly string[] TouchRowNames = ["Pet and hold", "Placed hand", "Hug", "Holding hands", "Reaching out"];

    /// <summary> Returns how many of the checks failed. </summary>
    private static int TouchCardShots()
    {
        var passed = 0;
        var failed = 0;
        void Check(string name, bool ok)
        {
            if (ok)
            {
                passed++;
                return;
            }

            failed++;
            Console.WriteLine($"FAIL  touch card: {name}");
        }

        static void LeftShoulder(CharacterSetup mine) => (mine.Hands![0].PinTo, mine.Hands[0].PinSpot) = (Juno, "Left shoulder");

        // Every state once, each in a scene of its own.
        var states = new List<(string Name, FakeGame Game, Window Window, Vector2 Size)>();
        MainWindow Mine(string name, FakeGame game, float height = 560f)
        {
            var main = new MainWindow(game.Plugin);
            main.Show(MainWindow.Tab.Touch);
            states.Add((name, game, main, new Vector2(470, height)));
            return main;
        }

        Mine("none", TouchScene());
        var placing = TouchScene();
        placing.Plugin.Placer.Toggle();
        Mine("placing", placing, 640f);
        Mine("resting", TouchScene(LeftShoulder));

        // Put on her waist, which she does not offer.
        Mine("waiting", TouchScene(m => (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Juno, "Left side of the waist"), juno: t => PartTemplates.Set(t, PartTemplates.Waist, false)));
        var keepOn = TouchScene();
        keepOn.Plugin.Acts.KeepOn = true;
        Mine("keepon", keepOn);
        var actsOff = TouchScene();
        actsOff.Config.ActsEnabled = false;
        Mine("acts-off", actsOff);
        var placedOff = TouchScene(m =>
        {
            LeftShoulder(m);
            m.PlacedHands = false;
        });
        Mine("placed-off", placedOff);

        // Touch myself on, with the places a setup comes with, and with none at all (as from before there were places).
        var selfOn = TouchScene();
        selfOn.Config.ActsOnSelf = true;
        Mine("self-on", selfOn);
        var selfBare = TouchScene(m => m.Spots = []);
        selfBare.Config.ActsOnSelf = true;
        Mine("self-no-places", selfBare);

        // Keep on on, and the sliders of holding hands open: the two ways a small button is lit, side by side.
        var lit = TouchScene();
        lit.Plugin.Acts.KeepOn = true;
        var litParts = typeof(MainWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Mine("keepon-adjust", lit, 640f))!;
        var touchAdjust = typeof(PartsEditor).GetField("touchAdjust", BindingFlags.NonPublic | BindingFlags.Instance)!;
        touchAdjust.SetValue(litParts, Enum.Parse(Nullable.GetUnderlyingType(touchAdjust.FieldType)!, "Holding"));

        // Another character's cards, set up by hand on the Other characters page, with a hand of theirs placed.
        var others = TouchScene();
        others.Config.DebugSetups = true;
        others.Config.SetPrefersOwn(Juno, true);
        var theirs = others.Config.SetupFor(Juno);
        (theirs.Hands![0].PinTo, theirs.Hands[0].PinSpot) = ("Aria Vale", "Left shoulder");
        others.Assign();
        others.Play(30);
        var settings = new SettingsWindow(others.Plugin);
        SetPage(settings, SettingsWindow.Page.Others, Juno);
        states.Add(("others", others, settings, new Vector2(660, 1150)));

        foreach (var (lookName, look) in TouchLooks)
        {
            Theme.Snap(look);
            foreach (var (scaleName, scale) in new[] { ("100", 1f), ("150", 1.5f) })
            {
                foreach (var (name, _, window, size) in states)
                    Shoot($"touchcard-{lookName}-{scaleName}-{name}", window, size * scale, scale);
            }
        }

        Theme.Snap(Palette.Entwine);

        // What Keep on and Place say under the mouse.
        var (_, _, plain, plainSize) = states.First(s => s.Name == "none");
        hoverNext = new Vector2(402, 249);
        Shoot("touchcard-everyday-100-keepon-tip", plain, plainSize);
        hoverNext = new Vector2(402, 317);
        Shoot("touchcard-everyday-100-place-tip", plain, plainSize);

        // ---- the rows line up ----

        var seen = new Dictionary<string, List<PartsEditor.TouchRowSeen>>();
        foreach (var (scaleName, scale) in new[] { ("100", 1f), ("150", 1.5f) })
        {
            foreach (var (name, _, window, size) in states)
            {
                var rows = TouchRows(window, size * scale, scale);
                seen[$"{name} {scaleName}"] = rows;
                if (name == "others")
                    continue;

                // The five rows of the order, and Touch myself under Pet and hold while that is on: a switch, no small button.
                var hands = rows.Where(r => r.Label != PartsEditor.SelfRowLabel).ToList();
                var all = TouchRowNames.All(row => hands.Exists(r => r.Label == row));
                var buttons = hands.Select(r => r.ButtonX).ToArray();
                var switches = rows.Select(r => r.SwitchX).ToArray();
                Check($"{name} at {scaleName} %: the five rows, each with a small button and a switch ({string.Join(", ", rows.Select(r => $"{r.Label} {r.ButtonX:F0}/{r.SwitchX:F0}"))})",
                    all && hands.Count == 5 && buttons.All(float.IsFinite) && switches.All(float.IsFinite));
                Check($"{name} at {scaleName} %: the small buttons in one column, and the switches in another, Touch myself's too",
                    buttons.Max() - buttons.Min() < 0.5f && switches.Max() - switches.Min() < 0.5f && switches[0] > buttons[0]);
                var self = rows.FindIndex(r => r.Label == PartsEditor.SelfRowLabel);
                Check(name == "acts-off"
                        ? $"{name} at {scaleName} %: with Pet and hold off there is no Touch myself"
                        : $"{name} at {scaleName} %: Touch myself is right under Pet and hold, with a switch and no small button",
                    name == "acts-off" ? self < 0 : self == 1 && rows[0].Label == "Pet and hold" && rows.Count == 6 && float.IsNaN(rows[self].ButtonX));
            }
        }

        PartsEditor.TouchRowSeen Row(string state, string label) => seen[state].Find(r => r.Label == label) ?? new PartsEditor.TouchRowSeen();

        // ---- lit while on ----

        Check("Keep on is lit while it is on, and can be pressed", Row("keepon 100", "Pet and hold") is { Lit: true, Pressable: true });
        Check("Keep on is not lit while it is off", Row("none 100", "Pet and hold") is { Lit: false, Pressable: true });
        Check("with Pet and hold off, Keep on is not lit and cannot be pressed", Row("acts-off 100", "Pet and hold") is { Lit: false, Pressable: false, On: false });
        Check("Place is lit while placing", Row("placing 100", "Placed hand") is { Lit: true, Pressable: true, Status: "placing" });
        Check("Place is not lit otherwise", Row("none 100", "Placed hand") is { Lit: false, Pressable: true, On: true }
                                            && Row("resting 100", "Placed hand") is { Lit: false, On: true });
        Check("a sliders button is not lit while its setting is closed, and is while it is open",
            Row("none 100", "Holding hands") is { Lit: false } && Row("keepon-adjust 100", "Holding hands") is { Lit: true } && Row("keepon-adjust 100", "Pet and hold") is { Lit: true });

        // ---- touching oneself ----

        Check($"Touch myself is off as it comes, and says nothing: its switch says it ({Describe(seen["none 100"], PartsEditor.SelfRowLabel)})",
            Row("none 100", PartsEditor.SelfRowLabel) is { On: false, Status: "" } && !new Configuration().ActsOnSelf);
        Check($"switched on, it says where it works ({Describe(seen["self-on 100"], PartsEditor.SelfRowLabel)})",
            Row("self-on 100", PartsEditor.SelfRowLabel) is { On: true, Status: "where your hands reach" });
        Check($"switched on without a place of one's own, it says so ({Describe(seen["self-no-places 100"], PartsEditor.SelfRowLabel)})",
            Row("self-no-places 100", PartsEditor.SelfRowLabel) is { On: true, Status: "no places yet" });

        // ---- placed hands switched off ----

        var mineOff = placedOff.Config.SetupFor("Aria Vale");
        var ariaOff = placedOff.Bodies.First(b => b.Name == "Aria Vale").Member.Runtime;
        var ariaOn = states.First(s => s.Name == "resting").Game.Bodies.First(b => b.Name == "Aria Vale").Member.Runtime;
        Check($"on: the placed hand rests on her shoulder ({ariaOn.Hands[0].Use} {ariaOn.Hands[0].Spot?.Setup.Name ?? "nothing"})",
            ariaOn.Hands[0] is { Use: HandUse.Placed, Spot.Setup.Name: "Left shoulder" });
        Check($"off: no hand rests where it was put ({string.Join(", ", ariaOff.Hands.Select(h => $"{h.Setup.Name} {h.Use}"))})",
            ariaOff.Hands.TrueForAll(h => h.Use != HandUse.Placed && h.PinOwner == null));
        Check("off: where the hand was put stays saved", mineOff.Hands![0] is { PinTo: Juno, PinSpot: "Left shoulder" });
        Check("off: the row says nothing (its switch says it), its switch is off, and Place cannot be pressed", Row("placed-off 100", "Placed hand") is { Status: "", On: false, Pressable: false, Lit: false });

        // What goes to pairs: no hand says where it was put, and the code is the one the same setup gives with the hand
        // lifted and the switch on.
        var sent = placedOff.Deformer.LocalCodeForLinks();
        var hand = mineOff.Hands[0];
        (mineOff.PlacedHands, hand.PinTo, hand.PinSpot) = (true, string.Empty, string.Empty);
        var liftedCode = placedOff.Deformer.LocalCodeForLinks();
        (mineOff.PlacedHands, hand.PinTo, hand.PinSpot) = (false, Juno, "Left shoulder");
        Check("off: nothing of the placed hand goes to pairs",
            ShareCode.TryDecode(sent, out var gone, out _) && gone.Hands!.TrueForAll(h => h.PinTo.Length == 0 && h.PinSpot.Length == 0) && sent == liftedCode);
        Check("on: the placed hand goes to pairs as before",
            ShareCode.TryDecode(states.First(s => s.Name == "resting").Game.Deformer.LocalCodeForLinks(), out var kept, out _) && kept.Hands![0] is { PinTo: Juno, PinSpot: "Left shoulder" });
        Check("on, as it comes, the switch is not in the code at all, so it is the code from before the switch; copied by hand while off, it is",
            !CodeText(liftedCode).Contains(nameof(CharacterSetup.PlacedHands), StringComparison.Ordinal)
            && CodeText(ShareCode.Encode(mineOff)).Contains($"\"{nameof(CharacterSetup.PlacedHands)}\":false", StringComparison.Ordinal));
        Check("a code without the switch reads as on; one copied while off reads as off",
            ShareCode.TryDecode(liftedCode, out var older, out _) && older.PlacedHands
            && ShareCode.TryDecode(ShareCode.Encode(mineOff), out var copied, out _) && !copied.PlacedHands && copied.Hands![0].PinTo == Juno);

        // Switched on again: the hand goes back to her shoulder. And off once more while it rests there: it comes away.
        mineOff.PlacedHands = true;
        placedOff.Play(240);
        Check($"switched on again, the hand goes back where it was put ({ariaOff.Hands[0].Use} {ariaOff.Hands[0].Spot?.Setup.Name ?? "nothing"})",
            ariaOff.Hands[0] is { Use: HandUse.Placed, Spot.Setup.Name: "Left shoulder" });
        mineOff.PlacedHands = false;
        placedOff.Play(120);
        Check($"switched off while it rests there, the hand comes away ({ariaOff.Hands[0].Use} {ariaOff.Hands[0].Weight:F2})",
            ariaOff.Hands[0].Use != HandUse.Placed && ariaOff.Hands[0].PinOwner == null && mineOff.Hands[0].PinTo == Juno);

        // Switched off while placing: placing stops.
        var stopping = states.First(s => s.Name == "placing");
        stopping.Game.Config.SetupFor("Aria Vale").PlacedHands = false;
        TouchRows(stopping.Window, stopping.Size, 1f);
        Check("switched off while placing, placing stops", !stopping.Game.Plugin.Placer.Active);

        // ---- another character's card ----

        var other = seen["others 100"];
        Check($"another character's card: Pet and hold has no button and no switch ({Describe(other, "Pet and hold")}), and there is no Touch myself",
            other.Find(r => r.Label == "Pet and hold") is { } acts && float.IsNaN(acts.ButtonX) && float.IsNaN(acts.SwitchX) && !other.Exists(r => r.Label == PartsEditor.SelfRowLabel));
        Check($"another character's card: Placed hand has no Place button, and its switch is with the others ({Describe(other, "Placed hand")})",
            other.Find(r => r.Label == "Placed hand") is { On: true } placed && float.IsNaN(placed.ButtonX)
            && other.Where(r => r.Label != "Pet and hold").Select(r => r.SwitchX).ToArray() is { Length: 4 } columns && columns.Max() - columns.Min() < 0.5f);

        Console.WriteLine($"touch card: {passed} passed, {failed} failed");
        return failed;
    }

    private static string Describe(List<PartsEditor.TouchRowSeen> rows, string label)
        => rows.Find(r => r.Label == label) is { } row ? $"\"{row.Status}\", button {row.ButtonX:F0}, switch {row.SwitchX:F0}" : "not drawn";

    /// <summary> The plain text a code is made of. </summary>
    private static string CodeText(string code)
    {
        using var input = new System.IO.Compression.DeflateStream(new System.IO.MemoryStream(Convert.FromBase64String(code["ENT1:".Length..])), System.IO.Compression.CompressionMode.Decompress);
        using var reader = new System.IO.StreamReader(input);
        return reader.ReadToEnd();
    }

    /// <summary> Draws a window a few frames, as <see cref="Shoot"/> does, and returns the Touch card's rows as the last frame drew them. </summary>
    private static List<PartsEditor.TouchRowSeen> TouchRows(Window window, Vector2 size, float scale)
    {
        var margin = new Vector2(20, 20);
        var screen = new Screen((int)(size.X + margin.X * 2), (int)(size.Y + margin.Y * 2), fonts, scale);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };

        var rows = new List<PartsEditor.TouchRowSeen>();
        try
        {
            for (var frame = 0; frame < 6; frame++)
            {
                if (frame == 5)
                    PartsEditor.TouchRowsSeen = rows;

                screen.Frame(() =>
                {
                    window.PreDraw();
                    ImGui.SetNextWindowPos(margin);
                    ImGui.SetNextWindowSize(size);
                    ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
                    window.Draw();
                    ImGui.End();
                    window.PostDraw();
                });
            }
        }
        finally
        {
            PartsEditor.TouchRowsSeen = null;
        }

        return rows;
    }

    /// <summary> The scene of the Touch card pictures: <see cref="PlacedScene"/> with petting and holding on. </summary>
    private static FakeGame TouchScene(Action<CharacterSetup>? mine = null, Action<CharacterSetup>? juno = null)
    {
        var game = PlacedScene(hugs: false, mine, juno);
        game.Config.ActsEnabled = true;
        game.Play(10);
        return game;
    }
}
