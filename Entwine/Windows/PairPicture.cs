using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Dalamud.Bindings.ImGui;
using Entwine.Anims;
using Entwine.Pairing;
using Entwine.Portraits;

namespace Entwine.Windows;

/// <summary> Who the other one on the picture is to the user. </summary>
internal enum PairStand
{
    /// <summary> A pair: the two stand as what was picked for them has it. </summary>
    Pair,

    /// <summary> Somebody near who is no pair of the user's. </summary>
    Met,

    /// <summary> They ask to pair, and hold their hand out. </summary>
    Asks,

    /// <summary> The user asked them, and holds their own hand out. </summary>
    YouAsk,

    /// <summary> Paired this moment: hand in hand. </summary>
    Paired,

    /// <summary> Nobody yet: the place beside the user is only hinted at. </summary>
    Nobody,

    /// <summary> It came to nothing, or they were sent away. </summary>
    Apart,
}

/// <summary> What holds between the user and a pair, as the picture of the two shows it. "Asks": they ask before every animation, and "AsksGrown": only before those for adults. </summary>
internal readonly record struct PairScene(PairClose Close, bool Asks, bool AsksGrown, bool JustStarts, bool Paused)
{
    public PairStand Stand { get; init; }

    /// <summary> Pairing is off: everything is pale, the user too. </summary>
    public bool Off { get; init; }

    /// <summary> Something is wrong with the pair: the other one is only half there. </summary>
    public bool Faint { get; init; }

    /// <summary> Somebody just met with whom both have adult content on: they stand in a pink light. </summary>
    public bool Lit { get; init; }

    public static PairScene Of(PairStand stand, bool off = false, bool lit = false) => new(PairClose.All, false, false, false, false) { Stand = stand, Off = off, Lit = lit };

    /// <summary> What the bubble at the other one's head says; empty for no bubble. </summary>
    public string Says => Paused || Off ? string.Empty : Stand == PairStand.Asks ? "Pair?" : Asks ? "May I?" : AsksGrown ? "18+?" : string.Empty;
}

/// <summary> Who the two on the picture are, for showing them as they look: their names and bodies. The other one has none while nobody knows how they look. </summary>
internal readonly record struct PairSitters(IBodyPictures Pictures, string Me, AnimBody Mine, string Them, AnimBody? Theirs);

/// <summary> The user and a pair as two figures of bones, or as themselves: the further apart the less is allowed, a hand held out while they ask, and hand in hand once animations just start.
/// The poses are worked out here, and go smoothly from one to the next. </summary>
internal sealed class PairPicture
{
    private const int People = 2, Joints = PreviewClip.Joints;

    /// <summary> How many pixels a metre is in a picture this high, before scaling. </summary>
    private static float MetreIn(float high) => high * 0.481f;

    /// <summary> How much room there is between the legs of the two while they are far apart, in a picture this large, before scaling: for what lies over the middle then. </summary>
    public static float Between(float wide, float high) => FarIn(wide, MetreIn(high)) * MetreIn(high) - 44f;

    /// <summary> How far apart two stand who are paused: as far as the picture lets them, as no names stand beside them then. In a low one, where they are small, that is more metres. </summary>
    private static float FarIn(float wide, float metre) => Math.Clamp((wide - 56f) / metre, 2.4f, MathF.Max(4.3f, LowFar / metre));

    /// <summary> How far apart two stand in a low picture at the most, in pixels before scaling. </summary>
    private const float LowFar = 236f;

    private readonly FigureShape shape = new();
    private readonly BodyFigure themselves = new();
    private PairSitting? sitting;

    /// <summary> Who painted them: they let go of the picture also once real bodies are switched off. </summary>
    private IBodyPictures? painter;
    private Vector2 painted;
    private Pose now;
    private string who = string.Empty, says = string.Empty;
    private int frame = -10, posed = -10;

    /// <summary> Two who only breathe are put there anew in every so many frames. </summary>
    private const int Breathes = 3;

    /// <summary> For the offline checks: how the two stood when they were drawn last, and where the picture was. </summary>
    internal static Pose Seen { get; private set; }

    internal static (Vector2 Min, Vector2 Max) PlaceSeen { get; private set; }

    /// <summary> For the offline checks: while not null, every bone of the two as they were drawn last. </summary>
    internal static List<(Vector2 From, Vector2 To)>? BonesSeen { get; set; }

    /// <summary> How two stand: metres between them, how far each is turned, how much they hold hands or one of them only offers theirs, how pale the other one is, the bubble,
    /// how grey the whole picture is, with the user in it, and whether it goes without their names. </summary>
    internal struct Pose
    {
        public float Gap, Turn, Mine, Holds, Offers, Reaches, Pale, Bubble, Grey, Dim, Nameless;

        public static Pose Of(in PairScene scene, float far)
        {
            var dim = scene.Off ? 1f : 0f;
            if (scene.Paused || scene.Off && scene.Stand == PairStand.Pair)
                return new Pose { Gap = scene.Paused ? far : MathF.Min(far, 2.7f), Turn = -2.5f, Mine = 0.35f, Pale = 1f, Grey = 1f, Dim = dim, Nameless = scene.Paused ? 1f : 0f };
            if (scene.Stand != PairStand.Pair)
            {
                var stands = scene.Stand switch
                {
                    PairStand.Met => new Pose { Gap = 1.02f, Turn = 0.55f, Mine = 0.5f },
                    PairStand.Asks => new Pose { Gap = 1.1f, Turn = 1.05f, Mine = 1f, Offers = 1f, Bubble = 1f },
                    PairStand.YouAsk => new Pose { Gap = 1.1f, Turn = 1f, Mine = 1.05f, Reaches = 1f, Pale = 0.1f },
                    PairStand.Paired => new Pose { Gap = 0.86f, Turn = 0.32f, Mine = 0.32f, Holds = 1f },
                    PairStand.Nobody => new Pose { Gap = 1.2f, Turn = 0.5f, Mine = 0.45f, Pale = 0.75f },
                    _ => new Pose { Gap = 1.8f, Turn = -0.5f, Mine = 0.35f, Pale = 1f },
                };
                if (scene.Off)
                    (stands.Pale, stands.Bubble, stands.Grey, stands.Dim) = (1f, 0f, 1f, 1f);
                return stands;
            }

            var hands = scene.JustStarts && scene.Close > PairClose.HandsOff;
            var apart = scene.Close switch { PairClose.HandsOff => 1.62f, PairClose.Friends => 1.34f, PairClose.Everyday => 1.21f, _ => 1.10f };
            return new Pose
            {
                Gap = apart - (hands ? 0.24f : 0f),
                Turn = hands ? 0.32f : 1.05f,
                Mine = hands ? 0.32f : 1f,
                Holds = hands ? 1f : 0f,
                Offers = scene.Asks && scene.Close > PairClose.HandsOff ? 1f : 0f,
                Bubble = scene.Says.Length > 0 ? 1f : 0f,
                Pale = scene.Faint ? 0.55f : 0f,
            };
        }

        public void To(in Pose next, float share)
        {
            Gap += (next.Gap - Gap) * share;
            Turn += (next.Turn - Turn) * share;
            Mine += (next.Mine - Mine) * share;
            Holds += (next.Holds - Holds) * share;
            Offers += (next.Offers - Offers) * share;
            Reaches += (next.Reaches - Reaches) * share;
            Pale += (next.Pale - Pale) * share;
            Bubble += (next.Bubble - Bubble) * share;
            Grey += (next.Grey - Grey) * share;
            Dim += (next.Dim - Dim) * share;
            Nameless += (next.Nameless - Nameless) * share;
        }
    }

    /// <summary> Draws it at a place this large. "key" is whom it is of: somebody else stands there at once, with nobody gliding over. "top": it is the top of a card, round at its upper corners only.
    /// "low": so much of its height is for words under the two, before scaling; then no names stand there. "real": who they are, to be shown as themselves; null for figures of bones. </summary>
    [SkipLocalsInit]
    public void Draw(ImDrawListPtr list, Vector2 min, Vector2 size, in PairScene scene, string key, string name, bool top = false, float low = 0f, PairSitters? real = null)
    {
        var scale = Theme.Scale;
        var counted = ImGui.GetFrameCount();
        var metre = MetreIn(size.Y / scale - low);
        var next = Pose.Of(scene, FarIn(size.X / scale, metre));
        if (key != who || counted - frame > 1)
            now = next;
        else
            now.To(next, 1f - MathF.Exp(-7f * Math.Clamp(ImGui.GetIO().DeltaTime, 0f, 0.1f)));
        (who, frame, Seen, PlaceSeen) = (key, counted, now, (min, min + size));
        if (scene.Says.Length > 0)
            says = scene.Says;

        var lit = 1f - now.Grey;
        var plain = Vector4.Lerp(Theme.Card, Theme.Raised, 0.35f * now.Dim);
        var (left, right) = (Vector4.Lerp(plain, Theme.Pink, 0.19f * lit), Vector4.Lerp(plain, Theme.Blue, 0.19f * lit));
        Ui.GradientFill(list, min, min + size, 8f * scale, left, right, low: !top);

        var time = ImGui.GetTime();
        Span<Vector3> joints = stackalloc Vector3[People * Joints];
        var half = now.Gap * 0.5f;
        var between = new Vector3(0f, 0.95f + 0.012f * MathF.Sin((float)(time * 1.2 % Math.Tau)), 0.05f);
        var offered = new Vector3(half - 0.33f, 1.1f + 0.02f * MathF.Sin((float)(time * 1.7 % Math.Tau)), 0.2f);
        var mine = now.Reaches > 0.001f ? Vector3.Lerp(new Vector3(0.33f - half, offered.Y, 0.2f), between, now.Holds) : between;
        Person(joints[..Joints], time, 0f, -half, now.Mine, 1f, mine, MathF.Max(now.Holds, now.Reaches), now.Reaches > 0.001f ? 0.5f - 0.38f * now.Holds : 0.12f);
        Person(joints[Joints..], time, 1.3f, half, -now.Turn, -1f, Vector3.Lerp(offered, between, now.Holds), MathF.Max(now.Holds, now.Offers), -0.5f + 0.38f * now.Holds);

        // Drawn from the picture's own corner, as the shape is kept that way.
        var camera = new FigureCamera(new Vector3(0f, 0.9f, 0f), 0.12f, new Vector2(size.X * 0.5f, (size.Y - low * scale) * 0.505f), metre * scale);
        var head = Figures.Place(camera, joints[Joints + (int)FigureJoint.Crown]);
        if (BonesSeen is { } bones)
        {
            bones.Clear();
            for (var i = 0; i < People * PreviewClip.Lines.Length; i++)
            {
                var ((from, to), first) = (PreviewClip.Lines[i % PreviewClip.Lines.Length], i / PreviewClip.Lines.Length * Joints);
                bones.Add((min + Figures.Place(camera, joints[first + (int)from]), min + Figures.Place(camera, joints[first + (int)to])));
            }
        }

        var behind = Vector4.Lerp(Theme.Card, Theme.Muted, 0.22f);

        // Somebody the user is not paired with is a paler blue.
        var theirs = scene.Stand == PairStand.Met && !scene.Lit ? Vector4.Lerp(Theme.Blue, Theme.Muted, 0.4f) : Theme.Blue;
        ReadOnlySpan<Vector4> colours = [Vector4.Lerp(Theme.Pink, behind, 0.3f * MathF.Max(now.Grey, now.Dim * 1.6f)), Vector4.Lerp(theirs, behind, 0.8f * now.Pale)];
        ReadOnlySpan<float> lights = [0.30f * (1f - 0.3f * now.Grey), (scene.Lit ? 0.62f : 0.30f) * (1f - now.Pale)];
        ReadOnlySpan<Vector4> floors = [colours[0], scene.Lit ? Theme.Pink : colours[1]];
        var turned = (now.Mine, -now.Turn);
        var held = (MathF.Max(now.Holds, now.Reaches), MathF.Max(now.Holds, now.Offers));
        var bodies = new BodyLight(Theme.Pink, floors[1], default, Vector4.Lerp(left, right, 0.5f), 0, 1f, 1f - 0.8f * now.Pale, 1f - 0.3f * MathF.Max(now.Grey, now.Dim * 1.6f));
        var still = MathF.Abs(next.Gap - now.Gap) + MathF.Abs(next.Turn - now.Turn) + MathF.Abs(next.Holds - now.Holds) + MathF.Abs(next.Offers - now.Offers) + MathF.Abs(next.Reaches - now.Reaches) < 0.01f;
        if (DrawThemselves(list, min, size, real, joints, turned, held, time, camera, bodies, still && !themselves.Comes && counted - posed is >= 0 and < Breathes) is { } crown)
        {
            head = crown;
        }
        else
        {
            Figures.Make(shape, joints, colours, lights, camera, floors);
            shape.Draw(list, min, size);
        }

        if (low > 0f)
            return;

        // Paused, the two stand where their names would be. They come back only once the two are out of their way.
        var named = Math.Clamp(1f - 6f * now.Nameless, 0f, 1f);
        if (named > 0f)
        {
            var under = MathF.Round(min.Y + size.Y - ImGui.GetTextLineHeight() - 9f * scale);
            list.AddText(new Vector2(MathF.Round(min.X + 13f * scale), under), Theme.U32(Vector4.Lerp(Theme.Pink, Theme.Text, 0.4f), named), "You");

            // A long name ends before whoever it is of. With room for a letter or two only, none is better: it stands under the picture as well.
            var room = size.X * 0.5f - (MathF.Max(1.2f, next.Gap * 0.5f + 0.3f) * metre + 21f) * scale;
            var shown = Ui.Fit(name, room);
            if (room < 40f * scale && !ReferenceEquals(shown, name))
                shown = string.Empty;
            list.AddText(new Vector2(MathF.Round(min.X + size.X - 13f * scale - ImGui.CalcTextSize(shown).X), under), Theme.U32(Vector4.Lerp(Theme.Blue, Theme.Text, 0.4f), named), shown);
        }

        if (now.Bubble > 0.02f)
            Bubble(list, min + head + new Vector2(17f, -3f) * scale, scale);
    }

    /// <summary> Shows the two as themselves, and says where the top of the other one's head is; null while they cannot be: then it is for the bones. </summary>
    private Vector2? DrawThemselves(ImDrawListPtr list, Vector2 min, Vector2 size, PairSitters? real, ReadOnlySpan<Vector3> joints, (float, float) turned, (float, float) held, double time, in FigureCamera camera,
        in BodyLight light, bool stays)
    {
        var before = sitting;
        if (real is not { } two || (sitting = PairSitting.Of(sitting, two.Me, two.Mine, two.Them, two.Theirs)) == null)
        {
            if (themselves.Painted)
                painter?.Drop(themselves);
            sitting = null;
            return null;
        }

        // The same place as for the bones, a little further off where somebody is tall.
        var room = new Vector2(MathF.Floor(size.X), MathF.Floor(size.Y));
        stays &= ReferenceEquals(before, sitting) && room == painted && themselves.Painted;
        if (!stays)
            sitting.Stand(joints, turned, held, time);
        var (back, right, up) = PairView.Eye(0f, camera.High);
        var metre = camera.Metre * sitting.Smaller;
        var eye = new BodyCamera(camera.Middle, back, right, up, PairView.Far, camera.At + new Vector2(0f, camera.Middle.Y * (camera.Metre - metre)), metre * PairView.Far);
        if (!stays && !two.Pictures.Paint(themselves, sitting, eye, room, light) || two.Pictures.Shown(themselves) is not (not 0 and var shown))
            return null;

        if (!stays)
            (posed, painted, painter) = (ImGui.GetFrameCount(), room, two.Pictures);
        list.AddImage(new ImTextureID(shown), min, min + room, Vector2.Zero, Vector2.One, Theme.U32(Vector4.One));
        var way = sitting.Crown - (eye.LooksAt + back * eye.Far);
        return eye.Middle + new Vector2(Vector3.Dot(way, right), -Vector3.Dot(way, up)) * (eye.Focal / -Vector3.Dot(way, back));
    }

    /// <summary> What they ask, beside their head: a light pill with a corner that points at them. </summary>
    private void Bubble(ImDrawListPtr list, Vector2 at, float scale)
    {
        var text = ImGui.CalcTextSize(says);
        at = new Vector2(MathF.Round(at.X), MathF.Round(at.Y));
        var box = new Vector2(text.X + 18f * scale, text.Y + 4f * scale);
        var fill = Theme.U32(Theme.Text, now.Bubble);
        list.AddRectFilled(at, at + box, fill, box.Y * 0.5f);
        list.AddTriangleFilled(at + new Vector2(-4f * scale, box.Y * 0.5f), at + new Vector2(4f * scale, box.Y * 0.5f - 5f * scale), at + new Vector2(4f * scale, box.Y * 0.5f + 5f * scale), fill);
        list.AddText(at + new Vector2(9f, 1.5f) * scale, Theme.U32(Theme.Window with { W = 1f }, now.Bubble), says);
    }

    /// <summary> Somebody who stands at a spot, turned this far, and breathes. The arm at "side" reaches for a place as far as "reaches" says, 0 to 1, with its fingers going on that far. </summary>
    private static void Person(Span<Vector3> joints, double time, float apart, float x, float turn, float side, Vector3 goal, float reaches, float fingers)
    {
        var breath = 0.006f * MathF.Sin((float)(time * 1.55 % Math.Tau) + apart);
        var sway = 0.008f * MathF.Sin((float)(time * 0.8 % Math.Tau) + apart);
        var (sin, cos) = MathF.SinCos(turn);
        Vector3 At(float across, float up, float ahead) => new(x + across * cos + ahead * sin + sway * (up / 1.7f), up, ahead * cos - across * sin);

        joints[(int)FigureJoint.Hips] = At(0f, 0.98f, 0f);
        joints[(int)FigureJoint.Waist] = At(0f, 1.1f, 0f);
        joints[(int)FigureJoint.Chest] = At(0f, 1.28f + breath, -0.01f);
        joints[(int)FigureJoint.Neck] = At(0f, 1.46f + breath, -0.01f);
        joints[(int)FigureJoint.Head] = At(0f, 1.54f + breath, 0f);
        joints[(int)FigureJoint.Crown] = At(0f, 1.76f + breath, 0.02f);
        for (var one = 1f; one >= -1f; one -= 2f)
        {
            var (arm, leg) = one > 0f ? ((int)FigureJoint.ShoulderL, (int)FigureJoint.HipL) : ((int)FigureJoint.ShoulderR, (int)FigureJoint.HipR);
            var shoulder = At(0.17f * one, 1.42f + breath, -0.01f);
            var hand = At(0.27f * one, 0.93f + breath, 0.05f);
            var held = one == side ? reaches : 0f;
            hand = Vector3.Lerp(hand, goal, held);
            var elbow = Vector3.Lerp(new Vector3(0.6f * one * cos, -0.2f, -0.7f), new Vector3(0f, -1f, -0.15f), held);
            Arm(joints.Slice(arm, 4), shoulder, hand, elbow);
            if (held > 0f)
                joints[arm + 3] = Vector3.Lerp(joints[arm + 3], joints[arm + 2] + new Vector3(fingers, -0.05f, 0f) * 0.8f, held);
            joints[leg] = At(0.09f * one, 0.95f, 0f);
            joints[leg + 1] = At(0.11f * one, 0.52f, 0.02f);
            joints[leg + 2] = At(0.12f * one, 0.08f, -0.02f);
            joints[leg + 3] = At(0.13f * one, 0.02f, 0.13f);
        }
    }

    /// <summary> An arm from the shoulder to the hand, its elbow on the side "way" points to; a hand too far off is as far out as the arm goes. </summary>
    private static void Arm(Span<Vector3> joints, Vector3 shoulder, Vector3 hand, Vector3 way)
    {
        const float upper = 0.265f, lower = 0.25f, most = upper + lower - 0.004f;
        var along = hand - shoulder;
        var length = MathF.Max(along.Length(), 0.001f);
        if (length > most)
            (hand, along, length) = (shoulder + along * (most / length), along * (most / length), most);
        along /= length;
        var share = (upper * upper - lower * lower + length * length) / (2f * length);
        var aside = MathF.Sqrt(MathF.Max(upper * upper - share * share, 0f));
        way -= along * Vector3.Dot(way, along);
        way /= MathF.Max(way.Length(), 0.001f);
        (joints[0], joints[1], joints[2], joints[3]) = (shoulder, shoulder + along * share + way * aside, hand, hand + along * 0.1f);
    }
}
