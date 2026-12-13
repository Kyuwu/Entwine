using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine;

/// <summary> A small text log next to the plugin's settings. </summary>
internal static class FileLog
{
    private const long MaxBytes = 2 * 1024 * 1024;

    private const long RepeatWithinMs = 10_000;

    private const long RepeatSaidEveryMs = 60_000;

    private const int MaxWaiting = 256 * 1024;

    private const int LineCost = 32;

    private static readonly object Gate = new();
    private static readonly object DiskGate = new();
    private static readonly Queue<(DateTime Time, string Line)> Waiting = new();
    private static int waitingSize;
    private static int leftOut;
    private static bool draining;
    private static string? path;

    private static string? lastLine;
    private static long lastLineAt;
    private static int repeats;
    private static long repeatsSince;
    private static DateTime repeatLast;

    public static string Path => path ?? string.Empty;

    public static void Start(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            path = System.IO.Path.Combine(directory, "entwine.log");
            Write("---- plugin loaded ----");
        }
        catch (Exception e)
        {
            path = null;
            Plugin.Log.Warning($"Entwine could not open its log file: {e.Message}");
        }
    }

    /// <summary> For the offline preview: hears every line, written to a file or not. </summary>
    internal static event Action<string>? Heard;

    /// <summary> Adds a line. </summary>
    public static void Write(string line)
    {
        try
        {
            Heard?.Invoke(line);
        }
        catch
        {
        }

        if (path == null)
            return;

        var start = false;
        try
        {
            var now = DateTime.Now;
            var tick = Environment.TickCount64;
            lock (Gate)
            {
                if (lastLine != null && tick - lastLineAt < RepeatWithinMs && string.Equals(line, lastLine, StringComparison.Ordinal))
                {
                    lastLineAt = tick;
                    if (repeats == 0)
                        repeatsSince = tick;
                    if (tick - repeatsSince < RepeatSaidEveryMs)
                    {
                        repeats++;
                        repeatLast = now;
                        return;
                    }
                }

                var queued = false;
                if (repeats > 0)
                {
                    Queue(now, RepeatNote(repeats, repeatLast));
                    queued = true;
                }

                (lastLine, lastLineAt, repeats) = (line, tick, 0);
                if (waitingSize + line.Length + LineCost > MaxWaiting)
                {
                    leftOut++;
                }
                else
                {
                    Queue(now, line);
                    queued = true;
                }

                if (!queued)
                    return;

                start = !draining;
                draining = true;
            }

            if (start)
                _ = Task.Run(Drain);
        }
        catch
        {
            if (start)
            {
                lock (Gate)
                    draining = false;
            }
        }
    }

    private static void Queue(DateTime time, string line)
    {
        Waiting.Enqueue((time, line));
        waitingSize += line.Length + LineCost;
    }

    private static string RepeatNote(int count, DateTime last)
        => $"(the line before came {count} more {(count == 1 ? "time" : "times")}, last at {last:HH:mm:ss.fff})";

    /// <summary> Writes every line still waiting before it returns, and takes no new ones after. </summary>
    public static void Stop()
    {
        try
        {
            lock (Gate)
            {
                if (path != null && repeats > 0)
                    Queue(DateTime.Now, RepeatNote(repeats, repeatLast));
                (lastLine, repeats) = (null, 0);
            }

            if (Monitor.TryEnter(DiskGate, 2000))
            {
                try
                {
                    SaveWaiting();
                }
                finally
                {
                    Monitor.Exit(DiskGate);
                }
            }
        }
        catch
        {
        }

        path = null;
    }

    private static void Drain()
    {
        try
        {
            lock (DiskGate)
                SaveWaiting();
        }
        catch
        {
            lock (Gate)
                draining = false;
        }
    }

    /// <summary> Takes the waiting lines to the disk until none are left. </summary>
    private static void SaveWaiting()
    {
        while (true)
        {
            (DateTime Time, string Line)[] lines;
            int missed;
            lock (Gate)
            {
                if (Waiting.Count == 0)
                {
                    draining = false;
                    return;
                }

                lines = Waiting.ToArray();
                Waiting.Clear();
                waitingSize = 0;
                missed = leftOut;
                leftOut = 0;
            }

            Save(lines, missed);
        }
    }

    private static void Save((DateTime Time, string Line)[] lines, int missed)
    {
        var file = path;
        if (file == null)
            return;

        try
        {
            StartOverIfLarge(file);
            using var writer = Open(file);
            foreach (var (time, line) in Gather(lines))
                writer.WriteLine($"{time:yyyy-MM-dd HH:mm:ss.fff}  {OneLine(line)}");

            if (missed > 0)
                writer.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  ({missed} more lines left out: they came faster than they could be written)");
        }
        catch
        {
        }
    }

    private const string SpotMiddle = ": spot \"";
    private const string SpotEnd = "\" found";

    /// <summary> Each time a body's parts are found again (a redraw, a change of clothes) the engine notes every place on it in a line of its own, thirty at once. </summary>
    internal static List<(DateTime Time, string Line)> Gather((DateTime Time, string Line)[] lines)
    {
        var gathered = new List<(DateTime Time, string Line)>(lines.Length);
        for (var i = 0; i < lines.Length; i++)
        {
            if (!IsSpot(lines[i].Line, out var who, out var first))
            {
                gathered.Add(lines[i]);
                continue;
            }

            var last = i;
            while (last + 1 < lines.Length && IsSpot(lines[last + 1].Line, out var next, out _) && next.SequenceEqual(who))
                last++;

            if (last == i)
            {
                gathered.Add(lines[i]);
                continue;
            }

            var text = new System.Text.StringBuilder(64 + (last - i + 1) * 24);
            text.Append(who).Append(": ").Append(last - i + 1).Append(" spots found: \"").Append(first).Append('"');
            for (var j = i + 1; j <= last; j++)
            {
                IsSpot(lines[j].Line, out _, out var name);
                text.Append(", \"").Append(name).Append('"');
            }

            gathered.Add((lines[i].Time, text.ToString()));
            i = last;
        }

        return gathered;
    }

    /// <summary> True for the engine's note that a place on a body was found: who it is on and the place's name. </summary>
    private static bool IsSpot(string line, out ReadOnlySpan<char> who, out ReadOnlySpan<char> name)
    {
        who = name = default;
        if (!line.EndsWith(SpotEnd, StringComparison.Ordinal))
            return false;

        var at = line.IndexOf(SpotMiddle, StringComparison.Ordinal);
        if (at <= 0 || at + SpotMiddle.Length > line.Length - SpotEnd.Length)
            return false;

        who = line.AsSpan(0, at);
        name = line.AsSpan(at + SpotMiddle.Length, line.Length - SpotEnd.Length - at - SpotMiddle.Length);
        return true;
    }

    /// <summary> Starts the file over once it is large; the old one is kept as a single backup. </summary>
    private static void StartOverIfLarge(string file)
    {
        var info = new FileInfo(file);
        if (!info.Exists || info.Length <= MaxBytes)
            return;

        try
        {
            File.Move(file, file + ".old", overwrite: true);
        }
        catch
        {
            if (info.Length > 2 * MaxBytes)
                File.WriteAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  (the lines before were dropped: entwine.log.old could not be replaced){Environment.NewLine}");
        }
    }

    /// <summary> Opens the file to add to it. </summary>
    private static StreamWriter Open(string file)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return new StreamWriter(file, append: true);
            }
            catch (IOException) when (attempt < 3)
            {
                Thread.Sleep(50);
            }
        }
    }

    /// <summary> The text on one line: line breaks and other control characters become spaces, so no text can pass for a line of its own. </summary>
    private static string OneLine(string text)
    {
        char[]? chars = null;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsControl(c) || c == '\u2028' || c == '\u2029')
            {
                chars ??= text.ToCharArray();
                chars[i] = ' ';
            }
        }

        return chars == null ? text : new string(chars);
    }
}
