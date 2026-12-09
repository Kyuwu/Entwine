using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

// A body moves a little by itself while something is in it: the back arches, the head goes back and a little aside,
// the hips tilt to meet the plug, the thighs open a touch and the toes curl, with a short shiver on a deep entry.
// Lightly so for the body whose plug is in. Small turns on top of the animation, eased in and out, and gone for as
// long as a one-off emote plays, as hands are.
internal sealed partial class LinkEngine
{
    /// <summary>
    /// At full reaction, in degrees: the back arching, the head going back and aside, the hips tilting, the thighs
    /// opening, the feet pointing and the toes curling. Enough to be seen through an animation that moves the body
    /// itself: in the game, an arch and a head set to 9 and 8 degrees come out at only 4 to 5 on the body, which do not
    /// show.
    /// </summary>
    public const float BackArch = 15f, HeadBack = 13f, HeadAside = 6f, HipTilt = 7f, ThighsOpen = 3.5f, FootPoint = 14f, ToesCurl = 28f, ToesCurlMore = 18f;

    /// <summary> A shiver at its strongest, in degrees, how fast it goes, in turns a second, and how long it lasts, in seconds. </summary>
    public const float ShiverTwist = 0.5f, ShiverNod = 0.35f, ShiverHertz = 5f, ShiverFor = 0.8f;

    /// <summary> How much of the plug has to go in, with some speed, for an entry to count as deep; and how far apart two shivers are at the least, in seconds. </summary>
    private const float DeepShare = 0.8f, ShiversApart = 2.5f;

    /// <summary> How long a reaction takes to come in and to go again, in seconds. </summary>
    private const float ReactRise = 0.6f, ReactFall = 1.0f;

    /// <summary> How long a reaction takes at the least to go as an emote that is over by itself begins, in seconds: quick, but never a snap. </summary>
    private const float ReactForEmote = 0.45f;

    /// <summary> The body whose plug is in reacts by this share of what the other does. </summary>
    private const float PlugSideReacts = 0.35f;

    /// <summary> The toes of IVCS feet, each of which curls a little more. </summary>
    private static readonly string[] IvcsToes = ["oya", "hito", "naka", "kusu", "ko"];

    // The leg's bones by side, left first as in Sides: asked for every frame a body reacts, so the names are made once.
    private static readonly string[] Ankles = ["j_asi_d_l", "j_asi_d_r"], Toes = ["j_asi_e_l", "j_asi_e_r"], Shins = ["j_asi_c_l", "j_asi_c_r"], KneeBones = ["j_asi_b_l", "j_asi_b_r"];
    private static readonly string[][] IvcsToeBones = [Array.ConvertAll(IvcsToes, toe => $"iv_asi_{toe}_a_l"), Array.ConvertAll(IvcsToes, toe => $"iv_asi_{toe}_a_r")];

    /// <summary> How much each body is to react next step: by how deep, and more while it moves. Called at the end of <see cref="SenseEntering"/>. </summary>
    private static void WantReactions(Member member, bool on)
    {
        // Its plug, or the plug in it, is kept through a moment of not being drawn (see KeepUnseen): it reacts on
        // as it did, so it is no different once both are back.
        if (on && KeptUnseen(member))
            return;

        var react = member.React;
        var want = 0f;
        var entered = 0f;
        var hips = react.Hips;
        if (on && !member.NoAdult && member.Ready)
        {
            var strongest = 0f;
            foreach (var socket in member.Sockets)
            {
                var e = socket.Enter;
                if (e.Plug == null || e.Light || !socket.Setup.Enabled)
                    continue;

                // How far in counts as the socket has it too: a long plug only partly in already fills it.
                var presence = e.Depth > 0f
                    ? 0.6f + 0.4f * DeformMath.SmoothStep(0f, DeepShare, MathF.Max(e.Share, e.Full))
                    : 0.25f * (1f - DeformMath.SmoothStep(0f, AnticipateFrom * 1.5f, e.Gap));
                var w = presence * Moving(e.Motion) * e.Strength * socket.Weight;
                if (w > strongest)
                {
                    strongest = w;
                    hips = !InThroat(socket);
                    react.Socket = socket.Rest.Pos;

                    // Toward the plug's base; with the base right at the body that says nothing, and the last way is kept.
                    var toward = e.BaseModel - socket.Rest.Pos;
                    if (toward.LengthSquared() > 0.02f * 0.02f)
                        react.Toward = Vector3.Normalize(toward);
                }

                // A deep entry, with some speed: a short shiver.
                if (member.Setup.Reacts && e.Depth > 0f && e.Share >= DeepShare && e.WasShare < DeepShare && e.Motion > 0.04f && react.SinceShiver > ShiversApart)
                {
                    react.Shiver = 0.5f + 0.5f * DeformMath.SmoothStep(0.04f, 0.4f, e.Motion);
                    react.ShiverTime = 0f;
                    react.SinceShiver = 0f;
                }
            }

            // Its own plug in another body: lightly.
            var own = 0f;
            foreach (var plug in member.Plugs)
            {
                if (plug.Target is not { } target || !ReferenceEquals(target.Enter.Plug, plug) || target.Enter.Light || target.Enter.Depth <= 0f)
                    continue;

                var e = target.Enter;
                own = MathF.Max(own, (0.6f + 0.4f * DeformMath.SmoothStep(0f, DeepShare, MathF.Max(e.Share, e.Full))) * Moving(e.Motion) * e.Strength * PlugSideReacts);
            }

            if (own > strongest)
                hips = false;
            entered = MathF.Max(strongest, own);
            if (member.Setup.Reacts)
                want = entered * Math.Clamp(member.Setup.ReactStrength, 0f, CharacterSetup.MaxReactStrength);
        }

        foreach (var socket in member.Sockets)
            socket.Enter.WasShare = socket.Enter.Share;
        react.Want = want;
        react.Entered = entered;
        react.Hips = hips;
    }

    /// <summary> A plug of this body, or the plug in one of its sockets, is kept in its socket while one of the two is not drawn this frame. </summary>
    private static bool KeptUnseen(Member member)
    {
        foreach (var plug in member.Plugs)
        {
            if (plug.Unseen)
                return true;
        }

        foreach (var socket in member.Sockets)
        {
            if (socket.Enter.Plug == null && socket.Enter.LastPlug is { Unseen: true } kept && ReferenceEquals(kept.Target, socket))
                return true;
        }

        return false;
    }

    /// <summary> How much movement adds: still is three quarters, going in and out briskly is all of it. </summary>
    private static float Moving(float metresASecond) => 0.75f + 0.25f * DeformMath.SmoothStep(0.02f, 0.3f, metresASecond);

    /// <summary>
    /// Before the plugs are worked out: each body that reacts turns its back, head, hips, thighs and feet that little,
    /// and a mouth that opens by itself drops its jaw. What is in a body goes by it as it is then. True when anything
    /// moved; such bodies have <see cref="Member.GiveMoved"/> set, to be read again.
    /// </summary>
    private bool WriteReactions(List<Member> members, float blendTime, float dt)
    {
        var any = false;
        foreach (var member in members)
        {
            var react = member.React;
            react.AskedBack = react.AskedHead = react.AskedToes = 0f;
            SettleClimax(member, dt);
            var climax = ClimaxOf(member);
            var reactBy = member.Setup.Reacts ? Math.Clamp(member.Setup.ReactStrength, 0f, CharacterSetup.MaxReactStrength) * (climax.Gives ? 0.5f : 1f) : 0f;
            var want = member.InEmote ? 0f : react.Want + ClimaxArch * climax.Level * reactBy;
            var time = member.InEmote ? MathF.Max(blendTime, ReactForEmote) : want > react.Level ? ReactRise : ReactFall;
            react.Level = DeformMath.Ease(react.Level, want, ref react.LevelVelocity, dt, time);
            react.SinceShiver += dt;
            if (react.Shiver > 0f)
            {
                react.ShiverTime += dt;
                if (react.ShiverTime >= ShiverFor || member.InEmote || !member.Setup.Reacts)
                    react.Shiver = react.ShiverTime = 0f;
            }

            react.Time = react.Level > 0f ? react.Time + dt : 0f;
            SettleFaceAndTremble(member, blendTime, dt);

            if (react.Level > 0.05f && !react.Noted)
            {
                react.Noted = true;
                Note?.Invoke($"{member.Label} reacts to being entered{(react.Hips ? string.Empty : " (back, head and feet only)")}");
            }
            else if (react.Level <= 0f && react.Noted)
            {
                react.Noted = false;
                Note?.Invoke($"{member.Label} has settled");
            }

            if (member.NoAdult)
            {
                react.Level = react.LevelVelocity = react.Shiver = 0f;
                react.Face = react.FaceVelocity = react.Excite = react.ExciteVelocity = 0f;
                react.Peak = react.PeakVelocity = 0f;
                continue;
            }

            // Not drawn this moment. Through a redraw with a plug kept in, it reacts on from where it was; else it
            // starts from rest when it is back.
            if (!member.Ready || member.Editor is not { } editor)
            {
                if (KeptUnseen(member))
                    react.LevelVelocity = 0f;
                else
                {
                    react.Level = react.LevelVelocity = react.Shiver = 0f;
                    react.Face = react.FaceVelocity = react.Excite = react.ExciteVelocity = 0f;
                    react.Peak = react.PeakVelocity = 0f;
                }

                continue;
            }

            // With each pulse of a climax the reaction goes a little further for a moment, on top of what is eased.
            var beat = ClimaxArchBeat * climax.Beat * reactBy;
            var posture = react.Level > 1e-4f || react.Shiver > 0f || beat > 1e-4f;
            var jaw = false;
            foreach (var socket in member.Sockets)
                jaw |= socket.Setup.Template == PartTemplates.Mouth && (socket.Enter.Open * socket.Enter.DriveMix * socket.Weight > 1e-4f || MouthShows(socket) > 1e-4f);
            var face = react.Face > 1e-4f || react.Peak > 1e-4f;
            var tremble = react.Excite > 1e-4f;
            var push = climax.Gives && (climax.Press > 1e-4f || climax.Beat > 1e-4f || climax.Rock > 1e-5f);
            var breath = climax.Breath > 1e-4f;
            if (!posture && !jaw && !face && !tremble && !push && !breath)
                continue;

            // The hips first: everything after goes by the body as it is then.
            var moved = push && PushHips(member, editor, climax);
            var body = BodyFrame.Of(editor);
            moved |= posture && Posture(member, editor, body, dt, beat);
            moved |= tremble && Tremble(member, editor, body);
            moved |= breath && AfterBreath(editor, body, climax);
            moved |= jaw && WriteJaw(member, editor, body);
            moved |= face && WriteFace(member, editor, body);
            if (moved)
            {
                member.GiveMoved = true;
                any = true;
            }
        }

        return any;
    }

    private static bool Posture(Member member, PoseEditor editor, in BodyFrame body, float dt, float more = 0f)
    {
        var react = member.React;
        var level = react.Level + more;
        const float rad = DeformMath.RadiansPerDegree;
        var moved = false;

        // The feet first: they point a little and the toes curl.
        for (var side = 0; side < Sides.Length; side++)
        {
            var foot = FootSide(editor, side, body.Side);
            moved |= TurnBone(editor, Ankles[side], foot, FootPoint * rad * level);
            moved |= TurnBone(editor, Toes[side], foot, ToesCurl * rad * level);
            react.AskedToes = ToesCurl * level;
            foreach (var toe in IvcsToeBones[side])
                moved |= TurnBone(editor, toe, foot, ToesCurlMore * rad * level);
        }

        // With something in from below: the thighs open a touch, and the hips tilt to meet it.
        react.HipShare = DeformMath.Ease(react.HipShare, react.Hips ? 1f : 0f, ref react.HipVelocity, dt, 0.4f);
        var hips = level * react.HipShare;
        var tilt = 0f;
        if (hips > 0f && BodyFrame.At(editor, "j_kosi", out var pivot))
        {
            moved |= TurnBone(editor, "j_asi_a_l", body.Front, ThighsOpen * rad * hips);
            moved |= TurnBone(editor, "j_asi_a_r", body.Front, -ThighsOpen * rad * hips);

            var arm = react.Socket - pivot;
            var turn = Vector3.Cross(arm, react.Toward);
            var size = arm.Length() * react.Toward.Length();
            tilt = size > 1e-6f ? Math.Clamp(Vector3.Dot(turn, body.Side) / size * 2f, -1f, 1f) : 0f;
        }

        react.Tilt = DeformMath.Ease(react.Tilt, tilt, ref react.TiltVelocity, dt, 0.4f);
        moved |= TiltHips(editor, body.Side, HipTilt * rad * hips * react.Tilt);

        // The back arches, with a shiver through it after a deep entry.
        var spine = editor.Find("j_sebo_b").Valid ? "j_sebo_b" : "j_sebo_a";
        moved |= TurnBone(editor, spine, body.Side, -BackArch * rad * level);
        react.AskedBack = BackArch * level;
        if (react.Shiver > 0f)
        {
            var t = react.ShiverTime;
            var shake = react.Shiver * DeformMath.SmoothStep(0f, 0.12f, t) * (1f - DeformMath.SmoothStep(0.25f, ShiverFor, t));
            var phase = 2f * MathF.PI * ShiverHertz * t;
            var upper = editor.Find("j_sebo_c").Valid ? "j_sebo_c" : spine;
            moved |= TurnBone(editor, upper, body.Up, ShiverTwist * rad * shake * MathF.Sin(phase));
            moved |= TurnBone(editor, upper, body.Side, ShiverNod * rad * shake * MathF.Sin(phase * 1.3f + 1f));
        }

        // The head goes back, and a little to the side, swaying slowly.
        var aside = HeadSideOf(member) * HeadAside * rad * level * (0.75f + 0.25f * MathF.Sin(react.Time * 0.9f));
        moved |= TurnBone(editor, "j_kubi", body.Side, -HeadBack * rad * level);
        moved |= TurnBone(editor, "j_kubi", body.Front, aside);
        var head = Quaternion.CreateFromAxisAngle(body.Front, aside) * Quaternion.CreateFromAxisAngle(body.Side, -HeadBack * rad * level);
        react.AskedHead = 2f * MathF.Acos(Math.Clamp(MathF.Abs(head.W), 0f, 1f)) / rad;
        return moved;
    }

    /// <summary> Which side a body's head goes to: told by its name, so it is the same on every screen. </summary>
    private static float HeadSideOf(Member member)
    {
        var sum = 0;
        foreach (var c in member.Label ?? string.Empty)
            sum += c;
        return (sum & 1) == 0 ? 1f : -1f;
    }

    /// <summary> Across the foot, to the body's left: square to the shin and the way the toes point. The body's own where the foot does not say. </summary>
    /// <param name="side"> 0 for the left foot, 1 for the right, as in Sides. </param>
    private static Vector3 FootSide(PoseEditor editor, int side, Vector3 fallback)
    {
        if (!BodyFrame.At(editor, Ankles[side], out var ankle) || !BodyFrame.At(editor, Toes[side], out var toes)
            || !(BodyFrame.At(editor, Shins[side], out var knee) || BodyFrame.At(editor, KneeBones[side], out knee)))
            return fallback;

        var across = Vector3.Cross(knee - ankle, toes - ankle);
        if (across.LengthSquared() < 1e-10f)
            return fallback;

        across = Vector3.Normalize(across);
        return Vector3.Dot(across, fallback) < 0f ? -across : across;
    }

    /// <summary> Turns a bone and everything on it about the bone itself. False when the body has no such bone or there is nothing to turn. </summary>
    private static bool TurnBone(PoseEditor editor, string name, Vector3 axis, float angle)
    {
        if (MathF.Abs(angle) < 1e-6f || axis.LengthSquared() < 1e-8f)
            return false;

        var bone = editor.Find(name);
        if (!bone.Valid || !editor.TryGet(bone, out var now))
            return false;

        editor.MoveSubtree(bone, now.Pos, now.Pos, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle), includeSelf: true, exclude: BoneRef.None);
        return true;
    }

    /// <summary> Tilts the hips and all that hangs on them, but not the legs: the feet stay where they stand. </summary>
    private static bool TiltHips(PoseEditor editor, Vector3 axis, float angle)
    {
        if (MathF.Abs(angle) < 1e-6f)
            return false;

        var hips = editor.Find("j_kosi");
        if (!hips.Valid || !editor.TryGet(hips, out var now))
            return false;

        var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle);
        var left = editor.Find("j_asi_a_l");
        var right = editor.Find("j_asi_a_r");
        editor.MoveSubtree(hips, now.Pos, now.Pos, turn, includeSelf: true, exclude: left);

        // The right leg went along: turned back exactly.
        if (right.Valid && editor.IsDescendant(right.Partial, right.Index, hips.Index))
            editor.MoveSubtree(right, now.Pos, now.Pos, Quaternion.Conjugate(turn), includeSelf: true, exclude: BoneRef.None);
        return true;
    }
}
