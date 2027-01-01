using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using Entwine.Dialogs;
using Lumina.Data.Files;

namespace Entwine.Windows;

/// <summary> Draws a box of a dialogue as the game draws its own: with the game's empty boxes, the dark bar behind the name and the little stone. Only its pictures are
/// used, none of its windows. </summary>
internal static class DialogDraw
{
    /// <summary> How large a box is before scaling, with the empty edge its picture has. </summary>
    public const float Wide = 680f, High = 180f;

    private const string First = "ui/uld/talk_basic_hr1.tex", Others = "ui/uld/talk_other_hr1.tex", Parts = "ui/uld/talk_hr1.tex";
    private static readonly string[] Files = [First, Others, Parts];
    private const int InFirst = 3, InOthers = 6;

    /// <summary> Where the words are in a box, how large they are at the most and at the least, and how far apart lines are. </summary>
    private const float TextLeft = 78f, TextTop = 50f, TextWide = 516f, TextHigh = 96f, Largest = 19f, Smallest = 8f, LineBy = 1.28f;

    /// <summary> One of the game's pictures; null until it is there. The offline checks put their own here. </summary>
    internal static Func<string, bool, ImTextureID?> Source = static (path, fromMod) => fromMod && Modded ? Plugin.Textures?.GetFromGame(path).GetWrapOrDefault()?.Handle : FromGame(path);

    /// <summary> Whether a mod of the interface gives other boxes than the game: asked now and then, as mods come and go. The offline checks say it themselves. </summary>
    internal static bool Modded
    {
        get
        {
            if (Says is { } says)
                return says;
            if (Plugin.Replaced == null || Environment.TickCount64 < askAgainAt)
                return modded;

            askAgainAt = Environment.TickCount64 + 2000;
            modded = false;
            foreach (var path in Files)
                modded |= !string.Equals(Plugin.Replaced.GetSubstitutedPath(path), path, StringComparison.OrdinalIgnoreCase);
            return modded;
        }
    }

    /// <summary> For the offline checks: what Modded says; null asks the game. </summary>
    internal static bool? Says { get; set; }

    private static bool modded;
    private static long askAgainAt;

    private static readonly Dictionary<string, Task<IDalamudTextureWrap>> pictures = new(StringComparer.Ordinal);

    /// <summary> As the game's own files have it, where Dalamud's GetFromGame gives what a mod of the interface puts there. </summary>
    private static ImTextureID? FromGame(string path)
    {
        if (Plugin.Textures == null)
            return null;
        if (!pictures.TryGetValue(path, out var loads))
            pictures[path] = loads = Load(path);
        return loads.IsCompleted ? loads.GetAwaiter().GetResult().Handle : null;
    }

    private static async Task<IDalamudTextureWrap> Load(string path)
    {
        var file = await Plugin.Data.GetFileAsync<TexFile>(path, CancellationToken.None).ConfigureAwait(false);
        return await Plugin.Textures.CreateFromTexFileAsync(file, $"Entwine {path}").ConfigureAwait(false);
    }

    /// <summary> The plugin goes: its pictures too, also one that is still on its way. </summary>
    internal static void Forget()
    {
        foreach (var loads in pictures.Values)
            _ = loads.ContinueWith(static done => done.Result.Dispose(), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        pictures.Clear();
    }

    /// <summary> The game's own letters, while they are there; null for the plugin's. </summary>
    internal static Func<IDisposable?>? Font;

    /// <summary> For the checks: why a picture could not be had, once. </summary>
    internal static string Trouble { get; private set; } = string.Empty;

    /// <summary> What each look is called, in its order. </summary>
    public static readonly string[] LookNames = ["Plain", "Magic", "System", "Robot", "Shout", "Old", "Burnt", "Cold", "Dark"];

    private static readonly Vector4 Ink = new(0.19f, 0.165f, 0.135f, 1f), Light = new(0.95f, 0.955f, 1f, 1f), Paper = new(0.89f, 0.85f, 0.78f, 1f);

    private static bool IsDark(DialogLook look) => look is DialogLook.System or DialogLook.Robot or DialogLook.Dark;

    private static ImTextureID? Get(string path, bool fromMod)
    {
        try
        {
            return Source(path, fromMod);
        }
        catch (Exception e)
        {
            // Without the picture a plain box is drawn: the words matter more.
            if (Trouble.Length == 0)
                FileLog.Write($"dialogs: the game's picture {path} could not be had: {Trouble = $"{e.GetType().Name}: {e.Message}"}");
            return null;
        }
    }

    /// <summary> The empty box of a look, over this whole rectangle. </summary>
    public static void Empty(ImDrawListPtr list, Vector2 min, Vector2 size, DialogLook look, bool fromMod, float seen = 1f)
    {
        var (file, row, rows) = (int)look < InFirst ? (First, (int)look, InFirst) : (Others, (int)look - InFirst, InOthers);
        if (Get(file, fromMod) is { } picture)
        {
            list.AddImage(picture, min, min + size, new Vector2(0f, row / (float)rows), new Vector2(1f, (row + 1) / (float)rows), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, seen)));
            return;
        }

        var inside = size * new Vector2(0.045f, 0.12f);
        list.AddRectFilled(min + inside, min + size - inside, ImGui.GetColorU32(look switch
        {
            DialogLook.Robot => new Vector4(0.05f, 0.12f, 0.27f, seen),
            DialogLook.System or DialogLook.Dark => new Vector4(0.12f, 0.13f, 0.13f, 0.9f * seen),
            DialogLook.Cold => new Vector4(0.74f, 0.78f, 0.85f, seen),
            _ => Paper with { W = seen },
        }), size.Y * 0.2f);
    }

    /// <summary> A box with its words: "letters" of them are there already, and "next" shows the stone that waits for a click. The scale is against 680 by 180. </summary>
    public static void Box(ImDrawListPtr list, Vector2 min, float scale, DialogBox box, int letters, float seen, bool next, double time)
    {
        Empty(list, min, new Vector2(Wide, High) * scale, box.Look, box.FromMod, seen);
        using var font = Font?.Invoke();
        var ink = ImGui.GetColorU32((IsDark(box.Look) ? Light : Ink) with { W = seen });
        var laid = Lay(box.Text);
        var y = min.Y + TextTop * scale;
        var left = letters;
        foreach (var (from, length) in laid.Lines)
        {
            if (left <= from)
                break;

            var shown = Math.Min(length, left - from);
            if (shown > 0)
                list.AddText(ImGui.GetFont(), laid.Size * scale, new Vector2(min.X + TextLeft * scale, y), ink, box.Text.Substring(from, shown).Replace('\n', ' '));
            y += laid.Size * LineBy * scale;
        }

        if (box.Name.Length > 0)
            Name(list, min, scale, box, seen);
        if (next && Get(Parts, box.FromMod) is { } parts)
        {
            var at = min + new Vector2(598f, 116f + 3f * MathF.Sin((float)(time % 1000.0) * 5f)) * scale;
            list.AddImage(parts, at, at + new Vector2(22f, 30f) * scale, new Vector2(560f / 648f, 0f), new Vector2(604f / 648f, 60f / 72f), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, seen)));
        }
        else if (next)
        {
            var at = min + new Vector2(609f, 130f) * scale;
            list.AddTriangleFilled(at + new Vector2(-7f, -8f) * scale, at + new Vector2(7f, -8f) * scale, at + new Vector2(0f, 8f) * scale, ImGui.GetColorU32(new Vector4(0.75f, 0.55f, 0.2f, seen)));
        }
    }

    private static void Name(ImDrawListPtr list, Vector2 min, float scale, DialogBox box, float seen)
    {
        var name = box.Name;
        var at = min + new Vector2(44f, -9f) * scale;
        var wide = MathF.Max(330f, 60f + Width(name, 18f) * 1.25f);
        if (Get(Parts, box.FromMod) is { } parts)
            list.AddImage(parts, at, at + new Vector2(wide, 44f) * scale, Vector2.Zero, new Vector2(556f / 648f, 1f), ImGui.GetColorU32(new Vector4(1f, 1f, 1f, seen)));
        else
            list.AddRectFilled(at + new Vector2(4f, 8f) * scale, at + new Vector2(wide * 0.8f, 36f) * scale, ImGui.GetColorU32(new Vector4(0.08f, 0.08f, 0.08f, 0.75f * seen)), 10f * scale);
        list.AddText(ImGui.GetFont(), 18f * scale, at + new Vector2(26f, 11f) * scale, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, seen)), name);
    }

    // ---- the lines ----

    /// <summary> Where each line begins and how long it is, and how large the letters are: as large as they come, smaller for a text that would not fit. </summary>
    private sealed record Laid(List<(int From, int Length)> Lines, float Size);

    // Laid out once for each text and font: the words of a box never jump to another line as its letters come.
    private static readonly Dictionary<(string Text, nint Font), Laid> known = new();

    private static unsafe Laid Lay(string text)
    {
        var key = (text, (nint)ImGui.GetFont().Handle);
        if (known.TryGetValue(key, out var laid))
            return laid;

        var size = Largest;
        var lines = Wrap(text, size);
        while (lines.Count * size * LineBy > TextHigh && size > Smallest)
        {
            size -= 0.5f;
            lines = Wrap(text, size);
        }

        // Too many short lines: they run on without their breaks.
        if (lines.Count * size * LineBy > TextHigh)
            lines = Wrap(text, size, breaks: false);
        if (known.Count > 200)
            known.Clear();
        return known[key] = new Laid(lines, size);
    }

    /// <summary> For the checks: whether a text stays inside the box, and whether every letter of it is on a line. </summary>
    internal static (bool Inside, bool Whole, int Lines, float Size) Fits(string text)
    {
        var (lines, size) = Lay(text);
        var (inside, at, whole) = (lines.Count * size * LineBy <= TextHigh, 0, true);
        foreach (var (from, length) in lines)
        {
            // Between two lines only the space or the new line that parts them may be left out.
            whole &= from >= at && string.IsNullOrWhiteSpace(text[at..from]);
            inside &= length <= 1 || Width(text.Substring(from, length).Replace('\n', ' '), size) <= TextWide + 0.5f;
            at = from + length;
        }

        return (inside, whole && string.IsNullOrWhiteSpace(text[at..]), lines.Count, size);
    }

    /// <summary> How wide some words are at this size, before scaling. </summary>
    private static float Width(string text, float size) => ImGui.CalcTextSize(text).X * size / ImGui.GetFontSize();

    private static List<(int From, int Length)> Wrap(string text, float size, bool breaks = true)
    {
        // A break that is left out is drawn as a space, so it is measured as one.
        if (!breaks)
            text = text.Replace('\n', ' ');
        var lines = new List<(int, int)>();
        for (var from = 0; from <= text.Length;)
        {
            var end = breaks ? text.IndexOf('\n', from) : -1;
            end = end < 0 ? text.Length : end;
            var (start, broke) = (from, from);
            for (var i = from; i <= end; i++)
            {
                if (i < end && text[i] is not (' ' or '\n'))
                    continue;

                if (Width(text[start..i], size) > TextWide)
                {
                    // One word wider than the box is cut where it is full.
                    if (broke == start)
                    {
                        var fits = start + 1;
                        while (fits < i && Width(text[start..(fits + 1)], size) <= TextWide)
                            fits++;
                        broke = fits;
                    }

                    lines.Add((start, broke - start));
                    start = broke < end && text[broke] is (' ' or '\n') ? broke + 1 : broke;
                    broke = start;
                    if (Width(text[start..i], size) > TextWide)
                    {
                        i = start;
                        continue;
                    }
                }

                broke = i;
            }

            lines.Add((start, end - start));
            from = end + 1;
        }

        return lines;
    }
}
