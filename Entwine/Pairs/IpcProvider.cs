using System;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Entwine.Deform;

namespace Entwine.Pairs;

/// <summary>
/// What Entwine offers to other plugins. It is made for sync plugins: they ask for the setup of the user's own
/// character, carry it to the user's pairs by their own means, and hand it to Entwine on the other side for the
/// character it belongs to. Entwine itself still sends nothing anywhere.
///
/// <code>
/// Entwine.ApiVersion        ()                       -> (int Major, int Minor)
/// Entwine.GetLocalSetup     ()                       -> string   empty: nothing to share
/// Entwine.SetSetup          (int objectIndex, string setup)      empty: same as ClearSetup
/// Entwine.ClearSetup        (int objectIndex)
/// Entwine.LocalSetupChanged event (string setup)
/// Entwine.Ready             event ()
/// Entwine.Disposing         event ()
/// </code>
///
/// A setup is one line of text that only Entwine needs to understand. A received setup is never saved, is forced
/// into safe ranges before use, and is dropped by itself when its character leaves.
/// </summary>
internal sealed class IpcProvider : IDisposable
{
    public const int Major = 1;
    public const int Minor = 0;

    public const string ApiVersionName = "Entwine.ApiVersion";
    public const string GetLocalSetupName = "Entwine.GetLocalSetup";
    public const string SetSetupName = "Entwine.SetSetup";
    public const string ClearSetupName = "Entwine.ClearSetup";
    public const string LocalSetupChangedName = "Entwine.LocalSetupChanged";
    public const string ReadyName = "Entwine.Ready";
    public const string DisposingName = "Entwine.Disposing";

    private readonly Deformer deformer;
    private readonly ICallGateProvider<(int, int)> apiVersion;
    private readonly ICallGateProvider<string> getLocalSetup;
    private readonly ICallGateProvider<int, string, object?> setSetup;
    private readonly ICallGateProvider<int, object?> clearSetup;
    private readonly ICallGateProvider<string, object?> localSetupChanged;
    private readonly ICallGateProvider<object?> ready;
    private readonly ICallGateProvider<object?> disposing;

    public IpcProvider(IDalamudPluginInterface pluginInterface, Deformer deformer)
    {
        this.deformer = deformer;

        apiVersion = pluginInterface.GetIpcProvider<(int, int)>(ApiVersionName);
        getLocalSetup = pluginInterface.GetIpcProvider<string>(GetLocalSetupName);
        setSetup = pluginInterface.GetIpcProvider<int, string, object?>(SetSetupName);
        clearSetup = pluginInterface.GetIpcProvider<int, object?>(ClearSetupName);
        localSetupChanged = pluginInterface.GetIpcProvider<string, object?>(LocalSetupChangedName);
        ready = pluginInterface.GetIpcProvider<object?>(ReadyName);
        disposing = pluginInterface.GetIpcProvider<object?>(DisposingName);

        apiVersion.RegisterFunc(() => (Major, Minor));
        getLocalSetup.RegisterFunc(GetLocalSetup);
        setSetup.RegisterAction(SetSetup);
        clearSetup.RegisterAction(ClearSetup);

        deformer.LocalCodeChanged = code => Send(() => localSetupChanged.SendMessage(code), LocalSetupChangedName);
    }

    /// <summary> Tells plugins that were loaded first that Entwine can be called now. </summary>
    public void AnnounceReady() => Send(() => ready.SendMessage(), ReadyName);

    // Whatever goes wrong in here must stay in here: the caller is another plugin.

    private string GetLocalSetup()
    {
        try
        {
            return deformer.LocalCodeForPairs();
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine could not hand out the local setup.");
            return string.Empty;
        }
    }

    private void SetSetup(int objectIndex, string setup)
    {
        try
        {
            deformer.Receive(objectIndex, setup);
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine could not take a setup from another plugin.");
        }
    }

    private void ClearSetup(int objectIndex)
    {
        try
        {
            deformer.Forget(objectIndex);
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine could not drop a setup on another plugin's request.");
        }
    }

    private static void Send(Action send, string what)
    {
        try
        {
            send();
        }
        catch (Exception e)
        {
            // A listener that throws is that listener's problem.
            Plugin.Log.Warning(e, $"A plugin listening to {what} failed.");
        }
    }

    public void Dispose()
    {
        deformer.LocalCodeChanged = null;
        Send(() => disposing.SendMessage(), DisposingName);

        apiVersion.UnregisterFunc();
        getLocalSetup.UnregisterFunc();
        setSetup.UnregisterAction();
        clearSetup.UnregisterAction();
    }
}
