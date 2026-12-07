using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using Entwine.Deform;

namespace Entwine;

/// <summary>
/// Turns one character's setup into a line of text and back. The same line serves two ways of passing a setup
/// on: copied and pasted by hand, or carried to the user's pairs by a sync plugin (see <c>IpcProvider</c>).
/// Entwine itself sends nothing anywhere.
/// </summary>
internal static class ShareCode
{
    private const string Prefix = "ENT1:";

    /// <summary> What codes started with while the plugin still went by its working name. Same contents. </summary>
    private const string OldPrefix = "DVT1:";
    private const int MaxCodeLength = 40_000;
    private const int MaxJsonBytes = 200_000;

    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };

    /// <summary>
    /// What every code says to plugins from before slapping was taken out, as the hardest slap others may give: no
    /// firmer than a pet, so such a plugin's slap lands as no more than a pat. Entwine itself no longer reads it.
    /// </summary>
    public const float OldSlapMost = 0.25f;

    public static string Encode(CharacterSetup setup)
    {
        var node = JsonSerializer.SerializeToNode(setup, Options)!;
        node["SlapMost"] = OldSlapMost;
        var json = JsonSerializer.SerializeToUtf8Bytes(node, Options);
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
            deflate.Write(json, 0, json.Length);

        return Prefix + Convert.ToBase64String(packed.ToArray());
    }

    /// <summary>
    /// The code that travels to other players through a sync plugin: only the parts that are switched on, and
    /// without the character's name. A setup with every part off still gives a code; it says "I take no part".
    /// </summary>
    /// <param name="adult"> Adult content is on. Off, no plug, socket or adult place goes out at all. </param>
    public static string EncodeForPairs(CharacterSetup setup, bool adult = true)
    {
        var trimmed = new CharacterSetup
        {
            Name = string.Empty,
            Plugs = adult ? (setup.Plugs ?? []).FindAll(p => p is { Enabled: true }) : [],
            Sockets = adult ? (setup.Sockets ?? []).FindAll(s => s is { Enabled: true }) : [],
            Hands = (setup.Hands ?? []).FindAll(h => h is { Enabled: true }).ConvertAll(h => adult || !h.PinAdult ? h : WithoutPin(h)),
            Spots = OfferedSpots(setup, adult),
            Adult = adult,
            Hugs = setup.Hugs,
            Holding = setup.Holding,
            HugArms = setup.HugArms,
            Give = setup.Give,
            Watched = setup.Watched,

            // Older plugins skip what they do not know; a setup from one of them reacts as a new one does.
            Reacts = setup.Reacts,
            ReactStrength = setup.ReactStrength,

            // The same for the face and the trembling; with adult content off neither goes out.
            Expression = adult ? setup.Expression : string.Empty,
            Excited = adult && setup.Excited,
            ExcitedStrength = setup.ExcitedStrength,
        };

        return Encode(trimmed);
    }

    /// <summary>
    /// The places that go out: every one where anything at all may be done. The ones a hand may rest on go first, so
    /// a plugin from before grabbing, which keeps only so many places and uses only those, loses none of them to a
    /// place it would skip anyway.
    /// </summary>
    private static List<SpotSetup> OfferedSpots(CharacterSetup setup, bool adult)
    {
        var offered = (setup.Spots ?? []).FindAll(s => s != null && s.IsOffered() && (adult || !Deform.PartTemplates.IsAdult(s.Template)));
        var ordered = offered.FindAll(s => s.Enabled);
        ordered.AddRange(offered.FindAll(s => !s.Enabled));
        return ordered;
    }

    /// <summary> A hand as it goes out while adult content is off: where it was put on an adult place is left out. The saved one is not changed. </summary>
    private static HandSetup WithoutPin(HandSetup hand)
    {
        var copy = hand.Copy();
        copy.PinTo = copy.PinSpot = string.Empty;
        copy.PinAdult = false;
        return copy;
    }

    /// <summary> Reads a pasted code. Whatever it holds is forced into safe ranges before it is returned. </summary>
    public static bool TryDecode(string? text, out CharacterSetup setup, out string problem)
    {
        setup = new CharacterSetup();
        text = (text ?? string.Empty).Trim();

        if (text.StartsWith(OldPrefix, StringComparison.Ordinal))
            text = Prefix + text[OldPrefix.Length..];

        if (!text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            problem = "That is not an Entwine setup code.";
            return false;
        }

        if (text.Length > MaxCodeLength)
        {
            problem = "The code is too long.";
            return false;
        }

        try
        {
            var packed = Convert.FromBase64String(text[Prefix.Length..]);
            using var input = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
            using var json = new MemoryStream();

            // Unpack with a ceiling, so a tiny code cannot blow up into something huge.
            var buffer = new byte[8192];
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                json.Write(buffer, 0, read);
                if (json.Length > MaxJsonBytes)
                {
                    problem = "The code unpacks to too much data.";
                    return false;
                }
            }

            var decoded = JsonSerializer.Deserialize<CharacterSetup>(json.ToArray(), Options);
            if (decoded == null)
            {
                problem = "The code is empty.";
                return false;
            }

            decoded.Sanitize();
            setup = decoded;
            problem = string.Empty;
            return true;
        }
        catch (Exception e) when (e is FormatException or JsonException or InvalidDataException or IOException)
        {
            problem = "The code is damaged or incomplete.";
            return false;
        }
    }
}
