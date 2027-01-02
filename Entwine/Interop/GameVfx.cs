using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Threading;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;

namespace Entwine.Interop;

/// <summary> Shows one of the game's effects (.avfx) at a place in the world, on this computer only. It hangs on no character, as that crashes the game when one is deleted.
/// Spawn only queues; Tick does the work on the main thread. If a game patch changed the functions, effects are off and the log says why. </summary>
internal sealed unsafe class GameVfx : IDisposable
{
    /// <summary> Where the game's layout code calls the make function and keeps the effect it gets. The call's target is the function. </summary>
    internal const string MakeCallSignature = "E8 ?? ?? ?? ?? 0F B6 93 ?? ?? ?? ?? 48 8B C8 C0 EA 04 80 E2 01 48 89 43 30";

    /// <summary> Where the game starts two effects in a row, each with (0, -1). The first call's target is the start function. </summary>
    internal const string StartCallSignature = "E8 ?? ?? ?? ?? 48 8B 8B 90 00 00 00 41 B8 FF FF FF FF 0F 57 C9 E8 ?? ?? ?? ?? C6 83 88 00 00 00 02";

    /// <summary> The first bytes of the make function, the last way to find it. They hold the size of a VfxObject (0x390),
    /// so this stops matching when that changes. </summary>
    internal const string MakeSignature = "48 89 5C 24 08 57 48 83 EC 20 48 8B 05 ?? ?? ?? ?? 48 8B F9 BA 90 03 00 00 41 B8 10 00 00 00";

    /// <summary> The first bytes of the start function (VfxObject.Update in FFXIVClientStructs), the last way to find it.
    /// It marks the effect's flags at +0x248 and reads its instance at +0x2A0. </summary>
    internal const string StartSignature = "48 89 5C 24 10 48 89 74 24 20 57 48 81 EC 90 00 00 00 0F 29 B4 24 80 00 00 00 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 44 24 70 83 89 48 02 00 00 40 41 8B F0 48 8B B9 A0 02 00 00";

    /// <summary> The first bytes of the effect's virtual function 1, which takes it out of the scene and lets go of its instance at +0x2A0.
    /// Only used to check the first effect's table, never to call it. </summary>
    internal const string TakeAwaySignature = "40 53 48 83 EC 20 48 8B D9 48 8B 89 A0 02 00 00 48 85 C9 74 ?? 33 D2 E8 ?? ?? ?? ?? 48 8B 8B A0 02 00 00 48 85 C9 74 ?? 48 8B 01 BA 01 00 00 00 FF 10";

    /// <summary> Where the function that puts an effect on somebody begins. </summary>
    internal const string PutSignature = "40 53 55 56 57 48 81 EC ?? ?? ?? ?? 0F 29 B4 24 ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 84 24 ?? ?? ?? ?? 0F B6 AC 24 ?? ?? ?? ?? 0F 28 F3 49 8B F8";

    // At most this many at once, and this many waiting for the next frame: enough for any scene, and a runaway caller
    // cannot fill the game with effects.
    private const int MostShown = 16;
    private const int MostWaiting = 64;

    // Those somebody moves along (Hold) are counted by themselves, so that they never take the place of the others.
    private const int MostHeld = 40;

    private readonly record struct Request(nint Handle, string Path, Vector3 Position, Quaternion Rotation, Vector3 Scale, float Seconds, bool Held = false);

    private sealed class Shown
    {
        public nint Address;
        public long Since, Until;
        public string Path = string.Empty;
        public bool Held;
    }

    private readonly delegate* unmanaged<byte*, byte*, VfxObject*> make;
    private readonly delegate* unmanaged<VfxObject*, float, int, void> start;

    /// <summary> Puts an effect on somebody: its path, who makes it, their target, and settings the game has for its own. Null where it was not found. </summary>
    private readonly delegate* unmanaged<byte*, nint, nint, float, byte, ushort, byte, nint> put;

    // The take-away function as its signature finds it, for the table check; 0 when not found.
    private readonly nint takeAway;

    // The game's code and read-only data in the running game. Dalamud's scanner gives the section bases of its own
    // copy of the game, so these are worked out from the module's base address and the sections' offsets.
    private readonly nint moduleBase, textStart, textEnd, rdataStart, rdataEnd;

    // The virtual function table every effect the game makes has, taken from the first one and checked; 0 before.
    private nint table;

    private readonly ConcurrentQueue<Request> waiting = new();
    private readonly Dictionary<nint, Shown> shown = [];
    private readonly List<nint> scratch = [];
    private readonly ConcurrentDictionary<string, bool> inGame = new(StringComparer.Ordinal);
    private readonly HashSet<string> said = new(StringComparer.Ordinal);
    private long nextHandle;
    private bool subscribed;
    private volatile bool off, disposed, zoned;
    private volatile int count;

    /// <summary> True while effects can be shown. </summary>
    public bool Ready => !off && !disposed;

    /// <summary> Why effects are off, in words for the log; empty while they work. </summary>
    public string Problem { get; private set; } = string.Empty;

    /// <summary> How many effects are in the world right now. </summary>
    public int Count => count;

    /// <summary> Finds the game's functions (a few reads of the game's code, nothing written). Never throws. </summary>
    public GameVfx()
    {
        try
        {
            var scanner = Plugin.SigScanner;
            moduleBase = scanner.Module.BaseAddress;
            textStart = moduleBase + (nint)scanner.TextSectionOffset;
            textEnd = textStart + scanner.TextSectionSize;
            rdataStart = moduleBase + (nint)scanner.RDataSectionOffset;
            rdataEnd = rdataStart + scanner.RDataSectionSize;

            var makeAt = Locate("make", (nint)VfxObject.Addresses.Create.Value, MakeCallSignature, MakeSignature, out var makeFrom);
            var startAt = Locate("start", (nint)VfxObject.Addresses.Update.Value, StartCallSignature, StartSignature, out var startFrom);
            if (makeAt == 0 || startAt == 0)
            {
                Off($"the game's {(makeAt == 0 ? "make" : "start")} function was not found (the game was probably patched)");
                return;
            }

            make = (delegate* unmanaged<byte*, byte*, VfxObject*>)makeAt;
            start = (delegate* unmanaged<VfxObject*, float, int, void>)startAt;
            takeAway = Scan(TakeAwaySignature);
            var putAt = Scan(PutSignature);
            put = (delegate* unmanaged<byte*, nint, nint, float, byte, ushort, byte, nint>)putAt;

            Plugin.Framework.Update += Tick;
            Plugin.ClientState.TerritoryChanged += OnZone;
            subscribed = true;

            var check = takeAway != 0 ? $"take away +{takeAway - moduleBase:X}" : "take-away signature not found, the table check is looser";
            FileLog.Write($"effects: ready (make +{makeAt - moduleBase:X} {makeFrom}, start +{startAt - moduleBase:X} {startFrom}, {check}, {(putAt != 0 ? $"on somebody +{putAt - moduleBase:X}" : "on somebody not found")})");
        }
        catch (Exception e)
        {
            Off($"the game's effect functions could not be looked up ({e.GetType().Name}: {e.Message})");
        }
    }

    // ---- what callers ask for; safe from any thread ----

    /// <summary> Shows an effect at a place in the world for some seconds, from the next frame on. False when nothing will be shown: effects are off, the game has no such file, or too many are waiting. </summary>
    public bool Spawn(string gamePath, Vector3 position, float scale, float seconds)
    {
        try
        {
            if (!Ready || !Finite(position) || !float.IsFinite(scale) || !float.IsFinite(seconds))
                return false;

            var path = Clean(gamePath);
            if (path == null)
            {
                Once($"bad {gamePath}", $"effects: \"{gamePath}\" is no effect path, nothing shown");
                return false;
            }

            // The game is never asked for a file that is not there.
            if (!InGame(path))
            {
                Once($"missing {path}", $"effects: {path} is not in the game, nothing shown");
                return false;
            }

            if (waiting.Count >= MostWaiting)
                return false;

            var handle = (nint)Interlocked.Increment(ref nextHandle);
            waiting.Enqueue(new Request(handle, path, position, Quaternion.Identity, new Vector3(Math.Clamp(scale, 0.01f, 100f)), Math.Clamp(seconds, 0.1f, 60f)));
            return true;
        }
        catch (Exception e)
        {
            Off($"an error while asking for an effect ({e.GetType().Name}: {e.Message})");
            return false;
        }
    }

    /// <summary> Shows an effect that is moved along (<see cref="Move"/>) until <see cref="End"/>, or for so long at the most. On the game's main thread. The caller sees to it that the game finds the
    /// file: nothing is looked up here. 0 when nothing will be shown. </summary>
    public nint Hold(string path, Vector3 position, Quaternion rotation, Vector3 scale, float seconds)
    {
        if (!Ready || Clean(path) != path || !Sound(position, rotation, scale) || !float.IsFinite(seconds) || waiting.Count >= MostWaiting || Plugin.NoHeldEffectsNow)
            return 0;

        var handle = (nint)Interlocked.Increment(ref nextHandle);
        waiting.Enqueue(new Request(handle, path, position, rotation, scale, Math.Clamp(seconds, 0.05f, 1800f), true));
        coming.Add(handle);
        return handle;
    }

    /// <summary> True while effects can be put on somebody. </summary>
    public bool CanPut => Ready && put != null;

    /// <summary> Puts an effect on somebody at once, as an emote of the game does: it goes along with the body and the game takes it away when it is over. On the game's main thread; the caller sees
    /// to it that the game finds the file, that this body is there, and that the effect has an end. </summary>
    public bool Put(string path, nint who)
    {
        if (!CanPut || who == 0 || Clean(path) != path || Plugin.NoHeldEffectsNow)
            return false;

        try
        {
            var bytes = new byte[path.Length + 1];
            Encoding.ASCII.GetBytes(path, bytes);
            nint made;
            fixed (byte* name = bytes)
                made = put(name, who, who, -1f, 0, 0, 0);
            FileLog.Write($"effects: {path} {(made != 0 ? "is put on the user" : "could not be put on the user")}");
            return made != 0;
        }
        catch (Exception e)
        {
            Off($"an error while putting an effect on somebody ({e.GetType().Name}: {e.Message})");
            return false;
        }
    }

    /// <summary> Those asked for by <see cref="Hold"/> and not made yet. Only on the game's main thread, as is all about them. </summary>
    private readonly HashSet<nint> coming = [];

    /// <summary> Puts one that is held somewhere else. False when it is not there any more. </summary>
    public bool Move(nint handle, Vector3 position, Quaternion rotation, Vector3 scale)
    {
        // Between two zones the game has taken its own away, and an address says nothing any more.
        if (zoned || Plugin.NoHeldEffectsNow)
            return false;
        if (coming.Contains(handle))
            return true;
        if (!Ready || !shown.TryGetValue(handle, out var effect) || !effect.Held || !Ours(effect.Address))
            return false;
        if (Sound(position, rotation, scale))
            Place((VfxObject*)effect.Address, position, rotation, scale);
        return true;
    }

    /// <summary> Takes one that is held away: at once, or before it is made. </summary>
    public void End(nint handle)
    {
        coming.Remove(handle);
        if (!shown.Remove(handle, out var effect))
            return;
        count = shown.Count;
        try
        {
            // In the new zone it is forgotten without being touched, as all others are.
            if (!zoned)
                TakeAway(effect);
        }
        catch (Exception e)
        {
            Off($"an error while taking an effect away ({e.GetType().Name}: {e.Message})");
        }
    }

    private static bool Sound(Vector3 position, Quaternion rotation, Vector3 scale)
        => Finite(position) && Finite(scale) && MathF.Abs(rotation.Length() - 1f) < 0.01f && Vector3.Clamp(scale, new Vector3(0.001f), new Vector3(100f)) == scale;

    // ---- the game's main thread ----

    /// <summary> Once a frame, on the game's main thread: does what was asked, and takes away what has had its time. </summary>
    private void Tick(IFramework framework)
    {
        if (disposed)
            return;

        // Switched off away from this thread: what was still out goes here.
        if (off)
        {
            if (shown.Count > 0)
                TakeAwayAll();
            return;
        }

        if (waiting.IsEmpty && shown.Count == 0 && !zoned)
            return;

        try
        {
            if (zoned)
            {
                zoned = false;
                if (shown.Count > 0)
                {
                    FileLog.Write($"effects: {shown.Count} still listed after the zone change, forgotten without touching them");
                    shown.Clear();
                    count = 0;
                }
            }

            // A zone change or logout has begun: everything goes now, while the old zone is still there. In GPose and cutscenes too.
            if (Plugin.NoHeldEffectsNow)
            {
                waiting.Clear();
                coming.Clear();
                TakeAwayAll();
                return;
            }

            // In group pose only what belongs to an animation stays, as the animation goes on there.
            var posing = Plugin.NoEffectsNow;
            if (posing)
            {
                foreach (var one in shown.Values)
                    one.Until = one.Held ? one.Until : 0;
            }

            while (!off && waiting.TryDequeue(out var request))
            {
                if (request.Held || !posing)
                    Show(request);
            }

            if (off)
                return;

            var now = Environment.TickCount64;
            scratch.Clear();
            foreach (var (handle, effect) in shown)
            {
                if (now >= effect.Until)
                    scratch.Add(handle);
                else if (effect.Held && effect.Since != 0 && now - effect.Since > 1000)
                    Report(effect);
            }

            foreach (var handle in scratch)
            {
                if (shown.Remove(handle, out var done))
                    TakeAway(done);
            }

            count = shown.Count;
        }
        catch (Exception e)
        {
            Off($"an error while showing effects ({e.GetType().Name}: {e.Message})");
        }
    }

    /// <summary> Makes the effect, sets where it stands, and starts it. </summary>
    private void Show(in Request request)
    {
        // Ended before it was made.
        if (request.Held && !coming.Remove(request.Handle))
            return;

        var alike = 0;
        foreach (var one in shown.Values)
            alike += one.Held == request.Held ? 1 : 0;
        if (alike >= (request.Held ? MostHeld : MostShown))
        {
            if (request.Held)
                return;
            Once("full", $"effects: {MostShown} are out already, more are not shown");
            return;
        }

        VfxObject* effect;
        var bytes = new byte[request.Path.Length + 1];
        Encoding.ASCII.GetBytes(request.Path, bytes);
        fixed (byte* path = bytes)
        fixed (byte* pool = "Client.System.Scheduler.Instance.VfxObject\0"u8)
            effect = make(path, pool);

        if (effect == null)
        {
            FileLog.Write($"effects: the game made no effect for {request.Path}");
            return;
        }

        // The first effect shows whether the game lays them out as expected: its table must hold the take-away
        // function found by signature. Every later one must have the very same table.
        var own = *(nint*)effect;
        if (table == 0)
        {
            if (!Checked(own))
            {
                Off("the effect the game made is not laid out as expected (the game was probably patched)");
                return;
            }

            table = own;
        }
        else if (own != table)
        {
            Off("an effect the game made has another table than the first (the game was probably patched)");
            return;
        }

        // No instance means the game could not load the file: away with it at once.
        if (effect->VfxResourceInstance == null)
        {
            TakeAway(new Shown { Address = (nint)effect, Path = request.Path });
            FileLog.Write($"effects: the game could not load {request.Path}");
            return;
        }

        Place(effect, request.Position, request.Rotation, request.Scale);
        start(effect, 0f, -1);
        shown[request.Handle] = new Shown
        {
            Address = (nint)effect,
            Since = Environment.TickCount64,
            Until = Environment.TickCount64 + (long)(request.Seconds * 1000f),
            Path = request.Path,
            Held = request.Held,
        };
        count = shown.Count;
        if (!request.Held)
            FileLog.Write($"effects: {request.Path} shown for {request.Seconds:F1} s");
    }

    /// <summary> A second after one was made, once for each file: how the game took it. For when somebody sees nothing. </summary>
    private void Report(Shown effect)
    {
        effect.Since = 0;
        if (!Ours(effect.Address))
            return;
        var it = (VfxObject*)effect.Address;
        Once($"took {effect.Path}", string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"effects: {effect.Path} is there for a second: load state {it->LoadState}, {(it->IsVisible ? "visible" : "not visible")}, flags {it->Flags:X}, {(it->VfxResourceInstance == null ? "no instance" : "an instance")}, at {it->Position.X:F2} {it->Position.Y:F2} {it->Position.Z:F2}, size {it->Scale.Y:F2}"));
    }

    /// <summary> Where the effect stands, how it is turned and how large, and the flag that has the scene take them up. </summary>
    private static void Place(VfxObject* effect, Vector3 position, Quaternion rotation, Vector3 scale)
    {
        effect->Position = position;
        effect->Rotation = rotation;
        effect->Scale = scale;
        effect->IsTransformChanged = true;
    }

    /// <summary> Takes one effect away, as the game takes its own away. Left alone if it no longer looks like one of ours. </summary>
    private void TakeAway(Shown effect)
    {
        if (!Ours(effect.Address))
        {
            FileLog.Write($"effects: {effect.Path} was no longer as it was made, left alone");
            return;
        }

        var target = (VfxObject*)effect.Address;
        target->CleanupRender();
        target->Dtor(1);
    }

    private void TakeAwayAll()
    {
        foreach (var effect in shown.Values)
        {
            try
            {
                TakeAway(effect);
            }
            catch (Exception e)
            {
                FileLog.Write($"effects: {effect.Path} could not be taken away ({e.GetType().Name}: {e.Message})");
            }
        }

        shown.Clear();
        count = 0;
    }

    /// <summary> True for an effect that still has the table every effect of the game has. </summary>
    private bool Ours(nint address) => address != 0 && table != 0 && *(nint*)address == table;

    /// <summary> True for a table in the game's read-only data whose functions 0 and 1 lie in the game's code,
    /// and whose function 1 is the take-away function when that was found. </summary>
    private bool Checked(nint candidate)
    {
        if (candidate < rdataStart || candidate + 2 * sizeof(nint) > rdataEnd)
            return false;

        var functions = (nint*)candidate;
        return InText(functions[0]) && InText(functions[1]) && (takeAway == 0 || functions[1] == takeAway);
    }

    private bool InText(nint address) => address >= textStart && address < textEnd;

    // ---- finding the game's functions ----

    /// <summary> Finds one function: by FFXIVClientStructs, else by its call site, else by its first bytes; 0 when none of them lies in the game's code.
    /// Says which one was used, and logs it when the first two disagree. </summary>
    private nint Locate(string name, nint known, string callSite, string firstBytes, out string from)
    {
        var resolved = InText(known) ? known : 0;
        var called = Scan(callSite);
        if (resolved != 0 && called != 0 && resolved != called)
            FileLog.Write($"effects: the {name} function is at +{resolved - moduleBase:X} by FFXIVClientStructs but +{called - moduleBase:X} by its call site; FFXIVClientStructs is used");

        if (resolved != 0)
        {
            from = "from FFXIVClientStructs";
            return resolved;
        }

        if (called != 0)
        {
            from = "from its call site";
            return called;
        }

        from = "from its first bytes";
        return Scan(firstBytes);
    }

    /// <summary> The one place a signature matches in the game's code, or 0. One that starts at a call gives the function that is called.
    /// Dalamud scans a copy of the game from before any plugin loaded, so other plugins' hooks change nothing. </summary>
    private nint Scan(string signature)
    {
        try
        {
            var scanner = Plugin.SigScanner;
            var hits = scanner.ScanAllText(signature);
            if (hits.Length != 1)
                return 0;

            var address = hits[0];
            var call = signature.StartsWith("E8", StringComparison.Ordinal) || signature.StartsWith("E9", StringComparison.Ordinal);
            if (call && !scanner.TryScanText(signature, out address))
                return 0;

            return InText(address) ? address : 0;
        }
        catch (Exception)
        {
            // A scanner that cannot answer counts as not found.
            return 0;
        }
    }

    // ---- paths ----

    /// <summary> A game path as the game wants it (lower case, forward slashes), or null for anything that is no plain .avfx path. </summary>
    internal static string? Clean(string? path) => Anims.ClipEffects.Clean(path);

    private bool InGame(string path) => inGame.GetOrAdd(path, static p => Plugin.Data.FileExists(p));

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    /// <summary> A line for the log the first time something happens, so a caller asking every frame does not fill it. </summary>
    private void Once(string key, string line)
    {
        lock (said)
        {
            if (said.Count >= 64 || !said.Add(key))
                return;
        }

        FileLog.Write(line);
    }

    // ---- switching off ----

    private void OnZone(uint territory) => zoned = true;

    /// <summary> Off for the session, with one line for the log. What is out goes, when this runs on the game's main thread. </summary>
    private void Off(string why)
    {
        if (off)
            return;

        off = true;
        Problem = why;
        FileLog.Write($"effects: off, {why}. Entwine goes on without them.");
        try
        {
            Plugin.Log.Warning($"Entwine shows no effects: {why}.");
        }
        catch (Exception)
        {
            // The log is not worth an error.
        }

        waiting.Clear();
        try
        {
            if (shown.Count > 0 && Plugin.Framework.IsInFrameworkUpdateThread)
                TakeAwayAll();
        }
        catch (Exception)
        {
            // Nothing more can be done about them.
        }
    }

    /// <summary> Takes away every effect as Entwine unloads, on the game's main thread; from another thread it waits up to two seconds for that.
    /// Nothing new is shown after it. Safe to call twice. </summary>
    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;
        waiting.Clear();
        if (!subscribed)
            return;

        try
        {
            Plugin.Framework.Update -= Tick;
            Plugin.ClientState.TerritoryChanged -= OnZone;
        }
        catch (Exception)
        {
            // Nothing to take off.
        }

        // On the game's main thread even when nothing seems to be out: a frame running right now may still add one.
        try
        {
            if (Plugin.Framework.IsInFrameworkUpdateThread)
                TakeAwayAll();
            else
                Plugin.Framework.RunOnFrameworkThread(TakeAwayAll).Wait(2000);
        }
        catch (Exception e)
        {
            FileLog.Write($"effects: could not take them away while unloading ({e.GetType().Name}: {e.Message})");
        }
    }
}
