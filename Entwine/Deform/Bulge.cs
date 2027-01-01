using System;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class LinkEngine
{
    /// <summary> The bones a belly bulges with, in the order they are tried: IVCS and YAS bodies have their own, any other body bulges with its lower spine. </summary>
    private static readonly string[] BellyBones = ["ya_fukubu_phys", "iv_fukubu_phys", "iv_fukubu_phys_l", "iv_fukubu_phys_r"];

    private static readonly string[] BellyFallback = ["j_sebo_a"];

    /// <summary> No body has a bone of its own for the throat: the neck bone is it. </summary>
    private static readonly string[] ThroatBones = ["j_kubi"];

    /// <summary> At a full bulge, for a plug of usual thickness: how far the belly's skin right by the tip comes out, in metres on a body of usual size. </summary>
    public const float BellySkin = 0.025f, BellySwell = 0.16f;

    /// <summary> The furthest the belly's skin comes out, however thick the plug and however big the setting, in metres. </summary>
    private const float BellySkinMost = 0.06f;

    /// <summary> How much of the skin a belly bone carries at the most where the body's models were not measured. </summary>
    public const float BellyCarry = 0.10f, BellyCarryLeast = 0.06f;

    /// <summary> The throat at a full bulge: how far the neck bone comes forward, in metres on a body of usual size, and how much it swells from front to back (the nape stays where it is, the neck no wider from the front). </summary>
    private const float ThroatPush = 0.004f, ThroatSwell = 0.08f;

    /// <summary> The most the throat bulges, in full bulges, however thick the plug and however big the setting. </summary>
    private const float ThroatMost = 1.6f;

    /// <summary> How much the throat bulges for a bulge this big: nearing <see cref="ThroatMost"/>, never past it. </summary>
    private static float ThroatAmount(float level) => level > 0f ? ThroatMost * MathF.Tanh(level / ThroatMost) : 0f;

    /// <summary> How much the room inside the neck grows at a full bulge, so what is in is made less thin there; more than the throat shows from outside. </summary>
    private const float ThroatRoom = 0.108f;

    /// <summary> Where along the neck, from its bone up to the head's, the throat's bulge is taken to sit. </summary>
    private const float ThroatAlong = 0.5f;

    /// <summary> A spine bone standing in for the belly comes forward this far at a full bulge, in metres. </summary>
    private const float FallbackPush = 0.014f;

    /// <summary> How far up or down the body from the tip a bone still bulges, in metres on a body of usual size: about half of it at this distance. </summary>
    private const float BellyReach = 0.06f, ThroatReach = 0.045f;

    /// <summary> How far in the tip has to be for a bulge to begin, and to be full, in metres. </summary>
    private const float BulgeFrom = 0.02f, BulgeFull = 0.08f;

    /// <summary> A spine bone standing in for the belly bulges by this share. </summary>
    private const float FallbackShare = 0.5f;

    /// <summary> How long the part of a bulge that stays for what is held takes to come, and to go, in seconds. </summary>
    private const float StaysIn = 0.4f, StaysOut = 0.8f;

    /// <summary> How big the bulge is that stays for this many loads held, in full bulges: the setup's share of its bulge, about three quarters of that at one load and all of it from two. </summary>
    public static float StaysFor(SocketSetup setup, float loads)
        => setup.Bulge && loads > 0f && float.IsFinite(loads)
            ? Math.Clamp(setup.BulgeStays, 0f, 1f) * Math.Clamp(setup.BulgeSize, 0f, CharacterSetup.MaxBulgeSize) * MathF.Tanh(loads) : 0f;

    /// <summary> Says what a body holds, for what stays of it. It has one belly: vagina and anus count together, on the opening a plug bulges now,
    /// else its first, so two bulges never add up. Each opening stays a little open for its own, but for one a plug shuts. </summary>
    public static void SayHolds(Member member, float vagina, float anus, bool vaginaShut = false, bool anusShut = false)
    {
        SocketState? belly = null;
        foreach (var socket in member.Sockets)
        {
            socket.Enter.Holds = 0f;
            socket.Enter.Filled = socket.Setup.Template switch
            {
                PartTemplates.Vagina when !vaginaShut => MathF.Max(vagina, 0f),
                PartTemplates.Anus when !anusShut => MathF.Max(anus, 0f),
                _ => 0f,
            };
            var holds = socket.Setup is { Enabled: true, Bulge: true, Template: PartTemplates.Vagina or PartTemplates.Anus } && !socket.NotOnBody;
            if (holds && (belly == null || (socket.Enter.BulgeSet && !belly.Enter.BulgeSet)))
                belly = socket;
        }

        if (belly == null)
            return;

        var e = belly.Enter;
        e.Holds = MathF.Max(vagina, 0f) + MathF.Max(anus, 0f);

        // What stayed by another opening of the body goes along, so nothing jumps as a plug changes places.
        foreach (var socket in member.Sockets)
        {
            var other = socket.Enter;
            if (socket == belly || other.Stays <= 0f)
                continue;

            if (other.Stays > e.Stays)
                (e.Stays, e.StaysVelocity) = (other.Stays, other.StaysVelocity);
            (other.Stays, other.StaysVelocity) = (0f, 0f);
        }
    }

    /// <summary> A socket in the head bulges the throat; any other the belly. </summary>
    private static bool InThroat(SocketState socket)
        => socket.Setup.Template == PartTemplates.Mouth || (socket.Setup.Template.Length == 0 && socket.Found && socket.Bone.Partial > 0);

    /// <summary> How big the bulge is to be, and where: eased, and following the tip. </summary>
    private static void SettleBulge(SocketState socket, bool ready, float dt)
    {
        var e = socket.Enter;
        var inside = ready && socket.Setup.Bulge && e.Plug != null && !e.Light && e.Depth > 0f;
        var want = inside ? Math.Clamp(e.GirthOwn > 0f ? e.GirthOwn : e.Girth, 0.25f, 3f) * BulgeForPump(e) * Math.Clamp(socket.Setup.BulgeSize, 0f, CharacterSetup.MaxBulgeSize) * e.Strength * DeformMath.SmoothStep(BulgeFrom, BulgeFull, e.Depth) : 0f;
        e.Bulge = DeformMath.Ease(e.Bulge, want, ref e.BulgeVelocity, dt, want > e.Bulge ? 0.2f : 0.5f);

        // What it still holds keeps a share of the bulge on the belly, with nothing in as well. Not while a body that takes no part is near.
        var stays = ready && socket.Owner.KeptOut == KeptOut.No && !InThroat(socket) ? StaysFor(socket.Setup, e.Holds) : 0f;
        e.Stays = DeformMath.Ease(e.Stays, stays, ref e.StaysVelocity, dt, stays > e.Stays ? StaysIn : StaysOut);

        if (inside)
        {
            if (!e.BulgeSet)
            {
                (e.BulgeAt, e.BulgeAtVelocity, e.BulgeSet) = (e.TipModel, Vector3.Zero, true);
            }
            else
            {
                DeformMath.Spring(ref e.BulgeAt, ref e.BulgeAtVelocity, e.TipModel, 25f, 1f, dt);
                if (!float.IsFinite(e.BulgeAt.X + e.BulgeAt.Y + e.BulgeAt.Z))
                    (e.BulgeAt, e.BulgeAtVelocity) = (e.TipModel, Vector3.Zero);
            }
        }
        else if (e.Bulge <= 0f)
        {
            e.BulgeSet = false;
        }
    }

    /// <summary> After the socket's own reactions: the bones near where the bulge is push out and swell. </summary>
    private void WriteBulge(SocketState socket)
    {
        var e = socket.Enter;
        var level = e.BulgeSet && e.Bulge * socket.Weight > 1e-4f ? e.Bulge * socket.Weight : 0f;
        var stays = e.Stays * socket.Weight > 1e-4f ? e.Stays * socket.Weight : 0f;
        if ((level <= 0f && stays <= 0f) || !socket.Found || !socket.Owner.Ready || socket.Owner.NoAdult || socket.Owner.Editor is not { } editor)
            return;

        var throat = InThroat(socket);
        var body = BodyFrame.Of(editor);
        var up = throat ? BodyFrame.Between(editor, "j_kubi", "j_kao") ?? body.Up : body.Up;
        var frame = BodyFrame.Made(body.Side, up);

        var bones = throat ? ThroatBones : BellyBones;
        var share = 1f;
        if (!throat && !AnyFound(editor, bones))
        {
            bones = BellyFallback;
            share = FallbackShare;
        }

        var own = !throat && share >= 1f;
        var skinMost = own ? MathF.Min(BellySkin * level, BellySkinMost) : 0f;
        var swell = throat ? ThroatSwell : BellySwell;
        var reach = (throat ? ThroatReach : BellyReach) / 0.83f;

        // What stays lies on the middle of the belly, as a tip resting there would. A throat holds nothing.
        stays = throat ? 0f : stays;
        var staysSkin = own ? MathF.Min(BellySkin * stays, BellySkinMost) : 0f;
        var middle = stays > 0f ? BellyMiddle(editor, bones) : default;
        var written = string.Empty;
        var shown = 0f;
        var carried = 1f;
        var boneMost = 0f;
        var measured = false;
        foreach (var name in bones)
        {
            var bone = editor.Find(name);
            if (!bone.Valid || !editor.TryGet(bone, out var now))
                continue;

            var from = now.Pos;
            if (throat && BodyFrame.At(editor, "j_kao", out var headAt))
                from = Vector3.Lerp(now.Pos, headAt, ThroatAlong);
            var offset = level > 0f ? e.BulgeAt - from : Vector3.Zero;
            var reachShare = level > 0f ? NearBulge(offset, frame, reach) : 0f;
            if (throat)
                reachShare = MathF.Max(reachShare, NearThroat(e, from, frame, reach));
            var tip = level * share * reachShare;
            if (throat)
                tip = ThroatAmount(tip);

            // The bigger of the two counts, not both: a plug in a full belly bulges it no further than in an empty one.
            var restShare = stays > 0f ? NearBulge(middle - from, frame, reach) : 0f;
            var amount = MathF.Max(tip, stays * share * restShare);
            if (amount <= 1e-4f)
                continue;

            var along = throat ? 0f : Math.Clamp(Vector3.Dot(offset, frame.Up), -0.02f, 0.02f) * 0.4f;
            Vector3 move;
            if (own)
            {
                var carry = CarryOf(socket.Owner, name, BellyCarry, BellyCarryLeast);
                var skin = MathF.Max(skinMost * reachShare, staysSkin * restShare);
                move = (frame.Front * skin + frame.Up * along * tip) / carry;
                if (skin > shown)
                    (shown, carried, boneMost, measured) = (skin, carry, skin / carry, socket.Owner.Surface?.TryCarry(name, out _) == true);
            }
            else
            {
                move = frame.Front * (throat ? ThroatPush : FallbackPush) * amount + frame.Up * along * tip;
                if (move.Length() > shown)
                    (shown, carried, boneMost) = (move.Length(), 1f, move.Length());
            }

            var moved = new Xform(now.Pos + move, now.Rot, throat ? Along(now, frame.Front, 1f + swell * amount) : Across(now, frame.Up, 1f + swell * amount));
            if (!PoseEditor.CanWrite(moved))
                continue;

            editor.Set(bone, moved);
            written = written.Length == 0 || e.BulgeNoted ? name : $"{written}, {name}";
        }

        if (written.Length > 0 && !e.BulgeNoted)
        {
            e.BulgeNoted = true;
            Note?.Invoke($"{socket.Owner.Label} \"{socket.Setup.Name}\": the {(throat ? "throat" : "belly")} bulges ({written})");
        }

        if (written.Length > 0 && SayAmount(ref e.SaidBulge, ref e.SaidBulgeAt, ref e.SaidBulgeBefore, ref e.BulgeLow, ref e.BulgeHigh, shown * 100f, level > 0f ? e.BulgeVelocity : e.StaysVelocity, "cm", out var swing))
        {
            var what = throat ? "throat" : "belly";
            Note?.Invoke(swing != null
                ? $"{socket.Owner.Label} \"{socket.Setup.Name}\": the {what} goes out and in with the plug's moves, {swing}; told again when that changes"
                : own
                    ? $"{socket.Owner.Label} \"{socket.Setup.Name}\": belly out {shown * 100f:F1} cm, its bones up to {boneMost * 100f:F0} cm forward, the skin following them {carried * 100f:F0} %"
                      + (measured ? " (measured)" : " (not measured, as on Rue+)")
                    : $"{socket.Owner.Label} \"{socket.Setup.Name}\": the {what} comes out {shown * 100f:F1} cm");
        }
    }

    /// <summary> How near the plug's line inside comes to the throat's bulge, 0 to 1: any of it past the lips that is in the neck bulges it, not only its tip. </summary>
    private static float NearThroat(EnterState e, Vector3 from, in BodyFrame frame, float reach)
    {
        var line = PlugLine(e);
        if (line.Length < 2 || !e.MouthCrossed && e.MouthCrossShare <= 0f)
            return 0f;

        var most = 0f;
        var lips = Vector3.Dot(e.MouthCrossAt, e.MouthFrame.Front);
        for (var i = 0; i < line.Length; i++)
        {
            if (Vector3.Dot(line[i], e.MouthFrame.Front) > lips)
                continue;

            var offset = line[i] - from;
            var near = (offset - frame.Front * Vector3.Dot(offset, frame.Front)) / reach;
            most = MathF.Max(most, MathF.Exp(-near.LengthSquared()));
        }

        return float.IsFinite(most) ? most : 0f;
    }

    /// <summary> How much a bone bulges for a bulge this far from it, 0 to 1: by how far up, down or to the side it is, not by how deep. </summary>
    private static float NearBulge(Vector3 offset, in BodyFrame frame, float reach)
    {
        var near = (offset - frame.Front * Vector3.Dot(offset, frame.Front)) / reach;
        return MathF.Exp(-near.LengthSquared());
    }

    /// <summary> The middle of the belly: between the bones of it that this body has. </summary>
    private static Vector3 BellyMiddle(PoseEditor editor, string[] bones)
    {
        var (sum, count) = (Vector3.Zero, 0);
        foreach (var name in bones)
        {
            var bone = editor.Find(name);
            if (bone.Valid && editor.TryGet(bone, out var now))
                (sum, count) = (sum + now.Pos, count + 1);
        }

        return count > 0 ? sum / count : Vector3.Zero;
    }

    private static bool AnyFound(PoseEditor editor, string[] bones)
    {
        foreach (var name in bones)
        {
            if (editor.Find(name).Valid)
                return true;
        }

        return false;
    }

    /// <summary> A bone's scale grown by a factor along a line only: the axis of the bone that runs most along the line. </summary>
    private static Vector3 Along(in Xform bone, Vector3 line, float factor)
    {
        var across = Across(bone, line, factor);
        var scale = bone.Scale;
        return new Vector3(across.X == scale.X ? scale.X * factor : scale.X, across.Y == scale.Y ? scale.Y * factor : scale.Y, across.Z == scale.Z ? scale.Z * factor : scale.Z);
    }

    /// <summary> A bone's scale grown by a factor across a line, not along it: the axis of the bone that runs most along the line keeps its own. </summary>
    private static Vector3 Across(in Xform bone, Vector3 line, float factor)
    {
        var keep = 0;
        var most = -1f;
        for (var i = 0; i < 3; i++)
        {
            var axis = Vector3.Transform(i == 0 ? Vector3.UnitX : i == 1 ? Vector3.UnitY : Vector3.UnitZ, bone.Rot);
            var along = MathF.Abs(Vector3.Dot(axis, line));
            if (along > most)
                (most, keep) = (along, i);
        }

        var scale = bone.Scale;
        return new Vector3(keep == 0 ? scale.X : scale.X * factor, keep == 1 ? scale.Y : scale.Y * factor, keep == 2 ? scale.Z : scale.Z * factor);
    }
}
