using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Preview;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.WebPreview;

/// <summary> One of the two on the stage: where it stands, where it is going, and what it does by itself. </summary>
internal sealed class Actor
{
    public required Body Body;
    public required Motion Motion;
    public required Vector3 Colour;

    public Vector3 At, Goal;
    public float Yaw, GoalYaw;
    public const float Size = 1f;

    /// <summary> It is being dragged: it follows at once, without walking there. </summary>
    public bool Dragged;
}

/// <summary> The plugin at work without the game: two made-up characters, the user and somebody paired, the plugin's own windows over them, and its own mouse. </summary>
internal sealed class Stage
{
    public const string You = "Aria Vale", Friend = "Mira Sol";

    /// <summary> How wide the ring under a body is, in metres on one of usual size. </summary>
    public const float RingWide = 0.27f;

    /// <summary> How fast a body walks to where it is sent and turns, in metres and degrees a second; and how far from the middle it may stand. </summary>
    private const float Pace = 1.15f, TurnPace = 300f, Room = 2f;

    /// <summary> The ring two walk along hand in hand: how wide, and how fast they go. </summary>
    private const float Round = 1.05f, Stroll = 0.75f;

    /// <summary> The places a hand may be on: the plugin's everyday ones. </summary>
    private static readonly string[] Places =
    [
        PartTemplates.Shoulders, PartTemplates.UpperArms, PartTemplates.Waist, PartTemplates.Hips, PartTemplates.Back, PartTemplates.Head, PartTemplates.Cheeks,
        PartTemplates.Belly, PartTemplates.Ears, PartTemplates.Tail, PartTemplates.Nose, PartTemplates.Thighs, PartTemplates.LowerLegs, PartTemplates.Feet,
    ];

    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly FakeGame game = new();
    private readonly Actor[] actors = new Actor[2];
    private readonly Bones bones = new();
    private readonly Camera camera = new();
    private readonly MainWindow main;
    private readonly SettingsWindow settings;
    private readonly GuideWindow guide;
    private readonly ChangelogWindow news;
    private readonly HashSet<Window> open = new();
    private readonly FieldInfo overPat = typeof(ActInput).GetField("overPat", Private)!, press = typeof(ActInput).GetField("press", Private)!;
    private readonly List<(string Line, float Age)> said = new();

    private readonly StageAnims anims;
    private string scene = "hands";
    private bool strolling, viewed;
    private float strolled;

    // What the mouse has hold of in the scene: the view, or a ring (its dot turns the body).
    private enum Grip
    {
        None,
        View,
        Ring,
        Dot,
    }

    private Grip grip;
    private int gripOf;
    private Vector3 gripAt;
    private int over = -1;
    private bool overDot;

    public Stage(bool narrow)
    {
        game.LogIn(You);
        var config = game.Config;
        (config.Enabled, config.HandsEnabled, config.AdultContent, config.WindowOpen, config.ShowOverlay) = (true, true, false, true, false);

        var mine = config.SetupFor(You);
        var theirs = CharacterSetup.CreateDefault(Friend);
        foreach (var setup in new[] { mine, theirs })
        {
            setup.Spots = [.. Places.SelectMany(PartTemplates.NewSpots)];
            foreach (var spot in setup.Spots)
                (spot.Enabled, spot.Pet, spot.Grab) = (false, true, true);
            (setup.Role, setup.Adult) = (PlayRole.Touch, false);
            setup.Sanitize();
            (setup.Plugs, setup.Sockets) = ([], []);
        }

        var you = game.Add(You, Mannequin.Skeleton(), SetupSource.Mine);
        var friend = game.Add(Friend, Mannequin.Skeleton(), SetupSource.Pair, theirs);
        game.Received(friend, 12, theirs);
        game.SyncPluginAsked(12);
        actors[0] = new Actor { Body = you, Motion = new Motion(you.Character, 0f), Colour = new Vector3(1f, 0.494f, 0.714f) };
        actors[1] = new Actor { Body = friend, Motion = new Motion(friend.Character, 1.7f), Colour = new Vector3(0.424f, 0.776f, 1f) };
        foreach (var actor in actors)
        {
            actor.Body.Member.Runtime.Surface = new BodySurface { WholeSkin = Mannequin.Touchable(Skin, actor.Body.Character, SkinBones) };
            actor.Body.Member.Runtime.Race = StageAnims.Model;
        }

        game.Own.Note = Heard;
        game.Camera = camera.Project;
        var plugin = game.Plugin;
        plugin.Acts.PointerSource = at => camera.Ray(at);
        plugin.Acts.WorldSource = Ground;

        // The mouse pets and holds without a key here, as with Entwine's own switch for that.
        plugin.Acts.KeepOn = true;

        // Hands, and feet for the floor by them: with Alt held the floor is there to touch.
        config.TouchWith = Configuration.TouchAuto;

        if (Entwine.Changelog.Versions.Count > 0)
            Entwine.Changelog.Running = Entwine.Changelog.Versions[0].Number;

        // Nobody here comes from an older version: What's new opens as one looked up again, that closes with a click.
        config.LastSeenVersion = Entwine.Changelog.Running;
        anims = new StageAnims(game.Deformer.Anims)
        {
            // In the game a pair is only drawn on the user's spot; here she goes there.
            Gather = () =>
            {
                strolling = false;
                Send(actors[0], actors[0].At, actors[0].Yaw, false);
                Send(actors[1], actors[0].At, actors[0].Yaw, false);
                actors[1].Dragged = true;
                foreach (var actor in actors)
                    actor.Motion.Do(Doing.Stand);
            },
            Part = () =>
            {
                if (Vector3.Distance(actors[0].At, actors[1].At) < 0.3f || strolling)
                    Stand(scene == "walk" ? "hands" : scene);
            },
            There = () => actors.All(a => Vector3.Distance(a.At, a.Goal) < 0.01f),
        };
        game.Animations = anims;
        main = new MainWindow(plugin) { IsOpen = !narrow };
        settings = new SettingsWindow(plugin);
        news = new ChangelogWindow(plugin);
        guide = new GuideWindow(plugin, tab => main.Show(tab), page => settings.Show(page));
        Part("mainWindow", main);
        Part("settingsWindow", settings);
        Part("changelogWindow", news);
        Part("guideWindow", guide);
        Part("<Wheel>k__BackingField", new EmoteWheel(plugin));

        // The windows beside the page's text: the same plugin, so what is switched there is switched here.
        var (touch, pairs, moves) = (new MainWindow(plugin), new MainWindow(plugin), new MainWindow(plugin));
        touch.Show(MainWindow.Tab.Touch);
        pairs.Show(MainWindow.Tab.Pairs);
        moves.Show(MainWindow.Tab.Animations);
        beside = new() { ["touch"] = touch, ["pairs"] = pairs, ["anims"] = moves };

        Together("hands", at: true);
    }

    private readonly Dictionary<string, Window> beside;
    private long steppedAt;

    private void Part(string field, object value) => typeof(Plugin).GetField(field, Private)!.SetValue(game.Plugin, value);

    private static string[]? skinBones;
    private static List<Mannequin.Vertex>? skin;
    private static string[] SkinBones => skinBones ??= Mannequin.Names();
    private static List<Mannequin.Vertex> Skin => skin ??= Mannequin.Make(SkinBones);

    private void Heard(string line)
    {
        // How each hand was found is of no interest here.
        if (line.Contains("\" found", StringComparison.Ordinal) || line.Contains(" check (", StringComparison.Ordinal))
            return;

        said.Add((line, 0f));
        if (said.Count > 3)
            said.RemoveAt(0);
    }

    /// <summary> The made-up world: a floor, for a hand or a foot put on it with the touch key held. </summary>
    private static WorldProbe.Met? Ground(Vector3 from, Vector3 way, float reach)
    {
        if (way.Y > -1e-6f || -from.Y / way.Y is not (var down and > 0f) || down > reach)
            return null;

        var at = from + way * down;
        return new WorldProbe.Met(at, Vector3.UnitY, at, at + Vector3.UnitZ, at + Vector3.UnitX, 0x4000);
    }

    // ---- what the page asks ----------------------------------------------------------------------------------------------------------------------------------

    public void Ask(string what)
    {
        switch (what)
        {
            case "main": main.Toggle(); break;
            case "settings": game.Plugin.OpenSettings(); break;
            case "guide": game.Plugin.OpenGuide(); break;
            case "news": game.Plugin.OpenChangelog(); break;
            case "names": bones.Names = !bones.Names; break;
            case "view": (camera.Yaw, camera.Pitch, camera.Far) = (0.42f, 0.12f, 3.75f); break;
            case "closer": Zoom(0.82f); break;
            case "further": Zoom(1.22f); break;
            case "anim":
                if (main.IsOpen)
                    main.Show(MainWindow.Tab.Animations);
                anims.Play("Slow dance");
                break;
            case "wave": actors[1].Motion.Do(Doing.Wave); break;
            case "dance" or "kneel":
                anims.Stop();
                var doing = what == "dance" ? Doing.Dance : Doing.Kneel;
                var stop = actors[0].Motion.Doing == doing;
                foreach (var actor in actors)
                    actor.Motion.Do(stop ? Doing.Stand : doing);
                break;
            default: Together(what); break;
        }
    }

    public void Zoom(float by) => camera.Far = Math.Clamp(camera.Far * by, 1f, 7f);

    /// <summary> Puts the two as they stand for something, with what it needs switched on for the user, as on Entwine's Touch tab. </summary>
    private void Together(string what, bool at = false)
    {
        anims.Ends();
        scene = what;
        Stand(what, at);
    }

    private void Stand(string what, bool at = false)
    {
        strolling = what == "walk";

        // Mira is fine with all of it, so it is the user's own switches on the Touch tab that say what happens.
        var theirs = actors[1].Body.Member.Runtime.Setup;
        (theirs.Holding, theirs.Hugs, theirs.Kiss, theirs.HugBehind, theirs.HugSide) = (true, true, true, true, true);
        var mine = actors[0].Body.Member.Runtime.Setup;
        (mine.Holding, mine.Hugs, mine.Kiss, mine.HugBehind, mine.HugSide) = (what is "hands" or "walk" or "hug" or "kiss", what is "hug" or "kiss", what == "kiss", what == "behind", what == "side");
        foreach (var actor in actors)
        {
            actor.Body.Member.Runtime.HandInHand = strolling;
            if (strolling)
                actor.Motion.Do(Doing.Stand);
        }

        var (you, yourYaw, friend, friendYaw) = what switch
        {
            "hands" => (new Vector3(-0.31f, 0f, 0f), 0f, new Vector3(0.31f, 0f, 0f), 0f),
            "hug" or "kiss" => (new Vector3(-0.17f, 0f, 0f), 90f, new Vector3(0.17f, 0f, 0f), -90f),
            "behind" => (new Vector3(-0.15f, 0f, 0f), 90f, new Vector3(0.15f, 0f, 0f), 90f),
            "side" => (new Vector3(-0.19f, 0f, 0f), 0f, new Vector3(0.19f, 0f, 0f), 0f),
            _ => (new Vector3(-0.27f, 0f, 0f), 75f, new Vector3(0.27f, 0f, 0f), -75f),
        };

        if (strolling)
        {
            strolled = 0f;
            StrollGoals();
            return;
        }

        Send(actors[0], you, yourYaw, at);
        Send(actors[1], friend, friendYaw, at);
    }

    private static void Send(Actor actor, Vector3 goal, float yaw, bool at)
    {
        (actor.Goal, actor.GoalYaw, actor.Dragged) = (goal, yaw, false);
        if (at)
            (actor.At, actor.Yaw) = (goal, yaw);
    }

    private void StrollGoals()
    {
        var angle = strolled / Round;
        var (sin, cos) = MathF.SinCos(angle);
        var outward = new Vector3(sin, 0f, cos);
        var facing = angle * 180f / MathF.PI + 90f;
        Send(actors[0], outward * (Round + 0.29f), facing, false);
        Send(actors[1], outward * (Round - 0.29f), facing, false);
    }

    public static Vector3 DotOf(Vector3 at, float yaw, float size)
    {
        var (sin, cos) = MathF.SinCos(yaw * MathF.PI / 180f);
        return at - new Vector3(sin, 0f, cos) * (RingWide * size);
    }

    // ---- a frame ---------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> The game's part of a frame: the two move, and the plugin does its work on them. </summary>
    public void Step(float dt)
    {
        steppedAt = Environment.TickCount64;

        // The part for adults stays in the game, whatever is pressed in the settings here.
        if (game.Config.AdultContent)
        {
            game.Config.AdultContent = false;
            Heard("adult content stays in the game");
        }

        if (strolling && actors.All(a => Vector3.Distance(a.At, a.Goal) < 0.25f))
        {
            strolled += Stroll * dt;
            StrollGoals();
        }

        foreach (var actor in actors)
        {
            Move(actor, dt);
            actor.Motion.Frame(dt);
            actor.Body.Member.Runtime.Emoting = actor.Motion.Emoting;
            actor.Body.Character.Place(actor.At, actor.Yaw, Actor.Size);
        }

        anims.Step();
        game.Frame(dt);
        for (var i = said.Count - 1; i >= 0; i--)
        {
            said[i] = (said[i].Line, said[i].Age + dt);
            if (said[i].Age > 7f)
                said.RemoveAt(i);
        }
    }

    private void Move(Actor actor, float dt)
    {
        var way = actor.Goal - actor.At;
        var far = way.Length();
        var most = (actor.Dragged ? 2.6f : Pace) * dt;
        var went = far > most ? way * (most / far) : way;
        actor.At += went;

        // A body with some way to go looks where it walks, and turns as it is meant to stand once it is nearly there.
        var walks = !actor.Dragged && !strolling && far > 0.35f;
        var yaw = walks ? MathF.Atan2(way.X, way.Z) * 180f / MathF.PI : actor.GoalYaw;
        var turn = MathF.IEEERemainder(yaw - actor.Yaw, 360f);
        actor.Yaw += Math.Clamp(turn, -TurnPace * dt, TurnPace * dt) * (MathF.Abs(turn) < 25f ? 0.35f + 0.65f * MathF.Abs(turn) / 25f : 1f);
        actor.Motion.Speed += (went.Length() / dt - actor.Motion.Speed) * (1f - MathF.Exp(-dt * 12f));
    }

    /// <summary> What shows: the scene, the plugin's marks in it, and its windows. </summary>
    public void Draw(float dt, float scale, ImFontPtr font)
    {
        var io = ImGui.GetIO();
        var size = io.DisplaySize;
        Mouse(io, scale);

        // The two stand in the middle of what the main window leaves free, unless there is hardly any.
        var free = main.IsOpen && size.X > 860f * scale ? 494f * scale : 0f;
        var middle = new Vector2((free + size.X) * 0.5f, size.Y * 0.5f - 26f * scale);
        var ease = viewed ? 1f - MathF.Exp(-dt * 6f) : 1f;
        viewed = true;
        camera.Size = size;
        camera.Middle += (middle - camera.Middle) * ease;
        var between = (actors[0].At + actors[1].At) * 0.5f;
        camera.At += (between with { Y = 0.78f } - camera.At) * (1f - MathF.Exp(-dt * 3.5f));
        camera.Settle();

        var list = ImGui.GetBackgroundDrawList();
        Bones.Floor(list, camera, scale);
        for (var i = 0; i < 2; i++)
            Bones.Ring(list, camera, scale, actors[i].At, actors[i].Yaw, Actor.Size, actors[i].Colour, over == i && !overDot, over == i && overDot);
        foreach (var actor in actors)
            bones.Add(camera, actor.Body, actor.Colour);
        bones.Draw(list, camera, scale);
        foreach (var actor in actors)
        {
            if (bones.Names)
                Bones.Label(list, camera, font, scale, actor.Body, actor.Colour);
            if (camera.Project(actor.Body.Character.WorldNow("j_kao", 0) + new Vector3(0f, 0.325f, 0f)) is not { } head)
                continue;

            var name = actor.Body.Name;
            var from = head - new Vector2(ImGui.CalcTextSize(name).X * 0.5f, 0f);
            list.AddText(from + new Vector2(scale), 0xB0000000, name);
            list.AddText(from, ImGui.GetColorU32(new Vector4(Vector3.Lerp(actor.Colour, Vector3.One, 0.35f), 1f)), name);
        }

        Said(list, size, scale, font);
        Theme.Tick(game.Config.Enabled, dt);
        game.Plugin.Overlay.Draw();

        var margin = 14f * scale;
        Show(main, new Vector2(margin, margin), scale);
        Show(settings, new Vector2(MathF.Max(margin, size.X - 814f * scale), margin * 3f), scale);
        Show(guide, new Vector2(MathF.Max(margin, 500f * scale), margin * 5f), scale);
        Show(news, new Vector2(MathF.Max(margin, (size.X - 680f * scale) * 0.5f), margin), scale);
        Show(game.Plugin.Toasts, null, scale);
    }

    /// <summary> The last lines of the plugin's log, in the corner. </summary>
    private void Said(ImDrawListPtr list, Vector2 size, float scale, ImFontPtr font)
    {
        var letters = 13f * scale;
        var at = new Vector2(size.X - 16f * scale, 14f * scale);
        for (var i = 0; i < said.Count; i++)
        {
            var (line, age) = said[i];
            var alpha = Math.Clamp(7f - age, 0f, 1f) * (i == said.Count - 1 ? 0.95f : 0.55f);
            var wide = ImGui.CalcTextSize(line).X * letters / ImGui.GetFontSize();
            list.AddText(font, letters, at with { X = at.X - wide }, ImGui.GetColorU32(new Vector4(0.83f, 0.82f, 0.90f, alpha)), line);
            at.Y += letters * 1.4f;
        }
    }

    /// <summary> One of the plugin's windows on its own, as big as the picture it gets on the page. True when something in it opened another window: that one is on the stage. </summary>
    public bool DrawBeside(string which, float dt)
    {
        // The two up on the stage go on while only this window is in sight: it says what they do.
        if (Environment.TickCount64 - steppedAt > 30)
            Step(dt);
        Theme.Tick(game.Config.Enabled, dt);
        var (before, asked) = (Opened, anims.Now);
        Alone(beside[which], ImGui.GetIO().DisplaySize, ImGuiWindowFlags.None);
        return (Opened & ~before) != 0 || anims.Now != null && !ReferenceEquals(anims.Now, asked);
    }

    private int Opened => (settings.IsOpen ? 1 : 0) | (guide.IsOpen ? 2 : 0) | (news.IsOpen ? 4 : 0) | (main.IsOpen ? 8 : 0);

    /// <summary> Draws a window that fills its picture and stays put. </summary>
    public static void Alone(Window window, Vector2? size, ImGuiWindowFlags more)
    {
        window.PreDraw();
        ImGui.SetNextWindowPos(Vector2.Zero);
        if (size is { } all)
            ImGui.SetNextWindowSize(all);
        if (ImGui.Begin(window.WindowName, window.Flags | more | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings))
            window.Draw();
        ImGui.End();
        window.PostDraw();
    }

    /// <summary> One of the plugin's windows, as Dalamud would put it on screen. </summary>
    private void Show(Window window, Vector2? first, float scale)
    {
        if (!window.IsOpen)
        {
            if (open.Remove(window))
                window.OnClose();
            return;
        }

        var opened = open.Add(window);
        if (opened)
            window.OnOpen();
        window.PreOpenCheck();
        window.Update();
        if (!window.DrawConditions())
            return;

        var display = ImGui.GetIO().DisplaySize;

        // The page's own buttons lie over the bottom of the stage.
        var most = Vector2.Max(display - new Vector2(28f, 28f + 78f) * scale, new Vector2(200f));
        window.PreDraw();
        if (window.Position is { } place)
            ImGui.SetNextWindowPos(place, window.PositionCondition);
        else if (first is { } corner)
            ImGui.SetNextWindowPos(corner, ImGuiCond.FirstUseEver);
        if (window.Size is { } size)
            ImGui.SetNextWindowSize(Vector2.Min(size * scale, most), window.SizeCondition);
        if (window.SizeConstraints is { } limits)
            ImGui.SetNextWindowSizeConstraints(Vector2.Min(limits.MinimumSize * scale, most), most);
        if (opened)
            ImGui.SetNextWindowFocus();

        var stays = true;
        var bare = (window.Flags & ImGuiWindowFlags.NoTitleBar) != 0;
        if (bare ? ImGui.Begin(window.WindowName, window.Flags) : ImGui.Begin(window.WindowName, ref stays, window.Flags))
            window.Draw();
        ImGui.End();
        window.PostDraw();
        if (!stays)
            window.IsOpen = false;
    }

    // ---- the mouse in the scene ------------------------------------------------------------------------------------------------------------------------------

    /// <summary> The plugin's own mouse handling has skin under the mouse, or a press going on. </summary>
    private bool Touches
    {
        get
        {
            var hit = overPat.GetValue(game.Plugin.Acts)!;
            return press.GetValue(game.Plugin.Acts) != null || (bool)hit.GetType().GetField("Found")!.GetValue(hit)!;
        }
    }

    private void Mouse(ImGuiIOPtr io, float scale)
    {
        var mouse = io.MousePos;
        if (grip != Grip.None && !io.MouseDown[0] && !io.MouseDown[1])
            grip = Grip.None;

        if (grip == Grip.None)
        {
            (over, overDot) = (-1, false);
            var window = ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) && !Touches;
            if (window || Touches || ImGui.IsAnyItemActive())
                return;

            if (camera.Floor(mouse) is { } floor)
                Under(floor);
            if (!io.MouseClicked[0] && !io.MouseClicked[1])
            {
                if (over >= 0)
                    ImGui.SetMouseCursor(overDot ? ImGuiMouseCursor.Hand : ImGuiMouseCursor.ResizeAll);
                return;
            }

            (grip, gripOf) = (over < 0 || io.MouseClicked[1] ? Grip.View : overDot ? Grip.Dot : Grip.Ring, over);
            if (grip == Grip.Ring)
                gripAt = actors[gripOf].At - camera.Floor(mouse)!.Value;
            if (grip != Grip.View)
            {
                strolling = false;
                anims.Ends();
                foreach (var actor in actors)
                {
                    actor.Body.Member.Runtime.HandInHand = false;
                    (actor.Goal, actor.GoalYaw) = (actor.At, actor.Yaw);
                }
            }
        }

        if (grip == Grip.View)
        {
            camera.Yaw -= io.MouseDelta.X / scale * 0.008f;
            camera.Pitch = Math.Clamp(camera.Pitch + io.MouseDelta.Y / scale * 0.006f, -0.03f, 1.4f);
            return;
        }

        if (camera.Floor(mouse) is not { } now)
            return;

        var held = actors[gripOf];
        held.Dragged = true;
        if (grip == Grip.Ring)
        {
            var goal = (now + gripAt) with { Y = 0f };
            held.Goal = goal.Length() > Room ? goal * (Room / goal.Length()) : goal;
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
        }
        else
        {
            var way = held.At - now;
            held.GoalYaw = MathF.Atan2(way.X, way.Z) * 180f / MathF.PI;
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        }
    }

    private void Under(Vector3 floor)
    {
        var best = float.MaxValue;
        for (var i = 0; i < 2; i++)
        {
            if (Vector3.Distance(floor, DotOf(actors[i].At, actors[i].Yaw, Actor.Size)) < 0.075f)
            {
                (over, overDot) = (i, true);
                return;
            }

            var off = Vector3.Distance(floor, actors[i].At);
            if (off < RingWide * 1.15f && off < best)
                (over, best) = (i, off);
        }
    }

    /// <summary> The main window is open: the page lets it have a finger's drags then. </summary>
    public bool WindowOpen => main.IsOpen || settings.IsOpen || news.IsOpen || guide.IsOpen;

    /// <summary> What the two do with each other just now, for a check from outside. </summary>
    public string State()
        => string.Join("; ", actors.Select(a =>
        {
            var m = a.Body.Member.Runtime;
            return FormattableString.Invariant($"{a.Body.Name}: hug {m.HugWeight:F2} kiss {m.KissWeight:F2} at {a.At.X:F2},{a.At.Z:F2} hands {string.Join(",", m.Hands.Select(h => $"{h.Use}/{h.Weight:F2}/{h.Act?.Kind.ToString() ?? "-"}"))}");
        })) + $"; over {over} touches {Touches} open {string.Join(",", open.Select(w => w.WindowName.Split('#')[0]))}";

    /// <summary> Where a bone shows on the picture, for a check from outside. </summary>
    public Vector2 Shows(int who, string bone) => camera.Project(actors[who].Body.Character.WorldNow(bone)) ?? new Vector2(-1f);
}
