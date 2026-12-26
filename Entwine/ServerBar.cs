using System;
using System.Numerics;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Utility;
using Entwine.Windows;

namespace Entwine;

/// <summary> Entwine in the game's server info bar, at the top right: the link mark and the name. </summary>
internal sealed class ServerBar : IDisposable
{
    private const string Title = "Entwine";

    private static readonly Vector4 Off = new(0.62f, 0.62f, 0.66f, 1f);
    private static readonly Vector4 TouchColour = new(0.42f, 0.78f, 1f, 1f);

    private readonly Plugin plugin;
    private IDtrBarEntry? entry;

    private bool failed;

    private (bool Show, bool On, bool Touch, bool Hidden, string Waits)? shown;

    public ServerBar(Plugin plugin) => this.plugin = plugin;

    /// <summary> Every framework update: shown or hidden as its setting says, and its words when the switches change. </summary>
    public void Tick()
    {
        var config = plugin.Configuration;
        if (failed || (entry == null && !config.ServerBar))
            return;

        if (entry == null)
        {
            try
            {
                entry = Plugin.DtrBar.Get(Title);
                entry.OnClick = OnClick;
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.Warning(e, "Entwine could not add itself to the server info bar.");
                FileLog.Write($"server info bar entry not added: {e.Message}");
                return;
            }
        }

        (bool Show, bool On, bool Touch, bool Hidden, string Waits) now = (config.ServerBar, config.Works, config.Works && plugin.Acts.KeepOn, plugin.Hidden, config.Enabled ? config.Paused : string.Empty);
        if (shown == now)
            return;

        shown = now;
        entry.Shown = now.Show;
        entry.Text = Words(now.On, now.Touch, now.Hidden);
        entry.Tooltip = now.Hidden ? "Everything of Entwine is hidden on screen.\nClick: show it again." : Tip(now.On, now.Touch, now.Waits);
    }

    private static SeString Words(bool on, bool touch, bool hidden)
    {
        var words = new Lumina.Text.SeStringBuilder();
        words.PushColorRgba(on ? Theme.MainSwitch : Off);
        words.Append($"{SeIconChar.LinkMarker.ToIconString()} Entwine");
        words.PopColor();
        if (touch)
        {
            words.PushColorRgba(TouchColour);
            words.Append(" touch");
            words.PopColor();
        }

        if (hidden)
        {
            words.PushColorRgba(Off);
            words.Append(" hidden");
            words.PopColor();
        }

        return words.ToReadOnlySeString().ToDalamudString();
    }

    private static string Tip(bool on, bool touch, string waits)
    {
        var state = waits.Length > 0 ? $"Entwine waits while you're {waits}." : !on ? "Entwine is off: it changes nothing."
            : touch ? "Entwine is on. Pet and hold without a key is on: a click on someone pets, holding the button holds."
            : "Entwine is on.";
        return $"{state}\nClick: switch it {(on || waits.Length > 0 ? "off" : "on")}. Right-click: the main window.\nShift-click: pet and hold without a key {(touch ? "off" : "on")}.";
    }

    private void OnClick(DtrInteractionEvent click)
    {
        if (plugin.Hidden)
        {
            plugin.FlipHidden(inChat: false);
            return;
        }

        if (click.ClickType == MouseClickType.Right)
        {
            plugin.ToggleMainUi();
            return;
        }

        if (click.ModifierKeys.HasFlag(ClickModifierKeys.Shift))
        {
            plugin.FlipTouch(inChat: false);
            return;
        }

        plugin.SetEnabled(!plugin.Configuration.Enabled, announce: false);
    }

    public void Dispose()
    {
        entry?.Remove();
        entry = null;
    }
}
