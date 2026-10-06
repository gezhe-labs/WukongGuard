param([string]$PackageZip = '')

# Rebuild desktop UI against a complete game package, retaining its real Mod and runtime.
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath $PSScriptRoot).Path
. (Join-Path $repo 'tools\dev-env.ps1')
$taskDotnet = Get-RegretPillDotnet $repo
$version = Get-RegretPillVersion $repo
$env:NuGetAudit = 'false'
if (-not $PackageZip) {
    $latest = Get-ChildItem -LiteralPath (Join-Path $repo 'WukongGuard\dist') `
        -Filter ('WukongGuard-' + $version + '-*.zip') -File |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $latest) { throw 'Build the matching complete package with WukongGuard/release/build-package.ps1 first.' }
    $PackageZip = $latest.FullName
}
$PackageZip = (Resolve-Path -LiteralPath $PackageZip).Path
if ((Split-Path $PackageZip -Leaf) -notlike ('WukongGuard-' + $version + '-*.zip')) {
    throw 'The game package version must match the current source.'
}
$stage = Join-Path $repo ('.artifacts\ui-build-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage -Force | Out-Null
Expand-Archive -LiteralPath $PackageZip -DestinationPath (Join-Path $stage 'payload')
$package = @(Get-ChildItem -LiteralPath (Join-Path $stage 'payload') -Directory)
if ($package.Count -ne 1) { throw 'Expected one package root.' }
$payloadRoot = $package[0].FullName
foreach ($required in @('WukongGuard.dll', 'Overlay\Runtime\dotnet.exe', 'SHA256SUMS.txt')) {
    if (-not (Test-Path -LiteralPath (Join-Path $payloadRoot $required))) { throw "Incomplete package: $required" }
}
$overlayOut = Join-Path $stage 'overlay'
& $taskDotnet publish (Join-Path $repo 'WukongGuard.Overlay\WukongGuard.Overlay.csproj') `
    -c Release -r win-x64 --self-contained false -p:PublishSingleFile=false `
    -p:PublishTrimmed=false --ignore-failed-sources -o $overlayOut --nologo
if ($LASTEXITCODE -ne 0) { throw 'Overlay publish failed.' }
foreach ($name in @('WukongGuard.Overlay.exe', 'WukongGuard.Overlay.dll',
    'WukongGuard.Overlay.deps.json', 'WukongGuard.Overlay.runtimeconfig.json', 'RegretPill.Core.dll')) {
    Copy-Item -LiteralPath (Join-Path $overlayOut $name) -Destination (Join-Path $payloadRoot ('Overlay\' + $name)) -Force
}
$hashes = Get-ChildItem -LiteralPath $payloadRoot -File -Recurse | Where-Object { $_.Name -ne 'SHA256SUMS.txt' } | ForEach-Object {
    $relative = $_.FullName.Substring($payloadRoot.Length + 1)
    (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash + '  ' + $relative
}
$hashes | Set-Content -LiteralPath (Join-Path $payloadRoot 'SHA256SUMS.txt') -Encoding UTF8
$updatedZip = Join-Path $stage ((Split-Path $payloadRoot -Leaf) + '-ui.zip')
Compress-Archive -LiteralPath $payloadRoot -DestinationPath $updatedZip
& (Join-Path $repo 'WukongGuard.Installer\build.ps1') -PackageZip $updatedZip
