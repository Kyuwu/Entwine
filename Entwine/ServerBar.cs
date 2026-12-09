using System;
using System.Numerics;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Utility;
using Entwine.Windows;

namespace Entwine;

/// <summary>
/// Entwine in the game's server info bar, at the top right: the link mark and the name, in colour while Entwine is on
/// and gray while it is off, with "touch" after it while petting and holding stays on without a key. A click flips
/// the main switch, a right click opens or closes the main window, a shift-click flips touch without a key. Its own
/// setting hides it; Dalamud's settings for the bar can hide it too, and move it.
/// </summary>
internal sealed class ServerBar : IDisposable
{
    private const string Title = "Entwine";

    private static readonly Vector4 Off = new(0.62f, 0.62f, 0.66f, 1f);
    private static readonly Vector4 TouchColour = new(0.42f, 0.78f, 1f, 1f);

    private readonly Plugin plugin;
    private IDtrBarEntry? entry;

    // The game's bar is not there in the first moments, or another plugin took the name: then it stays out.
    private bool failed;

    // What the entry shows now, so its words are only made again when that changes.
    private (bool Show, bool On, bool Touch, bool Hidden)? shown;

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

        (bool Show, bool On, bool Touch, bool Hidden) now = (config.ServerBar, config.Enabled, config.Enabled && config.ActsEnabled && plugin.Acts.KeepOn, plugin.Hidden);
        if (shown == now)
            return;

        shown = now;
        entry.Shown = now.Show;
        entry.Text = Words(now.On, now.Touch, now.Hidden);
        entry.Tooltip = now.Hidden ? "Everything of Entwine is hidden on screen.\nClick: show it again." : Tip(now.On, now.Touch);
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

    private static string Tip(bool on, bool touch)
    {
        var state = !on ? "Entwine is off: it changes nothing."
            : touch ? "Entwine is on. Touch without a key is on: a click on someone pets, holding the button holds."
            : "Entwine is on.";
        return $"{state}\nClick: switch it {(on ? "off" : "on")}. Right-click: the main window.\nShift-click: touch without a key {(touch ? "off" : "on")}.";
    }

    private void OnClick(DtrInteractionEvent click)
    {
        // Hidden, any click shows it again first: the bar is the one thing of Entwine still in sight.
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
