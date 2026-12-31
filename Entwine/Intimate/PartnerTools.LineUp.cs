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

        if (line.State.SentHome)
            return new ToolSaid(false, OnTheWay);

        var exactly = IsExact(partner.Name, line);
        if (orLetGo && (exactly || line.State.Lined))
            return LetGoOf(line, partner);
        if (exactly)
            return new ToolSaid(false, $"Lined up with {first} already.");

        var dim = WhyDim(partner.Name);
        if (dim.Length > 0)
            return new ToolSaid(false, dim);

        line.State.LineUp(UserFor(partner.Name, line));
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

        // Somebody else's line-up has the user, or one with a person is on: with this companion the user is not the one who moves then, whoever was the last time.
        if (line.Companion && line.State.MoveSelf && MeTaken(partner.Name, out _))
            line.State.TakeOver(line.Home, LineUpOffset.Zero, LineUpOffset.Zero);
        line.State.Begin(exact ? UserFor(partner.Name, line) : RealOf(line, partner));
        Told(partner.Name, exact ? IntimateDid.LinedUp : DidOf(line.State), IntimateWho.Me);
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
        if (state.MoveBoth)
        {
            var (least, most) = state.BothRange(axis, RealOf(line, partner));
            var to = state.Pair.Of(axis) + LineUpSteps.Of(axis, step) * Math.Sign(direction);
            if (state.SentHome || !state.PlaceBoth(state.Pair.With(axis, axis == LineUpAxis.Turn ? to : Math.Clamp(to, least, most))))
                return false;

            FileLog.Write($"line-up: nudge {axis} {(direction > 0 ? "+" : "-")}{(step == LineUpStep.Small ? string.Empty : $" ({step})")} for both, with {partner.Name}: {LineUpMath.Describe(state.Pair)}");
            return true;
        }

        var rows = RowsOf(partner.Name, line);
        if (LineUpMath.AtEdge(axis, direction, rows, RealRowsOf(partner.Name, line, RealOf(line, partner))) || !PlaceRows(partner.Name, line, rows.Nudged(axis, direction, step)))
            return false;

        FileLog.Write($"line-up: nudge {axis} {(direction > 0 ? "+" : "-")}{(step == LineUpStep.Small ? string.Empty : $" ({step})")} for {partner.Name}: {LineUpMath.Describe(state.View)}");
        return true;
    }

    // ---- whose line-up has the user's own body ----

    /// <summary> For a line-up with a companion: another one has the user's own body now, or goes first with it. A line-up with a person always goes first, as the other screen has a say in that; of those with
    /// companions the one the user was moved in last has them. Which it is, by name. </summary>
    private bool MeTaken(string name, out string by)
    {
        by = string.Empty;
        foreach (var (who, line) in lineUps)
        {
            if (who == name || !line.State.On || line.Companion && !line.State.HasMe)
                continue;

            by = who;
            if (!line.Companion)
                return true;
        }

        return by.Length > 0;
    }

    /// <summary> The line-up with a person that is on, by name; empty for none. </summary>
    private string PersonOn()
    {
        foreach (var (who, line) in lineUps)
        {
            if (!line.Companion && (line.State.On || line.State.Showing))
                return who;
        }

        return string.Empty;
    }

    /// <summary> Where another line-up has the user, against where they really are, for one with a companion that does not have them itself: it goes by where the user is drawn, and the companion stays where it is
    /// when the user is moved in the other one. Nothing where nobody else has them. </summary>
    private LineUpOffset UserFor(string name, LineUpOf line)
    {
        if (!line.Companion || line.State.HasMe)
            return LineUpOffset.Zero;

        var me = LineUpOffset.Zero;
        foreach (var (who, other) in lineUps)
        {
            if (who == name || !other.State.On)
                continue;

            var there = other.Companion ? other.State.Spots(other.Home).Me : other.State.Me;
            if (LineUpState.AtHome(there))
                continue;

            me = there;
            if (!other.Companion)
                break;
        }

        return me;
    }

    /// <summary> What the arrows show: the one who moves against the other, as both are drawn. </summary>
    private LineUpOffset RowsOf(string name, LineUpOf line)
    {
        var me = UserFor(name, line);
        if (me == LineUpOffset.Zero)
            return line.State.Rows;

        var rows = me.Inverse().Then(line.State.View);
        return rows.Near(LineUpOffset.Zero) ? LineUpOffset.Zero : rows;
    }

    private LineUpOffset RealRowsOf(string name, LineUpOf line, in LineUpOffset real)
    {
        var me = UserFor(name, line);
        return me == LineUpOffset.Zero ? line.State.RealRows(real) : me.Inverse().Then(real);
    }

    private bool PlaceRows(string name, LineUpOf line, in LineUpOffset rows)
    {
        // Sent home the user goes nowhere else meanwhile.
        if (line.State.SentHome)
            return false;
        if (line.State.MoveBoth)
            return line.State.PlaceBoth(rows);

        var me = UserFor(name, line);
        if (me == LineUpOffset.Zero || !rows.IsFinite)
            return line.State.Place(rows);

        // On whole steps as the arrows show them, from the user as they are drawn: rounded once more as the game has the user, who may face another way there, each step of a drag would leave a little to the side.
        var next = rows.Clamped().Quantized();
        return next != RowsOf(name, line).Quantized() && line.State.Place(me.Then(next), exact: true);
    }

    private bool IsExact(string name, LineUpOf line) => RowsOf(name, line) == LineUpOffset.Zero;

    /// <summary> The arrows of this companion move the user from now on: whichever other companion's did that until now has only that companion from then on, and nobody goes anywhere by it. False where a line-up
    /// with a person is on. </summary>
    private bool TakesMe(string name, LineUpOf line)
    {
        if (PersonOn().Length > 0)
            return false;

        foreach (var (who, other) in lineUps)
        {
            if (who == name || !other.Companion || !other.State.On || !other.State.HasMe)
                continue;

            // Only from one that has them all the way to one that does: any other way the user would leap.
            if (other.State.Weight < 1f || line.State.Weight < 1f)
                return false;

            var (me, shown) = (other.State.Spots(other.Home).Me, other.State.Spots(other.Home, shown: true).Me);
            other.State.TakeOver(other.Home, LineUpOffset.Zero, LineUpOffset.Zero);
            line.State.TakeOver(line.Home, me, shown);
        }

        return true;
    }

    /// <summary> Reset, with the gate held, with Adjust still on: both where they really are, or for <paramref name="exact"/> on one spot again. </summary>
    private ToolSaid LineUpReset(in ToolPartner partner, bool exact, bool all)
    {
        var first = ToolsView.FirstName(partner.Name);
        if (ApartWith(partner.Name) is { } apart)
            return exact ? LinedUpExactly(partner, orLetGo: false) : ApartReset(partner, apart, all);
        if (!lineUps.TryGetValue(partner.Name, out var line) || !line.State.On)
            return new ToolSaid(false, $"Adjust is not on with {first}.");
        if (exact)
            return LinedUpExactly(partner, orLetGo: false);
        if (!partner.Here)
            return new ToolSaid(false, "Both of you need to be drawn.");
        if (line.State.SentHome)
            return new ToolSaid(false, OnTheWay);

        // Where another line-up has the user is not this one's to take back.
        var elsewhere = UserFor(partner.Name, line) != LineUpOffset.Zero;
        if (!line.State.Back(RealOf(line, partner)))
            return new ToolSaid(false, elsewhere ? $"{first} is there already." : $"You and {first} are where you really are already.");

        FileLog.Write($"line-up: back to where both really are, with {partner.Name} ({LineUpMath.Describe(line.State.View)})");
        return new ToolSaid(true, elsewhere ? $"{first} is back where they were." : $"You and {first} are where you really are again.");
    }

    /// <summary> For the moment in which the user goes back to where they really are, as Adjust with a person went on. </summary>
    private const string OnTheWay = "Wait until you are back.";

    /// <summary> The line-up part of the partner's view, with the gate held. </summary>
    private void FillLineUp(LineUpView view, in ToolPartner partner)
    {
        if (ApartWith(partner.Name) is { } apart)
        {
            FillApart(view, partner, apart);
            return;
        }

        (view.InAnimation, view.HasRoom, view.Home) = (false, false, null);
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
        view.Who = state?.Who ?? LineUpWho.Them;
        view.Offset = line != null ? RowsOf(partner.Name, line) : LineUpOffset.Zero;
        view.Real = line != null ? RealRowsOf(partner.Name, line, real) : real;
        view.MeElsewhere = line != null && UserFor(partner.Name, line) != LineUpOffset.Zero;
        view.MeTaken = partner.Companion && PersonOn() is { Length: > 0 } person ? ToolsView.FirstName(person) : string.Empty;
        view.BothMoved = state != null && state.Still != LineUpOffset.Zero;
        view.Ended = state is { On: false } ? state.Ended : string.Empty;
        if (state is not { MoveBoth: true })
        {
            view.Faces = view.Offset.Turn;
            return;
        }

        // The two as one: how far they went as that, and for each axis how far they may; and how they are to each other, for the words where that is all there is to say.
        (view.Home, view.Faces, view.HasRoom) = (view.AtReal, state.Spots(real).Me.Turn, true);
        (view.Offset, view.Real, view.Each[(int)LineUpWho.Them]) = (state.Pair, LineUpOffset.Zero, state.View);
        foreach (var axis in LineUpView.Rows)
            view.Room[(int)axis] = state.BothRange(axis, real);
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
        var person = PersonOn().Length > 0;
        var goesHome = false;
        foreach (var line in lineUps.Values)
        {
            // Once on the way they get there, also when the line-up with the person is over again by then.
            var state = line.State;
            if (!line.Companion || !state.HasMe || !person && !state.SentHome)
                continue;

            // The user goes back first, and the companion stays: from then on the line-up with the person has a say in where they are. One that is off has them on their way back already.
            if (state.On)
                state.SendMeHome(line.Home);
            goesHome |= state.HasMe;
        }

        // Those with a person first: whoever has the user's own body this frame has it.
        FrameLineUps(scene, own, ownEditor, ownAt, companions: false, goesHome, dt, holdOut);
        FrameLineUps(scene, own, ownEditor, ownAt, companions: true, goesHome, dt, holdOut);
    }

    private void FrameLineUps(IReadOnlyList<SceneMember> scene, SceneMember? own, PoseEditor? ownEditor, System.Numerics.Vector3 ownAt, bool companions, bool goesHome, float dt, bool holdOut)
    {
        foreach (var (name, line) in lineUps)
        {
            if (line.Companion != companions)
                continue;

            var state = line.State;
            if (!line.Companion && goesHome && !state.Showing)
            {
                line.Shown = false;
                continue;
            }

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
            var ended = lineUpDriver.Place(state, ownEditor, ownAt, member?.Runtime.Editor, plugin.Deformer.GamePlaceOf(member), line.Companion, member == null, dt, out var ask, holdOut, line.Companion ? line.Home : null);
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
                    ? $"line-up: {name} (a companion) stands where you put it ({LineUpMath.Describe(ask.Value.Offset)}){(lineUpDriver.DrewThisFrame ? $", and you are drawn {LineUpMath.Describe(state.Spots(line.Home).Me)} from where the game has you" : string.Empty)}"
                    : state.MoveSelf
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

    /// <summary> The line-up with this one is over by what the user picked, which "why" says in a few words. </summary>
    public void Part(string name, string why)
    {
        lock (gate)
        {
            if (!lineUps.TryGetValue(name, out var line) || !line.State.On)
                return;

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
