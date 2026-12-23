# Once, before publish.ps1: what the live preview is built with. Needs git, python and the .NET 10 SDK.
#
# 1. A copy of the .NET SDK of its own with Microsoft's WebAssembly build tools, in ~\.dotnet-wasm (about 2 GB).
#    Apart from the SDK in Program Files, so nothing of that changes and no administrator is needed.
# 2. ImGui as Dalamud builds it, and Dalamud's bindings for it, at the version of the Dalamud installed here, in .tools.
# 3. The glue between the two (imgui.py), and the two fonts (fonts.py).
$ErrorActionPreference = 'Stop'
$version = '10.0.103'
$runtime = '10.0.3'

$from = Join-Path $env:ProgramFiles 'dotnet'
$sdk = Join-Path $HOME '.dotnet-wasm'
if (-not (Test-Path (Join-Path $sdk 'packs\Microsoft.NET.Runtime.WebAssembly.Sdk'))) {
    foreach ($part in "sdk\$version", 'sdk-manifests\10.0.100', 'host', "shared\Microsoft.NETCore.App\$runtime", "shared\Microsoft.AspNetCore.App\$runtime", "packs\Microsoft.NETCore.App.Ref\$runtime") {
        if (-not (Test-Path (Join-Path $from $part))) { throw "The .NET SDK $version is not in $from (no $part)." }
        robocopy (Join-Path $from $part) (Join-Path $sdk $part) /E /NFL /NDL /NJH /NJS /NP | Out-Null
    }
    Copy-Item (Join-Path $from 'dotnet.exe') $sdk
    $env:DOTNET_ROOT = $sdk
    & (Join-Path $sdk 'dotnet.exe') workload install wasm-tools --skip-manifest-update
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

$installed = (Get-Item (Join-Path $env:APPDATA 'XIVLauncher\addon\Hooks\dev\Dalamud.dll')).VersionInfo.ProductVersion
$commit = $installed.Split('+')[1]
$tools = Join-Path $PSScriptRoot '.tools'
$source = Join-Path $tools 'dalamud'
if (Test-Path $source) { Remove-Item $source -Recurse -Force }
New-Item -ItemType Directory -Force $source | Out-Null
git -C $source init -q
git -C $source remote add origin https://github.com/goatcorp/Dalamud.git
git -C $source sparse-checkout set imgui lib Dalamud/Interface/FontAwesome
git -C $source fetch -q --depth 1 --filter=blob:none origin $commit
git -C $source checkout -q FETCH_HEAD
git -C $source submodule update -q --init --recursive --depth 1 lib/cimgui
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$imgui = Join-Path $source 'lib\cimgui'
$bindings = Join-Path $source 'imgui\Dalamud.Bindings.ImGui'
foreach ($folder in 'imgui', 'bindings') {
    $old = Join-Path $tools $folder
    if (Test-Path $old) { Remove-Item $old -Recurse -Force }
    New-Item -ItemType Directory -Force $old | Out-Null
}
Copy-Item "$imgui\imgui\*" (Join-Path $tools 'imgui') -Include *.cpp, *.h, LICENSE.txt
Copy-Item "$imgui\cimgui.cpp", "$imgui\cimgui.h", "$imgui\cimgui_user.h" $tools
Copy-Item "$bindings\Custom", "$bindings\Generated", "$bindings\*.cs" (Join-Path $tools 'bindings') -Recurse
Remove-Item "$tools\bindings\Generated\Functions", "$tools\bindings\Generated\Structs" -Recurse
Remove-Item "$tools\bindings\ImGui.cs"   # ImGui\BuiltIn.cs is in its place

python (Join-Path $PSScriptRoot 'imgui.py')
python (Join-Path $PSScriptRoot 'fonts.py')
"Ready, for Dalamud $installed. Now: publish.ps1"
