using System;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Conditions;
using Entwine.Deform;

namespace Entwine.Toys;

/// <summary> The toy link in the game: connects to Intiface Central while the user wants it. </summary>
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

    private bool fresh = true;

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
        else if (!Config.Works)
        {
            why = Config.Enabled ? $"Entwine waits while you're {Config.Paused}" : "Entwine is switched off";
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
            Paused = keptOut;
            if (keptOut.Length > 0)
                NoClimax();
            else if (Config.IntimateMode)
                Climax = climaxEase.Step(climaxPattern, climaxGives, dt);
            else
                NoClimax();
        }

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

    /// <summary> Why nothing is felt although the user is there: they, or somebody in their arms, take no part in anything for adults; empty for no such reason. </summary>
    private string keptOut = string.Empty;

    /// <summary> What the user's own character feels this moment, read from the scene. </summary>
    private ToyFeel ReadFeel(float dt)
    {
        var deformer = plugin.Deformer;
        lock (deformer.Gate)
        {
            var intimate = plugin.Intimate?.State;
            climaxPattern = intimate?.Toy ?? -1f;
            climaxGives = intimate is { Gives: true };

            var member = deformer.LocalName.Length > 0 ? deformer.Find(deformer.LocalName) : null;
            keptOut = member is not { Present: true, Runtime.TakesPart: false } ? string.Empty
                : member.Runtime.NoAdult ? "this body takes no part in anything for adults" : "a body that takes no part is with you";
            if (member is not { Present: true } || keptOut.Length > 0)
            {
                if (member != null)
                    member.Runtime.PetPeak = 0f;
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

            var petted = Math.Clamp(MathF.Max(runtime.PetPulse, runtime.PetPeak) / LinkEngine.PetMost, 0f, 1f);
            runtime.PetPeak = 0f;

            // An animation that stands still with nothing begun: a toy does not run for where the plug happens to stand. What is remembered stays as it is, so the
            // moment it begins, or stands still again, is no stroke of its own.
            var waits = runtime.Waits;
            var feel = new ToyFeel(waits ? 0f : entered, waits ? 0f : (entered - lastEntered) / dt, waits ? 0f : entering, waits ? 0f : (entering - lastEntering) / dt, touched, holding,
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
