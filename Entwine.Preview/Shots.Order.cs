using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Entwine.Companions;
using Entwine.Deform;
using Entwine.Pairs;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.Preview;

/// <summary> What the windows and the game's update ask about bodies once the deformer has let go of them, in the whole plugin and in the game's own order. Run: preview wiring. </summary>
internal static partial class Shots
{
    private const BindingFlags AnyOf = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

    public static int RunOrder(string fontFolder)
    {
        fonts = fontFolder;
        scenePassed = sceneFailed = 0;
        Theme.Snap(Palette.Entwine);
        Theme.Snap(true);

        OrderReasons();
        OrderOutOfReach();
        OrderMovedByTool();
        OrderAdjustInGPose();
        OrderAnswers();
        WaitsInDuty();
        var (asks, all) = OrderChecks.Asks();
        SceneCheck($"order: of {all} methods that ask for a body's pose none is come to from a window, a command or the game's update ({(asks.Length == 0 ? "none" : string.Join(", ", asks))})", all > 100 && asks.Length == 0);
        Console.WriteLine($"the game's own order, whole plugin: {scenePassed} passed, {sceneFailed} failed");
        return sceneFailed;
    }

    /// <summary> Both only give: why nothing goes in, on the Intimate tab, and why no hand rests on the other, on Touch, from a step away to out of sight. </summary>
    private static void OrderReasons()
    {
        using var scene = new OrderGame();
        var aria = scene.Add("Aria Vale", 0, FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);
        var juno = scene.Add("Juno Reed", 5, FakeCharacter.WithSockets(new Vector3(0f, 0f, 0.9f), 180f), SetupSource.Debug);
        foreach (var body in new[] { aria, juno })
        {
            body.Member.Runtime.Setup.Hugs = body.Member.Runtime.Setup.Holding = false;
            PlayRoles.Choose(body.Member.Runtime.Setup, PlayRole.Give);
        }

        foreach (var hand in aria.Member.Runtime.Setup.Hands ?? [])
            hand.Touch = true;
        var main = new MainWindow(scene.Game.Plugin);
        var parts = typeof(MainWindow).GetField("parts", AnyOf)!.GetValue(main)!;
        string Said(string field) => (string)typeof(PartsEditor).GetField(field, AnyOf)!.GetValue(parts)!;

        (string Tab, string Touch) At(float metres)
        {
            juno.Character.Place(new Vector3(0f, 0f, metres), 180f, 1f);
            scene.Frames(30);
            main.Show(MainWindow.Tab.Intimate);
            RowsOf(main, new Vector2(470, 900));
            var tab = IntimatePanel.StatusSeen;
            main.Show(MainWindow.Tab.Touch);
            typeof(PartsEditor).GetField("reachCheckedAt", AnyOf)!.SetValue(parts, double.NegativeInfinity);
            RowsOf(main, new Vector2(470, 1400));
            var missing = ((System.Collections.Generic.List<(string Words, bool Ok)>)typeof(PartsEditor).GetField("reachChecks", AnyOf)!.GetValue(parts)!).Where(check => !check.Ok).Select(check => check.Words);
            return (tab, $"{Said("reachWith")}: {string.Join(" ", missing)}");
        }

        var near = At(0.9f);
        var far = At(2.5f);
        var gone = At(12f);
        SceneCheck($"order: no body is held any more when a window asks ({aria.Member.Present}, {juno.Member.Present})", aria.Member is { Present: true, Runtime.Editor: null } && juno.Member is { Present: true, Runtime.Editor: null });
        SceneCheck($"order: the Intimate tab says why nothing goes in with the one close by (\"{near.Tab}\"), and nothing of one 12 m away (\"{gone.Tab}\")",
            near.Tab.StartsWith("You are both Giver", StringComparison.Ordinal) && !gone.Tab.Contains("both Giver", StringComparison.Ordinal));
        SceneCheck($"order: Touch says what keeps a hand from resting on the one near: a step away \"{near.Touch}\", 2.5 m \"{far.Touch}\", 12 m \"{gone.Touch}\"",
            near.Touch.StartsWith("Juno Reed:", StringComparison.Ordinal) && !near.Touch.Contains("Stand closer", StringComparison.Ordinal) && far.Touch.Contains("Stand closer to Juno Reed.", StringComparison.Ordinal) && gone.Touch.StartsWith(':'));
    }

    /// <summary> One who gives and one who receives, out of reach: worth a word while one of the two plays a looping emote, and never in an everyday animation of Entwine's own. </summary>
    private static void OrderOutOfReach()
    {
        using var scene = new OrderGame();
        var aria = scene.Add("Aria Vale", 0, FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);
        var juno = scene.Add("Juno Reed", 5, FakeCharacter.WithSockets(new Vector3(0f, 0f, 2.5f), 0f), SetupSource.Debug);
        (aria.Member.Runtime.Setup.Hugs, juno.Member.Runtime.Setup.Hugs) = (false, false);
        PlayRoles.Choose(aria.Member.Runtime.Setup, PlayRole.Give);
        PlayRoles.Choose(juno.Member.Runtime.Setup, PlayRole.Receive);
        var main = new MainWindow(scene.Game.Plugin);
        scene.Frames(30);
        (string Tab, string Card) Says(bool loops, bool everyday)
        {
            (aria.Member.Looping, aria.Member.Runtime.Everyday) = (loops, everyday);
            main.Show(MainWindow.Tab.Intimate);
            RowsOf(main, new Vector2(470, 900));
            var tab = IntimatePanel.StatusSeen;
            main.Show(MainWindow.Tab.Overview);
            return (tab, OverviewOf(main, new Vector2(470, 900)).Now is { Name: "Juno Reed" } card ? card.Why : "no card");
        }

        var (stands, tries, plays) = (Says(false, false), Says(true, false), Says(true, true));
        scene.Game.GPosing = true;
        var poses = Says(false, false);
        const string far = "A bit too far: step closer.";
        SceneCheck($"order: out of reach, the card and the tab say so while one plays a looping emote (\"{tries.Card}\", \"{tries.Tab}\") and always in GPose (\"{poses.Card}\"), not of two who only stand (\"{stands.Card}\", \"{stands.Tab}\") nor in an everyday animation (\"{plays.Card}\", \"{plays.Tab}\")",
            tries == (far, far) && poses == tries && stands == (IntimatePanel.StartWords, string.Empty) && plays == stands);

        // In, and then out as on the way out of a stroke: nothing is said of it at once, so nothing below moves; after a while it is.
        scene.Game.GPosing = false;
        var (off, inside) = (0.6f, false);
        for (; off > 0.05f && !inside; off -= inside ? 0f : 0.05f)
        {
            juno.Character.Place(new Vector3(0f, 0f, off), 180f, 1f);
            scene.Frames(40);
            inside = Entwine.Deform.Together.Inside(aria.Member.Runtime, juno.Member.Runtime, out _) != null;
        }

        var with = Says(true, false);
        juno.Character.Place(new Vector3(0f, 0f, 2.5f), 0f, 1f);
        scene.Frames(40);
        var isOut = Entwine.Deform.Together.Inside(aria.Member.Runtime, juno.Member.Runtime, out _) == null;
        var stroke = Says(true, false);
        System.Threading.Thread.Sleep((int)MainWindow.InLatelyFor + 200);
        var after = Says(true, false);
        SceneCheck($"order: out for a moment after being in (in {inside}, out {isOut}), neither the card nor the tab says a word of it (\"{stroke.Card}\", \"{stroke.Tab}\"), so nothing jumps; still out {MainWindow.InLatelyFor / 1000} s later both do (\"{after.Card}\", \"{after.Tab}\")",
            inside && isOut && with.Card == string.Empty && stroke.Card == string.Empty && stroke.Tab != far && after == (far, far));
    }

    /// <summary> A chat command answers, whatever comes of it, and so does the wheel's key with nobody out for it. </summary>
    private static void OrderAnswers()
    {
        using (var scene = new OrderGame())
        {
            scene.Add("Aria Vale", 0, FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);
            scene.Frames(3);
            var (chat, silent) = (scene.Game.Chat, new System.Collections.Generic.List<string>());
            foreach (var mode in new[] { true, false })
            {
                scene.Game.Config.IntimateMode = mode;
                foreach (var word in new[] { "climax", "faster", "slower", "again", "intimate off", "cum", "cum push", "clean", "sync", "adjust", "adjust reset", "lineup", "lift", "stay", "feel", "role", "face", "speed", "part" })
                {
                    var before = chat.Count;
                    scene.Game.Command(word);
                    if (chat.Count == before)
                        silent.Add($"{word}{(mode ? string.Empty : " with intimate mode off")}");
                }
            }

            SceneCheck($"order: a command with nothing to act on says so in the chat (silent: {(silent.Count == 0 ? "none" : string.Join(", ", silent))})", silent.Count == 0);
        }

        using (var scene = new OrderGame())
        {
            scene.Add("Aria Vale", 0, FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);
            scene.Game.Config.Companions = [new CompanionConfig { Name = "Lina Faye" }];
            (scene.Game.Config.KeyBinds ??= new())[Hotkeys.Wheel] = new KeyChord { Mouse = 4 };
            var (wheel, keys, toasts) = (new EmoteWheel(scene.Game.Plugin), Hotkeys.KeyHeld, scene.Game.Plugin.Toasts);
            scene.Game.Plugin.Acts.Typing = static () => false;
            Hotkeys.KeyHeld = static key => key == 0x05;
            for (var k = 0; k < 3; k++)
                new Screen(200, 200, fonts).Frame(wheel.PollKey);
            Hotkeys.KeyHeld = keys;
            SceneCheck($"order: the wheel's key says once that nobody is out for it ({string.Join(", ", toasts.All.Select(toast => toast.Message))})", !wheel.IsOpen && toasts.All.Count == 1);
        }
    }

    /// <summary> A companion in group pose, first drawn where it stands, then moved by a tool that moves only what is drawn of it. </summary>
    private static unsafe void OrderMovedByTool()
    {
        using var scene = new OrderGame();
        scene.Add("Aria Vale", 0, FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);
        var lina = scene.Add("Lina Faye", 5, FakeCharacter.WithSockets(new Vector3(1.2f, 0f, 0f), 180f), SetupSource.Debug);
        scene.Game.GPosing = lina.Member.FromCompanion = true;
        var kind = typeof(CompanionService).GetNestedType("Summoned", BindingFlags.NonPublic)!;
        var made = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(kind);
        var steer = new Steering();
        steer.Place(new Vector3(1.2f, 0f, 0f), 0f);
        kind.GetField("Steer")!.SetValue(made, steer);
        kind.GetField("Member")!.SetValue(made, lina.Member);
        var actor = scene.ActorOf(lina);
        bool Moved()
        {
            scene.Frames(3);
            return (bool)typeof(CompanionService).GetMethod("MovedByTool", AnyOf)!.Invoke(null, [made, Pointer.Box(actor, typeof(FFXIVClientStructs.FFXIV.Client.Game.Character.Character).MakePointerType())])!;
        }

        var still = Moved();
        lina.Character.Place(new Vector3(1.2f, 0.08f, 0f), 180f, 1f);
        var shod = Moved();
        lina.Character.Place(new Vector3(1.7f, 0f, 0f), 180f, 1f);
        var drawn = Moved();
        actor->GameObject.DrawOffset = new Vector3(0.5f, 0f, 0f);
        var shifted = Moved();
        SceneCheck($"order: in group pose a companion counts as moved by a tool when only what is drawn of it is somewhere else ({drawn}), not where it stands ({still}), in shoes ({shod}) or shifted by a plugin for them ({shifted})", drawn && !still && !shod && !shifted);
    }

    /// <summary> Adjust with a companion: in group pose nothing of Entwine's moves one, so it is not offered there. </summary>
    private static void OrderAdjustInGPose()
    {
        using var scene = new OrderGame();
        scene.Add("Aria Vale", 0, FakeCharacter.WithPlug(Vector3.Zero, 0f), SetupSource.Mine);
        scene.Add("Lina Faye", 5, FakeCharacter.WithSockets(new Vector3(0.8f, 0f, 0f), 180f), SetupSource.Debug).Member.FromCompanion = true;
        scene.Game.GPosing = true;
        scene.Frames(3);
        var tools = scene.Game.Plugin.Tools;
        var (posed, on) = (tools.Command("adjust Lina"), tools.LineUpWith("Lina Faye") is { On: true });
        scene.Game.GPosing = false;
        scene.Frames(3);
        var usual = tools.Command("adjust Lina");
        scene.Frames(3);
        scene.Game.GPosing = true;
        scene.Frames(3);
        on |= tools.LineUpWith("Lina Faye") is { On: true };
        SceneCheck($"order: Adjust with a companion says in GPose that it does not move there (\"{posed}\"), is on elsewhere (\"{usual}\") and lets go as GPose begins", !on && posed == Entwine.Intimate.PartnerTools.StandsForPosing && usual == "Adjust is on with Lina.");
    }
}
