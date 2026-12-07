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

    /// <summary> Something shaped like Glamourer's text for a state: base64, with the characters a box's lock would spell out long. </summary>
    private static string PreviewState(int seed)
    {
        var bytes = new byte[1200];
        new Random(seed).NextBytes(bytes);
        return Convert.ToBase64String(bytes);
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
            !cut.Contains("ShowPairsCompanions") && loaded is { ShowCompanionsToPairs: true, ShowPairsCompanions: true, PairsCompanionsMost: 2, PairingEnabled: true } && loaded.Version == Configuration.CurrentVersion);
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

        // What Mira's own log says from here on (Aria's lines come in too; the checks look for Mira's), as she would read it.
        var heard = new List<string>();
        void Listen(string line)
        {
            lock (heard)
                heard.Add(line);
        }

        bool Heard(string part)
        {
            lock (heard)
                return heard.Exists(line => line.Contains(part, StringComparison.Ordinal));
        }

        FileLog.Heard += Listen;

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


        // Mira's Penumbra and Glamourer, as far as her plugin asks them: Aria's character has the collection Mira's
        // sync plugin made for her.
        var lightless = new Guid("6d6f6f6e-0000-4000-8000-0000000000a1");
        var assignAnswer = 0;
        var miraGlamourer = true;
        object? given = null;
        mira.Companions.Looks.PretendIpc = (name, args) =>
        {
            switch (name)
            {
                case "Penumbra.GetCollectionForObject.V5":
                    return (int)args[0]! == AriaAt ? (true, false, (lightless, "Lightless_Aria")) : (false, false, (Guid.Empty, string.Empty));
                case "Penumbra.AssignTemporaryCollection.V5":
                    return assignAnswer;
                case "Glamourer.ApplyState" when miraGlamourer:
                    given = args[0];
                    return 0;
                default:
                    return null;
            }
        };

        // Mira's sync plugin syncs her with Aria: Lina, a copy of Aria, wears what it gives Aria there.
        mira.SyncPlugins["LightlessSync.GetHandledAddresses"] = () => new List<nint> { ariaSeen.Address };
        Check("pairs' companions: a copy of its owner, whom the pair's sync plugin syncs them with, wears what that sync plugin gives its owner",
            Run(() => mira.Companions.PairCompanions() is [{ Row.Modded: true }]));
        Check("pairs' companions, mods: lent, and Mira's log says so with the collection's name",
            Run(() => Heard("Lina Faye wears Aria Vale's mods (collection \"Lightless_Aria\") (in the preview)")));

        // Penumbra says no: the log says why, in plain words.
        assignAnswer = 2;
        mira.Companions.AskHideMirror(lina.Row.Key, true);
        Run(() => mira.Companions.PairCompanionsOut == 0);
        mira.Companions.AskHideMirror(lina.Row.Key, false);
        Check("pairs' companions, mods: Penumbra refusing, Mira's log says why",
            Run(() => Heard("Aria Vale uses your own collection \"Lightless_Aria\" here, not a sync plugin's, so Lina Faye has no mods (in the preview)")));
        assignAnswer = 0;
        mira.SyncPlugins.Clear();
        Run(() => mira.Companions.PairCompanions() is [{ Row.Modded: false }]);
        Check("pairs' companions, mods: a copy of its owner whom no sync plugin dresses here says so",
            Heard("a copy of Aria Vale, but no sync plugin of yours dresses Aria Vale here, so no mods"));

        // Where Lina came to rest on Aria's screen travels, with where Aria stood then.
        var resting = LinaOut with { Rest = true, RestAt = new System.Numerics.Vector3(2.4f, 0f, 1.1f), RestFacing = 0.8f, RestOwnerAt = new System.Numerics.Vector3(1.2f, 0f, 1.6f) };
        out1[0] = resting;
        Check("pairs' companions, resting spot: where it came to rest on its owner's screen reaches the pair, with where its owner stood",
            Run(() => mira.Pairing.Owners.SingleOrDefault()?.Companions is { } text && CompanionShare.TryDecode(text, out var said, out _)
                      && said.Companions.Single() is { Rest: true } rest && System.Numerics.Vector3.Distance(rest.RestAt, resting.RestAt) < 0.01f
                      && System.Numerics.Vector3.Distance(rest.RestOwnerAt, resting.RestOwnerAt) < 0.01f && MathF.Abs(rest.RestFacing - 0.8f) < 0.02f));

        // Lina's exact look as Glamourer has it on Aria's screen: into its look box, out at Mira's, onto Lina there.
        var state = PreviewState(1);
        aria.Companions.PretendLooks = () => [LookBox.ToBox(state), string.Empty, string.Empty, string.Empty];
        out1[0] = resting with { LookHash = LookBox.Hash(state), LookSlot = 0, LookLength = (ushort)state.Length };
        Check("pairs' companions, exact look: it travels in a look box of its own and Mira's Glamourer gets it exactly",
            Run(() => given is string got && got == state) && box.Peek(MailKind.Box, PairCrypto.LookAddress(secret, aria.Identity, 0)) != null);
        Check("pairs' companions, exact look: Mira's log says so", Heard("Lina Faye wears its exact Glamourer look, as on Aria Vale's screen (in the preview)"));

        // Without Glamourer on Mira's side: the plain look stays, and the log says why.
        miraGlamourer = false;
        var state2 = PreviewState(2);
        aria.Companions.PretendLooks = () => [LookBox.ToBox(state2), string.Empty, string.Empty, string.Empty];
        out1[0] = resting with { LookHash = LookBox.Hash(state2), LookSlot = 0, LookLength = (ushort)state2.Length };
        Check("pairs' companions, exact look: without Glamourer on the pair's side the plain look stays, and the log says so",
            Run(() => Heard("Glamourer is not there, so Lina Faye keeps its plain look (in the preview)")));

        // Aria's side sends no exact look (Glamourer missing there, or the look too big): Lina still shows, with the plain look.
        aria.Companions.PretendLooks = () => [string.Empty, string.Empty, string.Empty, string.Empty];
        out1[0] = LinaOut;
        Check("pairs' companions, exact look: none sent, the companion still shows with its plain look",
            Run(() => mira.Pairing.Owners.SingleOrDefault()?.Companions is { } text && CompanionShare.TryDecode(text, out var said, out _) && said.Companions.Single().LookHash == 0)
            && mira.Companions.PairCompanions() is [{ Out: true }]);
        FileLog.Heard -= Listen;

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
