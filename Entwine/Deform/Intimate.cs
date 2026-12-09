using System;
using System.Numerics;

namespace Entwine.Deform;

// Two more things a body does by itself while something is in it, each as its setup says: its face takes on an
// expression (Expressions.cs), more the deeper and on a knock at the base; and an excited body trembles a little, in
// its thighs, hips, belly and hands and in its breath, more the deeper, the quicker and the harder, and while a hand
// is at one of its places for adults. Small moves on top of the animation, eased in and out, gone while a one-off emote
// plays, as the reactions are. Only ever its own bones, on each screen.
internal sealed partial class LinkEngine
{
    /// <summary> How long the face takes to come and to go again, in seconds. </summary>
    private const float FaceRise = 0.5f, FaceFall = 1.2f;

    /// <summary> How long the trembling takes to come and to go again, in seconds. </summary>
    private const float ExciteRise = 0.5f, ExciteFall = 1.4f;

    /// <summary> How long a knock is felt, in seconds. </summary>
    private const float KnockFelt = 0.35f;

    /// <summary> At full trembling, in degrees: the thighs, the hips, the hands, and the breath that goes deeper; and the belly's skin, in metres. </summary>
    public const float ThighTremble = 0.3f, HipTremble = 0.2f, HandTremble = 0.9f, BreathTurn = 1.2f, BellyTremble = 0.0008f;

    /// <summary> How fast the trembling goes, in turns a second: three, so it never repeats. And how fast the breath goes. </summary>
    private const float TrembleA = 3.7f, TrembleB = 5.3f, TrembleC = 6.9f, BreathHertz = 1.1f;

    /// <summary> Each frame, before anything is written: how much of its face and of its trembling a body shows. </summary>
    private void SettleFaceAndTremble(Member member, float blendTime, float dt)
    {
        var react = member.React;
        var adult = AllowAdult && AutoReactions && !member.NoAdult;
        react.Knock *= MathF.Exp(-dt / KnockFelt);
        if (react.Knock < 0.01f)
            react.Knock = 0f;

        var expression = Expressions.Find(member.Setup.Expression);
        var faceWant = !adult || member.InEmote || expression == null ? 0f
            : Math.Clamp(DeformMath.SmoothStep(0f, 0.8f, react.Entered) + 0.35f * react.Knock, 0f, 1f);
        var faceTime = member.InEmote ? MathF.Max(blendTime, ReactForEmote) : faceWant > react.Face ? FaceRise : FaceFall;
        react.Face = DeformMath.Ease(react.Face, faceWant, ref react.FaceVelocity, dt, faceTime);

        var exciteWant = !adult || member.InEmote || !member.Setup.Excited ? 0f
            : (Math.Clamp(react.Entered + 0.6f * react.Knock + 0.8f * member.Sensitive, 0f, 1f) + ClimaxExcite * ClimaxOf(member).Level) * Math.Clamp(member.Setup.ExcitedStrength, 0f, CharacterSetup.MaxExcitedStrength);
        var exciteTime = member.InEmote ? MathF.Max(blendTime, ReactForEmote) : exciteWant > react.Excite ? ExciteRise : ExciteFall;
        react.Excite = DeformMath.Ease(react.Excite, exciteWant, ref react.ExciteVelocity, dt, exciteTime);
        // In intimate mode the trembling and its breath go a little slower or faster with the pace picked.
        var rate = member.Climax.Rate > 0f ? member.Climax.Rate : 1f;
        react.ExciteTime = react.Excite > 0f ? react.ExciteTime + dt * rate : 0f;

        if (react.Face > 0.05f && !react.FaceNoted && expression != null)
        {
            react.FaceNoted = true;
            Note?.Invoke($"{member.Label} makes a face: {expression.Label}");
        }
        else if (react.Face <= 0f)
        {
            react.FaceNoted = false;
        }

        if (react.Excite > 0.05f && !react.ExciteNoted)
        {
            react.ExciteNoted = true;
            Note?.Invoke($"{member.Label} trembles, excited");
        }
        else if (react.Excite <= 0f)
        {
            react.ExciteNoted = false;
        }
    }

    /// <summary> The face's own bones as the chosen expression has them, as far as it shows. </summary>
    private static bool WriteFace(Member member, PoseEditor editor, in BodyFrame body)
    {
        // The face of a climax takes over from the one chosen as far as it shows, so the two never add up to more
        // than a face can do (lids past shut).
        var peak = Math.Clamp(member.React.Peak, 0f, 1f);
        var face = BodyFrame.OfFace(editor, body);
        var moved = false;

        // A plug in the mouth: the mouth face has the jaw and the lips as far as it shows, these faces only the rest of
        // them (see MouthFace.cs for which part of the face is whose).
        var mouth = 1f - MouthShown(member);
        if (Expressions.Find(member.Setup.Expression) is { } expression && member.React.Face * (1f - peak) > 1e-4f)
            moved |= WriteExpression(editor, face, expression, member.React.Face * (1f - peak), mouth);

        if (peak > 1e-4f)
        {
            // A mouth with something in it keeps its jaw and lips as the plug has them.
            var busy = false;
            foreach (var socket in member.Sockets)
                busy |= socket.Setup.Template == PartTemplates.Mouth && socket.Enter.Open * socket.Enter.DriveMix * socket.Weight > 1e-4f;
            moved |= WriteExpression(editor, face, member.React.PeakGives ? Expressions.PeakGiving : Expressions.PeakTaking, peak, busy ? 0f : mouth);
        }

        return moved;
    }

    /// <summary>
    /// One expression's bones, as far as it shows. <paramref name="mouth"/>: how much of it the jaw, lips and tongue take
    /// (see <see cref="IsMouthBone"/>), 1 for all of it, 0 to leave them alone.
    /// </summary>
    private static bool WriteExpression(PoseEditor editor, in BodyFrame face, Expression expression, float level, float mouth)
    {
        var moved = false;
        foreach (var move in expression.Moves)
        {
            var by = level;
            if (mouth < 1f && IsMouthBone(move.Bone))
            {
                if (mouth <= 0f)
                    continue;
                by *= mouth;
            }

            if (move.Bone.Contains("{s}", StringComparison.Ordinal))
            {
                moved |= FaceBone(editor, face, move.Bone.Replace("{s}", "l", StringComparison.Ordinal), move, by, 1f);
                moved |= FaceBone(editor, face, move.Bone.Replace("{s}", "r", StringComparison.Ordinal), move, by, -1f);
            }
            else
            {
                moved |= FaceBone(editor, face, move.Bone, move, by, 1f);
            }
        }

        return moved;
    }

    /// <summary> One face bone, with what hangs on it: moved and turned in the face's own directions, the right side mirrored. </summary>
    private static bool FaceBone(PoseEditor editor, in BodyFrame face, string name, in FaceMove move, float level, float mirror)
    {
        var bone = editor.Find(name);
        if (!bone.Valid || !editor.TryGet(bone, out var now))
            return false;

        var offset = (face.Side * (move.Move.X * mirror) + face.Up * move.Move.Y + face.Front * move.Move.Z) * level;
        var turn = Quaternion.Identity;
        if (move.Turn != 0f)
        {
            var axis = move.Axis switch { FaceAxis.Up => face.Up, FaceAxis.Front => face.Front, _ => face.Side };
            var angle = move.Turn * DeformMath.RadiansPerDegree * level * (move.Axis == FaceAxis.Side ? 1f : mirror);
            turn = Quaternion.CreateFromAxisAngle(axis, angle);
        }

        if (offset.LengthSquared() < 1e-14f && turn == Quaternion.Identity)
            return false;

        editor.MoveSubtree(bone, now.Pos, now.Pos + offset, turn, includeSelf: true, exclude: BoneRef.None);
        return true;
    }

    /// <summary> A small quick tremble of the thighs, hips, belly and hands, and a deeper breath, as far as it is excited. </summary>
    private static bool Tremble(Member member, PoseEditor editor, in BodyFrame body)
    {
        var react = member.React;
        var level = react.Excite;
        var t = react.ExciteTime;
        const float rad = DeformMath.RadiansPerDegree;

        // Three slow-ish waves that never line up, each bone at its own place in them: a shake, not a buzz.
        float Shake(float k) => 0.5f * MathF.Sin(2f * MathF.PI * TrembleA * t + k) + 0.3f * MathF.Sin(2f * MathF.PI * TrembleB * t + 1.7f * k) + 0.2f * MathF.Sin(2f * MathF.PI * TrembleC * t + 2.9f * k);

        var moved = false;
        moved |= TurnBone(editor, "j_asi_a_l", body.Front, ThighTremble * rad * level * Shake(1f));
        moved |= TurnBone(editor, "j_asi_a_r", body.Front, ThighTremble * rad * level * Shake(2.3f));
        moved |= TiltHips(editor, body.Side, HipTremble * rad * level * Shake(3.1f));
        moved |= TurnBone(editor, "j_te_l", body.Side, HandTremble * rad * level * Shake(4.2f));
        moved |= TurnBone(editor, "j_te_r", body.Side, HandTremble * rad * level * Shake(5.6f));

        // A deeper, quicker breath: the chest rises and falls.
        var spine = editor.Find("j_sebo_b").Valid ? "j_sebo_b" : "j_sebo_a";
        moved |= TurnBone(editor, spine, body.Side, -BreathTurn * rad * level * (0.5f + 0.5f * MathF.Sin(2f * MathF.PI * BreathHertz * t)));

        // The belly quivers: its bones carry little of its skin, so they go as much further.
        foreach (var name in BellyBones)
        {
            var bone = editor.Find(name);
            if (!bone.Valid || !editor.TryGet(bone, out var now))
                continue;

            var carry = CarryOf(member, name, BellyCarry, BellyCarryLeast);
            var moved1 = new Xform(now.Pos + body.Front * (BellyTremble * level * Shake(6.4f) / carry), now.Rot, now.Scale);
            if (!PoseEditor.CanWrite(moved1))
                continue;

            editor.Set(bone, moved1);
            moved = true;
        }

        return moved;
    }
}
