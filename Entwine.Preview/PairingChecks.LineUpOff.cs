using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;

namespace Entwine.Preview;

// Line up through the whole plugin, the way it ends when Entwine is switched off (nothing on either body jumps), and
// a line-up that is on while one of two paired plugins starts anew (both screens agree again).
internal static unsafe partial class PairingChecks
{
    /// <summary>
    /// Lined up face to face with the plug in, Entwine is switched off: the plug eases out against Mira where she is
    /// drawn, and only then does her drawing ease back to where the game has her. The same with Mira really standing
    /// there, for how much the plug moves anyway. A companion lined up eases back with the line-up, not at once.
    /// </summary>
    private static void LineUpSwitchedOff()
    {
        var log = new List<string>();
        void Heard(string line)
        {
            if (line.StartsWith("line-up: switched off", StringComparison.Ordinal))
            {
                lock (log)
                    log.Add(line);
            }
        }

        FileLog.Heard += Heard;
        try
        {
            var lined = PlugSwitchedOff(really: false);
            var there = PlugSwitchedOff(really: true);
            var rootMost = 1.6f * lined.Away / LineUpState.EaseTime / 60f + 0.001f;
            string[] said;
            lock (log)
                said = log.ToArray();
            Check(FormattableString.Invariant($"line up switched off, plug {lined.Depth * 100f:F1} cm in: Aria's plug bones move at most {lined.Plug * 1000f:F1} mm in a frame ({there.Plug * 1000f:F1} with Mira really there), Mira's drawn root {lined.Root * 100f:F1} cm (at most {rootMost * 100f:F1}), and not at all while the plug still has weight ({lined.RootWhilePlug * 1000f:F2} mm); eased out after {lined.Gone:F2} s, one line: {string.Join(" | ", said)}"),
                lined.In && there.In && lined.Plug <= 3f * there.Plug + 0.002f && lined.Root <= rootMost && lined.RootWhilePlug < 0.001f
                && lined.Gone is > 0f and < 1.5f && lined.ShowedWhileEasing
                && said.Length == 1 && said[0] == "line-up: switched off (Entwine is off), with Mira Sol");

            // Fully off, as the deformer runs a frame once nothing eases out any more: whatever is left stops at once.
            using (var scene = new LineUpScene(adult: false))
            {
                scene.Card().LineUp.Toggle!();
                scene.Frames(30);
                lock (scene.Game.Deformer.Gate)
                    scene.Tools.Frame([], null, string.Empty, false, 1f / 60f);
                var left = scene.Tools.LineUpWith("Mira Sol")!;
                Check($"line up: a frame of Entwine fully off stops what is left at once (\"{left.Ended}\"); the deformer only runs one once no line-up shows",
                    !left.On && !left.Showing && !scene.Tools.LineUpShowing);
            }

            // A companion: asked to stand part of the way every frame as the line-up eases out, never let go of at once.
            using (var scene = new LineUpScene(adult: false, SetupSource.Debug, companion: true))
            {
                scene.Card().LineUp.Toggle!();
                scene.Frames(30);
                var asks = (System.Collections.IDictionary)typeof(CompanionService).GetField("lineUpAsks", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(scene.Game.Companions)!;

                // What one frame asks of it: the weight, or -1 for nothing asked this frame.
                float AskedNow()
                {
                    asks.Remove("Lina");
                    scene.Frames(1);
                    return asks.Contains("Lina") ? (((CompanionLineUp Ask, long At))asks["Lina"]!).Ask.Weight : -1f;
                }

                var before = AskedNow();
                scene.Game.Config.Enabled = false;
                var weights = new List<float>();
                for (var f = 0; f < 240; f++)
                    weights.Add(AskedNow());

                var asked = weights.TakeWhile(w => w >= 0f).ToList();
                var steps = new[] { before }.Concat(asked).Zip(asked, (a, b) => a - b).ToList();
                var worst = steps.Count > 0 ? steps.Max() : 1f;
                Check(FormattableString.Invariant($"line up switched off with a companion: it is asked part of the way for {asked.Count} frames as the line-up eases out (worst step {worst:F3} of the way a frame, the last {(asked.Count > 0 ? asked[^1] : -1f):F3}), not let go of at once"),
                    before == 1f && asked.Count >= 15 && worst <= 1.6f / 60f / LineUpState.EaseTime + 0.01f && asked[^1] < 0.01f && steps.All(d => d >= -1e-6f)
                    && weights.Skip(asked.Count).All(w => w < 0f));
            }
        }
        finally
        {
            FileLog.Heard -= Heard;
        }
    }

    private static (bool In, float Depth, float Plug, float Root, float RootWhilePlug, float Away, float Gone, bool ShowedWhileEasing) PlugSwitchedOff(bool really)
    {
        using var scene = new LineUpScene(adult: true, SetupSource.Debug);
        var game = scene.Game;
        game.Plugin.Intimate.Pace = new CountedPace();
        if (really)
        {
            // Mira really stands where the line-up would draw her: 12 cm ahead, facing Aria, 5 cm up.
            scene.Hers.Place(new Vector3(0f, 0.05f, 0.12f), 180f, 1f);
        }
        else
        {
            var card = scene.Card();
            card.LineUp.Toggle!();
            for (var k = 0; k < 12; k++)
                card.LineUp.Nudge!(LineUpAxis.Forward, 1, false);
            for (var k = 0; k < 12; k++)
                card.LineUp.Nudge!(LineUpAxis.Turn, 1, true);
            card.LineUp.Nudge!(LineUpAxis.Up, 1, true);
        }

        scene.Frames(240);
        var plug = scene.Aria.Member.Runtime.Plugs[0];
        var depth = plug.Depth;
        var isIn = LinkEngine.IntimateLinkOf(scene.Aria.Member.Runtime).In;
        string[] bones = ["iv_ochinko_b", "iv_ochinko_c", "iv_ochinko_d", "iv_ochinko_e", "iv_ochinko_f"];
        var last = bones.Select(b => scene.Mine.WorldNow(b)).ToArray();
        var lastRoot = scene.Drawn().Root;
        var away = LineUpMath.Across(lastRoot, LineUpScene.MiraAt);
        float worst = 0f, root = 0f, rootWhilePlug = 0f, gone = -1f;
        var showed = true;
        game.Config.Enabled = false;
        for (var f = 0; f < 300; f++)
        {
            var weighted = plug.Weight > 0.05f;
            scene.Frames(1);
            for (var i = 0; i < bones.Length; i++)
            {
                var w = scene.Mine.WorldNow(bones[i]);
                worst = MathF.Max(worst, Vector3.Distance(w, last[i]));
                last[i] = w;
            }

            var r = scene.Drawn().Root;
            var step = Vector3.Distance(r, lastRoot);
            root = MathF.Max(root, step);
            if (weighted)
                rootWhilePlug = MathF.Max(rootWhilePlug, step);
            lastRoot = r;

            if (!really)
            {
                lock (game.Deformer.Gate)
                {
                    var showing = scene.Tools.LineUpWith("Mira Sol")!.Showing;
                    showed &= showing == scene.Tools.LineUpShowing;
                    if (gone < 0f && !showing)
                        gone = (f + 1) / 60f;
                }
            }
        }

        return (isIn, depth, worst, root, rootWhilePlug, away, gone, showed);
    }

    /// <summary>
    /// Two paired plugins with pets and holds off, adult content and intimate mode off: Aria lines up, then Mira's
    /// plugin starts anew, later Aria's, each long after the knock that went with the press (so the box read as a
    /// plugin starts says nothing). Each time the screen still running notices the other went quiet and knocks again,
    /// and both screens are lined up again within seconds, with the mailbox's real timings otherwise.
    /// </summary>
    private static void LineUpRestartWhileOn()
    {
        var fresh = PairSync.KnockFresh;
        var log = new List<string>();
        void Heard(string line)
        {
            if (line.Contains("knocked for them again", StringComparison.Ordinal))
            {
                lock (log)
                    log.Add(line);
            }
        }

        FileLog.Heard += Heard;
        try
        {
            PairSync.KnockFresh = TimeSpan.FromSeconds(1);
            using var two = new Lovers();
            foreach (var game in new[] { two.Aria, two.Mira })
            {
                game.Config.ActsEnabled = false;
                game.Config.AdultContent = false;
                game.Config.IntimateMode = false;
            }

            two.Live(300);
            var paired = two.Aria.Pairing.StartPairing() & two.Mira.Pairing.StartPairing();
            var ready = paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000);
            var aria = two.Aria.Plugin.Tools;
            aria.ViewOf(aria.Who()).LineUp.Toggle!();
            var on = two.Until(() => two.Mira.Plugin.Tools.LineUpWith("Aria Vale") is { On: true, Weight: 1f }, 6000);
            two.Live(1500);

            bool Agree(bool lined) => two.Aria.Plugin.Tools.LineUpWith("Mira Sol")?.On == lined && two.Mira.Plugin.Tools.LineUpWith("Aria Vale")?.On == lined;

            // Mira's plugin starts anew: the screen still running, Aria's, knocks again once Mira's has gone quiet.
            two.RestartMira();
            var watch = Stopwatch.StartNew();
            var miraBack = two.Until(() => Agree(true), 20000);
            var miraMs = watch.ElapsedMilliseconds;
            var miraStayed = two.Until(() => !Agree(true), 3000) == false;
            var miraCard = two.Mira.Plugin.Tools.ViewOf(two.Mira.Plugin.Tools.Who());

            // Then Aria's, the one who pressed: Mira's screen knocks, and Aria's takes the line-up from it.
            two.RestartAria();
            watch.Restart();
            var ariaBack = two.Until(() => Agree(true), 20000);
            var ariaMs = watch.ElapsedMilliseconds;
            var ariaStayed = two.Until(() => !Agree(true), 3000) == false;
            var ariaCard = two.Aria.Plugin.Tools.ViewOf(two.Aria.Plugin.Tools.Who());
            int knocks;
            lock (log)
                knocks = log.Count;
            Check($"line up on, pets and holds off: Mira's plugin starts anew and both screens are lined up again after {miraMs} ms (Mira's card: \"{miraCard.Status()}\"); then Aria's, after {ariaMs} ms (\"{ariaCard.Status()}\"); {knocks} knocks again",
                ready && on && miraBack && miraStayed && ariaBack && ariaStayed && miraMs < PairService.LineUpUnheard.TotalMilliseconds + 4000
                && ariaMs < PairService.LineUpUnheard.TotalMilliseconds + 4000 && miraCard.LineUp.On && ariaCard.LineUp.On && knocks == 2);

            // Let go on one screen: both let go, and after a while with nothing changed neither writes a live box.
            two.Mira.Plugin.Tools.ViewOf(two.Mira.Plugin.Tools.Who()).LineUp.Toggle!();
            var off = two.Until(() => Agree(false), 6000);
            Check("line up on, after the restarts: Mira lets go and both screens let go", off);
        }
        finally
        {
            FileLog.Heard -= Heard;
            PairSync.KnockFresh = fresh;
        }
    }
}
