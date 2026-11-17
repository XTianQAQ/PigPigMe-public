$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'tools\dotnet-support.ps1')
foreach ($name in @('PigPigMe.Checks', 'PigPigMe.Windows.Checks')) {
    $checkProject = Join-Path $PSScriptRoot "tests\$name\$name.csproj"
    Invoke-ProjectDotNet restore $checkProject --configfile (Join-Path $PSScriptRoot 'NuGet.Config') --verbosity quiet
    Invoke-ProjectDotNet run --project $checkProject -c Release --no-restore
}
