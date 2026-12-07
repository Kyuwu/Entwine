using System;
using System.Collections.Generic;
using Entwine.Deform;

namespace Entwine.Companions;

/// <summary> One animation (ActionTimeline row) of an emote, as far as playing it goes. </summary>
internal readonly record struct EmoteAnimation(ushort Id, string Key, bool Pause);

/// <summary>
/// One row of the game's Emote sheet, as far as a companion playing it goes: its name, whether players have a
/// command for it, its emote mode, and its animations in the sheet's own order (the first is the emote itself, the
/// second what leads into a looping one, the rest are for sitting, riding and the like).
/// </summary>
internal readonly record struct EmoteEntry(uint Id, string Name, bool HasCommand, uint Mode, EmoteAnimation[] Animations);

/// <summary> What kind of pose a choice is: the ones the game goes through with "change pose". </summary>
internal enum PoseKind
{
    /// <summary> An emote, not a pose. </summary>
    None,

    /// <summary> A way of standing. </summary>
    Stand,

    /// <summary> Sitting as on a chair. </summary>
    Chair,

    /// <summary> Sitting on the ground. </summary>
    Ground,

    /// <summary> Lying down, asleep. </summary>
    Sleep,
}

/// <summary>
/// An emote or a pose a companion can play: the animation that is it, the one that leads into it if any, whether it
/// loops, and for a pose which kind it is and the animation of getting up out of it.
/// </summary>
internal readonly record struct EmoteChoice(uint Id, string Name, ushort Main, ushort Intro, bool Loops, PoseKind Pose = PoseKind.None, ushort Outro = 0)
{
    /// <summary> Sitting or lying: the companion stays where it is until it is told to stand. </summary>
    public bool Holds => Pose is PoseKind.Chair or PoseKind.Ground or PoseKind.Sleep;

    /// <summary> The plain way of standing: playing it is standing up, and stopping whatever went on. </summary>
    public bool StandsUp => Pose == PoseKind.Stand && Main == 0;
}

/// <summary> The poses of one kind, in the game's own order, under the name the picker shows them by. </summary>
internal readonly record struct PoseGroup(PoseKind Kind, string Title, IReadOnlyList<EmoteChoice> Poses);

/// <summary>
/// The emotes and poses a companion can play, by name for the picker and by animation for copying what the user's
/// own character does. Made once from the Emote sheet; knows nothing about the game itself, so the offline checks
/// run it.
/// </summary>
internal sealed class EmoteBook
{
    /// <summary> The plain way of standing has no row in the sheet: it is what a character does anyway. This stands for it. </summary>
    public const uint StandPlain = 0xFFFF_FF00;

    private readonly Dictionary<uint, EmoteChoice> byId = new();
    private readonly Dictionary<ushort, EmoteChoice> byAnimation = new();

    /// <summary> Every emote players have a command for, by name. The poses are not among them. </summary>
    public IReadOnlyList<EmoteChoice> Choices { get; }

    /// <summary> The poses, a group for each kind: standing, sitting on a chair, sitting on the ground, asleep. </summary>
    public IReadOnlyList<PoseGroup> Poses { get; }

    private EmoteBook(List<EmoteChoice> choices, List<PoseGroup> poses)
    {
        Choices = choices;
        Poses = poses;
    }

    public static EmoteBook Empty { get; } = new([], []);

    /// <summary>
    /// The kind of pose an animation is, and its number among them counted from 1, by the game's own name for it:
    /// "emote/sit" and "emote/s_pose01_loop" and so on are sitting on a chair, "emote/jmn" and "emote/j_pose.." the
    /// ground, "emote/bed_liedown_loop" and "emote/l_pose.." asleep, and "emote/pose.." ways of standing, the plain
    /// one being number 1 of each. None for anything else.
    /// </summary>
    public static PoseKind PoseOf(string? key, out int number)
    {
        number = 0;
        switch (key)
        {
            case null: return PoseKind.None;
            case "emote/sit": number = 1; return PoseKind.Chair;
            case "emote/jmn": number = 1; return PoseKind.Ground;
            case "emote/bed_liedown_loop": number = 1; return PoseKind.Sleep;
        }

        const string head = "emote/", tail = "_loop";
        if (!key.StartsWith(head, StringComparison.Ordinal) || !key.EndsWith(tail, StringComparison.Ordinal))
            return PoseKind.None;

        var middle = key.AsSpan(head.Length, key.Length - head.Length - tail.Length);
        var kind = middle.StartsWith("s_pose") ? PoseKind.Chair
            : middle.StartsWith("j_pose") ? PoseKind.Ground
            : middle.StartsWith("l_pose") ? PoseKind.Sleep
            : middle.StartsWith("pose") ? PoseKind.Stand
            : PoseKind.None;
        if (kind == PoseKind.None)
            return PoseKind.None;

        var digits = middle[(kind == PoseKind.Stand ? 4 : 6)..];
        if (digits.Length is 0 or > 3 || !int.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var index))
            return PoseKind.None;

        number = index + 1;
        return kind;
    }

    /// <summary> What the picker calls a pose: "Ground sit 2". </summary>
    public static string PoseName(PoseKind kind, int number) => $"{Title(kind)} {number}";

    /// <summary> What the picker calls a kind of pose. </summary>
    public static string Title(PoseKind kind) => kind switch
    {
        PoseKind.Stand => "Stand pose",
        PoseKind.Chair => "Sit (chair)",
        PoseKind.Ground => "Ground sit",
        PoseKind.Sleep => "Sleep (doze)",
        _ => string.Empty,
    };

    /// <summary>
    /// Sorts the sheet out. Emotes players can use themselves, with a name and an animation, are the emotes; one
    /// loops by the same signs <see cref="EmoteSorter"/> goes by: an emote mode, an animation that holds its last
    /// frame or is named as a loop, or one of the few that loop with nothing in the sheets to say so. The poses are
    /// the rows whose animation is one of the game's poses (<see cref="PoseOf"/>), whether or not players have a
    /// command for them; each gets the animation of getting up that belongs to its kind.
    /// </summary>
    public static EmoteBook Build(IEnumerable<EmoteEntry> rows)
    {
        var choices = new List<EmoteChoice>();
        var all = new List<(EmoteChoice Choice, EmoteAnimation[] Animations)>();
        var posed = new List<(PoseKind Kind, int Number, EmoteEntry Row)>();
        ushort chairEnd = 0, groundEnd = 0, bedEnd = 0;
        foreach (var row in rows)
        {
            if (row.Animations == null || row.Animations.Length == 0)
                continue;

            var main = row.Animations[0];
            if (main.Id == 0 || main.Key == null)
                continue;

            // Getting up out of a pose is no emote to pick, but each kind of pose ends with its own.
            switch (main.Key)
            {
                case "event_base/event_base_chair_end": chairEnd = main.Id; continue;
                case "event_base/event_base_ground_end": groundEnd = main.Id; continue;
                case "emote/bed_liedown_end": bedEnd = main.Id; continue;
            }

            var kind = PoseOf(main.Key, out var number);
            if (kind != PoseKind.None)
            {
                posed.Add((kind, number, row));
                continue;
            }

            if (!row.HasCommand || string.IsNullOrWhiteSpace(row.Name) || main.Key.StartsWith("facial/", StringComparison.Ordinal))
                continue;

            var loops = row.Mode != 0 || main.Pause || main.Key.EndsWith("_loop", StringComparison.Ordinal)
                        || Array.IndexOf(EmoteSorter.LoopsUnmarked, main.Key) >= 0;
            var intro = loops && row.Animations.Length > 1 ? row.Animations[1].Id : (ushort)0;
            var choice = new EmoteChoice(row.Id, row.Name.Trim(), main.Id, intro, loops);
            choices.Add(choice);
            all.Add((choice, row.Animations));
        }

        choices.Sort(static (a, b) =>
        {
            var byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return byName != 0 ? byName : a.Id.CompareTo(b.Id);
        });

        // The poses, each kind in the game's own order. Standing begins with the plain way of standing.
        posed.Sort(static (a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Number != b.Number ? a.Number.CompareTo(b.Number) : a.Row.Id.CompareTo(b.Row.Id));
        var groups = new List<PoseGroup>();
        foreach (var kind in (ReadOnlySpan<PoseKind>)[PoseKind.Stand, PoseKind.Chair, PoseKind.Ground, PoseKind.Sleep])
        {
            var poses = new List<EmoteChoice>();
            if (kind == PoseKind.Stand)
                poses.Add(new EmoteChoice(StandPlain, PoseName(kind, 1), 0, 0, false, PoseKind.Stand));

            var outro = kind switch
            {
                PoseKind.Chair => chairEnd,
                PoseKind.Ground => groundEnd,
                PoseKind.Sleep => bedEnd,
                _ => (ushort)0,
            };
            foreach (var (posedKind, number, row) in posed)
            {
                // Two rows for one pose: the first stays.
                if (posedKind != kind || poses.Exists(pose => pose.Name == PoseName(kind, number)))
                    continue;

                var choice = new EmoteChoice(row.Id, PoseName(kind, number), row.Animations[0].Id, row.Animations.Length > 1 ? row.Animations[1].Id : (ushort)0, true, kind, outro);
                poses.Add(choice);
                all.Add((choice, row.Animations));
            }

            // Without a single pose from the sheet there is no group, not even for standing.
            if (poses.Count > (kind == PoseKind.Stand ? 1 : 0))
                groups.Add(new PoseGroup(kind, Title(kind), poses));
        }

        var book = new EmoteBook(choices, groups);
        foreach (var group in groups)
        {
            foreach (var pose in group.Poses)
                book.byId.TryAdd(pose.Id, pose);
        }

        foreach (var (choice, animations) in all)
        {
            book.byId.TryAdd(choice.Id, choice);

            // The emote's own animation first, so that where two emotes share one, the one it is the heart of wins.
            book.byAnimation.TryAdd(choice.Main, choice);
        }

        foreach (var (choice, animations) in all)
        {
            foreach (var animation in animations)
            {
                if (animation.Id != 0 && animation.Key != null && !animation.Key.StartsWith("facial/", StringComparison.Ordinal))
                    book.byAnimation.TryAdd(animation.Id, choice);
            }
        }

        return book;
    }

    public bool TryGet(uint id, out EmoteChoice choice) => byId.TryGetValue(id, out choice);

    /// <summary> The emote or pose an animation belongs to: what a character plays, read from its animation slots. </summary>
    public bool ByAnimation(ushort animation, out EmoteChoice choice) => byAnimation.TryGetValue(animation, out choice);
}

/// <summary>
/// Follows what the user's own character plays, for a companion that does what the user does: says once when an
/// emote begins, and once when a looping one is over. An emote that is over by itself needs no end.
/// </summary>
internal sealed class EmoteMirror
{
    // The looping emote being copied, and the one that is over by itself that shows on top of it or alone; 0 for none.
    private uint loop;
    private uint once;

    /// <summary> What to do this frame, given the emote the user's character shows (see <see cref="EmoteSorter.Read"/>). </summary>
    /// <param name="play"> Set to the emote to start, when one began. </param>
    /// <returns> True when the companion's looping emote is to stop. </returns>
    public bool Step(EmoteBook book, EmoteSeen seen, out EmoteChoice? play)
    {
        play = null;
        if (seen.Kind == EmoteKind.None || !book.ByAnimation(seen.Timeline, out var choice))
        {
            // Nothing shows, or something no companion can play: a loop that was copied is over.
            var stop = loop != 0;
            loop = once = 0;
            return stop;
        }

        if (choice.Loops)
        {
            // The lead-in and the loop of one emote are one emote; back in the loop after a wave, nothing begins anew.
            once = 0;
            if (choice.Id == loop)
                return false;

            loop = choice.Id;
            play = choice;
            return false;
        }

        // One that is over by itself, alone or on top of a loop, which goes on underneath.
        if (choice.Id == once)
            return false;

        once = choice.Id;
        play = choice;
        return false;
    }

    public void Reset() => loop = once = 0;
}

/// <summary> What a companion that stands in the user is to do this frame. </summary>
internal readonly record struct StandInStep(bool Began, bool Ended, EmoteChoice? Play);

/// <summary>
/// "Stands in me for emotes": while the user's own character plays an emote, the companion is exactly where the user
/// is, facing the same way, and plays its own emote from the start: the same one when it does what the user does,
/// otherwise the one picked for it. This only tells when that begins and ends, and what to play; putting the
/// companion there is its owner's business. It begins anew with every emote the user starts, never for a way of
/// standing (which a character keeps for as long as it stands), and it goes on underneath a wave on top of a dance.
/// </summary>
internal sealed class StandIn
{
    private uint loop;
    private uint once;

    /// <summary> The companion is in the user's place right now. </summary>
    public bool Active { get; private set; }

    /// <param name="on"> The companion's switch. </param>
    /// <param name="mirrors"> It does what the user does; then it plays the user's own emote, which <see cref="EmoteMirror"/> starts. </param>
    /// <param name="picked"> The emote picked for it, played when it does not copy the user. </param>
    /// <param name="seen"> What the user's own character shows. </param>
    /// <param name="rebuilding">
    /// The companion's body is only being made anew this moment (a redraw: Penumbra's "Redraw All" does that to every
    /// character at once). That is no end of the user's emote: it stays in the user's place, playing on, and nothing
    /// begins or ends until the body is back.
    /// </param>
    public StandInStep Step(bool on, bool mirrors, EmoteChoice? picked, EmoteBook book, EmoteSeen seen, bool rebuilding = false)
    {
        if (rebuilding)
            return new StandInStep(false, false, null);

        // Something to stand in for: an emote of the book that is no way of standing, and something to play meanwhile.
        var theirs = seen.Kind != EmoteKind.None && book.ByAnimation(seen.Timeline, out var found) && found.Pose != PoseKind.Stand ? found : (EmoteChoice?)null;
        var mine = mirrors ? theirs : picked is { StandsUp: false } ? picked : null;
        if (!on || theirs is not { } emote || mine == null)
        {
            var ended = Active;
            Active = false;
            loop = once = 0;
            return new StandInStep(false, ended, null);
        }

        bool began;
        if (emote.Loops)
        {
            once = 0;
            began = emote.Id != loop;
            loop = emote.Id;
        }
        else
        {
            began = emote.Id != once;
            once = emote.Id;
        }

        // Its place is the user's from the first frame on; its emote starts with each of the user's. What it copies
        // is started by the copying itself, so here only a picked emote is.
        began |= !Active;
        Active = true;
        return new StandInStep(began, false, began && !mirrors ? mine : null);
    }

    public void Reset()
    {
        Active = false;
        loop = once = 0;
    }
}
