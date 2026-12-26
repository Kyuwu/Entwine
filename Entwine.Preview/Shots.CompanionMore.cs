using System;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The pictures of what companions do since 0.15.2.0: the emote wheel, a look from a file, walking hand in hand, what it does when petted, and the pin by the emote picker. </summary>
internal static partial class Shots
{
    private static void CompanionMoreShots()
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
            Console.WriteLine($"FAIL  companions: {name}");
        }

        var one = CompanionGame(("Lina Faye", Following), ("Tali Moon", Away));
        var wheel = new EmoteWheel(one.Plugin);
        var span = 2f * (112f + 18f);
        var at = new Vector2(30f, 30f);
        wheel.PretendOpen(at + new Vector2(span * 0.5f), 5);
        ShootTogether("companions-wheel", new Vector2(span + 60f, span + 60f), (wheel, at, new Vector2(span)));

        var three = CompanionGame(("Lina Faye", Following), ("Tali Moon", Following with { Targeted = true }), ("Mira Sol", Staying));
        var tali = three.Config.Companions![1];
        tali.Wheel = [EmoteBook.StandPlain, 52, 50, 16, 5, 11, 112, 105];
        var wheelThree = new EmoteWheel(three.Plugin);
        wheelThree.PretendOpen(at + new Vector2(span * 0.5f), 0);
        ShootTogether("companions-wheel-three", new Vector2(span + 60f, span + 60f), (wheelThree, at, new Vector2(span)));

        wheelThree.PretendOpen(at + new Vector2(span * 0.5f), CompanionWheel.Middle);
        ShootTogether("companions-wheel-middle", new Vector2(span + 60f, span + 60f), (wheelThree, at, new Vector2(span)));

        var details = CompanionGame(("Lina Faye", Following), ("Tali Moon", Away));
        var lina = details.Config.Companions![0];
        (lina.Look, lina.LookFile) = (CompanionLook.File, @"C:\Users\Aria\Downloads\Cleo beach day.mcdf");
        lina.HandInHand = true;
        lina.Reacts = CompanionReaction.LeanAndEmote;
        lina.Emote = 16;
        (MainWindow.CollectionSeen, MainWindow.ProfileSeen) = ("closed", "closed");
        Shoot("companions-look-rows", CompanionsTab(details, lina), new Vector2(470, 1180));
        Check($"Collection and Profile show right under Look, with nothing to open (\"{MainWindow.CollectionSeen}\", \"{MainWindow.ProfileSeen}\"), and the details are titled with its name (\"{MainWindow.DetailsTitleSeen}\")",
            MainWindow.CollectionSeen != "closed" && MainWindow.ProfileSeen != "closed" && MainWindow.DetailsTitleSeen == lina.Name);
        (lina.HandInHand, lina.FollowDistance) = (false, 6f);
        Shoot("companions-follow-distance", CompanionsTab(details, lina), new Vector2(470, 1240));
        (lina.HandInHand, lina.FollowDistance) = (true, CompanionConfig.FollowLeast);
        var adultWas = details.Config.AdultContent;
        details.Config.AdultContent = false;
        Shoot("companions-role-everyday", CompanionsTab(details, lina), new Vector2(470, 760));
        Check($"with adult content off there is no {MainWindow.RoleRowLabel} row (\"{MainWindow.CompanionRoleSeen}\")", MainWindow.CompanionRoleSeen.Length == 0);
        details.Config.AdultContent = true;
        MainWindow Page(int part)
        {
            var window = CompanionsTab(details, lina);
            FriendGame.Set(window, "companionPage", part);
            return window;
        }

        Shoot("companions-role", Page(3), new Vector2(470, 760));
        Check($"with adult content on, {MainWindow.RoleRowLabel} shows what it does (\"{MainWindow.CompanionRoleSeen}\")",
            MainWindow.CompanionRoleSeen == PlayRoles.Name(details.Config.SetupFor(lina.Name).Role));
        details.Config.AdultContent = adultWas;
        Shoot("companions-page-with-me", Page(1), new Vector2(900, 620));
        Shoot("companions-page-emotes", Page(2), new Vector2(900, 620));
        Shoot("companions-page-body", Page(3), new Vector2(900, 620));
        Ui.AllMoreOpen = true;
        foreach (var width in Widths)
            Shoot($"companions-more-{width.X:F0}", CompanionsTab(details, lina), new Vector2(width.X, 1180));
        Check($"with an MCDF, Collection names its temporary collection, as Brio does, and cannot be changed (\"{MainWindow.CollectionSeen}\", greyed {MainWindow.CollectionGreyed})",
            MainWindow.CollectionSeen == "Entwine_Lina_Faye" && MainWindow.CollectionGreyed);
        Check($"with an MCDF, Profile says the body comes from it and cannot be changed (\"{MainWindow.ProfileSeen}\", greyed {MainWindow.ProfileGreyed})",
            MainWindow.ProfileSeen == MainWindow.ProfileFromFile && MainWindow.ProfileGreyed);
        var fresh0 = details.Config.Companions[1];
        Shoot("companions-mods-own", CompanionsTab(details, fresh0), new Vector2(470, 1170));
        Check($"with any other look, Collection is a choice as before (\"{MainWindow.CollectionSeen}\", greyed {MainWindow.CollectionGreyed})",
            !MainWindow.CollectionSeen.StartsWith("Entwine_", StringComparison.Ordinal) && !MainWindow.CollectionGreyed);
        Check($"with any other look, Profile is a choice as before (\"{MainWindow.ProfileSeen}\", greyed {MainWindow.ProfileGreyed})",
            MainWindow.ProfileSeen != MainWindow.ProfileFromFile && !MainWindow.ProfileGreyed);
        Ui.AllMoreOpen = false;

        var problem = CompanionGame(("Lina Faye", Following with { LookProblem = McdfProblems.Damaged }));
        var broken = problem.Config.Companions![0];
        (broken.Look, broken.LookFile) = (CompanionLook.File, @"C:\Users\Aria\Downloads\Cleo.mcdf");
        var page = CompanionsTab(problem, broken);
        Shoot("companions-file-problem", page, new Vector2(470, 760));
        var full = CompanionGame(("Lina Faye", new CompanionView(false, false, false, CompanionMode.Staying, false, "4 companions can be out at once.")));
        var none = CompanionsTab(full, full.Config.Companions![0]);
        Shoot("companions-no-room", none, new Vector2(470, 760));
        var fine = CompanionGame(("Lina Faye", Following));
        var well = CompanionsTab(fine, fine.Config.Companions![0]);
        Shoot("companions-no-problem", well, new Vector2(470, 760));
        Check($"the page says why its look is not on (\"{page.CompanionProblemSeen}\") and why it could not come (\"{none.CompanionProblemSeen}\"), and nothing where all is well (\"{well.CompanionProblemSeen}\")",
            page.CompanionProblemSeen == McdfProblems.Damaged && none.CompanionProblemSeen == "4 companions can be out at once." && well.CompanionProblemSeen.Length == 0);

        Shoot("companions-more-wide", CompanionsTab(details, lina), new Vector2(900, 760));
        Shoot("companions-more-big", CompanionsTab(details, lina), new Vector2(430, 1180) * 1.5f, 1.5f);

        var fresh = details.Config.Companions[1];
        fresh.Emote = 5;
        Shoot("companions-more-new", CompanionsTab(details, fresh), new Vector2(470, 1170));
        Console.WriteLine($"companions, the Collection and Profile rows with an MCDF: {passed} passed, {failed} failed");
    }
}
