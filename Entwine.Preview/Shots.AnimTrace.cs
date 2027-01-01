using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Entwine.Anims;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

internal static unsafe partial class Shots
{
    private static readonly string[] Traced = ["j_kosi", "j_sebo_a", "j_sebo_b", "j_sebo_c", "j_kubi", "j_kao", "j_ude_a_l", "j_ude_b_l", "j_te_l", "j_ude_a_r", "j_ude_b_r", "j_te_r", "j_asi_a_l", "j_asi_b_l", "j_asi_d_l", "j_asi_e_l", "j_asi_a_r", "j_asi_b_r", "j_asi_d_r", "j_asi_e_r"];

    /// <summary> Real animations of the mods here, as they move: for trying the sounds on. </summary>
    public static int RunAnimTrace(string fontFolder, string target, string[] names)
    {
        const string mods = "E:/DAWNTRAILMODS";
        var root = Path.Combine(Path.GetTempPath(), "entwine-trace");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(target);
        Shots.fonts = fontFolder;
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        MadeUpMods(Path.Combine(root, "mods"));
        using var scene = new AnimScene(root, kept: Path.Combine(AppContext.BaseDirectory, "anims-cache"));
        (scene.Service.ModsFolder, scene.Service.PretendBody) = (() => mods, AnimsBodies.Dressed);
        PairScene.Wears(scene.Aria, AnimsBodies.Dressed(1401)!, 1401, scene.At, scene.Yaw, 1f);
        PairScene.Wears(scene.Lina, AnimsBodies.Dressed(801)!, 801, scene.At, scene.Yaw, 0.97f);
        scene.Open = false;
        scene.Run(1f);
        scene.Open = true;
        scene.Until(() => scene.Service.Ready && scene.Service.Tiles.Count > 10, 60000);
        Console.WriteLine($"{scene.Service.Tiles.Count} tiles, {scene.Service.Tiles.Count(t => t.Adult)} for adults");
        foreach (var name in names)
        {
            var tile = scene.Service.Tiles.FirstOrDefault(t => t.Anim.Cover == name);
            if (tile == null)
            {
                Console.WriteLine($"{name}: not here");
                continue;
            }

            scene.Service.Play(tile);
            if (scene.Until(() => scene.Service.Now == tile && scene.Layer.Clock is > 0.0 and < 1.0, 2000) < 0)
            {
                Console.WriteLine($"{name}: does not play ({scene.Service.WhyNot(tile)})");
                continue;
            }

            scene.Run(0.7f);
            var text = new StringBuilder("{\"name\":\"" + name + "\",\"mod\":" + System.Text.Json.JsonSerializer.Serialize(tile.Anim.Mod) + ",\"sides\":[" + string.Join(",", tile.Anim.Parts.Select(p => $"\"{p.Side}\"")) + "],\"frames\":[");
            for (var k = 0; k < 720; k++)
            {
                scene.Frame();
                text.Append(k > 0 ? "," : "").Append("[").Append(scene.Layer.Clock.ToString("F4", CultureInfo.InvariantCulture)).Append(",\"").Append(scene.Aria.Member.Runtime.FaceCue).Append("\",\"").Append(scene.Lina.Member.Runtime.FaceCue).Append("\",[");
                text.Append(string.Join(",", new[] { scene.Aria, scene.Lina }.SelectMany(body => Traced.Select(bone => body.Character.WorldNow(bone) - scene.At)).Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.X:F4},{p.Y:F4},{p.Z:F4}"))));
                text.Append("]]");
            }

            File.WriteAllText(Path.Combine(target, name.Replace(' ', '-') + ".json"), text.Append("]}").ToString());
            Console.WriteLine($"{name}: {tile.Anim.Mod}, {string.Join("/", tile.Anim.Parts.Select(p => p.Side))}");
            scene.Service.Stop();
            scene.Run(0.5f);
        }

        return 0;
    }
}
