using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary> Under Developer tools, folded: what every pair close by gets of the user right now, what comes from them, and why something does not. </summary>
internal sealed partial class SettingsWindow
{
    internal const string PairsGetTitle = "What pairs get";

    private const string NeverSent = "Never sent: the floating friend, an animation with a companion, and what you mute. Hugs and kisses every screen works out by itself.";

    private bool showPairsGet;

    private void DrawPairsGet()
    {
        if (BeginFold("pairs-get", FontAwesomeIcon.ExchangeAlt, PairsGetTitle, ref showPairsGet))
        {
            Search.Named(PairsGetTitle, "What is sent to each pair close by right now, what comes from them, and why something is not sent or not shown.", title: true);

            // A finished copy: nobody waits for the drawing.
            var report = plugin.Pairing.Report();
            if (report.Trouble.Length > 0)
                Ui.Wrapped(report.Trouble, Theme.Warn);

            if (report.Pairs.Count > 0)
            {
                var wide = MathF.Max(ImGui.CalcTextSize("From them").X, ImGui.CalcTextSize("not shown").X) + 10f * S;
                var from = ImGui.GetContentRegionMax().X - wide;
                var to = from - wide;
                ImGui.TextColored(Theme.Faint, "Close by");
                At(to, "To them", Theme.Faint);
                if (ImGui.IsItemHovered())
                    Ui.Tooltip("What lies on the Entwine server for them. Whether their screen shows it only their own page can say, under From them.");
                At(from, "From them", Theme.Faint);
                if (ImGui.IsItemHovered())
                    Ui.Tooltip("What came from them, and whether your screen shows it.");
                foreach (var card in report.Pairs)
                    DrawPairCard(card, to, from);
            }
            else if (report.Trouble.Length == 0)
            {
                Ui.Wrapped("None of your pairs is close by.");
            }

            if (report.Pairs.Count > 0 || report.Away.Length > 0 || report.Strangers.Length > 0)
                Ui.RowLine();
            if (report.More.Length > 0)
                Ui.Wrapped(report.More, Theme.Faint);
            if (report.Strangers.Length > 0)
                Ui.Wrapped(report.Strangers, Theme.Faint);
            if (report.Away.Length > 0)
                Ui.Wrapped(report.Away, Theme.Faint);
            Ui.Wrapped(NeverSent, Theme.Faint);
        }

        Ui.EndCard();
    }

    /// <summary> A word further along on the line just drawn. </summary>
    private static void At(float x, string text, Vector4 colour)
    {
        ImGui.SameLine(x);
        ImGui.TextColored(colour, text);
    }

    private static void DrawPairCard(PairCard card, float to, float from)
    {
        Ui.RowLine();
        var pill = Ui.PillWidth(card.Standing);
        ImGui.TextUnformatted(Ui.Fit(card.Name, to - ImGui.GetCursorPosX() - pill - 12f * S));
        ImGui.SameLine(0f, 6f * S);
        Ui.Pill(card.Standing, card.Connected ? Theme.Good : Theme.Warn, framed: false);
        At(to, card.Sent, Theme.Muted);
        if (ImGui.IsItemHovered())
            Ui.Tooltip("When anything was last sent to them.");
        At(from, card.Heard, Theme.Muted);
        if (ImGui.IsItemHovered())
            Ui.Tooltip("When they last sent anything.");
        Ui.Wrapped(card.Entwine, Theme.Faint);
        if (card.Trouble.Length > 0)
            Ui.Wrapped(card.Trouble, Theme.Warn);

        for (var i = 0; i < card.Lines.Length; i++)
        {
            var line = card.Lines[i];
            if (line.On)
                DrawPairLine(line, Next(card.Lines, i), to, from);
        }

        if (card.Quiet.Length > 0)
            Ui.Wrapped(card.Quiet, Theme.Faint);
    }

    /// <summary> The next line that is on, if any. </summary>
    private static PairLine? Next(PairLine[] lines, int after)
    {
        for (var i = after + 1; i < lines.Length; i++)
        {
            if (lines[i].On)
                return lines[i];
        }

        return null;
    }

    private static void DrawPairLine(PairLine line, PairLine? next, float to, float from)
    {
        Ui.Dot(line.Stuck ? Theme.Warn : Theme.Good, framed: false);
        ImGui.SameLine(0f, 6f * S);
        var left = ImGui.GetCursorPosX();
        ImGui.TextUnformatted(Ui.Fit(line.Name, to - left - 6f * S));
        At(to, line.To.Word, WayColour(line.To));
        At(from, line.From.Word, WayColour(line.From));

        // The same reason for the line under it is said once, under both.
        DrawWhy(line.To, next?.To.Why, left);
        DrawWhy(line.From, next?.From.Why, left);
    }

    private static Vector4 WayColour(in PairWay way) => way.State switch
    {
        WayState.Not => Theme.Warn,
        WayState.Quiet => Theme.Faint,
        _ => Theme.Muted,
    };

    private static void DrawWhy(in PairWay way, string? nextWhy, float left)
    {
        if (way.Why.Length == 0 || way.Why == nextWhy)
            return;

        ImGui.SetCursorPosX(left);
        Ui.Wrapped(way.Why, way.State == WayState.Not ? Theme.Muted : Theme.Faint);
    }
}
