# Builds the live preview and puts it on the site: web/site/live/_framework is what the browser loads. Needs setup.ps1 once.
# Quiet on purpose, a few cores at low priority, as the game is often open on the same computer.
param([switch] $Fast)   # -Fast leaves out compiling ahead of time: a quick build for trying things, that runs a lot slower.
$ErrorActionPreference = 'Stop'
$self = Get-Process -Id $PID
$self.PriorityClass = 'BelowNormal'
$self.ProcessorAffinity = 0xF
$env:DOTNET_ROOT = Join-Path $HOME '.dotnet-wasm'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

$project = Join-Path $PSScriptRoot 'Entwine.WebPreview.csproj'
$built = Join-Path $PSScriptRoot 'bin\site'
$live = Join-Path $PSScriptRoot '..\web\site\live'

# An earlier build's files would be copied along with the new ones.
if (Test-Path $built) { Remove-Item $built -Recurse -Force }

$aot = if ($Fast) { 'false' } else { 'true' }
& "$env:DOTNET_ROOT\dotnet.exe" publish $project -c Release -o $built "-p:RunAOTCompilation=$aot" -m:1 -nodeReuse:false --disable-build-servers -v:q -nologo '-clp:ErrorsOnly;Summary'
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# The files have their content in their names, so the ones of an earlier build are taken away first.
$framework = Join-Path $live '_framework'
if (Test-Path $framework) { Get-ChildItem $framework -File -Include *.wasm, *.js -Recurse | Remove-Item }
New-Item -ItemType Directory -Force $framework | Out-Null
Copy-Item (Join-Path $built 'wwwroot\_framework\*') $framework -Include *.wasm, *.js
Copy-Item (Join-Path $PSScriptRoot 'fonts\*.otf') $live
& (Join-Path $PSScriptRoot 'clean.ps1') -Folder $framework
$size = (Get-ChildItem $framework -File | Measure-Object Length -Sum).Sum / 1MB
'{0} files, {1:F1} MB in {2}' -f (Get-ChildItem $framework -File).Count, $size, (Resolve-Path $framework)
