param([string]$GameRoot = '')

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'find-game.ps1')
$game = Find-WukongGameRoot $GameRoot
$mod = Join-Path $game 'b1\Binaries\Win64\CSharpLoader\Mods\WukongGuard'
$source = Join-Path $mod 'WukongGuard.mod-disabled'
$active = Join-Path $mod 'WukongGuard.dll'
if (-not (Test-Path -LiteralPath $source)) { throw 'Install WukongGuard first.' }
if (Get-Process -Name 'b1-Win64-Shipping' -ErrorAction SilentlyContinue) {
    throw 'Close the game before starting a WukongGuard session.'
}
$sessionDir = Join-Path $env:LOCALAPPDATA 'RegretPill\games\black-myth-wukong'
$sessionFile = Join-Path $sessionDir 'active-session.txt'
New-Item -ItemType Directory -Path $sessionDir -Force | Out-Null
$sessionId = [Guid]::NewGuid().ToString('N')
$mutation = [Threading.Mutex]::new($false, 'Local\RegretPillSessionMutation')
function Invoke-SessionMutation([scriptblock]$Action) {
    $held = $false
    try {
        try { $held = $mutation.WaitOne(5000) }
        catch [Threading.AbandonedMutexException] { $held = $true }
        if (-not $held) { throw 'Another session operation is in progress.' }
        & $Action
    }
    finally { if ($held) { $mutation.ReleaseMutex() } }
}
Invoke-SessionMutation {
    if (Test-Path -LiteralPath $sessionFile) { throw 'A launcher session exists; stop it before starting a script session.' }
    Set-Content -LiteralPath $sessionFile -Value @('armed', 'black-myth-wukong', $sessionId) -Encoding Ascii
    try { Copy-Item -LiteralPath $source -Destination $active -Force }
    catch { Remove-Item -LiteralPath $sessionFile -ErrorAction SilentlyContinue; throw }
}
Write-Output 'WukongGuard armed for one game session. Keep this window open and start the game through Steam.'
try {
    $seen = $false
    while ($true) {
        Start-Sleep -Seconds 1
        Invoke-SessionMutation {
            $lease = @(Get-Content -LiteralPath $sessionFile -ErrorAction SilentlyContinue)
            if ($lease.Count -ne 3 -or $lease[2] -ne $sessionId) { throw 'Session was revoked or replaced.' }
            [IO.File]::SetLastWriteTimeUtc($sessionFile, [DateTime]::UtcNow)
        }
        $running = [bool](Get-Process -Name 'b1-Win64-Shipping' -ErrorAction SilentlyContinue)
        if ($running) { $seen = $true }
        elseif ($seen) { break }
    }
}
finally {
    Invoke-SessionMutation {
        $lease = @(Get-Content -LiteralPath $sessionFile -ErrorAction SilentlyContinue)
        if ($lease.Count -eq 3 -and $lease[2] -eq $sessionId) {
            Remove-Item -LiteralPath $sessionFile -Force -ErrorAction SilentlyContinue
            if (-not (Get-Process -Name 'b1-Win64-Shipping' -ErrorAction SilentlyContinue)) {
                Remove-Item -LiteralPath $active -Force -ErrorAction SilentlyContinue
            }
            Write-Output 'Session ended. WukongGuard disabled.'
        }
    }
    $mutation.Dispose()
}
