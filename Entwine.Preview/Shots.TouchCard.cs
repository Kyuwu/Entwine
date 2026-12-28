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

/// <summary> The Touch card's tiles in both looks and at both sizes, in the states they can be in. </summary>
internal static partial class Shots
{
    private static readonly (string Name, Palette Look)[] TouchLooks = [("everyday", Palette.Entwine), ("intimate", Palette.Intimate)];

    private static readonly string[] CloseTiles = [PartsEditor.HoldTile, PartsEditor.HugTile, PartsEditor.KissTile, PartsEditor.RestTile, PartsEditor.BehindTile, PartsEditor.SideTile], LimbTiles = ["Hands", "Feet", "Auto"], ClickTiles = [.. PartsEditor.ClickChoices.Select(choice => choice.Name)], FeelTiles = ["Gentle", "Natural", "Firm"];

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

        // The user's right foot holding Juno's shoulder, as the card is drawn: what its first line should begin with, or empty without a foot.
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
        Mine("resting", TouchScene(LeftShoulder));

        Mine("waiting", TouchScene(m => (m.Hands![0].PinTo, m.Hands[0].PinSpot) = (Juno, "Left side of the waist"), juno: t => PartTemplates.Set(t, PartTemplates.Waist, false)));
        var keepOn = TouchScene();
        keepOn.Plugin.Acts.KeepOn = true;
        Mine("keepon", keepOn);

        // Three holds that stay, one of them waiting: chips on a line, each with its cross.
        var keptScene = TouchScene();
        var keptList = (List<ActInput.KeptHold>)typeof(ActInput).GetField("kept", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(keptScene.Plugin.Acts)!;
        keptList.Add(new ActInput.KeptHold { Owner = Juno, Place = "Left shoulder", Right = true, Feet = false, Own = false, On = Vector2.Zero, Running = true });
        keptList.Add(new ActInput.KeptHold { Owner = Juno, Place = "Right hip", Right = false, Feet = false, Own = false, On = Vector2.Zero, Running = false });
        keptList.Add(new ActInput.KeptHold { Owner = "Aria Vale", Place = "Belly", Right = true, Feet = true, Own = true, On = Vector2.Zero, Running = true });
        Mine("kept", keptScene, 800f);

        Mine("hands-off", TouchScene(m => m.Hands!.ForEach(h => h.Enabled = false)));
        Mine("one-hand-off", TouchScene(m => m.Hands![0].Enabled = false));

        var selfOn = TouchScene();
        selfOn.Config.ActsOnSelf = true;
        Mine("self-on", selfOn);
        var feetOn = TouchScene();
        (feetOn.Config.TouchWith, feetOn.Config.AdultContent) = (Configuration.TouchFeet, true);
        Mine("feet-on", feetOn);
        var footActs = TouchScene();
        footActs.Config.TouchWith = Configuration.TouchFeet;
        var footActing = FootOnJuno(footActs);
        Mine("foot-acts", footActs);
        var autoOn = TouchScene();
        autoOn.Config.TouchWith = Configuration.TouchAuto;
        Mine("auto-on", autoOn);

        // Teasing lit; and adult content on for a body kept out of it: nothing for adults on its card.
        var tease = TouchScene(m => m.Bend = BendPose.Teasing);
        tease.Config.AdultContent = true;
        Mine("tease-on", tease, 760f);
        var small = TouchScene();
        small.Config.AdultContent = true;
        small.Bodies.First(b => b.Name == "Aria Vale").Member.Runtime.NoAdult = true;
        Mine("small", small);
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

        // A companion's card, with adult content on so every tile shows: the user's own tiles, and with Keep mouse on the mouse has its hands.
        var companion = CompanionTouchScene();
        states.Add(("companion", companion, Editing(companion.Plugin, Nova, MainWindow.Tab.Touch), CompanionCardSize));
        var playing = CompanionTouchScene();
        playing.Plugin.Acts.PlayWith(Nova);
        states.Add(("companion-playing", playing, Editing(playing.Plugin, Nova, MainWindow.Tab.Touch), CompanionCardSize));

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

        var seen = new Dictionary<string, TouchSeen>();
        foreach (var (scaleName, scale) in new[] { ("100", 1f), ("150", 1.5f) })
        {
            foreach (var (name, _, window, size) in states)
                seen[$"{name} {scaleName}"] = SeeCard(window, size * scale, scale);
        }

        Check("Keeps going, which is about a penis, is on the card with adult content on and not without it",
            seen["feet-on 100"].Tiles.Any(tile => tile.Name == PartsEditor.KeepsTile) && !seen["none 100"].Tiles.Any(tile => tile.Name == PartsEditor.KeepsTile));

        var (_, _, plain, plainSize) = states.First(s => s.Name == "none");
        foreach (var (tile, file) in new[] { (PartsEditor.KeepOnLabel, "keepon-tip"), (PartsEditor.StayTile, "place-tip"), ("Feet", "limb-tip") })
        {
            hoverNext = seen["none 100"].Middle(tile);
            Shoot($"touchcard-everyday-100-{file}", plain, plainSize);
        }

        foreach (var (where, card) in seen)
        {
            var names = card.Tiles.Select(tile => tile.Name).ToArray();
            // Keeps going and Teasing are for adults: there only with adult content on, and never on a body kept out of it.
            // A companion's card has the user's own tiles, its body touching itself where the user's touches themself.
            var game = states.First(state => where.StartsWith(state.Name + " ", StringComparison.Ordinal)).Game;
            var ofCompanion = where.StartsWith("companion", StringComparison.Ordinal);
            var adult = game.Config.AdultContent && !game.Bodies.First(b => b.Name == (ofCompanion ? Nova : "Aria Vale")).Member.Runtime.NoAdult;
            string[] wanted = where.StartsWith("others") ? CloseTiles
                : [.. CloseTiles, PartsEditor.KeepOnLabel, PartsEditor.StayTile, PartsEditor.LeanTile, PartsEditor.ThingsTile, ofCompanion ? PartsEditor.ItselfTile : PartsEditor.SelfTile, .. (adult ? new[] { PartsEditor.KeepsTile } : []), .. LimbTiles, .. (adult ? new[] { PartsEditor.TeaseTile } : []), .. (adult ? ClickTiles : []), .. FeelTiles];
            Check($"{where} %: its tiles, in order ({string.Join(", ", names)})", names.SequenceEqual(wanted));

            // Teasing is a chip at the end of the limbs' line and no part of their bar: that line ends where the chip does.
            var chip = card.Tiles.Find(tile => tile.Name == PartsEditor.TeaseTile);
            float Right(PartsEditor.TouchTileSeen[] row) => chip != null && LimbTiles.Contains(row[0].Name) ? chip.Max.X : row[^1].Max.X;
            var rows = card.Tiles.Where(tile => tile.Name != PartsEditor.TeaseTile).GroupBy(tile => MathF.Round(tile.Min.Y)).Select(row => row.OrderBy(tile => tile.Min.X).ToArray()).OrderBy(row => row[0].Min.Y).ToArray();
            // A row of which one is picked is one joined bar: its parts touch and lie just inside its edge. Tiles stand apart.
            bool Joined(PartsEditor.TouchTileSeen[] row) => LimbTiles.Contains(row[0].Name) || ClickTiles.Contains(row[0].Name) || FeelTiles.Contains(row[0].Name);
            var inside = 4f * (where.EndsWith("150", StringComparison.Ordinal) ? 1.5f : 1f);
            Check($"{where} %: two or three to a row ({string.Join(", ", rows.Select(row => row.Length))}), side by side from edge to edge, and no row over another",
                rows.All(row => row.Length is 2 or 3 && row.Zip(row.Skip(1)).All(pair => Joined(row) ? pair.First.Max.X < pair.Second.Min.X + 1.5f : pair.First.Max.X < pair.Second.Min.X)
                                && MathF.Abs(row[0].Min.X - rows[0][0].Min.X) < 1.5f + (Joined(row) ? inside : 0f) && MathF.Abs(Right(row) - rows[0][^1].Max.X) < 1.5f + (Joined(row) ? inside : 0f))
                && rows.Zip(rows.Skip(1)).All(pair => pair.First[0].Max.Y < pair.Second[0].Min.Y));
            if (chip != null)
            {
                var bar = rows.First(row => LimbTiles.Contains(row[0].Name));
                Check($"{where} %: Teasing stands apart at the end of the limbs' line ({chip.Min.X - bar[^1].Max.X:F1} px off)",
                    chip.Min.X > bar[^1].Max.X + 3f && chip.Min.Y >= bar[0].Min.Y && chip.Max.Y <= bar[0].Max.Y);
            }

            var gaps = rows.Select(row => (Joined: Joined(row), Gap: row.Zip(row.Skip(1)).Max(pair => pair.Second.Min.X - pair.First.Max.X))).ToArray();
            if (gaps.Any(row => row.Joined))
            {
                Check($"{where} %: the rows of which one is picked are joined bars ({gaps.Where(row => row.Joined).Max(row => row.Gap):F1} px between parts), the switches above stand apart ({gaps.Where(row => !row.Joined).Min(row => row.Gap):F1} px)",
                    gaps.Where(row => row.Joined).All(row => row.Gap < 1.5f) && gaps.Where(row => !row.Joined).All(row => row.Gap > 3f));
            }
            if (where.StartsWith("others"))
                continue;

            var shows = where.StartsWith("feet") || where.StartsWith("foot-acts") ? "Feet" : where.StartsWith("auto-on") ? "Auto" : "Hands";
            Check($"{where} %: of Hands, Feet and Auto only {shows} is lit", card.Tiles.Where(tile => LimbTiles.Contains(tile.Name) && tile.On).Select(tile => tile.Name).SequenceEqual([shows]));
            Check($"{where} %: of Gentle, Natural and Firm only Natural is lit, as it comes", card.Tiles.Where(tile => FeelTiles.Contains(tile.Name) && tile.On).Select(tile => tile.Name).SequenceEqual(["Natural"]));
            Check($"{where} %: with adult content on, of By place, Pet and Slap only By place is lit, as it comes; without it none is there",
                card.Tiles.Where(tile => ClickTiles.Contains(tile.Name) && tile.On).Select(tile => tile.Name).SequenceEqual(adult ? ["By place"] : Array.Empty<string>()));
            Check($"{where} %: a small button only on a tile with something to adjust, and only while it is on or open",
                card.Tiles.All(tile => tile.Adjusts == (CloseTiles.Contains(tile.Name) && (tile.On || tile.Adjusting))));
        }

        PartsEditor.TouchTileSeen Tile(string state, string name) => seen[state].Tiles.Find(tile => tile.Name == name) ?? new PartsEditor.TouchTileSeen(string.Empty, string.Empty, false, default, default, false, false);

        Check("Teasing is off as it comes, lit while it is on, and with Keeps going not on the card of a body kept out of it",
            new CharacterSetup().Bend == BendPose.Neutral && !Tile("feet-on 100", PartsEditor.TeaseTile).On && Tile("tease-on 100", PartsEditor.TeaseTile).On
            && !seen["small 100"].Tiles.Exists(tile => tile.Name is PartsEditor.TeaseTile or PartsEditor.KeepsTile));

        // Entwine off: the own body is not in the scene and is read by itself. A small one has nothing for adults on its card then either.
        var alone = new FakeGame();
        alone.LogIn("Aria Vale");
        alone.Config.AdultContent = true;
        alone.OwnBody = Entwine.Tests.FakeCharacter.WithPlug(Vector3.Zero, 0f);
        var aloneMain = new MainWindow(alone.Plugin);
        aloneMain.Show(MainWindow.Tab.Touch);
        int ForAdults() => SeeCard(aloneMain, new Vector2(470, 560), 1f).Tiles.Count(tile => tile.Name is PartsEditor.TeaseTile or PartsEditor.KeepsTile);
        var grown = ForAdults();
        alone.OwnSmall = true;
        Check($"with Entwine off both are on the card as ever ({grown}), and neither is on a small body's", grown == 2 && ForAdults() == 0);

        Check($"hands as they come, and the mouse's line says what a click does (\"{seen["none 100"].Mouse}\")", new Configuration().TouchWith == Configuration.TouchHands && seen["none 100"].Mouse == "hold Alt, click someone");
        Check($"with feet it says a click is with a foot (\"{seen["feet-on 100"].Mouse}\"), with Auto again click someone (\"{seen["auto-on 100"].Mouse}\")",
            seen["feet-on 100"].Mouse == "hold Alt, click with a foot" && seen["auto-on 100"].Mouse == "hold Alt, click someone");
        Check($"while a foot holds, the first line says which foot is where (\"{seen["foot-acts 100"].Now}\")", footActing.Length > 0 && seen["foot-acts 100"].Now.Contains(footActing, StringComparison.Ordinal));
        Check($"the first line is always there: what the hands do, or that they are free (\"{seen["hands-off 100"].Now}\")", seen.Values.All(card => card.Now.Length > 0) && seen["hands-off 100"].Now == PartsEditor.HandsFree);
        Check("the switch for feet among the places is on as it comes", new CharacterSetup().FeetToo);

        var flip = TouchScene();
        var flipWindow = new MainWindow(flip.Plugin);
        flipWindow.Show(MainWindow.Tab.Touch);
        SeeCard(flipWindow, new Vector2(470, 560), 1f);
        flip.Config.TouchWith = Configuration.TouchFeet;
        Check("the tiles follow the setting when it is flipped elsewhere (by key, command or mouse)",
            SeeCard(flipWindow, new Vector2(470, 560), 1f).Tiles.Find(tile => tile.Name == "Feet") is { On: true });
        var old = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>("{\"TouchWithFeet\": true}")!;
        var autoKept = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(Newtonsoft.Json.JsonConvert.SerializeObject(new Configuration { TouchWith = Configuration.TouchAuto }))!;
        Check("settings from before Auto with feet chosen come up as Feet, and Auto is saved and read back as Auto",
            old.TouchWith == Configuration.TouchFeet && autoKept.TouchWith == Configuration.TouchAuto
            && !Newtonsoft.Json.JsonConvert.SerializeObject(new Configuration()).Contains("TouchWithFeet"));

        Check($"with both hands off, the card says so above its tiles, at both sizes (\"{seen["hands-off 100"].Notice}\")",
            seen["hands-off 100"].Notice == "Your hands are off: none of this happens." && seen["hands-off 150"].Notice == seen["hands-off 100"].Notice);
        Check($"with one hand off, it names that hand (\"{seen["one-hand-off 100"].Notice}\"), and with both on it says nothing",
            seen["one-hand-off 100"].Notice is { } one && one.StartsWith("Your ") && one.EndsWith(" hand is off.") && seen["none 100"].Notice == null && seen["resting 100"].Notice == null);

        Check("Keep mouse on is lit while it is on, and not while it is off", Tile("keepon 100", PartsEditor.KeepOnLabel).On && !Tile("none 100", PartsEditor.KeepOnLabel).On);
        Check($"Holds stay is off as it comes and says its key (\"{Tile("none 100", PartsEditor.StayTile).Words}\"); the user's own card has no placing of its own any more",
            !Tile("none 100", PartsEditor.StayTile).On && !new Configuration().HandsStay && Tile("none 100", PartsEditor.StayTile).Words == "or Shift as you let go"
            && seen.Where(pair => !pair.Key.StartsWith("others")).All(pair => !pair.Value.Tiles.Exists(tile => tile.Name is "Place hands" or "Done placing")));
        Check($"Holds stay says how many are placed (\"{Tile("resting 100", PartsEditor.StayTile).Words}\"), and the first line where (\"{seen["resting 100"].Now}\")",
            Tile("resting 100", PartsEditor.StayTile).Words == "1 hand placed" && seen["resting 100"].Now.Contains("left shoulder", StringComparison.Ordinal));
        Check($"what is beside a holding hand says what letting go does: \"{ActInput.StayWords(false, "Shift", false)}\", \"{ActInput.StayWords(true, "Shift", true)}\", \"{ActInput.StayWords(true, "Shift", false)}\", \"{ActInput.StayWords(false, "Shift", true)}\", and nothing with neither",
            ActInput.StayWords(false, "Shift", false) == "Shift: stays when you let go" && ActInput.StayWords(true, "Shift", true) == "stays when you let go" && ActInput.StayWords(true, "Shift", false).EndsWith("(Shift: lets go)", StringComparison.Ordinal)
            && ActInput.StayWords(false, "Shift", true) == "lets go when you do" && ActInput.StayWords(false, null, false).Length == 0
            && ActInput.StayKeyName(new Configuration()) == "Shift" && ActInput.StayKeyName(new Configuration { StayKey = 1 }) == null && ActInput.StayKeyName(new Configuration { StayKey = 0 }) == null);
        Check($"a placed hand that cannot get there says why (\"{seen["waiting 100"].Now}\")", seen["waiting 100"].Now.Contains(" waits: ", StringComparison.Ordinal));
        Check("Hold hands opens its setting in place, and Keep mouse on stays lit beside it",
            !Tile("none 100", PartsEditor.HoldTile).Adjusting && Tile("keepon-adjust 100", PartsEditor.HoldTile) is { Adjusts: true, Adjusting: true } && Tile("keepon-adjust 100", PartsEditor.KeepOnLabel).On);
        var (_, _, adjustWindow, adjustSize) = states.First(s => s.Name == "keepon-adjust");
        var adjustRows = RowsOf(adjustWindow, adjustSize).Select(r => r.Label).ToList();
        Check($"it is one slider, Takes hold within, not one per hand ({string.Join(", ", adjustRows.Where(l => l.Contains("hand", StringComparison.OrdinalIgnoreCase) || l == PartsEditor.TakesHoldLabel))})",
            adjustRows.Count(l => l == PartsEditor.TakesHoldLabel) == 1 && !adjustRows.Contains("Right hand") && !adjustRows.Contains("Left hand"));

        Check("Touch things is on as it comes, and says where", Tile("none 100", PartsEditor.ThingsTile) is { On: true, Words: "floor and walls" } && new Configuration().TouchThings);
        Check("Touch myself is off as it comes", !Tile("none 100", PartsEditor.SelfTile).On && !new Configuration().ActsOnSelf);
        Check($"switched on it is lit and says where it works (\"{Tile("self-on 100", PartsEditor.SelfTile).Words}\"), or that there is no place of one's own (\"{Tile("self-no-places 100", PartsEditor.SelfTile).Words}\")",
            Tile("self-on 100", PartsEditor.SelfTile) is { On: true, Words: "where I reach" } && Tile("self-no-places 100", PartsEditor.SelfTile) is { On: true, Words: "no places yet" });
        Ui.AllMoreOpen = true;
        var moreRows = RowsOf(plain, plainSize with { Y = 900f }).Select(r => r.Label).ToList();
        Shoot("touchcard-everyday-100-more", plain, plainSize with { Y = 800f });
        Ui.AllMoreOpen = false;
        Check($"{PartsEditor.MarksRowLabel} and {PartsEditor.LegacyRowLabel} are under More, the marks on and the old touching off as they come",
            moreRows.Contains(PartsEditor.MarksRowLabel) && moreRows.Contains(PartsEditor.LegacyRowLabel) && !RowsOf(plain, plainSize).Any(r => r.Label is PartsEditor.MarksRowLabel or PartsEditor.LegacyRowLabel)
            && new Configuration() is { LegacyTouch: false, ActRings: 1 });
        TouchClicks(Check);

        // A companion's card: Keep mouse on names whose hands, is lit while the mouse has them, and the line beside With the mouse says what a click does then.
        Check($"a companion's Keep mouse on says whose hands (\"{Tile("companion 100", PartsEditor.KeepOnLabel).Words}\") and is lit while the mouse has them; the line says what a click does (\"{seen["companion 100"].Mouse}\", then \"{seen["companion-playing 100"].Mouse}\")",
            Tile("companion 100", PartsEditor.KeepOnLabel) is { On: false, Words: "with Nova's hands" } && Tile("companion-playing 100", PartsEditor.KeepOnLabel).On
            && seen["companion 100"].Mouse == $"press {PartsEditor.KeepOnLabel}" && seen["companion-playing 100"].Mouse == "click on someone");

        // More on a companion's card: the marks and the old touching, as on the user's own, folded away until it is opened.
        var (_, _, companionWindow, companionSize) = states.First(s => s.Name == "companion");
        Ui.AllMoreOpen = true;
        var companionMore = RowsOf(companionWindow, companionSize with { Y = 1400f }).Select(r => r.Label).ToList();
        Shoot("touchcard-everyday-100-companion-more", companionWindow, companionSize with { Y = 1150f });
        Ui.AllMoreOpen = false;
        Check($"a companion's card has {PartsEditor.MarksRowLabel} and {PartsEditor.LegacyRowLabel} under More, as one's own has, and not while More is shut",
            companionMore.Contains(PartsEditor.MarksRowLabel) && companionMore.Contains(PartsEditor.LegacyRowLabel)
            && !RowsOf(companionWindow, companionSize with { Y = 1400f }).Any(r => r.Label is PartsEditor.MarksRowLabel or PartsEditor.LegacyRowLabel));
        CompanionClicks(Check);

        var ariaOn = states.First(s => s.Name == "resting").Game.Bodies.First(b => b.Name == "Aria Vale").Member.Runtime;
        Check($"the placed hand rests on her shoulder ({ariaOn.Hands[0].Use} {ariaOn.Hands[0].Spot?.Setup.Name ?? "nothing"})",
            ariaOn.Hands[0] is { Use: HandUse.Placed, Spot.Setup.Name: "Left shoulder" });
        Check("the placed hand goes to pairs",
            ShareCode.TryDecode(states.First(s => s.Name == "resting").Game.Deformer.LocalCodeForLinks(), out var kept, out _) && kept.Hands![0] is { PinTo: Juno, PinSpot: "Left shoulder" });

        Console.WriteLine($"touch card: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> What the Touch card showed in the last frame of a window. </summary>
    private sealed record TouchSeen(List<PartsEditor.TouchTileSeen> Tiles, string? Notice, string Now, string Mouse)
    {
        public Vector2 Middle(string tile) => Tiles.Find(seen => seen.Name == tile) is { } found ? (found.Min + found.Max) * 0.5f : default;
    }

    /// <summary> Draws a window a few frames, as <see cref="Shoot"/> does, and returns the Touch card as the last frame drew it. Each click is pressed and let go in turn first. </summary>
    private static TouchSeen SeeCard(Window window, Vector2 size, float scale, params Vector2[] clicks)
    {
        var margin = new Vector2(20, 20);
        var screen = new Screen((int)(size.X + margin.X * 2), (int)(size.Y + margin.Y * 2), fonts, scale);
        Theme.PushIconFont = () =>
        {
            ImGui.PushFont(screen.IconFont);
            return FontPop.Instance;
        };

        void Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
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

        var tiles = new List<PartsEditor.TouchTileSeen>();
        try
        {
            Frames(5);
            foreach (var at in clicks)
            {
                screen.Press(at);
                Frames(2);
                screen.Release();
                Frames(3);
            }

            PartsEditor.TouchTilesSeen = tiles;
            Frames(1);
        }
        finally
        {
            PartsEditor.TouchTilesSeen = null;
        }

        return new TouchSeen(tiles, PartsEditor.TouchNoticeSeen, PartsEditor.TouchNowSeen, PartsEditor.MouseLineSeen);
    }

    /// <summary> Every tile clicked: each changes its own setting and nothing else, and the small button in its corner only opens the setting. </summary>
    private static void TouchClicks(Action<string, bool> check)
    {
        var game = TouchScene();
        game.Config.AdultContent = true;
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Touch);
        var size = new Vector2(470, 700);
        var mine = game.Config.SetupFor("Aria Vale");
        int[] State()
            => [mine.Holding ? 1 : 0, mine.Hugs ? 1 : 0, mine.Hands!.TrueForAll(hand => hand.Touch) ? 1 : 0, game.Plugin.Acts.KeepOn ? 1 : 0, game.Config.HandsStay ? 1 : 0, game.Config.ActsOnSelf ? 1 : 0, game.Config.TouchWith,
                mine.LeanOver ? 1 : 0, mine.Kiss ? 1 : 0, game.Config.KeepsGoing ? 1 : 0, mine.HugBehind ? 1 : 0, mine.HugSide ? 1 : 0, mine.Bend == BendPose.Teasing ? 1 : 0, game.Config.TouchThings ? 1 : 0];

        var card = SeeCard(main, size, 1f);
        foreach (var name in new[] { PartsEditor.HoldTile, PartsEditor.HugTile, PartsEditor.KissTile, PartsEditor.RestTile, PartsEditor.BehindTile, PartsEditor.SideTile, PartsEditor.KeepOnLabel, PartsEditor.StayTile, PartsEditor.SelfTile, PartsEditor.LeanTile, PartsEditor.ThingsTile, PartsEditor.KeepsTile, PartsEditor.TeaseTile })
        {
            var before = State();
            var at = card.Middle(name);
            SeeCard(main, size, 1f, at);
            var after = State();
            SeeCard(main, size, 1f, at);
            var changed = before.Zip(after, static (was, now) => was != now).ToArray();
            check($"a click on {name} switches that and nothing else, and a second one switches it back", changed.Count(c => c) == 1 && State().SequenceEqual(before));
        }

        var all = State();
        SeeCard(main, size, 1f, PartsEditor.TouchSwitchAt);
        var off = mine.Hands!.TrueForAll(hand => !hand.Enabled);
        SeeCard(main, size, 1f);
        SeeCard(main, size, 1f, PartsEditor.TouchSwitchAt);
        check("the switch in the card's title switches every hand off, and on again, and nothing else", off && mine.Hands!.TrueForAll(hand => hand.Enabled) && State().SequenceEqual(all));
        card = SeeCard(main, size, 1f);

        for (var i = LimbTiles.Length - 1; i >= 0; i--)
        {
            SeeCard(main, size, 1f, card.Middle(LimbTiles[i]));
            check($"a click on {LimbTiles[i]} picks it", game.Config.TouchWith == i);
        }

        foreach (var feel in Enum.GetValues<TouchFeel>().Reverse())
        {
            SeeCard(main, size with { Y = 900f }, 1f, SeeCard(main, size with { Y = 900f }, 1f).Middle(feel.ToString()));
            check($"a click on {feel} picks it", game.Config.TouchFeel == feel);
        }

        game.Config.TouchFeel = TouchFeel.Natural;
        mine.Holding = true;
        var was = State();
        var holdTile = SeeCard(main, size, 1f).Tiles.Find(tile => tile.Name == PartsEditor.HoldTile)!;
        var small = new Vector2(holdTile.Max.X - 14f, (holdTile.Min.Y + holdTile.Max.Y) * 0.5f);
        var opened = SeeCard(main, size, 1f, small).Tiles.Find(tile => tile.Name == PartsEditor.HoldTile) is { Adjusting: true };
        check("the small button on Hold hands opens its setting and switches nothing", opened && State().SequenceEqual(was));
        check("pressed again it closes", SeeCard(main, size, 1f, small).Tiles.Find(tile => tile.Name == PartsEditor.HoldTile) is { Adjusting: false } && State().SequenceEqual(was));
    }

    /// <summary> The scene of the Touch card pictures: <see cref="PlacedScene"/> with petting and holding on. </summary>
    private static FakeGame TouchScene(Action<CharacterSetup>? mine = null, Action<CharacterSetup>? juno = null)
    {
        var game = PlacedScene(hugs: false, mine, juno);
        game.Play(10);
        return game;
    }

    /// <summary> The companion of the Touch card pictures. </summary>
    private const string Nova = "Nova Starling";

    /// <summary> How large the main window is for a companion's Touch card: the Editing bar, the card with every tile, and How close others may get. </summary>
    private static readonly Vector2 CompanionCardSize = new(470, 1000);

    /// <summary> <see cref="TouchScene"/> with a companion of the user's out beside them, and adult content on. </summary>
    private static FakeGame CompanionTouchScene()
    {
        var game = TouchScene();
        game.Config.AdultContent = true;
        var nova = game.Add(Nova, Entwine.Tests.FakeCharacter.WithSockets(new Vector3(0.75f, 0f, 0.55f), 235f), Entwine.Pairs.SetupSource.Debug);
        nova.Member.FromCompanion = true;
        game.Config.Companions = [new Entwine.Companions.CompanionConfig { Name = Nova }];
        game.Play(10);
        return game;
    }

    /// <summary> Every tile of a companion's card clicked: each changes its own setting, the companion's where it is one of its body's, and nothing of the user's own;
    /// Keep mouse on gives the mouse its hands and takes them back. </summary>
    private static void CompanionClicks(Action<string, bool> check)
    {
        var game = CompanionTouchScene();
        var main = Editing(game.Plugin, Nova, MainWindow.Tab.Touch);
        var (its, mine, acts) = (game.Config.SetupFor(Nova), game.Config.SetupFor("Aria Vale"), game.Plugin.Acts);
        static int[] Of(CharacterSetup setup)
            => [setup.Holding ? 1 : 0, setup.Hugs ? 1 : 0, (setup.Hands ?? []).TrueForAll(hand => hand.Touch) ? 1 : 0, setup.LeanOver ? 1 : 0, setup.Kiss ? 1 : 0, setup.HugBehind ? 1 : 0,
                setup.HugSide ? 1 : 0, setup.Bend == BendPose.Teasing ? 1 : 0];
        int[] State()
            => [.. Of(its), .. Of(mine), acts.PlayAs == Nova ? 1 : 0, acts.KeepOn ? 1 : 0, game.Config.HandsStay ? 1 : 0, game.Config.ActsOnSelf ? 1 : 0, game.Config.KeepsGoing ? 1 : 0, game.Config.TouchWith, game.Config.TouchThings ? 1 : 0];

        var card = SeeCard(main, CompanionCardSize, 1f);
        foreach (var name in new[] { PartsEditor.HoldTile, PartsEditor.HugTile, PartsEditor.KissTile, PartsEditor.RestTile, PartsEditor.BehindTile, PartsEditor.SideTile, PartsEditor.KeepOnLabel, PartsEditor.StayTile, PartsEditor.ItselfTile, PartsEditor.LeanTile, PartsEditor.ThingsTile, PartsEditor.KeepsTile, PartsEditor.TeaseTile })
        {
            var before = State();
            var at = card.Middle(name);
            SeeCard(main, CompanionCardSize, 1f, at);
            var after = State();
            SeeCard(main, CompanionCardSize, 1f, at);
            var changed = before.Zip(after, static (was, now) => was != now).ToArray();
            check($"on a companion's card a click on {name} switches that and nothing else, the user's own card untouched, and a second one switches it back",
                at != default && changed.Count(c => c) == 1 && State().SequenceEqual(before));
        }
    }
}
