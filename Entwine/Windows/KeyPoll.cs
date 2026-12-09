using Dalamud.Bindings.ImGui;

namespace Entwine.Windows;

/// <summary> The keys of <see cref="Companions.CompanionWheel.KeyNames"/>, as ImGui sees the keyboard and the mouse: one place for every key that picks from that list. </summary>
internal static class KeyPoll
{
    /// <summary> Whether the key at this place in the list is held. 0, no key, never is. </summary>
    public static bool Down(int key)
    {
        var io = ImGui.GetIO();
        return key switch
        {
            1 => io.KeyAlt && ImGui.IsKeyDown(ImGuiKey.Q),
            2 => io.KeyAlt && ImGui.IsKeyDown(ImGuiKey.E),
            3 => io.KeyCtrl && ImGui.IsKeyDown(ImGuiKey.Q),
            4 => io.KeyCtrl && ImGui.IsKeyDown(ImGuiKey.E),
            5 => ImGui.IsMouseDown((ImGuiMouseButton)3),
            6 => ImGui.IsMouseDown((ImGuiMouseButton)4),
            _ => false,
        };
    }
}
