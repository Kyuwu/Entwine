// Compiles the shaders of the pictures with real bodies (Entwine/Portraits/Shaders/body.hlsl) into the files the plugin carries, with the compiler that comes with Windows.
// From the repo's folder: dotnet run tools/shaders.cs
#:property AllowUnsafeBlocks=true
#:property PublishAot=false
using System.Runtime.InteropServices;
using System.Text;

const string folder = "Entwine/Portraits/Shaders/";
var source = Encoding.UTF8.GetBytes(File.ReadAllText(folder + "body.hlsl"));
foreach (var (entry, kind, name) in new[] { ("BodyVS", "vs_5_0", "body-corners"), ("BodyPS", "ps_5_0", "body-paint"), ("WholeVS", "vs_5_0", "whole-corners"), ("WholePS", "ps_5_0", "whole-paint") })
{
    const uint strict = 1 << 11, best = 1 << 15, noDebugNorReflection = 3;
    var result = D3DCompile(source, source.Length, "body.hlsl", 0, 0, entry, kind, strict | best, 0, out var code, out var said);
    if (said != 0)
        Console.WriteLine($"{name}: {Encoding.ASCII.GetString(Bytes(said)).TrimEnd('\0', '\n')}");
    if (result < 0)
        return 1;
    Marshal.ThrowExceptionForHR(D3DStripShader(Bytes(code), Bytes(code).Length, noDebugNorReflection, out var small));
    File.WriteAllBytes($"{folder}{name}.cso", Bytes(small));
    Console.WriteLine($"{name}: {Bytes(small).Length} bytes");
}

return 0;

// What the compiler hands out is a blob: after the three of every COM object, where its bytes are and how many.
static unsafe byte[] Bytes(nint blob)
{
    var table = *(nint**)blob;
    return new ReadOnlySpan<byte>(((delegate* unmanaged<nint, void*>)table[3])(blob), (int)((delegate* unmanaged<nint, nuint>)table[4])(blob)).ToArray();
}

[DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)]
static extern int D3DCompile(byte[] source, nint length, string name, nint defines, nint include, string entry, string target, uint flags, uint effects, out nint code, out nint errors);

[DllImport("d3dcompiler_47.dll")]
static extern int D3DStripShader(byte[] code, nint length, uint flags, out nint stripped);
