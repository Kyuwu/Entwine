using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> Petting and holding with the mouse. </summary>
internal sealed partial class ActInput
{
    /// <summary> The keys that can switch it on, in the order the settings keep them by. </summary>
    public static readonly string[] KeyNames = ["No key", "Alt", "Ctrl", "Shift"];

    /// <summary> How the rings on the places show, in the order the settings keep them by. </summary>
    public static readonly string[] RingNames = ["Off", "Outline", "Rings"];

    private const float Step = 0.05f;
    private const float Small = 0.01f;
    private const float CatchSize = 30f;
    private const long StaleAfterMs = 250;

    /// <summary> How far a point on the skin is moved toward the mouse in one go, in metres: a few of these a frame keep up with any mouse. </summary>
    private const float SeekMost = 0.06f;

    /// <summary> How far from the mouse a held hand may show, in pixels, before it is looked for anew on whatever allowed skin the mouse is over. </summary>
    private const float HopFrom = 14f;

    /// <summary> How many pixels nearer the mouse a place on the user's own body has to be than one on somebody else. </summary>
    private const float OwnYield = 8f;

    /// <summary> How many times nearer the camera one point has to show than another to count as in front of it (see <see cref="Closeness"/>). </summary>
    private const float NearerBy = 1.04f;

    private const uint RingColour = 0xFFFFC66C;   // blue, as 0xAABBGGRR: a place on somebody else
    private const uint FaintRing = 0x90FFC66C;
    private const uint HotColour = 0xFFB67EFF;    // pink: under the user's own hand
    private const uint HotFill = 0x30B67EFF;
    private const uint HandFill = 0x70B67EFF;
    private const uint Outline = 0xC0000000;
    private const uint FaintOutline = 0x60000000;

    private readonly Plugin plugin;

    /// <summary> One character, with the skin the user's hands may be on: to pet, and to hold. </summary>
    private sealed class Body
    {
        public SceneMember Owner = null!;
        public readonly SkinMap Pat = new(), Hold = new();

        /// <summary> The two are the same skin: every place switched on for the one is switched on for the other. </summary>
        public bool Same;

        /// <summary> The user's own body. </summary>
        public bool Own;
    }

    /// <summary> A point on somebody's skin as it shows under the mouse. </summary>
    private struct Hit
    {
        public bool Found;
        public Body Body;
        public SpotState Spot;
        public SpotState? Twin;
        public Vector2 On;
        public Vector3 World;

        /// <summary> Where it shows, and where the points a little way along the skin from it show: across and along, as "where on the place" counts. </summary>
        public Vector2 At, AcrossAt, AlongAt;

        /// <summary> How many pixels a metre is there. </summary>
        public float Scale;
        public bool InReach;
        public float Score;
    }

    private readonly record struct Ring(Vector2 At, float Pixels, bool InReach, SpotState Spot, Vector2 Across, Vector2 Along);

    private readonly List<Body> bodies = new();
    private int bodyCount;
    private readonly List<Ring> rings = new();
    private readonly List<(Vector2 At, float Strength, float Age)> flashes = new();
    private SceneMember? mine;
    private HandState? rightHand, leftHand;

    /// <summary> This frame the two are the user's feet: a click pets and holds with a foot. </summary>
    private bool withFeet;

    /// <summary> With Auto and no press: the user's feet, for a place only a foot gets to (see <see cref="PickLimbs"/>). </summary>
    private HandState? rightFoot, leftFoot;

    private Hit overPat, overHold;
    private Vector2 handAt;
    private bool handShown;

    /// <summary> One hand of a press: which, and the number its ask goes by. </summary>
    private readonly record struct Doing(bool Right, int Serial, bool Mirrored, float Aside = 0f);

    /// <summary> How far apart from where it was pressed two hands on one place go, each to its own side, in metres along the skin. </summary>
    private const float BothAside = 0.055f;

    private sealed class Press
    {
        public required SceneMember Owner;
        public required ImGuiMouseButton Button;
        public required Vector2 From;
        public required double At;
        public bool Holding;

        /// <summary> Its limbs are feet. </summary>
        public bool Feet;
        public string Place = string.Empty;
        public readonly List<Doing> Hands = new();

        public bool HasPat;
        public SpotState PatSpot = null!;
        public SpotState? PatTwin;
        public Vector2 PatOn, PatAt, PatAcrossAt, PatAlongAt;

        public bool HasHold;
        public SpotState HoldSpot = null!;
        public Vector2 HoldOn;
        public Vector3 Pull;

        public SpotState? TwinSpot;
        public Vector2 TwinOn;
    }

    private Press? press;

    /// <summary> The mouse was over the small window that takes clicks last frame, so a click there is not one on a window of the user's. </summary>
    private bool catcherHovered;

    private readonly List<Doing> arranged = new();
    private long lastMark;
    private static int serial;

    public ActInput(Plugin plugin) => this.plugin = plugin;

    /// <summary> True while the user is typing somewhere, so a held key is part of what they type. </summary>
    public Func<bool> Typing { get; set; } = static () => false;

    /// <summary> It stays on without a key held, until switched off again: by the button on the Touch card, /entwine touch, its key or the server info bar. </summary>
    public bool KeepOn { get; set; }

    /// <summary> What it is doing, in a few words, for the window. </summary>
    public string Status { get; private set; } = string.Empty;

    /// <summary> Switches <see cref="KeepOn"/> over. </summary>
    public string? FlipKeepOn()
    {
        var config = plugin.Configuration;
        if (!KeepOn && !config.Enabled)
            return "Entwine is off. Switch it on first.";

        KeepOn = !KeepOn;
        return null;
    }

    /// <summary> A press under way ends now, and its hands let go: as when everything of Entwine is hidden. </summary>
    public void Stop() => EndPress();

    /// <summary> The game's interface has just been hidden, and the mouse with it: a hold in it stays with Holds stay on, and lets go otherwise. True when it stays. </summary>
    public bool Hidden()
    {
        lock (plugin.Deformer.Gate)
        {
            if (press is { Holding: true } && mine != null && plugin.Configuration.HandsStay)
            {
                Keep();
                return true;
            }
        }

        EndPress();
        return false;
    }

    /// <summary> Once a game frame while nothing is drawn, as with the game's interface hidden: the hands that stay go on staying. </summary>
    public void TickHidden()
    {
        if (kept.Count == 0)
            return;

        lock (plugin.Deformer.Gate)
            KeepUp();
    }

    /// <summary> The key that makes one hold stay, or keeps it from staying, as a name; null while none is set, or it is one of the keys that pet and hold. </summary>
    internal static string? StayKeyName(Configuration config)
        => config.StayKey > 0 && config.StayKey < KeyNames.Length && config.StayKey != config.ActKey && config.StayKey != config.ActBothKey ? KeyNames[config.StayKey] : null;

    /// <summary> True when a hold let go just now stays where it is: as the Holds stay switch has it, or the other way round while its key is held. </summary>
    private bool Stays() => plugin.Configuration.HandsStay != StayKeyHeld();

    private bool StayKeyHeld()
    {
        var config = plugin.Configuration;
        return StayKeyName(config) != null && KeyDown(config.StayKey);
    }

    /// <summary> Whether one of the keys a setting can name is down: 1 Alt, 2 Ctrl, 3 Shift. </summary>
    private static bool KeyDown(int key)
    {
        var io = ImGui.GetIO();
        return key switch { 1 => io.KeyAlt, 2 => io.KeyCtrl, 3 => io.KeyShift, _ => false };
    }

    /// <summary> A hold that stays after the button is let go: asked for anew every frame, as while the button was down. </summary>
    internal sealed class KeptHold
    {
        /// <summary> Whose body it is on, by name: the user's own for a hold on themselves. </summary>
        public required string Owner;
        public required string Place;
        public required bool Right, Feet, Own;
        public required Vector2 On;
        public int Serial;

        /// <summary> The hand is there this frame; otherwise it waits until it can go there again. </summary>
        public bool Running;
        public double RetryAt;
    }

    private readonly List<KeptHold> kept = new();

    /// <summary> Whose holds these are, by name: another character logged in has none of them. </summary>
    private string keptBy = string.Empty;

    /// <summary> The holds that stay, in the order they were let go. </summary>
    internal IReadOnlyList<KeptHold> Kept => kept;

    /// <summary> A hold that stays in words: "Right hand on Mira's left shoulder". </summary>
    internal static string KeptWords(KeptHold hold)
        => $"{(hold.Right ? "Right" : "Left")} {(hold.Feet ? "foot" : "hand")} on {Whose(hold.Own ? null : hold.Owner, hold.Place)}";

    /// <summary> Takes a hand or foot that stays off: it lets go and comes back. </summary>
    internal void Lift(KeptHold hold)
    {
        if (!kept.Remove(hold))
            return;

        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            if (deformer.LocalName.Length > 0 && deformer.Find(deformer.LocalName) is { } me)
                deformer.LetGo(me, hold.Right, hold.Serial, hold.Feet);
        }
    }

    /// <summary> Takes every hand and foot that stays off. </summary>
    internal int LiftAll()
    {
        var count = kept.Count;
        while (kept.Count > 0)
            Lift(kept[^1]);
        return count;
    }

    /// <summary> The hold being let go stays: from now on it is asked for without the mouse. One hold to a hand: an older one of the same hand ends. </summary>
    private void Keep()
    {
        if (press == null || mine == null)
            return;

        keptBy = mine.Name;
        foreach (var doing in press.Hands)
        {
            var (place, on) = doing.Mirrored ? (press.TwinSpot!, press.TwinOn) : (press.HoldSpot, press.HoldOn + new Vector2(doing.Aside, 0f));
            kept.RemoveAll(old => old.Right == doing.Right && old.Feet == press.Feet);
            kept.Add(new KeptHold
            {
                Owner = press.Owner.Name, Place = place.Setup.Name, Right = doing.Right, Feet = press.Feet, Own = ReferenceEquals(press.Owner, mine),
                On = on, Serial = doing.Serial, Running = true,
            });
        }

        ClearPins();
        press = null;
    }

    /// <summary> The hold being let go does not stay: its hands are free, also one that stayed somewhere before. </summary>
    private void Free()
    {
        if (press == null)
            return;

        kept.RemoveAll(old => old.Feet == press.Feet && press.Hands.Exists(doing => doing.Right == old.Right));
        ClearPins();
    }

    /// <summary> A hand of the press that was placed the older way, by dragging it, is no longer: the hold has it now. </summary>
    private void ClearPins()
    {
        if (press == null || mine == null || press.Feet)
            return;

        var freed = false;
        foreach (var doing in press.Hands)
        {
            if (mine.Runtime.Hands.Find(h => h.Standard && h.IsRight == doing.Right)?.Setup is not { PinTo.Length: > 0 } hand)
                continue;

            (hand.PinTo, hand.PinSpot, hand.PinAdult, hand.PinAcross, hand.PinAlong) = (string.Empty, string.Empty, false, 0f, 0f);
            freed = true;
        }

        if (freed)
            plugin.Configuration.Save();
    }

    /// <summary> Asks for every hold that stays once more, with the scene's gate held. One the engine ended, as out of reach, is tried again until it can be. </summary>
    private void KeepUp()
    {
        if (kept.Count == 0)
            return;

        var deformer = plugin.Deformer;
        if (deformer.LocalName.Length > 0 && deformer.LocalName != keptBy)
        {
            kept.Clear();
            return;
        }

        if (HandsOff())
        {
            foreach (var hold in kept)
                hold.Running = false;
            return;
        }

        var me = deformer.LocalName.Length > 0 ? deformer.Find(deformer.LocalName) : null;
        // The computer's clock, not the draw pass's: this goes on while nothing is drawn.
        var now = Environment.TickCount64 / 1000.0;
        foreach (var hold in kept)
        {
            hold.Running = false;
            if (me == null || (press != null && press.Feet == hold.Feet && press.Hands.Exists(doing => doing.Right == hold.Right)))
                continue;

            var hand = (hold.Feet ? me.Runtime.Feet : me.Runtime.Hands).Find(h => (hold.Feet ? h.Foot : h.Standard) && h.IsRight == hold.Right);
            if (hand == null || deformer.Find(hold.Owner) is not { } owner)
                continue;

            // A pet with the same hand in between: the hold waits for it, and goes on after.
            if ((hand.Act is { } other && other.Serial != hold.Serial && other.Phase != ActPhase.Return) || (hand.Asked is { } asked && asked.Serial != hold.Serial))
                continue;

            hold.Running = hand.Act is { Phase: not ActPhase.Return } act && act.Serial == hold.Serial;
            if (!hold.Running && hand.ActSerial == hold.Serial)
            {
                if (hand.Act != null || now < hold.RetryAt)
                    continue;

                (hold.Serial, hold.RetryAt) = (++serial, now + 1.0);
            }

            deformer.AskAct(me, hold.Right, owner, hold.Place, ActKind.Hold, hold.Serial, hold.On, 0f, Vector2.Zero, Vector3.Zero, foot: hold.Feet);
        }
    }

    /// <summary> Every hand of the user's own character is switched off, as by the switch in the Touch card's title: the mouse pets and holds nobody. </summary>
    private bool HandsOff()
    {
        var name = plugin.Deformer.LocalName;
        return name.Length > 0 && plugin.Configuration.SetupFor(name).Hands is { Count: > 0 } hands && hands.TrueForAll(static hand => !hand.Enabled);
    }

    /// <summary> 0 while off, 1 for one hand, 2 for both hands. </summary>
    private int Mode()
    {
        if (HandsOff())
            return 0;

        var config = plugin.Configuration;
        if (!config.Enabled || plugin.Placer.Active || Plugin.Condition[ConditionFlag.InCombat] || Typing())
            return 0;

        if (KeyDown(config.ActBothKey))
            return 2;
        if (KeyDown(config.ActKey))
            return 1;

        return KeepOn ? 1 : 0;
    }

    /// <summary> Every frame, from the overlay, before the windows. </summary>
    public void DrawOverlay()
    {
        var mode = Mode();
        var mouse = ImGui.GetMousePos();
        if (mode != 0 && press == null && ImGui.IsMouseClicked(ImGuiMouseButton.Middle) && (catcherHovered || !ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow)))
            plugin.FlipFeet(inChat: false, by: "the middle mouse button");

        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            Collect(mode != 0);
            KeepUp();
            (overPat, overHold) = (default, default);
            handShown = false;
            if (mode != 0 && mine != null)
            {
                if (press == null)
                {
                    overPat = Probe(hold: false, mouse);
                    overHold = overPat.Found && overPat.Body.Same && !overPat.Body.Own ? overPat : Probe(hold: true, mouse);

                    if (overPat.Found && overHold.Found && overPat.Body.Own != overHold.Body.Own)
                    {
                        var patOwn = overPat.Body.Own;
                        var (own, other) = patOwn ? (overPat, overHold) : (overHold, overPat);
                        var ownSeen = InFront(own, other, own) is { Found: true, Body.Own: true };
                        if (ownSeen == patOwn)
                            overHold = default;
                        else
                            overPat = default;
                    }

                    PickLimbs();
                }
                else
                {
                    Follow(mouse);
                }
            }
        }

        var list = ImGui.GetBackgroundDrawList();
        DrawFlashes(list);
        if (mode == 0 || mine == null)
        {
            catcherHovered = false;
            EndPress();
            Status = string.Empty;
            if (mode != 0 && withFeet)
                FootMark(list, mouse + new Vector2(14f, 6f), FaintRing);
            return;
        }

        var over = overPat.Found ? overPat : overHold;
        var outlined = plugin.Configuration.ActRings == 1;
        DrawRings(list, over.Found ? over.Spot : press?.HoldSpot ?? press?.PatSpot, !over.Found || over.InReach);
        if (press == null && over.Found)
        {
            var size = outlined ? 3f : Math.Clamp(over.Scale * 0.03f, 5f, 16f);
            var colour = over.InReach ? HotColour : FaintRing;
            if (outlined)
            {
                if (!over.Spot.IsShaft)
                    DrawOval(list, over.At, (over.AcrossAt - over.At) / Small, (over.AlongAt - over.At) / Small, OutlineHand, over.InReach ? OutlineHot : OutlineFar);
                list.AddCircleFilled(over.At, size, over.InReach ? OutlineHot : OutlineFar, 12);
            }
            else
            {
                if (over.InReach)
                    list.AddCircleFilled(over.At, size, HotFill, 24);
                list.AddCircle(over.At, size, Outline, 24, 4f);
                list.AddCircle(over.At, size, colour, 24, 2f);
            }

            var labelAt = over.At + new Vector2(size + 8f, -9f);
            if (withFeet)
                labelAt.X += FootMark(list, labelAt, over.InReach ? HotColour : FaintRing) + 5f;
            Label(list, labelAt, Words(over.Body.Own ? null : over.Spot.Owner.Label, over.Spot.Setup.Name, over.InReach, overPat.Found, overHold.Found, mode == 2, over.Spot.IsShaft, withFeet));
        }
        else if (handShown)
        {
            list.AddCircleFilled(handAt, 7f, HandFill, 20);
            list.AddCircle(handAt, 7f, Outline, 20, 3.5f);
            list.AddCircle(handAt, 7f, HotColour, 20, 2f);
            if (withFeet)
                FootMark(list, handAt + new Vector2(13f, -9f), HotColour);
            else if (press is { Holding: true })
                Label(list, handAt + new Vector2(13f, -9f), StayWords(Stays(), StayKeyName(plugin.Configuration), StayKeyHeld()));
        }
        else if (withFeet && press == null)
        {
            FootMark(list, mouse + new Vector2(14f, 6f), RingColour);
        }

        DrawCatcher(mouse, over, mode);
        Status = press is { Holding: true } ? $"holding {Whose(ReferenceEquals(press.Owner, mine) ? null : press.Owner.Name, press.Place)}"
            : bodyCount == 0 || rings.Count == 0 ? "nobody near allows it" : string.Empty;
    }

    /// <summary> What is said beside a hand that holds: what letting go does now, and what its key would make of it. </summary>
    internal static string StayWords(bool stays, string? key, bool keyHeld)
        => keyHeld ? stays ? "stays when you let go" : "lets go when you do"
            : stays ? key != null ? $"stays when you let go ({key}: lets go)" : "stays when you let go"
            : key != null ? $"{key}: stays when you let go" : string.Empty;

    /// <summary> Somebody's place in words, "Mira's left shoulder"; with nobody named, the user's own: "your own belly". </summary>
    private static string Whose(string? who, string place) => who == null ? $"your own {place.ToLowerInvariant()}" : $"{who}'s {place.ToLowerInvariant()}";

    internal static string Words(string? who, string place, bool inReach, bool pat, bool hold, bool both, bool shaft = false, bool feet = false)
    {
        var whose = Whose(who, place);
        if (!inReach)
            return who == null ? $"{whose}: too far" : feet ? $"{whose}: too far for your foot, get closer" : $"{whose}: too far, step closer";

        var pet = shaft ? "stroke" : "pet";
        var what = pat && hold ? $"click to {pet}, hold the button to hold" : pat ? $"click to {pet}" : "hold the button to hold";
        return both ? $"{whose}: {what}, with both {(feet ? "feet" : "hands")}" : feet ? $"{whose}: {what}, with your foot" : $"{whose}: {what}";
    }

    private static bool Shows(Vector3 world, out Vector2 at) => Plugin.GameGui.WorldToScreen(world, out at, out var inView) && inView;

    /// <summary> A point on the skin and how the skin there shows on screen: the point itself, and the points a little way from it across and along, as "where on the place" counts. </summary>
    private static bool Seen(SkinMap map, int node, Vector2 on, out Vector3 world, out Vector2 at, out Vector2 acrossAt, out Vector2 alongAt, out Vector3 across, out Vector3 along)
    {
        (world, at, acrossAt, alongAt, across, along) = (default, default, default, default, default, default);
        if (map.At(node, on) is not { } here)
            return false;

        world = here.At;
        (across, along) = (map.Slope(node, on, Vector2.UnitX), map.Slope(node, on, Vector2.UnitY));
        var (one, two) = (across * Small, along * Small);
        return Shows(world, out at) && Plugin.GameGui.WorldToScreen(world + one, out acrossAt, out _) && Plugin.GameGui.WorldToScreen(world + two, out alongAt, out _);
    }

    /// <summary> Moves a point on the skin toward where it shows under the mouse, for as far as the allowed skin goes, naming it from the place nearest to it as it goes. </summary>
    private static bool Seek(SkinMap map, ref int node, ref Vector2 on, Vector2 mouse, int rounds, out Vector3 beyond, out float miss)
    {
        (beyond, miss) = (Vector3.Zero, float.MaxValue);
        for (var round = 0; round <= rounds; round++)
        {
            if (!Seen(map, node, on, out _, out var at, out var acrossAt, out var alongAt, out var across, out var along))
                return false;

            miss = Vector2.Distance(mouse, at);
            var move = Gesture.OnSkin(at, acrossAt, alongAt, Small, mouse - at);
            if (round == rounds)
            {
                map.Clamp(node, on + move, out var over);
                if (over.LengthSquared() > 1e-8f)
                    beyond = across * over.X + along * over.Y;
                break;
            }

            if (move == Vector2.Zero)
                continue;

            var length = move.Length();
            if (length > SeekMost)
                move *= SeekMost / length;

            on = map.Clamp(node, on + move, out _);
            (node, on) = map.Nearest(node, on);
        }

        var far = beyond.Length();
        if (far > Gesture.PullMost)
            beyond *= Gesture.PullMost / far;
        return true;
    }

    /// <summary> The point of one body's skin that shows under the mouse, on a map of the places a hand may be on: the place, where on it, where that is, and how well it fits (less is better). For placing a hand; a hold and a pet go by <see cref="Probe"/>. </summary>
    internal static bool Under(SkinMap map, Vector2 mouse, out SpotState spot, out Vector2 on, out Vector3 world, out Vector2 at, out float score)
    {
        (spot, on, world, at, score) = (null!, default, default, default, float.MaxValue);
        for (var start = 0; start < map.Count; start++)
        {
            var place = map.Nodes[start];
            if (place.Spot.IsShaft || !Shows(place.At, out var middle) || !Plugin.GameGui.WorldToScreen(place.At + place.Across * Small, out var acrossAt, out _)
                || !Plugin.GameGui.WorldToScreen(place.At + place.Along * Small, out var alongAt, out _))
                continue;

            var (one, two) = (acrossAt - middle, alongAt - middle);
            var scale = MathF.Max(one.Length(), two.Length()) / Small;
            if (Vector2.Distance(mouse, middle) > (place.Radius + SkinMap.OnMost) * scale)
                continue;

            var guess = Gesture.OnSkin(middle, acrossAt, alongAt, Small, mouse - middle);
            if (guess.Length() is var far and > SkinMap.OnMost)
                guess *= SkinMap.OnMost / far;

            var (node, there) = map.Nearest(start, map.Clamp(start, guess, out _));
            if (!Seek(map, ref node, ref there, mouse, 3, out _, out var miss) || miss > MathF.Max(5f, 0.012f * scale)
                || !Seen(map, node, there, out var point, out var shown, out var acrossShown, out var alongShown, out _, out _))
                continue;

            (one, two) = (acrossShown - shown, alongShown - shown);
            var size = one.Length() * two.Length();
            var facing = size > 1e-6f ? -(one.X * two.Y - one.Y * two.X) / size : 0f;
            if (facing < -0.2f || miss - 3f * facing >= score)
                continue;

            (spot, on, world, at, score) = (map.Nodes[node].Spot, there, point, shown, miss - 3f * facing);
        }

        return score < float.MaxValue;
    }

    /// <summary> The point on anybody's allowed skin that shows under the mouse, to hold or to pet; the one that faces the user most where two overlap. </summary>
    private const float BallsFirst = 6f;

    private Hit Probe(bool hold, Vector2 mouse, Body? only = null)
    {
        Hit other = default, own = default, cover = default;
        for (var b = 0; b < bodyCount; b++)
        {
            var body = bodies[b];
            if (only != null && !ReferenceEquals(body, only))
                continue;

            ref var best = ref body.Own ? ref own : ref other;
            var yield = body.Own ? OwnYield : 0f;
            var map = hold ? body.Hold : body.Pat;
            for (var start = 0; start < map.Count; start++)
            {
                var place = map.Nodes[start];
                if (place.Spot.IsShaft)
                    continue;
                if (!Shows(place.At, out var at) || !Plugin.GameGui.WorldToScreen(place.At + place.Across * Small, out var acrossAt, out _)
                    || !Plugin.GameGui.WorldToScreen(place.At + place.Along * Small, out var alongAt, out _))
                    continue;

                var (one, two) = (acrossAt - at, alongAt - at);
                var scale = MathF.Max(one.Length(), two.Length()) / Small;
                var away = Vector2.Distance(mouse, at);
                if (away > (place.Radius + SkinMap.OnMost) * scale)
                    continue;

                var size = one.Length() * two.Length();
                var turn = size > 1e-6f ? (one.X * two.Y - one.Y * two.X) / size : 0f;
                if (turn > 0.2f)
                    continue;

                var (node, on) = (start, Vector2.Zero);
                float miss;
                if (MathF.Abs(turn) <= 0.06f)
                {
                    miss = away;
                    if (miss > MathF.Max(place.Radius * scale * 0.6f, 10f))
                        continue;
                }
                else
                {
                    var guess = Gesture.OnSkin(at, acrossAt, alongAt, Small, mouse - at);
                    var far = guess.Length();
                    if (far > SkinMap.OnMost)
                        guess *= SkinMap.OnMost / far;

                    (node, on) = map.Nearest(start, map.Clamp(start, guess, out _));
                    if (!Seek(map, ref node, ref on, mouse, 3, out _, out miss) || miss > MathF.Max(5f, 0.012f * scale))
                        continue;
                }

                if (!Seen(map, node, on, out var world, out var shown, out var acrossShown, out var alongShown, out _, out _))
                    continue;

                (one, two) = (acrossShown - shown, alongShown - shown);
                size = one.Length() * two.Length();
                var facing = size > 1e-6f ? -(one.X * two.Y - one.Y * two.X) / size : 0f;
                if (facing < -0.2f)
                    continue;

                var spot = map.Nodes[node].Spot;
                var score = miss - 3f * facing + yield - (spot.Facts.Balls ? BallsFirst : 0f);
                if (body.Own && (!cover.Found || score < cover.Score))
                    cover = new Hit { Found = true, Body = body, Spot = spot, World = world, Score = score };
                if (best.Found && score >= best.Score)
                    continue;

                var twin = map.Twin(node);
                var inReach = Reach(body, spot, world, 1f);
                if (body.Own && !inReach)
                    continue;

                best = new Hit
                {
                    Found = true, Body = body, Spot = spot, Twin = twin >= 0 ? map.Nodes[twin].Spot : null, On = on, World = world,
                    At = shown, AcrossAt = acrossShown, AlongAt = alongShown, Scale = MathF.Max(one.Length(), two.Length()) / Small,
                    InReach = inReach, Score = score,
                };
            }

            ProbeShafts(body, map, mouse, yield, ref best, ref cover);
        }

        return InFront(own, other, cover);
    }

    /// <summary> Of the best place under the mouse on the user's own body (where a hand of its own gets) and the best on somebody else, the one the user sees: the one nearer the camera. </summary>
    private static Hit InFront(in Hit own, in Hit other, in Hit cover)
    {
        if (!other.Found || (cover.Found && Nearer(cover.World, other.World) > 0))
            return own;
        if (!own.Found)
            return other;

        var nearer = Nearer(own.World, other.World);
        return nearer > 0 || (nearer == 0 && own.Score < other.Score) ? own : other;
    }

    /// <summary> 1 where <paramref name="a"/> is clearly nearer the camera than <paramref name="b"/>, -1 where <paramref name="b"/> is, 0 where the screen does not tell. </summary>
    private static int Nearer(Vector3 a, Vector3 b)
    {
        var (near, far) = (Closeness(a), Closeness(b));
        if (!(near > 0f) || !(far > 0f))
            return 0;

        return near > far * NearerBy ? 1 : far > near * NearerBy ? -1 : 0;
    }

    /// <summary> How near the camera a point is, as the screen shows it: how many pixels a metre is there. </summary>
    private static float Closeness(Vector3 world)
    {
        if (!Shows(world, out var at) || !Plugin.GameGui.WorldToScreen(world + Vector3.UnitX * Small, out var x, out _)
            || !Plugin.GameGui.WorldToScreen(world + Vector3.UnitY * Small, out var y, out _) || !Plugin.GameGui.WorldToScreen(world + Vector3.UnitZ * Small, out var z, out _))
            return 0f;

        var across = new Vector3(x.X - at.X, y.X - at.X, z.X - at.X);
        var down = new Vector3(x.Y - at.Y, y.Y - at.Y, z.Y - at.Y);
        var square = Vector3.Cross(across, down).Length() / (Small * Small);
        return float.IsFinite(square) ? MathF.Sqrt(square) : 0f;
    }

    /// <summary> True when one of the user's hands gets to a point of a place on a body. </summary>
    private bool Reach(Body body, SpotState spot, Vector3 world, float margin)
        => (rightHand != null && Gets(rightHand, body, spot, world, margin)) || (leftHand != null && Gets(leftHand, body, spot, world, margin));

    /// <summary> With Auto, for the place under the mouse: a hand where one gets there without leaning over, else a foot where one gets there and the body allows feet, else a hand, leaning. </summary>
    private void PickLimbs()
    {
        var over = overPat.Found ? overPat : overHold;
        if ((rightFoot == null && leftFoot == null) || !over.Found || over.Body.Own || !over.Body.Owner.Runtime.Setup.FeetToo)
            return;
        if ((rightHand != null && LinkEngine.Reaches(rightHand, over.World, 1f, lean: false)) || (leftHand != null && LinkEngine.Reaches(leftHand, over.World, 1f, lean: false)))
            return;

        var hands = (rightHand, leftHand);
        (rightHand, leftHand) = (rightFoot, leftFoot);
        if (!InReach(over))
        {
            (rightHand, leftHand) = hands;
            return;
        }

        withFeet = true;
        if (overPat.Found)
            overPat.InReach = InReach(overPat);
        if (overHold.Found)
            overHold.InReach = InReach(overHold);
    }

    /// <summary> True when the two this frame get to a place found under the mouse: a shaft on somebody else as far as its middle too (see ProbeShafts). </summary>
    private bool InReach(in Hit hit)
        => Reach(hit.Body, hit.Spot, hit.World, 1f) && (hit.Body.Own || !hit.Spot.IsShaft
                                                       || Reach(hit.Body, hit.Spot, LinkEngine.ShaftAt(hit.Spot, MathF.Min(hit.Spot.ShaftOutside, hit.Spot.ShaftLength) * 0.5f).At, 1f));

    /// <summary> With Auto: true when a foot gets to a point of a place on somebody who allows feet. </summary>
    private bool FootReach(Body body, SpotState spot, Vector3 world)
        => !body.Own && body.Owner.Runtime.Setup.FeetToo && ((rightFoot != null && Gets(rightFoot, body, spot, world, 1f)) || (leftFoot != null && Gets(leftFoot, body, spot, world, 1f)));

    /// <summary> True when a place on the user's own body is one a hand of its own may go to at all, wherever on it (see LinkEngine.SelfWhyNot). </summary>
    private bool OwnPlace(SpotState spot)
        => (rightHand != null && LinkEngine.SelfWhyNot(rightHand, spot, keep: false) == null) || (leftHand != null && LinkEngine.SelfWhyNot(leftHand, spot, keep: false) == null);

    /// <summary> True when this hand gets to a point of a place on a body: on somebody else's as <see cref="LinkEngine.Reaches"/> has it, and a foot to the place's middle too, as the act is let in by. </summary>
    private static bool Gets(HandState hand, Body body, SpotState spot, Vector3 world, float margin, bool both = false)
        => body.Own ? LinkEngine.ReachesOwn(hand, spot, world, margin)
            : LinkEngine.Reaches(hand, world, margin, both) && (!hand.Foot || LinkEngine.Reaches(hand, spot.WorldPos, margin, both));

    /// <summary> True when a place on somebody else is on the far side of their body from a hand, where it is not let go to. </summary>
    private static bool FarSide(HandState hand, Body body, SpotState spot) => !body.Own && spot.Found && hand.Found && LinkEngine.FarSideOf(spot, hand);

    private Body? BodyOf(SceneMember owner)
    {
        for (var b = 0; b < bodyCount; b++)
        {
            if (ReferenceEquals(bodies[b].Owner, owner))
                return bodies[b];
        }

        return null;
    }

    /// <summary> A small invisible window under the mouse where there is something to take: on allowed skin within reach, or anywhere while a press goes on. </summary>
    private void DrawCatcher(Vector2 mouse, in Hit over, int mode)
    {
        var take = press != null || (over.Found && over.InReach);
        var at = take ? mouse - new Vector2(CatchSize * 0.5f) : new Vector2(-1000f, -1000f);
        ImGui.SetNextWindowPos(at);
        ImGui.SetNextWindowSize(new Vector2(CatchSize));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, new Vector2(4f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings
                                       | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoFocusOnAppearing
                                       | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoNav;
        catcherHovered = false;
        if (ImGui.Begin("##EntwineActs", flags))
        {
            catcherHovered = ImGui.IsWindowHovered();
            ImGui.InvisibleButton("##act", new Vector2(CatchSize), ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight);
            if (press == null && over.Found && over.InReach && ImGui.IsItemActivated())
                Begin(mouse, ImGui.IsMouseDown(ImGuiMouseButton.Right) && !ImGui.IsMouseDown(ImGuiMouseButton.Left) ? ImGuiMouseButton.Right : ImGuiMouseButton.Left, mode == 2);
        }

        ImGui.End();
        ImGui.PopStyleVar(3);
    }

    /// <summary> A press begins on allowed skin: where, and which hand or hands it is for, is settled now; what it comes to, when it is let go or held. </summary>
    private void Begin(Vector2 mouse, ImGuiMouseButton button, bool both)
    {
        var (pat, hold) = (overPat, overHold);
        var over = pat.Found ? pat : hold;
        var started = new Press
        {
            Owner = over.Body.Owner, Button = button, From = mouse, At = ImGui.GetTime(), Place = over.Spot.Setup.Name, Feet = withFeet,
            HasPat = pat.Found && pat.InReach && ReferenceEquals(pat.Body, over.Body),
            HasHold = hold.Found && hold.InReach && ReferenceEquals(hold.Body, over.Body),
        };

        if (started.HasPat)
            (started.PatSpot, started.PatTwin, started.PatOn, started.PatAt, started.PatAcrossAt, started.PatAlongAt) = (pat.Spot, pat.Twin, pat.On, pat.At, pat.AcrossAt, pat.AlongAt);
        if (started.HasHold)
            (started.HoldSpot, started.TwinSpot, started.HoldOn, started.TwinOn) = (hold.Spot, hold.Twin, hold.On, Mirror(hold.On, true));

        if (both && TwoOnShaft(started, over))
        {
            press = started;
            return;
        }

        var twin = both && rightHand != null && leftHand != null && (!started.HasPat || started.PatTwin != null) && (!started.HasHold || started.TwinSpot != null)
            ? started.PatTwin ?? started.TwinSpot
            : null;
        var body = over.Body;
        if (twin != null && twin.Found && Reach(body, twin, twin.WorldPos, 1f))
        {
            var rightHere = RightHere(body, over.Spot, over.World, twin);
            started.Hands.Add(new Doing(rightHere, ++serial, false));
            started.Hands.Add(new Doing(!rightHere, ++serial, true));
        }
        else if (both && rightHand != null && leftHand != null && !over.Spot.IsShaft
                 && Gets(rightHand, body, over.Spot, over.World, 1f, both: true) && Gets(leftHand, body, over.Spot, over.World, 1f, both: true))
        {
            var rightIs = RightAside(over.Spot);
            started.Hands.Add(new Doing(true, ++serial, false, rightIs * BothAside));
            started.Hands.Add(new Doing(false, ++serial, false, -rightIs * BothAside));
        }
        else
        {
            var right = button == ImGuiMouseButton.Right;
            var (wanted, other) = right ? (rightHand, leftHand) : (leftHand, rightHand);

            // The other hand where the one asked for does not get there, or gets there only by folding its arm too far (too near its own shoulder):
            // then its body leans away instead, if the other does not fit either (LinkEngine.TooNear).
            bool GetsThere(HandState hand) => Gets(hand, body, over.Spot, over.World, 1f) && !FarSide(hand, body, over.Spot);
            bool Fits(HandState hand) => GetsThere(hand) && (body.Own || !LinkEngine.TooNear(hand, over.World));
            if (wanted == null || (other != null && ((!GetsThere(wanted) && GetsThere(other)) || (!Fits(wanted) && Fits(other)))))
                right = !right;
            started.Hands.Add(new Doing(right, ++serial, false));
        }

        press = started;
    }

    /// <summary> With both hands at a part's two sides: true where the right hand is the one for this side, the left for the other. </summary>
    private bool RightHere(Body body, SpotState here, Vector3 at, SpotState other)
    {
        var (right, left) = (rightHand!.ShoulderPlain, leftHand!.ShoulderPlain);
        var aside = Vector3.Dot(at - other.WorldPos, right - left);
        var size = Vector3.Distance(at, other.WorldPos) * Vector3.Distance(right, left);
        if (MathF.Abs(aside) > SideOn * size)
            return aside > 0f;

        var rightHere = Vector3.Distance(right, at) + Vector3.Distance(left, other.WorldPos) <= Vector3.Distance(left, at) + Vector3.Distance(right, other.WorldPos);
        bool Goes(bool both) => Gets(rightHand, body, here, at, 1f, both) && Gets(leftHand, body, other, other.WorldPos, 1f, both);
        bool OtherGoes(bool both) => Gets(leftHand, body, here, at, 1f, both) && Gets(rightHand, body, other, other.WorldPos, 1f, both);
        var (goes, otherGoes) = (Goes(false), OtherGoes(false));
        if (goes == otherGoes)
            (goes, otherGoes) = (Goes(true), OtherGoes(true));
        return goes != otherGoes ? goes : rightHere;
    }

    /// <summary> The two sides of a part count as side-on to the user below this share of how far apart they could show: about 17 degrees. </summary>
    private const float SideOn = 0.3f;

    /// <summary> With both hands side by side on a place that has no other side: 1 where the right hand's side is the way its skin goes across, -1 where it is the other way. </summary>
    private float RightAside(SpotState spot)
    {
        LinkEngine.SkinFrame(spot, out var across, out _);
        return Vector3.Dot(across, rightHand!.ShoulderPlain - leftHand!.ShoulderPlain) >= 0f ? 1f : -1f;
    }

    /// <summary> Both hands of a hold as they go when the hand at the mouse comes to another place. </summary>
    private void Arrange(List<Doing> hands, Body body, SkinMap map, int node, Vector3 at)
    {
        if (hands.Count != 2 || rightHand == null || leftHand == null)
            return;

        var spot = map.Nodes[node].Spot;
        var twin = map.Twin(node);
        var rightHere = twin >= 0 && RightHere(body, spot, at, map.Nodes[twin].Spot);
        var rightIs = twin >= 0 ? 0f : RightAside(spot);
        for (var i = 0; i < hands.Count; i++)
        {
            var hand = hands[i];
            hands[i] = twin >= 0 ? hand with { Mirrored = hand.Right != rightHere, Aside = 0f } : hand with { Mirrored = false, Aside = (hand.Right ? rightIs : -rightIs) * BothAside };
        }

        if (hands[0].Mirrored)
            (hands[0], hands[1]) = (hands[1], hands[0]);
    }

    /// <summary> Follows a press, with the scene's gate held: held long enough it becomes a hold, whose hand goes with the mouse; let go early it is a pet. </summary>
    private void Follow(Vector2 mouse)
    {
        if (press == null || mine == null)
            return;

        var deformer = plugin.Deformer;
        var down = ImGui.IsMouseDown(press.Button);
        var moved = mouse - press.From;
        var held = ImGui.GetTime() - press.At;
        if (down)
        {
            if (!press.Holding && held > Gesture.TapWithin && press.HasHold)
            {
                if (!MoveHold(mouse))
                    return;

                press.Holding = true;
                foreach (var hand in press.Hands)
                {
                    var (place, on) = hand.Mirrored ? (press.TwinSpot!, press.TwinOn) : (press.HoldSpot, press.HoldOn + new Vector2(hand.Aside, 0f));
                    deformer.AskAct(mine, hand.Right, press.Owner, place.Setup.Name, ActKind.Hold, hand.Serial, on, 0f, Vector2.Zero, Mirror(press.Pull, hand.Mirrored), foot: press.Feet);
                }
            }
            else if (press.Holding)
            {
                if (!MoveHold(mouse))
                {
                    EndPress();
                    return;
                }

                foreach (var hand in press.Hands)
                {
                    var (place, on) = hand.Mirrored ? (press.TwinSpot!, press.TwinOn) : (press.HoldSpot, press.HoldOn + new Vector2(hand.Aside, 0f));
                    deformer.HoldOn(mine, hand.Right, hand.Serial, on, Mirror(press.Pull, hand.Mirrored), place.Setup.Name, press.Feet);
                }
            }

            return;
        }

        if (press.Holding)
        {
            if (Stays())
            {
                Keep();
                return;
            }

            Free();
            EndPress();
            return;
        }

        if (press.HasPat)
        {
            var (kind, strength, strokes) = Gesture.Quick((float)held);
            var way = moved.Length() >= Gesture.WayFrom ? Gesture.OnSkin(press.PatAt, press.PatAcrossAt, press.PatAlongAt, Small, moved) : Vector2.Zero;
            foreach (var hand in press.Hands)
            {
                var place = hand.Mirrored ? press.PatTwin! : press.PatSpot;
                deformer.AskAct(mine, hand.Right, press.Owner, place.Setup.Name, kind, hand.Serial, Mirror(press.PatOn, hand.Mirrored) + new Vector2(hand.Aside, 0f), strength, Mirror(way, hand.Mirrored), Vector3.Zero, strokes, press.Feet);
            }
        }

        press = null;
    }

    /// <summary> Moves the held hand to where the mouse is on the skin, for as far as the allowed skin and the arm go. </summary>
    private bool MoveHold(Vector2 mouse)
    {
        if (press == null || BodyOf(press.Owner) is not { } body)
            return false;

        var map = body.Hold;
        var node = map.IndexOf(press.HoldSpot);
        if (node < 0)
            return false;
        if (press.HoldSpot.IsShaft)
            return MoveShaftHold(body, mouse);

        var on = press.HoldOn;
        var pull = Vector3.Zero;
        var sought = Seek(map, ref node, ref on, mouse, 3, out var beyond, out var miss);

        if ((!sought || miss > HopFrom) && Probe(hold: true, mouse, body) is { Found: true } other && map.IndexOf(other.Spot) is var hopped and >= 0
            && !(other.Spot.IsShaft && press.Hands.Count > 1))
            (node, on, beyond, sought) = (hopped, other.On, Vector3.Zero, true);

        if (sought && map.At(node, on) is { } there)
        {
            var hands = press.Hands;
            if (hands.Count > 1 && !ReferenceEquals(map.Nodes[node].Spot, press.HoldSpot))
            {
                arranged.Clear();
                arranged.AddRange(hands);
                Arrange(arranged, body, map, node, there.At);
                hands = arranged;
            }

            var hand = hands[0].Right ? rightHand : leftHand;
            if (hand == null || Gets(hand, body, map.Nodes[node].Spot, there.At, 1.05f, both: hands.Count > 1))
            {
                if (!ReferenceEquals(hands, press.Hands))
                {
                    press.Hands.Clear();
                    press.Hands.AddRange(arranged);
                }

                (press.HoldSpot, press.HoldOn) = (map.Nodes[node].Spot, on);
                pull = Vector3.Transform(beyond, Quaternion.Conjugate(press.HoldSpot.FrameRot));
            }
        }

        press.Pull = pull;
        press.Place = press.HoldSpot.Setup.Name;

        node = map.IndexOf(press.HoldSpot);
        if (press.Hands.Count > 1 && node >= 0 && map.Twin(node) is var twin and >= 0)
            (press.TwinSpot, press.TwinOn) = (map.Nodes[twin].Spot, Mirror(press.HoldOn, true));
        else if (press.Hands.Count > 1 && press.Hands.Exists(h => h.Mirrored))
            Arrange(press.Hands, body, map, node, press.HoldSpot.WorldPos);

        if (node >= 0 && map.At(node, press.HoldOn) is { } held && Shows(held.At, out handAt))
            handShown = true;
        return true;
    }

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
                plugin.Deformer.LetGo(mine, hand.Right, hand.Serial, press.Feet);
        }
        else if (press.Holding)
        {
            var deformer = plugin.Deformer;
            lock (deformer.Gate)
            {
                if (deformer.LocalName.Length > 0 && deformer.Find(deformer.LocalName) is { } me)
                    deformer.LetGoAll(me);
            }
        }

        press = null;
    }

    /// <summary> With the scene's gate held: the skin the user's hands may be on this frame, where its places show, and what has just landed. </summary>
    private void Collect(bool on)
    {
        rings.Clear();
        bodyCount = 0;
        mine = null;
        (rightHand, leftHand) = (null, null);
        var deformer = plugin.Deformer;
        var config = plugin.Configuration;
        var delta = ImGui.GetIO().DeltaTime;
        withFeet = press?.Feet ?? config.TouchWith == Configuration.TouchFeet;
        var auto = press == null && config.TouchWith == Configuration.TouchAuto;
        (rightFoot, leftFoot) = (null, null);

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
        for (var i = flashes.Count - 1; i >= 0; i--)
        {
            var flash = flashes[i];
            flash.Age += delta;
            if (flash.Age > 0.3f)
                flashes.RemoveAt(i);
            else
                flashes[i] = flash;
        }

        if (!on || !config.Enabled || deformer.LastStepAt == 0 || now - deformer.LastStepAt > StaleAfterMs)
            return;

        var me = deformer.LocalName.Length > 0 ? deformer.Find(deformer.LocalName) : null;
        if (me == null || !me.Present)
            return;

        foreach (var hand in withFeet ? me.Runtime.Feet : me.Runtime.Hands)
        {
            if (!(withFeet ? hand.Foot && hand.HasPalm : hand.Standard) || !hand.Found || !hand.Setup.Enabled)
                continue;

            if (hand.IsRight)
                rightHand = hand;
            else
                leftHand = hand;
        }

        foreach (var foot in me.Runtime.Feet)
        {
            if (auto && foot.Foot && foot.HasPalm && foot.Found && foot.Setup.Enabled)
            {
                if (foot.IsRight)
                    rightFoot = foot;
                else
                    leftFoot = foot;
            }
        }

        if (rightHand == null && leftHand == null)
            return;

        mine = me;
        foreach (var other in deformer.Scene)
        {
            var own = ReferenceEquals(other, me);
            if (own ? !config.ActsOnSelf || me.Hidden || withFeet : !other.Present || !deformer.MayLink(me, other) || (withFeet && !other.Runtime.Setup.FeetToo))
                continue;

            if (bodies.Count <= bodyCount)
                bodies.Add(new Body());

            var body = bodies[bodyCount];
            (body.Owner, body.Own) = (other, own);
            deformer.BuildSkin(me, other, hold: false, body.Pat);
            deformer.BuildSkin(me, other, hold: true, body.Hold);
            if (body.Pat.Count + body.Hold.Count == 0)
                continue;

            bodyCount++;
            body.Same = body.Pat.Count == body.Hold.Count;
            for (var node = 0; body.Same && node < body.Pat.Count; node++)
                body.Same = body.Hold.IndexOf(body.Pat.Nodes[node].Spot) >= 0;

            for (var pass = 0; pass < 2; pass++)
            {
                var map = pass == 0 ? body.Pat : body.Hold;
                for (var node = 0; node < map.Count; node++)
                {
                    var place = map.Nodes[node];
                    if (pass == 1 && body.Pat.IndexOf(place.Spot) >= 0)
                        continue;
                    if (!Shows(place.At, out var at) || !Plugin.GameGui.WorldToScreen(place.At + place.Across * Step, out var acrossAt, out _)
                        || !Plugin.GameGui.WorldToScreen(place.At + place.Along * Step, out var alongAt, out _))
                        continue;

                    if (body.Own && !OwnPlace(place.Spot))
                        continue;

                    var pixels = Math.Clamp(MathF.Max(Vector2.Distance(at, acrossAt), Vector2.Distance(at, alongAt)) * (0.07f / Step), 10f, 48f);
                    rings.Add(new Ring(at, pixels, Reach(body, place.Spot, place.At, 1f) || (auto && FootReach(body, place.Spot, place.At)), place.Spot, (acrossAt - at) / Step, (alongAt - at) / Step));
                }
            }
        }
    }

    /// <summary> The marks on the places, as the settings have them: a ring on every place, or nothing. </summary>
    private void DrawRings(ImDrawListPtr list, SpotState? hot, bool reached)
    {
        var how = plugin.Configuration.ActRings;
        if (how <= 0)
            return;

        foreach (var ring in rings)
        {
            var radius = Math.Clamp(ring.Pixels * 0.55f, 6f, 22f);
            var lit = ReferenceEquals(ring.Spot, hot);
            if (how == 1)
            {
                if (lit && ring.Spot.IsShaft)
                    DrawShaftLine(list, ring, reached);
                continue;
            }

            if (!ring.InReach && !lit)
            {
                list.AddCircle(ring.At, 5f, FaintOutline, 16, 2.5f);
                list.AddCircle(ring.At, 5f, FaintRing, 16, 1.5f);
                continue;
            }

            list.AddCircle(ring.At, radius, Outline, 28, lit ? 5f : 4f);
            list.AddCircle(ring.At, radius, lit ? HotColour : RingColour, 28, lit ? 3f : 2f);
        }
    }

    /// <summary> How far round the mouse the outline on the skin goes, in metres: about a hand. </summary>
    private const float OutlineHand = 0.045f;

    private const uint OutlineHot = 0xF0A858FF, OutlineFar = 0x90FFC66C;

    /// <summary> A thin oval on the skin, as the skin lies there: <paramref name="across"/> and <paramref name="along"/> are how a metre across and along it shows on screen. </summary>
    private static void DrawOval(ImDrawListPtr list, Vector2 at, Vector2 across, Vector2 along, float radius, uint colour)
    {
        const int steps = 48;
        Span<Vector2> points = stackalloc Vector2[steps];
        for (var k = 0; k < steps; k++)
        {
            var (sin, cos) = MathF.SinCos(k * MathF.Tau / steps);
            points[k] = at + (across * cos + along * sin) * radius;
        }

        DrawGlow(list, points, default, closed: true, colour);
    }

    /// <summary> How many points of the outline go to each part of a shaft between two of its bones, and round its tip. </summary>
    private const int ShaftSteps = 6, TipSteps = 10;

    /// <summary> A soft line along both sides of a shaft and round its tip, as thick as it shows and curved as it is; open at the base, where it fades out. </summary>
    private static void DrawShaftLine(ImDrawListPtr list, in Ring ring, bool reached)
    {
        var spot = ring.Spot;
        var n = spot.ShaftCount;
        if (n < 2)
            return;

        Span<Vector2> middle = stackalloc Vector2[SpotState.ShaftMost];
        Span<float> wide = stackalloc float[SpotState.ShaftMost];
        var scale = MathF.Max(ring.Across.Length(), ring.Along.Length());
        for (var i = 0; i < n; i++)
        {
            if (!Shows(spot.ShaftWorld[i], out middle[i]))
                return;

            wide[i] = spot.ShaftRadius[i] * scale + 3f;
        }

        const int most = (SpotState.ShaftMost - 1) * ShaftSteps + 1;
        Span<Vector2> curve = stackalloc Vector2[most];
        Span<float> half = stackalloc float[most];
        var m = 0;
        for (var i = 0; i < n - 1; i++)
        {
            var (before, from, to, after) = (middle[Math.Max(i - 1, 0)], middle[i], middle[i + 1], middle[Math.Min(i + 2, n - 1)]);
            for (var k = 0; k < ShaftSteps; k++)
            {
                var t = k / (float)ShaftSteps;
                curve[m] = 0.5f * (2f * from + (to - before) * t + (2f * before - 5f * from + 4f * to - after) * (t * t) + (3f * from - before - 3f * to + after) * (t * t * t));
                half[m++] = wide[i] + (wide[i + 1] - wide[i]) * t;
            }
        }

        (curve[m], half[m]) = (middle[n - 1], wide[n - 1]);
        m++;

        static Vector2 Along(ReadOnlySpan<Vector2> curve, int i, int m)
        {
            var way = curve[Math.Min(i + 1, m - 1)] - curve[Math.Max(i - 1, 0)];
            return way.LengthSquared() > 1e-6f ? Vector2.Normalize(way) : Vector2.UnitX;
        }

        Span<Vector2> points = stackalloc Vector2[2 * most + TipSteps];
        Span<float> shown = stackalloc float[2 * most + TipSteps];
        var count = 0;
        for (var i = 0; i < m; i++)
        {
            var way = Along(curve, i, m);
            (points[count], shown[count]) = (curve[i] + new Vector2(-way.Y, way.X) * half[i], DeformMath.SmoothStep(0f, 0.35f, i / (float)(m - 1)));
            count++;
        }

        var tip = Along(curve, m - 1, m);
        var aside = new Vector2(-tip.Y, tip.X);
        for (var k = 1; k < TipSteps; k++)
        {
            var (sin, cos) = MathF.SinCos(MathF.PI * k / TipSteps);
            (points[count], shown[count]) = (curve[m - 1] + (aside * cos + tip * sin) * half[m - 1], 1f);
            count++;
        }

        for (var i = m - 1; i >= 0; i--)
        {
            var way = Along(curve, i, m);
            (points[count], shown[count]) = (curve[i] - new Vector2(-way.Y, way.X) * half[i], DeformMath.SmoothStep(0f, 0.35f, i / (float)(m - 1)));
            count++;
        }

        DrawGlow(list, points[..count], shown[..count], closed: false, reached ? OutlineHot : OutlineFar);
    }

    /// <summary> A thin line through some points with a soft glow of its own colour round it, breathing slowly. </summary>
    private static void DrawGlow(ImDrawListPtr list, ReadOnlySpan<Vector2> points, ReadOnlySpan<float> shown, bool closed, uint colour)
    {
        var breath = 0.85f + 0.15f * MathF.Sin((float)ImGui.GetTime() * 2.6f);
        var alpha = (colour >> 24) / 255f;
        var ink = colour & 0x00FFFFFF;
        uint Ink(float share) => ink | ((uint)Math.Clamp(alpha * share * 255f, 0f, 255f) << 24);

        var last = closed ? points.Length : points.Length - 1;
        foreach (var (width, share) in stackalloc[] { (9f, 0.07f), (5f, 0.16f), (1.8f, 1f) })
        {
            for (var k = 0; k < last; k++)
            {
                var next = (k + 1) % points.Length;
                var clear = shown.IsEmpty ? 1f : 0.5f * (shown[k] + shown[next]);
                if (clear > 0.01f)
                    list.AddLine(points[k], points[next], Ink(share * clear * (width > 2f ? breath : 1f)), width);
            }
        }
    }

    /// <summary> A ring that opens and fades where a pet has just landed: bigger for a firmer one. </summary>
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

    /// <summary> The mark of the feet beside what follows the mouse while clicks use them, its top left at a point; returns how wide it is. </summary>
    private static float FootMark(ImDrawListPtr list, Vector2 at, uint colour)
        => Ui.ShadedIcon(list, FootGlyph, at + new Vector2(0f, ImGui.GetTextLineHeight() * 0.5f), colour, Outline, 0.9f);

    private static readonly string FootGlyph = FontAwesomeIcon.ShoePrints.ToIconString();

    private static void Label(ImDrawListPtr list, Vector2 at, string text)
    {
        list.AddText(at + new Vector2(1f, 1f), Outline, text);
        list.AddText(at, 0xFFFFFFFF, text);
    }
}
