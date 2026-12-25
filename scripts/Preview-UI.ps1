# Renders the windows of the add-ons with made-up data to PNG files. No AxisVM is started.
[CmdletBinding()]
param([string]$OutputDir, [string]$Only = '')
$ErrorActionPreference = 'Stop'
if (-not $OutputDir) { $OutputDir = Join-Path $PSScriptRoot '..\AxisVM plugin\docs\images' }
$checks = Join-Path (Split-Path $PSScriptRoot -Parent) 'AxisVM plugin\Checks'
dotnet build (Join-Path $checks 'UiPreview.csproj') -c Release -v:q -nologo
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
& (Join-Path $checks 'bin\UiPreview\UiPreview.exe') $OutputDir $Only
if ($LASTEXITCODE -ne 0) { throw 'Preview failed.' }
