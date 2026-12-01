using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Interface.Windowing;
using Entwine.Bones;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using ObjectType = FFXIVClientStructs.FFXIV.Client.Graphics.Scene.ObjectType;

namespace Entwine.Windows;

/// <summary>
/// The plugin's one window. Three tabs: the scene (who takes part and what is happening), the setup of one
/// character, and the measuring and diagnostic tools.
/// </summary>
internal sealed partial class MainWindow : Window
{
    private static readonly Vector4 Good = new(0.45f, 0.9f, 0.45f, 1f);
    private static readonly Vector4 Warn = new(1f, 0.8f, 0.3f, 1f);
    private static readonly Vector4 Bad = new(1f, 0.4f, 0.4f, 1f);
    private static readonly Vector4 Dim = new(0.6f, 0.6f, 0.6f, 1f);

    private static readonly Vector4 OnButton = new(0.16f, 0.55f, 0.25f, 1f);
    private static readonly Vector4 OnButtonHover = new(0.20f, 0.65f, 0.30f, 1f);
    private static readonly Vector4 OffButton = new(0.35f, 0.35f, 0.38f, 1f);
    private static readonly Vector4 OffButtonHover = new(0.45f, 0.45f, 0.48f, 1f);

    private readonly Plugin plugin;

    // Only one bone list can be open at a time, so one list and one search text serve every picker.
    private BoneNames.PickList pickList = new();
    private string pickFilter = string.Empty;

    public MainWindow(Plugin plugin)
        : base("Entwine##EntwineMain")
    {
        this.plugin = plugin;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(440, 320),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
        Size = new Vector2(480, 620);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void OnOpen() => RememberOpen(true);

    public override void OnClose() => RememberOpen(false);

    private void RememberOpen(bool open)
    {
        if (plugin.Configuration.WindowOpen == open)
            return;

        plugin.Configuration.WindowOpen = open;
        plugin.Configuration.Save();
    }

    private Configuration Config => plugin.Configuration;

    public override void Draw()
    {
        if (!DrawProblems())
            return;

        DrawMainSwitch();
        plugin.Picker.DrawBanner();

        if (!ImGui.BeginTabBar("tabs"))
            return;

        if (ImGui.BeginTabItem("Scene"))
        {
            DrawSceneTab();
            ImGui.EndTabItem();
        }

        // The "Set up" button on a character's card lands here with that character chosen.
        var setupFlags = openSetupTab ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        openSetupTab = false;
        if (ImGui.BeginTabItem("Set up", setupFlags))
        {
            DrawSetupTab();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Tools"))
        {
            DrawToolsTab();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }

    /// <summary> Shows what is wrong, if anything. False when the plugin cannot work at all. </summary>
    private bool DrawProblems()
    {
        var hook = plugin.RenderHook;
        if (hook.Failure != null)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(Bad, $"Entwine is switched off: {hook.Failure}");
            ImGui.PopTextWrapPos();
            return false;
        }

        if (plugin.Deformer.Fault != null)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(Bad, $"Bone changes stopped after an error: {plugin.Deformer.Fault}. Reload the plugin to try again.");
            ImGui.PopTextWrapPos();
        }

        return true;
    }

    private void DrawMainSwitch()
    {
        var on = Config.Enabled;
        ImGui.PushStyleColor(ImGuiCol.Button, on ? OnButton : OffButton);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, on ? OnButtonHover : OffButtonHover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, on ? OnButtonHover : OffButtonHover);
        var clicked = ImGui.Button(on ? "Entwine is ON   (click to turn off)" : "Entwine is OFF   (click to turn on)", new Vector2(-1f, 34f));
        ImGui.PopStyleColor(3);
        if (clicked)
            plugin.SetEnabled(!on, announce: false);

        if (ImGui.IsItemHovered())
            Tooltip("While this is off, Entwine never changes a bone. You can also type /entwine off in chat.");
    }

    // ---- shared pieces ----

    /// <summary> A small "(?)" that explains the thing before it when the mouse rests on it. </summary>
    private static void Help(string text)
    {
        ImGui.SameLine();
        ImGui.TextDisabled("(?)");
        if (ImGui.IsItemHovered())
            Tooltip(text);
    }

    private static void Tooltip(string text)
    {
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 26f);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    private void Slider(string label, float value, float min, float max, string format, Action<float> set, string? help = null)
    {
        ImGui.SetNextItemWidth(200f);
        var v = value;
        if (ImGui.SliderFloat(label, ref v, min, max, format))
            set(Math.Clamp(v, min, max));
        if (ImGui.IsItemDeactivatedAfterEdit())
            Config.Save();
        if (help != null)
            Help(help);
    }

    /// <summary> Buttons that pick a character from the game. Returns the one picked this frame, if any. </summary>
    private static IGameObject? CharacterButtons(string id)
    {
        IGameObject? picked = null;
        ImGui.PushID(id);

        if (ImGui.Button("My target"))
            picked = Plugin.ClientState.IsGPosing ? Plugin.Targets.GPoseTarget ?? Plugin.Targets.Target : Plugin.Targets.Target;
        ImGui.SameLine();
        if (ImGui.Button("Myself"))
            picked = Plugin.ObjectTable.LocalPlayer;
        ImGui.SameLine();
        ImGui.SetNextItemWidth(110f);
        if (ImGui.BeginCombo("##nearby", "Nearby..."))
        {
            foreach (var actor in Plugin.ObjectTable)
            {
                if (!HasCharacterModel(actor))
                    continue;

                var name = actor.Name.TextValue;
                if (ImGui.Selectable($"{(name.Length > 0 ? name : actor.ObjectKind.ToString())}  #{actor.ObjectIndex}"))
                    picked = actor;
            }

            ImGui.EndCombo();
        }

        ImGui.PopID();
        return picked != null && HasCharacterModel(picked) ? picked : null;
    }

    private static unsafe bool HasCharacterModel(IGameObject actor)
    {
        var native = (GameObject*)actor.Address;
        if (native == null)
            return false;

        var draw = native->DrawObject;
        return draw != null && draw->GetObjectType() == ObjectType.CharacterBase;
    }

    /// <summary>
    /// A drop-down with every bone on a character: common ones first, searchable by bone name or by plain words.
    /// Returns the bone that was clicked this frame, if any.
    /// </summary>
    private string? BonePicker(string id, Func<List<string>> bones, string current, string label = "Pick...")
    {
        string? picked = null;
        ImGui.SetNextItemWidth(90f);
        if (!ImGui.BeginCombo(id, label, ImGuiComboFlags.HeightLarge))
            return null;

        if (ImGui.IsWindowAppearing())
        {
            pickList = BoneNames.BuildPickList(bones());
            pickFilter = string.Empty;
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(280f);
        ImGui.InputTextWithHint("##filter", "search, e.g. head, hand or kao", ref pickFilter, 64);

        if (pickList.All.Count == 0)
        {
            ImGui.TextDisabled("This character is not here right now.");
        }
        else if (pickFilter.Length > 0)
        {
            var any = false;
            foreach (var entry in pickList.All)
            {
                if (!entry.Matches(pickFilter))
                    continue;

                any = true;
                if (ImGui.Selectable(entry.Label, entry.Bone == current))
                    picked = entry.Bone;
            }

            if (!any)
                ImGui.TextDisabled("no bone matches");
        }
        else
        {
            picked = BoneSection("Common", pickList.Common, current)
                     ?? BoneSection("IVCS", pickList.Ivcs, current)
                     ?? BoneSection("All bones, A to Z", pickList.All, current);
        }

        ImGui.EndCombo();
        return picked;
    }

    /// <summary> One titled group in the bone picker. Returns the bone that was clicked, if any. </summary>
    private static string? BoneSection(string title, List<BoneNames.PickEntry> entries, string current)
    {
        if (entries.Count == 0)
            return null;

        string? picked = null;
        ImGui.Spacing();
        ImGui.TextDisabled(title);
        ImGui.Separator();

        // The same bone can sit in two groups, so each group needs its own ID scope.
        ImGui.PushID(title);
        foreach (var entry in entries)
        {
            if (ImGui.Selectable(entry.Label, entry.Bone == current))
                picked = entry.Bone;
        }

        ImGui.PopID();
        return picked;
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
}
