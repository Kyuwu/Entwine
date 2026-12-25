using System;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Pairs;

/// <summary> What Entwine offers to other plugins. </summary>
internal sealed class IpcProvider : IDisposable
{
    public const int Major = 1;
    public const int Minor = 1;

    public const string ApiVersionName = "Entwine.ApiVersion";
    public const string GetLocalSetupName = "Entwine.GetLocalSetup";
    public const string SetSetupName = "Entwine.SetSetup";
    public const string ClearSetupName = "Entwine.ClearSetup";
    public const string LocalSetupChangedName = "Entwine.LocalSetupChanged";
    public const string HoldName = "Entwine.Anim.Hold";
    public const string SpeedName = "Entwine.Anim.Speed";
    public const string LinkName = "Entwine.Anim.Link";
    public const string StopName = "Entwine.Anim.Stop";
    public const string ReadyName = "Entwine.Ready";
    public const string DisposingName = "Entwine.Disposing";

    private readonly Deformer deformer;
    private readonly PartnerTools tools;
    private readonly ICallGateProvider<(int, int)> apiVersion;
    private readonly ICallGateProvider<string> getLocalSetup;
    private readonly ICallGateProvider<int, string, object?> setSetup;
    private readonly ICallGateProvider<int, object?> clearSetup;
    private readonly ICallGateProvider<string, object?> localSetupChanged;
    private readonly ICallGateProvider<int[], bool, object?> hold;
    private readonly ICallGateProvider<float> speed;
    private readonly ICallGateProvider<int, int, int, string> link;
    private readonly ICallGateProvider<object?> stop;
    private readonly ICallGateProvider<object?> ready;
    private readonly ICallGateProvider<object?> disposing;

    public IpcProvider(IDalamudPluginInterface pluginInterface, Deformer deformer, PartnerTools tools)
    {
        this.deformer = deformer;
        this.tools = tools;

        apiVersion = pluginInterface.GetIpcProvider<(int, int)>(ApiVersionName);
        getLocalSetup = pluginInterface.GetIpcProvider<string>(GetLocalSetupName);
        setSetup = pluginInterface.GetIpcProvider<int, string, object?>(SetSetupName);
        clearSetup = pluginInterface.GetIpcProvider<int, object?>(ClearSetupName);
        localSetupChanged = pluginInterface.GetIpcProvider<string, object?>(LocalSetupChangedName);
        hold = pluginInterface.GetIpcProvider<int[], bool, object?>(HoldName);
        speed = pluginInterface.GetIpcProvider<float>(SpeedName);
        link = pluginInterface.GetIpcProvider<int, int, int, string>(LinkName);
        stop = pluginInterface.GetIpcProvider<object?>(StopName);
        ready = pluginInterface.GetIpcProvider<object?>(ReadyName);
        disposing = pluginInterface.GetIpcProvider<object?>(DisposingName);

        apiVersion.RegisterFunc(() => (Major, Minor));
        getLocalSetup.RegisterFunc(GetLocalSetup);
        setSetup.RegisterAction(SetSetup);
        clearSetup.RegisterAction(ClearSetup);
        hold.RegisterAction(Hold);
        speed.RegisterFunc(() => tools.Held.Speed);
        link.RegisterFunc(Link);
        stop.RegisterAction(() => Hold([], false));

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

    /// <summary> The characters another plugin plays an animation on, by their place in the object table: in group pose the copies'. On the game's main thread. </summary>
    private void Hold(int[] objectIndexes, bool followsSpeed)
    {
        try
        {
            Span<HeldActor> who = stackalloc HeldActor[AnimHold.MostActors];
            var count = 0;
            foreach (var index in objectIndexes ?? [])
            {
                if (count < who.Length && index >= 0 && Plugin.ObjectTable[index] is { } actor)
                    who[count++] = new HeldActor(index, actor.Address);
            }

            tools.HoldAnimation(who[..count], followsSpeed);
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine could not leave characters to another plugin.");
        }
    }

    private string Link(int giver, int receiver, int spot)
    {
        try
        {
            return tools.LinkAnimation(giver, receiver, spot);
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine could not link two characters for another plugin.");
            return "Entwine had an error. Its log says which.";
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
        hold.UnregisterAction();
        speed.UnregisterFunc();
        link.UnregisterFunc();
        stop.UnregisterAction();
    }
}
