using System;
using System.Collections.Generic;
using System.Text;

namespace Entwine.Dialogs;

/// <summary> The looks the game has for its talk box, in the order of its own pictures: the first three are in one file, the others in another. </summary>
public enum DialogLook : byte
{
    Plain,
    Magic,
    System,
    Robot,
    Shout,
    Old,
    Burnt,
    Cold,
    Dark,
}

/// <summary> How long a box stays: as long as it takes to read, so many seconds, or until somebody clicks. </summary>
public enum DialogStays : byte
{
    Read,
    Seconds,
    Click,
}

/// <summary> One box of a dialogue: who speaks, what they say, how it looks and how long it stays. </summary>
public sealed class DialogBox
{
    public const int NameMost = 40, TextMost = 400;
    public const float LeastSeconds = 1f, MostSeconds = 60f;

    public string Name { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public DialogLook Look { get; set; }

    /// <summary> Drawn as the user's own mod of the interface has the look, and not as the game does. Without such a mod it is the game's. </summary>
    public bool FromMod { get; set; }
    public DialogStays Stays { get; set; }

    /// <summary> For <see cref="DialogStays.Seconds"/>: from when it shows until it goes. </summary>
    public float Seconds { get; set; } = 4f;

    public DialogBox Copy() => (DialogBox)MemberwiseClone();

    internal void Sanitize()
    {
        Name = Clean(Name, NameMost, lines: false);
        Text = Clean(Text, TextMost, lines: true);
        if (!Enum.IsDefined(Look))
            Look = DialogLook.Plain;
        if (!Enum.IsDefined(Stays))
            Stays = DialogStays.Read;
        Seconds = float.IsFinite(Seconds) ? Math.Clamp(Seconds, LeastSeconds, MostSeconds) : 4f;
    }

    /// <summary> Without signs nobody can see, on one line unless it may have more, and no longer than this. Never ends in half a sign. </summary>
    internal static string Clean(string? text, int most, bool lines)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var made = new StringBuilder(Math.Min(text.Length, most));
        foreach (var c in text.Replace("\r\n", "\n", StringComparison.Ordinal))
        {
            if (made.Length >= most)
                break;
            if (c == '\n' ? lines : !char.IsControl(c))
                made.Append(c);
        }

        if (made.Length > 0 && char.IsHighSurrogate(made[^1]))
            made.Length--;
        return made.ToString();
    }
}

/// <summary> A dialogue the user made: boxes that show one after the other. </summary>
public sealed class Dialogue
{
    public const int MostSaved = 60, MostBoxes = 40, TitleMost = 40;

    /// <summary> What its key is kept by: never shown, and it stays when the title changes. </summary>
    public string Id { get; set; } = NewId();
    public string Title { get; set; } = string.Empty;
    public List<DialogBox> Boxes { get; set; } = [];

    internal static string NewId() => Guid.NewGuid().ToString("N")[..12];

    public Dialogue Copy() => new() { Title = Title, Boxes = Boxes.ConvertAll(box => box.Copy()) };

    /// <summary> How long all of it takes, in seconds, and whether that waits for a click somewhere. </summary>
    internal (float Seconds, bool Waits) Lasts()
    {
        var (seconds, waits) = (0f, false);
        foreach (var box in Boxes)
        {
            seconds += DialogPlayer.LastsFor(box);
            waits |= box.Stays == DialogStays.Click;
        }

        return (seconds, waits);
    }

    /// <summary> Every one of them within its limits, with a title and an id of its own; never null. </summary>
    internal static List<Dialogue> SanitizeAll(List<Dialogue>? saved)
    {
        var all = saved ?? [];
        all.RemoveAll(one => one == null);
        if (all.Count > MostSaved)
            all.RemoveRange(MostSaved, all.Count - MostSaved);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var one in all)
        {
            one.Title = DialogBox.Clean(one.Title, TitleMost, lines: false).Trim();
            if (one.Title.Length == 0)
                one.Title = "Dialogue";
            if (string.IsNullOrWhiteSpace(one.Id) || !ids.Add(one.Id))
                ids.Add(one.Id = NewId());
            one.Boxes ??= [];
            one.Boxes.RemoveAll(box => box == null);
            if (one.Boxes.Count > MostBoxes)
                one.Boxes.RemoveRange(MostBoxes, one.Boxes.Count - MostBoxes);
            foreach (var box in one.Boxes)
                box.Sanitize();
        }

        return all;
    }
}
