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
    /// <summary> The last card of the Touch tab: the places nobody may touch, closed and opened again, a companion's four steps clicked with their exceptions, and pictures of it. </summary>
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
        ShowTouch(main, Topic.TouchPlaces);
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
        string Closed() => string.Join(", ", PartsEditor.ExceptionAt.Keys);
        Check($"the user's own page has no steps, and nothing is closed as it comes ({PartsEditor.StepAt.Count}, \"{Closed()}\")", PartsEditor.StepAt.Count == 0 && PartsEditor.ExceptionAt.Count == 0);
        PartTemplates.SetOffered(mine, PartTemplates.Nose, false);
        PartTemplates.SetOffered(mine, PartTemplates.Butt, false);
        mine.FeetToo = false;
        Frames(2);
        Check($"each closed place has its sign, and so has hands only ({Closed()})", PartsEditor.ExceptionAt.Keys.ToHashSet().SetEquals([PartTemplates.Nose, PartTemplates.Butt, PartsEditor.TheirFeet]));
        Click(PartsEditor.ExceptionAt[PartTemplates.Nose]);
        Click(PartsEditor.ExceptionAt[PartsEditor.TheirFeet]);
        Check($"a click opens it again, and nothing else ({Closed()})", PartTemplates.IsOffered(mine, PartTemplates.Nose) && mine.FeetToo && !PartTemplates.IsOffered(mine, PartTemplates.Butt));
        // As somebody who was on the step Cosy, Friendly or Nobody before finds it: what was closed is closed still.
        ClosenessRules.Set(mine, Closeness.Cosy);
        Frames(2);
        Check($"all private places closed are one sign ({Closed()})", PartsEditor.ExceptionAt.Keys.SequenceEqual([PartsEditor.PrivatePlaces]));
        ClosenessRules.Set(mine, Closeness.Friendly);
        Frames(2);
        Check($"from Friendly: every place that was closed, with hands only ({Closed()})", PartsEditor.ExceptionAt.ContainsKey(PartTemplates.Belly) && PartsEditor.ExceptionAt.ContainsKey(PartsEditor.PrivatePlaces)
            && PartsEditor.ExceptionAt.ContainsKey(PartsEditor.TheirFeet) && !PartsEditor.ExceptionAt.ContainsKey(PartTemplates.Back));
        Shoot("touch-never-from-friendly", main, size);
        ClosenessRules.Set(mine, Closeness.Nobody);
        Frames(2);
        Check($"from Nobody: one sign for the whole body ({Closed()})", PartsEditor.ExceptionAt.Keys.SequenceEqual([PartsEditor.WholeBody]));
        Click(PartsEditor.ExceptionAt[PartsEditor.WholeBody]);
        Check("a click on it opens every place but the private ones", PartTemplates.Spots.All(place => PartTemplates.IsOffered(mine, place.Id) != place.Adult));
        Frames(2);
        Click(PartsEditor.ExceptionAt[PartsEditor.PrivatePlaces]);
        Check("and a click on those opens them too", PartTemplates.Spots.All(place => PartTemplates.IsOffered(mine, place.Id)));
        mine.FeetToo = true;

        // A companion has no page on Pairs, so its steps are still here.
        var hiddenEditing = typeof(MainWindow).GetProperty("editing", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        hiddenEditing.SetValue(main, "Brio Two");
        var own = mine;
        mine = game.Config.SetupFor("Brio Two");
        PartTemplates.AllowEverywhere(mine);
        Frames(4);
        Check($"a companion has four steps with adult content on ({PartsEditor.StepAt.Count})", PartsEditor.StepAt.Count == 4);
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
        screen.Save(System.IO.Path.Combine(output, "touch-places-companion.png"));
        hiddenEditing.SetValue(main, string.Empty);
        mine = own;
        Frames(3);

        // The longest page of Intimate in a low window, scrolled to its end: it stays there and does not jump back.
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        game.Config.IntimateMode = true;
        var tall = size;
        size = new Vector2(470, 420);
        ShowTopic(main, MainWindow.Tab.Intimate, Topic.Sounds);
        SoundsPart(main, 1);
        Frames(6);
        for (var turn = 0; turn < 60; turn++)
        {
            screen.Wheel(new Vector2(250, 330), -3f);
            Frames(1);
        }

        var places = new HashSet<float>();
        Ui.PagesSeen = new Dictionary<string, (float At, float Most, float Length)>();
        for (var frame = 0; frame < 20; frame++)
        {
            Frames(1);
            places.Add(Ui.PagesSeen["main"].At);
        }

        var (at, most) = (Ui.PagesSeen["main"].At, Ui.PagesSeen["main"].Most);
        Ui.PagesSeen = null;
        Check(FormattableString.Invariant($"Sounds in a low window, scrolled to the end, stays there ({at:0} of {most:0} px, {places.Count} places in 20 frames)"), most > 20f && MathF.Abs(at - most) < 1f && places.Count == 1);
        size = tall;
        main.Show(MainWindow.Tab.Touch);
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
        ShowTouch(main, Topic.TouchPlaces);

        foreach (var off in new[] { PartTemplates.Nose, PartTemplates.Belly, PartTemplates.Waist, PartTemplates.Cheeks })
            PartTemplates.SetOffered(mine, off, false);
        Theme.PushIconFont = null;
        Shoot("touch-never-four", main, size);
        Shoot("touch-never-430", main, new Vector2(430, 900));
        Shoot("touch-never-wide", main, new Vector2(880, 900));
        ClosenessRules.Set(mine, Closeness.Intimate);
        Shoot("touch-never-none", main, size);
        ClosenessRules.Set(mine, Closeness.Nobody);
        Shoot("touch-never-all", main, size);

        ClosenessRules.Set(mine, Closeness.Intimate);
        game.Config.AdultContent = false;
        PartTemplates.SetOffered(mine, PartTemplates.Butt, false);
        Shoot("touch-never-everyday", main, size);
        Check($"adult content off: a private place that is closed is not named ({Closed()})", PartsEditor.ExceptionAt.Count == 0);
        PartTemplates.SetOffered(mine, PartTemplates.Butt, true);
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
