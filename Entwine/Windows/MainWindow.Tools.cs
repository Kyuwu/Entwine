using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Entwine.Bones;

namespace Entwine.Windows;

/// <summary> The Tools tab: the two-bone measuring probe and the diagnostics. Nothing here is needed for everyday use. </summary>
internal sealed partial class MainWindow
{
    private static readonly BoneAxis[] AxisChoices = Enum.GetValues<BoneAxis>();

    private void DrawToolsTab()
    {
        var tracker = plugin.Tracker;
        var snap = tracker.Snapshot;
        var fresh = snap.Frame == tracker.Frame;

        ImGui.Spacing();
        if (ImGui.CollapsingHeader("Measure between two bones"))
            DrawProbe(snap, fresh);

        if (ImGui.CollapsingHeader("Diagnostics"))
            DrawDiagnostics(snap);
    }

    private void DrawProbe(in LinkSnapshot snap, bool fresh)
    {
        var tracker = plugin.Tracker;
        DrawProbeSide("A", tracker.A, snap.A, Config.BoneA, Config.AxisA, v => Config.BoneA = v, v => Config.AxisA = v);
        DrawProbeSide("B", tracker.B, snap.B, Config.BoneB, Config.AxisB, v => Config.BoneB = v, v => Config.AxisB = v);
        ImGui.Spacing();

        if (!snap.Ok || !fresh)
        {
            ImGui.TextDisabled("Pick a character and a bone on both sides to see the measurements.");
        }
        else if (ImGui.BeginTable("readout", 2))
        {
            var toB = snap.B.Position - snap.A.Position;
            var axisA = snap.A.Axis(Config.AxisA);
            var axisB = snap.B.Axis(Config.AxisB);

            ImGui.TableSetupColumn("what", ImGuiTableColumnFlags.WidthFixed, 230f);
            ImGui.TableSetupColumn("value", ImGuiTableColumnFlags.WidthStretch);
            Row("Distance", $"{toB.Length():F4} m");
            Row($"Angle, A's {Config.AxisA.Label()} axis to the line", Degrees(BoneMath.AngleDegrees(axisA, toB)));
            Row($"Angle, A's {Config.AxisA.Label()} axis to B's {Config.AxisB.Label()} axis", Degrees(BoneMath.AngleDegrees(axisA, axisB)));
            Row("Rotation difference, A to B", Degrees(BoneMath.RotationDegrees(snap.A.Rotation, snap.B.Rotation)));
            ImGui.EndTable();
        }

        var show = Config.ShowOverlay;
        if (ImGui.Checkbox("Draw line and bone axes", ref show))
        {
            Config.ShowOverlay = show;
            Config.Save();
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(120f);
        var length = Config.AxisLength;
        if (ImGui.SliderFloat("Axis length (m)", ref length, 0.01f, 0.5f, "%.2f"))
            Config.AxisLength = length;
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();

        ImGui.TextDisabled("Axes: red X, green Y, blue Z. Yellow: line from A to B.");
    }

    private void DrawProbeSide(string label, ActorSlot slot, in BoneSample sample, string boneName, BoneAxis axis, Action<string> setBone, Action<BoneAxis> setAxis)
    {
        ImGui.PushID(label);

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted($"{label}:");
        ImGui.SameLine();
        if (slot.IsSet)
            ImGui.TextUnformatted($"{(slot.Name.Length > 0 ? slot.Name : "(unnamed)")}  #{slot.ObjectIndex}");
        else
            ImGui.TextDisabled("no character");
        ImGui.SameLine();
        if (CharacterButtons("who") is { } picked)
            plugin.Tracker.Pick(slot, picked);

        var text = boneName;
        ImGui.SetNextItemWidth(150f);
        if (ImGui.InputText("Bone", ref text, 64))
        {
            setBone(text);
            plugin.Tracker.SetBoneName(slot, text);
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();

        ImGui.SameLine();
        if (BonePicker("##bones", () => plugin.Tracker.ListBoneNames(slot), boneName) is { } bone)
        {
            setBone(bone);
            plugin.Tracker.SetBoneName(slot, bone);
            Config.Save();
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(60f);
        if (ImGui.BeginCombo("Axis", axis.Label()))
        {
            foreach (var choice in AxisChoices)
            {
                if (ImGui.Selectable(choice.Label(), choice == axis))
                {
                    setAxis(choice);
                    Config.Save();
                }
            }

            ImGui.EndCombo();
        }

        if (slot.IsSet && !sample.Ok)
            ImGui.TextColored(Warn, sample.Status.Describe());

        ImGui.PopID();
    }

    private void DrawDiagnostics(in LinkSnapshot snap)
    {
        var tracker = plugin.Tracker;
        plugin.Overlay.DiagnosticsSeenFrame = tracker.Frame;

        ImGui.TextUnformatted("Read the measuring bones:");
        if (ImGui.RadioButton("after pose edits, before drawing (render hook)", Config.SamplePoint == SamplePoint.RenderHook))
        {
            Config.SamplePoint = SamplePoint.RenderHook;
            Config.Save();
        }

        if (ImGui.RadioButton("at the framework update (one frame late, for comparison)", Config.SamplePoint == SamplePoint.FrameworkUpdate))
        {
            Config.SamplePoint = SamplePoint.FrameworkUpdate;
            Config.Save();
        }

        var w = tracker.Lag.Last;
        ImGui.Spacing();
        ImGui.TextUnformatted("Last second, peak values:");
        if (ImGui.BeginTable("lag", 3))
        {
            ImGui.TableSetupColumn("what", ImGuiTableColumnFlags.WidthFixed, 230f);
            ImGui.TableSetupColumn("A", ImGuiTableColumnFlags.WidthFixed, 80f);
            ImGui.TableSetupColumn("B", ImGuiTableColumnFlags.WidthFixed, 80f);
            Row3("", "A", "B");
            Row3("Bone movement per frame", Millimetres(w.MoveA), Millimetres(w.MoveB));
            Row3("Snapshot error vs the drawn pose", Millimetres(w.ErrorA), Millimetres(w.ErrorB));
            ImGui.EndTable();
        }

        ImGui.PushTextWrapPos(0f);
        ImGui.TextDisabled("While a bone moves, a correct read keeps the error at 0. A read that is one frame late shows an error about as large as the movement.");
        ImGui.PopTextWrapPos();
        ImGui.TextUnformatted($"Frames: {w.Frames}, without a read: {w.StaleFrames}");

        var log = Config.LogStats;
        if (ImGui.Checkbox("Write these numbers to the plugin log once per second", ref log))
        {
            Config.LogStats = log;
            Config.Save();
        }

        var early = Config.WriteEarly;
        if (ImGui.Checkbox("Write bones just before the game's function instead of after", ref early))
        {
            Config.WriteEarly = early;
            Config.Save();
        }

        ImGui.PushTextWrapPos(0f);
        ImGui.TextDisabled("Leave this off. Try it only if bends do not show at all or trail a frame behind; with it on, Customize+ may overwrite them.");
        ImGui.PopTextWrapPos();

        ImGui.Spacing();
        var hook = plugin.RenderHook;
        ImGui.TextUnformatted(hook.Failure == null
            ? $"Render hook: ffxiv_dx11.exe+{hook.ModuleOffset:X}, called {hook.Calls} times"
            : "Render hook: not installed");
        ImGui.TextUnformatted($"In GPose: {(Plugin.ClientState.IsGPosing ? "yes" : "no")}");
        ImGui.PushTextWrapPos(0f);
        ImGui.TextDisabled($"Event log: {FileLog.Path}");
        ImGui.PopTextWrapPos();

        DescribeBone("A", tracker.A, snap.A);
        DescribeBone("B", tracker.B, snap.B);
    }

    private static void DescribeBone(string label, ActorSlot slot, in BoneSample sample)
    {
        if (!sample.Ok)
        {
            ImGui.TextUnformatted($"{label}: {sample.Status.Describe()}");
            return;
        }

        ImGui.TextUnformatted($"{label}: object #{slot.ResolvedIndex}, partial skeleton {sample.Partial}, bone {sample.Index}");
        ImGui.TextUnformatted($"    model  {Format(sample.ModelPosition)}");
        ImGui.TextUnformatted($"    world  {Format(sample.Position)}");
    }

    private static string Degrees(float value) => float.IsNaN(value) ? "-" : $"{value:F1} deg";

    private static string Millimetres(float metres) => $"{metres * 1000f:F2} mm";

    private static string Format(Vector3 v) => $"{v.X:F4}, {v.Y:F4}, {v.Z:F4}";
}
