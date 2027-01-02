#requires -Version 7.4
# Builds a Native AOT Playground with the scripted director and records every scene to demo/work/takes.
[CmdletBinding()]
param([switch]$SkipBuild, [switch]$BuildOnly, [string]$Scenes)
$ErrorActionPreference = 'Stop'
$demo = $PSScriptRoot
$root = Split-Path $demo -Parent
$app = 'Xakpc.WinUI.CodeEditor.Playground'
# Native AOT needs vswhere.exe to find the C++ linker.
$env:PATH += ";${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer"
$publish = Join-Path $demo 'work\app'
if (!$SkipBuild) {
    # RepositoryRoot moves bin and obj, so demo builds never touch the normal outputs.
    dotnet publish (Join-Path $root "src\$app") -c Release -r win-x64 -p:WindowsPackageType=None `
        "-p:RepositoryRoot=$demo\work\" "-p:CustomAfterMicrosoftCommonTargets=$demo\director\director.targets" -p:UapAppxPackageBuildMode=SideloadOnly -p:GenerateAppxPackageOnBuild=false -o $publish
    if ($LASTEXITCODE) { throw "Publish failed ($LASTEXITCODE)" }
}
if ($BuildOnly) { return }
$takes = Join-Path $demo 'work\takes'
$arguments = @('--direct', $takes, (Join-Path $demo 'tools\ffmpeg.exe'))
if ($Scenes) { $arguments += $Scenes }
$process = Start-Process (Join-Path $publish "$app.exe") -WorkingDirectory $publish -ArgumentList $arguments -PassThru
if (!$process.WaitForExit(180000)) { $process.Kill($true); throw 'Director timed out' }
Get-Content (Join-Path $takes 'director.log')
