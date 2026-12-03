using System;
using Dalamud.Hooking;

namespace Entwine.Interop;

/// <summary>
/// Runs a callback once per frame at the point where every skeleton holds its final pose and nothing has been drawn yet.
/// </summary>
/// <remarks>
/// Frame order in the game (Framework task priorities, low runs first), checked against game version 2026.11.25:
///   0x13 animation sampling, 0x16 look-at IK, 0x19 bone physics (Brio applies its poses right after this),
///   0x1E Render::Manager::Render, which runs in this order:
///     SkeletonHelper.SyncModelSpacePoses  (every pose gets a consistent model space)
///     the function hooked here            (Customize+ applies its bone edits in its detour, before the original)
///     the render views                    (the poses are read for drawing)
/// The plugin framework update runs before all of this, so bones read there are one frame old.
///
/// This hooks the same function as Customize+ and does its work after calling the original. Whichever of the two
/// hooks sits outermost, Customize+ has then already written its bones for this frame.
/// </remarks>
internal sealed class RenderHook : IDisposable
{
    // The call site inside the once-per-frame pre-render function; the same signature Customize+ uses for its render hook.
    private const string Signature = "E8 ?? ?? ?? ?? 48 81 C3 ?? ?? ?? ?? BF ?? ?? ?? ?? 33 ED";

    private delegate nint RenderDelegate(nint a1, nint a2, nint a3, int a4);

    private Hook<RenderDelegate>? hook;
    private bool faulted;

    /// <summary> Null while the hook works. Otherwise the reason the plugin has switched itself off. </summary>
    public string? Failure { get; private set; }

    /// <summary> Address of the hooked function relative to the game module, for the diagnostics display. </summary>
    public long ModuleOffset { get; private set; }

    public long Calls { get; private set; }

    /// <summary> Raised on the game's main thread, after all pose edits of the frame and before drawing. </summary>
    public event Action? AfterPoseEdits;

    public RenderHook()
    {
        try
        {
            var scanner = Plugin.SigScanner;

            // A signature that matches nowhere or in several places means the game changed: do not guess.
            var hits = scanner.ScanAllText(Signature);
            if (hits.Length != 1)
            {
                Fail($"the render hook signature matched {hits.Length} places instead of 1. The game was probably patched; Entwine needs an update.");
                return;
            }

            if (!scanner.TryScanText(Signature, out var address) || address == nint.Zero)
            {
                Fail("the render hook signature could not be resolved. The game was probably patched; Entwine needs an update.");
                return;
            }

            ModuleOffset = address - scanner.Module.BaseAddress;
            hook = Plugin.Interop.HookFromAddress<RenderDelegate>(address, Detour);
            hook.Enable();
            Plugin.Log.Information($"Render hook installed at ffxiv_dx11.exe+{ModuleOffset:X}.");
        }
        catch (Exception e)
        {
            hook?.Dispose();
            hook = null;
            Fail($"the render hook could not be installed ({e.GetType().Name}: {e.Message}).");
        }
    }

    private void Fail(string reason)
    {
        Failure = reason;
        Plugin.Log.Error($"Entwine is switched off: {reason}");
    }

    /// <summary>
    /// Raised just before the game's function runs. Whether this comes before or after Customize+ depends on which
    /// plugin loaded last, so it is only a fallback for testing.
    /// </summary>
    public event Action? BeforeOriginal;

    private nint Detour(nint a1, nint a2, nint a3, int a4)
    {
        if (!faulted && BeforeOriginal != null)
        {
            try
            {
                BeforeOriginal.Invoke();
            }
            catch (Exception e)
            {
                faulted = true;
                Fail($"an error occurred before the game's function ({e.GetType().Name}: {e.Message}).");
                Plugin.Log.Error(e, "Exception in the early render hook callback.");
                FileLog.Write($"ERROR, render hook stopped: {e}");
            }
        }

        // The game's own work always runs, with untouched arguments, whatever happens on our side.
        var result = hook!.Original(a1, a2, a3, a4);

        if (faulted)
            return result;

        try
        {
            Calls++;
            AfterPoseEdits?.Invoke();
        }
        catch (Exception e)
        {
            faulted = true;
            Fail($"an error occurred while reading bones ({e.GetType().Name}: {e.Message}).");
            Plugin.Log.Error(e, "Exception in the render hook callback.");
            FileLog.Write($"ERROR, render hook stopped: {e}");
        }

        return result;
    }

    public void Dispose()
    {
        AfterPoseEdits = null;
        BeforeOriginal = null;
        hook?.Dispose();
        hook = null;
    }
}
