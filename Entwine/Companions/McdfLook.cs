using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Entwine.Companions;

/// <summary> One companion's look from a file, from reading it to having it on. </summary>
internal sealed class FileLook
{
    public required string Path;
    public required string Folder;
    public Task<McdfLoaded>? Reading;
    public McdfLoaded? Loaded;
    public long StartedAt;

    /// <summary> The temporary Penumbra collection with the file's mods, for this companion alone; empty for none. </summary>
    public Guid Collection;

    /// <summary> The file is read and its mods are with Penumbra (or Penumbra is not there): what it wears and its body can go on. </summary>
    public bool Ready;

    /// <summary> Why it could not be had, in words for the row; empty while all is well. </summary>
    public string Problem = string.Empty;
}

/// <summary> A look somebody saved to an MCDF file, put on one companion and nobody else. </summary>
internal static class McdfLook
{
    private const string Tag = "Entwine look file", MetaTag = "Entwine look file meta";

    /// <summary> The name of the temporary Penumbra collection that holds a companion's file mods, made as Brio makes its own ("Brio_..."): "Entwine_Lina_Faye". </summary>
    public static string CollectionName(string who) => "Entwine_" + CompanionNames.Tidy(who).Replace(' ', '_');

    /// <summary> Where the files of looks from files are put while in use: a folder of Entwine's own in the system's temporary folder. </summary>
    public static string Root => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Entwine", "looks");

    /// <summary> Starts reading a companion's look file into a new folder of its own. </summary>
    public static FileLook Start(string who, string path)
    {
        var safe = CompanionNames.Tidy(who).Replace(' ', '_');
        var folder = System.IO.Path.Combine(Root, $"{safe}-{Guid.NewGuid():N}"[..Math.Min(safe.Length + 9, 64)]);
        var look = new FileLook { Path = path, Folder = folder, StartedAt = Environment.TickCount64 };
        var size = File.Exists(path) ? new FileInfo(path).Length : -1;
        FileLog.Write(size >= 0
            ? $"companions: {who}: reading the look file \"{System.IO.Path.GetFileName(path)}\" ({size / 1048576f:F1} MB)"
            : $"companions: {who}: the look file \"{path}\" is not there");
        look.Reading = Task.Run(() => Mcdf.Load(path, folder));
        return look;
    }

    /// <summary> Puts the file's mods with Penumbra, for the companion at this place in the object table alone. </summary>
    public static string GiveMods(string who, FileLook look, int objectIndex)
    {
        var loaded = look.Loaded!;
        if (loaded.Redirects.Count == 0 && loaded.Header.Manipulations.Length == 0)
            return string.Empty;

        try
        {
            var made = Plugin.PluginInterface.GetIpcSubscriber<string, string, object>("Penumbra.CreateTemporaryCollection.V6").InvokeFunc("Entwine", CollectionName(who));
            var (code, id) = PenumbraAnswer.CodeAndId(made);
            if (code != 0 || id == Guid.Empty)
            {
                FileLog.Write($"companions: {who}: Penumbra made no temporary collection for the look file (it answered {code})");
                return McdfProblems.Penumbra("a collection", code);
            }

            look.Collection = id;
            var assigned = Plugin.PluginInterface.GetIpcSubscriber<Guid, int, bool, int>("Penumbra.AssignTemporaryCollection.V5").InvokeFunc(id, objectIndex, true);
            if (assigned is not (0 or 1))
            {
                FileLog.Write($"companions: {who}: Penumbra did not give it the look file's collection (it answered {assigned})");
                return McdfProblems.Penumbra("assigning", assigned);
            }

            var add = Plugin.PluginInterface.GetIpcSubscriber<string, Guid, Dictionary<string, string>, string, int, int>("Penumbra.AddTemporaryMod.V5");
            var added = loaded.Redirects.Count > 0 ? add.InvokeFunc(Tag, id, loaded.Redirects, string.Empty, 0) : 0;
            if (added != 0)
            {
                FileLog.Write($"companions: {who}: Penumbra did not take the look file's files (it answered {added})");
                return McdfProblems.Penumbra("the mods", added);
            }

            var meta = loaded.Header.Manipulations.Length > 0 ? add.InvokeFunc(MetaTag, id, new Dictionary<string, string>(), loaded.Header.Manipulations, 0) : 0;
            if (meta != 0)
            {
                FileLog.Write($"companions: {who}: Penumbra did not take the look file's meta changes (it answered {meta})");
                return McdfProblems.Penumbra("the mods", meta);
            }

            FileLog.Write($"companions: {who}: Penumbra has the look file's mods ({loaded.Redirects.Count} game paths{(loaded.Header.Manipulations.Length > 0 ? " and its meta changes" : string.Empty)}) "
                          + $"in the temporary collection \"{CollectionName(who)}\" for it alone, on object #{objectIndex}; no other collection is used for it");
            return string.Empty;
        }
        catch (Exception e)
        {
            FileLog.Write($"companions: {who}: Penumbra could not be asked for the look file's mods: {e.GetType().Name}: {e.Message}");
            return McdfProblems.NoPenumbra;
        }
    }

    /// <summary> The file's look, through Glamourer, on the companion at this place in the object table. </summary>
    public static LookResult Glamour(string who, FileLook look, int objectIndex, out bool applied)
    {
        applied = false;
        var state = look.Loaded?.Header.Glamourer ?? string.Empty;
        if (state.Length == 0)
        {
            FileLog.Write($"companions: {who}: the look file has no Glamourer look; it keeps the game's own");
            return LookResult.Fine;
        }

        try
        {
            var code = Plugin.PluginInterface.GetIpcSubscriber<object, int, uint, ulong, int>("Glamourer.ApplyState").InvokeFunc(state, objectIndex, 0u, 1 | 2 | 4);
            applied = code == 0;
            FileLog.Write(code == 0 ? $"companions: {who}: wears the look from the file, through Glamourer" : $"companions: {who}: Glamourer did not put the file's look on it (it answered {code})");
            return LookCodes.Glamourer(code);
        }
        catch (Exception e)
        {
            FileLog.Write($"companions: {who}: Glamourer could not be asked for the file's look: {e.GetType().Name}: {e.Message}");
            return LookResult.NoPlugin;
        }
    }

    /// <summary> The file's body profile, as a temporary Customize+ profile on the companion; <paramref name="temporary"/> is the one it had, which goes first. </summary>
    public static LookResult Shape(string who, FileLook look, int objectIndex, CompanionLooks looks, ref Guid? temporary)
    {
        if (temporary is { } before)
        {
            looks.DropProfile(who, before);
            temporary = null;
        }

        var profile = look.Loaded?.Header.CustomizeText() ?? string.Empty;
        if (profile.Length == 0)
            return LookResult.Fine;

        try
        {
            var (code, id) = Plugin.PluginInterface.GetIpcSubscriber<ushort, string, (int, Guid?)>("CustomizePlus.Profile.SetTemporaryProfileOnCharacter").InvokeFunc((ushort)objectIndex, profile);
            temporary = code == 0 ? id : null;
            FileLog.Write(code == 0 ? $"companions: {who}: has the body from the file, through Customize+" : $"companions: {who}: Customize+ did not take the file's body (it answered {code})");
            return LookCodes.Customize(code);
        }
        catch (Exception e)
        {
            FileLog.Write($"companions: {who}: Customize+ could not be asked for the file's body: {e.GetType().Name}: {e.Message}");
            return LookResult.NoPlugin;
        }
    }

    /// <summary> The file's mods go from Penumbra and its folder is deleted; a file still being read is deleted once it is. </summary>
    public static void Drop(string who, FileLook look)
    {
        if (look.Collection != Guid.Empty)
        {
            try
            {
                var code = Plugin.PluginInterface.GetIpcSubscriber<Guid, int>("Penumbra.DeleteTemporaryCollection.V5").InvokeFunc(look.Collection);
                FileLog.Write($"companions: {who}: the look file's mods are gone from Penumbra (it answered {code})");
            }
            catch (Exception e)
            {
                FileLog.Write($"companions: {who}: Penumbra could not be told to drop the look file's mods: {e.GetType().Name}: {e.Message}");
            }

            look.Collection = Guid.Empty;
        }

        look.Ready = false;
        if (look.Reading is { IsCompleted: false } reading)
            reading.ContinueWith(_ => DeleteFolder(look.Folder), TaskScheduler.Default);
        else
            DeleteFolder(look.Folder);
    }

    /// <summary> Deletes a folder of a look file's files, if it is one of Entwine's own. </summary>
    public static void DeleteFolder(string folder)
    {
        try
        {
            var root = System.IO.Path.GetFullPath(Root) + System.IO.Path.DirectorySeparatorChar;
            var full = System.IO.Path.GetFullPath(folder);
            if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && Directory.Exists(full))
                Directory.Delete(full, true);
        }
        catch (Exception)
        {
        }
    }

    /// <summary> Clears what earlier sessions left behind. </summary>
    public static void ClearLeftovers()
    {
        try
        {
            if (!Directory.Exists(Root))
                return;

            foreach (var folder in Directory.GetDirectories(Root))
                DeleteFolder(folder);
        }
        catch (Exception)
        {
        }
    }
}
