using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairs;

namespace Entwine.Preview;

/// <summary> The actors of a posing tool in the Animations tab: in both lists, in the scene only for that, and playing as companions do. Only everyday animations. ENTWINE_ONLY=actors runs only these. </summary>
internal static partial class Shots
{
    /// <summary> Brio with two actors of its own, without the game. </summary>
    private sealed class PretendActors(AnimScene scene) : IAnimActors
    {
        public readonly Dictionary<string, (Vector3 At, int Race)> There = new();
        public readonly Dictionary<string, Body> Bodies = new();
        public int Asked, NotAsked;

        public IReadOnlyList<string> Names { get; private set; } = [];

        public void Look(bool asked)
        {
            (Asked, NotAsked) = (Asked + (asked ? 1 : 0), NotAsked + (asked ? 0 : 1));
            var now = asked && scene.Game.GPosing ? There.Keys.ToArray() : [];
            if (!now.SequenceEqual(Names))
                Names = now;
        }

        public bool Join(string name)
        {
            var all = (List<SceneMember>)scene.Game.Deformer.Scene;
            if (!There.TryGetValue(name, out var it) || all.Count >= Deformer.MaxMembers)
                return false;

            // In the game its body is the same one each time, and only its place in the scene is new.
            if (!Bodies.TryGetValue(name, out var body))
            {
                Bodies[name] = body = scene.Comes(name, 210 + Bodies.Count, it.At, it.Race);
                scene.Game.Config.ForgetSetup(name);
                body.Member.FromCompanion = false;
                body.Member.FromActor = true;
                body.Member.Source = SetupSource.None;
                body.Member.Runtime.Setup = body.Member.NoSetup;
                return true;
            }

            if (!all.Contains(body.Member))
                all.Add(body.Member);
            return body.Member.Present = true;
        }
    }

    private static readonly AnimPerson BrioTwo = new("Brio Two", AnimJoins.AtOnce, Actor: true), BrioThree = new("Brio Three", AnimJoins.AtOnce, Actor: true);

    private static (AnimScene Scene, PretendActors Actors) WithActors(string root)
    {
        var scene = new AnimScene(root);
        var actors = new PretendActors(scene);
        actors.There["Brio Two"] = (scene.At + new Vector3(2f, 0f, 1f), 101);
        actors.There["Brio Three"] = (scene.At + new Vector3(2.6f, 0f, -1f), 801);
        scene.Service.Actors = actors;
        scene.Hand.Frames(2);
        scene.Run(0.3f);
        return (scene, actors);
    }

    private static bool InScene(AnimScene scene, string name) => scene.Game.Deformer.Find(name) != null;

    private static void AnimActors(string root)
    {
        ActorNames();
        ActorsListed(root);
        ActorsPlay(root);
        ActorsGo(root);
        ActorsStayPicked(root);
        ActorsTooFar(root);
    }

    /// <summary> Looking at another tab forgets nobody, and "Play again" on Overview works with one. </summary>
    private static void ActorsStayPicked(string root)
    {
        var (scene, actors) = WithActors(root);
        using var _ = scene;
        scene.Game.GPosing = true;
        scene.Run(0.5f);
        void AwayAndBack()
        {
            scene.Open = false;
            scene.Run(1.5f);
            scene.Open = true;
            scene.Frame();
        }

        scene.Service.Pick(AnimPerson.Nobody);
        scene.Service.PickLead(new AnimPerson("Lina Faye", AnimJoins.AtOnce));
        AnimCheck($"actors: with a companion in the first place none is put beside her unasked (\"{scene.Service.Tab.With.Name}\")", !scene.Service.Tab.With.Actor);

        scene.Service.PickLead(AnimPerson.Nobody);
        scene.Service.Pick(BrioTwo);
        AwayAndBack();
        AnimCheck($"actors: another tab and back, and it is still picked ({scene.Service.With.Name})", scene.Service.With == BrioTwo);
        scene.Service.PickLead(BrioTwo);
        scene.Service.Tab.Pick(BrioThree);
        AwayAndBack();
        AnimCheck($"actors: in the first place too ({scene.Service.Lead.Name} and {scene.Service.Tab.With.Name})", scene.Service.Lead == BrioTwo && scene.Service.Tab.With == BrioThree);

        scene.Service.PickLead(AnimPerson.Nobody);
        var plays = scene.Click(AnimHug);
        scene.Run(0.5f);
        plays &= actors.Bodies["Brio Two"].Editor.Laid;
        scene.Service.Stop();
        scene.Open = false;
        scene.Run(3f);
        AnimCheck($"actors: stopped, Overview can play it again with the tab shut (\"{scene.Service.WhyNotAgain}\")", plays && scene.Service.WhyNotAgain.Length == 0);
        scene.Service.Again();
        scene.Run(1f);
        AnimCheck("actors: and does", scene.Playing == AnimHug && scene.Service.With == BrioTwo);
    }

    /// <summary> Dragged too far off in the tool while it plays, it is over, and that is said. </summary>
    private static void ActorsTooFar(string root)
    {
        var (scene, actors) = WithActors(root);
        using var _ = scene;
        scene.Game.GPosing = true;
        scene.Run(0.5f);
        scene.Service.Pick(BrioTwo);
        scene.Run(0.3f);
        var (two, three) = (actors.Bodies["Brio Two"], actors.Bodies["Brio Three"]);
        var on = scene.Click(AnimHug);
        scene.Run(0.5f);
        scene.Moves(two, scene.At + new Vector3(9f, 0f, 0f));
        scene.Run(1f);
        on &= scene.Playing == AnimHug;
        scene.Run(3f);
        AnimCheck($"actors: one dragged too far from the user while it plays ends it, after a moment (\"{scene.Service.Last?.Why}\")", on && scene.Service.State == AnimState.Nothing && scene.Service.Last?.Why == "too far apart" && !two.Editor.Laid);

        scene.Moves(two, scene.At + new Vector3(2f, 0f, 1f));
        scene.Run(0.5f);
        scene.Service.PickLead(BrioTwo);
        scene.Service.Tab.Pick(BrioThree);
        on = Chooses(scene, AnimHug);
        scene.Run(0.5f);
        scene.Moves(three, scene.At + new Vector3(11f, 0f, 0f));
        scene.Run(2f);
        AnimCheck($"actors: and so do two of them (\"{scene.Service.Tab.Words}\", \"{scene.Service.Tab.Last?.Why}\")", on && scene.Service.Running == 0 && scene.Service.Tab.Words == "These two are too far from each other." && scene.Service.Tab.Last?.Why == "too far apart");
    }

    /// <summary> Who of those the tool knows is an actor of the user's to pick. </summary>
    private static void ActorNames()
    {
        HashSet<string> players = ["Aria Vale", "Mira Sol"];
        AnimCheck("actors: one the tool made may play; the copy of another player, or of the user, never, nor somebody of the world, one of Entwine's own, a monster, or one without a name",
            ActorRules.MayPlay("Brio Two", true, true, false, players) && !ActorRules.MayPlay("Mira Sol", true, true, false, players) && !ActorRules.MayPlay("Aria Vale", true, true, false, players)
            && !ActorRules.MayPlay("Brio Two", false, true, false, players) && !ActorRules.MayPlay("Lina Faye", true, true, true, players) && !ActorRules.MayPlay("Brio Two", true, false, false, players) && !ActorRules.MayPlay(" ", true, true, false, players));
        AnimCheck("actors: for short they keep their whole name", ActorRules.First("Brio Twenty One") == "Brio Twenty One" && ActorRules.First("Mira Sol") == "Mira" && ActorRules.First("Nova") == "Nova" && BrioTwo.First == "Brio Two");
    }

    private static void ActorsListed(string root)
    {
        var (scene, actors) = WithActors(root);
        using var _ = scene;
        string Names(IReadOnlyList<AnimPerson> people) => string.Join(", ", people.Select(p => p.Name.Length == 0 ? "-" : p.Name));
        AnimCheck($"actors: outside group pose there are none ({Names(scene.Service.People)})", scene.Service.People.All(p => !p.Actor) && !InScene(scene, "Brio Two"));
        scene.Game.GPosing = true;
        for (var k = 0; k < 30; k++)
        {
            scene.Hand.Frames(1);
            scene.Run(0.05f);
        }

        AnimCheck($"actors: in group pose they are in both lists, after the companions that are out ({Names(scene.Service.People)}; {Names(scene.Service.Leads)})",
            scene.Service.People.SequenceEqual([new AnimPerson("Lina Faye", AnimJoins.AtOnce), BrioTwo, BrioThree, new AnimPerson("Tali Moon", AnimJoins.Summoned), AnimPerson.Nobody])
            && scene.Service.Leads.Skip(1).SequenceEqual([new AnimPerson("Lina Faye", AnimJoins.AtOnce), BrioTwo, BrioThree, new AnimPerson("Tali Moon", AnimJoins.Summoned)]));
        AnimCheck($"actors: nobody picks one but the user ({scene.Service.With.Name})", scene.Service.With.Name == "Lina Faye");
        var two = actors.Bodies.GetValueOrDefault("Brio Two");
        AnimCheck("actors: with the tab open they are in the scene, for their faces, and nothing of theirs is set", two is { Member: { FromActor: true, ActorPlays: false, Source: SetupSource.None } } && ReferenceEquals(two.Member.Runtime.Setup, two.Member.NoSetup) && InScene(scene, "Brio Three"));
        if (Environment.GetEnvironmentVariable("ENTWINE_SHOTS") is { } output)
        {
            foreach (var (name, at) in new[] { ("actors-who", scene.Hand.Seen.Who), ("actors-first", scene.Hand.Seen.Lead) })
            {
                scene.Hand.Click(at);
                scene.Hand.Frames(3);
                scene.Hand.Save(Path.Combine(output, $"{name}.png"));
                scene.Hand.Click(at);
                scene.Hand.Frames(3);
            }
        }

        // The tab is shut: nobody looks any more.
        scene.Open = false;
        scene.Run(1.5f);
        AnimCheck("actors: with the tab shut they are out of it again", !InScene(scene, "Brio Two") && !InScene(scene, "Brio Three") && InScene(scene, "Lina Faye"));
    }

    private static void ActorsPlay(string root)
    {
        var (scene, actors) = WithActors(root);
        using var _ = scene;
        scene.Game.GPosing = true;
        scene.Run(0.5f);
        scene.Hand.Frames(3);
        var (two, three) = (actors.Bodies["Brio Two"], actors.Bodies["Brio Three"]);
        var output = Environment.GetEnvironmentVariable("ENTWINE_SHOTS");

        // With the user: drawn where the user is, while the game keeps it where it was put.
        PickRow(scene, false, "Brio Two");
        scene.Run(0.2f);
        var stood = two.Character.WorldNow("n_root");
        var plays = scene.Click(AnimHug);
        scene.Run(3f);
        AnimCheck(FormattableString.Invariant($"actors: one plays with the user, at the user's spot ({Between(scene, scene.Aria, two):F2} m between their hips)"),
            scene.Service.With == BrioTwo && plays && two.Editor.Laid && scene.Aria.Editor.Laid && Between(scene, scene.Aria, two) < 0.6f);
        AnimCheck("actors: which is only how it is drawn, and no companion is asked to come", Vector3.Distance(two.Editor.GameRootPosition, stood) < 1e-3f && scene.Game.Companions.WithYouNow.Length == 0);
        AnimCheck("actors: while it plays it has a setup, which is not kept in the settings", two.Member is { ActorPlays: true, Source: SetupSource.Debug } && !ReferenceEquals(two.Member.Runtime.Setup, two.Member.NoSetup) && scene.Game.Config.SavedSetup("Brio Two") == null && scene.Game.Config.AnimWith != "Brio Two");
        if (output != null)
        {
            scene.Hand.Frames(3);
            scene.Hand.Save(Path.Combine(output, "actors-plays.png"));
        }

        // Another animation with somebody else in its place: the actor goes back to where it was, and the companion comes.
        PickRow(scene, false, "Lina Faye");
        scene.Click(AnimHug);
        scene.Run(3f);
        AnimCheck(FormattableString.Invariant($"actors: then a companion in its place: it stands where it stood ({Vector3.Distance(two.Character.WorldNow("n_root"), stood):F3} m off), and has no setup any more"),
            scene.Lina.Editor.Laid && Between(scene, scene.Aria, scene.Lina) < 0.6f && !two.Editor.Laid && two.Character.PoseIsUntouched(out string _) && two.Member is { ActorPlays: false, Source: SetupSource.None } && scene.Game.Companions.WithYouNow == "Lina Faye");

        // Two of them together beside the user's own, by clicks as with companions.
        PickRow(scene, true, "Brio Two");
        PickRow(scene, false, "Brio Three");
        var theirs = Chooses(scene, AnimBench);
        scene.Run(2f);
        AnimCheck(FormattableString.Invariant($"actors: two of them play together ({Between(scene, two, three):F2} m), where the first stands, and the user's own goes on (\"{scene.Playing}\")"),
            theirs && two.Editor.Laid && three.Editor.Laid && Between(scene, two, three) < 1.2f && scene.Playing == AnimHug && scene.Lina.Editor.Laid && Vector3.Distance(two.Character.WorldNow("n_root"), stood) < 0.4f);
        AnimCheck($"actors: the lists say what each is in (\"{scene.Service.Busy(BrioTwo)}\", \"{scene.Service.Busy(BrioThree)}\")", scene.Service.Busy(BrioTwo) == "With Brio Three" && scene.Service.Busy(BrioThree) == "With Brio Two");
        if (output != null)
        {
            scene.Hand.Frames(3);
            scene.Hand.Save(Path.Combine(output, "actors-together.png"));
        }

        scene.Service.Tab.Swap();
        scene.Run(1f);
        AnimCheck("actors: and change parts", two.Editor.Laid && three.Editor.Laid);

        // One with a companion, and one alone.
        PickRow(scene, false, "Lina Faye");
        var mixed = Chooses(scene, AnimHug);
        scene.Run(3f);
        AnimCheck(FormattableString.Invariant($"actors: one with a companion ({Between(scene, two, scene.Lina):F2} m); the other one is let go of"), mixed && Between(scene, two, scene.Lina) < 0.6f && three.Character.PoseIsUntouched(out string _));
        scene.Service.StopRunning();
        scene.Run(3f);
        AnimCheck("actors: stopped, all are as they were", two.Character.PoseIsUntouched(out string _) && three.Character.PoseIsUntouched(out string _) && Others(scene).Count == 0);

        // Nothing is made anew in the render hook.
        PickRow(scene, true, string.Empty);
        PickRow(scene, false, "Brio Three");
        scene.Click(AnimHug);
        scene.Run(2f);
        (scene.Game.LayBytes, scene.Game.LayMs) = (0, 0);
        scene.Run(3f);
        AnimCheck($"actors: with one nothing new is made in the render hook ({scene.Game.LayBytes} bytes in 180 frames)", three.Editor.Laid && scene.Game.LayBytes == 0);
    }

    /// <summary> Everything that takes one away, and who cannot play. </summary>
    private static void ActorsGo(string root)
    {
        var (scene, actors) = WithActors(root);
        using var _ = scene;
        scene.Game.GPosing = true;
        scene.Run(0.5f);
        scene.Hand.Frames(3);
        var two = actors.Bodies["Brio Two"];
        bool Plays()
        {
            scene.Service.Pick(BrioTwo);
            scene.Run(0.3f);
            var clicked = scene.Click(AnimHug);
            scene.Run(0.5f);
            return clicked && two.Editor.Laid;
        }

        // Deleted in the tool while it plays.
        var on = Plays();
        actors.There.Remove("Brio Two");
        scene.Run(1f);
        AnimCheck($"actors: one that is deleted ends it for the user (\"{scene.Service.Last?.Why}\"), and is out of the lists and the scene", on && scene.Service.State == AnimState.Nothing && scene.Service.People.All(p => p.Name != "Brio Two") && !InScene(scene, "Brio Two") && scene.Service.Last?.Why == "Brio Two is gone");
        AnimCheck($"actors: and somebody else is picked ({scene.Service.With.Name})", scene.Service.With.Name == "Lina Faye");
        scene.Run(2f);
        actors.There["Brio Two"] = (scene.At + new Vector3(2f, 0f, 1f), 101);
        scene.Run(0.5f);

        // Group pose ends: all of them are gone at once.
        on = Plays();
        scene.Game.GPosing = false;
        scene.Run(1f);
        AnimCheck("actors: the end of group pose ends it, and none of them is left anywhere", on && scene.Service.State == AnimState.Nothing && scene.Service.People.All(p => !p.Actor) && ((List<SceneMember>)scene.Game.Deformer.Scene).TrueForAll(m => !m.FromActor));
        scene.Run(2f);
        scene.Game.GPosing = true;
        scene.Run(0.5f);

        // Too far off to be drawn at the user's spot: said before the click, with what helps.
        scene.Moves(two, scene.At + new Vector3(9f, 0f, 0f));
        scene.Service.Pick(BrioTwo);
        scene.Run(2.5f);
        var far = scene.Service.WhyNot(scene.Service.Tiles.First(t => t.Name == AnimHug));
        AnimCheck($"actors: one that stands too far off cannot (\"{far}\")", far.Contains("closer", StringComparison.Ordinal));
        scene.Moves(two, scene.At + new Vector3(2f, 0f, 1f));
        scene.Run(2.5f);
        AnimCheck("actors: and once it is near it can", scene.Service.WhyNot(scene.Service.Tiles.First(t => t.Name == AnimHug)).Length == 0);

        // Given a body that takes no part, in the middle of it: nothing is on either from that moment, and it is offered no more.
        on = Plays();
        two.Member.Runtime.NoAdult = true;
        scene.Frame();
        scene.Frame();
        AnimCheck("actors: one given a body that takes no part is let go of in that same moment", on && !two.Editor.Laid && !scene.Aria.Editor.Laid);
        scene.Run(0.5f);
        AnimCheck("actors: and is on neither list", scene.Service.People.All(p => p.Name != "Brio Two") && scene.Service.Leads.All(p => p.Name != "Brio Two"));
        two.Member.Runtime.NoAdult = false;
        scene.Run(0.5f);

        // A full scene: those who are only shown leave room, and whoever is picked and finds none is told so.
        var extras = new List<Body>();
        for (var k = 0; scene.Game.Deformer.Scene.Count < Deformer.MaxMembers; k++)
            extras.Add(scene.Comes($"Guest {(char)('A' + k)}", 20 + k, scene.At + new Vector3(4f, 0f, k)));
        actors.There["Brio Four"] = (scene.At + new Vector3(1f, 0f, 2f), 101);
        scene.Run(0.5f);
        scene.Service.Pick(new AnimPerson("Brio Four", AnimJoins.AtOnce, Actor: true));
        scene.Run(2.5f);
        var full = scene.Service.WhyNot(scene.Service.Tiles.First(t => t.Name == AnimHug));
        AnimCheck($"actors: with the scene full that is said (\"{full}\")", full == $"Only {Deformer.MaxMembers} can take part at once.");
        scene.Service.Dispose();
    }
}
