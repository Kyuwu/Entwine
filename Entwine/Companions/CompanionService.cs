using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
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
internal readonly record struct CompanionView(bool Out, bool ComingBack, bool Drawn, CompanionMode Mode, bool Looping, string Note);

/// <summary>
/// The user's companions: characters made on this computer alone that are summoned beside the user, follow them
/// around, and take part in the scene like anybody else. The game's server is told nothing and nobody else sees them.
///
/// Each is a character in one of the game's client-only slots, made the way Brio makes its GPose actors (the trial
/// before this showed that such a character lives outside GPose too). The game removes these on a zone change, so
/// the ones that were out are summoned again once the new zone is there; they are taken away for GPose and for
/// cutscenes, which use the same slots, and brought back after; and they go on logging out and when Entwine unloads.
/// Only a character that was made here, and is still the one in its slot under its own name, is ever deleted.
///
/// Everything here runs on the game's main thread; the windows ask through <see cref="Ask"/> and it happens in the
/// next <see cref="Tick"/>. Only the companion is ever moved or animated, never the user's own character.
/// </summary>
internal sealed unsafe class CompanionService : IDisposable
{
    private const uint NoSlot = 0xFFFFFFFF;

    /// <summary> A companion that is not ready to be drawn after this long is taken away again. </summary>
    private const long DrawWithinMs = 10_000;

    /// <summary> How long the user's character has to stand drawn in the world before companions are brought back. </summary>
    private const long SettledMs = 1500;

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
        public bool Redrawing;
        public bool Dressed;
        public bool LookChanged;
        public bool GlamourerApplied;
        public Guid? CustomizeProfile;

        public bool InScene;
        public long SceneRetryAt;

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
    }

    private readonly Plugin plugin;
    private readonly List<Summoned> summoned = new();
    private readonly List<(string Name, CompanionMode Mode)> comeBack = new();
    private readonly Dictionary<string, (string Text, long At)> problems = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<long>> lost = new(StringComparer.Ordinal);
    private readonly Queue<Action> asked = new();
    private readonly Heading heading = new();
    private readonly List<Summoned> scratch = new();

    private long lastTicks;
    private long settledSince;
    private bool inGPose;
    private bool inCutscene;
    private bool disposed;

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

    /// <summary> How many companions are out, or on their way back. </summary>
    public int OutCount => summoned.Count + comeBack.Count;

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
                return new CompanionView(true, false, companion.Drawn, companion.Mode, companion.Loop != null, companion.Note.Length > 0 ? companion.Note : note);
        }

        foreach (var (name, mode) in comeBack)
        {
            if (name == config.Name)
                return new CompanionView(false, true, false, mode, false, note);
        }

        return new CompanionView(false, false, false, CompanionMode.Staying, false, note);
    }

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

        if (companion.Mode == CompanionMode.Staying)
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

    public void AskPlay(CompanionConfig config, EmoteChoice emote) => Ask(() =>
    {
        if (Find(config) is not { } companion)
            return;

        var chara = Mine(companion);
        if (chara != null)
            Play(companion, chara, emote, "picked");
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
            return;
        }

        var user = local.Position;
        var facing = local.Rotation;
        heading.Update(user, facing, dt);
        var seen = plugin.Deformer.EmoteOf((GameObject*)local.Address);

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

            if (!companion.Drawn)
            {
                if (chara->GameObject.IsReadyToDraw())
                {
                    chara->GameObject.EnableDraw();
                    companion.Drawn = true;
                    companion.Written = false;
                    companion.DrawnAt = tick;
                    FileLog.Write($"companions: {companion.Name} is drawn after {(tick - companion.MadeAt) / 1000f:F1} s");
                }
                else if (tick - companion.MadeAt > DrawWithinMs)
                {
                    Problem(companion.Name, "The game did not draw it. Try again in a moment.");
                    Remove(companion, "it was not ready to be drawn within 10 s", bringBack: false);
                }

                continue;
            }

            if (companion.Redrawing && chara->GameObject.IsReadyToDraw())
            {
                chara->GameObject.EnableDraw();
                companion.Redrawing = false;
                companion.DrawnAt = tick;
                FileLog.Write($"companions: {companion.Name} is drawn again");

                // Its new body is told again what it was playing.
                SetBase(companion, chara, companion.Loop is { } playing ? playing.Main : LegsFor(companion.Shown));
            }

            if (companion.LookChanged && !companion.Redrawing)
                ChangeLook(companion, chara, local.ObjectIndex);

            var there = !companion.Redrawing && IsDrawn(&chara->GameObject);

            // Glamourer and Customize+ work on a body that is there, a moment after it appeared.
            if (there && !companion.Dressed && tick - companion.DrawnAt > 250)
            {
                companion.Dressed = true;
                companion.GlamourerApplied = Looks.Dress(companion.Config, companion.ObjectIndex, local.ObjectIndex);
                companion.CustomizeProfile = Looks.Shape(companion.Config, companion.ObjectIndex, local.ObjectIndex);
            }

            if (there && !companion.InScene && tick >= companion.SceneRetryAt)
                JoinScene(companion, chara);

            Move(companion, chara, user, facing, dt);
            Animate(companion, chara, tick);

            if (companion.Config.Mirrors)
            {
                var stop = companion.Mirror.Step(Emotes, seen, out var play);
                if (play is { } emote)
                    Play(companion, chara, emote, "you did");
                else if (stop)
                    StopLoop(companion, chara, "yours is over");
            }
            else
            {
                companion.Mirror.Reset();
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

            if (summoned.Count >= CompanionConfig.MaxOut)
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



            // On its own spot beside the user, on the ground.
            Span<int> taken = stackalloc int[summoned.Count];
            var others = 0;
            foreach (var other in summoned)
            {
                if (!ReferenceEquals(other, companion))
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

            // Its collection before it is drawn, so it is drawn with it.
            Looks.AssignCollection(config, companion.ObjectIndex, local.ObjectIndex, out var changed);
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
                var still = manager != null && Mine(companion) != null;
                if (still)
                    manager->DeleteObjectByIndex((ushort)companion.Slot, 0);

                FileLog.Write($"companions: {companion.Name} removed after {(Environment.TickCount64 - companion.MadeAt) / 1000f:F0} s ({why}){(still ? string.Empty : "; the game had taken it away already")}");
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
        FileLog.Write($"companions: the game took {companion.Name} away by itself after {(tick - companion.MadeAt) / 1000f:F0} s");

        // A companion that keeps being taken away is left away: something is wrong where the user is.
        if (!lost.TryGetValue(companion.Name, out var times))
            lost[companion.Name] = times = new List<long>();
        times.RemoveAll(at => tick - at > 60_000);
        times.Add(tick);
        var again = companion.Config.StaysThroughZones && times.Count < 3;
        if (companion.Config.StaysThroughZones && !again)
            Problem(companion.Name, "The game keeps taking it away here, so it stays away. Summon it again somewhere else.");

        Gone(companion, again);
    }

    /// <summary> After a companion is gone: the plugins that dressed it are told, and it is noted to come back if it is to. </summary>
    private void Gone(Summoned companion, bool bringBack)
    {
        companion.Slot = -1;
        companion.Made = 0;
        Looks.Undress(companion.Name, companion.GlamourerApplied, companion.CustomizeProfile);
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
        try
        {
            RemoveAll("Entwine unloads", bringBack: false);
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
            if (summoned.Count == 0)
                return;

            FileLog.Write($"companions: zone changed with {summoned.Count} out");
            scratch.Clear();
            scratch.AddRange(summoned);
            foreach (var companion in scratch)
                Remove(companion, "zone change", bringBack: companion.Config.StaysThroughZones);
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

    /// <summary> Its look was changed while it is out: the collection first, drawn again if that changed, then the rest anew. </summary>
    private void ChangeLook(Summoned companion, Character* chara, int userIndex)
    {
        companion.LookChanged = false;
        Looks.Undress(companion.Name, companion.GlamourerApplied, companion.CustomizeProfile);
        companion.GlamourerApplied = false;
        companion.CustomizeProfile = null;

        var redraw = Looks.AssignCollection(companion.Config, companion.ObjectIndex, userIndex, out var changed);
        if (changed)
            Config.Save();

        if (redraw)
        {
            // As Brio does after a change of collection: not drawn, and drawn again once the game is ready to.
            chara->GameObject.DisableDraw();
            companion.Redrawing = true;
            FileLog.Write($"companions: {companion.Name} is drawn again for its new collection");
        }

        companion.Dressed = false;
        companion.DrawnAt = Environment.TickCount64;
    }

    // ---- the scene ----

    private void JoinScene(Summoned companion, Character* chara)
    {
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

        if (deformer.AddCompanion(actor) == null)
        {
            companion.Note = "The scene is full, so it takes no part.";
            companion.SceneRetryAt = Environment.TickCount64 + 2000;
            return;
        }

        companion.Note = string.Empty;
        companion.InScene = true;

        // A link takes two: the scene's upkeep adds the user's own character next to a companion, and does so now.
        deformer.Refresh();
    }

    private void LeaveScene(Summoned companion)
    {
        if (!companion.InScene)
            return;

        companion.InScene = false;
        plugin.Deformer.RemoveCompanion(companion.Name);
    }

    // ---- moving ----

    private void Move(Summoned companion, Character* chara, Vector3 user, float userFacing, float dt)
    {
        var steer = companion.Steer;
        var before = steer.Position;
        var facingBefore = steer.Facing;

        if (companion.Mode == CompanionMode.Staying)
        {
            steer.Stay(dt);
        }
        else
        {
            var spot = FollowSpots.Spot(user, heading.Angle, companion.Spot);
            steer.Follow(spot, user, userFacing, dt, heading.Speed);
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
            Play(companion, chara, waiting, "it stands now");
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
    /// <param name="leadIn"> An animation that leads into it, played first; 0 for none. </param>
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

            chara->Timeline.TimelineSequencer.PlayTimeline(legs.Idle);
        }
    }

    private ushort LegsFor(Gait gait) => gait switch
    {
        Gait.Walk => legs.Walk,
        Gait.Run => legs.Run,
        Gait.Sprint => legs.Sprint,
        _ => 0,
    };

    /// <summary> Plays an emote on a companion: one that is over by itself on top of what it does, a looping one until it moves or is stopped. </summary>
    private void Play(Summoned companion, Character* chara, EmoteChoice emote, string why)
    {
        if (!companion.Drawn || companion.Redrawing)
            return;

        if (!emote.Loops)
        {
            chara->Timeline.TimelineSequencer.PlayTimeline(emote.Main);
            FileLog.Write($"companions: {companion.Name} plays {emote.Name} (animation {emote.Main}; {why})");
            return;
        }

        // A looping emote only while it stands: on the move, its legs are busy, and it begins once it has arrived.
        if (companion.Steer.Gait != Gait.Idle)
        {
            companion.Waiting = emote;
            FileLog.Write($"companions: {companion.Name} is on the move, so {emote.Name} waits until it stands ({why})");
            return;
        }

        companion.Waiting = null;
        companion.Loop = emote;
        SetBase(companion, chara, emote.Main, emote.Intro);
        FileLog.Write($"companions: {companion.Name} plays {emote.Name} until it moves or is stopped (animation {emote.Main}{(emote.Intro != 0 ? $", led in by {emote.Intro}" : string.Empty)}; {why})");
    }

    private void StopLoop(Summoned companion, Character* chara, string why)
    {
        // One that was only waiting to begin is simply not begun.
        if (companion.Loop == null)
            companion.Waiting = null;

        if (companion.Loop is not { } emote)
            return;

        companion.Loop = null;
        var gait = companion.Steer.Gait;
        companion.Shown = gait;
        SetBase(companion, chara, LegsFor(gait));
        FileLog.Write($"companions: {companion.Name} stops {emote.Name} ({why})");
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
