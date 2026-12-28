using System;
using System.Numerics;

namespace Entwine.Deform;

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

    /// <summary> How fast the trembling goes, in turns a second: three, so it never repeats. </summary>
    private const float TrembleA = 3.7f, TrembleB = 5.3f, TrembleC = 6.9f, BreathHertz = 1.1f;

    /// <summary> Each frame, before anything is written: how much of its face and of its trembling a body shows. </summary>
    private void SettleFaceAndTremble(Member member, float blendTime, float dt)
    {
        var react = member.React;
        // Of an animation that stands still with nothing begun, nothing that is in is felt (SettleReactions): no face for it yet, and no trembling. A touch and a climax show as ever.
        var adult = AllowAdult && AutoReactions && !member.NoAdult;
        react.Knock *= MathF.Exp(-dt / KnockFelt);
        if (react.Knock < 0.01f)
            react.Knock = 0f;

        var expression = Expressions.During(member.Setup);
        var faceWant = !adult || member.InEmote || expression == null ? 0f
            : Math.Clamp(DeformMath.SmoothStep(0f, 0.8f, react.Entered) + 0.35f * react.Knock, 0f, 1f);
        SettleHeldFace(member, dt);
        var faceTime = member.InEmote ? MathF.Max(blendTime, ReactForEmote) : faceWant > react.Face ? FaceRise : FaceFall;
        react.Face = DeformMath.Ease(react.Face, faceWant, ref react.FaceVelocity, dt, faceTime);

        var exciteWant = !adult || member.InEmote || !member.Setup.Excited ? 0f
            : (Math.Clamp(react.Entered + 0.6f * react.Knock + 0.8f * member.Sensitive, 0f, 1f) + ClimaxExcite * ClimaxOf(member).Level) * Math.Clamp(member.Setup.ExcitedStrength, 0f, CharacterSetup.MaxExcitedStrength);
        var exciteTime = member.InEmote ? MathF.Max(blendTime, ReactForEmote) : exciteWant > react.Excite ? ExciteRise : ExciteFall;
        react.Excite = DeformMath.Ease(react.Excite, exciteWant, ref react.ExciteVelocity, dt, exciteTime);
        var rate = member.Climax.Rate > 0f ? member.Climax.Rate : 1f;
        react.ExciteTime = react.Excite > 0f ? react.ExciteTime + dt * rate : 0f;

        var pleasedWant = AutoReactions && member.Setup.Reacts && !member.NoAdult && !member.InEmote ? PleasedMost * MathF.Max(member.EarsFelt, member.TailFelt) : 0f;
        react.Pleased = DeformMath.Ease(react.Pleased, pleasedWant, ref react.PleasedVelocity, dt, member.InEmote ? MathF.Max(blendTime, ReactForEmote) : pleasedWant > react.Pleased ? FaceRise : FaceFall);
        SettleCumEyes(member, AllowAdult && !member.NoAdult, dt);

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

    /// <summary> How long an eye takes to shut when cum lands on it, and to open again. </summary>
    private const float CumEyeShuts = 0.08f, CumEyeOpens = 0.7f;

    /// <summary> An eye cum landed on shuts or squints at once, and opens again once its time is up. </summary>
    private static void SettleCumEyes(Member member, bool adult, float dt)
    {
        var react = member.React;
        for (var side = 0; side < 2; side++)
        {
            if (member.CumEyeFor[side] > 0f)
            {
                member.CumEyeFor[side] -= dt;
                if (member.CumEyeFor[side] <= 0f)
                    member.CumEye[side] = member.CumEyeFor[side] = 0f;
            }

            var want = adult ? Math.Clamp(member.CumEye[side], 0f, 1f) : 0f;
            ref var shown = ref react.CumEyeShown[side];
            shown = DeformMath.Ease(shown, want, ref react.CumEyeVelocity[side], dt, want > shown ? CumEyeShuts : CumEyeOpens);
            if (want <= 0f && shown < 1e-3f)
                shown = react.CumEyeVelocity[side] = 0f;
        }
    }

    /// <summary> An eye shut for cum on it: its upper lid down, its lower lid up, its brow down a little. </summary>
    private static readonly FaceMove[][] CumEyeMoves =
    [
        [new("j_f_mabup_01_l", new Vector3(0f, -0.0038f, 0f)), new("j_f_mabdn_01_l", new Vector3(0f, 0.0014f, 0f)), new("j_f_mayu_l", new Vector3(0f, -0.0010f, 0f))],
        [new("j_f_mabup_01_r", new Vector3(0f, -0.0038f, 0f)), new("j_f_mabdn_01_r", new Vector3(0f, 0.0014f, 0f)), new("j_f_mayu_r", new Vector3(0f, -0.0010f, 0f))],
    ];

    /// <summary> How far down an upper lid goes to shut its eye, in metres. </summary>
    private const float CumEyeLid = 0.0038f;

    /// <summary> How far an expression shown at <paramref name="level"/> brings each upper lid down (adds to <paramref name="left"/> and <paramref name="right"/>). </summary>
    private static void LidsDown(Expression expression, float level, ref float left, ref float right)
    {
        foreach (var move in expression.Moves)
        {
            if (!move.Bone.StartsWith("j_f_mabup_01_", StringComparison.Ordinal) || move.Move.Y >= 0f)
                continue;

            var down = -move.Move.Y * level;
            var side = move.Bone[^1];
            if (side is '}' or 'l')
                left += down;
            if (side is '}' or 'r')
                right += down;
        }
    }

    /// <summary> True while an eye is shut for cum on it, at all. </summary>
    private static bool CumEyesShow(Member member) => member.React.CumEyeShown[0] > 1e-4f || member.React.CumEyeShown[1] > 1e-4f;

    /// <summary> How long the face a character keeps on takes to come and to go. </summary>
    private const float HeldRise = 0.35f, HeldFall = 0.3f;

    /// <summary> The face a character keeps on: eased in, and out again before another one comes. </summary>
    private void SettleHeldFace(Member member, float dt)
    {
        var react = member.React;
        var asked = stepOn && member.Setup.Faces ? Expressions.Find(member.Setup.HeldFace) : null;
        if (asked is { Adult: true } && (!AllowAdult || member.NoAdult))
            asked = null;

        var id = asked?.Id ?? string.Empty;
        if (react.HeldShown != id && react.Held <= 0.02f)
        {
            (react.HeldShown, react.Held, react.HeldVelocity) = (id, 0f, 0f);
            if (asked != null)
                Note?.Invoke($"{member.Label} keeps a face on: {asked.Label} at {Math.Clamp(member.Setup.HeldFaceStrength, 0f, CharacterSetup.MaxFaceStrength) * 100f:F0} %");
        }

        var want = id.Length > 0 && react.HeldShown == id ? Math.Clamp(member.Setup.HeldFaceStrength, 0f, CharacterSetup.MaxFaceStrength) : 0f;
        react.Held = DeformMath.Ease(react.Held, want, ref react.HeldVelocity, dt, want > react.Held ? HeldRise : HeldFall);
        if (want <= 0f && react.Held < 1e-3f)
            react.Held = react.HeldVelocity = 0f;
    }

    /// <summary> The face's own bones as the chosen expression has them, as far as it shows. </summary>
    private static bool WriteFace(Member member, PoseEditor editor, in BodyFrame body)
    {
        var peak = Math.Clamp(member.React.Peak, 0f, 1f);
        var face = BodyFrame.OfFace(editor, body);
        var moved = false;

        var mouth = 1f - MouthShown(member);
        var entered = Math.Clamp(member.React.Face, 0f, 1f);
        var (lidL, lidR) = (0f, 0f);
        // A kiss puts the lips out and shuts the eyes; a face that is kept on gives way to it.
        var kiss = Math.Clamp(member.KissFace, 0f, 1f) * (1f - peak) * (1f - entered);
        if (kiss > 1e-4f)
            moved |= WriteExpression(editor, face, Expressions.Kiss, kiss, mouth);

        // The eyes close a little in a kiss, also with something in: the face for that keeps its brows and its mouth, and leaves the lids alone.
        var eyes = member.Setup.KissEyes ? Math.Clamp(member.KissEyes, 0f, 1f) * (1f - peak) : 0f;
        if (eyes > 1e-4f)
        {
            // Shut by turning the lids, as far as the game's shut-eyes face has not taken them over: an eye cum landed on has nothing left to shut.
            moved |= ShutEyes(editor, face, eyes * member.KissEyesBones, KissEyesShare);
            (lidL, lidR) = (lidL + CumEyeLid * eyes, lidR + CumEyeLid * eyes);
        }

        // Other faces would open the mouth and push lids that are shut further: they wait for the kiss.
        kiss = MathF.Max(kiss, eyes);
        // Worn out after a climax it has no face to keep up, and none for what is still in.
        var spent = SpentFace(member) * (1f - kiss);
        var kept = member.React.Held * (1f - peak) * (1f - entered) * (1f - kiss) * (1f - spent);
        if (kept > 1e-4f && Expressions.Find(member.React.HeldShown) is { } held)
        {
            moved |= WriteExpression(editor, face, held, kept, mouth);
            LidsDown(held, kept, ref lidL, ref lidR);
        }

        var strength = Math.Clamp(member.Setup.ExpressionStrength, 0f, CharacterSetup.MaxFaceStrength);
        var during = member.React.Face * strength * (1f - peak) * (1f - spent);
        if (Expressions.During(member.Setup) is { } expression && during > 1e-4f)
        {
            moved |= WriteExpression(editor, face, expression, during, mouth, 1f - eyes);
            LidsDown(expression, during * (1f - eyes), ref lidL, ref lidR);
        }

        if (spent > 1e-4f)
        {
            var open = mouth * (1f - Math.Clamp(member.React.MouthHeld, 0f, 1f));
            moved |= WriteExpression(editor, face, Expressions.Spent, spent, open, 1f - eyes);
            LidsDown(Expressions.Spent, spent * (1f - eyes), ref lidL, ref lidR);
            moved |= WriteExpression(editor, face, Expressions.Huff, spent * member.React.Breath.Mouth, open);
        }

        var pleased = member.React.Pleased * (1f - peak) * (1f - entered) * (1f - Math.Clamp(member.React.Held, 0f, 1f)) * (1f - kiss) * (1f - spent);
        if (pleased > 1e-4f && Expressions.Find(Expressions.Pleased) is { } smile)
        {
            moved |= WriteExpression(editor, face, smile, pleased, mouth);
            LidsDown(smile, pleased, ref lidL, ref lidR);
        }

        if (peak > 1e-4f)
        {
            var busy = false;
            foreach (var socket in member.Sockets)
                busy |= socket.Setup.Template == PartTemplates.Mouth && socket.Enter.Open * socket.Enter.DriveMix * socket.Weight > 1e-4f;
            var climax = member.React.PeakGives ? Expressions.PeakGiving : Expressions.PeakTaking;
            moved |= WriteExpression(editor, face, climax, peak, busy ? 0f : mouth);
            LidsDown(climax, peak, ref lidL, ref lidR);
        }

        // An eye cum landed on: shut only as far as the faces above have not shut it already, so the lid never goes past shut.
        for (var side = 0; side < 2; side++)
        {
            var left = Math.Clamp(1f - (side == 0 ? lidL : lidR) / CumEyeLid, 0f, 1f);
            var shut = member.React.CumEyeShown[side] * left;
            if (shut <= 1e-4f)
                continue;

            foreach (var move in CumEyeMoves[side])
                moved |= FaceBone(editor, face, move.Bone, move, shut, side == 0 ? 1f : -1f);
        }

        return moved;
    }

    /// <summary> One expression's bones, as far as it shows. </summary>
    private static bool WriteExpression(PoseEditor editor, in BodyFrame face, Expression expression, float level, float mouth, float lids = 1f)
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

            // Lids a kiss has shut are not pushed further: they would go past each other.
            if (lids < 1f && move.Bone.StartsWith("j_f_mab", StringComparison.Ordinal))
            {
                if (lids <= 0f)
                    continue;
                by *= lids;
            }

            if (move is { Left: { } left, Right: { } right })
            {
                moved |= FaceBone(editor, face, left, move, by, 1f);
                moved |= FaceBone(editor, face, right, move, by, -1f);
            }
            else
            {
                moved |= FaceBone(editor, face, move.Bone, move, by, 1f);
            }
        }

        return moved;
    }

    /// <summary> One face bone, with what hangs on it: moved and turned in the face's own directions, the right side mirrored. </summary>
    private static bool FaceBone(PoseEditor editor, in BodyFrame face, string name, in FaceMove move, float shown, float mirror)
    {
        var bone = editor.Find(name);
        if (!bone.Valid || !editor.TryGet(bone, out var now))
            return false;

        var level = move.At(shown);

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

    /// <summary> How much of the pleased face a hand at the ears or the tail brings, at the most. </summary>
    private const float PleasedMost = 0.7f;

    /// <summary> Ears with a hand at them: how far they fold back, and how far they flick as a pet lands, in degrees; how fast they flick, in turns a second, and for how long, in seconds. </summary>
    public const float EarFold = 5f, EarFlick = 9f, EarHertz = 7f, EarFlickFor = 0.45f;

    /// <summary> A tail with a hand at it: how far each of its bones sways, in degrees, how fast, in turns a second, and how far it lifts as a pet lands. </summary>
    public const float TailSway = 2.2f, TailHertz = 1.5f, TailLift = 2.5f;

    private static readonly string[] EarBones = ["j_mimi_l", "j_mimi_r"], TailBones = ["n_sippo_a", "n_sippo_b", "n_sippo_c", "n_sippo_d", "n_sippo_e"];

    /// <summary> Ears and a tail with a hand at them, or glad: the ears fold back a little, flick as a pet lands and twitch now and then; the tail sways and wags. </summary>
    private static bool EarsAndTail(Member member, PoseEditor editor, in BodyFrame body, bool felt = true)
    {
        const float rad = DeformMath.RadiansPerDegree;
        static float Flick(float since) => since < EarFlickFor ? MathF.Sin(2f * MathF.PI * EarHertz * since) * (1f - DeformMath.SmoothStep(0f, EarFlickFor, since)) : 0f;

        var (earsFelt, tailFelt, glad) = (felt ? member.EarsFelt : 0f, felt ? member.TailFelt : 0f, member.Glad);
        var moved = false;
        if (earsFelt > 0f || glad > 0f)
        {
            var fold = MathF.Max(EarFold * earsFelt, GladEarFold * glad);
            var (flick, twitch) = (EarFlick * earsFelt * Flick(member.EarsSince), GladEarTwitch * glad * Flick(member.EarsTwitched));
            for (var side = 0; side < EarBones.Length; side++)
            {
                var mirror = side == 0 ? 1f : -1f;
                var share = member.EarsWhich == 2 || member.EarsWhich == side ? 1f : 0.2f;
                moved |= TurnBone(editor, EarBones[side], body.Side, fold * rad);
                moved |= TurnBone(editor, EarBones[side], body.Front, mirror * (flick + twitch * share) * rad);
            }
        }

        if (tailFelt > 0f || glad > 0f)
        {
            var held = member.GrabbedLevel > 0f ? 0.4f : 1f;
            var lift = TailLift * tailFelt * held * (member.TailSince < 0.6f ? MathF.Sin(MathF.PI * member.TailSince / 0.6f) : 0f) + WagLift * glad * held * Math.Clamp(member.React.Peak, 0f, 1f);
            for (var k = 0; k < TailBones.Length; k++)
            {
                var sway = TailSway * tailFelt * MathF.Sin(2f * MathF.PI * TailHertz * member.TailClock - 0.6f * k) + WagSway * glad * MathF.Sin(2f * MathF.PI * member.WagTurns - 0.6f * k);
                moved |= TurnBone(editor, TailBones[k], body.Up, sway * held * rad);
                moved |= TurnBone(editor, TailBones[k], body.Side, -lift * rad);
            }
        }

        return moved;
    }

    /// <summary> A small quick tremble of the thighs, hips, belly and hands, and a deeper breath, as far as it is excited. </summary>
    private static bool Tremble(Member member, PoseEditor editor, in BodyFrame body)
    {
        var react = member.React;
        var level = react.Excite;
        var t = react.ExciteTime;
        const float rad = DeformMath.RadiansPerDegree;

        float Shake(float k) => 0.5f * MathF.Sin(2f * MathF.PI * TrembleA * t + k) + 0.3f * MathF.Sin(2f * MathF.PI * TrembleB * t + 1.7f * k) + 0.2f * MathF.Sin(2f * MathF.PI * TrembleC * t + 2.9f * k);

        var moved = false;
        var front = FrontStood(member, body);
        moved |= TurnBone(editor, "j_asi_a_l", front, ThighTremble * rad * level * Shake(1f), StoodThrough(member, right: false));
        moved |= TurnBone(editor, "j_asi_a_r", front, ThighTremble * rad * level * Shake(2.3f), StoodThrough(member, right: true));
        moved |= TiltHips(editor, body.Side, HipTremble * rad * level * Shake(3.1f));
        moved |= TurnBone(editor, "j_te_l", body.Side, HandTremble * rad * level * Shake(4.2f));
        moved |= TurnBone(editor, "j_te_r", body.Side, HandTremble * rad * level * Shake(5.6f));

        var spine = editor.Find("j_sebo_b").Valid ? "j_sebo_b" : "j_sebo_a";
        // Worn out after a climax it has a breath of its own (Pant), and none that goes like a clock on top of it.
        moved |= TurnBone(editor, spine, body.Side, -BreathTurn * rad * level * (1f - SpentShown(member)) * (0.5f + 0.5f * MathF.Sin(2f * MathF.PI * BreathHertz * t)));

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
