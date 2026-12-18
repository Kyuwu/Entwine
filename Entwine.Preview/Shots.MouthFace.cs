using System;
using System.Linq;
using System.Numerics;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> The mouth face's switch, "Mouth opens round it", in the Face card on Body: for the user's own character and any other's while a mouth is switched on. How wide it opens stays under More on the Intimate tab. </summary>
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

        const string row = "Mouth opens round it";
        var game = Populated();
        var mine = game.Config.SetupFor("Aria Vale");
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Body);
        System.Collections.Generic.List<string> Rows(Window window) => RowsOf(window, new Vector2(900, 2600)).Select(r => r.Label).ToList();

        PartTemplates.SetMouthTakes(mine, false);
        Check("no mouth switched on: no row for it on Body", !Rows(main).Contains(row) && Rows(main).Contains("While it goes on"));

        PartTemplates.SetMouthTakes(mine, true);
        var rows = Rows(main);
        Check("a mouth switched on: Body's Face card has the row, after the faces while it goes on and at the climax",
            rows.Contains(row) && rows.IndexOf(row) > rows.IndexOf("At the climax") && rows.IndexOf("At the climax") > rows.IndexOf("While it goes on"));
        Shoot("body-mine-mouth-face", main, new Vector2(470, 1300));
        main.Show(MainWindow.Tab.Intimate);
        var intimateRows = Rows(main);
        Ui.AllMoreOpen = true;
        var opened = Rows(main);
        Ui.AllMoreOpen = false;
        Check("the mouth face on: how wide it opens and whether the head leans in wait under More on the Intimate tab, with no switch of its own there",
            !intimateRows.Contains("Mouth: how wide") && opened.Contains("Mouth: how wide") && opened.Contains("Head leans in") && !intimateRows.Contains(row) && !intimateRows.Contains("Mouth face"));
        Shoot("intimate-mine-mouth-face", main, new Vector2(470, 1500));
        mine.MouthFace = false;
        Ui.AllMoreOpen = true;
        var closed = Rows(main);
        Ui.AllMoreOpen = false;
        Check("the mouth face off: no row for how wide it opens", !closed.Contains("Mouth: how wide"));
        Shoot("intimate-mine-mouth-face-off", main, new Vector2(470, 1500));
        mine.MouthFace = true;
        main.Show(MainWindow.Tab.Body);

        var others = game.Config.SetupFor("Brio Two");
        PartTemplates.SetMouthTakes(others, true);
        var settings = Editing(game.Plugin, "Brio Two", MainWindow.Tab.Body);
        var theirs = Rows(settings);
        Check("another character's Body with a mouth has it too, but no face at the climax: that is the user's own", theirs.Contains(row) && !theirs.Contains("At the climax"));
        Shoot("body-other-mouth-face", settings, new Vector2(470, 1300));
        PartTemplates.SetMouthTakes(others, false);
        Check("another character's Body without a mouth has none", !Rows(settings).Contains(row) && Rows(settings).Contains("While it goes on"));

        game.Config.AdultContent = false;
        Check("adult content off: no row, and no face while it goes on", !Rows(main).Contains(row) && !Rows(main).Contains("While it goes on") && Rows(main).Contains("Resting face"));
        game.Config.AdultContent = true;

        game.Config.IntimateMode = false;
        Check("intimate mode off: no row", !Rows(main).Contains(row) && Rows(main).Contains("While it goes on"));
        game.Config.IntimateMode = true;

        PartTemplates.SetMouthTakes(mine, false);
        PartTemplates.SetMouthTakes(others, false);
        return failed;
    }
}
