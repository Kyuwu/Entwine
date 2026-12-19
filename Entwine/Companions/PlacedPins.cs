using System;
using System.Text;
using Entwine.Deform;

namespace Entwine.Companions;

/// <summary> Where a companion's hands are placed, as one line of text for its owner's pairs: for each hand which one it is,
/// whom it is on, the place there, and whether that is one for adults. </summary>
internal static class PlacedPins
{
    /// <summary> As long as the text may be, in bytes: more hands than fit are left out. </summary>
    public const int MostBytes = 240;

    private const char Between = '\t', Next = '\n';

    /// <summary> The text for a setup's placed hands; places for adults only with adult content on. </summary>
    public static string Of(CharacterSetup setup, bool adult)
    {
        var text = string.Empty;
        foreach (var hand in setup.Hands ?? [])
        {
            if (hand is not { Enabled: true } || hand.PinTo.Length == 0 || hand.PinSpot.Length == 0 || (hand.PinAdult && !adult)
                || hand.Template is not (PartTemplates.RightHand or PartTemplates.LeftHand))
                continue;

            var one = $"{(hand.Template == PartTemplates.RightHand ? 'R' : 'L')}{(hand.PinAdult ? '1' : '0')}{Between}{hand.PinTo}{Between}{hand.PinSpot}";
            var longer = text.Length == 0 ? one : text + Next + one;
            if (Encoding.UTF8.GetByteCount(longer) <= MostBytes)
                text = longer;
        }

        return text;
    }

    /// <summary> The text as it goes in a companion box; none when it does not fit. </summary>
    public static byte[] Bytes(string pins) => Encoding.UTF8.GetBytes(pins) is { Length: <= MostBytes } bytes ? bytes : [];

    public static string Text(ReadOnlySpan<byte> bytes) => Encoding.UTF8.GetString(bytes);

    /// <summary> Lifts every placed hand of a setup. </summary>
    public static void Clear(CharacterSetup setup)
    {
        foreach (var hand in setup.Hands ?? [])
            Put(hand, string.Empty, string.Empty, false);
    }

    /// <summary> Places a setup's hands as the text says; what makes no sense in it is left out. </summary>
    public static void Apply(CharacterSetup setup, string pins)
    {
        foreach (var line in pins.Split(Next))
        {
            var parts = line.Split(Between);
            if (parts.Length != 3 || parts[0].Length != 2 || parts[0][0] is not ('R' or 'L'))
                continue;

            var which = parts[0][0] == 'R' ? PartTemplates.RightHand : PartTemplates.LeftHand;
            if ((setup.Hands ?? []).Find(hand => hand.Template == which) is { } found)
                Put(found, parts[1], parts[2], parts[0][1] == '1');
        }

        setup.Sanitize();
    }

    private static void Put(HandSetup hand, string owner, string spot, bool adult) => (hand.PinTo, hand.PinSpot, hand.PinAdult) = (owner, spot, adult);
}
