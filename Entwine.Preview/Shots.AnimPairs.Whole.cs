using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using Entwine.Anims;
using Entwine.Tests;

namespace Entwine.Preview;

/// <summary> All that belongs to an animation, on both computers: its beginning, played by both at the same moment, and its effects. </summary>
internal static partial class Shots
{
    private static void PairWhole(string root)
    {
        // A hug whose two begin a hand's width to the side, one of them for longer, with a glow in the hand of the first.
        byte[] With(byte[] pap, byte[] timeline) => [.. pap.AsSpan(0, pap.Length - 16), .. timeline];
        var mods = Path.Combine(root, "mods");
        MadeUpMod(mods, AnimHug, "Gsit 1 2", ("j_pose01", With(AnimPap(new Vector3(0f, 0f, -0.15f), 0f, 2f, 0.03f), AnimEffectFiles.Timeline((15, 0, "vfx/x/glow.avfx", -1, default, default, 0.5f)))), ("j_pose02", AnimPap(new Vector3(0f, 0f, 0.15f), 180f, 2f, 0.03f)));
        var place = Path.Combine(mods, AnimHug);
        File.WriteAllBytes(Path.Combine(place, "one.pap"), AnimPap(new Vector3(0.1f, 0f, -0.15f), 0f, 1.5f, 0f));
        File.WriteAllBytes(Path.Combine(place, "two.pap"), AnimPap(new Vector3(0.1f, 0f, 0.15f), 180f, 2.5f, 0f));
        File.WriteAllBytes(Path.Combine(place, "glow.avfx"), AnimEffectFiles.Effect([5], 30, []));
        var meta = Path.Combine(place, "meta.json");
        const string emotes = "chara/human/c0101/animation/a0001/bt_common/emote";
        File.WriteAllText(meta, File.ReadAllText(meta).Replace("\"Files\": { ", $"\"Files\": {{ \"vfx/x/glow.avfx\": \"glow.avfx\", \"{emotes}/j_pose01_start.pap\": \"one.pap\", \"{emotes}/j_pose02_start.pap\": \"two.pap\", "));

        using var asks = new PairScene(root);
        using var told = new PairScene(root, told: true);
        MadeUpPairs.Join(asks.Pairs, MiraIs, told.Pairs, MiraIs, 200);
        told.Service.Time = asks.Service.Time;
        var (here, there) = (new NotedEffects(), new NotedEffects());
        byte[]? Game(string path) => path.Contains("/eid_", StringComparison.Ordinal) ? AnimEffectFiles.Points(("j_te_r", 5, default, default)) : null;
        (asks.Service.EffectOut, told.Service.EffectOut, asks.Service.PretendFile, told.Service.PretendFile) = (here, there, Game, Game);
        // What is made ready on a worker gets the time it has in the game, where wanted.
        bool Until(Func<bool> so, int most = 900, int rests = 1)
        {
            for (var i = 0; i < most && !so(); i++)
            {
                asks.On.Frame();
                told.On.Frame();
                Thread.Sleep(rests);
            }

            return so();
        }

        var asked = asks.Ask(AnimHug) && Until(() => told.Toast != null);
        told.Press("Accept");
        var begins = Until(() => asks.Layer.Plays && told.Layer.Plays, rests: 12);
        var (from, other) = (asks.Layer.Clock, told.Layer.Clock);
        AnimCheck(FormattableString.Invariant($"whole: with a pair it begins with its beginning, on both screens ({from:F2} and {other:F2} s before the movement)"), asked && begins && from is > -2.6 and < -2.0 && Math.Abs(from - other) < 0.12);

        var (apart, side, clocks, crossed, frames) = (0f, 0f, 0.0, 0.0, 0);
        for (; frames < 400 && asks.Layer.Clock < 2.0; frames++)
        {
            asks.On.Frame();
            told.On.Frame();
            if (asks.Layer.Clock is > -1.2 and < -0.2)
            {
                side = MathF.Max(side, MathF.Abs(asks.On.OffSpot(asks.Aria).X));
                foreach (var bone in new[] { "j_kosi", "j_te_l", "j_kao" })
                    apart = MathF.Max(apart, Vector3.Distance(asks.Aria.Character.WorldNow(bone), told.Mira.Character.WorldNow(bone)));
                clocks = Math.Max(clocks, Math.Abs(asks.Layer.Clock - told.Layer.Clock));
            }

            if (asks.Layer.Clock >= 0.0 && crossed == 0.0)
                crossed = told.Layer.Clock;
        }

        AnimCheck(FormattableString.Invariant($"whole: in it both screens show the same ({apart * 1000f:F1} mm, {clocks * 1000.0:F0} ms apart; {side:F2} m to the side), and both come into the movement together ({crossed * 1000.0:F0} ms)"),
            side > 0.05f && apart < 0.01f && clocks < 0.06 && Math.Abs(crossed) < 0.06);
        Until(() => here.Out.Count == 1 && there.Out.Count == 1, 300);
        AnimCheck($"whole: the effect shows on both screens, each out of their own mod ({here.Out.Count} and {there.Out.Count})", here.Out.Count == 1 && there.Out.Count == 1);
        // Whoever stays, and whoever is drawn at their spot, is drawn anew: for some frames their body is in the middle of the world. It goes on, and nobody is thrown anywhere.
        var (thrown, turns) = (0f, (asks.Layer.Turn, told.Layer.Turn));
        foreach (var (screen, stays) in new[] { (told, told.Aria), (asks, asks.Aria) })
        {
            var before = stays.Character.WorldNow("j_kosi");

            // Where the game says she stands is not her body's to say, and stays as it is.
            var says = screen.On.Game.Deformer.PlaceSource;
            screen.On.Game.Deformer.PlaceSource = who => ReferenceEquals(who, screen.Mira.Member) ? screen.MiraAt : says?.Invoke(who) ?? who.Runtime.Editor!.GameRootPosition;
            for (var i = 0; i < 40; i++)
            {
                screen.MiraDrawn = i < 25 ? Vector3.Zero : null;
                asks.On.Frame();
                told.On.Frame();
                thrown = MathF.Max(thrown, Vector3.Distance(stays.Character.WorldNow("j_kosi"), before));
            }

            screen.On.Game.Deformer.PlaceSource = says;
        }

        Until(() => false, 60);
        AnimCheck(FormattableString.Invariant($"whole: one of the two is drawn anew, in the middle of the world for a moment: it goes on for both, and the other one stays where they are ({thrown:F2} m)"),
            asks.Playing && told.Playing && thrown < 0.15f && (asks.Layer.Turn, told.Layer.Turn) == turns);

        asks.Service.Swap();
        Until(() => false, 120);
        AnimCheck($"whole: with the parts swapped it goes on ({asks.Layer.Clock - told.Layer.Clock:F2} s apart), without the beginning once more", asks.Layer.Clock > 2.0 && Math.Abs(asks.Layer.Clock - told.Layer.Clock) < 0.06 && asks.Playing && told.Playing);
        asks.Service.Stop();
        Until(() => asks.Home && told.Home, 300);
        AnimCheck("whole: over for both, with the effects", here.Out.Count == 0 && there.Out.Count == 0 && asks.Home && told.Home);
    }
}
