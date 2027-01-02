using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Entwine.Tests;

/// <summary> How the plugin is wired to the game, read from its own source: what has to go on while the game's interface is hidden runs on the game's frame update, never only while windows draw. </summary>
internal static class WiringTests
{
    /// <summary> The only things the draw pass may call: all of it is for the screen. </summary>
    private static readonly string[] DrawMay =
        ["drawWatch.Drawn", "Theme.Tick", "ImGui.GetIO", "ImGui.GetMainViewport", "Overlay.Draw", "Hotkeys.Poll", "Wheel.PollKey", "Intimate.Draw", "roundSystem.Draw", "windowSystem.Draw", "dialogSystem.Draw"];

    /// <summary> What the game's frame update has to step, whatever shows. </summary>
    private static readonly string[] UpdateMust =
    [
        "Tracker.OnFrameworkUpdate", "Companions.Tick", "Orbiters.Tick", "Sounds.Tick", "Hearing.Tick", "drawWatch.Tick", "Acts.TickHidden", "Hotkeys.Tick", "Intimate.Tick", "Deformer.Maintain", "Deformer.KissFaces",
        "Tools.Tick", "animations.Tick", "Toys.Tick", "Pairing.Tick", "Prompts.Tick", "serverBar.Tick", "Configuration.SaveWhenDue", "Dialogs.Tick",
    ];

    /// <summary> The files that may read the draw pass's own clock: what they time is only seen, or pressed while it is seen (the button of What's new that is held, clothes the mouse pulls at). </summary>
    private static readonly string[] DrawClockMay =
        ["Plugin.cs", "Windows/ActInput.cs", "Windows/ActInput.Tug.cs", "Windows/ChangelogWindow.cs", "Windows/IntimateWindow.cs", "Windows/IntimateWindow.Moments.cs", "Windows/LineUpNudges.cs", "Windows/MainWindow.Animations.cs", "Windows/MainWindow.Overview.cs", "Windows/PairPicture.cs", "Windows/Toasts.cs", "Windows/Ui.cs", "Windows/MainWindow.Dialogs.cs"];

    public static void Run(T t)
    {
        Source(t);
        Watch(t);
    }

    private static string Read(string file)
    {
        using var stream = typeof(WiringTests).Assembly.GetManifestResourceStream("source/" + file.Replace('/', Path.DirectorySeparatorChar))
            ?? typeof(WiringTests).Assembly.GetManifestResourceStream("source/" + file);
        if (stream == null)
            return string.Empty;

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary> The body of a method, from its opening brace to the one that closes it. </summary>
    private static string Body(string source, string signature)
    {
        var at = source.IndexOf(signature, StringComparison.Ordinal);
        var open = at < 0 ? -1 : source.IndexOf('{', at);
        if (open < 0)
            return string.Empty;

        var depth = 0;
        for (var k = open; k < source.Length; k++)
        {
            if (source[k] == '{')
                depth++;
            else if (source[k] == '}' && --depth == 0)
                return source[open..(k + 1)];
        }

        return string.Empty;
    }

    private static string[] Calls(string body)
        => Regex.Matches(body, @"(?<![\w.])([A-Za-z_][\w]*(?:\.[A-Za-z_]\w*)+)\s*\(").Select(m => m.Groups[1].Value).Distinct().ToArray();

    private static void Source(T t)
    {
        var plugin = Read("Plugin.cs");
        var draw = Body(plugin, "private void Draw()");
        var update = Body(plugin, "private void OnFrameworkUpdate(IFramework framework)");
        t.Check("wiring: the plugin's source is there to read", draw.Length > 0 && update.Length > 0);

        var odd = Calls(draw).Where(call => !DrawMay.Contains(call)).ToArray();
        t.Check($"wiring: the draw pass only draws and listens for a key being chosen ({(odd.Length == 0 ? "nothing else" : "also " + string.Join(", ", odd))}). It stops while the game's interface is hidden: anything that has to go on belongs in the frame update",
            draw.Length > 0 && odd.Length == 0);

        t.Check("wiring: the floating friends are placed in the render hook, after the bones", Body(plugin, "private void OnAfterPoseEdits()") is var hook && hook.Contains("Orbiters.Frame(", StringComparison.Ordinal)
            && hook.IndexOf("Deformer.Run(", StringComparison.Ordinal) < hook.IndexOf("Orbiters.Frame(", StringComparison.Ordinal));
        t.Check("wiring: the game's effects and the hearts both ask whether effects may show now", Read("Interop/GameVfx.cs").Contains("NoEffectsNow", StringComparison.Ordinal) && Read("Windows/Bursts.cs").Contains("NoEffectsNow", StringComparison.Ordinal));
        var missing = UpdateMust.Where(call => !update.Contains(call + "(", StringComparison.Ordinal)).ToArray();
        t.Check($"wiring: the game's frame update steps everything that goes on unseen ({(missing.Length == 0 ? "all there" : "missing " + string.Join(", ", missing))})",
            update.Length > 0 && missing.Length == 0);

        var intimate = Read("Intimate/IntimateService.cs");
        var intimateDraw = Body(intimate, "public void Draw()");
        var intimateTick = Body(intimate, "public void Tick()");
        t.Check("wiring: stay in place ends by itself in intimate mode's Tick, which also runs with the game's interface hidden, and never in its Draw",
            intimateTick.Contains("StepStay(", StringComparison.Ordinal) && !intimateDraw.Contains("StepStay(", StringComparison.Ordinal) && !intimateDraw.Contains("StayPut", StringComparison.Ordinal));
        t.Check("wiring: intimate mode's build-up and timer are stepped by its Tick, and its Draw presses nothing",
            intimateTick.Contains("StepPlan(", StringComparison.Ordinal) && intimateDraw.Length > 0
            && !Regex.IsMatch(intimateDraw, @"StepPlan\(|Plan\.Tick\(|press\w*\?*\.Invoke|\.Press\("));

        var keys = Read("Windows/Hotkeys.cs");
        var poll = Body(keys, "public void Poll()");
        var tick = Body(keys, "public void Tick()");
        t.Check("wiring: keys do their thing from the frame update, and the draw pass only chooses a key",
            tick.Contains("Do(id)", StringComparison.Ordinal) && poll.Length > 0 && !poll.Contains("Do(", StringComparison.Ordinal));

        var names = typeof(WiringTests).Assembly.GetManifestResourceNames().Where(name => name.StartsWith("source/", StringComparison.Ordinal)).ToArray();
        var clocks = names
            .Where(name => Read(name["source/".Length..].Replace('\\', '/')).Contains("GetIO().DeltaTime", StringComparison.Ordinal))
            .Select(name => name["source/".Length..].Replace('\\', '/'))
            .Where(name => !DrawClockMay.Contains(name))
            .ToArray();
        t.Check($"wiring: {names.Length} source files read; only what is seen is timed by the draw pass's clock ({(clocks.Length == 0 ? "no others" : "also in " + string.Join(", ", clocks))})",
            names.Length > 100 && clocks.Length == 0);

        var bare = names
            .Select(name => name["source/".Length..].Replace('\\', '/'))
            .Where(name => name != "Windows/Ui.cs")
            .Where(name => Regex.Matches(Read(name), @"ImGui\.SliderFloat\(").Count > Regex.Matches(Read(name), @"Ui\.RightClickResets\(").Count)
            .ToArray();
        var ui = Read("Windows/Ui.cs");
        t.Check($"wiring: every slider goes back to how it comes with a right click, and says so when hovered ({(bare.Length == 0 ? "none without" : "without it in " + string.Join(", ", bare))})",
            bare.Length == 0
            && Body(ui, "public static bool SliderRow(").Contains("RightClickResets(", StringComparison.Ordinal)
            && Body(ui, "public static bool Slider(").Contains("RightClickResets(", StringComparison.Ordinal)
            && Body(ui, "public static bool RightClickResets(").Contains("Tooltip(", StringComparison.Ordinal));

        var deformer = Read("Deform/Deformer.cs");
        var sounds = Body(deformer, "private void StepSounds(");
        t.Check("wiring: sounds are asked for where the bodies are stepped, not where windows draw",
            new[] { "sounds?.Play(kind", "sounds?.Play(Sound.SoundKind.Cum", "Sounds?.PlayLayer(", "StepMoans(moans" }.All(ask => sounds.Contains(ask, StringComparison.Ordinal))
            && Body(deformer, "private int Moan(").Contains("Sounds?.Moan(", StringComparison.Ordinal)
            && !Regex.IsMatch(Read("Windows/IntimateWindow.cs"), @"[Ss]ounds\?\.(Play|PlayLayer|Moan)\("));
        t.Check("wiring: the stroke one hears is the one the body is told of: the sounds ask the engine which, and give the director what it says",
            Regex.IsMatch(sounds, @"var said = LinkEngine\.StrokeHeard\(link, ref soundSocket\);\s*var socket = said\.Socket;")
            && Regex.IsMatch(sounds, @"var hard = director\.Step\(said\.Inside, mouth, said\.Depth, said\.Share, count > 0, dt, layersNow, said\.Told, said\.Near\);")
            && Regex.IsMatch(sounds, @"director\.Rest\(dt\);[^}]*soundSocket = null;") && !sounds.Contains("link.Socket", StringComparison.Ordinal));

        // Cum steps once a frame where the bodies are final: in the deformer's render pass, after the whole skins are chosen, before the stand-ins draw.
        var cumStep = new Regex(@"\bCum\??\.Step\(");
        var stepping = names.Select(name => name["source/".Length..].Replace('\\', '/')).Where(name => cumStep.IsMatch(Read(name))).ToArray();
        var runLocked = Body(deformer, "private void RunLocked()");
        var steps = cumStep.Matches(runLocked);
        var inOrder = steps.Count == 2;
        foreach (Match step in steps)
        {
            var skins = runLocked.LastIndexOf("ChooseWholeSkins(", step.Index, StringComparison.Ordinal);
            var render = runLocked.IndexOf("StandIns?.Render()", step.Index, StringComparison.Ordinal);
            var finish = runLocked.IndexOf("Finish()", step.Index, StringComparison.Ordinal);
            inOrder &= skins >= 0 && render > step.Index && render < finish;
        }

        // An animation of the Animations tab counts as the game's own only when nothing has looked at a body before it is laid.
        var lays = runLocked.IndexOf("LayAnimation(", StringComparison.Ordinal);
        var looks = new[] { "StepIntimate(config, enabled, true", "tools.Frame(", "SceneFile.Before(", "engine.Step(" }.Select(call => runLocked.IndexOf(call, StringComparison.Ordinal)).ToArray();
        t.Check("wiring: an animation is laid on the bodies after they were gathered and before anything looks at them, once a frame",
            lays > runLocked.LastIndexOf("stepping.Add(", StringComparison.Ordinal) && looks.All(look => look > lays) && runLocked.LastIndexOf("LayAnimation(", StringComparison.Ordinal) == lays);

        t.Check("wiring: switched off, the bodies are still stepped until an animation has shown its way back", Regex.IsMatch(runLocked, @"if \(!enabled && [^)]*&& !Anims\.Shows && !Others\.Exists\(static other => other\.Shows \|\| other\.Asks\)\)"));

        t.Check("wiring: a penis' size is taken for the animation's own while the game plays one, however long an emote lasts, and not for one of the Animations tab, which changes no sizes",
            Regex.IsMatch(runLocked, @"member\.Runtime\.InAnimation = member\.Looping \|\| member\.EmoteTimeline != 0 \|\| member\.PoseKept;") && Regex.IsMatch(runLocked, @"member\.Runtime\.Posed = inGPose && actor != null && actor->ObjectIndex >= ActorSlot\.GPoseFirst;"));

        // What the safety page promises, as far as the source can say it: nothing of the tab sends, plays or writes anything of the user's.
        var service = Read("Anims/AnimService.cs");
        t.Check("wiring: the Animations tab never uses an emote or a command, never writes a character and hands nothing to Penumbra but questions",
            service.Length > 0 && !Regex.IsMatch(service, @"SetPosition|SetRotation|SetMode|PlayTimeline|ProcessCommand|ExecuteCommand|ExecuteEmote|\.Position\s*=|\.Rotation\s*=|unsafe")
            && Regex.Matches(service, @"GetIpcSubscriber<[^>]*>\(""([^""]+)""\)").Select(m => m.Groups[1].Value).Order().SequenceEqual(["Penumbra.GetModDirectory", "Penumbra.ResolveGameObjectPath"]));

        // The same of what the user plays alone: it asks a companion for no more than to stay, and has no word of its own for a pair.
        var alone = Read("Anims/AnimService.Solo.cs");
        t.Check("wiring: one for the user alone summons nobody, puts nobody anywhere, and says nothing to a pair",
            alone.Length > 0 && !Regex.IsMatch(alone, @"SetPosition|SetRotation|SetMode|PlayTimeline|ProcessCommand|ExecuteCommand|ExecuteEmote|\.Position\s*=|\.Rotation\s*=|unsafe|GetIpcSubscriber|AskSummon|AskLineUp|\bPairs\b|\bpairs\b[.?]")
            && Regex.Matches(alone, @"AskWithYou\(([^)]*)\)").Select(m => m.Groups[1].Value).SequenceEqual(["string.Empty"]));

        // Where a companion is put for one is in code only the game runs; the rule itself is checked in AnimsServiceTests.
        var companions = Read("Companions/CompanionService.cs");
        t.Check("wiring: a companion that dances along stays where it is, does not turn its head to the user, and its pairs are told no new place of it",
            Regex.IsMatch(Body(companions, "private void Move("), @"var held = [^;]*AskedStay\(companion\);") && Regex.IsMatch(companions, @"GazeAtLocal = there &&[^;]*!AskedStay\(companion\)[^;]*;") && Regex.IsMatch(companions, @"if \(companion\.Pair == null && !companion\.With\.Away && !AskedStay\(companion\)\)\s*\{\s*var following"));
        t.Check("wiring: one in an animation with the user does turn its head to them", !Regex.IsMatch(companions, @"GazeAtLocal = there &&[^;]*With\.On[^;]*;"));
        var (stands, posed) = (Body(companions, "private bool StandsWithYou("), Body(companions, "private void PosedWithYou("));
        t.Check("wiring: for an animation a companion is put as high as the user is drawn, in group pose too, and there wherever a tool has put the user",
            stands.IndexOf("with.Height(", StringComparison.Ordinal) is >= 0 and var high && high < stands.IndexOf("with.Step(", StringComparison.Ordinal)
            && posed.Contains("with.Pose(", StringComparison.Ordinal) && !posed.Contains("with.Put(", StringComparison.Ordinal) && !posed.Contains("GamePlaceOf(", StringComparison.Ordinal)
            && stands.IndexOf("DrawnAt(", StringComparison.Ordinal) is >= 0 and var where && where < high && posed.Contains("DrawnOff(&chara->GameObject).Y, OnFeet(companion)", StringComparison.Ordinal));
        var others = Read("Companions/CompanionService.Pairs.cs");
        t.Check("wiring: a companion never keeps the seat of whoever it is made after, the user's own and a pair's",
            Regex.IsMatch(companions, @"CopyFlags\.None\);\s*OnItsFeet\(chara, name\);") && Regex.IsMatch(others, @"CopyFlags\.None\);\s*OnItsFeet\(chara, name\);") && Regex.Matches(companions + others, @"CopyFlags\.None\)").Count == 2);

        var lastStep = steps.Count > 0 ? steps[^1].Index : -1;
        inOrder &= lastStep > runLocked.IndexOf("engine.Step(", StringComparison.Ordinal) && lastStep > runLocked.IndexOf("Tools?.Bake()", StringComparison.Ordinal);
        t.Check($"wiring: cum is stepped only from the deformer's render pass, after the bodies are final and before its stand-ins draw ({(stepping.Length == 0 ? "nowhere" : string.Join(", ", stepping))}, {steps.Count} calls there)",
            stepping.SequenceEqual(["Deform/Deformer.cs"]) && cumStep.Matches(deformer).Count == steps.Count && inOrder);
    }

    private static void Watch(T t)
    {
        var watch = new DrawWatch();
        var early = false;
        for (var k = 0; k < 600; k++)
        {
            early |= watch.Tick();
            watch.Drawn();
        }

        early |= watch.Tick();
        var said = 0;
        for (var k = 0; k < 600; k++)
            said += watch.Tick() ? 1 : 0;

        var hidden = !watch.Showing;
        watch.Drawn();
        var back = watch.Showing;
        var again = 0;
        for (var k = 0; k < DrawWatch.Missed; k++)
            again += watch.Tick() ? 1 : 0;

        t.Check($"hidden interface: not noticed while windows draw, noticed once after {DrawWatch.Missed} frames without ({said} time), over at the next draw, and noticed again the next time",
            !early && said == 1 && hidden && back && again == 1);
    }
}
