using System;
using System.Collections.Generic;
using System.Globalization;
using Entwine.Companions;
using Newtonsoft.Json.Linq;

namespace Entwine.Clothes;

/// <summary> What somebody wears in one slot, as Glamourer has it, with the advanced dyes on it ("Dyes", empty for none). </summary>
internal readonly record struct WornNow(ulong Item, byte Stain, byte Stain2, string Dyes);

/// <summary> Reads and changes what a character on this screen wears. </summary>
internal interface IWardrobe
{
    /// <summary> Glamourer is there, and new enough. </summary>
    bool Present { get; }

    /// <summary> What is worn. "small": the look itself is one of a body that takes no part in anything for adults, also before it is drawn like that. </summary>
    LookResult Read(int objectIndex, out WornNow top, out WornNow bottom, out bool small);

    LookResult Put(int objectIndex, Piece piece, ulong item, byte stain, byte stain2);

    /// <summary> Puts advanced dyes back on what was just put on. </summary>
    LookResult Dye(int objectIndex, Piece piece, in WornNow worn);
}

/// <summary> The user's own Glamourer. Never locks anything: a sync plugin reads the same look to pass it on. </summary>
internal sealed class Wardrobe : IWardrobe
{
    /// <summary> Glamourer's flags: as if changed by hand, so gear put on in the game later still shows; and equipment. </summary>
    private const ulong Once = 1, Equipment = 2;

    private const long AskEvery = 5_000;
    private long askedAt = long.MinValue / 2;
    private bool present;
    private string said = string.Empty;

    public bool Present
    {
        get
        {
            var now = Environment.TickCount64;
            if (now - askedAt < AskEvery)
                return present;

            askedAt = now;
            try
            {
                var (major, minor) = Plugin.PluginInterface.GetIpcSubscriber<(int, int)>("Glamourer.ApiVersion.V2").InvokeFunc();
                present = major > 0;
                Say(present ? $"Glamourer answers ({major}.{minor})" : "Glamourer gives no version");
            }
            catch (Exception e)
            {
                present = false;
                Say($"Glamourer does not answer: {e.GetType().Name}");
            }

            return present;
        }
    }

    public LookResult Read(int objectIndex, out WornNow top, out WornNow bottom, out bool small)
    {
        (top, bottom, small) = (default, default, false);
        try
        {
            var (code, state) = Plugin.PluginInterface.GetIpcSubscriber<int, uint, (int, JObject?)>("Glamourer.GetState").InvokeFunc(objectIndex, 0u);
            if (code != 0 || state == null)
                return code == 0 ? new LookResult(LookOutcome.Failed, "Glamourer gave no look.") : LookCodes.Glamourer(code);

            small = Small(state);
            return Read(state, out top, out bottom) ? LookResult.Fine : new LookResult(LookOutcome.Failed, "This Glamourer writes a look in another way.");
        }
        catch (Exception e)
        {
            return Failed("reading what is worn", e);
        }
    }

    /// <summary> The two slots in a look as Glamourer writes it; false when they are not in it. </summary>
    internal static bool Read(JObject state, out WornNow top, out WornNow bottom)
    {
        bottom = default;
        return Slot(state, Piece.Top, "Body", out top) && Slot(state, Piece.Bottom, "Legs", out bottom);
    }

    /// <summary> Whether a look is that of a Lalafell or a child, by the same rule as a body that is drawn. </summary>
    internal static bool Small(JObject state) => Deform.Deformer.TakesNoPart(0, Custom(state, "Race"), Custom(state, "BodyType"));

    private static byte Custom(JObject state, string name) => state["Customize"]?[name]?["Value"] is { Type: JTokenType.Integer } value && value.ToObject<long>() is >= 0 and <= byte.MaxValue and var number ? (byte)number : (byte)0;

    private static bool Slot(JObject state, Piece piece, string name, out WornNow worn)
    {
        worn = default;
        if (state["Equipment"]?[name] is not JObject slot || slot["ItemId"] is not { Type: JTokenType.Integer } id)
            return false;

        worn = new WornNow(id.ToObject<ulong>(), Stain(slot, "Stain"), Stain(slot, "Stain2"), Dyes(state, piece)?.ToString(Newtonsoft.Json.Formatting.None) ?? string.Empty);
        return true;
    }

    private static byte Stain(JObject slot, string name) => slot[name] is { Type: JTokenType.Integer } stain && stain.ToObject<long>() is >= 0 and <= byte.MaxValue and var number ? (byte)number : (byte)0;

    /// <summary> The advanced dyes on one slot: their names are numbers that begin with whose they are and which slot. </summary>
    private static JObject? Dyes(JObject state, Piece piece)
    {
        if (state["Materials"] is not JObject all)
            return null;

        JObject? some = null;
        foreach (var (key, value) in all)
        {
            if (value != null && ulong.TryParse(key, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var number) && (number >> 24) == 1 && ((number >> 16) & 0xFF) == Garments.Drawn(piece))
                (some ??= new JObject())[key] = value.DeepClone();
        }

        return some;
    }

    public LookResult Put(int objectIndex, Piece piece, ulong item, byte stain, byte stain2)
    {
        try
        {
            // A list and never an array: Dalamud hands an array of bytes over as text, and then the call does not arrive.
            var code = Plugin.PluginInterface.GetIpcSubscriber<int, byte, ulong, IReadOnlyList<byte>, uint, ulong, int>("Glamourer.SetItem.V3")
                .InvokeFunc(objectIndex, Garments.Slot(piece), item, new List<byte> { stain, stain2 }, 0u, Once);
            return LookCodes.Glamourer(code);
        }
        catch (Exception e)
        {
            return Failed("putting something on", e);
        }
    }

    public LookResult Dye(int objectIndex, Piece piece, in WornNow worn)
    {
        try
        {
            var (code, state) = Plugin.PluginInterface.GetIpcSubscriber<int, uint, (int, JObject?)>("Glamourer.GetState").InvokeFunc(objectIndex, 0u);
            if (code != 0 || state == null)
                return LookCodes.Glamourer(code == 0 ? 7 : code);

            Only(state, piece, worn);
            return LookCodes.Glamourer(Plugin.PluginInterface.GetIpcSubscriber<object, int, uint, ulong, int>("Glamourer.ApplyState").InvokeFunc(state, objectIndex, 0u, Once | Equipment));
        }
        catch (Exception e)
        {
            return Failed("putting advanced dyes back", e);
        }
    }

    /// <summary> Makes a whole look say only what one slot has, and leave everything else as it is: a look with parts missing makes Glamourer warn its user. </summary>
    internal static void Only(JObject state, Piece piece, in WornNow worn)
    {
        Quiet(state);
        if (state["Equipment"]?[piece == Piece.Top ? "Body" : "Legs"] is JObject slot)
            (slot["ItemId"], slot["Stain"], slot["Stain2"], slot["Apply"], slot["ApplyStain"]) = (worn.Item, worn.Stain, worn.Stain2, true, true);
        state["Materials"] = worn.Dyes.Length > 0 ? JObject.Parse(worn.Dyes) : new JObject();

        static void Quiet(JToken token)
        {
            if (token is not JObject of)
                return;

            foreach (var (name, value) in of)
            {
                if (value is JValue { Type: JTokenType.Boolean } says && name.StartsWith("Apply", StringComparison.Ordinal))
                    says.Value = false;
                else if (value != null)
                    Quiet(value);
            }
        }
    }

    /// <summary> A call that did not work: only one nobody answers means that Glamourer is not there. </summary>
    private LookResult Failed(string what, Exception e)
    {
        Say($"{what} did not work: {e.GetType().Name}: {e.Message}");
        return e is Dalamud.Plugin.Ipc.Exceptions.IpcNotReadyError ? LookResult.NoPlugin : new LookResult(LookOutcome.Failed, "Entwine and this Glamourer don't get on: the log says why.");
    }

    private void Say(string line)
    {
        if (said == line)
            return;

        said = line;
        FileLog.Write($"clothes: {line}");
    }
}
