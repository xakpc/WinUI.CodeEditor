[CmdletBinding()]
param(
    [string]$Source = (Join-Path $PSScriptRoot '..\StoreAssets\CodeEditorIconSource.png')
)

$ErrorActionPreference = 'Stop'

if (-not (Get-Command magick -ErrorAction SilentlyContinue)) {
    throw 'ImageMagick 7 is required. Ensure the magick command is available on PATH.'
}

$sourcePath = (Resolve-Path -LiteralPath $Source).Path
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$assetsPath = Join-Path $repositoryRoot 'src\Xakpc.WinUI.CodeEditor.Playground\Assets'
$libraryAssetsPath = Join-Path $repositoryRoot 'src\Xakpc.WinUI.CodeEditor\Assets'
$storeAssetsPath = Join-Path $repositoryRoot 'StoreAssets'

New-Item -ItemType Directory -Path $assetsPath -Force | Out-Null
New-Item -ItemType Directory -Path $libraryAssetsPath -Force | Out-Null
New-Item -ItemType Directory -Path $storeAssetsPath -Force | Out-Null

function Get-ScaledSize {
    param(
        [int]$BaseSize,
        [int]$Scale
    )

    return [Math]::Round(
        $BaseSize * ($Scale / 100.0),
        [MidpointRounding]::AwayFromZero
    )
}

function New-SquareAsset {
    param(
        [string]$OutputPath,
        [int]$Size
    )

    & magick $sourcePath `
        -filter Lanczos `
        -resize "${Size}x${Size}!" `
        -depth 8 `
        -define png:compression-level=9 `
        -strip `
        $OutputPath

    if ($LASTEXITCODE -ne 0) {
        throw "ImageMagick failed while generating $OutputPath"
    }
}

function New-CenteredAsset {
    param(
        [string]$OutputPath,
        [int]$Width,
        [int]$Height
    )

    & magick `
        -size "${Width}x${Height}" `
        canvas:none `
        '(' `
        $sourcePath `
        -filter Lanczos `
        -resize "${Height}x${Height}!" `
        ')' `
        -gravity center `
        -composite `
        -depth 8 `
        -define png:compression-level=9 `
        -strip `
        $OutputPath

    if ($LASTEXITCODE -ne 0) {
        throw "ImageMagick failed while generating $OutputPath"
    }
}

$scales = 100, 125, 150, 200, 400
$scaledSquareAssets = @{
    'LockScreenLogo'    = 24
    'Square44x44Logo'   = 44
    'Square71x71Logo'   = 71
    'Square150x150Logo' = 150
    'Square310x310Logo' = 310
}

foreach ($asset in $scaledSquareAssets.GetEnumerator()) {
    foreach ($scale in $scales) {
        $size = Get-ScaledSize -BaseSize $asset.Value -Scale $scale
        $outputPath = Join-Path $assetsPath "$($asset.Key).scale-$scale.png"
        New-SquareAsset -OutputPath $outputPath -Size $size
    }
}

foreach ($scale in $scales) {
    $width = Get-ScaledSize -BaseSize 310 -Scale $scale
    $height = Get-ScaledSize -BaseSize 150 -Scale $scale
    $outputPath = Join-Path $assetsPath "Wide310x150Logo.scale-$scale.png"
    New-CenteredAsset -OutputPath $outputPath -Width $width -Height $height

    $width = Get-ScaledSize -BaseSize 620 -Scale $scale
    $height = Get-ScaledSize -BaseSize 300 -Scale $scale
    $outputPath = Join-Path $assetsPath "SplashScreen.scale-$scale.png"
    New-CenteredAsset -OutputPath $outputPath -Width $width -Height $height
}

$targetSizes = 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256
$targetSuffixes = '', '_altform-unplated', '_altform-lightunplated'

foreach ($size in $targetSizes) {
    foreach ($suffix in $targetSuffixes) {
        $outputPath = Join-Path $assetsPath "Square44x44Logo.targetsize-$size$suffix.png"
        New-SquareAsset -OutputPath $outputPath -Size $size
    }
}

New-SquareAsset -OutputPath (Join-Path $assetsPath 'StoreLogo.png') -Size 50

foreach ($scale in 125, 150, 200, 400) {
    $size = Get-ScaledSize -BaseSize 50 -Scale $scale
    $outputPath = Join-Path $assetsPath "StoreLogo.scale-$scale.png"
    New-SquareAsset -OutputPath $outputPath -Size $size
}

# Multi-resolution window / taskbar icon (.ico)
& magick $sourcePath `
    -define icon:auto-resize=256,128,64,48,32,24,16 `
    -filter Lanczos `
    (Join-Path $assetsPath 'AppIcon.ico')

if ($LASTEXITCODE -ne 0) {
    throw 'ImageMagick failed while generating AppIcon.ico'
}

# Partner Center 1:1 app tile icon (300x300)
New-SquareAsset -OutputPath (Join-Path $storeAssetsPath 'AppTileIcon.png') -Size 300

# NuGet package icon (128x128)
New-SquareAsset -OutputPath (Join-Path $libraryAssetsPath 'icon.png') -Size 128

Write-Host "Generated Windows package assets in $assetsPath"
Write-Host "Generated Partner Center listing icon in $(Join-Path $storeAssetsPath 'AppTileIcon.png')"
Write-Host "Generated NuGet package icon in $(Join-Path $libraryAssetsPath 'icon.png')"
