using System;
using System.Collections.Generic;
using Dalamud.Hooking;

namespace Entwine.Interop;

/// <summary>
/// Tells just before and just after posing tools (LivePose, Brio) put their changes on the bones. Those do it right after the game's own step for hanging bones, once a frame, long before the
/// render hook; an animation of the Animations tab that is laid there would take their changes away, so it has to know them (<see cref="Deform.PoseEditor.SeeEdits"/>).
/// <para> Only there while such a tool is loaded, and made anew whenever plugins come or go: the hook that was made last is around all others, and only from around theirs both sides are seen.
/// Whatever goes wrong here only leaves a tool's changes out while an animation plays. On the game's main thread, but for the news of plugins. </para>
/// </summary>
internal sealed class PosingHook : IDisposable
{
    /// <summary> The one both tools hook themselves. </summary>
    private const string Signature = "48 89 5C 24 ?? 48 89 6C 24 ?? 48 89 74 24 ?? 57 41 54 41 56 48 83 EC ?? 48 8B 59 ?? 45 33 E4";

    private static readonly string[] Tools = ["LivePose", "Brio"];

    private delegate nint StepDelegate(nint a1);

    private Hook<StepDelegate>? hook;
    private nint address;
    private bool gaveUp;
    private volatile bool look = true;

    /// <summary> Before the tools' changes (false) and after them (true). </summary>
    public event Action<bool>? Step;

    public PosingHook() => Plugin.PluginInterface.ActivePluginsChanged += OnPlugins;

    private void OnPlugins(Dalamud.Plugin.IActivePluginsChangedEventArgs args) => look = true;

    /// <summary> Every frame: looks which tools are loaded once that may have changed. </summary>
    public void Tick()
    {
        if (!look || gaveUp)
            return;

        look = false;
        try
        {
            var loaded = new List<string>();
            foreach (var installed in Plugin.PluginInterface.InstalledPlugins)
            {
                if (installed.IsLoaded && Array.IndexOf(Tools, installed.InternalName) >= 0 && !loaded.Contains(installed.InternalName))
                    loaded.Add(installed.InternalName);
            }

            var had = hook != null;
            hook?.Dispose();
            hook = null;
            if (loaded.Count == 0)
            {
                if (had)
                    FileLog.Write("posing tools: none is loaded any more");
                return;
            }

            if (address == nint.Zero)
            {
                var hits = Plugin.SigScanner.ScanAllText(Signature);
                if (hits.Length != 1)
                {
                    GiveUp($"the step they use was found {hits.Length} times instead of once");
                    return;
                }

                address = hits[0];
            }

            hook = Plugin.Interop.HookFromAddress<StepDelegate>(address, Detour);
            hook.Enable();
            FileLog.Write($"posing tools: {string.Join(" and ", loaded)} loaded; what they change on a body stays on it while an animation plays");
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
        FileLog.Write($"posing tools: what they change on a body is not kept while an animation plays: {why}");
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
            FileLog.Write($"posing tools: what they change on a body is no longer kept while an animation plays: {e.GetType().Name}: {e.Message}");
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
