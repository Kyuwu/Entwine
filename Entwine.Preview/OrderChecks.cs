using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Entwine.Deform;

namespace Entwine.Preview;

/// <summary> Who asks for a body's pose, and when. The deformer has every body's editor only from the start of its frame to the end of it (Deformer.Finish): a window, a command or the game's update that asks
/// for one gets nothing, and whatever it was for quietly never happens. So all calls in the plugin are followed from there, and none may come to one. Run: preview wiring. </summary>
internal static class OrderChecks
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    /// <summary> The ones that may: each goes by what the last step left where there is no editor. </summary>
    private static readonly string[] KnowWithout = ["LinkEngine.LeanMostFor", "LinkEngine.OwnFrame", "LinkEngine.FootFinds", "LinkEngine.LegThrough", "LinkEngine.LegToWorld", "LinkEngine.LegsWith", "LinkEngine.FeetAim", "LinkEngine.HandWidth"];

    /// <summary> Returns the methods that ask for an editor and can be come to without the deformer's frame, each with who calls it; and how many ask at all. </summary>
    public static (string[] Outside, int All) Asks()
    {
        var types = typeof(Plugin).Assembly.GetTypes().Where(type => type.FullName is { } name && (name.StartsWith("Entwine.", StringComparison.Ordinal))
            && !name.StartsWith("Entwine.Preview", StringComparison.Ordinal) && !name.StartsWith("Entwine.Tests", StringComparison.Ordinal)).ToArray();
        var stands = new Dictionary<MethodBase, List<MethodBase>>();
        foreach (var type in types)
        {
            foreach (var method in type.GetMethods(All).Where(method => method.IsVirtual && method.GetBaseDefinition() != method))
                Add(stands, method.GetBaseDefinition(), method);
            foreach (var face in type.IsInterface || type.IsGenericTypeDefinition ? [] : type.GetInterfaces().Where(face => face.Assembly == type.Assembly))
            {
                var map = type.GetInterfaceMap(face);
                for (var k = 0; k < map.InterfaceMethods.Length; k++)
                    Add(stands, map.InterfaceMethods[k], map.TargetMethods[k]);
            }
        }

        var (calls, asks) = (new Dictionary<MethodBase, List<MethodBase>>(), new HashSet<MethodBase>());
        foreach (var method in types.SelectMany(type => type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All))))
        {
            if (method.GetCustomAttribute<StateMachineAttribute>() is { } machine)
                Add(calls, method, machine.StateMachineType.GetMethod("MoveNext", All)!);
            foreach (var (code, member) in Uses(method))
            {
                if (member is FieldInfo { Name: nameof(Member.Editor) } field && field.DeclaringType == typeof(Member) && code != OpCodes.Stfld)
                    asks.Add(method);
                if (member is not MethodBase called)
                    continue;

                Add(calls, method, Plain(called));
                foreach (var one in stands.GetValueOrDefault(Plain(called)) ?? [])
                    Add(calls, method, one);
            }
        }

        // From what the game and Dalamud call: the plugin's own methods and every window's, but not into the deformer's frame.
        var (seen, left) = (new Dictionary<MethodBase, MethodBase?>(), new Queue<MethodBase>());
        foreach (var root in types.SelectMany(type => type.GetMethods(All)).Where(method => method.DeclaringType == typeof(Plugin) || (method.IsVirtual && typeof(Dalamud.Interface.Windowing.Window).IsAssignableFrom(method.DeclaringType))))
        {
            if (seen.TryAdd(root, null))
                left.Enqueue(root);
        }

        while (left.TryDequeue(out var at))
        {
            foreach (var to in calls.GetValueOrDefault(at) ?? [])
            {
                if (!(to.DeclaringType == typeof(Deformer) && to.Name == nameof(Deformer.Run)) && seen.TryAdd(to, at))
                    left.Enqueue(to);
            }
        }

        return (asks.Where(seen.ContainsKey).Select(method => (Name: Name(method), By: seen[method])).Where(found => !KnowWithout.Contains(found.Name))
            .Select(found => found.By != null ? $"{found.Name} (from {Name(found.By)})" : found.Name).Order(StringComparer.Ordinal).ToArray(), asks.Count);
    }

    private static string Name(MethodBase method) => $"{method.DeclaringType?.Name}.{method.Name}";

    private static void Add(Dictionary<MethodBase, List<MethodBase>> to, MethodBase key, MethodBase value) => (to.TryGetValue(key, out var list) ? list : to[key] = []).Add(value);

    /// <summary> A method as it is written, not as it is used with some type. </summary>
    private static MethodBase Plain(MethodBase method)
    {
        if (method is MethodInfo { IsGenericMethod: true, IsGenericMethodDefinition: false } made)
            method = made.GetGenericMethodDefinition();
        return method.DeclaringType is { IsGenericType: true, IsGenericTypeDefinition: false } type ? type.Module.ResolveMethod(method.MetadataToken)! : method;
    }

    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => (OpCode)field.GetValue(null)!).ToDictionary(code => code.Value);

    /// <summary> Every method and field a method's code names, and what it does with it. A lambda counts as called where it is made. </summary>
    private static IEnumerable<(OpCode Code, MemberInfo Member)> Uses(MethodBase method)
    {
        if (method.IsAbstract || method.GetMethodBody()?.GetILAsByteArray() is not { } il)
            yield break;

        var (typeArgs, methodArgs) = (method.DeclaringType is { IsGenericType: true } type ? type.GetGenericArguments() : null, method.IsGenericMethod ? method.GetGenericArguments() : null);
        for (var at = 0; at < il.Length;)
        {
            var code = Codes[il[at] == 0xFE ? (short)(0xFE00 | il[++at]) : il[at]];
            at++;
            if (code.OperandType is OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineTok)
                yield return (code, method.Module.ResolveMember(BitConverter.ToInt32(il, at), typeArgs, methodArgs)!);

            at += code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, at),
                _ => 4,
            };
        }
    }
}
