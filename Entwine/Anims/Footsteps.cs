using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Entwine.Sound;

namespace Entwine.Anims;

/// <summary>
/// What a step sounds like, out of the game's own files: by the ground, and by whether a man or a woman takes it. The game has them for shoes and for boots; here it is always shoes, as what somebody
/// wears is not looked at. <paramref name="read"/> gives the file the user has under a game path, with their mods, and is asked on the caller's thread for where that is and aside for what is in it.
/// </summary>
internal sealed class Footsteps(Func<string, Func<byte[]?>> read)
{
    /// <summary> The grounds by the number the game's maps have for them, as they are called in the names of its files. Those without a name are not heard: none, and
    /// five the game has no sounds for. </summary>
    private static readonly string[] Grounds =
    [
        "", "dart", "grass", "sand", "stone", "wood", "metal", "gravel", "leaf", "powder", "carpet", "snow", "water", "water", "", "", "", "", "", "water", "grass", "metal",
    ];

    /// <summary> Which ground it is, out of what the game says of the spot a ray hits. </summary>
    public static int GroundOf(ulong material) => (int)(material & 0x1F);

    private readonly Dictionary<string, (long At, Task<ModSound?> Sound)> kept = new(StringComparer.Ordinal);

    /// <summary> So long what the user has under a path counts, in milliseconds: they may switch a mod with other steps on or off. </summary>
    private const long Holds = 30_000;

    /// <summary> The game's file for a step, or empty for a ground that is not heard. <paramref name="model"/>: the body's number, 801 for a Miqo'te woman: the men have the odd hundreds. </summary>
    public static string FileOf(int ground, int model)
        => ground > 0 && ground < Grounds.Length && Grounds[ground].Length > 0 ? $"sound/foot/foot/fs_{Grounds[ground]}_{(model / 100 % 2 == 1 ? 'm' : 'f')}_f_shoes.scd" : string.Empty;

    public Task<ModSound?>? On(int ground, int model, long now)
    {
        var path = FileOf(ground, model);
        if (path.Length == 0)
            return null;
        if (kept.TryGetValue(path, out var had) && now - had.At < Holds)
            return had.Sound;

        var file = read(path);
        var sound = Task.Run(() =>
        {
            try
            {
                return file() is { } bytes ? ModSound.Read(bytes, []) : null;
            }
            catch (Exception)
            {
                // A file that cannot be read is not heard.
                return null;
            }
        });
        kept[path] = (now, sound);
        return sound;
    }
}
