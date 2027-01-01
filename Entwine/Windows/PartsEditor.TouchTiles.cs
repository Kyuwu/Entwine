using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Entwine.Deform;

namespace Entwine.Windows;

/// <summary> The names and words of Touch, what the hands do right now in one line, and the holds that stay. </summary>
internal sealed partial class PartsEditor
{
    /// <summary> What can be switched about touching by hand: tiles in the card, and Teasing on Click and feel. </summary>
    internal const string SelfTile = "Touch myself", ItselfTile = "Touch itself", LeanTile = "Lean over", ThingsTile = "Touch things", KeepsTile = "Keeps going", StayTile = "Holds stay", TeaseTile = "Teasing";

    /// <summary> The last rows of Click and feel. </summary>
    internal const string MarksRowLabel = "Marks while petting", LegacyRowLabel = "Legacy touch";

    /// <summary> The settings of holding hands, a kiss, hugs and a hand that rests. </summary>
    internal const string TakesHoldLabel = "Takes hold within", TakesHoldHelp = "How close another hand must come to be held.";
    internal const string EyesCloseLabel = "My eyes close", EyesCloseHelp = "The eyes shut as the lips meet, with the game's own face.";
    internal const string ArmsGoLabel = "My arms go", ArmsGoHelp = "By height: the taller one goes over the shoulders.";
    internal const string ReachOutLabel = "How far they reach out", ReachOutHelp = "How far a hand reaches from where the animation has it.";

    /// <summary> What the line at the top of the card says while no hand does anything. </summary>
    internal const string HandsFree = "Your hands are free.";

    /// <summary> How a pet goes about it: its name, what that is like and its icon. </summary>
    internal static readonly (string Name, string Words, FontAwesomeIcon Icon)[] Feels =
    [
        ("Gentle", "slow and light", FontAwesomeIcon.Feather),
        ("Natural", "easy rhythm", FontAwesomeIcon.WaveSquare),
        ("Firm", "quicker, closer", FontAwesomeIcon.Bolt),
    ];

    /// <summary> What a click does, as the settings number it (<see cref="ClickDoes"/>): its name, its icon and what that comes to. </summary>
    internal static readonly (string Name, FontAwesomeIcon Icon, string Words)[] ClickChoices =
    [
        ("By place", FontAwesomeIcon.Magic, "Slaps butt, hips, chest and thighs. Pets everywhere else."),
        ("Pet", FontAwesomeIcon.HandHoldingHeart, "A click always pets."),
        ("Slap", FontAwesomeIcon.HandPaper, "A click slaps, wherever on the body."),
    ];

    /// <summary> The line above those. </summary>
    internal const string ClickTitle = "A click",
        ClickHelp = "What a quick click with your hand does. How hard a slap is goes by How it feels.\nSlaps are for two with adult content on. Anyone else gets a pet.\nAlso /entwine slap.";

    private static readonly string[] LimbNames = ["Hands", "Feet", "Auto"];
    private static readonly FontAwesomeIcon[] LimbIcons = [FontAwesomeIcon.HandPaper, FontAwesomeIcon.ShoePrints, FontAwesomeIcon.Magic];
    private static readonly FontAwesomeIcon[] MarkIcons = [FontAwesomeIcon.EyeSlash, FontAwesomeIcon.MousePointer, FontAwesomeIcon.DotCircle];

    private const string MarksHelp = "Marks: where your hand goes and how it gets there.\nAll places: a dot on every place in reach too.";

    private const string LegacyHelp = "The old touching, by guessed shapes instead of real skin. Only if the new one gives you trouble.";

    /// <summary> At the end of the first page while the mailbox is too old for live boxes. </summary>
    private const string OldMailboxNote = "Your pairs can't see your pets yet: the Entwine server needs an update. It still works on your screen.";

    /// <summary> For the checks: what the card last said above its tiles about hands that are switched off, or null; what its hands did; and what the mouse does. </summary>
    internal static string? TouchNoticeSeen { get; private set; }
    internal static string TouchNowSeen { get; private set; } = string.Empty;
    internal static string MouseLineSeen { get; private set; } = string.Empty;

    /// <summary> What the hands are doing right now, in one line that is always there, so nothing below it moves. While they are free it says how to touch somebody ("how"). </summary>
    private void DrawNow(CharacterSetup setup, SceneMember? member, Member? hugPartner, bool mine, bool live, string name, string? how, bool off = false)
    {
        nowParts.Clear();
        foreach (var (hand, what) in nowAct)
            nowParts.Add($"{hand} on {what}");
        foreach (var (hand, owner, place) in nowPlaced)
            nowParts.Add($"{hand} on {owner}'s {place}");
        if (hugPartner != null)
        {
            nowParts.Add(hugWay switch
            {
                HugWay.Behind => $"Holding {hugPartner.Label} from behind",
                HugWay.Held => $"Held by {hugPartner.Label}",
                HugWay.Side => $"An arm round {hugPartner.Label}",
                _ => hugArms ? $"Hugging {hugPartner.Label}" : $"Leaning in with {hugPartner.Label}",
            });
        }
        foreach (var (hand, what) in nowHolding)
            nowParts.Add($"{hand} holds {what}");
        foreach (var (hand, owner, place) in nowReach)
            nowParts.Add($"{hand} on {owner}'s {place}");

        var busy = nowParts.Count > 0;
        foreach (var hand in setup.Hands ?? [])
        {
            if (live && Pinned(hand) && WaitingWhy(member, hand).Full is { Length: > 0 } why)
                nowParts.Add($"{hand.Name} waits: {why}");
        }

        if (off)
        {
            ImGui.TextColored(Theme.Warn, Ui.Fit(how ?? string.Empty, ImGui.GetContentRegionAvail().X));
            if (ImGui.IsItemHovered())
                Ui.Tooltip("The switch above switches them on again.");
            return;
        }

        var whole = nowParts.Count > 0 ? string.Join(", ", nowParts) : how != null ? how : mine ? HandsFree : touchWords.Get(1, name, string.Empty, static (a, _) => $"{a}'s hands are free.");
        var shown = Ui.Fit(whole, ImGui.GetContentRegionAvail().X);
        ImGui.TextColored(busy ? Theme.Blend(0.5f) : nowParts.Count > 0 || how != null ? Theme.Muted : Theme.Faint, shown);
        if (ImGui.IsItemHovered() && nowParts.Count > 0 && !ReferenceEquals(shown, whole))
            Ui.Tooltip(string.Join("\n", nowParts), how != null ? MouseHow() : string.Empty, string.Empty);
        else if (how != null && ImGui.IsItemHovered())
            Ui.Tooltip(MouseHow());
        TouchNowSeen = whole;
    }

    private readonly List<string> nowParts = new();

    /// <summary> True for a hand that was put somewhere, where that may be shown. </summary>
    private bool Pinned(HandSetup hand) => hand.PinTo.Length > 0 && (!hand.PinAdult || Config.AdultContent);

    /// <summary> What the kiss does, or what to do for one with somebody near who may. </summary>
    private string KissWords(CharacterSetup setup) => (setup.Kiss ? kissMiss : KissMiss.None) switch
    {
        KissMiss.Apart => "step closer",
        KissMiss.Turned => "face each other",
        KissMiss.Lying => "stand or sit up",
        KissMiss.Busy => "a mouth is busy",
        KissMiss.High => "lips don't reach",
        _ => setup.KissEyes ? "lips meet" : "eyes stay open",
    };

    /// <summary> How near another hand has to come before a hand takes hold, in a few words. </summary>
    private static string HoldWords(CharacterSetup setup, List<HandSetup> hands)
    {
        if (!setup.Holding)
            return "hands that come close";

        var (least, most) = (float.MaxValue, 0f);
        foreach (var hand in hands)
        {
            if (hand.Enabled)
                (least, most) = (MathF.Min(least, hand.GrabDistance), MathF.Max(most, hand.GrabDistance));
        }

        return most <= 0f ? "no hand is on" : most - least < 0.005f ? $"within {most * 100f:F0} cm" : $"within {least * 100f:F0} to {most * 100f:F0} cm";
    }

    /// <summary> Every hold that stays, with "waiting" while its hand cannot be there and a cross that takes it off. </summary>
    private void DrawKept(string of)
    {
        var acts = plugin.Acts;
        var holds = acts.KeptBy(of);
        var right = ImGui.GetWindowPos().X + ImGui.GetContentRegionMax().X;
        for (var i = 0; i < holds.Count; i++)
        {
            // Each hold that stays is a chip on the line, as many to a line as fit; one that waits shows faint.
            var hold = holds[i];
            var label = ActInput.KeptChip(hold);
            if (i > 0)
                NextOnLine(right, Ui.ChipWidth(label, FontAwesomeIcon.Times));
            ImGui.PushID(1000 + i);
            var lift = Ui.Chip(label, FontAwesomeIcon.Times, hold.Running, Theme.Lilac);
            if (ImGui.IsItemHovered())
                Ui.Tooltip($"{ActInput.KeptWords(hold)}{(hold.Running ? string.Empty : ", waiting until it can go there again")}.\nClick to take {(hold.Feet ? "this foot" : "this hand")} off.");
            ImGui.PopID();
            if (lift)
            {
                acts.Lift(hold);
                break;
            }
        }
    }

    /// <summary> Every placed hand of a character, with why it is not there just now and a cross that lifts it; nothing while none is placed. </summary>
    private void DrawPlaced(CharacterSetup setup, SceneMember? member)
    {
        var hands = setup.Hands ?? [];
        for (var i = 0; i < hands.Count; i++)
        {
            var hand = hands[i];
            if (!Pinned(hand))
                continue;

            ImGui.PushID($"pin{i}");
            var lift = ImGui.GetContentRegionMax().X - ImGui.GetFrameHeight();
            var (whyFull, whyShort) = WaitingWhy(member, hand);
            var whole = $"{hand.Name} on {hand.PinTo}'s {hand.PinSpot.ToLowerInvariant()}";
            var why = whyFull;
            var room = lift - 8f * S - ImGui.GetCursorPosX();
            if (why.Length > 0 && ImGui.CalcTextSize($"{hand.Name} on {hand.PinSpot.ToLowerInvariant()}").X + ImGui.CalcTextSize(why).X + 10f * S > room)
                why = whyShort;
            var whyWidth = why.Length > 0 ? ImGui.CalcTextSize(why).X + 10f * S : 0f;
            ImGui.AlignTextToFramePadding();
            var pinText = PinLine(hand, room - whyWidth, out var shortened);
            ImGui.TextColored(Theme.Muted, pinText);
            if (shortened && ImGui.IsItemHovered())
                Ui.Tooltip(whyFull.Length > 0 ? $"{whole}\n\nNot there now: {whyFull}." : whole);
            if (why.Length > 0)
            {
                ImGui.SameLine(lift - whyWidth);
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(Theme.Faint, why);
                if (ImGui.IsItemHovered())
                    Ui.Tooltip($"Not there now: {whyFull}. It goes back when it can.");
            }

            ImGui.SameLine(lift);
            if (Ui.IconButton("lift", FontAwesomeIcon.Times, "Lift this hand."))
            {
                hand.PinTo = hand.PinSpot = string.Empty;
                hand.PinAdult = false;
                (hand.PinAcross, hand.PinAlong) = (0f, 0f);
                Config.Save();
            }

            ImGui.PopID();
        }
    }
}
