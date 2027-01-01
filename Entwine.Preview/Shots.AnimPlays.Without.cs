using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Preview;

/// <summary> Companions who play without the user: picked in the tab as the user would, beside the user's own animation, and everything that ends one. Only everyday animations. ENTWINE_ONLY=without runs only these. </summary>
internal static partial class Shots
{
    /// <summary> Lina is out as always; Tali and Nia stand a little way off, and Oro waits at home. </summary>
    private static (AnimScene Scene, Body Tali, Body Nia) Four(string root)
    {
        var scene = new AnimScene(root);
        scene.Game.Config.Companions!.Add(new CompanionConfig { Name = "Nia Reed" });
        scene.Game.Config.Companions.Add(new CompanionConfig { Name = "Oro Kell" });
        foreach (var name in new[] { "Nia Reed", "Oro Kell" })
            scene.Game.Config.SetupFor(name).Hugs = false;
        var tali = scene.Comes("Tali Moon", 6, scene.At + new Vector3(2.5f, 0f, 1f), 101);
        var nia = scene.Comes("Nia Reed", 7, scene.At + new Vector3(3.5f, 0f, 2f));
        (scene.Game.Companions.Pretend!["Tali Moon"], scene.Game.Companions.Pretend["Nia Reed"]) = (Following, Following);
        scene.Run(0.3f);
        scene.Hand.Frames(2);
        return (scene, tali, nia);
    }

    /// <summary> Opens one of the two lists of the line and clicks the name in it. </summary>
    private static void PickRow(AnimScene scene, bool first, string name)
    {
        scene.Hand.Frames(2);
        var from = first ? scene.Hand.Seen.Lead : scene.Hand.Seen.Who;
        var people = first ? scene.Service.Tab.Leads : scene.Service.Tab.People;
        var row = people.ToList().FindIndex(p => p.Name == name);
        scene.Hand.Click(from);
        scene.Hand.Frames(3);
        scene.Hand.Click(Hand.RowUnder(from, row));
        scene.Frame();
        scene.Hand.Frames(2);
    }

    private static bool Chooses(AnimScene scene, string tile)
    {
        scene.Hand.Frames(2);
        scene.Hand.Click(scene.Hand.On(tile));
        return scene.Until(() => scene.Service.Tab is { State: AnimState.Playing, Now: { } now } && now.Name == tile && Others(scene).Any(l => l.Plays), 900) >= 0;
    }

    private static List<AnimLayer> Others(AnimScene scene) => scene.Game.Deformer.Others;
    private static float Between(AnimScene scene, Body one, Body other) => Vector3.Distance(scene.Hips(one), scene.Hips(other));

    private static void AnimWithout(string root)
    {
        AnimBeside(root);
        AnimMeanwhile(root);
        AnimTaken(root);
        AnimTheirEnds(root);
        AnimOnlyWaitedFor(root);
        AnimOneWay(Path.Combine(root, "oneway"));
    }

    /// <summary> A companion the user only waits for is taken by another one: what the user plays meanwhile goes on. </summary>
    private static void AnimOnlyWaitedFor(string root)
    {
        var (scene, _, _) = Four(root);
        using var end = scene;
        scene.Click(AnimHug);
        scene.Run(0.5f);
        var (away, tile) = (new AnimPerson("Oro Kell", AnimJoins.Summoned), scene.Service.Tiles.First(t => t.Name == AnimBench));
        typeof(AnimService).GetField("with", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(scene.Service, away);
        scene.Service.Play(tile);
        scene.Run(0.2f);
        var waits = scene.Service.Still?.Title == AnimHug;
        scene.Service.PickLead(new AnimPerson("Nia Reed", AnimJoins.AtOnce));
        scene.Service.Tab.Pick(away);
        scene.Service.Tab.Play(tile);
        scene.Run(0.2f);
        AnimCheck($"Oro, whom the user only waits for, is to play with Nia: the user's own goes on (\"{scene.Playing}\")", waits && scene.Service.Running == 1 && scene.Playing == AnimHug && scene.Service.Still == null && scene.Layer.Plays && scene.Lina.Editor.Laid);

        // What fits the two is forgotten with the list it was about.
        var kept = (System.Collections.IDictionary)typeof(AnimService).GetField("leadFits", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(scene.Service)!;
        _ = scene.Service.Tab.WhyNot(tile);
        var had = kept.Count;
        typeof(AnimService).GetField("sortedFrom", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(scene.Service, null);
        _ = scene.Service.Tiles;
        AnimCheck($"what fits two companions is forgotten when the list is made anew ({had}, then {kept.Count})", had > 0 && kept.Count == 0);
    }

    /// <summary> One whose second part is only there for some women: Tali, a man, and Nia can play it one way round only. </summary>
    private static void AnimOneWay(string root)
    {
        const string oneWay = "Porch Hug";
        var mods = Path.Combine(root, "mods");
        MadeUpMods(mods);
        var place = Directory.CreateDirectory(Path.Combine(mods, oneWay)).FullName;
        File.WriteAllBytes(Path.Combine(place, "a.pap"), AnimPap(new Vector3(0f, 0f, -0.18f), 0f, 2.5f, 0.04f));
        File.WriteAllBytes(Path.Combine(place, "b.pap"), AnimPap(new Vector3(0f, 0f, 0.18f), 180f, 2.5f, 0.04f));
        File.WriteAllText(Path.Combine(place, "meta.json"), $$"""
            { "FileVersion": 4, "Name": "{{oneWay}} [Gsit 1 2]", "Author": "Somebody", "DefaultData": { "Files": {
            "chara/human/c0101/animation/a0001/bt_common/emote/j_pose01_loop.pap": "a.pap", "chara/human/c0201/animation/a0001/bt_common/emote/j_pose01_loop.pap": "a.pap",
            "chara/human/c0201/animation/a0001/bt_common/emote/j_pose02_loop.pap": "b.pap" } }, "Groups": [] }
            """);
        var (scene, tali, nia) = Four(root);
        using var _ = scene;
        scene.Service.PickLead(new AnimPerson("Tali Moon", AnimJoins.AtOnce));
        scene.Service.Tab.Pick(new AnimPerson("Nia Reed", AnimJoins.AtOnce));
        scene.Run(0.3f);
        var tile = scene.Service.Tiles.First(t => t.Name == oneWay);
        int Said() => scene.Log.Count(l => l.Contains("cannot be played by", StringComparison.Ordinal));
        bool Plays()
        {
            scene.Service.Tab.Play(tile);
            return scene.Until(() => tali.Editor.Laid && nia.Editor.Laid, 600) >= 0;
        }

        var (on, mine) = (Plays(), scene.Service.Tab.Mine(tile));
        scene.Service.Tab.Swap();
        var tried = scene.Until(() => Said() > 0, 600) >= 0;
        scene.Run(0.5f);
        AnimCheck($"swapped the way there is no file for, it goes on as it was ({mine}, {scene.Service.Tab.Mine(tile)})", on && tried && scene.Service.Running == 1 && scene.Service.Tab.Mine(tile) == mine && tali.Editor.Laid);
        scene.Service.Tab.Stop();
        scene.Run(3f);
        AnimCheck($"stopped and clicked again, it plays again (\"{scene.Service.Tab.WhyNot(tile)}\")", Plays() && scene.Service.Tab.Mine(tile) == mine);

        // Nia is drawn as a body there is no file for: it is over, and is not opened again and again.
        scene.Run(0.5f);
        var before = Said();
        PairScene.Wears(nia, AnimBones(101, false), 101, nia.Character.WorldNow("n_root"), 90f, 1f);
        scene.Until(() => Said() > before, 600);
        for (var k = 0; k < 60; k++)
        {
            scene.Frame();
            System.Threading.Thread.Sleep(1);
        }

        AnimCheck($"one becomes a body there is no file for: it is over, said once ({Said() - before} times)", Said() - before == 1 && scene.Service.Running == 0);
    }

    /// <summary> The user plays with Lina, and Tali with Nia, each by a click. </summary>
    private static void AnimBeside(string root)
    {
        var (scene, tali, nia) = Four(root);
        using var _ = scene;
        var output = Environment.GetEnvironmentVariable("ENTWINE_SHOTS");
        var mine = scene.Click(AnimHug);
        scene.Run(1f);
        var (user, lina) = (scene.Hips(scene.Aria), scene.Hips(scene.Lina));
        AnimCheck($"with companions there is a list for the first place ({string.Join(", ", scene.Service.Leads.Select(p => p.Name.Length == 0 ? "Me" : p.Name))})",
            mine && scene.Hand.Seen.Lead != default && scene.Service.Leads.Select(p => p.Name).SequenceEqual(["", "Lina Faye", "Tali Moon", "Nia Reed", "Oro Kell"]));

        if (output != null)
        {
            scene.Hand.Click(scene.Hand.Seen.Lead);
            scene.Hand.Frames(3);
            scene.Hand.Save(Path.Combine(output, "without-first.png"));
            scene.Hand.Click(scene.Hand.Seen.Lead);
            scene.Hand.Frames(3);
        }

        PickRow(scene, true, "Tali Moon");
        AnimCheck($"Tali picked in the user's place: the tab is about her and {scene.Service.Tab.With.Name}, and what the user plays goes on", scene.Service.Lead.Name == "Tali Moon" && scene.Service.Tab.State == AnimState.Nothing && scene.Playing == AnimHug);
        PickRow(scene, false, "Nia Reed");
        AnimCheck("and Nia with her", scene.Service.Tab.With.Name == "Nia Reed" && scene.Service.With.Name == "Lina Faye" && scene.Playing == AnimHug);

        var stood = tali.Character.WorldNow("n_root");
        var plays = Chooses(scene, AnimBench);
        scene.Run(1.5f);
        AnimCheck(FormattableString.Invariant($"one click, and the two play \"{AnimBench}\" together ({Between(scene, tali, nia):F2} m between their hips) while the user and Lina go on with \"{scene.Playing}\""),
            plays && tali.Editor.Laid && nia.Editor.Laid && Between(scene, tali, nia) < 1.2f && scene.Playing == AnimHug && scene.Aria.Editor.Laid && scene.Lina.Editor.Laid);
        AnimCheck("where Tali stood, and nobody went to the user", Vector3.Distance(tali.Character.WorldNow("n_root"), stood) < 1e-3f && Vector3.Distance(scene.Hips(tali), scene.At) > 1.5f);
        AnimCheck("the user's own two are where they were", Vector3.Distance(scene.Hips(scene.Aria), user) < 0.35f && Vector3.Distance(scene.Hips(scene.Lina), lina) < 0.35f);
        AnimCheck($"the two stay on their spots for it ({string.Join(", ", scene.Game.Companions.Standing)})", scene.Game.Companions.Standing.Order().SequenceEqual(["Nia Reed", "Tali Moon"]));
        AnimCheck($"Overview has them as a couple ({string.Join("; ", scene.Service.Couples)})", scene.Service.Couples is [{ One: "Tali Moon", Other: "Nia Reed", Title: AnimBench }]);

        // The card shows who plays beside what it is about: the user's own here, and the two of them once the user is in front again.
        scene.Hand.Frames(2);
        var own = scene.Hand.Seen.Besides.ToArray();
        AnimCheck($"the user's own two are on the card as small faces ({string.Join("; ", own)})", own is [{ One: "", Other: "Lina Faye", Title: AnimHug }]);
        scene.Hand.Click(own[0].Middle, 2);
        scene.Hand.Frames(3);
        var theirs = scene.Hand.Seen.Besides.ToArray();
        AnimCheck($"a click on them goes there, a double one no further, and then the other two are beside it ({scene.Service.Lead.Name}; {string.Join("; ", theirs)})", scene.Service.Lead.Name.Length == 0 && theirs is [{ One: "Tali Moon", Other: "Nia Reed", Title: AnimBench }] && scene.Playing == AnimHug);
        scene.Hand.Frames(30);
        scene.Hand.Click(theirs[0].Middle);
        scene.Hand.Frames(3);
        AnimCheck($"and back to them ({scene.Service.Lead.Name} and {scene.Service.Tab.With.Name})", scene.Service.Lead.Name == "Tali Moon" && scene.Service.Tab.With.Name == "Nia Reed");

        if (output != null)
        {
            scene.Hand.Frames(3);
            scene.Hand.Save(Path.Combine(output, "without-plays.png"));
            scene.Hand.Click(scene.Hand.Seen.Who);
            scene.Hand.Frames(3);
            scene.Hand.Save(Path.Combine(output, "without-second.png"));
            scene.Hand.Click(scene.Hand.Seen.Who);
            scene.Hand.Frames(3);
        }

        // Nothing of it makes new things in the render hook.
        (scene.Game.LayBytes, scene.Game.LayMs) = (0, 0);
        scene.Run(5f);
        AnimCheck(FormattableString.Invariant($"two at once make nothing new in the render hook ({scene.Game.LayBytes} bytes in 300 frames, {scene.Game.LayMs / 300 * 1000:F0} us a frame)"), scene.Game.LayBytes == 0);

        // The user goes off: theirs ends, as ever, and the companions' does not.
        scene.At += new Vector3(-9f, 0f, 0f);
        scene.Run(5f);
        AnimCheck($"the user walks off: only their own ends (\"{scene.Service.State}\")", scene.Service.State == AnimState.Nothing && scene.Service.Tab.State == AnimState.Playing && tali.Editor.Laid && nia.Editor.Laid);

        var before = tali.Character.WorldNow("n_root");
        scene.Hand.Frames(2);
        scene.Hand.ClickEnd();
        scene.Run(4f);
        AnimCheck("Stop with the two picked ends theirs, softly, and they may walk again", scene.Service.Tab.State == AnimState.Nothing && Others(scene).Count == 0 && tali.Character.PoseIsUntouched(out string _) && nia.Character.PoseIsUntouched(out string _)
            && scene.Game.Companions.Standing.Count == 0 && Vector3.Distance(tali.Character.WorldNow("n_root"), before) < 1e-3f);

        // And once more, by the same button. The user's own last one is another.
        scene.Hand.Frames(30);
        AnimCheck($"the card knows what the two played last (\"{scene.Hand.Seen.Title}\", \"{scene.Hand.Seen.Said}\"), and the user's own stays its own (\"{scene.Service.Last?.Picture.Title}\")",
            scene.Hand.Seen is { Title: AnimBench, Said: "stopped", Main: "Play again" } && scene.Hand.Seen.Again != default && scene.Service.Last?.Picture.Title == AnimHug);
        scene.Hand.Click(scene.Hand.Seen.MainAt);
        AnimCheck("Play again plays it with the two again", scene.Until(() => scene.Service.Tab is { State: AnimState.Playing, Now.Name: AnimBench } && Others(scene).Any(l => l.Plays), 900) >= 0 && scene.Service.State == AnimState.Nothing);
        scene.Service.PickLead(AnimPerson.Nobody);
        scene.Hand.Frames(30);
        AnimCheck($"with the user in front it is their own again (\"{scene.Hand.Seen.Title}\", \"{scene.Hand.Seen.Said}\")", scene.Hand.Seen is { Title: AnimHug, Said: "ended: you moved" });
    }

    /// <summary> What the user plays goes on while the companion for the next one is still on the way, and taking that back leaves it so. </summary>
    private static void AnimMeanwhile(string root)
    {
        var (scene, _, _) = Four(root);
        using var end = scene;
        scene.Click(AnimHug);
        scene.Run(0.5f);
        var away = scene.Service.People.First(p => p.Joins == AnimJoins.Summoned);
        var tile = scene.Service.Tiles.First(t => t.Name == AnimBench);

        // By the service alone: a pick in the list ends what plays, and here it must be on.
        typeof(AnimService).GetField("with", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(scene.Service, away);
        scene.Service.Play(tile);
        scene.Hand.Frames(30);
        AnimCheck($"while {away.First} is on the way the card keeps what plays (\"{scene.Hand.Seen.Title}\", \"{scene.Hand.Seen.Said}\", {scene.Hand.Seen.Main})", scene.Service.Still?.Title == AnimHug && scene.Hand.Seen is { Title: AnimHug, Main: "Stop" } && scene.Hand.Seen.TakeBack != default);
        scene.Hand.Click(scene.Hand.Seen.TakeBack);
        scene.Run(0.5f);
        AnimCheck($"taken back, it still plays (\"{scene.Playing}\")", scene.Playing == AnimHug && scene.Service.Still == null && scene.Layer.Plays);
        scene.Hand.ClickEnd();
        scene.Run(0.5f);
        AnimCheck("and Stop ends it", scene.Service.State == AnimState.Nothing);
    }

    /// <summary> A companion is in one animation at a time, and whoever takes it last has it. </summary>
    private static void AnimTaken(string root)
    {
        var (scene, tali, nia) = Four(root);
        using var _ = scene;
        scene.Click(AnimHug);
        scene.Run(0.5f);

        // The user and Lina play; Nia is put where the user is: Lina stays picked.
        PickRow(scene, true, "Nia Reed");
        AnimCheck($"Nia in the user's place keeps who was picked ({scene.Service.Tab.With.Name}), and the user still plays until the click", scene.Service.Tab.With.Name == "Lina Faye" && scene.Playing == AnimHug);
        var plays = Chooses(scene, AnimHug);
        scene.Run(3f);
        AnimCheck(FormattableString.Invariant($"then Lina plays it with Nia ({Between(scene, nia, scene.Lina):F2} m), and the user's is over"),
            plays && scene.Service.State == AnimState.Nothing && scene.Aria.Character.PoseIsUntouched(out string _) && nia.Editor.Laid && scene.Lina.Editor.Laid && Between(scene, nia, scene.Lina) < 0.6f);

        // One alone beside them: Tali has nobody with her.
        PickRow(scene, true, "Tali Moon");
        PickRow(scene, false, "Lina Faye");
        var busy = (scene.Service.Busy(new AnimPerson("Lina Faye", AnimJoins.AtOnce)), scene.Service.Busy(new AnimPerson("Nia Reed", AnimJoins.AtOnce)));
        AnimCheck($"the lists say who is busy (\"{busy.Item1}\", \"{busy.Item2}\")", busy == ("With Nia", "With Lina"));

        // And the user takes Lina back.
        PickRow(scene, true, string.Empty);
        scene.Service.Pick(new AnimPerson("Lina Faye", AnimJoins.AtOnce));
        scene.Hand.Frames(2);
        scene.Hand.Click(scene.Hand.On(AnimHug));
        var back = scene.Until(() => scene.Layer.Plays && scene.Playing == AnimHug && scene.Lina.Editor.Laid && scene.Service.Running == 0, 900) >= 0;
        scene.Run(3f);
        AnimCheck(FormattableString.Invariant($"the user plays with Lina again: hers with Nia ends, and Nia is let go of ({Between(scene, scene.Aria, scene.Lina):F2} m)"),
            back && scene.Service.State == AnimState.Playing && Others(scene).Count == 0 && nia.Character.PoseIsUntouched(out string _) && Between(scene, scene.Aria, scene.Lina) < 0.6f);
    }

    /// <summary> Everything that ends one: sent away, a body that takes no part, Entwine off, and the row that stops all. </summary>
    private static void AnimTheirEnds(string root)
    {
        var (scene, tali, nia) = Four(root);
        using var _ = scene;
        void Begin()
        {
            scene.Service.PickLead(new AnimPerson("Tali Moon", AnimJoins.AtOnce));
            scene.Service.Tab.Pick(new AnimPerson("Nia Reed", AnimJoins.AtOnce));
            scene.Run(0.2f);
            Chooses(scene, AnimHug);
            scene.Run(0.5f);
        }

        Begin();
        var on = tali.Editor.Laid && nia.Editor.Laid;
        var mine = scene.Service.Tab.Mine(scene.Service.Tab.Now!);
        scene.Service.Tab.Swap();
        scene.Run(1.5f);
        AnimCheck("Swap gives the two each other's part, and both go on", on && scene.Service.Tab.Mine(scene.Service.Tab.Now!) == 1 - mine && tali.Editor.Laid && nia.Editor.Laid);

        PickRow(scene, true, string.Empty);
        scene.Hand.Click(scene.Hand.Seen.Lead);
        scene.Hand.Frames(3);
        scene.Hand.Click(Hand.RowUnder(scene.Hand.Seen.Lead, scene.Service.Leads.Count));
        scene.Run(3f);
        AnimCheck("the last row of the first list stops all of them", scene.Service.Running == 0 && Others(scene).Count == 0 && tali.Character.PoseIsUntouched(out string _));

        Begin();
        nia.Member.Runtime.NoAdult = true;
        scene.Frame();
        scene.Frame();
        AnimCheck("one of them is drawn as a body that takes no part: nothing is on either from that moment", scene.Service.Running == 0 && !nia.Editor.Laid && nia.Character.PoseIsUntouched(out string _) && !tali.Editor.Laid);
        scene.Run(0.3f);
        AnimCheck($"and she is on neither list ({string.Join(", ", scene.Service.Tab.People.Select(p => p.Name))})", scene.Service.Tab.People.All(p => p.Name != "Nia Reed") && scene.Service.Leads.All(p => p.Name != "Nia Reed"));
        nia.Member.Runtime.NoAdult = false;
        scene.Run(0.3f);

        Begin();
        scene.Leaves(nia);
        scene.Run(1f);
        AnimCheck("one is sent away: it is over for the other", scene.Service.Running == 0 && scene.Service.Tab.State == AnimState.Nothing);
        scene.Returns(nia);
        scene.Run(3f);

        Begin();
        scene.Game.Config.Enabled = false;
        scene.Run(0.3f);
        AnimCheck("Entwine off: theirs is over too", scene.Service.Running == 0 && tali.Character.PoseIsUntouched(out string _) && nia.Character.PoseIsUntouched(out string _));
        scene.Game.Config.Enabled = true;
        scene.Run(1f);

        // One that is for adults goes with the switch, in that same moment and without a way back.
        Begin();
        Chooses(scene, AnimJoined);
        scene.Run(1f);
        var grown = scene.Service.Tab.Now?.Adult == true && tali.Editor.Laid;
        scene.Game.Config.AdultContent = false;
        scene.Frame();
        scene.Frame();
        AnimCheck("adult content off: one for adults is gone from both at once", grown && scene.Service.Running == 0 && !tali.Editor.Laid && !nia.Editor.Laid);
        scene.Game.Config.AdultContent = true;
        scene.Run(1f);

        // One who is not out is waited for, and the tab says for whom.
        scene.Service.Tab.Pick(new AnimPerson("Oro Kell", AnimJoins.Summoned));
        scene.Run(0.2f);
        scene.Hand.Frames(2);
        scene.Hand.Click(scene.Hand.On(AnimHug));
        scene.Run(0.3f);
        var waits = (scene.Service.Tab.State, scene.Service.Tab.Words);
        var oro = scene.Comes("Oro Kell", 8, scene.At + new Vector3(1.5f, 0f, 2f));
        scene.Game.Companions.Pretend!["Oro Kell"] = Following;
        var came = scene.Until(() => oro.Editor.Laid && tali.Editor.Laid, 900) >= 0;
        AnimCheck($"a companion at home is waited for (\"{waits.Words}\") and plays once it is there", waits == (AnimState.Waiting, "Waiting for Oro") && came);

        scene.Service.Dispose();
        AnimCheck("closing Entwine leaves nothing of it on anybody", Others(scene).Count == 0);
    }
}
