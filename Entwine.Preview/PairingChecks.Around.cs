using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text.SeStringHandling;
using Entwine.Bones;
using Entwine.Pairing;

namespace Entwine.Preview;

/// <summary> What was made cheaper around the engine, checked with the whole plugin's own code. </summary>
internal static partial class PairingChecks
{
    private static void AroundScenario()
    {
        _ = new FakeGame();

        SavingChecks();
        SettingsFileChecks();
        LogChecks();
        NameChecks();
        WarmupChecks();
    }

    private static void SavingChecks()
    {
        var config = new Configuration();
        config.Prepare();
        var heard = 0;
        config.Saved += () => heard++;

        var t = 50_000L;
        config.Save(t);
        Check("saving: a change is heard of at once and not written at once", heard == 1 && config.Written == 0 && config.HasUnsaved());
        Check("saving: not written while it is fresh", !config.SaveWhenDue(t + 16) && !config.SaveWhenDue(t + Configuration.SaveQuietFor - 1) && config.Written == 0);
        Check("saving: written once it has stood still for a second", config.SaveWhenDue(t + Configuration.SaveQuietFor) && config.Written == 1 && !config.HasUnsaved());
        Check("saving: and not again", !config.SaveWhenDue(t + 5000) && !config.SaveWhenDue(t + 60_000) && config.Written == 1 && heard == 1);

        t = 100_000L;
        var early = 0;
        for (var i = 0; i < 10; i++)
        {
            config.Save(t + i * 200);
            if (config.SaveWhenDue(t + i * 200 + 100))
                early++;
        }

        var last = t + 9 * 200;
        Check($"saving: ten changes in two seconds are heard ten times and written once ({config.Written - 1} writes)",
            heard == 11 && early == 0 && !config.SaveWhenDue(last + 999) && config.SaveWhenDue(last + 1000) && config.Written == 2);

        t = 200_000L;
        var written = config.Written;
        var writes = new List<long>();
        for (var ms = 0L; ms <= 12_000; ms += 100)
        {
            config.Save(t + ms);
            if (config.SaveWhenDue(t + ms + 50))
                writes.Add(ms);
        }

        Check($"saving: changes that keep coming for twelve seconds are written every five seconds at the latest ({string.Join(", ", writes.Select(ms => $"{ms / 1000.0:0.#} s"))})",
            writes.Count == 2 && writes[0] is >= 4900 and <= 5100 && writes[1] - writes[0] is >= 4900 and <= 5200 && config.Written == written + 2);
        config.SaveWhenDue(t + 20_000);

        written = config.Written;
        config.Save(300_000L);
        config.SaveNow();
        Check("saving: what must not wait is written at once, and nothing waits after", config.Written == written + 1 && !config.HasUnsaved() && !config.SaveWhenDue(400_000L));

        written = config.Written;
        var heardBefore = heard;
        config.WindowOpen = !config.WindowOpen;
        config.SaveWithNext();
        Check("saving: a small change causes no write of its own and tells nobody", !config.SaveWhenDue(500_000L) && !config.SaveWhenDue(900_000L) && config.Written == written && heard == heardBefore && config.HasUnsaved());
        config.Flush();
        Check("saving: unloading writes it", config.Written == written + 1 && !config.HasUnsaved());
        config.Flush();
        Check("saving: unloading with nothing waiting writes nothing", config.Written == written + 1);
        config.SaveWithNext();
        config.Save(1_000_000L);
        Check("saving: a small change goes along with the next save", config.SaveWhenDue(1_001_000L) && config.Written == written + 2 && !config.HasUnsaved());

        config.Save(2_000_000L);
        config.Flush();
        Check("saving: unloading writes a change made a moment before", config.Written == written + 3 && !config.HasUnsaved());

        var game = new FakeGame();
        game.LogIn("Aria Vale");
        var before = game.Config.Written;
        var main = new Entwine.Windows.MainWindow(game.Plugin);
        game.Config.WindowOpen = false;
        main.OnOpen();
        main.OnClose();
        main.OnOpen();
        Check("saving: the main window opened, closed and opened again writes nothing, and is remembered as open", game.Config.Written == before && game.Config.WindowOpen && game.Config.HasUnsaved());
        game.Config.Flush();
        before = game.Config.Written;
        game.Pairing.SetAutoPair(true);
        Check("saving: a change to pairing is written at once", game.Config.Written == before + 1 && game.Config.AutoPair && !game.Config.HasUnsaved());
        game.Pairing.SetAutoPair(false);
    }

    private static void SettingsFileChecks()
    {
        var config = new Configuration();
        config.Prepare();
        config.SetupFor("Aria Vale");
        config.Save(1000);
        config.SaveWithNext();
        var text = OpProbe.SerializeLikeDalamud(config);
        var names = Newtonsoft.Json.Linq.JObject.Parse(text).Properties().Select(property => property.Name).ToArray();
        string[] expected =
        [
            "$type", "Version", "WindowOpen", "GuideShown", "LastSeenVersion", "Enabled", "OffInDuty", "BlendTime", "PartyMode", "HandsEnabled", "ActKey", "ActBothKey",
            "ServerBar", "ActRings", "PullsDone", "ActsOnSelf", "TouchThings", "LegacyTouch", "TouchFeel", "ClickDoes", "KeepsGoing", "HandsStay", "StayKey", "TouchWith", "AdultContent", "ToysEnabled", "ToyAddress", "ToyMost", "ToysPauseInCombat", "ToySettings",
            "IntimateMode", "IntimateCompact", "IntimateNewMenu", "IntimateMenuStays", "IntimateStay", "IntimatePullOut", "IntimateAim", "IntimateKey", "RockWhenStill", "ClimaxBuildUp", "ClimaxTimer", "CumEnabled", "CumColour", "CumAmount", "CumThickness", "CumSeeThrough", "CumStays", "HeldDrips", "CumFrom", "CumShoots", "CumSquirts", "SquirtColour", "SquirtAmount", "SquirtFar", "SquirtSeeThrough", "SquirtStays", "IntimateSounds", "IntimateVolume", "SoundDistance", "SoundSides", "SoundMuteInBackground", "KeepOwnSize", "SlideSounds", "GagSounds", "ThrustVolume", "SlideVolume", "MouthVolume", "CumVolume", "MoanVolume", "SoundWetness", "SoundWeight", "PlapSounds", "MouthSounds", "CumSounds", "MoanSounds", "VoiceProfiles", "LinkWith", "ShowGuides", "GuidePath", "GuideOpening", "GuideRoom", "Setups",
            "MainOrder", "MainShown", "DebugSetups", "DeveloperTools", "PreferOwn", "PairingEnabled", "AcceptPairRequests", "Findable", "AutoPair", "PairRules", "AutoPairSkip", "KeptFor", "Everyone", "EveryoneAdult", "EveryoneSkip", "EveryoneKnown", "MailboxUrl", "Links",
            "DeviceSecret", "SceneNames", "Companions", "AnimWalks", "AnimCarrierWalks", "AnimSounds", "AnimEffects", "AnimLastThrust", "AnimPauses", "RealBodies", "RealBodiesPairs", "ShotDrifts", "ShotHidesWindows", "ShotKeepsChat", "ObsEnabled", "ObsPort", "ObsPassword", "ObsKept", "RecordShape", "RecordFrame", "RecordLoops", "RecordFade", "AnimHearts", "AnimLately", "AnimParts", "AnimApart", "AnimWith", "PairsCompanionsMost", "CompanionPaths", "CompanionsTargetable", "Orbiter", "MoreOrbiters", "Dialogues", "DialogSize", "KeyPops", "MomentPopsOn", "MomentPops", "MomentMoodles", "WheelKey", "KeyBinds", "TestBone",
            "TestAmplitude", "TestPeriod", "BoneA", "BoneB", "AxisA", "AxisB", "ShowOverlay", "AxisLength", "SamplePoint", "LogStats", "WriteEarly",
            "NoteRequests", "NoteSuccess", "NoteWarnings", "NoteInfo", "NotesLeft", "NotesDown", "NotesTime", "NotesClickCloses",
        ];
        Check($"settings file: it holds the same {expected.Length - 1} settings as before (with record mode's eight, the Animations tab's fourteen, the Pairs picture's one, whether companions can be targeted, Off in duties and combat, Touch things, intimate mode's four, its compact menu and whether its menu stays, 1.1's four, the sounds' five, Touch myself, the guide lines' three, hands or feet, the main menu's two (Icons only is gone: narrow windows show icons by themselves), the sound settings' twelve, the voice profiles, cum's five, where it comes from, whether anything comes out of either and squirt's five, Legacy touch (was Real skin), How it feels, what a click does, Keeps going, Holds stay and its key, what is held drips out, what is picked for pairs, the dialogues and how large they are, the moodles and effects with a key and the three of those that come by themselves, and Developer tools; none of the six sharing switches, as everything is shared, nor the wine red switch), in the same order, and nothing of the bookkeeping of saving ({string.Join(", ", names.Except(expected).Concat(expected.Except(names)))})",
            names.SequenceEqual(expected));

        // Until 1.10.0 there were two lists of who is kept away.
        var listed = new Configuration { AutoPairSkip = ["Ana Brook@42", " ", "Cael Dorn@7"], EveryoneSkip = ["Cael Dorn@7", "Lena Fair@42"] };
        listed.Prepare();
        Check("settings file: the two lists of who is kept away are one, each of them on it once",
            listed.AutoPairSkip!.SequenceEqual(["Ana Brook@42", "Cael Dorn@7", "Lena Fair@42"]) && listed.EveryoneSkip!.SequenceEqual(listed.AutoPairSkip!) && listed.KeptFor is { Count: 0 });
        listed.KeptFor = [new() { Identity = "Lena Fair@42", Why = KeptWhy.SentAway, World = null! }, new() { Identity = "Nobody Here@1", Why = KeptWhy.Removed }, null!, new() { Identity = "Ana Brook@42", Why = (KeptWhy)99 }];
        listed = (Configuration)OpProbe.DeserializeLikeDalamud(OpProbe.SerializeLikeDalamud(listed))!;
        listed.Prepare();
        Check("settings file: a reason stays only for somebody on that list, and one that makes no sense counts as one of before",
            listed.KeptFor is [{ Identity: "Lena Fair@42", Why: KeptWhy.SentAway, World: "" }, { Identity: "Ana Brook@42", Why: KeptWhy.Before }]);

        var back = (Configuration)OpProbe.DeserializeLikeDalamud(text)!;
        back.Prepare();
        Check("settings file: read and written again, it is the same text", OpProbe.SerializeLikeDalamud(back) == text && !back.HasUnsaved());

        // The stages of pairing took the place of two switches: a file from before is on the one its switches say.
        foreach (var (pairs, auto, stage) in new[] { (false, false, Pairing.PairStage.Off), (false, true, Pairing.PairStage.Off), (true, false, Pairing.PairStage.ByHand), (true, true, Pairing.PairStage.AutoAsk) })
        {
            var old = (Configuration)OpProbe.DeserializeLikeDalamud(OpProbe.SerializeLikeDalamud(new Configuration { Version = Configuration.CurrentVersion, PairingEnabled = pairs, AutoPair = auto }))!;
            old.Prepare();
            Check($"settings file: pairing {(pairs ? "on" : "off")} and auto-pair {(auto ? "on" : "off")} is the stage {stage} ({old.Stage})", old.Stage == stage && old.PairingEnabled == pairs && old.AutoPair == auto);
        }

        // A dev build before the cum was remade also wrote how its liquid was drawn: those four are dropped, the cum's own five are kept.
        var devJson = Newtonsoft.Json.Linq.JObject.Parse(text);
        devJson["CumEnabled"] = true;
        devJson["CumColour"] = Newtonsoft.Json.Linq.JObject.Parse("""{"X":0.5,"Y":0.25,"Z":1.0}""");
        devJson["CumAmount"] = 0.9f;
        devJson["CumThickness"] = 0.2f;
        devJson["CumStays"] = 4;
        devJson.Property("CumStays")!.AddAfterSelf(new[]
        {
            new Newtonsoft.Json.Linq.JProperty("CumLeaks", false), new Newtonsoft.Json.Linq.JProperty("CumDrawer", 2),
            new Newtonsoft.Json.Linq.JProperty("CumMost", 500), new Newtonsoft.Json.Linq.JProperty("CumDepth", 1),
        });
        var dev = (Configuration)OpProbe.DeserializeLikeDalamud(devJson.ToString())!;
        dev.Prepare();
        var devNames = Newtonsoft.Json.Linq.JObject.Parse(OpProbe.SerializeLikeDalamud(dev)).Properties().Select(property => property.Name).ToArray();
        Check("settings file: one from a dev build with the old liquid's four settings loads, keeps the cum's colour, amount, thickness and how long it stays, and is written without the four",
            dev.CumEnabled && dev.CumColour == new System.Numerics.Vector3(0.5f, 0.25f, 1f) && MathF.Abs(dev.CumAmount - 0.9f) < 1e-6f && MathF.Abs(dev.CumThickness - 0.2f) < 1e-6f
            && dev.CumStays == 4 && devNames.SequenceEqual(names));

        // Icons only was a switch on the Main menu page; a file that has it on still loads, and is written without it.
        var iconsJson = Newtonsoft.Json.Linq.JObject.Parse(text);
        iconsJson.Property("MainShown")!.AddAfterSelf(new Newtonsoft.Json.Linq.JProperty("MainIconsOnly", true));
        var icons = (Configuration)OpProbe.DeserializeLikeDalamud(iconsJson.ToString())!;
        icons.Prepare();
        var iconsNames = Newtonsoft.Json.Linq.JObject.Parse(OpProbe.SerializeLikeDalamud(icons)).Properties().Select(property => property.Name).ToArray();
        Check("settings file: one with Icons only switched on, from before it went, loads with everything else kept and is written without it",
            icons.Version == Configuration.CurrentVersion && icons.SavedSetup("Aria Vale") != null && iconsNames.SequenceEqual(names));

        // Real skin was a switch from 1.6; Legacy touch took its place. A file that had it off loads with real skin on all the same.
        var skinJson = Newtonsoft.Json.Linq.JObject.Parse(text);
        skinJson.Property("LegacyTouch")!.Replace(new Newtonsoft.Json.Linq.JProperty("TouchRealSkin", false));
        var skinned = (Configuration)OpProbe.DeserializeLikeDalamud(skinJson.ToString())!;
        skinned.Prepare();
        var skinNames = Newtonsoft.Json.Linq.JObject.Parse(OpProbe.SerializeLikeDalamud(skinned)).Properties().Select(property => property.Name).ToArray();
        Check("settings file: one with Real skin switched off, from 1.6, loads with the old touching off (real skin for everyone) and is written without it",
            !skinned.LegacyTouch && skinned.SavedSetup("Aria Vale") != null && skinNames.SequenceEqual(names));

        // The cum look a setup carries to pairs is made when the setup goes out, never saved with the settings.
        config.SetupFor("Aria Vale").Cum = new Entwine.Deform.CumShare { Colour = "#ff8000" };
        var withLook = OpProbe.SerializeLikeDalamud(config);
        config.SetupFor("Aria Vale").Cum = null;
        Check("settings file: a setup's shared cum look is not saved with the settings", withLook == text && !withLook.Contains("#ff8000", StringComparison.Ordinal));

        const string older = """
            {"Version":6,"WindowOpen":false,"Enabled":true,"HandsEnabled":false,"Notifications":true,"MindControl":{"On":true,"Strength":0.5},"SlapMost":0.9,
             "HandMaster":1,"BlendTime":0.5,"PairingEnabled":true,"MailboxUrl":"https://relay.example.org","LaterSetting":[1,2,3],
             "Setups":[{"Name":"Old Friend","Holding":true,"Hugs":true,"Later":{"X":1},"Spots":[{"Name":"Left shoulder","Template":"spot.shoulders","Bone":"j_sako_l","Enabled":true,"Grab":true,"Slap":true,"Later":2}]}],
             "Links":[{"Identity":"Mira Sol@73","Name":"Mira Sol","World":"Twintania","Mine":"Aria Vale@73","Secret":"AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=","Share":false,"Created":5,"Auto":false,"Later":true}]}
            """;
        var loaded = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(older)!;
        loaded.Prepare();
        var friend = loaded.SavedSetup("Old Friend");
        Check("settings file: one with names this version does not know still loads, and keeps what it does know",
            loaded.Version == Configuration.CurrentVersion && !loaded.WindowOpen && loaded.Enabled && MathF.Abs(loaded.BlendTime - 0.5f) < 1e-6f && loaded.PairingEnabled
            && loaded.MailboxUrl == "https://relay.example.org" && loaded.Links is [{ Name: "Mira Sol", Created: 5 }]
            && friend is { Hugs: true } && friend.Spots is [{ Name: "Left shoulder", Enabled: true, Pet: true }]);
        Check("settings file: the old Hands switch is still read from it (off then: hands that hold nobody's now), and is on in the file from now",
            loaded.HandsEnabled && friend is { Holding: false } && !loaded.HasUnsaved());
    }

    private static void LogChecks()
    {
        var time = new DateTime(2026, 12, 7, 20, 0, 0);
        var lines = new List<(DateTime, string)> { (time, "scene: Aria Vale now uses your own setup") };
        var places = Enumerable.Range(0, 30).Select(i => $"Place number {i}").ToArray();
        lines.AddRange(places.Select(place => (time, $"Aria Vale: spot \"{place}\" found")));
        lines.Add((time, "Aria Vale: hand \"Left hand\" found, arm 52.0 cm from shoulder to wrist"));
        lines.Add((time, "Mira Sol: spot \"Head\" found"));
        lines.Add((time, "Mira Sol: spot \"Waist\" found"));
        lines.Add((time, "Aria Vale: spot \"Head\" found"));
        var gathered = FileLog.Gather(lines.ToArray());
        Check($"log: thirty places found on one body are one line that names every one of them ({lines.Count} lines become {gathered.Count})",
            gathered.Count == 5 && gathered[0].Line == lines[0].Item2 && gathered[1].Line.StartsWith("Aria Vale: 30 spots found: ", StringComparison.Ordinal)
            && places.All(place => gathered[1].Line.Contains($"\"{place}\"", StringComparison.Ordinal)) && gathered[2].Line == lines[31].Item2
            && gathered[3].Line == "Mira Sol: 2 spots found: \"Head\", \"Waist\"" && gathered[4].Line == "Aria Vale: spot \"Head\" found");
        Check("log: lines that are no such note pass as they are, also ones that look a little like it",
            FileLog.Gather([(time, "spot \"x\" found"), (time, ": spot \"x\" found"), (time, "A: spot \"x\" found again"), (time, "A: spot \"\" found")]).Select(line => line.Line)
                .SequenceEqual(["spot \"x\" found", ": spot \"x\" found", "A: spot \"x\" found again", "A: spot \"\" found"]));

        var folder = Path.Combine(Path.GetTempPath(), $"entwine-preview-log-{Environment.ProcessId}-{Environment.TickCount64}");
        var heardHere = new List<string>();
        void Hear(string line)
        {
            lock (heardHere)
                heardHere.Add(line);
        }

        string[] written;
        FileLog.Heard += Hear;
        try
        {
            FileLog.Start(folder);
            FileLog.Write("around-check first line");
            for (var i = 0; i < 500; i++)
                FileLog.Write("around-check the same line every frame");
            FileLog.Write("around-check last line");
            foreach (var place in places)
                FileLog.Write($"Around Check: spot \"{place}\" found");
            FileLog.Stop();
            written = File.ReadAllLines(FileLog.FileOf(folder, DateTime.Now));

            // A week of days is kept; older ones go, and files that are not ours by name stay.
            var today = new DateTime(2026, 12, 18);
            string[] kept = ["entwine-2026-12-18.log", "entwine-2026-12-12.log", "entwine-notes.log", "mine.txt"], gone = ["entwine-2026-12-11.log", "entwine-2026-12-11.log.old", "entwine-2026-11-30.log"];
            foreach (var name in kept.Concat(gone))
                File.WriteAllText(Path.Combine(folder, "logs", name), name);
            foreach (var name in new[] { "entwine.log", "entwine.log.old" })
                File.WriteAllText(Path.Combine(folder, name), name);
            File.SetLastWriteTime(Path.Combine(folder, "entwine.log"), today.AddDays(-2));
            File.SetLastWriteTime(Path.Combine(folder, "entwine.log.old"), today.AddDays(-8));
            FileLog.Prune(folder, today);
            Check("log: seven days are kept and older ones deleted, other files are left alone",
                kept.All(name => File.Exists(Path.Combine(folder, "logs", name))) && !gone.Any(name => File.Exists(Path.Combine(folder, "logs", name))));
            Check("log: the single file from before goes once it is a week old",
                File.Exists(Path.Combine(folder, "entwine.log")) && !File.Exists(Path.Combine(folder, "entwine.log.old")));
        }
        finally
        {
            FileLog.Heard -= Hear;
            FileLog.Stop();
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
            }
        }

        int heardSame;
        lock (heardHere)
            heardSame = heardHere.Count(line => line == "around-check the same line every frame");
        var same = written.Count(line => line.EndsWith("around-check the same line every frame", StringComparison.Ordinal));
        var counted = written.Where(line => line.Contains("(the line before came ", StringComparison.Ordinal))
            .Sum(line => int.Parse(line[(line.IndexOf("came ", StringComparison.Ordinal) + 5)..].Split(' ')[0]));
        var first = Array.FindIndex(written, line => line.EndsWith("around-check first line", StringComparison.Ordinal));
        var end = Array.FindIndex(written, line => line.EndsWith("around-check last line", StringComparison.Ordinal));
        Check($"log: the same line 500 times in a row is written {same} time(s) with a count of the other {counted}, between the lines before and after it; listeners hear all {heardSame}",
            written[0].EndsWith("---- plugin loaded ----", StringComparison.Ordinal) && first > 0 && end > first && same >= 1 && same <= 3 && same + counted == 500 && heardSame == 500);
        var spotLines = written.Where(line => line.Contains("Around Check: ", StringComparison.Ordinal)).ToArray();
        Check($"log: thirty places found, written through the file: {spotLines.Length} line(s), every name there",
            spotLines.Length is >= 1 and <= 4 && places.All(place => spotLines.Count(line => line.Contains($"\"{place}\"", StringComparison.Ordinal)) == 1));
    }

    private static void NameChecks()
    {
        var nameReads = 0;
        IPlayerCharacter Player(ushort index, ulong id, nint address, string name, uint world) => Stand.Make<IPlayerCharacter>((method, _) =>
        {
            switch (method.Name)
            {
                case "get_ObjectIndex": return index;
                case "get_GameObjectId": return id;
                case "get_Address": return address;
                case "get_HomeWorld": return new Lumina.Excel.RowRef<Lumina.Excel.Sheets.World>(null, world, null);
                case "get_Name":
                    nameReads++;
                    return (SeString)name;
                default: return null;
            }
        });

        var mira = Player(150, 0x1000_0150, 0x7000_0150, "Mira Sol", 73);
        var readBefore = PairService.NamesRead;
        var right = true;
        for (var i = 0; i < 400; i++)
        {
            var seen = PairService.See(mira);
            right &= seen is { Name: "Mira Sol", World: 73u, ObjectIndex: 150, GameObjectId: 0x1000_0150 } && seen.Identity == "Mira Sol@73" && seen.Address == 0x7000_0150;
        }

        Check($"names: a player looked at 400 times has their name read from the game once ({nameReads} time(s))", right && nameReads == 1 && PairService.NamesRead - readBefore == 1);
        Check("names: the name with the world is one text, made once", ReferenceEquals(PairService.See(mira).Identity, PairService.See(mira).Identity));

        var nym = Player(150, 0x1000_0999, 0x7000_0150, "Nym Ash", 73);
        var other = PairService.See(nym);
        Check("names: another player at the same place in the list is read anew, at once", other is { Name: "Nym Ash" } && other.Identity == "Nym Ash@73" && PairService.NamesRead - readBefore == 2);
        var moved = PairService.See(Player(150, 0x1000_0999, 0x7000_0AAA, "Nym Ash", 73));
        Check("names: the same number at another place in memory is read anew as well", moved.Name == "Nym Ash" && PairService.NamesRead - readBefore == 3);
        Check("names: back to the first player, their own name again", PairService.See(mira).Name == "Mira Sol" && PairService.See(mira).Identity == "Mira Sol@73");

        var loading = "";
        var unnamedReads = 0;
        var arriving = Stand.Make<IPlayerCharacter>((method, _) => method.Name switch
        {
            "get_ObjectIndex" => (ushort)151,
            "get_GameObjectId" => 0x1000_0151UL,
            "get_Address" => (nint)0x7000_0151,
            "get_HomeWorld" => new Lumina.Excel.RowRef<Lumina.Excel.Sheets.World>(null, 73, null),
            "get_Name" => Counted(ref unnamedReads, (SeString)loading),
            _ => null,
        });
        var empty = PairService.See(arriving).Name.Length == 0 && PairService.See(arriving).Name.Length == 0;
        loading = "Kio Aster";
        Check("names: a player with no name yet is asked again until there is one, and then no more",
            empty && unnamedReads == 2 && PairService.See(arriving).Name == "Kio Aster" && PairService.See(arriving).Name == "Kio Aster" && unnamedReads == 3);

        var actorReads = ActorNames.Read;
        nameReads = 0;
        var tessa = Player(152, 0x1000_0152, 0x7000_0152, "Tessa Rill", 73);
        var names = Enumerable.Range(0, 60).Select(_ => ActorNames.Of(tessa)).Distinct().ToArray();
        Check($"names: the search for scene characters reads a player's name once in a minute of looking ({nameReads} time(s))", names is ["Tessa Rill"] && nameReads == 1 && ActorNames.Read - actorReads == 1);
        var npcReads = 0;
        var npc = Stand.Make<Dalamud.Game.ClientState.Objects.Types.IGameObject>((method, _) => method.Name switch
        {
            "get_ObjectIndex" => (ushort)153,
            "get_GameObjectId" => 0xE000_0001UL,
            "get_Address" => (nint)0x7000_0153,
            "get_Name" => Counted(ref npcReads, (SeString)"A Shopkeeper"),
            _ => null,
        });
        Check("names: whoever is no player is read every time, as before", ActorNames.Of(npc) == "A Shopkeeper" && ActorNames.Of(npc) == "A Shopkeeper" && npcReads == 2);
    }

    private static T Counted<T>(ref int count, T value)
    {
        count++;
        return value;
    }

    private static void WarmupChecks()
    {
        var packedBefore = ShareCode.Packed;
        var done = Warmup.Run(typeof(Plugin).Assembly);
        Check($"warm-up: it makes a setup code and makes {done.Compiled} pieces of code ready ({done.NotCompiled} could not be; {done.TotalMs:F0} ms here on {done.Threads} threads)",
            done.Compiled > 1000 && done.NotCompiled * 50 < done.Compiled && ShareCode.Packed - packedBefore <= 1 && done.Threads == Warmup.Threads);

        var threw = false;
        Warmup.Done one = default, three = default;
        try
        {
            one = Warmup.Run(typeof(Plugin).Assembly, threads: 1);
            three = Warmup.Run(typeof(Plugin).Assembly, threads: 3);
        }
        catch (Exception)
        {
            threw = true;
        }

        Check($"warm-up: a second time does no harm, and on 1 thread or on 3 it makes the same pieces ready ({one.Compiled} and {three.Compiled})",
            !threw && one.Compiled == done.Compiled && three.Compiled == done.Compiled && one.NotCompiled == done.NotCompiled && three.NotCompiled == done.NotCompiled && one.Threads == 1 && three.Threads == 3);

        var said = new List<string>();
        void Hear(string line)
        {
            lock (said)
                said.Add(line);
        }

        FileLog.Heard += Hear;
        try
        {
            var fine = Warmup.Start().Wait(30_000);
            var failing = Warmup.Start(new NoTypes()).Wait(30_000);
            bool Said(string start)
            {
                lock (said)
                    return said.Any(line => line.StartsWith(start, StringComparison.Ordinal));
            }

            Check("warm-up: started beside the game it finishes and says what it did; one that fails says so and harms nothing",
                fine && failing && Said("warm-up: done beside the game in ") && Said("warm-up: stopped early (InvalidOperationException: no types here)"));
        }
        finally
        {
            FileLog.Heard -= Hear;
        }
    }

    /// <summary> An assembly whose types cannot be listed, for the warm-up that fails. </summary>
    private sealed class NoTypes : System.Reflection.Assembly
    {
        public override Type[] GetTypes() => throw new InvalidOperationException("no types here");
    }
}
