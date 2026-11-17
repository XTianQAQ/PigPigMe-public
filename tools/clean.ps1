[CmdletBinding(SupportsShouldProcess = $true)]
param()

$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Split-Path $PSScriptRoot -Parent))
$targets = @()
foreach ($area in @('src', 'tests')) {
    $targets += Get-ChildItem -LiteralPath (Join-Path $projectRoot $area) -Directory -Recurse -Force |
        Where-Object { $_.Name -in @('bin', 'obj') }
}
$buildHome = Join-Path $projectRoot '.build-home'
if (Test-Path -LiteralPath $buildHome) { $targets += Get-Item -LiteralPath $buildHome }
$freed = 0L
foreach ($target in $targets) {
    $path = [IO.Path]::GetFullPath($target.FullName)
    if (!$path.StartsWith($projectRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "超出项目目录：$path" }
    # A junction can resolve outside the workspace even when its lexical path is inside.
    $parent = $target
    while ($parent -and $parent.FullName -ne $projectRoot) {
        if ($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "不清理链接目录：$path" }
        $parent = $parent.Parent
    }
    $descendants = @(Get-ChildItem -LiteralPath $path -Recurse -Force)
    if ($descendants | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) { throw "目录包含链接：$path" }
    if ($descendants | Where-Object { $_.PSIsContainer -and $_.Name -eq 'user-data' }) {
        Write-Warning "保留含开发用户数据的目录：$path。请先归档数据。"
        continue
    }
    $media = $descendants | Where-Object { !$_.PSIsContainer -and $_.FullName -like '*\互动素材\*' -and $_.Name -ne '说明.txt' }
    if ($media) { Write-Warning "保留含互动素材的目录：$path"; continue }
    if ($PSCmdlet.ShouldProcess($path, '移除可重新生成的构建缓存')) {
        $size = ($descendants | Where-Object { !$_.PSIsContainer } | Measure-Object Length -Sum).Sum
        Remove-Item -LiteralPath $path -Recurse -Force
        $freed += $size
    }
}
Write-Output ("已清理 {0:N2} MiB；运行目录、用户数据及历史备份保留。" -f ($freed / 1MB))
