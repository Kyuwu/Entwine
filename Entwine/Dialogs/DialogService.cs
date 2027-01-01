using System;
using System.Collections.Generic;

namespace Entwine.Dialogs;

/// <summary> The user's dialogues: the saved ones, and the one that plays. For the page, a key and /entwine say. On the game's main thread. </summary>
internal sealed class DialogService(Plugin plugin)
{
    public DialogPlayer Player { get; } = new();

    /// <summary> The saved ones, in the user's order. </summary>
    public List<Dialogue> All => plugin.Configuration.Dialogues ??= [];

    /// <summary> Once a game frame, also while nothing is drawn. </summary>
    public void Tick(float dt) => Player.Step(dt);

    public bool IsPlaying(Dialogue one) => Player.Playing != null && Player.Of == one.Id;

    public void Save() => plugin.Configuration.Save();

    /// <summary> One more, with a first box to change that has the user's own name; null with no room. </summary>
    public Dialogue? New()
    {
        var name = plugin.Deformer.LocalName;
        return Add(new Dialogue { Title = Free("New dialogue"), Boxes = [new DialogBox { Name = DialogBox.Clean(name, DialogBox.NameMost, lines: false), Text = "Hello there." }] });
    }

    /// <summary> One made of copied text, and whether some of it was too much; null when there is nothing in it, or no room. </summary>
    public Dialogue? FromText(string? text, out bool leftOut)
        => DialogScript.Read(text, out leftOut) is { Count: > 0 } boxes ? Add(new Dialogue { Title = Free("Pasted"), Boxes = boxes }) : null;

    public Dialogue? Add(Dialogue one)
    {
        if (All.Count >= Dialogue.MostSaved)
            return null;

        All.Add(one);
        Save();
        return one;
    }

    public void Remove(Dialogue one)
    {
        if (IsPlaying(one))
            Player.Stop();
        All.Remove(one);
        plugin.Configuration.KeyBinds?.Remove(Windows.Hotkeys.DialogPrefix + one.Id);
        Save();
    }

    /// <summary> A title no other has: with a number behind it where it is taken. </summary>
    public string Free(string title)
    {
        for (var n = 1; ; n++)
        {
            var made = n == 1 ? title : $"{title} {n}";
            if (!All.Exists(one => one.Title.Equals(made, StringComparison.OrdinalIgnoreCase)))
                return made;
        }
    }

    /// <summary> Plays it, or stops it when it is this one that plays. </summary>
    public void Flip(Dialogue one, string by)
    {
        if (IsPlaying(one))
        {
            Player.Stop();
            return;
        }

        if (Player.Play(one))
            FileLog.Write($"dialogs: one of {one.Boxes.Count} boxes plays ({by})");
    }

    /// <summary> A key of a dialogue was pressed. </summary>
    public void FlipById(string id)
    {
        if (All.Find(one => one.Id == id) is { } one)
            Flip(one, "a key");
    }

    /// <summary> /entwine say: by its title, or the begin of it; nothing after it stops the one that plays. What to say in the chat; empty when it plays. </summary>
    public string Command(string title)
    {
        title = title.Trim();
        if (title.Length == 0 || title.Equals("stop", StringComparison.OrdinalIgnoreCase))
        {
            if (Player.Playing != null)
            {
                Player.Stop();
                return string.Empty;
            }

            return All.Count == 0 ? "You have no dialogues yet. Make one on the Dialogs page of the settings." : $"Say which one: {string.Join(", ", All.ConvertAll(one => one.Title))}.";
        }

        var found = All.Find(one => one.Title.Equals(title, StringComparison.OrdinalIgnoreCase)) ?? All.Find(one => one.Title.StartsWith(title, StringComparison.OrdinalIgnoreCase));
        if (found == null)
            return $"There is no dialogue called {title}.";
        if (found.Boxes.Count == 0)
            return $"{found.Title} has no boxes yet.";

        Player.Play(found);
        FileLog.Write($"dialogs: one of {found.Boxes.Count} boxes plays (a command)");
        return string.Empty;
    }
}
