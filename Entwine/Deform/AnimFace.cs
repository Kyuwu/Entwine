using System;
using System.Collections.Generic;

namespace Entwine.Deform;

/// <summary> The faces an animation of the Animations tab asks for, played as the game plays them, on this screen only. A face of the character's own always wins, and so do a kiss and a climax. </summary>
internal sealed class AnimFace
{
    /// <summary> A face that was played and does not show is played again after this long, in milliseconds, and so often at the most. </summary>
    private const long Again = 700;
    private const int Tries = 3;

    private sealed class Worn
    {
        public FaceAt At;
        public ushort Row, Wanted;
        public long PlayedAt;
        public int Tries;
    }

    private readonly Dictionary<Member, Worn> worn = new();
    private readonly List<Member> gone = new();
    private readonly HashSet<string> told = new(StringComparer.Ordinal);

    public IFaceGame? Game;
    public Action<string>? Note;

    /// <summary> The game's faces by name ("smile"), null until they are read; and the plain one. </summary>
    public IReadOnlyDictionary<string, ushort>? Rows;
    public ushort Shut, Plain;

    public int Count => worn.Count;

    /// <summary> Somebody plays an animation that asks for a face now. </summary>
    public static bool Asks(Member who) => who.Animated && who.FaceCue.Length > 0 && !who.FaceMoved;

    /// <summary> For how many frames another face has to be on before it counts as somebody's own: one that was just taken off may still be there. </summary>
    private const int OwnFrames = 6;

    /// <summary> Names mods use for faces the game has under another name. </summary>
    private static readonly Dictionary<string, string> Like = new(StringComparer.Ordinal)
    {
        ["sleep"] = "bow", ["doze"] = "bow", ["die"] = "bow", ["hazysmile"] = "smile", ["laugh"] = "laugh_st", ["angry"] = "angry_st", ["ouch"] = "ouch_st", ["wrysmile"] = "wrysmile_cl",
        ["puzzled"] = "f_puzzled", ["umm"] = "f_umm", ["sorry"] = "f_sorry",
        ["pant"] = "distress", ["sigh"] = "worry", ["shock"] = "freeze", ["prettyplease"] = "worry", ["painful"] = "ouch_st", ["blush"] = "smile_wk", ["relieved"] = "satisfied",
        ["ho"] = "surprised", ["hu"] = "surprised", ["oho"] = "surprised", ["f_hate"] = "bad", ["frightened"] = "fear", ["sulk"] = "spewing", ["f_distrust"] = "doubtful", ["downcast"] = "worry",
        ["clench_cleye"] = "clench",
    };

    /// <summary> The game's animation for a face: by its name, by that without what it ends with ("smile_lp"), or by one that is like it. 0 for none. </summary>
    public static ushort RowOf(IReadOnlyDictionary<string, ushort> rows, string name)
    {
        if (name.Length == 0)
            return 0;
        if (rows.TryGetValue(name, out var row) || Like.TryGetValue(name, out var like) && rows.TryGetValue(like, out row))
            return row;
        var end = name.LastIndexOf('_');
        return end > 0 && name.Length - end <= 4 ? RowOf(rows, name[..end]) : (ushort)0;
    }

    /// <summary> Once a frame in the game's update. </summary>
    public void Tick(IReadOnlyList<Member> scene, bool fresh, bool inGPose, long now)
    {
        if (Game is not { } game || worn.Count == 0 && !Any(scene))
            return;

        foreach (var who in worn.Keys)
        {
            if (!Contains(scene, who))
                gone.Add(who);
        }

        foreach (var who in gone)
            Forget(game, who);
        gone.Clear();

        foreach (var who in scene)
        {
            // The face of a climax is Entwine's own, and so is the one of who is worn out after it.
            var own = who.React.Peak > ShutEyesFace.PeakAway || LinkEngine.SpentFace(who) > ShutEyesFace.PeakAway;
            var row = fresh && Rows is { } rows && Plain != 0 && Asks(who) && !own ? RowOf(rows, who.FaceCue) : (ushort)0;
            if (row == 0 && fresh && Rows is { Count: > 0 } && Asks(who) && !own && told.Count < 40 && told.Add(who.FaceCue))
                Note?.Invoke($"{who.Label}: an animation asks for a face the game does not have (\"{who.FaceCue}\")");
            var at = game.Where(who, inGPose);
            SeeOwn(game, who, at);
            Step(game, who, row, at, now);
        }
    }

    /// <summary> Whether somebody whose face the animation moves has one of their own on. </summary>
    private void SeeOwn(IFaceGame game, Member who, FaceAt at)
    {
        var own = who.FaceMoves && Plain != 0 && at.Place != 0 && game.TryRead(at.Place, out var face, out _) && face != 0 && face != Plain && !who.EyesShutByFace
                  && (!worn.TryGetValue(who, out var r) || face != r.Row && face != r.Wanted);
        who.OwnFaceFor = own ? Math.Min(who.OwnFaceFor + 1, OwnFrames) : 0;
        who.OwnFace = who.OwnFaceFor >= OwnFrames;
    }

    /// <summary> Every face it played goes back to the plain one; in the game's update only. </summary>
    public void DropAll()
    {
        if (Game is not { } game)
            return;
        gone.AddRange(worn.Keys);
        foreach (var who in gone)
            Forget(game, who);
        gone.Clear();
    }

    private void Step(IFaceGame game, Member who, ushort row, FaceAt at, long now)
    {
        worn.TryGetValue(who, out var r);
        if (r != null && !r.At.SameBody(at))
        {
            Forget(game, who);
            r = null;
        }

        if (row == 0 && r == null || at.Place == 0 || !game.TryRead(at.Place, out var face, out var plays))
            return;

        // Drawn anew, the new model has no face yet.
        if (r != null && r.At.Draw != at.Draw)
            (r.At, r.Tries, r.PlayedAt) = (at, 0, 0);

        if (row == 0)
        {
            if (face == r!.Row && r.Row != 0)
                game.Play(at.Place, Plain);
            worn.Remove(who);
            return;
        }

        r ??= worn[who] = new Worn { At = at };
        if (r.Wanted != row)
            (r.Wanted, r.Tries, r.PlayedAt) = (row, 0, 0);

        if (face == row)
        {
            (r.Row, r.Tries) = (row, 0);
            return;
        }

        // The user's own expression, a posing tool's, or the shut eyes of a kiss.
        if (face != 0 && face != Plain && face != r.Row || who.EyesShutByFace || !plays || r.Tries >= Tries || now - r.PlayedAt < Again)
            return;

        if (r.Row == 0)
            Note?.Invoke($"{who.Label}: the faces of the animation are played, the first is \"{who.FaceCue}\" (animation {row})");
        game.Play(at.Place, row);
        (r.Row, r.PlayedAt) = (row, now);
        r.Tries++;
    }

    private void Forget(IFaceGame game, Member who)
    {
        if (!worn.Remove(who, out var r) || r.Row == 0)
            return;
        var place = game.Find(r.At);
        if (place != 0 && game.TryRead(place, out var face, out _) && face == r.Row)
            game.Play(place, Plain);
    }

    private static bool Any(IReadOnlyList<Member> scene)
    {
        for (var i = 0; i < scene.Count; i++)
        {
            if (Asks(scene[i]) || scene[i].FaceMoves || scene[i].OwnFaceFor > 0)
                return true;
        }

        return false;
    }

    private static bool Contains(IReadOnlyList<Member> scene, Member who)
    {
        for (var i = 0; i < scene.Count; i++)
        {
            if (ReferenceEquals(scene[i], who))
                return true;
        }

        return false;
    }
}
