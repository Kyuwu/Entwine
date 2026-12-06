using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Entwine.Companions;
using Entwine.Pairing;

namespace Entwine.Preview;

/// <summary>
/// The pairs' companions with two whole plugins put together, paired through the mailbox in memory. There is no game
/// to make a character in, so the side that shows them only notes them as out (CompanionService.PretendWorld) and the
/// side that has them says what would be out (PretendShared); everything between (the companion boxes, who reads
/// them, which show under which names, the switches, the cap, hiding, the owner going) is the plugin's own.
/// </summary>
internal static partial class PairingChecks
{
    private static readonly SharedCompanion LinaOut = new()
    {
        Name = "Lina Faye",
        CopyOfOwner = true,
        Mode = SharedMode.Following,
        Spot = 0,
        Look = PreviewLook(),
    };

    private static GameLook PreviewLook()
    {
        var look = new GameLook();
        (look.Customize[0], look.Customize[1], look.Customize[2], look.Customize[3], look.Customize[4]) = (4, 1, 1, 50, 8);
        look.Gear[1] = 6017;
        return look;
    }

    private static void PairCompanionScenario()
    {
        // Settings from before: both switches on, at most two, as for a new user; a number out of range is brought in.
        var settings = new Newtonsoft.Json.JsonSerializerSettings { TypeNameHandling = Newtonsoft.Json.TypeNameHandling.Objects, TypeNameAssemblyFormatHandling = Newtonsoft.Json.TypeNameAssemblyFormatHandling.Simple };
        var before = Newtonsoft.Json.JsonConvert.SerializeObject(new Configuration { Version = 10, PairingEnabled = true }, Newtonsoft.Json.Formatting.Indented, settings);
        var cut = System.Text.RegularExpressions.Regex.Replace(before, @"\s*""(ShowCompanionsToPairs|ShowPairsCompanions|PairsCompanionsMost)"": [^,\r\n]+,", string.Empty);
        var loaded = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(cut, settings)!;
        loaded.Prepare();
        Check("pairs' companions, settings: a file from before has both switches on and two at once, as a new user",
            !cut.Contains("ShowPairsCompanions") && loaded is { ShowCompanionsToPairs: true, ShowPairsCompanions: true, PairsCompanionsMost: 2, PairingEnabled: true, Version: 10 });
        var odd = new Configuration { PairsCompanionsMost = 40 };
        odd.Prepare();
        var none = new Configuration { PairsCompanionsMost = -3 };
        none.Prepare();
        Check("pairs' companions, settings: at most four, at least one", odd.PairsCompanionsMost == 4 && none.PairsCompanionsMost == 1);
        var chosen = new Configuration { ShowCompanionsToPairs = false, ShowPairsCompanions = false, PairsCompanionsMost = 3 };
        var back = Newtonsoft.Json.JsonConvert.DeserializeObject<Configuration>(Newtonsoft.Json.JsonConvert.SerializeObject(chosen, settings), settings)!;
        back.Prepare();
        Check("pairs' companions, settings: what was chosen survives being written to the file and read back", back is { ShowCompanionsToPairs: false, ShowPairsCompanions: false, PairsCompanionsMost: 3 });

        var aria = new FakeGame();
        aria.LogIn("Aria Vale");
        var mira = new FakeGame { Mailbox = aria.Mailbox };
        mira.LogIn("Mira Sol");
        var box = aria.Mailbox;
        var miraSeen = aria.Player("Mira Sol", MiraAt);
        var ariaSeen = mira.Player("Aria Vale", AriaAt);
        aria.Target = miraSeen;
        mira.Target = ariaSeen;
        aria.Config.PairingEnabled = mira.Config.PairingEnabled = true;

        // Aria's companions are out as she says; Mira's plugin has no game to make them in, and only notes them.
        var out1 = new List<SharedCompanion>();
        aria.Companions.PretendShared = () => out1;
        mira.Companions.PretendWorld = true;

        bool Run(Func<bool> done, int milliseconds = 5000) => Until(aria, mira, () =>
        {
            aria.Companions.Tick();
            mira.Companions.Tick();
            return done();
        }, milliseconds);

        Run(() => aria.Pairing.Running && mira.Pairing.Running, 1000);
        Check("pairs' companions: the two pair", Pair(aria, mira));
        var link = aria.Config.Links!.Single();
        var secret = link.SecretBytes()!;
        var ariasBox = PairCrypto.CompanionAddress(secret, aria.Identity);
        Run(() => false, 400);
        Check("pairs' companions: with none out, nothing about companions goes to the mailbox", box.Peek(MailKind.Box, ariasBox) == null && mira.Companions.PairCompanions().Count == 0);
        Check("pairs' companions: both switches start on, and at most two show at once",
            aria.Config is { ShowCompanionsToPairs: true, ShowPairsCompanions: true, PairsCompanionsMost: 2 } && mira.Config.ShowPairsCompanions);

        // Aria summons Lina: Mira's plugin shows her.
        out1.Add(LinaOut);
        Check("pairs' companions: one side summons a companion: the other side's plugin shows it",
            Run(() => mira.Companions.PairCompanions() is [{ Out: true, Row.Status: MirrorStatus.Shown }]));
        var lina = mira.Companions.PairCompanions().Single();
        Check("pairs' companions: by its own name, as Aria's, with its look by the game's numbers",
            lina is { Shown: "Lina Faye", Row: { Original: "Lina Faye", OwnerName: "Aria Vale", Owner: var owner, Modded: false } } && owner == aria.Identity
            && box.Peek(MailKind.Box, ariasBox) != null && mira.Pairing.Owners.Single().Companions is { Length: > 0 } said
            && CompanionShare.TryDecode(said, out var read, out _) && read.Companions.Single().Look!.Same(LinaOut.Look));
        Check("pairs' companions: Aria's own window shows no pair's companion", aria.Companions.PairCompanions().Count == 0);

        // Mira's sync plugin syncs her with Aria: Lina, a copy of Aria, wears what it gives Aria there.
        mira.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => new List<nint> { ariaSeen.Address };
        Check("pairs' companions: a copy of its owner, whom the pair's sync plugin syncs them with, wears what that sync plugin gives its owner",
            Run(() => mira.Companions.PairCompanions() is [{ Row.Modded: true }]));
        mira.SyncPlugins.Clear();
        Run(() => mira.Companions.PairCompanions() is [{ Row.Modded: false }]);

        // Mira switches pairs' companions off: gone, and the row says why; on again: back.
        mira.Config.ShowPairsCompanions = false;
        mira.Companions.AskReplan();
        Check("pairs' companions: switched off on the pair's side, it goes, and says why",
            Run(() => mira.Companions.PairCompanionsOut == 0 && mira.Companions.PairCompanions() is [{ Out: false, Row.Status: MirrorStatus.NotShown, Row.Why: var why }] && why.Contains("switched off")));
        mira.Config.ShowPairsCompanions = true;
        mira.Companions.AskReplan();
        Check("pairs' companions: switched on again, it is back", Run(() => mira.Companions.PairCompanionsOut == 1));

        // Three out, Mira shows at most two: the third waits, and says why.
        out1.Add(new SharedCompanion { Name = "Tali Moon", Mode = SharedMode.Staying, Anchored = true, At = new System.Numerics.Vector3(3f, 0f, 1f), Look = PreviewLook() });
        out1.Add(new SharedCompanion { Name = "Nym Tavi", Look = PreviewLook() });
        Check("pairs' companions: three out, at most two shown: two show",
            Run(() => mira.Companions.PairCompanionsOut == 2 && mira.Companions.PairCompanions().Count == 3));
        var third = mira.Companions.PairCompanions().Single(view => view.Row.Original == "Nym Tavi");
        Check("pairs' companions: the third does not, and says why", third is { Out: false, Row.Status: MirrorStatus.NotShown } && third.Row.Why.Contains("at most 2"));
        Check("pairs' companions: one staying is shown staying", mira.Companions.PairCompanions().Single(view => view.Row.Original == "Tali Moon") is { Out: true, Mode: CompanionMode.Staying });

        // Hide one: it goes, the third takes its room; Show: it is back, and the third waits again.
        mira.Companions.AskHideMirror(lina.Row.Key, true);
        Check("pairs' companions: hidden, it goes, and the one that waited takes its room",
            Run(() => mira.Companions.PairCompanions() is var views && views.Single(view => view.Row.Original == "Lina Faye").Row.Status == MirrorStatus.Hidden
                                                         && views.Single(view => view.Row.Original == "Nym Tavi").Out));
        mira.Companions.AskHideMirror(lina.Row.Key, false);
        Check("pairs' companions: shown again, it is back",
            Run(() => mira.Companions.PairCompanions().Single(view => view.Row.Original == "Lina Faye").Out && !mira.Companions.PairCompanions().Single(view => view.Row.Original == "Nym Tavi").Out));

        // Mira allows three.
        mira.Config.PairsCompanionsMost = 3;
        mira.Companions.AskReplan();
        Check("pairs' companions: three allowed, all three show", Run(() => mira.Companions.PairCompanionsOut == 3));
        mira.Config.PairsCompanionsMost = 2;
        mira.Companions.AskReplan();
        Run(() => mira.Companions.PairCompanionsOut == 2);

        // Aria dismisses two of them: they go from Mira's screen.
        out1.RemoveAll(companion => companion.Name != "Lina Faye");
        Check("pairs' companions: dismissed on the owner's side, they go from the pair's screen",
            Run(() => mira.Companions.PairCompanions() is [{ Out: true, Row.Original: "Lina Faye" }]));

        // Aria walks off: Lina goes with her; back in sight, she comes back.
        mira.Players.Clear();
        Check("pairs' companions: its owner out of sight, it goes at once", Run(() => mira.Companions.PairCompanionsOut == 0 && mira.Companions.PairCompanions().Count == 0));
        mira.Players.Add(ariaSeen);
        Check("pairs' companions: its owner in sight again and it still out, it comes back", Run(() => mira.Companions.PairCompanionsOut == 1));

        // Aria stops letting pairs see her companions: Mira's plugin is told none is out.
        aria.Config.ShowCompanionsToPairs = false;
        Check("pairs' companions: the owner's own switch off, the pair sees none", Run(() => mira.Companions.PairCompanionsOut == 0 && mira.Companions.PairCompanions().Count == 0));
        aria.Config.ShowCompanionsToPairs = true;
        Check("pairs' companions: on again, it is back", Run(() => mira.Companions.PairCompanionsOut == 1));

        // Aria pauses sharing with Mira: Mira is told none is out, as she gets no setup either.
        aria.Pairing.SetShare(link, false);
        Check("pairs' companions: a pair the owner shares nothing with sees none", Run(() => mira.Companions.PairCompanionsOut == 0));
        aria.Pairing.SetShare(link, true);
        Run(() => mira.Companions.PairCompanionsOut == 1);

        // Aria dismisses the last one: gone, and quiet after.
        out1.Clear();
        Check("pairs' companions: the last one dismissed, it goes", Run(() => mira.Companions.PairCompanionsOut == 0 && mira.Companions.PairCompanions().Count == 0));
        var puts = box.Puts;
        Run(() => false, 300);
        Check($"pairs' companions: none out, nothing more is written ({box.Puts - puts} writes)", box.Puts == puts);

        // Mira's own companion has Aria's companion's name: Aria's goes by another name on Mira's screen.
        mira.Config.Companions = [new CompanionConfig { Name = "Lina Faye" }];
        out1.Add(LinaOut);
        Check("pairs' companions: a name taken on the pair's screen: it goes by one made with its owner's name",
            Run(() => mira.Companions.PairCompanions() is [{ Out: true, Shown: "Lina Aria", Row.Original: "Lina Faye" }]));
        Check("pairs' companions: and the pair cannot give a companion of their own that name while it is there",
            mira.Companions.NameProblem(new CompanionConfig { Name = "Other One" }, "Lina Aria").Length > 0);
        out1.Clear();
        Run(() => mira.Companions.PairCompanionsOut == 0);

        aria.Pairing.Dispose();
        mira.Pairing.Dispose();
    }
}
