using System;
using System.Collections.Generic;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Intimate;

/// <summary> Sync and Adjust in the plugin, with and without intimate mode (see ToolsSeam.cs). </summary>
internal sealed partial class PartnerTools : IDisposable
{
    /// <summary> How long the status line shows a press, and why the line-up let go, in seconds. </summary>
    public const float PressShows = 4f, LetGoShows = 6f;

    private readonly Plugin plugin;
    private readonly object gate;

    /// <summary> The one clock, as intimate mode's (IntimateBridge.Now): microseconds that only go up. </summary>
    public Func<long> Clock { get; set; } = IntimateBridge.Now;

    private readonly List<ToolCandidate> around = new();
    private System.Numerics.Vector3? ownPlace;
    private string intimate = string.Empty;

    private readonly Dictionary<string, ToolsView> views = new(StringComparer.Ordinal);
    private readonly ToolsView nobody = new();

    private readonly Dictionary<string, (IntimateDid Did, IntimateWho Who, string Why, long At, int Number)> told = new(StringComparer.Ordinal);

    public PartnerTools(Plugin plugin)
    {
        this.plugin = plugin;
        gate = plugin.Deformer.Gate;
        Plugin.ClientState.TerritoryChanged += OnZone;
        Plugin.ClientState.Logout += OnLogout;
    }

    /// <summary> The partner to act on: see <see cref="ToolsWho.Pick"/>. </summary>
    public ToolPartner Who(string? card = null, string? asked = null)
    {
        lock (gate)
            return ToolsWho.Pick(around, ownPlace, intimate, card, asked);
    }

    /// <summary> Intimate mode is on with this partner and it is the climax, from the press of Climax until it is over: Sync and Line up are dim then. </summary>
    private bool InClimax(string name)
    {
        if (intimate.Length == 0 || !string.Equals(name, intimate, StringComparison.Ordinal) || plugin.Intimate is not { } service || !service.State.Active)
            return false;

        var times = service.State.Flow.Times(service.Clock());
        return !(times.Phase == IntimatePhase.After || (times.Phase == IntimatePhase.Flow && !times.Leading));
    }

    /// <summary> The partner's view, filled as things are right now: the intimate menu's bottom row (IntimateView.Tools) and the Touch card's row draw it. </summary>
    public ToolsView ViewOf(in ToolPartner partner)
    {
        if (partner.IsNobody)
        {
            nobody.MaySync = nobody.LineUp.May = nobody.LineUp.On = nobody.SyncLit = false;
            nobody.SyncTip = nobody.LineUp.WhyNot = ToolsWho.NobodyWords(null);
            nobody.ToolNote = string.Empty;
            return nobody;
        }

        lock (gate)
        {
            var now = Clock();
            if (!views.TryGetValue(partner.Name, out var view))
                views[partner.Name] = view = Wired(partner.Name);

            if (view.LineUp.Partner.Length == 0)
                view.LineUp.Partner = ToolsView.FirstName(partner.Name);

            view.Partner = partner.Name;
            view.Companion = partner.Companion;
            view.Here = partner.Here;
            FillSync(view, partner, now);
            FillLineUp(view.LineUp, partner);
            FillNote(view, partner.Name, now);
            return view;
        }
    }

    /// <summary> A new partner's view: its buttons act on whoever has that name at the moment of the press. </summary>
    private ToolsView Wired(string name)
    {
        var view = new ToolsView();
        view.Sync = () => Log(PressSync(Who(name)));
        view.LineUp.Toggle = () => Log(ToggleAdjust(Who(name)));
        view.LineUp.Nudge = (axis, direction, step) => Nudge(Who(name), axis, direction, step);
        view.LineUp.LineUp = () => Log(LineUp(Who(name), orLetGo: false));
        view.LineUp.Reset = () => Log(ResetLineUp(Who(name)));
        view.LineUp.Place = (offset, done) => Place(Who(name), offset, done);
        view.LineUp.Mover = self => SetMover(Who(name), self);
        return view;
    }

    private static void Log(in ToolSaid said)
    {
        if (said.Took)
            FileLog.Write($"tools: {said.Words}");
    }

    /// <summary> The status line's words from the partner's last press or let-go. </summary>
    private void FillNote(ToolsView view, string name, long now)
    {
        if (!told.TryGetValue(name, out var last))
        {
            (view.ToolNote, view.ToolNoteFresh, view.LastBy, view.LastMove) = (string.Empty, false, IntimateBy.Nobody, IntimateMove.None);
            return;
        }

        var age = (now - last.At) / 1_000_000f;
        var by = last.Who switch
        {
            IntimateWho.Me => IntimateBy.You,
            IntimateWho.Partner => IntimateBy.Them,
            _ => IntimateBy.Nobody,
        };
        var move = last.Did switch
        {
            IntimateDid.Synced => IntimateMove.Synced,
            IntimateDid.LinedUp => IntimateMove.LinedUp,
            IntimateDid.Adjusts => IntimateMove.Adjusts,
            IntimateDid.LetGo => IntimateMove.LetGo,
            _ => IntimateMove.None,
        };
        var press = by != IntimateBy.Nobody;
        var shows = age >= 0f && age < (press ? PressShows : LetGoShows);

        if (!shows)
            view.ToolNote = string.Empty;
        else if (view.ToolNote.Length == 0 || view.NoteAt != last.At || view.LastMove != move || view.LastBy != by || view.PressNumber != last.Number)
            view.ToolNote = ToolsView.NoteFor(move, by, name, last.Why);

        view.NoteAt = last.At;
        (view.ToolNoteFresh, view.PressNumber, view.LastBy, view.LastMove) = (shows && press, last.Number, by, move);
    }

    /// <summary> A press or a let-go to show in the status line: a press here (<see cref="IntimateWho.Me"/>). </summary>
    private void Told(string partner, IntimateDid did, IntimateWho who, string why = "")
    {
        var number = told.TryGetValue(partner, out var last) ? last.Number : 0;
        told[partner] = (did, who, why, Clock(), who == IntimateWho.Nobody ? number : number + 1);
    }

    /// <summary> Sync with this partner: the partner's looping animation jumps to where the user's is. </summary>
    public ToolSaid PressSync(in ToolPartner partner)
    {
        if (!plugin.Configuration.Enabled)
            return new ToolSaid(false, "Entwine is off.");
        if (partner.IsNobody)
            return new ToolSaid(false, ToolsWho.NobodyWords(null));

        lock (gate)
            return SyncPressed(partner, Clock());
    }

    /// <summary> Line up with this partner: the one who moves exactly on the other's spot. Lined up before, nudged since or not, it lets go when <paramref name="orLetGo"/> says so. </summary>
    public ToolSaid LineUp(in ToolPartner partner, bool orLetGo)
    {
        if (!plugin.Configuration.Enabled)
            return new ToolSaid(false, "Entwine is off.");
        if (partner.IsNobody)
            return new ToolSaid(false, ToolsWho.NobodyWords(null));

        lock (gate)
            return LinedUpExactly(partner, orLetGo);
    }

    /// <summary> Adjust with this partner, on or off again. </summary>
    public ToolSaid ToggleAdjust(in ToolPartner partner)
    {
        if (!plugin.Configuration.Enabled)
            return new ToolSaid(false, "Entwine is off.");
        if (partner.IsNobody)
            return new ToolSaid(false, ToolsWho.NobodyWords(null));

        lock (gate)
            return LineUpToggled(partner);
    }

    /// <summary> One nudge of the line-up with this partner. </summary>
    public bool Nudge(in ToolPartner partner, LineUpAxis axis, int direction, LineUpStep step)
    {
        if (!plugin.Configuration.Enabled || partner.IsNobody)
            return false;

        lock (gate)
            return LineUpNudged(partner, axis, direction, step);
    }

    /// <summary> The one who moves straight to a spot, as the rows have it, dragged or typed; the log hears of it once it is let go. </summary>
    public bool Place(in ToolPartner partner, LineUpOffset offset, bool done)
    {
        if (!plugin.Configuration.Enabled || partner.IsNobody)
            return false;

        lock (gate)
        {
            if (!lineUps.TryGetValue(partner.Name, out var line) || !line.State.On)
                return false;

            var moved = line.State.Place(offset);
            if (done)
                FileLog.Write($"line-up: placed by hand for {partner.Name}: {LineUpMath.Describe(line.State.View)}");
            return moved;
        }
    }

    /// <summary> Who moves in the line-up with this partner: the user (true) or the partner. Both stay drawn where they are. </summary>
    public bool SetMover(in ToolPartner partner, bool self)
    {
        if (!plugin.Configuration.Enabled || partner.IsNobody || (self && partner.Companion))
            return false;

        lock (gate)
        {
            var line = LineUpFor(partner.Name);
            if (!line.State.SetMover(self))
                return false;

            FileLog.Write($"line-up: the arrows move {(self ? "you" : partner.Name)} now, with {partner.Name}: {LineUpMath.Describe(line.State.Rows)}{(line.State.Still != LineUpOffset.Zero ? $"; the other stays {LineUpMath.Describe(line.State.Still)} from where they are" : string.Empty)}");
            return true;
        }
    }

    /// <summary> Adjust with this partner back to where both really are, or for <paramref name="exact"/> back on one spot. </summary>
    public ToolSaid ResetLineUp(in ToolPartner partner, bool exact = false)
    {
        if (!plugin.Configuration.Enabled)
            return new ToolSaid(false, "Entwine is off.");
        if (partner.IsNobody)
            return new ToolSaid(false, ToolsWho.NobodyWords(null));

        lock (gate)
            return LineUpReset(partner, exact);
    }

    /// <summary> "/entwine sync [name]", "/entwine adjust [name]", "/entwine adjust reset [name]", "/entwine lineup [name]" and "/entwine lineup reset [name]", as the user's own Touch card does them.
    /// Each reset goes back to where its own command begins: where both really are, or on one spot. </summary>
    public string Command(string args)
    {
        var words = args.Trim();
        var space = words.IndexOf(' ', StringComparison.Ordinal);
        var verb = (space < 0 ? words : words[..space]).ToLowerInvariant();
        var rest = space < 0 ? string.Empty : words[(space + 1)..].Trim();
        var reset = verb is "adjust" or "lineup" && (rest.Equals("reset", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("reset ", StringComparison.OrdinalIgnoreCase));
        if (reset)
            rest = rest[5..].Trim();

        var asked = rest.Length > 0 ? rest : null;
        var partner = Who(null, asked);
        if (partner.IsNobody)
            return plugin.Configuration.Enabled ? ToolsWho.NobodyWords(asked) : "Entwine is off.";

        var said = verb == "sync" ? PressSync(partner) : reset ? ResetLineUp(partner, exact: verb == "lineup") : verb == "adjust" ? ToggleAdjust(partner) : LineUp(partner, orLetGo: true);
        Log(said);
        return said.Words;
    }

    /// <summary> Once a frame in the render hook with the gate held, after intimate mode's step and before the engine's: who is drawn and where, then each partner's Sync and Line up. </summary>
    public void Frame(IReadOnlyList<SceneMember> scene, SceneMember? own, string intimatePartner, bool live, float dt)
    {
        around.Clear();
        var ownEditor = live ? own?.Runtime.Editor : null;
        ownPlace = ownEditor?.RootPosition;
        if (live)
        {
            var me = ownEditor != null ? AnchorOf(own, ownEditor) : default;
            for (var i = 0; i < scene.Count; i++)
            {
                var member = scene[i];
                if (ReferenceEquals(member, own) || member.Runtime.Editor is not { } editor)
                    continue;

                around.Add(new ToolCandidate(member.Name, editor.RootPosition, member.FromCompanion, ownEditor != null ? LineUpMath.Between(me, AnchorOf(member, editor)) : default));
            }
        }

        intimate = live ? intimatePartner : string.Empty;
        FrameSyncSafely(scene, own, live, dt);
        FrameLineUpSafely(scene, own, live, dt);
        FrameSpeedSafely(scene, own, live, dt);
    }

    /// <summary> Where the game has this one, as the line-up counts it. </summary>
    private LineUpAnchor AnchorOf(SceneMember? member, PoseEditor editor)
        => LineUpMath.AnchorOf(editor.GameRootPosition, editor.GameRootRotation, plugin.Deformer.GamePlaceOf(member).Y);

    /// <summary> The deformer let go of every bone: everything lets go at once. </summary>
    public void Released()
    {
        around.Clear();
        ownPlace = null;
        StopSync("Entwine stopped");
        StopLineUp("Entwine stopped");
    }

    /// <summary> For the checks: runs inside Sync's part and inside Line up's part of the frame (with "sync" or "lineup"), so a check can make one of them throw. </summary>
    internal Action<string>? FrameProbe { get; set; }

    private void OnZone(uint territory) => Forget("zone change");

    private void OnLogout(int type, int code) => Forget("you logged out");

    private void Forget(string why)
    {
        try
        {
            lock (gate)
            {
                around.Clear();
                ownPlace = null;
                intimate = string.Empty;
                StopSync(why);
                StopLineUp(why);
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Warning(e, "Entwine could not stop Sync and Adjust.");
        }
    }

    public void Dispose()
    {
        Plugin.ClientState.TerritoryChanged -= OnZone;
        Plugin.ClientState.Logout -= OnLogout;
        Forget("Entwine closed");
    }
}
