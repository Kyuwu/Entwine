using System;
using System.Numerics;

namespace Entwine.Deform;

// A plug going in and out meets the body at its base: the soft parts of that body take the knock and swing, and the
// plug's own body a smaller one. One meeting, one knock; a plug held still at the base gives none.
internal sealed partial class LinkEngine
{
    /// <summary> How fast the base has to come to the body for a knock, and how fast for a full one, in metres a second. </summary>
    public const float ImpactFrom = 0.05f, ImpactFull = 0.6f;

    /// <summary> How much of the plug may still be outside for its base to count as at the body: at least this many metres, or this share of its length. </summary>
    private const float BaseTouch = 0.006f, BaseTouchShare = 0.04f;

    /// <summary> How much further out it has to go again before the next meeting counts: at least this many metres, or this share of its length. </summary>
    private const float BaseAway = 0.012f, BaseAwayShare = 0.08f;

    /// <summary> How close together two knocks may be, in seconds. </summary>
    private const float ImpactsApart = 0.12f;

    /// <summary> A full knock as a share of a full slap on the same soft parts; and the plug's own body's share of it. </summary>
    private const float ImpactShare = 0.55f, PlugSideShare = 0.3f;

    /// <summary> How often the log says how the knocks go, in seconds. </summary>
    private const float ImpactNoteEvery = 5f;

    private static readonly string[] Sides = ["l", "r"];

    /// <summary> Watches how much of the plug is still outside: the base coming to the body with speed is a knock. </summary>
    private void CheckImpact(SocketState socket, bool ready, float dt)
    {
        var e = socket.Enter;
        e.SinceImpact += dt;
        if (e.Plug is not { } plug)
        {
            e.LastOutside = -1f;
            e.Approach = 0f;
            return;
        }

        var outside = e.Outside;
        if (e.LastOutside >= 0f && dt > 0f)
            e.Approach = MathF.Max((e.LastOutside - outside) / dt, e.Approach * MathF.Exp(-dt / 0.1f));
        e.LastOutside = outside;

        var touch = MathF.Max(BaseTouch, BaseTouchShare * e.Length);
        if (outside >= touch + MathF.Max(BaseAway, BaseAwayShare * e.Length))
            e.Armed = true;

        if (!e.Armed || outside > touch)
            return;

        // At the body: a knock if it came fast enough, and in any case none again until it has been out.
        e.Armed = false;
        if (!ready || e.Light || !socket.Setup.Impacts || e.Approach < ImpactFrom || e.SinceImpact < ImpactsApart)
            return;

        var strength = DeformMath.SmoothStep(ImpactFrom, ImpactFull, e.Approach) * e.Strength;
        if (strength <= 0f)
            return;

        e.SinceImpact = 0f;
        Impact(socket, plug, strength);
    }

    /// <summary> The knock itself: the socket's body takes it along the way in, the plug's body a smaller one the other way. </summary>
    private void Impact(SocketState socket, PlugState plug, float strength)
    {
        Impacts.Add(new EnterImpact(socket, plug, strength));
        var e = socket.Enter;
        var body = socket.Owner;
        body.React.Knock = MathF.Max(body.React.Knock, strength);
        var mouth = socket.Setup.Template == PartTemplates.Mouth;
        if (body.Editor is { } editor)
            KnockBody(body, editor, editor.ToModel(socket.WorldPos), e.InwardModel, strength, mouth);

        var owner = plug.Owner;
        if (owner.Editor is { } own && !owner.NoAdult)
        {
            var back = own.DirectionToModel(-socket.WorldIntoBody);
            if (!socket.HasIntoBody || back.LengthSquared() < 1e-8f)
                back = -Vector3.Normalize(own.DirectionToModel(plug.InwardWorld));
            KnockBody(owner, own, plug.Rest[0].Pos, back, strength * PlugSideShare, mouth: false);
        }

        e.ImpactCount++;
        e.ImpactHardest = MathF.Max(e.ImpactHardest, strength);
        var now = enterClock;
        if (now - e.ImpactNoted >= ImpactNoteEvery)
        {
            Note?.Invoke($"{plug.Owner.Label} \"{plug.Setup.Name}\" meets {body.Label} \"{socket.Setup.Name}\" at its base: {e.ImpactCount} knock(s), the hardest {e.ImpactHardest * 100f:F0} %");
            e.ImpactNoted = now;
            e.ImpactCount = 0;
            e.ImpactHardest = 0f;
        }
    }

    /// <summary>
    /// One body takes a knock at a point, pushed along a way in its model space: its butt, thighs, belly and chest
    /// swing where it has the bones for them, and the upper body sways a little with a hard one. A mouth's body nods
    /// instead. As soft as its owner set it.
    /// </summary>
    private void KnockBody(Member body, PoseEditor editor, Vector3 at, Vector3 push, float strength, bool mouth)
    {
        var give = Math.Clamp(body.Setup.Give, 0f, 1.5f);
        if (give <= 0f || strength <= 0f || push.LengthSquared() < 1e-8f)
            return;

        push = Vector3.Normalize(push);
        var amount = strength * give * ImpactShare;
        if (mouth)
        {
            GivesFor(body, SoftParts.Head, string.Empty, giveScratch);
            Kick(editor, giveScratch, SoftParts.Head, at, push, amount * 0.5f, string.Empty);
            if (SoftParts.For(PartTemplates.Chest) is { } bust)
            {
                foreach (var side in Sides)
                {
                    GivesFor(body, bust, side, giveScratch);
                    Kick(editor, giveScratch, bust, at, push, amount * 0.6f, string.Empty);
                }
            }

            return;
        }

        foreach (var template in new[] { PartTemplates.Butt, PartTemplates.Thighs, PartTemplates.Belly, PartTemplates.Chest })
        {
            if (SoftParts.For(template) is not { } part)
                continue;

            foreach (var side in Sides)
            {
                GivesFor(body, part, side, giveScratch);
                Kick(editor, giveScratch, part, at, push, amount, string.Empty);

                // One in the middle is one bone, whichever side asked for it.
                if (!SoftParts.Sided(part.Bones[0], side).Equals(SoftParts.Sided(part.Bones[0], "x"), StringComparison.Ordinal))
                    continue;
                break;
            }
        }

        var carried = DeformMath.SmoothStep(0.3f, 0.9f, strength) * strength * 0.5f;
        if (carried > 0f)
        {
            GivesFor(body, SoftParts.Trunk, string.Empty, giveScratch);
            Kick(editor, giveScratch, SoftParts.Trunk, at, push, carried * give, string.Empty);
        }
    }
}
