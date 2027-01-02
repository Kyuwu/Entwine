using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Pops;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The keys for moodles and for effects out of mods, on the Keys page and as they are pressed: with a made-up Moodles and made-up mods. </summary>
internal static partial class Shots
{
    /// <summary> Everything that part of the page shows and where, and a hand that clicks it. </summary>
    private sealed class PopHand(Walker walk, Dalamud.Interface.Windowing.Window window, Vector2 size)
    {
        public List<(string What, Vector2 At)> See()
        {
            var seen = PopPicker.Seen = [];
            walk.Frames(window, size, 1);
            PopPicker.Seen = null;
            return seen;
        }

        public bool Shows(string what) => See().Exists(one => one.What == what);

        public bool Click(string what)
        {
            var drawn = size * Zoom;
            for (var turn = 0; turn < 40; turn++)
            {
                var seen = See();
                var i = seen.FindIndex(one => one.What == what);
                if (i >= 0 && seen[i].At.Y > walk.At.Y + 60f * Zoom && seen[i].At.Y < walk.At.Y + drawn.Y - 20f * Zoom)
                {
                    walk.Screen.Press(seen[i].At);
                    Frames(2);
                    walk.Screen.Release();
                    Frames(4);
                    return true;
                }

                walk.Screen.Wheel(walk.At + drawn * new Vector2(0.97f, 0.6f), -1f);
                Frames(12);
            }

            return false;
        }

        public void Type(string text)
        {
            foreach (var c in text)
                ImGui.GetIO().AddInputCharacter(c);
            Frames(3);
        }

        public void Frames(int count) => walk.Frames(window, size, count);
        public void Save(string name) => walk.Screen.Save(Path.Combine(output, name + ".png"));
    }

    /// <summary> Two made-up mods with effects that are soon over, each so many frames long. </summary>
    private static void PopMods(string root, int frames = 60)
    {
        void Mod(string name, params string[] files)
        {
            Directory.CreateDirectory(Path.Combine(root, name));
            foreach (var file in files)
                File.WriteAllBytes(Path.Combine(root, name, file), AnimEffectFiles.Effect([5], frames + name[0] % 20, []));
            File.WriteAllText(Path.Combine(root, name, "meta.json"), $"{{ \"FileVersion\": 4, \"Name\": \"{name}\", \"DefaultData\": {{ \"Files\": {{ {string.Join(", ", files.Select(f => $"\"vfx/made_up/{f}\": \"{f}\""))} }} }}, \"Groups\": [] }}");
        }

        Mod("Party pack", "confetti.avfx", "little_stars2.avfx", "warm_glow.avfx", "music_notes.avfx");
        Mod("Rainy days", "rain_cloud.avfx", "umbrella.avfx", "warm_glow.avfx");
    }

    private static void PopKeys(Action<string, bool> check)
    {
        var root = Path.Combine(Path.GetTempPath(), $"entwine-preview-popmods-{Environment.ProcessId}");
        var keyboard = new HashSet<int>();
        var windowsKeys = Hotkeys.KeyHeld;
        Hotkeys.KeyHeld = keyboard.Contains;
        try
        {
            PopMods(root);
            var (cozy, sleepy, love, tipsy) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var game = Populated();
            var (config, service, hot) = (game.Config, game.Plugin.Pops, game.Plugin.Hotkeys);
            (config.KeyBinds, config.AdultContent, game.PopMods) = ([], true, root);
            game.PopFile = path => path.Contains("/eid_", StringComparison.Ordinal) ? AnimEffectFiles.Points(("j_kao", 5, default, default)) : null;
            game.Moodles.Has = [(sleepy, "Sleepy", "Sleepy"), (cozy, "[color=Yellow]Cozy[/color]", "[color=Yellow]Cozy[/color]"), (love, "In love", "In love"), (Guid.NewGuid(), "Festival/Tipsy", "Tipsy"), (tipsy, "At home/Tipsy", "Tipsy")];
            game.Bodies[0].Member.Runtime.Race = 101;
            string Said()
            {
                var said = string.Join(" ", game.Plugin.Toasts.All.Select(toast => toast.Message));
                ((List<Toast>)game.Plugin.Toasts.All).Clear();
                return said;
            }

            void Frames(float seconds)
            {
                for (var i = 0; i < (int)MathF.Round(seconds * 60f); i++)
                {
                    game.Frame();
                    service.Tick(1f / 60f);
                }
            }

            // A key goes down and up again; whatever is read aside has its time.
            void Key(int vk)
            {
                keyboard.Add(vk);
                hot.Tick();
                keyboard.Remove(vk);
                hot.Tick();
                var before = game.PopOut.Out.Count;
                for (var i = 0; i < 40 && game.PopOut.Out.Count == before; i++)
                {
                    Frames(0.05f);
                    System.Threading.Thread.Sleep(2);
                }
            }

            const int keyK = 0x4B, keyL = 0x4C;
            var settings = new SettingsWindow(game.Plugin);
            SetPage(settings, SettingsWindow.Page.Keys, "Brio Two");
            var walk = new Walker(840, 660);
            var hand = new PopHand(walk, settings, new Vector2(800, 620));
            hand.Frames(8);

            // A moodle: picked from the list, and its row waits for the key at once.
            check("moodles: the list opens", hand.Click("add moodle") && hand.Shows("find"));
            var listed = hand.See().Where(one => one.What.StartsWith("pick ", StringComparison.Ordinal)).Select(one => one.What[5..]).ToArray();
            check($"moodles: all that are saved, by name and without colours ({string.Join(", ", listed)})", listed.SequenceEqual(["Cozy", "In love", "Sleepy", "Tipsy", "Tipsy"]));
            hand.Save("keys-pops-moodles");
            check($"moodles: two of one name are told apart by where they lie ({string.Join(", ", service.Moodles()!.Select(m => $"{m.Title}: {m.Lies}"))})",
                service.Moodles()!.Select(m => m.Lies).SequenceEqual(["", "", "", "At home", "Festival"]) && service.Moodles()![3].Id == tipsy);
            hand.Type("home");
            check("moodles: and the search finds one by that", hand.See().Count(seen => seen.What.StartsWith("pick ", StringComparison.Ordinal)) == 1);
            hand.Click("pick Tipsy");
            check("moodles: which is the one that is picked", service.All is [{ } home] && home.Moodle == tipsy);
            foreach (var row in service.All.ToArray())
            {
                hot.Choose(Hotkeys.PopPrefix + row.Id);
                service.Remove(row);
            }

            hand.Click("add moodle");
            hand.Type("lov");
            check("moodles: the search leaves the one", hand.Shows("pick In love") && !hand.Shows("pick Cozy"));
            hand.Click("pick In love");
            check("moodles: a pick closes the list, and the row waits for its key", !hand.Shows("pick In love") && service.All is [{ Kind: KeyPopKind.Moodle, Title: "In love" } one] && one.Moodle == love && hot.Choosing == Hotkeys.PopPrefix + one.Id);
            void Chooses(int vk)
            {
                hot.Poll();
                keyboard.Add(vk);
                hot.Poll();
                keyboard.Clear();
                hot.Tick();
            }

            bool on;
            Chooses(keyK);
            check("moodles: the key is its own", hot.Of(Hotkeys.PopPrefix + service.All[0].Id) is { Key: (int)ImGuiKey.K } && hot.Choosing == null);
            on = hand.Click("add moodle") && hand.Click("pick In love");
            check("moodles: the same one picked again is no second row, and the one that is there waits for a key", on && service.All.Count == 1 && hot.Choosing == Hotkeys.PopPrefix + service.All[0].Id);
            hot.Choose(Hotkeys.PopPrefix + service.All[0].Id);

            Key(keyK);
            on = game.Moodles.On.SetEquals([love]);
            Key(keyK);
            check("moodles: a press puts it on, the next takes it off", on && game.Moodles.On.Count == 0);
            game.Moodles.On.Add(love);
            Key(keyK);
            check("moodles: one put on in Moodles itself is taken off by the first press", game.Moodles.On.Count == 0);
            game.Moodles.Tells = false;
            Key(keyK);
            on = game.Moodles.On.Contains(love);
            Key(keyK);
            check($"moodles: where Moodles does not say what is on, it goes by the key ({Said()})", on && game.Moodles.On.Count == 0);
            (game.Moodles.Tells, game.Moodles.Takes) = (true, false);
            Key(keyK);
            var refused = Said();
            (game.Moodles.Tells, game.Moodles.Takes) = (false, true);
            Key(keyK);
            check($"moodles: one that Moodles does not take is said, and the next press tries again ({refused})", refused == PopService.NotTaken && game.Moodles.On.Contains(love) && Said().Length == 0);
            Key(keyK);
            (game.Moodles.Tells, game.PopsAway) = (true, true);
            Key(keyK);
            check("moodles: on the way to another zone a key does nothing and says nothing", game.Moodles.On.Count == 0 && Said().Length == 0);
            game.PopsAway = false;

            // Two plugins that do not know each other's types pass them as text, as Dalamud does: Moodles has kinds of its own in this one.
            var worn = Newtonsoft.Json.JsonConvert.SerializeObject(new List<(int, Guid, int, string, string, string, long, DayOfWeek, int, int, uint, Guid, DayOfWeek, string, string, bool)>
                { (1, love, 2, "In love", "", "", 5L, DayOfWeek.Friday, 1, 1, 3u, cozy, DayOfWeek.Monday, "", "", true) });
            check("moodles: what Moodles says is on is read without its own types, and the one that comes after it is not on", Entwine.Interop.GameMoodles.Has(worn, love) && !Entwine.Interop.GameMoodles.Has(worn, cozy));

            // By Moodles' functions for other plugins the user would lose all they have on at the next logout.
            check($"moodles: they go on and off by the command Moodles has for its user ({Entwine.Interop.GameMoodles.Order(cozy, true)})",
                Entwine.Interop.GameMoodles.Order(cozy, true) == $"/moodle apply self moodle \"{cozy}\"" && Entwine.Interop.GameMoodles.Order(cozy, false) == $"/moodle remove self moodle \"{cozy}\"");

            game.Moodles.Has = [(cozy, "Cozy", "Cozy")];
            Key(keyK);
            var gone = Said();
            game.Moodles.Has = null;
            Key(keyK);
            var none = Said();
            check($"moodles: what cannot be done is said in a line ({gone} {none})", gone == PopService.MoodleGone && none == PopService.NoMoodles && game.Moodles.On.Count == 0);
            game.Moodles.Has = [(cozy, "Cozy", "Cozy"), (love, "In love", "In love"), (sleepy, "Sleepy", "Sleepy")];

            // An effect of a mod.
            hand.Click("add effect");
            for (var i = 0; i < 400 && !hand.Shows("pick Confetti"); i++)
                System.Threading.Thread.Sleep(5);
            listed = hand.See().Where(seen => seen.What.StartsWith("pick ", StringComparison.Ordinal)).Select(seen => seen.What[5..]).ToArray();
            check($"effects: those of every mod, by name ({string.Join(", ", listed)})", listed.SequenceEqual(["Confetti", "Little stars 2", "Music notes", "Rain cloud", "Umbrella", "Warm glow", "Warm glow"]));
            hand.Save("keys-pops-list");
            hand.Type("rainy warm");
            check("effects: the search knows the mod's name too", hand.See().Count(seen => seen.What.StartsWith("pick ", StringComparison.Ordinal)) == 1);
            hand.Click("pick Warm glow");
            check("effects: the row is of that mod, and waits for its key", service.All is [_, { Kind: KeyPopKind.Effect, Mod: "Rainy days", Path: "vfx/made_up/warm_glow.avfx" } two] && hot.Choosing == Hotkeys.PopPrefix + two.Id);
            Chooses(keyL);
            hand.Frames(4);
            walk.Screen.MoveMouse(new Vector2(-1000f, -1000f));
            hand.Frames(4);
            hand.Save("keys-pops-rows");

            config.AnimEffects = false;
            Key(keyL);
            var (member, out1) = (game.Bodies[0].Member, game.PopOut.Out);
            check($"effects: a press shows it on the user, with the effects of animations off ({out1.Count})", out1.Count == 1 && out1[0].Who == 7);
            Key(keyL);
            var twice = out1.Count;
            Frames(1.5f);
            Key(keyL);
            check($"effects: not once more while it is there, and again after ({twice}, {out1.Count})", twice == 1 && out1.Count == 2);
            Frames(1.5f);
            config.Enabled = false;
            Key(keyL);
            var words = Said();
            config.Enabled = true;
            check($"effects: with Entwine off none comes, and a press says why ({words})", out1.Count == 2 && words == config.OffWords);
            game.PopsAway = true;
            Key(keyL);
            game.PopsAway = false;
            Frames(0.5f);
            check("effects: on the way to another zone none comes, and not after it either", out1.Count == 2 && Said().Length == 0);
            member.Runtime.NoAdult = true;
            Key(keyL);
            words = Said();
            member.Runtime.NoAdult = false;
            check($"effects: a body that takes no part in adult content has none ({words})", out1.Count == 2 && words == PopService.NoPart);

            game.EffectsOff(true);
            Key(keyL);
            words = Said();
            game.EffectsOff(false);
            check($"effects: after a patch of the game nobody is sent to Penumbra ({words})", out1.Count == 2 && words == PopShow.NotShown);

            config.AdultContent = false;
            Key(keyL);
            check("effects: without adult content there is no button, no row and no effect, as nobody looked at what it shows; the moodle stays", out1.Count == 2 && Said().Length == 0 && !hand.Shows("add effect") && !hand.Shows("away Warm glow") && hand.Shows("away In love"));
            config.AdultContent = true;
            Directory.Delete(Path.Combine(root, "Rainy days"), true);
            Key(keyL);
            words = Said();
            check($"effects: a mod that is gone is said ({words})", words == PopShow.ModGone && out1.Count == 2);

            // The cross takes the row, and its key with it.
            var id = Hotkeys.PopPrefix + service.All[1].Id;
            hand.Click("away Warm glow");
            check("the cross takes the row away with its key", service.All is [{ Title: "In love" }] && !config.KeyBinds.ContainsKey(id) && config.KeyBinds.Count == 1);
            config.KeyBinds[id] = new KeyChord { Key = (int)ImGuiKey.Q };
            config.Prepare();
            check("a key without its row goes as the settings are read", !config.KeyBinds.ContainsKey(id) && config.KeyBinds.Count == 1 && service.All.Count == 1);
            while (service.Add(KeyPop.Of(Guid.NewGuid(), "One more")) != null)
            {
            }

            hand.Click("add moodle");
            check($"with {service.All.Count} there is no room for another", service.All.Count == KeyPop.Most && !hand.Shows("find"));

            // The mods' folder is on a drive that is away.
            service.Remove(service.All[^1]);
            game.PopMods = root + "-away";
            hand.Click("add effect");
            for (var i = 0; i < 400 && hand.Shows("Looking through your mods..."); i++)
                System.Threading.Thread.Sleep(5);
            check("effects: mods that cannot be read are not said to be empty", hand.Shows("Your mods could not be read.") && !hand.Shows("There are none in your mods."));
            walk.Done();
        }
        finally
        {
            Hotkeys.KeyHeld = windowsKeys;
            PopPicker.Seen = null;
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }
}
