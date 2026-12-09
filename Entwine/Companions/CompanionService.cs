using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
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
/// <param name="LookProblem"> Why a look could not be put on it, in words; empty when all is well. </param>
/// <param name="Targeted"> It is the user's target in the game. </param>
/// <param name="Seated"> It sits or lies, and stays put until it is told to stand. </param>
/// <param name="StandingIn"> It stands in the user for an emote right now. </param>
internal readonly record struct CompanionView(bool Out, bool ComingBack, bool Drawn, CompanionMode Mode, bool Looping, string Note,
    string LookProblem = "", bool Targeted = false, bool Seated = false, bool StandingIn = false);

/// <summary>
/// The user's companions: characters made on this computer alone that are summoned beside the user, follow them
/// around, and take part in the scene like anybody else. The game's server is told nothing; only the user's pairs in
/// Entwine see them, through Entwine's own pairing (see CompanionService.Pairs), and the user sees theirs.
///
/// Each is a character in one of the game's client-only slots, made the way Brio makes its GPose actors (such a
/// character lives outside GPose too). The game removes these on a zone change, so the ones that were out are
/// summoned again once the new zone is there; they are taken away for GPose and for
/// cutscenes, which use the same slots, and brought back after; and they go on logging out and when Entwine unloads.
/// Only a character that was made here, and is still the one in its slot under its own name, is ever deleted.
///
/// A companion's look is put on through Glamourer, Penumbra and Customize+ until it is on (see <see cref="LookPlan"/>),
/// and every redraw of its body is seen and finished here (see <see cref="WatchBody"/>). It can be targeted like any
/// character, looks at the user when it is set to (the link engine turns its head, see Deform.Gaze), plays emotes
/// and the game's poses, and can stand exactly in the user's place for an emote (see <see cref="StandIn"/>).
///
/// Everything here runs on the game's main thread; the windows ask through <see cref="Ask"/> and it happens in the
/// next <see cref="Tick"/>. Only the companion is ever moved, animated or written to, never the user's own character;
/// the one thing of the user's that is ever set is their target, when they press a companion's Target button.
/// </summary>
internal sealed unsafe partial class CompanionService : IDisposable
{
    private const uint NoSlot = 0xFFFFFFFF;

    /// <summary> A companion that is not ready to be drawn after this long is taken away again. </summary>
    private const long DrawWithinMs = 10_000;

    /// <summary> How long the user's character has to stand drawn in the world before companions are brought back. </summary>
    private const long SettledMs = 1500;

    /// <summary> How long after a companion went Glamourer is told to forget the look it was given. </summary>
    private const long ForgetAfterMs = 150;

    /// <summary>
    /// How long, at the most, a companion standing in the user stays so while its body is made anew, in milliseconds:
    /// a redraw takes a fraction of a second (seen: 0.2 to 0.45 s).
    /// </summary>
    private const long RebuildHoldMs = 3000;

    /// <summary> One summoned companion. </summary>
    private sealed class Summoned
    {
        public required CompanionConfig Config;
        public required string Name;

        // The slot in the game's list of client-only objects and the character in it as it was made. A slot that
        // holds something else by now, or a character under another name, is not ours any more and is left alone.
        public int Slot = -1;
        public nint Made;
        public int ObjectIndex;
        public long MadeAt;

        // Whether the character reads back the name it was given: then its name tells it from another in its slot.
        public bool Named = true;

        // How the game had it stand before the first animation was set by hand, to give that back.
        public bool ModeKnown;
        public CharacterModes Mode0 = CharacterModes.Normal;
        public byte ModeParam0;

        public bool Drawn;
        public long DrawnAt;
        public bool LookChanged;
        public bool GlamourerApplied;
        public Guid? CustomizeProfile;

        // Being drawn again: by Entwine itself, or because somebody else asked (Penumbra, for Glamourer or a changed mod).
        // Rebuilding lasts until the body is there again: no end of what it was doing meanwhile (see StandIn.Step).
        public bool Redrawing;
        public bool Rebuilding;
        public bool RedrawOurs;
        public long RedrawAt;
        public string RedrawWhy = string.Empty;
        public int RedrawNotes;

        // Putting its look on until it is on: what it wears through Glamourer, its body through Customize+, and
        // what Penumbra said to its collection.
        public readonly LookPlan Dress = new();
        public readonly LookPlan Shape = new();
        public string CollectionProblem = string.Empty;

        // A collection Penumbra could not take because it did not see the companion yet is asked for again, a few times.
        public long CollectionAgainAt;
        public int CollectionTries;

        // The look and the body shape that were last asked for, to tell which of them a change in the window is about.
        public (CompanionLook Look, Guid Design) Worn;
        public (CompanionProfile Profile, Guid Id) Shaped;
        public bool LookAgain;

        public bool InScene;
        public long SceneRetryAt;
        public SceneMember? Member;

        // Being the user's target: what was told to the log so far, and whether it is the target right now.
        public bool Targeted;
        public bool TargetTold;
        public int TargetNotes;
        public bool TargetFailed;

        // Standing in the user for an emote: where it stood before, to go back to.
        public readonly StandIn StandIn = new();
        public Vector3 StoodAt;
        public bool Returning;

        // Lined up with the user (Line up): where it stood and faced when that began, to ease from and back to, and
        // the last thing Line up asked of it.
        public bool LinedUp;
        public Vector3 LineFrom;
        public float LineFromFacing;
        public CompanionLineUp LineLast;

        // Getting up out of a pose: it stays where it is until this moment.
        public long RiseUntil;

        public int Spot;
        public CompanionMode Mode;
        public readonly Steering Steer = new();
        public bool Written;

        // The animation its legs were last told to play, and the looping emote it plays, if any.
        public Gait Shown = Gait.Idle;
        public EmoteChoice? Loop;

        // A looping emote asked for while it was on the move: it begins once it stands.
        public EmoteChoice? Waiting;
        public readonly EmoteMirror Mirror = new();

        // Looking back a moment after an animation was asked for, to tell the log whether the game took it.
        public long CheckAt;
        public ushort CheckFor;
        public string CheckWhat = string.Empty;
        public int Checks;

        public string Note = string.Empty;

        // Only for a pair's companion: whose it is, what its owner's plugin says about it, and how it is shown here.
        public PairMirror? Pair;

        // Only for the user's own: what its pairs are told it plays and how it looks. A looping emote or one waiting to
        // begin that was picked for it (not copied from the user), and the last emote that is over by itself that was
        // picked, with a number that goes up each time. Its look as the game draws it, read now and then.
        public bool LoopPicked;
        public bool WaitingPicked;
        public uint OnceId;
        public byte OnceSerial;
        public GameLook? SharedLook;
        public long LookReadAt;

        // Only for the user's own: where it came to rest while following, as its pairs are told (see RestSpot), and
        // how long it has stood still where it stands now.
        public readonly RestSpot Rest = new();

        // Only for the user's own: its exact look as Glamourer has it, as its pairs are told, the look box it goes
        // in, and what was told to the log about it.
        public string? SharedState;
        public ulong SharedStateHash, PendingStateHash;
        public int LookSlot = -1;
        public string StateSaid = string.Empty;
    }

    private readonly Plugin plugin;
    private readonly List<Summoned> summoned = new();
    private readonly List<(string Name, CompanionMode Mode)> comeBack = new();
    private readonly Dictionary<string, (string Text, long At)> problems = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<long>> lost = new(StringComparer.Ordinal);
    private readonly Queue<Action> asked = new();
    private readonly Heading heading = new();
    private readonly LoopHold mineHold = new();
    private readonly List<Summoned> scratch = new();

    // Companions that went and whose look Glamourer still remembers, with the moment it is to forget it.
    private readonly List<(string Name, long At)> forget = new();

    private long lastTicks;
    private long settledSince;
    private bool inGPose;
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
        Plugin.ClientState.TerritoryChanged += OnTerritoryChanged;
        Plugin.ClientState.Logout += OnLogout;
    }

    private Configuration Config => plugin.Configuration;

    // ---- for the windows ----

    /// <summary> How many of the user's own companions are out, or on their way back. A pair's companion is not counted. </summary>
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
                    LookProblem(companion), companion.Targeted, companion.Loop is { Holds: true }, companion.StandIn.Active);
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

    /// <summary> The emotes a companion can play, by name. Empty until the game's sheets could be read. </summary>
    public EmoteBook Emotes
    {
        get
        {
            if (!bookTried)
                ReadSheets();

            return book ?? EmoteBook.Empty;
        }
    }

    /// <summary> Has something done on the game's main thread, in the next tick. Safe from any thread. </summary>
    public void Ask(Action what)
    {
        lock (asked)
            asked.Enqueue(what);
    }

    public void AskSummon(CompanionConfig config) => Ask(() => Summon(config, null, "asked"));

    public void AskDismiss(string name) => Ask(() => Dismiss(name, "dismissed by hand"));

    /// <summary> "Stay here" and "Come here": whichever fits what it is doing. </summary>
    public void AskStayOrCome(CompanionConfig config) => Ask(() =>
    {
        if (Find(config) is not { } companion)
            return;

        // Told to come, one that sits or lies gets up first.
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

    /// <summary> Picks a companion in Entwine, or lets it go when it is picked already. Never the game's target. </summary>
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
            FileLog.Write($"companions: {config.Name} deleted; its parts stay saved under its name");
        }
    });

    /// <summary> Makes a new companion under a ready-made name. Null when no more can be saved. </summary>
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

        var made = new CompanionConfig { Name = CompanionNames.Suggest(taken) };
        Config.Companions = new List<CompanionConfig>(list) { made };

        // Its parts, saved under its name like any character set up by hand.
        lock (plugin.Deformer.Gate)
            Config.SetupFor(made.Name);
        Config.Save();
        FileLog.Write($"companions: new companion {made.Name}");
        return made;
    }

    /// <summary> What keeps a companion from taking this name, in words for the window; empty when it may. </summary>
    public string NameProblem(CompanionConfig config, string name)
    {
        var problem = CompanionNames.Problem(name);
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

    /// <summary> Gives a companion that is not out another name; its parts move along with it. False when it may not have it. </summary>
    public bool Rename(CompanionConfig config, string name)
    {
        if (Find(config) != null || NameProblem(config, name).Length > 0 || name == config.Name)
            return false;

        var old = config.Name;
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

    // ---- every frame ----

    /// <summary> Every frame on the game's main thread. Never lets an error reach the game. </summary>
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
            }
        }
    }

    private void Upkeep(float dt)
    {
        var tick = Environment.TickCount64;
        var local = Plugin.ObjectTable.LocalPlayer;

        // A new frame: where the pairs' characters are is looked up anew.
        frame++;

        // The pets that landed since the last frame, each on the companion it landed on (see CompanionService.Extras).
        TakePets(tick);

        // What Glamourer remembers of companions that went is put back a moment after they went, once Glamourer no
        // longer counts them among the characters that are there.
        for (var i = forget.Count - 1; i >= 0; i--)
        {
            if (tick < forget[i].At)
                continue;

            var name = forget[i].Name;
            forget.RemoveAt(i);
            Looks.Revert(name);
        }

        // GPose and cutscenes use the same slots: companions make room, and come back after.
        var gpose = Plugin.ClientState.IsGPosing;
        if (gpose != inGPose)
        {
            inGPose = gpose;
            if (gpose && summoned.Count > 0)
                RemoveAll("GPose began", bringBack: true);
        }

        var cutscene = Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent] || Plugin.Condition[ConditionFlag.WatchingCutscene] || Plugin.Condition[ConditionFlag.WatchingCutscene78];
        if (cutscene != inCutscene)
        {
            inCutscene = cutscene;
            if (cutscene && summoned.Count > 0)
                RemoveAll("a cutscene began", bringBack: true);
        }

        // The user stands drawn in the world, and has for a moment: the time to bring companions back.
        var settled = local != null && !gpose && !cutscene && Plugin.ClientState.IsLoggedIn
                      && !Plugin.Condition[ConditionFlag.BetweenAreas] && !Plugin.Condition[ConditionFlag.BetweenAreas51] && IsDrawn((GameObject*)local.Address);
        if (!settled)
            settledSince = 0;
        else if (settledSince == 0)
            settledSince = tick;

        // The pairs' companions: which are to be here, and what they do, as their owners' plugins say.
        Mirrors(settled && tick - settledSince >= SettledMs, tick);

        if (comeBack.Count > 0 && settled && tick - settledSince >= SettledMs)
        {
            var back = comeBack.ToArray();
            comeBack.Clear();
            foreach (var (name, mode) in back)
            {
                if (ByName(name) is { } config)
                    Summon(config, mode, "back by itself");
            }
        }

        if (summoned.Count == 0 || local == null)
        {
            heading.Reset();
            mineHold.Reset();
            return;
        }

        var me = local.Position;
        var myFacing = local.Rotation;
        heading.Update(me, myFacing, dt);
        // What the user plays, a held pose kept through the moments the game does not show it (see LoopHold): a
        // companion that copies it neither stops nor starts it again at every flicker.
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

            // Whom it follows and copies: the user, or for a pair's companion its owner's character here, which has to
            // be in sight. A pair's companion is never there without its owner.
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
            }

            if (!companion.Drawn)
            {
                if (chara->GameObject.IsReadyToDraw())
                {
                    chara->GameObject.EnableDraw();
                    companion.Drawn = true;
                    companion.Written = false;
                    companion.DrawnAt = tick;
                    FileLog.Write($"companions: {companion.Name} is drawn after {(tick - companion.MadeAt) / 1000f:F1} s");

                    // Its look goes on a moment after the body appeared: Glamourer and Customize+ work on a body that is there.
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

            if (there && !companion.InScene && tick >= companion.SceneRetryAt)
                JoinScene(companion, chara);

            if (there)
                Targeting(companion, chara);

            if (there && companion.Pair is { } dressed)
                MirrorLook(companion, dressed, tick);
            else if (there && companion.Pair == null)
                ReadShared(companion, chara, tick);

            // Standing in the user for an emote: there from the frame the user's emote begins, playing its own from the start.
            // Its body made anew meanwhile (a redraw, by whoever) is no end of it: it stays, and plays on.
            var config = companion.Config;
            var picked = !config.Mirrors && Emotes.TryGet(config.Emote, out var chosen) ? chosen : (EmoteChoice?)null;
            var rebuilding = !there && companion.Rebuilding && tick - companion.RedrawAt < RebuildHoldMs;
            var stand = companion.StandIn.Step(config.StandsInMe && (there || rebuilding), config.Mirrors, picked, Emotes, seen, rebuilding);
            if (stand.Began)
                StandInBegins(companion, chara, user, facing);

            if (config.Mirrors)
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
            }

            if (stand.Play is { } own)
                Play(companion, chara, own, began, fresh: true);

            if (stand.Ended)
                StandInEnds(companion, chara, companion.Rebuilding ? "its body is made anew, and takes too long" : over);

            Move(companion, chara, user, facing, lead, dt, tick);
            Animate(companion, chara, tick);
            Extras(companion, chara, there, tick);

            // Where one of the user's own came to rest while following: what its pairs are told, so it stands exactly
            // there on their screens too.
            if (companion.Pair == null)
            {
                var following = companion.Mode != CompanionMode.Staying && companion.Loop is not { Holds: true } && companion.RiseUntil == 0
                                && !companion.StandIn.Active && !companion.Returning;
                companion.Rest.Step(following, companion.Steer.Position, companion.Steer.Facing, companion.Steer.Speed, user, dt);
            }

            // It looks at the user when it is set to; not from inside them, and not asleep.
            if (companion.Member is { } member)
            {
                member.Runtime.GazeAtLocal = there && !companion.StandIn.Active && companion.Loop?.Pose != PoseKind.Sleep
                                             && (config.LooksAtMe == CompanionGaze.Always || (config.LooksAtMe == CompanionGaze.WhenTargeted && companion.Targeted));
            }
        }
    }

    // ---- summoning and dismissing ----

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

    /// <summary> Makes the companion beside the user. False when it could not be. </summary>
    private bool Summon(CompanionConfig config, CompanionMode? mode, string why)
    {
        var name = config.Name;
        if (Find(config) != null)
            return true;

        comeBack.RemoveAll(entry => entry.Name == name);

        // Summoned again before Glamourer was told to forget its last look: it forgets it now, so the new body
        // starts from the game's own.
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

            if (Plugin.ClientState.IsGPosing || inCutscene)
            {
                Problem(name, "Not in GPose or a cutscene: it comes once you are back.");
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
            };

            // Its own name first, which is what Glamourer and Penumbra know it by, and what tells it from anything
            // else that may come to sit in its slot. From here on it is on the list, so whatever fails below, it is
            // taken away again.
            chara->GameObject.SetName(name);
            companion.Named = string.Equals(chara->GameObject.NameString, name, StringComparison.Ordinal);
            companion.ObjectIndex = chara->GameObject.ObjectIndex;
            summoned.Add(companion);
            if (!companion.Named)
                FileLog.Write($"companions: {name}: the game shows its name as \"{chara->GameObject.NameString}\"; it is known by its slot alone");

            // As Brio does: the look from the user's character, then once more from itself, which Penumbra and
            // Glamourer need.
            var source = (Character*)local.Address;
            chara->CharacterSetup.CopyFromCharacter(source, CharacterSetupContainer.CopyFlags.WeaponHiding);
            chara->CharacterSetup.CopyFromCharacter(chara, CharacterSetupContainer.CopyFlags.None);
            if (companion.Named && !string.Equals(chara->GameObject.NameString, name, StringComparison.Ordinal))
            {
                // The copy brought a name along: its own again.
                chara->GameObject.SetName(name);
                companion.Named = string.Equals(chara->GameObject.NameString, name, StringComparison.Ordinal);
            }



            // On its own spot beside the user, on the ground. A pair's companion keeps a spot by its own owner.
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
                // Nobody was following: the way the user heads starts from the way they face now.
                heading.Reset();
                heading.Update(local.Position, local.Rotation, 0f);
            }

            var spot = FollowSpots.Spot(local.Position, heading.Angle, companion.Spot);
            if (GroundUnder(spot, local.Position.Y, out var ground))
                spot.Y = ground;
            companion.Steer.Place(spot, local.Rotation);
            Write(companion, chara);

            FileLog.Write($"companions: {name} summoned ({why}) in slot {id}, object #{companion.ObjectIndex}, spot {companion.Spot + 1}, {Describe(companion.Mode)}; waiting to be drawn");
            FileLog.Write($"companions: {name}: to the game it is a {chara->GameObject.ObjectKind} (sub kind {chara->GameObject.SubKind}), entity id {chara->GameObject.EntityId:X8}, id {chara->GameObject.GetGameObjectId().Id:X}, targetable flags 0x{(byte)chara->GameObject.TargetableStatus:X2}");

            // Its collection before it is drawn, so it is drawn with it.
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
        foreach (var companion in summoned)
        {
            if (companion.Name == name)
            {
                Remove(companion, why, bringBack: false);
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
    }

    /// <summary> Takes a companion away, if it is still the one that was made. </summary>
    private void Remove(Summoned companion, string why, bool bringBack)
    {
        if (!summoned.Remove(companion))
            return;

        LeaveScene(companion);
        try
        {
            // The deformer reads characters in the render hook: it waits the moment this takes.
            lock (plugin.Deformer.Gate)
            {
                var manager = ClientObjectManager.Instance();
                var body = Mine(companion);
                var still = manager != null && body != null;
                if (still)
                {
                    // Nothing of the game's targeting is to point at a character that is about to be gone.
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

        // A companion that keeps being taken away is left away: something is wrong where the user is.
        if (!lost.TryGetValue(companion.Name, out var times))
            lost[companion.Name] = times = new List<long>();
        times.RemoveAll(at => tick - at > 60_000);
        times.Add(tick);
        if (companion.Pair is { } pair)
        {
            // A pair's companion is asked for again by its owner's word, unless the game keeps taking it away here.
            if (times.Count >= 3)
                pair.HeldBack = true;
            Gone(companion, bringBack: false);
            return;
        }

        var again = companion.Config.StaysThroughZones && times.Count < 3;
        if (companion.Config.StaysThroughZones && !again)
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
        companion.StandIn.Reset();

        // What dressed it is tidied up: the temporary Customize+ profile goes now, and Glamourer forgets the look it
        // was given a moment later, when it no longer counts the companion among the characters that are there. Told
        // while it still does, Glamourer locks the look to wait for a redraw that never comes.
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

        // A pair's companion leaves the list of those shown; it comes back when its owner's word says it is still out.
        if (companion.Pair is { } pair)
        {
            MirrorGone(pair);
            return;
        }

        if (bringBack && !disposed)
        {
            comeBack.RemoveAll(entry => entry.Name == companion.Name);

            // On its way to the user when it went, it is with them when it is back.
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

            // Nothing waits for a later frame any more: what Glamourer was still to forget, it forgets now.
            foreach (var (name, _) in forget)
                Looks.Revert(name);
            forget.Clear();
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine could not take its companions away while unloading.");
        }

        disposed = true;
    }

    // A zone change empties the game's client-only slots by itself (Brio relies on that too). Whoever is to stay
    // with the user is summoned again once the new zone is there.
    private void OnTerritoryChanged(uint territory)
    {
        try
        {
            heading.Reset();
            settledSince = 0;
            heldBack.Clear();
            if (summoned.Count == 0)
                return;

            FileLog.Write($"companions: zone changed with {summoned.Count} out");
            scratch.Clear();
            scratch.AddRange(summoned);
            foreach (var companion in scratch)
                Remove(companion, companion.Pair is { } pair ? $"zone change; it comes back when {pair.OwnerName} is in sight and it is still out" : "zone change",
                    bringBack: companion.Pair == null && companion.Config.StaysThroughZones);
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine's companions failed on a zone change.");
            summoned.Clear();
        }
    }

    private void OnLogout(int type, int code)
    {
        try
        {
            comeBack.Clear();
            RemoveAll("logged out", bringBack: false);
            lost.Clear();
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Entwine's companions failed on logging out.");
            summoned.Clear();
        }
    }

    /// <summary>
    /// The character in a companion's slot, if it is still the one made here: the same place in memory and still
    /// under the companion's name. Null when the slot is empty or holds another; such a character is never touched.
    /// </summary>
    private static Character* Mine(Summoned companion)
    {
        var manager = ClientObjectManager.Instance();
        if (manager == null || companion.Slot < 0 || companion.Made == 0)
            return null;

        var there = manager->GetObjectByIndex((ushort)companion.Slot);
        if (there == null || (nint)there != companion.Made)
            return null;

        // The slots sit at fixed places in memory, so the place alone does not tell ours from a character the game
        // put there since. The name does: nothing of the game's own carries a companion's name.
        return !companion.Named || string.Equals(there->GameObject.NameString, companion.Name, StringComparison.Ordinal) ? there : null;
    }

    private static bool IsDrawn(GameObject* actor)
        => actor != null && actor->DrawObject != null && actor->RenderFlags == VisibilityFlags.None;

    // ---- the look ----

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
        // A profile that was put on before goes also when none is wanted any more.
        companion.Shaped = (companion.Config.Profile, companion.Config.ProfileId);
        if (companion.Config.Profile == CompanionProfile.Leave && companion.CustomizeProfile == null)
            companion.Shape.Nothing();
        else
            companion.Shape.Begin(tick, settle);
    }

    /// <summary>
    /// Its look was changed while it is out, or is to be tried again: the collection first, drawn again if that
    /// changed, then whichever of what it wears and its body shape the change is about, anew. Nothing is taken back
    /// before a new look goes on; only when the look is set back to "Glamourer's own choice" does Glamourer forget
    /// what Entwine gave it. What did not change is left on, and goes on again by itself after a redraw.
    /// </summary>
    private void ChangeLook(Summoned companion, Character* chara, int userIndex, long tick)
    {
        var config = companion.Config;
        var again = companion.LookAgain;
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

        // With a redraw on its way, each goes on a moment after the new body; otherwise at once.
        if (dress)
            BeginDress(companion, tick, redraw ? LookPlan.SettleMs : 0);
        if (shape)
            BeginShape(companion, tick, redraw ? LookPlan.SettleMs : 0);

        // As Brio does after a change of collection: not drawn, and drawn again once the game is ready to.
        if (redraw)
            Redraw(companion, chara, "its collection changed", tick);
    }

    /// <summary>
    /// Keeps what Penumbra said to the companion's collection: fine, or why not, for its row. "Not seen yet" is asked
    /// again by itself a few times, a moment apart; anything else waits for the user.
    /// </summary>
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

    /// <summary>
    /// Keeps an eye on the companion's body, and finishes every redraw. True while the body is there and drawn.
    ///
    /// Penumbra redraws a character by hiding it for one frame (a flag on the character), and Glamourer asks Penumbra
    /// for that whenever a look changes the body itself: another race, face or build. The game answers the flag by
    /// making the body anew for the characters it looks after itself; for a character made here it does not, and
    /// Penumbra only does it by hand for the slots it knows from GPose (objects 201 and up), not for the first
    /// client-only slot, object 200, which is where the first companion lives. Left alone, that one never gets its new
    /// body, the changed look never shows, and worse: Glamourer, which locks a look while it waits for the new body
    /// after a revert, keeps it locked for good and refuses every look after it (its answer 6). Here the flag
    /// is seen and the redraw is done: body away, and back as soon as the flag is gone and the game is ready.
    /// Whenever a body is back, by whoever, its animation is set again and its look goes on again.
    /// </summary>
    private bool WatchBody(Summoned companion, Character* chara, long tick)
    {
        var obj = &chara->GameObject;
        var hidden = (obj->RenderFlags & VisibilityFlags.Model) != 0;
        if (!companion.Redrawing)
        {
            // A body that is not there yet a moment after Entwine itself asked for it is simply still being made.
            var gone = obj->DrawObject == null;
            if (!hidden && (!gone || tick - companion.DrawnAt < 1000))
                return !gone && obj->RenderFlags == VisibilityFlags.None;

            // Asked for from outside: by Penumbra, for Glamourer or for a mod that changed.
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
            // Back as soon as the game is ready and whoever hid it has let go (Penumbra does the frame after).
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
            // Somebody made its body anew and still hides it.
            return false;
        }

        companion.Redrawing = false;
        companion.DrawnAt = tick;
        var storm = !companion.Dress.Redrawn(tick) | !companion.Shape.Redrawn(tick);
        if (companion.RedrawNotes < 20 || companion.RedrawOurs)
            FileLog.Write($"companions: {companion.Name} is drawn again after {tick - companion.RedrawAt} ms ({companion.RedrawWhy}); its look goes on again{(storm ? ", but not by itself any more: it is drawn again and again" : string.Empty)}");
        if (companion.Note.StartsWith("The game does not draw it again", StringComparison.Ordinal))
            companion.Note = string.Empty;

        // Its new body is told again what it was playing, and is made targetable again.
        SetBase(companion, chara, companion.Loop is { } playing ? playing.Main : LegsFor(companion.Shown));
        companion.TargetTold = false;
        return false;
    }

    /// <summary>
    /// For the log: the user's own character is hidden for a redraw, or without a body, in the same moment as a
    /// companion. Penumbra's "Redraw All" does that to every character at once.
    /// </summary>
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
                if (FileWaits(companion, companion.Dress, tick))
                    break;
                var worn = FileDress(companion, out var applied) ?? Looks.Dress(companion.Config, companion.ObjectIndex, userIndex, companion.Dress.Fresh, out applied);
                companion.GlamourerApplied |= applied;
                companion.Dress.Report(worn, tick);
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
                if (FileWaits(companion, companion.Shape, tick))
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

    // ---- picked in Entwine, never the game's target ----

    /// <summary>
    /// Keeps the companion out of the game's own targeting. The game tells the server what its player targets, and a
    /// companion is nothing the server knows of, so it never gets the game's "can be targeted" flag: no click, Tab or
    /// command makes it the game's target. Being picked is Entwine's own (the eye button on its line) and goes
    /// nowhere. Should the game's target point at it anyway, that is cleared.
    /// </summary>
    private void Targeting(Summoned companion, Character* chara)
    {
        if (companion.TargetFailed)
            return;

        try
        {
            var obj = &chara->GameObject;
            var flags = obj->TargetableStatus;
            if ((flags & ObjectTargetableFlags.IsTargetable) != 0)
            {
                obj->TargetableStatus = flags & ~ObjectTargetableFlags.IsTargetable;
                if (companion.TargetNotes < 4)
                {
                    companion.TargetNotes++;
                    FileLog.Write($"companions: {companion.Name}: kept out of the game's targeting (flags 0x{(byte)flags:X2} -> 0x{(byte)obj->TargetableStatus:X2})");
                }
            }
            else if (!companion.TargetTold)
            {
                companion.TargetTold = true;
                FileLog.Write($"companions: {companion.Name}: not targetable in the game; picked in Entwine, it looks at you");
            }

            var system = TargetSystem.Instance();
            if (system != null && system->Target == obj)
            {
                Plugin.Targets.Target = null;
                FileLog.Write($"companions: {companion.Name} was the game's target somehow; that is cleared");
            }
        }
        catch (Exception e)
        {
            companion.TargetFailed = true;
            Plugin.Log.Warning(e, "Entwine could not keep a companion out of the game's targeting.");
            FileLog.Write($"companions: {companion.Name}: keeping it out of the game's targeting failed: {e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary>
    /// Picks the companion in Entwine, or lets it go when it is picked already; one at a time. Entwine's own: the
    /// game's target is never touched, so nothing of it reaches the game's server.
    /// </summary>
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
            ? $"companions: {companion.Name} is picked in Entwine{(companion.Config.LooksAtMe == CompanionGaze.Never ? string.Empty : ", and looks at you")}; the game's own target is left alone"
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

    // ---- the scene ----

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

        // Its parts are saved under its name, like those of any character set up by hand; made the first time.
        // The list of setups is read in the render hook, so it only grows with the deformer's gate held.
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

        // A link takes two: the scene's upkeep adds the user's own character next to a companion, and does so now.
        deformer.Refresh();
    }

    private void LeaveScene(Summoned companion)
    {
        if (!companion.InScene)
            return;

        companion.InScene = false;
        if (companion.Pair != null)
        {
            // A pair's companion took part with the setup its owner shares: that goes with it.
            plugin.Deformer.ForgetLink(companion.ObjectIndex);
            companion.Member = null;
            return;
        }

        if (companion.Member is { } member)
            member.Runtime.GazeAtLocal = false;
        companion.Member = null;
        plugin.Deformer.RemoveCompanion(companion.Name);
    }

    // ---- moving ----

    /// <summary>
    /// The user began an emote and this companion stands in them for it: put exactly where the user is, facing the
    /// same way, standing still, so that the emote it then plays starts as the user's does.
    /// </summary>
    private void StandInBegins(Summoned companion, Character* chara, Vector3 user, float userFacing)
    {
        // Where it stood before the first of them, to go back to after the last.
        if (!companion.Returning && companion.Steer.Position != user)
            companion.StoodAt = companion.Steer.Position;
        companion.Returning = false;

        // Out of whatever it did: a loop of its own ends, and its legs stand.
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
        // An emote of its own that it played meanwhile ends with the user's; one it copied is ended by the copying.
        if (!companion.Config.Mirrors && companion.Loop != null)
            StopLoop(companion, chara, why);

        companion.Steer.Rouse();
        companion.Returning = companion.Mode == CompanionMode.Staying;
        FileLog.Write(companion.Pair is { } pair
            ? $"companions: {Called(companion)} steps out of {pair.OwnerName} again"
            : $"companions: {companion.Name} steps out of you again, back to {(companion.Returning ? "where it stood" : "its spot")}");
    }

    // What Line up asks of companions (see AskLineUp): where each is to stand, and when that was asked (Environment.TickCount64).
    private readonly Dictionary<string, (CompanionLineUp Ask, long At)> lineUpAsks = new(StringComparer.Ordinal);

    /// <summary>
    /// Line up asks this companion to stand on the user's spot (moved by the offset), this far on its way there. Asked
    /// every frame while it shows; once it is no longer asked the companion steps back to where it stood. Called from
    /// the render hook, on the game's main thread.
    /// </summary>
    public void AskLineUp(string name, in CompanionLineUp ask) => lineUpAsks[name] = (ask, Environment.TickCount64);

    /// <summary>
    /// While Line up asks it to: the companion eased from where it stood onto its spot by the user, and true. Once it
    /// is no longer asked: back to where it stood (it walks from there as it does after standing in the user), easing
    /// back by itself should Line up have stopped asking part of the way (see <see cref="LineUpMath.CompanionBack"/>).
    /// Only the companion's own object is placed.
    /// </summary>
    private bool LinedUp(Summoned companion, Character* chara, float dt)
    {
        var asked = lineUpAsks.TryGetValue(companion.Name, out var said) && Environment.TickCount64 - said.At < 250 && said.Ask.Weight > 0f
                    && float.IsFinite(said.Ask.Spot.X) && float.IsFinite(said.Ask.Spot.Y) && float.IsFinite(said.Ask.Spot.Z) && float.IsFinite(said.Ask.Facing);
        var steer = companion.Steer;
        if (!asked)
        {
            lineUpAsks.Remove(companion.Name);
            if (!companion.LinedUp)
                return false;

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

        companion.LineLast = said.Ask;
        var (spot, facing) = LineUpMath.CompanionStep(companion.LineFrom, companion.LineFromFacing, said.Ask.Spot, said.Ask.Facing, said.Ask.Weight);
        if (steer.Position != spot || steer.Facing != Steering.Wrap(facing) || !companion.Written)
        {
            steer.Place(spot, facing);
            Write(companion, chara);
        }

        return true;
    }

    private void Move(Summoned companion, Character* chara, Vector3 user, float userFacing, Heading heading, float dt, long tick)
    {
        var steer = companion.Steer;

        // Lined up with the user: held where Line up puts it, whatever else it does, standing in the user included.
        if (LinedUp(companion, chara, dt))
            return;

        if (companion.StandIn.Active)
        {
            // Held exactly where the user is, and put there again whenever the user is somewhere else: onto a chair,
            // say. No easing, no ground: the user's own place, facing and height.
            if (steer.Position != user || steer.Facing != Steering.Wrap(userFacing) || !companion.Written)
            {
                steer.Place(user, userFacing);
                Write(companion, chara);
            }

            return;
        }

        var before = steer.Position;
        var facingBefore = steer.Facing;

        // Getting up out of a pose takes a moment, in which it stays where it is.
        if (companion.RiseUntil != 0 && tick >= companion.RiseUntil)
        {
            companion.RiseUntil = 0;
            if (companion.Loop == null && companion.Shown == Gait.Idle && steer.Gait == Gait.Idle)
                chara->Timeline.TimelineSequencer.PlayTimeline(legs.Idle);
        }

        var held = companion.Loop is { Holds: true } || companion.RiseUntil != 0;
        if (companion.Pair is { } pair)
        {
            // A pair's companion goes where it goes on its owner's screen: its spot by its owner, or where it stays.
            MirrorMotion.Step(steer, heading, pair.State, user, userFacing, dt, held);
            if (steer.Teleported)
                FileLog.Write($"companions: {companion.Name} ({pair.OwnerName}'s) was too far from where it belongs and is put there");
        }
        else if (held)
        {
            // Sitting or lying, it stays put, whatever else it is set to.
            steer.Stay(dt);
        }
        else if (companion.Mode == CompanionMode.Staying && companion.Returning)
        {
            // Back to where it stood before it stood in the user.
            steer.Follow(companion.StoodAt, user, steer.Facing, dt);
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
            // Onto the ground under it: looked for from a little above its feet, or from the user's height when it
            // was put somewhere new. Where no ground is found it keeps the user's height.
            var from = steer.Teleported ? user.Y : steer.Position.Y;
            var found = GroundUnder(steer.Position, from, out var ground) || GroundUnder(steer.Position, user.Y, out ground);
            var height = found ? ground : user.Y;
            steer.SetHeight(steer.Teleported ? height : Ground.Ease(steer.Position.Y, height, dt));
        }

        if (moved || steer.Facing != facingBefore || !companion.Written)
            Write(companion, chara);
    }

    /// <summary> Puts the companion where its steering says. The only place a position is ever written, and only ever the companion's. </summary>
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
            // Through the game's own way of moving a character, which takes its body along.
            chara->GameObject.SetPosition(position.X, position.Y, position.Z);
            chara->GameObject.SetRotation(facing);
        }
        else
        {
            // Not drawn yet: where it is to appear, as Brio places a new actor.
            chara->GameObject.Position = position;
            chara->GameObject.Rotation = facing;
        }

        companion.Written = true;
    }

    /// <summary> The height of the ground under a point, looked for straight down from a little above a height. </summary>
    private static bool GroundUnder(Vector3 at, float fromHeight, out float ground)
    {
        ground = 0f;
        try
        {
            var origin = new Vector3(at.X, fromHeight + Ground.Above, at.Z);
            if (!BGCollisionModule.RaycastMaterialFilter(origin, new Vector3(0f, -1f, 0f), out var hit, Ground.Reach))
                return false;

            ground = hit.Point.Y;
            return float.IsFinite(ground);
        }
        catch (Exception)
        {
            return false;
        }
    }

    // ---- animation ----

    /// <summary>
    /// Shows the animation that fits how the companion moves. The game picks the animation of a character's legs by
    /// itself only for characters it moves itself; for this one the base animation is set by hand, the way Brio and
    /// Anamnesis set one on an actor: the walking, running or sprinting loop while it moves, and back to the game's own
    /// idle when it stands. A looping emote is the base animation too, and ends when the companion has to move.
    /// </summary>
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

        // A looping emote that waited for it to stand begins now.
        if (gait == Gait.Idle && companion.Waiting is { } waiting && companion.Loop == null)
        {
            companion.Waiting = null;
            Play(companion, chara, waiting, "it stands now", companion.WaitingPicked);
        }

        // A moment after an animation was asked for: does the game show it? Told for the first few, and whenever it does not.
        if (companion.CheckAt != 0 && tick >= companion.CheckAt)
        {
            companion.CheckAt = 0;
            var shown = chara->Timeline.TimelineSequencer.TimelineIds[0];

            // Standing, the game picks its own idle, which may be another than the plain one: never a miss.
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
    /// <param name="leadIn"> An animation that leads into it, played first; 0 for none. With <paramref name="id"/> 0: one that leads out of what it did, played instead of going straight to the idle. </param>
    private void SetBase(Summoned companion, Character* chara, ushort id, ushort leadIn = 0)
    {
        if (id != 0)
        {
            // As Brio sets a base animation on an actor: its mode, the override, and the animation started at once.
            // How it stood before is kept the first time, to give back.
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
            // And as Brio takes it away again: the override gone, the mode as it was, and the idle blended in.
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

    /// <summary>
    /// Plays an emote or a pose on a companion: one that is over by itself on top of what it does, a looping one until
    /// it moves or is stopped, and sitting or lying until it is told to stand, without following meanwhile.
    /// </summary>
    /// <param name="picked"> Picked for it, rather than copied from the user: its pairs are told, so it plays it on their screens too. </param>
    /// <param name="fresh"> From its beginning even when it plays that loop already: standing in the user, with each emote they begin. </param>
    private void Play(Summoned companion, Character* chara, EmoteChoice emote, string why, bool picked = false, bool fresh = false)
    {
        if (!companion.Drawn || companion.Redrawing)
            return;

        // The plain way of standing: up out of whatever it does.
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

        // The very loop it plays already goes on as it is: started again, it would jerk back to its beginning. Only
        // standing in the user starts it afresh, with each emote the user begins.
        if (!fresh && companion.Loop is { } playing && playing.Id == emote.Id)
        {
            companion.LoopPicked |= picked;
            return;
        }

        // A looping emote only while it stands: on the move, its legs are busy, and it begins once it has arrived.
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

    /// <param name="rise"> Out of sitting or lying, it gets up where it is. False when it is put somewhere else this moment. </param>
    private void StopLoop(Summoned companion, Character* chara, string why, bool rise = true)
    {
        // One that was only waiting to begin is simply not begun.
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

        // Out of sitting or lying it gets up first, where it is, and only then goes anywhere.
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

            // The animations of standing, walking, running and sprinting, by their names; they sit near the start.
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
