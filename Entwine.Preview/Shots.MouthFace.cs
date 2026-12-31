using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> The mouth's rows, all on the page Mouth: always there, and grey with the reason while something they need is off. </summary>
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

        const string row = PartsEditor.RoundRow, wide = "Mouth: how wide", lean = "Head leans in";
        var game = Populated();
        var mine = game.Config.SetupFor("Aria Vale");
        PlayRoles.Choose(mine, PlayRole.Both);
        var main = new MainWindow(game.Plugin);
        System.Collections.Generic.List<string> Rows(Window window) => RowsOf(window, new Vector2(900, 2600)).Select(r => r.Label).ToList();
        System.Collections.Generic.Dictionary<string, string> Grey(MainWindow window)
        {
            PagesOf(window).Body.Open = Topic.Mouth;
            HelpLine.GreySeen = [];
            Rows(window);
            var grey = HelpLine.GreySeen;
            HelpLine.GreySeen = null;
            return grey;
        }

        main.Show(MainWindow.Tab.Body);
        PagesOf(main).Body.Open = Topic.Mouth;
        var rows = Rows(main);
        Check($"the mouth is set in one place: whether it opens round it, how wide and whether the head leans in ({string.Join(", ", rows)})", rows.SequenceEqual([row, wide, lean]));
        Check($"as it comes all three work ({string.Join(", ", Grey(main).Keys)})", Grey(main).Count == 0);
        Shoot("body-mine-mouth-face", main, new Vector2(470, 660));

        PartTemplates.SetMouthTakes(mine, false);
        var why = Grey(main);
        Check($"no mouth switched on: the three stay, grey, and say so ({why.GetValueOrDefault(row)})", why.Count == 3 && why[row] == "Switch on \"Penis in my mouth\" first.");
        PartTemplates.SetMouthTakes(mine, true);

        mine.MouthFace = false;
        why = Grey(main);
        Check($"the mouth face off: how wide and the head are grey, its own switch is not ({why.GetValueOrDefault(wide)})", why.Count == 2 && !why.ContainsKey(row) && why[wide].Contains(row));
        mine.MouthFace = true;

        mine.Faces = false;
        Check($"no faces at all: grey, and it says which switch ({Grey(main).GetValueOrDefault(row)})", Grey(main) is { Count: 3 } faces && faces[row].Contains("\"Face\""));
        mine.Faces = true;

        var mouth = mine.Sockets!.First(s => s.Template == PartTemplates.Mouth);
        mouth.AutoOpen = false;
        Check($"openings that stay shut: grey, and it says where that is ({Grey(main).GetValueOrDefault(row)})", Grey(main) is { Count: 3 } shut && shut[row].Contains("Openings"));
        mouth.AutoOpen = true;

        PartTemplates.SetMouthTakes(game.Config.SetupFor("Brio Two"), true);
        var brio = Editing(game.Plugin, "Brio Two");
        PagesOf(brio).Body.Open = Topic.Mouth;
        var theirs = Rows(brio);
        PagesOf(brio).Body.Open = Topic.Face;
        var faceRows = Rows(brio);
        Check($"another character has the same page, and no face at the climax: that is the user's own ({string.Join(", ", faceRows)})", theirs.SequenceEqual([row, wide, lean]) && !faceRows.Contains("At the climax") && faceRows.Contains("While it goes on"));
        game.Plugin.EditingWho = string.Empty;

        game.Config.AdultContent = false;
        PagesOf(main).Body.Open = Topic.Mouth;
        rows = Rows(main);
        Check($"adult content off: no such page, the tiles in its place ({PagesOf(main).Body.Open}, {string.Join(", ", rows)})", PagesOf(main).Body.Open == Topic.Home && !rows.Contains(row));
        game.Config.AdultContent = true;

        game.Config.IntimateMode = false;
        Check($"intimate mode off: grey, with the way there ({Grey(main).GetValueOrDefault(row)})", Grey(main) is { Count: 3 } off && off[row].Contains("Intimate mode"));
        game.Config.IntimateMode = true;
        return failed;
    }
}
