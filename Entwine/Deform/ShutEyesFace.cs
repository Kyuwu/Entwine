using System;
using System.Collections.Generic;

namespace Entwine.Deform;

/// <summary> The game as <see cref="ShutEyesFace"/> needs it. Interop.FaceSlot is the game's own, used only on its main thread in its update. </summary>
internal interface IFaceGame
{
    /// <summary> The body that stands for a scene character right now (in GPose its copy there), or <see cref="FaceAt.Nowhere"/>. </summary>
    FaceAt Where(Member who, bool inGPose);

    /// <summary> The same body again, or 0 once the game no longer has it. </summary>
    nint Find(in FaceAt at);

    /// <summary> The face animation a body shows (0 for none), and whether one played now would show. False for a body with no face to play on. </summary>
    bool TryRead(nint place, out ushort face, out bool plays);

    void Play(nint place, ushort face);
}

/// <summary> A body as the face needs it: where it is this frame, its row and id in the game's object table, and its model (a redraw makes a new one). </summary>
internal readonly record struct FaceAt(nint Place, int Index, ulong Id, nint Draw)
{
    public static readonly FaceAt Nowhere = new(0, -1, 0, 0);

    public bool SameBody(in FaceAt other) => Index == other.Index && Id == other.Id;
}

/// <summary> In a kiss that shuts the eyes, the game's own /shuteyes face on each kisser whose setup says so, on this screen only.
/// The lids are then the face's; a face of the character's own always wins. </summary>
internal sealed class ShutEyesFace
{
    /// <summary> How long a face that was played may take to show before it is played again, in milliseconds, and how often for one kiss. </summary>
    public const long Again = 1000;
    public const int Tries = 3;

    /// <summary> Past this much of a climax the face goes: the climax's own face has the lids. </summary>
    public const float PeakAway = 0.05f;

    private sealed class Worn
    {
        public FaceAt At;
        public long PlayedAt;
        public int Tries;
        public bool Shown, Dropping, Yielded, Lapsed, Redrawn;
    }

    private readonly Dictionary<Member, Worn> worn = new();
    private readonly HashSet<Member> seen = new();
    private readonly List<Member> gone = new();

    /// <summary> The game; null offline, and then nothing is played and the lids are turned as before. </summary>
    public IFaceGame? Game;

    public Action<string>? Note;

    /// <summary> The animations of the two faces; 0 while not known, and then nothing is played. </summary>
    public ushort Shut, Plain;

    /// <summary> How many characters wear the face, or are on their way out of it. </summary>
    public int Count => worn.Count;

    /// <summary> The kiss wants these eyes shut by the face: as it shuts them, and held while they are mostly shut, so one frame without the wish does not open them. </summary>
    internal static bool Wants(Member who, bool had)
        => who.Setup.KissEyes && (who.KissEyesWanted || (had && who.KissEyes > 0.5f)) && who.React.Peak <= PeakAway;

    /// <summary> Once a frame. <paramref name="fresh"/>: the engine worked the kisses out a moment ago with Entwine on; without it every face goes. </summary>
    public void Tick(IReadOnlyList<Member> scene, bool fresh, bool inGPose, long now)
    {
        var on = fresh && Shut != 0 && Plain != 0;
        seen.Clear();
        if (Game is { } game)
        {
            foreach (var who in scene)
            {
                seen.Add(who);
                worn.TryGetValue(who, out var r);
                // Only one that wears the face, or a kisser whose eyes the kiss shuts, is looked at.
                var looks = r != null || (on && who.Setup.KissEyes && (who.KissEyesWanted || who.KissEyes > 0f));
                who.EyesShutByFace = looks && Step(game, who, r, on, game.Where(who, inGPose), now);
            }
        }

        foreach (var who in worn.Keys)
        {
            if (!seen.Contains(who))
                gone.Add(who);
        }

        foreach (var who in gone)
            Forget(who, "it left the scene");
        gone.Clear();
    }

    /// <summary> Every face it played goes back to the plain one, as Entwine lets go of everything; in the game's update only. </summary>
    public void DropAll()
    {
        gone.AddRange(worn.Keys);
        foreach (var who in gone)
            Forget(who, "Entwine lets go");
        gone.Clear();
    }

    private bool Step(IFaceGame game, Member who, Worn? r, bool on, FaceAt at, long now)
    {
        if (r != null && !r.At.SameBody(at) && (at.Place != 0 || !on))
        {
            // GPose began or ended: the face leaves the old body, and on the new one a shut-eyes face is the kiss's too.
            var carried = on && r.Shown && !r.Dropping;
            Forget(who, on ? "another body stands for it now" : "Entwine is off");
            r = carried ? (worn[who] = new Worn { At = at }) : null;
        }

        if (r != null && at.Draw != 0 && r.At.SameBody(at) && r.At.Draw != at.Draw)
        {
            // Drawn anew on the same body (a redraw): the new model may not have the face, so it is played once more.
            (r.At, r.Redrawn, r.Shown, r.Tries, r.PlayedAt) = (at, r.Shown && !r.Dropping, false, 0, 0);
        }

        if (at.Place == 0 || !game.TryRead(at.Place, out var face, out var plays))
            return false;

        if (on && Wants(who, r is { Dropping: false }))
        {
            if (face == Shut && r is not { Redrawn: true })
            {
                if (r is { Shown: false, PlayedAt: > 0 })
                    Note?.Invoke($"{who.Label}: the shut-eyes face shows, {now - r.PlayedAt} ms after it was played");
                if (r != null)
                    (r.Shown, r.Tries, r.Dropping) = (true, 0, false);
                return true;
            }

            if (face != 0 && face != Plain && face != Shut)
            {
                // A face of its own, from its player's emote or a posing tool: that one wins, and the lids are turned as before.
                if (r is { Yielded: false })
                    Note?.Invoke($"{who.Label}: its own face (animation {face}) takes the place of the shut-eyes face");
                if (r != null)
                    r.Yielded = true;
                return false;
            }

            r ??= (worn[who] = new Worn { At = at });
            if (r.Dropping)
                (r.Dropping, r.Tries) = (false, 0);
            if (!plays || r.Tries >= Tries || now - r.PlayedAt < Again)
                return false;

            // The slot is free: empty, or the plain face the game goes back to.
            if (r.Tries == 0 && !r.Lapsed)
                Note?.Invoke(r.Shown
                    ? $"{who.Label}: the shut-eyes face went after {(now - r.PlayedAt) / 1000f:F1} s (the face shows {face}), and is played again"
                    : $"{who.Label}: the game's shut-eyes face (animation {Shut}) is played for the kiss; the face showed {face}");
            r.Lapsed |= r.Shown;
            game.Play(at.Place, Shut);
            (r.PlayedAt, r.Yielded, r.Redrawn) = (now, false, false);
            if (++r.Tries == Tries)
                Note?.Invoke($"{who.Label}: the shut-eyes face was played {Tries} times; if it still does not show, the lids are turned instead");
            return false;
        }

        // Not the kiss's: its own shut eyes still have the lids.
        if (r == null)
            return face == Shut;

        if (!r.Dropping)
        {
            // Only the face it played goes back; one of the character's own stays.
            if (face == Shut)
            {
                game.Play(at.Place, Plain);
                face = Plain;
            }

            r.Dropping = true;
        }

        // The face opens the eyes by itself: while the kiss opens them too, the lids stay the face's. A kiss that goes on without the face shuts them by the lids.
        if (on && r.Shown && who.KissEyes > 0f && !who.KissEyesWanted && (face == Shut || face == Plain))
            return true;

        worn.Remove(who);
        return face == Shut;
    }

    private void Forget(Member who, string why)
    {
        if (!worn.Remove(who, out var r))
            return;

        who.EyesShutByFace = false;
        if (r.Dropping || Game is not { } game)
            return;

        var place = game.Find(r.At);
        if (place != 0 && game.TryRead(place, out var face, out _) && face == Shut)
        {
            game.Play(place, Plain);
            Note?.Invoke($"{who.Label}: the shut-eyes face goes back to the plain one ({why})");
        }
    }
}
