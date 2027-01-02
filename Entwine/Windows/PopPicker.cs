using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Entwine.Pops;

namespace Entwine.Windows;

/// <summary> The list a moodle of the user's or an effect of one of their mods is picked from, with a search: on the Keys page and on the Intimate tab. </summary>
/// <param name="none"> Its first line is None, for a place that has something picked. </param>
internal sealed class PopPicker(Plugin plugin, bool none = false)
{
    public const string None = "None";

    /// <summary> So many moodles are shown of a long list, and so many effects. </summary>
    private const int MostShown = 100;

    /// <summary> What can be picked: its name, what is small beside it, what else the search finds it by, and what it becomes. </summary>
    private sealed record Choice(string Name, string Beside, string Also, Func<KeyPop?> Pick);

    private static readonly Choice Nothing = new(None, string.Empty, string.Empty, static () => null);

    /// <summary> A line of the list: something to pick, or only words; "Title": of the part below. </summary>
    private readonly record struct Line(Choice? One, string Words, bool Title = false);

    private readonly List<Line> lines = new();
    private string text = string.Empty;
    private IReadOnlyList<Choice>? moodles, effects;
    private IReadOnlyList<PopEffect>? effectsFrom;
    private bool asksMoodles, asksEffects, effectsCome, focus;
    private (string Text, object? Moodles, object? Effects, string Words) madeOf;
    private bool made;

    /// <summary> How many fit what is typed, and how many of those are not in the list as it would be too long. </summary>
    private int found, hidden;

    /// <summary> For the offline checks: while it is not null, what the list and the buttons that open it show, and where. </summary>
    internal static List<(string What, Vector2 At)>? Seen { get; set; }

    internal static void See(string what) => Seen?.Add((what, (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f));

    /// <summary> Opens it at the mouse with what there is now: the moodles, the effects, or both under each other. </summary>
    public void Open(string popup, bool withMoodles, bool withEffects)
    {
        (text, focus, made, asksMoodles, asksEffects) = (string.Empty, true, false, withMoodles, withEffects);
        if (withMoodles)
            moodles = Moodles(plugin.Pops.Moodles());
        if (withEffects)
            effectsCome = plugin.Pops.LookForEffects();
        ImGui.OpenPopup(popup);
    }

    /// <summary> Every frame: true when something was picked in it, which is null for None. </summary>
    public bool Draw(string popup, out KeyPop? picked)
    {
        picked = null;

        // As large with one line as with a hundred.
        ImGui.SetNextWindowSize(new Vector2(340f, 330f) * Theme.Scale);
        if (!ImGui.BeginPopup(popup, ImGuiWindowFlags.NoMove))
            return false;

        if (asksEffects && !ReferenceEquals(effectsFrom, plugin.Pops.Effects))
            (effectsFrom, effects) = (plugin.Pops.Effects, Effects(plugin.Pops.Effects));
        var done = DrawList(ref picked);
        if (done)
            ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
        return done;
    }

    private static IReadOnlyList<Choice>? Moodles(IReadOnlyList<(Guid Id, string Title, string Lies)>? saved)
    {
        if (saved == null)
            return null;
        var all = new List<Choice>(saved.Count);
        foreach (var (id, title, lies) in saved)
            all.Add(new Choice(title, lies, string.Empty, () => KeyPop.Of(id, title)));
        return all;
    }

    private static IReadOnlyList<Choice>? Effects(IReadOnlyList<PopEffect>? found)
    {
        if (found == null)
            return null;
        var all = new List<Choice>(found.Count);
        foreach (var one in found)
            all.Add(new Choice(one.Name, one.ModName, one.Path, () => KeyPop.Of(one)));
        return all;
    }

    /// <summary> Why there is no moodle to pick, and why no effect; empty where there are some. </summary>
    private string NoMoodles => moodles == null ? PopService.NoMoodles : moodles.Count == 0 ? "You have no moodles saved in Moodles yet." : string.Empty;
    private string NoEffects => !effectsCome ? PopShow.NeedsPenumbra : effects == null ? "Looking through your mods..."
        : effects.Count > 0 ? string.Empty : plugin.Pops.EffectsFailed ? "Your mods could not be read." : "There are none in your mods.";

    private bool DrawList(ref KeyPop? picked)
    {
        // With nothing to search in there is only the reason; the box comes once the mods were looked through.
        var (noMoodles, noEffects) = (asksMoodles ? NoMoodles : string.Empty, asksEffects ? NoEffects : string.Empty);
        if (!none && noMoodles.Length + noEffects.Length > 0)
        {
            DrawWords(noMoodles.Length > 0 ? noMoodles : noEffects);
            return false;
        }

        if (focus)
            ImGui.SetKeyboardFocusHere();
        focus = false;
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputTextWithHint("##find", "Search", ref text, 48);
        See("find");
        (string Text, object? Moodles, object? Effects, string Words) from = (text, moodles, effects, noMoodles + noEffects);
        if (!made || madeOf != from)
        {
            (madeOf, made) = (from, true);
            Make(noMoodles, noEffects);
        }

        var done = false;
        if (ImGui.BeginChild("list", new Vector2(0f, -(ImGui.GetTextLineHeight() + ImGui.GetStyle().ItemSpacing.Y))))
        {
            for (var i = 0; i < lines.Count; i++)
            {
                if (lines[i].One is not { } one)
                {
                    DrawWords(lines[i].Words, lines[i].Title);
                    continue;
                }

                if (!DrawChoice(i, one))
                    continue;
                (picked, done) = (one.Pick(), true);
            }
        }

        ImGui.EndChild();

        // While the mods are still looked through, what is typed may be there all the same.
        var waits = asksEffects && effectsCome && effects == null;
        var foot = found == 0 && text.Trim().Length > 0 && !waits ? "Nothing by that name." : hidden > 0 ? $"{hidden} more: type more of the name." : string.Empty;
        ImGui.TextColored(Theme.Muted, foot);
        See(foot);
        return done;
    }

    private static void DrawWords(string words, bool title = false)
    {
        Ui.Wrapped(words, title ? Theme.Faint : Theme.Muted);
        See(words);
    }

    private static bool DrawChoice(int i, Choice one)
    {
        var (at, width) = (ImGui.GetCursorScreenPos(), ImGui.GetContentRegionAvail().X);
        ImGui.PushID(i);
        var picked = ImGui.Selectable("##one");
        ImGui.PopID();
        See($"pick {one.Name}");
        var name = Ui.Fit(one.Name, one.Beside.Length > 0 ? width * 0.6f : width);
        var list = ImGui.GetWindowDrawList();
        list.AddText(at, Theme.U32(one == Nothing ? Theme.Muted : Theme.Text), name);
        var used = ImGui.CalcTextSize(name).X + 12f * Theme.Scale;
        var beside = Ui.Fit(one.Beside, width - used);
        list.AddText(at + new Vector2(width - ImGui.CalcTextSize(beside).X, 0f), Theme.U32(Theme.Faint), beside);
        return picked;
    }

    /// <summary> The lines for what is typed now: None, then the moodles and the effects by name, each part under its own word where there are both. </summary>
    private void Make(string noMoodles, string noEffects)
    {
        lines.Clear();
        found = hidden = 0;
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (none && words.Length == 0)
            lines.Add(new Line(Nothing, string.Empty));
        if (asksMoodles)
            Add(moodles, noMoodles, "Moodles", words);
        if (asksEffects)
            Add(effectsCome ? effects : null, noEffects, "Effects from your mods", words);
    }

    private void Add(IReadOnlyList<Choice>? all, string whyNot, string title, string[] words)
    {
        var (both, at, here) = (asksMoodles && asksEffects, lines.Count, 0);

        // Also while something is typed: that there are none, or none yet, is why none are found.
        if (whyNot.Length > 0)
            lines.Add(new Line(null, whyNot));

        // Those with every word of it in their name, their mod's or their path.
        foreach (var one in all ?? [])
        {
            if (!Array.TrueForAll(words, word => one.Name.Contains(word, StringComparison.OrdinalIgnoreCase) || one.Beside.Contains(word, StringComparison.OrdinalIgnoreCase) || one.Also.Contains(word, StringComparison.OrdinalIgnoreCase)))
                continue;
            found++;
            if (++here <= MostShown)
                lines.Add(new Line(one, string.Empty));
            else
                hidden++;
        }

        if (both && lines.Count > at)
            lines.Insert(at, new Line(null, title, Title: true));
    }
}
