using System;
using System.Collections.Generic;
using System.Linq;

namespace Entwine.Anims;

/// <summary> What the user picked in their mods, and a way to pick something else. On the game's main thread. </summary>
internal interface IModPicks
{
    /// <summary> The options picked in each group of a mod, by its folder and by the names Penumbra has for them; null where nothing was ever picked in it, and it is as it comes. False when nobody can
    /// say right now: then it is as it was. </summary>
    bool Picked(string mod, out IReadOnlyDictionary<string, IReadOnlyList<string>>? picked);

    /// <summary> Picks these in a group from now on. Why that did not work, in a few words for the user; empty when it did. </summary>
    string Pick(string mod, string group, bool many, List<string> options);
}

/// <summary> The same in Penumbra: in the collection the user's own character has, so it is one choice for Entwine, for Penumbra and for whoever sees the user's mods. </summary>
internal sealed class PenumbraPicks : IModPicks
{
    private const string NotThere = "Penumbra did not answer.";

    /// <summary> The answers of Penumbra to a change (PenumbraApiEc). </summary>
    private const int Done = 0, AsItWas = 1, NoMod = 3, Held = 19;

    /// <summary> The user's character is always the first of the game's objects. </summary>
    private const int Own = 0;

    private bool said;

    /// <summary> Without an answer Penumbra is left alone for so long, in milliseconds: it is gone, or being loaded anew. </summary>
    private const long Rests = 3000;
    private long restsUntil;

    private static Guid? Collection()
    {
        var (valid, _, collection) = Plugin.PluginInterface.GetIpcSubscriber<int, (bool, bool, (Guid, string))>("Penumbra.GetCollectionForObject.V5").InvokeFunc(Own);
        return valid && collection.Item1 != Guid.Empty ? collection.Item1 : null;
    }

    public bool Picked(string mod, out IReadOnlyDictionary<string, IReadOnlyList<string>>? picked)
    {
        picked = null;
        if (Environment.TickCount64 < restsUntil)
            return false;

        try
        {
            if (Collection() is not { } collection)
                return false;
            var (code, settings) = Plugin.PluginInterface.GetIpcSubscriber<Guid, string, string, bool, (int, (bool, int, Dictionary<string, List<string>>, bool)?)>("Penumbra.GetCurrentModSettings.V5")
                .InvokeFunc(collection, mod, string.Empty, false);
            picked = settings?.Item3?.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value, StringComparer.Ordinal);
            return code == Done;
        }
        catch (Exception e)
        {
            Say(e);
            restsUntil = Environment.TickCount64 + Rests;
            return false;
        }
    }

    public string Pick(string mod, string group, bool many, List<string> options)
    {
        try
        {
            if (Collection() is not { } collection)
                return NotThere;
            var code = many
                ? Plugin.PluginInterface.GetIpcSubscriber<Guid, string, string, string, IReadOnlyList<string>, int>("Penumbra.TrySetModSettings.V5").InvokeFunc(collection, mod, string.Empty, group, options)
                : Plugin.PluginInterface.GetIpcSubscriber<Guid, string, string, string, string, int>("Penumbra.TrySetModSetting.V5").InvokeFunc(collection, mod, string.Empty, group, options[0]);
            if (code is Done or AsItWas)
                return string.Empty;

            FileLog.Write($"animations: Penumbra did not take a setting of a mod (it answered {code})");
            return code switch
            {
                NoMod => "This mod is gone from Penumbra.",
                Held => "Another plugin holds the settings of this mod for now.",
                _ => $"Penumbra did not take it (it answered {code}).",
            };
        }
        catch (Exception e)
        {
            Say(e);
            return NotThere;
        }
    }

    /// <summary> Once: it is asked again and again. </summary>
    private void Say(Exception e)
    {
        if (!said)
            FileLog.Write($"animations: Penumbra does not say what is picked in the mods ({e.GetType().Name}), so they are as they were");
        said = true;
    }
}
