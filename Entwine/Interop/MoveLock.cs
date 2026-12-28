using System;
using System.Diagnostics;
using System.Threading;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using Entwine.Intimate;
using FFXIVClientStructs.FFXIV.Client.System.Input;

namespace Entwine.Interop;

/// <summary> Keeps the user's own character where it stands while they ask for it: the game is told that the keys to walk, turn and jump are not down,
/// and that its walking adds up to nothing. Nothing of the character is written, and whoever keeps trying to move is let go.
/// While a shot from outside is on, those keys move that instead (<see cref="Steers"/>). </summary>
internal sealed unsafe class MoveLock : IStayPut, ISteers, IDisposable
{
    /// <summary> Frames without being asked after which it lets go by itself; and how long its own watch may be silent before the keys count again, in milliseconds. </summary>
    private const int QuietAfter = 4;
    private const long WatchedWithin = 500;

    private readonly Func<bool> allowed;

    private Hook<InputData.Delegates.IsInputIdDown>? down;
    private Hook<InputData.Delegates.IsInputIdPressed>? pressed;
    private Hook<InputData.Delegates.IsInputIdHeld>? held;

    // The two the game's own walking asks: the same questions, whatever a gamepad's modifier buttons do.
    private Hook<InputData.Delegates.IsInputIdDownIgnoreGamepadModifier>? downAny;
    private Hook<InputData.Delegates.IsInputIdPressedIgnoreGamepadModifier>? pressedAny;
    private volatile InputData.Delegates.IsInputIdDownIgnoreGamepadModifier? downAnyGame;
    private volatile InputData.Delegates.IsInputIdPressedIgnoreGamepadModifier? pressedAnyGame;

    /// <summary> The game's own walking: it adds up the keys, a gamepad's stick and both mouse buttons into how far to go left, forward and round. </summary>
    private delegate void WalkInput(void* self, float* left, float* forward, float* turn, byte* flagOne, byte* flagTwo, byte adds);

    // Found by the call to it. Without it the lock holds the keys only.
    private const string WalkCall = "E8 ?? ?? ?? ?? 80 7B 3E 00 48 8D 3D";

    /// <summary> How much of that function is looked through for its question about the forward key, in bytes; and a stick this far off its middle is trying to move. </summary>
    private const int WalkLooked = 0x800;
    private const float WalkFelt = 0.05f;

    private Hook<WalkInput>? walk;
    private volatile WalkInput? walkGame;
    private volatile InputData.Delegates.IsInputIdDown? downGame;
    private volatile InputData.Delegates.IsInputIdPressed? pressedGame;
    private volatile InputData.Delegates.IsInputIdHeld? heldGame;

    private bool made, hooked, watching, listening;
    private volatile bool holding, failed, disposed;
    private int inDetour, tried, quietFrames;
    private long watchedAt;
    private StayTries tries;

    /// <summary> Why it cannot hold, in a few words; null while it can, as far as is known. </summary>
    public string? Failure { get; private set; }

    public bool Holding => holding;

    public StayEnd Ended { get; private set; }

    /// <summary> The keys it holds back are for a camera: pressing them is no try to move, and <see cref="Steered"/> says what they ask for. </summary>
    public bool Steers { get; set; }

    public bool MaySteer => !failed && !disposed && allowed() && GameAllows();

    /// <summary> What is asked of that camera in this frame, by the keys group pose has for its own. </summary>
    public ShotKeys Steered { get; private set; }

    /// <summary> The two ways of a gamepad's stick for moving, as the game numbers them, and how much it has them at the most. </summary>
    private const int StickAside = 3, StickAhead = 4;
    private const float StickMost = 100f;

    /// <summary> Group pose's camera asks the same keys of the same function: those to move for where it looks, those to step aside to twist it, and the one that draws a weapon to put it back. </summary>
    private void TakeSteering()
    {
        Steered = default;
        var (isDown, isPressed) = (downAnyGame, pressedGame);
        var keys = (InputData*)FFXIVClientStructs.FFXIV.Client.UI.UIInputData.Instance();
        if (!Steers || !holding || isDown == null || isPressed == null || keys == null)
            return;

        // The stick itself, and not what the game's walking adds up: that has running by itself and both mouse buttons in it.
        var (aside, ahead) = (keys->GetAxisInput(StickAside) / StickMost, keys->GetAxisInput(StickAhead) / StickMost);
        float Of(InputId plus, InputId minus) => isDown(keys, plus) ? 1f : isDown(keys, minus) ? -1f : 0f;
        Steered = new ShotKeys(Of(InputId.MOVE_RIGHT, InputId.MOVE_LEFT), Of(InputId.MOVE_FORE, InputId.MOVE_BACK), Of(InputId.MOVE_STRIFE_R, InputId.MOVE_STRIFE_L), isPressed(keys, InputId.SWARD),
            Math.Clamp(aside, -1f, 1f), Math.Clamp(ahead, -1f, 1f));
    }

    public MoveLock(Func<bool> allowed) => this.allowed = allowed;

    /// <summary> True while nothing of the game needs the character free: no fight, cutscene, change of zone or group pose, and somebody is logged in. </summary>
    private static bool GameAllows()
    {
        var condition = Plugin.Condition;
        return Plugin.ClientState.IsLoggedIn && Plugin.ObjectTable.LocalPlayer != null && !Plugin.ClientState.IsGPosing && !Plugin.ClientState.IsPvPExcludingDen
               && !condition[ConditionFlag.InCombat] && !condition[ConditionFlag.BetweenAreas] && !condition[ConditionFlag.BetweenAreas51]
               && !condition[ConditionFlag.OccupiedInCutSceneEvent] && !condition[ConditionFlag.WatchingCutscene] && !condition[ConditionFlag.WatchingCutscene78];
    }

    /// <summary> The keys it answers for: walking, turning, strafing, jumping and running by itself. Nothing else is ever touched, but for the key that draws a weapon while they are for a shot, which that puts back. </summary>
    private static bool Moves(InputId id)
        => id is InputId.MOVE_FORE or InputId.MOVE_BACK or InputId.MOVE_LEFT or InputId.MOVE_RIGHT or InputId.MOVE_STRIFE_L or InputId.MOVE_STRIFE_R
            or InputId.MOVE_AND_STEER or InputId.JUMP or InputId.AUTORUN_KEY or InputId.AUTORUN_PAD;

    /// <summary> Once a frame of the render pass while the character should stay: it holds for the next few frames.
    /// Whether the game allows it is looked at in its own watch, a frame later at the most. </summary>
    public void Hold()
    {
        if (disposed || failed || Ended != StayEnd.None)
            return;

        try
        {
            quietFrames = 0;
            if (holding || !Make())
                return;

            tries = default;
            Interlocked.Exchange(ref tried, 0);
            Volatile.Write(ref watchedAt, Environment.TickCount64);
            if (!watching)
            {
                Plugin.Framework.Update += Watch;
                watching = true;
            }

            if (!listening)
            {
                Plugin.ClientState.TerritoryChanged += OnZone;
                Plugin.ClientState.Logout += OnLogout;
                listening = true;
            }

            // Said first: when one of them cannot go in, letting go takes out the ones that did.
            hooked = true;
            down!.Enable();
            pressed!.Enable();
            held!.Enable();
            downAny!.Enable();
            pressedAny!.Enable();
            walk?.Enable();
            holding = true;
            FileLog.Write(walk != null ? "stay in place: holding (keys, the mouse and a gamepad's stick do not move the character)" : "stay in place: holding (the keys to walk, turn and jump do nothing)");
        }
        catch (Exception e)
        {
            Trip($"it could not begin ({e.GetType().Name}: {e.Message})");
        }
    }

    /// <summary> Lets go at once, and forgets why it last ended. </summary>
    public void LetGo(string why)
    {
        Release(why);
        Ended = StayEnd.None;
    }

    /// <summary> The first time it is needed: the five hooks are made, not yet put in. All five or none. </summary>
    private bool Make()
    {
        if (made)
            return down != null;

        made = true;
        try
        {
            var module = Plugin.SigScanner.Module;
            bool Inside(nint address) => address != nint.Zero && (long)address - (long)module.BaseAddress is var offset && offset > 0 && offset < module.ModuleMemorySize;
            var (atDown, atPressed, atHeld) = ((nint)InputData.Addresses.IsInputIdDown.Value, (nint)InputData.Addresses.IsInputIdPressed.Value, (nint)InputData.Addresses.IsInputIdHeld.Value);
            var (atDownAny, atPressedAny) = ((nint)InputData.Addresses.IsInputIdDownIgnoreGamepadModifier.Value, (nint)InputData.Addresses.IsInputIdPressedIgnoreGamepadModifier.Value);
            if (!Inside(atDown) || !Inside(atPressed) || !Inside(atHeld) || !Inside(atDownAny) || !Inside(atPressedAny))
            {
                Off("the game's own key functions were not found (the game was probably patched)");
                return false;
            }

            if (!NamesStand())
            {
                Off("the game's names or numbers for its keys changed (Entwine needs an update)");
                return false;
            }

            down = Plugin.Interop.HookFromAddress<InputData.Delegates.IsInputIdDown>(atDown, DownDetour);
            pressed = Plugin.Interop.HookFromAddress<InputData.Delegates.IsInputIdPressed>(atPressed, PressedDetour);
            held = Plugin.Interop.HookFromAddress<InputData.Delegates.IsInputIdHeld>(atHeld, HeldDetour);
            downAny = Plugin.Interop.HookFromAddress<InputData.Delegates.IsInputIdDownIgnoreGamepadModifier>(atDownAny, DownAnyDetour);
            pressedAny = Plugin.Interop.HookFromAddress<InputData.Delegates.IsInputIdPressedIgnoreGamepadModifier>(atPressedAny, PressedAnyDetour);
            (downGame, pressedGame, heldGame) = (down.Original, pressed.Original, held.Original);
            (downAnyGame, pressedAnyGame) = (downAny.Original, pressedAny.Original);
            var atWalk = MakeWalk(atDownAny);
            FileLog.Write($"stay in place: ready (the game's key functions at ffxiv_dx11.exe+{(long)atDown - (long)module.BaseAddress:X}, +{(long)atPressed - (long)module.BaseAddress:X}, +{(long)atHeld - (long)module.BaseAddress:X}, +{(long)atDownAny - (long)module.BaseAddress:X}, +{(long)atPressedAny - (long)module.BaseAddress:X}{(atWalk != nint.Zero ? $"; its walking at +{(long)atWalk - (long)module.BaseAddress:X}" : string.Empty)})");
            return true;
        }
        catch (Exception e)
        {
            Scrap();
            Off($"the hooks could not be made ({e.GetType().Name}: {e.Message})");
            return false;
        }
    }

    /// <summary> The sixth hook, on the game's own walking; without it the mouse and a gamepad's stick still move the character.
    /// Gives back where that is, or nothing when it is not found or is not what it should be. </summary>
    private nint MakeWalk(nint atDownAny)
    {
        try
        {
            var module = Plugin.SigScanner.Module;
            if (!Plugin.SigScanner.TryScanText(WalkCall, out var at) || (long)at - (long)module.BaseAddress is not (var offset and > 0) || offset + WalkLooked >= module.ModuleMemorySize)
            {
                FileLog.Write("stay in place: the game's own walking was not found, so the mouse and a gamepad's stick are not held");
                return nint.Zero;
            }

            if (!AsksForward((byte*)at, WalkLooked, atDownAny))
            {
                FileLog.Write("stay in place: what was found is not the game's own walking, so the mouse and a gamepad's stick are not held");
                return nint.Zero;
            }

            walk = Plugin.Interop.HookFromAddress<WalkInput>(at, WalkDetour);
            walkGame = walk.Original;
            return at;
        }
        catch (Exception e)
        {
            try
            {
                walk?.Dispose();
            }
            catch (Exception)
            {
            }

            (walk, walkGame) = (null, null);
            FileLog.Write($"stay in place: the game's own walking could not be hooked ({e.GetType().Name}: {e.Message}), so the mouse and a gamepad's stick are not held");
            return nint.Zero;
        }
    }

    /// <summary> True when the code there asks whether the forward key is down, through the game's own function for that: it is the walking. </summary>
    private static bool AsksForward(byte* code, int length, nint asks)
    {
        var key = (uint)InputId.MOVE_FORE;
        for (var i = 0; i + 5 + 24 + 5 < length; i++)
        {
            // "mov edx, the forward key"...
            if (code[i] != 0xBA || *(uint*)(code + i + 1) != key)
                continue;

            // ...and within a few bytes a call to that function.
            for (var k = i + 5; k < i + 5 + 24; k++)
            {
                if (code[k] == 0xE8 && (nint)(code + k + 5 + *(int*)(code + k + 1)) == asks)
                    return true;
            }
        }

        return false;
    }

    private void Scrap()
    {
        foreach (var hook in new IDisposable?[] { down, pressed, held, downAny, pressedAny, walk })
        {
            try
            {
                hook?.Dispose();
            }
            catch (Exception)
            {
            }
        }

        (down, pressed, held, downAny, pressedAny, walk) = (null, null, null, null, null, null);
        (downGame, pressedGame, heldGame, downAnyGame, pressedAnyGame, walkGame) = (null, null, null, null, null, null);
    }

    /// <summary> One hook out of the game; one that does not come out cleanly does not keep the others in. </summary>
    private static void TakeOut<T>(Hook<T>? hook) where T : Delegate
    {
        try
        {
            if (hook is { IsEnabled: true })
                hook.Disable();
        }
        catch (Exception e)
        {
            FileLog.Write($"stay in place: a hook did not come out cleanly ({e.GetType().Name}: {e.Message})");
        }
    }

    /// <summary> True when the game's names for the movement keys still stand for the numbers this build was made with. </summary>
    private static bool NamesStand()
    {
        static bool Same(string name, InputId built) => Enum.TryParse<InputId>(name, out var now) && now == built;
        return Same(nameof(InputId.MOVE_FORE), InputId.MOVE_FORE) && Same(nameof(InputId.MOVE_BACK), InputId.MOVE_BACK)
               && Same(nameof(InputId.MOVE_LEFT), InputId.MOVE_LEFT) && Same(nameof(InputId.MOVE_RIGHT), InputId.MOVE_RIGHT)
               && Same(nameof(InputId.MOVE_STRIFE_L), InputId.MOVE_STRIFE_L) && Same(nameof(InputId.MOVE_STRIFE_R), InputId.MOVE_STRIFE_R)
               && Same(nameof(InputId.MOVE_AND_STEER), InputId.MOVE_AND_STEER)
               && Same(nameof(InputId.JUMP), InputId.JUMP) && Same(nameof(InputId.SWARD), InputId.SWARD) && Same(nameof(InputId.AUTORUN_KEY), InputId.AUTORUN_KEY) && Same(nameof(InputId.AUTORUN_PAD), InputId.AUTORUN_PAD);
    }

    private void Off(string why)
    {
        Failure = why;
        failed = true;
        FileLog.Write($"stay in place: off, {why}");
        try
        {
            Plugin.Log.Warning($"Entwine cannot keep you in place: {why}.");
        }
        catch (Exception)
        {
        }
    }

    /// <summary> Something went wrong while it held: it lets go and stays off. </summary>
    private void Trip(string why)
    {
        holding = false;
        try
        {
            Release(why);
        }
        catch (Exception)
        {
        }

        Ended = StayEnd.Failed;
        Off(why);
    }

    /// <summary> The keys count again, the hooks come out of the game, and its frames are no longer watched. </summary>
    private void Release(string why)
    {
        var was = holding;
        holding = false;
        Steered = default;
        if (hooked)
        {
            hooked = false;
            TakeOut(down);
            TakeOut(pressed);
            TakeOut(held);
            TakeOut(downAny);
            TakeOut(pressedAny);
            TakeOut(walk);
        }

        if (watching)
        {
            watching = false;
            Plugin.Framework.Update -= Watch;
        }

        if (was)
            FileLog.Write($"stay in place: let go ({why})");
    }

    /// <summary> True while it answers for the game: it holds, and its own watch is alive. </summary>
    private bool Answers() => holding && !failed && !disposed && Environment.TickCount64 - Volatile.Read(ref watchedAt) <= WatchedWithin;

    /// <summary> Whether the game is told a key is not down: only while it answers, and the key is one that moves, or draws a weapon while they are for a shot. </summary>
    private bool Refuses(InputId id)
    {
        if (!Moves(id) && !(Steers && id == InputId.SWARD) || !Answers())
            return false;

        Volatile.Write(ref tried, 1);
        return true;
    }

    /// <summary> The game's walking has added up what moves the character: while the lock answers, that comes to nothing. </summary>
    private void WalkDetour(void* self, float* left, float* forward, float* turn, byte* flagOne, byte* flagTwo, byte adds)
    {
        var game = walkGame;
        Interlocked.Increment(ref inDetour);
        try
        {
            game?.Invoke(self, left, forward, turn, flagOne, flagTwo, adds);
            if (left == null || forward == null || turn == null || (game != null && !Answers()))
                return;

            if (MathF.Abs(*left) > WalkFelt || MathF.Abs(*forward) > WalkFelt || MathF.Abs(*turn) > WalkFelt)
                Volatile.Write(ref tried, 1);
            *left = *forward = *turn = 0f;
        }
        finally
        {
            Interlocked.Decrement(ref inDetour);
        }
    }

    private bool DownDetour(InputData* data, InputId id)
    {
        var game = downGame;
        if (game == null)
            return false;

        Interlocked.Increment(ref inDetour);
        try
        {
            return game(data, id) && !Refuses(id);
        }
        finally
        {
            Interlocked.Decrement(ref inDetour);
        }
    }

    private bool PressedDetour(InputData* data, InputId id)
    {
        var game = pressedGame;
        if (game == null)
            return false;

        Interlocked.Increment(ref inDetour);
        try
        {
            return game(data, id) && !Refuses(id);
        }
        finally
        {
            Interlocked.Decrement(ref inDetour);
        }
    }

    private bool HeldDetour(InputData* data, InputId id)
    {
        var game = heldGame;
        if (game == null)
            return false;

        Interlocked.Increment(ref inDetour);
        try
        {
            return game(data, id) && !Refuses(id);
        }
        finally
        {
            Interlocked.Decrement(ref inDetour);
        }
    }

    private bool DownAnyDetour(InputData* data, InputId id)
    {
        var game = downAnyGame;
        if (game == null)
            return false;

        Interlocked.Increment(ref inDetour);
        try
        {
            return game(data, id) && !Refuses(id);
        }
        finally
        {
            Interlocked.Decrement(ref inDetour);
        }
    }

    private bool PressedAnyDetour(InputData* data, InputId id)
    {
        var game = pressedAnyGame;
        if (game == null)
            return false;

        Interlocked.Increment(ref inDetour);
        try
        {
            return game(data, id) && !Refuses(id);
        }
        finally
        {
            Interlocked.Decrement(ref inDetour);
        }
    }

    /// <summary> Every frame of the game while it holds, on the game's own thread: it lets go as soon as anything says so. </summary>
    private void Watch(IFramework framework)
    {
        try
        {
            Volatile.Write(ref watchedAt, Environment.TickCount64);
            TakeSteering();
            if (!holding)
            {
                Release("nothing to hold");
                return;
            }

            quietFrames++;
            var trying = Interlocked.Exchange(ref tried, 0) != 0 && !Steers;
            if (quietFrames > QuietAfter)
            {
                Release("no frame asked for it any more");
            }
            else if (!allowed() || !GameAllows())
            {
                Release("a switch is off, or the game needs the character free");
                Ended = StayEnd.GameNeedsIt;
            }
            else if (tries.Step(trying, (float)framework.UpdateDelta.TotalSeconds))
            {
                Release("the user kept moving");
                Ended = StayEnd.KeptMoving;
            }
        }
        catch (Exception e)
        {
            Trip($"an error while it held ({e.GetType().Name}: {e.Message})");
        }
    }

    private void OnZone(uint zone) => Gone("a change of zone");

    private void OnLogout(int type, int code) => Gone("a logout");

    private void Gone(string why)
    {
        if (!holding)
            return;

        Release(why);
        Ended = StayEnd.GameNeedsIt;
    }

    /// <summary> As the plugin unloads, on the game's own thread: the hooks come out, after a call that is still inside one. </summary>
    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;
        try
        {
            Release("the plugin unloads");
            if (listening)
            {
                listening = false;
                Plugin.ClientState.TerritoryChanged -= OnZone;
                Plugin.ClientState.Logout -= OnLogout;
            }
        }
        catch (Exception)
        {
        }

        try
        {
            var until = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 4;
            var spin = new SpinWait();
            while (Volatile.Read(ref inDetour) > 0 && Stopwatch.GetTimestamp() < until)
                spin.SpinOnce();
        }
        catch (Exception)
        {
        }

        Scrap();
    }
}
