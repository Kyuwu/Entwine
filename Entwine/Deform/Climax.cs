using System;
using System.Collections.Generic;
using System.Numerics;

namespace Entwine.Deform;

// What two bodies show of a climax (see IntimateFlow.cs for when and how much): the plug swells from its base to its
// tip with each pulse and its body pushes in a little; the body it is in opens and bulges with each of them, arches,
// shivers and trembles more; both make the face of it, and both breathe deep afterwards. Small moves on top of the
// animation, only ever a body's own bones on each screen, all of it nothing while no climax is set.

/// <summary> What a body is to show of a climax this frame. All 0 for none, which is how it comes. Set by the host each frame for both of a couple. </summary>
internal struct ClimaxBody
{
    /// <summary> How far the climax has come, 0 to 1: half by the end of the build-up, all of it through the pulses, fading out afterwards. </summary>
    public float Level;

    /// <summary> The pulse that goes on: how strong it is (0 for none), how many seconds it has gone on, and its number in this climax from 1. </summary>
    public float PulseStrength, PulseTau;
    public int PulseNumber;

    /// <summary> What the body does with the pulse, 0 to 1 by how strong: up in a moment and down again. </summary>
    public float Beat;

    /// <summary> How far the body whose plug is in presses its hips in, 0 to 1: in as the climax begins, out again in the first seconds after. </summary>
    public float Press;

    /// <summary> How much of the climax's face shows, 0 to 1. </summary>
    public float Face;

    /// <summary> The breath after the climax: how far the chest is risen this frame, in degrees; 0 for none. </summary>
    public float Breath;

    /// <summary> This body's plug is the one that is in; otherwise it is the body entered. </summary>
    public bool Gives;

    /// <summary>
    /// With no looping animation to slow down or speed up, the body whose plug is in rocks its hips in and out by
    /// itself at the pace picked: how far in they are this frame, in metres; 0 for none.
    /// </summary>
    public float Rock;

    /// <summary> How fast the trembling and its breath go against their usual, by the pace picked; 0 for as usual. </summary>
    public float Rate;

    /// <summary>
    /// How much of intimate mode there is on this body, 0 to 1: 1 while it is on, fading as it ends. What a climax
    /// leaves in a body for a while (the fuller belly) goes by it, so it goes with everything else.
    /// </summary>
    public float Shown;

    public readonly bool Shows => Level > 0f || PulseStrength > 0f || Beat > 0f || Press > 0f || Face > 0f || Breath > 0f || Rock > 0f;

    /// <summary>
    /// What one of the two shows at a moment of the timeline, as much of it as <paramref name="shown"/> says (1 for
    /// all; it fades as intimate mode ends). Every amount fades by plain multiplying, so nothing goes faster for it
    /// than the fade itself.
    /// </summary>
    public static ClimaxBody From(in ClimaxNow now, bool gives, float shown = 1f)
    {
        shown = Math.Clamp(shown, 0f, 1f);
        if (shown <= 0f || now.Phase == IntimatePhase.Off)
            return new ClimaxBody { Gives = gives };

        return new ClimaxBody
        {
            Level = MathF.Max(now.Level, 0f) * shown,
            PulseStrength = now.Pulse >= 0 ? now.PulseStrength * shown : 0f,
            PulseTau = now.Pulse >= 0 ? now.PulseTau : 0f,
            PulseNumber = now.Pulse >= 0 ? now.Pulse + 1 : 0,
            Beat = MathF.Max(now.Body, 0f) * shown,
            Press = MathF.Max(now.Press, 0f) * shown,
            Face = MathF.Max(now.Face, 0f) * shown,
            Breath = Climax.Breath(now.After) * shown,
            Gives = gives,
            Shown = shown,
        };
    }
}

internal sealed partial class Member
{
    /// <summary> What this body is to show of a climax this frame: see <see cref="ClimaxBody"/>. Set by the host; none unless it is. </summary>
    public ClimaxBody Climax;
}

internal sealed partial class ReactState
{
    /// <summary> How much of the climax this body shows, 0 to 1: all of it but during a one-off emote, eased so it never stops at once. </summary>
    public float ClimaxGate = 1f, ClimaxGateVelocity;

    /// <summary> How much of it shows by this body's own "Climax" switch, 0 to 1, eased as well. The rocking and the pace go on without it. </summary>
    public float ClimaxPart = 1f, ClimaxPartVelocity;

    /// <summary> What this body was handed last while its "Climax" switch was on: as the switch goes off it ebbs from there, whatever it is handed then. </summary>
    public ClimaxBody ClimaxSeen;

    /// <summary> How much of the climax's face shows, eased. </summary>
    public float Peak, PeakVelocity;

    /// <summary> The pulse a shiver was last begun for. </summary>
    public int ClimaxPulse;

    /// <summary> Which of the two faces it makes, as of when it last had one to make: its plug is the one in, or it is the one entered. </summary>
    public bool PeakGives;
}

internal sealed partial class EnterState
{
    /// <summary> How much wider than itself the plug's swelling makes it at the entrance and at the tip this frame: 1 for no wider. </summary>
    public float PumpIn = 1f, PumpTip = 1f;

    /// <summary>
    /// What the opening goes by of <see cref="PumpIn"/>: the same a moment later, eased, so an opening never steps
    /// when the plug's body is not drawn for a moment in the middle of a pulse and comes back after it.
    /// </summary>
    public float PumpShown = 1f, PumpVelocity;

    /// <summary> How thick the plug itself is at the entrance, without its swelling; 0 until a plug has been in. </summary>
    public float GirthOwn;

    /// <summary> How much fuller the belly is for the pulses so far, 0 for none, going down slowly after; and the pulse last counted. </summary>
    public float Fill;
    public int FillPulse;

    /// <summary> What <see cref="Fill"/> was when the last pulse added to it, and how long ago that was, in seconds: it goes down from there to nothing. </summary>
    public float FillTop, FillAge;

    /// <summary> Whose plug's pulses filled it; none while it is empty. </summary>
    public Member? FillBy;

    /// <summary>
    /// How much of <see cref="Fill"/> shows this frame, 0 to 1: as much as both bodies still show of intimate mode and
    /// of their climax. It is all gone, and forgotten, the moment that is none.
    /// </summary>
    public float FillShown;
}

internal sealed partial class LinkEngine
{
    // How much the bodies move, at a "Climax" strength of 1 (CharacterSetup.ClimaxStrength, the one setting that
    // scales all of it). Chosen so a pulse reads as a body tensing, not as a jolt: with the first and strongest pulse
    // the head of the body entered goes 8 to 11 cm a second at the most (by where its trembling happens to be) and
    // the hips of the other 6 cm a second. A body's part in a pulse comes in a fifth of a second (Climax.BeatRise).
    // Measured in EnteringTests.Climax.cs.

    /// <summary> At a full climax: how much further the back arches and the rest of the reaction goes, as a share of a full reaction, held and with each pulse. </summary>
    public const float ClimaxArch = 0.35f, ClimaxArchBeat = 0.08f;

    /// <summary> How much more an excited body trembles at a full climax, as a share of its usual most. </summary>
    public const float ClimaxExcite = 0.6f;

    /// <summary> A shiver with each pulse is as strong as a usual one at its strongest, by how strong the pulse is. </summary>
    public const float ClimaxShiver = 1f;

    /// <summary> How far the hips of the body whose plug is in press in through the climax, and push in with each pulse, in metres on a body of usual size. </summary>
    public const float ClimaxPress = 0.012f, ClimaxPush = 0.008f;

    /// <summary> How much more the belly bulges for a swelling at the tip as thick again as the plug; and how much fuller it stays for each pulse, gone again this many seconds after the last. </summary>
    public const float BulgeWithPump = 1.6f, FillAPulse = 0.06f, FillFades = 20f;

    /// <summary> How far the two bones below the base draw up with each pulse, in metres. </summary>
    public const float DrawUp = 0.004f;

    /// <summary> How closely an opening follows the swelling that passes through it, in seconds: at once to the eye, but never in one frame. </summary>
    private const float PumpFollows = 0.06f;

    /// <summary>
    /// How long the climax takes to go from a body that starts a one-off emote, as adult content is switched off or as
    /// its own "Climax" switch goes off, and to come back after, in seconds: as quick as a reaction goes for an emote,
    /// never a snap.
    /// </summary>
    private const float ClimaxGateTime = 0.45f;

    private static readonly string[] BelowBase = ["iv_kougan_l", "iv_kougan_r"];

    /// <summary>
    /// What a body shows of its climax this frame: none on a body that takes no part in adult content, and none (eased)
    /// without adult content, during a one-off emote, or with its own "Climax" switch off. How much its body moves goes
    /// by its "Climax" strength; its face does not.
    /// </summary>
    private static ClimaxBody ClimaxOf(Member member)
    {
        var c = member.Climax;
        var react = member.React;
        if (!member.Setup.Climax && react.ClimaxPart > 0f)
        {
            // Its switch has just gone off: what it showed ebbs away from where it was; the rocking and the pace stay.
            var was = react.ClimaxSeen;
            (was.Rock, was.Rate) = (c.Rock, c.Rate);
            c = was;
        }

        var gate = react.ClimaxGate;
        if (member.NoAdult || !c.Shows || gate <= 0f)
            return default;

        var part = gate * react.ClimaxPart;
        var by = part * Math.Clamp(member.Setup.ClimaxStrength, 0f, CharacterSetup.MaxClimaxStrength);
        c.Level *= by;
        c.PulseStrength *= by;
        c.Beat *= by;
        c.Press *= by;
        c.Breath *= by;
        c.Face *= part;
        c.Rock *= gate;
        return c;
    }

    /// <summary> Each frame, before anything of a climax is written: how much of it a body shows, and a shiver for each new pulse. </summary>
    private void SettleClimax(Member member, float dt)
    {
        var react = member.React;
        react.ClimaxGate = DeformMath.Ease(react.ClimaxGate, member.InEmote || !AllowAdult ? 0f : 1f, ref react.ClimaxGateVelocity, dt, ClimaxGateTime);
        react.ClimaxPart = DeformMath.Ease(react.ClimaxPart, member.Setup.Climax ? 1f : 0f, ref react.ClimaxPartVelocity, dt, ClimaxGateTime);
        if (member.Setup.Climax)
            react.ClimaxSeen = member.Climax;
        var c = ClimaxOf(member);
        if (c.Face > 0f)
            react.PeakGives = c.Gives;
        react.Peak = DeformMath.Ease(react.Peak, member.Setup.ClimaxFace ? c.Face : 0f, ref react.PeakVelocity, dt, 0.12f);
        if (c.PulseNumber == react.ClimaxPulse)
            return;

        // A new pulse: the body entered shivers with it, where it reacts at all.
        react.ClimaxPulse = c.PulseNumber;
        if (c.PulseNumber > 0 && c.PulseStrength > 0f && !c.Gives && member.Setup.Reacts)
        {
            react.Shiver = ClimaxShiver * c.PulseStrength;
            react.ShiverTime = 0f;
            react.SinceShiver = 0f;
        }
    }

    /// <summary>
    /// The hips of the body whose plug is in press in a little through the climax and push in with each pulse, where
    /// that body reacts at all; the feet stay where they stand. The rocking with nothing looping goes by its own switch.
    /// </summary>
    private static bool PushHips(Member member, PoseEditor editor, in ClimaxBody c)
    {
        if (!c.Gives)
            return false;

        var metres = (member.Setup.Reacts ? ClimaxPress * c.Press + ClimaxPush * c.Beat : 0f) + c.Rock;
        if (metres <= 1e-5f)
            return false;

        // The way in: into the socket its plug has, or failing that the way the plug points.
        var way = Vector3.Zero;
        foreach (var plug in member.Plugs)
        {
            if (!plug.Found || plug.Count < 2 || plug.Setup.Template == PartTemplates.Tongue)
                continue;

            var toward = plug.Target != null && plug.Solved ? editor.DirectionToModel(plug.InwardWorld) : plug.Rest[1].Pos - plug.Rest[0].Pos;
            if (toward.LengthSquared() > 1e-10f && float.IsFinite(toward.X + toward.Y + toward.Z))
            {
                way = Vector3.Normalize(toward);
                if (plug.Target != null)
                    break;
            }
        }

        var hips = editor.Find("j_kosi");
        if (way == Vector3.Zero || !hips.Valid || !editor.TryGet(hips, out var now))
            return false;

        var move = way * (metres / MathF.Max(editor.WorldPerModel, 1e-4f));
        var left = editor.Find("j_asi_a_l");
        var right = editor.Find("j_asi_a_r");
        editor.MoveSubtree(hips, now.Pos, now.Pos + move, Quaternion.Identity, includeSelf: true, exclude: left);

        // The right leg went along: moved back exactly.
        if (right.Valid && editor.IsDescendant(right.Partial, right.Index, hips.Index) && editor.TryGet(right, out var leg))
            editor.MoveSubtree(right, leg.Pos, leg.Pos - move, Quaternion.Identity, includeSelf: true, exclude: BoneRef.None);
        return true;
    }

    /// <summary> The breath after a climax: the chest rises and falls, deep and quick at first. </summary>
    private static bool AfterBreath(PoseEditor editor, in BodyFrame body, in ClimaxBody c)
    {
        var degrees = c.Breath * (c.Gives ? 0.8f : 1f);
        if (degrees <= 1e-4f)
            return false;

        var spine = editor.Find("j_sebo_b").Valid ? "j_sebo_b" : "j_sebo_a";
        return TurnBone(editor, spine, body.Side, -degrees * DeformMath.RadiansPerDegree);
    }

    /// <summary>
    /// After the plugs are bent: the plug of a body in its climax swells, a swelling that travels from its base to its
    /// tip with each pulse, on a plug a little thicker throughout; and the two bones below its base draw up with each.
    /// Each bone only grows across the plug, never along it, so the plug is where it was and as long.
    /// </summary>
    private void WritePump(PlugState plug)
    {
        var owner = plug.Owner;
        if (!owner.Ready || owner.Editor is not { } editor || !plug.Found || plug.Count < 2 || !plug.Setup.Enabled || plug.Setup.Template == PartTemplates.Tongue)
            return;

        var c = ClimaxOf(owner);
        if (!c.Gives || (c.Level <= 0f && c.PulseStrength <= 0f))
            return;

        // The chain as it is now, bent or not: how far along it each bone's own piece of skin lies.
        var n = plug.Count;
        Span<Xform> now = stackalloc Xform[PlugSolver.MaxBones];
        Span<float> piece = stackalloc float[PlugSolver.MaxBones];
        for (var i = 0; i < n; i++)
        {
            if (!editor.TryGet(plug.Chain[i], out now[i]))
                return;
        }

        var length = 0f;
        for (var i = 0; i < n; i++)
        {
            piece[i] = i + 1 < n ? Vector3.Distance(now[i].Pos, now[i + 1].Pos) : piece[Math.Max(i - 1, 0)] * MathF.Max(plug.Setup.TipLength, 0f);
            length += piece[i];
        }

        if (!(length > 1e-5f))
            return;

        var from = 0f;
        for (var i = 0; i < n; i++)
        {
            var along = (from + 0.5f * piece[i]) / length;
            from += piece[i];
            var girth = Climax.Girth(along, c.Level, c.PulseTau, c.PulseStrength);
            if (MathF.Abs(girth - 1f) < 1e-5f)
                continue;

            var line = i + 1 < n ? now[i + 1].Pos - now[i].Pos : now[i].Pos - now[i - 1].Pos;
            var swollen = new Xform(now[i].Pos, now[i].Rot, Across(now[i], line, girth));
            if (PoseEditor.CanWrite(swollen))
                editor.Set(plug.Chain[i], swollen);
        }

        if (c.Beat <= 1e-4f)
            return;

        foreach (var name in BelowBase)
        {
            var bone = editor.Find(name);
            if (!bone.Valid || !editor.TryGet(bone, out var hangs))
                continue;

            var toBase = now[0].Pos - hangs.Pos;
            if (toBase.LengthSquared() < 1e-10f)
                continue;

            var drawn = new Xform(hangs.Pos + Vector3.Normalize(toBase) * (DrawUp * c.Beat / MathF.Max(editor.WorldPerModel, 1e-4f)), hangs.Rot, hangs.Scale);
            if (PoseEditor.CanWrite(drawn))
                editor.Set(bone, drawn);
        }
    }

    /// <summary> A plug in its climax tells its socket how much its swelling widens it at the entrance and at the tip this frame. </summary>
    private void OfferPump(PlugState plug, EnterState e, float alongAtEntrance)
    {
        var c = ClimaxOf(plug.Owner);
        if (!c.Gives || (c.Level <= 0f && c.PulseStrength <= 0f))
            return;

        e.PumpIn = e.Depth > 0f ? Climax.Girth(Math.Clamp(alongAtEntrance, 0f, 1f), c.Level, c.PulseTau, c.PulseStrength) : 1f;
        e.PumpTip = Climax.Girth(1f, c.Level, c.PulseTau, c.PulseStrength);

        // Each pulse leaves the belly a little fuller once it has come to the tip.
        if (c.PulseNumber > 0 && c.PulseNumber != e.FillPulse && c.PulseTau >= Climax.TipAt && e.Depth > 0f)
        {
            e.FillPulse = c.PulseNumber;
            e.Fill = e.FillTop = e.Fill + FillAPulse * c.PulseStrength;
            e.FillAge = 0f;
            e.FillBy = plug.Owner;
        }
        else if (c.PulseNumber == 0)
        {
            e.FillPulse = 0;
        }
    }

    /// <summary> Each frame, once the plugs have said what they do: the opening follows the swelling at its entrance, a moment behind. </summary>
    private static void FollowPump(EnterState e, float dt)
    {
        e.PumpShown = DeformMath.Ease(e.PumpShown, e.PumpIn, ref e.PumpVelocity, dt, PumpFollows);
        if (!float.IsFinite(e.PumpShown))
            (e.PumpShown, e.PumpVelocity) = (1f, 0f);
        if (e.GirthOwn > 0f)
            e.Girth = Math.Clamp(e.GirthOwn * e.PumpShown, 0.25f, 4f);
    }

    /// <summary>
    /// Each frame: what the pulses left in the belly goes down again, slowly at first, and is gone <see cref="FillFades"/>
    /// seconds after the last of them. It shows only as much as both bodies still show of intimate mode and of their
    /// climax, so it goes with all the rest as a switch goes off, as adult content goes off, in a one-off emote and as
    /// the mode ends; and once none of that is left it is gone, and does not come back with them.
    /// </summary>
    /// <param name="body"> The body whose socket it is. </param>
    private static void FadeFill(Member body, EnterState e, float dt)
    {
        e.FillShown = e.FillTop > 0f && e.FillBy is { } by ? MathF.Min(ClimaxShown(body), ClimaxShown(by)) : 0f;
        if (e.FillTop <= 0f || !(e.FillShown > 0f))
        {
            EmptyFill(e);
            return;
        }

        e.FillAge += MathF.Max(dt, 0f);
        e.Fill = e.FillTop * (1f - DeformMath.SmoothStep(0f, FillFades, e.FillAge));
        if (e.FillAge >= FillFades || !float.IsFinite(e.Fill))
            EmptyFill(e);
    }

    private static void EmptyFill(EnterState e)
    {
        e.Fill = e.FillTop = e.FillAge = e.FillShown = 0f;
        e.FillBy = null;
    }

    /// <summary> How much of intimate mode and of its climax a body shows right now, 0 to 1: none without adult content, during a one-off emote or with its own "Climax" switch off, eased as each of those comes. </summary>
    private static float ClimaxShown(Member member)
        => member.NoAdult ? 0f : Math.Clamp(member.Climax.Shown, 0f, 1f) * member.React.ClimaxGate * member.React.ClimaxPart;

    /// <summary> How much bigger a bulge is for the plug's climax: with the swelling at the tip, and for the pulses so far. </summary>
    private static float BulgeForPump(EnterState e) => (1f + BulgeWithPump * MathF.Max(e.PumpTip - 1f, 0f)) * (1f + e.Fill * e.FillShown);
}

/// <summary>
/// Intimate mode on one screen, in one place for everybody who needs it: the windows (is it on, who with, the pace,
/// which buttons do anything), the toys (the climax's own pattern), pairing (what to tell the partner, and what the
/// partner said) and the host that sets the animations' speed and hands the engine what the two bodies show. Fed once
/// a frame with what the engine saw; knows nothing of the game.
/// </summary>
internal sealed class IntimateState
{
    /// <summary> How long everything of it takes to fade when it ends, in seconds. </summary>
    public const float FadeFor = 0.6f;

    public readonly IntimateWatch Watch = new();
    public readonly IntimateFlow Flow = new();

    /// <summary> On right now. </summary>
    public bool Active => Watch.Active;

    /// <summary> Who with, while it is on. </summary>
    public object? Partner => Watch.Partner;

    /// <summary> Whose body still shows it: the partner while it is on, and the one it was on with until it has faded out. </summary>
    public object? ShownPartner { get; private set; }

    /// <summary> The user's own plug is the one that is in; otherwise the user's body is the one entered. </summary>
    public bool Gives { get; private set; }

    /// <summary> Where the flow is this frame; <see cref="IntimatePhase.Off"/> while it is not on. </summary>
    public FlowNow Now { get; private set; } = new(IntimatePhase.Off, IntimatePace.Start, 1f, Climax.None, false, false, false, false);

    /// <summary> Who changed the flow last and what they did; nothing as intimate mode begins. For the window's one line. </summary>
    public IntimateWho LastBy { get; private set; }
    public IntimateDid LastDid { get; private set; }

    /// <summary> How long after the partner's screen last said "on" the two still count as in step, in seconds: it says so once a second. </summary>
    public const float InStepFor = 3.5f;

    private long partnerOnAt = long.MinValue;

    /// <summary>
    /// The partner's Entwine takes a socket picked in the menu: its record says it knows Sync or Line up, which came in
    /// the same version (1.0). False for one from before, as their last record said: there a pick moves the plug only on
    /// this screen. Only says anything while <see cref="InStep"/>.
    /// </summary>
    public bool PartnerTakesPicks { get; private set; }

    /// <summary> How much of it shows, 0 to 1: 1 while it is on, fading to 0 after. What the theme and the speed go by. </summary>
    public float Shown { get; private set; }

    /// <summary> The speed the two bodies' animations play at this frame: the flow's while it is on, back to 1 as it fades. </summary>
    public float Speed => 1f + (Now.Speed - 1f) * Shown;

    /// <summary>
    /// With no looping animation playing, the body whose plug is in rocks its hips by itself, so the pace has
    /// something to set: off unless switched on. How far in a stroke goes, in metres, and how many strokes a second at
    /// the animation's own pace.
    /// </summary>
    public bool RockWhenStill;
    public const float RockDepth = 0.035f, RockHertz = 0.6f;

    private float rock, rockVelocity, rockTurns;

    /// <summary> A change the partner has not been told yet; whoever tells them sets it back. </summary>
    public bool Dirty;

    /// <summary> Which socket the plug that is in goes into, as the one whose plug it is picked it in the menu (IntimatePick.cs). </summary>
    public readonly IntimatePick Socket = new();

    /// <summary> The two sockets of the body entered as the plug that is in has them, handed over by the host each frame: what the menu shows and a pick goes by. </summary>
    public PickSockets Sockets;

    /// <summary> How long the menu says that a socket pressed for is out of reach, in seconds. </summary>
    public const float OutOfReachFor = 4f;

    // The last socket pressed for that was out of reach, and when.
    private SocketPick refused;
    private long refusedAt = long.MinValue;

    private float shownVelocity;
    private ClimaxNow last = Climax.None;
    private bool lastGives;

    // What the bodies still show of a climax the flow has let go of, or that another took the place of. One that was
    // had ("Again") plays on to its end on the bodies: the face and the body settle as if nothing was pressed. One let
    // go of before it was over (held back with "Slower", on this screen or the partner's, also when the partner's
    // word comes in the middle of a pulse; or put aside for a newer one) ebbs away from where it was, and the pulse
    // that was going on plays out, weaker, with no other after it. Told by when its build-up began as the bodies
    // showed it (never: none), which climax that was, how far into it the flow let go, in seconds, and the pace it
    // was at. And the breath after a climax goes on to its end whatever is pressed: from when the last was over.
    private long shownAt = long.MinValue, tailAt = long.MinValue, breathAt = long.MinValue;
    private int shownNumber;
    private float tailCut, tailPace = 1f, shownPace = 1f;

    // What the bodies were shown last frame, so that nothing of it is ever gone faster than it can go by itself.
    private float lastLevel, lastFace, lastPress;

    /// <summary>
    /// The fastest how far the climax has come, its face and the press of the hips ever go down on the bodies, as a
    /// share of the whole a second: above anything the timeline or an ebb does by itself (1 a second at the most), so
    /// it only holds where something would be gone at once.
    /// </summary>
    public const float DropMost = 1.5f;

    /// <summary> How long a build-up that was held back takes to ebb from the bodies, in seconds. </summary>
    public const float EbbFor = 1.5f;

    /// <summary> How long after a climax a body is still settling (the face, the press of the hips, how far it had come), in seconds: after that only the breath is left. </summary>
    public const float SettleFor = 6f;

    /// <summary> One frame. </summary>
    /// <param name="seen"> What the engine saw of the user's own body last frame. </param>
    /// <param name="gives"> The user's own plug is the one in. </param>
    /// <param name="now"> Microseconds on a fine clock that only goes up (see <see cref="IntimateFlow"/>). </param>
    public void Step(in IntimateSeen seen, bool gives, long now, float dt)
    {
        // From the press of "Climax" the build-up counts as begun: the short lead before it is part of it, so being
        // out for a while never ends intimate mode between the press and the climax.
        var was = Watch.Active;
        var phase = !was ? IntimatePhase.Off : Now.Phase == IntimatePhase.Flow && Flow.HasClimax ? IntimatePhase.Build : Now.Phase;
        var on = Watch.Step(seen, phase, dt);
        if (on && !was)
        {
            Flow.Reset();
            Socket.Reset();
            refusedAt = long.MinValue;
            Dirty = true;
            (LastBy, LastDid) = (IntimateWho.Nobody, IntimateDid.Nothing);
            partnerOnAt = long.MinValue;
            shownAt = tailAt = breathAt = long.MinValue;
            lastLevel = lastFace = lastPress = 0f;
        }
        else if (!on && was)
        {
            Dirty = true;
            Socket.Reset();
        }

        if (on)
        {
            Gives = gives || (Gives && !seen.In);
            Now = Flow.Advance(now, dt);

            // The flow let go of its climax since the last frame (a press here, or the partner's), or another took
            // its place: the bodies go on from where they were. The same climax timed anew by the partner's screen is
            // still that climax, and is caught up with by the flow itself.
            if (shownAt != long.MinValue && (!Flow.HasClimax || Flow.ClimaxNumber != shownNumber))
                (tailAt, tailCut, tailPace) = (shownAt, Seconds(shownAt, now), shownPace);
            (shownAt, shownNumber, shownPace) = (Flow.ShownAt, Flow.ClimaxNumber, IntimatePace.Of(Flow.Step));
            if (Now.Climax.Phase == IntimatePhase.After)
                breathAt = Flow.ShownAt + (long)((Climax.BuildFor + (double)Climax.ClimaxFor) * 1_000_000.0);

            last = WithTail(Now.Climax, now, dt);
            lastGives = Gives;
            ShownPartner = Watch.Partner;
        }
        else
        {
            Now = new FlowNow(IntimatePhase.Off, Flow.Step, Now.Speed, last, false, false, false, false);
        }

        Shown = DeformMath.Ease(Shown, on ? 1f : 0f, ref shownVelocity, dt, on ? 0.3f : FadeFor);

        // Rocking: only while nothing loops, eased in and out, and as fast as the pace says (so it all but stops
        // through the pulses of a climax, and is slow afterwards).
        rock = DeformMath.Ease(rock, on && RockWhenStill && !seen.Loop ? 1f : 0f, ref rockVelocity, dt, 0.8f);
        rockTurns = rock > 0f ? rockTurns + dt * RockHertz * Now.Speed : 0f;
        if (!on && Shown <= 0f)
        {
            last = Climax.None;
            Now = new FlowNow(IntimatePhase.Off, Flow.Step, 1f, Climax.None, false, false, false, false);
            ShownPartner = null;
        }
    }

    private static float Seconds(long from, long to) => (float)((to - from) / 1_000_000.0);

    /// <summary>
    /// What the bodies show this frame: what the flow says, and on top of it what is left of the climax it let go of
    /// last. Only what a body shows is taken from that one (how far it has come, the face, the press of the hips and
    /// the breath after); the speed, the toys and the buttons are the flow's alone.
    /// </summary>
    private ClimaxNow WithTail(in ClimaxNow flow, long now, float dt)
    {
        // The breath after the last climax, to its end.
        var after = flow.After;
        if (!(after >= 0f) && breathAt != long.MinValue)
        {
            after = Seconds(breathAt, now);
            if (!(after >= 0f && after < Climax.BreathFor))
            {
                after = -1f;
                breathAt = long.MinValue;
            }
        }

        float level = 0f, face = 0f, press = 0f;
        var pulse = Climax.None;
        if (tailAt != long.MinValue)
        {
            var t = Seconds(tailAt, now);
            if (tailCut < Climax.BuildFor + Climax.ClimaxFor)
            {
                // Let go of before it was over: what it had brought ebbs away. Mostly no pulse came; on a screen a
                // moment ahead of the one that held back the climax had begun, and it ebbs from there all the same,
                // the pulse that was going on playing out to its end.
                var since = t - tailCut;
                if (tailCut > 0f && since < EbbFor)
                {
                    var was = Climax.At(tailCut, tailPace);
                    var left = 1f - DeformMath.SmoothStep(0f, EbbFor, since);
                    (level, face, press) = (was.Level * left, was.Face * left, was.Press * left);
                    pulse = PulseLeft(tailCut, t, left);
                }
                else
                {
                    tailAt = long.MinValue;
                }
            }
            else
            {
                var was = Climax.At(t, tailPace);
                if (was.Phase == IntimatePhase.After && !(was.After < SettleFor))
                    tailAt = long.MinValue;
                else
                    (level, face, press) = (was.Level, was.Face, was.Press);
            }
        }

        // A new build-up on top of the last of the one before: each amount is the larger of the two, so nothing steps;
        // and nothing goes down faster than it can by itself, whatever was let go of in between.
        var drop = DropMost * Math.Clamp(float.IsFinite(dt) ? dt : 0f, 0f, 0.25f);
        lastLevel = MathF.Max(MathF.Max(flow.Level, level), lastLevel - drop);
        lastFace = MathF.Max(MathF.Max(flow.Face, face), lastFace - drop);
        lastPress = MathF.Max(MathF.Max(flow.Press, press), lastPress - drop);
        var shown = flow with { Level = lastLevel, Face = lastFace, Press = lastPress, After = after, Body = MathF.Max(flow.Body, pulse.Body) };
        return flow.Pulse < 0 && pulse.Pulse >= 0 ? shown with { Pulse = pulse.Pulse, PulseTau = pulse.PulseTau, PulseStrength = pulse.PulseStrength } : shown;
    }

    /// <summary>
    /// Of a climax let go of this far into it (seconds from the start of its build-up), the pulse that was going on
    /// then as it plays out to its end, <paramref name="t"/> seconds into it, by as much as is left of it: where the
    /// swelling is and what the body does with it. None once it is over, and none for a climax let go of between two.
    /// </summary>
    private static ClimaxNow PulseLeft(float cut, float t, float left)
    {
        var c = cut - Climax.BuildFor;
        var k = -1;
        for (var i = Climax.Pulses - 1; i >= 0 && c >= 0f; i--)
        {
            if (c >= Climax.PulseAt[i])
            {
                k = i;
                break;
            }
        }

        if (k < 0 || c - Climax.PulseAt[k] > Climax.BeatFor)
            return Climax.None;

        var tau = t - Climax.BuildFor - Climax.PulseAt[k];
        if (!(tau >= 0f) || tau > Climax.BeatFor)
            return Climax.None;

        var strength = Climax.PulseStrengths[k] * Math.Clamp(left, 0f, 1f);
        var swells = tau <= Climax.PulseFor;
        return Climax.None with { Pulse = swells ? k : -1, PulseTau = swells ? tau : -1f, PulseStrength = swells ? strength : 0f, Body = strength * Climax.Beat(tau) };
    }

    /// <summary> True when this button does something right now: what <see cref="Press"/> goes by, and what the window's buttons show. </summary>
    public bool May(IntimateButton button, long now) => Active && Flow.May(button, now);

    /// <summary> Where the flow is on the clock right now; the phase is <see cref="IntimatePhase.Off"/> while it is not on. </summary>
    public IntimateTimes Times(long now) => Active ? Flow.Times(now) : default;

    /// <summary> The user pressed a button of the window. True when it changed anything. </summary>
    public bool Press(IntimateButton button, long now)
    {
        if (!Active)
            return false;

        var heldBack = button == IntimateButton.Slower && Flow.HasClimax;
        if (!Flow.Press(button, now))
            return false;

        LastBy = IntimateWho.Me;
        LastDid = button switch
        {
            IntimateButton.Slower => heldBack ? IntimateDid.HeldBack : IntimateDid.Slower,
            IntimateButton.Faster => IntimateDid.Faster,
            IntimateButton.Climax => IntimateDid.Climax,
            _ => IntimateDid.Again,
        };
        Dirty = true;
        return true;
    }

    // ---- which socket (LinkEngine.Choice.cs for what the plug does with it) ----

    /// <summary>
    /// True while the menu's row of sockets does something: intimate mode is on, the user's own plug is the one in,
    /// the body entered has both sockets, the plug is not in another socket of that body (its mouth), and the climax is
    /// not under way (from the press of "Climax" to its end).
    /// </summary>
    public bool MayPick(long now)
    {
        if (!Active || !Gives || !Sockets.Shows)
            return false;

        var times = Flow.Times(now);
        return times.Phase == IntimatePhase.After || (times.Phase == IntimatePhase.Flow && !times.Leading);
    }

    /// <summary> The user pressed a socket of the menu's row. Out of reach, nothing changes, and the menu says so for a few seconds. </summary>
    public PickResult Pick(SocketPick pick, long now)
    {
        if (pick is not (SocketPick.Vagina or SocketPick.Anus) || !MayPick(now))
            return PickResult.NotNow;

        if (Socket.Pick == pick)
            return PickResult.Same;

        if (Sockets.In != pick && !Sockets.InReach(pick))
        {
            (refused, refusedAt) = (pick, now);
            return PickResult.OutOfReach;
        }

        Socket.Set(pick);
        refusedAt = long.MinValue;
        Dirty = true;
        return PickResult.Taken;
    }

    /// <summary>
    /// The menu's line about the sockets, empty for none: for a few seconds after a press for one out of reach, and
    /// while the one picked is out of reach and the plug is in the other.
    /// </summary>
    public string SocketNote(long now)
    {
        if (!Active || !Gives || !Sockets.Shows)
            return string.Empty;

        if (SocketNoteFresh(now) && refused != Sockets.In)
            return OutOfReachNote(Sockets.NameOf(refused));

        var pick = Socket.Pick;
        return pick != SocketPick.None && Sockets.In != pick && !Sockets.InReach(pick) ? OutOfReachNote(Sockets.NameOf(pick)) : string.Empty;
    }

    // The line last made, so the menu asking every frame does not make a new one each time.
    private string noteName = string.Empty, noteText = string.Empty;

    private string OutOfReachNote(string name)
    {
        if (!string.Equals(name, noteName, StringComparison.Ordinal) || noteText.Length == 0)
            (noteName, noteText) = (name, OutOfReach(name));
        return noteText;
    }

    /// <summary> True for a few seconds after a press for a socket out of reach: the menu says so before anything else. </summary>
    public bool SocketNoteFresh(long now) => refusedAt != long.MinValue && now - refusedAt < (long)(OutOfReachFor * 1_000_000.0);

    /// <summary> What the menu says of a socket out of reach. </summary>
    public static string OutOfReach(string name) => $"{name} is out of reach.";

    /// <summary> The user leaves: off at once, and not on again by itself until nothing has been in for a moment. </summary>
    public void Leave()
    {
        if (Active)
            Dirty = true;
        Watch.Leave();
    }

    /// <summary> The user wants it back after leaving: it begins again once a plug has been in for a moment. </summary>
    public void Return() => Watch.Return();

    /// <summary> Off at once with nothing left to fade: as when the plugin lets go of every bone. </summary>
    public void Stop(string why)
    {
        if (Active)
            Dirty = true;
        Watch.Stop(why);
        Shown = shownVelocity = rock = rockVelocity = rockTurns = 0f;
        last = Climax.None;
        shownAt = tailAt = breathAt = long.MinValue;
        lastLevel = lastFace = lastPress = 0f;
        ShownPartner = null;
        Now = new FlowNow(IntimatePhase.Off, Flow.Step, 1f, Climax.None, false, false, false, false);
    }

    // ---- the partner's screen (see IntimateWire for the bytes; pairing carries them) ----

    /// <summary> What this screen says besides the flow: on with whoever reads it, or that the user has left. </summary>
    public IntimateWire.Says Says => Active ? IntimateWire.Says.On : Watch.Left ? IntimateWire.Says.Left : IntimateWire.Says.None;

    /// <summary> What to tell the partner right now: the flow, and the socket picked. </summary>
    public IntimateShared Share(long now) => Flow.Share(now) with { Socket = Socket.Pick, SocketRev = Socket.Rev };

    /// <summary>
    /// The partner's screen said this. Nothing is taken while intimate mode is not on here: what a partner says never
    /// begins it. True when it changed the flow here.
    /// </summary>
    /// <param name="heardAt"> When the partner wrote it, on this screen's clock: now less the age the mailbox reports. </param>
    /// <param name="theirsWinsTies"> True on exactly one of the two screens: the one whose identity is the higher. </param>
    public bool Hear(IntimateWire.Says says, in IntimateShared theirs, long heardAt, bool theirsWinsTies, long now)
    {
        if (!Active)
            return false;

        if ((says & IntimateWire.Says.On) == 0)
        {
            // The partner has it off, or left: this screen goes on by itself.
            partnerOnAt = long.MinValue;
            return false;
        }

        partnerOnAt = now;
        PartnerTakesPicks = theirs.KnowsSync || theirs.KnowsLineUp;

        // A partner with only five paces skips a record with a faster one: the pace stays within theirs.
        Flow.TopStep = theirs.KnowsMorePaces ? IntimatePace.Top : IntimatePace.OldTop;

        // The socket picked has a number of its own: it is taken whatever the flow does.
        var picked = Socket.Merge(theirs.Socket, theirs.SocketRev, theirsWinsTies);
        var (step, had, wasHad) = (Flow.Step, Flow.HasClimax, Flow.WasHad(heardAt));
        if (!Flow.Merge(theirs, heardAt, theirsWinsTies))
            return picked;

        // A climax that goes away before it was had: held back, where the partner went a step slower (or stayed at the
        // slowest, as holding back does there). Otherwise the partner changed the pace before they heard of the
        // climax, and their change came later: it is said as the change of pace it was.
        var did = Flow.HasClimax != had
            ? Flow.HasClimax ? IntimateDid.Climax
            : wasHad ? IntimateDid.Again
            : Flow.Step < step || (Flow.Step == 0 && step == 0) ? IntimateDid.HeldBack
            : Flow.Step > step ? IntimateDid.Faster : IntimateDid.Slower
            : Flow.Step < step ? IntimateDid.Slower : Flow.Step > step ? IntimateDid.Faster : IntimateDid.Nothing;
        if (did != IntimateDid.Nothing)
            (LastBy, LastDid) = (IntimateWho.Partner, did);
        return true;
    }

    /// <summary> True while the partner's screen says it is on too: "Same pace on both screens". Otherwise "Only on your screen". </summary>
    public bool InStep(long now) => Active && partnerOnAt != long.MinValue && now - partnerOnAt <= (long)(InStepFor * 1_000_000.0);

    /// <summary> What the user's own body, and the partner's, show of the climax this frame. </summary>
    public ClimaxBody BodyOf(bool own)
    {
        var body = ClimaxBody.From(last, own ? lastGives : !lastGives, Shown);
        if (body.Gives)
            body.Rock = RockDepth * rock * Shown * (0.5f - 0.5f * MathF.Cos(2f * MathF.PI * rockTurns));
        body.Rate = Shown > 0f ? Math.Clamp(0.6f + 0.4f * Speed, 0.7f, 1.25f) : 0f;
        return body;
    }

    /// <summary> What a toy runs at for the climax, 0 to 1, or below 0 while it goes by what the body feels as always. </summary>
    public float Toy => Active && Now.Climax.Toy >= 0f ? Now.Climax.Toy * Shown : -1f;
}

/// <summary> What the engine's own state says of one body as far as intimate mode goes: the deepest plug that counts as in, either way round. </summary>
internal readonly record struct IntimateLink(bool In, Member? Partner, bool Gives, float Depth, float Share, SocketState? Socket);

internal sealed partial class LinkEngine
{
    /// <summary>
    /// The plug that is in, for a body: its own in somebody's socket, or somebody's in one of its own, whichever is
    /// deeper. A tongue does not count. Read after a step, from what that step left (see EnterState).
    /// </summary>
    public static IntimateLink IntimateLinkOf(Member body)
    {
        var best = default(IntimateLink);
        foreach (var plug in body.Plugs)
        {
            if (plug.Target is not { } socket || !plug.Solved || !ReferenceEquals(socket.Enter.Plug, plug))
                continue;

            var e = socket.Enter;
            if (!e.Light && IntimateWatch.CountsAsIn(e.Depth, e.Length, e.Strength) && e.Depth > best.Depth)
                best = new IntimateLink(true, socket.Owner, true, e.Depth, e.Share, socket);
        }

        foreach (var socket in body.Sockets)
        {
            var e = socket.Enter;
            if (e.Plug is { } plug && !e.Light && IntimateWatch.CountsAsIn(e.Depth, e.Length, e.Strength) && e.Depth > best.Depth)
                best = new IntimateLink(true, plug.Owner, false, e.Depth, e.Share, socket);
        }

        return best;
    }
}
