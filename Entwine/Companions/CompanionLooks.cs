using System;
using System.Collections.Generic;

// What Customize+ lists a profile as, in its own shape.
using CustomizeProfile = (
    System.Guid UniqueId,
    string Name,
    string VirtualPath,
    System.Collections.Generic.List<(string Name, ushort WorldId, byte CharacterType, ushort CharacterSubType)> Characters,
    int Priority,
    bool IsEnabled);

namespace Entwine.Companions;

/// <summary> One thing of the user's own to pick for a companion: a Glamourer design, a Penumbra collection, a Customize+ profile. </summary>
internal readonly record struct LookChoice(Guid Id, string Name);

/// <summary>
/// A companion's look, through the plugins that make looks: Glamourer for what it wears and how its body is made,
/// Penumbra for the collection its mods come from, Customize+ for a body profile. Each is asked over its public IPC,
/// by the companion's place in the object table, the way Brio does for its GPose actors. Each is optional: a plugin
/// that is not there, or answers in another shape, is noted in the log once and left out, and the rest carries on.
/// Everything here runs on the game's main thread.
///
/// <code>
/// Glamourer   Glamourer.ApiVersion.V2                () -> (int, int)
///             Glamourer.GetDesignList.V2             () -> Dictionary&lt;Guid, string&gt;
///             Glamourer.GetStateBase64               (int objectIndex, uint key) -> (int, string?)
///             Glamourer.ApplyState                   (object state, int objectIndex, uint key, ulong flags) -> int
///             Glamourer.ApplyDesign                  (Guid design, int objectIndex, uint key, ulong flags) -> int
///             Glamourer.RevertStateName              (string name, uint key, ulong flags) -> int
/// Penumbra    Penumbra.ApiVersion.V5                 () -> (int, int)
///             Penumbra.GetCollections.V5             () -> Dictionary&lt;Guid, string&gt;
///             Penumbra.GetCollectionForObject.V5     (int objectIndex) -> (bool, bool, (Guid, string))
///             Penumbra.SetCollectionForObject.V5     (int objectIndex, Guid? collection, bool allowCreate, bool allowDelete) -> (int, (Guid, string)?)
/// Customize+  CustomizePlus.General.GetApiVersion    () -> (int, int)
///             CustomizePlus.Profile.GetList          () -> list of profiles
///             CustomizePlus.Profile.GetActiveProfileIdOnCharacter (ushort objectIndex) -> (int, Guid?)
///             CustomizePlus.Profile.GetByUniqueId    (Guid profile) -> (int, string?)
///             CustomizePlus.Profile.SetTemporaryProfileOnCharacter (ushort objectIndex, string profile) -> (int, Guid?)
///             CustomizePlus.Profile.DeleteTemporaryProfileByUniqueId (Guid profile) -> int
/// </code>
/// </summary>
internal sealed class CompanionLooks
{
    // Glamourer's flags: 1 once, 2 what is worn, 4 how the body is made, 8 lock. A design goes on once; a copied
    // look and a revert cover what is worn and the body, and nothing is ever locked.
    private const ulong DesignFlags = 1 | 2 | 4;
    private const ulong StateFlags = 2 | 4;

    private readonly HashSet<string> said = new(StringComparer.Ordinal);
    private long listedAt = long.MinValue / 2;

    /// <summary> The user's own designs, collections and profiles, by name, as of the last time they were read. </summary>
    public List<LookChoice> Designs { get; private set; } = [];

    public List<LookChoice> Collections { get; private set; } = [];

    public List<LookChoice> Profiles { get; private set; } = [];

    /// <summary> Whether each plugin answered the last time it was asked for its list. </summary>
    public bool Glamourer { get; private set; }

    public bool Penumbra { get; private set; }

    public bool Customize { get; private set; }

    /// <summary> For the offline preview: lists that were put here by hand stay, and nobody is asked. </summary>
    internal bool Frozen = false;

    /// <summary> For the offline preview: what the three plugins would have listed. </summary>
    internal void Pretend(List<LookChoice> designs, List<LookChoice> collections, List<LookChoice> profiles)
    {
        Frozen = true;
        (Designs, Collections, Profiles) = (designs, collections, profiles);
        (Glamourer, Penumbra, Customize) = (designs.Count > 0, collections.Count > 0, profiles.Count > 0);
    }

    /// <summary> Reads the three lists again, at most every few seconds unless told to. Call while a window shows them. </summary>
    public void Refresh(bool now = false)
    {
        if (Frozen)
            return;

        var tick = Environment.TickCount64;
        if (!now && tick - listedAt < 5000)
            return;

        listedAt = tick;
        Glamourer = Try("Glamourer's designs", () =>
        {
            var (major, minor) = Gate<(int, int)>("Glamourer.ApiVersion.V2").InvokeFunc();
            Once("glamourer-version", $"companions: Glamourer answers, IPC version {major}.{minor}");
            Designs = Sorted(Gate<Dictionary<Guid, string>>("Glamourer.GetDesignList.V2").InvokeFunc());
        });
        if (!Glamourer)
            Designs = [];

        Penumbra = Try("Penumbra's collections", () =>
        {
            var (major, minor) = Gate<(int, int)>("Penumbra.ApiVersion.V5").InvokeFunc();
            Once("penumbra-version", $"companions: Penumbra answers, IPC version {major}.{minor}");
            Collections = Sorted(Gate<Dictionary<Guid, string>>("Penumbra.GetCollections.V5").InvokeFunc());
        });
        if (!Penumbra)
            Collections = [];

        Customize = Try("Customize+'s profiles", () =>
        {
            var (major, minor) = Gate<(int, int)>("CustomizePlus.General.GetApiVersion").InvokeFunc();
            Once("customize-version", $"companions: Customize+ answers, IPC version {major}.{minor}");
            var profiles = new List<LookChoice>();
            foreach (var profile in Gate<IList<CustomizeProfile>>("CustomizePlus.Profile.GetList").InvokeFunc() ?? [])
            {
                if (profile.UniqueId != Guid.Empty && !string.IsNullOrWhiteSpace(profile.Name))
                    profiles.Add(new LookChoice(profile.UniqueId, profile.Name));
            }

            profiles.Sort(ByName);
            Profiles = profiles;
        });
        if (!Customize)
            Profiles = [];
    }

    /// <summary>
    /// The collection a companion's mods come from, set before it is drawn so that it is drawn with it. True when
    /// Penumbra was told something that a companion already drawn needs to be drawn again for.
    /// </summary>
    public bool AssignCollection(CompanionConfig companion, int objectIndex, int userIndex, out bool settingsChanged)
    {
        settingsChanged = false;
        var who = companion.Name;
        switch (companion.Collection)
        {
            case CompanionCollection.Leave when !companion.CollectionAssigned:
                return false;

            case CompanionCollection.Leave:
            {
                // What Entwine assigned before goes again, so Penumbra's own choice is what counts.
                var done = Try($"taking {who}'s collection away again in Penumbra", () =>
                {
                    var (code, _) = SetCollection(objectIndex, null, allowCreate: false);
                    FileLog.Write($"companions: {who}: Penumbra decides its collection by itself again (Penumbra answered {code})");
                });
                companion.CollectionAssigned = false;
                settingsChanged = true;
                return done;
            }

            default:
            {
                var changed = false;
                Try($"giving {who} its collection in Penumbra", () =>
                {
                    Guid wanted;
                    string name;
                    if (companion.Collection == CompanionCollection.Mine)
                    {
                        var (valid, _, mine) = Gate<int, (bool, bool, (Guid, string))>("Penumbra.GetCollectionForObject.V5").InvokeFunc(userIndex);
                        if (!valid || mine.Item1 == Guid.Empty)
                        {
                            FileLog.Write($"companions: {who}: Penumbra names no collection for your own character, so {who} keeps Penumbra's own choice");
                            return;
                        }

                        (wanted, name) = mine;
                    }
                    else
                    {
                        (wanted, name) = (companion.CollectionId, companion.CollectionName);
                    }

                    var (code, old) = SetCollection(objectIndex, wanted, allowCreate: true);

                    // 0 is done, 1 is "it had that one already".
                    if (code is 0 or 1)
                    {
                        changed = code == 0;
                        FileLog.Write($"companions: {who}: Penumbra collection \"{name}\"{(code == 1 ? " (as before)" : old is { } was ? $" (was \"{was.Item2}\")" : string.Empty)}");
                    }
                    else
                    {
                        FileLog.Write($"companions: {who}: Penumbra did not take the collection \"{name}\" (it answered {code}); {who} keeps Penumbra's own choice");
                    }
                });

                if (changed && !companion.CollectionAssigned)
                {
                    companion.CollectionAssigned = true;
                    settingsChanged = true;
                }

                return changed;
            }
        }
    }

    private static (int Code, (Guid, string)? Old) SetCollection(int objectIndex, Guid? collection, bool allowCreate)
        => Gate<int, Guid?, bool, bool, (int, (Guid, string)?)>("Penumbra.SetCollectionForObject.V5").InvokeFunc(objectIndex, collection, allowCreate, true);

    /// <summary> What a companion wears and how its body is made, once it is drawn. True when Glamourer took it. </summary>
    public bool Dress(CompanionConfig companion, int objectIndex, int userIndex)
    {
        var who = companion.Name;
        var applied = false;
        switch (companion.Look)
        {
            case CompanionLook.Me:
                Try($"copying your look onto {who} with Glamourer", () =>
                {
                    var (code, state) = Gate<int, uint, (int, string?)>("Glamourer.GetStateBase64").InvokeFunc(userIndex, 0u);
                    if (code != 0 || string.IsNullOrEmpty(state))
                    {
                        FileLog.Write($"companions: {who}: Glamourer gave no look for your own character (it answered {code}); {who} keeps the game's own copy of you");
                        return;
                    }

                    var took = Gate<object, int, uint, ulong, int>("Glamourer.ApplyState").InvokeFunc(state, objectIndex, 0u, StateFlags);
                    applied = took == 0;
                    FileLog.Write(applied
                        ? $"companions: {who}: looks as you do now, through Glamourer"
                        : $"companions: {who}: Glamourer did not put your look on it (it answered {took})");
                });
                break;

            case CompanionLook.Design:
                Try($"putting a Glamourer design on {who}", () =>
                {
                    var took = Gate<Guid, int, uint, ulong, int>("Glamourer.ApplyDesign").InvokeFunc(companion.Design, objectIndex, 0u, DesignFlags);
                    applied = took == 0;
                    FileLog.Write(applied
                        ? $"companions: {who}: wears the Glamourer design \"{companion.DesignName}\""
                        : $"companions: {who}: Glamourer did not put the design \"{companion.DesignName}\" on it (it answered {took}{(took == 4 ? ": no such design any more" : string.Empty)})");
                });
                break;
        }

        return applied;
    }

    /// <summary> A companion's Customize+ profile, once it is drawn. The temporary profile Customize+ made for it, if it made one. </summary>
    public Guid? Shape(CompanionConfig companion, int objectIndex, int userIndex)
    {
        if (companion.Profile == CompanionProfile.Leave)
            return null;

        var who = companion.Name;
        Guid? made = null;
        Try($"giving {who} a Customize+ profile", () =>
        {
            var profile = companion.ProfileId;
            var name = companion.ProfileName;
            if (companion.Profile == CompanionProfile.Mine)
            {
                var (found, active) = Gate<ushort, (int, Guid?)>("CustomizePlus.Profile.GetActiveProfileIdOnCharacter").InvokeFunc((ushort)userIndex);
                if (found != 0 || active is not { } mine)
                {
                    FileLog.Write($"companions: {who}: your own character has no Customize+ profile active, so {who} gets none");
                    return;
                }

                (profile, name) = (mine, "the one on your character");
            }

            var (read, data) = Gate<Guid, (int, string?)>("CustomizePlus.Profile.GetByUniqueId").InvokeFunc(profile);
            if (read != 0 || string.IsNullOrEmpty(data))
            {
                FileLog.Write($"companions: {who}: Customize+ could not hand out the profile \"{name}\" (it answered {read})");
                return;
            }

            var (code, temporary) = Gate<ushort, string, (int, Guid?)>("CustomizePlus.Profile.SetTemporaryProfileOnCharacter").InvokeFunc((ushort)objectIndex, data);
            made = code == 0 ? temporary : null;
            FileLog.Write(code == 0
                ? $"companions: {who}: Customize+ profile \"{name}\""
                : $"companions: {who}: Customize+ did not put the profile \"{name}\" on it (it answered {code})");
        });
        return made;
    }

    /// <summary>
    /// Tidies up after a companion that is gone: what Glamourer remembers under its name is put back, and the
    /// temporary Customize+ profile goes. The collection stays assigned in Penumbra, as the companion's own.
    /// </summary>
    public void Undress(string who, bool glamourerApplied, Guid? customizeProfile)
    {
        if (glamourerApplied)
        {
            Try($"putting back what Glamourer remembers of {who}", () =>
            {
                var code = Gate<string, uint, ulong, int>("Glamourer.RevertStateName").InvokeFunc(who, 0u, StateFlags);
                FileLog.Write($"companions: {who}: Glamourer forgets the look it was given (it answered {code})");
            });
        }

        if (customizeProfile is { } profile)
        {
            Try($"taking {who}'s temporary Customize+ profile away", () =>
            {
                var code = Gate<Guid, int>("CustomizePlus.Profile.DeleteTemporaryProfileByUniqueId").InvokeFunc(profile);
                FileLog.Write($"companions: {who}: its temporary Customize+ profile is gone (Customize+ answered {code})");
            });
        }
    }

    // ---- asking ----

    private static Dalamud.Plugin.Ipc.ICallGateSubscriber<TRet> Gate<TRet>(string name) => Plugin.PluginInterface.GetIpcSubscriber<TRet>(name);

    private static Dalamud.Plugin.Ipc.ICallGateSubscriber<T1, TRet> Gate<T1, TRet>(string name) => Plugin.PluginInterface.GetIpcSubscriber<T1, TRet>(name);

    private static Dalamud.Plugin.Ipc.ICallGateSubscriber<T1, T2, TRet> Gate<T1, T2, TRet>(string name) => Plugin.PluginInterface.GetIpcSubscriber<T1, T2, TRet>(name);

    private static Dalamud.Plugin.Ipc.ICallGateSubscriber<T1, T2, T3, TRet> Gate<T1, T2, T3, TRet>(string name)
        => Plugin.PluginInterface.GetIpcSubscriber<T1, T2, T3, TRet>(name);

    private static Dalamud.Plugin.Ipc.ICallGateSubscriber<T1, T2, T3, T4, TRet> Gate<T1, T2, T3, T4, TRet>(string name)
        => Plugin.PluginInterface.GetIpcSubscriber<T1, T2, T3, T4, TRet>(name);

    /// <summary>
    /// Does one thing with another plugin. Whatever goes wrong stays here: the plugin is not there, it answers in
    /// another shape, or it fails. That is told to the log the first time for each thing, and not again until it has worked once.
    /// </summary>
    private bool Try(string what, Action ask)
    {
        try
        {
            ask();
            said.Remove(what);
            return true;
        }
        catch (Exception e)
        {
            if (said.Count < 256 && said.Add(what))
                FileLog.Write($"companions: {what} did not work, so that is left out: {e.GetType().Name}: {e.Message}");
            return false;
        }
    }

    private void Once(string key, string line)
    {
        if (said.Add(key))
            FileLog.Write(line);
    }

    private static List<LookChoice> Sorted(Dictionary<Guid, string>? named)
    {
        var list = new List<LookChoice>();
        foreach (var (id, name) in named ?? [])
        {
            if (id != Guid.Empty && !string.IsNullOrWhiteSpace(name))
                list.Add(new LookChoice(id, name));
        }

        list.Sort(ByName);
        return list;
    }

    private static int ByName(LookChoice a, LookChoice b)
    {
        var byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        return byName != 0 ? byName : a.Id.CompareTo(b.Id);
    }
}
