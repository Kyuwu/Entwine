using System;
using System.Linq;
using System.Numerics;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary>
    /// The mouth face's switch on the Intimate card: on the user's own card and on any other character's while a mouth is
    /// switched on, just under the face, so a companion's mouth can be kept plain too; nowhere with adult content or
    /// intimate mode off. Returns how many of the checks failed.
    /// </summary>
    private static int MouthFaceRows()
    {
        var failed = 0;
        void Check(string name, bool ok)
        {
            if (ok)
                return;

            failed++;
            Console.WriteLine($"FAIL  mouth face: {name}");
        }

        const string row = "Mouth face";
        var game = Populated();
        var mine = game.Config.SetupFor("Aria Vale");
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Touch);
        System.Collections.Generic.List<string> Rows(Window window) => RowsOf(window, new Vector2(900, 2600)).Select(r => r.Label).ToList();

        Check("no mouth switched on: no row for it", !Rows(main).Contains(row) && Rows(main).Contains("Face"));

        PartTemplates.Set(mine, PartTemplates.Mouth, true);
        var rows = Rows(main);
        Check("a mouth switched on: the user's own card has the row, just under the face", rows.Contains(row) && rows.IndexOf(row) == rows.IndexOf("Face") + 1);
        Shoot("intimate-mine-mouth-face", main, new Vector2(470, 1500));
        mine.MouthFace = false;
        Shoot("intimate-mine-mouth-face-off", main, new Vector2(470, 1500));
        mine.MouthFace = true;

        var others = game.Config.SetupFor("Brio Two");
        PartTemplates.Set(others, PartTemplates.Mouth, true);
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Others, "Brio Two");
        var theirs = Rows(settings);
        Check("another character's card with a mouth has it too, just under the face", theirs.Contains(row) && theirs.IndexOf(row) == theirs.IndexOf("Face") + 1);
        Shoot("intimate-other-mouth-face", settings, new Vector2(900, 1500));
        PartTemplates.Set(others, PartTemplates.Mouth, false);
        Check("another character's card without a mouth has none", !Rows(settings).Contains(row) && Rows(settings).Contains("Face"));

        game.Config.AdultContent = false;
        main.Show(MainWindow.Tab.Touch);
        Check("adult content off: no row", !Rows(main).Contains(row));
        game.Config.AdultContent = true;

        game.Config.IntimateMode = false;
        main.Show(MainWindow.Tab.Touch);
        Check("intimate mode off: no row", !Rows(main).Contains(row) && Rows(main).Contains("Face"));
        game.Config.IntimateMode = true;

        PartTemplates.Set(mine, PartTemplates.Mouth, false);
        PartTemplates.Set(others, PartTemplates.Mouth, false);
        return failed;
    }
}
