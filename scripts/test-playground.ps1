#requires -Version 7.4
[CmdletBinding()]
param(
    [switch]$SkipPublish,
    [switch]$Package,
    # Check the published files, but do not start the app. CI uses this switch.
    [switch]$PublishOnly
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$app = 'Xakpc.WinUI.CodeEditor.Playground'
$appProject = Join-Path $root "src\$app"
$libProject = Join-Path $root 'src\Xakpc.WinUI.CodeEditor'
$work = Join-Path $root '.lode/tmp'
$publish = Join-Path $work 'perf-app'
$extra = @()
if ($Package) {
    $publish = Join-Path $work 'perf-consumer'
    if (!$SkipPublish) {
        $packages = Join-Path $work 'packages'
        $version = '1.0.0-test.' + [DateTime]::UtcNow.Ticks
        dotnet pack $libProject -c Release -p:PackageVersion=$version -o $packages
        if ($LASTEXITCODE) { throw "NuGet pack failed ($LASTEXITCODE)" }
        $extra = @("-p:EditorPackageVersion=$version", "-p:RestoreAdditionalProjectSources=$packages")
    }
}
if (!$SkipPublish) {
    # Visual Studio can write StoreOnly to the .csproj.user file. That mode makes a package during publish.
    dotnet publish $appProject -c Release -r win-x64 -p:WindowsPackageType=None -p:EditorPerf=true `
        -p:UapAppxPackageBuildMode=SideloadOnly -p:GenerateAppxPackageOnBuild=false -o $publish @extra
    if ($LASTEXITCODE) { throw "Native AOT publish failed ($LASTEXITCODE)" }
}
foreach ($file in 'Hack-Regular.ttf','Hack-Italic.ttf','Hack-Bold.ttf','Hack-BoldItalic.ttf','Hack-LICENSE.md') {
    $asset = Join-Path $publish "Xakpc.WinUI.CodeEditor/Assets/Fonts/$file"
    if (!(Test-Path -LiteralPath $asset)) { throw "Missing published resource $asset" }
}
if ($PublishOnly) { return }
$run = New-Item -ItemType Directory -Path (Join-Path $work ([guid]::NewGuid().ToString()))
$process = Start-Process -FilePath (Join-Path $publish "$app.exe") -WorkingDirectory $publish -PassThru -WindowStyle Hidden `
    -ArgumentList '--editor-perf' -Environment @{ TEMP = $run.FullName; TMP = $run.FullName }
$report = Join-Path $run.FullName "editor-perf-$($process.Id).txt"
Write-Host "Report at $report"
if (!$process.WaitForExit(120000)) {
    $null = $process.CloseMainWindow()
    throw 'Playground did not exit within two minutes.'
}
if (!(Test-Path -LiteralPath $report)) { throw "Missing report. Exit code $($process.ExitCode)" }
$lines = Get-Content -LiteralPath $report
$lines
if ($process.ExitCode -ne 0 -or $lines[-1] -ne 'PASS') { throw "Playground failed ($($process.ExitCode))" }
