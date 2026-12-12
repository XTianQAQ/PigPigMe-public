[CmdletBinding()]
param(
    [ValidateSet('win-x64')][string]$Runtime = 'win-x64',
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?$')][string]$Version = '1.0.1',
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist/release-win-x64')
)

$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Windows 分发包需要在 Windows 上使用 PowerShell 7 构建。' }
. (Join-Path $PSScriptRoot 'tools/dotnet-support.ps1')

# This is deliberately separate from build.ps1, which updates an existing local
# installation while preserving its data. Distributable builds never read dist.
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw "输出目录已存在，请使用新的 -OutputDirectory：$output" }
$audit = Join-Path $PSScriptRoot 'tools/release-safety.py'
if (!(Test-Path -LiteralPath $audit -PathType Leaf)) { throw '缺少 tools/release-safety.py，不能跳过发布安全检查。' }
$python = $null
$pythonPrefix = @()
foreach ($name in @('py', 'python3', 'python')) {
    $command = Get-Command $name -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) {
        $python = $command.Source
        if ($name -eq 'py') { $pythonPrefix = @('-3') }
        break
    }
}
if (!$python) { throw '发布安全检查需要 Python 3，请先安装后重试。' }
foreach ($name in @('LICENSE', 'THIRD_PARTY_NOTICES.md', 'PRIVACY.md')) {
    if (!(Test-Path -LiteralPath (Join-Path $PSScriptRoot $name) -PathType Leaf)) { throw "发布声明缺失：$name" }
}
function Invoke-PackageAudit([string]$Path) {
    & $python @pythonPrefix $audit --root $PSScriptRoot --package $Path
    if ($LASTEXITCODE -ne 0) { throw '发布包安全检查失败，未生成可分发的最终包。' }
}

New-Item -ItemType Directory -Path $output | Out-Null
$payload = Join-Path $output 'PigPigMe'
$project = Join-Path $PSScriptRoot 'src/PigPigMe.Windows/PigPigMe.Windows.csproj'
$worker = Join-Path $PSScriptRoot 'src/PigPigMe.SelectionWorker/PigPigMe.SelectionWorker.csproj'
$versionProperty = '-p:Version=' + $Version
$properties = @('-p:DebugType=None', '-p:DebugSymbols=false', '-p:PublishTrimmed=false', '-p:PublishSingleFile=false', $versionProperty)
Invoke-ProjectDotNet publish $project -c Release -r $Runtime --self-contained true -o $payload '-p:IncludeDefaultInteractions=true' @properties --verbosity minimal
Invoke-ProjectDotNet publish $worker -c Release -r $Runtime --self-contained true -o (Join-Path $payload 'selection-worker') @properties --verbosity minimal
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '使用说明.txt') -Destination (Join-Path $payload '使用说明.txt')

# Required release notices were checked before publishing. Extra documentation
# is copied from reviewed sources only and never from a local installation.
foreach ($name in @('LICENSE', 'THIRD_PARTY_NOTICES.md', 'ASSETS-LICENSE.md', 'PRIVACY.md', 'SECURITY.md')) {
    $source = Join-Path $PSScriptRoot $name
    if (Test-Path -LiteralPath $source -PathType Leaf) { Copy-Item -LiteralPath $source -Destination (Join-Path $payload $name) }
}
@'
PigPigMe · Windows x64 便携版

解压整个 ZIP 后，打开 PigPigMe 文件夹中的 PigPigMe.exe。不要只复制 EXE。
此包自带 .NET 10 桌面运行时，无需另装 .NET。
QOJ 内嵌登录需要 Microsoft Edge WebView2 Evergreen Runtime；缺少时请从微软官网下载并安装。
微软官方地址：https://developer.microsoft.com/microsoft-edge/webview2/

每位用户自行设置 DeepSeek API 和绑定 OJ 账号。新安装没有开发者的账号、密钥、登录会话或训练记录。
API 密钥由当前 Windows 账户加密保存在软件目录的 user-data 中。
训练记录、设置及互动素材保存在本机；待办保存在 %LOCALAPPDATA%\PigPigMe。
建议解压到当前用户可写的文件夹。更新前正常退出，并保留自己的 user-data、互动素材与待办数据。
发送或转发软件时，请重新下载干净发布包，不要把使用过的程序目录直接分享给别人。
'@ | Set-Content -LiteralPath (Join-Path $payload '发布说明.txt') -Encoding utf8

# SDK/package versions may carry reference PDBs. Remove debug sidecars only
# from this new payload; never delete or rewrite an installed application.
foreach ($file in Get-ChildItem -LiteralPath $payload -Recurse -File -Filter '*.pdb') {
    $path = [IO.Path]::GetFullPath($file.FullName)
    if (!$path.StartsWith($payload + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe debug-symbol cleanup path' }
    Remove-Item -LiteralPath $path -Force
}

Invoke-PackageAudit $payload
$zip = Join-Path $output "PigPigMe-$Runtime.zip"
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($payload, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)
try { Invoke-PackageAudit $zip }
catch {
    # Only remove our newly created, rejected archive. Keep the build directory
    # for diagnosis; it is never uploaded by the release workflow after failure.
    if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($zip)) -ne $output) { throw 'Unsafe rejected archive path' }
    Remove-Item -LiteralPath $zip -Force
    throw
}
$hash = Get-FileHash -LiteralPath $zip -Algorithm SHA256
([string]::Format('{0}  {1}', $hash.Hash.ToLowerInvariant(), [IO.Path]::GetFileName($zip))) |
    Set-Content -LiteralPath (Join-Path $output 'SHA256SUMS.txt') -Encoding ascii
& (Join-Path $PSScriptRoot 'tests/check-windows-release.ps1') -PackageDirectory $output
if (!$?) { throw 'Windows release package validation failed' }
Write-Output $zip
