using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using Entwine.Deform;
using Entwine.Intimate;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace Entwine.Interop;

/// <summary> Sets the speed characters play their looping animations at, on this computer only: the pace of intimate mode for the user's own character and the one it is with, and the speed a character's setup asks for. </summary>
internal sealed unsafe class AnimSpeed : IPaceWriter, IDisposable
{
    private const int QuietAfter = 4;

    private delegate byte SpeedDelegate(nint container);

    private readonly Func<bool> allowed;
    private readonly PaceModel model = new();
    private readonly Speeds speeds = new();

    private readonly object sync = new();

    private Hook<SpeedDelegate>? hook;
    private volatile SpeedDelegate? original;
    private bool watching;

    private bool made, hooked;
    private Action<bool>? turn;

    private readonly nint[] places = new nint[PaceModel.MostTracks];
    private readonly PaceAsk[] beside = new PaceAsk[PaceModel.MostTracks];
    private readonly PaceWant[] wants = new PaceWant[PaceModel.MostTracks];
    private int besideCount, besideFresh;
    private int inDetour, quietFrames;
    private volatile bool failed, contested, disposed;
    private long since;

    /// <summary> Why this does not write, in words for the log; null while it works. </summary>
    public string? Failure { get; private set; }

    /// <summary> Where the hooked function is in the game, for the log. </summary>
    public long ModuleOffset { get; private set; }

    /// <summary> Where the game calls its speed function: the update of a character's timelines, which passes the character's timeline container and then updates two more of its parts. </summary>
    internal const string SpeedCall = "E8 ?? ?? ?? ?? 48 8D 8B ?? ?? ?? ?? 48 8B 01 FF 50 ?? 48 8D 8B ?? ?? ?? ?? 48 8B 01 FF 50 ?? F6 83 ?? ?? ?? ?? 01";

    /// <summary> True while it can write, as far as is known: before the hook is first needed that is not known yet, and it counts as working. </summary>
    public bool Works => (!made || hook != null) && !failed && !contested && !disposed;

    /// <summary> True while the hook is in the game: only while intimate mode sets a speed. </summary>
    public bool Hooked => hooked;

    public AnimSpeed(Func<bool> allowed) => this.allowed = allowed;

    /// <summary> The search for <see cref="SpeedCall"/>, begun with the plugin, off the game's thread: it takes a tenth of a second,
    /// which was felt when intimate mode first began. </summary>
    private readonly Task<nint> search = Task.Run(FindCall);

    /// <summary> The first time a speed is to be set: the hook is made, not yet put in. </summary>
    private bool Make()
    {
        if (made)
            return hook != null;

        made = true;
        try
        {
            var known = TimelineContainer.Addresses.CalculateAndApplyOverallSpeed.Value;
            var called = search.GetAwaiter().GetResult();
            var address = called != nint.Zero ? called : known;
            if (address == nint.Zero)
            {
                Off("the game's own speed function was not found (the game was probably patched)");
                return false;
            }

            var module = Plugin.SigScanner.Module;
            var offset = (long)address - (long)module.BaseAddress;
            if (offset <= 0 || offset >= module.ModuleMemorySize)
            {
                Off("the game's own speed function lies outside the game");
                return false;
            }

            ModuleOffset = offset;
            var created = Plugin.Interop.HookFromAddress<SpeedDelegate>(address, Detour);
            hook = created;
            original = created.Original;
            turn = on =>
            {
                if (on)
                    created.Enable();
                else
                    created.Disable();
            };
            var from = address == known ? "as FFXIVClientStructs has it" : known == nint.Zero ? "found by its call" : $"found by its call; FFXIVClientStructs says +{(long)known - (long)module.BaseAddress:X}";
            FileLog.Write($"animation speed: ready (the game's speed function at ffxiv_dx11.exe+{offset:X}, {from})");
            return true;
        }
        catch (Exception e)
        {
            try
            {
                hook?.Dispose();
            }
            catch (Exception)
            {
            }

            hook = null;
            original = null;
            turn = null;
            Off($"the hook could not be made ({e.GetType().Name}: {e.Message})");
            return false;
        }
    }

    /// <summary> Puts the hook in, and has the game's frames watched, while speeds are set. </summary>
    private bool Engage()
    {
        if (!Make() || failed || disposed)
            return false;

        if (!hooked)
        {
            turn?.Invoke(true);
            hooked = true;
        }

        if (!watching)
        {
            Plugin.Framework.Update += Watch;
            watching = true;
        }

        return true;
    }

    /// <summary> Takes the hook out of the game again, and stops watching its frames: every speed is back as the game had it. </summary>
    private void Disengage()
    {
        try
        {
            if (hooked)
            {
                hooked = false;
                turn?.Invoke(false);
            }
        }
        catch (Exception e)
        {
            FileLog.Write($"animation speed: the hook did not come out cleanly ({e.GetType().Name}: {e.Message})");
        }

        if (watching)
        {
            watching = false;
            Plugin.Framework.Update -= Watch;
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
        }
    }

    /// <summary> Where the game calls its speed function (see <see cref="SpeedCall"/>), or 0 when that call is not found in exactly one place. </summary>
    private static nint FindCall()
    {
        try
        {
            var scanner = Plugin.SigScanner;
            if (scanner.ScanAllText(SpeedCall).Length != 1)
                return nint.Zero;
            return scanner.TryScanText(SpeedCall, out var called) ? called : nint.Zero;
        }
        catch (Exception)
        {
            return nint.Zero;
        }
    }

    private byte Detour(nint container)
    {
        var game = original;
        if (game == null)
            return 0;

        Interlocked.Increment(ref inDetour);
        try
        {
            var result = game(container);
            if (failed || disposed || contested || !Paced(container))
                return result;

            try
            {
                return After(container) ? (byte)1 : result;
            }
            catch (Exception e)
            {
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

    /// <summary> True when this container belongs to a character whose speed is set. </summary>
    private bool Paced(nint container)
    {
        if (container == 0)
            return false;

        for (var i = 0; i < places.Length; i++)
        {
            if (Volatile.Read(ref places[i]) == container)
                return true;
        }

        return false;
    }

    private void ClearPlaces()
    {
        for (var i = 0; i < places.Length; i++)
            Volatile.Write(ref places[i], 0);
    }

    /// <summary> After the game set the speed of one of the two: its value is remembered and the paced one written. </summary>
    private bool After(nint container)
    {
        string? why = null;
        var changed = false;
        lock (sync)
        {
            if (failed || disposed || contested)
                return false;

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

    public void Write(in PaceTarget own, in PaceTarget partner, float speed, float dt) => Write(own, partner, speed, speed, dt);

    public void Write(in PaceTarget own, in PaceTarget partner, float speed, float partnerSpeed, float dt)
    {
        Span<PaceAsk> asks = stackalloc PaceAsk[PaceModel.MostTracks];
        var count = 0;
        asks[count++] = new PaceAsk(own, speed);
        asks[count++] = new PaceAsk(partner, partnerSpeed);
        lock (sync)
        {
            if (besideFresh > 0)
            {
                besideFresh--;
                for (var i = 0; i < besideCount && count < asks.Length; i++)
                    asks[count++] = beside[i];
            }
        }

        WriteAll(asks[..count], dt);
    }

    public void Beside(ReadOnlySpan<PaceAsk> asks)
    {
        lock (sync)
        {
            besideCount = Math.Min(asks.Length, beside.Length);
            asks[..besideCount].CopyTo(beside);
            besideFresh = 3;
        }
    }

    public void WriteAll(ReadOnlySpan<PaceAsk> asks, float dt)
    {
        if (!Works)
            return;

        try
        {
            string? why = null;
            string? left = null;
            var soft = false;
            var may = allowed();

            if (may && !Engage())
                return;

            lock (sync)
            {
                quietFrames = 0;
                if (!may)
                {
                    left = Release("given back: a switch is off,");
                }
                else
                {
                    var count = Math.Min(asks.Length, wants.Length);
                    for (var i = 0; i < count; i++)
                        wants[i] = new PaceWant(Who(asks[i].Target), asks[i].Speed);
                    if (speeds.Broken != null)
                    {
                        why = speeds.Broken;
                    }
                    else
                    {
                        if (!model.Tracking)
                            since = Stopwatch.GetTimestamp();

                        model.Frame(wants.AsSpan(0, count), dt, speeds);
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
                            for (var i = 0; i < places.Length; i++)
                                Volatile.Write(ref places[i], Speeds.ContainerOf(model.PlaceAt(i)));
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

    /// <summary> One of the two as the model takes it: where it is this frame, and what it says of itself. </summary>
    private PaceWho Who(in PaceTarget target)
    {
        if (target.ObjectIndex < 0)
            return PaceWho.Nobody;

        var paced = target.Paced;
        var place = target.Character;
        if (place == 0 || !Speeds.Knows(place, out var mark))
            return new PaceWho(0, target.ObjectIndex, target.GameObjectId, 0, paced);

        if ((nint)((Character*)place)->Timeline.OwnerObject != place)
        {
            speeds.Broken = "a character is not laid out as expected (the game was probably patched)";
            return new PaceWho(0, target.ObjectIndex, target.GameObjectId, 0, paced);
        }

        return new PaceWho(place, target.ObjectIndex, target.GameObjectId, mark, paced);
    }

    /// <summary> Every speed goes back exactly as the game had it, and the hook comes out of the game. </summary>
    public void GiveBack() => GiveBack(string.Empty);

    /// <summary> The same, with why for the log. </summary>
    public void GiveBack(string why)
    {
        try
        {
            string? left;
            lock (sync)
            {
                left = Release(disposed ? "given back as Entwine unloads" : why.Length > 0 ? $"given back: {why}," : "given back");

                TryAgain();
            }

            if (left != null)
                FileLog.Write(left);
            if (!disposed)
                Disengage();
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
            model.Forget();
            ClearPlaces();
            besideCount = besideFresh = 0;
            TryAgain();
            model.Wary = false;
        }

        if (!disposed)
            Disengage();
    }

    /// <summary> After a pace that did not hold: it may be tried again, and in this place it is given up on sooner if it still does not hold. </summary>
    private void TryAgain()
    {
        if (!contested || failed)
            return;

        model.Forget();
        model.Wary = true;
        contested = false;
        Failure = null;
    }

    /// <summary> Every remembered speed goes back exactly as the game had it, where the character is still there and Entwine's value still the one in it; nobody is tracked after. </summary>
    private string? Release(string why)
    {
        ClearPlaces();
        if (!model.Tracking)
            return null;

        var (frames, calls, unseen) = (model.Frames, model.GameCalls, model.Unseen);
        var (own, partner, kept) = (model.Own, model.Partner, model.Count);
        model.GiveBack(speeds);
        var seconds = Stopwatch.GetElapsedTime(since).TotalSeconds;
        return $"animation speed: {why} after {seconds:F1} s, {frames} frames. The game's speed function ran {calls} times for the {kept} kept; {unseen} times a speed came from somewhere else. "
               + $"The game's own speeds: x{own.Base:F2}{(partner.Named ? $" and x{partner.Base:F2}" : string.Empty)}. {model.Writes} writes.";
    }

    /// <summary> Switches this off: for good, or (a pace that does not hold) for this time round. </summary>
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

            ClearPlaces();
            try
            {
                if (Plugin.Framework.IsInFrameworkUpdateThread)
                    left = Release("given back");
            }
            catch (Exception)
            {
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
        }
    }

    /// <summary> Every frame of the game while the hook is in, on the game's own thread. </summary>
    private void Watch(IFramework framework)
    {
        try
        {
            string? left = null;
            if (failed)
            {
                lock (sync)
                    left = Release("given back");
                Disengage();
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
                        left = Release("given back: no frame asked for it any more,");
                    else if (!may)
                        left = Release("given back: a switch is off,");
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

    /// <summary> As the plugin unloads. </summary>
    public void Dispose()
    {
        if (!disposed)
        {
            disposed = true;
            try
            {
                if (watching)
                    Plugin.Framework.Update -= Watch;
                watching = false;
            }
            catch (Exception)
            {
            }

            try
            {
                hooked = false;
                hook?.Disable();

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
            turn = null;
        }

        try
        {
            string? left = null;
            lock (sync)
            {
                if (Plugin.Framework.IsInFrameworkUpdateThread)
                    left = Release("given back as Entwine unloads");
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

        /// <summary> True for a character (only those have animations to pace), with what it says of itself: its place in the game's object table and its id. </summary>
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
