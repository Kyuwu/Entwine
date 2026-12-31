using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Tests;
using Newtonsoft.Json;

namespace Entwine.Preview;

/// <summary> Companions checked with the whole plugin put together, as far as that goes without the game. </summary>
internal static partial class PairingChecks
{
    private static void CompanionScenario()
    {
        var theirs = CharacterSetup.CreateDefault("Brio Two");
        theirs.Sanitize();
        theirs.Hugs = true;
        var mine = CharacterSetup.CreateOpen("Aria Vale");
        mine.Sanitize();
        var old = new Configuration
        {
            Version = 7,
            Enabled = true,
            AdultContent = true,
            DebugSetups = true,
            PartyMode = true,
            GuideShown = true,
            Setups = [mine, theirs],
            SceneNames = ["Aria Vale", "Brio Two"],
            PreferOwn = ["Brio Two"],
        };
        var handsBefore = theirs.Hands!.Count;
        var spotsBefore = mine.Spots!.Count;
        old.Prepare();
        Check("companions, settings: settings from before companions are brought to the new version", old.Version == Configuration.CurrentVersion && Configuration.CurrentVersion >= 10);
        Check("companions, settings: and have no companions, as an empty list", old.Companions is { Count: 0 });
        Check("companions, settings: every switch is as it was",
            old is { Enabled: true, AdultContent: true, DebugSetups: true, PartyMode: true, GuideShown: true, HandsEnabled: true });
        Check("companions, settings: the setups made by hand are the same ones, untouched",
            old.Setups is { Count: 2 } && ReferenceEquals(old.Setups[0], mine) && ReferenceEquals(old.Setups[1], theirs) && theirs.Hugs
            && theirs.Hands.Count == handsBefore && mine.Spots.Count == spotsBefore);
        Check("companions, settings: the scene and who is set up by hand all the same are remembered as before",
            old.SceneNames!.SequenceEqual(["Aria Vale", "Brio Two"]) && old.PreferOwn!.SequenceEqual(["Brio Two"]));

        var off = new Configuration { Version = 7, DebugSetups = false, Setups = [theirs] };
        off.Prepare();
        Check("companions, settings: setting up by hand stays off where it was off, and the setup stays saved", !off.DebugSetups && off.Setups!.Count == 1);

        var fresh = new Configuration();
        fresh.Prepare();
        Check("companions, settings: a new user has no companions", fresh.Companions is { Count: 0 } && fresh.Version == Configuration.CurrentVersion);

        var partial = new CharacterSetup { Name = "Partial" };
        PartTemplates.SetAllow(partial, PartTemplates.Waist, Allow.Pet, true);
        var fromTen = new Configuration { Version = 10, Setups = [partial] };
        fromTen.Prepare();
        var upgraded = fromTen.Setups![0];
        Check("settings: from version 10, a place that allowed only petting allows resting and holding too",
            PartTemplates.Allows(upgraded, PartTemplates.Waist, Allow.Rest) && PartTemplates.Allows(upgraded, PartTemplates.Waist, Allow.Grab) && PartTemplates.Allows(upgraded, PartTemplates.Waist, Allow.Pet));
        Check("settings: and a place that allowed nothing stays off", !PartTemplates.IsOffered(upgraded, PartTemplates.Head));

        old.Companions = [new CompanionConfig { Name = "Lina Faye" }];
        old.Prepare();
        old.Prepare();
        Check("companions, settings: preparing settings again keeps the companions there are", old.Companions is { Count: 1 } && old.Companions[0].Name == "Lina Faye");

        var design = Guid.NewGuid();
        var messy = new Configuration
        {
            Version = 8,
            Companions =
            [
                new CompanionConfig { Name = "Lina Faye", Look = CompanionLook.Design, Design = design, DesignName = "Summer dress", Follows = false, Mirrors = true, Emote = 16 },
                null!,
                new CompanionConfig { Name = "lina faye" },
                new CompanionConfig { Name = "X Y" },
                new CompanionConfig { Name = "Tali Moon", Collection = (CompanionCollection)40 },
            ],
        };
        messy.Prepare();
        Check("companions, settings: a saved list loses its empty entries, doubles and names that are none",
            messy.Companions is { Count: 2 } && messy.Companions[0].Name == "Lina Faye" && messy.Companions[1] is { Name: "Tali Moon", Collection: CompanionCollection.Mine });
        Check("companions, settings: and keeps what was chosen for the others",
            messy.Companions![0] is { Look: CompanionLook.Design, DesignName: "Summer dress", Follows: false, Mirrors: true, Emote: 16 } && messy.Companions[0].Design == design);

        var settings = new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Objects, TypeNameAssemblyFormatHandling = TypeNameAssemblyFormatHandling.Simple };
        var text = JsonConvert.SerializeObject(messy, Formatting.Indented, settings);
        var read = JsonConvert.DeserializeObject<Configuration>(text, settings)!;
        read.Prepare();
        Check("companions, settings: companions survive being written to the file and read back",
            read.Companions is { Count: 2 } && read.Companions[0] is { Name: "Lina Faye", Look: CompanionLook.Design, DesignName: "Summer dress", Follows: false, Mirrors: true, Emote: 16 }
            && read.Companions[0].Design == design && read.Companions[1].Name == "Tali Moon");

        // The lips came in 1.8: a face open to touch has them allowed after the update, one that is not keeps them off.
        var lipless = new Configuration { Version = 16, Setups = [CharacterSetup.CreateOpen("Open Olive"), CharacterSetup.CreateOpen("Shy Sera")] };
        foreach (var setup in lipless.Setups)
            PartTemplates.SetOffered(setup, PartTemplates.Lips, false);
        PartTemplates.SetOffered(lipless.Setups[1], PartTemplates.Cheeks, false);
        lipless.Prepare();
        var (open, shy) = (PartTemplates.IsOffered(lipless.SavedSetup("Open Olive")!, PartTemplates.Lips), PartTemplates.IsOffered(lipless.SavedSetup("Shy Sera")!, PartTemplates.Lips));
        Check($"settings: from 1.7, the lips are allowed on a face that was open to touch ({open}) and nowhere else ({shy})", open && !shy);

        // Reset everything and Paste code take every setting of a setup, not only the ones from when they were written.
        var changed = CharacterSetup.CreateDefault("Copy Cat");
        var copied = CharacterSetup.CreateDefault("Copy Cat");
        var switches = typeof(CharacterSetup).GetProperties().Where(p => p is { CanRead: true, CanWrite: true } && (p.PropertyType == typeof(bool) || p.PropertyType == typeof(float))).ToList();
        foreach (var property in switches)
            property.SetValue(changed, property.PropertyType == typeof(bool) ? !(bool)property.GetValue(copied)! : (float)property.GetValue(copied)! * 0.5f + 0.125f);
        Windows.PartsEditor.CopyInto(changed, copied);
        var left = switches.Where(p => !Equals(p.GetValue(copied), p.GetValue(changed))).Select(p => p.Name).ToList();
        Check($"settings: Reset everything and Paste code take over every switch and slider of a setup but {string.Join(", ", left)}", left.All(name => name is "RoleGuessed" or "Watched" or "Adult"));

        var eight = new Configuration
        {
            Version = 8,
            Enabled = true,
            Companions =
            [
                new CompanionConfig { Name = "Lina Faye", Look = CompanionLook.Design, Design = design, DesignName = "Summer dress", Mirrors = true, Emote = 52 },
                new CompanionConfig { Name = "Tali Moon", Follows = false },
            ],
        };
        var eightText = JsonConvert.SerializeObject(eight, Formatting.Indented, settings);
        eightText = System.Text.RegularExpressions.Regex.Replace(eightText, @"\s*""(LooksAtMe|StandsInMe)"": [^,\r\n]+,", string.Empty);
        var fromEight = JsonConvert.DeserializeObject<Configuration>(eightText, settings)!;
        fromEight.Prepare();
        Check("companions, settings: companions saved before they could look at the user or stand in them are brought to the new version",
            !eightText.Contains("LooksAtMe") && !eightText.Contains("StandsInMe") && fromEight.Version == Configuration.CurrentVersion && fromEight is { Enabled: true } && fromEight.Companions is { Count: 2 });
        Check("companions, settings: and each looks at the user and does not stand in them, as a new one does",
            fromEight.Companions!.All(c => c is { LooksAtMe: CompanionGaze.Always, StandsInMe: false }));
        Check("companions, settings: with everything else of theirs as it was",
            fromEight.Companions![0] is { Name: "Lina Faye", Look: CompanionLook.Design, DesignName: "Summer dress", Mirrors: true, Emote: 52, Follows: true }
            && fromEight.Companions[0].Design == design && fromEight.Companions[1] is { Name: "Tali Moon", Follows: false, Look: CompanionLook.Me });

        fromEight.Companions[0].LooksAtMe = CompanionGaze.Always;
        fromEight.Companions[0].StandsInMe = true;
        fromEight.Companions[1].LooksAtMe = CompanionGaze.Never;
        var nineAgain = JsonConvert.DeserializeObject<Configuration>(JsonConvert.SerializeObject(fromEight, Formatting.Indented, settings), settings)!;
        nineAgain.Prepare();
        Check("companions, settings: \"looks at me\" and \"stands in me\" survive being written to the file and read back",
            nineAgain.Companions is { Count: 2 } && nineAgain.Companions[0] is { LooksAtMe: CompanionGaze.Always, StandsInMe: true } && nineAgain.Companions[1] is { LooksAtMe: CompanionGaze.Never, StandsInMe: false });

        var before = JsonConvert.SerializeObject(new Configuration { Version = 7, DebugSetups = true, Setups = [theirs] }, Formatting.Indented, settings);
        var cut = System.Text.RegularExpressions.Regex.Replace(before, "\\s*\"Companions\": null,", string.Empty);
        var loaded = JsonConvert.DeserializeObject<Configuration>(cut, settings)!;
        loaded.Prepare();
        Check("companions, settings: a file from before, without any list of companions, loads with none and with its setups",
            !cut.Contains("\"Companions\"") && loaded.Companions is { Count: 0 } && loaded.Version == Configuration.CurrentVersion && loaded is { DebugSetups: true } && loaded.Setups is { Count: 1 } && loaded.Setups[0].Name == "Brio Two");

        Check("what's new, settings: a new user has seen the version they start with", fresh.LastSeenVersion == Changelog.Running && fresh.LastSeenVersion.Length > 0
            && !Changelog.Due(Changelog.Versions, fresh.LastSeenVersion, Changelog.Running, adult: true));

        Check("what's new, settings: settings from before do not say what was seen", old.LastSeenVersion.Length == 0 && fromEight.LastSeenVersion.Length == 0 && loaded.LastSeenVersion.Length == 0);
        Check("what's new, settings: and so are shown what is new once, with the newest version as the new one",
            Changelog.Versions.Count > 0 && Changelog.Due(Changelog.Versions, old.LastSeenVersion, Changelog.Versions[0].Number, adult: true) && Changelog.Unseen(Changelog.Versions, old.LastSeenVersion) == 1);

        fromEight.LastSeenVersion = "0.13.0.0";
        var seenAgain = JsonConvert.DeserializeObject<Configuration>(JsonConvert.SerializeObject(fromEight, Formatting.Indented, settings), settings)!;
        seenAgain.Prepare();
        Check("what's new, settings: the version last looked at survives being written to the file and read back", seenAgain.LastSeenVersion == "0.13.0.0");
        var nothing = JsonConvert.DeserializeObject<Configuration>(JsonConvert.SerializeObject(fromEight, Formatting.Indented, settings).Replace("\"LastSeenVersion\": \"0.13.0.0\"", "\"LastSeenVersion\": null"), settings)!;
        nothing.Prepare();
        Check("what's new, settings: a file that says nothing there loads as not known", nothing.LastSeenVersion == string.Empty);

        var game = new FakeGame();
        game.LogIn("Aria Vale");
        game.Config.DebugSetups = false;
        var service = game.Companions;
        var made = service.New()!;
        Check("companions: a new companion gets a ready-made name that is a real one", made != null && CompanionNames.IsValid(made.Name) && made.Name != "Aria Vale");
        Check("companions: and its own parts, saved under its name, with every place to touch switched on",
            game.Config.SavedSetup(made!.Name) is { } parts && parts.Hands!.Count == 2 && PartTemplates.Spots.All(place => PartTemplates.IsOn(parts, place.Id) || (!place.Rests && PartTemplates.IsOffered(parts, place.Id))));
        Check("companions: it is in the settings", game.Config.Companions is { Count: 1 } && ReferenceEquals(game.Config.Companions[0], made));
        Check($"companions: a new one takes the user's own look, collection and body profile ({made.Look}, {made.Collection}, {made.Profile})", made is { Look: CompanionLook.Me, Collection: CompanionCollection.Mine, Profile: CompanionProfile.Mine });
        var second = service.New()!;
        Check("companions: the next one gets another name", second.Name != made.Name && game.Config.Companions!.Count == 2);

        Check("companions: it may not take the user's own name", service.NameProblem(made, "Aria Vale").Length > 0 && !service.Rename(made, "Aria Vale"));
        Check("companions: nor another companion's", service.NameProblem(made, second.Name).Length > 0 && !service.Rename(made, second.Name));
        Check("companions: nor something that is no name", service.NameProblem(made, "Lina").Length > 0 && !service.Rename(made, "Lina"));
        var partsBefore = game.Config.SavedSetup(made.Name)!;
        partsBefore.Hugs = true;
        var firstName = made.Name;
        Check("companions: it takes a name of its own", service.NameProblem(made, "Lina Faye").Length == 0 && service.Rename(made, "Lina Faye") && made.Name == "Lina Faye");
        Check("companions: and its parts move along under the new name",
            ReferenceEquals(game.Config.SavedSetup("Lina Faye"), partsBefore) && partsBefore.Name == "Lina Faye" && partsBefore.Hugs && game.Config.SavedSetup(firstName) == null);

        for (var i = 0; i < 20; i++)
            service.New();
        Check($"companions: no more than {CompanionConfig.MaxSaved} can be saved", game.Config.Companions!.Count == CompanionConfig.MaxSaved && service.New() == null);
        Check("companions: and every one has a name of its own",
            game.Config.Companions.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == CompanionConfig.MaxSaved && game.Config.Companions.All(c => CompanionNames.IsValid(c.Name)));

        try
        {
            ClientNames.Pretend = name => CompanionNames.IsValid(name, NameRule.OneWord) && name != "Banned";
            var chinese = new FakeGame();
            chinese.LogIn("\u5C0Fmoon\u661F");
            var there = chinese.Companions;
            var luna = there.New()!;
            Check($"companions, Chinese game: a new one gets a name of one word ({luna.Name})", CompanionNames.IsValid(luna.Name, NameRule.OneWord) && there.New()!.Name != luna.Name);
            Check("companions, Chinese game: two words are refused, and so is what the game itself refuses", there.NameProblem(luna, "Choco Choco").Contains("One word") && !there.Rename(luna, "Choco Choco")
                && there.NameProblem(luna, "Banned").Length > 0 && !there.Rename(luna, "Banned"));
            luna.Name = "Companion One";
            Check("companions, Chinese game: one that still has a name of two words can be given another", ClientNames.Problem(luna.Name).Contains("One word") && there.Rename(luna, "\u5C0F\u96EA") && luna.Name == "\u5C0F\u96EA");
        }
        finally
        {
            ClientNames.Pretend = null;
        }

        Check("companions: nobody is out, with no game to summon into", service.OutCount == 0 && !service.View(made).Out && !service.View(made).ComingBack);
        Check("companions: one that is not out has no look to complain about, is nobody's target and sits nowhere",
            service.View(made) is { LookProblem: "", Targeted: false, Seated: false, StandingIn: false });

        service.AskTarget(made);
        service.AskLookAgain(made);
        service.AskStayOrCome(made);
        service.AskStopEmote(made);
        service.AskPlay(made, new EmoteChoice(52, "Ground sit 1", 654, 653, true, PoseKind.Ground, 655));
        service.Tick();
        Check("companions: targeting, trying its look again, calling it or playing a pose on one that is not out does nothing at all",
            service.OutCount == 0 && !service.View(made).Out && service.View(made).Note.Length == 0 && game.Config.Companions!.Contains(made));

        var tabs = Entwine.Windows.MainMenu.Shown(null, null, adult: true).Select(item => item.ToString()).ToArray();
        Check($"companions: the main window's tabs are Overview, Touch, Body, Intimate, Animations, Companions, Pairs until the user changes them ({string.Join(", ", tabs)})", tabs.SequenceEqual(["Overview", "Touch", "Body", "Intimate", "Animations", "Companions", "Pairs"]));

        service.AskDelete(second);
        Check("companions: deleting waits for the game's next frame", game.Config.Companions.Contains(second));
        service.Tick();
        Check("companions: and then it is gone from the settings, its parts still saved",
            !game.Config.Companions!.Contains(second) && game.Config.Companions.Count == CompanionConfig.MaxSaved - 1 && game.Config.SavedSetup(second.Name) != null);

        var scene = new FakeGame();
        scene.LogIn("Aria Vale");
        scene.Config.DebugSetups = false;
        scene.Add("Aria Vale", FakeCharacter.WithPlug(default, 0f), SetupSource.Mine);
        var companion = scene.Add("Lina Faye", FakeCharacter.WithSockets(new System.Numerics.Vector3(0.5f, 0f, 0f), 0f), SetupSource.None);
        companion.Member.FromCompanion = true;
        var stranger = scene.Add("Brio Two", FakeCharacter.WithSockets(new System.Numerics.Vector3(-0.5f, 0f, 0f), 0f), SetupSource.None);
        var assign = typeof(Deformer).GetMethod("AssignSetups", BindingFlags.NonPublic | BindingFlags.Instance)!;
        lock (scene.Deformer.Gate)
            assign.Invoke(scene.Deformer, null);

        Check("companions, scene: with setting up by hand switched off, a companion still uses the setup made here under its name",
            companion.Member.Source == SetupSource.Debug && ReferenceEquals(companion.Member.Runtime.Setup, scene.Config.SavedSetup("Lina Faye")));
        Check("companions, scene: while anybody else without a setup takes no part", stranger.Member.Source == SetupSource.None && ReferenceEquals(stranger.Member.Runtime.Setup, stranger.Member.NoSetup));
        Check("companions, scene: a companion counts as added by the plugin, so it is not remembered as a character the user added", companion.Member.Automatic);

        var sent = CharacterSetup.CreateDefault("Lina Faye");
        sent.Sanitize();
        sent.Hands = [];
        var now = Environment.TickCount64;
        lock (scene.Deformer.Gate)
        {
            scene.Deformer.Pairs.Set(0, ShareCode.EncodeForPairs(sent), now, out _);
            scene.Deformer.Pairs.Settle(_ => (0UL + 77, "Lina Faye"), now);
            scene.Deformer.Links.Set(0, ShareCode.EncodeForPairs(sent), now, out _);
            scene.Deformer.Links.Settle(_ => (0UL + 77, "Lina Faye"), now);
            assign.Invoke(scene.Deformer, null);
        }

        Check("companions, scene: a setup somebody sends for a companion's name or place is never used for it",
            companion.Member.Source == SetupSource.Debug && companion.Member.Received == null && ReferenceEquals(companion.Member.Runtime.Setup, scene.Config.SavedSetup("Lina Faye"))
            && companion.Member.Runtime.Setup.Hands!.Count == 2);

        var shared = scene.Deformer.LocalCodeForPairs();
        var linked = scene.Deformer.LocalCodeForLinks();
        var plain = new FakeGame();
        plain.LogIn("Aria Vale");
        plain.Add("Aria Vale", FakeCharacter.WithPlug(default, 0f), SetupSource.Mine);
        Check("companions, scene: what a sync plugin and Entwine's own pairs get is the user's own setup, the same with a companion out as without",
            shared.Length > 0 && shared == plain.Deformer.LocalCodeForPairs() && linked == plain.Deformer.LocalCodeForLinks()
            && ShareCode.TryDecode(shared, out var decoded, out _) && decoded.Name != "Lina Faye");

        lock (scene.Deformer.Gate)
        {
            scene.Deformer.RemoveCompanion("Brio Two");
            scene.Deformer.RemoveCompanion("Aria Vale");
        }

        Check("companions, scene: dismissing never takes anybody out of the scene who is no companion", scene.Deformer.Scene.Count == 3);
        scene.Deformer.RemoveCompanion("Lina Faye");
        Check("companions, scene: a dismissed companion leaves the scene", scene.Deformer.Scene.Count == 2 && scene.Deformer.Find("Lina Faye") == null);
        Check("companions, scene: and is not kept out of it for next time", !scene.Deformer.LeftOutOfParty.Contains("Lina Faye"));
        Check("companions, scene: nor was it ever saved among the characters the user added", !(scene.Config.SceneNames ?? []).Contains("Lina Faye"));

        unsafe
        {
            Check("companions, scene: with nobody there, nobody plays an emote", scene.Deformer.EmoteOf(null).Kind == EmoteKind.None);
        }
    }
}
