using System;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Deform;

namespace Entwine.Toys;

/// <summary>
/// The toy link in the game: connects to Intiface Central while the user wants it, reads a few times a second what
/// the user's own character feels, and sets each toy from that. Each player drives only their own toys, from their
/// own plugin's scene, so a pair's toys follow the same moment without anything going over the internet.
/// In intimate mode the climax has a pattern of its own (rising through the build-up, full with each pulse, fading
/// after), which the toys that follow the user's side of it take in place of what is felt.
/// Everything stops when Entwine is switched off, adult content is off, the user is in combat (unless allowed),
/// changes area, logs out, or the plugin goes away.
/// </summary>
internal sealed class ToyService : IDisposable
{
    private const long TickMs = 66;
    private const float TryStrength = 0.3f;
    private const long TryMs = 1000;

    private readonly Plugin plugin;
    private long lastTick;
    private float lastEntered, lastEntering;
    private uint territory;
    private int tryIndex = -1;
    private long tryUntil;

    // The first look after a pause, an absence or the start: there is no last depth to tell a movement from.
    private bool fresh = true;

    // The climax of intimate mode as the last look found it: its pattern for the toys (below 0: none), and whether
    // the user's own plug is the one that is in. And the hand-over between that and what is felt.
    private float climaxPattern = -1f;
    private bool climaxGives;
    private readonly ToyClimaxEase climaxEase = new();

    /// <summary> Scene state older than this does not drive a toy: the engine is not working out frames. </summary>
    private const long StaleAfterMs = 250;

    public ToyService(Plugin plugin) => this.plugin = plugin;

    public ToyLink Link { get; } = new();

    /// <summary> What the user's character felt at the last look. </summary>
    public ToyFeel Feel { get; private set; }

    /// <summary> How much the toys went by the climax of intimate mode at the last look; none of it unless one is on. </summary>
    public ToyClimax Climax { get; private set; }

    /// <summary> Why every toy is kept still right now, in words; empty when they follow what is felt. </summary>
    public string Paused { get; private set; } = string.Empty;

    private Configuration Config => plugin.Configuration;

    /// <summary> Every frame on the game's main thread. </summary>
    public void Tick()
    {
        if (!Config.ToysEnabled || !Config.AdultContent)
        {
            fresh = true;
            NoClimax();
            if (Link.State != ToyState.Off)
                Link.Stop();
            return;
        }

        Link.Start(Config.ToyAddress);
        var now = Environment.TickCount64;
        if (now - lastTick < TickMs)
            return;

        var dt = lastTick == 0 ? TickMs / 1000f : Math.Clamp((now - lastTick) / 1000f, 0.01f, 0.5f);
        lastTick = now;

        var why = string.Empty;
        var area = Plugin.ClientState.TerritoryType;
        if (area != territory)
        {
            territory = area;
            why = "changing area";
        }
        else if (plugin.Deformer.Fault != null || plugin.RenderHook.Failure != null)
        {
            why = "Entwine stopped after an error";
        }
        else if (!Config.Enabled)
        {
            why = "Entwine is switched off";
        }
        else if (now - plugin.Deformer.LastStepAt > StaleAfterMs)
        {
            why = "bone changes are not running";
        }
        else if (!Plugin.ClientState.IsLoggedIn)
        {
            why = "not logged in";
        }
        else if (Config.ToysPauseInCombat && Plugin.Condition[ConditionFlag.InCombat])
        {
            why = "in combat";
        }

        Paused = why;
        var paused = why.Length > 0;
        if (paused)
        {
            fresh = true;
            Feel = ToyFeel.Nothing;
            NoClimax();
        }
        else
        {
            Feel = ReadFeel(dt);

            // The climax's pattern only with intimate mode's own switch on; off, it is gone at once.
            if (Config.IntimateMode)
                Climax = climaxEase.Step(climaxPattern, climaxGives, dt);
            else
                NoClimax();
        }

        // A pause wins over everything, a try and the climax included, and nothing runs above the ceiling.
        var most = Math.Clamp(Config.ToyMost, 0f, 1f);
        foreach (var device in Link.Devices)
        {
            var trying = device.Index == tryIndex && now < tryUntil;
            var setting = paused || trying ? null : SettingFor(device.Name);
            Link.Set(device.Index, ToyMapping.Decide(paused, trying, TryStrength, setting, Feel, Climax, most));
        }
    }

    /// <summary> Nothing of a climax for the toys, at once and with nothing left to fade. </summary>
    private void NoClimax()
    {
        climaxPattern = -1f;
        climaxEase.Reset();
        Climax = ToyClimax.None;
    }

    /// <summary> Runs one toy gently for a moment, to see which is which. </summary>
    public void Try(int index)
    {
        tryIndex = index;
        tryUntil = Environment.TickCount64 + TryMs;
    }

    /// <summary> Stops every toy and switches the toy link off. </summary>
    public void StopEverything()
    {
        Config.ToysEnabled = false;
        Config.Save();
        Link.Stop();
        FileLog.Write("toys: stopped by the user");
    }

    /// <summary> The settings a toy is driven by, made the first time the toy is seen. </summary>
    public ToySetting SettingFor(string name)
    {
        name = ToySetting.CleanName(name);
        foreach (var setting in Config.ToySettings ?? [])
        {
            if (string.Equals(setting.Name, name, StringComparison.Ordinal))
                return setting;
        }

        var made = new ToySetting { Name = name };
        made.Sanitize();
        Config.ToySettings = new List<ToySetting>(Config.ToySettings ?? []) { made };
        Config.Save();
        FileLog.Write($"toys: found \"{name}\"");
        return made;
    }

    /// <summary> What the user's own character feels this moment, read from the scene. </summary>
    private ToyFeel ReadFeel(float dt)
    {
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            // Intimate mode's state is read under the same lock as the scene: its pattern for the toys while a
            // climax is on (below 0 otherwise, and always while the mode is off), and which side the user is on.
            var intimate = plugin.Intimate?.State;
            climaxPattern = intimate?.Toy ?? -1f;
            climaxGives = intimate is { Gives: true };

            var member = deformer.LocalName.Length > 0 ? deformer.Find(deformer.LocalName) : null;
            if (member == null || !member.Present)
            {
                fresh = true;
                climaxPattern = -1f;
                return ToyFeel.Nothing;
            }

            var runtime = member.Runtime;
            var entered = 0f;
            foreach (var socket in runtime.Sockets)
                entered = MathF.Max(entered, socket.Amount);

            var entering = 0f;
            foreach (var plug in runtime.Plugs)
                entering = MathF.Max(entering, plug.DepthFraction * plug.Weight);

            var touched = 0f;
            foreach (var spot in runtime.Spots)
            {
                if (spot.Wanted is { } hand && ReferenceEquals(hand.Spot, spot))
                    touched = MathF.Max(touched, hand.Weight);
            }

            var holding = 0f;
            foreach (var hand in runtime.Hands)
            {
                if (hand.Partner != null)
                    holding = MathF.Max(holding, hand.Weight);
            }

            if (fresh)
            {
                lastEntered = entered;
                lastEntering = entering;
                fresh = false;
            }

            // A pet lands in a moment: the firmest since the last look counts, so one that landed between two looks
            // is felt all the same, and is then forgotten. A pat as firm as a pet gets is felt in full.
            var petted = Math.Clamp(MathF.Max(runtime.PetPulse, runtime.PetPeak) / LinkEngine.PetMost, 0f, 1f);
            runtime.PetPeak = 0f;

            var feel = new ToyFeel(entered, (entered - lastEntered) / dt, entering, (entering - lastEntering) / dt, touched, holding,
                runtime.HugPartner != null ? runtime.HugWeight : 0f, runtime.GrabbedLevel, petted);
            lastEntered = entered;
            lastEntering = entering;
            return feel;
        }
    }

    public void Dispose()
    {
        Link.Dispose();
    }
}
