using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> Off in duties and combat: all of Entwine waits there, and goes on by itself after it. </summary>
internal static partial class Shots
{
    private static void WaitsInDuty()
    {
        if (output.Length == 0)
            output = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "shots")).FullName;
        SceneCheck("off in duties and combat: it is on as it comes", new Configuration().OffInDuty);
        foreach (var (what, flag) in new[] { ("combat", ConditionFlag.InCombat), ("a duty", ConditionFlag.BoundByDuty), ("a duty", ConditionFlag.BoundByDuty56), ("a duty", ConditionFlag.BoundByDuty95) })
        {
            var game = PlacedScene(hugs: true);
            var (config, aria, juno) = (game.Config, game.Bodies[0], game.Bodies[1]);
            bool Hugs() => aria.Member.Runtime.HugWeight > 0.9f && !aria.Character.PoseIsUntouched(out _);
            bool Free() => game.Bodies.Where(body => body.Member.Present).All(body => body.Character.PoseIsUntouched(out _));
            // By the plugin's own steps, as the game would have them, and not by the stand-in game's short way.
            void Goes(int frames)
            {
                for (var i = 0; i < frames; i++)
                {
                    foreach (var body in game.Bodies.Where(body => body.Member.Present))
                        body.Character.ResetPose();
                    game.Frame();
                }
            }

            Goes(240);
            var before = Hugs();
            game.Conditions.Add(flag);
            Goes(180);
            var window = new MainWindow(game.Plugin);
            window.Show(MainWindow.Tab.Overview);
            Shoot($"waits-{flag}", window, new Vector2(470, 420));
            var (waits, words, header) = (!config.Works && config.Enabled && Free(), config.OffWords, MainWindow.HeaderSeen);

            // The switch pressed meanwhile is the user's own: what is saved is what they have it at.
            game.Plugin.SetEnabled(false, announce: false);
            var off = !config.Enabled && config.OffWords == "Entwine is off.";
            game.Plugin.SetEnabled(true, announce: false);
            Goes(30);
            var still = config.Enabled && !config.Works && Free();
            game.Conditions.Clear();
            Goes(240);
            SceneCheck($"off in duties and combat: in {what} ({flag}) two who hug let go and nothing of them is touched (\"{words}\" \"{header}\"), and after it they hug again ({before}, {waits}, {still}, {Hugs()})",
                before && waits && off && still && Hugs() && words.Contains(what == "combat" ? "in combat" : "in a duty", StringComparison.Ordinal) && header.EndsWith("It goes on after.", StringComparison.Ordinal));

            config.OffInDuty = false;
            game.Conditions.Add(flag);
            Goes(120);
            var goesOn = config.Works && Hugs();
            config.OffInDuty = true;
            Goes(180);
            SceneCheck($"off in duties and combat: with the switch off they go on in {what} ({flag}), and with it on again they let go there ({goesOn}, {Free()})", goesOn && Free());
            foreach (var body in game.Bodies)
                body.Character.Dispose();
        }
    }
}
