using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using Entwine.Deform;
using Entwine.Pairing;

namespace Entwine.Cum;

/// <summary> Runs the cum once a frame: turns climax pulses and button presses into shots or fills, then draws them.
/// On with adult content and its own switch. An error turns it off for the session. </summary>
internal sealed partial class CumService : IDisposable
{
    private readonly Plugin plugin;
    private readonly CumStandIns standIns;
    private readonly CumFloor floor;
    private readonly Func<Vector3> camera;

    public GameCumWorld World { get; }

    public CumSim Sim { get; }

    /// <summary> Why cum is off for the rest of the session after an error in it; empty while it works. </summary>
    public string Fault { get; private set; } = string.Empty;

    /// <summary> How long a press of Cum takes, from the press to the end of its last pulse, in seconds. </summary>
    public static readonly float PressFor = Climax.PulseAt[^1] - Climax.PulseAt[0] + Climax.PulseFor;

    /// <summary> A pulse heard or played late by more than this is left out, in seconds. </summary>
    public const float LateMost = 0.3f;

    /// <summary> Own fill above this: Push out shows on the menu. </summary>
    public const float PushFrom = 0.15f;

    public CumService(Plugin plugin, CumStandIns standIns, Func<Vector3, float>? floorRay = null, Func<Vector3>? camera = null)
    {
        this.plugin = plugin;
        this.standIns = standIns;
        this.camera = camera ?? GameCamera;
        floor = new CumFloor(floorRay);
        World = new GameCumWorld(floor) { Gone = key => ruled.TryGetValue(key, out var was) ? was.OnUser : PairCum.Anywhere };
        Sim = new CumSim(World) { Note = FileLog.Write, Who = NameOf };
        for (var k = 0; k < shown.Length; k++)
            shown[k] = new CumStandInPose();
        random = new CumRandom((uint)Environment.TickCount);
        Plugin.ClientState.TerritoryChanged += OnZone;
        Plugin.ClientState.Logout += OnLogout;
    }

    public void Dispose()
    {
        Plugin.ClientState.TerritoryChanged -= OnZone;
        Plugin.ClientState.Logout -= OnLogout;
    }

    private volatile bool zoneChanged, loggedOut;

    private void OnZone(uint territory) => zoneChanged = true;

    private void OnLogout(int type, int code) => loggedOut = true;

    // ---- asked for by the windows, keys, commands and pairs -----------------------------------------------------------------------------------------------

    private readonly object asks = new();
    private bool shootAsked, pushAsked;
    private int cleanAsked;

    private readonly struct Heard(int index, ulong id, string name, CumNews news, int age, bool shot, bool clean)
    {
        public readonly int Index = index;
        public readonly ulong Id = id;
        public readonly string Name = name;
        public readonly CumNews News = news;
        public readonly int Age = age;
        public readonly bool Shot = shot, Clean = clean;
        public readonly long At = Environment.TickCount64;
    }

    private readonly Heard[] heard = new Heard[8];
    private int heardCount;

    /// <summary> True while cum is on and works on this screen. </summary>
    public bool On
    {
        get
        {
            var config = plugin.Configuration;
            return config.Works && config.AdultContent && config.CumEnabled && Fault.Length == 0;
        }
    }

    /// <summary> The Cum button, key or command: six pulses from the user's own penis or pussy, as in a climax with no build-up. Says what it did, in words. </summary>
    public string Shoot()
    {
        var config = plugin.Configuration;
        if (!config.Works)
            return config.OffWords;
        if (!config.AdultContent || !config.CumEnabled)
            return "Cum is off. Switch it on in the Intimate tab.";
        if (Fault.Length > 0)
            return $"Cum is off after an error: {Fault}";
        if (!ownMayShoot && !ownSquirts)
            return ownHasPenis || ownHasVagina ? SwitchedOffWords : "Your character has no penis or vagina switched on.";
        if (ownKeptOut)
            return KeptOutWords;
        if (coming)
            return "Already coming.";
        if (ownBarred)
            return NotInsideWords;

        lock (asks)
            shootAsked = true;
        return Cumming;
    }

    /// <summary> What <see cref="Shoot"/> says while all the user's body could come from is switched off on the Cum page. </summary>
    public const string SwitchedOffWords = "Nothing comes out: Comes out is off on the Cum page of the Intimate tab.";

    /// <summary> What <see cref="Shoot"/> and <see cref="PushOut"/> say when they went ahead. </summary>
    public const string Cumming = "Cumming.", Pushing = "Pushing out.";

    /// <summary> What <see cref="PushOut"/> says while all that is filled has somebody in it. </summary>
    public const string InYouWords = "Not while someone is in you.";

    /// <summary> What both say while a body that takes no part in anything for adults is with the user or right beside them. </summary>
    public const string KeptOutWords = "Not while a body that takes no part is with you.";

    /// <summary> What the button says while the user's penis is in somebody who wants none of their cum inside. </summary>
    public const string NotInsideWords = "They don't want it inside. Pull out first.";

    /// <summary> Lets out what fills the user's own body. Says what it did, in words. </summary>
    public string PushOut()
    {
        if (!On)
            return "Cum is off.";
        if (ownKeptOut)
            return KeptOutWords;
        if (!ownMayPush)
            return ownPushes ? "Already pushing out." : ownFill > 0f || ownHolds ? InYouWords : "Nothing to push out.";

        lock (asks)
            pushAsked = true;
        return Pushing;
    }

    /// <summary> Cleans the user's own body, or with <paramref name="all"/> everything on this screen. Says what it did, in words. </summary>
    public string Clean(bool all)
    {
        if (!On)
            return "Cum is off, so there is nothing to clean up.";

        lock (asks)
            cleanAsked = Math.Max(cleanAsked, all ? 2 : 1);
        return all ? "Cleaned up everyone here. What a pair still holds in them stays." : "Cleaned up.";
    }

    /// <summary> Cum news from a pair: "shot" is a new event, "clean" means they cleaned themselves.
    /// "age" is how long ago it happened, in milliseconds. </summary>
    public void Hear(int objectIndex, ulong gameObjectId, string name, in CumNews news, int age, bool shot, bool clean)
    {
        if (!On)
            return;

        lock (asks)
        {
            if (heardCount < heard.Length)
                heard[heardCount++] = new Heard(objectIndex, gameObjectId, name, news, age, shot, clean);
        }
    }

    // ---- what goes to pairs -------------------------------------------------------------------------------------------------------------------------------

    private CumNews newsOut;
    private long newsAt;
    private int newsVersion;
    private byte serial, cleans;

    private void Tell(CumWhat what, byte seed, bool clean = false)
    {
        lock (asks)
        {
            if (clean)
            {
                cleans = CumWire.Next(cleans);
                newsOut = CumWire.Cleaned(newsOut, climaxSeed);
            }
            else
            {
                serial = CumWire.Next(serial);
                newsAt = Environment.TickCount64;
                newsOut = newsOut with { Serial = serial, Seed = seed, What = what };
            }

            newsOut = newsOut with { Cleans = cleans };
            newsVersion++;
        }
    }

    /// <summary> For pairing: the user's newest cum news, when it changed since <paramref name="seen"/>; its age is from now. </summary>
    public bool NewsFor(ref int seen, out CumNews news)
    {
        lock (asks)
        {
            news = newsOut with { MsAgo = (int)Math.Clamp(Environment.TickCount64 - newsAt, 0, int.MaxValue) };
            if (seen == newsVersion)
                return false;

            seen = newsVersion;
            return true;
        }
    }

    // ---- for the windows ----------------------------------------------------------------------------------------------------------------------------------

    private volatile bool ownHasPenis, ownMayShoot, ownHasVagina, ownSquirts, ownShoots, ownWets, coming, ownIn, ownKeptOut, ownBarred;

    /// <summary> What the user's own body has switched on, as the last step read it: the Cum card's bar goes by it. </summary>
    public (bool Penis, bool Pussy) OwnParts => (ownHasPenis, ownHasVagina);

    /// <summary> The bodies of this frame that come from their pussy: they have one, and no penis or their owner picked it. </summary>
    private readonly bool[] squirts = new bool[CumSim.MostBodies];

    /// <summary> What a climax with somebody brings on each body, whoever is in whom: it shoots with a penis that shows and squirts with a pussy. With both on, both. </summary>
    private readonly bool[] shoots = new bool[CumSim.MostBodies], wets = new bool[CumSim.MostBodies];

    /// <summary> Whose owner switched off what comes out of their penis, and out of their pussy. </summary>
    private readonly bool[] noShots = new bool[CumSim.MostBodies], noSquirt = new bool[CumSim.MostBodies];
    private volatile float ownFill;

    /// <summary> Something keeps cum from being drawn, though it is switched on: <see cref="Status"/> says what. </summary>
    public bool Troubled => Fault.Length > 0 || standIns.Broken.Length > 0 || plugin.Configuration.CumEnabled && (statusFor.Answers == false || statusFor.Stage == LookStage.Failed);

    /// <summary> One line for the Cum page. </summary>
    public string Status
    {
        get
        {
            var config = plugin.Configuration;
            if (Fault.Length > 0)
                return $"Off after an error: {Fault}";
            if (standIns.Broken.Length > 0)
                return $"Off after an error: {standIns.Broken}";
            if (!config.CumEnabled)
                return "Off.";

            // Worded only when asked for and changed, never in the frame's step.
            var key = statusFor;
            if (key != statusWorded)
            {
                statusWorded = key;
                status = key.Answers == false ? "Needs Penumbra."
                    : key.Stage == LookStage.Failed ? "The model did not load: see Settings, Help and fixes, Developer tools."
                    : key.Stage is LookStage.Files or LookStage.Collection ? "Loading the model..."
                    : key.Live > 0 ? $"Ready. {key.Live} pieces out." : "Ready.";
            }

            return status;
        }
    }

    private string status = "Ready.";
    private (int Live, bool? Answers, LookStage Stage) statusWorded = (0, null, LookStage.Ready);

    /// <summary> Fills the menu's Cum bar and Push out. </summary>
    public void FillView(Windows.CumView view)
    {
        var config = plugin.Configuration;
        view.Shows = On && (ownMayShoot || ownSquirts);
        view.Coming = coming;
        view.MayCum = view.Shows && !coming && !ownKeptOut && !ownBarred;
        view.WhyNot = !view.Shows ? string.Empty : ownKeptOut ? KeptOutWords : ownBarred ? NotInsideWords : string.Empty;
        view.MayPushOut = config.AdultContent && config.CumEnabled && Fault.Length == 0 && !ownKeptOut && (ownFill > PushFrom && !ownIn && ownMayPush || ownHeldMayPush);
        view.Holds = config.AdultContent && config.CumEnabled && Fault.Length == 0 && (OwnOpen(0) || OwnOpen(1));
        view.PushNot = view.MayPushOut || MayPushHeld(out var why) ? string.Empty : why;
        view.Cum ??= () => Shoot();
        view.PushOut ??= () => PushOut();
    }

    /// <summary> For the shared setup: the user's cum look while their cum is on; null while off. </summary>
    public static CumShare? Share(Configuration config)
        => config.AdultContent && config.CumEnabled
            ? new CumShare
            {
                Colour = CumShare.WriteColour(config.CumColour), Amount = config.CumAmount, Thickness = config.CumThickness, SeeThrough = config.CumSeeThrough, Stays = config.CumStays,
                From = config.ComesFrom, NoShots = !config.CumShoots,
                Squirt = !config.CumSquirts ? null : new SquirtShare { Colour = CumShare.WriteColour(config.SquirtColour), Amount = config.SquirtAmount, Far = config.SquirtFar, SeeThrough = config.SquirtSeeThrough, Stays = config.SquirtStays },
            }
            : null;

    // ---- step time, for Diagnostics -----------------------------------------------------------------------------------------------------------------------

    private double stepAverage, stepPeak;
    private long peakAt, slowToldAt;

    /// <summary> A step that takes longer than this is felt, in milliseconds, and goes in the log. </summary>
    private const double SlowMs = 20.0;

    /// <summary> "cum step 0.08 ms (0.21 peak)", for Help and fixes, Diagnostics. </summary>
    public string StepWords => $"cum step {stepAverage:F2} ms ({stepPeak:F2} peak), {Sim.Live} pieces, {World.Bodies} bodies";

    private void Measure(long started)
    {
        var ms = (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;
        stepAverage += (ms - stepAverage) * 0.05;
        var now = Environment.TickCount64;
        if (ms > stepPeak || now - peakAt > 5000)
            (stepPeak, peakAt) = (ms, now);
        if (ms > SlowMs && now - slowToldAt > 5000)
        {
            slowToldAt = now;
            FileLog.Write($"cum: slow, one step took {ms:F0} ms ({Sim.Live} pieces, {World.Bodies} bodies)");
        }
    }

    // ---- the step -----------------------------------------------------------------------------------------------------------------------------------------

    private bool wasOn;

    /// <summary> Once a frame from the deformer's render pass with its gate held, after the bodies have their final pose this frame. </summary>
    public void Step(float dt, IReadOnlyList<SceneMember> scene)
    {
        KeepHeld(scene, dt);
        if (!On)
        {
            Off(scene);
            return;
        }

        wasOn = true;
        CumWarmUp.Start();
        var started = Stopwatch.GetTimestamp();
        try
        {
            StepNow(dt, scene);
        }
        catch (Exception e)
        {
            Fault = $"{e.GetType().Name}: {e.Message}";
            FileLog.Write($"ERROR in cum, switched off for this session: {e}");
            try
            {
                Off(scene);
            }
            catch (Exception)
            {
                // Nothing more to do: it stays off.
            }
        }

        Measure(started);
    }

    /// <summary> Cum is off: everything out is gone, nothing swells. </summary>
    private void Off(IReadOnlyList<SceneMember> scene)
    {
        if (!wasOn)
            return;

        wasOn = false;
        climaxOn = byFriend = false;
        lock (asks)
        {
            (shootAsked, pushAsked, cleanAsked, heardCount) = (false, false, 0, 0);
            Array.Clear(heard);
        }

        var ended = Sim.CleanAll();
        if (ended > 0)
            FileLog.Write($"cum: cleaned {ended} pieces (cum is off)");
        World.Clear();
        Array.Clear(trains);
        Array.Clear(watchedSpurts);
        cues.Reset();
        // The two parts stay as last read: the Cum card's bar goes by them while cum is off too.
        (ownSquirts, ownShoots, ownWets, coming, ownIn, ownBarred, ownFill) = (false, false, false, false, false, false, 0f);
        (ownMayPush, ownHeldMayPush, ownPushes) = (false, false, false);
        statusFor.Live = 0;
        for (var i = 0; i < scene.Count; i++)
        {
            var body = scene[i].Runtime;
            body.CumPress = default;
            Array.Clear(body.CumEye);
            Array.Clear(body.CumEyeFor);
        }
    }

    private static double Clock() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    private Vector3 ownColour = new(float.NaN), colourSeen = new(float.NaN);
    private float ownSeeThrough = float.NaN, seeThroughSeen = float.NaN;
    private double colourAt;
    private CumLook ownLook, ownSquirt;
    private Vector3 squirtColour = new(float.NaN), squirtColourSeen = new(float.NaN);
    private float squirtClear = float.NaN, squirtClearSeen = float.NaN;
    private double squirtAt;
    private ulong ownKey, ownPartnerKey;

    private void StepNow(float dt, IReadOnlyList<SceneMember> scene)
    {
        var config = plugin.Configuration;
        var now = Clock();
        if (zoneChanged)
        {
            zoneChanged = false;
            floor.Clear();
            var ended = Sim.CleanAll();
            Held.ForgetTold();
            Array.Clear(trains);
            FileLog.Write($"cum: cleaned {ended} pieces (zone change)");
        }

        // A new colour or see-through is taken once it has rested a moment: each is a look of its own, with its own files.
        if (config.CumColour != colourSeen || config.CumSeeThrough != seeThroughSeen)
            (colourSeen, seeThroughSeen, colourAt) = (config.CumColour, config.CumSeeThrough, now);
        if ((ownColour != colourSeen || ownSeeThrough != seeThroughSeen) && (now - colourAt > 0.4 || float.IsNaN(ownColour.X)))
            (ownColour, ownSeeThrough) = (colourSeen, seeThroughSeen);
        ownLook = new CumLook(ownColour, config.CumAmount, config.CumThickness, config.CumStays, ownSeeThrough);
        if (config.SquirtColour != squirtColourSeen || config.SquirtSeeThrough != squirtClearSeen)
            (squirtColourSeen, squirtClearSeen, squirtAt) = (config.SquirtColour, config.SquirtSeeThrough, now);
        if ((squirtColour != squirtColourSeen || squirtClear != squirtClearSeen) && (now - squirtAt > 0.4 || float.IsNaN(squirtColour.X)))
            (squirtColour, squirtClear) = (squirtColourSeen, squirtClearSeen);
        ownSquirt = CumLook.Squirt(squirtColour, config.SquirtAmount, config.SquirtStays, squirtClear);

        Bodies(scene, dt);
        Asked(scene, now);
        Climaxes(now);
        WatchedSpurts(now);
        Trains(now);
        StepHeld(dt);
        Sim.Step(dt, camera());
        Eyes();
        Swell(scene, now);
        Show(config);
    }

    // ---- bodies -------------------------------------------------------------------------------------------------------------------------------------------

    private readonly SceneMember?[] gathered = new SceneMember?[CumSim.MostBodies];
    private readonly ulong[] gatheredKeys = new ulong[CumSim.MostBodies];

    /// <summary> The bodies here that take no part in anything for adults, by key, and pairs who have adult content off: each is wiped once, as it becomes so. </summary>
    private readonly HashSet<ulong> takenOut = [];

    private readonly System.Collections.Concurrent.ConcurrentQueue<string> parted = new();

    /// <summary> All that came from this one and their companions goes, wherever it lies, and what lies on them: the user paused them. Done at the next step. </summary>
    public void Part(string name) => parted.Enqueue(name);

    /// <summary> Nothing is known any more of what this one holds, and none of theirs is held by the user or their companions. </summary>
    private void LetGoOf(ulong key)
    {
        Held.Forget(key);
        Held.TakeBack(heldKey, key);
        for (var b = 0; b < World.Bodies; b++)
        {
            if (World.WhoAt(b).Companion)
                Held.TakeBack(World.WhoAt(b).Key, key);
        }
    }

    /// <summary> How far cum was let go last between the user and one other body: theirs on the user, and the user's on them. </summary>
    private readonly record struct Ruled(string Name, string Whose, PairCum OnUser, PairCum FromUser);

    /// <summary> The pairs and their companions seen since the login, by key. Those who left stay in it, also past a zone, a fight or a duty:
    /// what they left on the user, or in them, goes by it still. </summary>
    private readonly Dictionary<ulong, Ruled> ruled = [];
    private readonly List<ulong> ruledKeys = [];
    private List<PairRule>? rulesSeen;

    /// <summary> Once a frame, with the bodies in: where cum may go less far than before, what lies or fills past that is gone at once. </summary>
    private void KeepToRules(IReadOnlyList<SceneMember> scene)
    {
        if (ownKey == 0)
            return;

        for (var i = 0; i < scene.Count; i++)
        {
            var member = scene[i];
            var body = member.Runtime;
            if (member.Received is not { } sent || body.IsLocal)
                continue;

            var key = KeyOf(member.Name);
            var known = ruled.TryGetValue(key, out var was);
            if (known && was.OnUser == body.CumOnUser && was.FromUser == body.CumFromUser && was.Whose == sent.Whose)
                continue;

            ruled[key] = new Ruled(member.Name, sent.Whose, body.CumOnUser, body.CumFromUser);
            if (known && body.CumOnUser < was.OnUser)
                TakeOff(ownKey, key, body.CumOnUser);
            for (var b = 0; b < World.Bodies && known && body.CumFromUser < was.FromUser; b++)
            {
                if (World.WhoAt(b) is { Local: true } or { Companion: true })
                    TakeOff(key, World.WhoAt(b).Key, body.CumFromUser);
            }
        }

        KeepToPicks(ownKey);
    }

    /// <summary> The user picked something: also for those who are not here any more, and while cum rests in a fight or a duty. The list is a new one with every change. </summary>
    private void KeepToPicks(ulong own)
    {
        var config = plugin.Configuration;
        if (own == 0 || ReferenceEquals(rulesSeen, config.PairRules))
            return;

        rulesSeen = config.PairRules;
        ruledKeys.Clear();
        ruledKeys.AddRange(ruled.Keys);
        foreach (var key in ruledKeys)
        {
            var was = ruled[key];
            var now = was.Whose.Length > 0 && plugin.Pairing is { } pairing ? pairing.CumOf(was.Whose) : PairRules.CumNamed(config, was.Name);
            if (now < was.OnUser)
                TakeOff(own, key, now);
            ruled[key] = was with { OnUser = now };
        }
    }

    private void TakeOff(ulong body, ulong shooter, PairCum upTo)
    {
        // What is counted goes with what is drawn.
        if (upTo < PairCum.Inside && Held.TakeBack(body, shooter))
            FileLog.Write($"cum: {NameOf(body)} holds nothing of {NameOf(shooter)}'s any more");
        if (Sim.KeepTo(body, shooter, upTo) is > 0 and var gone)
            FileLog.Write($"cum: from {NameOf(shooter)} on {NameOf(body)}: {(upTo == PairCum.Nowhere ? "nowhere" : upTo == PairCum.Body ? "only on the body" : "not on the face")} from now on, {gone} pieces gone");
    }

    /// <summary> A key for a scene character by its name, the same on every frame and through GPose; never 0. </summary>
    public static ulong KeyOf(string name)
    {
        var hash = 14695981039346656037UL;
        foreach (var c in name)
            hash = (hash ^ c) * 1099511628211UL;
        return hash == 0 ? 1 : hash;
    }

    private string NameOf(ulong key)
    {
        var b = World.IndexOf(key);
        return b >= 0 ? World.NameAt(b) : "someone gone";
    }

    /// <summary> The scene's bodies for this frame, who each is to the cum, and each shooter's look. </summary>
    private void Bodies(IReadOnlyList<SceneMember> scene, float dt)
    {
        World.Begin(dt);
        var n = 0;
        for (var i = 0; i < scene.Count; i++)
        {
            var member = scene[i];
            if (n >= gathered.Length || member.Runtime.Editor is not { Ready: true })
                continue;

            gathered[n] = member;
            gatheredKeys[n++] = KeyOf(member.Name);
        }

        while (parted.TryDequeue(out var gone))
        {
            var pieces = Sim.TakeOut(KeyOf(gone));
            LetGoOf(KeyOf(gone));
            for (var t = 0; t < trains.Length; t++)
                trains[t].On &= trains[t].Key != KeyOf(gone);
            foreach (var (key, one) in ruled)
            {
                if (one.Whose.Length > gone.Length && one.Whose[gone.Length] == '@' && one.Whose.StartsWith(gone, StringComparison.Ordinal))
                {
                    pieces += Sim.TakeOut(key);
                    LetGoOf(key);
                }
            }

            if (pieces > 0)
                FileLog.Write($"cum: {gone} is paused, {pieces} pieces gone");
        }

        var intimate = plugin.Intimate?.State is { Active: true } state ? state.Partner as Member : null;
        (ownKey, ownPartnerKey) = (0, 0);
        SceneMember? own = null;
        for (var i = 0; i < n; i++)
        {
            var member = gathered[i]!;
            var body = member.Runtime;
            var partner = CumConsent.PartnerOf(body, intimate);
            var partnerKey = 0UL;
            for (var j = 0; j < n && partner != null; j++)
            {
                if (ReferenceEquals(gathered[j]!.Runtime, partner))
                    partnerKey = gatheredKeys[j];
            }

            var pair = !body.IsLocal && !member.MadeHere && (member.Received != null || member.Source == Pairs.SetupSource.Pair);
            var who = new CumWho(gatheredKeys[i], partnerKey, body.Editor!.RootPosition, body.IsLocal, member.MadeHere, pair, body.Setup.Adult, body.NoAdult, body.CumOnUser, body.CumFromUser);
            if (!body.NoAdult && !(pair && !body.Setup.Adult))
                takenOut.Remove(who.Key);
            else if (takenOut.Add(who.Key))
            {
                Held.Forget(who.Key);
                if (Sim.TakeOut(who.Key) is > 0 and var wiped)
                    FileLog.Write($"cum: {member.Name} takes no part now, {wiped} pieces gone");
            }

            if (!World.Add(body, member.Name, who))
                continue;

            if (body.IsLocal)
                (own, ownKey, ownPartnerKey) = (member, who.Key, partnerKey);
        }

        KeepToRules(scene);
        pairLook = null;
        var config = plugin.Configuration;
        var (ownVagina, ownComes, ownShot, ownWet) = (false, false, false, false);

        // Each shooter's look: the user's and their companions' as set here, a pair's as their setup says (or the user's own while it says nothing).
        for (var b = 0; b < World.Bodies; b++)
        {
            ref readonly var who = ref World.WhoAt(b);
            var setup = World.MemberAt(b).Setup;

            // From the pussy: with one and no penis that shows, or with both and it picked. A pair's only when their plugin has squirt.
            var vagina = !who.NoAdult && World.HasVagina(b);
            var mine = who.Local && !who.Companion;
            var picked = mine ? config.ComesFrom : who.Pair ? setup.Cum?.From ?? 0 : 0;
            (noShots[b], noSquirt[b]) = (mine ? !config.CumShoots : who.Pair && setup.Cum is { NoShots: true }, mine && !config.CumSquirts);
            wets[b] = vagina && !noSquirt[b] && (!who.Pair || setup.Cum?.Squirt != null);
            squirts[b] = wets[b] && (picked == 1 || !GameCumWorld.HasPenis(World.MemberAt(b)) || LinkEngine.NoneShown(World.MemberAt(b)));
            shoots[b] = !who.NoAdult && !noShots[b] && GameCumWorld.HasPenis(World.MemberAt(b)) && !LinkEngine.NoneShown(World.MemberAt(b));
            if (who.Key == ownKey && ownKey != 0)
                (ownVagina, ownComes, ownShot, ownWet) = (vagina, squirts[b], shoots[b], wets[b]);

            // A tip that still dripped goes into an opening: the drip ends, or it would hang and fall inside the other.
            if (!who.NoAdult && InsideOf(World.MemberAt(b)) != null)
                Sim.StopTipDrip(who.Key);

            // A pair's cum stays for as long as their own look says, on every screen: those who watch see what the two see. Only a pair who sent no look, and so is shown
            // with the user's own, is kept to five minutes, unless they are the partner.
            var noLook = who.Pair && who.Key != ownPartnerKey;
            if (who.Local)
            {
                Sim.SetLook(who.Key, ownLook, own: true);
                Sim.SetSquirt(who.Key, ownSquirt, config.SquirtFar);
            }
            else if (who.Pair && setup.Cum is { } share && CumShare.ReadColour(share.Colour, out var colour))
            {
                var look = new CumLook(colour, share.Amount, share.Thickness, share.Stays, share.SeeThrough);
                Sim.SetLook(who.Key, look);
                var wet = ownSquirt;
                if (share.Squirt is { } theirs && CumShare.ReadColour(theirs.Colour, out var clear))
                    Sim.SetSquirt(who.Key, wet = CumLook.Squirt(clear, theirs.Amount, theirs.Stays, theirs.SeeThrough), theirs.Far);
                if ((pairLook == null || who.Key == ownPartnerKey) && !who.NoAdult && (squirts[b] || !noShots[b] && GameCumWorld.HasPenis(World.MemberAt(b))))
                    pairLook = squirts[b] ? wet : look;
            }
            else
            {
                Sim.SetLook(who.Key, ownLook, stranger: noLook);
                Sim.SetSquirt(who.Key, ownSquirt, config.SquirtFar, noLook);
            }
        }

        (ownHasVagina, ownSquirts, ownShoots, ownWets) = (ownVagina, ownComes, ownShot, ownWet);
        var ownMember = own?.Runtime;
        ownKeptOut = ownMember is { KeptOut: not KeptOut.No };
        ownHasPenis = ownMember is { NoAdult: false } && GameCumWorld.HasPenis(ownMember);
        ownMayShoot = ownHasPenis && config.CumShoots;
        ownIn = ownMember != null && LinkEngine.IntimateLinkOf(ownMember) is { In: true, Gives: false, Outside: false };
        ownBarred = ownMayShoot && !ownComes && FillsAt(ownMember!) is { } into && World.IndexOf(into.Owner) is >= 0 and var with
                    && !CumConsent.Fills(World.WhoAt(with), World.WhoAt(World.IndexOf(ownMember!)));
        ownFill = ownKey != 0 ? MathF.Max(MathF.Max(Sim.FillOf(ownKey, 0), Sim.FillOf(ownKey, 1)), Sim.FillOf(ownKey, CumSim.Mouth)) : 0f;
        Array.Clear(gathered);
    }

    // ---- presses, and what pairs said ---------------------------------------------------------------------------------------------------------------------

    private readonly Heard[] taking = new Heard[8];
    private CumRandom random;

    private void Asked(IReadOnlyList<SceneMember> scene, double now)
    {
        bool shoot, push;
        int clean, count;
        lock (asks)
        {
            (shoot, push, clean, count) = (shootAsked, pushAsked, cleanAsked, heardCount);
            (shootAsked, pushAsked, cleanAsked, heardCount) = (false, false, 0, 0);
            Array.Copy(heard, taking, count);
            Array.Clear(heard);
        }

        var own = ownKey != 0 ? World.IndexOf(ownKey) : -1;
        if (shoot && own >= 0 && (ownMayShoot || ownSquirts) && !coming)
        {
            var seed = (byte)random.Next();
            var squirt = ownSquirts;
            StartTrain(ownKey, now, seed, squirt);
            Tell(squirt ? CumWhat.Squirt : CumWhat.Shot, seed);
            FileLog.Write($"cum: you pressed Cum ({(squirt ? "squirt" : "shot")} {serial}, seed {seed})");
        }

        AskedPlugs();

        // Asked a moment before such a body came near: not any more.
        if (push && !ownKeptOut && Held.Push(heldKey))
            FileLog.Write("cum: you push out what you hold");
        if (push && ownKey != 0 && !ownKeptOut && DrawnToPush() is >= 0 and var filled && Sim.PushOut(ownKey, filled, out var socket))
        {
            Tell(CumWire.PushOf(socket), 0);
            FileLog.Write(socket == CumSim.Mouth ? "cum: you spat out what filled your mouth" : $"cum: you pushed out of your {CumSim.OpeningName(socket)}");
        }

        if (clean > 0)
        {
            var ended = clean == 2 ? Sim.CleanAll() : ownKey != 0 ? Sim.Clean(ownKey) : 0;
            if (clean == 2)
                Held.CleanHere();
            else
                Held.Clean(heldKey);
            Tell(CumWhat.Shot, 0, clean: true);
            FileLog.Write($"cum: cleaned {ended} pieces ({(clean == 2 ? "you cleaned everything on your screen" : "you cleaned yourself")})");
        }

        for (var k = 0; k < count; k++)
            Take(taking[k], scene, now);
        Array.Clear(taking);
        TakeHeld(scene);
    }

    /// <summary> One pair's record: a shot from their tip here, a push out or a clean of their body, or the seed of their climax. </summary>
    private void Take(in Heard said, IReadOnlyList<SceneMember> scene, double now)
    {
        var key = 0UL;
        var keptOut = false;
        for (var i = 0; i < scene.Count; i++)
        {
            var member = scene[i];
            if (member.Slot.IsSet && member.Slot.ObjectIndex == said.Index && member.Slot.GameObjectId == said.Id && member.Runtime is { NoAdult: false, Setup.Adult: true })
                (key, keptOut) = (KeyOf(member.Name), member.Runtime.KeptOut != KeptOut.No);
        }

        if (key == 0)
        {
            FileLog.Write($"cum: heard from {said.Name}, who is not in the scene here; skipped");
            return;
        }

        if (said.Clean)
            FileLog.Write($"cum: {said.Name} cleaned up; {Sim.Clean(key)} pieces gone here");

        if (!said.Shot)
            return;

        var age = (int)Math.Clamp(said.Age + Math.Max(Environment.TickCount64 - said.At, 0), 0, int.MaxValue);
        var what = said.News.What switch
        {
            CumWhat.Shot => "shot",
            CumWhat.Squirt => "squirt",
            CumWhat.ClimaxSeed => "climax on its way",
            CumWhat.Comes or CumWhat.ComesSquirting => "climax",
            _ => "push out",
        };
        if (age > CumWire.Fresh)
        {
            FileLog.Write($"cum: heard {what} {said.News.Serial} from {said.Name}, too old, skipped");
            return;
        }

        FileLog.Write($"cum: heard {what} {said.News.Serial} from {said.Name}, {age} ms old");
        switch (said.News.What)
        {
            case CumWhat.Shot:
            case CumWhat.Squirt:
                StartTrain(key, now - age / 1000.0, said.News.Seed, said.News.What == CumWhat.Squirt);
                break;
            case CumWhat.Comes:
            case CumWhat.ComesSquirting:
                // In a round with them its pulses come from the round. Else the user watches, and sees it as a press of Cum.
                if (plugin.Intimate is not { State.Active: true } || ownPartnerKey != key)
                {
                    // With both on it is both; the record has room for one, so the other is told from the body here.
                    var squirt = said.News.What == CumWhat.ComesSquirting;
                    StartTrain(key, now - age / 1000.0, said.News.Seed, squirt, round: true);
                    if (World.IndexOf(key) is >= 0 and var b && shoots[b] && wets[b])
                        StartTrain(key, now - age / 1000.0, said.News.Seed, !squirt, round: true);
                }

                break;
            case CumWhat.PushVagina:
            case CumWhat.PushAnus:
            case CumWhat.PushMouth:
                // As with what they shoot: with a body that takes no part there, it does not go on here.
                if (keptOut)
                    FileLog.Write($"cum: {said.Name}: no push out here, a body that takes no part is there");
                else
                    Sim.PushHeard(key, said.News.What);
                break;
            case CumWhat.ClimaxSeed:
                (heardSeedKey, heardSeed, heardSeedAt) = (key, said.News.Seed, now);
                break;
        }
    }

    // ---- the climax ---------------------------------------------------------------------------------------------------------------------------------------

    private readonly PulseCues cues = new();
    private bool climaxOn;
    private byte climaxSeed;

    /// <summary> Pairs who watch were told that the climax is there. </summary>
    private bool soloTold;

    /// <summary> What moved last on the way to the climax of a round alone was the floating friend. One that pulls out for it is out before its first pulse, and brought it on all the same. </summary>
    private bool byFriend;

    /// <summary> For the menu, under the gate: the climax that is on, or on its way, is the floating friend's, so pairs hear nothing of it. </summary>
    internal bool FriendBrings => climaxOn && byFriend;
    private ulong heardSeedKey;
    private byte heardSeed;
    private double heardSeedAt = double.MinValue;

    /// <summary> The climax's pulses as they reach the tip: shots from the one who gives, or a fill where the penis is in. </summary>
    private void Climaxes(double now)
    {
        var service = plugin.Intimate;
        if (service == null || !service.State.Active || ownKey == 0)
        {
            cues.Reset();
            // Drawn anew in the middle of it, the body goes on after: still the same climax, told already.
            climaxOn &= service is { State.Active: true };
            return;
        }

        var state = service.State;
        var times = state.Times(service.Clock());
        var climax = times.Phase is IntimatePhase.Build or IntimatePhase.Climax or IntimatePhase.After || (times.Phase == IntimatePhase.Flow && times.Leading);
        if (climax && !climaxOn)
        {
            (climaxSeed, soloTold, byFriend) = ((byte)random.Next(), false, false);
            if (state is { Gives: true, Solo: false })
            {
                Tell(CumWhat.ClimaxSeed, climaxSeed);
                FileLog.Write($"cum: your climax, seed {climaxSeed}");
            }
        }

        climaxOn = climax;
        if (!soloTold && state.Touch.Moves)
            byFriend = state.Touch.Does == SoloHand.Friend;
        Span<PulseCue> due = stackalloc PulseCue[8];
        var count = cues.Step(times, due);
        // Alone it is the user's own, from either side; pairs see it as they see a press of Cum, from the moment the first pulse sets off, so in step.
        var (giver, taker) = state.Solo ? (ownKey, 0UL) : state.Gives ? (ownKey, ownPartnerKey) : (ownPartnerKey, ownKey);
        if (state.Solo && !soloTold && times.Phase == IntimatePhase.Climax && times.StageTime >= Climax.PulseAt[0])
        {
            soloTold = true;

            // Pairs see nothing of the floating friend: a climax it brought on is kept off their screens, or it would come from nothing there.
            if ((ownSquirts || ownMayShoot) && !byFriend)
                Tell(ownSquirts ? CumWhat.Squirt : CumWhat.Shot, climaxSeed);
            FileLog.Write($"cum: your climax alone, seed {climaxSeed}");
        }

        // And in a round with somebody those who watch are told at the same moment, by each of the two for their own body.
        if (!state.Solo && !soloTold && times.Phase == IntimatePhase.Climax && times.StageTime >= Climax.PulseAt[0])
        {
            soloTold = true;
            var mine = !state.Gives && heardSeedKey == ownPartnerKey && now - heardSeedAt < 30.0 ? heardSeed : climaxSeed;
            var shot = ownShoots || state.Gives && ownMayShoot && !ownWets;
            if (shot || ownWets)
                Tell(shot && !ownSquirts ? CumWhat.Comes : CumWhat.ComesSquirting, mine);
        }

        var b = giver != 0 ? World.IndexOf(giver) : -1;
        var r = taker != 0 ? World.IndexOf(taker) : -1;

        // The partner's seed when their screen said it within the climax; else this screen's own.
        var seed = !state.Gives && heardSeedKey == giver && now - heardSeedAt < 30.0 ? heardSeed : climaxSeed;
        Spurts(times, b, r, seed);
        for (var k = 0; k < count; k++)
        {
            var (strength, pulseSeed) = (Math.Clamp(due[k].Strength, 0.2f, 1f), CumWire.SeedOf(seed, due[k].Pulse));

            // Alone it comes from the part picked, with somebody from both. The pulse's own sound is the scene's (Deformer.StepSounds); a gush has its own from the pack, played here.
            // One splash a pulse: of the one who takes where both gush, and none beside a pulse that lands outside and sounds so itself.
            var gush = GushSounds() && (state.Solo || !plugin.Deformer.PulsesOutside);
            var theirs = r >= 0 && wets[r];
            var wet = b >= 0 && (state.Solo ? squirts[b] : wets[b]);
            if (wet)
                SquirtPulse(b, strength, due[k].Pulse, pulseSeed, gush && !theirs);
            if (b >= 0 && (!wet || !state.Solo && shoots[b]))
                Pulse(b, strength, due[k].Pulse, pulseSeed, false);
            if (r >= 0 && wets[r])
                SquirtPulse(r, strength, due[k].Pulse, pulseSeed ^ OtherSeed, gush);
            if (r >= 0 && shoots[r])
                Pulse(r, strength, due[k].Pulse, pulseSeed ^ OtherSeed, false);

            // Floating friends that cum come with the user, alone or with somebody.
            for (var which = 0; which < Companions.OrbiterGroup.Most; which++)
                FriendPulse(which, strength, due[k].Pulse, pulseSeed ^ FriendSeed ^ (uint)which * OtherSeed);
        }
    }

    /// <summary> Makes the floating friend's shots differ from the user's own, from the same climax seed. </summary>
    private const uint FriendSeed = 0x85EBCA6Bu;

    /// <summary> One pulse of a floating friend that cums: a fill where it is in one of the user's openings, else a shot from its tip, which is out before the
    /// opening when it pulled out. The scene's climax sound is the pulse's. It is the user's own: nobody else is told, as nobody else sees the friend. </summary>
    private void FriendPulse(int which, float strength, int pulse, uint seed)
    {
        if (ownKey == 0 || plugin.Orbiters is not { } friends || !friends[which].Shoots(out var tip, out var way, out var inside, out var aimed))
            return;

        var own = World.IndexOf(ownKey);
        if (own < 0 || World.MemberAt(own) is { NoAdult: true } or { KeptOut: not KeptOut.No })
            return;

        if (inside is { } socket)
        {
            var into = socket.Setup.Template == PartTemplates.Vagina ? 0 : socket.Setup.Template == PartTemplates.Anus ? 1 : socket.Setup.Template == PartTemplates.Mouth ? CumSim.Mouth : -1;
            if (into >= 0)
            {
                Sim.Fill(ownKey, into, strength, ownKey, (int)seed);
                Hold(own, into, strength, pulse, ownKey, FriendGives + (ulong)which);
            }

            FileLog.Write($"cum: the floating friend fills your {socket.Setup.Name.ToLowerInvariant()}, pulse {pulse}/{Climax.Pulses}");
            return;
        }

        // Flown to an aimed place: an arc from its tip onto it, as a person's aimed pull-out shoots.
        if (aimed is { } onto)
            way = CumSim.AimAt(tip, onto, Sim.ShotSpeed(ownKey, strength), way);
        var shot = Sim.Shoot(ownKey, tip, way, strength, seed);
        FileLog.Write($"cum: the floating friend shoots{(aimed != null ? ", aimed" : string.Empty)}, pulse {pulse}/{Climax.Pulses}: {shot.Ropes} ropes, {shot.Drops} drops");
    }

    /// <summary> In intimate mode a gush has a sound of its own only from the sound pack: else the scene's climax sound is the pulse's, and a spurt on the way is still. </summary>
    private bool GushSounds() => plugin.Sounds?.UsesPack(Sound.SoundKind.Cum) == true;

    /// <summary> Makes what the receiver shoots or squirts differ from the giver's, from the same climax seed. </summary>
    private const uint OtherSeed = 0x9E3779B9u;

    /// <summary> When the weak spurts come on the way to a climax, as shares of the lead and the build-up; and how strong the first is. </summary>
    private static readonly float[] SpurtAt = [0.35f, 0.6f, 0.83f];

    private const float SpurtStrength = 0.24f;
    private int spurtNext;

    /// <summary> On the way to the climax, whoever squirts lets out a few weak spurts: each a little stronger than the last. </summary>
    private void Spurts(in IntimateTimes times, int giver, int taker, byte seed)
    {
        if (times.StageLength <= 0f || !(times.Phase == IntimatePhase.Build || (times.Phase == IntimatePhase.Flow && times.Leading)))
        {
            spurtNext = 0;
            return;
        }

        while (spurtNext < SpurtAt.Length && times.StageTime >= SpurtAt[spurtNext] * times.StageLength)
        {
            var n = spurtNext++;
            if (times.StageTime - SpurtAt[n] * times.StageLength > LateMost)
                continue;

            var (strength, spurtSeed, gush) = (SpurtStrength + 0.08f * n, CumWire.SeedOf(seed, 16 + n), GushSounds());
            if (giver >= 0 && (taker >= 0 ? wets : squirts)[giver])
                SquirtPulse(giver, strength, 0, spurtSeed, gush && !(taker >= 0 && wets[taker]));
            if (taker >= 0 && wets[taker])
                SquirtPulse(taker, strength, 0, spurtSeed ^ OtherSeed, gush);
        }
    }

    // ---- rounds of others ---------------------------------------------------------------------------------------------------------------------------------

    /// <summary> One body in a round of somebody else's that shows here: which weak spurt comes next on the way to its climax, and the seed they go by where its giver's was not heard. </summary>
    private struct WatchedSpurt
    {
        public ulong Key;
        public int Next;
        public byte Seed;
        public bool Seen;
    }

    private readonly List<Deformer.RoundShown> roundsShown = new();
    private readonly WatchedSpurt[] watchedSpurts = new WatchedSpurt[CumSim.MostBodies];

    /// <summary> On the way to the climax of a round the user only watches, whoever of the two squirts lets out the weak spurts here as on their own screens: each on their own body,
    /// by the clock of the round as they say it themself (Deformer.RoundsShown). Nothing is sent for it, and nothing of it is on a body the user's own round is with. </summary>
    private void WatchedSpurts(double now)
    {
        roundsShown.Clear();
        plugin.Deformer.RoundsShown(roundsShown);
        for (var k = 0; k < watchedSpurts.Length; k++)
            watchedSpurts[k].Seen = false;

        foreach (var round in roundsShown)
        {
            var key = KeyOf(round.Who);
            var at = key != ownKey ? SpurtsOf(key) : -1;
            if (at < 0)
                continue;

            ref var spurts = ref watchedSpurts[at];
            spurts.Seen = true;
            var times = round.Times;
            if (times.StageLength <= 0f || !(times.Phase == IntimatePhase.Build || (times.Phase == IntimatePhase.Flow && times.Leading)))
            {
                spurts.Next = 0;
                continue;
            }

            // Counted on while the body is not drawn too: one that comes back a moment later lets none out twice.
            var b = World.IndexOf(key);
            while (spurts.Next < SpurtAt.Length && times.StageTime >= SpurtAt[spurts.Next] * times.StageLength)
            {
                var n = spurts.Next++;
                if (n == 0)
                    spurts.Seed = (byte)random.Next();
                if (b < 0 || !(round.Alone ? squirts : wets)[b] || times.StageTime - SpurtAt[n] * times.StageLength > LateMost || World.MemberAt(b).KeptOut != KeptOut.No)
                    continue;

                // The giver's seed where their screen said it, as the two go by it; else one of this screen's own. Alone it is their own, from either side, and no seed is told.
                var giver = round.Alone ? 0UL : round.Gives ? key : round.With.Length > 0 ? KeyOf(round.With) : 0UL;
                var seed = giver != 0 && heardSeedKey == giver && now - heardSeedAt < 30.0 ? heardSeed : spurts.Seed;
                SquirtPulse(b, SpurtStrength + 0.08f * n, 0, CumWire.SeedOf(seed, 16 + n) ^ (round.Gives || round.Alone ? 0u : OtherSeed), GushSounds());
            }
        }

        for (var k = 0; k < watchedSpurts.Length; k++)
        {
            if (!watchedSpurts[k].Seen)
                watchedSpurts[k] = default;
        }
    }

    /// <summary> The place of a watched body's spurts, by its key: the one it has, else a free one; below 0 with none free. </summary>
    private int SpurtsOf(ulong key)
    {
        var free = -1;
        for (var k = 0; k < watchedSpurts.Length; k++)
        {
            if (watchedSpurts[k].Key == key)
                return k;
            if (free < 0 && watchedSpurts[k].Key == 0)
                free = k;
        }

        if (free >= 0)
            watchedSpurts[free] = new WatchedSpurt { Key = key };
        return free;
    }

    // ---- presses of Cum -----------------------------------------------------------------------------------------------------------------------------------

    private struct Train
    {
        public bool On;
        public ulong Key;
        public double Start;
        public byte Seed;
        public int Next;

        /// <summary> Squirted from the pussy, not shot from the penis. </summary>
        public bool Squirt;

        /// <summary> It is the climax of a round with somebody, as they said it (Comes): where that round is heard here, the pulses have their sound from it. </summary>
        public bool Round;
    }

    private readonly Train[] trains = new Train[8];

    /// <summary> When pulse k of a press sets off and when it is at the tip, in seconds after the press. </summary>
    private static readonly float[] PressFrom = BuildPress(0f), PressTip = BuildPress(Climax.TipAt);

    private static float[] BuildPress(float plus)
    {
        var at = new float[Climax.Pulses];
        for (var k = 0; k < at.Length; k++)
            at[k] = Climax.PulseAt[k] - Climax.PulseAt[0] + plus;
        return at;
    }

    private void StartTrain(ulong key, double start, byte seed, bool squirt = false, bool round = false)
    {
        var at = 0;
        for (var t = 0; t < trains.Length; t++)
        {
            if (trains[t].On && trains[t].Key == key && trains[t].Squirt == squirt)
            {
                at = t;
                break;
            }

            if (!trains[t].On)
                at = t;
        }

        trains[at] = new Train { On = true, Key = key, Start = start, Seed = seed, Squirt = squirt, Round = round };
    }

    private void Trains(double now)
    {
        var own = false;
        for (var t = 0; t < trains.Length; t++)
        {
            ref var train = ref trains[t];
            if (!train.On)
                continue;

            var since = (float)(now - train.Start);
            var b = World.IndexOf(train.Key);

            // Also one a pair told of: with such a body there it ends here, whatever goes on over there.
            if (b >= 0 && World.MemberAt(b).KeptOut != KeptOut.No)
            {
                train.On = false;
                FileLog.Write($"cum: {World.NameAt(b)}: no more, a body that takes no part is there");
                continue;
            }

            // In a round of others that is heard here the pulses have the scene's sound from the round, as the user's own have (Deformer.RoundSounds): only a gush has its own
            // from the pack beside it, as in Climaxes.
            var byRound = b >= 0 && plugin.Deformer?.RoundHeard(World.MemberAt(b), train.Round) == true;
            while (train.Next < Climax.Pulses && since >= PressTip[train.Next])
            {
                if (b >= 0 && since - PressTip[train.Next] <= LateMost && train.Squirt)
                    SquirtPulse(b, Climax.PulseStrengths[train.Next], train.Next + 1, CumWire.SeedOf(train.Seed, train.Next + 1), !byRound || GushSounds());
                else if (b >= 0 && since - PressTip[train.Next] <= LateMost)
                    Pulse(b, Climax.PulseStrengths[train.Next], train.Next + 1, CumWire.SeedOf(train.Seed, train.Next + 1), !byRound);
                train.Next++;
            }

            if (since > PressFor + 0.1f)
                train.On = false;
            else
                own |= train.Key == ownKey;
        }

        var service = plugin.Intimate;
        var phase = service is { State.Active: true } ? service.State.Times(service.Clock()).Phase : IntimatePhase.Off;
        coming = own || (service is { State.Active: true } going && (going.State.Gives || (going.State.Solo ? ownSquirts : ownWets || ownShoots)) && phase is IntimatePhase.Build or IntimatePhase.Climax);
    }

    /// <summary> The plug of every body a press of Cum goes on swells with its pulses, as in a climax (Climax.Girth through LinkEngine.ClimaxOf), from the next frame. </summary>
    private void Swell(IReadOnlyList<SceneMember> scene, double now)
    {
        for (var i = 0; i < scene.Count; i++)
            scene[i].Runtime.CumPress = default;

        for (var t = 0; t < trains.Length; t++)
        {
            var b = trains[t].On && !trains[t].Squirt ? World.IndexOf(trains[t].Key) : -1;
            if (b < 0)
                continue;

            var since = (float)(now - trains[t].Start);
            var k = -1;
            for (var p = 0; p < Climax.Pulses; p++)
            {
                if (since >= PressFrom[p])
                    k = p;
            }

            var tau = k >= 0 ? since - PressFrom[k] : -1f;
            if (k >= 0 && tau <= Climax.PulseFor)
                World.MemberAt(b).CumPress = new ClimaxBody { PulseStrength = Climax.PulseStrengths[k], PulseTau = tau, PulseNumber = k + 1, Gives = true };
        }
    }

    // ---- one pulse ----------------------------------------------------------------------------------------------------------------------------------------

    private readonly Sound.SoundLayer[] layers = new Sound.SoundLayer[4];

    /// <summary> One pulse of a body's penis: a fill where it is in a vagina, an anus or a mouth, else a shot from its tip. </summary>
    private void Pulse(int b, float strength, int pulse, uint seed, bool sound)
    {
        var giver = World.MemberAt(b);
        var key = World.WhoAt(b).Key;
        if (giver.NoAdult || noShots[b])
            return;

        if (FillsAt(giver) is { } socket)
        {
            var into = socket.Setup.Template == PartTemplates.Vagina ? 0 : socket.Setup.Template == PartTemplates.Anus ? 1 : socket.Setup.Template == PartTemplates.Mouth ? CumSim.Mouth : -1;
            var receiver = World.IndexOf(socket.Owner);
            if (into >= 0 && receiver >= 0 && CumConsent.Fills(World.WhoAt(receiver), World.WhoAt(b)))
            {
                Sim.Fill(World.WhoAt(receiver).Key, into, strength, key, (int)seed);
                Hold(receiver, into, strength, pulse, key);
            }
            else if (into >= 0 && receiver >= 0)
            {
                FileLog.Write($"cum: pulse {pulse}/{Climax.Pulses} from {World.NameAt(b)} fills nothing: none inside {World.NameAt(receiver)}");
            }

            if (sound)
                PlaySound(pulse, strength, socket.Setup.Template == PartTemplates.Mouth ? Sound.SoundRecipes.InMouth : Sound.SoundRecipes.Inside, socket.WorldPos, World.WhoAt(b).Key);
            return;
        }

        if (!World.TipOf(b, out var tip, out var way))
            return;

        // A pull-out aimed at a place on the other body flies there: an arc from the tip, as far as this pulse goes.
        if (LinkEngine.AimOf(giver, out var aimed))
            way = CumSim.AimAt(tip, aimed, Sim.ShotSpeed(key, strength), way);

        var shot = Sim.Shoot(key, tip, way, strength, seed);
        FileLog.Write($"cum: shot {pulse}/{Climax.Pulses} from {World.NameAt(b)}: {shot.Ropes} ropes, {shot.Drops} drops, seed {seed}");
        if (sound)
            PlaySound(pulse, strength, Sound.SoundRecipes.Outside, tip, World.WhoAt(b).Key);
    }

    /// <summary> The opening a pulse of this body goes into, null where it lands outside. In one at all, however shallow on this stroke, it fills: shot from in there it would come out of the
    /// other's neck or back. Kept out (the menu's Outside, a pull-out) it never fills, also while it is still on its way out. </summary>
    private static SocketState? FillsAt(Member giver)
        => giver.KeepOut != null ? null : LinkEngine.IntimateLinkOf(giver) is { In: true, Gives: true, Outside: false, Socket: { } linked } ? linked : InsideOf(giver);

    /// <summary> The opening a body's penis is in by any depth at all, counted as in or not. Null when it is outside. </summary>
    private static SocketState? InsideOf(Member giver)
    {
        if (GameCumWorld.PenisOf(giver) is not { Target: { } socket, Solved: true } plug || !ReferenceEquals(socket.Enter.Plug, plug))
            return null;

        return !socket.Enter.Light && socket.Enter.Depth > 0f ? socket : null;
    }

    /// <summary> One pulse of a body's pussy: a stream and spray out of it, or a weak spurt. Pulse 0 is a spurt on the way to a climax. </summary>
    private void SquirtPulse(int b, float strength, int pulse, uint seed, bool sound)
    {
        if (World.MemberAt(b).NoAdult || noSquirt[b] || !World.SquirtOf(b, out var at, out var way))
            return;

        var shot = Sim.Squirt(World.WhoAt(b).Key, at, way, strength, seed);
        FileLog.Write(pulse > 0 ? $"cum: squirt {pulse}/{Climax.Pulses} from {World.NameAt(b)}: {shot.Drops} drops, seed {seed}" : $"cum: a spurt from {World.NameAt(b)}: {shot.Drops} drops, seed {seed}");
        if (sound)
            PlaySquirt(pulse, strength, at, World.WhoAt(b).Key);
    }

    /// <summary> A gush's own sound; with the user's own files for a climax, one of those. </summary>
    private void PlaySquirt(int pulse, float strength, Vector3 at, object whose)
    {
        if (plugin.Sounds is not { } sounds || sounds.SourceOf(Sound.SoundKind.Cum) is var source && source == SoundSource.Off)
            return;

        // With the user's own files, or without the sound pack: the climax sound there is.
        if (source == SoundSource.Files || !sounds.UsesPack(Sound.SoundKind.Cum))
        {
            sounds.Play(Sound.SoundKind.Cum, strength, at, round: whose);
            return;
        }

        var count = Sound.SoundRecipes.Squirt(pulse, strength, layers);
        for (var i = 0; i < count; i++)
            sounds.PlayLayer(layers[i], at, round: whose);
    }

    /// <summary> For the offline checks: how many pulses had their sound from here since the plugin started. </summary>
    internal int PulseSounds;

    /// <summary> A press's gush, as a climax's pulse sounds (Deformer.StepSounds plays those, and Deformer.RoundSounds those of a round of others that is heard here). </summary>
    private void PlaySound(int pulse, float strength, int where, Vector3 at, object whose)
    {
        PulseSounds++;
        if (plugin.Sounds is not { } sounds)
            return;

        if (!sounds.UsesPack(Sound.SoundKind.Cum))
        {
            sounds.Play(Sound.SoundKind.Cum, strength, at, round: whose);
            return;
        }

        // Pulses are counted from 1 here; the recipe takes the first as 0.
        var count = Sound.SoundRecipes.Pulse(Math.Max(pulse - 1, 0), strength, where, layers);
        for (var i = 0; i < count; i++)
            sounds.PlayLayer(layers[i], at, round: whose);
    }

    // ---- eyes, poses, words -------------------------------------------------------------------------------------------------------------------------------

    /// <summary> Cum on an eye: the face shuts it, or squints, and opens it again a moment later; a clean opens it at once. </summary>
    private void Eyes()
    {
        foreach (var eye in Sim.TakeEyes())
        {
            var b = World.IndexOf(eye.Body);
            if (b < 0 || eye.Side is < 0 or > 1)
                continue;

            var member = World.MemberAt(b);
            if (eye.Shut <= 0f)
            {
                member.CumEye[eye.Side] = member.CumEyeFor[eye.Side] = 0f;
                continue;
            }

            member.CumEye[eye.Side] = MathF.Max(member.CumEye[eye.Side], eye.Shut);
            member.CumEyeFor[eye.Side] = MathF.Max(member.CumEyeFor[eye.Side], 1.5f + 2.5f * eye.Shut);
        }
    }

    private readonly CumStandInPose[] shown = new CumStandInPose[CumSlots.Looks * CumSlots.StandIns];
    private readonly CumStandInPose warm = new(), warmPair = new(), spare = new();

    /// <summary> The look of the pair most likely to come next: the partner, else one nearby with a penis. </summary>
    private CumLook? pairLook;

    /// <summary> Sends this frame's pieces to the stand-ins that draw them.
    /// Keeps empty stand-ins ready in intimate mode, for the user and a pair, so the first drops are not late. </summary>
    private void Show(Configuration config)
    {
        // The user's look to keep ready: what they come from.
        var ownNext = ownSquirts ? ownSquirt : ownLook;
        var (ownShown, ownStand, ownFull, given) = (false, -1, false, 0);
        var pairShown = pairLook is not { } waiting || waiting.Key == ownNext.Key;
        for (var l = 0; l < CumSlots.Looks; l++)
        {
            var wanted = Math.Min(Sim.Wanted(l), CumSlots.StandIns);
            if (wanted <= 0)
                continue;

            var look = Sim.LookAt(l);
            var own = look.Key == ownNext.Key;
            var standLook = standIns.Look(look.Colour, look.SeeThroughStep, own);
            given += wanted;
            pairShown |= look.Key == pairLook?.Key;
            if (own)
                (ownShown, ownStand, ownFull) = (true, standLook, wanted < CumSlots.StandIns && Sim.Slots.NearlyFull(l, wanted - 1));
            for (var s = 0; s < wanted; s++)
            {
                var from = Sim.Pose(l, s);
                var to = shown[l * CumSlots.StandIns + s];
                Array.Copy(from.Bones, to.Bones, CumStandInPose.Pieces);
                (to.Used, to.Look) = (from.Used, standLook);
                standIns.Show(to);
            }
        }

        if (!ownShown && (ownMayShoot || ownSquirts || World.Bodies > 1) && config.IntimateMode)
        {
            warm.Look = standIns.Look(ownNext.Colour, ownNext.SeeThroughStep, true);
            standIns.Show(warm);
        }
        else if (ownFull && given < CumStandIns.MostStandIns)
        {
            // After the look's own poses, so it is the next of its stand-ins.
            spare.Look = ownStand;
            standIns.Show(spare);
        }

        // A pair's too, so their first shot does not have to wait for it or hold up a frame.
        if (!pairShown && config.IntimateMode && pairLook is { } next && given + 2 <= CumStandIns.MostStandIns)
        {
            warmPair.Look = standIns.Look(next.Colour, next.SeeThroughStep);
            standIns.Show(warmPair);
        }

        statusFor = (Sim.Live, standIns.PenumbraAnswers, OwnStage());
    }

    /// <summary> What the Cum card's line is made from, as the last step left it. </summary>
    private (int Live, bool? Answers, LookStage Stage) statusFor = (0, null, LookStage.Ready);

    private LookStage OwnStage()
    {
        foreach (var look in standIns.Looks)
        {
            if (look.InUse && look.Own)
                return look.Stage;
        }

        return LookStage.Ready;
    }

    /// <summary> Where the game's camera is; NaN while it is not known. </summary>
    private static unsafe Vector3 GameCamera()
    {
        try
        {
            var cameras = FFXIVClientStructs.FFXIV.Client.Game.Control.CameraManager.Instance();
            if (cameras == null || cameras->Camera == null)
                return new Vector3(float.NaN);

            return cameras->Camera->CameraBase.SceneCamera.Object.Position;
        }
        catch (Exception)
        {
            return new Vector3(float.NaN);
        }
    }
}
