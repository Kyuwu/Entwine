using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;

namespace Entwine.Deform;

internal sealed partial class LinkEngine
{
    internal static class Stage
    {
        public const int Upkeep = 0, Skin = 1, Head = 2, Read = 3, EmotesActs = 4, Pins = 5, PairHugs = 6, HugLean = 7, GiveReact = 8, Plugs = 9,
            Entering = 10, PairHands = 11, PairSpots = 12, Sockets = 13, ArmHold = 14, ArmHug = 15, ArmTouch = 16, ArmAct = 17, Fingers = 18,
            HeldCheck = 19, Begin = 20, End = 21, Count = 22;

        public static readonly string[] Names =
        [
            "upkeep", "skin", "head", "read", "emo+acts", "pins", "pair hugs", "hug lean", "give+react", "plugs",
            "entering", "pair hand", "pair spot", "sockets", "arm hold", "arm hug", "arm touch", "arm act", "clasp",
            "held chk", "begin", "end",
        ];

        /// <summary> The parts put together as a frame is usually spoken of. </summary>
        public static readonly (string Name, int[] Stages)[] Groups =
        [
            ("read bones", [Begin, Upkeep, Read, End]),
            ("skin", [Skin]),
            ("pairing", [EmotesActs, Pins, PairHugs, PairHands, PairSpots]),
            ("head+lean", [Head, HugLean]),
            ("arms", [ArmHold, ArmHug, ArmTouch, ArmAct]),
            ("fingers", [Fingers]),
            ("plugs", [Plugs]),
            ("reactions", [GiveReact, Entering, Sockets, HeldCheck]),
        ];
    }

    /// <summary> As <see cref="Step"/>, adding to <paramref name="ticks"/> (one entry per <see cref="Stage"/>) what each part took. </summary>
    internal void StepTimed(List<Member> members, bool enabled, float blendTime, in TestMotion test, float dt, bool handsEnabled, long[] ticks, long[]? bytes = null)
    {
        var at = Stopwatch.GetTimestamp();
        var allocated = bytes != null ? GC.GetAllocatedBytesForCurrentThread() : 0L;
        void Mark(int stage)
        {
            if (bytes != null)
            {
                var have = GC.GetAllocatedBytesForCurrentThread();
                bytes[stage] += have - allocated;
                allocated = have;
            }

            var now = Stopwatch.GetTimestamp();
            ticks[stage] += now - at;
            at = now;
        }

        stepCount++;
        stepOn = enabled;
        foreach (var member in members)
        {
            (member.BowWritten, member.BowNeck) = (Quaternion.Identity, 0f);
            member.Sync();
        }

        Mark(Stage.Upkeep);

        EaseSurfaces(members, dt);
        ReadTouchSkins(members);
        Mark(Stage.Skin);

        var gazing = Gazes(members, enabled, dt);
        gazing |= Leans(members, enabled, dt);
        Mark(Stage.Head);

        foreach (var member in members)
            Read(member);
        Mark(Stage.Read);

        DropStaleTargets(members);

        if (test.Active && test.Mover != null)
            testMover = test.Mover;

        var moverPresent = testMover != null && Contains(members, testMover);
        testWeight = DeformMath.Ease(testWeight, enabled && AllowAdult && test.Active && moverPresent && !testMover!.NoAdult ? 1f : 0f, ref testVelocity, dt, 0.5f);
        if (testWeight > 0f && moverPresent)
        {
            if (ApplyTestMotion(members, testMover!, test, dt))
            {
                foreach (var member in members)
                    Read(member);
            }
        }
        else
        {
            TestStatus = !AllowAdult && test.Active ? "needs adult content" : test.Active ? "waiting" : "off";
            if (testWeight <= 0f && !test.Active)
                testMover = null;
        }

        Mark(Stage.Upkeep);

        if (Begins(EnginePart.Reaching))
            HelpReach(members, enabled, dt);
        if (Begins(EnginePart.Kisses))
            LiftForKisses(members, dt);
        if (Begins(EnginePart.Reaching))
            FollowFeet(members, enabled, dt);
        if (Begins(EnginePart.Thrusts))
            GoWithStrokes(members, enabled, dt);
        else
            ForgetStrokes(members);
        Begins(EnginePart.None);
        Mark(Stage.HugLean);

        Emotes(members, enabled && handsEnabled, dt);
        SettleActs(members, enabled, dt);
        Mark(Stage.EmotesActs);

        ClaimPins(members, enabled && handsEnabled, dt);
        Mark(Stage.Pins);

        PairHugs(members, enabled && handsEnabled, blendTime, dt);
        if (Begins(EnginePart.Kisses))
            PairKisses(members, enabled && handsEnabled, dt);
        Begins(EnginePart.None);
        Mark(Stage.PairHugs);

        var leaned = LeanForHugs(members, blendTime, dt);
        Mark(Stage.HugLean);

        ReadSway(members, dt);
        var gave = WriteGive(members, dt);
        gave |= WriteSway(members);
        gave |= WriteReactions(members, blendTime, dt);
        if (gave && Begins(EnginePart.Thrusts))
            KeepPlanted(members);
        gave |= Begins(EnginePart.Kisses) && WriteKisses(members, dt);
        Begins(EnginePart.None);
        Mark(Stage.GiveReact);

        if (leaned || gave)
        {
            foreach (var member in members)
            {
                if ((leaned && member.HugWeight > 0f) || member.GiveMoved)
                    Read(member);
            }
        }

        ReadProfiles(members);
        Mark(Stage.Read);

        foreach (var member in members)
        {
            foreach (var plug in member.Plugs)
                UpdatePlug(plug, members, enabled, blendTime, dt);
        }

        foreach (var member in members)
        {
            foreach (var plug in member.Plugs)
                WritePump(plug);
        }

        Mark(Stage.Plugs);

        RereadShafts(members);
        Mark(Stage.Read);

        SenseEntering(members, enabled, dt);
        Mark(Stage.Entering);

        PairHands(members, enabled && handsEnabled, dt);
        Mark(Stage.PairHands);

        PairSpots(members, enabled && handsEnabled, dt);
        Mark(Stage.PairSpots);

        KeepClear(members, enabled && handsEnabled, dt);
        touchStamp++;
        foreach (var member in members)
        {
            foreach (var hand in member.Hands)
                hand.Carried = BackTaken(member) ? hand.ShoulderWorld - hand.ShoulderPlain : Vector3.Zero;
        }

        Mark(Stage.PairSpots);

        var any = testWeight > 0f || gazing;
        foreach (var member in members)
        {
            foreach (var socket in member.Sockets)
            {
                UpdateSocket(socket, enabled, blendTime, dt);
                WriteOpening(socket);
                WriteBulge(socket);
                any |= socket.Weight > 0f || socket.Enter.Active;
            }

            foreach (var plug in member.Plugs)
                any |= plug.Weight > 0f || plug.OutWeight > 0f;
            Mark(Stage.Sockets);

            foreach (var hand in member.Hands)
            {
                hand.ClearShown = Vector3.Zero;
                int stage;
                if (hand.Act is { World: not null, Phase: not ActPhase.Return } && Begins(EnginePart.Things))
                {
                    UpdateWorldAct(hand, dt);
                    stage = Stage.ArmAct;
                }
                else if (hand.Act != null)
                {
                    UpdateAct(hand, blendTime, dt);
                    stage = Stage.ArmAct;
                }
                else if (InHug(hand))
                {
                    UpdateHugHand(hand, blendTime, dt);
                    stage = Stage.ArmHug;
                }
                else if (hand.Spot != null || (hand.Partner == null && hand.WantedSpot != null))
                {
                    UpdateTouch(hand, blendTime, dt);
                    stage = Stage.ArmTouch;
                }
                else
                {
                    UpdateHand(hand, blendTime, dt);
                    stage = Stage.ArmHold;
                }

                Begins(EnginePart.None);
                if (hand.Act == null && hand.ArmStep != stepCount && hand.Clear != Vector3.Zero)
                    ShowClear(hand, dt);
                hand.Use = Moving(hand);
                RememberShown(hand);
                any |= hand.Weight > 0f || hand.Clear != Vector3.Zero;
                Mark(stage);
            }

            foreach (var foot in member.Feet)
            {
                if (foot.Act is { World: not null, Phase: not ActPhase.Return } && Begins(EnginePart.Things))
                    UpdateWorldAct(foot, dt);
                else if (foot.Act != null)
                    UpdateAct(foot, blendTime, dt);
                Begins(EnginePart.None);
                NoteThing(foot);
                foot.Use = Moving(foot);
                RememberShown(foot);
                any |= foot.Weight > 0f;
            }

            Mark(Stage.ArmAct);

            any |= member.HugWeight > 0f || member.Give.Count > 0 || member.Lean != Vector3.Zero || member.React.Active || member.Climax.Shows || member.React.Peak > 0f || member.Sway.Count > 0 || member.KissLift != 0f
                   || member.KissWeight > 0f || member.KissEyes > 0f || member.KissFace > 0f || member.Stands || member.Glad > 0f || member.React.Pleased > 0f || CumEyesShow(member);
        }

        any |= FinishFingers(members, dt);
        Mark(Stage.Fingers);

        BeginMarkSkin(members);
        Mark(Stage.Skin);

        CheckHeld(members);
        ReadRims(members);
        Mark(Stage.HeldCheck);

        HasWeight = any;
    }

    internal long BenchStepCount => stepCount;

    /// <summary> One arm worked out for a point, nothing written: what LinkEngine.SolveArm costs. </summary>
    internal static float BenchSolveArm(HandState hand, Vector3 gripModel, Vector3 palmModel, Vector3 fingersModel, bool facing, long step, float dt)
    {
        var solve = SolveArm(hand, gripModel, palmModel, fingersModel, facing, 1f, step, dt);
        return solve.Wrist.X + solve.Shortfall;
    }

    /// <summary> One character's parts read once more, as at the start of a step. </summary>
    internal void BenchRead(Member member) => Read(member);

    internal static void BenchReadHands(Member member)
    {
        foreach (var hand in member.Hands)
            ReadHand(hand, member.Editor);
    }

    internal static void BenchReadSpots(Member member)
    {
        foreach (var spot in member.Spots)
            ReadSpot(spot, member.Editor);
    }

    internal static void BenchReadSockets(Member member)
    {
        foreach (var socket in member.Sockets)
            ReadSocket(socket, member.Editor);
    }

    internal static void BenchReadPlugs(Member member)
    {
        foreach (var plug in member.Plugs)
            ReadPlug(plug, member.Editor);
    }

    /// <summary> The nearest socket for the window to name, worked out the long way for every socket (the whole of PlugSolver.Assess): which one, how far, at what angle, and the plug's reach. </summary>
    internal (SocketState? Socket, float Distance, float Angle, float Reach) BenchNearest(PlugState plug, List<Member> members)
    {
        var owner = plug.Owner;
        var settings = SettingsFor(plug);
        var rest = plug.Rest.AsSpan(0, plug.Count);
        var metresPerUnit = owner.Editor!.WorldPerModel;
        (SocketState? Socket, float Distance, float Angle, float Reach) nearest = (null, float.MaxValue, 0f, 0f);
        var solver = new PlugSolver();
        foreach (var other in members)
        {
            if (ReferenceEquals(other, owner) || !other.Ready || other.NoAdult || !MayLink(owner, other))
                continue;

            foreach (var socket in other.Sockets)
            {
                if (!socket.Setup.Enabled || !socket.Found || !solver.Assess(rest, TargetFor(plug, socket, owner.Editor!.ToModel(socket.WorldPos)), settings))
                    continue;

                if (solver.Distance * metresPerUnit < nearest.Distance)
                    nearest = (socket, solver.Distance * metresPerUnit, solver.AngleDegrees, settings.RangeFactor * solver.Length * metresPerUnit);
            }
        }

        return nearest;
    }

    /// <summary> What a socket far out of a plug's reach costs it while it chooses among sockets: where the socket is, as the plug's body sees it, and that it is out of sight. </summary>
    internal float BenchPassOver(PlugState plug, SocketState socket)
    {
        var at = plug.Owner.Editor!.ToModel(socket.WorldPos + new Vector3(30f, 0f, 0f));
        return scratch.OutOfSight(at, SocketOpening, SettingsFor(plug), out var far) ? far : 0f;
    }

    /// <summary> How one plug sees one socket and whether it could go in: what choosing among sockets costs for each it looks at closely. </summary>
    internal bool BenchAssess(PlugState plug, SocketState socket)
    {
        var target = TargetFor(plug, socket, plug.Owner.Editor!.ToModel(socket.WorldPos));
        return scratch.Assess(plug.Rest.AsSpan(0, plug.Count), target, SettingsFor(plug));
    }
}
