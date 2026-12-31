using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Pairing;

namespace Entwine.Windows;

/// <summary> What others can see: what goes to pairs, to people just met, to a sync plugin and to the server, and what comes in now. The server's address is here too. </summary>
internal sealed partial class SettingsWindow
{
    private const string AddressTitle = "Use another server", AddressHelp = "Only if you run your own. Most players keep Entwine's own.";

    private bool showAddress;
    private string mailboxText = string.Empty;
    private bool mailboxEditing;

    /// <summary> What comes in, from pairs, from people just met and through a sync plugin, and what was picked up: written anew once a second as it says how long ago. </summary>
    private readonly List<string> seePairs = [], seeMet = [], seeThrough = [];
    private string seePicked = string.Empty;
    private long seeAt = -1;

    private void DrawSee(PairService pairing, bool narrow)
    {
        Gap(8f);
        DrawBackTitle(SeeTitle, "What your pairs, people you just met and the Entwine server get to see.", PairsView.How);
        RefreshSee();
        var adult = Config.AdultContent;

        SeeSection("Your pairs", named: false);
        SeeLine("What you have on waits for each of them in a locked box, also while they are away.");
        SeeLine(adult ? "Your companions, your animations, and what your hands and intimate mode do, only go to them while they are near." : "Your companions, your animations, and what your hands do, only go to them while they are near.");
        SeeLine("What they have on is used on their character only, and never saved.");
        if (seePairs.Count == 0)
            SeeLine("Nothing comes in from them right now.");
        SeeComes(seePairs);

        SeeSection("People you just met, on Anyone near");
        SeeLine(PairRules.ForRest(Config).Close == PairClose.HandsOff ? "Your companions, your dances and solos, and what your hands do. No hugs and no touch, as you picked Hands off for everyone else."
            : adult ? "Without 18+: your companions, your dances and solos, and what your hands do. A hug, and their hands on your head, shoulders, arms and back. No kisses."
            : "Your companions, your dances and solos, and what your hands do. A hug, and their hands on your head, shoulders, arms and back. No kisses.");
        if (adult)
            SeeLine("With 18+ on for you both they get what your pairs get. They can't start animations with you.");
        SeeLine("Nobody checks who is who.");
        SeeLine(PublicLine);
        SeeComes(seeMet);

        SeeSection("Your sync plugin");
        SeeLine("One that knows Entwine passes on what you have on by itself, also while pairing is off.");
        SeeLine(seePicked);
        SeeComes(seeThrough);

        SeeSection("The Entwine server");
        DrawOnline(pairing.Online);
        SeeLine("Locked boxes it can't open. One is gone 30 days after you last wrote to it. It is never told a name.");
        SeeLine("Your IP address, as any website does, and when you read or write.");
        SeeLine("Who might be near you. These lookups come from names, so whoever runs it and has a list of names could tell.");
        SeeLine("With Others can find me: a mark under your name. Anyone who knows your name can look it up, from anywhere.");
        SeeLine("With Anyone near: a mark under your name with a key in it. Somebody near you could pose as another player there.");
        SeeLine("Whoever runs it, or somebody who knows both your names and is faster, could pose as your friend while you two pair.");
        SeeLine("A random number about once a minute, to count who is online. Kept a few minutes.");
        SeeLine("Nothing at all while pairing is off.");
        Gap(9f);
        DrawAddress(pairing);
    }

    /// <summary> "named": the search finds it here. </summary>
    private static void SeeSection(string title, bool named = true)
    {
        Gap(9f);
        ImGui.TextUnformatted(title);
        if (named)
            Search.Named(title, title: true);
        Gap(2f);
    }

    private static void SeeLine(string words, Vector4? ink = null, bool dot = true)
    {
        var min = ImGui.GetCursorScreenPos();
        if (dot)
            ImGui.GetWindowDrawList().AddCircleFilled(min + new Vector2(4f * S, ImGui.GetTextLineHeight() * 0.55f), 2f * S, Theme.U32(Theme.Pink), 12);
        ImGui.SetCursorScreenPos(min + new Vector2(13f * S, 0f));
        Ui.Wrapped(words, ink);
        Gap(3f);
    }

    /// <summary> What comes in right now from those a section is about, while anything does. </summary>
    private static void SeeComes(List<string> comes)
    {
        if (comes.Count > 0)
            SeeLine("Coming in now:");
        foreach (var words in comes)
            SeeLine(words, Theme.Text, dot: false);
    }

    /// <summary> What each one near sends, and what a sync plugin picked up. </summary>
    private void RefreshSee()
    {
        var second = Environment.TickCount64 / 1000;
        if (second == seeAt)
            return;

        seeAt = second;
        seePairs.Clear();
        seeMet.Clear();
        seeThrough.Clear();
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            if (deformer.LastAskedForLocal == 0)
            {
                seePicked = "None has asked for it yet.";
            }
            else
            {
                var mine = deformer.LocalName.Length > 0 ? Config.SavedSetup(deformer.LocalName) : null;
                seePicked = $"It picked that up {Words.Ago(deformer.LastAskedForLocal)}: {(mine == null ? "what everybody starts with" : Words.Summary(mine, Config.AdultContent))}.";
            }

            foreach (var received in deformer.AllReceived())
            {
                // What another plugin handed over has no sender.
                var comes = received.Whose.Length == 0 ? seeThrough : received.Trust == Entwine.Pairs.Trust.Pair ? seePairs : seeMet;
                if (received.Settled)
                    comes.Add($"{received.Name}: {Words.Summary(received.Setup, Config.AdultContent)}, {Words.Ago(received.ChangedAt)}.");
            }
        }
    }

    /// <summary> How many Entwine users have pairing on right now, while the server says so. </summary>
    private void DrawOnline(int? online)
    {
        if (online is not { } count)
            return;

        if (count != onlineShown)
        {
            onlineShown = count;
            onlineText = count == 1 ? "1 person has pairing on right now." : $"{count} people have pairing on right now.";
        }

        SeeLine(onlineText, Theme.Text);
        if (ImGui.IsItemHovered())
            Ui.Tooltip("Entwine users with pairing on right now, you included. Counted without names.");
    }

    /// <summary> The server's address, with a way back to Entwine's own and a button to try it: open by itself when it is another one or can't be right. </summary>
    private void DrawAddress(PairService pairing)
    {
        var wrong = !HttpMailbox.TryParseAddress(Config.MailboxUrl, out _);
        if (!showAddress && !wrong && string.Equals(Config.MailboxUrl, HttpMailbox.DefaultAddress, StringComparison.Ordinal))
        {
            if (Ui.Button(AddressTitle, FontAwesomeIcon.Server, tooltip: AddressHelp))
                showAddress = true;
            Note(AddressTitle);
            return;
        }

        ImGui.TextColored(Theme.Muted, "Server address");
        Search.Named(AddressTitle, AddressHelp);
        Gap(4f);
        if (!mailboxEditing)
            mailboxText = Config.MailboxUrl;

        // The box over the whole width, so the address is not cut.
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        ImGui.InputTextWithHint("##address", "https://", ref mailboxText, 200);
        mailboxEditing = ImGui.IsItemActive();
        if (ImGui.IsItemDeactivatedAfterEdit())
            SetMailbox(mailboxText);

        Gap(6f);
        if (Ui.Button("Default", FontAwesomeIcon.Undo, tooltip: "Back to Entwine's own server."))
        {
            SetMailbox(HttpMailbox.DefaultAddress);
            showAddress = false;
        }

        ImGui.SameLine(0f, 7f * S);
        ImGui.BeginDisabled(!pairing.Running);
        if (Ui.Button("Check", FontAwesomeIcon.Sync, tooltip: "Asks the server whether it is there."))
            pairing.Knock();
        ImGui.EndDisabled();

        if (!wrong)
            return;
        Gap(6f);
        Ui.Wrapped("That address won't work. It must start with https://.", Theme.Bad);
    }

    private void SetMailbox(string text)
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length == 0)
            text = HttpMailbox.DefaultAddress;

        mailboxText = text;
        if (string.Equals(Config.MailboxUrl, text, StringComparison.Ordinal))
            return;

        Config.MailboxUrl = text;
        Config.Save();
    }
}
