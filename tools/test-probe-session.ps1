param([string]$Dotnet = '', [switch]$WithOverlay)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
. (Join-Path $PSScriptRoot 'dev-env.ps1')
if (-not $Dotnet) { $Dotnet = Get-RegretPillDotnet $repo }
$hostDll = Join-Path $repo 'RegretPill.ProbeHost\bin\Release\net8.0\RegretPill.ProbeHost.dll'
if (-not (Test-Path -LiteralPath $hostDll)) { throw 'Build ProbeHost in Release first.' }
$overlayDll = Join-Path $repo 'WukongGuard.Overlay\bin\Release\net8.0-windows\WukongGuard.Overlay.dll'
if ($WithOverlay -and -not (Test-Path -LiteralPath $overlayDll)) { throw 'Build Overlay in Release first.' }
$root = Join-Path $repo ('.artifacts\probe-session-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root -Force | Out-Null
$stdout = Join-Path $root 'stdout.txt'
$stderr = Join-Path $root 'stderr.txt'
$rules = Join-Path $repo 'fixtures\ue4ss-demo.rules.json'
$arguments = @(('"' + $hostDll + '"'), 'listen', '--game-id', 'phantom-blade-zero',
    '--allow-unverified', '--data-root', ('"' + $root + '"'), '--rules', ('"' + $rules + '"'),
    '--duration-seconds', '5')
if ($WithOverlay) { $arguments += '--overlay' }
$overlayProcess = $null
$process = Start-Process -FilePath $Dotnet -ArgumentList $arguments -PassThru -WindowStyle Hidden `
    -RedirectStandardOutput $stdout -RedirectStandardError $stderr
try {
    $profile = Join-Path $root 'games\phantom-blade-zero'
    $lease = Join-Path $profile 'active-session.txt'
    $ready = $false
    for ($attempt = 0; $attempt -lt 40; $attempt++) {
        if (Test-Path -LiteralPath (Join-Path $profile 'sessions')) {
            $session = Get-ChildItem -LiteralPath (Join-Path $profile 'sessions') -Directory | Select-Object -First 1
            if ($session -and (Test-Path -LiteralPath (Join-Path $session.FullName 'ue4ss-session.lua'))) { $ready = $true; break }
        }
        if ($process.HasExited) { break }
        Start-Sleep -Milliseconds 100
    }
    if (-not $ready) { throw ('Host did not become ready: ' + (Get-Content -LiteralPath $stderr -Raw)) }
    if ($WithOverlay) {
        $overlayArguments = @(('"' + $overlayDll + '"'), '--game-id', 'phantom-blade-zero',
            '--data-root', ('"' + $root + '"'), '--managed-session')
        $overlayProcess = Start-Process -FilePath $Dotnet -ArgumentList $overlayArguments -PassThru -WindowStyle Hidden
    }
    & $Dotnet $hostDll emit-fixture --game-id phantom-blade-zero --data-root $root
    if ($LASTEXITCODE -ne 0) { throw 'Fixture emission failed.' }
    if (-not $process.WaitForExit(10000)) { throw 'Host did not stop after its deadline.' }
    if ($process.ExitCode -ne 0) { throw ('Host failed: ' + (Get-Content -LiteralPath $stderr -Raw)) }
    if (Test-Path -LiteralPath $lease) { throw 'Host left an active lease.' }
    $frames = @(Get-Content -LiteralPath (Join-Path $session.FullName 'trace.jsonl') | ForEach-Object { $_ | ConvertFrom-Json })
    if ($frames.Count -ne 3) { throw "Expected 3 frames, got $($frames.Count)." }
    $expected = @('suppression_unknown', 'matched', 'already_completed')
    for ($index = 0; $index -lt 3; $index++) {
        if ($frames[$index].decisions[0].reason -ne $expected[$index] -or -not $frames[$index].frame.isSynthetic) {
            throw "Unexpected decision/source at frame $index."
        }
    }
    if (@(Get-ChildItem -LiteralPath (Join-Path $session.FullName 'inbox') -File).Count -ne 0) { throw 'Committed frames were not consumed.' }
    if ($WithOverlay) {
        if ((Get-Content -LiteralPath $stderr -Raw)) { throw ('Overlay delivery failed: ' + (Get-Content -LiteralPath $stderr -Raw)) }
        if (Test-Path -LiteralPath (Join-Path $profile 'history.jsonl')) { throw 'Synthetic overlay delivery wrote saved history.' }
        if (-not $overlayProcess.WaitForExit(8000) -or $overlayProcess.ExitCode -ne 0) { throw 'Overlay did not exit after host revoked its lease.' }
        Write-Output 'PASS: C# host to overlay ACK, preview excluded from history, overlay lease cleanup'
    }
    Write-Output 'PASS: live file bridge, 3 decisions, synthetic source, drained inbox, lease cleanup'
    Write-Output "Session artifacts: $root"
}
finally {
    if (-not $process.HasExited) { Stop-Process -Id $process.Id -ErrorAction SilentlyContinue }
    $process.Dispose()
    if ($overlayProcess) {
        if (-not $overlayProcess.HasExited) { Stop-Process -Id $overlayProcess.Id -ErrorAction SilentlyContinue }
        $overlayProcess.Dispose()
    }
}
