using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Entwine.Dialogs;

/// <summary> A dialogue as text, to write quickly and to copy to somebody: "Name (look): what they say [3s]", one box after the other.
/// A line without a name goes on with the box before it, and so does one that begins with a space. Names that would not be read as one stand between quotes. </summary>
internal static class DialogScript
{
    private const string Indent = "  ", Mod = "mod";

    /// <summary> No more of a text is read than this, in letters: as many full boxes as there can be need less. </summary>
    internal const int MostRead = 60_000;

    public static string Write(Dialogue dialogue)
    {
        var made = new StringBuilder();
        foreach (var box in dialogue.Boxes)
        {
            if (made.Length > 0)
                made.Append('\n');
            var name = Begins($"{box.Name}:", out var read, out var none, out _) && read == box.Name && none == default ? box.Name : $"\"{box.Name.Replace('"', '\'')}\"";
            made.Append(name);
            var look = box.Look == DialogLook.Plain ? string.Empty : box.Look.ToString().ToLowerInvariant();
            if (box.FromMod)
                look += look.Length > 0 ? $", {Mod}" : Mod;
            if (look.Length > 0)
                made.Append(name.Length > 0 ? " (" : "(").Append(look).Append(')');
            made.Append(':').Append(' ').Append(box.Text.Replace("\n", "\n" + Indent, StringComparison.Ordinal));
            if (box.Stays == DialogStays.Click)
                made.Append(" [click]");
            else if (box.Stays == DialogStays.Seconds)
                made.Append(string.Create(CultureInfo.InvariantCulture, $" [{box.Seconds:0.##}s]"));
            else if (box.Text.EndsWith(']'))
                made.Append(" [read]");
        }

        return made.ToString();
    }

    /// <summary> The boxes of a text; what is no box is part of the one before. Never more than fit. </summary>
    public static List<DialogBox> Read(string? text) => Read(text, out _);

    /// <summary> The same, and whether words or boxes were left out because there were too many. </summary>
    public static List<DialogBox> Read(string? text, out bool leftOut)
    {
        leftOut = text is { Length: > MostRead };
        if (leftOut)
            text = text![..MostRead];
        var boxes = new List<DialogBox>();
        foreach (var raw in (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = raw.TrimEnd();
            if (Begins(line, out var name, out var drawn, out var said))
            {
                if (boxes.Count >= Dialogue.MostBoxes)
                {
                    leftOut = true;
                    break;
                }

                boxes.Add(new DialogBox { Name = name, Look = drawn.Look, FromMod = drawn.FromMod, Text = said });
            }
            else if (boxes.Count > 0)
            {
                // What is far past the end of a box is not even added: it would be cut anyway.
                if (boxes[^1].Text.Length <= 2 * DialogBox.TextMost)
                    boxes[^1].Text += "\n" + (line.StartsWith(Indent, StringComparison.Ordinal) ? line[Indent.Length..] : line.TrimStart());
                else
                    leftOut = true;
            }
            else if (line.Trim().Length > 0)
            {
                boxes.Add(new DialogBox { Text = line.Trim() });
            }
        }

        foreach (var box in boxes)
        {
            box.Text = box.Text.Trim('\n', ' ');
            Stays(box);
            leftOut |= box.Text.Length > DialogBox.TextMost;
            box.Sanitize();
        }

        return boxes;
    }

    /// <summary> "Name:", "Name (look):", "(look):" or any of them with the name between quotes, at the begin of a line. A colon in the middle of a sentence makes no name of it. </summary>
    private static bool Begins(string line, out string name, out (DialogLook Look, bool FromMod) drawn, out string said)
    {
        (name, drawn, said) = (string.Empty, default, string.Empty);
        if (line.StartsWith(' '))
            return false;

        var quoted = line.StartsWith('"') ? line.IndexOf('"', 1) : -1;
        var colon = line.IndexOf(':', quoted + 1);
        if (colon < 0)
            return false;

        var before = line[(quoted + 1)..colon].Trim();
        said = line[(colon + 1)..].Trim();
        if (before.EndsWith(')') && before.LastIndexOf('(') is >= 0 and var open && LookOf(before[(open + 1)..^1]) is { } found)
            (drawn, before) = (found, before[..open].Trim());
        if (quoted > 0)
        {
            name = line[1..quoted];
            return before.Length == 0;
        }

        name = before;
        return IsName(before);
    }

    /// <summary> "shout", "mod" or "shout, mod"; null when one of the words is something else. </summary>
    private static (DialogLook Look, bool FromMod)? LookOf(string words)
    {
        var drawn = (Look: DialogLook.Plain, FromMod: false);
        foreach (var part in words.Split(','))
        {
            var word = part.Trim();
            var look = Array.FindIndex(Enum.GetNames<DialogLook>(), name => name.Equals(word, StringComparison.OrdinalIgnoreCase));
            if (look >= 0)
                drawn.Look = (DialogLook)look;
            else if (word.Equals(Mod, StringComparison.OrdinalIgnoreCase))
                drawn.FromMod = true;
            else
                return null;
        }

        return drawn;
    }

    /// <summary> Short, and no sentence: "???" and "Dr. Hart" are names, "Stop! he said" is none. </summary>
    private static bool IsName(string before)
    {
        if (before.Length > DialogBox.NameMost || before.IndexOfAny([',', ';', '"']) >= 0)
            return false;

        for (var i = 0; i + 1 < before.Length; i++)
        {
            if (before[i + 1] != ' ' || before[i] is not ('.' or '!' or '?'))
                continue;
            if (before[i] != '.' || i - before.LastIndexOf(' ', i) > 4)
                return false;
        }

        return true;
    }

    /// <summary> "[3s]", "[click]" or "[read]" at the very end says how long it stays. </summary>
    private static void Stays(DialogBox box)
    {
        var open = box.Text.LastIndexOf('[');
        if (open < 0 || !box.Text.EndsWith(']'))
            return;

        var mark = box.Text[(open + 1)..^1].Trim();
        if (mark.Equals("click", StringComparison.OrdinalIgnoreCase))
            box.Stays = DialogStays.Click;
        else if (mark.Equals("read", StringComparison.OrdinalIgnoreCase))
            box.Stays = DialogStays.Read;
        else if (mark.EndsWith('s') && float.TryParse(mark[..^1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
            (box.Stays, box.Seconds) = (DialogStays.Seconds, seconds);
        else
            return;

        box.Text = box.Text[..open].TrimEnd();
    }
}
