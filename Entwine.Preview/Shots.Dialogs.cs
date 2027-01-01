using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Entwine.Dialogs;
using Entwine.Pairing;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The Dialogs page, in the settings and as a tab, worked by hand, and the box over the game. ENTWINE_ONLY=dialogs runs only these. </summary>
internal static partial class Shots
{
    private static readonly Dictionary<string, nint> gamePictures = new(StringComparer.Ordinal);

    /// <summary> One of the game's own pictures from this computer's game, or null without it. </summary>
    private static unsafe ImTextureID? GamePicture(string path, bool fromMod)
    {
        // The made-up mod: none of the game's pictures, so the flat boxes.
        if (fromMod)
            return null;

        if (!gamePictures.TryGetValue(path, out var number))
        {
            if (GameInstall.Data?.GetFile<Lumina.Data.Files.TexFile>(path) is { } file)
            {
                var from = file.ImageData;
                var pixels = (byte*)NativeMemory.Alloc((nuint)from.Length);
                for (var i = 0; i + 3 < from.Length; i += 4)
                    (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (from[i + 2], from[i + 1], from[i], from[i + 3]);
                number = 50_000 + gamePictures.Count;
                Screen.Pictures[number] = new Texture { Width = file.Header.Width, Height = file.Header.Height, Pixels = (uint*)pixels };
            }

            gamePictures[path] = number;
        }

        if (number == 0)
            return null;

        ImTextureID id = default;
        *(nint*)&id = number;
        return id;
    }

    private static Dialogue Story() => new()
    {
        Id = "story", Title = "At the door",
        Boxes =
        [
            new() { Name = "Mira", Text = "You came back! I was about to eat both portions by myself." },
            new() { Name = "Aria Vale", Text = "Both?!", Look = DialogLook.Shout, Stays = DialogStays.Seconds, Seconds = 2.5f },
            new() { Name = "Mira", Text = "It was going to be a very sad and very delicious evening.\nSit down, it is still warm.", Stays = DialogStays.Click },
        ],
    };

    private static int DialogShots()
    {
        var (passed, failed) = (0, 0);
        void Check(string name, bool ok)
        {
            (passed, failed) = ok ? (passed + 1, failed) : (passed, failed + 1);
            if (!ok)
                Console.WriteLine($"FAIL  dialogs: {name}");
        }

        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        var source = DialogDraw.Source;
        DialogDraw.Source = GamePicture;
        try
        {
            DialogPage(Check);
            DialogOverlay(Check);
            DialogLooks(Check);
        }
        finally
        {
            (DialogDraw.Source, DialogDraw.Says) = (source, null);
            MainWindow.DialogsSeen = null;
        }

        if (GameInstall.Data == null)
            Console.WriteLine("note  dialogs: without the game on this computer the boxes are the plain ones");
        Console.WriteLine($"dialogs: {passed} passed, {failed} failed");
        return failed;
    }

    /// <summary> Everything the page shows and where, and hands that click it. </summary>
    private sealed class DialogHand(Walker walk, Dalamud.Interface.Windowing.Window window, Vector2 size)
    {
        public List<(string What, Vector2 At)> See()
        {
            var seen = MainWindow.DialogsSeen = [];
            walk.Frames(window, size, 1);
            MainWindow.DialogsSeen = null;
            return seen;
        }

        public Vector2? Where(string what) => See() is var seen && seen.FindIndex(one => one.What == what) is >= 0 and var i ? seen[i].At : null;

        public bool Click(string what)
        {
            // Below or above what is seen: turns the wheel over the page until it is there.
            for (var turn = 0; turn < 40; turn++)
            {
                // In a card out of view it is not drawn at all: first up, then down.
                var at = Where(what) ?? walk.At + new Vector2(0f, turn < 20 ? 0f : size.Y);
                if (at.Y > walk.At.Y + 100f && at.Y < walk.At.Y + size.Y - 20f)
                {
                    ClickAt(at);
                    return true;
                }

                walk.Screen.Wheel(walk.At + size * new Vector2(0.97f, 0.6f), at.Y <= walk.At.Y + 100f ? 1f : -1f);
                walk.Frames(window, size, 12);
            }

            return false;
        }

        public void ClickAt(Vector2 at)
        {
            walk.Screen.Press(at);
            walk.Frames(window, size, 2);
            walk.Screen.Release();
            walk.Frames(window, size, 30);
        }

        public void Type(string text)
        {
            foreach (var c in text)
                ImGui.GetIO().AddInputCharacter(c);
            walk.Frames(window, size, 3);
        }

        public void Frames(int count) => walk.Frames(window, size, count);
        public void Save(string name) => walk.Screen.Save(Path.Combine(output, name + ".png"));
    }

    private static void DialogPage(Action<string, bool> check)
    {
        // Nothing chosen: it is a page of the settings, and no tab of the main window.
        var game = Populated(FakeCharacter.WithEverything(Vector3.Zero, 0f));
        var (config, service) = (game.Config, game.Plugin.Dialogs);
        config.Dialogues = [];
        check("it is in the settings and not in the main window until the user switches it on",
            !MainMenu.IsTab(config.MainOrder, config.MainShown, true, MainItem.Dialogs) && MainMenu.InSettings(config.MainOrder, config.MainShown, true).Contains(MainItem.Dialogs));
        var settings = new SettingsWindow(game.Plugin);
        settings.ShowTab(MainItem.Dialogs);
        var size = new Vector2(760, 720);
        var walk = new Walker(800, 760);
        var hand = new DialogHand(walk, settings, size);
        hand.Frames(8);
        check("the settings list it", SettingsWindow.ListSeen.Contains("Dialogs"));
        hand.Save("dialogs-settings-empty");

        check("New makes one and opens it", hand.Click("New") && service.All is [{ Title: "New dialogue", Boxes: [{ Name: "Aria Vale", Text.Length: > 0 }] }] && hand.Where("title") != null);
        var one = service.All[0];
        config.SaveNow();
        check("the text can be clicked", hand.Click("text"));
        ImGui.GetIO().AddKeyEvent(ImGuiKey.End, true);
        hand.Frames(1);
        ImGui.GetIO().AddKeyEvent(ImGuiKey.End, false);
        hand.Frames(1);
        hand.Type(" Come in!");
        hand.Click("box 0");
        check($"the words are in it and will be saved ({one.Boxes[0].Text})", one.Boxes[0].Text.Contains("Come in!") && config.HasUnsaved());

        check("a look is one click", hand.Click("look 4") && one.Boxes[0].Look == DialogLook.Shout);
        check("without a UI mod that changes the boxes there is nothing to choose there", hand.Where("from") == null);
        DialogDraw.Says = true;
        hand.Frames(4);
        check("with one there is, and it starts with the game's own", hand.Where("from") != null && !one.Boxes[0].FromMod);
        one.Boxes[0].FromMod = true;
        hand.Frames(4);
        hand.Save("dialogs-settings-from-mod");
        check("Add a box puts one at the end with the same name and look, and opens it", hand.Click("Add a box") && one.Boxes is [_, { Name: "Aria Vale", Look: DialogLook.Shout, FromMod: true, Text: "" }] && hand.Where("name") is { } nameAt && nameAt.Y > hand.Where("box 1")!.Value.Y);
        check("Duplicate makes one more right behind it", hand.Click("duplicate") && one.Boxes.Count == 3);
        check("Take out takes out that one", hand.Click("take out") && one.Boxes.Count == 2);

        DialogDraw.Says = null;

        // The whole of a real one, and the order by dragging.
        config.Dialogues = [Story(), one];
        settings.ShowTab(MainItem.Dialogs);
        hand.Frames(30);
        check("the page opened anew begins with the list", hand.Where("New") != null && hand.Where("title") == null);
        var tabs = (MainWindow)typeof(SettingsWindow).GetField("tabs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(settings)!;
        tabs.ShowDialogue(one);
        hand.Frames(30);
        check("back goes to the list", hand.Click("back") && hand.Where("New") != null);
        hand.Save("dialogs-settings-list");
        var story = service.All[0];
        tabs.ShowDialogue(story);
        hand.Frames(30);
        hand.Save("dialogs-settings-page");
        hand.Click("box 1");
        hand.Save("dialogs-settings-second");
        // Opened with the third above it closed or open, a box stays under the mouse and is whole on the page.
        hand.Click("box 0");
        var was = hand.Where("box 1")!.Value;
        hand.ClickAt(was);
        var now = hand.Where("box 1")!.Value;
        check($"a box that is opened stays under the mouse, or goes up until all of it is seen ({was.Y:0} to {now.Y:0})", now.Y <= was.Y + 1f && now.Y > walk.At.Y + 60f && hand.Where("take out") is { } last && last.Y < walk.At.Y + size.Y);
        hand.Click("box 0");
        var (from, to) = (hand.Where("move 2")!.Value, hand.Where("move 1")!.Value);
        config.SaveNow();
        walk.Screen.Press(from);
        hand.Frames(2);
        for (var i = 1; i <= 10; i++)
        {
            walk.Screen.MoveMouse(Vector2.Lerp(from, to - new Vector2(0f, 12f), i / 10f));
            hand.Frames(2);
        }

        hand.Save("dialogs-settings-dragged");
        walk.Screen.Release();
        hand.Frames(4);
        check($"a box dragged up by its handle changes places ({string.Join(", ", story.Boxes.Select(box => box.Text[..4]))})", story.Boxes.Select(box => box.Text[..4]).SequenceEqual(["You ", "It w", "Both"]) && config.HasUnsaved());

        check("As text shows all of it as text", hand.Click("As text") && hand.Where("script") != null && hand.Where("box 0") == null);
        hand.Save("dialogs-settings-text");
        check("Use this makes the same boxes of it", hand.Click("use") && hand.Where("box 0") != null && DialogScript.Write(story) == DialogScript.Write(new Dialogue { Boxes = [Story().Boxes[0], Story().Boxes[2], Story().Boxes[1]] }));

        DialogFields(check, hand, tabs, story, size);

        check("Play plays it, and Play again ends it", hand.Click("play") && service.IsPlaying(story));
        hand.Click("play");
        service.Player.Step(0.2f);
        check("ended", service.Player.Playing == null);
        config.KeyBinds = new Dictionary<string, KeyChord> { [Hotkeys.DialogPrefix + story.Id] = new() { Key = 70 } };
        hand.Click("Delete");
        check("one click on Delete only asks", service.All.Count == 2);
        hand.Click("Delete");
        check("the second deletes it, with its key, and goes back to the list", service.All.Count == 1 && !config.KeyBinds.ContainsKey(Hotkeys.DialogPrefix + story.Id) && hand.Where("New") != null);
        walk.Done();

        // As a tab of the main window, for who wants it there; also in the narrowest one.
        config.Dialogues = [Story()];
        config.MainShown = MainMenu.Switched(config.MainShown, MainItem.Dialogs, true);
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Dialogs);
        Shoot("dialogs-tab-list", main, new Vector2(470, 660));
        main.ShowDialogue(config.Dialogues[0]);
        Shoot("dialogs-tab-page", main, new Vector2(470, 660));
        Shoot("dialogs-tab-page-narrow", main, new Vector2(430, 660));
        config.MainShown = MainMenu.Switched(config.MainShown, MainItem.Dialogs, false);
    }

    /// <summary> What the fields keep: words typed before Escape, a text left with the arrow, long words of other scripts, and a typed number of seconds. </summary>
    private static unsafe void DialogFields(Action<string, bool> check, DialogHand hand, MainWindow tabs, Dialogue story, Vector2 size)
    {
        var io = ImGui.GetIO();
        void Key(ImGuiKey key, bool ctrl = false)
        {
            if (ctrl)
                io.AddKeyEvent(ImGuiKey.ModCtrl, true);
            io.AddKeyEvent(key, true);
            hand.Frames(2);
            io.AddKeyEvent(key, false);
            if (ctrl)
                io.AddKeyEvent(ImGuiKey.ModCtrl, false);
            hand.Frames(2);
        }

        var script = typeof(MainWindow).GetField("scriptText", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        string? Script() => (string?)script.GetValue(tabs);

        // The checks have a clipboard of their own: the one of this computer is neither read nor changed.
        var (read, write) = ((nint)io.Handle->GetClipboardTextFn, (nint)io.Handle->SetClipboardTextFn);
        io.Handle->GetClipboardTextFn = (delegate* unmanaged[Cdecl]<void*, byte*>)&Pasted;
        io.Handle->SetClipboardTextFn = (delegate* unmanaged[Cdecl]<void*, byte*, void>)&NotCopied;
        var boxes = story.Boxes;
        story.Boxes = [new() { Name = "Mira", Text = "Hm.", Stays = DialogStays.Seconds }];
        hand.Frames(4);

        hand.Click("text");
        Key(ImGuiKey.End);
        hand.Type(" Yes.");
        Key(ImGuiKey.Escape);
        hand.Frames(4);
        check($"Escape in the text of a box keeps what was typed ({story.Boxes[0].Text})", story.Boxes[0].Text == "Hm. Yes.");

        pasted = string.Concat(Enumerable.Repeat("\u3042", 140));
        hand.Click("text");
        Key(ImGuiKey.A, ctrl: true);
        Key(ImGuiKey.Delete);
        Key(ImGuiKey.V, ctrl: true);
        check($"140 Japanese letters can be pasted into an empty field ({story.Boxes[0].Text.Length})", story.Boxes[0].Text == pasted);
        hand.Type(new string('w', 300));
        check($"a field takes no more letters than are kept ({story.Boxes[0].Text.Length})", story.Boxes[0].Text.Length == DialogBox.TextMost);
        Key(ImGuiKey.Escape);

        // The slider of a row ends at its right edge; the row's own mark is at the left, below it.
        hand.Click("seconds");
        var (middle, row) = (hand.Where("text")!.Value.X, hand.Where("seconds")!.Value);
        io.AddKeyEvent(ImGuiKey.ModCtrl, true);
        hand.ClickAt(new Vector2(2f * middle - row.X - 95f, row.Y - 18f));
        io.AddKeyEvent(ImGuiKey.ModCtrl, false);
        hand.Frames(2);
        Key(ImGuiKey.A, ctrl: true);
        hand.Type("45");
        Key(ImGuiKey.Enter);
        check($"45 seconds can be typed on the slider ({story.Boxes[0].Seconds:0.0})", story.Boxes[0].Seconds == 45f);

        hand.Click("As text");
        var top = hand.Where("script")!.Value.Y;
        hand.Click("script");
        Key(ImGuiKey.A, ctrl: true);
        Key(ImGuiKey.Delete);
        hand.Type("Mira: Typed");
        Key(ImGuiKey.Escape);
        hand.Frames(4);
        check($"Escape keeps the text that was typed ({Script()})", Script() == "Mira: Typed");
        hand.Click("back");
        tabs.ShowDialogue(story);
        hand.Frames(30);
        check("the arrow back and the same dialogue again keep it too", Script() == "Mira: Typed" && hand.Where("script") != null);

        check("nothing is left out of a short text", hand.Where("left out") == null);
        pasted = string.Concat(Enumerable.Repeat("Mira: \u3042\n", Dialogue.MostBoxes + 2));
        hand.Click("script");
        Key(ImGuiKey.A, ctrl: true);
        Key(ImGuiKey.V, ctrl: true);
        check("a text with too many boxes says so before it is used, and nothing moves for it", hand.Where("left out") != null && hand.Where("script")!.Value.Y == top);
        hand.Save("dialogs-settings-text-too-long");
        hand.Click("use");
        check("...and right after", story.Boxes.Count == Dialogue.MostBoxes && Script() == null && hand.Where("left out") != null);

        // As long as a dialogue can be, in letters of three bytes each: there is still room for one more.
        story.Boxes = [.. Enumerable.Range(0, Dialogue.MostBoxes).Select(_ => new DialogBox { Name = "Mira", Text = new string('\u3042', DialogBox.TextMost) })];
        script.SetValue(tabs, DialogScript.Write(story));
        hand.Frames(30);
        var whole = Script()!.Length;
        hand.Click("script");
        hand.Type("w");
        check($"the longest dialogue can still be written on as text ({whole} letters, then {Script()!.Length})", Script()!.Length == whole + 1);
        hand.Click("never mind");
        check("Never mind drops the text", Script() == null && hand.Where("left out") == null);

        story.Boxes = boxes;
        hand.Frames(4);
        io.Handle->GetClipboardTextFn = (void*)read;
        io.Handle->SetClipboardTextFn = (void*)write;
    }

    // What the made-up clipboard has, and its bytes for as long as ImGui reads them.
    private static string pasted = string.Empty;
    private static nint pastedBytes;

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static unsafe byte* Pasted(void* user)
    {
        Marshal.FreeCoTaskMem(pastedBytes);
        return (byte*)(pastedBytes = Marshal.StringToCoTaskMemUTF8(pasted));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static unsafe void NotCopied(void* user, byte* text)
    {
    }

    /// <summary> The box over the game: its letters come, a click goes on, a drag only moves it, a right click ends it. </summary>
    private static void DialogOverlay(Action<string, bool> check)
    {
        var game = Populated(FakeCharacter.WithEverything(Vector3.Zero, 0f));
        var (service, story) = (game.Plugin.Dialogs, Story());
        game.Config.Dialogues = [story];
        var window = new DialogWindow(game.Plugin);
        var screen = new Screen(1100, 620, fonts);
        void Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                service.Tick(1f / 60f);
                screen.Frame(() =>
                {
                    if (!window.DrawConditions())
                        return;

                    window.PreDraw();
                    ImGui.Begin(window.WindowName, window.Flags);
                    window.Draw();
                    ImGui.End();
                    window.PostDraw();
                });
            }
        }

        check("nothing shows while nothing plays", !window.DrawConditions());
        check("/entwine say with the begin of its name plays it", service.Command("at the") == string.Empty && service.IsPlaying(story));
        check("...and one it does not know is said", service.Command("nobody") == "There is no dialogue called nobody.");
        Frames(20);
        screen.Save(Path.Combine(output, "dialogs-over-game-letters.png"));
        var (min, max, name, letters) = window.Shown;
        check($"the letters come ({letters})", letters is > 5 and < 30 && name == "Mira");
        check($"it stands low in the middle, whole on the screen ({min.X:0}, {min.Y:0} to {max.X:0}, {max.Y:0})", MathF.Abs((min.X + max.X) * 0.5f - 550f) < 2f && min.Y > 310f && max.Y <= 620f);

        var middle = (min + max) * 0.5f;
        void Click(int button = 0)
        {
            ImGui.GetIO().AddMousePosEvent(middle.X, middle.Y);
            Frames(1);
            ImGui.GetIO().AddMouseButtonEvent(button, true);
            Frames(2);
            ImGui.GetIO().AddMouseButtonEvent(button, false);
            Frames(2);
        }

        Click();
        check("a click shows all its letters", service.Player is { At: 0, AllThere: true });
        screen.Save(Path.Combine(output, "dialogs-over-game.png"));
        Click();
        check("the next goes on", service.Player.At == 1);
        Click();
        screen.Save(Path.Combine(output, "dialogs-over-game-shout.png"));

        screen.Press(middle);
        Frames(2);
        screen.MoveMouse(middle + new Vector2(-120f, -200f));
        Frames(3);
        screen.Release();
        Frames(2);
        check("a drag moves it and does not go on", service.Player.At == 1 && Vector2.Distance(window.Shown.Min, min + new Vector2(-120f, -200f)) < 2f);
        middle += new Vector2(-120f, -200f);
        Click(1);
        Frames(20);
        check("a right click ends it", service.Player.Playing == null);
        service.FlipById("story");
        check("its key plays it, and ends it again", service.IsPlaying(story));
        service.FlipById("story");
        Frames(20);
        check("ended by the key", service.Player.Playing == null);
        check("/entwine say alone lists what there is", service.Command("").Contains("At the door"));
    }

    /// <summary> Every look with a short and a long text: the words stay inside the box, and none is lost. </summary>
    private static void DialogLooks(Action<string, bool> check)
    {
        var screen = new Screen(1420, 5 * 200, fonts);
        var words = "It was going to be a very sad and very delicious evening, and nobody would ever have known about it but me and the cat.";
        screen.Frame(() =>
        {
            for (var i = 0; i < 9; i++)
            {
                var box = new DialogBox { Name = i == 5 ? "A name as long as a name can be, really" : "Mira", Text = i % 2 == 0 ? words : string.Concat(Enumerable.Repeat(words + " ", 4))[..DialogBox.TextMost], Look = (DialogLook)i };
                DialogDraw.Box(ImGui.GetBackgroundDrawList(), new Vector2(15 + i % 2 * 700, 14 + i / 2 * 196), 1f, box, box.Text.Length, 1f, true, 0.3);
            }
        });
        screen.Save(Path.Combine(output, "dialogs-looks.png"));
        check($"the game's pictures are there, or there is no game here ({DialogDraw.Trouble})", GameInstall.Data == null || gamePictures.Values.All(number => number != 0));

        string[] texts = ["", " ", "a", words, new string('w', DialogBox.TextMost), string.Concat(Enumerable.Repeat("ab cd\n", 60)), string.Join('\n', Enumerable.Repeat("twelve lines of this length", 12)), "one\n\ntwo", new string(' ', 90) + "x", "a " + new string('W', 200) + " b"];
        screen.Frame(() =>
        {
            foreach (var text in texts)
            {
                var (inside, whole, lines, size) = DialogDraw.Fits(text);
                check($"a text of {text.Length} letters stays inside and loses none ({lines} lines at {size:0.0})", inside && whole);
            }
        });
    }
}
