using System.Collections.Generic;
using Entwine.Companions;

namespace Entwine.Tests;

/// <summary> The chat commands for companions: what is read, and which companion a typed name means. </summary>
internal static class CompanionCommandTests
{
    public static void Run(T t)
    {
        bool Reads(string args, CompanionAsk ask, string name)
            => CompanionCommand.Read(args, out var got, out var typed) && got == ask && typed == name;

        t.Check("companion commands: summon, dismiss and companion are read with the name as typed, spaces and quotes aside",
            Reads("summon Mimi", CompanionAsk.Summon, "Mimi") && Reads("  DISMISS  \"Mimi Rose\" ", CompanionAsk.Dismiss, "Mimi Rose")
            && Reads("companion mi", CompanionAsk.Toggle, "mi") && Reads("summon", CompanionAsk.Summon, string.Empty));
        t.Check("companion commands: dismiss with no name means all of them",
            Reads("dismiss", CompanionAsk.DismissAll, string.Empty));
        t.Check("companion commands: other words are not theirs",
            !CompanionCommand.Read("sync Mimi", out _, out _) && !CompanionCommand.Read(string.Empty, out _, out _) && !CompanionCommand.Read("summoning", out _, out _));

        var all = new List<CompanionConfig> { new() { Name = "Mimi" }, new() { Name = "Mira" }, new() { Name = "Lulu" }, new() { Name = "Mi" } };
        string Picked(IReadOnlyList<CompanionConfig> from, string typed, out string problem) => CompanionCommand.Pick(from, typed, out problem)?.Name ?? string.Empty;

        t.Check("companion commands: a name picks its companion whatever the capitals, and a full name wins over one that starts the same",
            Picked(all, "lulu", out _) == "Lulu" && Picked(all, "MI", out _) == "Mi" && Picked(all, "mimi", out _) == "Mimi");
        t.Check("companion commands: the start of a name is enough where only one fits",
            Picked(all, "lu", out _) == "Lulu" && Picked(all, "mim", out _) == "Mimi");
        var none = Picked(all, "m", out var several);
        t.Check($"companion commands: where several fit none is picked and the line names them (\"{several}\")",
            none.Length == 0 && several.Contains("Mimi") && several.Contains("Mira") && !several.Contains("Lulu") && several.Contains("Type more"));
        Picked(all, "zed", out var unknown);
        t.Check($"companion commands: an unknown name says which there are (\"{unknown}\")", unknown.Contains("zed") && unknown.Contains("Lulu"));
        var only = Picked(new List<CompanionConfig> { new() { Name = "Solo" } }, string.Empty, out _);
        Picked(all, string.Empty, out var which);
        Picked(new List<CompanionConfig>(), "x", out var empty);
        t.Check($"companion commands: with no name the only companion is meant; with several it asks which (\"{which}\"); with none it says so (\"{empty}\")",
            only == "Solo" && which.StartsWith("Which one?") && empty.Contains("no companion"));

        bool Speed(string typed, float? want) => Entwine.Intimate.HandSpeed.Read(typed, out var got) ? want is { } w && System.MathF.Abs(got - w) < 1e-4f : want == null;
        t.Check("speed command: per cent with or without the sign, off for the game's own, and never outside 40 to 170 %",
            Speed("70", 0.7f) && Speed(" 120% ", 1.2f) && Speed("off", 1f) && Speed("5", 0.4f) && Speed("900", 1.7f) && Speed("fast", null) && Speed("", null) && Speed("NaN", null));
    }
}
