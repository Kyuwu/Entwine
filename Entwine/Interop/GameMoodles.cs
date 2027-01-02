using System;
using System.Collections.Generic;
using System.Linq;
using Entwine.Pops;
using Newtonsoft.Json;
using Worn = (int Version, System.Guid Id, int Icon, string Title, string Description, string Effect, long Ends,
    int Type, int Stacks, int Steps, uint Modifiers, System.Guid Chained, int Trigger, string Applier, string Dispeller, bool Permanent);

namespace Entwine.Interop;

/// <summary> The moodles of the plugin Moodles: read by its functions for other plugins (IPC version 4), changed by its own command. On the game's main thread. </summary>
internal sealed class GameMoodles : IMoodles
{
    /// <summary> What was last written in the log about each of its functions. </summary>
    private readonly Dictionary<string, string> said = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public IReadOnlyList<(Guid Id, string Path, string Title)>? Saved()
        => Ask("Moodles.GetRegisteredMoodlesV2", static name =>
        {
            var gate = Plugin.PluginInterface.GetIpcSubscriber<List<(Guid Id, uint Icon, string Path, string Title)>?>(name);
            return gate.HasFunction ? gate.InvokeFunc()?.Select(m => (m.Id, m.Path ?? string.Empty, m.Title ?? string.Empty)).ToArray() : null;
        });

    /// <inheritdoc/>
    public bool? IsOn(Guid moodle)
        => Ask<object>("Moodles.GetClientStatusManagerInfoV2", name =>
        {
            var gate = Plugin.PluginInterface.GetIpcSubscriber<List<Worn>?>(name);
            return gate.HasFunction && gate.InvokeFunc() is { } worn ? Has(worn, moodle) : null;
        }) as bool?;

    private static bool Has(List<Worn> worn, Guid moodle) => worn.Exists(m => m.Id == moodle);

    /// <summary> For the offline checks: the same of what Moodles would say, as the text it is between two plugins that do not know each other's types. </summary>
    internal static bool Has(string worn, Guid moodle) => Has(JsonConvert.DeserializeObject<List<Worn>>(worn) ?? [], moodle);

    /// <summary> Moodles' command for its user. Never its functions for other plugins: they mark everything the character has on as synced,
    /// and Moodles throws all of that away at the next logout, the user's own moodles too. </summary>
    internal static string Order(Guid moodle, bool on) => $"{Command} {(on ? "apply" : "remove")} self moodle \"{moodle:D}\"";

    private const string Command = "/moodle";

    /// <inheritdoc/>
    public bool Set(Guid moodle, bool on)
    {
        // For one that is not saved any more the command only complains in the chat.
        if (Saved() is not { } saved)
            return false;
        return !saved.Any(one => one.Id == moodle)
            || Ask<object>(Command, _ => Plugin.ObjectTable.LocalPlayer != null && Plugin.CommandManager.ProcessCommand(Order(moodle, on)) ? true : null) != null;
    }

    /// <summary> Null where Moodles is not there, or gave no answer that can be read. Each change is one line in the log. </summary>
    private T? Ask<T>(string name, Func<string, T?> ask) where T : class
    {
        T? answer = null;
        var words = $"{name} is not there";
        try
        {
            answer = ask(name);
            if (answer != null)
                words = $"{name} answers";
        }
        catch (Exception e)
        {
            words = $"{name} gave no answer ({e.GetType().Name})";
        }

        if (said.GetValueOrDefault(name) != words)
            FileLog.Write($"keys: {said[name] = words}");
        return answer;
    }
}
