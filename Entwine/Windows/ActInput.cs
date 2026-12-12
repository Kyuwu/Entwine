using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary>
/// Petting and holding with the mouse. While its key is held, the mouse works on the skin of the characters around:
/// anywhere on a place its owner has switched on for it, and on the skin between two such places that lie next to
/// each other. A click is a pet, a very quick one a short pat, and a mouse moved during the click strokes that way;
/// holding the button puts the hand on the skin, and from then on the hand follows the mouse
/// over the body for as far as its owner allows, and stops at the edge. The left button is the left hand, the right
/// button the right; with the other key, both hands go to both sides at once. Only allowed skin under the mouse
/// takes clicks: everywhere else they go to the game as always, so the camera keeps working. Rings on the places
/// show as a guide to where they are, faint unless the settings say otherwise. With Touch myself on, the user's own
/// body is skin like that too, while the game draws it, where its own hands reach (see LinkEngine.SelfWhyNot). Where
/// it and somebody else's both show under the mouse, the one nearer the camera comes first; where the screen does not
/// tell, somebody else's, unless the user's own is clearly nearer the mouse.
/// </summary>
internal sealed partial class ActInput
{
    /// <summary> The keys that can switch it on, in the order the settings keep them by. </summary>
    public static readonly string[] KeyNames = ["No key", "Alt", "Ctrl", "Shift"];

    /// <summary> How the rings on the places show, in the order the settings keep them by. </summary>
    public static readonly string[] RingNames = ["Off", "Faint", "Clear"];

    private const float Step = 0.05f;
    private const float Small = 0.01f;
    private const float CatchSize = 30f;
    private const long StaleAfterMs = 250;

    /// <summary> How far a point on the skin is moved toward the mouse in one go, in metres: a few of these a frame keep up with any mouse. </summary>
    private const float SeekMost = 0.06f;

    /// <summary> How far from the mouse a held hand may show, in pixels, before it is looked for anew on whatever allowed skin the mouse is over. </summary>
    private const float HopFrom = 14f;

    /// <summary> How many pixels nearer the mouse a place on the user's own body has to be than one on somebody else, to be the one under it, where the screen does not tell which is nearer the camera. </summary>
    private const float OwnYield = 8f;

    /// <summary> How many times nearer the camera one point has to show than another to count as in front of it (see <see cref="Closeness"/>). </summary>
    private const float NearerBy = 1.04f;

    private const uint RingColour = 0xFFFFC66C;   // blue, as 0xAABBGGRR: a place on somebody else
    private const uint FaintRing = 0x90FFC66C;
    private const uint GuideRing = 0x58FFC66C;
    private const uint HotColour = 0xFFB67EFF;    // pink: under the user's own hand
    private const uint HotFill = 0x30B67EFF;
    private const uint HandFill = 0x70B67EFF;
    private const uint Outline = 0xC0000000;
    private const uint FaintOutline = 0x60000000;
    private const uint GuideOutline = 0x38000000;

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

    private readonly record struct Ring(Vector2 At, float Pixels, bool InReach, SpotState Spot);

    private readonly List<Body> bodies = new();
    private int bodyCount;
    private readonly List<Ring> rings = new();
    private readonly List<(Vector2 At, float Strength, float Age)> flashes = new();
    private SceneMember? mine;
    private HandState? rightHand, leftHand;

    // What is under the mouse this frame, to pet and to hold; and where a held hand is.
    private Hit overPat, overHold;
    private Vector2 handAt;
    private bool handShown;

    /// <summary>
    /// One hand of a press: which, and the number its ask goes by. The second hand of a both-hands press is the first one
    /// mirrored, on the other side; on a place that has no other side, beside it, both <see cref="Aside"/> metres across
    /// the skin from where it was pressed, each toward its own side.
    /// </summary>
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
        public string Place = string.Empty;
        public readonly List<Doing> Hands = new();

        // Where it was pressed, for a pet: the place, where on it, and how the skin there shows on screen.
        public bool HasPat;
        public SpotState PatSpot = null!;
        public SpotState? PatTwin;
        public Vector2 PatOn, PatAt, PatAcrossAt, PatAlongAt;

        // Where the held hand is: it starts where it was pressed and goes with the mouse.
        public bool HasHold;
        public SpotState HoldSpot = null!;
        public Vector2 HoldOn;
        public Vector3 Pull;

        // And the other hand of a both-hands press, on the other side.
        public SpotState? TwinSpot;
        public Vector2 TwinOn;
    }

    private Press? press;
    private long lastMark;
    private static int serial;

    public ActInput(Plugin plugin) => this.plugin = plugin;

    /// <summary> True while the user is typing somewhere, so a held key is part of what they type. Set by whoever hosts this; never typing unless told. </summary>
    public Func<bool> Typing { get; set; } = static () => false;

    /// <summary>
    /// It stays on without a key held, until switched off again: by the button on the Touch card, /entwine touch, its
    /// key or the server info bar. Never while typing or in combat, as with the keys.
    /// </summary>
    public bool KeepOn { get; set; }

    /// <summary> What it is doing, in a few words, for the window. </summary>
    public string Status { get; private set; } = string.Empty;

    /// <summary> Switches <see cref="KeepOn"/> over. Null when it did; otherwise why it could not, in a few words. Switching it off always works. </summary>
    public string? FlipKeepOn()
    {
        var config = plugin.Configuration;
        if (!KeepOn && !config.Enabled)
            return "Entwine is off. Switch it on first.";
        if (!KeepOn && !config.ActsEnabled)
            return "Pet and hold is off. Switch it on in the Touch tab.";

        KeepOn = !KeepOn;
        return null;
    }

    /// <summary> A press under way ends now, and its hands let go: as when everything of Entwine is hidden. </summary>
    public void Stop() => EndPress();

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

        return KeepOn ? 1 : 0;
    }

    /// <summary> Every frame, from the overlay, before the windows. </summary>
    public void DrawOverlay()
    {
        var mode = Mode();
        var mouse = ImGui.GetMousePos();
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            Collect(mode != 0);
            (overPat, overHold) = (default, default);
            handShown = false;
            if (mode != 0 && mine != null)
            {
                if (press == null)
                {
                    // Where everything a place is switched on for is the same, as it mostly is, one look does for both;
                    // not on the user's own body, which may cover a place somebody else allows only one of the two on.
                    overPat = Probe(hold: false, mouse);
                    overHold = overPat.Found && overPat.Body.Same && !overPat.Body.Own ? overPat : Probe(hold: true, mouse);

                    // The user's own body under the mouse for the one and somebody else's for the other: only the one the
                    // user sees there counts, for both.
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
            EndPress();
            Status = string.Empty;
            return;
        }

        var over = overPat.Found ? overPat : overHold;
        DrawRings(list, over.Found ? over.Spot : press?.HoldSpot ?? press?.PatSpot);
        if (press == null && over.Found)
        {
            // Where the hand would go: a mark on the skin under the mouse, and a word on what can be done there.
            var size = Math.Clamp(over.Scale * 0.03f, 5f, 16f);
            var colour = over.InReach ? HotColour : FaintRing;
            if (over.InReach)
                list.AddCircleFilled(over.At, size, HotFill, 24);
            list.AddCircle(over.At, size, Outline, 24, 4f);
            list.AddCircle(over.At, size, colour, 24, 2f);
            Label(list, over.At + new Vector2(size + 8f, -9f), Words(over.Body.Own ? null : over.Spot.Owner.Label, over.Spot.Setup.Name, over.InReach, overPat.Found, overHold.Found, mode == 2));
        }
        else if (handShown)
        {
            // Where the held hand is on the skin, which is not always where the mouse is: it stops where the allowed skin ends.
            list.AddCircleFilled(handAt, 7f, HandFill, 20);
            list.AddCircle(handAt, 7f, Outline, 20, 3.5f);
            list.AddCircle(handAt, 7f, HotColour, 20, 2f);
        }

        DrawCatcher(mouse, over, mode);
        Status = press is { Holding: true } ? $"holding {Whose(ReferenceEquals(press.Owner, mine) ? null : press.Owner.Name, press.Place)}"
            : bodyCount == 0 || rings.Count == 0 ? "nobody near allows it" : string.Empty;
    }

    /// <summary> Somebody's place in words, "Mira's left shoulder"; with nobody named, the user's own: "your own belly". </summary>
    private static string Whose(string? who, string place) => who == null ? $"your own {place.ToLowerInvariant()}" : $"{who}'s {place.ToLowerInvariant()}";

    private static string Words(string? who, string place, bool inReach, bool pat, bool hold, bool both)
    {
        var whose = Whose(who, place);
        if (!inReach)
            return $"{whose}: too far";

        var what = pat && hold ? "click to pet, hold the button to hold" : pat ? "click to pet" : "hold the button to hold";
        return both ? $"{whose}: {what}, with both hands" : $"{whose}: {what}";
    }

    // ---- the skin under the mouse ----

    private static bool Shows(Vector3 world, out Vector2 at) => Plugin.GameGui.WorldToScreen(world, out at, out var inView) && inView;

    /// <summary>
    /// A point on the skin and how the skin there shows on screen: the point itself, and the points a little way from
    /// it across and along, as "where on the place" counts. False when it is not in view.
    /// </summary>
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

    /// <summary>
    /// Moves a point on the skin toward where it shows under the mouse, for as far as the allowed skin goes, naming it
    /// from the place nearest to it as it goes. <paramref name="beyond"/> is how much further the mouse is than the
    /// skin goes, as a way in the world; <paramref name="miss"/> how far from the mouse the point still shows, in pixels.
    /// </summary>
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
                // What is left over once the skin has ended is a pull on it.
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

    /// <summary>
    /// The point on anybody's allowed skin that shows under the mouse, to hold or to pet; the one that faces the user
    /// most where two overlap. On the user's own body only where one of its hands gets; where it and somebody else's
    /// both show there, the one the user sees (see <see cref="InFront"/>).
    /// </summary>
    private Hit Probe(bool hold, Vector2 mouse, Body? only = null)
    {
        // The best on somebody else, the best on the user's own body where a hand of its own gets, and the best on the
        // user's own body at all: what of it shows there, in front of whatever lies behind it, reached or not.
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
                // A place's own middle, and how its skin lies there, need no working out. A shaft is looked for below.
                var place = map.Nodes[start];
                if (place.Spot.IsShaft)
                    continue;
                if (!Shows(place.At, out var at) || !Plugin.GameGui.WorldToScreen(place.At + place.Across * Small, out var acrossAt, out _)
                    || !Plugin.GameGui.WorldToScreen(place.At + place.Along * Small, out var alongAt, out _))
                    continue;

                // Not a place a long way from the mouse, and not one that faces away: what the user sees is what they click on.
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
                    // Seen edge-on, the screen says nothing about where on it: its middle, if the mouse is on that.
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

                // As it lies there: facing the user, or at least not away from them.
                (one, two) = (acrossShown - shown, alongShown - shown);
                size = one.Length() * two.Length();
                var facing = size > 1e-6f ? -(one.X * two.Y - one.Y * two.X) / size : 0f;
                if (facing < -0.2f)
                    continue;

                var score = miss - 3f * facing + yield;
                var spot = map.Nodes[node].Spot;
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

    /// <summary>
    /// Of the best place under the mouse on the user's own body (where a hand of its own gets) and the best on somebody
    /// else, the one the user sees: the one nearer the camera; where the screen does not tell, somebody else's, unless
    /// the user's own is clearly nearer the mouse. Somebody else's is not seen where the user's own body is in front of
    /// it (<paramref name="cover"/>: the best on it, reached or not).
    /// </summary>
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

    /// <summary>
    /// How near the camera a point is, as the screen shows it: how many pixels a metre is there, from how much a small
    /// piece of space there grows on screen, whichever way it is turned. Bigger nearer the camera, and the same for two
    /// points under the same spot of the screen at the same distance; 0 where it cannot be told.
    /// </summary>
    private static float Closeness(Vector3 world)
    {
        if (!Shows(world, out var at) || !Plugin.GameGui.WorldToScreen(world + Vector3.UnitX * Small, out var x, out _)
            || !Plugin.GameGui.WorldToScreen(world + Vector3.UnitY * Small, out var y, out _) || !Plugin.GameGui.WorldToScreen(world + Vector3.UnitZ * Small, out var z, out _))
            return 0f;

        // How the point on screen moves as the point in the world does, across and down: the two together span as much
        // as the square of the pixels a metre there.
        var across = new Vector3(x.X - at.X, y.X - at.X, z.X - at.X);
        var down = new Vector3(x.Y - at.Y, y.Y - at.Y, z.Y - at.Y);
        var square = Vector3.Cross(across, down).Length() / (Small * Small);
        return float.IsFinite(square) ? MathF.Sqrt(square) : 0f;
    }

    /// <summary> True when one of the user's hands gets to a point of a place on a body. </summary>
    private bool Reach(Body body, SpotState spot, Vector3 world, float margin)
        => (rightHand != null && Gets(rightHand, body, spot, world, margin)) || (leftHand != null && Gets(leftHand, body, spot, world, margin));

    /// <summary> True when a place on the user's own body is one a hand of its own may go to at all, wherever on it (see LinkEngine.SelfWhyNot). </summary>
    private bool OwnPlace(SpotState spot)
        => (rightHand != null && LinkEngine.SelfWhyNot(rightHand, spot, keep: false) == null) || (leftHand != null && LinkEngine.SelfWhyNot(leftHand, spot, keep: false) == null);

    /// <summary>
    /// True when this hand gets to a point of a place on a body: on somebody else's as <see cref="LinkEngine.Reaches"/>
    /// has it (<paramref name="both"/>: one of two hands at it together), on the user's own as the engine allows there,
    /// without leaning over, each hand on its own side.
    /// </summary>
    private static bool Gets(HandState hand, Body body, SpotState spot, Vector3 world, float margin, bool both = false)
        => body.Own ? LinkEngine.ReachesOwn(hand, spot, world, margin) : LinkEngine.Reaches(hand, world, margin, both);

    private Body? BodyOf(SceneMember owner)
    {
        for (var b = 0; b < bodyCount; b++)
        {
            if (ReferenceEquals(bodies[b].Owner, owner))
                return bodies[b];
        }

        return null;
    }

    /// <summary>
    /// A small invisible window under the mouse where there is something to take: on allowed skin within reach, or
    /// anywhere while a press goes on. It is what keeps the game from turning the camera or picking a target meanwhile.
    /// </summary>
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
        if (ImGui.Begin("##EntwineActs", flags))
        {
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
            Owner = over.Body.Owner, Button = button, From = mouse, At = ImGui.GetTime(), Place = over.Spot.Setup.Name,
            HasPat = pat.Found && pat.InReach && ReferenceEquals(pat.Body, over.Body),
            HasHold = hold.Found && hold.InReach && ReferenceEquals(hold.Body, over.Body),
        };

        if (started.HasPat)
            (started.PatSpot, started.PatTwin, started.PatOn, started.PatAt, started.PatAcrossAt, started.PatAlongAt) = (pat.Spot, pat.Twin, pat.On, pat.At, pat.AcrossAt, pat.AlongAt);
        if (started.HasHold)
            (started.HoldSpot, started.TwinSpot, started.HoldOn, started.TwinOn) = (hold.Spot, hold.Twin, hold.On, Mirror(hold.On, true));

        // Both hands on a shaft, one behind the other: it has no other side.
        if (both && TwoOnShaft(started, over))
        {
            press = started;
            return;
        }

        // The other side of the same part, for both hands at once: the other buttock, the other shoulder. Only where
        // whatever the press may come to can be done there too.
        var twin = both && rightHand != null && leftHand != null && (!started.HasPat || started.PatTwin != null) && (!started.HasHold || started.TwinSpot != null)
            ? started.PatTwin ?? started.TwinSpot
            : null;
        var body = over.Body;
        if (twin != null && twin.Found && Reach(body, twin, twin.WorldPos, 1f))
        {
            // Each hand to the side nearer to it, straight or crossed, whichever is the shorter way in all.
            var (right, left) = (rightHand!.ShoulderPlain, leftHand!.ShoulderPlain);
            var straight = Vector3.Distance(right, over.World) + Vector3.Distance(left, twin.WorldPos);
            var crossed = Vector3.Distance(left, over.World) + Vector3.Distance(right, twin.WorldPos);
            var rightHere = straight <= crossed;

            // Never a hand round to the other side of its own body where the other way has both hands get there: as
            // two hands at it together go (LinkEngine.AcrossBody), and failing that as one hand alone goes, so whichever
            // way is picked, neither hand is turned away as across its own body.
            bool Goes(bool both) => Gets(rightHand, body, over.Spot, over.World, 1f, both) && Gets(leftHand, body, twin, twin.WorldPos, 1f, both);
            bool CrossedGoes(bool both) => Gets(leftHand, body, over.Spot, over.World, 1f, both) && Gets(rightHand, body, twin, twin.WorldPos, 1f, both);
            var (straightGoes, crossedGoes) = (Goes(false), CrossedGoes(false));
            if (straightGoes == crossedGoes)
                (straightGoes, crossedGoes) = (Goes(true), CrossedGoes(true));
            if (straightGoes != crossedGoes)
                rightHere = straightGoes;
            started.Hands.Add(new Doing(rightHere, ++serial, false));
            started.Hands.Add(new Doing(!rightHere, ++serial, true));
        }
        else if (both && rightHand != null && leftHand != null && !over.Spot.IsShaft
                 && Gets(rightHand, body, over.Spot, over.World, 1f, both: true) && Gets(leftHand, body, over.Spot, over.World, 1f, both: true))
        {
            // A place with no other side, as the belly: both hands on it, side by side, each toward its own side.
            LinkEngine.SkinFrame(over.Spot, out var across, out _);
            var rightIs = Vector3.Dot(across, rightHand.ShoulderPlain - leftHand.ShoulderPlain) >= 0f ? 1f : -1f;
            started.Hands.Add(new Doing(true, ++serial, false, rightIs * BothAside));
            started.Hands.Add(new Doing(false, ++serial, false, -rightIs * BothAside));
        }
        else
        {
            // The left button is the left hand, the right button the right; the other one where that hand is not to be
            // had, or does not get there while the other does: somebody on the left is the left hand's, whatever the button.
            var right = button == ImGuiMouseButton.Right;
            var (wanted, other) = right ? (rightHand, leftHand) : (leftHand, rightHand);
            if (wanted == null || (other != null && !Gets(wanted, body, over.Spot, over.World, 1f) && Gets(other, body, over.Spot, over.World, 1f)))
                right = !right;
            started.Hands.Add(new Doing(right, ++serial, false));
        }

        press = started;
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
                    deformer.AskAct(mine, hand.Right, press.Owner, place.Setup.Name, ActKind.Hold, hand.Serial, on, 0f, Vector2.Zero, Mirror(press.Pull, hand.Mirrored));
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
                    deformer.HoldOn(mine, hand.Right, hand.Serial, on, Mirror(press.Pull, hand.Mirrored), place.Setup.Name);
                }
            }

            return;
        }

        if (press.Holding)
        {
            EndPress();
            return;
        }

        // Let go before it became a hold: a pet, a short pat where it was let go at once. However the mouse went
        // meanwhile, it is never more than that: moved, the pet strokes that way.
        if (press.HasPat)
        {
            var (kind, strength, strokes) = Gesture.Quick((float)held);
            var way = moved.Length() >= Gesture.WayFrom ? Gesture.OnSkin(press.PatAt, press.PatAcrossAt, press.PatAlongAt, Small, moved) : Vector2.Zero;
            foreach (var hand in press.Hands)
            {
                var place = hand.Mirrored ? press.PatTwin! : press.PatSpot;
                deformer.AskAct(mine, hand.Right, press.Owner, place.Setup.Name, kind, hand.Serial, Mirror(press.PatOn, hand.Mirrored) + new Vector2(hand.Aside, 0f), strength, Mirror(way, hand.Mirrored), Vector3.Zero, strokes);
            }
        }

        press = null;
    }

    /// <summary>
    /// Moves the held hand to where the mouse is on the skin, for as far as the allowed skin and the arm go. False
    /// when the place it is on is no longer there to be held.
    /// </summary>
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

        // Sliding only gets as far as the skin goes on from where the hand is. Where the mouse has gone on to other
        // allowed skin of the same body, across something that is not allowed, the hand goes there: the engine takes it across softly.
        if ((!sought || miss > HopFrom) && Probe(hold: true, mouse, body) is { Found: true } other && map.IndexOf(other.Spot) is var hopped and >= 0
            && !(other.Spot.IsShaft && press.Hands.Count > 1))
            (node, on, beyond, sought) = (hopped, other.On, Vector3.Zero, true);

        if (sought && map.At(node, on) is { } there)
        {
            // Not further than the arm goes: a hand asked for past its reach would let go.
            var hand = press.Hands[0].Right ? rightHand : leftHand;
            if (hand == null || Gets(hand, body, map.Nodes[node].Spot, there.At, 1.05f, both: press.Hands.Count > 1))
            {
                (press.HoldSpot, press.HoldOn) = (map.Nodes[node].Spot, on);
                pull = Vector3.Transform(beyond, Quaternion.Conjugate(press.HoldSpot.FrameRot));
            }
        }

        press.Pull = pull;
        press.Place = press.HoldSpot.Setup.Name;

        // The other hand does the same on the other side, for as long as there is one.
        node = map.IndexOf(press.HoldSpot);
        if (press.Hands.Count > 1 && node >= 0 && map.Twin(node) is var twin and >= 0)
            (press.TwinSpot, press.TwinOn) = (map.Nodes[twin].Spot, Mirror(press.HoldOn, true));

        if (node >= 0 && map.At(node, press.HoldOn) is { } held && Shows(held.At, out handAt))
            handShown = true;
        return true;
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

        foreach (var hand in me.Runtime.Hands)
        {
            if (!hand.Standard || !hand.Found || !hand.Setup.Enabled)
                continue;

            if (hand.IsRight)
                rightHand = hand;
            else
                leftHand = hand;
        }

        if (rightHand == null && leftHand == null)
            return;

        mine = me;
        foreach (var other in deformer.Scene)
        {
            // The user's own body only with Touch myself on, and only while the game draws it: not in first person.
            var own = ReferenceEquals(other, me);
            if (own ? !config.ActsOnSelf || me.Hidden : !other.Present || !deformer.MayLink(me, other))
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

            // The places themselves, as a guide: each once, whatever it is switched on for.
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

                    // On the user's own body only the places a hand of its own may go to.
                    if (body.Own && !OwnPlace(place.Spot))
                        continue;

                    // About as big on screen as a hand's breadth is there, whichever way the skin is turned.
                    var pixels = Math.Clamp(MathF.Max(Vector2.Distance(at, acrossAt), Vector2.Distance(at, alongAt)) * (0.07f / Step), 10f, 48f);
                    rings.Add(new Ring(at, pixels, Reach(body, place.Spot, place.At, 1f), place.Spot));
                }
            }
        }
    }

    /// <summary> The rings on the places, as the settings have them: clear, faint as a guide to where the places are, or not at all. </summary>
    private void DrawRings(ImDrawListPtr list, SpotState? hot)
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
                // A thin ring, a little clearer on the place the mouse or the hand is on.
                if (!ring.InReach && !lit)
                    continue;

                list.AddCircle(ring.At, radius, lit ? FaintOutline : GuideOutline, 28, 3f);
                list.AddCircle(ring.At, radius, lit ? FaintRing : GuideRing, 28, 1.5f);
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

    private static void Label(ImDrawListPtr list, Vector2 at, string text)
    {
        list.AddText(at + new Vector2(1f, 1f), Outline, text);
        list.AddText(at, 0xFFFFFFFF, text);
    }
}
