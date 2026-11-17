$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'tools/dotnet-support.ps1')
Invoke-ProjectDotNet restore (Join-Path $PSScriptRoot 'tests/PigPigMe.Portable.Checks/PigPigMe.Portable.Checks.csproj') --configfile (Join-Path $PSScriptRoot 'NuGet.Config') --verbosity quiet
Invoke-ProjectDotNet run --project (Join-Path $PSScriptRoot 'tests/PigPigMe.Portable.Checks/PigPigMe.Portable.Checks.csproj') -c Release --no-restore
Invoke-ProjectDotNet build (Join-Path $PSScriptRoot 'src/PigPigMe.Desktop/PigPigMe.Desktop.csproj') -c Release --verbosity quiet
