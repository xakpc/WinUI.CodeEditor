[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

if (-not (Get-Command magick -ErrorAction SilentlyContinue)) {
    throw 'ImageMagick 7 is required. Ensure the magick command is available on PATH.'
}

$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$storeDir = Join-Path $repoRoot 'StoreAssets'
$rawDir = Join-Path $storeDir 'screenshots'
$wrappedDir = Join-Path $rawDir 'wrapped'
$iconPath = Join-Path $storeDir 'CodeEditorIconSource.png'
$tmpDir = Join-Path $repoRoot '.lode\tmp\store-art'

New-Item -ItemType Directory -Path $wrappedDir -Force | Out-Null
New-Item -ItemType Directory -Path $tmpDir -Force | Out-Null

function New-FramedWindow {
    param(
        [string]$InputPath,
        [string]$OutputPath,
        [int]$MaxWidth,
        [int]$MaxHeight,
        [int]$Radius = 14
    )

    $resized = Join-Path $tmpDir 'resized.png'
    $mask = Join-Path $tmpDir 'mask.png'
    $rounded = Join-Path $tmpDir 'rounded.png'

    & magick $InputPath -filter Lanczos -resize "${MaxWidth}x${MaxHeight}" $resized
    if ($LASTEXITCODE -ne 0) { throw "Resize failed for $InputPath" }

    $dims = (& magick identify -format '%w %h' $resized) -split ' '
    $w = [int]$dims[0]
    $h = [int]$dims[1]
    $w1 = $w - 1
    $h1 = $h - 1

    & magick -size "${w}x${h}" xc:black -fill white -draw "roundrectangle 0,0 $w1,$h1 $Radius,$Radius" $mask
    if ($LASTEXITCODE -ne 0) { throw 'Mask creation failed' }

    & magick $resized $mask -alpha off -compose CopyOpacity -composite `
        -fill none -stroke 'rgba(255,255,255,0.16)' -strokewidth 1.5 `
        -draw "roundrectangle 1,1 $($w - 2),$($h - 2) $Radius,$Radius" `
        $rounded
    if ($LASTEXITCODE -ne 0) { throw 'Rounded frame failed' }

    & magick $rounded `
        '(' +clone -background black -shadow '75x22+0+16' ')' `
        +swap -background none -layers merge +repage `
        $OutputPath
    if ($LASTEXITCODE -ne 0) { throw 'Shadow composite failed' }
}

function New-BrandedCanvas {
    param(
        [string]$OutputPath,
        [int]$Width,
        [int]$Height
    )

    & magick `
        -size "${Width}x${Height}" `
        -define 'gradient:angle=135' `
        'gradient:#0A1426-#162D56' `
        '(' -size "${Width}x${Height}" 'radial-gradient:#22558F55-#00000000' ')' `
        -gravity center -compose screen -composite `
        $OutputPath
    if ($LASTEXITCODE -ne 0) { throw "Canvas creation failed for $OutputPath" }
}

# 1. Wrapped screenshots (1920 x 1320)
$slides = @(
    @{
        File     = '01-code-review.png'
        Headline = 'Build rich diff views and inline reviews.'
        Subline  = 'Dual line numbers, line tints, hover gutter actions, and live XAML view zones.'
    },
    @{
        File     = '02-workbench.png'
        Headline = 'Native Win2D code editing for WinUI 3.'
        Subline  = '15 built-in languages, Hack font bundled, zero WebView2, and Native AOT ready.'
    },
    @{
        File     = '03-http-runner.png'
        Headline = 'Extend the gutter and syntax palette.'
        Subline  = 'Custom palettes, pooled Run buttons in the gutter, hover cards, and paste hooks.'
    },
    @{
        File     = '04-ide-extensions.png'
        Headline = 'Breakpoints, squiggles, and Peek Definition.'
        Subline  = 'Combine GPU decorations, hover docs, and interactive XAML blocks between lines.'
    },
    @{
        File     = '05-stress-bench.png'
        Headline = '50,000 lines. Sub-millisecond frames.'
        Subline  = 'Direct Win2D virtualization and Native AOT keep scrolling and typing instant.'
    },
    @{
        File     = '06-light-theme.png'
        Headline = 'Fluent Light, Dark, and High Contrast.'
        Subline  = 'Follows Windows automatically with Mica chrome and crisp ClearType text.'
    },
    @{
        File     = '07-gallery.png'
        Headline = 'Interactive samples with copyable source.'
        Subline  = 'Inspect live XAML and C# snippets for every feature, recipe, and language.'
    }
)

$bg1920 = Join-Path $tmpDir 'bg-1920x1320.png'
New-BrandedCanvas -OutputPath $bg1920 -Width 1920 -Height 1320

foreach ($slide in $slides) {
    $rawPath = Join-Path $rawDir $slide.File
    $framedPath = Join-Path $tmpDir "framed-$($slide.File)"
    $outPath = Join-Path $wrappedDir $slide.File

    New-FramedWindow -InputPath $rawPath -OutputPath $framedPath -MaxWidth 1648 -MaxHeight 960 -Radius 14

    & magick $bg1920 `
        -gravity NorthWest `
        -font 'Consolas-Bold' -pointsize 46 -fill '#F4F8FF' `
        -annotate '+136+64' $slide.Headline `
        -fill '#38BDF8' -draw 'roundrectangle 136,130 244,136 3,3' `
        -font 'Consolas' -pointsize 24 -fill '#A5BCD8' `
        -annotate '+136+154' $slide.Subline `
        $framedPath -gravity North -geometry '+0+228' -composite `
        -strip `
        $outPath

    if ($LASTEXITCODE -ne 0) { throw "Failed generating wrapped screenshot $outPath" }
    Write-Host "Generated $outPath"
}

# 2. Superhero 16:9 art (1920 x 1080) — deliberately NO product title text per Microsoft Store rules
$bgHero = Join-Path $tmpDir 'bg-1920x1080.png'
$heroWindow = Join-Path $tmpDir 'hero-window.png'
$heroIcon = Join-Path $tmpDir 'hero-icon.png'
$heroOut = Join-Path $storeDir 'superhero-16x9.png'

New-BrandedCanvas -OutputPath $bgHero -Width 1920 -Height 1080
New-FramedWindow -InputPath (Join-Path $rawDir '01-code-review.png') -OutputPath $heroWindow -MaxWidth 1220 -MaxHeight 820 -Radius 14

& magick $iconPath -filter Lanczos -resize 290x290 `
    '(' +clone -background black -shadow '75x22+0+16' ')' `
    +swap -background none -layers merge +repage `
    $heroIcon

& magick $bgHero `
    $heroIcon -gravity West -geometry '+155+0' -composite `
    $heroWindow -gravity East -geometry '+100+0' -composite `
    -strip `
    $heroOut
if ($LASTEXITCODE -ne 0) { throw "Failed generating $heroOut" }
Write-Host "Generated $heroOut"

# 3. Poster 9:16 art (1440 x 2160)
$bgPoster = Join-Path $tmpDir 'bg-1440x2160.png'
$posterWindow = Join-Path $tmpDir 'poster-window.png'
$posterIcon = Join-Path $tmpDir 'poster-icon.png'
$posterOut = Join-Path $storeDir 'poster-9x16.png'

New-BrandedCanvas -OutputPath $bgPoster -Width 1440 -Height 2160
New-FramedWindow -InputPath (Join-Path $rawDir '01-code-review.png') -OutputPath $posterWindow -MaxWidth 1240 -MaxHeight 820 -Radius 16

& magick $iconPath -filter Lanczos -resize 256x256 `
    '(' +clone -background black -shadow '75x20+0+14' ')' `
    +swap -background none -layers merge +repage `
    $posterIcon

& magick $bgPoster `
    $posterIcon -gravity North -geometry '+0+105' -composite `
    -gravity North `
    -font 'Consolas-Bold' -pointsize 28 -kerning 3 -fill '#38BDF8' `
    -annotate '+0+415' 'CODE EDITOR PLAYGROUND' `
    -kerning 0 `
    -font 'Segoe-UI-Bold' -pointsize 88 -fill '#FFFFFF' `
    -annotate '+0+485' 'Native WinUI 3' `
    -annotate '+0+595' 'code editing.' `
    -fill '#38BDF8' -draw 'roundrectangle 640,738 800,745 3,3' `
    -font 'Segoe-UI' -pointsize 34 -fill '#B3C8E2' `
    -annotate '+0+788' 'Win2D rendering, 15 languages, and' `
    -annotate '+0+838' 'copyable XAML & C# examples.' `
    $posterWindow -gravity North -geometry '+0+955' -composite `
    -gravity North `
    -font 'Consolas' -pointsize 28 -fill '#A5BCD8' `
    -annotate '+0+1935' 'No WebView2  ·  Native AOT  ·  Open Source' `
    -font 'Consolas' -pointsize 24 -fill '#7D99BA' `
    -annotate '+0+1990' 'Free developer gallery for Xakpc.WinUI.CodeEditor' `
    -strip `
    $posterOut
if ($LASTEXITCODE -ne 0) { throw "Failed generating $posterOut" }
Write-Host "Generated $posterOut"

Remove-Item $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
Write-Host 'Done generating all Store promotional artwork and wrapped screenshots.'
