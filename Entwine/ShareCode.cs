using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;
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

        // Intimate mode's three settings only go out when one of them is not as it comes. Left alone, a setup gives
        // the very code it gave before the mode, byte for byte; whoever reads a code without them takes them as they come.
        if (setup is { Climax: true, ClimaxFace: true, ClimaxStrength: 1f })
        {
            var fields = node.AsObject();
            fields.Remove(nameof(CharacterSetup.Climax));
            fields.Remove(nameof(CharacterSetup.ClimaxFace));
            fields.Remove(nameof(CharacterSetup.ClimaxStrength));
        }

        // The switch for placed hands likewise: on, as it comes, it is left out, and the code is the one from before it.
        if (setup.PlacedHands)
            node.AsObject().Remove(nameof(CharacterSetup.PlacedHands));

        // A plug's "Bends against bodies" switch only goes out where it is off, for the same reason: on, the code is
        // the one from before the switch, and whoever reads a code without it takes it as on.
        if (node[nameof(CharacterSetup.Plugs)] is JsonArray plugs)
        {
            foreach (var plug in plugs)
            {
                if (plug is JsonObject fields && fields[nameof(PlugSetup.FreeBend)] is JsonValue value && value.TryGetValue<bool>(out var bends) && bends)
                    fields.Remove(nameof(PlugSetup.FreeBend));
            }
        }

        // The same for the mouth face: only when it is switched off.
        if (setup.MouthFace)
            node.AsObject().Remove(nameof(CharacterSetup.MouthFace));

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
    /// With placed hands switched off, no hand says where it was put, so older plugins leave them unplaced too.
    /// </summary>
    /// <param name="adult"> Adult content is on. Off, no plug, socket or adult place goes out at all. </param>
    /// <param name="intimate"> Intimate mode's own switch is on. Off, nothing of the mode goes out, as with adult content off. </param>
    public static string EncodeForPairs(CharacterSetup setup, bool adult = true, bool intimate = true) => EncodeKept(Trimmed(setup, adult, intimate));

    /// <summary> A setup as it goes to other players: see <see cref="EncodeForPairs"/>. The saved one is not changed. </summary>
    internal static CharacterSetup Trimmed(CharacterSetup setup, bool adult, bool intimate = true)
    {
        var climax = adult && intimate;
        return new CharacterSetup
        {
            Name = string.Empty,
            Plugs = adult ? (setup.Plugs ?? []).FindAll(p => p is { Enabled: true }) : [],
            Sockets = adult ? (setup.Sockets ?? []).FindAll(s => s is { Enabled: true }) : [],
            Hands = (setup.Hands ?? []).FindAll(h => h is { Enabled: true }).ConvertAll(h => setup.PlacedHands && (adult || !h.PinAdult) ? h : WithoutPin(h)),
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

            // The mouth face as well. With intimate mode's own switch off it goes out as off, so a pair with the mode on
            // shows none on this body either; with adult content off no socket goes out, and it stays as it comes, so
            // the code is the one from before it.
            MouthFace = !adult || (climax && setup.MouthFace),

            // And for the climax of intimate mode: a plugin from before the mode skips the three, and a setup from
            // one reads as taking part. With adult content or the mode's own switch off nothing of them goes out:
            // they stay as they come, and the code is the one from before the mode.
            Climax = !climax || setup.Climax,
            ClimaxFace = !climax || setup.ClimaxFace,
            ClimaxStrength = climax ? setup.ClimaxStrength : 1f,
        };
    }

    // ---- the last few codes made, kept ----
    //
    // Pairing asks for the user's code four times a second, and it changes a few times an hour. Packing it is what
    // costs, so the last few codes are kept with the plain text they were made from: a setup that still gives the
    // same text gets the same code without being packed again. The text holds everything a code is made of, so
    // what comes out is the same code as before, letter for letter.

    private const int KeptCodes = 4;

    private sealed class KeptCode
    {
        public byte[] Json = [];
        public int Length;
        public string Code = string.Empty;
        public long Used;
    }

    private static readonly object KeptGate = new();
    private static readonly KeptCode?[] Kept = new KeptCode?[KeptCodes];
    private static long keptClock;

    [ThreadStatic]
    private static ArrayBufferWriter<byte>? scratch;

    [ThreadStatic]
    private static Utf8JsonWriter? scratchWriter;

    /// <summary> How many times a code was packed anew rather than found among the kept ones. For the offline checks. </summary>
    internal static int Packed;

    private static string EncodeKept(CharacterSetup trimmed)
    {
        var buffer = scratch ??= new ArrayBufferWriter<byte>(32 * 1024);
        buffer.ResetWrittenCount();
        var writer = scratchWriter ??= new Utf8JsonWriter(buffer);
        writer.Reset(buffer);
        JsonSerializer.Serialize(writer, trimmed, Options);
        writer.Flush();
        var json = buffer.WrittenSpan;

        lock (KeptGate)
        {
            foreach (var kept in Kept)
            {
                if (kept != null && kept.Length == json.Length && json.SequenceEqual(kept.Json.AsSpan(0, kept.Length)))
                {
                    kept.Used = ++keptClock;
                    return kept.Code;
                }
            }
        }

        var code = Encode(trimmed);
        System.Threading.Interlocked.Increment(ref Packed);
        lock (KeptGate)
        {
            // Into an empty place, or over the one not asked for the longest.
            var at = 0;
            for (var i = 0; i < Kept.Length; i++)
            {
                if (Kept[i] == null)
                {
                    at = i;
                    break;
                }

                if (Kept[i]!.Used < Kept[at]!.Used)
                    at = i;
            }

            var slot = Kept[at] ??= new KeptCode();
            if (slot.Json.Length < json.Length)
                slot.Json = new byte[json.Length];
            json.CopyTo(slot.Json);
            slot.Length = json.Length;
            slot.Code = code;
            slot.Used = ++keptClock;
        }

        return code;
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

    /// <summary> A hand as it goes out without where it was put: on an adult place while adult content is off, or any place while placed hands are off. The saved one is not changed. </summary>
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
