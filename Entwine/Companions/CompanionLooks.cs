using System;
using System.Collections.Generic;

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

/// <summary> A companion's look, through the plugins that make looks: Glamourer for what it wears and how its body is made. </summary>
internal sealed class CompanionLooks
{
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

    /// <summary> Reads the three lists again, at most every few seconds. </summary>
    public void Refresh()
    {
        if (Frozen)
            return;

        var tick = Environment.TickCount64;
        if (tick - listedAt < 5000)
            return;

        listedAt = tick;
        Glamourer = Try("Glamourer's designs", () =>
        {
            if (!said.Contains("glamourer-version"))
            {
                var (major, minor) = Gate<(int, int)>("Glamourer.ApiVersion.V2").InvokeFunc();
                Once("glamourer-version", $"companions: Glamourer answers, IPC version {major}.{minor}");
            }

            Designs = Sorted(Gate<Dictionary<Guid, string>>("Glamourer.GetDesignList.V2").InvokeFunc());
        });
        if (!Glamourer)
            Designs = [];

        Penumbra = Try("Penumbra's collections", () =>
        {
            if (!said.Contains("penumbra-version"))
            {
                var (major, minor) = Gate<(int, int)>("Penumbra.ApiVersion.V5").InvokeFunc();
                Once("penumbra-version", $"companions: Penumbra answers, IPC version {major}.{minor}");
            }

            Collections = Sorted(Gate<Dictionary<Guid, string>>("Penumbra.GetCollections.V5").InvokeFunc());
        });
        if (!Penumbra)
            Collections = [];

        Customize = Try("Customize+'s profiles", () =>
        {
            if (!said.Contains("customize-version"))
            {
                var (major, minor) = Gate<(int, int)>("CustomizePlus.General.GetApiVersion").InvokeFunc();
                Once("customize-version", $"companions: Customize+ answers, IPC version {major}.{minor}");
            }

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

    /// <summary> The collection a companion's mods come from, set before it is drawn so that it is drawn with it. A look file brings its own mods, so it has none then. </summary>
    public bool AssignCollection(CompanionConfig companion, int objectIndex, int userIndex, out bool settingsChanged, out LookResult result)
    {
        settingsChanged = false;
        result = LookResult.Fine;
        var who = companion.Name;
        var fromFile = companion.Look == CompanionLook.File && companion.LookFile.Length > 0;
        switch (fromFile ? CompanionCollection.Leave : companion.Collection)
        {
            case CompanionCollection.Leave when !companion.CollectionAssigned:
                return false;

            case CompanionCollection.Leave:
            {
                var done = Unassign(who, objectIndex, fromFile ? "its mods come from its look file alone" : "Penumbra decides its collection by itself again");
                companion.CollectionAssigned = false;
                settingsChanged = true;
                return done;
            }

            default:
            {
                var changed = false;
                var answer = LookResult.NoPlugin;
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
                            answer = new LookResult(LookOutcome.Failed, "Penumbra names no collection for your own character.");
                            return;
                        }

                        (wanted, name) = mine;
                    }
                    else
                    {
                        (wanted, name) = (companion.CollectionId, companion.CollectionName);
                    }

                    var (code, old) = SetCollection(objectIndex, wanted, allowCreate: true);
                    answer = LookCodes.Penumbra(code);

                    if (code is 0 or 1)
                    {
                        changed = code == 0;
                        FileLog.Write($"companions: {who}: Penumbra collection \"{name}\"{(code == 1 ? " (as before)" : old is { } was ? $" (was \"{was.Item2}\")" : string.Empty)}");

                        var (known, _, now) = Gate<int, (bool, bool, (Guid, string))>("Penumbra.GetCollectionForObject.V5").InvokeFunc(objectIndex);
                        if (known && now.Item1 != wanted)
                        {
                            FileLog.Write($"companions: {who}: asked back, Penumbra names the collection \"{now.Item2}\" for it, not \"{name}\"");
                            answer = new LookResult(LookOutcome.Failed, $"Penumbra uses the collection \"{now.Item2}\" for it, not \"{name}\".");
                        }
                    }
                    else
                    {
                        FileLog.Write($"companions: {who}: Penumbra did not take the collection \"{name}\" (it answered {code}); {who} keeps Penumbra's own choice");
                    }
                });

                result = answer;
                if (changed && !companion.CollectionAssigned)
                {
                    companion.CollectionAssigned = true;
                    settingsChanged = true;
                }

                return changed;
            }
        }
    }

    /// <summary> As a companion goes: the collection Entwine set for its name in Penumbra goes with it. </summary>
    public void ReleaseCollection(CompanionConfig companion, int objectIndex)
    {
        if (!companion.CollectionAssigned)
            return;

        Unassign(companion.Name, objectIndex, "its collection in Penumbra goes with it");
        companion.CollectionAssigned = false;
    }

    /// <summary> Takes away what Penumbra has set for whoever is at that place in the object table, and says so in the log. </summary>
    private bool Unassign(string who, int objectIndex, string words)
        => Try($"taking {who}'s collection away again in Penumbra", () =>
        {
            var (code, _) = SetCollection(objectIndex, null, allowCreate: false);
            FileLog.Write($"companions: {who}: {words} (Penumbra answered {code})");
        });

    private static (int Code, (Guid, string)? Old) SetCollection(int objectIndex, Guid? collection, bool allowCreate)
        => Gate<int, Guid?, bool, bool, (int, (Guid, string)?)>("Penumbra.SetCollectionForObject.V5").InvokeFunc(objectIndex, collection, allowCreate, true);

    /// <summary> What a companion wears and how its body is made, once it is drawn. </summary>
    public LookResult Dress(CompanionConfig companion, int objectIndex, int userIndex, bool fresh, out bool applied)
    {
        var who = companion.Name;
        var took = false;
        var result = LookResult.NoPlugin;
        switch (companion.Look)
        {
            case CompanionLook.Me:
                Try($"copying your look onto {who} with Glamourer", () =>
                {
                    result = CopyUser(who, objectIndex, userIndex, quiet: false, ref took);
                });
                break;

            case CompanionLook.Design:
                Try($"putting a Glamourer design on {who}", () =>
                {
                    if (fresh)
                    {
                        var under = Gate<int, uint, ulong, int>("Glamourer.RevertState").InvokeFunc(objectIndex, 0u, StateFlags);
                        if (under == 6)
                        {
                            FileLog.Write($"companions: {who}: Glamourer did not put its own look back first (it answered 6: {Meaning(6)}){LockNote(objectIndex, 6)}");
                            result = new LookResult(LookOutcome.Locked, "Glamourer holds this companion's look locked.");
                            return;
                        }
                    }

                    var code = Gate<Guid, int, uint, ulong, int>("Glamourer.ApplyDesign").InvokeFunc(companion.Design, objectIndex, 0u, DesignFlags);
                    result = LookCodes.Glamourer(code);
                    took |= code == 0;
                    FileLog.Write(code == 0
                        ? $"companions: {who}: wears the Glamourer design \"{companion.DesignName}\""
                        : $"companions: {who}: Glamourer did not put the design \"{companion.DesignName}\" on it (it answered {code}: {Meaning(code)}){LockNote(objectIndex, code)}");
                });
                break;

            default:
                result = LookResult.Fine;
                break;
        }

        applied = took;
        return result;
    }

    /// <summary> The user's own look, as Glamourer has it, put on a companion whole. </summary>
    private LookResult CopyUser(string who, int objectIndex, int userIndex, bool quiet, ref bool took)
    {
        var (code, state) = Gate<int, uint, (int, string?)>("Glamourer.GetStateBase64").InvokeFunc(userIndex, 0u);
        if (code != 0 || string.IsNullOrEmpty(state))
        {
            FileLog.Write($"companions: {who}: Glamourer gave no look for your own character (it answered {code}: {Meaning(code)}); {who} keeps the game's own copy of you");
            return code == 6
                ? new LookResult(LookOutcome.Locked, "Glamourer holds your own character's look locked.")
                : new LookResult(LookOutcome.Failed, $"Glamourer gave no look for your own character (it answered {code}).");
        }

        var answer = Gate<object, int, uint, ulong, int>("Glamourer.ApplyState").InvokeFunc(state, objectIndex, 0u, StateFlags);
        took |= answer == 0;
        if (answer != 0)
            FileLog.Write($"companions: {who}: Glamourer did not put your look on it (it answered {answer}: {Meaning(answer)}){LockNote(objectIndex, answer)}");
        else if (!quiet)
            FileLog.Write($"companions: {who}: looks as you do now, through Glamourer");

        return LookCodes.Glamourer(answer);
    }

    private static string Meaning(int code) => ExactLookWords.Meaning(code);

    /// <summary> For the log, after a refusal for a lock: what Glamourer itself says about the lock. </summary>
    private string LockNote(int objectIndex, int code)
    {
        if (code != 6)
            return string.Empty;

        var note = string.Empty;
        Try("asking Glamourer about the lock", () =>
        {
            var (answer, locked, opens) = Gate<int, uint, (int, bool, bool)>("Glamourer.CanUnlock").InvokeFunc(objectIndex, 0u);
            note = $"; asked about the lock, Glamourer says (answer {answer}): locked {(locked ? "yes" : "no")}, opens for Entwine {(opens ? "yes" : "no")}";
        });
        return note;
    }

    /// <summary> A companion's Customize+ profile, once it is drawn. </summary>
    public LookResult Shape(CompanionConfig companion, int objectIndex, int userIndex, ref Guid? temporary, bool fresh = true)
    {
        var who = companion.Name;
        if (!fresh && temporary is { } kept && companion.Profile == CompanionProfile.Chosen && copiedFrom.TryGetValue(kept, out var from)
            && CustomizeCopy.Keeps(fresh, companion.Profile, companion.ProfileId, from, ProfileText(who, companion.ProfileId), StillOn(who, objectIndex, kept)))
        {
            FileLog.Write($"companions: {who}: keeps its Customize+ profile \"{companion.ProfileName}\", which is still on it after it was drawn anew, unchanged");
            return LookResult.Fine;
        }

        if (temporary is { } before)
        {
            DropProfile(who, before);
            temporary = null;
        }

        if (companion.Profile == CompanionProfile.Leave)
            return LookResult.Fine;

        Guid? made = null;
        var result = LookResult.NoPlugin;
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
                    result = LookResult.Fine;
                    return;
                }

                (profile, name) = (mine, "the one on your character");
            }

            var (read, data) = Gate<Guid, (int, string?)>("CustomizePlus.Profile.GetByUniqueId").InvokeFunc(profile);
            if (read != 0 || string.IsNullOrEmpty(data))
            {
                FileLog.Write($"companions: {who}: Customize+ could not hand out the profile \"{name}\" (it answered {read})");
                result = read == 0 ? new LookResult(LookOutcome.Failed, "Customize+ handed out an empty profile.") : LookCodes.Customize(read);
                if (result.Outcome == LookOutcome.NotReady)
                    result = new LookResult(LookOutcome.Failed, result.Problem);
                return;
            }

            var (code, temporaryId) = Gate<ushort, string, (int, Guid?)>("CustomizePlus.Profile.SetTemporaryProfileOnCharacter").InvokeFunc((ushort)objectIndex, data);
            made = code == 0 ? temporaryId : null;
            if (made is { } copy)
                copiedFrom[copy] = (profile, data);
            result = LookCodes.Customize(code);
            FileLog.Write(code == 0
                ? $"companions: {who}: Customize+ profile \"{name}\""
                : $"companions: {who}: Customize+ did not put the profile \"{name}\" on it (it answered {code})");
        });
        temporary = made;
        return result;
    }

    private readonly Dictionary<Guid, (Guid Profile, string Text)> copiedFrom = new();

    /// <summary> The profile's text as Customize+ hands it out now; null when it cannot. </summary>
    private string? ProfileText(string who, Guid profile)
    {
        string? text = null;
        Try($"reading the Customize+ profile picked for {who}", () =>
        {
            var (read, data) = Gate<Guid, (int, string?)>("CustomizePlus.Profile.GetByUniqueId").InvokeFunc(profile);
            text = read == 0 && !string.IsNullOrEmpty(data) ? data : null;
        });
        return text;
    }

    /// <summary> Customize+ has this temporary profile on the companion right now. </summary>
    private bool StillOn(string who, int objectIndex, Guid profile)
    {
        var on = false;
        Try($"asking Customize+ which profile {who} has", () =>
        {
            var (found, active) = Gate<ushort, (int, Guid?)>("CustomizePlus.Profile.GetActiveProfileIdOnCharacter").InvokeFunc((ushort)objectIndex);
            on = found == 0 && active == profile;
        });
        return on;
    }

    private readonly Dictionary<string, Guid> lent = new(StringComparer.Ordinal);

    /// <summary> For a pair's companion that is a copy of its owner: the mods its owner's character has on the user's screen. </summary>
    public Lend LendCollection(string who, string owner, int objectIndex, int ownerIndex, Guid lentBefore)
    {
        var result = new Lend(false, false, Guid.Empty, MirrorLend.Missing(who, owner), Why: MirrorLend.MissingWhy);
        Try($"giving {who} the mods of {owner}'s character", () =>
        {
            result = MirrorLend.Decide(who, owner, objectIndex, ownerIndex, lentBefore != Guid.Empty || lent.ContainsKey(who), CollectionFor, Assign);
            if (result.Done)
                lent[who] = result.Collection;
        });

        return result;
    }

    /// <summary> The collection Penumbra names for a pair's character right now; null when Penumbra could not be asked. </summary>
    public (bool Valid, bool Individual, Guid Id, string Name)? OwnerCollection(int ownerIndex)
    {
        (bool, bool, Guid, string)? answer = null;
        Try("asking Penumbra which collection a pair's character has", () =>
        {
            var (valid, individual, (id, name)) = MirrorLend.Of(ownerIndex, CollectionFor, out _);
            answer = (valid, individual, id, name);
        });
        return answer;
    }

    private (bool Valid, bool Individual, (Guid Id, string Name) Collection) CollectionFor(int objectIndex)
        => Ask("Penumbra.GetCollectionForObject.V5", () => Gate<int, (bool, bool, (Guid, string))>("Penumbra.GetCollectionForObject.V5").InvokeFunc(objectIndex), objectIndex);

    private int Assign(Guid collection, int objectIndex, bool force)
        => Ask("Penumbra.AssignTemporaryCollection.V5", () => Gate<Guid, int, bool, int>("Penumbra.AssignTemporaryCollection.V5").InvokeFunc(collection, objectIndex, force), collection, objectIndex, force);

    /// <summary> One of the user's own companions' exact look as Glamourer has it. </summary>
    public (string? State, string Why) ReadState(string who, int objectIndex)
    {
        string? state = null;
        var why = "Glamourer was not there to ask";
        Try($"reading {who}'s exact look from Glamourer", () =>
        {
            var (code, text) = Ask("Glamourer.GetStateBase64", () => Gate<int, uint, (int, string?)>("Glamourer.GetStateBase64").InvokeFunc(objectIndex, 0u), objectIndex, 0u);
            if (code == 0 && !string.IsNullOrEmpty(text))
                state = text;
            else
                why = ExactLookWords.NotRead(code);
        });

        return (state, why);
    }

    /// <summary> A pair's companion gets its owner's exact look for it, as Glamourer has it on its owner's screen. </summary>
    public (bool Done, string Words) ApplyMirrorState(string who, string owner, int objectIndex, string state)
    {
        var done = false;
        var words = ExactLookWords.Missing(who);
        Try($"putting {owner}'s exact look on {who} with Glamourer", () =>
        {
            var code = Ask("Glamourer.ApplyState", () => Gate<object, int, uint, ulong, int>("Glamourer.ApplyState").InvokeFunc(state, objectIndex, 0u, StateFlags), state, objectIndex, 0u, StateFlags);
            done = code == 0;
            words = ExactLookWords.After(who, owner, code, LockNote(objectIndex, code));
        });

        return (done, words);
    }

    /// <summary> For the offline preview, which has no Penumbra or Glamourer: answers in their place, by the name of the call and what it was given. </summary>
    internal Func<string, object?[], object?>? PretendIpc = null;

    private T Ask<T>(string name, Func<T> real, params object?[] args)
    {
        if (PretendIpc == null)
            return real();

        return PretendIpc(name, args) is T answer ? answer : throw new InvalidOperationException($"{name} is not there");
    }

    /// <summary> For a pair's companion that is a copy of its owner: the Customize+ profile on its owner's character here, put on it as a temporary profile. </summary>
    public string MirrorProfile(string who, string owner, int objectIndex, int ownerIndex, ref Guid? temporary)
    {
        if (temporary is { } before)
        {
            DropProfile(who, before);
            temporary = null;
        }

        var said = $"Customize+ was not there to ask, so {who} has no body profile";
        Guid? made = null;
        Try($"giving {who} the body profile of {owner}'s character", () =>
        {
            var (found, active) = Gate<ushort, (int, Guid?)>("CustomizePlus.Profile.GetActiveProfileIdOnCharacter").InvokeFunc((ushort)ownerIndex);
            if (found != 0 || active is not { } profile)
            {
                said = $"{owner}'s character has no Customize+ profile here, so {who} has none either";
                return;
            }

            var (read, data) = Gate<Guid, (int, string?)>("CustomizePlus.Profile.GetByUniqueId").InvokeFunc(profile);
            if (read != 0 || string.IsNullOrEmpty(data))
            {
                said = $"Customize+ does not hand out the body profile on {owner}'s character (it answered {read}; it never hands out one a sync plugin put there), so {who} has none";
                return;
            }

            var (code, id) = Gate<ushort, string, (int, Guid?)>("CustomizePlus.Profile.SetTemporaryProfileOnCharacter").InvokeFunc((ushort)objectIndex, data);
            made = code == 0 ? id : null;
            said = code == 0 ? $"{who} has the body profile of {owner}'s character, through Customize+" : $"Customize+ did not take the body profile of {owner}'s character for it (it answered {code})";
        });

        temporary = made;
        return said;
    }

    /// <summary> What Glamourer remembers of a look it was given under a companion's name is put back to the game's own. </summary>
    public void Revert(string who)
    {
        Try($"putting back what Glamourer remembers of {who}", () =>
        {
            var code = Gate<string, uint, ulong, int>("Glamourer.RevertStateName").InvokeFunc(who, 0u, StateFlags);
            FileLog.Write($"companions: {who}: Glamourer forgets the look it was given (it answered {code}: {Meaning(code)})");
        });
    }

    /// <summary> A temporary Customize+ profile made for a companion goes. </summary>
    public void DropProfile(string who, Guid profile)
    {
        copiedFrom.Remove(profile);
        Try($"taking {who}'s temporary Customize+ profile away", () =>
        {
            var code = Gate<Guid, int>("CustomizePlus.Profile.DeleteTemporaryProfileByUniqueId").InvokeFunc(profile);
            FileLog.Write($"companions: {who}: its temporary Customize+ profile is gone (Customize+ answered {code})");
        });
    }

    private static Dalamud.Plugin.Ipc.ICallGateSubscriber<TRet> Gate<TRet>(string name) => Plugin.PluginInterface.GetIpcSubscriber<TRet>(name);

    private static Dalamud.Plugin.Ipc.ICallGateSubscriber<T1, TRet> Gate<T1, TRet>(string name) => Plugin.PluginInterface.GetIpcSubscriber<T1, TRet>(name);

    private static Dalamud.Plugin.Ipc.ICallGateSubscriber<T1, T2, TRet> Gate<T1, T2, TRet>(string name) => Plugin.PluginInterface.GetIpcSubscriber<T1, T2, TRet>(name);

    private static Dalamud.Plugin.Ipc.ICallGateSubscriber<T1, T2, T3, TRet> Gate<T1, T2, T3, TRet>(string name)
        => Plugin.PluginInterface.GetIpcSubscriber<T1, T2, T3, TRet>(name);

    private static Dalamud.Plugin.Ipc.ICallGateSubscriber<T1, T2, T3, T4, TRet> Gate<T1, T2, T3, T4, TRet>(string name)
        => Plugin.PluginInterface.GetIpcSubscriber<T1, T2, T3, T4, TRet>(name);

    /// <summary> Does one thing with another plugin. </summary>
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
