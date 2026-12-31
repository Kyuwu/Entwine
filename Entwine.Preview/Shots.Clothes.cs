using System;
using System.IO;
using System.Numerics;
using Entwine.Clothes;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Clothes that come off: the page on Body, the sign on Overview, the row on a pair's page, and the rules (PairingChecks.Clothes.cs). ENTWINE_ONLY=clothes runs only these. </summary>
internal static partial class Shots
{
    private static int ClothesShots()
    {
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        var game = Populated(Entwine.Tests.FakeCharacter.WithEverything(Vector3.Zero, 0f));
        var setup = game.Config.SetupFor("Aria Vale");
        PlayRoles.Choose(setup, PlayRole.Both);
        var main = new MainWindow(game.Plugin);
        var size = new Vector2(470, 660);
        ShowTopic(main, MainWindow.Tab.Body, Topic.Clothes);
        Shoot("clothes-page-off", main, size);
        setup.Clothes.On = true;
        (setup.Clothes.Top.First, setup.Clothes.Top.Then) = (new Garment { Item = FakeWardrobe.Lace, Name = "Lace Top" }, new Garment());
        ShowTopic(main, MainWindow.Tab.Body, Topic.Clothes);
        Shoot("clothes-page", main, size);
        Shoot("clothes-page-list", main, size, 1f, new Vector2(370, 275));
        setup.Clothes.Top.Before = new WornBefore { Item = FakeWardrobe.Shirt, PutOn = FakeWardrobe.Lace };
        ShowTopic(main, MainWindow.Tab.Body, Topic.Clothes);
        Shoot("clothes-page-top-off", main, size);
        main.Show(MainWindow.Tab.Body);
        Shoot("clothes-tile", main, size);
        main.Show(MainWindow.Tab.Overview);
        Shoot("clothes-overview", main, size);
        Shoot("clothes-overview-narrow", main, new Vector2(430, 660));
        return ClothesOnOverview() + ClothesOfPair() + PairingChecks.RunClothes(output, fonts);
    }

    /// <summary> The sign of the clothes on the user's own line of Overview, with a plug beside it and in the narrowest window: nothing lies over anything. </summary>
    private static int ClothesOnOverview()
    {
        var failed = 0;
        var game = new FakeGame();
        game.LogIn("Aria Vale");
        (game.Config.Enabled, game.Config.HandsEnabled, game.Config.AdultContent, game.Config.CumEnabled, game.StepsCum) = (true, true, true, true, true);
        PlayRoles.Choose(game.Config.SetupFor("Aria Vale"), PlayRole.Receive);
        game.Seat(game.Add("Aria Vale", Entwine.Tests.FakeCharacter.WithSockets(Vector3.Zero, 0f), Entwine.Pairs.SetupSource.Mine), 0, 1);
        for (var f = 0; f < 40; f++)
            game.Frame();
        game.Config.SetupFor("Aria Vale").Clothes.Top.Before = new WornBefore { Item = FakeWardrobe.Shirt, PutOn = FakeWardrobe.Lace };
        var main = new MainWindow(game.Plugin);
        var walk = new Walker(510, 700);
        foreach (var wide in new[] { 430f, 470f, 620f })
        {
            main.Show(MainWindow.Tab.Overview);
            walk.Frames(main, new Vector2(wide, 660), 8);
            var seen = MainWindow.OverviewSeenNow = new MainWindow.OverviewSeen();
            walk.Frames(main, new Vector2(wide, 660), 1);
            MainWindow.OverviewSeenNow = null;
            var ends = seen.Chips.Count > 0 ? seen.Chips[^1].At.X + 22f : 0f;
            var role = seen.RoleAt == default ? float.MaxValue : seen.RoleAt.X - Ui.PillWidth(seen.Role) * 0.5f;
            walk.Screen.Save(Path.Combine(output, $"clothes-overview-plug-{wide:0}.png"));
            if (seen.Chips.Count == 5 && ends < role && ends < walk.At.X + wide - 40f)
                continue;

            failed++;
            Console.WriteLine($"FAIL  clothes, Overview {wide:0} wide: the signs end before the role ({seen.Chips.Count} signs, {ends:0} px, the role from {role:0} px)");
        }

        walk.Done();
        return failed;
    }

    /// <summary> My clothes on a pair's page: there only with Clothes on and for a pair made by hand, and the page still fits. </summary>
    private static int ClothesOfPair()
    {
        var (passed, failed) = (0, 0);
        void Check(string name, bool ok)
        {
            (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
            if (!ok)
                Console.WriteLine($"FAIL  clothes, a pair's page: {name}");
        }

        var game = PairPageGame();
        ForgetPicks(game);
        var (lina, clothes) = (LinkNamed(game, "Lina Faye"), game.Config.SetupFor("Aria Vale").Clothes);
        var settings = new SettingsWindow(game.Plugin);
        SetPage(settings, SettingsWindow.Page.Pairs, "Aria Vale");
        var rig = new PairRig(settings, new Vector2(800, 580));
        bool There()
        {
            Ui.StageRowsSeen?.Clear();
            rig.Frames(3);
            return Ui.StageRowsSeen!.Exists(static row => row.Id == "clothes");
        }

        settings.ShowPerson(lina.Mine, lina.Identity);
        rig.Settle();
        var (without, high) = (There(), PairRig.Page.Height);
        clothes.On = true;
        rig.Settle();
        var with = There();
        Check($"the bar is there only with Clothes on ({without}, {with}), and the card still fits without scrolling ({high:0} and {PairRig.Page.Height:0} px, {rig.Scroll("pairperson").Most:0} to scroll)", !without && with && PairRig.Page.Height > high && rig.Scroll("pairperson").Most == 0f && rig.Scroll("settings").Most == 0f);
        rig.Save("clothes-pair");
        foreach (var (stop, means) in new[] { (0, PairClothes.Never), (2, PairClothes.Always), (1, PairClothes.Ask) })
        {
            rig.Click(rig.Bar("clothes").At[stop]);
            Check($"stop {stop + 1} is {means} ({lina.Clothes}, \"{rig.Bar("clothes").Words}\")", lina.Clothes == means && rig.Bar("clothes").Words == PairPicks.ClothesMeans[stop]);
        }

        rig.Click(rig.Bar("clothes").At[2]);
        rig.Click(rig.Bar("close").At[1]);
        rig.Settle();
        Check($"as friends it is off and says why (\"{rig.Bar("clothes").Words}\")", rig.Bar("clothes") is { Still: true, Picked: 0 } && rig.Bar("clothes").Words.StartsWith("Off, as nothing 18+", StringComparison.Ordinal) && lina.Clothes == PairClothes.Always);
        rig.Click(PairRig.Page.LikeAt);
        Check($"Like everyone else takes it back too ({lina.Clothes})", lina.Clothes == PairClothes.Ask);
        lina.Auto = true;
        var auto = There();
        lina.Auto = false;
        settings.ShowPerson(string.Empty, string.Empty);
        rig.Settle();
        Check($"not for an auto-pair, nor on the page of everyone else ({auto}, {There()})", !auto && !There());
        PairRig.Done();
        Console.WriteLine($"clothes, a pair's page: {passed} passed, {failed} failed");
        return failed;
    }
}
