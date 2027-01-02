using System;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Anims;
using Entwine.Deform;
using Entwine.Intimate;

namespace Entwine;

/// <summary> The good shot, for the menu, the Animations tab, a key and /entwine shot. It ends a moment after the last animation, or with a round that had none.
/// While it is on, the movement keys turn the camera. On the game's main thread. </summary>
internal sealed class ShotControl(Plugin plugin)
{
    /// <summary> What a key, the command and a toast call it. </summary>
    internal const string Name = "Good shot";

    /// <summary> What it says where it cannot be. </summary>
    internal const string NothingWords = "Play an animation first.", InsideWords = "Zoom out of first person first.",
        FightWords = "Not in a fight.";

    /// <summary> The game says a cutscene goes on for a moment as group pose begins and ends: only a longer one is one. In milliseconds. </summary>
    private const long CutsceneFor = 1000;

    private readonly ShotUntil until = new();
    private long cutsceneSince;

    /// <summary> The time in milliseconds; the checks have their own. </summary>
    internal Func<long> Time { get; set; } = static () => Environment.TickCount64;

    /// <summary> Whoever draws it (Interop.ShotCamera, put here by the plugin); null where there is no game. </summary>
    public IShotView? Camera { get; set; }

    /// <summary> Whoever hides the names, the target circle and the game's windows while it is on; null where there is no game. </summary>
    public IShotClear? Clear { get; set; }

    public bool On => Camera is { On: true };

    /// <summary> Why it cannot be, in a few words, until Entwine is loaded again; empty while it can. </summary>
    public string Note => Camera?.Failure ?? string.Empty;

    /// <summary> An animation of the Animations tab plays on the user, as of the last frame: for the tab, which has a button for the shot then. </summary>
    public bool Plays { get; private set; }

    /// <summary> There was an animation in this shot: it ends with that, and a round that is still open means nothing to it any more. </summary>
    public bool Animated => until.Animated;

    /// <summary> What goes on that it can show; coming: an animation was chosen and its files are still being opened. </summary>
    private (bool Round, bool Animation, bool Coming) Sees()
    {
        var config = plugin.Configuration;
        bool round, animation;
        lock (plugin.Deformer.Gate)
        {
            animation = plugin.Deformer.Anims.Plays;
            round = config.AdultContent && config.IntimateMode && plugin.Intimate is { State.Active: true };
        }

        return (round, animation, plugin.Animations is { State: AnimState.Playing });
    }

    /// <summary> In a fight the game needs the character free, and the user has to see where they go. In group pose there is none. </summary>
    private static bool Fights => Plugin.Condition[ConditionFlag.InCombat] && !Plugin.ClientState.IsGPosing;

    /// <summary> On or off, and why not in words for the user; empty when it is as asked. </summary>
    public string Set(bool on, string by)
    {
        if (Camera == null)
            return "It cannot be switched on here.";
        if (on == On)
            return string.Empty;
        if (on)
        {
            if (!plugin.Configuration.Works)
                return plugin.Configuration.OffWords;
            if (Sees() is { Round: false, Animation: false, Coming: false })
                return NothingWords;
            if (Fights)
                return FightWords;
            if (Camera.Inside)
                return InsideWords;
        }

        Camera.Set(on);
        Clears();
        until.Begin();
        cutsceneSince = 0;
        if (on && !On)
            return $"It is off until Entwine is loaded again: {Note}.";

        Steers();
        FileLog.Write($"shot from outside: {(on ? "on" : "off")} ({by})");
        return string.Empty;
    }

    /// <summary> What is not in the picture while it is on. In group pose the game has put its windows away itself, and those of group pose are needed. </summary>
    private void Clears()
    {
        // What is filmed goes without any of them, also in group pose.
        var films = plugin.Records is { Filming: true };
        Clear?.Keep(On || films, films || On && plugin.Configuration.ShotHidesWindows && !Plugin.ClientState.IsGPosing, plugin.Configuration.ShotKeepsChat && !films, films);
    }

    /// <summary> The keys are the shot's while it is on, and the user's again after. </summary>
    private void Steers()
    {
        if (plugin.Intimate?.StayPut is not { } stay)
            return;

        if (stay is ISteers steers)
        {
            steers.Steers = On;
            if (!On || !steers.MaySteer)
                return;
        }

        if (!On)
            return;

        // Whatever let go of the character before, as group pose does.
        if (stay.Ended != StayEnd.None)
            stay.LetGo("asked anew, for the shot");
        stay.Hold();
    }

    /// <summary> Once a game frame, after the animations: it goes off by itself. </summary>
    public void Tick()
    {
        // Each frame, however it went on or off, and also where the game puts them back meanwhile.
        Clears();
        Steers();
        var (round, animation, coming) = Sees();
        Plays = animation;
        if (!On)
            return;

        var now = Time();
        cutsceneSince = !AnimService.InCutscene() ? 0 : cutsceneSince == 0 ? now : cutsceneSince;
        var over = until.Over(animation, coming, now);

        // A film fades out first.
        var films = plugin.Records is { Busy: true };
        var why = !plugin.Configuration.Works ? "Entwine is off"
            : over && !films ? "the animation is over"
            : !films && !round && !animation && !coming && !until.Animated ? "the round is over"
            : Fights ? "a fight"
            : cutsceneSince != 0 && now - cutsceneSince > CutsceneFor ? "a cutscene"
            : Camera is { Lost: true } lost ? lost.Inside ? "the game's first person" : "there is nobody to show"
            : null;
        if (why != null)
            Set(false, why);
    }
}
