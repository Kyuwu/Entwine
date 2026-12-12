using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;
using Entwine.Bones;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Entwine.Companions;

/// <summary> Everything about a pair's companion that is shown on the user's screen. </summary>
internal sealed class PairMirror
{
    public required string Key;
    public required string Owner;
    public required string OwnerName;
    public required string Original;
    public int OwnerIndex;
    public ulong OwnerId;

    /// <summary> What its owner's plugin says about it, as of the last word. </summary>
    public SharedCompanion State = new();

    /// <summary> A copy of its owner, who a sync plugin syncs the user with: it has the mods that sync plugin gives its owner here. </summary>
    public bool Modded;

    /// <summary> The setup it takes part in the scene with; empty for none. </summary>
    public string Scene = string.Empty;

    /// <summary> The look it was given here, by the game's own numbers; null for the plain copy of its owner it started as. </summary>
    public GameLook? Worn;

    /// <summary> The number of the last emote that is over by itself that it played, or was there before it came. </summary>
    public byte KnownOnce;

    /// <summary> The game kept taking it away here: it is not asked for again until the user changes zone. </summary>
    public bool HeldBack;

    public long DrawnAt;
    public bool ProfileTried;
    public long SceneCheckAt;
    public bool SceneSaid;

    // Its owner's mods: the collection lent it (empty for none), whether lending is worth trying again, how often it
    // was, and when the collection its owner has here is looked at again (a sync plugin may give them a new one).
    public Guid Lent;
    public bool LendAgain;
    public int LendTries;
    public long LendCheckAt;

    // Its owner's exact look through Glamourer: the one it wears (by fingerprint, 0 for none), the one that could not
    // be put on, and when to look again.
    public ulong StateWorn;
    public ulong StateFailed;
    public long StateCheckAt;

    // The last time its owner's character was drawn anew here that it followed (see MirrorLead.BodyNewAt).
    public long OwnerDrawnAt;
}

/// <summary> A pair's companion as the window shows it: its row, and when it is out, what it does. </summary>
internal readonly record struct PairCompanionView(MirrorRow Row, string Shown, bool Out, bool Drawn, CompanionMode Mode, bool Seated, bool StandingIn);

/// <summary>
/// The companions of the user's pairs, and what the user's own companions tell them. Two halves.
///
/// The user's own: what their pairs near them are told about their companions that are out, through Entwine's own
/// pairing (see <see cref="SharedCode"/>): their names, their looks by the game's own numbers, whether they follow or
/// where they stay, the emote picked for them and what they play. Read here on the game's main thread.
///
/// The pairs': each of their companions that their plugin says is out, while its owner's character is in sight, is
/// made here like the user's own (a character in one of the game's client-only slots) and then does on this screen
/// what it does on its owner's, by the same steering and the same emotes, with its owner's character here as the one
/// it follows: only what changes travels, never where it is from moment to moment. Its look is its own, by the game's
/// numbers (its plain game look, without mods); one that is a copy of its owner, whom a sync plugin syncs the user
/// with, also gets the mods that sync plugin gives its owner here. It takes part in the scene with its owner's own
/// places and what may be done there. It goes when its owner says so, when its owner goes out of sight, for GPose
/// and cutscenes and on a zone change, and comes back when its owner's word says it is still out. Only ever the
/// companion is made, moved or written to: never anybody's real character, and nothing goes to the game's server.
/// </summary>
internal sealed unsafe partial class CompanionService
{
    // The plan, and when it is made again: when the pairs in sight or what they say changed, every second for what
    // grows stale by itself, and at once after the user changed a switch or hid one.
    private int mirrorVersion = -1;
    private long mirrorPlanAt;
    private bool mirrorReplan;
    private readonly List<MirrorWish> mirrorWishes = new();
    private List<MirrorRow> mirrorRows = new();

    // What the user hid, the names the shown ones go by, and the ones the game kept taking away here.
    private readonly HashSet<string> hiddenMirrors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> mirrorNames = new(StringComparer.Ordinal);
    private readonly HashSet<string> heldBack = new(StringComparer.Ordinal);

    // One that could not be made is tried again a few seconds later, not every frame.
    private readonly Dictionary<string, long> retryAt = new(StringComparer.Ordinal);

    // What was told to the log, so each thing is told once, when it changes.
    private readonly Dictionary<string, string> mirrorSaid = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> heardSaid = new(StringComparer.Ordinal);
    private string sharedSaid = string.Empty;

    // The owners' characters here, looked up once a frame, each with the way they head.
    private sealed class MirrorLead
    {
        public readonly Heading Heading = new();
        public long Frame = -1;
        public bool There;
        public Vector3 Position;
        public float Facing;
        public nint Address;

        // What the owner's character plays here, a held pose kept through the moments the game does not show it.
        public readonly LoopHold Hold = new();
        public EmoteSeen Seen;

        // Its body as drawn here, and when it was last drawn anew: a sync plugin draws it anew when it gives it new
        // mods, which a companion wearing those mods shows only once it is drawn anew too.
        public nint Body;
        public long BodyNewAt;
    }

    private readonly Dictionary<string, MirrorLead> leads = new(StringComparer.Ordinal);
    private readonly List<Summoned> mirrorScratch = new();
    private long frame;

    // The setup each owner's companions take part in the scene with, worked out once for each code that came.
    private readonly Dictionary<string, string> scenes = new(StringComparer.Ordinal);

    /// <summary> For the offline preview, which has no game: the pairs' companions are not made, only noted as out. </summary>
    internal bool PretendWorld = false;

    private readonly Dictionary<string, MirrorWish> pretendOut = new(StringComparer.Ordinal);

    /// <summary> For the offline preview: the user's own companions that are out, as their pairs are told. </summary>
    internal Func<IReadOnlyList<SharedCompanion>>? PretendShared = null;

    // ---- the user's own, as their pairs are told ----

    /// <summary>
    /// The user's own companions that are out, as their pairs near them are told; empty for none. One whose look has
    /// not been read yet waits a moment, so that pairs do not first see a plain copy. Called by pairing, on the game's
    /// main thread, a few times a second, and only while the user lets their pairs see their companions.
    /// </summary>
    internal string SharedCode()
    {
        var list = new List<SharedCompanion>();
        var tick = Environment.TickCount64;
        if (PretendShared != null)
        {
            list.AddRange(PretendShared());
        }
        else
        {
            foreach (var companion in summoned)
            {
                if (companion.Pair != null || !companion.Drawn || (companion.SharedLook == null && tick - companion.DrawnAt < 6000))
                    continue;

                list.Add(SharedOf(companion));
            }
        }

        var summary = list.Count == 0 ? string.Empty : string.Join(", ", list.ConvertAll(Summary));
        if (summary != sharedSaid)
        {
            sharedSaid = summary;
            FileLog.Write(list.Count == 0
                ? "companions: your pairs near you are told that none of your companions is out"
                : $"companions: what your pairs near you are told from now: {summary}");
        }

        return CompanionShare.Encode(list, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    /// <summary> One of the user's own companions as their pairs are told. </summary>
    private static SharedCompanion SharedOf(Summoned companion)
    {
        var config = companion.Config;
        var steer = companion.Steer;

        // Where it stays: told to stay, or sitting or lying where it is. Standing in the user, or on its way back
        // after that, where it stood before.
        var anchored = companion.Mode == CompanionMode.Staying || companion.Loop is { Holds: true };
        var back = companion.StandIn.Active || companion.Returning;
        var loop = companion.LoopPicked && companion.Loop is { } playing ? playing.Id : companion.WaitingPicked && companion.Waiting is { } waiting ? waiting.Id : 0u;

        // Following, where it came to rest last: on its pairs' screens it stands exactly there while the user stands.
        var rest = !anchored && companion.Rest.Known;

        // Its exact look, in the look box it has, when Glamourer gave one that fits.
        var exact = companion.SharedState != null && companion.LookSlot is >= 0 and < CompanionShare.LookSlots;
        return new SharedCompanion
        {
            Name = companion.Name,
            CopyOfOwner = config.Look == CompanionLook.Me,
            Look = companion.SharedLook,
            Mode = companion.Mode switch { CompanionMode.Staying => SharedMode.Staying, CompanionMode.Coming => SharedMode.Coming, _ => SharedMode.Following },
            Spot = (byte)Math.Clamp(companion.Spot, 0, FollowSpots.Count - 1),
            Anchored = anchored,
            At = anchored ? (back ? companion.StoodAt : steer.Position) : Vector3.Zero,
            Facing = anchored ? steer.Facing : 0f,
            Mirrors = config.Mirrors,
            StandsIn = config.StandsInMe,
            Emote = config.Emote,
            Loop = loop,
            Once = companion.OnceId,
            OnceSerial = companion.OnceSerial,
            Rest = rest,
            RestAt = rest ? companion.Rest.At : Vector3.Zero,
            RestFacing = rest ? companion.Rest.Facing : 0f,
            RestOwnerAt = rest ? companion.Rest.OwnerAt : Vector3.Zero,
            LookHash = exact ? companion.SharedStateHash : 0,
            LookSlot = exact ? (byte)companion.LookSlot : (byte)0,
            LookLength = exact ? (ushort)companion.SharedState!.Length : (ushort)0,
            Reacts = config.Reacts,
        };
    }

    /// <summary> For the offline preview: the user's own companions' exact looks by look box, as their pairs are sent them. </summary>
    internal Func<IReadOnlyList<string>>? PretendLooks = null;

    /// <summary>
    /// The user's own companions' exact looks as Glamourer has them, by look box, each as it goes into its box; empty
    /// for none. Called by pairing, on the game's main thread, only while the user lets their pairs see their companions.
    /// </summary>
    internal IReadOnlyList<string> SharedLooks()
    {
        if (PretendLooks != null)
            return PretendLooks();

        var looks = new string[CompanionShare.LookSlots];
        Array.Fill(looks, string.Empty);
        foreach (var companion in summoned)
        {
            if (companion.Pair == null && companion.Drawn && companion.SharedState is { } state && companion.LookSlot is >= 0 and < CompanionShare.LookSlots)
                looks[companion.LookSlot] = Entwine.Pairing.LookBox.ToBox(state);
        }

        return looks;
    }

    /// <summary>
    /// Now and then, for a companion Glamourer dressed: its exact look as Glamourer has it, to go to its pairs in a look
    /// box of its own (the plain look by the game's numbers knows nothing of advanced colours and dyes). Read only while
    /// the user lets their pairs see their companions; one that does not fit a box stays home, and its pairs see the
    /// plain look. Told to the log when that changes.
    /// </summary>
    private void ShareState(Summoned companion)
    {
        if (!Config.ShowCompanionsToPairs || !Config.PairingEnabled || !companion.GlamourerApplied)
        {
            (companion.SharedState, companion.SharedStateHash) = (null, 0);
            return;
        }

        var (state, why) = Looks.ReadState(companion.Name, companion.ObjectIndex);
        if (state == null)
        {
            (companion.SharedState, companion.SharedStateHash) = (null, 0);
            SayState(companion, $"companions: {companion.Name}: exact look not sent ({why}); your pairs see its plain look");
            return;
        }

        if (!Entwine.Pairing.LookBox.Fits(state))
        {
            (companion.SharedState, companion.SharedStateHash) = (null, 0);
            SayState(companion, $"companions: {companion.Name}: exact look too big to send ({state.Length} characters, at most {Entwine.Pairing.LookBox.MostText}); your pairs see its plain look");
            return;
        }

        var hash = Entwine.Pairing.LookBox.Hash(state);
        if (hash == companion.SharedStateHash)
        {
            companion.PendingStateHash = 0;
            return;
        }

        // A look that changed goes out once it reads the same twice in a row, a read apart: Glamourer's text for a
        // companion that plays an emote goes back and forth between two (seen: 2340 and 2344 characters, every two
        // seconds), and its pairs would put it on anew every time.
        if (companion.SharedStateHash != 0 && hash != companion.PendingStateHash)
        {
            companion.PendingStateHash = hash;
            return;
        }

        companion.PendingStateHash = 0;

        if (companion.LookSlot < 0)
        {
            // The first look box no other companion of the user's has.
            var slot = 0;
            while (slot < CompanionShare.LookSlots - 1 && summoned.Exists(other => other.Pair == null && !ReferenceEquals(other, companion) && other.LookSlot == slot))
                slot++;
            companion.LookSlot = slot;
        }

        var again = companion.SharedStateHash != 0;
        (companion.SharedState, companion.SharedStateHash) = (state, hash);
        FileLog.Write($"companions: {companion.Name}: exact look sent to your pairs{(again ? " again (changed)" : string.Empty)}, {state.Length} characters");
        companion.StateSaid = string.Empty;
    }

    private static void SayState(Summoned companion, string line)
    {
        if (companion.StateSaid == line)
            return;

        companion.StateSaid = line;
        FileLog.Write(line);
    }

    private string Summary(SharedCompanion companion)
    {
        var doing = companion.Loop != 0 && Emotes.TryGet(companion.Loop, out var loop) ? $"playing {loop.Name}"
            : companion.Mode switch { SharedMode.Staying => "staying", SharedMode.Coming => "coming", _ => companion.Anchored ? "resting" : "following" };
        return $"{companion.Name} ({doing}{(companion.CopyOfOwner ? ", a copy of you" : string.Empty)}{(companion.Look == null ? ", its look not read yet" : string.Empty)})";
    }

    /// <summary> Now and then, its look as the game draws it, once whatever puts its look on is done: what its pairs are told it wears. </summary>
    private void ReadShared(Summoned companion, Character* chara, long tick)
    {
        if (tick < companion.LookReadAt)
            return;

        if (companion.Redrawing || companion.Dress.Busy || companion.Shape.Busy || tick - companion.DrawnAt < 1000)
        {
            companion.LookReadAt = tick + 500;
            return;
        }

        companion.LookReadAt = tick + 2000;
        if (ReadLook(chara) is { } look && !look.Same(companion.SharedLook))
            companion.SharedLook = look;

        ShareState(companion);
    }

    /// <summary>
    /// A character's look as the game draws it: its body and gear from its drawn body, which is where Glamourer puts
    /// a look, and its weapons and glasses as the game keeps them. A hidden hat is no hat, hidden weapons none. Null
    /// while it has no body drawn that is a person's.
    /// </summary>
    private static GameLook? ReadLook(Character* chara)
    {
        var draw = chara->GameObject.DrawObject;
        if (draw == null || draw->GetObjectType() != ObjectType.CharacterBase)
            return null;

        var body = (CharacterBase*)draw;
        if (body->GetModelType() != CharacterBase.ModelType.Human)
            return null;

        var human = (Human*)body;
        var look = new GameLook();
        human->Customize.Data.CopyTo(look.Customize);
        var gear = &human->Head;
        for (var i = 0; i < GameLook.GearSlots; i++)
            look.Gear[i] = gear[i].Value & 0xFF_FFFF_FFFFUL;

        ref var data = ref chara->DrawData;
        if (data.IsHatHidden)
            look.Gear[0] = 0;

        if (!data.IsWeaponHidden)
        {
            for (var i = 0; i < GameLook.WeaponSlots; i++)
                look.Weapons[i] = data.Weapon((DrawDataContainer.WeaponSlot)i).ModelId.Value;
        }

        var glasses = data.GlassesIds;
        for (var i = 0; i < Math.Min(GameLook.GlassesSlots, glasses.Length); i++)
            look.Glasses[i] = glasses[i];

        return look.Plausible ? look : null;
    }

    /// <summary> Puts a look on a character of the user's own making, by what the game draws it from: before it is drawn, or between taking its body away and drawing it again. </summary>
    private static void WearLook(Character* chara, GameLook look)
    {
        ref var data = ref chara->DrawData;
        look.Customize.CopyTo(data.CustomizeData.Data);
        for (var i = 0; i < GameLook.GearSlots; i++)
        {
            ref var slot = ref data.Equipment((DrawDataContainer.EquipmentSlot)i);
            var gear = look.Gear[i];
            slot.Id = (ushort)gear;
            slot.Variant = (byte)(gear >> 16);
            slot.Stain0 = (byte)(gear >> 24);
            slot.Stain1 = (byte)(gear >> 32);
        }

        for (var i = 0; i < GameLook.WeaponSlots; i++)
            data.Weapon((DrawDataContainer.WeaponSlot)i).ModelId.Value = look.Weapons[i];

        var glasses = data.GlassesIds;
        for (var i = 0; i < Math.Min(GameLook.GlassesSlots, glasses.Length); i++)
            glasses[i] = look.Glasses[i];
    }

    // ---- the pairs' ----

    /// <summary> For the offline preview's pictures: what the window is to list as the pairs' companions. </summary>
    internal List<PairCompanionView>? PretendPairs = null;

    /// <summary> The pairs' companions as the window lists them: shown, hidden by the user, or not shown and why. </summary>
    public List<PairCompanionView> PairCompanions()
    {
        if (PretendPairs != null)
            return PretendPairs;

        var views = new List<PairCompanionView>(mirrorRows.Count);
        foreach (var row in mirrorRows)
        {
            var shown = mirrorNames.TryGetValue(row.Key, out var name) ? name : row.Original;
            if (PretendWorld && pretendOut.TryGetValue(row.Key, out var pretended))
            {
                var state = pretended.State;
                views.Add(new PairCompanionView(row, pretended.Shown, true, true, MirrorMode(state), state.Anchored && state.Mode != SharedMode.Staying, false));
                continue;
            }

            var found = MirrorOf(row.Key);
            views.Add(found is { } mirror
                ? new PairCompanionView(row, mirror.Name, true, mirror.Drawn, mirror.Mode, mirror.Loop is { Holds: true }, mirror.StandIn.Active)
                : new PairCompanionView(row, shown, false, false, CompanionMode.Following, false, false));
        }

        return views;
    }

    /// <summary> Whose companion a character in the scene is, by its name here: the owner's name, or empty for none of the pairs'. </summary>
    public string OwnerOfMirror(string name)
    {
        foreach (var companion in summoned)
        {
            if (companion.Pair is { } pair && string.Equals(companion.Name, name, StringComparison.Ordinal))
                return pair.OwnerName;
        }

        return string.Empty;
    }

    /// <summary> How many of the pairs' companions are out right now. </summary>
    public int PairCompanionsOut
    {
        get
        {
            if (PretendWorld)
                return pretendOut.Count;

            var count = 0;
            foreach (var companion in summoned)
            {
                if (companion.Pair != null)
                    count++;
            }

            return count;
        }
    }

    /// <summary> Hides a pair's companion, or shows one the user hid, from the next frame. Hidden stays hidden until Entwine is loaded anew. </summary>
    public void AskHideMirror(string key, bool hide) => Ask(() =>
    {
        if (hide ? hiddenMirrors.Add(key) : hiddenMirrors.Remove(key))
            mirrorReplan = true;
    });

    /// <summary> After a switch about the pairs' companions was flipped: the plan is made again at once. </summary>
    public void AskReplan() => Ask(() => mirrorReplan = true);

    private Summoned? MirrorOf(string key)
    {
        foreach (var companion in summoned)
        {
            if (companion.Pair is { } pair && pair.Key == key)
                return companion;
        }

        return null;
    }

    private static CompanionMode MirrorMode(SharedCompanion state) => state.Mode == SharedMode.Staying ? CompanionMode.Staying : CompanionMode.Following;

    /// <summary>
    /// Every frame: makes the plan when it is due, takes away the pairs' companions that are not to be here any more,
    /// tells the ones that are what their owners say now, and makes the ones still missing once the user stands drawn
    /// in the world (not in GPose, not in a cutscene, not between areas).
    /// </summary>
    private void Mirrors(bool canSummon, long tick)
    {
        var pairing = plugin.Pairing;
        var version = pairing?.OwnersVersion ?? 0;
        var planned = version != mirrorVersion || tick >= mirrorPlanAt || mirrorReplan;
        if (planned)
        {
            mirrorVersion = version;
            mirrorPlanAt = tick + 1000;
            mirrorReplan = false;
            Plan(pairing?.Owners ?? []);
        }

        if (mirrorWishes.Count == 0 && PairCompanionsOut == 0)
            return;

        // Between two plans only the ones still missing are made, once that may be.
        if (!planned)
        {
            if (PretendWorld)
            {
                foreach (var wish in mirrorWishes)
                {
                    if (pretendOut.ContainsKey(wish.Key))
                        PretendLook(wish);
                }

                return;
            }

            if (!canSummon || inGPose || inCutscene)
                return;

            foreach (var wish in mirrorWishes)
            {
                if (MirrorOf(wish.Key) == null && !heldBack.Contains(wish.Key))
                    TrySummon(wish, tick);
            }

            return;
        }

        // Gone from the plan, or to go by another name here: taken away, with the reason the plan gives, or the plain one.
        mirrorScratch.Clear();
        foreach (var companion in summoned)
        {
            if (companion.Pair is { } pair && (Wished(pair.Key) is not { } wish || wish.Shown != companion.Name))
                mirrorScratch.Add(companion);
        }

        foreach (var companion in mirrorScratch)
            Remove(companion, WhyGone(companion.Pair!), bringBack: false);

        if (PretendWorld)
        {
            foreach (var key in new List<string>(pretendOut.Keys))
            {
                if (Wished(key) == null)
                {
                    FileLog.Write($"companions: {pretendOut[key].Shown} ({pretendOut[key].OwnerName}'s companion) removed ({WhyGone(key, pretendOut[key].Owner)})");
                    pretendOut.Remove(key);
                    pretendLent.Remove(key);
                    pretendWorn.Remove(key);
                }
            }
        }

        foreach (var wish in mirrorWishes)
        {
            if (PretendWorld)
            {
                if (!pretendOut.ContainsKey(wish.Key))
                    FileLog.Write($"companions: {wish.OwnerName}'s companion {wish.Original} shown{(wish.Shown != wish.Original ? $" as {wish.Shown}" : string.Empty)} ({LookWords(wish)}); {Doing(wish.State)} (in the preview, without a game)");
                pretendOut[wish.Key] = wish;
                PretendLook(wish);
                continue;
            }

            if (MirrorOf(wish.Key) is { } there)
            {
                Hear(there, wish, tick);
                continue;
            }

            if (canSummon && !heldBack.Contains(wish.Key) && !inGPose && !inCutscene)
                TrySummon(wish, tick);
        }
    }

    /// <summary> Makes one that is missing, unless it could not be made a moment ago. </summary>
    private void TrySummon(MirrorWish wish, long tick)
    {
        if (retryAt.TryGetValue(wish.Key, out var at) && tick < at)
            return;

        if (SummonMirror(wish))
            retryAt.Remove(wish.Key);
        else
            retryAt[wish.Key] = tick + 3000;
    }

    private MirrorWish? Wished(string key)
    {
        foreach (var wish in mirrorWishes)
        {
            if (wish.Key == key)
                return wish;
        }

        return null;
    }

    /// <summary> Why a pair's companion is taken away, in words for the log. </summary>
    private string WhyGone(PairMirror pair) => WhyGone(pair.Key, pair.Owner);

    private string WhyGone(string key, string owner)
    {
        foreach (var row in mirrorRows)
        {
            if (row.Key == key)
                return row.Status == MirrorStatus.Hidden ? "you hid it" : row.Status == MirrorStatus.NotShown ? $"not shown: {row.Why}" : "its name here changed";
        }

        var ownerName = plugin.Pairing?.NameOf(owner) ?? owner;
        return plugin.Pairing?.InSightNow(owner) == true ? $"{ownerName} dismissed it" : $"{ownerName} is out of sight";
    }

    /// <summary> Makes the plan anew, and tells the log what changed: what each owner says, and which are shown or not, and why. </summary>
    private void Plan(IReadOnlyList<OwnerInSight> owners)
    {
        var plan = MirrorPlan.Decide(owners, Config.ShowPairsCompanions, Config.PairsCompanionsMost, hiddenMirrors, Taken, mirrorNames,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), SceneOf);
        mirrorWishes.Clear();
        mirrorWishes.AddRange(plan.Wishes);
        mirrorRows = plan.Rows;

        // Each wanted one keeps the name it got, made or not yet: the next plan gives it the same one.
        foreach (var wish in mirrorWishes)
            mirrorNames[wish.Key] = wish.Shown;

        // What each owner's plugin says, when it changed.
        var heardNow = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (owner, said, fresh) in plan.Heard)
        {
            heardNow.Add(owner.Identity);
            var words = said.Companions.Count == 0 ? "none of their companions is out"
                : string.Join(", ", System.Linq.Enumerable.Select(said.Companions, companion => $"{companion.Name} out ({Doing(companion)}{(companion.CopyOfOwner ? ", a copy of them" : string.Empty)})"));
            if (!fresh)
                words += ", said too long ago to be believed";
            if (!heardSaid.TryGetValue(owner.Identity, out var was) || was != words)
            {
                heardSaid[owner.Identity] = words;
                FileLog.Write($"companions: {owner.Name}'s Entwine says: {words}");
            }
        }

        foreach (var (owner, name, problem) in plan.Unreadable)
        {
            heardNow.Add(owner);
            var words = $"unreadable: {problem}";
            if (!heardSaid.TryGetValue(owner, out var was) || was != words)
            {
                heardSaid[owner] = words;
                FileLog.Write($"companions: what {name}'s Entwine says about their companions cannot be read ({problem}), so none of theirs is shown");
            }
        }

        foreach (var gone in new List<string>(heardSaid.Keys))
        {
            if (!heardNow.Contains(gone))
                heardSaid.Remove(gone);
        }

        // Which are shown or not, and why, when that changed. A shown one tells the log itself as it is made.
        var rowsNow = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in plan.Rows)
        {
            rowsNow.Add(row.Key);
            var words = row.Status switch
            {
                MirrorStatus.Shown => "shown",
                MirrorStatus.Hidden => "hidden, as you asked",
                _ => $"not shown: {row.Why}",
            };

            if (mirrorSaid.TryGetValue(row.Key, out var was) && was == words)
                continue;

            mirrorSaid[row.Key] = words;
            if (row.Status != MirrorStatus.Shown)
                FileLog.Write($"companions: {row.OwnerName}'s companion {row.Original} {words}");
        }

        foreach (var gone in new List<string>(mirrorSaid.Keys))
        {
            if (!rowsNow.Contains(gone))
                mirrorSaid.Remove(gone);
        }

        // The names of those no longer wanted are forgotten; so are owners nobody follows any more.
        foreach (var key in new List<string>(mirrorNames.Keys))
        {
            if (Wished(key) == null)
                mirrorNames.Remove(key);
        }

        foreach (var owner in new List<string>(leads.Keys))
        {
            var used = false;
            foreach (var wish in mirrorWishes)
                used |= wish.Owner == owner;
            if (!used)
                leads.Remove(owner);
        }

        heldBack.RemoveWhere(key => Wished(key) == null);
        foreach (var key in new List<string>(retryAt.Keys))
        {
            if (Wished(key) == null)
                retryAt.Remove(key);
        }
    }

    /// <summary> Whether a name is taken here by anything but a pair's companion: the user's own character, a companion of theirs, anybody in sight. </summary>
    // Names the user's own Penumbra has a collection set for, as found when a pair's companion was to be lent its
    // owner's mods under one: for this session no pair's companion goes by them, so it gets a name of its own here.
    private readonly HashSet<string> claimedHere = new(StringComparer.OrdinalIgnoreCase);

    /// <summary> After a lend: a name Penumbra holds for something of the user's own is given up, and the plan made anew. </summary>
    private void GiveUpClaimed(string name, in Lend lend)
    {
        if (!lend.Claimed || !claimedHere.Add(name))
            return;

        FileLog.Write($"companions: the name {name} belongs to a collection of your own in Penumbra, so a pair's companion gets another name here");
        mirrorReplan = true;
    }

    private bool Taken(string name)
    {
        if (CompanionNames.Same(name, plugin.Deformer.LocalName) || claimedHere.Contains(name))
            return true;

        foreach (var companion in Config.Companions ?? [])
        {
            if (CompanionNames.Same(companion.Name, name))
                return true;
        }

        return plugin.Pairing?.SomeoneNamed(name) == true;
    }

    private string SceneOf(string? code)
    {
        code ??= string.Empty;
        if (scenes.TryGetValue(code, out var known))
            return known;

        if (scenes.Count > 32)
            scenes.Clear();

        return scenes[code] = MirrorSetup.From(code);
    }

    private string LookWords(MirrorWish wish)
        => (wish.Modded ? $"a copy of {wish.OwnerName}, wearing the look and mods your sync plugin gives {wish.OwnerName} here"
               : wish.State.CopyOfOwner ? $"a copy of {wish.OwnerName}, but no sync plugin of yours dresses {wish.OwnerName} here, so no mods"
               : wish.State.Look != null ? $"its plain game look as {wish.OwnerName}'s Entwine sees it: body, gear and weapons, without mods"
               : $"a plain copy of {wish.OwnerName}'s character as the game shows it here, until its own look arrives")
           + (wish.State.LookHash != 0 ? "; exact Glamourer look on its way" : string.Empty);

    private string Doing(SharedCompanion state)
    {
        var doing = state.Loop != 0 && Emotes.TryGet(state.Loop, out var loop) ? $"playing {loop.Name}"
            : state.Mode switch { SharedMode.Staying => "staying", SharedMode.Coming => "coming", _ => state.Anchored ? "resting" : "following" };
        return doing + (state.Mirrors ? ", doing what its owner does" : string.Empty) + (state.StandsIn ? ", standing in its owner for emotes" : string.Empty);
    }

    /// <summary> Makes a pair's companion here, beside its owner's character or where it stays. False when it could not be. </summary>
    private bool SummonMirror(MirrorWish wish)
    {
        var name = wish.Shown;
        var who = $"{wish.OwnerName}'s companion {wish.Original}";
        try
        {
            if (OwnerActor(wish.OwnerIndex, wish.OwnerId) is not { } owner)
                return false;

            if (PairCompanionsOut >= MirrorPlan.MostAllowed)
                return false;

            if (!bookTried)
                ReadSheets();

            var manager = ClientObjectManager.Instance();
            if (manager == null)
                return false;

            var id = manager->CreateBattleCharacter();
            if (id == NoSlot)
            {
                Say(wish.Key, $"companions: {who} could not be shown: the game had no free slot for it");
                return false;
            }

            var chara = (Character*)manager->GetObjectByIndex((ushort)id);
            if (chara == null)
                return false;

            var pair = new PairMirror
            {
                Key = wish.Key,
                Owner = wish.Owner,
                OwnerName = wish.OwnerName,
                Original = wish.Original,
                OwnerIndex = wish.OwnerIndex,
                OwnerId = wish.OwnerId,
                State = wish.State,
                Modded = wish.Modded,
                Scene = wish.Scene,
                KnownOnce = wish.State.OnceSerial,
            };

            var companion = new Summoned
            {
                Config = new CompanionConfig
                {
                    Name = name,
                    Look = CompanionLook.Leave,
                    Collection = CompanionCollection.Leave,
                    Profile = CompanionProfile.Leave,
                    Follows = wish.State.Mode != SharedMode.Staying,
                    StaysThroughZones = false,
                    Mirrors = wish.State.Mirrors,
                    Emote = wish.State.Emote,
                    LooksAtMe = CompanionGaze.Never,
                    StandsInMe = wish.State.StandsIn,
                },
                Name = name,
                Slot = (int)id,
                Made = (nint)chara,
                MadeAt = Environment.TickCount64,
                Mode = MirrorMode(wish.State),
                Spot = wish.State.Spot,
                Pair = pair,
            };

            // Its own name first, as for the user's own; from here on it is on the list, and taken away whatever fails.
            chara->GameObject.SetName(name);
            companion.Named = string.Equals(chara->GameObject.NameString, name, StringComparison.Ordinal);
            companion.ObjectIndex = chara->GameObject.ObjectIndex;
            summoned.Add(companion);

            // As the user's own are made, from its owner's character here, then its own look by the game's numbers.
            chara->CharacterSetup.CopyFromCharacter((Character*)owner.Address, CharacterSetupContainer.CopyFlags.WeaponHiding);
            chara->CharacterSetup.CopyFromCharacter(chara, CharacterSetupContainer.CopyFlags.None);
            if (companion.Named && !string.Equals(chara->GameObject.NameString, name, StringComparison.Ordinal))
            {
                chara->GameObject.SetName(name);
                companion.Named = string.Equals(chara->GameObject.NameString, name, StringComparison.Ordinal);
            }

            if (wish.State.Look is { } look)
            {
                WearLook(chara, look);
                pair.Worn = look;
            }

            // Where it is on its owner's screen: its spot by its owner, or where it stays, on the ground.
            var lead = LeadOf(pair, 0f)!;
            pair.OwnerDrawnAt = lead.BodyNewAt;
            var (spot, facing) = wish.State.Anchored ? (wish.State.At, wish.State.Facing) : (FollowSpots.Spot(lead.Position, lead.Heading.Angle, wish.State.Spot), lead.Facing);
            if (GroundUnder(spot, wish.State.Anchored ? spot.Y : lead.Position.Y, out var ground))
                spot.Y = ground;
            companion.Steer.Place(spot, facing);
            Write(companion, chara);

            // What it plays on its owner's screen, it plays here once it is drawn.
            if (wish.State.Loop != 0 && Emotes.TryGet(wish.State.Loop, out var loop) && loop.Loops)
                (companion.Waiting, companion.WaitingPicked) = (loop, true);

            // A copy of its owner, whom a sync plugin dresses here: their mods, before it is drawn.
            var mods = string.Empty;
            if (wish.Modded)
            {
                var lend = Looks.LendCollection(name, wish.OwnerName, companion.ObjectIndex, wish.OwnerIndex, Guid.Empty);
                Lent(pair, lend, Environment.TickCount64);
                GiveUpClaimed(name, lend);
                mods = $"; {lend.Words}";
            }

            FileLog.Write($"companions: {who} shown{(name != wish.Original ? $" as {name}, as its own name is taken here" : string.Empty)} in slot {id}, object #{companion.ObjectIndex} ({LookWords(wish)}){mods}; {Doing(wish.State)}");
            return true;
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine could not show a pair's companion.");
            FileLog.Write($"companions: {who} could not be shown: {e.Message}");
            if (MirrorOf(wish.Key) is { } half)
                Remove(half, "showing it failed", bringBack: false);
            return false;
        }
    }

    /// <summary> Tells the log something about a pair's companion, once until it changes. </summary>
    private void Say(string key, string line)
    {
        if (mirrorSaid.TryGetValue(key + "|say", out var was) && was == line)
            return;

        mirrorSaid[key + "|say"] = line;
        FileLog.Write(line);
    }

    /// <summary> A pair's companion that is here hears what its owner says now: how it moves, what it plays, how it looks, how it takes part. </summary>
    private void Hear(Summoned companion, MirrorWish wish, long tick)
    {
        var pair = companion.Pair!;
        var owner = wish.OwnerName;
        (pair.OwnerIndex, pair.OwnerId) = (wish.OwnerIndex, wish.OwnerId);

        // The setup it takes part with changed: it leaves the scene, and joins again with the new one.
        if (pair.Scene != wish.Scene)
        {
            pair.Scene = wish.Scene;
            pair.SceneSaid = false;
            LeaveScene(companion);
            companion.SceneRetryAt = 0;
        }

        var chara = Mine(companion);

        // A sync plugin began to dress its owner here after it came, or it became a copy of its owner: their mods now,
        // and a new body to show them.
        if (wish.Modded && !pair.Modded)
        {
            pair.Modded = true;
            var lend = Looks.LendCollection(companion.Name, owner, companion.ObjectIndex, wish.OwnerIndex, pair.Lent);
            Lent(pair, lend, tick);
            GiveUpClaimed(companion.Name, lend);
            FileLog.Write($"companions: {lend.Words}");
            if (lend.Done && chara != null && companion.Drawn)
                Redraw(companion, chara, $"it has {owner}'s mods now", tick);
        }
        else if (!wish.Modded && pair.Modded)
        {
            // No longer a copy, or no sync plugin dresses its owner any more: what was lent stays with the name until
            // the sync plugin's collection goes, so it is not looked after any more, and said.
            pair.Modded = false;
            FileLog.Write($"companions: {companion.Name} ({owner}'s) no longer follows {owner}'s mods ({(wish.State.CopyOfOwner ? "no sync plugin dresses them here now" : "not a copy any more")})");
        }

        var old = pair.State;
        var now = wish.State;
        if (now.SameAs(old))
            return;

        pair.State = now;
        var config = companion.Config;
        (config.Follows, config.Mirrors, config.Emote, config.StandsInMe) = (now.Mode != SharedMode.Staying, now.Mirrors, now.Emote, now.StandsIn);

        var mode = MirrorMode(now);
        if (mode != companion.Mode)
        {
            companion.Mode = mode;
            companion.Steer.Rouse();
            FileLog.Write($"companions: {companion.Name} ({owner}'s) {(mode == CompanionMode.Staying ? $"stays, where it stays on {owner}'s screen" : $"follows {owner} again")}");
        }
        else if (now.Anchored && (!old.Anchored || Vector3.DistanceSquared(old.At, now.At) > 0.0025f))
        {
            companion.Steer.Rouse();
        }

        // A looping emote or pose its owner had it play, or stopped.
        if (now.Loop != old.Loop)
        {
            if (now.Loop != 0 && Emotes.TryGet(now.Loop, out var loop))
            {
                if (chara != null && companion.Drawn)
                    Play(companion, chara, loop, $"{owner} had it play that", picked: true);
                else
                    (companion.Waiting, companion.WaitingPicked) = (loop, true);
            }
            else if (companion.LoopPicked || companion.WaitingPicked)
            {
                if (chara != null)
                    StopLoop(companion, chara, $"{owner} stopped it");
                (companion.Waiting, companion.WaitingPicked) = (null, false);
            }
        }

        // An emote that is over by itself, each time its owner had it play one.
        if (now.OnceSerial != pair.KnownOnce)
        {
            pair.KnownOnce = now.OnceSerial;
            if (chara != null && companion.Drawn && Emotes.TryGet(now.Once, out var once) && !once.Loops)
                Play(companion, chara, once, $"{owner} had it play that", picked: true);
        }

        // Another look: put on as it is drawn anew.
        if (now.Look != null && !now.Look.Same(pair.Worn) && chara != null)
        {
            pair.Worn = now.Look;
            if (companion.Drawn)
                Redraw(companion, chara, $"{owner}'s look for it changed", tick);
            WearLook(chara, now.Look);
            FileLog.Write($"companions: {companion.Name} ({owner}'s) wears its new look, as {owner}'s Entwine sees it");
        }
    }

    /// <summary> How often the collection a pair's character has here is looked at again, for a companion that wears their mods, in milliseconds. </summary>
    private const long LendCheckEvery = 2000;

    /// <summary> How many times lending is tried again after Penumbra said "not yet". </summary>
    private const int LendTriesMost = 10;

    /// <summary> Notes what lending came to. </summary>
    private static void Lent(PairMirror pair, Lend lend, long tick)
    {
        if (lend.Done)
            (pair.Lent, pair.LendTries) = (lend.Collection, 0);
        pair.LendAgain = !lend.Done && lend.Again && pair.LendTries++ < LendTriesMost;
        pair.LendCheckAt = tick + LendCheckEvery;
    }

    /// <summary>
    /// Each frame a pair's companion is there: once, its owner's body profile when it is a copy of them; its owner's
    /// mods kept up with (a sync plugin can give its owner a new collection while it is out, and the lent one is gone
    /// with the old); its owner's exact look through Glamourer; and that it still takes part in the scene.
    /// </summary>
    private void MirrorLook(Summoned companion, PairMirror pair, long tick)
    {
        if (pair.Modded && !pair.ProfileTried && tick - pair.DrawnAt > 1500)
        {
            pair.ProfileTried = true;
            FileLog.Write($"companions: {Looks.MirrorProfile(companion.Name, pair.OwnerName, companion.ObjectIndex, pair.OwnerIndex, ref companion.CustomizeProfile)}");
        }

        if (pair.Modded && tick >= pair.LendCheckAt)
            KeepLent(companion, pair, tick);

        // Its owner was drawn anew here (their sync plugin gave them new mods, as when a mod's option changed, which the
        // plain look does not show): drawn anew too, a moment later, so it shows the same.
        if (pair.Modded && pair.Lent != Guid.Empty && leads.TryGetValue(pair.Owner, out var lead) && lead.BodyNewAt > pair.OwnerDrawnAt
            && tick - lead.BodyNewAt > 500 && !companion.Redrawing && tick - companion.DrawnAt > 1000)
        {
            pair.OwnerDrawnAt = lead.BodyNewAt;
            var chara = Mine(companion);
            if (chara != null && companion.Drawn)
                Redraw(companion, chara, $"{pair.OwnerName} was drawn anew here", tick);
        }

        ExactLook(companion, pair, tick);

        // The setup it takes part with can be let go of elsewhere (pairing stopped and started): taken up again.
        if (companion.InScene && pair.Scene.Length > 0 && tick >= pair.SceneCheckAt)
        {
            pair.SceneCheckAt = tick + 2000;
            if (!plugin.Deformer.HoldsLink(companion.ObjectIndex, pair.Scene))
                companion.InScene = false;
        }
    }

    /// <summary>
    /// Every few seconds for a pair's companion that wears its owner's mods: is the collection its owner has here still
    /// the one it was lent? A sync plugin may make its owner a new one while it is out (and the lent one goes, and with
    /// it the companion's mods); then the new one is lent and it is drawn anew. A lend Penumbra said "not yet" to is
    /// tried again, a few times.
    /// </summary>
    private void KeepLent(Summoned companion, PairMirror pair, long tick)
    {
        pair.LendCheckAt = tick + LendCheckEvery;
        if (companion.Redrawing)
            return;

        var owner = pair.OwnerName;
        if (pair.Lent == Guid.Empty && !pair.LendAgain)
            return;

        if (pair.Lent != Guid.Empty)
        {
            if (Looks.OwnerCollection(pair.OwnerIndex) is not { Valid: true, Individual: false } now || now.Id == Guid.Empty || now.Id == pair.Lent)
                return;

            FileLog.Write($"companions: {owner} has a new collection here (\"{now.Name}\"); lending it to {companion.Name}");
        }

        var lend = Looks.LendCollection(companion.Name, owner, companion.ObjectIndex, pair.OwnerIndex, pair.Lent);
        Lent(pair, lend, tick);
        GiveUpClaimed(companion.Name, lend);
        Say(pair.Key + "|lend", $"companions: {lend.Words}");
        var chara = Mine(companion);
        if (lend.Done && chara != null && companion.Drawn)
        {
            Redraw(companion, chara, $"it has {owner}'s mods now", tick);

            // That redraw shows whatever drew its owner anew as well.
            if (leads.TryGetValue(pair.Owner, out var lead))
                pair.OwnerDrawnAt = lead.BodyNewAt;
        }
    }

    /// <summary>
    /// A pair's companion wears its owner's exact look through Glamourer, as it is on its owner's screen, once its
    /// owner's Entwine sends one (its companion box names it, and the look box holds it): over its plain look by the
    /// game's numbers, advanced colours and dyes included. When its owner sends none any more, the plain look is back.
    /// Without Glamourer here, or if it does not take it, the plain look stays; said once.
    /// </summary>
    private void ExactLook(Summoned companion, PairMirror pair, long tick)
    {
        var owner = pair.OwnerName;
        var want = pair.State.LookHash;
        if (want == 0)
        {
            if (pair.StateWorn == 0)
                return;

            pair.StateWorn = pair.StateFailed = 0;
            companion.GlamourerApplied = false;
            Looks.Revert(companion.Name);
            FileLog.Write($"companions: {companion.Name} ({owner}'s): plain look again, {owner} sends no exact look now");
            var bare = Mine(companion);
            if (bare != null && companion.Drawn)
                Redraw(companion, bare, $"{owner}'s exact look for it is gone", tick);
            return;
        }

        // Glamourer works on a body that is there, a moment after it is.
        if (want == pair.StateWorn || want == pair.StateFailed || companion.Redrawing || tick - companion.DrawnAt < 500 || tick < pair.StateCheckAt)
            return;

        pair.StateCheckAt = tick + 250;
        if (plugin.Pairing?.WantLook(pair.Owner, pair.State.LookSlot, want) is not { } state)
        {
            if (plugin.Pairing?.LookState(pair.Owner, pair.State.LookSlot, want) == Entwine.Pairing.LookWait.GaveUp)
            {
                pair.StateFailed = want;
                FileLog.Write($"companions: {companion.Name} ({owner}'s): exact look never arrived; plain look stays");
            }

            return;
        }

        var (done, words) = Looks.ApplyMirrorState(companion.Name, owner, companion.ObjectIndex, state);
        FileLog.Write($"companions: {words}");
        if (done)
        {
            pair.StateWorn = want;
            companion.GlamourerApplied = true;
        }
        else
        {
            pair.StateFailed = want;
        }
    }

    // For the offline preview: what was lent to and put on the pairs' companions it only notes as out.
    private readonly HashSet<string> pretendLent = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ulong> pretendWorn = new(StringComparer.Ordinal);

    /// <summary>
    /// For the offline preview, which has no game: a pair's companion noted as out gets its owner's mods and exact look
    /// as far as the plugins that make looks answer (CompanionLooks.PretendIpc), by the very same steps and words.
    /// </summary>
    private void PretendLook(MirrorWish wish)
    {
        if (wish.Modded && pretendLent.Add(wish.Key))
            FileLog.Write($"companions: {Looks.LendCollection(wish.Shown, wish.OwnerName, PretendIndex, wish.OwnerIndex, Guid.Empty).Words} (in the preview)");

        var hash = wish.State.LookHash;
        if (hash == 0 || (pretendWorn.TryGetValue(wish.Key, out var worn) && worn == hash))
            return;

        if (plugin.Pairing?.WantLook(wish.Owner, wish.State.LookSlot, hash) is not { } state)
            return;

        pretendWorn[wish.Key] = hash;
        FileLog.Write($"companions: {Looks.ApplyMirrorState(wish.Shown, wish.OwnerName, PretendIndex, state).Words} (in the preview)");
    }

    /// <summary> The place in the object table the preview says its pairs' companions have. </summary>
    internal const int PretendIndex = 200;

    /// <summary> A pair's companion joins the scene with its owner's own places and what may be done there. </summary>
    private void JoinSceneAsMirror(Summoned companion, PairMirror pair)
    {
        var tick = Environment.TickCount64;
        if (pair.Scene.Length == 0)
        {
            companion.SceneRetryAt = tick + 2000;
            if (!pair.SceneSaid)
            {
                pair.SceneSaid = true;
                FileLog.Write($"companions: {companion.Name} ({pair.OwnerName}'s) takes no part in the scene: {pair.OwnerName} shares no setup with you, or you do not use your pairs' setups");
            }

            return;
        }

        if (!plugin.Deformer.ReceiveFromLink(companion.ObjectIndex, pair.Scene, out var problem))
        {
            companion.SceneRetryAt = tick + 5000;
            Say(pair.Key, $"companions: {companion.Name} ({pair.OwnerName}'s) cannot take part in the scene: {problem}");
            return;
        }

        companion.InScene = true;
        if (!pair.SceneSaid)
        {
            pair.SceneSaid = true;
            FileLog.Write($"companions: {companion.Name} ({pair.OwnerName}'s) takes part in the scene with {pair.OwnerName}'s own places and what may be done there; what you do to it stays on your screen");
        }
    }

    /// <summary> After a pair's companion is gone: one the game kept taking away is not asked for again until the zone changes. </summary>
    private void MirrorGone(PairMirror pair)
    {
        if (pair.HeldBack && heldBack.Add(pair.Key))
            FileLog.Write($"companions: the game keeps taking {pair.OwnerName}'s companion {pair.Original} away here, so it stays away until you change zone");
    }

    /// <summary> Where its owner's character is this frame, and the way they head; null when it is not in sight. </summary>
    private MirrorLead? LeadOf(PairMirror pair, float dt)
    {
        if (!leads.TryGetValue(pair.Owner, out var lead))
            leads[pair.Owner] = lead = new MirrorLead();

        if (lead.Frame != frame || !lead.There)
        {
            lead.Frame = frame;
            var actor = OwnerActor(pair.OwnerIndex, pair.OwnerId);
            lead.There = actor != null;
            if (actor != null)
            {
                (lead.Position, lead.Facing, lead.Address) = (actor.Position, actor.Rotation, actor.Address);
                lead.Heading.Update(lead.Position, lead.Facing, dt);
                lead.Seen = lead.Hold.Step(plugin.Deformer.EmoteOf((GameObject*)actor.Address), dt);
                var body = (nint)((GameObject*)actor.Address)->DrawObject;
                if (body != 0 && lead.Body != 0 && body != lead.Body)
                    lead.BodyNewAt = Environment.TickCount64;
                if (body != 0)
                    lead.Body = body;
            }
            else
            {
                lead.Heading.Reset();
                lead.Hold.Reset();
                lead.Seen = default;
                lead.Body = 0;
            }
        }

        return lead.There ? lead : null;
    }

    /// <summary> A pair's character at its place in the object table, when it is still the one it was: never anything made on this computer. </summary>
    private static IGameObject? OwnerActor(int index, ulong id)
    {
        if (index < 0 || index >= ActorSlot.GPoseFirst || id == 0)
            return null;

        var actor = Plugin.ObjectTable[index];
        return actor is ICharacter && actor.GameObjectId == id && actor.Address != 0 ? actor : null;
    }
}
