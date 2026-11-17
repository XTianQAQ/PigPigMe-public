[CmdletBinding()]
param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist\PigPigMe'))

$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
. (Join-Path $projectRoot 'tools\dotnet-support.ps1')
$output = [IO.Path]::GetFullPath($OutputDirectory)
$running = Get-Process -Name PigPigMe -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $output 'PigPigMe.exe') }
if ($running) { throw '目标目录中的猪猪正在运行。请先退出，或用 -OutputDirectory 指定独立预览目录。' }
$projectPath = Join-Path $projectRoot 'src\PigPigMe.Windows\PigPigMe.Windows.csproj'
$selectionProject = Join-Path $projectRoot 'src\PigPigMe.SelectionWorker\PigPigMe.SelectionWorker.csproj'
Invoke-ProjectDotNet restore $projectPath -r win-x64 --configfile (Join-Path $projectRoot 'NuGet.Config') --verbosity quiet
Invoke-ProjectDotNet restore $selectionProject -r win-x64 --configfile (Join-Path $projectRoot 'NuGet.Config') --verbosity quiet
Invoke-ProjectDotNet publish $projectPath -c Release -r win-x64 --no-restore --self-contained true -o $output --verbosity minimal
Invoke-ProjectDotNet publish $selectionProject -c Release -r win-x64 --no-restore --self-contained true -o (Join-Path $output 'selection-worker') --verbosity minimal
Copy-Item -LiteralPath (Join-Path $projectRoot '使用说明.txt') -Destination (Join-Path $output '使用说明.txt')
Write-Output (Join-Path $output 'PigPigMe.exe')
