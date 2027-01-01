using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Deform;
using Entwine.Interop;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using ActionTimeline = Lumina.Excel.Sheets.ActionTimeline;
using Emote = Lumina.Excel.Sheets.Emote;

namespace Entwine.Companions;

/// <summary> What a summoned companion is doing about the user. </summary>
internal enum CompanionMode
{
    /// <summary> It keeps its spot near the user. </summary>
    Following,

    /// <summary> It stays where it is. </summary>
    Staying,

    /// <summary> It is on its way to the user, once; there it follows or stays as it is set to. </summary>
    Coming,
}

/// <summary> A companion as the window shows it. </summary>
internal readonly record struct CompanionView(bool Out, bool ComingBack, bool Drawn, CompanionMode Mode, bool Looping, string Note,
    string LookProblem = "", bool Targeted = false, bool Seated = false, bool StandingIn = false, bool Unseen = false);

/// <summary> The user's companions: characters made on this computer alone that are summoned beside the user, follow them around, and take part in the scene like anybody else. </summary>
internal sealed unsafe partial class CompanionService : IDisposable
{
    private const uint NoSlot = 0xFFFFFFFF;

    /// <summary> A companion that is not ready to be drawn after this long is taken away again. </summary>
    private const long DrawWithinMs = 10_000;

    /// <summary> How long the user's character has to stand drawn in the world before companions are brought back. </summary>
    private const long SettledMs = 1500;

    /// <summary> How long GPose has been on before companions are made in it, so the game's own GPose characters are there first. </summary>
    private const long GPoseSettleMs = 1000;

    /// <summary> Object 200: the first client slot. Posing tools leave it alone in GPose, so a companion made there is moved on. </summary>
    private const int SkippedInGPose = 200;

    /// <summary> How long after a companion went Glamourer is told to forget the look it was given. </summary>
    private const long ForgetAfterMs = 150;

    /// <summary> How long, at the most, a companion standing in the user stays so while its body is made anew, in milliseconds. </summary>
    private const long RebuildHoldMs = 3000;

    /// <summary> One summoned companion. </summary>
    private sealed class Summoned
    {
        public required CompanionConfig Config;
        public required string Name;

        public int Slot = -1;
        public nint Made;
        public int ObjectIndex;
        public long MadeAt;

        public bool Named = true;

        /// <summary> Made in GPose: it stands still there and Entwine moves none of it, for posing tools such as Brio. </summary>
        public bool Posed;

        /// <summary> When it began to wait for its look file before it is drawn; 0 when it does not wait. </summary>
        public long HeldSince;

        public bool ModeKnown;
        public CharacterModes Mode0 = CharacterModes.Normal;
        public byte ModeParam0;

        public bool Drawn;
        public long DrawnAt;
        public bool LookChanged;
        public bool GlamourerApplied;
        public Guid? CustomizeProfile;

        public bool Redrawing;
        public bool Rebuilding;
        public bool RedrawOurs;
        public long RedrawAt;
        public string RedrawWhy = string.Empty;
        public int RedrawNotes;

        public readonly LookPlan Dress = new();
        public readonly LookPlan Shape = new();

        /// <summary> Its body was made anew, and what was off it has not come off again yet. </summary>
        public bool ClothesDue = true;
        public string CollectionProblem = string.Empty;

        public long CollectionAgainAt;
        public int CollectionTries;

        public (CompanionLook Look, Guid Design) Worn;
        public (CompanionProfile Profile, Guid Id) Shaped;
        public bool LookAgain;

        public bool InScene;
        public long SceneRetryAt;
        public SceneMember? Member;

        public bool Targeted;
        /// <summary> It is the game's target. </summary>
        public bool Aimed;
        public int TargetNotes;
        public bool TargetFailed;

        public readonly StandIn StandIn = new();
        public Vector3 StoodAt;
        public bool Returning;

        public bool LinedUp;
        public Vector3 LineFrom;
        public float LineFromFacing;
        public CompanionLineUp LineLast;

        /// <summary> Something else had it while a line-up began without it: how much of the way there it has gone by itself since, as a ramp from 0 to 1. 1 when it goes as the line-up does. </summary>
        public float LineRamp = 1f;

        public long RiseUntil;

        public int Spot;
        public CompanionMode Mode;
        public readonly Steering Steer = new();
        public bool Written;

        public Gait Shown = Gait.Idle;
        public EmoteChoice? Loop;

        public EmoteChoice? Waiting;
        public readonly EmoteMirror Mirror = new();

        public long CheckAt;
        public ushort CheckFor;
        public string CheckWhat = string.Empty;
        public int Checks;

        public string Note = string.Empty;

        /// <summary> How it fades in as it comes and out as it goes; quiet for one that comes back by itself. </summary>
        public readonly Appearing Fade = new();
        public bool Quiet;
        public long LeftAt;
        public string LeftWhy = string.Empty;

        public PairMirror? Pair;

        public bool LoopPicked;
        public bool WaitingPicked;
        public uint OnceId;
        public byte OnceSerial;
        public GameLook? SharedLook;
        public long LookReadAt;

        public readonly RestSpot Rest = new();

        /// <summary> Where it is while an animation plays on it and the user. </summary>
        public readonly WithYou With = new();
        public readonly DrawnShift Shift = new();
        public bool ToldWhere;

        public string? SharedState;
        public ulong SharedStateHash, PendingStateHash;
        public int LookSlot = -1;
        public string StateSaid = string.Empty;
    }

    private readonly Plugin plugin;
    private readonly TargetGuard guard;
    private readonly List<Summoned> summoned = new();

    /// <summary> Dismissed, and fading out where they stand: no companions any more, only bodies that go in a moment. </summary>
    private readonly List<Summoned> leaving = new();
    private readonly List<(string Name, CompanionMode Mode)> comeBack = new();
    private readonly Dictionary<string, (string Text, long At)> problems = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<long>> lost = new(StringComparer.Ordinal);
    private readonly Queue<Action> asked = new();
    private readonly Heading heading = new();
    private readonly LoopHold mineHold = new();
    private readonly List<Summoned> scratch = new();

    private readonly List<(string Name, long At)> forget = new();

    private long lastTicks;
    private long settledSince;
    private bool inGPose;
    private long gposeSince;

    /// <summary> Companions taken away in GPose by something else, such as a posing tool: they come back once GPose is over, not in it. </summary>
    private readonly List<(string Name, CompanionMode Mode)> afterGPose = new();

    /// <summary> In GPose long enough for companions to be made in it. </summary>
    private bool GPoseReady => inGPose && gposeSince != 0 && Environment.TickCount64 - gposeSince >= GPoseSettleMs;
    private bool inCutscene;
    private bool disposed;
    private bool disposing;

    private EmoteBook? book;
    private bool bookTried;
    private (ushort Idle, ushort Walk, ushort Run, ushort Sprint) legs = (3, 13, 22, 30);

    /// <summary> The plugins that make a companion's look. </summary>
    public CompanionLooks Looks { get; } = new();

    public CompanionService(Plugin plugin)
    {
        this.plugin = plugin;
        guard = new TargetGuard(IsCompanionBody, IsCompanionId);
        Plugin.ClientState.TerritoryChanged += OnTerritoryChanged;
        Plugin.ClientState.Logout += OnLogout;
    }

    private Configuration Config => plugin.Configuration;

    /// <summary> How many of the user's own companions are out, or on their way back. </summary>
    public int OutCount => OwnOut + comeBack.Count;

    /// <summary> How many of the user's own companions are out. </summary>
    private int OwnOut
    {
        get
        {
            var count = 0;
            foreach (var companion in summoned)
            {
                if (companion.Pair == null)
                    count++;
            }

            return count;
        }
    }

    /// <summary> As many of them are out as can be at once. </summary>
    public bool Full => OwnOut >= CompanionConfig.MaxOut;

    /// <summary> And so many more can be summoned. </summary>
    public int Room => Math.Max(0, CompanionConfig.MaxOut - OwnOut);

    /// <summary> For the offline preview, which has no game to summon into: what the window is to show for a companion. </summary>
    internal Dictionary<string, CompanionView>? Pretend = null;

    /// <summary> For the offline preview: the emotes to pick from, when there is no game to read them from. </summary>
    internal void PretendEmotes(EmoteBook emotes) => (book, bookTried) = (emotes, true);

    public CompanionView View(CompanionConfig config)
    {
        if (Pretend != null)
            return Pretend.TryGetValue(config.Name, out var pretended) ? pretended : default;

        var note = problems.TryGetValue(config.Name, out var problem) && Environment.TickCount64 - problem.At < 12_000 ? problem.Text : string.Empty;
        foreach (var companion in summoned)
        {
            if (ReferenceEquals(companion.Config, config))
            {
                return new CompanionView(true, false, companion.Drawn, companion.Mode, companion.Loop != null, companion.Note.Length > 0 ? companion.Note : note,
                    LookProblem(companion), companion.Targeted, companion.Loop is { Holds: true }, companion.StandIn.Active,
                    Unseen: companion.Redrawing || (!companion.Posed && companion.Fade is { Busy: true, Shows: <= 0f }));
            }
        }

        foreach (var (name, mode) in comeBack)
        {
            if (name == config.Name)
                return new CompanionView(false, true, false, mode, false, note);
        }

        return new CompanionView(false, false, false, CompanionMode.Staying, false, note);
    }

    /// <summary> Why a companion does not look as it was set to, in words for its row: the first of its collection, what it wears, its body. </summary>
    private static string LookProblem(Summoned companion)
        => companion.CollectionProblem.Length > 0 ? companion.CollectionProblem
            : companion.Dress.Failed ? companion.Dress.Problem
            : companion.Shape.Failed ? companion.Shape.Problem
            : string.Empty;

    /// <summary> The emotes a companion can play, by name. </summary>
    public EmoteBook Emotes
    {
        get
        {
            if (!bookTried)
                ReadSheets();

            return book ?? EmoteBook.Empty;
        }
    }

    /// <summary> Something of its clothes was changed through Glamourer: pairs get its look as it is now, and Glamourer forgets it once it goes home. </summary>
    public void ClothesChanged(string name)
    {
        foreach (var companion in summoned)
        {
            if (companion.Name == name)
                companion.GlamourerApplied = true;
        }
    }

    /// <summary> It has its look on, or gets none: what was off it comes off again. A pair's companion is none of the user's to change. </summary>
    private void WornAnew(Summoned companion)
    {
        companion.ClothesDue = false;
        if (companion.Pair == null)
            plugin.Clothes?.LookPutOn(companion.Name, companion.ObjectIndex);
    }

    /// <summary> One of the user's own is just being made or given its look: what it wears now says nothing yet. </summary>
    internal bool Dressing(string name)
        => summoned.Exists(companion => companion.Pair == null && companion.Name == name && (companion.ClothesDue || companion.Dress.Busy || companion.Redrawing || companion.LookChanged));

    /// <summary> Has something done on the game's main thread, in the next tick. </summary>
    public void Ask(Action what)
    {
        lock (asked)
            asked.Enqueue(what);
    }

    public void AskSummon(CompanionConfig config) => Ask(() => Summon(config, null, "asked"));

    public void AskDismiss(string name) => Ask(() => Dismiss(name, "dismissed by hand"));

    /// <summary> Sends all of the user's own away, those that were about to come back too. </summary>
    public void AskDismissAll(string why) => Ask(() =>
    {
        foreach (var config in Config.Companions ?? [])
            Dismiss(config.Name, why);
    });

    /// <summary> Why nobody is summoned while the main switch is off. </summary>
    private const string SwitchedOff = "Entwine is off. Switch it on first.";

    /// <summary> Does what a chat command asks, and says in a line what it did. </summary>
    public string Command(CompanionAsk ask, string typed)
    {
        var all = Config.Companions ?? [];
        if (ask == CompanionAsk.DismissAll)
        {
            var sent = 0;
            foreach (var one in all)
            {
                var view = View(one);
                if (!view.Out && !view.ComingBack)
                    continue;
                AskDismiss(one.Name);
                sent++;
            }

            return sent == 0 ? "No companion is out." : sent == 1 ? "Your companion is sent away." : $"{sent} companions are sent away.";
        }

        if (CompanionCommand.Pick(all, typed, out var problem) is not { } config)
            return problem;

        var now = View(config);
        var active = now.Out || now.ComingBack;
        if (ask == CompanionAsk.Summon ? active : ask == CompanionAsk.Dismiss && !active)
            return active ? $"{config.Name} is out already." : $"{config.Name} is not out.";

        if (active)
        {
            AskDismiss(config.Name);
            return $"{config.Name} is sent away.";
        }

        if (!Config.Enabled)
            return SwitchedOff;

        Ask(() =>
        {
            if (!Summon(config, null, "asked in chat") && problems.TryGetValue(config.Name, out var why))
                Plugin.Chat.Print($"[Entwine] {config.Name}: {why.Text}");
        });
        return $"{config.Name} is summoned.";
    }

    /// <summary> "Stay here" and "Come here": whichever fits what it is doing. </summary>
    public void AskStayOrCome(CompanionConfig config) => Ask(() =>
    {
        if (Find(config) is not { } companion)
            return;

        var seated = companion.Loop is { Holds: true };
        if (seated)
        {
            var body = Mine(companion);
            if (body != null)
                StopLoop(companion, body, "told to come");
        }

        companion.Returning = false;
        if (companion.Mode == CompanionMode.Staying || seated)
        {
            companion.Mode = CompanionMode.Coming;
            companion.Steer.Rouse();
            FileLog.Write($"companions: {companion.Name} is told to come here");
        }
        else
        {
            companion.Mode = CompanionMode.Staying;
            FileLog.Write($"companions: {companion.Name} is told to stay here");
        }
    });

    /// <summary> After the "Follows me" switch was flipped: a companion that is out does so from now. </summary>
    public void AskFollowChanged(CompanionConfig config) => Ask(() =>
    {
        if (Find(config) is not { } companion)
            return;

        companion.Mode = config.Follows ? CompanionMode.Following : CompanionMode.Staying;
        if (config.Follows)
            companion.Steer.Rouse();
        FileLog.Write($"companions: {companion.Name} {(config.Follows ? "follows you" : "stays where it is")} from now");
    });

    /// <summary> After its look was changed in the window: a companion that is out gets the new one. </summary>
    public void AskLookChanged(CompanionConfig config) => Ask(() =>
    {
        if (Find(config) is { } companion)
            companion.LookChanged = true;
    });

    /// <summary> "Try again" on a look that could not be put on: everything about its look is done anew. </summary>
    public void AskLookAgain(CompanionConfig config) => Ask(() =>
    {
        if (Find(config) is { } companion)
        {
            FileLog.Write($"companions: {companion.Name}: its look is tried again, asked by hand");
            companion.LookChanged = true;
            companion.LookAgain = true;
        }
    });

    /// <summary> Picks a companion in Entwine, or lets it go when it is picked already. </summary>
    public void AskTarget(CompanionConfig config) => Ask(() =>
    {
        if (Find(config) is { } companion && companion.Drawn)
            Select(companion);
    });

    public void AskPlay(CompanionConfig config, EmoteChoice emote) => Ask(() =>
    {
        if (Find(config) is not { } companion)
            return;

        var chara = Mine(companion);
        if (chara != null)
            Play(companion, chara, emote, "picked", picked: true);
    });

    public void AskStopEmote(CompanionConfig config) => Ask(() =>
    {
        if (Find(config) is not { } companion)
            return;

        var chara = Mine(companion);
        if (chara != null)
            StopLoop(companion, chara, "stopped by hand");
    });

    /// <summary> Takes a companion off the list for good; one that is out is dismissed first. </summary>
    public void AskDelete(CompanionConfig config) => Ask(() =>
    {
        Dismiss(config.Name, "deleted");
        var next = new List<CompanionConfig>(Config.Companions ?? []);
        if (next.Remove(config))
        {
            Config.Companions = next;
            Config.Save();
            plugin.Portraits?.Forget(config.Name);
            FileLog.Write($"companions: {config.Name} deleted; its parts stay saved under its name");
        }
    });

    /// <summary> Makes a new companion under a ready-made name. </summary>
    public CompanionConfig? New()
    {
        var list = Config.Companions ?? [];
        if (list.Count >= CompanionConfig.MaxSaved)
            return null;

        var taken = new List<string>();
        foreach (var other in list)
            taken.Add(other.Name);
        if (plugin.Deformer.LocalName.Length > 0)
            taken.Add(plugin.Deformer.LocalName);
        taken.AddRange(mirrorNames.Values);

        var made = new CompanionConfig { Name = CompanionNames.Suggest(taken, ClientNames.Rule, ClientNames.Rule == NameRule.OneWord ? ClientNames.Takes : null), Profile = CompanionProfile.Mine };
        Config.Companions = new List<CompanionConfig>(list) { made };

        lock (plugin.Deformer.Gate)
            Config.SetupFor(made.Name);
        Config.Save();
        FileLog.Write($"companions: new companion {made.Name}");
        return made;
    }

    /// <summary> What keeps a companion from taking this name, in words for the window; empty when it may. </summary>
    public string NameProblem(CompanionConfig config, string name)
    {
        var problem = ClientNames.Problem(name);
        if (problem.Length > 0)
            return problem;

        if (CompanionNames.Same(name, plugin.Deformer.LocalName))
            return "That is your own character's name.";

        foreach (var other in Config.Companions ?? [])
        {
            if (!ReferenceEquals(other, config) && CompanionNames.Same(other.Name, name))
                return "Another companion has that name.";
        }

        foreach (var other in mirrorNames.Values)
        {
            if (CompanionNames.Same(other, name))
                return "A pair's companion here has that name right now.";
        }

        return string.Empty;
    }

    /// <summary> Gives a companion that is not out another name; its parts move along with it. </summary>
    public bool Rename(CompanionConfig config, string name)
    {
        if (Find(config) != null || NameProblem(config, name).Length > 0 || name == config.Name)
            return false;

        var old = config.Name;
        FinishLeaving(old, "it gets another name");
        lock (plugin.Deformer.Gate)
        {
            if (Config.SavedSetup(old) is { } setup && Config.SavedSetup(name) == null)
                setup.Name = name;

            Config.SetupFor(name);
        }

        config.Name = name;
        config.CollectionAssigned = false;
        comeBack.RemoveAll(entry => entry.Name == old);
        Config.Save();
        plugin.Portraits?.Forget(old, name);
        FileLog.Write($"companions: {old} is now called {name}");
        return true;
    }

    private Summoned? Find(CompanionConfig config)
    {
        foreach (var companion in summoned)
        {
            if (ReferenceEquals(companion.Config, config))
                return companion;
        }

        return null;
    }

    /// <summary> Every frame on the game's main thread. </summary>
    public void Tick()
    {
        if (disposed)
            return;

        try
        {
            while (true)
            {
                Action? next;
                lock (asked)
                {
                    if (!asked.TryDequeue(out next))
                        break;
                }

                next();
            }

            var now = Stopwatch.GetTimestamp();
            var dt = lastTicks == 0 ? 0f : (float)Math.Clamp((now - lastTicks) / (double)Stopwatch.Frequency, 0.0, 0.1);
            lastTicks = now;

            Upkeep(dt);
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine's companions failed; they are taken away.");
            plugin.Bursts?.Clear();
            FileLog.Write($"companions: ERROR, every companion is taken away: {e}");
            try
            {
                comeBack.Clear();
                RemoveAll("an error", bringBack: false);
            }
            catch (Exception inner)
            {
                Plugin.Log.Error(inner, "Entwine could not take its companions away after the error.");
                summoned.Clear();
                leaving.Clear();
            }
        }
    }

    private void Upkeep(float dt)
    {
        var tick = Environment.TickCount64;
        var local = Plugin.ObjectTable.LocalPlayer;

        frame++;

        TakePets(tick);

        for (var i = forget.Count - 1; i >= 0; i--)
        {
            if (tick < forget[i].At)
                continue;

            var name = forget[i].Name;
            forget.RemoveAt(i);
            Looks.Revert(name);
        }

        var gpose = Plugin.ClientState.IsGPosing;
        if (gpose != inGPose)
        {
            inGPose = gpose;
            gposeSince = gpose ? tick : 0;
            FileLog.Write(gpose
                ? $"companions: GPose began with {summoned.Count} out; they are made again in GPose in a moment, standing still for posing"
                : $"companions: GPose ended with {summoned.Count} out in it; they come back as before");
            if (summoned.Count + leaving.Count > 0)
                RemoveAll(gpose ? "GPose began" : "GPose ended", bringBack: true);
            if (!gpose)
            {
                foreach (var held in afterGPose)
                {
                    comeBack.RemoveAll(entry => entry.Name == held.Name);
                    comeBack.Add(held);
                }

                afterGPose.Clear();
            }
        }

        var cutscene = !gpose && (Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent] || Plugin.Condition[ConditionFlag.WatchingCutscene] || Plugin.Condition[ConditionFlag.WatchingCutscene78]);

        // A duty or a fight, with Entwine waiting for it to be over: they are away for so long as well.
        var waits = !gpose && plugin.Configuration.Paused.Length > 0;
        cutscene |= waits;
        if (cutscene != inCutscene)
        {
            inCutscene = cutscene;
            if (cutscene && summoned.Count + leaving.Count > 0)
                RemoveAll(waits ? $"the user is {plugin.Configuration.Paused}" : "a cutscene began", bringBack: true);
        }

        var settled = local != null && !gpose && !cutscene && Plugin.ClientState.IsLoggedIn
                      && !Plugin.Condition[ConditionFlag.BetweenAreas] && !Plugin.Condition[ConditionFlag.BetweenAreas51] && IsDrawn((GameObject*)local.Address);
        if (!settled)
            settledSince = 0;
        else if (settledSince == 0)
            settledSince = tick;

        Mirrors(settled && tick - settledSince >= SettledMs, tick);

        if (comeBack.Count > 0 && GPoseReady && !cutscene && local != null && Plugin.ClientState.IsLoggedIn)
        {
            var back = comeBack.ToArray();
            comeBack.Clear();
            foreach (var (name, mode) in back)
            {
                if (ByName(name) is { } config)
                    Summon(config, mode, "back in GPose", quietly: true);
            }
        }

        if (comeBack.Count > 0 && settled && tick - settledSince >= SettledMs)
        {
            var back = comeBack.ToArray();
            comeBack.Clear();
            foreach (var (name, mode) in back)
            {
                if (ByName(name) is { } config)
                    Summon(config, mode, "back by itself", quietly: true);
            }
        }

        StepLeaving(tick);

        // With none left too: a real player may have the name a companion of a pair's had.
        KeepMirrorSpeeds();
        if (summoned.Count == 0 || local == null)
        {
            heading.Reset();
            mineHold.Reset();
            return;
        }

        var me = local.Position;
        var myFacing = local.Rotation;
        heading.Update(me, myFacing, dt);
        var mine = mineHold.Step(plugin.Deformer.EmoteOf((GameObject*)local.Address), dt);

        scratch.Clear();
        scratch.AddRange(summoned);
        foreach (var companion in scratch)
        {
            var chara = Mine(companion);
            if (chara == null)
            {
                Lost(companion);
                continue;
            }

            var (user, facing, lead, seen) = (me, myFacing, heading, mine);
            var (did, over, began) = ("you did", "yours is over", "you began an emote");
            if (companion.Pair is { } pair)
            {
                if (LeadOf(pair, dt) is not { } owner)
                {
                    Remove(companion, $"{pair.OwnerName} is out of sight", bringBack: false);
                    continue;
                }

                (user, facing, lead, seen) = (owner.Position, owner.Facing, owner.Heading, owner.Seen);
                (did, over, began) = ($"{pair.OwnerName} did", $"{pair.OwnerName}'s is over", $"{pair.OwnerName} began an emote");
                MirrorLineUp(companion, pair, owner.Position, owner.Facing, dt);
            }

            if (!companion.Drawn)
            {
                if (companion.Pair == null && FileHolds(companion, chara, tick))
                {
                    companion.HeldSince = companion.HeldSince == 0 ? tick : companion.HeldSince;
                    continue;
                }

                if (companion.HeldSince != 0)
                {
                    companion.MadeAt += tick - companion.HeldSince;
                    companion.HeldSince = 0;
                }

                if (chara->GameObject.IsReadyToDraw())
                {
                    if (!companion.Posed)
                        chara->Alpha = 0f;
                    chara->GameObject.EnableDraw();
                    companion.Drawn = true;
                    companion.Written = false;
                    companion.DrawnAt = tick;
                    FileLog.Write($"companions: {companion.Name} is drawn after {(tick - companion.MadeAt) / 1000f:F1} s");

                    Appears(companion, chara, tick);
                    BeginLook(companion, tick);
                    if (companion.Pair is { } shown)
                        shown.DrawnAt = tick;
                }
                else if (tick - companion.MadeAt > DrawWithinMs)
                {
                    Problem(companion.Name, "The game did not draw it. Try again in a moment.");
                    Remove(companion, "it was not ready to be drawn within 10 s", bringBack: false);
                }

                continue;
            }

            if (companion.Fade.Busy)
            {
                companion.Fade.Step(tick, !companion.Dress.Busy && !companion.Shape.Busy && !companion.Redrawing && !companion.LookChanged);
                chara->Alpha = companion.Fade.Shows;

                // As it begins to show, so they are where it is by then: it walks along unseen until its look is on.
                if (companion.Fade is { Began: true, Quiet: false })
                    plugin.Bursts?.Add(companion.Steer.Position, BurstHigh, BurstHearts, rings: true, going: false, 0);
            }

            var there = WatchBody(companion, chara, tick);
            if (there)
                companion.Rebuilding = false;
            if (companion.CollectionAgainAt != 0 && tick >= companion.CollectionAgainAt)
            {
                companion.CollectionAgainAt = 0;
                companion.LookChanged = true;
            }

            if (companion.LookChanged && !companion.Redrawing)
            {
                ChangeLook(companion, chara, local.ObjectIndex, tick);
                there &= !companion.Redrawing;
            }

            if (there)
                StepLook(companion, chara, local.ObjectIndex, tick);

            // One whose look is left alone is given none: its clothes are looked at once its body is there for a moment.
            if (there && companion.ClothesDue && !companion.Dress.Busy && tick - companion.DrawnAt > 500)
                WornAnew(companion);

            if (there && !companion.InScene && tick >= companion.SceneRetryAt)
                JoinScene(companion, chara);

            if (companion.Posed)
            {
                PosedWithYou(companion, chara, dt);
                if (companion.Member is { } held)
                    (held.Runtime.GazeAtLocal, held.Runtime.LeansIntoPets, held.Runtime.HandInHand, held.Runtime.HandInHandSide) = (false, false, false, 0);
                if (there)
                {
                    StepFile(companion, chara, ExtraOf(companion), tick);
                    // Once, for its pairs: they are told of it in GPose too, and without its look they see a plain copy of the user.
                    if (companion.SharedLook == null)
                        ReadShared(companion, chara, tick);
                }

                continue;
            }

            if (there)
                Targeting(companion, chara);

            if (there && companion.Pair is { } dressed)
                MirrorLook(companion, dressed, tick);
            else if (there && companion.Pair == null)
                ReadShared(companion, chara, tick);

            var config = companion.Config;
            var picked = !config.Mirrors && Emotes.TryGet(config.Emote, out var chosen) ? chosen : (EmoteChoice?)null;
            var rebuilding = !there && companion.Rebuilding && tick - companion.RedrawAt < RebuildHoldMs;

            // One that takes no part in anything for adults does not do along what a round goes on with, nor stands in it.
            var sitsOut = companion.Member is { Runtime.NoAdult: true } && plugin.Intimate is { State.Active: true };
            var stand = companion.StandIn.Step(config.StandsInMe && !sitsOut && (there || rebuilding), config.Mirrors, picked, Emotes, seen, rebuilding);
            if (stand.Began)
                StandInBegins(companion, chara, user, facing);

            if (config.Mirrors && !sitsOut)
            {
                var stop = companion.Mirror.Step(Emotes, seen, out var play);
                if (play is { } emote)
                    Play(companion, chara, emote, did);
                else if (stop)
                    StopLoop(companion, chara, over);
            }
            else
            {
                companion.Mirror.Reset();
                if (sitsOut && companion is { Loop: not null, LoopPicked: false })
                    StopLoop(companion, chara, "it takes no part in a round");
            }

            if (stand.Play is { } own)
                Play(companion, chara, own, began, fresh: true);

            if (stand.Ended)
                StandInEnds(companion, chara, companion.Rebuilding ? "its body is made anew, and takes too long" : over);

            Move(companion, chara, user, facing, lead, dt, tick);
            Animate(companion, chara, tick);
            TellWalks(companion);
            Extras(companion, chara, there, tick);

            // While an animation has it, its pairs still see it where it came to rest before.
            if (companion.Pair == null && !companion.With.Away && !AskedStay(companion))
            {
                var following = companion.Mode != CompanionMode.Staying && companion.Loop is not { Holds: true } && companion.RiseUntil == 0
                                && !companion.StandIn.Active && !companion.Returning;
                companion.Rest.Step(following, companion.Steer.Position, companion.Steer.Facing, companion.Steer.Speed, user, dt);
            }

            if (companion.Member is { } member)
            {
                member.Runtime.GazeAtLocal = there && !companion.StandIn.Active && !AskedStay(companion) && companion.Loop?.Pose != PoseKind.Sleep
                                             && config.LooksAtMe != CompanionGaze.Never;
            }
        }
    }

    private CompanionConfig? ByName(string name)
    {
        foreach (var config in Config.Companions ?? [])
        {
            if (config.Name == name)
                return config;
        }

        return null;
    }

    private void Problem(string name, string text)
    {
        problems[name] = (text, Environment.TickCount64);
        FileLog.Write($"companions: {name}: {text}");
    }

    /// <summary> Makes the companion beside the user. </summary>
    private bool Summon(CompanionConfig config, CompanionMode? mode, string why, bool quietly = false)
    {
        var name = config.Name;
        if (Find(config) != null)
            return true;

        comeBack.RemoveAll(entry => entry.Name == name);
        FinishLeaving(name, "summoned again");

        if (forget.RemoveAll(entry => entry.Name == name) > 0)
            Looks.Revert(name);
        try
        {
            var local = Plugin.ObjectTable.LocalPlayer;
            if (local == null || !Plugin.ClientState.IsLoggedIn)
            {
                Problem(name, "Log in with a character first.");
                return false;
            }

            if (!Config.Enabled)
            {
                Problem(name, SwitchedOff);
                return false;
            }

            var posed = Plugin.ClientState.IsGPosing;
            if (inCutscene || (posed && !GPoseReady))
            {
                Problem(name, posed ? "GPose is starting: it comes in a moment."
                    : plugin.Configuration.Paused is { Length: > 0 } waits ? $"Entwine waits while you're {waits}: it comes after that." : "Not in a cutscene: it comes once you are back.");
                comeBack.Add((name, mode ?? (config.Follows ? CompanionMode.Following : CompanionMode.Staying)));
                return false;
            }

            if (OwnOut >= CompanionConfig.MaxOut)
            {
                Problem(name, $"{CompanionConfig.MaxOut} companions can be out at once.");
                return false;
            }

            if (NameProblem(config, name) is { Length: > 0 } nameProblem)
            {
                Problem(name, nameProblem);
                return false;
            }

            if (CompanionNames.Same(name, local.Name.TextValue))
            {
                Problem(name, "That is your own character's name.");
                return false;
            }

            if (!bookTried)
                ReadSheets();

            var manager = ClientObjectManager.Instance();
            if (manager == null)
            {
                Problem(name, "The game's list of client objects is not there.");
                return false;
            }

            var id = manager->CreateBattleCharacter();
            if (id == NoSlot)
            {
                Problem(name, "The game made no character: no free slot.");
                return false;
            }

            if (posed && manager->GetObjectByIndex((ushort)id) is var first && first != null && ((GameObject*)first)->ObjectIndex == SkippedInGPose)
            {
                var next = manager->CreateBattleCharacter();
                manager->DeleteObjectByIndex((ushort)id, 0);
                FileLog.Write($"companions: {name}: in GPose the game gave object #{SkippedInGPose}, which posing tools skip; made it in slot {(next == NoSlot ? "none" : next.ToString())} instead");
                id = next;
                if (id == NoSlot)
                {
                    Problem(name, "The game made no character: no free slot.");
                    return false;
                }
            }

            var chara = (Character*)manager->GetObjectByIndex((ushort)id);
            if (chara == null)
            {
                Problem(name, $"The game gave slot {id} but nothing is in it.");
                return false;
            }

            var companion = new Summoned
            {
                Config = config,
                Name = name,
                Slot = (int)id,
                Made = (nint)chara,
                MadeAt = Environment.TickCount64,
                Mode = mode ?? (config.Follows ? CompanionMode.Following : CompanionMode.Staying),
                Posed = posed,
                Quiet = quietly,
            };

            chara->GameObject.SetName(name);
            companion.Named = string.Equals(chara->GameObject.NameString, name, StringComparison.Ordinal);
            companion.ObjectIndex = chara->GameObject.ObjectIndex;
            summoned.Add(companion);
            if (!companion.Named)
                FileLog.Write($"companions: {name}: the game shows its name as \"{chara->GameObject.NameString}\"; it is known by its slot alone");

            var source = (Character*)local.Address;
            chara->CharacterSetup.CopyFromCharacter(source, CharacterSetupContainer.CopyFlags.WeaponHiding);
            chara->CharacterSetup.CopyFromCharacter(chara, CharacterSetupContainer.CopyFlags.None);
            OnItsFeet(chara, name);
            if (companion.Named && !string.Equals(chara->GameObject.NameString, name, StringComparison.Ordinal))
            {
                chara->GameObject.SetName(name);
                companion.Named = string.Equals(chara->GameObject.NameString, name, StringComparison.Ordinal);
            }

            Span<int> taken = stackalloc int[summoned.Count];
            var others = 0;
            foreach (var other in summoned)
            {
                if (!ReferenceEquals(other, companion) && other.Pair == null)
                    taken[others++] = other.Spot;
            }

            companion.Spot = FollowSpots.FirstFree(taken[..others]);
            if (others == 0)
            {
                heading.Reset();
                heading.Update(local.Position, local.Rotation, 0f);
            }

            var spot = FollowSpots.Spot(local.Position, heading.Angle, companion.Spot);
            if (GroundUnder(spot, local.Position.Y, local.Position.Y, local.Position.Y, out var ground))
                spot.Y = ground;
            companion.Steer.Place(spot, local.Rotation);
            Write(companion, chara);

            FileLog.Write($"companions: {name} summoned ({why}) in slot {id}, object #{companion.ObjectIndex}, spot {companion.Spot + 1}, {Describe(companion.Mode)}; waiting to be drawn");
            FileLog.Write($"companions: {name}: to the game it is a {chara->GameObject.ObjectKind} (sub kind {chara->GameObject.SubKind}), entity id {chara->GameObject.EntityId:X8}, id {chara->GameObject.GetGameObjectId().Id:X}, targetable flags 0x{(byte)chara->GameObject.TargetableStatus:X2}");

            if (posed)
            {
                var events = EventFramework.Instance();
                if (events != null)
                    events->EventSceneModule.EventGPoseController.AddCharacterToGPose(chara);
                FileLog.Write($"companions: {name} is made in GPose as object #{companion.ObjectIndex}{(events == null ? ", but the game's GPose list was not there" : " and added to GPose")}; it stands still, for posing tools");
            }

            Looks.AssignCollection(config, companion.ObjectIndex, local.ObjectIndex, out var changed, out var collection);
            NoteCollection(companion, collection, companion.MadeAt);
            if (changed)
                Config.Save();

            problems.Remove(name);
            return true;
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine could not summon a companion.");
            Problem(name, $"Summoning failed: {e.Message}");
            if (Find(config) is { } half)
                Remove(half, "summoning failed", bringBack: false);
            return false;
        }
    }

    /// <summary> A companion as the log names it: a pair's with whose it is. </summary>
    private static string Called(Summoned companion) => companion.Pair is { } pair ? $"{companion.Name} ({pair.OwnerName}'s companion)" : companion.Name;

    private static string Describe(CompanionMode mode) => mode switch
    {
        CompanionMode.Following => "following",
        CompanionMode.Coming => "coming",
        _ => "staying",
    };

    /// <summary> Dismisses a companion by name: one that is out, or one that was about to come back. </summary>
    private void Dismiss(string name, string why)
    {
        comeBack.RemoveAll(entry => entry.Name == name);
        afterGPose.RemoveAll(entry => entry.Name == name);
        lastTold.Remove(name);
        foreach (var companion in summoned)
        {
            if (companion.Name == name)
            {
                Leave(companion, why);
                return;
            }
        }
    }

    private void RemoveAll(string why, bool bringBack)
    {
        scratch.Clear();
        scratch.AddRange(summoned);
        foreach (var companion in scratch)
            Remove(companion, why, bringBack);
        FinishLeaving(null, why);
    }

    /// <summary> It is drawn from now on: it fades in with the game's own effect for a minion and a burst of hearts. Quiet for one that comes back by itself. </summary>
    private void Appears(Summoned companion, Character* chara, long tick)
    {
        if (companion.Posed)
            return;

        // The pairs' companions round here all come at once after a zone change: quiet then too.
        var quiet = companion.Quiet || (companion.Pair != null && (settledSince == 0 || tick - settledSince < PairsQuietMs));
        companion.Fade.Comes(tick, quiet);
        chara->Alpha = 0f;
        if (quiet)
            return;

        plugin.Vfx?.Spawn(Appearing.ComesEffect, companion.Steer.Position, 1f, Appearing.ComesSeconds);
    }

    /// <summary> How far above its feet a companion's hearts come from, in metres, and how many there are. </summary>
    private const float BurstHigh = 0.85f;
    private const int BurstHearts = 10;

    /// <summary> How long after the user came to stand in the world the pairs' companions come quietly, in milliseconds. </summary>
    private const long PairsQuietMs = 10_000;

    /// <summary> Sends a companion away: it leaves the scene and the window at once, and its body fades out where it stands. Where that cannot be, it is gone at once. </summary>
    private void Leave(Summoned companion, string why)
    {
        var chara = Mine(companion);
        if (chara == null || !companion.Drawn || companion.Posed || companion.Redrawing || inGPose || inCutscene || disposing || !IsDrawn(&chara->GameObject)
            || Plugin.Condition[ConditionFlag.BetweenAreas] || Plugin.Condition[ConditionFlag.BetweenAreas51])
        {
            Remove(companion, why, bringBack: false);
            return;
        }

        if (!summoned.Remove(companion))
            return;

        LeaveScene(companion);
        Untarget(companion, chara);

        // It stands still from here on: its legs do too.
        if (companion.Loop == null && companion.Shown != Gait.Idle)
        {
            companion.Shown = Gait.Idle;
            SetBase(companion, chara, 0);
        }

        chara->GameObject.TargetableStatus &= ~ObjectTargetableFlags.IsTargetable;
        var tick = Environment.TickCount64;
        (companion.LeftAt, companion.LeftWhy) = (tick, why);

        // An animation has it: in the scene no more it would stand in the user as it fades, so it goes at once.
        companion.Fade.Goes(companion.With.On ? tick - Appearing.GoneAt : tick);
        leaving.Add(companion);

        var feet = companion.Steer.Position;
        plugin.Vfx?.Spawn(Appearing.GoesEffect, feet, 1f, Appearing.GoesSeconds);
        plugin.Bursts?.Add(feet, BurstHigh, BurstHearts, rings: true, going: true, Appearing.GoesBurst);
    }

    /// <summary> Every tick: the bodies of those sent away show less and less, and are taken away. </summary>
    private void StepLeaving(long tick)
    {
        for (var i = leaving.Count - 1; i >= 0; i--)
        {
            var companion = leaving[i];
            var chara = Mine(companion);
            var gone = companion.Fade.Step(tick, dressed: true) || tick - companion.LeftAt > Appearing.GoneAtMost
                       || Plugin.Condition[ConditionFlag.BetweenAreas] || Plugin.Condition[ConditionFlag.BetweenAreas51];
            if (gone || chara == null || !IsDrawn(&chara->GameObject))
            {
                leaving.RemoveAt(i);
                TakeAway(companion, companion.LeftWhy, bringBack: false);
                continue;
            }

            chara->Alpha = companion.Fade.Shows;
        }
    }

    /// <summary> Those on their way out are gone now: the one of this name, or all for null. </summary>
    private void FinishLeaving(string? name, string why)
    {
        for (var i = leaving.Count - 1; i >= 0; i--)
        {
            var companion = leaving[i];
            if (name != null && companion.Name != name)
                continue;

            leaving.RemoveAt(i);
            TakeAway(companion, $"{companion.LeftWhy}; {why}", bringBack: false);
        }
    }

    /// <summary> Takes a companion away, if it is still the one that was made. </summary>
    private void Remove(Summoned companion, string why, bool bringBack)
    {
        if (!summoned.Remove(companion))
            return;

        LeaveScene(companion);
        TakeAway(companion, why, bringBack);
    }

    /// <summary> Deletes the body of one that is on no list any more, and tells the plugins that dressed it. </summary>
    private void TakeAway(Summoned companion, string why, bool bringBack)
    {
        if (companion.Pair == null && companion.Config.CollectionAssigned && Mine(companion) != null)
        {
            Looks.ReleaseCollection(companion.Config, companion.ObjectIndex);
            Config.Save();
        }

        try
        {
            lock (plugin.Deformer.Gate)
            {
                var manager = ClientObjectManager.Instance();
                var body = Mine(companion);
                var still = manager != null && body != null;
                if (still)
                {
                    Untarget(companion, body);
                    manager->DeleteObjectByIndex((ushort)companion.Slot, 0);
                }

                FileLog.Write($"companions: {Called(companion)} removed after {(Environment.TickCount64 - companion.MadeAt) / 1000f:F0} s ({why}){(still ? string.Empty : "; the game had taken it away already")}");
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine could not remove a companion.");
            FileLog.Write($"companions: {companion.Name} could not be removed: {e.Message}");
        }

        Gone(companion, bringBack);
    }

    /// <summary> The game took a companion away by itself: a zone change that was not announced, or anything else. </summary>
    private void Lost(Summoned companion)
    {
        if (!summoned.Remove(companion))
            return;

        LeaveScene(companion);
        var tick = Environment.TickCount64;
        FileLog.Write($"companions: the game took {Called(companion)} away by itself after {(tick - companion.MadeAt) / 1000f:F0} s");

        if (!lost.TryGetValue(companion.Name, out var times))
            lost[companion.Name] = times = new List<long>();
        times.RemoveAll(at => tick - at > 60_000);
        times.Add(tick);
        if (companion.Pair is { } pair)
        {
            if (times.Count >= 3)
                pair.HeldBack = true;
            Gone(companion, bringBack: false);
            return;
        }

        if (companion.Posed)
        {
            FileLog.Write($"companions: {Called(companion)} was taken away in GPose (a posing tool or the game); it comes back once GPose is over");
            Gone(companion, bringBack: false);
            if (!disposed)
            {
                afterGPose.RemoveAll(entry => entry.Name == companion.Name);
                afterGPose.Add((companion.Name, companion.Mode));
            }

            return;
        }

        // The user's own come back by themselves after a zone change; a pair's comes back as its owner's word says.
        var stays = companion.Pair == null;
        var again = stays && times.Count < 3;
        if (stays && !again)
            Problem(companion.Name, "The game keeps taking it away here, so it stays away. Summon it again somewhere else.");

        Gone(companion, again);
    }

    /// <summary> After a companion is gone: the plugins that dressed it are told, and it is noted to come back if it is to. </summary>
    private void Gone(Summoned companion, bool bringBack)
    {
        ExtrasGone(companion);
        companion.Slot = -1;
        companion.Made = 0;
        companion.Member = null;
        companion.Targeted = false;
        companion.Aimed = false;
        companion.StandIn.Reset();

        if (companion.CustomizeProfile is { } profile)
            Looks.DropProfile(companion.Name, profile);
        companion.CustomizeProfile = null;
        if (companion.GlamourerApplied)
        {
            companion.GlamourerApplied = false;
            forget.RemoveAll(entry => entry.Name == companion.Name);
            if (disposing)
                Looks.Revert(companion.Name);
            else
                forget.Add((companion.Name, Environment.TickCount64 + ForgetAfterMs));
        }

        if (companion.Pair is { } pair)
        {
            MirrorGone(pair);
            return;
        }

        if (bringBack && !disposed)
        {
            comeBack.RemoveAll(entry => entry.Name == companion.Name);

            var mode = companion.Mode == CompanionMode.Coming ? (companion.Config.Follows ? CompanionMode.Following : CompanionMode.Staying) : companion.Mode;
            comeBack.Add((companion.Name, mode));
        }
    }

    public void Dispose()
    {
        Plugin.ClientState.TerritoryChanged -= OnTerritoryChanged;
        Plugin.ClientState.Logout -= OnLogout;
        comeBack.Clear();
        disposing = true;
        try
        {
            RemoveAll("Entwine unloads", bringBack: false);

            foreach (var (name, _) in forget)
                Looks.Revert(name);
            forget.Clear();
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine could not take its companions away while unloading.");
        }

        guard.Dispose();
        disposed = true;
    }

    private void OnTerritoryChanged(uint territory)
    {
        try
        {
            heading.Reset();
            settledSince = 0;
            heldBack.Clear();
            FinishLeaving(null, "zone change");
            lastTold.Clear();
            if (summoned.Count == 0)
                return;

            FileLog.Write($"companions: zone changed with {summoned.Count} out");
            scratch.Clear();
            scratch.AddRange(summoned);
            foreach (var companion in scratch)
                Remove(companion, companion.Pair is { } pair ? $"zone change; it comes back when {pair.OwnerName} is in sight and it is still out" : "zone change",
                    bringBack: companion.Pair == null);
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine's companions failed on a zone change.");
            summoned.Clear();
            leaving.Clear();
        }
    }

    private void OnLogout(int type, int code)
    {
        try
        {
            comeBack.Clear();
            RemoveAll("logged out", bringBack: false);
            lost.Clear();
            lastTold.Clear();
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine's companions failed on logging out.");
            summoned.Clear();
            leaving.Clear();
        }
    }

    /// <summary> The character in a companion's slot, if it is still the one made here: the same place in memory and still under the companion's name. </summary>
    private static Character* Mine(Summoned companion)
    {
        var manager = ClientObjectManager.Instance();
        if (manager == null || companion.Slot < 0 || companion.Made == 0)
            return null;

        var there = manager->GetObjectByIndex((ushort)companion.Slot);
        if (there == null || (nint)there != companion.Made)
            return null;

        return !companion.Named || string.Equals(there->GameObject.NameString, companion.Name, StringComparison.Ordinal) ? there : null;
    }

    private static bool IsDrawn(GameObject* actor)
        => actor != null && actor->DrawObject != null && actor->RenderFlags == VisibilityFlags.None;

    /// <summary> A look is wanted from scratch: what it wears and its body, each a moment after the body appeared. </summary>
    private static void BeginLook(Summoned companion, long tick, long settle = LookPlan.SettleMs)
    {
        BeginDress(companion, tick, settle);
        BeginShape(companion, tick, settle);
    }

    private static void BeginDress(Summoned companion, long tick, long settle)
    {
        companion.Worn = (companion.Config.Look, companion.Config.Design);
        if (companion.Config.Look == CompanionLook.Leave)
            companion.Dress.Nothing();
        else
            companion.Dress.Begin(tick, settle);
    }

    private static void BeginShape(Summoned companion, long tick, long settle)
    {
        companion.Shaped = (companion.Config.Profile, companion.Config.ProfileId);
        if (companion.Config.Profile == CompanionProfile.Leave && companion.CustomizeProfile == null)
            companion.Shape.Nothing();
        else
            companion.Shape.Begin(tick, settle);
    }

    /// <summary> Its look was changed while it is out, or is to be tried again. </summary>
    private void ChangeLook(Summoned companion, Character* chara, int userIndex, long tick)
    {
        var config = companion.Config;
        // The look can stay "from a file" while another file was picked, or the one before could not be read: all of it is done anew then.
        var again = companion.LookAgain || (ExtraOf(companion).File is { } file
            && (config.Look != CompanionLook.File || file.Path != config.LookFile || file.Problem.Length > 0));
        companion.LookChanged = false;
        companion.LookAgain = false;

        var dress = again || companion.Worn != (config.Look, config.Design);
        var shape = again || companion.Shaped != (config.Profile, config.ProfileId);
        if (dress && config.Look == CompanionLook.Leave && companion.GlamourerApplied)
        {
            companion.GlamourerApplied = false;
            Looks.Revert(companion.Name);
        }

        var redraw = Looks.AssignCollection(config, companion.ObjectIndex, userIndex, out var changed, out var collection);
        redraw |= FileChanged(companion, again);
        if (again)
            companion.CollectionTries = 0;
        NoteCollection(companion, collection, tick);
        if (changed)
            Config.Save();

        if (dress)
            BeginDress(companion, tick, redraw ? LookPlan.SettleMs : 0);
        if (shape)
            BeginShape(companion, tick, redraw ? LookPlan.SettleMs : 0);

        if (redraw)
            Redraw(companion, chara, "its collection changed", tick);
    }

    /// <summary> Keeps what Penumbra said to the companion's collection: fine, or why not, for its row. </summary>
    private static void NoteCollection(Summoned companion, LookResult collection, long tick)
    {
        companion.CollectionProblem = collection.Outcome is LookOutcome.Failed or LookOutcome.NotReady ? collection.Problem : string.Empty;
        companion.CollectionAgainAt = 0;
        if (collection.Outcome == LookOutcome.NotReady && companion.CollectionTries < 3)
        {
            companion.CollectionTries++;
            companion.CollectionAgainAt = tick + 700;
            FileLog.Write($"companions: {companion.Name}: its collection is asked for again in a moment (try {companion.CollectionTries + 1} of 4)");
        }
    }

    /// <summary> Takes the companion's body away, to be made anew as soon as the game is ready to: <see cref="WatchBody"/> brings it back. </summary>
    private static void Redraw(Summoned companion, Character* chara, string why, long tick)
    {
        if (companion.Redrawing)
            return;

        chara->GameObject.DisableDraw();
        companion.Redrawing = true;
        companion.Rebuilding = true;
        companion.RedrawOurs = true;
        companion.RedrawAt = tick;
        companion.RedrawWhy = why;
        FileLog.Write($"companions: {companion.Name} is drawn again: {why}");
    }

    /// <summary> Keeps an eye on the companion's body, and finishes every redraw. </summary>
    private bool WatchBody(Summoned companion, Character* chara, long tick)
    {
        var obj = &chara->GameObject;
        var hidden = (obj->RenderFlags & VisibilityFlags.Model) != 0;
        if (!companion.Redrawing)
        {
            var gone = obj->DrawObject == null;
            if (!hidden && (!gone || tick - companion.DrawnAt < 1000))
                return !gone && obj->RenderFlags == VisibilityFlags.None;

            if (!gone)
                obj->DisableDraw();

            companion.Redrawing = true;
            companion.Rebuilding = true;
            companion.RedrawOurs = false;
            companion.RedrawAt = tick;
            var everyone = EveryoneRedrawn();
            companion.RedrawWhy = everyone ? "every character was redrawn" : "asked for from outside";
            if (companion.RedrawNotes < 20)
            {
                companion.RedrawNotes++;
                FileLog.Write($"companions: {companion.Name}: a redraw was asked for from outside (render flags 0x{(ulong)obj->RenderFlags:X})"
                              + (everyone ? "; your own character is redrawn in the same moment, so every character was: Penumbra's \"Redraw All\" (its button, or /penumbra redraw); \"/penumbra redraw self\" redraws only your own" : string.Empty)
                              + $"; its body {(gone ? "was taken away already" : "is taken away by Entwine, as the game does not do that for a character made here")}; it keeps what it was doing meanwhile");
            }

            return false;
        }

        if (obj->DrawObject == null)
        {
            if (!obj->IsReadyToDraw() || hidden)
            {
                if (tick - companion.RedrawAt > DrawWithinMs && companion.Note.Length == 0)
                {
                    companion.Note = "The game does not draw it again. Dismiss it and summon it anew.";
                    FileLog.Write($"companions: {companion.Name}: not drawn again within 10 s (render flags 0x{(ulong)obj->RenderFlags:X})");
                }

                return false;
            }

            obj->EnableDraw();
        }
        else if (hidden)
        {
            return false;
        }

        companion.Redrawing = false;
        companion.DrawnAt = tick;
        var storm = !companion.Dress.Redrawn(tick) | !companion.Shape.Redrawn(tick);
        if (companion.RedrawNotes < 20 || companion.RedrawOurs)
            FileLog.Write($"companions: {companion.Name} is drawn again after {tick - companion.RedrawAt} ms ({companion.RedrawWhy}); its look goes on again{(storm ? ", but not by itself any more: it is drawn again and again" : string.Empty)}");
        if (companion.Note.StartsWith("The game does not draw it again", StringComparison.Ordinal))
            companion.Note = string.Empty;

        SetBase(companion, chara, companion.Loop is { } playing ? playing.Main : LegsFor(companion.Shown));
        return false;
    }

    /// <summary> For the log: the user's own character is hidden for a redraw, or without a body, in the same moment as a companion. </summary>
    private static bool EveryoneRedrawn()
    {
        var local = Plugin.ObjectTable.LocalPlayer;
        if (local == null)
            return false;

        var me = (GameObject*)local.Address;
        return me != null && (me->DrawObject == null || (me->RenderFlags & VisibilityFlags.Model) != 0);
    }

    /// <summary> One step of putting its look on: a try when one is due, a redraw when a look stayed locked. </summary>
    private void StepLook(Summoned companion, Character* chara, int userIndex, long tick)
    {
        switch (companion.Dress.Next(tick))
        {
            case LookStep.Apply:
                if (FileWaits(companion, companion.Dress))
                    break;
                var worn = FileDress(companion, out var applied) ?? Looks.Dress(companion.Config, companion.ObjectIndex, userIndex, companion.Dress.Fresh, out applied);
                companion.GlamourerApplied |= applied;
                companion.Dress.Report(worn, tick);
                if (worn.Outcome == LookOutcome.Done)
                    WornAnew(companion);
                Told(companion, "what it wears", companion.Dress, worn);
                break;

            case LookStep.Redraw:
                Redraw(companion, chara, "Glamourer kept its look locked, and a new body opens that", tick);
                companion.Dress.RedrawBegun();
                return;
        }

        switch (companion.Shape.Next(tick))
        {
            case LookStep.Apply:
                if (FileWaits(companion, companion.Shape))
                    break;
                var shaped = FileShape(companion) ?? Looks.Shape(companion.Config, companion.ObjectIndex, userIndex, ref companion.CustomizeProfile, companion.Shape.Fresh);
                companion.Shape.Report(shaped, tick);
                Told(companion, "its body shape", companion.Shape, shaped);
                break;

            case LookStep.Redraw:
                Redraw(companion, chara, "Customize+ did not take its profile, and may with a new body", tick);
                companion.Shape.RedrawBegun();
                break;
        }
    }

    /// <summary> Tells the log what became of a try that was refused: tried again, or given up. </summary>
    private static void Told(Summoned companion, string what, LookPlan plan, LookResult result)
    {
        if (result.Outcome is LookOutcome.Done or LookOutcome.Away)
        {
            if (plan.Refusals > 0)
                FileLog.Write($"companions: {companion.Name}: {what} is on after {plan.Refusals} refusal{(plan.Refusals == 1 ? string.Empty : "s")}");
            return;
        }

        FileLog.Write(plan.Failed
            ? $"companions: {companion.Name}: {what} could not be put on, and is left: {result.Problem} It says so on its line, with \"Try again\"."
            : plan.Next(long.MaxValue) == LookStep.Redraw
                ? $"companions: {companion.Name}: {what} was refused {plan.Refusals} times ({result.Problem}); it is drawn again once, which opens such a lock"
                : $"companions: {companion.Name}: {what} was refused ({result.Problem}); tried again in {LookPlan.RetryMs} ms");
    }

    /// <summary> Lets the companion be the game's target while that is allowed, and keeps it out of the game's targeting otherwise. </summary>
    private void Targeting(Summoned companion, Character* chara)
    {
        if (companion.TargetFailed)
            return;

        try
        {
            var obj = &chara->GameObject;
            var condition = Plugin.Condition;
            var allowed = CompanionTargets.Allowed(Config.CompanionsTargetable, !Config.CompanionsTargetable || guard.Stands(), condition[ConditionFlag.InCombat],
                condition[ConditionFlag.BoundByDuty] || condition[ConditionFlag.BoundByDuty56] || condition[ConditionFlag.BoundByDuty95], Plugin.ClientState.IsPvPExcludingDen, inGPose || inCutscene);
            var flags = obj->TargetableStatus;
            if ((flags & ObjectTargetableFlags.IsTargetable) != 0 != allowed)
            {
                obj->TargetableStatus = allowed ? flags | ObjectTargetableFlags.IsTargetable : flags & ~ObjectTargetableFlags.IsTargetable;
                if (!allowed)
                    Untarget(companion, chara);
                if (companion.TargetNotes < 4)
                {
                    companion.TargetNotes++;
                    FileLog.Write($"companions: {companion.Name}: {(allowed ? "can be targeted" : "kept out of the game's targeting")} (flags 0x{(byte)flags:X2} -> 0x{(byte)obj->TargetableStatus:X2})");
                }
            }

            var system = TargetSystem.Instance();
            var aimed = system != null && system->Target == obj;
            if (aimed && !allowed)
                Untarget(companion, chara);
            else if (aimed && !companion.Aimed && companion.Pair == null && !companion.Targeted)
                Select(companion);
            companion.Aimed = aimed && allowed;
        }
        catch (Exception e)
        {
            companion.TargetFailed = true;
            Plugin.Log.Warning(e, "Entwine could not see to whether a companion can be targeted.");
            FileLog.Write($"companions: {companion.Name}: seeing to whether it can be targeted failed: {e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary> Whether the character at that address is a companion, or one on its way out. </summary>
    private bool IsCompanionBody(nint address) => summoned.Exists(c => c.Made == address) || leaving.Exists(c => c.Made == address);

    /// <summary> Whether the game's id is that of a companion, or of one on its way out. </summary>
    private bool IsCompanionId(ulong id) => summoned.Exists(c => CompanionTargets.IdOf(c.ObjectIndex) == id) || leaving.Exists(c => CompanionTargets.IdOf(c.ObjectIndex) == id);

    /// <summary> Picks the companion in Entwine, or lets it go when it is picked already; one at a time. </summary>
    private void Select(Summoned companion)
    {
        var picked = !companion.Targeted;
        foreach (var other in summoned)
        {
            if (other.Targeted && !ReferenceEquals(other, companion))
            {
                other.Targeted = false;
                FileLog.Write($"companions: {other.Name} is not picked any more");
            }
        }

        companion.Targeted = picked;
        FileLog.Write(picked
            ? $"companions: {companion.Name} is picked in Entwine: the emote wheel plays for it"
            : $"companions: {companion.Name} is not picked any more");
    }

    /// <summary> Before a companion is removed: whatever of the game's targeting points at it is cleared. </summary>
    private static void Untarget(Summoned companion, Character* chara)
    {
        try
        {
            var obj = &chara->GameObject;
            var system = TargetSystem.Instance();
            if (system == null)
                return;

            var cleared = false;
            if (system->Target == obj)
            {
                Plugin.Targets.Target = null;
                cleared = true;
            }

            if (system->SoftTarget == obj)
            {
                Plugin.Targets.SoftTarget = null;
                cleared = true;
            }

            if (system->FocusTarget == obj)
            {
                Plugin.Targets.FocusTarget = null;
                cleared = true;
            }

            if (system->MouseOverTarget == obj)
                Plugin.Targets.MouseOverTarget = null;
            if (system->MouseOverNameplateTarget == obj)
                Plugin.Targets.MouseOverNameplateTarget = null;
            if (system->PreviousTarget == obj)
                Plugin.Targets.PreviousTarget = null;

            if (cleared)
                FileLog.Write($"companions: {companion.Name} was your target; the target is cleared before it goes");
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Entwine could not clear the target before removing a companion.");
        }
    }

    private void JoinScene(Summoned companion, Character* chara)
    {
        if (companion.Pair is { } pair)
        {
            JoinSceneAsMirror(companion, pair);
            return;
        }

        var deformer = plugin.Deformer;
        var actor = Plugin.ObjectTable.CreateObjectReference((nint)chara) ?? Plugin.ObjectTable[companion.ObjectIndex];
        if (actor == null)
        {
            companion.SceneRetryAt = Environment.TickCount64 + 1000;
            return;
        }

        lock (deformer.Gate)
            Config.SetupFor(companion.Name);

        var member = deformer.AddCompanion(actor);
        if (member == null)
        {
            companion.Note = "The scene is full, so it takes no part.";
            companion.SceneRetryAt = Environment.TickCount64 + 2000;
            return;
        }

        companion.Note = string.Empty;
        companion.InScene = true;
        companion.Member = member;

        deformer.Refresh();
    }

    private void LeaveScene(Summoned companion)
    {
        if (!companion.InScene)
            return;

        companion.InScene = false;
        if (companion.Pair != null)
        {
            plugin.Deformer.ForgetLink(companion.ObjectIndex);
            companion.Member = null;
            return;
        }

        if (companion.Member is { } member)
            member.Runtime.GazeAtLocal = false;
        companion.Member = null;
        plugin.Deformer.RemoveCompanion(companion.Name);
    }

    /// <summary> The user began an emote and this companion stands in them for it. </summary>
    private void StandInBegins(Summoned companion, Character* chara, Vector3 user, float userFacing)
    {
        if (!companion.Returning && companion.Steer.Position != user)
            companion.StoodAt = companion.Steer.Position;
        companion.Returning = false;

        companion.Waiting = null;
        if (companion.Loop != null && !companion.Config.Mirrors)
            StopLoop(companion, chara, "it stands in you now", rise: false);
        companion.Steer.Place(user, userFacing);
        if (companion.Loop == null && companion.Shown != Gait.Idle)
        {
            companion.Shown = Gait.Idle;
            SetBase(companion, chara, 0);
        }

        Write(companion, chara);
        FileLog.Write(companion.Pair is { } pair
            ? $"companions: {Called(companion)} stands in {pair.OwnerName} for their emote: put at {user.X:F2} {user.Y:F2} {user.Z:F2}, facing {userFacing:F3}, exactly as they are here"
            : $"companions: {companion.Name} stands in you for your emote: put at {user.X:F2} {user.Y:F2} {user.Z:F2}, facing {userFacing:F3}, exactly as you are");
    }

    /// <summary> The user's emote is over: the companion steps back out, to its spot, or to where it stood when it stays. </summary>
    private void StandInEnds(Summoned companion, Character* chara, string why)
    {
        if (!companion.Config.Mirrors && companion.Loop != null)
            StopLoop(companion, chara, why);

        companion.Steer.Rouse();
        companion.Returning = companion.Mode == CompanionMode.Staying;
        FileLog.Write(companion.Pair is { } pair
            ? $"companions: {Called(companion)} steps out of {pair.OwnerName} again"
            : $"companions: {companion.Name} steps out of you again, back to {(companion.Returning ? "where it stood" : "its spot")}");
    }

    private readonly Dictionary<string, (CompanionLineUp Ask, long At)> lineUpAsks = new(StringComparer.Ordinal);

    /// <summary> Line up asks this companion to stand on the user's spot (moved by the offset), this far on its way there. </summary>
    public void AskLineUp(string name, in CompanionLineUp ask) => lineUpAsks[name] = (ask, Environment.TickCount64);

    /// <summary> While Line up asks it to: the companion eased from where it stood onto its spot by the user, and true. </summary>
    private bool LinedUp(Summoned companion, Character* chara, float dt)
    {
        var asked = lineUpAsks.TryGetValue(companion.Name, out var said) && Environment.TickCount64 - said.At < 250 && said.Ask.Weight > 0f
                    && float.IsFinite(said.Ask.Spot.X) && float.IsFinite(said.Ask.Spot.Y) && float.IsFinite(said.Ask.Spot.Z) && float.IsFinite(said.Ask.Facing);
        var steer = companion.Steer;
        if (!asked)
        {
            lineUpAsks.Remove(companion.Name);
            if (!companion.LinedUp)
            {
                companion.LineRamp = 1f;
                return false;
            }

            var back = LineUpMath.CompanionBack(companion.LineLast.Weight, dt);
            companion.LineLast = companion.LineLast with { Weight = back };
            if (back > 0f)
            {
                var (at, turn) = LineUpMath.CompanionStep(companion.LineFrom, companion.LineFromFacing, companion.LineLast.Spot, companion.LineLast.Facing, back);
                steer.Place(at, turn);
                Write(companion, chara);
                return true;
            }

            companion.LinedUp = false;
            steer.Place(companion.LineFrom, companion.LineFromFacing);
            Write(companion, chara);
            steer.Rouse();
            FileLog.Write($"companions: {companion.Name} is no longer lined up with you");
            return true;
        }

        if (!companion.LinedUp)
        {
            (companion.LinedUp, companion.LineFrom, companion.LineFromFacing) = (true, steer.Position, steer.Facing);
            FileLog.Write(FormattableString.Invariant($"companions: {companion.Name} is lined up with you (from {steer.Position.X:F2} {steer.Position.Y:F2} {steer.Position.Z:F2})"));
        }

        companion.LineRamp = MathF.Min(1f, companion.LineRamp + dt / LineUpState.EaseTime);
        companion.LineLast = said.Ask with { Weight = MathF.Min(said.Ask.Weight, LineUpMath.Ease(companion.LineRamp)) };
        var (spot, facing) = LineUpMath.CompanionStep(companion.LineFrom, companion.LineFromFacing, said.Ask.Spot, said.Ask.Facing, companion.LineLast.Weight);
        if (steer.Position != spot || steer.Facing != Steering.Wrap(facing) || !companion.Written)
        {
            steer.Place(spot, facing);
            Write(companion, chara);
        }

        return true;
    }

    /// <summary> An animation plays on the user and this companion: it stands where they stand until nobody is asked for (empty), and then goes back where it stood. Not timed: one long frame,
    /// as of a redraw, would take it off that spot in the middle. </summary>
    public void AskWithYou(string name) => WithYouNow = name;

    /// <summary> The companion that is asked to stand with the user now; empty for none. </summary>
    internal string WithYouNow { get; private set; } = string.Empty;

    /// <summary> This companion dances along with the user where it stands: it stays on that spot and faces the same way until nobody is asked for (empty), and then goes on with what it did. </summary>
    public void AskStay(string name) => StayNow = name;

    /// <summary> The companion that is asked to stay where it is now; empty for none. </summary>
    internal string StayNow { get; private set; } = string.Empty;

    /// <summary> And these play an animation without the user: each stays on its spot until it is no longer among them. Said every frame while there are any. </summary>
    public void AskStand(IReadOnlyList<string> names)
    {
        Standing.Clear();
        Standing.AddRange(names);
    }

    internal List<string> Standing { get; } = new();

    private bool AskedStay(Summoned companion) => companion.Pair == null && (companion.Name == StayNow || Standing.Contains(companion.Name));

    private bool AskedWithYou(Summoned companion) => companion.Pair == null && companion.Name == WithYouNow;

    /// <summary> A companion is made after somebody as they are at that moment, and one who sits on a chair is drawn before their place and below it. It has no chair, and stands: only what shoes raise
    /// it by stays. </summary>
    private static void OnItsFeet(Character* chara, string name)
    {
        var (off, mode) = (DrawnOff(&chara->GameObject), chara->Mode);
        var up = Math.Clamp(off.Y, 0f, LinkEngine.LiftMost);
        var sits = Vector3.Distance(off, new Vector3(0f, up, 0f)) > 1e-3f;
        if (sits)
            chara->GameObject.SetDrawOffset(0f, up, 0f);
        if (mode is not (CharacterModes.None or CharacterModes.Normal))
            chara->SetMode(CharacterModes.Normal, 0);
        else if (!sits)
            return;
        FileLog.Write(FormattableString.Invariant($"companions: {name} was made after somebody who sits or plays an emote (drawn {off.X:F2} {off.Y:F2} {off.Z:F2} off their place, in mode {mode}): it stands on its own feet"));
    }

    /// <summary> How far off its place somebody is drawn, in metres: by shoes, for one. </summary>
    private static Vector3 DrawnOff(GameObject* actor) => actor != null && (Vector3)actor->DrawOffset is var off && float.IsFinite(off.X + off.Y + off.Z) ? off : Vector3.Zero;

    /// <summary> Further than this from their place, in metres, nobody is drawn who is only sat down by the game. </summary>
    private const float DrawnOffMost = 3f;

    /// <summary> Where the game draws the user, given their place: shoes raise them, and one who sits on a chair or a bench has their place on the seat but is drawn before it, on the floor. </summary>
    private static Vector3 DrawnAt(GameObject* actor, Vector3 place)
        => actor != null && actor->DrawObject != null && (Vector3)actor->DrawObject->Object.Position is var at && Vector3.Distance(at, place) < DrawnOffMost ? at : place;

    /// <summary> By the animation that plays it stands on its own feet. </summary>
    private bool OnFeet(Summoned companion)
    {
        lock (plugin.Deformer.Gate)
            return plugin.Deformer.Anims.OnFeet(companion.Name);
    }

    /// <summary> While an animation plays on the two: the companion eased onto the user's spot, or back from it, and true. </summary>
    private bool StandsWithYou(Summoned companion, Character* chara, Vector3 user, float userFacing, float dt)
    {
        var (with, steer) = (companion.With, companion.Steer);
        var asked = AskedWithYou(companion);

        // Looked at all the time, so it is known before it is needed.
        var own = companion.Shift.Step(chara->GameObject.Position, chara->DrawObject != null ? chara->DrawObject->Object.Position : new Vector3(float.NaN), DrawnOff(&chara->GameObject));
        if (!asked && !with.Away)
            return false;

        if (asked)
        {
            // The animation is laid on both as they are drawn, so that is where the two have to meet; the ground is as far under the user as their shoes raise them.
            var me = (GameObject*)(Plugin.ObjectTable.LocalPlayer?.Address ?? 0);
            var drawn = DrawnAt(me, user);
            if (!with.On)
                companion.ToldWhere = false;
            else if (!companion.ToldWhere && with.There && companion.Shift.Known)
            {
                companion.ToldWhere = true;
                var apart = steer.Position + own - drawn;
                FileLog.Write(FormattableString.Invariant($"companions: {companion.Name} is drawn {new Vector2(apart.X, apart.Z).Length() * 100f:F1} cm beside you and {apart.Y * 100f:F1} cm above you{(OnFeet(companion) ? ", on its own feet" : string.Empty)}; it is drawn {own.X:F2} {own.Y:F2} {own.Z:F2} off its place{(companion.Shift.Beyond != Vector3.Zero ? ", which the game does not say" : string.Empty)}"));
            }

            var shoes = Math.Clamp(DrawnOff(me).Y, 0f, LinkEngine.LiftMost);
            user = new Vector3(drawn.X - own.X, with.Height(drawn.Y - shoes, drawn.Y, own.Y, OnFeet(companion), dt), drawn.Z - own.Z);
        }

        if (asked && !with.Away && companion.LinedUp)
        {
            // It was lined up: from here on its own place is where it stood before that.
            var (at, turn) = (steer.Position, steer.Facing);
            steer.Place(companion.LineFrom, companion.LineFromFacing);
            with.Step(true, steer, user, userFacing, 0f);
            steer.Place(at, turn);
            with.Rejoin(steer);
            companion.LinedUp = false;
        }

        // The user began an emote of their own, for which it stands in them: that has it now.
        if (!asked && companion.StandIn.Active)
        {
            if (Vector3.Distance(with.Home, user) > 0.05f)
                companion.StoodAt = with.Home;
            with.Forget();
            return false;
        }

        // The user walked off with it (Configuration.AnimWalks): it goes on from here, and is not put back where they came from.
        if (!asked && with.On && companion.Mode != CompanionMode.Staying && Vector3.Distance(with.Home, user) > WithYou.Leaps)
        {
            with.Forget();
            steer.Rouse();
            return false;
        }

        // A line-up that begins meanwhile does not wait for it: that is gone to once this lets go of it.
        companion.LineRamp = 0f;
        var (was, before, facingBefore) = (with.On, steer.Position, steer.Facing);
        with.Step(asked, steer, user, userFacing, dt);
        if (with.On != was)
        {
            FileLog.Write(with.On
                ? FormattableString.Invariant($"companions: {companion.Name} is put where you stand, for an animation (from {with.Home.X:F2} {with.Home.Y:F2} {with.Home.Z:F2})")
                : $"companions: {companion.Name} goes back to where it stood");
        }

        if (steer.Position != before || steer.Facing != facingBefore || !companion.Written)
            Write(companion, chara);
        return true;
    }

    /// <summary> The same in group pose, where a companion stands still for posing tools: it is put there once, and after that they may move it. It goes back only if none of them did. </summary>
    private void PosedWithYou(Summoned companion, Character* chara, float dt)
    {
        var (with, steer) = (companion.With, companion.Steer);
        if (AskedWithYou(companion))
        {
            var (at, facing) = plugin.Deformer.Anims.Spot;
            if (!float.IsFinite(at.X) || plugin.Deformer.Find(plugin.Deformer.LocalName) is not { Present: true } me)
                return;

            // That is where the user's copy is drawn, and the ground is as far under it as their shoes raise it. Its place says nothing: a tool that moves it leaves that behind.
            var first = !with.On;
            if (!with.Pose(steer, at, facing, me.Runtime.Lift, DrawnOff(&chara->GameObject).Y, OnFeet(companion), MovedByTool(companion, chara), dt))
                return;

            Write(companion, chara);
            if (first)
                FileLog.Write($"companions: {companion.Name} is put where you stand in GPose, for an animation; posing tools may move it from there");
        }
        else if (with.On)
        {
            Vector3 now = chara->GameObject.Position;
            var moved = Vector3.Distance(now, steer.Position) > 0.02f;
            with.Forget();
            if (moved)
            {
                // Its place is where a tool put it: the next animation brings it back there, and not onto the user's spot.
                steer.Place(now, chara->GameObject.Rotation);
                return;
            }

            steer.Place(with.Home, with.HomeFacing);
            Write(companion, chara);
        }
    }

    /// <summary> A posing tool has put it somewhere else: its place, or only what is drawn of it. </summary>
    private static bool MovedByTool(Summoned companion, Character* chara)
    {
        Vector3 now = chara->GameObject.Position;
        if (Vector3.Distance(now, companion.Steer.Position) > 0.02f)
            return true;

        // Where the last step saw it: no body has its editor between steps. Its height is left out: that is drawn a frame later than it is written.
        now += (Vector3)chara->GameObject.DrawOffset;
        return companion.Member is { Present: true, Runtime: { LastSize: > 0f, LastGameRoot: var drawn } } && Vector2.Distance(new(drawn.X, drawn.Z), new(now.X, now.Z)) > 0.02f;
    }

    private void Move(Summoned companion, Character* chara, Vector3 user, float userFacing, Heading heading, float dt, long tick)
    {
        var steer = companion.Steer;

        if (StandsWithYou(companion, chara, user, userFacing, dt))
            return;

        if (LinedUp(companion, chara, dt))
            return;

        if (companion.StandIn.Active)
        {
            if (steer.Position != user || steer.Facing != Steering.Wrap(userFacing) || !companion.Written)
            {
                steer.Place(user, userFacing);
                Write(companion, chara);
            }

            return;
        }

        var before = steer.Position;
        var facingBefore = steer.Facing;

        if (companion.RiseUntil != 0 && tick >= companion.RiseUntil)
        {
            companion.RiseUntil = 0;
            if (companion.Loop == null && companion.Shown == Gait.Idle && steer.Gait == Gait.Idle)
                chara->Timeline.TimelineSequencer.PlayTimeline(legs.Idle);
        }

        var held = companion.Loop is { Holds: true } || companion.RiseUntil != 0 || AskedStay(companion);
        if (companion.Pair is { } pair)
        {
            MirrorMotion.Step(steer, heading, pair.State, user, userFacing, dt, held);
            if (steer.Teleported)
                FileLog.Write($"companions: {companion.Name} ({pair.OwnerName}'s) was too far from where it belongs and is put there");
        }
        else if (held)
        {
            steer.Stay(dt);
        }
        else if (companion.Mode == CompanionMode.Staying && companion.Returning)
        {
            steer.Follow(companion.StoodAt, user, steer.Facing, dt, faces: companion.Config.LooksAtMe != CompanionGaze.Never);
            if (steer.Arrived || steer.Teleported)
                companion.Returning = false;
        }
        else if (companion.Mode == CompanionMode.Staying)
        {
            steer.Stay(dt);
        }
        else
        {
            companion.Returning = false;
            FollowStep(companion, user, userFacing, heading, dt);
            if (steer.Teleported)
                FileLog.Write($"companions: {companion.Name} was too far behind and is put on its spot");

            if (companion.Mode == CompanionMode.Coming && steer.Arrived)
            {
                companion.Mode = companion.Config.Follows ? CompanionMode.Following : CompanionMode.Staying;
                FileLog.Write($"companions: {companion.Name} is here and {(companion.Config.Follows ? "follows you again" : "stays")}");
            }
        }

        var moved = steer.Position != before;
        if (moved)
        {
            var from = steer.Teleported ? user.Y : steer.Position.Y;
            var found = GroundUnder(steer.Position, from, from, user.Y, out var ground) || GroundUnder(steer.Position, user.Y, from, user.Y, out ground);
            var height = found ? ground : user.Y;
            steer.SetHeight(steer.Teleported ? height : Ground.Ease(steer.Position.Y, height, dt));
        }

        if (moved || steer.Facing != facingBefore || !companion.Written)
            Write(companion, chara);
    }

    /// <summary> Puts the companion where its steering says. </summary>
    private static void Write(Summoned companion, Character* chara)
    {
        var position = companion.Steer.Position;
        var facing = companion.Steer.Facing;
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z) || !float.IsFinite(facing))
            return;

        chara->GameObject.DefaultPosition = position;
        chara->GameObject.DefaultRotation = facing;
        if (companion.Drawn)
        {
            chara->GameObject.SetPosition(position.X, position.Y, position.Z);
            chara->GameObject.SetRotation(facing);
        }
        else
        {
            chara->GameObject.Position = position;
            chara->GameObject.Rotation = facing;
        }

        companion.Written = true;
    }

    /// <summary> The height to stand at under a point, looked for straight down from a little above a height: the ground, or a thing on it (<see cref="Ground.Under"/>). </summary>
    private static bool GroundUnder(Vector3 at, float fromHeight, float feet, float user, out float ground)
    {
        var found = Ground.Under(Windows.ActInput.SolidRay, at, fromHeight, feet, user);
        ground = found ?? 0f;
        return found != null;
    }

    /// <summary> True while the companion's steering walks it, or its legs still show a walk: a place it is put on (Line up, standing in) is no walk. </summary>
    internal static bool Walks(Steering steer, Gait shown) => steer.Gait != Gait.Idle || shown != Gait.Idle;

    /// <summary> Tells the scene whether the companion walks, for intimate mode's pace: from its steering, not from how far it moved. </summary>
    private void TellWalks(Summoned companion)
    {
        var member = companion.Member ?? (companion.Pair != null && companion.InScene ? plugin.Deformer.Find(companion.Name) : null);
        member?.Steered(Walks(companion.Steer, companion.Shown));
    }

    /// <summary> Shows the animation that fits how the companion moves. </summary>
    private void Animate(Summoned companion, Character* chara, long tick)
    {
        var gait = companion.Steer.Gait;
        if (gait != Gait.Idle && companion.Loop != null)
            StopLoop(companion, chara, "it has to move");

        if (gait != companion.Shown)
        {
            companion.Shown = gait;
            if (companion.Loop == null)
            {
                var id = LegsFor(gait);
                SetBase(companion, chara, id);
                Expect(companion, id != 0 ? id : legs.Idle, gait.ToString().ToLowerInvariant(), tick);
            }
        }

        if (gait == Gait.Idle && companion.Waiting is { } waiting && companion.Loop == null)
        {
            companion.Waiting = null;
            Play(companion, chara, waiting, "it stands now", companion.WaitingPicked);
        }

        if (companion.CheckAt != 0 && tick >= companion.CheckAt)
        {
            companion.CheckAt = 0;
            var shown = chara->Timeline.TimelineSequencer.TimelineIds[0];

            var ok = shown == companion.CheckFor || companion.CheckFor == legs.Idle;
            if (companion.Checks < (ok ? 8 : 30))
            {
                companion.Checks++;
                FileLog.Write($"companions: {companion.Name}: asked for {companion.CheckWhat} (animation {companion.CheckFor}); its base animation shows {shown}{(ok ? string.Empty : ", which is not it")}");
            }
        }
    }

    private static void Expect(Summoned companion, ushort id, string what, long tick)
    {
        companion.CheckAt = tick + 400;
        companion.CheckFor = id;
        companion.CheckWhat = what;
    }

    /// <summary> Sets the animation a character's body plays underneath everything else; 0 gives it back to the game, which then plays its idle. </summary>
    private void SetBase(Summoned companion, Character* chara, ushort id, ushort leadIn = 0)
    {
        if (id != 0)
        {
            if (!companion.ModeKnown && chara->Mode != CharacterModes.AnimLock)
            {
                companion.ModeKnown = true;
                companion.Mode0 = chara->Mode;
                companion.ModeParam0 = chara->ModeParam;
            }

            chara->SetMode(CharacterModes.AnimLock, 0);
            chara->Timeline.BaseOverride = id;
            chara->Timeline.TimelineSequencer.PlayTimeline(leadIn != 0 ? leadIn : id);
        }
        else
        {
            chara->Timeline.BaseOverride = 0;
            if (companion.ModeKnown)
            {
                chara->Mode = companion.Mode0;
                chara->ModeParam = companion.ModeParam0;
            }

            chara->Timeline.TimelineSequencer.PlayTimeline(leadIn != 0 ? leadIn : legs.Idle);
        }
    }

    private ushort LegsFor(Gait gait) => gait switch
    {
        Gait.Walk => legs.Walk,
        Gait.Run => legs.Run,
        Gait.Sprint => legs.Sprint,
        _ => 0,
    };

    /// <summary> Plays an emote or a pose on a companion: one that is over by itself on top of what it does. </summary>
    private void Play(Summoned companion, Character* chara, EmoteChoice emote, string why, bool picked = false, bool fresh = false)
    {
        if (!companion.Drawn || companion.Redrawing)
            return;

        if (emote.StandsUp)
        {
            if (companion.Loop == null && companion.Waiting == null)
                FileLog.Write($"companions: {companion.Name} is told to stand, and stands already ({why})");
            StopLoop(companion, chara, $"told to stand; {why}");
            return;
        }

        if (!emote.Loops)
        {
            chara->Timeline.TimelineSequencer.PlayTimeline(emote.Main);
            if (picked)
                (companion.OnceId, companion.OnceSerial) = (emote.Id, unchecked((byte)(companion.OnceSerial + 1)));
            FileLog.Write($"companions: {companion.Name} plays {emote.Name} (animation {emote.Main}; {why})");
            return;
        }

        if (!fresh && companion.Loop is { } playing && playing.Id == emote.Id)
        {
            companion.LoopPicked |= picked;
            return;
        }

        if (companion.Steer.Gait != Gait.Idle)
        {
            if (companion.Waiting is { } waiting && waiting.Id == emote.Id)
            {
                companion.WaitingPicked |= picked;
                return;
            }

            companion.Waiting = emote;
            companion.WaitingPicked = picked;
            FileLog.Write($"companions: {companion.Name} is on the move, so {emote.Name} waits until it stands ({why})");
            return;
        }

        companion.Waiting = null;
        companion.Loop = emote;
        companion.LoopPicked = picked;
        companion.RiseUntil = 0;
        SetBase(companion, chara, emote.Main, emote.Intro);
        FileLog.Write($"companions: {companion.Name} plays {emote.Name} {(emote.Holds ? "and stays put until it is told to stand or it is stopped" : "until it moves or is stopped")} (animation {emote.Main}{(emote.Intro != 0 ? $", led in by {emote.Intro}" : string.Empty)}; {why})");
    }

    private void StopLoop(Summoned companion, Character* chara, string why, bool rise = true)
    {
        if (companion.Loop == null)
        {
            companion.Waiting = null;
            companion.WaitingPicked = false;
        }

        if (companion.Loop is not { } emote)
            return;

        companion.Loop = null;
        companion.LoopPicked = false;
        var gait = companion.Steer.Gait;
        companion.Shown = gait;

        var rises = rise && emote.Outro != 0 && gait == Gait.Idle;
        SetBase(companion, chara, LegsFor(gait), rises ? emote.Outro : (ushort)0);
        if (rises)
            companion.RiseUntil = Environment.TickCount64 + (emote.Pose == PoseKind.Sleep ? 2400 : 1500);

        FileLog.Write($"companions: {companion.Name} stops {emote.Name}{(rises ? $" and gets up (animation {emote.Outro})" : string.Empty)} ({why})");
    }

    /// <summary> Reads the emotes and the animations of walking and running from the game's sheets, once. </summary>
    private void ReadSheets()
    {
        bookTried = true;
        try
        {
            var rows = new List<EmoteEntry>();
            foreach (var emote in Plugin.Data.GetExcelSheet<Emote>())
            {
                var animations = new EmoteAnimation[emote.ActionTimeline.Count];
                for (var i = 0; i < animations.Length; i++)
                {
                    var timeline = emote.ActionTimeline[i];
                    animations[i] = timeline.RowId == 0 || timeline.RowId > ushort.MaxValue || !timeline.IsValid
                        ? new EmoteAnimation(0, string.Empty, false)
                        : new EmoteAnimation((ushort)timeline.RowId, timeline.Value.Key.ToString(), timeline.Value.Pause);
                }

                var hasCommand = emote.TextCommand.RowId != 0 && emote.TextCommand.IsValid;
                rows.Add(new EmoteEntry(emote.RowId, emote.Name.ToString(), hasCommand, emote.EmoteMode.RowId, animations));
            }

            book = EmoteBook.Build(rows);
            var poses = new List<string>();
            foreach (var group in book.Poses)
                poses.Add($"{group.Title} 1 to {group.Poses.Count}");
            FileLog.Write($"companions: poses to play: {(poses.Count > 0 ? string.Join(", ", poses) : "none found in the game's sheets")}");

            var found = legs;
            foreach (var timeline in Plugin.Data.GetExcelSheet<ActionTimeline>())
            {
                if (timeline.RowId > 200)
                    break;

                switch (timeline.Key.ToString())
                {
                    case "normal/idle": found.Idle = (ushort)timeline.RowId; break;
                    case "normal/walk": found.Walk = (ushort)timeline.RowId; break;
                    case "normal/run": found.Run = (ushort)timeline.RowId; break;
                    case "normal/sprint": found.Sprint = (ushort)timeline.RowId; break;
                }
            }

            legs = found;
            FileLog.Write($"companions: {book.Choices.Count} emotes to play; animations: idle {legs.Idle}, walk {legs.Walk}, run {legs.Run}, sprint {legs.Sprint}");
        }
        catch (Exception e)
        {
            book = EmoteBook.Empty;
            Plugin.Log.Warning(e, "Entwine could not read the emotes for companions.");
            FileLog.Write($"companions: the emotes could not be read, so there are none to pick: {e.GetType().Name}: {e.Message}");
        }
    }
}
