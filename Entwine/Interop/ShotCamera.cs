using System;
using System.Numerics;
using Dalamud.Hooking;
using Entwine.Deform;
using Entwine.Intimate;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using CameraBase = FFXIVClientStructs.FFXIV.Client.Game.CameraBase;
using GameCamera = FFXIVClientStructs.FFXIV.Client.Game.Camera;
using SceneCamera = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.Camera;
using SceneCameras = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.CameraManager;

namespace Entwine.Interop;

/// <summary>
/// The game draws a good shot of the two (<see cref="ShotLook"/>) instead of what its own camera sees. It works out its view anew every frame, and only that result is written over: a frame in
/// which which this writes nothing is the usual camera again. The game's camera itself goes on behind the character, held still, and what the user turns and zooms there is the shot's (<see cref="HeldCamera"/>); it
/// gets back what it had.
/// <para> Written twice a frame. Right after the game set its view, from where the two were the frame before, for whatever decides early what is in sight; and once more from the render hook, when the
/// bones are where they are drawn. On the game's main thread. </para>
/// </summary>
internal sealed unsafe class ShotCamera : IShotView, IDisposable
{
    /// <summary> The game's step that sets the view of the camera in use, once a frame before anything is animated or drawn. </summary>
    private const string Signature = "4C 8B DC 49 89 5B 10 49 89 73 18 49 89 7B 20 55 49 8D AB ?? ?? ?? ?? 48 81 EC ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4";

    /// <summary> How long the view stays where it was last while the body is away, in seconds: while it is drawn anew, and as group pose begins and ends, which takes up to one. How long the game may draw
    /// from inside the head, where there is nothing to show. </summary>
    private const float StaysFor = 3f, InsideFor = 0.3f;

    /// <summary> Where the game's camera has what group pose turns: to the right, up, and how far it leans to the right, in radians. How far off it goes again after first person. How far it is to a wall behind it,
    /// and to whatever else is in its way, zero for nothing. That it keeps how far off it was before group pose, and how far that was. Not among the names of the library Dalamud brings. </summary>
    private const int PanAt = 0x160, TiltAt = 0x164, RollAt = 0x170, AfterInsideAt = 0x198, WallAt = 0x218, InWayAt = 0x220, KeepsAt = 0x246, KeptAt = 0x248;

    /// <summary> A wall further off than any camera goes, in metres. </summary>
    private const float NoWall = 1000f;

    /// <summary> Another input that group pose takes for the same as drawing the weapon; it has no name in that library. </summary>
    private const FFXIVClientStructs.FFXIV.Client.System.Input.InputId PutsBackToo = (FFXIVClientStructs.FFXIV.Client.System.Input.InputId)0x233;

    private delegate void UpdateDelegate(SceneCameras* cameras);

    private readonly ShotLook shot = new();
    private readonly HeldCamera held;

    public ShotCamera() => held = new HeldCamera(shot);

    /// <summary> How far a wall lets a shot go back: from where, which way, and how far it wants to. </summary>
    public Func<Vector3, Vector3, float, float>? Room { set => shot.Room = value; }

    /// <summary> What the keys that move the character ask of it, and what the user set in the game for its own camera. </summary>
    public Func<ShotKeys>? Steered;
    public Func<ShotSpeeds>? Speed;

    /// <summary> Where the game has whoever is in the shot; zero for nobody. </summary>
    public Func<(nint One, nint Two)>? Of;

    /// <summary> It swings slowly to and fro. </summary>
    public Func<bool>? Drifts;

    private Hook<UpdateDelegate>? hook;
    private Hook<CameraBase.Delegates.ShouldDrawGameObject>? draws;
    private bool made;
    private float without, inside, elsewhere;
    private bool seen, toldElsewhere, keeps;

    /// <inheritdoc/>
    public string? Failure { get; private set; }

    /// <inheritdoc/>
    public bool On { get; private set; }

    /// <inheritdoc/>
    public bool Lost => On && (without > StaysFor || inside > InsideFor || elsewhere > StaysFor);

    /// <inheritdoc/>
    public bool Inside
    {
        get
        {
            var manager = CameraManager.Instance();
            return manager != null && manager->ActiveCameraIndex == 0 && FromInside(manager->Camera);
        }
    }

    private static bool FromInside(GameCamera* game) => game != null && game->ZoomMode == FFXIVClientStructs.FFXIV.Client.Game.CameraZoomMode.FirstPerson;

    /// <inheritdoc/>
    public void Set(bool on)
    {
        if (on == On || (on && !Make()))
            return;

        if (!on)
            GiveBack();
        shot.Reset();
        (without, inside, elsewhere, seen, toldElsewhere, keeps, turnedLast) = (0f, 0f, 0f, false, false, false, float.NaN);
        if (on)
            held.Begin(Plugin.ClientState.IsGPosing);
        On = on;
    }

    // ---- what the user does with the game's own camera meanwhile ----

    /// <summary> Further round than this in one frame, in radians, no user turns: then the game put its camera there itself. </summary>
    private const float TurnLeap = 1f;
    private float turnedLast = float.NaN;

    private static ref float At(GameCamera* camera, int offset) => ref *(float*)((byte*)camera + offset);

    private static CameraHas Has(GameCamera* game) => new(game->Distance, game->DirV, At(game, PanAt), At(game, TiltAt), At(game, RollAt), At(game, AfterInsideAt));

    /// <summary> At once, without the game's own gliding there: nobody sees it. </summary>
    private static void Put(GameCamera* game, in CameraHas has)
    {
        if (MathF.Abs(game->Distance - has.Distance) > 1e-4f)
            game->InterpDistance = has.Distance;
        (game->Distance, game->DirV) = (has.Distance, has.Tilt);
        (At(game, PanAt), At(game, TiltAt), At(game, RollAt), At(game, AfterInsideAt)) = (has.Right, has.Up, has.Twist, has.AfterInside);
    }

    /// <summary> Whatever the user zoomed and turned there since the last frame is the shot's. </summary>
    private void Take(GameCamera* game)
    {
        var kept = keeps;
        keeps = *((byte*)game + KeepsAt) != 0;
        Put(game, held.Take(Has(game), game->MinDistance, game->MaxDistance, kept && !keeps));

        // The game's next step of zooming goes on from how far off a wall lets its camera be, and not from there; it measures that anew after it. Nobody sees through that camera, so there is none.
        game->InterpDistance = game->Distance;
        (At(game, WallAt), At(game, InWayAt)) = (NoWall, 0f);

        // Where it was put, the user did not turn it.
        shot.Rebase();
        shot.Turned(game->DirH + MathF.PI, game->DirV);
    }

    private static GameCamera* Game()
    {
        var manager = CameraManager.Instance();
        return manager != null ? manager->Camera : null;
    }

    /// <summary> For the log: where the game has its camera as group pose begins or ends, and whether it will put it back. </summary>
    private static string Tells(GameCamera* game)
        => game == null ? string.Empty : $" (the game's camera is {game->Distance:F1} m off{(*((byte*)game + KeepsAt) != 0 ? ", and it keeps how far that was before" : string.Empty)})";

    /// <summary> The game's camera is as the user had it before the shot. </summary>
    private void GiveBack()
    {
        // As it is now, also where group pose ended in this very frame.
        held.Watch(Plugin.ClientState.IsGPosing, 0f);
        var game = Game();
        if (game != null && held.GiveBack(Has(game), FromInside(game)) is { } has)
            Put(game, has);
    }

    /// <summary> The shot went off in group pose, and that is over now: what the user had outside it comes back. </summary>
    private void GiveLater(float dt)
    {
        held.Watch(Plugin.ClientState.IsGPosing, dt);
        var game = Game();
        if (!held.Posing && game != null && held.GiveLater(Has(game)) is { } has)
            Put(game, has);
    }

    /// <summary> The first time it is needed. </summary>
    private bool Make()
    {
        if (made)
            return Failure == null;

        made = true;
        try
        {
            var hits = Plugin.SigScanner.ScanAllText(Signature);
            if (hits.Length != 1)
            {
                Fail($"the game's camera was found {hits.Length} times instead of once");
                return false;
            }

            hook = Plugin.Interop.HookFromAddress<UpdateDelegate>(hits[0], Detour);
            hook.Enable();
        }
        catch (Exception e)
        {
            hook?.Dispose();
            hook = null;
            Fail($"{e.GetType().Name}: {e.Message}");
            return false;
        }

        try
        {
            draws = Plugin.Interop.HookFromAddress<CameraBase.Delegates.ShouldDrawGameObject>((nint)CameraBase.Addresses.ShouldDrawGameObject.Value, DrawsDetour);
            draws.Enable();
        }
        catch (Exception e)
        {
            // The shot goes without it.
            draws?.Dispose();
            draws = null;
            FileLog.Write($"shot from outside: right before a wall the game may leave somebody out: {e.GetType().Name}: {e.Message}");
        }

        return true;
    }

    /// <summary> The game leaves out whoever its own camera is too near to, and before a wall that is squeezed right against the user; the shot looks from somewhere else, so whoever is in it is drawn. </summary>
    private bool DrawsDetour(CameraBase* camera, FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject* of, FFXIVClientStructs.FFXIV.Common.Math.Vector3* from, FFXIVClientStructs.FFXIV.Common.Math.Vector3* to)
    {
        if (On && of != null && inside <= 0f && Of?.Invoke() is { } two && ((nint)of == two.One || (nint)of == two.Two))
            return true;
        return draws!.Original(camera, of, from, to);
    }

    private void Fail(string why)
    {
        GiveBack();
        (Failure, On) = (why, false);
        FileLog.Write($"shot from outside: off until Entwine is loaded again: {why}");
    }

    private void Detour(SceneCameras* cameras)
    {
        hook!.Original(cameras);
        if (!On)
            return;

        try
        {
            var camera = Camera();
            if (camera == null)
                return;

            // By its own angles: what it draws has what group pose turns aside in it as well, and that is not going round the two.
            var game = CameraManager.Instance()->Camera;
            if (!held.Settled || !(MathF.Abs(MathF.IEEERemainder(game->DirH - turnedLast, MathF.Tau)) < TurnLeap))
                shot.Rebase();
            turnedLast = game->DirH;
            shot.Turned(game->DirH + MathF.PI, game->DirV);
            if (seen)
                Write(camera);
        }
        catch (Exception e)
        {
            Fail($"{e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary> In the render hook, once the bones are final: where the two are; null while there is nobody to show. </summary>
    public void Frame(in ShotSight? shown, float dt)
    {
        if (!On && !held.Waits)
            return;

        try
        {
            if (!On)
            {
                GiveLater(dt);
                return;
            }

            if (held.Watch(Plugin.ClientState.IsGPosing, dt))
                FileLog.Write($"shot from outside: goes on {(held.Posing ? "in" : "after")} group pose{Tells(Game())}");
            shot.Drifts = Drifts?.Invoke() == true;
            var camera = Camera();
            var game = camera != null ? CameraManager.Instance()->Camera : null;
            elsewhere = camera == null ? elsewhere + dt : 0f;
            inside = FromInside(game) ? inside + dt : 0f;
            if (elsewhere > InsideFor && !toldElsewhere)
            {
                toldElsewhere = true;
                var manager = CameraManager.Instance();
                FileLog.Write($"shot from outside: the game draws with another camera now ({(manager == null ? "none" : $"number {manager->ActiveCameraIndex}")}{(held.Posing ? ", in group pose" : string.Empty)})");
            }

            if (game != null && held.Settled && inside <= 0f)
                Take(game);
            if (held.Posing)
            {
                // There the game's own camera goes by the keys, and by the one that puts it all back.
                if (PutsBack())
                {
                    shot.PutBack();
                    held.Straight();
                }
            }
            else
            {
                var speeds = Speed?.Invoke() ?? ShotSpeeds.Usual;
                shot.Steer(speeds.Turn(Steered?.Invoke() ?? default), speeds.Keys, dt, speeds.Pad);
            }

            if (shown is { } two)
            {
                (without, seen) = (0f, true);
                shot.Follow(two, dt);
            }
            else
            {
                without += dt;
            }

            if (seen && camera != null)
                Write(camera);
        }
        catch (Exception e)
        {
            Fail($"{e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary> The key that puts group pose's camera back was pressed: it also puts back what was turned round the two, which the game leaves. </summary>
    private static bool PutsBack()
    {
        var keys = FFXIVClientStructs.FFXIV.Client.UI.UIInputData.Instance();
        return keys != null && (keys->IsInputIdPressed(FFXIVClientStructs.FFXIV.Client.System.Input.InputId.SWARD) || keys->IsInputIdPressed(PutsBackToo));
    }

    /// <summary> The camera of the world, while it is the one the game draws with; null in the login screen, a cutscene and the like. </summary>
    private static SceneCamera* Camera()
    {
        var game = CameraManager.Instance();
        var scene = SceneCameras.Instance();
        if (game == null || scene == null || game->ActiveCameraIndex != 0 || game->Camera == null)
            return null;

        var own = &game->Camera->CameraBase.SceneCamera;
        return scene->CurrentCamera == own && own->RenderCamera != null ? own : null;
    }

    private void Write(SceneCamera* camera)
    {
        var view = shot.View();
        if (!float.IsFinite(view.M11 + view.M22 + view.M33 + view.M41 + view.M42 + view.M43))
            return;

        var render = camera->RenderCamera;
        camera->ViewMatrix = view;
        render->ViewMatrix = view;
        render->Origin = shot.From;

        // What the mouse and everything drawn over the game go by.
        Control.Instance()->ViewProjectionMatrix = view * (Matrix4x4)render->ProjectionMatrix2;
    }

    public void Dispose()
    {
        if (On)
            GiveBack();
        else if (held.Waits)
            GiveLater(0f);
        On = false;

        // In the middle of group pose nobody is here any more to put it right after that: then the game itself is to go back to where the user had it.
        var game = Game();
        if (game != null && held.Outside is { } far && float.IsFinite(far) && far > 0.1f && *((byte*)game + KeepsAt) != 0 && held.IsHome(At(game, KeptAt)))
            At(game, KeptAt) = far;
        hook?.Dispose();
        draws?.Dispose();
        (hook, draws) = (null, null);
    }
}
