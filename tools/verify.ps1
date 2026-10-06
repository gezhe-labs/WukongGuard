param([string]$Python = '')

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
. (Join-Path $PSScriptRoot 'dev-env.ps1')
$taskDotnet = Get-RegretPillDotnet $repo
$env:NuGetAudit = 'false'
$artifacts = Join-Path $repo '.artifacts'
New-Item -ItemType Directory -Path $artifacts -Force | Out-Null

foreach ($project in @('RegretPill.Core.Tests', 'WukongGuard.Tests')) {
    & $taskDotnet run --project (Join-Path $repo $project) -c Release -p:NuGetAudit=false
    if ($LASTEXITCODE -ne 0) { throw "$project failed." }
}
& $taskDotnet build (Join-Path $repo 'RegretPill.ProbeHost') -c Release -p:NuGetAudit=false --nologo
if ($LASTEXITCODE -ne 0) { throw 'ProbeHost build failed.' }
$hostDll = Join-Path $repo 'RegretPill.ProbeHost\bin\Release\net8.0\RegretPill.ProbeHost.dll'
& $taskDotnet $hostDll replay --game-id phantom-blade-zero `
    --input (Join-Path $repo 'fixtures\ue4ss-demo.jsonl') --rules (Join-Path $repo 'fixtures\ue4ss-demo.rules.json') `
    --output (Join-Path $artifacts 'replay.jsonl')
if ($LASTEXITCODE -ne 0) { throw 'Replay failed.' }
& (Join-Path $PSScriptRoot 'test-probe-session.ps1') -Dotnet $taskDotnet
if ($Python) {
    $localLibraries = Join-Path $repo 'WukongStateProbe\.tools\python-libs'
    $originalPythonPath = $env:PYTHONPATH
    try {
        if (Test-Path -LiteralPath $localLibraries) { $env:PYTHONPATH = $localLibraries + [IO.Path]::PathSeparator + $env:PYTHONPATH }
        & $Python (Join-Path $PSScriptRoot 'test-ue4ss-probe.py') --frames-output (Join-Path $artifacts 'lua-frames.jsonl')
        if ($LASTEXITCODE -ne 0) { throw 'Lua probe checks failed; Python requires lupa.' }
        & $taskDotnet $hostDll replay --game-id phantom-blade-zero --input (Join-Path $artifacts 'lua-frames.jsonl') `
            --rules (Join-Path $repo 'games\phantom-blade-zero\rules.json') --output (Join-Path $artifacts 'lua-replay.jsonl')
        if ($LASTEXITCODE -ne 0) { throw 'Lua output did not pass the C# protocol.' }
    }
    finally { $env:PYTHONPATH = $originalPythonPath }
}
Write-Output 'PASS: development verification complete; real game compatibility remains unverified.'
