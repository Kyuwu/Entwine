using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class PairingChecks
{
    /// <summary> Aria, the user, seen from in front: her own places under the mouse only with Touch myself on. </summary>
    private static void SelfMouse(string output, string fonts)
    {
        var forward = Vector3.Normalize(new Vector3(0f, -0.15f, -1f));
        using var aria = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var mira = FakeCharacter.Soft(new Vector3(1.6f, 0f, 0f), 0f);
        var game = new FakeGame();
        var screen = new Screen(760, 620, fonts);
        game.LogIn("Aria Vale");
        (game.Config.Enabled, game.Config.HandsEnabled, game.Config.AdultContent) = (true, false, true);

        var setup = game.Config.SetupFor("Aria Vale");
        foreach (var template in PartTemplates.Spots)
        {
            PartTemplates.SetAllow(setup, template.Id, Allow.Grab, false);
            PartTemplates.SetAllow(setup, template.Id, Allow.Pet, false);
        }
        var mine = game.Add("Aria Vale", aria, SetupSource.Mine);
        var theirs = CharacterSetup.CreateOpen("Mira Sol");
        foreach (var hand in theirs.Hands!)
            hand.Enabled = false;
        theirs.Sanitize();
        var other = game.Add("Mira Sol", mira, SetupSource.Debug, theirs);

        Vector2? Project(Vector3 point)
        {
            var lookAt = new Vector3(0f, 1.15f, 0f);
            var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
            var up = Vector3.Cross(right, forward);
            var from = point - lookAt;
            return new Vector2(380f, 310f) + new Vector2(Vector3.Dot(from, right), -Vector3.Dot(from, up)) * 650f;
        }

        Vector2 At(Vector3 point) => Project(point)!.Value;
        game.Camera = Project;

        var (told, others) = (0, 0);
        var (acted, held) = (game.Deformer.Acted, game.Deformer.Held);
        game.Deformer.Acted = act =>
        {
            told++;
            others += act.OnSelf ? 0 : 1;
            acted?.Invoke(act);
        };
        game.Deformer.Held = (serial, right, place, on, pull, adult) =>
        {
            told++;
            held?.Invoke(serial, right, place, on, pull, adult);
        };

        var (caption, keys) = (string.Empty, true);
        void Frame()
        {
            game.Frame();
            screen.Frame(() =>
            {
                var list = ImGui.GetBackgroundDrawList();
                foreach (var body in game.Bodies)
                {
                    var bones = body.Character.Partials[0].Bones;
                    foreach (var bone in bones)
                    {
                        if (bone.Parent < 0)
                            continue;

                        var colour = ReferenceEquals(body, mine) ? 0xFF9A8E86u : 0xFFD0C8C0u;
                        list.AddLine(At(body.Character.WorldNow(bones[bone.Parent].Name, 0)), At(body.Character.WorldNow(bone.Name, 0)), colour, 2f);
                    }
                }

                game.Plugin.Acts.KeepOn = keys;
                game.Plugin.Acts.DrawOverlay();
                list.AddText(new Vector2(14, 12), 0xFFFFFFFF, caption);
                var mouse = ImGui.GetMousePos();
                if (mouse.X > 0f && mouse.Y > 0f)
                {
                    list.AddTriangleFilled(mouse, mouse + new Vector2(0f, 16f), mouse + new Vector2(11f, 11f), 0xFFFFFFFF);
                    list.AddTriangle(mouse, mouse + new Vector2(0f, 16f), mouse + new Vector2(11f, 11f), 0xFF000000, 1.2f);
                }
            });
        }

        void Run(int frames)
        {
            for (var k = 0; k < frames; k++)
                Frame();
        }

        (SpotState Spot, bool InReach)? Under(string field) => MouseHit(game.Plugin.Acts, field) is { } hit ? (hit.Spot, hit.InReach) : null;
        (SpotState Spot, bool InReach)? Over() => Under("overPat");
        (SpotState Spot, bool InReach)? OverHold() => Under("overHold");

        void Save(string name)
        {
            var file = System.IO.Path.Combine(output, name + ".png");
            screen.Save(file);
            Console.WriteLine(file);
        }

        string Says((SpotState Spot, bool InReach)? over) => over is { } o ? $"{o.Spot.Owner.Label}'s {o.Spot.Setup.Name}" : "nothing";

        Run(30);
        var me = mine.Member.Runtime;
        SpotState Place(string name) => me.Spots.First(s => s.Setup.Name == name);
        var belly = Place("Belly");

        screen.MoveMouse(At(belly.WorldPos));
        Run(2);
        var off = Over();
        Check($"self mouse: with Touch myself off, one's own belly is not under the mouse ({Says(off)})", off == null);

        game.Config.ActsOnSelf = true;
        caption = "Touch myself on: the mouse on her own belly";
        Run(3);
        var on = Over();
        Check($"self mouse: with it on, one's own belly is under the mouse, within reach ({Says(on)})", on is { InReach: true } && ReferenceEquals(on.Value.Spot, belly));
        Save("act-self-hover");

        var arm = Place("Right upper arm");
        screen.MoveMouse(At(arm.WorldPos));
        Run(2);
        var onArm = Over();
        var thigh = Place("Right thigh");
        screen.MoveMouse(At(thigh.WorldPos));
        Run(2);
        var midThigh = Over();
        var map = new SkinMap();
        lock (game.Deformer.Gate)
            game.Deformer.BuildSkin(mine.Member, mine.Member, hold: false, map);
        var high = map.At(map.IndexOf(thigh), new Vector2(0f, 0.09f))!.Value.At;
        screen.MoveMouse(At(high));
        Run(2);
        var highThigh = Over();
        Check($"self mouse: not one's own upper arm ({Says(onArm)}), nor the middle of the thigh ({Says(midThigh)}); the top of the thigh is ({Says(highThigh)})",
            onArm?.Spot.OnArm != true && !ReferenceEquals(onArm?.Spot.Owner, other.Member.Runtime) && midThigh == null
            && highThigh is { InReach: true } h && ReferenceEquals(h.Spot.Owner, me) && h.Spot.Setup.Name is "Right thigh" or "Right hip");

        var click = At(belly.WorldPos);
        screen.MoveMouse(click);
        Run(2);
        screen.Press(click);
        Run(6);
        screen.Release();
        caption = "A click on her own belly: her hand pets it";
        var landed = false;
        HandState? petting = null;
        for (var k = 0; k < 90; k++)
        {
            Frame();
            petting ??= me.Hands.FirstOrDefault(h => h.Act is { Kind: ActKind.Tap } act && ReferenceEquals(act.Target, me) && ReferenceEquals(act.Spot, belly));
            landed |= game.Own.Landed.Exists(l => ReferenceEquals(l.Actor, me) && ReferenceEquals(l.Target, me) && ReferenceEquals(l.Spot, belly));
            if (k == 30)
                Save("act-self-pet");
        }

        Check($"self mouse: a click on one's own belly is a pet with one's own hand, and it lands ({petting?.Setup.Name ?? "no hand"})", petting != null && landed);
        Run(200);

        screen.MoveMouse(click);
        Run(2);
        screen.Press(click);
        Run(40);
        var holding = me.Hands.Any(h => h.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } act && ReferenceEquals(act.Spot, belly));
        ImGui.GetIO().AddKeyEvent(ImGuiKey.ModShift, true);
        Run(3);
        screen.Release();
        Run(2);
        ImGui.GetIO().AddKeyEvent(ImGuiKey.ModShift, false);
        Run(120);
        var stays = game.Plugin.Acts.Kept;
        Check($"own body: let go with Shift held, the hand goes on holding your own belly (\"{(stays.Count > 0 ? ActInput.KeptWords(stays[0]) : string.Empty)}\")",
            holding && stays.Count == 1 && stays[0].Own && stays[0].Running && ActInput.KeptWords(stays[0]).EndsWith("on your own belly", StringComparison.Ordinal)
            && me.Hands.Any(h => h.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } act && ReferenceEquals(act.Spot, belly)));
        game.Plugin.Acts.LiftAll();
        Run(90);
        screen.Press(click);
        Run(45);
        var status = game.Plugin.Acts.Status;
        screen.Release();
        Run(4);
        Check($"self mouse: the button held, one's own hand holds one's own belly (\"{status}\"); let go, it lets go",
            holding && status == "holding your own belly" && me.Hands.All(h => h.Act is null or { Phase: ActPhase.Return }));
        Run(200);
        Check($"self mouse: pairs are told of the hand on one's own body ({told} times), as that and not as one on somebody else ({others})", told > 0 && others == 0);

        other.Character.Place(-forward * 0.5f, 0f, 1f);
        screen.MoveMouse(click);
        caption = "Mira in front of her: Mira's belly comes first";
        Run(3);
        var both = Over();
        Save("act-self-behind");
        other.Character.Place(new Vector3(1.6f, 0f, 0f), 0f, 1f);
        Run(3);
        var aside = Over();
        Check($"self mouse: with somebody's place over one's own under the mouse, theirs comes first ({Says(both)}); with them aside, one's own again ({Says(aside)})",
            both is { } b && ReferenceEquals(b.Spot.Owner, other.Member.Runtime) && b.Spot.Setup.Name == "Belly" && aside is { } a && ReferenceEquals(a.Spot, belly));

        var miraBelly = other.Member.Runtime.Spots.First(s => s.Setup.Name == "Belly");
        bool Mira((SpotState Spot, bool InReach)? over) => over is { } o && ReferenceEquals(o.Spot.Owner, other.Member.Runtime);
        other.Character.Place(-forward * 0.5f, 0f, 1f);
        PartTemplates.SetAllow(theirs, PartTemplates.Belly, Allow.Pet, false);
        screen.MoveMouse(click);
        caption = "Mira in front, her belly for holding only";
        Run(3);
        var (holdOnlyPat, holdOnlyHold) = (Over(), OverHold());
        Save("act-self-behind-hold-only");
        PartTemplates.SetAllow(theirs, PartTemplates.Belly, Allow.Pet, true);
        PartTemplates.SetAllow(theirs, PartTemplates.Belly, Allow.Grab, false);
        Run(3);
        var (petOnlyPat, petOnlyHold) = (Over(), OverHold());
        PartTemplates.SetAllow(theirs, PartTemplates.Belly, Allow.Grab, true);
        Check($"self mouse: with somebody's belly for holding only over one's own, holding is for theirs and nothing is for one's own ({Says(holdOnlyPat)} to pet, {Says(holdOnlyHold)} to hold)",
            (holdOnlyPat is null || Mira(holdOnlyPat)) && holdOnlyHold is { } hh && ReferenceEquals(hh.Spot, miraBelly));
        Check($"self mouse: with it for petting only, petting is for theirs and nothing is for one's own ({Says(petOnlyPat)} to pet, {Says(petOnlyHold)} to hold)",
            petOnlyPat is { } pp && ReferenceEquals(pp.Spot, miraBelly) && (petOnlyHold is null || Mira(petOnlyHold)));

        var eye = new Vector3(0f, belly.WorldPos.Y, 2.6f);
        game.Camera = point =>
        {
            var from = point - eye;
            var depth = -from.Z;
            return depth < 0.1f ? null : new Vector2(380f, 310f) + new Vector2(from.X, -from.Y) * (650f * 2.6f / depth);
        };
        var middle = new Vector2(380f, 310f);
        screen.MoveMouse(middle);
        other.Character.Place(new Vector3(0f, 0f, 0.75f), 0f, 1f);
        caption = "With depth: Mira in front of her";
        Run(3);
        var deepFront = Over();
        Save("act-self-depth-front");
        other.Character.Place(new Vector3(0f, 0f, -1.5f), 0f, 1f);
        caption = "With depth: Mira behind her, out of sight";
        Run(3);
        var deepBehind = Over();
        Save("act-self-depth-behind");
        game.Config.ActsOnSelf = false;
        Run(3);
        var deepBehindOff = Over();
        game.Config.ActsOnSelf = true;
        other.Character.Place(new Vector3(0f, 0f, -0.45f), 0f, 1f);
        Run(3);
        var nearBehind = Over();
        Check($"self mouse: with depth, somebody in front of one's own belly comes first ({Says(deepFront)}); somebody behind one does not ({Says(deepBehind)}, "
              + $"though their belly is under the mouse with Touch myself off: {Says(deepBehindOff)}), also right behind ({Says(nearBehind)})",
            Mira(deepFront) && deepBehind is { InReach: true } db && ReferenceEquals(db.Spot, belly) && deepBehindOff is { } dbo && ReferenceEquals(dbo.Spot, miraBelly)
            && nearBehind is { } nb && ReferenceEquals(nb.Spot, belly));
        game.Camera = Project;
        other.Character.Place(new Vector3(1.6f, 0f, 0f), 0f, 1f);
        screen.MoveMouse(click);
        Run(3);

        mine.Member.Hidden = true;
        Run(3);
        var hidden = Over();
        mine.Member.Hidden = false;
        Run(3);
        Check($"self mouse: while one's own body is not drawn (first person), it is not under the mouse ({Says(hidden)}); drawn again, it is ({Says(Over())})",
            hidden == null && Over() is { } shown && ReferenceEquals(shown.Spot, belly));

        game.Config.ActsOnSelf = false;
        Run(3);
        Check($"self mouse: switched off again, one's own belly is not under the mouse ({Says(Over())})", Over() == null);

        // In a round alone it is again, and a hold let go of stays, for the menu's sake; with the round it goes, Touch myself on or off.
        foreach (var always in new[] { false, true })
        {
            (game.Config.IntimateMode, game.Config.ActsOnSelf) = (true, always);
            Run(5);
            var started = game.Plugin.Intimate.OpenMenu();
            Run(5);
            screen.MoveMouse(click);
            Run(2);
            screen.Press(click);
            Run(40);
            screen.Release();
            Run(60);
            bool Holds() => me.Hands.Any(h => h.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } act && ReferenceEquals(act.Spot, belly));
            var (stayed, there) = (game.Plugin.Acts.Kept.Count, Holds());
            game.Plugin.Intimate.EndRound();
            Run(90);
            var (after, gone) = (game.Plugin.Acts.Kept.Count, !Holds());
            Run(200);
            game.Plugin.Intimate.OpenMenu();
            Run(60);
            Check($"self mouse: in a round alone ({started}), Touch myself {(always ? "on" : "off")}: let go, the hand stays ({stayed}, {there}); the round ends and it comes off ({after} left, {gone}), and the next one does not bring it back ({game.Plugin.Acts.Kept.Count}, {!Holds()})",
                started == Entwine.Intimate.IntimateService.MenuAsked.Started && stayed == 1 && there && after == 0 && gone && game.Plugin.Acts.Kept.Count == 0 && !Holds());
            game.Plugin.Intimate.EndRound();
            Run(200);
        }

        // The key comes up a moment before the mouse button: in a round alone the hand stays all the same, and outside of one it does not.
        foreach (var round in new[] { true, false })
        {
            game.Config.ActsOnSelf = true;
            if (round)
                game.Plugin.Intimate.OpenMenu();
            Run(5);
            screen.MoveMouse(click);
            Run(2);
            screen.Press(click);
            Run(40);
            keys = false;
            Run(4);
            screen.Release();
            Run(4);
            keys = true;
            Run(90);
            var there = me.Hands.Any(h => h.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } act && ReferenceEquals(act.Spot, belly));
            Check($"self mouse: the key let go before the button, {(round ? "in a round alone the hand stays" : "with Holds stay off the hand comes off")} ({game.Plugin.Acts.Kept.Count} kept, {there})", there == round && game.Plugin.Acts.Kept.Count == (round ? 1 : 0));
            game.Plugin.Intimate.EndRound();
            Run(200);
        }

        game.Config.ActsOnSelf = false;
    }
}
