# Keep offline builds independent of machine/user NuGet configuration. Restore
# the caller's environment even when dotnet fails (including dot-sourced scripts).
function Invoke-ProjectDotNet {
    $Arguments = $args
    $buildHome = Join-Path (Split-Path $PSScriptRoot -Parent) '.build-home'
    $variables = @{
        DOTNET_CLI_HOME = $buildHome
        DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
        DOTNET_CLI_TELEMETRY_OPTOUT = '1'
        DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
        DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
        NUGET_PACKAGES = Join-Path $buildHome 'packages'
        APPDATA = Join-Path $buildHome 'appdata'
    }
    $previous = @{}
    try {
        foreach ($name in $variables.Keys) {
            $previous[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
            [Environment]::SetEnvironmentVariable($name, $variables[$name], 'Process')
        }
        # Prefer the SHA512-verified, project-local SDK on Windows when present.
        # CI and other operating systems use the SDK selected by global.json.
        $localSdk = Join-Path $buildHome 'sdk10/dotnet.exe'
        $dotnetCommand = if ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT -and (Test-Path -LiteralPath $localSdk -PathType Leaf)) { $localSdk } else { 'dotnet' }
        & $dotnetCommand @Arguments
        if ($LASTEXITCODE -ne 0) { throw "dotnet $($Arguments[0]) failed (exit $LASTEXITCODE)." }
    }
    finally {
        foreach ($name in $previous.Keys) {
            if ($null -eq $previous[$name]) { Remove-Item -LiteralPath ("Env:" + $name) -ErrorAction SilentlyContinue }
            else { [Environment]::SetEnvironmentVariable($name, $previous[$name], 'Process') }
        }
    }
}
