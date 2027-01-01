using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Dialogs;

namespace Entwine.Tests;

/// <summary> The user's own dialogues: what is kept of them, how one plays, and its text form both ways. </summary>
internal static class DialogTests
{
    public static void Run(T t)
    {
        Limits(t);
        Plays(t);
        Times(t);
        Scripts(t);
        TooMuch(t);
        AnyScript(t);
    }

    private static void Limits(T t)
    {
        t.Check("dialogs: none saved is an empty list", Dialogue.SanitizeAll(null) is { Count: 0 });
        var odd = new Dialogue { Id = "same", Title = "  ", Boxes = [null!, new DialogBox { Name = new string('n', 99) + "\n", Text = "a\r\nb\tc" + new string('x', 900), Look = (DialogLook)77, Stays = (DialogStays)9, Seconds = float.NaN }] };
        var twin = new Dialogue { Id = "same", Title = "Two\nlines", Boxes = null! };
        var kept = Dialogue.SanitizeAll([odd, null!, twin]);
        var box = kept[0].Boxes.Single();
        t.Check("dialogs: a broken one is mended: a title, a look, a time, and no more words than fit",
            kept.Count == 2 && kept[0].Title == "Dialogue" && box is { Look: DialogLook.Plain, Stays: DialogStays.Read, Seconds: 4f } && box.Name.Length == DialogBox.NameMost && box.Text.Length == DialogBox.TextMost && box.Text.StartsWith("a\nbc"));
        t.Check("dialogs: a title is one line, no boxes is an empty list, and no two have the same id", kept[1].Title == "Twolines" && kept[1].Boxes is { Count: 0 } && kept[0].Id == "same" && kept[1].Id is { Length: 12 });
        var many = Enumerable.Range(0, 100).Select(_ => new Dialogue { Title = "One", Boxes = Enumerable.Range(0, 90).Select(_ => new DialogBox()).ToList() }).ToList();
        t.Check("dialogs: no more than fit, neither dialogues nor boxes", Dialogue.SanitizeAll(many) is { Count: Dialogue.MostSaved } fit && fit.All(one => one.Boxes.Count == Dialogue.MostBoxes));
        t.Check("dialogs: a text cut in the middle of a sign leaves the whole sign out", DialogBox.Clean(new string('a', 9) + "\U0001F497", 10, lines: false) == new string('a', 9));
        var copy = kept[0].Copy();
        copy.Boxes[0].Text = "other";
        t.Check("dialogs: a copy is one of its own", copy.Id != kept[0].Id && kept[0].Boxes[0].Text != "other");
    }

    private static Dialogue Two(DialogStays first, float seconds = 3f)
        => new() { Id = "two", Title = "Two", Boxes = [new() { Name = "Mira", Text = "Hello there.", Stays = first, Seconds = seconds }, new() { Name = "Aria", Text = "Hi!" }] };

    private static float Until(DialogPlayer player, Func<bool> done, float most = 60f)
    {
        var time = 0f;
        while (!done() && time < most)
        {
            player.Step(1f / 60f);
            time += 1f / 60f;
        }

        return time;
    }

    private static void Plays(T t)
    {
        var player = new DialogPlayer();
        t.Check("dialogs: nothing plays at first, and nothing goes wrong then", player is { Playing: null, Box: null, Letters: 0, Seen: 0f } && !player.Play(new Dialogue()));
        player.Next();
        player.Step(1f);

        var two = Two(DialogStays.Click);
        t.Check("dialogs: it begins with the first box and no letters", player.Play(two) && player is { At: 0, Letters: 0, Of: "two" });
        player.Step(0.1f);
        var some = player.Letters;
        t.Check($"dialogs: the letters come one by one ({some} after a tenth of a second)", some is > 0 and < 12 && !player.Waits);
        two.Boxes[0].Text = "Changed while it plays, and much longer than it was.";
        two.Boxes.Clear();
        t.Check("dialogs: writing on while it plays changes nothing of what plays", player.Box?.Text == "Hello there.");
        player.Next();
        t.Check("dialogs: a click shows all of it first", player is { At: 0, AllThere: true, Waits: true });
        for (var i = 0; i < 600; i++)
            player.Step(0.1f);
        t.Check("dialogs: until a click, it waits a minute and longer", player is { At: 0, Waits: true });
        player.Next();
        t.Check("dialogs: the next click goes on", player is { At: 1, Letters: 0 } && player.Box?.Name == "Aria");
        var over = Until(player, () => player.Playing == null);
        t.Check($"dialogs: the last one goes by itself once it is read ({over:0.0} s)", over is > 1f and < 3f && player.Of.Length == 0);

        player.Play(Two(DialogStays.Seconds, 2f));
        var took = Until(player, () => player.At == 1);
        t.Check($"dialogs: two seconds are two seconds ({took:0.00})", MathF.Abs(took - 2f) < 0.05f);
        player.Stop();
        t.Check("dialogs: stopped, it fades and then is gone, and a click does nothing in between", player.Playing != null);
        player.Next();
        t.Check("dialogs: gone right after", Until(player, () => player.Playing == null) < 0.3f);

        var longOne = new Dialogue { Boxes = [new() { Text = new string('w', DialogBox.TextMost), Stays = DialogStays.Seconds, Seconds = 1f }] };
        player.Play(longOne);
        var there = Until(player, () => player.AllThere);
        t.Check($"dialogs: a long text in a short time comes quicker: all of it is there before it goes ({there:0.00} of 1 s)", there < 0.7f);
        var signs = new Dialogue { Boxes = [new() { Text = string.Concat(Enumerable.Repeat("\U0001F497", 30)), Stays = DialogStays.Click }] };
        player.Play(signs);
        var half = false;
        for (var i = 0; i < 200; i++, player.Step(1f / 60f))
            half |= player.Letters % 2 != 0;
        t.Check("dialogs: never half a sign", !half && player.AllThere);
        player.Step(float.NaN);
        player.Step(-5f);
        t.Check("dialogs: a broken time does no harm", player.AllThere);
    }

    private static void Times(T t)
    {
        var brief = DialogPlayer.LastsFor(new DialogBox { Text = "Hi!" });
        var full = DialogPlayer.LastsFor(new DialogBox { Text = new string('a', 200) });
        t.Check($"dialogs: a longer text stays longer (3 letters {brief:0.0} s, 200 letters {full:0.0} s)", brief is > 1f and < 2f && full is > 10f and < 18f);
        var (seconds, waits) = Two(DialogStays.Click).Lasts();
        t.Check("dialogs: all of it is its boxes together, and it says that it waits", waits && MathF.Abs(seconds - DialogPlayer.LastsFor(new DialogBox { Text = "Hello there." }) - brief) < 0.001f && !Two(DialogStays.Read).Lasts().Waits);
    }

    private static bool Same(IReadOnlyList<DialogBox> a, IReadOnlyList<DialogBox> b)
        => a.Count == b.Count && a.Zip(b).All(two => two.First.Name == two.Second.Name && two.First.Text == two.Second.Text && two.First.Look == two.Second.Look && two.First.FromMod == two.Second.FromMod && two.First.Stays == two.Second.Stays
            && (two.First.Stays != DialogStays.Seconds || MathF.Abs(two.First.Seconds - two.Second.Seconds) < 0.006f));

    private static void Scripts(T t)
    {
        var read = DialogScript.Read("Mira: Hello there. [3s]\r\nAria (shout): What?! [click]\n  Again?\n\n(system): The door opens.\nplain words go on\n");
        t.Check($"dialogs: text becomes boxes ({read.Count})", Same(read,
        [
            new() { Name = "Mira", Text = "Hello there.", Stays = DialogStays.Seconds, Seconds = 3f },
            new() { Name = "Aria", Text = "What?! [click]\nAgain?", Look = DialogLook.Shout },
            new() { Text = "The door opens.\nplain words go on", Look = DialogLook.System },
        ]));
        t.Check("dialogs: a sentence with a colon is no name", DialogScript.Read("Listen, all of you: run!").Single() is { Name: "", Text: "Listen, all of you: run!" });
        t.Check("dialogs: ??? and Dr. Hart are names", DialogScript.Read("???: Hm.\nDr. Hart: Next.").Select(box => box.Name).SequenceEqual(["???", "Dr. Hart"]));
        t.Check("dialogs: a box as the UI mod has it is one in the text too, with a look or without", Same(DialogScript.Read("Mira (old, mod): Hm.\nMira (Mod): Hm."), [new() { Name = "Mira", Text = "Hm.", Look = DialogLook.Old, FromMod = true }, new() { Name = "Mira", Text = "Hm.", FromMod = true }]));
        t.Check("dialogs: a look it does not know stays part of the name", DialogScript.Read("Mira (tired): Hm.").Single() is { Name: "Mira (tired)", Look: DialogLook.Plain });
        t.Check("dialogs: nothing in, nothing out", DialogScript.Read(null).Count == 0 && DialogScript.Read(" \n \r\n").Count == 0);
        t.Check("dialogs: too many lines are cut at what fits", DialogScript.Read(string.Join('\n', Enumerable.Repeat("A: b", 500))).Count == Dialogue.MostBoxes);
        t.Check("dialogs: silly seconds are kept within the limits", DialogScript.Read("A: b [9999s]\nA: b [-3s]").Select(box => box.Seconds).SequenceEqual([DialogBox.MostSeconds, DialogBox.LeastSeconds]));
    }

    /// <summary> A text that is far too long is read as far as it fits, in no time, and it is said that some was left out. </summary>
    private static void TooMuch(T t)
    {
        // Lines that begin with a space never make a box of their own: all of them go into the first one.
        var huge = "A: b\n" + string.Join('\n', Enumerable.Repeat("  " + new string('w', 100), 20_000));
        var before = GC.GetAllocatedBytesForCurrentThread();
        var read = DialogScript.Read(huge, out var leftOut);
        var used = (GC.GetAllocatedBytesForCurrentThread() - before) / 1e6;
        t.Check($"dialogs: two million letters are read without copying them again and again ({used:0.0} MB)", used < 10 && leftOut && read.Single().Text.Length == DialogBox.TextMost);

        var most = new Dialogue { Boxes = Enumerable.Range(0, Dialogue.MostBoxes).Select(i => new DialogBox { Name = "Mira", Text = new string((char)('a' + i % 26), DialogBox.TextMost), Stays = DialogStays.Click }).ToList() };
        t.Check("dialogs: as many full boxes as there can be are all read, and nothing was left out", Same(DialogScript.Read(DialogScript.Write(most), out leftOut), most.Boxes) && !leftOut);
        t.Check("dialogs: one box too many is left out, and that is said", DialogScript.Read(DialogScript.Write(most) + "\nAria: Hi!", out leftOut).Count == Dialogue.MostBoxes && leftOut);
        t.Check("dialogs: one letter too many is left out, and that is said", DialogScript.Read("Mira: " + new string('w', DialogBox.TextMost + 1) + " [3s]", out leftOut).Single() is { Text.Length: DialogBox.TextMost, Seconds: 3f } && leftOut);
    }

    /// <summary> Any dialogue written as text and read again is the same one, however odd its names and words are. </summary>
    private static void AnyScript(T t)
    {
        var random = new Random(4711);
        string[] bits = ["Hello", "there", ":", "(shout)", "(mod)", "[3s]", "[click]", "\n", " ", "\"", "?!", "...", ",", "Mira", "a.b", "\U0001F497", "[", ")", "7", "  "];
        string Words(int most) => string.Join(random.Next(3) == 0 ? "" : " ", Enumerable.Range(0, random.Next(most)).Select(_ => bits[random.Next(bits.Length)]));
        var (wrong, first) = (0, string.Empty);
        for (var i = 0; i < 4000; i++)
        {
            var one = new Dialogue();
            for (var n = random.Next(1, 6); n > 0; n--)
            {
                var box = new DialogBox
                {
                    Name = Words(4).Replace("\n", "").Replace('"', '\'').Trim(), Text = string.Join('\n', Words(9).Split('\n').Select(line => line.TrimEnd())).Trim('\n', ' '), Look = (DialogLook)random.Next(9), FromMod = random.Next(2) == 0,
                    Stays = (DialogStays)random.Next(3), Seconds = 1f + random.Next(0, 80) * 0.25f,
                };
                box.Sanitize();
                one.Boxes.Add(box);
            }

            var text = DialogScript.Write(one);
            if (Same(DialogScript.Read(text), one.Boxes))
                continue;

            wrong++;
            if (first.Length == 0)
                first = text.Replace("\n", "\\n");
        }

        t.Check($"dialogs: 4000 made at random are the same after text and back ({wrong} are not; first: {first})", wrong == 0);
    }
}
