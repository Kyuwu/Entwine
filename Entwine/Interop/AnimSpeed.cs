using System;
using System.Diagnostics;
using System.Threading;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using Entwine.Deform;
using Entwine.Intimate;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace Entwine.Interop;

/// <summary>
/// Sets the speed two characters play their looping animations at, for the pace of intimate mode: the user's own
/// character and the one it is with, on this computer only. Nothing is sent anywhere, and no other character is
/// ever written to.
/// </summary>
/// <remarks>
/// The game keeps one number per character that every animation of it plays at (TimelineContainer.OverallSpeed) and
/// works it out anew in one function (CalculateAndApplyOverallSpeed). Both are public game structures of
/// FFXIVClientStructs, and the function is hooked at the address FFXIVClientStructs resolves: Entwine brings no
/// signature of its own. After the game's function has run for one of the two, its own value is remembered and that
/// value times the pace written in its stead; the same is written once a frame from the render hook, in case the
/// game does not run its function every frame. What is written is always the remembered value times the pace,
/// never a value read back and multiplied again (see <see cref="PaceModel"/>).
///
/// What can go wrong with a game patch, and what happens then:
///   the function is not found, lies outside the game, or the hook cannot be made: no hook and no write, ever;
///   a character is not laid out as expected, or its speed is no number between -4 and 4: everything written goes
///     back and this switches itself off for good;
///   something else puts its own value back every frame: everything goes back, and this stays off until intimate
///     mode next begins or the zone changes;
///   anything throws: caught here, switched off, never passed on to the game.
/// In each case <see cref="Works"/> is false, the pace still drives Entwine's own motion, and the menu says so.
/// </remarks>
internal sealed unsafe class AnimSpeed : IPaceWriter, IDisposable
{
    // After this many frames of the game in which nobody asked for a frame here, everything goes back by itself.
    private const int QuietAfter = 4;

    private delegate byte SpeedDelegate(nint container);

    private readonly Func<bool> allowed;
    private readonly PaceModel model = new();
    private readonly Speeds speeds = new();

    // Guards the model and the two places. Nothing that takes another lock is called with it held, and the game's
    // own function never runs inside it, so it cannot be part of a deadlock whichever thread the game calls on.
    private readonly object sync = new();

    private Hook<SpeedDelegate>? hook;
    private volatile SpeedDelegate? original;
    private bool watching;

    // The two characters' timeline containers this frame, for the detour to tell at a glance whether a call is for
    // one of them; 0 for none.
    private nint placeA, placeB;
    private int inDetour, quietFrames;
    private volatile bool failed, contested, disposed;
    private long since;

    /// <summary> Why this does not write, in words for the log; null while it works. </summary>
    public string? Failure { get; private set; }

    /// <summary> Where the hooked function is in the game, for the log. </summary>
    public long ModuleOffset { get; private set; }

    public bool Works => hook != null && !failed && !contested && !disposed;

    /// <param name="allowed">
    /// True while speeds may be written at all: Entwine on, adult content on, intimate mode's switch on. The moment
    /// it says no, everything goes back at once and nothing is written.
    /// </param>
    public AnimSpeed(Func<bool> allowed)
    {
        this.allowed = allowed;
        try
        {
            var address = TimelineContainer.Addresses.CalculateAndApplyOverallSpeed.Value;
            if (address == nint.Zero)
            {
                Off("the game's own speed function was not found (the game was probably patched)");
                return;
            }

            // An address outside the game itself is no function of the game: do not guess.
            var module = Plugin.SigScanner.Module;
            var offset = (long)address - (long)module.BaseAddress;
            if (offset <= 0 || offset >= module.ModuleMemorySize)
            {
                Off("the game's own speed function lies outside the game");
                return;
            }

            ModuleOffset = offset;
            hook = Plugin.Interop.HookFromAddress<SpeedDelegate>(address, Detour);
            original = hook.Original;
            hook.Enable();
            Plugin.Framework.Update += Watch;
            watching = true;
            FileLog.Write($"animation speed: ready (the game's speed function at ffxiv_dx11.exe+{offset:X})");
        }
        catch (Exception e)
        {
            try
            {
                hook?.Dispose();
            }
            catch (Exception)
            {
                // Nothing more to do about a hook that never was.
            }

            hook = null;
            original = null;
            Off($"the hook could not be made ({e.GetType().Name}: {e.Message})");
        }
    }

    private void Off(string why)
    {
        Failure = why;
        failed = true;
        FileLog.Write($"animation speed: off, {why}. The pace still moves Entwine's own motion.");
        try
        {
            Plugin.Log.Warning($"Entwine does not change animation speeds: {why}.");
        }
        catch (Exception)
        {
            // The log is not worth an error.
        }
    }

    // ---- the game's own function ----

    private byte Detour(nint container)
    {
        // For a moment while the hook is being made, the detour is in before the way to the game's own function is
        // known here. A call in that moment is answered "the speed did not change": the game works it out again soon.
        var game = original;
        if (game == null)
            return 0;

        // The game's own work always runs, first, with its own argument, whatever happens on this side.
        Interlocked.Increment(ref inDetour);
        try
        {
            var result = game(container);
            if (failed || disposed || contested || (container != Volatile.Read(ref placeA) && container != Volatile.Read(ref placeB)))
                return result;

            try
            {
                return After(container) ? (byte)1 : result;
            }
            catch (Exception e)
            {
                // Whatever went wrong on this side stays on this side: off, and the game gets its own answer.
                try
                {
                    Trip($"an error after the game's speed function ({e.GetType().Name}: {e.Message})", false);
                }
                catch (Exception)
                {
                    failed = true;
                }

                return result;
            }
        }
        finally
        {
            Interlocked.Decrement(ref inDetour);
        }
    }

    /// <summary> After the game set the speed of one of the two: its value is remembered and the paced one written. True when the speed is now another than the game left. </summary>
    private bool After(nint container)
    {
        string? why = null;
        var changed = false;
        lock (sync)
        {
            if (failed || disposed || contested)
                return false;

            // The character this container belongs to must be the one it sits in, and one of the two.
            var owner = (nint)((TimelineContainer*)container)->OwnerObject;
            if (owner == 0 || Speeds.ContainerOf(owner) != container || !Speeds.Knows(owner, out var mark))
                return false;

            changed = model.Game(owner, mark, speeds);
            if (model.Fault)
                why = model.FaultWhy;
        }

        if (why != null)
            Trip(why, false);
        return changed;
    }

    // ---- once a frame ----

    public void Write(in PaceTarget own, in PaceTarget partner, float speed, float dt)
    {
        if (!Works)
            return;

        try
        {
            string? why = null;
            string? left = null;
            var soft = false;
            var may = allowed();
            lock (sync)
            {
                quietFrames = 0;
                if (!may)
                {
                    left = Release("given back (a switch is off)");
                }
                else
                {
                    var a = Who(own);
                    var b = Who(partner);
                    if (speeds.Broken != null)
                    {
                        why = speeds.Broken;
                    }
                    else
                    {
                        if (!model.Tracking)
                            since = Stopwatch.GetTimestamp();

                        model.Frame(a, b, speed, dt, speeds);
                        if (model.Fault)
                        {
                            why = model.FaultWhy;
                        }
                        else if (model.Contested)
                        {
                            soft = true;
                            why = "something else sets the speed again every frame, so the pace does not hold";
                        }
                        else
                        {
                            Volatile.Write(ref placeA, Speeds.ContainerOf(model.Own.Place));
                            Volatile.Write(ref placeB, Speeds.ContainerOf(model.Partner.Place));
                        }
                    }
                }
            }

            if (left != null)
                FileLog.Write(left);
            if (why != null)
                Trip(why, soft);
        }
        catch (Exception e)
        {
            Trip($"an error while setting the speed ({e.GetType().Name}: {e.Message})", false);
        }
    }

    /// <summary> One of the two as the model takes it: where it is this frame, and what it says of itself. Anything that is no character counts as not drawn. </summary>
    private PaceWho Who(in PaceTarget target)
    {
        if (target.ObjectIndex < 0)
            return PaceWho.Nobody;

        var paced = target.Loops && !target.OneOff;
        var place = target.Character;
        if (place == 0 || !Speeds.Knows(place, out var mark))
            return new PaceWho(0, target.ObjectIndex, target.GameObjectId, 0, paced);

        // The game's own pointer from the timelines back to their character must lead back here. If it does not,
        // nothing is where Entwine expects it, and nothing is read or written at all.
        if ((nint)((Character*)place)->Timeline.OwnerObject != place)
        {
            speeds.Broken = "a character is not laid out as expected (the game was probably patched)";
            return new PaceWho(0, target.ObjectIndex, target.GameObjectId, 0, paced);
        }

        return new PaceWho(place, target.ObjectIndex, target.GameObjectId, mark, paced);
    }

    public void GiveBack()
    {
        if (disposed)
            return;

        try
        {
            string? left;
            lock (sync)
            {
                left = Release("given back");

                // A pace that did not hold gets a new try the next time intimate mode begins.
                TryAgain();
            }

            if (left != null)
                FileLog.Write(left);
        }
        catch (Exception e)
        {
            Trip($"an error while giving the speeds back ({e.GetType().Name}: {e.Message})", false);
        }
    }

    public void Forget()
    {
        lock (sync)
        {
            // The characters are gone: nothing is written. A pace that did not hold gets a new try in the new place.
            model.Forget();
            Volatile.Write(ref placeA, 0);
            Volatile.Write(ref placeB, 0);
            TryAgain();
        }
    }

    /// <summary> After a pace that did not hold: it may be tried again. With the lock held, and with nobody tracked. </summary>
    private void TryAgain()
    {
        if (!contested || failed)
            return;

        model.Forget();
        contested = false;
        Failure = null;
    }

    /// <summary>
    /// Every remembered speed goes back exactly as the game had it, where the character is still there and Entwine's
    /// value still the one in it; nobody is tracked after. With the lock held. Returns one line for the log when
    /// anything had been tracked.
    /// </summary>
    private string? Release(string why)
    {
        Volatile.Write(ref placeA, 0);
        Volatile.Write(ref placeB, 0);
        if (!model.Tracking)
            return null;

        var (frames, calls, unseen) = (model.Frames, model.GameCalls, model.Unseen);
        var (own, partner) = (model.Own, model.Partner);
        model.GiveBack(speeds);
        var seconds = Stopwatch.GetElapsedTime(since).TotalSeconds;
        return $"animation speed: {why} after {seconds:F1} s, {frames} frames. The game's speed function ran {calls} times for the two; {unseen} times a speed came from somewhere else. "
               + $"The game's own speeds: x{own.Base:F2}{(partner.Named ? $" and x{partner.Base:F2}" : string.Empty)}. {model.Writes} writes.";
    }

    /// <summary>
    /// Switches this off: for good, or (a pace that does not hold) for this time round. Whatever is still written goes
    /// back: at once on the thread the game's own frame runs on, otherwise at the next frame of the game (see
    /// <see cref="Watch"/>), because only there is a character safe to look up and write to.
    /// </summary>
    private void Trip(string why, bool soft)
    {
        string? left = null;
        lock (sync)
        {
            if (failed || (soft && contested))
                return;

            Failure = why;
            if (soft)
                contested = true;
            else
                failed = true;

            Volatile.Write(ref placeA, 0);
            Volatile.Write(ref placeB, 0);
            try
            {
                if (Plugin.Framework.IsInFrameworkUpdateThread)
                    left = Release("given back");
            }
            catch (Exception)
            {
                // Giving back failed as well: the characters are left as they are, and forgotten.
                model.Forget();
            }
        }

        if (left != null)
            FileLog.Write(left);
        FileLog.Write($"animation speed: off{(soft ? " for now" : string.Empty)}, {why}. The pace still moves Entwine's own motion.");
        try
        {
            if (soft)
                Plugin.Log.Information($"Entwine leaves animation speeds alone for now: {why}.");
            else
                Plugin.Log.Warning($"Entwine no longer changes animation speeds: {why}.");
        }
        catch (Exception)
        {
            // The log is not worth an error.
        }
    }

    // ---- the game's own frame ----

    /// <summary>
    /// Every frame of the game while the hook is in, on the game's own thread. If nobody has asked for a frame here
    /// for a few of them (the render hook stopped, or Entwine went off in a way that never reached this), or a
    /// switch is off, everything goes back by itself. And after a failure, what could not be given back where it
    /// happened goes back here, and the hook is taken out.
    /// </summary>
    private void Watch(IFramework framework)
    {
        try
        {
            string? left = null;
            if (failed)
            {
                Plugin.Framework.Update -= Watch;
                watching = false;
                lock (sync)
                    left = Release("given back");
                hook?.Disable();
            }
            else
            {
                var may = allowed();
                lock (sync)
                {
                    if (!model.Tracking)
                        return;

                    quietFrames++;
                    if (quietFrames > QuietAfter)
                        left = Release("given back (no frame asked for it any more)");
                    else if (!may)
                        left = Release("given back (a switch is off)");
                }
            }

            if (left != null)
                FileLog.Write(left);
        }
        catch (Exception e)
        {
            Trip($"an error while watching the speeds ({e.GetType().Name}: {e.Message})", false);
        }
    }

    /// <summary>
    /// As the plugin unloads. The detour goes first, and only once no call is inside it any more; nothing it uses is
    /// touched before that. Then whatever is still written goes back, on the game's own thread. Safe to call twice,
    /// and after it nothing here does anything.
    /// </summary>
    public void Dispose()
    {
        if (disposed)
            return;

        // From here the detour only passes the game's own call on, and nothing new is written.
        disposed = true;
        try
        {
            if (watching)
                Plugin.Framework.Update -= Watch;
            watching = false;
        }
        catch (Exception)
        {
            // Nothing to take off.
        }

        try
        {
            hook?.Disable();

            // Whatever call is inside the detour right now gets out before the detour is taken away.
            var until = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 4;
            var spin = new SpinWait();
            while (Volatile.Read(ref inDetour) > 0 && Stopwatch.GetTimestamp() < until)
                spin.SpinOnce();
            hook?.Dispose();
        }
        catch (Exception e)
        {
            FileLog.Write($"animation speed: the hook did not come out cleanly ({e.GetType().Name}: {e.Message})");
        }

        hook = null;

        // Only now, with the detour gone: what is still written goes back. Intimate mode gives everything back
        // before this is reached, so there is normally nothing left.
        try
        {
            string? left = null;
            lock (sync)
            {
                if (Plugin.Framework.IsInFrameworkUpdateThread)
                    left = Release("given back as Entwine unloads");
                else
                    model.Forget();
            }

            if (left != null)
                FileLog.Write(left);
        }
        catch (Exception e)
        {
            FileLog.Write($"animation speed: could not give the speeds back while unloading ({e.GetType().Name}: {e.Message})");
        }
    }

    /// <summary> The game's memory as the model needs it: the one number per character, and whether a character is still where it was. </summary>
    private sealed class Speeds : IPaceGame
    {
        /// <summary> Set when a character turns out not to be laid out as expected: the reason, for the log. </summary>
        public string? Broken;

        /// <summary> Where a character keeps its animations' speed and the rest of its timelines; 0 for nobody. </summary>
        public static nint ContainerOf(nint place) => place == 0 ? 0 : (nint)(&((Character*)place)->Timeline);

        /// <summary>
        /// True for a character (only those have animations to pace), with what it says of itself: its place in the
        /// game's object table and its id. Only plain reads of the object, no call into the game.
        /// </summary>
        public static bool Knows(nint place, out ulong mark)
        {
            mark = 0;
            if (place == 0)
                return false;

            var actor = (GameObject*)place;
            if (actor->ObjectKind is not (ObjectKind.Pc or ObjectKind.BattleNpc or ObjectKind.EventNpc or ObjectKind.Retainer or ObjectKind.Companion))
                return false;

            mark = ((ulong)actor->ObjectIndex << 32) | actor->EntityId;
            return true;
        }

        public float Read(nint place) => ((Character*)place)->Timeline.OverallSpeed;

        public void Write(nint place, float speed) => ((Character*)place)->Timeline.OverallSpeed = speed;

        /// <summary> A place from an earlier frame is only good while the game's own table still has that very object in the same row, saying the same of itself. </summary>
        public bool Still(nint place, ulong mark)
        {
            var manager = GameObjectManager.Instance();
            if (manager == null || place == 0)
                return false;

            var index = (int)(mark >> 32);
            var objects = manager->Objects.IndexSorted;
            if (index < 0 || index >= objects.Length || (nint)objects[index].Value != place)
                return false;

            return Knows(place, out var now) && now == mark && (nint)((Character*)place)->Timeline.OwnerObject == place;
        }
    }
}
