using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Entwine.Deform;

namespace Entwine.Sound;

/// <summary> A voice for moans: its name in the settings, whether it is a woman's, and a few words on how it sounds. One the user brought along says neither: nobody has it but by a pick. </summary>
internal sealed record VoiceKind(string Id, string Name, bool Woman, string Words = "");

/// <summary> Where in a round a moan is: which of a voice's recordings it is drawn from. </summary>
internal enum VoiceStage
{
    Soft,
    Full,
    High,
    Peak,
    Mouth,
    After,
}

/// <summary> The voices for moans, and which one a character has: the one its player picked, or one that stays its own. </summary>
internal static class Voices
{
    /// <summary> What a setup says where nothing is picked, and for a character that makes no sound. </summary>
    public const string ByItself = "", None = "none";

    public static readonly VoiceKind[] All =
    [
        new("bright", "Bright", true, "clear, a bit high"), new("bold", "Bold", true, "deep"), new("husky", "Husky", true, "low"), new("warm", "Warm", true, "full, rises with the round"),
        new("rough", "Rough", false, "deep"), new("gentle", "Gentle", false, "softer"),
    ];

    /// <summary> The same by sex. They have to stand below All, which they are made of. </summary>
    private static readonly VoiceKind[] Women = Array.FindAll(All, static voice => voice.Woman), Men = Array.FindAll(All, static voice => !voice.Woman);

    /// <summary> What every category of these voices begins with, before the voice and the stage. </summary>
    public const string Prefix = "voice.";

    /// <summary> Every category Entwine's own voices have. </summary>
    public static IEnumerable<string> Pools => All.SelectMany(voice => Enum.GetValues<VoiceStage>().Select(stage => Pool(voice, stage)));

    /// <summary> What the id of a voice the user brought along begins with; after it come eight signs made of its recordings (VoicePack.IdOf), the same on every computer. </summary>
    public const string OwnPrefix = "own:";

    /// <summary> The voices the user brought along (<see cref="VoiceShelf"/>), swapped whole. </summary>
    public static VoiceKind[] Own
    {
        get => Volatile.Read(ref own);
        set => Volatile.Write(ref own, value);
    }

    private static VoiceKind[] own = [];

    /// <summary> True for the id of a voice somebody brought along, whether it is on this computer or not. </summary>
    public static bool IsOwn(string? id)
        => id is { Length: 12 } && id.StartsWith(OwnPrefix, StringComparison.Ordinal) && id.AsSpan(OwnPrefix.Length).IndexOfAnyExcept("0123456789abcdef") < 0;

    /// <summary> The voice with this id where it is here, else null. Asked every frame of a round, so it makes nothing. </summary>
    public static VoiceKind? Find(string? id)
    {
        foreach (var voice in All)
        {
            if (voice.Id == id)
                return voice;
        }

        foreach (var voice in Own)
        {
            if (voice.Id == id)
                return voice;
        }

        return null;
    }

    /// <summary> True for what a setup may say: also a voice of somebody's own that is not here, as a pair's. </summary>
    public static bool Known(string? id) => id is ByItself or None || IsOwn(id) || Array.Exists(All, voice => voice.Id == id);

    /// <summary> The voice of a character: the one picked where it is here, none where silence is picked, else one of its sex that is always the same for the same name. "not":
    /// the voice of whoever it is with. </summary>
    public static VoiceKind? Of(string? picked, bool woman, string name, VoiceKind? not = null)
    {
        if (picked == None)
            return null;
        if (Find(picked) is { } mine)
            return mine;

        var fit = woman ? Women : Men;
        var sum = 2166136261u;
        foreach (var letter in name)
            sum = (sum ^ letter) * 16777619u;
        var at = (int)((sum ^ sum >> 15) % (uint)fit.Length);
        return fit[at] == not ? fit[(at + 1) % fit.Length] : fit[at];
    }

    /// <summary> Which category a voice's moan of this stage is drawn from. </summary>
    public static string Pool(VoiceKind voice, VoiceStage stage)
        => Prefix + voice.Id + stage switch
        {
            VoiceStage.Soft => ".soft", VoiceStage.Full => ".full", VoiceStage.High => ".high", VoiceStage.Peak => ".peak", VoiceStage.Mouth => ".mouth", _ => ".after",
        };

    /// <summary> Whose category this is, by its name; empty for one that is no voice's. </summary>
    public static string IdOf(string pool)
    {
        if (!pool.StartsWith(Prefix, StringComparison.Ordinal))
            return string.Empty;
        var end = pool.IndexOf('.', Prefix.Length);
        return end < 0 ? pool[Prefix.Length..] : pool[Prefix.Length..end];
    }
}

/// <summary> What goes on in a round in this step, for whoever may moan in it. </summary>
internal readonly record struct RoundNow(IntimateTimes Times, bool Pulse, bool WentIn)
{
    /// <summary> Something is in the one who takes; it is kept out on purpose, as with Outside or a pull-out; and their body shows a climax of its own. </summary>
    public bool Filled { get; init; }
    public bool KeptOut { get; init; }
    public bool Comes { get; init; }

    /// <summary> There is nobody else in it; and then whether their hand or a friend is at it. </summary>
    public bool Alone { get; init; }
    public bool Busy { get; init; }

    /// <summary> Alone with fingers: nothing lands that could be heard as a thrust, and it is felt all the same. </summary>
    public bool Fingers { get; init; }

    /// <summary> A thrust is to be heard from this step on (SoundDirector.Lands); null where nothing tells it. </summary>
    public bool? Lands { get; init; }
}

/// <summary> The two voices of a round, and when each has a reason to be heard: the one who takes while something is in them and moves, the one who gives as the climax begins.
/// One at a time: two who moan all along are two voices that go back and forth. </summary>
internal sealed class RoundMoans
{
    /// <summary> It may be out for this long, in seconds, and it still goes on: many animations slip out with every stroke. </summary>
    public const float Patience = 0.6f;

    private float outFor = 10f;

    public MoanBeat Takes { get; } = new();
    public MoanBeat Gives { get; } = new() { Shy = true };

    /// <summary> There is a reason for the one who takes to moan. </summary>
    public bool Feels { get; private set; }

    public RoundMoans()
    {
    }

    /// <summary> For the checks: the same each time. </summary>
    public RoundMoans(uint seed) => (Takes, Gives) = (new MoanBeat(seed), new MoanBeat(seed + 4) { Shy = true });

    public void Reset()
    {
        Takes.Reset();
        Gives.Reset();
        (outFor, Feels) = (10f, false);
    }

    /// <summary> Once a step, before the two are asked. True as the reason for what is being said is gone: it is to fade. </summary>
    public bool Begin(in RoundNow now, float dt)
    {
        outFor = now.Filled ? 0f : outFor + MathF.Max(dt, 0f);
        Feels = now.Alone || now.Filled || (outFor <= Patience && !now.KeptOut);
        var (coming, over) = (now.Times.Phase == IntimatePhase.Climax, now.Times.Phase == IntimatePhase.After);

        // By its vibe somebody speaks without a stroke too, but never with nothing going on; the one who gives always needs one.
        (Takes.Stirs, Gives.Stirs, Takes.Plays) = (now.Alone ? now.Busy || now.Filled : Feels, false, now.Alone && now.Fingers);

        // With nothing in them they still come, and are heard as it begins; the one who gives carries the rest of it. Only one of the two sighs after it.
        Takes.Shy = !Feels && !over && Takes.Own;
        Gives.Shy = over ? Takes.Came : Feels;
        if (Feels || coming || over || !Takes.Speaks)
            return false;

        Takes.Stop();
        return true;
    }

    /// <summary> A gag comes from the same mouth as a moan: with one among these, nothing is said for as long as it lasts. </summary>
    public static void HoldForGag(List<SoundLayer> layers, MoanBeat voice)
    {
        if (layers.Exists(static layer => layer.Pool == SoundRecipes.MouthGag))
            voice.Hold(0.7f);
    }

    /// <summary> How loud a moan of the one who takes is to be now, or 0; and of the one who gives. </summary>
    public float StepTakes(float hard, in RoundNow now, float dt)
        => Takes.Step(hard, now.Pulse && (Feels || now.Comes || !Takes.Own), dt, now.Times, now.WentIn, Gives.Speaks, Feels, now.Lands);

    public float StepGives(float hard, in RoundNow now, float dt) => Gives.Step(hard, now.Pulse, dt, now.Times, waits: Takes.Speaks, told: now.Lands);
}
