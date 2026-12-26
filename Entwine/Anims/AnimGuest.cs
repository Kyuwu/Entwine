using System;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary>
/// Draws one of two who play an animation together where the other one stands, as Adjust does it (<see cref="PoseEditor.DrawAt"/>): a pair on the user's spot, or the user on the pair's. Only the
/// drawing, on this screen: where the game has the two is never written, and nobody else sees it. They go there and back softly, as a companion does (<see cref="WithYou"/>).
/// Bodies are known by their names. With the deformer's gate held; nothing new is made in a frame.
/// </summary>
internal sealed class AnimGuest
{
    /// <summary> With the host, or on the way there; and on the way back. </summary>
    private bool on, returns;

    /// <summary> How much of the way there or back is over, 0 to 1, and how much of what raises the host raises them too. </summary>
    private float ramp, raise;

    /// <summary> Where they were drawn as they set out, which need not be where the game has them: Adjust may have had them somewhere. And where they were drawn last. </summary>
    private (Vector3 At, Quaternion Turn) from, last;
    private bool sets;

    /// <summary> Where the host was drawn when they were last seen, how high the ground is there, and the way they face (radians): kept for a moment in which they are drawn anew. </summary>
    private Vector3 at = new(float.NaN);
    private float ground, facing;
    private PoseEditor? drawn;

    /// <summary> A body that is drawn anew, as when a sync plugin gives it new clothes, is somewhere else altogether for a few frames, mostly in the middle of the world: a leap this far, in metres, is
    /// only believed once it lasts this long, in seconds, and so is that somebody is too far away. </summary>
    private const float Leap = 2.5f, Lasts = 1.5f;
    private float leapt, far;

    /// <summary> Who is drawn elsewhere, or still on the way back, and whose spot that is; empty for nobody. </summary>
    public string Name { get; private set; } = string.Empty;
    public string Host { get; private set; } = string.Empty;

    public bool Shows => on || returns;

    /// <summary> How far they were drawn from where the game has them, the last time, in metres. </summary>
    public float Away { get; private set; }

    /// <summary> They could not be drawn there for a while now, as it is too far from where the game has them. </summary>
    public bool TooFar { get; private set; }

    /// <summary> Nobody else is still on the way back, who would snap there if this one were drawn elsewhere now. </summary>
    public bool FreeFor(string name) => !Shows || Name == name;

    /// <summary> From now on the one is drawn where the other stands. </summary>
    /// <param name="onFeet"> By the animation they stand on their own feet (<see cref="AnimLayer.OnFeet"/>). </param>
    public void Begin(string host, string name, bool onFeet)
    {
        if (on && Name == name && Host == host)
            return;

        if (!returns || Name != name)
            (sets, raise) = (true, onFeet ? 0f : 1f);
        else
            from = last;
        (Host, Name, at, leapt, far) = (host, name, new Vector3(float.NaN), 0f, 0f);
        (on, returns, ramp) = (true, false, 0f);
    }

    /// <summary> They go back to where the game has them. </summary>
    public void Stop()
    {
        if (!on)
            return;

        // Nobody saw them set out yet: then there is nothing to come back from.
        (on, returns, from, ramp) = (false, !sets, last, 0f);
    }

    /// <summary> The same at once, without a way back. </summary>
    public void Drop() => (drawn, on, returns, sets, Name, Host) = (null, false, false, false, string.Empty, string.Empty);

    /// <summary> Once a frame, after everything else that may draw somebody elsewhere and before the engine's step. </summary>
    public void Place(Member? host, Member? guest, bool onFeet, float dt)
    {
        drawn = null;
        (Away, TooFar) = (0f, false);
        if (!Shows)
        {
            (Name, Host) = (string.Empty, string.Empty);
            return;
        }

        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f;
        ramp = MathF.Min(1f, ramp + dt / (on ? WithYou.GoesIn : WithYou.BackIn));
        if (returns && ramp >= 1f)
        {
            returns = false;
            return;
        }

        if (host is { Editor: { Ready: true } theirs })
        {
            leapt = Vector3.Distance(theirs.RootPosition, at) > Leap ? leapt + dt : 0f;
            if (leapt == 0f || leapt > Lasts)
                (at, ground, facing, leapt) = (theirs.RootPosition, theirs.RootPosition.Y - host.Lift, LineUpMath.Yaw(theirs.CharacterRotation), 0f);
        }

        if (guest is not { Editor: { Ready: true } editor } || on && !float.IsFinite(at.X + at.Y + at.Z))
            return;

        // From where they are drawn by now, by Adjust too: that lets go of them in this very moment.
        if (sets)
            (from, sets) = ((editor.RootPosition, editor.CharacterRotation), false);
        var (to, turn) = (editor.GameRootPosition, editor.GameRootRotation);
        if (on)
        {
            // Both are laid as they are drawn, so shoes that raise the one raise the other as well; but whoever stands on their own feet in it stays on the ground.
            raise = Math.Clamp(raise + (onFeet ? -dt : dt) / WithYou.GoesIn, 0f, 1f);
            var own = ground + guest.Lift;
            to = at with { Y = own + (at.Y - own) * LineUpMath.Ease(raise) };
            turn = Quaternion.Normalize(LineUpMath.YawTurn(facing - LineUpMath.Yaw(turn)) * turn);
        }

        last = LineUpMath.Blend(from.At, from.Turn, to, turn, LineUpMath.Ease(ramp));
        if (!editor.DrawAt(last.At, last.Turn))
        {
            TooFar = on && (far += dt) > Lasts;
            return;
        }

        far = 0f;

        drawn = editor;
        Away = Vector3.Distance(last.At, editor.GameRootPosition);
    }

    /// <summary> After the engine's step, before the editors end: their bones are moved to where they are drawn. </summary>
    public void Bake()
    {
        var editor = drawn;
        drawn = null;
        editor?.BakeDrawnAt();
    }
}
