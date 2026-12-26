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
    }

    public void Dispose()
    {
        Plugin.ContextMenu.OnMenuOpened -= OnMenuOpened;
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
        var toast = plugin.Toasts.Show(new Toast
        {
            Id = request.Auto ? $"auto_pair_request_{identity}" : $"pair_request_{identity}",
            Title = request.Auto ? "Auto-pair" : "Pair request",
            Message = request.Auto ? AutoText(request.Name, via) : $"{from} wants to pair with you in Entwine.",
            Kind = ToastKind.Request,
            Duration = RequestShownFor,
            Actions =
            [
                new ToastAction { Label = "Accept", Icon = FontAwesomeIcon.Check, Primary = true, OnClick = () => Accept(identity) },
                new ToastAction { Label = "Decline", Icon = FontAwesomeIcon.Times, OnClick = () => Decline(identity) },
            ],

            RanOut = () =>
            {
                if (asking.Remove(identity))
                    plugin.Pairing.Ignore(identity);
            },
        });

        FileLog.Write(request.Auto ? $"pairing: asked whether to auto-pair with {request.Name} (synced through {via})" : $"pairing: {request.Name} asks to pair");
        return toast.Id;
    }

    /// <summary> A pair would like to play an animation with the user: the toast that asks. Only its title is known of it. </summary>
    /// <param name="adult"> It is for adults, by the user's own Entwine: that is said, as a title need not. </param>
    /// <param name="answer"> Gets the answer, null when it ran out. </param>
    /// <param name="not"> What was in the way when Accept was pressed; empty for nothing. </param>
    internal static Toast ToPlay(string id, string name, string title, bool adult, Action<bool?> answer, string not = "") => new()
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
    };

    /// <summary> What an auto-pair toast says, the same on the side that asks and the side that is asked. </summary>
    internal static string AutoText(string name, string via) => $"{name} (synced through {via}) also uses Entwine. Pair with them?";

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

            var them = PairService.See(player);
            if (!plugin.Pairing.CanAsk(them, out _))
                return;

            args.AddMenuItem(new MenuItem
            {
                Name = "Send Entwine Pair Request",
                PrefixChar = 'E',
                UseDefaultPrefix = false,
                PrefixColor = PrefixColour,
                OnClicked = _ => Ask(them),
            });
        }
        catch (Exception e)
        {
            Plugin.Log.Error(e, "Could not add Entwine to the game's menu.");
        }
    }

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
