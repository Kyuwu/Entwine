using System;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Portraits;

namespace Entwine.Preview;

internal static partial class Shots
{
    private static readonly string[] PicturedBones = ["n_hara", "j_sebo_c", "j_kao", "j_ude_b_l", "j_ude_b_r", "j_te_l", "j_te_r", "j_asi_b_l", "j_asi_b_r", "j_asi_d_l", "j_asi_d_r"];

    /// <summary> The pictures with real bodies: everybody in one stands as they do when that animation plays, in both parts, alone, and only with the switch on. </summary>
    private static void AnimPictures(string root)
    {
        using var scene = new AnimScene(root);
        scene.Game.Config.DeveloperTools = true;
        scene.Until(() => scene.Service.Tiles.Any(t => OwnAnims.Is(t) && t.Name == "Slow dance"));
        var tile = scene.Service.Tiles.First(t => OwnAnims.Is(t) && t.Name == "Slow dance");
        var picture = AnimPicture.Of(tile);
        BodyScene? Asked(string who, Func<BodyScene, bool> good)
        {
            BodyScene? got = null;
            scene.Until(() => (got = scene.Service.Themselves(picture, who)) != null && good(got));
            return got;
        }

        var both = Asked("Lina Faye", _ => true);
        var mine = scene.Service.Mine(tile);
        AnimCheck($"a picture has both, each in their own part ({(both == null ? "nobody" : string.Join(", ", both.Names))})", both != null && both.Names[mine] == "Aria Vale" && both.Names[1 - mine] == "Lina Faye");
        if (both == null)
            return;

        // Nothing is made anew while nothing changes: that takes a worker a moment each time.
        var made = new System.Collections.Generic.HashSet<object>(System.Collections.Generic.ReferenceEqualityComparer.Instance);
        scene.Each = () => made.Add(scene.Service.Themselves(picture, "Lina Faye") ?? (object)string.Empty);
        scene.Run(6f);
        scene.Each = null;
        AnimCheck($"in six seconds of looking at it the picture is made once ({made.Count})", made.Count == 1);

        scene.Service.Play(tile);
        scene.Until(() => scene.Playing == "Slow dance" && scene.Layer.Plays && scene.Layer.Playing("Lina Faye") != null);
        scene.Run(1.5f);
        AnimCheck(Same(both, out var most), most < 20f);

        // The other way round it is another picture, and the one before stays until that one is there.
        scene.Service.Swap();
        var between = scene.Service.Themselves(picture, "Lina Faye");
        var turned = Asked("Lina Faye", s => s.Names[mine] == "Lina Faye");

        // The two go over to it once it is opened on a worker, which the picture is now quicker than.
        var goes = scene.Layer.Playing("Aria Vale");
        scene.Until(() => scene.Layer.Plays && scene.Layer.Playing("Aria Vale") is { } next && !ReferenceEquals(next, goes) || turned != null && Same(turned, out _).Length > 0 && Far(turned) < 20f);
        scene.Run(1.5f);
        AnimCheck($"with the parts changed {(turned == null ? "nobody" : string.Join(", ", turned.Names))}, and there was one all the time: {between != null}", turned != null && between != null);
        if (turned != null)
            AnimCheck(Same(turned, out most), most < 20f);
        scene.Service.Stop();

        var alone = Asked(string.Empty, s => s.Names.Contains(string.Empty));
        AnimCheck("with nobody the other one is nobody", alone != null && alone.Names.Contains("Aria Vale") && alone.Names.Contains(string.Empty));
        AnimCheck("somebody nobody knows is nobody either", Asked("Not Here", s => s.Names.Contains(string.Empty)) != null);

        // One of the user's own who was never out yet looks like the user, as their look is set to.
        AnimCheck("a companion who is not out and looks like the user is shown as the user", Asked("Tali Moon", s => s.Names.All(name => name == "Aria Vale")) != null);
        scene.Game.Config.Companions![1].Look = Entwine.Companions.CompanionLook.Design;
        AnimCheck("one with another look is bones until they were out once", Asked("Tali Moon", s => s.Names.Contains(string.Empty)) != null);
        scene.Game.Config.RealBodies = false;
        AnimCheck("switched off there is none", scene.Service.Themselves(picture, "Lina Faye") == null);
        scene.Game.Config.RealBodies = true;

        float Far(BodyScene shown)
        {
            Same(shown, out var far);
            return far;
        }

        // How far the bones of the picture are from those of the bodies at the same moment, in millimetres at the most.
        string Same(BodyScene shown, out float most)
        {
            var (far, where) = (0f, string.Empty);
            for (var p = 0; p < 2; p++)
            {
                var (body, pose) = (shown.Names[p] == "Aria Vale" ? scene.Aria : scene.Lina, shown.People[p]);
                pose.Move((float)scene.Layer.Clock);
                foreach (var bone in PicturedBones)
                {
                    if (pose.Place(bone) is not { } at)
                        continue;
                    var off = Vector3.Distance(at / pose.Size, body.Character.Now(bone).Pos) * 1000f;
                    if (off > far)
                        (far, where) = (off, $"{shown.Names[p]}'s {bone}");
                }
            }

            most = far;
            return FormattableString.Invariant($"at {scene.Layer.Clock:F2} s of {shown.People[0].Seconds:F2}, drawn {scene.Aria.Character.Now("n_hara").Pos.Y:F2} high: who is in the picture stands as they do in the game: {far:F1} mm off at the most, {where}");
        }
    }
}
