using System;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

// The mouse on the user's own body, with Touch myself on: on the whole plugin, as for the mouse on somebody else.
internal static partial class PairingChecks
{
    /// <summary>
    /// Aria, the user, seen from in front: her own places under the mouse only with Touch myself on, only where her own
    /// hands get, and not while the game does not draw her (first person); a click pets, a press holds; somebody standing
    /// in front of her comes first under the mouse, also for what they allow only one of pet and hold on, and somebody
    /// standing behind her, whom she covers, does not; and nothing of it is told to pairs.
    /// </summary>
    private static void SelfMouse(string output, string fonts)
    {
        var forward = Vector3.Normalize(new Vector3(0f, -0.15f, -1f));
        using var aria = FakeCharacter.Soft(Vector3.Zero, 0f);
        using var mira = FakeCharacter.Soft(new Vector3(1.6f, 0f, 0f), 0f);
        var game = new FakeGame();
        var screen = new Screen(760, 620, fonts);
        game.LogIn("Aria Vale");
        (game.Config.Enabled, game.Config.HandsEnabled, game.Config.ActsEnabled, game.Config.AdultContent) = (true, false, true, true);

        // Her own places only for resting: nobody else may pet or hold them, which has no say on her own body.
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

        // Aria from in front and a little above, straight on.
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

        // Whatever the user's own hands are said to have done, as pairs would be told it.
        var told = 0;
        var (acted, held) = (game.Deformer.Acted, game.Deformer.Held);
        game.Deformer.Acted = act =>
        {
            told++;
            acted?.Invoke(act);
        };
        game.Deformer.Held = (serial, right, place, on, pull) =>
        {
            told++;
            held?.Invoke(serial, right, place, on, pull);
        };

        var caption = string.Empty;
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

                game.Plugin.Acts.KeepOn = true;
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

        // What is under the mouse to pet, and to hold.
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

        // Off, as it comes: her own body is nothing to the mouse.
        screen.MoveMouse(At(belly.WorldPos));
        Run(2);
        var off = Over();
        Check($"self mouse: with Touch myself off, one's own belly is not under the mouse ({Says(off)})", off == null);

        // On: her own belly is, within reach of her own hands.
        game.Config.ActsOnSelf = true;
        caption = "Touch myself on: the mouse on her own belly";
        Run(3);
        var on = Over();
        Check($"self mouse: with it on, one's own belly is under the mouse, within reach ({Says(on)})", on is { InReach: true } && ReferenceEquals(on.Value.Spot, belly));
        Save("act-self-hover");

        // Never an arm, nor the middle of the thigh, which no hand of hers gets to without leaning over; the top of the thigh,
        // by the hip, is.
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

        // A click: a pet on her own belly with one of her own hands.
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

        // Held: her hand holds her own belly, and the window says so.
        screen.MoveMouse(click);
        Run(2);
        screen.Press(click);
        Run(40);
        var holding = me.Hands.Any(h => h.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } act && ReferenceEquals(act.Spot, belly));
        var status = game.Plugin.Acts.Status;
        screen.Release();
        Run(4);
        Check($"self mouse: the button held, one's own hand holds one's own belly (\"{status}\"); let go, it lets go",
            holding && status == "holding your own belly" && me.Hands.All(h => h.Act is null or { Phase: ActPhase.Return }));
        Run(200);
        Check($"self mouse: nothing of it is told to pairs ({told} told)", told == 0);

        // Mira steps in front of her, between her and the camera: her belly shows where Aria's does, and comes first.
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

        // Mira in front again, her belly for holding only, or for petting only: her belly comes first for what it is for,
        // and Aria's own behind it for nothing.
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

        // Seen through a camera with depth, straight on at belly height: Mira in front of her comes first, and Mira behind
        // her, whom Aria's own body covers, does not, whether or not Aria's hand would get to her.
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

        // While the game does not draw her own body, as in first person, it is nothing to the mouse.
        mine.Member.Hidden = true;
        Run(3);
        var hidden = Over();
        mine.Member.Hidden = false;
        Run(3);
        Check($"self mouse: while one's own body is not drawn (first person), it is not under the mouse ({Says(hidden)}); drawn again, it is ({Says(Over())})",
            hidden == null && Over() is { } shown && ReferenceEquals(shown.Spot, belly));

        // Off again: her own body is nothing to the mouse once more.
        game.Config.ActsOnSelf = false;
        Run(3);
        Check($"self mouse: switched off again, one's own belly is not under the mouse ({Says(Over())})", Over() == null);
    }
}
