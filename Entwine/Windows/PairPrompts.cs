using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Interface;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary>
/// Pairing where the game is: "Send Entwine Pair Request" in the menu of a player nearby, and a toast with Accept and
/// Decline when somebody nearby asks, drawn like Lightless's own pair requests. Also a short word when the user's own
/// attempt ends, since a request is usually sent with no window open.
/// </summary>
internal sealed class PairPrompts : IDisposable
{
    /// <summary> The colour of the E in front of the menu entry: a row of the game's UIColor sheet. </summary>
    private const ushort PrefixColour = 708;

    /// <summary> How long a request stays up unanswered: as long as the one who asked keeps trying. </summary>
    private static readonly TimeSpan RequestShownFor = TimeSpan.FromMinutes(3);

    // The buttons' colours, as on Lightless's pair requests.
    private static readonly Vector4 AcceptColour = new(0x7C / 255f, 0xD6 / 255f, 0x8A / 255f, 1f);
    private static readonly Vector4 DeclineColour = new(0xD4 / 255f, 0x44 / 255f, 0x44 / 255f, 1f);

    private readonly Plugin plugin;

    // The toasts on screen, one per player who asked: the player's identity, the toast's id, and whether it is an
    // auto-pair request.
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
        if (pairing.TakeRequestNews())
        {
            ShowRequests(pairing);
        }
        else if (!pairing.Running && asking.Count > 0)
        {
            // Pairing went off: the requests went with it, and so do their notifications.
            gone.Clear();
            gone.AddRange(asking.Keys);
            foreach (var identity in gone)
                Close(identity);
        }

        // A pair made: say so.
        if (pairing.JustPairedAt != pairedAt)
        {
            pairedAt = pairing.JustPairedAt;
            if (pairing.JustPaired.Length > 0)
                Say("Paired", $"You and {pairing.JustPaired} are paired in Entwine.", ToastKind.Success, TimeSpan.FromSeconds(8));
        }

        // An attempt that ended without a pair. One of auto-pairing ends quietly; the user is asked again a while later.
        if (pairing.Session is { Stage: PairingStage.Failed, Auto: false } session && !ReferenceEquals(session, toldFailure))
        {
            toldFailure = session;
            Say("Pairing did not work", session.Problem, ToastKind.Warning, TimeSpan.FromSeconds(10));
        }
    }

    // ---- somebody asks ----

    /// <summary> Shows a toast for every request that has none yet, and takes away those no longer asked. </summary>
    private void ShowRequests(PairService pairing)
    {
        var requests = pairing.Requests;
        gone.Clear();
        foreach (var (identity, shown) in asking)
        {
            // Gone, or turned from a plain request into an auto-pair request (or back): its toast goes.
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

        gone.Clear();
        foreach (var identity in asking.Keys)
        {
            if (!requests.Exists(request => request.Identity == identity))
                gone.Add(identity);
        }

        foreach (var identity in gone)
            Close(identity);
    }

    private string Show(PairRequest request)
    {
        var from = request.WorldName.Length > 0 ? $"{request.Name} from {request.WorldName}" : request.Name;
        var identity = request.Identity;

        // An auto-pair request is about a player the user's sync plugin syncs them with, who has auto-pair on too; it
        // comes on both sides. Accepting is the only way an auto-pair is started or made on this side; a no, or
        // letting it run out, keeps them away until auto-pair goes off and on.
        var via = request.Via.Length > 0 ? request.Via : "your sync plugin";
        var toast = plugin.Toasts.Show(new Toast
        {
            Id = request.Auto ? $"auto_pair_request_{identity}" : $"pair_request_{identity}",
            Title = request.Auto ? "Auto-pair" : "Pair Request Received",
            Message = request.Auto ? AutoText(request.Name, via) : $"{from} wants to pair with you in Entwine.",
            Kind = ToastKind.Request,
            Duration = RequestShownFor,
            Actions =
            [
                new ToastAction { Label = "Accept", Icon = FontAwesomeIcon.Check, Colour = AcceptColour, OnClick = () => Accept(identity) },
                new ToastAction { Label = "Decline", Icon = FontAwesomeIcon.Times, Colour = DeclineColour, OnClick = () => Decline(identity) },
            ],

            // Run out without an answer: not shown again, and the one who asked just waits.
            RanOut = () =>
            {
                if (asking.Remove(identity))
                    plugin.Pairing.Ignore(identity);
            },
        });

        FileLog.Write(request.Auto ? $"pairing: asked whether to auto-pair with {request.Name} (synced through {via})" : $"pairing: {request.Name} asks to pair");
        return toast.Id;
    }

    /// <summary> What an auto-pair toast says, the same on the side that asks and the side that is asked. </summary>
    internal static string AutoText(string name, string via) => $"{name} (synced through {via}) also uses Entwine. Pair with them?";

    private void Accept(string identity)
    {
        if (!asking.Remove(identity))
            return;

        if (!plugin.Pairing.Accept(identity))
            Say("Could not pair", "They are no longer near, or you have as many pairs as fit.", ToastKind.Warning, TimeSpan.FromSeconds(8));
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

    // ---- the user asks ----

    private void OnMenuOpened(IMenuOpenedArgs args)
    {
        try
        {
            // Only the menu of a character in the world, as in Lightless: a player in a list or a chat line may be anywhere.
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
            Say("Pair request sent", $"Asked {them.Name} to pair. You are paired the moment they accept.", ToastKind.Info, TimeSpan.FromSeconds(6));
            return;
        }

        plugin.Pairing.CanAsk(them, out var why);
        Say("Could not ask", why.Length > 0 ? why : "Pairing is not ready yet.", ToastKind.Warning, TimeSpan.FromSeconds(8));
    }

    private void Say(string title, string text, ToastKind kind, TimeSpan shownFor) => plugin.Toasts.Say(title, text, kind, shownFor);
}
