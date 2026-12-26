using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Entwine.Anims;

namespace Entwine.Tests;

internal static partial class AnimsPlayTests
{
    /// <summary> An animation's own beginning: played once before the movement goes round, by all of them together. </summary>
    private static void Leads(T t)
    {
        var body = Person();
        var main = Sits(body);
        // From this far to the side to where the movement begins, in so many seconds.
        BoneMotion From(float side, float seconds) => Sits(body, seconds, ends: side, off: new Vector3(-side, 0f, 0f));
        FittedMotion With(BoneMotion? lead) => FittedMotion.For([new AnimRole(main, body, body) { Lead = lead is { } l ? (l, body) : null }])![0];
        float Side(Stage of) => of.Fake.Now("j_kosi", 0).Pos.X;

        // As fast as the movement itself, so that only going over could jerk.
        var led = With(From(0.3f, 2f));
        t.Check("a beginning: one that ends where the movement begins is kept, and one that ends elsewhere is left out",
            led.Lead != null && With(Sits(body, 1f, off: new Vector3(-0.6f, 0f, 0f))).Lead == null && With(null).Lead == null);

        using var stage = new Stage(body);
        using var plain = new Stage(body);
        stage.Play.Start([led]);
        plain.Play.Start([With(null)]);
        t.Check($"a beginning: it goes before the movement, which begins where it is over ({stage.Play.Clock:F2} s)", Math.Abs(stage.Play.Clock + led.Lead!.Motion.Duration) < 1e-3 && stage.Play.Leads && !plain.Play.Leads && plain.Play.Clock == 0.0);

        // The way into the pose is over after a while: what comes then is the beginning's own.
        stage.Run(1.2f);
        var midway = Side(stage);
        var sudden = 0f;
        while (stage.Play.Clock < 1.0)
        {
            stage.Frame();
            sudden = MathF.Max(sudden, stage.Sudden);
        }

        plain.Run((float)stage.Play.Clock);
        while (plain.Play.Clock < stage.Play.Clock - 1e-4)
            plain.Frame((float)(stage.Play.Clock - plain.Play.Clock));
        plain.Play.Go(stage.Play.Clock, 0f);
        plain.Frame(1e-5f);
        stage.Frame(1e-5f);
        var apart = stage.Fake.Partials[0].Bones.Max(b => Vector3.Distance(stage.Fake.Now(b.Name, 0).Pos, plain.Fake.Now(b.Name, 0).Pos));
        t.Check(FormattableString.Invariant($"a beginning: it is seen ({midway:F2} m to the side), goes over into the movement without a jerk ({sudden * 1000f:F1} mm), and from then on all is as without it ({apart * 1000f:F1} mm)"),
            midway < -0.04f && sudden < 0.004f && apart < 0.002f && !stage.Play.Leads && ReferenceEquals(stage.Play.MotionOf(0), led));

        // Two, whose beginnings are not equally long, and then one who has none.
        foreach (var (first, second, name) in new[] { (With(From(0.3f, 1f)), With(From(0.3f, 1.6f)), "of unequal length"), (With(From(0.3f, 1f)), With(null), "of one of the two only") })
        {
            var play = new AnimPlay();
            play.Start([first, second]);
            var longest = MathF.Max(first.Lead!.Motion.Duration, second.Lead?.Motion.Duration ?? 0f);
            var begins = play.Clock;
            var (at, frames) = (double.NaN, 0);
            while (frames++ < 400 && !(ReferenceEquals(play.MotionOf(0), first) && ReferenceEquals(play.MotionOf(1), second)))
                play.Step(1f / 60f, 1f);
            at = play.Clock;
            t.Check($"beginnings {name}: both are in the movement in the same frame, at its beginning ({begins:F2} s before it, {at:F3} s into it)", Math.Abs(begins + longest) < 1e-3 && at is >= 0.0 and < 0.02);
        }

        // Cut short, changed or joined halfway.
        using var cut = new Stage(body);
        cut.Play.Start([led]);
        cut.Run(0.5f);
        cut.Play.Stop();
        cut.Run(2f);
        var home = !cut.Laid;
        cut.Play.Start([led]);
        cut.Run(0.5f);
        cut.Play.Swap([With(From(0.3f, 1f))]);
        var goesOn = cut.Play.Leads;
        cut.Run(2f);
        t.Check("a beginning: stopped in the middle of it all is as the game has it, and with the parts given out anew it goes on where it is", home && goesOn && !cut.Play.Leads && cut.Laid);

        t.Check("a beginning: it is known by its name, for the emote it leads to, and a loop is none", EmoteNames.TryReadStart("chara/human/c0801/animation/a0001/bt_common/emote/pose01_start.pap", out var race, out var emote) && race == 801
            && emote != default && !EmoteNames.TryReadStart("chara/human/c0801/animation/a0001/bt_common/emote/pose01_loop.pap", out _, out _));

        var late = new AnimPlay();
        late.Start([led], 0.5);
        t.Check("a beginning: whoever comes in while it already plays has none", late.Clock == 0.5 && !late.Leads && ReferenceEquals(late.MotionOf(0), led));
    }
}
