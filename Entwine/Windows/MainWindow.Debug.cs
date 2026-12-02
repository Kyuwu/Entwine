using System;
using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Ipc;
using Entwine.Deform;
using Entwine.Pairs;

namespace Entwine.Windows;

/// <summary>
/// The Debug tab. It keeps the way Entwine worked before setups could be sent: the user decides here what any
/// other character has. Next to that it holds what is only needed for testing: the test motion, a way to make the
/// calls a sync plugin would make, the measuring probe and the diagnostics.
/// </summary>
internal sealed partial class MainWindow
{
    private ICallGateSubscriber<(int, int)>? ipcVersion;
    private ICallGateSubscriber<string>? ipcGetLocal;
    private ICallGateSubscriber<int, string, object?>? ipcSet;
    private ICallGateSubscriber<int, object?>? ipcClear;
    private string ipcMessage = string.Empty;
    private bool ipcMessageBad;

    private void DrawDebugTab()
    {
        var deformer = plugin.Deformer;

        ImGui.Spacing();
        ImGui.PushTextWrapPos(0f);
        ImGui.TextDisabled("For testing, and for playing without a sync plugin. Nothing here is needed once your pairs send their own setups.");
        ImGui.PopTextWrapPos();

        lock (deformer.Gate)
        {
            Section("Other characters, set up by hand");
            if (Tick("Set up other characters by hand", Config.DebugSetups, out var byHand,
                    "A character that sends no setup uses one you make here, saved under its name on this computer. Only you see the result. This is how Entwine worked before setups could be sent. Off: only your own character and pairs who send their setup take part."))
            {
                Config.DebugSetups = byHand;
                Config.Save();
                deformer.Refresh();
            }

            if (Config.DebugSetups)
                DrawByHand();

            Section("Try it");
            DrawTestMotion();
        }

        Section("Pair sharing, tried out here");
        DrawIpcTest();

        Section("Tools");
        var tracker = plugin.Tracker;
        var snap = tracker.Snapshot;
        if (ImGui.CollapsingHeader("Measure between two bones"))
            DrawProbe(snap, snap.Frame == tracker.Frame);

        if (ImGui.CollapsingHeader("Diagnostics"))
            DrawDiagnostics(snap);
    }

    /// <summary> One character other than the user's own, and the setup made for it on this computer. </summary>
    private void DrawByHand()
    {
        var deformer = plugin.Deformer;
        var local = deformer.LocalName;

        // Which character: the ones in the scene first, then any other with a saved setup.
        var names = new List<string>();
        foreach (var sceneMember in deformer.Scene)
        {
            if (sceneMember.Name != local)
                names.Add(sceneMember.Name);
        }

        foreach (var saved in Config.Setups ?? [])
        {
            if (saved.Name != local && !names.Contains(saved.Name))
                names.Add(saved.Name);
        }

        if (names.Count == 0)
        {
            ImGui.TextDisabled("Add another character on the Scene tab first.");
            return;
        }

        if (!names.Contains(setupName))
        {
            setupName = names[0];
            adjusting = null;
        }

        ImGui.SetNextItemWidth(240f * Theme.Scale);
        if (ImGui.BeginCombo("Character", setupName))
        {
            foreach (var name in names)
            {
                var inScene = deformer.Find(name) != null;
                if (ImGui.Selectable(inScene ? name : $"{name}  (not in the scene)", name == setupName))
                {
                    setupName = name;
                    setupMessage = string.Empty;
                    adjusting = null;
                }
            }

            ImGui.EndCombo();
        }

        var member = deformer.Find(setupName);
        if (member == null)
        {
            ImGui.TextDisabled("This character is not in the scene. Add it on the Scene tab to see what its body can do.");
        }
        else if (member.Received != null)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(Theme.PairBlue, $"{member.Name}'s player sends their own setup ({Summary(member.Received.Setup)}).");
            ImGui.PopTextWrapPos();
            if (Tick("Use the setup below instead of theirs", Config.PrefersOwn(setupName), out var prefer,
                    "Their choice is set aside on your screen and the parts you tick below are used. Only do this to test: what they sent is what they chose for their own character."))
            {
                Config.SetPrefersOwn(setupName, prefer);
                Config.Save();
                deformer.Refresh();
            }

            if (member.Source == SetupSource.Pair)
                ImGui.TextDisabled("The parts below are not in use right now.");
        }

        ImGui.Spacing();
        DrawSetupBody(setupName);
    }

    private void DrawTestMotion()
    {
        var deformer = plugin.Deformer;
        if (!ImGui.TreeNode("Try it: test motion"))
            return;

        ImGui.PushTextWrapPos(0f);
        ImGui.TextDisabled("Slides one character toward its partner and back, so you can watch a link without posing. It moves bones only; the character stays where it is.");
        ImGui.PopTextWrapPos();

        var mover = deformer.TestMover;
        ImGui.SetNextItemWidth(180f);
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
        if (ImGui.Button(deformer.TestRunning ? "Stop" : "Start"))
            deformer.TestRunning = !deformer.TestRunning;
        ImGui.EndDisabled();

        ImGui.SameLine();
        ImGui.TextDisabled(!Config.Enabled ? "turn Entwine on first" : deformer.TestMover == null ? "choose who moves" : deformer.TestStatus);

        Slider("Travel", Config.TestAmplitude, 0.01f, 0.5f, "%.2f m", v => Config.TestAmplitude = v);
        Slider("One cycle", Config.TestPeriod, 0.5f, 10f, "%.1f s", v => Config.TestPeriod = v);

        var bone = Config.TestBone;
        ImGui.SetNextItemWidth(150f);
        if (ImGui.InputText("Bone that is moved", ref bone, 64))
            Config.TestBone = bone.Trim();
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
        Help("n_hara moves the whole body. Any other bone moves only what hangs below it.");

        ImGui.TreePop();
    }

    // ---- the calls a sync plugin makes ----

    /// <summary>
    /// Makes the same calls a sync plugin would, through the same gates, so that sharing can be tried with one
    /// game and no sync plugin: the target stands in for a pair.
    /// </summary>
    private void DrawIpcTest()
    {
        var deformer = plugin.Deformer;
        var pi = Plugin.PluginInterface;
        ipcVersion ??= pi.GetIpcSubscriber<(int, int)>(IpcProvider.ApiVersionName);
        ipcGetLocal ??= pi.GetIpcSubscriber<string>(IpcProvider.GetLocalSetupName);
        ipcSet ??= pi.GetIpcSubscriber<int, string, object?>(IpcProvider.SetSetupName);
        ipcClear ??= pi.GetIpcSubscriber<int, object?>(IpcProvider.ClearSetupName);

        ImGui.PushTextWrapPos(0f);
        ImGui.TextDisabled("A sync plugin picks up your setup, carries it to your pairs, and hands it to Entwine there for your character. These buttons make the same calls, with your target standing in for a pair.");
        ImGui.PopTextWrapPos();

        var target = Plugin.ClientState.IsGPosing ? Plugin.Targets.GPoseTarget ?? Plugin.Targets.Target : Plugin.Targets.Target;
        var local = Plugin.ObjectTable.LocalPlayer;
        var usable = target != null && local != null && HasCharacterModel(target) && target.Name.TextValue != local.Name.TextValue;

        ImGui.AlignTextToFramePadding();
        if (usable)
            ImGui.TextUnformatted($"Target: {target!.Name.TextValue}  #{target.ObjectIndex}");
        else
            ImGui.TextDisabled("Target another character to stand in for a pair.");

        ImGui.BeginDisabled(!usable);
        if (ImGui.Button("Send it my setup"))
            Call(() =>
            {
                string code;
                lock (deformer.Gate)
                    code = ShareCode.EncodeForPairs(Config.SetupFor(local!.Name.TextValue));

                ipcSet.InvokeAction(target!.ObjectIndex, code);
                return Outcome($"Entwine.SetSetup({target.ObjectIndex}, {code.Length} characters): {target.Name.TextValue} now has your parts, as if its player had sent them.");
            });
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Tooltip("Calls Entwine.SetSetup for your target with the code of your own setup.");

        ImGui.SameLine();
        if (ImGui.Button("Send it the code I copied"))
            Call(() =>
            {
                var code = ImGui.GetClipboardText() ?? string.Empty;
                ipcSet.InvokeAction(target!.ObjectIndex, code);
                return Outcome($"Entwine.SetSetup({target.ObjectIndex}, {code.Length} characters): {target.Name.TextValue} now has the parts in that code.");
            });
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            Tooltip("Calls Entwine.SetSetup for your target with whatever is on the clipboard. A text that is no setup code is refused, which shows below.");

        ImGui.SameLine();
        if (ImGui.Button("Take it away"))
            Call(() =>
            {
                ipcClear.InvokeAction(target!.ObjectIndex);
                return $"Entwine.ClearSetup({target.ObjectIndex}) called.";
            });
        ImGui.EndDisabled();

        if (ipcMessage.Length > 0)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(ipcMessageBad ? Bad : Good, ipcMessage);
            ImGui.PopTextWrapPos();
        }

        if (!ImGui.TreeNode("What the calls answer right now"))
            return;

        try
        {
            var (major, minor) = ipcVersion.InvokeFunc();
            ImGui.TextUnformatted($"Entwine.ApiVersion: {major}.{minor}");
        }
        catch (Exception e)
        {
            ImGui.TextColored(Bad, $"Entwine.ApiVersion failed: {e.Message}");
        }

        if (ImGui.SmallButton("Ask"))
            Call(() =>
            {
                var code = ipcGetLocal.InvokeFunc();
                return code.Length == 0
                    ? "Entwine.GetLocalSetup answers nothing: sharing is off, or nobody is logged in."
                    : $"Entwine.GetLocalSetup answers a code of {code.Length} characters.";
            });
        ImGui.SameLine();
        ImGui.TextUnformatted("Entwine.GetLocalSetup");
        Help("Asking counts as a sync plugin picking up your setup, so the My character tab will say one did.");

        lock (deformer.Gate)
        {
            ImGui.TextUnformatted($"Setups held for other characters: {deformer.Pairs.Count}");
            foreach (var received in deformer.Pairs.All)
            {
                var who = received.Settled ? received.Name : "waiting for its character";
                ImGui.BulletText($"#{received.ObjectIndex} {who}: {Summary(received.Setup)}, {Ago(received.ReceivedAt)}");
            }

            if (deformer.LastReceiveProblem.Length > 0)
            {
                ImGui.PushTextWrapPos(0f);
                ImGui.TextColored(Warn, $"The last setup handed over was refused: {deformer.LastReceiveProblem}");
                ImGui.PopTextWrapPos();
            }
        }

        ImGui.TreePop();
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
}
