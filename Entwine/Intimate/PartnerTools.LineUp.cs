using System;
using System.Collections.Generic;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Intimate;

/// <summary>
/// Line up: one per partner, the partner drawn on the user's spot at an offset, with nudges kept for the session.
/// With or without intimate mode, before a plug is in and with adult content off; intimate mode starting or ending
/// changes nothing here. It ends by its own rules only (see <see cref="LineUpState"/>), when Entwine is switched off
/// (easing out once the user's own hands and plugs let go, see <see cref="FrameLineUp"/>), and at once when Entwine
/// lets go of every bone, on a zone change and on a logout. A player is moved only in how this screen
/// draws them (bones in the pose, see <see cref="LineUpDriver"/>); a companion of the user's own is put in place by
/// the companion service. The user's own character is never moved.
/// </summary>
internal sealed partial class PartnerTools
{
    /// <summary> One partner's line-up. </summary>
    private sealed class LineUpOf
    {
        public readonly LineUpState State = new();

        // Shown at the last frame, for the log's one line as it begins to show.
        public bool Shown;

        // A companion of the user's own, as the scene last had it.
        public bool Companion;

        // For pairing: the change number last looked at, and when the line-up was last on, easing out or changed (the tools' clock).
        public ushort SeenRev;
        public long BusyAt = long.MinValue;
    }

    private readonly Dictionary<string, LineUpOf> lineUps = new(StringComparer.Ordinal);
    private readonly LineUpDriver lineUpDriver = new();
    private bool lineUpFailureTold;

    // How long Entwine has been switched off while the frame still draws, in seconds.
    private float offFor;

    // Every other scene character with a place in the game's object table, as the last frame had it: for pairing.
    private readonly List<(string Name, int Index, ulong Id, bool Companion)> seated = new();

    // ---- the presses ----

    /// <summary> The user turned the line-up with this partner on or off, with the gate held. The partner may not be drawn right now (<see cref="ToolPartner.Here"/>). </summary>
    private ToolSaid LineUpToggled(in ToolPartner partner, long now)
    {
        var first = ToolsView.FirstName(partner.Name);
        if (IsOwn(partner.Name))
            return new ToolSaid(false, "That is you.");

        var line = LineUpFor(partner.Name);
        var state = line.State;
        if (!state.On)
        {
            var why = WhyNoLineUp(partner, now);
            if (why.Length > 0)
                return new ToolSaid(false, why);
        }

        state.Toggle();
        line.Companion = partner.Companion;
        Told(partner.Name, state.On ? IntimateDid.LinedUp : IntimateDid.LetGo, IntimateWho.Me);
        FileLog.Write($"line-up: {(state.On ? "on" : "off")} with {partner.Name} (pressed here; {LineUpMath.Describe(state.View)})");
        return new ToolSaid(true, state.On ? $"Lined up with {first}." : $"Let go of {first}.");
    }

    /// <summary> One nudge of the line-up with this partner, in the user's own frame, with the gate held. False when it changed nothing. </summary>
    private bool LineUpNudged(in ToolPartner partner, LineUpAxis axis, int direction, bool big)
    {
        if (!lineUps.TryGetValue(partner.Name, out var line) || !line.State.On || !line.State.Nudge(axis, direction, big))
            return false;

        FileLog.Write($"line-up: nudge {axis} {(direction > 0 ? "+" : "-")}{(big ? " (big)" : string.Empty)} for {partner.Name}: {LineUpMath.Describe(line.State.View)}");
        return true;
    }

    /// <summary> The line-up with this partner back to the same spot, facing the same way, with the gate held. </summary>
    private ToolSaid LineUpReset(in ToolPartner partner)
    {
        var first = ToolsView.FirstName(partner.Name);
        if (!lineUps.TryGetValue(partner.Name, out var line) || !line.State.Reset())
            return new ToolSaid(false, $"Nudges for {first} are at zero already.");

        FileLog.Write($"line-up: nudges reset for {partner.Name}");
        return new ToolSaid(true, $"Nudges for {first} reset.");
    }

    // ---- what the windows show ----

    /// <summary> The line-up part of the partner's view, with the gate held. </summary>
    private void FillLineUp(LineUpView view, in ToolPartner partner, long now)
    {
        lineUps.TryGetValue(partner.Name, out var line);
        var state = line?.State;
        var on = state is { On: true };
        var why = on ? WhyDim(partner.Name, now) : WhyNoLineUp(partner, now);
        view.On = on;
        view.May = why.Length == 0;
        view.WhyNot = why;

        // Both screens: a pair in sight whose Entwine knows the line-up. A companion, somebody without Entwine or a
        // pair from before it: this screen only. A pair whose screen has said nothing yet: neither, the words say "if".
        var reach = partner.Companion ? Reach.Here : ReachOf(partner.Name, ToolsWire.Knows.LineUp);
        view.Both = reach == Reach.Both;
        view.Alone = reach == Reach.Here;
        view.Offset = state?.View ?? LineUpOffset.Zero;
        view.Ended = state is { On: false } ? state.Ended : string.Empty;
    }

    /// <summary> Why the line-up with this partner cannot be turned on right now, in a few words; empty when it can. </summary>
    private string WhyNoLineUp(in ToolPartner partner, long now)
    {
        var dim = WhyDim(partner.Name, now);
        if (dim.Length > 0)
            return dim;
        if (ownPlace == null)
            return "You need to be drawn.";
        if (!partner.Here)
            return "Both of you need to be drawn.";
        if (float.IsFinite(partner.Distance) && partner.Distance > LineUpState.FarEnd)
            return FormattableString.Invariant($"{ToolsView.FirstName(partner.Name)} is {partner.Distance:F1} m away. Stand within 3 m.");
        return string.Empty;
    }

    /// <summary> Why the button does nothing at all, whether the line-up is on or off: it broke, or the climax. Empty while it may be pressed. </summary>
    private string WhyDim(string name, long now)
    {
        if (!lineUpDriver.Works)
            return "Line up stopped working. The log says why.";
        return InClimax(name) ? "Not during the climax." : string.Empty;
    }

    // ---- the frame ----

    /// <summary>
    /// Line up's part of the frame on its own: an error in it switches Line up off for the session, with one line in
    /// the log, and the rest of Entwine goes on. Who sits where is still noted after that, so pairing can tell a
    /// paired partner that it ended.
    /// </summary>
    private void FrameLineUpSafely(IReadOnlyList<SceneMember> scene, SceneMember? own, bool live, float dt)
    {
        try
        {
            FrameLineUp(scene, own, live, dt);
        }
        catch (Exception e)
        {
            lineUpDriver.Fail($"{e.GetType().Name}: {e.Message}");
        }

        if (lineUpDriver.Failure == null || lineUpFailureTold)
            return;

        lineUpFailureTold = true;
        FileLog.Write($"line-up: switched off for this session ({lineUpDriver.Failure})");
        try
        {
            StopLineUp("Line up stopped working");
        }
        catch (Exception)
        {
            // Nothing is drawn elsewhere either way: the driver bakes nothing once it failed.
        }
    }

    /// <summary>
    /// Once a frame in the render hook, with the gate held: the rules for when a line-up ends, and the partner drawn
    /// where it goes. Entwine switched off ends every line-up; what shows waits on the user's spot while the user's own
    /// hands, hug and plugs ease out (<see cref="LineUpDriver.LinksWeigh"/>, at most <see cref="LineUpState.OffHoldMost"/>),
    /// then eases out as after a press, so nothing on either body jumps. Once the frame no longer draws (fully off),
    /// whatever is left stops at once.
    /// </summary>
    private void FrameLineUp(IReadOnlyList<SceneMember> scene, SceneMember? own, bool live, float dt)
    {
        if (!live && own == null)
        {
            // Who sits where is kept as it was, so pairing can still tell a paired partner that it ended.
            offFor = 0f;
            StopLineUp("Entwine is off");
            return;
        }

        if (live)
        {
            offFor = 0f;
        }
        else
        {
            EndLineUps("Entwine is off");
            offFor += float.IsFinite(dt) ? Math.Max(dt, 0f) : 0f;
        }

        var holdOut = !live && offFor < LineUpState.OffHoldMost && LineUpDriver.LinksWeigh(own?.Runtime);
        seated.Clear();
        for (var i = 0; i < scene.Count; i++)
        {
            var member = scene[i];
            if (ReferenceEquals(member, own) || member.Runtime.IsLocal || !member.Slot.IsSet)
                continue;

            seated.Add((member.Name, member.Slot.ObjectIndex, member.Slot.GameObjectId, member.FromCompanion));
        }

        // Nothing left over from a frame whose step did not get as far as the bake.
        lineUpDriver.Drop();
        if (lineUps.Count == 0)
            return;

        FrameProbe?.Invoke("lineup");
        var ownEditor = own?.Runtime.Editor;
        var ownAt = plugin.Deformer.GamePlaceOf(own);
        foreach (var (name, line) in lineUps)
        {
            var state = line.State;
            if (!state.On && !state.Showing)
            {
                line.Shown = false;
                continue;
            }

            var member = MemberNamed(scene, name, own);
            if (member != null)
                line.Companion = member.FromCompanion;

            var wasOn = state.On;
            var ended = lineUpDriver.Place(state, ownEditor, ownAt, member?.Runtime.Editor, plugin.Deformer.GamePlaceOf(member), line.Companion, member == null, dt, out var ask, holdOut);
            if (ended && wasOn)
            {
                var why = state.Ended.Length > 0 ? state.Ended : "it could not be drawn";
                FileLog.Write($"line-up: let go by itself ({why}), with {name}");
                Told(name, IntimateDid.LetGo, IntimateWho.Nobody, why);
            }

            // Once as it begins to show, for the log: who, and how far from where the game has them.
            var showing = lineUpDriver.DrewThisFrame || ask != null;
            if (showing && !line.Shown)
            {
                FileLog.Write(ask != null
                    ? $"line-up: {name} (a companion) stands on your spot"
                    : FormattableString.Invariant($"line-up: {name} is drawn on your spot ({LineUpMath.Describe(state.View)}); where the game has them is {LineUpMath.Across(ownAt, plugin.Deformer.GamePlaceOf(member)):F2} m from you"));
            }

            line.Shown = showing;
            if (ask is { } spot)
                plugin.Companions?.AskLineUp(name, spot);
        }
    }

    /// <summary>
    /// Right after the engine's step in the render hook, with the gate held: the partners drawn somewhere else this
    /// frame have their bones moved there. The only thing Line up writes.
    /// </summary>
    public void Bake() => lineUpDriver.Bake();

    /// <summary>
    /// Every line-up that is on ends, for a reason in a few words for the log and the status line, and what shows
    /// eases out as after a press (see <see cref="FrameLineUp"/>): Entwine switched off. May come every frame. With the gate held.
    /// </summary>
    private void EndLineUps(string why)
    {
        foreach (var (name, line) in lineUps)
        {
            if (!line.State.On)
                continue;

            line.State.EndBy(why);
            FileLog.Write($"line-up: switched off ({why}), with {name}");
            Told(name, IntimateDid.LetGo, IntimateWho.Nobody, why);
        }
    }

    /// <summary> True while any line-up still shows: on, easing out, or waiting to (see <see cref="FrameLineUp"/>). With the gate held. </summary>
    public bool LineUpShowing
    {
        get
        {
            if (!lineUpDriver.Works)
                return false;

            foreach (var line in lineUps.Values)
            {
                if (line.State.Showing)
                    return true;
            }

            return false;
        }
    }

    /// <summary> Every line-up ends at once, for a reason in a few words for the log and the status line: a zone change, a logout, Entwine stopped or closed, or switched off with nothing drawn any more. May come twice in a row. With the gate held. </summary>
    private void StopLineUp(string why)
    {
        lineUpDriver.Drop();
        foreach (var (name, line) in lineUps)
        {
            line.Shown = false;
            if (!line.State.Stop(why))
                continue;

            FileLog.Write($"line-up: switched off ({why}), with {name}");
            Told(name, IntimateDid.LetGo, IntimateWho.Nobody, why);
        }
    }

    private LineUpOf LineUpFor(string name)
    {
        if (!lineUps.TryGetValue(name, out var line))
            lineUps[name] = line = new LineUpOf();
        return line;
    }

    private static SceneMember? MemberNamed(IReadOnlyList<SceneMember> scene, string name, SceneMember? own)
    {
        for (var i = 0; i < scene.Count; i++)
        {
            var member = scene[i];
            if (member.Name == name && !ReferenceEquals(member, own) && !member.Runtime.IsLocal)
                return member;
        }

        return null;
    }

    /// <summary> The user's own character, by the name the scene has for it. </summary>
    private bool IsOwn(string name) => plugin.Deformer.LocalName.Length > 0 && name == plugin.Deformer.LocalName;

    // ---- pairing ----

    /// <summary> The scene's name for the character at this place in the game's object table; null for none. With the gate held. </summary>
    private string? SeatedAt(int objectIndex, ulong gameObjectId, out bool companion)
    {
        foreach (var (name, index, id, isCompanion) in seated)
        {
            if (index == objectIndex && id == gameObjectId)
            {
                companion = isCompanion;
                return name;
            }
        }

        companion = false;
        return null;
    }

    /// <summary>
    /// For pairing, on the game's main thread: whether the pair at this place in the game's object table is to be read
    /// and written to for the line-up (PairService.ToolsPairs): one a line-up was pressed with on either screen this
    /// session, while it is on or easing out, and until <paramref name="quiet"/> milliseconds after it went off with
    /// nothing changed since, so that its end, Entwine switched off included, reaches them too. Cheap.
    /// </summary>
    public bool LineUpListens(int objectIndex, ulong gameObjectId, long quiet)
    {
        lock (gate)
        {
            if (SeatedAt(objectIndex, gameObjectId, out var companion) is not { } name || companion || !lineUps.TryGetValue(name, out var line) || !line.State.Touched)
                return false;

            var now = Clock();
            var state = line.State;
            if (state.On || state.Showing || state.Dirty || state.Rev != line.SeenRev || line.BusyAt == long.MinValue)
                (line.SeenRev, line.BusyAt) = (state.Rev, now);

            return (now - line.BusyAt) / 1000 <= quiet;
        }
    }

    /// <summary>
    /// For pairing, on the game's main thread, every frame for each pair in sight: what the line-up with them is to
    /// say, and whether it changed since they were last told. False when they are nobody in the scene, or the line-up
    /// with them was never pressed: then nothing of it goes to them.
    /// </summary>
    public bool TryShareLineUp(int objectIndex, ulong gameObjectId, out LineUpShared said, out bool dirty)
    {
        (said, dirty) = (default, false);
        lock (gate)
        {
            if (SeatedAt(objectIndex, gameObjectId, out var companion) is not { } name || companion
                || !lineUps.TryGetValue(name, out var line) || !line.State.Touched)
                return false;

            (said, dirty) = (line.State.Share(), line.State.Dirty);
            return true;
        }
    }

    /// <summary> Pairing has the last change of the line-up with the pair at this place and writes it at once. </summary>
    public void LineUpTold(int objectIndex, ulong gameObjectId)
    {
        lock (gate)
        {
            if (SeatedAt(objectIndex, gameObjectId, out _) is { } name && lineUps.TryGetValue(name, out var line))
                line.State.Dirty = false;
        }
    }

    /// <summary>
    /// The screen of the pair at this place in the game's object table said this of the line-up with the user. True
    /// when it changed anything here. Only from a character of the scene who is not a companion; Entwine switched off
    /// takes nothing.
    /// </summary>
    /// <param name="theirsWinsTies"> Of two changes made at the same moment theirs counts: true on exactly one of the two screens. </param>
    public bool HearLineUp(int objectIndex, ulong gameObjectId, in LineUpShared theirs, bool theirsWinsTies)
    {
        if (!plugin.Configuration.Enabled)
            return false;

        lock (gate)
        {
            if (SeatedAt(objectIndex, gameObjectId, out var companion) is not { } name || companion || IsOwn(name))
                return false;

            var line = LineUpFor(name);
            var wasOn = line.State.On;
            var (apart, touched, heardBefore) = (line.State.CountedApart(theirs), line.State.Touched, line.State.Heard);
            var changed = line.State.Hear(theirs, theirsWinsTies);

            // Once per plugin started anew on either screen, for the log: whose word counts from here on.
            if (apart && touched)
            {
                FileLog.Write(heardBefore != 0
                    ? $"line-up: {name}'s Entwine started anew; {(changed ? "took what their screen says" : "their screen says the same")} ({(line.State.On ? "on" : "off")}, {LineUpMath.Describe(line.State.View)})"
                    : $"line-up: first word from {name}'s screen; kept what you pressed here ({(line.State.On ? "on" : "off")}, {LineUpMath.Describe(line.State.View)})");
            }

            if (!changed)
                return false;

            if (line.State.On != wasOn)
                Told(name, line.State.On ? IntimateDid.LinedUp : IntimateDid.LetGo, IntimateWho.Partner);
            return true;
        }
    }

    // ---- for the checks ----

    /// <summary> The line-up with a partner as it stands, by the scene's name for them; null when there is none. With the gate held, or offline. </summary>
    internal LineUpState? LineUpWith(string name) => lineUps.TryGetValue(name, out var line) ? line.State : null;

    /// <summary> Why Line up stopped working for the session; null while it works. </summary>
    internal string? LineUpFailure => lineUpDriver.Failure;
}
