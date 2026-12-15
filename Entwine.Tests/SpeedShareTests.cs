using System;
using System.Collections.Generic;
using System.Numerics;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine.Tests;

/// <summary> A speed of its own for each character, kept in its setup and shared with pairs; a companion's speed and Line up spot told to pairs; Line up placed by hand. </summary>
internal static class SpeedShareTests
{
    public static void Run(T t)
    {
        ManyAtTheirOwn(t);
        KeepTheirTracks(t);
        TwoStillAsBefore(t);
        SetupKeepsIt(t);
        CompanionTold(t);
        OlderBoxes(t);
        PlacedByHand(t);
        SameOnBothScreens(t);
    }

    /// <summary> Both screens draw the same one of the two on the same spot: the partner on the user's, or the user on the partner's, as chosen on either screen. </summary>
    private static void SameOnBothScreens(T t)
    {
        var (aAt, aYaw, bAt, bYaw) = (new Vector3(0f, 0f, 0f), 0.3f, new Vector3(1f, 0.1f, 0.5f), 1.4f);
        var (aTurn, bTurn) = (LineUpMath.YawTurn(aYaw), LineUpMath.YawTurn(bYaw));
        var (aAnchor, bAnchor) = (LineUpMath.AnchorOf(aAt, aTurn, aAt.Y), LineUpMath.AnchorOf(bAt, bTurn, bAt.Y));

        LineUpShared Through(LineUpShared said)
        {
            Span<byte> record = stackalloc byte[LineUpWire.Bytes];
            LineUpWire.Write(record, said);
            return LineUpWire.TryRead(record, out var read) ? read : default;
        }

        (Vector3 At, string Who) Drawn(LineUpState state, LineUpAnchor own, Vector3 ownAt, Quaternion ownTurn, LineUpAnchor partner, Vector3 partnerAt, Quaternion partnerTurn, string ownName, string partnerName)
            => state.MoveSelf
                ? (LineUpMath.Target(partner, state.View.Inverse(), own, ownAt, ownTurn).Position, ownName)
                : (LineUpMath.Target(own, state.View, partner, partnerAt, partnerTurn).Position, partnerName);

        foreach (var self in new[] { false, true })
        {
            var (a, b) = (new LineUpState(), new LineUpState());
            a.Toggle();
            a.Place(new LineUpOffset(0.2f, 0.1f, -0.05f, 30f));
            a.SetMover(self);
            var heard = b.Hear(Through(a.Share()), false);
            var onA = Drawn(a, aAnchor, aAt, aTurn, bAnchor, bAt, bTurn, "A", "B");
            var onB = Drawn(b, bAnchor, bAt, bTurn, aAnchor, aAt, aTurn, "B", "A");
            t.Check(FormattableString.Invariant($"line-up, {(self ? "the one who pressed moves" : "the partner moves")}: both screens move {onA.Who} and {onB.Who}, onto the same spot ({Vector3.Distance(onA.At, onB.At) * 1000f:F2} mm apart)"),
                heard && b.On && onA.Who == onB.Who && onA.Who == (self ? "A" : "B") && Vector3.Distance(onA.At, onB.At) < 0.002f);
        }

        var fromOld = new LineUpState();
        fromOld.Hear(new LineUpShared(1, true, new LineUpOffset(0.1f, 0f, 0f, 0f), true, 0), false);
        t.Check("line-up: from an older Entwine, whose screen moves the other one, this screen moves its own, so both show the same", fromOld.MoveSelf);

        var mine = new LineUpState();
        mine.Toggle();
        var rev = mine.Rev;
        t.Check("line-up: choosing who moves is told to the partner, and choosing the same again changes nothing", mine.SetMover(true) && mine.Rev != rev && mine.Dirty && !mine.SetMover(true) && mine.Share().SenderMoves);
    }

    private sealed class Body
    {
        public float Speed = 1f;
        public ulong Mark;
        public int Writes;
    }

    private sealed class Game : IPaceGame
    {
        public readonly Dictionary<nint, Body> At = new();

        public Body Add(nint place, ulong mark, float speed = 1f) => At[place] = new Body { Mark = mark, Speed = speed };

        public float Read(nint place) => At[place].Speed;

        public void Write(nint place, float speed)
        {
            At[place].Speed = speed;
            At[place].Writes++;
        }

        public bool Still(nint place, ulong mark) => At.TryGetValue(place, out var body) && body.Mark == mark;
    }

    private static PaceWho Who(nint place, int index, bool paced = true) => new(place, index, (ulong)index + 100, ((ulong)index << 32) | 7, paced);

    private static PaceWant Want(nint place, int index, float speed) => new(Who(place, index), speed);

    /// <summary> Several characters, each at its own speed, as the game works its speeds out every frame. </summary>
    private static void ManyAtTheirOwn(T t)
    {
        var game = new Game();
        var model = new PaceModel();
        var (a, b, c, d) = (game.Add(0x10, (1UL << 32) | 7), game.Add(0x20, (2UL << 32) | 7, 0.9f), game.Add(0x30, (3UL << 32) | 7), game.Add(0x40, (4UL << 32) | 7));
        PaceWant[] wants = [Want(0x10, 1, 0.7f), Want(0x20, 2, 1.4f), Want(0x30, 3, 1f), Want(0x40, 4, 0.5f)];
        for (var f = 0; f < 60; f++)
        {
            (a.Speed, b.Speed, c.Speed, d.Speed) = (1f, 0.9f, 1f, 1f);
            model.Frame(wants, 1f / 60f, game);
        }

        t.Check(FormattableString.Invariant($"speeds: four characters, each at its own speed (x{a.Speed:F2} for 70 %, x{b.Speed:F2} for 140 % of a game speed of 0.9, x{c.Speed:F2} for 100 %, x{d.Speed:F2} for 50 %), {model.Count} kept"),
            MathF.Abs(a.Speed - 0.7f) < 1e-4f && MathF.Abs(b.Speed - 1.26f) < 1e-4f && c.Speed == 1f && MathF.Abs(d.Speed - 0.5f) < 1e-4f && model.Count == 4);

        model.Frame([Want(0x10, 1, 0.7f), Want(0x40, 4, 0.5f)], 1f / 60f, game);
        model.Frame([Want(0x10, 1, 0.7f), Want(0x40, 4, 0.5f)], 1f / 60f, game);
        t.Check(FormattableString.Invariant($"speeds: one that is no longer asked for gets the game's own speed back at once (x{b.Speed:F2}), the others keep theirs"),
            MathF.Abs(b.Speed - 0.9f) < 1e-4f && MathF.Abs(a.Speed - 0.7f) < 1e-4f && model.Count == 2);

        var many = new PaceWant[12];
        for (var i = 0; i < many.Length; i++)
        {
            game.Add(0x100 + i * 0x10, ((ulong)(20 + i) << 32) | 7);
            many[i] = Want(0x100 + i * 0x10, 20 + i, 0.8f);
        }

        model.Frame(many, 1f / 60f, game);
        t.Check($"speeds: more than it keeps asked at once: it keeps {PaceModel.MostTracks} and leaves the rest as the game has them", model.Count == PaceModel.MostTracks && !model.Fault);
        model.GiveBack(game);
        t.Check("speeds: given back, every one plays at the game's own speed again", a.Speed == 1f && d.Speed == 1f && model.Count == 0);
    }

    /// <summary> The list comes in a different order, or with someone new in front: nobody starts easing in again. </summary>
    private static void KeepTheirTracks(T t)
    {
        var game = new Game();
        var model = new PaceModel();
        var (a, b) = (game.Add(0x10, (1UL << 32) | 7), game.Add(0x20, (2UL << 32) | 7));
        game.Add(0x30, (3UL << 32) | 7);
        for (var f = 0; f < 30; f++)
            model.Frame([Want(0x10, 1, 0.6f), Want(0x20, 2, 1.5f)], 1f / 60f, game);

        var (writesA, writesB) = (a.Writes, b.Writes);
        var steady = true;
        for (var f = 0; f < 30; f++)
        {
            model.Frame(f % 2 == 0 ? [Want(0x30, 3, 0.8f), Want(0x20, 2, 1.5f), Want(0x10, 1, 0.6f)] : [Want(0x10, 1, 0.6f), Want(0x30, 3, 0.8f), Want(0x20, 2, 1.5f)], 1f / 60f, game);
            steady &= MathF.Abs(a.Speed - 0.6f) < 1e-4f && MathF.Abs(b.Speed - 1.5f) < 1e-4f;
        }

        t.Check($"speeds: the order of the list changes every frame and someone new comes in: the two already at their speed stay there without a write ({a.Writes - writesA} and {b.Writes - writesB} writes)",
            steady && a.Writes == writesA && b.Writes == writesB);
    }

    /// <summary> Intimate mode's two, at one pace, as before. </summary>
    private static void TwoStillAsBefore(T t)
    {
        var game = new Game();
        var model = new PaceModel();
        var (a, b) = (game.Add(0x10, (1UL << 32) | 7), game.Add(0x20, (2UL << 32) | 7));
        for (var f = 0; f < 30; f++)
            model.Frame(Who(0x10, 1), Who(0x20, 2), 1.3f, 1f / 60f, game);
        var both = MathF.Abs(a.Speed - 1.3f) < 1e-4f && MathF.Abs(b.Speed - 1.3f) < 1e-4f && model.Own.Place == 0x10 && model.Partner.Place == 0x20;

        for (var f = 0; f < 30; f++)
            model.Frame(Who(0x10, 1), Who(0x10, 1), 1.3f, 1f / 60f, game);
        t.Check("speeds: intimate mode's two at one pace as before, in the first two places, and the same character twice counts once", both && model.Count == 1 && MathF.Abs(b.Speed - 1f) < 1e-4f);
    }

    /// <summary> The speed lives in the setup: kept, within its range, and sent to pairs. </summary>
    private static void SetupKeepsIt(T t)
    {
        var odd = new CharacterSetup { AnimSpeed = 9f };
        odd.Sanitize();
        var none = new CharacterSetup { AnimSpeed = float.NaN };
        none.Sanitize();
        var mine = new CharacterSetup { Name = "Some One", AnimSpeed = 0.7f };
        var sent = ShareCode.Trimmed(mine, adult: false);
        var back = ShareCode.TryDecode(ShareCode.EncodeForPairs(mine, adult: false), out var decoded, out _) ? decoded : null;
        t.Check(FormattableString.Invariant($"speeds: a setup keeps its speed within {CharacterSetup.MinAnimSpeed * 100f:F0} to {CharacterSetup.MaxAnimSpeed * 100f:F0} % ({odd.AnimSpeed:F2} for 9, {none.AnimSpeed:F2} for none), and sends it to pairs, adult content or not ({sent.AnimSpeed:F2}, read back {back?.AnimSpeed:F2})"),
            odd.AnimSpeed == CharacterSetup.MaxAnimSpeed && none.AnimSpeed == 1f && MathF.Abs(sent.AnimSpeed - 0.7f) < 1e-4f && back != null && MathF.Abs(back.AnimSpeed - 0.7f) < 1e-4f);
        t.Check("speeds: what counts as a speed of its own: not 100 %, and never outside the range",
            !HandSpeed.Set(1f) && !HandSpeed.Set(1.004f) && HandSpeed.Set(0.7f) && !HandSpeed.Set(float.NaN) && HandSpeed.Clamp(5f) == HandSpeed.Most && HandSpeed.Clamp(float.NaN) == 1f);
    }

    private static SharedCompanion Companion(float speed, LineUpOffset? lineUp, bool rest = false) => new()
    {
        Name = "Lulu Lala",
        Mode = SharedMode.Following,
        Rest = rest,
        RestAt = rest ? new Vector3(10f, 0f, 10.5f) : Vector3.Zero,
        RestFacing = rest ? 1f : 0f,
        RestOwnerAt = rest ? new Vector3(10f, 0f, 10f) : Vector3.Zero,
        LookHash = 0xABCDEF,
        LookSlot = 1,
        LookLength = 300,
        Speed = speed,
        LineUp = lineUp,
    };

    /// <summary> A companion's speed and its Line up spot travel in the companion box; the pair's screen puts it on the same spot against its owner. </summary>
    private static void CompanionTold(T t)
    {
        var offset = new LineUpOffset(-0.3f, 0.1f, -0.3f, 37.5f);
        var text = CompanionShare.Encode([Companion(0.65f, offset, rest: true)], 1_700_000_000_000);
        var ok = CompanionShare.TryDecode(text, out var read, out var problem) && read.Companions.Count == 1;
        var got = ok ? read.Companions[0] : null;
        t.Check(FormattableString.Invariant($"companion box: speed and Line up spot come through ({got?.Speed:F2}, {(got?.LineUp is { } o ? LineUpMath.Describe(o) : "none")}), with its resting spot and exact look as before{(problem.Length > 0 ? $" ({problem})" : string.Empty)}"),
            got != null && MathF.Abs(got.Speed - 0.65f) < 1e-4f && got.LineUp is { } back && MathF.Abs(back.Forward + 0.3f) < 1e-4f && MathF.Abs(back.Right - 0.1f) < 1e-4f
            && MathF.Abs(back.Up + 0.3f) < 1e-4f && MathF.Abs(back.Turn - 37.5f) < 1e-3f && got.Rest && got.LookHash == 0xABCDEF && got.LookSlot == 1 && got.LookLength == 300);

        var owner = new LineUpAnchor(new Vector3(12f, 3f, -4f), 0.8f);
        var (onOwners, facing) = LineUpMath.CompanionSpot(owner, offset);
        var (onPairs, pairFacing) = LineUpMath.CompanionSpot(owner, got?.LineUp ?? default);
        t.Check(FormattableString.Invariant($"companion box: on the pair's screen it stands where it stands on its owner's, against the owner ({Vector3.Distance(onOwners, onPairs) * 1000f:F2} mm, {MathF.Abs(facing - pairFacing) * 180f / MathF.PI:F3} deg apart)"),
            Vector3.Distance(onOwners, onPairs) < 0.0015f && MathF.Abs(facing - pairFacing) < 0.001f);

        var plain = CompanionShare.Encode([Companion(1f, null)], 1_700_000_000_000);
        var plainOk = CompanionShare.TryDecode(plain, out var plainRead, out _) && plainRead.Companions.Count == 1;
        var noTail = CompanionShare.Encode([Companion(1f, null) with { LookHash = 0 }], 1_700_000_000_000);
        t.Check($"companion box: at 100 % and not lined up, nothing more is sent ({plain.Length} and {noTail.Length} characters) and it reads as the game's own speed, not lined up",
            plainOk && plainRead.Companions[0].Speed == 1f && plainRead.Companions[0].LineUp == null && noTail.Length < plain.Length);
        t.Check("companion box: a companion that is lined up or has a speed counts as changed, so the pairs are told", !Companion(1f, null).SameAs(Companion(0.7f, null)) && !Companion(1f, null).SameAs(Companion(1f, offset)) && Companion(1f, offset).SameAs(Companion(1f, offset)));
    }

    /// <summary> A box from an older Entwine reads as before; a box with the new parts still gives an older reader what it knew. </summary>
    private static void OlderBoxes(T t)
    {
        var text = CompanionShare.Encode([Companion(0.65f, new LineUpOffset(0.2f, 0f, 0f, 10f), rest: true)], 1_700_000_000_000);
        var bytes = Convert.FromBase64String(text[CompanionShare.Prefix.Length..]);
        var length = BitConverter.ToUInt16(bytes, 6);
        var cut = new byte[8 + length - 9];
        Array.Copy(bytes, cut, cut.Length);
        BitConverter.GetBytes((ushort)(length - 9)).CopyTo(cut, 6);
        var tailAt = cut.Length - 1 - 12 - 11;
        var wasTail = cut[tailAt];
        cut[tailAt] = 1 | 2;
        var older = CompanionShare.Prefix + Convert.ToBase64String(cut);
        var ok = CompanionShare.TryDecode(older, out var read, out _) && read.Companions.Count == 1;
        t.Check("companion box: one written the way an older Entwine writes it (no speed, no Line up) reads with its rest and look, at the game's own speed and not lined up",
            ok && wasTail == (1 | 2 | 4 | 8) && read.Companions[0].Rest && read.Companions[0].LookHash == 0xABCDEF && read.Companions[0].Speed == 1f && read.Companions[0].LineUp == null);
    }

    /// <summary> Dragged or typed: straight to the spot, within the limits, on the steps both screens keep, and told to the partner. </summary>
    private static void PlacedByHand(T t)
    {
        var state = new LineUpState();
        state.Toggle();
        var rev = state.Rev;
        var moved = state.Place(new LineUpOffset(0.1234f, -3f, -0.2f, 200f));
        var view = state.View;
        t.Check(FormattableString.Invariant($"line-up: placed by hand it goes straight there, within the limits and on whole millimetres ({LineUpMath.Describe(view)}), and the partner is to be told"),
            moved && MathF.Abs(view.Forward - 0.123f) < 1e-5f && view.Right == -LineUpOffset.MaxReach && MathF.Abs(view.Up + 0.2f) < 1e-5f && MathF.Abs(view.Turn + 160f) < 1e-3f && state.Rev != rev && state.Dirty);

        var again = state.Place(view);
        var bad = state.Place(new LineUpOffset(float.NaN, 0f, 0f, 0f));
        t.Check("line-up: the same spot again, or no number, changes nothing", !again && !bad && state.View == view);
        t.Check("line-up: one row set, the others left as they are", view.With(LineUpAxis.Up, 0.05f) == view with { Up = 0.05f } && view.With(LineUpAxis.Turn, 370f).Turn == 10f);
        t.Check("line-up: what a row's box shows and takes: centimetres, and degrees",
            MathF.Abs(Entwine.Windows.LineUpView.Shown(LineUpAxis.Forward, 0.123f) - 12.3f) < 1e-4f && MathF.Abs(Entwine.Windows.LineUpView.FromShown(LineUpAxis.Up, -5f) + 0.05f) < 1e-6f
            && Entwine.Windows.LineUpView.FromShown(LineUpAxis.Turn, 190f) == -170f);
    }
}
