using System;
using System.Linq;
using System.Numerics;
using Entwine.Anims;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> One who has the other on their back while the user walks: whoever carries takes steps, the companion or the user, and only with the switches for it. </summary>
    private static void AnimCarries(string root)
    {
        using var scene = new AnimScene(root);
        scene.Game.Config.DeveloperTools = true;
        (scene.Game.Config.AnimWalks, scene.Game.Config.AnimCarrierWalks) = (true, true);
        var there = scene.Until(() => scene.Service.Tiles.Any(t => OwnAnims.Is(t) && t.Name == "Piggyback")) >= 0;
        scene.Service.Play(scene.Service.Tiles.First(t => OwnAnims.Is(t) && t.Name == "Piggyback"));
        var plays = scene.Until(() => scene.Playing == "Piggyback" && scene.Layer.Playing("Lina Faye") != null) >= 0;
        scene.Run(1f);
        var bodies = new[] { scene.Aria, scene.Lina };
        bool Walks(int who) => bodies[who].Member.Runtime.Strides > 0f;
        int Carrier() => scene.Layer.OnFeet("Aria Vale") ? 0 : 1;
        Vector3 Foot(int who) => bodies[who].Character.Now("j_asi_d_l").Pos;
        Vector3[] Rest(int who) => [.. new[] { "j_kosi", "j_sebo_c", "j_kao", "j_te_l", "j_te_r" }.Select(b => bodies[who].Character.Now(b).Pos)];

        // The user sets off, in both parts, and stands again.
        void Goes(bool on) => scene.Each = on ? () => scene.At += new Vector3(0f, 0f, 2.4f * AnimScene.Dt) : null;
        foreach (var time in new[] { "first", "with the parts changed" })
        {
            var carrier = Carrier();
            var (still, foot) = (Walks(0) || Walks(1), Foot(carrier));
            Goes(true);
            scene.Run(1f);
            var (goes, other, step) = (Walks(carrier), Walks(1 - carrier), Vector3.Distance(foot, Foot(carrier)));
            var on = scene.Playing;
            Goes(false);
            scene.Run(1f);
            AnimCheck(FormattableString.Invariant($"{time}: {(carrier == 0 ? "the user" : "the companion")} carries and takes steps while the user walks (it plays: {there} {plays} \"{on}\"; steps {goes}, the other's {other}; a foot {step * 100f:F1} cm off where the animation has it), and none before or after"),
                there && plays && on == "Piggyback" && !still && goes && !other && step > 0.01f && !Walks(0) && !Walks(1));
            if (time != "first")
                break;
            scene.Service.Swap();
            var changed = scene.Until(() => scene.Layer.Plays && Carrier() != carrier) >= 0;
            scene.Run(1.5f);
            AnimCheck("the parts change, and the other one carries", changed);
        }

        // Switched off in the middle of it the two glide, and the hips are where they were.
        var who = Carrier();
        Goes(true);
        scene.Run(1f);
        var stepped = Walks(who);
        scene.Game.Config.AnimCarrierWalks = false;
        scene.Run(1f);
        AnimCheck($"switched off as they walk they glide ({stepped}, then {Walks(who)}), and it goes on ({scene.Playing})", stepped && !Walks(who) && scene.Playing == "Piggyback");

        // Without going on while one walks the first step ends it, as ever.
        (scene.Game.Config.AnimCarrierWalks, scene.Game.Config.AnimWalks) = (true, false);
        scene.Run(0.5f);
        AnimCheck($"with \"Keep playing while walking\" off a step ends it ({scene.Service.State})", scene.Service.State == AnimState.Nothing);
        Goes(false);
        scene.Run(1.5f);
        AnimCheck($"over, both are as the game has them ({scene.Left})", scene.Untouched && !Walks(0) && !Walks(1));

        // And all but the legs of the carrier is the same with steps and without, for the same moment of it.
        scene.Game.Config.AnimWalks = true;
        scene.Service.Play(scene.Service.Tiles.First(t => OwnAnims.Is(t) && t.Name == "Piggyback"));
        scene.Until(() => scene.Playing == "Piggyback");
        scene.Run(1.5f);
        Goes(true);
        scene.Run(1f);
        var (clock, with) = (scene.Layer.Clock, Rest(0).Concat(Rest(1)).ToArray());
        scene.Game.Config.AnimCarrierWalks = false;
        var round = scene.Layer.Round;
        scene.Run(0.5f);
        scene.Until(() => { var part = (scene.Layer.Clock - clock) % round; return part < 0.012 || round - part < 0.012; });
        var most = with.Zip(Rest(0).Concat(Rest(1)), Vector3.Distance).Max();
        AnimCheck(FormattableString.Invariant($"but for the legs nothing is otherwise for the steps ({most * 1000f:F1} mm, a round of {round:F2} s later)"), most < 0.012f);
        Goes(false);
    }
}
