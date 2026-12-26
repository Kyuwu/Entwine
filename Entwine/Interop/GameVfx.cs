using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using System.Text;
using System.Threading;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;

namespace Entwine.Interop;

/// <summary> Shows one of the game's visual effects (.avfx) at a place in the world for a moment. Only this computer shows it. </summary>
/// <remarks>
/// The effect stands in the world and belongs to no character: one that hangs on a character crashes the game when that character is deleted first.
/// Its functions are found through FFXIVClientStructs, then by their call sites, then by their first bytes; the first effect made must be laid out as
/// expected. When a game patch changed any of it, effects are off for the session and one line in the log says why.
/// <see cref="Spawn"/> only queues: everything that touches the game happens in <see cref="Tick"/>, on its main thread. Every effect goes after its time,
/// as Entwine unloads, and as soon as a zone change or logout begins; what is still listed once the new zone is there is forgotten, not touched.
/// </remarks>
internal sealed unsafe class GameVfx : IDisposable
{
    /// <summary>
    /// Where the game's layout code calls the make function, and keeps the effect it gets back. The call's target
    /// is the function.
    /// </summary>
    internal const string MakeCallSignature = "E8 ?? ?? ?? ?? 0F B6 93 ?? ?? ?? ?? 48 8B C8 C0 EA 04 80 E2 01 48 89 43 30";

    /// <summary>
    /// Where the game starts two effects in a row, each with (0, -1). The first call's target is the start function.
    /// </summary>
    internal const string StartCallSignature = "E8 ?? ?? ?? ?? 48 8B 8B 90 00 00 00 41 B8 FF FF FF FF 0F 57 C9 E8 ?? ?? ?? ?? C6 83 88 00 00 00 02";

    /// <summary>
    /// The first bytes of the make function, the last way to find it. It allocates 0x390 bytes, the size of
    /// VfxObject, so a change of the object's size stops this from matching.
    /// </summary>
    internal const string MakeSignature = "48 89 5C 24 08 57 48 83 EC 20 48 8B 05 ?? ?? ?? ?? 48 8B F9 BA 90 03 00 00 41 B8 10 00 00 00";

    /// <summary>
    /// The first bytes of the start function (FFXIVClientStructs calls it VfxObject.Update), the last way to find
    /// it. It marks the effect's flags at +0x248 and reads its instance at +0x2A0.
    /// </summary>
    internal const string StartSignature = "48 89 5C 24 10 48 89 74 24 20 57 48 81 EC 90 00 00 00 0F 29 B4 24 80 00 00 00 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 44 24 70 83 89 48 02 00 00 40 41 8B F0 48 8B B9 A0 02 00 00";

    /// <summary>
    /// The first bytes of the effect's own virtual function 1, which takes it out of the scene and lets go of its
    /// instance at +0x2A0. Only used to check the first effect's table; it is never called through this address.
    /// </summary>
    internal const string TakeAwaySignature = "40 53 48 83 EC 20 48 8B D9 48 8B 89 A0 02 00 00 48 85 C9 74 ?? 33 D2 E8 ?? ?? ?? ?? 48 8B 8B A0 02 00 00 48 85 C9 74 ?? 48 8B 01 BA 01 00 00 00 FF 10";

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
        public long Until;
        public string Path = string.Empty;
        public bool Held;
    }

    private readonly delegate* unmanaged<byte*, byte*, VfxObject*> make;
    private readonly delegate* unmanaged<VfxObject*, float, int, void> start;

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

            Plugin.Framework.Update += Tick;
            Plugin.ClientState.TerritoryChanged += OnZone;
            subscribed = true;

            var check = takeAway != 0 ? $"take away +{takeAway - moduleBase:X}" : "take-away signature not found, the table check is looser";
            FileLog.Write($"effects: ready (make +{makeAt - moduleBase:X} {makeFrom}, start +{startAt - moduleBase:X} {startFrom}, {check})");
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
            Until = Environment.TickCount64 + (long)(request.Seconds * 1000f),
            Path = request.Path,
            Held = request.Held,
        };
        count = shown.Count;
        if (!request.Held)
            FileLog.Write($"effects: {request.Path} shown for {request.Seconds:F1} s");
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

    /// <summary>
    /// A table in the game's read-only data whose functions 0 and 1 lie in the game's code, and whose function 1 is
    /// the take-away function when its signature was found.
    /// </summary>
    private bool Checked(nint candidate)
    {
        if (candidate < rdataStart || candidate + 2 * sizeof(nint) > rdataEnd)
            return false;

        var functions = (nint*)candidate;
        return InText(functions[0]) && InText(functions[1]) && (takeAway == 0 || functions[1] == takeAway);
    }

    private bool InText(nint address) => address >= textStart && address < textEnd;

    // ---- finding the game's functions ----

    /// <summary>
    /// One function: where FFXIVClientStructs resolved it, else the target of its call site, else its first bytes;
    /// 0 when none gives a place in the game's code. Says which was used, and logs it when the first two disagree.
    /// </summary>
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

    /// <summary>
    /// The place one signature gives in the game's code, or 0. It must match exactly one place. A signature that
    /// starts at a call gives the function called, as Dalamud's scanner resolves it. Dalamud scans its own copy of
    /// the game made before any plugin loaded, so a hook another plugin put in does not change what matches.
    /// </summary>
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

    /// <summary>
    /// As Entwine unloads: everything that is out goes, on the game's main thread (here, or handed to it and waited
    /// for up to two seconds). Nothing new is shown after it. Safe to call twice.
    /// </summary>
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
