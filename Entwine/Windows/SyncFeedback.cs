using System;
using System.Numerics;
using Dalamud.Interface;
using Entwine.Pairs;

namespace Entwine.Windows;

/// <summary> A word about sharing that is worth showing for a moment: a change went out, or one came in. </summary>
/// <param name="Text"> The word, with a name in it where there is one. </param>
/// <param name="Short"> The same without the name, for a narrow window. </param>
/// <param name="Tip"> The whole of it, for when the mouse rests on the word. </param>
/// <param name="Strength"> 1 is fully there; it goes to 0 as the word fades. </param>
internal readonly record struct SyncWord(string Text, string Short, string Tip, Vector4 Colour, FontAwesomeIcon Icon, float Strength);

/// <summary> What became of the user's own setup lately. </summary>
/// <param name="Sending"> How many pairs nearby have yet to get the setup as it is now. </param>
/// <param name="Stuck"> True when that has gone on for too long to call it "on its way". </param>
/// <param name="SentAt"> When a change last went out, whichever way; zero for never. </param>
/// <param name="SentTip"> Where it went, in a sentence. </param>
internal readonly record struct SyncOut(int Sending, bool Stuck, long SentAt, string SentTip);

/// <summary>
/// Tells the windows what just happened with the user's setup and with the setups of their pairs, whichever
/// way those travel: Entwine's own pairing or a sync plugin. Without it, switching a part on or off gives no
/// sign that the change went anywhere.
/// </summary>
internal static class SyncFeedback
{
    /// <summary> How long a word stays, the fade at its end included, in milliseconds. </summary>
    public const long ShowFor = 4000;

    public const long FadeFor = 900;

    /// <summary> A change that has not gone out after this long is no longer "on its way". </summary>
    public const long StuckAfter = 6000;

    private static long sendingSince;

    /// <summary> How strongly to show something that happened at a time: 1, going to 0 at the end; 0 once it is over, or if it never happened. </summary>
    public static float Strength(long at, long now)
    {
        if (at == 0)
            return 0f;

        var age = now - at;
        if (age < 0 || age >= ShowFor)
            return 0f;

        return age <= ShowFor - FadeFor ? 1f : (ShowFor - age) / (float)FadeFor;
    }

    /// <summary> What became of the user's own setup. </summary>
    public static SyncOut Out(Plugin plugin, long now)
    {
        var config = plugin.Configuration;
        var sending = 0;
        long sentAt = 0;
        var tip = string.Empty;

        if (config.PairingEnabled)
        {
            var pairing = plugin.Pairing;
            var activity = pairing.Activity;
            sending = activity.Sending;
            if (activity.SentAt != 0)
            {
                sentAt = activity.SentAt;
                tip = $"Your setup reached {pairing.NameOf(activity.SentTo)}.";
            }
        }

        var pickedUp = plugin.Deformer.LocalPickedUpAt;
        if (config.ShareWithPairs && pickedUp > sentAt)
        {
            sentAt = pickedUp;
            tip = "A sync plugin picked up your setup and passes it on to your pairs there.";
        }

        if (sending == 0)
            sendingSince = 0;
        else if (sendingSince == 0)
            sendingSince = now;

        return new SyncOut(sending, sending > 0 && now - sendingSince > StuckAfter, sentAt, tip);
    }

    /// <summary> The word for the top of the main window, or null when there is nothing to say. </summary>
    public static SyncWord? Now(Plugin plugin)
    {
        var now = Environment.TickCount64;
        var outgoing = Out(plugin, now);

        // Coming in: the setup of a pair that arrived changed last.
        var deformer = plugin.Deformer;
        var gotAt = 0L;
        var gotName = string.Empty;
        var gotWhat = string.Empty;
        if (plugin.Configuration.AcceptFromPairs)
        {
            lock (deformer.Gate)
            {
                foreach (var received in deformer.AllReceived())
                {
                    if (!received.Settled || received.ChangedAt <= gotAt)
                        continue;

                    gotAt = received.ChangedAt;
                    gotName = received.Name;
                    gotWhat = Words.Summary(received.Setup, plugin.Configuration.AdultContent);
                }
            }
        }

        if (outgoing.Stuck)
        {
            return new SyncWord("not sent", "not sent",
                "Your change has not reached your pairs nearby yet. The mailbox may be out of reach; Entwine keeps trying.",
                Theme.Warn, FontAwesomeIcon.ExclamationTriangle, 1f);
        }

        if (outgoing.Sending > 0)
        {
            // It breathes while the change is on its way.
            var breath = 0.72f + 0.28f * MathF.Sin(now % 100_000 / 150f);
            return new SyncWord("sending", "sending",
                $"Your setup is on its way to {Words.Count(outgoing.Sending, "pair")} nearby.",
                Theme.Pink, FontAwesomeIcon.ArrowUp, breath);
        }

        var got = Strength(gotAt, now);
        var sent = Strength(outgoing.SentAt, now);
        if (got > 0f && (sent <= 0f || gotAt >= outgoing.SentAt))
        {
            return new SyncWord($"{gotName} updated", "updated", $"{gotName}'s setup arrived: {gotWhat}.",
                Theme.Blue, FontAwesomeIcon.ArrowDown, got);
        }

        if (sent > 0f)
            return new SyncWord("sent", "sent", outgoing.SentTip, Theme.Pink, FontAwesomeIcon.Check, sent);

        return null;
    }
}
