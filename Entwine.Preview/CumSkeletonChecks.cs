using System;
using System.IO;
using Entwine.Cum;
using Entwine.Tests;

namespace Entwine.Preview;

/// <summary> Builds the cum stand-in's skeleton from the host's own in the game, writes it to a folder and lists its bones. </summary>
internal static class CumSkeletonChecks
{
    public static int Run(string folder)
    {
        var host = GameInstall.Read(CumAsset.Skeleton);
        if (host == null)
        {
            Console.Error.WriteLine(GameInstall.SqPack == null ? "The game was not found (XIVLauncher's launcherConfigV3.json, GamePath)." : $"The game has no {CumAsset.Skeleton}.");
            return 2;
        }

        byte[] built;
        try
        {
            built = CumSkeleton.Build(host);
        }
        catch (InvalidDataException e)
        {
            Console.Error.WriteLine($"The host skeleton could not be built on: {e.Message}");
            return 1;
        }

        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, Path.GetFileName(CumAsset.Skeleton));
        File.WriteAllBytes(path, built);

        var sklb = SklbFile.Read(built);
        var tag = HkTagfile.Read(sklb.Havok);
        var skeleton = HavokSkeleton.Read(tag);
        Console.WriteLine($"{path}: {built.Length} bytes (host {host.Length}), blks{sklb.Version}, skeleton id 0x{sklb.SkeletonId:X}, Havok data at 0x{sklb.Head.Length:X}");
        Console.WriteLine($"game path {CumAsset.Skeleton}, ModelChara row {CumAsset.HostRow}");
        Console.WriteLine($"tagfile version {tag.Version}: {tag.Classes.Count} classes, {tag.Objects.Count} objects; skeleton \"{skeleton.Name}\", {skeleton.Bones.Length} bones, "
            + $"{skeleton.FloatSlots.Length} float slots, {skeleton.LocalFrames} local frames");
        for (var i = 0; i < skeleton.Bones.Length; i++)
        {
            var pose = skeleton.ReferencePose[i];
            var parent = skeleton.Parents[i] >= 0 ? skeleton.Bones[skeleton.Parents[i]].Name : "-";
            var t = pose.Translation;
            var r = pose.Rotation;
            var s = pose.Scale;
            var locked = skeleton.Bones[i].LockTranslation ? " locked" : "";
            Console.WriteLine(FormattableString.Invariant(
                $"{i,4} {skeleton.Bones[i].Name,-10} parent {parent,-8} t ({t.X:F3}, {t.Y:F3}, {t.Z:F3}) r ({r.X:F3}, {r.Y:F3}, {r.Z:F3}, {r.W:F3}) s ({s.X:F3}, {s.Y:F3}, {s.Z:F3}){locked}"));
        }

        return 0;
    }
}
