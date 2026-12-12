using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text.SeStringHandling;
using Entwine.Bones;
using Entwine.Pairing;

namespace Entwine.Preview;

/// <summary>
/// What was made cheaper around the engine, checked with the whole plugin's own code: settings that are written a
/// moment after a change instead of at every click, the log, names of players read once, and the work done ahead as
/// the plugin loads. The parts that need no plugin around them are checked in the offline tests (AroundTests).
/// </summary>
internal static partial class PairingChecks
{
    private static void AroundScenario()
    {
        // The stand-ins for the game's services, which saving and the log write to.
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

        // One click: whoever listens hears at once, the file is written a second later, once.
        var t = 50_000L;
        config.Save(t);
        Check("saving: a change is heard of at once and not written at once", heard == 1 && config.Written == 0 && config.HasUnsaved());
        Check("saving: not written while it is fresh", !config.SaveWhenDue(t + 16) && !config.SaveWhenDue(t + Configuration.SaveQuietFor - 1) && config.Written == 0);
        Check("saving: written once it has stood still for a second", config.SaveWhenDue(t + Configuration.SaveQuietFor) && config.Written == 1 && !config.HasUnsaved());
        Check("saving: and not again", !config.SaveWhenDue(t + 5000) && !config.SaveWhenDue(t + 60_000) && config.Written == 1 && heard == 1);

        // Ten clicks in two seconds: ten times heard, one write, a second after the last.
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

        // A slider dragged for a long time: written every five seconds at the latest, so little is ever at stake.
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

        // What must not be lost is written at once.
        written = config.Written;
        config.Save(300_000L);
        config.SaveNow();
        Check("saving: what must not wait is written at once, and nothing waits after", config.Written == written + 1 && !config.HasUnsaved() && !config.SaveWhenDue(400_000L));

        // The main window opening and closing: no write of its own, but not forgotten.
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

        // A change made during the unload's write, or right before: Flush writes whatever waits, changed a moment ago or not.
        config.Save(2_000_000L);
        config.Flush();
        Check("saving: unloading writes a change made a moment before", config.Written == written + 3 && !config.HasUnsaved());

        // The windows: opening and closing the main window writes nothing by itself; the pairs' saves are written at once.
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
        // What is in the file: exactly the names it had in 0.19.1 plus those added since, the bookkeeping of saving not among them.
        var config = new Configuration();
        config.Prepare();
        config.SetupFor("Aria Vale");
        config.Save(1000);
        config.SaveWithNext();
        var text = OpProbe.SerializeLikeDalamud(config);
        var names = Newtonsoft.Json.Linq.JObject.Parse(text).Properties().Select(property => property.Name).ToArray();
        string[] expected =
        [
            "$type", "Version", "WindowOpen", "GuideShown", "LastSeenVersion", "Enabled", "BlendTime", "PartyMode", "HandsEnabled", "ActsEnabled", "ActKey", "ActBothKey",
            "ServerBar", "ActRings", "ActsOnSelf", "AdultContent", "ToysEnabled", "ToyAddress", "ToyMost", "ToysPauseInCombat", "ToySettings",
            "IntimateMode", "IntimateLook", "IntimateShare", "IntimateKey", "RockWhenStill", "ClimaxBuildUp", "ClimaxTimer", "IntimateSounds", "IntimateVolume", "PlapSound", "MouthSound", "CumSound", "PlapFiles", "MouthFiles", "CumFiles", "LinkWith", "ShowGuides", "Setups", "ShareWithPairs",
            "AcceptFromPairs", "DebugSetups", "PreferOwn", "PairingEnabled", "AcceptPairRequests", "Findable", "AutoPair", "AutoPairSkip", "MailboxUrl", "Links",
            "DeviceSecret", "SceneNames", "Companions", "ShowCompanionsToPairs", "ShowPairsCompanions", "PairsCompanionsMost", "CompanionPaths", "WheelKey", "KeyBinds", "TestBone",
            "TestAmplitude", "TestPeriod", "BoneA", "BoneB", "AxisA", "AxisB", "ShowOverlay", "AxisLength", "SamplePoint", "LogStats", "WriteEarly",
        ];
        Check($"settings file: it holds the same {expected.Length - 1} settings as before (with intimate mode's five, 1.1's four, the sounds' eight and Touch myself), in the same order, and nothing of the bookkeeping of saving ({string.Join(", ", names.Except(expected).Concat(expected.Except(names)))})",
            names.SequenceEqual(expected));

        // Read back and written again, it is the same text: nothing is lost on the way, nothing added.
        var back = (Configuration)OpProbe.DeserializeLikeDalamud(text)!;
        back.Prepare();
        Check("settings file: read and written again, it is the same text", OpProbe.SerializeLikeDalamud(back) == text && !back.HasUnsaved());

        // A file with names this version does not have (taken out since, or from a later version) still loads, and
        // what it does know is kept. The old Hands switch is still read: whoever had it off keeps hands that hold nobody's.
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
            && loaded.MailboxUrl == "https://relay.example.org" && loaded.Links is [{ Name: "Mira Sol", Share: false, Created: 5 }]
            && friend is { Hugs: true } && friend.Spots is [{ Name: "Left shoulder", Enabled: true, Pet: true }]);
        Check("settings file: the old Hands switch is still read from it (off then: hands that hold nobody's now), and is on in the file from now",
            loaded.HandsEnabled && friend is { Holding: false } && !loaded.HasUnsaved());
    }

    private static void LogChecks()
    {
        // Thirty places found on a body are one line in the file, with every name in it; other lines stay as they are.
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

        // Through the file: the same line many times over is the line and a count, and nothing else is lost.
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
            written = File.ReadAllLines(Path.Combine(folder, "entwine.log"));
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
                // Somebody still holds it; the temp folder is cleaned by Windows.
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

        // Pairing looks at every player four times a second: the name is read from the game once per player.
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

        // Somebody else at the same place in the game's list: read anew, at once.
        var nym = Player(150, 0x1000_0999, 0x7000_0150, "Nym Ash", 73);
        var other = PairService.See(nym);
        Check("names: another player at the same place in the list is read anew, at once", other is { Name: "Nym Ash" } && other.Identity == "Nym Ash@73" && PairService.NamesRead - readBefore == 2);
        var moved = PairService.See(Player(150, 0x1000_0999, 0x7000_0AAA, "Nym Ash", 73));
        Check("names: the same number at another place in memory is read anew as well", moved.Name == "Nym Ash" && PairService.NamesRead - readBefore == 3);
        Check("names: back to the first player, their own name again", PairService.See(mira).Name == "Mira Sol" && PairService.See(mira).Identity == "Mira Sol@73");

        // A player whose name or world is not there yet is asked again every time, until it is.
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

        // The once-a-second search for scene characters that are away uses the same idea, for players only.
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
        // The work done ahead as the plugin loads: it makes a code, and compiles the windows' and pairing's code
        // without running any of it. Here from this thread, as the plugin does it from one of the pool.
        var packedBefore = ShareCode.Packed;
        var done = Warmup.Run(typeof(Plugin).Assembly);
        Check($"warm-up: it makes a setup code and makes {done.Compiled} pieces of code ready ({done.NotCompiled} could not be; {done.TotalMs:F0} ms here on {done.Threads} threads)",
            done.Compiled > 1000 && done.NotCompiled * 50 < done.Compiled && ShareCode.Packed - packedBefore <= 1 && done.Threads == Warmup.Threads);

        // On one thread or on several, every piece is made ready once, and a second time does no harm.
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

        // Started as the plugin starts it, it finishes by itself and says so in the log; a failure inside stays inside.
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
