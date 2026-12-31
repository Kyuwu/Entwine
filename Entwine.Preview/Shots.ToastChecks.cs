using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Entwine.Pairing;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> What the toasts do, clicked with the mouse on a screen: each button reaches its own action and no other. </summary>
internal static partial class Shots
{
    private static void ToastChecks(Action<string, bool> check)
    {
        foreach (var scale in new[] { 1f, 1.5f })
            ToastButtonChecks(scale, check);
        ToastTimeChecks(check);
        NoteChecks(check);
        PromptChecks(check);
    }

    /// <summary> What the user set for notifications: where each kind shows, its sound, the side, the time and a click. </summary>
    private static void NoteChecks(Action<string, bool> check)
    {
        var (rung, printed) = (new List<int>(), new List<string>());
        var config = new Configuration();
        config.Prepare();
        var toasts = new ToastWindow { Settings = config, Ring = rung.Add, Print = printed.Add };
        var view = new ToastScreen(toasts, 1f);
        Toast Ask(string id) => toasts.Show(new Toast { Id = id, Title = "Pair request", Message = "Asks.", Kind = ToastKind.Request, Duration = TimeSpan.FromMinutes(3), Actions = [new ToastAction { Label = "Accept", OnClick = () => { } }] });
        void Say(ToastKind kind) => toasts.Say("Title", "Words.", kind, TimeSpan.FromSeconds(4));

        Say(ToastKind.Info);
        view.Frames(12);
        check("notifications: as they come they pop up, with no sound and nothing in chat", toasts.All.Count == 1 && rung.Count == 0 && printed.Count == 0 && toasts.All[0].Duration == TimeSpan.FromSeconds(4));

        config.NoteOf(ToastKind.Request).Sound = 5;
        config.NoteOf(ToastKind.Info).Sound = 2;
        Say(ToastKind.Info);
        Ask("one");
        check("notifications: no sound before it is on screen, as while Entwine is hidden", rung.Count == 0);
        view.Frames(5);
        check("notifications: two at once are one sound, the question's", rung.SequenceEqual([5]));
        Ask("one");
        view.Frames(5);
        check("notifications: a question put up again does not sound again", rung.Count == 1);

        rung.Clear();
        var before = toasts.All.Count;
        config.NoteOf(ToastKind.Info).Where = NoteWhere.Chat;
        Say(ToastKind.Info);
        check("notifications: Chat is a line in chat with its sound, and no pop-up", toasts.All.Count == before && printed.SequenceEqual(["[Entwine] Title: Words."]) && rung.SequenceEqual([2]));
        config.NoteOf(ToastKind.Info).Where = NoteWhere.Off;
        Say(ToastKind.Info);
        check("notifications: Off is nothing at all", toasts.All.Count == before && printed.Count == 1 && rung.Count == 1);
        config.NoteOf(ToastKind.Request).Where = NoteWhere.Off;
        Ask("two");
        check("notifications: a question pops up whatever is set", toasts.All.Count == before + 1);

        config.NoteOf(ToastKind.Request).Where = NoteWhere.Chat;
        config.NoteOf(ToastKind.Warning).Where = NoteWhere.Chat;
        (config.NoteOf(ToastKind.Success).Sound, config.NotesDown, config.NotesTime) = (99, float.NaN, 100f);
        config.Prepare();
        check("notifications: settings that cannot be are put right, the others stay",
            config.NoteOf(ToastKind.Request).Where == NoteWhere.PopUp && config.NoteOf(ToastKind.Warning).Where == NoteWhere.Chat
            && config.NoteOf(ToastKind.Success).Sound == NoteChoice.Sounds && config.NotesDown == 50f && config.NotesTime == Configuration.NotesTimeMost);

        config.NotesTime = 2f;
        var (longer, asked) = (toasts.Show(new Toast { Title = "T", Kind = ToastKind.Success, Duration = TimeSpan.FromSeconds(4) }), Ask("three"));
        check("notifications: how long they stay is for those without a question", longer.Duration == TimeSpan.FromSeconds(8) && asked.Duration == TimeSpan.FromMinutes(3));

        // The side, and a click on one: with a question it closes nothing, and neither does it while that is off.
        view.Frames(12);
        var right = toasts.Position ?? default;
        config.NotesLeft = true;
        view.Frames(1);
        var left = toasts.Position ?? default;
        check($"notifications: at the left they are at the left, as high as at the right ({left} and {right})", left.X < 10f && right.X > left.X + 20f && left.Y == right.Y);
        view.Click(longer.Id, string.Empty);
        view.Frames(2);
        var stays = !longer.Leaving;
        config.NotesClickCloses = true;
        view.Click(asked.Id, string.Empty);
        view.Click(longer.Id, string.Empty);
        view.Frames(2);
        check($"notifications: a click closes one that asks nothing, only with that switched on, and never a question ({stays}, {longer.Leaving}, {asked.Leaving})", stays && longer.Leaving && !asked.Leaving);
    }

    /// <summary> A screen with toasts on it and a mouse, to click their buttons. </summary>
    private sealed class ToastScreen
    {
        public readonly Screen Screen;
        public readonly ToastWindow Toasts;
        private readonly Vector2 at;

        public ToastScreen(ToastWindow toasts, float scale)
        {
            Toasts = toasts;
            at = new Vector2(20f, 20f) * scale;
            Screen = new Screen((int)(400f * scale), (int)(760f * scale), fonts, scale);
            var screen = Screen;
            Theme.PushIconFont = () =>
            {
                ImGui.PushFont(screen.IconFont);
                return FontPop.Instance;
            };
            Theme.Snap(Palette.Entwine);
            Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
        }

        /// <summary> Where each toast and each of its buttons was drawn in the last frame. </summary>
        public List<(string Toast, string Label, Vector2 Min, Vector2 Max)> Seen { get; private set; } = new();

        public void Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var seen = new List<(string, string, Vector2, Vector2)>();
                ToastWindow.Seen = seen;
                Screen.Frame(() =>
                {
                    Toasts.PreDraw();
                    ImGui.SetNextWindowPos(at);
                    ImGui.Begin(Toasts.WindowName, Toasts.Flags);
                    Toasts.Draw();
                    ImGui.End();
                    Toasts.PostDraw();
                });
                ToastWindow.Seen = null;
                Seen = seen;
            }
        }

        public (Vector2 Min, Vector2 Max)? Where(string toast, string label = "")
        {
            foreach (var (id, text, min, max) in Seen)
            {
                if (id == toast && text == label)
                    return (min, max);
            }

            return null;
        }

        /// <summary> Clicks a button of a toast, as the plugin's own window would get it; false when it is not drawn. </summary>
        public bool Click(string toast, string label)
        {
            if (Where(toast, label) is not { } box)
                return false;

            Screen.Press((box.Min + box.Max) * 0.5f);
            Frames(2);
            Screen.Release();
            Frames(1);
            Screen.MoveMouse(new Vector2(-10_000f, -10_000f));
            return true;
        }
    }

    private static void ToastButtonChecks(float scale, Action<string, bool> check)
    {
        var size = scale > 1f ? "150 %" : "100 %";
        var toasts = new ToastWindow();
        var said = new List<string>();
        Toast Asking(string who) => toasts.Show(new Toast
        {
            Id = $"pair_request_{who}",
            Title = "Pair request",
            Message = $"{who} from Raiden wants to pair with you in Entwine.",
            Kind = ToastKind.Request,
            Duration = TimeSpan.FromMinutes(3),
            Actions = [Act("Accept", Dalamud.Interface.FontAwesomeIcon.Check, true, () => said.Add($"accept {who}")), Act("Decline", Dalamud.Interface.FontAwesomeIcon.Times, false, () => said.Add($"decline {who}"))],
            RanOut = () => said.Add($"ran out {who}"),
        });

        var lina = Asking("Lina Faye");
        var juno = Asking("Juno Westlake");
        var sent = toasts.Show(new Toast { Title = "Pair request sent", Message = "Asked Mira Sol. You're paired once they accept.", Kind = ToastKind.Info, Duration = TimeSpan.FromMinutes(1) });

        var view = new ToastScreen(toasts, scale);
        view.Frames(12);

        var boxes = new[] { lina, juno, sent }.Select(toast => view.Where(toast.Id)).ToArray();
        var drawn = boxes.All(box => box != null);
        var stacked = drawn;
        for (var i = 1; drawn && i < boxes.Length; i++)
            stacked &= boxes[i - 1]!.Value.Max.Y < boxes[i]!.Value.Min.Y && MathF.Abs(boxes[i - 1]!.Value.Min.X - boxes[i]!.Value.Min.X) < 0.5f;
        check($"toasts, {size}: three stack one under the other without touching", stacked);

        var inside = true;
        foreach (var (id, label, min, max) in view.Seen)
        {
            if (label.Length == 0 || view.Where(id) is not { } toast)
                continue;

            inside &= min.X >= toast.Min.X && min.Y >= toast.Min.Y && max.X <= toast.Max.X && max.Y <= toast.Max.Y;
        }

        check($"toasts, {size}: each request has Accept and Decline, inside it", inside
            && view.Where(lina.Id, "Accept") != null && view.Where(lina.Id, "Decline") != null && view.Where(juno.Id, "Accept") != null && view.Where(juno.Id, "Decline") != null
            && view.Where(sent.Id, "Accept") == null);

        var junoTop = boxes[1]?.Min.Y ?? 0f;
        var sentTop = boxes[2]?.Min.Y ?? 0f;
        var clicked = view.Click(juno.Id, "Accept");
        check($"toasts, {size}: Accept on the second request reaches its own action and no other",
            clicked && said.SequenceEqual(["accept Juno Westlake"]) && juno.Leaving && juno.Answered && !lina.Leaving && !sent.Leaving);

        view.Frames(40);
        var after = view.Where(sent.Id);
        check($"toasts, {size}: the answered one is gone and the one under it moves up into its place",
            !toasts.All.Contains(juno) && toasts.All.Count == 2 && after is { } moved && MathF.Abs(moved.Min.Y - junoTop) < 1f && moved.Min.Y < sentTop);

        view.Click(lina.Id, "Decline");
        view.Click(lina.Id, "Decline");
        check($"toasts, {size}: Decline reaches its own action once, also when clicked twice",
            said.SequenceEqual(["accept Juno Westlake", "decline Lina Faye"]) && lina.Leaving);
        check($"toasts, {size}: an answered request does not count as run out", !said.Any(word => word.StartsWith("ran out", StringComparison.Ordinal)));

        if (scale == 1f)
        {
            var file = Path.Combine(output, "toasts-after-answers.png");
            view.Frames(1);
            view.Screen.Save(file);
            Console.WriteLine(file);
        }
    }

    private static void ToastTimeChecks(Action<string, bool> check)
    {
        var toasts = new ToastWindow();
        var ranOut = new List<string>();
        var quick = toasts.Show(new Toast { Title = "Quick", Message = "Gone soon.", Duration = TimeSpan.FromMilliseconds(300), RanOut = () => ranOut.Add("quick") });
        var taken = toasts.Show(new Toast { Title = "Taken away", Message = "By code.", Duration = TimeSpan.FromMilliseconds(300), RanOut = () => ranOut.Add("taken") });
        toasts.Dismiss(taken.Id);
        var view = new ToastScreen(toasts, 1f);
        view.Frames(2);
        var early = ranOut.Count;
        Thread.Sleep(400);
        view.Frames(3);
        check("toasts: one that runs out unanswered says so once, not before its time; one taken away by code does not", early == 0 && ranOut.SequenceEqual(["quick"]) && quick.Leaving);
        view.Frames(30);
        check("toasts: once all are gone the window closes", toasts.All.Count == 0 && !toasts.IsOpen);

        var first = toasts.Show(new Toast { Id = "same", Title = "Pair request", Message = "First." });
        toasts.Show(new Toast { Id = "same", Title = "Auto-pair", Message = "Second." });
        check("toasts: a toast shown again under the same id is updated, not doubled", toasts.All.Count == 1 && first.Title == "Auto-pair" && first.Message == "Second.");

        for (var i = 0; i < 6; i++)
            toasts.Say($"Toast {i}", "Something happened.", ToastKind.Info, TimeSpan.FromMinutes(1));
        view.Frames(1);
        check("toasts: at most five at once, the oldest make room", toasts.All.Count(toast => !toast.Leaving) == 5 && first.Leaving);
    }

    /// <summary> Two players nearby ask at once, through the real pairing and a mailbox in memory. </summary>
    private static void PromptChecks(Action<string, bool> check)
    {
        var lookEvery = PairRequests.LookEvery;
        PairRequests.LookEvery = TimeSpan.Zero;
        var mira = new FakeGame();
        mira.LogIn("Mira Sol");
        mira.Config.PairingEnabled = true;
        mira.Config.AcceptPairRequests = true;
        mira.Config.SetupFor("Mira Sol");
        mira.Player("Aria Vale", 10);
        mira.Player("Nym Tavi", 16);
        var aria = PairCrypto.Identity("Aria Vale", FakeGame.HomeWorld);
        var nym = PairCrypto.Identity("Nym Tavi", FakeGame.HomeWorld);

        var toasts = new ToastWindow();
        typeof(Plugin).GetField("<Toasts>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(mira.Plugin, toasts);
        typeof(Plugin).GetProperty(nameof(Plugin.ContextMenu), BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, Stand.Make<IContextMenu>());
        var prompts = new PairPrompts(mira.Plugin);

        using var stop = new CancellationTokenSource();
        var asking = new List<Task>();
        foreach (var who in new[] { aria, nym })
        {
            var session = new PairingSession(mira.Mailbox, RandomNumberGenerator.GetBytes(32), who, mira.Identity, "Mira Sol", FakeGame.HomeWorldName);
            asking.Add(Task.Run(() => session.RunAsync(stop.Token)));
        }

        void Live(Func<bool> until, int milliseconds = 8000)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
            while (DateTime.UtcNow < deadline && !until())
            {
                mira.PairingTick();
                prompts.Tick();
                Thread.Sleep(15);
            }

            mira.PairingTick();
            prompts.Tick();
        }

        try
        {
            Live(() => mira.Pairing.Requests.Count == 2 && toasts.All.Count == 2);
            var shown = toasts.All.ToList();
            var ariaToast = shown.FirstOrDefault(toast => toast.Message.StartsWith("Aria Vale", StringComparison.Ordinal));
            var nymToast = shown.FirstOrDefault(toast => toast.Message.StartsWith("Nym Tavi", StringComparison.Ordinal));
            check("pair requests: two players ask at once, and each gets a toast with Accept and Decline that runs out on its own",
                ariaToast != null && nymToast != null && shown.TrueForAll(toast => toast.Title == "Pair request" && toast.Kind == ToastKind.Request && toast.RanOut != null
                    && toast.Actions.Count == 2 && toast.Actions[0] is { Label: "Accept", Primary: true } && toast.Actions[1] is { Label: "Decline", Primary: false }));
            if (ariaToast == null || nymToast == null)
                return;

            var view = new ToastScreen(toasts, 1f);
            view.Frames(12);
            var file = Path.Combine(output, "toasts-pair-requests-real.png");
            view.Screen.Save(file);
            Console.WriteLine(file);

            view.Click(ariaToast.Id, "Accept");
            Live(() => mira.Pairing.Session != null, 2000);
            check("pair requests: Accept on one starts pairing with that player, and the other request stays",
                mira.Pairing.Session?.Theirs == aria && ariaToast.Leaving && !nymToast.Leaving && mira.Pairing.Requests.Any(request => request.Identity == nym));

            view.Click(nymToast.Id, "Decline");
            Live(() => !mira.Pairing.Requests.Any(request => request.Identity == nym), 2000);
            check("pair requests: Decline on the other says no to that player only",
                nymToast.Leaving && !mira.Pairing.Requests.Any(request => request.Identity == nym) && mira.Pairing.Session?.Theirs == aria);

            // The one whose name comes first sends the request: Mira does to Nym, and is asked by Aria.
            Toast Auto(string identity, string name)
            {
                var id = (string)typeof(PairPrompts).GetMethod("Show", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(prompts, [new PairRequest(identity, name, FakeGame.HomeWorldName, 0, Auto: true, Via: "Lightless")])!;
                return toasts.All.First(toast => toast.Id == id);
            }

            var (sends, asked) = (Auto(nym, "Nym Tavi"), Auto(aria, "Aria Vale"));
            check("auto-pair: the one who sends the request is asked whether to, with Ask to pair and Keep away",
                sends is { Title: "Ask Nym to pair?", Message: "Nym Tavi (synced through Lightless) has Entwine too. Without an answer they are kept away.", RanOut: not null }
                && sends.Actions.Select(action => action.Label).SequenceEqual(["Ask to pair", "Keep away"]));
            check("auto-pair: the one who gets it is told who wants to pair, with Accept and Keep away",
                asked is { Title: "Pair request", Message: "Aria Vale (synced through Lightless) wants to pair with you in Entwine. Without an answer they are kept away.", RanOut: not null }
                && asked.Actions.Select(action => action.Label).SequenceEqual(["Accept", "Keep away"]));
        }
        finally
        {
            stop.Cancel();
            try
            {
                Task.WaitAll(asking.ToArray(), 3000);
            }
            catch (AggregateException)
            {
            }

            prompts.Dispose();
            mira.Pairing.Dispose();
            PairRequests.LookEvery = lookEvery;
        }
    }
}
