using System;
using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Interface.ImGuiNotification;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary>
/// Pairing where the game is: "Send Entwine Pair Request" in the menu of a player nearby, and a notification with
/// Accept and Decline when somebody nearby asks. Also a short word when the user's own attempt ends, since a
/// request is usually sent with no window open.
/// </summary>
internal sealed class PairPrompts : IDisposable
{
    /// <summary> The colour of the E in front of the menu entry: a row of the game's UIColor sheet. </summary>
    private const ushort PrefixColour = 708;

    /// <summary> How long a request stays up unanswered: as long as the one who asked keeps trying. </summary>
    private static readonly TimeSpan RequestShownFor = TimeSpan.FromMinutes(3);

    private readonly Plugin plugin;

    // The notifications on screen, one per player who asked.
    private readonly Dictionary<string, IActiveNotification> asking = new(StringComparer.Ordinal);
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
        foreach (var note in asking.Values)
            note.DismissNow();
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

        // A pair made: say so, with the three words for whoever wants to make sure.
        if (pairing.JustPairedAt != pairedAt)
        {
            pairedAt = pairing.JustPairedAt;
            if (pairing.JustPaired.Length > 0)
            {
                var words = pairing.JustPairedWords;
                Say("Paired", words.Length == 3
                        ? $"You and {pairing.JustPaired} are paired in Entwine. To make sure, you can check that you both see: {string.Join(" · ", words)}."
                        : $"You and {pairing.JustPaired} are paired in Entwine.",
                    NotificationType.Success, TimeSpan.FromSeconds(12));
            }
        }

        // An attempt that ended without a pair.
        if (pairing.Session is { Stage: PairingStage.Failed } session && !ReferenceEquals(session, toldFailure))
        {
            toldFailure = session;
            Say("Pairing did not work", session.Problem, NotificationType.Warning, TimeSpan.FromSeconds(10));
        }
    }

    // ---- somebody asks ----

    /// <summary> Shows a notification for every request that has none yet, and takes away those no longer asked. </summary>
    private void ShowRequests(PairService pairing)
    {
        var requests = pairing.Requests;
        foreach (var request in requests)
        {
            if (!asking.ContainsKey(request.Identity))
                asking[request.Identity] = Show(request);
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

    private IActiveNotification Show(PairRequest request)
    {
        var from = request.WorldName.Length > 0 ? $"{request.Name} from {request.WorldName}" : request.Name;
        var note = Plugin.Notifications.AddNotification(new Notification
        {
            Title = "Pair request",
            Content = $"{from} wants to pair with you in Entwine.",
            Type = NotificationType.Info,
            InitialDuration = RequestShownFor,
            UserDismissable = true,
        });

        var identity = request.Identity;
        note.DrawActions += _ => DrawAnswer(identity);
        note.Dismiss += args =>
        {
            // Closed by hand, or run out, without an answer: not shown again, and the one who asked just waits.
            if (args.Reason != NotificationDismissReason.Programmatical && asking.Remove(identity))
                plugin.Pairing.Ignore(identity);
        };

        FileLog.Write($"pairing: {request.Name} asks to pair");
        return note;
    }

    private void DrawAnswer(string identity)
    {
        // A notification is drawn for a moment after it is dismissed, while it fades: answered is answered.
        if (!asking.ContainsKey(identity))
            return;

        if (ImGui.Button("Accept"))
        {
            Close(identity);
            if (!plugin.Pairing.Accept(identity))
                Say("Could not pair", "They are no longer near, or you have as many pairs as fit.", NotificationType.Warning, TimeSpan.FromSeconds(8));
        }

        ImGui.SameLine();
        if (ImGui.Button("Decline"))
        {
            Close(identity);
            plugin.Pairing.Decline(identity);
        }
    }

    /// <summary> Takes a request's notification away; what happens to the request itself is up to the caller. </summary>
    private void Close(string identity)
    {
        if (asking.Remove(identity, out var note))
            note.DismissNow();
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
            Say("Pair request sent", $"Asked {them.Name} to pair. You are paired the moment they accept.", NotificationType.Info, TimeSpan.FromSeconds(6));
            return;
        }

        plugin.Pairing.CanAsk(them, out var why);
        Say("Could not ask", why.Length > 0 ? why : "Pairing is not ready yet.", NotificationType.Warning, TimeSpan.FromSeconds(8));
    }

    private static void Say(string title, string text, NotificationType type, TimeSpan shownFor)
        => Plugin.Notifications.AddNotification(new Notification
        {
            Title = title,
            Content = text,
            Type = type,
            InitialDuration = shownFor,
        });
}
