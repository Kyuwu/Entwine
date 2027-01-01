using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using Entwine.Deform;

namespace Entwine.Sound;

/// <summary> A voice with how much of it is heard, how wild it gets and what it goes by. Whoever has it has these numbers in their setup (<see cref="VoiceProfiles.Pick"/>). </summary>
public sealed class VoiceProfile
{
    public const float Usual = 0.5f;

    /// <summary> Of a ready-made one the id of its voice (<see cref="Voices"/>); of the user's own <see cref="VoiceProfiles.Mine"/> and eight signs. </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary> What the user calls theirs; a ready-made one is called as its voice is. </summary>
    public string Name { get; set; } = string.Empty;

    public string Voice { get; set; } = string.Empty;

    /// <summary> How often a moan comes, and how loud and wild they are: 0 to 1. </summary>
    public float Much { get; set; } = Usual;
    public float Intense { get; set; } = Usual;

    /// <summary> It keeps one mood of its own, whatever the pace. Off: it goes by the thrusts. </summary>
    public bool ByVibe { get; set; }

    internal bool IsMine => Id.StartsWith(VoiceProfiles.Mine, StringComparison.Ordinal);

    /// <summary> Its sliders are as they come. </summary>
    internal bool AsItComes => !ByVibe && MathF.Abs(Much - Usual) <= 0.004f && MathF.Abs(Intense - Usual) <= 0.004f;

    internal VoiceProfile Copy() => (VoiceProfile)MemberwiseClone();
}

/// <summary> The voice profiles there are: one ready-made for each voice, and those the user made of them. Of the ready-made ones only those that were changed are saved.
/// Call what changes a setup with the scene's lock held. </summary>
internal static class VoiceProfiles
{
    public const string Mine = "mine:";

    /// <summary> What the two that are no voice are called, and one of a pack that was taken away. </summary>
    public const string ByItselfName = "By itself", SilentName = "Silent", GoneName = "A pack that is not here";

    private static readonly ConcurrentDictionary<string, VoiceProfile> Ready = new(StringComparer.Ordinal);

    private static VoiceProfile? Saved(Configuration config, string id) => config.VoiceProfiles?.Find(one => one.Id == id);

    /// <summary> The profile of this id: the saved one, else the ready-made one as it comes. Change it by <see cref="Change"/> only. </summary>
    public static VoiceProfile Of(Configuration config, string id)
        => Saved(config, id) ?? Ready.GetOrAdd(id.StartsWith(Mine, StringComparison.Ordinal) ? Voices.ByItself : id, static voice => new VoiceProfile { Id = voice, Voice = voice });

    /// <summary> The one a character has: one of the user's own, or the ready-made one of its voice. </summary>
    public static VoiceProfile Picked(Configuration config, CharacterSetup? setup)
        => setup == null ? Of(config, Voices.ByItself)
            : setup.VoiceProfile.StartsWith(Mine, StringComparison.Ordinal) && Saved(config, setup.VoiceProfile) is { } mine && mine.Voice == setup.Voice ? mine : Of(config, setup.Voice);

    public static string NameOf(VoiceProfile profile)
        => profile.IsMine ? profile.Name.Length > 0 ? profile.Name : "Unnamed"
            : profile.Id == Voices.ByItself ? ByItselfName : profile.Id == Voices.None ? SilentName : Voices.Find(profile.Id)?.Name ?? GoneName;

    /// <summary> Every one in the order of the list, Silent last. "picked" is there also when the pack it is of is not. </summary>
    public static void Fill(Configuration config, List<VoiceProfile> into, VoiceProfile picked)
    {
        into.Clear();
        into.Add(Of(config, Voices.ByItself));
        foreach (var one in config.VoiceProfiles ?? [])
        {
            if (one.IsMine)
                into.Add(one);
        }

        foreach (var voice in Voices.All)
            into.Add(Of(config, voice.Id));
        foreach (var voice in Voices.Own)
            into.Add(Of(config, voice.Id));
        if (!into.Contains(picked) && picked.Id != Voices.None)
            into.Add(picked);
        into.Add(Of(config, Voices.None));
    }

    private static void Write(CharacterSetup setup, VoiceProfile profile)
        => (setup.Voice, setup.VoiceMuch, setup.VoiceIntense, setup.VoiceByVibe, setup.VoiceProfile) = (profile.Voice, profile.Much, profile.Intense, profile.ByVibe, profile.Id);

    /// <summary> This character has this one from now on. </summary>
    public static void Pick(Configuration config, CharacterSetup setup, string id) => Write(setup, Of(config, id));

    /// <summary> A setup that came as a code brings a voice with its numbers: the profile here that is like it, else a new one of the user's own. Says the id of one it made. </summary>
    public static string? Take(Configuration config, CharacterSetup setup)
    {
        var ways = setup.VoiceWays;
        bool Like(VoiceProfile one) => one.Voice == setup.Voice && one.ByVibe == ways.ByVibe && MathF.Abs(one.Much - ways.Much) < 0.005f && MathF.Abs(one.Intense - ways.Intense) < 0.005f;
        var ready = Of(config, setup.Voice);
        var found = Like(ready) || setup.Voice == Voices.None ? ready : config.VoiceProfiles?.Find(one => one.IsMine && Like(one));

        // Numbers as they come belong to no profile of the sender's: it is the ready-made one, however it is set here.
        if (found == null && ways == VoiceWays.Usual)
            found = ready;
        if (found != null)
        {
            Write(setup, found);
            return null;
        }

        var made = New(config, ready);
        (made.ByVibe, made.Much, made.Intense) = (ways.ByVibe, ways.Much, ways.Intense);
        Write(setup, made);
        return made.Id;
    }

    /// <summary> Changes one, for everybody who has it. A ready-made one that is as it comes again is not saved any more. </summary>
    public static void Change(Configuration config, string id, Action<VoiceProfile> change)
    {
        var profile = Saved(config, id);
        if (profile == null)
        {
            if (id.StartsWith(Mine, StringComparison.Ordinal))
                return;
            (config.VoiceProfiles ??= []).Add(profile = new VoiceProfile { Id = id, Voice = id });
        }

        var whose = Having(config, profile);
        change(profile);
        if (profile is { IsMine: false, AsItComes: true })
            config.VoiceProfiles!.Remove(profile);
        whose.ForEach(setup => Write(setup, profile));
    }

    /// <summary> One of the user's own out of another one, with its numbers. </summary>
    public static VoiceProfile New(Configuration config, VoiceProfile from)
    {
        var made = from.Copy();
        do
            made.Id = Mine + ((uint)Random.Shared.NextInt64(0, 1L << 32)).ToString("x8", CultureInfo.InvariantCulture);
        while (Saved(config, made.Id) != null);

        (made.Name, made.Voice) = (Free(config, from), from.Voice == Voices.None ? Voices.ByItself : from.Voice);
        (config.VoiceProfiles ??= []).Add(made);
        return made;
    }

    /// <summary> A name nothing has yet: "Warm 2" out of "Warm", and "Warm 3" out of that one. </summary>
    private static string Free(Configuration config, VoiceProfile from)
    {
        var name = from.Id is Voices.ByItself or Voices.None || !from.IsMine && Voices.Find(from.Id) == null ? "Mine" : NameOf(from);
        var cut = name.LastIndexOf(' ');
        if (cut > 0 && int.TryParse(name.AsSpan(cut + 1), NumberStyles.None, CultureInfo.InvariantCulture, out _))
            name = name[..cut];
        if (name.Length > VoiceShelf.LongestName - 4)
            name = name[..(VoiceShelf.LongestName - 4)].TrimEnd();

        bool Taken(string tried) => Array.Exists(Voices.All, voice => voice.Name == tried) || Array.Exists(Voices.Own, voice => voice.Name == tried) || config.VoiceProfiles?.Exists(one => one.Name == tried) == true;
        if (!Taken(name))
            return name;

        var number = 2;
        while (Taken($"{name} {number}"))
            number++;
        return $"{name} {number}";
    }

    /// <summary> Takes one of the user's own away: whoever had it has one by itself again. </summary>
    public static void Delete(Configuration config, string id)
    {
        if (Saved(config, id) is not { IsMine: true } profile)
            return;

        var whose = Having(config, profile);
        config.VoiceProfiles!.Remove(profile);
        whose.ForEach(setup => Pick(config, setup, Voices.ByItself));
    }

    /// <summary> A voice pack was taken away: whoever had its ready-made one has one by itself again. The user's own ones made of it stay, for when it comes back. </summary>
    public static void PackGone(Configuration config, string voice)
    {
        var whose = Having(config, Of(config, voice));
        config.VoiceProfiles?.RemoveAll(one => one.Id == voice);
        whose.ForEach(setup => Pick(config, setup, Voices.ByItself));
    }

    private static List<CharacterSetup> Having(Configuration config, VoiceProfile profile)
        => (config.Setups ?? []).FindAll(setup => Picked(config, setup).Id == profile.Id);

    /// <summary> Something of this is not as it comes: one of these characters has another one than by itself, or that one was changed. </summary>
    public static bool Changed(Configuration config, List<CharacterSetup> who)
        => !Of(config, Voices.ByItself).AsItComes || who.Exists(setup => Picked(config, setup).Id.Length > 0);

    /// <summary> Everybody of these back to by itself, and the sliders of that one and of the ready-made "id" back to how they come; the user's own stay as they made them. What
    /// it gives back puts it as it was. </summary>
    public static Action ToUsual(Configuration config, List<CharacterSetup> who, string id)
    {
        var (had, saved) = (who.ConvertAll(setup => (Setup: setup, Id: Picked(config, setup).Id)), (config.VoiceProfiles ?? []).ConvertAll(one => one.Copy()));
        foreach (var one in new[] { id, Voices.ByItself })
        {
            if (one.StartsWith(Mine, StringComparison.Ordinal))
                continue;
            Change(config, one, static profile => (profile.Much, profile.Intense, profile.ByVibe) = (VoiceProfile.Usual, VoiceProfile.Usual, false));
        }

        who.ForEach(setup => Pick(config, setup, Voices.ByItself));
        return () =>
        {
            // One made in the meantime stays.
            saved.AddRange((config.VoiceProfiles ?? []).FindAll(one => one.IsMine && !saved.Exists(was => was.Id == one.Id)));
            config.VoiceProfiles = saved;
            had.ForEach(one => Pick(config, one.Setup, one.Id));
            Tend(config);
        };
    }

    /// <summary> As the settings are read: nothing odd among them, and everybody has the numbers of the one they have. </summary>
    public static void Tend(Configuration config)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        (config.VoiceProfiles ??= []).RemoveAll(one => one == null || one.Id == null || !seen.Add(one.Id) || one.Id == Voices.None || !one.IsMine && !Voices.Known(one.Id));
        foreach (var one in config.VoiceProfiles)
        {
            one.Voice = one.IsMine ? Voices.Known(one.Voice) ? one.Voice : Voices.ByItself : one.Id;
            one.Name = one.IsMine ? VoiceShelf.Clean(one.Name) : string.Empty;
            (one.Much, one.Intense) = (Share(one.Much), Share(one.Intense));
        }

        config.VoiceProfiles.RemoveAll(static one => one is { IsMine: false, AsItComes: true });
        foreach (var setup in config.Setups ?? [])
            Write(setup, Picked(config, setup));
    }

    private static float Share(float value) => float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : VoiceProfile.Usual;
}
