using System;
using System.Linq;
using System.Numerics;
using Entwine.Anims;
using Entwine.Deform;

namespace Entwine.Tests;

/// <summary> One for the user alone: what is opened for one body, and somebody who only dances along and is let go of while the user dances on. </summary>
internal static partial class AnimsPlayTests
{
    private static void OpensForOne(T t) => AnimsLibraryTests.InFolder((mods, kept) =>
    {
        AnimsLibraryTests.Mod(mods, "hug", "Long Hug [Gsit 1 2]", ("j_pose01", AnimsLibraryTests.Left), ("j_pose02", AnimsLibraryTests.Right));
        using var library = AnimsLibraryTests.Open(mods, kept);
        ClipBody? Known(int model) => model == 101 ? AnimsLibraryTests.Body : null;
        AnimBody Body(int model, bool takes = true) => new(AnimsClipFiles.Person(0, model), 1f, takes);

        // As the finder makes them: one part, that nobody gives or takes.
        var two = library.Tiles.Single();
        var tile = two with { Anim = two.Anim with { Variants = [new AnimVariant("", [two.Anim.Parts[0] with { Side = PartSide.Unknown, SideSure = 0f }])] }, Clips = [two.Clips[0]], Kind = new AnimKind(AnimFolder.Dances, AnimWays.None, true) };
        var own = AnimCast.Open(library, tile, [Body(801)], [0], Known, out var why);
        var figure = own is [var one] ? new Figure(one.Motion, AnimsClipFiles.Person(), one) : null;
        figure?.At(0f, null, true);
        t.Check($"for one: it is opened for one body, which stays where the movement has it ({why})", tile.Solo && own is [{ Everyday: true, Aside: { X: 0f, Y: 0f, Z: 0f } }] && Trunk(figure!, 1f)[0].Z < -0.1f);
        var none = new[] { AnimCast.Open(library, tile, [Body(1101)], [0], Known, out _), AnimCast.Open(library, tile, [Body(804)], [0], Known, out _), AnimCast.Open(library, tile, [Body(801, takes: false)], [0], Known, out _), AnimCast.Open(library, tile, [Body(101), Body(801)], [0, 0], Known, out _) };
        t.Check("for one: nothing for a Lalafell, a child, a body that takes no part, nor for two at once", none.All(n => n == null));
        t.Check("for one: only a file that was looked at is given to anybody", library.FilesFor(tile, [801]).Files is [not null] && library.FilesFor(tile, [1201]).Files is [null] && library.FilesFor(tile with { Files = new System.Collections.Generic.Dictionary<string, ClipFacts?>() }, [801]).Files is [null]);
    });

    /// <summary> Two who do the same, each on their own, by the one clock. </summary>
    private static unsafe void LetsGoOfOne(T t)
    {
        var body = Person();
        var dance = Fit(Sits(body), body);
        foreach (var atOnce in new[] { false, true })
        {
            using var by = new Stage(body);
            using var other = Fake(body);
            var editor = new PoseEditor(0, 2);
            by.Play.Start([dance, Fit(Sits(body), body)]);
            bool Frame()
            {
                by.Frame();
                other.ResetPose();
                editor.Begin(other.Skel);
                var laid = by.Play.Lay(1, editor);
                editor.End();
                return laid;
            }

            var both = true;
            for (var k = 0; k < 60; k++)
                both &= Frame() && by.Laid;
            var together = by.Fake.Partials[0].Bones.Max(b => Vector3.Distance(by.Fake.Now(b.Name, 0).Pos, other.Now(b.Name, 0).Pos));
            by.Play.Leave(1, atOnce);
            var (laid, off) = (0, 0f);
            for (var k = 0; k < 60; k++)
            {
                laid += Frame() ? 1 : 0;
                off = MathF.Max(off, by.Laid ? Off(by, dance, body) : 1f);
            }

            t.Check($"dancing along: both are at the same moment of it ({together * 1000f:F1} mm apart), and with one let go of {(atOnce ? "at once" : "softly")} ({laid} frames on the way) the other goes on as before ({off * 1000f:F1} mm off)",
                both && together < 0.0005f && off < 0.002f && (atOnce ? laid == 0 : laid is > 10 and < 40) && by.Play.Playing && !by.Play.ShowsOn(1));
        }
    }
}
