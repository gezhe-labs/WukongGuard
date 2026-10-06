# 本地 UI 开发构建：发布 Overlay → 制作模拟 payload → 发布 Installer EXE
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$dotnet = Join-Path $repo 'WukongStateProbe\.tools\dotnet\dotnet.exe'
$env:DOTNET_ROOT = Split-Path $dotnet
$env:DOTNET_CLI_HOME = Join-Path $repo 'WukongStateProbe\.tools\home'
$env:NUGET_PACKAGES = Join-Path $repo 'WukongStateProbe\.tools\nuget'
$env:NuGetAudit = 'false'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
# 受限 shell 可能缺少系统目录变量，NuGet 需要它们定位 machine-wide 配置
if (-not ${env:ProgramFiles(x86)}) { ${env:ProgramFiles(x86)} = 'C:\Program Files (x86)' }
if (-not $env:ProgramFiles) { $env:ProgramFiles = 'C:\Program Files' }
if (-not $env:ProgramData) { $env:ProgramData = 'C:\ProgramData' }
if (-not $env:PUBLIC) { $env:PUBLIC = 'C:\Users\Public' }

# 1) Overlay（无游戏依赖，可直接发布）
$overlayOut = Join-Path $repo 'build\overlay'
& $dotnet publish (Join-Path $repo 'WukongGuard.Overlay\WukongGuard.Overlay.csproj') `
    -c Release -r win-x64 --self-contained false -p:PublishSingleFile=false `
    -p:PublishTrimmed=false --ignore-failed-sources -o $overlayOut --nologo
if ($LASTEXITCODE -ne 0) { throw 'Overlay publish failed' }

# 2) 模拟 payload（仅供本地 UI 冒烟：WukongGuard.dll 为占位文件）
$package = Join-Path $repo 'build\payload\WukongGuard-smoke'
if (Test-Path -LiteralPath $package) { Remove-Item -LiteralPath $package -Recurse -Force }
New-Item -ItemType Directory -Path $package -Force | Out-Null
'placeholder mod dll for local UI smoke' | Set-Content -LiteralPath (Join-Path $package 'WukongGuard.dll') -Encoding UTF8
Copy-Item -LiteralPath (Join-Path $repo 'WukongGuard\rules.json') -Destination (Join-Path $package 'rules.json')
Copy-Item -LiteralPath (Join-Path $repo 'WukongGuard\experience.json') -Destination (Join-Path $package 'experience.json')
New-Item -ItemType Directory -Path (Join-Path $package 'data') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $repo 'WukongGuard\data\ch1-ch6-missables.json') -Destination (Join-Path $package 'data\ch1-ch6-missables.json')
Copy-Item -LiteralPath (Join-Path $repo 'WukongGuard\data\hidden-areas.json') -Destination (Join-Path $package 'data\hidden-areas.json')
New-Item -ItemType Directory -Path (Join-Path $package 'Overlay'), (Join-Path $package 'Overlay\Runtime'), (Join-Path $package 'release') -Force | Out-Null
Copy-Item -Path (Join-Path $overlayOut '*') -Destination (Join-Path $package 'Overlay') -Recurse -Force
'placeholder runtime host' | Set-Content -LiteralPath (Join-Path $package 'Overlay\Runtime\dotnet.exe') -Encoding UTF8
foreach ($name in @('find-game.ps1', 'install.ps1', 'start-session.ps1', 'uninstall.ps1', 'export-diagnostics.ps1', 'README.md')) {
    Copy-Item -LiteralPath (Join-Path $repo "WukongGuard\release\$name") -Destination (Join-Path $package "release\$name")
}
# 补足文件数（清单需 >= 20 条）
foreach ($i in 1..12) { "padding $i" | Set-Content -LiteralPath (Join-Path $package "Overlay\Runtime\pad$i.txt") -Encoding UTF8 }
$hashes = Get-ChildItem -LiteralPath $package -File -Recurse | ForEach-Object {
    $relative = $_.FullName.Substring($package.Length + 1)
    (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash + '  ' + $relative
}
$hashes | Set-Content -LiteralPath (Join-Path $package 'SHA256SUMS.txt') -Encoding UTF8
$zip = Join-Path $repo 'build\payload.zip'
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -LiteralPath $package -DestinationPath $zip
Write-Output "Payload: $zip ($($hashes.Count) files)"

# 3) Installer
$stage = Join-Path $repo 'build\installer'
& $dotnet publish (Join-Path $repo 'WukongGuard.Installer\WukongGuard.Installer.csproj') `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=false `
    "-p:PayloadZip=$zip" --ignore-failed-sources -o $stage --nologo
if ($LASTEXITCODE -ne 0) { throw 'Installer publish failed' }
Write-Output "Installer: $stage\WukongGuard.Installer.exe"
