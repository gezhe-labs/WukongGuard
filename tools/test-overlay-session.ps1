param([string]$Dotnet = '')

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
. (Join-Path $PSScriptRoot 'dev-env.ps1')
if (-not $Dotnet) { $Dotnet = Get-RegretPillDotnet $repo }
$overlay = Join-Path $repo 'WukongGuard.Overlay\bin\Release\net8.0-windows\WukongGuard.Overlay.dll'
if (-not (Test-Path -LiteralPath $overlay)) { throw 'Build Overlay in Release first.' }
$root = Join-Path $repo ('.artifacts\overlay-session-' + [Guid]::NewGuid().ToString('N'))
$profile = Join-Path $root 'games\phantom-blade-zero'
New-Item -ItemType Directory -Path $profile -Force | Out-Null
$sessionId = [Guid]::NewGuid().ToString('N')
$leasePath = Join-Path $profile 'active-session.txt'
Set-Content -LiteralPath $leasePath -Value @('armed', 'phantom-blade-zero', $sessionId) -Encoding Ascii
$pipeName = 'RegretPill.overlay.phantom-blade-zero.' + $sessionId
$arguments = @(('"' + $overlay + '"'), '--game-id', 'phantom-blade-zero', '--data-root', ('"' + $root + '"'), '--managed-session')
$process = Start-Process -FilePath $Dotnet -ArgumentList $arguments -PassThru -WindowStyle Hidden `
    -RedirectStandardOutput (Join-Path $root 'stdout.txt') -RedirectStandardError (Join-Path $root 'stderr.txt')

function Send-Overlay([string]$GameId, [string]$Token, [string]$Command) {
    $client = [IO.Pipes.NamedPipeClientStream]::new('.', $pipeName, [IO.Pipes.PipeDirection]::InOut)
    try {
        $client.Connect(5000)
        $writer = [IO.StreamWriter]::new($client, [Text.UTF8Encoding]::new($false), 1024, $true)
        $reader = [IO.StreamReader]::new($client, [Text.Encoding]::UTF8, $false, 1024, $true)
        try {
            $writer.WriteLine('RP1|' + $GameId + '|' + $Token + '|' + $Command)
            $writer.Flush()
            $reply = $reader.ReadLineAsync()
            if (-not $reply.Wait(3000)) { throw 'Overlay reply timed out.' }
            return $reply.Result
        }
        finally {
            $reader.Dispose()
            try { $writer.Dispose() } catch [IO.IOException] { } # A rejected message closes the pipe without ACK.
        }
    }
    finally { $client.Dispose() }
}
function Encode-Text([string]$Text) { return [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($Text)) }
function Assert-Check([bool]$Valid, [string]$Name) {
    if (-not $Valid) { throw $Name }
    Write-Output ('PASS: ' + $Name)
}

try {
    Start-Sleep -Milliseconds 500
    $foreign = Send-Overlay 'black-myth-wukong' $sessionId ('STATUS|' + (Encode-Text 'foreign'))
    Assert-Check ($foreign -ne 'ACK') 'foreign game rejected'
    $stale = Send-Overlay 'phantom-blade-zero' ([Guid]::NewGuid().ToString('N')) ('STATUS|' + (Encode-Text 'stale'))
    Assert-Check ($stale -ne 'ACK') 'foreign session rejected'
    Assert-Check (-not (Test-Path -LiteralPath (Join-Path $profile 'runtime-status.txt'))) 'rejected messages do not write status'
    $valid = Send-Overlay 'phantom-blade-zero' $sessionId ('STATUS|' + (Encode-Text 'fixture connected'))
    $status = Get-Content -LiteralPath (Join-Path $profile 'runtime-status.txt') -Raw
    Assert-Check ($valid -eq 'ACK' -and $status.Contains('|' + $sessionId + '|fixture connected')) 'current session status acknowledged and tagged'
    $levels = @('模拟提醒：非真实游戏状态。', '一级提示', '二级提示', '三级提示') | ForEach-Object { Encode-Text $_ }
    $preview = Send-Overlay 'phantom-blade-zero' $sessionId ('SHOW2|preview|' + (Encode-Text 'synthetic-demo') + '|' + ($levels -join '|'))
    Assert-Check ($preview -eq 'ACK' -and -not (Test-Path -LiteralPath (Join-Path $profile 'history.jsonl'))) 'synthetic preview excluded from saved history'
    $hidden = Send-Overlay 'phantom-blade-zero' $sessionId ('SHOW2|hidden_area|' + (Encode-Text 'independent-id') + '|' + ($levels -join '|'))
    $record = Get-Content -LiteralPath (Join-Path $profile 'history.jsonl') | ConvertFrom-Json
    Assert-Check ($hidden -eq 'ACK' -and $record.GameId -eq 'phantom-blade-zero' -and $record.Category -eq 'hidden_area') 'game and category persist without ID prefix conventions'
    $clear = Send-Overlay 'phantom-blade-zero' $sessionId 'CLEAR_SESSION'
    Assert-Check ($clear -eq 'ACK') 'session queue can be cleared'
    Remove-Item -LiteralPath $leasePath -Force
    Assert-Check ($process.WaitForExit(8000) -and $process.ExitCode -eq 0) 'revoked lease closes the development overlay'
    Write-Output "Overlay artifacts: $root"
}
finally {
    if (-not $process.HasExited) { Stop-Process -Id $process.Id -ErrorAction SilentlyContinue }
    $process.Dispose()
}
