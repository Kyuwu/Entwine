using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

// After everything the engine writes in a frame: do the bones still hold what the opening and the reactions asked of
// them? This is the last moment the plugin sees the pose before the game draws it (the render hook runs after every
// other pose edit of the frame), so "held" here is what is drawn, unless something outside Entwine writes after it.
// Only the log uses it, sparingly.
internal sealed partial class LinkEngine
{
    /// <summary>
    /// How often the check runs while something is asked; how often at the most the log hears of it when how much of
    /// it is held changes; and how often at the most when only the amount asked changes, as it does all the time while
    /// a plug goes in and out, in seconds.
    /// </summary>
    private const float HeldCheckEvery = 1f, HeldNoteEvery = 2f, HeldRefreshEvery = 30f;

    /// <summary> A change of the amount asked worth a refresher: this share of what was said last, and at least this much (centimetres, or degrees). </summary>
    private const float HeldChange = 0.25f, HeldChangeOpen = 0.2f, HeldChangeTurn = 1f;

    /// <summary> A change of how much of it is held that is worth a line at once (after <see cref="HeldNoteEvery"/>). </summary>
    private const float HeldShareChange = 0.1f;

    /// <summary> Held less than this share of what was asked: something put it back. </summary>
    private const float HeldShare = 0.85f;

    /// <summary> At the end of a step: measures what the bones hold of the opening and the reactions, and tells the log now and then. </summary>
    private void CheckHeld(IReadOnlyList<Member> members)
    {
        foreach (var member in members)
        {
            if (!member.Ready || member.Editor is not { } editor || member.NoAdult)
                continue;

            foreach (var socket in member.Sockets)
            {
                var e = socket.Enter;
                if (e.AskedOut <= 0f)
                {
                    e.HeldOut = 0f;
                    e.HeldSaidAsked = e.HeldSaidHeld = 0f;
                    continue;
                }

                if (enterClock - e.CheckedAt < HeldCheckEvery || OpeningSides(socket) is not { } sides)
                    continue;

                e.CheckedAt = enterClock;
                e.HeldOut = HeldApart(editor, sides.Left, sides.Right, e.AskedAcross);
                NoteHeldOpening(socket, sides);
            }

            var react = member.React;
            if (react.AskedBack <= 0f && react.AskedToes <= 0f)
            {
                react.HeldBack = react.HeldHead = react.HeldToes = 0f;
                react.HeldSaidAsked = react.HeldSaidHeld = 0f;
                continue;
            }

            if (enterClock - react.CheckedAt < HeldCheckEvery)
                continue;

            react.CheckedAt = enterClock;
            var spine = editor.Find("j_sebo_b").Valid ? "j_sebo_b" : "j_sebo_a";
            react.HeldBack = LocalTurn(editor, spine);
            react.HeldHead = LocalTurn(editor, "j_kubi");
            react.HeldToes = MathF.Max(LocalTurn(editor, "j_asi_e_l"), LocalTurn(editor, "j_asi_e_r"));
            NoteHeldReaction(member);
        }
    }

    /// <summary> How much further apart two bones are along a way than before anything wrote them this frame, halved: how far each went out. </summary>
    internal static float HeldApart(PoseEditor editor, string left, string right, Vector3 across)
    {
        var l = editor.Find(left);
        var r = editor.Find(right);
        if (!editor.TryGet(l, out var lNow) || !editor.TryGetUnwritten(l, out var lWas) || !editor.TryGet(r, out var rNow) || !editor.TryGetUnwritten(r, out var rWas))
            return 0f;

        return 0.5f * (Vector3.Dot(lNow.Pos - rNow.Pos, across) - Vector3.Dot(lWas.Pos - rWas.Pos, across));
    }

    /// <summary> How far a bone is turned against the bone it hangs on, from how the two were before anything wrote them this frame, in degrees. </summary>
    internal static float LocalTurn(PoseEditor editor, string name)
    {
        var bone = editor.Find(name);
        var parent = editor.ParentOf(bone);
        if (!editor.TryGet(bone, out var now) || !editor.TryGetUnwritten(bone, out var was) || !editor.TryGet(parent, out var parentNow) || !editor.TryGetUnwritten(parent, out var parentWas))
            return 0f;

        var turnNow = Quaternion.Conjugate(parentNow.Rot) * now.Rot;
        var turnWas = Quaternion.Conjugate(parentWas.Rot) * was.Rot;
        var dot = MathF.Abs(Quaternion.Dot(Quaternion.Normalize(turnNow), Quaternion.Normalize(turnWas)));
        return 2f * MathF.Acos(Math.Clamp(dot, 0f, 1f)) / DeformMath.RadiansPerDegree;
    }

    /// <summary> True when two amounts differ by enough for a refresher. </summary>
    private static bool Differs(float said, float now, float least) => MathF.Abs(now - said) > MathF.Max(least, HeldChange * MathF.Abs(said));

    /// <summary>
    /// True when it is time for a line: the first one; one when how much of what is asked is held changed; and now and
    /// then one when only the amount asked changed.
    /// </summary>
    private bool HeldWorthSaying(float saidAt, float saidAsked, float saidHeld, float asked, float held, float least)
    {
        if (Note == null || enterClock - saidAt < HeldNoteEvery)
            return false;
        if (saidAsked <= 0f)
            return true;

        var shareBefore = saidHeld / MathF.Max(saidAsked, 1e-4f);
        var shareNow = held / MathF.Max(asked, 1e-4f);
        return MathF.Abs(shareNow - shareBefore) > HeldShareChange || (enterClock - saidAt >= HeldRefreshEvery && Differs(saidAsked, asked, least));
    }

    private void NoteHeldOpening(SocketState socket, (string Left, string Right, float Skin) sides)
    {
        var e = socket.Enter;
        var asked = e.AskedOut * 100f;
        var held = e.HeldOut * 100f;
        if (asked < 0.2f || !HeldWorthSaying(e.HeldSaidAt, e.HeldSaidAsked, e.HeldSaidHeld, asked, held, HeldChangeOpen))
            return;

        e.HeldSaidAt = enterClock;
        e.HeldSaidAsked = asked;
        e.HeldSaidHeld = held;
        var edge = EdgeCarryOf(socket.Owner, sides.Left);
        Note?.Invoke($"{socket.Owner.Label} \"{socket.Setup.Name}\": the opening asked {asked:F1} cm a side of {sides.Left} and {sides.Right}, they hold {held:F1} cm at the end of the frame"
                    + (held < asked * HeldShare ? " (something after the opening put them back)" : string.Empty)
                    + $"; the edge of the opening follows them about {edge * 100f:F0} %, so it is about {2f * MathF.Max(held, 0f) * edge:F1} cm wider");
    }

    private void NoteHeldReaction(Member member)
    {
        var react = member.React;
        var asked = MathF.Max(react.AskedBack, react.AskedToes * 0.5f);
        var held = MathF.Max(react.HeldBack, react.HeldToes * 0.5f);
        if (react.AskedBack < 0.5f || !HeldWorthSaying(react.HeldSaidAt, react.HeldSaidAsked, react.HeldSaidHeld, asked, held, HeldChangeTurn))
            return;

        react.HeldSaidAt = enterClock;
        react.HeldSaidAsked = asked;
        react.HeldSaidHeld = held;
        var lost = react.HeldBack < react.AskedBack * HeldShare || react.HeldHead < react.AskedHead * HeldShare || react.HeldToes < react.AskedToes * HeldShare;
        Note?.Invoke($"{member.Label} reacts: back asked {react.AskedBack:F1} degrees, held {react.HeldBack:F1}; head asked {react.AskedHead:F1}, held {react.HeldHead:F1}; toes asked {react.AskedToes:F0}, held {react.HeldToes:F0}"
                    + (lost ? " (something after the reactions turned a joint back)" : string.Empty));
    }
}
