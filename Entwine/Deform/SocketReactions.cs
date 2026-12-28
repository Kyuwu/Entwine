using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class LinkEngine
{
    /// <summary> At full reaction, in degrees: the hips tilting and the thighs opening. </summary>
    public const float HipTilt = 7f, ThighsOpen = 3.5f;

    /// <summary> A shiver at its strongest, in degrees, how fast it goes, in turns a second, and how long it lasts, in seconds. </summary>
    public const float ShiverTwist = 0.5f, ShiverNod = 0.35f, ShiverHertz = 5f, ShiverFor = 0.8f;

    /// <summary> How long a shiver takes to die away when an emote begins or the switch goes off, in seconds: never at once. </summary>
    private const float ShiverCut = 0.15f;

    /// <summary> How much of the plug has to go in, with some speed, for an entry to count as deep; and how far apart two shivers are at the least, in seconds. </summary>
    internal const float DeepShare = 0.8f, ShiversApart = 2.5f;

    /// <summary> How deep a plug is in, and how far its tip is short of the entrance, as the animation has the two bodies: what their hips have gone apart with the strokes
    /// is taken off again. With hips that are still, as it was solved. </summary>
    private static (float Depth, float Gap) AsPosed(EnterState e)
    {
        var apart = e.Plug != null ? e.AlongApart : 0f;
        if (!(apart > 0f))
            return (e.Depth, e.Gap);

        if (e.Depth > 0f)
            return (e.Depth + apart, 0f);

        return apart > e.Gap ? (apart - e.Gap, 0f) : (0f, e.Gap - apart);
    }

    /// <summary> How much of a plug is in as the animation has it, as a share of its length: hips that go along with the strokes have it that much less far in than that. </summary>
    private static float PoseShare(EnterState e)
        => e.Share + (e.Length > 1e-4f ? Math.Clamp((AsPosed(e).Depth - MathF.Max(e.Depth, 0f)) / e.Length, 0f, DeepShare * 0.5f) : 0f);

    /// <summary> How long a reaction takes to come in and to go again, in seconds. </summary>
    private const float ReactRise = 0.6f, ReactFall = 1.0f;

    /// <summary> How long a reaction takes at the least to go as an emote that is over by itself begins, in seconds: quick, but never a snap. </summary>
    private const float ReactForEmote = 0.45f;

    /// <summary> A body with a hand at one of its places for adults reacts by this share of what it does with something in it. </summary>
    public const float TouchReacts = 0.5f;

    /// <summary> What a hand there is felt as in a round alone with the ring full. </summary>
    public const float WarmTouch = 0.85f;

    /// <summary> How far apart two twitches of the ears or of the tail are at the least, in seconds. </summary>
    private const float TwitchApart = 0.35f;

    /// <summary> The body whose plug is in reacts by this share of what the other does. </summary>
    private const float PlugSideReacts = 0.35f;

    /// <summary> How much each body is to react next step: by how deep, and more while it moves. </summary>
    private static void WantReactions(Member member, bool on)
    {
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
                if (e.Fingers && socket.Setup.Enabled)
                {
                    var fingers = (0.6f + 0.4f * e.FingerFull) * Moving(e.FingerMotion) * e.FingerStrength * socket.Weight * FingerFelt;
                    if (fingers > strongest)
                    {
                        (strongest, hips) = (fingers, true);
                        react.Socket = socket.Rest.Pos;
                        var from = e.FingerBaseModel - socket.Rest.Pos;
                        if (from.LengthSquared() > 0.02f * 0.02f)
                            react.Toward = Vector3.Normalize(from);
                    }

                    continue;
                }

                // An animation that stands still with nothing begun (Member.Waits): what is in is not felt yet. Fingers are, and a touch, as ever.
                if (e.Plug == null || e.Light || !socket.Setup.Enabled || member.Waits)
                    continue;

                // By how deep the animation has the plug: hips that go along with the strokes have it less far in, and a body reacts no less for that.
                var (deep, gap) = AsPosed(e);
                var presence = deep > 0f
                    ? 0.6f + 0.4f * DeformMath.SmoothStep(0f, DeepShare, MathF.Max(PoseShare(e), e.Full))
                    : 0.25f * (1f - DeformMath.SmoothStep(0f, AnticipateFrom * 1.5f, gap));
                var w = presence * Moving(e.Motion) * e.Strength * socket.Weight;
                if (w > strongest)
                {
                    strongest = w;
                    hips = !InThroat(socket);
                    react.Socket = socket.Rest.Pos;

                    var toward = e.BaseModel - socket.Rest.Pos;
                    if (toward.LengthSquared() > 0.02f * 0.02f)
                        react.Toward = Vector3.Normalize(toward);
                }

                // Deep is by where the animation has the plug, this step and the one before alike.
                if (member.Setup.Reacts && e.Depth > 0f && PoseShare(e) >= DeepShare && e.WasShare < DeepShare && e.Motion > 0.04f && react.SinceShiver > ShiversApart)
                {
                    react.Shiver = 0.5f + 0.5f * DeformMath.SmoothStep(0.04f, 0.4f, e.Motion);
                    react.ShiverTime = 0f;
                    react.SinceShiver = 0f;
                }
            }

            var own = 0f;
            foreach (var plug in member.Plugs)
            {
                if (plug.Target is not { } target || !ReferenceEquals(target.Enter.Plug, plug) || target.Enter.Light || AsPosed(target.Enter).Depth <= 0f || member.Waits)
                    continue;

                var e = target.Enter;
                own = MathF.Max(own, (0.6f + 0.4f * DeformMath.SmoothStep(0f, DeepShare, MathF.Max(PoseShare(e), e.Full))) * Moving(e.Motion) * e.Strength * PlugSideReacts);
            }

            if (own > strongest)
                hips = false;
            entered = MathF.Max(strongest, own);

            var touched = TouchReacts * Math.Clamp(member.Sensitive / PetMost, 0f, 1f) * (0.6f + 0.4f * Math.Clamp((member.Sensitive - PetMost) / 0.45f, 0f, 1f));

            // Alone it is felt more and more as the ring fills.
            var warm = touched > 0f ? ClimaxOf(member).Warm : 0f;
            touched += MathF.Max(WarmTouch - touched, 0f) * warm * Math.Clamp(touched / (TouchReacts * 0.6f), 0f, 1f);
            react.Touched = touched > entered;
            if (react.Touched)
                (entered, hips) = (touched, false);
            if (member.Setup.Reacts)
                want = entered * Math.Clamp(member.Setup.ReactStrength, 0f, CharacterSetup.MaxReactStrength);
        }

        if (entered <= 0f)
            react.Touched = false;
        foreach (var socket in member.Sockets)
            socket.Enter.WasShare = PoseShare(socket.Enter);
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

    /// <summary> Before the plugs are worked out: each body that reacts turns its hips and thighs that little, and a mouth that opens by itself drops its jaw. </summary>
    private bool WriteReactions(List<Member> members, float blendTime, float dt)
    {
        var any = false;
        foreach (var member in members)
        {
            var react = member.React;
            SettleClimax(member, dt);
            var climax = ClimaxOf(member);
            SettleSpent(member, member.Climax.Gives, dt);
            var reactBy = member.Setup.Reacts ? Math.Clamp(member.Setup.ReactStrength, 0f, CharacterSetup.MaxReactStrength) * (climax.Gives ? 0.5f : 1f) : 0f;
            var want = member.InEmote ? 0f : react.Want + ClimaxReacts * climax.Level * reactBy;
            var time = member.InEmote ? MathF.Max(blendTime, ReactForEmote) : want > react.Level ? ReactRise : ReactFall;
            react.Level = DeformMath.Ease(react.Level, want, ref react.LevelVelocity, dt, time);
            react.SinceShiver += dt;
            if (react.Shiver > 0f)
            {
                react.ShiverTime += dt;
                if (member.InEmote || !member.Setup.Reacts)
                    react.Shiver = MathF.Max(0f, react.Shiver - dt / ShiverCut);
                if (react.ShiverTime >= ShiverFor || react.Shiver <= 0f)
                    react.Shiver = react.ShiverTime = 0f;
            }

            SettleFaceAndTremble(member, blendTime, dt);

            if (react.Level > 0.05f && !react.Noted)
            {
                react.Noted = true;
                Note?.Invoke(react.Touched ? $"{member.Label} reacts to being touched" : $"{member.Label} reacts to being entered{(react.Hips ? string.Empty : " (not the hips)")}");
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
                react.Peak = react.PeakVelocity = react.Pleased = react.PleasedVelocity = 0f;
                react.CumEyeShown[0] = react.CumEyeShown[1] = react.CumEyeVelocity[0] = react.CumEyeVelocity[1] = 0f;
                var shows = react.Held > 1e-4f || member.KissFace > 1e-4f || member.KissEyes > 1e-4f;
                if ((shows || member.Glad > 0f) && member.Ready && member.Editor is { } own)
                {
                    // A kiss and a hug are for everybody: the face of the one, and ears and a tail that are glad.
                    var frame = BodyFrame.Of(own);
                    var wrote = shows && WriteFace(member, own, frame);
                    wrote |= member.Glad > 0f && EarsAndTail(member, own, frame, felt: false);
                    member.GiveMoved |= wrote;
                    any |= wrote;
                }

                continue;
            }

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

            var beat = ClimaxReactsBeat * climax.Beat * reactBy;
            var posture = react.Level > 1e-4f || react.Shiver > 0f || beat > 1e-4f;
            var jaw = false;
            foreach (var socket in member.Sockets)
                jaw |= socket.Setup.Template == PartTemplates.Mouth && (socket.Enter.Open * socket.Enter.DriveMix * socket.Weight > 1e-4f || MouthShows(socket) > 1e-4f);
            var face = react.Face > 1e-4f || react.Peak > 1e-4f || react.Pleased > 1e-4f || react.Held > 1e-4f || member.KissFace > 1e-4f || member.KissEyes > 1e-4f || CumEyesShow(member) || SpentFace(member) > 1e-4f;
            var tender = AutoReactions && member.Setup.Reacts && !member.InEmote && (member.EarsFelt > 0f || member.TailFelt > 0f || member.Glad > 0f);
            var tremble = react.Excite > 1e-4f;
            var push = climax.Gives && (climax.Press > 1e-4f || climax.Beat > 1e-4f || climax.Rock > 1e-5f) || react.RestBack > 1e-5f;
            var breath = climax.Breath > 1e-4f;
            var pants = SpentShown(member) > 1e-4f;
            if (!posture && !jaw && !face && !tremble && !push && !breath && !pants && !tender)
                continue;

            var moved = push && PushHips(member, editor, climax);
            var body = BodyFrame.Of(editor);
            moved |= posture && Posture(member, editor, body, dt, beat);
            moved |= tremble && Tremble(member, editor, body);
            moved |= breath && AfterBreath(editor, body, climax);
            moved |= pants && Pant(member, editor, body);
            moved |= jaw && WriteJaw(member, editor, body);
            moved |= face && WriteFace(member, editor, body);
            moved |= tender && EarsAndTail(member, editor, body);
            if (moved)
            {
                member.GiveMoved = true;
                any = true;
            }
        }

        return any;
    }

    /// <summary> The hips tilt to meet what is in and the thighs open a little; a shiver shakes the upper back. </summary>
    private static bool Posture(Member member, PoseEditor editor, in BodyFrame body, float dt, float more = 0f)
    {
        var react = member.React;
        var level = react.Level + more;
        const float rad = DeformMath.RadiansPerDegree;
        var moved = false;

        react.HipShare = DeformMath.Ease(react.HipShare, react.Hips ? 1f : 0f, ref react.HipVelocity, dt, 0.4f);
        var hips = level * react.HipShare;
        var tilt = 0f;
        if (hips > 0f && BodyFrame.At(editor, "j_kosi", out var pivot))
        {
            // A leg that stands while the hips go with the strokes opens about its hip as the animation has that, and about the body's front as it is without the back's
            // lean behind the hips: so its foot is where it is with the hips still, and does not slide to and fro with them.
            var front = FrontStood(member, body);
            moved |= TurnBone(editor, "j_asi_a_l", front, ThighsOpen * rad * hips, StoodThrough(member, right: false));
            moved |= TurnBone(editor, "j_asi_a_r", front, -ThighsOpen * rad * hips, StoodThrough(member, right: true));

            var arm = react.Socket - pivot;
            var turn = Vector3.Cross(arm, react.Toward);
            var size = arm.Length() * react.Toward.Length();
            tilt = size > 1e-6f ? Math.Clamp(Vector3.Dot(turn, body.Side) / size * 2f, -1f, 1f) : 0f;
        }

        react.Tilt = DeformMath.Ease(react.Tilt, tilt, ref react.TiltVelocity, dt, 0.4f);
        moved |= TiltHips(editor, body.Side, HipTilt * rad * hips * react.Tilt);

        if (react.Shiver > 0f)
        {
            var t = react.ShiverTime;
            var shake = react.Shiver * DeformMath.SmoothStep(0f, 0.12f, t) * (1f - DeformMath.SmoothStep(0.25f, ShiverFor, t));
            var phase = 2f * MathF.PI * ShiverHertz * t;
            var spine = editor.Find("j_sebo_b").Valid ? "j_sebo_b" : "j_sebo_a";
            var upper = editor.Find("j_sebo_c").Valid ? "j_sebo_c" : spine;
            moved |= TurnBone(editor, upper, body.Up, ShiverTwist * rad * shake * MathF.Sin(phase));
            moved |= TurnBone(editor, upper, body.Side, ShiverNod * rad * shake * MathF.Sin(phase * 1.3f + 1f));
        }

        return moved;
    }

    /// <summary> Turns a bone and everything on it about the bone itself; or about where the bone is with <paramref name="stood"/> taken off it, as a leg that stood while its
    /// hips went so far turns about its hip as that was. </summary>
    private static bool TurnBone(PoseEditor editor, string name, Vector3 axis, float angle, Vector3 stood = default)
    {
        if (MathF.Abs(angle) < 1e-6f || axis.LengthSquared() < 1e-8f)
            return false;

        var bone = editor.Find(name);
        if (!bone.Valid || !editor.TryGet(bone, out var now))
            return false;

        var about = now.Pos - stood;
        editor.MoveSubtree(bone, about, about, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle), includeSelf: true, exclude: BoneRef.None);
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

        if (right.Valid && editor.IsDescendant(right.Partial, right.Index, hips.Index))
            editor.MoveSubtree(right, now.Pos, now.Pos, Quaternion.Conjugate(turn), includeSelf: true, exclude: BoneRef.None);
        return true;
    }
}
