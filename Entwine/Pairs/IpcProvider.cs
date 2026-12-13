using System;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Entwine.Deform;

namespace Entwine.Pairs;

/// <summary> What Entwine offers to other plugins. </summary>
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
