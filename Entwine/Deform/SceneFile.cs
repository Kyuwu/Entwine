using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Entwine.Deform;

/// <summary> Saves a few seconds of the scene to a folder on this computer: every bone of each body before and after this plugin's work, and which models the bodies show, so that how something looks can be drawn again outside the game. </summary>
internal sealed class SceneRecorder
{
    /// <summary> The first bytes of the file of poses, and the version of its layout. </summary>
    public const int Magic = 0x43534E45, Version = 1;

    /// <summary> How long is saved, in seconds, how far apart the saved frames are, and how long after the asking it starts, so there is time to set the scene up again. </summary>
    private const float Seconds = 4f, Apart = 1f / 30f, Wait = 5f;

    private const int MostBodies = 4, MostFrames = 150, Floats = 10;

    private const string GameTable = "chara/xls/boneDeformer/human.pbd";

    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true, WriteIndented = true };

    private sealed class Body
    {
        public Member Member = null!;
        public int[] Bones = [];
        public float[] Root = new float[Floats];
        public float[] Before = [];
        public bool Present;
        public JsonArray Skeletons = new();
    }

    private readonly List<Body> bodies = new();
    private MemoryStream? poses;
    private BinaryWriter? writer;
    private volatile string? asked;
    private string folder = string.Empty;
    private float since, length, wait;
    private int frames;
    private bool recording, taken;

    /// <summary> A scene is being saved. </summary>
    public volatile bool Busy;

    /// <summary> What came of the last one, in plain words. </summary>
    public volatile string Status = string.Empty;

    /// <summary> Reads one of the game's own files, and writes a line to the log: both set by the host. </summary>
    public Func<string, byte[]?>? GameFile { get; set; }
    public Action<string>? Note { get; set; }

    /// <summary> As the recording starts, with its folder; and as it ends. </summary>
    public Action<string>? Began { get; set; }
    public Action? Ended { get; set; }

    /// <summary> Asks for the scene to be saved into a folder, from the next frame on. </summary>
    public void Start(string into)
    {
        if (Busy || into.Length == 0)
            return;

        Busy = true;
        wait = Wait;
        Status = $"Starts in {Wait:F0} seconds...";
        asked = into;
    }

    /// <summary> Each frame before the engine's step: takes every bone as the game has it. </summary>
    public void Before(IReadOnlyList<Member> members, float dt)
    {
        if (!Busy)
            return;

        try
        {
            if (asked is { } into)
            {
                wait -= dt;
                if (wait > 0f)
                {
                    Status = $"Starts in {MathF.Ceiling(wait):F0} seconds...";
                    return;
                }

                asked = null;
                Status = "Saving four seconds...";
                if (!Begin(members, into))
                    return;

                Began?.Invoke(into);
            }

            if (!recording)
                return;

            since += dt;
            length += dt;
            taken = false;
            if (frames > 0 && since < Apart)
                return;

            foreach (var body in bodies)
            {
                body.Present = body.Member.Editor is { Ready: true } editor && Same(editor, body.Bones);
                if (body.Present)
                    Read(body.Member.Editor!, body.Bones, body.Before, body.Root);
            }

            taken = true;
        }
        catch (Exception e)
        {
            Fail($"{e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary> Each frame after the engine's step and before anything else moves a bone: takes every bone as this plugin leaves it, and writes the files when it has enough. </summary>
    public void After(Func<Member, (SurfaceJob Job, string? Table)?> shown, Func<JsonObject> engine)
    {
        if (!recording || !taken || writer == null)
            return;

        try
        {
            taken = false;
            writer.Write(since);
            foreach (var body in bodies)
            {
                var present = body.Present && body.Member.Editor is { Ready: true } editor && Same(editor, body.Bones);
                writer.Write(present);
                if (!present)
                    continue;

                Write(body.Root);
                Write(body.Before);
                Read(body.Member.Editor!, body.Bones, body.Before, null);
                Write(body.Before);
            }

            frames++;
            since = 0f;
            if (frames >= MostFrames || length >= Seconds)
                Finish(shown, engine());
        }
        catch (Exception e)
        {
            Fail($"{e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary> The scene went away before enough was saved. </summary>
    public void Stopped()
    {
        if (Busy && (recording || asked != null))
            Fail("the scene went away");
    }

    private bool Begin(IReadOnlyList<Member> members, string into)
    {
        bodies.Clear();
        foreach (var member in members)
        {
            if (member.Editor is not { Ready: true } editor || editor.Partials == 0 || bodies.Count >= MostBodies)
                continue;

            var body = new Body { Member = member, Bones = new int[editor.Partials] };
            var all = 0;
            for (var p = 0; p < body.Bones.Length; p++)
            {
                var count = body.Bones[p] = editor.BonesIn(p);
                all += count;
                var (onParent, onBone) = editor.HangsOn(p);
                var names = new JsonArray();
                var parents = new JsonArray();
                var rest = new JsonArray();
                for (var i = 0; i < count; i++)
                {
                    var bone = new BoneRef(p, i);
                    names.Add(editor.NameOf(bone, out var parent));
                    parents.Add(parent);
                    if (!editor.TryGetRestLocal(bone, out var local))
                        local = new Xform(Vector3.Zero, Quaternion.Identity, Vector3.One);
                    foreach (var value in Values(local))
                        rest.Add(value);
                }

                body.Skeletons.Add(new JsonObject { ["hangsOn"] = onParent, ["hangsBy"] = onBone, ["bones"] = names, ["parents"] = parents, ["rest"] = rest });
            }

            body.Before = new float[all * Floats];
            bodies.Add(body);
        }

        if (bodies.Count == 0)
        {
            Fail("no body is in the scene");
            return false;
        }

        folder = into;
        poses = new MemoryStream();
        writer = new BinaryWriter(poses);
        writer.Write(Magic);
        writer.Write(Version);
        writer.Write(bodies.Count);
        foreach (var body in bodies)
        {
            writer.Write(body.Bones.Length);
            foreach (var count in body.Bones)
                writer.Write(count);
        }

        (since, length, frames, recording, taken) = (0f, 0f, 0, true, false);
        return true;
    }

    private static bool Same(PoseEditor editor, int[] bones)
    {
        if (editor.Partials != bones.Length)
            return false;

        for (var p = 0; p < bones.Length; p++)
        {
            if (editor.BonesIn(p) != bones[p])
                return false;
        }

        return true;
    }

    private static float[] Values(in Xform x) => [x.Pos.X, x.Pos.Y, x.Pos.Z, x.Rot.X, x.Rot.Y, x.Rot.Z, x.Rot.W, x.Scale.X, x.Scale.Y, x.Scale.Z];

    private static void Read(PoseEditor editor, int[] bones, float[] into, float[]? root)
    {
        if (root != null)
            Values(new Xform(editor.RootPosition, editor.RootRotation, editor.RootScale)).CopyTo(root, 0);

        var at = 0;
        for (var p = 0; p < bones.Length; p++)
        {
            for (var i = 0; i < bones[p]; i++, at += Floats)
            {
                if (!editor.TryGet(new BoneRef(p, i), out var now))
                    now = new Xform(Vector3.Zero, Quaternion.Identity, Vector3.One);
                Values(now).CopyTo(into, at);
            }
        }
    }

    private void Write(float[] values)
    {
        foreach (var value in values)
            writer!.Write(value);
    }

    private void Fail(string why)
    {
        (recording, taken, asked) = (false, false, null);
        (poses, writer) = (null, null);
        bodies.Clear();
        Status = $"Not saved: {why}.";
        Busy = false;
        Note?.Invoke($"tools: the scene was not saved: {why}");
    }

    private void Finish(Func<Member, (SurfaceJob Job, string? Table)?> shown, JsonObject engine)
    {
        recording = false;

        Ended?.Invoke();
        writer!.Flush();
        var bytes = poses!.ToArray();
        (poses, writer) = (null, null);

        var files = new List<(string Path, string Name)>();
        var members = new JsonArray();
        foreach (var body in bodies)
        {
            var member = body.Member;
            var models = new JsonArray();
            string? table = null;
            var kind = 0;
            if (shown(member) is { } seen)
            {
                (kind, table) = (seen.Job.Kind, seen.Table);
                foreach (var model in seen.Job.Models)
                {
                    string? copy = null;
                    if (!Path.IsPathRooted(model.Path))
                        files.Add((model.Path, copy = $"models/{files.Count}.mdl"));
                    models.Add(new JsonObject { ["path"] = model.Path, ["gamePath"] = model.GamePath, ["attributes"] = model.Attributes, ["copy"] = copy });
                }
            }

            var sockets = new JsonArray();
            foreach (var socket in member.Sockets)
                sockets.Add(new JsonObject { ["name"] = socket.Setup.Name, ["template"] = socket.Setup.Template, ["weight"] = socket.Weight, ["depth"] = socket.Enter.Depth, ["mouth"] = socket.Enter.Mouth, ["bulge"] = socket.Enter.Bulge });

            members.Add(new JsonObject
            {
                ["label"] = member.Label, ["local"] = member.IsLocal, ["kin"] = member.Kin.ToString(), ["noAdult"] = member.NoAdult, ["kind"] = kind,
                ["table"] = table, ["models"] = models, ["sockets"] = sockets, ["skeletons"] = body.Skeletons,
                ["setup"] = JsonSerializer.SerializeToNode(member.Setup, Options),
            });
        }

        bodies.Clear();
        var scene = new JsonObject { ["version"] = Version, ["frames"] = frames, ["seconds"] = length, ["engine"] = engine, ["members"] = members };
        var (into, count) = (folder, frames);
        Task.Run(() =>
        {
            try
            {
                Directory.CreateDirectory(Path.Combine(into, "models"));
                File.WriteAllBytes(Path.Combine(into, "poses.bin"), bytes);
                foreach (var (path, name) in files)
                {
                    if (GameFile?.Invoke(path) is { } data)
                        File.WriteAllBytes(Path.Combine(into, name), data);
                }

                if (GameFile?.Invoke(GameTable) is { } deform)
                    File.WriteAllBytes(Path.Combine(into, "human.pbd"), deform);
                File.WriteAllText(Path.Combine(into, "scene.json"), scene.ToJsonString(Options));
                Status = $"Saved to {into}";
                Note?.Invoke($"tools: scene saved, {count} frames of {members.Count} bodies, to {into}");
            }
            catch (Exception e)
            {
                Status = $"Not saved: {e.Message}";
                Note?.Invoke($"tools: the scene was not saved ({e.GetType().Name}: {e.Message})");
            }
            finally
            {
                Busy = false;
            }
        });
    }
}
