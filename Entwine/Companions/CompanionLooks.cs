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
///             Glamourer.RevertState                  (int objectIndex, uint key, ulong flags) -> int
///             Glamourer.RevertStateName              (string name, uint key, ulong flags) -> int
///             Glamourer.CanUnlock                    (int objectIndex, uint key) -> (int, bool isLocked, bool canUnlock)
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
    // look and a revert cover what is worn and the body. Entwine never locks anything, and its key is always 0: a
    // look that is refused as locked (answer 6) is locked by somebody else, most often by Glamourer itself while it
    // waits for the body to be drawn again (see CompanionService.WatchBody for why that wait can last for good).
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
            // The version is only for the log, which hears it once: it is not asked for again every few seconds.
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

    /// <summary>
    /// The collection a companion's mods come from, set before it is drawn so that it is drawn with it. True when
    /// Penumbra was told something that a companion already drawn needs to be drawn again for.
    /// </summary>
    /// <param name="result"> What became of it: fine, or why the companion does not have its collection, for its row. </param>
    public bool AssignCollection(CompanionConfig companion, int objectIndex, int userIndex, out bool settingsChanged, out LookResult result)
    {
        settingsChanged = false;
        result = LookResult.Fine;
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

                    // 0 is done, 1 is "it had that one already".
                    if (code is 0 or 1)
                    {
                        changed = code == 0;
                        FileLog.Write($"companions: {who}: Penumbra collection \"{name}\"{(code == 1 ? " (as before)" : old is { } was ? $" (was \"{was.Item2}\")" : string.Empty)}");

                        // And asked back, to be sure: what Penumbra now names for it is the one that was wanted.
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

    private static (int Code, (Guid, string)? Old) SetCollection(int objectIndex, Guid? collection, bool allowCreate)
        => Gate<int, Guid?, bool, bool, (int, (Guid, string)?)>("Penumbra.SetCollectionForObject.V5").InvokeFunc(objectIndex, collection, allowCreate, true);

    /// <summary>
    /// What a companion wears and how its body is made, once it is drawn. The user's own look goes on whole. A design
    /// goes over the companion's own game look, put back first, so what a look before left never shows, and nothing
    /// of the user's Glamourer look (their colours) is under it.
    /// </summary>
    /// <param name="fresh">
    /// The look is put on from scratch. Otherwise it is put on again after a redraw: then a design goes on by itself,
    /// without the user's look under it first, so that nothing changes where the look is still on. (Going to the
    /// user's look and back to the design would have Glamourer ask for a redraw each time, round and round.)
    /// </param>
    /// <param name="applied"> Glamourer took something, which is put back when the companion goes. </param>
    /// <returns> What Glamourer answered, in words for the companion's row when it is not fine. </returns>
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
                    // Over the companion's own game look, so that every design starts from the same body and clothes,
                    // whatever was on before; never over the user's Glamourer look, whose colours a design that does
                    // not set its own would keep. When that is refused the design is too, and says why.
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

    /// <summary> For the log, after a refusal for a lock: what Glamourer itself says about the lock. Empty when it cannot be asked. </summary>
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

    /// <summary>
    /// A companion's Customize+ profile, once it is drawn. <paramref name="temporary"/> is the temporary profile
    /// Customize+ holds for it from before, which goes first, and the one it made now, if it made one.
    /// </summary>
    /// <param name="fresh">
    /// The profile is put on from scratch. Otherwise it is put on again after the companion was drawn anew: the copy
    /// of a profile of the user's picking that Customize+ still has on it then stays, as long as the profile itself
    /// is still word for word what the copy was made from (see <see cref="CustomizeCopy.Keeps"/>). A profile the user changed
    /// meanwhile is copied anew: a redraw is when such a change shows.
    /// </param>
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
                    // No profile on the user is no fault: the companion then has none either.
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

    // What each temporary profile Entwine made was copied from: the profile, and its text then.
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

    /// <summary> Customize+ has this temporary profile on the companion right now. False when it cannot be asked. </summary>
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

    // ---- a pair's companion that is a copy of them ----

    // What Entwine lent each pair's companion, by its name, for as long as Entwine runs: Penumbra keeps a lent
    // collection for the name until the collection itself goes (it has no way to take back one assignment), so a
    // companion shown again under that name finds Entwine's own earlier lend there, which may be replaced.
    private readonly Dictionary<string, Guid> lent = new(StringComparer.Ordinal);

    /// <summary>
    /// For a pair's companion that is a copy of its owner: the mods its owner's character has on the user's screen.
    /// A sync plugin gives that character a temporary Penumbra collection of its own, which Penumbra names as the one
    /// that applies to the character; any plugin may assign a temporary collection to another character it knows the
    /// collection of, so the companion gets the very same one (see <see cref="MirrorLend"/> for how Penumbra goes about
    /// it, and what each of its answers means). Only a temporary collection is lent like this, never forced over one of
    /// the user's own, and a forced one only replaces Entwine's own earlier lend. Call before the companion is drawn, so
    /// it is drawn with them.
    /// </summary>
    /// <param name="lentBefore"> What Entwine lent this companion before, or empty. </param>
    /// <code>
    /// Penumbra    Penumbra.GetCollectionForObject.V5     (int objectIndex) -> (bool, bool, (Guid, string))
    ///             Penumbra.AssignTemporaryCollection.V5  (Guid collection, int objectIndex, bool force) -> int
    /// </code>
    public Lend LendCollection(string who, string owner, int objectIndex, int ownerIndex, Guid lentBefore)
    {
        var result = new Lend(false, false, Guid.Empty, MirrorLend.Missing(who, owner));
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
            var (valid, individual, (id, name)) = CollectionFor(ownerIndex);
            answer = (valid, individual, id, name);
        });
        return answer;
    }

    private (bool Valid, bool Individual, (Guid Id, string Name) Collection) CollectionFor(int objectIndex)
        => Ask("Penumbra.GetCollectionForObject.V5", () => Gate<int, (bool, bool, (Guid, string))>("Penumbra.GetCollectionForObject.V5").InvokeFunc(objectIndex), objectIndex);

    private int Assign(Guid collection, int objectIndex, bool force)
        => Ask("Penumbra.AssignTemporaryCollection.V5", () => Gate<Guid, int, bool, int>("Penumbra.AssignTemporaryCollection.V5").InvokeFunc(collection, objectIndex, force), collection, objectIndex, force);

    // ---- the exact look, as Glamourer has it ----

    /// <summary>
    /// One of the user's own companions' exact look as Glamourer has it: Glamourer's own text for its state, which its
    /// pairs put on their copy of it whole, advanced colours and dyes included. Null, with the reason, when Glamourer
    /// gives none.
    /// </summary>
    /// <code>
    /// Glamourer   Glamourer.GetStateBase64               (int objectIndex, uint key) -> (int, string?)
    /// </code>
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

    /// <summary>
    /// A pair's companion gets its owner's exact look for it, as Glamourer has it on its owner's screen: what it wears
    /// and how its body is made, advanced colours and dyes included, put on whole, the way a companion that copies the
    /// user gets the user's. Like any look Entwine gives, under no lock and with key 0 (see the flags above), and
    /// Glamourer forgets it when the companion goes. Returns whether Glamourer took it, and what happened in words.
    /// </summary>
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

    /// <summary>
    /// For the offline preview, which has no Penumbra or Glamourer: answers in their place, by the name of the call and
    /// what it was given. A call it has no answer for (null) counts as the plugin not being there.
    /// </summary>
    internal Func<string, object?[], object?>? PretendIpc = null;

    private T Ask<T>(string name, Func<T> real, params object?[] args)
    {
        if (PretendIpc == null)
            return real();

        return PretendIpc(name, args) is T answer ? answer : throw new InvalidOperationException($"{name} is not there");
    }

    /// <summary>
    /// For a pair's companion that is a copy of its owner: the Customize+ profile on its owner's character here, put on
    /// it as a temporary profile. Customize+ hands out only profiles of the user's own, not the temporary ones a sync
    /// plugin gives other characters, so with a sync plugin this nearly always finds none to copy; that is said.
    /// </summary>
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
