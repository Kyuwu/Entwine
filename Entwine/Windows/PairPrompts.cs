using System;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Interface;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary> Pairing where the game is: "Send Entwine Pair Request" in the menu of a player nearby, as in Lightless, and a toast with Accept and Decline when somebody nearby asks. </summary>
internal sealed class PairPrompts : IDisposable
{
    /// <summary> The colour of the E in front of the menu entry: a row of the game's UIColor sheet. </summary>
    private const ushort PrefixColour = 708;

    /// <summary> How long a request stays up unanswered: as long as the one who asked keeps trying. </summary>
    private static readonly TimeSpan RequestShownFor = TimeSpan.FromMinutes(3);

    private readonly Plugin plugin;

    /// <summary> What the toast says once two are paired: and what happens next. </summary>
    internal static string PairedWords(string name) => $"You and {name} are paired. Stand close: you both show up on Overview by yourselves.";

    private readonly Dictionary<string, (string Id, bool Auto)> asking = new(StringComparer.Ordinal);
    private readonly List<string> gone = new();

    private long pairedAt;
    private PairingSession? toldFailure;

    public PairPrompts(Plugin plugin)
    {
        this.plugin = plugin;
        pairedAt = plugin.Pairing.JustPairedAt;
        Plugin.ContextMenu.OnMenuOpened += OnMenuOpened;
        plugin.Pairing.PauseOver += SayOver;
    }

    public void Dispose()
    {
        Plugin.ContextMenu.OnMenuOpened -= OnMenuOpened;
        plugin.Pairing.PauseOver -= SayOver;
        foreach (var (id, _) in asking.Values)
            plugin.Toasts.Dismiss(id);
        asking.Clear();
    }

    /// <summary> Every frame on the game's main thread, after pairing has had its look around. </summary>
    public void Tick()
    {
        var pairing = plugin.Pairing;
        // Not over a fight or in a duty: they are there after it.
        if (plugin.Configuration.Paused.Length == 0 && pairing.TakeRequestNews())
        {
            ShowRequests(pairing);
        }
        else if (!pairing.Running && asking.Count > 0)
        {
            gone.Clear();
            gone.AddRange(asking.Keys);
            foreach (var identity in gone)
                Close(identity);
        }

        if (pairing.JustPairedAt != pairedAt)
        {
            pairedAt = pairing.JustPairedAt;
            if (pairing.JustPaired.Length > 0)
                Say("Paired", PairedWords(pairing.JustPaired), ToastKind.Success, TimeSpan.FromSeconds(8));
        }

        if (pairing.Session is { Stage: PairingStage.Failed, Auto: false } session && !ReferenceEquals(session, toldFailure))
        {
            toldFailure = session;
            Say("Pairing did not work", session.Problem, ToastKind.Warning, TimeSpan.FromSeconds(10));
        }
    }

    /// <summary> Shows a toast for every request that has none yet, and takes away those no longer asked. </summary>
    private void ShowRequests(PairService pairing)
    {
        var requests = pairing.Requests;
        gone.Clear();
        foreach (var (identity, shown) in asking)
        {
            if (!requests.Exists(request => request.Identity == identity && request.Auto == shown.Auto))
                gone.Add(identity);
        }

        foreach (var identity in gone)
            Close(identity);

        foreach (var request in requests)
        {
            if (!asking.ContainsKey(request.Identity))
                asking[request.Identity] = (Show(request), request.Auto);
        }
    }

    private string Show(PairRequest request)
    {
        var from = request.WorldName.Length > 0 ? $"{request.Name} from {request.WorldName}" : request.Name;
        var identity = request.Identity;

        var via = request.Via.Length > 0 ? request.Via : "your sync plugin";
        var asks = request.Auto && AutoPairs.Asks(plugin.Pairing.Identity, identity);
        var toast = request.Auto
            ? ToAutoPair($"auto_pair_request_{identity}", request.Name, via, asks, () => Accept(identity), () => Decline(identity))
            : ToPair($"pair_request_{identity}", "Pair request", $"{from} wants to pair with you in Entwine.", "Accept", "Decline", () => Accept(identity), () => Decline(identity));
        toast.RanOut = () =>
        {
            if (asking.Remove(identity))
                plugin.Pairing.Ignore(identity);
        };
        plugin.Toasts.Show(toast);

        FileLog.Write(request.Auto ? $"pairing: asked whether to auto-pair with {request.Name} (synced through {via})" : $"pairing: {request.Name} asks to pair");
        return toast.Id;
    }

    /// <summary> The toast that asks whether to play an animation with a pair. "adult" is said too, as the title may not show it.
    /// "answer" gets null when time runs out. "not" is what was in the way when Accept was pressed. "always": the tick that says yes to the next ones too. </summary>
    internal static Toast ToPlay(string id, string name, string title, bool adult, Action<bool?> answer, string not = "", ToastTick? always = null) => new()
    {
        Id = id,
        Title = adult ? "Play together (18+)" : "Play together",
        Message = $"{(not.Length > 0 ? $"{not} " : string.Empty)}{name} wants to play {title} with you.",
        Kind = ToastKind.Request,
        Icon = FontAwesomeIcon.Film,
        Duration = AnimSession.AskedFor,
        Actions =
        [
            new ToastAction { Label = "Accept", Icon = FontAwesomeIcon.Check, Primary = true, OnClick = () => answer(true) },
            new ToastAction { Label = "Decline", Icon = FontAwesomeIcon.Times, OnClick = () => answer(false) },
        ],
        RanOut = () => answer(null),
        Tick = always,
    };

    /// <summary> The tick on <see cref="ToPlay"/>: never on by itself. </summary>
    internal static ToastTick Always(string name, bool adult) => new()
    {
        Label = "Next time without asking",
        Tip = $"{(adult ? $"All of {name.Split(' ')[0]}'s animations with you just start from now on, 18+ ones too." : $"{name.Split(' ')[0]}'s everyday animations with you just start from now on. They still ask for 18+ ones.")}\nThe next ones follow at once until one of you stops. After that you get 3 seconds to stop each one.",
    };

    /// <summary> The toast that says an animation of a pair begins by itself, by the yes the user gave them: for as long as its bar runs they can stop it. </summary>
    internal static Toast Starts(string id, string name, string title, bool adult, Action stop, Action ask) => new()
    {
        Id = id,
        Title = $"{name.Split(' ')[0]} starts {title}{(adult ? " (18+)" : string.Empty)}",
        Kind = ToastKind.Request,
        Icon = FontAwesomeIcon.Film,
        Duration = AnimSession.AskedFor,
        Left = 1f,
        Actions =
        [
            new ToastAction { Label = "Stop", Icon = FontAwesomeIcon.Stop, Primary = true, OnClick = stop },
            new ToastAction { Label = "Ask me again", Icon = FontAwesomeIcon.Undo, OnClick = ask },
        ],
    };

    /// <summary> What stands there until <see cref="ToPlay"/> can: an animation of theirs is on its way. </summary>
    internal static Toast Comes(string id, string name) => new()
    {
        Id = id, Title = $"Animation from {name.Split(' ')[0]}", Kind = ToastKind.Request, Icon = FontAwesomeIcon.Film, Duration = AnimSession.AskedFor, Load = 0f,
    };

    /// <summary> The toast of an auto-pair. The two sides do different things: the yes of the first sends the request, and only then the other one is asked. </summary>
    /// <param name="asks"> The user is the one who sends the request (<see cref="AutoPairs.Asks"/>). </param>
    internal static Toast ToAutoPair(string id, string name, string via, bool asks, Action yes, Action no) => asks
        ? ToPair(id, $"Ask {ToolsView.FirstName(name)} to pair?", $"{name} (synced through {via}) has Entwine too. Without an answer they are kept away.", "Ask to pair", "Keep away", yes, no)
        : ToPair(id, "Pair request", $"{name} (synced through {via}) wants to pair with you in Entwine. Without an answer they are kept away.", "Accept", "Keep away", yes, no);

    private static Toast ToPair(string id, string title, string message, string yesWord, string noWord, Action yes, Action no) => new()
    {
        Id = id,
        Title = title,
        Message = message,
        Kind = ToastKind.Request,
        Duration = RequestShownFor,
        Actions =
        [
            new ToastAction { Label = yesWord, Icon = FontAwesomeIcon.Check, Primary = true, OnClick = yes },
            new ToastAction { Label = noWord, Icon = FontAwesomeIcon.Times, OnClick = no },
        ],
    };

    private void Accept(string identity)
    {
        if (!asking.Remove(identity))
            return;

        if (!plugin.Pairing.Accept(identity))
            Say("Could not pair", "They're no longer near, or you have the most pairs that fit.", ToastKind.Warning, TimeSpan.FromSeconds(8));
    }

    private void Decline(string identity)
    {
        if (asking.Remove(identity))
            plugin.Pairing.Decline(identity);
    }

    /// <summary> The answer to a request, given on Overview instead of on its toast, which goes with it. </summary>
    internal void Answer(string identity, bool yes)
    {
        // Not shown as a toast yet, as in a fight: answered all the same.
        if (asking.TryGetValue(identity, out var shown))
            plugin.Toasts.Dismiss(shown.Id);
        else
            asking[identity] = (string.Empty, false);

        if (yes)
            Accept(identity);
        else
            Decline(identity);
    }

    /// <summary> Takes a request's toast away; what happens to the request itself is up to the caller. </summary>
    private void Close(string identity)
    {
        if (asking.Remove(identity, out var shown))
            plugin.Toasts.Dismiss(shown.Id);
    }

    private void OnMenuOpened(IMenuOpenedArgs args)
    {
        try
        {
            if (!Plugin.PluginInterface.UiBuilder.ShouldModifyUi || args.MenuType != ContextMenuType.Default || args.AddonName != null)
                return;
            if (args.Target is not MenuTargetDefault { TargetObject: IPlayerCharacter player })
                return;
            if (Plugin.ClientState.IsPvPExcludingDen || Plugin.ClientState.IsGPosing)
                return;

            foreach (var (name, press) in MenuFor(PairService.See(player)))
            {
                args.AddMenuItem(new MenuItem
                {
                    Name = name,
                    PrefixChar = 'E',
                    UseDefaultPrefix = false,
                    PrefixColor = PrefixColour,
                    OnClicked = _ => press(),
                });
            }
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Could not add Entwine to the game's menu.");
        }
    }

    /// <summary> What the game's menu on a player has of Entwine: a pair request, or for a pair the pause and the page about the two.
    /// One who is paused has the way back, also when they are no pair any more. </summary>
    internal List<(string Name, Action Press)> MenuFor(Seen them)
    {
        var (pairing, entries) = (plugin.Pairing, new List<(string, Action)>());
        if (!pairing.Running)
            return entries;

        var mine = pairing.Identity;
        if (pairing.IsPaused(them.Identity))
        {
            entries.Add(("Resume in Entwine", () =>
            {
                pairing.Resume(mine, them.Identity);
                SayOver(them.Name);
            }));
        }
        else if (pairing.IsPaired(them.Identity))
        {
            entries.Add(("Pause in Entwine", () => Pause(plugin, mine, them.Identity, null)));
        }

        if ((plugin.Configuration.Links ?? []).Find(link => link.Identity == them.Identity && link.IsFor(mine)) is { } pair)
            entries.Add(("You two in Entwine", () => plugin.OpenPair(pair.Mine, pair.Identity)));
        else if (pairing.CanAsk(them, out _))
            entries.Add(("Send Entwine Pair Request", () => Ask(them)));
        return entries;
    }

    /// <summary> Pauses a pair, for so long or until the user resumes with null, and says so. </summary>
    internal static void Pause(Plugin plugin, string mine, string identity, TimeSpan? howLong)
    {
        plugin.Pairing.Pause(mine, identity, howLong);
        plugin.Toasts.Say($"{ToolsView.FirstName(plugin.Pairing.NameOf(identity))} is paused", PausedWords, ToastKind.Info, TimeSpan.FromSeconds(6));
    }

    internal const string PausedWords = "Nothing goes to them and nothing comes from them.";

    /// <summary> Somebody's pause is over, by its time or by a press where nothing else shows it. </summary>
    private void SayOver(string name) => Say(ResumedWords(name), "Everything you picked for them is as it was.", ToastKind.Info, TimeSpan.FromSeconds(6));

    internal static string ResumedWords(string name) => $"{ToolsView.FirstName(name)} is no longer paused.";

    /// <summary> Asks a player nearby to pair, and says so. </summary>
    public void Ask(Seen them)
    {
        if (plugin.Pairing.Ask(them))
        {
            Say("Pair request sent", $"Asked {them.Name}. You're paired once they accept.", ToastKind.Info, TimeSpan.FromSeconds(6));
            return;
        }

        plugin.Pairing.CanAsk(them, out var why);
        Say("Could not ask", why.Length > 0 ? why : "Pairing is not ready yet.", ToastKind.Warning, TimeSpan.FromSeconds(8));
    }

    private void Say(string title, string text, ToastKind kind, TimeSpan shownFor) => plugin.Toasts.Say(title, text, kind, shownFor);
}
