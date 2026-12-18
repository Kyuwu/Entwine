using System;
using System.IO;
using System.Text.Json;
using Lumina;

namespace Entwine.Tests;

/// <summary> The game on this computer, read only, through Lumina: found from XIVLauncher's settings. Null where there is none. </summary>
internal static class GameInstall
{
    private static GameData? data;
    private static bool looked;

    public static string? SqPack
    {
        get
        {
            try
            {
                var config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "launcherConfigV3.json");
                if (!File.Exists(config))
                    return null;

                using var json = JsonDocument.Parse(File.ReadAllText(config));
                if (!json.RootElement.TryGetProperty("GamePath", out var game) || game.GetString() is not { Length: > 0 } path)
                    return null;

                var sqpack = Path.Combine(path, "game", "sqpack");
                return Directory.Exists(sqpack) ? sqpack : null;
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    /// <summary> The game's files and sheets, opened once; null where the game is not on this computer or does not open. </summary>
    public static GameData? Data
    {
        get
        {
            if (looked)
                return data;

            looked = true;
            if (SqPack is not { } sqpack)
                return null;

            try
            {
                // A sheet that changed in a patch is read as it is, not refused: the checks read only a few rows.
                data = new GameData(sqpack, new LuminaOptions { PanicOnSheetChecksumMismatch = false });
            }
            catch (Exception e)
            {
                Console.WriteLine($"note  the game at {sqpack} did not open: {e.GetType().Name}: {e.Message}");
                data = null;
            }

            return data;
        }
    }

    /// <summary> One of the game's files; null without the game, or for a file it does not have. </summary>
    public static byte[]? Read(string path) => Data?.GetFile(path)?.Data;
}
