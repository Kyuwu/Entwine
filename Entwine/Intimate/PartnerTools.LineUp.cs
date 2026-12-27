using System;
using System.Collections.Generic;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Intimate;

/// <summary> Adjust and its Line up: one per partner, one of the two drawn somewhere else against the other than the game has them. Adjust begins where both are; Line up puts the one who moves exactly on the other's spot. </summary>
internal sealed partial class PartnerTools
{
    /// <summary> One partner's line-up. </summary>
    private sealed class LineUpOf
    {
        public readonly LineUpState State = new();

        /// <summary> For a companion, which really stands where it is put: where it stood against the user before. </summary>
        public LineUpOffset Home;

        public bool Shown;

        /// <summary> When it last showed (<see cref="Clock"/>): one of the two who is drawn anew is away for some frames, and that ends nothing. </summary>
        public long ShownAt = long.MinValue / 2;

        public bool Companion;

        public ushort SeenRev;
        public long BusyAt = long.MinValue;

        /// <summary> Their Entwine reads it from as far off as it goes here: one that also says where the one who does not move is. Null before their screen said anything of it. </summary>
        public bool? ReadsFar;
    }

    private readonly Dictionary<string, LineUpOf> lineUps = new(StringComparer.Ordinal);
    private readonly LineUpDriver lineUpDriver = new();
    private bool lineUpFailureTold;

    private float offFor;

    private readonly List<(string Name, int Index, ulong Id, bool Companion)> seated = new();

    /// <summary> The user turned Adjust with this partner on or off, with the gate held. On, it begins right where the two are, so nobody jumps. </summary>
    private ToolSaid LineUpToggled(in ToolPartner partner)
    {
        if (ApartWith(partner.Name) is { } apart)
            return ApartToggled(partner, apart);
        if (lineUps.TryGetValue(partner.Name, out var line) && line.State.On)
            return LetGoOf(line, partner);

        var why = Begun(partner, exact: false);
        return why.Length > 0 ? new ToolSaid(false, why) : new ToolSaid(true, $"Adjust is on with {ToolsView.FirstName(partner.Name)}.");
    }

    /// <summary> Line up, with the gate held: the one who moves exactly on the other's spot, facing the same way. Off, it goes on with that. With <paramref name="orLetGo"/> a line-up that is on lets go instead, nudged since or not. </summary>
    private ToolSaid LinedUpExactly(in ToolPartner partner, bool orLetGo)
    {
        var first = ToolsView.FirstName(partner.Name);
        if (!lineUps.TryGetValue(partner.Name, out var line) || !line.State.On)
        {
            var why = Begun(partner, exact: true);
            return why.Length > 0 ? new ToolSaid(false, why) : new ToolSaid(true, $"Lined up with {first}.");
        }

        if (orLetGo && (line.State.Exact || line.State.Lined))
            return LetGoOf(line, partner);
        if (line.State.Exact)
            return new ToolSaid(false, $"Lined up with {first} already.");

        var dim = WhyDim(partner.Name);
        if (dim.Length > 0)
            return new ToolSaid(false, dim);

        line.State.LineUp();
        Told(partner.Name, IntimateDid.LinedUp, IntimateWho.Me);
        FileLog.Write($"line-up: exactly on one spot with {partner.Name} (pressed here)");
        return new ToolSaid(true, $"Lined up with {first}.");
    }

    /// <summary> On with this partner: exactly on one spot, or as the two are right now. Why not, or empty. </summary>
    private string Begun(in ToolPartner partner, bool exact)
    {
        if (IsOwn(partner.Name))
            return "That is you.";

        var why = WhyNoLineUp(partner);
        if (why.Length > 0)
            return why;

        var line = LineUpFor(partner.Name);
        if (!partner.Companion || !line.State.Showing)
            line.Home = partner.Real;
        line.Companion = partner.Companion;
        line.State.Begin(exact ? LineUpOffset.Zero : RealOf(line, partner));
        Told(partner.Name, DidOf(line.State), IntimateWho.Me);
        FileLog.Write($"line-up: on with {partner.Name} ({(exact ? "exactly on one spot" : "from where both are")}, pressed here; {LineUpMath.Describe(line.State.View)})");
        return string.Empty;
    }

    private ToolSaid LetGoOf(LineUpOf line, in ToolPartner partner)
    {
        line.State.Toggle();
        Told(partner.Name, IntimateDid.LetGo, IntimateWho.Me);
        FileLog.Write($"line-up: off with {partner.Name} (pressed here; {LineUpMath.Describe(line.State.View)})");
        return new ToolSaid(true, $"Let go of {ToolsView.FirstName(partner.Name)}.");
    }

    /// <summary> Where the partner really is against the user: where the game has them, or for a companion that was put somewhere, where it stood before. </summary>
    private static LineUpOffset RealOf(LineUpOf? line, in ToolPartner partner)
        => partner.Companion && line is { State: { On: true } or { Showing: true } } ? line.Home : partner.Real;

    /// <summary> What the line-up came to, for the status line. </summary>
    private static IntimateDid DidOf(LineUpState state) => !state.On ? IntimateDid.LetGo : state.Exact ? IntimateDid.LinedUp : IntimateDid.Adjusts;

    /// <summary> One nudge of the one who moves, in the other's frame, with the gate held: not past where they can still be drawn. </summary>
    private bool LineUpNudged(in ToolPartner partner, LineUpAxis axis, int direction, LineUpStep step)
    {
        if (ApartWith(partner.Name) is { } apart)
            return ApartNudged(partner, apart, axis, direction, step);
        if (!lineUps.TryGetValue(partner.Name, out var line) || !line.State.On || !partner.Here)
            return false;

        var state = line.State;
        if (LineUpMath.AtEdge(axis, direction, state.Rows, state.RealRows(RealOf(line, partner))) || !state.Nudge(axis, direction, step))
            return false;

        FileLog.Write($"line-up: nudge {axis} {(direction > 0 ? "+" : "-")}{(step == LineUpStep.Small ? string.Empty : $" ({step})")} for {partner.Name}: {LineUpMath.Describe(state.View)}");
        return true;
    }

    /// <summary> Reset, with the gate held, with Adjust still on: both where they really are, or for <paramref name="exact"/> on one spot again. </summary>
    private ToolSaid LineUpReset(in ToolPartner partner, bool exact)
    {
        var first = ToolsView.FirstName(partner.Name);
        if (ApartWith(partner.Name) is { } apart)
            return exact ? LinedUpExactly(partner, orLetGo: false) : ApartReset(partner, apart);
        if (!lineUps.TryGetValue(partner.Name, out var line) || !line.State.On)
            return new ToolSaid(false, $"Adjust is not on with {first}.");
        if (exact)
            return LinedUpExactly(partner, orLetGo: false);
        if (!partner.Here)
            return new ToolSaid(false, "Both of you need to be drawn.");

        if (!line.State.Back(RealOf(line, partner)))
            return new ToolSaid(false, $"You and {first} are where you really are already.");

        FileLog.Write($"line-up: back to where both really are, with {partner.Name} ({LineUpMath.Describe(line.State.View)})");
        return new ToolSaid(true, $"You and {first} are where you really are again.");
    }

    /// <summary> The line-up part of the partner's view, with the gate held. </summary>
    private void FillLineUp(LineUpView view, in ToolPartner partner)
    {
        if (ApartWith(partner.Name) is { } apart)
        {
            FillApart(view, partner, apart);
            return;
        }

        view.InAnimation = false;
        lineUps.TryGetValue(partner.Name, out var line);
        var state = line?.State;
        var on = state is { On: true };
        var why = on ? WhyDim(partner.Name) : WhyNoLineUp(partner);
        view.On = on;
        view.May = why.Length == 0;
        view.WhyNot = why;

        var real = RealOf(line, partner);
        var reach = partner.Companion ? Reach.Here : ReachOf(partner.Name, ToolsWire.Knows.LineUp);
        view.Far = !partner.Companion && !LineUpWire.OlderReads(on ? state!.Offset : real);
        if (view.Far && reach == Reach.Both)
            reach = line?.ReadsFar switch { true => Reach.Both, false => Reach.Here, _ => Reach.Maybe };
        view.Both = reach == Reach.Both;
        view.Alone = reach == Reach.Here;
        view.Companion = partner.Companion;
        view.MoveMe = state is { MoveSelf: true } && !partner.Companion;
        view.Offset = state?.Rows ?? LineUpOffset.Zero;
        view.Real = state?.RealRows(real) ?? real;
        view.BothMoved = state != null && state.Still != LineUpOffset.Zero;
        view.Ended = state is { On: false } ? state.Ended : string.Empty;
    }

    /// <summary> Why not with a companion in group pose: it is made anew there and stands still for posing tools, so where Adjust puts it nobody moves it. </summary>
    internal const string StandsForPosing = "In GPose a companion stands still. A posing tool moves it.";

    /// <summary> Why the line-up with this partner cannot be turned on right now, in a few words; empty when it can. </summary>
    private string WhyNoLineUp(in ToolPartner partner)
    {
        var dim = WhyDim(partner.Name);
        if (dim.Length > 0)
            return dim;
        if (partner.Companion && Plugin.ClientState.IsGPosing)
            return StandsForPosing;
        if (ownPlace == null)
            return "You need to be drawn.";
        if (!partner.Here || !partner.Real.IsFinite)
            return "Both of you need to be drawn.";
        if (float.IsFinite(partner.Distance) && partner.Distance > LineUpState.FarEnd)
            return FormattableString.Invariant($"{ToolsView.FirstName(partner.Name)} is {partner.Distance:F1} m away. Stand within 3 m.");
        return string.Empty;
    }

    /// <summary> Why the button does nothing at all, whether the line-up is on or off: it broke, or the climax. </summary>
    private string WhyDim(string name)
    {
        if (!lineUpDriver.Works)
            return "Adjust stopped working. The log says why.";
        if (IsPlaced(name))
            return heldWords;
        return InClimax(name) ? NotInClimax : string.Empty;
    }

    private const string NotInClimax = "Not during the climax.";

    /// <summary> Line up's part of the frame on its own: an error in it switches Line up off for the session, with one line in the log, and the rest of Entwine goes on. </summary>
    private void FrameLineUpSafely(IReadOnlyList<SceneMember> scene, SceneMember? own, bool live, float dt)
    {
        try
        {
            FrameLineUp(scene, own, live, dt);
            FrameSpots(scene, own, live, dt);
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
            StopLineUp("Adjust stopped working");
        }
        catch (Exception)
        {
        }
    }

    /// <summary> Once a frame in the render hook, with the gate held: the rules for when a line-up ends, and the partner drawn where it goes. </summary>
    private void FrameLineUp(IReadOnlyList<SceneMember> scene, SceneMember? own, bool live, float dt)
    {
        if (!live && own == null)
        {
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

            if (state.On && IsPlaced(name))
            {
                var by = heldByUs ? "an animation plays" : "another plugin places you";
                state.EndBy(by);
                FileLog.Write($"line-up: switched off ({(heldByUs ? by : "another plugin places one of the two")}), with {name}");
                Told(name, IntimateDid.LetGo, IntimateWho.Nobody, by);
            }

            if (state.On && line.Companion && Plugin.ClientState.IsGPosing)
            {
                state.EndBy("GPose began");
                FileLog.Write($"line-up: switched off (GPose began, a companion stands still there), with {name}");
                Told(name, IntimateDid.LetGo, IntimateWho.Nobody, "GPose began");
            }

            var wasOn = state.On;
            var ended = lineUpDriver.Place(state, ownEditor, ownAt, member?.Runtime.Editor, plugin.Deformer.GamePlaceOf(member), line.Companion, member == null, dt, out var ask, holdOut);
            if (ended && wasOn)
            {
                var why = state.Ended.Length > 0 ? state.Ended : "it could not be drawn";
                FileLog.Write($"line-up: let go by itself ({why}), with {name}");
                Told(name, IntimateDid.LetGo, IntimateWho.Nobody, why);
                if (state.Moved)
                    plugin.Intimate?.Moved(name);
            }

            var showing = lineUpDriver.DrewThisFrame || ask != null;
            if (showing && !line.Shown)
            {
                FileLog.Write(ask != null
                    ? $"line-up: {name} (a companion) stands where you put it ({LineUpMath.Describe(state.View)})"
                    : state.MoveSelf && !line.Companion
                    ? FormattableString.Invariant($"line-up: you are drawn against {name} ({LineUpMath.Describe(state.Rows)} from them); where the game has you is {LineUpMath.Across(ownAt, plugin.Deformer.GamePlaceOf(member)):F2} m from them")
                    : FormattableString.Invariant($"line-up: {name} is drawn against you ({LineUpMath.Describe(state.View)}); where the game has them is {LineUpMath.Across(ownAt, plugin.Deformer.GamePlaceOf(member)):F2} m from you"));
            }

            line.Shown = showing;
            if (showing)
                line.ShownAt = Clock();
            if (ask is { } spot)
                plugin.Companions?.AskLineUp(name, spot);
        }
    }

    /// <summary> Right after the engine's step in the render hook, with the gate held: the partners drawn somewhere else this frame have their bones moved there, by a line-up or by an animation that is
    /// played with a pair. </summary>
    public void Bake()
    {
        lineUpDriver.Bake();
        plugin.Deformer.BakeAnimation();
    }

    /// <summary> Every line-up that is on ends, for a reason in a few words for the log and the status line, and what shows eases out as after a press (see <see cref="FrameLineUp"/>). </summary>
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

    /// <summary> This one is drawn with the user, where the user put it: adjusted or lined up, or standing in them for an emote. With the gate held. </summary>
    public bool OnOneSpot(string name) => standingIn.Contains(name) || (lineUps.TryGetValue(name, out var line) && line.State.Showing);

    /// <summary> True while any line-up still shows: on, easing out, or waiting to (see <see cref="FrameLineUp"/>); or somebody else is still drawn where their own word had them. </summary>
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

            foreach (var spot in spots.Values)
            {
                if (spot.Showing)
                    return true;
            }

            return false;
        }
    }

    /// <summary> Every line-up ends at once, for a reason in a few words for the log and the status line. </summary>
    private void StopLineUp(string why)
    {
        lineUpDriver.Drop();
        spots.Clear();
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

    /// <summary> The scene's name for the character at this place in the game's object table; null for none. </summary>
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

    /// <summary> For pairing, on the game's main thread: whether the pair at this place in the game's object table is to be read and written to for the line-up (PairService.ToolsPairs). </summary>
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

    /// <summary> For pairing, on the game's main thread, every frame for each pair in sight: what the line-up with them is to say, and whether it changed since they were last told. </summary>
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

    /// <summary> The screen of the pair at this place in the game's object table said this of the line-up with the user. </summary>
    public bool HearLineUp(int objectIndex, ulong gameObjectId, in LineUpShared theirs, bool theirsWinsTies)
    {
        if (!plugin.Configuration.Works)
            return false;

        lock (gate)
        {
            if (SeatedAt(objectIndex, gameObjectId, out var companion) is not { } name || companion || IsOwn(name))
                return false;

            var line = LineUpFor(name);
            line.ReadsFar = theirs.Still != null;
            var (wasOn, wasExact) = (line.State.On, line.State.Exact);
            var (apart, touched, heardBefore) = (line.State.CountedApart(theirs), line.State.Touched, line.State.Heard);
            var changed = line.State.Hear(theirs, theirsWinsTies);

            if (apart && touched)
            {
                FileLog.Write(heardBefore != 0
                    ? $"line-up: {name}'s Entwine started anew; {(changed ? "took what their screen says" : "their screen says the same")} ({(line.State.On ? "on" : "off")}, {LineUpMath.Describe(line.State.View)})"
                    : $"line-up: first word from {name}'s screen; kept what you pressed here ({(line.State.On ? "on" : "off")}, {LineUpMath.Describe(line.State.View)})");
            }

            if (!changed)
                return false;

            if (line.State.On != wasOn || (line.State is { On: true, Exact: true } && !wasExact))
                Told(name, DidOf(line.State), IntimateWho.Partner);
            return true;
        }
    }

    /// <summary> The line-up with a partner as it stands, by the scene's name for them; null when there is none. </summary>
    internal LineUpState? LineUpWith(string name) => lineUps.TryGetValue(name, out var line) ? line.State : null;

    /// <summary> Why Line up stopped working for the session; null while it works. </summary>
    internal string? LineUpFailure => lineUpDriver.Failure;
}
