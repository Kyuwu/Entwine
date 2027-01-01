using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Entwine.Anims;
using Entwine.Deform;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Client.System.Resource.Handle;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Entwine.Portraits;

/// <summary> What the people of the pictures look like right now: their shape out of the models they show, and their colours and textures as the game has them on its graphics card.
/// Looked at only while somebody asks for them, on the game's thread; a shape is made on a worker. </summary>
internal sealed unsafe class BodyLooks(BodyPainter painter) : IDisposable
{
    /// <summary> Somebody's look. </summary>
    public sealed class Look : IDisposable
    {
        internal SurfaceJob? Job;
        internal int Serial;
        internal ulong Painted;

        /// <summary> What the files of its shape were when that was made; 0 for none. </summary>
        internal ulong Made;
        internal long AskedAt, SeenAt, LookedAt, FirstAt, PaintedAt;

        /// <summary> It was looked for on the disk; what is shown is from there; and it is to be kept there as it is now. </summary>
        internal bool FileAsked, FromFile, Keep;

        /// <summary> How their body is made, as it was seen last or as it was kept. </summary>
        public AnimBody? Body { get; internal set; }

        /// <summary> Of each slot the model that was last found to be the one the shape is made of. </summary>
        internal readonly Dictionary<int, nint> Known = [];

        /// <summary> The shape of what they wear now, until its colours are there as well: what they wore before is shown as long. </summary>
        internal (BodyShape Shape, BodyBuffers On)? Next;

        public BodyShape? Shape { get; internal set; }
        public BodyBuffers? On { get; internal set; }
        public SurfacePaint?[] Paints { get; internal set; } = [];
        public BodyColours Colours { get; internal set; }

        /// <summary> There is something to draw. </summary>
        public bool Ready => On != null && Paints.Length > 0;

        internal void Strip()
        {
            foreach (var paint in Paints)
                paint?.Dispose();
            (Paints, Painted) = ([], 0);
        }

        public void Dispose()
        {
            Serial++;
            Strip();
            On?.Dispose();
            Next?.On.Dispose();
            (On, Shape, Job, Next) = (null, null, null, null);
        }
    }

    /// <summary> Milliseconds after which nobody asks for a look any more, and after which it is let go of: textures are large. And so many are kept at once. </summary>
    private const long Asked = 2000, Kept = 600_000;

    /// <summary> And how often somebody is looked at. </summary>
    private const long Every = 120;
    private const int Most = 6;

    private readonly object gate = new();

    /// <summary> Held while somebody's look is drawn: it is not let go of meanwhile. </summary>
    public object Gate => gate;
    private readonly Dictionary<string, Look> looks = new(StringComparer.Ordinal);

    /// <summary> What was read of the files, with when each was written: one that is changed in its place is read again. </summary>
    private readonly Dictionary<string, (long Stamp, Task<MaterialFile?> File)> materials = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (long Stamp, RaceDeform Table)> tables = new(StringComparer.Ordinal);

    /// <summary> Something went wrong with somebody's look, for the log: said once. </summary>
    public Action<string>? Says { get; init; }

    /// <summary> Somebody's look, which is asked for with this; null until it is there. </summary>
    public Look? Of(string name)
    {
        var now = Environment.TickCount64;
        lock (gate)
        {
            if (!looks.TryGetValue(name, out var look))
            {
                // Whoever nobody asks for now makes room.
                if (looks.Count >= Most)
                {
                    var (last, oldest) = looks.MinBy(static one => one.Value.AskedAt);
                    if (now - oldest.AskedAt < Asked)
                        return null;
                    oldest.Dispose();
                    looks.Remove(last);
                }

                looks[name] = look = new Look { SeenAt = now, FirstAt = now };
            }

            look.AskedAt = now;
            if (!look.Ready && !look.FileAsked && Folder is { } folder && Keeps(name))
            {
                look.FileAsked = true;
                Fetch(look, LookFile.PathOf(folder, name));
            }

            return look.Ready ? look : null;
        }
    }

    // ---- looks that are kept ----

    /// <summary> Where looks are kept, null for nowhere; and whose: the user's and their companions', never a pair's. </summary>
    public string? Folder { get; init; }
    public Func<string, bool> Keeps { get; init; } = static _ => false;

    /// <summary> How somebody's body is who is not there, from when they were; null when that is not known. Asks for their look with it. </summary>
    public AnimBody? BodyOf(string name)
    {
        Of(name);
        lock (gate)
            return looks.TryGetValue(name, out var look) ? look.Body : null;
    }

    /// <summary> Somebody's body as it was seen now. </summary>
    public void Knows(string name, AnimBody body)
    {
        lock (gate)
        {
            if (!looks.TryGetValue(name, out var look))
                return;

            // Another body is kept too, once it has been the same for a while: bones can be changed bit by bit.
            if (look.Body is { } was && (!was.Like(body) || (was.Build is { } a && body.Build is { } b ? !b.Like(a) : was.Build != body.Build)))
                (look.Keep, look.PaintedAt) = (Folder != null && !look.FromFile, Environment.TickCount64);
            look.Body = body;
        }
    }

    /// <summary> Lets go of somebody at once: the name is nobody's any more, or somebody else's. </summary>
    public void Forget(string name)
    {
        lock (gate)
        {
            if (looks.Remove(name, out var look))
                look.Dispose();
        }
    }

    /// <summary> Shows somebody as they were kept, until they are seen themselves. </summary>
    private void Fetch(Look look, string path) => Task.Run(() =>
    {
        var views = Array.Empty<nint>();
        try
        {
            if (LookFile.Read(path) is not { } file)
                return;

            // One by one, so that those before one that goes wrong are let go of. After these nothing can go wrong.
            views = new nint[file.Pictures.Length];
            for (var i = 0; i < views.Length; i++)
                views[i] = painter.Picture(file.Pictures[i]);
            var on = painter.Upload(file.Shape);
            var paints = Array.ConvertAll(file.Paints, kept =>
            {
                if (kept == null)
                    return null;
                var paint = new SurfacePaint { Kind = kept.Kind, Tint = kept.Tint, Shaded = kept.Shaded, TableRows = kept.TableRows };
                for (var i = 0; i < SurfacePaint.Views; i++)
                    paint.Hold(i, kept.Pictures[i] >= 0 ? views[kept.Pictures[i]] : 0);
                return paint;
            });
            lock (gate)
            {
                // They came meanwhile, or nobody is there any more to show it to.
                if (look.Ready || !looks.ContainsValue(look))
                {
                    on.Dispose();
                    foreach (var paint in paints)
                        paint?.Dispose();
                    return;
                }

                (look.On, look.Shape, look.Paints, look.Colours, look.FromFile) = (on, file.Shape, paints, file.Colours, true);
                look.Body ??= file.Body;
            }
        }
        catch (ObjectDisposedException)
        {
            // Entwine closed meanwhile.
        }
        catch (Exception e)
        {
            Says?.Invoke($"a look that was kept cannot be shown ({e.GetType().Name}): it is made again when they are there");
        }
        finally
        {
            foreach (var view in views)
            {
                if (view != 0)
                    Marshal.Release(view);
            }
        }
    });

    /// <summary> A look on its way to the disk: its textures come back from the graphics card a few in each frame. </summary>
    private sealed class Keeping
    {
        public required string Name;
        public required Look Look;
        public required ulong Painted;
        public required BodyShape Shape;
        public required AnimBody Body;
        public required BodyColours Colours;
        public required KeptPaint?[] Paints;
        public readonly List<nint> Views = [];
        public readonly List<PictureCopy?> Copies = [];
        public readonly List<KeptPicture> Pictures = [];
    }

    private Keeping? keeping;

    /// <summary> Milliseconds a look and its body have to stay as they are before they are kept, how many textures are copied or read in a frame, and how large they are kept:
    /// what colours the skin and the clothes larger. </summary>
    private const long Settled = 2500;
    private const int InAFrame = 6, Large = 512, Small = 256;
    private const int DiffusePlace = 3, TablePlace = 4;

    /// <summary> One step of keeping a look that is another one than before. For the thread that paints, with the gate held. </summary>
    public void KeepSome()
    {
        if (keeping == null)
        {
            var now = Environment.TickCount64;
            foreach (var (name, look) in looks)
            {
                if (!look.Keep || !Keeps(name) || look.Next != null || look.FromFile || !look.Ready || look.Body is not { } body || now - look.PaintedAt < Settled)
                    continue;
                look.Keep = false;
                keeping = Begin(name, look, body);
                return;
            }

            return;
        }

        var on = keeping;
        if (on.Look.Painted != on.Painted || !on.Look.Ready)
        {
            StopKeeping();
            return;
        }

        for (var i = 0; i < InAFrame; i++)
        {
            if (on.Copies.Count < on.Views.Count)
            {
                var at = on.Copies.Count;
                var large = Array.Exists(on.Paints, paint => paint != null && paint.Pictures[DiffusePlace] == at);
                on.Copies.Add(painter.Copy(on.Views[at], large ? Large : Small));
                continue;
            }

            if (on.Pictures.Count == on.Views.Count)
            {
                keeping = null;
                Write(on);
                return;
            }

            // One of a kind that is not kept is a white point.
            var copy = on.Copies[on.Pictures.Count];
            if ((copy == null ? new KeptPicture(28, 1, 1, [[255, 255, 255, 255]]) : painter.Read(copy)) is not { } picture)
                return;
            on.Pictures.Add(picture);
            copy?.Dispose();
        }
    }

    private static Keeping Begin(string name, Look look, AnimBody body)
    {
        var made = new Keeping { Name = name, Look = look, Painted = look.Painted, Shape = look.Shape!, Body = body, Colours = look.Colours, Paints = new KeptPaint?[look.Paints.Length] };
        for (var p = 0; p < made.Paints.Length; p++)
        {
            if (look.Paints[p] is not { } paint)
                continue;
            var pictures = new int[SurfacePaint.Views];
            for (var i = 0; i < pictures.Length; i++)
            {
                pictures[i] = paint.Held[i] == 0 ? -1 : made.Views.IndexOf(paint.Held[i]);
                if (pictures[i] >= 0 || paint.Held[i] == 0)
                    continue;
                pictures[i] = made.Views.Count;
                made.Views.Add(paint.Held[i]);
            }

            made.Paints[p] = new KeptPaint(paint.Kind, paint.Tint, paint.Shaded, paint.TableRows, pictures);
        }

        return made;
    }

    private void StopKeeping()
    {
        foreach (var copy in keeping?.Copies ?? [])
            copy?.Dispose();
        keeping = null;
    }

    private void Write(Keeping done)
    {
        var path = LookFile.PathOf(Folder!, done.Name);
        Task.Run(() =>
        {
            try
            {
                // By what it is and not by when: the same outfit on another day is not written again.
                var of = LookFile.Sum(done.Body, done.Shape, done.Colours, done.Pictures);
                if (LookFile.OfFile(path) == of)
                    return;
                new LookFile { Of = of, Body = done.Body, Shape = done.Shape, Colours = done.Colours, Paints = done.Paints, Pictures = [.. done.Pictures] }.Write(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Says?.Invoke($"a look could not be kept ({e.GetType().Name})");
            }
        });
    }

    /// <summary> How long the other one of a picture waits for somebody whose look is still on its way, in milliseconds. </summary>
    private const long Waits = 1500;

    /// <summary> Somebody was asked for a moment ago, and their look is not there yet. </summary>
    public bool Comes(string name)
    {
        lock (gate)
            return looks.TryGetValue(name, out var look) && !look.Ready && Environment.TickCount64 - look.FirstAt < Waits;
    }

    /// <summary> Lets go of whom nobody asks for, or who is gone. On the game's thread. </summary>
    public void Tidy()
    {
        var now = Environment.TickCount64;
        lock (gate)
        {
            foreach (var (name, look) in looks.ToArray())
            {
                // Who is shown from the disk is not seen at all: for them only the asking counts.
                if (now - look.AskedAt < Kept && (look.FromFile || now - look.SeenAt < Kept))
                    continue;
                look.Dispose();
                looks.Remove(name);
            }
        }
    }

    /// <summary> Looks at somebody who is drawn. "shown" is what the skin reader gathered of them last: their models, and how those are reshaped. </summary>
    public void See(string name, GameObject* actor, (SurfaceJob Job, string? Table)? shown)
    {
        lock (gate)
        {
            var now = Environment.TickCount64;
            if (!looks.TryGetValue(name, out var look) || now - look.AskedAt > Asked || look.Ready && !look.FromFile && now - look.LookedAt < Every || actor == null || shown is not { } seen)
                return;

            var draw = actor->DrawObject;
            if (draw == null || draw->GetObjectType() != ObjectType.CharacterBase || ((CharacterBase*)draw)->GetModelType() != CharacterBase.ModelType.Human)
                return;

            (look.SeenAt, look.LookedAt) = (now, now);
            if (!ReferenceEquals(look.Job, seen.Job))
            {
                var same = look.Job is { } before && before.Kind == seen.Job.Kind && before.Models.SequenceEqual(seen.Job.Models);
                look.Job = seen.Job;
                look.Known.Clear();
                Shape(look, seen.Job, seen.Table, name, same);
            }

            // What was kept has no models to be painted by.
            if ((look.Next?.Shape ?? (look.FromFile ? null : look.Shape)) is { } shape)
                Paint(look, shape, (Human*)draw);
        }
    }

    /// <summary> Makes the shape of what they show now, aside; the old one stays until it is there. "same": these are the models of before, and only files that changed since
    /// are a reason to. </summary>
    private void Shape(Look look, SurfaceJob job, string? table, string name, bool same)
    {
        var serial = ++look.Serial;
        Task.Run(() =>
        {
            try
            {
                var hash = new HashCode();
                hash.Add((table, StampOf(table ?? GameTable)));
                foreach (var model in job.Models)
                    hash.Add((model, StampOf(model.Path)));
                var files = (uint)hash.ToHashCode() | 1UL << 32;
                lock (gate)
                {
                    if (serial != look.Serial || same && files == look.Made)
                        return;
                }

                // A table of a mod that cannot be read leaves the game's own.
                var shape = BodyShape.Make(job, (table != null ? TableFrom(table) : null) ?? TableFrom(GameTable), Read);
                var on = shape != null ? painter.Upload(shape) : null;
                lock (gate)
                {
                    if (serial != look.Serial || on == null)
                    {
                        on?.Dispose();
                        return;
                    }

                    look.Next?.On.Dispose();
                    (look.Next, look.Made) = ((shape!, on), files);
                }
            }
            catch (ObjectDisposedException)
            {
                // Entwine closed meanwhile.
            }
            catch (Exception e)
            {
                Says?.Invoke($"{name}'s shape could not be made ({e.GetType().Name}): bones are shown");
            }
        });
    }

    /// <summary> The game's own table of how a model for one kind of body is reshaped for another. </summary>
    private const string GameTable = "chara/xls/boneDeformer/human.pbd";

    private RaceDeform? TableFrom(string path)
    {
        var stamp = StampOf(path);
        lock (tables)
        {
            if (tables.TryGetValue(path, out var known) && known.Stamp == stamp)
                return known.Table;
        }

        // One that could not be read is tried again the next time.
        if (RaceDeform.Parse(Read(path), out _) is not { } made)
            return null;
        lock (tables)
            tables[path] = (stamp, made);
        return made;
    }

    /// <summary> When a file was written last; 0 for one of the game's own, and for one that does not say. </summary>
    private static long StampOf(string path)
    {
        try
        {
            return Path.IsPathRooted(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return 0;
        }
    }

    private static byte[]? Read(string path)
    {
        try
        {
            return Path.IsPathRooted(path) ? File.Exists(path) ? File.ReadAllBytes(path) : null : Plugin.Data?.GetFile(path)?.Data;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary> Has a material file read, aside, unless it was read as it is now. </summary>
    private Task<MaterialFile?> Reading(string path)
    {
        var stamp = StampOf(path);
        if (!materials.TryGetValue(path, out var known) || known.Stamp != stamp)
            materials[path] = known = (stamp, Task.Run(() => MaterialFile.Read(Read(path))));
        return known.File;
    }

    /// <summary> What a material file says; null for one that is not read yet, or cannot be. </summary>
    private MaterialFile? FileOf(string path) => materials.TryGetValue(path, out var known) && known.File.IsCompletedSuccessfully ? known.File.Result : null;

    /// <summary> Takes the colours and textures they have now, when something of that is another than before. </summary>
    private void Paint(Look look, BodyShape shape, Human* body)
    {
        var colours = ColoursOf(body);
        var hash = new HashCode();
        hash.Add(colours);
        foreach (var part in shape.Parts)
        {
            // A model that is not the one the shape was made of is on its way out: what it had stays until the new shape is there.
            var worn = Surface(body, part, look);
            var material = worn.Material;
            var table = worn.Table;
            if (worn.Another)
                return;
            hash.Add((nint)material);
            if (material == null)
                continue;
            hash.Add((nint)ViewOf(table));
            for (var i = 0; i < material->TextureCount; i++)
                hash.Add((nint)ViewOf(material, i));
        }

        var painted = (uint)hash.ToHashCode() | 1UL << 32;
        if (painted == look.Painted && look.Next == null)
            return;

        // First all the files, each read aside: nobody is shown half painted.
        var all = true;
        foreach (var part in shape.Parts)
        {
            // One that is not there at all, as a mod can have it, is left out.
            var worn = Surface(body, part, look);
            if (worn.Another)
                return;
            if (worn.Material == null)
                continue;
            all &= Reading(PathOf(worn.Material)).IsCompleted;
        }

        if (!all)
            return;

        var paints = new SurfacePaint?[shape.Parts.Length];
        for (var p = 0; p < paints.Length; p++)
        {
            var worn = Surface(body, shape.Parts[p], look);
            var material = worn.Material;
            var table = worn.Table;
            if (material == null || FileOf(PathOf(material)) is not { } file)
                continue;

            var paint = new SurfacePaint
            {
                Kind = file.Kind(shape.Parts[p].Name.Contains("_fac", StringComparison.Ordinal)), Tint = file.Tint, Shaded = file.Shaded, TableRows = table != null ? (int)table->ActualHeight : 0,
            };
            paint.Hold(0, (nint)ViewOf(material, file.Normal));
            paint.Hold(1, (nint)ViewOf(material, file.Mask));
            paint.Hold(2, (nint)ViewOf(material, file.Index));
            paint.Hold(3, (nint)ViewOf(material, file.Diffuse));
            paint.Hold(4, (nint)ViewOf(table));
            paints[p] = paint;
        }

        if (look.Painted == 0)
        {
            var charted = ColourChart.Of(new ReadOnlySpan<byte>(&body->Customize, 26), chart ??= Read(ColourChart.File) ?? []);
            Says?.Invoke($"somebody is shown as themselves: {shape.Order.Length / 3} triangles in {shape.Parts.Length} parts, {paints.Count(one => one != null)} painted; "
                + $"skin {colours.Skin:F2} (by the chart {charted.Skin:F2}), hair {colours.Hair:F2} ({charted.Hair:F2})");
        }


        look.Strip();
        if (look.Next is { } next)
        {
            look.On?.Dispose();
            (look.Shape, look.On, look.Next, look.FromFile) = (next.Shape, next.On, null, false);
        }

        (look.Paints, look.Colours, look.Painted, look.PaintedAt) = (paints, colours, painted, Environment.TickCount64);
        look.Keep = Folder != null;
    }

    private ref struct Worn
    {
        public MaterialResourceHandle* Material;
        public FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Texture* Table;

        /// <summary> Another model is there by now than the one the shape was made of. </summary>
        public bool Another;
    }

    /// <summary> The material of a part and its table of colours, as it is worn; null where another model is there by now, or it is not loaded. </summary>
    private static Worn Surface(Human* body, in BodyPart part, Look look)
    {
        var models = body->ModelsSpan;
        if ((uint)part.Slot >= (uint)models.Length || models[part.Slot].Value is var model && (model == null || model->ModelResourceHandle == null))
            return new Worn { Another = true };

        var file = (nint)model->ModelResourceHandle;
        if (look.Known.GetValueOrDefault(part.Slot) != file)
        {
            var path = SurfaceWork.FilePath(((ResourceHandle*)file)->FileName.AsSpan());
            var (slot, known) = (part.Slot, false);
            foreach (var seen in look.Job!.Models)
                known |= seen.Slot == slot && seen.Path == path;
            if (!known)
                return new Worn { Another = true };
            look.Known[slot] = file;
        }

        var material = model->Materials != null && (uint)part.Material < (uint)model->MaterialCount ? model->Materials[part.Material] : null;
        if (material == null || material->MaterialResourceHandle == null)
            return default;

        var tables = body->ColorTableTextures;
        return new Worn
        {
            Material = material->MaterialResourceHandle,
            Table = tables != null && part.Material < CharacterBase.MaterialsPerSlot ? tables[part.Slot * CharacterBase.MaterialsPerSlot + part.Material] : null,
        };
    }

    private static string PathOf(MaterialResourceHandle* material) => SurfaceWork.FilePath(((ResourceHandle*)material)->FileName.AsSpan());

    private static void* ViewOf(FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Texture* texture) => texture != null ? texture->D3D11ShaderResourceView : null;

    private static void* ViewOf(MaterialResourceHandle* material, int texture)
        => texture >= 0 && texture < material->TextureCount && material->Textures != null && material->Textures[texture].TextureResourceHandle is var handle && handle != null ? ViewOf(handle->Texture) : null;

    /// <summary> The colours they chose: as the game has them for drawing, with what Glamourer makes of them, or else out of the game's chart by what they picked. </summary>
    private BodyColours ColoursOf(Human* body)
    {
        var picked = new ReadOnlySpan<byte>(&body->Customize, 26);
        var numbers = body->CustomizeParameterCBuffer;
        var from = numbers != null && numbers->ByteSize >= 7 * sizeof(Vector4) ? numbers->TryGetSourcePointer() : null;
        if (from == null)
            return ColourChart.Of(picked, chart ??= Read(ColourChart.File) ?? []);

        var rows = new ReadOnlySpan<Vector4>(from, 7);
        static Vector3 Colour(Vector4 row) => Vector3.Clamp(new Vector3(row.X, row.Y, row.Z), Vector3.Zero, Vector3.One);
        var hair = Colour(rows[2]);
        return new BodyColours(Colour(rows[0]), hair, ColourChart.Streaked(picked) ? Colour(rows[3]) : hair, Colour(rows[4]));
    }

    private byte[]? chart;

    public void Dispose()
    {
        lock (gate)
        {
            StopKeeping();
            foreach (var look in looks.Values)
                look.Dispose();
            looks.Clear();
        }
    }
}
