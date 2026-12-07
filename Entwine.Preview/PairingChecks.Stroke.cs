using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

// A hand round a shaft, from one whole plugin to another, and with the mouse: the place along the plug goes to the pair
// with the setup, a stroke or a hold on it plays in both plugins, two hands as one, and a plugin without the place
// leaves it alone.
internal static partial class PairingChecks
{
    /// <summary> Mira strokes Aria's shaft, with one hand and with both, and holds it; both plugins see it. </summary>
    private static void StrokeScenario()
    {
        using var two = new Two();
        var (aria, mira) = (two.Aria, two.Mira);
        foreach (var game in new[] { aria, mira })
            game.Config.AdultContent = true;

        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        var shaftThere = (Func<SpotState?>)(() => two.MiraAria.Member.Runtime.Spots.FirstOrDefault(s => s.IsShaft));
        Check("stroke: the two pair, and the place along Aria's plug comes to Mira's plugin with her setup",
            paired && two.Until(() => two.MiraAria.Member.Source == SetupSource.Pair && shaftThere() is { Found: true, Setup: { Pet: true, Grab: true, Enabled: false } }, 8000));
        two.Live(400);
        var name = shaftThere()?.Setup.Name ?? "Penis";

        // Both of Mira's hands at once, as the both-hands key asks: in her plugin and in Aria's, one behind the other, in step.
        var (ariaNotes, miraNotes) = (aria.Notes.Count, mira.Notes.Count);
        var askedRight = mira.Deformer.AskAct(two.MiraHers.Member, true, two.MiraAria.Member, name, ActKind.Tap, two.Next(), Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero);
        var askedLeft = mira.Deformer.AskAct(two.MiraHers.Member, false, two.MiraAria.Member, name, ActKind.Tap, two.Next(), Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero);
        HandState? Theirs(bool right) => two.AriaMira.Member.Runtime.Hands.FirstOrDefault(h => h.Standard && h.IsRight == right);
        HandState? Own(bool right) => two.MiraHers.Member.Runtime.Hands.FirstOrDefault(h => h.Standard && h.IsRight == right);
        var (pairedHere, pairedThere, inStepThere) = (false, false, true);
        two.Until(() =>
        {
            pairedHere |= Own(true)?.Act is { ShaftMate: not null, Phase: ActPhase.Stroke } && Own(false)?.Act is { ShaftMate: not null };
            if (Theirs(true)?.Act is { Phase: ActPhase.Stroke } r && Theirs(false)?.Act is { Phase: ActPhase.Stroke } l)
            {
                pairedThere |= r.ShaftMate == l;
                inStepThere &= MathF.Abs(r.Time - l.Time) < 0.05f && r.ShaftLane == -l.ShaftLane && r.ShaftLane != 0;
            }

            return false;
        }, 2500);
        Check("stroke: both hands on it at once stroke it one behind the other in the plugin of whoever does it", askedRight && askedLeft && pairedHere
            && Count(mira.Notes, $"\"Right hand\" pets Aria Vale \"{name}\"", miraNotes) > 0 && Count(mira.Notes, $"\"Left hand\" pets Aria Vale \"{name}\"", miraNotes) > 0);
        Check("stroke: and in the plugin of whoever it is done to, the same two hands, one behind the other and in step",
            pairedThere && inStepThere && Count(aria.Notes, $"Mira Sol \"Right hand\" pets Aria Vale \"{name}\"", ariaNotes) > 0
            && Count(aria.Notes, $"Mira Sol \"Left hand\" pets Aria Vale \"{name}\"", ariaNotes) > 0);
        two.Live(1500);

        // A hold, moved along it as the mouse does: in Aria's plugin the hand goes along too.
        (ariaNotes, miraNotes) = (aria.Notes.Count, mira.Notes.Count);
        var hold = two.Next();
        mira.Deformer.AskAct(two.MiraHers.Member, true, two.MiraAria.Member, name, ActKind.Hold, hold, new Vector2(0f, -0.03f), 0f, Vector2.Zero, Vector3.Zero);
        var (lowest, highest) = (float.MaxValue, float.MinValue);
        var frame = 0;
        two.Live(2000, () =>
        {
            var along = MathF.Min(1f, frame++ / 90f) * 0.05f - 0.03f;
            mira.Deformer.HoldOn(two.MiraHers.Member, true, hold, new Vector2(0f, along), Vector3.Zero);
            if (Theirs(true)?.Act is { Kind: ActKind.Hold, Phase: ActPhase.Held } held && held.Spot.IsShaft)
                (lowest, highest) = (MathF.Min(lowest, held.ShaftS), MathF.Max(highest, held.ShaftS));
        });
        Check($"stroke: a hold on it travels, and moved along it, the hand goes along it in the other plugin too ({(highest - lowest) * 100f:F1} cm)",
            Count(aria.Notes, $"Mira Sol \"Right hand\" takes hold of Aria Vale \"{name}\"", ariaNotes) > 0 && highest - lowest > 0.03f);
        mira.Deformer.LetGo(two.MiraHers.Member, true, hold);
        two.Live(1200);

        // A plugin that does not know the place: an act on it is no act on anything there, and its log says why.
        lock (aria.Deformer.Gate)
        {
            var mine = two.AriaHers.Member.Runtime.Setup;
            mine.Spots = (mine.Spots ?? []).FindAll(s => s.Template != PartTemplates.Shaft);
        }

        two.Live(100);
        var told = aria.Deformer.AskFrom(MiraAt, 1000 + MiraAt, true, toMe: true, 0, 0, PairCrypto.PlaceTag(name), ActKind.Tap, two.Next(), Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero, false, 0, out var why);
        two.Live(300);
        Check($"stroke: a plugin without the place leaves an act on it alone (\"{why}\")", !told && why.Contains("no such place", StringComparison.Ordinal)
            && Theirs(true)?.Act == null);

        // Adult content off on the side it is done to: the place does not go out, and so is no place in the other plugin.
        aria.Config.AdultContent = false;
        two.Until(() => two.MiraAria.Member.Runtime.Spots.All(s => !s.IsShaft) && two.MiraAria.Member.Runtime.Plugs.Count == 0, 6000);
        Check("stroke: with adult content switched off, the place and the plug are gone from what the pair has",
            two.MiraAria.Member.Runtime.Spots.All(s => !s.IsShaft) && two.MiraAria.Member.Runtime.Plugs.Count == 0);

        if (failed > 0)
        {
            Console.WriteLine("  -- Aria's plugin noted:");
            foreach (var note in aria.Notes.TakeLast(14))
                Console.WriteLine($"     {note}");
            Console.WriteLine("  -- Mira's plugin noted:");
            foreach (var note in mira.Notes.TakeLast(14))
                Console.WriteLine($"     {note}");
        }
    }

    /// <summary> The mouse on a shaft: what is under it, a click, both hands, and a hold dragged along it; with pictures. </summary>
    private static void StrokeMouse(string output, string fonts)
    {
        using var aria = FakeCharacter.WithSockets(Vector3.Zero, 0f);
        using var mira = FakeCharacter.WithPlug(new Vector3(0f, 0f, 0.42f), 180f);
        var game = new FakeGame();
        var screen = new Screen(760, 620, fonts);
        game.LogIn("Aria Vale");
        (game.Config.Enabled, game.Config.HandsEnabled, game.Config.ActsEnabled, game.Config.AdultContent) = (true, false, true, true);
        var mine = game.Add("Aria Vale", aria, SetupSource.Mine);
        var theirs = CharacterSetup.CreateOpen("Mira Sol");
        foreach (var hand in theirs.Hands!)
            hand.Enabled = false;
        theirs.Sockets = [];
        theirs.Sanitize();
        var other = game.Add("Mira Sol", mira, SetupSource.Debug, theirs);
        lock (game.Deformer.Gate)
            mine.Member.Runtime.Setup.Sockets = [];

        // Mira's hips seen from in front, a little from Aria's right.
        Vector2? Project(Vector3 point)
        {
            var lookAt = new Vector3(0f, 0.92f, 0.32f);
            var forward = Vector3.Normalize(new Vector3(-0.35f, -0.25f, 1f));
            var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
            var up = Vector3.Cross(right, forward);
            var from = point - lookAt;
            return new Vector2(380f, 310f) + new Vector2(Vector3.Dot(from, right), -Vector3.Dot(from, up)) * 1500f;
        }

        Vector2 At(Vector3 point) => Project(point)!.Value;
        game.Camera = Project;
        var overPat = typeof(ActInput).GetField("overPat", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var caption = string.Empty;
        void Frame()
        {
            game.Frame();
            screen.Frame(() =>
            {
                var list = ImGui.GetBackgroundDrawList();
                foreach (var body in game.Bodies)
                {
                    var bones = body.Character.Partials[0].Bones;
                    foreach (var bone in bones)
                    {
                        if (bone.Parent < 0)
                            continue;

                        var colour = ReferenceEquals(body, mine) ? 0xFF9A8E86u : 0xFFD0C8C0u;
                        list.AddLine(At(body.Character.WorldNow(bones[bone.Parent].Name, 0)), At(body.Character.WorldNow(bone.Name, 0)), colour, 2f);
                    }
                }

                game.Plugin.Acts.KeepOn = true;
                game.Plugin.Acts.MarkShown();
                game.Plugin.Acts.DrawOverlay();
                list.AddText(new Vector2(14, 12), 0xFFFFFFFF, caption);
                var mouse = ImGui.GetMousePos();
                if (mouse.X > 0f && mouse.Y > 0f)
                {
                    list.AddTriangleFilled(mouse, mouse + new Vector2(0f, 16f), mouse + new Vector2(11f, 11f), 0xFFFFFFFF);
                    list.AddTriangle(mouse, mouse + new Vector2(0f, 16f), mouse + new Vector2(11f, 11f), 0xFF000000, 1.2f);
                }
            });
        }

        void Run(int frames)
        {
            for (var k = 0; k < frames; k++)
                Frame();
        }

        (string Place, Vector2 On)? Over()
        {
            var hit = overPat.GetValue(game.Plugin.Acts)!;
            var type = hit.GetType();
            if (!(bool)type.GetField("Found")!.GetValue(hit)!)
                return null;
            return (((SpotState)type.GetField("Spot")!.GetValue(hit)!).Setup.Name, (Vector2)type.GetField("On")!.GetValue(hit)!);
        }

        void Save(string name)
        {
            var file = System.IO.Path.Combine(output, name + ".png");
            screen.Save(file);
            Console.WriteLine(file);
        }

        Run(30);
        var spot = other.Member.Runtime.Spots.First(s => s.IsShaft);
        HandState Hand(bool right) => mine.Member.Runtime.Hands.First(h => h.Standard && h.IsRight == right);

        // Over the shaft, wherever along it: it is under the mouse, and where along it is known.
        var nearBase = LinkEngine.ShaftAt(spot, spot.ShaftLength * 0.3f).At;
        var nearTip = LinkEngine.ShaftAt(spot, spot.ShaftLength * 0.8f).At;
        screen.MoveMouse(At(nearBase));
        Run(2);
        var atBase = Over();
        screen.MoveMouse(At(nearTip));
        caption = "Alt held: the mouse on Mira's shaft";
        Run(2);
        var atTip = Over();
        Check($"stroke mouse: over the shaft it is under the mouse, near the base and near the tip ({atBase?.On.Y * 100f:F1} and {atTip?.On.Y * 100f:F1} cm from its middle)",
            atBase?.Place == spot.Setup.Name && atTip?.Place == spot.Setup.Name && atBase.Value.On.Y < -0.01f && atTip.Value.On.Y > 0.01f);
        Save("act-stroke-hover");

        // A click: one hand strokes it.
        var click = At(nearTip);
        screen.Press(click);
        Run(7);
        screen.Release();
        Run(40);
        var one = (Hand(true).Act ?? Hand(false).Act) is { Kind: ActKind.Tap } act && act.Spot.IsShaft;
        caption = "A click on it: one hand strokes it";
        Run(4);
        Save("act-stroke-one");
        Check("stroke mouse: a click on it is a stroke with one hand", one && (Hand(true).Act == null || Hand(false).Act == null));
        Run(240);

        // With the key for both hands: both stroke it, one behind the other.
        ImGui.GetIO().AddKeyEvent(ImGuiKey.ModCtrl, true);
        screen.MoveMouse(click);
        Run(2);
        screen.Press(click);
        Run(7);
        screen.Release();
        Run(45);
        var both = Hand(true).Act is { Kind: ActKind.Tap, ShaftMate: not null } && Hand(false).Act is { Kind: ActKind.Tap, ShaftMate: not null };
        caption = "Ctrl held, a click on it: both hands stroke it, one behind the other";
        Run(3);
        Save("act-stroke-both");
        Check("stroke mouse: with the key for both hands, a click on it is both hands, one behind the other", both);
        ImGui.GetIO().AddKeyEvent(ImGuiKey.ModCtrl, false);
        Run(260);

        // Held and dragged along it from near the base toward the tip: the hand goes along it.
        screen.MoveMouse(At(nearBase));
        Run(2);
        screen.Press(At(nearBase));
        Run(40);
        var heldHand = Hand(true).Act is { Kind: ActKind.Hold } ? Hand(true) : Hand(false);
        var from = heldHand.Act?.ShaftS ?? 0f;
        for (var k = 1; k <= 40; k++)
        {
            screen.MoveMouse(Vector2.Lerp(At(nearBase), At(nearTip), k / 40f));
            Frame();
        }

        Run(20);
        var to = heldHand.Act?.ShaftS ?? 0f;
        caption = "The button held and dragged along it: the hand goes along with the mouse";
        Run(2);
        Save("act-stroke-hold");
        screen.Release();
        Run(6);
        Check($"stroke mouse: held and dragged along it, the hand goes along it ({from * 100f:F1} to {to * 100f:F1} cm from the base), and lets go with the button",
            to - from > 0.03f && heldHand.Act is null or { Phase: ActPhase.Return });
        Run(120);
    }
}
