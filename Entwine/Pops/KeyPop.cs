using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Entwine.Pops;

/// <summary> What a key or a moment puts on the user. </summary>
public enum KeyPopKind : byte
{
    /// <summary> One of the moodles they saved in Moodles, on or off. </summary>
    Moodle,

    /// <summary> An effect out of one of their mods, once. </summary>
    Effect,
}

/// <summary> A moodle or an effect the user picked, for a key or for a moment. </summary>
public sealed partial class KeyPop
{
    public const int Most = 32, TitleMost = 60, PathMost = 512;

    /// <summary> What its key is kept by, where it has one: never shown. </summary>
    public string Id { get; set; } = NewId();
    public KeyPopKind Kind { get; set; }
    public string Title { get; set; } = string.Empty;

    /// <summary> For a moodle: what Moodles knows it by. </summary>
    public Guid Moodle { get; set; }

    /// <summary> For an effect: the folder of its mod, and its game path in there. </summary>
    public string Mod { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;

    internal static KeyPop Of(Guid moodle, string title) => new() { Kind = KeyPopKind.Moodle, Moodle = moodle, Title = Clean(title) };

    internal static KeyPop Of(PopEffect effect) => new() { Kind = KeyPopKind.Effect, Mod = effect.Mod, Path = effect.Path, Title = Clean(effect.Name) };

    /// <summary> Both are for the same moodle, or the same effect. </summary>
    internal bool Same(KeyPop other)
        => Kind == other.Kind && (Kind == KeyPopKind.Moodle ? Moodle == other.Moodle : string.Equals(Mod, other.Mod, StringComparison.OrdinalIgnoreCase) && Path == other.Path);

    private static string NewId() => Guid.NewGuid().ToString("N")[..12];

    private bool Sound => Enum.IsDefined(Kind) && (Kind == KeyPopKind.Moodle ? Moodle != Guid.Empty : IsFolder(Mod) && Path is { Length: > 0 and <= PathMost } && Anims.ClipEffects.Clean(Path) == Path);

    /// <summary> The name of one folder, and no way out of the one it is in. </summary>
    private static bool IsFolder(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= PathMost && name.AsSpan().IndexOfAny(@"/\:") < 0 && name.Trim('.', ' ').Length > 0;

    /// <summary> Those that can be used, each once and with an id of its own, and no more than there may be; never null. </summary>
    internal static List<KeyPop> SanitizeAll(List<KeyPop>? saved)
    {
        var (all, ids) = (new List<KeyPop>(), new HashSet<string>(StringComparer.Ordinal));
        foreach (var one in saved ?? [])
        {
            if (all.Count >= Most || one is not { Sound: true } || all.Exists(one.Same))
                continue;
            if (string.IsNullOrWhiteSpace(one.Id) || !ids.Add(one.Id))
                ids.Add(one.Id = NewId());
            one.Title = Clean(one.Title);
            all.Add(one);
        }

        return all;
    }

    /// <summary> The colours and the slant Moodles takes out of a title as it shows it: "[color=red]Shy[/color]". </summary>
    [GeneratedRegex(@"\[/?(color|glow|i)(=[^\]]*)?\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Tags();

    /// <summary> A title to show: without tags, on one line, and never empty. </summary>
    internal static string Clean(string? title)
        => Dialogs.DialogBox.Clean(Tags().Replace(title ?? string.Empty, string.Empty).Replace('\n', ' '), TitleMost, lines: false).Trim() is { Length: > 0 } clean ? clean : "No name";
}
