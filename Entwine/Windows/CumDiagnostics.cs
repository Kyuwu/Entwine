using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Cum;

namespace Entwine.Windows;

/// <summary> The cum stand-ins in Help and fixes, Diagnostics: what Penumbra says, the files, each look and each stand-in, and a test. Shown only with adult content on. </summary>
internal static class CumDiagnostics
{
    private static float S => Theme.Scale;

    public static void Draw(CumStandIns? standIns, Vector3 colour, int seeThroughStep, bool adult)
    {
        if (!adult)
            return;

        ImGui.TextUnformatted("Cum stand-ins");
        if (standIns == null)
        {
            Ui.Wrapped("Not there in this build.", Theme.Muted);
            return;
        }

        ImGui.TextUnformatted($"Penumbra: {standIns.PenumbraAnswers switch { true => "answers", false => "does not answer (cum needs it)", null => "not asked yet" }}");
        ImGui.TextUnformatted($"Host: ModelChara row {CumAsset.HostRow}, {CumAsset.M} {CumAsset.B}");
        ImGui.TextColored(Theme.Muted, $"    {CumAsset.Model}");
        ImGui.TextUnformatted($"Files: v{CumFiles.AssetVersion} in {standIns.Folder}");
        if (standIns.Broken.Length > 0)
            Ui.Wrapped($"Off after an error: {standIns.Broken}", Theme.Warn);

        ImGui.Spacing();
        if (ImGui.BeginTable("cum-looks", 4))
        {
            ImGui.TableSetupColumn("look", ImGuiTableColumnFlags.WidthFixed, 70f * S);
            ImGui.TableSetupColumn("collection", ImGuiTableColumnFlags.WidthFixed, 90f * S);
            ImGui.TableSetupColumn("stage", ImGuiTableColumnFlags.WidthFixed, 80f * S);
            ImGui.TableSetupColumn("problem", ImGuiTableColumnFlags.WidthStretch);
            Row("Look", "Collection", "Stage", "Problem");
            var any = false;
            foreach (var look in standIns.Looks)
            {
                if (!look.InUse)
                    continue;

                any = true;
                Row($"#{look.Key}{(look.Own ? " (you)" : string.Empty)}", look.Collection == Guid.Empty ? "-" : look.Collection.ToString()[..8], look.Stage.ToString(), look.Problem);
            }

            if (!any)
                Row("none", string.Empty, string.Empty, string.Empty);
            ImGui.EndTable();
        }

        ImGui.Spacing();
        if (ImGui.BeginTable("cum-standins", 9))
        {
            foreach (var (name, width) in Columns)
                ImGui.TableSetupColumn(name, width > 0 ? ImGuiTableColumnFlags.WidthFixed : ImGuiTableColumnFlags.WidthStretch, width * S);

            Row("Object", "Stage", "Look", "Used", "Shown", "Model", "Bones", "Tries", "Last error");
            var any = false;
            var looks = standIns.Looks;
            foreach (var standIn in standIns.All)
            {
                if (standIn == null)
                    continue;

                any = true;
                Row($"#{standIn.Index}", standIn.Stage.ToString(), $"#{looks[standIn.Look].Key} {standIn.K + 1}", standIn.Used.ToString(), standIn.Visible ? "yes" : "no",
                    standIn.Stage < StandInStage.Drawing ? "-" : standIn.ModelRight ? "ok" : "wrong", $"{standIn.BonesFound}/{CumSkeleton.Count}", standIn.Tries.ToString(),
                    standIn.LastError);
            }

            if (!any)
                Row("none", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
            ImGui.EndTable();
        }

        ImGui.Spacing();
        var left = standIns.TestLeft;
        ImGui.BeginDisabled(left > 0f);
        if (Ui.Button("Test cum stand-in", FontAwesomeIcon.Tint,
                tooltip: "Shows one stand-in in your cum colour 1 m in front of you for 15 s: a wall of drops, a ring of splats on the floor and a rope. The log says how close its bones came out."))
            standIns.Test(colour, seeThroughStep, adult);
        ImGui.EndDisabled();
        if (left > 0f)
        {
            ImGui.SameLine();
            ImGui.TextColored(Theme.Muted, $"{left:F0} s left");
        }

        if (standIns.TestResult.Length > 0)
            Ui.Wrapped(standIns.TestResult, Theme.Muted);
    }

    private static readonly (string Name, float Width)[] Columns =
    [
        ("object", 55f), ("stage", 70f), ("look", 80f), ("used", 40f), ("shown", 45f), ("model", 50f), ("bones", 60f), ("tries", 40f), ("error", 0f),
    ];

    private static void Row(params string[] cells)
    {
        ImGui.TableNextRow();
        foreach (var cell in cells)
        {
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(cell);
        }
    }
}
