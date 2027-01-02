using System;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary> Puts a movement on one body, bone by bone, before anything else moves a bone. Nothing snaps: how the body was shown is kept
/// as a difference to the new movement, and that fades out. So a change halfway through another change needs nothing special. </summary>
internal sealed partial class AnimPose
{
    /// <summary> How long the body takes from one movement to the next, in seconds. </summary>
    public const float BlendSeconds = 0.4f;

    /// <summary> A body that was not there for longer than this comes back in the middle of what it does by then, without a way there. </summary>
    private const float Away = 0.25f;

    /// <summary> How far the hips get in the usual time, in metres. </summary>
    private const float FarOff = 0.8f;

    /// <summary> How far a bone may be from its rest in the game's pose, in metres, and still be so because the body is made that way. </summary>
    private const float MostOwn = 0.03f;

    /// <summary> How long it takes for another one to be believed, in seconds. </summary>
    private const float OwnSeconds = 2f;

    private static readonly int Sent = BoneMotion.Known.Length;

    /// <summary> Every bone that is laid: those a movement can name, and after them the helpers of the elbows and wrists. A bone comes after the one it hangs on. </summary>
    private static readonly string[] Names = [.. BoneMotion.Known, "n_hhiji_l", "n_hhiji_r", "n_hte_l", "n_hte_r"];

    private static readonly int Hips = Known("n_hara"), Seat = Known("j_kosi"), ElbowL = Known("j_ude_b_l"), ElbowR = Known("j_ude_b_r"), HandL = Known("j_te_l"), HandR = Known("j_te_r");

    /// <summary> The bones of the two legs in <see cref="Names"/>, thigh to toes. </summary>
    private static readonly int[][] Legs = [Leg("_l"), Leg("_r")];

    /// <summary> The bones whose place in the game's pose may be the body's own, as Customize+ makes it: animations hardly ever shift them. The trunk, the arms' first bones
    /// and those only bodies for adults have are shifted by many, so there it says nothing about the body. </summary>
    private static readonly bool[] KeepsOwn = MakeKeepsOwn();

    /// <summary> The four fingers of each hand, three bones each from the knuckle to the end. </summary>
    private static readonly int[][] Fingers = [Fingered("_l"), Fingered("_r")];

    /// <summary> What hangs on the hips, each from the bone it begins with: the tail, and the panels of a skirt with the thigh under each and which side of it they are on (<see cref="Hangs.OnThigh"/>). </summary>
    private static readonly int[] Tail = [Known("n_sippo_a"), Known("n_sippo_b"), Known("n_sippo_c"), Known("n_sippo_d"), Known("n_sippo_e")];
    private static readonly (int[] Bones, int Thigh, int Side)[] Panels =
        [Panel("f", "_l", 1), Panel("s", "_l", 0), Panel("b", "_l", -1), Panel("f", "_r", 1), Panel("s", "_r", 0), Panel("b", "_r", -1)];

    private static int Known(string bone) => Array.IndexOf(Names, bone);

    private static int[] Leg(string side) => [Known("j_asi_a" + side), Known("j_asi_b" + side), Known("j_asi_c" + side), Known("j_asi_d" + side), Known("j_asi_e" + side)];

    private static int[] Fingered(string side)
    {
        var bones = new int[12];
        for (var k = 0; k < bones.Length; k++)
            bones[k] = Known((k % 3 < 2 ? "j_" : "iv_") + new[] { "hito", "naka", "kusu", "ko" }[k / 3] + "_" + "abc"[k % 3] + side);
        return bones;
    }

    private static (int[], int, int) Panel(string panel, string side, int which)
        => ([Known("j_sk_" + panel + "_a" + side), Known("j_sk_" + panel + "_b" + side), Known("j_sk_" + panel + "_c" + side)], Known("j_asi_a" + side), which);

    private static bool[] MakeKeepsOwn()
    {
        var keeps = new bool[Names.Length];
        for (var i = 0; i < keeps.Length; i++)
            keeps[i] = (i < BoneMotion.FirstAdult || i >= Sent) && !Names[i].StartsWith("j_sebo") && !Names[i].StartsWith("j_sako") && !Names[i].StartsWith("j_ude_a") && Names[i] is not ("n_hara" or "j_kosi");
        return keeps;
    }

    // The body: where its bones are in the main skeleton, and how they are at rest. Holds for one skeleton.
    private PoseEditor? boundTo;
    private int boundRig = -1;
    private readonly BoneRef[] bones = new BoneRef[Names.Length];
    private readonly Xform[] rest = new Xform[Names.Length];
    private Quaternion seatAtRest = Quaternion.Identity;

    private readonly Vector3[] own = new Vector3[Names.Length];
    private bool ownKnown;
    private float passed;

    /// <summary> What a posing tool (LivePose, Brio) has otherwise on the body, against the bone each hangs on: it goes on top of the movement, as it does on top of the game's own animations. </summary>
    private readonly Quaternion[] editTurn = new Quaternion[Names.Length];
    private readonly Vector3[] editShift = new Vector3[Names.Length];
    private readonly bool[] edited = new bool[Names.Length];
    private int unseenEdits;

    /// <summary> For how many frames what a tool changed stays when it was not seen in them. </summary>
    private const int EditsKeep = 10;

    /// <summary> How many bones a posing tool has otherwise on this body, and the furthest turned of them with how far, in degrees; for the log. </summary>
    public (int Count, string Most, float Degrees) Edits { get; private set; }

    // This frame.
    private readonly Xform[] game = new Xform[Names.Length], target = new Xform[Names.Length];
    private readonly bool[] here = new bool[Names.Length], named = new bool[Names.Length], unsaid = new bool[Names.Length];
    private readonly BoneTurn[] turns = new BoneTurn[BoneMotion.Known.Length];
    private readonly LaidBone[] laying = new LaidBone[Names.Length], lending = new LaidBone[Names.Length];

    // What was shown last, and what is left of the way from before.
    private readonly Xform[] shown = new Xform[Names.Length], put = new Xform[Names.Length];
    private readonly bool[] wasShown = new bool[Names.Length];
    private readonly Vector3[] leftTurn = new Vector3[Names.Length], leftAt = new Vector3[Names.Length], leftSize = new Vector3[Names.Length];
    private float leftLow;

    /// <summary> How much the body is held to what a body does (<see cref="Hold"/>), 0 to 1: the game's own pose is not, nor a skirt that the movement has something to say of. </summary>
    private float held, skirtHeld;
    private bool skirtSaid;

    /// <summary> How the tail and each panel of the skirt lie on the floor. </summary>
    private readonly FloorChain tailLies = new(Tail);
    private readonly FloorChain[] panelsLie = Array.ConvertAll(Panels, p => new FloorChain(p.Bones));
    private float age = BlendSeconds, over = BlendSeconds, gone = float.MaxValue;
    private bool changes;
    private FittedMotion? motion;

    private readonly int[] knownOf = new int[BoneMotion.Known.Length];

    /// <summary> What it plays; null for nothing, also on the way back to the game's own pose. </summary>
    public FittedMotion? Motion => motion;

    /// <summary> The body is shown in something else than the game's own pose, or is about to be. </summary>
    public bool Shows => motion != null || changes || age < over;

    /// <summary> How much of the way to what it plays the body has gone, or back to the game's own pose: 0 to 1. </summary>
    public float Come => over <= 0f ? 1f : 1f - Left(age / over);

    /// <summary> From the next frame on the body does this, or what the game has it do (null). Called again with the same one it goes there anew, as when a movement that does not go
    /// round is over and begins again. </summary>
    public void Play(FittedMotion? next, float blend = BlendSeconds)
    {
        // Said again while it is on its way back, or there: it goes on with that.
        if (next == null && motion == null)
            return;

        if (next != null && !ReferenceEquals(next, motion))
        {
            for (var i = 0; i < next.Motion.Count; i++)
                knownOf[i] = Array.IndexOf(BoneMotion.Known, next.Motion.Bone(i));
        }

        motion = next;
        changes = true;
        over = blend;
    }

    /// <summary> Forgets everything, at once: the body is let go of, or the game took it away. </summary>
    public void Drop()
    {
        (motion, changes, age, over, gone) = (null, false, BlendSeconds, BlendSeconds, float.MaxValue);
        boundTo = null;
        Unseen();
    }

    /// <summary> Time goes by, whether the body is there or not. Once a frame, before <see cref="Lay"/>. </summary>
    public void Pass(float dt)
    {
        gone = MathF.Min(gone + dt, 1e6f);
        passed += dt;

        // Nobody sees the way back of a body that is not there: it is over, or its place would be taken for good.
        if (motion == null && gone > Away)
            (changes, age) = (false, over);
        if (!changes)
            age = MathF.Min(age + dt, over);
        if (Shows)
            return;

        // All the way back.
        Unseen();
    }

    /// <summary> Nothing of it is on the body any more: the next one starts from the game's own pose. </summary>
    private void Unseen()
    {
        Array.Clear(wasShown);
        (ownKnown, held, skirtHeld, strides, Walks) = (false, 0f, 0f, 0f, 0f);
        Rise();
    }

    /// <summary> Nobody saw how the tail and the skirt lay on the floor before. </summary>
    private void Rise()
    {
        tailLies.Forget();
        foreach (var panel in panelsLie)
            panel.Forget();
    }

    /// <summary> What is left of a difference, 1 to 0, when so much of the time is over: leaves softly and comes in softly. </summary>
    private static float Left(float part)
    {
        var u = Math.Clamp(part, 0f, 1f);
        return 1f - u * u * (3f - 2f * u);
    }

    /// <summary> Lays the movement on the body at a moment of it, right after the editor began. False when nothing was laid. "apart" is what the user set by hand,
    /// "slide" how much further off it is drawn for now, "was" the moment before, when it goes on from another movement without a stop, and "steps" those of whoever walks. </summary>
    public bool Lay(PoseEditor editor, float time, in LineUpOffset apart = default, Vector3 slide = default, float was = float.NaN, Strides? steps = null)
    {
        if (!Shows || !editor.Ready || !Bind(editor))
            return false;

        ReadGame(editor);
        SeeEdits(editor);
        SeeOwn();
        var flows = changes && gone <= Away && motion != null && float.IsFinite(was);
        if (flows)
        {
            Aim(was, apart, editor.RootScale.Y);
            Leave();
            changes = false;
        }

        Aim(time, apart, editor.RootScale.Y);

        // In the world it is said, and the hips are in the body's own space: turned back by how the body is drawn, and as many times smaller as that is large.
        if (motion != null && slide != Vector3.Zero && editor.RootScale.Y > 0.01f)
            target[Hips].Pos += Vector3.Transform(slide, Quaternion.Conjugate(editor.RootRotation)) / editor.RootScale.Y;

        // One that was away while something changed is drawn anew: nobody saw where it was before.
        if (changes && gone > Away && wasShown[Hips])
            age = over;
        else if (changes)
            Leave();
        var since = gone;
        if (since > Away)
            Rise();
        (changes, gone) = (false, 0f);

        var left = over > 0f ? Left(age / over) : 0f;
        if (motion == null && left <= 0f)
            return false;

        Mix(left);
        held = motion != null ? MathF.Max(held, 1f - left) : MathF.Min(held, left);
        skirtHeld = motion != null && !skirtSaid ? MathF.Max(skirtHeld, 1f - left) : MathF.Min(skirtHeld, left);
        shown.CopyTo(put, 0);
        Walk(steps, held, left > 0f, since, editor.RootScale.Y);
        Swing(editor, held);
        Hold(held, skirtHeld, since);
        var count = 0;
        for (var i = 0; i < Names.Length; i++)
        {
            // What nothing is said about hangs as the game has it, which is just what the editor does with it.
            if (!here[i] || !wasShown[i])
                continue;

            lending[count] = laying[count] = new LaidBone { Index = bones[i].Index, Turn = put[i].Rot, At = put[i].Pos, Size = put[i].Scale };
            if (i >= BoneMotion.FirstHanging && i < Sent)
            {
                ref readonly var hung = ref unswung[i - BoneMotion.FirstHanging];
                (lending[count].Turn, lending[count].At) = (hung.Rot, hung.Pos);
            }
            else if (edited[i])
            {
                (lending[count].Turn, lending[count].At) = (WithoutEdit(i, left), put[i].Pos - editShift[i]);
            }

            count++;
        }

        editor.WillLend(lending.AsSpan(0, count));
        return editor.Lay(laying.AsSpan(0, count));
    }

    /// <summary> How a bone is turned without what a posing tool did to it: the tool does that again in the step this is lent to, and would do it twice. </summary>
    private Quaternion WithoutEdit(int i, float left)
    {
        var way = left > 0f ? Exp(leftTurn[i] * left) : Quaternion.Identity;
        var plain = shown[i].Rot * Quaternion.Conjugate(way) * Quaternion.Conjugate(editTurn[i]) * way;
        return Quaternion.Normalize(plain * Quaternion.Conjugate(shown[i].Rot) * put[i].Rot);
    }

    /// <summary> Puts on the tail and the skirt what the game's physics did to them by the pose it was lent: by so much. It is lent them without that, or it would add up.
    /// Hair, breasts and all else the movement has nothing to say of hang as the game has them anyway. </summary>
    private void Swing(PoseEditor editor, float share)
    {
        for (var i = BoneMotion.FirstHanging; i < Sent; i++)
        {
            unswung[i - BoneMotion.FirstHanging] = put[i];
            if (!here[i] || !wasShown[i] || !editor.TryGetSwing(bones[i], out var turn, out var shift))
                continue;
            put[i].Pos += shift * share;
            put[i].Rot = Quaternion.Normalize(put[i].Rot * Quaternion.Slerp(Quaternion.Identity, turn, share));
        }
    }

    private readonly Xform[] unswung = new Xform[Sent - BoneMotion.FirstHanging];

    /// <summary> Finds the bones on this body, once for each skeleton it has. </summary>
    private bool Bind(PoseEditor editor)
    {
        if (ReferenceEquals(boundTo, editor) && boundRig == editor.Rigs)
            return true;

        for (var i = 0; i < Names.Length; i++)
        {
            bones[i] = editor.Find(Names[i]);
            here[i] = bones[i].Valid && bones[i].Partial == 0 && editor.ParentOf(bones[i]).Valid && editor.TryGetRestLocal(bones[i], out rest[i]);
            if (here[i])
                rest[i].Rot = Quaternion.Normalize(rest[i].Rot);
        }

        seatAtRest = here[Hips] && here[Seat] ? Quaternion.Normalize(rest[Hips].Rot * rest[Seat].Rot) : Quaternion.Identity;
        BindLegs();
        (boundTo, boundRig, ownKnown) = (editor, editor.Rigs, false);
        ForgetEdits();
        Rise();
        return here[Hips] || Unbind();
    }

    /// <summary> The bones of a body as it stands there now, for making a movement to measure for it: its main skeleton, by the model of the body (801 for c0801). Null while it has none.
    /// Makes new things: once, when something begins. </summary>
    public static ClipBody? BonesOf(PoseEditor editor, int model) => BonesOf(editor, model, 0) is { } body && body.IndexOf("j_kosi") >= 0 ? body : null;

    /// <summary> The bones of the face a body is drawn with, and which of its skeletons they are in; null for a body without one that moves. </summary>
    public static (ClipBody Bones, int Partial)? FaceOf(PoseEditor editor)
        => editor.Find(FacePose.Known) is { Valid: true, Partial: > 0 and var partial } && BonesOf(editor, 0, partial) is { } face ? (face, partial) : null;

    private static ClipBody? BonesOf(PoseEditor editor, int model, int partial)
    {
        var count = editor.BonesIn(partial);
        if (count == 0)
            return null;

        var body = new ClipBody { Model = model, Names = new string[count], Parents = new int[count], Rest = new Cum.QsTransform[count] };
        for (var i = 0; i < count; i++)
        {
            var bone = new BoneRef(partial, i);
            body.Names[i] = editor.NameOf(bone, out body.Parents[i]);
            if (partial > 0 && body.Parents[i] >= i || !editor.TryGetRestLocal(bone, out var rest))
                return null;
            body.Rest[i] = new Cum.QsTransform(new Vector4(rest.Pos, 0f), rest.Rot, new Vector4(rest.Scale, 1f));
        }

        return body;
    }

    /// <summary> How a body is made besides its bones at rest, as it is drawn now: what Customize+ and the sliders do to each bone.
    /// What a movement does is left out: it shifts the trunk and the arms. </summary>
    public static Portraits.BodyBuild BuildOf(PoseEditor editor, ClipBody bones)
    {
        var (sizes, shifts) = (new Vector3[bones.Names.Length], new Vector3[bones.Names.Length]);
        for (var i = 0; i < sizes.Length; i++)
        {
            sizes[i] = Vector3.One;
            if (!editor.TryGetLocal(new BoneRef(0, i), out var now))
                continue;

            // The helpers of elbows and wrists follow the arm.
            var name = bones.Names[i];
            if (!name.StartsWith("n_h", StringComparison.Ordinal) || name == "n_hara")
                sizes[i] = Vector3.Clamp(now.Scale / Vector3.Max(new Vector3(bones.Rest[i].Scale.X, bones.Rest[i].Scale.Y, bones.Rest[i].Scale.Z), new Vector3(0.01f)), new Vector3(0.2f), new Vector3(4f));
            var known = Known(name);
            var rest = bones.Rest[i].Translation;
            var shift = now.Pos - new Vector3(rest.X, rest.Y, rest.Z);
            if (known >= 0 && KeepsOwn[known] && shift.Length() <= MostOwn)
                shifts[i] = shift;
        }

        return new Portraits.BodyBuild(sizes, shifts);
    }

    private bool Unbind()
    {
        boundTo = null;
        return false;
    }

    private void ReadGame(PoseEditor editor)
    {
        for (var i = 0; i < Names.Length; i++)
        {
            if (here[i] && !editor.TryGetLocal(bones[i], out game[i]))
                game[i] = rest[i];
        }
    }

    /// <summary> Takes in what a posing tool changed on the body this frame. Of the body alone: what hangs on it and what only bodies for adults have is moved by the game in the same step, and that is no
    /// tool's doing. </summary>
    private void SeeEdits(PoseEditor editor)
    {
        if (!editor.KnowsEdits)
        {
            if (++unseenEdits > EditsKeep && Edits.Count > 0)
                ForgetEdits();
            return;
        }

        unseenEdits = 0;
        var (count, most, degrees) = (0, -1, 0f);
        for (var i = 0; i < BoneMotion.FirstAdult; i++)
        {
            edited[i] = here[i] && editor.TryGetEdit(bones[i], out editTurn[i], out editShift[i]);
            if (!edited[i])
                continue;

            count++;
            var turned = 2f * MathF.Acos(Math.Clamp(MathF.Abs(editTurn[i].W), 0f, 1f)) * 180f / MathF.PI;
            if (most < 0 || turned > degrees)
                (most, degrees) = (i, turned);
        }

        Edits = (count, most >= 0 ? Names[most] : string.Empty, degrees);
    }

    private void ForgetEdits()
    {
        Array.Clear(edited);
        (Edits, unseenEdits) = ((0, string.Empty, 0f), 0);
    }

    /// <summary> Where every bone is to be, once it is there: as the movement has it, or for the rest and without a movement as the game has it. </summary>
    private void Aim(float time, in LineUpOffset apart, float large)
    {
        game.CopyTo(target, 0);
        Array.Clear(named);
        Array.Clear(unsaid);
        if (motion is not { } fitted)
            return;

        var moves = fitted.Motion;
        moves.Sample(time, turns);
        for (var k = 0; k < moves.Count; k++)
        {
            var i = knownOf[k];
            if (!here[i])
                continue;

            var (at, turn) = fitted.Bone(k, turns[k], rest[i].Pos, rest[i].Rot);
            if (KeepsOwn[i])
                at += own[i];
            target[i] = new Xform(at, turn, game[i].Scale);
            (named[i], unsaid[i]) = (true, turns[k].Unturned);
        }

        // What it says nothing about rests, as in the game: the ends of the fingers and the toes of most. What the game plays under it has no say in that, or a finger stays bent as it is
        // there.
        for (var i = 0; i < Sent; i++)
        {
            if (named[i] || !here[i] || i >= BoneMotion.FirstAdult && i < BoneMotion.FirstHanging)
                continue;
            target[i] = new Xform(KeepsOwn[i] ? rest[i].Pos + own[i] : rest[i].Pos, rest[i].Rot, game[i].Scale);
            unsaid[i] = named[i] = true;
        }

        (target[Hips].Pos, target[Hips].Rot) = fitted.Put(time, target[Hips].Pos, target[Hips].Rot, apart, large);

        // Before what follows from them: the skirt goes with the thighs, and the helpers with the elbows and hands. A bone the movement says nothing of has it already, from the game's pose.
        for (var i = 0; i < BoneMotion.FirstAdult; i++)
        {
            if (edited[i] && named[i])
                (target[i].Pos, target[i].Rot) = (target[i].Pos + editShift[i], Quaternion.Normalize(target[i].Rot * editTurn[i]));
        }

        // A skirt that rests all of it goes with the legs then.
        skirtSaid = false;
        foreach (var (panel, _, _) in Panels)
        {
            foreach (var i in panel)
                skirtSaid |= named[i] && !unsaid[i];
        }

        foreach (var (panel, thigh, side) in Panels)
        {
            if (skirtSaid || !here[panel[0]] || !here[thigh])
                continue;
            var turned = Quaternion.Normalize(seatAtRest * target[thigh].Rot * Quaternion.Conjugate(rest[thigh].Rot) * Quaternion.Conjugate(seatAtRest));
            target[panel[0]].Rot = Quaternion.Normalize(Quaternion.Conjugate(seatAtRest) * Hangs.OnThigh(turned, side) * seatAtRest * rest[panel[0]].Rot);
        }

        for (var side = 0; side < 2; side++)
        {
            var (elbow, helper) = (side == 0 ? ElbowL : ElbowR, Sent + side);
            if (named[elbow] && here[helper])
            {
                var (turn, size) = ArmHelpers.Elbow(target[elbow].Rot);
                target[helper] = new Xform(game[helper].Pos, turn, size * OwnSize(elbow, helper));
                named[helper] = true;
            }

            var hand = side == 0 ? HandL : HandR;
            helper = Sent + 2 + side;
            if (named[hand] && here[helper])
            {
                target[helper] = new Xform(game[helper].Pos, ArmHelpers.Wrist(target[hand].Rot, rest[helper].Rot), game[helper].Scale);
                named[helper] = true;
            }
        }
    }

    /// <summary> Takes in how far the body itself has each bone from the skeleton's rest, as Customize+ makes longer legs. That stays the same; what does change in the game's pose is its
    /// animation, so it is followed slowly. </summary>
    private void SeeOwn()
    {
        var share = ownKnown ? Math.Clamp(passed / OwnSeconds, 0f, 1f) : 1f;
        for (var i = 0; i < Names.Length; i++)
        {
            if (!here[i] || !KeepsOwn[i])
                continue;

            var now = game[i].Pos - (edited[i] ? editShift[i] : Vector3.Zero) - rest[i].Pos;
            var length = now.Length();
            own[i] += ((length > MostOwn ? now * (MostOwn / length) : now) - own[i]) * share;
        }

        (ownKnown, passed) = (true, 0f);
    }

    /// <summary> How much larger the body itself has the elbow's helper than the animation makes it, where the game's pose has the helper follow the elbow at all. </summary>
    private Vector3 OwnSize(int elbow, int helper)
    {
        var (turn, size) = ArmHelpers.Elbow(game[elbow].Rot);
        var off = 1f - MathF.Abs(Quaternion.Dot(turn, game[helper].Rot));
        var follows = Math.Clamp(1f - off * 400f, 0f, 1f);
        return Vector3.Lerp(Vector3.One, Vector3.Clamp(game[helper].Scale / size, new Vector3(0.4f), new Vector3(2.5f)), follows);
    }

    /// <summary> Something else begins: what is shown now stays as the difference to it. </summary>
    private void Leave()
    {
        for (var i = 0; i < Names.Length; i++)
        {
            if (!here[i])
                continue;

            var from = wasShown[i] ? shown[i] : game[i];
            var way = Quaternion.Conjugate(target[i].Rot) * from.Rot;
            leftTurn[i] = Log(way.W < 0f ? -way : way);
            leftAt[i] = from.Pos - target[i].Pos;
            leftSize[i] = from.Scale - target[i].Scale;
            shown[i] = from;
        }

        // Some animations begin a few steps from the spot: that takes a little longer, or it looks like a leap.
        over *= Math.Clamp(leftAt[Hips].Length() / FarOff, 1f, 2f);
        leftLow = Low(shown) - Low(target);
        age = 0f;
    }

    /// <summary> The pose to show: where all is going, and what is left of the way there. </summary>
    private void Mix(float left)
    {
        for (var i = 0; i < Names.Length; i++)
        {
            shown[i] = target[i];
            wasShown[i] = here[i] && (named[i] || left > 0f);
            if (left <= 0f || !here[i])
                continue;

            shown[i].Pos += leftAt[i] * left;
            shown[i].Rot = Quaternion.Normalize(shown[i].Rot * Exp(leftTurn[i] * left));
            shown[i].Scale += leftSize[i] * left;
        }

        // Halfway between standing and sitting the legs are longer than the hips are high: those wait for the feet then.
        if (left is > 0f and < 1f)
            shown[Hips].Pos.Y += MathF.Max(0f, Low(target) + leftLow * left - Low(shown));
    }

    /// <summary> Keeps the pose to be shown to what a body does, by so much, whatever the movement and the way there say: a finger is straight or curled and never bent back, and what hangs
    /// on the hips lies on the floor and not in it. <paramref name="dt"/>: how long ago the last time was. </summary>
    private void Hold(float share, float skirt, float dt)
    {
        foreach (var hand in Fingers)
        {
            var (back, knuckles) = (0f, 0);
            for (var k = 0; k < hand.Length; k++)
            {
                var i = hand[k];
                if (!here[i])
                    continue;

                // On the way what the game's own pose has bent back goes as the way does. What the movement has is never seen, not even a part of it.
                var bent = MathF.Max(BentBack(i, put[i].Rot) - (1f - share) * MathF.Max(BentBack(i, game[i].Rot), 0f), 0f);
                if (bent > 0f)
                    put[i].Rot = Quaternion.Normalize(put[i].Rot * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -bent));
                if (k % 3 == 0)
                    (back, knuckles) = (back + bent, knuckles + 1);
            }

            // The wrist takes it: with half of it the ends of the fingers stay where they touch.
            var wrist = hand == Fingers[0] ? HandL : HandR;
            if (back > 0f && here[wrist])
                put[wrist].Rot = Quaternion.Normalize(put[wrist].Rot * Quaternion.CreateFromAxisAngle(Vector3.Transform(Vector3.UnitZ, rest[hand[0]].Rot), 0.5f * back / knuckles));
        }

        if (!here[Seat])
            return;
        var hips = Under(put[Hips], put[Seat]);
        tailLies.Lay(put, here, hips, share, dt);
        foreach (var panel in panelsLie)
            panel.Lay(put, here, hips, skirt, dt);
    }

    /// <summary> How far a bone of a finger is bent back, in radians; below 0 is curled. At rest they are straight, and close about their own Z. </summary>
    private float BentBack(int bone, Quaternion local)
    {
        var turn = Quaternion.Conjugate(rest[bone].Rot) * local;
        return 2f * MathF.Atan2(turn.W < 0f ? -turn.Z : turn.Z, MathF.Abs(turn.W));
    }

    /// <summary> How high the lowest of the feet and knees are above the ground the body stands on, for a pose. </summary>
    private float Low(Xform[] pose)
    {
        const float underAnkle = 0.06f, underKnee = 0.04f;
        var low = float.MaxValue;
        var hips = here[Seat] ? Under(pose[Hips], pose[Seat]) : pose[Hips];
        foreach (var leg in Legs)
        {
            var at = hips;
            for (var k = 0; k < leg.Length; k++)
            {
                if (!here[leg[k]])
                    break;
                at = Under(at, pose[leg[k]]);
                low = MathF.Min(low, k == 1 ? at.Pos.Y - underKnee : k == 3 ? at.Pos.Y - underAnkle : k == 4 ? at.Pos.Y : low);
            }
        }

        return low < float.MaxValue ? low : 0f;
    }

    private static Xform Under(in Xform above, in Xform local) => Hangs.Under(above, local);

    /// <summary> A turn as an axis as long as the angle, for a turn of half a round at the most. </summary>
    private static Vector3 Log(Quaternion q)
    {
        var axis = new Vector3(q.X, q.Y, q.Z);
        var sin = axis.Length();
        return sin < 1e-7f ? axis * 2f : axis * (2f * MathF.Atan2(sin, q.W) / sin);
    }

    private static Quaternion Exp(Vector3 v)
    {
        var angle = v.Length();
        var part = angle < 1e-6f ? 0.5f : MathF.Sin(angle * 0.5f) / angle;
        return new Quaternion(v * part, MathF.Cos(angle * 0.5f));
    }
}
