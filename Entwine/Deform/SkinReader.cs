using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.FFXIV.Client.Graphics.Scene;
using FFXIVClientStructs.FFXIV.Client.System.Resource.Handle;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Entwine.Deform;

/// <summary> Finds out where the skin of the characters in the scene really is, from the models each of them shows. </summary>
internal sealed unsafe class SkinReader
{
    /// <summary> The game's own table of how a model for one kind of body is reshaped for another. </summary>
    private const string DeformTable = "chara/xls/boneDeformer/human.pbd";

    private const string PenumbraPaths = "Penumbra.GetGameObjectResourcePaths.V5";
    private const string PenumbraResolve = "Penumbra.ResolveGameObjectPath";

    private sealed class Watch
    {
        /// <summary> What the character looked like at the last look, and what it looked like when it was last measured. </summary>
        public ulong Seen, Measured;

        /// <summary> A measure is being made. </summary>
        public volatile bool Busy;

        /// <summary> Which measure counts: one that was overtaken does not hand its answer in. </summary>
        public int Serial;

        /// <summary> What was last written to the log about it: the same again is not written again. </summary>
        public string Said = string.Empty;

    }

    private readonly record struct Ready(Member Member, Watch Watch, SurfaceJob Job, string Who, int ObjectIndex);

    private readonly Dictionary<Member, Watch> watches = new();
    private readonly HashSet<Member> here = new();
    private readonly List<Ready> ready = new();
    private readonly List<Member> gone = new();
    private readonly SkinFiles files = new();

    /// <summary> So many bodies are read at a time. In a town a dozen pairs come into sight at once, and each takes some fifty megabytes for a moment, which the game stops to clear up. </summary>
    private readonly SemaphoreSlim few = new(2);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Member, (SurfaceJob Job, string? Table)> shown = new();

    /// <summary> The bodies whose whole skin is gathered as well (set by the deformer). </summary>
    public readonly HashSet<Member> WholeSkinFor = new();

    /// <summary> Before a look at the scene. </summary>
    public void Begin()
    {
        here.Clear();
        ready.Clear();
    }

    /// <summary> A look at one character of the scene: cheap, and it only goes on to gather things when the character shows something else than at the last measure and has done so for two looks in a row, so that a body that is still loading its clothes is not measured piece by piece. </summary>
    public void Look(Member member, string who, GameObject* actor)
    {
        if (actor == null)
            return;

        var draw = actor->DrawObject;
        if (draw == null || draw->GetObjectType() != ObjectType.CharacterBase)
            return;

        var body = (CharacterBase*)draw;
        var hash = new HashCode();
        var places = 0;
        foreach (var spot in member.Spots)
        {
            // One that is only there while a pair's own hand is on them was read with the rest, and does not have the body read again (Member.PlacesToRead).
            if (Member.IsTold(spot.Setup) || SurfaceRules.For(spot.Setup.Template).Kind == SurfaceRules.Kind.None && spot.Setup.Template != PartTemplates.Shaft)
                continue;

            hash.Add(spot.SurfaceKey);
            places++;
        }

        var penis = false;
        foreach (var plug in member.Plugs)
            penis |= plug.Setup.Enabled && plug.Setup.Template == PartTemplates.Plug;
        if (penis)
        {
            hash.Add(PartTemplates.Plug);
            places++;
        }

        var openings = 0;
        foreach (var socket in member.Sockets)
        {
            if (!socket.Setup.Enabled || !SurfaceRules.HasEdge(socket.Setup.Template))
                continue;

            hash.Add(socket.Setup.Template);
            openings++;
        }

        here.Add(member);
        if (!watches.TryGetValue(member, out var watch))
            watches[member] = watch = new Watch();

        // Somebody who shares few places, and none that is measured, is still hugged and kissed: the whole skin is read for that.
        var whole = WholeSkinFor.Contains(member);
        if (places + openings == 0 && !whole)
        {
            if (watch.Measured != 0)
            {
                (watch.Seen, watch.Measured) = (0, 0);
                watch.Serial++;
                member.Surface = null;
            }

            return;
        }

        var kind = body->GetModelType() == CharacterBase.ModelType.Human ? ((Human*)body)->RaceSexId : (ushort)0;
        hash.Add(whole);
        hash.Add(member.OthersToRead);
        hash.Add((nint)body);
        hash.Add((nint)body->Skeleton);
        hash.Add(kind);
        var models = body->ModelsSpan;
        for (var slot = 0; slot < models.Length; slot++)
        {
            var model = models[slot].Value;
            if (model == null || model->ModelResourceHandle == null)
                continue;

            hash.Add(slot);
            hash.Add((nint)model->ModelResourceHandle);
            hash.Add(model->EnabledAttributeIndexMask);
        }

        var looks = ((ulong)(uint)hash.ToHashCode() << 1) | 1UL;
        if (looks == watch.Measured)
            return;

        if (looks != watch.Seen)
        {
            watch.Seen = looks;
            return;
        }

        if (watch.Busy)
            return;

        var job = new SurfaceJob { Kind = kind, Bind = ReadBind(body->Skeleton), PenisPlug = penis, WholeSkin = whole };
        for (var slot = 0; slot < models.Length; slot++)
        {
            var model = models[slot].Value;
            if (model == null || model->ModelResourceHandle == null)
                continue;

            var path = SurfaceWork.FilePath(((ResourceHandle*)model->ModelResourceHandle)->FileName.AsSpan());
            if (path.Length > 0)
                job.Models.Add(new SurfaceJob.ModelSeen(path, string.Empty, model->EnabledAttributeIndexMask) { Slot = slot });
        }

        foreach (var setup in member.PlacesToRead())
        {
            if (SurfaceRules.For(setup.Template).Kind == SurfaceRules.Kind.None && setup.Template != PartTemplates.Shaft)
                continue;

            job.Spots.Add(new SpotSetup
            {
                Name = setup.Name, Template = setup.Template, Bone = setup.Bone, Toward = setup.Toward, Along = setup.Along,
                Out = setup.Out, Depth = setup.Depth, Shift = setup.Shift, Offset = setup.Offset,
            });
        }

        foreach (var socket in member.Sockets)
        {
            if (socket.Setup.Enabled && SurfaceRules.HasEdge(socket.Setup.Template) && !job.Openings.Contains(socket.Setup.Template))
                job.Openings.Add(socket.Setup.Template);
        }

        watch.Measured = looks;
        ready.Add(new Ready(member, watch, job, who, actor->ObjectIndex));
    }

    /// <summary> What a character showed when it was last set to be measured: its models, and the reshaping table of a mod if its collection has one. Null where it was never measured. </summary>
    public (SurfaceJob Job, string? Table)? Shown(Member member) => shown.TryGetValue(member, out var last) ? last : null;

    /// <summary> After a look at the scene, with the scene no longer held: asks Penumbra which of the game's files each gathered file stands in for (another plugin is never asked while the scene is held), and sets the measuring off on a thread of its own. </summary>
    public void Launch()
    {
        gone.Clear();
        foreach (var member in watches.Keys)
        {
            if (!here.Contains(member))
                gone.Add(member);
        }

        foreach (var member in gone)
        {
            watches[member].Serial++;
            watches.Remove(member);
            shown.TryRemove(member, out _);
            member.Surface = null;
        }

        foreach (var item in ready)
        {
            var (member, watch, job, who, index) = item;
            var asked = GamePaths(index, out var penumbra);
            if (asked != null)
            {
                for (var i = 0; i < job.Models.Count; i++)
                {
                    if (asked.TryGetValue(Key(job.Models[i].Path), out var game))
                        job.Models[i] = job.Models[i] with { GamePath = game };
                }
            }

            var table = TableFor(index);
            shown[member] = (job, table);

            watch.Busy = true;
            var serial = ++watch.Serial;
            few.WaitAsync().ContinueWith(_ =>
            {
                try
                {
                    Measure(member, watch, job, who, serial, penumbra, table);
                }
                finally
                {
                    few.Release();
                }
            }, TaskScheduler.Default);
        }

        ready.Clear();
    }

    private void Measure(Member member, Watch watch, SurfaceJob job, string who, int serial, string penumbra, string? tablePath)
    {
        var said = new List<string>();
        BodySurface? surface = null;
        var clock = Stopwatch.StartNew();
        try
        {
            if (penumbra.Length > 0)
                said.Add(penumbra);

            var table = files.Table(tablePath ?? DeformTable, out var why);
            if (table == null && tablePath != null)
            {
                said.Add($"{SurfaceWork.NameOf(tablePath)} of a mod, which says how a model is reshaped for another kind of body, could not be read ({why}): going by the game's own");
                table = files.Table(DeformTable, out why);
            }
            else if (tablePath != null)
            {
                said.Add($"how a model is reshaped for another kind of body: as a mod's own {SurfaceWork.NameOf(tablePath)} has it");
            }

            if (table == null)
                said.Add($"how the game reshapes a model for another kind of body could not be read ({why})");

            surface = SurfaceWork.Run(job, files.Model, table, said);
        }
        catch (Exception e)
        {
            surface = null;
            said.Add($"measuring failed ({e.GetType().Name}: {e.Message}): every place stays where the guess has it");
        }

        try
        {
            if (Volatile.Read(ref watch.Serial) == serial)
                member.Surface = surface;

            var text = string.Join("\n", said);
            if (text.Length > 0 && text != watch.Said)
            {
                watch.Said = text;
                foreach (var line in said)
                    FileLog.Write($"skin: {who}: {line}");
                FileLog.Write($"skin: {who}: done in {clock.ElapsedMilliseconds} ms, off the game's own thread");
            }
        }
        finally
        {
            watch.Busy = false;
        }
    }

    private static string Key(string path) => path.Replace('\\', '/').ToLowerInvariant();

    /// <summary> For every file a character has loaded, the game's own path it stands in for, as Penumbra tells it. </summary>
    private static Dictionary<string, string>? GamePaths(int objectIndex, out string said)
    {
        said = string.Empty;
        try
        {
            var gate = Plugin.PluginInterface.GetIpcSubscriber<ushort[], Dictionary<string, HashSet<string>>?[]>(PenumbraPaths);
            var answer = gate.InvokeFunc([(ushort)objectIndex]);
            if (answer is not { Length: > 0 } || answer[0] is not { } paths)
            {
                said = "Penumbra knows no files for this character: going by the files' own names";
                return null;
            }

            var found = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (actual, games) in paths)
            {
                foreach (var game in games)
                {
                    if (!game.EndsWith(".mdl", StringComparison.OrdinalIgnoreCase) && !game.EndsWith(".pbd", StringComparison.OrdinalIgnoreCase))
                        continue;

                    found[Key(actual)] = game;
                    break;
                }
            }

            return found;
        }
        catch (Exception e)
        {
            said = $"Penumbra did not say which of the game's files each file stands in for ({e.GetType().Name}): going by the files' own names";
            return null;
        }
    }

    /// <summary> The file this character's collection has in the place of the game's reshaping table, or null for the game's own. </summary>
    private static string? TableFor(int objectIndex)
    {
        try
        {
            var path = Plugin.PluginInterface.GetIpcSubscriber<string, int, string>(PenumbraResolve).InvokeFunc(DeformTable, objectIndex);
            return !string.IsNullOrEmpty(path) && Path.IsPathRooted(path) ? path : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary> A body's skeleton at rest: every bone where the skeleton's own file has it, in the body's own space. </summary>
    private static BindPose? ReadBind(Skeleton* skeleton)
    {
        if (skeleton == null || skeleton->PartialSkeletons == null || skeleton->PartialSkeletonCount == 0)
            return null;

        var bind = new BindPose();
        var at = new List<(Vector3 Pos, Quaternion Rot, Vector3 Scale)>();
        var count = Math.Min((int)skeleton->PartialSkeletonCount, 32);
        for (var p = 0; p < count; p++)
        {
            var pose = skeleton->PartialSkeletons[p].GetHavokPose(0);
            if (pose == null || pose->Skeleton == null)
            {
                if (p == 0)
                    return null;
                continue;
            }

            var rig = pose->Skeleton;
            var (bones, parents, rest) = (rig->Bones, rig->ParentIndices, rig->ReferencePose);
            if (bones.Data == null || parents.Data == null || rest.Data == null)
            {
                if (p == 0)
                    return null;
                continue;
            }

            var first = bind.Count;
            at.Clear();
            var length = Math.Min(bones.Length, Math.Min(parents.Length, rest.Length));
            for (var i = 0; i < length; i++)
            {
                var local = rest.Data[i];
                var pos = new Vector3(local.Translation.X, local.Translation.Y, local.Translation.Z);
                var rot = new Quaternion(local.Rotation.X, local.Rotation.Y, local.Rotation.Z, local.Rotation.W);
                var scale = new Vector3(local.Scale.X, local.Scale.Y, local.Scale.Z);
                var name = bones.Data[i].Name.String ?? string.Empty;
                int parent = parents.Data[i];
                if (parent >= 0 && parent < i)
                {
                    var above = at[parent];
                    pos = above.Pos + Vector3.Transform(pos * above.Scale, above.Rot);
                    rot = Quaternion.Normalize(above.Rot * rot);
                    scale *= above.Scale;
                }
                else if (p > 0 && name.Length > 0 && bind.TryGet(name, out var main))
                {
                    pos = main;
                }

                at.Add((pos, rot, scale));
                bind.Add(name, parent >= 0 && parent < i ? first + parent : -1, pos, rot, scale);
            }
        }

        return bind.Count > 0 ? bind : null;
    }

    /// <summary> Reads and keeps models and reshaping tables, by path. </summary>
    private sealed class SkinFiles
    {
        /// <summary> As many models as are kept, and as many vertices in all (some 25 MB): a few characters' worth. </summary>
        private const int MostModels = 64, MostVertices = 1_000_000;

        private sealed class Kept
        {
            public MdlGeometry? Model;
            public string Why = string.Empty;
            public long Size, Stamp, Used;
        }

        private readonly object gate = new();
        private readonly Dictionary<string, Kept> models = new(StringComparer.Ordinal);
        private readonly Dictionary<string, RaceDeform?> tables = new(StringComparer.Ordinal);
        private long clock;

        public (MdlGeometry? Model, string Why) Model(string path)
        {
            try
            {
                var key = Key(path);
                var disk = Path.IsPathRooted(path);
                long size = 0, stamp = 0;
                if (disk)
                {
                    var info = new FileInfo(path);
                    if (!info.Exists)
                    {
                        lock (gate)
                        {
                            if (models.TryGetValue(key, out var gone) && gone.Model != null)
                            {
                                gone.Used = ++clock;
                                return (gone.Model, gone.Why);
                            }
                        }

                        return (null, SurfaceWork.NotThere);
                    }

                    (size, stamp) = (info.Length, info.LastWriteTimeUtc.Ticks);
                    if (size > 256L * 1024 * 1024)
                        return (null, "the file is too large");
                }

                lock (gate)
                {
                    if (models.TryGetValue(key, out var had) && had.Size == size && had.Stamp == stamp)
                    {
                        had.Used = ++clock;
                        return (had.Model, had.Why);
                    }
                }

                var data = Read(path, disk);
                var why = "the file could not be read";
                var model = data != null ? MdlGeometry.Parse(data, out why) : null;

                if (model != null && !Array.Exists(model.Bones, SurfaceRules.Counts))
                    model = new MdlGeometry { Version = model.Version, Bones = model.Bones, Attributes = model.Attributes };

                lock (gate)
                {
                    models[key] = new Kept { Model = model, Why = why, Size = size, Stamp = stamp, Used = ++clock };
                    Trim();
                }

                return (model, why);
            }
            catch (Exception e)
            {
                return (null, e.GetType().Name);
            }
        }

        public RaceDeform? Table(string path, out string why)
        {
            why = string.Empty;
            try
            {
                var key = Key(path);
                lock (gate)
                {
                    if (tables.TryGetValue(key, out var had) && had != null)
                        return had;
                }

                var data = Read(path, Path.IsPathRooted(path));
                var table = data != null ? RaceDeform.Parse(data, out why) : null;
                if (data == null)
                    why = "the file could not be read";

                lock (gate)
                {
                    if (tables.Count > 16)
                        tables.Clear();
                    tables[key] = table;
                }

                return table;
            }
            catch (Exception e)
            {
                why = e.GetType().Name;
                return null;
            }
        }

        /// <summary> A file on this computer, or one of the game's own. </summary>
        private static byte[]? Read(string path, bool disk)
        {
            if (disk)
                return File.ReadAllBytes(path);

            return Plugin.Data?.GetFile(path)?.Data;
        }

        private void Trim()
        {
            while (true)
            {
                long vertices = 0;
                string? oldest = null;
                var least = long.MaxValue;
                foreach (var (key, kept) in models)
                {
                    vertices += kept.Model?.VertexCount ?? 0;
                    if (kept.Used < least)
                        (least, oldest) = (kept.Used, key);
                }

                if (oldest == null || models.Count <= 1 || (models.Count <= MostModels && vertices <= MostVertices))
                    return;

                models.Remove(oldest);
            }
        }
    }
}
