using System;
using System.Collections.Generic;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> Whose hands the mouse has: the user's own, or a companion's while its Touch card says so. A companion touches with all the user does: pets, holds, feet, things, and
/// holds that stay. Its hands that stay on somebody are saved in its setup, which is what the user's pairs are told of. </summary>
internal sealed partial class ActInput
{
    private string playAs = string.Empty;

    /// <summary> The frame its card was last drawn in; negative until it is for the first time. </summary>
    private int playedShown = -1;

    /// <summary> The holds that stay of each companion, by its name. </summary>
    private readonly Dictionary<string, List<KeptHold>> keptOf = new(StringComparer.Ordinal);

    /// <summary> The companion whose hands the mouse has, by name; empty for the user's own. </summary>
    public string PlayAs => playAs;

    private bool AsSelf => playAs.Length == 0;

    /// <summary> The holds that stay of whoever's hands the mouse has. </summary>
    private List<KeptHold> Staying => HoldsOf(playAs);

    /// <summary> Gives the mouse a companion's hands, or with an empty name the user's own again. A press under way ends first, with the hands it began with. </summary>
    public void PlayWith(string companion)
    {
        if (string.Equals(playAs, companion, StringComparison.Ordinal))
            return;

        Stop();
        (playAs, playedShown) = (companion, -1);
        FileLog.Write(companion.Length > 0 ? $"touch: the mouse has {companion}'s hands" : "touch: the mouse has the user's own hands");
    }

    /// <summary> Called by the companion's Touch card, the way out, every frame it is there. </summary>
    public void MarkShown() => playedShown = ImGui.GetFrameCount();

    /// <summary> Once a frame, before the windows: a companion gone, or its card closed, gives the user their own hands back. </summary>
    private void CheckPlayed()
    {
        if (AsSelf)
            return;

        var gone = !plugin.Configuration.Works || !plugin.Configuration.IsCompanion(playAs) || plugin.Deformer.Find(playAs) is not { FromCompanion: true };
        if (gone || (playedShown >= 0 && ImGui.GetFrameCount() - playedShown > 1))
            PlayWith(string.Empty);
    }

    /// <summary> The scene's body of a companion by name, or with an empty name the user's own. </summary>
    private SceneMember? Holder(string of)
    {
        var name = of.Length > 0 ? of : plugin.Deformer.LocalName;
        return name.Length > 0 ? plugin.Deformer.Find(name) : null;
    }

    private List<KeptHold> HoldsOf(string of)
    {
        if (of.Length == 0)
            return kept;
        if (!keptOf.TryGetValue(of, out var holds))
            keptOf[of] = holds = new List<KeptHold>();
        return holds;
    }

    /// <summary> The holds that stay of a companion by name, or with an empty name the user's own. </summary>
    internal IReadOnlyList<KeptHold> KeptBy(string of) => HoldsOf(of);

    /// <summary> True while the press under way has this hand or foot. </summary>
    private bool Pressing(string of, bool right, bool feet)
        => press != null && press.Feet == feet && string.Equals(of, playAs, StringComparison.Ordinal) && press.Hands.Exists(doing => doing.Right == right);

    private HandSetup? HandSetupOf(string of, bool right)
        => (plugin.Configuration.SavedSetup(of)?.Hands ?? []).Find(hand => hand.Template == (right ? PartTemplates.RightHand : PartTemplates.LeftHand));

    private static void Unpin(HandSetup hand) => (hand.PinTo, hand.PinSpot, hand.PinAdult, hand.PinAcross, hand.PinAlong) = (string.Empty, string.Empty, false, 0f, 0f);

    /// <summary> Saves a companion's hand that stays on somebody in its setup. The user's own holds, feet, things and its own body are for now only. </summary>
    private void SavePin(KeptHold hold, bool adult)
    {
        if (hold.Of.Length == 0 || hold.Feet || hold.Own || hold.World != null || HandSetupOf(hold.Of, hold.Right) is not { } hand)
            return;

        hold.Pinned = true;
        (hand.PinTo, hand.PinSpot, hand.PinAdult, hand.PinAcross, hand.PinAlong) = (hold.Owner, hold.Place, adult, hold.On.X, hold.On.Y);
        plugin.Configuration.Save();
        FileLog.Write($"touch: {KeptWords(hold)} stays");
    }

    /// <summary> Brings a companion's holds in line with the hands its setup has on somebody: saved before, or changed since by something else than the mouse. </summary>
    private void FromSetup(string of, List<KeptHold> holds)
    {
        if (plugin.Configuration.SavedSetup(of)?.Hands is not { } hands)
            return;

        foreach (var hand in hands)
        {
            if (hand.Template is not (PartTemplates.RightHand or PartTemplates.LeftHand))
                continue;

            // What the mouse has in hand is settled when it is let go.
            var right = hand.Template == PartTemplates.RightHand;
            if (Pressing(of, right, feet: false))
                continue;

            var pinned = hand is { Enabled: true, PinTo.Length: > 0, PinSpot.Length: > 0 } && (!hand.PinAdult || plugin.Configuration.AdultContent);
            var at = -1;
            for (var i = 0; i < holds.Count; i++)
            {
                if (holds[i].Right == right && !holds[i].Feet && (holds[i].Pinned || pinned))
                    at = i;
            }

            if (at >= 0 && pinned && holds[at].Pinned && holds[at].Owner == hand.PinTo && holds[at].Place == hand.PinSpot)
            {
                holds[at].On = new System.Numerics.Vector2(hand.PinAcross, hand.PinAlong);
                continue;
            }

            if (at >= 0)
            {
                if (Holder(of) is { } me)
                    plugin.Deformer.LetGo(me, right, holds[at].Serial);
                holds.RemoveAt(at);
            }

            if (pinned)
                holds.Add(new KeptHold
                {
                    Of = of, Pinned = true, OnUser = string.Equals(hand.PinTo, plugin.Deformer.LocalName, StringComparison.Ordinal),
                    Owner = hand.PinTo, Place = hand.PinSpot, Right = right, Feet = false, Own = false,
                    On = new System.Numerics.Vector2(hand.PinAcross, hand.PinAlong), Serial = ++serial, Waits = true,
                });
        }
    }
}
