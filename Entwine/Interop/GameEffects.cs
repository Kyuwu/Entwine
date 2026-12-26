using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Entwine.Anims;

namespace Entwine.Interop;

/// <summary>
/// Shows the effects of the Animations tab in the game. The game finds their files through Penumbra: a temporary mod with nothing but paths of Entwine's own in it, so nothing of the game or of the
/// user's mods is replaced, for nobody. Before an effect is asked for, Penumbra has to say that its path leads to that very file. On the game's main thread.
/// </summary>
internal sealed class GameEffects(GameVfx vfx) : IEffectOut, IDisposable
{
    private const string Tag = "Entwine effects";
    private readonly Dictionary<string, string> carried = new(StringComparer.Ordinal);
    private readonly HashSet<string> sure = new(StringComparer.Ordinal);
    private bool said;

    public bool Carry(IReadOnlyDictionary<string, string> files)
    {
        sure.Clear();
        if (files.Count == 0)
        {
            Remove();
            return true;
        }

        if (!vfx.Ready)
            return false;

        try
        {
            carried.Clear();
            foreach (var (path, file) in files)
                carried[path] = file;

            // The one that is there goes first: Penumbra has one for each name. 0 is done, and 1 nothing to change.
            Plugin.PluginInterface.GetIpcSubscriber<string, int, int>("Penumbra.RemoveTemporaryModAll.V5").InvokeFunc(Tag, 0);
            var code = Plugin.PluginInterface.GetIpcSubscriber<string, Dictionary<string, string>, string, int, int>("Penumbra.AddTemporaryModAll.V5").InvokeFunc(Tag, new Dictionary<string, string>(carried), string.Empty, 0);
            if (code is 0 or 1)
                return true;
            Say($"Penumbra did not take them (code {code})");
        }
        catch (Exception e)
        {
            Say($"Penumbra does not answer ({e.GetType().Name})");
        }

        carried.Clear();
        return false;
    }

    public nint Show(string path, Vector3 at, Quaternion turn, Vector3 size, float seconds) => vfx.Ready && Leads(path) ? vfx.Hold(path, at, turn, size, seconds) : 0;

    public bool Move(nint effect, Vector3 at, Quaternion turn, Vector3 size) => vfx.Move(effect, at, turn, size);

    public void End(nint effect) => vfx.End(effect);

    /// <summary> The game, asked for this path, gets the file it is meant to get: only then it is asked. </summary>
    private bool Leads(string path)
    {
        if (sure.Contains(path))
            return true;

        try
        {
            if (!carried.TryGetValue(path, out var file) || !File.Exists(file))
                return false;
            var found = Plugin.PluginInterface.GetIpcSubscriber<string, string>("Penumbra.ResolveDefaultPath").InvokeFunc(path);
            if (found != null && Path.IsPathRooted(found) && string.Equals(Path.GetFullPath(found), Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase))
                return sure.Add(path);
            Say("Penumbra leads nowhere for them; are its mods switched off?");
        }
        catch (Exception e)
        {
            Say($"Penumbra does not answer ({e.GetType().Name})");
        }

        return false;
    }

    private void Remove()
    {
        if (carried.Count == 0)
            return;

        carried.Clear();
        try
        {
            Plugin.PluginInterface.GetIpcSubscriber<string, int, int>("Penumbra.RemoveTemporaryModAll.V5").InvokeFunc(Tag, 0);
        }
        catch (Exception)
        {
            // Without Penumbra it is gone already.
        }
    }

    /// <summary> Once is enough for the log. </summary>
    private void Say(string why)
    {
        if (!said)
            FileLog.Write($"animations: their effects are not shown: {why}");
        said = true;
    }

    public void Dispose() => Remove();
}
