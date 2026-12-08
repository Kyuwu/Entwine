using System;
using System.Numerics;

namespace Entwine.Deform;

// The belly, or the throat for a mouth, bulges where the tip of what is in it is: the bones nearest the tip push out
// toward the body's front and swell a little, as much as the plug is thick and as far as the tip is in, and the
// bulge follows the tip as it moves and goes down again after.
internal sealed partial class LinkEngine
{
    /// <summary>
    /// The bones a belly bulges with, in the order they are tried: IVCS and YAS bodies (Rue, Rue+, Yiggle) have a lower
    /// and an upper belly, and a bone either side of the upper one. A body with none of them bulges with its lower spine.
    /// </summary>
    private static readonly string[] BellyBones = ["ya_fukubu_phys", "iv_fukubu_phys", "iv_fukubu_phys_l", "iv_fukubu_phys_r"];

    private static readonly string[] BellyFallback = ["j_sebo_a"];

    /// <summary> No body has a bone of its own for the throat: the neck bone is it. </summary>
    private static readonly string[] ThroatBones = ["j_kubi"];

    /// <summary>
    /// At a full bulge, for a plug of usual thickness: how far the belly's skin right by the tip comes out, in metres on
    /// a body of usual size; the bones go as much further as the skin follows them less (see <see cref="BellyCarry"/>).
    /// And how much the bones swell.
    /// </summary>
    public const float BellySkin = 0.025f, BellySwell = 0.16f;

    /// <summary> The furthest the belly's skin comes out, however thick the plug and however big the setting, in metres. </summary>
    private const float BellySkinMost = 0.06f;

    /// <summary>
    /// How much of the skin a belly bone carries at the most where the body's models were not measured: a tenth, as
    /// on Rue+ and every YAS body, whose belly bones are made for a light jiggle. And the least share believed.
    /// </summary>
    public const float BellyCarry = 0.10f, BellyCarryLeast = 0.06f;

    /// <summary> The throat at a full bulge: how far the neck bone comes forward, in metres on a body of usual size, and how much it swells. The neck bone carries all of the neck. </summary>
    private const float ThroatPush = 0.006f, ThroatSwell = 0.12f;

    /// <summary> A spine bone standing in for the belly comes forward this far at a full bulge, in metres. </summary>
    private const float FallbackPush = 0.014f;

    /// <summary>
    /// How far up or down the body from the tip a bone still bulges, in metres on a body of usual size: about half of
    /// it at this distance. Only the height counts: the belly's bones lie in front of the way in, not on it.
    /// </summary>
    private const float BellyReach = 0.06f, ThroatReach = 0.045f;

    /// <summary> How far in the tip has to be for a bulge to begin, and to be full, in metres. </summary>
    private const float BulgeFrom = 0.02f, BulgeFull = 0.08f;

    /// <summary> A spine bone standing in for the belly bulges by this share. </summary>
    private const float FallbackShare = 0.5f;

    /// <summary> A socket in the head bulges the throat; any other the belly. </summary>
    private static bool InThroat(SocketState socket)
        => socket.Setup.Template == PartTemplates.Mouth || (socket.Setup.Template.Length == 0 && socket.Found && socket.Bone.Partial > 0);

    /// <summary> How big the bulge is to be, and where: eased, and following the tip. </summary>
    private static void SettleBulge(SocketState socket, bool ready, float dt)
    {
        var e = socket.Enter;
        var inside = ready && socket.Setup.Bulge && e.Plug != null && !e.Light && e.Depth > 0f;
        // The plug's own swelling counts where the tip is, not at the entrance (see Climax.cs).
        var want = inside ? Math.Clamp(e.GirthOwn > 0f ? e.GirthOwn : e.Girth, 0.25f, 3f) * BulgeForPump(e) * Math.Clamp(socket.Setup.BulgeSize, 0f, CharacterSetup.MaxBulgeSize) * e.Strength * DeformMath.SmoothStep(BulgeFrom, BulgeFull, e.Depth) : 0f;
        e.Bulge = DeformMath.Ease(e.Bulge, want, ref e.BulgeVelocity, dt, want > e.Bulge ? 0.2f : 0.5f);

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
        var level = e.Bulge * socket.Weight;
        if (level <= 1e-4f || !e.BulgeSet || !socket.Found || !socket.Owner.Ready || socket.Owner.NoAdult || socket.Owner.Editor is not { } editor)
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

        // The belly's own bones carry little of its skin: they go as much further as it follows them less, so the
        // skin comes out as far as it should. The throat's and the spine's carry all of theirs.
        var own = !throat && share >= 1f;
        var skinMost = own ? MathF.Min(BellySkin * level, BellySkinMost) : 0f;
        var swell = throat ? ThroatSwell : BellySwell;
        var reach = (throat ? ThroatReach : BellyReach) / 0.83f;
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

            // How near the tip, up or down the body (and to the side): how far in front of the way in the bone lies says nothing.
            var offset = e.BulgeAt - now.Pos;
            var near = (offset - frame.Front * Vector3.Dot(offset, frame.Front)) / reach;
            var reachShare = MathF.Exp(-near.LengthSquared());
            var amount = level * share * reachShare;
            if (amount <= 1e-4f)
                continue;

            // Out toward the front, and a little along the body toward the tip, so the bulge goes where the tip goes.
            var along = Math.Clamp(Vector3.Dot(offset, frame.Up), -0.02f, 0.02f) * 0.4f;
            Vector3 move;
            if (own)
            {
                var carry = CarryOf(socket.Owner, name, BellyCarry, BellyCarryLeast);
                var skin = skinMost * reachShare;
                move = (frame.Front * skin + frame.Up * along * amount) / carry;
                if (skin > shown)
                    (shown, carried, boneMost, measured) = (skin, carry, skin / carry, socket.Owner.Surface?.TryCarry(name, out _) == true);
            }
            else
            {
                move = (frame.Front * (throat ? ThroatPush : FallbackPush) + frame.Up * along) * amount;
                if (move.Length() > shown)
                    (shown, carried, boneMost) = (move.Length(), 1f, move.Length());
            }

            var moved = new Xform(now.Pos + move, now.Rot, Across(now, frame.Up, 1f + swell * amount));
            if (!PoseEditor.CanWrite(moved))
                continue;

            editor.Set(bone, moved);
            // The list of bones is only for the log, which hears of it once: after that any name will do to say something was written.
            written = written.Length == 0 || e.BulgeNoted ? name : $"{written}, {name}";
        }

        if (written.Length > 0 && !e.BulgeNoted)
        {
            e.BulgeNoted = true;
            Note?.Invoke($"{socket.Owner.Label} \"{socket.Setup.Name}\": the {(throat ? "throat" : "belly")} bulges ({written})");
        }

        if (written.Length > 0 && SayAmount(ref e.SaidBulge, ref e.SaidBulgeAt, ref e.SaidBulgeBefore, ref e.BulgeLow, ref e.BulgeHigh, shown * 100f, e.BulgeVelocity, "cm", out var swing))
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

    private static bool AnyFound(PoseEditor editor, string[] bones)
    {
        foreach (var name in bones)
        {
            if (editor.Find(name).Valid)
                return true;
        }

        return false;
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
