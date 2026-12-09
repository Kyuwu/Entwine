using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Pairing;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

// Intimate mode between two whole plugins: Aria's and Mira's, each with its own engine, its own settings and its own
// picture of the two bodies, paired through the mailbox in memory. Each plugin's own engine sees the plug in and
// begins the mode by itself; what the menu's buttons do on one screen crosses the mailbox as one record in the
// partner's live box (PairLive, PairService.IntimateTick) and shows on the other. The offline tests cover the rules
// underneath on a made-up clock; this covers the part that needs the plugin put together, and takes the pictures of
// the two menus side by side.
internal static partial class PairingChecks
{
    private sealed class IconFontPop : IDisposable
    {
        public static readonly IconFontPop Instance = new();

        public void Dispose() => ImGui.PopFont();
    }

    /// <summary> Stands in for whoever sets the speed of the game's animations, so the menus show their usual line: it counts what it is told. </summary>
    private sealed class CountedPace : IPaceWriter
    {
        public int Written, GaveBack;

        public bool Works => true;

        public void Write(in PaceTarget own, in PaceTarget partner, float speed, float dt) => Written++;

        public void GiveBack() => GaveBack++;

        public void Forget()
        {
        }
    }

    /// <summary> Two plugins that see the same two bodies, Aria's with a plug and Mira's with sockets: each its own, and the other's across the mailbox. </summary>
    private sealed class Lovers : IDisposable
    {
        private static readonly Vector3 Apart = new(0f, 0f, 1.5f);

        // Aria's plugin and her picture of the two bodies: made anew when her plugin starts anew (see RestartAria).
        public FakeGame Aria { get; private set; } = new();
        public Body AriaHers { get; private set; }
        public Body AriaMira { get; private set; }

        // Mira's plugin and her picture of the two bodies: made anew when her plugin starts anew (see RestartMira).
        public FakeGame Mira { get; private set; }
        public Body MiraHers { get; private set; }
        public Body MiraAria { get; private set; }

        /// <summary> What either plugin's log heard of intimate mode. </summary>
        public readonly List<string> Log = new();

        /// <summary> Runs for each plugin just before its frame: made-up animation clocks step here. </summary>
        public Action<FakeGame>? BeforeFrame;

        private readonly List<FakeCharacter> bodies = new();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private long frames;

        public Lovers()
        {
            Aria.LogIn("Aria Vale");
            Mira = new FakeGame { Mailbox = Aria.Mailbox };
            Mira.LogIn("Mira Sol");

            // A mailbox as the real one is: it carries live boxes, says how old each is, and holds a question until there is news.
            Aria.Mailbox.Live = true;
            Aria.Mailbox.Holds = true;
            Aria.Mailbox.Clock = () => Environment.TickCount64;
            foreach (var game in new[] { Aria, Mira })
            {
                game.Config.DebugSetups = false;
                game.Config.Enabled = true;
                game.Config.PairingEnabled = true;
                game.Config.HandsEnabled = true;
                game.Config.ActsEnabled = true;
            }

            FakeCharacter Made(bool plug)
            {
                var made = plug ? FakeCharacter.WithPlug(Vector3.Zero, 0f) : FakeCharacter.WithSockets(Apart, 180f);
                bodies.Add(made);
                return made;
            }

            AriaHers = Aria.Add("Aria Vale", Made(true), SetupSource.Mine);
            AriaMira = Aria.Add("Mira Sol", Made(false), SetupSource.None);
            MiraHers = Mira.Add("Mira Sol", Made(false), SetupSource.Mine);
            MiraAria = Mira.Add("Aria Vale", Made(true), SetupSource.None);
            Aria.Seat(AriaHers, 0, 1);
            Aria.Seat(AriaMira, MiraAt, 1000 + MiraAt);
            Mira.Seat(MiraHers, 0, 1);
            Mira.Seat(MiraAria, AriaAt, 1000 + AriaAt);
            Aria.Target = Aria.Player("Mira Sol", MiraAt);
            Mira.Target = Mira.Player("Aria Vale", AriaAt);

            // Each plays a looping animation and its speed can be set, so the menus say who did what last.
            AriaHers.Member.Looping = MiraHers.Member.Looping = true;
            Aria.Plugin.Intimate.Pace = new CountedPace();
            Mira.Plugin.Intimate.Pace = new CountedPace();
            FileLog.Heard += Hear;
        }

        private void Hear(string line)
        {
            if (line.Contains("intimate mode", StringComparison.Ordinal))
            {
                lock (Log)
                    Log.Add(line);
            }
        }

        public int Said(string text)
        {
            lock (Log)
                return Log.Count(line => line.Contains(text, StringComparison.Ordinal));
        }

        /// <summary> Mira steps up to Aria on both screens, so the plug is well in; or away again. </summary>
        public void Together()
        {
            AriaMira.Character.Place(new Vector3(0f, 0.05f, 0.12f), 180f, 1f);
            MiraHers.Character.Place(new Vector3(0f, 0.05f, 0.12f), 180f, 1f);
        }

        /// <summary> Both plugins live on, sixty frames a second by the clock on the wall, until something is true or the time is up. </summary>
        public bool Until(Func<bool> done, int milliseconds)
        {
            var end = clock.ElapsedMilliseconds + milliseconds;
            while (clock.ElapsedMilliseconds < end)
            {
                var due = clock.ElapsedMilliseconds * 60 / 1000;
                if (frames >= due)
                {
                    Thread.Sleep(2);
                    continue;
                }

                frames = Math.Max(frames + 1, due - 3);
                foreach (var game in new[] { Aria, Mira })
                {
                    if (frames % 12 == 0)
                    {
                        game.PairingTick();
                        game.AssignFromLinks();
                    }
                    else
                    {
                        game.Pairing.Tick();
                    }

                    // The render hook's work, the main thread's part of Sync, then what Plugin.Draw does before the windows.
                    BeforeFrame?.Invoke(game);
                    game.Frame();
                    game.Plugin.Tools.Tick();
                    game.Plugin.Intimate.Draw();
                }

                Theme.Tick(true, 1f / 60f);
                if (done())
                    return true;
            }

            return done();
        }

        public void Live(int milliseconds) => Until(() => false, milliseconds);

        /// <summary>
        /// Mira's plugin starts anew, as after a reload or a game restart: the old one stops as the plugin's Dispose
        /// stops pairing (no goodbye), and a new one starts with her saved settings (pairs, device, switches) and the
        /// same two bodies on her screen, knowing nothing else.
        /// </summary>
        public void RestartMira()
        {
            Mira.Pairing.Dispose();
            var fresh = new FakeGame { Mailbox = Aria.Mailbox };
            fresh.LogIn("Mira Sol");
            foreach (var setting in typeof(Configuration).GetProperties())
            {
                if (setting.CanRead && setting.CanWrite && setting.GetIndexParameters().Length == 0)
                    setting.SetValue(fresh.Config, setting.GetValue(Mira.Config));
            }

            MiraHers = fresh.Add("Mira Sol", MiraHers.Character, SetupSource.Mine);
            MiraAria = fresh.Add("Aria Vale", MiraAria.Character, SetupSource.None);
            fresh.Seat(MiraHers, 0, 1);
            fresh.Seat(MiraAria, AriaAt, 1000 + AriaAt);
            fresh.Player("Aria Vale", AriaAt);
            MiraHers.Member.Looping = true;
            fresh.Plugin.Intimate.Pace = new CountedPace();
            Mira = fresh;
        }

        /// <summary> Aria's plugin starts anew, as <see cref="RestartMira"/> does for Mira's. </summary>
        public void RestartAria()
        {
            Aria.Pairing.Dispose();
            var fresh = new FakeGame { Mailbox = Aria.Mailbox };
            fresh.LogIn("Aria Vale");
            foreach (var setting in typeof(Configuration).GetProperties())
            {
                if (setting.CanRead && setting.CanWrite && setting.GetIndexParameters().Length == 0)
                    setting.SetValue(fresh.Config, setting.GetValue(Aria.Config));
            }

            AriaHers = fresh.Add("Aria Vale", AriaHers.Character, SetupSource.Mine);
            AriaMira = fresh.Add("Mira Sol", AriaMira.Character, SetupSource.None);
            fresh.Seat(AriaHers, 0, 1);
            fresh.Seat(AriaMira, MiraAt, 1000 + MiraAt);
            fresh.Target = fresh.Player("Mira Sol", MiraAt);
            AriaHers.Member.Looping = true;
            fresh.Plugin.Intimate.Pace = new CountedPace();
            Aria = fresh;
        }

        public void Dispose()
        {
            FileLog.Heard -= Hear;
            Aria.Pairing.Dispose();
            Mira.Pairing.Dispose();
            foreach (var body in bodies)
                body.Dispose();
        }
    }

    /// <summary>
    /// Only the checks of intimate mode between two whole plugins, with their pictures. Returns how many checks failed.
    /// </summary>
    public static int RunIntimate(string output, string fonts)
    {
        var (passedBefore, failedBefore) = (passed, failed);
        var (pause, round, fetch, settle, away) = (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor);
        PairingSession.Pause = TimeSpan.FromMilliseconds(15);
        PairService.RoundEvery = TimeSpan.FromMilliseconds(20);
        PairSync.FetchEvery = TimeSpan.FromMilliseconds(60);
        PairSync.SettleFor = TimeSpan.FromMilliseconds(20);
        PairSync.AwaySettleFor = TimeSpan.FromMilliseconds(40);
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);
        try
        {
            IntimateScenario(output, fonts);
            IntimateSocketsScenario(output, fonts);
            IntimateSocketsOlderScenario(output, fonts);
        }
        finally
        {
            (PairingSession.Pause, PairService.RoundEvery, PairSync.FetchEvery, PairSync.SettleFor, PairSync.AwaySettleFor) = (pause, round, fetch, settle, away);
            Theme.Snap(Palette.Entwine);
            Theme.Snap(true);
        }

        Console.WriteLine($"intimate mode, whole plugin twice: {passed - passedBefore} passed, {failed - failedBefore} failed");
        return failed - failedBefore;
    }

    private static void IntimateScenario(string output, string fonts)
    {
        using var two = new Lovers();
        var (aria, mira) = (two.Aria, two.Mira);
        var (hers, theirs) = (aria.Plugin.Intimate, mira.Plugin.Intimate);
        var (a, m) = (hers.View, theirs.View);

        // The two menus side by side on one screen, as each plugin's own view has them at this moment: tall enough for
        // the whole menu, the row of sockets and Sync and Line up under it included.
        var screen = new Screen(744, 446, fonts);
        var menus = new[]
        {
            new IntimateWindow(a, () => true) { WindowName = "Entwine intimate###pair-aria" },
            new IntimateWindow(m, () => true) { WindowName = "Entwine intimate###pair-mira" },
        };

        void Picture(string name, string left = "Aria's screen", string right = "Mira's screen")
        {
            var (look, fade) = (Theme.Look, Theme.Fade);
            Theme.PushIconFont = () =>
            {
                ImGui.PushFont(screen.IconFont);
                return IconFontPop.Instance;
            };
            Theme.Snap(Palette.Intimate);

            // Long enough for the pace's steps to have eased to where they are going: a picture shows a settled menu.
            for (var frame = 0; frame < 30; frame++)
            {
                screen.Frame(() =>
                {
                    var list = ImGui.GetBackgroundDrawList();
                    list.AddText(new Vector2(26, 16), 0xFFFFFFFF, left);
                    list.AddText(new Vector2(394, 16), 0xFFFFFFFF, right);
                    for (var i = 0; i < menus.Length; i++)
                    {
                        var window = menus[i];
                        if (!window.DrawConditions())
                            continue;

                        window.PreDraw();
                        ImGui.SetNextWindowPos(new Vector2(24 + i * 368, 44));
                        ImGui.Begin(window.WindowName, window.Flags | ImGuiWindowFlags.NoCollapse);
                        window.Draw();
                        ImGui.End();
                        window.PostDraw();
                    }
                });
            }

            var file = Path.Combine(output, name + ".png");
            screen.Save(file);
            Console.WriteLine(file);
            if (fade >= 1f)
                Theme.Snap(look);
        }

        // The box one of the two writes for the other as it is on the mailbox right now, and what it holds by the
        // kinds of its records; null for no box.
        byte[] secret = [];
        byte[]? Box(FakeGame from) => aria.Mailbox.Peek(MailKind.Live, PairCrypto.LiveAddress(secret, from.Identity));

        List<byte>? Kinds(FakeGame from)
        {
            var address = PairCrypto.LiveAddress(secret, from.Identity);
            if (Box(from) is not { } blob || !PairCrypto.TryOpenLive(secret, from.Identity, address, blob, out var plain))
                return null;

            var kinds = new List<byte>();
            for (var i = 0; i < plain[16]; i++)
                kinds.Add(plain[17 + i * 30 + 4]);
            return kinds;
        }

        // How long it takes until something is so, in milliseconds by the clock on the wall; -1 when it never is.
        long After(Func<bool> so, int most = 2500)
        {
            var watch = Stopwatch.StartNew();
            return two.Until(so, most) ? watch.ElapsedMilliseconds : -1;
        }

        two.Live(300);
        var paired = aria.Pairing.StartPairing() & mira.Pairing.StartPairing();
        Check("intimate, two plugins: the two pair, and each plugin uses the other's setup for the other's body",
            paired && two.Until(() => two.AriaMira.Member.Source == SetupSource.Pair && two.MiraAria.Member.Source == SetupSource.Pair, 8000) && aria.Pairing.LiveCarried && mira.Pairing.LiveCarried);
        two.Live(600);
        secret = (aria.Config.Links ?? []).FirstOrDefault()?.SecretBytes() ?? [];
        Check("intimate, two plugins: apart, nothing is on, no menu, and neither plugin has written a live box",
            secret.Length == 32 && !a.Active && !m.Active && Kinds(aria) == null && Kinds(mira) == null && two.Log.Count == 0);

        // Mira steps up. Each plugin's own engine sees the plug in and begins by itself; then each hears the other's word.
        two.Together();
        var began = After(() => a.Active && m.Active, 6000);
        Check($"intimate, two plugins: together, each plugin's own engine begins the mode ({began} ms after stepping up), each with the other as the partner",
            began >= 0 && a.Partner == "Mira Sol" && m.Partner == "Aria Vale" && hers.State.Gives && !theirs.State.Gives && hers.Window.IsOpen && theirs.Window.IsOpen);
        var inStep = After(() => a.InStep && m.InStep);
        Check($"intimate, two plugins: {inStep} ms later both menus say \"{IntimateWindow.SharedPace}\"", inStep >= 0 && a is { Pace: 3, PaceLabel: "Normal" } && m is { Pace: 3, PaceLabel: "Normal" });
        two.Live(300);
        Check("intimate, two plugins: each writes the one record for the other and nothing else, and the log says who it is shared with and that their screen has it on too",
            Kinds(aria) is [IntimateWire.Kind] && Kinds(mira) is [IntimateWire.Kind]
            && two.Said("pairing: intimate mode is shared with Mira Sol") == 1 && two.Said("pairing: intimate mode is shared with Aria Vale") == 1
            && two.Said("pairing: Mira Sol's screen has intimate mode on too") == 1 && two.Said("pairing: Aria Vale's screen has intimate mode on too") == 1);
        Picture("intimate-pair-1-in-step");

        // Slower on Aria's menu, pressed through the view as the window does.
        a.Slower?.Invoke();
        var slowed = After(() => m is { Pace: 2, LastBy: IntimateBy.Them, LastMove: IntimateMove.Slower });
        Check($"intimate, two plugins: Slower on Aria's menu: hers says she slowed down, and Mira's says Aria did {slowed} ms later",
            slowed is >= 0 and < 1000 && a is { Pace: 2, PaceLabel: "Easy", LastBy: IntimateBy.You, LastMove: IntimateMove.Slower } && m.PaceLabel == "Easy" && two.Said("pairing: Aria Vale changed intimate mode") == 1);
        Picture("intimate-pair-2-slower");

        // Faster on Mira's.
        m.Faster?.Invoke();
        var faster = After(() => a is { Pace: 3, LastBy: IntimateBy.Them, LastMove: IntimateMove.Faster });
        Check($"intimate, two plugins: Faster on Mira's menu: Aria's says Mira sped up {faster} ms later", faster is >= 0 and < 1000 && m is { Pace: 3, LastBy: IntimateBy.You, LastMove: IntimateMove.Faster });
        Picture("intimate-pair-3-faster");

        // Climax on Aria's: the same countdown on both.
        a.Climax?.Invoke();
        two.Live(2200);
        var countdown = MathF.Abs(a.StageTime - m.StageTime);
        Check($"intimate, two plugins: Climax on Aria's menu: both build up, and the two countdowns are {countdown * 1000f:F0} ms apart",
            a is { Stage: IntimateStage.BuildUp, LastBy: IntimateBy.You, LastMove: IntimateMove.Climax } && m is { Stage: IntimateStage.BuildUp, LastBy: IntimateBy.Them, LastMove: IntimateMove.Climax }
            && countdown < 0.15f && a.StageTime is > 2f and < 3.6f && a.MaySlower && m.MaySlower && !a.MayFaster && !m.MayClimax);
        Picture("intimate-pair-4-build-up");

        // Slower on Mira's during the build-up: held back on both, one step slower, and Climax ready again at once.
        m.Slower?.Invoke();
        var held = After(() => a is { Stage: IntimateStage.Going, LastBy: IntimateBy.Them, LastMove: IntimateMove.HeldBack });
        Check($"intimate, two plugins: Slower on Mira's menu in the build-up: Aria's says Mira held back {held} ms later; both go on one step slower, with Climax ready",
            held is >= 0 and < 1000 && a is { Pace: 2, MayClimax: true } && m is { Stage: IntimateStage.Going, Pace: 2, LastBy: IntimateBy.You, LastMove: IntimateMove.HeldBack, MayClimax: true });
        Picture("intimate-pair-5-held-back");

        // Climax on Mira's, all the way: on each screen both bodies are handed it, each in its part.
        m.Climax?.Invoke();
        var climax = two.Until(() => a.Stage == IntimateStage.Climax && m.Stage == IntimateStage.Climax, 9000);
        two.Live(700);
        var together = MathF.Abs(a.StageTime - m.StageTime);
        var (ariaOwn, ariaPartner, miraOwn, miraPartner) = (two.AriaHers.Member.Runtime.Climax, two.AriaMira.Member.Runtime.Climax, two.MiraHers.Member.Runtime.Climax, two.MiraAria.Member.Runtime.Climax);
        Check($"intimate, two plugins: Climax on Mira's menu: both screens are in the climax, {together * 1000f:F0} ms apart, and say \"Together\"",
            climax && together < 0.15f && a is { Stage: IntimateStage.Climax, PaceLabel: "Together" } && m is { Stage: IntimateStage.Climax, PaceLabel: "Together" } && !a.MaySlower && !m.MayAgain);
        Check($"intimate, two plugins: on each screen both bodies are handed the climax, Aria's as the one whose plug is in and Mira's as the one entered (level {ariaOwn.Level:F2} and {miraOwn.Level:F2})",
            ariaOwn is { Level: > 0.9f, Gives: true } && ariaPartner is { Level: > 0.9f, Gives: false } && miraOwn is { Level: > 0.9f, Gives: false } && miraPartner is { Level: > 0.9f, Gives: true });
        Picture("intimate-pair-6-climax");

        // Afterwards, Again on Aria's.
        var ready = two.Until(() => a.MayAgain && m.MayAgain, 14_000);
        Picture("intimate-pair-7-afterwards");
        a.Again?.Invoke();
        var again = After(() => m is { Stage: IntimateStage.Going, LastBy: IntimateBy.Them, LastMove: IntimateMove.Again });
        var rest = MathF.Abs(a.ClimaxIn - m.ClimaxIn);
        Check($"intimate, two plugins: Again on Aria's menu: Mira's says so {again} ms later; both go on, and Climax rests the same while on both ({a.ClimaxIn:F1} s left, {rest * 1000f:F0} ms apart)",
            ready && again is >= 0 and < 1000 && a is { Stage: IntimateStage.Going, Pace: 2, MayClimax: false } && m is { Pace: 2, MayClimax: false } && rest < 0.15f && a.ClimaxIn is > 8f and <= 10f);
        Picture("intimate-pair-8-again");

        // Pets and holds have their own switch. Aria's hand pets Mira, as the engine would tell of it: with the switch
        // on it goes into Mira's box beside the record; with it off the box holds the record alone, and what Mira's
        // hand does is not played on Aria's screen. Intimate mode stays in step all the while.
        void Pet(FakeGame game, int at, int serial)
            => game.Deformer.Acted?.Invoke(new Deformer.LocalAct(serial, true, ActKind.Tap, at, (ulong)(1000 + at), "Left shoulder", Vector2.Zero, 0.25f, Vector2.Zero, Vector3.Zero, true, false, 0));

        var ariaNotes = aria.Notes.Count;
        Pet(mira, AriaAt, 901);
        var beside = two.Until(() => Kinds(mira) is [(byte)ActKind.Tap, IntimateWire.Kind], 1500);
        var played = two.Until(() => Count(aria.Notes, "Mira Sol \"Right hand\"", ariaNotes) > 0, 2500);
        Check($"intimate, two plugins: a pet goes into the partner's box beside the record, and the partner's plugin takes it up as ever (\"{aria.Notes.Skip(ariaNotes).FirstOrDefault(n => n.Contains("Mira Sol \"Right hand\"", StringComparison.Ordinal))}\")",
            beside && played);
        two.Live(2500);
        aria.Config.ActsEnabled = false;
        two.Live(500);
        (ariaNotes, var miraNotes) = (aria.Notes.Count, mira.Notes.Count);
        Pet(aria, MiraAt, 902);
        Pet(mira, AriaAt, 903);
        var miraTold = two.Until(() => Kinds(mira) is [(byte)ActKind.Tap, IntimateWire.Kind], 1500);
        two.Live(1200);
        Check("intimate, two plugins: with pets and holds off on Aria's side, her pet goes nowhere (her box holds the record alone), and Mira's pet is not taken up on her screen",
            miraTold && Kinds(aria) is [IntimateWire.Kind] && Count(aria.Notes, "Mira Sol \"Right hand\"", ariaNotes) == 0 && Count(mira.Notes, "Aria Vale \"Right hand\"", miraNotes) == 0);
        m.Slower?.Invoke();
        var apart = After(() => a is { Pace: 1, LastBy: IntimateBy.Them, LastMove: IntimateMove.Slower });
        Check($"intimate, two plugins: and intimate mode stays in step with pets and holds off: Slower on Mira's menu shows on Aria's {apart} ms later",
            apart is >= 0 and < 1000 && a.InStep && m.InStep);
        aria.Config.ActsEnabled = true;
        two.Live(400);

        // Mira switches intimate mode off, as somebody without it (an older Entwine, or the switch off): her screen
        // shows nothing new, Aria's goes on by itself, and on Aria's screen Mira's body still shows the climax.
        mira.Config.IntimateMode = false;
        var off = After(() => !m.Active, 1000);
        two.Live(200);
        var lastOfMira = Box(mira);
        var alone = After(() => !a.InStep, 6000);
        Check($"intimate, two plugins: Mira switches intimate mode off: her menu is gone at once ({off} ms) and her plugin writes nothing more; {(off + 200 + alone) / 1000f:F1} s later Aria's says \"Only on your screen\" and goes on",
            off is >= 0 and < 500 && alone >= 0 && MathF.Abs(off + 200 + alone - IntimateState.InStepFor * 1000f) < 1200f && a.Active && !theirs.Window.DrawConditions()
            && lastOfMira != null && Box(mira) is { } still && still.AsSpan().SequenceEqual(lastOfMira));
        a.Faster?.Invoke();
        two.Until(() => a.MayClimax, 11_000);
        a.Climax?.Invoke();
        two.Live(4000);
        var shown = two.AriaMira.Member.Runtime.Climax;
        bool miraHanded;
        lock (mira.Deformer.Gate)
            miraHanded = mira.Bodies.Any(body => !body.Member.Runtime.Climax.Equals(default(ClimaxBody))) || theirs.State.Active || theirs.State.Flow.HasClimax;
        Check($"intimate, two plugins: Aria presses Climax alone: on her screen Mira's body still shows it (level {shown.Level:F2}); on Mira's screen nothing at all happens",
            a is { Stage: IntimateStage.BuildUp, InStep: false } && shown.Level > 0.2f && !shown.Gives && !miraHanded && !m.Active);
        Picture("intimate-pair-9-only-on-your-screen", right: "Mira's screen: intimate mode off");

        // Adult content off on Aria's side as well: nothing more is written by anybody.
        aria.Config.AdultContent = false;
        two.Live(1500);
        var puts = aria.Mailbox.LivePuts;
        two.Live(3500);
        Check($"intimate, two plugins: with adult content off on Aria's side too, it ends there at once and nobody writes a live box any more ({aria.Mailbox.LivePuts - puts} writes in 3.5 s)",
            !a.Active && aria.Mailbox.LivePuts == puts);

        if (failed > 0)
        {
            Console.WriteLine("  -- the log on intimate mode:");
            lock (two.Log)
            {
                foreach (var line in two.Log.TakeLast(30))
                    Console.WriteLine($"     {line}");
            }
        }
    }
}
