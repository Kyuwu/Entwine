using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace Entwine.Sound;

/// <summary> How bringing in a voice went: the voice, or why there is none. "For": whose voice it is to be. </summary>
internal sealed record VoiceBrought(VoiceKind? Voice, string For, string Said);

/// <summary> The voices the user brought along, each in a folder of its own beside the settings. Bringing one in reads the user's files on a thread of its own and never changes them:
/// what it makes of them is a copy. </summary>
internal sealed class VoiceShelf(string root, Action<string> log, Func<byte[], float, SoundClip?>? mp3 = null) : IDisposable
{
    /// <summary> As many recordings of a pack as are read, as many files as are looked through for them, and as deep as its folders go. </summary>
    public const int MostRecordings = 600, MostSeen = 20_000, Deepest = 6;

    /// <summary> As many voices as the user may have, and as long as a name is. </summary>
    public const int MostVoices = 24, LongestName = 32;

    private static readonly string[] Kinds = [".wav", ".ogg", ".mp3"];

    private readonly object gate = new();
    private Thread? work;
    private volatile bool stops, busy;
    private VoiceBrought? brought;
    private int read, among;

    /// <summary> A voice is being brought in now. </summary>
    public bool Busy => busy;

    /// <summary> How many of its recordings are read, and of how many. </summary>
    public (int Read, int Of) Along => (Volatile.Read(ref read), Volatile.Read(ref among));

    /// <summary> Finds what is on the shelf, as the plugin starts and after each change. </summary>
    public void Look()
    {
        var found = new List<VoiceKind>();
        try
        {
            if (Directory.Exists(root))
            {
                foreach (var folder in Directory.EnumerateDirectories(root).Order(StringComparer.Ordinal))
                {
                    var id = Voices.OwnPrefix + Path.GetFileName(folder);
                    if (Voices.IsOwn(id) && found.Count < MostVoices && VoicePack.ReadNote(folder) is { } note)
                        found.Add(new VoiceKind(id, Clean(note.Name), true));
                }
            }
        }
        catch (Exception e)
        {
            log($"voices: your own could not be looked through ({e.GetType().Name})");
        }

        Voices.Own = found.OrderBy(voice => voice.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    /// <summary> A name for the list: one line, no longer than fits. </summary>
    internal static string Clean(string? name)
    {
        var kept = new string((name ?? string.Empty).Where(letter => !char.IsControl(letter) && !char.IsSurrogate(letter)).ToArray()).Replace('_', ' ').Trim();
        return kept.Length == 0 ? "My voice" : kept.Length > LongestName ? kept[..LongestName].TrimEnd() : kept;
    }

    /// <summary> The sounds of one of the user's own, ready for the mixer; empty when it is not here any more. </summary>
    public Dictionary<string, float[][]> Load(VoiceKind voice, List<string> said)
    {
        var folder = VoicePack.FolderOf(voice.Id);
        lock (gate)
            return folder.Length > 0 && VoicePack.ReadNote(Path.Combine(root, folder)) != null ? VoicePack.Load(Path.Combine(root, folder), voice, said) : [];
    }

    /// <summary> Begins to make a voice of the recordings in a folder. False while another one is on. How it went is told by <see cref="Take"/>. </summary>
    public bool Bring(string folder, string whose)
    {
        lock (gate)
        {
            if (busy || stops)
                return false;

            (busy, read, among) = (true, 0, 0);
            Volatile.Write(ref brought, null);
            work = new Thread(() =>
            {
                VoiceBrought said;
                try
                {
                    said = Make(folder, whose);
                }
                catch (Exception e)
                {
                    log($"voices: a pack could not be brought in ({e.GetType().Name}: {e.Message})");
                    Look();
                    said = new VoiceBrought(null, whose, e is IOException or UnauthorizedAccessException ? "The files could not be read or written. Is the disk full, or a file in use?" : "Something went wrong with these files.");
                }

                if (!stops)
                    Volatile.Write(ref brought, said);
                busy = false;
            }) { IsBackground = true, Name = "Entwine voices", Priority = ThreadPriority.BelowNormal };
            work.Start();
            return true;
        }
    }

    /// <summary> How bringing one in went, once: null while there is nothing new. </summary>
    public VoiceBrought? Take() => Volatile.Read(ref brought) != null ? Interlocked.Exchange(ref brought, null) : null;

    private VoiceBrought Make(string folder, string whose)
    {
        VoiceBrought No(string why) => new(null, whose, why);
        if (!Directory.Exists(folder))
            return No("That folder is not there.");
        var (at, shelf) = (Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)));
        if ((at + Path.DirectorySeparatorChar).StartsWith(shelf + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return No("That is where Entwine keeps your voices. Pick the pack itself.");

        if (VoicePack.Refused(at) is { } refused)
            return No(refused);

        var files = Recordings(at, out var tooMany);
        if (tooMany)
            return No("There is too much in that folder. Pick the folder of the pack itself.");
        if (files.Count > MostRecordings)
            return No($"That pack has {files.Count} recordings, and Entwine reads up to {MostRecordings}. Pick a folder with fewer of them.");
        if (files.Count == 0)
            return No("There are no sound files in there. Entwine reads WAV, Ogg and MP3: unpack a zip first.");

        // Samples beside the pack's own folder say nothing of the pack.
        var real = VoicePack.Real(files, file => file);
        var (shared, samples) = (VoicePack.Shared(real), real.Count == files.Count);
        var lines = VoicePack.Lines(real, shared);
        var id = VoicePack.IdOf(real.ConvertAll(file =>
        {
            using var open = File.OpenRead(Path.Combine(at, file));
            return VoicePack.MarkOf(open);
        }));
        if (!Voices.Own.Any(voice => voice.Id == id) && Voices.Own.Length >= MostVoices)
            return No($"You have {MostVoices} voices already. Remove one first.");

        Volatile.Write(ref among, files.Count);
        var maker = new VoicePack.Maker();
        var (left, unread, found) = (0, 0, 0);
        var why = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            if (stops)
                return No(string.Empty);

            var stage = VoicePack.StageOf(file, out var leave, shared, samples, lines);
            if (leave)
            {
                left++;
            }
            else
            {
                var said = new List<string>();
                var clips = SoundFiles.ReadFile(Path.Combine(at, file), said, mp3 != null ? data => mp3(data, VoicePack.LongestFile) : null, VoicePack.LongestFile, VoicePack.LargestFile);
                unread += clips.Count == 0 ? 1 : 0;
                foreach (var clip in clips)
                    found += maker.Add(stage, clip);
                foreach (var line in said)
                    why[line] = why.GetValueOrDefault(line) + 1;
            }

            Interlocked.Increment(ref read);
        }

        var moans = maker.Finish();
        var count = moans.Values.Sum(sounds => sounds.Count);
        log($"voices: a pack of {files.Count} recordings: {left} left out by their names, {unread} not read, {found} moans found, {count} kept ({string.Join(", ", moans.Select(stage => $"{stage.Key} {stage.Value.Count}"))}){string.Concat(why.Take(6).Select(line => $"; {line.Value} x {line.Key}"))}");
        if (count == 0)
            return No(unread == files.Count ? "None of these files could be read." : left + unread == files.Count ? "By their names these are no moans." : "Too few single moans in there to make a voice of.");
        if (stops)
            return No(string.Empty);

        // Made beside its place and then put there, its note last: a voice is there whole or not at all, also where something else lies in its folder.
        var name = Clean(Path.GetFileName(at));
        var (place, making) = (Path.Combine(root, VoicePack.FolderOf(id)), Path.Combine(root, "making"));
        lock (gate)
        {
            Empty(making);
            VoicePack.Save(making, name, moans);
            Again(() => Empty(place));
            Directory.CreateDirectory(place);
            foreach (var file in Directory.GetFiles(making).OrderBy(file => Path.GetFileName(file) == VoicePack.NoteName))
                Again(() => File.Move(file, Path.Combine(place, Path.GetFileName(file)), overwrite: true));
            Empty(making);
        }

        Look();
        return new VoiceBrought(Voices.Find(id), whose, $"{count} moans");
    }

    /// <summary> A few times over: what was just written is often held for a moment by something that looks through new files. </summary>
    private static void Again(Action act)
    {
        for (var tries = 0; ; tries++)
        {
            try
            {
                act();
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && tries < 5)
            {
                Thread.Sleep(60 * (tries + 1));
            }
        }
    }

    /// <summary> The recordings under a folder, by their names inside it. Links to other places are not followed. "tooMany": there are more files than are looked through. </summary>
    private static List<string> Recordings(string folder, out bool tooMany)
    {
        var found = new List<string>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = Deepest, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System };
        var seen = 0;
        tooMany = false;
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", options))
        {
            if (++seen > MostSeen)
            {
                tooMany = true;
                return found;
            }

            var name = Path.GetRelativePath(folder, file.FullName);
            if (Kinds.Contains(file.Extension.ToLowerInvariant()) && !file.Name.StartsWith("._", StringComparison.Ordinal) && !name.Contains("__MACOSX", StringComparison.Ordinal))
                found.Add(name);
        }

        // Of the same recordings in two formats only one: a WAV before an Ogg before an MP3. And in the order of their numbers, 2 before 10, as they were performed.
        found = found.OrderBy(file => Array.IndexOf(Kinds, Path.GetExtension(file).ToLowerInvariant())).ThenBy(file => file, StringComparer.Ordinal)
            .DistinctBy(file => VoicePack.NameBesidesFormat(file)).OrderBy(file => file, StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.NumericOrdering)).ToList();
        return found;
    }

    /// <summary> Takes a voice of the user's own off the shelf: the copies made for it, never the files it was made of. False when some of them could not be deleted, or it is
    /// none of these. </summary>
    public bool Remove(VoiceKind voice)
    {
        var folder = VoicePack.FolderOf(voice.Id);
        if (folder.Length == 0)
            return false;

        try
        {
            lock (gate)
                Empty(Path.Combine(root, folder));
        }
        catch (Exception e)
        {
            log($"voices: one could not be removed ({e.GetType().Name}: {e.Message})");
            return false;
        }
        finally
        {
            Look();
        }

        return true;
    }

    /// <summary> Deletes a folder of the shelf: only what Entwine itself writes there, and the folder itself once nothing else is in it. </summary>
    private static void Empty(string folder)
    {
        if (!Directory.Exists(folder))
            return;

        File.Delete(Path.Combine(folder, VoicePack.NoteName));
        foreach (var stage in Enum.GetValues<VoiceStage>())
        {
            for (var i = 1; i <= VoicePack.MostEach; i++)
                File.Delete(Path.Combine(folder, VoicePack.FileName(stage, i)));
        }

        if (!Directory.EnumerateFileSystemEntries(folder).Any())
            Directory.Delete(folder);
    }

    public void Dispose()
    {
        stops = true;
        work?.Join(3000);
    }
}
