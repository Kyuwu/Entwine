using System;
using System.Collections.Generic;
using Entwine.Deform;
using Entwine.Windows;

namespace Entwine.Intimate;

/// <summary>
/// Sync and Line up in the plugin, with and without intimate mode (see ToolsSeam.cs): who the partner is, one Sync
/// and one Line up per partner (PartnerTools.Sync.cs, PartnerTools.LineUp.cs), the views the intimate menu and the
/// Touch card draw, and "/entwine sync" and "/entwine lineup". Its state is guarded by Deformer.Gate. Nothing is
/// ever sent to the game's server; only how the partner is drawn on this screen changes.
/// </summary>
internal sealed partial class PartnerTools : IDisposable
{
    /// <summary> How long the status line shows a press, and why the line-up let go, in seconds. </summary>
    public const float PressShows = 4f, LetGoShows = 6f;

    private readonly Plugin plugin;
    private readonly object gate;

    /// <summary> The one clock, as intimate mode's (IntimateBridge.Now): microseconds that only go up. </summary>
    public Func<long> Clock { get; set; } = IntimateBridge.Now;

    // Who was drawn at the last frame besides the user, where the user's own body was, and who intimate mode was on with.
    private readonly List<ToolCandidate> around = new();
    private System.Numerics.Vector3? ownPlace;
    private string intimate = string.Empty;

    // One view per partner for the session, and the one for nobody.
    private readonly Dictionary<string, ToolsView> views = new(StringComparer.Ordinal);
    private readonly ToolsView nobody = new();

    // The last press or let-go per partner, for the status line, and how many presses there were.
    private readonly Dictionary<string, (IntimateDid Did, IntimateWho Who, string Why, long At, int Number)> told = new(StringComparer.Ordinal);

    public PartnerTools(Plugin plugin)
    {
        this.plugin = plugin;
        gate = plugin.Deformer.Gate;
        Plugin.ClientState.TerritoryChanged += OnZone;
        Plugin.ClientState.Logout += OnLogout;
    }

    // ---- who ----

    /// <summary> The partner to act on: see <see cref="ToolsWho.Pick"/>. Any thread but the render hook's. </summary>
    /// <param name="card"> The character whose Touch card it is; null for the user's own card and for a command. </param>
    /// <param name="asked"> A name typed after a command; null for none. </param>
    public ToolPartner Who(string? card = null, string? asked = null)
    {
        lock (gate)
            return ToolsWho.Pick(around, ownPlace, intimate, card, asked);
    }

    /// <summary> Intimate mode is on with this partner and it is the climax, from the press of Climax until it is over: Sync and Line up are dim then. With the gate held. </summary>
    private bool InClimax(string name)
    {
        if (intimate.Length == 0 || !string.Equals(name, intimate, StringComparison.Ordinal) || plugin.Intimate is not { } service || !service.State.Active)
            return false;

        var times = service.State.Flow.Times(service.Clock());
        return !(times.Phase == IntimatePhase.After || (times.Phase == IntimatePhase.Flow && !times.Leading));
    }

    // ---- what the windows draw ----

    /// <summary>
    /// The partner's view, filled as things are right now: the intimate menu's bottom row (IntimateView.Tools) and the
    /// Touch card's row draw it. Its buttons act on that partner. For nobody: a view whose buttons are dim.
    /// </summary>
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

            // A view belongs to one name, so its first name is worked out once, not every time it is drawn.
            if (view.LineUp.Partner.Length == 0)
                view.LineUp.Partner = ToolsView.FirstName(partner.Name);

            view.Partner = partner.Name;
            view.Companion = partner.Companion;
            view.Here = partner.Here;
            FillSync(view, partner, now);
            FillLineUp(view.LineUp, partner, now);
            FillNote(view, partner.Name, now);
            return view;
        }
    }

    /// <summary> A new partner's view: its buttons act on whoever has that name at the moment of the press. </summary>
    private ToolsView Wired(string name)
    {
        var view = new ToolsView();
        view.Sync = () => Log(PressSync(Who(name)));
        view.LineUp.Toggle = () => Log(ToggleLineUp(Who(name)));
        view.LineUp.Nudge = (axis, direction, big) => Nudge(Who(name), axis, direction, big);
        view.LineUp.Reset = () => Log(ResetLineUp(Who(name)));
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
            IntimateDid.LetGo => IntimateMove.LetGo,
            _ => IntimateMove.None,
        };
        var press = by != IntimateBy.Nobody;
        var shows = age >= 0f && age < (press ? PressShows : LetGoShows);

        // The words are made once per press or let-go, not every time the view is drawn. Two in the same moment of the
        // clock are told apart by what and whose they are, and by the count of presses.
        if (!shows)
            view.ToolNote = string.Empty;
        else if (view.ToolNote.Length == 0 || view.NoteAt != last.At || view.LastMove != move || view.LastBy != by || view.PressNumber != last.Number)
            view.ToolNote = ToolsView.NoteFor(move, by, name, last.Why);

        view.NoteAt = last.At;
        (view.ToolNoteFresh, view.PressNumber, view.LastBy, view.LastMove) = (shows && press, last.Number, by, move);
    }

    /// <summary>
    /// A press or a let-go to show in the status line: a press here (<see cref="IntimateWho.Me"/>), one heard from the
    /// partner's screen, or (<see cref="IntimateWho.Nobody"/>) the line-up letting go by itself, with why in a few
    /// words. With the gate held.
    /// </summary>
    private void Told(string partner, IntimateDid did, IntimateWho who, string why = "")
    {
        var number = told.TryGetValue(partner, out var last) ? last.Number : 0;
        told[partner] = (did, who, why, Clock(), who == IntimateWho.Nobody ? number : number + 1);
    }

    // ---- the buttons and the commands ----

    /// <summary> Sync with this partner: the partner's looping animation jumps to where the user's is. Any thread but the render hook's. </summary>
    public ToolSaid PressSync(in ToolPartner partner)
    {
        if (!plugin.Configuration.Enabled)
            return new ToolSaid(false, "Entwine is off.");
        if (partner.IsNobody)
            return new ToolSaid(false, ToolsWho.NobodyWords(null));

        lock (gate)
            return SyncPressed(partner, Clock());
    }

    /// <summary> Line up with this partner, on or off again. Any thread but the render hook's. </summary>
    public ToolSaid ToggleLineUp(in ToolPartner partner)
    {
        if (!plugin.Configuration.Enabled)
            return new ToolSaid(false, "Entwine is off.");
        if (partner.IsNobody)
            return new ToolSaid(false, ToolsWho.NobodyWords(null));

        lock (gate)
            return LineUpToggled(partner, Clock());
    }

    /// <summary> One nudge of the line-up with this partner. False when it changed nothing. Any thread but the render hook's. </summary>
    public bool Nudge(in ToolPartner partner, LineUpAxis axis, int direction, bool big)
    {
        if (!plugin.Configuration.Enabled || partner.IsNobody)
            return false;

        lock (gate)
            return LineUpNudged(partner, axis, direction, big);
    }

    /// <summary> The line-up with this partner back to the same spot, facing the same way. Any thread but the render hook's. </summary>
    public ToolSaid ResetLineUp(in ToolPartner partner)
    {
        if (!plugin.Configuration.Enabled)
            return new ToolSaid(false, "Entwine is off.");
        if (partner.IsNobody)
            return new ToolSaid(false, ToolsWho.NobodyWords(null));

        lock (gate)
            return LineUpReset(partner);
    }

    /// <summary>
    /// "/entwine sync [name]", "/entwine lineup [name]" and "/entwine lineup reset [name]", as the user's own Touch
    /// card does them: one short line for the chat, saying what happened or why nothing did.
    /// </summary>
    public string Command(string args)
    {
        var words = args.Trim();
        var space = words.IndexOf(' ', StringComparison.Ordinal);
        var verb = (space < 0 ? words : words[..space]).ToLowerInvariant();
        var rest = space < 0 ? string.Empty : words[(space + 1)..].Trim();
        var reset = verb == "lineup" && (rest.Equals("reset", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("reset ", StringComparison.OrdinalIgnoreCase));
        if (reset)
            rest = rest[5..].Trim();

        var asked = rest.Length > 0 ? rest : null;
        var partner = Who(null, asked);
        if (partner.IsNobody)
            return plugin.Configuration.Enabled ? ToolsWho.NobodyWords(asked) : "Entwine is off.";

        var said = verb == "sync" ? PressSync(partner) : reset ? ResetLineUp(partner) : ToggleLineUp(partner);
        Log(said);
        return said.Words;
    }

    // ---- the frame, from the render hook ----

    /// <summary>
    /// Once a frame in the render hook with the gate held, after intimate mode's step and before the engine's: who is
    /// drawn and where, then each partner's Sync and Line up. <paramref name="live"/> is false while Entwine is
    /// switched off: then everything lets go, and a line-up eases out as long as the frame still draws (own given).
    /// </summary>
    /// <param name="own"> The user's own character in the scene; null while it is not there, and while Entwine is fully off. </param>
    /// <param name="intimatePartner"> Who intimate mode is on with, by name; empty while it is off. </param>
    public void Frame(IReadOnlyList<SceneMember> scene, SceneMember? own, string intimatePartner, bool live, float dt)
    {
        around.Clear();
        var ownEditor = live ? own?.Runtime.Editor : null;
        ownPlace = ownEditor?.RootPosition;
        if (live)
        {
            // By index: a foreach over the interface would make a new enumerator every frame.
            for (var i = 0; i < scene.Count; i++)
            {
                var member = scene[i];
                if (ReferenceEquals(member, own) || member.Runtime.Editor is not { } editor)
                    continue;

                around.Add(new ToolCandidate(member.Name, editor.RootPosition, member.FromCompanion));
            }
        }

        intimate = live ? intimatePartner : string.Empty;
        FrameSyncSafely(scene, own, live, dt);
        FrameLineUpSafely(scene, own, live, dt);
    }

    /// <summary> The deformer let go of every bone: everything lets go at once. With the gate held. </summary>
    public void Released()
    {
        around.Clear();
        ownPlace = null;
        StopSync("Entwine stopped");
        StopLineUp("Entwine stopped");
    }

    /// <summary>
    /// For the checks: runs inside Sync's part and inside Line up's part of the frame (with "sync" or "lineup"), so a
    /// check can make one of them throw. Null in the plugin.
    /// </summary>
    internal Action<string>? FrameProbe { get; set; }

    // ---- when the game changes under it ----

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
            Plugin.Log.Warning(e, "Entwine could not stop Sync and Line up.");
        }
    }

    public void Dispose()
    {
        Plugin.ClientState.TerritoryChanged -= OnZone;
        Plugin.ClientState.Logout -= OnLogout;
        Forget("Entwine closed");
    }
}
