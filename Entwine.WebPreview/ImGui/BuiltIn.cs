#nullable disable

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text;
using HexaGen.Runtime;

namespace Dalamud.Bindings.ImGui
{
    public static class ImGuiConfig
    {
        public static bool AotStaticLink;
    }

    /// <summary> Dalamud's file of this name opens cimgui.dll. In a browser ImGui is part of the program, so its functions come from the list in there. </summary>
    public static unsafe partial class ImGui
    {
        [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(Shapes))]
        static ImGui() => InitApi(new BuiltIn());

        public static string GetLibraryName() => "cimgui";

        public const nint ImDrawCallbackResetRenderState = -8;
    }

    /// <summary> The functions built into the program, asked for in the order of the list (see imgui.py), which is the order the bindings ask in. </summary>
    internal sealed unsafe class BuiltIn : INativeContext
    {
        private int next;

        [DllImport("cimgui", EntryPoint = "entwine_imgui")]
        private static extern void* At(int index);

        [DllImport("cimgui", EntryPoint = "entwine_imgui_named")]
        private static extern int Named(int index, byte* name);

        public nint GetProcAddress(string procName)
        {
            fixed (byte* name = Encoding.UTF8.GetBytes(procName + '\0'))
            {
                if (Named(next, name) == 0)
                    throw new EntryPointNotFoundException(procName);
            }

            return (nint)At(next++);
        }

        public bool TryGetProcAddress(string procName, out nint procAddress) => (procAddress = GetProcAddress(procName)) != 0;

        public bool IsExtensionSupported(string extensionName) => false;

        public void Dispose()
        {
        }
    }
}
