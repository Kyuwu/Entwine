using System;
using System.Collections.Generic;
using Entwine.Deform;
using Entwine.Pairs;

namespace Entwine.Cum;

/// <summary> What bodies hold inside, beside what is drawn: the user's own and their companions' are counted here, a pair's comes as they say it. </summary>
internal sealed partial class CumService
{
    /// <summary> What each body here holds. With the deformer's gate held. </summary>
    public CumHeld Held { get; } = new();

    /// <summary> Something is in from this deep on, in metres: as for what is drawn. </summary>
    private const float InFrom = 0.001f;

    /// <summary> Who gives, for a floating friend: this and which one it is. No body has such a key. </summary>
    private const ulong FriendGives = ulong.MaxValue - 16;

    /// <summary> The user's own body, also while it is not drawn for a moment; 0 until it was here, and after a logout. </summary>
    private ulong heldKey;

    // ---- the user's plugs ---------------------------------------------------------------------------------------------------------------------------------

    /// <summary> What <see cref="Plug"/> says when it went ahead. </summary>
    public const string PlugsIn = "Plug in.", PlugsOut = "Plug out.";

    /// <summary> Puts the user's plug in or takes it out: of one opening (0 vagina, 1 anus), or below 0 of all they have. With no "on" it goes the other way. Says what it did. </summary>
    public string Plug(int only = -1, bool? on = null)
    {
        if (!On)
            return plugin.Configuration.Works ? "Cum is off." : plugin.Configuration.OffWords;
        if (ownKeptOut)
            return KeptOutWords;

        lock (asks)
        {
            var any = false;
            for (var o = 0; o < CumHeld.Openings; o++)
                any |= ownOpen[o] && (only < 0 || only == o);
            if (!any)
                return only switch { 0 => "Your character has no vagina switched on.", 1 => "Your character has no anus switched on.", _ => "Your character has no vagina or anus switched on." };

            // Of two the plugs go the same way: out while either is in.
            var puts = on ?? !(ownPlugs[0] && ownOpen[0] && only != 1 || ownPlugs[1] && ownOpen[1] && only != 0);
            for (var o = 0; o < CumHeld.Openings; o++)
            {
                if (ownOpen[o] && (only < 0 || only == o))
                    (plugAsked[o], ownPlugs[o]) = (puts ? 1 : -1, puts);
            }

            return puts ? PlugsIn : PlugsOut;
        }
    }

    /// <summary> Which openings the user has on, where their plugs are, and what was asked of those since the last step: 1 in, -1 out. With "asks" held. </summary>
    private readonly bool[] ownOpen = new bool[CumHeld.Openings], ownPlugs = new bool[CumHeld.Openings];
    private readonly int[] plugAsked = new int[CumHeld.Openings];

    /// <summary> Something fills the user that can go out now; the count says so; they push already; and they hold something at all. </summary>
    private volatile bool ownMayPush, ownHeldMayPush, ownPushes, ownHolds;

    /// <summary> The user has this opening on, as last seen: a body drawn anew has it on meanwhile. </summary>
    public bool OwnOpen(int opening)
    {
        lock (asks)
            return ownOpen[opening];
    }

    /// <summary> A body that takes no part in anything for adults is near the user: nothing of this shows, and nothing is asked for. </summary>
    public bool OwnKeptOut => ownKeptOut;

    /// <summary> What one of the user's openings holds. With the deformer's gate held. </summary>
    public HeldNow OwnNow(int opening) => ownKeptOut ? default : Held.Of(heldKey, opening);

    /// <summary> What the openings of the user and of whoever they are with hold, for the menu's places. One that waits is not shown, as on Overview. With the deformer's gate held. </summary>
    public void FillHolds(HeldNow[] own, HeldNow[] theirs, string partner)
    {
        var key = Keeps && partner.Length > 0 ? KeyOf(partner) : 0;
        for (var o = 0; o < CumHeld.Openings; o++)
        {
            own[o] = Keeps ? OwnNow(o) : default;
            theirs[o] = key != 0 && Held.Of(key, o) is { Is: not HeldIs.Waits } now ? now : default;
        }
    }

    /// <summary> What a body holds in its vagina (0) or anus (1), for what stays of it on the body (LinkEngine.SayHolds). With the deformer's gate held. </summary>
    public HeldNow HeldOf(string name, int opening) => Keeps ? Held.Of(KeyOf(name), opening) : default;

    /// <summary> Every opening here that stays open for what it holds shows it, as wide as the engine has its edge this frame (CumSim.Brim). </summary>
    private void BrimOpenings()
    {
        for (var b = 0; b < World.Bodies; b++)
        {
            ref readonly var who = ref World.WhoAt(b);
            var member = World.MemberAt(b);
            if (who.NoAdult || member.KeptOut != KeptOut.No)
                continue;

            foreach (var socket in member.Sockets)
            {
                var opening = socket.Setup.Template == PartTemplates.Vagina ? 0 : socket.Setup.Template == PartTemplates.Anus ? 1 : -1;

                // By the count as it is now: what the engine was told is from before this step cleaned anything.
                if (opening >= 0 && socket.Found && Held.Of(who.Key, opening) is { Plug: false } now && LinkEngine.StaysOpenFor(socket.Setup, now.Loads) > 0f)
                    Sim.Brim(who.Key, opening, now.Loads, Held.GiverOf(who.Key, opening), LinkEngine.OpenHalfOf(socket));
            }
        }
    }

    /// <summary> Whether what the user holds can be pushed out now; and else why not, in words. </summary>
    public bool MayPushHeld(out string why)
    {
        why = !plugin.Configuration.Works ? plugin.Configuration.OffWords : ownKeptOut ? KeptOutWords : ownHeldMayPush ? string.Empty
            : ownPushes ? "Already pushing out." : ownHolds ? InYouWords : "Nothing to push out.";
        return why.Length == 0;
    }

    /// <summary> Which opening is pushed out as it is drawn: the first that is filled and has nobody in it, by the count for the two it counts. Below 0 for none. </summary>
    private int DrawnToPush()
    {
        for (var s = 0; s < CumSim.Openings; s++)
        {
            if (Sim.MayPush(ownKey, s) && !Held.SomebodyIn(ownKey, s))
                return s;
        }

        return -1;
    }

    private void AskedPlugs()
    {
        for (var o = 0; o < CumHeld.Openings; o++)
        {
            int asked;
            lock (asks)
                (asked, plugAsked[o]) = (plugAsked[o], 0);
            if (asked == 0 || ownKeptOut)
                continue;

            Held.Plug(heldKey, o, asked > 0);
            FileLog.Write($"cum: plug {(asked > 0 ? "in" : "out of")} your {CumSim.OpeningName(o)}");
        }
    }

    // ---- each frame ---------------------------------------------------------------------------------------------------------------------------------------

    /// <summary> Every frame, cum on or not: in a fight or a duty what is held stays, and with cum, adult content or Entwine off, or after a logout, it is gone. </summary>
    private void KeepHeld(IReadOnlyList<SceneMember> scene, float dt)
    {
        if (!loggedOut && Keeps)
        {
            if (On)
                return;

            // It rests: the user's own stands still, and what pairs say goes on.
            for (var i = 0; i < scene.Count; i++)
            {
                if (scene[i].Runtime.IsLocal)
                    ownKeptOut = scene[i].Runtime.KeptOut != KeptOut.No;
            }

            TakeHeld(scene);
            KeepToPicks(heldKey);

            // Somebody paused meanwhile: their share goes now, and what is drawn once cum runs again.
            if (!parted.IsEmpty)
            {
                foreach (var gone in parted)
                    LetGoOf(KeyOf(gone));
            }

            Held.Tick(dt);
            lock (asks)
                SayHeld(still: true);
            return;
        }

        (loggedOut, heldKey) = (false, 0);
        Held.ForgetAll();
        ruled.Clear();
        ownHolds = false;
        lock (asks)
        {
            Array.Clear(plugAsked);
            Array.Clear(ownPlugs);
            Array.Clear(ownOpen);
            heardHeld.Clear();
            SayHeld(still: false);
        }
    }

    /// <summary> What is held is kept: cum, adult content and Entwine are on, and nothing went wrong. A fight or a duty takes nothing of it. </summary>
    private bool Keeps => plugin.Configuration is { Enabled: true, AdultContent: true, CumEnabled: true } && Fault.Length == 0;

    /// <summary> One pulse inside a body: counted for the user and their companions. A pair says it of their own body. </summary>
    private void Hold(int receiver, int opening, float strength, int pulse, ulong look, ulong friend = 0)
    {
        ref readonly var who = ref World.WhoAt(receiver);
        if (opening < CumHeld.Openings && !who.NoAdult && (who.Local || who.Companion))
            Held.Add(who.Key, opening, strength, Sim.MuchOf(look), pulse, friend != 0 ? friend : look, friend != 0);
    }

    /// <summary> For how long the user's own body was not drawn, in seconds. </summary>
    private float awayFor;

    /// <summary> With the body gone for longer than this, pairs are told that it stands still. </summary>
    private const float AwayAfter = 2f;

    /// <summary> Switched off, not only out of sight for a moment. </summary>
    private static bool IsOff(Member member, int opening)
    {
        var template = opening == 0 ? PartTemplates.Vagina : PartTemplates.Anus;
        foreach (var socket in member.Sockets)
        {
            if (socket.Setup.Enabled && socket.Setup.Template == template)
                return false;
        }

        return true;
    }

    private void StepHeld(float dt)
    {
        Held.Tick(dt);
        if (ownKey != 0)
            heldKey = ownKey;
        var speed = plugin.Configuration.HeldDrips;
        Span<bool> open = stackalloc bool[CumHeld.Openings];
        for (var b = 0; b < World.Bodies; b++)
        {
            ref readonly var who = ref World.WhoAt(b);
            if (who.NoAdult || !(who.Local || who.Companion))
                continue;

            var member = World.MemberAt(b);
            // Kept out of one opening on purpose says nothing of the strokes in the other.
            var outOf = LinkEngine.IntimateLinkOf(member) is { Gives: false, Outside: true, Socket: { } beside } ? beside.Setup.Template : null;
            for (var o = 0; o < CumHeld.Openings; o++)
            {
                var off = IsOff(member, o);
                if (off)
                    Held.SwitchedOff(who.Key, o);
                else if (World.OpeningOf(b, o, out var opening))
                    Held.See(who.Key, o, opening.Depth > InFrom, outOf == (o == 0 ? PartTemplates.Vagina : PartTemplates.Anus), member.KeptOut != KeptOut.No, speed, dt);
                open[o] |= !off && who.Key == ownKey;
            }
        }

        var (held, other) = (Held.Of(heldKey, 0), Held.Of(heldKey, 1));
        ownHeldMayPush = Held.MayPush(heldKey);
        ownMayPush = ownHeldMayPush || ownKey != 0 && DrawnToPush() >= 0;
        ownPushes = held.Is == HeldIs.Pushed || other.Is == HeldIs.Pushed;
        ownHolds = held.Loads > 0f || other.Loads > 0f;
        awayFor = ownKey != 0 ? 0f : awayFor + dt;
        lock (asks)
        {
            if (ownKey != 0)
                open.CopyTo(ownOpen);
            // One that was asked for after this step took the asks is on its way: the switch does not fall back meanwhile.
            ownPlugs[0] = plugAsked[0] != 0 ? ownPlugs[0] : held.Plug;
            ownPlugs[1] = plugAsked[1] != 0 ? ownPlugs[1] : other.Plug;
            SayHeld(still: awayFor > AwayAfter);
        }

        BrimOpenings();
    }

    // ---- to pairs and from them ---------------------------------------------------------------------------------------------------------------------------

    /// <summary> What pairs are told of the user's own body, and its number: it is news when that is another one. With "asks" held. </summary>
    private HeldSaid heldSaid;
    private int heldVersion;
    private (ulong Key, int Version, bool Still) heldFrom;

    /// <summary> Says it anew; still: the count does not run now. With "asks" held. </summary>
    private void SayHeld(bool still)
    {
        var from = (heldKey, Held.VersionOf(heldKey), still);
        if (from != heldFrom)
            heldVersion++;
        (heldSaid, heldFrom) = (Held.Say(heldKey, still), from);
    }

    /// <summary> For pairing, every frame: what the user's own body holds, and whether that is news since "seen". </summary>
    public HeldSaid HeldFor(ref int seen, out bool news)
    {
        lock (asks)
        {
            news = seen != heldVersion;
            seen = heldVersion;
            return heldSaid;
        }
    }

    private readonly struct HeardHeld(int index, ulong id, HeldSaid said, int age)
    {
        public readonly int Index = index;
        public readonly ulong Id = id;
        public readonly HeldSaid Said = said;
        public readonly long At = Environment.TickCount64 - age;
    }

    /// <summary> The newest word of each pair that was not taken yet: one who only just came in sight is not in the scene for a moment. </summary>
    private readonly List<HeardHeld> heardHeld = new();

    /// <summary> At most so many wait: more than there are people round one. </summary>
    private const int MostHeard = 64;

    /// <summary> What a pair says that their own body holds, "age" milliseconds ago. </summary>
    public void HearHeld(int objectIndex, ulong gameObjectId, in HeldSaid said, int age)
    {
        if (!Keeps)
            return;

        lock (asks)
        {
            heardHeld.RemoveAll(heard => heard.Id == gameObjectId);
            if (heardHeld.Count >= MostHeard)
                heardHeld.RemoveAt(0);
            heardHeld.Add(new HeardHeld(objectIndex, gameObjectId, said, age));
        }
    }

    private void TakeHeld(IReadOnlyList<SceneMember> scene)
    {
        lock (asks)
        {
            for (var h = heardHeld.Count - 1; h >= 0; h--)
            {
                var heard = heardHeld[h];
                var ago = MathF.Max(Environment.TickCount64 - heard.At, 0) / 1000f;
                if (Hears(scene, heard, ago) || ago > CumHeld.ForgetAfter)
                    heardHeld.RemoveAt(h);
            }
        }
    }

    /// <summary> Takes one pair's word for their body here; false while that is not in the scene with their setup. </summary>
    private bool Hears(IReadOnlyList<SceneMember> scene, in HeardHeld heard, float ago)
    {
        for (var i = 0; i < scene.Count; i++)
        {
            var member = scene[i];
            if (!member.Slot.IsSet || member.Slot.ObjectIndex != heard.Index || member.Slot.GameObjectId != heard.Id || member.FromCompanion
                || member.Runtime is not { NoAdult: false, IsLocal: false, Setup.Adult: true })
                continue;

            Held.Hear(KeyOf(member.Name), heard.Said, ago);
            return true;
        }

        return false;
    }
}
