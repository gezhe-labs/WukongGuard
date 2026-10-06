function Get-RegretPillVersion([string]$RepositoryRoot) {
    $source = Get-Content -LiteralPath (Join-Path $RepositoryRoot 'Shared\GameCatalog.cs') -Raw
    $match = [regex]::Match($source, 'public const string Version = "([^"]+)"')
    if (-not $match.Success) { throw 'Product version is missing.' }
    return $match.Groups[1].Value
}

function Get-RegretPillDotnet([string]$RepositoryRoot) {
    foreach ($relative in @('WukongStateProbe\.tools\sdk\dotnet.exe', 'WukongStateProbe\.tools\dotnet\dotnet.exe')) {
        $candidate = Join-Path $RepositoryRoot $relative
        if (Test-Path -LiteralPath $candidate) {
            $env:DOTNET_ROOT = Split-Path $candidate
            $env:DOTNET_CLI_HOME = Join-Path $RepositoryRoot 'WukongStateProbe\.tools\home'
            $env:NUGET_PACKAGES = Join-Path $RepositoryRoot 'WukongStateProbe\.tools\nuget'
            $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
            return $candidate
        }
    }
    $installed = (Get-Command dotnet -ErrorAction Stop).Source
    if (-not (& $installed --list-sdks)) { throw '.NET 8 SDK is required; a runtime alone cannot build the project.' }
    return $installed
}
