using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine;

/// <summary>
/// A small text log next to the plugin's settings. It records things that happen rarely (a part found on a body,
/// a link made, an error), so behaviour in the game can be read back afterwards. Nothing in it leaves the computer.
/// It does name the characters involved and what linked with what, so it is worth a read before passing it on.
/// </summary>
/// <remarks>
/// <see cref="Write"/> only queues the line; a task on the thread pool takes it to the disk. So nobody waits for the
/// disk, least of all the render hook, which writes the link engine's notes. Every entry stays on one line: line
/// breaks and other control characters, which a name sent by a pair could carry, become spaces.
/// </remarks>
internal static class FileLog
{
    // Past this size the file starts over, and the old one is kept as a single backup.
    private const long MaxBytes = 512 * 1024;

    // About how much may wait for the disk, in characters. Lines past that are counted and left out.
    private const int MaxWaiting = 256 * 1024;

    // What a line costs beyond its text: the time in front of it and the line break.
    private const int LineCost = 32;

    // Gate guards the queue. DiskGate lets one writer at a time at the file; it is never taken while Gate is held.
    private static readonly object Gate = new();
    private static readonly object DiskGate = new();
    private static readonly Queue<(DateTime Time, string Line)> Waiting = new();
    private static int waitingSize;
    private static int leftOut;
    private static bool draining;
    private static string? path;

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

    /// <summary> Adds a line. Never waits for the disk and never throws, so it is safe anywhere, the render hook included. </summary>
    public static void Write(string line)
    {
        try
        {
            Heard?.Invoke(line);
        }
        catch
        {
            // Whoever listens must never get in the way of the game.
        }

        if (path == null)
            return;

        var start = false;
        try
        {
            var now = DateTime.Now;
            lock (Gate)
            {
                if (waitingSize + line.Length + LineCost > MaxWaiting)
                {
                    leftOut++;
                    return;
                }

                Waiting.Enqueue((now, line));
                waitingSize += line.Length + LineCost;
                start = !draining;
                draining = true;
            }

            if (start)
                _ = Task.Run(Drain);
        }
        catch
        {
            // A log that cannot be written must never get in the way of the game. The next line tries again.
            if (start)
            {
                lock (Gate)
                    draining = false;
            }
        }
    }

    /// <summary>
    /// Writes every line still waiting before it returns, and takes no new ones after. For unloading the plugin, so
    /// the last lines are not lost; it waits for the disk for two seconds at most.
    /// </summary>
    public static void Stop()
    {
        try
        {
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
            // A log that cannot be written must never get in the way of the game.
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
            // Nothing may leave a task on the thread pool; the next line starts another one.
            lock (Gate)
                draining = false;
        }
    }

    /// <summary> Takes the waiting lines to the disk until none are left. Called with <see cref="DiskGate"/> held. </summary>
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
            foreach (var (time, line) in lines)
                writer.WriteLine($"{time:yyyy-MM-dd HH:mm:ss.fff}  {OneLine(line)}");

            if (missed > 0)
                writer.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  ({missed} more lines left out: they came faster than they could be written)");
        }
        catch
        {
            // A log that cannot be written must never get in the way of the game.
        }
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
            // The backup may be open in another program. The log then goes on in the same file and tries again with
            // the next lines; only at twice the size does it start over without a backup, so it never grows on and on.
            if (info.Length > 2 * MaxBytes)
                File.WriteAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  (the lines before were dropped: entwine.log.old could not be replaced){Environment.NewLine}");
        }
    }

    /// <summary> Opens the file to add to it. Another program may hold it for a moment, as a virus scanner does right after a write. </summary>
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
