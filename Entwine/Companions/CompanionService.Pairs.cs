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

    /// <summary> How far that is gone by: as far as its owner's own. </summary>
    public Pairs.Trust Trust;

    /// <summary> How close the user lets its owner come, and so the companion too. </summary>
    public Pairing.PairClose Close = Pairing.PairClose.All;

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

    public Guid Lent;
    public bool LendAgain;
    public int LendTries;

    /// <summary> Why it has no mods of its owner's, for the window; empty while it has them or Penumbra is only not ready yet. </summary>
    public string NoMods = string.Empty;
    public long LendCheckAt;

    public ulong StateWorn;
    public ulong StateFailed;
    public long StateCheckAt;

    public long OwnerDrawnAt;

    /// <summary> Lined up with its owner, as their screen says: how far it has eased onto its spot (0 to 1), and the offset it shows. </summary>
    public float LineRamp;
    public LineUpOffset LineShown;
}

/// <summary> A pair's companion as the window shows it: its row, and when it is out, what it does, and why a copy of its owner has not their mods, if so. </summary>
internal readonly record struct PairCompanionView(MirrorRow Row, string Shown, bool Out, bool Drawn, CompanionMode Mode, bool Seated, bool StandingIn, string NoMods = "");

/// <summary> The companions of the user's pairs, and what the user's own companions tell them. </summary>
internal sealed unsafe partial class CompanionService
{
    private int mirrorVersion = -1;
    private long mirrorPlanAt;
    private bool mirrorReplan;
    private readonly List<MirrorWish> mirrorWishes = new();
    private List<MirrorRow> mirrorRows = new();

    private readonly HashSet<string> hiddenMirrors = new(StringComparer.Ordinal);

    /// <summary> Those that were not shown in an earlier plan, as for want of room: they come quietly, or they would pop each time the nearest change. </summary>
    private readonly HashSet<string> hadNoRoom = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> mirrorNames = new(StringComparer.Ordinal);
    private readonly HashSet<string> heldBack = new(StringComparer.Ordinal);

    private readonly Dictionary<string, long> retryAt = new(StringComparer.Ordinal);

    private readonly Dictionary<string, string> mirrorSaid = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> heardSaid = new(StringComparer.Ordinal);
    private string sharedSaid = string.Empty;

    private sealed class MirrorLead
    {
        public readonly Heading Heading = new();
        public long Frame = -1;
        public bool There;
        public Vector3 Position;
        public float Facing;
        public nint Address;

        public readonly LoopHold Hold = new();
        public EmoteSeen Seen;

        public nint Body;
        public long BodyNewAt;
    }

    private readonly Dictionary<string, MirrorLead> leads = new(StringComparer.Ordinal);
    private readonly List<Summoned> mirrorScratch = new();
    private long frame;

    private readonly Dictionary<string, string> scenes = new(StringComparer.Ordinal);

    /// <summary> For the offline preview, which has no game: the pairs' companions are not made, only noted as out. </summary>
    internal bool PretendWorld = false;

    private readonly Dictionary<string, MirrorWish> pretendOut = new(StringComparer.Ordinal);

    /// <summary> For the offline preview: the user's own companions that are out, as their pairs are told. </summary>
    internal Func<IReadOnlyList<SharedCompanion>>? PretendShared = null;

    /// <summary> The user's own companions that are out, as their pairs near them are told; empty for none. </summary>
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

                var told = SharedOf(companion);
                list.Add(told);
                lastTold[companion.Name] = told;
            }

            // Away for a moment and made anew, as in GPose, a cutscene or after one: to pairs it stays as it was, or it would go and come before their eyes.
            foreach (var (name, told) in lastTold)
            {
                if (list.Count < CompanionShare.MaxCompanions && ComingBack(name) && !list.Exists(other => other.Name == name))
                    list.Add(told);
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

        return CompanionShare.Encode(list, TimeNow);
    }

    /// <summary> The time that pairs go by. </summary>
    private long TimeNow => plugin.Pairing?.Time ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary> What pairs were last told of each of the user's own companions, until it is dismissed or the zone changes. </summary>
    private readonly Dictionary<string, SharedCompanion> lastTold = new(StringComparer.Ordinal);

    /// <summary> One of the user's own that is taken away for a moment, or made anew and not ready to be told of yet. </summary>
    internal bool ComingBack(string name)
        => comeBack.Exists(entry => entry.Name == name) || afterGPose.Exists(entry => entry.Name == name)
           || summoned.Exists(companion => companion.Pair == null && companion.Quiet && companion.Name == name);

    /// <summary> One of the user's own companions as their pairs are told. </summary>
    private SharedCompanion SharedOf(Summoned companion)
    {
        var lined = lineUpAsks.TryGetValue(companion.Name, out var asked) && Environment.TickCount64 - asked.At < 250 && asked.Ask.Weight > 0f && asked.Ask.Offset.IsFinite
            ? asked.Ask.Offset.Clamped().Quantized()
            : (LineUpOffset?)null;
        var config = companion.Config;
        var steer = companion.Steer;

        var anchored = companion.Mode == CompanionMode.Staying || companion.Loop is { Holds: true };
        var back = companion.StandIn.Active || companion.Returning;

        // Pairs do not see an animation of the Animations tab yet: to them it stays where it stood.
        var with = companion.With;
        var loop = companion.LoopPicked && companion.Loop is { } playing ? playing.Id : companion.WaitingPicked && companion.Waiting is { } waiting ? waiting.Id : 0u;

        var rest = !anchored && companion.Rest.Known;

        var exact = companion.SharedState != null && companion.LookSlot is >= 0 and < CompanionShare.LookSlots;
        return new SharedCompanion
        {
            Name = companion.Name,
            CopyOfOwner = config.Look == CompanionLook.Me,
            Look = companion.SharedLook,
            Mode = companion.Mode switch { CompanionMode.Staying => SharedMode.Staying, CompanionMode.Coming => SharedMode.Coming, _ => SharedMode.Following },
            Spot = (byte)Math.Clamp(companion.Spot, 0, FollowSpots.Count - 1),
            Anchored = anchored,
            At = anchored ? (back ? companion.StoodAt : with.Away ? with.Home : steer.Position) : Vector3.Zero,
            Facing = anchored ? (with.Away ? with.HomeFacing : steer.Facing) : 0f,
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
            Speed = Entwine.Intimate.HandSpeed.Clamp(plugin.Configuration.SetupFor(companion.Name).AnimSpeed),
            LineUp = lined,
            FollowDistance = config.FollowDistance,
            KeepsFacing = config.LooksAtMe == CompanionGaze.Never,
            Pins = PlacedPins.Of(plugin.Configuration.SetupFor(companion.Name), plugin.Configuration.AdultContent),
        };
    }

    /// <summary> For the offline preview: the user's own companions' exact looks by look box, as their pairs are sent them. </summary>
    internal Func<IReadOnlyList<string>>? PretendLooks = null;

    /// <summary> The user's own companions' exact looks as Glamourer has them, by look box, each as it goes into its box; empty for none. </summary>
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

    /// <summary> Now and then, for a companion Glamourer dressed: its exact look as Glamourer has it. </summary>
    private void ShareState(Summoned companion)
    {
        if (!Config.PairingEnabled || !companion.GlamourerApplied)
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

        if (companion.SharedStateHash != 0 && hash != companion.PendingStateHash)
        {
            companion.PendingStateHash = hash;
            return;
        }

        companion.PendingStateHash = 0;

        if (companion.LookSlot < 0)
        {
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
        var speed = Entwine.Intimate.HandSpeed.Set(companion.Speed) ? $", at {companion.Speed * 100f:F0} % speed" : string.Empty;
        var lined = companion.LineUp is { } offset ? $", lined up with you ({LineUpMath.Describe(offset)})" : string.Empty;
        return $"{companion.Name} ({doing}{(companion.CopyOfOwner ? ", a copy of you" : string.Empty)}{(companion.Look == null ? ", its look not read yet" : string.Empty)}{speed}{lined})";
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

    /// <summary> A character's look as the game draws it: its body and gear from its drawn body, which is where Glamourer puts a look, and its weapons and glasses as the game keeps them. </summary>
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
                views.Add(new PairCompanionView(row, pretended.Shown, true, true, MirrorMode(state), state.Anchored && state.Mode != SharedMode.Staying, false,
                    row.Modded && pretendLent.TryGetValue(row.Key, out var why) ? why : string.Empty));
                continue;
            }

            var found = MirrorOf(row.Key);
            views.Add(found is { } mirror
                ? new PairCompanionView(row, mirror.Name, true, mirror.Drawn, mirror.Mode, mirror.Loop is { Holds: true }, mirror.StandIn.Active,
                    mirror.Pair is { Modded: true } pair ? pair.NoMods : string.Empty)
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

    /// <summary> Hides a pair's companion, or shows one the user hid, from the next frame. </summary>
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

    /// <summary> Every frame: makes the plan when it is due, takes away the pairs' companions that are not to be here any more. </summary>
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

            // With Entwine switched off nobody's companions stand here.
            Plan(plugin.Configuration.Enabled ? pairing?.Owners ?? [] : []);
        }

        if (mirrorWishes.Count == 0 && PairCompanionsOut == 0)
            return;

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

        mirrorScratch.Clear();
        foreach (var companion in summoned)
        {
            if (companion.Pair is { } pair && (Wished(pair.Key) is not { } wish || wish.Shown != companion.Name))
                mirrorScratch.Add(companion);
        }

        foreach (var companion in mirrorScratch)
        {
            var gone = companion.Pair!;
            var row = mirrorRows.FindIndex(other => other.Key == gone.Key);

            // Only one that somebody sent away goes nicely: not one out of sight, one there is no room for, or one that only changes its name.
            if (row >= 0 ? mirrorRows[row].Status == MirrorStatus.Hidden : (plugin.Pairing?.InSightNow(gone.Owner) == true))
                Leave(companion, WhyGone(gone));
            else
                Remove(companion, WhyGone(gone), bringBack: false);
        }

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

        if (!plugin.Configuration.Enabled)
            return "Entwine is switched off";

        var ownerName = plugin.Pairing?.NameOf(owner) ?? owner;
        return plugin.Pairing?.InSightNow(owner) == true ? $"{ownerName} dismissed it" : $"{ownerName} is out of sight";
    }

    /// <summary> Makes the plan anew, and tells the log what changed: what each owner says, and which are shown or not, and why. </summary>
    private void Plan(IReadOnlyList<OwnerInSight> owners)
    {
        var plan = MirrorPlan.Decide(owners, Config.PairsCompanionsMost, hiddenMirrors, Taken, mirrorNames,
            TimeNow, SceneOf, ClientNames.Rule);
        foreach (var row in mirrorRows)
        {
            if (row.Status == MirrorStatus.NotShown)
                hadNoRoom.Add(row.Key);
        }

        hadNoRoom.RemoveWhere(key => !plan.Rows.Exists(row => row.Key == key));
        mirrorWishes.Clear();
        mirrorWishes.AddRange(plan.Wishes);
        mirrorRows = plan.Rows;

        foreach (var wish in mirrorWishes)
            mirrorNames[wish.Key] = wish.Shown;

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

    /// <summary> Names that belong to a collection of the user's own in Penumbra, as a refused lend said: no pair's companion goes by one of them here. </summary>
    private readonly HashSet<string> claimedHere = new(StringComparer.OrdinalIgnoreCase);

    /// <summary> After a lend: a name Penumbra holds for something of the user's own is given up, and the plan made anew. </summary>
    private void GiveUpClaimed(string name, in Lend lend)
    {
        if (!lend.Claimed || !claimedHere.Add(name))
            return;

        FileLog.Write($"companions: the name {name} belongs to a collection of your own in Penumbra, so a pair's companion gets another name here");
        mirrorReplan = true;
    }

    /// <summary> Whether a name is taken here by anything but a pair's companion: the user's own character, a companion of theirs, anybody in sight. </summary>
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

    /// <summary> Makes a pair's companion here, beside its owner's character or where it stays. </summary>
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

            FinishLeaving(name, "shown again");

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

            // It is here now: what kept it away, or its owner's mods from it, is told anew should that come back.
            mirrorTold.Remove(wish.Key);
            mirrorTold.Remove(wish.Key + "|lend");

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
                Trust = wish.Trust,
                Close = wish.Close,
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
                Quiet = hadNoRoom.Remove(wish.Key) || plugin.Pairing?.JustCame(wish.Owner, PairsQuietMs) != false,
            };

            chara->GameObject.SetName(name);
            companion.Named = string.Equals(chara->GameObject.NameString, name, StringComparison.Ordinal);
            companion.ObjectIndex = chara->GameObject.ObjectIndex;
            summoned.Add(companion);

            chara->CharacterSetup.CopyFromCharacter((Character*)owner.Address, CharacterSetupContainer.CopyFlags.WeaponHiding);
            chara->CharacterSetup.CopyFromCharacter(chara, CharacterSetupContainer.CopyFlags.None);
            OnItsFeet(chara, name);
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

            var lead = LeadOf(pair, 0f)!;
            pair.OwnerDrawnAt = lead.BodyNewAt;
            var (spot, facing) = wish.State.Anchored ? (wish.State.At, wish.State.Facing) : (FollowSpots.Spot(lead.Position, lead.Heading.Angle, wish.State.Spot), lead.Facing);
            var level = wish.State.Anchored ? spot.Y : lead.Position.Y;
            if (GroundUnder(spot, level, level, lead.Position.Y, out var ground))
                spot.Y = ground;
            companion.Steer.Place(spot, facing);
            Write(companion, chara);

            if (wish.State.Loop != 0 && Emotes.TryGet(wish.State.Loop, out var loop) && loop.Loops)
                (companion.Waiting, companion.WaitingPicked) = (loop, true);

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

    /// <summary> What <see cref="Say"/> last told about each; not in mirrorSaid, which the plan clears of all that is no row of it. </summary>
    private readonly Dictionary<string, string> mirrorTold = new(StringComparer.Ordinal);

    /// <summary> Tells the log something about a pair's companion, once until it changes. </summary>
    private void Say(string key, string line)
    {
        if (mirrorTold.TryGetValue(key, out var was) && was == line)
            return;

        mirrorTold[key] = line;
        FileLog.Write(line);
    }

    /// <summary> A pair's companion that is here hears what its owner says now: how it moves, what it plays, how it looks, how it takes part. </summary>
    private void Hear(Summoned companion, MirrorWish wish, long tick)
    {
        var pair = companion.Pair!;
        var owner = wish.OwnerName;
        (pair.OwnerIndex, pair.OwnerId) = (wish.OwnerIndex, wish.OwnerId);

        if (pair.Scene != wish.Scene || pair.Trust != wish.Trust || pair.Close != wish.Close)
        {
            (pair.Scene, pair.Trust, pair.Close) = (wish.Scene, wish.Trust, wish.Close);
            pair.SceneSaid = false;
            LeaveScene(companion);
            companion.SceneRetryAt = 0;
        }

        var chara = Mine(companion);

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

        if (now.OnceSerial != pair.KnownOnce)
        {
            pair.KnownOnce = now.OnceSerial;
            if (chara != null && companion.Drawn && Emotes.TryGet(now.Once, out var once) && !once.Loops)
                Play(companion, chara, once, $"{owner} had it play that", picked: true);
        }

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

    /// <summary> And while it has none, once Penumbra had its time: a sync plugin's mods may come late, and the user may put right in Penumbra what is in the way. </summary>
    private const long LendRetryEvery = 10_000;

    /// <summary> How many times lending is tried again that soon after Penumbra said "not yet". </summary>
    private const int LendTriesMost = 10;

    /// <summary> Notes what lending came to. </summary>
    private static void Lent(PairMirror pair, Lend lend, long tick)
    {
        if (lend.Done)
            (pair.Lent, pair.LendTries) = (lend.Collection, 0);
        pair.LendAgain = !lend.Done && lend.Again && pair.LendTries++ < LendTriesMost;
        pair.LendCheckAt = tick + (lend.Done || pair.LendAgain ? LendCheckEvery : LendRetryEvery);
        if (lend.Done || !pair.LendAgain)
            pair.NoMods = lend.Done || pair.Lent != Guid.Empty ? string.Empty : lend.Why;
    }

    /// <summary> Each frame a pair's companion is there: once, its owner's body profile when it is a copy of them. </summary>
    private void MirrorLook(Summoned companion, PairMirror pair, long tick)
    {
        if (pair.Modded && !pair.ProfileTried && tick - pair.DrawnAt > 1500)
        {
            pair.ProfileTried = true;
            FileLog.Write($"companions: {Looks.MirrorProfile(companion.Name, pair.OwnerName, companion.ObjectIndex, pair.OwnerIndex, ref companion.CustomizeProfile)}");
        }

        if (pair.Modded && tick >= pair.LendCheckAt)
            KeepLent(companion, pair, tick);

        if (pair.Modded && pair.Lent != Guid.Empty && leads.TryGetValue(pair.Owner, out var lead) && lead.BodyNewAt > pair.OwnerDrawnAt
            && tick - lead.BodyNewAt > 500 && !companion.Redrawing && tick - companion.DrawnAt > 1000)
        {
            pair.OwnerDrawnAt = lead.BodyNewAt;
            var chara = Mine(companion);
            if (chara != null && companion.Drawn)
                Redraw(companion, chara, $"{pair.OwnerName} was drawn anew here", tick);
        }

        ExactLook(companion, pair, tick);

        if (companion.InScene && pair.Scene.Length > 0 && tick >= pair.SceneCheckAt)
        {
            pair.SceneCheckAt = tick + 2000;
            if (!plugin.Deformer.HoldsLink(companion.ObjectIndex, pair.Scene))
                companion.InScene = false;
        }
    }

    /// <summary> Every few seconds for a pair's companion that is to wear its owner's mods: is the collection its owner has here still the one it was lent, and is there one by now? </summary>
    private void KeepLent(Summoned companion, PairMirror pair, long tick)
    {
        pair.LendCheckAt = tick + LendCheckEvery;
        if (companion.Redrawing)
            return;

        var owner = pair.OwnerName;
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

            if (leads.TryGetValue(pair.Owner, out var lead))
                pair.OwnerDrawnAt = lead.BodyNewAt;
        }
    }

    /// <summary> A pair's companion wears its owner's exact look through Glamourer. </summary>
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

    /// <summary> Those it was tried for, with why they have no mods. </summary>
    private readonly Dictionary<string, string> pretendLent = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ulong> pretendWorn = new(StringComparer.Ordinal);

    /// <summary> For the offline preview, which has no game: a pair's companion noted as out gets its owner's mods and exact look as far as the plugins that make looks answer (CompanionLooks.PretendIpc), by the very same steps and words. </summary>
    private void PretendLook(MirrorWish wish)
    {
        if (wish.Modded && !pretendLent.ContainsKey(wish.Key))
        {
            var lend = Looks.LendCollection(wish.Shown, wish.OwnerName, PretendIndex, wish.OwnerIndex, Guid.Empty);
            pretendLent[wish.Key] = lend.Done ? string.Empty : lend.Why;
            FileLog.Write($"companions: {lend.Words} (in the preview)");
        }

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

        if (!plugin.Deformer.ReceiveFromLink(companion.ObjectIndex, pair.Scene, out var problem, pair.Trust, pair.Close, pair.Owner))
        {
            companion.SceneRetryAt = tick + 5000;
            Say(pair.Key, $"companions: {companion.Name} ({pair.OwnerName}'s) cannot take part in the scene: {problem}");
            return;
        }

        companion.InScene = true;
        mirrorTold.Remove(pair.Key);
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

    /// <summary> How long a pair's companion takes onto its lined-up spot and off it, in seconds. </summary>
    public const float MirrorLineUpFor = 0.4f;

    /// <summary> A pair's companion that its owner lined up with them stands where it stands on their screen: the same spot against its owner, eased on and off. </summary>
    private void MirrorLineUp(Summoned companion, PairMirror pair, Vector3 ownerAt, float ownerFacing, float dt)
    {
        var step = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) / MirrorLineUpFor : 0f;
        if (pair.State.LineUp is not { } offset)
        {
            if (pair.LineRamp > 0f)
            {
                pair.LineRamp = 0f;
                FileLog.Write($"companions: {companion.Name} ({pair.OwnerName}'s) is no longer lined up with {pair.OwnerName}");
            }

            return;
        }

        if (pair.LineRamp <= 0f)
        {
            pair.LineShown = offset;
            FileLog.Write($"companions: {companion.Name} ({pair.OwnerName}'s) is lined up with {pair.OwnerName}, as on their screen ({LineUpMath.Describe(offset)})");
        }

        pair.LineRamp = Math.Min(1f, pair.LineRamp + Math.Max(step, 1e-4f));
        var follow = 1f - MathF.Exp(-Math.Max(dt, 0f) / 0.12f);
        pair.LineShown = new LineUpOffset(
            pair.LineShown.Forward + (offset.Forward - pair.LineShown.Forward) * follow,
            pair.LineShown.Right + (offset.Right - pair.LineShown.Right) * follow,
            pair.LineShown.Up + (offset.Up - pair.LineShown.Up) * follow,
            LineUpOffset.Wrap(pair.LineShown.Turn + LineUpOffset.Wrap(offset.Turn - pair.LineShown.Turn) * follow));
        var (spot, facing) = LineUpMath.CompanionSpot(new LineUpAnchor(ownerAt, ownerFacing), pair.LineShown);
        AskLineUp(companion.Name, new CompanionLineUp(spot, facing, LineUpMath.Ease(pair.LineRamp), offset));
    }

    private volatile Dictionary<string, float> mirrorSpeeds = new(StringComparer.Ordinal);

    /// <summary> The speed a pair's companion is to play at, as its owner set it; null for a companion that is not a pair's. </summary>
    public float? MirrorSpeed(string name) => mirrorSpeeds.TryGetValue(name, out var speed) ? speed : null;

    /// <summary> Once a frame on the game's thread: the speeds of the pairs' companions out, for the render thread to read. </summary>
    private void KeepMirrorSpeeds()
    {
        var known = mirrorSpeeds;
        var same = true;
        var count = 0;
        foreach (var companion in summoned)
        {
            if (companion.Pair is not { } pair)
                continue;

            count++;
            if (!known.TryGetValue(companion.Name, out var speed) || speed != pair.State.Speed)
                same = false;
        }

        if (same && count == known.Count)
            return;

        var fresh = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (var companion in summoned)
        {
            if (companion.Pair is { } pair)
                fresh[companion.Name] = pair.State.Speed;
        }

        mirrorSpeeds = fresh;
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
