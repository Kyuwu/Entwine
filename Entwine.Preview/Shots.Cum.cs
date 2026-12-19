using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Dalamud.Interface.Windowing;
using Entwine.Cum;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> The cum stand-ins' block in Help and fixes, Diagnostics, on a made-up game and Penumbra: as it reads while the test runs and a second look is being drawn. </summary>
internal static partial class Shots
{
    private sealed class CumBlock(CumStandIns standIns) : Window("Diagnostics##EntwinePreviewCum")
    {
        public override void Draw() => CumDiagnostics.Draw(standIns, Pink, CumLook.Usual.SeeThroughStep, adult: true);
    }

    private static readonly Vector3 Pink = new(1f, 0.7f, 0.8f);

    /// <summary> Returns how many of the checks failed. </summary>
    private static int CumShots()
    {
        var failed = 0;
        void Check(string name, bool ok)
        {
            if (ok)
                return;
            failed++;
            Console.WriteLine($"FAIL  cum diagnostics: {name}");
        }

        var folder = Path.Combine(Path.GetTempPath(), $"entwine-preview-cum-{Environment.ProcessId}");
        try
        {
            var world = new FakeStandInWorld();
            var penumbra = new FakePenumbra { World = world };
            var gate = new object();
            world.Gate = gate;
            var standIns = new CumStandIns(world, penumbra, new CumFiles(folder, GameInstall.Read), gate, _ => { }, filesInline: true);
            Shoot("diagnostics-cum-none", new CumBlock(standIns), new Vector2(780, 330));

            void Frames(int milliseconds, params CumStandInPose[] poses)
            {
                for (var t = 0; t < milliseconds; t += 16)
                {
                    world.Clock += 16;
                    lock (gate)
                    {
                        foreach (var pose in poses)
                            standIns.Show(pose);
                        standIns.Render();
                    }

                    standIns.Tick(true, true);
                }
            }

            standIns.Test(Pink, CumLook.Usual.SeeThroughStep, adult: true);
            Frames(2000);
            var cream = new CumStandInPose { Look = standIns.Look(new Vector3(0.95f, 0.94f, 0.9f), CumLook.Usual.SeeThroughStep), Used = 3 };
            for (var i = 0; i < 3; i++)
                cream.Bones[i] = new CumBonePose { At = world.PlayerAt + new Vector3(0.1f * i, 1f, 0.3f), Turn = Quaternion.Identity, Size = Vector3.One };
            world.WrongDraws = 100;
            Frames(130, cream);

            var shown = standIns.All.ToArray().Where(s => s != null).ToArray();
            Check($"one stand-in ready and one being drawn again ({string.Join(", ", shown.Select(s => s!.Stage))})",
                GameInstall.Data == null || (shown.Length == 2 && shown.Count(s => s!.Stage == StandInStage.Ready) == 1));
            Shoot("diagnostics-cum", new CumBlock(standIns), new Vector2(780, 420));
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

        Console.WriteLine($"cum diagnostics: {(failed == 0 ? "pictures taken" : $"{failed} failed")}");
        return failed;
    }
}
