$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$dll = Join-Path $repo 'WukongGuard.Overlay\bin\Release\net8.0-windows\WukongGuard.Overlay.dll'
if (-not (Test-Path -LiteralPath $dll)) { throw 'Build the Overlay first.' }
. (Join-Path $repo 'tools\dev-env.ps1')
$dotnet = Get-RegretPillDotnet $repo
$leaseFile = Join-Path $env:LOCALAPPDATA 'RegretPill\games\black-myth-wukong\active-session.txt'
$lease = @(Get-Content -LiteralPath $leaseFile -ErrorAction SilentlyContinue)
if ($lease.Count -ne 3 -or $lease[0] -ne 'armed') { throw 'Start a Wukong protection session first.' }
$process = Start-Process -FilePath $dotnet -ArgumentList @('"' + $dll + '"') -WindowStyle Hidden -PassThru
Write-Output "WukongGuard Overlay launched (PID $($process.Id)). If the game is not running, start it through Steam."
