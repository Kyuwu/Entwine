// ImGui as Dalamud builds it (external/CMakeLists.txt there), in one piece, for the browser. The sources come from setup.ps1.
#define IMGUI_USER_CONFIG "../cimgui_user.h"
#define IMGUI_DISABLE_OBSOLETE_FUNCTIONS 1
#define IMGUI_DISABLE_DEMO_WINDOWS
#define IMGUI_DISABLE_DEBUG_TOOLS
// 64 bits, as the bindings have it: a pointer is only 32 here.
#define ImTextureID unsigned long long
#include "../.tools/imgui/imgui.cpp"
#include "../.tools/imgui/imgui_demo.cpp"
#include "../.tools/imgui/imgui_draw.cpp"
#include "../.tools/imgui/imgui_tables.cpp"
#include "../.tools/imgui/imgui_widgets.cpp"

// Pieces of the demo and the debug windows the bindings still ask for.
bool ImGui::ShowStyleSelector(const char*) { return false; }
void ImGui::ShowFontSelector(const char*) {}
void ImGui::DebugTextEncoding(const char*) {}
void ImGui::DebugNodeDockNode(ImGuiDockNode*, const char*) {}
void ImGui::DebugNodeFontGlyph(ImFont*, const ImFontGlyph*) {}
void ImGui::DebugNodeWindowsListByBeginStackParent(ImGuiWindow**, int, ImGuiWindow*) {}
void ImGui::DebugRenderViewportThumbnail(ImDrawList*, ImGuiViewportP*, const ImRect&) {}

#include "../.tools/cimgui.cpp"
#include "../.tools/table.cpp"
