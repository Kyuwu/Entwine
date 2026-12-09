using System;
using Entwine.Deform;
using Entwine.Intimate;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using FFXIVClientStructs.Havok.Animation.Playback;
using FFXIVClientStructs.Havok.Animation.Playback.Control.Default;

namespace Entwine.Interop;

/// <summary>
/// Reads and sets where a character's body is in its looping animation, for Sync: the clock of
/// the game's own animation control (hkaDefaultAnimationControl.LocalTime), on this computer only. Plain reads and
/// one float written per animation; no function of the game is called and nothing is hooked.
/// </summary>
/// <remarks>
/// Where it is, as checked against ffxiv_dx11.exe of 2026-12-08 (offsets as FFXIVClientStructs 7.58.1 has them):
///   Character.DrawObject (a CharacterBase) -> Skeleton -> PartialSkeletons[0] (the body) -> the animated skeleton at
///   +0x138 (the game adds every animation of the body there: its call of hkaAnimatedSkeleton.addAnimationControl reads
///   +0x138 or +0x140 and keeps which in AnimationController+0x53) -> AnimationControls (+0x20 data, +0x28 count; the
///   game steps each one through its virtual function at +0x20 every frame).
///   The control's update (its vtable's fifth entry) reads LocalTime +0x10, PlaybackSpeed +0x5C, the binding +0x38 ->
///   its animation +0x18 -> Duration +0x14, the crops +0x9C and +0xA0, MaxCycles +0x68, and writes Weight +0x14. It
///   keeps the time absolute: Start = crop at the start, End = Duration less the crop at the end, and wraps at
///   End - Start. The game's own AnimationControllerHandle.SetLocalTime writes LocalTime the same plain way.
/// The main loop is the control of the body with the most weight that loops by itself (MaxCycles 0 or less) or has
/// not played its cycles yet. Other controls of the body's partial skeletons that are exactly as long and at the same
/// time (a face or an upper body that came with the same loop) are moved with it, so they stay with it.
///
/// What can go wrong, and what happens then:
///   a pointer that is null, odd or outside the user part of memory, or a control whose virtual table is not inside
///     the game: that body reads as "no loop", nothing is written;
///   numbers that cannot be believed (not finite, a loop under a quarter of a second or over ten minutes, a time
///     outside its loop, a speed over 4): the same;
///   the user's own character not laid out as expected (its timelines do not point back to it): off for good, said
///     once; any other character not laid out so: that body reads as "no loop";
///   anything that throws: caught here, off for good, never passed on to the game.
/// </remarks>
internal sealed unsafe class LoopClocks : ILoopGame
{
    private const int MostControls = 16, MostPartials = 8;

    private readonly nint moduleStart, moduleEnd;
    private readonly Func<nint, nint> skeletonOf;
    private volatile bool failed;

    // The virtual table of the first control taken: every other one has to have the same.
    private nint controlTable;

    public string? Failure { get; private set; }

    public bool Works => !failed;

    public LoopClocks()
    {
        var module = Plugin.SigScanner.Module;
        moduleStart = module.BaseAddress;
        moduleEnd = module.BaseAddress + module.ModuleMemorySize;
        skeletonOf = character => (nint)PoseEditor.FindSkeleton((GameObject*)character);
    }

    /// <summary> For the offline checks: made-up memory, with where its skeletons are and where its "game" lies. </summary>
    internal LoopClocks(Func<nint, nint> skeletonOf, nint moduleStart, nint moduleEnd)
    {
        this.skeletonOf = skeletonOf;
        this.moduleStart = moduleStart;
        this.moduleEnd = moduleEnd;
    }

    public bool TryRead(nint character, out LoopClock clock, out LoopWhy why)
    {
        clock = LoopClock.None;
        why = default;
        if (failed)
        {
            why = new LoopWhy(LoopNot.Off);
            return false;
        }

        try
        {
            if (!Body(character, out var skeleton, out why))
                return false;

            var main = Main(skeleton, out var read, out why, out _, out _);
            if (main == null)
                return false;

            var timeline = ((Character*)character)->Timeline.TimelineSequencer.TimelineIds[0];
            clock = new LoopClock((nint)main, timeline, read.Time, read.Start, read.End, read.Rate);
            return true;
        }
        catch (Exception e)
        {
            Off($"an error while reading a loop ({e.GetType().Name}: {e.Message})");
            why = new LoopWhy(LoopNot.Off);
            return false;
        }
    }

    public bool TrySet(nint character, in LoopClock read, float time, out int layers)
    {
        layers = 0;
        if (failed || !float.IsFinite(time) || time < read.Start - LoopMath.SameLength || time > read.End + LoopMath.SameLength)
            return false;

        try
        {
            if (!Body(character, out var skeleton, out _))
                return false;

            // Only the very control read this frame, still where it was.
            var main = Main(skeleton, out var now, out _, out var index, out var count);
            if (main == null || (nint)main != read.Control || MathF.Abs(now.Time - read.Time) > 1e-4f)
                return false;

            var shift = time - read.Time;
            main->hkaAnimationControl.LocalTime = time;
            layers = MoveLayers(skeleton, main, now, shift);

            // Which of the body's animations was taken, so the log shows it is the loop.
            FileLog.Write($"animation sync: set animation {index + 1} of {count} on the body (weight {now.Weight:F2}, {(now.Loops ? "loops by itself" : $"plays {main->MaxCycles} times")}, {now.End - now.Start:F2} s loop) to {time:F2} s; {layers} more moved with it");
            return true;
        }
        catch (Exception e)
        {
            Off($"an error while setting a loop ({e.GetType().Name}: {e.Message})");
            return false;
        }
    }

    // ---- reading ----

    /// <summary> One control as read: its numbers, and whether they can be believed. </summary>
    private readonly record struct Read(float Time, float Start, float End, float Rate, float Weight, bool Loops)
    {
        public LoopClock Clock(nint control) => new(control, 0, Time, Start, End, Rate);
    }

    /// <summary> The character's skeleton, after checking it is a character laid out as expected. </summary>
    private bool Body(nint character, out Skeleton* skeleton, out LoopWhy why)
    {
        skeleton = null;
        why = default;
        if (!Plausible(character))
        {
            why = new LoopWhy(LoopNot.NotDrawn);
            return false;
        }

        var actor = (GameObject*)character;
        if (actor->ObjectKind is not (ObjectKind.Pc or ObjectKind.BattleNpc or ObjectKind.EventNpc or ObjectKind.Retainer or ObjectKind.Companion))
        {
            why = new LoopWhy(LoopNot.NotCharacter);
            return false;
        }

        // The game's own pointer from the timelines back to their character must lead back here. If it does not for
        // the user's own character (the first in the game's list), nothing is where Entwine expects it, and nothing is
        // read or written from now on; any other such character is only left alone.
        if ((nint)((Character*)character)->Timeline.OwnerObject != character)
        {
            if (actor->ObjectIndex != 0)
            {
                why = new LoopWhy(LoopNot.NotLaidOut);
                return false;
            }

            Off("your character is not laid out as expected (the game was probably patched)");
            why = new LoopWhy(LoopNot.Off);
            return false;
        }

        skeleton = (Skeleton*)skeletonOf(character);
        if (skeleton == null || skeleton->PartialSkeletonCount == 0 || !Plausible(skeleton->PartialSkeletons))
        {
            why = new LoopWhy(LoopNot.NotDrawn);
            return false;
        }

        return true;
    }

    /// <summary> The body's main loop: on partial skeleton 0, the control with the most weight that loops. Null for none. </summary>
    private hkaDefaultAnimationControl* Main(Skeleton* skeleton, out Read best, out LoopWhy why, out int index, out int count)
    {
        best = default;
        why = default;
        index = -1;
        count = 0;
        var animated = Animated(&skeleton->PartialSkeletons[0], 0);
        if (animated == null)
        {
            why = new LoopWhy(LoopNot.NoAnimations);
            return null;
        }

        count = animated->AnimationControls.Length;
        if (count <= 0 || count > MostControls || !Plausible(animated->AnimationControls.Data))
        {
            why = count <= 0 ? new LoopWhy(LoopNot.NoAnimations) : new LoopWhy(LoopNot.TooManyAnimations, Count: count);
            return null;
        }

        hkaDefaultAnimationControl* found = null;
        LoopWhy first = default;
        for (var i = 0; i < count; i++)
        {
            var control = animated->AnimationControls.Data[i].Value;
            if (!TryControl(control, out var read, out var not) || read.Weight < 0.5f)
            {
                if (first.Not == LoopNot.None)
                    first = not.Not != LoopNot.None ? not : new LoopWhy(LoopNot.LowWeight, A: read.Weight);
                continue;
            }

            // One that loops by itself before one that plays a number of times; then the one with the most weight.
            if (found == null || (read.Loops && !best.Loops) || (read.Loops == best.Loops && read.Weight > best.Weight + 1e-3f))
            {
                found = control;
                best = read;
                index = i;
            }
        }

        why = found != null ? default : first with { Not = LoopNot.NoneLoops, First = first.Not, Count = count };
        return found;
    }

    /// <summary> Reads one control; false when anything about it cannot be believed, with why. </summary>
    private bool TryControl(hkaDefaultAnimationControl* control, out Read read, out LoopWhy why)
    {
        read = default;
        why = default;
        if (!Plausible(control))
        {
            why = new LoopWhy(LoopNot.OddAddress);
            return false;
        }

        // Its virtual table has to be inside the game, and the same as every other control's taken so far.
        var table = *(nint*)control;
        if (table < moduleStart || table >= moduleEnd || (controlTable != 0 && table != controlTable))
        {
            why = new LoopWhy(table < moduleStart || table >= moduleEnd ? LoopNot.NotGameObject : LoopNot.OtherKind);
            return false;
        }

        var binding = control->hkaAnimationControl.Binding.ptr;
        var animation = Plausible(binding) ? binding->Animation.ptr : null;
        if (!Plausible(animation))
        {
            why = new LoopWhy(LoopNot.NoAnimation);
            return false;
        }

        var duration = animation->Duration;
        var cropStart = control->CropStartAmountLocalTime;
        var cropEnd = control->CropEndAmountLocalTime;
        var time = control->hkaAnimationControl.LocalTime;
        var weight = control->hkaAnimationControl.Weight;
        var rate = control->PlaybackSpeed;
        var cycles = control->MaxCycles;
        if (!float.IsFinite(duration) || !float.IsFinite(cropStart) || !float.IsFinite(cropEnd) || !float.IsFinite(weight) || cropEnd < 0f || weight < 0f || weight > 1.01f)
        {
            why = new LoopWhy(LoopNot.BadNumbers, A: duration, B: weight);
            return false;
        }

        // A control that played its cycles and stopped is no loop any more.
        if (cycles > 0 && control->OverflowCount >= (uint)cycles)
        {
            why = new LoopWhy(LoopNot.PlayedOut, Cycles: cycles);
            return false;
        }

        read = new Read(time, cropStart, duration - cropEnd, rate, weight, cycles <= 0);
        if (!LoopMath.Sane(read.Clock((nint)control)))
        {
            why = new LoopWhy(LoopNot.BadLoop, A: cropStart, B: duration - cropEnd, C: time, D: rate);
            return false;
        }

        if (controlTable == 0)
            controlTable = table;
        return true;
    }

    /// <summary> One of a partial skeleton's two animated skeletons; null when it has none, or an odd one. </summary>
    private static hkaAnimatedSkeleton* Animated(PartialSkeleton* partial, int which)
    {
        if (!Plausible(partial))
            return null;

        var animated = partial->GetHavokAnimatedSkeleton(which);
        return Plausible(animated) ? animated : null;
    }

    // ---- writing ----

    /// <summary>
    /// Every other control of the body's partial skeletons that plays in step with the main one (as long, from the
    /// same start, at the same time to within a frame) is moved by as much. Returns how many.
    /// </summary>
    private int MoveLayers(Skeleton* skeleton, hkaDefaultAnimationControl* main, in Read mainRead, float shift)
    {
        var moved = 0;
        var partials = Math.Min((int)skeleton->PartialSkeletonCount, MostPartials);
        for (var p = 0; p < partials; p++)
        {
            for (var which = 0; which < 2; which++)
            {
                var animated = Animated(&skeleton->PartialSkeletons[p], which);
                if (animated == null)
                    continue;

                var count = animated->AnimationControls.Length;
                if (count <= 0 || count > MostControls || !Plausible(animated->AnimationControls.Data))
                    continue;

                for (var i = 0; i < count; i++)
                {
                    var control = animated->AnimationControls.Data[i].Value;
                    if (control == main || !TryControl(control, out var read, out _) || read.Weight <= 0f)
                        continue;

                    if (MathF.Abs(read.End - mainRead.End) > 1f / 60f || MathF.Abs(read.Start - mainRead.Start) > 1f / 60f || MathF.Abs(read.Time - mainRead.Time) > LoopMath.SameLength)
                        continue;

                    var clock = read.Clock((nint)control);
                    control->hkaAnimationControl.LocalTime = LoopMath.TimeFor(clock, read.Time + shift);
                    moved++;
                }
            }
        }

        return moved;
    }

    // ---- safety ----

    /// <summary> True for a pointer that can be the game's: not null, inside the user part of memory, and aligned as the game aligns its objects. </summary>
    private static bool Plausible(void* p) => Plausible((nint)p);

    private static bool Plausible(nint p) => (ulong)p >= 0x10000 && (ulong)p < 0x0000_7FFF_FFFF_0000 && (p & 7) == 0;

    private void Off(string why)
    {
        if (failed)
            return;

        failed = true;
        Failure = why;
        FileLog.Write($"animation sync: off, {why}. Nothing of the game is touched.");
        try
        {
            Plugin.Log.Warning($"Entwine does not sync animations: {why}.");
        }
        catch (Exception)
        {
            // The log is not worth an error.
        }
    }
}
