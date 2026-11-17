$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$appPath = Join-Path $projectRoot 'dist\PigPigMe\PigPigMe.exe'
if (-not (Test-Path -LiteralPath $appPath -PathType Leaf)) {
    throw '没有找到应用程序，请先运行 build.ps1。'
}
$desktop = [Environment]::GetFolderPath('Desktop')
if (-not (Test-Path -LiteralPath $desktop -PathType Container)) {
    throw '没有找到当前用户的桌面文件夹。'
}
$shortcutPath = Join-Path $desktop '猪猪.lnk'
$shell = New-Object -ComObject WScript.Shell
$shortcut = $null
try {
    $shortcut = $shell.CreateShortcut($shortcutPath)
    if ((Test-Path -LiteralPath $shortcutPath) -and
        -not [string]::Equals($shortcut.TargetPath, $appPath, [StringComparison]::OrdinalIgnoreCase)) {
        throw '桌面已有其他程序的“猪猪”快捷方式，请先重命名它。'
    }
    $shortcut.TargetPath = $appPath
    $shortcut.WorkingDirectory = Split-Path -Parent $appPath
    $shortcut.IconLocation = "$appPath,0"
    $shortcut.Description = '猪猪桌宠 · 互动、截图和划词翻译'
    $shortcut.WindowStyle = 1
    $shortcut.Save()
    Write-Output $shortcutPath
}
finally {
    if ($null -ne $shortcut) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shortcut) }
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)
}
