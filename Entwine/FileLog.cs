using System;
using System.IO;

namespace Entwine;

/// <summary>
/// A small text log next to the plugin's settings. It records things that happen rarely (a part found on a body,
/// a link made, an error), so behaviour in the game can be read back afterwards. Nothing in it leaves the computer.
/// </summary>
internal static class FileLog
{
    private const long MaxBytes = 512 * 1024;
    private static readonly object Gate = new();
    private static string? path;

    public static string Path => path ?? string.Empty;

    public static void Start(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var file = System.IO.Path.Combine(directory, "entwine.log");

            // Start over once the file is large; the old one is kept as a single backup.
            if (File.Exists(file) && new FileInfo(file).Length > MaxBytes)
                File.Move(file, file + ".old", overwrite: true);

            path = file;
            Write("---- plugin loaded ----");
        }
        catch (Exception e)
        {
            path = null;
            Plugin.Log.Warning($"Entwine could not open its log file: {e.Message}");
        }
    }

    public static void Write(string line)
    {
        if (path == null)
            return;

        try
        {
            lock (Gate)
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {line}{Environment.NewLine}");
        }
        catch
        {
            // A log that cannot be written must never get in the way of the game.
        }
    }
}
