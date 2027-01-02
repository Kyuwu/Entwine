using System;
using System.Numerics;
using Entwine.Pairing;

namespace Entwine.Deform;

/// <summary> What a body is to show of a climax this frame. </summary>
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

    /// <summary> With no looping animation to slow down or speed up, the body whose plug is in rocks its hips in and out by itself at the pace picked. </summary>
    public float Rock;

    /// <summary> How fast the trembling and its breath go against their usual, by the pace picked; 0 for as usual. </summary>
    public float Rate;

    /// <summary> How much of intimate mode there is on this body, 0 to 1: 1 while it is on, fading as it ends. </summary>
    public float Shown;

    /// <summary> How long the climax has been over, in seconds of the round, which every screen has alike; 0 while none is. </summary>
    public float RestFor;

    /// <summary> How far it is alone in it, 0 to 1, eased as a partner comes or goes; and alone, how far the ring has filled: what a hand there is felt as rises with it. </summary>
    public float Alone, Warm;

    public readonly bool Shows => Level > 0f || PulseStrength > 0f || Beat > 0f || Press > 0f || Face > 0f || Breath > 0f || Rock > 0f || Warm > 0f;

    /// <summary> What one of the two shows at a moment of the timeline, as much of it as <paramref name="shown"/> says (1 for all; it fades as intimate mode ends). </summary>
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
            RestFor = float.IsFinite(now.After) ? MathF.Max(now.After, 0f) : 0f,
        };
    }
}

internal sealed partial class Member
{
    /// <summary> What this body is to show of a climax this frame: see <see cref="ClimaxBody"/>. </summary>
    public ClimaxBody Climax;

    /// <summary> In a round of their own with somebody else, as their screen says it: how fast it goes, and how much of that shows here, 0 for none. For the speed of their looping animation. </summary>
    public float WatchedPace = 1f, WatchedShare;

    /// <summary> A pulse of a press of Cum (Cum.CumService), with no climax: only its strength, how long it has gone on and its number count. The plug swells with it as in a climax. </summary>
    public ClimaxBody CumPress;

    /// <summary> Cum on an eye (0 left, 1 right): how far it is to shut (1 shut, less a squint), and for how many seconds more before it opens again. </summary>
    public readonly float[] CumEye = new float[2], CumEyeFor = new float[2];

    /// <summary> Has been someone's partner for the cum (Cum.CumConsent.PartnerOf) since cum was switched on: its whole skin is read while it is here. </summary>
    public bool CumPartner;
}

internal sealed partial class ReactState
{
    /// <summary> How much of the climax this body shows, 0 to 1: all of it but during a one-off emote, eased so it never stops at once. </summary>
    public float ClimaxGate = 1f, ClimaxGateVelocity;

    /// <summary> How much of it shows by this body's own "Climax" switch, 0 to 1, eased as well. </summary>
    public float ClimaxPart = 1f, ClimaxPartVelocity;

    /// <summary> What this body was handed last while its "Climax" switch was on: as the switch goes off it ebbs from there, whatever it is handed then. </summary>
    public ClimaxBody ClimaxSeen;

    /// <summary> How much of the climax's face shows, eased. </summary>
    public float Peak, PeakVelocity;

    /// <summary> The pulse a shiver was last begun for. </summary>
    public int ClimaxPulse;

    /// <summary> Which of the two faces it makes, as of when it last had one to make: its plug is the one in, or it is the one entered. </summary>
    public bool PeakGives;

    /// <summary> How far each eye is shut for cum on it, eased (0 left, 1 right), and how fast that changes. </summary>
    public readonly float[] CumEyeShown = new float[2], CumEyeVelocity = new float[2];
}

internal sealed partial class EnterState
{
    /// <summary> How much wider than itself the plug's swelling makes it at the entrance and at the tip this frame: 1 for no wider. </summary>
    public float PumpIn = 1f, PumpTip = 1f;

    /// <summary> What the opening goes by of <see cref="PumpIn"/>: the same a moment later. </summary>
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

    /// <summary> How much of <see cref="Fill"/> shows this frame, 0 to 1: as much as both bodies still show of intimate mode and of their climax. </summary>
    public float FillShown;
}

internal sealed partial class LinkEngine
{
    /// <summary> At a full climax: how much further the body's reaction goes, as a share of a full reaction, held and with each pulse. </summary>
    public const float ClimaxReacts = 0.35f, ClimaxReactsBeat = 0.08f;

    /// <summary> How much more an excited body trembles at a full climax, as a share of its usual most. </summary>
    public const float ClimaxExcite = 0.6f;

    /// <summary> A shiver with each pulse is as strong as a usual one at its strongest, by how strong the pulse is. </summary>
    public const float ClimaxShiver = 1f;

    /// <summary> How far the hips of the body whose plug is in press in through the climax, and push in with each pulse, in metres on a body of usual size. </summary>
    public const float ClimaxPress = 0.012f, ClimaxPush = 0.008f;

    /// <summary> How much of that is left for a body whose plug lies outside the other, kept out of it; and for one alone, with nobody to press into. </summary>
    public const float ClimaxOutside = 0.35f, ClimaxAlone = 0.6f;

    /// <summary> How much more the belly bulges for a swelling at the tip as thick again as the plug. </summary>
    public const float BulgeWithPump = 1.6f, FillAPulse = 0.06f, FillFades = 20f;

    /// <summary> How far the two bones below the base draw up with each pulse, in metres; and how much smaller what they carry draws together with it, as a share. </summary>
    public const float DrawUp = 0.009f, DrawTight = 0.14f;

    /// <summary> How closely an opening follows the swelling that passes through it, in seconds: at once to the eye, but never in one frame. </summary>
    private const float PumpFollows = 0.06f;

    /// <summary> How long the climax takes to go from a body that starts a one-off emote. </summary>
    private const float ClimaxGateTime = 0.45f;

    private static readonly string[] BelowBase = ["iv_kougan_l", "iv_kougan_r"];

    /// <summary> What a body shows of its climax this frame: none on a body that takes no part in adult content. </summary>
    private static ClimaxBody ClimaxOf(Member member)
    {
        var c = member.Climax;

        // A press of Cum with no climax going on: its pulses swell the plug as a climax's do.
        if (c.PulseStrength <= 0f && c.Level <= 0f && member.CumPress.PulseStrength > 0f)
            (c.PulseStrength, c.PulseTau, c.PulseNumber, c.Gives) = (member.CumPress.PulseStrength, member.CumPress.PulseTau, member.CumPress.PulseNumber, true);
        var react = member.React;
        if (!member.Setup.Climax && react.ClimaxPart > 0f)
        {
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
        // The breath of who is worn out takes over from this one (Pant): two at once would beat against each other.
        c.Breath *= by * (1f - Math.Clamp(react.Spent, 0f, 1f));
        c.Face *= part;
        c.Rock *= gate;
        c.Warm *= part;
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
        react.Peak = DeformMath.Ease(react.Peak, member.Setup is { Faces: true, ClimaxFace: true } ? c.Face : 0f, ref react.PeakVelocity, dt, 0.12f);
        if (c.PulseNumber == react.ClimaxPulse)
            return;

        react.ClimaxPulse = c.PulseNumber;
        if (c.PulseNumber > 0 && c.PulseStrength > 0f && !c.Gives && member.Setup.Reacts)
        {
            react.Shiver = ClimaxShiver * c.PulseStrength;
            react.ShiverTime = 0f;
            react.SinceShiver = 0f;
        }
    }

    /// <summary> How far the hips of the body whose plug is in go in by themselves this frame, in metres: pressed in through its climax and pushed in with each pulse, where that body
    /// reacts at all, and rocked by the clock where the animation stands still. Zero for a body that gives nothing. </summary>
    private static float HipsPush(Member member, in ClimaxBody c)
    {
        if (!c.Gives)
            return 0f;

        // A plug pulled out has nothing to press into: its hips only give a little with each pulse, so it lies still on the other body.
        var lies = 0f;
        foreach (var plug in member.Plugs)
            lies = MathF.Max(lies, plug.OutWeight * (1f - Math.Clamp(plug.Weight, 0f, 1f)));

        var metres = (member.Setup.Reacts ? ClimaxPress * c.Press + ClimaxPush * c.Beat : 0f) * (1f - (1f - ClimaxOutside) * Math.Clamp(lies, 0f, 1f)) * (1f - (1f - ClimaxAlone) * Math.Clamp(c.Alone, 0f, 1f)) + c.Rock;
        return float.IsFinite(metres) ? MathF.Max(metres, 0f) : 0f;
    }

    /// <summary> The hips of the body whose plug is in press in a little through the climax and push in with each pulse, where that body reacts at all; the feet stay where they stand.
    /// And while the two rest afterwards they draw back a little and come in again (<see cref="ReactState.RestBack"/>). </summary>
    private static bool PushHips(Member member, PoseEditor editor, in ClimaxBody c)
    {
        var metres = HipsPush(member, c) - member.React.RestBack;
        if (MathF.Abs(metres) <= 1e-5f)
            return false;

        var way = Vector3.Zero;
        foreach (var plug in member.Plugs)
        {
            if (!plug.Found || plug.Count < 2 || plug.Setup.Template == PartTemplates.Tongue)
                continue;

            var toward = plug.Rest[1].Pos - plug.Rest[0].Pos;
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

    /// <summary> A plug that swells in its body's climax: the giver's, and the penis of the one entered too, where it shows one. </summary>
    private static bool Swells(PlugState plug, in ClimaxBody c)
        => (c.Gives || (plug.Setup.Template == PartTemplates.Plug && !Undrawn(plug))) && (c.Level > 0f || c.PulseStrength > 0f);

    /// <summary> After the plugs are bent: the plug of a body in its climax swells. </summary>
    private void WritePump(PlugState plug)
    {
        var owner = plug.Owner;
        if (!owner.Ready || owner.Editor is not { } editor || !plug.Found || plug.Count < 2 || !plug.Setup.Enabled || plug.Setup.Template == PartTemplates.Tongue)
            return;

        var c = ClimaxOf(owner);
        if (!Swells(plug, c))
            return;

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

            var drawn = new Xform(hangs.Pos + Vector3.Normalize(toBase) * (DrawUp * c.Beat / MathF.Max(editor.WorldPerModel, 1e-4f)), hangs.Rot, hangs.Scale * (1f - DrawTight * Math.Clamp(c.Beat, 0f, 1f)));
            if (PoseEditor.CanWrite(drawn))
                editor.Set(bone, drawn);
        }
    }

    /// <summary> A plug in its climax tells its socket how much its swelling widens it at the entrance and at the tip this frame. </summary>
    private void OfferPump(PlugState plug, EnterState e, float alongAtEntrance)
    {
        var c = ClimaxOf(plug.Owner);
        if (!Swells(plug, c))
            return;

        e.PumpIn = e.Depth > 0f ? Climax.Girth(Math.Clamp(alongAtEntrance, 0f, 1f), c.Level, c.PulseTau, c.PulseStrength) : 1f;
        e.PumpTip = Climax.Girth(1f, c.Level, c.PulseTau, c.PulseStrength);

        // Nothing swells the belly of a body that lets none of this one's cum inside: a press of Cum while in fills nothing there.
        if (c.PulseNumber > 0 && c.PulseNumber != e.FillPulse && c.PulseTau >= Climax.TipAt && e.Depth > 0f
            && (plug.Target is not { } into || Cum.CumConsent.UpTo(into.Owner, plug.Owner) >= PairCum.Inside))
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

    /// <summary> Each frame: what the pulses left in the belly goes down again, slowly at first, and is gone <see cref="FillFades"/> seconds after the last of them. </summary>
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

    /// <summary> How much of intimate mode and of its climax a body shows right now, 0 to 1. </summary>
    private static float ClimaxShown(Member member)
        => member.NoAdult ? 0f : Math.Clamp(member.Climax.Shown, 0f, 1f) * member.React.ClimaxGate * member.React.ClimaxPart;

    /// <summary> How much bigger a bulge is for the plug's climax: with the swelling at the tip, and for the pulses so far. </summary>
    private static float BulgeForPump(EnterState e) => (1f + BulgeWithPump * MathF.Max(e.PumpTip - 1f, 0f)) * (1f + e.Fill * e.FillShown);
}

/// <summary> Intimate mode on one screen, in one place for everybody who needs it. </summary>
internal sealed class IntimateState
{
    /// <summary> How long everything of it takes to fade when it ends, in seconds. </summary>
    public const float FadeFor = 0.6f;

    public readonly IntimateWatch Watch = new();
    public readonly IntimateFlow Flow = new();

    /// <summary> On right now. </summary>
    public bool Active => Watch.Active;

    /// <summary> Who with, while it is on; null for a round alone. </summary>
    public object? Partner => Watch.Partner;

    /// <summary> On with nobody in it: the pace moves the user's own hand or emote, and the climax is theirs alone. </summary>
    public bool Solo => Watch.Solo;

    /// <summary> Alone: the user's climax is a penis's (cum); else the other side's (squirt, shivers). Handed over by the host each frame. </summary>
    public bool SoloGives = true;

    /// <summary> What a hand does at the user's own places after the last step, handed over by the host each frame: what the pace moves alone, and what fills the ring. </summary>
    public SoloTouch Touch;

    /// <summary> How full the ring of a round alone is, handed over by the host each frame; and what the body shows of it, which follows softly. </summary>
    public float Ring;
    private float warm, warmVelocity, breathTurns;

    /// <summary> How long the body takes to follow the ring, in seconds; and how deep its breath gets with a full one, as a share of the one after a climax. </summary>
    private const float WarmTime = 1.2f, WarmBreath = 0.5f;

    /// <summary> Whose body still shows it: the partner while it is on, and the one it was on with until it has faded out. </summary>
    public object? ShownPartner { get; private set; }

    /// <summary> The user's own plug is the one that is in; otherwise the user's body is the one entered. </summary>
    public bool Gives { get; private set; }

    /// <summary> Where the flow is this frame; <see cref="IntimatePhase.Off"/> while it is not on. </summary>
    public FlowNow Now { get; private set; } = new(IntimatePhase.Off, IntimatePace.Start, 1f, Climax.None, false, false, false, false);

    /// <summary> Who changed the flow last and what they did; nothing as intimate mode begins. </summary>
    public IntimateWho LastBy { get; private set; }
    public IntimateDid LastDid { get; private set; }

    /// <summary> How long after the partner's screen last said "on" the two still count as in step, in seconds: it says so once a second. </summary>
    public const float InStepFor = 3.5f;

    private long partnerOnAt = long.MinValue;

    /// <summary> The partner's Entwine takes a socket picked in the menu: its record says it knows Sync or Line up, which came in the same version (1.0). </summary>
    public bool PartnerTakesPicks { get; private set; }

    /// <summary> How much of it shows, 0 to 1: 1 while it is on, fading to 0 after; and how much of it the partner's body shows, which comes and goes with the partner. </summary>
    public float Shown { get; private set; }
    public float PartnerShown { get; private set; }

    /// <summary> The speed the user's animation plays at this frame, and the partner's: the flow's while it is on, back to 1 as it fades. </summary>
    public float Speed => 1f + (Now.Speed + Flow.Over - 1f) * Shown;
    public float PartnerSpeed => 1f + (Now.Speed + (partnerEases ? Flow.Over : 0f) - 1f) * PartnerShown;

    /// <summary> The partner was in the round before it went over last, so what is left of its speed is theirs too; one who joins begins at the flow's own. </summary>
    private bool partnerEases;

    /// <summary> With no looping animation playing, the body whose plug is in rocks its hips by itself, so the pace has something to set: off unless switched on. </summary>
    public bool RockWhenStill;
    public const float RockDepth = 0.035f, RockHertz = 0.6f;

    private float rock, rockVelocity, rockTurns;

    /// <summary> The user's own hips would rock by themselves if it is they who give: the switch is on, a partner is in and nothing loops. Said to the partner, whose screen shows it by this. </summary>
    public bool OwnRocks { get; private set; }

    /// <summary> What the partner's screen said last of the same for the partner's hips. An Entwine from before 1.9.2 says nothing: then theirs go by the user's own switch, as they always did. </summary>
    private bool partnerSaysRock, partnerRocks;

    /// <summary> After a climax an animation of the tab rests on this screen until the two go again: the user's switch, handed over by the host. And it does so on the partner's, as that one
    /// said: held on one of the two alone, the two screens would be apart by then. </summary>
    public bool OwnRests;
    public bool PartnerRests { get; private set; }

    /// <summary> An animation of the tab stands still with the two in it, until one of them picks a place, and again while Outside is picked: handed over by the host each frame. And it does so on
    /// the partner's screen, as that said. Before anything is picked the plug is where the animation has it, in already or not; it is kept out only while Outside is picked. </summary>
    public bool Paused;
    public bool PartnerPaused { get; private set; }

    /// <summary> The last pick was made on this screen, not on the partner's. </summary>
    public bool PickedHere { get; private set; } = true;

    /// <summary> With nothing picked by either: the partner's animation goes on all the same, as their screen has said for a while, so this one is not to stand still alone. </summary>
    public bool PartnerGoesOn(long now) => Socket.Pick == SocketPick.None && InStep(now) && !PartnerPaused && Watch.For > PartnerWaitsFor;

    /// <summary> How long their word on that is waited for, in seconds. </summary>
    private const float PartnerWaitsFor = 4f;

    /// <summary> A change the partner has not been told yet; whoever tells them sets it back. </summary>
    public bool Dirty;

    /// <summary> How far the partner's cum may go on the user, and the user's on the partner, as whoever's body it is picked: handed over by the host each frame (<see cref="KeepTo"/>). </summary>
    public PairCum OnMe { get; private set; } = PairCum.Anywhere;
    public PairCum OnThem { get; private set; } = PairCum.Anywhere;

    /// <summary> Whose penis the rule pulls out for the climax: the partner's, as the user lets none of theirs inside, and the user's own, as they let none in.
    /// Where each is in the other it may be both. </summary>
    public bool BarsTheirs { get; private set; }
    public bool BarsMine { get; private set; }

    /// <summary> Each is in the other, or was until the rule pulled one of them out: until that climax is over it still goes by both. </summary>
    private bool eachIn;

    /// <summary> What counts of the two is what the user picked for the partner: the partner gives, or is the one pulled out; where both are, it is the one that allows less. </summary>
    public bool ByMine => BarsTheirs != BarsMine ? BarsTheirs : BothGive || eachIn ? OnMe < OnThem : !Gives;
    private PairCum Lands => ByMine ? OnMe : OnThem;

    /// <summary> The climax ends pulled out whatever is picked, as whoever it would go into wants none inside: neither of the two can change that here. </summary>
    public bool Settled => Active && Partner != null && Socket.Ruled;

    /// <summary> True where a pull-out may be aimed there: none at a body it may not go on at all, nor at a face it may not go on. </summary>
    public bool MayAim(FinishAim aim) => AimFor(aim, Partner != null ? Lands : PairCum.Anywhere) == aim;

    /// <summary> Where a pull-out goes instead of a place it may not go: the chest for the face, and straight ahead where none may land. </summary>
    internal static FinishAim AimFor(FinishAim aim, PairCum upTo) => upTo == PairCum.Nowhere ? FinishAim.Auto : aim == FinishAim.Face && upTo < PairCum.Anywhere ? FinishAim.Chest : aim;

    /// <summary> Each frame, after the step: how far cum may go between the two, as each of them picked for the other. It holds at once, in the middle of a climax too. </summary>
    public void KeepTo(PairCum onMe, PairCum onThem, long now)
    {
        (OnMe, OnThem) = (onMe, onThem);
        if (!Active || Partner == null)
        {
            Socket.Ruled = BarsTheirs = BarsMine = eachIn = false;
            return;
        }

        // Out by now, whoever may not be inside no longer counts as in the other: it goes by both all the same, or the rule would come and go with them.
        var isOut = Socket.Ruled && PulledOut(now);
        eachIn = BothGive || (eachIn && isOut);

        // Only a penis ends inside or out; between two strokes nothing may be with the other for a moment. "Back": the other way round, of the one entered.
        var gives = Sockets.Finishes || (Socket.Ruled && Sockets.In == SocketPick.None);
        var back = eachIn && (Sockets.GivesBack || (isOut && (Gives ? BarsTheirs : BarsMine)));

        // Let inside again in the middle of a climax, or just before it, it is still out for the rest of it.
        var stays = isOut && Flow.Times(now).Phase != IntimatePhase.After;
        var (theirs, mine) = (OnMe < PairCum.Inside && (Gives ? back : gives) || (stays && BarsTheirs), OnThem < PairCum.Inside && (Gives ? gives : back) || (stays && BarsMine));
        Dirty |= (theirs, mine) != (BarsTheirs, BarsMine);
        (BarsTheirs, BarsMine, Socket.Ruled) = (theirs, mine, theirs || mine);

        // The partner takes no word that has no number. It gets one only once theirs was heard, so the aim they began the round with is not talked over.
        var aim = AimFor(Socket.Aim, Lands);
        if (aim == Socket.Aim && (!BarsTheirs || Socket.Rev != 0 || partnerOnAt == long.MinValue))
            return;

        Socket.SetFinish(Socket.OutMine, aim, ruled: aim != Socket.Aim);
        partnerFinishAt = long.MinValue;
        Dirty = true;
    }

    /// <summary> Which socket the plug that is in goes into, as either of the two picked it in the menu, the newer pick counting (IntimatePick.cs). </summary>
    public readonly IntimatePick Socket = new();

    /// <summary> The two sockets of the body entered as the plug that is in has them, handed over by the host each frame: what the menu shows and a pick goes by. </summary>
    public PickSockets Sockets;

    /// <summary> How long the menu says that a socket pressed for is out of reach, in seconds. </summary>
    public const float OutOfReachFor = 4f;

    private SocketPick refused;
    private long refusedAt = long.MinValue;

    /// <summary> How long the menu says what the partner picked, in seconds. </summary>
    public const float PartnerPickShowsFor = 3f;

    /// <summary> What the partner picked last, as this screen heard it. </summary>
    public SocketPick PartnerPicked { get; private set; }

    private long partnerPickedAt = long.MinValue;

    /// <summary> True for a few seconds after the partner picked a socket: the menu says so. </summary>
    public bool PartnerPickFresh(long now) => partnerPickedAt != long.MinValue && now - partnerPickedAt < (long)(PartnerPickShowsFor * 1_000_000.0) && PartnerPicked == Socket.Pick;

    /// <summary> Each of the two has a plug in the other, handed over by the host each frame: the menu says "Both: Giver and Receiver". </summary>
    public bool BothGive;

    private float shownVelocity, partnerVelocity;
    private ClimaxNow last = Climax.None;

    /// <summary> What is left of a climax goes on on the side it was on, also where the round has gone over to somebody else meanwhile. </summary>
    private bool lastGives, wentOver;

    /// <summary> What still shows of a climax was the user's own, alone: whoever came in after it had none of it. </summary>
    private bool notTheirs, cameIn;
    private long ownTailAt = long.MinValue;
    private ClimaxNow theirs = Climax.None;

    private long shownAt = long.MinValue, tailAt = long.MinValue, breathAt = long.MinValue;
    private int shownNumber;
    private float tailCut, tailPace = 1f, shownPace = 1f;

    private float lastLevel, lastFace, lastPress;

    /// <summary> The fastest how far the climax has come, its face and the press of the hips ever go down on the bodies, as a share of the whole a second. </summary>
    public const float DropMost = 1.5f;

    /// <summary> How long a build-up that was held back takes to ebb from the bodies, in seconds. </summary>
    public const float EbbFor = 1.5f;

    /// <summary> How long after a climax a body is still settling (the face, the press of the hips, how far it had come), in seconds: after that only the breath is left. </summary>
    public const float SettleFor = 6f;

    /// <summary> One frame. </summary>
    public void Step(in IntimateSeen seen, bool gives, long now, float dt)
    {
        var (was, partnerWas) = (Watch.Active && !Fresh, Watch.Partner);
        Fresh = false;
        var phase = !was ? IntimatePhase.Off : Now.Phase == IntimatePhase.Flow && Flow.HasClimax ? IntimatePhase.Build : Now.Phase;
        var on = Watch.Step(seen, phase, dt);
        var over = on && was && !ReferenceEquals(partnerWas, Watch.Partner);
        if (on && (!was || over))
        {
            // Going over from alone to a partner, or back: both screens begin alike, and what the bodies still show goes on.
            Flow.Reset(keepSpeed: over, over && Flow.WasHad(now) ? now : IntimateFlow.Never);
            Socket.Reset();
            PartnerKnowsFinish = PartnerRests = PartnerPaused = false;
            PickedHere = true;
            partnerSaysRock = partnerRocks = false;
            refusedAt = partnerPickedAt = partnerFinishAt = long.MinValue;
            Dirty = true;
            (LastBy, LastDid) = (IntimateWho.Nobody, IntimateDid.Nothing);
            partnerOnAt = long.MinValue;
            wentOver = over;
            cameIn = notTheirs = over && partnerWas == null;
            partnerEases = over && partnerWas != null;
            if (!over)
            {
                shownAt = tailAt = breathAt = long.MinValue;
                lastLevel = lastFace = lastPress = 0f;
            }
        }
        else if (!on && was)
        {
            Dirty = true;
            Socket.Reset();
        }

        if (on)
        {
            Gives = Watch.Solo ? SoloGives : gives || (Gives && !seen.In);
            Now = Flow.Advance(now, dt);

            if (shownAt != long.MinValue && (!Flow.HasClimax || Flow.ClimaxNumber != shownNumber))
                (tailAt, tailCut, tailPace) = (shownAt, Seconds(shownAt, now), shownPace);
            (shownAt, shownNumber, shownPace) = (Flow.ShownAt, Flow.ClimaxNumber, IntimatePace.Of(Flow.Step));
            if (Now.Climax.Phase == IntimatePhase.After)
                breathAt = Flow.ShownAt + (long)((Climax.BuildFor + (double)Climax.ClimaxFor) * 1_000_000.0);

            last = WithTail(Now.Climax, now, dt);

            // Until a climax they had themself is let go of: what is left then is of both.
            if (cameIn)
                (ownTailAt, cameIn) = (tailAt, false);
            else if (tailAt != ownTailAt && tailAt != long.MinValue)
                notTheirs = false;
            theirs = notTheirs ? Now.Climax : last;
            wentOver &= tailAt != long.MinValue && !Flow.HasClimax;
            if (!wentOver)
                lastGives = Gives;
            ShownPartner = Watch.Partner ?? ShownPartner;
        }
        else
        {
            Now = new FlowNow(IntimatePhase.Off, Flow.Step, Now.Speed, last, false, false, false, false);
        }

        Shown = DeformMath.Ease(Shown, on ? 1f : 0f, ref shownVelocity, dt, on ? 0.3f : FadeFor);
        var with = Watch.Partner != null;
        PartnerShown = DeformMath.Ease(PartnerShown, with ? 1f : 0f, ref partnerVelocity, dt, with ? 0.3f : FadeFor);
        if (!with && PartnerShown <= 0f)
            ShownPartner = null;

        warm = DeformMath.Ease(warm, Watch.Solo && float.IsFinite(Ring) ? Math.Clamp(Ring, 0f, 1f) : 0f, ref warmVelocity, dt, WarmTime);
        breathTurns = warm > 0f ? (breathTurns + dt * (0.3f + 0.25f * warm)) % 1f : 0f;
        // The hips that rock are the giver's, so it is the giver's switch that says whether they do: the user's own for their own, and for the partner's what the partner's screen says,
        // never on top of an animation that loops on this screen. An Entwine from before 1.9.2 says nothing of it: its hips go by the user's switch, as they always did.
        OwnRocks = with && RockWhenStill && !seen.Loop;
        var rocks = !lastGives && partnerSaysRock ? with && partnerRocks && !seen.Loop : OwnRocks;
        rock = DeformMath.Ease(rock, rocks ? 1f : 0f, ref rockVelocity, dt, 0.8f);
        rockTurns = rock > 0f ? rockTurns + dt * RockHertz * Now.Speed : 0f;
        if (!on && Shown <= 0f)
        {
            last = theirs = Climax.None;
            Now = new FlowNow(IntimatePhase.Off, Flow.Step, 1f, Climax.None, false, false, false, false);
            ShownPartner = null;
        }
    }

    private static float Seconds(long from, long to) => (float)((to - from) / 1_000_000.0);

    /// <summary> What the bodies show this frame: what the flow says, and on top of it what is left of the climax it let go of last. </summary>
    private ClimaxNow WithTail(in ClimaxNow flow, long now, float dt)
    {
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

        var drop = DropMost * Math.Clamp(float.IsFinite(dt) ? dt : 0f, 0f, 0.25f);
        lastLevel = MathF.Max(MathF.Max(flow.Level, level), lastLevel - drop);
        lastFace = MathF.Max(MathF.Max(flow.Face, face), lastFace - drop);
        lastPress = MathF.Max(MathF.Max(flow.Press, press), lastPress - drop);
        var shown = flow with { Level = lastLevel, Face = lastFace, Press = lastPress, After = after, Body = MathF.Max(flow.Body, pulse.Body) };
        return flow.Pulse < 0 && pulse.Pulse >= 0 ? shown with { Pulse = pulse.Pulse, PulseTau = pulse.PulseTau, PulseStrength = pulse.PulseStrength } : shown;
    }

    /// <summary> Of a climax let go of <paramref name="cut"/> seconds after its build-up began, the pulse that was going on then as it plays out: <paramref name="t"/> seconds after that beginning, and <paramref name="left"/> as strong. </summary>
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

    /// <summary> The user pressed a button of the window. </summary>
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

    /// <summary> True while the menu's row of sockets does something: intimate mode is on and the body entered has both. Either of the two may pick: the newer pick counts, as with the pace. </summary>
    public bool MayPick(long now)
    {
        if (!Active || !Sockets.Shows)
            return false;

        var times = Flow.Times(now);
        return times.Phase == IntimatePhase.After || (times.Phase == IntimatePhase.Flow && !times.Leading);
    }

    /// <summary> How long before the climax a pull-out begins, in seconds: out and lying still by the first pulse. </summary>
    public const float PullOutLead = 0.8f;

    /// <summary> The partner's Entwine knows Outside and the finish (1.8): else those show only on this screen. </summary>
    public bool PartnerKnowsFinish { get; private set; }

    private long partnerFinishAt = long.MinValue;

    /// <summary> What the partner's last pick of the finish was: a pull-out, or where one goes; false for inside. </summary>
    public bool PartnerSaidOut { get; private set; }

    /// <summary> True for a few seconds after the partner picked how the climax ends: the menu says so. </summary>
    public bool PartnerFinishFresh(long now) => partnerFinishAt != long.MinValue && now - partnerFinishAt < (long)(PartnerPickShowsFor * 1_000_000.0);

    /// <summary> True while the menu's Finish row does something: a penis is with the other body, and no climax is going on. </summary>
    public bool MayFinish(long now) => Active && Sockets.Finishes && Flow.Times(now).Phase != IntimatePhase.Climax;

    /// <summary> The user picked how the climax ends, or where a pull-out is aimed. Either of the two may ask for a pull-out, and only they take it back. </summary>
    public bool PickFinish(bool pullOut, FinishAim aim, long now)
    {
        // Settled, it stays a pull-out: the user's own word is not taken back meanwhile, nor is a place picked where it may not land.
        if (Settled && Socket.OutMine)
            pullOut = true;
        if (aim > FinishAim.Back || !MayFinish(now) || !MayAim(aim) || (Socket.OutMine == pullOut && Socket.Aim == aim))
            return false;

        Socket.SetFinish(pullOut, aim);
        partnerFinishAt = long.MinValue;
        Dirty = true;
        return true;
    }

    /// <summary> As a round begins: the finish the user picked last. It is no press: a pick already made in this round stays. </summary>
    public void BeginFinish(bool pullOut, FinishAim aim)
    {
        if (!Active || Socket.Rev != 0 || aim > FinishAim.Back)
            return;

        Socket.SetFinish(pullOut, aim);
        Dirty = true;
    }

    /// <summary> True from just before the climax until Again, with a pull-out picked: the plug is out then. </summary>
    public bool PulledOut(long now)
    {
        if (!Active || !Socket.Out)
            return false;

        var times = Flow.Times(now);
        return times.Phase is IntimatePhase.Climax or IntimatePhase.After
               || ((times.Phase == IntimatePhase.Build || (times.Phase == IntimatePhase.Flow && times.Leading)) && times.StageLength - times.StageTime <= PullOutLead);
    }

    /// <summary> True while the plug is kept out: Outside is picked, or it is pulled out for the climax. An animation that waits for a pick keeps nothing out.
    /// Beside a mouth Outside does nothing, as the menu does not show it there, unless the animation stands still. </summary>
    public bool KeepsOut(long now) => Active && (OutsidePicked || PulledOut(now));
    private bool OutsidePicked => Socket.Pick == SocketPick.Outside && (Paused || !Sockets.Mouth);

    /// <summary> One of the two picked Outside or a pull-out, whatever the rule says. The partner's word for a pull-out may be only their rule: that is no pick. </summary>
    public bool PickedOut => OutsidePicked || Socket.OutMine || (Socket.OutTheirs && !BarsMine);

    /// <summary> The user pressed a socket of the menu's row. </summary>
    public PickResult Pick(SocketPick pick, long now)
    {
        if (pick is not (SocketPick.Vagina or SocketPick.Anus or SocketPick.Outside) || !MayPick(now) || Sockets.NameOf(pick).Length == 0)
            return PickResult.NotNow;

        if (Socket.Pick == pick)
            return PickResult.Same;

        if (Sockets.In != pick && !Sockets.InReach(pick))
        {
            (refused, refusedAt) = (pick, now);
            return PickResult.OutOfReach;
        }

        Socket.Set(pick);
        PickedHere = true;
        refusedAt = partnerPickedAt = long.MinValue;
        Dirty = true;
        return PickResult.Taken;
    }

    /// <summary> The menu's line about the sockets, empty for none: for a few seconds after a press for one out of reach. </summary>
    public string SocketNote(long now)
    {
        if (!Active || !Sockets.Shows)
            return string.Empty;

        if (SocketNoteFresh(now) && refused != Sockets.In)
            return OutOfReachNote(Sockets.NameOf(refused));

        var pick = Socket.Pick;
        if (pick is SocketPick.Vagina or SocketPick.Anus && Sockets.In != pick && !Sockets.InReach(pick))
            return OutOfReachNote(Sockets.NameOf(pick));

        // Their animation stands still until a place is picked: no place is lit meanwhile, so the menu says what it waits for.
        return Paused && !Solo && pick == SocketPick.None ? WaitsForAPick : string.Empty;
    }

    /// <summary> What the menu says while an animation stands still with no place picked yet. </summary>
    public const string WaitsForAPick = "Pick a place to begin.";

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
    public static string OutOfReach(string name) => $"{name} is out of reach. Try another emote, or Adjust.";

    /// <summary> The user leaves: off at once, and not on again by itself until nothing has been in for a moment. </summary>
    public void Leave()
    {
        if (Active)
            Dirty = true;
        Watch.Leave();
    }

    /// <summary> The user wants it back after leaving: it begins again once a plug has been in for a moment. </summary>
    public void Return() => Watch.Return();

    /// <summary> Started by a press since the last frame: that frame is still to begin it. </summary>
    public bool Fresh { get; private set; }

    /// <summary> The user presses Start: on from now, alone until something goes in. False where something keeps them from it, or it is on already. </summary>
    public bool Begin() => Fresh = Watch.Begin();

    /// <summary> A round alone ends for a reason of the world outside it, as a change of zone. </summary>
    public bool EndFor(string why) => Watch.EndFor(why);

    /// <summary> Off at once with nothing left to fade: as when the plugin lets go of every bone. </summary>
    public void Stop(string why)
    {
        if (Active)
            Dirty = true;
        Watch.Stop(why);
        Shown = shownVelocity = PartnerShown = partnerVelocity = rock = rockVelocity = rockTurns = warm = warmVelocity = 0f;
        OwnRocks = partnerSaysRock = partnerRocks = PartnerRests = Paused = PartnerPaused = false;
        last = Climax.None;
        shownAt = tailAt = breathAt = long.MinValue;
        lastLevel = lastFace = lastPress = 0f;
        ShownPartner = null;
        Now = new FlowNow(IntimatePhase.Off, Flow.Step, 1f, Climax.None, false, false, false, false);
    }

    /// <summary> What this screen says besides the flow: on with whoever reads it, or that the user has left. A round alone is nobody's to hear of. </summary>
    public IntimateWire.Says Says => Active && Partner != null ? IntimateWire.Says.On : Watch.Left ? IntimateWire.Says.Left : IntimateWire.Says.None;

    /// <summary> What to tell the partner right now: the flow, and the socket picked. </summary>
    /// <remarks> A partner from before 1.8 would throw away a record that says Outside, and the two counts would drift: it hears "none picked". </remarks>
    public IntimateShared Share(long now) => Flow.Share(now) with
    {
        Socket = Socket.Pick == SocketPick.Outside && !PartnerKnowsFinish ? SocketPick.None : Socket.Pick,
        SocketRev = Socket.Rev,
        // What the partner picked for the user they know by themselves, and it is not the user's to say; what the user picked for them an Entwine from before hears by this alone.
        PullOut = Socket.OutMine || (Socket.Ruled && BarsTheirs),
        Aim = Socket.Aim,
        SaysRock = true,
        Rests = OwnRests,
        Rocks = OwnRocks,
        Paused = Paused,
    };

    /// <summary> The partner's screen said this. </summary>
    public bool Hear(IntimateWire.Says says, in IntimateShared theirs, long heardAt, bool theirsWinsTies, long now)
    {
        if (!Active || Partner == null)
            return false;

        if ((says & IntimateWire.Says.On) == 0)
        {
            partnerOnAt = long.MinValue;
            return false;
        }

        partnerOnAt = now;
        (partnerSaysRock, partnerRocks, PartnerRests, PartnerPaused) = (theirs.SaysRock, theirs.Rocks, theirs.Rests, theirs.Paused);
        PartnerTakesPicks = theirs.KnowsSync || theirs.KnowsLineUp;

        Flow.TopStep = theirs.KnowsMorePaces ? IntimatePace.Top : IntimatePace.OldTop;

        // Outside picked before the partner's first word arrived went out as "none picked": it is said anew, as a newer pick.
        if (theirs.KnowsFinish && !PartnerKnowsFinish && Socket.Pick == SocketPick.Outside)
        {
            Socket.Set(SocketPick.Outside);
            Dirty = true;
        }

        PartnerKnowsFinish = theirs.KnowsFinish;
        var (hadPick, hadOut, hadAim) = (Socket.Pick, Socket.OutTheirs, Socket.Aim);
        // A partner from before 1.8 says back the "none picked" it heard for Outside: that is no pick of theirs.
        var echo = !theirs.KnowsFinish && Socket.Pick == SocketPick.Outside && theirs.Socket == SocketPick.None && theirs.SocketRev == Socket.Rev;
        var picked = !echo && Socket.Merge(theirs.Socket, theirs.SocketRev, theirsWinsTies, theirs.KnowsFinish, theirs.PullOut, theirs.Aim);
        if (picked && Socket.Pick != hadPick && Socket.Pick != SocketPick.None)
            (PartnerPicked, partnerPickedAt, PickedHere) = (Socket.Pick, now, false);
        if (picked && (Socket.OutTheirs != hadOut || Socket.Aim != hadAim))
            (partnerFinishAt, PartnerSaidOut) = (now, Socket.OutTheirs || Socket.OutTheirs == hadOut);
        var (step, had, wasHad) = (Flow.Step, Flow.HasClimax, Flow.WasHad(heardAt));
        if (!Flow.Merge(theirs, heardAt, theirsWinsTies))
            return picked;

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

    /// <summary> With no animation that goes round the hips of whoever gives rock by themselves. </summary>
    public bool Rocks => rock > 0.5f;

    /// <summary> True while the partner's screen says it is on too: "Same pace on both screens". </summary>
    public bool InStep(long now) => Active && partnerOnAt != long.MinValue && now - partnerOnAt <= (long)(InStepFor * 1_000_000.0);

    /// <summary> What the user's own body, and the partner's, show of the climax this frame. </summary>
    public ClimaxBody BodyOf(bool own)
    {
        var (shown, speed) = own ? (Shown, Speed) : (PartnerShown, PartnerSpeed);
        var body = ClimaxBody.From(own ? last : theirs, own ? lastGives : !lastGives, shown);
        if (body.Gives)
            body.Rock = RockDepth * rock * shown * (0.5f - 0.5f * MathF.Cos(2f * MathF.PI * rockTurns));
        body.Rate = shown > 0f ? Math.Clamp(0.6f + 0.4f * speed, 0.7f, 1.25f) : 0f;
        if (!own)
            return body;

        // With a partner in it both shares are the same number, so nothing of this is there.
        body.Alone = MathF.Max(Shown - PartnerShown, 0f);
        body.Warm = warm * shown;
        body.Breath += Climax.BreathTurn * WarmBreath * body.Warm * (0.5f - 0.5f * MathF.Cos(2f * MathF.PI * breathTurns));
        return body;
    }

    /// <summary> What a toy runs at for the climax, 0 to 1, or below 0 while it goes by what the body feels as always. </summary>
    public float Toy => Active && Now.Climax.Toy >= 0f ? Now.Climax.Toy * Shown : -1f;
}

/// <summary> What the engine's own state says of one body as far as intimate mode goes: the deepest plug that counts as in, either way round. </summary>
/// <remarks> Outside: nothing is in, but a plug kept out of the socket lies along the body beside it, which counts as with it. </remarks>
internal readonly record struct IntimateLink(bool In, Member? Partner, bool Gives, float Depth, float Share, SocketState? Socket, bool Outside = false, float Along = 0f);

internal sealed partial class LinkEngine
{
    /// <summary> The plug that is in, for a body: its own in somebody's socket, or somebody's in one of its own, whichever is deeper. </summary>
    public static IntimateLink IntimateLinkOf(Member body)
    {
        var (best, deepest) = (default(IntimateLink), 0f);
        foreach (var plug in body.Plugs)
        {
            if (plug.Target is not { } socket || !plug.Solved || !ReferenceEquals(socket.Enter.Plug, plug))
                continue;

            var e = socket.Enter;
            var deep = RestedDepth(e, plug);
            if (!e.Light && IntimateWatch.CountsAsIn(deep, e.Length, e.Strength) && deep > deepest)
                (best, deepest) = (new IntimateLink(true, socket.Owner, true, e.Depth, e.Share, socket), deep);
        }

        foreach (var socket in body.Sockets)
        {
            var e = socket.Enter;
            if (e.Plug is not { Friend: false } plug || e.Light)
                continue;

            // Somebody's plug in a socket of a body whose own hips are back just now may be the deeper for that alone: it takes the lead only by more than that.
            var deep = RestedDepth(e, plug);
            if (IntimateWatch.CountsAsIn(deep, e.Length, e.Strength) && deep > deepest + (best.Gives && body.React.RestBack > 0f ? body.React.RestBack : 0f))
                (best, deepest) = (new IntimateLink(true, plug.Owner, false, e.Depth, e.Share, socket), deep);
        }

        if (best.In)
            return best;

        // Nothing is in: a plug kept out (the menu's Outside, a pull-out) that lies along the body counts as with it.
        if (OutsideOf(body) is { OutOf: { } lain } lying && ReferenceEquals(lain.Enter.Beside, lying))
            return new IntimateLink(true, lain.Owner, true, 0f, 0f, lain, Outside: true, Along: lying.OutAlong);

        foreach (var socket in body.Sockets)
        {
            if (socket.Enter.Beside is { } by)
                return new IntimateLink(true, by.Owner, false, 0f, 0f, socket, Outside: true, Along: by.OutAlong);
        }

        return best;
    }

    /// <summary> True while a plug of one body counts as in a socket of the other, as intimate mode counts it. </summary>
    public static bool GivesInto(Member giver, Member taker)
    {
        foreach (var plug in giver.Plugs)
        {
            if (EnteredBy(plug) is { } socket && ReferenceEquals(socket.Owner, taker) && HasIn(socket))
                return true;
        }

        return false;
    }

    /// <summary> The socket this plug goes into now, however deep; null for none. </summary>
    internal static SocketState? EnteredBy(PlugState plug) => plug is { Solved: true, Target: { } socket } && ReferenceEquals(socket.Enter.Plug, plug) ? socket : null;

    /// <summary> True while something counts as in this socket, whoever's it is or a floating friend: never a tongue, nor what lies along the outside. </summary>
    internal static bool HasIn(SocketState socket)
        => socket.Enter is { Light: false, Plug: { } plug } e && IntimateWatch.CountsAsIn(RestedDepth(e, plug), e.Length, e.Strength);

    /// <summary> How deep a plug counts for who is in whom, without what the giver's hips draw back while the two rest.
    /// Else that small movement could pass the lead to and fro where each is in the other. </summary>
    private static float RestedDepth(EnterState e, PlugState plug)
        => e.Depth > 0f && !plug.IsTongue && plug.Owner.React.RestBack is > 0f and var back && float.IsFinite(back) ? e.Depth + back : e.Depth;
}
