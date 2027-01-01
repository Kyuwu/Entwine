using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace Entwine.Portraits;

/// <summary> Shows the people of the previews as they look in the game right now. Whatever goes wrong, it is switched off until Entwine is loaded again, and everybody is bones as before. </summary>
internal sealed class BodyPictures : IBodyPictures, IDisposable
{
    /// <summary> How long somebody takes to come up where bones were, in seconds; and for how many frames a picture is kept that the windows may still draw. </summary>
    private const float ComesIn = 0.25f;
    private const int StillDrawn = 4;

    private readonly Func<nint> device;
    private readonly BodyBuffers?[] still = new BodyBuffers?[2];
    private readonly Vector4[][] rows = [new Vector4[3 * BodyShape.MostBones], new Vector4[3 * BodyShape.MostBones], new Vector4[3 * StillShapes.Boxes]];
    private readonly Queue<(int Frame, BodyPicture What)> gone = new();

    /// <summary> The pictures the places in the windows have now; those taken from them are in "gone". No window lets go of its own when Entwine closes. </summary>
    private readonly HashSet<BodyPicture> held = [];
    private readonly SurfacePaint?[][] plain = [new SurfacePaint?[1], new SurfacePaint?[1], new SurfacePaint?[1]];
    private volatile BodyPainter? painter;
    private volatile BodyLooks? looks;
    private int frame, keptAt, failed;

    /// <summary> Why nobody is shown as themselves any more; null while that goes well. </summary>
    public string? Failure { get; private set; }
    public bool Works => Failure == null;

    private System.Threading.Tasks.Task? starts;

    public BodyPictures(Func<nint> device) => this.device = device;

    /// <summary> Where looks are kept, and whose (<see cref="BodyLooks.Keeps"/>). </summary>
    public string? Folder { get; init; }
    public Func<string, bool> Keeps { get; init; } = static _ => false;

    /// <summary> How somebody is made who is not there, from when they were; null when that is not known. </summary>
    public AnimBody? BodyOf(string name) => Failure == null && Start() ? looks!.BodyOf(name) : null;

    /// <summary> How somebody is made who is there now. </summary>
    public void Knows(string name, AnimBody body) => looks?.Knows(name, body);

    /// <summary> Looks at somebody who is drawn in the game, if a picture wants them. With the deformer's gate held. </summary>
    public unsafe void See(string name, GameObject* actor, (SurfaceJob Job, string? Table)? shown)
    {
        if (looks == null || Failure != null)
            return;
        try
        {
            looks.See(name, actor, shown);
        }
        catch (Exception e)
        {
            Fail("looking at somebody", e);
        }
    }

    /// <summary> Once a frame: lets go of what nobody needs any more. </summary>
    public void Tick()
    {
        frame++;
        looks?.Tidy();
        painter?.Tidy();
        while (gone.TryPeek(out var first) && frame - first.Frame > StillDrawn)
            gone.Dequeue().What.Dispose();

        // Once something went wrong nobody is painted any more: all of it goes as soon as it is off the screen.
        if (Failure != null && painter != null && ++failed > StillDrawn)
            Dispose();
    }

    public bool Paint(BodyFigure figure, BodyScene scene, Vector2 room, float scale, float time, in BodyLight light)
    {
        if (!Ready(room))
            return false;
        foreach (var one in scene.People)
            one.Move(time);
        return Paint(figure, scene.People, scene.Names, scene, BodyView.Of(scene, Whole(room), scale), Whole(room), light);
    }

    public bool Paint(BodyFigure figure, PairSitting two, in BodyCamera camera, Vector2 room, in BodyLight light)
        => Ready(room) && Paint(figure, two.People, two.Names, null, camera, Whole(room), light);

    public bool Paint(BodyFigure figure, FaceSitting one, Vector2 room, in BodyLight light)
        => Ready(room) && Paint(figure, one.People, one.Names, null, one.Camera(Whole(room)), Whole(room), light);

    private bool Ready(Vector2 room) => Failure == null && room.X >= 8f && room.Y >= 8f && Start();

    private static Vector2 Whole(Vector2 room) => new((int)room.X, (int)room.Y);

    private bool Paint(BodyFigure figure, BodyPose[] people, string[] names, BodyScene? on, in BodyCamera camera, Vector2 room, in BodyLight light)
    {
        try
        {
            lock (looks!.Gate)
            {
                var drawn = Draw(figure, people, names, on, camera, room, light);
                if (frame != keptAt)
                    looks.KeepSome();
                keptAt = frame;
                return drawn;
            }
        }
        catch (Exception e)
        {
            painter?.Drop();
            Fail("painting", e);
            return false;
        }
    }

    public nint Shown(BodyFigure figure) => figure is { Painted: true, Picture: { } picture } && Failure == null ? picture.Handle : 0;

    public void Drop(BodyFigure figure)
    {
        TakeAway(figure);
        (figure.Painted, figure.Come) = (false, 0f);
    }

    /// <summary> Takes its picture from a place. It is let go of some frames later: it may still be on its way to the screen. </summary>
    private void TakeAway(BodyFigure figure)
    {
        if (figure.Picture is not { } picture)
            return;
        held.Remove(picture);
        gone.Enqueue((frame, picture));
        figure.Picture = null;
    }

    /// <summary> Somebody's file goes, as they are off the user's list; or it goes on under the name they have "now". </summary>
    public void Forget(string name, string? now = null)
    {
        looks?.Forget(name);
        if (Folder is not { } folder)
            return;
        System.Threading.Tasks.Task.Run(() =>
        {
            LookFile.Forget(folder, name, now);

            // Whoever was looked for under the new name too early is looked for again.
            if (now != null)
                looks?.Forget(now);
        });
    }

    /// <summary> True once everything is there to paint with. It is made aside the first time: the game does not wait for it. </summary>
    private bool Start()
    {
        if (looks != null)
            return true;
        if (starts != null || device() is not (not 0 and var given))
            return false;

        starts = System.Threading.Tasks.Task.Run(() =>
        {
            BodyPainter? made = null;
            try
            {
                made = new BodyPainter(given, Shader);
                var shapes = (made.Upload(StillShapes.Bones()), made.Upload(StillShapes.Box()));
                lock (still)
                {
                    if (Failure != null)
                    {
                        shapes.Item1.Dispose();
                        shapes.Item2.Dispose();
                        made.Dispose();
                        return;
                    }

                    (still[0], still[1]) = shapes;
                    painter = made;
                    looks = new BodyLooks(made) { Says = static words => FileLog.Write($"pictures: {words}"), Folder = Folder, Keeps = Keeps };
                }
            }
            catch (Exception e)
            {
                made?.Dispose();
                Fail("starting", e);
            }
        });
        return false;
    }

    private static byte[] Shader(string name)
    {
        using var from = typeof(BodyPictures).Assembly.GetManifestResourceStream($"Entwine.Shaders.{name}.cso") ?? throw new FileNotFoundException(name);
        var bytes = new byte[from.Length];
        from.ReadExactly(bytes);
        return bytes;
    }

    private bool Draw(BodyFigure figure, BodyPose[] poses, string[] names, BodyScene? on, in BodyCamera camera, Vector2 room, in BodyLight light)
    {
        var (wide, high) = ((int)room.X, (int)room.Y);
        // Everybody is asked for, or one would only be looked at once the other is there.
        var (people, themselves) = (Math.Min(poses.Length, 2), 0);
        Span<bool> here = stackalloc bool[2];
        var worn = new BodyLooks.Look?[2];
        for (var p = 0; p < people; p++)
        {
            worn[p] = names[p].Length > 0 ? looks!.Of(names[p]) : null;
            here[p] = worn[p] != null;
            themselves += here[p] ? 1 : 0;
        }

        // The two come together, unless one of them takes too long or cannot be shown at all.
        if (themselves == 0 || !here[0] && looks!.Comes(names[0]) || people > 1 && !here[1] && looks!.Comes(names[1]))
            return false;

        // Another size is another picture, but whoever is in it is there as much as before.
        if (figure.Picture is { } old && (old.Wide != wide || old.High != high))
            TakeAway(figure);
        if (figure.Picture is not { } picture)
            held.Add(picture = figure.Picture = new BodyPicture());

        // By the time and not by the paintings: a tile of a full wall is not painted in every frame.
        var now = Environment.TickCount64;
        figure.Come = figure.Painted ? MathF.Min(1f, figure.Come + MathF.Min(now - figure.PaintedAt, 100f) / (1000f * ComesIn)) : 0.35f;
        figure.PaintedAt = now;

        painter!.Begin(picture, wide, high, camera);
        // Their lights and shadows, then themselves, and last what is seen through.
        for (var pass = 0; pass < 3; pass++)
        {
            if (pass == 1 && on != null && (on.Seat != null || on.View.Bed != null))
            {
                StillShapes.Seat(on, rows[2]);
                painter.Stands(new Painted { Shape = still[1]!, Paints = Plain(2, light.Seat), Rows = rows[2], Fade = Faded(light.Ground, figure.Come) });
            }

            for (var p = 0; p < people; p++)
            {
                var pose = poses[p];
                var count = pass == 0 ? Stand(pose, worn[p], rows[p]) : 3 * (worn[p]?.Shape!.Bones.Length ?? PreviewClip.Lines.Length);
                var role = p == light.Me ? light.Mine : light.Others;
                var (floor, around) = pass == 0 ? BodyView.Light(pose, camera.Floor) : default;
                var one = new Painted
                {
                    Shape = worn[p]?.On ?? still[0]!, Paints = worn[p]?.Paints ?? Plain(p, role), Rows = rows[p].AsSpan(0, count), Colours = worn[p]?.Colours ?? default,
                    Role = role with { W = 0.6f }, Fade = Faded(light.Ground, figure.Come * (p == light.Me ? light.Here : light.There)), Floor = floor, Wide = here[p] ? around : 0f,
                };
                if (pass == 0)
                    painter.Shades(one);
                else if (pass == 1)
                    painter.Stands(one);
                else
                    painter.Thin(one);
            }
        }

        painter.Done();
        return figure.Painted = true;
    }

    private static Vector4 Faded(Vector4 ground, float there) => ground with { W = there };

    /// <summary> Where the bones of somebody are now, as rows for the graphics card; and how many of those. </summary>
    private static int Stand(BodyPose pose, BodyLooks.Look? look, Vector4[] into)
    {
        if (look?.Shape is { } shape)
        {
            var bound = pose.Bind(shape);
            pose.Rows(bound, into);
            return 3 * bound.Length;
        }

        Span<Vector3> joints = stackalloc Vector3[PreviewClip.Joints];
        pose.Joints(joints);
        StillShapes.Stand(joints, pose.Size, into);
        return 3 * PreviewClip.Lines.Length;
    }

    private SurfacePaint?[] Plain(int which, Vector4 colour)
    {
        plain[which][0] = new SurfacePaint { Kind = PaintKind.Plain, Tint = new Vector3(colour.X, colour.Y, colour.Z) };
        return plain[which];
    }

    private void Fail(string doing, Exception e)
    {
        Failure = $"{doing}: {e.GetType().Name}: {e.Message}";
        FileLog.Write($"pictures: nobody is shown as themselves any more, everybody is bones, as something went wrong while {doing}: {e}");
    }

    public void Dispose()
    {
        lock (still)
        {
            Failure ??= "Entwine closed";
            while (gone.TryDequeue(out var one))
                one.What.Dispose();
            foreach (var picture in held)
                picture.Dispose();
            held.Clear();
            looks?.Dispose();
            foreach (var shape in still)
                shape?.Dispose();
            painter?.Dispose();
            (looks, painter) = (null, null);
        }
    }
}
