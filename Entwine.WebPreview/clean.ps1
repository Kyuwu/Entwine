# The build tools leave the folders they worked in inside what they make, and with those the name of whoever built it.
# This writes something of the same length over that name, puts the new checksums in dotnet.js, and stops if any is left.
param([Parameter(Mandatory)] [string] $Folder)
$ErrorActionPreference = 'Stop'
$name = Split-Path $HOME -Leaf
$instead = ('builder' + '_' * $name.Length).Substring(0, $name.Length)
$where = '(?<=[\\/]Users[\\/])' + [regex]::Escape($name) + '(?=[\\/])'
$bytewise = [Text.Encoding]::GetEncoding(28591)   # one letter a byte, there and back unchanged
$sha = [Security.Cryptography.SHA256]::Create()

$boot = Join-Path $Folder 'dotnet.js'
$list = $bytewise.GetString([IO.File]::ReadAllBytes($boot))
$new = @{}
foreach ($file in Get-ChildItem $Folder -File | Where-Object Name -ne 'dotnet.js') {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    $text = $bytewise.GetString($bytes)
    if (-not [regex]::IsMatch($text, $where, 'IgnoreCase')) { continue }

    $clean = $bytewise.GetBytes([regex]::Replace($text, $where, $instead, 'IgnoreCase'))
    $was = [Convert]::ToBase64String($sha.ComputeHash($bytes))

    # Scripts are loaded without a checksum; everything else has one.
    if (-not $list.Contains($was) -and $file.Extension -ne '.js') { throw "$($file.Name) is not in dotnet.js by its checksum." }
    $list = $list.Replace($was, [Convert]::ToBase64String($sha.ComputeHash($clean)))
    $new[$file.FullName] = $clean
}

# All is worked out: only now is anything written, so a stop above leaves the files as they were.
foreach ($path in $new.Keys) { [IO.File]::WriteAllBytes($path, $new[$path]) }

[IO.File]::WriteAllBytes($boot, $bytewise.GetBytes([regex]::Replace($list, $where, $instead, 'IgnoreCase')))
foreach ($file in Get-ChildItem $Folder -File) {
    if ($bytewise.GetString([IO.File]::ReadAllBytes($file.FullName)) -match [regex]::Escape("\$name\")) { throw "$($file.Name) still names $name." }
}
"$($new.Count) files cleaned of the builder's name"
