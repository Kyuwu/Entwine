using System;
using System.Threading.Tasks;
using Entwine.Cum;

namespace Entwine.Companions;

using CumStandIn = Entwine.Cum.StandIn;

/// <summary> The character on this computer alone that the thing circling the user is drawn with: made, given our files through a Penumbra collection
/// of its own, drawn, checked and removed. Goes by the rules of the cum stand-ins (see <see cref="CumStandIns"/>), for one of them that is for everybody. </summary>
internal sealed class OrbiterBody : IDisposable
{
    public const string ModTag = "Entwine orbiter";

    /// <summary> How long it stays away after something did not work, and after the game had no room for it. </summary>
    public const long FailedForMs = 60_000, NoSlotWaitMs = 5000;

    /// <summary> Not placed for this long, it goes. </summary>
    public const long GoneWhenStaleMs = 3000;

    private readonly IStandInWorld world;
    private readonly IPenumbraTemp penumbra;
    private readonly OrbiterFiles files;
    private readonly StandInTurns turns;
    private readonly object gate;
    private readonly Action<string> log;
    private readonly bool filesInline;

    /// <summary> Which of the user's friends it is, from 0. </summary>
    private readonly int which;

    private OrbiterModel? model;
    private Task<CumFiles.Prepared>? writing;
    private Guid collection;
    private CumStandIn? body;

    /// <summary> Taken from the screen, and deleted in the next tick; it keeps its collection until then. </summary>
    private CumStandIn? doomed;
    private long waitUntil, changedAt, renderedAt = long.MinValue / 2, askedAt = long.MinValue / 2;
    private bool? answers;
    private bool started, inGPose, renewed, disposed;
    private uint territory;

    /// <summary> Where each of them is in the object table, or -1. </summary>
    private static readonly int[] Places = [-1, -1, -1];

    public OrbiterBody(IStandInWorld world, IPenumbraTemp penumbra, OrbiterFiles files, StandInTurns turns, object gate, Action<string> log, bool filesInline = false, int which = 0)
    {
        this.world = world;
        this.penumbra = penumbra;
        this.files = files;
        this.turns = turns;
        this.gate = gate;
        this.log = log;
        this.filesInline = filesInline;
        this.which = which;
    }

    /// <summary> True for a place in the object table that holds one of them: Entwine's own loops over characters leave those out. </summary>
    public static bool IsOrbiter(int objectIndex) => objectIndex >= 0 && Array.IndexOf(Places, objectIndex) >= 0;

    /// <summary> Drawn with our model: it can be posed. </summary>
    public bool Ready => body is { Stage: StandInStage.Ready };

    /// <summary> There is something of it with the game still. </summary>
    public bool Any => body != null || doomed != null;

    /// <summary> Why it does not show, in words for its card; empty while all is well. </summary>
    public string Problem { get; private set; } = string.Empty;

    /// <summary> The render pass: places it, or hides it with no pose. Called with the deformer's gate held. </summary>
    public void Render(CumStandInPose? pose)
    {
        renderedAt = world.Now;
        if (disposed || body is not { Stage: >= StandInStage.Drawing } it)
            return;

        it.Visible = world.Pose(it, it.Stage == StandInStage.Ready ? pose : null);
    }

    /// <summary> Every frame on the game's main thread: "wanted" is the model that is to be there, null for none. It goes at once when that changes. </summary>
    public void Tick(OrbiterModel? wanted)
    {
        if (disposed)
            return;

        var now = world.Now;
        Delete();
        var (gpose, zone) = (world.InGPose, world.Territory);
        if (started && (gpose != inGPose || zone != territory))
        {
            changedAt = now;
            Remove(gpose != inGPose ? (gpose ? "GPose began" : "GPose ended") : "zone change");
        }

        (started, inGPose, territory) = (true, gpose, zone);
        if (!world.Steady)
        {
            Remove("not in the world");
            return;
        }

        if (!ReferenceEquals(wanted, model))
        {
            Remove(wanted == null ? "sent away" : "another model");
            if (doomed != null || writing is { IsCompleted: false })
                return; // its collection goes after it, and the next one's files after its own

            DropCollection();
            (model, writing, waitUntil, renewed, Problem) = (wanted, null, 0, false, string.Empty);
        }

        if (model == null)
            return;

        // Nobody poses it. After a stutter that passes, and it is only hidden; when the render hook stopped it goes.
        var stale = now - renderedAt;
        if (stale > GoneWhenStaleMs)
        {
            Remove("nothing places it now");
            return;
        }

        AskPenumbra(now);
        if (body is { } it)
        {
            if (!world.Still(it))
            {
                Forget(it);
                log($"orbiter: #{it.Index} removed (the game took it away)");
                return;
            }

            world.Keep(it);
            if (stale > CumStandIns.RenderStaleMs && it is { Stage: StandInStage.Ready, Visible: true })
            {
                lock (gate)
                    it.Visible = world.Pose(it, null);
            }

            Step(it, now);
            return;
        }

        if (stale > CumStandIns.RenderStaleMs || now < waitUntil || doomed != null || !Prepared(now) || !Dressed(now))
            return;

        Make(now);
    }

    private void AskPenumbra(long now)
    {
        if (now - askedAt < CumStandIns.AskEveryMs)
            return;

        askedAt = now;
        bool there;
        try
        {
            there = penumbra.Answers();
        }
        catch (Exception)
        {
            there = false;
        }

        if (there == answers)
            return;

        if (answers != null)
        {
            // Its collections went with it, or are of no use to the one that came back.
            log(there ? "orbiter: Penumbra came back" : "orbiter: Penumbra went away");
            Remove(there ? "Penumbra came back" : "Penumbra went away");
            Delete();
            DropCollection();
            if (there)
                waitUntil = 0;
        }

        answers = there;
        if (there && Problem == NeedsPenumbra)
            Problem = string.Empty;
    }

    public const string NeedsPenumbra = "Needs Penumbra.";

    /// <summary> True once its files are written. </summary>
    private bool Prepared(long now)
    {
        var asked = model!;
        writing ??= filesInline ? Task.FromResult(files.Prepare(asked)) : Task.Run(() => files.Prepare(asked));
        if (!writing.IsCompleted)
            return false;

        if (writing.IsCompletedSuccessfully && writing.Result.Ready)
            return true;

        var why = writing.IsCompletedSuccessfully ? writing.Result.Problem : writing.Exception?.InnerException?.Message ?? "writing failed";
        writing = null;
        Fail(now, $"its files could not be made: {why}");
        return false;
    }

    /// <summary> True once Penumbra has a collection with its files. </summary>
    private bool Dressed(long now)
    {
        if (collection != Guid.Empty)
            return true;

        if (answers != true)
        {
            Problem = NeedsPenumbra;
            return false;
        }

        try
        {
            var made = penumbra.CreateCollection(which == 0 ? $"Entwine_orbiter_{model!.Id}" : $"Entwine_orbiter{which + 1}_{model!.Id}", out var id);
            if (made != 0 || id == Guid.Empty)
            {
                Fail(now, $"Penumbra made no collection (it answered {made})");
                return false;
            }

            collection = id;
            var added = penumbra.AddMod(ModTag, id, writing!.Result.Files, string.Empty, 0);
            if (added == 0)
                return true;

            DropCollection();
            Fail(now, $"Penumbra did not take the files (it answered {added})");
        }
        catch (Exception e)
        {
            Threw(now, e);
        }

        return false;
    }

    private void Make(long now)
    {
        if (now - turns.MadeAt < CumStandIns.MakeEveryMs || (changedAt != 0 && now - changedAt < CumStandIns.SettleMs) || !world.Player(out var at, out _))
            return;

        turns.MadeAt = now;
        var made = world.Make(at with { Y = at.Y - 2f }, inGPose);
        if (!made.Made)
        {
            waitUntil = now + NoSlotWaitMs;
            Problem = "The game has no room for it right now.";
            log($"orbiter: no free object; trying again in {NoSlotWaitMs / 1000} s");
            return;
        }

        body = new CumStandIn { Slot = (ushort)made.Slot, Index = made.Index, Address = made.Address, Stage = StandInStage.Made, MadeAt = now, StageAt = now };
        Places[which] = made.Index;
        log($"orbiter: #{made.Index} made for {model!.Id}{(inGPose ? " (in GPose)" : string.Empty)}");
    }

    private void Step(CumStandIn it, long now)
    {
        switch (it.Stage)
        {
            case StandInStage.Made:
                try
                {
                    var unparented = penumbra.Unparent(it.Index);
                    if (unparented is not (0 or 1) && it.Index is >= CumStandIns.CutsceneFirst and <= CumStandIns.CutsceneLast)
                    {
                        // Still the user's copy to Penumbra: its collection would go on them instead.
                        Fail(now, $"Penumbra did not unlink it from your character (it answered {unparented})");
                        return;
                    }

                    if (!Assign(it, now))
                        return;
                }
                catch (Exception e)
                {
                    Threw(now, e);
                    return;
                }

                Advance(it, StandInStage.Assigned, now);
                return;

            case StandInStage.Assigned:
                if (now - it.StageAt > CumStandIns.DrawWithinMs)
                {
                    Fail(now, "the game did not draw it");
                    return;
                }

                // Whoever took its body away, such as Penumbra, has drawn it again already.
                if (it.Tries == 0 && world.Look(it) is { Body: true, Hidden: false })
                {
                    Advance(it, StandInStage.Drawing, now);
                    return;
                }

                if (now - turns.DrawnAt < CumStandIns.MakeEveryMs || !world.ReadyToDraw(it))
                    return;

                turns.DrawnAt = now;
                world.Draw(it);
                Advance(it, StandInStage.Drawing, now);
                return;

            case StandInStage.Drawing:
                if (++it.Frames < CumStandIns.CheckAfterFrames)
                    return;

                var seen = world.Look(it);
                if (!seen.Body || seen.Hidden)
                {
                    if (now - it.StageAt > CumStandIns.DrawWithinMs)
                        Fail(now, "the game did not draw it");
                    return;
                }

                if (Loading(seen) && now - it.StageAt < CumStandIns.LoadWithinMs)
                    return;

                Check(it, seen, now);
                return;

            case StandInStage.Ready:
                var shown = world.Look(it);
                if (!shown.Body || shown.Hidden)
                {
                    // Redrawn from outside, such as Penumbra's "Redraw All".
                    if (shown.Body)
                        world.Hide(it);
                    it.Tries = 0;
                    Advance(it, StandInStage.Assigned, now);
                    return;
                }

                if (now - it.CheckedAt < CumStandIns.CheckEveryMs)
                    return;

                if (Loading(shown))
                {
                    it.Tries = 0;
                    Advance(it, StandInStage.Drawing, now);
                    return;
                }

                Check(it, shown, now);
                return;
        }
    }

    private static void Advance(CumStandIn it, StandInStage stage, long now) => (it.Stage, it.StageAt, it.Frames) = (stage, now, 0);

    private bool Ours(in StandInSeen seen) => seen.ModelFile is { } file && file.EndsWith(OrbiterFiles.ModelName(model!), StringComparison.OrdinalIgnoreCase);

    /// <summary> Not wrong, only not done: no model yet, or ours with no bones yet. </summary>
    private bool Loading(in StandInSeen seen)
        => seen.ModelChara == CumAsset.HostRow && (string.IsNullOrEmpty(seen.ModelFile) || (seen.Bones == 0 && Ours(seen)));

    /// <summary> It must be the host's model with our file and our bones; else it is drawn again, twice at most. </summary>
    private void Check(CumStandIn it, in StandInSeen seen, long now)
    {
        it.CheckedAt = now;
        var row = seen.ModelChara == CumAsset.HostRow;
        if (row && Ours(seen) && seen.Bones == CumSkeleton.Count)
        {
            if (it.Stage != StandInStage.Ready)
            {
                (renewed, Problem) = (false, string.Empty);
                Advance(it, StandInStage.Ready, now);
                log($"orbiter: #{it.Index} drawn, model {seen.ModelFile}");
            }

            return;
        }

        var wrong = $"row {seen.ModelChara}, model {(string.IsNullOrEmpty(seen.ModelFile) ? "(none)" : seen.ModelFile)}, {seen.Bones} bones";
        if (++it.Tries > CumStandIns.MostRedraws)
        {
            Fail(now, $"its model did not load ({wrong})");
            return;
        }

        log($"orbiter: #{it.Index} is not right ({wrong}); drawn again (try {it.Tries})");
        if (!row)
        {
            world.Hide(it);
            Advance(it, StandInStage.Assigned, now);
            return;
        }

        try
        {
            if (!Assign(it, now))
                return;
            penumbra.Redraw(it.Index);
        }
        catch (Exception e)
        {
            Threw(now, e);
            return;
        }

        Advance(it, StandInStage.Drawing, now);
    }

    /// <summary> Gives it its collection. When Penumbra has forgotten that one, it is made anew, once. </summary>
    private bool Assign(CumStandIn it, long now)
    {
        var assigned = penumbra.Assign(collection, it.Index, true);
        if (assigned is 0 or 1)
            return true;

        if (assigned == CumStandIns.CollectionMissing && !renewed)
        {
            Remove("Penumbra forgot its collection; a new one is made");
            Delete();
            DropCollection();
            renewed = true;
            return false;
        }

        Fail(now, $"Penumbra did not give it its collection (it answered {assigned})");
        return false;
    }

    private void Threw(long now, Exception e)
    {
        askedAt = long.MinValue / 2;
        Fail(now, $"Penumbra could not be asked: {e.GetType().Name}: {e.Message}");
    }

    /// <summary> It goes, with its collection, and is tried again in a minute. </summary>
    private void Fail(long now, string why)
    {
        Remove(why);
        Delete();
        DropCollection();
        waitUntil = now + FailedForMs;
        Problem = "It could not be drawn. Entwine tries again in a minute; the log says why.";
        log($"orbiter: {why}; tried again in {FailedForMs / 1000} s");
    }

    private void DropCollection()
    {
        if (collection == Guid.Empty)
            return;

        try
        {
            penumbra.DeleteCollection(collection);
        }
        catch (Exception e)
        {
            log($"orbiter: Penumbra could not be told to drop its collection: {e.GetType().Name}: {e.Message}");
        }

        collection = Guid.Empty;
    }

    /// <summary> Takes its body from the screen now; it is deleted in the next tick. </summary>
    private void Remove(string why)
    {
        if (body is not { } it)
            return;

        Delete();
        (body, doomed) = (null, it);
        it.Visible = false;
        try
        {
            world.Hide(it);
        }
        catch (Exception e)
        {
            log($"orbiter: #{it.Index} could not be hidden: {e.GetType().Name}: {e.Message}");
        }

        log($"orbiter: #{it.Index} removed ({why})");
    }

    private void Delete()
    {
        if (doomed is not { } it)
            return;

        doomed = null;
        lock (gate)
        {
            try
            {
                if (world.Still(it))
                    world.Delete(it);
            }
            catch (Exception e)
            {
                log($"orbiter: #{it.Index} could not be deleted: {e.GetType().Name}: {e.Message}");
            }

            Places[which] = -1;
        }
    }

    private void Forget(CumStandIn it)
    {
        if (ReferenceEquals(body, it))
            body = null;
        Places[which] = -1;
    }

    /// <summary> All of it goes now: the character and its collection. </summary>
    public void Clear(string why)
    {
        Remove(why);
        Delete();
        DropCollection();
        model = null;
        writing = null;
    }

    public void Dispose()
    {
        if (disposed)
            return;

        Clear("Entwine unloads");
        files.Dispose();
        disposed = true;
    }
}
