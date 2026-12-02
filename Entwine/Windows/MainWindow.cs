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
/// The plugin's one window. Three tabs: the scene (who takes part and what is happening), the user's own
/// character (its parts, and sharing them with pairs), and debug (setting other characters up by hand, test
/// motion, measuring and diagnostics).
/// </summary>
internal sealed partial class MainWindow : Window
{
    private static readonly Vector4 Good = Theme.Green;
    private static readonly Vector4 Warn = Theme.Yellow;
    private static readonly Vector4 Bad = Theme.Red;
    private static readonly Vector4 Dim = Theme.Grey;

    private enum Tab
    {
        Scene,
        Mine,
        Debug,
    }

    private readonly Plugin plugin;

    // A button elsewhere in the window asked for this tab; it is brought forward on the next frame.
    private Tab? openTab;

    // Only one bone list can be open at a time, so one list and one search text serve every picker.
    private BoneNames.PickList pickList = new();
    private string pickFilter = string.Empty;

    public MainWindow(Plugin plugin)
        : base("Entwine##EntwineMain")
    {
        this.plugin = plugin;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(460, 340),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue),
        };
        Size = new Vector2(500, 660);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void OnOpen() => RememberOpen(true);

    public override void OnClose() => RememberOpen(false);

    public override void PreDraw() => Theme.Push();

    public override void PostDraw() => Theme.Pop();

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

        DrawHeader();
        plugin.Picker.DrawBanner();

        if (!ImGui.BeginTabBar("tabs"))
            return;

        var wanted = openTab;
        openTab = null;

        if (ImGui.BeginTabItem("Scene", Selected(wanted, Tab.Scene)))
        {
            DrawSceneTab();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("My character", Selected(wanted, Tab.Mine)))
        {
            DrawMineTab();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem("Debug", Selected(wanted, Tab.Debug)))
        {
            DrawDebugTab();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }

    private static ImGuiTabItemFlags Selected(Tab? wanted, Tab tab)
        => wanted == tab ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;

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

    /// <summary> The band at the top: the name, one line on what is going on, and the main switch. </summary>
    private void DrawHeader()
    {
        var scale = Theme.Scale;
        var on = Config.Enabled;
        var line = ImGui.GetTextLineHeight();
        var pad = 9f * scale;
        var size = new Vector2(ImGui.GetContentRegionAvail().X, line * 2f + pad * 2f + 3f * scale);

        // The band takes its place in the layout first; everything else is then drawn on top of it.
        var min = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);
        var after = ImGui.GetCursorScreenPos();
        var max = min + size;

        var list = ImGui.GetWindowDrawList();
        var top = ImGui.GetColorU32(Theme.HeaderTop);
        var bottom = ImGui.GetColorU32(Theme.HeaderBottom);
        list.AddRectFilledMultiColor(min, max, top, top, bottom, bottom);
        list.AddRect(min, max, ImGui.GetColorU32(Theme.Purple with { W = 0.35f }));
        list.AddRectFilled(min, new Vector2(min.X + 3f * scale, max.Y), ImGui.GetColorU32(on ? Theme.Green : Theme.Grey));

        list.AddText(min + new Vector2(pad + 4f * scale, pad), ImGui.GetColorU32(Theme.PurpleBright), "Entwine");
        list.AddText(min + new Vector2(pad + 4f * scale, pad + line + 3f * scale), ImGui.GetColorU32(on ? Theme.Blue : Theme.Grey), HeaderStatus());

        // The switch, on the right.
        var switchSize = new Vector2(46f, 24f) * scale;
        var label = on ? "ON" : "OFF";
        var labelSize = ImGui.CalcTextSize(label);
        var switchMin = new Vector2(max.X - pad - switchSize.X, min.Y + (size.Y - switchSize.Y) * 0.5f);
        list.AddText(new Vector2(switchMin.X - labelSize.X - 8f * scale, min.Y + (size.Y - labelSize.Y) * 0.5f),
            ImGui.GetColorU32(on ? Theme.Green : Theme.Grey), label);

        ImGui.SetCursorScreenPos(switchMin);
        if (Switch("##main", on, switchSize))
            plugin.SetEnabled(!on, announce: false);
        if (ImGui.IsItemHovered())
            Tooltip("The main switch. While it is off, Entwine never changes a bone. You can also type /entwine off in chat.");

        ImGui.SetCursorScreenPos(after);
    }

    private string HeaderStatus()
    {
        if (!Config.Enabled)
            return "Off. No bone is changed.";

        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            var here = 0;
            var links = 0;
            var holds = 0;
            foreach (var member in deformer.Scene)
            {
                if (member.Present)
                    here++;

                foreach (var plug in member.Runtime.Plugs)
                {
                    if (plug.Found && plug.Target != null && plug.Solved && plug.Weight > 0.01f)
                        links++;
                }

                foreach (var hand in member.Runtime.Hands)
                {
                    if (hand.Found && hand.Partner != null && hand.Weight > 0.01f)
                        holds++;
                }
            }

            // Each hold shows up once on either hand.
            links += holds / 2;
            if (deformer.Scene.Count == 0)
                return "On. Nobody is in the scene yet.";

            var who = here == 1 ? "1 character here" : $"{here} characters here";
            return links == 0 ? $"On. {who}, nothing linked." : $"On. {who}, {links} {(links == 1 ? "link" : "links")} active.";
        }
    }

    // ---- shared pieces ----

    /// <summary> A sliding switch. Returns true when it was clicked. </summary>
    private static bool Switch(string id, bool on, Vector2 size)
    {
        var min = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, size);
        var hovered = ImGui.IsItemHovered();

        var list = ImGui.GetWindowDrawList();
        var radius = size.Y * 0.5f;
        var track = on ? (hovered ? Theme.Green : Theme.GreenDeep) : (hovered ? Theme.Grey : Theme.Button);
        list.AddRectFilled(min, min + size, ImGui.GetColorU32(track), radius);
        list.AddRect(min, min + size, ImGui.GetColorU32(on ? Theme.Green : Theme.Grey), radius);
        var knob = new Vector2(on ? min.X + size.X - radius : min.X + radius, min.Y + radius);
        list.AddCircleFilled(knob, radius - 3.5f * Theme.Scale, 0xFFFFFFFF);
        return clicked;
    }

    /// <summary> A title for a group of settings, with a thin line in the accent colour under it. </summary>
    private static void Section(string title)
    {
        ImGui.Spacing();
        ImGui.TextColored(Theme.Purple, title);
        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.GetWindowDrawList().AddLine(min, new Vector2(min.X + width, min.Y), ImGui.GetColorU32(Theme.Purple with { W = 0.45f }), 1.5f * Theme.Scale);
        ImGui.Dummy(new Vector2(width, 3f * Theme.Scale));
    }

    /// <summary> A small rounded label on the line of the item before it. </summary>
    private static void Badge(string text, Vector4 colour, string? tooltip = null)
    {
        ImGui.SameLine();
        var scale = Theme.Scale;
        var textSize = ImGui.CalcTextSize(text);
        var size = new Vector2(textSize.X + 12f * scale, textSize.Y);
        var min = ImGui.GetCursorScreenPos();
        ImGui.Dummy(size);

        var list = ImGui.GetWindowDrawList();
        var lift = new Vector2(0f, 1f * scale);
        list.AddRectFilled(min - lift, min + size + lift, ImGui.GetColorU32(colour with { W = 0.16f }), size.Y);
        list.AddRect(min - lift, min + size + lift, ImGui.GetColorU32(colour with { W = 0.55f }), size.Y);
        list.AddText(min + new Vector2(6f * scale, 0f), ImGui.GetColorU32(colour), text);

        if (tooltip != null && ImGui.IsItemHovered())
            Tooltip(tooltip);
    }

    // A card is drawn in two layers: its contents first, then the panel behind them once their height is known.
    private Vector2 cardMin;
    private float cardWidth;

    private static float CardPad => 9f * Theme.Scale;

    /// <summary> Starts a panel that groups what follows. Close it with <see cref="EndCard"/>. </summary>
    private void BeginCard()
    {
        var list = ImGui.GetWindowDrawList();
        list.ChannelsSplit(2);
        list.ChannelsSetCurrent(1);

        cardMin = ImGui.GetCursorScreenPos();
        cardWidth = ImGui.GetContentRegionAvail().X;
        ImGui.BeginGroup();
        ImGui.Dummy(new Vector2(cardWidth, CardPad - ImGui.GetStyle().ItemSpacing.Y));
        ImGui.Indent(CardPad + 3f * Theme.Scale);
    }

    /// <summary> How wide things inside the open card may be, from where the cursor is now. </summary>
    private float CardInnerWidth => cardMin.X + cardWidth - CardPad - ImGui.GetCursorScreenPos().X;

    /// <summary> Wraps the text that follows at the card's inner edge. Pair with <c>ImGui.PopTextWrapPos</c>. </summary>
    private void WrapInCard() => ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + CardInnerWidth);

    private void EndCard(Vector4 accent)
    {
        ImGui.Unindent(CardPad + 3f * Theme.Scale);
        ImGui.Dummy(new Vector2(cardWidth, CardPad - ImGui.GetStyle().ItemSpacing.Y));
        ImGui.EndGroup();

        var max = new Vector2(cardMin.X + cardWidth, ImGui.GetItemRectMax().Y);
        var rounding = 5f * Theme.Scale;
        var list = ImGui.GetWindowDrawList();
        list.ChannelsSetCurrent(0);
        list.AddRectFilled(cardMin, max, ImGui.GetColorU32(Theme.Card), rounding);
        list.AddRectFilled(cardMin, new Vector2(cardMin.X + 3f * Theme.Scale, max.Y), ImGui.GetColorU32(accent), rounding, ImDrawFlags.RoundCornersLeft);
        list.AddRect(cardMin, max, ImGui.GetColorU32(Theme.CardBorder), rounding);
        list.ChannelsMerge();
    }

    /// <summary> A tick box bound to a setting. Returns true when it was changed; the caller saves. </summary>
    private static bool Tick(string label, bool value, out bool now, string? help = null)
    {
        now = value;
        var changed = ImGui.Checkbox(label, ref now);
        if (help != null)
            Help(help);
        return changed;
    }

    /// <summary> How long ago something happened, in plain words. </summary>
    private static string Ago(long tickCount)
    {
        var seconds = Math.Max(0, (Environment.TickCount64 - tickCount) / 1000);
        if (seconds < 5)
            return "just now";
        if (seconds < 90)
            return $"{seconds} seconds ago";
        return seconds < 5400 ? $"{seconds / 60} minutes ago" : $"{seconds / 3600} hours ago";
    }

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
