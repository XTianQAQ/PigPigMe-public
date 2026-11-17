[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$ApplicationDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'dist/PigPigMe'),
    [string]$TodoDirectory = (Join-Path $env:LOCALAPPDATA 'PigPigMe')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$application = [IO.Path]::GetFullPath($ApplicationDirectory)
if(Get-Process -Name PigPigMe -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $application 'PigPigMe.exe') }) { throw '请先正常退出猪猪再导出，避免备份过程中记录变化。' }
. (Join-Path $PSScriptRoot 'dotnet-support.ps1')
Invoke-ProjectDotNet run --project (Join-Path $root 'tools/PigPigMe.Migrate/PigPigMe.Migrate.csproj') -c Release -- (Join-Path $application 'user-data') $TodoDirectory (Join-Path $application '互动素材') ([IO.Path]::GetFullPath($Destination))
