# Only for client-only releases. Never package the fixture or a game assembly.
function Get-Rc5Module([string]$Stage) {
    $fixture = Join-Path $Stage 'rc5-fixture'
    $bin = Join-Path $fixture 'b1\Binaries\Win64'
    $loader = Join-Path $bin 'CSharpLoader'
    New-Item -ItemType Directory -Path $loader -Force | Out-Null
    $previous = Join-Path $Stage 'RegretPill-0.5.0-rc5.exe'
    Invoke-WebRequest -Uri 'https://github.com/gezhe-labs/WukongGuard/releases/download/v0.5.0-rc5/RegretPill-0.5.0-rc5.exe' -OutFile $previous
    if ((Get-FileHash $previous -Algorithm SHA256).Hash -ne '8bb1a38234d87dd43614aa8942fbd971e2c007d42c960e5adf8852f342789458') {
        throw 'Unexpected RC5 installer hash.'
    }
    foreach ($file in @('b1-Win64-Shipping.exe','version.dll','CSharpLoader\CSharpModBase.dll')) {
        Set-Content -LiteralPath (Join-Path $bin $file) -Value 'fixture'
    }
    Set-Content -LiteralPath (Join-Path $loader 'b1cs.ini') -Value '[Settings]'
    $result = Start-Process -FilePath $previous -ArgumentList @('--smoke-install','--game-root',('"' + $fixture + '"')) -PassThru -Wait
    if ($result.ExitCode -ne 0) { throw 'RC5 fixture install failed.' }
    $module = Join-Path $loader 'Mods\WukongGuard\WukongGuard.mod-disabled'
    if ((Get-FileHash $module).Hash -ne '89DBB2CC29CAF223E67B3CD1E7FA991AB99B941B9AF3E8DA2E24A57AB53940C5') {
        throw 'Unexpected game module hash.'
    }
    Write-Host "Verified RC5 payload. Game module SHA256: $((Get-FileHash $module).Hash)"
    return $module
}
