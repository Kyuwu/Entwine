using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Dalamud.Hooking;

namespace Entwine.Interop;

/// <summary> Tells just before and after the step in which the game's physics moves hair, breasts and clothes, and posing tools (LivePose, Brio) change the bones.
/// Only there once an animation played or while such a tool is loaded, and made anew when plugins come or go, as it has to lie around their hooks. </summary>
internal sealed class PosingHook : IDisposable
{
    /// <summary> The game's update of all bone physics: once a frame for everybody, and done when it returns. Both tools hook it too. </summary>
    private const string Signature = "48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? 57 41 54 41 56 48 83 EC ?? 48 8B 59 ?? 45 33 E4";

    private static readonly string[] Known = ["LivePose", "Brio"];

    private delegate nint StepDelegate(nint a1);

    private Hook<StepDelegate>? hook;
    private bool gaveUp, animated;
    private volatile bool look = true;

    /// <summary> The search for it, begun with the plugin, off the game's thread: it takes a tenth of a second, which would be felt when the first animation begins. </summary>
    private readonly Task<nint[]> search = Task.Run(static () => Plugin.SigScanner.ScanAllText(Signature));

    /// <summary> A posing tool is loaded. </summary>
    public bool Tools { get; private set; }

    /// <summary> Before that step (false) and after it (true). </summary>
    public event Action<bool>? Step;

    public PosingHook() => Plugin.PluginInterface.ActivePluginsChanged += OnPlugins;

    private void OnPlugins(Dalamud.Plugin.IActivePluginsChangedEventArgs args) => look = true;

    /// <summary> Every frame: looks which tools are loaded once that may have changed. <paramref name="animates"/>: an animation of ours is on; after the first one the hook stays. </summary>
    public void Tick(bool animates)
    {
        if (animates && !animated)
            (animated, look) = (true, true);
        if (!look || gaveUp || !search.IsCompleted)
            return;

        look = false;
        try
        {
            var loaded = new List<string>();
            foreach (var installed in Plugin.PluginInterface.InstalledPlugins)
            {
                if (installed.IsLoaded && Array.IndexOf(Known, installed.InternalName) >= 0 && !loaded.Contains(installed.InternalName))
                    loaded.Add(installed.InternalName);
            }

            var had = Tools;
            hook?.Dispose();
            hook = null;
            Tools = loaded.Count > 0;
            if (had && !Tools)
                FileLog.Write("posing tools: none is loaded any more");
            if (!Tools && !animated)
                return;

            var hits = search.GetAwaiter().GetResult();
            if (hits.Length != 1)
            {
                GiveUp($"the step was found {hits.Length} times instead of once");
                return;
            }

            hook = Plugin.Interop.HookFromAddress<StepDelegate>(hits[0], Detour);
            hook.Enable();
            if (Tools)
                FileLog.Write($"posing tools: {string.Join(" and ", loaded)} loaded; what they change on a body stays on it while an animation plays");
            if (animated)
                FileLog.Write("physics: the game's step is watched, for hair, breasts and clothes to go by our animations");
        }
        catch (Exception e)
        {
            GiveUp($"{e.GetType().Name}: {e.Message}");
        }
    }

    private void GiveUp(string why)
    {
        gaveUp = true;
        hook?.Dispose();
        hook = null;
        FileLog.Write($"physics and posing tools: hair and clothes stay stiff on animations, and what posing tools change is not kept there: {why}");
    }

    private nint Detour(nint a1)
    {
        Tell(false);
        var result = hook!.Original(a1);
        Tell(true);
        return result;
    }

    private void Tell(bool after)
    {
        if (gaveUp)
            return;

        try
        {
            Step?.Invoke(after);
        }
        catch (Exception e)
        {
            // The hook itself is not taken away from inside of it: it only says nothing more.
            gaveUp = true;
            FileLog.Write($"physics and posing tools: nothing is kept on animations any more: {e.GetType().Name}: {e.Message}");
        }
    }

    public void Dispose()
    {
        Plugin.PluginInterface.ActivePluginsChanged -= OnPlugins;
        Step = null;
        hook?.Dispose();
        hook = null;
    }
}
