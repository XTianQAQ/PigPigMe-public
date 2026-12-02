[CmdletBinding()]
param(
    [ValidateSet('osx-arm64','osx-x64')][string]$Runtime = 'osx-arm64',
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version = '0.2.0',
    [ValidatePattern('^v(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)(?:-(?:(?:0|[1-9][0-9]*)|[0-9]*[A-Za-z-][A-Za-z0-9-]*)(?:\.(?:(?:0|[1-9][0-9]*)|[0-9]*[A-Za-z-][A-Za-z0-9-]*))*)?$')][string]$ReleaseTag,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot "dist/macos-$Runtime")
)
$ErrorActionPreference = 'Stop'
if (!$IsMacOS) { throw '完整 .app 打包需要在 Mac 运行（Swift / Apple SDK / 签名）。Windows 可运行 check-desktop.ps1 验证托管代码。' }
if ($ReleaseTag -and ($ReleaseTag.Substring(1).Split('-')[0] -ne $Version -or $ReleaseTag.Length -gt 100)) {
    throw 'ReleaseTag 的主版本必须与 Version 一致，且最多 100 个字符。'
}
. (Join-Path $PSScriptRoot 'tools/dotnet-support.ps1')
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw "输出目录已存在，请使用新的 -OutputDirectory：$output" }
$contents = Join-Path $output 'PigPigMe.app/Contents'
$binary = Join-Path $contents 'MacOS'
$resources = Join-Path $contents 'Resources'
New-Item -ItemType Directory -Path $binary,$resources | Out-Null
$project = Join-Path $PSScriptRoot 'src/PigPigMe.Desktop/PigPigMe.Desktop.csproj'
Invoke-ProjectDotNet publish $project -c Release -r $Runtime --self-contained true '-p:PublishSingleFile=true' '-p:DebugType=None' '-p:DebugSymbols=false' '-p:PublishTrimmed=false' "-p:Version=$Version" "-p:PigPigMeReleaseTag=$ReleaseTag" -o $binary
# Keep non-executable content in Resources; macOS treats entries in MacOS as nested code.
foreach($item in Get-ChildItem -LiteralPath $binary) {
    if ($item.PSIsContainer -or ($item.Extension -ne '.dylib' -and $item.Name -notin @('PigPigMe.Desktop','createdump'))) {
        $source = [IO.Path]::GetFullPath($item.FullName)
        $target = [IO.Path]::GetFullPath((Join-Path $resources $item.Name))
        if (!$source.StartsWith($binary + [IO.Path]::DirectorySeparatorChar) -or !$target.StartsWith($resources + [IO.Path]::DirectorySeparatorChar)) { throw 'Unsafe bundle resource path' }
        Move-Item -LiteralPath $source -Destination $target
    }
}
$arch = if($Runtime -eq 'osx-arm64') { 'arm64' } else { 'x86_64' }
& xcrun swiftc -O -target "$arch-apple-macos14.0" -framework Cocoa -framework WebKit -framework CryptoKit (Join-Path $PSScriptRoot 'src/PigPigMe.Mac/Qoj.swift') -o (Join-Path $binary 'PigPigMe.Qoj')
if($LASTEXITCODE -ne 0) { throw 'Swift helper compilation failed' }
$iconset = Join-Path $output 'PigPigMe.iconset'
New-Item -ItemType Directory -Path $iconset | Out-Null
$icon = Join-Path $PSScriptRoot 'packaging/macos/app-icon.png'
foreach($size in @(16,32,128,256,512)) {
    & sips -z $size $size $icon --out (Join-Path $iconset "icon_${size}x${size}.png") | Out-Null
    if($LASTEXITCODE -ne 0) { throw 'Icon generation failed' }
    $double = $size * 2
    & sips -z $double $double $icon --out (Join-Path $iconset "icon_${size}x${size}@2x.png") | Out-Null
    if($LASTEXITCODE -ne 0) { throw 'Retina icon generation failed' }
}
& iconutil -c icns $iconset -o (Join-Path $resources 'PigPigMe.icns')
if($LASTEXITCODE -ne 0) { throw 'Icon packaging failed' }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'packaging/macos/Info.plist') -Destination (Join-Path $contents 'Info.plist')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'docs/macos.md') -Destination (Join-Path $output '使用说明.md')
foreach($notice in @('LICENSE','THIRD_PARTY_NOTICES.md','PRIVACY.md')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $notice) -Destination (Join-Path $resources $notice) }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'packaging/macos/Noto-Emoji-LICENSE.txt') -Destination $resources
$plistPath = Join-Path $contents 'Info.plist'
& /usr/libexec/PlistBuddy -c "Set :CFBundleVersion $Version" $plistPath
if($LASTEXITCODE -ne 0) { throw 'Cannot set bundle version' }
& /usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $Version" $plistPath
if($LASTEXITCODE -ne 0) { throw 'Cannot set display version' }
# Apple's parser rejects XML serializers that add an internal DTD subset.
& plutil -lint $plistPath
if($LASTEXITCODE -ne 0) { throw 'Info.plist invalid before signing' }
& chmod +x (Join-Path $binary 'PigPigMe.Desktop') (Join-Path $binary 'PigPigMe.Qoj')
if($LASTEXITCODE -ne 0) { throw 'chmod failed' }
$entitlements = Join-Path $PSScriptRoot 'packaging/macos/entitlements.plist'
# Sign inner Mach-O files before sealing the bundle.
foreach($file in Get-ChildItem $binary -Recurse -File | Where-Object { $_.Extension -eq '.dylib' -or $_.Name -in @('PigPigMe.Qoj','createdump') }) {
    & codesign --force --sign - --entitlements $entitlements $file.FullName
    if($LASTEXITCODE -ne 0) { throw "Signing failed: $($file.Name)" }
}
# Replace the SDK-generated apphost signature before sealing this bundle.
& codesign --remove-signature (Join-Path $binary 'PigPigMe.Desktop')
if($LASTEXITCODE -ne 0) { throw 'Cannot replace apphost signature' }
& codesign --force --sign - --identifier com.pigpigme.desktop --entitlements $entitlements (Join-Path $binary 'PigPigMe.Desktop')
if($LASTEXITCODE -ne 0) { throw 'Apphost signing failed' }
& codesign --force --sign - --identifier com.pigpigme.desktop --entitlements $entitlements (Join-Path $output 'PigPigMe.app')
if($LASTEXITCODE -ne 0) { throw 'App signing failed' }
& codesign --verify --deep --strict --verbose=2 (Join-Path $output 'PigPigMe.app')
if($LASTEXITCODE -ne 0) {
    & codesign --display --verbose=4 --requirements - (Join-Path $output 'PigPigMe.app')
    & codesign --display --verbose=4 --requirements - (Join-Path $binary 'PigPigMe.Desktop')
    & plutil -p (Join-Path $contents 'Info.plist')
    throw 'Signature verification failed'
}
& plutil -lint (Join-Path $contents 'Info.plist')
if($LASTEXITCODE -ne 0) { throw 'Info.plist invalid' }
# Never include user data in distributable bundles.
if(Get-ChildItem $contents -Recurse -Directory | Where-Object Name -in @('user-data','qoj-browser')) { throw 'Unexpected user data in bundle' }
& python (Join-Path $PSScriptRoot 'tools/release-safety.py') --root $PSScriptRoot --package (Join-Path $output 'PigPigMe.app')
if($LASTEXITCODE -ne 0){throw 'Package safety check failed'}
$zip = Join-Path $output "PigPigMe-$Runtime.zip"
& ditto -c -k --sequesterRsrc --keepParent (Join-Path $output 'PigPigMe.app') $zip
if($LASTEXITCODE -ne 0) { throw 'Archive failed' }
& python (Join-Path $PSScriptRoot 'tools/release-safety.py') --root $PSScriptRoot --archive $zip
if($LASTEXITCODE -ne 0){throw 'Archive safety check failed'}
Get-FileHash -LiteralPath $zip -Algorithm SHA256
