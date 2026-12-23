using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> "How close others may get" on the Touch tab: each step clicked, exceptions made and taken back, and pictures of it. </summary>
    private static int PlacesChecks()
    {
        var (passed, failed) = (0, 0);
        void Check(string name, bool ok)
        {
            if (ok)
            {
                passed++;
                return;
            }

            failed++;
            Console.WriteLine($"FAIL  closeness: {name}");
        }

        var game = Populated();
        game.Config.AdultContent = true;
        var mine = game.Config.SetupFor("Aria Vale");
        PartTemplates.AllowEverywhere(mine);
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Touch);
        var size = new Vector2(470, 1060);
        Check("everything on, as it comes, is Intimate", ClosenessRules.Of(mine, adult: true) == Closeness.Intimate && ClosenessRules.Of(mine, adult: false) == Closeness.Cosy);

        var screen = new Screen(510, 1100, fonts);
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
                    main.PreDraw();
                    ImGui.SetNextWindowPos(new Vector2(20, 20));
                    ImGui.SetNextWindowSize(size);
                    ImGui.Begin(main.WindowName, main.Flags);
                    main.Draw();
                    ImGui.End();
                    main.PostDraw();
                });
            }
        }

        void Click(Vector2 at)
        {
            screen.Press(at);
            Frames(2);
            screen.Release();
            Frames(3);
        }

        Frames(8);
        Check($"four steps with adult content on ({PartsEditor.StepAt.Count})", PartsEditor.StepAt.Count == 4);
        for (var step = 0; step < 4; step++)
        {
            Click(PartsEditor.StepAt[step]);
            var picked = (Closeness)step;
            Check($"a click on {picked} switches on exactly its places, and their feet from Cosy on (\"{PartsEditor.ClosenessSeen}\")",
                PartTemplates.Spots.All(place => PartTemplates.IsOffered(mine, place.Id) == ClosenessRules.Allows(picked, place))
                && mine.FeetToo == (picked >= Closeness.Cosy) && ClosenessRules.Of(mine, adult: true) == picked);
        }

        Click(PartsEditor.StepAt[(int)Closeness.Cosy]);
        PartTemplates.SetOffered(mine, PartTemplates.Nose, false);
        Frames(2);
        Check($"one place off under Cosy is an exception, still Cosy ({string.Join(", ", PartsEditor.ExceptionAt.Keys)})",
            ClosenessRules.Of(mine, adult: true) == Closeness.Cosy && PartsEditor.ExceptionAt.Keys.SequenceEqual([PartTemplates.Nose]));
        Click(PartsEditor.ExceptionAt[PartTemplates.Nose]);
        Check("a click on the exception allows it again", PartTemplates.IsOffered(mine, PartTemplates.Nose) && PartsEditor.ExceptionAt.Count == 0);

        // More on the Intimate tab, scrolled down until its card is out of view: the card under it stays, so the page does not jump back.
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var panel = typeof(MainWindow).GetField("intimate", hidden)!.GetValue(main)!;
        var moreOf = typeof(IntimatePanel).GetField("more", hidden)!;
        moreOf.SetValue(panel, true);
        game.Config.IntimateMode = true;
        var tall = size;
        size = new Vector2(470, 420);
        main.Show(MainWindow.Tab.Intimate);
        Frames(6);
        for (var turn = 0; turn < 60; turn++)
        {
            screen.Wheel(new Vector2(250, 330), -3f);
            Frames(1);
        }

        var gone = 0;
        var moreShown = false;
        for (var frame = 0; frame < 20; frame++)
        {
            Ui.RowsSeen = [];
            Frames(1);
            gone += Ui.RowsSeen.Count == 0 ? 1 : 0;
            moreShown |= Ui.RowsSeen.Exists(row => row.Label == IntimatePanel.LeadUpRow);
            Ui.RowsSeen = null;
        }

        Check($"More, scrolled to the end: its card is out of view and the one under it stays ({gone} of 20 frames without it)", gone == 0 && !moreShown);
        size = tall;
        moreOf.SetValue(panel, false);
        main.Show(MainWindow.Tab.Touch);
        Frames(3);

        // A companion's Touch card has the mouse's tiles as the user's own card has, and Keep mouse on gives the mouse its hands. A character set up by hand has none of that.
        var editing = typeof(MainWindow).GetProperty("editing", hidden)!;
        List<PartsEditor.TouchTileSeen> TilesNow()
        {
            PartsEditor.TouchTilesSeen = [];
            Frames(1);
            var tiles = PartsEditor.TouchTilesSeen;
            PartsEditor.TouchTilesSeen = null;
            return tiles;
        }

        editing.SetValue(main, "Brio Two");
        Frames(3);
        Check("someone who is no companion has no tiles for the mouse", !TilesNow().Exists(tile => tile.Name == PartsEditor.KeepOnLabel));
        game.Config.Companions = [new Entwine.Companions.CompanionConfig { Name = "Brio Two" }];
        game.Plugin.Deformer.Find("Brio Two")!.FromCompanion = true;
        game.Config.Enabled = true;
        Frames(3);
        var its = TilesNow();
        var keep = its.Find(tile => tile.Name == PartsEditor.KeepOnLabel);
        var same = new[] { PartsEditor.KeepOnLabel, PartsEditor.StayTile, PartsEditor.LeanTile, PartsEditor.ThingsTile, "Hands", "Feet", "Auto", "Gentle", "Natural", "Firm" }.Where(name => !its.Exists(tile => tile.Name == name)).ToList();
        Click(keep == null ? Vector2.Zero : (keep.Min + keep.Max) * 0.5f);
        var given = game.Plugin.Acts.PlayAs;
        Check($"a companion's Touch card has the mouse's tiles as one's own has (missing: {(same.Count == 0 ? "none" : string.Join(", ", same))}), \"{keep?.Words}\", and a click gives the mouse its hands (\"{given}\")",
            same.Count == 0 && keep is { On: false, Words: "with Brio's hands" } && given == "Brio Two" && !game.Plugin.Acts.KeepOn && TilesNow().Find(tile => tile.Name == PartsEditor.KeepOnLabel) is { On: true });
        screen.Save(System.IO.Path.Combine(output, "touch-companion-mouse.png"));
        Click((keep!.Min + keep.Max) * 0.5f);
        Check("pressed again the mouse has the user's own hands", game.Plugin.Acts.PlayAs.Length == 0);
        game.Plugin.Deformer.Find("Brio Two")!.FromCompanion = false;
        game.Config.Companions = [];
        editing.SetValue(main, string.Empty);
        Frames(3);

        // Add someone, under the cards on Overview: the button opens its menu, and who is picked can be set up at once.
        main.Show(MainWindow.Tab.Overview);
        var seen = MainWindow.OverviewSeenNow = new MainWindow.OverviewSeen();
        Frames(3);
        Click(seen.AddAt);
        var open = ImGui.IsPopupOpen(string.Empty, ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel);
        Check($"Add someone is on Overview, and a click opens its menu (at {seen.AddAt})", seen.AddAt != Vector2.Zero && open);
        screen.Save(System.IO.Path.Combine(output, "overview-add-someone.png"));
        MainWindow.OverviewSeenNow = null;

        game.Config.DebugSetups = false;
        var stranger = Stand.Make<Dalamud.Game.ClientState.Objects.Types.IGameObject>((method, _) => method.Name switch
        {
            "get_ObjectIndex" => (ushort)77,
            "get_GameObjectId" => 7700UL,
            "get_Name" => (Dalamud.Game.Text.SeStringHandling.SeString)"Tess Newcomer",
            _ => null,
        });
        var said = MainWindow.AddByHand(game.Config, game.Plugin.Deformer, stranger);
        // In the game the next frame hands out the setups; here, adding them once more does.
        game.Plugin.Deformer.Add(stranger);
        Check($"someone without Entwine, added: in, with a setup of the user's own making (\"{said}\", {game.Plugin.Deformer.Find("Tess Newcomer")?.Source})",
            said.Length == 0 && game.Config.DebugSetups && game.Plugin.Deformer.Find("Tess Newcomer")?.Source == Entwine.Pairs.SetupSource.Debug);
        game.Plugin.Deformer.Remove(game.Plugin.Deformer.Find("Tess Newcomer")!);

        var before = game.Plugin.Deformer.Scene.Count;
        var copy = Stand.Make<Dalamud.Game.ClientState.Objects.Types.IGameObject>((method, _) => method.Name switch
        {
            "get_ObjectIndex" => (ushort)210,
            "get_GameObjectId" => 21000UL,
            "get_Name" => (Dalamud.Game.Text.SeStringHandling.SeString)game.Plugin.Deformer.LocalName,
            _ => null,
        });
        var refused = MainWindow.AddByHand(game.Config, game.Plugin.Deformer, copy);
        Check($"a copy with the user's own name is not taken in their place (\"{refused}\", {game.Plugin.Deformer.LocalName})",
            game.Plugin.Deformer.LocalName.Length > 0 && refused.Length > 0 && game.Plugin.Deformer.Scene.Count == before);
        main.Show(MainWindow.Tab.Touch);

        foreach (var off in new[] { PartTemplates.Nose, PartTemplates.Belly, PartTemplates.Waist, PartTemplates.Cheeks })
            PartTemplates.SetOffered(mine, off, false);
        Theme.PushIconFont = null;
        Shoot("touch-close-cosy", main, size);
        Shoot("touch-close-430", main, new Vector2(430, 900));
        Shoot("touch-close-wide", main, new Vector2(880, 900));
        ClosenessRules.Set(mine, Closeness.Intimate);
        Shoot("touch-close-intimate", main, size);
        ClosenessRules.Set(mine, Closeness.Nobody);
        Shoot("touch-close-nobody", main, size);

        ClosenessRules.Set(mine, Closeness.Intimate);
        game.Config.AdultContent = false;
        Shoot("touch-close-everyday", main, size);
        Check($"adult content off: three steps, and Cosy is picked ({PartsEditor.StepAt.Count})", PartsEditor.StepAt.Count == 3 && PartsEditor.ClosenessSeen.Contains("except", StringComparison.Ordinal));
        game.Config.AdultContent = true;

        // The switches in the titles of Jiggle and Face.
        (mine.Sway, mine.HeldFace) = (true, Expressions.All[0].Id);
        main.Show(MainWindow.Tab.Body);
        Shoot("body-jiggle-face-on", main, new Vector2(470, 1200));
        (mine.Jiggles, mine.Faces) = (false, false);
        Shoot("body-jiggle-face-off", main, new Vector2(470, 1200));
        var sent = ShareCode.Trimmed(mine, adult: true);
        Check("Jiggle and Face off: pairs get neither, and what was picked is kept here",
            !sent.Sway && sent.HeldFace.Length == 0 && !sent.ClimaxFace && !sent.MouthFace && sent.Sockets!.All(s => !s.Impacts) && mine.Sway && mine.HeldFace.Length > 0 && mine.Sockets!.Any(s => s.Impacts));
        Console.WriteLine($"closeness: {passed} passed, {failed} failed");
        return failed;
    }
}
