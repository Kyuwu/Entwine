using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dalamud.Bindings.ImGui;
using Entwine.Anims;
using Entwine.Portraits;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> What the windows do with the people of a picture as themselves, without a graphics card to paint them; and Escape in the search of the tab. </summary>
    private static int BodyChecks(ManyAnims many)
    {
        var failed = 0;
        void Check(string name, bool ok)
        {
            failed += ok ? 0 : 1;
            if (!ok)
                Console.WriteLine($"  FAILED: animations tab, bodies: {name}");
        }

        BonesAgain(many, Check);
        NextMadeReady(many, Check);
        EscapeInSearch(many, Check);
        return failed;
    }

    /// <summary> Paints nobody, and says it did while it works. </summary>
    private sealed class PretendPictures : IBodyPictures
    {
        public int Drops;
        public bool Works { get; set; } = true;
        public bool Paint(BodyFigure figure, BodyScene scene, Vector2 room, float scale, float time, in BodyLight light) => figure.Painted = true;
        public bool Paint(BodyFigure figure, PairSitting two, in BodyCamera camera, Vector2 room, in BodyLight light) => figure.Painted = true;
        public bool Paint(BodyFigure figure, FaceSitting one, Vector2 room, in BodyLight light) => figure.Painted = true;
        public nint Shown(BodyFigure figure) => figure.Painted ? 1 : 0;
        public void Drop(BodyFigure figure) => (figure.Painted, Drops) = (false, Drops + 1);
    }

    /// <summary> A picture that stands still, shown as real bodies, is one of bones as soon as those are gone. </summary>
    private static void BonesAgain(ManyAnims many, Action<string, bool> check)
    {
        var stage = many.Stage();
        var picture = AnimPicture.Of(stage.Tiles[0]);
        stage.Bodies = (BodyScene)RuntimeHelpers.GetUninitializedObject(typeof(BodyScene));
        var kind = typeof(MainWindow).GetNestedType("MovingPicture", BindingFlags.NonPublic)!;
        var (card, draw, pictures) = (Activator.CreateInstance(kind, true)!, kind.GetMethod("Draw")!, new PretendPictures());
        var screen = new Screen(300, 200, fonts);

        // How many corners the card adds to the window.
        int Corners()
        {
            var added = 0;
            screen.Frame(() =>
            {
                ImGui.SetNextWindowSize(new Vector2(300f, 200f));
                ImGui.Begin("card");
                var list = ImGui.GetWindowDrawList();
                var before = list.VtxBuffer.Size;
                draw.Invoke(card, [list, pictures, stage, "Lina Faye", picture, 0, true, new Vector2(20f), new Vector2(200f, 150f), 0.5f, 1f, false, 0f, 1f]);
                added = list.VtxBuffer.Size - before;
                ImGui.End();
            });
            return added;
        }

        for (var i = 0; i < 200 && Corners() == 0; i++)
            System.Threading.Thread.Sleep(5);
        for (var i = 0; i < 60; i++)
            Corners();
        var bodies = Corners();
        stage.Bodies = null;
        var (bones, still) = (Corners(), Corners());
        check($"a picture that stands still has its bones as soon as the bodies are gone ({bodies} corners, then {bones} and {still})", bodies == 4 && bones > 100 && still == bones && pictures.Drops > 0);
    }

    /// <summary> Under the mouse the people of the next one of a folder are asked for before it is its turn. </summary>
    private static void NextMadeReady(ManyAnims many, Action<string, bool> check)
    {
        var stage = many.Stage();
        var game = CompanionGame(("Lina Faye", Following));
        (game.Animations, game.Portraits) = (stage, new BodyPictures(static () => 0));
        var main = new MainWindow(game.Plugin);
        main.Show(MainWindow.Tab.Animations);
        Settle(main, AnimSize);
        var hand = new Hand(main, AnimSize);
        hand.Frames(4);
        string Now() => hand.Seen.Pictures.First(p => p.Folder == "Sitting").Name;
        var shown = hand.Seen.Pictures.Select(p => p.Name).ToHashSet();
        stage.Sat.Clear();
        hand.Frames(4);
        var before = stage.Sat.Except(shown).ToList();
        hand.Rest(hand.On("Sitting"));
        hand.Frames(4);
        var (first, next) = (Now(), stage.Sat.Except(shown).ToList());
        for (var i = 0; i < 40 && Now() == first; i++)
        {
            hand.Frames(5);
            System.Threading.Thread.Sleep(5);
        }

        check($"under the mouse the people of the next one are asked for before its turn (before: {before.Count}; then {string.Join(", ", next)}; its turn: {Now()})", before.Count == 0 && next.Count == 1 && Now() == next[0] && Now() != first);
        hand.Rest(new Vector2(-1000f));
    }

    /// <summary> Escape ends the typing in the search and does not shut the window with it: as a tab, and as a page of the settings. </summary>
    private static void EscapeInSearch(ManyAnims many, Action<string, bool> check)
    {
        var game = CompanionGame(("Lina Faye", Following));
        game.Animations = many.Stage();
        game.Config.MainShown = MainMenu.Switched(null, MainItem.Animations, false);
        var settings = new SettingsWindow(game.Plugin);
        settings.ShowTab(MainItem.Animations);
        var page = new Vector2(800f, 580f);
        foreach (var (where, window, size) in new (string, Dalamud.Interface.Windowing.Window, Vector2)[] { ("the main window", AnimTab(many.Stage()), AnimSize), ("the settings", settings, page) })
        {
            Settle(window, size);
            var hand = new Hand(window, size);
            hand.Frames(4);
            var free = window.RespectCloseHotkey;
            hand.Click(hand.Seen.Search);
            hand.Frames(2);
            var typing = window.RespectCloseHotkey;
            ImGui.GetIO().AddKeyEvent(ImGuiKey.Escape, true);
            hand.Frames(4);
            var held = window.RespectCloseHotkey;
            ImGui.GetIO().AddKeyEvent(ImGuiKey.Escape, false);
            hand.Frames(2);
            System.Threading.Thread.Sleep(300);
            hand.Frames(2);
            check($"in {where} Escape ends the search and not the window (may shut it: {free}, typing {typing}, key held {held}, then {window.RespectCloseHotkey})", free && !typing && !held && window.RespectCloseHotkey);
        }
    }
}
