using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Pairing;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> A pair's animation that begins by the user's yes for good, on this screen alone: what makes it a question instead, what counts as Stop, and its toast.
/// Between two plugins: Shots.AnimTwice.Starts.cs. </summary>
internal static partial class Shots
{
    private static void PairStarts(string root)
    {
        StartsUnless(root);
        StartsWhileOnePlays(root);
        StartsSetCloser(Path.Combine(root, "closer"));
        StartsByHand(root);
        StartsNothingAdult(root);
        foreach (var scale in new[] { 1f, 1.5f })
            StartsToasts(scale);
        StartsPictures();
    }

    /// <summary> Somebody in a round with this one, or in none. </summary>
    private static void InRound(PairScene scene, object? partner, bool on)
    {
        var state = scene.On.Game.Plugin.Intimate.State.Watch;
        state.GetType().GetProperty("Partner")!.SetValue(state, partner);
        state.GetType().GetProperty("Active")!.SetValue(state, on);
    }

    /// <summary> What the user does when it comes, or meanwhile, has them asked. </summary>
    private static void StartsUnless(string root)
    {
        void Solo(PairScene scene, string name)
        {
            scene.Service.Pick(scene.Service.People.First(p => p.Name == "Lina Faye"));
            scene.On.Click(name);
        }

        (string What, Action<PairScene> Does, bool Asks)[] cases =
        [
            ("nothing else", _ => { }, false),
            ("group pose", s => s.On.Game.GPosing = true, true),
            ("hidden windows", s => s.On.Game.UiHidden = true, true),
            ("a round with somebody", s => InRound(s, s.On.Lina.Member.Runtime, true), true),
            ("a round with her, with nothing playing", s => InRound(s, s.Mira.Member.Runtime, true), false),
            ("a round alone", s => InRound(s, null, true), true),
            ("one with a companion", s => Solo(s, AnimHug), true),
            ("adult content off", s => s.On.Game.Config.AdultContent = false, true),
        ];
        var said = new List<string>();
        var right = true;
        foreach (var (what, does, asks) in cases)
        {
            using var scene = new PairScene(root, told: true);
            scene.Pairs.ForGood = true;
            does(scene);
            scene.Run(0.2f);
            var up = scene.Asked(PairParcel("Soft Hug"));
            right &= up && scene.Toast is { } toast && (asks ? toast.Title == "Play together" && toast.Left == null && scene.Service.Asks != null : toast.SaysStarts("Mira starts Soft Hug") && scene.Service.Asks == null);
            said.Add($"{what}: \"{scene.Toast?.Title}\"");
        }

        AnimCheck($"with a yes for good one begins by itself, but is asked while the user is at something else ({string.Join(", ", said)})", right);

        // The same while it is about to begin, and what is in the way of anything, as a fight or a few steps too many.
        said.Clear();
        right = true;
        foreach (var (what, does, asks) in cases.Append(("a fight", s => s.On.Game.Conditions.Add(ConditionFlag.InCombat), true)).Append(("too far away", s => s.MiraAt += new Vector3(8f, 0f, 0f), true))
                     .Append(("a hop", s => s.On.Game.Conditions.Add(ConditionFlag.Jumping), false)).Append(("its toast pushed out by others", s => s.Toast!.Leaving = true, true)))
        {
            using var scene = new PairScene(root, told: true);
            scene.Pairs.ForGood = true;
            var up = scene.Asked(PairParcel("Soft Hug")) && scene.Toast.SaysStarts("Mira starts Soft Hug");
            scene.Pairs.StartsIn = 1.5f;
            scene.Run(0.1f);
            var half = scene.Toast?.Left;
            does(scene);
            scene.Run(0.3f);
            var one = scene.Toasts.All.Count(t => t is { Leaving: false, Kind: ToastKind.Request }) == 1;
            right &= up && half is > 0.49f and < 0.51f && one && scene.Home | what == "one with a companion" && (asks ? scene.Toast is { Title: "Play together", Left: null } toast && scene.Pairs.Did.Contains("ask first") && toast.Duration == AnimSession.AskedFor
                : scene.Toast.SaysStarts("Mira starts Soft Hug") && !scene.Pairs.Did.Contains("ask first"));
            said.Add($"{what}: \"{scene.Toast?.Title}\"");
        }

        AnimCheck($"nor does it begin when that comes in the three seconds: then it is a question, with all its time ({string.Join(", ", said)})", right);

        using (var scene = new PairScene(root, told: true))
        {
            scene.Pairs.ForGood = true;
            scene.Asked(PairParcel("Standing Vaginal", adult: true));
            var title = scene.Toast?.Title;
            scene.Pairs.Starts();
            var began = scene.Begins();
            AnimCheck($"once they are over it plays, and the toast is gone (\"{title}\", \"{scene.Service.Words}\")", title == "Mira starts Standing Vaginal (18+)" && began && scene.Toast == null && scene.Service.Words == "Standing Vaginal with Mira Sol");
        }

        using (var scene = new PairScene(root, told: true))
        {
            scene.Pairs.ForGood = true;
            scene.Asked(PairParcel("Soft Hug"));
            scene.Press("Stop");
            scene.Run(0.5f);
            AnimCheck($"Stop on it is a no, and the toast is gone ({scene.Pairs.Did[^1]})", scene.Pairs.Did[^1] == "answer no" && scene.Toast == null && scene.Home);
        }
    }

    /// <summary> One of hers plays, and she clicks the next: the round that came with it is no reason to ask, anything else is. </summary>
    private static void StartsWhileOnePlays(string root)
    {
        (string What, Action<PairScene> Does, bool Asks)[] cases =
        [
            ("nothing else", _ => { }, false),
            ("a round with her", s => InRound(s, s.Mira.Member.Runtime, true), false),
            ("a round with somebody else", s => InRound(s, s.On.Lina.Member.Runtime, true), true),
            ("a round alone", s => InRound(s, null, true), true),
            ("group pose", s => s.On.Game.GPosing = true, true),
            ("hidden windows", s => s.On.Game.UiHidden = true, true),
        ];
        foreach (var meanwhile in new[] { false, true })
        {
            var said = new List<string>();
            var right = true;
            foreach (var (what, does, asks) in cases)
            {
                using var scene = new PairScene(root, told: true);
                scene.Pairs.ForGood = true;
                var on = scene.Asked(PairParcel("Soft Hug"));
                scene.Pairs.Starts();
                on &= scene.Begins() && scene.On.Until(() => scene.Toast == null, 60) >= 0;
                if (!meanwhile)
                    does(scene);
                scene.Run(0.2f);
                on &= scene.Asked(PairParcel("Garden Hug"));
                if (meanwhile)
                    does(scene);
                scene.Run(0.3f);
                right &= on && scene.Playing && (asks ? scene.Toast is { Title: "Play together", Left: null } : scene.Toast.SaysStarts("Mira starts Garden Hug"));
                said.Add($"{what}: \"{scene.Toast?.Title}\"");
            }

            AnimCheck($"the next one while hers plays is seen before it begins as well, and asked {(meanwhile ? "with anything that comes in the three seconds" : "while the user is at something else")}, but not for the round the two have in it ({string.Join(", ", said)})", right);
        }
    }

    /// <summary> Two who stand a good step from each other, as she sends it: everyday, until somebody sets them closer. </summary>
    private static AnimParcel StepParcel()
    {
        var body = AnimsClipFiles.Person(0, 101);
        BoneMotion Made(float at, float turn, float sway)
        {
            var file = ClipFile.Read(AnimPap(new Vector3(0f, 0f, at), turn, 1.5f, sway, body));
            var clip = file.Of(file.Pap.Entries[0]);
            return BoneMotion.Make(clip, ClipTracks.Open(clip, body)!, body, hanging: false)!;
        }

        return AnimParcel.Make("Slow Hug", false, string.Empty, true, null, 0, Made(-0.55f, 0f, 0.03f), Made(0.55f, 180f, 0f))!;
    }

    /// <summary> She starts an everyday one and then sets the two so close that it shows what is for adults. </summary>
    private static void StartsSetCloser(string root)
    {
        MadeUpMod(Path.Combine(root, "mods"), AnimStep, "Gsit 1 2", ("j_pose01", AnimPap(new Vector3(0f, 0f, -0.55f), 0f, 1.5f, 0.03f)), ("j_pose02", AnimPap(new Vector3(0f, 0f, 0.55f), 180f, 1.5f, 0f)));
        var (close, fine) = (new LineUpOffset(-0.75f, 0f, 0f, 0f), new LineUpOffset(0f, 0.3f, 0f, 40f));

        // How it is here in the end, and what her screen is told. "early": she did so before it began here.
        string Set(LineUpOffset to, Action<PairScene> rules, bool early = false, bool own = false)
        {
            using var scene = new PairScene(root, told: !own);
            rules(scene);
            var on = own ? scene.Ask(AnimStep) : scene.Asked(StepParcel());
            if (own)
                scene.Pairs.SaysYes();
            else
                scene.Press("Accept");
            if (early)
                scene.Pairs.Moves(to);
            on &= scene.Begins();
            var ever = false;
            scene.Each = () => ever |= scene.Layer.Apart.Kept.Near(to);
            if (!early)
                scene.Pairs.Moves(to);
            scene.On.Until(() => ever || scene.Pairs.Did[^1] == "apart", 400);
            for (var k = 0; k < 20 && !ever; k++)
                scene.On.Until(static () => false, 5);
            return !on || !scene.Playing ? "never on" : ever && scene.Pairs.Apart.Near(to) ? "taken" : !ever && scene.Pairs.Apart.Near(default) ? "back" : "neither";
        }

        void NotGrown(PairScene scene) => scene.Pairs.NotGrown = true;
        void Everyday(PairScene scene) => scene.Pairs.EverydayOnly = true;
        var usual = Set(close, _ => { });
        var (not, everyday) = (Set(close, NotGrown), Set(close, Everyday));
        AnimCheck($"set closer by her until it shows what is for adults: with nothing 18+ picked it goes back ({not}), and so does one that began by a yes to everyday ones ({everyday}); otherwise it is as she has it ({usual})", (usual, not, everyday) == ("taken", "back", "back"));
        var (notEarly, everydayEarly) = (Set(close, NotGrown, early: true), Set(close, Everyday, early: true));
        AnimCheck($"set closer by her before it begins here: the same ({notEarly}, {everydayEarly})", (notEarly, everydayEarly) == ("back", "back"));
        var (tile, stays) = (Set(close, NotGrown, own: true), (Set(fine, NotGrown), Set(fine, Everyday)));
        AnimCheck($"set closer by her in one the user clicked: the same ({tile}); and what stays what it was she may {stays}", tile == "back" && stays == ("taken", "taken"));
    }

    /// <summary> Which ends of one that plays are the user's own Stop: that alone has the pair ask again. </summary>
    private static void StartsByHand(string root)
    {
        var said = new List<string>();
        var right = true;
        foreach (var (what, does, byHand) in new (string, Action<PairScene>, bool)[]
        {
            ("Stop", s => s.Service.Stop(), true), ("the cross on the round", s => s.Service.StopAll("the round was ended"), true), ("a step", s => s.On.At += new Vector3(0.6f, 0f, 0f), false),
            ("a fight", s => s.On.Game.Conditions.Add(ConditionFlag.InCombat), false), ("somebody else picked", s => s.Service.Pick(s.Service.People.First(p => p.Name == "Lina Faye")), false),
        })
        {
            using var scene = new PairScene(root, told: true);
            var on = scene.Asked(PairParcel("Soft Hug"));
            scene.Press("Accept");
            on &= scene.Begins();
            scene.Run(0.5f);
            does(scene);
            scene.Run(0.5f);
            right &= on && scene.Pairs.Did[^1] == "stop" && scene.Pairs.ByHand == byHand;
            said.Add($"{what}: {scene.Pairs.ByHand}");
        }

        AnimCheck($"pairing is told which end was the user's own press ({string.Join(", ", said)})", right);
    }

    /// <summary> With nothing for adults picked for her: her question, the user's tile, and what is on its way or plays by then. </summary>
    private static void StartsNothingAdult(string root)
    {
        using (var scene = new PairScene(root, told: true))
        {
            scene.Pairs.NotGrown = true;
            scene.Pairs.Asks(MiraIs, PairParcel("Standing Vaginal", adult: true));
            scene.On.Until(() => scene.Pairs.Did.Count > 0, 300);
            scene.Run(0.5f);
            AnimCheck($"nothing 18+: hers is judged as one that cannot be played, and nobody is asked ({scene.Pairs.Did[0]})", scene.Pairs.Did[0] == "judge no adult" && scene.Toast == null);
        }

        using (var scene = new PairScene(root))
        {
            scene.Pairs.NotGrown = true;
            scene.Service.Pick(scene.Person);
            var (not, may) = (scene.Service.WhyNot(scene.Tile(AnimJoined)), scene.Service.WhyNot(scene.Tile(AnimHug)));
            scene.Service.Play(scene.Tile(AnimJoined));
            scene.Run(1f);
            var none = scene.Pairs.Sent.Count == 0 && scene.Service.State == AnimState.Nothing;
            scene.Service.Pick(scene.Service.People.First(p => p.Name == "Lina Faye"));
            AnimCheck($"nothing 18+: the tile says so (\"{not}\"), an everyday one is as it was, and so is it with a companion", not == "Nothing 18+ with Mira." && may.Length == 0 && none && scene.Service.WhyNot(scene.Tile(AnimJoined)).Length == 0);
        }

        using (var scene = new PairScene(root))
        {
            var asked = scene.Ask(AnimJoined);
            scene.Pairs.NotGrown = true;
            scene.Run(0.2f);
            AnimCheck($"nothing 18+, picked while she is asked: the question is taken back, and the tile says why (\"{scene.Service.Words}\")", asked && scene.Pairs.Did[^1] == "take back" && scene.Service is { State: AnimState.Nothing, Words: "Nothing 18+ with Mira." });
        }
    }

    /// <summary> The tick, by the mouse: it flips, moves nothing, and is said with the answer; and the toast that runs down. </summary>
    private static void StartsToasts(float scale)
    {
        var size = scale > 1f ? "150 %" : "100 %";
        foreach (var (title, not) in new[] { ("Bench Hug", string.Empty), ("A very long name for one slow cuddle on the bench by the sea", "Too far away. Stand closer.") })
        {
            var toasts = new ToastWindow();
            var said = new List<bool?>();
            var tick = PairPrompts.Always("Seraphina Featherstonehaugh", true);
            var toast = toasts.Show(PairPrompts.ToPlay("asks", "Seraphina Featherstonehaugh", title, true, said.Add, not, tick));
            var plain = toasts.Show(PairPrompts.ToPlay("plain", "Seraphina Featherstonehaugh", title, true, _ => { }, not));
            var view = new ToastScreen(toasts, scale);
            view.Frames(12);
            var (box, at, yes, no) = (view.Where("asks")!.Value, view.Where("asks", tick.Label)!.Value, view.Where("asks", "Accept")!.Value, view.Where("asks", "Decline")!.Value);
            var (other, its) = (view.Where("plain")!.Value, view.Where("plain", "Accept")!.Value);
            var off = !tick.On;
            view.Click("asks", tick.Label);
            view.Frames(2);
            var on = tick.On && said.Count == 0 && !toast.Leaving;
            var still = view.Where("asks") == box && view.Where("asks", tick.Label) == at && view.Where("asks", "Accept") == yes && view.Where("asks", "Decline") == no && view.Where("plain") == other;
            view.Click("asks", tick.Label);
            var back = !tick.On;
            view.Click("asks", tick.Label);
            view.Click("asks", "Accept");
            var high = (box.Max.Y - box.Min.Y) - (other.Max.Y - other.Min.Y);
            AnimCheck(FormattableString.Invariant($"the tick, {size}, \"{title}\": off as it comes, a click flips it and moves nothing, and Accept is still Accept; {(at.Min.Y - box.Min.Y) / scale:F0} px down, {(yes.Min.Y - at.Max.Y) / scale:F0} above the buttons, and the toast {high / scale:F0} px higher for it"),
                off && on && still && back && tick.On && said.SequenceEqual([true]) && at.Max.Y < yes.Min.Y - 5f * scale && at.Min.X >= box.Min.X && at.Max.X <= box.Max.X && yes.Max.Y < box.Max.Y - 8f * scale
                && MathF.Abs((box.Max.Y - yes.Max.Y) - (other.Max.Y - its.Max.Y)) < 0.6f && high > 15f * scale);
        }

        var starts = new ToastWindow();
        var did = new List<string>();
        var printed = new List<string>();
        var chat = new Configuration();
        chat.Prepare();
        chat.NoteOf(ToastKind.Request).Where = NoteWhere.Both;
        var shown = new ToastWindow { Settings = chat, Print = printed.Add };
        shown.Show(PairPrompts.Starts("starts", MiraNamed, "Slow Dance", false, () => { }, () => { }));
        var runs = starts.Show(PairPrompts.Starts("starts", MiraNamed, "Slow Dance", false, () => did.Add("stop"), () => did.Add("ask")));
        var screen = new ToastScreen(starts, scale);
        screen.Frames(12);
        var (first, stop, ask) = (screen.Where("starts"), screen.Where("starts", "Stop"), screen.Where("starts", "Ask me again"));
        runs.Left = 0.1f;
        screen.Frames(2);
        var same = screen.Where("starts") == first && screen.Where("starts", "Stop") == stop;
        screen.Click("starts", "Ask me again");
        AnimCheck($"the toast of one that begins, {size}: the bar runs down and moves nothing, each button does its own ({string.Join(", ", did)}), and in chat it is one line (\"{printed.FirstOrDefault()}\")",
            first != null && stop != null && ask != null && same && did.SequenceEqual(["ask"]) && printed.SequenceEqual(["[Entwine] Mira starts Slow Dance"]));
    }

    private static void StartsPictures()
    {
        output = Path.Combine(AppContext.BaseDirectory, "shots");
        Directory.CreateDirectory(output);
        foreach (var (name, look, scale) in new[] { ("animpair-starts", Palette.Entwine, 1f), ("animpair-starts-150", Palette.Entwine, 1.5f) })
        {
            ToastSheet(name, look, scale, toasts =>
            {
                Settled(toasts.Show(PairPrompts.ToPlay("a", MiraNamed, "Slow Dance", false, _ => { }, always: PairPrompts.Always(MiraNamed, false))), 0.2f);
                var tick = PairPrompts.Always(MiraNamed, true);
                tick.On = true;
                Settled(toasts.Show(PairPrompts.ToPlay("b", "Seraphina Featherstonehaugh", "A very long name for one slow cuddle on the bench by the sea", true, _ => { }, "Too far away. Stand closer.", tick)), 0.4f);
                var starts = toasts.Show(PairPrompts.Starts("c", "Lina Faye", "Slow Dance", false, () => { }, () => { }));
                starts.Left = 0.65f;
                Settled(starts, 0f);
                starts = toasts.Show(PairPrompts.Starts("d", "Seraphina Featherstonehaugh", "A very long name for one slow cuddle on the bench by the sea", true, () => { }, () => { }));
                starts.Left = 0.3f;
                Settled(starts, 0f);
            });
        }
    }
}
