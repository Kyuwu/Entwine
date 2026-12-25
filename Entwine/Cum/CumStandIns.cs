using System;
using System.Numerics;
using System.Threading.Tasks;

namespace Entwine.Cum;

/// <summary> Where a look's files and collection are. </summary>
internal enum LookStage : byte
{
    /// <summary> Nothing done yet. </summary>
    Waiting,

    /// <summary> Its files are being written. </summary>
    Files,

    /// <summary> Its files are there; it waits for Penumbra. </summary>
    Collection,

    /// <summary> Penumbra has a collection with its files: stand-ins can be made. </summary>
    Ready,

    /// <summary> Something did not work; tried again after a minute. </summary>
    Failed,
}

/// <summary> One look of cum: one colour, its material and its own Penumbra collection. </summary>
internal sealed class StandInLook
{
    public bool InUse;
    public bool Own;
    public Vector3 Colour;

    /// <summary> The colour as <see cref="CumFiles.Packed"/>: what a colour is matched by, without making text. </summary>
    public int Packed = -1;

    /// <summary> How see-through it is, as <see cref="CumLook.SeeThroughStep"/>. </summary>
    public int Step;

    /// <summary> Its name for the log and its Penumbra collection: rrggbb and its see-through step (see <see cref="CumFiles.Key"/>). </summary>
    public string Key = string.Empty;
    public LookStage Stage;
    public Guid Collection;
    public Task<CumFiles.Prepared>? Writing;
    public long FailedUntil, LastWantedAt;
    public string Problem = string.Empty;

    /// <summary> Its collection was made anew at once after Penumbra would not give it; the next time it waits a minute. Cleared once a stand-in of it is drawn. </summary>
    public bool Renewed;

    /// <summary> When the look's k-th stand-in was last asked for in a frame. </summary>
    public readonly long[] WantedAt = new long[CumStandIns.MostPerLook];
}

/// <summary> The hidden characters that draw the cum, each with our model through its own Penumbra collection.
/// Tick makes, checks and removes them; Show and Render pose them each frame. </summary>
internal sealed class CumStandIns : IDisposable
{
    public const int MostStandIns = 6, MostPerLook = 3, MostLooks = 4;

    /// <summary> One stand-in is made, or first drawn, at most this often: two loading at once took each other's files. </summary>
    public const long MakeEveryMs = 250;

    /// <summary> A stand-in not asked for this long goes: making one anew costs a frame, so it waits for the next shot.
    /// With every place taken it goes sooner, to make room. </summary>
    public const long UnwantedMs = 60_000, UnwantedFullMs = 5000;

    /// <summary> A look's k-th stand-in is made while it was asked for within this. </summary>
    public const long WantedFreshMs = 1000;

    public const long DrawWithinMs = 10_000, NoSlotWaitMs = 5000, FailedForMs = 60_000, LookKeptMs = 30_000, CheckEveryMs = 500;

    /// <summary> How long after GPose began or ended, or the zone changed, stand-ins are made again, so the game's own characters are there first. </summary>
    public const long SettleMs = 1000;

    public const long TestForMs = 15_000;

    /// <summary> Penumbra is asked whether it is there at most this often. </summary>
    public const long AskEveryMs = 5000;

    /// <summary> Object table places Penumbra treats as copies of another character (cutscene and GPose actors). </summary>
    public const int CutsceneFirst = 200, CutsceneLast = 239;

    /// <summary> A drawn stand-in is checked this many frames in. </summary>
    public const int CheckAfterFrames = 3;

    /// <summary> How long a drawn stand-in may take to load its model before it counts as broken.
    /// Redrawing sooner restarts the loading, and the cum then stayed invisible for a minute. </summary>
    public const long LoadWithinMs = 3000;

    /// <summary> Redraws for a stand-in whose model is not right, before its look gives up for a minute. </summary>
    public const int MostRedraws = 2;

    /// <summary> Render passes further apart than this mean nobody poses the stand-ins: they are hidden. </summary>
    public const long RenderStaleMs = 250;

    public const string ModTag = "Entwine cum";

    private readonly IStandInWorld world;
    private readonly IPenumbraTemp penumbra;
    private readonly CumFiles files;
    private readonly object gate;
    private readonly Action<string> log;
    private readonly bool filesInline;

    private readonly StandIn?[] standIns = new StandIn?[MostStandIns];
    private readonly StandInLook[] looks = new StandInLook[MostLooks];
    private readonly CumStandInPose?[] queue = new CumStandInPose?[MostLooks * MostPerLook];
    private readonly StandIn?[] doomed = new StandIn?[MostStandIns * 2];
    private int queued, doomedCount;

    private readonly StandInTurns turns;
    private long noSlotUntil, renderedAt, changedAt;
    private bool started, inGPose, disposed, filesTold, fullTold;
    private uint territory;

    /// <summary> Null until Penumbra was first asked. </summary>
    private bool? penumbraAnswers;
    private long penumbraAskedAt = long.MinValue / 2;

    private readonly CumStandInPose testPose = new();
    private long testUntil;
    private bool testRead = true;

    /// <summary> Object table places of stand-ins, 1024 of them: Entwine's own loops over characters leave these out. </summary>
    private static readonly ulong[] Marks = new ulong[16];

    public CumStandIns(IStandInWorld world, IPenumbraTemp penumbra, CumFiles files, object gate, Action<string> log, bool filesInline = false, StandInTurns? turns = null)
    {
        this.turns = turns ?? new StandInTurns();
        this.world = world;
        this.penumbra = penumbra;
        this.files = files;
        this.gate = gate;
        this.log = log;
        this.filesInline = filesInline;
        for (var i = 0; i < looks.Length; i++)
            looks[i] = new StandInLook();
    }

    /// <summary> True for a place in the object table that holds a cum stand-in, or the thing that circles the user. </summary>
    public static bool IsStandIn(int objectIndex)
        => Companions.OrbiterBody.IsOrbiter(objectIndex) || objectIndex >= 0 && objectIndex < Marks.Length * 64 && (Marks[objectIndex >> 6] & (1UL << (objectIndex & 63))) != 0;

    private static void Mark(int objectIndex, bool on)
    {
        if (objectIndex < 0 || objectIndex >= Marks.Length * 64)
            return;
        if (on)
            Marks[objectIndex >> 6] |= 1UL << (objectIndex & 63);
        else
            Marks[objectIndex >> 6] &= ~(1UL << (objectIndex & 63));
    }

    // ---- for Diagnostics ----

    public string Folder => files.Folder;

    /// <summary> Whether Penumbra answered when last asked; null while it was not asked yet (it is asked once cum is in use). </summary>
    public bool? PenumbraAnswers => penumbraAnswers;

    /// <summary> The stand-ins as they are now; empty places are null. </summary>
    public ReadOnlySpan<StandIn?> All => standIns;

    public ReadOnlySpan<StandInLook> Looks => looks;

    /// <summary> Seconds the test stand-in is still shown; 0 when it is not. </summary>
    public float TestLeft => testUntil > world.Now ? (testUntil - world.Now) / 1000f : 0f;

    /// <summary> What the last test said of the bones it read back. </summary>
    public string TestResult { get; private set; } = string.Empty;

    // ---- the render pass ----

    /// <summary> The look number for a colour and a see-through step. Ask again every frame: after 30 s unused it goes to another colour.
    /// With all four looks taken, the user's own look is used. </summary>
    public int Look(Vector3 colour, int step, bool own = false)
    {
        var packed = CumFiles.Packed(colour, step);
        var free = -1;
        for (var i = 0; i < looks.Length; i++)
        {
            var look = looks[i];
            if (look.InUse && look.Packed == packed)
            {
                look.Own |= own;
                return i;
            }

            if (!look.InUse && free < 0)
                free = i;
        }

        if (free < 0)
        {
            for (var i = 0; i < looks.Length; i++)
            {
                if (looks[i].Own)
                    return i;
            }

            return 0;
        }

        var taken = looks[free];
        taken.InUse = true;
        taken.Own = own;
        taken.Colour = CumFiles.Rounded(colour);
        taken.Packed = packed;
        taken.Step = step;
        taken.Key = CumFiles.Key(colour, step);
        taken.Stage = LookStage.Waiting;
        taken.Collection = Guid.Empty;
        taken.Writing = null;
        taken.Problem = string.Empty;
        taken.Renewed = false;
        taken.FailedUntil = 0;
        taken.LastWantedAt = world.Now;
        Array.Clear(taken.WantedAt);
        return free;
    }

    /// <summary> One stand-in's pose for this frame. A look's first pose goes on its first stand-in, its second on the second, and so on. </summary>
    public void Show(CumStandInPose pose)
    {
        if (queued < queue.Length)
            queue[queued++] = pose;
    }

    /// <summary> Why the stand-ins stopped after an error, for this session; empty while all is well. </summary>
    public string Broken { get; private set; } = string.Empty;

    /// <summary> The render pass, after <see cref="Show"/>: places and poses every ready stand-in, and hides the rest. Called with the deformer's gate held. </summary>
    public void Render()
    {
        if (Broken.Length > 0 || disposed)
        {
            queued = 0;
            return;
        }

        try
        {
            RenderNow();
        }
        catch (Exception e)
        {
            Broken = $"{e.GetType().Name}: {e.Message}";
            queued = 0;
            log($"ERROR in cum, switched off for this session: {e}");
        }
    }

    private void RenderNow()
    {
        var now = world.Now;
        renderedAt = now;
        Span<int> perLook = stackalloc int[MostLooks];
        foreach (var standIn in standIns)
        {
            if (standIn != null)
                standIn.Posed = false;
        }

        // The test goes first, so it is always its look's first stand-in, the one read back.
        if (testUntil > now)
            Place(testPose, perLook, now);

        for (var q = 0; q < queued; q++)
        {
            var pose = queue[q]!;
            queue[q] = null;
            Place(pose, perLook, now);
        }

        queued = 0;
        foreach (var standIn in standIns)
        {
            if (standIn == null || standIn.Posed || standIn.Stage < StandInStage.Drawing)
                continue;

            standIn.Used = 0;
            standIn.Visible = world.Pose(standIn, null);
        }
    }

    /// <summary> A look's next pose this frame goes on its next stand-in, which is posed if it is ready. </summary>
    private void Place(CumStandInPose pose, Span<int> perLook, long now)
    {
        var l = pose.Look;
        if (l < 0 || l >= MostLooks || !looks[l].InUse)
            return;

        var k = perLook[l]++;
        if (k >= MostPerLook)
            return;

        looks[l].WantedAt[k] = now;
        looks[l].LastWantedAt = now;
        var standIn = Find(l, k);
        if (standIn == null)
            return;

        standIn.LastWantedAt = now;
        if (standIn.Stage != StandInStage.Ready)
            return;

        standIn.Posed = true;
        standIn.Used = pose.Used;
        standIn.Visible = world.Pose(standIn, pose);
    }

    // ---- the framework ----

    /// <summary> Shows a test stand-in 1 m in front of the user for 15 s, and returns what it did in words.
    /// Needs adult content on, and stops when that is switched off. </summary>
    public string Test(Vector3 colour, int step, bool adult)
    {
        if (!adult)
            return "Needs Entwine on and adult content on.";

        if (!world.Player(out var at, out var facing))
            return "Log in with a character first.";

        var look = Look(colour, step, own: true);
        CumTestPattern.Fill(testPose, at + CumTestPattern.Forward(facing), facing, look);
        testUntil = world.Now + TestForMs;
        testRead = false;
        TestResult = "Shown for 15 s; the bones are read back once it is drawn.";
        log($"cum: test stand-in for {TestForMs / 1000} s, look {looks[look].Key}, 1 m in front of you");
        return TestResult;
    }

    /// <summary> Whether the test may run: Entwine and adult content on, cum itself on or not. What the stand-ins are ticked with as allowed. </summary>
    public static bool TestAllowed(bool enabled, bool adult) => enabled && adult;

    /// <summary> Makes, checks and removes stand-ins, on the game's main thread.
    /// "on": cum is shown on this screen. "allowed": the test may run, even with cum off. </summary>
    public void Tick(bool on, bool allowed)
    {
        if (disposed)
            return;

        try
        {
            TickNow(on && allowed && Broken.Length == 0, allowed);
        }
        catch (Exception e)
        {
            Broken = $"{e.GetType().Name}: {e.Message}";
            log($"ERROR in cum, switched off for this session: {e}");
            try
            {
                RemoveAll("an error");
            }
            catch (Exception)
            {
                Array.Clear(standIns);
            }
        }
    }

    private void TickNow(bool on, bool allowed)
    {
        var now = world.Now;
        DeleteDoomed();
        if (testUntil > now && !allowed)
        {
            testUntil = 0;
            testRead = true;
            TestResult = "Stopped: Entwine or adult content was switched off.";
            log("cum: test stopped, cum is not allowed now");
        }

        // Its time up and never drawn: said here, whatever else this tick does.
        if (!testRead && testUntil <= now)
        {
            testRead = true;
            TestResult = $"Not drawn in {TestForMs / 1000} s; see the stand-ins above and the log.";
            log($"cum: test stand-in was not drawn in {TestForMs / 1000} s");
        }

        var gpose = world.InGPose;
        var zone = world.Territory;
        if (!started)
        {
            started = true;
            (inGPose, territory) = (gpose, zone);
        }

        if (gpose != inGPose)
        {
            inGPose = gpose;
            changedAt = now;
            RemoveAll(gpose ? "GPose began" : "GPose ended");
        }

        if (zone != territory)
        {
            territory = zone;
            changedAt = now;
            RemoveAll("zone change");
        }

        var testing = testUntil > now && Broken.Length == 0;
        if (!world.Steady)
        {
            RemoveAll("not in the world");
            return;
        }

        if (!on && !testing)
        {
            if (Count > 0)
                RemoveAll("cum is off");
            ForgetLooks(now);
            return;
        }

        AskPenumbra(now);
        for (var i = 0; i < standIns.Length; i++)
        {
            var standIn = standIns[i];
            if (standIn == null)
                continue;

            if (!world.Still(standIn))
            {
                standIns[i] = null;
                Mark(standIn.Index, false);
                log($"cum: stand-in #{standIn.Index} removed (the game took it away)");
                continue;
            }

            world.Keep(standIn);
            Step(standIn, now);
        }

        if (now - renderedAt > RenderStaleMs)
        {
            foreach (var standIn in standIns)
            {
                if (standIn is { Stage: StandInStage.Ready, Visible: true })
                    standIn.Visible = world.Pose(standIn, null);
            }
        }

        var patience = Count >= MostStandIns || Array.TrueForAll(looks, look => look.InUse) ? UnwantedFullMs : UnwantedMs;
        foreach (var standIn in standIns)
        {
            if (standIn != null && now - standIn.LastWantedAt > patience)
                Remove(standIn, $"not wanted for {patience / 1000} s");
        }

        Prepare(now);
        MakeWanted(now);
        ReadTest(now);
        ForgetLooks(now);
    }

    private int Count
    {
        get
        {
            var count = 0;
            foreach (var standIn in standIns)
            {
                if (standIn != null)
                    count++;
            }

            return count;
        }
    }

    private StandIn? Find(int look, int k)
    {
        foreach (var standIn in standIns)
        {
            if (standIn != null && standIn.Look == look && standIn.K == k)
                return standIn;
        }

        return null;
    }

    /// <summary> Whether Penumbra is there, asked at most every 5 s. When it goes or comes back, the collections it had are gone, and so are the stand-ins. </summary>
    private bool AskPenumbra(long now)
    {
        if (now - penumbraAskedAt < AskEveryMs)
            return penumbraAnswers == true;

        penumbraAskedAt = now;
        bool answers;
        try
        {
            answers = penumbra.Answers();
        }
        catch (Exception)
        {
            answers = false;
        }

        var was = penumbraAnswers;
        penumbraAnswers = answers;
        if (answers == was)
            return answers;

        log(answers ? "cum: Penumbra answers" : "cum: Penumbra does not answer; cum needs it");
        if (was != null)
            ForgetCollections(answers ? "Penumbra came back" : "Penumbra went away", answers);
        return answers;
    }

    /// <summary> Removes every stand-in, and every look waits for a new collection.
    /// Old collections are deleted once Penumbra is back ("back"). </summary>
    private void ForgetCollections(string why, bool back)
    {
        RemoveAll(why);
        foreach (var look in looks)
        {
            if (back)
                DropCollection(look);
            look.Renewed = false;
            if (look.Stage == LookStage.Ready)
                look.Stage = LookStage.Collection;
        }
    }

    /// <summary> Each look that is wanted gets its files, then its collection. </summary>
    private void Prepare(long now)
    {
        foreach (var look in looks)
        {
            if (!look.InUse || now - look.LastWantedAt > LookKeptMs)
                continue;

            switch (look.Stage)
            {
                case LookStage.Waiting:
                    var (colour, step) = (look.Colour, look.Step);
                    look.Writing = filesInline ? Task.FromResult(files.Prepare(colour, step)) : Task.Run(() => files.Prepare(colour, step));
                    look.Stage = LookStage.Files;
                    goto case LookStage.Files;

                case LookStage.Files:
                    if (look.Writing is not { IsCompleted: true } writing)
                        break;

                    var prepared = writing.IsCompletedSuccessfully ? writing.Result : new CumFiles.Prepared { Problem = writing.Exception?.InnerException?.Message ?? "writing failed" };
                    if (!prepared.Ready)
                    {
                        Fail(look, now, $"its files could not be written: {prepared.Problem}");
                        break;
                    }

                    if (!filesTold)
                        log($"cum: host model row {CumAsset.HostRow} ({CumAsset.Model})");
                    if (!filesTold || prepared.Written > 0)
                        log($"cum: files ready in {files.Folder} (model v{CumFiles.AssetVersion}, {prepared.Vertices} vertices, {CumModelWriter.BoneCount} bones; {prepared.Written} written now)");
                    filesTold = true;

                    look.Stage = LookStage.Collection;
                    goto case LookStage.Collection;

                case LookStage.Collection:
                    if (!AskPenumbra(now))
                    {
                        look.Problem = "Needs Penumbra.";
                        break;
                    }

                    MakeCollection(look, now);
                    break;

                case LookStage.Failed:
                    if (now >= look.FailedUntil)
                    {
                        // Tried again from where it failed: a collection it has already is kept.
                        look.Stage = look.Collection != Guid.Empty ? LookStage.Ready
                            : look.Writing is { IsCompletedSuccessfully: true, Result.Ready: true } ? LookStage.Collection : LookStage.Waiting;
                        look.Problem = string.Empty;
                    }

                    break;
            }
        }
    }

    private void MakeCollection(StandInLook look, long now)
    {
        DropCollection(look);
        try
        {
            var made = penumbra.CreateCollection($"Entwine_cum_{look.Key}", out var id);
            if (made != 0 || id == Guid.Empty)
            {
                Fail(look, now, $"Penumbra made no collection (it answered {made})");
                return;
            }

            var added = penumbra.AddMod(ModTag, id, look.Writing!.Result.Files, string.Empty, 0);
            if (added != 0)
            {
                penumbra.DeleteCollection(id);
                Fail(look, now, $"Penumbra did not take the files (it answered {added})");
                return;
            }

            look.Collection = id;
            look.Stage = LookStage.Ready;
            look.Problem = string.Empty;
            log($"cum: look {look.Key} has Penumbra collection {id.ToString()[..8]}");
        }
        catch (Exception e)
        {
            penumbraAskedAt = long.MinValue / 2;
            Fail(look, now, $"Penumbra could not be asked: {e.GetType().Name}: {e.Message}");
        }
    }

    private void Fail(StandInLook look, long now, string why)
    {
        look.Stage = LookStage.Failed;
        look.FailedUntil = now + FailedForMs;
        look.Problem = why;
        log($"cum: look {look.Key}: {why}; tried again in {FailedForMs / 1000} s");
    }

    /// <summary> Makes one stand-in that a look asked for and does not have, at most one a call and one every quarter second, and none while Penumbra does not answer. </summary>
    private void MakeWanted(long now)
    {
        if (penumbraAnswers != true || now < noSlotUntil || now - turns.MadeAt < MakeEveryMs || (changedAt != 0 && now - changedAt < SettleMs))
            return;

        for (var l = 0; l < looks.Length; l++)
        {
            var look = looks[l];
            if (!look.InUse || look.Stage != LookStage.Ready)
                continue;

            for (var k = 0; k < MostPerLook; k++)
            {
                if (now - look.WantedAt[k] > WantedFreshMs || Find(l, k) != null)
                    continue;

                var free = Array.IndexOf(standIns, null);
                if (free < 0)
                {
                    if (!fullTold)
                        log($"cum: {MostStandIns} stand-ins are out, the most there can be; look {look.Key} waits");
                    fullTold = true;
                    return;
                }

                fullTold = false;
                if (!world.Player(out var at, out _))
                    return;

                turns.MadeAt = now;
                var made = world.Make(at - new Vector3(0f, 2f, 0f), inGPose);
                if (!made.Made)
                {
                    noSlotUntil = now + NoSlotWaitMs;
                    log($"cum: no free object for a stand-in; trying again in {NoSlotWaitMs / 1000} s");
                    return;
                }

                var standIn = new StandIn
                {
                    Look = l, K = k, Slot = (ushort)made.Slot, Index = made.Index, Address = made.Address,
                    Stage = StandInStage.Made, MadeAt = now, StageAt = now, LastWantedAt = now,
                };
                standIns[free] = standIn;
                Mark(made.Index, true);
                log($"cum: stand-in #{made.Index} made for look {look.Key}{(inGPose ? " (in GPose)" : string.Empty)}");
                return;
            }
        }
    }

    private void Step(StandIn standIn, long now)
    {
        var look = looks[standIn.Look];
        switch (standIn.Stage)
        {
            case StandInStage.Made:
                if (look.Stage != LookStage.Ready)
                {
                    if (look.Stage == LookStage.Failed || now - standIn.MadeAt > DrawWithinMs)
                        Remove(standIn, $"its look is not ready ({look.Problem})");
                    return;
                }

                try
                {
                    var unparented = penumbra.Unparent(standIn.Index);
                    if (unparented is not (0 or 1))
                    {
                        standIn.LastError = $"Penumbra did not unlink it from your character (it answered {unparented})";
                        if (standIn.Index is >= CutsceneFirst and <= CutsceneLast)
                        {
                            // Still somebody's copy, a forced collection would go on that character instead.
                            Fail(look, now, standIn.LastError);
                            Remove(standIn, standIn.LastError);
                            return;
                        }
                    }

                    var assigned = penumbra.Assign(look.Collection, standIn.Index, true);
                    if (assigned is not (0 or 1))
                    {
                        standIn.LastError = $"Penumbra did not give it the look's collection (it answered {assigned})";
                        Refused(standIn, look, assigned, now);
                        return;
                    }
                }
                catch (Exception e)
                {
                    PenumbraThrew(standIn, look, now, e);
                    return;
                }

                Advance(standIn, StandInStage.Assigned, now);
                return;

            case StandInStage.Assigned:
                if (now - standIn.StageAt > DrawWithinMs)
                {
                    Remove(standIn, $"not ready to be drawn within {DrawWithinMs / 1000} s");
                    return;
                }

                if (now - turns.DrawnAt < MakeEveryMs || !world.ReadyToDraw(standIn))
                    return;

                turns.DrawnAt = now;
                world.Draw(standIn);
                Advance(standIn, StandInStage.Drawing, now);
                return;

            case StandInStage.Drawing:
                if (++standIn.Frames < CheckAfterFrames)
                    return;

                var seen = world.Look(standIn);
                if (!seen.Body || seen.Hidden)
                {
                    if (now - standIn.StageAt > DrawWithinMs)
                        Remove(standIn, $"it had no body within {DrawWithinMs / 1000} s");
                    return;
                }

                if (Loading(seen) && now - standIn.StageAt < LoadWithinMs)
                    return;

                Check(standIn, look, seen, now);
                return;

            case StandInStage.Ready:
                var shown = world.Look(standIn);
                if (!shown.Body || shown.Hidden)
                {
                    // Redrawn from outside, such as Penumbra's "Redraw All": its body goes, and it is drawn again when the game is ready.
                    if (shown.Body)
                        world.Hide(standIn);
                    standIn.Visible = false;
                    standIn.Tries = 0;
                    log($"cum: stand-in #{standIn.Index} was redrawn from outside; drawn again");
                    Advance(standIn, StandInStage.Assigned, now);
                    return;
                }

                if (now - standIn.CheckedAt < CheckEveryMs)
                    return;

                if (Loading(shown))
                {
                    // Its model went and comes back: a redraw whose flags were gone before this saw them.
                    standIn.Visible = false;
                    standIn.Tries = 0;
                    log($"cum: stand-in #{standIn.Index} is loading its model again");
                    Advance(standIn, StandInStage.Drawing, now);
                    return;
                }

                Check(standIn, look, shown, now);
                return;
        }
    }

    /// <summary> A body whose model is not there yet, or ours with none of its bones yet: not wrong, only not done. </summary>
    private static bool Loading(in StandInSeen seen)
        => seen.ModelChara == CumAsset.HostRow
           && (string.IsNullOrEmpty(seen.ModelFile) || (seen.Bones == 0 && seen.ModelFile.EndsWith(CumFiles.ModelName, StringComparison.OrdinalIgnoreCase)));

    private static void Advance(StandIn standIn, StandInStage stage, long now)
    {
        standIn.Stage = stage;
        standIn.StageAt = now;
        standIn.Frames = 0;
    }

    /// <summary> The drawn model must be our file, on the host's model, with all 256 cum bones: then it is ready. Else it is redrawn, twice at most. </summary>
    private void Check(StandIn standIn, StandInLook look, in StandInSeen seen, long now)
    {
        standIn.CheckedAt = now;
        standIn.ModelFile = seen.ModelFile ?? string.Empty;
        standIn.BonesFound = seen.Bones;
        standIn.ModelRight = seen.ModelChara == CumAsset.HostRow && standIn.ModelFile.EndsWith(CumFiles.ModelName, StringComparison.OrdinalIgnoreCase);
        if (standIn.ModelRight && seen.Bones == CumSkeleton.Count)
        {
            if (standIn.Stage != StandInStage.Ready)
            {
                standIn.LastError = string.Empty;
                look.Renewed = false;
                Advance(standIn, StandInStage.Ready, now);
                log($"cum: stand-in #{standIn.Index} drawn, model {standIn.ModelFile}, {seen.Bones}/{CumSkeleton.Count} cum bones");
            }

            return;
        }

        standIn.LastError = seen.ModelChara != CumAsset.HostRow
            ? $"it shows model row {seen.ModelChara}, not {CumAsset.HostRow}"
            : !standIn.ModelRight
                ? $"it shows the model {(standIn.ModelFile.Length > 0 ? standIn.ModelFile : "(none)")}"
                : $"its skeleton has {seen.Bones}/{CumSkeleton.Count} cum bones";
        if (standIn.Tries < MostRedraws)
        {
            standIn.Tries++;
            standIn.Visible = false;
            if (seen.ModelChara != CumAsset.HostRow)
            {
                // A redraw keeps the row the game holds now: it is hidden, then given the host's row and drawn again.
                world.Hide(standIn);
                log($"cum: stand-in #{standIn.Index} has the wrong model ({standIn.LastError}); drawn again (try {standIn.Tries})");
                Advance(standIn, StandInStage.Assigned, now);
                return;
            }

            // Its look has no collection now (dropped after a failure): it goes, and the look makes a new one in its own time.
            if (look.Collection == Guid.Empty)
            {
                Remove(standIn, "its look has no collection now");
                return;
            }

            int assigned;
            try
            {
                assigned = penumbra.Assign(look.Collection, standIn.Index, true);
                if (assigned is 0 or 1)
                    penumbra.Redraw(standIn.Index);
            }
            catch (Exception e)
            {
                PenumbraThrew(standIn, look, now, e);
                return;
            }

            if (assigned is not (0 or 1))
            {
                standIn.LastError = $"Penumbra did not give it the look's collection again (it answered {assigned})";
                Refused(standIn, look, assigned, now);
                return;
            }

            log($"cum: stand-in #{standIn.Index} has the wrong model ({standIn.LastError}); redrawn (try {standIn.Tries})");
            Advance(standIn, StandInStage.Drawing, now);
            return;
        }

        Fail(look, now, $"the model did not load: {standIn.LastError}; see Help and fixes, Diagnostics");
        Remove(standIn, $"the model did not load after {MostRedraws} redraws");
    }

    /// <summary> Penumbra's answer when it does not know the collection (it was reloaded and forgot it). </summary>
    public const int CollectionMissing = 2;

    /// <summary> Penumbra refused to give a stand-in its collection. If it forgot the collection, make a new one.
    /// Otherwise only this stand-in goes, and its look waits a minute. </summary>
    private void Refused(StandIn standIn, StandInLook look, int answer, long now)
    {
        if (answer == CollectionMissing)
        {
            Renew(standIn.Look, now, standIn.LastError);
            return;
        }

        Remove(standIn, standIn.LastError);
        Fail(look, now, standIn.LastError);
    }

    /// <summary> Penumbra forgot a look's collection: remove its stand-ins and make a new collection.
    /// If that happens again before anything was drawn, the look waits a minute. </summary>
    private void Renew(int l, long now, string why)
    {
        var look = looks[l];
        RemoveLook(l, why);
        if (look.Stage == LookStage.Failed && now < look.FailedUntil)
            return;

        DropCollection(look);
        if (look.Renewed)
        {
            Fail(look, now, why);
            return;
        }

        look.Renewed = true;
        look.Stage = look.Writing is { IsCompletedSuccessfully: true, Result.Ready: true } ? LookStage.Collection : LookStage.Waiting;
        look.Problem = string.Empty;
        log($"cum: look {look.Key}: {why}; a new collection is made");
    }

    /// <summary> Penumbra did not answer: remove the look's stand-ins and its collection, and wait a minute.
    /// Penumbra is asked again on the next tick. </summary>
    private void PenumbraThrew(StandIn standIn, StandInLook look, long now, Exception e)
    {
        standIn.LastError = $"Penumbra could not be asked: {e.GetType().Name}: {e.Message}";
        penumbraAskedAt = long.MinValue / 2;
        RemoveLook(standIn.Look, standIn.LastError);
        DropCollection(look);
        Fail(look, now, standIn.LastError);
    }

    /// <summary> Every stand-in of a look goes. </summary>
    private void RemoveLook(int l, string why)
    {
        foreach (var standIn in standIns)
        {
            if (standIn != null && standIn.Look == l)
                Remove(standIn, why);
        }
    }

    /// <summary> While the test runs: once its stand-in was posed, four of its bones are read back from the game and held against the pose. </summary>
    private void ReadTest(long now)
    {
        if (testRead || testUntil <= now)
            return;

        var standIn = Find(testPose.Look, 0);
        if (standIn is not { Stage: StandInStage.Ready, Visible: true })
            return;

        testRead = true;
        var worst = 0f;
        var read = 0;
        foreach (var bone in CumTestPattern.Checked)
        {
            if (!world.ReadBack(standIn, bone, out var at))
                continue;

            read++;
            worst = MathF.Max(worst, Vector3.Distance(at, testPose.Bones[bone].At));
        }

        TestResult = read == CumTestPattern.Checked.Length
            ? $"Bones read back within {worst * 1000f:F2} mm."
            : $"Only {read} of {CumTestPattern.Checked.Length} bones could be read back.";
        log(read == CumTestPattern.Checked.Length
            ? $"cum: test pattern: bones read back within {worst * 1000f:F2} mm"
            : $"cum: test pattern: only {read} of {CumTestPattern.Checked.Length} bones could be read back");
    }

    /// <summary> A look nobody asked for in 30 s, with no stand-in left, goes from Penumbra and frees its place. </summary>
    private void ForgetLooks(long now)
    {
        for (var l = 0; l < looks.Length; l++)
        {
            var look = looks[l];
            if (!look.InUse || now - look.LastWantedAt <= LookKeptMs || HasStandIn(l))
                continue;

            DropCollection(look);
            look.InUse = false;
            look.Own = false;
            look.Stage = LookStage.Waiting;
        }
    }

    private bool HasStandIn(int look)
    {
        foreach (var standIn in standIns)
        {
            if (standIn != null && standIn.Look == look)
                return true;
        }

        return false;
    }

    private void DropCollection(StandInLook look)
    {
        if (look.Collection == Guid.Empty)
            return;

        try
        {
            var code = penumbra.DeleteCollection(look.Collection);
            log($"cum: look {look.Key}: its Penumbra collection is gone (it answered {code})");
        }
        catch (Exception e)
        {
            log($"cum: look {look.Key}: Penumbra could not be told to drop its collection: {e.GetType().Name}: {e.Message}");
        }

        look.Collection = Guid.Empty;
        if (look.Stage == LookStage.Ready)
            look.Stage = LookStage.Collection;
    }

    /// <summary> Takes a stand-in's body away now; it is deleted on the next tick, with the deformer's gate held. </summary>
    private void Remove(StandIn standIn, string why)
    {
        var at = Array.IndexOf(standIns, standIn);
        if (at < 0)
            return;

        standIns[at] = null;
        try
        {
            world.Hide(standIn);
        }
        catch (Exception e)
        {
            standIn.LastError = $"{e.GetType().Name}: {e.Message}";
        }

        standIn.Visible = false;
        if (doomedCount < doomed.Length)
            doomed[doomedCount++] = standIn;
        else
            Delete(standIn);
        log($"cum: stand-in #{standIn.Index} removed ({why})");
    }

    private void RemoveAll(string why)
    {
        foreach (var standIn in standIns)
        {
            if (standIn != null)
                Remove(standIn, why);
        }
    }

    private void DeleteDoomed()
    {
        for (var i = 0; i < doomedCount; i++)
        {
            Delete(doomed[i]!);
            doomed[i] = null;
        }

        doomedCount = 0;
    }

    private void Delete(StandIn standIn)
    {
        lock (gate)
        {
            try
            {
                if (world.Still(standIn))
                    world.Delete(standIn);
            }
            catch (Exception e)
            {
                log($"cum: stand-in #{standIn.Index} could not be deleted: {e.GetType().Name}: {e.Message}");
            }

            Mark(standIn.Index, false);
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;

        RemoveAll("Entwine unloads");
        DeleteDoomed();
        foreach (var look in looks)
            DropCollection(look);
        disposed = true;
    }
}
