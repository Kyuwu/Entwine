using System;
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
        var size = new Vector2(470, 900);
        Check("everything on, as it comes, is Intimate", ClosenessRules.Of(mine, adult: true) == Closeness.Intimate && ClosenessRules.Of(mine, adult: false) == Closeness.Cosy);

        var screen = new Screen(510, 940, fonts);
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
