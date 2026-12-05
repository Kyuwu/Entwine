using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary>
/// Grabbing, slapping and patting with the mouse. While its key is held, every place another character has switched
/// on for it shows as a ring over the game. A click on a ring is a pat, a flick of the mouse across it a slap, harder
/// the faster the flick; holding the button takes hold, and dragging pulls. The left button is the left hand, the
/// right button the right; with the other key, both hands go to both sides at once. Only a ring under the mouse
/// takes clicks: everywhere else they go to the game as always, so the camera keeps working.
/// </summary>
internal sealed class ActInput
{
    /// <summary> The keys that can switch it on, in the order the settings keep them by. </summary>
    public static readonly string[] KeyNames = ["No key", "Alt", "Ctrl", "Shift"];

    private const float Step = 0.05f;
    private const float CatchSize = 30f;
    private const long StaleAfterMs = 250;

    private const uint RingColour = 0xFFFFC66C;   // blue, as 0xAABBGGRR: a place on somebody else
    private const uint FaintRing = 0x90FFC66C;
    private const uint HotColour = 0xFFB67EFF;    // pink: under the user's own hand
    private const uint HotFill = 0x30B67EFF;
    private const uint Outline = 0xC0000000;
    private const uint FaintOutline = 0x60000000;

    private readonly Plugin plugin;

    private readonly record struct Ring(SceneMember Owner, string Place, string Template, bool Left, Vector2 At, float Pixels, Vector3 World, Quaternion Frame, bool InReach,
        bool Grab, bool Slap, Vector2 AcrossAt, Vector2 AlongAt, Vector2 XAt, Vector2 YAt, Vector2 ZAt);

    private readonly List<Ring> rings = new();
    private readonly List<(Vector2 At, float Strength, float Age)> flashes = new();
    private SceneMember? mine;
    private Vector3 rightShoulder, leftShoulder;
    private bool hasRight, hasLeft;

    /// <summary> One hand of a press: which, on which place, and the number its ask goes by. The second hand of a both-hands press is the first one mirrored. </summary>
    private readonly record struct Doing(bool Right, string Place, int Serial, bool Mirrored);

    private sealed class Press
    {
        public required SceneMember Owner;
        public required string Place;
        public required ImGuiMouseButton Button;
        public required Vector2 From;
        public required double At;
        public float Pixels;
        public bool Holding;
        public readonly List<Doing> Hands = new();
    }

    private Press? press;
    private long lastMark;
    private static int serial;
    private long cardFrame = -100;

    public ActInput(Plugin plugin) => this.plugin = plugin;

    /// <summary> True while the user is typing somewhere, so a held key is part of what they type. Set by whoever hosts this; never typing unless told. </summary>
    public Func<bool> Typing { get; set; } = static () => false;

    /// <summary> The rings stay on without a key held, for as long as the card that says so is on screen. </summary>
    public bool KeepOn { get; set; }

    /// <summary> What it is doing, in a few words, for the window. </summary>
    public string Status { get; private set; } = string.Empty;

    /// <summary> Called by the card that holds the "keep on" button, every frame it is drawn. Without it on screen, only the keys switch this on. </summary>
    public void MarkShown() => cardFrame = ImGui.GetFrameCount();

    /// <summary> 0 while off, 1 for one hand, 2 for both hands. </summary>
    private int Mode()
    {
        var config = plugin.Configuration;
        if (!config.Enabled || !config.ActsEnabled || plugin.Placer.Active || Plugin.Condition[ConditionFlag.InCombat] || Typing())
            return 0;

        var io = ImGui.GetIO();
        bool Down(int key) => key switch { 1 => io.KeyAlt, 2 => io.KeyCtrl, 3 => io.KeyShift, _ => false };
        if (Down(config.ActBothKey))
            return 2;
        if (Down(config.ActKey))
            return 1;

        if (ImGui.GetFrameCount() - cardFrame > 1)
            KeepOn = false;
        return KeepOn ? 1 : 0;
    }

    /// <summary> Every frame, from the overlay, before the windows. </summary>
    public void DrawOverlay()
    {
        var mode = Mode();
        Collect(mode != 0);
        var list = ImGui.GetBackgroundDrawList();
        DrawFlashes(list);
        if (mode == 0 || mine == null)
        {
            EndPress();
            Status = string.Empty;
            return;
        }

        var mouse = ImGui.GetMousePos();
        var hovered = press == null ? Hovered(mouse) : -1;
        var pressed = press == null ? -1 : rings.FindIndex(r => ReferenceEquals(r.Owner, press.Owner) && r.Place == press.Place);

        for (var i = 0; i < rings.Count; i++)
        {
            var ring = rings[i];
            var hot = i == hovered || i == pressed;
            var radius = Math.Clamp(ring.Pixels * 0.55f, 6f, 22f);
            if (!ring.InReach && !hot)
            {
                list.AddCircle(ring.At, 5f, FaintOutline, 16, 2.5f);
                list.AddCircle(ring.At, 5f, FaintRing, 16, 1.5f);
                continue;
            }

            if (hot)
                list.AddCircleFilled(ring.At, radius, HotFill, 28);
            list.AddCircle(ring.At, radius, Outline, 28, hot ? 5f : 4f);
            list.AddCircle(ring.At, radius, hot ? HotColour : RingColour, 28, hot ? 3f : 2f);
        }

        if (hovered >= 0)
            Label(list, rings[hovered].At + new Vector2(Math.Clamp(rings[hovered].Pixels * 0.55f, 6f, 22f) + 8f, -9f), Words(rings[hovered], mode == 2));

        DrawCatcher(mouse, hovered, mode);
        Follow(mouse, pressed >= 0 ? rings[pressed] : null);
        Status = press is { Holding: true } ? $"holding {press.Owner.Name}'s {press.Place.ToLowerInvariant()}" : rings.Count == 0 ? "nobody near allows it" : string.Empty;
    }

    private static string Words(in Ring ring, bool both)
    {
        var whose = $"{ring.Owner.Name}'s {ring.Place.ToLowerInvariant()}";
        if (!ring.InReach)
            return $"{whose}: too far";

        var what = ring.Slap && ring.Grab ? "click to pat, flick to slap, hold to grab" : ring.Slap ? "click to pat, flick to slap" : "hold to grab";
        return both ? $"{whose}: {what}, with both hands" : $"{whose}: {what}";
    }

    /// <summary> The ring under the mouse, the one whose middle is nearest for its size; one within reach before one that is not. </summary>
    private int Hovered(Vector2 mouse)
    {
        var best = -1;
        var bestScore = float.MaxValue;
        for (var i = 0; i < rings.Count; i++)
        {
            var radius = MathF.Max(rings[i].Pixels, 12f);
            var distance = Vector2.Distance(rings[i].At, mouse);
            if (distance > radius)
                continue;

            var score = distance / radius + (rings[i].InReach ? 0f : 2f);
            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }

        return best;
    }

    /// <summary>
    /// A small invisible window under the mouse where there is something to take: on a ring within reach, or
    /// anywhere while a press goes on. It is what keeps the game from turning the camera or picking a target meanwhile.
    /// </summary>
    private void DrawCatcher(Vector2 mouse, int hovered, int mode)
    {
        var over = press != null || (hovered >= 0 && rings[hovered].InReach);
        var at = over ? mouse - new Vector2(CatchSize * 0.5f) : new Vector2(-1000f, -1000f);
        ImGui.SetNextWindowPos(at);
        ImGui.SetNextWindowSize(new Vector2(CatchSize));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, new Vector2(4f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings
                                       | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoFocusOnAppearing
                                       | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoNav;
        if (ImGui.Begin("##EntwineActs", flags))
        {
            ImGui.InvisibleButton("##act", new Vector2(CatchSize), ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
            if (press == null && hovered >= 0 && rings[hovered].InReach && ImGui.IsItemActivated())
                Begin(rings[hovered], mouse, ImGui.IsMouseDown(ImGuiMouseButton.Right) && !ImGui.IsMouseDown(ImGuiMouseButton.Left) ? ImGuiMouseButton.Right : ImGuiMouseButton.Left, mode == 2);
        }

        ImGui.End();
        ImGui.PopStyleVar(3);
    }

    /// <summary> A press begins on a ring: which hand or hands it is for is settled now; what it comes to, when it is let go or held. </summary>
    private void Begin(in Ring ring, Vector2 mouse, ImGuiMouseButton button, bool both)
    {
        var started = new Press { Owner = ring.Owner, Place = ring.Place, Button = button, From = mouse, At = ImGui.GetTime(), Pixels = ring.Pixels };

        // The other side of the same part, for both hands at once: the other buttock, the other shoulder.
        var twin = -1;
        if (both && hasRight && hasLeft)
        {
            var template = ring.Template;
            var owner = ring.Owner;
            var left = ring.Left;
            var place = ring.Place;
            twin = rings.FindIndex(r => ReferenceEquals(r.Owner, owner) && r.Template == template && r.Left != left && r.Place != place && r.InReach);
        }

        if (twin >= 0)
        {
            // Each hand to the side nearer to it, straight or crossed, whichever is the shorter way in all.
            var other = rings[twin];
            var straight = Vector3.Distance(rightShoulder, ring.World) + Vector3.Distance(leftShoulder, other.World);
            var crossed = Vector3.Distance(leftShoulder, ring.World) + Vector3.Distance(rightShoulder, other.World);
            var rightHere = straight <= crossed;
            started.Hands.Add(new Doing(rightHere, ring.Place, ++serial, false));
            started.Hands.Add(new Doing(!rightHere, other.Place, ++serial, true));
        }
        else
        {
            // The left button is the left hand, the right button the right; the other one where that hand is not to be had.
            var right = button == ImGuiMouseButton.Right;
            if (right ? !hasRight : !hasLeft)
                right = !right;
            started.Hands.Add(new Doing(right, ring.Place, ++serial, false));
        }

        press = started;
    }

    /// <summary> Follows a press: held long enough it becomes a hold, which a drag pulls; let go early it is a tap or a slap. </summary>
    private void Follow(Vector2 mouse, Ring? ring)
    {
        if (press == null || mine == null)
            return;

        var deformer = plugin.Deformer;
        var down = ImGui.IsMouseDown(press.Button);
        var moved = mouse - press.From;

        // Where on the place the press began, and which way the mouse went from there, both along the skin.
        var on = Vector2.Zero;
        var way = Vector2.Zero;
        var pull = Vector3.Zero;
        if (ring is { } seen)
        {
            on = Gesture.OnSkin(seen.At, seen.AcrossAt, seen.AlongAt, Step, press.From - seen.At);
            way = Gesture.OnSkin(seen.At, seen.AcrossAt, seen.AlongAt, Step, moved);
            pull = Vector3.Transform(Gesture.InWorld(seen.At, seen.XAt, seen.YAt, seen.ZAt, Step, moved), Quaternion.Conjugate(seen.Frame));
        }

        if (down)
        {
            if (!press.Holding && ImGui.GetTime() - press.At > Gesture.TapWithin && ring is { Grab: true })
            {
                press.Holding = true;
                foreach (var hand in press.Hands)
                    deformer.AskAct(mine, hand.Right, press.Owner, hand.Place, ActKind.Hold, hand.Serial, Mirror(on, hand.Mirrored), 0f, Vector2.Zero, Mirror(pull, hand.Mirrored));
            }
            else if (press.Holding)
            {
                foreach (var hand in press.Hands)
                    deformer.HoldOn(mine, hand.Right, hand.Serial, Mirror(on, hand.Mirrored), Mirror(pull, hand.Mirrored));
            }

            return;
        }

        if (press.Holding)
        {
            EndPress();
            return;
        }

        // Let go before it became a hold: a tap where the mouse stayed, a slap where it was flicked.
        if (ring is { Slap: true })
        {
            var (kind, strength) = Gesture.Flick(moved, press.Pixels);
            foreach (var hand in press.Hands)
                deformer.AskAct(mine, hand.Right, press.Owner, hand.Place, kind, hand.Serial, Mirror(on, hand.Mirrored), strength, kind == ActKind.Slap ? Mirror(way, hand.Mirrored) : Vector2.Zero, Vector3.Zero);
        }

        press = null;
    }

    // The other side of a body is this side in a mirror: what goes toward the body's left here goes toward its right there.
    private static Vector2 Mirror(Vector2 value, bool mirrored) => mirrored ? new Vector2(-value.X, value.Y) : value;

    private static Vector3 Mirror(Vector3 value, bool mirrored) => mirrored ? new Vector3(-value.X, value.Y, value.Z) : value;

    /// <summary> Ends whatever press goes on: a hold lets go. </summary>
    private void EndPress()
    {
        if (press == null)
            return;

        if (press.Holding && mine != null)
        {
            foreach (var hand in press.Hands)
                plugin.Deformer.LetGo(mine, hand.Right, hand.Serial);
        }
        else if (press.Holding)
        {
            // The user's own character is not to be found any more: whatever its hands were asked for ends with it.
            var deformer = plugin.Deformer;
            lock (deformer.Gate)
            {
                if (deformer.LocalName.Length > 0 && deformer.Find(deformer.LocalName) is { } me)
                    deformer.LetGoAll(me);
            }
        }

        press = null;
    }

    /// <summary> Where the places the user may act on are on screen this frame, and what has just landed. </summary>
    private void Collect(bool on)
    {
        rings.Clear();
        mine = null;
        hasRight = hasLeft = false;
        var deformer = plugin.Deformer;
        var config = plugin.Configuration;
        var delta = ImGui.GetIO().DeltaTime;
        lock (deformer.Gate)
        {
            // What landed since the last look gets a flash where it landed.
            var now = Environment.TickCount64;
            var newest = lastMark;
            foreach (var mark in deformer.Marks)
            {
                if (mark.At <= lastMark)
                    continue;

                newest = Math.Max(newest, mark.At);
                if (Plugin.GameGui.WorldToScreen(mark.World, out var where, out var shown) && shown)
                    flashes.Add((where, mark.Strength, 0f));
            }

            lastMark = newest;

            if (!on || !config.Enabled || deformer.LastStepAt == 0 || now - deformer.LastStepAt > StaleAfterMs)
                return;

            var me = deformer.LocalName.Length > 0 ? deformer.Find(deformer.LocalName) : null;
            if (me == null || !me.Present)
                return;

            HandState? right = null, left = null;
            foreach (var hand in me.Runtime.Hands)
            {
                if (!hand.Standard || !hand.Found || !hand.Setup.Enabled)
                    continue;

                if (hand.IsRight)
                    right = hand;
                else
                    left = hand;
            }

            if (right == null && left == null)
                return;

            mine = me;
            (hasRight, hasLeft) = (right != null, left != null);
            rightShoulder = right?.ShoulderPlain ?? default;
            leftShoulder = left?.ShoulderPlain ?? default;

            foreach (var other in deformer.Scene)
            {
                if (ReferenceEquals(other, me) || !other.Present || !deformer.MayLink(me, other))
                    continue;

                foreach (var spot in other.Runtime.Spots)
                {
                    if (!spot.Found || !(spot.Setup.Grab || spot.Setup.Slap))
                        continue;
                    if (spot.Adult && (!config.AdultContent || me.Runtime.NoAdult || other.Runtime.NoAdult))
                        continue;
                    if (!Plugin.GameGui.WorldToScreen(spot.WorldPos, out var at, out var inView) || !inView)
                        continue;

                    LinkEngine.SkinFrame(spot, out var across, out var along);
                    if (!Plugin.GameGui.WorldToScreen(spot.WorldPos + across * Step, out var acrossAt, out _) || !Plugin.GameGui.WorldToScreen(spot.WorldPos + along * Step, out var alongAt, out _)
                        || !Plugin.GameGui.WorldToScreen(spot.WorldPos + Vector3.UnitX * Step, out var xAt, out _) || !Plugin.GameGui.WorldToScreen(spot.WorldPos + Vector3.UnitY * Step, out var yAt, out _)
                        || !Plugin.GameGui.WorldToScreen(spot.WorldPos + Vector3.UnitZ * Step, out var zAt, out _))
                        continue;

                    // About as big on screen as a hand's breadth is there, whichever way the skin is turned.
                    var pixels = Math.Clamp(MathF.Max(Vector2.Distance(at, acrossAt), Vector2.Distance(at, alongAt)) * (0.07f / Step), 10f, 48f);
                    var reach = (right != null && LinkEngine.Reaches(right, spot.WorldPos, 1f)) || (left != null && LinkEngine.Reaches(left, spot.WorldPos, 1f));
                    rings.Add(new Ring(other, spot.Setup.Name, spot.Setup.Template, SoftParts.SideOf(spot.Setup) == "l", at, pixels, spot.WorldPos, spot.FrameRot, reach,
                        spot.Setup.Grab, spot.Setup.Slap, acrossAt, alongAt, xAt, yAt, zAt));
                }
            }
        }

        for (var i = flashes.Count - 1; i >= 0; i--)
        {
            var flash = flashes[i];
            flash.Age += delta;
            if (flash.Age > 0.3f)
                flashes.RemoveAt(i);
            else
                flashes[i] = flash;
        }
    }

    /// <summary> A ring that opens and fades where a slap or a tap has just landed: bigger for a harder one. </summary>
    private void DrawFlashes(ImDrawListPtr list)
    {
        foreach (var (at, strength, age) in flashes)
        {
            var share = age / 0.3f;
            var radius = (10f + 22f * strength) * (0.4f + 0.6f * share);
            var alpha = (uint)(255f * (1f - share));
            list.AddCircle(at, radius, (alpha << 24) | (HotColour & 0x00FFFFFF), 32, 2f + 2f * strength);
        }
    }

    private static void Label(ImDrawListPtr list, Vector2 at, string text)
    {
        list.AddText(at + new Vector2(1f, 1f), Outline, text);
        list.AddText(at, 0xFFFFFFFF, text);
    }
}
