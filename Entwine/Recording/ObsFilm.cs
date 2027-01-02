using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Entwine.Recording;

/// <summary> How OBS was before Entwine changed anything, kept in the settings until it is so again: also after a crash in the middle of a recording. </summary>
public sealed class ObsKept
{
    /// <summary> What was open in OBS, and the scene that showed; the scene is empty once Entwine's are gone again. </summary>
    public string Collection { get; set; } = string.Empty;
    public string Profile { get; set; } = string.Empty;
    public string Scene { get; set; } = string.Empty;

    /// <summary> The size of OBS's picture and of its videos, and the one Entwine set; that one is 0 while the user's own is there. </summary>
    public int BaseWidth { get; set; }
    public int BaseHeight { get; set; }
    public int OutWidth { get; set; }
    public int OutHeight { get; set; }
    public int SetWidth { get; set; }
    public int SetHeight { get; set; }

    /// <summary> Entwine had OBS record: then that is Entwine's to end, and no other recording is. </summary>
    public bool Rolls { get; set; }

    internal bool Done => Scene.Length == 0 && SetWidth == 0;
}

/// <summary> Which part of the game's picture is filmed, as shares of it, and how large the game's picture is, in pixels; and how long the fades are, in milliseconds. </summary>
internal readonly record struct FilmWish(float Left, float Top, float Right, float Bottom, int Width, int Height, int Fade)
{
    /// <summary> No larger than this does OBS make a video, either way. </summary>
    public const int Most = 4096;

    /// <summary> How large the video is: as large as that part of the screen, and no larger, in the steps OBS takes. </summary>
    public (int Width, int Height) Size
    {
        get
        {
            var (wide, high) = (MathF.Max((Right - Left) * Width, 16f), MathF.Max((Bottom - Top) * Height, 16f));
            var by = MathF.Min(1f, Most / MathF.Max(wide, high));
            return ((int)MathF.Floor((wide * by + 0.01f) / 4f) * 4, (int)MathF.Floor((high * by + 0.01f) / 2f) * 2);
        }
    }
}

/// <summary> Whoever makes the video (<see cref="ObsFilm"/>). </summary>
internal interface IFilm
{
    /// <summary> The picture has black edges, as the size of the videos could not be set. </summary>
    bool Edges { get; }

    /// <summary> Everything that comes before the recording. Empty once it is ready, and else why not, for the user; then all is as it was. </summary>
    Task<string> Prepare(FilmWish wish, CancellationToken cancel);

    /// <summary> Starts the recording, in black. Empty once it really goes, and else why not. </summary>
    Task<string> Roll(CancellationToken cancel);

    /// <summary> Fades from the black into the film, or back. </summary>
    Task Show(bool film);

    /// <summary> Ends the recording and puts everything back: where the video is, by its whole path. </summary>
    Task<string> End();

    /// <summary> Puts back whatever a recording that broke off left. Empty, or why it could not. </summary>
    Task<string> PutBack(CancellationToken cancel = default);

    /// <summary> Asked while it films. Empty while all is well; that OBS records no more (<see cref="ObsFilm.Stopped"/>), or why it has to end, as others would see it. </summary>
    Task<string> Goes();
}

/// <summary> What Entwine does in OBS: two scenes of its own, black and film, a recording that fades from the one to the other and back, and then everything as it was.
/// Nothing of the user's is changed but the size of the video, where OBS lets it, and which scene shows. </summary>
internal sealed class ObsFilm(IObs obs, Func<ObsKept?> kept, Func<ObsKept?, Task> keep, Action<string> log) : IFilm
{
    /// <summary> What Entwine makes in OBS, by names nobody else uses. </summary>
    internal const string Black = "[Entwine] Black", Film = "[Entwine] Film", Game = "[Entwine] Game";

    /// <summary> How OBS finds the game: title, class and program of its window. </summary>
    private const string GameWindow = "FINAL FANTASY XIV:FFXIVGAME:ffxiv_dx11.exe", GameKind = "game_capture", FadeKind = "fade_transition";

    /// <summary> How long OBS may take to see the game, to begin and to finish a video; and how often it is looked, in milliseconds. </summary>
    public static int SeesWithin { get; set; } = 12_000;
    public static int StartsWithin { get; set; } = 10_000;
    public static int EndsWithin { get; set; } = 60_000;
    public static int LooksEvery { get; set; } = 150;
    public static int FreesWithin { get; set; } = 4_000;

    /// <summary> What the user is told where it cannot be. </summary>
    internal const string Records = "OBS is recording already.", Streams = "OBS is streaming. Entwine leaves it alone.", Studio = "Switch Studio Mode off in OBS first.",
        NoFade = "OBS has no Fade among its scene transitions.", NotWindows = "This needs OBS for Windows.", NoGame = "OBS doesn't see the game. Close OBS's multiview and projectors and other recorders, or start OBS as administrator.",
        Camera = "OBS's virtual camera is on, so others would see the film. Stop it first.", Stopped = "OBS records no more",
        NoStart = "OBS didn't start recording. Look in OBS for why.", StillRuns = "Stop what OBS still runs (a recording, stream, replay buffer or virtual camera), so Entwine can put its video size back.";

    /// <inheritdoc/>
    public bool Edges { get; private set; }

    /// <summary> Until when the last switch of scenes takes, and a little more. A switch before that would be made as the user has it in OBS, without our fade, or get stuck. </summary>
    private long fadesUntil;
    private const int FadeMore = 250, FadeMost = 2500;

    private async Task Switch(string scene, int takes, CancellationToken cancel)
    {
        if (fadesUntil - Environment.TickCount64 is > 0 and var left)
            await Task.Delay((int)Math.Min(left, FadeMost), cancel).ConfigureAwait(false);
        fadesUntil = Environment.TickCount64 + takes + FadeMore;
        await obs.Ask("SetCurrentProgramScene", new { sceneName = scene }, cancel).ConfigureAwait(false);
    }

    /// <summary> Somebody else would see the film: on a stream, or by the virtual camera. Empty while nobody does. </summary>
    private async Task<string> Watched(CancellationToken cancel)
    {
        if ((await obs.Ask("GetStreamStatus", cancel: cancel).ConfigureAwait(false)).True("outputActive"))
            return Streams;
        try
        {
            return (await obs.Ask("GetVirtualCamStatus", cancel: cancel).ConfigureAwait(false)).True("outputActive") ? Camera : string.Empty;
        }
        catch (ObsRefused)
        {
            // An OBS that has none.
            return string.Empty;
        }
    }

    /// <inheritdoc/>
    public async Task<string> PutBack(CancellationToken cancel = default)
    {
        if (kept() is not { } was)
            return string.Empty;

        // After a crash of the game OBS still records: that ends first, or the size cannot be put back.
        var collections = await obs.Ask("GetSceneCollectionList", cancel: cancel).ConfigureAwait(false);
        var scenes = await obs.Ask("GetSceneList", cancel: cancel).ConfigureAwait(false);
        var (ours, runs) = (scenes.Text("currentProgramSceneName") is Black or Film, false);
        if (ours && was.Rolls)
            await Ends(cancel).ConfigureAwait(false);

        // Renamed since, it is still the one with Entwine's scenes in it; and one that is gone needs nothing any more.
        var all = scenes.List("scenes").Select(s => s.Text("sceneName")).ToList();
        if (was.Scene.Length > 0 && (collections.Text("currentSceneCollectionName") == was.Collection || all.Contains(Black) || all.Contains(Film) || !Names(collections, "sceneCollections").Contains(was.Collection)))
        {
            if (ours)
            {
                var names = all.Where(n => n is not (Black or Film)).ToList();
                if (names.Contains(was.Scene) || names.Count > 0)
                    await Switch(names.Contains(was.Scene) ? was.Scene : names[0], 0, cancel).ConfigureAwait(false);
            }

            await Clear(cancel).ConfigureAwait(false);
            was.Scene = string.Empty;
        }

        var profiles = was.SetWidth > 0 ? await obs.Ask("GetProfileList", cancel: cancel).ConfigureAwait(false) : default;
        if (was.SetWidth > 0 && (profiles.Text("currentProfileName") == was.Profile || !Names(profiles, "profiles").Contains(was.Profile)))
        {
            // Another size than Entwine set: then the user changed it since, or it is another profile.
            var now = await obs.Ask("GetVideoSettings", cancel: cancel).ConfigureAwait(false);
            if ((int)now.Number("baseWidth") != was.SetWidth || (int)now.Number("baseHeight") != was.SetHeight
                || await Resize(was.BaseWidth, was.BaseHeight, was.OutWidth, was.OutHeight, tries: 20, cancel).ConfigureAwait(false))
                was.SetWidth = was.SetHeight = 0;
            else
                runs = true;
        }

        await keep(was.Done ? null : was).ConfigureAwait(false);
        if (was.Done)
            return string.Empty;
        return runs ? StillRuns : was.Scene.Length > 0 ? $"Open the scene collection {was.Collection} in OBS once, so Entwine can tidy it up." : $"Open the profile {was.Profile} in OBS once, so Entwine can put its video size back.";
    }

    /// <inheritdoc/>
    public async Task<string> Prepare(FilmWish wish, CancellationToken cancel)
    {
        if (await PutBack(cancel).ConfigureAwait(false) is { Length: > 0 } before)
            return before;
        if ((await obs.Ask("GetRecordStatus", cancel: cancel).ConfigureAwait(false)).True("outputActive"))
            return Records;
        if (await Watched(cancel).ConfigureAwait(false) is { Length: > 0 } watched)
            return watched;
        if ((await obs.Ask("GetStudioModeEnabled", cancel: cancel).ConfigureAwait(false)).True("studioModeEnabled"))
            return Studio;
        if (!(await obs.Ask("GetInputKindList", cancel: cancel).ConfigureAwait(false)).List("inputKinds").Any(k => k.ValueKind == JsonValueKind.String && k.GetString() == GameKind))
            return NotWindows;

        // By what it is, as its name is in the user's language.
        var fade = (await obs.Ask("GetSceneTransitionList", cancel: cancel).ConfigureAwait(false)).List("transitions").FirstOrDefault(t => t.Text("transitionKind") == FadeKind).Text("transitionName");
        if (fade.Length == 0)
            return NoFade;

        try
        {
            await Make(wish, fade, cancel).ConfigureAwait(false);
            return string.Empty;
        }
        catch (NotSeen)
        {
            await PutBack(CancellationToken.None).ConfigureAwait(false);
            return NoGame;
        }
        catch (Exception e) when (e is not ObsGone)
        {
            await PutBack(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    private static List<string?> Names(JsonElement of, string list) => of.List(list).Where(n => n.ValueKind == JsonValueKind.String).Select(n => n.GetString()).ToList();

    private async Task Make(FilmWish wish, string fade, CancellationToken cancel)
    {
        var video = await obs.Ask("GetVideoSettings", cancel: cancel).ConfigureAwait(false);
        var was = new ObsKept
        {
            Collection = (await obs.Ask("GetSceneCollectionList", cancel: cancel).ConfigureAwait(false)).Text("currentSceneCollectionName"),
            Profile = (await obs.Ask("GetProfileList", cancel: cancel).ConfigureAwait(false)).Text("currentProfileName"),
            Scene = (await obs.Ask("GetSceneList", cancel: cancel).ConfigureAwait(false)).Text("currentProgramSceneName") is { Length: > 0 } shows ? shows : "?",
            BaseWidth = (int)video.Number("baseWidth"), BaseHeight = (int)video.Number("baseHeight"), OutWidth = (int)video.Number("outputWidth"), OutHeight = (int)video.Number("outputHeight"),
        };

        // Written down before anything is changed.
        var (wide, high) = wish.Size;
        // A size OBS has but would not take again, as that of a very wide screen, is never changed.
        var back = new[] { was.BaseWidth, was.BaseHeight, was.OutWidth, was.OutHeight }.All(side => side is >= 8 and <= FilmWish.Most);
        var resizes = back && !await Rescales(cancel).ConfigureAwait(false) && (wide != was.BaseWidth || high != was.BaseHeight || wide != was.OutWidth || high != was.OutHeight);
        if (resizes)
            (was.SetWidth, was.SetHeight) = (wide, high);
        await keep(was).ConfigureAwait(false);

        Edges = false;
        var sized = resizes && await Resize(wide, high, wide, high, tries: 1, cancel).ConfigureAwait(false);
        if (resizes && !sized)
        {
            (was.SetWidth, was.SetHeight) = (0, 0);
            await keep(was).ConfigureAwait(false);
        }

        // Its own size stays where something else of OBS runs, as a replay buffer does: the picture goes into that whole.
        var whole = !sized && (wide != was.BaseWidth || high != was.BaseHeight);
        if (!sized && (wide != was.BaseWidth || high != was.BaseHeight))
        {
            Edges = MathF.Abs((float)wide / high - (float)was.BaseWidth / was.BaseHeight) > 0.01f;
            (wide, high) = (was.BaseWidth, was.BaseHeight);
        }

        await Clear(cancel).ConfigureAwait(false);
        foreach (var scene in (string[])[Black, Film])
            await Makes("CreateScene", new { sceneName = scene }, cancel).ConfigureAwait(false);

        // OBS looks at the game only while that is in the scene that shows. In the black one it lies beside the picture, so it is there at once when the film begins.
        var aside = (int)(await Makes("CreateInput", new
        {
            sceneName = Black, inputName = Game, inputKind = GameKind,
            inputSettings = new { capture_mode = "window", window = GameWindow, priority = 2, capture_cursor = false },
        }, cancel).ConfigureAwait(false)).Number("sceneItemId");
        await obs.Ask("SetSceneItemTransform", new { sceneName = Black, sceneItemId = aside, sceneItemTransform = new { positionX = wide + 64.0, positionY = 0.0 } }, cancel).ConfigureAwait(false);
        var shown = (int)(await obs.Ask("CreateSceneItem", new { sceneName = Film, sourceName = Game }, cancel).ConfigureAwait(false)).Number("sceneItemId");

        // To black at once now; what is set on a scene is how OBS goes to that one, whatever the user has for their own.
        await Goes(Black, fade, 50, cancel).ConfigureAwait(false);
        await Switch(Black, 50, cancel).ConfigureAwait(false);
        fadeFor = wish.Fade;
        await Task.Delay(LooksEvery, cancel).ConfigureAwait(false);
        var (seenWide, seenHigh) = await Seen(aside, cancel).ConfigureAwait(false);
        await obs.Ask("SetSceneItemTransform", new { sceneName = Film, sceneItemId = shown, sceneItemTransform = Cut(wish, seenWide, seenHigh, wide, high, whole) }, cancel).ConfigureAwait(false);
        await Goes(Black, fade, wish.Fade, cancel).ConfigureAwait(false);
        await Goes(Film, fade, wish.Fade, cancel).ConfigureAwait(false);
        log($"OBS is ready: {wide} x {high}{(sized ? string.Empty : ", its own size")}, the game is {seenWide} x {seenHigh} there");
    }

    /// <summary> Makes something in OBS. A name that was just taken away is free only once the last transition with it is over. </summary>
    private async Task<JsonElement> Makes(string request, object data, CancellationToken cancel)
    {
        for (var waited = 0; ; waited += LooksEvery)
        {
            try
            {
                return await obs.Ask(request, data, cancel).ConfigureAwait(false);
            }
            catch (ObsRefused e) when (e.Code == ObsRefused.ThereAlready && waited < FreesWithin)
            {
                await Task.Delay(LooksEvery, cancel).ConfigureAwait(false);
            }
        }
    }

    /// <summary> The part of the game's picture, as large as it goes into the video. It fills that, and a pixel too many is beside it; "whole": all of it is in there, with black edges. </summary>
    private static object Cut(in FilmWish wish, int seenWide, int seenHigh, int wide, int high, bool whole) => new
    {
        positionX = 0.0, positionY = 0.0, alignment = 5, boundsType = whole ? "OBS_BOUNDS_SCALE_INNER" : "OBS_BOUNDS_SCALE_OUTER", boundsAlignment = 0, boundsWidth = (double)wide, boundsHeight = (double)high,
        cropLeft = (int)MathF.Round(wish.Left * seenWide), cropTop = (int)MathF.Round(wish.Top * seenHigh),
        cropRight = (int)MathF.Round((1f - wish.Right) * seenWide), cropBottom = (int)MathF.Round((1f - wish.Bottom) * seenHigh),
    };

    private Task Goes(string scene, string fade, int time, CancellationToken cancel)
        => obs.Ask("SetSceneSceneTransitionOverride", new { sceneName = scene, transitionName = fade, transitionDuration = Math.Clamp(time, 50, 20_000) }, cancel);

    /// <summary> How large OBS sees the game, once it does. </summary>
    private async Task<(int Wide, int High)> Seen(int item, CancellationToken cancel)
    {
        for (var waited = 0; waited < SeesWithin; waited += LooksEvery)
        {
            var at = (await obs.Ask("GetSceneItemTransform", new { sceneName = Black, sceneItemId = item }, cancel).ConfigureAwait(false)).TryGetProperty("sceneItemTransform", out var has) ? has : default;
            if (at.Number("sourceWidth") >= 16 && at.Number("sourceHeight") >= 16)
                return ((int)at.Number("sourceWidth"), (int)at.Number("sourceHeight"));
            await Task.Delay(LooksEvery, cancel).ConfigureAwait(false);
        }

        throw new NotSeen();
    }

    /// <summary> How long our own fades take, in milliseconds. </summary>
    private int fadeFor;

    /// <summary> The user has OBS scale its recordings to a size of their own (advanced output): another size would be squeezed into that. </summary>
    private async Task<bool> Rescales(CancellationToken cancel)
    {
        async Task<string> Of(string category, string name)
            => (await obs.Ask("GetProfileParameter", new { parameterCategory = category, parameterName = name }, cancel).ConfigureAwait(false)).Text("parameterValue");
        if (await Of("Output", "Mode").ConfigureAwait(false) != "Advanced")
            return false;
        if (await Of("AdvOut", "RecType").ConfigureAwait(false) == "FFmpeg")
            return await Of("AdvOut", "FFRescale").ConfigureAwait(false) == "true";

        // Recorded with the encoder of the stream it has that one's size. The older of the two settings stays in a profile, and counts only without the newer one.
        var by = await Of("AdvOut", "RecEncoder").ConfigureAwait(false) == "none" ? "Rescale" : "RecRescale";
        return await Of("AdvOut", by + "Filter").ConfigureAwait(false) is { Length: > 0 } filter ? filter != "0" : await Of("AdvOut", by).ConfigureAwait(false) == "true";
    }

    /// <summary> Sets the size of OBS's picture; false while something of OBS runs, for then it does not let anybody. </summary>
    private async Task<bool> Resize(int baseWide, int baseHigh, int outWide, int outHigh, int tries, CancellationToken cancel)
    {
        for (var i = 0; i < tries; i++)
        {
            try
            {
                await obs.Ask("SetVideoSettings", new { baseWidth = baseWide, baseHeight = baseHigh, outputWidth = outWide, outputHeight = outHigh }, cancel).ConfigureAwait(false);
                return true;
            }
            catch (ObsRefused e) when (e.Code == ObsRefused.OutputRuns)
            {
                // Right after a recording that takes a moment.
                if (i + 1 < tries)
                    await Task.Delay(LooksEvery, cancel).ConfigureAwait(false);
            }
        }

        return false;
    }

    /// <summary> Takes out of OBS what Entwine made there, as far as it is there. </summary>
    private async Task Clear(CancellationToken cancel)
    {
        foreach (var (request, data) in (IEnumerable<(string, object)>)[("RemoveInput", new { inputName = Game }), ("RemoveScene", new { sceneName = Film }), ("RemoveScene", new { sceneName = Black })])
        {
            try
            {
                await obs.Ask(request, data, cancel).ConfigureAwait(false);
            }
            catch (ObsRefused e) when (e.Code == ObsRefused.NotThere)
            {
                // Gone already.
            }
        }
    }

    /// <inheritdoc/>
    public async Task<string> Roll(CancellationToken cancel)
    {
        // It may have been waited for minutes for the loop.
        if (await Watched(cancel).ConfigureAwait(false) is { Length: > 0 } watched)
            return watched;

        // Written down first, so that after a crash right now it is known whose recording that is.
        await Rolls(true).ConfigureAwait(false);
        try
        {
            await obs.Ask("StartRecord", cancel: cancel).ConfigureAwait(false);
        }
        catch (ObsRefused e) when (e.Code == ObsRefused.OutputRuns)
        {
            // The user began one meanwhile.
            await Rolls(false).ConfigureAwait(false);
            return Records;
        }

        // OBS says yes before it has begun.
        for (var waited = 0; waited < StartsWithin; waited += LooksEvery / 3)
        {
            if ((await obs.Ask("GetRecordStatus", cancel: cancel).ConfigureAwait(false)) is var now && now.True("outputActive") && now.Number("outputDuration") > 0)
                return string.Empty;
            await Task.Delay(LooksEvery / 3, cancel).ConfigureAwait(false);
        }

        return NoStart;
    }

    private async Task Rolls(bool on)
    {
        if (kept() is not { } was || was.Rolls == on)
            return;

        was.Rolls = on;
        await keep(was).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<string> Goes()
        => (await obs.Ask("GetRecordStatus").ConfigureAwait(false)).True("outputActive") ? await Watched(CancellationToken.None).ConfigureAwait(false) : Stopped;

    /// <inheritdoc/>
    public Task Show(bool film) => Switch(film ? Film : Black, fadeFor, CancellationToken.None);

    /// <inheritdoc/>
    public async Task<string> End()
    {
        var path = kept() is { Rolls: true } ? await Ends(CancellationToken.None).ConfigureAwait(false) : string.Empty;
        try
        {
            if (await PutBack().ConfigureAwait(false) is { Length: > 0 } left)
                log($"OBS is not as it was: {left}");
        }
        catch (Exception e) when (e is ObsRefused or ObsGone)
        {
            // The video is there all the same. What is left is written down, and tried again.
            log($"OBS is not as it was: {e.Message}");
        }

        return path;
    }

    private async Task<string> Ends(CancellationToken cancel)
    {
        var path = string.Empty;
        try
        {
            path = (await obs.Ask("StopRecord", cancel: cancel).ConfigureAwait(false)).Text("outputPath");
        }
        catch (ObsRefused e) when (e.Code == ObsRefused.NotRunning)
        {
            // It ended by itself, or the user did it.
        }

        for (var waited = 0; waited < EndsWithin; waited += LooksEvery)
        {
            if (!(await obs.Ask("GetRecordStatus", cancel: cancel).ConfigureAwait(false)).True("outputActive"))
                break;
            await Task.Delay(LooksEvery, cancel).ConfigureAwait(false);
        }

        await Rolls(false).ConfigureAwait(false);
        return path;
    }

    /// <summary> OBS has the game's window and no picture of it. </summary>
    private sealed class NotSeen : Exception;
}
