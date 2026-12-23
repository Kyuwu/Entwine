using Dalamud.Bindings.ImGui;
using Entwine.Deform;
using Entwine.Intimate;
using Entwine.Tests;
using Entwine.Windows;

namespace Entwine.WebPreview;

/// <summary> The intimate menu on its own, beside the page's words about it: the real window on the real flow of a round, kept going by the
/// offline tests' clock. There is nobody in it: no bodies, nothing in the scene. </summary>
internal sealed class Menu
{
    private readonly IntimateRun run;
    private readonly IntimateWindow window;
    private float owed;
    private double syncedAt = double.MinValue;

    public Menu()
    {
        run = new IntimateRun { PartnerName = Stage.Friend, Sockets = new PickSockets("Vagina", "Anus", SocketPick.Vagina, true, true) }.Begin();
        var tools = run.View.Tools;
        (tools.Partner, tools.Here, tools.MaySync, tools.SyncTip) = (Stage.Friend, true, true, ToolsView.SyncWords);
        tools.Sync = () =>
        {
            syncedAt = ImGui.GetTime();
            (tools.ToolNote, tools.ToolNoteFresh, tools.PressNumber) = ("Animations synced.", true, tools.PressNumber + 1);
        };
        var line = tools.LineUp;
        (line.May, line.Both, line.Partner) = (true, true, ToolsView.FirstName(Stage.Friend));
        window = new IntimateWindow(run.View, () => true);
    }

    public void Draw(float dt)
    {
        // The round goes on in steps of a sixtieth, whatever the page manages.
        for (owed += dt; owed >= 1f / 60f; owed -= 1f / 60f)
            run.Frame();
        run.View.Tools.SyncLit = ImGui.GetTime() - syncedAt < 2.0;

        // Ended with the cross, it begins anew.
        if (!run.View.Active)
            run.Begin();

        // In its own wine red and gold, while the other windows keep the everyday look.
        var look = Theme.Look;
        Theme.Snap(Palette.Intimate);
        Stage.Alone(window, null, ImGuiWindowFlags.None);
        Theme.Snap(look);
    }
}
