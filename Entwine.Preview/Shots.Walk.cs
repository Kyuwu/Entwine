using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Windows;

namespace Entwine.Preview;

internal static partial class Shots
{
    /// <summary> Walks a window's page on a pretend screen: draws frames, opens and shuts every fold, and turns the wheel until the page stops. </summary>
    private sealed class Walker
    {
        private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

        public readonly Screen Screen;
        public readonly Vector2 At = new(20, 20);

        /// <summary> The frame ImGui counted last, for marks that say in which frame they were made. </summary>
        public int Frame { get; private set; }

        public Walker(int width, int height)
        {
            // Drawn larger (ENTWINE_ZOOM), the picture is also a little taller, so the window is whole in it.
            Screen = Zoom == 1f ? new Screen(width, height, fonts) : new Screen((int)(width * Zoom), (int)((height + 40) * Zoom), fonts, Zoom);
            var screen = Screen;
            Theme.PushIconFont = () =>
            {
                ImGui.PushFont(screen.IconFont);
                return FontPop.Instance;
            };
            Ui.PagesSeen = new Dictionary<string, (float At, float Most, float Length)>();
        }

        public void Frames(Window window, Vector2 size, int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                Screen.Frame(() =>
                {
                    window.PreDraw();
                    ImGui.SetNextWindowPos(At);
                    ImGui.SetNextWindowSize(size * Zoom);
                    ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
                    window.Draw();
                    ImGui.End();
                    window.PostDraw();
                    Frame = ImGui.GetFrameCount();
                });
            }
        }

        /// <summary> Where a scrolling page is, how far it can go, and how long it is. </summary>
        public (float At, float Most, float Length) Seen(string page) => Ui.PagesSeen!.TryGetValue(page, out var seen) ? seen : default;

        private static void Folds(object? owner, bool open)
        {
            if (owner == null)
                return;

            foreach (var field in owner.GetType().GetFields(Hidden))
            {
                if (field.FieldType == typeof(bool) && (field.Name.StartsWith("show", StringComparison.Ordinal) || field.Name.EndsWith("More", StringComparison.Ordinal)
                        || field.Name is "more" or "fineTune" or "companionOptionsOpen"))
                    field.SetValue(owner, open);
            }
        }

        /// <summary> Every fold of a window and of what it draws with: the settings' own, the main window's, and the ones behind More. </summary>
        public void AllFolds(Window window, bool open, bool more = true)
        {
            if (more)
                Ui.AllMoreOpen = open;
            Folds(window, open);

            // The settings draw a tab taken out of the main window's row with a main window of their own.
            var drawsTabs = window as MainWindow ?? typeof(SettingsWindow).GetField("tabs", Hidden)!.GetValue(window) as MainWindow;
            if (drawsTabs == null)
                return;

            Folds(drawsTabs, open);
            foreach (var part in new[] { "parts", "intimate", "pages" })
                Folds(typeof(MainWindow).GetField(part, Hidden)!.GetValue(drawsTabs), open);
        }

        /// <summary> The wheel, until the page stops moving: to its end (down) or its top. Slow goes in steps smaller than the window, so no card is skipped. </summary>
        public void Wheel(Window window, Vector2 size, string page, Vector2 mouse, bool down, bool slow = false)
        {
            // The wheel stays for a moment with what it turned last, also when that is on another page: a mouse that moves lets go of it.
            Screen.MoveMouse(mouse + new Vector2(0f, 40f));
            Frames(window, size, 1);
            for (var turn = 0; turn < 600; turn++)
            {
                var before = Seen(page).At;
                Screen.Wheel(mouse, (down ? -1f : 1f) * (slow ? 0.5f : 5f));
                Frames(window, size, 2);
                if (MathF.Abs(Seen(page).At - before) < 0.5f)
                    break;
            }
        }

        public void Done()
        {
            Ui.PagesSeen = null;
            Ui.AllMoreOpen = false;
        }
    }
}
