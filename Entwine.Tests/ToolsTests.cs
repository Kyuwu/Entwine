using System.Collections.Generic;
using System.Numerics;
using Entwine.Intimate;
using Entwine.Windows;

namespace Entwine.Tests;

/// <summary>
/// Who Sync and Line up act on, with and without intimate mode (ToolsWho.Pick), and the words and the one view the
/// menu and the Touch card draw them from. Mira Sol, Mira Vale, Brio Two and Lina (a companion) stand round the user.
/// </summary>
internal static class ToolsTests
{
    public static void Run(T t)
    {
        Who(t);
        Words(t);
        OneView(t);
    }

    private static readonly Vector3 Own = new(10f, 0f, 10f);

    private static List<ToolCandidate> Around() =>
    [
        new("Mira Sol", Own + new Vector3(2.5f, 0f, 0f), false),
        new("Mira Vale", Own + new Vector3(0f, 0f, 8f), false),
        new("Brio Two", Own + new Vector3(1.2f, 0f, 1.2f), false),
        new("Lina", Own + new Vector3(-0.8f, 0f, 0f), true),
    ];

    private static void Who(T t)
    {
        var around = Around();
        var nearest = ToolsWho.Pick(around, Own, string.Empty, null, null);
        t.Check($"who: on the user's own card, the nearest within 3 m, a companion counting ({nearest.Name} at {nearest.Distance:F2} m)",
            nearest is { Name: "Lina", Companion: true, Here: true } && nearest.Distance < 0.81f);

        around.RemoveAt(3);
        around.RemoveAt(2);
        var farther = ToolsWho.Pick(around, Own, string.Empty, null, null);
        around.RemoveAt(0);
        var none = ToolsWho.Pick(around, Own, string.Empty, null, null);
        t.Check($"who: then the next nearest within 3 m ({farther.Name}); nobody beyond 3 m, and nobody while the user is not drawn",
            farther.Name == "Mira Sol" && none.IsNobody && ToolsWho.Pick(Around(), null, string.Empty, null, null).IsNobody);

        var withMode = ToolsWho.Pick(Around(), Own, "Mira Vale", null, null);
        var gone = ToolsWho.Pick(Around(), Own, "Aria Vale", null, null);
        t.Check("who: with intimate mode on, the one it is on with, however far; one not drawn is named but not here",
            withMode is { Name: "Mira Vale", Here: true } && gone is { Name: "Aria Vale", Here: false } && !gone.IsNobody);

        var card = ToolsWho.Pick(Around(), Own, "Mira Vale", "Brio Two", null);
        var cardGone = ToolsWho.Pick(Around(), Own, string.Empty, "Aria Vale", null);
        t.Check("who: on another character's card, that character, with or without intimate mode", card is { Name: "Brio Two", Here: true } && cardGone is { Name: "Aria Vale", Here: false });

        var whole = ToolsWho.Pick(Around(), Own, string.Empty, null, "mira vale");
        var first = ToolsWho.Pick(Around(), Own, string.Empty, null, "MIRA");
        var start = ToolsWho.Pick(Around(), Own, string.Empty, null, "Bri");
        var unknown = ToolsWho.Pick(Around(), Own, string.Empty, null, "Zed");
        t.Check($"who: a typed name: the whole name in any case ({whole.Name}), else the first name, nearest of two ({first.Name}), else its start ({start.Name}); an unknown one is nobody",
            whole.Name == "Mira Vale" && first.Name == "Mira Sol" && start.Name == "Brio Two" && unknown.IsNobody);

        t.Check("who: the words for nobody", ToolsWho.NobodyWords(null) == "Nobody within 3 m." && ToolsWho.NobodyWords("Zed") == "Zed is not here.");
    }

    private static void Words(T t)
    {
        var said = new[]
        {
            ToolsView.NoteFor(IntimateMove.Synced, IntimateBy.You, "Mira Sol"),
            ToolsView.NoteFor(IntimateMove.Synced, IntimateBy.Them, "Mira Sol"),
            ToolsView.NoteFor(IntimateMove.LinedUp, IntimateBy.You, "Mira Sol"),
            ToolsView.NoteFor(IntimateMove.LinedUp, IntimateBy.Them, "Mira Sol"),
            ToolsView.NoteFor(IntimateMove.LetGo, IntimateBy.Nobody, "Mira Sol", "you moved"),
            ToolsView.NoteFor(IntimateMove.LetGo, IntimateBy.Them, "Mira Sol"),
        };
        t.Check($"words: {string.Join(" / ", said)}",
            said is ["Animations synced.", "Mira synced the animations.", "Lined up.", "Mira lined you up.", "Let go: you moved.", "Mira let go."]);

        var view = new ToolsView();
        var nobody = view.Status();
        view.Partner = "Mira Sol";
        var with = view.Status();
        view.SyncLit = true;
        var synced = view.Status();
        view.LineUp.On = true;
        var lined = view.Status();
        t.Check($"words: the Touch card's status: {nobody} / {with} / {synced} / {lined}",
            nobody == "nobody close" && with == "with Mira" && synced == "synced with Mira" && lined == "lined up with Mira");

        var reach = new LineUpView();
        var notDrawn = reach.Reach();
        reach.May = true;
        var maybe = reach.Reach();
        reach.Alone = true;
        var alone = reach.Reach();
        (reach.Alone, reach.Both) = (false, true);
        t.Check($"words: the reach words: {notDrawn} / {maybe} / {alone} / {reach.Reach()}",
            notDrawn == "Both need to be drawn" && maybe.Length == 0 && alone == "Only your screen" && reach.Reach() == "Both screens");
    }

    private static void OneView(T t)
    {
        // The menu draws the partner's own view: what is set on one shows on the other.
        var tools = new ToolsView();
        var menu = new IntimateView { Tools = tools };
        var synced = 0;
        tools.MaySync = true;
        tools.SyncTip = ToolsView.SyncWords;
        tools.Sync = () => synced++;
        tools.LineUp.On = true;
        menu.NudgesOpen = false;
        menu.ToolNote = "Lined up.";
        menu.ToolNoteFresh = true;
        menu.PressNumber = 3;
        menu.Sync?.Invoke();
        t.Check("one view: the menu's Sync and Line up fields are the partner's view itself, both ways",
            menu.MaySync && menu.SyncTip == tools.SyncTip && menu.LineUp.On && ReferenceEquals(menu.LineUp, tools.LineUp) && synced == 1
            && !tools.NudgesOpen && tools.ToolNote == "Lined up." && tools.ToolNoteFresh && tools.PressNumber == 3);
    }
}
