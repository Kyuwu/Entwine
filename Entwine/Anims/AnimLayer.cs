using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Deform;

namespace Entwine.Anims;

/// <summary>
/// The animation that plays on bodies of the scene: which body has which place in it, and how fast its clock goes. The service (<c>AnimService</c>) says what is to play from the game's
/// main thread, and the deformer has it laid in the render hook before anything else looks at the bodies. Bodies are known by their names, so one that is drawn anew, or made anew as in
/// group pose, goes on where the others are. Every call with the deformer's gate held; nothing new is made in a frame.
/// </summary>
internal sealed class AnimLayer
{
    /// <summary> What Sync, Line up and the menu say while they leave the two alone. </summary>
    public const string Words = "An animation plays.";

    /// <summary> How long a body has to be another one than the animation was made to measure for before that counts, in seconds: one that is drawn anew changes a few times in a moment. </summary>
    private const float AnotherFor = 0.4f;

    private readonly AnimPlay play = new();
    private readonly string[] names = new string[AnimPlay.Most];
    private readonly Member?[] on = new Member?[AnimPlay.Most];
    private readonly AnimBody[] fits = new AnimBody[AnimPlay.Most];
    private float another;

    // What is to begin once somebody else has left the place it needs.
    private IReadOnlyList<FittedMotion>? next;
    private string[] nextNames = [];
    private AnimBody[] nextFits = [];

    private string[] asked = [];
    private AnimBody?[] seen = [];

    private float share, shareVelocity;

    public AnimLayer() => Array.Fill(names, string.Empty);

    /// <summary> Why nothing is laid any more, in words for the log; null while it works. </summary>
    public string? Failure { get; private set; }

    /// <summary> It plays, or is about to: not stopped. </summary>
    public bool Plays => play.Playing || next != null;

    /// <summary> Somebody is still shown in it, if only on the way back. </summary>
    public bool Shows => play.Shows || next != null;

    /// <summary> How far its clock is, in its own seconds; and how fast that goes: 1 as it was made. </summary>
    public double Clock => play.Clock;
    public float Speed { get; private set; } = 1f;

    /// <summary> How fast it goes while no pace is set: as the user set the speed of their own animations. </summary>
    public float Rest { get; set; } = 1f;

    /// <summary> One of the bodies it plays on has other bones or another size than it was made to measure for, and has had them for a moment. </summary>
    public bool Another => another > AnotherFor;

    /// <summary> Where the user's own body stood when it was last laid, and the way it faced (radians); not finite before. </summary>
    public (Vector3 At, float Facing) Spot { get; private set; } = (new Vector3(float.NaN), 0f);

    /// <summary> Which opening it is made for (a ready-made one, <see cref="PartTemplates"/>), empty for none; who goes in and who takes. </summary>
    public string Opening { get; private set; } = string.Empty;
    public string Gives { get; private set; } = string.Empty;
    public string Takes { get; private set; } = string.Empty;

    // ---- the bodies, before it can be made to measure ----

    /// <summary> It is still asked how some bodies are made. </summary>
    public bool Asks => asked.Length > 0;

    /// <summary> Asks how these bodies are made, and forgets who was asked for before: seen at the next frame that has them all drawn. </summary>
    public void Ask(params string[] who) => (asked, seen) = (who, new AnimBody?[who.Length]);

    /// <summary> The bodies asked for, in that order, once: null while they were not all seen. </summary>
    public AnimBody[]? TakeSeen()
    {
        if (seen.Length == 0 || Array.Exists(seen, body => body == null))
            return null;

        var all = Array.ConvertAll(seen, body => body!.Value);
        (asked, seen) = ([], []);
        return all;
    }

    private void Look(IReadOnlyList<Member> members)
    {
        for (var i = 0; i < asked.Length; i++)
        {
            if (seen[i] == null && Find(members, asked[i]) is { Editor: { Ready: true } editor } member && AnimPose.BonesOf(editor, member.Race) is { } bones)
                seen[i] = new AnimBody(bones, editor.RootScale.Y, TakesPart(member));
        }
    }

    /// <summary> Whether an animation may ever be laid on this body, everyday ones too: not on a Lalafell or a child, and not on one of which that was not read. </summary>
    private static bool TakesPart(Member member) => !member.NoAdult && !Bodies.TakesNoPart(member.Race);

    // ---- playing ----

    /// <summary> Plays this from now on in place of what plays: everybody goes there from how they are shown. <paramref name="who"/> has whom each part of the cast is for and <paramref name="bodies"/>
    /// what it was made to measure for. <paramref name="goesOn"/>: the same animation with the parts or the bodies changed, so it goes on where it is. </summary>
    public void Begin(IReadOnlyList<FittedMotion> cast, string[] who, AnimBody[] bodies, bool goesOn = false)
    {
        if (Failure != null)
            return;

        (next, another) = (null, 0f);
        for (var i = 0; i < who.Length; i++)
        {
            // Somebody else is still on their way out of this place, and would snap there: they go first.
            if (names[i].Length == 0 || names[i] == who[i] || !play.ShowsOn(i))
                continue;

            play.Stop();
            (next, nextNames, nextFits) = (cast, who, bodies);
            return;
        }

        for (var i = 0; i < who.Length; i++)
            (names[i], fits[i]) = (who[i], bodies[i]);
        if (goesOn && play.Playing)
            play.Swap(cast);
        else
            play.Start(cast);
    }

    /// <summary> Says which opening it is made for, for as long as it plays; empty for none. </summary>
    public void Meant(string opening, string gives, string takes) => (Opening, Gives, Takes) = (opening, gives, takes);

    /// <summary> Everybody goes back to what the game has them do. </summary>
    public void Stop()
    {
        next = null;
        play.Stop();
        Meant(string.Empty, string.Empty, string.Empty);
        (asked, seen) = ([], []);
    }

    /// <summary> Lets go of everybody at once: the bodies are gone, or Entwine is. </summary>
    public void Drop()
    {
        Stop();
        play.Drop();
        Array.Fill(names, string.Empty);
        Array.Clear(on);
        (share, shareVelocity, Speed) = (0f, 0f, Rest);
    }

    /// <summary> Something in it went wrong: it lets go, and lays nothing any more until Entwine is loaded again. </summary>
    public void Fail(string why)
    {
        Failure ??= why;
        Drop();
    }

    /// <summary> Once a frame, before <see cref="Frame"/> or after it: the pace of intimate mode while it is on, eased to and back from. </summary>
    public void Pace(bool paced, float pace, float dt)
    {
        share = Math.Clamp(DeformMath.Ease(share, paced ? 1f : 0f, ref shareVelocity, dt, PaceModel.EaseFor), 0f, 1f);
        Speed = Rest + (PaceModel.Clamp(pace) - Rest) * share;
    }

    /// <summary> Once a frame, right after the editors began: time goes on, and everybody it plays on is laid as they have it now. <paramref name="time"/>: how fast the game's own time goes
    /// for the user, 0 while group pose holds everything still. </summary>
    public void Frame(IReadOnlyList<Member> members, float dt, float time = 1f)
    {
        for (var i = 0; i < members.Count; i++)
            members[i].Animated = members[i].Laid = members[i].Everyday = false;
        if (Failure != null)
            return;

        if (asked.Length > 0)
            Look(members);
        if (next != null && !play.Shows)
            Begin(next, nextNames, nextFits);
        if (!play.Shows)
            return;

        // Looked at before anybody is laid. Where one of them is drawn as a body that takes no part, as after a redraw, it is over for all in this same frame, without a way back.
        for (var i = 0; i < names.Length; i++)
        {
            if (names[i].Length == 0)
                continue;

            on[i] = Find(members, names[i]);
            if (!play.ShowsOn(i) || on[i] is not { Editor.Ready: true } drawn || TakesPart(drawn))
                continue;

            Drop();
            return;
        }

        play.Step(dt, Speed * (float.IsFinite(time) ? Math.Clamp(time, 0f, 1f) : 1f));
        var other = false;
        for (var i = 0; i < names.Length; i++)
        {
            if (names[i].Length == 0 || on[i] is not { Editor: { Ready: true } editor } member)
                continue;

            play.Tell(i, member, play.Lay(i, editor));
            if (!member.Animated)
                continue;

            other |= member.Race != fits[i].Bones.Model || editor.BonesIn(0) != fits[i].Bones.Names.Length || MathF.Abs(editor.RootScale.Y - fits[i].Size) > 0.01f;
            if (member.IsLocal)
                Spot = (editor.GameRootPosition, LineUpMath.Yaw(editor.GameRootRotation));
        }

        another = other ? another + (float.IsFinite(dt) ? Math.Clamp(dt, 0f, 0.25f) : 0f) : 0f;
    }

    /// <summary> The body of this name that it plays on this frame; null when it does not. </summary>
    public Member? Playing(string name)
    {
        for (var i = 0; name.Length > 0 && i < names.Length; i++)
        {
            if (names[i] == name && on[i] is { Animated: true } member)
                return member;
        }

        return null;
    }

    /// <summary> By what is played, or about to be, somebody stands on their own feet in it (<see cref="FittedMotion.OnFeet"/>). </summary>
    public bool OnFeet(string name)
    {
        var at = Array.IndexOf(next != null ? nextNames : names, name);
        return at >= 0 && (next != null ? next[at] : play.MotionOf(at)) is { OnFeet: true };
    }

    private static Member? Find(IReadOnlyList<Member> members, string name)
    {
        for (var i = 0; i < members.Count; i++)
        {
            if (string.Equals(members[i].Label, name, StringComparison.Ordinal))
                return members[i];
        }

        return null;
    }
}
