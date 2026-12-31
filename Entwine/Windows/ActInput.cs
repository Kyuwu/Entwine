using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Clothes;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> Petting, slapping and holding with the mouse. </summary>
internal sealed partial class ActInput
{
    /// <summary> The keys that can switch it on, in the order the settings keep them by. </summary>
    public static readonly string[] KeyNames = ["No key", "Alt", "Ctrl", "Shift"];

    /// <summary> How much shows while petting and holding, in the order the settings keep them by: nothing, the marks, and a dot on every place in reach too. </summary>
    public static readonly string[] RingNames = ["Off", "Marks", "All places"];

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

        /// <summary> The way the skin faces there, in the world; zero for a shaft. </summary>
        public Vector3 Out;

        /// <summary> Where it shows, and where the points a little way along the skin from it show: across and along, as "where on the place" counts. </summary>
        public Vector2 At, AcrossAt, AlongAt;

        /// <summary> How many pixels a metre is there. </summary>
        public float Scale;
        public bool InReach;
        public float Score;
    }

    private readonly record struct Ring(Vector2 At, bool InReach, SpotState Spot, Vector2 Across, Vector2 Along);

    private readonly List<Body> bodies = new();
    private int bodyCount;
    private readonly List<Ring> rings = new();

    /// <summary> The body whose hands the mouse has this frame: the user's own character, or the companion of <see cref="PlayAs"/>. </summary>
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

        /// <summary> It began on the mark of a limb that stayed: let go at once the limb comes off, moved it stays where it is put. </summary>
        public bool Picked;

        /// <summary> For one picked up: the hold that stayed, to put back where the limb now is if the press is cut short. </summary>
        public KeptHold? Back;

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

        /// <summary> What it has hold of where it began, and what may be done with that: see <see cref="Tugs"/>. </summary>
        public (bool Top, bool Bottom) Cloth;
        public Loose Loose;

        /// <summary> It began on a shoulder or an upper arm: down the arm it only slides. </summary>
        public bool ByArm;

        /// <summary> What a pull means as it goes now; null while it means nothing. </summary>
        public (Piece Piece, bool Off)? Tugging;

        /// <summary> Where the hand showed last, for a pull that is let go of; null where it did not show. </summary>
        public Vector2? HandAt;

        /// <summary> One picked up: the mouse is on somebody else whom it does not get to. </summary>
        public bool NotThere;

        /// <summary> When something came off by it, on the draw pass's clock; null while nothing did. </summary>
        public double? PulledAt;

        /// <summary> It is on a thing, not on skin: the ground, a wall. </summary>
        public bool Thing;

        /// <summary> On a thing: where the limb goes, and where the second goes with the key for both, once found in reach; whether the second has been asked;
        /// and the gap from the mouse to a limb picked up, on screen. </summary>
        public bool HasThing, HasTwin, TwinAsked;
        public WorldPlace? ThingAt, TwinAt;
        public Vector2 Gap;

        /// <summary> A free limb of the user's own picked up: from the first spot under it to where it touches that surface, kept so it does not jump. </summary>
        public Vector3 Slide;

        /// <summary> With the key for both: where the two limbs come from as it began, the line the second is mirrored across. </summary>
        public Vector3 BothRight, BothLeft;

        /// <summary> On a thing: the spot under the mouse no limb gets to just now, and why, for its pale pad; null while there is none. </summary>
        public WorldSpot MissSpot;
        public string? MissWhy;
    }

    private Press? press;

    /// <summary> The mouse was over the small window that takes clicks last frame, so a click there is not one on a window of the user's;
    /// and that window was put under the mouse last frame, so the window under it now is that one. </summary>
    private bool catcherHovered, catcherTook;

    private readonly List<Doing> arranged = new();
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
        if (!KeepOn && !config.Works)
            return config.Enabled ? config.OffWords : "Entwine is off. Switch it on first.";

        KeepOn = !KeepOn;
        if (KeepOn)
            PlayWith(string.Empty);
        return null;
    }

    /// <summary> A press under way ends now, and its hands let go: as when everything of Entwine is hidden. A limb picked up stays where it now is. </summary>
    public void Stop()
    {
        lock (plugin.Deformer.Gate)
            plugin.Deformer.MarkSkinOf(null);
        if (ThingStays())
            KeepThing();
        else if (!PutBack())
            EndPress();
    }

    /// <summary> The game's interface has just been hidden, and the mouse with it: a hold in it stays with Holds stay on, and lets go otherwise. True when it stays. </summary>
    public bool Hidden()
    {
        lock (plugin.Deformer.Gate)
        {
            plugin.Deformer.MarkSkinOf(null);

            // A limb on a thing stays there by itself, whatever Holds stay says.
            if (ThingStays())
            {
                KeepThing();
                return true;
            }

            if (press is { Holding: true, Thing: false } && mine != null && (plugin.Configuration.HandsStay || StaysAlone()))
            {
                Keep();
                return true;
            }
        }

        if (PutBack())
            return true;
        EndPress();
        return false;
    }

    /// <summary> Once a game frame while nothing is drawn, as with the game's interface hidden: the hands that stay go on staying. </summary>
    public void TickHidden()
    {
        lock (plugin.Deformer.Gate)
            KeepUp();
    }

    /// <summary> The key that makes one hold stay, or keeps it from staying, as a name; null while none is set, or it is one of the keys that pet and hold. </summary>
    internal static string? StayKeyName(Configuration config)
        => config.StayKey > 0 && config.StayKey < KeyNames.Length && config.StayKey != config.ActKey && config.StayKey != config.ActBothKey ? KeyNames[config.StayKey] : null;

    /// <summary> True when a hold let go just now stays where it is: as the Holds stay switch has it, or the other way round while its key is held. </summary>
    private bool Stays() => (plugin.Configuration.HandsStay || StaysAlone()) != StayKeyHeld();

    /// <summary> In a round alone a hold on the user's own body stays by itself: the mouse is needed for the menu. </summary>
    private bool StaysAlone() => press is { Thing: false } && AsSelf && ReferenceEquals(press.Owner, mine) && plugin.Intimate is { State.Solo: true };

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
        /// <summary> Whose hand or foot it is: a companion of the user's by name, or empty for the user's own. </summary>
        public string Of = string.Empty;

        /// <summary> A companion's hold on the user's own character. </summary>
        public bool OnUser;

        /// <summary> A companion's hand on somebody: it is saved in the companion's setup as well, for the next time and for the user's pairs. </summary>
        public bool Pinned;

        /// <summary> Whose body it is on, by name: the holder's own for a hold on themselves, or on a thing. </summary>
        public required string Owner;

        /// <summary> The place on the body by name; on a thing, what it is in a word: floor, slope, wall. </summary>
        public required string Place;
        public required bool Right, Feet, Own;
        public required Vector2 On;
        public int Serial;

        /// <summary> On a thing: where, as the engine took it (where the body stood included); null for a hold on a body. </summary>
        public WorldPlace? World;

        /// <summary> It stays for the sake of the menu alone, with Holds stay off: it goes with the round. </summary>
        public bool ForRound;

        /// <summary> The hand is there this frame; otherwise it waits until it can go there again. </summary>
        public bool Running;
        public double RetryAt;

        /// <summary> Of a companion's setup and not held since either of the two came: it waits for them to be near, however long that takes. </summary>
        public bool Waits;

        /// <summary> On somebody else: since when it does not get back to them after something else had the hand, on the computer's clock; 0 while it does. </summary>
        public double LostAt;

        /// <summary> On a thing: when it is next looked for, on the computer's clock, and how often in a row it was not there. </summary>
        public double LookAt;
        public int Missing;
    }

    private readonly List<KeptHold> kept = new();

    /// <summary> Whose holds these are, by name: another character logged in has none of them. </summary>
    private string keptBy = string.Empty;

    /// <summary> The holds that stay, in the order they were let go. </summary>
    internal IReadOnlyList<KeptHold> Kept => kept;

    /// <summary> A hold that stays in words: "Right hand on Mira's left shoulder", "Left foot on the floor". </summary>
    internal static string KeptWords(KeptHold hold)
        => $"{(hold.Of.Length > 0 ? $"{ToolsView.FirstName(hold.Of)}'s {(hold.Right ? "right" : "left")}" : hold.Right ? "Right" : "Left")} {(hold.Feet ? "foot" : "hand")} on "
           + (hold.World != null ? $"the {hold.Place}" : hold.OnUser ? $"your {hold.Place.ToLowerInvariant()}" : hold is { Own: true, Of.Length: > 0 } ? $"their own {hold.Place.ToLowerInvariant()}" : Whose(hold.Own ? null : hold.Owner, hold.Place));

    /// <summary> A hold that stays in a few words for its chip: "R hand · Mira's left shoulder", "L foot · own belly", "L foot · floor". </summary>
    internal static string KeptChip(KeptHold hold)
    {
        var limb = $"{(hold.Right ? "R" : "L")} {(hold.Feet ? "foot" : "hand")}";
        if (hold.World != null)
            return $"{limb} · {hold.Place}";

        var who = hold.OnUser ? "your" : hold.Own ? "own" : $"{(hold.Owner.IndexOf(' ') is > 0 and var space ? hold.Owner[..space] : hold.Owner)}'s";
        return $"{limb} · {who} {hold.Place.ToLowerInvariant()}";
    }

    /// <summary> Takes a hand or foot that stays off: it lets go and comes back. </summary>
    internal void Lift(KeptHold hold)
    {
        if (!HoldsOf(hold.Of).Remove(hold))
            return;

        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            if (Holder(hold.Of) is { } me)
                deformer.LetGo(me, hold.Right, hold.Serial, hold.Feet);
            ForgetPin(hold);
        }
    }

    /// <summary> A companion's hand that is over for good: its setup no longer has it there either. </summary>
    private void ForgetPin(KeptHold hold)
    {
        if (!hold.Pinned || HandSetupOf(hold.Of, hold.Right) is not { PinTo.Length: > 0 } hand)
            return;

        Unpin(hand);
        plugin.Configuration.Save();
    }

    /// <summary> Takes every hand and foot of the user's own that stays off. </summary>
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

        if (AsSelf)
            keptBy = mine.Name;
        ClearPins();
        foreach (var doing in press.Hands)
        {
            var (place, on) = doing.Mirrored ? (press.TwinSpot!, press.TwinOn) : (press.HoldSpot, press.HoldOn + new Vector2(doing.Aside, 0f));
            var forRound = press is { Picked: true, Back: { } was } ? was.ForRound : StaysAlone() && plugin.Configuration.HandsStay == StayKeyHeld();
            Staying.RemoveAll(old => old.Right == doing.Right && old.Feet == press.Feet);
            var hold = new KeptHold
            {
                Of = playAs, OnUser = !AsSelf && press.Owner.Runtime.IsLocal,
                Owner = press.Owner.Name, Place = place.Setup.Name, Right = doing.Right, Feet = press.Feet, Own = ReferenceEquals(press.Owner, mine),
                On = on, Serial = doing.Serial, Running = true, ForRound = forRound,
            };
            Staying.Add(hold);
            SavePin(hold, place.Adult);
        }

        press = null;
    }

    /// <summary> A hold on skin whose keys came up before the mouse button stays too, where one let go of by the button would. The body is looked up: the frame has not got it. </summary>
    private bool KeepSkin()
    {
        if (press is not { Holding: true, Thing: false } || !plugin.Configuration.Works)
            return false;

        lock (plugin.Deformer.Gate)
        {
            mine ??= Holder(playAs);
            if (mine == null || !(press is { Picked: true, Back: null } || Stays()))
                return false;

            Keep();
            return true;
        }
    }

    /// <summary> The hold being let go does not stay: its hands are free, also one that stayed somewhere before. </summary>
    private void Free()
    {
        if (press == null)
            return;

        Staying.RemoveAll(old => old.Feet == press.Feet && press.Hands.Exists(doing => doing.Right == old.Right));
        ClearPins();
    }

    /// <summary> A hand of the press that was saved as placed somewhere is no longer: the hold has it now. </summary>
    private void ClearPins()
    {
        if (press == null || mine == null || press.Feet)
            return;

        var freed = false;
        foreach (var doing in press.Hands)
        {
            if (mine.Runtime.Hands.Find(h => h.Standard && h.IsRight == doing.Right)?.Setup is not { PinTo.Length: > 0 } hand)
                continue;

            Unpin(hand);
            freed = true;
        }

        if (freed)
            plugin.Configuration.Save();
    }

    /// <summary> Asks for every hold that stays once more, with the scene's gate held. One that something else ended, as an emote, is tried again until it can be;
    /// one pulled off somebody else, or on a thing the character walked away from, comes off for good. </summary>
    private void KeepUp()
    {
        var deformer = plugin.Deformer;
        if (kept.Count > 0 && deformer.LocalName.Length > 0 && deformer.LocalName != keptBy)
            kept.Clear();
        KeepUp(string.Empty, kept);

        // A companion's saved hands are holds like any other here: its setup says which, so they are there again after a restart.
        foreach (var companion in plugin.Configuration.Companions ?? [])
        {
            if (string.IsNullOrEmpty(companion.Name) || string.Equals(companion.Name, deformer.LocalName, StringComparison.Ordinal))
                continue;

            var holds = HoldsOf(companion.Name);
            FromSetup(companion.Name, holds);
            KeepUp(companion.Name, holds);
        }
    }

    private void KeepUp(string of, List<KeptHold> kept)
    {
        if (kept.Count == 0)
            return;

        var deformer = plugin.Deformer;
        var me = Holder(of);

        // Sent away or left behind: where it had its hands on things or on itself is over with it. What its setup says waits for it.
        if (of.Length > 0 && me == null)
        {
            kept.RemoveAll(static hold => !hold.Pinned);
            foreach (var hold in kept)
                hold.Waits = true;
        }

        RoundsOver(me, kept);
        if (HandsOff(of))
        {
            foreach (var hold in kept)
                hold.Running = false;
            return;
        }

        // The computer's clock, not the draw pass's: this goes on while nothing is drawn.
        var now = Environment.TickCount64 / 1000.0;
        for (var i = kept.Count - 1; i >= 0; i--)
        {
            var hold = kept[i];
            hold.Running = false;
            if (me == null || Pressing(of, hold.Right, hold.Feet))
                continue;

            var hand = (hold.Feet ? me.Runtime.Feet : me.Runtime.Hands).Find(h => (hold.Feet ? h.Foot : h.Standard) && h.IsRight == hold.Right);
            if (hand == null)
                continue;

            // The character walked off, turned or went elsewhere, or was pulled off somebody: it comes off for good.
            if ((LinkEngine.GoneForGood(hand, hold.Serial) ?? LostSince(hold, hand, now)) is { } gone)
            {
                FileLog.Write($"{KeptWords(hold)} came off by itself: {gone}");
                deformer.LetGo(me, hold.Right, hold.Serial, hold.Feet);
                kept.RemoveAt(i);
                ForgetPin(hold);
                continue;
            }

            var owner = hold.World != null ? me : deformer.Find(hold.Owner);
            if (owner == null)
            {
                hold.Waits |= hold.Pinned;
                continue;
            }

            // A pet with the same hand in between: the hold waits for it, and goes on after.
            if ((hand.Act is { } other && other.Serial != hold.Serial && other.Phase != ActPhase.Return) || (hand.Asked is { } asked && asked.Serial != hold.Serial))
                continue;

            hold.Running = hand.Act is { Phase: not ActPhase.Return } act && act.Serial == hold.Serial;
            hold.Waits &= !hold.Running;
            if (!hold.Running && hand.ActSerial == hold.Serial)
            {
                if (hand.Act != null || now < hold.RetryAt)
                    continue;

                (hold.Serial, hold.RetryAt) = (++serial, now + 1.0);
            }

            if (hold.World is { } place)
            {
                // The place as the engine has it once taken, so where the body stood stays known while the hold waits and comes back.
                if (hold.Running && LinkEngine.OnThing(hand) is { } taken)
                    hold.World = place = taken;
                if (Gone(hold, place, now))
                {
                    FileLog.Write($"{KeptWords(hold)} came off by itself: the thing is gone");
                    deformer.LetGo(me, hold.Right, hold.Serial, hold.Feet);
                    kept.RemoveAt(i);
                    continue;
                }

                deformer.AskThing(me, hold.Right, hold.Feet, hold.Serial, place);
            }
            else
            {
                deformer.AskAct(me, hold.Right, owner, hold.Place, ActKind.Hold, hold.Serial, hold.On, 0f, Vector2.Zero, Vector3.Zero, foot: hold.Feet);
            }
        }
    }

    /// <summary> Why a hold on somebody else is over that something else had the hand from, as an emote: they are out of its reach by now, and have been for a moment. Null while it may come back. </summary>
    private static string? LostSince(KeptHold hold, HandState hand, double now)
    {
        if (hold.Own || hold.World != null || hold.Waits || LinkEngine.CannotReach(hand, hold.Serial) is not { } why)
        {
            hold.LostAt = 0;
            return null;
        }

        if (hold.LostAt <= 0)
            hold.LostAt = now;
        return now - hold.LostAt > LostFor ? why : null;
    }

    /// <summary> How long that moment is, in seconds: a body coming out of an emote is not where it stands yet. </summary>
    private const double LostFor = 2.0;

    /// <summary> A hold that was there for a round alone goes with it, as does one on the user's own body that only the round let be: neither waits for the next. </summary>
    private void RoundsOver(SceneMember? me, List<KeptHold> kept)
    {
        var (deformer, on) = (plugin.Deformer, plugin.Intimate is { State.Active: true });
        for (var i = kept.Count - 1; i >= 0; i--)
        {
            var hold = kept[i];
            if ((!hold.ForRound || on) && !(hold is { Own: true, World: null } && !(me != null ? deformer.MaySelfOf(me) : deformer.MaySelf)))
                continue;

            if (me != null)
                deformer.LetGo(me, hold.Right, hold.Serial, hold.Feet);
            kept.RemoveAt(i);
        }
    }

    /// <summary> True for a limb that stays on a thing which is no longer there, as a chair put away: looked for once a second with a short ray, and gone when that misses twice. </summary>
    private bool Gone(KeptHold hold, WorldPlace place, double now)
    {
        if (!hold.Running || now < hold.LookAt)
            return false;

        hold.LookAt = now + 1.0;
        hold.Missing = Cast(place.Point + place.Normal * LookFrom, -place.Normal, 2f * LookFrom) == null ? hold.Missing + 1 : 0;
        return hold.Missing >= 2;
    }

    /// <summary> How far out from a place on a thing the ray starts that looks whether the thing is still there, in metres. </summary>
    private const float LookFrom = 0.08f;

    /// <summary> Every hand of the user's own character (or of the companion named) is switched off, as by the switch in the Touch card's title: the mouse pets and holds nobody with them. </summary>
    private bool HandsOff(string of)
    {
        var name = of.Length > 0 ? of : plugin.Deformer.LocalName;
        return name.Length > 0 && plugin.Configuration.SetupFor(name).Hands is { Count: > 0 } hands && hands.TrueForAll(static hand => !hand.Enabled);
    }

    /// <summary> 0 while off, 1 for one hand, 2 for both hands. </summary>
    private int Mode()
    {
        if (HandsOff(playAs))
            return 0;

        var config = plugin.Configuration;
        if (!config.Works || Plugin.Condition[ConditionFlag.InCombat] || Typing())
            return 0;

        if (KeyDown(config.ActBothKey))
            return 2;
        if (KeyDown(config.ActKey))
            return 1;

        return KeepOn || !AsSelf ? 1 : 0;
    }

    /// <summary> Every frame, from the overlay, before the windows. </summary>
    public void DrawOverlay()
    {
        CheckPlayed();
        var mode = Mode();
        var mouse = ImGui.GetMousePos();
        if (mode != 0 && ImGui.IsMouseClicked(ImGuiMouseButton.Middle))
        {
            // With the button down and a hand or foot on a thing: how the body bends for it. With nothing pressed: what a click uses.
            if (ThingStays())
                FlipBend();
            else if (press == null && (catcherHovered || !ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow)))
                plugin.FlipFeet(inChat: false, by: "the middle mouse button");
        }

        var deformer = plugin.Deformer;
        var list = ImGui.GetBackgroundDrawList();
        var onSkin = press is { Thing: false };
        lock (deformer.Gate)
        {
            Collect(mode != 0);
            KeepUp();
            (overPat, overHold, overThing, limbUnder) = (default, default, default, null);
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

                    // What stands before the skin under the mouse hides it, and so does the user's own foot.
                    if (ThingBeforeSkin(mouse, overPat.Found ? overPat : overHold) || LimbBeforeSkin(mouse))
                        (overPat, overHold) = (default, default);
                    PickLimbs();
                    NearerOnSkin();

                    // Skin first; then a limb of the user's own under the mouse, then a thing: those only with the touch key itself held.
                    ProbeThing(mode, mouse);
                }
                else
                {
                    Follow(mouse);
                }
            }

            DrawMarks(list, mode, mouse);
        }

        SkinEnded(onSkin);
        DrawWorldTrial(list, mouse);
        if (mode == 0 || mine == null)
        {
            catcherHovered = false;

            // The keys let go before the button: a limb on a thing stays there all the same.
            if (ThingStays())
                KeepThing();
            else if (!KeysUpPull(mouse) && !KeepSkin() && !PutBack())
                EndPress();
            SkinEnded(onSkin);
            Status = string.Empty;
            WatchPress();
            return;
        }

        DrawCatcher(mouse, overPat.Found ? overPat : overHold, mode);
        WatchPress();
        Status = press is { Holding: true }
            ? press.Thing ? $"{(press.Feet ? "foot" : "hand")} on the {(press.ThingAt is { } at ? (LinkEngine.PlacedNow(mine.Runtime, at, 0) ?? at).Kind : press.Place)}" : $"holding {(ReferenceEquals(press.Owner, mine) ? AsSelf ? Whose(null, press.Place) : $"their own {press.Place.ToLowerInvariant()}" : !AsSelf && press.Owner.Runtime.IsLocal ? $"your {press.Place.ToLowerInvariant()}" : Whose(press.Owner.Name, press.Place))}"
            : overThing.Found || limbUnder != null || (bodyCount > 0 && rings.Count > 0) ? string.Empty : "nobody near allows it";
    }

    /// <summary> What letting go of a hold does now, and what its key would make of it, in words: the mark itself shows it as a pin in the pad. </summary>
    internal static string StayWords(bool stays, string? key, bool keyHeld)
        => keyHeld ? stays ? "stays when you let go" : "lets go when you do"
            : stays ? key != null ? $"stays when you let go ({key}: lets go)" : "stays when you let go"
            : key != null ? $"{key}: stays when you let go" : string.Empty;

    /// <summary> Somebody's place in words, "Mira's left shoulder"; with nobody named, the user's own: "your own belly". </summary>
    private static string Whose(string? who, string place) => who == null ? $"your own {place.ToLowerInvariant()}" : $"{who}'s {place.ToLowerInvariant()}";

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

    /// <summary> How many pixels nearer the mouse the balls count as being than another place: small as they are, what lies round them would win. </summary>
    private const float BallsFirst = 6f;

    /// <summary> The point on anybody's allowed skin that shows under the mouse, to hold or to pet; the one that faces the user most where two overlap. </summary>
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
                    Out = map.At(node, on) is { } lies ? lies.Out : place.Out, At = shown, AcrossAt = acrossShown, AlongAt = alongShown, Scale = MathF.Max(one.Length(), two.Length()) / Small,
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

    /// <summary> True when this hand or foot gets to a point of a place on a body: on somebody else's as the act is let in by (<see cref="LinkEngine.SkinGets"/>). </summary>
    private static bool Gets(HandState hand, Body body, SpotState spot, Vector3 world, float margin, bool both = false)
        => body.Own ? LinkEngine.ReachesOwn(hand, spot, world, margin) : LinkEngine.SkinGets(hand, body.Owner.Runtime, spot, world, margin, both);

    /// <summary> True when a point of a place on somebody else is on the far side of their body from a hand, where it is not let go to. </summary>
    private static bool FarSide(HandState hand, Body body, SpotState spot, Vector3 world)
        => !body.Own && spot.Found && hand.Found && LinkEngine.FarSideFor(hand, body.Owner.Runtime, spot, world);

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
        // Under a window of the game's own a limb's mark takes no click: the window does.
        var pin = press == null && !GameWindowUnder() ? PinUnder(mouse) : null;
        var skin = over.Found && over.InReach;
        var limb = limbUnder;
        var thing = overThing is { Found: true, InReach: true };
        var take = press != null || skin || pin != null || limb != null || thing;
        catcherTook = take;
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
            if (press == null && (pin != null || skin || limb != null || thing) && ImGui.IsItemActivated())
            {
                var button = ImGui.IsMouseDown(ImGuiMouseButton.Right) && !ImGui.IsMouseDown(ImGuiMouseButton.Left) ? ImGuiMouseButton.Right : ImGuiMouseButton.Left;
                if (pin is { } shown)
                    PickUp(shown, mouse, button);
                else if (skin)
                    Begin(mouse, button, mode == 2);
                else if (limb != null)
                    PickLimb(limb, mouse, button);
                else
                    BeginThing(mouse, button);
            }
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
        TakeHold(started);

        if (both && TwoOnShaft(started, over))
        {
            Pressed(started);
            press = started;
            return;
        }

        Plan(over, started.HasPat, started.PatTwin, started.HasHold, started.TwinSpot, button == ImGuiMouseButton.Right, both, started.Hands);
        for (var i = 0; i < started.Hands.Count; i++)
            started.Hands[i] = started.Hands[i] with { Serial = ++serial };

        Pressed(started);
        press = started;
    }

    /// <summary> Which hands a press on the place under the mouse is for and how they lie there: one, or both with the key for both. Their numbers come when it begins. </summary>
    private void Plan(in Hit over, bool hasPat, SpotState? patTwin, bool hasHold, SpotState? holdTwin, bool rightButton, bool both, List<Doing> into)
    {
        into.Clear();
        var twin = both && rightHand != null && leftHand != null && (!hasPat || patTwin != null) && (!hasHold || holdTwin != null) ? patTwin ?? holdTwin : null;
        var body = over.Body;
        if (twin != null && twin.Found && Reach(body, twin, twin.WorldPos, 1f))
        {
            var rightHere = RightHere(body, over.Spot, over.World, twin);
            into.Add(new Doing(rightHere, 0, false));
            into.Add(new Doing(!rightHere, 0, true));
        }
        else if (both && rightHand != null && leftHand != null && !over.Spot.IsShaft
                 && Gets(rightHand, body, over.Spot, over.World, 1f, both: true) && Gets(leftHand, body, over.Spot, over.World, 1f, both: true))
        {
            var rightIs = RightAside(over.Spot);
            into.Add(new Doing(true, 0, false, rightIs * BothAside));
            into.Add(new Doing(false, 0, false, -rightIs * BothAside));
        }
        else
        {
            var right = rightButton;
            var (wanted, other) = right ? (rightHand, leftHand) : (leftHand, rightHand);
            var (world, spot) = (over.World, over.Spot);

            // The other hand where the one asked for does not get there, or gets there only by folding its arm too far (too near its own shoulder):
            // then its body leans away instead, if the other does not fit either (LinkEngine.TooNear).
            bool GetsThere(HandState hand) => Gets(hand, body, spot, world, 1f) && !FarSide(hand, body, spot, world);
            bool Fits(HandState hand) => GetsThere(hand) && (body.Own || !LinkEngine.TooNear(hand, world));
            if (wanted == null || (other != null && ((!GetsThere(wanted) && GetsThere(other)) || (!Fits(wanted) && Fits(other)))))
                right = !right;
            into.Add(new Doing(right, 0, false));
        }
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

        if (press.Thing)
        {
            FollowThing(mouse);
            return;
        }

        var deformer = plugin.Deformer;
        var down = ImGui.IsMouseDown(press.Button);
        var moved = mouse - press.From;
        var held = ImGui.GetTime() - press.At;
        if (down)
        {
            Remember(mouse);
            thingKeyWas = ThingKey();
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
                // One that was picked up is not bound to the body it is on: it goes on to somebody else, or to a thing.
                if (press is { Picked: true, Hands.Count: 1 } && !Pulling(mouse) && OffSkin(mouse))
                    return;

                if (!MoveHold(mouse))
                {
                    if (!PutBack())
                        EndPress();
                    return;
                }

                foreach (var hand in press.Hands)
                {
                    var (place, on) = hand.Mirrored ? (press.TwinSpot!, press.TwinOn) : (press.HoldSpot, press.HoldOn + new Vector2(hand.Aside, 0f));
                    deformer.HoldOn(mine, hand.Right, hand.Serial, on, Mirror(press.Pull, hand.Mirrored), place.Setup.Name, press.Feet);
                }

                if (Tugs(mouse))
                    return;
            }

            return;
        }

        // Let go over somebody else or a thing, a hand picked up is there now.
        if (LetGoPulls(mouse) || press is not { Thing: false })
            return;

        if (press.Holding)
        {
            // A limb picked up from where it stayed: a quick click takes it off, anything longer puts it down where it now is.
            var clicked = press.Picked && held <= PickTap && moved.Length() < Gesture.WayFrom;
            if (press.Picked ? !clicked : Stays())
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
            var pet = Gesture.Quick((float)held);
            var way = moved.Length() >= Gesture.WayFrom ? Gesture.OnSkin(press.PatAt, press.PatAcrossAt, press.PatAlongAt, Small, moved) : Vector2.Zero;
            foreach (var hand in press.Hands)
            {
                var place = hand.Mirrored ? press.PatTwin! : press.PatSpot;
                var slaps = Slaps(press.Owner, place, press.Feet);
                var (kind, strength, strokes) = slaps ? (ActKind.Slap, Gesture.SlapOf(plugin.Configuration.TouchFeel), 1) : pet;
                var goes = slaps && moved.Length() < Gesture.SwingFrom ? Vector2.Zero : Mirror(way, hand.Mirrored);
                deformer.AskAct(mine, hand.Right, press.Owner, place.Setup.Name, kind, hand.Serial, Mirror(press.PatOn, hand.Mirrored) + new Vector2(hand.Aside, 0f), strength, goes, Vector3.Zero, strokes, press.Feet);
            }
        }

        press = null;
    }

    /// <summary> True when a quick click on this place is a slap rather than a pet: as the user has it (<see cref="Configuration.ClickDoes"/>), and only where a slap may be. </summary>
    private bool Slaps(SceneMember on, SpotState place, bool feet)
        => mine != null && Clicks.Slaps(plugin.Configuration.ClickDoes, place.Setup.Template) && plugin.Deformer.MaySlap(mine, on, place, feet);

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

            // Dragged past what it reaches it goes on along the skin, as near the mouse as it gets.
            var hand = hands[0].Right ? rightHand : leftHand;
            // Nor onto the far side of somebody: a hand does not go there, and would be said to be where it is not.
            bool Far(HandState of, Vector3 at) => hands.Count == 1 && !of.Foot && FarSide(of, body, map.Nodes[node].Spot, at);
            if (hand != null && hands.Count == 1 && !body.Own && !map.Nodes[node].Spot.IsShaft && (!Gets(hand, body, map.Nodes[node].Spot, there.At, 1.05f) || Far(hand, there.At))
                && NearestOn(hand, body, map, ref node, ref on) && map.At(node, on) is { } near)
                (there, beyond) = (near, Vector3.Zero);
            if (hand == null || (Gets(hand, body, map.Nodes[node].Spot, there.At, 1.05f, both: hands.Count > 1) && !Far(hand, there.At)))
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

    /// <summary> A press on the mark of a limb that stays: the limb is in the hand again, to move it or, with a quick click, to take it off. </summary>
    private void PickUp(PinShown pin, Vector2 mouse, ImGuiMouseButton button)
    {
        var hold = pin.Hold;
        if (hold.World is { } place)
        {
            PickThing(hold, place, pin.At - mouse, mouse, button);
            return;
        }

        var owner = mine != null ? plugin.Deformer.Find(hold.Owner) : null;
        var body = owner != null ? BodyOf(owner) : null;
        SpotState? spot = null;
        for (var node = 0; body != null && node < body.Hold.Count; node++)
        {
            if (string.Equals(body.Hold.Nodes[node].Spot.Setup.Name, hold.Place, StringComparison.Ordinal))
                spot = body.Hold.Nodes[node].Spot;
        }

        // One that waits to come back, or whose place the mouse cannot follow now, only comes off.
        if (!hold.Running || owner == null || spot == null || !Staying.Remove(hold))
        {
            Lift(hold);
            return;
        }

        var started = new Press
        {
            Owner = owner, Button = button, From = mouse, At = ImGui.GetTime(), Place = hold.Place, Feet = hold.Feet,
            HasHold = true, Holding = true, Picked = true, Back = hold, HoldSpot = spot, HoldOn = hold.On,
        };
        started.Hands.Add(new Doing(hold.Right, hold.Serial, false));
        TakeHold(started);
        press = started;
    }

    /// <summary> How long a press on the mark of a limb that stays may last and still be a click that takes it off, in seconds. </summary>
    private const double PickTap = 0.3;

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
            // Only this press's own limbs: the others that stay go on staying.
            var deformer = plugin.Deformer;
            lock (deformer.Gate)
            {
                if (Holder(playAs) is { } me)
                {
                    foreach (var hand in press.Hands)
                        deformer.LetGo(me, hand.Right, hand.Serial, press.Feet);
                }
            }
        }

        press = null;
    }

    /// <summary> A limb picked up from where it stayed, cut short (the key let go, hidden, the place lost): it stays again, where it now is. True when there was one. </summary>
    private bool PutBack()
    {
        if (press is not { Picked: true, Back: { } back, HasHold: true })
            return false;

        (back.Place, back.On, back.Running) = (press.HoldSpot.Setup.Name, press.HoldOn, true);
        if (!Staying.Contains(back))
            Staying.Add(back);
        SavePin(back, press.HoldSpot.Adult);
        press = null;
        return true;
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
        withFeet = press?.Feet ?? config.TouchWith == Configuration.TouchFeet;
        var auto = press == null && config.TouchWith == Configuration.TouchAuto;
        (rightFoot, leftFoot) = (null, null);

        var now = Environment.TickCount64;
        if (!on || !config.Works || deformer.LastStepAt == 0 || now - deformer.LastStepAt > StaleAfterMs)
            return;

        var me = Holder(playAs);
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
            if (own ? !deformer.MaySelfOf(me) || me.Hidden || withFeet : !other.Present || !deformer.MayLink(me, other) || (withFeet && !other.Runtime.Setup.FeetToo))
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

                    var reached = config.ActRings == 2 && (Reach(body, place.Spot, place.At, 1f) || (auto && FootReach(body, place.Spot, place.At)));
                    rings.Add(new Ring(at, reached, place.Spot, (acrossAt - at) / Step, (alongAt - at) / Step));
                }
            }
        }
    }

    /// <summary> How many points of the outline go to each part of a shaft between two of its bones, and round its tip. </summary>
    private const int ShaftSteps = 6, TipSteps = 10;

    /// <summary> How far off a shaft's skin the line round it is drawn, in pixels. </summary>
    private const float ShaftLineOff = 2f;

    /// <summary> A soft line along both sides of a shaft and round its tip, as thick as it shows and curved as it is; open at the base, where it fades out. </summary>
    private static void DrawShaftLine(ImDrawListPtr list, in Ring ring, Vector4 tone, float alpha, bool dashed = false)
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

            wide[i] = spot.ShaftRadius[i] * scale + ShaftLineOff;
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
                // The last part narrows as a round end does, not as a cone.
                half[m++] = wide[i] + (wide[i + 1] - wide[i]) * (i == n - 2 && wide[i + 1] < wide[i] ? 1f - MathF.Sqrt(1f - t * t) : t);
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

        Faded(list, points[..count], shown[..count], tone, alpha, 1.8f * S, dashed);
    }
}
