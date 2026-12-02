using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Plugin.Ipc;
using Entwine.Bones;
using Entwine.Deform;
using Entwine.Pairs;

namespace Entwine.Windows;

/// <summary>
/// What is only needed for trying things out and for finding faults: the test motion, a way to make the calls a
/// sync plugin would make, the measuring probe and the diagnostics. Shown on the Tools page of the settings.
/// </summary>
internal sealed class ToolsPanel
{
    private static readonly BoneAxis[] AxisChoices = Enum.GetValues<BoneAxis>();

    private readonly Plugin plugin;
    private readonly BoneCombo boneCombo = new();

    private ICallGateSubscriber<(int, int)>? ipcVersion;
    private ICallGateSubscriber<string>? ipcGetLocal;
    private ICallGateSubscriber<int, string, object?>? ipcSet;
    private ICallGateSubscriber<int, object?>? ipcClear;
    private string ipcMessage = string.Empty;
    private bool ipcMessageBad;

    public ToolsPanel(Plugin plugin) => this.plugin = plugin;

    private Configuration Config => plugin.Configuration;

    private static float S => Theme.Scale;

    private void Slider(string label, float value, float min, float max, string format, Action<float> set)
    {
        ImGui.SetNextItemWidth(200f * S);
        var v = value;
        if (ImGui.SliderFloat(label, ref v, min, max, format))
            set(Math.Clamp(v, min, max));
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
    }

    // ---- test motion ----

    /// <summary> Called with the deformer's gate held. </summary>
    public void DrawTestMotion()
    {
        var deformer = plugin.Deformer;
        Ui.Wrapped("Slides one character toward its partner and back, so you can watch a link without posing. It moves bones only; the character stays where it is.");

        var mover = deformer.TestMover;
        ImGui.SetNextItemWidth(200f * S);
        if (ImGui.BeginCombo("moves", mover?.Name ?? "choose who"))
        {
            foreach (var member in deformer.Scene)
            {
                if (ImGui.Selectable(member.Name, ReferenceEquals(member, mover)))
                    deformer.TestMover = member;
            }

            ImGui.EndCombo();
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(!Config.Enabled || deformer.TestMover == null);
        if (Ui.Button(deformer.TestRunning ? "Stop" : "Start", deformer.TestRunning ? FontAwesomeIcon.Stop : FontAwesomeIcon.Play, primary: !deformer.TestRunning))
            deformer.TestRunning = !deformer.TestRunning;
        ImGui.EndDisabled();

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Muted, !Config.Enabled ? "switch Entwine on first" : deformer.TestMover == null ? "choose who moves" : deformer.TestStatus);

        Slider("Travel", Config.TestAmplitude, 0.01f, 0.5f, "%.2f m", v => Config.TestAmplitude = v);
        Slider("One cycle", Config.TestPeriod, 0.5f, 10f, "%.1f s", v => Config.TestPeriod = v);

        var bone = Config.TestBone;
        ImGui.SetNextItemWidth(200f * S);
        if (ImGui.InputText("Bone that is moved", ref bone, 64))
            Config.TestBone = bone.Trim();
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
        Ui.Help("n_hara moves the whole body. Any other bone moves only what hangs below it.");
    }

    // ---- the calls a sync plugin makes ----

    /// <summary>
    /// Makes the same calls a sync plugin would, through the same gates, so that sharing can be tried with one
    /// game and no sync plugin: the target stands in for a pair.
    /// </summary>
    public void DrawPairTest()
    {
        var deformer = plugin.Deformer;
        var pi = Plugin.PluginInterface;
        ipcVersion ??= pi.GetIpcSubscriber<(int, int)>(IpcProvider.ApiVersionName);
        ipcGetLocal ??= pi.GetIpcSubscriber<string>(IpcProvider.GetLocalSetupName);
        ipcSet ??= pi.GetIpcSubscriber<int, string, object?>(IpcProvider.SetSetupName);
        ipcClear ??= pi.GetIpcSubscriber<int, object?>(IpcProvider.ClearSetupName);

        Ui.Wrapped("A sync plugin picks up your setup, carries it to your pairs, and hands it to Entwine there for your character. These buttons make the same calls, with your target standing in for a pair.");

        var target = Pick.Target();
        var local = Plugin.ObjectTable.LocalPlayer;
        var usable = target != null && local != null && Pick.HasCharacterModel(target) && target.Name.TextValue != local.Name.TextValue;

        if (usable)
        {
            Ui.Pill("target", Theme.Blue, framed: false);
            ImGui.SameLine(0f, 8f * S);
            ImGui.TextUnformatted($"{target!.Name.TextValue}  #{target.ObjectIndex}");
        }
        else
        {
            ImGui.TextColored(Theme.Warn, "Target another character to stand in for a pair.");
        }

        ImGui.BeginDisabled(!usable);
        if (Ui.Button("Send it my setup", FontAwesomeIcon.ShareAlt, tooltip: "Calls Entwine.SetSetup for your target with the code of your own setup."))
            Call(() =>
            {
                string code;
                lock (deformer.Gate)
                    code = ShareCode.EncodeForPairs(Config.SetupFor(local!.Name.TextValue));

                ipcSet.InvokeAction(target!.ObjectIndex, code);
                return Outcome($"Entwine.SetSetup({target.ObjectIndex}, {code.Length} characters): {target.Name.TextValue} now has your parts, as if its player had sent them.");
            });

        ImGui.SameLine();
        if (Ui.Button("Send it the code I copied", FontAwesomeIcon.Paste,
                tooltip: "Calls Entwine.SetSetup for your target with whatever is on the clipboard. A text that is no setup code is refused, which shows below."))
            Call(() =>
            {
                var code = ImGui.GetClipboardText() ?? string.Empty;
                ipcSet.InvokeAction(target!.ObjectIndex, code);
                return Outcome($"Entwine.SetSetup({target.ObjectIndex}, {code.Length} characters): {target.Name.TextValue} now has the parts in that code.");
            });

        ImGui.SameLine();
        if (Ui.Button("Take it away", FontAwesomeIcon.Times, tooltip: "Calls Entwine.ClearSetup for your target."))
            Call(() =>
            {
                ipcClear.InvokeAction(target!.ObjectIndex);
                return $"Entwine.ClearSetup({target.ObjectIndex}) called.";
            });
        ImGui.EndDisabled();

        if (ipcMessage.Length > 0)
            Ui.Wrapped(ipcMessage, ipcMessageBad ? Theme.Bad : Theme.Good);

        Ui.RowLine();
        ImGui.TextColored(Theme.Faint, "What the calls answer right now");
        try
        {
            var (major, minor) = ipcVersion.InvokeFunc();
            ImGui.TextUnformatted($"Entwine.ApiVersion: {major}.{minor}");
        }
        catch (Exception e)
        {
            Ui.Wrapped($"Entwine.ApiVersion failed: {e.Message}", Theme.Bad);
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Entwine.GetLocalSetup");
        ImGui.SameLine();
        if (Ui.Button("Ask", tooltip: "Asking counts as a sync plugin picking up your setup, so the My character tab will say one did."))
            Call(() =>
            {
                var code = ipcGetLocal.InvokeFunc();
                return code.Length == 0
                    ? "Entwine.GetLocalSetup answers nothing: sharing is off, or nobody is logged in."
                    : $"Entwine.GetLocalSetup answers a code of {code.Length} characters.";
            });

        lock (deformer.Gate)
        {
            ImGui.TextUnformatted($"Setups held for other characters: {deformer.Pairs.Count}");
            foreach (var received in deformer.Pairs.All)
            {
                var who = received.Settled ? received.Name : "waiting for its character";
                ImGui.BulletText($"#{received.ObjectIndex} {who}: {Words.Summary(received.Setup)}, {Words.Ago(received.ReceivedAt)}");
            }

            if (deformer.LastReceiveProblem.Length > 0)
                Ui.Wrapped($"The last setup handed over was refused: {deformer.LastReceiveProblem}", Theme.Warn);

            if (deformer.Links.Count > 0)
                ImGui.TextColored(Theme.Muted, $"Held besides, from pairs made in Entwine itself: {deformer.Links.Count}");
        }
    }

    /// <summary> What to say after handing a setup over: the good news, unless Entwine refused it. </summary>
    private string Outcome(string good)
    {
        var problem = plugin.Deformer.LastReceiveProblem;
        if (problem.Length > 0)
            throw new InvalidOperationException($"Entwine refused the setup. {problem}");

        return good;
    }

    private void Call(Func<string> call)
    {
        try
        {
            ipcMessage = call();
            ipcMessageBad = false;
        }
        catch (Exception e)
        {
            ipcMessage = e is InvalidOperationException ? e.Message : $"The call failed: {e.Message}";
            ipcMessageBad = true;
        }
    }

    // ---- measuring ----

    public void DrawMeasure()
    {
        var tracker = plugin.Tracker;
        var snap = tracker.Snapshot;
        var fresh = snap.Frame == tracker.Frame;

        DrawProbeSide("A", tracker.A, snap.A, Config.BoneA, Config.AxisA, v => Config.BoneA = v, v => Config.AxisA = v);
        DrawProbeSide("B", tracker.B, snap.B, Config.BoneB, Config.AxisB, v => Config.BoneB = v, v => Config.AxisB = v);
        ImGui.Spacing();

        if (!snap.Ok || !fresh)
        {
            ImGui.TextColored(Theme.Muted, "Pick a character and a bone on both sides to see the measurements.");
        }
        else if (ImGui.BeginTable("readout", 2))
        {
            var toB = snap.B.Position - snap.A.Position;
            var axisA = snap.A.Axis(Config.AxisA);
            var axisB = snap.B.Axis(Config.AxisB);

            ImGui.TableSetupColumn("what", ImGuiTableColumnFlags.WidthFixed, 250f * S);
            ImGui.TableSetupColumn("value", ImGuiTableColumnFlags.WidthStretch);
            Row("Distance", $"{toB.Length():F4} m");
            Row($"Angle, A's {Config.AxisA.Label()} axis to the line", Degrees(BoneMath.AngleDegrees(axisA, toB)));
            Row($"Angle, A's {Config.AxisA.Label()} axis to B's {Config.AxisB.Label()} axis", Degrees(BoneMath.AngleDegrees(axisA, axisB)));
            Row("Rotation difference, A to B", Degrees(BoneMath.RotationDegrees(snap.A.Rotation, snap.B.Rotation)));
            ImGui.EndTable();
        }

        var show = Config.ShowOverlay;
        if (Ui.Switch("Draw line and bone axes", ref show, "Axes: red X, green Y, blue Z. Yellow: the line from A to B."))
        {
            Config.ShowOverlay = show;
            Config.Save();
        }

        ImGui.SetNextItemWidth(200f * S);
        var length = Config.AxisLength;
        if (ImGui.SliderFloat("Axis length", ref length, 0.01f, 0.5f, "%.2f m"))
            Config.AxisLength = length;
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
    }

    private void DrawProbeSide(string label, ActorSlot slot, in BoneSample sample, string boneName, BoneAxis axis, Action<string> setBone, Action<BoneAxis> setAxis)
    {
        ImGui.PushID(label);

        Ui.Pill(label, label == "A" ? Theme.Pink : Theme.Blue);
        ImGui.SameLine(0f, 8f * S);
        if (Ui.Button(slot.IsSet ? $"{(slot.Name.Length > 0 ? slot.Name : "(unnamed)")}  #{slot.ObjectIndex}##who" : "Choose a character##who", FontAwesomeIcon.User))
            ImGui.OpenPopup("who");
        if (ImGui.BeginPopup("who"))
        {
            if (Pick.Menu() is { } picked)
                plugin.Tracker.Pick(slot, picked);
            ImGui.EndPopup();
        }

        ImGui.SameLine();
        var text = boneName;
        ImGui.SetNextItemWidth(150f * S);
        if (ImGui.InputText("##bone", ref text, 64))
        {
            setBone(text);
            plugin.Tracker.SetBoneName(slot, text);
        }

        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();

        ImGui.SameLine();
        if (boneCombo.Draw("##bones", () => plugin.Tracker.ListBoneNames(slot), boneName) is { } bone)
        {
            setBone(bone);
            plugin.Tracker.SetBoneName(slot, bone);
            Config.Save();
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(64f * S);
        if (ImGui.BeginCombo("##axis", axis.Label()))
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
            ImGui.TextColored(Theme.Warn, sample.Status.Describe());

        ImGui.PopID();
    }

    // ---- diagnostics ----

    public void DrawDiagnostics()
    {
        var tracker = plugin.Tracker;
        var snap = tracker.Snapshot;
        plugin.Overlay.DiagnosticsSeenFrame = tracker.Frame;

        ImGui.TextUnformatted("Read the measuring bones");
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
        ImGui.TextUnformatted("Last second, peak values");
        if (ImGui.BeginTable("lag", 3))
        {
            ImGui.TableSetupColumn("what", ImGuiTableColumnFlags.WidthFixed, 250f * S);
            ImGui.TableSetupColumn("A", ImGuiTableColumnFlags.WidthFixed, 90f * S);
            ImGui.TableSetupColumn("B", ImGuiTableColumnFlags.WidthFixed, 90f * S);
            Row3(string.Empty, "A", "B");
            Row3("Bone movement per frame", Millimetres(w.MoveA), Millimetres(w.MoveB));
            Row3("Snapshot error vs the drawn pose", Millimetres(w.ErrorA), Millimetres(w.ErrorB));
            ImGui.EndTable();
        }

        Ui.Wrapped("While a bone moves, a correct read keeps the error at 0. A read that is one frame late shows an error about as large as the movement.");
        ImGui.TextUnformatted($"Frames: {w.Frames}, without a read: {w.StaleFrames}");

        var log = Config.LogStats;
        if (Ui.Switch("Write these numbers to the plugin log once per second", ref log, "For comparing the two ways of reading over a longer time."))
        {
            Config.LogStats = log;
            Config.Save();
        }

        var early = Config.WriteEarly;
        if (Ui.Switch("Write bones just before the game's function instead of after", ref early,
                "Leave this off. Try it only if bends do not show at all or trail a frame behind; with it on, Customize+ may overwrite them."))
        {
            Config.WriteEarly = early;
            Config.Save();
        }

        Ui.RowLine();
        var hook = plugin.RenderHook;
        ImGui.TextUnformatted(hook.Failure == null
            ? $"Render hook: ffxiv_dx11.exe+{hook.ModuleOffset:X}, called {hook.Calls} times"
            : "Render hook: not installed");
        ImGui.TextUnformatted($"In GPose: {(Plugin.ClientState.IsGPosing ? "yes" : "no")}");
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

    private static void Row(string what, string value)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(what);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(value);
    }

    private static void Row3(string what, string a, string b)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(what);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(a);
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(b);
    }

    private static string Degrees(float value) => float.IsNaN(value) ? "-" : $"{value:F1} deg";

    private static string Millimetres(float metres) => $"{metres * 1000f:F2} mm";

    private static string Format(Vector3 v) => $"{v.X:F4}, {v.Y:F4}, {v.Z:F4}";
}
