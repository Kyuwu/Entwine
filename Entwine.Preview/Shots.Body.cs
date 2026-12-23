using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> The Body tab: the first question, what the user does with the role's line, Fine-tune with the parts the body has, Reset everything with Undo, the jiggle, faces and speed moved here, and the backup and every setting in Settings, Help and fixes. </summary>
    private static int BodyShots()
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
            Console.WriteLine($"FAIL  body: {name}");
        }

        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        List<string> Rows(Window window) => RowsOf(window, new Vector2(900, 2600)).Select(r => r.Label).ToList();
        PartsEditor.BodySeen Look(Window window, string? shot = null, Vector2? size = null)
        {
            var seen = new PartsEditor.BodySeen();
            PartsEditor.Seen = seen;
            if (shot != null)
                Shoot(shot, window, size ?? new Vector2(470, 760));
            else
                RowsOf(window, size ?? new Vector2(470, 760));
            PartsEditor.Seen = null;
            return seen;
        }

        var game = Populated();
        var config = game.Config;
        var mine = config.SetupFor("Aria Vale");
        var main = new MainWindow(game.Plugin);
        var parts = (PartsEditor)typeof(MainWindow).GetField("parts", Private)!.GetValue(main)!;
        var fineTune = typeof(PartsEditor).GetField("fineTune", Private)!;
        var adjusting = typeof(PartsEditor).GetField("adjusting", Private)!;
        main.Show(MainWindow.Tab.Body);

        // The first time with adult content on: one question, picked for the body, and Done.
        var first = Look(main, "body-first-ask");
        Check($"the tab is called Body ({string.Join(", ", MainWindow.TabsSeen)})", MainWindow.TabsSeen.Contains("Body") && !MainWindow.TabsSeen.Contains("My character"));
        Check($"a new player is asked once what they do, picked for a body with only a penis (\"{first.Guess}\")",
            first.Asked && !first.RoleCard && first.Guess == "Picked for your body: Giver (penis).");
        Check("...with no Fine-tune and no parts until Done", !first.FineTune && first.Rows.Count == 0);

        // Alone, not in the scene (no pair close, no companion, no party mode): the body is still read, so the question has a pick.
        var alone = new FakeGame();
        alone.LogIn("Aria Vale");
        alone.Config.Enabled = true;
        alone.OwnBody = FakeCharacter.WithPlug(Vector3.Zero, 0f);
        var aloneMain = new MainWindow(alone.Plugin);
        aloneMain.Show(MainWindow.Tab.Body);
        var outside = Look(aloneMain, "body-first-ask-not-in-scene");
        Check($"not in the scene: the question still has a pick from the body (\"{outside.Guess}\")",
            alone.Deformer.Find("Aria Vale") == null && outside.Asked && outside.Guess == "Picked for your body: Giver (penis).");
        alone.OwnSmall = true;
        var outsideSmall = Look(aloneMain, "body-lalafell-not-in-scene", new Vector2(470, 900));
        Check("...a Lalafell not in the scene gets the Lalafell line, not the question", outsideSmall.NoAdultLine && !outsideSmall.Asked && !outsideSmall.RoleCard);
        var outsideRows = Rows(aloneMain);
        Check($"...and nothing for adults on its jiggle and face ({string.Join(", ", outsideRows)})",
            outsideRows.Contains("Softness") && outsideRows.Contains("Resting face") && !outsideRows.Contains("When moving") && !outsideRows.Contains("On thrusts") && !outsideRows.Contains("While it goes on"));
        (alone.OwnSmall, alone.OwnBody) = (false, null);
        var noBody = Look(aloneMain);
        Check($"...and with no body drawn yet, a line that waits for it (\"{noBody.Guess}\")", noBody.Asked && noBody.Guess == "Waiting for your body to show.");

        PlayRoles.Choose(mine, PlayRole.Give);
        var role = Look(main, "body-role");
        Check($"after Done: What I do with the role's line, for this body only (\"{role.RoleLine}\")", role.RoleCard && !role.Asked && role.RoleLine == "You go into others with your penis.");
        Check($"...what is going on right now (\"{role.RightNow}\"), no warnings ({string.Join(" / ", role.Warnings)})", role.RightNow.Length > 0 && role.Warnings.Count == 0);
        Check("...and Fine-tune closed as it comes", !role.FineTune && role.Rows.Count == 0);
        var rows = Rows(main);
        string[] gone = ["Everything", "Hands only", "Nothing", "Moves with the body", "Keeps on", "Copy code", "Paste code", "Every setting"];
        Check($"no presets, no Copy or Paste code, no Every setting on Body ({string.Join(", ", rows)})", !Array.Exists(gone, rows.Contains));
        string[] here = ["When moving", "On thrusts", "Softness", "Resting face", "While it goes on", "At the climax", "Animation speed"];
        Check($"Body has the jiggle (when moving, on thrusts, softness), every face and the speed ({string.Join(", ", here.Where(r => !rows.Contains(r)))} missing)",
            Array.TrueForAll(here, rows.Contains) && rows.IndexOf("Softness") < rows.IndexOf("Resting face") && rows.IndexOf("At the climax") < rows.IndexOf("Animation speed"));

        // Just touch: the line says nothing goes in.
        PartTemplates.SetRole(mine, PlayRole.Touch);
        foreach (var (picked, shot) in new[] { (PlayRole.Receive, "body-role-receive"), (PlayRole.Both, "body-role-both") })
        {
            PartTemplates.SetRole(mine, picked);
            Look(main, shot);
        }

        PartTemplates.SetRole(mine, PlayRole.Touch);
        var touch = Look(main, "body-role-touch");
        Check($"Just touch: \"{touch.RoleLine}\"", touch.RoleLine == "Hands, hugs and petting. Nothing goes in.");
        PartTemplates.SetRole(mine, PlayRole.Give);

        // Fine-tune open: the parts by what they do, only what the body has.
        fineTune.SetValue(parts, true);
        var tune = Look(main, "body-fine-tune", new Vector2(470, 1200));
        Check($"Fine-tune: the penis, the two oral parts and the hands, nothing the body lacks ({string.Join(", ", tune.Rows)})",
            tune.FineTune && tune.Rows.SequenceEqual(["Penis", "Penis in my mouth", "My tongue in them", "Right hand", "Left hand"]));
        Check($"...the oral parts under As receiver, grey on Giver ({string.Join(" / ", tune.GroupLines)})", tune.GroupLines.SequenceEqual(["As receiver: Off while you are only a Giver."]));
        Check("...and both picked for a new character", PartTemplates.MouthTakes(mine) && PartTemplates.TongueGives(mine) && !PartTemplates.IsOn(mine, PartTemplates.Mouth));
        Check($"...the parts the body lacks named in one line (\"{tune.Missing}\")", tune.Missing == "Not on this body: vagina, anus.");
        Check($"...a link to add a part from a mod, Reset everything, and the way to the backup ({string.Join(", ", tune.Buttons)})",
            tune.Buttons.Contains("+ Add a part from a mod (strap-on, tail, toy, extra arm)") && tune.Buttons.Contains("Reset everything") && tune.Buttons.Contains("Back up and more"));

        // A part from a mod the role leaves out: the role stays, and Switch to Both is offered.
        var added = typeof(PartsEditor).GetMethod("Added", Private)!;
        var grip = PartTemplates.SocketOn("j_te_l", "Grip");
        mine.Sockets = new List<SocketSetup>(mine.Sockets ?? []) { grip };
        added.Invoke(parts, [mine, grip]);
        var offered = Look(main, "body-added-offer-both", new Vector2(470, 1300));
        Check($"adding a socket from a mod on Giver keeps Giver (\"{offered.Message}\")",
            mine.Role == PlayRole.Give && offered.Message == "Added. It works when you pick Receiver or Both." && PartTemplates.IsWanted(grip) && !grip.Enabled);
        Check($"...and offers Switch to Both ({string.Join(", ", offered.Buttons)})", offered.Buttons.Contains("Switch to Both"));
        PartTemplates.SetRole(mine, PlayRole.Both);
        Check("...gone once the role is Both", grip.Enabled && !Look(main).Buttons.Contains("Switch to Both"));
        mine.Sockets = mine.Sockets!.Where(s => !ReferenceEquals(s, grip)).ToList();
        PartTemplates.SetRole(mine, PlayRole.Give);
        parts.Reset();

        // Adjusting a hand: player words, no axes letters.
        var rightHand = mine.Hands!.First(hand => hand.Template == PartTemplates.RightHand);
        adjusting.SetValue(parts, rightHand);
        PartsEditor.MeetSeen = string.Empty;
        Shoot("body-adjust-hand", main, new Vector2(470, 1300));
        Check($"Adjust on a hand: \"Where it meets\" with up, left and forward (\"{PartsEditor.MeetSeen}\")",
            PartsEditor.MeetSeen == "Where it meets" && PartsEditor.MeetAxes.SequenceEqual(["Up / down", "Left / right", "Forward / back"]));
        adjusting.SetValue(parts, null);

        // Reset everything: asked once more, then Undo.
        typeof(PartsEditor).GetField("resetAsked", Private)!.SetValue(parts, Environment.TickCount64);
        var ask = Look(main, "body-reset-ask", new Vector2(470, 1200));
        Check("Reset everything asks once more", ask.Buttons.Contains("Really reset?") && !ask.Buttons.Contains("Reset everything"));
        mine.HeldFace = Expressions.All[0].Id;
        mine.AnimSpeed = 0.7f;
        typeof(PartsEditor).GetMethod("Remember", Private)!.Invoke(parts, [mine, "Reset."]);
        PartsEditor.ResetToDefaults(config, mine);
        typeof(PartsEditor).GetField("resetAsked", Private)!.SetValue(parts, 0L);
        var reset = Look(main, "body-reset-undo", new Vector2(470, 1200));
        Check("...after Yes everything is back to how it comes, and Undo is offered", reset.Buttons.Contains("Undo") && mine.HeldFace.Length == 0 && mine.Role == PlayRole.Unset && Math.Abs(mine.AnimSpeed - 1f) < 1e-4f);
        typeof(PartsEditor).GetMethod("Undo", Private)!.Invoke(parts, [mine]);
        Check("...and Undo puts it all back", mine.HeldFace == Expressions.All[0].Id && mine.Role == PlayRole.Give && Math.Abs(mine.AnimSpeed - 0.7f) < 1e-4f);
        (mine.HeldFace, mine.AnimSpeed) = (Expressions.None, 1f);
        fineTune.SetValue(parts, false);

        // Once after the update: what was picked from the old setup, which had no oral parts on.
        PartTemplates.SetMouthTakes(mine, false);
        PartTemplates.SetTongueGives(mine, false);
        PartTemplates.SetRole(mine, PlayRole.Both);
        mine.RoleGuessed = true;
        var guessed = Look(main, "body-guessed");
        Check($"after the update, one line on what was picked; on a body with only a penis it says Both works as Giver, and offers that first (\"{guessed.GuessedLine}\")",
            guessed.GuessLine && guessed.GuessedLine == "From your old setup, we picked Both. Your body has no vagina or anus, so it works as Giver.");
        Check($"...and the role line under it says what Both changes on this body (\"{guessed.RoleLine}\")",
            guessed.RoleLine == "You go into others with your penis. This body has no vagina or anus, so it is the same as Giver.");
        PartTemplates.SetRole(mine, PlayRole.Give);
        Check("...gone after any press", !mine.RoleGuessed && !Look(main).GuessLine);

        // Somebody who only gives on a body with nothing to give with: the receiving parts greyed with a line, and a warning.
        var brio = Editing(game.Plugin, "Brio Two");
        var brioParts = typeof(MainWindow).GetField("parts", Private)!.GetValue(brio)!;
        var brioSetup = config.SetupFor("Brio Two");
        PartTemplates.SetRole(brioSetup, PlayRole.Give);
        PartTemplates.SetTongueGives(brioSetup, false);
        fineTune.SetValue(brioParts, true);
        var giver = Look(brio, "body-others-give-only", new Vector2(470, 1200));
        Check($"another character who only gives: the receiving group says it is off ({string.Join(" / ", giver.GroupLines)})",
            giver.GroupLines.Contains("As receiver: Off while it is only a Giver.") && giver.Rows.Contains("Vagina") && giver.Rows.Contains("Anus"));
        Check($"...in its own words, and not claiming it goes into others with nothing to go in with (\"{giver.RoleLine}\", \"{giver.RightNow}\")", giver.RoleLine == "It has nothing to go into others with yet." && !giver.RightNow.Contains("your", StringComparison.Ordinal));
        Check($"...no penis on its body: named, and a warning that there is nothing to give with ({string.Join(" / ", giver.Warnings)})",
            giver.Missing == "Not on this body: penis." && giver.Warnings.Contains("Nothing to give with. Add a part from a mod under Fine-tune."));
        // Only receiving with nothing to take in: the line says so, and a warning says how to fix it.
        PartTemplates.SetRole(brioSetup, PlayRole.Receive);
        var wantedBefore = (PartTemplates.IsWanted(brioSetup, PartTemplates.Vagina), PartTemplates.IsWanted(brioSetup, PartTemplates.Anus), PartTemplates.MouthTakes(brioSetup));
        PartTemplates.Set(brioSetup, PartTemplates.Vagina, false);
        PartTemplates.Set(brioSetup, PartTemplates.Anus, false);
        PartTemplates.SetMouthTakes(brioSetup, false);
        var taker = Look(brio, "body-others-receive-nothing", new Vector2(470, 1200));
        Check($"another character who only receives with nothing on to take in: the line says so (\"{taker.RoleLine}\") with a warning ({string.Join(" / ", taker.Warnings)})",
            taker.RoleLine == "Nothing can go into it yet." && taker.Warnings.Contains("Nothing to take in. Switch on Penis in the mouth under Fine-tune, or add a part from a mod."));
        PartTemplates.Set(brioSetup, PartTemplates.Vagina, wantedBefore.Item1);
        PartTemplates.Set(brioSetup, PartTemplates.Anus, wantedBefore.Item2);
        PartTemplates.SetMouthTakes(brioSetup, wantedBefore.Item3);
        PartTemplates.SetTongueGives(brioSetup, true);
        PartTemplates.SetRole(brioSetup, PlayRole.Unset);
        fineTune.SetValue(brioParts, false);

        // Who is edited is one name for every window of the plugin: back to the user's own for what follows.
        game.Plugin.EditingWho = string.Empty;

        // Adult content off: only the jiggle, the face and the speed, and Fine-tune for the hands.
        config.AdultContent = false;
        var everyday = Look(main, "body-everyday", new Vector2(470, 900));
        var plain = Rows(main);
        Check("adult content off: no role card and no question", !everyday.RoleCard && !everyday.Asked);
        Check($"...Jiggle, Face and Speed ({string.Join(", ", plain)})",
            plain.Contains("When moving") && plain.Contains("Softness") && plain.Contains("Resting face") && plain.Contains("Animation speed")
            && !plain.Contains("On thrusts") && !plain.Contains("While it goes on") && !plain.Contains("At the climax"));
        fineTune.SetValue(parts, true);
        var everydayTune = Look(main, "body-everyday-fine-tune", new Vector2(470, 1100));
        Check($"...and under Fine-tune only the hands ({string.Join(", ", everydayTune.Rows)})",
            everydayTune.Rows.SequenceEqual(["Right hand", "Left hand"]) && everydayTune.Buttons.Contains("+ Add a part from a mod (extra arm)"));
        fineTune.SetValue(parts, false);
        config.AdultContent = true;

        // A Lalafell: no adult part of Body at all.
        var member = game.Deformer.Find("Aria Vale")!;
        member.Runtime.NoAdult = true;
        var small = Look(main, "body-lalafell", new Vector2(470, 900));
        var smallRows = Rows(main);
        Check("a Lalafell: one line instead of the role", small.NoAdultLine && !small.RoleCard && !small.Asked);
        Check($"...softness and the resting face, nothing for adults ({string.Join(", ", smallRows)})",
            smallRows.Contains("Softness") && smallRows.Contains("Resting face") && !smallRows.Contains("When moving") && !smallRows.Contains("While it goes on") && !smallRows.Contains("On thrusts"));
        member.Runtime.NoAdult = false;

        // What moved off Touch and Intimate.
        main.Show(MainWindow.Tab.Touch);
        var onTouch = Rows(main);
        string[] notTouch = ["Animation speed", "Moves with the body", "When moving", "How soft", "Softness", "Keeps on", "Resting face"];
        Check($"Touch has no speed, jiggle or face any more ({string.Join(", ", onTouch.Where(notTouch.Contains))})", !Array.Exists(notTouch, onTouch.Contains));
        main.Show(MainWindow.Tab.Intimate);
        var onIntimate = Rows(main);
        string[] notIntimate = ["Face", "Jiggle", "Climax face", "Mouth face", "While it goes on", "At the climax", "Face strength"];
        Check($"Intimate has no faces or jiggle any more ({string.Join(", ", onIntimate.Where(notIntimate.Contains))})", !Array.Exists(notIntimate, onIntimate.Contains));
        main.Show(MainWindow.Tab.Body);

        // Settings, Help and fixes: the backup, and every setting under Developer tools.
        var settings = new SettingsWindow(game.Plugin);
        SettingsWindow.SetupCardSeenOn = true;
        SetPage(settings, SettingsWindow.Page.Tools, "Brio Two");
        Shoot("settings-tools-setup", settings, new Vector2(800, 900));
        Check($"Settings, Help and fixes: back up and restore the user's own setup (\"{SettingsWindow.SetupCardSeen}\")", SettingsWindow.SetupCardSeen == "Aria Vale: Copy code, Paste code");
        settings.ShowSetupTools("Brio Two");
        Shoot("settings-tools-setup-advanced", settings, new Vector2(800, 1600));
        Check($"...Back up and more opens the backup on that character, the Advanced part editor still closed (\"{SettingsWindow.SetupCardSeen}\")",
            SettingsWindow.SetupCardSeen == "Brio Two: Copy code, Paste code");
        SettingsWindow.SetupCardSeenOn = false;

        // The setups go to pairs as before: a field an older Entwine does not know is skipped.
        var code = ShareCode.Encode(mine);
        Check("the setup still decodes after all this", ShareCode.TryDecode(code, out var back, out _) && back.Role == mine.Role);

        Console.WriteLine($"body: {passed} passed, {failed} failed");
        return failed;
    }
}
