using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Entwine.Deform;

namespace Entwine;

/// <summary> Turns one character's setup into a line of text and back. </summary>
internal static class ShareCode
{
    private const string Prefix = "ENT1:";

    /// <summary> What codes started with while the plugin still went by its working name. </summary>
    private const string OldPrefix = "DVT1:";
    private const int MaxCodeLength = 40_000;
    private const int MaxJsonBytes = 200_000;

    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };

    /// <summary> What every code says to plugins from before slapping was taken out, as the hardest slap others may give. </summary>
    public const float OldSlapMost = 0.25f;

    public static string Encode(CharacterSetup setup)
    {
        var node = JsonSerializer.SerializeToNode(setup, Options)!;

        if (setup is { Climax: true, ClimaxFace: true, ClimaxStrength: 1f })
        {
            var fields = node.AsObject();
            fields.Remove(nameof(CharacterSetup.Climax));
            fields.Remove(nameof(CharacterSetup.ClimaxFace));
            fields.Remove(nameof(CharacterSetup.ClimaxStrength));
        }

        if (setup.FeetToo)
            node.AsObject().Remove(nameof(CharacterSetup.FeetToo));
        if (setup.LeanOver)
            node.AsObject().Remove(nameof(CharacterSetup.LeanOver));
        if (setup.Bend == BendPose.Neutral)
            node.AsObject().Remove(nameof(CharacterSetup.Bend));
        if (setup.KissEyes)
            node.AsObject().Remove(nameof(CharacterSetup.KissEyes));
        if (!setup.HugBehind)
            node.AsObject().Remove(nameof(CharacterSetup.HugBehind));
        if (!setup.HugSide)
            node.AsObject().Remove(nameof(CharacterSetup.HugSide));

        // A hand on the middle of its place, as every placed hand was before, says nothing of where on it.
        if (node[nameof(CharacterSetup.Hands)] is JsonArray hands)
        {
            foreach (var hand in hands)
            {
                foreach (var name in (ReadOnlySpan<string>)[nameof(HandSetup.PinAcross), nameof(HandSetup.PinAlong)])
                {
                    if (hand is JsonObject fields && fields[name] is JsonValue value && value.TryGetValue<float>(out var on) && on == 0f)
                        fields.Remove(name);
                }
            }
        }

        if (node[nameof(CharacterSetup.Plugs)] is JsonArray plugs)
        {
            foreach (var plug in plugs)
            {
                if (plug is JsonObject fields && fields[nameof(PlugSetup.FreeBend)] is JsonValue value && value.TryGetValue<bool>(out var bends) && bends)
                    fields.Remove(nameof(PlugSetup.FreeBend));
            }
        }

        if (setup.Jiggles)
            node.AsObject().Remove(nameof(CharacterSetup.Jiggles));
        if (setup.Faces)
            node.AsObject().Remove(nameof(CharacterSetup.Faces));
        if (setup.MouthFace)
            node.AsObject().Remove(nameof(CharacterSetup.MouthFace));
        // A role not chosen yet is left out: an older Entwine has no roles and reads the same either way.
        if (setup.Role == PlayRole.Unset)
            node.AsObject().Remove(nameof(CharacterSetup.Role));
        if (setup.Voice.Length == 0)
            node.AsObject().Remove(nameof(CharacterSetup.Voice));
        if (setup.VoiceWays == Sound.VoiceWays.Usual)
        {
            foreach (var name in new[] { nameof(CharacterSetup.VoiceMuch), nameof(CharacterSetup.VoiceIntense), nameof(CharacterSetup.VoiceByVibe) })
                node.AsObject().Remove(name);
        }
        if (setup.Cum == null)
            node.AsObject().Remove(nameof(CharacterSetup.Cum));
        if (!setup.MouthLean)
            node.AsObject().Remove(nameof(CharacterSetup.MouthLean));
        if (setup.CumUpTo == CharacterSetup.CumAnywhere)
            node.AsObject().Remove(nameof(CharacterSetup.CumUpTo));
        if (setup.Loose == 0)
            node.AsObject().Remove(nameof(CharacterSetup.Loose));

        node["SlapMost"] = OldSlapMost;
        var json = JsonSerializer.SerializeToUtf8Bytes(node, Options);
        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
            deflate.Write(json, 0, json.Length);

        return Prefix + Convert.ToBase64String(packed.ToArray());
    }

    /// <summary> The code that travels to other players through a sync plugin: only the parts that are switched on, and without the character's name. </summary>
    public static string EncodeForPairs(CharacterSetup setup, bool adult = true, bool intimate = true, CumShare? cum = null, bool noPart = false)
        => EncodeKept(Trimmed(setup, adult, intimate, cum, noPart));

    /// <summary> A setup as it goes to other players. "cum" is the player's look, null while it is off; it only goes with adult content and intimate mode on.
    /// "noPart": a body that takes no part in anything for adults. What it never does goes out as off, for an Entwine from before 1.8. </summary>
    internal static CharacterSetup Trimmed(CharacterSetup setup, bool adult, bool intimate = true, CumShare? cum = null, bool noPart = false)
    {
        var climax = adult && intimate;
        return new CharacterSetup
        {
            Name = string.Empty,
            Plugs = adult ? (setup.Plugs ?? []).FindAll(p => p is { Enabled: true }) : [],
            Sockets = adult ? (setup.Sockets ?? []).FindAll(s => s is { Enabled: true }).ConvertAll(s => setup.Jiggles ? s : WithoutImpacts(s)) : [],
            Hands = (setup.Hands ?? []).FindAll(h => h is { Enabled: true }).ConvertAll(h => adult || !h.PinAdult ? h : WithoutPin(h)),
            Spots = OfferedSpots(setup, adult),
            Adult = adult,
            // What the player does goes only with adult content on; an older Entwine skips it.
            Role = adult ? setup.Role : PlayRole.Unset,
            // With every hand switched off nothing of touch happens: the hands that are off do not go along, so it is said here.
            Hugs = setup.Hugs && !LinkEngine.TouchOff(setup),
            Kiss = setup.Kiss && !noPart && !LinkEngine.TouchOff(setup),
            HugBehind = setup.HugBehind && !LinkEngine.TouchOff(setup),
            HugSide = setup.HugSide && !LinkEngine.TouchOff(setup),
            KissEyes = setup.KissEyes,
            Holding = setup.Holding,
            HugArms = setup.HugArms,
            Give = setup.Give,
            // What is done to this character is seen by its other pairs nearby too: Entwine always shares it.
            Watched = true,
            FeetToo = setup.FeetToo,
            LeanOver = setup.LeanOver,

            // How the body bends for things goes as teasing only with adult content on.
            Bend = adult && setup.Bend == BendPose.Teasing ? BendPose.Teasing : BendPose.Neutral,

            // The cards' own switches go as what they come to, so an older Entwine sees the same. The Jiggle card itself goes too: the body whose plug it is takes a small
            // jiggle of its own with every stroke that lands, and its own card switches that off.
            Jiggles = setup.Jiggles,
            Sway = setup.Jiggles && setup.Sway && !noPart,
            SwayChest = setup.SwayChest,
            SwayButt = setup.SwayButt,
            SwayThighs = setup.SwayThighs,
            SwayBelly = setup.SwayBelly,
            SwayFeel = setup.SwayFeel,

            Reacts = setup.Reacts,
            ReactStrength = setup.ReactStrength,

            Expression = adult && setup.Faces ? setup.Expression : string.Empty,
            ExpressionStrength = setup.ExpressionStrength,
            Voice = adult ? setup.Voice : string.Empty,
            VoiceMuch = adult ? setup.VoiceWays.Much : 0.5f, VoiceIntense = adult ? setup.VoiceWays.Intense : 0.5f, VoiceByVibe = adult && setup.VoiceByVibe,
            HeldFace = setup.Faces && (adult || Expressions.Find(setup.HeldFace) is not { Adult: true }) ? setup.HeldFace : string.Empty,
            HeldFaceStrength = setup.HeldFaceStrength,
            AnimSpeed = setup.AnimSpeed,
            Excited = adult && setup.Excited,
            ExcitedStrength = setup.ExcitedStrength,

            MouthFace = !adult || (climax && setup.Faces && setup.MouthFace),
            MouthLean = adult && climax && setup.MouthLean,

            Climax = !climax || setup.Climax,
            ClimaxFace = !climax || (setup.Faces && setup.ClimaxFace),
            ClimaxStrength = climax ? setup.ClimaxStrength : 1f,
            Cum = climax && cum != null ? Copy(cum) : null,
        };
    }

    /// <summary> What of a setup is for somebody the user does not know: nothing for adults, no kiss, nobody from behind, and only the places the step Friendly allows. </summary>
    internal static CharacterSetup ForStrangers(CharacterSetup setup)
    {
        var cut = Trimmed(setup, adult: false, intimate: false);
        cut.Name = setup.Name;
        cut.Kiss = cut.HugBehind = false;

        // A place or a hand that calls itself one of these may name any bone and lie anywhere: theirs are the ready-made ones, of which only what is allowed there is taken over.
        var spots = new List<SpotSetup>();
        foreach (var spot in cut.Spots ?? [])
        {
            if (!Deform.ClosenessRules.ForStrangers(spot.Template) || Deform.PartTemplates.NewSpots(spot.Template).Find(ready => ready.Name == spot.Name) is not { } made || spots.Exists(had => had.Name == made.Name))
                continue;

            (made.Enabled, made.Grab, made.Pet, made.Offset) = (spot.Enabled, spot.Grab, spot.Pet, Near(spot.Offset));
            spots.Add(made);
        }

        cut.Spots = spots;
        var hands = new List<HandSetup>();
        foreach (var hand in cut.Hands ?? [])
        {
            var ready = hand.Template == Deform.PartTemplates.RightHand ? HandSetup.Right() : hand.Template == Deform.PartTemplates.LeftHand ? HandSetup.Left() : null;
            if (ready == null || hands.Exists(had => had.Template == hand.Template))
                continue;

            var made = hand.Copy();
            (made.Name, made.Upper, made.Lower, made.End, made.Grip, made.Offset) = (ready.Name, ready.Upper, ready.Lower, ready.End, ready.Grip, Near(hand.Offset));
            hands.Add(made);
        }

        cut.Hands = hands;
        return cut;

        // Moved a little by hand, to fit a body; not so far that it is another place.
        static Vector3 Near(Vector3 offset) => Vector3.Clamp(offset, new Vector3(-0.05f), new Vector3(0.05f));
    }

    /// <summary> What of a setup is left for somebody who may only come this close. Theirs is cut the same way as it arrives, so it holds whatever their Entwine does. </summary>
    internal static CharacterSetup CutFor(CharacterSetup setup, Pairing.PairClose close)
    {
        if (close >= Pairing.PairClose.All)
            return setup;

        if (close == Pairing.PairClose.Everyday)
        {
            var everyday = Trimmed(setup, adult: false, intimate: false);
            everyday.Name = setup.Name;
            return everyday;
        }

        var cut = ForStrangers(setup);
        cut.FeetToo = false;
        if (close == Pairing.PairClose.HandsOff)
        {
            (cut.Spots, cut.Hands) = ([], []);
            cut.Hugs = cut.HugSide = cut.Holding = false;
        }

        return cut;
    }

    /// <summary> The code for somebody who may only come this close, or whose cum may only go this far. "loose": what they may do to the player's clothes. </summary>
    public static string EncodeFor(CharacterSetup setup, Pairing.PairClose close, Pairing.PairCum cum, bool adult = true, bool intimate = true, CumShare? look = null, bool noPart = false,
        Clothes.Loose loose = Clothes.Loose.None)
    {
        var sent = Trimmed(setup, adult, intimate, look, noPart);
        if (close < Pairing.PairClose.All)
            sent = CutFor(sent, close);
        else if (adult)
            (sent.CumUpTo, sent.Loose) = ((int)cum, noPart ? 0 : (int)loose);
        return EncodeKept(sent);
    }

    /// <summary> The code of a setup for somebody the user does not know (<see cref="ForStrangers"/>). </summary>
    public static string EncodeForStrangers(CharacterSetup setup) => EncodeKept(ForStrangers(setup));

    private static CumShare Copy(CumShare cum)
    {
        var copy = new CumShare { Colour = cum.Colour, Amount = cum.Amount, Thickness = cum.Thickness, SeeThrough = cum.SeeThrough, Stays = cum.Stays, From = cum.From, Squirt = cum.Squirt?.Copy(), NoShots = cum.NoShots };
        copy.Sanitize();
        return copy;
    }

    /// <summary> As many as go out at once: the usual one, the cut ones and those with less cum (<see cref="EncodeFor"/>), with room for a slider being dragged. </summary>
    private const int KeptCodes = 12;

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

    /// <summary> How many times a code was packed anew rather than found among the kept ones. </summary>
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

    /// <summary> The places that go out: every one where anything at all may be done. </summary>
    private static List<SpotSetup> OfferedSpots(CharacterSetup setup, bool adult)
    {
        var offered = (setup.Spots ?? []).FindAll(s => s != null && s.IsOffered() && (adult || !Deform.PartTemplates.IsAdult(s.Template)));
        var ordered = offered.FindAll(s => s.Enabled);
        ordered.AddRange(offered.FindAll(s => !s.Enabled));
        return ordered;
    }

    /// <summary> A socket as it goes out while the Jiggle card is off: said on the socket itself, as an older Entwine knows no such switch. </summary>
    private static SocketSetup WithoutImpacts(SocketSetup socket)
    {
        var copy = JsonSerializer.Deserialize<SocketSetup>(JsonSerializer.Serialize(socket, Options), Options)!;
        copy.Impacts = false;
        return copy;
    }

    /// <summary> A hand as it goes out without where it was put: on an adult place while adult content is off. </summary>
    private static HandSetup WithoutPin(HandSetup hand)
    {
        var copy = hand.Copy();
        copy.PinTo = copy.PinSpot = string.Empty;
        copy.PinAdult = false;
        copy.PinAcross = copy.PinAlong = 0f;
        return copy;
    }

    /// <summary> Reads a pasted code. </summary>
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
