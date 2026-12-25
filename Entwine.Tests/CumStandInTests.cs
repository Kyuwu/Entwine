using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Entwine.Cum;
using Entwine.Deform;
using FFXIVClientStructs.Havok.Animation.Rig;

namespace Entwine.Tests;

/// <summary> Checks the cum stand-ins without the game: made, drawn, redrawn and removed, their files and their bones.
/// Only the game itself can show that the model is drawn and how it looks. </summary>
internal static class CumStandInTests
{
    /// <summary> The usual see-through step. </summary>
    private static readonly int Step = CumLook.Usual.SeeThroughStep;

    private static readonly byte[] Sklb = CumSkeletonTests.MadeUpSklb(3);
    private static readonly byte[] Template = CumModelTests.MakeTemplate();
    private static readonly Vector3 Cream = new(0.95f, 0.94f, 0.9f), Pink = new(1f, 0.7f, 0.8f), Blue = new(0.4f, 0.6f, 1f), Green = new(0.4f, 1f, 0.5f), Gold = new(1f, 0.85f, 0.2f);

    public static void Run(T t)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"entwine-cum-standins-{Environment.ProcessId}");
        try
        {
            Files(t, Path.Combine(folder, "files"));
            Life(t, Path.Combine(folder, "life"));
            Redraws(t, Path.Combine(folder, "redraws"));
            Limits(t, Path.Combine(folder, "limits"));
            Leaving(t, Path.Combine(folder, "leaving"));
            Penumbra(t, Path.Combine(folder, "penumbra"));
            TestButton(t, Path.Combine(folder, "test"));
            NoAllocation(t, Path.Combine(folder, "alloc"));
            Names(t);
            Offsets(t);
            Placement(t);
            Writer(t);
            Pattern(t);
            Left(t);
        }
        finally
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static byte[]? Game(string path) => path == CumAsset.Skeleton ? Sklb : path == CumMaterial.TemplateMaterial ? Template : null;

    /// <summary> Every rig made here. Which places hold stand-ins is one list for the whole program: what a rig leaves standing, the suites after this one would find there. </summary>
    private static readonly List<Rig> Rigs = new();

    private static void Left(T t)
    {
        foreach (var rig in Rigs)
            rig.StandIns.Dispose();
        t.Check($"stand-ins: unloaded, none of the {Rigs.Count} made here leaves a place marked", !Enumerable.Range(0, 1024).Any(CumStandIns.IsStandIn));
        Rigs.Clear();
    }

    /// <summary> Stand-ins on a made-up game: render passes and ticks one after the other, 16 ms apart. </summary>
    private sealed class Rig
    {
        public readonly FakeStandInWorld World = new();
        public readonly FakePenumbra Penumbra = new();
        public readonly object Gate = new();
        public readonly List<string> Log = new();
        public readonly CumStandIns StandIns;
        public bool On = true, Allowed = true;

        public Rig(string folder)
        {
            World.Gate = Gate;
            World.Penumbra = Penumbra;
            Penumbra.World = World;
            StandIns = new CumStandIns(World, Penumbra, new CumFiles(folder, Game), Gate, Log.Add, filesInline: true);
            Rigs.Add(this);
        }

        public void Frame(params CumStandInPose[] poses)
        {
            World.Clock += 16;
            lock (Gate)
            {
                foreach (var pose in poses)
                    StandIns.Show(pose);
                StandIns.Render();
            }

            StandIns.Tick(On, Allowed);
        }

        public void For(int milliseconds, params CumStandInPose[] poses)
        {
            for (var t = 0; t < milliseconds; t += 16)
                Frame(poses);
        }

        public int Out => StandIns.All.ToArray().Count(s => s != null);

        public StandIn[] Ready => StandIns.All.ToArray().Where(s => s is { Stage: StandInStage.Ready }).Select(s => s!).ToArray();

        public bool Said(string start) => Log.Any(line => line.StartsWith(start, StringComparison.Ordinal));

        public CumStandInPose Pose(Vector3 colour, int drops = 5)
        {
            var pose = new CumStandInPose { Look = StandIns.Look(colour, Step), Used = drops };
            for (var i = 0; i < drops; i++)
                pose.Bones[i] = new CumBonePose { At = World.PlayerAt + new Vector3(0.05f * i, 1f, 0.5f), Turn = Quaternion.Identity, Size = Vector3.One };
            return pose;
        }
    }

    // ---- the files ----

    private static void Files(T t, string folder)
    {
        var files = new CumFiles(folder, Game);
        var first = files.Prepare(Cream, Step);
        t.Check($"cum files: a look's files are written ({first.Problem})", first.Ready && first.Written == 6);
        t.Check("cum files: Penumbra gets the host's model, skeleton, material and our three textures",
            first.Files.Keys.OrderBy(k => k).SequenceEqual(new[] { CumAsset.Model, CumAsset.Skeleton, CumAsset.Material, CumAsset.NormalTexture, CumAsset.MaskTexture, CumAsset.IdTexture }.OrderBy(k => k))
            && first.Files.Values.All(File.Exists) && first.Files.Values.All(f => Path.GetDirectoryName(f) == folder));
        t.Check("cum files: the model file ends with the name the drawn model is checked by", first.Files[CumAsset.Model].EndsWith(CumFiles.ModelName, StringComparison.Ordinal));

        var model = File.ReadAllBytes(first.Files[CumAsset.Model]);
        t.Check("cum files: the model on disk is the model writer's, byte for byte",
            model.AsSpan().SequenceEqual(CumModelWriter.Write(CumModelWriter.MaterialName(CumAsset.HostModel, CumAsset.HostBody))));
        var skeleton = HavokSkeleton.Read(HkTagfile.Read(SklbFile.Read(File.ReadAllBytes(first.Files[CumAsset.Skeleton])).Havok));
        t.Check($"cum files: the skeleton on disk has the host's bones and the 256 cum bones ({skeleton.Bones.Length})",
            skeleton.Bones.Length == 3 + CumSkeleton.Count && skeleton.IndexOf("j_cum_255") == 3 + 255);
        var material = CumMaterial.Read(File.ReadAllBytes(first.Files[CumAsset.Material]), out var why);
        t.Check($"cum files: the material reads back with our three textures ({why})",
            material != null && material.Textures.Contains(CumAsset.NormalTexture) && material.Textures.Contains(CumAsset.MaskTexture) && material.Textures.Contains(CumAsset.IdTexture));
        var colour = CumMaterial.Linear(CumFiles.Rounded(Cream));
        t.Check("cum files: the material's first row is the look's colour",
            material != null && MathF.Abs(material.Row(0, 0) - colour.X) < 2e-3f && MathF.Abs(material.Row(0, 1) - colour.Y) < 2e-3f && MathF.Abs(material.Row(0, 2) - colour.Z) < 2e-3f);
        var normal = File.ReadAllBytes(first.Files[CumAsset.NormalTexture]);
        t.Check("cum files: the textures are B8G8R8A8 with their own header", normal.Length > CumTex.HeaderSize && BitConverter.ToUInt32(normal, 4) == CumTex.FormatBgra);

        var times = first.Files.Values.Select(File.GetLastWriteTimeUtc).ToArray();
        var again = files.Prepare(Cream, Step);
        t.Check("cum files: asked again, nothing is written (only what is missing is)", again.Ready && again.Written == 0
            && again.Files.Values.Select(File.GetLastWriteTimeUtc).SequenceEqual(times));
        var grey = new Vector3(0.9f);
        var shade = grey + new Vector3(0.005f, -0.004f, 0.003f);
        t.Check("cum files: a colour a shade off is the same look (5 bits a channel)", CumFiles.Key(grey, Step) == CumFiles.Key(shade, Step) && CumFiles.Key(grey, Step) != CumFiles.Key(Cream, Step)
            && files.Prepare(grey, Step).Written == 1 && files.Prepare(shade, Step).Written == 0);
        var pink = files.Prepare(Pink, Step);
        t.Check("cum files: another colour writes only its own material", pink.Ready && pink.Written == 1 && pink.Files[CumAsset.Material] != first.Files[CumAsset.Material]
            && pink.Files[CumAsset.Model] == first.Files[CumAsset.Model]);

        File.Delete(first.Files[CumAsset.Skeleton]);
        File.WriteAllBytes(first.Files[CumAsset.Model], []);
        var mended = files.Prepare(Cream, Step);
        t.Check("cum files: a missing or empty file is written again", mended.Written == 2 && new FileInfo(first.Files[CumAsset.Model]).Length == model.Length);
        t.Check("cum files: no half-written file is left behind", Directory.GetFiles(folder, "*.part").Length == 0);

        var stale = File.ReadAllBytes(first.Files[CumAsset.Model]);
        stale[^1] ^= 0xFF;
        File.WriteAllBytes(first.Files[CumAsset.Model], stale);
        var old = File.ReadAllBytes(first.Files[CumAsset.NormalTexture]);
        File.WriteAllBytes(first.Files[CumAsset.NormalTexture], old[..^4]);
        var renewed = new CumFiles(folder, Game).Prepare(Cream, Step);
        t.Check($"cum files: a file whose bytes differ from what the builders make now is written again ({renewed.Written})", renewed.Written == 2
            && File.ReadAllBytes(first.Files[CumAsset.Model]).AsSpan().SequenceEqual(model) && File.ReadAllBytes(first.Files[CumAsset.NormalTexture]).AsSpan().SequenceEqual(normal));
        t.Check("cum files: one number a colour, the same for colours of one look", CumFiles.Packed(grey, Step) == CumFiles.Packed(shade, Step) && CumFiles.Packed(grey, Step) != CumFiles.Packed(Cream, Step)
            && CumFiles.Packed(Vector3.One, 0) == 0x7FFF && CumFiles.Packed(Vector3.Zero, 0) == 0 && CumFiles.Packed(new Vector3(float.NaN), 0) == 0x7FFF
            && CumFiles.Packed(Cream, Step) != CumFiles.Packed(Cream, Step + 1));

        var noGame = new CumFiles(Path.Combine(folder, "nogame"), _ => null).Prepare(Cream, Step);
        t.Check($"cum files: without the game's skeleton nothing is handed to Penumbra, and it says why ({noGame.Problem})",
            !noGame.Ready && noGame.Files.Count == 0 && noGame.Problem.Contains(CumAsset.Skeleton, StringComparison.Ordinal));
        t.Check("cum files: their folder is per version, in Entwine's own temporary folder",
            CumFiles.DefaultFolder.EndsWith(Path.Combine("Entwine", "cum", $"v{CumFiles.AssetVersion}"), StringComparison.Ordinal));

        if (GameInstall.Data != null)
        {
            var real = new CumFiles(Path.Combine(folder, "game"), GameInstall.Read).Prepare(Cream, Step);
            t.Check($"cum files: from the game's own host skeleton and template material too ({real.Problem})", real.Ready && real.Written == 6);
        }
    }

    // ---- a stand-in's life ----

    private static void Life(T t, string folder)
    {
        var rig = new Rig(folder);
        var pose = rig.Pose(Cream);
        rig.For(100, pose);
        t.Check("stand-ins: a look's files are written and get a Penumbra collection", rig.Said("cum: files ready in ") && rig.Said("cum: look ") && rig.Penumbra.Collections.Count == 1);
        var collection = rig.Penumbra.Collections.Single();
        t.Check("stand-ins: the collection holds the six files", collection.Value.Count == 6 && collection.Value[CumAsset.Model].EndsWith(CumFiles.ModelName, StringComparison.Ordinal));

        rig.For(1500, pose);
        var made = rig.World.Things.Values.SingleOrDefault();
        t.Check("stand-ins: one stand-in is made for the one pose", rig.World.Made == 1 && made != null && rig.Said($"cum: stand-in #{made.Index} made for look "));
        t.Check("stand-ins: it is unlinked from the user's character and has the look's collection alone",
            made != null && rig.Penumbra.Unparented.Contains(made.Index) && rig.Penumbra.Assigned[made.Index] == collection.Key);
        t.Check("stand-ins: it is not targetable and has no name", made is { Targetable: false, Name.Length: 0 });
        t.Check("stand-ins: it is a stand-in to Entwine's own loops over characters", made != null && CumStandIns.IsStandIn(made.Index) && !CumStandIns.IsStandIn(made.Index + 1));
        var ready = rig.Ready.SingleOrDefault();
        t.Check("stand-ins: drawn, its model and all 256 bones checked, it is ready", ready != null && ready.ModelRight && ready.BonesFound == 256
            && rig.Said($"cum: stand-in #{made!.Index} drawn, model ") && rig.Log.Any(l => l.EndsWith("256/256 cum bones", StringComparison.Ordinal)));
        t.Check("stand-ins: ready, it is posed every frame and shown", made is { Visible: true } && ReferenceEquals(made.LastPose, pose) && ready!.Visible && ready.Used == 5);

        var poses = made!.Poses;
        rig.For(4000);
        t.Check("stand-ins: no pose for a while: it is hidden, but kept for the next shot", rig.Out == 1 && !made.Visible && made.Poses > poses);
        rig.For(50_000);
        t.Check("stand-ins: still there most of a minute later, so the next climax makes none anew", rig.Out == 1 && rig.World.Made == 1);
        rig.For(7000);
        t.Check("stand-ins: not wanted for a minute, it is removed", rig.Out == 0 && rig.Said($"cum: stand-in #{made.Index} removed (not wanted for 60 s)"));
        t.Check("stand-ins: removed, its body goes at once and the character is deleted a tick later, with the deformer's gate held",
            rig.World.Things.Count == 0 && made.Hides >= 1 && rig.World.Deleted == 1 && rig.World.DeletedOutsideGate == 0
            && rig.World.Events.IndexOf($"hide #{made.Index}") < rig.World.Events.IndexOf($"delete #{made.Index}"));
        t.Check("stand-ins: deleted, the place is no stand-in any more", !CumStandIns.IsStandIn(made.Index));

        rig.For(31_000);
        t.Check("stand-ins: a look nobody asked for in 30 s goes from Penumbra", rig.Penumbra.Collections.Count == 0 && rig.Penumbra.Deleted.Contains(collection.Key)
            && !rig.StandIns.Looks[0].InUse);

        rig.For(2000, rig.Pose(Cream));
        t.Check("stand-ins: asked again, the look and a stand-in come back from the files already there", rig.Ready.Length == 1 && rig.Log.Count(l => l.StartsWith("cum: files ready", StringComparison.Ordinal)) == 1);
    }

    // ---- redraws ----

    private static void Redraws(T t, string folder)
    {
        var rig = new Rig(folder);
        rig.World.WrongDraws = 1;
        var pose = rig.Pose(Pink);
        rig.For(2000, pose);
        var thing = rig.World.Things.Values.Single();
        t.Check("stand-ins: drawn with the game's own model first, it is given its collection again and redrawn, then ready",
            rig.Said($"cum: stand-in #{thing.Index} has the wrong model") && rig.Penumbra.Redraws.Count == 1 && rig.Ready.Length == 1 && rig.Ready[0].Tries == 1);

        thing.Hidden = true;
        rig.For(800, pose);
        t.Check("stand-ins: redrawn from outside (Penumbra's Redraw All), it is drawn again and ready", rig.Said($"cum: stand-in #{thing.Index} was redrawn from outside")
            && thing.Draws == 2 && rig.Ready.Length == 1 && thing.Visible);

        var broken = new Rig(folder + "-broken");
        broken.World.WrongDraws = 100;
        var wanted = broken.Pose(Blue);
        broken.For(3000, wanted);
        t.Check("stand-ins: a model that never comes is redrawn twice, then removed, and its look waits a minute",
            broken.Penumbra.Redraws.Count == 2 && broken.Out == 0 && broken.Said("cum: stand-in #200 removed (the model did not load after 2 redraws)")
            && broken.StandIns.Looks[wanted.Look].Stage == LookStage.Failed && broken.StandIns.Looks[wanted.Look].Problem.Contains("did not load", StringComparison.Ordinal));
        var made = broken.World.Made;
        broken.For(20_000, wanted);
        t.Check("stand-ins: ...and no stand-in is made for it in that minute", broken.World.Made == made);
        broken.World.WrongDraws = 0;
        broken.For(45_000, wanted);
        t.Check("stand-ins: after the minute it is tried again", broken.Ready.Length == 1);

        // A model slower than the first look at it: waited for, not redrawn (which starts its loading over) and not given up on for a minute.
        var slow = new Rig(folder + "-slow");
        slow.World.ModelFrames = 40;
        var slowPose = slow.Pose(Pink);
        slow.For(1500, slowPose);
        t.Check("stand-ins: a model still loading is waited for, with no redraw", slow.Ready.Length == 1 && slow.Penumbra.Redraws.Count == 0 && slow.Ready[0].Tries == 0);
        var slowThing = slow.World.Things.Values.Single();
        for (var again = 0; again < 4; again++)
        {
            slowThing.Hidden = true;
            slow.For(1500, slowPose);
        }

        t.Check("stand-ins: Redraw All four times over: back within a second and a half each time, on the same stand-in",
            slow.Ready.Length == 1 && slowThing.Visible && slow.World.Made == 1 && slow.Penumbra.Redraws.Count == 0 && slow.StandIns.Looks[slowPose.Look].Stage == LookStage.Ready);
        slowThing.ModelIn = 40;
        slow.For(1500, slowPose);
        t.Check("stand-ins: a ready one whose model went is waited for too", slow.Ready.Length == 1 && slowThing.Visible && slow.World.Made == 1 && slow.Said($"cum: stand-in #{slowThing.Index} is loading its model again"));

        var never = new Rig(folder + "-never");
        never.World.ModelFrames = 100_000;
        never.For(4000, never.Pose(Pink));
        t.Check("stand-ins: no model at all for 3 s: then it is redrawn", never.Penumbra.Redraws.Count == 1 && never.Out == 1);

        var row = new Rig(folder + "-row");
        row.World.WrongRows = 1;
        row.For(2000, row.Pose(Gold));
        var rowThing = row.World.Things.Values.Single();
        t.Check("stand-ins: drawn with another model row, it is hidden, given the host's row and drawn again, with no Penumbra redraw",
            row.Said($"cum: stand-in #{rowThing.Index} has the wrong model (it shows model row") && rowThing.Draws == 2 && rowThing.Hides >= 1
            && row.Penumbra.Redraws.Count == 0 && row.Ready.Length == 1 && row.Ready[0].Tries == 1 && rowThing.ModelChara == (int)CumAsset.HostRow);

        var few = new Rig(folder + "-few");
        few.World.BonesDrawn = 200;
        few.For(3000, few.Pose(Green));
        t.Check("stand-ins: a skeleton without all 256 cum bones is never shown", few.Ready.Length == 0 && few.World.Things.Values.All(x => !x.Visible)
            && few.Log.Any(l => l.Contains("200/256 cum bones", StringComparison.Ordinal)));
    }

    // ---- how many ----

    private static void Limits(T t, string folder)
    {
        var rig = new Rig(folder);
        var poses = new List<CumStandInPose>();
        foreach (var colour in new[] { Cream, Pink, Blue })
        {
            for (var k = 0; k < 4; k++)
                poses.Add(rig.Pose(colour));
        }

        var at = new List<long>();
        var before = 0;
        for (var f = 0; f < 400; f++)
        {
            rig.Frame([.. poses]);
            if (rig.World.Made != before)
            {
                before = rig.World.Made;
                at.Add(rig.World.Clock);
            }
        }

        t.Check($"stand-ins: at most 6 are out ({rig.Out})", rig.Out == CumStandIns.MostStandIns && rig.Said("cum: 6 stand-ins are out, the most there can be"));
        t.Check("stand-ins: at most 3 for one look", rig.StandIns.All.ToArray().Where(s => s != null).GroupBy(s => s!.Look).All(g => g.Count() <= CumStandIns.MostPerLook));
        t.Check("stand-ins: made a quarter second apart at the least", at.Zip(at.Skip(1), (a, b) => b - a).All(gap => gap >= CumStandIns.MakeEveryMs));
        var draws = rig.World.Events.Where(e => e.StartsWith("draw", StringComparison.Ordinal)).Count();
        t.Check($"stand-ins: every one drawn once ({draws})", draws == rig.World.Made);

        var four = rig.StandIns.Look(Green, Step);
        var fifth = rig.StandIns.Look(Gold, Step);
        t.Check("stand-ins: a fifth colour is drawn in a look already there", four == 3 && fifth is >= 0 and < CumStandIns.MostLooks && rig.StandIns.Looks[fifth].Key != CumFiles.Key(Gold, Step));

        var full = new Rig(folder + "-full");
        full.World.Slots = 0;
        full.For(1500, full.Pose(Cream));
        var tries = full.Log.Count(l => l.StartsWith("cum: no free object", StringComparison.Ordinal));
        full.For(3000, full.Pose(Cream));
        t.Check("stand-ins: no free object: it says so and waits 5 s before trying again",
            tries == 1 && full.Log.Count(l => l.StartsWith("cum: no free object", StringComparison.Ordinal)) == 1);
        full.World.Slots = 8;
        full.For(3000, full.Pose(Cream));
        t.Check("stand-ins: ...then it is made", full.Ready.Length == 1);
    }

    // ---- going away ----

    private static void Leaving(T t, string folder)
    {
        var rig = new Rig(folder);
        var pose = rig.Pose(Cream);
        rig.For(2000, pose);
        rig.World.Zone = 2;
        rig.Frame(pose);
        t.Check("stand-ins: a zone change removes them", rig.Out == 0 && rig.Said("cum: stand-in #200 removed (zone change)"));
        rig.For(600, pose);
        t.Check("stand-ins: none is made in the first second in the new zone", rig.Out == 0);
        rig.For(2000, pose);
        t.Check("stand-ins: ...and they come back when still wanted", rig.Ready.Length == 1);

        rig.World.GPose = true;
        rig.Frame(pose);
        t.Check("stand-ins: GPose removes them", rig.Out == 0 && rig.Said("cum: stand-in #") && rig.Log.Any(l => l.EndsWith("removed (GPose began)", StringComparison.Ordinal)));
        rig.For(600, pose);
        t.Check("stand-ins: none is made in the first second of GPose", rig.Out == 0);
        rig.For(2000, pose);
        var posed = rig.World.Things.Values.SingleOrDefault();
        t.Check("stand-ins: then one is made again, not in object #200 that posing tools skip", rig.Ready.Length == 1 && posed is { Index: > 200 });
        rig.World.GPose = false;
        rig.Frame(pose);
        t.Check("stand-ins: leaving GPose removes them too", rig.Out == 0 && rig.Log.Any(l => l.EndsWith("removed (GPose ended)", StringComparison.Ordinal)));
        rig.For(2000, pose);

        rig.On = false;
        rig.Frame(pose);
        t.Check("stand-ins: cum switched off removes them", rig.Out == 0 && rig.Said("cum: stand-in #200 removed (cum is off)"));
        rig.For(2000, pose);
        t.Check("stand-ins: ...and makes none while it is off", rig.Out == 0);
        rig.On = true;
        rig.For(2000, pose);

        var thing = rig.World.Things.Values.Single();
        rig.World.Things.Remove(thing.Slot);
        rig.Frame(pose);
        t.Check("stand-ins: one the game took away is forgotten, not deleted", rig.Said($"cum: stand-in #{thing.Index} removed (the game took it away)") && rig.World.Deleted == 4);
        rig.For(2000, pose);

        rig.World.InWorld = false;
        rig.Frame(pose);
        t.Check("stand-ins: between areas they are removed", rig.Out == 0);
        rig.World.InWorld = true;
        rig.For(2000, pose);

        rig.StandIns.Dispose();
        t.Check("stand-ins: unloading deletes every stand-in at once and drops the look's collection", rig.World.Things.Count == 0 && rig.Penumbra.Collections.Count == 0
            && rig.World.DeletedOutsideGate == 0);
        var made = rig.World.Made;
        rig.For(1000, pose);
        t.Check("stand-ins: unloaded, nothing more happens", rig.World.Made == made);
    }

    // ---- without Penumbra ----

    private static void Penumbra(T t, string folder)
    {
        var rig = new Rig(folder);
        rig.Penumbra.There = false;
        var pose = rig.Pose(Cream);
        rig.For(3000, pose);
        t.Check("stand-ins: without Penumbra none is made and the look says it needs Penumbra",
            rig.World.Made == 0 && rig.StandIns.Looks[pose.Look].Problem == "Needs Penumbra." && rig.StandIns.PenumbraAnswers == false);
        rig.Penumbra.There = true;
        rig.For(8000, pose);
        t.Check("stand-ins: Penumbra there again, it goes on by itself", rig.Ready.Length == 1 && rig.StandIns.PenumbraAnswers == true);

        var noFiles = new Rig(folder + "-nofiles");
        noFiles.Penumbra.AddAnswer = 3;
        noFiles.For(1000, noFiles.Pose(Blue));
        t.Check("stand-ins: files Penumbra will not take: the empty collection goes again, and the look waits",
            noFiles.World.Made == 0 && noFiles.Penumbra.Collections.Count == 0 && noFiles.StandIns.Looks[0].Problem.Contains("answered 3", StringComparison.Ordinal));
        var noCollection = new Rig(folder + "-nocollection");
        noCollection.Penumbra.CreateAnswer = 2;
        noCollection.For(1000, noCollection.Pose(Blue));
        t.Check("stand-ins: no collection from Penumbra: the look waits and says so", noCollection.World.Made == 0 && noCollection.StandIns.Looks[0].Stage == LookStage.Failed);

        var refused = new Rig(folder + "-refused");
        refused.Penumbra.AssignAnswer = 6;
        refused.For(3000, refused.Pose(Pink));
        t.Check("stand-ins: Penumbra refuses that one object: it is removed, the look keeps its collection and waits, no new collection",
            refused.Out == 0 && refused.World.Made == 1 && refused.Penumbra.Collections.Count == 1 && !refused.Log.Any(l => l.EndsWith("a new collection is made", StringComparison.Ordinal))
            && refused.StandIns.Looks[0].Stage == LookStage.Failed && refused.StandIns.Looks[0].Problem.Contains("answered 6", StringComparison.Ordinal)
            && refused.StandIns.Looks[0].Collection != Guid.Empty);

        var missing = new Rig(folder + "-missing");
        missing.Penumbra.AssignAnswer = CumStandIns.CollectionMissing;
        missing.For(3000, missing.Pose(Pink));
        t.Check("stand-ins: Penumbra does not know the collection: a new one is tried once, then its look waits",
            missing.Out == 0 && missing.World.Made == 2 && missing.Penumbra.Collections.Count == 0 && missing.Log.Count(l => l.EndsWith("a new collection is made", StringComparison.Ordinal)) == 1
            && missing.StandIns.Looks[0].Stage == LookStage.Failed && missing.StandIns.Looks[0].Problem.Contains("answered 2", StringComparison.Ordinal));

        // Two stand-ins of one look; Penumbra throws on the second: both go, and nothing new is made for a minute.
        var both = new Rig(folder + "-both");
        var one = both.Pose(Green);
        both.For(2000, one);
        var readyBefore = both.Ready.Length;
        both.Penumbra.AssignThrows = true;
        var two = new[] { one, both.Pose(Green) };
        both.For(1000, two);
        var madeAfter = both.World.Made;
        var outAfter = both.Out;
        both.Penumbra.AssignThrows = false;
        both.For(50_000, two);
        t.Check($"stand-ins: Penumbra throwing on one of a look's two: both go, its collection goes, and nothing new is made within the minute ({madeAfter} made, {both.World.Made} after 50 s)",
            readyBefore == 1 && outAfter == 0 && both.World.Made == madeAfter && both.StandIns.Looks[one.Look].Collection == Guid.Empty
            && both.StandIns.Looks[one.Look].Stage == LookStage.Failed);

        var quiet = new Rig(folder + "-quiet");
        quiet.On = false;
        quiet.For(500);
        var unasked = quiet.StandIns.PenumbraAnswers == null;
        quiet.On = true;
        quiet.Frame();
        t.Check("stand-ins: Penumbra is 'not asked yet' until cum is in use, then asked at once", unasked && quiet.StandIns.PenumbraAnswers == true);

        // Penumbra reloaded: its temporary collections are gone and it redraws everything.
        var reload = new Rig(folder + "-reload");
        var cream = reload.Pose(Cream);
        reload.For(2000, cream);
        var before = reload.Penumbra.Collections.Keys.Single();
        reload.Penumbra.Reload();
        foreach (var thing in reload.World.Things.Values)
            thing.Hidden = true;
        reload.For(4000, cream);
        var after = reload.Penumbra.Collections.Keys.SingleOrDefault();
        t.Check("stand-ins: Penumbra forgot the look's collection: a new one is made and the stand-in is ready on it",
            reload.Ready.Length == 1 && after != Guid.Empty && after != before && reload.StandIns.Looks[cream.Look].Collection == after
            && reload.Penumbra.Assigned[reload.Ready[0].Index] == after && reload.World.Things.Values.Single().Visible);

        // Penumbra goes away with stand-ins out, then comes back.
        var away = new Rig(folder + "-away");
        var blue = away.Pose(Blue);
        away.For(2000, blue);
        var made = away.World.Made;
        var first = away.Penumbra.Collections.Keys.Single();
        away.Penumbra.There = false;
        away.For(10_000, blue);
        t.Check("stand-ins: Penumbra gone: the stand-ins go and none is made while it is away",
            away.Out == 0 && away.World.Made == made && away.Said("cum: Penumbra does not answer") && away.StandIns.Looks[blue.Look].Stage != LookStage.Ready);
        away.Penumbra.There = true;
        away.For(8000, blue);
        t.Check("stand-ins: ...and back, the old collection is dropped and the look gets a new one and a stand-in", away.Ready.Length == 1
            && away.Penumbra.Collections.Count == 1 && !away.Penumbra.Collections.ContainsKey(first) && away.Penumbra.Deleted.Contains(first));

        // The unlink call throws while Penumbra itself answers.
        var throws = new Rig(folder + "-throws");
        throws.Penumbra.UnparentThrows = true;
        var pink = throws.Pose(Pink);
        var makes = new List<long>();
        var count = 0;
        for (var f = 0; f < 130_000 / 16; f++)
        {
            throws.Frame(pink);
            if (throws.World.Made != count)
            {
                count = throws.World.Made;
                makes.Add(throws.World.Clock);
            }
        }

        t.Check($"stand-ins: Penumbra throwing on every stand-in: at most one is made a minute ({makes.Count} in 130 s)",
            makes.Count is >= 2 and <= 3 && makes.Zip(makes.Skip(1), (a, b) => b - a).All(gap => gap >= CumStandIns.FailedForMs) && throws.Out == 0
            && throws.StandIns.Looks[pink.Look].Collection == Guid.Empty && throws.Penumbra.Assigned.Count == 0);

        // Penumbra would not unlink it from the user's character.
        var linked = new Rig(folder + "-linked");
        linked.Penumbra.UnparentAnswer = 3;
        linked.For(3000, linked.Pose(Blue));
        t.Check("stand-ins: in the cutscene places and still somebody's copy, it is removed, never given the collection",
            linked.World.Made == 1 && linked.Out == 0 && linked.Penumbra.Assigned.Count == 0 && linked.StandIns.Looks[0].Stage == LookStage.Failed
            && linked.StandIns.Looks[0].Problem.Contains("unlink", StringComparison.Ordinal));
        var elsewhere = new Rig(folder + "-elsewhere");
        elsewhere.World.FirstIndex = 300;
        elsewhere.Penumbra.UnparentAnswer = 3;
        elsewhere.For(3000, elsewhere.Pose(Blue));
        t.Check("stand-ins: outside the cutscene places a failed unlink is only noted", elsewhere.Ready.Length == 1 && elsewhere.Penumbra.Assigned.ContainsKey(300));
    }

    // ---- the test button ----

    private static void TestButton(T t, string folder)
    {
        var rig = new Rig(folder);
        rig.World.ReadBackError = new Vector3(0.0004f, 0f, 0f);
        rig.World.PlayerFacing = MathF.PI / 2f;
        var said = rig.StandIns.Test(Pink, Step, adult: true);
        rig.For(2500);
        var thing = rig.World.Things.Values.SingleOrDefault();
        t.Check($"test stand-in: it is made in the user's colour and shown ({said})", thing is { Visible: true } && rig.StandIns.Looks[thing.LastPose!.Look].Key == CumFiles.Key(Pink, Step));
        t.Check($"test stand-in: four bones are read back and the error is told in mm ({rig.StandIns.TestResult})",
            rig.Said($"cum: test pattern: bones read back within {0.4f:F2} mm") && rig.StandIns.TestResult.Contains($"{0.4f:F2} mm", StringComparison.Ordinal));
        var front = rig.World.PlayerAt + CumTestPattern.Forward(rig.World.PlayerFacing);
        var wall = thing!.LastPose!.Bones[0].At;
        t.Check("test stand-in: 1 m in front of the user", MathF.Abs(wall.X - front.X) < 0.25f && MathF.Abs(wall.Z - front.Z) < 0.25f);
        rig.For(13_000);
        t.Check("test stand-in: it shows 15 s", rig.StandIns.TestLeft == 0f && !thing.Visible);
        rig.For(61_000);
        t.Check("test stand-in: then it goes", rig.Out == 0);

        var noOne = new Rig(folder + "-none");
        noOne.World.HasPlayer = false;
        t.Check("test stand-in: without a character it says so", noOne.StandIns.Test(Pink, Step, adult: true).StartsWith("Log in", StringComparison.Ordinal));

        var child = new Rig(folder + "-noadult");
        child.On = false;
        child.Allowed = false;
        var refused = child.StandIns.Test(Pink, Step, adult: false);
        child.For(2500);
        t.Check($"test stand-in: refused without adult content ({refused})", refused.Contains("adult content", StringComparison.Ordinal) && child.StandIns.TestLeft == 0f && child.World.Made == 0);

        // Ticked as the plugin ticks it: on is whether cum is on (it is not), allowed from Entwine and adult content being on.
        var off = new Rig(folder + "-off");
        var (enabled, adult) = (true, true);
        (off.On, off.Allowed) = (false, CumStandIns.TestAllowed(enabled, adult));
        off.StandIns.Test(Pink, Step, adult: CumStandIns.TestAllowed(enabled, adult));
        off.For(2500);
        var shownOff = off.Ready.Length == 1;
        adult = false;
        off.Allowed = CumStandIns.TestAllowed(enabled, adult);
        off.For(1000);
        t.Check($"test stand-in: runs with cum switched off, and stops when adult content goes off ({off.StandIns.TestResult})",
            shownOff && off.Out == 0 && off.StandIns.TestLeft == 0f && off.StandIns.TestResult.StartsWith("Stopped", StringComparison.Ordinal));

        var own = new Rig(folder + "-own");
        own.World.ReadBackError = new Vector3(0f, 0.0003f, 0f);
        var mine = new[] { own.Pose(Pink), own.Pose(Pink) };
        own.For(2000, mine);
        own.StandIns.Test(Pink, Step, adult: true);
        own.For(2500, mine);
        t.Check($"test stand-in: with the user's own cum in the same colour, the test's own stand-in is read back ({own.StandIns.TestResult})",
            own.StandIns.TestResult.Contains($"{0.3f:F2} mm", StringComparison.Ordinal) && own.StandIns.All.ToArray().Count(s => s != null) == 3);

        var never = new Rig(folder + "-never");
        never.World.Slots = 0;
        never.StandIns.Test(Pink, Step, adult: true);
        never.For(16_000);
        t.Check($"test stand-in: not drawn in 15 s, it says so ({never.StandIns.TestResult})",
            never.StandIns.TestResult.StartsWith("Not drawn in 15 s", StringComparison.Ordinal) && never.Said("cum: test stand-in was not drawn in 15 s"));

        var neverOff = new Rig(folder + "-never-off");
        (neverOff.On, neverOff.Allowed) = (false, true);
        neverOff.World.Slots = 0;
        neverOff.StandIns.Test(Pink, Step, adult: true);
        neverOff.For(16_000);
        t.Check($"test stand-in: with cum off too, not drawn in 15 s, it says so ({neverOff.StandIns.TestResult})",
            neverOff.StandIns.TestResult.StartsWith("Not drawn in 15 s", StringComparison.Ordinal) && neverOff.Said("cum: test stand-in was not drawn in 15 s"));
    }

    // ---- no garbage in the render pass ----

    private static void NoAllocation(T t, string folder)
    {
        var rig = new Rig(folder);
        var poses = new[] { rig.Pose(Cream, 60), rig.Pose(Cream, 30), rig.Pose(Pink, 10) };
        rig.For(3000, poses);
        var standIns = rig.StandIns;
        // The least of three rounds: .NET sometimes allocates for itself while it compiles; a frame that allocates shows in every round.
        var least = long.MaxValue;
        for (var round = 0; round < 3; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var f = 0; f < 600; f++)
            {
                lock (rig.Gate)
                {
                    poses[0].Look = poses[1].Look = standIns.Look(Cream, Step);
                    poses[2].Look = standIns.Look(Pink, Step, own: true);
                    foreach (var pose in poses)
                        standIns.Show(pose);
                    standIns.Render();
                }
            }

            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        t.Check($"stand-ins: 600 render passes with three stand-ins posed and their looks asked for allocate nothing ({least} bytes)", rig.Ready.Length == 3 && least == 0);

        var placed = poses[0];
        var placedFrom = GC.GetAllocatedBytesForCurrentThread();
        var sum = 0f;
        for (var f = 0; f < 600; f++)
            sum += StandInBones.Placement(placed).Scale;
        var placedBytes = GC.GetAllocatedBytesForCurrentThread() - placedFrom;
        t.Check("stand-ins: placing a stand-in allocates nothing", placedBytes == 0 && sum > 0f);
    }

    // ---- the bone writer ----

    private static unsafe void Names(T t)
    {
        static int Of(string name)
        {
            var bytes = System.Text.Encoding.ASCII.GetBytes(name + "\0");
            fixed (byte* p = bytes)
                return StandInBones.CumBone(p);
        }

        t.Check("bone names: j_cum_000 and j_cum_255 are pieces 0 and 255",
            Of("j_cum_000") == 0 && Of("j_cum_255") == 255 && Of("j_cum_128") == 128);
        t.Check("bone names: anything else is no piece", Of("j_cum_256") < 0 && Of("j_cum_12") < 0 && Of("j_cum_0000") < 0 && Of("j_cumx000") < 0
            && Of("n_root") < 0 && Of("") < 0 && Of("j_cum_1a0") < 0);
    }

    private static void Offsets(T t)
    {
        var random = new Random(7);
        var worst = 0f;
        foreach (var bone in new[] { 0, 37, 63, 64, 100, 127, 128, 131, 135, 200, 255 })
        {
            for (var i = 0; i < 50; i++)
            {
                var at = new Vector3(random.NextSingle() * 4f - 2f, random.NextSingle() * 2f, random.NextSingle() * 4f - 2f);
                var turn = Quaternion.Normalize(new Quaternion(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f));
                var scale = new Vector3(0.2f + random.NextSingle() * 3f, 0.2f + random.NextSingle() * 3f, 0.2f + random.NextSingle() * 3f);
                var offset = CumModelWriter.BoneOffset(bone, at, turn, scale);
                var middle = offset + Vector3.Transform(CumModelWriter.RestCentre(bone) * scale, turn);
                worst = MathF.Max(worst, Vector3.Distance(middle, at));
            }
        }

        t.Check($"bone writer: a bone placed by its offset puts its piece's middle where it was asked (worst {worst * 1e6f:F2} um)", worst < 1e-5f);
        t.Check("bone writer: ring k rests k cm along its tube; drops and splats at the bone",
            Vector3.Distance(CumModelWriter.RestCentre(128 + 8 * 3 + 5), new Vector3(0f, 0f, 0.05f)) < 1e-6f && CumModelWriter.RestCentre(10) == Vector3.Zero && CumModelWriter.RestCentre(70) == Vector3.Zero);
    }

    private static void Placement(T t)
    {
        var random = new Random(11);
        var inside = true;
        var smallest = float.MaxValue;
        for (var round = 0; round < 200; round++)
        {
            var pose = new CumStandInPose();
            var spread = 0.01f + random.NextSingle() * 3f;
            var centre = new Vector3(random.NextSingle() * 100f, random.NextSingle() * 10f, random.NextSingle() * 100f);
            for (var b = 0; b < CumStandInPose.Pieces; b++)
            {
                if (random.NextSingle() < 0.3f)
                    continue;
                pose.Bones[b] = new CumBonePose
                {
                    At = centre + new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * spread,
                    Turn = Quaternion.Identity,
                    Size = new Vector3(0.3f + random.NextSingle() * 4f),
                };
            }

            var (middle, scale, shown) = StandInBones.Placement(pose);
            smallest = MathF.Min(smallest, scale);
            for (var b = 0; b < CumStandInPose.Pieces; b++)
            {
                if (!StandInBones.Shown(pose.Bones[b]))
                    continue;
                var model = (pose.Bones[b].At - middle) / scale;
                var reach = StandInBones.Reach(b, pose.Bones[b]) / scale;
                inside &= MathF.Max(MathF.Abs(model.X), MathF.Max(MathF.Abs(model.Y), MathF.Abs(model.Z))) + reach <= CumModelWriter.Reach / StandInBones.Margin + 1e-4f;
            }

            inside &= shown > 0;
        }

        t.Check("bone writer: placed and scaled, every piece of 200 random poses up to 3 m across is well inside the model's box", inside);
        t.Check($"bone writer: the stand-in is never drawn smaller than its least size (smallest {smallest:F2})", smallest >= StandInBones.LeastScale);
        var empty = StandInBones.Placement(new CumStandInPose());
        t.Check("bone writer: a pose with nothing shown places nothing", empty.Shown == 0);
        var odd = new CumStandInPose();
        odd.Bones[3] = new CumBonePose { At = new Vector3(float.NaN, 0f, 0f), Size = Vector3.One, Turn = Quaternion.Identity };
        t.Check("bone writer: a piece that is nowhere is not shown", StandInBones.Placement(odd).Shown == 0);

        // The game culls by the model's sphere at the draw object's scale times the model's own.
        var right = true;
        foreach (var own in new[] { 0.05f, 0.4f, 1f, 2.5f })
            right &= MathF.Abs(StandInBones.DrawScale(1.7f, own) * own - 1.7f) < 1e-4f;
        t.Check("culling: whatever the model's own scale, the game ends up at the stand-in's scale", right);
        t.Check("culling: a model scale that makes no sense is left out", StandInBones.DrawScale(1.7f, 0f) == 1.7f && StandInBones.DrawScale(1.7f, float.NaN) == 1.7f);

        // Far out in an open zone, splats 3 m apart: the sphere at the right scale holds them, one shrunk by the model's scale does not.
        var wide = new CumStandInPose();
        var spot = new Vector3(612f, 41f, -703f);
        wide.Bones[CumStandInPose.Splats] = new CumBonePose { At = spot, Size = Vector3.One, Turn = Quaternion.Identity };
        wide.Bones[CumStandInPose.Splats + 1] = new CumBonePose { At = spot + new Vector3(3f, 0f, 0f), Size = Vector3.One, Turn = Quaternion.Identity };
        var (wideMiddle, wideScale, _) = StandInBones.Placement(wide);
        var whole = MathF.Sqrt(3f) * CumModelWriter.Reach * wideScale;
        t.Check("culling: the sphere at the stand-in's scale holds every piece", StandInBones.Outside(wide, wideMiddle, whole) == 0);
        t.Check("culling: one shrunk by the model's own scale misses them, and that is counted", StandInBones.Outside(wide, wideMiddle, whole * 0.4f) == 2);
        t.Check("culling: a sphere that is nowhere holds nothing", StandInBones.Outside(wide, new Vector3(float.NaN), whole) == 2);
    }

    /// <summary> The host's three bones, then the 256 cum bones in a jumbled order, as a skeleton in memory. </summary>
    private static FakeCharacter Host(int cumBones, Vector3 at, float yaw, float scale)
    {
        var partial = new FakePartial().Add("n_root", -1, 0f, 0f, 0f).Add("n_hara", 0, 0f, 0f, 0f).Add("j_hito", 1, -0.05f, 0.06f, 0.05f);
        var order = Enumerable.Range(0, cumBones).OrderBy(b => (b * 97) % 256).ToArray();
        foreach (var b in order)
            partial.Add($"j_cum_{b:D3}", 0, 0f, 0f, 0f);
        return new FakeCharacter(at, yaw, scale, partial);
    }

    private static unsafe void Writer(T t)
    {
        var pose = new CumStandInPose();
        var random = new Random(3);
        var centre = new Vector3(30f, 2f, -12f);
        for (var b = 0; b < CumStandInPose.Pieces; b++)
        {
            if (b % 5 == 4)
                continue;
            pose.Bones[b] = new CumBonePose
            {
                At = centre + new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 1.5f,
                Turn = Quaternion.Normalize(new Quaternion(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f)),
                Size = new Vector3(0.5f + random.NextSingle(), 0.5f + random.NextSingle(), b >= 128 ? 1f : 0.5f + random.NextSingle()),
            };
        }

        using var body = Host(256, centre, 37f, 1f);
        var (middle, scale, _) = StandInBones.Placement(pose);
        body.Place(middle, 37f, scale);
        var bones = new StandInBones();
        var wrote = bones.Write(body.Skel, pose);
        t.Check($"bone writer: all 256 cum bones are found by name, in any order ({bones.Found})", wrote && bones.Found == 256);

        var worst = 0f;
        var folded = true;
        var turned = 0f;
        for (var b = 0; b < CumStandInPose.Pieces; b++)
        {
            var now = body.Now($"j_cum_{b:D3}");
            var piece = pose.Bones[b];
            if (!StandInBones.Shown(piece) && b >= CumStandInPose.Rings)
                piece = pose.Bones[StandInBones.NearestShownRing(pose.Bones, b)];
            else if (!StandInBones.Shown(piece))
            {
                folded &= now.Scale.X <= StandInBones.Folded * 1.01f && now.Pos == Vector3.Zero;
                continue;
            }

            var world = body.World(now.Pos + Vector3.Transform(CumModelWriter.RestCentre(b) * now.Scale, now.Rot));
            worst = MathF.Max(worst, Vector3.Distance(world, piece.At));
            var worldTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 37f * MathF.PI / 180f) * now.Rot;
            turned = MathF.Max(turned, 1f - MathF.Abs(Quaternion.Dot(Quaternion.Normalize(worldTurn), piece.Turn)));
            if (bones.ReadBack(body.Skel, b, out var read))
                worst = MathF.Max(worst, Vector3.Distance(read, piece.At));
        }

        t.Check($"bone writer: each piece's middle lands where the pose has it, through the stand-in's turn and scale (worst {worst * 1000f:F3} mm)", worst < 1e-4f);
        t.Check($"bone writer: each piece is turned as the pose has it (worst {turned:E1})", turned < 1e-5f);
        t.Check("bone writer: a drop or splat with no size is folded away", folded);
        t.Check("bone writer: the host's own bones are left as the game had them", body.Now("n_root").Pos == Vector3.Zero && body.Now("j_hito").Pos == new Vector3(-0.05f, 0.06f, 0.05f));

        using var few = Host(100, centre, 0f, 1f);
        var some = new StandInBones();
        t.Check("bone writer: a skeleton with fewer cum bones is written where it has them, and says how many", some.Write(few.Skel, pose) && some.Found == 100);

        body.PoseMissing(0, true);
        t.Check("bone writer: a skeleton without a pose in step is not written", !bones.Write(body.Skel, pose));
        body.PoseMissing(0, false);

        body.ShortenPose(0, 50);
        var shortened = bones.Write(body.Skel, pose);
        t.Check("bone writer: a pose shorter than its skeleton is never written past its end", shortened && body.PastTheEndUntouched(0));

        Synced(t, pose, centre);
        Flagged(t, centre);
        Tubes(t, centre);
    }

    private static unsafe hkaPose* HavokPose(FakeCharacter body) => body.Skel->PartialSkeletons[0].GetHavokPose(0);

    /// <summary> Bone names need no pose in step; a read without a skeleton is not kept. </summary>
    private static unsafe void Synced(T t, CumStandInPose pose, Vector3 centre)
    {
        using var body = Host(256, centre, 0f, 1f);
        var bones = new StandInBones();
        HavokPose(body)->ModelInSync = 0;
        var outOfStep = bones.Find(body.Skel);
        var notWritten = !bones.Write(body.Skel, pose);
        HavokPose(body)->ModelInSync = 1;
        t.Check($"bone writer: the cum bones are found with the pose out of step ({outOfStep}), written only once it is in step",
            outOfStep == 256 && notWritten && bones.Find(body.Skel) == 256 && bones.Write(body.Skel, pose));

        body.PoseMissing(0, true);
        var none = bones.Find(body.Skel);
        body.PoseMissing(0, false);
        t.Check("bone writer: a read while the skeleton had no pose is not kept: with the pose back all 256 are found", none == 0 && bones.Find(body.Skel) == 256);
    }

    /// <summary> Havok keeps a flag in the lowest bit of a bone name's pointer. </summary>
    private static unsafe void Flagged(T t, Vector3 centre)
    {
        using var body = Host(256, centre, 0f, 1f);
        var rig = HavokPose(body)->Skeleton;
        for (var i = 0; i < rig->Bones.Length; i++)
            rig->Bones.Data[i].Name.StringAndFlag = (byte*)((ulong)rig->Bones.Data[i].Name.StringAndFlag | 1UL);
        t.Check("bone writer: bone names with Havok's flag bit set are read", new StandInBones().Find(body.Skel) == 256);
    }

    /// <summary> A tube with rings 0-3 shown: rings 4-7 and its end cap lie on ring 3, not stretched to the stand-in's middle. </summary>
    private static unsafe void Tubes(T t, Vector3 centre)
    {
        const int tube = 2;
        var pose = new CumStandInPose();
        for (var k = 0; k < 4; k++)
        {
            pose.Bones[CumModelWriter.RingBone(tube, k)] = new CumBonePose
            {
                At = centre + new Vector3(0.4f, 1f + 0.03f * k, 0.6f), Turn = CumTestPattern.Along(Vector3.UnitY), Size = new Vector3(2f, 2f, 1f),
            };
        }

        pose.Bones[5] = new CumBonePose { At = centre - new Vector3(0.5f, 0f, 0.5f), Turn = Quaternion.Identity, Size = Vector3.One };
        using var body = Host(256, centre, 20f, 1f);
        var (middle, scale, _) = StandInBones.Placement(pose);
        body.Place(middle, 20f, scale);
        var bones = new StandInBones();
        bones.Write(body.Skel, pose);

        var end = pose.Bones[CumModelWriter.RingBone(tube, 3)].At;
        var worst = 0f;
        var mesh = CumModelWriter.Build()[2];
        foreach (var vertex in mesh.Vertices)
        {
            if (vertex.Bone < CumModelWriter.RingBone(tube, 4) || vertex.Bone > CumModelWriter.RingBone(tube, 7))
                continue;

            var now = body.Now($"j_cum_{vertex.Bone:D3}");
            worst = MathF.Max(worst, Vector3.Distance(body.World(now.Pos + Vector3.Transform(vertex.At * now.Scale, now.Rot)), end));
        }

        var unused = body.Now($"j_cum_{CumModelWriter.RingBone(tube + 1, 0):D3}");
        t.Check($"bone writer: a tube's unshown rings fold onto its last shown ring (worst {worst * 1000f:F2} mm from it)",
            worst > 0f && worst <= 1.5f * CumModelWriter.RingRadius * 2f);
        t.Check("bone writer: a tube with no ring shown folds away at the stand-in's middle", unused.Pos == Vector3.Zero && unused.Scale.X <= StandInBones.Folded * 1.01f);
    }

    private static void Pattern(T t)
    {
        var pose = new CumStandInPose();
        var floor = new Vector3(5f, 1f, 5f);
        CumTestPattern.Fill(pose, floor, 0.3f, 2);
        var shown = pose.Bones.Count(b => StandInBones.Shown(b));
        t.Check($"test pattern: 64 drops, 8 splats and two tubes of rope ({shown})", shown == 64 + 8 + 16 && pose.Used == shown && pose.Look == 2);
        t.Check("test pattern: the splats lie on the floor", Enumerable.Range(64, 8).All(b => MathF.Abs(pose.Bones[b].At.Y - floor.Y) < 1e-5f));
        var (middle, scale, _) = StandInBones.Placement(pose);
        var inside = Enumerable.Range(0, CumStandInPose.Pieces).Where(b => StandInBones.Shown(pose.Bones[b]))
            .All(b => MathF.Max(MathF.Abs(pose.Bones[b].At.X - middle.X), MathF.Max(MathF.Abs(pose.Bones[b].At.Y - middle.Y), MathF.Abs(pose.Bones[b].At.Z - middle.Z))) <= CumModelWriter.Reach * scale / StandInBones.Margin);
        t.Check($"test pattern: its splats 3 m apart make the stand-in big enough to hold every piece ({scale:F2})", scale > 1.5f && inside);
        var meet = Vector3.Distance(pose.Bones[128 + 7].At, pose.Bones[136].At);
        var along = Vector3.Transform(Vector3.UnitZ, pose.Bones[130].Turn);
        var way = Vector3.Normalize(pose.Bones[131].At - pose.Bones[129].At);
        t.Check("test pattern: the rope's two tubes meet, and its rings turn along it", meet < 1e-5f && Vector3.Dot(along, way) > 0.999f);
    }
}
