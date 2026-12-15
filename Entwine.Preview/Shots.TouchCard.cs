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

/// <summary> The Touch card's five rows in both looks and at both sizes, in the states its buttons and switches can be in. </summary>
internal static partial class Shots
{
    private static readonly (string Name, Palette Look)[] TouchLooks = [("everyday", Palette.Entwine), ("intimate", Palette.Intimate)];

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

        // The user's right foot holding Juno's shoulder, as the card is drawn: what the row should begin with, or empty without a foot.
        static string FootOnJuno(FakeGame game)
        {
            var aria = game.Bodies.First(b => b.Name == "Aria Vale").Member.Runtime;
            var juno = game.Bodies.First(b => b.Name == Juno).Member.Runtime;
            var foot = aria.Feet.FirstOrDefault(f => f.IsRight);
            var spot = juno.Spots.FirstOrDefault(s => s.Found && s.Setup.Enabled);
            if (foot == null || spot == null)
                return string.Empty;

            foot.Act = new ActRun { Kind = ActKind.Hold, Target = juno, Spot = spot };
            return $"{foot.Setup.Name} on {juno.Label}'s {spot.Setup.Name.ToLowerInvariant()}";
        }

        static void LeftShoulder(CharacterSetup mine) => (mine.Hands![0].PinTo, mine.Hands[0].PinSpot) = (Juno, "Left shoulder");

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

        Mine("hands-off", TouchScene(m => m.Hands!.ForEach(h => h.Enabled = false)));
        Mine("one-hand-off", TouchScene(m => m.Hands![0].Enabled = false));

        var selfOn = TouchScene();
        selfOn.Config.ActsOnSelf = true;
        Mine("self-on", selfOn);
        var feetOn = TouchScene();
        (feetOn.Config.TouchWith, feetOn.Config.AdultContent) = (Configuration.TouchFeet, true);
        Mine("feet-on", feetOn);
        var feetNoActs = TouchScene();
        (feetNoActs.Config.TouchWith, feetNoActs.Config.ActsEnabled) = (Configuration.TouchFeet, false);
        Mine("feet-acts-off", feetNoActs);
        var footActs = TouchScene();
        footActs.Config.TouchWith = Configuration.TouchFeet;
        var footActing = FootOnJuno(footActs);
        Mine("foot-acts", footActs);
        var autoOn = TouchScene();
        autoOn.Config.TouchWith = Configuration.TouchAuto;
        Mine("auto-on", autoOn);
        var selfBare = TouchScene(m => m.Spots = []);
        selfBare.Config.ActsOnSelf = true;
        Mine("self-no-places", selfBare);

        var lit = TouchScene();
        lit.Plugin.Acts.KeepOn = true;
        var litParts = typeof(MainWindow).GetField("parts", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Mine("keepon-adjust", lit, 640f))!;
        var touchAdjust = typeof(PartsEditor).GetField("touchAdjust", BindingFlags.NonPublic | BindingFlags.Instance)!;
        touchAdjust.SetValue(litParts, Enum.Parse(Nullable.GetUnderlyingType(touchAdjust.FieldType)!, "Holding"));

        var others = TouchScene();
        others.Config.DebugSetups = true;
        others.Config.SetPrefersOwn(Juno, true);
        var theirs = others.Config.SetupFor(Juno);
        (theirs.Hands![0].PinTo, theirs.Hands[0].PinSpot) = ("Aria Vale", "Left shoulder");
        others.Assign();
        others.Play(30);
        states.Add(("others", others, Editing(others.Plugin, Juno, MainWindow.Tab.Touch), new Vector2(470, 1150)));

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

        var (_, _, plain, plainSize) = states.First(s => s.Name == "none");
        hoverNext = new Vector2(402, 249);
        Shoot("touchcard-everyday-100-keepon-tip", plain, plainSize);
        hoverNext = new Vector2(402, 317);
        Shoot("touchcard-everyday-100-place-tip", plain, plainSize);
        var (_, _, feetWindow, feetSize) = states.First(s => s.Name == "feet-on");
        hoverNext = new Vector2(345, 283);
        Shoot("touchcard-everyday-100-limb-tip", feetWindow, feetSize);

        var seen = new Dictionary<string, List<PartsEditor.TouchRowSeen>>();
        var notices = new Dictionary<string, string?>();
        var feetChips = new Dictionary<string, bool?>();
        var known = TouchRowNames.Append(PartsEditor.SelfRowLabel).Append(PartsEditor.LimbRowLabel).Append(PartsEditor.RealSkinRowLabel).ToHashSet();
        foreach (var (scaleName, scale) in new[] { ("100", 1f), ("150", 1.5f) })
        {
            foreach (var (name, _, window, size) in states)
            {
                var rows = TouchRows(window, size * scale, scale);
                seen[$"{name} {scaleName}"] = rows.ToList();
                notices[$"{name} {scaleName}"] = PartsEditor.TouchNoticeSeen;
                feetChips[$"{name} {scaleName}"] = PartsEditor.FeetChipSeen;
                var limbAt = rows.FindIndex(r => r.Label == PartsEditor.LimbRowLabel);
                var limb = limbAt < 0 ? null : rows[limbAt];
                rows.RemoveAll(r => r.Label == PartsEditor.LimbRowLabel);
                if (name == "others")
                    continue;

                var switchRight = rows.Count > 0 ? rows[0].SwitchX + 36f * scale : float.NaN;
                Check($"{name} at {scaleName} %: Touch with is right under Pet and hold, with no small button and no switch, its right edge where the switches end ({(limb == null ? "not drawn" : $"{limb.RightX:F0} vs {switchRight:F0}")})",
                    limb != null && limbAt == 1 && float.IsNaN(limb.ButtonX) && float.IsNaN(limb.SwitchX) && MathF.Abs(limb.RightX - switchRight) < 0.5f);
                Check($"{name} at {scaleName} %: no rows but the hands' own, Touch myself, Real skin and Touch with: no card of feet ({string.Join(", ", rows.Select(r => r.Label))})",
                    rows.All(r => known.Contains(r.Label)));
                var shows = name.StartsWith("feet") || name == "foot-acts" ? "Feet" : name == "auto-on" ? "Auto" : "Hands";
                Check($"{name} at {scaleName} %: Touch with shows {shows}, greyed only while Pet and hold is off ({limb?.Choice}, {(limb?.Greyed == true ? "greyed" : "not greyed")})",
                    limb != null && limb.Choice == shows && limb.Greyed == name is "acts-off" or "feet-acts-off");
                var hands = rows.Where(r => r.Label != PartsEditor.SelfRowLabel && r.Label != PartsEditor.RealSkinRowLabel).ToList();
                var all = TouchRowNames.All(row => hands.Exists(r => r.Label == row));
                var buttons = hands.Select(r => r.ButtonX).ToArray();
                var switches = rows.Select(r => r.SwitchX).ToArray();
                Check($"{name} at {scaleName} %: the five rows, each with a small button and a switch ({string.Join(", ", rows.Select(r => $"{r.Label} {r.ButtonX:F0}/{r.SwitchX:F0}"))})",
                    all && hands.Count == 5 && buttons.All(float.IsFinite) && switches.All(float.IsFinite));
                Check($"{name} at {scaleName} %: the small buttons in one column, and the switches in another, Touch myself's and Real skin's too",
                    buttons.Max() - buttons.Min() < 0.5f && switches.Max() - switches.Min() < 0.5f && switches[0] > buttons[0]);
                var self = rows.FindIndex(r => r.Label == PartsEditor.SelfRowLabel);
                var realSkin = rows.FindIndex(r => r.Label == PartsEditor.RealSkinRowLabel);
                Check(name == "acts-off"
                        ? $"{name} at {scaleName} %: with Pet and hold off there is no Touch myself and no Real skin"
                        : $"{name} at {scaleName} %: Touch myself is right under Pet and hold, then Real skin, each with a switch and no small button",
                    name is "acts-off" or "feet-acts-off" ? self < 0 && realSkin < 0
                        : self == 1 && realSkin == 2 && rows[0].Label == "Pet and hold" && rows.Count == 7 && float.IsNaN(rows[self].ButtonX) && float.IsNaN(rows[realSkin].ButtonX));
            }
        }

        Check($"hands as they come, and Pet and hold says what a click does ({Describe(seen["none 100"], "Pet and hold")})",
            new Configuration().TouchWith == Configuration.TouchHands && seen["none 100"].Find(r => r.Label == "Pet and hold") is { Status: "hold Alt, click someone" });
        Check($"with feet, Pet and hold says a click is with a foot ({Describe(seen["feet-on 100"], "Pet and hold")})",
            seen["feet-on 100"].Find(r => r.Label == "Pet and hold") is { Status: "hold Alt, click with a foot" });
        Check($"while a foot holds, Pet and hold says which foot is where ({footActing}; {Describe(seen["foot-acts 100"], "Pet and hold")})",
            footActing.Length > 0 && seen["foot-acts 100"].Find(r => r.Label == "Pet and hold") is { } footRow && footRow.Status.TrimEnd('.') is { Length: > 14 } shownFoot && footActing.StartsWith(shownFoot, StringComparison.Ordinal) && shownFoot.StartsWith("Right foot on ", StringComparison.Ordinal));
        Check("another character's card has no Touch with, and both have the switch for feet among the places, on as it comes",
            !seen["others 100"].Exists(r => r.Label == PartsEditor.LimbRowLabel) && feetChips["others 100"] == true && feetChips["none 100"] == true && new CharacterSetup().FeetToo);

        var flip = TouchScene();
        var flipWindow = new MainWindow(flip.Plugin);
        flipWindow.Show(MainWindow.Tab.Touch);
        TouchRows(flipWindow, new Vector2(470, 560), 1f);
        flip.Config.TouchWith = Configuration.TouchFeet;
        Check("the switch follows the setting when it is flipped elsewhere (by key, command or mouse)",
            TouchRows(flipWindow, new Vector2(470, 560), 1f).Find(r => r.Label == PartsEditor.LimbRowLabel) is { Choice: "Feet" });
        Check($"with Auto, the switch shows Auto and Pet and hold says click someone ({Describe(seen["auto-on 100"], "Pet and hold")})",
            seen["auto-on 100"].Find(r => r.Label == PartsEditor.LimbRowLabel) is { Choice: "Auto", Greyed: false }
            && seen["auto-on 100"].Find(r => r.Label == "Pet and hold") is { Status: "hold Alt, click someone" });
        var old = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>("{\"TouchWithFeet\": true}")!;
        var autoKept = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(Newtonsoft.Json.JsonConvert.SerializeObject(new Configuration { TouchWith = Configuration.TouchAuto }))!;
        Check("settings from before Auto with feet chosen come up as Feet, and Auto is saved and read back as Auto",
            old.TouchWith == Configuration.TouchFeet && autoKept.TouchWith == Configuration.TouchAuto
            && !Newtonsoft.Json.JsonConvert.SerializeObject(new Configuration()).Contains("TouchWithFeet"));

        PartsEditor.TouchRowSeen Row(string state, string label) => seen[state].Find(r => r.Label == label) ?? new PartsEditor.TouchRowSeen();

        Check($"with both hands off, the card says so above its rows, at both sizes (\"{notices["hands-off 100"]}\")",
            notices["hands-off 100"] == "Your hands are off: none of this happens." && notices["hands-off 150"] == notices["hands-off 100"]);
        Check($"with one hand off, it names that hand (\"{notices["one-hand-off 100"]}\"), and with both on it says nothing",
            notices["one-hand-off 100"] is { } one && one.StartsWith("Your ") && one.EndsWith(" hand is off.") && notices["none 100"] == null && notices["resting 100"] == null);

        Check("Keep on is lit while it is on, and can be pressed", Row("keepon 100", "Pet and hold") is { Lit: true, Pressable: true });
        Check("Keep on is not lit while it is off", Row("none 100", "Pet and hold") is { Lit: false, Pressable: true });
        Check("with Pet and hold off, Keep on is not lit and cannot be pressed", Row("acts-off 100", "Pet and hold") is { Lit: false, Pressable: false, On: false });
        Check("Place is lit while placing", Row("placing 100", "Placed hand") is { Lit: true, Pressable: true, Status: "placing" });
        Check("Place is not lit otherwise", Row("none 100", "Placed hand") is { Lit: false, Pressable: true, On: true }
                                            && Row("resting 100", "Placed hand") is { Lit: false, On: true });
        Check("a sliders button is not lit while its setting is closed, and is while it is open",
            Row("none 100", "Holding hands") is { Lit: false } && Row("keepon-adjust 100", "Holding hands") is { Lit: true } && Row("keepon-adjust 100", "Pet and hold") is { Lit: true });

        Check($"Touch myself is off as it comes, and says nothing: its switch says it ({Describe(seen["none 100"], PartsEditor.SelfRowLabel)})",
            Row("none 100", PartsEditor.SelfRowLabel) is { On: false, Status: "" } && !new Configuration().ActsOnSelf);
        Check($"switched on, it says where it works ({Describe(seen["self-on 100"], PartsEditor.SelfRowLabel)})",
            Row("self-on 100", PartsEditor.SelfRowLabel) is { On: true, Status: "where your hands reach" });
        Check($"switched on without a place of one's own, it says so ({Describe(seen["self-no-places 100"], PartsEditor.SelfRowLabel)})",
            Row("self-no-places 100", PartsEditor.SelfRowLabel) is { On: true, Status: "no places yet" });
        Check($"Real skin is on as it comes, and says what it does ({Describe(seen["none 100"], PartsEditor.RealSkinRowLabel)})",
            Row("none 100", PartsEditor.RealSkinRowLabel) is { On: true, Status: "hands keep to the skin" } && new Configuration().TouchRealSkin);

        var mineOff = placedOff.Config.SetupFor("Aria Vale");
        var ariaOff = placedOff.Bodies.First(b => b.Name == "Aria Vale").Member.Runtime;
        var ariaOn = states.First(s => s.Name == "resting").Game.Bodies.First(b => b.Name == "Aria Vale").Member.Runtime;
        Check($"on: the placed hand rests on her shoulder ({ariaOn.Hands[0].Use} {ariaOn.Hands[0].Spot?.Setup.Name ?? "nothing"})",
            ariaOn.Hands[0] is { Use: HandUse.Placed, Spot.Setup.Name: "Left shoulder" });
        Check($"off: no hand rests where it was put ({string.Join(", ", ariaOff.Hands.Select(h => $"{h.Setup.Name} {h.Use}"))})",
            ariaOff.Hands.TrueForAll(h => h.Use != HandUse.Placed && h.PinOwner == null));
        Check("off: where the hand was put stays saved", mineOff.Hands![0] is { PinTo: Juno, PinSpot: "Left shoulder" });
        Check("off: the row says nothing (its switch says it), its switch is off, and Place cannot be pressed", Row("placed-off 100", "Placed hand") is { Status: "", On: false, Pressable: false, Lit: false });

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

        mineOff.PlacedHands = true;
        placedOff.Play(240);
        Check($"switched on again, the hand goes back where it was put ({ariaOff.Hands[0].Use} {ariaOff.Hands[0].Spot?.Setup.Name ?? "nothing"})",
            ariaOff.Hands[0] is { Use: HandUse.Placed, Spot.Setup.Name: "Left shoulder" });
        mineOff.PlacedHands = false;
        placedOff.Play(120);
        Check($"switched off while it rests there, the hand comes away ({ariaOff.Hands[0].Use} {ariaOff.Hands[0].Weight:F2})",
            ariaOff.Hands[0].Use != HandUse.Placed && ariaOff.Hands[0].PinOwner == null && mineOff.Hands[0].PinTo == Juno);

        var stopping = states.First(s => s.Name == "placing");
        stopping.Game.Config.SetupFor("Aria Vale").PlacedHands = false;
        TouchRows(stopping.Window, stopping.Size, 1f);
        Check("switched off while placing, placing stops", !stopping.Game.Plugin.Placer.Active);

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
