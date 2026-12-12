[CmdletBinding()]
param([Parameter(Mandatory)][string]$PackageDirectory)
$ErrorActionPreference = 'Stop'
$directory = [IO.Path]::GetFullPath($PackageDirectory)
$payload = Join-Path $directory 'PigPigMe'
$zip = Join-Path $directory 'PigPigMe-win-x64.zip'
$checks = 0
function Check([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
    $script:checks++
    Write-Output "PASS $Message"
}
foreach ($required in @(
    'PigPigMe.exe', 'PigPigMe.dll', 'PigPigMe.Core.dll', 'PigPigMe.runtimeconfig.json',
    'hostfxr.dll', 'coreclr.dll', 'System.Windows.Forms.dll',
    'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.dll',
    'assets/pig/pet.json', '使用说明.txt', '发布说明.txt', 'LICENSE', 'THIRD_PARTY_NOTICES.md', 'PRIVACY.md',
    'selection-worker/PigPigMe.SelectionWorker.exe', 'selection-worker/PigPigMe.SelectionWorker.dll',
    'selection-worker/PigPigMe.SelectionWorker.runtimeconfig.json',
    'selection-worker/hostfxr.dll', 'selection-worker/PresentationFramework.dll'
)) { Check (Test-Path -LiteralPath (Join-Path $payload $required) -PathType Leaf) "Required self-contained release file: $required" }

foreach ($name in @('PigPigMe.runtimeconfig.json', 'selection-worker/PigPigMe.SelectionWorker.runtimeconfig.json')) {
    $config = Get-Content -LiteralPath (Join-Path $payload $name) -Raw | ConvertFrom-Json
    $frameworks = @($config.runtimeOptions.includedFrameworks | ForEach-Object name)
    Check (!($config.runtimeOptions.includedFrameworks | Where-Object { [Version]$_.version -lt [Version]'10.0' })) "Bundled runtimes use the supported .NET 10 LTS baseline: $name"
    Check ($frameworks -contains 'Microsoft.NETCore.App' -and $frameworks -contains 'Microsoft.WindowsDesktop.App' -and !$config.runtimeOptions.framework -and !$config.runtimeOptions.frameworks) "Runtime is included rather than required on the user machine: $name"
}
$defaults = Join-Path $PSScriptRoot '../assets/windows/互动素材'
$installed = Join-Path $payload '互动素材'
$images = @(Get-ChildItem -LiteralPath $defaults -File -Recurse)
Check ($images.Count -eq 12 -and @(Get-ChildItem -LiteralPath $installed -File -Recurse).Count -eq 13) 'Only the 12 reviewed images and guide seed the interaction folders'
foreach ($image in $images) {
    $relative = [IO.Path]::GetRelativePath($defaults, $image.FullName)
    Check ($image.Extension -in '.gif','.png' -and (Get-FileHash -LiteralPath $image.FullName).Hash -eq (Get-FileHash -LiteralPath (Join-Path $installed $relative)).Hash) "Default image matches source: $relative"
}
Check ((Get-FileHash -LiteralPath (Join-Path $installed '待机状态/主要待机.png')).Hash -eq (Get-FileHash -LiteralPath (Join-Path $payload 'assets/pig/idle.png')).Hash) 'Fallback matches the primary idle image'
Check (@(Get-ChildItem -LiteralPath (Join-Path $payload 'assets/pig') -File -Recurse).Count -eq 2) 'No legacy expression images in the built-in pack'
$pack = Get-Content -LiteralPath (Join-Path $payload 'assets/pig/pet.json') -Raw | ConvertFrom-Json
foreach ($action in $pack.actions) {
    $assetRoot = [IO.Path]::GetFullPath((Join-Path $payload 'assets/pig'))
    $asset = [IO.Path]::GetFullPath((Join-Path $assetRoot $action.file))
    Check ($asset.StartsWith($assetRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $asset -PathType Leaf)) "Built-in action has its complete asset: $($action.id)"
}
Check (!(Get-ChildItem -LiteralPath $payload -Recurse -File -Filter '*.pdb')) 'Debug symbols are excluded'
Check (Test-Path -LiteralPath $zip -PathType Leaf) 'ZIP is present'
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
$sums = Get-Content -LiteralPath (Join-Path $directory 'SHA256SUMS.txt') -Raw
Check ($sums.Trim() -ceq "$hash  PigPigMe-win-x64.zip") 'SHA256SUMS matches the final ZIP bytes'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $names = @($archive.Entries | ForEach-Object { $_.FullName.Replace('\', '/') })
    Check ($names -contains 'PigPigMe/PigPigMe.exe' -and $names -contains 'PigPigMe/selection-worker/PigPigMe.SelectionWorker.exe') 'ZIP preserves the complete application and worker under one PigPigMe folder'
    Check (!($names | Where-Object { $_ -notlike 'PigPigMe/*' })) 'ZIP contains only the application folder'
}
finally { $archive.Dispose() }
Write-Output "$checks Windows release checks passed."
