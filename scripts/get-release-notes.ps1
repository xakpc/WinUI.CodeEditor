#requires -Version 7.4
# Writes the CHANGELOG.md section for one version. Fails if the version or section is not valid.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Version
)

$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') { throw "Not a release version: $Version" }

$changelog = Get-Content -Raw (Join-Path (Split-Path $PSScriptRoot -Parent) 'CHANGELOG.md')
$section = [regex]::Match($changelog, "(?ms)^## $([regex]::Escape($Version))[ \t]*\r?\n(.*?)(?=^## |\z)")
if (!$section.Success -or !$section.Groups[1].Value.Trim()) { throw "CHANGELOG.md has no section for $Version" }
$section.Groups[1].Value.Trim()
